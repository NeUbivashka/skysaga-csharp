import gzip
import json
import math
import os

import make_guild_island as flat
from targets import GAME

SPACIOUS = flat.CENTRE
MINIMAL_RADIUS = 22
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


def save(name, voxels, airship):
    data = {
        "mapSizeChunks": dict(zip("xyz", flat.SIZE_CHUNKS)),
        "gameMode": 1,
        "genericVoxels": flat.GENERIC_VOXELS,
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
    save("MinimalIsland", ground(minimal_column), (82, FLOOR + 1, 96))


if __name__ == "__main__":
    main()
