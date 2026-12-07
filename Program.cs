using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace AutoCamBrightness;

/// <summary>Small persisted runtime state (cooldown + manual override tracking).</summary>
internal sealed class RunState
{
    public const long PendingLearnMaxAgeMs = 24L * 60 * 60 * 1000;
    public const long MeasurementFreshMaxAgeMs = 15L * 60 * 1000;

    public long LastRunUnixMs { get; set; }
    public int LastAppliedBrightness { get; set; } = -1;
    public long ManualOverrideUntilUnixMs { get; set; }
    public double LastMeasuredEffectiveY { get; set; } = -1;
    public double LastMeasuredLux { get; set; } = -1;
    public long LastMeasuredUnixMs { get; set; }
    public int PendingLearnBrightness { get; set; } = -1;
    public double PendingLearnEffectiveY { get; set; } = -1;
    public double PendingLearnLux { get; set; } = -1;
    public long PendingLearnUnixMs { get; set; }
    public long PendingLearnMeasuredUnixMs { get; set; }

    public bool HasFreshLastMeasurement(long nowMs)
    {
        if (LastMeasuredEffectiveY < 0 || LastMeasuredLux < 0 || LastMeasuredUnixMs <= 0) return false;
        long ageMs = nowMs - LastMeasuredUnixMs;
        return ageMs >= 0 && ageMs <= MeasurementFreshMaxAgeMs;
    }

    public bool HasValidPendingLearn(long nowMs)
    {
        if (PendingLearnBrightness is < 0 or > 100) return false;
        if (PendingLearnEffectiveY < 0 || PendingLearnLux < 0 || PendingLearnUnixMs <= 0) return false;
        long ageMs = nowMs - PendingLearnUnixMs;
        return ageMs >= 0 && ageMs < PendingLearnMaxAgeMs;
    }

    public void ClearPendingLearn()
    {
        PendingLearnBrightness = -1;
        PendingLearnEffectiveY = -1;
        PendingLearnLux = -1;
        PendingLearnUnixMs = 0;
        PendingLearnMeasuredUnixMs = 0;
    }

    public static void ClearPendingLearnOnDisk()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var state = Load();
            if (state.PendingLearnBrightness >= 0 ||
                state.PendingLearnEffectiveY >= 0 ||
                state.PendingLearnLux >= 0 ||
                state.PendingLearnUnixMs != 0 ||
                state.PendingLearnMeasuredUnixMs != 0)
            {
                state.ClearPendingLearn();
                state.Save();
            }
        }
        catch
        {
            // Ignore state migration errors so startup never crashes
        }
    }

    private static string FilePath => Path.Combine(AppConfig.DataDirectory, "state.json");

    public static RunState Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<RunState>(File.ReadAllText(FilePath)) ?? new RunState();
            }
        }
        catch
        {
            // Corrupt state is harmless; start fresh
        }
        return new RunState();
    }

    public void Save()
    {
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(this), AtomicFile.Utf8NoBom);
        }
        catch
        {
            // Ignore write errors
        }
    }
}

internal static class Program
{
    private const int ATTACH_PARENT_PROCESS = -1;
    private const int ManualChangeTolerance = 3;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    internal static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [STAThread]
    private static int Main(string[] args)
    {
        bool Has(string flag) => args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

        if (Has("--selftest-bounds"))
        {
            AttachParentConsoleIfNeeded();
            return RunSelftestBounds();
        }

        var config = AppConfig.LoadOrCreate();

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase))
            {
                I18n.ApplyLanguageSetting(args[i + 1]);
                break;
            }
        }

        if (Has("--camera-in-use"))
        {
            AttachParentConsoleIfNeeded();
            return RunCameraInUseCheck(config);
        }

        if (Has("--help") || Has("-h") || Has("/?"))
        {
            AttachParentConsoleIfNeeded();
            PrintHelp();
            return 0;
        }

        if (Has("--install-task"))
        {
            AttachParentConsoleIfNeeded();
            return InstallTasks(config);
        }

        if (Has("--uninstall-task"))
        {
            AttachParentConsoleIfNeeded();
            return UninstallTasks();
        }

        if (args.Length == 0 || Has("--gui") || Has("--panel") || Has("--tray"))
        {
            // One GUI at a time: a second launch (e.g. Start menu while the app sits next to the clock)
            // brings the running window back instead of opening another one.
            using var guiMutex = new Mutex(initiallyOwned: true, "Local\\AutoCamBrightness_Gui", out bool isFirstGui);
            bool startInTray = Has("--tray");
            if (!isFirstGui)
            {
                // Windows sign-in start (--tray) must not pop up an already running window
                if (startInTray) return 0;
                try
                {
                    NativeMethods.AllowSetForegroundWindow(-1); // ASFW_ANY
                    using var showSignal = EventWaitHandle.OpenExisting(GuiForm.ShowSignalName);
                    showSignal.Set();
                }
                catch
                {
                    // Running instance is starting up or closing; nothing else to do
                }
                return 0;
            }

            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            System.Windows.Forms.Application.Run(new GuiForm(config, startHidden: startInTray));
            return 0;
        }

        bool isPeriodic = Has("--periodic");
        bool isAuto = isPeriodic || Has("--auto");
        bool isDryRun = Has("--dry-run");
        bool isVerbose = isDryRun || Has("--test") || Has("--verbose") || Has("-v");

        string triggerReason = isPeriodic ? "periodic" : isAuto ? "auto" : Has("--now") ? "hotkey-now" : "manual";
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--reason", StringComparison.OrdinalIgnoreCase))
            {
                triggerReason = args[i + 1];
                break;
            }
        }

        if (isVerbose)
        {
            AttachParentConsoleIfNeeded();
        }

        using var mutex = new Mutex(initiallyOwned: true, "Local\\AutoCamBrightness_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            WriteVerbose(isVerbose, I18n.T(
                "Another AutoCamBrightness instance is already running; exiting.",
                "Başka bir AutoCamBrightness örneği şu anda çalışıyor, çıkılıyor."));
            return 0;
        }

        var state = RunState.Load();

        if (isAuto && config.CooldownSeconds > 0)
        {
            long elapsed = NowMs - state.LastRunUnixMs;
            if (elapsed >= 0 && elapsed < config.CooldownSeconds * 1000L)
            {
                Log(config, $"[SKIP] Cooldown ({config.CooldownSeconds}s) | Trigger={triggerReason}");
                return 0;
            }
        }

        if (isPeriodic && !PassesPeriodicGuards(config, state))
        {
            return 0;
        }

        // Logon / wake / manual triggers start fresh: clear any manual override pause
        if (!isPeriodic && !isDryRun && state.ManualOverrideUntilUnixMs != 0)
        {
            state.ManualOverrideUntilUnixMs = 0;
            state.Save();
        }

        if (isAuto && !isPeriodic && config.WakeDelayMs > 0)
        {
            Thread.Sleep(config.WakeDelayMs);
        }

        if (isAuto && CameraUsageDetector.IsCameraInUseByOtherApp(config))
        {
            string skipMsg = $"[SKIP] camera busy ({triggerReason}): {WebcamLightSensor.GetCameraBusyMessage()}";
            WriteVerbose(isVerbose, skipMsg);
            Log(config, skipMsg);
            return 0;
        }

        if (!WebcamLightSensor.TryMeasure(config, out var measurement, out string? camError, out bool cameraBusy) || measurement is null)
        {
            if (cameraBusy)
            {
                string skipMsg = $"[SKIP] camera busy ({triggerReason}): {camError}";
                WriteVerbose(isVerbose, skipMsg);
                Log(config, skipMsg);
                return 0;
            }

            string msg = I18n.T(
                $"[ERR] Webcam measurement failed ({triggerReason}): {camError}",
                $"[ERR] Webcam ölçümü başarısız ({triggerReason}): {camError}");
            WriteVerbose(isVerbose, msg);
            Log(config, msg);
            return 2;
        }

        int targetBrightness = config.EvaluateTargetBrightness(measurement);
        bool gotCurrent = BrightnessController.TryGetBrightness(out int currentBrightness, out string? getErr);

        string bracketStr = FormatBracketSteps(measurement.ExtendedExposureSteps, measurement.BracketSkipped);
        string effDetailEn = measurement.UnclampedEffectiveY > 255.05
            ? $"{measurement.EffectiveY:F1} (unclamped {measurement.UnclampedEffectiveY:F1}, 0..255)"
            : $"{measurement.EffectiveY:F1} (0..255)";
        string effDetailTr = measurement.UnclampedEffectiveY > 255.05
            ? $"{measurement.EffectiveY:F1} (kısıtsız {measurement.UnclampedEffectiveY:F1}, 0..255)"
            : $"{measurement.EffectiveY:F1} (0..255)";

        WriteVerbose(isVerbose, I18n.T(
            $"Camera            : {measurement.CameraName} ({measurement.Width}x{measurement.Height})",
            $"Kamera            : {measurement.CameraName} ({measurement.Width}x{measurement.Height})"));
        WriteVerbose(isVerbose, I18n.T(
            $"Exposure Mode     : {(measurement.UsedManualExposure ? $"Fixed Manual ({measurement.ExposureValue}, Bracket={bracketStr})" : $"Auto AE ({measurement.ExposureValue?.ToString() ?? "N/A"})")}",
            $"Pozlama Modu      : {(measurement.UsedManualExposure ? $"Sabit Manuel ({measurement.ExposureValue}, Adım={bracketStr})" : $"Otomatik AE ({measurement.ExposureValue?.ToString() ?? "N/A"})")}"));
        WriteVerbose(isVerbose, I18n.T(
            $"Raw Luminance Y   : Raw={measurement.RawUnnormalizedY:F1} | Avg={measurement.RawMeanY:F1} | Base={measurement.BaseEffectiveY:F1} | Periphery={measurement.PeripheryMeanY:F1} | Center={measurement.CenterMeanY:F1} | Effective={effDetailEn}",
            $"Ham Parlaklık Y   : Ham={measurement.RawUnnormalizedY:F1} | Ort={measurement.RawMeanY:F1} | Temel={measurement.BaseEffectiveY:F1} | Çevre={measurement.PeripheryMeanY:F1} | Merkez={measurement.CenterMeanY:F1} | Efektif={effDetailTr}"));
        string lightSrcFlag = measurement.LightSourceInView ? " | isik-kaynagi=1" : "";
        WriteVerbose(isVerbose, I18n.T(
            $"Noise / Quality   : Noise={measurement.TemporalNoise:F2} | DarkPixels={measurement.DarkPixelRatio:P0} | Clipped={measurement.ClippedFraction * 100.0:F1}% | Spread={measurement.FrameSpread * 100.0:F1}%{lightSrcFlag}",
            $"Gürültü / Kalite  : Noise={measurement.TemporalNoise:F2} | KoyuPiksel={measurement.DarkPixelRatio:P0} | Kırpılan=%{measurement.ClippedFraction * 100.0:F1} | Yayılım=%{measurement.FrameSpread * 100.0:F1}{lightSrcFlag}"));
        WriteVerbose(isVerbose, I18n.T(
            $"Estimated Light   : ~{measurement.EstimatedLux:F1} Lux  ({measurement.ElapsedMs} ms)",
            $"Tahmini Işık      : ~{measurement.EstimatedLux:F1} Lux  ({measurement.ElapsedMs} ms)"));
        WriteVerbose(isVerbose, I18n.T(
            $"Current Brightness: {(gotCurrent ? $"{currentBrightness}%" : $"Unavailable ({getErr})")}",
            $"Mevcut Parlaklık  : {(gotCurrent ? $"%{currentBrightness}" : $"Okunamadı ({getErr})")}"));
        WriteVerbose(isVerbose, I18n.T(
            $"Target Brightness : {targetBrightness}%",
            $"Hedef Parlaklık   : %{targetBrightness}"));

        if (isDryRun)
        {
            WriteVerbose(isVerbose, I18n.T(
                "[DRY-RUN] Screen brightness was not modified.",
                "[DRY-RUN] Ekran parlaklığı değiştirilmedi."));
            return 0;
        }

        int effectiveThreshold = isPeriodic
            ? Math.Max(config.MinChangeThreshold, config.PeriodicMinChangePercent)
            : config.MinChangeThreshold;

        if (gotCurrent && Math.Abs(targetBrightness - currentBrightness) < effectiveThreshold)
        {
            RecordApplied(state, currentBrightness, measurement);
            WriteVerbose(isVerbose, I18n.T(
                $"Brightness difference is below threshold ({currentBrightness}% -> {targetBrightness}%, threshold {effectiveThreshold}%), unchanged.",
                $"Parlaklık farkı eşik değerinden küçük (%{currentBrightness} -> %{targetBrightness}, eşik %{effectiveThreshold}), değiştirilmedi."));
            Log(config, $"[OK-NOCHANGE] Trigger={triggerReason} | {FormatMeasurementLogFields(measurement)} | Current={currentBrightness}% (Target={targetBrightness}%, Threshold={effectiveThreshold}%) | Elapsed={measurement.ElapsedMs}ms");
            return 0;
        }

        if (!BrightnessController.TrySetBrightness(
                targetBrightness,
                gotCurrent ? currentBrightness : null,
                config.SmoothTransition,
                out string? setErr,
                config.TransitionMs))
        {
            string errMsg = $"[ERR] SetBrightness failed ({triggerReason}): {setErr} | Target={targetBrightness}%";
            WriteVerbose(isVerbose, errMsg);
            Log(config, errMsg);
            return 3;
        }

        int appliedBrightness = BrightnessController.TryGetBrightness(out int readBack, out _)
            ? readBack
            : targetBrightness;
        RecordApplied(state, appliedBrightness, measurement);
        string fromStr = gotCurrent ? $"{currentBrightness}%" : "?";
        WriteVerbose(isVerbose, I18n.T(
            $"Success: Screen brightness adjusted {fromStr} -> {targetBrightness}%.",
            $"Başarılı: Ekran parlaklığı {fromStr} -> %{targetBrightness} olarak ayarlandı."));
        Log(config, $"[OK] Trigger={triggerReason} | Camera='{measurement.CameraName}' | {FormatMeasurementLogFields(measurement)} | Brightness: {fromStr} -> {targetBrightness}% | Elapsed={measurement.ElapsedMs}ms");
        return 0;
    }

    /// <summary>
    /// Periodic runs are skipped when the session is locked, the user is idle,
    /// or the user has manually changed brightness since our last adjustment.
    /// </summary>
    private static bool PassesPeriodicGuards(AppConfig config, RunState state)
    {
        if (IsSessionLocked())
        {
            Log(config, "[SKIP] Periodic: session locked");
            return false;
        }

        if (CameraUsageDetector.IsCameraInUseByOtherApp(config))
        {
            Log(config, "[SKIP] Periodic: camera in use by another app");
            return false;
        }

        if (config.PeriodicSkipWhenIdleMinutes > 0)
        {
            double idleMin = GetIdleTime().TotalMinutes;
            if (idleMin >= config.PeriodicSkipWhenIdleMinutes)
            {
                Log(config, $"[SKIP] Periodic: user idle {idleMin:F0} min");
                return false;
            }
        }

        if (!config.RespectManualOverride)
        {
            return true;
        }

        if (state.ManualOverrideUntilUnixMs > NowMs)
        {
            Log(config, "[SKIP] Periodic: manual brightness override pause active");
            return false;
        }

        if (state.LastAppliedBrightness >= 0 &&
            BrightnessController.TryGetBrightness(out int cur, out _) &&
            Math.Abs(cur - state.LastAppliedBrightness) > ManualChangeTolerance)
        {
            long nowMs = NowMs;
            state.ManualOverrideUntilUnixMs = nowMs + config.ManualOverridePauseMinutes * 60_000L;
            state.LastAppliedBrightness = cur;
            if (state.HasFreshLastMeasurement(nowMs))
            {
                state.PendingLearnBrightness = Math.Clamp(cur, 0, 100);
                state.PendingLearnEffectiveY = state.LastMeasuredEffectiveY;
                state.PendingLearnLux = state.LastMeasuredLux;
                state.PendingLearnUnixMs = nowMs;
                state.PendingLearnMeasuredUnixMs = state.LastMeasuredUnixMs;
            }
            state.Save();
            Log(config, $"[SKIP] Periodic: manual change detected ({cur}%), pausing {config.ManualOverridePauseMinutes} min");
            return false;
        }

        return true;
    }

    private static bool IsSessionLocked()
    {
        IntPtr h = OpenInputDesktop(0, false, 0x0100 /* DESKTOP_SWITCHDESKTOP */);
        if (h == IntPtr.Zero)
        {
            return true;
        }
        CloseDesktop(h);
        return false;
    }

    private static TimeSpan GetIdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info))
        {
            return TimeSpan.Zero;
        }
        uint idleMs = unchecked((uint)Environment.TickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(idleMs);
    }

    private static void RecordApplied(RunState state, int brightness, LightMeasurement? measurement = null)
    {
        long nowMs = NowMs;
        state.LastRunUnixMs = nowMs;
        state.LastAppliedBrightness = brightness;
        if (measurement is not null)
        {
            state.LastMeasuredEffectiveY = measurement.EffectiveY;
            state.LastMeasuredLux = measurement.EstimatedLux;
            state.LastMeasuredUnixMs = nowMs;
        }
        state.Save();
    }

    /// <summary>Called by the GUI after it applies an automatic adjustment.</summary>
    internal static void RecordAppliedBrightness(int brightness, LightMeasurement? measurement = null)
    {
        var state = RunState.Load();
        state.ManualOverrideUntilUnixMs = 0;
        RecordApplied(state, brightness, measurement);
    }

    private static int InstallTasks(AppConfig config)
    {
        bool ok = TaskSchedulerHelper.InstallMainTask(out string? err);
        Console.WriteLine(ok
            ? I18n.T($"Startup/wake task registered: {TaskSchedulerHelper.MainTaskName}", $"Açılış/uyanış görevi tanımlandı: {TaskSchedulerHelper.MainTaskName}")
            : I18n.T($"Failed to register startup/wake task: {err}", $"Açılış/uyanış görevi tanımlanamadı: {err}"));

        bool ok2 = TaskSchedulerHelper.ApplyPeriodicTask(config, out string? err2);
        if (config.PeriodicEnabled)
        {
            Console.WriteLine(ok2
                ? I18n.T($"Periodic task registered: every {config.PeriodicIntervalMinutes} min", $"Periyodik görev tanımlandı: her {config.PeriodicIntervalMinutes} dakikada bir")
                : I18n.T($"Failed to register periodic task: {err2}", $"Periyodik görev tanımlanamadı: {err2}"));
        }
        Console.WriteLine(I18n.T($"Executable: {Environment.ProcessPath}", $"Çalıştırılacak dosya: {Environment.ProcessPath}"));
        return ok && ok2 ? 0 : 1;
    }

    private static int UninstallTasks()
    {
        foreach (string name in new[] { TaskSchedulerHelper.MainTaskName, TaskSchedulerHelper.PeriodicTaskName })
        {
            if (TaskSchedulerHelper.TaskExists(name) && TaskSchedulerHelper.DeleteTask(name, out _))
            {
                Console.WriteLine(I18n.T($"Removed task: {name}", $"Görev kaldırıldı: {name}"));
            }
        }
        return 0;
    }

    private static int RunCameraInUseCheck(AppConfig config)
    {
        var diag = CameraUsageDetector.InspectCameraUsage(config);
        Console.WriteLine($"CameraInUse     : {diag.IsInUse}");
        Console.WriteLine($"MonitorResult   : {diag.MonitorResult}{(string.IsNullOrWhiteSpace(diag.MonitorNote) ? "" : $" ({diag.MonitorNote})")}");
        Console.WriteLine($"RegistryResult  : {diag.RegistryInUse}");
        Console.WriteLine($"SelectedCamera  : {diag.SelectedCameraName ?? "(none)"}");
        if (!string.IsNullOrWhiteSpace(diag.SelectedCameraSymbolicLink))
        {
            Console.WriteLine($"SymbolicLink    : {diag.SelectedCameraSymbolicLink}");
        }

        string perCallback = diag.Callbacks.Count == 0
            ? "(none)"
            : string.Join(", ", diag.Callbacks.Select(c =>
                c.HResult < 0 ? $"#{c.CallbackIndex}:err(0x{c.HResult:X8})" : $"#{c.CallbackIndex}:{c.ReportCount}"));
        Console.WriteLine($"Callbacks       : {diag.Callbacks.Count} [{perCallback}]");

        if (diag.Reports.Count == 0)
        {
            Console.WriteLine("DeviceReports   : (none)");
        }
        else
        {
            Console.WriteLine($"DeviceReports   : {diag.Reports.Count}");
            foreach (var r in diag.Reports)
            {
                string matchTag = r.MatchesSelectedCamera ? "selected" : "other-camera";
                Console.WriteLine($"  - [cb#{r.CallbackIndex}] Name=\"{r.FriendlyName}\" Link=\"{r.SymbolicLink}\" [{matchTag}] Procs={r.Processes.Count}");
                foreach (var p in r.Processes)
                {
                    Console.WriteLine($"      PID={p.ProcessId} Exe={p.ProcessName} Streaming={p.IsStreaming} Mode={p.StreamingMode}");
                }
            }
        }

        if (diag.StreamingProcesses.Count == 0)
        {
            Console.WriteLine("StreamingProcs  : (none)");
        }
        else
        {
            Console.WriteLine($"StreamingProcs  : {diag.StreamingProcesses.Count}");
            foreach (var p in diag.StreamingProcesses)
            {
                string matchTag = p.MatchesSelectedCamera ? "selected" : "other-camera";
                Console.WriteLine($"  - PID={p.ProcessId} Exe={p.ProcessName} Camera=\"{p.CameraFriendlyName}\" Link=\"{p.CameraSymbolicLink}\" [{matchTag}] Streaming=True Mode={p.StreamingMode}");
            }
        }

        return 0;
    }

    private static int RunSelftestBounds()
    {
        var cfg = new AppConfig();
        cfg.ApplyBrightnessBounds(0, 100);
        int y0 = cfg.EvaluateDirectSensorY(0);
        int y255 = cfg.EvaluateDirectSensorY(255);
        int lux0 = cfg.EvaluateLux(0);
        int lux80 = cfg.EvaluateLux(80);
        bool boundsOk = y0 == 0 && y255 == 100 && lux0 == 0 && lux80 == 100;

        // Live zig-zag case: (0,0)(24.8,50)(69.3,100)(88.2,100), learn (40,43) -> (24.8,50) removed
        var monoSensorCfg = new AppConfig
        {
            Mode = CalibrationMode.DirectSensorY,
            MinBrightness = 0,
            MaxBrightness = 100,
            SensorCurve =
            [
                new(0.0, 0),
                new(24.8, 50),
                new(69.3, 100),
                new(88.2, 100)
            ]
        };
        monoSensorCfg.LearnCalibrationPoint(40.0, 60.0, 43);
        bool monoSensorOk = monoSensorCfg.SensorCurve.Count == 4 &&
            Math.Abs(monoSensorCfg.SensorCurve[0].SensorY - 0.0) < 0.05 && monoSensorCfg.SensorCurve[0].Brightness == 0 &&
            Math.Abs(monoSensorCfg.SensorCurve[1].SensorY - 40.0) < 0.05 && monoSensorCfg.SensorCurve[1].Brightness == 43 &&
            Math.Abs(monoSensorCfg.SensorCurve[2].SensorY - 69.3) < 0.05 && monoSensorCfg.SensorCurve[2].Brightness == 100 &&
            Math.Abs(monoSensorCfg.SensorCurve[3].SensorY - 88.2) < 0.05 && monoSensorCfg.SensorCurve[3].Brightness == 100;

        // Same monotonic rule in LuxCurve mode + anchor clamping checks
        var monoLuxCfg = new AppConfig
        {
            Mode = CalibrationMode.EstimatedLux,
            MinBrightness = 0,
            MaxBrightness = 100,
            LuxBrightnessCurve =
            [
                new(0.0, 0),
                new(24.8, 50),
                new(69.3, 100),
                new(88.2, 100)
            ]
        };
        monoLuxCfg.LearnCalibrationPoint(0.0, 40.0, 43);
        bool monoLuxOk = monoLuxCfg.LuxBrightnessCurve.Count == 4 &&
            Math.Abs(monoLuxCfg.LuxBrightnessCurve[0].Lux - 0.0) < 0.05 && monoLuxCfg.LuxBrightnessCurve[0].Brightness == 0 &&
            Math.Abs(monoLuxCfg.LuxBrightnessCurve[1].Lux - 40.0) < 0.05 && monoLuxCfg.LuxBrightnessCurve[1].Brightness == 43 &&
            Math.Abs(monoLuxCfg.LuxBrightnessCurve[2].Lux - 69.3) < 0.05 && monoLuxCfg.LuxBrightnessCurve[2].Brightness == 100 &&
            Math.Abs(monoLuxCfg.LuxBrightnessCurve[3].Lux - 88.2) < 0.05 && monoLuxCfg.LuxBrightnessCurve[3].Brightness == 100;

        var anchorCfg = new AppConfig
        {
            Mode = CalibrationMode.DirectSensorY,
            MinBrightness = 20,
            MaxBrightness = 80,
            SensorCurve = [new(0.0, 20), new(50.0, 80)]
        };
        anchorCfg.LearnCalibrationPoint(25.0, 20.0, 10);
        bool firstAnchorOk = anchorCfg.SensorCurve.Count == 3 &&
            anchorCfg.SensorCurve[0].Brightness == 10 &&
            anchorCfg.SensorCurve[1].Brightness == 10 &&
            anchorCfg.SensorCurve[2].Brightness == 80;
        anchorCfg.LearnCalibrationPoint(35.0, 50.0, 90);
        bool lastAnchorOk = anchorCfg.SensorCurve.Count == 4 &&
            anchorCfg.SensorCurve[0].Brightness == 10 &&
            anchorCfg.SensorCurve[2].Brightness == 90 &&
            anchorCfg.SensorCurve[3].Brightness == 90;

        bool lightSrcTestOk = RunSyntheticLightSourceSelftest(out double darkEffY, out double uniformEffY);
        bool migrationTestOk = RunMigrationSelftest();

        bool ok = boundsOk && monoSensorOk && monoLuxOk && firstAnchorOk && lastAnchorOk && lightSrcTestOk && migrationTestOk;
        Console.WriteLine(ok
            ? $"OK (y0={y0}, y255={y255}, lux0={lux0}, lux80={lux80}, monoSensor={monoSensorCfg.SensorCurve.Count}, monoLux={monoLuxCfg.LuxBrightnessCurve.Count}, anchors=ok, lightSrcDarkY={darkEffY:F2}, uniformY={uniformEffY:F2}, migration=ok)"
            : $"FAIL (bounds={boundsOk}, monoSensor={monoSensorOk}, monoLux={monoLuxOk}, firstAnchor={firstAnchorOk}, lastAnchor={lastAnchorOk}, lightSrc={lightSrcTestOk}[dark={darkEffY:F2},uni={uniformEffY:F2}], migration={migrationTestOk})");
        return ok ? 0 : 1;
    }

    private static bool RunSyntheticLightSourceSelftest(out double darkEffY, out double uniformEffY)
    {
        const int w = 320;
        const int h = 240;
        int xLeft = (int)(w * 0.22);
        int xRight = (int)(w * 0.78);
        int yUpper = (int)(h * 0.35);

        byte[] darkWithLamp = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool isCenter = y >= yUpper && x >= xLeft && x <= xRight;
                byte lum = isCenter ? (byte)5 : (byte)2;
                int dx = Math.Abs(x - 45);
                int dy = Math.Abs(y - 36);
                if (dx <= 12 && dy <= 12)
                {
                    lum = 255; // small clipped lamp core (~0.95%)
                }
                else if (dx <= 27 && dy <= 27)
                {
                    lum = 140; // brighter flare halo around lamp
                }

                int off = (y * w + x) * 4;
                darkWithLamp[off] = lum;
                darkWithLamp[off + 1] = lum;
                darkWithLamp[off + 2] = lum;
                darkWithLamp[off + 3] = 255;
            }
        }

        darkEffY = WebcamLightSensor.EvaluateSyntheticRgb32FrameEffectiveY(
            darkWithLamp,
            w,
            h,
            75,
            out bool darkLightSrc,
            out double darkPeripheryY,
            out double darkCenterY,
            out double darkClipped);

        byte[] uniformFrame = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            int off = i * 4;
            uniformFrame[off] = 70;
            uniformFrame[off + 1] = 70;
            uniformFrame[off + 2] = 70;
            uniformFrame[off + 3] = 255;
        }

        uniformEffY = WebcamLightSensor.EvaluateSyntheticRgb32FrameEffectiveY(
            uniformFrame,
            w,
            h,
            75,
            out bool uniformLightSrc,
            out _,
            out _,
            out _);

        return darkLightSrc &&
            darkCenterY < 10.0 &&
            darkClipped is >= 0.003 and <= 0.02 &&
            darkPeripheryY < 5.0 &&
            darkEffY < 5.0 &&
            !uniformLightSrc &&
            Math.Abs(uniformEffY - 70.0) < 0.01;
    }

    private static bool RunMigrationSelftest()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"acb-mig-test-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string cfgPath = Path.Combine(tempDir, "config.json");
            string backupPath = Path.Combine(tempDir, "config.olcek1-yedek.json");
            const string oldJson = """
                {
                  "Language": "en",
                  "ThemePreference": "dark",
                  "FixedExposureLog2Sec": -5,
                  "LowLightExtensionEnabled": false,
                  "MinBrightness": 15,
                  "MaxBrightness": 85,
                  "Sensitivity": 4,
                  "SensorCurve": [
                    { "SensorY": 0.0, "Brightness": 15, "Note": "Old" },
                    { "SensorY": 46.5, "Brightness": 70, "Note": "Old" }
                  ]
                }
                """;
            File.WriteAllText(cfgPath, oldJson, Encoding.UTF8);

            var loaded = JsonSerializer.Deserialize<AppConfig>(oldJson);
            if (loaded is null) return false;

            bool pendingCleared = false;
            bool migrated = loaded.TryMigrateFromOldScale(oldJson, cfgPath, tempDir, () => pendingCleared = true);
            if (!migrated || !pendingCleared || !File.Exists(backupPath)) return false;

            // Ensure existing backup is not overwritten if migration helper runs again
            File.WriteAllText(backupPath, "sentinel", Encoding.UTF8);
            loaded.MeasurementScaleVersion = 1;
            loaded.TryMigrateFromOldScale("{\"MeasurementScaleVersion\":1}", cfgPath, tempDir, null);
            bool backupPreserved = File.ReadAllText(backupPath) == "sentinel";

            string migratedJson = File.ReadAllText(cfgPath);
            var reloaded = JsonSerializer.Deserialize<AppConfig>(migratedJson);
            if (reloaded is null) return false;

            // Version 2 -> 3: only an uncalibrated (legacy) lux fit is replaced; curve and exposure stay as they are
            const string v2Legacy = """
                { "MeasurementScaleVersion": 2, "FixedExposureLog2Sec": -4, "LuxCalibrationScaleK": 15.427, "LuxCalibrationGamma": 0.2936,
                  "SensorCurve": [ { "SensorY": 0.0, "Brightness": 5 }, { "SensorY": 33.0, "Brightness": 55 }, { "SensorY": 150.0, "Brightness": 100 } ] }
                """;
            var v2a = JsonSerializer.Deserialize<AppConfig>(v2Legacy);
            if (v2a is null || !v2a.TryMigrateFromOldScale(v2Legacy, Path.Combine(tempDir, "v2a.json"), tempDir, null)) return false;
            bool v2LegacyOk =
                Math.Abs(v2a.LuxCalibrationScaleK - AppConfig.DefaultLuxScaleK) < 0.0001 &&
                Math.Abs(v2a.LuxCalibrationGamma - AppConfig.DefaultLuxGamma) < 0.0001 &&
                v2a.FixedExposureLog2Sec == -4 &&
                v2a.SensorCurve.Any(pt => Math.Abs(pt.SensorY - 33.0) < 0.01 && pt.Brightness == 55);

            const string v2Custom = """
                { "MeasurementScaleVersion": 2, "LuxCalibrationScaleK": 7.5, "LuxCalibrationGamma": 0.6 }
                """;
            var v2b = JsonSerializer.Deserialize<AppConfig>(v2Custom);
            if (v2b is null || !v2b.TryMigrateFromOldScale(v2Custom, Path.Combine(tempDir, "v2b.json"), tempDir, null)) return false;
            bool v2CustomKept =
                Math.Abs(v2b.LuxCalibrationScaleK - 7.5) < 0.0001 &&
                Math.Abs(v2b.LuxCalibrationGamma - 0.6) < 0.0001 &&
                v2b.MeasurementScaleVersion == AppConfig.CurrentMeasurementScaleVersion;

            return backupPreserved && v2LegacyOk && v2CustomKept &&
                Math.Abs(reloaded.LuxCalibrationScaleK - AppConfig.DefaultLuxScaleK) < 0.0001 &&
                reloaded.MeasurementScaleVersion == AppConfig.CurrentMeasurementScaleVersion &&
                reloaded.FixedExposureLog2Sec == -3 &&
                reloaded.LowLightExtensionEnabled &&
                reloaded.MinBrightness == 15 &&
                reloaded.MaxBrightness == 85 &&
                reloaded.ThemePreference == "dark" &&
                reloaded.Language == "en" &&
                reloaded.Sensitivity == 4 &&
                reloaded.SensorCurve.Count == 4 &&
                Math.Abs(reloaded.SensorCurve[0].SensorY - 0.0) < 0.01 && reloaded.SensorCurve[0].Brightness == 15 &&
                Math.Abs(reloaded.SensorCurve[1].SensorY - 20.0) < 0.01 && reloaded.SensorCurve[1].Brightness == 40 &&
                Math.Abs(reloaded.SensorCurve[2].SensorY - 70.0) < 0.01 && reloaded.SensorCurve[2].Brightness == 70 &&
                Math.Abs(reloaded.SensorCurve[3].SensorY - 180.0) < 0.01 && reloaded.SensorCurve[3].Brightness == 85 &&
                AppConfig.DetectJsonScaleVersion(migratedJson) == AppConfig.CurrentMeasurementScaleVersion;
        }
        catch
        {
            return false;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch
            {
                // Ignore temp cleanup failures
            }
        }
    }

    private static void AttachParentConsoleIfNeeded()
    {
        try
        {
            if (!Console.IsOutputRedirected)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
            }
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Ignore console attach issues
        }
    }

    private static void PrintHelp()
    {
        if (I18n.IsTr)
        {
            Console.WriteLine("AutoCamBrightness — Dahili Webcam ile Otomatik Ekran Parlaklığı");
            Console.WriteLine("Kullanım:");
            Console.WriteLine("  AutoCamBrightness.exe                 Kontrol ve Kalibrasyon arayüzünü açar");
            Console.WriteLine("  AutoCamBrightness.exe --now           Penceresiz anlık ölçüm ve parlaklık ayarı");
            Console.WriteLine("  AutoCamBrightness.exe --tray          Pencere açmadan saatin yanında başlat");
            Console.WriteLine("  AutoCamBrightness.exe --auto          Açılış/uyanış modu (gecikme + cooldown)");
            Console.WriteLine("  AutoCamBrightness.exe --periodic      Periyodik mod (kilit/boşta/manuel ayar korumalı)");
            Console.WriteLine("  AutoCamBrightness.exe --test          Detaylı konsol çıktısıyla ölçüm ve ayar");
            Console.WriteLine("  AutoCamBrightness.exe --dry-run       Parlaklığı değiştirmeden sadece ölçüm");
            Console.WriteLine("  AutoCamBrightness.exe --install-task  Görev Zamanlayıcı görevlerini kurar/günceller");
            Console.WriteLine("  AutoCamBrightness.exe --uninstall-task Tüm görevleri kaldırır");
            Console.WriteLine("  AutoCamBrightness.exe --lang en       Dili geçici olarak seçer (en | tr | auto)");
        }
        else
        {
            Console.WriteLine("AutoCamBrightness — Webcam-Based Ambient Screen Brightness for Windows");
            Console.WriteLine("Usage:");
            Console.WriteLine("  AutoCamBrightness.exe                 Open Control & Calibration GUI");
            Console.WriteLine("  AutoCamBrightness.exe --now           Silent one-shot measurement & adjustment");
            Console.WriteLine("  AutoCamBrightness.exe --tray          Start next to the clock without a window");
            Console.WriteLine("  AutoCamBrightness.exe --auto          Startup/wake mode (wake delay + cooldown)");
            Console.WriteLine("  AutoCamBrightness.exe --periodic      Periodic mode (skips when locked/idle/manually overridden)");
            Console.WriteLine("  AutoCamBrightness.exe --test          Measure & adjust with verbose output");
            Console.WriteLine("  AutoCamBrightness.exe --dry-run       Measure only, do not change brightness");
            Console.WriteLine("  AutoCamBrightness.exe --install-task  Register/update Task Scheduler tasks");
            Console.WriteLine("  AutoCamBrightness.exe --uninstall-task Remove all scheduled tasks");
            Console.WriteLine("  AutoCamBrightness.exe --lang en       Override language (en | tr | auto)");
        }
    }

    private static string LogPath => AppConfig.LogPath;

    private static void WriteVerbose(bool enabled, string text)
    {
        if (!enabled) return;
        try
        {
            Console.WriteLine(text);
        }
        catch
        {
            // Ignore if no stdout attached
        }
    }

    internal static void WriteLogEntry(AppConfig config, string line) => Log(config, line);

    private static string FormatBracketSteps(int steps, bool skipped)
    {
        string s = steps > 0 ? $"+{steps}" : steps.ToString();
        return skipped ? $"{s} (bracket skipped)" : s;
    }

    internal static string FormatMeasurementLogFields(LightMeasurement m)
    {
        string expStr = m.UsedManualExposure
            ? (m.ExposureValue?.ToString() ?? "?")
            : $"AE({m.ExposureValue?.ToString() ?? "?"})";
        string bracketStr = FormatBracketSteps(m.ExtendedExposureSteps, m.BracketSkipped);
        string effStr = m.UnclampedEffectiveY > 255.05
            ? $"{m.EffectiveY:F1}({m.UnclampedEffectiveY:F1})"
            : $"{m.EffectiveY:F1}";
        string lightSrcFlag = m.LightSourceInView ? " | isik-kaynagi=1" : "";
        return $"Exp={expStr} | Bracket={bracketStr} | Clipped={m.ClippedFraction * 100.0:F1}%{lightSrcFlag} | RawY={m.RawUnnormalizedY:F1} | BaseY={m.BaseEffectiveY:F1} | EffectiveY={effStr} | Spread={m.FrameSpread * 100.0:F1}% (~{m.EstimatedLux:F1} Lux)";
    }

    private static void Log(AppConfig config, string line)
    {
        if (!config.EnableLogging) return;
        try
        {
            var fileInfo = new FileInfo(LogPath);
            if (fileInfo.Exists && fileInfo.Length > 65536)
            {
                string[] tail = File.ReadAllLines(LogPath).TakeLast(150).ToArray();
                File.WriteAllLines(LogPath, tail, Encoding.UTF8);
            }

            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}", Encoding.UTF8);
        }
        catch
        {
            // Ignore logging errors
        }
    }
}
