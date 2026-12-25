import json
import os

from action_lists import ALPHA, equipped_action_lists, list_entries
from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "ActionListLaunches.txt")


def launching_items(geo):
    abilities = {a["Name"]: a for a in geo["Abilities"]}
    sets = {s["Name"]: s for s in geo["AbilitiesSets"]}
    items = {}
    for resource in geo["Resources"]:
        tagged = sets.get(resource.get("AbilitiesSets") or "", {}).get("TaggedAbilities", [])
        actions = {a["Action"] for t in tagged for a in abilities.get(t["Abilities"], {}).get("Actions", [])}
        for action in actions | {resource.get("EquippedAction") or ""}:
            items.setdefault(action, []).append(resource["Name"])
    return items


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    table = geo["AlwaysActions"] if ALPHA else geo["Actions"]
    launches = {a["Name"]: a.get("LaunchProjectileAction") or a["LaunchMysteryCraftingProjectileAction"] for a in table
                if a.get("LaunchProjectileAction") or a.get("LaunchMysteryCraftingProjectileAction")}
    items = launching_items(geo)
    rows = []
    for list_id, _, action, actions in equipped_action_lists(geo):
        for name in list_entries(actions, ("AlwaysActions", "ActionAlways")):
            launch = launches.get(name)
            if launch is None:
                continue
            consumes = 1 if launch.get("ConsumesResource") else 0
            rows.append((list_id, f"{list_id} {action['Name']} {launch.get('Resource') or '-'} {consumes} {','.join(items.get(action['Name'], [])) or '-'}"))
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(row for _, row in sorted(rows, key=lambda r: r[0])) + "\n")
    print(f"{len(rows)} rows -> {OUT}")


if __name__ == "__main__":
    main()
