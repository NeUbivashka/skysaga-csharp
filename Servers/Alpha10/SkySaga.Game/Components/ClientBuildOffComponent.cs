using System.Linq;

namespace SkySaga.Game.Components;

public enum BuildOffStage : uint
{
    WaitingForPlayers,
    Begin,
    Build,
    Finished,
    TakePhoto,
    Visit,
    Vote,
    Awards,
    TooManyQuitters
}

public sealed record BuildOffUser(Guid User, Guid? Photo, uint Score, uint Rank, bool Disqualified, Guid? CurrentIslandOwner);

public class ClientBuildOffComponent : Component
{
    private const uint StageMax = 9;
    private const uint ListEscape = 0x20;
    private const uint ScoreMax = 0xFF;
    private const uint RankMax = 0x10;

    public BuildOffStage CurrentState { get; set => SetIfChanged(ref field, value); }

    public ulong TimerExpiryTime { get; set => SetIfChanged(ref field, value); }

    public uint? TopicCrc { get; set => SetIfChanged(ref field, value); }

    public BuildOffUser[] UserDataList
    {
        get;
        set
        {
            if (!field.SequenceEqual(value))
                SetIfChanged(ref field, value);
        }
    } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "currentstate":
                bitStream.WriteRanged((uint)CurrentState, StageMax);
                return true;

            case "timerexpirytime":
                bitStream.WriteUInt64(TimerExpiryTime);
                return true;

            case "topiccrc":
                InventoryItemRef.WriteOptionalUInt32(bitStream, TopicCrc);
                return true;

            case "userdatalist":
                bitStream.WriteEscapedCount((uint)UserDataList.Length, ListEscape);

                foreach (var user in UserDataList)
                {
                    bitStream.WriteClientUuid(user.User);
                    bitStream.WriteClientUuid(user.Photo);
                    bitStream.WriteRanged(Math.Min(user.Score, ScoreMax), ScoreMax);
                    bitStream.WriteRanged(Math.Min(user.Rank, RankMax), RankMax);
                    bitStream.Write(user.Disqualified);
                    bitStream.WriteClientUuid(user.CurrentIslandOwner);
                }

                return true;

            default:
                return false;
        }
    }
}
