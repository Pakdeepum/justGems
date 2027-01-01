using System.Drawing;
using System.Drawing.Drawing2D;

namespace JustGems.UI;

/// <summary>Draws the panel icon, so the plug-in needs no image file.</summary>
public static class PanelIcon
{
    /// <summary>Returns a small gem icon.</summary>
    public static Icon Create()
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        using var fill = new SolidBrush(Color.DeepSkyBlue);
        using var line = new Pen(Color.White, 1.5f);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        PointF[] outline = [new(8, 5), new(24, 5), new(30, 13), new(16, 29), new(2, 13)];
        graphics.FillPolygon(fill, outline);
        graphics.DrawLine(line, 2, 13, 30, 13);
        graphics.DrawLines(line, [new PointF(8, 5), new PointF(11, 13), new PointF(16, 29), new PointF(21, 13), new PointF(24, 5)]);

        return Icon.FromHandle(bitmap.GetHicon());
    }
}
