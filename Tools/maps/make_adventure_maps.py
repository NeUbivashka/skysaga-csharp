import gzip
import json
import os
import random

from targets import GAME, GEODATA

SIZE_CHUNKS = (6, 4, 6)
EDGE = 8
ARRIVAL = (23, 64)
CREATURE_NAMES = 3
CREATURES_PER_NAME = 2
CREATURE_ROW_X = 70
CREATURE_ROW_Z = 40
CREATURE_SPACING = 12
TOP_BLOCK = 201
UNDER_BLOCK = 202
ROCK_BLOCK = 203
GENERIC_VOXELS = {TOP_BLOCK: "ExposedTopLayer", UNDER_BLOCK: "TopLayer", ROCK_BLOCK: "Rock_1"}
TREE_COUNT = 10
OUTCROP_COUNT = 6
OUTCROP_SIZE = 4
OUTCROP_HEIGHT = 3
PREFIXES = {"Desert": "Desert_", "Forest": "Forest_", "Jungle": "Jungle_", "Mountain": "Arctic_"}
TREES = {"Desert": ["DesertCactus"], "Forest": ["ForestTree"], "Jungle": ["PalmTree", "BambooTree"], "Mountain": ["MountainTree"]}


def creature_lists():
    lists = {}
    with open(os.path.join(GAME, "Data", "CreatureAi.txt"), encoding="utf-8") as f:
        for line in f:
            parts = line.split()
            if parts and parts[0] == "creaturelist":
                lists[parts[1]] = parts[3:]
    return lists


def allows(field, value):
    return field == "*" or (value in field.lstrip("!").split(",")) != field.startswith("!")


def expand(lists, name, seen, biome):
    names = []
    if name in seen:
        return names
    seen.add(name)
    for entry in lists.get(name, []):
        fields = entry.split(":")
        if not allows(fields[5], biome) or not allows(fields[6], ""):
            continue
        if fields[1] == "bp":
            names.append(fields[2])
        elif fields[1] == "list":
            names += expand(lists, fields[2], seen, biome)
    return names


def set_creatures(sets, lists, name, biome):
    found = set()
    for entry in sets[name]["CreatureSetTypes"]["Creatures"]["CreatureSetEntries"]:
        found.update(expand(lists, entry["CreatureList"], set(), biome))
    return sorted({n for n in found if n.endswith("_0")} or found)


def creatures(geo, lists, region, biome, rng):
    sets = {s["Name"]: s for s in geo["CreatureSets"]}
    terrain = region["CreatureSetSelections"]["Terrain"]
    selection = terrain.get("SelectionData") or terrain["SelectionPerDifficulty"]["Hard"]["SelectionData"]
    if selection.get("PermanentCreatures"):
        return set_creatures(sets, lists, selection["PermanentCreatures"], region["Biome"])[:CREATURE_NAMES]
    native = []
    for entry in biome["CreatureSets"]["ValidCreatureSetsForType"]["Terrain"]["ValidCreatureSets"]:
        names = [n for n in set_creatures(sets, lists, entry["Value"], region["Biome"]) if n.startswith(PREFIXES[region["Biome"]])]
        if names:
            native.append(names)
    return rng.choice(native)[:CREATURE_NAMES]


def build(geo, lists, region):
    biome = next(b for b in geo["Biomes"] if b["Name"] == region["Biome"])
    sea = biome["SeaLevel"]
    floor = sea + 1
    ground = floor + 1
    size_x, size_z = SIZE_CHUNKS[0] * 32, SIZE_CHUNKS[2] * 32
    rng = random.Random(region["Name"])

    def block(y):
        return TOP_BLOCK if y == floor else UNDER_BLOCK if y == floor - 1 else ROCK_BLOCK

    voxels = [{"x": x, "y": y, "z": z, "block": block(y), "meta": 0}
              for y in range(floor + 1) for z in range(size_z) for x in range(size_x)]

    def free_spot(margin):
        while True:
            x, z = rng.randrange(EDGE + margin, size_x - EDGE - margin), rng.randrange(EDGE + margin, size_z - EDGE - margin)
            if abs(x - ARRIVAL[0]) > 16 or abs(z - ARRIVAL[1]) > 16:
                return x, z

    for _ in range(OUTCROP_COUNT):
        ox, oz = free_spot(OUTCROP_SIZE)
        voxels += [{"x": ox + dx, "y": ground + dy, "z": oz + dz, "block": ROCK_BLOCK, "meta": 0}
                   for dy in range(OUTCROP_HEIGHT) for dz in range(OUTCROP_SIZE - dy) for dx in range(OUTCROP_SIZE - dy)]

    entities = [{"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": sea, "seaFloorLevel": 0},
                {"name": "Airship", "x": ARRIVAL[0], "y": ground, "z": ARRIVAL[1]}]
    for i in range(TREE_COUNT):
        x, z = free_spot(8)
        entities.append({"name": "Tree", "x": x, "y": ground, "z": z, "treeType": rng.choice(TREES[region["Biome"]]), "seed": rng.randrange(1, 1000)})
    for i, name in enumerate(creatures(geo, lists, region, biome, rng)):
        for j in range(CREATURES_PER_NAME):
            entities.append({"name": name, "x": CREATURE_ROW_X + j * CREATURE_SPACING, "y": ground, "z": CREATURE_ROW_Z + i * CREATURE_SPACING})

    return {"mapSizeChunks": {"x": SIZE_CHUNKS[0], "y": SIZE_CHUNKS[1], "z": SIZE_CHUNKS[2]},
            "biomeName": region["Biome"], "region": region["Name"], "genericVoxels": GENERIC_VOXELS, "voxels": voxels, "entities": entities}


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)
    lists = creature_lists()
    total = 0
    for region in sorted(geo["Regions"], key=lambda r: r["Index"]):
        if region["Biome"] not in TREES:
            continue
        world = build(geo, lists, region)
        path = os.path.join(GAME, "Data", f"Adventure_{region['Name']}.json.gz")
        with open(path, "wb") as raw, gzip.GzipFile(fileobj=raw, mode="wb", mtime=0, filename="") as f:
            f.write(json.dumps(world, separators=(",", ":")).encode("utf-8"))
        size = os.path.getsize(path)
        total += size
        names = sorted({e["name"] for e in world["entities"]} - {"SeaLevel", "Airship", "Tree"})
        print(region["Name"], len(world["voxels"]), "voxels", size // 1024, "KB", names)
    print("total", total // 1024, "KB")


if __name__ == "__main__":
    main()
