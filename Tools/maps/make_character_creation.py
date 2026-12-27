import json
import os

from targets import GAME

OUT = os.path.join(GAME, "Data", "CharacterCreation.json")
SHIP = (48, 31, 48)
PLAYER_YAW = 180.0
SHIP_YAW = (PLAYER_YAW + 270.0) % 360.0
PROP_Y = 8
INVISIBLE_WALL = 125


def main():
    x, y, z = SHIP
    entities = [
        {"name": "Player", "x": x, "y": y, "z": z, "yaw": PLAYER_YAW},
        {"name": "Airship_FTUE", "x": x, "y": y, "z": z, "yaw": SHIP_YAW},
        {"name": "PilotHelmet_CC", "x": x, "y": PROP_Y, "z": z, "yaw": PLAYER_YAW},
        {"name": "PaperMap_CC", "x": x, "y": PROP_Y, "z": z, "yaw": PLAYER_YAW},
    ]
    world = {"mapSizeChunks": {"x": 6, "y": 4, "z": 6}, "biomeName": "Forest", "gameMode": 9, "voxels": [{"x": x, "y": y - 1, "z": z, "block": INVISIBLE_WALL, "meta": 0}], "entities": entities}
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(world, f)
    print(OUT)


if __name__ == "__main__":
    main()
