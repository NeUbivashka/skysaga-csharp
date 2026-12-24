using System.Linq;

namespace SkySaga.Game.Managers.Player;

public enum GuildOperation : uint
{
    Create = 0,
    IncreaseMemberLimit = 1,
    Leave = 2,
    Invite = 3,
    Remove = 4,
    InvitationResult = 5
}

public enum GuildResult
{
    Success = 0,
    NotInGuild = 21024,
    NameInUse = 24003,
    InformationMissing = 24004,
    WrongSize = 24005,
    AlreadyInGuild = 24007,
    NoPermission = 24008,
    WrongRecipient = 24009,
    InternalError = 24013,
    TagInUse = 24022,
    Full = 24023,
    NameRequired = 24024,
    TagRequired = 24025
}

public enum GuildNotice : uint
{
    InviteReceived = 0,
    Kicked = 1,
    InviteDeclined = 2,
    MemberJoined = 3,
    MemberLeft = 4,
    MemberOnline = 5
}

public static class GuildRules
{
    public const byte LeaderRank = 0;
    public const byte MemberRank = 1;
    public const string Currency = "Coins";
    public const uint CreationCost = 5000;

    private const int MinNameLength = 2;
    private const int MaxNameLength = 32;
    private const int MaxTagLength = 4;
    private const int MaxDescriptionLength = 140;

    private static readonly (int Limit, uint Cost)[] MemberLimits = [(10, 0), (25, 2500), (50, 5000), (100, 10000)];

    public static int InitialMemberLimit => MemberLimits[0].Limit;

    public static GuildUpgrade Creation => new((uint)InitialMemberLimit, CreationCost, 0);

    public static GuildUpgrade NextUpgrade(int memberLimit)
        => MemberLimits.FirstOrDefault(step => step.Limit > memberLimit) is { Limit: > 0 } next ? new GuildUpgrade((uint)next.Limit, next.Cost, 0) : default;

    public static GuildResult Check(string name, string tag, string description)
    {
        if (name.Length == 0)
            return GuildResult.NameRequired;

        if (tag.Length == 0)
            return GuildResult.TagRequired;

        return name.Length is < MinNameLength or > MaxNameLength || tag.Length > MaxTagLength || description.Length > MaxDescriptionLength
            || name.Concat(tag).Concat(description.Where(c => c is not ('\r' or '\n'))).Any(char.IsControl)
                ? GuildResult.WrongSize
                : GuildResult.Success;
    }
}
