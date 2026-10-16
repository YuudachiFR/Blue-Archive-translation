using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BATraduction;

public class Translator
{
    public const int Port = 5050;
    static readonly string LegacyAppDataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BATraduction");
    public static readonly string DataFolder = ChooseDataFolder();

    static string ChooseDataFolder()
    {
        string exe = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        string portable = Path.Combine(exe, "Data");
        string legacyPortable = Path.Combine(exe, "Données");
        try
        {
            if (!Directory.Exists(portable) && Directory.Exists(legacyPortable)) Directory.Move(legacyPortable, portable);
            Directory.CreateDirectory(portable);
            string probe = Path.Combine(portable, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
        }
        catch (Exception) { portable = LegacyAppDataFolder; Directory.CreateDirectory(portable); }
        if (!File.Exists(Path.Combine(portable, "cache.jsonl")) && Directory.Exists(LegacyAppDataFolder) &&
            !string.Equals(Path.GetFullPath(LegacyAppDataFolder), Path.GetFullPath(portable), StringComparison.OrdinalIgnoreCase))
            foreach (var f in Directory.GetFiles(LegacyAppDataFolder))
            {
                string name = Path.GetFileName(f);
                if (name.Equals("BATraduction.exe", StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Copy(f, Path.Combine(portable, name), false); } catch (IOException) { }
            }
        foreach (var (oldName, newName) in new[] { ("glossaire.md", "glossary.md"), ("chemins.ini", "paths.ini") })
        {
            string from = Path.Combine(portable, oldName), to = Path.Combine(portable, newName);
            try { if (File.Exists(from) && !File.Exists(to)) File.Move(from, to); } catch (IOException) { }
        }
        return portable;
    }

    static string CachePath => Path.Combine(DataFolder, "cache.jsonl");
    static string GlossaryPath => Path.Combine(DataFolder, "glossary.md");
    public static string CorrectionsPath(string language) =>
        Path.Combine(DataFolder, language == "fr" ? "corrections.tsv" : $"corrections.{language}.tsv");
    const string Ollama = "http://127.0.0.1:11434";
    const string WebSuffix = "@web";

    public EngineSettings Settings { get; private set; } = EngineSettings.Load();
    public string EngineError { get; private set; }
    public event Action<string> Log;
    public event Action<TranslationEntry> Translated;
    public int CacheSize { get { lock (_cache) return _cache.Keys.Count(k => k.Item2 == Settings.Language); } }

    readonly Dictionary<(string, string, string), string> _cache = new();
    readonly List<(long seq, string src, string to, string text, string translation)> _changes = new();
    readonly List<(DateTime when, string src, string to, string text, string translation)> _history = new();
    long _seq;
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    IEngine _engine;
    SemaphoreSlim _queue = new(1, 1);
    TcpListener _listener;

    static readonly Regex Japanese = new(@"[\u3040-\u30ff\u4e00-\u9fff]");
    static readonly Regex Kana = new(@"[\u3040-\u30ff]");
    static readonly Dictionary<string, string> Sources = new() { ["en"] = "English", ["ja"] = "Japanese" };

    void Write(string m) => Log?.Invoke(m);

    static string BaseSource(string src) => src.EndsWith(WebSuffix) ? src[..^WebSuffix.Length] : src;

    public void ApplySettings(EngineSettings s)
    {
        Settings = s;
        try
        {
            _engine = Engines.Create(s);
            _queue = new SemaphoreSlim(_engine.Parallelism, _engine.Parallelism);
            EngineError = null;
        }
        catch (InvalidOperationException e)
        {
            _engine = null;
            EngineError = e.Message;
        }
    }

    void Change(string src, string to, string text, string translation)
    {
        lock (_cache)
        {
            if (translation == null) _cache.Remove((src, to, text));
            else _cache[(src, to, text)] = translation;
            _changes.Add((++_seq, src, to, text, translation ?? ""));
            if (_changes.Count > 2000) _changes.RemoveRange(0, 1000);
            File.WriteAllLines(CachePath, _cache.Select(kv => Json(kv.Key, kv.Value)), new UTF8Encoding(false));
        }
    }

    public void Forget(TranslationEntry e)
    {
        Change(e.Source, e.Language, e.Original, null);
        Write(L.T($"Traduction oubliée : elle sera refaite au prochain affichage ({Short(e.Original)})",
                  $"Translation forgotten: it will be redone next time it is shown ({Short(e.Original)})"));
    }

    public void Correct(TranslationEntry e, string correction)
    {
        string path = CorrectionsPath(e.Language);
        string line = e.Original.Replace("\r", "").Replace("\n", "\\n") + "\t" + correction.Replace("\r", "").Replace("\n", "\\n");
        File.AppendAllText(path, (File.Exists(path) ? "" : "# Manual corrections\r\n") + line + "\r\n", new UTF8Encoding(false));
        string clean = Clean(e.Original, correction);
        foreach (var src in new[] { "en", "ja" }) Change(src, e.Language, e.Original, clean);
        Write(L.T($"Correction enregistrée : {Short(e.Original)} → {Short(clean)}", $"Correction saved: {Short(e.Original)} → {Short(clean)}"));
    }

    public async Task<string> Retranslate(TranslationEntry e)
    {
        var engine = _engine ?? throw new InvalidOperationException(EngineError ?? L.T("Aucun moteur de traduction.", "No translation engine."));
        var target = TargetLanguages.Find(e.Language);
        string t = await Translate(engine, e.Source, target, e.Original, Context(e.Source, target.Code, e.Original));
        Change(e.Source, e.Language, e.Original, t);
        Translated?.Invoke(e with { Translation = t });
        return t;
    }

    List<(string text, string translation)> Context(string src, string to, string text)
    {
        if (text.Length < 12) return new();
        lock (_history)
            return _history
                .Where(h => h.src == src && h.to == to && h.text != text && h.text.Length >= 12 && DateTime.Now - h.when < TimeSpan.FromSeconds(90))
                .TakeLast(3).Select(h => (h.text, h.translation)).ToList();
    }

    void Remember(string src, string to, string text, string translation)
    {
        lock (_history)
        {
            _history.Add((DateTime.Now, src, to, text, translation));
            if (_history.Count > 20) _history.RemoveAt(0);
        }
    }

    public void ClearCache()
    {
        lock (_cache)
        {
            string language = Settings.Language;
            if (File.Exists(CachePath)) File.Copy(CachePath, CachePath + ".bak", true);
            foreach (var key in _cache.Keys.Where(k => k.Item2 == language).ToList()) _cache.Remove(key);
            File.WriteAllLines(CachePath, _cache.Select(kv => Json(kv.Key, kv.Value)), new UTF8Encoding(false));
            LoadCorrections();
        }
    }

    public void Start()
    {
        Directory.CreateDirectory(DataFolder);
        if (!File.Exists(GlossaryPath))
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("glossary.md")!;
            using var f = File.Create(GlossaryPath);
            s.CopyTo(f);
        }
        if (!File.Exists(CorrectionsPath("fr")))
            File.WriteAllText(CorrectionsPath("fr"),
                "# Manual corrections, applied before any automatic translation.\r\n" +
                "# One per line: original text<TAB>wanted translation   (\\n = line break)\r\n" +
                "# Other languages: corrections.<code>.tsv (e.g. corrections.es.tsv).\r\n" +
                "# After editing: restart BA Traduction, then the game.\r\n", new UTF8Encoding(false));
        LoadCache();
        ApplySettings(Settings);
        _listener = new TcpListener(IPAddress.Loopback, Port);
        _listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    void LoadCache()
    {
        bool changed = false;
        if (File.Exists(CachePath))
            foreach (var line in File.ReadLines(CachePath))
            {
                try
                {
                    using var d = JsonDocument.Parse(line);
                    var r = d.RootElement;
                    string src = r.GetProperty("from").GetString();
                    string to = r.TryGetProperty("to", out var t) ? t.GetString() : "fr";
                    string text = r.GetProperty("text").GetString();
                    bool legacy = !r.TryGetProperty("translation", out var tr);
                    string translation = legacy ? r.GetProperty("fr").GetString() : tr.GetString();
                    string clean = Clean(text, translation);
                    changed |= legacy || clean != translation;
                    _cache[(src, to, text)] = clean;
                }
                catch (Exception) { }
            }
        if (changed)
            File.WriteAllLines(CachePath, _cache.Select(kv => Json(kv.Key, kv.Value)), new UTF8Encoding(false));
        LoadCorrections();
    }

    void LoadCorrections()
    {
        foreach (var language in TargetLanguages.All.Select(l => l.Code))
        {
            string path = CorrectionsPath(language);
            if (!File.Exists(path)) continue;
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("#") || !line.Contains('\t')) continue;
                var p = line.Split('\t', 2);
                foreach (var src in new[] { "en", "ja" })
                    _cache[(src, language, p[0].Replace("\\n", "\n"))] = p[1].Replace("\\n", "\n");
            }
        }
    }

    static string Json((string src, string to, string text) key, string translation) =>
        JsonSerializer.Serialize(new Dictionary<string, string> { ["from"] = key.src, ["to"] = key.to, ["text"] = key.text, ["translation"] = translation },
                                 new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    void Store((string, string, string) key, string translation)
    {
        lock (_cache)
        {
            _cache[key] = translation;
            File.AppendAllText(CachePath, Json(key, translation) + "\n", new UTF8Encoding(false));
        }
    }

    public static string Clean(string text, string translation)
    {
        string nl = new[] { "\n\r", "\r\n", "\n", "\r" }.FirstOrDefault(text.Contains);
        if (!text.Contains('\\'))
        {
            translation = Regex.Replace(translation, @"(\\[nr])+", nl != null ? "\n" : " ").Replace("\\", "");
            translation = Regex.Replace(translation, " {2,}", " ");
        }
        var lines = Regex.Split(translation, "\n\r|\r\n|\n|\r").Select(l => l.Trim());
        translation = nl != null ? string.Join(nl, lines) : string.Join(" ", lines.Where(l => l.Length > 0));
        return text == text.Trim() ? translation.Trim() : translation;
    }

    string SystemPrompt(string src, TargetLanguage target)
    {
        string glossary = File.Exists(GlossaryPath) ? File.ReadAllText(GlossaryPath) : "";
        string from = Sources.GetValueOrDefault(BaseSource(src), "the source language");
        string to = target.PromptName;
        string common =
            $"- Reply ONLY with the {to} translation: no added quotes, no explanation, no notes.\n" +
            "- Never write backslashes or escape sequences.\n" +
            $"- Never transliterate a sentence into romaji: always translate its meaning into {to}.\n";
        if (src.EndsWith(WebSuffix))
            return
                $"You translate the text of a web page from {from} into {to}.\n" +
                "Rules:\n" + common +
                $"- Translate everything: the reply must contain no {from} text, except proper names with no established translation.\n" +
                "- Keep dates, times, prices, numbers, web addresses and e-mails as they are.\n" +
                "- Names of artists, bands, works and venues: use the official Latin-script spelling if one exists, otherwise transliterate.\n" +
                "- Short labels (buttons, menus, tabs) must stay short.\n" +
                $"- Write times as 10:00 and dates the way {to} does, with no word from any other language.\n" +
                (target.Code == "fr"
                    ? "Ticketing vocabulary (concert and event sites), with the French wording to use:\n" +
                      "発売 = mise en vente ; 一般発売 = vente générale ; 先行 = prévente ; 抽選 = tirage au sort ; 先着 = premier arrivé, premier servi ; " +
                      "受付 = inscriptions / réservations ; 受付中 = inscriptions ouvertes ; 受付期間 = période d'inscription ; 当落発表 = annonce des résultats ; " +
                      "公演 = représentation / concert ; 開場 = ouverture des portes ; 開演 = début du spectacle ; 会場 = salle ; 席種 = catégorie de place ; " +
                      "指定席 = place numérotée ; 自由席 = placement libre ; 立見 = debout ; 枚数制限 = nombre de billets limité ; 予定枚数終了 = quota atteint ; " +
                      "完売 = complet ; 電子チケット = billet électronique ; 発券 = retrait des billets ; 払戻 = remboursement ; 公式 = officiel.\n"
                    : $"Ticketing vocabulary (concert and event sites). Each Japanese term is followed by its meaning in English; " +
                      $"write that meaning in {to}" + (target.Code == "en" ? "" : ", never the English words themselves") + ":\n" +
                      "発売 = on sale; 一般発売 = general sale; 先行 = pre-sale; 抽選 = lottery; 先着 = first come, first served; " +
                      "受付 = applications / bookings; 受付中 = applications open; 受付期間 = application period; 当落発表 = results announcement; " +
                      "公演 = performance / concert; 開場 = doors open; 開演 = show starts; 会場 = venue; 席種 = seat category; " +
                      "指定席 = reserved seat; 自由席 = unreserved seating; 立見 = standing; 枚数制限 = ticket limit per person; 予定枚数終了 = allocation sold out; " +
                      "完売 = sold out; 電子チケット = e-ticket; 発券 = ticket issuing; 払戻 = refund; 公式 = official.\n");
        return
            $"You translate the interface and dialogue of the game Blue Archive from {from} into {to}.\n" +
            "Context: the player is \"Sensei\", an adult who supervises high-school girls in the city of Kivotos. " +
            "Dialogue between students is lively and casual; students speak politely to Sensei.\n" +
            "Rules:\n" + common +
            $"- Translate everything: the reply must contain no {from} text.\n" +
            "- Keep the same formatting: same line breaks, same tags such as [FF0000], [-], <color=...>, {0}.\n" +
            "- Interface text (buttons, tabs) must stay very short.\n" +
            "- Names of students and places keep their official English spelling.\n" +
            (target.Code == "fr"
                ? "Glossary to follow:\n" + glossary
                : "- Keep these proper names unchanged: Sensei, Kivotos, Schale, MomoTalk, Abydos, Gehenna, Trinity, " +
                  "Millennium, Hyakkiyako, Red Winter, Shanhaijing, Valkyrie, SRT, Arius, and the students' names.\n" +
                  $"- Translate interface terms (shop, tasks, etc.) into {to} consistently from one line to the next.\n");
    }

    static readonly Regex Prefix = new(@"^\s*(traduction|translation|texte à traduire|text to translate|réponse|answer)\s*[:：]\s*", RegexOptions.IgnoreCase);

    static string Tidy(string text, string translation)
    {
        translation = Prefix.Replace(translation.Trim(), "");
        string quotes = "\"«»“”「」『』";
        if (translation.Length > 2 && quotes.Contains(translation[0]) && quotes.Contains(translation[^1]) &&
            !(text.TrimStart().Length > 0 && quotes.Contains(text.TrimStart()[0])))
            translation = translation[1..^1].Trim();
        return translation;
    }

    static string Problem(string src, TargetLanguage target, string text, string translation)
    {
        src = BaseSource(src);
        if (string.IsNullOrWhiteSpace(translation)) return "Your reply is empty.";
        bool stillJapanese = target.Code.StartsWith("zh") ? Kana.IsMatch(translation) : Japanese.IsMatch(translation);
        if (src == "ja" && stillJapanese)
            return $"Your translation still contains Japanese. Translate the meaning of the whole text into {target.PromptName} (no romaji).";
        int max = (src == "ja" ? 6 : 3) * text.Length + 40;
        if (translation.Length > max)
            return "Your reply is far too long: give only the translation of this text, with no explanation, no note and no context.";
        if (text.Length >= 8 && translation.Length * 6 < text.Length)
            return "Your reply is far too short: translate the whole text.";
        if (Regex.IsMatch(translation, @"(contexte|context|répliques précédentes|previous lines|note\s*:|remarque\s*:|remark\s*:)", RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(text, @"(context|note|remark)", RegexOptions.IgnoreCase))
            return "Do not add notes, remarks or the context: reply only with the translation of the text.";
        return null;
    }

    public async Task<string> Translate(IEngine engine, string src, TargetLanguage target, string text,
                                        List<(string text, string translation)> context = null)
    {
        context ??= new();
        if (engine is IDirectTranslator direct)
            return Clean(text, await direct.TranslateDirect(BaseSource(src), target.Code, text, string.Join("\n", context.Select(c => c.text))));

        string request = context.Count == 0
            ? text
            : "Previous lines, for context only (do not translate them):\n" +
              string.Join("\n", context.Select(c => $"- {c.text} → {c.translation}")) +
              "\n\nText to translate (reply only with its translation):\n" + text;
        string prompt = SystemPrompt(src, target);
        var messages = new List<ChatMessage> { new("user", request) };
        string translation = Tidy(text, await engine.Send(prompt, messages));
        string problem = Problem(src, target, text, translation);
        if (problem != null)
        {
            messages.Add(new("assistant", translation));
            messages.Add(new("user", problem + " Reply only with the translation."));
            translation = Tidy(text, await engine.Send(prompt, messages));
            problem = Problem(src, target, text, translation);
            if (problem != null) throw new InvalidOperationException(L.T("Traduction rejetée par le contrôle qualité : ", "Translation rejected by the quality check: ") + problem);
        }
        return Clean(text, translation);
    }

    public async Task<string> Get(string src, string text, bool web = false)
    {
        var target = TargetLanguages.Find(Settings.Language);
        if (string.IsNullOrWhiteSpace(text) || src == target.Code) return text;
        if (src == "ja" && !Japanese.IsMatch(text)) return text;
        if (web) src += WebSuffix;
        var key = (src, target.Code, text);
        lock (_cache) if (_cache.TryGetValue(key, out var known)) return known;
        var engine = _engine ?? throw new InvalidOperationException(EngineError ?? L.T("Aucun moteur de traduction.", "No translation engine."));
        var queue = _queue;
        await queue.WaitAsync();
        try
        {
            lock (_cache) if (_cache.TryGetValue(key, out var already)) return already;
            string t = await Translate(engine, src, target, text, web ? null : Context(src, target.Code, text));
            Store(key, t);
            if (!web) Remember(src, target.Code, text, t);
            Translated?.Invoke(new TranslationEntry(src, target.Code, text, t));
            return t;
        }
        finally { queue.Release(); }
    }

    static string Short(string s)
    {
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length > 40 ? s[..40] + "…" : s;
    }

    public async Task<(bool ollama, bool model)> CheckOllama()
    {
        try
        {
            using var d = JsonDocument.Parse(await _http.GetStringAsync($"{Ollama}/api/tags"));
            bool present = d.RootElement.GetProperty("models").EnumerateArray()
                .Any(m => m.GetProperty("name").GetString() == Settings.OllamaModel);
            return (true, present);
        }
        catch { return (false, false); }
    }

    async Task AcceptLoop()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch (ObjectDisposedException) { return; }
            _ = Task.Run(() => Serve(client));
        }
    }

    async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var reader = new StreamReader(stream, Encoding.ASCII, false, 8192, leaveOpen: true);
                string requestLine = await reader.ReadLineAsync();
                while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                var parts = requestLine?.Split(' ');
                if (parts == null || parts.Length < 2 || parts[0] != "GET") { await Respond(stream, 400, ""); return; }

                string target = parts[1];
                int qi = target.IndexOf('?');
                string path = qi < 0 ? target : target[..qi];
                var q = Query(qi < 0 ? "" : target[(qi + 1)..]);
                string src = q.GetValueOrDefault("from", "en");
                switch (path)
                {
                    case "/translate":
                        bool web = (q.GetValueOrDefault("domain") ?? q.GetValueOrDefault("domaine")) == "web";
                        try { await Respond(stream, 200, await Get(src, q.GetValueOrDefault("text", ""), web)); }
                        catch (Exception e) { Write(L.T("Erreur de traduction : ", "Translation error: ") + e.Message); await Respond(stream, 500, "error"); }
                        break;
                    case "/changes":
                        long since = long.TryParse(q.GetValueOrDefault("since", "0"), out var n) ? n : 0;
                        var changes = new StringBuilder();
                        lock (_cache)
                        {
                            changes.Append("#seq\t").Append(_seq).Append('\n');
                            if (since > 0)
                                foreach (var c in _changes.Where(c => c.seq > since && c.src == src && c.to == Settings.Language))
                                    changes.Append(Escape(c.text)).Append('\t').Append(Escape(c.translation)).Append('\n');
                        }
                        await Respond(stream, 200, changes.ToString());
                        break;
                    case "/cache":
                        string language = Settings.Language;
                        var sb = new StringBuilder();
                        lock (_cache)
                            foreach (var kv in _cache.Where(kv => kv.Key.Item1 == src && kv.Key.Item2 == language))
                                sb.Append(Escape(kv.Key.Item3)).Append('\t').Append(Escape(kv.Value)).Append('\n');
                        await Respond(stream, 200, sb.ToString());
                        break;
                    default:
                        await Respond(stream, 404, "not found");
                        break;
                }
            }
            catch (Exception) { }
        }
    }

    static Dictionary<string, string> Query(string query)
    {
        var d = new Dictionary<string, string>();
        foreach (var p in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = p.Split('=', 2);
            d[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
        }
        return d;
    }

    static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

    static async Task Respond(NetworkStream stream, int code, string body)
    {
        byte[] data = Encoding.UTF8.GetBytes(body);
        string header = $"HTTP/1.1 {code} {(code == 200 ? "OK" : "Error")}\r\n" +
                        "Content-Type: text/plain; charset=utf-8\r\n" +
                        $"Content-Length: {data.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
        await stream.WriteAsync(data);
    }

    public void Stop() => _listener?.Stop();
}
