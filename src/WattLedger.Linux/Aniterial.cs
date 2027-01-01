using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal static class Aniterial
{
    // Shared bitmaps, separate visual instances. All callers run on the UI thread.
    private static readonly Dictionary<string, Bitmap> Images = new();

    private static readonly IconCache<Bitmap> Sheets = new(name =>
    {
        using var stream = AssetLoader.Open(new Uri($"avares://WattLedger.Linux/Aniterial/motion/{name}.png"));
        return new Bitmap(stream);
    });

    internal static Image Icon(string name, int size = 28)
    {
        if (!Images.TryGetValue(name, out var icon))
        {
            using var stream = AssetLoader.Open(new Uri($"avares://WattLedger.Linux/Aniterial/{name}.png"));
            Images[name] = icon = Bitmap.DecodeToWidth(stream, IconFrames.Size);
        }
        var image = new Image
        {
            Source = icon,
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center
        };
        AttachReplay(image, name, icon);
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        return image;
    }

    private static void AttachReplay(Image image, string name, Bitmap still)
    {
        Control? host = null;
        image.AttachedToVisualTree += (_, _) =>
        {
            host = image.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.Classes.Contains("iconHost")) ?? image;
            host.PointerEntered += Enter;
            host.PointerExited += Exit;
        };
        image.DetachedFromVisualTree += (_, _) =>
        {
            if (host is null) return;
            host.PointerEntered -= Enter;
            host.PointerExited -= Exit;
            host = null;
            image.Source = still;
        };

        void Exit(object? sender, PointerEventArgs e) => image.Source = still;

        void Enter(object? sender, PointerEventArgs e)
        {
            if (TopLevel.GetTopLevel(image) is not { } root || !root.Classes.Contains("motion")) return;
            var frame = new CroppedBitmap { Source = Sheets.Get(name), SourceRect = Region(0) };
            image.Source = frame;
            TimeSpan? start = null;
            root.RequestAnimationFrame(Next);

            void Next(TimeSpan now)
            {
                // Pointer exit or a newer replay invalidates this callback.
                if (image.Source != frame) return;
                start ??= now;
                int index = (int)((now - start.Value).TotalSeconds * IconFrames.Rate);
                if (index >= IconFrames.Count || !image.IsEffectivelyVisible || !root.Classes.Contains("motion"))
                {
                    image.Source = still;
                    return;
                }
                frame.SourceRect = Region(index);
                image.InvalidateVisual();
                root.RequestAnimationFrame(Next);
            }
        }
    }

    private static PixelRect Region(int frame) =>
        new(IconFrames.X(frame), IconFrames.Y(frame), IconFrames.Size, IconFrames.Size);
}
