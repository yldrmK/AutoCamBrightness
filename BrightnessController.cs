using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AutoCamBrightness;

public static class BrightnessController
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;

    // CTL_CODE(FILE_DEVICE_VIDEO=0x23, 0x126/0x127, METHOD_BUFFERED=0, FILE_ANY_ACCESS=0)
    private const uint IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS = 0x00230498;
    private const uint IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS = 0x0023049C;
    private const byte DISPLAYPOLICY_AC = 0x01;
    private const byte DISPLAYPOLICY_DC = 0x02;
    private const byte DISPLAYPOLICY_BOTH = 0x03;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct DISPLAY_BRIGHTNESS
    {
        public byte ucDisplayPolicy;
        public byte ucACBrightness;
        public byte ucDCBrightness;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern unsafe bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        void* lpInBuffer,
        uint nInBufferSize,
        void* lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    public static unsafe bool TryGetBrightness(out int currentBrightness, out string? error)
    {
        currentBrightness = -1;
        error = null;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            using SafeFileHandle hLcd = CreateFileW(
                @"\\.\LCD",
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (!hLcd.IsInvalid)
            {
                DISPLAY_BRIGHTNESS db = default;
                if (DeviceIoControl(
                        hLcd,
                        IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS,
                        null,
                        0,
                        &db,
                        (uint)sizeof(DISPLAY_BRIGHTNESS),
                        out uint returned,
                        IntPtr.Zero) && returned >= sizeof(DISPLAY_BRIGHTNESS))
                {
                    currentBrightness = (db.ucDisplayPolicy & DISPLAYPOLICY_DC) != 0
                        ? db.ucDCBrightness
                        : db.ucACBrightness;
                    return true;
                }
                error = I18n.T(
                    $"IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS failed (Win32 error: {Marshal.GetLastWin32Error()})",
                    $"IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS hata kodu: {Marshal.GetLastWin32Error()}");
            }
            else
            {
                error = I18n.T(
                    $"Could not open \\\\.\\LCD internal display interface (Win32 error: {Marshal.GetLastWin32Error()})",
                    $"\\\\.\\LCD dahili ekran arayüzü açılamadı (Win32 hata kodu: {Marshal.GetLastWin32Error()})");
            }

            if (attempt < 3)
            {
                Thread.Sleep(250);
            }
        }

        return false;
    }

    private const int MinTransitionStepIntervalMs = 10;

    public static unsafe bool TrySetBrightness(
        int targetBrightness,
        int? currentBrightness,
        bool smooth,
        out string? error,
        int transitionMs = 1200)
    {
        targetBrightness = Math.Clamp(targetBrightness, 0, 100);
        transitionMs = Math.Max(0, transitionMs);
        error = null;
        int? effectiveCurrent = currentBrightness.HasValue
            ? Math.Clamp(currentBrightness.Value, 0, 100)
            : null;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            using SafeFileHandle hLcd = CreateFileW(
                @"\\.\LCD",
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (hLcd.IsInvalid)
            {
                error = I18n.T(
                    $"Could not open \\\\.\\LCD internal display interface (Win32 error: {Marshal.GetLastWin32Error()})",
                    $"\\\\.\\LCD dahili ekran arayüzü açılamadı (Win32 hata kodu: {Marshal.GetLastWin32Error()})");
                if (attempt < 3)
                {
                    Thread.Sleep(250);
                    continue;
                }
                return false;
            }

            if (smooth && transitionMs > 0 && effectiveCurrent.HasValue && Math.Abs(targetBrightness - effectiveCurrent.Value) >= 2)
            {
                if (RunEaseOutTransition(hLcd, effectiveCurrent.Value, targetBrightness, transitionMs, ref effectiveCurrent, out error))
                {
                    return true;
                }
            }
            else
            {
                if (SetLcdLevel(hLcd, (byte)targetBrightness, out error))
                {
                    return true;
                }
            }

            if (attempt < 3)
            {
                Thread.Sleep(250);
            }
        }

        return false;
    }

    private static bool RunEaseOutTransition(
        SafeFileHandle hLcd,
        int startBrightness,
        int targetBrightness,
        int transitionMs,
        ref int? effectiveCurrent,
        out string? error)
    {
        error = null;
        int diff = targetBrightness - startBrightness;
        int lastApplied = startBrightness;
        long lastWriteEndMs = -1;
        var sw = Stopwatch.StartNew();

        while (true)
        {
            long elapsed = sw.ElapsedMilliseconds;
            if (elapsed >= transitionMs)
            {
                break;
            }

            double t = (double)elapsed / transitionMs;
            double inv = 1.0 - t;
            double eased = 1.0 - (inv * inv * inv);
            int stepVal = Math.Clamp((int)Math.Round(startBrightness + diff * eased), 0, 100);

            if (stepVal != lastApplied)
            {
                long sinceLastWrite = elapsed - lastWriteEndMs;
                if (lastWriteEndMs >= 0 && sinceLastWrite < MinTransitionStepIntervalMs)
                {
                    long waitMs = Math.Min(MinTransitionStepIntervalMs - sinceLastWrite, transitionMs - elapsed);
                    if (waitMs > 0)
                    {
                        Thread.Sleep((int)waitMs);
                        continue;
                    }
                }

                if (!SetLcdLevel(hLcd, (byte)stepVal, out error))
                {
                    return false;
                }

                lastApplied = stepVal;
                effectiveCurrent = stepVal;
                lastWriteEndMs = sw.ElapsedMilliseconds;

                if (lastApplied == targetBrightness)
                {
                    return true;
                }
            }

            long remaining = transitionMs - sw.ElapsedMilliseconds;
            if (remaining <= 0)
            {
                break;
            }

            Thread.Sleep((int)Math.Min(MinTransitionStepIntervalMs, remaining));
        }

        if (lastApplied != targetBrightness)
        {
            if (lastWriteEndMs >= 0)
            {
                long sinceLastWrite = sw.ElapsedMilliseconds - lastWriteEndMs;
                if (sinceLastWrite < MinTransitionStepIntervalMs)
                {
                    Thread.Sleep((int)(MinTransitionStepIntervalMs - sinceLastWrite));
                }
            }

            if (!SetLcdLevel(hLcd, (byte)targetBrightness, out error))
            {
                return false;
            }

            effectiveCurrent = targetBrightness;
        }

        return true;
    }

    private static unsafe bool SetLcdLevel(SafeFileHandle hLcd, byte level, out string? error)
    {
        error = null;
        DISPLAY_BRIGHTNESS db = new()
        {
            ucDisplayPolicy = DISPLAYPOLICY_BOTH,
            ucACBrightness = level,
            ucDCBrightness = level
        };

        if (!DeviceIoControl(
                hLcd,
                IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS,
                &db,
                (uint)sizeof(DISPLAY_BRIGHTNESS),
                null,
                0,
                out _,
                IntPtr.Zero))
        {
            error = I18n.T(
                $"IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS failed (Win32 error: {Marshal.GetLastWin32Error()})",
                $"IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS hata kodu: {Marshal.GetLastWin32Error()}");
            return false;
        }

        return true;
    }
}
