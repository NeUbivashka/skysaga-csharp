import gzip
import json
import math
import os
import random

import make_guild_island as flat
from targets import GAME

SPACIOUS = flat.CENTRE
STONE, TRIM, WOOD, PATH = 205, 206, 207, 208
BUILDING_VOXELS = {STONE: "Stone_1", TRIM: "Stone_2", WOOD: "Wood_1", PATH: "Path"}
MINIMAL_RADIUS = 22
RUIN_X, RUIN_Z = range(86, 119), range(84, 108)
FLOOR = flat.FLOOR_Y


def minimal_column(x, z):
    distance = MINIMAL_RADIUS + 2 * math.sin(5 * math.atan2(z - SPACIOUS, x - SPACIOUS)) - math.hypot(x - SPACIOUS, z - SPACIOUS)
    if distance >= 0:
        return FLOOR, flat.EXPOSED_TOP_LAYER, flat.TOP_LAYER
    height = max(flat.SEA_BED_Y, FLOOR - 1 - math.floor(-distance / 2))
    return height, flat.COAST, flat.COAST


def ground(column):
    voxels = {}
    for x in range(flat.SIZE):
        for z in range(flat.SIZE):
            top, surface, soil = column(x, z)
            for y in range(top + 1):
                voxels[x, y, z] = surface if y == top else soil if y >= top - 2 and top == FLOOR else flat.ROCK
    return voxels


def ruin(voxels):
    dice = random.Random(36731)
    west, east, north, south = RUIN_X[0], RUIN_X[-1], RUIN_Z[0], RUIN_Z[-1]
    middle = (north + south) // 2
    for x in RUIN_X:
        for z in RUIN_Z:
            if dice.random() < 0.8:
                voxels[x, FLOOR, z] = TRIM if (x - west) % 8 == 0 or (z - north) % 8 == 0 else STONE
    for x in range(west - 40, west):
        for z in range(middle - 1, middle + 2):
            if dice.random() < 0.85:
                voxels[x, FLOOR, z] = PATH

    def wall(cells):
        height = 5
        for x, z in cells:
            height = min(8, max(1, height + dice.choice((-1, -1, 0, 0, 1, 1))))
            for y in range(1, height + 1):
                along = x if z in (north, south) else z
                if y in (3, 4) and along % 6 in (2, 3):
                    continue
                voxels[x, FLOOR + y, z] = TRIM if y == 1 else STONE

    wall([(x, north) for x in RUIN_X])
    wall([(x, south) for x in RUIN_X])
    wall([(east, z) for z in RUIN_Z])
    wall([(west, z) for z in RUIN_Z if abs(z - middle) > 2])

    for x in range(west + 6, east - 3, 7):
        for z in (north + 6, south - 6):
            for y in range(1, dice.randint(2, 8)):
                voxels[x, FLOOR + y, z] = TRIM
    for corner_x, corner_z in ((east - 4, north), (west, south - 4)):
        for x in range(corner_x, corner_x + 5):
            for z in range(corner_z, corner_z + 5):
                if x in (corner_x, corner_x + 4) or z in (corner_z, corner_z + 4):
                    for y in range(1, dice.randint(7, 12)):
                        voxels[x, FLOOR + y, z] = STONE
        for y in range(1, 4):
            voxels.pop((corner_x + 2, FLOOR + y, corner_z if corner_z == south - 4 else corner_z + 4), None)
    for _ in range(9):
        x, z = dice.choice(RUIN_X[2:-6]), dice.choice(RUIN_Z[2:-2])
        for step in range(dice.randint(2, 5)):
            voxels[x + step, FLOOR + 1, z] = WOOD
    for _ in range(40):
        x, z = dice.randint(west - 8, east + 8), dice.randint(north - 8, south + 8)
        if (x, FLOOR + 1, z) not in voxels and not (x < west and abs(z - middle) <= 1):
            voxels[x, FLOOR + 1, z] = STONE
    return voxels


def save(name, voxels, airship):
    data = {
        "mapSizeChunks": dict(zip("xyz", flat.SIZE_CHUNKS)),
        "gameMode": 1,
        "genericVoxels": flat.GENERIC_VOXELS | BUILDING_VOXELS,
        "voxels": [{"x": x, "y": y, "z": z, "block": block, "meta": 0} for (x, y, z), block in sorted(voxels.items())],
        "entities": [
            {"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": flat.SEA_LEVEL, "seaFloorLevel": 0},
            {"name": "Airship", "x": airship[0], "y": airship[1], "z": airship[2]},
        ],
    }
    out = os.path.join(GAME, "Data", name + ".json.gz")
    with open(out, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(voxels)} voxels -> {out}")


def main():
    save("FlatIsland", ground(flat.column), flat.AIRSHIP)
    save("RuinIsland", ruin(ground(flat.column)), flat.AIRSHIP)
    save("MinimalIsland", ground(minimal_column), (82, FLOOR + 1, 96))


if __name__ == "__main__":
    main()
