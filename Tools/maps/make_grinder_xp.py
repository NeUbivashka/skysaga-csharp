import json
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "GrinderXp.txt")
DIFFICULTIES = ["Easy", "Medium", "Hard"]


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rows = [" ".join(["rank", job["Name"]] + [f"{value['Value']:g}" for value in job["GrinderXPMultipliers"]])
            for job in geo["Jobs"] if job.get("GrinderXPMultipliers")]
    rows += [" ".join(["difficulty", adventure["Name"]] + [f"{adventure['XPDifficultyMultipliers'][name]['Value']:g}" for name in DIFFICULTIES])
             for adventure in geo["Adventures"] if adventure.get("XPDifficultyMultipliers")]
    rows += [f"harvest {resource['Name']} {resource['XPForHarvesting']}" for resource in geo["Resources"] if resource.get("XPForHarvesting")]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} rows -> {OUT}")


if __name__ == "__main__":
    main()
