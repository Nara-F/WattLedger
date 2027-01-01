using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WattLedger.Desktop;

/// <summary>Only an explicit JSON boolean true permits background process sampling.</summary>
public sealed class RecordingPreference(string? path = null)
{
    public string FilePath { get; } = path ?? ThemePreference.DefaultPath;

    public bool Load() => Read("recordAppUsage");
    public bool LoadUpdateChecks() => Read("checkUpdatesOnStartup");
    public void SaveUpdateChecks(bool enabled) => PreferenceFile.Update(FilePath, "checkUpdatesOnStartup", enabled);
    public bool LoadTrayPreview() => Read("trayHoverPreview");
    public void SaveTrayPreview(bool enabled) => PreferenceFile.Update(FilePath, "trayHoverPreview", enabled);
    public bool LoadStandbyAlerts() => Read("standbyAlerts");
    public void SaveStandbyAlerts(bool enabled) => PreferenceFile.Update(FilePath, "standbyAlerts", enabled);

    private bool Read(string key)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(FilePath))?[key]?.GetValue<bool>() == true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    public void Save(bool enabled) => PreferenceFile.Update(FilePath, "recordAppUsage", enabled);
}

internal static class PreferenceFile
{
    public static void Update(string filePath, string key, JsonNode value)
    {
        JsonObject settings;
        try { settings = JsonNode.Parse(File.ReadAllText(filePath)) as JsonObject ?? new JsonObject(); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            settings = new JsonObject();
        }
        settings[key] = value;
        var path = Path.GetFullPath(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
