using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using WattLedger.Core.Processes;

namespace WattLedger.Desktop;

/// <summary>One local category override per recorded executable, using the recorder's name identity.</summary>
internal sealed class AppTags
{
    private static readonly string[] BuiltIns =
        ["Browsers", "Communication", "Development", "Media", "Productivity", "Games", "System", "Other"];
    private readonly string _path;
    private Dictionary<string, string> _tags = new(StringComparer.OrdinalIgnoreCase);

    public AppTags(string? path = null)
    {
        _path = path ?? ThemePreference.DefaultPath;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(_path))?["appTags"] is not JsonObject tags) return;
            foreach (var (name, value) in tags)
                if (value is JsonValue item && item.TryGetValue<string>(out var tag) && !string.IsNullOrWhiteSpace(tag))
                    _tags[name] = tag;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // An absent or unreadable preference still permits automatic classification.
        }
    }

    public static string Label(string category) => BuiltIns.Contains(category)
        ? AppText.Get(category == "System" ? "System services" : category) : category;

    public string Category(string name) => _tags.TryGetValue(name, out var tag) ? tag : AppCategories.Classify(name);
    public string Tag(string name) => Label(Category(name));

    public IEnumerable<string> Choices => BuiltIns.Concat(_tags.Values).Distinct(StringComparer.OrdinalIgnoreCase).Select(Label);

    // Null removes an override. Commit only after the atomic preferences write succeeds.
    public string? Save(string name, string? input) => SaveMany([name], input);

    public string? SaveMany(IEnumerable<string> names, string? input)
    {
        var updated = new Dictionary<string, string>(_tags, StringComparer.OrdinalIgnoreCase);
        if (input is null)
        {
            foreach (var name in names) updated.Remove(name);
        }
        else
        {
            var text = input.Trim();
            if (text.Length == 0 || text.Any(char.IsControl)) return AppText.Get("Enter a tag name.");
            var category = BuiltIns.FirstOrDefault(key =>
                text.Equals(Label(key), StringComparison.OrdinalIgnoreCase) ||
                text.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? text;
            foreach (var name in names) updated[name] = category;
        }
        try
        {
            var tags = new JsonObject();
            foreach (var (key, value) in updated) tags[key] = value;
            PreferenceFile.Update(_path, "appTags", tags);
            _tags = updated;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppText.Get("Could not save app tag");
        }
    }
}
