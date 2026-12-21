#!/usr/bin/env python3
"""Assign or clear fishing profiles on existing water in a saved format-7 grid.

Reads the canonical SS14 map layout without reserializing the whole map. The input
JSON maps named water prototype IDs to integer grid cells, e.g.
{"ArcaneLoneStarCoveFishingWater": [[7,12]], "ArcaneFishingZoneWater": [[15,3]]}.
Use coordinates from the mapping grid, not world coordinates. Script writes only
after validating the entire request; inspect the diff before committing.
"""

import argparse
import json
import re
from collections import defaultdict
from pathlib import Path


PLAIN = "ArcaneFishingZoneWater"
PROFILES = {"ArcaneLoneStarCoveFishingWater", "ArcaneLoneStarDamFishingWater"}
WATER = PROFILES | {PLAIN}
LEGACY_TEXAS = {"ArcaneLoneStarCoveFishingZone", "ArcaneLoneStarDamFishingZone"}


def apply_profiles(raw, directives, migrate_texas=False):
    if not raw.startswith("meta:\n  format: 7\n  category: Grid\n"):
        raise ValueError("expected an engine-saved format-7 Grid")
    if not isinstance(directives, dict) or not directives or not directives.keys() <= WATER:
        raise ValueError("provide named Texas water profiles or plain designated water for clearing")

    cells = {}
    for profile, coordinates in directives.items():
        for pair in coordinates:
            if len(pair) != 2 or any(type(coord) is not int for coord in pair):
                raise ValueError("each cell needs two integers")
            if tuple(pair) in cells:
                raise ValueError(f"duplicate edit: {pair}")
            cells[tuple(pair)] = profile

    header, entities = raw.split("\nentities:\n", 1)
    grid = re.search(r"^grids:\n- (\d+)\norphans:", header, re.M)
    if grid is None:
        raise ValueError("expected exactly one grid")
    grid_id = int(grid.group(1))
    groups = re.findall(r"^- proto: ([^\n]+)\n  entities:\n([\s\S]*?)(?=^- proto: |\Z)", entities, re.M)
    if not groups or "".join(f"- proto: {key}\n  entities:\n{body}" for key, body in groups) != entities:
        raise ValueError("unrecognized entities layout")

    prepared = {}
    water = defaultdict(list)
    removed = 0
    for prototype, body in groups:
        if migrate_texas and prototype in LEGACY_TEXAS:
            removed += len(re.findall(r"^  - uid: ", body, re.M))
            continue
        if prototype not in WATER:
            prepared[prototype] = body
            continue

        for entry in re.split(r"(?=^  - uid: )", body, flags=re.M)[1:]:
            transform = re.fullmatch(
                r"  - uid: \d+\n    components:\n    - type: Transform\n"
                r"      parent: (\d+)\n      pos: (-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)\n", entry)
            if transform is None:
                raise ValueError("only simple, anchored, grid-aligned water can be edited")
            parent, x, y = transform.groups()
            cell = (int(float(x) - .5), int(float(y) - .5))
            if int(parent) != grid_id or (float(x), float(y)) != (cell[0] + .5, cell[1] + .5):
                raise ValueError(f"invalid water position: {entry.strip()}")
            water[cell].append((prototype, entry))

    for cell in cells:
        if len(water.get(cell, ())) != 1:
            raise ValueError(f"cell {cell} is dry or has duplicate designated water")
    if not water:
        raise ValueError("no editable water in this grid")

    assigned = defaultdict(list)
    for cell, entries in water.items():
        for previous, entry in entries:
            assigned[cells.get(cell, previous)].append(entry)

    grid_group = prepared['""']
    if "    - type: FishingWaterProfileGrid\n" not in grid_group:
        if not migrate_texas or set(cells) != water.keys() or removed != 2:
            raise ValueError("migrate the grid's rectangles explicitly before applying profiles")
        grid_entry = f"  - uid: {grid_id}\n    components:\n"
        if grid_group.count(grid_entry) != 1:
            raise ValueError("cannot locate the grid entity")
        prepared['""'] = grid_group.replace(grid_entry, grid_entry + "    - type: FishingWaterProfileGrid\n", 1)
        header = re.sub(r"(?m)^(  entityCount: )(\d+)$",
                        lambda match: match[1] + str(int(match[2]) - removed), header)
    elif removed:
        raise ValueError("migrated grids must not still contain legacy Texas rectangles")

    ordered = [('""', prepared.pop('""'))]
    ordered.extend((key, "".join(entries)) for key, entries in assigned.items())
    ordered.extend(prepared.items())
    return header + "\nentities:\n" + "".join(f"- proto: {key}\n  entities:\n{body}" for key, body in ordered)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("grid", type=Path)
    parser.add_argument("mask", type=Path)
    parser.add_argument("--migrate-texas", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    try:
        rewritten = apply_profiles(args.grid.read_text(), json.loads(args.mask.read_text()), args.migrate_texas)
        args.grid.write_text(rewritten)
    except (OSError, ValueError, TypeError, KeyError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
