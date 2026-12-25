import gzip
import json
import math
import os

from make_voxel_loot import first_resource
from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "BlueprintStudio.json.gz")

SIZE_CHUNKS = (10, 5, 10)
CENTRE_X, CENTRE_Z = 159.5, 160.5
RADIUS = 62
FLOOR_Y = 79
DEPTH = 14
BUILD_MIN, BUILD_MAX = (136, 143), (183, 186)
PLAYER = (160, FLOOR_Y + 1, 130)
CREATOR = (160, FLOOR_Y + 1, 138)
CHEST, CHEST_SLOTS = "Chest_Major_Stone", 46
CHEST_X, CHEST_Z, CHEST_STEP = (138, 142, 146, 150, 170, 174, 178, 182), 138, 6
GRASS, SOIL, ROCK, FLOOR, BORDER = "Grass_Blue", "Clay", "Rock_Blue", "Stone_White", "Stone_Blue"


def shore(x, z):
    angle = math.atan2(z - CENTRE_Z, x - CENTRE_X)
    return RADIUS + 3 * math.sin(3 * angle) + 2 * math.sin(7 * angle + 1) - math.hypot(x - CENTRE_X, z - CENTRE_Z)


def surface(x, z):
    inside = BUILD_MIN[0] <= x < BUILD_MAX[0] and BUILD_MIN[1] <= z < BUILD_MAX[1]
    edge = BUILD_MIN[0] - 1 <= x <= BUILD_MAX[0] and BUILD_MIN[1] - 1 <= z <= BUILD_MAX[1]
    return FLOOR if inside else BORDER if edge else GRASS


def coloured(geo, resource):
    primary = resource["MaterialCategories"]["Primary"]
    if not primary["Category"]:
        return [resource["Name"]]
    colours = {v["Material"].split("_")[1] for v in geo["Voxels"] if v["Material"]}
    names = [m["Name"] for m in geo["Materials"] if m["Name"].rsplit("_", 1)[0] == primary["Category"] and m["Name"].rsplit("_", 1)[1] in colours]
    if names:
        return [f"{resource['Name']}/{name}" for name in sorted(names)]
    return [f"{resource['Name']}/{primary['DefaultMaterial']}" if primary["DefaultMaterial"] else resource["Name"]]


def stock(geo):
    resources = {r["Name"]: r for r in geo["Resources"]}
    tables, lists = {t["Name"]: t for t in geo["LootTables"]}, {t["Name"]: t for t in geo["LootLists"]}
    blocks = {first_resource(v["LootTable"], tables, lists) for v in geo["Voxels"]} - {None}
    ingredients = set()
    for recipe in geo["Recipes"]:
        if "Device" not in resources.get(recipe["Output"]["Resource"], {}):
            continue
        ingredients |= {entry["Resource"] for entry in [*recipe["MaterialInputs"].values(), *recipe["ExtraInputs"]] if entry.get("Resource")}
    order = [*sorted(blocks, key=lambda name: (len(coloured(geo, resources[name])) == 1, name)), *sorted(ingredients - blocks)]
    chests = [[]]
    for items in (coloured(geo, resources[name]) for name in order):
        if len(chests[-1]) + len(items) > CHEST_SLOTS:
            chests.append([])
        chests[-1] += items
    return chests


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    index = {v["Name"]: v["VoxelIndex"] for v in geo["Voxels"]}
    voxels = []
    for x in range(SIZE_CHUNKS[0] * 32):
        for z in range(SIZE_CHUNKS[2] * 32):
            distance = shore(x, z)
            if distance < 0:
                continue
            thickness = 1 + round(DEPTH * min(1, distance / 40) ** 0.6)
            for y in range(FLOOR_Y - thickness + 1, FLOOR_Y + 1):
                name = surface(x, z) if y == FLOOR_Y else SOIL if y >= FLOOR_Y - 2 else ROCK
                voxels.append({"x": x, "y": y, "z": z, "block": index[name], "meta": 0})
    chests = stock(geo)
    entities = [
        {"name": "Player", "x": PLAYER[0], "y": PLAYER[1], "z": PLAYER[2], "yaw": 0},
        {"name": "BlueprintStudio", "x": PLAYER[0], "y": PLAYER[1], "z": PLAYER[2]},
        {"name": "BlueprintCreator", "x": CREATOR[0], "y": CREATOR[1], "z": CREATOR[2], "yaw": 180},
    ]
    for number, items in enumerate(chests):
        row, column = divmod(number, len(CHEST_X))
        entities.append({"name": CHEST, "x": CHEST_X[column], "y": FLOOR_Y + 1, "z": CHEST_Z - row * CHEST_STEP, "yaw": 180,
                         "unlimitedItems": True, "items": items})
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "palette": "BiomePalette_BlueprintStudio",
        "voxels": voxels,
        "entities": entities,
    }
    with open(OUT, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(voxels)} voxels, {sum(map(len, chests))} stock items in {len(chests)} chests -> {OUT}")


if __name__ == "__main__":
    main()
