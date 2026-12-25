namespace SkySaga.Game.Components;

public enum RewardMailType
{
    IslandPublished,
    IslandRewardTrackStageCompleted,
    JobChallengeCompleted,
    JobChallengeCompletedPremiumBoost,
    TutorialFinished,
    IslandEngagement
}

public enum MailBoostStatus
{
    None,
    Undecided,
    Unboosted,
    Boosted
}

public sealed record MailReward(RewardMailType Type, MailBoostStatus BoostStatus, uint BoostCost, bool ForceBoost, string? JobChallenge, int RewardCount);

public sealed record Mail(Guid Id, DateTimeOffset SentAt, string Subject, string Message, string Sender, bool Localised)
{
    public bool Read { get; init; }
    public bool AutoOpen { get; init; }
    public bool AutoDelete { get; init; }
    public MailReward? Reward { get; init; }
    public Guid? IslandId { get; init; }
    public int AttachmentEntityId { get; init; }
    public IReadOnlyList<Guid> AttachmentIds { get; init; } = [];
}

public class ClientMailBoxComponent : Component
{
    private const uint MailListEscape = 0x40;
    private const uint AttachmentListEscape = 0xC;
    private const uint SmallCostLimit = 0x400;
    private const uint BoostStatusMax = 4;
    private const uint HomeIslandActivityMax = 4;
    private const uint RewardMailTypeMax = 6;
    private const uint RewardCountMax = 0xF0;
    private const uint ReadFlag = 1;
    private const uint AutoOpenFlag = 1 << 4;
    private const uint AutoDeleteFlag = 1 << 5;

    public List<Mail> MailItemList { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(MailItemList), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteEscapedCount((uint)MailItemList.Count, MailListEscape);

        foreach (var mail in MailItemList)
            Write(bitStream, mail);

        return true;
    }

    private static void Write(BitStream bitStream, Mail mail)
    {
        bitStream.WriteString(mail.Localised ? null : mail.Subject);
        bitStream.WriteString(mail.Localised ? null : mail.Message);
        bitStream.WriteClientUuid(null);
        bitStream.WriteUInt64((ulong)mail.SentAt.ToUnixTimeMilliseconds());
        bitStream.WriteClientUuid(mail.Id);
        bitStream.WriteFullWidthUInt32((uint)mail.AttachmentEntityId);
        bitStream.Write((byte)((mail.Read ? ReadFlag : 0) | (mail.AutoOpen ? AutoOpenFlag : 0) | (mail.AutoDelete ? AutoDeleteFlag : 0)));

        bitStream.WriteEscapedCount((uint)mail.AttachmentIds.Count, AttachmentListEscape);

        foreach (var id in mail.AttachmentIds)
            bitStream.WriteClientUuid(id);

        bitStream.Write(mail.Localised);

        if (mail.Localised)
        {
            InventoryItemRef.WriteOptionalUInt32(bitStream, KeyCrc(mail.Subject));
            InventoryItemRef.WriteOptionalUInt32(bitStream, KeyCrc(mail.Message));
            InventoryItemRef.WriteOptionalUInt32(bitStream, KeyCrc(mail.Sender));
        }

        bitStream.Write0();
        bitStream.Write0();
        bitStream.Write0();

        bitStream.Write(mail.Reward is not null);

        if (mail.Reward is { } reward)
            Write(bitStream, reward);

        bitStream.Write0();
    }

    private static void Write(BitStream bitStream, MailReward reward)
    {
        bitStream.WriteRanged((uint)reward.BoostStatus, BoostStatusMax);

        if (reward.BoostCost < SmallCostLimit)
        {
            bitStream.Write0();
            bitStream.WriteRanged(reward.BoostCost, SmallCostLimit - 1);
        }
        else
        {
            bitStream.Write1();
            bitStream.WriteFullWidthUInt32(reward.BoostCost);
        }

        bitStream.WriteRanged(0, HomeIslandActivityMax);
        bitStream.WriteRangedIndex(reward.JobChallenge is { } name && JobChallengeTable.TryGet(name, out var challenge) ? (uint)challenge.Index + 1 : 0, (uint)JobChallengeTable.Count + 1);
        bitStream.Write(reward.ForceBoost);
        bitStream.WriteRanged((uint)reward.Type, RewardMailTypeMax);
        bitStream.WriteRanged((uint)Math.Min(reward.RewardCount, (int)RewardCountMax), RewardCountMax);
    }

    private static uint? KeyCrc(string key) => key.Length == 0 ? null : Util.ComputeCrc32(key);
}
