using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class BrightnessPill : Control
{
    private const float BaseCapsuleWidth = 108f;
    private float _displayValue;
    private int _value;
    private bool _hasValue;
    private int _minBound = 10;
    private int _maxBound = 100;
    private bool _isDragging;
    private bool _isInteractive = true;

    private readonly System.Windows.Forms.Timer _animTimer;
    private float _animStartVal;
    private float _animTargetVal;
    private int _animDurationMs = 1200;
    private long _animStartTick;

    public int Value => _value;
    public bool HasValue => _hasValue;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MinBound
    {
        get => _minBound;
        set { _minBound = Math.Clamp(value, 0, 100); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MaxBound
    {
        get => _maxBound;
        set { _maxBound = Math.Clamp(value, 0, 100); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsInteractive
    {
        get => _isInteractive;
        set
        {
            _isInteractive = value;
            Cursor = value ? Cursors.SizeNS : Cursors.WaitCursor;
        }
    }

    public event Action<int>? UserValueChanged;
    public event Action<int?>? DisplayValueUpdated;

    public BrightnessPill()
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
        Size = new Size(144, 300);
        Cursor = Cursors.SizeNS;

        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += OnAnimationTick;
    }

    public void SetValueImmediate(int value)
    {
        CancelAnimation();
        int clamped = Math.Clamp(value, 0, 100);
        _hasValue = true;
        _value = clamped;
        _displayValue = clamped;
        Invalidate();
        DisplayValueUpdated?.Invoke(clamped);
    }

    public void AnimateTo(int targetValue, int durationMs = 1200)
    {
        int clamped = Math.Clamp(targetValue, 0, 100);
        CancelAnimation();
        if (!_hasValue)
        {
            _displayValue = clamped;
            _hasValue = true;
        }
        _value = clamped;

        if (durationMs <= 0 || Math.Abs(_displayValue - clamped) < 0.5f)
        {
            _displayValue = clamped;
            Invalidate();
            DisplayValueUpdated?.Invoke(clamped);
            return;
        }

        _animStartVal = _displayValue;
        _animTargetVal = clamped;
        _animDurationMs = durationMs;
        _animStartTick = Stopwatch.GetTimestamp();
        _animTimer.Start();
    }

    public void CancelAnimation()
    {
        if (_animTimer.Enabled)
        {
            _animTimer.Stop();
        }
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        double elapsedMs = Stopwatch.GetElapsedTime(_animStartTick).TotalMilliseconds;
        double progress = Math.Clamp(elapsedMs / _animDurationMs, 0.0, 1.0);
        double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);

        _displayValue = (float)(_animStartVal + (_animTargetVal - _animStartVal) * eased);
        Invalidate();
        DisplayValueUpdated?.Invoke((int)Math.Round(_displayValue));

        if (progress >= 1.0)
        {
            _animTimer.Stop();
            _displayValue = _animTargetVal;
            Invalidate();
            DisplayValueUpdated?.Invoke((int)Math.Round(_displayValue));
        }
    }

    private RectangleF GetCapsuleRect()
    {
        float capW = Math.Min(Theme.Sf(this, BaseCapsuleWidth), Width - Theme.Sf(this, 28f));
        float capX = (Width - capW) / 2f;
        float padV = Theme.Sf(this, 4f);
        return new RectangleF(capX, padV, capW, Math.Max(20f, Height - padV * 2f));
    }

    private int ValueFromPointerY(int y)
    {
        var cap = GetCapsuleRect();
        if (cap.Height <= 1f) return _value;
        float ratio = (cap.Bottom - y) / cap.Height;
        return Math.Clamp((int)Math.Round(ratio * 100f), 0, 100);
    }

    private void ApplyUserInput(int newVal)
    {
        CancelAnimation();
        int clamped = Math.Clamp(newVal, 0, 100);
        bool changed = !_hasValue || clamped != _value || Math.Abs(_displayValue - clamped) > 0.1f;
        _hasValue = true;
        _value = clamped;
        _displayValue = clamped;
        Invalidate();
        if (changed)
        {
            DisplayValueUpdated?.Invoke(clamped);
            UserValueChanged?.Invoke(clamped);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_isInteractive || e.Button != MouseButtons.Left) return;
        Focus();
        _isDragging = true;
        Capture = true;
        ApplyUserInput(ValueFromPointerY(e.Y));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging || !_isInteractive) return;
        ApplyUserInput(ValueFromPointerY(e.Y));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_isDragging)
        {
            _isDragging = false;
            Capture = false;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_isInteractive) return;
        int baseVal = _hasValue ? _value : 50;
        int step = e.Delta > 0 ? 3 : -3;
        ApplyUserInput(baseVal + step);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!_isInteractive) return;
        int step = e.KeyCode switch
        {
            Keys.Up or Keys.Right => 2,
            Keys.Down or Keys.Left => -2,
            Keys.PageUp => 10,
            Keys.PageDown => -10,
            _ => 0
        };
        if (step != 0)
        {
            int baseVal = _hasValue ? _value : 50;
            ApplyUserInput(baseVal + step);
            e.Handled = true;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(Theme.Current.CardBg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;

        var cap = GetCapsuleRect();
        if (cap.Width <= 10 || cap.Height <= 20) return;

        if (_isDragging)
        {
            cap.Inflate(1.5f, 1.5f);
        }

        float pillRadius = Math.Min(Theme.Sf(this, Theme.RadiusPill), cap.Width / 2f);
        using var capPath = GraphicsExtensions.CreateRoundedRect(cap, pillRadius);

        using (var trackBrush = new SolidBrush(p.PillTrack))
        {
            g.FillPath(trackBrush, capPath);
        }

        var oldClip = g.Clip;
        g.SetClip(capPath);

        var shadeRect = new RectangleF(cap.X, cap.Y, cap.Width, Math.Min(Theme.Sf(this, 26f), cap.Height * 0.14f));
        using (var shadeBrush = new LinearGradientBrush(shadeRect, p.PillTrackInnerShade, Color.Transparent, LinearGradientMode.Vertical))
        {
            g.FillRectangle(shadeBrush, shadeRect);
        }

        float pct = _hasValue ? Math.Clamp(_displayValue / 100f, 0f, 1f) : 0f;
        float fillH = cap.Height * pct;
        if (fillH > 0.5f)
        {
            float fillY = cap.Bottom - fillH;
            var fillRect = new RectangleF(cap.X, fillY, cap.Width, fillH + 2f);
            using (var fillBrush = new SolidBrush(p.PillFill))
            {
                g.FillRectangle(fillBrush, fillRect);
            }

            if (pct < 0.995f)
            {
                using var edgePen = new Pen(p.PillFillEdge, 1.25f);
                g.DrawLine(edgePen, cap.Left, fillY, cap.Right, fillY);
            }

            if (fillH > Theme.Sf(this, 16f))
            {
                float barW = cap.Width * 0.44f;
                float barX = cap.X + (cap.Width - barW) / 2f;
                float barH = Theme.Sf(this, 3f);
                using var barBrush = new SolidBrush(p.PillHandleBar);
                g.FillRoundedRect(barBrush, new RectangleF(barX, fillY + Theme.Sf(this, 7f), barW, barH), barH / 2f);
            }
        }

        g.Clip = oldClip;

        using (var borderPen = new Pen(p.PillTrackBorder, 1.1f))
        {
            g.DrawPath(borderPen, capPath);
        }

        float iconScale = 0.88f + pct * 0.20f;
        float iconSize = Theme.Sf(this, 26f) * iconScale;
        var sunBox = new RectangleF(
            cap.X + (cap.Width - iconSize) / 2f,
            cap.Bottom - Theme.Sf(this, 22f) - iconSize / 2f,
            iconSize,
            iconSize);
        Color sunColor = (!_hasValue || _displayValue < 22f) ? p.PillIconOverTrack : p.PillIconOverFill;
        GraphicsExtensions.DrawSunGlyph(g, sunBox, sunColor, Theme.Sf(this, 2.0f), filledCenter: true);

        float tickX = cap.Right + Theme.Sf(this, 7f);
        float tickW = Theme.Sf(this, 10f);
        float tickH = Theme.Sf(this, 3f);
        float minY = cap.Bottom - (Math.Clamp(_minBound, 0, 100) / 100f) * cap.Height;
        float maxY = cap.Bottom - (Math.Clamp(_maxBound, 0, 100) / 100f) * cap.Height;
        using var tickBrush = new SolidBrush(Color.FromArgb(155, p.Accent));
        g.FillRoundedRect(tickBrush, new RectangleF(tickX, minY - tickH / 2f, tickW, tickH), tickH / 2f);
        g.FillRoundedRect(tickBrush, new RectangleF(tickX, maxY - tickH / 2f, tickW, tickH), tickH / 2f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }
}
