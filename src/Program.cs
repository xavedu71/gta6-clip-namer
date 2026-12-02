namespace GtaClipNamer;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Theme.LoadFonts();

        // Lancé à l'ouverture de session par l'installateur : vérifie juste les mises à jour.
        if (args.Any(a => a.Equals("--check-update", StringComparison.OrdinalIgnoreCase)))
        {
            Application.Run(new UpdateNotifierContext());
            return;
        }

        Application.Run(new MainForm());
    }
}
