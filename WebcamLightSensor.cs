using System.Runtime.InteropServices;

namespace AutoCamBrightness;

public sealed record LightMeasurement(
    string CameraName,
    int Width,
    int Height,
    bool UsedManualExposure,
    int? ExposureValue,
    double RawMeanY,
    double PeripheryMeanY,
    double CenterMeanY,
    double EffectiveY,
    double TemporalNoise,
    double DarkPixelRatio,
    double EstimatedLux,
    long ElapsedMs,
    int ExtendedExposureSteps = 0,
    double ClippedFraction = 0.0,
    double FrameSpread = 0.0,
    double RawUnnormalizedY = 0.0,
    double UnclampedEffectiveY = 0.0,
    double BaseEffectiveY = 0.0,
    bool BracketSkipped = false,
    bool LightSourceInView = false
);

public static unsafe class WebcamLightSensor
{
    private const double TrimmedMeanDropTopFraction = 0.03;
    // Measured on ASUS ROG Strix G16 ("USB2.0 HD UVC WebCam", 320x240, base -5):
    // +1 exposure step scales Y by ~1.9 in mid-range (Y 35..90); above ~130 the curve compresses.
    private const double ExposureStepRatio = 1.9;
    // Measured ratio between -3 and -2 near black (~20 -> ~48) for 1-step dark extension.
    private const double DarkExtensionStepRatio = 2.4;
    private const double SettleMaxRelativeDiff = 0.04;
    private const double SettleMinDenominatorY = 2.5;
    private const double SpreadExtraTriggerFraction = 0.15;
    private const int MaxSpreadExtraFrames = 3;
    private const int BaseMaxSettleDiscardFrames = 16;
    private const int BracketWarmupFrames = 4;
    private const int BracketMaxSettleDiscardFrames = 8;
    private const int BracketMinSampleFrames = 2;
    private const int BracketMaxSampleFrames = 4;
    private const double HighlightClippedThreshold = 0.02;
    private const int HighlightMaxBracketSteps = 2;
    private const double LowLightThresholdY = 10.0;
    private const int LowLightExposureBoostSteps = 1;
    private const int LowLightMaxExposureLog2 = -2;
    private const double FaceReflectionMaxPeripheryY = 60.0;
    private const double LightSourceMaxCenterY = 10.0;
    private const double LightSourceMinClippedFraction = 0.003;
    private const double LightSourceMaxClippedFraction = 0.02;
    private const double LightSourceMinRemainingPeripheryFraction = 0.25;
    private const long NormalReadLoopDeadlineMs = 6000;
    private const long MinBracketRemainingBudgetMs = 350;

    public static string? LastRowOrderNote { get; private set; }

    private const uint MF_VERSION = 0x00020070;
    private const uint MFSTARTUP_LITE = 1;
    private const uint MF_SOURCE_READER_FIRST_VIDEO_STREAM = 0xFFFFFFFC;
    private const uint MF_SOURCE_READER_MEDIASOURCE = 0xFFFFFFFF;

    private const int CameraControl_Exposure = 4;
    private const int VideoProcAmp_WhiteBalance = 7;
    private const int VideoProcAmp_BacklightCompensation = 8;
    private const int VideoProcAmp_Gain = 9;
    private const int Flags_Auto = 0x0001;
    private const int Flags_Manual = 0x0002;

    private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    private static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f");
    private static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");

    private static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");

    private static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_RGB32 = new("00000016-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_ARGB32 = new("00000015-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_NV12 = new("3231564E-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_YUY2 = new("32595559-0000-0010-8000-00AA00389B71");

    private static readonly Guid IID_IMFMediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    private static readonly Guid IID_IAMCameraControl = new("C6E13370-30AC-11d0-A18C-00A0C9118956");
    private static readonly Guid IID_IAMVideoProcAmp = new("C6E13360-30AC-11d0-A18C-00A0C9118956");

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint dwFlags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateAttributes(out IntPtr ppMFAttributes, uint cInitialSize);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(out IntPtr ppMFType);

    [DllImport("mf.dll", ExactSpelling = true)]
    private static extern int MFEnumDeviceSources(IntPtr pAttributes, out IntPtr pppSourceActivate, out uint pcSourceActivate);

    [DllImport("mfreadwrite.dll", ExactSpelling = true)]
    private static extern int MFCreateSourceReaderFromMediaSource(IntPtr pMediaSource, IntPtr pAttributes, out IntPtr ppSourceReader);

    internal readonly record struct CameraDeviceInfo(string FriendlyName, string? SymbolicLink);

    internal static string GetCameraBusyMessage() => I18n.T(
        "Camera is in use by another app, measurement skipped.",
        "Kamera başka bir uygulamada kullanılıyor, ölçüm atlandı.");

    /// <summary>
    /// Returns true for Media Foundation / Win32 HRESULTs confirmed in Windows SDK 10.0.26100.0
    /// (mferror.h / winerror.h) to indicate the capture device is busy or locked by another app.
    /// </summary>
    internal static bool IsCameraBusyHResult(int hr) => unchecked((uint)hr) switch
    {
        0xC00D3704 => true, // MF_E_HW_MFT_FAILED_START_STREAMING (mferror.h)
        0xC00D3EA3 => true, // MF_E_VIDEO_RECORDING_DEVICE_PREEMPTED (mferror.h)
        0xC00D4E24 => true, // MF_E_VIDEO_DEVICE_LOCKED (mferror.h)
        0x80070020 => true, // HRESULT_FROM_WIN32(ERROR_SHARING_VIOLATION) (winerror.h)
        0x800700AA => true, // HRESULT_FROM_WIN32(ERROR_BUSY) (winerror.h)
        0x80070964 => true, // HRESULT_FROM_WIN32(ERROR_DEVICE_IN_USE) (winerror.h)
        _ => false
    };

    public static List<string> ListCameraNames()
    {
        var names = new List<string>();
        if (!TryGetVideoCameras(null, out var cameras, out _))
        {
            return names;
        }

        foreach (var cam in cameras)
        {
            if (!string.IsNullOrWhiteSpace(cam.FriendlyName) && !names.Contains(cam.FriendlyName, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(cam.FriendlyName);
            }
        }
        return names;
    }

    /// <summary>
    /// Enumerates video capture cameras and resolves which one matches the current config selection.
    /// Never throws; returns false if enumeration fails or no cameras are found.
    /// </summary>
    internal static bool TryGetVideoCameras(
        AppConfig? config,
        out List<CameraDeviceInfo> allCameras,
        out CameraDeviceInfo? selectedCamera)
    {
        allCameras = [];
        selectedCamera = null;

        try
        {
            if (MFStartup(MF_VERSION, MFSTARTUP_LITE) < 0)
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        IntPtr pEnumAttr = IntPtr.Zero;
        IntPtr ppDevices = IntPtr.Zero;
        uint count = 0;

        try
        {
            if (MFCreateAttributes(out pEnumAttr, 1) >= 0 &&
                AttrSetGUID(pEnumAttr, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID) >= 0 &&
                MFEnumDeviceSources(pEnumAttr, out ppDevices, out count) >= 0 &&
                ppDevices != IntPtr.Zero &&
                count > 0)
            {
                var devices = (IntPtr*)ppDevices;
                for (int i = 0; i < (int)count; i++)
                {
                    string name = GetFriendlyName(devices[i]) ?? $"Camera #{i}";
                    string? symLink = GetSymbolicLink(devices[i]);
                    allCameras.Add(new CameraDeviceInfo(name, symLink));
                }

                int idx = SelectCameraIndex(devices, count, config?.CameraNameFilter, out _);
                if (idx >= 0 && idx < allCameras.Count)
                {
                    selectedCamera = allCameras[idx];
                }
                return allCameras.Count > 0;
            }
        }
        catch
        {
            // Never throw from camera enumeration helper
        }
        finally
        {
            if (ppDevices != IntPtr.Zero)
            {
                var devices = (IntPtr*)ppDevices;
                for (int i = 0; i < (int)count; i++)
                {
                    IntPtr dev = devices[i];
                    SafeRelease(ref dev);
                }
                Marshal.FreeCoTaskMem(ppDevices);
            }
            SafeRelease(ref pEnumAttr);
            MFShutdown();
        }

        return false;
    }

    public static bool TryMeasure(AppConfig config, out LightMeasurement? measurement, out string? error)
        => TryMeasureInternal(config, explicitDumpPath: null, out measurement, out error, out _);

    public static bool TryMeasure(AppConfig config, out LightMeasurement? measurement, out string? error, out bool cameraBusy)
        => TryMeasureInternal(config, explicitDumpPath: null, out measurement, out error, out cameraBusy);

    public static bool DumpFrame(AppConfig config, string outputPath)
        => DumpFrame(config, outputPath, out _);

    public static bool DumpFrame(AppConfig config, string outputPath, out string? error)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            error = I18n.T("Output path is required for frame dump.", "Kare dökümü için çıktı yolu gereklidir.");
            return false;
        }

        return TryMeasureInternal(config, outputPath, out _, out error, out _);
    }

    private static bool TryMeasureInternal(
        AppConfig config,
        string? explicitDumpPath,
        out LightMeasurement? measurement,
        out string? error,
        out bool cameraBusy)
    {
        measurement = null;
        error = null;
        cameraBusy = false;

        using var cameraLock = CameraLock.TryAcquire(8000);
        if (cameraLock is null)
        {
            cameraBusy = true;
            error = I18n.T(
                "Camera is busy with another AutoCamBrightness measurement.",
                "Kamera başka bir AutoCamBrightness ölçümüyle meşgul.");
            return false;
        }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (TryMeasureOnce(config, explicitDumpPath, out measurement, out error, out cameraBusy))
            {
                return true;
            }

            if (cameraBusy)
            {
                return false;
            }

            if (attempt < 2)
            {
                Thread.Sleep(700);
            }
        }

        return false;
    }

    private static bool TryMeasureOnce(
        AppConfig config,
        string? explicitDumpPath,
        out LightMeasurement? measurement,
        out string? error,
        out bool cameraBusy)
    {
        measurement = null;
        error = null;
        cameraBusy = false;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        int hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        if (hr < 0)
        {
            error = I18n.T($"MFStartup failed (0x{hr:X8}).", $"MFStartup başarısız oldu (0x{hr:X8}).");
            return false;
        }

        IntPtr pEnumAttr = IntPtr.Zero;
        IntPtr ppDevices = IntPtr.Zero;
        uint deviceCount = 0;
        IntPtr pMediaSource = IntPtr.Zero;
        IntPtr pReaderAttr = IntPtr.Zero;
        IntPtr pSourceReader = IntPtr.Zero;
        IntPtr pCamControl = IntPtr.Zero;
        IntPtr pProcAmp = IntPtr.Zero;

        bool changedExposure = false;
        int origExpVal = 0, origExpFlags = Flags_Auto;
        bool changedGain = false;
        int origGainVal = 0, origGainFlags = Flags_Auto;
        bool changedBacklight = false;
        int origBacklightVal = 0, origBacklightFlags = Flags_Auto;
        bool changedWhiteBalance = false;
        int origWbVal = 0, origWbFlags = Flags_Auto;
        int selectedIndex = -1;

        System.Threading.Timer? watchdog = null;
        int sourceShutdown = 0;
        var ctrlStateLock = new object();

        void RestoreCameraControls()
        {
            lock (ctrlStateLock)
            {
                // Always restore auto exposure, gain, backlight & white balance before releasing camera
                if (changedWhiteBalance && pProcAmp != IntPtr.Zero)
                {
                    int restoreFlags = (origWbFlags & Flags_Auto) != 0 ? Flags_Auto : origWbFlags;
                    ControlSet(pProcAmp, VideoProcAmp_WhiteBalance, origWbVal, restoreFlags);
                    changedWhiteBalance = false;
                }

                if (changedBacklight && pProcAmp != IntPtr.Zero)
                {
                    ControlSet(pProcAmp, VideoProcAmp_BacklightCompensation, origBacklightVal, origBacklightFlags);
                    changedBacklight = false;
                }

                if (changedGain && pProcAmp != IntPtr.Zero)
                {
                    int restoreFlags = (origGainFlags & Flags_Auto) != 0 ? Flags_Auto : origGainFlags;
                    ControlSet(pProcAmp, VideoProcAmp_Gain, origGainVal, restoreFlags);
                    changedGain = false;
                }

                if (changedExposure && pCamControl != IntPtr.Zero)
                {
                    int restoreFlags = (origExpFlags & Flags_Auto) != 0 ? Flags_Auto : origExpFlags;
                    ControlSet(pCamControl, CameraControl_Exposure, origExpVal, restoreFlags);
                    changedExposure = false;
                }
            }
        }

        try
        {
            hr = MFCreateAttributes(out pEnumAttr, 1);
            if (hr < 0)
            {
                error = I18n.T($"MFCreateAttributes failed (0x{hr:X8}).", $"MFCreateAttributes başarısız (0x{hr:X8}).");
                return false;
            }

            hr = AttrSetGUID(pEnumAttr, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID);
            if (hr < 0)
            {
                error = I18n.T($"Failed to set VIDCAP attribute (0x{hr:X8}).", $"VIDCAP özniteliği ayarlanamadı (0x{hr:X8}).");
                return false;
            }

            hr = MFEnumDeviceSources(pEnumAttr, out ppDevices, out deviceCount);
            if (hr < 0 || deviceCount == 0 || ppDevices == IntPtr.Zero)
            {
                error = I18n.T("No active webcam device found on the system.", "Sistemde aktif bir webcam bulunamadı.");
                return false;
            }

            var devices = (IntPtr*)ppDevices;
            selectedIndex = SelectCameraIndex(devices, deviceCount, config.CameraNameFilter, out string selectedName);

            if (selectedIndex < 0)
            {
                error = I18n.T(
                    $"No camera matched filter ('{config.CameraNameFilter}').",
                    $"Filtreyle eşleşen kamera bulunamadı ('{config.CameraNameFilter}').");
                return false;
            }

            hr = ActivateMediaSource(devices[selectedIndex], out pMediaSource);
            if (hr < 0 || pMediaSource == IntPtr.Zero)
            {
                if (IsCameraBusyHResult(hr))
                {
                    cameraBusy = true;
                    error = $"{GetCameraBusyMessage()} (0x{hr:X8})";
                }
                else if (hr == unchecked((int)0x80070005))
                {
                    error = I18n.T(
                        "Camera access denied (0x80070005). Please enable 'Let desktop apps access your camera' in Windows Settings > Privacy & security > Camera.",
                        "Kamera erişimi reddedildi (0x80070005). Lütfen Windows Ayarlar > Gizlilik ve Güvenlik > Kamera menüsünden masaüstü uygulamalarının kameraya erişimine izin verin.");
                }
                else
                {
                    error = I18n.T(
                        $"Could not open webcam or it is currently in use by another app (0x{hr:X8}).",
                        $"Kamera açılamadı veya başka bir uygulama tarafından kullanılıyor (0x{hr:X8}).");
                }
                return false;
            }

            IntPtr mediaSourceForWatchdog = pMediaSource;
            watchdog = new System.Threading.Timer(_ =>
            {
                try
                {
                    RestoreCameraControls();
                }
                catch
                {
                    // Never throw from watchdog callback
                }

                try
                {
                    if (Interlocked.Exchange(ref sourceShutdown, 1) == 0 && mediaSourceForWatchdog != IntPtr.Zero)
                    {
                        MediaSourceShutdown(mediaSourceForWatchdog);
                    }
                }
                catch
                {
                    // Ignore shutdown failures in watchdog
                }
            }, null, 10_000, Timeout.Infinite);

            hr = MFCreateAttributes(out pReaderAttr, 1);
            if (hr >= 0)
            {
                AttrSetUINT32(pReaderAttr, MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1);
            }

            hr = MFCreateSourceReaderFromMediaSource(pMediaSource, pReaderAttr, out pSourceReader);
            if (hr < 0 || pSourceReader == IntPtr.Zero)
            {
                if (IsCameraBusyHResult(hr))
                {
                    cameraBusy = true;
                    error = $"{GetCameraBusyMessage()} (0x{hr:X8})";
                }
                else
                {
                    error = I18n.T($"Failed to create IMFSourceReader (0x{hr:X8}).", $"IMFSourceReader oluşturulamadı (0x{hr:X8}).");
                }
                return false;
            }

            ConfigureOptimalVideoFormat(
                pSourceReader,
                out int width,
                out int height,
                out Guid activeSubtype,
                out int negotiatedStride,
                out bool bottomUp,
                out string rowOrderNote,
                out int formatBusyHr);
            LastRowOrderNote = rowOrderNote;
            System.Diagnostics.Trace.WriteLine($"[AutoCamBrightness] RowOrder: {rowOrderNote}");
            if (width <= 0 || height <= 0)
            {
                if (formatBusyHr < 0)
                {
                    cameraBusy = true;
                    error = $"{GetCameraBusyMessage()} (0x{formatBusyHr:X8})";
                }
                else
                {
                    error = I18n.T("Could not read webcam video resolution.", "Kamera görüntü çözünürlüğü okunamadı.");
                }
                return false;
            }

            // Query camera hardware exposure & gain controls
            bool usedManualExposure = false;
            int? reportedExposure = null;
            bool hasExpRange = false;
            int expMin = 0;
            int expMax = 0;

            if (ReaderGetService(pSourceReader, IID_IAMCameraControl, out IntPtr camCtrl) >= 0 && camCtrl != IntPtr.Zero)
            {
                lock (ctrlStateLock)
                {
                    pCamControl = camCtrl;
                }

                if (ControlGet(camCtrl, CameraControl_Exposure, out int expVal, out int expFlags) >= 0)
                {
                    lock (ctrlStateLock)
                    {
                        origExpVal = expVal;
                        origExpFlags = expFlags;
                    }
                    reportedExposure = expVal;
                }

                if (Volatile.Read(ref sourceShutdown) == 0 &&
                    ControlGetRange(camCtrl, CameraControl_Exposure, out expMin, out expMax, out _, out _, out int expCaps) >= 0)
                {
                    hasExpRange = true;
                    if (config.UseFixedExposureIfSupported && (expCaps & Flags_Manual) != 0)
                    {
                        int targetExp = Math.Clamp(config.FixedExposureLog2Sec, expMin, expMax);
                        if (Volatile.Read(ref sourceShutdown) == 0 &&
                            ControlSet(camCtrl, CameraControl_Exposure, targetExp, Flags_Manual) >= 0)
                        {
                            lock (ctrlStateLock)
                            {
                                changedExposure = true;
                            }
                            usedManualExposure = true;
                            reportedExposure = targetExp;
                        }
                    }
                }
            }

            if (ReaderGetService(pSourceReader, IID_IAMVideoProcAmp, out IntPtr procAmp) >= 0 &&
                procAmp != IntPtr.Zero)
            {
                lock (ctrlStateLock)
                {
                    pProcAmp = procAmp;
                }

                if (Volatile.Read(ref sourceShutdown) == 0 &&
                    usedManualExposure &&
                    ControlGet(procAmp, VideoProcAmp_Gain, out int gainVal, out int gainFlags) >= 0 &&
                    ControlGetRange(procAmp, VideoProcAmp_Gain, out int gainMin, out int gainMax, out _, out int gainDef, out int gainCaps) >= 0 &&
                    (gainCaps & Flags_Manual) != 0)
                {
                    int targetGain = Math.Clamp(gainDef, gainMin, gainMax);
                    if (Volatile.Read(ref sourceShutdown) == 0 &&
                        ControlSet(procAmp, VideoProcAmp_Gain, targetGain, Flags_Manual) >= 0)
                    {
                        lock (ctrlStateLock)
                        {
                            origGainVal = gainVal;
                            origGainFlags = gainFlags;
                            changedGain = true;
                        }
                    }
                }

                if (Volatile.Read(ref sourceShutdown) == 0 && config.LockBacklightAndWhiteBalance)
                {
                    if (Volatile.Read(ref sourceShutdown) == 0 &&
                        ControlGet(procAmp, VideoProcAmp_BacklightCompensation, out int blVal, out int blFlagsGet) >= 0 &&
                        ControlGetRange(procAmp, VideoProcAmp_BacklightCompensation, out int blMin, out int blMax, out _, out _, out int blCaps) >= 0)
                    {
                        int blFlags = (blCaps & Flags_Manual) != 0 ? Flags_Manual : blFlagsGet;
                        int targetBl = Math.Clamp(0, blMin, blMax);
                        if (Volatile.Read(ref sourceShutdown) == 0 &&
                            ControlSet(procAmp, VideoProcAmp_BacklightCompensation, targetBl, blFlags) >= 0)
                        {
                            lock (ctrlStateLock)
                            {
                                origBacklightVal = blVal;
                                origBacklightFlags = blFlagsGet;
                                changedBacklight = true;
                            }
                        }
                    }

                    if (Volatile.Read(ref sourceShutdown) == 0 &&
                        ControlGet(procAmp, VideoProcAmp_WhiteBalance, out int wbVal, out int wbFlags) >= 0 &&
                        ControlGetRange(procAmp, VideoProcAmp_WhiteBalance, out int wbMin, out int wbMax, out _, out int wbDef, out int wbCaps) >= 0 &&
                        (wbCaps & Flags_Manual) != 0)
                    {
                        int targetWb = Math.Clamp(wbDef, wbMin, wbMax);
                        if (Volatile.Read(ref sourceShutdown) == 0 &&
                            ControlSet(procAmp, VideoProcAmp_WhiteBalance, targetWb, Flags_Manual) >= 0)
                        {
                            lock (ctrlStateLock)
                            {
                                origWbVal = wbVal;
                                origWbFlags = wbFlags;
                                changedWhiteBalance = true;
                            }
                        }
                    }
                }
            }

            bool settleBase = usedManualExposure || config.WaitForStableExposure;
            long baseDeadlineMs = Math.Max(1000, NormalReadLoopDeadlineMs - sw.ElapsedMilliseconds);
            if (!CaptureFrameBatch(
                    pSourceReader,
                    width,
                    height,
                    activeSubtype,
                    bottomUp,
                    negotiatedStride,
                    config.WarmupFrames,
                    config.SampleFrames,
                    config.PeripheryWeightPercent,
                    settleBase,
                    settleBase ? BaseMaxSettleDiscardFrames : 0,
                    baseDeadlineMs,
                    ref sourceShutdown,
                    out CaptureBatchResult normalResult,
                    out string? fatalError,
                    out bool readTimedOut,
                    out bool batchBusy))
            {
                cameraBusy = batchBusy;
                error = fatalError;
                return false;
            }

            if (normalResult.Collected == 0)
            {
                error = readTimedOut
                    ? I18n.T("Timed out waiting for valid video frames from webcam.", "Kameradan geçerli görüntü karesi alınırken zaman aşımı oluştu.")
                    : I18n.T("Could not capture any valid video frame from webcam.", "Kameradan geçerli görüntü karesi alınamadı.");
                return false;
            }

            // Re-read exposure if in auto mode in case camera updated AE value
            if (!usedManualExposure && pCamControl != IntPtr.Zero)
            {
                if (ControlGet(pCamControl, CameraControl_Exposure, out int curExp, out _) >= 0)
                {
                    reportedExposure = curExp;
                }
            }

            CaptureBatchResult chosenResult = normalResult;
            int extendedExposureSteps = 0;
            bool bracketSkipped = false;
            bool lightSourceInView = IsLightSourceInView(normalResult.MedianCenterY, normalResult.MedianClippedFraction);
            double baseEffectiveY = lightSourceInView
                ? normalResult.MedianRobustEffectiveY
                : normalResult.MedianEffectiveY;

            if (usedManualExposure &&
                hasExpRange &&
                reportedExposure.HasValue &&
                pCamControl != IntPtr.Zero &&
                Volatile.Read(ref sourceShutdown) == 0)
            {
                int baseExp = reportedExposure.Value;

                if (normalResult.MedianClippedFraction > HighlightClippedThreshold)
                {
                    for (int step = 1; step <= HighlightMaxBracketSteps; step++)
                    {
                        int candExp = Math.Clamp(baseExp - step, expMin, expMax);
                        if (candExp >= baseExp - (step - 1))
                        {
                            break;
                        }

                        if (!TryCaptureBracketBurst(
                                pSourceReader,
                                pCamControl,
                                width,
                                height,
                                activeSubtype,
                                bottomUp,
                                negotiatedStride,
                                config,
                                candExp,
                                sw,
                                ref sourceShutdown,
                                out CaptureBatchResult bracketResult,
                                out string? bracketFatalError,
                                out bool bracketBusy))
                        {
                            if (bracketFatalError is not null)
                            {
                                cameraBusy = bracketBusy;
                                error = bracketFatalError;
                                return false;
                            }
                            bracketSkipped = true;
                            break;
                        }

                        if (bracketResult.Collected == 0)
                        {
                            bracketSkipped = true;
                            break;
                        }

                        chosenResult = bracketResult;
                        extendedExposureSteps = -step;
                        reportedExposure = candExp;

                        if (bracketResult.MedianClippedFraction <= HighlightClippedThreshold)
                        {
                            break;
                        }
                    }
                }
                else if (config.LowLightExtensionEnabled && baseEffectiveY < LowLightThresholdY)
                {
                    int maxAllowedExp = Math.Min(LowLightMaxExposureLog2, expMax);
                    int extExp = Math.Min(baseExp + LowLightExposureBoostSteps, maxAllowedExp);
                    int candidateSteps = extExp - baseExp;

                    if (candidateSteps > 0)
                    {
                        if (!TryCaptureBracketBurst(
                                pSourceReader,
                                pCamControl,
                                width,
                                height,
                                activeSubtype,
                                bottomUp,
                                negotiatedStride,
                                config,
                                extExp,
                                sw,
                                ref sourceShutdown,
                                out CaptureBatchResult extResult,
                                out string? extFatalError,
                                out bool extBusy))
                        {
                            if (extFatalError is not null)
                            {
                                cameraBusy = extBusy;
                                error = extFatalError;
                                return false;
                            }
                            bracketSkipped = true;
                        }
                        else if (extResult.Collected > 0)
                        {
                            chosenResult = extResult;
                            extendedExposureSteps = candidateSteps;
                            reportedExposure = extExp;
                        }
                        else
                        {
                            bracketSkipped = true;
                        }
                    }
                }
            }

            double scaleFactor = extendedExposureSteps == 0
                ? 1.0
                : extendedExposureSteps > 0
                    ? Math.Pow(DarkExtensionStepRatio, -extendedExposureSteps)
                    : Math.Pow(ExposureStepRatio, -extendedExposureSteps);

            double chosenPeripheryY = lightSourceInView
                ? chosenResult.MedianRobustPeripheryY
                : chosenResult.MedianPeripheryY;
            double chosenEffectiveY = lightSourceInView
                ? chosenResult.MedianRobustEffectiveY
                : chosenResult.MedianEffectiveY;

            double rawUnnormalizedY = chosenResult.MedianRawY;
            double avgRawY = chosenResult.MedianRawY * scaleFactor;
            double avgPeripheryY = chosenPeripheryY * scaleFactor;
            double avgCenterY = chosenResult.MedianCenterY * scaleFactor;
            double unclampedEffectiveY = chosenEffectiveY * scaleFactor;
            double clampedEffectiveY = extendedExposureSteps > 0
                ? Math.Clamp(unclampedEffectiveY, 0.0, LowLightThresholdY)
                : Math.Clamp(unclampedEffectiveY, 0.0, 255.0);
            double avgDarkRatio = normalResult.MedianDarkRatio;
            double clippedFraction = chosenResult.MedianClippedFraction;
            double frameSpread = lightSourceInView
                ? chosenResult.RobustFrameSpread
                : chosenResult.FrameSpread;
            double avgNoise = chosenResult.NoisePairs > 0
                ? chosenResult.MedianNoise * scaleFactor
                : normalResult.MedianNoise;
            byte[]? lastGrid = chosenResult.LastGrid ?? normalResult.LastGrid;

            double estimatedLux = ComputeEstimatedLux(
                unclampedEffectiveY,
                avgDarkRatio,
                avgNoise,
                usedManualExposure,
                reportedExposure,
                config.LuxCalibrationScaleK,
                config.LuxCalibrationGamma);

            string? dumpPath = !string.IsNullOrWhiteSpace(explicitDumpPath)
                ? explicitDumpPath
                : Environment.GetEnvironmentVariable("ACB_DUMP_FRAME");

            if (!string.IsNullOrWhiteSpace(dumpPath) && lastGrid is not null)
            {
                GetGridGeometry(width, height, out int stepX, out int stepY, out int gridW, out int gridH);
                string dumpNote = extendedExposureSteps != 0
                    ? $"{rowOrderNote} | ext={extendedExposureSteps:+0;-0;0}"
                    : (bracketSkipped ? $"{rowOrderNote} | bracket skipped" : rowOrderNote);
                if (lightSourceInView)
                {
                    dumpNote += " | light-src";
                }
                if (!FrameDump.TrySaveGridPng(dumpPath, lastGrid, gridW, gridH, width, height, stepX, stepY, dumpNote, out string? dumpErr) &&
                    !string.IsNullOrWhiteSpace(explicitDumpPath))
                {
                    error = dumpErr;
                    return false;
                }
            }

            sw.Stop();
            measurement = new LightMeasurement(
                selectedName,
                width,
                height,
                usedManualExposure,
                reportedExposure,
                Math.Round(avgRawY, 2),
                Math.Round(avgPeripheryY, 2),
                Math.Round(avgCenterY, 2),
                Math.Round(clampedEffectiveY, 2),
                Math.Round(avgNoise, 2),
                Math.Round(avgDarkRatio, 3),
                Math.Round(estimatedLux, 1),
                sw.ElapsedMilliseconds,
                extendedExposureSteps,
                Math.Round(clippedFraction, 4),
                Math.Round(frameSpread, 4),
                Math.Round(rawUnnormalizedY, 2),
                Math.Round(unclampedEffectiveY, 2),
                Math.Round(baseEffectiveY, 2),
                bracketSkipped,
                lightSourceInView);

            return true;
        }
        finally
        {
            // Dispose watchdog and wait for any in-flight callback before touching COM pointers
            if (watchdog is not null)
            {
                using var watchdogDone = new ManualResetEvent(false);
                if (watchdog.Dispose(watchdogDone))
                {
                    watchdogDone.WaitOne();
                }
            }

            RestoreCameraControls();

            SafeRelease(ref pProcAmp);
            SafeRelease(ref pCamControl);
            SafeRelease(ref pSourceReader);
            SafeRelease(ref pReaderAttr);

            if (pMediaSource != IntPtr.Zero)
            {
                if (Interlocked.Exchange(ref sourceShutdown, 1) == 0)
                {
                    MediaSourceShutdown(pMediaSource);
                }
                SafeRelease(ref pMediaSource);
            }

            if (ppDevices != IntPtr.Zero)
            {
                var devices = (IntPtr*)ppDevices;
                for (int i = 0; i < (int)deviceCount; i++)
                {
                    if (devices[i] != IntPtr.Zero)
                    {
                        if (i == selectedIndex)
                        {
                            ActivateShutdownObject(devices[i]);
                        }
                        IntPtr dev = devices[i];
                        SafeRelease(ref dev);
                    }
                }
                Marshal.FreeCoTaskMem(ppDevices);
            }

            SafeRelease(ref pEnumAttr);
            MFShutdown();
        }
    }

    private struct CaptureBatchResult
    {
        public int Collected;
        public int NoisePairs;
        public double MedianRawY;
        public double MedianPeripheryY;
        public double MedianRobustPeripheryY;
        public double MedianCenterY;
        public double MedianEffectiveY;
        public double MedianRobustEffectiveY;
        public double MedianDarkRatio;
        public double MedianClippedFraction;
        public double MedianNoise;
        public double FrameSpread;
        public double RobustFrameSpread;
        public byte[]? LastGrid;
    }

    private static bool TryCaptureBracketBurst(
        IntPtr pSourceReader,
        IntPtr pCamControl,
        int width,
        int height,
        Guid activeSubtype,
        bool bottomUp,
        int negotiatedStride,
        AppConfig config,
        int targetExposure,
        System.Diagnostics.Stopwatch totalSw,
        ref int sourceShutdown,
        out CaptureBatchResult result,
        out string? fatalError,
        out bool cameraBusy)
    {
        result = default;
        fatalError = null;
        cameraBusy = false;

        long remainingBudgetMs = NormalReadLoopDeadlineMs - totalSw.ElapsedMilliseconds;
        if (remainingBudgetMs < MinBracketRemainingBudgetMs)
        {
            return false;
        }

        if (ControlSet(pCamControl, CameraControl_Exposure, targetExposure, Flags_Manual) < 0)
        {
            return false;
        }

        int bracketSamples = Math.Clamp(config.SampleFrames, BracketMinSampleFrames, BracketMaxSampleFrames);
        if (!CaptureFrameBatch(
                pSourceReader,
                width,
                height,
                activeSubtype,
                bottomUp,
                negotiatedStride,
                BracketWarmupFrames,
                bracketSamples,
                config.PeripheryWeightPercent,
                waitForStableExposure: true,
                BracketMaxSettleDiscardFrames,
                remainingBudgetMs,
                ref sourceShutdown,
                out result,
                out fatalError,
                out _,
                out cameraBusy))
        {
            return false;
        }

        return true;
    }

    private static bool CaptureFrameBatch(
        IntPtr pSourceReader,
        int width,
        int height,
        Guid activeSubtype,
        bool bottomUp,
        int negotiatedStride,
        int warmupFrames,
        int sampleFrames,
        int peripheryWeightPercent,
        bool waitForStableExposure,
        int maxSettleDiscard,
        long deadlineMs,
        ref int sourceShutdown,
        out CaptureBatchResult result,
        out string? fatalError,
        out bool readTimedOut,
        out bool cameraBusy)
    {
        result = default;
        fatalError = null;
        readTimedOut = false;
        cameraBusy = false;

        int targetSamples = Math.Max(1, sampleFrames);
        int maxReadAttempts = warmupFrames + maxSettleDiscard + targetSamples + MaxSpreadExtraFrames + 24;
        int validFramesSeen = 0;
        int settleDiscarded = 0;
        bool settled = !waitForStableExposure;
        bool extraTriggered = false;
        double? prevWarmupMeanY = null;

        var rawYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var peripheryYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var robustPeripheryYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var centerYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var effectiveYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var robustEffectiveYs = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var darkRatios = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var clippedFractions = new List<double>(targetSamples + MaxSpreadExtraFrames);
        var noises = new List<double>(targetSamples + MaxSpreadExtraFrames);
        byte[]? prevGrid = null;

        var readLoopSw = System.Diagnostics.Stopwatch.StartNew();

        for (int iter = 0; iter < maxReadAttempts && effectiveYs.Count < targetSamples; iter++)
        {
            if (readLoopSw.ElapsedMilliseconds >= deadlineMs)
            {
                readTimedOut = true;
                break;
            }

            int hr = ReaderReadSample(
                pSourceReader,
                MF_SOURCE_READER_FIRST_VIDEO_STREAM,
                0,
                out _,
                out uint streamFlags,
                out _,
                out IntPtr pSample);

            if (Volatile.Read(ref sourceShutdown) != 0)
            {
                SafeRelease(ref pSample);
                fatalError = I18n.T(
                    "Webcam operation timed out and was aborted.",
                    "Kamera işlemi zaman aşımına uğradı ve iptal edildi.");
                return false;
            }

            if (hr < 0)
            {
                if (IsCameraBusyHResult(hr))
                {
                    cameraBusy = true;
                    fatalError = $"{GetCameraBusyMessage()} (0x{hr:X8})";
                }
                else
                {
                    fatalError = I18n.T($"Failed to read frame from webcam (0x{hr:X8}).", $"Kameradan kare okunamadı (0x{hr:X8}).");
                }
                return false;
            }

            if (pSample == IntPtr.Zero)
            {
                if ((streamFlags & 0x00000001) != 0)
                {
                    fatalError = I18n.T("Webcam reported a stream error.", "Kamera akış hatası bildirdi.");
                    return false;
                }
                Thread.Sleep(15);
                continue;
            }

            try
            {
                if (!AnalyzeSampleFrame(
                        pSample,
                        width,
                        height,
                        activeSubtype,
                        bottomUp,
                        negotiatedStride,
                        ref prevGrid,
                        out FrameAnalysis analysis))
                {
                    continue;
                }

                validFramesSeen++;

                if (validFramesSeen <= warmupFrames)
                {
                    prevWarmupMeanY = analysis.MeanY;
                    continue;
                }

                if (!settled)
                {
                    settleDiscarded++;
                    if ((prevWarmupMeanY.HasValue && AreConsecutiveFramesSettled(prevWarmupMeanY.Value, analysis.MeanY)) ||
                        settleDiscarded >= maxSettleDiscard)
                    {
                        settled = true;
                    }

                    prevWarmupMeanY = analysis.MeanY;
                    if (!settled)
                    {
                        continue;
                    }
                }

                double frameEffectiveY = ComputeEffectiveY(analysis.PeripheryY, analysis.CenterY, peripheryWeightPercent);
                double frameRobustEffectiveY = ComputeEffectiveY(analysis.RobustPeripheryY, analysis.CenterY, peripheryWeightPercent);
                rawYs.Add(analysis.MeanY);
                peripheryYs.Add(analysis.PeripheryY);
                robustPeripheryYs.Add(analysis.RobustPeripheryY);
                centerYs.Add(analysis.CenterY);
                effectiveYs.Add(frameEffectiveY);
                robustEffectiveYs.Add(frameRobustEffectiveY);
                darkRatios.Add(analysis.DarkRatio);
                clippedFractions.Add(analysis.ClippedFraction);
                if (analysis.TemporalNoise.HasValue)
                {
                    noises.Add(analysis.TemporalNoise.Value);
                }

                if (!extraTriggered && effectiveYs.Count == sampleFrames)
                {
                    double med = ComputeMedian(effectiveYs);
                    double spread = ComputeRelativeSpread(effectiveYs, med);
                    if (spread > SpreadExtraTriggerFraction)
                    {
                        extraTriggered = true;
                        targetSamples += MaxSpreadExtraFrames;
                    }
                }
            }
            finally
            {
                SafeRelease(ref pSample);
            }
        }

        if (effectiveYs.Count > 0)
        {
            double medianEffectiveY = ComputeMedian(effectiveYs);
            double medianRobustEffectiveY = ComputeMedian(robustEffectiveYs);
            result = new CaptureBatchResult
            {
                Collected = effectiveYs.Count,
                NoisePairs = noises.Count,
                MedianRawY = ComputeMedian(rawYs),
                MedianPeripheryY = ComputeMedian(peripheryYs),
                MedianRobustPeripheryY = ComputeMedian(robustPeripheryYs),
                MedianCenterY = ComputeMedian(centerYs),
                MedianEffectiveY = medianEffectiveY,
                MedianRobustEffectiveY = medianRobustEffectiveY,
                MedianDarkRatio = ComputeMedian(darkRatios),
                MedianClippedFraction = ComputeMedian(clippedFractions),
                MedianNoise = noises.Count > 0 ? ComputeMedian(noises) : 0.0,
                FrameSpread = ComputeRelativeSpread(effectiveYs, medianEffectiveY),
                RobustFrameSpread = ComputeRelativeSpread(robustEffectiveYs, medianRobustEffectiveY),
                LastGrid = prevGrid
            };
        }

        return true;
    }

    private static bool AreConsecutiveFramesSettled(double prevY, double curY)
    {
        double denom = Math.Max(Math.Max(prevY, curY), SettleMinDenominatorY);
        return Math.Abs(curY - prevY) / denom < SettleMaxRelativeDiff;
    }

    private static double ComputeMedian(List<double> values)
    {
        if (values.Count == 0) return 0.0;
        var sorted = new double[values.Count];
        values.CopyTo(sorted);
        Array.Sort(sorted);
        int mid = sorted.Length / 2;
        return (sorted.Length & 1) == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) * 0.5;
    }

    private static double ComputeRelativeSpread(List<double> values, double median)
    {
        if (values.Count <= 1) return 0.0;
        double min = values[0];
        double max = values[0];
        for (int i = 1; i < values.Count; i++)
        {
            if (values[i] < min) min = values[i];
            if (values[i] > max) max = values[i];
        }
        double range = max - min;
        if (range <= 1e-6) return 0.0;
        double denom = Math.Max(median, SettleMinDenominatorY);
        return range / denom;
    }

    private static double ComputeEffectiveY(double peripheryY, double centerY, int peripheryWeightPercent)
    {
        double basePeripheryWeight = Math.Clamp(peripheryWeightPercent / 100.0, 0.0, 1.0);
        // Mitigate laptop screen reflection off user's face in dark rooms
        double peripheryWeight = (peripheryY < FaceReflectionMaxPeripheryY && centerY > peripheryY * 1.9)
            ? Math.Max(basePeripheryWeight, 0.85)
            : basePeripheryWeight;
        return peripheryWeight * peripheryY + (1.0 - peripheryWeight) * centerY;
    }

    internal static bool IsLightSourceInView(double centerY, double clippedFraction) =>
        centerY < LightSourceMaxCenterY &&
        clippedFraction >= LightSourceMinClippedFraction &&
        clippedFraction <= LightSourceMaxClippedFraction;

    private static double ComputeEstimatedLux(
        double unclampedEffectiveY,
        double darkRatio,
        double temporalNoise,
        bool usedManualExposure,
        int? reportedExposure,
        double scaleK,
        double gamma)
    {
        double sensorY = unclampedEffectiveY;
        if (!usedManualExposure)
        {
            // Auto-Exposure fallback: compensate for AGC noise boost & shadow ratio
            double noisePenalty = Math.Clamp((temporalNoise - 1.8) * 5.2, 0.0, 48.0);
            sensorY = Math.Max(0.0, unclampedEffectiveY * (1.0 - 0.35 * darkRatio) - noisePenalty * 1.3);

            if (reportedExposure.HasValue && reportedExposure.Value <= -1 && reportedExposure.Value >= -11)
            {
                int expDiff = -5 - reportedExposure.Value;
                double expFactor = Math.Pow(1.32, Math.Clamp(expDiff, -4, 4));
                sensorY *= expFactor;
            }
        }

        return AppConfig.EstimateLuxFromSensorY(sensorY, scaleK, gamma);
    }

    private static void GetGridGeometry(int width, int height, out int stepX, out int stepY, out int gridW, out int gridH)
    {
        stepX = Math.Max(2, width / 96);
        stepY = Math.Max(2, height / 72);
        gridW = (width + stepX - 1) / stepX;
        gridH = (height + stepY - 1) / stepY;
    }

    private static double ComputeTopTrimmedMean(ReadOnlySpan<int> hist, int totalCount, double dropTopFraction)
    {
        if (totalCount <= 0) return 0.0;
        int drop = (int)(totalCount * dropTopFraction);
        int keep = totalCount - drop;
        if (keep <= 0) keep = totalCount;

        long sum = 0;
        int remaining = keep;
        for (int v = 0; v < 256 && remaining > 0; v++)
        {
            int c = hist[v];
            if (c <= 0) continue;
            int take = c < remaining ? c : remaining;
            sum += (long)v * take;
            remaining -= take;
        }
        return (double)sum / keep;
    }

    private static int FindHistogramKth(ReadOnlySpan<int> hist, int k)
    {
        int cumulative = 0;
        for (int v = 0; v < 256; v++)
        {
            cumulative += hist[v];
            if (cumulative > k)
            {
                return v;
            }
        }
        return 255;
    }

    private static double ComputeHistogramMedian(ReadOnlySpan<int> hist, int totalCount)
    {
        if (totalCount <= 0) return 0.0;
        int mid = totalCount / 2;
        if ((totalCount & 1) == 1)
        {
            return FindHistogramKth(hist, mid);
        }
        int a = FindHistogramKth(hist, mid - 1);
        int b = FindHistogramKth(hist, mid);
        return (a + b) * 0.5;
    }

    private static double ComputeRobustPeripheryMedian(
        byte[] grid,
        int width,
        int height,
        int stepX,
        int stepY,
        int gridW,
        int gridH,
        int xLeft,
        int xRight,
        int yUpper,
        ReadOnlySpan<int> histAllPeriphery,
        int cntPeriphery,
        int clippedCount,
        double fallbackMeanY)
    {
        if (cntPeriphery <= 0)
        {
            return fallbackMeanY;
        }

        if (clippedCount <= 0)
        {
            return ComputeHistogramMedian(histAllPeriphery, cntPeriphery);
        }

        bool[] excluded = new bool[gridW * gridH];
        for (int gy = 0; gy < gridH; gy++)
        {
            int rowBase = gy * gridW;
            for (int gx = 0; gx < gridW; gx++)
            {
                if (grid[rowBase + gx] < 250)
                {
                    continue;
                }

                int y0 = Math.Max(0, gy - 1);
                int y1 = Math.Min(gridH - 1, gy + 1);
                int x0 = Math.Max(0, gx - 1);
                int x1 = Math.Min(gridW - 1, gx + 1);
                for (int ny = y0; ny <= y1; ny++)
                {
                    int nRowBase = ny * gridW;
                    for (int nx = x0; nx <= x1; nx++)
                    {
                        excluded[nRowBase + nx] = true;
                    }
                }
            }
        }

        Span<int> histKeptPeriphery = stackalloc int[256];
        int cntKept = 0;
        for (int gy = 0; gy < gridH; gy++)
        {
            int y = gy * stepY;
            int rowBase = gy * gridW;
            for (int gx = 0; gx < gridW; gx++)
            {
                int x = gx * stepX;
                if (y < yUpper || x < xLeft || x > xRight)
                {
                    int cellIdx = rowBase + gx;
                    if (!excluded[cellIdx])
                    {
                        histKeptPeriphery[grid[cellIdx]]++;
                        cntKept++;
                    }
                }
            }
        }

        return cntKept >= cntPeriphery * LightSourceMinRemainingPeripheryFraction
            ? ComputeHistogramMedian(histKeptPeriphery, cntKept)
            : ComputeHistogramMedian(histAllPeriphery, cntPeriphery);
    }

    internal readonly record struct FrameAnalysis(
        double MeanY,
        double PeripheryY,
        double RobustPeripheryY,
        double CenterY,
        double DarkRatio,
        double ClippedFraction,
        double? TemporalNoise);

    internal static double EvaluateSyntheticRgb32FrameEffectiveY(
        byte[] bgraBytes,
        int width,
        int height,
        int peripheryWeightPercent,
        out bool lightSourceInView,
        out double peripheryY,
        out double centerY,
        out double clippedFraction)
    {
        byte[]? prevGrid = null;
        fixed (byte* pData = bgraBytes)
        {
            if (!AnalyzeRawBuffer(
                    pData,
                    (uint)bgraBytes.Length,
                    width,
                    height,
                    MFVideoFormat_RGB32,
                    bottomUp: false,
                    negotiatedStride: width * 4,
                    ref prevGrid,
                    out FrameAnalysis analysis))
            {
                lightSourceInView = false;
                peripheryY = centerY = clippedFraction = 0.0;
                return 0.0;
            }

            lightSourceInView = IsLightSourceInView(analysis.CenterY, analysis.ClippedFraction);
            peripheryY = lightSourceInView ? analysis.RobustPeripheryY : analysis.PeripheryY;
            centerY = analysis.CenterY;
            clippedFraction = analysis.ClippedFraction;
            return ComputeEffectiveY(peripheryY, analysis.CenterY, peripheryWeightPercent);
        }
    }

    private static bool AnalyzeSampleFrame(
        IntPtr pSample,
        int width,
        int height,
        Guid subtype,
        bool bottomUp,
        int negotiatedStride,
        ref byte[]? prevGrid,
        out FrameAnalysis analysis)
    {
        analysis = default;

        if (SampleConvertToContiguousBuffer(pSample, out IntPtr pBuffer) < 0 || pBuffer == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            if (BufferLock(pBuffer, out byte* pData, out _, out uint currentLen) < 0 || pData == null || currentLen == 0)
            {
                return false;
            }

            try
            {
                return AnalyzeRawBuffer(pData, currentLen, width, height, subtype, bottomUp, negotiatedStride, ref prevGrid, out analysis);
            }
            finally
            {
                BufferUnlock(pBuffer);
            }
        }
        finally
        {
            SafeRelease(ref pBuffer);
        }
    }

    private static bool AnalyzeRawBuffer(
        byte* pData,
        uint currentLen,
        int width,
        int height,
        Guid subtype,
        bool bottomUp,
        int negotiatedStride,
        ref byte[]? prevGrid,
        out FrameAnalysis analysis)
    {
        analysis = default;
        if (pData == null || currentLen == 0 || width <= 0 || height <= 0)
        {
            return false;
        }

        GetGridGeometry(width, height, out int stepX, out int stepY, out int gridW, out int gridH);
        int gridCount = gridW * gridH;

        byte[] curGrid = new byte[gridCount];

        bool isRgb32 = subtype == MFVideoFormat_RGB32 || subtype == MFVideoFormat_ARGB32;
        bool isYuy2 = subtype == MFVideoFormat_YUY2;
        bool isNv12 = subtype == MFVideoFormat_NV12;

        int absNegotiated = negotiatedStride != 0 ? Math.Abs(negotiatedStride) : 0;
        int rowStride;
        if (isRgb32)
        {
            int minStride = width * 4;
            rowStride = (absNegotiated >= minStride && (ulong)absNegotiated * (ulong)height <= currentLen)
                ? absNegotiated
                : (int)(currentLen / (uint)height);
            if (rowStride < minStride) return false;
        }
        else if (isYuy2)
        {
            int minStride = width * 2;
            rowStride = (absNegotiated >= minStride && (ulong)absNegotiated * (ulong)height <= currentLen)
                ? absNegotiated
                : (int)(currentLen / (uint)height);
            if (rowStride < minStride) return false;
        }
        else if (isNv12)
        {
            // NV12 total size = stride * height * 3 / 2
            rowStride = (absNegotiated >= width && ((ulong)absNegotiated * (ulong)height * 3UL) / 2UL <= currentLen)
                ? absNegotiated
                : (int)((currentLen * 2) / (uint)(height * 3));
            if (rowStride < width) rowStride = width;
            if ((uint)(rowStride * height) > currentLen) return false;
        }
        else
        {
            return false;
        }

        Span<int> histPeriphery = stackalloc int[256];
        Span<int> histCenter = stackalloc int[256];
        Span<int> histAll = stackalloc int[256];
        int cntPeriphery = 0;
        int cntCenter = 0;
        int darkCount = 0;
        int clippedCount = 0;
        int idx = 0;

        int xLeft = (int)(width * 0.22);
        int xRight = (int)(width * 0.78);
        int yUpper = (int)(height * 0.35);

        for (int y = 0; y < height; y += stepY)
        {
            int memRow = bottomUp ? (height - 1 - y) : y;
            byte* row = pData + (memRow * rowStride);
            for (int x = 0; x < width; x += stepX)
            {
                byte lum;
                if (isRgb32)
                {
                    int off = x * 4;
                    int b = row[off];
                    int g = row[off + 1];
                    int r = row[off + 2];
                    lum = (byte)((77 * r + 150 * g + 29 * b) >> 8);
                }
                else if (isYuy2)
                {
                    // Y0 U Y1 V -> Y is at x * 2; expand video range 16..235 to 0..255
                    int yRaw = row[x * 2];
                    lum = (byte)Math.Clamp(((yRaw - 16) * 255) / 219, 0, 255);
                }
                else
                {
                    int yRaw = row[x];
                    lum = (byte)Math.Clamp(((yRaw - 16) * 255) / 219, 0, 255);
                }

                curGrid[idx++] = lum;

                if (lum < 22)
                {
                    darkCount++;
                }
                if (lum >= 250)
                {
                    clippedCount++;
                }

                if (y < yUpper || x < xLeft || x > xRight)
                {
                    histPeriphery[lum]++;
                    cntPeriphery++;
                }
                else
                {
                    histCenter[lum]++;
                    cntCenter++;
                }
            }
        }

        if (idx == 0) return false;

        for (int v = 0; v < 256; v++)
        {
            histAll[v] = histPeriphery[v] + histCenter[v];
        }

        double meanY = ComputeTopTrimmedMean(histAll, idx, TrimmedMeanDropTopFraction);
        double peripheryY = cntPeriphery > 0
            ? ComputeTopTrimmedMean(histPeriphery, cntPeriphery, TrimmedMeanDropTopFraction)
            : meanY;
        double robustPeripheryY = ComputeRobustPeripheryMedian(
            curGrid,
            width,
            height,
            stepX,
            stepY,
            gridW,
            gridH,
            xLeft,
            xRight,
            yUpper,
            histPeriphery,
            cntPeriphery,
            clippedCount,
            meanY);
        double centerY = cntCenter > 0
            ? ComputeTopTrimmedMean(histCenter, cntCenter, TrimmedMeanDropTopFraction)
            : meanY;
        double darkRatio = (double)darkCount / idx;
        double clippedFraction = (double)clippedCount / idx;

        double? temporalNoise = null;
        if (prevGrid is not null && prevGrid.Length == idx)
        {
            long diffSum = 0;
            for (int i = 0; i < idx; i++)
            {
                diffSum += Math.Abs(curGrid[i] - prevGrid[i]);
            }
            temporalNoise = (double)diffSum / idx;
        }

        prevGrid = curGrid;
        analysis = new FrameAnalysis(meanY, peripheryY, robustPeripheryY, centerY, darkRatio, clippedFraction, temporalNoise);
        return true;
    }

    private static void ConfigureOptimalVideoFormat(
        IntPtr pReader,
        out int width,
        out int height,
        out Guid activeSubtype,
        out int negotiatedStride,
        out bool bottomUp,
        out string rowOrderNote,
        out int busyHr)
    {
        width = 0;
        height = 0;
        activeSubtype = Guid.Empty;
        negotiatedStride = 0;
        bottomUp = false;
        rowOrderNote = "top-down (unknown)";
        busyHr = 0;

        int bestNativeIdx = -1;
        int bestScore = int.MaxValue;
        uint bestW = 0, bestH = 0;

        for (uint i = 0; i < 64; i++)
        {
            int nativeHr = ReaderGetNativeMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, i, out IntPtr pNative);
            if (nativeHr < 0 || pNative == IntPtr.Zero)
            {
                if (IsCameraBusyHResult(nativeHr))
                {
                    busyHr = nativeHr;
                }
                break;
            }

            try
            {
                if (AttrGetUINT64(pNative, MF_MT_FRAME_SIZE, out ulong frameSize) >= 0 &&
                    AttrGetGUID(pNative, MF_MT_SUBTYPE, out Guid sub) >= 0)
                {
                    uint w = (uint)(frameSize >> 32);
                    uint h = (uint)(frameSize & 0xFFFFFFFF);
                    if (w < 160 || h < 120) continue;

                    // Prefer 320x240 .. 640x480 and uncompressed NV12/YUY2 over MJPG for instant startup
                    int resPenalty = (w <= 640 && h <= 480)
                        ? (int)Math.Abs((int)(w * h) - (320 * 240)) / 100
                        : 10000 + (int)(w * h) / 1000;

                    int fmtBonus = (sub == MFVideoFormat_NV12 || sub == MFVideoFormat_YUY2) ? 0
                        : (sub == MFVideoFormat_RGB32 ? 50 : 500);

                    int totalCost = resPenalty + fmtBonus;
                    if (totalCost < bestScore)
                    {
                        bestScore = totalCost;
                        bestNativeIdx = (int)i;
                        bestW = w;
                        bestH = h;
                    }
                }
            }
            finally
            {
                SafeRelease(ref pNative);
            }
        }

        // First set preferred low-res native stream if found
        if (bestNativeIdx >= 0 &&
            ReaderGetNativeMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, (uint)bestNativeIdx, out IntPtr pChosenNative) >= 0 &&
            pChosenNative != IntPtr.Zero)
        {
            try
            {
                ReaderSetCurrentMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, pChosenNative);
            }
            finally
            {
                SafeRelease(ref pChosenNative);
            }
        }

        // Request RGB32 output via Video Processor (handles MJPG, NV12, YUY2, I420 uniformly)
        if (MFCreateMediaType(out IntPtr pRgbType) >= 0 && pRgbType != IntPtr.Zero)
        {
            try
            {
                AttrSetGUID(pRgbType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                AttrSetGUID(pRgbType, MF_MT_SUBTYPE, MFVideoFormat_RGB32);
                if (bestW > 0 && bestH > 0)
                {
                    ulong packed = ((ulong)bestW << 32) | bestH;
                    AttrSetUINT64(pRgbType, MF_MT_FRAME_SIZE, packed);
                }

                int setRgbHr = ReaderSetCurrentMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, pRgbType);
                if (IsCameraBusyHResult(setRgbHr))
                {
                    busyHr = setRgbHr;
                }
                if (setRgbHr < 0 && bestW > 0)
                {
                    // Retry RGB32 without forcing frame size
                    if (MFCreateMediaType(out IntPtr pRgbAny) >= 0 && pRgbAny != IntPtr.Zero)
                    {
                        try
                        {
                            AttrSetGUID(pRgbAny, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                            AttrSetGUID(pRgbAny, MF_MT_SUBTYPE, MFVideoFormat_RGB32);
                            int setAnyHr = ReaderSetCurrentMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, pRgbAny);
                            if (IsCameraBusyHResult(setAnyHr))
                            {
                                busyHr = setAnyHr;
                            }
                        }
                        finally
                        {
                            SafeRelease(ref pRgbAny);
                        }
                    }
                }
            }
            finally
            {
                SafeRelease(ref pRgbType);
            }
        }

        // Read back negotiated media type
        if (ReaderGetCurrentMediaType(pReader, MF_SOURCE_READER_FIRST_VIDEO_STREAM, out IntPtr pCurrent) >= 0 && pCurrent != IntPtr.Zero)
        {
            try
            {
                if (AttrGetUINT64(pCurrent, MF_MT_FRAME_SIZE, out ulong fs) >= 0)
                {
                    width = (int)(fs >> 32);
                    height = (int)(fs & 0xFFFFFFFF);
                }
                AttrGetGUID(pCurrent, MF_MT_SUBTYPE, out activeSubtype);

                if (AttrGetUINT32(pCurrent, MF_MT_DEFAULT_STRIDE, out uint strideU32) >= 0)
                {
                    int defaultStride = unchecked((int)strideU32);
                    if (defaultStride != 0)
                    {
                        negotiatedStride = defaultStride;
                        bottomUp = defaultStride < 0;
                        rowOrderNote = bottomUp
                            ? $"bottom-up (MF_MT_DEFAULT_STRIDE={defaultStride})"
                            : $"top-down (MF_MT_DEFAULT_STRIDE={defaultStride})";
                    }
                }

                if (negotiatedStride == 0)
                {
                    bottomUp = false;
                    if (activeSubtype == MFVideoFormat_NV12 || activeSubtype == MFVideoFormat_YUY2)
                    {
                        string fmt = activeSubtype == MFVideoFormat_NV12 ? "NV12" : "YUY2";
                        rowOrderNote = $"top-down (MF_MT_DEFAULT_STRIDE missing; {fmt})";
                    }
                    else if (activeSubtype == MFVideoFormat_RGB32 || activeSubtype == MFVideoFormat_ARGB32)
                    {
                        // Keep current top-down behaviour when MF_MT_DEFAULT_STRIDE is missing for RGB32 and record it
                        rowOrderNote = "top-down (MF_MT_DEFAULT_STRIDE missing for RGB32; kept current)";
                    }
                    else
                    {
                        rowOrderNote = "top-down (MF_MT_DEFAULT_STRIDE missing)";
                    }
                }
            }
            finally
            {
                SafeRelease(ref pCurrent);
            }
        }
    }

    private static int SelectCameraIndex(IntPtr* devices, uint deviceCount, string? cameraNameFilter, out string selectedName)
    {
        selectedName = "Integrated Webcam";
        int selectedIndex = -1;

        for (int pass = 0; pass < 2 && selectedIndex < 0; pass++)
        {
            for (int i = 0; i < (int)deviceCount; i++)
            {
                string name = GetFriendlyName(devices[i]) ?? $"Camera #{i}";

                if (!string.IsNullOrWhiteSpace(cameraNameFilter))
                {
                    if (name.Contains(cameraNameFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        selectedName = name;
                        break;
                    }
                    continue;
                }

                if (pass == 0 && IsLikelyIrOrVirtualCamera(name))
                {
                    continue;
                }

                selectedIndex = i;
                selectedName = name;
                break;
            }
        }

        return selectedIndex;
    }

    private static bool IsLikelyIrOrVirtualCamera(string name)
    {
        return name.Contains("IR ", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(" IR", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Infrared", StringComparison.OrdinalIgnoreCase)
            || name.Contains("OBS", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Nvidia Broadcast", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetFriendlyName(IntPtr pActivate) =>
        GetAttrAllocatedString(pActivate, MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME);

    private static string? GetSymbolicLink(IntPtr pActivate) =>
        GetAttrAllocatedString(pActivate, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK);

    private static string? GetAttrAllocatedString(IntPtr pActivate, Guid key)
    {
        IntPtr pStr = IntPtr.Zero;
        uint cch = 0;
        var vtbl = *(IntPtr**)pActivate;
        // IMFAttributes::GetAllocatedString = vtable[13] (mfobjects.h)
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, uint*, int>)vtbl[13];
        int hr = fn(pActivate, &key, &pStr, &cch);
        if (hr >= 0 && pStr != IntPtr.Zero)
        {
            try
            {
                return Marshal.PtrToStringUni(pStr);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pStr);
            }
        }
        return null;
    }

    // --- Direct COM vtable wrappers ---

    private static void SafeRelease(ref IntPtr pUnk)
    {
        if (pUnk != IntPtr.Zero)
        {
            var vtbl = *(IntPtr**)pUnk;
            var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2];
            release(pUnk);
            pUnk = IntPtr.Zero;
        }
    }

    private static int AttrGetUINT32(IntPtr pAttr, Guid key, out uint val)
    {
        uint tmp = 0;
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)vtbl[7];
        int hr = fn(pAttr, &key, &tmp);
        val = tmp;
        return hr;
    }

    private static int AttrGetUINT64(IntPtr pAttr, Guid key, out ulong val)
    {
        ulong tmp = 0;
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong*, int>)vtbl[8];
        int hr = fn(pAttr, &key, &tmp);
        val = tmp;
        return hr;
    }

    private static int AttrGetGUID(IntPtr pAttr, Guid key, out Guid val)
    {
        Guid tmp = Guid.Empty;
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)vtbl[10];
        int hr = fn(pAttr, &key, &tmp);
        val = tmp;
        return hr;
    }

    private static int AttrSetUINT32(IntPtr pAttr, Guid key, uint val)
    {
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)vtbl[21];
        return fn(pAttr, &key, val);
    }

    private static int AttrSetUINT64(IntPtr pAttr, Guid key, ulong val)
    {
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)vtbl[22];
        return fn(pAttr, &key, val);
    }

    private static int AttrSetGUID(IntPtr pAttr, Guid key, Guid val)
    {
        var vtbl = *(IntPtr**)pAttr;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)vtbl[24];
        return fn(pAttr, &key, &val);
    }

    private static int ActivateMediaSource(IntPtr pActivate, out IntPtr pMediaSource)
    {
        Guid iid = IID_IMFMediaSource;
        IntPtr ppv = IntPtr.Zero;
        var vtbl = *(IntPtr**)pActivate;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)vtbl[33];
        int hr = fn(pActivate, &iid, &ppv);
        pMediaSource = ppv;
        return hr;
    }

    private static int ActivateShutdownObject(IntPtr pActivate)
    {
        var vtbl = *(IntPtr**)pActivate;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[34];
        return fn(pActivate);
    }

    private static int MediaSourceShutdown(IntPtr pMediaSource)
    {
        var vtbl = *(IntPtr**)pMediaSource;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[12];
        return fn(pMediaSource);
    }

    private static int ReaderGetNativeMediaType(IntPtr pReader, uint streamIndex, uint mediaTypeIndex, out IntPtr ppMediaType)
    {
        IntPtr tmp = IntPtr.Zero;
        var vtbl = *(IntPtr**)pReader;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)vtbl[5];
        int hr = fn(pReader, streamIndex, mediaTypeIndex, &tmp);
        ppMediaType = tmp;
        return hr;
    }

    private static int ReaderGetCurrentMediaType(IntPtr pReader, uint streamIndex, out IntPtr ppMediaType)
    {
        IntPtr tmp = IntPtr.Zero;
        var vtbl = *(IntPtr**)pReader;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)vtbl[6];
        int hr = fn(pReader, streamIndex, &tmp);
        ppMediaType = tmp;
        return hr;
    }

    private static int ReaderSetCurrentMediaType(IntPtr pReader, uint streamIndex, IntPtr pMediaType)
    {
        var vtbl = *(IntPtr**)pReader;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)vtbl[7];
        return fn(pReader, streamIndex, IntPtr.Zero, pMediaType);
    }

    private static int ReaderReadSample(
        IntPtr pReader,
        uint streamIndex,
        uint controlFlags,
        out uint actualStreamIndex,
        out uint streamFlags,
        out long timestamp,
        out IntPtr ppSample)
    {
        uint aIdx = 0, sFlags = 0;
        long ts = 0;
        IntPtr samp = IntPtr.Zero;
        var vtbl = *(IntPtr**)pReader;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)vtbl[9];
        int hr = fn(pReader, streamIndex, controlFlags, &aIdx, &sFlags, &ts, &samp);
        actualStreamIndex = aIdx;
        streamFlags = sFlags;
        timestamp = ts;
        ppSample = samp;
        return hr;
    }

    private static int ReaderGetService(IntPtr pReader, Guid riid, out IntPtr ppvObject)
    {
        Guid empty = Guid.Empty;
        IntPtr tmp = IntPtr.Zero;
        var vtbl = *(IntPtr**)pReader;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, Guid*, IntPtr*, int>)vtbl[11];
        int hr = fn(pReader, MF_SOURCE_READER_MEDIASOURCE, &empty, &riid, &tmp);
        ppvObject = tmp;
        return hr;
    }

    private static int SampleConvertToContiguousBuffer(IntPtr pSample, out IntPtr ppBuffer)
    {
        IntPtr tmp = IntPtr.Zero;
        var vtbl = *(IntPtr**)pSample;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)vtbl[41];
        int hr = fn(pSample, &tmp);
        ppBuffer = tmp;
        return hr;
    }

    private static int BufferLock(IntPtr pBuffer, out byte* ppbBuffer, out uint maxLen, out uint curLen)
    {
        byte* ptr = null;
        uint m = 0, c = 0;
        var vtbl = *(IntPtr**)pBuffer;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)vtbl[3];
        int hr = fn(pBuffer, &ptr, &m, &c);
        ppbBuffer = ptr;
        maxLen = m;
        curLen = c;
        return hr;
    }

    private static int BufferUnlock(IntPtr pBuffer)
    {
        var vtbl = *(IntPtr**)pBuffer;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[4];
        return fn(pBuffer);
    }

    private static int ControlGetRange(IntPtr pCtrl, int prop, out int min, out int max, out int step, out int def, out int caps)
    {
        int mn = 0, mx = 0, st = 0, df = 0, cp = 0;
        var vtbl = *(IntPtr**)pCtrl;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int, int*, int*, int*, int*, int*, int>)vtbl[3];
        int hr = fn(pCtrl, prop, &mn, &mx, &st, &df, &cp);
        min = mn; max = mx; step = st; def = df; caps = cp;
        return hr;
    }

    private static int ControlSet(IntPtr pCtrl, int prop, int val, int flags)
    {
        var vtbl = *(IntPtr**)pCtrl;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int, int, int, int>)vtbl[4];
        return fn(pCtrl, prop, val, flags);
    }

    private static int ControlGet(IntPtr pCtrl, int prop, out int val, out int flags)
    {
        int v = 0, f = 0;
        var vtbl = *(IntPtr**)pCtrl;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int, int*, int*, int>)vtbl[5];
        int hr = fn(pCtrl, prop, &v, &f);
        val = v; flags = f;
        return hr;
    }
}
