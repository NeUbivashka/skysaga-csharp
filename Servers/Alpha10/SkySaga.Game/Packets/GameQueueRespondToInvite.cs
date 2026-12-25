namespace SkySaga.Game.Packets;

public static class GameQueueRespondToInvite
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!InventoryItemRef.ReadOptionalUInt32(bitStream, out var queue)) return false;
        if (!bitStream.ReadInt32(1, out var accepted)) return false;

        connection.Server.Queues.Respond(connection, queue, accepted == 1);
        return true;
    }
}
