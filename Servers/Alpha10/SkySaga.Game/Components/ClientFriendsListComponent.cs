namespace SkySaga.Game.Components;

public class ClientFriendsListComponent : Component
{
    private const uint ListEscape = 32;

    public Guid[] SystemCharacterFriendInviteList { get; set => SetIfChanged(ref field, value); } = [];

    public Guid[] SystemCharacterFriendList { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "systemcharacterfriendinvitelist":
                Write(bitStream, SystemCharacterFriendInviteList);
                return true;

            case "systemcharacterfriendlist":
                Write(bitStream, SystemCharacterFriendList);
                return true;

            default:
                return false;
        }
    }

    private static void Write(BitStream bitStream, Guid[] characters)
    {
        bitStream.WriteEscapedCount((uint)characters.Length, ListEscape);

        foreach (var character in characters)
            bitStream.WriteClientUuid(character);
    }
}
