import json
import os

from targets import GAME, GEODATA
OUT = os.path.join(GAME, "Data", "GameModes.txt")


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    rows = []
    for mode in geo["GameModeProperties"]:
        settings = mode["GameplaySettings"]
        spectate = settings["SpectateDelay"] if settings["SpectateWhileWaitingToRespawn"] else "-"
        rows.append(f"{mode['Name']} {int(settings['PlayersCanDamagePlayers'])} {settings['RespawnDelay']} {spectate}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} game modes -> {OUT}")


if __name__ == "__main__":
    main()
