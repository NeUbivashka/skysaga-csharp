namespace SkySaga.Game.Components;

public class ClientIslandRestrictionComponent : Component
{
    public uint HomeIslandCount { get; set => SetIfChanged(ref field, value); }

    public uint BlueprintStudioCount { get; set => SetIfChanged(ref field, value); }

    public uint GuildIslandCount { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "homeislandcount":
                bitStream.WriteFullWidthUInt32(HomeIslandCount);
                return true;

            case "blueprintstudiocount":
                bitStream.WriteFullWidthUInt32(BlueprintStudioCount);
                return true;

            case "guildislandcount":
                bitStream.WriteFullWidthUInt32(GuildIslandCount);
                return true;

            default:
                return false;
        }
    }
}
