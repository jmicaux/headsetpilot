using HeadsetPilot.Core;
using HeadsetPilot.UI;

namespace HeadsetPilot;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var settings = AppSettings.Load();
        Loc.Language = Loc.Resolve(settings.Language, System.Globalization.CultureInfo.CurrentUICulture.Name);

        using var mutex = new Mutex(true, "HeadsetPilot.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show(Loc.T("HeadsetPilot tourne déjà : regarde dans la zone de notification, près de l'horloge.", "HeadsetPilot is already running: look in the notification area, next to the clock."),
                "HeadsetPilot", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        bool minimized = args.Contains("--minimized");
        var form = new MainForm(settings, minimized);
        Application.Run(form);

        if (form.RestartRequested && Environment.ProcessPath is { } exe)
        {
            // Libéré avant de relancer, sinon la nouvelle instance se croirait en double.
            mutex.ReleaseMutex();
            System.Diagnostics.Process.Start(exe);
        }
    }
}
