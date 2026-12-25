using System.Text.Json.Serialization;

namespace ShufflerPilotControl.Models;

internal sealed record SavedSessionOption(string Id, string Name);

public class AppConfig
{
    public string Language { get; set; } = "es";
    public string TikTokUsername { get; set; } = "";
    public string LastSeenVersion { get; set; } = "1.0.0";
    public bool AutoCheckUpdates { get; set; } = true;
    public bool ShowOsdAlerts { get; set; } = true;
    public bool ShowChatPanel { get; set; } = true;
    public bool ShowConfigPanel { get; set; } = true;
    public bool AutoTestEffects { get; set; }
    public string SavedSession { get; set; } = "";
    public string InputCorner { get; set; } = "top-right";
    public ShufflerSettings Shuffler { get; set; } = new();
    public List<GiftRule> GiftRules { get; set; } = new();
    public string Theme { get; set; } = "Oscuro";
    public bool EnableShuffler { get; set; } = true;
    public bool GiftSetupConfirmed { get; set; }
    public bool EnableUniversalEffects { get; set; } = true;
    public HashSet<string> ConfirmedControllers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> VerifiedGames { get; set; } = new();
    public HashSet<string> ExcludedGames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, TikTokGiftInfo> LearnedGifts { get; set; } = new();
}

public class ShufflerSettings
{
    public int MinSwapSeconds { get; set; } = 20;
    public int MaxSwapSeconds { get; set; } = 60;
    public bool RandomOrder { get; set; } = true;
    public string CompleteHotkey { get; set; } = "Ctrl+Shift+End";
    public int OutputFilesMode { get; set; } = 2; // 0=None, 1=Games/Swaps, 2=Games/Swaps/Timers
    public bool ResumeSession { get; set; } = false;
    public bool AutoShuffle { get; set; } = true;
    public bool ShowCountdown { get; set; } = true;
    public bool SoundCountdown { get; set; }
    public List<string> EnabledPlugins { get; set; } = new() { "shufflerpilotcontrol" };
}

public enum RuleMatchType
{
    ExactGift,
    CoinTier,
    AnyGift,
    ChatCommand
}

public class GiftRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public bool Enabled { get; set; } = true;
    public RuleMatchType MatchType { get; set; } = RuleMatchType.ExactGift;
    public string GiftName { get; set; } = "Rosa";
    public int GiftId { get; set; }
    public int? ExactGiftCoins { get; set; }
    public int MinCoins { get; set; } = 1;
    public int MaxCoins { get; set; } = 1;
    public string ChatCommand { get; set; } = "!swap";
    public string GameId { get; set; } = "universal"; // "universal" or game id like "snes_smw"
    public string EffectId { get; set; } = "univ_speed_up";
    public int CooldownSeconds { get; set; } = 3;
    public int? DurationSeconds { get; set; }
    public int? SpeedPercent { get; set; }
    public bool MultiplyByRepeat { get; set; } = false;
}

public class GamesCatalog
{
    public string CatalogVersion { get; set; } = "1.0.0";
    public string UpdatedAt { get; set; } = "";
    public List<EffectDefinition> UniversalEffects { get; set; } = new();
    public List<GamePack> Games { get; set; } = new();
}

public class GamePack
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string System { get; set; } = "";
    public string Region { get; set; } = "";
    public string ExpectedFileHint { get; set; } = "";
    public List<string> ValidCrc32 { get; set; } = new();
    public List<WrongVersionInfo> WrongVersions { get; set; } = new();
    public string BadgeColor { get; set; } = "#38BDF8";
    public List<EffectDefinition> Effects { get; set; } = new();
}

public class WrongVersionInfo
{
    public string Crc32 { get; set; } = "";
    public string Label { get; set; } = "";
    public string WarningEs { get; set; } = "";
    public string WarningEn { get; set; } = "";
}

public class EffectDefinition
{
    public string Id { get; set; } = "";
    public bool RandomEnemyCandidate { get; set; }
    public string Category { get; set; } = "game";
    public string NameEs { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string DescEs { get; set; } = "";
    public string DescEn { get; set; } = "";
    public string Icon { get; set; } = "⚡";
    public string RecommendedGift { get; set; } = "";
    public int RecommendedCoins { get; set; }
    public Dictionary<string, object> Command { get; set; } = new();

    public string GetName(string lang) => lang == "en" ? (string.IsNullOrEmpty(NameEn) ? NameEs : NameEn) : NameEs;
    public string GetDesc(string lang) => lang == "en" ? (string.IsNullOrEmpty(DescEn) ? DescEs : DescEn) : DescEs;
}

public class TikTokGiftsCatalog
{
    public string CatalogVersion { get; set; } = "1.0.0";
    public List<TikTokGiftInfo> Gifts { get; set; } = new();
    public List<CoinTierInfo> CoinTiers { get; set; } = new();
}

public class TikTokGiftInfo
{
    public int Id { get; set; }
    public string NameEs { get; set; } = "";
    public string NameEn { get; set; } = "";
    public int Coins { get; set; }
    public string Icon { get; set; } = "🎁";
    public string Tier { get; set; } = "";
}

public class CoinTierInfo
{
    public string Id { get; set; } = "";
    public int MinCoins { get; set; }
    public int MaxCoins { get; set; }
    public string LabelEs { get; set; } = "";
    public string LabelEn { get; set; } = "";
}

public class RomScanItem : System.ComponentModel.INotifyPropertyChanged
{
    private bool _isOmitted;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public string FileName { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string Crc32 { get; set; } = "";
    public string HeaderlessCrc32 { get; set; } = "";
    public string MatchedGameId { get; set; } = "";
    public string MatchedGameTitle { get; set; } = "";
    public string System { get; set; } = "";
    public RomMatchStatus Status { get; set; } = RomMatchStatus.UniversalOnly;
    public string StatusMessage { get; set; } = "";
    public string FileStamp { get; set; } = "";
    public string ActualSystem { get; set; } = "";
    public bool IsOmitted
    {
        get => _isOmitted;
        set
        {
            if (_isOmitted == value) return;
            _isOmitted = value;
            PropertyChanged?.Invoke(this, new(nameof(IsOmitted)));
            PropertyChanged?.Invoke(this, new(nameof(RotationMenuLabel)));
        }
    }
    public string RotationMenuLabel => IsOmitted ? "Incluir en la rotación" : "Omitir de la rotación";
    public bool CanBoot => Status != RomMatchStatus.Invalid;
}

public enum RomMatchStatus
{
    ExactMatch,
    WrongVersion,
    UniversalOnly,
    Invalid
}

public class BizHawkStatus
{
    [JsonPropertyName("running")] public bool Running { get; set; }
    [JsonPropertyName("paused")] public bool Paused { get; set; }
    [JsonPropertyName("system_id")] public string SystemId { get; set; } = "NULL";
    [JsonPropertyName("current_game")] public string CurrentGame { get; set; } = "";
    [JsonPropertyName("rom_name")] public string RomName { get; set; } = "";
    [JsonPropertyName("rom_hash")] public string RomHash { get; set; } = "";
    [JsonPropertyName("frame_count")] public long FrameCount { get; set; }
    [JsonPropertyName("game_frame_count")] public long GameFrameCount { get; set; }
    [JsonPropertyName("remaining_swap_frames")] public long RemainingSwapFrames { get; set; }
    [JsonPropertyName("min_swap")] public int MinSwap { get; set; }
    [JsonPropertyName("max_swap")] public int MaxSwap { get; set; }
    [JsonPropertyName("auto_shuffle")] public bool AutoShuffle { get; set; }
    [JsonPropertyName("total_swaps")] public int TotalSwaps { get; set; }
    [JsonPropertyName("speed_percent")] public int SpeedPercent { get; set; } = 100;
    [JsonPropertyName("completed_count")] public int CompletedCount { get; set; }
    [JsonPropertyName("active_effects")] public List<string> ActiveEffects { get; set; } = new();
    [JsonPropertyName("last_command_id")] public int LastCommandId { get; set; }
    [JsonPropertyName("last_command_error")] public string LastCommandError { get; set; } = "";
    [JsonPropertyName("last_player_button")] public string LastPlayerButton { get; set; } = "";
    [JsonPropertyName("session_paused")] public bool SessionPaused { get; set; }
    [JsonPropertyName("countdown_second")] public int CountdownSecond { get; set; }
    [JsonPropertyName("last_command_detail")] public string LastCommandDetail { get; set; } = "";
}
