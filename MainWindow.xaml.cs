using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace PCWattWidget;

public partial class MainWindow : Window
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyToggleFloating = 9001;
    private const int HotkeyToggleClickThrough = 9002;
    private const int HotkeyToggleRtssOsd = 9003;
    private const int HotkeyToggleCsvLog = 9004;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HardwareMonitorService _monitor = new();
    private readonly RtssOsdBridge _rtssBridge = new();
    private readonly EnergyTracker _energyTracker = new();
    private readonly SessionLogger _csvLogger = new();
    private readonly WidgetSettings _settings;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _fullscreenTimer;
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _trayMenu;
    private readonly DetailFlyoutWindow _flyout;
    private readonly FloatingCardWindow _floatingCard;
    private SensorPickerWindow? _pickerWindow;
    private HotkeySettingsWindow? _hotkeyWindow;
    private PreferencesWindow? _prefsWindow;

    private readonly WinForms.ToolStripMenuItem _showMiniBarItem;
    private readonly WinForms.ToolStripMenuItem _showFloatingCardItem;
    private readonly WinForms.ToolStripMenuItem _clickThroughItem;
    private readonly WinForms.ToolStripMenuItem _rtssOsdItem;
    private readonly WinForms.ToolStripMenuItem _csvLogItem;
    private readonly WinForms.ToolStripMenuItem _dockToTaskbarItem;
    private readonly WinForms.ToolStripMenuItem _alwaysOnTopItem;
    private readonly WinForms.ToolStripMenuItem _tbCompactPowerItem;
    private readonly WinForms.ToolStripMenuItem _tbTotalOnlyItem;
    private readonly WinForms.ToolStripMenuItem _tbFullItem;
    private readonly WinForms.ToolStripMenuItem _srcHybridItem;
    private readonly WinForms.ToolStripMenuItem _srcLhmItem;
    private readonly WinForms.ToolStripMenuItem _srcAbItem;
    private readonly WinForms.ToolStripMenuItem _startupItem;

    private readonly List<double> _wattHistory = new(64);
    private readonly Dictionary<string, DateTime> _alertCooldowns = new(StringComparer.OrdinalIgnoreCase);

    private static readonly System.Windows.Media.FontFamily SegoeUiFont = new("Segoe UI");
    private static readonly SolidColorBrush BrushTextLight = Freeze(System.Windows.Media.Color.FromRgb(24, 24, 27));
    private static readonly SolidColorBrush BrushValDark = Freeze(System.Windows.Media.Color.FromRgb(228, 228, 231));
    private static readonly SolidColorBrush BrushLabelLight = Freeze(System.Windows.Media.Color.FromRgb(82, 82, 91));
    private static readonly SolidColorBrush BrushLabelDark = Freeze(System.Windows.Media.Color.FromRgb(161, 161, 170));
    private static readonly SolidColorBrush BrushDividerLight = Freeze(System.Windows.Media.Color.FromArgb(40, 0, 0, 0));
    private static readonly SolidColorBrush BrushDividerDark = Freeze(System.Windows.Media.Color.FromArgb(40, 255, 255, 255));
    private static readonly SolidColorBrush BrushAccentSlate = Freeze(System.Windows.Media.Color.FromRgb(148, 163, 184));
    private static readonly SolidColorBrush BrushAccentRed = Freeze(System.Windows.Media.Color.FromRgb(248, 113, 113));
    private static readonly SolidColorBrush BrushAccentAmber = Freeze(System.Windows.Media.Color.FromRgb(251, 191, 36));
    private static readonly SolidColorBrush BrushAccentCyan = Freeze(System.Windows.Media.Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush BrushAccentGreen = Freeze(System.Windows.Media.Color.FromRgb(52, 211, 153));
    private static readonly SolidColorBrush BrushReadLight = Freeze(System.Windows.Media.Color.FromRgb(2, 132, 199));
    private static readonly SolidColorBrush BrushReadDark = Freeze(System.Windows.Media.Color.FromRgb(125, 211, 252));
    private static readonly SolidColorBrush BrushWriteLight = Freeze(System.Windows.Media.Color.FromRgb(202, 138, 4));
    private static readonly SolidColorBrush BrushWriteDark = Freeze(System.Windows.Media.Color.FromRgb(253, 224, 71));
    private static readonly SolidColorBrush BrushAlertBorder = Freeze(System.Windows.Media.Color.FromArgb(0x99, 0xF8, 0x71, 0x71));
    private static readonly SolidColorBrush BrushHoverBgLight = Freeze(System.Windows.Media.Color.FromArgb(0x14, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushHoverBgDark = Freeze(System.Windows.Media.Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushHoverBorderLight = Freeze(System.Windows.Media.Color.FromArgb(0x18, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushHoverBorderDark = Freeze(System.Windows.Media.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushFloatBgLight = Freeze(System.Windows.Media.Color.FromArgb(0xEE, 0xF4, 0xF4, 0xF6));
    private static readonly SolidColorBrush BrushFloatBgGlass = Freeze(System.Windows.Media.Color.FromArgb(0xA8, 0x10, 0x12, 0x18));
    private static readonly SolidColorBrush BrushFloatBgDark = Freeze(System.Windows.Media.Color.FromArgb(0xE8, 0x18, 0x18, 0x1B));
    private static readonly SolidColorBrush BrushFloatBorderLight = Freeze(System.Windows.Media.Color.FromArgb(0x30, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushFloatBorderDark = Freeze(System.Windows.Media.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    private static SolidColorBrush Freeze(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private Icon? _currentTrayIcon;
    private int _lastTrayRoundedWatts = int.MinValue;
    private bool _lastTrayConnected;
    private string _lastTrayTooltip = "";
    private bool _isAdminStartupEnabled;
    private double _peakWatts;
    private double _sumWatts;
    private long _sampleCount;
    private bool _hiddenByFullscreen;
    private bool _isPolling;
    private bool _isDisposed;
    private MonitorSnapshot? _lastSnapshot;
    private LiveGameStats _lastGameStats = new(false, "", 0, 0, 0);
    private EnergyStats? _lastEnergy;
    private string? _activeAlert;

    public MainWindow()
    {
        InitializeComponent();

        _settings = SettingsManager.Load();
        Topmost = _settings.DockToTaskbar || _settings.AlwaysOnTop;
        Opacity = _settings.DockToTaskbar ? 1.0 : Math.Clamp(_settings.Opacity, 0.5, 1.0);

        // Initialize dedicated flyout window
        _flyout = new DetailFlyoutWindow();
        _flyout.ResetRequested += ResetStats;
        _flyout.ElevateRequested += () => ((App)System.Windows.Application.Current).RestartAsAdministrator();
        _flyout.OpenPickerRequested += OpenSensorPicker;
        _flyout.OpenPreferencesRequested += OpenPreferences;
        _flyout.FlyoutHidden += () =>
        {
            ExpandChevron.Text = "▴";
            if (_settings.DockToTaskbar && !PillBorder.IsMouseOver)
            {
                PillBorder.Background = System.Windows.Media.Brushes.Transparent;
                PillBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
            }
        };

        // Initialize Floating Card (Version 1 / Game HUD)
        _floatingCard = new FloatingCardWindow(_settings, pos => _trayMenu?.Show(pos));

        // Build shared context menu for System Tray & Mini Bar right-click
        _trayMenu = new WinForms.ContextMenuStrip();

        var pickerMenuItem = new WinForms.ToolStripMenuItem("Pilih Sensor LibreHardwareMonitor (Taskbar / Detail / RTSS)...");
        pickerMenuItem.Click += (_, _) => Dispatcher.Invoke(OpenSensorPicker);

        var prefsMenuItem = new WinForms.ToolStripMenuItem("Pengaturan Lengkap (Listrik, RTSS, Alert, Tema)...");
        prefsMenuItem.Click += (_, _) => Dispatcher.Invoke(OpenPreferences);

        var hotkeyMenuItem = new WinForms.ToolStripMenuItem("Atur Hotkey Global...");
        hotkeyMenuItem.Click += (_, _) => Dispatcher.Invoke(OpenHotkeySettings);

        _showMiniBarItem = new WinForms.ToolStripMenuItem("Tampilkan Taskbar Mini Bar (Versi 3)")
        {
            CheckOnClick = true,
            Checked = _settings.ShowMiniBar
        };
        _showMiniBarItem.Click += (_, _) => ToggleMiniBar(_showMiniBarItem.Checked);

        _showFloatingCardItem = new WinForms.ToolStripMenuItem("Tampilkan Floating Card — Versi 1")
        {
            CheckOnClick = true,
            Checked = _settings.ShowFloatingCard
        };
        _showFloatingCardItem.Click += (_, _) => ToggleFloatingCard(_showFloatingCardItem.Checked);

        _clickThroughItem = new WinForms.ToolStripMenuItem("Kunci Tembus Klik / Game HUD")
        {
            CheckOnClick = true,
            Checked = _settings.FloatingCardClickThrough
        };
        _clickThroughItem.Click += (_, _) => ToggleFloatingClickThrough(_clickThroughItem.Checked);

        _rtssOsdItem = new WinForms.ToolStripMenuItem("RTSS In-Game OSD (Aman G-Sync)")
        {
            CheckOnClick = true,
            Checked = _settings.EnableRtssOsd
        };
        _rtssOsdItem.Click += (_, _) =>
        {
            _settings.EnableRtssOsd = _rtssOsdItem.Checked;
            SettingsManager.Save(_settings);
            if (!_settings.EnableRtssOsd) _rtssBridge.ClearOsd();
            else
            {
                if (_settings.AutoLaunchRtss) _rtssBridge.EnsureRtssRunningIfInstalled();
                if (_lastSnapshot != null) _rtssBridge.UpdateOsd(_lastSnapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
            }
        };

        _csvLogItem = new WinForms.ToolStripMenuItem("🔴 Mulai Rekam Log CSV");
        _csvLogItem.Click += (_, _) => ToggleCsvLogging();

        var openLogsItem = new WinForms.ToolStripMenuItem("Buka Folder Log CSV");
        openLogsItem.Click += (_, _) =>
        {
            try
            {
                System.IO.Directory.CreateDirectory(SessionLogger.LogsDirectory);
                using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = SessionLogger.LogsDirectory,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _notifyIcon?.ShowBalloonTip(4000, "Gagal Membuka Folder Log", ex.Message, WinForms.ToolTipIcon.Error);
            }
        };

        _dockToTaskbarItem = new WinForms.ToolStripMenuItem("Tempel di Taskbar (Dock)")
        {
            CheckOnClick = true,
            Checked = _settings.DockToTaskbar
        };
        _dockToTaskbarItem.Click += (_, _) =>
        {
            _settings.DockToTaskbar = _dockToTaskbarItem.Checked;
            SettingsManager.Save(_settings);
            ApplyVisualMode();
        };

        _alwaysOnTopItem = new WinForms.ToolStripMenuItem("Selalu di Atas (Mode Floating)")
        {
            CheckOnClick = true,
            Checked = _settings.AlwaysOnTop
        };
        _alwaysOnTopItem.Click += (_, _) =>
        {
            _settings.AlwaysOnTop = _alwaysOnTopItem.Checked;
            if (!_settings.DockToTaskbar) Topmost = _settings.AlwaysOnTop;
            SettingsManager.Save(_settings);
        };

        var taskbarModeMenu = new WinForms.ToolStripMenuItem("Tampilan Taskbar");
        _tbCompactPowerItem = new WinForms.ToolStripMenuItem("Ringkas (Label Pendek — hemat taskbar)");
        _tbTotalOnlyItem = new WinForms.ToolStripMenuItem("Super Ringkas (Total Watt saja)");
        _tbFullItem = new WinForms.ToolStripMenuItem("Lengkap (Label Penuh)");

        _tbCompactPowerItem.Click += (_, _) => SetTaskbarMode(TaskbarDisplayMode.CompactPower);
        _tbTotalOnlyItem.Click += (_, _) => SetTaskbarMode(TaskbarDisplayMode.TotalOnly);
        _tbFullItem.Click += (_, _) => SetTaskbarMode(TaskbarDisplayMode.Full);

        taskbarModeMenu.DropDownItems.Add(_tbCompactPowerItem);
        taskbarModeMenu.DropDownItems.Add(_tbTotalOnlyItem);
        taskbarModeMenu.DropDownItems.Add(_tbFullItem);
        SyncTaskbarModeChecks();

        var sourceMenu = new WinForms.ToolStripMenuItem("Sumber Data Sensor");
        _srcHybridItem = new WinForms.ToolStripMenuItem("Hybrid (LHM + Afterburner)");
        _srcLhmItem = new WinForms.ToolStripMenuItem("LibreHardwareMonitor saja");
        _srcAbItem = new WinForms.ToolStripMenuItem("MSI Afterburner saja");

        _srcHybridItem.Click += (_, _) => SetDataSource(DataSourceMode.Hybrid);
        _srcLhmItem.Click += (_, _) => SetDataSource(DataSourceMode.LibreHardwareMonitorOnly);
        _srcAbItem.Click += (_, _) => SetDataSource(DataSourceMode.AfterburnerOnly);

        sourceMenu.DropDownItems.Add(_srcHybridItem);
        sourceMenu.DropDownItems.Add(_srcLhmItem);
        sourceMenu.DropDownItems.Add(_srcAbItem);
        SyncSourceChecks();

        var resetPeakItem = new WinForms.ToolStripMenuItem("Reset Peak & Sesi");
        resetPeakItem.Click += (_, _) => ResetStats();

        var resetPosItem = new WinForms.ToolStripMenuItem("Reset Posisi (Taskbar & Floating Card)");
        resetPosItem.Click += (_, _) =>
        {
            if (_settings.DockToTaskbar) TaskbarDockHelper.DockToTaskbar(this);
            else { PositionBottomRight(); SavePosition(); }
            _floatingCard.ResetPosition();
        };

        string startupLabel = _monitor.IsAdministrator
            ? "Auto-Start Mode Admin (Tanpa UAC)"
            : "Jalankan saat Windows Start";
        _isAdminStartupEnabled = SettingsManager.IsAdminTaskStartupEnabled();
        _startupItem = new WinForms.ToolStripMenuItem(startupLabel)
        {
            CheckOnClick = true,
            Checked = _isAdminStartupEnabled || SettingsManager.IsStartupEnabled()
        };
        _startupItem.Click += (_, _) =>
        {
            bool ok = SettingsManager.SetStartupEnabled(_startupItem.Checked, _monitor.IsAdministrator);
            _isAdminStartupEnabled = SettingsManager.IsAdminTaskStartupEnabled();
            if (!ok) _startupItem.Checked = _isAdminStartupEnabled || SettingsManager.IsStartupEnabled();
        };

        var exitItem = new WinForms.ToolStripMenuItem("Keluar");
        exitItem.Click += (_, _) => System.Windows.Application.Current.Shutdown();

        _trayMenu.Items.Add(pickerMenuItem);
        _trayMenu.Items.Add(prefsMenuItem);
        _trayMenu.Items.Add(hotkeyMenuItem);
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        _trayMenu.Items.Add(_showMiniBarItem);
        _trayMenu.Items.Add(_showFloatingCardItem);
        _trayMenu.Items.Add(_clickThroughItem);
        _trayMenu.Items.Add(_rtssOsdItem);
        _trayMenu.Items.Add(_csvLogItem);
        _trayMenu.Items.Add(openLogsItem);
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        _trayMenu.Items.Add(_dockToTaskbarItem);
        _trayMenu.Items.Add(_alwaysOnTopItem);
        _trayMenu.Items.Add(taskbarModeMenu);
        _trayMenu.Items.Add(sourceMenu);
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());

        if (!_monitor.IsAdministrator)
        {
            var elevateItem = new WinForms.ToolStripMenuItem("Jalankan sebagai Admin (Sensor Lengkap + Auto-Start Admin)");
            elevateItem.Click += (_, _) => ((App)System.Windows.Application.Current).RestartAsAdministrator();
            _trayMenu.Items.Add(elevateItem);
        }

        _trayMenu.Items.Add(resetPeakItem);
        _trayMenu.Items.Add(resetPosItem);
        _trayMenu.Items.Add(_startupItem);
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        _trayMenu.Items.Add(exitItem);

        // Initialize System Tray NotifyIcon
        _currentTrayIcon = TrayIconHelper.CreateWattIcon(0, false);
        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _currentTrayIcon,
            Text = "PC Watt Mini Bar",
            Visible = true,
            ContextMenuStrip = _trayMenu
        };
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == WinForms.MouseButtons.Left)
            {
                Dispatcher.Invoke(() =>
                {
                    bool nextState = !_settings.ShowMiniBar;
                    _showMiniBarItem.Checked = nextState;
                    ToggleMiniBar(nextState);
                });
            }
        };

        SourceInitialized += (_, _) =>
        {
            TaskbarDockHelper.ApplyToolWindowStyle(this, noActivate: true);
            if (_settings.DockToTaskbar)
            {
                TaskbarDockHelper.AttachToTaskbarOwner(this);
            }

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
                ReloadHotkeys();
            }
        };
        Loaded += (_, _) =>
        {
            ApplyVisualMode();
            SettingsManager.EnsureAdminTaskPointsToCurrentExe(_monitor.IsAdministrator);

            if (_settings.EnableRtssOsd && _settings.AutoLaunchRtss)
            {
                _rtssBridge.EnsureRtssRunningIfInstalled();

                // Retry after 5s and 15s in case Windows logon shell was still initializing
                _ = Task.Delay(5000).ContinueWith(_ =>
                {
                    if (!_isDisposed && _settings.EnableRtssOsd && _settings.AutoLaunchRtss && !_rtssBridge.IsRtssRunning())
                    {
                        _rtssBridge.EnsureRtssRunningIfInstalled();
                    }
                });
                _ = Task.Delay(15000).ContinueWith(_ =>
                {
                    if (!_isDisposed && _settings.EnableRtssOsd && _settings.AutoLaunchRtss && !_rtssBridge.IsRtssRunning())
                    {
                        _rtssBridge.EnsureRtssRunningIfInstalled();
                    }
                });
            }
            if (_settings.ShowFloatingCard)
            {
                _floatingCard.Show();
                _floatingCard.ApplyGameHudStyles();
            }
        };
        SizeChanged += (_, _) =>
        {
            if (_settings.DockToTaskbar && IsVisible)
            {
                TaskbarDockHelper.DockToTaskbar(this);
            }
        };

        if (_settings.ShowMiniBar)
        {
            Show();
        }

        // Fast 250ms fullscreen watcher so the taskbar bar hides immediately over games
        _fullscreenTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _fullscreenTimer.Tick += (_, _) => CheckFullscreenVisibility();
        _fullscreenTimer.Start();

        // Poll sensors at configurable interval (200ms - 5000ms) asynchronously
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.UpdateIntervalMs, 200, 5000))
        };
        _timer.Tick += async (_, _) => await UpdateReadingsAsync();
        _timer.Start();

        _ = UpdateReadingsAsync();
    }

    private void OpenSensorPicker()
    {
        if (_pickerWindow is { IsVisible: true })
        {
            _pickerWindow.Activate();
            return;
        }

        var sensors = _lastSnapshot?.AllLhmSensors ?? Array.Empty<CustomSensorItem>();
        _pickerWindow = new SensorPickerWindow(_settings, sensors, () =>
        {
            if (_lastSnapshot != null)
            {
                RenderSnapshot(_lastSnapshot);
                if (_settings.EnableRtssOsd) _rtssBridge.UpdateOsd(_lastSnapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
            }
            if (_settings.DockToTaskbar && IsVisible) TaskbarDockHelper.DockToTaskbar(this);
        });
        _pickerWindow.Closed += (_, _) => _pickerWindow = null;
        _pickerWindow.Show();
        _pickerWindow.Activate();
    }

    private void OpenPreferences()
    {
        if (_prefsWindow is { IsVisible: true })
        {
            _prefsWindow.Activate();
            return;
        }

        _prefsWindow = new PreferencesWindow(
            _settings,
            onSaved: () =>
            {
                _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.UpdateIntervalMs, 200, 5000));
                _rtssOsdItem.Checked = _settings.EnableRtssOsd;
                SyncTaskbarModeChecks();
                SyncSourceChecks();
                if (!_settings.EnableRtssOsd) _rtssBridge.ClearOsd();
                else if (_settings.AutoLaunchRtss) _rtssBridge.EnsureRtssRunningIfInstalled();
                ReloadHotkeys();
                ApplyVisualMode();
                if (_lastSnapshot != null)
                {
                    RenderSnapshot(_lastSnapshot);
                    if (_settings.EnableRtssOsd) _rtssBridge.UpdateOsd(_lastSnapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
                }
            },
            onResetTodayEnergy: () =>
            {
                _energyTracker.ResetToday();
                if (_lastSnapshot != null)
                {
                    _lastEnergy = _energyTracker.RecordSample(_lastSnapshot.TotalWatts, _settings);
                    RenderSnapshot(_lastSnapshot);
                }
            });
        _prefsWindow.Closed += (_, _) => _prefsWindow = null;
        _prefsWindow.Show();
        _prefsWindow.Activate();
    }

    private void OpenHotkeySettings()
    {
        if (_hotkeyWindow is { IsVisible: true })
        {
            _hotkeyWindow.Activate();
            return;
        }

        _hotkeyWindow = new HotkeySettingsWindow(_settings, () =>
        {
            ReloadHotkeys(warnOnFailure: true);
            _floatingCard.ApplyGameHudStyles();
        });
        _hotkeyWindow.Closed += (_, _) => _hotkeyWindow = null;
        _hotkeyWindow.Show();
        _hotkeyWindow.Activate();
    }

    private void ReloadHotkeys(bool warnOnFailure = false)
    {
        var failed = new List<string>();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(hwnd, HotkeyToggleFloating);
            UnregisterHotKey(hwnd, HotkeyToggleClickThrough);
            UnregisterHotKey(hwnd, HotkeyToggleRtssOsd);
            UnregisterHotKey(hwnd, HotkeyToggleCsvLog);

            if (_settings.HotkeyFloatingCard.IsEnabled &&
                !RegisterHotKey(hwnd, HotkeyToggleFloating, _settings.HotkeyFloatingCard.Modifiers, _settings.HotkeyFloatingCard.VirtualKey))
                failed.Add($"Floating Card ({_settings.HotkeyFloatingCard.ToDisplayString()})");

            if (_settings.HotkeyClickThrough.IsEnabled &&
                !RegisterHotKey(hwnd, HotkeyToggleClickThrough, _settings.HotkeyClickThrough.Modifiers, _settings.HotkeyClickThrough.VirtualKey))
                failed.Add($"Kunci Tembus Klik ({_settings.HotkeyClickThrough.ToDisplayString()})");

            if (_settings.HotkeyRtssOsd.IsEnabled &&
                !RegisterHotKey(hwnd, HotkeyToggleRtssOsd, _settings.HotkeyRtssOsd.Modifiers, _settings.HotkeyRtssOsd.VirtualKey))
                failed.Add($"RTSS OSD ({_settings.HotkeyRtssOsd.ToDisplayString()})");

            if (_settings.HotkeyCsvLog.IsEnabled &&
                !RegisterHotKey(hwnd, HotkeyToggleCsvLog, _settings.HotkeyCsvLog.Modifiers, _settings.HotkeyCsvLog.VirtualKey))
                failed.Add($"Rekam Log CSV ({_settings.HotkeyCsvLog.ToDisplayString()})");
        }

        string hkFloat = _settings.HotkeyFloatingCard.IsEnabled ? $" ({_settings.HotkeyFloatingCard.ToDisplayString()})" : "";
        string hkLock = _settings.HotkeyClickThrough.IsEnabled ? $" ({_settings.HotkeyClickThrough.ToDisplayString()})" : "";
        string hkRtss = _settings.HotkeyRtssOsd.IsEnabled ? $" ({_settings.HotkeyRtssOsd.ToDisplayString()})" : "";

        _showFloatingCardItem.Text = $"Tampilkan Floating Card — Versi 1{hkFloat}";
        _clickThroughItem.Text = $"Kunci Tembus Klik / Game HUD{hkLock}";
        _rtssOsdItem.Text = $"RTSS In-Game OSD (Aman G-Sync){hkRtss}";
        UpdateCsvMenuLabel();

        if (warnOnFailure && failed.Count > 0)
        {
            System.Windows.MessageBox.Show(
                "Sebagian hotkey tidak dapat didaftarkan karena sedang dipakai aplikasi lain:\n• " + string.Join("\n• ", failed),
                "Hotkey Bentrok",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void SetTaskbarMode(TaskbarDisplayMode mode)
    {
        _settings.TaskbarMode = mode;
        SettingsManager.Save(_settings);
        SyncTaskbarModeChecks();
        if (_lastSnapshot != null) RenderSnapshot(_lastSnapshot);
        if (_settings.DockToTaskbar && IsVisible) TaskbarDockHelper.DockToTaskbar(this);
    }

    private void SyncTaskbarModeChecks()
    {
        _tbCompactPowerItem.Checked = _settings.TaskbarMode == TaskbarDisplayMode.CompactPower;
        _tbTotalOnlyItem.Checked = _settings.TaskbarMode == TaskbarDisplayMode.TotalOnly;
        _tbFullItem.Checked = _settings.TaskbarMode == TaskbarDisplayMode.Full;
    }

    private void SetDataSource(DataSourceMode mode)
    {
        _settings.DataSource = mode;
        SettingsManager.Save(_settings);
        SyncSourceChecks();
        _ = UpdateReadingsAsync();
    }

    private void SyncSourceChecks()
    {
        _srcHybridItem.Checked = _settings.DataSource == DataSourceMode.Hybrid;
        _srcLhmItem.Checked = _settings.DataSource == DataSourceMode.LibreHardwareMonitorOnly;
        _srcAbItem.Checked = _settings.DataSource == DataSourceMode.AfterburnerOnly;
    }

    private bool IsLightThemeActive() =>
        _settings.ThemeMode == WidgetThemeMode.Light ||
        (_settings.ThemeMode == WidgetThemeMode.Auto && SettingsManager.IsWindowsLightTheme());

    private void ApplyVisualMode()
    {
        bool isLight = IsLightThemeActive();
        double fontSize = Math.Clamp(_settings.TaskbarFontSize, 9.5, 14.0);
        TotalWattText.FontSize = fontSize + 1.0;
        TotalWattText.Foreground = isLight ? BrushTextLight : System.Windows.Media.Brushes.White;

        _flyout.ApplyTheme(_settings.ThemeMode);
        _floatingCard.ApplyGameHudStyles();

        if (_settings.DockToTaskbar)
        {
            RootGrid.Margin = new Thickness(0);
            PillBorder.Background = System.Windows.Media.Brushes.Transparent;
            PillBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
            PillBorder.CornerRadius = new CornerRadius(6);
            PillBorder.Padding = new Thickness(10, 6, 8, 6);
            PillBorder.Effect = null;
            PillBorder.Cursor = System.Windows.Input.Cursors.Hand;
            Opacity = 1.0;
            Topmost = true;
            _alwaysOnTopItem.Enabled = false;

            TaskbarDockHelper.AttachToTaskbarOwner(this);

            if (_settings.ShowMiniBar && !_hiddenByFullscreen)
            {
                if (!IsVisible) Show();
                TaskbarDockHelper.DockToTaskbar(this);
            }
        }
        else
        {
            TaskbarDockHelper.DetachFromTaskbarOwner(this);

            RootGrid.Margin = new Thickness(8);
            PillBorder.Background = isLight
                ? BrushFloatBgLight
                : _settings.ThemeMode == WidgetThemeMode.Glass
                    ? BrushFloatBgGlass
                    : BrushFloatBgDark;
            PillBorder.BorderBrush = isLight ? BrushFloatBorderLight : BrushFloatBorderDark;
            PillBorder.CornerRadius = new CornerRadius(12);
            PillBorder.Padding = new Thickness(12, 6, 10, 6);
            PillBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 2,
                Opacity = 0.45
            };
            PillBorder.Cursor = System.Windows.Input.Cursors.SizeAll;
            Opacity = Math.Clamp(_settings.Opacity, 0.5, 1.0);
            Topmost = _settings.AlwaysOnTop;
            _alwaysOnTopItem.Enabled = true;

            if (_settings.ShowMiniBar)
            {
                if (!IsVisible) Show();
                RestoreFloatingPosition();
            }
        }
    }

    private async Task UpdateReadingsAsync()
    {
        if (_isPolling || _isDisposed) return;
        _isPolling = true;

        try
        {
            var mode = _settings.DataSource;
            _lastGameStats = _rtssBridge.ReadLiveGameStats();
            var gs = _lastGameStats;
            var snapshot = await Task.Run(() => _monitor.Read(mode, gs));
            if (_isDisposed) return;
            _lastSnapshot = snapshot;

            // One-time default RTSS Afterburner preset if user hasn't picked RTSS sensors yet
            if (!_settings.HasAppliedDefaultRtssPreset && _settings.RtssSensorIds.Count == 0 && snapshot.AllLhmSensors.Count > 4)
            {
                _settings.RtssSensorIds = HardwareMonitorService.BuildAfterburnerRtssPreset(snapshot.AllLhmSensors);
                _settings.HasAppliedDefaultRtssPreset = true;
                SettingsManager.Save(_settings);
            }

            if (snapshot.Connected && snapshot.PowerSensors.Count > 0)
            {
                if (snapshot.TotalWatts > _peakWatts) _peakWatts = snapshot.TotalWatts;
                _sumWatts += snapshot.TotalWatts;
                _sampleCount++;

                _wattHistory.Add(snapshot.TotalWatts);
                if (_wattHistory.Count > 60) _wattHistory.RemoveAt(0);
            }

            _lastEnergy = _energyTracker.RecordSample(snapshot.TotalWatts, _settings);
            _activeAlert = EvaluateAlerts(snapshot);

            RenderSnapshot(snapshot);
            UpdateTrayIcon(snapshot);
            _pickerWindow?.UpdateLiveValues(snapshot.AllLhmSensors);

            if (_floatingCard.IsVisible)
            {
                var accent = GetAccentBrush(snapshot.TotalWatts, snapshot.Connected);
                _floatingCard.UpdateData(snapshot, _lastGameStats, _lastEnergy, _wattHistory, !string.IsNullOrEmpty(_activeAlert), _peakWatts, accent);
            }

            if (_csvLogger.IsRecording)
            {
                _csvLogger.WriteSample(snapshot, _lastGameStats, _lastEnergy);
                UpdateCsvMenuLabel();
            }

            if (_settings.EnableRtssOsd)
            {
                _rtssBridge.UpdateOsd(snapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
            }

            CheckFullscreenVisibility();
        }
        finally
        {
            _isPolling = false;
        }
    }

    private string? EvaluateAlerts(MonitorSnapshot snapshot)
    {
        if (!_settings.EnableAlerts || !snapshot.Connected) return null;

        var alerts = new List<string>();

        if (snapshot.TotalWatts >= _settings.AlertMaxWatts)
        {
            string msg = $"Daya tinggi: {snapshot.TotalWatts:0.0} W (batas {_settings.AlertMaxWatts:0} W)";
            alerts.Add(msg);
            NotifyAlertWithCooldown("power", "Peringatan Daya PC", msg);
        }

        foreach (var ssd in snapshot.SsdDrives)
        {
            if (ssd.TemperatureC.HasValue && ssd.TemperatureC.Value >= _settings.AlertSsdTempC)
            {
                string msg = $"Suhu SSD {ssd.ShortName}: {ssd.TemperatureC.Value:0}°C";
                alerts.Add(msg);
                NotifyAlertWithCooldown("ssd_" + ssd.ShortName, "Peringatan Suhu SSD", msg);
            }
        }

        foreach (var s in snapshot.AllLhmSensors)
        {
            if (s.SensorType.Equals("Temperature", StringComparison.OrdinalIgnoreCase) &&
                (s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase) ||
                 s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)) &&
                (s.SensorName.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                 s.SensorName.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                 s.SensorName.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)) &&
                s.Value >= _settings.AlertCpuGpuTempC)
            {
                string msg = $"Suhu {s.ShortLabel}: {s.Value:0}°C";
                alerts.Add(msg);
                NotifyAlertWithCooldown("temp_" + s.Id, "Peringatan Suhu Hardware", msg);
                break;
            }
        }

        return alerts.Count > 0 ? string.Join(" • ", alerts) : null;
    }

    private void NotifyAlertWithCooldown(string key, string title, string message)
    {
        var now = DateTime.UtcNow;
        if (_alertCooldowns.TryGetValue(key, out var last) && (now - last).TotalMinutes < 2)
        {
            return;
        }
        _alertCooldowns[key] = now;
        _notifyIcon.ShowBalloonTip(4000, title, message, WinForms.ToolTipIcon.Warning);
    }

    private void CheckFullscreenVisibility()
    {
        if (!_settings.DockToTaskbar || !_settings.ShowMiniBar) return;

        bool isFullscreen = TaskbarDockHelper.IsFullscreenAppActive();
        if (isFullscreen)
        {
            if (IsVisible)
            {
                _hiddenByFullscreen = true;
                _flyout.Hide();
                Hide();
            }
        }
        else
        {
            bool justRestored = _hiddenByFullscreen || !IsVisible;
            if (justRestored)
            {
                _hiddenByFullscreen = false;
                Show();
            }
            TaskbarDockHelper.DockToTaskbar(this);
            if (justRestored)
            {
                TaskbarDockHelper.EnsureTopMost(this);
            }
        }
    }

    private void RenderSnapshot(MonitorSnapshot snapshot)
    {
        bool hasAlert = !string.IsNullOrEmpty(_activeAlert);
        bool isLight = IsLightThemeActive();
        var accentBrush = hasAlert
            ? BrushAccentRed
            : GetAccentBrush(snapshot.TotalWatts, snapshot.Connected);
        BoltIcon.Foreground = accentBrush;

        if (hasAlert && _settings.DockToTaskbar)
        {
            PillBorder.BorderBrush = BrushAlertBorder;
        }
        else if (_settings.DockToTaskbar && !PillBorder.IsMouseOver && !_flyout.IsVisible)
        {
            PillBorder.BorderBrush = System.Windows.Media.Brushes.Transparent;
        }

        InlineSensorsPanel.Children.Clear();

        bool isCompact = _settings.TaskbarMode == TaskbarDisplayMode.CompactPower;
        bool isTotalOnly = _settings.TaskbarMode == TaskbarDisplayMode.TotalOnly;
        var defaultValBrush = isLight ? BrushTextLight : BrushValDark;

        if (!snapshot.Connected || snapshot.PowerSensors.Count == 0)
        {
            TotalWattText.Text = snapshot.PowerSensors.Count == 0 && snapshot.Connected ? "0 W" : "-- W";
        }
        else
        {
            TotalWattText.Text = isCompact ? $"{snapshot.TotalWatts:0.#}W" : $"{snapshot.TotalWatts:0.0} W";

            if (!isTotalOnly)
            {
                foreach (var sensor in snapshot.PowerSensors)
                {
                    AddDivider(compact: isCompact);
                    string lbl = isCompact
                        ? (sensor.DisplayName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ? "C "
                          : sensor.DisplayName.StartsWith("GPU", StringComparison.OrdinalIgnoreCase) ? "G "
                          : $"{sensor.DisplayName} ")
                        : $"{sensor.DisplayName} ";
                    string val = isCompact ? $"{sensor.Watts:0.#}W" : $"{sensor.Watts:0.0}W";
                    AddInlineMetric(lbl, val, defaultValBrush,
                        tooltip: $"{sensor.DisplayName}: {sensor.Watts:0.0} W");
                }
            }
        }

        // All extra Taskbar sensors (SSD Temp, Read/Write, FPS, VRAM, RAM, etc.) are unified in Pilih Sensor!
        if (!isTotalOnly && _settings.PinnedTaskbarSensorIds.Count > 0 && snapshot.AllLhmSensors.Count > 0)
        {
            var sensorMap = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in snapshot.AllLhmSensors) sensorMap[s.Id] = s;

            foreach (var id in _settings.PinnedTaskbarSensorIds)
            {
                if (sensorMap.TryGetValue(id, out var custom))
                {
                    AddDivider(compact: isCompact);
                    string lbl = isCompact ? $"{custom.CompactLabel} " : $"{custom.ShortLabel} ";
                    string val = isCompact ? custom.CompactValue : custom.FormattedValue;
                    var brush = custom.SensorType.Equals("Temperature", StringComparison.OrdinalIgnoreCase)
                        ? DetailFlyoutWindow.GetTempBrush(custom.Value)
                        : custom.SensorType.Equals("Framerate", StringComparison.OrdinalIgnoreCase)
                            ? BrushAccentGreen
                            : custom.SensorName.Contains("Read", StringComparison.OrdinalIgnoreCase)
                                ? (isLight ? BrushReadLight : BrushReadDark)
                                : custom.SensorName.Contains("Write", StringComparison.OrdinalIgnoreCase)
                                    ? (isLight ? BrushWriteLight : BrushWriteDark)
                                    : defaultValBrush;

                    AddInlineMetric(lbl, val, brush, tooltip: $"{custom.HardwareName} • {custom.SensorName}: {custom.FormattedValue}");
                }
            }
        }

        if (_flyout.IsVisible)
        {
            double avg = _sampleCount > 0 ? _sumWatts / _sampleCount : 0;
            _flyout.UpdateData(
                snapshot, _settings, _lastEnergy, _wattHistory, _activeAlert,
                _rtssBridge.IsRtssRunning(), _isAdminStartupEnabled, _startupItem.Checked,
                _peakWatts, avg, accentBrush);
        }
    }

    private void AddInlineMetric(string label, string value, System.Windows.Media.Brush valueBrush, string? tooltip = null)
    {
        bool isLight = IsLightThemeActive();
        double fontSize = Math.Clamp(_settings.TaskbarFontSize, 9.5, 14.0);

        var panel = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = tooltip
        };

        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = SegoeUiFont,
            FontSize = fontSize,
            Foreground = isLight ? BrushLabelLight : BrushLabelDark,
            VerticalAlignment = VerticalAlignment.Center
        });

        panel.Children.Add(new TextBlock
        {
            Text = value,
            FontFamily = SegoeUiFont,
            FontSize = fontSize,
            FontWeight = FontWeights.Medium,
            Foreground = valueBrush,
            VerticalAlignment = VerticalAlignment.Center
        });

        InlineSensorsPanel.Children.Add(panel);
    }

    private void AddDivider(bool compact = false)
    {
        bool isLight = IsLightThemeActive();
        double marginX = compact ? 5 : 8;
        InlineSensorsPanel.Children.Add(new Border
        {
            Width = 1,
            Height = 10,
            Background = isLight ? BrushDividerLight : BrushDividerDark,
            Margin = new Thickness(marginX, 0, marginX, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
    }

    private void UpdateTrayIcon(MonitorSnapshot snapshot)
    {
        bool connected = snapshot.Connected && snapshot.PowerSensors.Count > 0;
        int roundedWatts = connected ? Math.Min(999, (int)Math.Round(snapshot.TotalWatts)) : -1;

        if (roundedWatts != _lastTrayRoundedWatts || connected != _lastTrayConnected)
        {
            _lastTrayRoundedWatts = roundedWatts;
            _lastTrayConnected = connected;

            var newIcon = TrayIconHelper.CreateWattIcon(snapshot.TotalWatts, connected);
            var oldIcon = _currentTrayIcon;
            _currentTrayIcon = newIcon;
            _notifyIcon.Icon = newIcon;
            oldIcon?.Dispose();
        }

        string tooltip;
        if (snapshot.PowerSensors.Count == 0)
        {
            tooltip = $"PC Watt: {snapshot.StatusMessage}";
        }
        else
        {
            var parts = snapshot.PowerSensors.Select(s => $"{s.DisplayName} {s.Watts:0}W").ToList();
            if (snapshot.SsdDrives.Any(s => s.TemperatureC.HasValue))
            {
                double maxSsd = snapshot.SsdDrives.Where(s => s.TemperatureC.HasValue).Max(s => s.TemperatureC!.Value);
                parts.Add($"SSD {maxSsd:0}°C");
            }
            tooltip = $"{snapshot.TotalWatts:0.0}W ({string.Join(" | ", parts)})";
        }

        string trimmedTooltip = tooltip.Length > 63 ? tooltip[..60] + "..." : tooltip;
        if (trimmedTooltip != _lastTrayTooltip)
        {
            _lastTrayTooltip = trimmedTooltip;
            _notifyIcon.Text = trimmedTooltip;
        }
    }

    private static SolidColorBrush GetAccentBrush(double totalWatts, bool connected)
    {
        if (!connected) return BrushAccentSlate;
        if (totalWatts >= 300) return BrushAccentRed;
        if (totalWatts >= 150) return BrushAccentAmber;
        return BrushAccentCyan;
    }

    private void Pill_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_settings.DockToTaskbar)
        {
            bool isLight = IsLightThemeActive();
            PillBorder.Background = isLight ? BrushHoverBgLight : BrushHoverBgDark;
            PillBorder.BorderBrush = isLight ? BrushHoverBorderLight : BrushHoverBorderDark;
        }
    }

    private void Pill_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_settings.DockToTaskbar && !_flyout.IsVisible)
        {
            PillBorder.Background = System.Windows.Media.Brushes.Transparent;
            PillBorder.BorderBrush = string.IsNullOrEmpty(_activeAlert)
                ? System.Windows.Media.Brushes.Transparent
                : BrushAlertBorder;
        }
    }

    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;

        if (!_settings.DockToTaskbar)
        {
            var startPos = e.GetPosition(this);
            try { DragMove(); } catch { }
            var endPos = e.GetPosition(this);
            ClampToWorkArea();
            SavePosition();

            if (Math.Abs(endPos.X - startPos.X) < 3 && Math.Abs(endPos.Y - startPos.Y) < 3)
            {
                ToggleFlyout();
            }
        }
    }

    private void Pill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_settings.DockToTaskbar)
        {
            ToggleFlyout();
        }
    }

    private void ToggleFlyout()
    {
        if (_flyout.IsVisible)
        {
            _flyout.Hide();
            ExpandChevron.Text = "▴";
            return;
        }

        if ((DateTime.UtcNow - _flyout.LastClosedUtc).TotalMilliseconds < 250)
        {
            return;
        }

        _isAdminStartupEnabled = SettingsManager.IsAdminTaskStartupEnabled();

        if (_lastSnapshot != null)
        {
            double avg = _sampleCount > 0 ? _sumWatts / _sampleCount : 0;
            var accent = GetAccentBrush(_lastSnapshot.TotalWatts, _lastSnapshot.Connected);
            _flyout.UpdateData(
                _lastSnapshot, _settings, _lastEnergy, _wattHistory, _activeAlert,
                _rtssBridge.IsRtssRunning(), _isAdminStartupEnabled, _startupItem.Checked,
                _peakWatts, avg, accent);
        }

        ExpandChevron.Text = "▾";
        _flyout.ShowAnchoredAbove(this);
    }

    private void Pill_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var cursorPos = WinForms.Cursor.Position;
        _trayMenu.Show(cursorPos);
    }

    private void ResetStats()
    {
        _peakWatts = 0;
        _sumWatts = 0;
        _sampleCount = 0;
        _wattHistory.Clear();
        _energyTracker.ResetSession();
        if (_lastSnapshot != null) RenderSnapshot(_lastSnapshot);
    }

    private void ToggleMiniBar(bool show)
    {
        _settings.ShowMiniBar = show;
        SettingsManager.Save(_settings);

        if (show)
        {
            _hiddenByFullscreen = false;
            Show();
            ApplyVisualMode();
        }
        else
        {
            _flyout.Hide();
            Hide();
        }
    }

    private void RestoreFloatingPosition()
    {
        if (_settings.Left.HasValue && _settings.Top.HasValue)
        {
            Left = _settings.Left.Value;
            Top = _settings.Top.Value;
            ClampToWorkArea();
        }
        else
        {
            PositionBottomRight();
        }
    }

    private void PositionBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        Left = workArea.Right - ActualWidth - 12;
        Top = workArea.Bottom - ActualHeight - 10;
    }

    private void ClampToWorkArea()
    {
        var workArea = TaskbarDockHelper.GetMonitorWorkAreaDip(this);
        if (Left < workArea.Left) Left = workArea.Left;
        if (Top < workArea.Top) Top = workArea.Top;
        if (Left + ActualWidth > workArea.Right) Left = Math.Max(workArea.Left, workArea.Right - ActualWidth);
        if (Top + ActualHeight > workArea.Bottom) Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight);
    }

    private void SavePosition()
    {
        _settings.Left = Left;
        _settings.Top = Top;
        SettingsManager.Save(_settings);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyToggleFloating)
            {
                bool next = !_settings.ShowFloatingCard;
                _showFloatingCardItem.Checked = next;
                ToggleFloatingCard(next);
                handled = true;
            }
            else if (id == HotkeyToggleClickThrough)
            {
                bool next = !_settings.FloatingCardClickThrough;
                _clickThroughItem.Checked = next;
                ToggleFloatingClickThrough(next);
                handled = true;
            }
            else if (id == HotkeyToggleRtssOsd)
            {
                bool next = !_settings.EnableRtssOsd;
                _settings.EnableRtssOsd = next;
                _rtssOsdItem.Checked = next;
                SettingsManager.Save(_settings);
                if (!next) _rtssBridge.ClearOsd();
                else
                {
                    if (_settings.AutoLaunchRtss && !_rtssBridge.IsRtssRunning()) _rtssBridge.EnsureRtssRunningIfInstalled();
                    if (_lastSnapshot != null) _rtssBridge.UpdateOsd(_lastSnapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
                }
                handled = true;
            }
            else if (id == HotkeyToggleCsvLog)
            {
                ToggleCsvLogging();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void ToggleCsvLogging()
    {
        if (!_csvLogger.IsRecording)
        {
            try
            {
                string file = _csvLogger.Start(_lastSnapshot, _settings);
                UpdateCsvMenuLabel();
                _notifyIcon.ShowBalloonTip(3000, "Rekam Log CSV Dimulai",
                    $"Menyimpan ke {System.IO.Path.GetFileName(file)}", WinForms.ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                _notifyIcon.ShowBalloonTip(4000, "Gagal Memulai Log CSV", ex.Message, WinForms.ToolTipIcon.Error);
                return;
            }
        }
        else
        {
            var (path, count) = _csvLogger.Stop();
            UpdateCsvMenuLabel();
            if (path != null)
            {
                _notifyIcon.ShowBalloonTip(4000, "Rekam Log CSV Selesai",
                    $"{count} sampel tersimpan di Documents\\PCWattWidget_Logs\\{System.IO.Path.GetFileName(path)}",
                    WinForms.ToolTipIcon.Info);
            }
        }

        if (_settings.EnableRtssOsd && _lastSnapshot != null)
        {
            _rtssBridge.UpdateOsd(_lastSnapshot, _lastGameStats, _settings, _csvLogger.IsRecording);
        }
    }

    private void UpdateCsvMenuLabel()
    {
        string hk = _settings.HotkeyCsvLog.IsEnabled ? $" ({_settings.HotkeyCsvLog.ToDisplayString()})" : "";
        _csvLogItem.Text = _csvLogger.IsRecording
            ? $"⏹ Stop Rekam Log CSV ({_csvLogger.SampleCount} baris){hk}"
            : $"🔴 Mulai Rekam Log CSV{hk}";
    }

    private void ToggleFloatingCard(bool show)
    {
        _settings.ShowFloatingCard = show;
        SettingsManager.Save(_settings);

        if (show)
        {
            _floatingCard.Show();
            _floatingCard.ApplyGameHudStyles();
            if (_lastSnapshot != null)
            {
                _floatingCard.UpdateData(_lastSnapshot, _lastGameStats, _lastEnergy, _wattHistory, !string.IsNullOrEmpty(_activeAlert), _peakWatts,
                    GetAccentBrush(_lastSnapshot.TotalWatts, _lastSnapshot.Connected));
            }
        }
        else
        {
            _floatingCard.Hide();
        }
    }

    private void ToggleFloatingClickThrough(bool clickThrough)
    {
        _settings.FloatingCardClickThrough = clickThrough;
        SettingsManager.Save(_settings);
        _floatingCard.ApplyGameHudStyles();
    }

    public void DisposeTray()
    {
        _isDisposed = true;
        _timer.Stop();
        _fullscreenTimer.Stop();
        _energyTracker.Flush();

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(hwnd, HotkeyToggleFloating);
            UnregisterHotKey(hwnd, HotkeyToggleClickThrough);
            UnregisterHotKey(hwnd, HotkeyToggleRtssOsd);
            UnregisterHotKey(hwnd, HotkeyToggleCsvLog);
        }

        _csvLogger.Dispose();
        _rtssBridge.Dispose();
        _prefsWindow?.Close();
        _hotkeyWindow?.Close();
        _pickerWindow?.Close();
        _floatingCard.Close();
        _monitor.Dispose();
        _flyout.Close();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentTrayIcon?.Dispose();
        _trayMenu.Dispose();
    }
}
