using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BATraduction;

public class MainForm : Form
{
    const int CardWidth = 620;
    const int Inner = CardWidth - 32;

    readonly Translator _translator;
    readonly Game _jp, _global;
    readonly GpuMonitor _gpu = new();

    readonly Dot _translatorDot = new();
    readonly Label _translatorState = Theme.Label("", Theme.Bold);
    readonly Label _translatorDetail = Theme.Label("", Theme.Normal, Theme.TextMuted);
    readonly Label _warning = Theme.Label("", Theme.Bold, Theme.Warning);
    readonly Button _modelButton = Theme.Button(L.T("Télécharger le modèle", "Download the model"), true);
    readonly Button _ollamaButton = Theme.Button(L.T("Installer Ollama", "Install Ollama"), true);

    readonly Label _gpuName = Theme.Label("", Theme.Normal, Theme.TextMuted);
    readonly Chart _chart = new() { Width = Inner };
    readonly Label _gpuUsage = Theme.Label("—", Theme.Large);
    readonly Label _gpuMemory = Theme.Label("—", Theme.Large);
    readonly Label _gpuTemp = Theme.Label("—", Theme.Large);
    readonly Bar _memoryBar = new() { Width = 200 };
    readonly Label _loadedModel = Theme.Label("", Theme.Normal, Theme.TextMuted);
    readonly Dot _diagnosticDot = new();
    readonly Label _diagnosticTitle = Theme.Label(L.T("Analyse de la carte graphique…", "Checking the graphics card…"), Theme.Bold);
    readonly Label _diagnosticDetail = Theme.Label("", Theme.Normal, Theme.TextMuted);
    GpuSample _lastSample;
    readonly Button _releaseButton = Theme.Button(L.T("Libérer la VRAM", "Free VRAM"));

    readonly ListBox _log = new()
    {
        Width = Inner, Height = 150, BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true,
        BackColor = Theme.Card, ForeColor = Theme.TextMuted, Font = new Font("Consolas", 9f),
    };
    readonly NotifyIcon _tray = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    readonly List<Action> _refreshers = new();
    static string PathsFile => Path.Combine(Translator.DataFolder, "paths.ini");
    static string OllamaApp => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama app.exe");

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public MainForm(Translator translator)
    {
        _translator = translator;
        var paths = ReadPaths();
        _jp = new Game("Blue Archive JP (Yostar)", "ja", paths.GetValueOrDefault("JP") ?? Game.FindJP());
        _global = new Game("Blue Archive Global (Steam)", "en", paths.GetValueOrDefault("Global") ?? Game.FindGlobal());

        Text = "BA Traduction";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Normal;
        ClientSize = new Size(CardWidth + 56, 860);
        MinimumSize = new Size(CardWidth + 72, 500);

        var page = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(20, 18, 20, 18), BackColor = Theme.Background,
        };
        Controls.Add(page);

        page.Controls.Add(Header());
        page.Controls.Add(_warning);
        page.Controls.Add(TranslatorCard());
        page.Controls.Add(GpuCard());
        page.Controls.Add(GameCard(_jp));
        page.Controls.Add(GameCard(_global));
        page.Controls.Add(LogCard());
        page.Controls.Add(Theme.Label(L.T("Laisse cette fenêtre ouverte (ou réduite près de l'horloge) pendant que tu joues : c'est elle qui traduit.",
                                          "Keep this window open (or minimized next to the clock) while you play: it does the translating."),
                                      Theme.Normal, Theme.TextMuted));

        _tray.Icon = Icon;
        _tray.Text = "BA Traduction";
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => RestoreWindow();
        _tray.ContextMenuStrip = new ContextMenuStrip();
        _tray.ContextMenuStrip.Items.Add(L.T("Ouvrir", "Open"), null, (_, _) => RestoreWindow());
        _tray.ContextMenuStrip.Items.Add(L.T("Libérer la VRAM", "Free VRAM"), null, async (_, _) => await ReleaseVram());
        _tray.ContextMenuStrip.Items.Add(L.T("Quitter", "Quit"), null, (_, _) => Close());
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };

        _translator.Log += m => BeginInvoke(() => Write(m));
        _translator.Translated += e => BeginInvoke(() => Add(new LogLine(DateTime.Now, null, e)));
        Game.DelayMs = _translator.Settings.DelayMs;
        SetupLogMenu();
        _gpu.Sample += s => { if (IsHandleCreated) BeginInvoke(() => ShowGpu(s)); };
        _timer.Tick += async (_, _) => await RefreshAll();
        _timer.Start();
        Shown += async (_, _) =>
        {
            _gpu.Start();
            if (!_gpu.Available)
            {
                _gpuName.Text = L.T("Surveillance en temps réel disponible avec une carte NVIDIA.", "Live monitoring is available with an NVIDIA card.");
                _chart.Visible = false;
            }
            if (_translator.Settings.Type == EngineType.Ollama && File.Exists(OllamaApp) && !(await _translator.CheckOllama()).ollama)
            {
                StartOllama();
                await Task.Delay(3000);
            }
            await RefreshAll();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }

    void StartOllama()
    {
        try
        {
            Process.Start(new ProcessStartInfo(OllamaApp) { UseShellExecute = true });
            Write(L.T("Démarrage d'Ollama…", "Starting Ollama…"));
        }
        catch (Exception ex) { Write(L.T("Impossible de démarrer Ollama : ", "Could not start Ollama: ") + ex.Message); }
    }

    static FlowLayoutPanel Column(int width = Inner) => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
        BackColor = Theme.Card, Margin = Padding.Empty, MinimumSize = new Size(width, 0), MaximumSize = new Size(width, 0),
    };

    static FlowLayoutPanel RowPanel(int top = 8) => new()
    {
        FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true,
        BackColor = Theme.Card, Margin = new Padding(0, top, 0, 0), MaximumSize = new Size(Inner, 0),
    };

    static CardPanel Card(params Control[] content)
    {
        var card = new CardPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(CardWidth, 0) };
        var column = Column();
        column.Location = new Point(card.Padding.Left, card.Padding.Top);
        column.Controls.AddRange(content);
        card.Controls.Add(column);
        return card;
    }

    Control Header()
    {
        var column = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
        column.Controls.Add(Theme.Label("BA Traduction", Theme.Title));
        column.Controls.Add(Theme.Label(L.T("Blue Archive traduit en direct, dans ta langue", "Blue Archive translated live, in your language"), Theme.Subtitle, Theme.TextMuted));
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 12, 0, 0) };
        var engineButton = Theme.Button(L.T("Langue et moteur…", "Language and engine…"), true);
        engineButton.Click += async (_, _) =>
        {
            using var f = new EngineForm(_translator);
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                Game.DelayMs = _translator.Settings.DelayMs;
                foreach (var g in new[] { _jp, _global })
                    try { g.WriteSettings(); } catch (IOException) { }
                Write(L.T($"Traduction vers {TargetLanguages.Find(_translator.Settings.Language).Name} avec {_translator.Settings.Description}. Relance le jeu pour appliquer.",
                          $"Translating into {TargetLanguages.Find(_translator.Settings.Language).Name} with {_translator.Settings.Description}. Restart the game to apply."));
            }
            await RefreshAll();
        };
        var dataButton = Theme.Button(L.T("Dossier des données", "Data folder"));
        dataButton.Click += (_, _) => Process.Start("explorer.exe", Translator.DataFolder);
        _modelButton.Visible = _ollamaButton.Visible = false;
        _modelButton.Click += async (_, _) => await DownloadModel();
        _ollamaButton.Click += async (_, _) =>
        {
            if (File.Exists(OllamaApp)) StartOllama();
            else Process.Start(new ProcessStartInfo("https://ollama.com/download") { UseShellExecute = true });
            await Task.Delay(3000);
            await RefreshAll();
        };
        tools.Controls.AddRange(new Control[] { engineButton, dataButton, _modelButton, _ollamaButton });
        column.Controls.Add(tools);
        _warning.MaximumSize = new Size(CardWidth, 0);
        _warning.Margin = new Padding(0, 0, 0, 10);
        return column;
    }

    Control TranslatorCard()
    {
        var title = RowPanel(0);
        title.Controls.Add(_translatorDot);
        title.Controls.Add(Theme.Label(L.T("Traducteur", "Translator"), Theme.CardTitle));
        _translatorState.MaximumSize = _translatorDetail.MaximumSize = new Size(Inner, 0);
        _translatorState.Margin = new Padding(0, 8, 0, 0);
        _translatorDetail.Margin = new Padding(0, 4, 0, 0);
        return Card(title, _translatorState, _translatorDetail);
    }

    Control GpuCard()
    {
        var title = RowPanel(0);
        title.Controls.Add(Theme.Label(L.T("Carte graphique", "Graphics card"), Theme.CardTitle));
        _gpuName.Margin = new Padding(8, 3, 0, 0);
        title.Controls.Add(_gpuName);
        _chart.Margin = new Padding(0, 10, 0, 0);

        Control Stat(string name, Label value, Control extra = null)
        {
            var c = Column(Inner / 3 - 4);
            c.Margin = new Padding(0, 0, 4, 0);
            c.Controls.Add(Theme.Label(name, Theme.Normal, Theme.TextMuted));
            c.Controls.Add(value);
            if (extra != null) { extra.Margin = new Padding(2, 4, 0, 0); c.Controls.Add(extra); }
            return c;
        }
        var stats = RowPanel(10);
        stats.Controls.Add(Stat(L.T("Utilisation", "Usage"), _gpuUsage));
        stats.Controls.Add(Stat(L.T("Mémoire vidéo", "Video memory"), _gpuMemory, _memoryBar));
        stats.Controls.Add(Stat(L.T("Température", "Temperature"), _gpuTemp));

        var diagnostic = RowPanel(14);
        _diagnosticTitle.MaximumSize = new Size(Inner - 24, 0);
        diagnostic.Controls.Add(_diagnosticDot);
        diagnostic.Controls.Add(_diagnosticTitle);
        _diagnosticDetail.MaximumSize = new Size(Inner, 0);
        _diagnosticDetail.Margin = new Padding(0, 2, 0, 0);

        var vram = RowPanel(12);
        _loadedModel.MaximumSize = new Size(Inner - 150, 0);
        _loadedModel.Margin = new Padding(0, 6, 12, 0);
        _releaseButton.Click += async (_, _) => await ReleaseVram();
        vram.Controls.Add(_loadedModel);
        vram.Controls.Add(_releaseButton);
        return Card(title, _chart, stats, diagnostic, _diagnosticDetail, vram);
    }

    void ShowGpu(GpuSample s)
    {
        _lastSample = s;
        _gpuName.Text = s.Name;
        _chart.Add(s.Usage);
        _gpuUsage.Text = $"{s.Usage:0} %";
        _gpuMemory.Text = $"{s.MemoryUsedMb / 1024:0.0} / {s.MemoryTotalMb / 1024:0.0} {L.T("Go", "GB")}";
        _memoryBar.Value = s.MemoryTotalMb > 0 ? s.MemoryUsedMb / s.MemoryTotalMb : 0;
        _gpuTemp.Text = $"{s.Temperature:0} °C";
        _gpuTemp.ForeColor = s.Temperature >= 85 ? Theme.Error : s.Temperature >= 75 ? Theme.Warning : Theme.Text;
    }

    async Task ReleaseVram()
    {
        _releaseButton.Enabled = false;
        int n = await OllamaVram.Release();
        Write(n > 0 ? L.T("VRAM libérée : modèle déchargé (il se rechargera tout seul à la prochaine traduction).",
                          "VRAM freed: model unloaded (it reloads automatically on the next translation).")
                    : L.T("Aucun modèle d'IA n'était chargé en VRAM.", "No AI model was loaded in VRAM."));
        await RefreshAll();
    }

    Control GameCard(Game game)
    {
        var path = Theme.Label("", Theme.Normal, Theme.TextMuted);
        path.AutoSize = false;
        path.Size = new Size(Inner, 20);
        path.AutoEllipsis = true;
        path.Margin = new Padding(0, 4, 0, 0);
        var dot = new Dot();
        var state = Theme.Label("", Theme.Bold);
        state.MaximumSize = new Size(Inner - 20, 0);
        var stateRow = RowPanel(6);
        stateRow.Controls.Add(dot);
        stateRow.Controls.Add(state);

        var mainButton = Theme.Button(L.T("Installer", "Install"), true);
        var uninstallButton = Theme.Button(L.T("Désinstaller", "Uninstall"));
        var folderButton = Theme.Button(L.T("Changer de dossier…", "Change folder…"));
        var buttons = RowPanel(12);
        buttons.Controls.AddRange(new Control[] { mainButton, uninstallButton, folderButton });

        mainButton.Click += (_, _) => Act(game, () =>
        {
            switch (game.State)
            {
                case GameState.Enabled when game.UpdateAvailable: game.Install(); return L.T("mise à jour", "updated");
                case GameState.Enabled: game.Disable(); return L.T("désactivée", "disabled");
                case GameState.Disabled: game.Enable(); return L.T("activée", "enabled");
                default: game.Install(); return L.T("installée et activée", "installed and enabled");
            }
        });
        uninstallButton.Click += (_, _) =>
        {
            if (MessageBox.Show(L.T($"Retirer complètement la traduction de {game.Name} ?", $"Completely remove the translation from {game.Name}?"), "BA Traduction",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Act(game, () => { game.Uninstall(); return L.T("désinstallée", "uninstalled"); });
        };
        folderButton.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = L.T($"Dossier de {game.Name} (celui qui contient BlueArchive.exe)", $"{game.Name} folder (the one containing BlueArchive.exe)") };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (!Game.IsGameFolder(dlg.SelectedPath))
            {
                MessageBox.Show(L.T("BlueArchive.exe est introuvable dans ce dossier.", "BlueArchive.exe was not found in this folder."), "BA Traduction",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            game.Folder = dlg.SelectedPath;
            SavePaths();
            _ = RefreshAll();
        };

        _refreshers.Add(() =>
        {
            path.Text = game.Folder ?? L.T("Dossier du jeu introuvable : utilise « Changer de dossier… »", "Game folder not found: use \"Change folder…\"");
            var s = game.State;
            bool update = s == GameState.Enabled && game.UpdateAvailable;
            (state.Text, dot.Color) = s switch
            {
                GameState.NotFound => (L.T("Jeu introuvable", "Game not found"), Theme.TextMuted),
                GameState.NotInstalled => (L.T("Traduction non installée", "Translation not installed"), Theme.TextMuted),
                GameState.Enabled when update => (L.T("Traduction activée — mise à jour disponible", "Translation enabled — update available"), Theme.Warning),
                GameState.Enabled => (L.T("Traduction activée", "Translation enabled"), Theme.Success),
                GameState.Disabled => (L.T("Traduction désactivée", "Translation disabled"), Theme.Error),
                _ => (L.T("Une autre XInput1_3.dll est présente (LagoFast ?) — « Installer » la mettra de côté",
                          "Another XInput1_3.dll is present (LagoFast?) — \"Install\" will set it aside"), Theme.Warning),
            };
            mainButton.Text = s switch
            {
                GameState.Enabled when update => L.T("Mettre à jour", "Update"),
                GameState.Enabled => L.T("Désactiver", "Disable"),
                GameState.Disabled => L.T("Activer", "Enable"),
                _ => L.T("Installer", "Install"),
            };
            mainButton.Enabled = s != GameState.NotFound;
            uninstallButton.Enabled = s is GameState.Enabled or GameState.Disabled;
        });
        return Card(Theme.Label(game.Name, Theme.CardTitle), path, stateRow, buttons);
    }

    Control LogCard()
    {
        _log.Margin = new Padding(0, 8, 0, 0);
        return Card(Theme.Label(L.T("Journal", "Log"), Theme.CardTitle), _log);
    }

    void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    record LogLine(DateTime When, string Text, TranslationEntry Entry)
    {
        public override string ToString() => $"{When:HH:mm:ss}  {(Entry != null ? Entry.ToString() : Text)}";
    }

    void Write(string m) => Add(new LogLine(DateTime.Now, m, null));

    void Add(LogLine line)
    {
        _log.Items.Add(line);
        if (_log.Items.Count > 500) _log.Items.RemoveAt(0);
        _log.TopIndex = _log.Items.Count - 1;
    }

    void SetupLogMenu()
    {
        var menu = new ContextMenuStrip { BackColor = Theme.Card, ForeColor = Theme.Text, ShowImageMargin = false };
        var retranslate = menu.Items.Add(L.T("Retraduire", "Retranslate"));
        var correct = menu.Items.Add(L.T("Corriger…", "Correct…"));
        var forget = menu.Items.Add(L.T("Oublier (refaire au prochain affichage)", "Forget (redo next time it is shown)"));
        TranslationEntry Selected() => (_log.SelectedItem as LogLine)?.Entry;
        _log.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            int i = _log.IndexFromPoint(e.Location);
            if (i >= 0) _log.SelectedIndex = i;
        };
        menu.Opening += (_, e) =>
        {
            bool ok = Selected() != null;
            retranslate.Enabled = correct.Enabled = forget.Enabled = ok;
            if (!ok) e.Cancel = true;
        };
        retranslate.Click += async (_, _) =>
        {
            var entry = Selected();
            try { await _translator.Retranslate(entry); }
            catch (Exception ex) { Write(L.T("Retraduction impossible : ", "Could not retranslate: ") + ex.Message); }
        };
        correct.Click += (_, _) =>
        {
            var entry = Selected();
            using var f = new CorrectionForm(entry);
            if (f.ShowDialog(this) == DialogResult.OK) _translator.Correct(entry, f.Correction);
        };
        forget.Click += (_, _) => _translator.Forget(Selected());
        _log.ContextMenuStrip = menu;
    }

    bool _wasPlaying;

    async Task FollowGameSession()
    {
        bool playing = (_jp.State == GameState.Enabled && _jp.IsRunning) || (_global.State == GameState.Enabled && _global.IsRunning);
        if (playing == _wasPlaying) return;
        _wasPlaying = playing;
        if (_translator.Settings.Type != EngineType.Ollama) return;
        if (playing)
        {
            OllamaEngine.KeepAlive = "60m";
            Write(L.T("Jeu détecté : le modèle d'IA reste chargé pendant la partie.", "Game detected: the AI model stays loaded while you play."));
            await OllamaVram.Preload(_translator.Settings.OllamaModel, "60m");
        }
        else
        {
            OllamaEngine.KeepAlive = "10m";
            if (await OllamaVram.Release() > 0) Write(L.T("Jeu fermé : VRAM libérée automatiquement.", "Game closed: VRAM freed automatically."));
        }
    }

    void Act(Game game, Func<string> action)
    {
        try
        {
            string result = action();
            Write(L.T($"{game.Name} : traduction {result}.", $"{game.Name}: translation {result}."));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "BA Traduction", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        _ = RefreshAll();
    }

    bool _refreshing;
    async Task RefreshAll()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            foreach (var r in _refreshers) r();
            var s = _translator.Settings;
            bool local = s.Type == EngineType.Ollama;
            var (ollama, model) = local ? await _translator.CheckOllama() : (true, true);
            if (_translator.EngineError != null)
                (_translatorState.Text, _translatorDot.Color) = (_translator.EngineError, Theme.Error);
            else if (!ollama)
                (_translatorState.Text, _translatorDot.Color) = (File.Exists(OllamaApp)
                    ? L.T("Ollama est installé mais n'est pas lancé : clique sur « Démarrer Ollama ».", "Ollama is installed but not running: click \"Start Ollama\".")
                    : L.T("Ollama n'est pas installé : clique sur « Installer Ollama ».", "Ollama is not installed: click \"Install Ollama\"."), Theme.Error);
            else if (!model)
                (_translatorState.Text, _translatorDot.Color) = (L.T($"Le modèle {s.OllamaModel} n'est pas encore téléchargé.", $"The {s.OllamaModel} model is not downloaded yet."), Theme.Warning);
            else
                (_translatorState.Text, _translatorDot.Color) = (L.T("Actif — prêt à traduire", "Active — ready to translate"), Theme.Success);
            _translatorDetail.Text = L.T($"Langue : {TargetLanguages.Find(s.Language).Name}   ·   Moteur : {s.Description}   ·   {_translator.CacheSize} phrases en cache",
                                         $"Language: {TargetLanguages.Find(s.Language).Name}   ·   Engine: {s.Description}   ·   {_translator.CacheSize} cached lines");
            _modelButton.Visible = local && ollama && !model;
            _ollamaButton.Visible = local && !ollama;
            _ollamaButton.Text = File.Exists(OllamaApp) ? L.T("Démarrer Ollama", "Start Ollama") : L.T("Installer Ollama", "Install Ollama");

            var loaded = await OllamaVram.LoadedModels();
            if (loaded.Count == 0)
                _loadedModel.Text = local ? L.T("Aucun modèle d'IA en VRAM : il se chargera à la prochaine traduction.", "No AI model in VRAM: it will load on the next translation.")
                                          : L.T("Aucun modèle d'IA local en VRAM.", "No local AI model in VRAM.");
            else
            {
                var m = loaded[0];
                string remaining = m.Expires is { } end && end > DateTimeOffset.Now
                    ? L.T($" · libéré automatiquement dans {Math.Max(1, (int)Math.Ceiling((end - DateTimeOffset.Now).TotalMinutes))} min",
                          $" · freed automatically in {Math.Max(1, (int)Math.Ceiling((end - DateTimeOffset.Now).TotalMinutes))} min")
                    : "";
                _loadedModel.Text = L.T($"{m.Name} occupe {m.VramBytes / 1073741824.0:0.0} Go de VRAM{remaining}", $"{m.Name} uses {m.VramBytes / 1073741824.0:0.0} GB of VRAM{remaining}");
            }
            _releaseButton.Enabled = loaded.Count > 0;

            long size = await OllamaVram.ModelSize(s.OllamaModel);
            var current = loaded.FirstOrDefault(c => c.Name == s.OllamaModel) ?? loaded.FirstOrDefault();
            var d = AiDiagnostic.Evaluate(_gpu.Available ? _lastSample : null, size, current, local, s.OllamaModel);
            _diagnosticTitle.Text = d.Title;
            _diagnosticDetail.Text = d.Detail;
            _diagnosticDot.Color = d.Level switch
            {
                DiagnosticLevel.Ideal => Theme.Success,
                DiagnosticLevel.Fine => Theme.Accent,
                DiagnosticLevel.Limited => Theme.Warning,
                DiagnosticLevel.Insufficient => Theme.Error,
                _ => Theme.TextMuted,
            };

            await FollowGameSession();

            bool lagofast = Process.GetProcessesByName("LagoFast").Length > 0;
            _warning.Text = lagofast ? L.T("⚠ LagoFast est ouvert : ferme-le avant de lancer le jeu, sinon il remplacera la traduction par la sienne.",
                                           "⚠ LagoFast is open: close it before starting the game, or it will replace this translation with its own.") : "";
            _warning.Visible = lagofast;
        }
        finally { _refreshing = false; }
    }

    async Task DownloadModel()
    {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
        if (!File.Exists(exe)) exe = "ollama";
        _modelButton.Enabled = false;
        Write(L.T($"Téléchargement du modèle {_translator.Settings.OllamaModel} (environ 9 Go)…", $"Downloading the {_translator.Settings.OllamaModel} model (about 9 GB)…"));
        try
        {
            var p = Process.Start(new ProcessStartInfo(exe, $"pull {_translator.Settings.OllamaModel}") { UseShellExecute = false, CreateNoWindow = true });
            await p!.WaitForExitAsync();
            Write(p.ExitCode == 0 ? L.T("Modèle téléchargé.", "Model downloaded.") : L.T($"Échec du téléchargement (code {p.ExitCode}).", $"Download failed (code {p.ExitCode})."));
        }
        catch (Exception ex) { Write(L.T("Impossible de lancer Ollama : ", "Could not run Ollama: ") + ex.Message); }
        _modelButton.Enabled = true;
        await RefreshAll();
    }

    static Dictionary<string, string> ReadPaths()
    {
        var d = new Dictionary<string, string>();
        if (File.Exists(PathsFile))
            foreach (var l in File.ReadAllLines(PathsFile))
            {
                var p = l.Split('=', 2);
                if (p.Length == 2 && Game.IsGameFolder(p[1])) d[p[0]] = p[1];
            }
        return d;
    }

    void SavePaths()
    {
        File.WriteAllText(PathsFile, $"JP={_jp.Folder}\r\nGlobal={_global.Folder}\r\n", new UTF8Encoding(false));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        bool playing = (_jp.State == GameState.Enabled && _jp.IsRunning) || (_global.State == GameState.Enabled && _global.IsRunning);
        if (playing && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(L.T("Un jeu traduit est ouvert : fermer BA Traduction arrêtera les nouvelles traductions. Quitter quand même ?",
                                "A translated game is open: closing BA Traduction will stop new translations. Quit anyway?"),
                            "BA Traduction", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _tray.Visible = false;
        _gpu.Dispose();
        _translator.Stop();
        base.OnFormClosing(e);
    }
}
