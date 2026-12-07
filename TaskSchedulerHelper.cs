using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace AutoCamBrightness;

/// <summary>
/// Registers per-user Windows Task Scheduler tasks via schtasks.exe (no admin rights needed).
/// </summary>
public static class TaskSchedulerHelper
{
    public const string MainTaskName = "AutoCamBrightness";
    public const string PeriodicTaskName = "AutoCamBrightness-Periodic";

    private static string Esc(string s) => SecurityElement.Escape(s) ?? s;

    private static string ExePath =>
        PackageHelper.IsPackaged
            ? PackageHelper.AliasExePath
            : (Environment.ProcessPath ?? Path.Combine(AppConfig.AppDirectory, "AutoCamBrightness.exe"));

    /// <summary>
    /// WorkingDirectory passed to Task Scheduler and WScript.Shell shortcuts MUST exist on the
    /// real (unvirtualized) filesystem; inside MSIX, LocalAppData writes are virtualized into
    /// LocalCache, so use the real user profile folder instead.
    /// </summary>
    private static string SafeWorkingDirectory
    {
        get
        {
            if (PackageHelper.IsPackaged)
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return !string.IsNullOrWhiteSpace(profile) && Directory.Exists(profile)
                    ? profile
                    : Environment.SystemDirectory;
            }
            return Path.GetDirectoryName(ExePath) ?? AppContext.BaseDirectory;
        }
    }

    public static bool TaskExists(string name) => RunSchtasks($"/Query /TN \"{name}\"", out _) == 0;

    public static bool IsTaskPointingToCurrentExe(string name)
    {
        if (RunSchtasks($"/Query /TN \"{name}\" /XML", out string xml) != 0 || string.IsNullOrWhiteSpace(xml))
        {
            return false;
        }
        string expectedExe = Esc(ExePath);
        string expectedDir = Esc(SafeWorkingDirectory);
        bool cmdMatch = xml.Contains($"<Command>{expectedExe}</Command>", StringComparison.OrdinalIgnoreCase) ||
                        xml.Contains($"<Command>\"{expectedExe}\"</Command>", StringComparison.OrdinalIgnoreCase);
        bool dirMatch = xml.Contains($"<WorkingDirectory>{expectedDir}</WorkingDirectory>", StringComparison.OrdinalIgnoreCase);
        return cmdMatch && dirMatch;
    }

    public static bool InstallMainTask(out string? error)
    {
        string user = Esc(WindowsIdentity.GetCurrent().Name);
        string Evt(string provider, int id) =>
            "<EventTrigger><Enabled>true</Enabled><Subscription>" +
            Esc($"<QueryList><Query Id=\"0\" Path=\"System\"><Select Path=\"System\">*[System[Provider[@Name='{provider}'] and EventID={id}]]</Select></Query></QueryList>") +
            "</Subscription></EventTrigger>";

        string triggers =
            $"<LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT2S</Delay></LogonTrigger>" +
            Evt("Microsoft-Windows-Power-Troubleshooter", 1) +
            Evt("Microsoft-Windows-Kernel-Power", 107) +
            Evt("Microsoft-Windows-Kernel-Power", 507);

        string desc = I18n.T(
            "Adjusts laptop display brightness from webcam ambient light at logon and on wake from Sleep / Modern Standby / Hibernate.",
            "Oturum açılışında ve Uyku / Modern Standby / Hazırda Bekleme'den uyanışta webcam ile ortam ışığını ölçüp ekran parlaklığını ayarlar.");

        return CreateTask(MainTaskName, BuildXml(desc, triggers, "--auto", disallowOnBattery: false), out error);
    }

    /// <summary>Creates, updates, or removes the periodic task according to config.</summary>
    public static bool ApplyPeriodicTask(AppConfig cfg, out string? error)
    {
        error = null;
        if (!cfg.PeriodicEnabled)
        {
            return !TaskExists(PeriodicTaskName) || DeleteTask(PeriodicTaskName, out error);
        }

        string start = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-dd'T'HH:mm:ss");
        string triggers =
            "<TimeTrigger>" +
            $"<Repetition><Interval>PT{cfg.PeriodicIntervalMinutes}M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>" +
            $"<StartBoundary>{start}</StartBoundary><Enabled>true</Enabled>" +
            "</TimeTrigger>";

        string desc = I18n.T(
            $"Re-measures ambient light every {cfg.PeriodicIntervalMinutes} min and adjusts display brightness.",
            $"Her {cfg.PeriodicIntervalMinutes} dakikada bir ortam ışığını yeniden ölçüp ekran parlaklığını ayarlar.");

        return CreateTask(PeriodicTaskName, BuildXml(desc, triggers, "--periodic", cfg.PeriodicPauseOnBattery), out error);
    }

    public static bool DeleteTask(string name, out string? error)
    {
        int code = RunSchtasks($"/Delete /TN \"{name}\" /F", out string output);
        error = code == 0 ? null : output.Trim();
        return code == 0;
    }

    public static bool CreateHotkeyShortcut(string hotkey, out string? shortcutPath, out string? error)
    {
        shortcutPath = null;
        error = null;
        try
        {
            string exe = ExePath;
            string workDir = SafeWorkingDirectory;

            // Inside MSIX (Microsoft Store), %APPDATA%\Microsoft\Windows\Start Menu\Programs is
            // virtualized into LocalCache\Roaming where Explorer never sees .lnk hotkeys.
            // Desktop is unvirtualized in MSIX AND Explorer natively registers .lnk hotkeys there.
            string targetFolder = PackageHelper.IsPackaged
                ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                : Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            string fileName = I18n.IsTr
                ? "AutoCamBrightness — Parlaklığı Ayarla.lnk"
                : "AutoCamBrightness — Adjust Now.lnk";
            string fullPath = Path.Combine(targetFolder, fileName);

            Type? wshType = Type.GetTypeFromProgID("WScript.Shell");
            if (wshType is null)
            {
                error = "WScript.Shell unavailable.";
                return false;
            }

            string bundledIco = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            string iconLocation = File.Exists(bundledIco)
                ? bundledIco + ",0"
                : (File.Exists(exe) && !PackageHelper.IsPackaged
                    ? exe + ",0"
                    : Path.Combine(Environment.SystemDirectory, "imageres.dll") + ",109");

            dynamic wsh = Activator.CreateInstance(wshType)!;
            dynamic sc = wsh.CreateShortcut(fullPath);
            sc.TargetPath = exe;
            sc.Arguments = "--now";
            sc.WorkingDirectory = workDir;
            sc.Description = I18n.T(
                "Silently measures ambient light via webcam and adjusts display brightness (Ctrl+Alt+B)",
                "Webcam ile ortam ışığını ölçerek ekran parlaklığını penceresiz ayarlar (Ctrl+Alt+B)");
            sc.Hotkey = hotkey;
            sc.IconLocation = iconLocation;
            sc.Save();

            shortcutPath = fullPath;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool CreateTask(string name, string xml, out string? error)
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"{name}-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            int code = RunSchtasks($"/Create /TN \"{name}\" /XML \"{tmp}\" /F", out string output);
            error = code == 0 ? null : output.Trim();
            return code == 0;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    private static string BuildXml(string description, string triggersXml, string arguments, bool disallowOnBattery)
    {
        string sid = WindowsIdentity.GetCurrent().User!.Value;
        string exe = ExePath;
        string workDir = SafeWorkingDirectory;
        string battery = disallowOnBattery ? "true" : "false";

        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>{Esc(description)}</Description></RegistrationInfo>
  <Triggers>{triggersXml}</Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>{sid}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>{battery}</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{Esc(exe)}</Command>
      <Arguments>{arguments}</Arguments>
      <WorkingDirectory>{Esc(workDir)}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
""";
    }

    private static int RunSchtasks(string args, out string output)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi)!;
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            output = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            output = ex.Message;
            return -1;
        }
    }
}
