using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using AutoCamBrightness.Ui.Controls;

namespace AutoCamBrightness.Ui.Pages;

internal sealed class BrightnessPage : UserControl
{
    private readonly AppConfig _config;
    private readonly NoFocusScrollPanel _scrollHost;
    private readonly Panel _content;

    // Pending manual-change learn banner
    private readonly RoundedCard _learnCard;
    private readonly Label _lblLearnText;
    private readonly SecondaryButton _btnLearnYes;
    private readonly SecondaryButton _btnLearnNo;
    private bool _hasPendingLearn;
    private int _pendingLearnBrightness;
    private double _pendingLearnY;
    private double _pendingLearnLux;
    private long _pendingLearnMeasuredUnixMs;

    private readonly RoundedCard _pillCard;
    private readonly Label _lblPillCaption;
    private readonly Label _lblPillPercent;
    private readonly BrightnessPill _pill;
    private readonly Label _lblPillHint;

    private readonly RoundedCard _ambientCard;
    private readonly AmbientGlyphBox _ambientIcon;
    private readonly Label _lblAmbientTitle;
    private readonly Label _lblAmbientTime;
    private readonly Label _lblAmbientReading;
    private readonly LuxMeterBar _luxBar;

    private readonly PrimaryButton _btnMeasure;
    private readonly SecondaryButton _btnLike;
    private readonly Label _lblLikeHint;

    private readonly RoundedCard _togglesCard;
    private readonly IosSettingRow _rowAutoWake;
    private readonly IosToggle _tglAutoWake;

    private readonly RoundedCard _prefsCard;
    private readonly Label _lblPrefsTitle;
    private readonly RoundedBadge _previewChip;
    private readonly PreferenceSliderRow _rowDark;
    private readonly SingleSlider _sldDark;
    private readonly PreferenceSliderRow _rowBright;
    private readonly SingleSlider _sldBright;
    private readonly PreferenceSliderRow _rowSens;
    private readonly SingleSlider _sldSens;

    private readonly SecondaryButton _btnResetDefaults;

    private readonly System.Windows.Forms.Timer _likeResetTimer;
    private readonly System.Windows.Forms.Timer _hintResetTimer;
    private readonly BrightnessPreview _preview;

    private bool _suppressEvents;
    private bool _isMeasuring;
    private bool _isPreviewDragging;
    private int? _preDragBrightness;
    private double? _lastLux;
    private DateTime? _lastMeasuredAt;
    private bool _hasErrorHint;

    public int? CurrentDisplayBrightness => _pill.HasValue ? _pill.Value : null;
    public bool IsMeasuring => _isMeasuring;

    public event Action<int?>? DisplayedBrightnessChanged;
    public event Action<LightMeasurement>? MeasurementCompleted;
    public event Action? CalibrationOrBoundsChanged;
    public event Action? DefaultsRestored;
    public event Func<bool, Task>? StartupWakeToggleRequested;

    public BrightnessPage(AppConfig config, BrightnessPreview preview)
    {
        _config = config;
        _preview = preview;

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
        _scrollHost.Resize += (_, _) => LayoutPage();

        // Pending learn banner
        _learnCard = new RoundedCard { Visible = false };
        _lblLearnText = new Label();
        _btnLearnYes = new SecondaryButton { IsPill = true, Tone = SecondaryTone.Accent };
        _btnLearnNo = new SecondaryButton { IsPill = true, Tone = SecondaryTone.Neutral };
        _btnLearnYes.Click += async (_, _) => await AcceptPendingLearnAsync();
        _btnLearnNo.Click += (_, _) => DismissPendingLearn();
        _learnCard.Controls.AddRange([_lblLearnText, _btnLearnYes, _btnLearnNo]);

        // Left: Pill card
        _pillCard = new RoundedCard();
        _lblPillCaption = new Label { TextAlign = ContentAlignment.MiddleCenter };
        _lblPillPercent = new Label { TextAlign = ContentAlignment.MiddleCenter };
        _pill = new BrightnessPill();
        _lblPillHint = new Label { TextAlign = ContentAlignment.MiddleCenter };

        _pill.DisplayValueUpdated += val =>
        {
            UpdatePillPercentText(val);
            DisplayedBrightnessChanged?.Invoke(val);
        };
        _pill.UserValueChanged += val =>
        {
            if (_suppressEvents) return;
            _preview.Enqueue(val);
        };

        _pillCard.Controls.Add(_lblPillCaption);
        _pillCard.Controls.Add(_lblPillPercent);
        _pillCard.Controls.Add(_pill);
        _pillCard.Controls.Add(_lblPillHint);

        // Right 1: Ambient card
        _ambientCard = new RoundedCard();
        _ambientIcon = new AmbientGlyphBox();
        _lblAmbientTitle = new Label();
        _lblAmbientTime = new Label { TextAlign = ContentAlignment.MiddleRight };
        _lblAmbientReading = new Label();
        _luxBar = new LuxMeterBar();

        _ambientCard.Controls.Add(_ambientIcon);
        _ambientCard.Controls.Add(_lblAmbientTitle);
        _ambientCard.Controls.Add(_lblAmbientTime);
        _ambientCard.Controls.Add(_lblAmbientReading);
        _ambientCard.Controls.Add(_luxBar);

        // Right 2: Action buttons
        _btnMeasure = new PrimaryButton { ShowSunIcon = true };
        _btnMeasure.Click += async (_, _) => await MeasureAndApplyAsync();

        _btnLike = new SecondaryButton { Glyph = SecondaryGlyph.Heart };
        _btnLike.Click += async (_, _) => await LikeCurrentBrightnessAsync();

        _lblLikeHint = new Label { TextAlign = ContentAlignment.MiddleCenter };

        // Right 3: Toggles card
        _togglesCard = new RoundedCard();
        _tglAutoWake = new IosToggle();
        _rowAutoWake = new IosSettingRow(_tglAutoWake);

        _tglAutoWake.CheckedChanged += async (_, _) =>
        {
            if (_suppressEvents || StartupWakeToggleRequested is null) return;
            await StartupWakeToggleRequested(_tglAutoWake.Checked);
        };

        _togglesCard.Controls.Add(_rowAutoWake);

        // Right 4: Brightness preferences card ("Parlaklık tercihleri")
        _prefsCard = new RoundedCard();
        _lblPrefsTitle = new Label();
        _previewChip = new RoundedBadge { Visible = false, IsSuccessTone = true };

        _sldDark = new SingleSlider { Minimum = 0, Maximum = 100 };
        _sldBright = new SingleSlider { Minimum = 0, Maximum = 100 };
        _sldSens = new SingleSlider { Minimum = 1, Maximum = 5, ShowTicks = true };

        _rowDark = new PreferenceSliderRow(_sldDark);
        _rowBright = new PreferenceSliderRow(_sldBright);
        _rowSens = new PreferenceSliderRow(_sldSens);

        WirePreferenceSliders();

        _prefsCard.Controls.AddRange([_lblPrefsTitle, _previewChip, _rowDark, _rowBright, _rowSens]);

        // Right 5: Reset to defaults button
        _btnResetDefaults = new SecondaryButton { Tone = SecondaryTone.Neutral };
        _btnResetDefaults.Click += (_, _) => ConfirmAndResetDefaults();

        _content.Controls.AddRange([
            _learnCard,
            _pillCard,
            _ambientCard,
            _btnMeasure,
            _btnLike,
            _lblLikeHint,
            _togglesCard,
            _prefsCard,
            _btnResetDefaults
        ]);

        _scrollHost.Controls.Add(_content);
        Controls.Add(_scrollHost);

        _likeResetTimer = new System.Windows.Forms.Timer { Interval = 2200 };
        _likeResetTimer.Tick += (_, _) =>
        {
            _likeResetTimer.Stop();
            _btnLike.Tone = SecondaryTone.Accent;
            _btnLike.Text = I18n.T("I like this brightness", "Bu parlaklığı beğendim");
        };

        _hintResetTimer = new System.Windows.Forms.Timer { Interval = 4500 };
        _hintResetTimer.Tick += (_, _) =>
        {
            _hintResetTimer.Stop();
            _hasErrorHint = false;
            ApplyLikeHintStyle();
            _lblLikeHint.Text = I18n.T(
                "Remembered for the current lighting.",
                "Şu anki ışık için bu parlaklık hatırlanır.");
        };

        LoadPendingLearnState();
        ApplyTheme();
        ApplyLocalization();
        SyncPreferencesFromConfig();
        LayoutPage();
    }

    private void WirePreferenceSliders()
    {
        void BeginPreview(int previewValue)
        {
            if (_suppressEvents) return;
            if (!_isPreviewDragging)
            {
                _isPreviewDragging = true;
                _preDragBrightness = _pill.HasValue ? _pill.Value : null;
                _previewChip.Visible = true;
                _preview.BeginPreview(_preDragBrightness);
            }
            ApplyPreviewBrightness(previewValue);
        }

        void EndPreview()
        {
            if (!_isPreviewDragging) return;
            _isPreviewDragging = false;
            _previewChip.Visible = false;
            _preview.EndPreview();
            if (_preDragBrightness.HasValue)
            {
                _pill.SetValueImmediate(_preDragBrightness.Value);
            }
            _preDragBrightness = null;
        }

        void CommitBounds()
        {
            if (_suppressEvents) return;
            _config.ApplyBrightnessBounds(_sldDark.Value, _sldBright.Value);
            _config.Save();
            CalibrationOrBoundsChanged?.Invoke();
        }

        _sldDark.DragStarted += () => BeginPreview(_sldDark.Value);
        _sldDark.ValueChanged += val =>
        {
            _sldBright.AllowedMin = val;
            _pill.MinBound = val;
            UpdateDarkBadge(val);
            if (_isPreviewDragging) ApplyPreviewBrightness(val);
        };
        _sldDark.DragEnded += EndPreview;
        _sldDark.ValueCommitted += _ => CommitBounds();

        _sldBright.DragStarted += () => BeginPreview(_sldBright.Value);
        _sldBright.ValueChanged += val =>
        {
            _sldDark.AllowedMax = val;
            _pill.MaxBound = val;
            UpdateBrightBadge(val);
            if (_isPreviewDragging) ApplyPreviewBrightness(val);
        };
        _sldBright.DragEnded += EndPreview;
        _sldBright.ValueCommitted += _ => CommitBounds();

        _sldSens.ValueChanged += val => UpdateSensitivityBadge(val);
        _sldSens.ValueCommitted += val =>
        {
            if (_suppressEvents) return;
            _config.Sensitivity = Math.Clamp(val, 1, 5);
            _config.Save();
        };
    }

    private void ApplyPreviewBrightness(int val)
    {
        int clamped = Math.Clamp(val, 0, 100);
        _pill.SetValueImmediate(clamped);
        _preview.UpdatePreview(clamped);
    }

    public void Relayout() => LayoutPage();

    public void ResetScroll() => _scrollHost.ResetScroll(_content);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutPage();
    }

    private void LayoutPage()
    {
        int S(int px) => Theme.S(this, px);

        int availW = _scrollHost.ClientSize.Width;
        int padH = S(24);
        int padTop = S(18);
        int padBot = S(20);

        (int left, int contentW) = Theme.GetCenteredPageBounds(this, availW, padH, minWidth: 360, maxWidth: 1100);

        int gap12 = S(12);
        int gap8 = S(8);
        int gap4 = S(4);

        // Measure all right-column elements first so we can balance vertical centering on large windows
        int pillCardW = contentW >= S(820) ? S(212) : S(192);
        int colGap = S(18);
        int rightX = left + pillCardW + colGap;
        int rightW = Math.Max(S(240), contentW - pillCardW - colGap);

        int learnH = 0;
        if (_hasPendingLearn)
        {
            int btnH = S(32);
            int btnYesW = Math.Max(S(96), TextRenderer.MeasureText(_btnLearnYes.Text, Theme.Bold(9.5f)).Width + S(26));
            int btnNoW = Math.Max(S(80), TextRenderer.MeasureText(_btnLearnNo.Text, Theme.Bold(9.5f)).Width + S(26));
            int textW = Math.Max(S(140), contentW - S(42) - btnYesW - btnNoW);
            var textSz = TextRenderer.MeasureText(
                _lblLearnText.Text,
                _lblLearnText.Font,
                new Size(textW, int.MaxValue),
                TextFormatFlags.WordBreak);
            learnH = Math.Max(S(56), textSz.Height + S(22));
        }

        int iconSize = S(30);
        int readingH = Math.Max(S(32), _lblAmbientReading.PreferredHeight + S(4));
        int ambientH = S(52) + readingH + S(26);

        int btnMeasureH = S(44);
        int btnLikeH = S(38);
        int hintH = Math.Max(S(20), _lblLikeHint.PreferredHeight + S(2));

        _tglAutoWake.UpdateScaledSize();
        _rowAutoWake.UpdateRecommendedHeight();
        int togglesH = _rowAutoWake.Height + 2;

        int prefsTitleH = Math.Max(S(22), _lblPrefsTitle.PreferredHeight + S(2));
        int prefsHeaderH = S(14) + prefsTitleH + S(8);
        _rowDark.UpdateRecommendedHeight();
        _rowBright.UpdateRecommendedHeight();
        _rowSens.UpdateRecommendedHeight();
        int prefsH = prefsHeaderH + _rowDark.Height + _rowBright.Height + _rowSens.Height + 2;

        int btnResetH = S(36);
        int btnResetW = Math.Max(S(172), TextRenderer.MeasureText(_btnResetDefaults.Text, Theme.Bold(9.5f)).Width + S(32));
        btnResetW = Math.Min(rightW, btnResetW);

        int stackTotalH = ambientH + gap12 + btnMeasureH + gap8 + btnLikeH + gap4 + hintH + gap12 + togglesH + gap12 + prefsH + gap12 + btnResetH;
        int cardH = Math.Max(S(420), stackTotalH);

        int totalContentH = (_hasPendingLearn ? learnH + gap12 : 0) + cardH;
        int extraV = _scrollHost.ClientSize.Height - padTop - padBot - totalContentH;
        int top = padTop + (extraV > S(24) ? Math.Min(S(56), extraV / 3) : 0);

        if (_hasPendingLearn)
        {
            _learnCard.Bounds = new Rectangle(left, top, contentW, learnH);
            int btnH = S(32);
            int btnYesW = Math.Max(S(96), TextRenderer.MeasureText(_btnLearnYes.Text, Theme.Bold(9.5f)).Width + S(26));
            int btnNoW = Math.Max(S(80), TextRenderer.MeasureText(_btnLearnNo.Text, Theme.Bold(9.5f)).Width + S(26));
            int btnY = (learnH - btnH) / 2;
            _btnLearnNo.Bounds = new Rectangle(contentW - S(14) - btnNoW, btnY, btnNoW, btnH);
            _btnLearnYes.Bounds = new Rectangle(_btnLearnNo.Left - S(8) - btnYesW, btnY, btnYesW, btnH);
            int textW = Math.Max(S(120), _btnLearnYes.Left - S(28));
            _lblLearnText.Bounds = new Rectangle(S(16), S(8), textW, learnH - S(16));
            top = _learnCard.Bottom + gap12;
        }

        int capH = Math.Max(S(20), _lblPillCaption.PreferredHeight + S(2));
        int pctH = Math.Max(S(42), _lblPillPercent.PreferredHeight + S(4));
        int pillHintH = Math.Max(S(20), _lblPillHint.PreferredHeight + S(2));
        int pillTop = S(16) + capH + S(2) + pctH + S(8);
        int pillBottomPad = pillHintH + S(18);
        int minPillH = S(150);
        int minPillCardH = pillTop + minPillH + pillBottomPad;
        int availPillCardH = _scrollHost.ClientSize.Height - top - padBot;
        int pillCardH = Math.Max(minPillCardH, Math.Min(cardH, availPillCardH));

        _pillCard.Bounds = new Rectangle(left, top, pillCardW, pillCardH);

        _lblPillCaption.Bounds = new Rectangle(S(12), S(16), pillCardW - S(24), capH);
        _lblPillPercent.Bounds = new Rectangle(S(10), _lblPillCaption.Bottom + S(2), pillCardW - S(20), pctH);

        int pillAvailH = Math.Max(minPillH, pillCardH - pillTop - pillBottomPad);
        int pillH = Math.Min(S(420), pillAvailH);
        int pillY = pillTop + (pillAvailH - pillH) / 2;
        int pillW = S(144);
        _pill.Bounds = new Rectangle((pillCardW - pillW) / 2, pillY, pillW, pillH);
        _lblPillHint.Bounds = new Rectangle(S(10), pillCardH - pillHintH - S(12), pillCardW - S(20), pillHintH);

        int y = top;
        _ambientCard.Bounds = new Rectangle(rightX, y, rightW, ambientH);
        _ambientIcon.Bounds = new Rectangle(S(16), S(14), iconSize, iconSize);
        int titleH = Math.Max(S(22), _lblAmbientTitle.PreferredHeight + S(2));
        int timeW = S(140);
        _lblAmbientTitle.Bounds = new Rectangle(_ambientIcon.Right + S(10), S(18), Math.Max(S(80), rightW - _ambientIcon.Right - timeW - S(28)), titleH);
        _lblAmbientTime.Bounds = new Rectangle(rightW - timeW - S(16), S(18), timeW, titleH);
        _lblAmbientReading.Bounds = new Rectangle(S(16), S(52), rightW - S(32), readingH);
        _luxBar.Bounds = new Rectangle(S(16), _lblAmbientReading.Bottom + S(6), rightW - S(32), S(8));
        y += ambientH + gap12;

        _btnMeasure.Bounds = new Rectangle(rightX, y, rightW, btnMeasureH);
        y += btnMeasureH + gap8;

        _btnLike.Bounds = new Rectangle(rightX, y, rightW, btnLikeH);
        y += btnLikeH + gap4;

        _lblLikeHint.Bounds = new Rectangle(rightX, y, rightW, hintH);
        y += hintH + gap12;

        _togglesCard.Bounds = new Rectangle(rightX, y, rightW, togglesH);
        _rowAutoWake.Bounds = new Rectangle(1, 1, rightW - 2, _rowAutoWake.Height);
        y += togglesH + gap12;

        _prefsCard.Bounds = new Rectangle(rightX, y, rightW, prefsH);
        int chipW = S(96);
        int chipH = S(24);
        _previewChip.Bounds = new Rectangle(rightW - chipW - S(14), S(11), chipW, chipH);
        _lblPrefsTitle.Bounds = new Rectangle(S(16), S(12), Math.Max(S(100), _previewChip.Left - S(24)), prefsTitleH);

        int py = prefsHeaderH;
        foreach (var row in new[] { _rowDark, _rowBright, _rowSens })
        {
            row.Bounds = new Rectangle(1, py, rightW - 2, row.Height);
            py += row.Height;
        }
        y += prefsH + gap12;

        _btnResetDefaults.Bounds = new Rectangle(rightX + rightW - btnResetW, y, btnResetW, btnResetH);

        int totalH = Math.Max(_pillCard.Bottom, _btnResetDefaults.Bottom) + padBot;
        _scrollHost.UpdateContentLayout(_content, totalH);
    }

    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _scrollHost.BackColor = p.WindowBg;
        _content.BackColor = p.WindowBg;
        Theme.ApplyScrollTheme(_scrollHost, p.IsDark);

        _lblLearnText.Font = Theme.Font(9.25f, FontStyle.Bold);
        _lblLearnText.ForeColor = p.TextPrimary;
        _lblLearnText.BackColor = p.CardBg;

        _lblPillCaption.Font = Theme.Bold(9f);
        _lblPillCaption.ForeColor = p.TextSecondary;
        _lblPillCaption.BackColor = p.CardBg;

        _lblPillPercent.Font = Theme.Bold(22f);
        _lblPillPercent.ForeColor = p.TextPrimary;
        _lblPillPercent.BackColor = p.CardBg;

        _lblPillHint.Font = Theme.Font(8.25f);
        _lblPillHint.ForeColor = p.TextTertiary;
        _lblPillHint.BackColor = p.CardBg;

        _lblAmbientTitle.Font = Theme.Bold(9.25f);
        _lblAmbientTitle.ForeColor = p.TextSecondary;
        _lblAmbientTitle.BackColor = p.CardBg;

        _lblAmbientTime.Font = Theme.Font(8.25f);
        _lblAmbientTime.ForeColor = p.TextTertiary;
        _lblAmbientTime.BackColor = p.CardBg;

        _lblAmbientReading.Font = Theme.Bold(13.25f);
        _lblAmbientReading.ForeColor = p.TextPrimary;
        _lblAmbientReading.BackColor = p.CardBg;

        _lblLikeHint.Font = Theme.Font(8.25f);
        _lblLikeHint.BackColor = p.WindowBg;
        ApplyLikeHintStyle();

        _lblPrefsTitle.Font = Theme.Bold(9.75f);
        _lblPrefsTitle.ForeColor = p.TextPrimary;
        _lblPrefsTitle.BackColor = p.CardBg;

        _rowDark.ApplyTheme();
        _rowBright.ApplyTheme();
        _rowSens.ApplyTheme();

        LayoutPage();
        Invalidate(true);
    }

    private void ApplyLikeHintStyle()
    {
        _lblLikeHint.ForeColor = _hasErrorHint ? Theme.Current.Danger : Theme.Current.TextTertiary;
    }

    private void UpdatePillPercentText(int? val)
    {
        _lblPillPercent.Text = val.HasValue
            ? (I18n.IsTr ? $"%{val.Value}" : $"{val.Value}%")
            : "--";
    }

    public void ApplyLocalization()
    {
        UpdateLearnBannerText();
        if (!_isMeasuring)
        {
            _btnLearnYes.Text = I18n.T("Remember", "Hatırla");
        }
        _btnLearnNo.Text = I18n.T("No", "Hayır");

        _lblPillCaption.Text = I18n.T("Screen Brightness", "Ekran Parlaklığı");
        _lblPillHint.Text = I18n.T("Drag up / down", "Yukarı / aşağı sürükleyin");
        UpdatePillPercentText(CurrentDisplayBrightness);

        _lblAmbientTitle.Text = I18n.T("Ambient Light", "Ortam Işığı");
        RenderAmbient();

        if (!_isMeasuring)
        {
            _btnMeasure.Text = I18n.T("Adjust Now", "Şimdi Ayarla");
            if (!_likeResetTimer.Enabled)
            {
                _btnLike.Text = I18n.T("I like this brightness", "Bu parlaklığı beğendim");
            }
        }
        else
        {
            _btnMeasure.Text = I18n.T("Measuring…", "Ölçülüyor…");
        }

        if (!_hasErrorHint)
        {
            _lblLikeHint.Text = I18n.T(
                "Remembered for the current lighting.",
                "Şu anki ışık için bu parlaklık hatırlanır.");
        }

        _rowAutoWake.Title = I18n.T(
            "Auto-adjust (startup & wake)",
            "Otomatik ayarla (açılış ve uyanış)");
        _rowAutoWake.Subtitle = I18n.T(
            "Runs once when you log in or wake the PC",
            "Açılışta ve uykudan uyanınca tek seferlik ayarlar");

        _lblPrefsTitle.Text = I18n.T("Brightness preferences", "Parlaklık tercihleri");
        _previewChip.Text = I18n.T("Preview", "Önizleme");

        _rowDark.Title = I18n.T("In the dark", "Karanlıkta");
        _rowDark.Hint = I18n.T("Minimum brightness in a dark room", "Oda karanlıkken ineceği en düşük parlaklık");
        _rowBright.Title = I18n.T("In bright light", "Aydınlıkta");
        _rowBright.Hint = I18n.T("Maximum brightness in a bright room", "Oda aydınlıkken çıkacağı en yüksek parlaklık");
        _rowSens.Title = I18n.T("Sensitivity", "Duyarlılık");
        _rowSens.Hint = I18n.T("How strongly brightness reacts to light", "Işık değişince ne kadar tepki versin");

        UpdateDarkBadge(_sldDark.Value);
        UpdateBrightBadge(_sldBright.Value);
        UpdateSensitivityBadge(_sldSens.Value);

        _btnResetDefaults.Text = I18n.T("Reset to defaults", "Varsayılana dön");
        LayoutPage();
    }

    public void SyncToggles(bool startupWakeOn)
    {
        _suppressEvents = true;
        try
        {
            _tglAutoWake.SetChecked(startupWakeOn, animate: IsHandleCreated, raiseEvent: false);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void SyncBoundsFromConfig() => SyncPreferencesFromConfig();

    public void SyncPreferencesFromConfig()
    {
        _suppressEvents = true;
        try
        {
            int min = Math.Clamp(_config.MinBrightness, 0, 100);
            int max = Math.Clamp(_config.MaxBrightness, min, 100);
            int sens = Math.Clamp(_config.Sensitivity, 1, 5);

            _sldDark.AllowedMin = 0;
            _sldDark.AllowedMax = max;
            _sldDark.SetValue(min);

            _sldBright.AllowedMin = min;
            _sldBright.AllowedMax = 100;
            _sldBright.SetValue(max);

            _sldSens.SetValue(sens);

            _pill.MinBound = min;
            _pill.MaxBound = max;

            UpdateDarkBadge(min);
            UpdateBrightBadge(max);
            UpdateSensitivityBadge(sens);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void SetInitialBrightness(int value)
    {
        _suppressEvents = true;
        try
        {
            _pill.SetValueImmediate(value);
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void UpdateDarkBadge(int val) =>
        _rowDark.BadgeText = I18n.IsTr ? $"%{val}" : $"{val}%";

    private void UpdateBrightBadge(int val) =>
        _rowBright.BadgeText = I18n.IsTr ? $"%{val}" : $"{val}%";

    private void UpdateSensitivityBadge(int step) =>
        _rowSens.BadgeText = step switch
        {
            1 => I18n.T("Very low", "Çok az"),
            2 => I18n.T("Low", "Az"),
            4 => I18n.T("High", "Fazla"),
            5 => I18n.T("Very high", "Çok fazla"),
            _ => I18n.T("Normal", "Normal")
        };

    private void LoadPendingLearnState()
    {
        var state = RunState.Load();
        if (state.HasValidPendingLearn(Program.NowMs))
        {
            _hasPendingLearn = true;
            _pendingLearnBrightness = state.PendingLearnBrightness;
            _pendingLearnY = state.PendingLearnEffectiveY;
            _pendingLearnLux = state.PendingLearnLux;
            _pendingLearnMeasuredUnixMs = state.PendingLearnMeasuredUnixMs > 0
                ? state.PendingLearnMeasuredUnixMs
                : state.PendingLearnUnixMs;
            _learnCard.Visible = true;
            UpdateLearnBannerText();
        }
        else
        {
            _hasPendingLearn = false;
            _pendingLearnMeasuredUnixMs = 0;
            _learnCard.Visible = false;
        }
    }

    private void UpdateLearnBannerText()
    {
        if (!_hasPendingLearn) return;
        _lblLearnText.Text = I18n.T(
            $"You set brightness to {_pendingLearnBrightness}%. Remember it for this light?",
            $"Parlaklığı elle %{_pendingLearnBrightness} yaptın. Bu ışıkta bunu hatırlayayım mı?");
    }

    private async Task AcceptPendingLearnAsync()
    {
        if (!_hasPendingLearn || _isMeasuring) return;

        double learnedY = _pendingLearnY;
        double learnedLux = _pendingLearnLux;
        int savedBr = _pendingLearnBrightness;

        long ageMs = Program.NowMs - _pendingLearnMeasuredUnixMs;
        bool needsFreshMeasurement = _pendingLearnMeasuredUnixMs <= 0 ||
            ageMs < 0 ||
            ageMs > RunState.MeasurementFreshMaxAgeMs;

        if (needsFreshMeasurement)
        {
            _isMeasuring = true;
            _btnMeasure.Enabled = false;
            _btnLike.Enabled = false;
            _btnLearnYes.Enabled = false;
            _btnLearnNo.Enabled = false;
            _btnLearnYes.Text = I18n.T("Measuring…", "Ölçülüyor…");
            _pill.IsInteractive = false;

            try
            {
                var cfg = _config;
                var res = await Task.Run(() => MeasureWithUsageGuard(cfg, "gui-learn"));
                if (!res.Ok || res.Measurement is null)
                {
                    ShowTransientError(res.Error ?? I18n.T("Camera measurement failed.", "Kamera ölçümü başarısız."));
                    return;
                }

                var m = res.Measurement;
                _lastLux = m.EstimatedLux;
                _lastMeasuredAt = DateTime.Now;
                RenderAmbient();
                MeasurementCompleted?.Invoke(m);

                learnedY = m.EffectiveY;
                learnedLux = m.EstimatedLux;
                Program.RecordAppliedBrightness(savedBr, m);
            }
            finally
            {
                _btnMeasure.Enabled = true;
                _btnLike.Enabled = true;
                _btnLearnYes.Enabled = true;
                _btnLearnNo.Enabled = true;
                _btnLearnYes.Text = I18n.T("Remember", "Hatırla");
                _pill.IsInteractive = true;
                _isMeasuring = false;
            }
        }

        AddOrUpdateCalibrationPoint(learnedY, learnedLux, savedBr);
        SyncPreferencesFromConfig();
        CalibrationOrBoundsChanged?.Invoke();

        ClearPendingLearnState();

        _btnLike.Tone = SecondaryTone.Success;
        _btnLike.Text = I18n.IsTr
            ? $"~{learnedLux:0} lux → %{savedBr} hatırlanacak"
            : $"~{learnedLux:0} lux → {savedBr}% saved";
        _likeResetTimer.Stop();
        _likeResetTimer.Start();
    }

    private void DismissPendingLearn()
    {
        if (_isMeasuring) return;
        ClearPendingLearnState();
    }

    private void ClearPendingLearnState()
    {
        var state = RunState.Load();
        state.ClearPendingLearn();
        state.Save();

        _hasPendingLearn = false;
        _pendingLearnMeasuredUnixMs = 0;
        _learnCard.Visible = false;
        LayoutPage();
    }

    private void ConfirmAndResetDefaults()
    {
        bool confirmed = ThemedConfirmDialog.Show(
            this,
            I18n.T("Reset to defaults?", "Varsayılana dönülsün mü?"),
            I18n.T(
                "Restores the default brightness curve, limits (10%–100%), sensitivity (Normal), and transition speed (1200 ms). Your language, theme, and schedule settings will be kept.",
                "Varsayılan parlaklık eğrisi, sınırlar (%10–%100), duyarlılık (Normal) ve geçiş süresi (1200 ms) geri yüklenir. Dil, tema ve zamanlama ayarlarınız korunur."),
            I18n.T("Reset", "Varsayılana dön"),
            I18n.T("Cancel", "İptal"));

        if (!confirmed) return;

        _config.RestoreDefaultBrightnessSettings();
        _config.Save();
        SyncPreferencesFromConfig();
        CalibrationOrBoundsChanged?.Invoke();
        DefaultsRestored?.Invoke();
    }

    private void RenderAmbient()
    {
        if (!_lastLux.HasValue)
        {
            _lblAmbientReading.Text = I18n.T("Waiting for measurement", "Ölçüm bekleniyor");
            _lblAmbientTime.Text = I18n.T("Not measured yet", "Henüz ölçülmedi");
            _luxBar.Lux = 0;
            _ambientIcon.IsNight = false;
            return;
        }

        double lux = _lastLux.Value;
        string word = DescribeLuxWord(lux);
        _lblAmbientReading.Text = $"~{lux:0} lux · {word}";
        string timeStr = _lastMeasuredAt?.ToString("HH:mm") ?? "--:--";
        _lblAmbientTime.Text = I18n.T($"Last: {timeStr}", $"Son ölçüm: {timeStr}");
        _luxBar.Lux = lux;
        _ambientIcon.IsNight = lux < 35.0;
    }

    public static string DescribeLuxWord(double lux)
    {
        if (lux < 20.0) return I18n.T("Dark", "Karanlık");
        if (lux < 75.0) return I18n.T("Dim room", "Loş oda");
        if (lux < 180.0) return I18n.T("Normal", "Normal");
        return I18n.T("Bright", "Aydınlık");
    }

    private void ShowTransientError(string message)
    {
        _hasErrorHint = true;
        ApplyLikeHintStyle();
        _lblLikeHint.Text = message;
        _hintResetTimer.Stop();
        _hintResetTimer.Start();
    }

    private static (bool Ok, LightMeasurement? Measurement, bool CameraBusy, string? Error) MeasureWithUsageGuard(AppConfig cfg, string trigger)
    {
        if (CameraUsageDetector.IsCameraInUseByOtherApp(cfg))
        {
            string busyMsg = WebcamLightSensor.GetCameraBusyMessage();
            Program.WriteLogEntry(cfg, $"[SKIP] camera busy ({trigger}): {busyMsg}");
            return (false, null, true, busyMsg);
        }

        bool ok = WebcamLightSensor.TryMeasure(cfg, out var m, out string? camErr, out bool cameraBusy);
        if (!ok && cameraBusy)
        {
            string busyMsg = camErr ?? WebcamLightSensor.GetCameraBusyMessage();
            Program.WriteLogEntry(cfg, $"[SKIP] camera busy ({trigger}): {busyMsg}");
            return (false, null, true, busyMsg);
        }

        return (ok, m, false, camErr);
    }

    public async Task MeasureAndApplyAsync()
    {
        if (_isMeasuring) return;
        _isMeasuring = true;
        _btnMeasure.IsMeasuring = true;
        _btnMeasure.Text = I18n.T("Measuring…", "Ölçülüyor…");
        _btnLike.Enabled = false;
        _btnLearnYes.Enabled = false;
        _btnLearnNo.Enabled = false;
        _pill.IsInteractive = false;

        try
        {
            var cfg = _config;
            var measureResult = await Task.Run(() =>
            {
                var res = MeasureWithUsageGuard(cfg, "gui-button");
                if (!res.Ok || res.Measurement is null)
                {
                    return (Ok: false, Measurement: (LightMeasurement?)null, Target: 0, Cur: (int?)null, Error: res.Error);
                }
                int target = cfg.EvaluateTargetBrightness(res.Measurement);
                bool gotCur = BrightnessController.TryGetBrightness(out int cur, out _);
                return (Ok: true, Measurement: res.Measurement, Target: target, Cur: gotCur ? cur : (int?)null, Error: (string?)null);
            });

            if (!measureResult.Ok || measureResult.Measurement is null)
            {
                ShowTransientError(measureResult.Error ?? I18n.T("Camera measurement failed.", "Kamera ölçümü başarısız."));
                return;
            }

            var m = measureResult.Measurement;
            _lastLux = m.EstimatedLux;
            _lastMeasuredAt = DateTime.Now;
            RenderAmbient();
            MeasurementCompleted?.Invoke(m);

            // Keep pill non-interactive while the real brightness ramp completes
            int transitionMs = (cfg.SmoothTransition && cfg.TransitionMs > 0) ? cfg.TransitionMs : 0;
            _pill.AnimateTo(measureResult.Target, transitionMs);

            var applyResult = await Task.Run(() =>
            {
                if (!BrightnessController.TrySetBrightness(
                        measureResult.Target,
                        measureResult.Cur,
                        cfg.SmoothTransition,
                        out string? setErr,
                        cfg.TransitionMs))
                {
                    return (Ok: false, Error: setErr);
                }

                int applied = BrightnessController.TryGetBrightness(out int readBack, out _)
                    ? readBack
                    : measureResult.Target;
                Program.RecordAppliedBrightness(applied, m);
                string fromStr = measureResult.Cur.HasValue ? $"{measureResult.Cur.Value}%" : "?";
                Program.WriteLogEntry(
                    cfg,
                    $"[OK] Trigger=gui-button | Camera='{m.CameraName}' | Mode={cfg.Mode} | {Program.FormatMeasurementLogFields(m)} | Brightness: {fromStr} -> {measureResult.Target}% | Elapsed={m.ElapsedMs}ms");
                return (Ok: true, Error: (string?)null);
            });

            if (!applyResult.Ok)
            {
                ShowTransientError(applyResult.Error ?? I18n.T("Failed to apply brightness.", "Parlaklık uygulanamadı."));
            }
        }
        finally
        {
            _btnMeasure.IsMeasuring = false;
            _btnMeasure.Text = I18n.T("Adjust Now", "Şimdi Ayarla");
            _btnLike.Enabled = true;
            _btnLearnYes.Enabled = true;
            _btnLearnNo.Enabled = true;
            _pill.IsInteractive = true;
            _isMeasuring = false;
        }
    }

    private async Task LikeCurrentBrightnessAsync()
    {
        if (_isMeasuring) return;
        _isMeasuring = true;
        _btnMeasure.Enabled = false;
        _btnLike.Enabled = false;
        _btnLike.Text = I18n.T("Measuring…", "Ölçülüyor…");
        _btnLearnYes.Enabled = false;
        _btnLearnNo.Enabled = false;
        _pill.IsInteractive = false;

        try
        {
            var cfg = _config;
            int? fallbackBr = _pill.HasValue ? _pill.Value : null;
            var res = await Task.Run(() =>
            {
                var measure = MeasureWithUsageGuard(cfg, "gui-like");
                if (!measure.Ok || measure.Measurement is null)
                {
                    return (Ok: false, Measurement: (LightMeasurement?)null, GotBr: false, Brightness: (int?)null, Error: measure.Error);
                }
                bool gotBr = BrightnessController.TryGetBrightness(out int curBr, out string? brErr);
                return (Ok: true, Measurement: measure.Measurement, GotBr: gotBr, Brightness: gotBr ? Math.Clamp(curBr, 0, 100) : fallbackBr, Error: brErr);
            });

            if (!res.Ok || res.Measurement is null || !res.Brightness.HasValue)
            {
                _btnLike.Tone = SecondaryTone.Accent;
                _btnLike.Text = I18n.T("I like this brightness", "Bu parlaklığı beğendim");
                ShowTransientError(res.Error ?? I18n.T("Camera measurement failed.", "Kamera ölçümü başarısız."));
                return;
            }

            var m = res.Measurement;
            int br = res.Brightness.Value;
            _lastLux = m.EstimatedLux;
            _lastMeasuredAt = DateTime.Now;
            RenderAmbient();
            MeasurementCompleted?.Invoke(m);
            if (!_pill.HasValue)
            {
                SetInitialBrightness(br);
            }

            AddOrUpdateCalibrationPoint(m.EffectiveY, m.EstimatedLux, br);
            Program.RecordAppliedBrightness(br, m);
            SyncPreferencesFromConfig();
            CalibrationOrBoundsChanged?.Invoke();

            _btnLike.Tone = SecondaryTone.Success;
            _btnLike.Text = I18n.IsTr
                ? $"~{m.EstimatedLux:0} lux → %{br} hatırlanacak"
                : $"~{m.EstimatedLux:0} lux → {br}% saved";
            _likeResetTimer.Stop();
            _likeResetTimer.Start();
        }
        finally
        {
            _btnMeasure.Enabled = true;
            _btnLike.Enabled = true;
            _btnLearnYes.Enabled = true;
            _btnLearnNo.Enabled = true;
            _pill.IsInteractive = true;
            _isMeasuring = false;
        }
    }

    private void AddOrUpdateCalibrationPoint(double effectiveY, double estimatedLux, int br)
    {
        string note = $"~{estimatedLux:0} Lux · {DescribeLuxWord(estimatedLux)}";
        _config.LearnCalibrationPoint(effectiveY, estimatedLux, br, note);
        _config.Save();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _likeResetTimer.Dispose();
            _hintResetTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class PreferenceSliderRow : Control
    {
        private readonly Label _lblTitle;
        private readonly Label _lblHint;
        private readonly RoundedBadge _badge;
        private readonly SingleSlider _slider;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Title
        {
            get => _lblTitle.Text;
            set => _lblTitle.Text = value ?? "";
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Hint
        {
            get => _lblHint.Text;
            set => _lblHint.Text = value ?? "";
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string BadgeText
        {
            get => _badge.Text;
            set
            {
                _badge.Text = value ?? "";
                LayoutRow();
            }
        }

        public PreferenceSliderRow(SingleSlider slider)
        {
            _slider = slider;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;

            _lblTitle = new Label();
            _lblHint = new Label();
            _badge = new RoundedBadge();

            Controls.AddRange([_lblTitle, _badge, _lblHint, _slider]);
            ApplyTheme();
            UpdateRecommendedHeight();
        }

        public void ApplyTheme()
        {
            var p = Theme.Current;
            _lblTitle.Font = Theme.Font(9.5f, FontStyle.Regular);
            _lblTitle.ForeColor = p.TextPrimary;
            _lblTitle.BackColor = p.CardBg;

            _lblHint.Font = Theme.Font(8.25f);
            _lblHint.ForeColor = p.TextSecondary;
            _lblHint.BackColor = p.CardBg;
        }

        public void UpdateRecommendedHeight()
        {
            int S(int px) => Theme.S(this, px);
            int titleH = Math.Max(S(20), _lblTitle.PreferredHeight + S(2));
            int hintH = Math.Max(S(16), _lblHint.PreferredHeight + S(2));
            int sliderH = S(26);
            Height = S(8) + titleH + S(1) + hintH + S(3) + sliderH + S(8);
            LayoutRow();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutRow();
        }

        private void LayoutRow()
        {
            int S(int px) => Theme.S(this, px);
            int padX = S(16);
            int titleH = Math.Max(S(20), _lblTitle.PreferredHeight + S(2));
            int hintH = Math.Max(S(16), _lblHint.PreferredHeight + S(2));

            int badgeW = Math.Max(S(64), TextRenderer.MeasureText(_badge.Text, Theme.Bold(8.75f)).Width + S(20));
            badgeW = Math.Min(badgeW, Math.Max(S(64), Width / 3));
            int badgeH = S(22);

            _badge.Bounds = new Rectangle(Width - padX - badgeW, S(7), badgeW, badgeH);
            _lblTitle.Bounds = new Rectangle(padX, S(8), Math.Max(S(80), _badge.Left - padX - S(8)), titleH);
            _lblHint.Bounds = new Rectangle(padX, _lblTitle.Bottom + S(1), Math.Max(S(80), Width - padX * 2), hintH);
            _slider.Bounds = new Rectangle(padX - S(2), _lblHint.Bottom + S(3), Math.Max(S(80), Width - padX * 2 + S(4)), S(26));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            RoundedCard.PaintChildInCard(e.Graphics, this, Theme.Current.CardBg, drawTopSeparator: true, fullWidthSeparator: false);
        }
    }

    private sealed class AmbientGlyphBox : Control
    {
        private bool _isNight;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsNight
        {
            get => _isNight;
            set { _isNight = value; Invalidate(); }
        }

        public AmbientGlyphBox()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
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
            var p = Theme.Current;

            var rect = new RectangleF(0f, 0f, Width - 1f, Height - 1f);
            using (var boxBrush = new SolidBrush(_isNight ? p.AmbientNightBg : p.AmbientDayBg))
            {
                g.FillRoundedRect(boxBrush, rect, Theme.Sf(this, 10f));
            }

            float pad = Theme.Sf(this, 6f);
            var glyphBox = new RectangleF(pad, pad, Width - pad * 2f - 1f, Height - pad * 2f - 1f);
            float stroke = Theme.Sf(this, 1.8f);
            if (_isNight)
            {
                GraphicsExtensions.DrawMoonGlyph(g, glyphBox, p.AmbientNightFg, stroke);
            }
            else
            {
                GraphicsExtensions.DrawSunGlyph(g, glyphBox, p.AmbientDayFg, stroke, filledCenter: false);
            }
        }
    }
}
