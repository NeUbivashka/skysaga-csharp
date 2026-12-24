namespace SkySaga.Game.Packets;

public static class RequestStartAnimationSequenceReceived
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var entityId)
            || !bitStream.ReadInt32(FtueScript.SequenceWireMax, out var wireIndex)
            || FtueScript.Sequence(wireIndex) is not { } sequence)
            return false;

        Console.WriteLine($"[RequestStartAnimationSequence] entity {entityId} sequence {wireIndex} = {sequence.Name}");

        var starting = new BitStream();
        starting.WritePacketId(PacketId.AnimationSequenceStarting);
        starting.WriteFullWidthUInt32(entityId);
        starting.WriteRanged((uint)wireIndex, FtueScript.SequenceWireMax);
        connection.Send(starting);

        return true;
    }

    public static bool FadeComplete(PlayerConnection connection, BitStream bitStream) => true;

    public static bool Progress(PlayerConnection connection, BitStream bitStream) => true;
}
