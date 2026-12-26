import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "FtueScript.json")

PREFIX = "OldCity"


def always(actions):
    return [entry["ActionAlways"] for entry in actions.get("AlwaysActions", [])]


def describe(action, loadouts):
    category = action.get("Category", "")
    info = {"category": category}
    if category == "UnlockJobChallengeAction":
        info["challenge"] = action["UnlockJobChallengeAction"]["JobChallenge"]
    elif category == "TriggerEntitySpawner":
        spawner = action["TriggerEntitySpawner"]
        find = spawner.get("FindEntityParams", {})
        info["spawner"] = find.get("EntitySpawnerName", "")
        info["spawn"] = spawner["TriggerType"] == "Spawn"
        spawned = find.get("SpawnedEntity", {})
        if spawned.get("IsItemSpec"):
            info["item"] = spawned["ItemSpec"]["ItemSpec"]["Resource"]
    elif category == "SetCheckpoint":
        info["checkpoint"] = action["SetCheckpoint"]["CheckpointEntityName"]
    elif category == "GiveLoadout":
        info["items"] = loadouts.get(action["GiveLoadout"]["Loadout"], [])
    elif category == "TriggerAnimSequence":
        info["sequence"] = action["TriggerAnimationSequenceAction"]["AnimatedSequence"]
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
                resource = item.get("ItemSpec", {}).get("Resource")
                if resource:
                    items.append(resource)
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
                                 "first": always(entry["OnFirstEntityEnteredProximity"])}
                 for entry in geo["ProximityComponentData"] if entry["Name"].startswith(PREFIX)}

    table = {entry["Name"]: entry for entry in geo["AlwaysActions"]}
    loadouts = loadout_items(geo)
    pending = [name for entry in sequences + narratives + lists for name in entry["actions"]]
    pending += [name for entry in proximity.values() for name in entry["enter"] + entry["first"]]
    pending += [name for entry in geo["JobChallenges"] if entry["Name"].startswith("QC_") for name in always(entry["OnCompletedActions"])]
    actions = {}
    while pending:
        name = pending.pop()
        if name in actions or name not in table:
            continue
        actions[name] = describe(table[name], loadouts)
        pending += actions[name].get("nested", [])

    data = {"sequences": sequences, "narratives": narratives, "lists": lists,
            "proximity": proximity, "actions": actions}
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, separators=(",", ":"))
    print(f"{len(sequences)} sequences, {len(narratives)} narratives, {len(lists)} lists, "
          f"{len(proximity)} areas, {len(actions)} actions -> {OUT}")


if __name__ == "__main__":
    main()
