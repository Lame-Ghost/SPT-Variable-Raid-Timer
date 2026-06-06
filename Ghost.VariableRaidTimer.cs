using Microsoft.Extensions.Logging;
using SemanticVersioning;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Services;
using System.Text.Json;

namespace Ghost.VariableRaidTimer;

public record VariableRaidTimerMetadata : AbstractModMetadata
{
    public override string Name { get; init; } = "Ghost-VariableRaidTimer";
    public override string Author { get; init; } = "Ghost";
    public override SemanticVersioning.Version Version { get; init; } = new SemanticVersioning.Version("1.0.0");
    public override string License { get; init; } = "MIT";
    public override string Url { get; init; } = "";
    public override SemanticVersioning.Range SptVersion { get; init; } = new SemanticVersioning.Range("^4.0.0");
    public override string ModGuid { get; init; } = "ghost.variableraidtimer";
    public override Dictionary<string, SemanticVersioning.Range> ModDependencies { get; init; } = [];
    public override List<string> Incompatibilities { get; init; } = [];
    public override List<string> Contributors { get; init; } = [];
    public override bool? IsBundleMod { get; init; } = false;
}

public class VariableRaidTimer : IOnBeforeEventRequestData
{
    private readonly ILogger<VariableRaidTimer> _logger;
    private readonly DatabaseService _db;
    private readonly ModConfig _config;
    private readonly Random _rng = new();

    public VariableRaidTimer(
        ILogger<VariableRaidTimer> logger,
        DatabaseService db)
    {
        _logger = logger;
        _db = db;

        var configPath = Path.Combine(AppContext.BaseDirectory, "user", "mods",
            "Ghost-VariableRaidTimer", "config", "config.json");
        var json = File.ReadAllText(configPath);
        _config = JsonSerializer.Deserialize<ModConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    public void OnBeforeEventRequestData(RaidSettings raidSettings, string url)
    {
        if (!url.Contains("raid/configuration")) return;

        var mapKey = raidSettings.Location?.ToLower();
        if (string.IsNullOrEmpty(mapKey)) return;

        var locations = _db.GetLocations();
        var locationBase = GetLocationBase(locations, mapKey);
        if (locationBase == null)
        {
            _logger.LogWarning("[VariableRaidTimer] Unknown map: {Map}", mapKey);
            return;
        }

        var baseTime = locationBase.EscapeTimeLimit;
        var maxDelta = (int)(baseTime * (_config.MaxVariancePercent / 100.0));
        var delta = ComputeDelta(maxDelta);
        var newTime = Math.Max(_config.MinimumRaidTimeMinutes, baseTime + delta);

        locationBase.EscapeTimeLimit = newTime;

        var sign = delta >= 0 ? "+" : "";
        _logger.LogInformation(
            "[VariableRaidTimer] {Map}: {Base}min -> {New}min ({Sign}{Delta}min)",
            mapKey, (int)baseTime, (int)newTime, sign, (int)delta);
    }

    private dynamic? GetLocationBase(dynamic locations, string mapKey) => mapKey switch
    {
        "bigmap" => locations.Bigmap?.Base,
        "woods" => locations.Woods?.Base,
        "shoreline" => locations.Shoreline?.Base,
        "interchange" => locations.Interchange?.Base,
        "lighthouse" => locations.Lighthouse?.Base,
        "reservbase" => locations.Reserve?.Base,
        "tarkovstreets" => locations.TarkovStreets?.Base,
        "sandbox" => locations.Suburbs?.Base,
        "laboratory" => locations.Laboratory?.Base,
        "factory4_day" => locations.Factory?.Base,
        "factory4_night" => locations.Factory?.Base,
        _ => null
    };

    private int ComputeDelta(int maxDelta)
    {
        if (!_config.AllowIncrease && !_config.AllowDecrease) return 0;
        if (_config.AllowIncrease && _config.AllowDecrease)
        {
            var roll = WeightedRandom(_config.BiasTowardLonger);
            return (int)Math.Round((roll * 2 - 1) * maxDelta);
        }
        var magnitude = (int)Math.Round(_rng.NextDouble() * maxDelta);
        return _config.AllowIncrease ? magnitude : -magnitude;
    }

    private double WeightedRandom(double weight)
    {
        var r = _rng.NextDouble();
        if (Math.Abs(weight - 0.5) < 0.001) return r;
        var exp = weight > 0.5
            ? 1.0 - (weight - 0.5) * 2.0
            : 1.0 / (weight * 2.0 + 0.01);
        return Math.Pow(r, exp);
    }
}

public class ModConfig
{
    public bool AllowIncrease { get; set; } = true;
    public bool AllowDecrease { get; set; } = true;
    public double MaxVariancePercent { get; set; } = 25;
    public double BiasTowardLonger { get; set; } = 0.5;
    public int MinimumRaidTimeMinutes { get; set; } = 5;
}