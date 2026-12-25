namespace SkySaga.Game.Packets;

public enum PvPGameKind : uint
{
    Pvp,
    TeamDeathmatch,
    CaptureTheFlag,
    BuildOff,
    SoleSurvivor,
    ShatteredFrontier,
    Strike,
    Fortress,
    Lair
}

public class PlayerJoinedPvP : ISerializablePacket
{
    private const uint KindMax = 9;

    public string? PlayerName;

    public PvPGameKind Kind;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();

        bitStream.WritePacketId(PacketId.PlayerJoinedPvP);

        bitStream.WriteString(PlayerName);

        bitStream.WriteRanged(Math.Min((uint)Kind, KindMax), KindMax);

        return bitStream;
    }
}
