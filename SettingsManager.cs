using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace PCWattWidget;

public enum TaskbarDisplayMode
{
    CompactPower = 0,   // Ringkas label pendek
    TotalOnly = 1,      // Super ringkas: Total saja
    Full = 2            // Lengkap: label penuh
}

public enum WidgetThemeMode
{
    Auto = 0,
    Dark = 1,
    Light = 2,
    Glass = 3
}

public sealed class HotkeyBinding
{
    public uint Modifiers { get; set; } // 1=Alt, 2=Ctrl, 4=Shift, 8=Win
    public uint VirtualKey { get; set; }

    public bool IsEnabled => VirtualKey != 0;

    public string ToDisplayString()
    {
        if (!IsEnabled) return "Tidak disetel";

        var parts = new List<string>();
        if ((Modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((Modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((Modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((Modifiers & 0x0008) != 0) parts.Add("Win");

        var key = System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)VirtualKey);
        parts.Add(FormatKeyName(key));
        return string.Join(" + ", parts);
    }

    private static string FormatKeyName(System.Windows.Input.Key key) => key switch
    {
        >= System.Windows.Input.Key.D0 and <= System.Windows.Input.Key.D9 => ((int)(key - System.Windows.Input.Key.D0)).ToString(),
        System.Windows.Input.Key.Oem3 => "`",
        System.Windows.Input.Key.OemMinus => "-",
        System.Windows.Input.Key.OemPlus => "=",
        _ => key.ToString()
    };
}

public sealed class WidgetSettings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? FloatingLeft { get; set; }
    public double? FloatingTop { get; set; }
    public bool ShowFloatingCard { get; set; } = true;
    public bool FloatingCardClickThrough { get; set; } = false;
    public double FloatingOpacity { get; set; } = 0.86;

    // RTSS In-Game OSD
    public bool EnableRtssOsd { get; set; } = true;
    public bool AutoLaunchRtss { get; set; } = true;
    public bool RtssCompactSingleLine { get; set; } = false;
    public bool RtssUseColors { get; set; } = true;
    public bool HasAppliedDefaultRtssPreset { get; set; } = false;
    public List<string> RtssSensorIds { get; set; } = new();

    // Hotkeys
    public HotkeyBinding HotkeyRtssOsd { get; set; } = new() { Modifiers = 0x0006, VirtualKey = 0x4F };       // Ctrl+Shift+O
    public HotkeyBinding HotkeyFloatingCard { get; set; } = new() { Modifiers = 0x0006, VirtualKey = 0x57 };  // Ctrl+Shift+W
    public HotkeyBinding HotkeyClickThrough { get; set; } = new() { Modifiers = 0x0006, VirtualKey = 0x4C };  // Ctrl+Shift+L
    public HotkeyBinding HotkeyCsvLog { get; set; } = new() { Modifiers = 0x0006, VirtualKey = 0x52 };        // Ctrl+Shift+R

    // Taskbar & Display
    public int UpdateIntervalMs { get; set; } = 1000;
    public bool DockToTaskbar { get; set; } = true;
    public bool AlwaysOnTop { get; set; } = true;
    public TaskbarDisplayMode TaskbarMode { get; set; } = TaskbarDisplayMode.CompactPower;
    public WidgetThemeMode ThemeMode { get; set; } = WidgetThemeMode.Auto;
    public double TaskbarFontSize { get; set; } = 11.0;
    public bool ShowMiniBar { get; set; } = true;
    public DataSourceMode DataSource { get; set; } = DataSourceMode.Hybrid;
    public List<string> PinnedTaskbarSensorIds { get; set; } = new();
    public List<string> DetailCustomSensorIds { get; set; } = new();
    public List<string> LogSensorIds { get; set; } = new();
    public double Opacity { get; set; } = 0.95;

    // Electricity & PSU Estimation
    public double TariffPerKwhRp { get; set; } = 1445.0; // PLN R1 1300VA+ default
    public bool IncludePsuOverheadEstimate { get; set; } = true;
    public double SystemOverheadWatts { get; set; } = 25.0;
    public double PsuEfficiencyPercent { get; set; } = 88.0;
    public double ExternalPeripheralsWatts { get; set; } = 35.0; // Monitor + Speaker (direct to wall)

    // Thermal & Power Alerts
    public bool EnableAlerts { get; set; } = true;
    public double AlertSsdTempC { get; set; } = 68.0;
    public double AlertCpuGpuTempC { get; set; } = 85.0;
    public double AlertMaxWatts { get; set; } = 400.0;
}

public static class SettingsManager
{
    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "PCWattWidget";
    private const string ScheduledTaskName = "PCWattWidget_AdminAutoStart";

    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PCWattWidget"
    );

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static WidgetSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<WidgetSettings>(json) ?? new WidgetSettings();
                s.PinnedTaskbarSensorIds ??= new List<string>();
                s.DetailCustomSensorIds ??= new List<string>();
                s.RtssSensorIds ??= new List<string>();
                s.LogSensorIds ??= new List<string>();
                s.HotkeyRtssOsd ??= new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x4F };
                s.HotkeyFloatingCard ??= new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x57 };
                s.HotkeyClickThrough ??= new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x4C };
                s.HotkeyCsvLog ??= new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x52 };
                return s;
            }
        }
        catch { }

        return new WidgetSettings();
    }

    private static readonly object SaveLock = new();
    private static bool _cachedLightTheme;
    private static DateTime _lastThemeCheckUtc = DateTime.MinValue;

    public static void Save(WidgetSettings settings)
    {
        try
        {
            lock (SaveLock)
            {
                Directory.CreateDirectory(SettingsDir);
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                string tmpPath = SettingsPath + ".tmp";
                File.WriteAllText(tmpPath, json);
                File.Move(tmpPath, SettingsPath, overwrite: true);
            }
        }
        catch { }
    }

    public static bool IsWindowsLightTheme()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastThemeCheckUtc).TotalSeconds < 2.0)
        {
            return _cachedLightTheme;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
            _cachedLightTheme = key?.GetValue("SystemUsesLightTheme") is int val && val == 1;
        }
        catch
        {
            _cachedLightTheme = false;
        }

        _lastThemeCheckUtc = now;
        return _cachedLightTheme;
    }

    public static bool IsAdminTaskStartupEnabled()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Query /TN \"{ScheduledTaskName}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            p?.WaitForExit(2000);
            return p?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void EnsureAdminTaskPointsToCurrentExe(bool isAdministrator)
    {
        if (!isAdministrator || !IsAdminTaskStartupEnabled()) return;

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Query /TN \"{ScheduledTaskName}\" /V /FO CSV",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            string output = p?.StandardOutput.ReadToEnd() ?? "";
            p?.WaitForExit(2000);

            // CSV format never wraps long paths across lines
            if (!output.Contains(exePath, StringComparison.OrdinalIgnoreCase))
            {
                SetStartupEnabled(true, isAdministrator: true);
            }
        }
        catch { }
    }

    public static bool IsStartupEnabled()
    {
        if (IsAdminTaskStartupEnabled()) return true;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false);
            return key?.GetValue(AppRegistryName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetStartupEnabled(bool enabled, bool isAdministrator)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return false;

        if (isAdministrator)
        {
            // Clean up legacy Registry Run entry so we never launch duplicate instances
            DeleteRegistryRun();

            if (enabled)
            {
                // Create Highest-Privilege Task Scheduler logon task (auto-starts as Admin without UAC!)
                string args = $"/Create /TN \"{ScheduledTaskName}\" /TR \"\\\"{exePath}\\\"\" /SC ONLOGON /RL HIGHEST /F";
                return RunSchtasks(args);
            }
            else
            {
                RunSchtasks($"/Delete /TN \"{ScheduledTaskName}\" /F");
                return true;
            }
        }
        else
        {
            // Standard user fallback via Registry Run
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true);
                if (key == null) return false;

                if (enabled) key.SetValue(AppRegistryName, $"\"{exePath}\"");
                else key.DeleteValue(AppRegistryName, false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static void DeleteRegistryRun()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true);
            key?.DeleteValue(AppRegistryName, false);
        }
        catch { }
    }

    private static bool RunSchtasks(string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            p?.WaitForExit(3000);
            return p?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
