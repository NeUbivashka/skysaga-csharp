import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "AutoEquip.txt")
KINDS = {"AutoEquipOnFirstCollect": "Collect", "AutoEquipOnCraft": "Craft"}


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rows = [f"{r['Name']} {kind}" for field, kind in KINDS.items() for r in geo["Resources"] if r.get(field)]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} items -> {OUT}")


if __name__ == "__main__":
    main()
