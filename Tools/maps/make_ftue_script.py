import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "FtueScript.json")

PREFIX = "OldCity"


def always(actions):
    return [entry["ActionAlways"] for entry in actions.get("AlwaysActions", [])]


def delays(*lists):
    return {entry["ActionAlways"]: entry["Delay"] for actions in lists for entry in actions.get("AlwaysActions", []) if entry.get("Delay")}


def blast(action, geo):
    params = action["ContextCollectionParams"]
    entity = [entry["ActionEntity"] for entry in params["Actions"].get("EntityActions", [])]
    voxel = [entry["ActionVoxel"] for entry in params["Actions"].get("VoxelActions", [])]
    dig = next((entry["DigAction"] for entry in geo["VoxelActions"] if voxel and entry["Name"] == voxel[0]), {})
    falloff = params["ApplyFalloff"]
    return {
        "effect": params["AreaOfEffect"],
        "range": action["Range"],
        "duration": action["Duration"],
        "offsetY": params["Transform"].get("OffsetY", 0.0),
        "damageFalloff": falloff in ("Yes", "OnlyToEntities"),
        "digFalloff": falloff in ("Yes", "OnlyToVoxels"),
        "attack": entity[0] if entity else None,
        "dig": dig.get("DiggingStrength", 0),
        "digGround": dig.get("CollideWithGroundVoxels", False),
        "digCovered": not dig.get("IgnoreVoxelsWithEmptyVoxelAbove", False),
    }


def describe(action, loadouts, geo):
    category = action.get("Category", "")
    info = {"category": category}
    if category == "UnlockJobChallengeAction":
        info["challenge"] = action["UnlockJobChallengeAction"]["JobChallenge"]
    elif category == "TriggerEntitySpawner":
        spawner = action["TriggerEntitySpawner"]
        find = spawner.get("FindEntityParams", {})
        info["spawner"] = find.get("EntitySpawnerName", "")
        info["spawn"] = spawner["TriggerType"] == "Spawn"
        info["onSource"] = spawner.get("OnEntityType") == "Source"
        spawned = find.get("SpawnedEntity", {})
        if spawned.get("IsItemSpec"):
            info["item"] = spawned["ItemSpec"]["ItemSpec"]["Resource"]
            info["material"] = next((icon["Materials"]["Primary"]["MaterialOrDefault"]["Material"]
                                     for challenge in geo["JobChallenges"]
                                     for icon in [challenge.get("UISettings", {}).get("IconItemSpecSettings", {}).get("SpecificIconItemSpec")]
                                     if icon and icon["Resource"] == info["item"]), None)
    elif category == "SetCheckpoint":
        info["checkpoint"] = action["SetCheckpoint"]["CheckpointEntityName"]
    elif category == "GiveLoadout":
        info["items"] = loadouts.get(action["GiveLoadout"]["Loadout"], [])
    elif category == "TriggerAnimSequence":
        info["sequence"] = action["TriggerAnimationSequenceAction"]["AnimatedSequence"]
    elif category == "TriggerAreaOfEffect":
        info["blast"] = blast(action["TriggerAreaOfEffect"], geo)
    elif category == "RunMeandrosAction":
        info["client"] = action["RunMeandrosAction"]["Action"]
    elif category == "ConditionalAction":
        branch = action["ConditionalAction"]
        info["condition"] = branch["Condition"]["Condition"]
        info["invert"] = bool(branch["Condition"].get("Invert"))
        info["nested"] = always(branch["ActionsIfTrue"])
        info["otherwise"] = always(branch["ActionsIfFalse"])
    elif category == "Unequip":
        info["slot"] = action["UnequipAction"]["EquipLocation"]
    elif category == "RunActionListOnEntitiesAction":
        run = action["RunActionListOnEntitiesAction"]
        info["entity"] = run.get("EntityName", "")
        info["nested"] = always(run["Actions"])
    return info


def loadout_items(geo):
    lists = {entry["Name"]: entry for entry in geo["InventoryLoadOutLists"]}
    result = {}
    for loadout in geo["InventoryLoadOuts"]:
        if not loadout["Name"].startswith(PREFIX):
            continue
        items = []
        for entry in loadout["Entries"]:
            for item in lists[entry["InventoryLoadOutList"]]["Entries"]:
                spec = item.get("ItemSpec", {})
                if spec.get("Resource"):
                    materials = [spec["Materials"][part].get("MaterialOrDefault", {}).get("Material")
                                 for part in ("Primary", "Secondary", "Tertiary", "Quaternary")]
                    items.append({"resource": spec["Resource"], "materials": [name for name in materials if name],
                                  "slot": next(iter(entry["Slots"]), None)})
        result[loadout["Name"]] = items
    return result


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)

    sequences = [{"name": entry["Name"], "actions": always(entry["OnCompleteActions"])}
                 for entry in sorted(geo["AnimatedSequences"], key=lambda entry: entry["Index"])]
    narratives = [{"name": entry["Name"], "actions": always(entry["CompleteAction"]), "resetsOnWorldLoad": entry["ResetsOnWorldLoad"]}
                  for entry in sorted(geo["Narrative"], key=lambda entry: entry["Index"])]
    lists = [{"name": entry["Name"],
              "narratives": [item["Narrative"] for item in entry["Narratives"]["Narratives"]],
              "completeOnceSeen": [item["Narrative"] for item in entry["Narratives"]["Narratives"] if item["CompleteOnceSeen"]],
              "actions": always(entry["NarrativeListCompleteClientActions"])}
             for entry in sorted(geo["NarrativeLists"], key=lambda entry: entry["Index"])]
    proximity = {entry["Name"]: {"enter": always(entry["OnEntityEnteredProximity"]),
                                 "first": always(entry["OnFirstEntityEnteredProximity"]),
                                 "delays": delays(entry["OnEntityEnteredProximity"], entry["OnFirstEntityEnteredProximity"])}
                 for entry in geo["ProximityComponentData"] if entry["Name"].startswith(PREFIX)}

    table = {entry["Name"]: entry for entry in geo["AlwaysActions"]}
    loadouts = loadout_items(geo)
    pending = [name for entry in sequences + narratives + lists for name in entry["actions"]]
    pending += [name for entry in proximity.values() for name in entry["enter"] + entry["first"]]
    pending += [name for entry in geo["JobChallenges"] if entry["Name"].startswith(("QC_", "FTUE"))
                for name in always(entry["OnCompletedActions"]) + always(entry["OnActivatedActions"])]
    near = {entry["EnterEntityProximityAreaParams"].get("EntityName") for entry in geo["JobChallenges"] if entry["ActionName"] == "EnterEntityProximityArea"}
    ranges = {entry["Name"]: entry["ProximityRange"] for entry in geo["ProximityComponentData"]
              if entry["Name"] in near and entry["EntityInProximityTestType"] == "Distance"}
    actions = {}
    while pending:
        name = pending.pop()
        if name in actions or name not in table:
            continue
        actions[name] = describe(table[name], loadouts, geo)
        pending += actions[name].get("nested", []) + actions[name].get("otherwise", [])

    data = {"sequences": sequences, "narratives": narratives, "lists": lists,
            "proximity": proximity, "ranges": ranges, "actions": actions}
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
    print(f"{len(sequences)} sequences, {len(narratives)} narratives, {len(lists)} lists, "
          f"{len(proximity)} areas, {len(actions)} actions -> {OUT}")


if __name__ == "__main__":
    main()
