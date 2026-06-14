using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Spt.Location;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Services;
using System.Reflection;
using System.Text.Json;

namespace GhostVariableRaidTimer;

// ─── Mod metadata ─────────────────────────────────────────────────────────────

public record ModMetadata : AbstractModMetadata
{
    public override string ModGuid { get; init; } = "com.ghost.variableraidtimer";
    public override string Name { get; init; } = "Ghost-VariableRaidTimer";
    public override string Author { get; init; } = "Lame-Ghost";
    public override List<string>? Contributors { get; init; }
    public override SemanticVersioning.Version Version { get; init; } = new("2.0.0");
    public override SemanticVersioning.Range SptVersion { get; init; } = new("~4.0.0");
    public override List<string>? Incompatibilities { get; init; }
    public override Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public override string? Url { get; init; }
    public override bool? IsBundleMod { get; init; }
    public override string License { get; init; } = "MIT";
}

// ─── Config ───────────────────────────────────────────────────────────────────

public class VariableRaidConfig
{
    /// <summary>Maximum variance applied, as a percentage of the base map time.</summary>
    public int MaxVariancePercent { get; set; } = 50;

    /// <summary>
    /// Controls the probability of getting a longer or shorter raid.
    /// P(longer) = Bias / (1 + Bias)
    ///   0     → always shorter
    ///   0.33  → ~3 in 4 chance of shorter
    ///   0.5   → ~2 in 3 chance of shorter
    ///   1     → 50/50, no bias
    ///   2     → ~2 in 3 chance of longer
    ///   3     → ~3 in 4 chance of longer
    ///   999   → always longer
    /// </summary>
    public double Bias { get; set; } = 0.6;

    /// <summary>Absolute floor in minutes — result will never go below this.</summary>
    public int MinimumRaidTimeMinutes { get; set; } = 10;
}

// ─── Loader ───────────────────────────────────────────────────────────────────

[Injectable(TypePriority = OnLoadOrder.PreSptModLoader)]
public class VariableRaidTimerLoader(
    ISptLogger<VariableRaidTimerLoader> logger,
    ConfigureOfflineRaidPatch patch) : IOnLoad
{
    private static readonly string ConfigPath = Path.Combine(
        Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
        "config.json"
    );

    public Task OnLoad()
    {
        var config = LoadConfig();
        ConfigureOfflineRaidPatch.Config = config;
        patch.Enable();
        logger.Success($"[Ghost-VariableRaidTimer] Loaded — MaxVariance: {config.MaxVariancePercent}% | Bias: {config.Bias} | MinTime: {config.MinimumRaidTimeMinutes}m");
        return Task.CompletedTask;
    }

    private static VariableRaidConfig LoadConfig()
    {
        if (!File.Exists(ConfigPath))
            return new VariableRaidConfig();

        try
        {
            var json = File.ReadAllText(ConfigPath);
            return JsonSerializer.Deserialize<VariableRaidConfig>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            ) ?? new VariableRaidConfig();
        }
        catch
        {
            return new VariableRaidConfig();
        }
    }
}

// ─── Harmony patch ────────────────────────────────────────────────────────────

[Injectable]
public class ConfigureOfflineRaidPatch : AbstractPatch
{
    public static VariableRaidConfig Config { get; set; } = new();

    // Services stored in static fields so the static postfix can reach them.
    private static ISptLogger<ConfigureOfflineRaidPatch> _logger = null!;
    private static ProfileActivityService _profileSvc = null!;
    private static DatabaseService _databaseSvc = null!;

    private static readonly Random Rng = new();

    public ConfigureOfflineRaidPatch(
        ISptLogger<ConfigureOfflineRaidPatch> logger,
        ProfileActivityService profileSvc,
        DatabaseService databaseSvc)
    {
        _logger = logger;
        _profileSvc = profileSvc;
        _databaseSvc = databaseSvc;
    }

    protected override MethodBase GetTargetMethod()
    {
        // The ! suppresses the nullable warning — if the method doesn't exist we want a hard crash.
        return typeof(MatchController).GetMethod(nameof(MatchController.ConfigureOfflineRaid))!;
    }

    [PatchPostfix]
    public static void Postfix(GetRaidConfigurationRequestData request, MongoId sessionId)
    {
        var mapName = request.Location ?? "unknown";
        var raidData = _profileSvc.GetProfileActivityRaidData(sessionId);

        if (raidData == null)
        {
            _logger.Warning("[Ghost-VariableRaidTimer] Could not retrieve raid data — skipping.");
            return;
        }

        raidData.RaidAdjustments ??= new RaidChanges { ExitChanges = [] };

        // Always read the true base time from the DB — not from RaidAdjustments.RaidTimeMinutes.
        // ConfigureOfflineRaid fires multiple times per raid start; using the DB value means
        // each call computes from the same base instead of compounding the previous result.
        var baseTime = _databaseSvc.GetLocation(mapName.ToLowerInvariant())?.Base?.EscapeTimeLimit ?? 40.0;

        // Math.Round is required — the client deserializes EscapeTimeLimit as an integer.
        var newTime = Math.Round(Randomize(baseTime, Config));
        raidData.RaidAdjustments.RaidTimeMinutes = newTime;

        var delta = newTime - baseTime;
        var sign = delta >= 0 ? "+" : "";
        _logger.Info($"[Ghost-VariableRaidTimer] {mapName} | {sign}{delta:F0}m → {newTime:F0}m total");
    }

    private static double Randomize(double baseTime, VariableRaidConfig cfg)
    {
        var goUp = Rng.NextDouble() < cfg.Bias / (1.0 + cfg.Bias);
        var variance = Rng.NextDouble() * (cfg.MaxVariancePercent / 100.0);
        var result = goUp ? baseTime + baseTime * variance : baseTime - baseTime * variance;

        return Math.Max(result, cfg.MinimumRaidTimeMinutes);
    }
}
