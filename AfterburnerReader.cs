using System.Runtime.InteropServices;
using System.Text;

namespace PCWattWidget;

public sealed record WattSensor(
    string RawName,
    string DisplayName,
    double Watts,
    uint GpuIndex,
    uint SourceId
);

public sealed record PowerSnapshot(
    bool Connected,
    string StatusMessage,
    IReadOnlyList<WattSensor> Sensors,
    double TotalWatts,
    DateTime Timestamp
);

public sealed class AfterburnerReader
{
    private const string SharedMemoryName = "MAHMSharedMemory";
    private const uint FileMapRead = 0x0004;
    private const uint MahmSignature = 0x4D41484D; // 'MAHM'
    private const uint GlobalSensorGpuIndex = 0xFFFFFFFF;
    private const float InvalidThreshold = 1e10f;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public PowerSnapshot Read()
    {
        IntPtr handle = OpenFileMapping(FileMapRead, false, SharedMemoryName);
        if (handle == IntPtr.Zero)
        {
            return new PowerSnapshot(
                Connected: false,
                StatusMessage: "Menunggu MSI Afterburner...",
                Sensors: Array.Empty<WattSensor>(),
                TotalWatts: 0,
                Timestamp: DateTime.Now
            );
        }

        IntPtr view = IntPtr.Zero;
        try
        {
            view = MapViewOfFile(handle, FileMapRead, 0, 0, UIntPtr.Zero);
            if (view == IntPtr.Zero)
            {
                return new PowerSnapshot(
                    Connected: false,
                    StatusMessage: "Gagal membaca shared memory",
                    Sensors: Array.Empty<WattSensor>(),
                    TotalWatts: 0,
                    Timestamp: DateTime.Now
                );
            }

            uint signature = (uint)Marshal.ReadInt32(view, 0);
            if (signature != MahmSignature)
            {
                return new PowerSnapshot(
                    Connected: false,
                    StatusMessage: "MSI Afterburner tidak aktif",
                    Sensors: Array.Empty<WattSensor>(),
                    TotalWatts: 0,
                    Timestamp: DateTime.Now
                );
            }

            uint headerSize = (uint)Marshal.ReadInt32(view, 8);
            uint numEntries = (uint)Marshal.ReadInt32(view, 12);
            uint entrySize = (uint)Marshal.ReadInt32(view, 16);
            uint numGpus = (uint)Marshal.ReadInt32(view, 24);

            if (headerSize < 32 || headerSize > 4096 || entrySize < 1324 || entrySize > 65536 || numEntries > 512)
            {
                return new PowerSnapshot(
                    Connected: false,
                    StatusMessage: "Format data Afterburner tidak dikenali",
                    Sensors: Array.Empty<WattSensor>(),
                    TotalWatts: 0,
                    Timestamp: DateTime.Now
                );
            }

            var sensors = new List<WattSensor>();
            byte[] buffer = new byte[entrySize];

            for (uint i = 0; i < numEntries; i++)
            {
                IntPtr entryPtr = IntPtr.Add(view, (int)(headerSize + i * entrySize));
                Marshal.Copy(entryPtr, buffer, 0, (int)entrySize);

                string units = ReadNullTerminatedAnsi(buffer, 260, 260).Trim();
                if (!units.Equals("W", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string rawName = ReadNullTerminatedAnsi(buffer, 0, 260).Trim();
                float value = BitConverter.ToSingle(buffer, 1300);
                uint gpuIdx = BitConverter.ToUInt32(buffer, 1316);
                uint srcId = BitConverter.ToUInt32(buffer, 1320);

                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > InvalidThreshold)
                {
                    continue;
                }

                string displayName = FormatDisplayName(rawName, gpuIdx, numGpus);
                sensors.Add(new WattSensor(rawName, displayName, Math.Round(value, 1), gpuIdx, srcId));
            }

            // Sort: GPU sensors first, then CPU, then others alphabetically
            sensors.Sort((a, b) =>
            {
                int rankA = GetSortRank(a);
                int rankB = GetSortRank(b);
                if (rankA != rankB) return rankA.CompareTo(rankB);
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            double total = Math.Round(sensors.Sum(s => s.Watts), 1);
            string status = sensors.Count > 0
                ? $"Terhubung ({sensors.Count} sensor Watt)"
                : "Tidak ada sensor Watt aktif di Afterburner";

            return new PowerSnapshot(
                Connected: true,
                StatusMessage: status,
                Sensors: sensors,
                TotalWatts: total,
                Timestamp: DateTime.Now
            );
        }
        finally
        {
            if (view != IntPtr.Zero)
            {
                UnmapViewOfFile(view);
            }
            CloseHandle(handle);
        }
    }

    private static string ReadNullTerminatedAnsi(byte[] buffer, int offset, int maxLength)
    {
        int len = 0;
        while (len < maxLength && buffer[offset + len] != 0)
        {
            len++;
        }
        return Encoding.Latin1.GetString(buffer, offset, len);
    }

    private static string FormatDisplayName(string rawName, uint gpuIdx, uint numGpus)
    {
        if (gpuIdx != GlobalSensorGpuIndex)
        {
            string gpuPrefix = numGpus > 1 ? $"GPU{gpuIdx + 1}" : "GPU";
            if (rawName.Equals("Power", StringComparison.OrdinalIgnoreCase) ||
                rawName.Equals("GPU power", StringComparison.OrdinalIgnoreCase))
            {
                return gpuPrefix;
            }
            return $"{gpuPrefix} {rawName.Replace("power", "", StringComparison.OrdinalIgnoreCase).Trim()}".Trim();
        }

        if (rawName.Equals("CPU power", StringComparison.OrdinalIgnoreCase))
        {
            return "CPU";
        }

        string cleaned = rawName.Replace(" power", "", StringComparison.OrdinalIgnoreCase).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? rawName : cleaned;
    }

    private static int GetSortRank(WattSensor sensor)
    {
        if (sensor.GpuIndex != GlobalSensorGpuIndex) return 0;
        if (sensor.DisplayName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase)) return 1;
        return 2;
    }
}
