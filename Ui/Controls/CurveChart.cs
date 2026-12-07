using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoCamBrightness.Ui.Controls;

internal readonly record struct ChartDataPoint(double X, int Brightness, string Label);

internal sealed class CurveChart : Control
{
    private const double MinNeighborGap = 0.5;

    private List<ChartDataPoint> _points = [];
    private bool _isSensorMode = true;
    private double? _lastMeasuredX;
    private int _minBrightness = 0;
    private int _maxBrightness = 100;
    private double _luxScaleK = 15.427;
    private double _luxGamma = 0.2936;

    private int _hoverIndex = -1;
    private int _selectedIndex = -1;
    private int _dragIndex = -1;
    private double _dragStartX;
    private int _dragStartBrightness;
    private int _dragOrigMin;
    private int _dragOrigMax;
    private double? _dragLockedMaxX;
    private CurveHoverInfo? _curveHover;

    private PointF[] _screenPts = [];
    private ContextMenuStrip? _pointMenu;
    private ToolStripMenuItem? _deleteMenuItem;
    private int _contextMenuIndex = -1;

    private readonly record struct CurveHoverInfo(PointF ScreenPt, double XVal, int Brightness);

    private readonly record struct ChartGeometry(RectangleF Plot, double MaxX)
    {
        public float XOf(double x) => Plot.Left + (float)(Math.Clamp(x, 0.0, MaxX) / MaxX) * Plot.Width;
        public float YOf(double pct) => Plot.Bottom - (float)(Math.Clamp(pct, 0.0, 100.0) / 100.0) * Plot.Height;
        public double XFromScreen(float sx) => Math.Clamp((sx - Plot.Left) / Plot.Width, 0.0, 1.0) * MaxX;
        public double BrightnessFromScreen(float sy) => Math.Clamp((Plot.Bottom - sy) / Plot.Height, 0.0, 1.0) * 100.0;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = value >= 0 && value < _points.Count ? value : -1;
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            Invalidate();
        }
    }

    public bool IsDragging => _dragIndex >= 0;

    public event Action<int, double, int>? PointDragging;
    public event Action<int, double, int>? PointDragCompleted;
    public event Action? PointDragCancelled;
    public event Action<double, int>? PointAddRequested;
    public event Action<int>? PointDeleteRequested;
    public event Action? UndoRequested;

    public CurveChart()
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
        Height = 205;
    }

    public void SetData(
        IEnumerable<ChartDataPoint> points,
        bool isSensorMode,
        double? lastMeasuredX,
        int minBrightness,
        int maxBrightness,
        double luxScaleK = 15.427,
        double luxGamma = 0.2936,
        int? selectedIndex = null)
    {
        _points = points.OrderBy(pt => pt.X).ToList();
        _isSensorMode = isSensorMode;
        _lastMeasuredX = lastMeasuredX;
        _minBrightness = Math.Clamp(minBrightness, 0, 100);
        _maxBrightness = Math.Clamp(maxBrightness, _minBrightness, 100);
        _luxScaleK = luxScaleK;
        _luxGamma = luxGamma;
        _hoverIndex = -1;
        _curveHover = null;
        _dragIndex = -1;
        _dragLockedMaxX = null;

        int nextSel = selectedIndex ?? _selectedIndex;
        _selectedIndex = nextSel >= 0 && nextSel < _points.Count ? nextSel : -1;

        RebuildScreenCache();
        Invalidate();
    }

    private bool IsAnchor(int index) => index == 0 || index == _points.Count - 1;

    private bool CanDelete(int index) => index > 0 && index < _points.Count - 1 && _points.Count > 2;

    private ChartGeometry ComputeGeometry()
    {
        float padL = Theme.Sf(this, 42f);
        float padR = Theme.Sf(this, 18f);
        float padT = Theme.Sf(this, 16f);
        float padB = Theme.Sf(this, 28f);
        var plot = new RectangleF(padL, padT, Math.Max(20f, Width - padL - padR), Math.Max(20f, Height - padT - padB));

        double maxX;
        if (_dragLockedMaxX.HasValue)
        {
            maxX = _dragLockedMaxX.Value;
        }
        else
        {
            double defaultMax = _isSensorMode ? 80.0 : 120.0;
            double maxPointX = _points.Count > 0 ? _points[^1].X + (_isSensorMode ? 12.0 : 25.0) : defaultMax;
            if (_lastMeasuredX.HasValue)
            {
                maxPointX = Math.Max(maxPointX, _lastMeasuredX.Value + (_isSensorMode ? 8.0 : 15.0));
            }
            maxX = _isSensorMode ? Math.Clamp(maxPointX, 80.0, 255.0) : Math.Max(100.0, maxPointX);
        }

        return new ChartGeometry(plot, maxX);
    }

    private void RebuildScreenCache()
    {
        if (Width < 120 || Height < 80 || _points.Count == 0)
        {
            _screenPts = [];
            return;
        }

        var geom = ComputeGeometry();
        _screenPts = _points
            .Select(pt => new PointF(geom.XOf(pt.X), geom.YOf(Math.Clamp(pt.Brightness, _minBrightness, _maxBrightness))))
            .ToArray();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;
        if (keyCode is Keys.Delete or Keys.Escape)
        {
            return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.KeyCode == Keys.Escape && _dragIndex >= 0)
        {
            CancelActiveDrag();
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Delete && _dragIndex < 0 && CanDelete(_selectedIndex))
        {
            int idx = _selectedIndex;
            e.Handled = true;
            PointDeleteRequested?.Invoke(idx);
            return;
        }

        if (e.Control && e.KeyCode == Keys.Z && _dragIndex < 0)
        {
            e.Handled = true;
            UndoRequested?.Invoke();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RebuildScreenCache();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        int hit = HitTestPoint(e.Location);

        if (e.Button == MouseButtons.Right)
        {
            if (hit >= 0)
            {
                _selectedIndex = hit;
                _hoverIndex = hit;
                _curveHover = null;
                Invalidate();
                ShowPointContextMenu(hit, e.Location);
            }
            return;
        }

        if (e.Button != MouseButtons.Left) return;

        if (hit >= 0)
        {
            var geom = ComputeGeometry();
            _selectedIndex = hit;
            _hoverIndex = hit;
            _curveHover = null;
            _dragIndex = hit;
            _dragStartX = _points[hit].X;
            _dragStartBrightness = _points[hit].Brightness;
            _dragOrigMin = _minBrightness;
            _dragOrigMax = _maxBrightness;
            _dragLockedMaxX = geom.MaxX;
            Capture = true;
            Cursor = IsAnchor(hit) ? Cursors.SizeNS : Cursors.SizeAll;
            Invalidate();
        }
        else if (_selectedIndex != -1)
        {
            _selectedIndex = -1;
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_dragIndex >= 0 && _dragIndex < _points.Count)
        {
            HandleActiveDrag(e.Location);
            return;
        }

        int best = HitTestPoint(e.Location);
        CurveHoverInfo? nextCurveHover = null;
        if (best < 0)
        {
            nextCurveHover = HitTestCurve(e.Location, ComputeGeometry());
        }

        bool changed = best != _hoverIndex || !Equals(nextCurveHover, _curveHover);
        if (changed)
        {
            _hoverIndex = best;
            _curveHover = nextCurveHover;
            Cursor = best >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && _dragIndex >= 0)
        {
            FinishActiveDrag(e.Location);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_dragIndex >= 0 && !Capture)
        {
            FinishActiveDrag(PointToClient(Cursor.Position));
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left || _points.Count < 2) return;
        if (HitTestPoint(e.Location) >= 0) return;

        var geom = ComputeGeometry();
        float vPad = Theme.Sf(this, 6f);
        if (e.X < geom.Plot.Left || e.X > geom.Plot.Right ||
            e.Y < geom.Plot.Top - vPad || e.Y > geom.Plot.Bottom + vPad)
        {
            return;
        }

        double rawX = Math.Round(geom.XFromScreen(e.X), 1);
        double firstX = _points[0].X;
        double lastX = _points[^1].X;
        if (rawX <= firstX || rawX >= lastX)
        {
            return;
        }

        double candidate = Math.Clamp(rawX, firstX + MinNeighborGap, lastX - MinNeighborGap);
        int insertAfter = 0;
        for (int i = 0; i < _points.Count - 1; i++)
        {
            if (candidate >= _points[i].X && candidate <= _points[i + 1].X)
            {
                insertAfter = i;
                break;
            }
        }

        double minX = _points[insertAfter].X + MinNeighborGap;
        double maxX = _points[insertAfter + 1].X - MinNeighborGap;
        if (minX > maxX)
        {
            return;
        }

        double newX = ClampAndRoundX(candidate, minX, maxX);
        int newBr = Math.Clamp((int)Math.Round(geom.BrightnessFromScreen(e.Y)), _minBrightness, _maxBrightness);
        PointAddRequested?.Invoke(newX, newBr);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragIndex >= 0) return;
        if (_hoverIndex != -1 || _curveHover.HasValue)
        {
            _hoverIndex = -1;
            _curveHover = null;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    private void HandleActiveDrag(Point loc)
    {
        var geom = ComputeGeometry();
        int idx = _dragIndex;
        bool isAnchor = IsAnchor(idx);

        int rawBr = (int)Math.Round(geom.BrightnessFromScreen(loc.Y));
        int newBr;
        if (idx == 0)
        {
            newBr = Math.Clamp(rawBr, 0, _dragOrigMax);
            _minBrightness = newBr;
        }
        else if (idx == _points.Count - 1)
        {
            newBr = Math.Clamp(rawBr, _dragOrigMin, 100);
            _maxBrightness = newBr;
        }
        else
        {
            newBr = Math.Clamp(rawBr, _minBrightness, _maxBrightness);
        }

        double newX = _points[idx].X;
        if (!isAnchor)
        {
            double minX = _points[idx - 1].X + MinNeighborGap;
            double maxX = _points[idx + 1].X - MinNeighborGap;
            if (minX <= maxX)
            {
                newX = ClampAndRoundX(geom.XFromScreen(loc.X), minX, maxX);
            }
        }

        var cur = _points[idx];
        if (Math.Abs(newX - cur.X) > 1e-6 || newBr != cur.Brightness)
        {
            _points[idx] = cur with { X = newX, Brightness = newBr };
            RebuildScreenCache();
            Invalidate();
            PointDragging?.Invoke(idx, newX, newBr);
        }
    }

    private void FinishActiveDrag(Point clientPos)
    {
        int idx = _dragIndex;
        var pt = _points[idx];
        _dragIndex = -1;
        _dragLockedMaxX = null;
        if (Capture) Capture = false;

        int hover = HitTestPoint(clientPos);
        _hoverIndex = hover;
        _curveHover = hover < 0 ? HitTestCurve(clientPos, ComputeGeometry()) : null;
        Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();

        PointDragCompleted?.Invoke(idx, pt.X, pt.Brightness);
    }

    private void CancelActiveDrag()
    {
        int idx = _dragIndex;
        if (idx < 0 || idx >= _points.Count) return;

        _points[idx] = _points[idx] with { X = _dragStartX, Brightness = _dragStartBrightness };
        _minBrightness = _dragOrigMin;
        _maxBrightness = _dragOrigMax;
        _dragIndex = -1;
        _dragLockedMaxX = null;
        if (Capture) Capture = false;
        Cursor = Cursors.Default;
        RebuildScreenCache();
        Invalidate();
        PointDragCancelled?.Invoke();
    }

    private static double ClampAndRoundX(double raw, double minX, double maxX)
    {
        double clamped = Math.Clamp(Math.Round(raw, 1), minX, maxX);
        double rounded = Math.Round(clamped, 1);
        if (rounded < minX) rounded = Math.Ceiling(minX * 10.0) / 10.0;
        if (rounded > maxX) rounded = Math.Floor(maxX * 10.0) / 10.0;
        return Math.Clamp(rounded, minX, maxX);
    }

    private void EnsurePointContextMenu()
    {
        if (_pointMenu is not null) return;

        _deleteMenuItem = new ToolStripMenuItem
        {
            Tag = "danger"
        };
        _deleteMenuItem.Click += (_, _) =>
        {
            int idx = _contextMenuIndex;
            if (CanDelete(idx))
            {
                PointDeleteRequested?.Invoke(idx);
            }
        };

        _pointMenu = new ContextMenuStrip
        {
            Renderer = new ThemedSelect.ThemedMenuRenderer(),
            ShowImageMargin = false,
            Font = Theme.Font(9.25f)
        };
        _pointMenu.Items.Add(_deleteMenuItem);
    }

    private void ShowPointContextMenu(int index, Point location)
    {
        EnsurePointContextMenu();
        var p = Theme.Current;
        bool canDelete = CanDelete(index);
        _contextMenuIndex = index;

        _pointMenu!.BackColor = p.CardBg;
        _pointMenu.ForeColor = p.TextPrimary;

        _deleteMenuItem!.Text = I18n.T("Delete", "Sil");
        _deleteMenuItem.Enabled = canDelete;
        _deleteMenuItem.BackColor = p.CardBg;
        _deleteMenuItem.ForeColor = canDelete ? p.Danger : p.TextTertiary;

        _pointMenu.Show(this, location);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pointMenu?.Dispose();
            _pointMenu = null;
            _deleteMenuItem = null;
        }
        base.Dispose(disposing);
    }

    private int HitTestPoint(Point loc)
    {
        int best = -1;
        float bestDist = Theme.Sf(this, 13f);
        for (int i = 0; i < _screenPts.Length; i++)
        {
            float dx = loc.X - _screenPts[i].X;
            float dy = loc.Y - _screenPts[i].Y;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    private CurveHoverInfo? HitTestCurve(Point loc, ChartGeometry geom)
    {
        if (_screenPts.Length < 2) return null;
        if (loc.X < _screenPts[0].X || loc.X > _screenPts[^1].X) return null;

        int seg = -1;
        for (int i = 0; i < _screenPts.Length - 1; i++)
        {
            if (loc.X >= _screenPts[i].X && loc.X <= _screenPts[i + 1].X)
            {
                seg = i;
                break;
            }
        }
        if (seg < 0) return null;

        var p0 = _screenPts[seg];
        var p1 = _screenPts[seg + 1];
        float dx = p1.X - p0.X;
        float t = dx > 0.5f ? Math.Clamp((loc.X - p0.X) / dx, 0f, 1f) : 0f;
        float yScreen = p0.Y + t * (p1.Y - p0.Y);

        if (MathF.Abs(loc.Y - yScreen) > Theme.Sf(this, 14f))
        {
            return null;
        }

        double xVal = Math.Round(geom.XFromScreen(loc.X), 1);
        int br = Math.Clamp((int)Math.Round(geom.BrightnessFromScreen(yScreen)), _minBrightness, _maxBrightness);
        return new CurveHoverInfo(new PointF(loc.X, yScreen), xVal, br);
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

        if (Width < 120 || Height < 80) return;

        var geom = ComputeGeometry();
        var plot = geom.Plot;
        if (plot.Width <= 20 || plot.Height <= 20) return;

        using var gridPen = new Pen(p.ChartGrid, 1f);
        using var axisFont = Theme.Font(8f);
        using var axisBrush = new SolidBrush(p.TextTertiary);

        // Horizontal percentage grid lines
        for (int pct = 0; pct <= 100; pct += 25)
        {
            float y = geom.YOf(pct);
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            string label = I18n.IsTr ? $"%{pct}" : $"{pct}%";
            var sz = g.MeasureString(label, axisFont);
            g.DrawString(label, axisFont, axisBrush, plot.Left - sz.Width - 6f, y - sz.Height / 2f);
        }

        // X axis labels
        string unitSuffix = _isSensorMode ? " Y" : " lux";
        for (int i = 0; i <= 4; i++)
        {
            double xVal = (geom.MaxX * i) / 4.0;
            float x = geom.XOf(xVal);
            string lbl = $"{xVal:0}{unitSuffix}";
            var sz = g.MeasureString(lbl, axisFont);
            float tx = Math.Clamp(x - sz.Width / 2f, plot.Left - 8f, Width - sz.Width - 2f);
            g.DrawString(lbl, axisFont, axisBrush, tx, plot.Bottom + 7f);
        }

        // Last measurement vertical guide line + "Şu anki ışık" label
        if (_lastMeasuredX.HasValue)
        {
            float mx = geom.XOf(_lastMeasuredX.Value);
            using var markerPen = new Pen(Color.FromArgb(190, p.ChartMarker), 1.4f)
            {
                DashStyle = DashStyle.Dash
            };
            g.DrawLine(markerPen, mx, plot.Top, mx, plot.Bottom);
        }

        // Build piecewise-linear path matching AppConfig linear interpolation
        RebuildScreenCache();

        if (_screenPts.Length >= 2)
        {
            // Brightness stays at the first/last point's value outside the points (AppConfig clamps),
            // so draw the curve flat out to both edges of the plot instead of leaving a blank area.
            var linePts = new List<PointF>(_screenPts.Length + 2);
            if (_screenPts[0].X > plot.Left + 0.5f)
            {
                linePts.Add(new PointF(plot.Left, _screenPts[0].Y));
            }
            linePts.AddRange(_screenPts);
            if (_screenPts[^1].X < plot.Right - 0.5f)
            {
                linePts.Add(new PointF(plot.Right, _screenPts[^1].Y));
            }
            var curvePts = linePts.ToArray();

            using var curvePath = BuildLinearPath(curvePts);
            using var areaPath = (GraphicsPath)curvePath.Clone();
            areaPath.AddLine(curvePts[^1].X, plot.Bottom, curvePts[0].X, plot.Bottom);
            areaPath.CloseFigure();

            var gradRect = new RectangleF(plot.Left, plot.Top, plot.Width, plot.Height);
            using (var areaBrush = new LinearGradientBrush(
                gradRect,
                Color.FromArgb(62, p.Accent),
                Color.FromArgb(4, p.Accent),
                LinearGradientMode.Vertical))
            {
                g.FillPath(areaBrush, areaPath);
            }

            using var curvePen = new Pen(p.Accent, 2.7f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawPath(curvePen, curvePath);
        }

        // Last measurement marker dot + label at top of vertical line (drawn over curve area for clarity)
        if (_lastMeasuredX.HasValue)
        {
            float mx = geom.XOf(_lastMeasuredX.Value);
            float mr = Theme.Sf(this, 4f);
            using var mBrush = new SolidBrush(p.ChartMarker);
            g.FillEllipse(mBrush, mx - mr, plot.Top - mr * 0.75f, mr * 2f, mr * 2f);

            string guideText = I18n.T("Current light", "Şu anki ışık");
            using var guideFont = Theme.Bold(7.75f);
            var gSz = g.MeasureString(guideText, guideFont);
            float gPadX = Theme.Sf(this, 5f);
            float gPadY = Theme.Sf(this, 2f);
            float gW = gSz.Width + gPadX * 2f;
            float gH = gSz.Height + gPadY * 2f;
            float gapX = Theme.Sf(this, 6f);
            float gx = (mx + gapX + gW <= plot.Right)
                ? mx + gapX
                : Math.Max(plot.Left + 2f, mx - gapX - gW);
            float gy = plot.Top + Theme.Sf(this, 2f);
            var gRect = new RectangleF(gx, gy, gW, gH);

            using var gBg = new SolidBrush(Color.FromArgb(220, p.CardBg));
            g.FillRoundedRect(gBg, gRect, Theme.Sf(this, 5f));
            using var gBorder = new Pen(Color.FromArgb(110, p.ChartMarker), 1f);
            g.DrawRoundedRect(gBorder, gRect, Theme.Sf(this, 5f));
            g.DrawString(guideText, guideFont, mBrush, new PointF(gx + gPadX, gy + gPadY));
        }

        // Draw points
        using var fillBrush = new SolidBrush(p.ChartPointFill);
        using var strokePen = new Pen(p.Accent, Theme.Sf(this, 2.5f));
        using var haloBrush = new SolidBrush(Color.FromArgb(72, p.Accent));
        for (int i = 0; i < _screenPts.Length; i++)
        {
            var pt = _screenPts[i];
            bool isDragging = i == _dragIndex;
            bool isHovered = i == _hoverIndex;
            bool isSelected = i == _selectedIndex;

            float r = Theme.Sf(this, isDragging ? 8.0f : isHovered ? 7.2f : isSelected ? 6.2f : 5.2f);
            if (isSelected || isDragging)
            {
                float haloR = r + Theme.Sf(this, 3.8f);
                g.FillEllipse(haloBrush, pt.X - haloR, pt.Y - haloR, haloR * 2f, haloR * 2f);
            }

            g.FillEllipse(fillBrush, pt.X - r, pt.Y - r, r * 2f, r * 2f);
            g.DrawEllipse(strokePen, pt.X - r, pt.Y - r, r * 2f, r * 2f);
        }

        // Curve hover indicator dot
        if (_dragIndex < 0 && _hoverIndex < 0 && _curveHover.HasValue)
        {
            var cp = _curveHover.Value.ScreenPt;
            float cr = Theme.Sf(this, 4.2f);
            using var cBrush = new SolidBrush(p.Accent);
            g.FillEllipse(cBrush, cp.X - cr, cp.Y - cr, cr * 2f, cr * 2f);
        }

        // Tooltip for dragged point, hovered point, or hovered curve
        DrawTooltipIfActive(g, p);
    }

    private void DrawTooltipIfActive(Graphics g, ThemePalette p)
    {
        PointF anchor;
        double xVal;
        int br;

        int activeIdx = _dragIndex >= 0 ? _dragIndex : _hoverIndex;
        if (activeIdx >= 0 && activeIdx < _points.Count && activeIdx < _screenPts.Length)
        {
            var dp = _points[activeIdx];
            anchor = _screenPts[activeIdx];
            xVal = dp.X;
            br = Math.Clamp(dp.Brightness, _minBrightness, _maxBrightness);
        }
        else if (_curveHover.HasValue)
        {
            anchor = _curveHover.Value.ScreenPt;
            xVal = _curveHover.Value.XVal;
            br = _curveHover.Value.Brightness;
        }
        else
        {
            return;
        }

        string xStr;
        if (_isSensorMode)
        {
            double estLux = AppConfig.EstimateLuxFromSensorY(xVal, _luxScaleK, _luxGamma);
            xStr = $"Y {xVal:0.0} (~{estLux:0} lux)";
        }
        else
        {
            xStr = $"~{xVal:0} lux";
        }
        string brStr = I18n.IsTr ? $"%{br}" : $"{br}%";
        string tip = $"{xStr} → {brStr}";

        using var tipFont = Theme.Bold(8.25f);
        var sz = g.MeasureString(tip, tipFont);
        float padX = Theme.Sf(this, 7f);
        float padY = Theme.Sf(this, 4f);
        float boxW = sz.Width + padX * 2f;
        float boxH = sz.Height + padY * 2f;
        float boxX = Math.Clamp(anchor.X - boxW / 2f, 4f, Width - boxW - 4f);

        float margin = Theme.Sf(this, 11f);
        float boxY = anchor.Y - boxH - margin;
        if (boxY < 2f)
        {
            boxY = Math.Min(Height - boxH - 2f, anchor.Y + margin + Theme.Sf(this, 2f));
        }

        var tipRect = new RectangleF(boxX, boxY, boxW, boxH);
        using var tipBg = new SolidBrush(p.ChartTooltipBg);
        g.FillRoundedRect(tipBg, tipRect, Theme.Sf(this, 7f));
        using var tipFg = new SolidBrush(p.ChartTooltipText);
        g.DrawString(tip, tipFont, tipFg, new PointF(boxX + padX, boxY + padY));
    }

    private static GraphicsPath BuildLinearPath(PointF[] pts)
    {
        var path = new GraphicsPath();
        if (pts.Length >= 2)
        {
            path.AddLines(pts);
        }
        return path;
    }
}
