using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace BATraduction;

public record GpuSample(string Name, float Usage, float MemoryUsedMb, float MemoryTotalMb, float Temperature);

public record LoadedModel(string Name, long VramBytes, DateTimeOffset? Expires, long TotalBytes = 0);

public enum DiagnosticLevel { Unknown, Ideal, Fine, Limited, Insufficient }

public record Diagnostic(DiagnosticLevel Level, string Title, string Detail);

public static class AiDiagnostic
{
    const double Gb = 1073741824.0;

    public static Diagnostic Evaluate(GpuSample gpu, long modelSize, LoadedModel loaded, bool local, string modelName)
    {
        if (gpu == null || gpu.MemoryTotalMb <= 0)
            return new(DiagnosticLevel.Unknown, L.T("Évaluation impossible", "Cannot evaluate"),
                L.T("Carte graphique non NVIDIA ou non détectée. Si les traductions sont lentes, passe sur une IA en ligne (Langue et moteur…).",
                    "Non-NVIDIA or undetected graphics card. If translations are slow, switch to an online AI (Language and engine…)."));

        double total = gpu.MemoryTotalMb / 1024.0;
        double needed = modelSize > 0 ? modelSize / Gb * 1.1 + 0.6 : 9.5;
        double usedByModel = loaded != null ? loaded.VramBytes / Gb : 0;
        double free = total - gpu.MemoryUsedMb / 1024.0 + usedByModel;
        string gb = L.T("Go", "GB");
        string model = $"{modelName} (≈ {needed:0.0} {gb})";

        if (!local)
            return total >= needed
                ? new(DiagnosticLevel.Fine, L.T("IA en ligne active — l'IA locale serait possible", "Online AI active — local AI would work too"),
                      L.T($"Ta carte ({total:0.0} Go) peut faire tourner {model} gratuitement : Langue et moteur… → Local (Ollama).",
                          $"Your card ({total:0.0} GB) can run {model} for free: Language and engine… → Local (Ollama)."))
                : new(DiagnosticLevel.Fine, L.T("IA en ligne active — bon choix pour cette carte", "Online AI active — the right choice for this card"),
                      L.T($"Ta carte ({total:0.0} Go) est trop juste pour {model} : garde une IA en ligne.",
                          $"Your card ({total:0.0} GB) is too small for {model}: keep using an online AI."));

        if (total < needed * 0.6)
            return new(DiagnosticLevel.Insufficient, L.T("Puissance insuffisante pour l'IA locale", "Not powerful enough for local AI"),
                L.T($"{total:0.0} Go de VRAM pour un modèle qui en demande {needed:0.0}. Conseillé : une IA en ligne (DeepL gratuit, Gemini, Claude…) dans Langue et moteur….",
                    $"{total:0.0} GB of VRAM for a model that needs {needed:0.0}. Recommended: an online AI (free DeepL, Gemini, Claude…) in Language and engine…."));

        if (total < needed)
            return new(DiagnosticLevel.Limited, L.T("Juste pour ce modèle : traductions lentes", "Tight for this model: slow translations"),
                L.T($"Le modèle ne tient pas entièrement dans {total:0.0} Go et débordera sur la mémoire du PC. Conseillé : une IA en ligne, ou un modèle plus léger (ex. qwen2.5:7b).",
                    $"The model does not fit entirely in {total:0.0} GB and will spill into system memory. Recommended: an online AI, or a lighter model (e.g. qwen2.5:7b)."));

        if (loaded != null && loaded.TotalBytes > 0 && loaded.VramBytes < loaded.TotalBytes * 0.95)
            return new(DiagnosticLevel.Limited, L.T("Le modèle tourne en partie sur le processeur", "The model is partly running on the CPU"),
                L.T($"Seulement {loaded.VramBytes / Gb:0.0} Go sur {loaded.TotalBytes / Gb:0.0} Go sont en VRAM : la mémoire vidéo est trop occupée. Ferme d'autres applications ou passe sur une IA en ligne.",
                    $"Only {loaded.VramBytes / Gb:0.0} GB of {loaded.TotalBytes / Gb:0.0} GB is in VRAM: video memory is too busy. Close other apps or switch to an online AI."));

        if (free < needed)
            return new(DiagnosticLevel.Limited, L.T("Mémoire vidéo très occupée en ce moment", "Video memory very busy right now"),
                L.T($"{Math.Max(0, free):0.0} Go libres pour un modèle de {needed:0.0} Go : risque de lenteurs avec le jeu ouvert. Ferme d'autres applications, ou passe sur une IA en ligne.",
                    $"{Math.Max(0, free):0.0} GB free for a {needed:0.0} GB model: may slow down with the game open. Close other apps, or switch to an online AI."));

        if (gpu.Temperature >= 85)
            return new(DiagnosticLevel.Limited, L.T("Carte graphique très chaude", "Graphics card very hot"),
                L.T($"{gpu.Temperature:0} °C : l'IA locale ajoute de la charge. Vérifie la ventilation, ou passe sur une IA en ligne le temps que ça refroidisse.",
                    $"{gpu.Temperature:0} °C: local AI adds load. Check cooling, or switch to an online AI until it cools down."));

        return total >= needed * 1.5
            ? new(DiagnosticLevel.Ideal, L.T("Idéal pour l'IA locale", "Ideal for local AI"),
                  L.T($"{total:0.0} Go de VRAM, {Math.Max(0, free):0.0} Go disponibles pour {model} : traduction locale rapide et gratuite.",
                      $"{total:0.0} GB of VRAM, {Math.Max(0, free):0.0} GB available for {model}: fast, free local translation."))
            : new(DiagnosticLevel.Fine, L.T("Adapté à l'IA locale", "Suitable for local AI"),
                  L.T($"{total:0.0} Go de VRAM pour {model} : ça fonctionne, mais un jeu gourmand ouvert en même temps peut ralentir les traductions.",
                      $"{total:0.0} GB of VRAM for {model}: it works, but a demanding game running at the same time can slow translations down."));
    }
}

public sealed class GpuMonitor : IDisposable
{
    Process _smi;
    public event Action<GpuSample> Sample;
    public bool Available { get; private set; }

    public void Start()
    {
        string path = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!File.Exists(path)) return;
        try
        {
            _smi = new Process
            {
                StartInfo = new ProcessStartInfo(path,
                    "--query-gpu=name,utilization.gpu,memory.used,memory.total,temperature.gpu --format=csv,noheader,nounits -lms 1000")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                },
                EnableRaisingEvents = true,
            };
            _smi.OutputDataReceived += (_, e) => Parse(e.Data);
            _smi.Start();
            _smi.BeginOutputReadLine();
            Available = true;
        }
        catch (Exception) { Available = false; }
    }

    void Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        var p = line.Split(',').Select(s => s.Trim()).ToArray();
        if (p.Length < 5) return;
        static float N(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        Sample?.Invoke(new GpuSample(p[0], N(p[1]), N(p[2]), N(p[3]), N(p[4])));
    }

    public void Dispose()
    {
        try { if (_smi is { HasExited: false }) _smi.Kill(); } catch (Exception) { }
        _smi?.Dispose();
    }
}

public static class OllamaVram
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    const string Address = "http://127.0.0.1:11434";

    public static async Task<List<LoadedModel>> LoadedModels()
    {
        var list = new List<LoadedModel>();
        try
        {
            using var d = JsonDocument.Parse(await Http.GetStringAsync($"{Address}/api/ps"));
            foreach (var m in d.RootElement.GetProperty("models").EnumerateArray())
            {
                DateTimeOffset? end = m.TryGetProperty("expires_at", out var e) && DateTimeOffset.TryParse(e.GetString(), out var t) ? t : null;
                long vram = m.TryGetProperty("size_vram", out var v) ? v.GetInt64() : 0;
                long total = m.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                list.Add(new LoadedModel(m.GetProperty("name").GetString(), vram, end, total));
            }
        }
        catch (Exception) { }
        return list;
    }

    public static async Task<long> ModelSize(string name)
    {
        try
        {
            using var d = JsonDocument.Parse(await Http.GetStringAsync($"{Address}/api/tags"));
            foreach (var m in d.RootElement.GetProperty("models").EnumerateArray())
                if (m.GetProperty("name").GetString() == name) return m.GetProperty("size").GetInt64();
        }
        catch (Exception) { }
        return 0;
    }

    public static async Task Preload(string model, string keepAlive)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { model, keep_alive = keepAlive });
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            await http.PostAsync($"{Address}/api/generate", new StringContent(body, Encoding.UTF8, "application/json"));
        }
        catch (Exception) { }
    }

    public static async Task<int> Release()
    {
        int n = 0;
        foreach (var m in await LoadedModels())
        {
            var body = JsonSerializer.Serialize(new { model = m.Name, keep_alive = 0 });
            var response = await Http.PostAsync($"{Address}/api/generate", new StringContent(body, Encoding.UTF8, "application/json"));
            if (response.IsSuccessStatusCode) n++;
        }
        return n;
    }
}
