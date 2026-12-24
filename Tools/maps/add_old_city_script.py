import json
import os
import sys

from targets import GAME

OUT = os.path.join(GAME, "Data", "FtueOldCityStargazer.json")
REMOVED = {"Airship", "Airship_FTUE", "OldCity_Trigger_Jump"}
CHANGED = {
    "OldCity_GladiatorSpawner_1": {"z": 147},
    "LogicNetwork_Input_PressurePad_Large": {"bounds": [1, 2, 1]},
    "OldCity_PuzzleStonePile": {"bounds": [3, 3, 3]},
    "OldCity_PuzzleBridge": {"x": 128, "bounds": [7, 2, 4]},
}
ADDED = [
    {"name": "Hub_Beam_OldCity", "x": 96, "y": 10, "z": 84},
    {"name": "OldCity_Trigger_Jump", "x": 97, "y": 13, "z": 137, "bounds": [7, 3, 5]},
    {"name": "OldCity_Trigger_ShieldBeam_Fall", "x": 96, "y": 13, "z": 112, "bounds": [9, 5, 2]},
    {"name": "OldCity_Trigger_InFrontOfBeam", "x": 96, "y": 10, "z": 94, "bounds": [9, 5, 3]},
    {"name": "PickupEntitySpawner", "x": 94, "y": 10, "z": 91},
    {"name": "OldCity_Trigger_EnterStorageRoom", "x": 93, "y": 10, "z": 87, "bounds": [2, 4, 3]},
    {"name": "Trigger_Generic", "x": 87, "y": 10, "z": 87, "proximity": "OldCity_Trigger_EnterRoom", "bounds": [2, 4, 5]},
    {"name": "Trigger_Generic", "x": 84, "y": 13, "z": 65, "proximity": "OldCity_Trigger_ExitRoom", "bounds": [9, 7, 2]},
    {"name": "OldCity_Fountain_Checkpoint", "x": 92, "y": 9, "z": 64},
    {"name": "OldCity_Trigger_CourtYard", "x": 96, "y": 9, "z": 58, "bounds": [12, 5, 3]},
    {"name": "OldCity_LeftWing_Checkpoint", "x": 86, "y": 9, "z": 50},
    {"name": "OldCity_RightWing_Checkpoint", "x": 106, "y": 9, "z": 50},
    {"name": "OldCity_Trigger_CrossBridge", "x": 137, "y": 9, "z": 50, "bounds": [2, 5, 6]},
]


def main():
    with open(sys.argv[1], encoding="utf-8-sig") as f:
        world = json.load(f)
    entities = [e for e in world["entities"] if e["name"] not in REMOVED]
    for entity in entities:
        entity.update(CHANGED.get(entity["name"], {}))
    world["entities"] = entities + ADDED
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(world, f, separators=(",", ":"))
        f.write("\n")
    print(len(world["entities"]), "entities ->", OUT)


if __name__ == "__main__":
    main()
