using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PCWattWidget;

public static class TrayIconHelper
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateWattIcon(double totalWatts, bool connected)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.Transparent);

        // Color coding based on wattage load
        Color accentColor = !connected
            ? Color.FromArgb(148, 163, 184) // slate gray
            : totalWatts >= 300
                ? Color.FromArgb(248, 113, 113) // soft red
                : totalWatts >= 150
                    ? Color.FromArgb(251, 191, 36) // amber
                    : Color.FromArgb(56, 189, 248); // cyan/blue

        // Rounded dark badge background
        using (var bgBrush = new SolidBrush(Color.FromArgb(235, 24, 24, 27)))
        using (var borderPen = new Pen(accentColor, 2f))
        using (var path = CreateRoundedRect(new Rectangle(1, 1, size - 3, size - 3), 7))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        string label = !connected
            ? "--"
            : totalWatts >= 999
                ? "999"
                : Math.Round(totalWatts).ToString("0");

        float fontSize = label.Length switch
        {
            >= 3 => 10.5f,
            2 => 12.5f,
            _ => 13.5f
        };

        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        using var unitFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var unitBrush = new SolidBrush(accentColor);

        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Near
        };

        g.DrawString(label, font, textBrush, new RectangleF(0, 3, size, 16), sf);
        g.DrawString("W", unitFont, unitBrush, new RectangleF(0, 18, size, 12), sf);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
