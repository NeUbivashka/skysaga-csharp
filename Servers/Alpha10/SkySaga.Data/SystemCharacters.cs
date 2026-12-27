namespace SkySaga.Data;

public sealed record SystemCharacter(string Key, Guid Id, string Name, string Sigil);

public static class SystemCharacters
{
    public static readonly SystemCharacter[] All =
    [
        new("GladiatorLeader", new Guid("5c0a10de-0000-4000-8000-000000000001"), "Eva Icestrider", "NPC_Eva_Icestrider")
    ];

    public static SystemCharacter? Find(Guid id) => Array.Find(All, character => character.Id == id);

    public static SystemCharacter? Find(string key) => Array.Find(All, character => character.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
