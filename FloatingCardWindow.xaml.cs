using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace PCWattWidget;

public partial class FloatingCardWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    private static readonly SolidColorBrush BrushBgLight = Freeze(System.Windows.Media.Color.FromArgb(0xE6, 0xF4, 0xF4, 0xF6));
    private static readonly SolidColorBrush BrushBgGlass = Freeze(System.Windows.Media.Color.FromArgb(0xA8, 0x10, 0x12, 0x18));
    private static readonly SolidColorBrush BrushBgDark = Freeze(System.Windows.Media.Color.FromArgb(0xDC, 0x14, 0x14, 0x18));
    private static readonly SolidColorBrush BrushTextLight = Freeze(System.Windows.Media.Color.FromRgb(24, 24, 27));
    private static readonly SolidColorBrush BrushValDark = Freeze(System.Windows.Media.Color.FromRgb(244, 244, 245));
    private static readonly SolidColorBrush BrushAlertRed = Freeze(System.Windows.Media.Color.FromRgb(248, 113, 113));
    private static readonly SolidColorBrush BrushCyan = Freeze(System.Windows.Media.Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush BrushCyanBorder = Freeze(System.Windows.Media.Color.FromArgb(0x28, 0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush BrushMuted = Freeze(System.Windows.Media.Color.FromRgb(113, 113, 122));
    private static readonly SolidColorBrush BrushSlate = Freeze(System.Windows.Media.Color.FromRgb(148, 163, 184));
    private static readonly SolidColorBrush BrushBorderLight = Freeze(System.Windows.Media.Color.FromArgb(0x30, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushBorderDark = Freeze(System.Windows.Media.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    private static SolidColorBrush Freeze(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private readonly WidgetSettings _settings;
    private readonly Action<System.Drawing.Point> _showContextMenu;
    private bool _hasAlert;

    public FloatingCardWindow(WidgetSettings settings, Action<System.Drawing.Point> showContextMenu)
    {
        InitializeComponent();
        _settings = settings;
        _showContextMenu = showContextMenu;

        Opacity = Math.Clamp(_settings.FloatingOpacity, 0.4, 1.0);

        SourceInitialized += (_, _) => ApplyGameHudStyles();
        Loaded += (_, _) => RestorePosition();
    }

    public void ApplyGameHudStyles()
    {
        Opacity = Math.Clamp(_settings.FloatingOpacity, 0.4, 1.0);

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int exStyle = GetWindowLong32(hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate;
            if (_settings.FloatingCardClickThrough)
                exStyle |= WsExTransparent;
            else
                exStyle &= ~WsExTransparent;

            SetWindowLong32(hwnd, GwlExStyle, exStyle);
        }

        bool isLight = _settings.ThemeMode == WidgetThemeMode.Light ||
                       (_settings.ThemeMode == WidgetThemeMode.Auto && SettingsManager.IsWindowsLightTheme());
        bool isGlass = _settings.ThemeMode == WidgetThemeMode.Glass;

        if (isLight)
        {
            CardBorder.Background = BrushBgLight;
            TotalWattText.Foreground = BrushTextLight;
        }
        else if (isGlass)
        {
            CardBorder.Background = BrushBgGlass;
            TotalWattText.Foreground = System.Windows.Media.Brushes.White;
        }
        else
        {
            CardBorder.Background = BrushBgDark;
            TotalWattText.Foreground = System.Windows.Media.Brushes.White;
        }

        if (_settings.FloatingCardClickThrough)
        {
            LockBadge.Text = "🔒 HUD";
            LockBadge.Foreground = BrushCyan;
            CardBorder.Cursor = System.Windows.Input.Cursors.Arrow;
            CardBorder.BorderBrush = _hasAlert ? BrushAlertRed : BrushCyanBorder;
        }
        else
        {
            LockBadge.Text = "🔓";
            LockBadge.Foreground = BrushMuted;
            CardBorder.Cursor = System.Windows.Input.Cursors.SizeAll;
            CardBorder.BorderBrush = _hasAlert ? BrushAlertRed : (isLight ? BrushBorderLight : BrushBorderDark);
        }
    }

    public void UpdateData(
        MonitorSnapshot snapshot,
        LiveGameStats gameStats,
        EnergyStats? energy,
        IReadOnlyList<double> wattHistory,
        bool hasAlert,
        double peakWatts,
        SolidColorBrush accentBrush)
    {
        if (!IsVisible) return;

        if (gameStats.Active)
        {
            FpsBanner.Visibility = Visibility.Visible;
            FpsValueText.Text = $"{gameStats.Fps:0} FPS";
            FrametimeText.Text = $"{gameStats.FrametimeMs:0.0} ms";
            LowFpsText.Text = $"1%L {gameStats.OnePercentLowFps:0}";
        }
        else
        {
            FpsBanner.Visibility = Visibility.Collapsed;
        }

        if (_hasAlert != hasAlert)
        {
            _hasAlert = hasAlert;
            ApplyGameHudStyles();
        }

        bool isLight = _settings.ThemeMode == WidgetThemeMode.Light ||
                       (_settings.ThemeMode == WidgetThemeMode.Auto && SettingsManager.IsWindowsLightTheme());
        var valBrush = isLight ? BrushTextLight : BrushValDark;

        BoltIcon.Foreground = hasAlert ? BrushAlertRed : accentBrush;

        TotalWattText.Text = snapshot.PowerSensors.Count > 0 ? $"{snapshot.TotalWatts:0.0} W" : "-- W";
        SparklineHelper.Render(SparklineCanvas, wattHistory, hasAlert ? BrushAlertRed.Color : accentBrush.Color);

        PowerRowsPanel.Children.Clear();
        foreach (var sensor in snapshot.PowerSensors)
        {
            var grid = new Grid { Margin = new Thickness(0, 1.5, 0, 1.5) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var name = new TextBlock
            {
                Text = sensor.DisplayName,
                FontSize = 11.5,
                Foreground = BrushSlate
            };
            var val = new TextBlock
            {
                Text = $"{sensor.Watts:0.0} W",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = valBrush
            };
            Grid.SetColumn(val, 1);

            grid.Children.Add(name);
            grid.Children.Add(val);
            PowerRowsPanel.Children.Add(grid);
        }

        if (snapshot.SsdDrives.Count > 0)
        {
            SsdPanel.Visibility = Visibility.Visible;
            var ssd = snapshot.SsdDrives[0];
            double totalRead = snapshot.SsdDrives.Sum(s => s.ReadBytesPerSec ?? 0);
            double totalWrite = snapshot.SsdDrives.Sum(s => s.WriteBytesPerSec ?? 0);
            SsdIoText.Text = $"R {HardwareMonitorService.FormatThroughput(totalRead, compact: true)} • W {HardwareMonitorService.FormatThroughput(totalWrite, compact: true)}";

            if (ssd.TemperatureC.HasValue)
            {
                SsdTempText.Text = $"{ssd.TemperatureC.Value:0}°C";
                SsdTempText.Foreground = DetailFlyoutWindow.GetTempBrush(ssd.TemperatureC.Value);
            }
            else
            {
                SsdTempText.Text = "--°C";
            }
        }
        else
        {
            SsdPanel.Visibility = Visibility.Collapsed;
        }

        PeakText.Text = $"Peak {peakWatts:0.0} W";
        if (energy != null)
        {
            CostText.Text = $"Hari ini Rp {energy.TodayCostRp:N0}";
        }

        // Sync custom selected sensors (DetailCustomSensorIds)
        CustomRowsPanel.Children.Clear();
        if (_settings.DetailCustomSensorIds.Count > 0 && snapshot.AllLhmSensors.Count > 0)
        {
            var map = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in snapshot.AllLhmSensors) map[s.Id] = s;

            int shown = 0;
            foreach (var id in _settings.DetailCustomSensorIds)
            {
                if (shown >= 6) break;
                if (id is HardwareMonitorService.IdFps or HardwareMonitorService.IdFrametime or HardwareMonitorService.IdFrametimeGraph or HardwareMonitorService.IdOnePercentLow or HardwareMonitorService.IdTotalPower)
                    continue;
                if (!map.TryGetValue(id, out var item)) continue;

                var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var n = new TextBlock
                {
                    Text = item.ShortLabel,
                    FontSize = 10.5,
                    Foreground = BrushSlate
                };
                var v = new TextBlock
                {
                    Text = item.FormattedValue,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = valBrush
                };
                Grid.SetColumn(v, 1);
                grid.Children.Add(n);
                grid.Children.Add(v);
                CustomRowsPanel.Children.Add(grid);
                shown++;
            }
            CustomPanel.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            CustomPanel.Visibility = Visibility.Collapsed;
        }
    }

    public void ResetPosition()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + 20;
        Top = workArea.Top + 20;
        _settings.FloatingLeft = Left;
        _settings.FloatingTop = Top;
        SettingsManager.Save(_settings);
    }

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.FloatingCardClickThrough) return;
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
            ClampToWorkArea();
            _settings.FloatingLeft = Left;
            _settings.FloatingTop = Top;
            SettingsManager.Save(_settings);
        }
    }

    private void Card_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_settings.FloatingCardClickThrough) return;
        _showContextMenu(System.Windows.Forms.Cursor.Position);
    }

    private void RestorePosition()
    {
        if (_settings.FloatingLeft.HasValue && _settings.FloatingTop.HasValue)
        {
            Left = _settings.FloatingLeft.Value;
            Top = _settings.FloatingTop.Value;
            ClampToWorkArea();
        }
        else
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left + 20;
            Top = workArea.Top + 20;
        }
    }

    private void ClampToWorkArea()
    {
        var workArea = TaskbarDockHelper.GetMonitorWorkAreaDip(this);
        if (Left < workArea.Left) Left = workArea.Left;
        if (Top < workArea.Top) Top = workArea.Top;
        if (Left + ActualWidth > workArea.Right) Left = Math.Max(workArea.Left, workArea.Right - ActualWidth);
        if (Top + ActualHeight > workArea.Bottom) Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight);
    }
}
