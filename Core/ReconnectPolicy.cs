namespace HeadsetPilot.Core;

/// <summary>Règles de reconnexion, sans dépendance Windows pour être testables.</summary>
public static class ReconnectPolicy
{
    /// <summary>L'application a-t-elle le droit d'appeler l'appareil de sa propre initiative ?</summary>
    public static bool MayCallDevice(bool autoReconnect, bool paused, bool userDisconnected, bool sentAway) =>
        autoReconnect && !paused && !userDisconnected && !sentAway;

    /// <summary>Après une liaison non demandée par l'utilisateur, peut-on ramener le son sur ce PC ?</summary>
    public static bool MayPullAudio(bool forceAudio, bool autoReconnect, bool paused, bool userDisconnected, bool sentAway) =>
        forceAudio && MayCallDevice(autoReconnect, paused, userDisconnected, sentAway);

    /// <summary>Texte d'état quand l'appareil n'est pas relié : il ne décrit que ce qui se passe vraiment.</summary>
    public static string Describe(bool userDisconnected, bool paused, bool sentAway, bool calling)
    {
        if (userDisconnected) return Loc.T("déconnecté à ta demande", "disconnected at your request");
        if (paused) return Loc.T("non relié, reconnexion automatique suspendue", "not connected, automatic reconnection paused");
        if (sentAway) return Loc.T("non relié, son envoyé vers un autre appareil", "not connected, audio sent to another device");
        return calling ? Loc.T("non relié, reconnexion automatique en cours", "not connected, automatic reconnection running") : Loc.T("non relié", "not connected");
    }
}
