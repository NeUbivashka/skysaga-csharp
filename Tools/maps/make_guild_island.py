import gzip
import json
import math
import os

from targets import GAME
OUT = os.path.join(GAME, "Data", "GuildIsland.json.gz")

SIZE_CHUNKS = (6, 4, 6)
SIZE = SIZE_CHUNKS[0] * 32
CENTRE = (SIZE - 1) / 2
RADIUS = 78
FLOOR_Y = 6
SEA_LEVEL = 5
SEA_BED_Y = 2
AIRSHIP = (30, FLOOR_Y + 1, 96)
TOP_LAYER, EXPOSED_TOP_LAYER, ROCK, COAST = 201, 202, 203, 204
GENERIC_VOXELS = {TOP_LAYER: "TopLayer", EXPOSED_TOP_LAYER: "ExposedTopLayer", ROCK: "Rock_1", COAST: "CoastFloor"}


def shore(x, z):
    angle = math.atan2(z - CENTRE, x - CENTRE)
    radius = RADIUS + 3 * math.sin(3 * angle) + 2 * math.sin(7 * angle + 1)
    return radius - math.hypot(x - CENTRE, z - CENTRE)


def column(x, z):
    distance = shore(x, z)
    if distance >= 3:
        return FLOOR_Y, EXPOSED_TOP_LAYER, TOP_LAYER
    height = max(SEA_BED_Y, min(FLOOR_Y - 1, FLOOR_Y - 1 - math.floor((3 - distance) / 2)))
    return height, COAST, COAST


def main():
    voxels = []
    for x in range(SIZE):
        for z in range(SIZE):
            top, surface, soil = column(x, z)
            for y in range(top + 1):
                block = surface if y == top else soil if y >= top - 2 and top == FLOOR_Y else ROCK
                voxels.append({"x": x, "y": y, "z": z, "block": block, "meta": 0})
    data = {
        "mapSizeChunks": dict(zip("xyz", SIZE_CHUNKS)),
        "gameMode": 1,
        "genericVoxels": GENERIC_VOXELS,
        "voxels": voxels,
        "entities": [
            {"name": "SeaLevel", "x": 0, "y": 0, "z": 0, "seaLevel": SEA_LEVEL, "seaFloorLevel": 0},
            {"name": "Airship", "x": AIRSHIP[0], "y": AIRSHIP[1], "z": AIRSHIP[2]},
        ],
    }
    with open(OUT, "wb") as f:
        f.write(gzip.compress(json.dumps(data, separators=(",", ":")).encode(), mtime=0))
    print(f"{len(voxels)} voxels -> {OUT}")


if __name__ == "__main__":
    main()
