using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class IosToggle : Control
{
    private bool _checked;
    private float _knobProgress;
    private float _animStart;
    private float _animTarget;
    private long _animStartTick;
    private const int AnimDurationMs = 170;
    private readonly System.Windows.Forms.Timer _animTimer;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set => SetChecked(value, animate: IsHandleCreated, raiseEvent: false);
    }

    public event EventHandler? CheckedChanged;

    public IosToggle()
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
        UpdateScaledSize();
        Cursor = Cursors.Hand;

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += OnAnimTick;
    }

    public void UpdateScaledSize()
    {
        var sz = new Size(Theme.S(this, 46), Theme.S(this, 28));
        MinimumSize = sz;
        MaximumSize = sz;
        Size = sz;
    }

    public void SetChecked(bool value, bool animate, bool raiseEvent)
    {
        if (_checked == value && Math.Abs(_knobProgress - (value ? 1f : 0f)) < 0.01f)
        {
            return;
        }

        _checked = value;
        float target = value ? 1f : 0f;

        if (!animate)
        {
            _animTimer.Stop();
            _knobProgress = target;
            Invalidate();
        }
        else
        {
            _animStart = _knobProgress;
            _animTarget = target;
            _animStartTick = Stopwatch.GetTimestamp();
            _animTimer.Start();
        }

        if (raiseEvent)
        {
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        double elapsed = Stopwatch.GetElapsedTime(_animStartTick).TotalMilliseconds;
        double t = Math.Clamp(elapsed / AnimDurationMs, 0.0, 1.0);
        double eased = 1.0 - Math.Pow(1.0 - t, 3.0);
        _knobProgress = (float)(_animStart + (_animTarget - _animStart) * eased);
        Invalidate();
        if (t >= 1.0)
        {
            _animTimer.Stop();
            _knobProgress = _animTarget;
            Invalidate();
        }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (!Enabled) return;
        SetChecked(!_checked, animate: true, raiseEvent: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            SetChecked(!_checked, animate: true, raiseEvent: true);
            e.Handled = true;
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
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
        var p = Theme.Current;

        var trackRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color trackColor = InterpolateColor(p.ToggleOff, p.ToggleOn, _knobProgress);
        if (!Enabled)
        {
            trackColor = Color.FromArgb(130, trackColor);
        }

        using (var trackBrush = new SolidBrush(trackColor))
        {
            g.FillRoundedRect(trackBrush, trackRect, trackRect.Height / 2f);
        }

        float knobSize = trackRect.Height - 4f;
        float knobX = trackRect.X + 2f + _knobProgress * (trackRect.Width - knobSize - 4f);
        float knobY = trackRect.Y + 2f;

        using (var shadowBrush = new SolidBrush(p.ThumbShadow))
        {
            g.FillEllipse(shadowBrush, knobX, knobY + 1f, knobSize, knobSize);
        }

        Color knobColor = Enabled ? p.ToggleKnob : Color.FromArgb(220, p.ToggleKnob);
        using (var knobBrush = new SolidBrush(knobColor))
        {
            g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
        }

        if (Focused)
        {
            using var focusPen = new Pen(p.Accent, 1.5f);
            g.DrawRoundedRect(focusPen, RectangleF.Inflate(trackRect, -0.5f, -0.5f), trackRect.Height / 2f);
        }
    }

    private static Color InterpolateColor(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }
}
