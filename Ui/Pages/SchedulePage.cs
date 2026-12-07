using System.Drawing;
using System.Windows.Forms;
using AutoCamBrightness.Ui.Controls;

namespace AutoCamBrightness.Ui.Pages;

internal sealed class SchedulePage : UserControl
{
    private readonly AppConfig _config;
    private readonly NoFocusScrollPanel _scrollHost;
    private readonly Panel _content;

    private readonly Label _lblTriggersHeader;
    private readonly RoundedCard _triggersCard;
    private readonly IosSettingRow _rowAutoWake;
    private readonly IosToggle _tglAutoWake;
    private readonly IosSettingRow _rowPeriodic;
    private readonly IosToggle _tglPeriodic;
    private readonly IosSettingRow _rowInterval;
    private readonly NumericStepper _numInterval;

    private readonly Label _lblPauseHeader;
    private readonly RoundedCard _pauseCard;
    private readonly IosSettingRow _rowBattery;
    private readonly IosToggle _tglBattery;
    private readonly IosSettingRow _rowIdle;
    private readonly NumericStepper _numIdle;
    private readonly IosSettingRow _rowOverride;
    private readonly IosToggle _tglOverride;
    private readonly IosSettingRow _rowOverrideMins;
    private readonly NumericStepper _numOverrideMins;

    private readonly Label _lblIntegrationHeader;
    private readonly RoundedCard _integrationCard;
    private readonly IosSettingRow _rowHotkey;
    private readonly SecondaryButton _btnHotkey;
    private readonly IosSettingRow _rowTaskStatus;
    private readonly Label _lblFootnote;

    private bool _suppressEvents;
    private bool _startupWakeOn;
    private bool _periodicTaskOn;
    private string? _statusFeedback;
    private bool _statusError;

    public event Func<bool, Task>? StartupWakeToggleRequested;
    public event Func<bool, Task>? PeriodicToggleRequested;
    public event Func<Task>? PeriodicSettingsChanged;

    public SchedulePage(AppConfig config)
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

        _lblTriggersHeader = new Label();
        _triggersCard = new RoundedCard { DrawRowSeparators = true };
        _tglAutoWake = new IosToggle();
        _tglPeriodic = new IosToggle();
        _numInterval = new NumericStepper { Minimum = 1, Maximum = 240, Increment = 1 };

        _rowAutoWake = new IosSettingRow(_tglAutoWake);
        _rowPeriodic = new IosSettingRow(_tglPeriodic);
        _rowInterval = new IosSettingRow(_numInterval);
        _triggersCard.Controls.AddRange([_rowAutoWake, _rowPeriodic, _rowInterval]);

        _lblPauseHeader = new Label();
        _pauseCard = new RoundedCard { DrawRowSeparators = true };
        _tglBattery = new IosToggle();
        _numIdle = new NumericStepper { Minimum = 0, Maximum = 240, Increment = 1 };
        _tglOverride = new IosToggle();
        _numOverrideMins = new NumericStepper { Minimum = 1, Maximum = 600, Increment = 5 };

        _rowBattery = new IosSettingRow(_tglBattery);
        _rowIdle = new IosSettingRow(_numIdle);
        _rowOverride = new IosSettingRow(_tglOverride);
        _rowOverrideMins = new IosSettingRow(_numOverrideMins);
        _pauseCard.Controls.AddRange([_rowBattery, _rowIdle, _rowOverride, _rowOverrideMins]);

        _lblIntegrationHeader = new Label();
        _integrationCard = new RoundedCard { DrawRowSeparators = true };
        _btnHotkey = new SecondaryButton { IsPill = true };
        _rowHotkey = new IosSettingRow(_btnHotkey);
        _rowTaskStatus = new IosSettingRow();
        _integrationCard.Controls.AddRange([_rowHotkey, _rowTaskStatus]);

        _lblFootnote = new Label();

        _content.Controls.AddRange([
            _lblTriggersHeader, _triggersCard,
            _lblPauseHeader, _pauseCard,
            _lblIntegrationHeader, _integrationCard,
            _lblFootnote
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

    private void WireEvents()
    {
        _tglAutoWake.CheckedChanged += async (_, _) =>
        {
            if (_suppressEvents || StartupWakeToggleRequested is null) return;
            await StartupWakeToggleRequested(_tglAutoWake.Checked);
        };

        _tglPeriodic.CheckedChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            UpdatePeriodicEnabledState();
            if (PeriodicToggleRequested is not null)
            {
                await PeriodicToggleRequested(_tglPeriodic.Checked);
            }
        };

        _numInterval.ValueChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            _config.PeriodicIntervalMinutes = (int)_numInterval.Value;
            _config.Save();
            if (PeriodicSettingsChanged is not null)
            {
                await PeriodicSettingsChanged();
            }
        };

        _tglBattery.CheckedChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            _config.PeriodicPauseOnBattery = _tglBattery.Checked;
            _config.Save();
            if (PeriodicSettingsChanged is not null)
            {
                await PeriodicSettingsChanged();
            }
        };

        _numIdle.ValueChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.PeriodicSkipWhenIdleMinutes = (int)_numIdle.Value;
            _config.Save();
        };

        _tglOverride.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.RespectManualOverride = _tglOverride.Checked;
            UpdatePeriodicEnabledState();
            _config.Save();
        };

        _numOverrideMins.ValueChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _config.ManualOverridePauseMinutes = (int)_numOverrideMins.Value;
            _config.Save();
        };

        _btnHotkey.Click += async (_, _) => await CreateHotkeyAsync();
    }

    public void LoadFromConfig()
    {
        _suppressEvents = true;
        try
        {
            _tglPeriodic.SetChecked(_config.PeriodicEnabled, animate: false, raiseEvent: false);
            _numInterval.SetValue(Math.Clamp(_config.PeriodicIntervalMinutes, 1, 240), false);
            _tglBattery.SetChecked(_config.PeriodicPauseOnBattery, animate: false, raiseEvent: false);
            _numIdle.SetValue(Math.Clamp(_config.PeriodicSkipWhenIdleMinutes, 0, 240), false);
            _tglOverride.SetChecked(_config.RespectManualOverride, animate: false, raiseEvent: false);
            _numOverrideMins.SetValue(Math.Clamp(_config.ManualOverridePauseMinutes, 1, 600), false);
            UpdatePeriodicEnabledState();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void RefreshFromConfig() => LoadFromConfig();

    public void SyncTaskStatus(bool startupWakeOn, bool periodicTaskOn, string? feedback = null, bool isError = false)
    {
        _startupWakeOn = startupWakeOn;
        _periodicTaskOn = periodicTaskOn;
        _statusFeedback = feedback;
        _statusError = isError;

        _suppressEvents = true;
        try
        {
            _tglAutoWake.SetChecked(startupWakeOn, animate: IsHandleCreated, raiseEvent: false);
            _tglPeriodic.SetChecked(_config.PeriodicEnabled, animate: IsHandleCreated, raiseEvent: false);
            _numInterval.SetValue(Math.Clamp(_config.PeriodicIntervalMinutes, 1, 240), false);
            UpdatePeriodicEnabledState();
        }
        finally
        {
            _suppressEvents = false;
        }

        UpdateTaskStatusRow();
    }

    private void UpdatePeriodicEnabledState()
    {
        bool per = _tglPeriodic.Checked;
        _numInterval.Enabled = per;
        _tglBattery.Enabled = per;
        _numIdle.Enabled = per;
        _tglOverride.Enabled = per;
        _numOverrideMins.Enabled = per && _tglOverride.Checked;
    }

    private void UpdateTaskStatusRow()
    {
        string mainTxt = _startupWakeOn
            ? I18n.T("Startup/Wake: Active", "Açılış/Uyku: Aktif")
            : I18n.T("Startup/Wake: Off", "Açılış/Uyku: Kapalı");
        string perTxt = _periodicTaskOn
            ? I18n.T($"Periodic: Every {_config.PeriodicIntervalMinutes} min", $"Periyodik: Her {_config.PeriodicIntervalMinutes} dk")
            : I18n.T("Periodic: Off", "Periyodik: Kapalı");

        _rowTaskStatus.ValueText = $"{mainTxt} · {perTxt}";
        _rowTaskStatus.AccentValue = _startupWakeOn || _periodicTaskOn;

        if (!string.IsNullOrEmpty(_statusFeedback))
        {
            _rowTaskStatus.Subtitle = _statusFeedback;
            _rowTaskStatus.DotColor = _statusError ? Theme.Current.Danger : Theme.Current.ToggleOn;
            _rowTaskStatus.HasDot = true;
        }
        else
        {
            _rowTaskStatus.Subtitle = I18n.T(
                "Shows whether Windows scheduled tasks are active",
                "Windows zamanlanmış görevlerinin etkin olup olmadığını gösterir");
            _rowTaskStatus.HasDot = false;
        }

        LayoutContent();
    }

    private async Task CreateHotkeyAsync()
    {
        _btnHotkey.Enabled = false;
        try
        {
            var res = await Task.Run(() =>
            {
                bool ok = TaskSchedulerHelper.CreateHotkeyShortcut("Ctrl+Alt+B", out _, out string? err);
                return (ok, err);
            });

            if (res.ok)
            {
                _btnHotkey.Tone = SecondaryTone.Success;
                _statusFeedback = I18n.T(
                    "Instant hotkey registered: Ctrl + Alt + B",
                    "Anlık klavye kısayolu tanımlandı: Ctrl + Alt + B");
                _statusError = false;
            }
            else
            {
                _statusFeedback = I18n.T($"Shortcut error: {res.err}", $"Kısayol hatası: {res.err}");
                _statusError = true;
            }
            UpdateTaskStatusRow();
        }
        finally
        {
            _btnHotkey.Enabled = true;
        }
    }

    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _scrollHost.BackColor = p.WindowBg;
        _content.BackColor = p.WindowBg;
        Theme.ApplyScrollTheme(_scrollHost, p.IsDark);

        foreach (var h in new[] { _lblTriggersHeader, _lblPauseHeader, _lblIntegrationHeader })
        {
            h.Font = Theme.Bold(8.5f);
            h.ForeColor = p.TextTertiary;
            h.BackColor = p.WindowBg;
        }

        _lblFootnote.Font = Theme.Font(8.5f);
        _lblFootnote.ForeColor = p.TextTertiary;
        _lblFootnote.BackColor = p.WindowBg;

        LayoutContent();
        Invalidate(true);
    }

    public void ApplyLocalization()
    {
        _lblTriggersHeader.Text = I18n.T("AUTOMATIC TRIGGERS", "OTOMATİK TETİKLEYİCİLER");
        _rowAutoWake.Title = I18n.T("Startup, sleep & hibernate", "Açılış, uyku ve hazırda bekleme");
        _rowAutoWake.Subtitle = I18n.T(
            "One-shot measurement at logon and system wake",
            "Oturum açıldığında ve sistem uyandığında tek seferlik ölçüm");

        _rowPeriodic.Title = I18n.T("Periodic re-measurement", "Periyodik yeniden ölçüm");
        _rowPeriodic.Subtitle = I18n.T(
            "Runs as a separate Windows Task Scheduler task",
            "Ayrı Windows Görev Zamanlayıcı görevi olarak çalışır");

        _rowInterval.Title = I18n.T("Measurement interval", "Ölçüm aralığı");
        _rowInterval.Subtitle = I18n.T(
            "How often automatic light checks run",
            "Otomatik ışık kontrollerinin ne sıklıkla çalışacağı");
        _numInterval.Suffix = I18n.T(" min", " dk");

        _lblPauseHeader.Text = I18n.T("SMART PAUSE", "AKILLI DURAKLATMA");
        _rowBattery.Title = I18n.T("Pause periodic measurement on battery", "Pildeyken periyodik ölçümü duraklat");
        _rowBattery.Subtitle = I18n.T(
            "Saves battery when the laptop is unplugged",
            "Şarjda değilken pil tasarrufu sağlar");
        _rowIdle.Title = I18n.T("Skip if user idle (0 = never)", "Kullanıcı boştaysa atla (0 = hiç)");
        _rowIdle.Subtitle = I18n.T(
            "Skips checks when away from keyboard",
            "Bilgisayar başından kalktığında ölçümü atlar");
        _numIdle.Suffix = I18n.T(" min", " dk");

        _rowOverride.Title = I18n.T("Respect manual brightness changes", "Elle değişiklikten sonra duraklat");
        _rowOverride.Subtitle = I18n.T(
            "Pauses auto-adjust if you change brightness yourself",
            "Parlaklığı elle değiştirirsen otomatik ayarı bekletir");
        _rowOverrideMins.Title = I18n.T("Pause duration after manual change", "Elle değişiklik sonrası bekleme");
        _rowOverrideMins.Subtitle = I18n.T(
            "How long to wait before resuming auto-adjust",
            "Otomatik ayara dönmeden önce beklenecek süre");
        _numOverrideMins.Suffix = I18n.T(" min", " dk");

        _lblIntegrationHeader.Text = I18n.T("SHORTCUT & TASK STATUS", "KISAYOL VE GÖREV DURUMU");
        _rowHotkey.Title = I18n.T("Instant adjustment hotkey", "Anlık ölçüm klavye kısayolu");
        _rowHotkey.Subtitle = I18n.T(
            "Creates a shortcut to adjust brightness anytime",
            "İstediğin an tek tuşla ölçüm için kısayol oluşturur");
        _btnHotkey.Text = I18n.T("Create Ctrl+Alt+B", "Ctrl+Alt+B Oluştur");
        _rowTaskStatus.Title = I18n.T("Task Scheduler status", "Görev Zamanlayıcı durumu");

        _lblFootnote.Text = I18n.T(
            "All scheduled tasks run under standard user privileges via Windows Task Scheduler; no persistent background service stays active.",
            "Tüm zamanlanmış görevler standart kullanıcı yetkisiyle Windows Görev Zamanlayıcı üzerinden yönetilir; arka planda çalışan kalıcı servis bulunmaz.");

        UpdateTaskStatusRow();
        LayoutContent();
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

        foreach (var t in new[] { _tglAutoWake, _tglPeriodic, _tglBattery, _tglOverride })
        {
            t.UpdateScaledSize();
        }
        foreach (var n in new[] { _numInterval, _numIdle, _numOverrideMins })
        {
            n.Size = new Size(S(132), S(30));
        }
        _btnHotkey.Size = new Size(S(182), S(30));

        y = PlaceGroup(_lblTriggersHeader, _triggersCard, [_rowAutoWake, _rowPeriodic, _rowInterval], left, y, contentW);
        y += S(16);
        y = PlaceGroup(_lblPauseHeader, _pauseCard, [_rowBattery, _rowIdle, _rowOverride, _rowOverrideMins], left, y, contentW);
        y += S(16);
        y = PlaceGroup(_lblIntegrationHeader, _integrationCard, [_rowHotkey, _rowTaskStatus], left, y, contentW);
        y += S(12);

        int footW = Math.Max(S(120), contentW - S(24));
        var measured = TextRenderer.MeasureText(
            _lblFootnote.Text,
            _lblFootnote.Font,
            new Size(footW, int.MaxValue),
            TextFormatFlags.WordBreak);
        _lblFootnote.Bounds = new Rectangle(left + S(12), y, footW, Math.Max(S(36), measured.Height + S(4)));
        _scrollHost.UpdateContentLayout(_content, _lblFootnote.Bottom + padBot);
    }

    private int PlaceGroup(Label header, RoundedCard card, IosSettingRow[] rows, int x, int y, int width)
    {
        int S(int px) => Theme.S(this, px);
        int headerH = Math.Max(S(18), header.PreferredHeight + S(2));
        header.Bounds = new Rectangle(x + S(14), y, width - S(28), headerH);
        y += headerH + S(4);

        int rowY = 1;
        foreach (var row in rows)
        {
            row.UpdateRecommendedHeight();
            row.Bounds = new Rectangle(1, rowY, width - 2, row.Height);
            rowY += row.Height;
        }
        card.Bounds = new Rectangle(x, y, width, rowY + 1);
        return card.Bottom;
    }
}
