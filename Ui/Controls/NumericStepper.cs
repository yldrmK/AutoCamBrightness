using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class NumericStepper : Control
{
    private decimal _minimum = 0m;
    private decimal _maximum = 100m;
    private decimal _increment = 1m;
    private decimal _value = 0m;
    private int _decimalPlaces = 0;
    private string _suffix = "";
    private int _hoverZone; // -1 = minus, 1 = plus, 0 = none
    private int _pressedZone;
    private readonly System.Windows.Forms.Timer _repeatTimer;
    private int _repeatZone;
    private TextBox? _editBox;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Minimum
    {
        get => _minimum;
        set { _minimum = value; SetValue(_value, false); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum
    {
        get => _maximum;
        set { _maximum = value; SetValue(_value, false); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Increment
    {
        get => _increment;
        set => _increment = Math.Max(0.0001m, value);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set { _decimalPlaces = Math.Clamp(value, 0, 4); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Suffix
    {
        get => _suffix;
        set { _suffix = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => _value;
        set => SetValue(value, false);
    }

    public event EventHandler? ValueChanged;

    public NumericStepper()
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
        Size = new Size(126, 30);
        Cursor = Cursors.Hand;

        _repeatTimer = new System.Windows.Forms.Timer { Interval = 380 };
        _repeatTimer.Tick += (_, _) =>
        {
            _repeatTimer.Interval = 65;
            if (_repeatZone != 0 && Enabled)
            {
                Step(_repeatZone);
            }
        };
    }

    public void SetValue(decimal val, bool raiseEvent)
    {
        decimal clamped = Math.Clamp(Math.Round(val, _decimalPlaces), _minimum, _maximum);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
        if (raiseEvent)
        {
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Step(int dir) => SetValue(_value + dir * _increment, true);

    private float BtnW => Theme.Sf(this, 26f);
    private RectangleF MinusRect => new(2f, 2f, BtnW, Height - 4f);
    private RectangleF PlusRect => new(Width - BtnW - 2f, 2f, BtnW, Height - 4f);
    private RectangleF CenterRect => new(BtnW + 2f, 2f, Math.Max(20f, Width - (BtnW + 2f) * 2f), Height - 4f);

    private int HitZone(Point pt)
    {
        if (MinusRect.Contains(pt)) return -1;
        if (PlusRect.Contains(pt)) return 1;
        return 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int z = HitZone(e.Location);
        if (z != _hoverZone)
        {
            _hoverZone = z;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverZone = 0;
        _pressedZone = 0;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();

        int z = HitZone(e.Location);
        if (z != 0)
        {
            _pressedZone = z;
            _repeatZone = z;
            Step(z);
            _repeatTimer.Interval = 380;
            _repeatTimer.Start();
            Invalidate();
        }
        else if (CenterRect.Contains(e.Location))
        {
            OpenInlineEdit();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _repeatTimer.Stop();
        _repeatZone = 0;
        if (_pressedZone != 0)
        {
            _pressedZone = 0;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled) return;
        Step(e.Delta > 0 ? 1 : -1);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode == Keys.Up) { Step(1); e.Handled = true; }
        else if (e.KeyCode == Keys.Down) { Step(-1); e.Handled = true; }
    }

    private void OpenInlineEdit()
    {
        if (_editBox is not null) return;
        var p = Theme.Current;
        var cr = CenterRect;
        _editBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center,
            BackColor = p.ChipBg,
            ForeColor = p.TextPrimary,
            Font = Theme.Bold(9f),
            Text = _value.ToString("0." + new string('#', _decimalPlaces), CultureInfo.InvariantCulture),
            Bounds = new Rectangle((int)cr.X + 2, (Height - 16) / 2, (int)cr.Width - 4, 16)
        };
        _editBox.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter)
            {
                CommitInlineEdit(true);
                ke.Handled = true;
                ke.SuppressKeyPress = true;
            }
            else if (ke.KeyCode == Keys.Escape)
            {
                CommitInlineEdit(false);
                ke.Handled = true;
            }
        };
        _editBox.LostFocus += (_, _) => CommitInlineEdit(true);
        Controls.Add(_editBox);
        _editBox.Focus();
        _editBox.SelectAll();
    }

    private void CommitInlineEdit(bool apply)
    {
        if (_editBox is null) return;
        var box = _editBox;
        _editBox = null;

        if (apply)
        {
            string raw = box.Text.Trim().Replace(',', '.');
            if (decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed))
            {
                SetValue(parsed, true);
            }
        }
        Controls.Remove(box);
        box.Dispose();
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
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
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = Theme.Current;

        var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Theme.Sf(this, Theme.RadiusSmallChip);
        Color bg = Enabled ? p.ChipBg : Color.FromArgb(110, p.ChipBg);
        using (var bgBrush = new SolidBrush(bg))
        {
            g.FillRoundedRect(bgBrush, outer, radius);
        }
        using (var borderPen = new Pen(p.CardBorder, 1f))
        {
            g.DrawRoundedRect(borderPen, outer, radius);
        }

        DrawStepperButton(g, p, MinusRect, isPlus: false, _hoverZone == -1, _pressedZone == -1);
        DrawStepperButton(g, p, PlusRect, isPlus: true, _hoverZone == 1, _pressedZone == 1);

        if (_editBox is null)
        {
            string fmt = _decimalPlaces > 0 ? "0." + new string('0', _decimalPlaces) : "0";
            string valText = _value.ToString(fmt, CultureInfo.CurrentCulture) + _suffix;
            using var valFont = Theme.Bold(9f);
            using var valBrush = new SolidBrush(Enabled ? p.Accent : p.TextTertiary);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(valText, valFont, valBrush, CenterRect, sf);
        }
    }

    private void DrawStepperButton(Graphics g, ThemePalette p, RectangleF rect, bool isPlus, bool hovered, bool pressed)
    {
        if (Enabled && (hovered || pressed))
        {
            using var hb = new SolidBrush(pressed ? p.AccentSoftHover : p.ChipHover);
            g.FillRoundedRect(hb, RectangleF.Inflate(rect, -1f, -1f), Theme.Sf(this, 6f));
        }

        float cx = rect.X + rect.Width / 2f;
        float cy = rect.Y + rect.Height / 2f;
        float arm = Theme.Sf(this, 4f);
        Color fg = Enabled ? p.TextSecondary : p.TextTertiary;
        using var pen = new Pen(fg, Theme.Sf(this, 1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
        if (isPlus)
        {
            g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _repeatTimer.Dispose();
        base.Dispose(disposing);
    }
}
