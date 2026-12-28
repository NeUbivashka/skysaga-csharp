using System.Linq;

namespace SkySaga.Game.Managers.World;

public static partial class TerrainGenerator
{
    private const int MaxPlants = 900;
    private const int MaxRocks = 60;
    private const int PlantRoom = 6;

    private static readonly Dictionary<string, (string Name, int Weight)[]> BiomePlants = new()
    {
        ["Desert"] = [("Bush_Desert_B", 14), ("Crop_Cactus_A", 12), ("Crop_Dates_A", 6)],
        ["Forest"] =
        [
            ("Grass_Clump_Green_A", 30), ("Shrub_A", 10), ("Shrub_B", 10), ("Shrub_Fern_A", 14), ("Shrub_CottonPlant_A", 10), ("Bush", 6),
            ("Mushroom_Field_A", 5), ("Mushroom_Field_B", 5), ("Crop_Wheat_A", 4), ("Crop_Fruit_Apple_A", 3), ("Crop_Pumpkin_A", 3)
        ],
        ["Jungle"] =
        [
            ("Shrub_Broadleaf_Plant_A", 16), ("Shrub_Fern_Large_A", 16), ("Shrub_Bulbous_Flower_A", 10), ("Shrub_Large_Flower_A", 10),
            ("Shrub_Large_Flower_B", 10), ("Shrub_Small_Tree_A", 8), ("Crop_Fruit_Jungle_A", 6)
        ],
        ["Mountain"] = [("Grass_Clump_Dead_A", 10), ("Grass_Clump_Dead_B", 10), ("Grass_Clump_Wild_A", 10), ("Grass_Clump_Wild_B", 10)],
    };

    private static readonly Dictionary<string, (string Name, int Weight)[]> BiomeRocks = new()
    {
        ["Mountain"] = [("Rock_Pile_A", 1)],
        [""] = [("Rock_A", 1), ("Rock_B", 1)],
    };

    private sealed partial class Map
    {
        private IEnumerable<WorldMapEntityData> Plants(Vector3Int arrival, List<WorldMapEntityData> placed)
        {
            var random = new Random(_seed ^ 0x504C414E);
            var used = placed.Where(entity => entity.Name is not ("SeaLevel" or OreEntity or KeystoneEntity)).Select(entity => (entity.X, entity.Z)).ToHashSet();
            var kinds = new[]
            {
                (Type: "TerrainRock", Names: BiomeRocks.GetValueOrDefault(_biome) ?? BiomeRocks[""], Most: MaxRocks),
                (Type: "Vegetation", Names: BiomePlants.GetValueOrDefault(_biome) ?? [], Most: MaxPlants)
            };

            foreach (var kind in kinds)
            {
                var spots = new List<(int X, int Z)>();

                for (var attempt = 0; attempt < _height.Length / 10 && spots.Count < kind.Most && kind.Names.Length > 0; attempt++)
                {
                    var (x, z) = (random.Next(PlantRoom, _sizeX - PlantRoom), random.Next(PlantRoom, _sizeZ - PlantRoom));
                    var height = HeightAt(x, z);

                    if (height - 1 <= _beachLevel + BeachRise || Placer(x, z, kind.Type) is not { } placer || Near(x, z, arrival.X, arrival.Z, PadRadius + 2)
                        || Unevenness(x, z, 1) > 1 || OnSite(x, z, 1) || OnPath(x, z, 0) || AtCave(x, z, 0) || AtGiant(x, z, 3) || !Selected(placer, x, z))
                        continue;

                    var separation = (int)Number(placer, "Separation");

                    if (spots.Any(spot => Near(x, z, spot.X, spot.Z, separation)) || Around(x, z).Any(used.Contains))
                        continue;

                    spots.Add((x, z));
                    used.Add((x, z));

                    yield return new WorldMapEntityData { Name = Weighted(kind.Names, random), X = x, Y = height, Z = z, Yaw = random.Next(4) * 90f };
                }
            }
        }

        private static IEnumerable<(int X, int Z)> Around(int x, int z)
            => from dx in Enumerable.Range(-2, 5) from dz in Enumerable.Range(-2, 5) select (x + dx, z + dz);

        private static string Weighted((string Name, int Weight)[] names, Random random)
        {
            var roll = random.Next(names.Sum(entry => entry.Weight));

            foreach (var (name, weight) in names)
                if ((roll -= weight) < 0)
                    return name;

            return names[^1].Name;
        }

        private JsonElement? Placer(int x, int z, string type)
            => Table("Topographies", _selected[_topography[z * _sizeX + x]]).GetProperty("SpawnPointPlacers").GetProperty("SpawnPointPlacers")
                .EnumerateArray().FirstOrDefault(entry => Text(entry, "Type") == type) is { ValueKind: JsonValueKind.Object } placer ? placer : null;

        private bool Selected(JsonElement placer, int x, int z)
            => !Flag(placer, "UseSelectionNoise") || !placer.TryGetProperty("SelectionNoise", out var noise)
                || NoiseOf(Text(noise, "Noise")).At(x, z) >= Number(noise, "Threshold");
    }
}
