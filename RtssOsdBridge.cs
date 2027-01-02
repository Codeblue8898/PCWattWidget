using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PCWattWidget;

public sealed record LiveGameStats(
    bool Active,
    string AppName,
    double Fps,
    double FrametimeMs,
    double OnePercentLowFps
);

public sealed class RtssOsdBridge : IDisposable
{
    private const string SharedMemoryName = "RTSSSharedMemoryV2";
    private const uint FileMapRead = 0x0004;
    private const uint FileMapReadWrite = 0x0006;
    private const uint RtssSignature = 0x52545353; // 'RTSS'
    private const uint GraphSignature = 0x47523030; // 'GR00'
    private const uint GraphFlagLine = 0x00000000;  // Standard line graph plotting fltData[] directly against [fltMin, fltMax]
    private const int EmbeddedBufferOffset = 4608;
    private const string OwnerName = "PCWattWidget";

    private readonly List<double> _recentFrametimesMs = new(120);
    private uint _lastTrackedPid;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public bool IsRtssRunning()
    {
        IntPtr h = OpenFileMapping(FileMapRead, false, SharedMemoryName);
        if (h == IntPtr.Zero) return false;
        CloseHandle(h);
        return true;
    }

    public bool EnsureRtssRunningIfInstalled()
    {
        if (IsRtssRunning()) return true;

        string[] candidates =
        [
            @"C:\Program Files (x86)\RivaTuner Statistics Server\RTSS.exe",
            @"C:\Program Files\RivaTuner Statistics Server\RTSS.exe"
        ];

        foreach (string path in candidates)
        {
            if (File.Exists(path))
            {
                try
                {
                    // Launch RTSS elevated (inherits Admin silently without UAC when PCWattWidget is Admin)
                    using var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = path,
                        WorkingDirectory = Path.GetDirectoryName(path),
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Minimized
                    });
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }
        return false;
    }

    public LiveGameStats ReadLiveGameStats()
    {
        IntPtr handle = OpenFileMapping(FileMapRead, false, SharedMemoryName);
        if (handle == IntPtr.Zero) return new LiveGameStats(false, "", 0, 0, 0);

        IntPtr view = IntPtr.Zero;
        try
        {
            view = MapViewOfFile(handle, FileMapRead, 0, 0, UIntPtr.Zero);
            if (view == IntPtr.Zero) return new LiveGameStats(false, "", 0, 0, 0);

            uint sig = (uint)Marshal.ReadInt32(view, 0);
            uint ver = (uint)Marshal.ReadInt32(view, 4);
            if (sig != RtssSignature || ver < 0x20000) return new LiveGameStats(false, "", 0, 0, 0);

            uint appEntrySize = (uint)Marshal.ReadInt32(view, 8);
            uint appArrOffset = (uint)Marshal.ReadInt32(view, 12);
            uint appArrSize = (uint)Marshal.ReadInt32(view, 16);
            if (appEntrySize < 284 || appEntrySize > 1_048_576 || appArrSize == 0 || appArrSize > 1024) return new LiveGameStats(false, "", 0, 0, 0);

            uint fgPid = 0;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);

            uint bestPid = 0;
            string bestName = "";
            double bestFps = 0;
            double bestFtMs = 0;
            uint bestTime1 = 0;
            bool foundForeground = false;

            uint nowTick = (uint)Environment.TickCount;

            for (int i = 0; i < (int)appArrSize; i++)
            {
                IntPtr ptr = IntPtr.Add(view, (int)(appArrOffset + i * appEntrySize));
                uint pid = (uint)Marshal.ReadInt32(ptr, 0);
                if (pid == 0) continue;

                uint time0 = (uint)Marshal.ReadInt32(ptr, 268);
                uint time1 = (uint)Marshal.ReadInt32(ptr, 272);
                uint frames = (uint)Marshal.ReadInt32(ptr, 276);
                uint frameTimeUs = (uint)Marshal.ReadInt32(ptr, 280);

                if (time1 == 0 || unchecked(nowTick - time1) > 3000) continue;

                double ftMs = frameTimeUs > 0 ? frameTimeUs / 1000.0 : 0;
                double fps = 0;
                uint dt = unchecked(time1 - time0);
                if (dt > 0 && frames > 0) fps = frames * 1000.0 / dt;
                else if (ftMs > 0.1) fps = 1000.0 / ftMs;

                if (fps <= 0.5 || fps > 2000) continue;

                // Sanity check dwFrameTime: some DX12/FrameGen frames report bogus near-zero values (< 15% of 1000/fps)
                double expectedFtMs = 1000.0 / fps;
                if (ftMs < 0.5 || ftMs > 2000.0 || ftMs < expectedFtMs * 0.15)
                {
                    ftMs = expectedFtMs;
                }

                bool isFg = fgPid != 0 && pid == fgPid;
                if (isFg || (!foundForeground && time1 >= bestTime1))
                {
                    bestPid = pid;
                    try
                    {
                        bestName = System.IO.Path.GetFileNameWithoutExtension(ReadAnsiString(IntPtr.Add(ptr, 4), 260)).Trim();
                    }
                    catch
                    {
                        bestName = "Game";
                    }
                    bestFps = fps;
                    bestFtMs = ftMs;
                    bestTime1 = time1;
                    if (isFg) foundForeground = true;
                }
            }

            if (bestPid == 0)
            {
                _recentFrametimesMs.Clear();
                _lastTrackedPid = 0;
                return new LiveGameStats(false, "", 0, 0, 0);
            }

            if (_lastTrackedPid != bestPid)
            {
                _recentFrametimesMs.Clear();
                _lastTrackedPid = bestPid;
            }

            _recentFrametimesMs.Add(bestFtMs);
            if (_recentFrametimesMs.Count > 120) _recentFrametimesMs.RemoveAt(0);

            double onePctLow = bestFps;
            if (_recentFrametimesMs.Count >= 5)
            {
                var sorted = _recentFrametimesMs.OrderByDescending(x => x).ToList();
                int topN = Math.Max(1, (int)Math.Ceiling(sorted.Count * 0.05));
                double worstAvgMs = sorted.Take(topN).Average();
                if (worstAvgMs > 0.1) onePctLow = 1000.0 / worstAvgMs;
            }

            return new LiveGameStats(
                Active: true,
                AppName: bestName,
                Fps: Math.Round(bestFps, 0),
                FrametimeMs: Math.Round(bestFtMs, 1),
                OnePercentLowFps: Math.Round(onePctLow, 0)
            );
        }
        finally
        {
            if (view != IntPtr.Zero) UnmapViewOfFile(view);
            CloseHandle(handle);
        }
    }

    /// <summary>
    /// Renders ONLY the sensors selected for RTSS in SensorPickerWindow, grouped into
    /// MSI Afterburner's classic tabular layout (GPU / MEM / CPU / RAM / SSD / PWR / D3D12).
    /// </summary>
    public bool UpdateOsd(MonitorSnapshot snapshot, LiveGameStats gameStats, WidgetSettings settings, bool isRecordingCsv = false)
    {
        if (settings.RtssSensorIds.Count == 0)
        {
            ClearOsd();
            return true;
        }

        var sensorMap = new Dictionary<string, CustomSensorItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in snapshot.AllLhmSensors) sensorMap[s.Id] = s;

        bool showFtGraph = settings.RtssSensorIds.Any(id =>
            id.Equals(HardwareMonitorService.IdFrametimeGraph, StringComparison.OrdinalIgnoreCase));

        var selected = settings.RtssSensorIds
            .Where(id => !id.Equals(HardwareMonitorService.IdFrametimeGraph, StringComparison.OrdinalIgnoreCase) && sensorMap.ContainsKey(id))
            .Select(id => sensorMap[id])
            .ToList();

        if (selected.Count == 0 && !showFtGraph)
        {
            ClearOsd();
            return true;
        }

        var inv = CultureInfo.InvariantCulture;
        bool color = settings.RtssUseColors;

        // MSI Afterburner iconic color palette + superscript unit size S0=55% + native tabular column alignment A0/A1/A2
        // C0 = Green (GPU/MEM), C1 = Blue (CPU/RAM), C2 = Orange (Values), C3 = Rose/Pink (D3D12/API), C4 = White (FPS/ms), C5 = Red (Alert), C6 = Cyan (SSD/PWR)
        string headerTags = color
            ? "<C0=22C55E><C1=38BDF8><C2=FF8800><C3=F48FB1><C4=FFFFFF><C5=F87171><C6=2DD4BF><S0=55><A0=-6><A1=6><A2=-4>"
            : "<S0=55><A0=-6><A1=6><A2=-4>";

        string Col(int idx, string text) => color ? $"<C{idx}>{text}<C>" : text;
        string Unit(string u) => $"<S0> {u}<S>";
        string AlignedCell(int cIdx, string val, string u, bool compactMode) =>
            compactMode
                ? Col(cIdx, val) + Col(cIdx, Unit(u))
                : $"<A1>{Col(cIdx, val)}<A><A2>{Col(cIdx, Unit(u))}<A>";

        // Group sensors into MSI Afterburner rows
        var rows = new Dictionary<string, List<CustomSensorItem>>(StringComparer.Ordinal);
        foreach (var s in selected)
        {
            string rowKey = GetAfterburnerRowKey(s);
            if (!rows.TryGetValue(rowKey, out var list))
            {
                list = new List<CustomSensorItem>();
                rows[rowKey] = list;
            }
            list.Add(s);
        }

        // Order rows exactly like MSI Afterburner: GPU -> MEM -> CPU -> RAM -> SSD -> PWR -> NET -> MB -> FPS (<APP>)
        var orderedKeys = rows.Keys
            .OrderBy(GetRowOrder)
            .ThenBy(k => k)
            .ToList();

        if (settings.RtssCompactSingleLine)
        {
            var chunks = new List<string>();
            foreach (var key in orderedKeys)
            {
                int labelColor = GetRowColorIndex(key);
                string rowLabel = key == "FPS" ? "<APP>" : key;
                var items = SortRowItems(key, rows[key]);
                var vals = items.Select(item => FormatAfterburnerCell(key, item, gameStats, settings, inv, color, AlignedCell, compact: true));
                chunks.Add(Col(labelColor, rowLabel) + " " + string.Join(" ", vals));
            }
            if (isRecordingCsv) chunks.Add(Col(5, "[REC]"));
            string singleOut = headerTags + string.Join("  |  ", chunks);
            if (showFtGraph) singleOut += "\n" + Col(4, "<OBJ=00000000>");
            return WriteOsdText(singleOut, embedFrametimeGraph: showFtGraph, frametimeSamples: _recentFrametimesMs);
        }

        // Multi-line MSI Afterburner exact tabular layout with native RTSS column alignment
        var lines = new List<string>();
        foreach (var key in orderedKeys)
        {
            int labelColor = GetRowColorIndex(key);
            string rowLabel = key == "FPS" ? "<APP>" : key;
            string alignedLabel = $"<A0>{Col(labelColor, rowLabel)}<A>";

            var items = SortRowItems(key, rows[key]);
            var cells = items.Select(item => FormatAfterburnerCell(key, item, gameStats, settings, inv, color, AlignedCell, compact: false));
            string recSuffix = (key == "FPS" && isRecordingCsv) ? "  " + Col(5, "[REC]") : "";
            lines.Add(alignedLabel + string.Join(" ", cells) + recSuffix);
        }

        if (isRecordingCsv && !orderedKeys.Contains("FPS"))
        {
            lines.Add(Col(5, "[REC CSV]"));
        }

        if (showFtGraph)
        {
            // RTSS native embedded frametime graph at buffer offset 0x00000000
            lines.Add(Col(4, "<OBJ=00000000>"));
        }

        if (lines.Count > 0)
        {
            lines[0] = headerTags + lines[0];
        }

        return WriteOsdText(string.Join("\n", lines), embedFrametimeGraph: showFtGraph, frametimeSamples: _recentFrametimesMs);
    }

    private static string FormatAfterburnerCell(
        string rowKey,
        CustomSensorItem item,
        LiveGameStats gameStats,
        WidgetSettings settings,
        CultureInfo inv,
        bool useColor,
        Func<int, string, string, bool, string> alignedCell,
        bool compact)
    {
        // Built-in FPS / Frametime / 1% Low (White like MSI Afterburner)
        if (item.Id.Equals(HardwareMonitorService.IdFps, StringComparison.OrdinalIgnoreCase))
        {
            return alignedCell(4, "<FR>", "FPS", compact);
        }
        if (item.Id.Equals(HardwareMonitorService.IdFrametime, StringComparison.OrdinalIgnoreCase))
        {
            return alignedCell(4, "<FT>", "ms", compact);
        }
        if (item.Id.Equals(HardwareMonitorService.IdOnePercentLow, StringComparison.OrdinalIgnoreCase))
        {
            string val = gameStats.Active ? string.Format(inv, "{0:0}", gameStats.OnePercentLowFps) : "--";
            return alignedCell(4, val, "1%L", compact);
        }

        int valColor = 2; // Classic MSI Afterburner orange for hardware values
        if (useColor)
        {
            if (rowKey == "SSD" && item.SensorType == "Load" && item.Value >= 90) valColor = 5;
            else if (item.SensorType == "Temperature")
            {
                double tempLimit = rowKey == "SSD" ? settings.AlertSsdTempC : settings.AlertCpuGpuTempC;
                if (item.Value >= tempLimit) valColor = 5;
            }
        }

        switch (item.SensorType)
        {
            case "Temperature":
                return alignedCell(valColor, string.Format(inv, "{0:0}", item.Value), "C", compact);

            case "Load":
            case "Control":
            case "Level":
                return alignedCell(valColor, string.Format(inv, "{0:0}", item.Value), "%", compact);

            case "Power":
                return alignedCell(valColor, string.Format(inv, "{0:0.0}", item.Value), "W", compact);

            case "Clock":
                return alignedCell(valColor, string.Format(inv, "{0:0}", item.Value), "MHz", compact);

            case "Fan":
                return alignedCell(valColor, string.Format(inv, "{0:0}", item.Value), "RPM", compact);

            case "Voltage":
                return alignedCell(valColor, string.Format(inv, "{0:0.00}", item.Value), "V", compact);

            case "SmallData": // GPU VRAM in MB (e.g. 5756 MB)
                return alignedCell(valColor, string.Format(inv, "{0:0}", item.Value), "MB", compact);

            case "Data":
                if (rowKey == "RAM")
                {
                    double mb = item.Value * 1024.0;
                    return alignedCell(valColor, string.Format(inv, "{0:0}", mb), "MB", compact);
                }
                return alignedCell(valColor, string.Format(inv, "{0:0.0}", item.Value), "GB", compact);

            case "Throughput":
                string prefix = item.SensorName.Contains("Read", StringComparison.OrdinalIgnoreCase) ? "R "
                              : item.SensorName.Contains("Write", StringComparison.OrdinalIgnoreCase) ? "W "
                              : item.SensorName.Contains("Download", StringComparison.OrdinalIgnoreCase) ? "D "
                              : item.SensorName.Contains("Upload", StringComparison.OrdinalIgnoreCase) ? "U "
                              : "";
                (string num, string u) = SplitThroughput(item.Value, inv);
                return alignedCell(valColor, prefix + num, u, compact);

            default:
                return alignedCell(valColor, item.FormattedValue.Replace("°", ""), "", compact);
        }
    }

    private static (string num, string unit) SplitThroughput(double bytesPerSec, CultureInfo inv)
    {
        if (bytesPerSec >= 1024.0 * 1024.0 * 1024.0)
            return (string.Format(inv, "{0:0.0}", bytesPerSec / (1024.0 * 1024.0 * 1024.0)), "GB/s");
        if (bytesPerSec >= 1024.0 * 1024.0)
        {
            double mb = bytesPerSec / (1024.0 * 1024.0);
            return (mb >= 10 ? string.Format(inv, "{0:0}", mb) : string.Format(inv, "{0:0.0}", mb), "MB/s");
        }
        if (bytesPerSec >= 1024.0)
            return (string.Format(inv, "{0:0}", bytesPerSec / 1024.0), "KB/s");
        return ("0", "KB/s");
    }

    private static string GetAfterburnerRowKey(CustomSensorItem s)
    {
        if (s.Id is HardwareMonitorService.IdFps or HardwareMonitorService.IdFrametime or HardwareMonitorService.IdOnePercentLow)
            return "FPS";
        if (s.Id == HardwareMonitorService.IdTotalPower)
            return "PWR";

        if (s.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase))
            return s.SensorType == "SmallData" ? "MEM" : "GPU";

        if (s.HardwareType.Equals("Cpu", StringComparison.OrdinalIgnoreCase)) return "CPU";
        if (s.HardwareType.Equals("Memory", StringComparison.OrdinalIgnoreCase)) return "RAM";
        if (s.HardwareType.Equals("Storage", StringComparison.OrdinalIgnoreCase)) return "SSD";
        if (s.HardwareType.Equals("Network", StringComparison.OrdinalIgnoreCase)) return "NET";
        if (s.HardwareType.Equals("Motherboard", StringComparison.OrdinalIgnoreCase) || s.HardwareType.Equals("SuperIO", StringComparison.OrdinalIgnoreCase)) return "MB";
        return "SYS";
    }

    private static int GetRowOrder(string key) => key switch
    {
        "GPU" => 0,
        "MEM" => 1,
        "CPU" => 2,
        "RAM" => 3,
        "SSD" => 4,
        "PWR" => 5,
        "NET" => 6,
        "MB" => 7,
        "FPS" => 8, // At bottom just like D3D12 in MSI Afterburner!
        _ => 9
    };

    private static int GetRowColorIndex(string key) => key switch
    {
        "GPU" or "MEM" => 0, // Green
        "CPU" or "RAM" => 1, // Sky Blue
        "SSD" or "PWR" => 6, // Teal/Cyan
        "FPS" => 3,          // Rose/Pink (D3D12)
        _ => 1
    };

    private static List<CustomSensorItem> SortRowItems(string rowKey, List<CustomSensorItem> items)
    {
        return items.OrderBy(s =>
        {
            if (rowKey == "FPS")
            {
                if (s.Id == HardwareMonitorService.IdFps) return 0;
                if (s.Id == HardwareMonitorService.IdFrametime) return 1;
                return 2;
            }
            if (rowKey == "GPU")
            {
                return s.SensorType switch
                {
                    "Temperature" => 0,
                    "Load" => 1,
                    "Power" => 2,
                    "Control" => 3,
                    "Fan" => 4,
                    "Clock" => 5,
                    _ => 6
                };
            }
            if (rowKey == "CPU")
            {
                return s.SensorType switch
                {
                    "Temperature" => 0,
                    "Load" => 1,
                    "Clock" => 2,
                    "Power" => 3,
                    _ => 4
                };
            }
            if (rowKey == "SSD")
            {
                if (s.SensorType == "Temperature") return 0;
                if (s.SensorType == "Load") return 1;
                if (s.SensorType == "Throughput" && s.SensorName.Contains("Read", StringComparison.OrdinalIgnoreCase)) return 2;
                if (s.SensorType == "Throughput" && s.SensorName.Contains("Write", StringComparison.OrdinalIgnoreCase)) return 3;
                return 4;
            }
            return 0;
        }).ToList();
    }

    public void ClearOsd()
    {
        WriteOsdText(null, embedFrametimeGraph: false, frametimeSamples: null);
    }

    private static bool WriteOsdText(string? text, bool embedFrametimeGraph = false, IReadOnlyList<double>? frametimeSamples = null)
    {
        IntPtr handle = OpenFileMapping(FileMapReadWrite, false, SharedMemoryName);
        if (handle == IntPtr.Zero) return false;

        IntPtr view = IntPtr.Zero;
        try
        {
            view = MapViewOfFile(handle, FileMapReadWrite, 0, 0, UIntPtr.Zero);
            if (view == IntPtr.Zero) return false;

            uint sig = (uint)Marshal.ReadInt32(view, 0);
            uint ver = (uint)Marshal.ReadInt32(view, 4);
            if (sig != RtssSignature || ver < 0x20000) return false;

            uint osdEntrySize = (uint)Marshal.ReadInt32(view, 20);
            uint osdArrOffset = (uint)Marshal.ReadInt32(view, 24);
            uint osdArrSize = (uint)Marshal.ReadInt32(view, 28);

            // RTSS v2.12+ OSD entries are ~299,520 bytes (because of the 256 KB+ embedded object buffer)
            if (osdEntrySize < 512 || osdEntrySize > 4_194_304 || osdArrSize < 2 || osdArrSize > 64) return false;

            int targetSlot = -1;
            int firstFreeSlot = -1;

            for (int i = 1; i < (int)osdArrSize; i++)
            {
                IntPtr entryPtr = IntPtr.Add(view, (int)(osdArrOffset + i * osdEntrySize));
                string existingOwner = ReadAnsiString(IntPtr.Add(entryPtr, 256), 256);

                if (existingOwner.Equals(OwnerName, StringComparison.Ordinal))
                {
                    targetSlot = i;
                    break;
                }
                if (firstFreeSlot == -1 && string.IsNullOrEmpty(existingOwner))
                {
                    firstFreeSlot = i;
                }
            }

            if (targetSlot == -1)
            {
                if (text == null || firstFreeSlot == -1) return false;
                targetSlot = firstFreeSlot;
            }

            IntPtr slotPtr = IntPtr.Add(view, (int)(osdArrOffset + targetSlot * osdEntrySize));

            if (text == null)
            {
                Marshal.WriteByte(slotPtr, 0, 0);
                Marshal.WriteByte(slotPtr, 256, 0);
                if (ver >= 0x20007 && osdEntrySize >= 4608)
                {
                    Marshal.WriteByte(slotPtr, 512, 0);
                }
                if (ver >= 0x2000C && osdEntrySize >= EmbeddedBufferOffset + 4)
                {
                    Marshal.WriteInt32(slotPtr, EmbeddedBufferOffset, 0);
                }
            }
            else
            {
                WriteAnsiString(IntPtr.Add(slotPtr, 256), OwnerName, 256);
                if (ver >= 0x20007 && osdEntrySize >= 4608)
                {
                    Marshal.WriteByte(slotPtr, 0, 0);
                    WriteAnsiString(IntPtr.Add(slotPtr, 512), text, 4096);
                }
                else
                {
                    WriteAnsiString(slotPtr, text, 256);
                }

                // Write RTSS_EMBEDDED_OBJECT_GRAPH at buffer offset 0 (slotPtr + 4608) for v2.12+
                const int graphSamples = 64;
                int graphBytes = 36 + graphSamples * 4;
                if (embedFrametimeGraph && ver >= 0x2000C && osdEntrySize >= EmbeddedBufferOffset + graphBytes)
                {
                    IntPtr bufPtr = IntPtr.Add(slotPtr, EmbeddedBufferOffset);
                    Marshal.WriteInt32(bufPtr, 0x00, unchecked((int)GraphSignature));       // 'GR00'
                    Marshal.WriteInt32(bufPtr, 0x04, graphBytes);                           // dwSize (36 + 64*4)
                    Marshal.WriteInt32(bufPtr, 0x08, -32);                                  // dwWidth (-32 chars)
                    Marshal.WriteInt32(bufPtr, 0x0C, -2);                                   // dwHeight (-2 lines)
                    Marshal.WriteInt32(bufPtr, 0x10, 1);                                    // dwMargin (1 px)
                    Marshal.WriteInt32(bufPtr, 0x14, unchecked((int)GraphFlagLine));        // 0 = direct line plot of fltData[] in ms
                    Marshal.WriteInt32(bufPtr, 0x18, BitConverter.SingleToInt32Bits(0.0f)); // fltMin = 0 ms
                    Marshal.WriteInt32(bufPtr, 0x1C, BitConverter.SingleToInt32Bits(40.0f));// fltMax = 40 ms
                    Marshal.WriteInt32(bufPtr, 0x20, graphSamples);                         // dwDataCount = 64

                    // Fill trailing 64-sample float array with live frametime history (ms)
                    int available = frametimeSamples?.Count ?? 0;
                    int padCount = Math.Max(0, graphSamples - available);
                    int startIdx = Math.Max(0, available - graphSamples);

                    for (int i = 0; i < graphSamples; i++)
                    {
                        float sampleMs = 0f;
                        if (i >= padCount && frametimeSamples != null)
                        {
                            sampleMs = (float)Math.Clamp(frametimeSamples[startIdx + (i - padCount)], 0.0, 40.0);
                        }
                        Marshal.WriteInt32(bufPtr, 0x24 + i * 4, BitConverter.SingleToInt32Bits(sampleMs));
                    }
                }
            }

            int frame = Marshal.ReadInt32(view, 32);
            Marshal.WriteInt32(view, 32, frame + 1);
            return true;
        }
        finally
        {
            if (view != IntPtr.Zero) UnmapViewOfFile(view);
            CloseHandle(handle);
        }
    }

    private static string ReadAnsiString(IntPtr ptr, int maxLen)
    {
        byte[] buf = new byte[maxLen];
        Marshal.Copy(ptr, buf, 0, maxLen);
        int len = Array.IndexOf(buf, (byte)0);
        if (len < 0) len = maxLen;
        return Encoding.ASCII.GetString(buf, 0, len);
    }

    private static void WriteAnsiString(IntPtr ptr, string text, int maxLen)
    {
        byte[] raw = Encoding.ASCII.GetBytes(text);
        int count = Math.Min(raw.Length, maxLen - 1);
        if (count > 0)
        {
            Marshal.Copy(raw, 0, ptr, count);
        }
        Marshal.WriteByte(ptr, count, 0);
    }

    public void Dispose()
    {
        ClearOsd();
    }
}
