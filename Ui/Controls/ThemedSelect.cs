using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class ThemedSelect : Control
{
    private readonly List<string> _items = [];
    private int _selectedIndex = -1;
    private bool _hovered;
    private bool _menuOpen;
    private ContextMenuStrip? _menu;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = _items.Count == 0 ? -1 : Math.Clamp(value, 0, _items.Count - 1);
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            Invalidate();
        }
    }

    public string SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : "";

    public event EventHandler? SelectedIndexChanged;

    public ThemedSelect()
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
        Size = new Size(210, 32);
        Cursor = Cursors.Hand;
    }

    public void SetItems(IEnumerable<string> items, int selectedIndex)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = _items.Count == 0 ? -1 : Math.Clamp(selectedIndex, 0, _items.Count - 1);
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
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (!Enabled || _items.Count == 0) return;
        ShowPopupMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled || _items.Count == 0) return;
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.Down)
        {
            ShowPopupMenu();
            e.Handled = true;
        }
    }

    private void ShowPopupMenu()
    {
        var p = Theme.Current;
        if (_menu is null)
        {
            _menu = new ContextMenuStrip
            {
                Renderer = new ThemedMenuRenderer(),
                ShowImageMargin = false,
                Font = Theme.Font(9.25f)
            };
            _menu.Closed += (_, _) =>
            {
                _menuOpen = false;
                Invalidate();
            };
        }

        _menu.BackColor = p.CardBg;
        _menu.ForeColor = p.TextPrimary;
        var oldItems = _menu.Items.Cast<ToolStripItem>().ToArray();
        _menu.Items.Clear();
        foreach (var old in oldItems)
        {
            old.Dispose();
        }

        for (int i = 0; i < _items.Count; i++)
        {
            int idx = i;
            string prefix = idx == _selectedIndex ? "✓  " : "     ";
            var item = new ToolStripMenuItem(prefix + _items[i])
            {
                ForeColor = idx == _selectedIndex ? p.Accent : p.TextPrimary,
                BackColor = p.CardBg
            };
            item.Click += (_, _) =>
            {
                if (_selectedIndex != idx)
                {
                    _selectedIndex = idx;
                    Invalidate();
                    SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                }
            };
            _menu.Items.Add(item);
        }

        _menuOpen = true;
        Invalidate();
        _menu.Show(this, new Point(0, Height + 2));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu?.Dispose();
            _menu = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bg = Parent?.BackColor ?? Theme.Current.CardBg;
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
        float radius = Theme.Sf(this, Theme.RadiusSmallChip);
        Color bg = _hovered || _menuOpen ? p.ChipHover : p.ChipBg;
        using (var bgBrush = new SolidBrush(bg))
        {
            g.FillRoundedRect(bgBrush, rect, radius);
        }
        using (var border = new Pen(_menuOpen ? p.Accent : p.CardBorder, 1f))
        {
            g.DrawRoundedRect(border, rect, radius);
        }

        float padL = Theme.Sf(this, 10f);
        float padR = Theme.Sf(this, 30f);
        var textRect = new RectangleF(padL, 0f, Math.Max(10f, Width - padR), Height);
        using var font = Theme.Bold(9f);
        using var fgBrush = new SolidBrush(p.Accent);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(SelectedItem, font, fgBrush, textRect, sf);

        // Down chevron
        float cx = Width - Theme.Sf(this, 15f);
        float cy = Height / 2f;
        float arm = Theme.Sf(this, 3.5f);
        float dy = Theme.Sf(this, 1.8f);
        using var chevPen = new Pen(p.TextTertiary, Theme.Sf(this, 1.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(chevPen, [new PointF(cx - arm, cy - dy), new PointF(cx, cy + dy), new PointF(cx + arm, cy - dy)]);
    }

    internal sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemedMenuRenderer() : base(new ThemedColorTable()) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var p = Theme.Current;
            var rect = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
            bool hot = e.Item.Enabled && e.Item.Selected;
            Color bg = hot
                ? (e.Item.Tag is string tag && tag == "danger" ? p.DangerSoft : p.AccentSoft)
                : p.CardBg;
            using var b = new SolidBrush(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillRoundedRect(b, rect, 6f);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var p = Theme.Current;
            if (!e.Item.Enabled)
            {
                e.TextColor = p.TextTertiary;
            }
            else if (e.Item.Tag is string tag && tag == "danger")
            {
                e.TextColor = p.Danger;
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var p = Theme.Current;
            using (var bg = new SolidBrush(p.CardBg))
            {
                e.Graphics.FillRectangle(bg, 0, 0, e.Item.Width, e.Item.Height);
            }
            int y = e.Item.Height / 2;
            using var pen = new Pen(p.Separator, 1f);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Theme.Current.Separator, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }
    }

    private sealed class ThemedColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Current.CardBg;
        public override Color MenuBorder => Theme.Current.Separator;
        public override Color ImageMarginGradientBegin => Theme.Current.CardBg;
        public override Color ImageMarginGradientMiddle => Theme.Current.CardBg;
        public override Color ImageMarginGradientEnd => Theme.Current.CardBg;
    }
}
