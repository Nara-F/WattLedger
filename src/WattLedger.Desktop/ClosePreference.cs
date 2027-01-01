using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WattLedger.Desktop;

internal enum CloseAction { Tray, Quit }

internal sealed class ClosePreference(string? path = null)
{
    private readonly string _path = path ?? ThemePreference.DefaultPath;

    public CloseAction Load()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(_path))?["closeAction"]?.GetValue<string>() == nameof(CloseAction.Quit)
                ? CloseAction.Quit : CloseAction.Tray;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return CloseAction.Tray;
        }
    }

    public void Save(CloseAction action)
    {
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        PreferenceFile.Update(_path, "closeAction", action.ToString());
    }
}
