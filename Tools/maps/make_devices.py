import json
import os

from targets import BUNDLE, GAME, GEODATA
OUT = os.path.join(GAME, "Data", "Devices.txt")
LOOT_OUT = os.path.join(GAME, "Data", "DeviceLoot.txt")
MOUNTS_OUT = os.path.join(GAME, "Data", "DeviceMounts.txt")
WALL_BACK_Z = (-0.6, 0.05)
HAZARDOUS_VOXEL = 130
WORLD_ONLY = {"Mushroom_Cave_A", "Mushroom_Cave_B", "Door_Stone_Double_5x8_Checkpoint", "Spawner_PortalRift", "Spawner_PortalRift_Rawbones", "Chest_EndGame"}
NATURE = ("Bush_Desert_", "Crop_", "Grass_Clump_", "Mushroom_Field_", "Shrub_")


def collapse_thin_axes(occupancy, size):
    for axis in "XZ":
        if len({o[axis] for o in occupancy}) == 2 and size.get(axis, 2) < 1:
            occupancy = [dict(o, **{axis: 0}) for o in occupancy]
    unique = {(o["X"], o["Y"], o["Z"]): o for o in occupancy}
    return list(unique.values())


def mount(occupancy, bounds):
    on_wall = all(o["Z"] == -1 for o in occupancy) and WALL_BACK_Z[0] <= bounds["Min"]["Z"] and bounds["Max"]["Z"] <= WALL_BACK_Z[1]
    bottom, top = round(bounds['Min']['Y']), round(bounds['Max']['Y'])
    if bottom == top == 0:
        top = 1
    elif bottom == top:
        bottom = top - 1
    return f"{'wall' if on_wall else 'free'} {bottom} {top}"


def trap_cells(entity):
    voxels = entity["parameters"].get("voxels", {}).get("value") or []
    return [dict(zip("XYZ", position)) for position, voxel_type in voxels if voxel_type == HAZARDOUS_VOXEL]


def entity_creating_items(geo):
    categories = {v["Name"]: v["Category"] for v in geo["VoxelActions"]}
    actions = {a["Name"]: a for a in geo["EquippedActions"]}
    abilities = {a["Name"]: a for a in geo["Abilities"]}
    sets = {s["Name"]: s for s in geo["AbilitiesSets"]}

    def creates(name):
        action = actions.get(name, {})
        voxel_actions = action.get("OnActiveWindowEntered", {}).get("VoxelActions", [])
        return any(categories.get(v["ActionVoxel"]) == "CreateEntityAction" for v in voxel_actions)

    items = set()
    for resource in geo["Resources"]:
        tagged = sets.get(resource.get("AbilitiesSets") or "", {}).get("TaggedAbilities", [])
        names = [a["Action"] for t in tagged for a in abilities.get(t["Abilities"], {}).get("Actions", [])]
        if any(creates(n) for n in names) or creates(resource.get("EquippedAction", "")):
            items.add(resource["Name"])
    return items


def main():
    with open(GEODATA, encoding="utf-8") as f:
        geo = json.load(f)
    placeable = entity_creating_items(geo)
    with open(os.path.join(BUNDLE, "Entities.json"), encoding="utf-8") as f:
        entities = {e["Name"]: e for e in json.load(f)["Entities"]}
    entity_infos = {e["Name"].lower(): e for e in geo["ExportedEntityInfos"]}
    mesh_infos = {m["Name"].lower(): m for m in geo["ExportedMeshInfos"]}
    rows = []
    loot = []
    mounts = {}
    for resource in geo["Resources"]:
        if (not str(resource.get("EquippedAction", "")).startswith("Create_") and resource["Name"] not in placeable
                and resource["Name"] not in WORLD_ONLY and not resource["Name"].startswith(NATURE)):
            continue
        entity = resource["Name"]
        if entity not in entities:
            continue
        mesh = (entity_infos.get(entity.lower(), {}).get("Mesh") or "").lower()
        occupancy = mesh_infos.get(mesh, {}).get("VoxelOccupancy") or [{"X": 0, "Y": 0, "Z": 0}]
        occupancy = collapse_thin_axes(occupancy, mesh_infos.get(mesh, {}).get("Size", {}))
        occupancy = trap_cells(entities[entity]) or occupancy
        xs, ys, zs = ([o[axis] for o in occupancy] for axis in "XYZ")
        bounds = mesh_infos.get(mesh, {}).get("Bounds")
        if bounds:
            mounts[entity] = f"{entity} {'free 0 1' if trap_cells(entities[entity]) else mount(occupancy, bounds)}"
        cells = ";".join(f"{o['X']},{o['Y']},{o['Z']}" for o in occupancy)
        rows.append(f"{resource['Name']} {entity} {min(xs)} {max(xs)} {min(ys)} {min(zs)} {max(zs)} {cells}")
        tables = entities[entity]["parameters"].get("loottables", {}).get("value")
        if tables:
            loot.append(f"{resource['Name']} {','.join(tables)}")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(sorted(rows)) + "\n")
    with open(LOOT_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(sorted(loot)) + "\n")
    with open(MOUNTS_OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(sorted(mounts.values())) + "\n")
    print(f"{len(rows)} devices -> {OUT}, {len(loot)} with loot -> {LOOT_OUT}")


if __name__ == "__main__":
    main()
