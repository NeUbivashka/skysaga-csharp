using System.Linq;
using SkySaga.Game.Packets;

namespace SkySaga.Game.Managers.Player;

public sealed record MysteryBoxOpening(int BoxEntityId, MysteryBoxInfo Box, List<PlayerSaveData.InventoryEntry> Prizes);

public static class MysteryBoxes
{
    private const uint PrizeDelayMilliseconds = 3000;
    private const string MailSubject = "SHOP_SENTTOMAILPOPUP_TITLE";
    private const string MailMessage = "SHOP_SENTTOMAILPOPUP_MESSAGE";
    private const string MailSender = "TIMED_ADVENTURE_MESSAGE_FROM";

    public static void Open(PlayerConnection connection, int boxEntityId)
    {
        if (connection.OpeningMysteryBox is { } current)
        {
            if (current.BoxEntityId == boxEntityId)
            {
                Console.WriteLine($"[MysteryBox] {boxEntityId} is already being opened");
                return;
            }

            Claim(connection);
        }

        if (!connection.IsPlayerInitialized
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || boxEntityId == 0
            || !inventory.InventoryEntityList.Contains(boxEntityId)
            || !connection.WorldManager.EntityManager.TryGetEntity(boxEntityId, out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || component.InventorySlotData.Name is not uint crc
            || !MysteryBoxTable.TryGet(crc, out var box))
        {
            Console.WriteLine($"[MysteryBox] {boxEntityId} rejected: not a mystery box of {connection.CharacterName}");
            return;
        }

        var prizes = Roll(box, MapSettings.BiomeOf(connection.WorldManager.Definition.Spec));

        if (prizes.Count == 0)
        {
            Console.WriteLine($"[MysteryBox] {box.Item} rejected: {box.LootTable} rolled nothing");
            return;
        }

        connection.OpeningMysteryBox = new MysteryBoxOpening(boxEntityId, box, prizes);
        connection.SaveState();

        connection.PlayerConnectionManager.BroadcastToAll(new MysteryBoxPrizesDetermined
        {
            BoxEntityId = boxEntityId,
            Prizes = [.. prizes.Select(ToPrize)],
            DelayMilliseconds = PrizeDelayMilliseconds,
            OpenerEntityId = connection.PlayerEntity.Id
        });

        Console.WriteLine($"[MysteryBox] {connection.CharacterName} opens {box.Item}#{boxEntityId}: {Describe(prizes)}");

        JobChallengeProgress.MysteryBoxOpened(connection, box.Rarity);
    }

    public static void Collect(PlayerConnection connection, int boxEntityId)
    {
        if (connection.OpeningMysteryBox?.BoxEntityId != boxEntityId)
        {
            Console.WriteLine($"[MysteryBox] {boxEntityId} has nothing to collect");
            return;
        }

        Claim(connection);
    }

    public static void Claim(PlayerConnection connection)
    {
        if (connection.OpeningMysteryBox is not { } opening)
            return;

        connection.OpeningMysteryBox = null;

        if (connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            InventoryItems.Take(connection, connection.PlayerEntity.Id, inventory.InventoryEntityList.IndexOf(opening.BoxEntityId), 1);

        List<MailAttachment> rest = [];

        foreach (var prize in opening.Prizes)
        {
            var left = InventoryItems.GiveStacks(connection, prize.NameHash, prize.Count, prize.Materials, prize.TeachItem, perks: prize.Perks);

            if (left > 0)
                rest.AddRange(Mailbox.Stacks(rest.Count, prize.NameHash, left, prize.Materials, prize.TeachItem, perks: prize.Perks));

            connection.PlayerConnectionManager.BroadcastToAllExcept(connection.Guid.g, new MysteryBoxOpenedNotification
            {
                BoxEntityId = opening.BoxEntityId,
                OpenerEntityId = connection.PlayerEntity.Id,
                PlayerName = connection.CharacterName,
                Prize = ToPrize(prize)
            });
        }

        if (rest.Count > 0)
            Console.WriteLine(Mailbox.Send(connection, new Mail(Guid.NewGuid(), DateTimeOffset.UtcNow, MailSubject, MailMessage, MailSender, Localised: true), rest, Math.Max(Mailbox.DefaultSlots, rest.Count))
                ? $"[MysteryBox] inventory full, {rest.Count} stacks mailed"
                : $"[MysteryBox] inventory full, {rest.Count} stacks lost");

        connection.SaveState();
        Console.WriteLine($"[MysteryBox] {connection.CharacterName} claimed {Describe(opening.Prizes)} from {opening.Box.Item}#{opening.BoxEntityId}");
    }

    public static void HideOpenedBox(PlayerConnection connection, PlayerSaveData data)
    {
        if (connection.OpeningMysteryBox is not { } opening || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        var slot = inventory.InventoryEntityList.IndexOf(opening.BoxEntityId);

        data.Inventory = [.. data.Inventory.Where(entry => entry.Slot != slot)];
        data.MysteryBoxPrizes = opening.Prizes;
    }

    public static void Settle(PlayerSaveData save, int firstSlot, int slotCount)
    {
        var used = save.Inventory.Select(entry => entry.Slot).ToHashSet();
        List<PlayerSaveData.InventoryEntry> inventory = [.. save.Inventory];
        List<PlayerSaveData.InventoryEntry> mailed = [];
        List<PlayerSaveData.CurrencyEntry> currencies = [.. save.Currencies];

        foreach (var prize in save.MysteryBoxPrizes)
        {
            var currency = currencies.FindIndex(entry => entry.NameHash == prize.NameHash);

            if (currency >= 0)
            {
                currencies[currency] = new PlayerSaveData.CurrencyEntry { NameHash = prize.NameHash, Value = currencies[currency].Value + prize.Count };
                continue;
            }

            foreach (var stack in Mailbox.Stacks(0, prize.NameHash, prize.Count, prize.Materials, prize.TeachItem, perks: prize.Perks))
            {
                var slot = Enumerable.Range(firstSlot, slotCount - firstSlot).FirstOrDefault(index => !used.Contains(index), -1);
                var entry = new PlayerSaveData.InventoryEntry
                {
                    Slot = slot < 0 ? mailed.Count : slot,
                    NameHash = stack.ItemCrc,
                    Count = stack.Count,
                    Materials = stack.Materials,
                    TeachItem = stack.TeachItem,
                    Perks = stack.Perks
                };

                if (slot < 0)
                {
                    mailed.Add(entry);
                    continue;
                }

                used.Add(slot);
                inventory.Add(entry);
            }
        }

        Console.WriteLine($"[MysteryBox] {save.Playername} receives the prizes of an interrupted opening: {Describe(save.MysteryBoxPrizes)}, {mailed.Count} stacks by mail");

        if (mailed.Count > 0)
            save.Mails = [.. save.Mails, new PlayerSaveData.MailEntry
            {
                Id = Guid.NewGuid(),
                SentAt = DateTimeOffset.UtcNow,
                Subject = MailSubject,
                Message = MailMessage,
                Sender = MailSender,
                Localised = true,
                Slots = Math.Max(Mailbox.DefaultSlots, mailed.Count),
                Items = mailed
            }];

        save.Inventory = inventory;
        save.Currencies = currencies;
        save.MysteryBoxPrizes = [];
    }

    private static List<PlayerSaveData.InventoryEntry> Roll(MysteryBoxInfo box, string biome)
        => [.. LootTable.Roll(box.LootTable, biome).Select(drop => new PlayerSaveData.InventoryEntry
        {
            NameHash = drop.ItemCrc,
            Count = drop.Count,
            Materials = PlayerInitializer.MaterialsFor(drop.ItemCrc, LootTable.MaterialCrcs(drop.Materials)),
            TeachItem = RecipeVariantTable.Resolve(drop.TeachItem) ?? (ItemEntityTable.TryGet(drop.ItemCrc, out var own) ? own.TeachItemCrc : null),
            Perks = drop.Perks
        })];

    private static MysteryBoxPrize ToPrize(PlayerSaveData.InventoryEntry prize) => new()
    {
        Item = new InventoryItemRef { Kind = ItemTable.IndexOf(prize.NameHash), Amounts = [.. prize.Materials ?? []], TeachItemCrc = prize.TeachItem },
        Quantity = (uint)prize.Count
    };

    private static string NameOf(PlayerSaveData.InventoryEntry prize) => ItemTable.NameOf(ItemTable.IndexOf(prize.NameHash));

    private static string Describe(IEnumerable<PlayerSaveData.InventoryEntry> prizes)
        => string.Join(", ", prizes.Select(prize => $"{prize.Count} x {NameOf(prize)}"));
}
