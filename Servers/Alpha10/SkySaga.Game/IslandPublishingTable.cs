namespace SkySaga.Game;

public sealed record RewardTrackStage(int Required, string Mail);

public sealed record IslandPublishingData(
    string FirstPublishMail,
    string ViewpointEntity,
    int RewardPromisedSeconds,
    int PromotionCost,
    int PromotionCount,
    string PromoterItem,
    string RewardTrack,
    float ProgressForOneHardCurrency,
    bool RepeatFinalStage,
    List<RewardTrackStage> Stages);

public static class IslandPublishingTable
{
    private static readonly Lazy<IslandPublishingData> Loaded = new(() => JsonSerializer.Deserialize<IslandPublishingData>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "IslandPublishing.json")))!);

    public static IslandPublishingData Data => Loaded.Value;
}
