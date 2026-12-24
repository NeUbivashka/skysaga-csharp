namespace SkySaga.Game.Components;

public readonly record struct GuildUpgrade(uint MemberLimit, uint SoftCost, uint HardCost);

public class ClientGuildComponent : Component
{
    public Guid? GuildId { get; set => SetIfChanged(ref field, value); }

    public Guid? GuildLeaderUuid { get; set => SetIfChanged(ref field, value); }

    public byte CharacterRank { get; set => SetIfChanged(ref field, value); }

    public GuildUpgrade UpgradeData { get; set => SetIfChanged(ref field, value); }

    public void ReloadGuild() => Resend(nameof(GuildId));

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "guildid":
                bitStream.WriteClientUuid(GuildId);
                return true;

            case "guildleaderuuid":
                bitStream.WriteClientUuid(GuildLeaderUuid);
                return true;

            case "characterrank":
                bitStream.WriteBits([CharacterRank], 8, true);
                return true;

            case "upgradedata":
                bitStream.WriteFullWidthUInt32(UpgradeData.MemberLimit);
                bitStream.WriteFullWidthUInt32(UpgradeData.SoftCost);
                bitStream.WriteFullWidthUInt32(UpgradeData.HardCost);
                return true;

            default:
                return false;
        }
    }
}
