using System.Linq;

namespace SkySaga.Game.Components;

public enum GameQueueAction : uint
{
    Disabled,
    RequirementsNotMet,
    Available,
    Matchmaking,
    FeatureLocked
}

public enum GroupPlayState : uint
{
    Hidden,
    Disabled,
    Enabled
}

public enum GameQueueInviteState : uint
{
    Invited = 0,
    Loading = 2,
    None = 7
}

public sealed record GameQueueInviteStatus
{
    public static readonly GameQueueInviteStatus None = new();

    private const uint StateMax = 7;

    public uint? Queue { get; init; }
    public Guid? Invite { get; init; }
    public Guid? Instance { get; init; }
    public ulong? ExpiresAt { get; init; }
    public bool Accepted { get; init; }
    public GameQueueInviteState State { get; init; } = GameQueueInviteState.None;
    public bool FailureHandled { get; init; }

    public void Encode(BitStream bitStream)
    {
        InventoryItemRef.WriteOptionalUInt32(bitStream, Queue);
        bitStream.WriteClientUuid(Invite);
        bitStream.WriteClientUuid(Instance);
        bitStream.Write(ExpiresAt is not null);
        bitStream.Write(ExpiresAt is not null);
        bitStream.WriteUInt64(ExpiresAt ?? 0);
        bitStream.Write(Accepted);
        bitStream.WriteRanged((uint)State, StateMax);
        bitStream.Write(FailureHandled);
    }
}

public sealed record AvailableGameQueue(uint Queue, GameQueueAction Action, GroupPlayState GroupPlay);

public class ClientGameQueueComponent : Component
{
    private const uint ListEscape = 0x20;
    private const uint ActionMax = 5;
    private const uint GroupPlayMax = 3;

    public GameQueueInviteStatus GameQueueInviteStatus { get; set => SetIfChanged(ref field, value); } = GameQueueInviteStatus.None;

    public AvailableGameQueue[] GameQueuesAvailable
    {
        get;
        set
        {
            if (!field.SequenceEqual(value))
                SetIfChanged(ref field, value);
        }
    } = [];

    public uint[] GameQueuesJoined
    {
        get;
        set
        {
            if (!field.SequenceEqual(value))
                SetIfChanged(ref field, value);
        }
    } = [];

    public void ResendQueues()
    {
        Resend(nameof(GameQueuesAvailable));
        Resend(nameof(GameQueuesJoined));
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "gamequeueinvitestatus":
                GameQueueInviteStatus.Encode(bitStream);
                return true;

            case "gamequeuesavailable":
                bitStream.WriteEscapedCount((uint)GameQueuesAvailable.Length, ListEscape);

                foreach (var available in GameQueuesAvailable)
                {
                    InventoryItemRef.WriteOptionalUInt32(bitStream, available.Queue);
                    bitStream.WriteRanged((uint)available.Action, ActionMax);
                    bitStream.WriteRanged((uint)available.GroupPlay, GroupPlayMax);
                }

                return true;

            case "gamequeuesjoined":
                bitStream.WriteEscapedCount((uint)GameQueuesJoined.Length, ListEscape);

                foreach (var queue in GameQueuesJoined)
                    InventoryItemRef.WriteOptionalUInt32(bitStream, queue);

                return true;

            default:
                return false;
        }
    }
}
