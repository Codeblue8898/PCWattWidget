using System.ComponentModel;
using System.Windows;

namespace PCWattWidget;

public sealed class SensorPickerRow : INotifyPropertyChanged
{
    private bool _pinToTaskbar;
    private bool _showInDetail;
    private bool _showInRtss;
    private bool _includeInLog;
    private string _formattedValue = "";

    public string Id { get; init; } = "";
    public string HardwareName { get; init; } = "";
    public string HardwareType { get; init; } = "";
    public string SensorName { get; init; } = "";
    public string SensorType { get; init; } = "";

    public string FormattedValue
    {
        get => _formattedValue;
        set
        {
            if (_formattedValue != value)
            {
                _formattedValue = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FormattedValue)));
            }
        }
    }

    public bool PinToTaskbar
    {
        get => _pinToTaskbar;
        set
        {
            if (_pinToTaskbar != value)
            {
                _pinToTaskbar = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinToTaskbar)));
            }
        }
    }

    public bool ShowInDetail
    {
        get => _showInDetail;
        set
        {
            if (_showInDetail != value)
            {
                _showInDetail = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowInDetail)));
            }
        }
    }

    public bool ShowInRtss
    {
        get => _showInRtss;
        set
        {
            if (_showInRtss != value)
            {
                _showInRtss = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowInRtss)));
            }
        }
    }

    public bool IncludeInLog
    {
        get => _includeInLog;
        set
        {
            if (_includeInLog != value)
            {
                _includeInLog = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IncludeInLog)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class SensorTypeGroupNode : INotifyPropertyChanged
{
    private bool _isExpanded = true;

    public string TypeKey { get; init; } = "";
    public string TypeDisplayName { get; init; } = "";
    public string TypeIcon { get; init; } = "•";
    public List<SensorPickerRow> Sensors { get; init; } = new();
    public string CountLabel => $"({Sensors.Count})";

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class HardwareGroupNode : INotifyPropertyChanged
{
    private bool _isExpanded;

    public string HardwareName { get; init; } = "";
    public string HardwareType { get; init; } = "";
    public string HardwareTypeLabel { get; init; } = "";
    public string IconGlyph { get; init; } = "💻";
    public List<SensorTypeGroupNode> TypeGroups { get; init; } = new();
    public int TotalSensors => TypeGroups.Sum(t => t.Sensors.Count);
    public string CountBadge => $"{TotalSensors} sensor";

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class SensorPickerWindow : Window
{
    private readonly WidgetSettings _settings;
    private IReadOnlyList<CustomSensorItem> _sourceSensors;
    private readonly Action _onSelectionChanged;
    private readonly List<SensorPickerRow> _allRows = new();
    private List<HardwareGroupNode> _currentGroups = new();
    private bool _isInitialized;

    public SensorPickerWindow(WidgetSettings settings, IReadOnlyList<CustomSensorItem> sensors, Action onSelectionChanged)
    {
        InitializeComponent();
        _settings = settings;
        _sourceSensors = sensors;
        _settings.PinnedTaskbarSensorIds ??= new List<string>();
        _settings.DetailCustomSensorIds ??= new List<string>();
        _settings.RtssSensorIds ??= new List<string>();
        _settings.LogSensorIds ??= new List<string>();
        _onSelectionChanged = onSelectionChanged;

        PopulateFilterCombos(sensors);

        _isInitialized = true;
        LoadSensors(sensors);
        Closing += (_, _) => SaveSelection();
    }

    private void PopulateFilterCombos(IReadOnlyList<CustomSensorItem> sensors)
    {
        var hwNames = new List<string> { "Semua Hardware" };
        hwNames.AddRange(sensors
            .Select(s => s.HardwareName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n));
        HardwareFilterCombo.ItemsSource = hwNames;
        HardwareFilterCombo.SelectedIndex = 0;

        var types = new List<string> { "Semua Tipe" };
        types.AddRange(sensors
            .Select(s => s.SensorType)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t));
        TypeFilterCombo.ItemsSource = types;
        TypeFilterCombo.SelectedIndex = 0;
    }

    public void UpdateLiveValues(IReadOnlyList<CustomSensorItem> sensors)
    {
        if (!IsVisible) return;

        if (_allRows.Count == 0 && sensors.Count > 0)
        {
            _sourceSensors = sensors;
            _isInitialized = false;
            PopulateFilterCombos(sensors);
            _isInitialized = true;
            LoadSensors(sensors);
            return;
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sensors)
        {
            map[s.Id] = s.FormattedValue;
        }

        foreach (var row in _allRows)
        {
            if (map.TryGetValue(row.Id, out var val))
            {
                row.FormattedValue = val;
            }
        }
    }

    private void LoadSensors(IReadOnlyList<CustomSensorItem> sensors)
    {
        _allRows.Clear();
        var pinnedSet = new HashSet<string>(_settings.PinnedTaskbarSensorIds, StringComparer.OrdinalIgnoreCase);
        var detailSet = new HashSet<string>(_settings.DetailCustomSensorIds, StringComparer.OrdinalIgnoreCase);
        var rtssSet = new HashSet<string>(_settings.RtssSensorIds, StringComparer.OrdinalIgnoreCase);
        var logSet = new HashSet<string>(_settings.LogSensorIds, StringComparer.OrdinalIgnoreCase);

        foreach (var s in sensors)
        {
            _allRows.Add(new SensorPickerRow
            {
                Id = s.Id,
                HardwareName = s.HardwareName,
                HardwareType = s.HardwareType,
                SensorName = s.SensorName,
                SensorType = s.SensorType,
                FormattedValue = s.FormattedValue,
                PinToTaskbar = pinnedSet.Contains(s.Id),
                ShowInDetail = detailSet.Contains(s.Id),
                ShowInRtss = rtssSet.Contains(s.Id),
                IncludeInLog = logSet.Contains(s.Id)
            });
        }

        ApplyFilter();
        UpdateSummary();
    }

    private void FilterChanged(object sender, EventArgs e)
    {
        if (!_isInitialized || SearchBox == null || SearchPlaceholder == null || TypeFilterCombo == null || HardwareFilterCombo == null)
            return;

        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text?.Trim() ?? "";
        string selectedHw = HardwareFilterCombo.SelectedItem as string ?? "Semua Hardware";
        string selectedType = TypeFilterCombo.SelectedItem as string ?? "Semua Tipe";
        bool hasActiveFilter = !string.IsNullOrEmpty(query) || selectedHw != "Semua Hardware" || selectedType != "Semua Tipe";

        var filtered = _allRows.Where(r =>
        {
            bool hwOk = selectedHw == "Semua Hardware" || r.HardwareName.Equals(selectedHw, StringComparison.OrdinalIgnoreCase);
            bool typeOk = selectedType == "Semua Tipe" || r.SensorType.Equals(selectedType, StringComparison.OrdinalIgnoreCase);
            bool queryOk = string.IsNullOrEmpty(query) ||
                           r.SensorName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           r.HardwareName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           r.HardwareType.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           r.SensorType.Contains(query, StringComparison.OrdinalIgnoreCase);
            return hwOk && typeOk && queryOk;
        }).ToList();

        // Group into LibreHardwareMonitor hierarchy: Hardware -> Sensor Type -> Sensors
        var hwGroups = filtered
            .GroupBy(r => new { r.HardwareName, r.HardwareType })
            .OrderBy(g => GetHardwareRank(g.Key.HardwareType))
            .ThenBy(g => g.Key.HardwareName)
            .Select(hwGroup =>
            {
                var typeNodes = hwGroup
                    .GroupBy(r => r.SensorType)
                    .OrderBy(tg => GetSensorTypeRank(tg.Key))
                    .ThenBy(tg => tg.Key)
                    .Select(tg => new SensorTypeGroupNode
                    {
                        TypeKey = tg.Key,
                        TypeDisplayName = FormatSensorTypePlural(tg.Key),
                        TypeIcon = GetSensorTypeIcon(tg.Key),
                        IsExpanded = true,
                        Sensors = tg.OrderBy(s => s.SensorName).ToList()
                    })
                    .ToList();

                bool hasSelected = hwGroup.Any(s => s.PinToTaskbar || s.ShowInDetail || s.ShowInRtss || s.IncludeInLog);

                return new HardwareGroupNode
                {
                    HardwareName = hwGroup.Key.HardwareName,
                    HardwareType = hwGroup.Key.HardwareType,
                    HardwareTypeLabel = FormatHardwareTypeLabel(hwGroup.Key.HardwareType),
                    IconGlyph = GetHardwareIcon(hwGroup.Key.HardwareType),
                    IsExpanded = hasActiveFilter || hasSelected,
                    TypeGroups = typeNodes
                };
            })
            .ToList();

        _currentGroups = hwGroups;
        HardwareGroupsList.ItemsSource = _currentGroups;
    }

    private void ExpandAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var hw in _currentGroups)
        {
            hw.IsExpanded = true;
            foreach (var tg in hw.TypeGroups) tg.IsExpanded = true;
        }
    }

    private void CollapseAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var hw in _currentGroups)
        {
            hw.IsExpanded = false;
        }
    }

    private void SensorCheck_Click(object sender, RoutedEventArgs e)
    {
        SaveSelection();
    }

    private bool _isOrderView;

    private void ToggleOrderView_Click(object sender, RoutedEventArgs e)
    {
        _isOrderView = !_isOrderView;
        TreePanelBorder.Visibility = _isOrderView ? Visibility.Collapsed : Visibility.Visible;
        OrderPanelBorder.Visibility = _isOrderView ? Visibility.Visible : Visibility.Collapsed;
        ToggleOrderButton.Content = _isOrderView ? "← Kembali ke Pilih Sensor" : "⇅ Atur Urutan";
        ExpandAllBtn.IsEnabled = !_isOrderView;
        CollapseAllBtn.IsEnabled = !_isOrderView;

        if (_isOrderView) RefreshOrderLists();
    }

    private void RefreshOrderLists()
    {
        var rowMap = new Dictionary<string, SensorPickerRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in _allRows) rowMap[r.Id] = r;

        TaskbarOrderList.ItemsSource = _settings.PinnedTaskbarSensorIds
            .Where(id => rowMap.ContainsKey(id))
            .Select(id => rowMap[id])
            .ToList();

        DetailOrderList.ItemsSource = _settings.DetailCustomSensorIds
            .Where(id => rowMap.ContainsKey(id))
            .Select(id => rowMap[id])
            .ToList();
    }

    private void MoveTaskbarUp_Click(object sender, RoutedEventArgs e) => MoveInList(_settings.PinnedTaskbarSensorIds, sender, -1);
    private void MoveTaskbarDown_Click(object sender, RoutedEventArgs e) => MoveInList(_settings.PinnedTaskbarSensorIds, sender, +1);
    private void MoveDetailUp_Click(object sender, RoutedEventArgs e) => MoveInList(_settings.DetailCustomSensorIds, sender, -1);
    private void MoveDetailDown_Click(object sender, RoutedEventArgs e) => MoveInList(_settings.DetailCustomSensorIds, sender, +1);

    private void MoveInList(List<string> list, object sender, int delta)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string id) return;
        int idx = list.FindIndex(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        int nextIdx = idx + delta;
        if (idx < 0 || nextIdx < 0 || nextIdx >= list.Count) return;

        (list[idx], list[nextIdx]) = (list[nextIdx], list[idx]);
        SettingsManager.Save(_settings);
        RefreshOrderLists();
        _onSelectionChanged();
    }

    private void SaveSelection()
    {
        // Preserve existing user ordering for already-selected sensors, append newly checked ones
        _settings.PinnedTaskbarSensorIds = MergeOrdered(_settings.PinnedTaskbarSensorIds, _allRows.Where(r => r.PinToTaskbar).Select(r => r.Id));
        _settings.DetailCustomSensorIds = MergeOrdered(_settings.DetailCustomSensorIds, _allRows.Where(r => r.ShowInDetail).Select(r => r.Id));
        _settings.RtssSensorIds = MergeOrdered(_settings.RtssSensorIds, _allRows.Where(r => r.ShowInRtss).Select(r => r.Id));
        _settings.LogSensorIds = MergeOrdered(_settings.LogSensorIds, _allRows.Where(r => r.IncludeInLog).Select(r => r.Id));
        SettingsManager.Save(_settings);
        UpdateSummary();
        if (_isOrderView) RefreshOrderLists();
        _onSelectionChanged();
    }

    private static List<string> MergeOrdered(List<string> existing, IEnumerable<string> checkedIds)
    {
        var checkedSet = new HashSet<string>(checkedIds, StringComparer.OrdinalIgnoreCase);
        var result = existing.Where(id => checkedSet.Contains(id)).ToList();
        var resultSet = new HashSet<string>(result, StringComparer.OrdinalIgnoreCase);
        foreach (var id in checkedSet)
        {
            if (resultSet.Add(id)) result.Add(id);
        }
        return result;
    }

    private void UpdateSummary()
    {
        int tb = _allRows.Count(r => r.PinToTaskbar);
        int dt = _allRows.Count(r => r.ShowInDetail);
        int rt = _allRows.Count(r => r.ShowInRtss);
        int lg = _allRows.Count(r => r.IncludeInLog);
        SummaryText.Text = $"TB: {tb}  •  Detail: {dt}  •  RTSS: {rt}  •  LOG: {lg}";
    }

    private void PresetLog_Click(object sender, RoutedEventArgs e)
    {
        var preset = new HashSet<string>(HardwareMonitorService.BuildBottleneckLogPreset(_sourceSensors), StringComparer.OrdinalIgnoreCase);
        foreach (var row in _allRows)
        {
            if (preset.Contains(row.Id)) row.IncludeInLog = true;
        }
        SaveSelection();
    }

    private void PresetAfterburner_Click(object sender, RoutedEventArgs e)
    {
        var preset = new HashSet<string>(HardwareMonitorService.BuildAfterburnerRtssPreset(_sourceSensors), StringComparer.OrdinalIgnoreCase);
        foreach (var row in _allRows)
        {
            row.ShowInRtss = preset.Contains(row.Id);
        }
        SaveSelection();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _allRows)
        {
            row.PinToTaskbar = false;
            row.ShowInDetail = false;
            row.ShowInRtss = false;
            row.IncludeInLog = false;
        }
        SaveSelection();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private static int GetHardwareRank(string hwType) => hwType switch
    {
        "Performance" => -1,
        "GpuNvidia" or "GpuAmd" or "GpuIntel" => 0,
        "Cpu" => 1,
        "Memory" => 2,
        "Storage" => 3,
        "Motherboard" or "SuperIO" => 4,
        "Psu" or "Battery" => 5,
        "Network" => 6,
        _ => 7
    };

    private static int GetSensorTypeRank(string sensorType) => sensorType switch
    {
        "Framerate" => 0,
        "Frametime" => 1,
        "Power" => 2,
        "Temperature" => 3,
        "Load" => 4,
        "Throughput" => 5,
        "Clock" => 6,
        "Fan" => 7,
        "Voltage" => 8,
        "Data" or "SmallData" => 9,
        _ => 10
    };

    private static string FormatHardwareTypeLabel(string hwType) => hwType switch
    {
        "Performance" => "Game & FPS",
        "Motherboard" => "Motherboard",
        "Cpu" => "CPU",
        "Memory" => "Memory",
        "GpuNvidia" => "GPU NVIDIA",
        "GpuAmd" => "GPU AMD",
        "GpuIntel" => "GPU Intel",
        "Storage" => "Storage / SSD",
        "Network" => "Network",
        "Psu" => "PSU",
        "Battery" => "Battery",
        _ => hwType
    };

    private static string GetHardwareIcon(string hwType) => hwType switch
    {
        "Performance" => "🎯",
        "Motherboard" or "SuperIO" => "🧩",
        "Cpu" => "🔲",
        "Memory" => "📊",
        "GpuNvidia" or "GpuAmd" or "GpuIntel" => "🎮",
        "Storage" => "💾",
        "Network" => "🌐",
        "Psu" or "Battery" => "⚡",
        _ => "💻"
    };

    private static string FormatSensorTypePlural(string type) => type switch
    {
        "Framerate" => "Framerate (FPS)",
        "Frametime" => "Frametime (ms)",
        "Graph" => "Grafik OSD (RTSS)",
        "Power" => "Powers (Watt)",
        "Temperature" => "Temperatures (°C)",
        "Load" => "Loads (%)",
        "Throughput" => "Throughput (Read / Write / Net)",
        "Clock" => "Clocks (MHz)",
        "Fan" => "Fans (RPM)",
        "Voltage" => "Voltages (V)",
        "Data" => "Data (GB)",
        "SmallData" => "VRAM / Memory Data (MB)",
        "Control" => "Controls (%)",
        "Level" => "Levels (%)",
        _ => type
    };

    private static string GetSensorTypeIcon(string type) => type switch
    {
        "Framerate" => "🎯",
        "Frametime" => "⏱",
        "Graph" => "📉",
        "Power" => "⚡",
        "Temperature" => "🌡",
        "Load" => "📈",
        "Throughput" => "⇅",
        "Clock" => "⏱",
        "Fan" => "🌀",
        "Voltage" => "🔌",
        "Data" or "SmallData" => "💿",
        _ => "•"
    };
}
