import json
import os

from action_lists import ALPHA, equipped_action_lists, list_entries
from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "ActionListLearn.txt")
CATEGORIES = ("LearnRecipeAction", "LearnEmoteAction", "CreateGuildIslandAction", "CreateHomeIslandAction", "PromoteIslandAction", "CreateBlueprintStudioAction",
              "LearnPlayerSigilAction", "GainJobXPAction")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    table = geo["AlwaysActions"] if ALPHA else geo["Actions"]
    categories = {a["Name"]: a.get("Category") for a in table}
    rows = [
        (list_id, f"{list_id} {categories[name]}")
        for list_id, _, action, actions in equipped_action_lists(geo)
        for name in list_entries(actions, ("AlwaysActions", "ActionAlways"))
        if categories.get(name) in CATEGORIES
    ]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(row for _, row in sorted(rows)) + "\n")
    print(f"{len(rows)} rows -> {OUT}")


if __name__ == "__main__":
    main()
