import json
import os
import sys

from targets import GAME

OUT = os.path.join(GAME, "Data", "FtueOldCityStargazer.json")
MIRROR = 194
STONE_PILE = [[75, 9, 53]] + [[x, 9, 54] for x in range(73, 77)] + [[x, 9, 55] for x in range(73, 78)] \
    + [[74, 10, 54], [75, 10, 54], [75, 10, 55], [76, 10, 55], [75, 11, 55]]
BRIDGE = [[x, 8, z] for x in range(62, 73) for z in (49, 50)]
STONE_WHITE = 9
REMOVED = {"Airship", "Airship_FTUE", "OldCity_Trigger_Jump"}
CHANGED = {
    "OldCity_GladiatorSpawner_1": {"x": 97, "z": 146},
    "Light_Stone_Floor_3x1x3": {"materials": ["Stone_Grey", "Stone_Grey", "Jewel_Orange"]},
    "LogicNetwork_Input_PressurePad_Large": {"node": "pad"},
    "OldCity_PuzzleStonePile": {"yaw": 0, "cells": STONE_PILE, "cellBlock": STONE_WHITE},
    "OldCity_PuzzleBridge": {"yaw": 0, "cells": BRIDGE},
}
ADDED = [
    {"name": "Hub_Beam_OldCity", "x": 81, "y": 45, "z": 7, "yaw": 180},
    {"name": "OldCity_Trigger_Jump", "x": 97, "y": 13, "z": 137, "bounds": [7, 3, 5]},
    {"name": "OldCity_Trigger_ShieldBeam_Fall", "x": 98, "y": 14, "z": 123, "bounds": [9, 5, 2]},
    {"name": "OldCity_Trigger_InFrontOfBeam", "x": 98, "y": 10, "z": 94, "bounds": [9, 5, 3]},
    {"name": "PickupEntitySpawner", "x": 101, "y": 10, "z": 88, "yaw": 0},
    {"name": "OldCity_Trigger_EnterStorageRoom", "x": 106, "y": 10, "z": 87, "bounds": [2, 4, 3]},
    {"name": "Trigger_Generic", "x": 107, "y": 10, "z": 87, "proximity": "OldCity_Trigger_EnterRoom", "bounds": [2, 4, 5]},
    {"name": "Trigger_Generic", "x": 110, "y": 13, "z": 65, "proximity": "OldCity_Trigger_ExitRoom", "bounds": [9, 7, 2]},
    {"name": "OldCity_Fountain_Checkpoint", "x": 102, "y": 9, "z": 64},
    {"name": "OldCity_Trigger_CourtYard", "x": 98, "y": 9, "z": 58, "bounds": [12, 5, 3]},
    {"name": "OldCity_LeftWing_Checkpoint", "x": 118, "y": 9, "z": 49},
    {"name": "OldCity_RightWing_Checkpoint", "x": 79, "y": 9, "z": 49},
    {"name": "OldCity_Trigger_CrossBridge", "x": 57, "y": 9, "z": 50, "bounds": [2, 5, 6]},
    {"name": "OldCity_Explosion_Right_Floor", "x": 103, "y": 15, "z": 124, "spawns": ["Effect_FTUE_Fire_Large"]},
    {"name": "OldCity_ExplosionMediumRight", "x": 91, "y": 10, "z": 88, "spawns": ["Effect_FTUE_Fire_Large"]},
    {"name": "OldCity_Explosion_Small_Right_Floor", "x": 104, "y": 12, "z": 108, "spawns": ["Effect_FTUE_Fire"]},
    {"name": "OldCity_ExplosionEnterRoom", "x": 107, "y": 11, "z": 83, "spawns": ["Effect_FTUE_Fire"]},
    {"name": "OldCity_Explosion_Small_FountainArea_Dock", "x": 106, "y": 10, "z": 38},
    {"name": "OldCity_Explosion_FountainArea_Dock", "x": 98, "y": 10, "z": 36, "spawns": ["Effect_FTUE_Fire_Large"]},
    {"name": "OldCity_Explosion_Smoke_FountainArea_ArchWay", "x": 90, "y": 10, "z": 38, "spawns": ["Effect_FTUE_Uplit_Smoke"]},
]


def mirror(entry):
    entry["x"] = MIRROR - entry["x"]
    if entry.get("yaw"):
        entry["yaw"] = 360 - entry["yaw"]


def main():
    with open(sys.argv[1], encoding="utf-8-sig") as f:
        world = json.load(f)
    added = {e["name"] for e in ADDED}
    entities = [e for e in world["entities"] if e["name"] not in REMOVED | added
                and not (e["name"] == "FTUE_Rawbone_Fighter" and e["z"] == 50)]
    for entry in world["voxels"] + entities:
        mirror(entry)
    for entity in entities:
        entity.update(CHANGED.get(entity["name"], {}))
        if "cells" in entity:
            entity.pop("bounds", None)
        if entity["name"].startswith("FTUE_Rawbone"):
            entity["spawnParams"] = "FTUE_Single_Rawbone"
    world["entities"] = entities + ADDED
    world["biomeName"] = "NPCfriend"
    world["mapSizeChunks"] = {"x": 10, "y": 5, "z": 10}
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(world, f, separators=(",", ":"))
        f.write("\n")
    print(len(world["entities"]), "entities ->", OUT)


if __name__ == "__main__":
    main()
