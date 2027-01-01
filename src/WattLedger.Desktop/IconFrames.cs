namespace WattLedger.Desktop;

// Matches the offline rendering in tools/render-aniterial.mjs.
internal static class IconFrames
{
    public const int Size = 96;
    public const int Count = 48;
    public const int Rate = 60;
    public static int X(int frame) => frame % 8 * Size;
    public static int Y(int frame) => frame / 8 * Size;
}

// UI-thread only. Keep a few recent sheets, not one per app icon or ledger row.
internal sealed class IconCache<T>(Func<string, T> load)
{
    private readonly Queue<(string Name, T Value)> _recent = new();

    public T Get(string name)
    {
        foreach (var entry in _recent)
            if (entry.Name == name) return entry.Value;
        var value = load(name);
        if (_recent.Count == 3) _recent.Dequeue();
        _recent.Enqueue((name, value));
        return value;
    }
}
