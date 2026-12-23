#!/usr/bin/env python3
"""Convert the disc's files for the PC version.

Usage: pcdata.py FILES_DIR OUT_DIR [STAGE_DIR]
FILES_DIR is the output of `disc.py extract`. STAGE_DIR holds the remastered stage of
scenario 1 (scene.json, ground.png, cut.png, tree.png) and is copied as it is.
"""
import json
import os
import shutil
import struct
import sys

import numpy as np
from PIL import Image

import lgdata as lg
from lgcomp import decompress

SPRITE_PALETTES = 0x060706FC        # colour memory banks 7, 8 and 9, 16 colours each
HERO_SPRITES = 0x060719D8           # per unit 0 to 21: pointer to (class, picture) pairs
CLASS_SPRITES = 0x06071A30          # per class: bank << 8 | picture
HERO_START = 0x06071C30             # 20 bytes for each of the units 1 to 19
HERO_BONUS = 0x06070F90             # A, D, MV, 0 for each of the units 1 to 19
WARM_HEROES = {3, 10, 13, 14, 15, 16, 20}   # these use bank 8
PLAYER, ABSENT = 1, 0x80

NAMES = {"エルウィン": "엘윈", "ヘイン": "헤인", "リアナ": "리아나", "村人": "마을 사람", "バルドー": "발드",
         "帝国軍指揮官": "제국군 지휘관", "レオン": "레온", "レアード": "레아드"}
CLASSES = {"ファイター": "파이터", "ウォーロック": "워록", "クレリック": "클레릭", "シスター": "시스터", "シビリアン": "주민",
           "ソルジャー": "솔저", "ナイトマスター": "나이트 마스터", "ハイランダー": "하이랜더", "ランサー": "랜서"}
TERRAINS = ["평지", "황무지", "길", "숲", "비탈", "산", "물", "성", "바닥", "벽", "실내", "신전", "옥좌", "다리", "흔들다리",
            "하늘", "동굴", "용암", "묘지", "배 위", "강", "지붕", "뱃전", "모래", "거리", "이차원", "폐허", "높은 벽", "맵 밖"]


def korean_class(name):
    for jp in sorted(CLASSES, key=len, reverse=True):
        if name.startswith(jp):
            return CLASSES[jp]
    return name


class Converter:
    def __init__(self, files, out):
        self.game = lg.Game(files, 2)
        self.out = out
        self.classes = lg.classes(self.game)
        self.scenarios = lg.archive(self.game.file("SCEN.DAT"))
        self.pictures = lg.archive(self.game.file("IMG.DAT"))
        self.sprites = set()
        os.makedirs(f"{out}/sprites", exist_ok=True)

    def u16(self, address):
        return struct.unpack(">H", self.game.exe_bytes(address, 2))[0]

    def picture(self, unit, cls):
        """(entry of IMG.DAT, palette) as the game picks it at 0x0601C154; unit 0 is a soldier."""
        n = unit - 200 if unit > 200 else unit
        if 0 < n <= 21:
            p = struct.unpack(">I", self.game.exe_bytes(HERO_SPRITES + 4 * n, 4))[0]
            while (c := self.u16(p)) != 0xFFFF:
                if c == cls:
                    return 30 + self.u16(p + 2), int(n in WARM_HEROES)
                p += 4
        v = self.u16(CLASS_SPRITES + 2 * cls)
        return 30 + (v & 0xFF), (v >> 8) - 7

    def sprite(self, entry, palette):
        """Save the six 24x24 frames side by side (side, front, back, two steps each)."""
        name = f"{entry:03d}_{palette}"
        if name not in self.sprites:
            self.sprites.add(name)
            dots = lg.nibbles(decompress(self.pictures[entry])[0][4:])[:6 * 576].reshape(6, 24, 24)
            pal = lg.rgb555(self.game.exe_bytes(SPRITE_PALETTES + 32 * palette, 32))
            strip = np.concatenate(list(dots), axis=1)
            Image.fromarray(np.dstack([pal[strip], (strip > 0) * 255]).astype(np.uint8)).save(
                f"{self.out}/sprites/{name}.png")
        return name

    def member(self, unit, cls, label, x, y, hp=10):
        c = self.classes[cls]
        return {"class": cls, "className": korean_class(label[lg.CLASS_NAME_BASE + cls]), "troopType": c[2],
                "move": c[6], "at": c[4], "df": c[5], "hp": hp, "x": x, "y": y,
                "sprite": self.sprite(*self.picture(unit, cls))}

    def unit(self, number, name, cls, side, level, at, df, mp, x, y, troops, label):
        c = self.classes[cls]
        bonus = self.game.exe_bytes(HERO_BONUS + 4 * (number - 1), 3) if number <= 19 else (0, 0, 0)
        leader = self.member(number, cls, label, x, y)
        leader.update(at=at, df=df, move=c[6] + bonus[2])
        return {"id": number, "name": NAMES.get(name, name), "side": side, "level": level, "mp": mp,
                "command": c[7], "aBonus": c[8] + bonus[0], "dBonus": c[9] + bonus[1],
                "members": [leader] + [self.member(0, t, label, -1, -1) for t in troops]}

    def heroes(self, section, label, names):
        """The player's units: numbers and cells are the first two lists of the unit section."""
        who, where = struct.unpack_from("<HH", section, 2)
        for i in range(section[who]):
            n = section[who + 1 + i]
            x, y = section[where + 1 + 2 * i:where + 3 + 2 * i]
            r = self.game.exe_bytes(HERO_START + 20 * (n - 1), 20)
            cls, soldier = struct.unpack_from(">H", r, 0)[0], struct.unpack_from(">H", r, 16)[0]
            # hiring is the player's choice; until that screen exists everyone gets the full number
            yield self.unit(n, lg.unit_name(self.game, names, n), cls, PLAYER, r[3], r[5], r[6], r[2], x, y,
                            [soldier] * r[15], label)

    def scenario(self, number, enter):
        """enter: numbers of the units that the opening events bring onto the map."""
        sc = lg.Scenario(self.scenarios[number - 1])
        text = sc.text()
        label = [lg.decode_text(s, text[4], text[1]) for s in text[3]]
        names = [lg.decode_text(s) for s in text[1]]
        attr, meta, layout, tile = next(iter(sc.maps()))
        w, h = layout[0], layout[1]
        map_id = self.game.exe_bytes(lg.MAP_ID_TABLE[2], 107)[number - 1]
        Image.fromarray(lg.render_map(meta, layout, tile, lg.map_palettes(self.game, map_id))).save(
            f"{self.out}/map{number:02d}.png")
        section = sc.unpack(1)
        units = list(self.heroes(section, label, names))
        for r in lg.placements(section):
            if r[25] not in enter:
                continue
            cls = struct.unpack_from(">H", r, 26)[0]
            troops = [t for t in struct.unpack_from(">6H", r, 30) if t not in (0, 0xFFFF)]
            units.append(self.unit(r[25], lg.unit_name(self.game, names, r[25]), cls, r[11], r[17], r[21], r[22],
                                   r[19], r[23], r[24], troops, label))
        self.write(f"scenario{number:02d}.json", {
            "width": w, "height": h, "terrain": [attr[2 * m] for m in layout[2:2 + w * h]], "units": units})
        return f"scenario {number}: {w}x{h}, {len(units)} units"

    def rules(self):
        cost, defence = lg.terrain_tables(self.game)
        self.write("rules.json", {"moveCost": cost, "defence": defence, "terrains": TERRAINS})

    def write(self, name, data):
        with open(f"{self.out}/{name}", "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False)


def original(files, out):
    """The files the rules read directly (GameTables, ScenarioFile): numbers of the original, unpacked but unchanged."""
    game = lg.Game(files, 2)
    folder = f"{out}/original"
    os.makedirs(folder, exist_ok=True)
    for name, target in (("LANG2.BIN", "program.bin"), ("CLASS.DAT", "class.bin"), ("FIGHT.DAT", "fight.bin")):
        with open(f"{folder}/{target}", "wb") as f:
            f.write(game.exe if name == "LANG2.BIN" else game.file(name))
    entries = lg.archive(game.file("SCEN.DAT"))
    for number, entry in enumerate(entries, 1):
        if not entry or len(entry) < 8:
            continue
        if struct.unpack_from(">I", entry)[0] % 4 or not 0 < struct.unpack_from(">I", entry)[0] <= 256:
            continue                                                  # padding, not a scenario
        s = lg.Scenario(entry)
        sections = []
        for k in range(len(s.offs)):
            try:
                sections.append(s.raw(k) if k == 2 else s.unpack(k))
            except (ValueError, IndexError):
                sections.append(b"")
        table, at = b"", 4 + 4 * len(sections)
        for x in sections:
            table += struct.pack(">I", at)
            at += len(x)
        with open(f"{folder}/scenario{number:03d}.bin", "wb") as f:
            f.write(struct.pack(">I", len(sections)) + table + b"".join(sections))
    return f"{len(os.listdir(folder)) - 3} scenarios"


def main():
    if len(sys.argv) not in (3, 4):
        sys.exit(__doc__)
    files, out = sys.argv[1:3]
    print(original(files, out))
    c = Converter(files, out)
    c.rules()
    print(c.scenario(1, {0x02, 0x25, 0x19, 0x2F, 0xD5, 0xDB}))
    if len(sys.argv) == 4:
        os.makedirs(f"{out}/stage01", exist_ok=True)
        for name in ("scene.json", "ground.png", "cut.png", "tree.png"):
            shutil.copy(f"{sys.argv[3]}/{name}", f"{out}/stage01/{name}")
    print(f"{len(c.sprites)} unit pictures")


if __name__ == "__main__":
    main()
