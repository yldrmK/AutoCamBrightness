using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal enum SecondaryTone
{
    Accent,
    Success,
    Danger,
    Neutral
}

internal enum SecondaryGlyph
{
    None,
    Heart,
    DeleteCross
}

internal sealed class SecondaryButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private bool _isPill;
    private SecondaryTone _tone = SecondaryTone.Accent;
    private SecondaryGlyph _glyph = SecondaryGlyph.None;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPill
    {
        get => _isPill;
        set { _isPill = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SecondaryTone Tone
    {
        get => _tone;
        set { _tone = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SecondaryGlyph Glyph
    {
        get => _glyph;
        set { _glyph = value; Invalidate(); }
    }

    public SecondaryButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 38;
        Cursor = Cursors.Hand;
        Font = Theme.Bold(9.75f);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        if (!Enabled)
        {
            _hovered = false;
            _pressed = false;
        }
        SetStyle(ControlStyles.Selectable, Enabled);
        TabStop = Enabled;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!Enabled) return;
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_pressed)
        {
            _pressed = false;
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Enabled && e.KeyCode is Keys.Space or Keys.Enter)
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bg = Parent?.BackColor ?? Theme.Current.WindowBg;
        if (bg == Color.Transparent) bg = Theme.Current.CardBg;
        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (_pressed && Enabled)
        {
            rect.Inflate(-0.8f, -0.6f);
        }

        float radius = _isPill ? rect.Height / 2f : Theme.Sf(this, Theme.RadiusSecondaryButton);

        (Color bgColor, Color fgColor) = _tone switch
        {
            SecondaryTone.Success => (p.SuccessSoft, p.Success),
            SecondaryTone.Danger => (_hovered && Enabled ? p.Danger : p.DangerSoft, _hovered && Enabled ? p.AccentText : p.Danger),
            SecondaryTone.Neutral => (_hovered && Enabled ? p.ChipHover : p.ChipBg, p.TextPrimary),
            _ => (_hovered && Enabled ? p.AccentSoftHover : p.AccentSoft, p.Accent)
        };

        if (!Enabled)
        {
            bgColor = Color.FromArgb(120, p.ChipBg);
            fgColor = p.TextTertiary;
        }

        using (var bgBrush = new SolidBrush(bgColor))
        {
            g.FillRoundedRect(bgBrush, rect, radius);
        }

        float centerY = rect.Y + rect.Height / 2f;

        if (_glyph == SecondaryGlyph.DeleteCross)
        {
            float s = Theme.Sf(this, 4.2f);
            float cx = rect.X + rect.Width / 2f;
            using var pen = new Pen(fgColor, Theme.Sf(this, 1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, cx - s, centerY - s, cx + s, centerY + s);
            g.DrawLine(pen, cx + s, centerY - s, cx - s, centerY + s);
            return;
        }

        using var font = Theme.Bold(9.5f);
        var textSize = g.MeasureString(Text, font);
        bool hasHeart = _glyph == SecondaryGlyph.Heart;
        float iconW = hasHeart ? Theme.Sf(this, 15f) : 0f;
        float gap = hasHeart ? Theme.Sf(this, 7f) : 0f;
        float totalW = iconW + gap + textSize.Width;
        float startX = rect.X + (rect.Width - totalW) / 2f;

        if (hasHeart)
        {
            float heartSize = Theme.Sf(this, 14f);
            DrawHeart(g, new RectangleF(startX, centerY - heartSize / 2f, heartSize, heartSize), fgColor, Theme.Sf(this, 1.7f));
        }

        using var textBrush = new SolidBrush(fgColor);
        g.DrawString(Text, font, textBrush, new PointF(startX + iconW + gap, centerY - textSize.Height / 2f));
    }

    private static void DrawHeart(Graphics g, RectangleF box, Color color, float strokeWidth)
    {
        float x = box.X;
        float y = box.Y;
        float w = box.Width;
        float h = box.Height;

        using var path = new GraphicsPath();
        path.AddBezier(
            x + w * 0.5f, y + h * 0.88f,
            x + w * 0.05f, y + h * 0.58f,
            x + w * 0.05f, y + h * 0.18f,
            x + w * 0.30f, y + h * 0.18f);
        path.AddBezier(
            x + w * 0.30f, y + h * 0.18f,
            x + w * 0.42f, y + h * 0.18f,
            x + w * 0.50f, y + h * 0.32f,
            x + w * 0.50f, y + h * 0.32f);
        path.AddBezier(
            x + w * 0.50f, y + h * 0.32f,
            x + w * 0.58f, y + h * 0.18f,
            x + w * 0.70f, y + h * 0.18f,
            x + w * 0.70f, y + h * 0.18f);
        path.AddBezier(
            x + w * 0.70f, y + h * 0.18f,
            x + w * 0.95f, y + h * 0.18f,
            x + w * 0.95f, y + h * 0.58f,
            x + w * 0.50f, y + h * 0.88f);
        path.CloseFigure();

        using var pen = new Pen(color, strokeWidth) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
    }
}
