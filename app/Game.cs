using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace BATraduction;

public enum GameState { NotFound, NotInstalled, Enabled, Disabled, OtherDll }

public class Game
{
    public string Name { get; }
    public string SourceLanguage { get; }
    public string Folder { get; set; }

    const string Dll = "XInput1_3.dll";
    const string DllOff = "XInput1_3.dll.off";
    const string Ini = "BAtrad.ini";

    public Game(string name, string sourceLanguage, string folder)
    {
        Name = name;
        SourceLanguage = sourceLanguage;
        Folder = folder;
    }

    string PathOf(string file) => Path.Combine(Folder ?? "", file);

    public static bool IsGameFolder(string folder) =>
        !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, "BlueArchive.exe"));

    static bool IsOurDll(string path)
    {
        try { return Encoding.ASCII.GetString(File.ReadAllBytes(path)).Contains("BAtrad"); }
        catch { return false; }
    }

    public GameState State
    {
        get
        {
            if (!IsGameFolder(Folder)) return GameState.NotFound;
            if (File.Exists(PathOf(Dll))) return IsOurDll(PathOf(Dll)) ? GameState.Enabled : GameState.OtherDll;
            if (File.Exists(PathOf(DllOff))) return GameState.Disabled;
            return GameState.NotInstalled;
        }
    }

    public bool UpdateAvailable
    {
        get
        {
            string f = File.Exists(PathOf(Dll)) ? PathOf(Dll) : PathOf(DllOff);
            if (!File.Exists(f) || !IsOurDll(f)) return false;
            return !File.ReadAllBytes(f).AsSpan().SequenceEqual(EmbeddedDll());
        }
    }

    public bool IsRunning => Process.GetProcessesByName("BlueArchive").Any(p =>
    {
        try { return p.MainModule?.FileName?.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) == true; }
        catch { return true; }
    });

    static byte[] EmbeddedDll()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Dll)!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    void EnsureClosed()
    {
        if (IsRunning) throw new InvalidOperationException(L.T($"Ferme d'abord {Name}.", $"Close {Name} first."));
    }

    public void Install()
    {
        EnsureClosed();
        if (State == GameState.OtherDll)
            File.Move(PathOf(Dll), PathOf("XInput1_3.dll.other.bak"), true);
        if (File.Exists(PathOf(DllOff))) File.Delete(PathOf(DllOff));
        File.WriteAllBytes(PathOf(Dll), EmbeddedDll());
        WriteSettings();
    }

    public static int DelayMs { get; set; } = 800;

    public void WriteSettings()
    {
        if (!IsGameFolder(Folder) || State is GameState.NotInstalled or GameState.NotFound) return;
        File.WriteAllText(PathOf(Ini), $"[BAtrad]\r\nfrom={SourceLanguage}\r\nport={Translator.Port}\r\ndebounce_ms={DelayMs}\r\n",
                          new UTF8Encoding(false));
    }

    public void Enable()
    {
        EnsureClosed();
        File.Move(PathOf(DllOff), PathOf(Dll), true);
    }

    public void Disable()
    {
        EnsureClosed();
        File.Move(PathOf(Dll), PathOf(DllOff), true);
    }

    public void Uninstall()
    {
        EnsureClosed();
        foreach (var f in new[] { Dll, DllOff, Ini })
            if (File.Exists(PathOf(f))) File.Delete(PathOf(f));
    }

    public static string FindJP()
    {
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            string p = Path.Combine(d.RootDirectory.FullName, "YostarGames", "BlueArchive_JP");
            if (IsGameFolder(p)) return p;
        }
        return null;
    }

    public static string FindGlobal()
    {
        var libraries = new List<string>();
        string steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam != null)
        {
            steam = steam.Replace('/', '\\');
            libraries.Add(steam);
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (var line in File.ReadAllLines(vdf))
                {
                    var parts = line.Trim().Split('"', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 && parts[0] == "path") libraries.Add(parts[2].Trim().Replace(@"\\", @"\"));
                }
        }
        foreach (var lib in libraries)
        {
            string p = Path.Combine(lib, "steamapps", "common", "BlueArchive");
            if (IsGameFolder(p)) return p;
        }
        return null;
    }
}
