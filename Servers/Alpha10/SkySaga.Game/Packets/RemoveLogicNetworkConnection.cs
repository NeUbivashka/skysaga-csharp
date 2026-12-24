namespace SkySaga.Game.Packets;

public class RemoveLogicNetworkConnection : ISerializablePacket
{
    private const uint ReasonMax = 3;

    public LogicNetworkConnection Connection = new();

    public uint Reason;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.RemoveLogicNetworkConnection);

        Connection.Encode(bitStream);

        bitStream.WriteRanged(Math.Min(Reason, ReasonMax), ReasonMax);

        return bitStream;
    }

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!LogicNetworkConnection.TryDecode(bitStream, out var wire) || !bitStream.ReadInt32(ReasonMax, out var reason))
            return false;

        connection.WorldManager.Logic.RemoveWire(connection, wire, (uint)reason);
        return true;
    }
}
