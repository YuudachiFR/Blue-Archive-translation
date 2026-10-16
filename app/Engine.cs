using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using AnthropicBeta = Anthropic.Models.Beta.AnthropicBeta;

namespace BATraduction;

public enum EngineType { Ollama, Claude, OpenAI, DeepL }

public record ChatMessage(string Role, string Content);

public record TranslationEntry(string Source, string Language, string Original, string Translation)
{
    public override string ToString() => Original.ReplaceLineEndings(" ") + "  →  " + Translation.ReplaceLineEndings(" ");
}

public record Provider(string Id, string Name, string Url, string KeySite, string LegacyName)
{
    public override string ToString() => Name;
}

public static class Providers
{
    public const string Custom = "custom";

    public static readonly Provider[] All =
    {
        new("openai", "OpenAI (ChatGPT)", "https://api.openai.com/v1", "platform.openai.com", "OpenAI (ChatGPT)"),
        new("gemini", "Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "aistudio.google.com", "Google Gemini"),
        new("mistral", "Mistral", "https://api.mistral.ai/v1", "console.mistral.ai", "Mistral"),
        new("deepseek", "DeepSeek", "https://api.deepseek.com/v1", "platform.deepseek.com", "DeepSeek"),
        new("xai", "xAI (Grok)", "https://api.x.ai/v1", "console.x.ai", "xAI (Grok)"),
        new("groq", "Groq", "https://api.groq.com/openai/v1", "console.groq.com", "Groq"),
        new("openrouter", L.T("OpenRouter (des centaines de modèles)", "OpenRouter (hundreds of models)"), "https://openrouter.ai/api/v1", "openrouter.ai", "OpenRouter (des centaines de modèles)"),
        new("together", "Together AI", "https://api.together.xyz/v1", "api.together.ai", "Together AI"),
        new("qwen", "Qwen (Alibaba Cloud)", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1", "alibabacloud.com", "Qwen (Alibaba Cloud)"),
        new("moonshot", "Moonshot (Kimi)", "https://api.moonshot.ai/v1", "platform.moonshot.ai", "Moonshot (Kimi)"),
        new("lmstudio", "LM Studio (local)", "http://localhost:1234/v1", "", "LM Studio (local)"),
        new(Custom, L.T("Autre (adresse personnalisée)", "Other (custom address)"), "", "", "Autre (adresse personnalisée)"),
    };

    public static Provider Find(string id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];

    public static string IdFromLegacyName(string name) => All.FirstOrDefault(p => p.LegacyName == name)?.Id ?? Custom;
}

public class ProviderSettings
{
    public string Url { get; set; } = "";
    public string Model { get; set; } = "";
    public string EncryptedKey { get; set; } = "";
    [JsonIgnore] public string Key { get => Secure.Decrypt(EncryptedKey); set => EncryptedKey = Secure.Encrypt(value); }
}

public static class Secure
{
    public static string Encrypt(string s) => string.IsNullOrEmpty(s) ? "" :
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));

    public static string Decrypt(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }
}

public class EngineSettings
{
    public EngineType Type { get; set; } = EngineType.Ollama;
    public string Language { get; set; } = L.French ? "fr" : "en";
    public int DelayMs { get; set; } = 800;
    public string OllamaModel { get; set; } = "qwen2.5:14b";
    public string ClaudeModel { get; set; } = "claude-opus-5-5";
    public string EncryptedClaudeKey { get; set; } = "";
    public string Provider { get; set; } = Providers.All[0].Id;
    public Dictionary<string, ProviderSettings> ProviderSettings { get; set; } = new();
    public string EncryptedDeepLKey { get; set; } = "";

    static string FilePath => Path.Combine(Translator.DataFolder, "engine.json");
    static string LegacyFilePath => Path.Combine(Translator.DataFolder, "moteur.json");

    [JsonIgnore] public string ClaudeKey { get => Secure.Decrypt(EncryptedClaudeKey); set => EncryptedClaudeKey = Secure.Encrypt(value); }
    [JsonIgnore] public string DeepLKey { get => Secure.Decrypt(EncryptedDeepLKey); set => EncryptedDeepLKey = Secure.Encrypt(value); }

    public ProviderSettings For(string id)
    {
        if (!ProviderSettings.TryGetValue(id, out var s))
            ProviderSettings[id] = s = new ProviderSettings { Url = Providers.Find(id).Url };
        return s;
    }

    public static EngineSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(FilePath)) ?? new();
            if (File.Exists(LegacyFilePath))
            {
                var migrated = FromLegacy(File.ReadAllText(LegacyFilePath));
                migrated.Save();
                File.Move(LegacyFilePath, LegacyFilePath + ".bak", true);
                return migrated;
            }
        }
        catch (Exception e) when (e is JsonException or IOException) { }
        return new();
    }

    static EngineSettings FromLegacy(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        string S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var s = new EngineSettings();
        if (r.TryGetProperty("Type", out var t) && t.ValueKind == JsonValueKind.Number) s.Type = (EngineType)t.GetInt32();
        s.Language = S("Langue") ?? s.Language;
        if (r.TryGetProperty("DelaiMs", out var delay) && delay.ValueKind == JsonValueKind.Number) s.DelayMs = delay.GetInt32();
        s.OllamaModel = S("ModeleOllama") ?? s.OllamaModel;
        s.ClaudeModel = S("ModeleClaude") ?? s.ClaudeModel;
        s.EncryptedClaudeKey = S("CleClaudeChiffree") ?? "";
        s.EncryptedDeepLKey = S("CleDeepLChiffree") ?? "";
        if (S("Fournisseur") is string provider) s.Provider = Providers.IdFromLegacyName(provider);
        if (r.TryGetProperty("ReglagesFournisseurs", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var p in all.EnumerateObject())
            {
                string Field(string name) => p.Value.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
                s.ProviderSettings[Providers.IdFromLegacyName(p.Name)] = new ProviderSettings
                {
                    Url = Field("Adresse"), Model = Field("Modele"), EncryptedKey = Field("CleChiffree"),
                };
            }
        if (!string.IsNullOrEmpty(S("ModeleOpenAI")) || !string.IsNullOrEmpty(S("CleOpenAIChiffree")))
        {
            var custom = s.For(Providers.Custom);
            custom.Url = S("AdresseOpenAI") ?? "";
            custom.Model = S("ModeleOpenAI") ?? "";
            custom.EncryptedKey = S("CleOpenAIChiffree") ?? "";
        }
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Translator.DataFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    [JsonIgnore]
    public string Description => Type switch
    {
        EngineType.Claude => $"Claude ({ClaudeModel})",
        EngineType.OpenAI => $"{Providers.Find(Provider).Name} ({For(Provider).Model})",
        EngineType.DeepL => "DeepL",
        _ => $"{L.T("Local", "Local")}, Ollama ({OllamaModel})",
    };
}

public interface IEngine
{
    int Parallelism { get; }
    Task<string> Send(string systemPrompt, IReadOnlyList<ChatMessage> messages);
}

public interface IDirectTranslator
{
    Task<string> TranslateDirect(string source, string target, string text, string context);
}

public static class Engines
{
    public static IEngine Create(EngineSettings s)
    {
        switch (s.Type)
        {
            case EngineType.Claude:
                return new ClaudeEngine(s.ClaudeKey, s.ClaudeModel);
            case EngineType.OpenAI:
                var p = s.For(s.Provider);
                return new OpenAIEngine(p.Url, p.Key, p.Model);
            case EngineType.DeepL:
                return new DeepLEngine(s.DeepLKey);
            default:
                return new OllamaEngine(s.OllamaModel);
        }
    }
}

public class OllamaEngine : IEngine
{
    readonly string _model;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };
    public static string KeepAlive { get; set; } = "10m";
    public OllamaEngine(string model) => _model = model;
    public int Parallelism => 1;

    public async Task<string> Send(string systemPrompt, IReadOnlyList<ChatMessage> messages)
    {
        var list = new List<object> { new { role = "system", content = systemPrompt } };
        list.AddRange(messages.Select(m => (object)new { role = m.Role, content = m.Content }));
        var body = JsonSerializer.Serialize(new { model = _model, stream = false, keep_alive = KeepAlive, options = new { temperature = 0.2 }, messages = list });
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                var response = await Http.PostAsync("http://127.0.0.1:11434/api/chat", new StringContent(body, Encoding.UTF8, "application/json"));
                response.EnsureSuccessStatusCode();
                using var d = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return d.RootElement.GetProperty("message").GetProperty("content").GetString()!.Trim();
            }
            catch (HttpRequestException) when (attempt < 3)
            {
                await Task.Delay(2000 * attempt);
            }
        }
    }
}

public class ClaudeEngine : IEngine
{
    readonly AnthropicClient _client;
    readonly string _model;
    static readonly string[] WithFallback = { "claude-opus-5-5", "claude-opus-5", "claude-fable-5-1", "claude-sonnet-5-5" };

    public ClaudeEngine(string key, string model)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException(L.T("Aucune clé API Claude n'est enregistrée.", "No Claude API key is saved."));
        _client = new AnthropicClient { ApiKey = key };
        _model = model;
    }

    public int Parallelism => 4;

    public async Task<string> Send(string systemPrompt, IReadOnlyList<ChatMessage> messages)
    {
        var p = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 4096,
            System = systemPrompt,
            OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
            Messages = messages.Select(m => new BetaMessageParam
            {
                Role = m.Role == "assistant" ? Role.Assistant : Role.User,
                Content = m.Content,
            }).ToList(),
        };
        if (WithFallback.Contains(_model))
            p = p with
            {
                Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
                Fallbacks = new Default(),
            };
        try
        {
            BetaMessage r = await _client.Beta.Messages.Create(p);
            if (r.StopReason == "refusal") throw new InvalidOperationException(L.T("Claude a refusé de traduire ce texte.", "Claude declined to translate this text."));
            var text = new StringBuilder();
            foreach (var block in r.Content)
                if (block.TryPickText(out BetaTextBlock t)) text.Append(t.Text);
            return text.ToString().Trim();
        }
        catch (AnthropicUnauthorizedException) { throw new InvalidOperationException(L.T("Clé API Claude refusée (401) : vérifie la clé.", "Claude API key rejected (401): check the key.")); }
        catch (AnthropicNotFoundException) { throw new InvalidOperationException(L.T($"Modèle Claude introuvable : {_model}.", $"Claude model not found: {_model}.")); }
        catch (AnthropicRateLimitException) { throw new InvalidOperationException(L.T("Limite de requêtes Claude atteinte (429) : réessaie dans un moment.", "Claude rate limit reached (429): try again in a moment.")); }
        catch (AnthropicApiException e) { throw new InvalidOperationException(L.T("Erreur de l'API Claude : ", "Claude API error: ") + e.Message); }
    }
}

public class OpenAIEngine : IEngine
{
    readonly string _url, _key, _model;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public OpenAIEngine(string url, string key, string model)
    {
        if (string.IsNullOrWhiteSpace(url)) throw new InvalidOperationException(L.T("Aucune adresse d'API n'est enregistrée.", "No API address is saved."));
        if (string.IsNullOrWhiteSpace(model)) throw new InvalidOperationException(L.T("Aucun nom de modèle n'est enregistré.", "No model name is saved."));
        _url = url.Trim().TrimEnd('/');
        _key = key;
        _model = model.Trim();
    }

    public int Parallelism => 4;

    public async Task<string> Send(string systemPrompt, IReadOnlyList<ChatMessage> messages)
    {
        var list = new List<object> { new { role = "system", content = systemPrompt } };
        list.AddRange(messages.Select(m => (object)new { role = m.Role, content = m.Content }));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_url}/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { model = _model, messages = list }), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(_key)) request.Headers.Authorization = new("Bearer", _key);
        var response = await Http.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(L.T("Erreur de l'API", "API error") + $" ({(int)response.StatusCode}): {body[..Math.Min(200, body.Length)]}");
        using var d = JsonDocument.Parse(body);
        return d.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()!.Trim();
    }
}

public class DeepLEngine : IEngine, IDirectTranslator
{
    readonly string _key;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(1) };

    static readonly Dictionary<string, string> Targets = new()
    {
        ["fr"] = "FR", ["en"] = "EN-US", ["es"] = "ES", ["de"] = "DE", ["it"] = "IT", ["pt"] = "PT-BR",
        ["pl"] = "PL", ["ru"] = "RU", ["tr"] = "TR", ["id"] = "ID", ["vi"] = "VI", ["ko"] = "KO",
        ["zh"] = "ZH-HANS", ["zh-TW"] = "ZH-HANT",
    };

    public DeepLEngine(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException(L.T("Aucune clé API DeepL n'est enregistrée.", "No DeepL API key is saved."));
        _key = key.Trim();
    }

    public int Parallelism => 4;

    public Task<string> Send(string systemPrompt, IReadOnlyList<ChatMessage> messages) => throw new NotSupportedException();

    public async Task<string> TranslateDirect(string source, string target, string text, string context)
    {
        string host = _key.EndsWith(":fx") ? "https://api-free.deepl.com" : "https://api.deepl.com";
        string tagged = Regex.Replace(System.Security.SecurityElement.Escape(text),
            @"\[[0-9A-Fa-f]{6}\]|\[-\]|\[[a-z]\]|\{\d+\}", m => $"<x>{m.Value}</x>");
        var body = new Dictionary<string, object>
        {
            ["text"] = new[] { tagged },
            ["source_lang"] = source.ToUpperInvariant(),
            ["target_lang"] = Targets.GetValueOrDefault(target, target.ToUpperInvariant()),
            ["tag_handling"] = "xml",
            ["ignore_tags"] = new[] { "x" },
            ["preserve_formatting"] = true,
        };
        if (!string.IsNullOrWhiteSpace(context)) body["context"] = context;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{host}/v2/translate")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + _key);
        var response = await Http.SendAsync(request);
        string reply = await response.Content.ReadAsStringAsync();
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            throw new InvalidOperationException(L.T("Clé API DeepL refusée (403) : vérifie la clé.", "DeepL API key rejected (403): check the key."));
        if ((int)response.StatusCode == 456)
            throw new InvalidOperationException(L.T("Quota DeepL épuisé pour ce mois (456).", "DeepL quota used up for this month (456)."));
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(L.T("Erreur de l'API DeepL", "DeepL API error") + $" ({(int)response.StatusCode}): {reply[..Math.Min(200, reply.Length)]}");
        using var d = JsonDocument.Parse(reply);
        string result = d.RootElement.GetProperty("translations")[0].GetProperty("text").GetString() ?? "";
        return System.Net.WebUtility.HtmlDecode(Regex.Replace(result, "</?x>", ""));
    }
}
