namespace SkySaga.Game.Managers.Player;

public static class TeacherItems
{
    public const string GuildIslandDeed = "GuildIslandCreator";
    public const string HomeIslandDeed = "HomeIslandCreator";

    private const uint JobXpScrollXp = 50;

    public static bool Use(PlayerConnection connection, string category, Entity item)
    {
        if (category == "GainJobXPAction")
            return JobExperience.Award(connection, JobXpScrollXp);

        if (TeachItemOf(item) is not { } teaches)
        {
            Console.WriteLine($"[Learn] item {item.Id} teaches nothing");
            return false;
        }

        return category switch
        {
            "LearnRecipeAction" => ReadScroll(connection, teaches),
            "LearnEmoteAction" => LearnEmote(connection, teaches),
            "LearnPlayerSigilAction" => LearnMedal(connection, teaches),
            "CreateGuildIslandAction" => Guilds.CreateIsland(connection, teaches),
            "CreateHomeIslandAction" => HomeIslands.Create(connection, teaches),
            "CreateBlueprintStudioAction" => BlueprintStudios.Create(connection, teaches),
            _ => false
        };
    }

    public static bool NeedsTeachItem(string itemName)
        => itemName.Equals("Recipe_Teacher", StringComparison.OrdinalIgnoreCase) || itemName.Equals("Emote_Teacher", StringComparison.OrdinalIgnoreCase)
            || itemName.Equals(GuildIslandDeed, StringComparison.OrdinalIgnoreCase) || itemName.Equals(HomeIslandDeed, StringComparison.OrdinalIgnoreCase) || itemName.Equals(BlueprintStudios.Scroll, StringComparison.OrdinalIgnoreCase)
            || itemName.Equals(Medals.Scroll, StringComparison.OrdinalIgnoreCase);

    public static bool CanTeach(string itemName, uint? teaches)
        => teaches is { } crc && (itemName.Equals("Emote_Teacher", StringComparison.OrdinalIgnoreCase) ? EmoteTable.IndexOf(crc) != 0
            : itemName.Equals(GuildIslandDeed, StringComparison.OrdinalIgnoreCase) ? Guilds.IsIslandDeed(crc)
            : itemName.Equals(HomeIslandDeed, StringComparison.OrdinalIgnoreCase) ? HomeIslands.Of(crc) is not null
            : itemName.Equals(BlueprintStudios.Scroll, StringComparison.OrdinalIgnoreCase) ? BlueprintStudios.Teaches(crc)
            : itemName.Equals(Medals.Scroll, StringComparison.OrdinalIgnoreCase) ? Medals.NameOf(crc) is not null
            : RecipeVariantTable.TryGet(crc, out _));

    public static bool IsTeaching(PlayerConnection connection, ushort emote)
        => connection.LastUsedItemId is { } usedId
            && connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            && inventory.InventoryEntityList.Contains(usedId)
            && connection.WorldManager.EntityManager.TryGetEntity(usedId, out var item)
            && TeachItemOf(item) is { } teaches
            && EmoteTable.IndexOf(teaches) == emote;

    public static uint? TeachItemOf(Entity item)
        => item.TryGetComponent<InventoryItemComponent>(out var component) ? component.TeachItemCrc : null;

    public static bool LearnRecipe(PlayerConnection connection, string variantName)
        => TryLearn(connection, Util.ComputeCrc32(variantName), out _) is true;

    private static bool ReadScroll(PlayerConnection connection, uint teaches)
    {
        if (TryLearn(connection, teaches, out var name) is not { } learned)
            return false;

        JobChallengeProgress.RecipeScrollUsed(connection, name, !learned);
        return learned;
    }

    private static bool? TryLearn(PlayerConnection connection, uint teaches, out string name)
    {
        name = "";

        if (!RecipeVariantTable.TryGet(teaches, out var variant)
            || !RecipeTable.TryGetByVariant(variant.WireIndex, out var recipe)
            || !connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book))
        {
            Console.WriteLine($"[Learn] 0x{teaches:X8} is not a recipe variant");
            return null;
        }

        name = variant.Name;
        var learned = book.Learn(recipe.WireIndex, [variant.WireIndex]);

        if (learned)
        {
            JobChallengeProgress.RecipesChanged(connection);
            JobChallengeProgress.RecipeLearned(connection, variant.Name);
            JobChallenges.StartAutomatic(connection);
        }

        Console.WriteLine($"[Learn] {variant.Name} {(learned ? "learned" : "already known")}");
        return learned;
    }

    private static bool LearnMedal(PlayerConnection connection, uint teaches)
    {
        if (Medals.NameOf(teaches) is { } name && Medals.Award(connection, name))
            return true;

        Console.WriteLine($"[Learn] medal 0x{teaches:X8} unknown or already known");
        return false;
    }

    private static bool LearnEmote(PlayerConnection connection, uint teaches)
    {
        var emote = EmoteTable.IndexOf(teaches);

        if (emote == 0 || !connection.PlayerEntity.TryGetComponent<ClientEmoteComponent>(out var emotes) || emotes.AvailableEmotes.Contains(emote))
        {
            Console.WriteLine($"[Learn] emote {(emote == 0 ? $"0x{teaches:X8} unknown" : $"{EmoteTable.NameOf(emote)} already known")}");
            return false;
        }

        emotes.AvailableEmotes = [.. emotes.AvailableEmotes, emote];
        Console.WriteLine($"[Learn] {EmoteTable.NameOf(emote)} learned");

        return true;
    }
}
