namespace HeadsetPilot.Core;

/// <summary>
/// Reprise du canal de contrôle quand Windows signale l'appareil de retour : un essai trop tôt peut échouer.
/// Ces essais ne réclament pas le son, la règle <see cref="ReconnectPolicy.MayPullAudio"/> reste seule juge.
/// </summary>
public static class ControlRetry
{
    public static readonly int[] DelaysSeconds = { 0, 5, 10, 20 };

    public static bool ShouldContinue(bool linked, bool userDisconnected, bool windowsConnected) =>
        !linked && !userDisconnected && windowsConnected;
}
