using System.Drawing;
using System.Drawing.Drawing2D;

namespace AutoCamBrightness.Ui.Controls;

internal static class GraphicsExtensions
{
    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        float r = Math.Clamp(radius, 0f, Math.Min(bounds.Width, bounds.Height) / 2f);
        if (r <= 0.1f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        float d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRoundedRect(this Graphics g, Brush brush, RectangleF bounds, float radius)
    {
        using var path = CreateRoundedRect(bounds, radius);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedRect(this Graphics g, Pen pen, RectangleF bounds, float radius)
    {
        using var path = CreateRoundedRect(bounds, radius);
        g.DrawPath(pen, path);
    }

    public static void DrawSunGlyph(Graphics g, RectangleF box, Color color, float strokeWidth = 1.9f, bool filledCenter = false)
    {
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;
        float unit = Math.Min(box.Width, box.Height) / 24f;

        float centerR = 4.2f * unit;
        if (filledCenter)
        {
            using var fill = new SolidBrush(color);
            g.FillEllipse(fill, cx - centerR, cy - centerR, centerR * 2f, centerR * 2f);
        }
        else
        {
            using var circlePen = new Pen(color, strokeWidth);
            g.DrawEllipse(circlePen, cx - centerR, cy - centerR, centerR * 2f, centerR * 2f);
        }

        using var rayPen = new Pen(color, strokeWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        float inner = 7.3f * unit;
        float outer = 9.7f * unit;
        for (int i = 0; i < 8; i++)
        {
            double angle = i * (Math.PI / 4.0);
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            g.DrawLine(rayPen, cx + cos * inner, cy + sin * inner, cx + cos * outer, cy + sin * outer);
        }
    }

    public static void DrawMoonGlyph(Graphics g, RectangleF box, Color color, float strokeWidth = 1.9f)
    {
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;
        float r = Math.Min(box.Width, box.Height) * 0.36f;

        using var outer = new GraphicsPath();
        outer.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);

        using var cutout = new GraphicsPath();
        cutout.AddEllipse(cx - r * 0.15f, cy - r * 1.1f, r * 1.85f, r * 1.85f);

        using var region = new Region(outer);
        region.Exclude(cutout);
        using var brush = new SolidBrush(color);
        g.FillRegion(brush, region);
    }
}
