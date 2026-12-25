namespace SkySaga.Game.Components;

public class ClientHomeIslandCustomisationComponent : Component
{
    public PublishSettings PublishData { get; set => SetIfChanged(ref field, value); } = PublishSettings.Empty;
    public bool Published { get; set => SetIfChanged(ref field, value); }
    public Guid? PvpLeaderboardUuid { get; set => SetIfChanged(ref field, value); }
    public bool Singleton { get; set => SetIfChanged(ref field, value); }

    public void Show(PublishSettings settings, bool published)
    {
        PublishData = settings;

        if (Published != published)
            Published = published;
        else
            Resend(nameof(Published));
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "publishdata":
                PublishData.Write(bitStream);
                return true;

            case "published":
                bitStream.Write(Published);
                return true;

            case "pvpleaderboarduuid":
                bitStream.WriteClientUuid(PvpLeaderboardUuid);
                return true;

            case "singleton":
                bitStream.Write(Singleton);
                return true;

            default:
                return false;
        }
    }
}