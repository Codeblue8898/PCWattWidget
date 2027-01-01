using System.IO;
using System.Text.Json;

namespace PCWattWidget;

public sealed class EnergyDailyStore
{
    public string DateKey { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
    public double TodayKwh { get; set; }
    public Dictionary<string, double> DailyHistoryKwh { get; set; } = new();
}

public sealed record EnergyStats(
    double EstimatedWallWatts,
    double SessionKwh,
    double TodayKwh,
    double SessionCostRp,
    double TodayCostRp,
    double EstimatedMonthlyCostRp
);

public sealed class EnergyTracker
{
    private static readonly string EnergyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PCWattWidget",
        "energy.json"
    );

    private readonly object _saveLock = new();
    private EnergyDailyStore _store;
    private DateTime _lastTickUtc = DateTime.UtcNow;
    private DateTime _lastSaveUtc = DateTime.UtcNow;
    private double _sessionKwh;

    public EnergyTracker()
    {
        _store = LoadStore();
    }

    public EnergyStats RecordSample(double sensorTotalWatts, WidgetSettings settings)
    {
        var now = DateTime.UtcNow;
        double deltaHours = Math.Clamp((now - _lastTickUtc).TotalHours, 0, 0.01);
        _lastTickUtc = now;

        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        if (_store.DateKey != todayKey)
        {
            _store.DateKey = todayKey;
            _store.TodayKwh = _store.DailyHistoryKwh.TryGetValue(todayKey, out var existing) ? existing : 0;
            PruneOldHistory();
        }

        double eff = Math.Clamp(settings.PsuEfficiencyPercent / 100.0, 0.5, 1.0);
        double pcWallWatts = settings.IncludePsuOverheadEstimate
            ? (sensorTotalWatts + Math.Max(0, settings.SystemOverheadWatts)) / eff
            : sensorTotalWatts;
        double externalWatts = settings.IncludePsuOverheadEstimate
            ? Math.Max(0, settings.ExternalPeripheralsWatts)
            : 0.0;
        double wallWatts = pcWallWatts + externalWatts;

        if (sensorTotalWatts > 0.1)
        {
            double deltaKwh = (wallWatts / 1000.0) * deltaHours;
            _sessionKwh += deltaKwh;
            _store.TodayKwh += deltaKwh;
            _store.DailyHistoryKwh[todayKey] = _store.TodayKwh;

            if ((now - _lastSaveUtc).TotalSeconds >= 30)
            {
                SaveStore();
                _lastSaveUtc = now;
            }
        }

        double tariff = Math.Max(0, settings.TariffPerKwhRp);
        double avgDailyKwh = _store.DailyHistoryKwh.Count > 0
            ? _store.DailyHistoryKwh.Values.Average()
            : _store.TodayKwh;

        return new EnergyStats(
            EstimatedWallWatts: Math.Round(wallWatts, 1),
            SessionKwh: _sessionKwh,
            TodayKwh: _store.TodayKwh,
            SessionCostRp: _sessionKwh * tariff,
            TodayCostRp: _store.TodayKwh * tariff,
            EstimatedMonthlyCostRp: avgDailyKwh * 30.0 * tariff
        );
    }

    public void ResetSession() => _sessionKwh = 0;

    public void ResetToday()
    {
        _sessionKwh = 0;
        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        _store.DateKey = todayKey;
        _store.TodayKwh = 0;
        _store.DailyHistoryKwh[todayKey] = 0;
        SaveStore();
    }

    public void Flush() => SaveStore();

    private void PruneOldHistory()
    {
        var cutoff = DateTime.Today.AddDays(-30);
        var toRemove = _store.DailyHistoryKwh.Keys
            .Where(k => DateTime.TryParse(k, out var dt) && dt < cutoff)
            .ToList();
        foreach (var k in toRemove) _store.DailyHistoryKwh.Remove(k);
    }

    private static EnergyDailyStore LoadStore()
    {
        string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        try
        {
            if (File.Exists(EnergyPath))
            {
                var loaded = JsonSerializer.Deserialize<EnergyDailyStore>(File.ReadAllText(EnergyPath));
                if (loaded != null)
                {
                    loaded.DailyHistoryKwh ??= new Dictionary<string, double>();
                    if (loaded.DateKey != todayKey)
                    {
                        loaded.DateKey = todayKey;
                        loaded.TodayKwh = loaded.DailyHistoryKwh.TryGetValue(todayKey, out var v) ? v : 0;
                    }
                    else
                    {
                        loaded.DailyHistoryKwh[todayKey] = loaded.TodayKwh;
                    }
                    return loaded;
                }
            }
        }
        catch { }

        return new EnergyDailyStore
        {
            DateKey = todayKey,
            TodayKwh = 0,
            DailyHistoryKwh = new Dictionary<string, double> { [todayKey] = 0 }
        };
    }

    private void SaveStore()
    {
        try
        {
            lock (_saveLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(EnergyPath)!);
                string tmpPath = EnergyPath + ".tmp";
                File.WriteAllText(tmpPath, JsonSerializer.Serialize(_store));
                File.Move(tmpPath, EnergyPath, overwrite: true);
            }
        }
        catch { }
    }
}
