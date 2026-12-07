using System.Drawing;
using System.Windows.Forms;
using AutoCamBrightness.Ui.Controls;

namespace AutoCamBrightness.Ui.Pages;

internal sealed class CalibrationPage : UserControl
{
    private const int MaxUndoSteps = 20;

    private readonly AppConfig _config;
    private readonly BrightnessPreview _preview;
    private readonly Func<int?> _getCurrentBrightness;
    private readonly NoFocusScrollPanel _scrollHost;
    private readonly Panel _content;
    private readonly ToolTip _anchorToolTip = new();

    private readonly Label _lblIntroHint;
    private readonly RoundedCard _modeCard;
    private readonly IosSettingRow _modeRow;
    private readonly ThemedSelect _cmbMode;

    private readonly RoundedCard _chartCard;
    private readonly Label _lblChartTitle;
    private readonly Label _lblChartSub;
    private readonly RoundedBadge _previewChip;
    private readonly SecondaryButton _btnUndo;
    private readonly SecondaryButton _btnReset;
    private readonly CurveChart _chart;

    private readonly Label _lblPointsTitle;
    private readonly RoundedCard _pointsCard;
    private readonly List<IosSettingRow> _pointRows = [];

    private readonly List<CurveSnapshot> _undoHistory = [];

    private bool _suppressEvents;
    private double? _lastSensorY;
    private double? _lastLux;

    private CurveSnapshot? _dragStartSnapshot;
    private double _dragStartX;
    private int _dragStartBrightness;
    private bool _isPreviewActive;

    private sealed record CurveSnapshot(
        int MinBrightness,
        int MaxBrightness,
        List<SensorCalibrationPoint> SensorCurve,
        List<LuxCurvePoint> LuxBrightnessCurve);

    public event Action? CurveChanged;

    public int PointCount => _config.Mode == CalibrationMode.DirectSensorY
        ? _config.SensorCurve.Count
        : _config.LuxBrightnessCurve.Count;

    public CalibrationPage(
        AppConfig config,
        BrightnessPreview preview,
        Func<int?> getCurrentBrightness)
    {
        _config = config;
        _preview = preview;
        _getCurrentBrightness = getCurrentBrightness;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);

        _scrollHost = new NoFocusScrollPanel
        {
            Dock = DockStyle.Fill
        };
        _content = new Panel();
        _scrollHost.Resize += (_, _) => LayoutContent();

        _lblIntroHint = new Label();

        _modeCard = new RoundedCard();
        _cmbMode = new ThemedSelect();
        _cmbMode.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.Mode = _cmbMode.SelectedIndex == 0
                ? CalibrationMode.DirectSensorY
                : CalibrationMode.EstimatedLux;
            _config.Save();
            RefreshCurveAndPoints(-1);
            CurveChanged?.Invoke();
        };
        _modeRow = new IosSettingRow(_cmbMode);
        _modeCard.Controls.Add(_modeRow);

        _chartCard = new RoundedCard();
        _lblChartTitle = new Label { AutoEllipsis = true };
        _lblChartSub = new Label();
        _previewChip = new RoundedBadge { Visible = false, IsSuccessTone = true };
        _btnUndo = new SecondaryButton { IsPill = true, Tone = SecondaryTone.Neutral, Enabled = false };
        _btnUndo.Click += (_, _) => Undo();
        _btnReset = new SecondaryButton { IsPill = true };
        _btnReset.Click += (_, _) => ResetDefaults();

        _chart = new CurveChart();
        _chart.PointDragging += OnChartPointDragging;
        _chart.PointDragCompleted += OnChartPointDragCompleted;
        _chart.PointDragCancelled += OnChartPointDragCancelled;
        _chart.PointAddRequested += OnChartPointAddRequested;
        _chart.PointDeleteRequested += idx => DeletePoint(_config.Mode == CalibrationMode.DirectSensorY, idx);
        _chart.UndoRequested += Undo;

        _chartCard.Controls.Add(_lblChartTitle);
        _chartCard.Controls.Add(_lblChartSub);
        _chartCard.Controls.Add(_previewChip);
        _chartCard.Controls.Add(_btnUndo);
        _chartCard.Controls.Add(_btnReset);
        _chartCard.Controls.Add(_chart);

        _lblPointsTitle = new Label();
        _pointsCard = new RoundedCard { DrawRowSeparators = true };

        _content.Controls.Add(_lblIntroHint);
        _content.Controls.Add(_modeCard);
        _content.Controls.Add(_chartCard);
        _content.Controls.Add(_lblPointsTitle);
        _content.Controls.Add(_pointsCard);

        _scrollHost.Controls.Add(_content);
        Controls.Add(_scrollHost);

        ApplyTheme();
        ApplyLocalization();
        RefreshCurveAndPoints();
    }

    public void Relayout() => LayoutContent();

    public void ResetScroll() => _scrollHost.ResetScroll(_content);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Visible && keyData == (Keys.Control | Keys.Z) && _undoHistory.Count > 0 && !_chart.IsDragging)
        {
            Undo();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _anchorToolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    public void SetLastMeasurement(LightMeasurement measurement)
    {
        _lastSensorY = measurement.EffectiveY;
        _lastLux = measurement.EstimatedLux;
        RefreshCurveAndPoints();
    }

    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _scrollHost.BackColor = p.WindowBg;
        _content.BackColor = p.WindowBg;
        Theme.ApplyScrollTheme(_scrollHost, p.IsDark);

        _lblIntroHint.Font = Theme.Font(8.75f);
        _lblIntroHint.ForeColor = p.TextSecondary;
        _lblIntroHint.BackColor = p.WindowBg;

        _lblChartTitle.Font = Theme.Bold(10.5f);
        _lblChartTitle.ForeColor = p.TextPrimary;
        _lblChartTitle.BackColor = p.CardBg;

        _lblChartSub.Font = Theme.Font(8.5f);
        _lblChartSub.ForeColor = p.TextSecondary;
        _lblChartSub.BackColor = p.CardBg;

        _lblPointsTitle.Font = Theme.Bold(8.5f);
        _lblPointsTitle.ForeColor = p.TextTertiary;
        _lblPointsTitle.BackColor = p.WindowBg;

        LayoutContent();
        Invalidate(true);
    }

    public void ApplyLocalization()
    {
        _lblIntroHint.Text = I18n.T(
            "For most users, the settings on the Brightness page are enough.",
            "Çoğu kişi için Parlaklık sayfasındaki ayarlar yeterlidir.");

        _suppressEvents = true;
        try
        {
            _modeRow.Title = I18n.T("Calibration Mode", "Kalibrasyon Modu");
            _modeRow.Subtitle = I18n.T(
                "Sensor Y works best for most webcams",
                "Çoğu kamera için Sensör Y daha kararlıdır");
            _cmbMode.SetItems(
                [
                    I18n.T("Sensor Y (0–255) · Recommended", "Sensör Y (0–255) · Önerilen"),
                    I18n.T("Estimated Lux Curve", "Tahmini Lux Eğrisi")
                ],
                _config.Mode == CalibrationMode.DirectSensorY ? 0 : 1);
        }
        finally
        {
            _suppressEvents = false;
        }

        _lblChartTitle.Text = I18n.T("Light → Brightness Curve", "Işık → Parlaklık Eğrisi");
        _lblChartSub.Text = _config.Mode == CalibrationMode.DirectSensorY
            ? I18n.T("Target brightness based on camera sensor luminance (Y)", "Kamera sensör parlaklığına (Y) göre hedeflenen ekran parlaklığı")
            : I18n.T("Target brightness based on estimated ambient light (Lux)", "Ölçülen ortam ışığına (Lux) göre hedeflenen ekran parlaklığı");
        _previewChip.Text = I18n.T("Preview", "Önizleme");
        _btnUndo.Text = I18n.T("Undo", "Geri al");
        _btnReset.Text = I18n.T("Reset to Defaults", "Varsayılana Sıfırla");
        _lblPointsTitle.Text = I18n.T("SAVED POINTS", "KAYITLI NOKTALAR");

        RefreshCurveAndPoints();
    }

    public void RefreshCurveAndPoints(int? preserveSelectedIndex = null)
    {
        bool isSensor = _config.Mode == CalibrationMode.DirectSensorY;
        _lblChartSub.Text = isSensor
            ? I18n.T("Target brightness based on camera sensor luminance (Y)", "Kamera sensör parlaklığına (Y) göre hedeflenen ekran parlaklığı")
            : I18n.T("Target brightness based on estimated ambient light (Lux)", "Ölçülen ortam ışığına (Lux) göre hedeflenen ekran parlaklığı");

        var chartPts = isSensor
            ? _config.SensorCurve.Select(pt => new ChartDataPoint(pt.SensorY, pt.Brightness, pt.Note))
            : _config.LuxBrightnessCurve.Select(pt => new ChartDataPoint(pt.Lux, pt.Brightness, ""));

        _chart.SetData(
            chartPts,
            isSensorMode: isSensor,
            lastMeasuredX: isSensor ? _lastSensorY : _lastLux,
            minBrightness: _config.MinBrightness,
            maxBrightness: _config.MaxBrightness,
            luxScaleK: _config.LuxCalibrationScaleK,
            luxGamma: _config.LuxCalibrationGamma,
            selectedIndex: preserveSelectedIndex);

        RebuildPointRows(isSensor);
        LayoutContent();
    }

    private CurveSnapshot CaptureSnapshot() => new(
        _config.MinBrightness,
        _config.MaxBrightness,
        _config.SensorCurve.Select(p => new SensorCalibrationPoint(p.SensorY, p.Brightness, p.Note)).ToList(),
        _config.LuxBrightnessCurve.Select(p => new LuxCurvePoint(p.Lux, p.Brightness)).ToList());

    private void PushUndo(CurveSnapshot snap)
    {
        if (_undoHistory.Count >= MaxUndoSteps)
        {
            _undoHistory.RemoveAt(0);
        }
        _undoHistory.Add(snap);
        _btnUndo.Enabled = true;
    }

    private void RestoreSnapshot(CurveSnapshot snap)
    {
        _config.MinBrightness = snap.MinBrightness;
        _config.MaxBrightness = snap.MaxBrightness;
        _config.SensorCurve = snap.SensorCurve
            .Select(p => new SensorCalibrationPoint(p.SensorY, p.Brightness, p.Note))
            .ToList();
        _config.LuxBrightnessCurve = snap.LuxBrightnessCurve
            .Select(p => new LuxCurvePoint(p.Lux, p.Brightness))
            .ToList();
    }

    private void Undo()
    {
        if (_undoHistory.Count == 0 || _chart.IsDragging) return;
        var snap = _undoHistory[^1];
        _undoHistory.RemoveAt(_undoHistory.Count - 1);
        _btnUndo.Enabled = _undoHistory.Count > 0;

        RestoreSnapshot(snap);
        _config.Save();
        RefreshCurveAndPoints(-1);
        CurveChanged?.Invoke();
    }

    private void OnChartPointDragging(int index, double newX, int newBr)
    {
        bool isSensor = _config.Mode == CalibrationMode.DirectSensorY;
        int count = isSensor ? _config.SensorCurve.Count : _config.LuxBrightnessCurve.Count;
        if (index < 0 || index >= count) return;

        if (_dragStartSnapshot is null)
        {
            _dragStartSnapshot = CaptureSnapshot();
            _dragStartX = isSensor ? _config.SensorCurve[index].SensorY : _config.LuxBrightnessCurve[index].Lux;
            _dragStartBrightness = isSensor ? _config.SensorCurve[index].Brightness : _config.LuxBrightnessCurve[index].Brightness;
        }

        if (!_isPreviewActive && newBr != _dragStartBrightness)
        {
            _isPreviewActive = true;
            _previewChip.Visible = true;
            LayoutChartHeader(_chartCard.Width);
            _preview.BeginPreview(_getCurrentBrightness());
        }
        if (_isPreviewActive)
        {
            _preview.UpdatePreview(newBr);
        }

        if (isSensor)
        {
            _config.SensorCurve[index].SensorY = newX;
            _config.SensorCurve[index].Brightness = newBr;
        }
        else
        {
            _config.LuxBrightnessCurve[index].Lux = newX;
            _config.LuxBrightnessCurve[index].Brightness = newBr;
        }

        UpdatePointRowsLive(isSensor, index, newX, newBr);
    }

    private void OnChartPointDragCompleted(int index, double finalX, int finalBr)
    {
        EndLivePreview();

        var startSnap = _dragStartSnapshot;
        _dragStartSnapshot = null;

        bool isSensor = _config.Mode == CalibrationMode.DirectSensorY;
        int count = isSensor ? _config.SensorCurve.Count : _config.LuxBrightnessCurve.Count;
        bool changed = startSnap is not null &&
                       (Math.Abs(finalX - _dragStartX) > 1e-6 || finalBr != _dragStartBrightness);

        if (changed && startSnap is not null && index >= 0 && index < count)
        {
            PushUndo(startSnap);

            if (index == 0)
            {
                _config.ApplyBrightnessBounds(finalBr, startSnap.MaxBrightness);
            }
            else if (index == count - 1)
            {
                _config.ApplyBrightnessBounds(startSnap.MinBrightness, finalBr);
            }
            else if (isSensor)
            {
                var pt = _config.SensorCurve[index];
                pt.SensorY = finalX;
                pt.Brightness = finalBr;
                if (Math.Abs(finalX - _dragStartX) > 1e-6 &&
                    (string.IsNullOrWhiteSpace(pt.Note) || pt.Note.StartsWith("~")))
                {
                    double estLux = _config.EstimateLuxFromSensorY(finalX);
                    pt.Note = $"~{estLux:0} Lux · {BrightnessPage.DescribeLuxWord(estLux)}";
                }
            }
            else
            {
                var pt = _config.LuxBrightnessCurve[index];
                pt.Lux = finalX;
                pt.Brightness = finalBr;
            }

            _config.Save();
            CurveChanged?.Invoke();
        }
        else if (startSnap is not null)
        {
            RestoreSnapshot(startSnap);
        }

        RefreshCurveAndPoints(preserveSelectedIndex: index);
    }

    private void OnChartPointDragCancelled()
    {
        EndLivePreview();
        if (_dragStartSnapshot is not null)
        {
            RestoreSnapshot(_dragStartSnapshot);
            _dragStartSnapshot = null;
        }
        RefreshCurveAndPoints();
    }

    private void EndLivePreview()
    {
        if (!_isPreviewActive) return;
        _isPreviewActive = false;
        _previewChip.Visible = false;
        LayoutChartHeader(_chartCard.Width);
        _preview.EndPreview();
    }

    private void OnChartPointAddRequested(double x, int brightness)
    {
        PushUndo(CaptureSnapshot());
        int newIdx;
        if (_config.Mode == CalibrationMode.DirectSensorY)
        {
            double roundedX = Math.Round(x, 1);
            double estLux = _config.EstimateLuxFromSensorY(roundedX);
            string note = $"~{estLux:0} Lux · {BrightnessPage.DescribeLuxWord(estLux)}";
            var added = new SensorCalibrationPoint(roundedX, brightness, note);
            _config.SensorCurve.Add(added);
            _config.SensorCurve = _config.SensorCurve.OrderBy(p => p.SensorY).ToList();
            newIdx = _config.SensorCurve.IndexOf(added);
        }
        else
        {
            var added = new LuxCurvePoint(Math.Round(x, 1), brightness);
            _config.LuxBrightnessCurve.Add(added);
            _config.LuxBrightnessCurve = _config.LuxBrightnessCurve.OrderBy(p => p.Lux).ToList();
            newIdx = _config.LuxBrightnessCurve.IndexOf(added);
        }

        _config.Save();
        RefreshCurveAndPoints(preserveSelectedIndex: newIdx);
        CurveChanged?.Invoke();
    }

    private void UpdatePointRowsLive(bool isSensor, int draggedIndex, double newX, int newBr)
    {
        int count = isSensor ? _config.SensorCurve.Count : _config.LuxBrightnessCurve.Count;
        if (_pointRows.Count != count) return;

        int baseMin = _dragStartSnapshot?.MinBrightness ?? _config.MinBrightness;
        int baseMax = _dragStartSnapshot?.MaxBrightness ?? _config.MaxBrightness;
        int effMin = draggedIndex == 0 ? newBr : baseMin;
        int effMax = draggedIndex == count - 1 ? newBr : baseMax;

        for (int i = 0; i < count; i++)
        {
            var row = _pointRows[i];
            if (isSensor)
            {
                var pt = _config.SensorCurve[i];
                string note = pt.Note;
                if (i == draggedIndex && i > 0 && i < count - 1 &&
                    Math.Abs(newX - _dragStartX) > 1e-6 &&
                    (string.IsNullOrWhiteSpace(note) || note.StartsWith("~")))
                {
                    double estLux = _config.EstimateLuxFromSensorY(newX);
                    note = $"~{estLux:0} Lux · {BrightnessPage.DescribeLuxWord(estLux)}";
                }
                row.Title = FormatSensorTitle(pt.SensorY, note);
                int clampedBr = Math.Clamp(pt.Brightness, effMin, effMax);
                if (row.Controls.Count > 0 && row.Controls[0] is PointRowAccessory acc)
                {
                    acc.SetBrightness(clampedBr);
                }
            }
            else
            {
                var pt = _config.LuxBrightnessCurve[i];
                row.Title = FormatLuxTitle(pt.Lux);
                int clampedBr = Math.Clamp(pt.Brightness, effMin, effMax);
                if (row.Controls.Count > 0 && row.Controls[0] is PointRowAccessory acc)
                {
                    acc.SetBrightness(clampedBr);
                }
            }
        }
    }

    private static string FormatSensorTitle(double sensorY, string? note)
    {
        string notePart = string.IsNullOrWhiteSpace(note) ? "" : $" · {note}";
        return $"Y {sensorY:0.0}{notePart}";
    }

    private static string FormatLuxTitle(double lux) =>
        $"~{lux:0.0} lux · {BrightnessPage.DescribeLuxWord(lux)}";

    private void RebuildPointRows(bool isSensor)
    {
        foreach (var c in _pointRows)
        {
            _pointsCard.Controls.Remove(c);
            c.Dispose();
        }
        _pointRows.Clear();

        if (isSensor)
        {
            var pts = _config.SensorCurve;
            for (int i = 0; i < pts.Count; i++)
            {
                int index = i;
                var pt = pts[i];
                (bool canDelete, string? tip) = GetDeleteState(i, pts.Count);
                AddPointRow(FormatSensorTitle(pt.SensorY, pt.Note), pt.Brightness, canDelete, tip, () => DeletePoint(isSensor: true, index));
            }
        }
        else
        {
            var pts = _config.LuxBrightnessCurve;
            for (int i = 0; i < pts.Count; i++)
            {
                int index = i;
                var pt = pts[i];
                (bool canDelete, string? tip) = GetDeleteState(i, pts.Count);
                AddPointRow(FormatLuxTitle(pt.Lux), pt.Brightness, canDelete, tip, () => DeletePoint(isSensor: false, index));
            }
        }
    }

    private static (bool CanDelete, string? DisabledTip) GetDeleteState(int index, int count)
    {
        if (index == 0)
        {
            return (false, I18n.T(
                "Darkest anchor — adjust with \"In the dark\" on the Brightness page or drag vertically",
                "Karanlıkta uç noktası — Parlaklık sayfasındaki \"Karanlıkta\" ile veya dikey sürükleyerek değiştirilir"));
        }
        if (index == count - 1)
        {
            return (false, I18n.T(
                "Brightest anchor — adjust with \"In bright light\" on the Brightness page or drag vertically",
                "Aydınlıkta uç noktası — Parlaklık sayfasındaki \"Aydınlıkta\" ile veya dikey sürükleyerek değiştirilir"));
        }
        return (count > 2, null);
    }

    private void AddPointRow(string label, int brightness, bool canDelete, string? disabledTip, Action onDelete)
    {
        var rowRight = new PointRowAccessory(brightness, canDelete, disabledTip, _anchorToolTip, onDelete);
        var row = new IosSettingRow(rowRight)
        {
            Title = label,
            HasDot = true,
            DotColor = Theme.Current.Accent
        };
        _pointsCard.Controls.Add(row);
        _pointRows.Add(row);
    }

    private void DeletePoint(bool isSensor, int index)
    {
        if (isSensor)
        {
            if (_config.SensorCurve.Count <= 2 || index <= 0 || index >= _config.SensorCurve.Count - 1) return;
            PushUndo(CaptureSnapshot());
            _config.SensorCurve.RemoveAt(index);
        }
        else
        {
            if (_config.LuxBrightnessCurve.Count <= 2 || index <= 0 || index >= _config.LuxBrightnessCurve.Count - 1) return;
            PushUndo(CaptureSnapshot());
            _config.LuxBrightnessCurve.RemoveAt(index);
        }

        _config.Save();
        RefreshCurveAndPoints(-1);
        CurveChanged?.Invoke();
    }

    private void ResetDefaults()
    {
        PushUndo(CaptureSnapshot());
        if (_config.Mode == CalibrationMode.DirectSensorY)
        {
            _config.SensorCurve = AppConfig.CreateDefaultSensorCurve();
        }
        else
        {
            _config.LuxBrightnessCurve = AppConfig.CreateDefaultLuxCurve();
        }
        _config.Save();
        RefreshCurveAndPoints(-1);
        CurveChanged?.Invoke();
    }

    private int LayoutChartHeader(int contentW)
    {
        int S(int px) => Theme.S(this, px);

        int btnResetW = Math.Max(S(126), TextRenderer.MeasureText(_btnReset.Text, Theme.Bold(9.5f)).Width + S(24));
        int btnUndoW = Math.Max(S(68), TextRenderer.MeasureText(_btnUndo.Text, Theme.Bold(9.5f)).Width + S(22));
        int btnH = S(28);
        int gap = S(8);

        _btnReset.Bounds = new Rectangle(contentW - S(18) - btnResetW, S(15), btnResetW, btnH);
        _btnUndo.Bounds = new Rectangle(_btnReset.Left - gap - btnUndoW, S(15), btnUndoW, btnH);

        int titleRightLimit = _btnUndo.Left;
        if (_previewChip.Visible)
        {
            int chipW = Math.Max(S(78), TextRenderer.MeasureText(_previewChip.Text, Theme.Bold(8.75f)).Width + S(20));
            int chipH = S(24);
            _previewChip.Bounds = new Rectangle(_btnUndo.Left - gap - chipW, S(17), chipW, chipH);
            titleRightLimit = _previewChip.Left;
        }

        int titleH = Math.Max(S(22), _lblChartTitle.PreferredHeight + S(2));
        int subH = Math.Max(S(18), _lblChartSub.PreferredHeight + S(2));
        _lblChartTitle.Bounds = new Rectangle(S(18), S(14), Math.Max(S(100), titleRightLimit - S(28)), titleH);
        _lblChartSub.Bounds = new Rectangle(S(18), _lblChartTitle.Bottom + S(2), Math.Max(S(120), _btnUndo.Left - S(28)), subH);
        return S(20) + titleH + subH;
    }

    private void LayoutContent()
    {
        int S(int px) => Theme.S(this, px);

        int availW = _scrollHost.ClientSize.Width;
        int padH = S(24);
        int padTop = S(18);
        int padBot = S(24);
        (int left, int contentW) = Theme.GetCenteredPageBounds(this, availW, padH, minWidth: 320, maxWidth: 1100);
        int y = padTop;

        int introH = Math.Max(S(20), TextRenderer.MeasureText(
            _lblIntroHint.Text,
            _lblIntroHint.Font,
            new Size(Math.Max(S(120), contentW - S(8)), int.MaxValue),
            TextFormatFlags.WordBreak).Height + S(2));
        _lblIntroHint.Bounds = new Rectangle(left + S(4), y, contentW - S(8), introH);
        y += introH + S(10);

        _cmbMode.Size = new Size(S(245), S(32));
        _modeRow.UpdateRecommendedHeight();
        _modeCard.Bounds = new Rectangle(left, y, contentW, _modeRow.Height + 2);
        _modeRow.Bounds = new Rectangle(1, 1, contentW - 2, _modeRow.Height);
        y += _modeCard.Height + S(14);

        int chartHeaderH = LayoutChartHeader(contentW);
        int chartH = S(205);
        int chartCardH = chartHeaderH + chartH + S(12);
        _chartCard.Bounds = new Rectangle(left, y, contentW, chartCardH);
        _chart.Bounds = new Rectangle(S(10), chartHeaderH, contentW - S(20), chartH);
        y += chartCardH + S(16);

        int ptsHeaderH = Math.Max(S(18), _lblPointsTitle.PreferredHeight + S(2));
        _lblPointsTitle.Bounds = new Rectangle(left + S(14), y, contentW - S(28), ptsHeaderH);
        y += ptsHeaderH + S(4);

        int rowY = 1;
        foreach (var row in _pointRows)
        {
            if (row.Controls.Count > 0 && row.Controls[0] is PointRowAccessory acc)
            {
                acc.UpdateScaledSize();
            }
            row.UpdateRecommendedHeight();
            row.Bounds = new Rectangle(1, rowY, contentW - 2, row.Height);
            rowY += row.Height;
        }
        if (_pointRows.Count == 0) rowY = S(48) + 1;
        _pointsCard.Bounds = new Rectangle(left, y, contentW, rowY + 1);

        _scrollHost.UpdateContentLayout(_content, _pointsCard.Bottom + padBot);
    }

    private sealed class PointRowAccessory : Control
    {
        private string _pctText;
        private readonly SecondaryButton _btnDelete;
        private readonly string? _disabledTip;
        private readonly ToolTip _toolTip;
        private bool _hoverDisabledBtn;

        public PointRowAccessory(int brightness, bool canDelete, string? disabledTip, ToolTip toolTip, Action onDelete)
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;

            _pctText = FormatPct(brightness);
            _disabledTip = disabledTip;
            _toolTip = toolTip;
            _btnDelete = new SecondaryButton
            {
                IsPill = true,
                Tone = canDelete ? SecondaryTone.Danger : SecondaryTone.Neutral,
                Glyph = SecondaryGlyph.DeleteCross,
                Enabled = canDelete,
                TabStop = canDelete
            };
            if (canDelete)
            {
                _btnDelete.Click += (_, _) => onDelete();
            }
            Controls.Add(_btnDelete);
            UpdateScaledSize();
        }

        public void SetBrightness(int brightness)
        {
            string next = FormatPct(brightness);
            if (_pctText == next) return;
            _pctText = next;
            Invalidate();
        }

        private static string FormatPct(int brightness) =>
            I18n.IsTr ? $"%{brightness}" : $"{brightness}%";

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_btnDelete.Enabled || string.IsNullOrEmpty(_disabledTip)) return;
            bool over = _btnDelete.Bounds.Contains(e.Location);
            if (over != _hoverDisabledBtn)
            {
                _hoverDisabledBtn = over;
                _toolTip.SetToolTip(this, over ? _disabledTip : null);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverDisabledBtn)
            {
                _hoverDisabledBtn = false;
                _toolTip.SetToolTip(this, null);
            }
        }

        public void UpdateScaledSize()
        {
            int btnS = Theme.S(this, 26);
            int w = Theme.S(this, 94);
            int h = Theme.S(this, 28);
            Size = new Size(w, h);
            _btnDelete.Bounds = new Rectangle(w - btnS - Theme.S(this, 2), (h - btnS) / 2, btnS, btnS);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var bg = new SolidBrush(Theme.Current.CardBg);
            e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var p = Theme.Current;

            float pillW = Theme.Sf(this, 56f);
            float pillH = Height - Theme.Sf(this, 3f);
            var pillRect = new RectangleF(0.5f, (Height - pillH) / 2f, pillW, pillH);
            using (var pillBg = new SolidBrush(p.AccentSoft))
            {
                g.FillRoundedRect(pillBg, pillRect, pillRect.Height / 2f);
            }
            using var font = Theme.Bold(8.75f);
            using var fg = new SolidBrush(p.Accent);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(_pctText, font, fg, pillRect, sf);
        }
    }
}
