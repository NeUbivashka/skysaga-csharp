namespace SkySaga.Game.Packets;

public class GuildNotification : ISerializablePacket
{
    private const uint KindMax = 6;

    public uint Kind;
    public Guid? GuildUuid;
    public string? GuildName;
    public string? PlayerName;
    public Guid? CharacterUuid;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();
        bitStream.WritePacketId(PacketId.GuildNotification);

        bitStream.WriteRanged(Math.Min(Kind, KindMax), KindMax);
        bitStream.WriteClientUuid(GuildUuid);
        bitStream.WriteString(GuildName);
        bitStream.WriteString(PlayerName);
        bitStream.WriteClientUuid(CharacterUuid);

        return bitStream;
    }
}
