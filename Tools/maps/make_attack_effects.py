import json
import os

from make_action_list_attacks import knockback
from targets import GAME, GEODATA

OUT = os.path.join(GAME, "Data", "AttackEffects.txt")


def entity_actions(node):
    if isinstance(node, dict):
        if isinstance(node.get("ActionEntity"), str):
            yield node["ActionEntity"]
        for value in node.values():
            yield from entity_actions(value)
    elif isinstance(node, list):
        for value in node:
            yield from entity_actions(value)


def rule(entry):
    condition = entry.get("Condition") or {}
    name = condition.get("Condition") or "-"
    tags = ",".join(tag["Value"] for tag in entry["ActionTags"]["Values"])
    return f"{tags}:{entry['CancelCriteria']}:{'!' if condition.get('Invert') and name != '-' else ''}{name}"


def main():
    with open(GEODATA, encoding="utf-8-sig") as f:
        geo = json.load(f)
    attacks = {a["Name"]: a["AttackAction"] for a in geo["EntityActions"] if a.get("AttackAction")}
    properties = {p["Name"]: p for p in geo["PhysicalProperties"]}
    combat = geo["GlobalConstants"][0]["Combat"]
    recovery = combat["AttackedRecoveryPerk"]
    minimum = combat["MinBlockKnockback"]
    rows = [f"attackedrecovery {recovery['Perk']} {recovery['Duration']['DurationInSeconds']:g}",
            f"minblockknockback {minimum['KnockbackDistance']:g} {minimum['KnockbackStrength']:g}"]
    for name, attack in attacks.items():
        rules = " ".join(rule(entry) for entry in attack.get("AttackCancelling", [])) or "-"
        rows.append(f"attack {name} {int(attack.get('HitDodgingEntities', False))} {int(attack.get('AppliesKnockbackRecoveryPerk', False))} {rules}")
    for action in geo["EquippedActions"]:
        stats = properties.get(action.get("PhysicalProperties"))
        miss = ((stats or {}).get("Stat") or {}).get("UseTimeMiss", {}).get("Value", 0.0)
        perk = action.get("VulnerableStagePerk") if action.get("HasVulnerableStage") else None
        name = next((a for a in entity_actions(action) if a in attacks), None)
        push = knockback(attacks[name], stats) if name else "0 0 0 0"
        rows.append(f"equipped {action['Name']} {name or '-'} {push} {miss:g} {perk or '-'}")
    for touch in geo["VoxelTouchActionDatas"]:
        for action in touch["Actions"]:
            for entry in action["TouchingEntityActions"].get("EntityActions", []):
                if entry["ActionEntity"] in attacks:
                    push = knockback(attacks[entry["ActionEntity"]], properties[action["TouchingEntityActionPhysicalProperties"]])
                    rows.append(f"equipped {touch['Name']} {entry['ActionEntity']} {push} 0 -")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(f"{len(rows)} rows -> {OUT}")


if __name__ == "__main__":
    main()
