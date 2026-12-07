using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class LuxMeterBar : Control
{
    private double _lux;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Lux
    {
        get => _lux;
        set { _lux = Math.Max(0.0, value); Invalidate(); }
    }

    public LuxMeterBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 8;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var bg = new SolidBrush(Theme.Current.CardBg);
        e.Graphics.FillRectangle(bg, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;

        var track = new RectangleF(0f, 0f, Width - 1f, Height - 1f);
        if (track.Width <= 4 || track.Height <= 2) return;

        using (var trackBrush = new SolidBrush(p.BarTrack))
        {
            g.FillRoundedRect(trackBrush, track, track.Height / 2f);
        }

        float pct = _lux <= 0.01 ? 0.06f : Math.Clamp((float)(_lux / 350.0), 0.06f, 1.0f);
        var fill = new RectangleF(0f, 0f, Math.Max(track.Height, track.Width * pct), track.Height);

        using var fillPath = GraphicsExtensions.CreateRoundedRect(fill, track.Height / 2f);
        using var grad = new LinearGradientBrush(
            new RectangleF(0f, 0f, Math.Max(10f, track.Width), track.Height),
            p.LuxGradStart,
            p.LuxGradEnd,
            LinearGradientMode.Horizontal);
        grad.InterpolationColors = new ColorBlend
        {
            Colors = [p.LuxGradStart, p.LuxGradMid, p.LuxGradEnd],
            Positions = [0f, 0.45f, 1f]
        };
        g.FillPath(grad, fillPath);
    }
}
