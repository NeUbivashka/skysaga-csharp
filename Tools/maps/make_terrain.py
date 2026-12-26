import json
import os

from make_adventure_maps import creature_lists, set_creatures
from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "Terrain.json")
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
        {"Set": entry["Value"], "Difficulties": [d["Difficulty"] for d in entry["Difficulty"]["Values"]], "Creatures": set_creatures(sets, lists, entry["Value"])}
        for entry in b["CreatureSets"]["ValidCreatureSetsForType"]["Cave"]["ValidCreatureSets"]] for b in geo["Biomes"]}
    out["CreatureSets"] = {name: set_creatures(sets, lists, name) for name in sets}
    dungeons = geo["MapGeneratorGlobalConstants"][0]["MapGeneration"]["Dungeons"]
    out["CaveRooms"] = {difficulty: entry["Value"] for difficulty, entry in dungeons["NumberOfLandmarkRooms"].items()}
    out["RoomDistance"] = dungeons["PreferredDistanceBetweenRooms"]

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, indent=1)
        f.write("\n")
    print(f"{os.path.getsize(OUT) // 1024} KB -> {OUT}")


if __name__ == "__main__":
    main()