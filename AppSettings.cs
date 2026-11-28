using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace RADYJKO;

public class CustomEqPreset
{
    public string Name { get; set; } = string.Empty;
    public float[] Gains { get; set; } = new float[12];
}

public class HistoryEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Station { get; set; } = string.Empty;
    public string Track { get; set; } = string.Empty;

    public string DisplayText => $"{Timestamp:yyyy-MM-dd HH:mm} | [{Station}] {Track}";
}

public class UserSettings
{
    public float Volume { get; set; } = 0.75f;
    public string? LastStationUrl { get; set; }
    public bool AutostartEnabled { get; set; } = false;
    public bool ResumeOnStartup { get; set; } = false;
    public bool DarkTheme { get; set; } = true;
    public bool EnableCoverArt { get; set; } = true;
    public bool EnableDiscordRpc { get; set; } = true;
    public bool EnableAutoLeveler { get; set; } = true;
    public bool EnableNightCompressor { get; set; } = false;
    public bool EnableShoppingAutoSearch { get; set; } = true;
    public bool EnableWebRemote { get; set; } = true;
    public int WebRemotePort { get; set; } = 8080;
    public bool AlarmEnabled { get; set; } = false;
    public string AlarmTime { get; set; } = "07:00";
    public string AlarmStationUrl { get; set; } = string.Empty;
    public bool DvrAutoSplitTracks { get; set; } = true;
    public string Language { get; set; } = "PL";
    public WinampSkinType SelectedSkin { get; set; } = WinampSkinType.WinampClassic1998;
    public string CustomChassisHex { get; set; } = "#1A1B26";
    public string CustomLedHex { get; set; } = "#FF2E97";
    public int VisualizerMode { get; set; } = 0; // 0=FFT, 1=Oscilloscope, 2=Eco Off
    public bool IsToolsDrawerOpen { get; set; } = false;
    public bool AlwaysOnTop { get; set; } = false;
    public double WindowOpacity { get; set; } = 1.0;
    public bool EnableEdgeSnap { get; set; } = true;
    public long TotalListeningSeconds { get; set; } = 0;
    public Dictionary<string, long> StationListeningSeconds { get; set; } = new();
    public float[] EqGains { get; set; } = new float[12];
    public List<CustomEqPreset> UserEqPresets { get; set; } = new();
    public List<ScheduledRecording> Schedules { get; set; } = new();
    public List<HistoryEntry> TrackHistory { get; set; } = new();
    public List<HistoryEntry> LikedTracks { get; set; } = new();
    public List<PodcastFeed> PodcastFeeds { get; set; } = new();
}

public static class SettingsManager
{
    private static readonly string AppFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RADYJKO");
    private static readonly string SettingsFile = Path.Combine(AppFolder, "settings_v60.json");
    private static readonly string LegacySettingsFile = Path.Combine(AppFolder, "settings_v53.json");

    public static UserSettings Load()
    {
        try
        {
            string targetFile = File.Exists(SettingsFile) ? SettingsFile : (File.Exists(LegacySettingsFile) ? LegacySettingsFile : string.Empty);
            if (!string.IsNullOrEmpty(targetFile))
            {
                var s = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(targetFile));
                if (s != null)
                {
                    if (s.EqGains == null || s.EqGains.Length != 12) s.EqGains = new float[12];
                    s.UserEqPresets ??= new();
                    s.Schedules ??= new();
                    s.TrackHistory ??= new();
                    s.LikedTracks ??= new();
                    s.StationListeningSeconds ??= new();
                    if (s.PodcastFeeds == null || s.PodcastFeeds.Count == 0)
                        s.PodcastFeeds = PodcastService.GetDefaultFeeds();
                    return s;
                }
            }
        }
        catch { }
        var def = new UserSettings();
        def.PodcastFeeds = PodcastService.GetDefaultFeeds();
        return def;
    }

    public static void Save(UserSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppFolder);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
