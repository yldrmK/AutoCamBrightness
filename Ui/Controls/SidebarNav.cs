using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class SidebarNav : Control
{
    private readonly record struct NavItem(AppPage Page, string Label);

    private NavItem[] _items = [];
    private AppPage _selectedPage = AppPage.Brightness;
    private int _hoverIndex = -1;
    private string _sectionLabel = "";
    private string _footerLine1 = "";
    private string _footerLine2 = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppPage SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (_selectedPage == value) return;
            _selectedPage = value;
            Invalidate();
        }
    }

    public event Action<AppPage>? PageSelected;

    public SidebarNav()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        Width = 224;
        Cursor = Cursors.Hand;
        ApplyLocalization();
    }

    public void ApplyLocalization()
    {
        _sectionLabel = I18n.T("CONTROL", "KONTROL");
        _items =
        [
            new(AppPage.Brightness, I18n.T("Brightness", "Parlaklık")),
            new(AppPage.Calibration, I18n.T("Calibration", "Kalibrasyon")),
            new(AppPage.Schedule, I18n.T("Schedule", "Zamanlama")),
            new(AppPage.Advanced, I18n.T("Advanced", "Gelişmiş")),
            new(AppPage.About, I18n.T("About", "Hakkında"))
        ];
        _footerLine1 = I18n.T("Stays by the clock when closed", "Kapatınca saatin yanında kalır");
        _footerLine2 = I18n.T("Measuring: scheduled tasks", "Ölçüm: zamanlanmış görev");
        Invalidate();
    }

    private Rectangle GetItemRect(int index)
    {
        int padX = Theme.S(this, 12);
        int startY = Theme.S(this, 38);
        int itemH = Theme.S(this, 42);
        int gap = Theme.S(this, 4);
        return new Rectangle(padX, startY + index * (itemH + gap), Width - padX * 2 - 1, itemH);
    }

    private int HitTestItem(Point pt)
    {
        for (int i = 0; i < _items.Length; i++)
        {
            if (GetItemRect(i).Contains(pt)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = HitTestItem(e.Location);
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int idx = HitTestItem(e.Location);
        if (idx >= 0)
        {
            Focus();
            SelectIndex(idx);
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Length == 0) return;
        int cur = Array.FindIndex(_items, i => i.Page == _selectedPage);
        if (e.KeyCode == Keys.Down)
        {
            SelectIndex((cur + 1) % _items.Length);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            SelectIndex((cur - 1 + _items.Length) % _items.Length);
            e.Handled = true;
        }
    }

    private void SelectIndex(int index)
    {
        if (index < 0 || index >= _items.Length) return;
        var page = _items[index].Page;
        if (_selectedPage != page)
        {
            _selectedPage = page;
            Invalidate();
            PageSelected?.Invoke(page);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        using (var bg = new SolidBrush(p.SidebarBg))
        {
            g.FillRectangle(bg, ClientRectangle);
        }

        using (var sepPen = new Pen(p.Separator, 1f))
        {
            g.DrawLine(sepPen, Width - 1, 0, Width - 1, Height);
        }

        using (var secFont = Theme.Bold(8.25f))
        using (var secBrush = new SolidBrush(p.TextTertiary))
        {
            g.DrawString(_sectionLabel, secFont, secBrush, new PointF(Theme.Sf(this, 20f), Theme.Sf(this, 16f)));
        }

        using var itemFont = Theme.Font(10.25f, FontStyle.Regular);
        using var activeFont = Theme.Bold(10.25f);
        float navRadius = Theme.Sf(this, Theme.RadiusNavItem);
        float iconSize = Theme.Sf(this, 26f);

        for (int i = 0; i < _items.Length; i++)
        {
            var item = _items[i];
            var rect = GetItemRect(i);
            bool isActive = item.Page == _selectedPage;
            bool isHover = i == _hoverIndex && !isActive;

            if (isActive)
            {
                using var activeBrush = new SolidBrush(p.SidebarItemActive);
                g.FillRoundedRect(activeBrush, rect, navRadius);
            }
            else if (isHover)
            {
                using var hoverBrush = new SolidBrush(p.SidebarItemHover);
                g.FillRoundedRect(hoverBrush, rect, navRadius);
            }

            var iconCircle = new RectangleF(rect.X + Theme.Sf(this, 10f), rect.Y + (rect.Height - iconSize) / 2f, iconSize, iconSize);
            Color circleColor = isActive
                ? p.NavIconActiveBg
                : item.Page switch
                {
                    AppPage.Brightness => p.NavIconBrightness,
                    AppPage.Calibration => p.NavIconCalibration,
                    AppPage.Schedule => p.NavIconSchedule,
                    AppPage.Advanced => p.NavIconAdvanced,
                    _ => p.NavIconAbout
                };

            using (var circleBrush = new SolidBrush(circleColor))
            {
                g.FillEllipse(circleBrush, iconCircle);
            }

            DrawNavGlyph(g, item.Page, iconCircle, p.SidebarItemActiveText);

            float textPad = Theme.Sf(this, 11f);
            var textRect = new RectangleF(iconCircle.Right + textPad, rect.Y, rect.Right - iconCircle.Right - Theme.Sf(this, 14f), rect.Height);
            using var textBrush = new SolidBrush(isActive ? p.SidebarItemActiveText : p.TextPrimary);
            using var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(item.Label, isActive ? activeFont : itemFont, textBrush, textRect, sf);
        }

        int footerMinH = Theme.S(this, 320);
        if (Height > footerMinH)
        {
            float pad12 = Theme.Sf(this, 12f);
            float footH = Theme.Sf(this, 56f);
            var footerRect = new RectangleF(pad12, Height - footH - Theme.Sf(this, 14f), Width - pad12 * 2f - 1f, footH);
            float footRadius = Theme.Sf(this, 14f);
            using (var cardBrush = new SolidBrush(p.CardBg))
            {
                g.FillRoundedRect(cardBrush, footerRect, footRadius);
            }
            using (var borderPen = new Pen(p.CardBorder, 1f))
            {
                g.DrawRoundedRect(borderPen, footerRect, footRadius);
            }

            float dotSize = Theme.Sf(this, 8f);
            float glowSize = Theme.Sf(this, 14f);
            float dotX = footerRect.X + pad12;
            float dotCY = footerRect.Y + footerRect.Height / 2f;
            using (var glowBrush = new SolidBrush(p.StatusDotGlow))
            {
                g.FillEllipse(glowBrush, dotX - (glowSize - dotSize) / 2f, dotCY - glowSize / 2f, glowSize, glowSize);
            }
            using (var dotBrush = new SolidBrush(p.ToggleOn))
            {
                g.FillEllipse(dotBrush, dotX, dotCY - dotSize / 2f, dotSize, dotSize);
            }

            using var footFont = Theme.Font(8.25f);
            using var footBrush = new SolidBrush(p.TextSecondary);
            float lineH = footFont.GetHeight(g);
            float totalTextH = lineH * 2f + Theme.Sf(this, 2f);
            float textTop = footerRect.Y + (footerRect.Height - totalTextH) / 2f;
            float textX = dotX + Theme.Sf(this, 16f);
            g.DrawString(_footerLine1, footFont, footBrush, new PointF(textX, textTop));
            g.DrawString(_footerLine2, footFont, footBrush, new PointF(textX, textTop + lineH + Theme.Sf(this, 2f)));
        }
    }

    private void DrawNavGlyph(Graphics g, AppPage page, RectangleF circle, Color color)
    {
        float inset = Theme.Sf(this, 6f);
        var inner = new RectangleF(circle.X + inset, circle.Y + inset, circle.Width - inset * 2f, circle.Height - inset * 2f);
        float stroke = Theme.Sf(this, 1.65f);
        using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        switch (page)
        {
            case AppPage.Brightness:
                GraphicsExtensions.DrawSunGlyph(g, inner, color, stroke, filledCenter: false);
                break;

            case AppPage.Calibration:
                g.DrawBezier(
                    pen,
                    new PointF(inner.Left + inner.Width * 0.08f, inner.Bottom - inner.Height * 0.14f),
                    new PointF(inner.Left + inner.Width * 0.36f, inner.Bottom - inner.Height * 0.14f),
                    new PointF(inner.Right - inner.Width * 0.36f, inner.Top + inner.Height * 0.14f),
                    new PointF(inner.Right - inner.Width * 0.08f, inner.Top + inner.Height * 0.14f));
                float dotR = Theme.Sf(this, 1.6f);
                g.FillEllipse(brush, inner.Left + inner.Width * 0.25f - dotR, inner.Bottom - inner.Height * 0.25f - dotR, dotR * 2f, dotR * 2f);
                g.FillEllipse(brush, inner.Right - inner.Width * 0.25f - dotR, inner.Top + inner.Height * 0.25f - dotR, dotR * 2f, dotR * 2f);
                break;

            case AppPage.Schedule:
                g.DrawEllipse(pen, inner.X + 1f, inner.Y + 1f, inner.Width - 2f, inner.Height - 2f);
                float cx = inner.X + inner.Width / 2f;
                float cy = inner.Y + inner.Height / 2f;
                g.DrawLines(pen, [
                    new PointF(cx, cy - inner.Height * 0.26f),
                    new PointF(cx, cy + inner.Height * 0.04f),
                    new PointF(cx + inner.Width * 0.20f, cy + inner.Height * 0.14f)
                ]);
                break;

            case AppPage.Advanced:
                float[] ys = [inner.Top + inner.Height * 0.18f, inner.Y + inner.Height * 0.5f, inner.Bottom - inner.Height * 0.18f];
                float[] knobs = [inner.Right - inner.Width * 0.32f, inner.Left + inner.Width * 0.32f, inner.Right - inner.Width * 0.24f];
                float kr = Theme.Sf(this, 1.8f);
                for (int r = 0; r < 3; r++)
                {
                    g.DrawLine(pen, inner.Left + 1f, ys[r], inner.Right - 1f, ys[r]);
                    g.FillEllipse(brush, knobs[r] - kr, ys[r] - kr, kr * 2f, kr * 2f);
                }
                break;

            case AppPage.About:
                float ix = inner.X + inner.Width / 2f;
                float ir = Theme.Sf(this, 1.15f);
                g.FillEllipse(brush, ix - ir, inner.Top + inner.Height * 0.14f, ir * 2f, ir * 2f);
                g.DrawLine(pen, ix, inner.Top + inner.Height * 0.44f, ix, inner.Bottom - inner.Height * 0.14f);
                break;
        }
    }
}
