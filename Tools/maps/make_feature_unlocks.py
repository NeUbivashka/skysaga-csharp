import json
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "FeatureUnlocks.txt")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        features = json.load(f)["GlobalConstantsLockableFeatures"][0]["LockableFeatureConfigurations"]
    rows = []
    for name, entry in sorted(features.items()):
        condition = entry["UnlockCondition"]
        rows.append(f"{name} {condition['Condition'] or '-'} {int(condition['Invert'])}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} features -> {OUT}")


if __name__ == "__main__":
    main()
