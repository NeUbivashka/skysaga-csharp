namespace SkySaga.Game.Packets;

public static class BuyIslandPromotions
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var island)) return false;

        IslandPromoters.Buy(connection, island);
        return true;
    }
}