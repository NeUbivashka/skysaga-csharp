namespace SkySaga.Game.Packets;

public static class AnimationSequenceCompletedReceived
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var entityId)
            || !bitStream.ReadInt32(FtueScript.SequenceWireMax, out var wireIndex))
            return false;

        var sequence = FtueScript.Sequence(wireIndex);

        Console.WriteLine($"[AnimationSequenceCompleted] entity {entityId} sequence {wireIndex} = {sequence?.Name ?? "unknown"}");

        if (sequence is null || !connection.WorldManager.EntityManager.TryGetEntity((int)entityId, out var entity))
            return true;

        FtueScript.Run(connection, sequence.Actions, entity);

        if (entity == connection.PlayerEntity)
            JobChallengeProgress.Watched(connection, sequence.Name);

        return true;
    }
}
