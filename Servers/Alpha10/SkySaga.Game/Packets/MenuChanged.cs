namespace SkySaga.Game.Packets;

public static class MenuChanged
{
    private const uint InputStateMax = 5;

    private static readonly string[] InputStates = ["None", "Walk", "Run", "Sprint", "Idle", "Noof"];

    public static bool Opened(PlayerConnection connection, BitStream bitStream) => Menu(connection, bitStream, "OpenMenu");

    public static bool Closed(PlayerConnection connection, BitStream bitStream) => Menu(connection, bitStream, "CloseMenu");

    private static bool Menu(PlayerConnection connection, BitStream bitStream, string action)
    {
        if (!bitStream.ReadInt32(MenuTypes.WireMax, out var menu))
            return false;

        var name = MenuTypes.Name(menu);

        Console.WriteLine($"[Menu] {action} {name} ({menu})");
        JobChallengeProgress.Menu(connection, action, name);

        if (action == "CloseMenu" && name == "NPCMysteryBox")
            MysteryBoxes.Claim(connection);

        return true;
    }

    public static bool InputState(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(InputStateMax, out var state))
            return false;

        Console.WriteLine($"[Input] {InputStates[state]} ({state})");
        JobChallengeProgress.InputState(connection, InputStates[state]);

        return true;
    }
}
