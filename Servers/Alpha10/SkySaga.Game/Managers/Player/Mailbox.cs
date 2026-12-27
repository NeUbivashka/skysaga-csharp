using System.Linq;

namespace SkySaga.Game.Managers.Player;

public readonly record struct MailAttachment(int Slot, uint ItemCrc, int Count, uint?[]? Materials, string? ItemUuid = null, uint? Durability = null, uint? TeachItem = null, Guid? IslandId = null, uint[]? Perks = null);

public static class Mailbox
{
    private const string DefaultSender = "TIMED_ADVENTURE_MESSAGE_FROM";
    public const int DefaultSlots = 12;
    private const int MaxSlots = 0xF0;
    private const int FirstSlot = (int)ClientEquippedItemComponent.SlotCount;
    private const string AttachmentEntity = "MailItem";

    private static readonly uint HardCurrency = Util.ComputeCrc32("SkySagaHardCurrency");

    public static void Restore(IMapEntityManager entityManager, Entity player, IEnumerable<PlayerSaveData.MailEntry> saved)
    {
        if (!player.TryGetComponent<ClientMailBoxComponent>(out var mailbox))
            return;

        mailbox.MailItemList = [.. saved.Select(entry =>
        {
            var mail = new Mail(entry.Id, entry.SentAt, entry.Subject, entry.Message, entry.Sender, entry.Localised)
            {
                Read = entry.Read,
                AutoOpen = entry.AutoOpen,
                AutoDelete = entry.AutoDelete,
                IslandId = entry.IslandId,
                Reward = entry.RewardType is { } type
                    ? new MailReward((RewardMailType)type, (MailBoostStatus)entry.BoostStatus, entry.BoostCost, entry.ForceBoost, entry.JobChallenge, entry.RewardCount)
                    : null
            };

            return Attach(entityManager, mail,
                [.. entry.Items.Select(item => new MailAttachment(item.Slot, item.NameHash, item.Count, item.Materials, item.ItemUuid, item.Durability, item.TeachItem, item.IslandId, item.Perks))], entry.Slots, out _);
        })];
    }

    public static List<PlayerSaveData.MailEntry> Capture(IMapEntityManager entityManager, Entity player)
        => !player.TryGetComponent<ClientMailBoxComponent>(out var mailbox)
            ? []
            : [.. mailbox.MailItemList.Select(mail => new PlayerSaveData.MailEntry
            {
                Id = mail.Id,
                SentAt = mail.SentAt,
                Subject = mail.Subject,
                Message = mail.Message,
                Sender = mail.Sender,
                Localised = mail.Localised,
                Read = mail.Read,
                AutoOpen = mail.AutoOpen,
                AutoDelete = mail.AutoDelete,
                IslandId = mail.IslandId,
                RewardType = (int?)mail.Reward?.Type,
                BoostStatus = (int)(mail.Reward?.BoostStatus ?? MailBoostStatus.None),
                BoostCost = mail.Reward?.BoostCost ?? 0,
                ForceBoost = mail.Reward?.ForceBoost ?? false,
                JobChallenge = mail.Reward?.JobChallenge,
                RewardCount = mail.Reward?.RewardCount ?? 0,
                Slots = AttachmentsOf(entityManager, mail)?.MaxInventorySlots ?? 0,
                Items = [.. Items(entityManager, mail).Select(entry => new PlayerSaveData.InventoryEntry
                {
                    Slot = entry.Slot,
                    NameHash = entry.Component.InventorySlotData.Name!.Value,
                    Count = entry.Component.InventorySlotData.Count,
                    ItemUuid = entry.Component.InventorySlotData.ItemUUID,
                    Materials = ResourcePickups.MaterialsOf(entry.Item) is { Length: > 0 } materials ? materials : null,
                    Durability = ItemWear.DurabilityOf(entry.Item),
                    Perks = ItemPerks.Of(entry.Item),
                    TeachItem = entry.Component.TeachItemCrc,
                    IslandId = IslandPromoters.IslandOf(entry.Item)
                })]
            })];

    public static IEnumerable<int> EntitiesOf(Entity player)
        => player.TryGetComponent<ClientMailBoxComponent>(out var mailbox)
            ? mailbox.MailItemList.Select(mail => mail.AttachmentEntityId).Where(id => id != 0)
            : [];

    public static bool Send(PlayerConnection connection, Mail mail, IReadOnlyList<MailAttachment> attachments, int slots = DefaultSlots)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientMailBoxComponent>(out var mailbox))
            return false;

        var entityManager = connection.WorldManager.EntityManager;
        var attached = Attach(entityManager, mail, attachments, slots, out var created);

        if (created.Count(entity => entity.Name != AttachmentEntity) != attachments.Count)
        {
            foreach (var entity in created)
                entityManager.RemoveEntity(entity.Id);

            Console.WriteLine($"[Mail] {mail.Subject} not sent: unknown item");
            return false;
        }

        foreach (var entity in created)
            connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true)
            });

        mailbox.MailItemList = [.. mailbox.MailItemList, attached];
        connection.SaveState();
        connection.Send(new NewMailRecieved { MailUuid = attached.Id });

        Console.WriteLine($"[Mail] {attached.Id} \"{attached.Subject}\" sent to {connection.CharacterName} with {attachments.Count} attachments");
        return true;
    }

    public static bool SendItem(PlayerConnection connection, string subjectKey, string messageKey, uint itemCrc, int count, uint?[]? materials = null, uint? teachItem = null, Guid? referenceId = null, uint[]? perks = null)
    {
        var stacks = Stacks(0, itemCrc, count, materials, teachItem, referenceId, perks);

        return stacks.Count <= MaxSlots
            && Send(connection, new Mail(Guid.NewGuid(), DateTimeOffset.UtcNow, subjectKey, messageKey, DefaultSender, Localised: true), stacks, Math.Max(DefaultSlots, stacks.Count));
    }

    public static bool SendReward(PlayerConnection connection, string name, string? jobChallenge = null, Guid? islandId = null)
    {
        var jobRank = connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var component) ? component : null;
        var info = RewardMailTable.Resolve(name,
            challenge => jobRank?.CompletedJobChallengeList.Contains(challenge, StringComparer.OrdinalIgnoreCase) == true,
            challenge => jobRank?.ActiveJobChallengeList.Any(active => active.Name.Equals(challenge, StringComparison.OrdinalIgnoreCase)) == true);

        if (info is null || !Enum.TryParse<RewardMailType>(info.Type, out var type))
        {
            Console.WriteLine($"[Mail] unknown reward mail {name}");
            return false;
        }

        var drops = LootTable.Roll(info.LootTable, MapSettings.BiomeOf(connection.WorldManager.Definition.Spec));
        var canBoost = info.BoostCost > 0 && drops.Count > 0;
        List<MailAttachment> rewards = [];

        foreach (var drop in drops)
            rewards.AddRange(Stacks(rewards.Count, drop.ItemCrc, drop.Count, LootTable.MaterialCrcs(drop.Materials), drop.TeachItem, islandId, drop.Perks));

        var slots = Math.Max(DefaultSlots, rewards.Count);
        var rewardCount = rewards.Count;

        if (canBoost)
        {
            List<MailAttachment> boosted = [];

            foreach (var drop in drops)
                boosted.AddRange(Stacks(boosted.Count, drop.Boost.ItemCrc, drop.Boost.Count, LootTable.MaterialCrcs(drop.Boost.Materials), drop.Boost.TeachItem, islandId));

            var half = Math.Max(DefaultSlots / 2, Math.Max(rewards.Count, boosted.Count));

            slots = half * 2;
            rewardCount = Math.Max(rewards.Count, boosted.Count);
            rewards = [.. rewards, .. boosted.Select(item => item with { Slot = item.Slot + half })];
        }

        if (slots > MaxSlots)
        {
            Console.WriteLine($"[Mail] {info.Name} rolled {rewards.Count} stacks, only {MaxSlots} slots fit");
            return false;
        }

        if (drops.Count == 0)
            Console.WriteLine($"[Mail] {info.Name} loot {info.LootTable} rolled nothing");

        return Send(connection, new Mail(Guid.NewGuid(), DateTimeOffset.UtcNow, info.Subject, info.Message, info.Sender, Localised: true)
        {
            AutoOpen = info.AutoOpen,
            AutoDelete = info.AutoDelete,
            IslandId = islandId,
            Reward = new MailReward(type, canBoost ? MailBoostStatus.Undecided : MailBoostStatus.None, canBoost ? info.BoostCost : 0,
                canBoost && info.ForcePlayerToBoost, jobChallenge, rewardCount)
        }, rewards, slots);
    }

    public static void Check(PlayerConnection connection)
    {
        connection.Send(new EntitySync
        {
            Id = connection.PlayerEntity.Id,
            SyncData = connection.PlayerEntity.GetSyncData(newEntity: false, onlyParameter: nameof(ClientMailBoxComponent.MailItemList))
        });
        connection.Send(new RemoteMailSynced());
    }

    public static void MarkRead(PlayerConnection connection, Guid? id)
    {
        if (!TryFind(connection, id, out var mailbox, out var mail))
            return;

        if (!mail.Read)
            Replace(connection, mailbox, mail with { Read = true });

        Console.WriteLine($"[Mail] {mail.Id} read");
    }

    public static void Delete(PlayerConnection connection, Guid? id)
    {
        if (!TryFind(connection, id, out var mailbox, out var mail))
            return;

        var entityManager = connection.WorldManager.EntityManager;

        if (Items(entityManager, mail).Any(entry => CanTake(entityManager, mail, entry.Slot)))
        {
            mailbox.MailItemList = [.. mailbox.MailItemList];
            Console.WriteLine($"[Mail] {mail.Id} not deleted: it still has attachments");
            return;
        }

        var leftovers = Items(entityManager, mail).Select(entry => entry.Item.Id).ToList();

        if (mail.AttachmentEntityId != 0)
            Remove(connection, mail.AttachmentEntityId);

        foreach (var item in leftovers)
            Remove(connection, item);

        mailbox.MailItemList = [.. mailbox.MailItemList.Where(other => other.Id != mail.Id)];
        connection.SaveState();

        Console.WriteLine($"[Mail] {mail.Id} deleted");
    }

    public static void SetBoost(PlayerConnection connection, Guid? id, MailBoostStatus status)
    {
        if (!TryFind(connection, id, out var mailbox, out var mail))
            return;

        if (mail.Reward is not { BoostStatus: MailBoostStatus.Undecided } reward
            || status is not (MailBoostStatus.Unboosted or MailBoostStatus.Boosted)
            || status == MailBoostStatus.Unboosted && reward.ForceBoost)
        {
            Reject($"{status} is not a choice for this mail");
            return;
        }

        if (status == MailBoostStatus.Boosted)
        {
            if (!connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet) || wallet.Balance(HardCurrency) < reward.BoostCost)
            {
                Reject($"boost costs {reward.BoostCost}");
                return;
            }

            wallet.Add(HardCurrency, -(int)reward.BoostCost);
        }

        Replace(connection, mailbox, mail with { Reward = reward with { BoostStatus = status } });
        Console.WriteLine($"[Mail] {mail.Id} rewards: {status}, cost {(status == MailBoostStatus.Boosted ? reward.BoostCost : 0)}");

        if (mail.AutoDelete)
            CollectChosen(connection, mail.Id);

        void Reject(string reason)
        {
            mailbox.MailItemList = [.. mailbox.MailItemList];
            Console.WriteLine($"[Mail] {mail.Id} boost rejected: {reason}");
        }
    }

    public static bool IsAttachmentEntity(Entity entity) => entity.Name == AttachmentEntity;

    private static void CollectChosen(PlayerConnection connection, Guid id)
    {
        var entityManager = connection.WorldManager.EntityManager;

        if (!TryFind(connection, id, out var mailbox, out var mail)
            || AttachmentsOf(entityManager, mail) is not { } attachments
            || !entityManager.TryGetEntity(mail.AttachmentEntityId, out var container))
            return;

        var items = Items(entityManager, mail).ToLookup(entry => CanTake(entityManager, mail, entry.Slot));
        var refused = items[false].Select(entry => entry.Item.Id).ToHashSet();

        attachments.InventoryEntityList = [.. attachments.InventoryEntityList.Select(item => refused.Contains(item) ? 0 : item)];

        foreach (var item in refused)
            Remove(connection, item);

        Replace(connection, mailbox, mail with { AttachmentIds = AttachmentIds(entityManager, container) });

        foreach (var (slot, _, component) in items[true])
            Packets.InventoryItemTransfer.Transfer(connection, container.Id, connection.PlayerEntity.Id, slot + FirstSlot, component.InventorySlotData.Count);
    }

    public static bool CanTake(PlayerConnection connection, Entity source, int slot)
        => connection.PlayerEntity.TryGetComponent<ClientMailBoxComponent>(out var mailbox)
            && mailbox.MailItemList.Find(mail => mail.AttachmentEntityId == source.Id) is { } mail
            && CanTake(connection.WorldManager.EntityManager, mail, slot - FirstSlot);

    public static void AttachmentTaken(PlayerConnection connection, Entity source, uint itemCrc)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientMailBoxComponent>(out var mailbox)
            || mailbox.MailItemList.Find(mail => mail.AttachmentEntityId == source.Id) is not { } mail)
            return;

        var left = AttachmentIds(connection.WorldManager.EntityManager, source);

        Replace(connection, mailbox, mail with { AttachmentIds = left });
        JobChallengeProgress.TookFromMail(connection, mail.Reward?.Type, itemCrc);

        Console.WriteLine($"[Mail] {mail.Id} attachment {ItemTable.NameOf(ItemTable.IndexOf(itemCrc))} taken, {left.Count} left");
    }

    public static void ConfirmTaken(PlayerConnection connection, Guid? id, Guid? itemId)
    {
        if (TryFind(connection, id, out var mailbox, out var mail) && itemId is { } item && mail.AttachmentIds.Contains(item))
        {
            mailbox.MailItemList = [.. mailbox.MailItemList];
            Console.WriteLine($"[Mail] {mail.Id} attachment {item} is still in the mail");
        }
    }

    private static bool CanTake(IMapEntityManager entityManager, Mail mail, int slot)
    {
        if (slot < 0 || AttachmentsOf(entityManager, mail) is not { } attachments)
            return false;

        return mail.Reward?.BoostStatus switch
        {
            MailBoostStatus.Undecided => false,
            MailBoostStatus.Unboosted => slot < attachments.MaxInventorySlots / 2,
            MailBoostStatus.Boosted => slot >= attachments.MaxInventorySlots / 2,
            _ => true
        };
    }

    public static List<MailAttachment> Stacks(int firstSlot, uint itemCrc, int count, uint?[]? materials, uint? teachItem, Guid? islandId = null, uint[]? perks = null)
    {
        var limit = Math.Max(1, StackLimitTable.Get(itemCrc));
        List<MailAttachment> stacks = [];

        for (var left = count; left > 0; left -= limit)
            stacks.Add(new MailAttachment(firstSlot + stacks.Count, itemCrc, Math.Min(left, limit), materials, TeachItem: teachItem, IslandId: islandId, Perks: perks));

        return stacks;
    }

    private static Mail Attach(IMapEntityManager entityManager, Mail mail, IReadOnlyList<MailAttachment> attachments, int slots, out List<Entity> created)
    {
        created = [];

        if (attachments.Count == 0
            || !entityManager.TryCreateEntity(AttachmentEntity, out var entity)
            || !entity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return mail;

        var list = Enumerable.Repeat(0, FirstSlot + slots).ToList();

        foreach (var attachment in attachments)
        {
            if (attachment.Slot < 0 || attachment.Slot >= slots
                || PlayerInitializer.CreateInventoryItem(entityManager, attachment.ItemCrc, attachment.Count, attachment.ItemUuid, attachment.Materials, attachment.Durability, attachment.TeachItem, attachment.IslandId, perks: attachment.Perks) is not { } item)
                continue;

            if (item.TryGetComponent<InventoryItemComponent>(out var component) && component.InventorySlotData.ItemUUID is null)
                component.InventorySlotData.ItemUUID = attachment.ItemUuid ?? Util.NewGuid();

            list[FirstSlot + attachment.Slot] = item.Id;
            created.Add(item);
        }

        if (entity.TryGetComponent<ClientHomeIslandReferenceComponent>(out var reference))
            reference.IslandUuid = mail.IslandId;

        inventory.MaxInventorySlots = (byte)slots;
        inventory.InventoryEntityList = list;
        created.Add(entity);

        return mail with { AttachmentEntityId = entity.Id, AttachmentIds = AttachmentIds(entityManager, entity) };
    }

    private static ClientInventoryComponent? AttachmentsOf(IMapEntityManager entityManager, Mail mail)
        => mail.AttachmentEntityId != 0
            && entityManager.TryGetEntity(mail.AttachmentEntityId, out var entity)
            && entity.TryGetComponent<ClientInventoryComponent>(out var inventory)
                ? inventory
                : null;

    private static IEnumerable<(int Slot, Entity Item, InventoryItemComponent Component)> Items(IMapEntityManager entityManager, Mail mail)
        => AttachmentsOf(entityManager, mail) is { } attachments ? Items(entityManager, attachments) : [];

    private static IEnumerable<(int Slot, Entity Item, InventoryItemComponent Component)> Items(IMapEntityManager entityManager, ClientInventoryComponent attachments)
    {
        for (var slot = FirstSlot; slot < attachments.InventoryEntityList.Count; slot++)
            if (attachments.InventoryEntityList[slot] is var id and not 0
                && entityManager.TryGetEntity(id, out var item)
                && item.TryGetComponent<InventoryItemComponent>(out var component)
                && component.InventorySlotData.Name is not null)
                yield return (slot - FirstSlot, item, component);
    }

    private static List<Guid> AttachmentIds(IMapEntityManager entityManager, Entity entity)
        => entity.TryGetComponent<ClientInventoryComponent>(out var attachments)
            ? [.. Items(entityManager, attachments)
                .Select(entry => Guid.TryParse(entry.Component.InventorySlotData.ItemUUID, out var id) ? id : (Guid?)null)
                .OfType<Guid>()]
            : [];

    private static bool TryFind(PlayerConnection connection, Guid? id, [NotNullWhen(true)] out ClientMailBoxComponent? mailbox, [NotNullWhen(true)] out Mail? mail)
    {
        mail = null;

        if (connection.PlayerEntity.TryGetComponent(out mailbox) && (mail = mailbox.MailItemList.Find(other => other.Id == id)) is not null)
            return true;

        Console.WriteLine($"[Mail] {connection.CharacterName} has no mail {id}");
        return false;
    }

    private static void Replace(PlayerConnection connection, ClientMailBoxComponent mailbox, Mail mail)
    {
        mailbox.MailItemList = [.. mailbox.MailItemList.Select(other => other.Id == mail.Id ? mail : other)];
        connection.SaveState();
    }

    private static void Remove(PlayerConnection connection, int entityId)
    {
        connection.WorldManager.EntityManager.RemoveEntity(entityId);
        connection.PlayerConnectionManager.BroadcastRemovedAfterSync(entityId);
    }
}
