namespace HeadsetPilot.Core;

/// <summary>
/// Sur certains appareils (QC35), les services annoncés ne répondent pas et seul le canal direct marche :
/// on le retient pour éviter d'attendre chaque service avant d'y arriver.
/// </summary>
public static class DirectChannelMemory
{
    public static bool TryFirst(string? rememberedDeviceId, string? deviceId) =>
        deviceId != null && rememberedDeviceId == deviceId;
}
