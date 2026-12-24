import json
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "ItemEntities.txt")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    specs = {s["MysteryBoxResource"]: s["Name"] for s in geo["MysteryBoxSpecs"]}
    items = sorted(
        (r["Name"], r["EntityBlueprint"], specs.get(r["Name"], "-"))
        for r in geo["Resources"]
        if r.get("IsInventoryItem") and r.get("EntityBlueprint")
    )
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        for name, entity, spec in items:
            f.write(f"{name} {entity} {spec}\n")
    print(f"{len(items)} items -> {OUT}")


if __name__ == "__main__":
    main()
