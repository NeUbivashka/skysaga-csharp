using System.Linq;

namespace SkySaga.Game.Components;

public class WalletComponent : Component
{
    public WalletData WalletCurrency { get; set => SetIfChanged(ref field, value); } = new();

    public int Balance(uint currencyCrc)
        => WalletCurrency.CurrencyList.Find(entry => entry.NameHash == currencyCrc)?.Value ?? 0;

    public void Add(uint currencyCrc, int amount)
    {
        if (amount == 0)
            return;

        List<WalletData.CurrencyData> list = [.. WalletCurrency.CurrencyList.Where(entry => entry.NameHash != currencyCrc)];
        list.Add(new WalletData.CurrencyData { NameHash = currencyCrc, Value = Balance(currencyCrc) + amount });
        WalletCurrency = new WalletData { CurrencyList = list };
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(WalletCurrency), StringComparison.OrdinalIgnoreCase))
        {
            WalletCurrency.Serialize(bitStream);

            return true;
        }

        return false;
    }
}