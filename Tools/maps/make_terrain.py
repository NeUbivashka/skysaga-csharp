import json
import os

from make_adventure_maps import creature_lists, set_creatures
from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "Terrain.json")
SCENERY = ("Shrub_", "Grass_Clump_", "Bush", "Mushroom_", "Crop_", "Cave_", "Rock_")
SLOTS = ("Primary", "Secondary", "Tertiary", "Quaternary")
TABLES = ("NoiseModules", "IslandGenerators", "TerrainBases", "Topographies", "StrataGenerators", "TopLayerGenerators", "TerrainGenerators")


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)

    out = {table: {e["Name"]: {k: v for k, v in e.items() if k not in ("Name", "Index")} for e in geo[table]} for table in TABLES}
    out["Biomes"] = {b["Name"]: {"SeaLevel": b["SeaLevel"], "TerrainGenerators": b["TerrainGenerators"]} for b in geo["Biomes"]}
    out["MaterialFrequencies"] = {
        difficulty: [entry["Frequencies"][f"Biome{i}"]["Frequency"] for i in (1, 2, 3)]
        for difficulty, entry in geo["MapGeneratorGlobalConstants"][0]["MapGeneration"]["BiomeRandomMaterialFrequencies"].items()}

    sets, lists = {s["Name"]: s for s in geo["CreatureSets"]}, creature_lists()
    out["CaveCreatures"] = {b["Name"]: [
        {"Set": entry["Value"], "Difficulties": [d["Difficulty"] for d in entry["Difficulty"]["Values"]], "Creatures": set_creatures(sets, lists, entry["Value"], b["Name"])}
        for entry in b["CreatureSets"]["ValidCreatureSetsForType"]["Cave"]["ValidCreatureSets"]] for b in geo["Biomes"]}
    out["CreatureSets"] = {name: {b["Name"]: set_creatures(sets, lists, name, b["Name"]) for b in geo["Biomes"]} for name in sets}
    out["UltraRareCreatures"] = {b["Name"]: set_creatures(sets, lists, b["CreatureSets"]["UltraRareCreatureSet"], b["Name"])
                                 for b in geo["Biomes"] if b["CreatureSets"]["UltraRareCreatureSet"]}
    dungeons = geo["MapGeneratorGlobalConstants"][0]["MapGeneration"]["Dungeons"]
    out["CaveRooms"] = {difficulty: entry["Value"] for difficulty, entry in dungeons["NumberOfLandmarkRooms"].items()}
    out["RoomDistance"] = dungeons["PreferredDistanceBetweenRooms"]

    with open(os.path.join(GAME, "Data", "AdventureBuildings.json"), encoding="utf-8") as f:
        props = {prop["Name"] for building in json.load(f).values() for prop in building["Props"]}
    out["SceneryMaterials"] = {
        r["Name"]: [r["MaterialCategories"][slot]["Category"] for slot in SLOTS if r["MaterialCategories"][slot]["Category"]]
        for r in geo["Resources"] if r["Name"].startswith(SCENERY) or r["Name"] in props}
    used = {category for categories in out["SceneryMaterials"].values() for category in categories}
    out["PaletteMaterials"] = {
        str(p["Index"] + 1): {category: list(p["Materials"]["DefaultMaterialInfo"][category].values()) for category in sorted(used)}
        for p in geo["BiomePalettes"]}

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, indent=1)
        f.write("\n")
    print(f"{os.path.getsize(OUT) // 1024} KB -> {OUT}")


if __name__ == "__main__":
    main()