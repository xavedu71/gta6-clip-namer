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
        Brand.LoadFonts();   // polices des incrustations vidéo

        // Lancé à l'ouverture de session par l'installateur : vérifie juste les mises à jour.
        if (args.Any(a => a.Equals("--check-update", StringComparison.OrdinalIgnoreCase)))
        {
            Application.Run(new UpdateNotifierContext());
            return;
        }

        // anciens raccourcis supprimés, nouveau logo forcé (une fois par version, en arrière-plan)
        var t = new Thread(ShortcutFixer.RunOnce) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        Application.Run(new MainForm());
    }
}
