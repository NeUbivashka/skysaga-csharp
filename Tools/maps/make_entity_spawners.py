import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "EntitySpawners.txt")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    spawners = {}
    for action in geo["AlwaysActions"]:
        trigger = action.get("TriggerEntitySpawner")
        if not trigger or trigger.get("OnEntityType") != "SpecificEntity":
            continue
        params = trigger["FindEntityParams"]
        if params["SpawnedEntity"].get("IsItemSpec"):
            continue
        name = params["EntitySpawnerName"]
        entity = params["SpawnedEntity"]["EntityName"]
        row = spawners.setdefault(name, {"entity": entity, "triggered": False})
        if row["entity"] != entity:
            raise SystemExit(f"{name} spawns both {row['entity']} and {entity}")
        if trigger["TriggerType"] == "Spawn":
            row["triggered"] = True
    rows = [f"{name} {row['entity']} {'triggered' if row['triggered'] else 'start'}" for name, row in sorted(spawners.items())]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} spawners -> {OUT}")


if __name__ == "__main__":
    main()
