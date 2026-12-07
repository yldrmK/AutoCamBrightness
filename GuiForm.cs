using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using AutoCamBrightness.Ui;
using AutoCamBrightness.Ui.Controls;
using AutoCamBrightness.Ui.Pages;

namespace AutoCamBrightness;

internal sealed class GuiForm : Form
{
    private readonly AppConfig _config;
    private readonly BrightnessPreview _brightnessPreview = new();

    private readonly TopHeaderBar _topHeader;
    private readonly SidebarNav _sidebar;
    private readonly Panel _mainPane;
    private readonly PaneHeaderBar _paneHeader;
    private readonly Panel _pageHost;

    private readonly BrightnessPage _brightnessPage;
    private readonly CalibrationPage _calibrationPage;
    private readonly SchedulePage _schedulePage;
    private readonly AdvancedPage _advancedPage;
    private readonly AboutPage _aboutPage;

    private AppPage _activePage = AppPage.Brightness;
    private bool _startupWakeActive;
    private bool _periodicTaskActive;
    private readonly SemaphoreSlim _taskOpLock = new(1, 1);
    private readonly Icon? _appIcon;
    private NotifyIcon? _trayIcon;
    private ContextMenuStrip? _trayMenu;
    private ToolStripMenuItem? _trayAdjustItem;
    private ToolStripMenuItem? _trayOpenItem;
    private ToolStripSeparator? _traySeparator;
    private ToolStripMenuItem? _trayExitItem;
    private string _lastTrayText = "";
    private bool _exitRequested;
    private bool _trayHintShown;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showSignalWait;
    private EventWaitHandle? _exitSignal;
    private RegisteredWaitHandle? _exitSignalWait;

    // Name of the event a second GUI launch sets to bring this window back (see Program GUI branch).
    internal const string ShowSignalName = @"Local\AutoCamBrightness_GuiShow";
    // Set by the installer/uninstaller so the app really exits (closing the window only hides it to the tray).
    internal const string ExitSignalName = @"Local\AutoCamBrightness_GuiExit";

    // Started by Windows sign-in (--tray): stay next to the clock until the user opens the window.
    private bool _startHidden;

    public GuiForm(AppConfig config, bool startHidden = false)
    {
        _config = config;
        _startHidden = startHidden;
        Theme.ApplyThemePreference(_config.ThemePreference);

        _appIcon = LoadAppIcon();
        if (_appIcon is not null)
        {
            Icon = _appIcon;
        }

        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.Regular(9F);

        _topHeader = new TopHeaderBar { Dock = DockStyle.Top };
        _topHeader.ThemeToggleClicked += () =>
        {
            Theme.Toggle();
            _config.ThemePreference = Theme.Current.IsDark ? "dark" : "light";
            _config.Save();
        };

        _sidebar = new SidebarNav { Dock = DockStyle.Left };
        _sidebar.PageSelected += SwitchPage;

        _mainPane = new Panel { Dock = DockStyle.Fill };
        _paneHeader = new PaneHeaderBar { Dock = DockStyle.Top };
        _pageHost = new Panel { Dock = DockStyle.Fill };

        _brightnessPage = new BrightnessPage(_config, _brightnessPreview) { Dock = DockStyle.Fill };
        _calibrationPage = new CalibrationPage(_config, _brightnessPreview, () => _brightnessPage.CurrentDisplayBrightness) { Dock = DockStyle.Fill, Visible = false };
        _schedulePage = new SchedulePage(_config) { Dock = DockStyle.Fill, Visible = false };
        _advancedPage = new AdvancedPage(_config) { Dock = DockStyle.Fill, Visible = false };
        _aboutPage = new AboutPage { Dock = DockStyle.Fill, Visible = false };

        _pageHost.Controls.AddRange([
            _brightnessPage,
            _calibrationPage,
            _schedulePage,
            _advancedPage,
            _aboutPage
        ]);

        _mainPane.Controls.Add(_pageHost);
        _mainPane.Controls.Add(_paneHeader);

        Controls.Add(_mainPane);
        Controls.Add(_sidebar);
        Controls.Add(_topHeader);

        ApplyDpiGeometry(setClientSize: true);
        WireCrossPageEvents();

        Theme.ThemeChanged += OnThemeChanged;
        HandleCreated += (_, _) =>
        {
            Theme.ApplyWindowChrome(Handle, Theme.Current.IsDark);
            ApplyDpiGeometry(setClientSize: true);
        };
        DpiChanged += (_, _) =>
        {
            ApplyDpiGeometry(setClientSize: false);
            RelayoutAllPages();
        };
        Shown += OnFormFirstShown;

        InitializeTrayIcon();
        InitializeShowSignal();
        ApplyTheme();
        ApplyLocalization();
        UpdateHeaderBadge();
    }

    private void ApplyDpiGeometry(bool setClientSize)
    {
        _topHeader.Height = Theme.S(this, 44);
        _sidebar.Width = Theme.S(this, 224);
        _paneHeader.Height = Theme.S(this, 54);

        if (setClientSize)
        {
            var work = Screen.FromControl(this).WorkingArea;
            int frameW = IsHandleCreated ? Math.Max(0, Size.Width - ClientSize.Width) : 16;
            int frameH = IsHandleCreated ? Math.Max(0, Size.Height - ClientSize.Height) : 39;

            int targetClientW = Math.Min(Theme.S(this, 960), Math.Max(640, work.Width - frameW - 16));
            int targetClientH = Math.Min(Theme.S(this, 660), Math.Max(480, work.Height - frameH - 16));
            ClientSize = new Size(targetClientW, targetClientH);

            int minClientW = Math.Min(Theme.S(this, 800), targetClientW);
            int minClientH = Math.Min(Theme.S(this, 560), targetClientH);
            MinimumSize = new Size(minClientW + frameW, minClientH + frameH);
        }
    }

    private void RelayoutAllPages()
    {
        _brightnessPage.Relayout();
        _calibrationPage.Relayout();
        _schedulePage.Relayout();
        _advancedPage.Relayout();
        _aboutPage.Relayout();
        _topHeader.Invalidate();
        _sidebar.Invalidate();
        _paneHeader.Invalidate();
    }

    private void WireCrossPageEvents()
    {
        _brightnessPage.DisplayedBrightnessChanged += _ =>
        {
            if (_activePage == AppPage.Brightness) UpdateHeaderBadge();
            UpdateTrayTooltip();
        };

        _brightnessPage.MeasurementCompleted += m =>
        {
            _calibrationPage.SetLastMeasurement(m);
            if (_activePage == AppPage.Calibration) UpdateHeaderBadge();
        };

        _brightnessPage.CalibrationOrBoundsChanged += () =>
        {
            _calibrationPage.RefreshCurveAndPoints();
            UpdateHeaderBadge();
        };

        _brightnessPage.DefaultsRestored += () =>
        {
            _advancedPage.LoadFromConfig();
        };

        _calibrationPage.CurveChanged += () =>
        {
            _brightnessPage.SyncBoundsFromConfig();
            if (_activePage == AppPage.Calibration) UpdateHeaderBadge();
        };

        _brightnessPage.StartupWakeToggleRequested += SetStartupWakeAsync;
        _schedulePage.StartupWakeToggleRequested += SetStartupWakeAsync;

        _schedulePage.PeriodicToggleRequested += SetPeriodicAsync;
        _schedulePage.PeriodicSettingsChanged += ApplyPeriodicSettingsAsync;

        _advancedPage.LanguageChanged += () =>
        {
            ApplyLocalization();
            UpdateHeaderBadge();
        };
    }

    private void SwitchPage(AppPage page)
    {
        _activePage = page;
        _sidebar.SelectedPage = page;

        _brightnessPage.Visible = page == AppPage.Brightness;
        _calibrationPage.Visible = page == AppPage.Calibration;
        _schedulePage.Visible = page == AppPage.Schedule;
        _advancedPage.Visible = page == AppPage.Advanced;
        _aboutPage.Visible = page == AppPage.About;

        if (page == AppPage.Brightness)
        {
            _brightnessPage.SyncToggles(_startupWakeActive);
        }
        else if (page == AppPage.Calibration)
        {
            _calibrationPage.RefreshCurveAndPoints();
        }
        else if (page == AppPage.Schedule)
        {
            _schedulePage.RefreshFromConfig();
        }
        else if (page == AppPage.Advanced)
        {
            _ = _advancedPage.LoadCamerasAsync();
        }

        switch (page)
        {
            case AppPage.Brightness: _brightnessPage.ResetScroll(); break;
            case AppPage.Calibration: _calibrationPage.ResetScroll(); break;
            case AppPage.Schedule: _schedulePage.ResetScroll(); break;
            case AppPage.Advanced: _advancedPage.ResetScroll(); break;
            case AppPage.About: _aboutPage.ResetScroll(); break;
        }

        UpdatePaneTitle();
        UpdateHeaderBadge();
    }

    private void OnThemeChanged()
    {
        if (InvokeRequired)
        {
            BeginInvoke(OnThemeChanged);
            return;
        }
        Theme.ApplyWindowChrome(Handle, Theme.Current.IsDark);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.WindowBg;
        _mainPane.BackColor = p.WindowBg;
        _pageHost.BackColor = p.WindowBg;

        _topHeader.Invalidate();
        _sidebar.Invalidate();
        _paneHeader.Invalidate();

        _brightnessPage.ApplyTheme();
        _calibrationPage.ApplyTheme();
        _schedulePage.ApplyTheme();
        _advancedPage.ApplyTheme();
        _aboutPage.ApplyTheme();
        ApplyTrayTheme();
    }

    private void ApplyLocalization()
    {
        Text = I18n.T(
            "AutoCamBrightness — Control & Calibration",
            "AutoCamBrightness — Kontrol ve Kalibrasyon");

        _topHeader.ApplyLocalization();
        _sidebar.ApplyLocalization();
        UpdatePaneTitle();

        _brightnessPage.ApplyLocalization();
        _brightnessPage.SyncToggles(_startupWakeActive);
        _calibrationPage.ApplyLocalization();
        _schedulePage.ApplyLocalization();
        _advancedPage.ApplyLocalization();
        _aboutPage.ApplyLocalization();
        ApplyTrayLocalization();
        UpdateTrayTooltip();
        UpdateHeaderBadge();
    }

    private void UpdatePaneTitle()
    {
        _paneHeader.Title = _activePage switch
        {
            AppPage.Brightness => I18n.T("Brightness", "Parlaklık"),
            AppPage.Calibration => I18n.T("Calibration", "Kalibrasyon"),
            AppPage.Schedule => I18n.T("Schedule", "Zamanlama"),
            AppPage.Advanced => I18n.T("Advanced", "Gelişmiş"),
            _ => I18n.T("About", "Hakkında")
        };
    }

    private void UpdateHeaderBadge()
    {
        int? curBr = _brightnessPage.CurrentDisplayBrightness;
        string brText = curBr.HasValue
            ? (I18n.IsTr ? $"Ekran %{curBr.Value}" : $"Screen {curBr.Value}%")
            : (I18n.IsTr ? "Ekran --" : "Screen --");

        _paneHeader.BadgeText = _activePage switch
        {
            AppPage.Calibration => I18n.T(
                $"{_calibrationPage.PointCount} points",
                $"{_calibrationPage.PointCount} nokta"),
            AppPage.Schedule => _startupWakeActive
                ? I18n.T("Auto enabled", "Otomatik açık")
                : I18n.T("Manual mode", "Elle mod"),
            AppPage.Advanced => _config.UseFixedExposureIfSupported
                ? I18n.T("Fixed exposure", "Sabit pozlama")
                : I18n.T("Auto exposure", "Otomatik pozlama"),
            AppPage.About => I18n.T(
                $"Version {AboutPage.GetDisplayVersion()}",
                $"Sürüm {AboutPage.GetDisplayVersion()}"),
            _ => brText
        };
    }

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden && value)
        {
            // Application.Run makes the form visible once; swallow that so only the tray icon appears.
            // The next Show() (tray click, second launch) runs the normal first-show path.
            _startHidden = false;
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
            if (_trayIcon is not null && !IsDisposed)
            {
                UpdateTrayTooltip();
                _trayIcon.Visible = true;
            }
            return;
        }
        base.SetVisibleCore(value);
    }

    private async void OnFormFirstShown(object? sender, EventArgs e)
    {
        if (_trayIcon is not null && !IsDisposed)
        {
            UpdateTrayTooltip();
            _trayIcon.Visible = true;
        }
        _brightnessPage.ResetScroll();
        try
        {
            var brightnessTask = Task.Run(() =>
            {
                bool ok = BrightnessController.TryGetBrightness(out int cur, out _);
                return (ok, cur);
            });

            var statusTask = Task.Run(() =>
            {
                bool mainExists = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.MainTaskName);
                bool perExists = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.PeriodicTaskName);
                bool pathMatches = !mainExists || TaskSchedulerHelper.IsTaskPointingToCurrentExe(TaskSchedulerHelper.MainTaskName);
                return (mainExists, perExists, pathMatches);
            });

            var br = await brightnessTask;
            if (IsDisposed) return;
            if (br.ok)
            {
                _brightnessPage.SetInitialBrightness(br.cur);
                UpdateHeaderBadge();
            }

            var st = await statusTask;
            if (IsDisposed) return;

            _startupWakeActive = st.mainExists;
            _periodicTaskActive = st.perExists;
            _brightnessPage.SyncToggles(_startupWakeActive);
            _schedulePage.SyncTaskStatus(_startupWakeActive, _periodicTaskActive);
            if (_activePage == AppPage.Brightness) _brightnessPage.ResetScroll();
            UpdateHeaderBadge();

            if (st.mainExists && !st.pathMatches)
            {
                var heal = await Task.Run(() =>
                {
                    bool okMain = TaskSchedulerHelper.InstallMainTask(out string? err1);
                    string? err2 = null;
                    bool okPer = okMain && TaskSchedulerHelper.ApplyPeriodicTask(_config, out err2);
                    bool mainOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.MainTaskName);
                    bool perOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.PeriodicTaskName);
                    return (okMain, okPer, mainOn, perOn, err: err1 ?? err2);
                });

                if (IsDisposed) return;
                _startupWakeActive = heal.mainOn;
                _periodicTaskActive = heal.perOn;
                string? feedback = heal.okMain
                    ? I18n.T(
                        "Auto-updated scheduled task path to match executable location.",
                        "Uygulama taşındığı için otomatik görev yolu güncellendi.")
                    : heal.err;
                _brightnessPage.SyncToggles(_startupWakeActive);
                _schedulePage.SyncTaskStatus(_startupWakeActive, _periodicTaskActive, feedback, !heal.okMain);
                UpdateHeaderBadge();
                return;
            }

            if (!st.mainExists && !_config.FirstRunPromptShown)
            {
                _config.FirstRunPromptShown = true;
                _config.Save();

                string promptMsg = I18n.T(
                    "Would you like to enable automatic brightness adjustment at Windows startup and when waking from sleep/hibernate?\n\n(Measuring is done by Windows scheduled tasks; you do not need to keep the app open. You can remove this anytime with one click.)",
                    "Windows açıldığında ve uyku / hazırda bekleme modundan uyandığında ekran parlaklığının otomatik ayarlanmasını etkinleştirmek ister misiniz?\n\n(Ölçümü Windows zamanlanmış görevleri yapar; uygulamayı açık tutmanız gerekmez. İstediğiniz an tek tıkla kaldırabilirsiniz.)");
                string promptTitle = I18n.T("Enable Automatic Startup & Wake?", "Otomatik Başlatma Etkinleştirilsin mi?");

                var answer = MessageBox.Show(
                    this,
                    promptMsg,
                    promptTitle,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer == DialogResult.Yes && !IsDisposed)
                {
                    await SetStartupWakeAsync(true);
                }
            }

            _ = _advancedPage.LoadCamerasAsync();
        }
        catch
        {
            // Prevent unhandled exceptions in async void Shown handler
        }
    }

    private async Task SetStartupWakeAsync(bool enable)
    {
        await _taskOpLock.WaitAsync();
        try
        {
            var res = await Task.Run(() =>
            {
                bool ok;
                string? err = null;
                if (enable)
                {
                    ok = TaskSchedulerHelper.InstallMainTask(out err);
                    if (ok && _config.PeriodicEnabled)
                    {
                        _ = TaskSchedulerHelper.ApplyPeriodicTask(_config, out _);
                    }
                }
                else
                {
                    ok = !TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.MainTaskName) ||
                         TaskSchedulerHelper.DeleteTask(TaskSchedulerHelper.MainTaskName, out err);
                }

                bool mainOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.MainTaskName);
                bool perOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.PeriodicTaskName);
                return (ok, err, mainOn, perOn);
            });

            if (IsDisposed) return;
            _startupWakeActive = res.mainOn;
            _periodicTaskActive = res.perOn;
            string feedback = res.ok
                ? I18n.T("Automatic schedule updated.", "Otomatik zamanlama güncellendi.")
                : I18n.T($"Task error: {res.err}", $"Görev hatası: {res.err}");

            _brightnessPage.SyncToggles(_startupWakeActive);
            _schedulePage.SyncTaskStatus(_startupWakeActive, _periodicTaskActive, feedback, !res.ok);
            UpdateHeaderBadge();
        }
        finally
        {
            _taskOpLock.Release();
        }
    }

    private async Task SetPeriodicAsync(bool enable)
    {
        _config.PeriodicEnabled = enable;
        _config.Save();
        await ApplyPeriodicSettingsAsync();
    }

    private async Task ApplyPeriodicSettingsAsync()
    {
        await _taskOpLock.WaitAsync();
        try
        {
            var cfg = _config;
            var res = await Task.Run(() =>
            {
                bool ok = TaskSchedulerHelper.ApplyPeriodicTask(cfg, out string? err);
                bool mainOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.MainTaskName);
                bool perOn = TaskSchedulerHelper.TaskExists(TaskSchedulerHelper.PeriodicTaskName);
                return (ok, err, mainOn, perOn);
            });

            if (IsDisposed) return;
            _startupWakeActive = res.mainOn;
            _periodicTaskActive = res.perOn;
            string feedback = res.ok
                ? I18n.T("Periodic schedule updated.", "Periyodik zamanlama güncellendi.")
                : I18n.T($"Schedule update error: {res.err}", $"Zamanlama güncelleme hatası: {res.err}");

            _brightnessPage.SyncToggles(_startupWakeActive);
            _schedulePage.SyncTaskStatus(_startupWakeActive, _periodicTaskActive, feedback, !res.ok);
            UpdateHeaderBadge();
        }
        finally
        {
            _taskOpLock.Release();
        }
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            using var stream = typeof(GuiForm).Assembly.GetManifestResourceStream("AutoCamBrightness.app.ico");
            if (stream is not null)
            {
                return new Icon(stream);
            }

            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
            {
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            }
        }
        catch
        {
            // Ignore icon load errors; fall back to default window icon
        }

        return null;
    }

    private void InitializeTrayIcon()
    {
        if (_appIcon is null) return;

        _trayAdjustItem = new ToolStripMenuItem();
        _trayAdjustItem.Click += async (_, _) =>
        {
            if (!IsDisposed)
            {
                await _brightnessPage.MeasureAndApplyAsync();
            }
        };

        _trayOpenItem = new ToolStripMenuItem();
        _trayOpenItem.Click += (_, _) => RestoreAndActivate();

        _traySeparator = new ToolStripSeparator();

        _trayExitItem = new ToolStripMenuItem();
        _trayExitItem.Click += (_, _) =>
        {
            if (!IsDisposed)
            {
                BeginInvoke(ExitApplication);
            }
        };

        _trayMenu = new ContextMenuStrip
        {
            Renderer = new ThemedSelect.ThemedMenuRenderer(),
            ShowImageMargin = false,
            Font = Theme.Font(9.25f)
        };
        _trayMenu.Items.AddRange([
            _trayAdjustItem,
            _trayOpenItem,
            _traySeparator,
            _trayExitItem
        ]);
        _trayMenu.Opening += (_, _) =>
        {
            ApplyTrayTheme();
            ApplyTrayLocalization();
            if (_trayAdjustItem is not null)
            {
                _trayAdjustItem.Enabled = !_brightnessPage.IsMeasuring;
            }
        };

        _trayIcon = new NotifyIcon
        {
            Icon = _appIcon,
            ContextMenuStrip = _trayMenu,
            Visible = false
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                RestoreAndActivate();
            }
        };
        _trayIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                RestoreAndActivate();
            }
        };
    }

    private void ApplyTrayTheme()
    {
        if (_trayMenu is null) return;
        var p = Theme.Current;
        _trayMenu.BackColor = p.CardBg;
        _trayMenu.ForeColor = p.TextPrimary;

        ToolStripMenuItem?[] items = [_trayAdjustItem, _trayOpenItem, _trayExitItem];
        foreach (var item in items)
        {
            if (item is null) continue;
            item.BackColor = p.CardBg;
            item.ForeColor = p.TextPrimary;
        }
    }

    private void ApplyTrayLocalization()
    {
        if (_trayAdjustItem is not null)
        {
            _trayAdjustItem.Text = I18n.T("Adjust now", "Şimdi Ayarla");
        }
        if (_trayOpenItem is not null)
        {
            _trayOpenItem.Text = I18n.T("Open", "Aç");
        }
        if (_trayExitItem is not null)
        {
            _trayExitItem.Text = I18n.T("Exit", "Çıkış");
        }
    }

    private void UpdateTrayTooltip()
    {
        if (_trayIcon is null || IsDisposed) return;

        int? curBr = _brightnessPage.CurrentDisplayBrightness;
        string text = curBr.HasValue
            ? (I18n.IsTr
                ? $"AutoCamBrightness — %{curBr.Value}"
                : $"AutoCamBrightness — {curBr.Value}%")
            : "AutoCamBrightness";

        if (text.Length >= 63)
        {
            text = text[..62];
        }

        if (!string.Equals(_lastTrayText, text, StringComparison.Ordinal))
        {
            _lastTrayText = text;
            _trayIcon.Text = text;
        }
    }

    private void RestoreAndActivate()
    {
        if (IsDisposed) return;
        if (!Visible)
        {
            Show();
        }
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        else if (NativeMethods.IsIconic(Handle))
        {
            // Windows may apply the launcher's "minimized" start mode to the first real show
            NativeMethods.ShowWindow(Handle, 9); // SW_RESTORE
        }
        BringToFront();
        Activate();
        NativeMethods.SetForegroundWindow(Handle);
    }

    private void HideAndDisposeTrayIcon()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip = null;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    private void ExitApplication()
    {
        if (IsDisposed) return;
        _exitRequested = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Window X / Alt+F4 / taskbar close: keep running next to the clock.
        // Tray "Exit", Windows shutdown/logoff and Task Manager really close.
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing && _trayIcon is not null)
        {
            e.Cancel = true;
            Hide();
            ShowTrayHintOnce();
            return;
        }
        base.OnFormClosing(e);
    }

    private void ShowTrayHintOnce()
    {
        if (_trayHintShown || _trayIcon is null) return;
        _trayHintShown = true;
        try
        {
            _trayIcon.ShowBalloonTip(
                4000,
                "AutoCamBrightness",
                I18n.T(
                    "AutoCamBrightness keeps running next to the clock. To close it completely, right-click the icon and choose Exit.",
                    "AutoCamBrightness saatin yanında çalışmaya devam ediyor. Tamamen kapatmak için simgeye sağ tıklayıp Çıkış'ı seçin."),
                ToolTipIcon.Info);
        }
        catch
        {
            // Balloon is only a hint
        }
    }

    private void InitializeShowSignal()
    {
        (_showSignal, _showSignalWait) = ListenForSignal(ShowSignalName, RestoreAndActivate);
        (_exitSignal, _exitSignalWait) = ListenForSignal(ExitSignalName, ExitApplication);
    }

    private (EventWaitHandle?, RegisteredWaitHandle?) ListenForSignal(string name, Action onSignal)
    {
        try
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            var wait = ThreadPool.RegisterWaitForSingleObject(
                signal,
                (_, _) =>
                {
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke(onSignal);
                        }
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                },
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
            return (signal, wait);
        }
        catch
        {
            // Not fatal: a second launch / the installer then falls back to other means
            return (null, null);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        HideAndDisposeTrayIcon();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.ThemeChanged -= OnThemeChanged;
            _showSignalWait?.Unregister(null);
            _showSignalWait = null;
            _showSignal?.Dispose();
            _showSignal = null;
            _exitSignalWait?.Unregister(null);
            _exitSignalWait = null;
            _exitSignal?.Dispose();
            _exitSignal = null;
            HideAndDisposeTrayIcon();
            if (_trayMenu is not null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
                _trayAdjustItem = null;
                _trayOpenItem = null;
                _traySeparator = null;
                _trayExitItem = null;
            }
            _taskOpLock.Dispose();
            _brightnessPreview.Dispose();
            _appIcon?.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class TopHeaderBar : Control
    {
        private bool _hoverToggle;
        private string _toggleLabel = "";
        private RectangleF _toggleRect;

        public event Action? ThemeToggleClicked;

        public TopHeaderBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        public void ApplyLocalization()
        {
            _toggleLabel = Theme.Current.IsDark
                ? I18n.T("Light Mode", "Açık Mod")
                : I18n.T("Dark Mode", "Koyu Mod");
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hover = _toggleRect.Contains(e.Location);
            if (hover != _hoverToggle)
            {
                _hoverToggle = hover;
                Cursor = hover ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverToggle)
            {
                _hoverToggle = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _toggleRect.Contains(e.Location))
            {
                ThemeToggleClicked?.Invoke();
                ApplyLocalization();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = Theme.Current;

            _toggleLabel = p.IsDark
                ? I18n.T("Light Mode", "Açık Mod")
                : I18n.T("Dark Mode", "Koyu Mod");

            using (var bg = new SolidBrush(p.TitlebarBg))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            using (var sep = new Pen(p.Separator, 1f))
            {
                g.DrawLine(sep, 0, Height - 1, Width, Height - 1);
            }

            float iconSize = Theme.Sf(this, 24f);
            float padX = Theme.Sf(this, 16f);
            var iconRect = new RectangleF(padX, (Height - iconSize) / 2f, iconSize, iconSize);
            using (var iconPath = GraphicsExtensions.CreateRoundedRect(iconRect, Theme.Sf(this, 7f)))
            using (var iconGrad = new LinearGradientBrush(iconRect, p.AppIconStart, p.AppIconEnd, LinearGradientMode.ForwardDiagonal))
            {
                g.FillPath(iconGrad, iconPath);
            }
            float inset = Theme.Sf(this, 4.5f);
            GraphicsExtensions.DrawSunGlyph(g, RectangleF.Inflate(iconRect, -inset, -inset), p.AccentText, Theme.Sf(this, 1.7f), filledCenter: false);

            using (var titleFont = Theme.Bold(10f))
            using (var titleBrush = new SolidBrush(p.TextPrimary))
            {
                var tSz = g.MeasureString("AutoCamBrightness", titleFont);
                g.DrawString("AutoCamBrightness", titleFont, titleBrush, new PointF(iconRect.Right + Theme.Sf(this, 10f), (Height - tSz.Height) / 2f));
            }

            using var btnFont = Theme.Font(8.75f, FontStyle.Bold);
            var lblSz = g.MeasureString(_toggleLabel, btnFont);
            float glyphS = Theme.Sf(this, 14f);
            float btnPadL = Theme.Sf(this, 10f);
            float gap = Theme.Sf(this, 6f);
            float btnW = lblSz.Width + btnPadL * 2f + glyphS + gap;
            float btnH = Theme.Sf(this, 28f);
            _toggleRect = new RectangleF(Width - padX - btnW, (Height - btnH) / 2f, btnW, btnH);

            using (var btnBg = new SolidBrush(p.CardBg))
            {
                g.FillRoundedRect(btnBg, _toggleRect, btnH / 2f);
            }
            using (var btnBorder = new Pen(_hoverToggle ? p.Accent : p.Separator, 1f))
            {
                g.DrawRoundedRect(btnBorder, _toggleRect, btnH / 2f);
            }

            var glyphBox = new RectangleF(_toggleRect.X + btnPadL, _toggleRect.Y + (btnH - glyphS) / 2f, glyphS, glyphS);
            if (p.IsDark)
            {
                GraphicsExtensions.DrawSunGlyph(g, glyphBox, p.TextPrimary, Theme.Sf(this, 1.6f), filledCenter: false);
            }
            else
            {
                GraphicsExtensions.DrawMoonGlyph(g, glyphBox, p.TextPrimary, Theme.Sf(this, 1.6f));
            }

            using var btnBrush = new SolidBrush(p.TextPrimary);
            g.DrawString(_toggleLabel, btnFont, btnBrush, new PointF(glyphBox.Right + gap, _toggleRect.Y + (_toggleRect.Height - lblSz.Height) / 2f));
        }
    }

    private sealed class PaneHeaderBar : Control
    {
        private string _title = "";
        private string _badgeText = "";

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Title
        {
            get => _title;
            set { _title = value; Invalidate(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string BadgeText
        {
            get => _badgeText;
            set { _badgeText = value; Invalidate(); }
        }

        public PaneHeaderBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = Theme.Current;

            using (var bg = new SolidBrush(p.HeaderBg))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            using (var sep = new Pen(p.Separator, 1f))
            {
                g.DrawLine(sep, 0, Height - 1, Width, Height - 1);
            }

            float padX = Theme.Sf(this, 24f);
            using (var titleFont = Theme.Bold(14.5f))
            using (var titleBrush = new SolidBrush(p.TextPrimary))
            {
                var tSz = g.MeasureString(_title, titleFont);
                g.DrawString(_title, titleFont, titleBrush, new PointF(padX, (Height - tSz.Height) / 2f));
            }

            if (!string.IsNullOrEmpty(_badgeText))
            {
                using var badgeFont = Theme.Font(8.75f, FontStyle.Bold);
                var bSz = g.MeasureString(_badgeText, badgeFont);
                float padBadge = Theme.Sf(this, 10f);
                float bw = bSz.Width + padBadge * 2f;
                float bh = Theme.Sf(this, 26f);
                var badgeRect = new RectangleF(Width - padX - bw, (Height - bh) / 2f, bw, bh);

                using (var bgBrush = new SolidBrush(p.CardBg))
                {
                    g.FillRoundedRect(bgBrush, badgeRect, bh / 2f);
                }
                using (var borderPen = new Pen(p.CardBorder, 1f))
                {
                    g.DrawRoundedRect(borderPen, badgeRect, bh / 2f);
                }
                using var fgBrush = new SolidBrush(p.TextSecondary);
                g.DrawString(_badgeText, badgeFont, fgBrush, new PointF(badgeRect.X + padBadge, badgeRect.Y + (bh - bSz.Height) / 2f));
            }
        }
    }
}

internal static partial class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool AllowSetForegroundWindow(int dwProcessId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool IsIconic(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
