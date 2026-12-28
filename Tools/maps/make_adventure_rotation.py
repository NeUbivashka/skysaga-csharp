import json
import os

from make_trees import crc32_name
from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "AdventureRotation.txt")
NAMES_OUT = os.path.join(GAME, "Data", "MapSpecNames.txt")
SCHEDULE_OUT = os.path.join(GAME, "Data", "AdventureSchedule.txt")
COSTS_OUT = os.path.join(GAME, "Data", "AdventureCosts.txt")
NAMED_TABLES = ("Biomes", "Regions", "Adventures", "BiomePalettes", "CreatureSets", "TimeOfDayPresets", "TimeOfDayPresetLists",
                "MapSizeCategories", "MapSizes", "TerrainGenerators", "Events", "AdventureCosts")

TERRAIN_TYPES = ["Sky", "SkyBonusWorld", "Surface", "Peak", "Subterranean", "Enclosed"]
DIFFICULTIES = ["Easy", "Medium", "Hard", "Noof"]


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)

    def wire(table, name):
        if not name:
            return 0
        return next(e["Index"] for e in geo[table] if e["Name"] == name) + 1

    adventures = {a["Name"]: a for a in geo["Adventures"]}

    def row(data):
        spec = data["MapSpec"]
        adventure = adventures[spec["Adventure"]]
        time_of_day = spec.get("TimeOfDay") or adventure["TimeOfDay"]
        if not time_of_day.get("TimeOfDayPreset") and not time_of_day.get("TimeOfDayPresetList"):
            time_of_day = adventure["TimeOfDay"]
        searchable = [
            wire("Biomes", spec["Biome"]),
            wire("Regions", spec["Region"]),
            wire("Adventures", spec["Adventure"]),
            DIFFICULTIES.index(spec["Difficulty"]),
            wire("BiomePalettes", adventure["BiomePalette"] or spec.get("Palette")),
            wire("CreatureSets", spec["FeatureCreatureSet"]),
            wire("CreatureSets", spec["TerrainCreatureSet"]),
            wire("CreatureSets", spec["CaveCreatureSet"]),
            wire("TimeOfDayPresets", time_of_day["TimeOfDayPreset"]),
            wire("TimeOfDayPresetLists", time_of_day["TimeOfDayPresetList"]),
            wire("MapSizeCategories", spec["MapSizeCategory"]),
            wire("MapSizes", spec.get("MapSize")),
            wire("TerrainGenerators", spec.get("TerrainGenerator")),
            wire("Events", spec["ActiveEvent"]),
        ]
        return " ".join([spec["Adventure"], *map(str, searchable), str(wire("AdventureCosts", data["Cost"])),
                         adventure.get("AdventureType", "-"), adventure["RootFeature"]])

    rows = [row(card["MapData"]) for biome in geo["Biomes"] for card in biome.get("Adventures", [])]

    schedule = geo["ContentSchedule"][0]
    first = schedule["AutoPopulateSettings"]["StartTime"]
    days = [f"{(entry['StartTime'] - first) // 86400} {row(card['AdventureMapSpec'])}"
            for entry in schedule["ScheduleEntries"] if entry["ContentType"] == "AdventureMaps" for card in entry["AdventureMapsData"]]

    with open(SCHEDULE_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(days) + "\n")
    print(f"{len(days)} scheduled cards -> {SCHEDULE_OUT}")

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} adventure cards -> {OUT}")

    costs = []
    for cost in sorted(geo["AdventureCosts"], key=lambda c: c["Index"]):
        for item in cost["Cost"]["List"]["Items"]:
            materials = item["ItemSpec"].get("Materials", {})
            chosen = [materials.get(slot, {}).get("MaterialOrDefault", {}).get("Material") or "-" for slot in ("Primary", "Secondary", "Tertiary", "Quaternary")]
            costs.append(" ".join([str(cost["Index"] + 1), item["ItemSpec"]["Resource"], str(item["Quantity"]), *chosen]))

    with open(COSTS_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(costs) + "\n")
    print(f"{len(costs)} cost items -> {COSTS_OUT}")

    names = [f"{table} {e['Name']} {e['Index'] + 1}" for table in NAMED_TABLES for e in sorted(geo[table], key=lambda e: e["Index"])]
    names += [f"TerrainTypes {a['Name']} {TERRAIN_TYPES.index(a['DefaultTerrainType'])}" for a in sorted(geo["Adventures"], key=lambda a: a["Index"])]
    names += [f"MapSizes{size['Category']} {size['Name']} {size['Index'] + 1}" for size in sorted(geo["MapSizes"], key=lambda s: s["Index"])]
    voxels = {v["Name"]: v["VoxelIndex"] for v in geo["Voxels"]}
    for palette in sorted(geo["BiomePalettes"], key=lambda p: p["Index"]):
        names += [f"Palette{palette['Index'] + 1} {slot} {voxels[entry['Voxel']]}"
                  for slot, entry in palette["Voxels"]["GenericVoxels"].items() if entry["Voxel"] in voxels]
        flower = palette["Materials"]["DefaultMaterialInfo"]["Plant"]["Material1"]
        if flower:
            names.append(f"Palette{palette['Index'] + 1} Plant_1 {crc32_name(flower)}")
    with open(NAMES_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(names) + "\n")
    print(f"{len(names)} names -> {NAMES_OUT}")


if __name__ == "__main__":
    main()
