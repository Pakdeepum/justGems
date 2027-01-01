using System.Drawing;
using System.Drawing.Drawing2D;

namespace JustGems.Nodes;

/// <summary>Draws the 24 x 24 component icons, so no image files are needed.</summary>
public static class NodeIcons
{
    /// <summary>A gem seen from the side.</summary>
    public static Bitmap Gem()
    {
        return Draw(graphics => DrawGem(graphics, 0));
    }

    /// <summary>A gem between two prongs.</summary>
    public static Bitmap Prongs()
    {
        return Draw(graphics =>
        {
            DrawGem(graphics, 0);
            using var metal = new Pen(Color.Goldenrod, 3);
            graphics.DrawLines(metal, [new PointF(3, 3), new PointF(3, 15), new PointF(9, 22)]);
            graphics.DrawLines(metal, [new PointF(21, 3), new PointF(21, 15), new PointF(15, 22)]);
        });
    }

    /// <summary>A gem above two rails.</summary>
    public static Bitmap Rails()
    {
        return Draw(graphics =>
        {
            DrawGem(graphics, -2);
            using var metal = new Pen(Color.Goldenrod, 3);
            graphics.DrawLine(metal, 3, 14, 21, 14);
            graphics.DrawLine(metal, 7, 20, 17, 20);
        });
    }

    /// <summary>A plain ring.</summary>
    public static Bitmap Ring()
    {
        return Draw(graphics =>
        {
            using var metal = new Pen(Color.Goldenrod, 4);
            graphics.DrawEllipse(metal, 4, 4, 16, 16);
        });
    }

    /// <summary>Creates the image and draws on it.</summary>
    private static Bitmap Draw(Action<Graphics> draw)
    {
        var bitmap = new Bitmap(24, 24);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        draw(graphics);

        return bitmap;
    }

    /// <summary>Draws the gem, moved down by a number of pixels.</summary>
    private static void DrawGem(Graphics graphics, float down)
    {
        using var fill = new SolidBrush(Color.DeepSkyBlue);
        using var line = new Pen(Color.White, 1);
        graphics.FillPolygon(fill, [new PointF(7, 4 + down), new PointF(17, 4 + down), new PointF(21, 9 + down), new PointF(12, 20 + down), new PointF(3, 9 + down)]);
        graphics.DrawLine(line, 3, 9 + down, 21, 9 + down);
        graphics.DrawLines(line, [new PointF(9, 9 + down), new PointF(12, 20 + down), new PointF(15, 9 + down)]);
    }
}
