namespace BATraduction;

public class EngineForm : Form
{
    readonly Translator _translator;
    readonly EngineSettings _s;
    readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    readonly ComboBox _provider = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    readonly ComboBox _model = new() { Width = 340 };
    readonly TextBox _key = new() { Width = 340, UseSystemPasswordChar = true };
    readonly TextBox _url = new() { Width = 340 };
    readonly Label _providerLabel = new() { Text = L.T("Fournisseur", "Provider"), AutoSize = true };
    readonly Label _modelLabel = new() { Text = L.T("Modèle", "Model"), AutoSize = true };
    readonly Label _keyLabel = new() { Text = L.T("Clé API", "API key"), AutoSize = true };
    readonly Label _urlLabel = new() { Text = L.T("Adresse de l'API", "API address"), AutoSize = true };
    readonly Label _help = new() { AutoSize = true, MaximumSize = new Size(460, 0), ForeColor = Theme.TextMuted };
    readonly Label _result = new() { AutoSize = true, MaximumSize = new Size(460, 0) };
    readonly NumericUpDown _delay = new() { Minimum = 300, Maximum = 3000, Increment = 100, Width = 90 };
    readonly CheckBox _clear = new() { Text = L.T("Retraduire les phrases déjà en cache pour cette langue", "Retranslate lines already cached for this language"), AutoSize = true };

    static readonly string[] ClaudeModels = { "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5" };

    EngineType _shownType;
    string _shownProvider;

    public EngineForm(Translator translator)
    {
        _translator = translator;
        _s = EngineSettings.Load();

        Text = L.T("Langue et moteur de traduction", "Translation language and engine");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = Theme.Normal;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;

        _language.Items.AddRange(TargetLanguages.All);
        _language.SelectedItem = TargetLanguages.Find(_s.Language);
        _type.Items.AddRange(new object[]
        {
            L.T("Local (Ollama) — gratuit, hors ligne", "Local (Ollama) — free, offline"),
            L.T("Claude (Anthropic) — clé API", "Claude (Anthropic) — API key"),
            L.T("Autre IA (ChatGPT, Gemini, Mistral, DeepSeek…) — clé API", "Other AI (ChatGPT, Gemini, Mistral, DeepSeek…) — API key"),
            L.T("DeepL — clé API (offre gratuite disponible)", "DeepL — API key (free plan available)"),
        });
        _provider.Items.AddRange(Providers.All);
        _provider.SelectedItem = Providers.Find(_s.Provider);
        _type.SelectedIndex = (int)_s.Type;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), BackColor = Theme.Background };
        void Row(Control label, Control field)
        {
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 6, 12, 6);
            grid.Controls.Add(label);
            grid.Controls.Add(field);
        }
        void Alone(Control c)
        {
            grid.Controls.Add(new Label());
            grid.Controls.Add(c);
        }
        Row(new Label { Text = L.T("Traduire vers", "Translate into"), AutoSize = true }, _language);
        Alone(new Label
        {
            AutoSize = true, MaximumSize = new Size(460, 0), ForeColor = Theme.TextMuted,
            Text = L.T("Les langues à alphabet non latin ou à nombreux accents (russe, coréen, chinois, vietnamien) peuvent mal s'afficher si la police du jeu ne contient pas leurs caractères.",
                       "Languages with non-Latin scripts or many accents (Russian, Korean, Chinese, Vietnamese) may display poorly if the game font lacks their characters."),
        });
        Row(new Label { Text = L.T("Moteur", "Engine"), AutoSize = true }, _type);
        Row(_providerLabel, _provider);
        Row(_modelLabel, _model);
        Row(_keyLabel, _key);
        Row(_urlLabel, _url);
        Alone(_help);
        Alone(_clear);
        var delayRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Background };
        delayRow.Controls.Add(_delay);
        delayRow.Controls.Add(new Label
        {
            Text = L.T("ms d'attente avant de traduire un texte qui change (plus haut = moins de morceaux de phrase)",
                       "ms to wait before translating changing text (higher = fewer sentence fragments)"),
            AutoSize = true, ForeColor = Theme.TextMuted, Margin = new Padding(6, 4, 0, 0), MaximumSize = new Size(360, 0),
        });
        Row(new Label { Text = L.T("Pause", "Delay"), AutoSize = true }, delayRow);
        _delay.Value = Math.Clamp(_s.DelayMs, 300, 3000);

        var test = Theme.Button(L.T("Tester", "Test"));
        var save = Theme.Button(L.T("Enregistrer", "Save"), true);
        var cancel = Theme.Button(L.T("Annuler", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        buttons.Controls.AddRange(new Control[] { test, save, cancel });
        Alone(buttons);
        Alone(_result);
        foreach (var c in new Control[] { _language, _type, _provider, _model, _key, _url, _delay })
        {
            c.BackColor = Theme.Card;
            c.ForeColor = Theme.Text;
        }
        foreach (var c in new[] { _language, _type, _provider, _model }) c.FlatStyle = FlatStyle.Flat;
        foreach (var c in new[] { _key, _url }) c.BorderStyle = BorderStyle.FixedSingle;
        _clear.ForeColor = Theme.Text;
        Controls.Add(grid);
        CancelButton = cancel;

        _type.SelectedIndexChanged += (_, _) => { Remember(); UpdateFields(); };
        _provider.SelectedIndexChanged += (_, _) => { Remember(); UpdateFields(); };
        test.Click += async (_, _) => await Test();
        save.Click += (_, _) => Save();
        UpdateFields();
    }

    EngineType Type => (EngineType)_type.SelectedIndex;
    string SelectedProvider => ((Provider)_provider.SelectedItem).Id;

    void UpdateFields()
    {
        _shownType = Type;
        _shownProvider = SelectedProvider;
        _model.Items.Clear();
        _providerLabel.Visible = _provider.Visible = Type == EngineType.OpenAI;
        _urlLabel.Visible = _url.Visible = Type == EngineType.OpenAI;
        _modelLabel.Visible = _model.Visible = Type != EngineType.DeepL;
        _keyLabel.Visible = _key.Visible = Type != EngineType.Ollama;
        switch (Type)
        {
            case EngineType.Claude:
                _model.Items.AddRange(ClaudeModels);
                _model.Text = _s.ClaudeModel;
                _key.Text = _s.ClaudeKey;
                _help.Text = L.T("Crée une clé sur console.anthropic.com (rubrique API Keys). L'utilisation est facturée par Anthropic selon le modèle choisi ; chaque phrase n'est traduite qu'une fois grâce au cache.",
                                 "Create a key at console.anthropic.com (API Keys). Usage is billed by Anthropic depending on the model; each line is translated only once thanks to the cache.");
                break;
            case EngineType.OpenAI:
                var p = Providers.Find(SelectedProvider);
                var settings = _s.For(p.Id);
                _model.Text = settings.Model;
                _key.Text = settings.Key;
                _url.Text = settings.Url;
                _help.Text = p.Id == Providers.Custom
                    ? L.T("Pour n'importe quel service compatible avec le format OpenAI : indique l'adresse de son API (souvent terminée par /v1), le nom exact du modèle et la clé.",
                          "For any service compatible with the OpenAI format: enter its API address (often ending in /v1), the exact model name and the key.")
                    : L.T($"Crée une clé sur {(p.KeySite == "" ? "le logiciel" : p.KeySite)}, puis indique le nom exact du modèle tel qu'il apparaît chez le fournisseur. L'adresse est préremplie, tu peux la modifier si besoin.",
                          $"Create a key at {(p.KeySite == "" ? "the app" : p.KeySite)}, then enter the exact model name as the provider lists it. The address is prefilled; change it if needed.");
                break;
            case EngineType.DeepL:
                _key.Text = _s.DeepLKey;
                _help.Text = L.T("Crée une clé sur deepl.com (compte « DeepL API », l'offre gratuite suffit pour commencer). DeepL est un traducteur spécialisé : le glossaire ne s'applique pas, mais tes corrections oui.",
                                 "Create a key at deepl.com (\"DeepL API\" account; the free plan is enough to start). DeepL is a dedicated translator: the glossary does not apply, but your corrections do.");
                break;
            default:
                _model.Items.Add("qwen2.5:14b");
                _model.Text = _s.OllamaModel;
                _help.Text = L.T("Traduction sur ta carte graphique via Ollama. Gratuit et hors ligne.", "Translation on your graphics card via Ollama. Free and offline.");
                break;
        }
        _result.Text = "";
    }

    void Remember()
    {
        switch (_shownType)
        {
            case EngineType.Claude:
                _s.ClaudeModel = _model.Text.Trim();
                _s.ClaudeKey = _key.Text.Trim();
                break;
            case EngineType.OpenAI:
                var settings = _s.For(_shownProvider);
                settings.Model = _model.Text.Trim();
                settings.Key = _key.Text.Trim();
                settings.Url = _url.Text.Trim();
                break;
            case EngineType.DeepL:
                _s.DeepLKey = _key.Text.Trim();
                break;
            default:
                _s.OllamaModel = _model.Text.Trim();
                break;
        }
    }

    void ApplyChoices()
    {
        Remember();
        _s.Type = Type;
        _s.Provider = SelectedProvider;
        _s.Language = ((TargetLanguage)_language.SelectedItem).Code;
        _s.DelayMs = (int)_delay.Value;
    }

    async Task Test()
    {
        ApplyChoices();
        _result.ForeColor = Theme.TextMuted;
        _result.Text = L.T("Test en cours…", "Testing…");
        try
        {
            var engine = Engines.Create(_s);
            string t = await _translator.Translate(engine, "ja", TargetLanguages.Find(_s.Language), "先生、今日もよろしくお願いします！");
            _result.ForeColor = Theme.Success;
            _result.Text = L.T("✓ Ça marche : « ", "✓ It works: \"") + t + L.T(" »", "\"");
        }
        catch (Exception e)
        {
            _result.ForeColor = Theme.Error;
            _result.Text = "✗ " + e.Message;
        }
    }

    void Save()
    {
        ApplyChoices();
        _s.Save();
        if (_clear.Checked) _translator.ClearCache();
        _translator.ApplySettings(_s);
        DialogResult = DialogResult.OK;
        Close();
    }
}
