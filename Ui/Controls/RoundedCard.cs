using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal class RoundedCard : Panel
{
    private int _radius = Theme.RadiusCard;
    private bool _drawRowSeparators;
    private int _separatorLeftInset = 16;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius
    {
        get => _radius;
        set { _radius = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawRowSeparators
    {
        get => _drawRowSeparators;
        set { _drawRowSeparators = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SeparatorLeftInset
    {
        get => _separatorLeftInset;
        set { _separatorLeftInset = value; Invalidate(); }
    }

    public RoundedCard()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    public static void PaintChildInCard(
        Graphics g,
        Control child,
        Color fillBg,
        bool drawTopSeparator = false,
        bool fullWidthSeparator = false)
    {
        // Rectangle fills and the 1 px separator must be pixel-exact: with anti-aliasing the first pixel
        // row/column only gets 50% coverage and the uninitialized (black) buffer shows through as dark lines.
        g.SmoothingMode = SmoothingMode.None;
        var p = Theme.Current;

        RoundedCard? card = null;
        int offsetX = 0;
        int offsetY = 0;
        Control? cur = child;
        while (cur is not null && cur is not RoundedCard)
        {
            offsetX += cur.Left;
            offsetY += cur.Top;
            cur = cur.Parent;
        }
        card = cur as RoundedCard;

        if (card is null)
        {
            using var fallbackBg = new SolidBrush(fillBg);
            g.FillRectangle(fallbackBg, child.ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            return;
        }

        Color outerBg = p.WindowBg;
        float radius = Theme.Sf(card, card.Radius);
        var cardRect = new RectangleF(
            -offsetX + 0.5f,
            -offsetY + 0.5f,
            card.Width - 2f,
            card.Height - 2.5f);

        using (var outerBrush = new SolidBrush(outerBg))
        {
            g.FillRectangle(outerBrush, child.ClientRectangle);
        }

        using var cardPath = GraphicsExtensions.CreateRoundedRect(cardRect, radius);
        var oldClip = g.Clip;
        g.SetClip(cardPath);

        using (var fillBrush = new SolidBrush(fillBg))
        {
            g.FillRectangle(fillBrush, child.ClientRectangle);
        }

        if (drawTopSeparator)
        {
            int sepLeft = fullWidthSeparator
                ? 0
                : Math.Max(0, (int)Math.Round(Theme.Sf(card, card.SeparatorLeftInset)) - offsetX);
            using var sepBrush = new SolidBrush(p.Separator);
            g.FillRectangle(sepBrush, sepLeft, 0, Math.Max(0, child.Width - sepLeft), 1);
        }

        g.Clip = oldClip;

        // Smooth outline (and anti-aliased rounded corners) on top
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var borderPen = new Pen(p.CardBorder, 1f);
        g.DrawPath(borderPen, cardPath);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color outerBg = Parent is not null && Parent.BackColor != Color.Transparent
            ? Parent.BackColor
            : Theme.Current.WindowBg;
        using var bgBrush = new SolidBrush(outerBg);
        e.Graphics.FillRectangle(bgBrush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;
        float radius = Theme.Sf(this, _radius);

        var shadowRect = new RectangleF(1f, 2f, Width - 3f, Height - 3f);
        if (shadowRect.Width > 4 && shadowRect.Height > 4)
        {
            using var shadowBrush = new SolidBrush(p.CardShadow);
            g.FillRoundedRect(shadowBrush, shadowRect, radius);
        }

        var cardRect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2.5f);
        if (cardRect.Width <= 2 || cardRect.Height <= 2) return;

        using (var cardBrush = new SolidBrush(p.CardBg))
        {
            g.FillRoundedRect(cardBrush, cardRect, radius);
        }

        if (_drawRowSeparators && Controls.Count > 1)
        {
            var visibleRows = Controls.Cast<Control>()
                .Where(c => c.Visible && c.Height > 0)
                .OrderBy(c => c.Top)
                .ToList();

            float leftInset = Theme.Sf(this, _separatorLeftInset);
            using var sepPen = new Pen(p.Separator, 1f);
            for (int i = 1; i < visibleRows.Count; i++)
            {
                float y = visibleRows[i].Top;
                g.DrawLine(sepPen, leftInset, y, Width - 2f, y);
            }
        }

        using var borderPen = new Pen(p.CardBorder, 1f);
        g.DrawRoundedRect(borderPen, cardRect, radius);
    }
}
