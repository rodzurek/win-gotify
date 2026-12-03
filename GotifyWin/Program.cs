namespace GotifyWin;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Only one tray instance. A toast click while the app runs is routed to the
        // running process by the notification toolkit, so a second copy can just exit.
        using var mutex = new Mutex(true, @"Local\GotifyWin-SingleInstance", out var createdNew);
        if (!createdNew)
            return;

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
