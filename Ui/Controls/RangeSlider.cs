using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal sealed class RangeSlider : Control
{
    private float ThumbRadius => Theme.Sf(this, 11f);
    private float TrackHeight => Theme.Sf(this, 6f);

    private int _minimum;
    private int _maximum = 100;
    private int _minGap = 5;
    private int _minValue = 10;
    private int _maxValue = 100;

    private enum ThumbKind { None, Min, Max }
    private ThumbKind _activeThumb = ThumbKind.None;
    private ThumbKind _hoverThumb = ThumbKind.None;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set { _maximum = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MinGap
    {
        get => _minGap;
        set { _minGap = Math.Max(0, value); Invalidate(); }
    }

    public int MinValue => _minValue;
    public int MaxValue => _maxValue;

    public event Action<int, int>? RangeChanged;
    public event Action<int, int>? RangeCommitted;

    public RangeSlider()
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
        Height = 30;
        Cursor = Cursors.Hand;
    }

    public void SetRange(int minVal, int maxVal, bool raiseChanged = false)
    {
        int clampedMin = Math.Clamp(minVal, _minimum, _maximum - _minGap);
        int clampedMax = Math.Clamp(maxVal, clampedMin + _minGap, _maximum);
        if (clampedMin == _minValue && clampedMax == _maxValue) return;

        _minValue = clampedMin;
        _maxValue = clampedMax;
        Invalidate();
        if (raiseChanged)
        {
            RangeChanged?.Invoke(_minValue, _maxValue);
        }
    }

    private RectangleF GetTrackRect()
    {
        float padX = ThumbRadius + 2f;
        float w = Math.Max(20f, Width - padX * 2f);
        float y = (Height - TrackHeight) / 2f;
        return new RectangleF(padX, y, w, TrackHeight);
    }

    private float XForValue(int val, RectangleF track)
    {
        float span = Math.Max(1, _maximum - _minimum);
        return track.Left + ((val - _minimum) / span) * track.Width;
    }

    private int ValueFromX(int x, RectangleF track)
    {
        float ratio = Math.Clamp((x - track.Left) / Math.Max(1f, track.Width), 0f, 1f);
        return _minimum + (int)Math.Round(ratio * (_maximum - _minimum));
    }

    private ThumbKind HitTestThumb(Point pt, RectangleF track)
    {
        float minX = XForValue(_minValue, track);
        float maxX = XForValue(_maxValue, track);
        float cy = Height / 2f;

        float distMin = MathF.Sqrt((pt.X - minX) * (pt.X - minX) + (pt.Y - cy) * (pt.Y - cy));
        float distMax = MathF.Sqrt((pt.X - maxX) * (pt.X - maxX) + (pt.Y - cy) * (pt.Y - cy));

        if (distMin <= ThumbRadius + 5 && distMin <= distMax) return ThumbKind.Min;
        if (distMax <= ThumbRadius + 5) return ThumbKind.Max;
        return ThumbKind.None;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();

        var track = GetTrackRect();
        var hit = HitTestThumb(e.Location, track);
        if (hit == ThumbKind.None)
        {
            int clickVal = ValueFromX(e.X, track);
            hit = Math.Abs(clickVal - _minValue) <= Math.Abs(clickVal - _maxValue)
                ? ThumbKind.Min
                : ThumbKind.Max;
        }

        _activeThumb = hit;
        Capture = true;
        UpdateActiveFromX(e.X, track);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var track = GetTrackRect();

        if (_activeThumb != ThumbKind.None)
        {
            UpdateActiveFromX(e.X, track);
            return;
        }

        var hover = HitTestThumb(e.Location, track);
        if (hover != _hoverThumb)
        {
            _hoverThumb = hover;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_activeThumb != ThumbKind.None)
        {
            _activeThumb = ThumbKind.None;
            Capture = false;
            Invalidate();
            RangeCommitted?.Invoke(_minValue, _maxValue);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverThumb != ThumbKind.None)
        {
            _hoverThumb = ThumbKind.None;
            Invalidate();
        }
    }

    private void UpdateActiveFromX(int x, RectangleF track)
    {
        int v = ValueFromX(x, track);
        if (_activeThumb == ThumbKind.Min)
        {
            int nextMin = Math.Clamp(v, _minimum, _maxValue - _minGap);
            if (nextMin != _minValue)
            {
                _minValue = nextMin;
                Invalidate();
                RangeChanged?.Invoke(_minValue, _maxValue);
            }
        }
        else if (_activeThumb == ThumbKind.Max)
        {
            int nextMax = Math.Clamp(v, _minValue + _minGap, _maximum);
            if (nextMax != _maxValue)
            {
                _maxValue = nextMax;
                Invalidate();
                RangeChanged?.Invoke(_minValue, _maxValue);
            }
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bg = Theme.Current.CardBg;
        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;

        var track = GetTrackRect();
        using (var trackBrush = new SolidBrush(p.SliderTrack))
        {
            g.FillRoundedRect(trackBrush, track, TrackHeight / 2f);
        }

        float minX = XForValue(_minValue, track);
        float maxX = XForValue(_maxValue, track);
        var activeRect = new RectangleF(minX, track.Y, Math.Max(2f, maxX - minX), track.Height);
        using (var activeBrush = new SolidBrush(p.Accent))
        {
            g.FillRoundedRect(activeBrush, activeRect, TrackHeight / 2f);
        }

        DrawThumb(g, p, minX, Height / 2f, _activeThumb == ThumbKind.Min || _hoverThumb == ThumbKind.Min);
        DrawThumb(g, p, maxX, Height / 2f, _activeThumb == ThumbKind.Max || _hoverThumb == ThumbKind.Max);
    }

    private void DrawThumb(Graphics g, ThemePalette p, float cx, float cy, bool highlighted)
    {
        float r = highlighted ? ThumbRadius + Theme.Sf(this, 1f) : ThumbRadius;
        using (var shadow = new SolidBrush(p.ThumbShadow))
        {
            g.FillEllipse(shadow, cx - r, cy - r + 1.5f, r * 2f, r * 2f);
        }
        using (var fill = new SolidBrush(p.ThumbBg))
        {
            g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
        }
        using var border = new Pen(p.ThumbBorder, 1f);
        g.DrawEllipse(border, cx - r, cy - r, r * 2f, r * 2f);
    }
}
