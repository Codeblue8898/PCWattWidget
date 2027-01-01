using System.Globalization;
using System.IO;
using System.Text;

namespace PCWattWidget;

public sealed class SessionLogger : IDisposable
{
    private StreamWriter? _writer;
    private readonly object _lock = new();
    private List<(string Id, string Header)> _extraRtssColumns = new();

    public static string LogsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "PCWattWidget_Logs"
    );

    public bool IsRecording { get; private set; }
    public string? CurrentFilePath { get; private set; }
    public long SampleCount { get; private set; }

    public string Start(MonitorSnapshot? snapshot, WidgetSettings settings)
    {
        lock (_lock)
        {
            if (IsRecording && CurrentFilePath != null) return CurrentFilePath;

            Directory.CreateDirectory(LogsDirectory);
            string fileName = $"pcwatt_log_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
            CurrentFilePath = Path.Combine(LogsDirectory, fileName);
            SampleCount = 0;

            // Capture extra LOG-selected sensors (and RTSS-selected sensors, deduplicated) as additional CSV columns
            _extraRtssColumns = new List<(string Id, string Header)>();
            if (snapshot != null)
            {
                var map = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in snapshot.AllLhmSensors) map[s.Id] = s;

                var combinedIds = new List<string>();
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in settings.LogSensorIds)
                {
                    if (seenIds.Add(id)) combinedIds.Add(id);
                }
                foreach (var id in settings.RtssSensorIds)
                {
                    if (seenIds.Add(id)) combinedIds.Add(id);
                }

                var usedHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in combinedIds)
                {
                    // Skip virtual sensors already present in core columns
                    if (id is HardwareMonitorService.IdFps or HardwareMonitorService.IdFrametime
                        or HardwareMonitorService.IdFrametimeGraph or HardwareMonitorService.IdOnePercentLow
                        or HardwareMonitorService.IdTotalPower)
                    {
                        continue;
                    }

                    if (map.TryGetValue(id, out var item))
                    {
                        string rawHeader = SanitizeHeader($"{item.ShortLabel}_{item.SensorType}");
                        string header = rawHeader;
                        int suffix = 2;
                        while (!usedHeaders.Add(header))
                        {
                            header = $"{rawHeader}_{suffix++}";
                        }
                        _extraRtssColumns.Add((id, header));
                    }
                }
            }

            _writer = new StreamWriter(CurrentFilePath, append: false, Encoding.UTF8)
            {
                AutoFlush = false
            };

            var headerCols = new List<string>
            {
                "Timestamp","AppName","FPS","Frametime_ms","FPS_1PctLow","Total_W","WallEst_W",
                "CPU_W","GPU_W","CPU_Temp_C","CPU_Load_Pct","GPU_Temp_C","GPU_Load_Pct","VRAM_Used_GB",
                "RAM_Used_GB","RAM_Load_Pct","SSD_Temp_C","SSD_Load_Pct","SSD_Read_MBs","SSD_Write_MBs"
            };
            headerCols.AddRange(_extraRtssColumns.Select(c => c.Header));

            _writer.WriteLine(string.Join(",", headerCols));
            _writer.Flush();
            IsRecording = true;
            return CurrentFilePath;
        }
    }

    public void WriteSample(MonitorSnapshot snap, LiveGameStats game, EnergyStats? energy)
    {
        if (!IsRecording) return;

        lock (_lock)
        {
            if (!IsRecording || _writer == null) return;

            var inv = CultureInfo.InvariantCulture;
            double cpuW = snap.PowerSensors.FirstOrDefault(p => p.DisplayName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase))?.Watts ?? 0;
            double gpuW = snap.PowerSensors.FirstOrDefault(p => p.DisplayName.StartsWith("GPU", StringComparison.OrdinalIgnoreCase))?.Watts ?? 0;
            var g = snap.Gaming;

            var ssd = snap.SsdDrives.FirstOrDefault();
            double ssdReadMb = snap.SsdDrives.Sum(d => d.ReadBytesPerSec ?? 0) / (1024.0 * 1024.0);
            double ssdWriteMb = snap.SsdDrives.Sum(d => d.WriteBytesPerSec ?? 0) / (1024.0 * 1024.0);

            string app = (game.Active ? game.AppName : "Desktop")
                .Replace(',', '_')
                .Replace('"', '_')
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Trim();
            var cols = new List<string>(20 + _extraRtssColumns.Count)
            {
                snap.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", inv),
                app,
                game.Active ? game.Fps.ToString("0", inv) : "",
                game.Active ? game.FrametimeMs.ToString("0.0", inv) : "",
                game.Active ? game.OnePercentLowFps.ToString("0", inv) : "",
                snap.TotalWatts.ToString("0.0", inv),
                (energy?.EstimatedWallWatts ?? snap.TotalWatts).ToString("0.0", inv),
                cpuW.ToString("0.0", inv),
                gpuW.ToString("0.0", inv),
                g.CpuTempC?.ToString("0", inv) ?? "",
                g.CpuLoadPercent?.ToString("0", inv) ?? "",
                g.GpuTempC?.ToString("0", inv) ?? "",
                g.GpuLoadPercent?.ToString("0", inv) ?? "",
                g.VramUsedGb?.ToString("0.00", inv) ?? "",
                g.RamUsedGb?.ToString("0.00", inv) ?? "",
                g.RamLoadPercent?.ToString("0", inv) ?? "",
                ssd?.TemperatureC?.ToString("0", inv) ?? "",
                ssd?.ActivityPercent?.ToString("0", inv) ?? "",
                ssdReadMb.ToString("0.00", inv),
                ssdWriteMb.ToString("0.00", inv)
            };

            if (_extraRtssColumns.Count > 0)
            {
                var map = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in snap.AllLhmSensors) map[s.Id] = s;

                foreach (var (id, _) in _extraRtssColumns)
                {
                    if (map.TryGetValue(id, out var item))
                    {
                        cols.Add(item.Value.ToString("0.##", inv));
                    }
                    else
                    {
                        cols.Add("");
                    }
                }
            }

            try
            {
                _writer.WriteLine(string.Join(",", cols));
                SampleCount++;
                if (SampleCount % 10 == 0)
                {
                    _writer.Flush();
                }
            }
            catch
            {
                // Avoid crashing widget on transient disk IO errors
            }
        }
    }

    public (string? path, long samples) Stop()
    {
        lock (_lock)
        {
            if (!IsRecording) return (null, 0);

            IsRecording = false;
            string? path = CurrentFilePath;
            long count = SampleCount;

            try
            {
                _writer?.Flush();
                _writer?.Dispose();
            }
            catch { }

            _writer = null;
            return (path, count);
        }
    }

    private static string SanitizeHeader(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
            else if (c == ' ' || c == '-' || c == '/') sb.Append('_');
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        Stop();
    }
}
