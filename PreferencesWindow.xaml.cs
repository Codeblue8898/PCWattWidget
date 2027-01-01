using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace PCWattWidget;

public partial class PreferencesWindow : Window
{
    private readonly WidgetSettings _settings;
    private readonly Action _onSaved;
    private readonly Action _onResetTodayEnergy;
    private bool _ready;

    private static readonly int[] IntervalOptionsMs = [200, 500, 1000, 2000, 3000, 5000];

    public PreferencesWindow(WidgetSettings settings, Action onSaved, Action onResetTodayEnergy)
    {
        InitializeComponent();
        _settings = settings;
        _onSaved = onSaved;
        _onResetTodayEnergy = onResetTodayEnergy;

        IntervalCombo.ItemsSource = new[]
        {
            "0.2 detik (200 ms — cepat / cek SSD)",
            "0.5 detik (500 ms)",
            "1.0 detik (1000 ms — standar)",
            "2.0 detik (2000 ms)",
            "3.0 detik (3000 ms)",
            "5.0 detik (5000 ms — hemat CPU)"
        };

        ThemeCombo.ItemsSource = new[]
        {
            "Auto (Ikuti Windows 11)",
            "Dark (Gelap)",
            "Light (Terang)",
            "Glass (Transparan)"
        };

        TariffBox.Text = _settings.TariffPerKwhRp.ToString("0.#", CultureInfo.InvariantCulture);
        PsuEstimateCheck.IsChecked = _settings.IncludePsuOverheadEstimate;
        OverheadBox.Text = _settings.SystemOverheadWatts.ToString("0.#", CultureInfo.InvariantCulture);
        EfficiencyBox.Text = _settings.PsuEfficiencyPercent.ToString("0.#", CultureInfo.InvariantCulture);
        ExternalBox.Text = _settings.ExternalPeripheralsWatts.ToString("0.#", CultureInfo.InvariantCulture);

        RtssEnableCheck.IsChecked = _settings.EnableRtssOsd;
        AutoLaunchRtssCheck.IsChecked = _settings.AutoLaunchRtss;
        RtssSingleLineCheck.IsChecked = _settings.RtssCompactSingleLine;
        RtssColorCheck.IsChecked = _settings.RtssUseColors;

        AlertEnableCheck.IsChecked = _settings.EnableAlerts;
        AlertSsdBox.Text = _settings.AlertSsdTempC.ToString("0", CultureInfo.InvariantCulture);
        AlertCpuGpuBox.Text = _settings.AlertCpuGpuTempC.ToString("0", CultureInfo.InvariantCulture);
        AlertWattBox.Text = _settings.AlertMaxWatts.ToString("0", CultureInfo.InvariantCulture);

        int idx = Array.IndexOf(IntervalOptionsMs, _settings.UpdateIntervalMs);
        IntervalCombo.SelectedIndex = idx >= 0 ? idx : 2;
        ThemeCombo.SelectedIndex = (int)_settings.ThemeMode;
        OpacitySlider.Value = Math.Clamp(_settings.FloatingOpacity, 0.4, 1.0);
        FontSizeSlider.Value = Math.Clamp(_settings.TaskbarFontSize, 9.5, 14.0);

        _ready = true;
        UpdateSliderLabels();
    }

    private void Sliders_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        UpdateSliderLabels();
    }

    private void UpdateSliderLabels()
    {
        OpacityLabel.Text = $"{Math.Round(OpacitySlider.Value * 100):0}%";
        FontSizeLabel.Text = $"{FontSizeSlider.Value:0.0} pt";
    }

    private void ResetTodayEnergy_Click(object sender, RoutedEventArgs e)
    {
        _onResetTodayEnergy();
        System.Windows.MessageBox.Show("Hitungan KWh & biaya hari ini telah direset ke 0.", "PC Watt Widget",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (TryParseNum(TariffBox.Text, out double tariff)) _settings.TariffPerKwhRp = Math.Max(0, tariff);
        _settings.IncludePsuOverheadEstimate = PsuEstimateCheck.IsChecked == true;
        if (TryParseNum(OverheadBox.Text, out double oh)) _settings.SystemOverheadWatts = Math.Clamp(oh, 0, 300);
        if (TryParseNum(EfficiencyBox.Text, out double eff)) _settings.PsuEfficiencyPercent = Math.Clamp(eff, 50, 100);
        if (TryParseNum(ExternalBox.Text, out double ext)) _settings.ExternalPeripheralsWatts = Math.Clamp(ext, 0, 500);

        _settings.EnableRtssOsd = RtssEnableCheck.IsChecked == true;
        _settings.AutoLaunchRtss = AutoLaunchRtssCheck.IsChecked == true;
        _settings.RtssCompactSingleLine = RtssSingleLineCheck.IsChecked == true;
        _settings.RtssUseColors = RtssColorCheck.IsChecked == true;

        _settings.EnableAlerts = AlertEnableCheck.IsChecked == true;
        if (TryParseNum(AlertSsdBox.Text, out double aSsd)) _settings.AlertSsdTempC = Math.Clamp(aSsd, 40, 100);
        if (TryParseNum(AlertCpuGpuBox.Text, out double aCg)) _settings.AlertCpuGpuTempC = Math.Clamp(aCg, 50, 110);
        if (TryParseNum(AlertWattBox.Text, out double aW)) _settings.AlertMaxWatts = Math.Clamp(aW, 50, 2000);

        int intIdx = Math.Clamp(IntervalCombo.SelectedIndex, 0, IntervalOptionsMs.Length - 1);
        _settings.UpdateIntervalMs = IntervalOptionsMs[intIdx];
        _settings.ThemeMode = (WidgetThemeMode)Math.Clamp(ThemeCombo.SelectedIndex, 0, 3);
        _settings.FloatingOpacity = Math.Clamp(OpacitySlider.Value, 0.4, 1.0);
        _settings.TaskbarFontSize = Math.Clamp(FontSizeSlider.Value, 9.5, 14.0);

        SettingsManager.Save(_settings);
        _onSaved();
        Close();
    }

    private static bool TryParseNum(string text, out double val)
    {
        string trimmed = text.Trim();
        // Handle Indonesian thousands separator like "1.445" -> "1445"
        if (System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^\d{1,3}(\.\d{3})+$"))
        {
            trimmed = trimmed.Replace(".", "");
        }
        string norm = trimmed.Replace(',', '.');
        return double.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && double.IsFinite(val);
    }

    private void ExportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export Profil PC Watt Widget",
            Filter = "JSON Profile (*.json)|*.json",
            FileName = "pcwatt-profile.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(dlg.FileName, json);
                System.Windows.MessageBox.Show("Profil berhasil di-export!", "PC Watt Widget",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Gagal export profil: {ex.Message}", "PC Watt Widget",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ImportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import Profil PC Watt Widget",
            Filter = "JSON Profile (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var imported = JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(dlg.FileName));
                if (imported == null) return;

                _settings.TariffPerKwhRp = double.IsFinite(imported.TariffPerKwhRp) ? Math.Max(0, imported.TariffPerKwhRp) : _settings.TariffPerKwhRp;
                _settings.IncludePsuOverheadEstimate = imported.IncludePsuOverheadEstimate;
                _settings.SystemOverheadWatts = double.IsFinite(imported.SystemOverheadWatts) ? Math.Clamp(imported.SystemOverheadWatts, 0, 300) : _settings.SystemOverheadWatts;
                _settings.PsuEfficiencyPercent = double.IsFinite(imported.PsuEfficiencyPercent) ? Math.Clamp(imported.PsuEfficiencyPercent, 50, 100) : _settings.PsuEfficiencyPercent;
                _settings.ExternalPeripheralsWatts = double.IsFinite(imported.ExternalPeripheralsWatts) ? Math.Clamp(imported.ExternalPeripheralsWatts, 0, 500) : _settings.ExternalPeripheralsWatts;
                _settings.EnableRtssOsd = imported.EnableRtssOsd;
                _settings.AutoLaunchRtss = imported.AutoLaunchRtss;
                _settings.RtssCompactSingleLine = imported.RtssCompactSingleLine;
                _settings.RtssUseColors = imported.RtssUseColors;
                _settings.RtssSensorIds = imported.RtssSensorIds ?? new List<string>();
                _settings.LogSensorIds = imported.LogSensorIds ?? new List<string>();
                _settings.PinnedTaskbarSensorIds = imported.PinnedTaskbarSensorIds ?? new List<string>();
                _settings.DetailCustomSensorIds = imported.DetailCustomSensorIds ?? new List<string>();
                _settings.AlertSsdTempC = double.IsFinite(imported.AlertSsdTempC) ? Math.Clamp(imported.AlertSsdTempC, 40, 100) : _settings.AlertSsdTempC;
                _settings.AlertCpuGpuTempC = double.IsFinite(imported.AlertCpuGpuTempC) ? Math.Clamp(imported.AlertCpuGpuTempC, 50, 110) : _settings.AlertCpuGpuTempC;
                _settings.AlertMaxWatts = double.IsFinite(imported.AlertMaxWatts) ? Math.Clamp(imported.AlertMaxWatts, 50, 2000) : _settings.AlertMaxWatts;
                _settings.EnableAlerts = imported.EnableAlerts;
                _settings.ThemeMode = Enum.IsDefined(typeof(WidgetThemeMode), imported.ThemeMode) ? imported.ThemeMode : _settings.ThemeMode;
                _settings.TaskbarMode = Enum.IsDefined(typeof(TaskbarDisplayMode), imported.TaskbarMode) ? imported.TaskbarMode : _settings.TaskbarMode;
                _settings.DataSource = Enum.IsDefined(typeof(DataSourceMode), imported.DataSource) ? imported.DataSource : _settings.DataSource;
                _settings.FloatingOpacity = double.IsFinite(imported.FloatingOpacity) ? Math.Clamp(imported.FloatingOpacity, 0.4, 1.0) : _settings.FloatingOpacity;
                _settings.TaskbarFontSize = double.IsFinite(imported.TaskbarFontSize) ? Math.Clamp(imported.TaskbarFontSize, 9.5, 14.0) : _settings.TaskbarFontSize;
                _settings.UpdateIntervalMs = Math.Clamp(imported.UpdateIntervalMs, 200, 5000);
                _settings.HotkeyRtssOsd = imported.HotkeyRtssOsd ?? _settings.HotkeyRtssOsd;
                _settings.HotkeyFloatingCard = imported.HotkeyFloatingCard ?? _settings.HotkeyFloatingCard;
                _settings.HotkeyClickThrough = imported.HotkeyClickThrough ?? _settings.HotkeyClickThrough;
                _settings.HotkeyCsvLog = imported.HotkeyCsvLog ?? _settings.HotkeyCsvLog;

                SettingsManager.Save(_settings);
                _onSaved();
                System.Windows.MessageBox.Show("Profil berhasil di-import dan diterapkan!", "PC Watt Widget",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Gagal import profil: {ex.Message}", "PC Watt Widget",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
