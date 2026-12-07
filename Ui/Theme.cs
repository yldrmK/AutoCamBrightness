using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AutoCamBrightness.Ui;

internal enum AppPage
{
    Brightness = 0,
    Calibration = 1,
    Schedule = 2,
    Advanced = 3,
    About = 4
}

internal sealed class ThemePalette
{
    public required bool IsDark { get; init; }

    public required Color WindowBg { get; init; }
    public required Color TitlebarBg { get; init; }
    public required Color SidebarBg { get; init; }
    public required Color SidebarItemHover { get; init; }
    public required Color SidebarItemActive { get; init; }
    public required Color SidebarItemActiveText { get; init; }
    public required Color HeaderBg { get; init; }

    public required Color CardBg { get; init; }
    public required Color CardBorder { get; init; }
    public required Color CardShadow { get; init; }
    public required Color Separator { get; init; }

    public required Color TextPrimary { get; init; }
    public required Color TextSecondary { get; init; }
    public required Color TextTertiary { get; init; }

    public required Color Accent { get; init; }
    public required Color AccentHover { get; init; }
    public required Color AccentPressed { get; init; }
    public required Color AccentText { get; init; }
    public required Color AccentSoft { get; init; }
    public required Color AccentSoftHover { get; init; }

    public required Color ToggleOff { get; init; }
    public required Color ToggleOn { get; init; }
    public required Color ToggleKnob { get; init; }

    public required Color PillTrack { get; init; }
    public required Color PillTrackBorder { get; init; }
    public required Color PillTrackInnerShade { get; init; }
    public required Color PillFill { get; init; }
    public required Color PillFillEdge { get; init; }
    public required Color PillHandleBar { get; init; }
    public required Color PillIconOverFill { get; init; }
    public required Color PillIconOverTrack { get; init; }

    public required Color SliderTrack { get; init; }
    public required Color ThumbBg { get; init; }
    public required Color ThumbBorder { get; init; }
    public required Color ThumbShadow { get; init; }

    public required Color BarTrack { get; init; }
    public required Color ChipBg { get; init; }
    public required Color ChipHover { get; init; }

    public required Color Danger { get; init; }
    public required Color DangerSoft { get; init; }
    public required Color Success { get; init; }
    public required Color SuccessSoft { get; init; }

    public required Color ChartGrid { get; init; }
    public required Color ChartPointFill { get; init; }
    public required Color ChartMarker { get; init; }
    public required Color ChartTooltipBg { get; init; }
    public required Color ChartTooltipText { get; init; }

    public required Color LuxGradStart { get; init; }
    public required Color LuxGradMid { get; init; }
    public required Color LuxGradEnd { get; init; }

    public required Color AmbientDayBg { get; init; }
    public required Color AmbientDayFg { get; init; }
    public required Color AmbientNightBg { get; init; }
    public required Color AmbientNightFg { get; init; }

    public required Color AppIconStart { get; init; }
    public required Color AppIconEnd { get; init; }
    public required Color AboutLogoStart { get; init; }
    public required Color AboutLogoEnd { get; init; }

    public required Color NavIconBrightness { get; init; }
    public required Color NavIconCalibration { get; init; }
    public required Color NavIconSchedule { get; init; }
    public required Color NavIconAdvanced { get; init; }
    public required Color NavIconAbout { get; init; }
    public required Color NavIconActiveBg { get; init; }

    public required Color StatusDotGlow { get; init; }
}

internal static class Theme
{
    public const int RadiusWindow = 18;
    public const int RadiusCard = 18;
    public const int RadiusButton = 14;
    public const int RadiusSecondaryButton = 13;
    public const int RadiusPill = 36;
    public const int RadiusNavItem = 12;
    public const int RadiusSmallChip = 9;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    private static readonly string PreferredFontFamily = ResolveFontFamily();

    public static readonly ThemePalette Light = new()
    {
        IsDark = false,
        WindowBg = Color.FromArgb(242, 242, 247),          // #F2F2F7
        TitlebarBg = Color.FromArgb(246, 246, 250),        // #F6F6FA
        SidebarBg = Color.FromArgb(235, 235, 240),         // #EBEBF0
        SidebarItemHover = Color.FromArgb(12, 0, 0, 0),
        SidebarItemActive = Color.FromArgb(10, 132, 255),  // #0A84FF
        SidebarItemActiveText = Color.FromArgb(255, 255, 255),
        HeaderBg = Color.FromArgb(242, 242, 247),

        CardBg = Color.FromArgb(255, 255, 255),            // #FFFFFF
        CardBorder = Color.FromArgb(20, 15, 23, 42),
        CardShadow = Color.FromArgb(14, 15, 23, 42),
        Separator = Color.FromArgb(34, 60, 60, 67),

        TextPrimary = Color.FromArgb(28, 28, 30),          // #1C1C1E
        TextSecondary = Color.FromArgb(99, 99, 102),       // #636366
        TextTertiary = Color.FromArgb(142, 142, 147),      // #8E8E93

        Accent = Color.FromArgb(10, 132, 255),             // #0A84FF
        AccentHover = Color.FromArgb(0, 112, 224),         // #0070E0
        AccentPressed = Color.FromArgb(0, 96, 196),
        AccentText = Color.FromArgb(255, 255, 255),
        AccentSoft = Color.FromArgb(28, 10, 132, 255),
        AccentSoftHover = Color.FromArgb(44, 10, 132, 255),

        ToggleOff = Color.FromArgb(209, 209, 214),         // #D1D1D6
        ToggleOn = Color.FromArgb(52, 199, 89),            // #34C759
        ToggleKnob = Color.FromArgb(255, 255, 255),

        // Deeper cool gray track + crisp white fill so light-mode pill fill vs empty is unmistakable
        PillTrack = Color.FromArgb(202, 202, 214),         // #CACAD6
        PillTrackBorder = Color.FromArgb(36, 15, 23, 42),
        PillTrackInnerShade = Color.FromArgb(24, 15, 23, 42),
        PillFill = Color.FromArgb(255, 255, 255),          // #FFFFFF
        PillFillEdge = Color.FromArgb(42, 15, 23, 42),
        PillHandleBar = Color.FromArgb(88, 10, 132, 255),
        PillIconOverFill = Color.FromArgb(255, 159, 10),   // #FF9F0A
        PillIconOverTrack = Color.FromArgb(108, 108, 114),

        SliderTrack = Color.FromArgb(220, 220, 228),       // #DCDCE4
        ThumbBg = Color.FromArgb(255, 255, 255),
        ThumbBorder = Color.FromArgb(36, 15, 23, 42),
        ThumbShadow = Color.FromArgb(52, 15, 23, 42),

        BarTrack = Color.FromArgb(229, 229, 234),          // #E5E5EA
        ChipBg = Color.FromArgb(242, 242, 247),            // #F2F2F7
        ChipHover = Color.FromArgb(229, 229, 236),

        Danger = Color.FromArgb(255, 59, 48),              // #FF3B30
        DangerSoft = Color.FromArgb(28, 255, 59, 48),
        Success = Color.FromArgb(40, 167, 69),
        SuccessSoft = Color.FromArgb(41, 52, 199, 89),

        ChartGrid = Color.FromArgb(31, 60, 60, 67),
        ChartPointFill = Color.FromArgb(255, 255, 255),
        ChartMarker = Color.FromArgb(255, 159, 10),
        ChartTooltipBg = Color.FromArgb(28, 28, 30),
        ChartTooltipText = Color.FromArgb(255, 255, 255),

        LuxGradStart = Color.FromArgb(94, 92, 230),
        LuxGradMid = Color.FromArgb(10, 132, 255),
        LuxGradEnd = Color.FromArgb(255, 159, 10),

        AmbientDayBg = Color.FromArgb(36, 255, 159, 10),
        AmbientDayFg = Color.FromArgb(255, 159, 10),
        AmbientNightBg = Color.FromArgb(41, 94, 92, 230),
        AmbientNightFg = Color.FromArgb(94, 92, 230),

        AppIconStart = Color.FromArgb(45, 162, 255),
        AppIconEnd = Color.FromArgb(10, 132, 255),
        AboutLogoStart = Color.FromArgb(50, 173, 230),
        AboutLogoEnd = Color.FromArgb(10, 132, 255),

        NavIconBrightness = Color.FromArgb(255, 159, 10),  // #FF9F0A
        NavIconCalibration = Color.FromArgb(88, 86, 214),  // #5856D6
        NavIconSchedule = Color.FromArgb(52, 199, 89),     // #34C759
        NavIconAdvanced = Color.FromArgb(142, 142, 147),   // #8E8E93
        NavIconAbout = Color.FromArgb(50, 173, 230),       // #32ADE6
        NavIconActiveBg = Color.FromArgb(62, 255, 255, 255),

        StatusDotGlow = Color.FromArgb(46, 52, 199, 89)
    };

    public static readonly ThemePalette Dark = new()
    {
        IsDark = true,
        WindowBg = Color.FromArgb(0, 0, 0),                // #000000
        TitlebarBg = Color.FromArgb(22, 22, 24),           // #161618
        SidebarBg = Color.FromArgb(20, 20, 22),            // #141416
        SidebarItemHover = Color.FromArgb(18, 255, 255, 255),
        SidebarItemActive = Color.FromArgb(10, 132, 255),  // #0A84FF
        SidebarItemActiveText = Color.FromArgb(255, 255, 255),
        HeaderBg = Color.FromArgb(12, 12, 14),             // #0C0C0E

        CardBg = Color.FromArgb(28, 28, 30),               // #1C1C1E
        CardBorder = Color.FromArgb(20, 255, 255, 255),
        CardShadow = Color.FromArgb(90, 0, 0, 0),
        Separator = Color.FromArgb(28, 255, 255, 255),

        TextPrimary = Color.FromArgb(242, 242, 247),       // #F2F2F7
        TextSecondary = Color.FromArgb(174, 174, 178),     // #AEAEB2
        TextTertiary = Color.FromArgb(142, 142, 147),      // #8E8E93

        Accent = Color.FromArgb(10, 132, 255),             // #0A84FF
        AccentHover = Color.FromArgb(51, 153, 255),        // #3399FF
        AccentPressed = Color.FromArgb(0, 112, 224),
        AccentText = Color.FromArgb(255, 255, 255),
        AccentSoft = Color.FromArgb(48, 10, 132, 255),
        AccentSoftHover = Color.FromArgb(72, 10, 132, 255),

        ToggleOff = Color.FromArgb(57, 57, 61),            // #39393D
        ToggleOn = Color.FromArgb(48, 209, 88),            // #30D158
        ToggleKnob = Color.FromArgb(255, 255, 255),

        PillTrack = Color.FromArgb(44, 44, 46),            // #2C2C2E
        PillTrackBorder = Color.FromArgb(24, 255, 255, 255),
        PillTrackInnerShade = Color.FromArgb(90, 0, 0, 0),
        PillFill = Color.FromArgb(245, 245, 247),          // #F5F5F7
        PillFillEdge = Color.FromArgb(45, 255, 255, 255),
        PillHandleBar = Color.FromArgb(96, 10, 132, 255),
        PillIconOverFill = Color.FromArgb(255, 159, 10),   // #FF9F0A
        PillIconOverTrack = Color.FromArgb(152, 152, 159), // #98989F

        SliderTrack = Color.FromArgb(58, 58, 60),          // #3A3A3C
        ThumbBg = Color.FromArgb(255, 255, 255),
        ThumbBorder = Color.FromArgb(51, 0, 0, 0),
        ThumbShadow = Color.FromArgb(128, 0, 0, 0),

        BarTrack = Color.FromArgb(44, 44, 46),             // #2C2C2E
        ChipBg = Color.FromArgb(44, 44, 46),               // #2C2C2E
        ChipHover = Color.FromArgb(58, 58, 62),

        Danger = Color.FromArgb(255, 69, 58),              // #FF453A
        DangerSoft = Color.FromArgb(46, 255, 69, 58),
        Success = Color.FromArgb(48, 209, 88),
        SuccessSoft = Color.FromArgb(46, 48, 209, 88),

        ChartGrid = Color.FromArgb(28, 255, 255, 255),
        ChartPointFill = Color.FromArgb(28, 28, 30),       // #1C1C1E
        ChartMarker = Color.FromArgb(255, 159, 10),
        ChartTooltipBg = Color.FromArgb(242, 242, 247),
        ChartTooltipText = Color.FromArgb(28, 28, 30),

        LuxGradStart = Color.FromArgb(94, 92, 230),
        LuxGradMid = Color.FromArgb(10, 132, 255),
        LuxGradEnd = Color.FromArgb(255, 159, 10),

        AmbientDayBg = Color.FromArgb(42, 255, 159, 10),
        AmbientDayFg = Color.FromArgb(255, 159, 10),
        AmbientNightBg = Color.FromArgb(48, 94, 92, 230),
        AmbientNightFg = Color.FromArgb(125, 122, 255),

        AppIconStart = Color.FromArgb(45, 162, 255),
        AppIconEnd = Color.FromArgb(10, 132, 255),
        AboutLogoStart = Color.FromArgb(50, 173, 230),
        AboutLogoEnd = Color.FromArgb(10, 132, 255),

        NavIconBrightness = Color.FromArgb(255, 159, 10),
        NavIconCalibration = Color.FromArgb(94, 92, 230),
        NavIconSchedule = Color.FromArgb(48, 209, 88),
        NavIconAdvanced = Color.FromArgb(142, 142, 147),
        NavIconAbout = Color.FromArgb(50, 173, 230),
        NavIconActiveBg = Color.FromArgb(62, 255, 255, 255),

        StatusDotGlow = Color.FromArgb(56, 48, 209, 88)
    };

    public static ThemePalette Current { get; private set; } = DetectSystemDarkMode() ? Dark : Light;

    public static event Action? ThemeChanged;

    public static void SetDark(bool dark)
    {
        var next = dark ? Dark : Light;
        if (ReferenceEquals(Current, next)) return;
        Current = next;
        ThemeChanged?.Invoke();
    }

    public static void ApplyThemePreference(string? preference)
    {
        bool dark = preference?.Trim().ToLowerInvariant() switch
        {
            "dark" => true,
            "light" => false,
            _ => DetectSystemDarkMode()
        };
        SetDark(dark);
    }

    public static void Toggle() => SetDark(!Current.IsDark);

    public static float ScaleFactor(Control? control)
    {
        int dpi = control is not null && control.DeviceDpi > 0 ? control.DeviceDpi : 96;
        return dpi / 96f;
    }

    public static int S(Control? control, int px) => (int)Math.Round(px * ScaleFactor(control));

    public static float Sf(Control? control, float px) => px * ScaleFactor(control);

    /// <summary>Computes horizontally centered page content bounds capped at <paramref name="maxWidth"/> (DPI-scaled).</summary>
    public static (int Left, int ContentWidth) GetCenteredPageBounds(
        Control host,
        int availW,
        int padH,
        int minWidth = 320,
        int maxWidth = 1100)
    {
        int minW = S(host, minWidth);
        int maxW = S(host, maxWidth);
        int rawW = Math.Max(minW, availW - padH * 2);
        int contentW = Math.Min(rawW, maxW);
        int left = Math.Max(padH, (availW - contentW) / 2);
        return (left, contentW);
    }

    public static void ApplyScrollTheme(Control control, bool isDark)
    {
        if (control is null) return;

        void Apply()
        {
            if (!control.IsHandleCreated) return;
            try
            {
                _ = SetWindowTheme(control.Handle, Theme.Current.IsDark ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch
            {
                // Ignore on systems without DarkMode_Explorer
            }
        }

        if (control.IsHandleCreated)
        {
            Apply();
        }
        else
        {
            control.HandleCreated -= OnScrollHandleCreated;
            control.HandleCreated += OnScrollHandleCreated;
        }

        static void OnScrollHandleCreated(object? sender, EventArgs e)
        {
            if (sender is Control c && c.IsHandleCreated)
            {
                try
                {
                    _ = SetWindowTheme(c.Handle, Theme.Current.IsDark ? "DarkMode_Explorer" : "Explorer", null);
                }
                catch
                {
                    // Ignore
                }
            }
        }
    }

    public static bool DetectSystemDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? val = key?.GetValue("AppsUseLightTheme");
            if (val is int intVal)
            {
                return intVal == 0;
            }
        }
        catch
        {
            // Default to light theme if registry cannot be read
        }
        return false;
    }

    public static Font Font(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(PreferredFontFamily, sizePt, style, GraphicsUnit.Point);

    public static Font Bold(float sizePt) => Font(sizePt, FontStyle.Bold);
    public static Font Regular(float sizePt) => Font(sizePt, FontStyle.Regular);

    public static void ApplyWindowChrome(IntPtr hwnd, bool isDark)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int darkVal = isDark ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions
        }

        try
        {
            int roundVal = DWMWCP_ROUND;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref roundVal, sizeof(int));
        }
        catch
        {
            // Ignore on Windows 10 or systems without DWM rounded corners
        }
    }

    private static string ResolveFontFamily()
    {
        string[] candidates =
        [
            "Segoe UI Variable Text",
            "Segoe UI Variable Display",
            "Segoe UI Variable",
            "Segoe UI"
        ];

        try
        {
            var installed = new HashSet<string>(
                FontFamily.Families.Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (string candidate in candidates)
            {
                if (installed.Contains(candidate))
                {
                    return candidate;
                }
            }
        }
        catch
        {
            // Fall back to Segoe UI
        }

        return "Segoe UI";
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? pszSubAppName, string? pszSubIdList);
}
