using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using AutoCamBrightness.Ui.Controls;

namespace AutoCamBrightness.Ui.Pages;

internal sealed class AdvancedPage : UserControl
{
    private readonly AppConfig _config;
    private readonly NoFocusScrollPanel _scrollHost;
    private readonly Panel _content;

    private readonly Label _lblGeneralHeader;
    private readonly RoundedCard _generalCard;
    private readonly IosSettingRow _rowLanguage;
    private readonly ThemedSelect _cmbLanguage;
    private readonly IosSettingRow _rowCamera;
    private readonly ThemedSelect _cmbCamera;
    private readonly IosSettingRow _rowSmooth;
    private readonly IosToggle _tglSmooth;
    private readonly IosSettingRow _rowTransitionMs;
    private readonly NumericStepper _numTransitionMs;
    private readonly IosSettingRow _rowMinThreshold;
    private readonly NumericStepper _numMinThreshold;
    private readonly IosSettingRow _rowWakeDelay;
    private readonly NumericStepper _numWakeDelay;
    private readonly IosSettingRow _rowCooldown;
    private readonly NumericStepper _numCooldown;
    private readonly IosSettingRow _rowLogging;
    private readonly IosToggle _tglLogging;

    private readonly Label _lblSensorHeader;
    private readonly RoundedCard _sensorCard;
    private readonly CollapseHeaderButton _sensorCollapseHeader;
    private readonly Panel _sensorBody;
    private readonly IosSettingRow _rowFixedExp;
    private readonly IosToggle _tglFixedExp;
    private readonly IosSettingRow _rowExpStep;
    private readonly NumericStepper _numExpStep;
    private readonly IosSettingRow _rowLockWb;
    private readonly IosToggle _tglLockWb;
    private readonly IosSettingRow _rowWaitStable;
    private readonly IosToggle _tglWaitStable;
    private readonly IosSettingRow _rowStableThreshold;
    private readonly NumericStepper _numStableThreshold;
    private readonly IosSettingRow _rowWarmup;
    private readonly NumericStepper _numWarmup;
    private readonly IosSettingRow _rowSample;
    private readonly NumericStepper _numSample;
    private readonly IosSettingRow _rowPeriphery;
    private readonly NumericStepper _numPeriphery;
    private readonly IosSettingRow _rowLuxK;
    private readonly NumericStepper _numLuxK;
    private readonly IosSettingRow _rowLuxGamma;
    private readonly NumericStepper _numLuxGamma;

    private readonly Label _lblFilesHeader;
    private readonly RoundedCard _filesCard;
    private readonly IosSettingRow _rowOpenLog;
    private readonly SecondaryButton _btnOpenLog;
    private readonly IosSettingRow _rowOpenConfig;
    private readonly SecondaryButton _btnOpenConfig;

    private readonly List<string> _cameraNames = [];
    private bool _camerasLoaded;
    private bool _sensorExpanded;
    private bool _suppressEvents;

    public event Action? LanguageChanged;

    public AdvancedPage(AppConfig config)
    {
        _config = config;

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

        _lblGeneralHeader = new Label();
        _generalCard = new RoundedCard { DrawRowSeparators = true };
        _cmbLanguage = new ThemedSelect();
        _cmbCamera = new ThemedSelect();
        _tglSmooth = new IosToggle();
        _numTransitionMs = new NumericStepper { Minimum = 0, Maximum = 3000, Increment = 100 };
        _numMinThreshold = new NumericStepper { Minimum = 0, Maximum = 25, Increment = 1 };
        _numWakeDelay = new NumericStepper { Minimum = 0, Maximum = 15000, Increment = 100 };
        _numCooldown = new NumericStepper { Minimum = 0, Maximum = 300, Increment = 1 };
        _tglLogging = new IosToggle();

        _rowLanguage = new IosSettingRow(_cmbLanguage);
        _rowCamera = new IosSettingRow(_cmbCamera);
        _rowSmooth = new IosSettingRow(_tglSmooth);
        _rowTransitionMs = new IosSettingRow(_numTransitionMs);
        _rowMinThreshold = new IosSettingRow(_numMinThreshold);
        _rowWakeDelay = new IosSettingRow(_numWakeDelay);
        _rowCooldown = new IosSettingRow(_numCooldown);
        _rowLogging = new IosSettingRow(_tglLogging);
        _generalCard.Controls.AddRange([
            _rowLanguage, _rowCamera, _rowSmooth, _rowTransitionMs, _rowMinThreshold, _rowWakeDelay, _rowCooldown, _rowLogging
        ]);

        _lblSensorHeader = new Label();
        _sensorCard = new RoundedCard();
        _sensorBody = new Panel { Visible = false };
        _sensorCollapseHeader = new CollapseHeaderButton();
        _sensorCollapseHeader.Click += (_, _) =>
        {
            _sensorExpanded = !_sensorExpanded;
            _sensorCollapseHeader.Expanded = _sensorExpanded;
            _sensorBody.Visible = _sensorExpanded;
            LayoutContent();
            _sensorCard.Invalidate(true);
        };

        _tglFixedExp = new IosToggle();
        _numExpStep = new NumericStepper { Minimum = -11, Maximum = -2, Increment = 1 };
        _tglLockWb = new IosToggle();
        _tglWaitStable = new IosToggle();
        _numStableThreshold = new NumericStepper { Minimum = 0.2m, Maximum = 10.0m, Increment = 0.2m, DecimalPlaces = 1 };
        _numWarmup = new NumericStepper { Minimum = 2, Maximum = 40, Increment = 1 };
        _numSample = new NumericStepper { Minimum = 1, Maximum = 25, Increment = 1 };
        _numPeriphery = new NumericStepper { Minimum = 0, Maximum = 100, Increment = 5 };
        _numLuxK = new NumericStepper { Minimum = 1.0m, Maximum = 100.0m, Increment = 0.5m, DecimalPlaces = 3 };
        _numLuxGamma = new NumericStepper { Minimum = 0.1m, Maximum = 1.5m, Increment = 0.01m, DecimalPlaces = 4 };

        _rowFixedExp = new IosSettingRow(_tglFixedExp);
        _rowExpStep = new IosSettingRow(_numExpStep);
        _rowLockWb = new IosSettingRow(_tglLockWb);
        _rowWaitStable = new IosSettingRow(_tglWaitStable);
        _rowStableThreshold = new IosSettingRow(_numStableThreshold);
        _rowWarmup = new IosSettingRow(_numWarmup);
        _rowSample = new IosSettingRow(_numSample);
        _rowPeriphery = new IosSettingRow(_numPeriphery);
        _rowLuxK = new IosSettingRow(_numLuxK);
        _rowLuxGamma = new IosSettingRow(_numLuxGamma);

        _sensorBody.Controls.AddRange([
            _rowFixedExp, _rowExpStep, _rowLockWb, _rowWaitStable, _rowStableThreshold,
            _rowWarmup, _rowSample, _rowPeriphery, _rowLuxK, _rowLuxGamma
        ]);
        _sensorCard.Controls.Add(_sensorCollapseHeader);
        _sensorCard.Controls.Add(_sensorBody);

        _lblFilesHeader = new Label();
        _filesCard = new RoundedCard { DrawRowSeparators = true };
        _btnOpenLog = new SecondaryButton { IsPill = true };
        _btnOpenLog.Click += (_, _) => OpenFileInNotepad(AppConfig.LogPath);
        _btnOpenConfig = new SecondaryButton { IsPill = true };
        _btnOpenConfig.Click += (_, _) => OpenFileInNotepad(AppConfig.ConfigPath);
        _rowOpenLog = new IosSettingRow(_btnOpenLog);
        _rowOpenConfig = new IosSettingRow(_btnOpenConfig);
        _filesCard.Controls.AddRange([_rowOpenLog, _rowOpenConfig]);

        _content.Controls.AddRange([
            _lblGeneralHeader, _generalCard,
            _lblSensorHeader, _sensorCard,
            _lblFilesHeader, _filesCard
        ]);
        _scrollHost.Controls.Add(_content);
        Controls.Add(_scrollHost);

        WireEvents();
        LoadFromConfig();
        ApplyTheme();
        ApplyLocalization();
    }

    public void Relayout() => LayoutContent();

    public void ResetScroll() => _scrollHost.ResetScroll(_content);

    public async Task LoadCamerasAsync()
    {
        if (_camerasLoaded) return;
        _camerasLoaded = true;
        var cams = await Task.Run(() => WebcamLightSensor.ListCameraNames());
        if (IsDisposed) return;

        _cameraNames.Clear();
        _cameraNames.AddRange(cams);
        if (!string.IsNullOrWhiteSpace(_config.CameraNameFilter) &&
            !_cameraNames.Contains(_config.CameraNameFilter, StringComparer.OrdinalIgnoreCase))
        {
            _cameraNames.Insert(0, _config.CameraNameFilter);
        }

        RefreshCameraDropdown();
    }

    private void WireEvents()
    {
        _cmbLanguage.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.Language = _cmbLanguage.SelectedIndex switch
            {
                1 => "en",
                2 => "tr",
                _ => "auto"
            };
            I18n.ApplyLanguageSetting(_config.Language);
            _config.Save();
            LanguageChanged?.Invoke();
        };

        _cmbCamera.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.CameraNameFilter = _cmbCamera.SelectedIndex <= 0
                ? ""
                : _cmbCamera.SelectedItem;
            _config.Save();
        };

        _tglSmooth.CheckedChanged += (_, _) =>
        {
            _numTransitionMs.Enabled = _tglSmooth.Checked;
            SaveField(() => _config.SmoothTransition = _tglSmooth.Checked);
        };
        _numTransitionMs.ValueChanged += (_, _) => SaveField(() => _config.TransitionMs = (int)_numTransitionMs.Value);
        _numMinThreshold.ValueChanged += (_, _) => SaveField(() => _config.MinChangeThreshold = (int)_numMinThreshold.Value);
        _numWakeDelay.ValueChanged += (_, _) => SaveField(() => _config.WakeDelayMs = (int)_numWakeDelay.Value);
        _numCooldown.ValueChanged += (_, _) => SaveField(() => _config.CooldownSeconds = (int)_numCooldown.Value);
        _tglLogging.CheckedChanged += (_, _) => SaveField(() => _config.EnableLogging = _tglLogging.Checked);

        _tglFixedExp.CheckedChanged += (_, _) =>
        {
            _numExpStep.Enabled = _tglFixedExp.Checked;
            SaveField(() => _config.UseFixedExposureIfSupported = _tglFixedExp.Checked);
        };
        _numExpStep.ValueChanged += (_, _) => SaveField(() => _config.FixedExposureLog2Sec = (int)_numExpStep.Value);
        _tglLockWb.CheckedChanged += (_, _) => SaveField(() => _config.LockBacklightAndWhiteBalance = _tglLockWb.Checked);
        _tglWaitStable.CheckedChanged += (_, _) =>
        {
            _numStableThreshold.Enabled = _tglWaitStable.Checked;
            SaveField(() => _config.WaitForStableExposure = _tglWaitStable.Checked);
        };
        _numStableThreshold.ValueChanged += (_, _) => SaveField(() => _config.StabilityThresholdY = (double)_numStableThreshold.Value);
        _numWarmup.ValueChanged += (_, _) => SaveField(() => _config.WarmupFrames = (int)_numWarmup.Value);
        _numSample.ValueChanged += (_, _) => SaveField(() => _config.SampleFrames = (int)_numSample.Value);
        _numPeriphery.ValueChanged += (_, _) => SaveField(() => _config.PeripheryWeightPercent = (int)_numPeriphery.Value);
        _numLuxK.ValueChanged += (_, _) => SaveField(() => _config.LuxCalibrationScaleK = (double)_numLuxK.Value);
        _numLuxGamma.ValueChanged += (_, _) => SaveField(() => _config.LuxCalibrationGamma = (double)_numLuxGamma.Value);
    }

    private void SaveField(Action update)
    {
        if (_suppressEvents) return;
        update();
        _config.Save();
    }

    public void LoadFromConfig()
    {
        _suppressEvents = true;
        try
        {
            _tglSmooth.SetChecked(_config.SmoothTransition, animate: false, raiseEvent: false);
            _numTransitionMs.SetValue(Math.Clamp(_config.TransitionMs, 0, 3000), false);
            _numTransitionMs.Enabled = _tglSmooth.Checked;

            _numMinThreshold.SetValue(Math.Clamp(_config.MinChangeThreshold, 0, 25), false);
            _numWakeDelay.SetValue(Math.Clamp(_config.WakeDelayMs, 0, 15000), false);
            _numCooldown.SetValue(Math.Clamp(_config.CooldownSeconds, 0, 300), false);
            _tglLogging.SetChecked(_config.EnableLogging, animate: false, raiseEvent: false);

            _tglFixedExp.SetChecked(_config.UseFixedExposureIfSupported, animate: false, raiseEvent: false);
            _numExpStep.SetValue(Math.Clamp(_config.FixedExposureLog2Sec, -11, -2), false);
            _numExpStep.Enabled = _tglFixedExp.Checked;

            _tglLockWb.SetChecked(_config.LockBacklightAndWhiteBalance, animate: false, raiseEvent: false);
            _tglWaitStable.SetChecked(_config.WaitForStableExposure, animate: false, raiseEvent: false);
            _numStableThreshold.SetValue((decimal)Math.Clamp(_config.StabilityThresholdY, 0.2, 10.0), false);
            _numStableThreshold.Enabled = _tglWaitStable.Checked;

            _numWarmup.SetValue(Math.Clamp(_config.WarmupFrames, 2, 40), false);
            _numSample.SetValue(Math.Clamp(_config.SampleFrames, 1, 25), false);
            _numPeriphery.SetValue(Math.Clamp(_config.PeripheryWeightPercent, 0, 100), false);
            _numLuxK.SetValue((decimal)Math.Clamp(_config.LuxCalibrationScaleK, 1.0, 100.0), false);
            _numLuxGamma.SetValue((decimal)Math.Clamp(_config.LuxCalibrationGamma, 0.1, 1.5), false);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _scrollHost.BackColor = p.WindowBg;
        _content.BackColor = p.WindowBg;
        Theme.ApplyScrollTheme(_scrollHost, p.IsDark);
        _sensorBody.BackColor = p.CardBg;

        foreach (var h in new[] { _lblGeneralHeader, _lblSensorHeader, _lblFilesHeader })
        {
            h.Font = Theme.Bold(8.5f);
            h.ForeColor = p.TextTertiary;
            h.BackColor = p.WindowBg;
        }

        LayoutContent();
        Invalidate(true);
    }

    public void ApplyLocalization()
    {
        _suppressEvents = true;
        try
        {
            int langIdx = _config.Language switch
            {
                "en" => 1,
                "tr" => 2,
                _ => 0
            };
            _cmbLanguage.SetItems(
                [
                    I18n.T("Auto (System)", "Otomatik (Sistem)"),
                    "English",
                    "Türkçe"
                ],
                langIdx);
            RefreshCameraDropdown();
        }
        finally
        {
            _suppressEvents = false;
        }

        _lblGeneralHeader.Text = I18n.T("GENERAL BEHAVIOR", "GENEL DAVRANIŞ");
        _rowLanguage.Title = I18n.T("Interface language", "Arayüz dili");
        _rowLanguage.Subtitle = I18n.T("Language used for menus and messages", "Menü ve metinlerde kullanılacak dil");
        _rowCamera.Title = I18n.T("Camera device", "Kamera aygıtı");
        _rowCamera.Subtitle = I18n.T("Webcam used to measure room light", "Ortam ışığını ölçecek kamera");
        _rowSmooth.Title = I18n.T("Smooth brightness transition", "Yumuşak parlaklık geçişi");
        _rowSmooth.Subtitle = I18n.T("Brightness changes gradually like a phone", "Parlaklık telefondaki gibi yavaşça değişir");
        _rowTransitionMs.Title = I18n.T("Transition duration", "Geçiş süresi");
        _rowTransitionMs.Subtitle = I18n.T("Total time for a smooth brightness fade", "Yumuşak geçişin toplam süresi");
        _numTransitionMs.Suffix = " ms";
        _rowMinThreshold.Title = I18n.T("Minimum change threshold", "Minimum değişim eşiği");
        _rowMinThreshold.Subtitle = I18n.T("Ignores tiny differences below this value", "Bu değerin altındaki küçük farkları yok sayar");
        _numMinThreshold.Suffix = "%";
        _rowWakeDelay.Title = I18n.T("Startup / wake delay", "Uyanış gecikmesi");
        _rowWakeDelay.Subtitle = I18n.T("Waits for screen and camera after waking", "Uyanışta ekran ve kameranın hazırlanmasını bekler");
        _numWakeDelay.Suffix = " ms";
        _rowCooldown.Title = I18n.T("Auto-trigger cooldown", "Tetikleme bekleme süresi");
        _rowCooldown.Subtitle = I18n.T("Minimum gap between automatic runs", "Otomatik tetiklemeler arası en az bekleme");
        _numCooldown.Suffix = I18n.T(" s", " sn");
        _rowLogging.Title = I18n.T("Write run logs to file", "Çalışma günlüğünü (log) kaydet");
        _rowLogging.Subtitle = I18n.T("Keeps adjustment history for troubleshooting", "Sorun giderme için ölçüm geçmişini kaydeder");

        _lblSensorHeader.Text = I18n.T("SENSOR & CALIBRATION PARAMETERS", "SENSÖR VE KALİBRASYON PARAMETRELERİ");
        _sensorCollapseHeader.Title = I18n.T("Sensor settings", "Sensör ayarları");
        _sensorCollapseHeader.Subtitle = I18n.T(
            "Exposure, frame counts, gamma, and reflection protection",
            "Pozlama, kare sayısı, gamma ve yansıma koruması");

        _rowFixedExp.Title = I18n.T("Fixed manual exposure", "Sabit manuel pozlama");
        _rowFixedExp.Subtitle = I18n.T("Locks camera exposure for repeatable readings", "Tutarlı ölçüm için kamera pozlamasını sabitler");
        _rowExpStep.Title = I18n.T("Fixed exposure step (Log2 sec)", "Sabit pozlama (log₂ sn)");
        _rowExpStep.Subtitle = I18n.T("Lower values darken sensor in bright rooms", "Düşük değerler aydınlık odada sensörü kısar");
        _rowLockWb.Title = I18n.T("Lock backlight & white balance", "Arka ışık ve beyaz dengesi kilidi");
        _rowLockWb.Subtitle = I18n.T("Prevents auto color/backlight shifts during capture", "Ölçüm sırasında otomatik renk kaymasını önler");
        _rowWaitStable.Title = I18n.T("Wait for stable exposure", "Pozlama oturana kadar bekle");
        _rowWaitStable.Subtitle = I18n.T("Waits until consecutive camera frames settle", "Kamera görüntüsü kararlı hale gelene kadar bekler");
        _rowStableThreshold.Title = I18n.T("Stability threshold (ΔY)", "Kararlılık eşiği (ΔY)");
        _rowStableThreshold.Subtitle = I18n.T("Max frame difference considered stable", "Kararlı sayılacak en fazla kare farkı");
        _rowWarmup.Title = I18n.T("Warm-up frames", "Ön ısınma kare sayısı");
        _rowWarmup.Subtitle = I18n.T("Initial frames skipped as camera starts", "Kamera açılırken atlanan ilk kare sayısı");
        _rowSample.Title = I18n.T("Sampled frames", "Örnek kare sayısı");
        _rowSample.Subtitle = I18n.T("Frames averaged for the final reading", "Ortalama için alınan kare sayısı");
        _rowPeriphery.Title = I18n.T("Periphery / ceiling weight", "Çevre bölgesi ağırlığı");
        _rowPeriphery.Subtitle = I18n.T("Focuses on room walls/ceiling over screen glow", "Ekran yansıması yerine oda ışığına ağırlık verir");
        _numPeriphery.Suffix = "%";
        _rowLuxK.Title = I18n.T("Lux scale factor (K)", "Lux ölçek katsayısı (K)");
        _rowLuxK.Subtitle = I18n.T("Multiplier for estimated lux calculation", "Tahmini lux hesabı için ölçek çarpanı");
        _rowLuxGamma.Title = I18n.T("Lux gamma exponent", "Lux kalibrasyon gamma");
        _rowLuxGamma.Subtitle = I18n.T("Exponent used in lux estimation curve", "Tahmini lux eğrisi için üs değeri");

        _lblFilesHeader.Text = I18n.T("DIAGNOSTICS & FILES", "TANILAMA VE DOSYALAR");
        _rowOpenLog.Title = I18n.T("Run log file", "Çalışma günlüğü (last_runs.log)");
        _rowOpenLog.Subtitle = I18n.T("View recent adjustments and errors", "Son otomatik ayarları ve hataları görüntüle");
        _btnOpenLog.Text = I18n.T("Open Log", "Log Dosyasını Aç");
        _rowOpenConfig.Title = I18n.T("Configuration file", "Yapılandırma dosyası (config.json)");
        _rowOpenConfig.Subtitle = I18n.T("Edit raw JSON settings in Notepad", "Ham JSON ayarlarını Not Defteri'nde aç");
        _btnOpenConfig.Text = I18n.T("Open config.json", "config.json Aç");

        LayoutContent();
    }

    private void RefreshCameraDropdown()
    {
        bool prev = _suppressEvents;
        _suppressEvents = true;
        try
        {
            var items = new List<string> { I18n.T("Auto (Built-in RGB)", "Otomatik (Dahili RGB)") };
            int sel = 0;
            for (int i = 0; i < _cameraNames.Count; i++)
            {
                items.Add(_cameraNames[i]);
                if (!string.IsNullOrWhiteSpace(_config.CameraNameFilter) &&
                    _cameraNames[i].Contains(_config.CameraNameFilter, StringComparison.OrdinalIgnoreCase))
                {
                    sel = i + 1;
                }
            }
            _cmbCamera.SetItems(items, sel);
        }
        finally
        {
            _suppressEvents = prev;
        }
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

        _cmbLanguage.Size = new Size(S(184), S(30));
        _cmbCamera.Size = new Size(S(224), S(30));
        foreach (var t in new[] { _tglSmooth, _tglLogging, _tglFixedExp, _tglLockWb, _tglWaitStable })
        {
            t.UpdateScaledSize();
        }
        foreach (var n in new[] { _numTransitionMs, _numMinThreshold, _numWakeDelay, _numCooldown, _numExpStep, _numStableThreshold, _numWarmup, _numSample, _numPeriphery, _numLuxK, _numLuxGamma })
        {
            n.Size = new Size(S(132), S(30));
        }
        _btnOpenLog.Size = new Size(S(152), S(30));
        _btnOpenConfig.Size = new Size(S(152), S(30));

        int genHdrH = Math.Max(S(18), _lblGeneralHeader.PreferredHeight + S(2));
        _lblGeneralHeader.Bounds = new Rectangle(left + S(14), y, contentW - S(28), genHdrH);
        y += genHdrH + S(4);

        IosSettingRow[] genRows =
        [
            _rowLanguage, _rowCamera, _rowSmooth, _rowTransitionMs,
            _rowMinThreshold, _rowWakeDelay, _rowCooldown, _rowLogging
        ];
        int genY = 1;
        foreach (var r in genRows)
        {
            r.UpdateRecommendedHeight();
            r.Bounds = new Rectangle(1, genY, contentW - 2, r.Height);
            genY += r.Height;
        }
        _generalCard.Bounds = new Rectangle(left, y, contentW, genY + 1);
        y = _generalCard.Bottom + S(16);

        int senHdrH = Math.Max(S(18), _lblSensorHeader.PreferredHeight + S(2));
        _lblSensorHeader.Bounds = new Rectangle(left + S(14), y, contentW - S(28), senHdrH);
        y += senHdrH + S(4);

        int collapseH = S(60);
        _sensorCollapseHeader.Bounds = new Rectangle(1, 1, contentW - 2, collapseH);

        if (_sensorExpanded)
        {
            IosSettingRow[] sensorRows =
            [
                _rowFixedExp, _rowExpStep, _rowLockWb, _rowWaitStable, _rowStableThreshold,
                _rowWarmup, _rowSample, _rowPeriphery, _rowLuxK, _rowLuxGamma
            ];
            int sy = 0;
            foreach (var r in sensorRows)
            {
                r.UpdateRecommendedHeight();
                r.Bounds = new Rectangle(0, sy, contentW - 2, r.Height);
                sy += r.Height;
            }
            _sensorBody.Bounds = new Rectangle(1, 1 + collapseH, contentW - 2, sy);
            _sensorCard.Bounds = new Rectangle(left, y, contentW, 1 + collapseH + sy + 1);
        }
        else
        {
            _sensorCard.Bounds = new Rectangle(left, y, contentW, 1 + collapseH + 1);
        }
        y = _sensorCard.Bottom + S(16);

        int filesHdrH = Math.Max(S(18), _lblFilesHeader.PreferredHeight + S(2));
        _lblFilesHeader.Bounds = new Rectangle(left + S(14), y, contentW - S(28), filesHdrH);
        y += filesHdrH + S(4);

        _rowOpenLog.UpdateRecommendedHeight();
        _rowOpenConfig.UpdateRecommendedHeight();
        _rowOpenLog.Bounds = new Rectangle(1, 1, contentW - 2, _rowOpenLog.Height);
        _rowOpenConfig.Bounds = new Rectangle(1, 1 + _rowOpenLog.Height, contentW - 2, _rowOpenConfig.Height);
        _filesCard.Bounds = new Rectangle(left, y, contentW, 2 + _rowOpenLog.Height + _rowOpenConfig.Height);

        _scrollHost.UpdateContentLayout(_content, _filesCard.Bottom + padBot);
    }

    private static void OpenFileInNotepad(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                File.WriteAllText(path, "");
            }
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }

    private sealed class CollapseHeaderButton : Control
    {
        private bool _expanded;
        private bool _hovered;
        private string _title = "";
        private string _subtitle = "";

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Expanded
        {
            get => _expanded;
            set { _expanded = value; Invalidate(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Title
        {
            get => _title;
            set { _title = value; Invalidate(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Subtitle
        {
            get => _subtitle;
            set { _subtitle = value; Invalidate(); }
        }

        public CollapseHeaderButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.Selectable |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color fill = _hovered ? Theme.Current.SidebarItemHover : Theme.Current.CardBg;
            RoundedCard.PaintChildInCard(e.Graphics, this, fill, drawTopSeparator: false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = Theme.Current;

            using var titleFont = Theme.Bold(9.75f);
            using var subFont = Theme.Font(8.25f);
            using var titleBrush = new SolidBrush(p.TextPrimary);
            using var subBrush = new SolidBrush(p.TextSecondary);

            float padL = Theme.Sf(this, 16f);
            float textW = Math.Max(Theme.Sf(this, 60f), Width - Theme.Sf(this, 52f));
            float titleH = titleFont.GetHeight(g) + 2f;
            float subH = subFont.GetHeight(g) + 2f;
            float totalH = titleH + subH + Theme.Sf(this, 2f);
            float startY = Math.Max(Theme.Sf(this, 4f), (Height - totalH) / 2f);

            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(_title, titleFont, titleBrush, new RectangleF(padL, startY, textW, titleH), sf);
            g.DrawString(_subtitle, subFont, subBrush, new RectangleF(padL, startY + titleH + Theme.Sf(this, 2f), textW, subH), sf);

            float cx = Width - Theme.Sf(this, 22f);
            float cy = Height / 2f;
            float arm = Theme.Sf(this, 5f);
            float half = Theme.Sf(this, 2.5f);
            using var pen = new Pen(p.TextTertiary, Theme.Sf(this, 1.9f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            if (_expanded)
            {
                g.DrawLines(pen, [new PointF(cx - arm, cy - half), new PointF(cx, cy + half), new PointF(cx + arm, cy - half)]);
            }
            else
            {
                g.DrawLines(pen, [new PointF(cx - half, cy - arm), new PointF(cx + half, cy), new PointF(cx - half, cy + arm)]);
            }
        }
    }
}
