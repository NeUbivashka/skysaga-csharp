import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "JoinedModels.txt")
RULES = ["NextToNone", "NextTo1", "NextTo2StraightLine", "NextTo2RightAngle", "NextTo3", "NextTo4"]


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rows = []
    for data in geo["DynamicPlaceAgainstSameEntityDatas"]:
        name = data["Name"]
        for rule in RULES:
            r = data["PlacementRules"][rule]
            models = [r["NodeOverride"]]
            if r["AddAboveAndBelowOverrides"]:
                vertical = r["AboveAndBelowOverrides"]
                models += [vertical[key]["NodeOverride"] for key in ("Above", "Below", "AboveAndBelow")]
            if models[0]:
                rows.append(" ".join([name, rule, *models]))
        if data["AddSlopeOverride"]:
            rows.append(f"{name} Slope {data['SlopeOverride']}")
        for step in data.get("NodeVariationOverrides", []):
            rows.append(f"{name} {step['StepType']} {step['OriginalNode']} {step['OverrideNode']} {step['Step']}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} joined model rules -> {OUT}")


if __name__ == "__main__":
    main()
