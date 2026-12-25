"""Readers for the data files of Langrisser: Dramatic Edition (Saturn, T-2507G)."""
import os
import struct

import numpy as np

from lgcomp import decompress

EXE_BASE = 0x06010000
CLASS_NAME_BASE = 226        # class n is string 226+n of text block 3
TERRAIN_NAME_BASE = 198      # terrain n is string 198+n of the same block
SPELL_NAME_BASE = 16         # spell n is string 16+n of text block 0
# Tables inside LANG1.BIN / LANG2.BIN
MAP_ID_TABLE = {1: 0x0607094C, 2: 0x060709B4}
PALETTE_TABLE_2 = 0x06070E7C
NAME_TABLE = {1: 0x06072622, 2: 0x06072F76}
SCENARIOS = {1: 20, 2: 98}
MOVE_COST = {1: 0x06070C98, 2: 0x0607120C}
TERRAIN_DEFENCE = {1: 0x060729D0, 2: 0x060733E6}
SPELLS = {1: 0x06070980, 2: 0x06070ED8}
SPELL_COUNT = {1: 27, 2: 26}    # ordinary spells; the summons follow
SPELL_LEVEL = {1: 0x06074638, 2: 0x06075378}
SUMMONS = {1: 0x060709F0, 2: 0x06070F44}
CLASS_CHANGE = {1: 0x0607455C, 2: 0x0607527C}
HEROES = {1: 10, 2: 19}
HERO_START = {1: 0x060713F4, 2: 0x06071C30}
HERO_BONUS = {1: 0x06070A3C, 2: 0x06070F90}
ITEM_EFFECT = {1: 0x06070A68, 2: 0x06070FDC}
ITEM_PRICE = {1: 0x060744A8, 2: 0x06075034}
ITEM_TROOPS = {1: 0x06074462, 2: 0x06074FEE}
SHOP = {1: 0x06074408, 2: 0x06074E5C}
AFFINITY = {1: 0x06072748, 2: 0x0607315E}


class Game:
    def __init__(self, root, number):
        self.n = number
        self.dir = os.path.join(root, f"LANG{number}")
        with open(os.path.join(root, f"LANG{number}.BIN"), "rb") as f:
            self.exe = f.read()

    def file(self, name):
        with open(os.path.join(self.dir, name), "rb") as f:
            return f.read()

    def exe_bytes(self, address, size):
        a = address - EXE_BASE
        return self.exe[a:a + size]


def archive(data):
    """Split a file that starts with a table of big-endian u32 offsets."""
    first = struct.unpack_from(">I", data)[0]
    offs = []
    for i in range(0, first, 4):
        v = struct.unpack_from(">I", data, i)[0]
        if not v:
            break
        offs.append(v)
    return [data[a:b] for a, b in zip(offs, offs[1:] + [len(data)])]


def nested_offsets(entry):
    """Offsets of an inner table, or None when the entry is filler."""
    if len(entry) < 4:
        return None
    first = struct.unpack_from(">I", entry)[0]
    if first % 4 or not 4 <= first <= len(entry):
        return None
    return struct.unpack_from(f">{first // 4}I", entry)


# --- colours and pixels -------------------------------------------------

def rgb555(data):
    w = np.frombuffer(data, ">u2").astype(int)
    return np.stack([(w & 31) << 3, (w >> 5 & 31) << 3, (w >> 10 & 31) << 3], -1).astype(np.uint8)


def nibbles(data):
    a = np.frombuffer(data, np.uint8)
    return np.stack([a >> 4, a & 15], -1).reshape(-1)


def tiles(data):
    return nibbles(data[:len(data) // 32 * 32]).reshape(-1, 8, 8)


# --- text ---------------------------------------------------------------

def text_blocks(section):
    """The ten string blocks of a scenario's text section."""
    offs = list(struct.unpack_from(">10I", section)) + [len(section)]
    blocks = []
    for a, b in zip(offs, offs[1:]):
        if not 0 < a <= b <= len(section):
            blocks.append([])
            continue
        blocks.append(split_strings(section[a:b]))
    return blocks


def split_strings(block):
    """Split at NUL, but not at the operand of codes 04 and 09."""
    out, cur, i = [], bytearray(), 0
    while i < len(block):
        c = block[i]
        if c == 0:
            out.append(bytes(cur))
            cur = bytearray()
            i += 1
        elif c in (4, 9) or 0x81 <= c <= 0x9F or 0xE0 <= c <= 0xFC:
            cur += block[i:i + 2]
            i += 2
        else:
            cur.append(c)
            i += 1
    if cur:
        out.append(bytes(cur))
    return out


CODES = {1: "[1]", 2: "[name]", 3: "[num]", 5: "　", 6: "[wait]", 7: "[page]", 8: "[br]"}


def decode_text(raw, phrases=(), names=()):
    out, i = [], 0
    while i < len(raw):
        c = raw[i]
        if c == 4 and i + 1 < len(raw):
            k = raw[i + 1] - 1
            out.append(decode_text(phrases[k], (), names) if 0 <= k < len(phrases) else f"[phrase {k + 1:02X}]")
            i += 2
        elif c == 9 and i + 1 < len(raw):
            k = raw[i + 1] + 1
            out.append(decode_text(names[k]) if k < len(names) else f"[char {k - 1:02X}]")
            i += 2
        elif 0x81 <= c <= 0x9F or 0xE0 <= c <= 0xFC:
            out.append(raw[i:i + 2].decode("cp932", "replace"))
            i += 2
        elif c < 0x20:
            out.append(CODES.get(c, f"[{c:02X}]"))
            i += 1
        else:
            out.append(bytes([c]).decode("cp932", "replace"))
            i += 1
    return "".join(out)


# --- scenarios ----------------------------------------------------------

class Scenario:
    """Sections: 0 events, 1 units, 2 text, then groups of
    (terrain, metatiles, map[, tiles A, tiles B]), and a final empty one."""

    def __init__(self, data):
        self.data = data
        count = struct.unpack_from(">I", data)[0] // 4
        self.offs = struct.unpack_from(f">{count}I", data)

    def raw(self, k):
        end = self.offs[k + 1] if k + 1 < len(self.offs) else len(self.data)
        return self.data[self.offs[k]:end]

    def unpack(self, k):
        return decompress(self.data, self.offs[k])[0]

    def text(self):
        return text_blocks(self.raw(2))

    def maps(self):
        groups, k = [], 3
        last = len(self.offs) - 1
        while k + 2 < last:
            try:
                g = [self.unpack(k + i) for i in range(3)]
            except (ValueError, IndexError):
                break
            if len(g[0]) != 512 or len(g[1]) != 4608:
                break
            k += 3
            tile = None
            if k + 1 < last:
                a = self.unpack(k)
                if len(a) == 8196:
                    tile = (a, self.unpack(k + 1))
                    k += 2
            groups.append((g[0], g[1], g[2], tile))
        return groups


def map_palettes(game, map_id):
    """Colour tables by tile palette number."""
    pals = rgb555(game.file("COL.DAT")).reshape(-1, 16, 3)
    if game.n == 1:
        return pals[(map_id - 1) * 6:map_id * 6]
    a, b = game.exe_bytes(PALETTE_TABLE_2 + (map_id - 1) * 2, 2)
    return np.concatenate([pals[a * 2:a * 2 + 2], pals[b * 2:b * 2 + 2]])


def render_map(metatiles, layout, tile, pals):
    cells = np.frombuffer(metatiles, ">u2").reshape(-1, 3, 3)
    gfx = np.concatenate([tiles(tile[0][4:]), tiles(tile[1][4:])])
    w, h = layout[0], layout[1]
    ids = np.frombuffer(layout, np.uint8, w * h, 2).reshape(h, w)
    grid = cells[ids].transpose(0, 2, 1, 3).reshape(h * 3, w * 3)
    pixels = pals[(grid >> 12)[..., None, None], gfx[grid & 0x3FF]]
    return pixels.transpose(0, 2, 1, 3, 4).reshape(h * 24, w * 24, 3)


# --- pictures -----------------------------------------------------------

def portrait(z):
    """u16 16, 256 colours, u8 width/8, u8 height, u16 box size, 8bpp pixels."""
    if len(z) < 518 or z[:2] != b"\0\x10":
        return None
    w, h = z[514] * 8, z[515]
    if w * h == 0 or len(z) != 518 + w * h:
        return None
    return rgb555(z[2:514])[np.frombuffer(z, np.uint8, w * h, 518).reshape(h, w)]


def background(x):
    size = len(x)
    if size == 145408:
        return rgb555(x[4:4 + 320 * 224 * 2]).reshape(224, 320, 3)
    if size == 73728 and x[:4] == b"\0\xa0\0\xe0":
        return rgb555(x[4:4 + 160 * 224 * 2]).reshape(224, 160, 3)
    if size == 73728:
        return rgb555(x[2:514])[np.frombuffer(x, np.uint8, 320 * 224, 2048).reshape(224, 320)]
    if size == 34816:
        return rgb555(x[2:514])[np.frombuffer(x, np.uint8, 256 * 128, 2048).reshape(128, 256)]
    if size == 133120:
        return rgb555(x[:512])[np.frombuffer(x, np.uint8, 512 * 256, 2048).reshape(256, 512)]
    return None


def battle_terrain(gfx, cells):
    """256 colours and 8bpp tiles, placed by a 40x17 table of VDP2 two-word names."""
    pal = rgb555(gfx[2:514])
    t = np.frombuffer(gfx[516:516 + (len(gfx) - 516) // 64 * 64], np.uint8).reshape(-1, 8, 8)
    out = np.zeros((17 * 8, 40 * 8, 3), np.uint8)
    for i, name in enumerate(struct.unpack(">680I", cells)):
        k = (name & 0x7FFF) // 2
        if k >= len(t):
            continue
        g = t[k]
        if name & 0x40000000:
            g = g[:, ::-1]
        if name & 0x80000000:
            g = g[::-1]
        y, x = divmod(i, 40)
        out[y * 8:y * 8 + 8, x * 8:x * 8 + 8] = pal[g]
    return out


# --- units --------------------------------------------------------------

def classes(game):
    d = game.file("CLASS.DAT")
    return [d[i:i + 28] for i in range(0, len(d), 28)]


def placements(section):
    """44-byte unit records of a scenario's unit section, after a count byte."""
    start = struct.unpack_from("<H", section, 6)[0]
    return [section[i:i + 44] for i in range(start + 1, start + 1 + section[start] * 44, 44)]


def terrain_tables(game):
    """Move cost (-1 = impassable) and defence % of the 18 troop types on 29 terrains."""
    cost = [struct.unpack(">29h", game.exe_bytes(MOVE_COST[game.n] + 58 * t, 58)) for t in range(18)]
    defence = [tuple(game.exe_bytes(TERRAIN_DEFENCE[game.n] + 29 * t, 29)) for t in range(18)]
    return cost, defence


def spells(game):
    """(range, area or target kind, MP, on enemies, level) of the 32 spells, the summons last."""
    return [(*game.exe_bytes(SPELLS[game.n] + 4 * i, 4), game.exe_bytes(SPELL_LEVEL[game.n] + i, 1)[0]) for i in range(32)]


def class_changes(game):
    """{unit: [(class, choice 1, choice 2 or 0xFF)]} for the units of the player's side."""
    out = {}
    for unit in range(1, HEROES[game.n] + 1):
        p = struct.unpack(">I", game.exe_bytes(CLASS_CHANGE[game.n] + 4 * unit, 4))[0]
        out[unit] = []
        if not EXE_BASE <= p < EXE_BASE + len(game.exe):    # ヴォルコフ of part I has none
            continue
        while (r := game.exe_bytes(p, 3))[0] != 0xFF:
            out[unit].append(tuple(r))
            p += 3
    return out


def unit_name(game, names, unit):
    """Unit numbers above 0xC7 repeat the lower ones; number 1 is the player."""
    if unit > 0xC7:
        unit -= 200
    k = 1 if unit == 1 else game.exe_bytes(NAME_TABLE[game.n] + unit, 1)[0]
    return names[k] if k < len(names) else ""

