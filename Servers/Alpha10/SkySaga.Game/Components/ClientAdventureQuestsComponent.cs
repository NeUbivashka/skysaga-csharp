namespace SkySaga.Game.Components;

public class ClientAdventureQuestsComponent : Component
{
    private const uint SecondaryQuestListEscape = 0x100;

    public uint? PrimaryQuestData { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "primaryquestdata":
                if (PrimaryQuestData is uint quest)
                {
                    bitStream.Write1();
                    bitStream.WriteFullWidthUInt32(quest);
                }
                else
                    bitStream.Write0();

                return true;

            case "secondaryquestlist":
                bitStream.WriteEscapedCount(0, SecondaryQuestListEscape);
                return true;

            default:
                return false;
        }
    }
}
