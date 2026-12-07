using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

/// <summary>Themed single-thumb horizontal slider with live drag notifications and optional discrete step ticks.</summary>
internal sealed class SingleSlider : Control
{
    private float ThumbRadius => Theme.Sf(this, 10.5f);
    private float TrackHeight => Theme.Sf(this, 6f);

    private int _minimum;
    private int _maximum = 100;
    private int _allowedMin = 0;
    private int _allowedMax = 100;
    private int _value = 10;
    private bool _showTicks;
    private bool _isDragging;
    private bool _isHovered;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            _allowedMin = Math.Max(_allowedMin, _minimum);
            _value = ClampValue(_value);
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(_minimum + 1, value);
            _allowedMax = Math.Min(_allowedMax, _maximum);
            _value = ClampValue(_value);
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int AllowedMin
    {
        get => _allowedMin;
        set
        {
            _allowedMin = Math.Clamp(value, _minimum, _maximum);
            if (_allowedMax < _allowedMin) _allowedMax = _allowedMin;
            _value = ClampValue(_value);
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int AllowedMax
    {
        get => _allowedMax;
        set
        {
            _allowedMax = Math.Clamp(value, _minimum, _maximum);
            if (_allowedMin > _allowedMax) _allowedMin = _allowedMax;
            _value = ClampValue(_value);
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowTicks
    {
        get => _showTicks;
        set { _showTicks = value; Invalidate(); }
    }

    public int Value => _value;

    public event Action? DragStarted;
    public event Action<int>? ValueChanged;
    public event Action? DragEnded;
    public event Action<int>? ValueCommitted;

    public SingleSlider()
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
        Height = 28;
        Cursor = Cursors.Hand;
    }

    public void SetValue(int value, bool raiseChanged = false)
    {
        int clamped = ClampValue(value);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
        if (raiseChanged)
        {
            ValueChanged?.Invoke(_value);
        }
    }

    private int ClampValue(int value)
    {
        int lo = Math.Clamp(_allowedMin, _minimum, _maximum);
        int hi = Math.Clamp(_allowedMax, lo, _maximum);
        return Math.Clamp(value, lo, hi);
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

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        _isDragging = true;
        Capture = true;
        Invalidate();
        DragStarted?.Invoke();
        UpdateFromX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_isDragging)
        {
            UpdateFromX(e.X);
            return;
        }

        var track = GetTrackRect();
        float thumbX = XForValue(_value, track);
        float cy = Height / 2f;
        float dist = MathF.Sqrt((e.X - thumbX) * (e.X - thumbX) + (e.Y - cy) * (e.Y - cy));
        bool hover = dist <= ThumbRadius + 6f;
        if (hover != _isHovered)
        {
            _isHovered = hover;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        EndDrag(commit: true);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_isDragging && !Capture)
        {
            EndDrag(commit: true);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_isHovered)
        {
            _isHovered = false;
            Invalidate();
        }
    }

    private void EndDrag(bool commit)
    {
        if (!_isDragging) return;
        _isDragging = false;
        if (Capture) Capture = false;
        Invalidate();
        DragEnded?.Invoke();
        if (commit)
        {
            ValueCommitted?.Invoke(_value);
        }
    }

    private void UpdateFromX(int x)
    {
        var track = GetTrackRect();
        int next = ClampValue(ValueFromX(x, track));
        if (next != _value)
        {
            _value = next;
            Invalidate();
            ValueChanged?.Invoke(_value);
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;

        int largeStep = (_maximum - _minimum) <= 10 ? 1 : 5;
        int delta = e.KeyCode switch
        {
            Keys.Right or Keys.Up => 1,
            Keys.Left or Keys.Down => -1,
            Keys.PageUp => largeStep,
            Keys.PageDown => -largeStep,
            _ => 0
        };
        if (delta == 0) return;

        int next = ClampValue(_value + delta);
        if (next != _value)
        {
            _value = next;
            Invalidate();
            ValueChanged?.Invoke(_value);
            ValueCommitted?.Invoke(_value);
        }
        e.Handled = true;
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

        var track = GetTrackRect();
        using (var trackBrush = new SolidBrush(p.SliderTrack))
        {
            g.FillRoundedRect(trackBrush, track, TrackHeight / 2f);
        }

        float thumbX = XForValue(_value, track);
        float fillW = Math.Max(TrackHeight, thumbX - track.Left);
        var activeRect = new RectangleF(track.Left, track.Y, fillW, track.Height);
        using (var activeBrush = new SolidBrush(p.Accent))
        {
            g.FillRoundedRect(activeBrush, activeRect, TrackHeight / 2f);
        }

        if (_showTicks && _maximum - _minimum <= 10)
        {
            float dotR = Theme.Sf(this, 2.2f);
            float cy = Height / 2f;
            for (int v = _minimum; v <= _maximum; v++)
            {
                float tx = XForValue(v, track);
                Color dotColor = v <= _value ? Color.FromArgb(190, p.AccentText) : p.TextTertiary;
                using var dotBrush = new SolidBrush(dotColor);
                g.FillEllipse(dotBrush, tx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
            }
        }

        float r = (_isDragging || _isHovered) ? ThumbRadius + Theme.Sf(this, 1f) : ThumbRadius;
        float thumbCy = Height / 2f;
        using (var shadow = new SolidBrush(p.ThumbShadow))
        {
            g.FillEllipse(shadow, thumbX - r, thumbCy - r + 1.5f, r * 2f, r * 2f);
        }
        using (var fill = new SolidBrush(p.ThumbBg))
        {
            g.FillEllipse(fill, thumbX - r, thumbCy - r, r * 2f, r * 2f);
        }
        using var border = new Pen(p.ThumbBorder, 1f);
        g.DrawEllipse(border, thumbX - r, thumbCy - r, r * 2f, r * 2f);
    }
}
