using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace PCWattWidget;

public enum DataSourceMode
{
    Hybrid = 0,
    LibreHardwareMonitorOnly = 1,
    AfterburnerOnly = 2
}

public sealed record SsdMetrics(
    string DriveName,
    string ShortName,
    double? TemperatureC,
    double? ActivityPercent,
    double? UsedSpacePercent,
    double? ReadBytesPerSec,
    double? WriteBytesPerSec
);

public sealed record CustomSensorItem(
    string Id,
    string HardwareName,
    string HardwareType,
    string SensorName,
    string SensorType,
    float Value,
    string FormattedValue,
    string CompactValue,
    string ShortLabel,
    string CompactLabel
);

public sealed record GamingTelemetry(
    double? GpuTempC,
    double? GpuLoadPercent,
    double? VramUsedGb,
    double? VramTotalGb,
    double? CpuTempC,
    double? CpuLoadPercent,
    double? RamUsedGb,
    double? RamTotalGb,
    double? RamLoadPercent
);

public sealed record MonitorSnapshot(
    bool Connected,
    string SourceLabel,
    string StatusMessage,
    bool IsAdministrator,
    IReadOnlyList<WattSensor> PowerSensors,
    IReadOnlyList<SsdMetrics> SsdDrives,
    IReadOnlyList<CustomSensorItem> AllLhmSensors,
    GamingTelemetry Gaming,
    double TotalWatts,
    DateTime Timestamp
);

public sealed class HardwareMonitorService : IDisposable
{
    private readonly AfterburnerReader _afterburner = new();
    private readonly object _lhmLock = new();
    private Computer? _computer;
    private bool _lhmInitialized;
    private bool _isDisposed;
    private DateTime _lastSlowHwUpdateUtc = DateTime.MinValue;

    public const string IdFps = "virtual/perf/fps";
    public const string IdFrametime = "virtual/perf/frametime";
    public const string IdFrametimeGraph = "virtual/perf/frametime_graph";
    public const string IdOnePercentLow = "virtual/perf/fps_1low";
    public const string IdTotalPower = "virtual/perf/total_power";

    public bool IsAdministrator { get; } = CheckIsAdministrator();

    public MonitorSnapshot Read(DataSourceMode mode, LiveGameStats? gameStats = null)
    {
        EnsureLhmInitialized();

        List<WattSensor> lhmPower = new();
        List<SsdMetrics> ssdDrives = new();
        List<CustomSensorItem> allLhmSensors = new();
        bool lhmOk = false;

        try
        {
            (lhmPower, ssdDrives, allLhmSensors, lhmOk) = ReadLibreHardwareMonitor(readPower: mode != DataSourceMode.AfterburnerOnly);
        }
        catch
        {
            lhmOk = false;
        }

        PowerSnapshot? abSnapshot = null;
        if (mode != DataSourceMode.LibreHardwareMonitorOnly)
        {
            abSnapshot = _afterburner.Read();
        }

        List<WattSensor> finalPower = new();
        string sourceLabel;
        bool connected;
        string statusMessage;

        if (mode == DataSourceMode.AfterburnerOnly)
        {
            connected = abSnapshot?.Connected ?? false;
            if (abSnapshot != null) finalPower.AddRange(abSnapshot.Sensors);
            sourceLabel = "MSI Afterburner";
            statusMessage = abSnapshot?.StatusMessage ?? "Afterburner tidak aktif";
        }
        else if (mode == DataSourceMode.LibreHardwareMonitorOnly)
        {
            connected = lhmOk && (lhmPower.Count > 0 || allLhmSensors.Count > 0);
            finalPower.AddRange(lhmPower);
            sourceLabel = IsAdministrator ? "LHM (Admin)" : "LHM (Terbatas)";
            statusMessage = finalPower.Count > 0
                ? $"{finalPower.Count} sensor Watt"
                : (IsAdministrator ? "Tidak ada sensor Watt terdeteksi" : "Jalankan sebagai Admin untuk sensor CPU");
        }
        else
        {
            finalPower.AddRange(lhmPower);
            bool usedAb = false;

            if (abSnapshot is { Connected: true, Sensors.Count: > 0 })
            {
                bool hasCpu = finalPower.Any(s => s.DisplayName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase));
                bool hasGpu = finalPower.Any(s => s.DisplayName.StartsWith("GPU", StringComparison.OrdinalIgnoreCase));

                foreach (var abSensor in abSnapshot.Sensors)
                {
                    bool isCpu = abSensor.DisplayName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase);
                    bool isGpu = abSensor.DisplayName.StartsWith("GPU", StringComparison.OrdinalIgnoreCase);

                    if ((isCpu && !hasCpu) || (isGpu && !hasGpu))
                    {
                        finalPower.Add(abSensor);
                        usedAb = true;
                    }
                    else if (!isCpu && !isGpu && !finalPower.Any(s => s.DisplayName.Equals(abSensor.DisplayName, StringComparison.OrdinalIgnoreCase)))
                    {
                        finalPower.Add(abSensor);
                        usedAb = true;
                    }
                }
            }

            finalPower.Sort((a, b) =>
            {
                int ra = GetRank(a.DisplayName);
                int rb = GetRank(b.DisplayName);
                return ra != rb ? ra.CompareTo(rb) : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            connected = finalPower.Count > 0 || ssdDrives.Count > 0 || (abSnapshot?.Connected ?? false);
            sourceLabel = (lhmPower.Count > 0, usedAb) switch
            {
                (true, true) => "LHM + Afterburner",
                (true, false) => IsAdministrator ? "LHM (Admin)" : "LHM",
                (false, true) => "Afterburner + LHM",
                _ => "Menunggu sensor"
            };
            statusMessage = finalPower.Count > 0
                ? $"{finalPower.Count} sensor Watt"
                : "Menunggu MSI Afterburner / izin Admin";
        }

        double totalWatts = Math.Round(finalPower.Sum(s => s.Watts), 1);

        // Add unified virtual sensors (FPS, Frametime, 1% Low, Total PC Power) so ALL monitoring is in ONE Sensor Picker
        var gs = gameStats ?? new LiveGameStats(false, "", 0, 0, 0);
        allLhmSensors.Insert(0, new CustomSensorItem(
            Id: IdTotalPower,
            HardwareName: "Game & System (Built-in)",
            HardwareType: "Performance",
            SensorName: "Total PC Power",
            SensorType: "Power",
            Value: (float)totalWatts,
            FormattedValue: $"{totalWatts:0.0} W",
            CompactValue: $"{totalWatts:0.#}W",
            ShortLabel: "Total",
            CompactLabel: "PWR"
        ));
        allLhmSensors.Insert(0, new CustomSensorItem(
            Id: IdOnePercentLow,
            HardwareName: "Game & System (Built-in)",
            HardwareType: "Performance",
            SensorName: "1% Low FPS",
            SensorType: "Framerate",
            Value: (float)gs.OnePercentLowFps,
            FormattedValue: gs.Active ? $"{gs.OnePercentLowFps:0} FPS" : "-- FPS",
            CompactValue: gs.Active ? $"{gs.OnePercentLowFps:0}" : "--",
            ShortLabel: "1% Low",
            CompactLabel: "1%L"
        ));
        allLhmSensors.Insert(0, new CustomSensorItem(
            Id: IdFrametimeGraph,
            HardwareName: "Game & System (Built-in)",
            HardwareType: "Performance",
            SensorName: "Frametime Graph (RTSS)",
            SensorType: "Graph",
            Value: (float)gs.FrametimeMs,
            FormattedValue: "RTSS Graph",
            CompactValue: "Graph",
            ShortLabel: "FT Graph",
            CompactLabel: "FTG"
        ));
        allLhmSensors.Insert(0, new CustomSensorItem(
            Id: IdFrametime,
            HardwareName: "Game & System (Built-in)",
            HardwareType: "Performance",
            SensorName: "Frametime",
            SensorType: "Frametime",
            Value: (float)gs.FrametimeMs,
            FormattedValue: gs.Active ? $"{gs.FrametimeMs:0.0} ms" : "-- ms",
            CompactValue: gs.Active ? $"{gs.FrametimeMs:0.0}ms" : "--",
            ShortLabel: "Frametime",
            CompactLabel: "FT"
        ));
        allLhmSensors.Insert(0, new CustomSensorItem(
            Id: IdFps,
            HardwareName: "Game & System (Built-in)",
            HardwareType: "Performance",
            SensorName: "Framerate (FPS)",
            SensorType: "Framerate",
            Value: (float)gs.Fps,
            FormattedValue: gs.Active ? $"{gs.Fps:0} FPS" : "-- FPS",
            CompactValue: gs.Active ? $"{gs.Fps:0}" : "--",
            ShortLabel: "FPS",
            CompactLabel: "FPS"
        ));

        var gaming = ExtractGamingTelemetry(allLhmSensors);

        return new MonitorSnapshot(
            Connected: connected,
            SourceLabel: sourceLabel,
            StatusMessage: statusMessage,
            IsAdministrator: IsAdministrator,
            PowerSensors: finalPower,
            SsdDrives: ssdDrives,
            AllLhmSensors: allLhmSensors,
            Gaming: gaming,
            TotalWatts: totalWatts,
            Timestamp: DateTime.Now
        );
    }

    public static List<string> BuildAfterburnerRtssPreset(IReadOnlyList<CustomSensorItem> all)
    {
        var ids = new List<string>();
        void AddIfFound(CustomSensorItem? s)
        {
            if (s != null && !ids.Contains(s.Id, StringComparer.OrdinalIgnoreCase)) ids.Add(s.Id);
        }

        // GPU row: Temp, Load, Power, Fan %, Fan RPM
        var gpu = all.Where(s => s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Temperature" && s.SensorName.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                   ?? gpu.FirstOrDefault(s => s.SensorType == "Temperature"));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Power"));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Control" && s.SensorName.Contains("Fan", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Fan"));

        // MEM row: VRAM Used
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "SmallData" && s.SensorName.Contains("Memory Used", StringComparison.OrdinalIgnoreCase)));

        // CPU row: Temp, Load, Clock, Power
        var cpu = all.Where(s => s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Temperature" && (s.SensorName.Contains("Tctl", StringComparison.OrdinalIgnoreCase) || s.SensorName.Contains("Package", StringComparison.OrdinalIgnoreCase)))
                   ?? cpu.FirstOrDefault(s => s.SensorType == "Temperature"));
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Equals("CPU Total", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Clock" && s.SensorName.Contains("Core #1", StringComparison.OrdinalIgnoreCase))
                   ?? cpu.FirstOrDefault(s => s.SensorType == "Clock"));
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Power" && s.SensorName.Contains("Package", StringComparison.OrdinalIgnoreCase))
                   ?? cpu.FirstOrDefault(s => s.SensorType == "Power"));

        // RAM row: Memory Used
        var ram = all.Where(s => s.HardwareType.Equals("Memory", StringComparison.OrdinalIgnoreCase) && !s.HardwareName.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(ram.FirstOrDefault(s => s.SensorType == "Data" && s.SensorName.Equals("Memory Used", StringComparison.OrdinalIgnoreCase)));

        // SSD row: Temp, Total Activity, Read Rate, Write Rate
        var ssd = all.Where(s => s.HardwareType.Equals("Storage", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Temperature"));
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Total Activity", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Throughput" && s.SensorName.Contains("Read", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Throughput" && s.SensorName.Contains("Write", StringComparison.OrdinalIgnoreCase)));

        // FPS & Frametime row
        ids.Add(IdFps);
        ids.Add(IdFrametime);

        return ids;
    }

    public static List<string> BuildBottleneckLogPreset(IReadOnlyList<CustomSensorItem> all)
    {
        var ids = new List<string>();
        void AddIfFound(CustomSensorItem? s)
        {
            if (s != null && !ids.Contains(s.Id, StringComparer.OrdinalIgnoreCase)) ids.Add(s.Id);
        }

        // GPU deep diagnostics: Core/Memory Clock, Hotspot, Fan RPM, Bus/Memory Controller Load
        var gpu = all.Where(s => s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Clock" && s.SensorName.Contains("Core", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Clock" && s.SensorName.Contains("Memory", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Temperature" && s.SensorName.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Memory Controller", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(gpu.FirstOrDefault(s => s.SensorType == "Fan"));

        // CPU deep diagnostics: Core #1 Clock, Core Max/Average Clock, Bus/Core Voltage
        var cpu = all.Where(s => s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Clock" && s.SensorName.Contains("Core #1", StringComparison.OrdinalIgnoreCase))
                   ?? cpu.FirstOrDefault(s => s.SensorType == "Clock"));
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Core Max", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(cpu.FirstOrDefault(s => s.SensorType == "Voltage" && (s.SensorName.Contains("Core", StringComparison.OrdinalIgnoreCase) || s.SensorName.Contains("VID", StringComparison.OrdinalIgnoreCase))));

        // RAM: Available GB
        var ram = all.Where(s => s.HardwareType.Equals("Memory", StringComparison.OrdinalIgnoreCase) && !s.HardwareName.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(ram.FirstOrDefault(s => s.SensorType == "Data" && s.SensorName.Equals("Memory Available", StringComparison.OrdinalIgnoreCase)));

        // SSD deep diagnostics: Read Activity, Write Activity, Used Space
        var ssd = all.Where(s => s.HardwareType.Equals("Storage", StringComparison.OrdinalIgnoreCase)).ToList();
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Read Activity", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Write Activity", StringComparison.OrdinalIgnoreCase)));
        AddIfFound(ssd.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Used Space", StringComparison.OrdinalIgnoreCase)));

        return ids;
    }

    private static GamingTelemetry ExtractGamingTelemetry(IReadOnlyList<CustomSensorItem> all)
    {
        var gpuSensors = all.Where(s => s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)).ToList();
        var cpuSensors = all.Where(s => s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        var memSensors = all.Where(s =>
            s.HardwareType.Equals("Memory", StringComparison.OrdinalIgnoreCase) &&
            !s.HardwareName.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList();

        // GPU Temp & Load
        var gpuTemp = gpuSensors.FirstOrDefault(s => s.SensorType == "Temperature" && s.SensorName.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                   ?? gpuSensors.FirstOrDefault(s => s.SensorType == "Temperature");
        var gpuLoad = gpuSensors.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                   ?? gpuSensors.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Contains("Core", StringComparison.OrdinalIgnoreCase));

        // VRAM Used & Total (LHM reports GPU Memory Used/Total as SmallData in MB)
        var vramUsed = gpuSensors.FirstOrDefault(s => s.SensorType == "SmallData" && s.SensorName.Contains("Memory Used", StringComparison.OrdinalIgnoreCase));
        var vramTotal = gpuSensors.FirstOrDefault(s => s.SensorType == "SmallData" && s.SensorName.Contains("Memory Total", StringComparison.OrdinalIgnoreCase));

        // CPU Temp & Load
        var cpuTemp = cpuSensors.FirstOrDefault(s => s.SensorType == "Temperature" &&
                        (s.SensorName.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                         s.SensorName.Contains("Package", StringComparison.OrdinalIgnoreCase)))
                   ?? cpuSensors.FirstOrDefault(s => s.SensorType == "Temperature" && s.SensorName.Contains("Core", StringComparison.OrdinalIgnoreCase))
                   ?? cpuSensors.FirstOrDefault(s => s.SensorType == "Temperature");
        var cpuLoad = cpuSensors.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))
                   ?? cpuSensors.FirstOrDefault(s => s.SensorType == "Load");

        // RAM Used, Available, Load (LHM reports Memory Used/Available as Data in GB)
        var ramUsed = memSensors.FirstOrDefault(s => s.SensorType == "Data" && s.SensorName.Equals("Memory Used", StringComparison.OrdinalIgnoreCase));
        var ramAvail = memSensors.FirstOrDefault(s => s.SensorType == "Data" && s.SensorName.Equals("Memory Available", StringComparison.OrdinalIgnoreCase));
        var ramLoad = memSensors.FirstOrDefault(s => s.SensorType == "Load" && s.SensorName.Equals("Memory", StringComparison.OrdinalIgnoreCase));

        double? ramTotalGb = (ramUsed != null && ramAvail != null)
            ? Math.Round(ramUsed.Value + ramAvail.Value, 1)
            : null;

        return new GamingTelemetry(
            GpuTempC: gpuTemp != null ? Math.Round(gpuTemp.Value, 0) : null,
            GpuLoadPercent: gpuLoad != null ? Math.Round(gpuLoad.Value, 0) : null,
            VramUsedGb: vramUsed != null ? Math.Round(vramUsed.Value / 1024.0, 1) : null,
            VramTotalGb: vramTotal != null ? Math.Round(vramTotal.Value / 1024.0, 1) : null,
            CpuTempC: cpuTemp != null ? Math.Round(cpuTemp.Value, 0) : null,
            CpuLoadPercent: cpuLoad != null ? Math.Round(cpuLoad.Value, 0) : null,
            RamUsedGb: ramUsed != null ? Math.Round(ramUsed.Value, 1) : null,
            RamTotalGb: ramTotalGb,
            RamLoadPercent: ramLoad != null ? Math.Round(ramLoad.Value, 0) : null
        );
    }

    private void EnsureLhmInitialized()
    {
        if (_lhmInitialized || _isDisposed) return;

        lock (_lhmLock)
        {
            if (_lhmInitialized || _isDisposed) return;
            try
            {
                _computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = true,
                    IsMotherboardEnabled = true,
                    IsControllerEnabled = true,
                    IsNetworkEnabled = true,
                    IsPsuEnabled = true,
                    IsBatteryEnabled = true,
                    IsStorageEnabled = true
                };
                _computer.Open();
            }
            catch
            {
                _computer = null;
            }
            finally
            {
                _lhmInitialized = true;
            }
        }
    }

    private (List<WattSensor> power, List<SsdMetrics> ssds, List<CustomSensorItem> allSensors, bool ok) ReadLibreHardwareMonitor(bool readPower)
    {
        var powerSensors = new List<WattSensor>();
        var ssdDrives = new List<SsdMetrics>();
        var allSensors = new List<CustomSensorItem>();
        var seenSensorIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        lock (_lhmLock)
        {
            if (_computer == null)
            {
                return (powerSensors, ssdDrives, allSensors, false);
            }

            int gpuCount = _computer.Hardware.Count(h =>
                h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel);
            int gpuIndex = 0;
            int ssdIndex = 0;
            bool updateSlowHwNow = (DateTime.UtcNow - _lastSlowHwUpdateUtc).TotalMilliseconds >= 950;
            if (updateSlowHwNow) _lastSlowHwUpdateUtc = DateTime.UtcNow;

            foreach (var hw in _computer.Hardware)
            {
                try
                {
                    // Always update fast-changing gaming/bottleneck hardware (CPU, GPU, Storage/SSD) every tick (even 200ms).
                    // Throttle slower hardware (Motherboard, Network, Memory, Controller) to ~1s to keep 200ms mode ultra-light.
                    bool isFastHw = hw.HardwareType is HardwareType.Cpu
                        or HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel
                        or HardwareType.Storage;

                    if (isFastHw || updateSlowHwNow)
                    {
                        UpdateHardwareRecursive(hw);
                    }

                    // Collect every unique valid LHM sensor for the Sensor Picker
                    CollectAllSensors(hw, hw.Name, hw.HardwareType.ToString(), allSensors, seenSensorIds);

                    if (hw.HardwareType == HardwareType.Storage)
                    {
                        ssdIndex++;
                        var ssd = ExtractSsdMetrics(hw, ssdIndex);
                        if (ssd != null)
                        {
                            ssdDrives.Add(ssd);
                        }
                        continue;
                    }

                    if (!readPower) continue;

                    if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                    {
                        string prefix = gpuCount > 1 ? $"GPU{gpuIndex + 1}" : "GPU";
                        var picked = PickPrimaryGpuPower(hw);
                        if (picked?.Value is float w && IsValidWatt(w))
                        {
                            powerSensors.Add(new WattSensor(picked.Name, prefix, Math.Round(w, 1), (uint)gpuIndex, 0));
                        }
                        gpuIndex++;
                    }
                    else if (hw.HardwareType == HardwareType.Cpu)
                    {
                        AddCpuPowerSensors(hw, powerSensors);
                    }
                    else if (hw.HardwareType is HardwareType.Psu or HardwareType.Battery or HardwareType.Motherboard or HardwareType.Memory)
                    {
                        AddOtherPowerSensors(hw, powerSensors);
                    }
                }
                catch
                {
                    // Ignore individual hardware errors
                }
            }
        }

        return (powerSensors, ssdDrives, allSensors, true);
    }

    private static void CollectAllSensors(
        IHardware hw,
        string rootHwName,
        string hwType,
        List<CustomSensorItem> target,
        HashSet<string> seenIds)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.Value is not float val || float.IsNaN(val) || float.IsInfinity(val)) continue;

            string id = s.Identifier.ToString();
            if (!seenIds.Add(id)) continue;

            string formatted = FormatSensorValue(s.SensorType, val);
            string compactVal = FormatSensorValueCompact(s.SensorType, val);
            string shortLabel = MakeShortLabel(hw.HardwareType, s.Name);
            string compactLabel = MakeCompactLabel(hw.HardwareType, s.SensorType, s.Name);

            target.Add(new CustomSensorItem(
                Id: id,
                HardwareName: string.IsNullOrWhiteSpace(rootHwName) ? hw.Name : rootHwName,
                HardwareType: hwType,
                SensorName: s.Name,
                SensorType: s.SensorType.ToString(),
                Value: val,
                FormattedValue: formatted,
                CompactValue: compactVal,
                ShortLabel: shortLabel,
                CompactLabel: compactLabel
            ));
        }

        foreach (var sub in hw.SubHardware)
        {
            CollectAllSensors(sub, rootHwName, hwType, target, seenIds);
        }
    }

    private static SsdMetrics? ExtractSsdMetrics(IHardware drive, int index)
    {
        var sensors = GetAllSensors(drive).ToList();

        var tempSensor = PickPrimaryStorageTemperature(sensors);
        double? temp = tempSensor?.Value is float t && !float.IsNaN(t) && t > 0 && t < 130 ? Math.Round(t, 0) : null;

        var activitySensor = sensors.FirstOrDefault(s =>
            s.SensorType == SensorType.Load &&
            (s.Name.Contains("Total Activity", StringComparison.OrdinalIgnoreCase) ||
             s.Name.Equals("Load", StringComparison.OrdinalIgnoreCase)));
        double? activity = activitySensor?.Value is float a && !float.IsNaN(a) && a >= 0 ? Math.Round(a, 0) : null;

        var usedSensor = sensors.FirstOrDefault(s =>
            s.SensorType == SensorType.Load &&
            s.Name.Contains("Used Space", StringComparison.OrdinalIgnoreCase));
        double? used = usedSensor?.Value is float u && !float.IsNaN(u) && u >= 0 ? Math.Round(u, 0) : null;

        var readSensor = sensors.FirstOrDefault(s =>
            s.SensorType == SensorType.Throughput &&
            s.Name.Contains("Read", StringComparison.OrdinalIgnoreCase));
        double? readBps = readSensor?.Value is float r && !float.IsNaN(r) && r >= 0 ? r : null;

        var writeSensor = sensors.FirstOrDefault(s =>
            s.SensorType == SensorType.Throughput &&
            s.Name.Contains("Write", StringComparison.OrdinalIgnoreCase));
        double? writeBps = writeSensor?.Value is float w && !float.IsNaN(w) && w >= 0 ? w : null;

        if (temp == null && activity == null && readBps == null && writeBps == null)
        {
            return null;
        }

        string driveName = string.IsNullOrWhiteSpace(drive.Name) ? $"SSD {index}" : drive.Name.Trim();
        return new SsdMetrics(
            DriveName: driveName,
            ShortName: ShortenDriveName(driveName, index),
            TemperatureC: temp,
            ActivityPercent: activity,
            UsedSpacePercent: used,
            ReadBytesPerSec: readBps,
            WriteBytesPerSec: writeBps
        );
    }

    public static string FormatThroughput(double bytesPerSec, bool compact = false)
    {
        if (bytesPerSec >= 1024.0 * 1024.0 * 1024.0)
        {
            double gbs = bytesPerSec / (1024.0 * 1024.0 * 1024.0);
            return compact ? $"{gbs:0.0}GB" : $"{gbs:0.0} GB/s";
        }
        if (bytesPerSec >= 1024.0 * 1024.0)
        {
            double mbs = bytesPerSec / (1024.0 * 1024.0);
            return compact
                ? (mbs >= 10 ? $"{mbs:0}MB" : $"{mbs:0.0}MB")
                : $"{mbs:0.0} MB/s";
        }
        if (bytesPerSec >= 1024.0)
        {
            double kbs = bytesPerSec / 1024.0;
            return compact ? $"{kbs:0}KB" : $"{kbs:0} KB/s";
        }
        return compact ? "0KB" : "0 KB/s";
    }

    public static string FormatSensorValueCompact(SensorType type, float value) => type switch
    {
        SensorType.Power => $"{value:0.#}W",
        SensorType.Temperature => $"{value:0}°",
        SensorType.Load => $"{value:0}%",
        SensorType.Throughput => FormatThroughput(value, compact: true),
        SensorType.Clock => value >= 1000 ? $"{value / 1000.0:0.0}G" : $"{value:0}M",
        SensorType.Fan => $"{value:0}",
        SensorType.Voltage => $"{value:0.00}V",
        SensorType.Current => $"{value:0.#}A",
        SensorType.Data => $"{value:0.#}G",
        SensorType.SmallData => $"{value:0}M",
        SensorType.Control => $"{value:0}%",
        SensorType.Level => $"{value:0}%",
        _ => $"{value:0.#}"
    };

    private static string MakeCompactLabel(HardwareType hwType, SensorType sensorType, string sensorName)
    {
        string n = sensorName.ToLowerInvariant();

        // Storage / SSD ultra-compact badges
        if (hwType == HardwareType.Storage)
        {
            if (n.Contains("read rate")) return "R";
            if (n.Contains("write rate")) return "W";
            if (n.Contains("read activity")) return "RA";
            if (n.Contains("write activity")) return "WA";
            if (n.Contains("total activity") || n == "load") return "A";
            if (n.Contains("used space")) return "U";
            if (n.Contains("available") || n.Contains("free")) return "F";
            if (sensorType == SensorType.Temperature) return "SSD";
            if (n.Contains("data read")) return "DR";
            if (n.Contains("data written")) return "DW";
            return "S";
        }

        // Network ultra-compact badges
        if (hwType == HardwareType.Network)
        {
            if (n.Contains("upload")) return "↑";
            if (n.Contains("download")) return "↓";
            return "N";
        }

        // CPU / GPU / RAM / Motherboard / Fan
        if (hwType == HardwareType.Cpu)
        {
            if (sensorType == SensorType.Power) return "C";
            if (sensorType == SensorType.Temperature) return "CT";
            if (sensorType == SensorType.Load) return "CL";
            if (sensorType == SensorType.Clock) return "CC";
            return "C";
        }

        if (hwType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
        {
            if (sensorType == SensorType.Power) return "G";
            if (sensorType == SensorType.Temperature) return "GT";
            if (sensorType == SensorType.Load) return "GL";
            if (sensorType == SensorType.Clock) return "GC";
            if (sensorType == SensorType.Fan) return "GF";
            if (sensorType == SensorType.SmallData) return "VRAM";
            return "G";
        }

        if (hwType == HardwareType.Memory)
        {
            if (sensorType == SensorType.Load) return "RAM";
            if (n.Contains("used")) return "RU";
            if (n.Contains("available")) return "RF";
            return "M";
        }

        if (sensorType == SensorType.Fan) return "FAN";
        if (sensorType == SensorType.Temperature) return "T";
        if (sensorType == SensorType.Voltage) return "V";
        if (sensorType == SensorType.Power) return "P";

        // Fallback: initials up to 3 chars
        var parts = sensorName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
        {
            return string.Concat(parts.Take(2).Select(p => char.ToUpperInvariant(p[0])));
        }
        return sensorName.Length > 3 ? sensorName[..3].ToUpperInvariant() : sensorName.ToUpperInvariant();
    }

    public static string FormatSensorValue(SensorType type, float value) => type switch
    {
        SensorType.Power => $"{value:0.0} W",
        SensorType.Temperature => $"{value:0}°C",
        SensorType.Load => $"{value:0}%",
        SensorType.Throughput => FormatThroughput(value),
        SensorType.Clock => $"{value:0} MHz",
        SensorType.Fan => $"{value:0} RPM",
        SensorType.Voltage => $"{value:0.00} V",
        SensorType.Current => $"{value:0.0} A",
        SensorType.Data => $"{value:0.0} GB",
        SensorType.SmallData => $"{value:0} MB",
        SensorType.Control => $"{value:0}%",
        SensorType.Level => $"{value:0}%",
        SensorType.Frequency => $"{value:0} Hz",
        _ => $"{value:0.0}"
    };

    private static string MakeShortLabel(HardwareType hwType, string sensorName)
    {
        string prefix = hwType switch
        {
            HardwareType.Cpu => "CPU",
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "GPU",
            HardwareType.Memory => "RAM",
            HardwareType.Storage => "SSD",
            HardwareType.Network => "NET",
            HardwareType.Motherboard or HardwareType.SuperIO => "MB",
            HardwareType.Battery => "BAT",
            HardwareType.Psu => "PSU",
            _ => ""
        };

        string clean = sensorName
            .Replace("CPU ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("GPU ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Temperature", "Temp", StringComparison.OrdinalIgnoreCase)
            .Replace("Total Activity", "Act", StringComparison.OrdinalIgnoreCase)
            .Replace("Read Rate", "Read", StringComparison.OrdinalIgnoreCase)
            .Replace("Write Rate", "Write", StringComparison.OrdinalIgnoreCase)
            .Trim();

        if (clean.Length > 14) clean = clean[..14];
        return string.IsNullOrEmpty(prefix) ? clean : $"{prefix} {clean}";
    }

    private static void UpdateHardwareRecursive(IHardware hw)
    {
        hw.Update();
        foreach (var sub in hw.SubHardware)
        {
            UpdateHardwareRecursive(sub);
        }
    }

    private static IEnumerable<ISensor> GetAllSensors(IHardware hw)
    {
        foreach (var s in hw.Sensors) yield return s;
        foreach (var sub in hw.SubHardware)
        {
            foreach (var s in GetAllSensors(sub)) yield return s;
        }
    }

    private static ISensor? PickPrimaryGpuPower(IHardware gpu)
    {
        var powers = GetAllSensors(gpu)
            .Where(s => s.SensorType == SensorType.Power && s.Value.HasValue && IsValidWatt(s.Value.Value))
            .ToList();

        if (powers.Count == 0) return null;

        return powers.FirstOrDefault(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
            ?? powers.FirstOrDefault(s => s.Name.Equals("GPU Power", StringComparison.OrdinalIgnoreCase))
            ?? powers.FirstOrDefault(s => s.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
            ?? powers.FirstOrDefault(s => s.Name.Contains("Board", StringComparison.OrdinalIgnoreCase))
            ?? powers.First();
    }

    private static void AddCpuPowerSensors(IHardware cpu, List<WattSensor> target)
    {
        var powers = GetAllSensors(cpu)
            .Where(s => s.SensorType == SensorType.Power && s.Value.HasValue && IsValidWatt(s.Value.Value))
            .ToList();

        if (powers.Count == 0) return;

        var package = powers.FirstOrDefault(s => s.Name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase))
                   ?? powers.FirstOrDefault(s => s.Name.Equals("Package", StringComparison.OrdinalIgnoreCase))
                   ?? powers.FirstOrDefault(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                   ?? powers.FirstOrDefault(s => s.Name.Equals("CPU Cores", StringComparison.OrdinalIgnoreCase));

        if (package?.Value is float pkgW)
        {
            target.Add(new WattSensor(package.Name, "CPU", Math.Round(pkgW, 1), 0xFFFFFFFF, 0));
        }

        var dram = powers.FirstOrDefault(s =>
            s.Name.Contains("DRAM", StringComparison.OrdinalIgnoreCase) ||
            s.Name.Equals("CPU Memory", StringComparison.OrdinalIgnoreCase));

        if (dram?.Value is float dramW && dramW > 0.1f)
        {
            target.Add(new WattSensor(dram.Name, "DRAM", Math.Round(dramW, 1), 0xFFFFFFFF, 0));
        }
    }

    private static void AddOtherPowerSensors(IHardware hw, List<WattSensor> target)
    {
        var powers = GetAllSensors(hw)
            .Where(s => s.SensorType == SensorType.Power && s.Value.HasValue && IsValidWatt(s.Value.Value) && s.Value.Value > 0.1f)
            .ToList();

        foreach (var p in powers)
        {
            if (p.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Contains("GPU", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string label = hw.HardwareType switch
            {
                HardwareType.Battery => "Battery",
                HardwareType.Psu => "PSU",
                HardwareType.Memory => "RAM",
                _ => p.Name
            };

            if (!target.Any(x => x.DisplayName.Equals(label, StringComparison.OrdinalIgnoreCase)))
            {
                target.Add(new WattSensor(p.Name, label, Math.Round(p.Value!.Value, 1), 0xFFFFFFFF, 0));
            }
        }
    }

    private static ISensor? PickPrimaryStorageTemperature(List<ISensor> sensors)
    {
        var temps = sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue && s.Value.Value > 0 && s.Value.Value < 130)
            .ToList();

        if (temps.Count == 0) return null;

        return temps.FirstOrDefault(s => s.Name.Equals("Temperature", StringComparison.OrdinalIgnoreCase))
            ?? temps.FirstOrDefault(s => s.Name.Contains("Composite", StringComparison.OrdinalIgnoreCase))
            ?? temps.FirstOrDefault(s => !s.Name.Contains("Warning", StringComparison.OrdinalIgnoreCase) &&
                                         !s.Name.Contains("Critical", StringComparison.OrdinalIgnoreCase))
            ?? temps.First();
    }

    private static string ShortenDriveName(string name, int index)
    {
        string clean = name
            .Replace("NVMe ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("SSD ", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
        return clean.Length > 24 ? clean[..24] + "…" : clean;
    }

    private static bool IsValidWatt(float w) => !float.IsNaN(w) && !float.IsInfinity(w) && w >= 0 && w < 2000f;

    private static int GetRank(string name)
    {
        if (name.StartsWith("GPU", StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith("CPU", StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.StartsWith("DRAM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("RAM", StringComparison.OrdinalIgnoreCase)) return 2;
        return 3;
    }

    private static bool CheckIsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        lock (_lhmLock)
        {
            _isDisposed = true;
            try { _computer?.Close(); } catch { }
            _computer = null;
        }
    }
}
