namespace BATraduction;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, "BATraduction-single-instance", out bool first);
        if (!first)
        {
            MessageBox.Show(L.T("BA Traduction est déjà ouvert (regarde près de l'horloge, dans la zone de notification).",
                                "BA Traduction is already open (look next to the clock, in the notification area)."),
                            "BA Traduction", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        ApplicationConfiguration.Initialize();
        var translator = new Translator();
        try { translator.Start(); }
        catch (System.Net.Sockets.SocketException)
        {
            MessageBox.Show(L.T($"Le port {Translator.Port} est déjà utilisé par un autre programme. Ferme-le puis relance BA Traduction.",
                                $"Port {Translator.Port} is already used by another program. Close it, then restart BA Traduction."),
                            "BA Traduction", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Application.Run(new MainForm(translator));
    }
}
