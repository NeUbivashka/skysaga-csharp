import json
import os

from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "RewardMails.json")


def mail(m):
    override = (m.get("OverrideSettings") or {}) if m.get("AllowOverride") else {}
    condition = override.get("Condition") or {}
    return {
        "Name": m["Name"],
        "Subject": m["Subject"],
        "Message": m["Message"],
        "Sender": m["Sender"],
        "LootTable": m["LootTable"],
        "Type": m["Type"],
        "AutoOpen": bool(m.get("AutoOpen")),
        "AutoDelete": bool(m.get("AutoDelete")),
        "ForcePlayerToBoost": bool(m.get("ForcePlayerToBoost")),
        "BoostCost": m.get("HardCurrencyBoostCost", 0),
        "OverrideCondition": condition.get("Condition", ""),
        "OverrideInvert": bool(condition.get("Invert")),
        "OverrideMail": override.get("RewardMail", ""),
    }


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    mails = [mail(m) for m in geo["RewardMail"]]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(mails, f, indent=1)
        f.write("\n")
    print(f"{len(mails)} reward mails -> {OUT}")


if __name__ == "__main__":
    main()
