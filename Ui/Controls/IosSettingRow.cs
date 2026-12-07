using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class IosSettingRow : Control
{
    private string _title = "";
    private string _subtitle = "";
    private string _valueText = "";
    private bool _accentValue;
    private Control? _rightControl;
    private bool _hasDot;
    private Color _dotColor;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title
    {
        get => _title;
        set { _title = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle
    {
        get => _subtitle;
        set
        {
            _subtitle = value ?? "";
            UpdateRecommendedHeight();
            LayoutRightControl();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ValueText
    {
        get => _valueText;
        set { _valueText = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AccentValue
    {
        get => _accentValue;
        set { _accentValue = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasDot
    {
        get => _hasDot;
        set { _hasDot = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor
    {
        get => _dotColor;
        set { _dotColor = value; Invalidate(); }
    }

    public IosSettingRow(Control? rightControl = null)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = Theme.S(this, 48);

        if (rightControl is not null)
        {
            SetRightControl(rightControl);
        }
    }

    public void UpdateRecommendedHeight()
    {
        Height = string.IsNullOrEmpty(_subtitle) ? Theme.S(this, 48) : Theme.S(this, 60);
    }

    public void SetRightControl(Control control)
    {
        if (_rightControl is not null)
        {
            _rightControl.SizeChanged -= OnRightControlSizeChanged;
            Controls.Remove(_rightControl);
        }
        _rightControl = control;
        _rightControl.SizeChanged += OnRightControlSizeChanged;
        Controls.Add(control);
        LayoutRightControl();
    }

    private void OnRightControlSizeChanged(object? sender, EventArgs e)
    {
        LayoutRightControl();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutRightControl();
    }

    private void LayoutRightControl()
    {
        if (_rightControl is null) return;
        int padR = Theme.S(this, 16);
        _rightControl.Location = new Point(
            Width - padR - _rightControl.Width,
            (Height - _rightControl.Height) / 2);
    }

    private bool IsNotFirstVisibleRowInParent()
    {
        if (Parent is null) return false;
        foreach (Control sibling in Parent.Controls)
        {
            if (sibling != this && sibling.Visible && sibling.Top < Top)
            {
                return true;
            }
        }
        return false;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        bool drawTopSep = IsNotFirstVisibleRowInParent() || Parent is Panel { Parent: RoundedCard };
        bool fullSep = !IsNotFirstVisibleRowInParent() && Parent is Panel { Parent: RoundedCard };
        RoundedCard.PaintChildInCard(e.Graphics, this, Theme.Current.CardBg, drawTopSep, fullSep);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        float leftX = Theme.Sf(this, 16f);
        float padR = Theme.Sf(this, 16f);
        if (_hasDot)
        {
            float dotSize = Theme.Sf(this, 10f);
            Color dot = _dotColor.IsEmpty ? p.Accent : _dotColor;
            using var dotBrush = new SolidBrush(dot);
            g.FillEllipse(dotBrush, leftX, (Height - dotSize) / 2f, dotSize, dotSize);
            leftX += Theme.Sf(this, 20f);
        }

        float rightLimit = _rightControl is not null
            ? _rightControl.Left - Theme.Sf(this, 12f)
            : Width - padR;

        if (!string.IsNullOrEmpty(_valueText) && _rightControl is null)
        {
            using var valFont = Theme.Font(9.5f, _accentValue ? FontStyle.Bold : FontStyle.Regular);
            var valSz = g.MeasureString(_valueText, valFont);
            using var valBrush = new SolidBrush(_accentValue ? p.Accent : p.TextSecondary);
            g.DrawString(_valueText, valFont, valBrush, new PointF(Width - padR - valSz.Width, (Height - valSz.Height) / 2f));
            rightLimit = Width - padR - Theme.Sf(this, 10f) - valSz.Width;
        }

        float textW = Math.Max(Theme.Sf(this, 40f), rightLimit - leftX);
        using var titleFont = Theme.Font(9.75f, FontStyle.Regular);
        using var titleBrush = new SolidBrush(p.TextPrimary);
        using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        if (string.IsNullOrEmpty(_subtitle))
        {
            var tRect = new RectangleF(leftX, 0f, textW, Height);
            sf.LineAlignment = StringAlignment.Center;
            g.DrawString(_title, titleFont, titleBrush, tRect, sf);
        }
        else
        {
            using var subFont = Theme.Font(8.25f);
            using var subBrush = new SolidBrush(p.TextSecondary);
            float titleH = titleFont.GetHeight(g) + 2f;
            float subH = subFont.GetHeight(g) + 2f;
            float totalH = titleH + subH + Theme.Sf(this, 2f);
            float startY = Math.Max(Theme.Sf(this, 4f), (Height - totalH) / 2f);
            g.DrawString(_title, titleFont, titleBrush, new RectangleF(leftX, startY, textW, titleH), sf);
            g.DrawString(_subtitle, subFont, subBrush, new RectangleF(leftX, startY + titleH + Theme.Sf(this, 2f), textW, subH), sf);
        }
    }
}
