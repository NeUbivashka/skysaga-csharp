using System.Linq;
using SkySaga.Data;

namespace SkySaga.Game.Components;

public class ClientPlayernameComponent : Component
{
    public const uint SigilTableCount = 27;
    private const uint SigilListEscape = 0x100;

    public uint CurrentSigil { get; set => SetIfChanged(ref field, value); }

    public List<(uint Index, uint Progress, uint Rank)> AvailablePlayerSigilList { get; set => SetIfChanged(ref field, value); } = [];

    public IEnumerable<(uint Index, uint Rank)> OwnedSigils => AvailablePlayerSigilList.Select(entry => (entry.Index, entry.Rank));

    public List<string> LearnedSigils { get; set; } = [];

    public void RefreshSigils(IEnumerable<string>? completedChallenges)
    {
        List<(uint, uint, uint)> owned = [.. PlayerSigils.Owned(Path.Combine(AppContext.BaseDirectory, "Data"), completedChallenges, LearnedSigils).Select(sigil => (sigil.Index, 0u, sigil.Rank))];

        if (!owned.SequenceEqual(AvailablePlayerSigilList))
            AvailablePlayerSigilList = owned;
    }

    public string? Playername
    {
        get;
        set => SetIfChanged(ref field, value);
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(Playername), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteString(Playername ?? " - ");

            return true;
        }

        if (parameterName.Equals(nameof(CurrentSigil), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteRangedIndex(CurrentSigil, SigilTableCount);

            return true;
        }

        if (parameterName.Equals(nameof(AvailablePlayerSigilList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)AvailablePlayerSigilList.Count, SigilListEscape);

            foreach (var (index, progress, rank) in AvailablePlayerSigilList)
            {
                bitStream.WriteRangedIndex(index, SigilTableCount);
                bitStream.WriteFullWidthUInt32(progress);
                bitStream.WriteFullWidthUInt32(rank);
            }

            return true;
        }

        return false;
    }
}
