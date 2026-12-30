using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WattLedger.App;

internal static class TrayIconFactory
{
    public static Icon Create()
    {
        // Keep the native HICON and the Linux LedgerIcon on the same 64-unit grid.
        using var bitmap = new Bitmap(64, 64);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);

        using var body = RoundedRect(new Rectangle(5, 5, 54, 54), 15);
        using var background = new SolidBrush(Color.FromArgb(0x17, 0x23, 0x31));
        graphics.FillPath(background, body);

        using var bolt = new SolidBrush(Color.FromArgb(0x3D, 0xDC, 0x97));
        graphics.FillPolygon(bolt, new[]
        {
            new PointF(38, 9),
            new PointF(18, 35),
            new PointF(30, 35),
            new PointF(27, 55),
            new PointF(47, 27),
            new PointF(34, 27)
        });

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
