using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DetectorIot.Tray;

internal static class IconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    public static Icon CreateStatusIcon(Color color)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var borderBrush = new SolidBrush(Color.FromArgb(24, 34, 52));
            g.FillEllipse(borderBrush, 2, 2, 28, 28);

            using var fillBrush = new SolidBrush(color);
            g.FillEllipse(fillBrush, 5, 5, 22, 22);

            using var shineBrush = new SolidBrush(Color.FromArgb(95, Color.White));
            g.FillEllipse(shineBrush, 9, 8, 9, 6);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
