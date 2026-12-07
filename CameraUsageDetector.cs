using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AutoCamBrightness;

internal enum SensorMonitorResult
{
    Unknown = 0,
    NotInUse = 1,
    InUse = 2
}

internal sealed record ProcessActivityInfo(
    uint ProcessId,
    string ProcessName,
    bool IsStreaming,
    int StreamingMode);

internal sealed record DeviceActivityReportInfo(
    int CallbackIndex,
    string FriendlyName,
    string SymbolicLink,
    bool MatchesSelectedCamera,
    IReadOnlyList<ProcessActivityInfo> Processes);

internal sealed record SensorCallbackInfo(
    int CallbackIndex,
    int HResult,
    uint ReportCount);

internal sealed record StreamingProcessInfo(
    uint ProcessId,
    string ProcessName,
    string CameraFriendlyName,
    string CameraSymbolicLink,
    int StreamingMode,
    bool MatchesSelectedCamera);

internal sealed record CameraUsageDiagnostic(
    bool IsInUse,
    SensorMonitorResult MonitorResult,
    bool RegistryInUse,
    string? SelectedCameraName,
    string? SelectedCameraSymbolicLink,
    IReadOnlyList<StreamingProcessInfo> StreamingProcesses,
    IReadOnlyList<SensorCallbackInfo> Callbacks,
    IReadOnlyList<DeviceActivityReportInfo> Reports,
    string? MonitorNote);

/// <summary>
/// Detects whether another application currently has the webcam active.
/// Primary signal: Media Foundation IMFSensorActivityMonitor (Windows 10 1903+ / mfsensorgroup.dll).
/// Secondary signal: Windows CapabilityAccessManager ConsentStore\webcam registry keys (older Windows builds).
/// </summary>
internal static unsafe class CameraUsageDetector
{
    private const string WebcamConsentStorePath =
        @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
    private static readonly TimeSpan MaxActiveAge = TimeSpan.FromHours(12);

    private const uint MF_VERSION = 0x00020070;
    private const uint MFSTARTUP_LITE = 1;
    private const int ReportWindowMs = 1200;

    // Verified against Windows SDK 10.0.26100.0 (mfidl.h):
    //   IMFSensorActivitiesReportCallback: {DE5072EE-DBE3-46DC-8A87-B6F631194751}
    //     [0] QueryInterface, [1] AddRef, [2] Release, [3] OnActivitiesReport
    //   IMFSensorActivityMonitor: {D0CEF145-B3F4-4340-A2E5-7A5080CA05CB}
    //     [0] QueryInterface, [1] AddRef, [2] Release, [3] Start, [4] Stop
    //   IMFSensorActivitiesReport: {683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777}
    //     [0] QueryInterface, [1] AddRef, [2] Release,
    //     [3] GetCount, [4] GetActivityReport, [5] GetActivityReportByDeviceName
    //   IMFSensorActivityReport: {3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD}
    //     [0] QueryInterface, [1] AddRef, [2] Release,
    //     [3] GetFriendlyName, [4] GetSymbolicLink, [5] GetProcessCount, [6] GetProcessActivity
    //   IMFSensorProcessActivity: {39DC7F4A-B141-4719-813C-A7F46162A2B8}
    //     [0] QueryInterface, [1] AddRef, [2] Release,
    //     [3] GetProcessId, [4] GetStreamingState, [5] GetStreamingMode, [6] GetReportTime
    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IID_IAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");
    private static readonly Guid IID_IMFSensorActivitiesReportCallback = new("DE5072EE-DBE3-46DC-8A87-B6F631194751");

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint dwFlags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfsensorgroup.dll", ExactSpelling = true)]
    private static extern int MFCreateSensorActivityMonitor(IntPtr pCallback, out IntPtr ppActivityMonitor);

    private static readonly IntPtr* CallbackVtbl = CreateCallbackVtbl();

    private static IntPtr* CreateCallbackVtbl()
    {
        var vtbl = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(CameraUsageDetector), IntPtr.Size * 4);
        vtbl[0] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&CallbackQueryInterface;
        vtbl[1] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&CallbackAddRef;
        vtbl[2] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&CallbackRelease;
        vtbl[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)&CallbackOnActivitiesReport;
        return vtbl;
    }

    public static bool IsCameraInUseByOtherApp(AppConfig? config = null)
        => InspectCameraUsage(config).IsInUse;

    internal static CameraUsageDiagnostic InspectCameraUsage(AppConfig? config = null)
    {
        SensorMonitorResult monitorResult = SensorMonitorResult.Unknown;
        string? selectedName = null;
        string? selectedLink = null;
        List<StreamingProcessInfo> streamingProcesses = [];
        List<SensorCallbackInfo> callbacks = [];
        List<DeviceActivityReportInfo> reports = [];
        string? monitorNote = null;

        try
        {
            monitorResult = CheckSensorActivityMonitor(
                config,
                out selectedName,
                out selectedLink,
                out streamingProcesses,
                out callbacks,
                out reports,
                out monitorNote);
        }
        catch
        {
            monitorResult = SensorMonitorResult.Unknown;
            monitorNote ??= "monitor exception";
        }

        bool registryInUse = IsRegistryConsentStoreInUse();
        bool isInUse = (monitorResult == SensorMonitorResult.InUse) || registryInUse;

        return new CameraUsageDiagnostic(
            isInUse,
            monitorResult,
            registryInUse,
            selectedName,
            selectedLink,
            streamingProcesses,
            callbacks,
            reports,
            monitorNote);
    }

    private static SensorMonitorResult CheckSensorActivityMonitor(
        AppConfig? config,
        out string? selectedName,
        out string? selectedLink,
        out List<StreamingProcessInfo> streamingProcesses,
        out List<SensorCallbackInfo> callbacks,
        out List<DeviceActivityReportInfo> deviceReports,
        out string? monitorNote)
    {
        selectedName = null;
        selectedLink = null;
        streamingProcesses = [];
        callbacks = [];
        deviceReports = [];
        monitorNote = null;

        bool hasCameras = WebcamLightSensor.TryGetVideoCameras(config, out var allCameras, out var selectedCamera);
        if (selectedCamera.HasValue)
        {
            selectedName = selectedCamera.Value.FriendlyName;
            selectedLink = selectedCamera.Value.SymbolicLink;
        }

        bool mfStarted = false;
        bool monitorStarted = false;
        IntPtr pCallback = IntPtr.Zero;
        IntPtr pMonitor = IntPtr.Zero;

        try
        {
            int mfHr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
            if (mfHr >= 0)
            {
                mfStarted = true;
            }

            var state = new CallbackState();
            pCallback = CreateCallbackObject(state);
            if (pCallback == IntPtr.Zero)
            {
                monitorNote = "failed to allocate callback";
                return SensorMonitorResult.Unknown;
            }

            int hr = MFCreateSensorActivityMonitor(pCallback, out pMonitor);
            if (hr < 0 || pMonitor == IntPtr.Zero)
            {
                monitorNote = $"MFCreateSensorActivityMonitor failed (0x{hr:X8})";
                return SensorMonitorResult.Unknown;
            }

            hr = MonitorStart(pMonitor);
            if (hr < 0)
            {
                monitorNote = $"IMFSensorActivityMonitor::Start failed (0x{hr:X8})";
                return SensorMonitorResult.Unknown;
            }
            monitorStarted = true;

            // Collect all callbacks across the full window rather than stopping on the first
            // callback (Media Foundation frequently fires an initial empty report before active ones).
            Thread.Sleep(ReportWindowMs);

            try
            {
                MonitorStop(pMonitor);
            }
            catch
            {
                // Ignore stop failures; state closure below stops recording callbacks
            }
            monitorStarted = false;

            List<CallbackBatch> batches = state.CloseAndTakeBatches();
            if (batches.Count == 0)
            {
                monitorNote = $"no callbacks within {ReportWindowMs} ms";
                return SensorMonitorResult.Unknown;
            }

            bool anySucceeded = false;
            int lastFailedHr = 0;
            int totalReports = 0;
            uint selfPid = unchecked((uint)Environment.ProcessId);
            bool anyRelevantStreamingByOther = false;
            var seenStreaming = new HashSet<(uint Pid, string Name, string Link, int Mode)>();

            foreach (var batch in batches)
            {
                callbacks.Add(new SensorCallbackInfo(batch.Index, batch.HResult, batch.ReportCount));
                if (batch.HResult < 0)
                {
                    lastFailedHr = batch.HResult;
                    continue;
                }

                anySucceeded = true;
                totalReports += batch.Reports.Count;

                foreach (var report in batch.Reports)
                {
                    bool isRelevant = IsReportRelevant(report, hasCameras, allCameras, selectedCamera);
                    var procInfos = new List<ProcessActivityInfo>(report.Processes.Count);

                    foreach (var proc in report.Processes)
                    {
                        string procName = TryGetProcessName(proc.ProcessId);
                        procInfos.Add(new ProcessActivityInfo(
                            proc.ProcessId,
                            procName,
                            proc.IsStreaming,
                            proc.StreamingMode));

                        if (!proc.IsStreaming)
                        {
                            continue;
                        }

                        var key = (proc.ProcessId, report.FriendlyName, report.SymbolicLink, proc.StreamingMode);
                        if (seenStreaming.Add(key))
                        {
                            streamingProcesses.Add(new StreamingProcessInfo(
                                proc.ProcessId,
                                procName,
                                report.FriendlyName,
                                report.SymbolicLink,
                                proc.StreamingMode,
                                isRelevant));
                        }

                        if (isRelevant && proc.ProcessId != selfPid)
                        {
                            anyRelevantStreamingByOther = true;
                        }
                    }

                    deviceReports.Add(new DeviceActivityReportInfo(
                        batch.Index,
                        report.FriendlyName,
                        report.SymbolicLink,
                        isRelevant,
                        procInfos));
                }
            }

            if (!anySucceeded)
            {
                monitorNote = $"all {batches.Count} callback(s) failed (lastHr=0x{lastFailedHr:X8})";
                return SensorMonitorResult.Unknown;
            }

            string countsText = string.Join(", ", callbacks.Select(c =>
                c.HResult < 0 ? $"err:0x{c.HResult:X8}" : c.ReportCount.ToString()));
            monitorNote = $"callbacks={callbacks.Count} [{countsText}], reports={totalReports}, streaming={streamingProcesses.Count}";
            return anyRelevantStreamingByOther ? SensorMonitorResult.InUse : SensorMonitorResult.NotInUse;
        }
        catch (DllNotFoundException)
        {
            monitorNote = "mfsensorgroup.dll not found";
            return SensorMonitorResult.Unknown;
        }
        catch (EntryPointNotFoundException)
        {
            monitorNote = "MFCreateSensorActivityMonitor entry point not found";
            return SensorMonitorResult.Unknown;
        }
        catch (Exception ex)
        {
            monitorNote = ex.GetType().Name;
            return SensorMonitorResult.Unknown;
        }
        finally
        {
            if (pMonitor != IntPtr.Zero)
            {
                if (monitorStarted)
                {
                    try
                    {
                        MonitorStop(pMonitor);
                    }
                    catch
                    {
                        // Ignore stop failures during cleanup
                    }
                }
                SafeRelease(ref pMonitor);
            }

            SafeRelease(ref pCallback);

            if (mfStarted)
            {
                try
                {
                    MFShutdown();
                }
                catch
                {
                    // Ignore shutdown failures
                }
            }
        }
    }

    private static bool IsReportRelevant(
        ActivityReportSnapshot report,
        bool hasCameras,
        List<WebcamLightSensor.CameraDeviceInfo> allCameras,
        WebcamLightSensor.CameraDeviceInfo? selectedCamera)
    {
        if (selectedCamera.HasValue)
        {
            if (MatchesCamera(report, selectedCamera.Value))
            {
                return true;
            }

            // If the report identifies a different enumerated camera, exclude it.
            foreach (var cam in allCameras)
            {
                if (MatchesCamera(report, cam))
                {
                    return false;
                }
            }

            // Unidentified report (missing both symbolic link and friendly name) -> treat as unsure/relevant.
            return string.IsNullOrWhiteSpace(report.SymbolicLink) &&
                   string.IsNullOrWhiteSpace(report.FriendlyName);
        }

        // Unsure which camera is selected: match any enumerated video camera, or any report if none enumerated.
        if (hasCameras && allCameras.Count > 0)
        {
            foreach (var cam in allCameras)
            {
                if (MatchesCamera(report, cam))
                {
                    return true;
                }
            }
            return string.IsNullOrWhiteSpace(report.SymbolicLink) &&
                   string.IsNullOrWhiteSpace(report.FriendlyName);
        }

        return true;
    }

    private static bool MatchesCamera(ActivityReportSnapshot report, WebcamLightSensor.CameraDeviceInfo cam)
    {
        string repLink = NormalizeSymbolicLink(report.SymbolicLink);
        string camLink = NormalizeSymbolicLink(cam.SymbolicLink);

        if (!string.IsNullOrEmpty(repLink) && !string.IsNullOrEmpty(camLink))
        {
            if (string.Equals(repLink, camLink, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Handle differing interface category GUID suffixes (#{...}) on the same PnP instance when friendly name matches.
            string repPrefix = GetDeviceInstancePrefix(repLink);
            string camPrefix = GetDeviceInstancePrefix(camLink);
            if (!string.IsNullOrEmpty(repPrefix) &&
                string.Equals(repPrefix, camPrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(report.FriendlyName) &&
                string.Equals(report.FriendlyName, cam.FriendlyName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        if (!string.IsNullOrWhiteSpace(report.FriendlyName) &&
            !string.IsNullOrWhiteSpace(cam.FriendlyName))
        {
            return string.Equals(report.FriendlyName, cam.FriendlyName, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static string NormalizeSymbolicLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return string.Empty;
        }
        string trimmed = link.Trim();
        if (trimmed.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            return @"\\?\" + trimmed[4..];
        }
        return trimmed;
    }

    private static string GetDeviceInstancePrefix(string normalizedLink)
    {
        int idx = normalizedLink.IndexOf("#{", StringComparison.Ordinal);
        return idx > 0 ? normalizedLink[..idx] : string.Empty;
    }

    private static string TryGetProcessName(uint pid)
    {
        if (pid == unchecked((uint)Environment.ProcessId))
        {
            string? selfExe = Path.GetFileName(Environment.ProcessPath);
            string selfName = !string.IsNullOrWhiteSpace(selfExe)
                ? selfExe
                : $"{Process.GetCurrentProcess().ProcessName}.exe";
            return $"{selfName} (self)";
        }

        try
        {
            using var proc = Process.GetProcessById(unchecked((int)pid));
            try
            {
                string? exeName = Path.GetFileName(proc.MainModule?.FileName);
                if (!string.IsNullOrWhiteSpace(exeName))
                {
                    return exeName;
                }
            }
            catch
            {
                // MainModule may throw for protected/cross-elevation processes; fall back to ProcessName
            }

            return pid is 0 or 4 || proc.ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? proc.ProcessName
                : $"{proc.ProcessName}.exe";
        }
        catch
        {
            return "(unavailable)";
        }
    }

    // --- Raw COM callback + vtable helpers ---

    [StructLayout(LayoutKind.Sequential)]
    private struct CallbackObject
    {
        public IntPtr* LpVtbl;
        public int RefCount;
        public IntPtr StateHandle;
    }

    private sealed record ProcessActivitySnapshot(uint ProcessId, bool IsStreaming, int StreamingMode);

    private sealed record ActivityReportSnapshot(
        string FriendlyName,
        string SymbolicLink,
        List<ProcessActivitySnapshot> Processes);

    private sealed record CallbackBatch(
        int Index,
        int HResult,
        uint ReportCount,
        List<ActivityReportSnapshot> Reports);

    private sealed class CallbackState
    {
        private readonly object _sync = new();
        private readonly List<CallbackBatch> _batches = [];
        private bool _closed;

        public void AddReport(IntPtr pActivitiesReport)
        {
            List<ActivityReportSnapshot> reports = ReadActivitiesReport(pActivitiesReport, out int hr, out uint count);
            lock (_sync)
            {
                if (_closed)
                {
                    return;
                }

                _batches.Add(new CallbackBatch(_batches.Count, hr, count, reports));
            }
        }

        public List<CallbackBatch> CloseAndTakeBatches()
        {
            lock (_sync)
            {
                _closed = true;
                return [.. _batches];
            }
        }
    }

    private static IntPtr CreateCallbackObject(CallbackState state)
    {
        var obj = (CallbackObject*)NativeMemory.AllocZeroed((nuint)sizeof(CallbackObject));
        obj->LpVtbl = CallbackVtbl;
        obj->RefCount = 1;
        obj->StateHandle = GCHandle.ToIntPtr(GCHandle.Alloc(state));
        return (IntPtr)obj;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int CallbackQueryInterface(IntPtr thisPtr, Guid* riid, IntPtr* ppvObject)
    {
        if (ppvObject == null)
        {
            return unchecked((int)0x80004003); // E_POINTER
        }
        *ppvObject = IntPtr.Zero;
        if (riid == null)
        {
            return unchecked((int)0x80004003);
        }

        Guid iid = *riid;
        if (iid == IID_IUnknown ||
            iid == IID_IMFSensorActivitiesReportCallback ||
            iid == IID_IAgileObject)
        {
            IncrementCallbackRef(thisPtr);
            *ppvObject = thisPtr;
            return 0; // S_OK
        }

        return unchecked((int)0x80004002); // E_NOINTERFACE
    }

    private static uint IncrementCallbackRef(IntPtr thisPtr)
    {
        var obj = (CallbackObject*)thisPtr;
        return (uint)Interlocked.Increment(ref obj->RefCount);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint CallbackAddRef(IntPtr thisPtr) => IncrementCallbackRef(thisPtr);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint CallbackRelease(IntPtr thisPtr)
    {
        var obj = (CallbackObject*)thisPtr;
        int count = Interlocked.Decrement(ref obj->RefCount);
        if (count == 0)
        {
            if (obj->StateHandle != IntPtr.Zero)
            {
                GCHandle.FromIntPtr(obj->StateHandle).Free();
                obj->StateHandle = IntPtr.Zero;
            }
            NativeMemory.Free(obj);
        }
        return (uint)Math.Max(0, count);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int CallbackOnActivitiesReport(IntPtr thisPtr, IntPtr pActivitiesReport)
    {
        try
        {
            if (thisPtr == IntPtr.Zero || pActivitiesReport == IntPtr.Zero)
            {
                return 0;
            }

            var obj = (CallbackObject*)thisPtr;
            if (Volatile.Read(ref obj->RefCount) <= 0 || obj->StateHandle == IntPtr.Zero)
            {
                return 0;
            }

            if (GCHandle.FromIntPtr(obj->StateHandle).Target is CallbackState state)
            {
                state.AddReport(pActivitiesReport);
            }
        }
        catch
        {
            // Never propagate managed exceptions into Media Foundation
        }
        return 0; // S_OK
    }

    private static List<ActivityReportSnapshot> ReadActivitiesReport(
        IntPtr pActivitiesReport,
        out int hrOut,
        out uint countOut)
    {
        var list = new List<ActivityReportSnapshot>();
        hrOut = 0;
        countOut = 0;

        // IMFSensorActivitiesReport::GetCount = vtable[3] (mfidl.h)
        uint count = 0;
        var vtbl = *(IntPtr**)pActivitiesReport;
        var getCount = (delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)vtbl[3];
        int hr = getCount(pActivitiesReport, &count);
        hrOut = hr;
        if (hr < 0)
        {
            return list;
        }
        countOut = count;

        // IMFSensorActivitiesReport::GetActivityReport = vtable[4] (mfidl.h)
        var getReport = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)vtbl[4];
        for (uint i = 0; i < count; i++)
        {
            IntPtr pReport = IntPtr.Zero;
            if (getReport(pActivitiesReport, i, &pReport) < 0 || pReport == IntPtr.Zero)
            {
                continue;
            }

            try
            {
                list.Add(ReadSingleActivityReport(pReport));
            }
            finally
            {
                SafeRelease(ref pReport);
            }
        }

        return list;
    }

    private static ActivityReportSnapshot ReadSingleActivityReport(IntPtr pReport)
    {
        // IMFSensorActivityReport::GetFriendlyName = vtable[3], GetSymbolicLink = vtable[4] (mfidl.h)
        string friendlyName = ReadReportString(pReport, 3);
        string symbolicLink = ReadReportString(pReport, 4);
        var processes = new List<ProcessActivitySnapshot>();

        // IMFSensorActivityReport::GetProcessCount = vtable[5] (mfidl.h)
        var vtbl = *(IntPtr**)pReport;
        var getProcCount = (delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)vtbl[5];
        uint procCount = 0;
        if (getProcCount(pReport, &procCount) >= 0 && procCount > 0)
        {
            // IMFSensorActivityReport::GetProcessActivity = vtable[6] (mfidl.h)
            var getProcActivity = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)vtbl[6];
            for (uint i = 0; i < procCount; i++)
            {
                IntPtr pProc = IntPtr.Zero;
                if (getProcActivity(pReport, i, &pProc) < 0 || pProc == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    var pVtbl = *(IntPtr**)pProc;
                    // IMFSensorProcessActivity::GetProcessId = vtable[3] (mfidl.h)
                    var getPid = (delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)pVtbl[3];
                    // IMFSensorProcessActivity::GetStreamingState = vtable[4] (mfidl.h)
                    var getStreaming = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)pVtbl[4];
                    // IMFSensorProcessActivity::GetStreamingMode = vtable[5] (mfidl.h)
                    var getMode = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)pVtbl[5];

                    uint pid = 0;
                    int streaming = 0;
                    int mode = 0;
                    if (getPid(pProc, &pid) >= 0 && getStreaming(pProc, &streaming) >= 0)
                    {
                        _ = getMode(pProc, &mode);
                        processes.Add(new ProcessActivitySnapshot(pid, streaming != 0, mode));
                    }
                }
                finally
                {
                    SafeRelease(ref pProc);
                }
            }
        }

        return new ActivityReportSnapshot(friendlyName, symbolicLink, processes);
    }

    private static string ReadReportString(IntPtr pReport, int vtableIndex)
    {
        const int bufferChars = 1024;
        const uint maxRetryChars = 32768;
        char* buf = stackalloc char[bufferChars];
        buf[0] = '\0';
        uint written = 0;
        var vtbl = *(IntPtr**)pReport;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, char*, uint, uint*, int>)vtbl[vtableIndex];
        int hr = fn(pReport, buf, (uint)bufferChars, &written);
        if (hr >= 0)
        {
            return ExtractFixedString(buf, bufferChars, written);
        }

        // Retry with larger heap buffer if the caller reported a required character count
        if (written > bufferChars && written <= maxRetryChars)
        {
            var heapBuf = new char[written];
            uint retryWritten = 0;
            fixed (char* pHeap = heapBuf)
            {
                pHeap[0] = '\0';
                int retryHr = fn(pReport, pHeap, written, &retryWritten);
                if (retryHr >= 0)
                {
                    return ExtractFixedString(pHeap, (int)written, retryWritten);
                }
            }
        }

        return string.Empty;
    }

    private static string ExtractFixedString(char* buf, int capacity, uint written)
    {
        int limit = written > 0 ? (int)Math.Min(written, (uint)capacity) : capacity;
        int len = 0;
        while (len < limit && buf[len] != '\0')
        {
            len++;
        }
        return len > 0 ? new string(buf, 0, len) : string.Empty;
    }

    private static int MonitorStart(IntPtr pMonitor)
    {
        // IMFSensorActivityMonitor::Start = vtable[3] (mfidl.h)
        var vtbl = *(IntPtr**)pMonitor;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[3];
        return fn(pMonitor);
    }

    private static int MonitorStop(IntPtr pMonitor)
    {
        // IMFSensorActivityMonitor::Stop = vtable[4] (mfidl.h)
        var vtbl = *(IntPtr**)pMonitor;
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[4];
        return fn(pMonitor);
    }

    private static void SafeRelease(ref IntPtr pUnk)
    {
        if (pUnk != IntPtr.Zero)
        {
            // IUnknown::Release = vtable[2]
            var vtbl = *(IntPtr**)pUnk;
            var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2];
            release(pUnk);
            pUnk = IntPtr.Zero;
        }
    }

    // --- Secondary registry ConsentStore\webcam check (older Windows builds) ---

    private static bool IsRegistryConsentStoreInUse()
    {
        try
        {
            using RegistryKey? webcamKey = Registry.CurrentUser.OpenSubKey(WebcamConsentStorePath);
            if (webcamKey is null)
            {
                return false;
            }

            string? selfExe = Environment.ProcessPath;
            string? selfNonPackagedKey = string.IsNullOrWhiteSpace(selfExe)
                ? null
                : selfExe.Replace('\\', '#');

            foreach (string subKeyName in webcamKey.GetSubKeyNames())
            {
                if (string.Equals(subKeyName, "NonPackaged", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsNonPackagedInUse(webcamKey, selfNonPackagedKey))
                    {
                        return true;
                    }
                    continue;
                }

                try
                {
                    using RegistryKey? appKey = webcamKey.OpenSubKey(subKeyName);
                    if (IsSubKeyInUse(appKey))
                    {
                        return true;
                    }
                }
                catch
                {
                    // Ignore unreadable subkeys
                }
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsNonPackagedInUse(RegistryKey webcamKey, string? selfNonPackagedKey)
    {
        try
        {
            using RegistryKey? nonPackagedKey = webcamKey.OpenSubKey("NonPackaged");
            if (nonPackagedKey is null)
            {
                return false;
            }

            foreach (string entryName in nonPackagedKey.GetSubKeyNames())
            {
                if (selfNonPackagedKey is not null &&
                    string.Equals(entryName, selfNonPackagedKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    using RegistryKey? appKey = nonPackagedKey.OpenSubKey(entryName);
                    if (IsSubKeyInUse(appKey))
                    {
                        return true;
                    }
                }
                catch
                {
                    // Ignore unreadable subkeys
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool IsSubKeyInUse(RegistryKey? key)
    {
        if (key is null)
        {
            return false;
        }

        if (!TryReadQword(key, "LastUsedTimeStart", out ulong start) ||
            start == 0 ||
            !TryReadQword(key, "LastUsedTimeStop", out ulong stop) ||
            stop != 0 ||
            start > (ulong)long.MaxValue)
        {
            return false;
        }

        DateTime startedUtc;
        try
        {
            startedUtc = DateTime.FromFileTimeUtc((long)start);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        TimeSpan age = DateTime.UtcNow - startedUtc;
        return age >= TimeSpan.FromMinutes(-5) && age <= MaxActiveAge;
    }

    private static bool TryReadQword(RegistryKey key, string valueName, out ulong value)
    {
        object? raw = key.GetValue(valueName);
        switch (raw)
        {
            case long l:
                value = unchecked((ulong)l);
                return true;
            case ulong ul:
                value = ul;
                return true;
            case int i:
                value = unchecked((ulong)(long)i);
                return true;
            case uint ui:
                value = ui;
                return true;
            default:
                value = 0;
                return false;
        }
    }
}
