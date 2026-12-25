#!/usr/bin/env python3
"""Extract text, maps, portraits, backgrounds, fonts and unit tables.

Usage: extract.py FILES_DIR OUT_DIR
FILES_DIR is the output of `disc.py extract` for track 1.
"""
import csv
import multiprocessing
import os
import struct
import sys

import numpy as np
from PIL import Image

import lgdata as lg
from lgcomp import decompress


def save(path, pixels):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    Image.fromarray(pixels).save(path)


def rows(path, header, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f)
        w.writerow(header)
        w.writerows(data)


def scenarios(root, n):
    game = lg.Game(root, n)
    for i, e in enumerate(lg.archive(game.file("SCEN.DAT"))):
        if len(e) > 4096:
            yield i + 1, lg.Scenario(e)


COMMON = ["system", "names", "items", "sound_test_and_classes", "phrases"]
SPECIFIC = {5: "dialogue", 6: "objectives", 7: "briefing"}


def text(args):
    root, out, n = args
    common, body = [], []
    for num, sc in scenarios(root, n):
        if n == 2 and num > 98:
            continue
        b = sc.text()
        if not common:
            for k, label in enumerate(COMMON):
                common += [(label, i, lg.decode_text(s, b[4], b[1])) for i, s in enumerate(b[k])]
            common += [("scenario_titles", i, lg.decode_text(s, b[4], b[1])) for i, s in enumerate(b[8])]
        for k, label in SPECIFIC.items():
            body += [(num, label, i, lg.decode_text(s, b[4], b[1])) for i, s in enumerate(b[k]) if s]
    rows(f"{out}/text/lang{n}_common.csv", ["block", "index", "text"], common)
    rows(f"{out}/text/lang{n}_scenarios.csv", ["scenario", "block", "index", "text"], body)
    return f"lang{n} text: {len(common)} common, {len(body)} scenario strings"


def maps(args):
    root, out, n = args
    game = lg.Game(root, n)
    ids = game.exe_bytes(lg.MAP_ID_TABLE[n], 107)
    groups, tiles, map_id = [], {}, {}
    for num, sc in scenarios(root, n):
        for g, (attr, meta, layout, tile) in enumerate(sc.maps()):
            groups.append((num, g, attr, meta, layout))
            if tile:
                tiles.setdefault((attr, meta), tile)
            if g == 0 and num <= lg.SCENARIOS[n]:
                map_id.setdefault(layout, ids[num - 1])
    seen, table = {}, []
    for num, g, attr, meta, layout in groups:
        tile, mid = tiles.get((attr, meta)), map_id.get(layout)
        if layout not in seen:
            seen[layout] = f"map{len(seen) + 1:02d}.png"
            guess = mid or ids[num - 1]
            if tile:
                save(f"{out}/maps/lang{n}/{seen[layout]}",
                     lg.render_map(meta, layout, tile, lg.map_palettes(game, guess)))
        table.append((num, g, seen[layout], layout[0], layout[1], mid or "", "yes" if tile else "no"))
    rows(f"{out}/maps/lang{n}_maps.csv",
         ["scenario", "map group", "image", "width", "height", "map id", "tiles found"], table)
    return f"lang{n} maps: {len(seen)} distinct, {sum(t[6] == 'no' for t in table)} without tiles"


def faces_of(args):
    root, n, k = args
    entry = lg.archive(lg.Game(root, n).file("FACE.DAT"))[k]
    out = []
    for q in sorted(set(lg.nested_offsets(entry) or ())):
        try:
            z = decompress(entry, q)[0]
        except (ValueError, IndexError):
            continue
        if lg.portrait(z) is not None:
            out.append(z)
    return k // 2 + 1, out


def pictures(args):
    root, out, _ = args
    done = 0
    for i, x in enumerate(lg.archive(lg.Game(root, 1).file("BG.DAT"))):
        im = lg.background(x)
        if im is not None:
            save(f"{out}/backgrounds/{i:02d}.png", im)
            done += 1
    for n, first in ((1, 177), (2, 204)):
        game = lg.Game(root, n)
        gfx, cells = lg.archive(game.file("IMG.DAT")), lg.archive(game.file("MAP.DAT"))
        for i in range(23):
            save(f"{out}/battle_terrain/lang{n}/{i:02d}.png",
                 lg.battle_terrain(decompress(gfx[first + i])[0], decompress(cells[9 + i])[0]))
    return f"backgrounds: {done}, battle terrain: 23 per game"


def font(args):
    root, out, _ = args
    for i, x in enumerate(lg.archive(lg.Game(root, 1).file("FONT.DAT"))):
        if i == 0 or len(x) < 32:
            continue
        a = np.frombuffer(x[:len(x) // 32 * 32], np.uint8).reshape(-1, 2)
        g = np.unpackbits(a.reshape(-1)).reshape(-1, 16, 16)
        g = np.concatenate([g, np.zeros((-len(g) % 47, 16, 16), np.uint8)])
        sheet = g.reshape(-1, 47, 16, 16).transpose(0, 2, 1, 3).reshape(-1, 47 * 16)
        save(f"{out}/font/block{i}.png", sheet * 255)
    return "font sheets written"


def units(args):
    root, out, n = args
    game = lg.Game(root, n)
    it = scenarios(root, n)
    first = next(it)[1].text()
    label = [lg.decode_text(s, first[4], first[1]) for s in first[3]]
    names = [lg.decode_text(s) for s in first[1]]

    def cls(c):
        k = lg.CLASS_NAME_BASE + c
        return label[k] if c and k < len(label) else ""

    rows(f"{out}/units/lang{n}_classes.csv", ["class", "name"] + [f"b{i:02d}" for i in range(28)],
         [(i, cls(i), *r) for i, r in enumerate(lg.classes(game))])
    table = []
    for num, sc in scenarios(root, n):
        if num > lg.SCENARIOS[n]:
            continue
        for i, r in enumerate(lg.placements(sc.unpack(1))):
            table.append((num, i, r.hex(" ")))
    rows(f"{out}/units/lang{n}_placements.csv", ["scenario", "unit", "record (44 bytes)"], table)
    return f"lang{n} units: 255 classes, {len(table)} placements, {len(names)} names"


EFFECTS = ["AT", "DF", "MV", "command range", "A", "D", "spell range", "spell damage", "spell resistance", "summon"]


def rules(args):
    """Tables that only the executables hold (see docs/FORMATS.md)."""
    root, out, n = args
    game = lg.Game(root, n)
    text = next(scenarios(root, n))[1].text()
    decode = lambda s: lg.decode_text(s, text[4], text[1])
    system, items, label = [decode(s) for s in text[0]], [decode(s) for s in text[2]], [decode(s) for s in text[3]]
    names = [lg.decode_text(s) for s in text[1]]
    cls = lambda c: label[lg.CLASS_NAME_BASE + c] if c != 0xFF else ""
    u16 = lambda p: int.from_bytes(game.exe_bytes(p, 2), "big")
    table = lambda name, header, data: rows(f"{out}/rules/lang{n}_{name}.csv", header, data)
    terrain = label[lg.TERRAIN_NAME_BASE:lg.TERRAIN_NAME_BASE + 28]
    cost, defence = lg.terrain_tables(game)
    table("move_cost", ["troop type"] + terrain, [(i, *r[:28]) for i, r in enumerate(cost)])
    table("terrain_defence", ["troop type"] + terrain, [(i, *r[:28]) for i, r in enumerate(defence)])
    table("spells", ["spell", "name", "range", "area or target kind", "MP", "on enemies", "learned at level"],
          [(i, system[lg.SPELL_NAME_BASE + i], *r) for i, r in enumerate(lg.spells(game))])
    tree = [(k, lg.unit_name(game, names, k), *map(cls, r)) for k, choices in lg.class_changes(game).items() for r in choices]
    table("class_changes", ["unit", "name", "from", "choice 1", "choice 2"], tree)
    fit = lambda k: "" if k > 35 else f"{u16(lg.ITEM_TROOPS[n] + 2 * k):04X}"
    effects = lambda k: [f"{EFFECTS[a]} {b - (b >> 15 << 16)}" for i in range(4)
                         for a, b in [(u16(lg.ITEM_EFFECT[n] + 16 * (k - 1) + 4 * i), u16(lg.ITEM_EFFECT[n] + 16 * (k - 1) + 4 * i + 2))]
                         if b and a < len(EFFECTS)]
    table("items", ["item", "name", "price", "troop types (bits)", "effects"],
          [(k, items[k - 1], 10 * u16(lg.ITEM_PRICE[n] + 2 * k), fit(k), ", ".join(effects(k))) for k in range(1, 36)])
    stock = []
    for k in range(1, (lg.SCENARIOS[n] if n == 1 else 92) + 1):
        p = int.from_bytes(game.exe_bytes(lg.SHOP[n] + 4 * k, 4), "big")
        while lg.EXE_BASE <= p < lg.EXE_BASE + len(game.exe) and (x := game.exe_bytes(p, 1)[0]):
            stock.append((k, x, items[x - 1]))
            p += 1
    table("shops", ["scenario", "item", "name"], stock)
    heroes = []
    for k in range(1, lg.HEROES[n] + 1):
        r, extra = game.exe_bytes(lg.HERO_START[n] + 20 * (k - 1), 20), game.exe_bytes(lg.HERO_BONUS[n] + 4 * (k - 1), 3)
        heroes.append((k, lg.unit_name(game, names, k), cls(r[0] << 8 | r[1]), *r[2:7], r[8:12].hex(), r[14], r[15],
                       cls(r[16] << 8 | r[17]), *struct.unpack("3b", extra)))
    table("heroes", ["unit", "name", "class", "MP", "level", "experience", "AT", "DF", "spells (bits)", "portrait", "mercenaries",
                     "first mercenary", "A bonus", "D bonus", "MV bonus"], heroes)
    table("summons", ["summon", "name", "class", "MP"],
          [(i, cls(c), c, game.exe_bytes(lg.SUMMONS[n] + 4 * i + 2, 1)[0]) for i in range(10)
           if (c := u16(lg.SUMMONS[n] + 4 * i)) and lg.CLASS_NAME_BASE + c < len(label)])
    pairs = [struct.iter_unpack("BB", game.exe_bytes(lg.AFFINITY[n] + 36 * i, 36)) for i in range(18)]
    table("affinity", ["troop type"] + [f"against {i} (AT/DF %)" for i in range(18)],
          [(i, *(f"{a}/{d}" for a, d in r)) for i, r in enumerate(pairs)])
    return f"lang{n} rules: {len(cost)} troop types, {len(terrain)} terrains, {len(tree)} class changes, {len(heroes)} heroes"


def call(job):
    fn, args = job
    return fn(args)


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    root, out = sys.argv[1:]
    jobs = [(maps, (root, out, 2)), (maps, (root, out, 1)), (text, (root, out, 2)), (text, (root, out, 1)),
            (units, (root, out, 2)), (units, (root, out, 1)), (rules, (root, out, 2)), (rules, (root, out, 1)), (pictures, (root, out, 0)), (font, (root, out, 0))]
    with multiprocessing.Pool() as pool:
        for line in pool.imap_unordered(call, jobs):
            print(line)
        for n in (1, 2):
            count = len(lg.archive(lg.Game(root, n).file("FACE.DAT")))
            seen = {}
            for sc, found in pool.imap(faces_of, [(root, n, k) for k in range(0, count - 1, 2)], 4):
                for z in found:
                    if z not in seen:
                        seen[z] = f"{len(seen) + 1:03d}_scenario{sc:03d}.png"
                        save(f"{out}/portraits/lang{n}/{seen[z]}", lg.portrait(z))
            print(f"lang{n} portraits: {len(seen)} distinct")


if __name__ == "__main__":
    main()
