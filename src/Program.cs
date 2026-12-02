namespace GtaClipNamer;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        int st = Array.FindIndex(args, a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
        if (st >= 0)
        {
            Environment.ExitCode = SelfTest.Run(st + 1 < args.Length ? args[st + 1] : "selftest");
            return;
        }

        ApplicationConfiguration.Initialize();
        Theme.LoadFonts();
        Theme.ApplyMode(UiSettings.Load().Mode);

        // Lancé à l'ouverture de session par l'installateur : vérifie juste les mises à jour.
        if (args.Any(a => a.Equals("--check-update", StringComparison.OrdinalIgnoreCase)))
        {
            Application.Run(new UpdateNotifierContext());
            return;
        }

        Application.Run(new MainForm());
    }
}
