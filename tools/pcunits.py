#!/usr/bin/env python3
"""Fit the unit pictures of the Korean PC release (48x48 dots) to the original's 24x24 figures.

Usage: pcunits.py ORIGINAL_DIR UNITS_DIR OUT_DIR
ORIGINAL_DIR is the output of pcdata.py (data/original), UNITS_DIR holds unitNNN.png with colour numbers 0 to 15,
NNN = entry of IMG.DAT. Writes OUT_DIR/NNN.bin (width and height as two big-endian bytes each, then one colour number per
dot) and OUT_DIR/pieces.json: "entry:tile:width:height" -> x, y in the sheet for every piece the fights use. The six frames of the map lie at fixed places; other pieces are found by comparing.
"""
import json
import os
import sys

import numpy as np
from numpy.lib.stride_tricks import sliding_window_view
from PIL import Image

PROGRAM = 0x06010000
HERO_PICTURES, CLASS_PICTURES, PALETTES = 0x060719D8, 0x06071A30, 0x060706FC
FIRST, LAST = 30, 203                                   # entries of IMG.DAT that are units
WARM_HEROES = {3, 10, 13, 14, 15, 16, 20}
GREEN, WARM = 7, 8                                      # palettes: green and silver, red and blue
MOTIONS = 6
GREEN_BUT_SILVER = {46, 48}
# The great dragon's horns are yellow (9); the PC release has the white dragon's colour there, which is brown on this side.
GREAT_DRAGON, HORNS_OF_THE_WHITE, HORNS = 140, 5, 9
FEWEST_DOTS = 100                                       # of a colour that only the fights have; fewer are a slip of the original
NEAR = 2                                                # found places are rounded to 8 if this close
# Pieces that the PC release cut up differently: (x, y, width, height in the piece) <- (x, y in the sheet), in its dots.
# The open mouth of the great dragons lies in two halves, the biting snake has only its head; the coils are those at rest.
DRAGON_MOUTH = (118, 32, 24), [((0, 0, 32, 48), (192, 128)), ((32, 0, 32, 48), (192, 192))]
PUT_TOGETHER = {140: DRAGON_MOUTH, 148: DRAGON_MOUTH,
                136: ((90, 48, 48), [((0, 0, 32, 64), (0, 128)), ((32, 0, 64, 64), (128, 128)), ((0, 64, 96, 32), (0, 192))])}
MOST_FRAMES, MOST_PIECES = 40, 12                       # more than this is not a movement (unused classes)


class Original:
    def __init__(self, folder):
        self.folder = folder
        self.program, self.classes, self.fight = (open(f"{folder}/{n}.bin", "rb").read() for n in ("program", "class", "fight"))
        self.pictures = {}

    def u16(self, address):
        return int.from_bytes(self.program[address - PROGRAM:address - PROGRAM + 2], "big")

    def f16(self, at):
        return int.from_bytes(self.fight[at:at + 2], "little") if at + 1 < len(self.fight) else len(self.fight)

    def looks(self):
        """Every figure: entry, palette and where its movements begin."""
        for cls in range(len(self.classes) // 28):
            v = self.u16(CLASS_PICTURES + 2 * cls)
            yield FIRST + (v & 255), v >> 8, self.f16(self.f16(2) + 8 * cls)
        for hero in range(1, 22):
            p = self.u16(HERO_PICTURES + 4 * hero) << 16 | self.u16(HERO_PICTURES + 4 * hero + 2)
            while (cls := self.u16(p)) != 0xFFFF:
                yield FIRST + self.u16(p + 2), WARM if hero in WARM_HEROES else GREEN, self.movements(hero, cls)
                p += 4

    def movements(self, hero, cls):
        at = self.f16(self.f16(0) + 2 * (hero - 1))
        while self.fight[at] != 255:
            if self.fight[at] == cls:
                return self.f16(at + 1)
            at += 8
        return self.f16(self.f16(2) + 8 * cls)

    def pieces(self, movements):
        """Tile, width and height of the parts of a figure, weapons left out."""
        for motion in range(MOTIONS):
            at = self.f16(movements + 2 * motion)
            if at >= len(self.fight) or self.fight[at] > MOST_FRAMES:
                continue
            for frame in range(self.fight[at]):
                q = self.f16(at + 2 + 3 * frame)
                if q >= len(self.fight) or self.fight[q] > MOST_PIECES:
                    continue
                for p in range(q + 1, min(q + 1 + 7 * self.fight[q], len(self.fight) - 6), 7):
                    size = self.fight[p + 6]
                    if not size & 0x20:
                        yield self.fight[p + 4], 8 * (size & 15), self.fight[p + 5] & 0xF8

    def picture(self, entry):
        if entry not in self.pictures:
            self.pictures[entry] = open(f"{self.folder}/figures/{entry:03d}.bin", "rb").read()
        return self.pictures[entry]

    def palette(self, entry, bank):
        data = self.picture(entry)
        colours = np.zeros((16, 3), int)
        for i in range(1, 16):
            v = data[2 + 2 * i] << 8 | data[3 + 2 * i] if data[1] else self.u16(PALETTES + 32 * (bank - GREEN) + 2 * i)
            colours[i] = [(v & 31) << 3, (v >> 5 & 31) << 3, (v >> 10 & 31) << 3]
        return colours

    def dots(self, entry, tile, width, height):
        data, count = self.picture(entry), width * height // 2
        start = 4 + 32 * data[1] + 32 * tile
        b = np.frombuffer(data[start:start + count].ljust(count, b"\0"), np.uint8)
        return np.stack([b >> 4, b & 15], 1).reshape(height, width)


def coloured(dots, palette):
    return np.dstack([palette[dots], (dots > 0) * 255])


def halved(sheet):
    h, w = sheet.shape[0] // 2, sheet.shape[1] // 2
    return sheet.reshape(h, 2, w, 2, 4).astype(float).mean((1, 3))


def place(small, piece):
    """Where in the halved sheet the piece fits best; its outline counts most."""
    height, width = piece.shape[:2]
    windows = sliding_window_view(small, (height, width), axis=(0, 1))
    off = np.array([(np.abs(row.transpose(0, 2, 3, 1) - piece) * [1, 1, 1, 3]).mean((1, 2, 3)) for row in windows])
    y, x = np.unravel_index(off.argmin(), off.shape)
    return [2 * v if min(2 * v % 8, -2 * v % 8) > NEAR else (2 * v + 4) // 8 * 8 for v in (int(x), int(y))]


def put_together(sheet, entry):
    """The sheet with one more row for the piece that lies there in parts, and the place of that piece."""
    if entry not in PUT_TOGETHER:
        return sheet, {}
    (tile, width, height), parts = PUT_TOGETHER[entry]
    row = np.zeros((2 * height, sheet.shape[1]), sheet.dtype)
    for (x, y, w, h), (from_x, from_y) in parts:
        row[y:y + h, x:x + w] = sheet[from_y:from_y + h, from_x:from_x + w]
    return np.vstack([sheet, row]), {f"{entry}:{tile}:{width}:{height}": [0, sheet.shape[0]]}


def colours_as_in_the_original(sheet, original, entry, pieces=()):
    """
    The PC release numbers its 16 colours like the original. But it drew two silver archers in green, which would give
    them the wrong side's colour, and used the two free colours for light dots here and there. In the fights a colour may be
    needed that the six frames of the map do not have: `pieces` are the other parts of the figure.
    """
    if entry in GREEN_BUT_SILVER:
        for green, silver in ((7, 11), (8, 12), (9, 13)):
            sheet[sheet == green] = silver
    if entry == GREAT_DRAGON:
        sheet[sheet == HORNS_OF_THE_WHITE] = HORNS
    def count(parts):
        return sum(np.bincount(original.dots(entry, *p).ravel(), minlength=16) for p in parts)
    used = np.flatnonzero((count([(9 * k, 24, 24) for k in range(6)]) > 0) | (count(pieces) >= FEWEST_DOTS))
    for free, light in ((4, 15), (5, 13)):
        if free not in used:
            sheet[sheet == free] = light
    return sheet


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    original, units, out = Original(sys.argv[1]), sys.argv[2], sys.argv[3]
    os.makedirs(out, exist_ok=True)
    pieces = {e: set() for e in range(FIRST, LAST + 1)}
    for entry, _, movements in original.looks():
        if entry in pieces:
            pieces[entry] |= set(original.pieces(movements))
    places = {}
    for entry in pieces:
        real = [p for p in pieces[entry] if 0 < p[1] <= 64 and 0 < p[2] <= 64]
        sheet = colours_as_in_the_original(np.array(Image.open(f"{units}/unit{entry:03d}.png")), original, entry, real)
        sheet, together = put_together(sheet, entry)
        height, width = sheet.shape
        with open(f"{out}/{entry:03d}.bin", "wb") as f:
            f.write(width.to_bytes(2, "big") + height.to_bytes(2, "big") + sheet.astype(np.uint8).tobytes())
        palette = original.palette(entry, GREEN)
        small = halved(coloured(sheet, palette))
        for tile, width, height in sorted(pieces[entry]):
            if (width, height) == (24, 24) and tile in range(0, 54, 9):
                continue
            if not width or not height or width > small.shape[1] or height > small.shape[0]:
                continue
            dots = original.dots(entry, tile, width, height)
            if (name := f"{entry}:{tile}:{width}:{height}") in together:
                places[name] = together[name]
            elif dots.any():
                places[name] = place(small, coloured(dots, palette))
    with open(f"{out}/pieces.json", "w") as f:
        json.dump(places, f)
    print(f"{len(pieces)} units, {len(places)} pieces")


if __name__ == "__main__":
    main()
