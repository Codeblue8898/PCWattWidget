using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCWattWidget;

public partial class DetailFlyoutWindow : Window
{
    private static readonly SolidColorBrush BrushBgLight = Freeze(System.Windows.Media.Color.FromArgb(0xF5, 0xF4, 0xF4, 0xF6));
    private static readonly SolidColorBrush BrushBgGlass = Freeze(System.Windows.Media.Color.FromArgb(0xBC, 0x12, 0x14, 0x1A));
    private static readonly SolidColorBrush BrushBgDark = Freeze(System.Windows.Media.Color.FromArgb(0xF5, 0x18, 0x18, 0x1B));
    private static readonly SolidColorBrush BrushBorderLight = Freeze(System.Windows.Media.Color.FromArgb(0x30, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushBorderGlass = Freeze(System.Windows.Media.Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushBorderDark = Freeze(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushPrimaryLight = Freeze(System.Windows.Media.Color.FromRgb(24, 24, 27));
    private static readonly SolidColorBrush BrushSecondaryLight = Freeze(System.Windows.Media.Color.FromRgb(63, 63, 70));
    private static readonly SolidColorBrush BrushSecondaryDark = Freeze(System.Windows.Media.Color.FromRgb(226, 232, 240));
    private static readonly SolidColorBrush BrushSlate = Freeze(System.Windows.Media.Color.FromRgb(148, 163, 184));
    private static readonly SolidColorBrush BrushGreen = Freeze(System.Windows.Media.Color.FromRgb(52, 211, 153));
    private static readonly SolidColorBrush BrushAmber = Freeze(System.Windows.Media.Color.FromRgb(251, 191, 36));
    private static readonly SolidColorBrush BrushRed = Freeze(System.Windows.Media.Color.FromRgb(248, 113, 113));
    private static readonly SolidColorBrush BrushCyan = Freeze(System.Windows.Media.Color.FromRgb(56, 189, 248));
    private static readonly SolidColorBrush BrushBarBgLight = Freeze(System.Windows.Media.Color.FromArgb(30, 0, 0, 0));
    private static readonly SolidColorBrush BrushBarBgDark = Freeze(System.Windows.Media.Color.FromArgb(30, 255, 255, 255));
    private static readonly SolidColorBrush BrushCardLight = Freeze(System.Windows.Media.Color.FromArgb(0x10, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushCardDark = Freeze(System.Windows.Media.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushSsdLoadLight = Freeze(System.Windows.Media.Color.FromRgb(5, 150, 105));
    private static readonly SolidColorBrush BrushSsdLoadDark = Freeze(System.Windows.Media.Color.FromRgb(167, 243, 208));
    private static readonly SolidColorBrush BrushSsdReadLight = Freeze(System.Windows.Media.Color.FromRgb(2, 132, 199));
    private static readonly SolidColorBrush BrushSsdReadDark = Freeze(System.Windows.Media.Color.FromRgb(125, 211, 252));
    private static readonly SolidColorBrush BrushSsdWriteLight = Freeze(System.Windows.Media.Color.FromRgb(202, 138, 4));
    private static readonly SolidColorBrush BrushSsdWriteDark = Freeze(System.Windows.Media.Color.FromRgb(253, 224, 71));

    private static SolidColorBrush Freeze(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    public event Action? ResetRequested;
    public event Action? ElevateRequested;
    public event Action? OpenPickerRequested;
    public event Action? OpenPreferencesRequested;
    public event Action? FlyoutHidden;

    public DateTime LastClosedUtc { get; private set; } = DateTime.MinValue;

    public DetailFlyoutWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => TaskbarDockHelper.ApplyToolWindowStyle(this, noActivate: false);
        Deactivated += (_, _) =>
        {
            if (IsVisible)
            {
                LastClosedUtc = DateTime.UtcNow;
                Hide();
                FlyoutHidden?.Invoke();
            }
        };
    }

    public void ApplyTheme(WidgetThemeMode themeMode)
    {
        bool isLight = themeMode == WidgetThemeMode.Light ||
                       (themeMode == WidgetThemeMode.Auto && SettingsManager.IsWindowsLightTheme());
        bool isGlass = themeMode == WidgetThemeMode.Glass;

        if (isLight)
        {
            FlyoutBorder.Background = BrushBgLight;
            FlyoutBorder.BorderBrush = BrushBorderLight;
            AvgWattText.Foreground = BrushPrimaryLight;
            SessionEnergyText.Foreground = BrushPrimaryLight;
            TodayEnergyText.Foreground = BrushPrimaryLight;
        }
        else if (isGlass)
        {
            FlyoutBorder.Background = BrushBgGlass;
            FlyoutBorder.BorderBrush = BrushBorderGlass;
            AvgWattText.Foreground = BrushSecondaryDark;
            SessionEnergyText.Foreground = BrushSecondaryDark;
            TodayEnergyText.Foreground = BrushSecondaryDark;
        }
        else
        {
            FlyoutBorder.Background = BrushBgDark;
            FlyoutBorder.BorderBrush = BrushBorderDark;
            AvgWattText.Foreground = BrushSecondaryDark;
            SessionEnergyText.Foreground = BrushSecondaryDark;
            TodayEnergyText.Foreground = BrushSecondaryDark;
        }
    }

    public void UpdateData(
        MonitorSnapshot snapshot,
        WidgetSettings settings,
        EnergyStats? energy,
        IReadOnlyList<double> wattHistory,
        string? activeAlert,
        bool isRtssRunning,
        bool isAdminStartup,
        bool isStartupEnabled,
        double peakWatts,
        double avgWatts,
        SolidColorBrush accentBrush)
    {
        DetailSensorsPanel.Children.Clear();
        SsdSensorsPanel.Children.Clear();
        CustomSensorsPanel.Children.Clear();

        RtssStatusText.Text = isRtssRunning
            ? (settings.EnableRtssOsd ? "● RTSS OSD: Aktif" : "○ RTSS: Terhubung (Off)")
            : "○ RTSS: Tidak aktif";
        RtssStatusText.Foreground = isRtssRunning && settings.EnableRtssOsd ? BrushGreen : BrushSlate;

        StartupStatusText.Text = isAdminStartup
            ? "Auto-Start: Admin"
            : isStartupEnabled ? "Auto-Start: Standar" : "Auto-Start: Off";
        StartupStatusText.Foreground = isAdminStartup ? BrushCyan : BrushSlate;

        bool isLight = settings.ThemeMode == WidgetThemeMode.Light ||
                       (settings.ThemeMode == WidgetThemeMode.Auto && SettingsManager.IsWindowsLightTheme());
        var primaryTextBrush = isLight ? BrushPrimaryLight : System.Windows.Media.Brushes.White;
        var secondaryTextBrush = isLight ? BrushSecondaryLight : BrushSecondaryDark;

        // Alert Banner
        if (!string.IsNullOrEmpty(activeAlert))
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertBannerText.Text = $"⚠ {activeAlert}";
        }
        else
        {
            AlertBanner.Visibility = Visibility.Collapsed;
        }

        StatusText.Text = snapshot.SourceLabel;
        StatusText.Foreground = accentBrush;
        ElevateButton.Visibility = snapshot.IsAdministrator ? Visibility.Collapsed : Visibility.Visible;

        // 60s Sparkline
        SparklineHelper.Render(SparklineCanvas, wattHistory, accentBrush.Color);

        // 1. Power Section
        if (!snapshot.Connected || snapshot.PowerSensors.Count == 0)
        {
            DetailSensorsPanel.Children.Add(new TextBlock
            {
                Text = snapshot.StatusMessage,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 264,
                Foreground = BrushSlate
            });
            PeakWattText.Text = "-- W";
            AvgWattText.Text = "-- W";
        }
        else
        {
            double totalForBar = Math.Max(snapshot.TotalWatts, 1.0);
            foreach (var sensor in snapshot.PowerSensors)
            {
                double ratio = Math.Clamp(sensor.Watts / totalForBar, 0, 1);

                var rowGrid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var nameText = new TextBlock
                {
                    Text = sensor.DisplayName,
                    FontSize = 12,
                    Foreground = secondaryTextBrush
                };
                Grid.SetColumn(nameText, 0);

                var valText = new TextBlock
                {
                    Text = $"{sensor.Watts:0.0} W",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = primaryTextBrush
                };
                Grid.SetColumn(valText, 1);

                rowGrid.Children.Add(nameText);
                rowGrid.Children.Add(valText);

                var barBg = new Border
                {
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = isLight ? BrushBarBgLight : BrushBarBgDark,
                    Margin = new Thickness(0, 2, 0, 4)
                };

                var barFill = new Border
                {
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Width = Math.Max(4, ratio * 268),
                    Background = accentBrush
                };
                barBg.Child = barFill;

                DetailSensorsPanel.Children.Add(rowGrid);
                DetailSensorsPanel.Children.Add(barBg);
            }

            PeakWattText.Text = $"{peakWatts:0.0} W";
            AvgWattText.Text = $"{avgWatts:0.0} W";
        }

        // 2. Separated SSD & Storage Section
        if (snapshot.SsdDrives.Count > 0)
        {
            SsdSection.Visibility = Visibility.Visible;
            foreach (var ssd in snapshot.SsdDrives)
            {
                var card = new Border
                {
                    Background = isLight ? BrushCardLight : BrushCardDark,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 7, 9, 7),
                    Margin = new Thickness(0, 0, 0, 6)
                };

                var stack = new StackPanel();

                var headerGrid = new Grid();
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var nameText = new TextBlock
                {
                    Text = ssd.ShortName,
                    ToolTip = ssd.DriveName,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = secondaryTextBrush,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                Grid.SetColumn(nameText, 0);
                headerGrid.Children.Add(nameText);

                if (ssd.TemperatureC.HasValue)
                {
                    var tempText = new TextBlock
                    {
                        Text = $"{ssd.TemperatureC.Value:0}°C",
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Foreground = GetTempBrush(ssd.TemperatureC.Value)
                    };
                    Grid.SetColumn(tempText, 1);
                    headerGrid.Children.Add(tempText);
                }

                stack.Children.Add(headerGrid);

                var metricsGrid = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                AddMetricCell(metricsGrid, 0, "Load",
                    ssd.ActivityPercent.HasValue ? $"{ssd.ActivityPercent.Value:0}%" : "--",
                    isLight ? BrushSsdLoadLight : BrushSsdLoadDark);

                AddMetricCell(metricsGrid, 1, "Read",
                    ssd.ReadBytesPerSec.HasValue ? HardwareMonitorService.FormatThroughput(ssd.ReadBytesPerSec.Value) : "--",
                    isLight ? BrushSsdReadLight : BrushSsdReadDark);

                AddMetricCell(metricsGrid, 2, "Write",
                    ssd.WriteBytesPerSec.HasValue ? HardwareMonitorService.FormatThroughput(ssd.WriteBytesPerSec.Value) : "--",
                    isLight ? BrushSsdWriteLight : BrushSsdWriteDark);

                stack.Children.Add(metricsGrid);

                card.Child = stack;
                SsdSensorsPanel.Children.Add(card);
            }
        }
        else
        {
            SsdSection.Visibility = Visibility.Collapsed;
        }

        // 3. Custom Selected LHM Sensors Section
        if (settings.DetailCustomSensorIds.Count > 0 && snapshot.AllLhmSensors.Count > 0)
        {
            var sensorMap = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in snapshot.AllLhmSensors) sensorMap[s.Id] = s;

            var matched = settings.DetailCustomSensorIds
                .Where(id => sensorMap.ContainsKey(id))
                .Select(id => sensorMap[id])
                .ToList();

            if (matched.Count > 0)
            {
                CustomSection.Visibility = Visibility.Visible;
                foreach (var item in matched)
                {
                    var rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var leftStack = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
                    leftStack.Children.Add(new TextBlock
                    {
                        Text = item.SensorName,
                        FontSize = 11.5,
                        Foreground = secondaryTextBrush
                    });
                    leftStack.Children.Add(new TextBlock
                    {
                        Text = item.HardwareName,
                        FontSize = 9.5,
                        Foreground = BrushSlate
                    });
                    Grid.SetColumn(leftStack, 0);

                    var valText = new TextBlock
                    {
                        Text = item.FormattedValue,
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = BrushCyan,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(valText, 1);

                    rowGrid.Children.Add(leftStack);
                    rowGrid.Children.Add(valText);
                    CustomSensorsPanel.Children.Add(rowGrid);
                }
            }
            else
            {
                CustomSection.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            CustomSection.Visibility = Visibility.Collapsed;
        }

        // 4. Energy & Cost
        if (energy != null)
        {
            WallWattText.Text = settings.IncludePsuOverheadEstimate
                ? $"Colokan ~{energy.EstimatedWallWatts:0.0} W"
                : $"Sensor {snapshot.TotalWatts:0.0} W";
            SessionEnergyText.Text = $"{energy.SessionKwh:0.000} KWh";
            SessionCostText.Text = $"Rp {energy.SessionCostRp:N0}";
            TodayEnergyText.Text = $"{energy.TodayKwh:0.000} KWh";
            TodayCostText.Text = $"Rp {energy.TodayCostRp:N0}";
            MonthlyCostText.Text = $"Rp {energy.EstimatedMonthlyCostRp:N0}";
        }
    }

    private static void AddMetricCell(Grid grid, int col, string label, string value, SolidColorBrush valueBrush)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 9.5,
            Foreground = BrushSlate
        });
        panel.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = valueBrush
        });
        Grid.SetColumn(panel, col);
        grid.Children.Add(panel);
    }

    public static SolidColorBrush GetTempBrush(double tempC)
    {
        if (tempC >= 65) return BrushRed;
        if (tempC >= 50) return BrushAmber;
        return BrushGreen;
    }

    public void ShowAnchoredAbove(Window anchor)
    {
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();

        var workArea = TaskbarDockHelper.GetMonitorWorkAreaDip(anchor);
        double desiredLeft = anchor.Left + (anchor.ActualWidth - ActualWidth) / 2.0;
        double desiredTop = anchor.Top - ActualHeight - 4;

        if (desiredTop < workArea.Top)
        {
            desiredTop = anchor.Top + anchor.ActualHeight + 4;
        }

        if (desiredLeft + ActualWidth > workArea.Right)
            desiredLeft = workArea.Right - ActualWidth;
        if (desiredLeft < workArea.Left)
            desiredLeft = workArea.Left;

        Left = desiredLeft;
        Top = desiredTop;

        Activate();
    }

    private void ResetStats_Click(object sender, RoutedEventArgs e) => ResetRequested?.Invoke();

    private void ElevateButton_Click(object sender, RoutedEventArgs e) => ElevateRequested?.Invoke();

    private void OpenPicker_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        FlyoutHidden?.Invoke();
        OpenPickerRequested?.Invoke();
    }

    private void OpenPreferences_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        FlyoutHidden?.Invoke();
        OpenPreferencesRequested?.Invoke();
    }
}
