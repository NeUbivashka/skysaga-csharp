namespace SkySaga.Game.Managers.Player;

public class PlayerSaveData
{
    public string? Playername { get; set; }

    public bool IsCharacterCustomised { get; set; }

    public string? CustomisationData { get; set; }

    public bool HasPosition { get; set; }
    public string? PositionMap { get; set; }
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float PositionZ { get; set; }
    public float YawDegrees { get; set; }
    public float LookPitch { get; set; }

    public SettingsEntry? Settings { get; set; }

    public int InitialHP { get; set; }
    public int WholeHearts { get; set; }
    public int HalfHearts { get; set; }

    public List<CurrencyEntry> Currencies { get; set; } = [];

    public List<InventoryEntry> Inventory { get; set; } = [];

    public List<JobEntry> Jobs { get; set; } = [];

    public List<string>? CompletedChallenges { get; set; }
    public List<string>? CompletedNarratives { get; set; }
    public List<string>? LearnedSigils { get; set; }

    public uint? ChallengeRefreshIndex { get; set; }

    public List<string>? AvailableEmotes { get; set; }

    public uint? CurrentSigil { get; set; }

    public List<string>? KeyboundEmotes { get; set; }

    public List<string>? KnownRecipes { get; set; }

    public List<KnownResourceEntry> KnownResources { get; set; } = [];

    public List<ActiveChallengeEntry> ActiveChallenges { get; set; } = [];

    public List<MailEntry> Mails { get; set; } = [];

    public List<InventoryEntry> MysteryBoxPrizes { get; set; } = [];

    public List<ShopPurchaseEntry> ShopPurchases { get; set; } = [];

    public class ShopPurchaseEntry
    {
        public uint Day { get; set; }
        public uint ItemCrc { get; set; }
        public int Amount { get; set; }
    }

    public class MailEntry
    {
        public Guid Id { get; set; }
        public DateTimeOffset SentAt { get; set; }
        public string Subject { get; set; } = "";
        public string Message { get; set; } = "";
        public string Sender { get; set; } = "";
        public bool Localised { get; set; }
        public bool Read { get; set; }
        public bool AutoOpen { get; set; }
        public bool AutoDelete { get; set; }
        public int? RewardType { get; set; }
        public int BoostStatus { get; set; }
        public uint BoostCost { get; set; }
        public bool ForceBoost { get; set; }
        public string? JobChallenge { get; set; }
        public Guid? IslandId { get; set; }
        public int RewardCount { get; set; }
        public int Slots { get; set; }
        public List<InventoryEntry> Items { get; set; } = [];
    }

    public class ActiveChallengeEntry
    {
        public string Name { get; set; } = "";
        public uint Progress { get; set; }
        public ulong TodoTimestamp { get; set; }
        public ulong ResetDeadline { get; set; }
        public List<string> Subjects { get; set; } = [];
    }

    public class KnownResourceEntry
    {
        public uint NameHash { get; set; }
        public List<uint> Materials { get; set; } = [];
    }

    public class JobEntry
    {
        public string Name { get; set; } = "";
        public byte Rank { get; set; }
        public uint Experience { get; set; }
        public uint PrestigeRank { get; set; }
        public List<string>? Available { get; set; }
    }

    public class SettingsEntry
    {
        public bool DisableAutoQuestTracking { get; set; }
        public bool DisableSocialNotifications { get; set; }
        public bool DisableMysteryBoxNotifications { get; set; }
        public uint DisplayTimeMode { get; set; }
        public uint QuestTrackerSort { get; set; }
        public bool ThirdPersonCamera { get; set; } = true;
        public uint CameraState { get; set; }
        public bool ControlFlag { get; set; }
        public uint LastActivatedSlot { get; set; }
        public Guid? HeldLeft { get; set; }
        public Guid? HeldRight { get; set; }
        public int? HeldLeftSlot { get; set; }
        public int? HeldRightSlot { get; set; }
        public MiniMapSettings? MiniMap { get; set; }

        public List<HotbarEntry>? Hotbar { get; set; }
    }

    public class HotbarEntry
    {
        public uint Slot { get; set; }
        public uint Hand { get; set; }
        public string Item { get; set; } = "";
        public Guid? ItemUuid { get; set; }
        public uint? TeachItem { get; set; }
        public uint?[]? Materials { get; set; }
        public Guid? Detail { get; set; }
    }

    public class CurrencyEntry
    {
        public uint NameHash { get; set; }
        public int Value { get; set; }
    }

    public class InventoryEntry
    {
        public int Slot { get; set; }
        public uint NameHash { get; set; }
        public int Count { get; set; }
        public string? ItemUuid { get; set; }
        public uint?[]? Materials { get; set; }
        public uint? Durability { get; set; }
        public uint[]? Perks { get; set; }
        public uint? TeachItem { get; set; }
        public Guid? IslandId { get; set; }
    }
}
