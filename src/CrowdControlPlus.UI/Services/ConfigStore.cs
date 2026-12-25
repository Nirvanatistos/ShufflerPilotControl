using System.IO;
using System.Text;
using System.Text.Json;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl.Services;

public class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public string AppRoot { get; }
    public string ConfigDir { get; }
    public string ConfigFile { get; }
    public string PacksDir { get; }
    public string BizHawkDir { get; }
    public string ShufflerDir { get; }
    public string GamesDir { get; }
    public string TikTokBridgeDir { get; }

    public ConfigStore()
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        AppRoot = Directory.Exists(Path.Combine(baseDir, "BizHawk"))
            ? baseDir
            : Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "App"));

        ConfigDir = Path.Combine(AppRoot, "config");
        ConfigFile = Path.Combine(ConfigDir, "settings.json");
        PacksDir = Path.Combine(AppRoot, "packs");
        BizHawkDir = Path.Combine(AppRoot, "BizHawk");
        ShufflerDir = Path.Combine(AppRoot, "shuffler");
        GamesDir = Path.Combine(ShufflerDir, "games");
        TikTokBridgeDir = Path.Combine(AppRoot, "tiktok-bridge");

        Directory.CreateDirectory(ConfigDir);
        Directory.CreateDirectory(GamesDir);
    }

    public AppConfig LoadConfig()
    {
        if (!File.Exists(ConfigFile))
        {
            var cfg = CreateDefaultConfig();
            SaveConfig(cfg);
            return cfg;
        }

        try
        {
            var json = File.ReadAllText(ConfigFile, Encoding.UTF8);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts) ?? CreateDefaultConfig();
            cfg.ExcludedGames = new HashSet<string>(cfg.ExcludedGames, StringComparer.OrdinalIgnoreCase);
            cfg.GiftRules.RemoveAll(rule => rule.GameId != "universal" ||
                rule.EffectId is "univ_mute_audio" or "univ_pause" or "univ_spam_jump" or "univ_flight");
            foreach (var rule in cfg.GiftRules.Where(rule => rule.EffectId == "univ_rewind_jump"))
                rule.EffectId = "univ_rewind_playback";
            // Old presets stored only overrides. Recover both defaults independently.
            foreach (var rule in cfg.GiftRules)
            {
                int percent = rule.EffectId switch
                {
                    "univ_speed_2x" => 200,
                    "univ_speed_3x" => 300,
                    "univ_speed_4x" => 400,
                    "univ_speed_5x" => 500,
                    _ => 0
                };
                if (percent == 0) continue;
                rule.SpeedPercent ??= percent;
                rule.DurationSeconds ??= percent == 200 ? 10 : 8;
                rule.EffectId = "univ_speed_up";
            }
            cfg.Shuffler.EnabledPlugins.RemoveAll(plugin => plugin == "crowdcontrolplus");
            if (cfg.Shuffler.EnabledPlugins.Count == 0)
                cfg.Shuffler.EnabledPlugins.Add("shufflerpilotcontrol");
            return cfg;
        }
        catch
        {
            return CreateDefaultConfig();
        }
    }

    public void SaveConfig(AppConfig cfg)
    {
        Directory.CreateDirectory(ConfigDir);
        var json = JsonSerializer.Serialize(cfg, JsonOpts);
        File.WriteAllText(ConfigFile, json, Encoding.UTF8);
    }

    public GamesCatalog LoadGamesCatalog()
    {
        var path = Path.Combine(PacksDir, "games_catalog.json");
        if (!File.Exists(path)) return new GamesCatalog();
        try
        {
            return JsonSerializer.Deserialize<GamesCatalog>(File.ReadAllText(path, Encoding.UTF8), JsonOpts) ?? new GamesCatalog();
        }
        catch
        {
            return new GamesCatalog();
        }
    }

    public TikTokGiftsCatalog LoadGiftsCatalog()
    {
        var path = Path.Combine(PacksDir, "tiktok_gifts.json");
        if (!File.Exists(path)) return new TikTokGiftsCatalog();
        try
        {
            return JsonSerializer.Deserialize<TikTokGiftsCatalog>(File.ReadAllText(path, Encoding.UTF8), JsonOpts) ?? new TikTokGiftsCatalog();
        }
        catch
        {
            return new TikTokGiftsCatalog();
        }
    }

    public static AppConfig CreateDefaultConfig()
    {
        return new AppConfig
        {
            Language = "es",
            GiftRules = BuildRecommendedRules()
        };
    }

    public static List<GiftRule> BuildRecommendedRules() => new()
    {
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "Rosa", GameId = "universal", EffectId = "univ_speed_up", CooldownSeconds = 8 },
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "Helado", GameId = "universal", EffectId = "univ_slow_50", CooldownSeconds = 8 },
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "TikTok", GameId = "universal", EffectId = "univ_speed_up", CooldownSeconds = 8 },
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "Perfume", GameId = "universal", EffectId = "univ_invert_dpad", CooldownSeconds = 10 },
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "Donut", GameId = "universal", EffectId = "univ_force_swap", CooldownSeconds = 12 },
        new GiftRule { MatchType = RuleMatchType.ExactGift, GiftName = "Gorra", GameId = "universal", EffectId = "univ_freeze_player", CooldownSeconds = 10 },
    };
}
