namespace SkySaga.Game.Packets;

public static class GameQueueRequest
{
    private const uint ActionMax = 3;
    private const int Leave = 0;
    private const int Join = 1;
    private const int GroupPlay = 2;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!InventoryItemRef.ReadOptionalUInt32(bitStream, out var queue)) return false;
        if (!bitStream.ReadInt32(ActionMax, out var action)) return false;

        if (queue is null || GameQueueTable.Find(queue.Value) is not { } info)
        {
            Console.WriteLine($"[Queues] {connection.CharacterName} asks for an unknown queue 0x{queue ?? 0:X8}.");
            return true;
        }

        switch (action)
        {
            case Leave:
                connection.Server.Queues.Leave(connection, info);
                break;
            case Join:
                connection.Server.Queues.Join(connection, info);
                break;
            case GroupPlay:
                connection.Server.Queues.PlayWithGroup(connection, info);
                break;
        }

        return true;
    }
}
