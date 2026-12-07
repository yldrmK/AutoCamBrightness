using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoCamBrightness;

public enum CalibrationMode
{
    DirectSensorY = 0,
    EstimatedLux = 1
}

public sealed class SensorCalibrationPoint
{
    public double SensorY { get; set; }
    public int Brightness { get; set; }
    public string Note { get; set; } = "";

    public SensorCalibrationPoint() { }
    public SensorCalibrationPoint(double sensorY, int brightness, string note = "")
    {
        SensorY = sensorY;
        Brightness = brightness;
        Note = note;
    }
}

public sealed class LuxCurvePoint
{
    public double Lux { get; set; }
    public int Brightness { get; set; }

    public LuxCurvePoint() { }
    public LuxCurvePoint(double lux, int brightness)
    {
        Lux = lux;
        Brightness = brightness;
    }
}

public sealed class AppConfig
{
    public const int CurrentMeasurementScaleVersion = 3;

    // Lux fit for the -3 exposure scale, measured 7 Dec 2026 with a phone lux meter (23 / 224 / 310 lux, about +-10%)
    public const double DefaultLuxScaleK = 5.136;
    public const double DefaultLuxGamma = 0.7727;
    private const double LegacyLuxScaleK = 15.427;
    private const double LegacyLuxGamma = 0.2936;

    // Schema version for sensor luminance scale (1 = legacy -5 exposure, 2 = -3 exposure scale, 3 = -3 scale + lux fit)
    public int MeasurementScaleVersion { get; set; } = CurrentMeasurementScaleVersion;
    // "auto" (detect OS display language), "en", or "tr"
    public string Language { get; set; } = "auto";
    // "auto" (follow Windows app mode), "light", or "dark"
    public string ThemePreference { get; set; } = "auto";
    public string CameraNameFilter { get; set; } = "";
    public CalibrationMode Mode { get; set; } = CalibrationMode.DirectSensorY;

    // Camera capture & stabilization settings
    public int WarmupFrames { get; set; } = 10;
    public int SampleFrames { get; set; } = 6;
    public bool WaitForStableExposure { get; set; } = true;
    public double StabilityThresholdY { get; set; } = 1.2;
    public bool UseFixedExposureIfSupported { get; set; } = true;
    public int FixedExposureLog2Sec { get; set; } = -3; // 2^-3 = 1/8 sec
    public bool LowLightExtensionEnabled { get; set; } = true;
    public bool LockBacklightAndWhiteBalance { get; set; } = true;
    public int PeripheryWeightPercent { get; set; } = 75; // % weight on upper/outer room area vs center

    // Lux estimation parameters (used for display & EstimatedLux mode)
    public double LuxCalibrationScaleK { get; set; } = DefaultLuxScaleK;
    public double LuxCalibrationGamma { get; set; } = DefaultLuxGamma;

    // Brightness limits & behavior
    public int MinBrightness { get; set; } = 10;
    public int MaxBrightness { get; set; } = 100;
    public int Sensitivity { get; set; } = 3; // 1..5 (Very low .. Very high)
    public int MinChangeThreshold { get; set; } = 2;
    public bool SmoothTransition { get; set; } = true;
    public int TransitionMs { get; set; } = 1200; // 0 = instant
    public int WakeDelayMs { get; set; } = 1200;
    public int CooldownSeconds { get; set; } = 12;
    public bool EnableLogging { get; set; } = true;
    public bool FirstRunPromptShown { get; set; } = false;

    // Periodic re-measurement (separate scheduled task, no background process)
    public bool PeriodicEnabled { get; set; } = false;
    public int PeriodicIntervalMinutes { get; set; } = 5;
    public int PeriodicMinChangePercent { get; set; } = 5;
    public bool PeriodicPauseOnBattery { get; set; } = false;
    public int PeriodicSkipWhenIdleMinutes { get; set; } = 10; // 0 = never skip
    public bool RespectManualOverride { get; set; } = true;
    public int ManualOverridePauseMinutes { get; set; } = 30;

    // Direct camera Y (0..255) -> Screen Brightness (%) calibration table
    public List<SensorCalibrationPoint> SensorCurve { get; set; } = CreateDefaultSensorCurve();

    public static List<SensorCalibrationPoint> CreateDefaultSensorCurve() =>
        CreateDefaultSensorCurve(10, 100);

    public static List<SensorCalibrationPoint> CreateDefaultSensorCurve(int minBrightness, int maxBrightness)
    {
        int minBr = Math.Clamp(minBrightness, 0, 100);
        int maxBr = Math.Clamp(maxBrightness, minBr, 100);
        return
        [
            new(0.0, minBr, I18n.T("Dark", "Karanlık")),
            new(20.0, Math.Clamp(40, minBr, maxBr), I18n.T("Desk lamp", "Masa lambası")),
            new(70.0, Math.Clamp(70, minBr, maxBr), I18n.T("Room light", "Oda ışığı")),
            new(180.0, maxBr, I18n.T("Bright", "Aydınlık"))
        ];
    }

    // Lux -> Screen Brightness (%) table (used when Mode == EstimatedLux)
    public List<LuxCurvePoint> LuxBrightnessCurve { get; set; } = CreateDefaultLuxCurve();

    public static List<LuxCurvePoint> CreateDefaultLuxCurve() =>
    [
        new(0, 10),
        new(44, 70),
        new(50, 70),
        new(80, 100)
    ];

    private static readonly double[] SensitivityFactors = [0.65, 0.8, 1.0, 1.25, 1.5];

    public double GetSensitivityFactor() => SensitivityFactors[Math.Clamp(Sensitivity, 1, 5) - 1];

    /// <summary>Restores default curves, Min/Max bounds, Sensitivity, and TransitionMs while preserving language, theme, and schedule.</summary>
    public void RestoreDefaultBrightnessSettings()
    {
        SensorCurve = CreateDefaultSensorCurve();
        LuxBrightnessCurve = CreateDefaultLuxCurve();
        MinBrightness = 10;
        MaxBrightness = 100;
        Sensitivity = 3;
        TransitionMs = 1200;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    // Folder of the running exe: legacy config location, migrated once into DataDirectory (LocalAppData).
    public static string AppDirectory =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    private static readonly string _dataDirectory = ResolveDataDirectory();
    public static string DataDirectory => _dataDirectory;

    public static string ConfigPath => Path.Combine(DataDirectory, "config.json");
    public static string LogPath => Path.Combine(DataDirectory, "last_runs.log");

    private static string ResolveDataDirectory()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                string dir = Path.Combine(localAppData, "AutoCamBrightness");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        catch
        {
            // Fall back to AppDirectory if data directory cannot be created
        }

        return AppDirectory;
    }

    private static void TryMigrateLegacyData()
    {
        if (string.Equals(DataDirectory, AppDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            string legacyConfig = Path.Combine(AppDirectory, "config.json");
            if (!File.Exists(ConfigPath) && File.Exists(legacyConfig))
            {
                File.Copy(legacyConfig, ConfigPath, overwrite: false);

                string legacyState = Path.Combine(AppDirectory, "state.json");
                string targetState = Path.Combine(DataDirectory, "state.json");
                if (File.Exists(legacyState) && !File.Exists(targetState))
                {
                    File.Copy(legacyState, targetState, overwrite: false);
                }
            }
        }
        catch
        {
            // Ignore migration errors so startup never crashes
        }
    }

    public static AppConfig LoadOrCreate()
    {
        TryMigrateLegacyData();

        if (File.Exists(ConfigPath))
        {
            bool isCorrupt = false;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    string json = File.ReadAllText(ConfigPath);
                    var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                    if (loaded is not null)
                    {
                        if (!loaded.TryMigrateFromOldScale(json, ConfigPath, DataDirectory, RunState.ClearPendingLearnOnDisk))
                        {
                            loaded.Validate();
                        }
                        return loaded;
                    }
                    isCorrupt = true;
                    break;
                }
                catch (JsonException)
                {
                    isCorrupt = true;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt < 3)
                    {
                        Thread.Sleep(100);
                        continue;
                    }
                    var fallback = new AppConfig();
                    fallback.Validate();
                    return fallback;
                }
            }

            if (isCorrupt)
            {
                try
                {
                    File.Copy(ConfigPath, ConfigPath + ".bak", overwrite: true);
                }
                catch
                {
                    // Ignore backup errors if folder is not writable
                }
            }
        }

        var def = new AppConfig();
        def.Validate();
        try
        {
            def.Save();
        }
        catch
        {
            // Ignore write errors so an unwritable folder never crashes startup
        }
        return def;
    }

    public void Save() => SaveTo(ConfigPath);

    internal void SaveTo(string configPath)
    {
        Validate();
        string json = JsonSerializer.Serialize(this, JsonOptions);
        AtomicFile.WriteAllText(configPath, json, AtomicFile.Utf8NoBom);
    }

    internal static int DetectJsonScaleVersion(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty(nameof(MeasurementScaleVersion), out JsonElement prop) &&
                prop.ValueKind == JsonValueKind.Number &&
                prop.TryGetInt32(out int version))
            {
                return version;
            }
        }
        catch
        {
            // Treat unreadable or missing version metadata as old scale
        }
        return 1;
    }

    internal bool TryMigrateFromOldScale(string rawJson, string configPath, string dataDirectory, Action? clearPendingLearn)
    {
        int detectedVersion = Math.Min(DetectJsonScaleVersion(rawJson), MeasurementScaleVersion);
        if (detectedVersion >= CurrentMeasurementScaleVersion)
        {
            return false;
        }

        // Version 1 (-5 exposure scale): curve and exposure must change. Version 2: only the lux fit may be stale.
        bool fullScaleMigration = detectedVersion < 2;

        if (fullScaleMigration)
        {
            try
            {
                string backupPath = Path.Combine(dataDirectory, "config.olcek1-yedek.json");
                if (!File.Exists(backupPath) && File.Exists(configPath))
                {
                    File.Copy(configPath, backupPath, overwrite: false);
                }
            }
            catch
            {
                // Ignore backup errors if folder is not writable
            }
        }

        // Apply language and clamp Min/MaxBrightness before rebuilding localized default curve
        Validate();

        if (fullScaleMigration)
        {
            FixedExposureLog2Sec = -3;
            LowLightExtensionEnabled = true;
            SensorCurve = CreateDefaultSensorCurve(MinBrightness, MaxBrightness);
            clearPendingLearn?.Invoke();
        }

        // Replace the old lux fit unless the user already calibrated it themselves
        bool hasLegacyLuxFit =
            Math.Abs(LuxCalibrationScaleK - LegacyLuxScaleK) < 0.001 &&
            Math.Abs(LuxCalibrationGamma - LegacyLuxGamma) < 0.0001;
        if (fullScaleMigration || hasLegacyLuxFit)
        {
            LuxCalibrationScaleK = DefaultLuxScaleK;
            LuxCalibrationGamma = DefaultLuxGamma;
        }

        MeasurementScaleVersion = CurrentMeasurementScaleVersion;

        try
        {
            SaveTo(configPath);
        }
        catch
        {
            // Ignore write errors so an unwritable folder never crashes startup
        }

        return true;
    }

    public void Validate()
    {
        Language = (Language ?? "auto").Trim().ToLowerInvariant();
        if (Language is not ("auto" or "en" or "tr"))
        {
            Language = "auto";
        }
        I18n.ApplyLanguageSetting(Language);

        ThemePreference = (ThemePreference ?? "auto").Trim().ToLowerInvariant();
        if (ThemePreference is not ("auto" or "light" or "dark"))
        {
            ThemePreference = "auto";
        }

        WarmupFrames = Math.Clamp(WarmupFrames, 2, 40);
        SampleFrames = Math.Clamp(SampleFrames, 1, 25);
        StabilityThresholdY = Math.Clamp(StabilityThresholdY, 0.2, 10.0);
        FixedExposureLog2Sec = Math.Clamp(FixedExposureLog2Sec, -11, -2);
        PeripheryWeightPercent = Math.Clamp(PeripheryWeightPercent, 0, 100);

        MinBrightness = Math.Clamp(MinBrightness, 0, 100);
        MaxBrightness = Math.Clamp(MaxBrightness, MinBrightness, 100);
        Sensitivity = Math.Clamp(Sensitivity, 1, 5);
        MinChangeThreshold = Math.Clamp(MinChangeThreshold, 0, 25);
        TransitionMs = Math.Clamp(TransitionMs, 0, 5000);
        WakeDelayMs = Math.Clamp(WakeDelayMs, 0, 15000);
        CooldownSeconds = Math.Clamp(CooldownSeconds, 0, 300);
        PeriodicIntervalMinutes = Math.Clamp(PeriodicIntervalMinutes, 1, 240);
        PeriodicMinChangePercent = Math.Clamp(PeriodicMinChangePercent, 1, 30);
        PeriodicSkipWhenIdleMinutes = Math.Clamp(PeriodicSkipWhenIdleMinutes, 0, 240);
        ManualOverridePauseMinutes = Math.Clamp(ManualOverridePauseMinutes, 1, 600);
        LuxCalibrationScaleK = Math.Clamp(LuxCalibrationScaleK, 1.0, 100.0);
        LuxCalibrationGamma = Math.Clamp(LuxCalibrationGamma, 0.1, 1.5);

        if (SensorCurve is null || SensorCurve.Count == 0)
        {
            SensorCurve = CreateDefaultSensorCurve(MinBrightness, MaxBrightness);
        }
        else
        {
            foreach (var p in SensorCurve)
            {
                p.SensorY = Math.Round(Math.Clamp(p.SensorY, 0.0, 255.0), 1);
                p.Brightness = Math.Clamp(p.Brightness, 0, 100);
                p.Note ??= "";
            }
            SensorCurve = SensorCurve.OrderBy(p => p.SensorY).ToList();
            if (!SensorCurve.Any(p => p.SensorY <= 0.001))
            {
                SensorCurve.Insert(0, new SensorCalibrationPoint(0.0, MinBrightness, I18n.T("Dark", "Karanlık")));
            }
        }

        if (LuxBrightnessCurve is null || LuxBrightnessCurve.Count == 0)
        {
            LuxBrightnessCurve =
            [
                new(0, MinBrightness),
                new(44, 70),
                new(50, 70),
                new(80, MaxBrightness)
            ];
        }
        else
        {
            foreach (var p in LuxBrightnessCurve)
            {
                p.Lux = Math.Round(Math.Max(0.0, p.Lux), 1);
                p.Brightness = Math.Clamp(p.Brightness, 0, 100);
            }
            LuxBrightnessCurve = LuxBrightnessCurve.OrderBy(p => p.Lux).ToList();
            if (!LuxBrightnessCurve.Any(p => p.Lux <= 0.001))
            {
                LuxBrightnessCurve.Insert(0, new LuxCurvePoint(0.0, MinBrightness));
            }
        }
    }

    /// <summary>
    /// Adds or updates a calibration point for the active mode, enforces monotonic non-decreasing brightness
    /// relative to the learned point, and aligns Min/Max brightness bounds.
    /// </summary>
    public void LearnCalibrationPoint(double effectiveY, double estimatedLux, int brightness, string? note = null)
    {
        int br = Math.Clamp(brightness, 0, 100);
        string resolvedNote = note ?? $"~{estimatedLux:0} Lux";

        if (Mode == CalibrationMode.DirectSensorY)
        {
            double val = Math.Round(Math.Clamp(effectiveY, 0.0, 255.0), 1);
            var existing = SensorCurve.FirstOrDefault(p => Math.Abs(p.SensorY - val) <= 1.2);
            SensorCalibrationPoint learned;
            if (existing is not null)
            {
                existing.SensorY = val;
                existing.Brightness = br;
                existing.Note = resolvedNote;
                learned = existing;
            }
            else
            {
                learned = new SensorCalibrationPoint(val, br, resolvedNote);
                SensorCurve.Add(learned);
            }

            SensorCurve = EnforceMonotonicAfterLearn(
                SensorCurve,
                learned,
                val,
                br,
                static p => p.SensorY,
                static p => p.Brightness,
                static (p, b) => p.Brightness = b);

            ApplyBrightnessBounds(Math.Min(MinBrightness, br), Math.Max(MaxBrightness, br));
            learned.Brightness = br;
        }
        else
        {
            double val = Math.Round(Math.Max(0.0, estimatedLux), 1);
            var existing = LuxBrightnessCurve.FirstOrDefault(p => Math.Abs(p.Lux - val) <= 1.5);
            LuxCurvePoint learned;
            if (existing is not null)
            {
                existing.Lux = val;
                existing.Brightness = br;
                learned = existing;
            }
            else
            {
                learned = new LuxCurvePoint(val, br);
                LuxBrightnessCurve.Add(learned);
            }

            LuxBrightnessCurve = EnforceMonotonicAfterLearn(
                LuxBrightnessCurve,
                learned,
                val,
                br,
                static p => p.Lux,
                static p => p.Brightness,
                static (p, b) => p.Brightness = b);

            ApplyBrightnessBounds(Math.Min(MinBrightness, br), Math.Max(MaxBrightness, br));
            learned.Brightness = br;
        }
    }

    private static List<T> EnforceMonotonicAfterLearn<T>(
        List<T> points,
        T learned,
        double learnedX,
        int learnedBr,
        Func<T, double> getX,
        Func<T, int> getBrightness,
        Action<T, int> setBrightness) where T : class
    {
        var sorted = points.OrderBy(getX).ToList();
        if (sorted.Count == 0) return sorted;

        int firstAnchorIdx = getX(sorted[0]) <= 0.001 ? 0 : -1;
        int lastAnchorIdx = sorted.Count - 1;

        var result = new List<T>(sorted.Count);
        for (int i = 0; i < sorted.Count; i++)
        {
            var pt = sorted[i];
            if (ReferenceEquals(pt, learned))
            {
                result.Add(pt);
                continue;
            }

            if (i == firstAnchorIdx)
            {
                setBrightness(pt, Math.Min(getBrightness(pt), learnedBr));
                result.Add(pt);
                continue;
            }

            if (i == lastAnchorIdx)
            {
                setBrightness(pt, Math.Max(getBrightness(pt), learnedBr));
                result.Add(pt);
                continue;
            }

            double px = getX(pt);
            int pb = getBrightness(pt);
            if ((px < learnedX && pb > learnedBr) || (px > learnedX && pb < learnedBr))
            {
                continue;
            }

            result.Add(pt);
        }

        return result;
    }

    /// <summary>
    /// Updates MinBrightness/MaxBrightness and aligns both calibration curves to those bounds.
    /// </summary>
    public void ApplyBrightnessBounds(int min, int max)
    {
        min = Math.Clamp(min, 0, 100);
        max = Math.Clamp(max, min, 100);
        MinBrightness = min;
        MaxBrightness = max;

        SensorCurve ??= [];
        if (!SensorCurve.Any(p => p.SensorY <= 0.001))
        {
            SensorCurve.Insert(0, new SensorCalibrationPoint(0.0, min, I18n.T("Dark", "Karanlık")));
        }
        SensorCurve = ApplyCurveBounds(
            SensorCurve,
            static p => p.SensorY,
            static p => p.Brightness,
            static (p, b) => p.Brightness = b,
            min,
            max);

        LuxBrightnessCurve ??= [];
        if (!LuxBrightnessCurve.Any(p => p.Lux <= 0.001))
        {
            LuxBrightnessCurve.Insert(0, new LuxCurvePoint(0.0, min));
        }
        LuxBrightnessCurve = ApplyCurveBounds(
            LuxBrightnessCurve,
            static p => p.Lux,
            static p => p.Brightness,
            static (p, b) => p.Brightness = b,
            min,
            max);
    }

    private static List<T> ApplyCurveBounds<T>(
        List<T> points,
        Func<T, double> getX,
        Func<T, int> getBrightness,
        Action<T, int> setBrightness,
        int min,
        int max)
    {
        var sorted = points.OrderBy(getX).ToList();
        if (sorted.Count == 0) return sorted;

        setBrightness(sorted[0], min);
        for (int i = 1; i < sorted.Count - 1; i++)
        {
            setBrightness(sorted[i], Math.Clamp(getBrightness(sorted[i]), min, max));
        }
        if (sorted.Count > 1)
        {
            setBrightness(sorted[^1], max);
        }
        return sorted;
    }

    public int EvaluateTargetBrightness(LightMeasurement measurement)
    {
        if (Mode == CalibrationMode.DirectSensorY)
        {
            return EvaluateDirectSensorY(measurement.EffectiveY);
        }
        return EvaluateLux(measurement.EstimatedLux);
    }

    public int EvaluateDirectSensorY(double sensorY)
    {
        double y = Math.Clamp(sensorY * GetSensitivityFactor(), 0.0, 255.0);
        var pts = SensorCurve;
        if (pts.Count == 0) return Math.Clamp(50, MinBrightness, MaxBrightness);

        double raw;
        if (y <= pts[0].SensorY)
        {
            raw = pts[0].Brightness;
        }
        else if (y >= pts[^1].SensorY)
        {
            raw = pts[^1].Brightness;
        }
        else
        {
            raw = pts[^1].Brightness;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                if (y >= a.SensorY && y <= b.SensorY)
                {
                    double span = b.SensorY - a.SensorY;
                    double t = span > 1e-6 ? (y - a.SensorY) / span : 0.0;
                    raw = a.Brightness + t * (b.Brightness - a.Brightness);
                    break;
                }
            }
        }

        return Math.Clamp((int)Math.Round(raw), MinBrightness, MaxBrightness);
    }

    public int EvaluateLux(double estimatedLux)
    {
        double lx = Math.Max(0.0, estimatedLux * GetSensitivityFactor());
        var pts = LuxBrightnessCurve;
        if (pts.Count == 0) return Math.Clamp(50, MinBrightness, MaxBrightness);

        double raw;
        if (lx <= pts[0].Lux)
        {
            raw = pts[0].Brightness;
        }
        else if (lx >= pts[^1].Lux)
        {
            raw = pts[^1].Brightness;
        }
        else
        {
            raw = pts[^1].Brightness;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                if (lx >= a.Lux && lx <= b.Lux)
                {
                    double span = b.Lux - a.Lux;
                    double t = span > 1e-6 ? (lx - a.Lux) / span : 0.0;
                    raw = a.Brightness + t * (b.Brightness - a.Brightness);
                    break;
                }
            }
        }

        return Math.Clamp((int)Math.Round(raw), MinBrightness, MaxBrightness);
    }

    public double EstimateLuxFromSensorY(double sensorY) =>
        EstimateLuxFromSensorY(sensorY, LuxCalibrationScaleK, LuxCalibrationGamma);

    public static double EstimateLuxFromSensorY(double sensorY, double scaleK, double gamma)
    {
        if (sensorY <= 0.5)
        {
            return 0.0;
        }

        // Inverse of calibrated CMOS response: EffectiveY = scaleK * (Lux ^ gamma)
        double estLux = Math.Pow(sensorY / scaleK, 1.0 / gamma);
        return Math.Clamp(estLux, 0.0, 10000.0);
    }

    public static void RecalculateLuxCurveFit(
        double y1, double lux1,
        double y2, double lux2,
        out double scaleK,
        out double gamma)
    {
        // Solve y = K * lux^gamma from two positive calibration points (lux1 < lux2, y1 < y2)
        if (lux1 > 0.05 && lux2 > lux1 * 1.1 && y1 > 1.0 && y2 > y1 + 1.0)
        {
            gamma = Math.Log(y2 / y1) / Math.Log(lux2 / lux1);
            gamma = Math.Clamp(gamma, 0.12, 1.20);
            scaleK = y1 / Math.Pow(lux1, gamma);
            scaleK = Math.Clamp(scaleK, 1.0, 120.0);
        }
        else
        {
            scaleK = DefaultLuxScaleK;
            gamma = DefaultLuxGamma;
        }
    }
}
