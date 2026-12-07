using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class RoundedBadge : Control
{
    private bool _isSuccessTone;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSuccessTone
    {
        get => _isSuccessTone;
        set { _isSuccessTone = value; Invalidate(); }
    }

    public RoundedBadge()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bgColor = Parent is not null && Parent.BackColor != Color.Transparent
            ? Parent.BackColor
            : Theme.Current.CardBg;
        using var bg = new SolidBrush(bgColor);
        e.Graphics.FillRectangle(bg, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color fill = _isSuccessTone ? p.SuccessSoft : p.AccentSoft;
        Color fgColor = _isSuccessTone ? p.Success : p.Accent;
        using (var bg = new SolidBrush(fill))
        {
            g.FillRoundedRect(bg, rect, rect.Height / 2f);
        }

        using var font = Theme.Bold(8.75f);
        using var fg = new SolidBrush(fgColor);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Text, font, fg, rect, sf);
    }
}
