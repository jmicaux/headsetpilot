using System.Text.Json;

namespace HeadsetPilot;

/// <summary>Réglages enregistrés dans %AppData%\HeadsetPilot\settings.json.</summary>
public sealed class AppSettings
{
    public string? DeviceId { get; set; }
    public string? ServiceKey { get; set; }
    /// <summary>Appareil pour lequel la dernière liaison est passée par le canal RFCOMM direct.</summary>
    public string? DirectChannelDeviceId { get; set; }
    public bool AutoReconnect { get; set; } = true;
    public int ReconnectIntervalSeconds { get; set; } = 5;
    public int ReconnectWindowMinutes { get; set; } = 15;
    public bool ForceAudioOnReconnect { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; } = true;
    public bool VerboseLog { get; set; }
    /// <summary>"fr", "en", ou null pour suivre Windows.</summary>
    public string? Language { get; set; }

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HeadsetPilot");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public void ApplyStartWithWindows()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (StartWithWindows)
                key.SetValue("HeadsetPilot", $"\"{Environment.ProcessPath}\" --minimized");
            else
                key.DeleteValue("HeadsetPilot", throwOnMissingValue: false);
        }
        catch { }
    }
}
