using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class BlueprintShop
{
    private static readonly uint Coins = Util.ComputeCrc32("Coins");
    private static readonly uint HardCurrency = Util.ComputeCrc32("SkySagaHardCurrency");
    private static readonly uint Projector = Util.ComputeCrc32(BlueprintRules.Data.ProjectorItem);
    private static readonly uint Scroll = Util.ComputeCrc32(BlueprintStudios.Scroll);

    public static void TakeScroll(PlayerConnection connection)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId || BlueprintStore.StudioCount(characterId) >= BlueprintRules.Data.MaximumStudios)
        {
            Console.WriteLine($"[Blueprints] no scroll for {connection.CharacterName}: too many studios.");
            return;
        }

        if (!Deliver(connection, Scroll, teachItem: Util.ComputeCrc32(BlueprintRules.Data.StudioMapSpec)))
            return;

        Console.WriteLine($"[Blueprints] {connection.CharacterName} took a studio scroll.");
        JobChallengeProgress.Bought(connection, Scroll, 1);
    }

    private static bool Deliver(PlayerConnection connection, uint itemCrc, uint? teachItem = null, Guid? referenceId = null)
    {
        if (!connection.WorldManager.Info.HasTemporaryInventory && InventoryItems.Give(connection, itemCrc, 1, teachItem: teachItem, islandId: referenceId))
        {
            connection.SaveState();
            return true;
        }

        if (!Mailbox.SendItem(connection, "SHOP_BUYBYMAIL_TITLE", "SHOP_BUYBYMAIL_BODY", itemCrc, 1, teachItem: teachItem, referenceId: referenceId))
            return false;

        connection.Send(new ShopItemsSentToMailbox { EntityId = connection.PlayerEntity.Id });
        connection.SaveState();
        return true;
    }

    public static void Buy(PlayerConnection connection, Guid? blueprintId, bool hard)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return;

        if (blueprintId is not { } id || BlueprintStore.Load(id) is not { Blueprint.Listed: true } view)
        {
            connection.Send(new BlueprintShopPurchaseFailed { BlueprintUuid = blueprintId });
            Console.WriteLine($"[Blueprints] {connection.CharacterName} may not buy {blueprintId}: not for sale.");
            return;
        }

        var own = view.Blueprint.CreatorId == characterId;
        var currency = hard ? HardCurrency : Coins;
        var price = own ? 0 : hard ? BlueprintRules.HardCurrencyPrice(view.Blueprint.RetailCost) : view.Blueprint.RetailCost;

        if (wallet.Balance(currency) < price)
        {
            connection.Send(new BlueprintShopPurchaseFailed { BlueprintUuid = id, Record = view.Record, Flag = true });
            Console.WriteLine($"[Blueprints] {connection.CharacterName} cannot pay {price} for {id}.");
            return;
        }

        if (!Deliver(connection, Projector, referenceId: BlueprintProject.Create(id)))
        {
            connection.Send(new BlueprintShopPurchaseFailed { BlueprintUuid = id, Record = view.Record });
            return;
        }

        if (!own)
            BlueprintStore.AddSale(id);

        if (price > 0)
            wallet.Add(currency, -price);

        connection.SaveState();
        Console.WriteLine($"[Blueprints] {connection.CharacterName} bought {id} \"{view.Blueprint.Name}\" for {price} {(hard ? "hard currency" : "knots")}.");
    }

    public static void Revoke(PlayerConnection connection, Guid? blueprintId)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId || blueprintId is not { } id)
            return;

        var draft = BlueprintStore.Revoke(id, characterId);

        if (draft is { } world)
        {
            BlueprintStudios.Reopened(connection, world);
            Guilds.Refresh(connection);
        }

        connection.SendAfterSync(new BlueprintRevokeResult { BlueprintUuid = id, OwnerUuid = draft, Record = BlueprintStore.Load(id)?.Record ?? new() });
        Console.WriteLine($"[Blueprints] {connection.CharacterName} revokes {id}: {(draft is null ? "refused" : $"draft {draft} is open again")}.");
    }

    public static void SendSource(PlayerConnection connection, Guid? blueprintId)
    {
        var view = blueprintId is { } id ? BlueprintStore.Load(id) : null;

        connection.Send(new BlueprintSourceDataRequested
        {
            BlueprintUuid = blueprintId,
            Success = view is not null,
            Source = view is null ? BlueprintSource.Empty : BlueprintSource.FromBytes(view.Blueprint.Source)
        });
    }

    public static void Claim(PlayerConnection connection, Guid? blueprintId)
    {
        if (!connection.IsPlayerInitialized || connection.CharacterId is not { } characterId || blueprintId is not { } id
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return;

        var sales = BlueprintStore.TakeReward(id, characterId);
        var view = BlueprintStore.Load(id);
        var amount = sales * (view?.Blueprint.Commission ?? 0);

        if (sales > 0)
        {
            wallet.Add(Coins, amount);
            connection.SaveState();
            JobChallengeProgress.Earned(connection, "BlueprintCommission", "Coins", amount);
            JobChallengeProgress.BlueprintSold(connection, sales);
        }

        connection.SendAfterSync(new BlueprintSaleClaimResult { BlueprintUuid = id, Flag = sales > 0, Record = view?.Record ?? new(), Amount = sales, Balance = amount });
        Console.WriteLine($"[Blueprints] {connection.CharacterName} claims {sales} sales of {id}: {amount} knots.");
    }
}
