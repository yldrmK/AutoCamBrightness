using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class PrimaryButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private bool _isMeasuring;
    private bool _showSunIcon = true;
    private float _spinnerAngle;
    private readonly System.Windows.Forms.Timer _spinTimer;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsMeasuring
    {
        get => _isMeasuring;
        set
        {
            if (_isMeasuring == value) return;
            _isMeasuring = value;
            if (value)
            {
                _spinTimer.Start();
                Cursor = Cursors.WaitCursor;
            }
            else
            {
                _spinTimer.Stop();
                Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            }
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowSunIcon
    {
        get => _showSunIcon;
        set { _showSunIcon = value; Invalidate(); }
    }

    public PrimaryButton()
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
        Height = 44;
        Cursor = Cursors.Hand;
        Font = Theme.Bold(10.5f);

        _spinTimer = new System.Windows.Forms.Timer { Interval = 24 };
        _spinTimer.Tick += (_, _) =>
        {
            _spinnerAngle = (_spinnerAngle + 18f) % 360f;
            Invalidate();
        };
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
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
        if (bg == Color.Transparent) bg = Theme.Current.WindowBg;
        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        var rect = new RectangleF(1f, 1f, Width - 2f, Height - 3f);
        if (_pressed && Enabled)
        {
            rect.Inflate(-1f, -0.5f);
        }

        Color fill = !Enabled || _isMeasuring
            ? Color.FromArgb(198, p.Accent)
            : _pressed ? p.AccentPressed
            : _hovered ? p.AccentHover
            : p.Accent;

        float radius = Theme.Sf(this, Theme.RadiusButton);
        using (var shadow = new SolidBrush(p.AccentSoft))
        {
            g.FillRoundedRect(shadow, new RectangleF(rect.X, rect.Y + Theme.Sf(this, 2f), rect.Width, rect.Height), radius);
        }
        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillRoundedRect(bgBrush, rect, radius);
        }

        using var font = Theme.Bold(10.5f);
        var textSize = g.MeasureString(Text, font);
        bool hasIcon = _isMeasuring || _showSunIcon;
        float iconW = hasIcon ? Theme.Sf(this, 18f) : 0f;
        float gap = hasIcon ? Theme.Sf(this, 8f) : 0f;
        float totalW = iconW + gap + textSize.Width;
        float startX = rect.X + (rect.Width - totalW) / 2f;
        float centerY = rect.Y + rect.Height / 2f;

        if (_isMeasuring)
        {
            float spinSize = Theme.Sf(this, 15f);
            var spinRect = new RectangleF(startX + 1f, centerY - spinSize / 2f, spinSize, spinSize);
            float stroke = Theme.Sf(this, 2.2f);
            using var trackPen = new Pen(Color.FromArgb(90, p.AccentText), stroke);
            g.DrawEllipse(trackPen, spinRect);
            using var arcPen = new Pen(p.AccentText, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arcPen, spinRect, _spinnerAngle, 110f);
        }
        else if (_showSunIcon)
        {
            float sunSize = Theme.Sf(this, 17f);
            var sunRect = new RectangleF(startX, centerY - sunSize / 2f, sunSize, sunSize);
            GraphicsExtensions.DrawSunGlyph(g, sunRect, p.AccentText, Theme.Sf(this, 1.8f), filledCenter: false);
        }

        using var textBrush = new SolidBrush(p.AccentText);
        g.DrawString(Text, font, textBrush, new PointF(startX + iconW + gap, centerY - textSize.Height / 2f));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _spinTimer.Dispose();
        base.Dispose(disposing);
    }
}
