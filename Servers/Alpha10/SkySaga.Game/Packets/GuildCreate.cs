namespace SkySaga.Game.Packets;

public static class GuildCreate
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        var name = bitStream.ReadString();
        var description = bitStream.ReadString();
        var tag = bitStream.ReadString();
        uint biome = 0;
        var hasBiome = bitStream.ReadBit();

        if (hasBiome && !bitStream.ReadFullWidthUInt32(out biome)) return false;

        Guilds.Create(connection, name, description, tag, hasBiome ? biome : null);
        return true;
    }
}
