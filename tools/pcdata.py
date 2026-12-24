#!/usr/bin/env python3
"""Convert the disc's files and the remastered art for the PC version.

Usage: pcdata.py FILES_DIR OUT_DIR [ART_DIR]
FILES_DIR is the output of `disc.py extract`. ART_DIR is the folder with the remastered pictures and the
translation and the sounds (portraits-lang2, menu-magic-art, other-art, translation-ko, audio-lang2); without it only the disc's data is written.
The HD-2D stages (OUT_DIR/stages/mapNN) come from elsewhere and are left alone.
"""
import glob
import json
import os
import shutil
import struct
import sys
import zipfile

import numpy as np
from PIL import Image, ImageFilter

import lgdata as lg
from lgcomp import decompress

FIGURES = [*range(30, 204), 229, 230]       # entries of IMG.DAT: units, weapons and explosions
TITLE_PICTURE = 33                          # entry of BG.DAT
FACES_PER_SLOT = 3                          # FACE.DAT repeats portrait, eyes, mouth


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


def figures(files, out):
    """Units and fight effects as the game has them in memory: number of 16 colour palettes, palettes, 4bpp dots."""
    os.makedirs(f"{out}/original/figures", exist_ok=True)
    entries = lg.archive(lg.Game(files, 2).file("IMG.DAT"))
    for n in FIGURES:
        with open(f"{out}/original/figures/{n:03d}.bin", "wb") as f:
            f.write(decompress(entries[n])[0])
    return f"{len(FIGURES)} figures"


def screen(files, out):
    """The small letters and signs, the frame of the status bar and the cursor, in the original's dots."""
    game = lg.Game(files, 2)
    entries = lg.archive(game.file("IMG.DAT"))
    folder = f"{out}/screen"
    os.makedirs(folder, exist_ok=True)

    def colours(address, count=16):
        return [tuple((v >> s & 31) << 3 for s in (0, 5, 10)) for v in struct.unpack(f">{count}H", game.exe_bytes(address, 2 * count))]

    def picture(entry, tile_map, across, palettes, size=8):
        """Puts tiles side by side, `across` in a row, once for each palette; colour 0 stays clear."""
        data = decompress(entries[entry])[0]
        dots = [d for b in data[4 + 32 * struct.unpack_from(">H", data)[0]:] for d in (b >> 4, b & 15)]
        cells = [dots[k:k + size * size] for k in range(0, len(dots), size * size)]
        chosen = tile_map or range(len(cells))
        down = -(-len(chosen) // across)
        image = Image.new("RGBA", (across * size, down * size * len(palettes)))
        for n, palette in enumerate(palettes):
            for i, tile in enumerate(chosen):
                if tile is None or tile >= len(cells):
                    continue
                part = Image.new("RGBA", (size, size))
                part.putdata([palette[d] + (255,) if d else (0, 0, 0, 0) for d in cells[tile]])
                image.paste(part, (i % across * size, (n * down + i // across) * size))
        return image

    common = colours(0x060706DC)
    # 0x06014F7C: palettes of the letters, white and one more colour
    letters = [[(248, 248, 248), common[1 + 4 * n], common[2 + 4 * n], common[3 + 4 * n] if n else (8, 0, 0)] * 4 for n in range(4)]
    picture(0, None, 16, letters).save(f"{folder}/letters.png")
    picture(1, None, 16, [common]).save(f"{folder}/cells.png")
    bar = [t or None for t in game.exe_bytes(0x06071F14, 200)]
    picture(1, bar, 40, [common]).save(f"{folder}/bar.png")
    # 0x06036F28: the frame under fights and the epilogue, 40 tiles wide
    panel = decompress(lg.archive(game.file("MAP.DAT"))[5])[0]
    panel = [t or None for t in struct.unpack(f">{(len(panel) - 2) // 2}H", panel[2:])]
    picture(1, panel, 40, [common]).save(f"{folder}/fight_panel.png")
    picture(2, None, 16, [colours(0x0607075C)], 16).save(f"{folder}/cursor.png")

    # pictures that move over the map, side by side in one row each
    pictures = [("ball", 0xE7, 0, 0xA00, 16, 16, 1), ("explosion", 0xE7, 0, 0, 32, 32, 5), ("sparkle", 0x0F, 2, 21 * 32 + 24 * 24 // 2, 16, 16, 1),
                ("title_letters", 3, 5, 0, 16, 24, 12), ("flags", 2, -8, 60 * 32, 24, 24, 3)]
    pictures += [(f"heal{n}", 0x0F, 2, 32 * tile, 24, height, 1) for n, (tile, height) in enumerate(((0, 8), (3, 8), (6, 16), (12, 24), (21, 24)))]
    for name, entry, palette, start, width, height, count in pictures:
        data = decompress(entries[entry])[0]
        dots = [d for b in data[4 + 32 * struct.unpack_from(">H", data)[0] + start:] for d in (b >> 4, b & 15)]
        inks = colours(0x060707FC + 32 * palette)
        image = Image.new("RGBA", (width * count, height))
        for i in range(count):
            part = Image.new("RGBA", (width, height))
            part.putdata([inks[d] + (255,) if d else (0, 0, 0, 0) for d in dots[i * width * height:(i + 1) * width * height]])
            image.paste(part, (i * width, 0))
        image.save(f"{folder}/{name}.png")
    # 0x0603E440 and its like: the large letters of menus and banners, 16 x 16 dots, sixteen in a row
    large = Image.new("RGBA", (256, 192))
    for block, entry in enumerate((0x1B, 0x1C, 0x1D)):
        data = decompress(entries[entry])[0]
        dots = [d for b in data[4 + 32 * struct.unpack_from(">H", data)[0]:] for d in (b >> 4, b & 15)]
        for i in range(0, len(dots), 64):
            glyph, quarter = divmod(i // 64, 4)
            part = Image.new("RGBA", (8, 8))
            part.putdata([common[d] + (255,) if d else (0, 0, 0, 0) for d in dots[i:i + 64]])
            large.paste(part, (glyph % 16 * 16 + quarter % 2 * 8, block * 64 + glyph // 16 * 16 + quarter // 2 * 8))
    large.save(f"{folder}/large_letters.png")
    save_letters(game, entries, common).save(f"{folder}/save_letters.png")
    changed_tiles(game, out)
    staff(game, out)
    return "letters, status bar, cursor, pictures over the map"


# What events put onto the maps and what the maps do not show elsewhere: scenario, map in it, number of the map, its stage, place, tile
CHANGED_TILES = [(6, 0, 6, 8, 2, 5, 0x9C), (6, 0, 6, 8, 11, 3, 0xE0), (6, 0, 6, 8, 12, 3, 0xE1),        # a door opens, a statue goes blind
                 (11, 0, 9, 13, 15, 4, 0xD0), (11, 0, 9, 13, 16, 4, 0xD1),                                # the sword leaves its altar
                 (17, 0, 16, 21, 8, 12, 0xFD), (5, 0, 5, 6, 8, 8, 0x80)]      # an open coffin, fire


def staff(game, out):
    """0x06013678: the names of the staff, three entries of BG.DAT one below the other, 128 dots wide."""
    entries = lg.archive(game.file("BG.DAT"))[68:71]
    colours = [tuple((v >> s & 31) * 255 // 31 for s in (0, 5, 10)) for v in struct.unpack(">16H", entries[-1][:32])]
    dots = [d for e in entries for b in e[32:32 + 0x20000] for d in (b >> 4, b & 15)]
    image = Image.new("RGBA", (128, len(dots) // 128))
    image.putdata([colours[d] + (255,) if d else (0, 0, 0, 0) for d in dots])
    image.save(f"{out}/screen/staff.png")


def changed_tiles(game, out):
    """Pictures of those tiles, 48 x 48: the stage's own art, with the Saturn's dots in the art's colours where the tile differs."""
    folder = f"{out}/screen/tiles"
    os.makedirs(folder, exist_ok=True)
    entries = lg.archive(game.file("SCEN.DAT"))
    for scenario, layer, number, stage, x, y, tile in CHANGED_TILES:
        metatiles, layout, tiles = lg.Scenario(entries[scenario - 1]).maps()[layer][1:]
        palettes, across = lg.map_palettes(game, number), layout[0]
        other = bytearray(layout)
        other[2 + y * across + x] = tile
        before, after = (lg.render_map(metatiles, bytes(m), tiles, palettes) for m in (layout, other))
        cell = (slice(24 * y, 24 * y + 24), slice(24 * x, 24 * x + 24))
        target = f"{folder}/{number:02d}_{tile:02X}.png"
        if tile == 0x80:
            Image.fromarray(after[cell]).resize((48, 48), Image.NEAREST).save(target)
            continue
        if not os.path.exists(f"{out}/stages/map{stage:02d}/ground.webp"):
            continue
        art = Image.open(f"{out}/stages/map{stage:02d}/ground.webp").convert("RGBA")
        art.alpha_composite(Image.open(f"{out}/stages/map{stage:02d}/cut.webp").convert("RGBA"))
        art = np.asarray(art.convert("RGB")).astype(float)
        differs = Image.fromarray(((before[cell] != after[cell]).any(-1) * 255).astype(np.uint8)).resize((48, 48), Image.NEAREST)
        differs = np.asarray(differs.filter(ImageFilter.MaxFilter(11))) > 0      # the art is not drawn dot for dot like the Saturn's
        top, left = max(0, y - 3), max(0, x - 3)
        around = before[24 * top:24 * (y + 4), 24 * left:24 * (x + 4)].repeat(2, 0).repeat(2, 1)
        painted = art[48 * top:48 * (y + 4), 48 * left:48 * (x + 4)]
        picture = art[48 * y:48 * y + 48, 48 * x:48 * x + 48].copy()
        wanted = after[cell].repeat(2, 0).repeat(2, 1)
        for colour in {tuple(c) for c in after[cell].reshape(-1, 3)}:
            same = (around == colour).all(-1)
            picture[(wanted == colour).all(-1) & differs] = painted[same].mean(0) if same.any() else np.array(colour) * .8
        Image.fromarray(picture.astype(np.uint8)).save(target)


def save_letters(game, entries, common):
    """The serif letters of the save screens (0x0603E308): SAVE, below it LOAD, below that 1 2 3, each figure 16 x 16 dots."""
    cells = b"".join(d[4 + 32 * struct.unpack_from(">H", d)[0]:].ljust(0x2000, b"\0") for d in (decompress(entries[n])[0] for n in (1, 0x1B, 0x1C)))
    pack = lg.archive(game.file("MAP.DAT"))
    sheet = Image.new("RGBA", (64, 48))

    def put(entry, left, top, across, x, y):
        places = decompress(pack[entry])[0]
        wide = places[0]
        for i in range(2 * across):
            column, row = i % across, i // across
            cell = struct.unpack_from(">H", places, 2 + 2 * ((top + row) * wide + left + column))[0] & 0x3FF
            for k, b in enumerate(cells[32 * cell:32 * cell + 32]):
                for half, ink in enumerate((b >> 4, b & 15)):
                    if ink:
                        sheet.putpixel((x + 8 * column + 2 * (k % 4) + half, y + 8 * row + k // 4), common[ink] + (255,))

    put(1, 0, 0, 8, 0, 0)
    put(3, 0, 0, 8, 0, 16)
    for n in range(3):
        put(2, 0, 3 * n, 2, 16 * n, 32)
    return sheet


def saturn_tiles(files, out):
    """The 256 pictures that each map of the game is put together from, those too that only a spell or an event shows."""
    game = lg.Game(files, 2)
    entries, numbers = lg.archive(game.file("SCEN.DAT")), game.exe_bytes(lg.MAP_ID_TABLE[2], 107)
    layers = [(k, n, g) for k, e in enumerate(entries[:107]) if len(e) > 4096 for n, g in enumerate(lg.Scenario(e).maps())]
    dots = {(g[0], g[1]): g[3] for _, _, g in layers if g[3]}
    number_of = {g[2]: numbers[k] for k, n, g in reversed(layers) if n == 0}
    os.makedirs(f"{out}/maps", exist_ok=True)
    done = set()
    for k, n, (attr, metatiles, layout, tile) in layers:
        number, tile = numbers[k] if n == 0 else number_of.get(layout), tile or dots.get((attr, metatiles))
        if tile and number and number not in done:
            sheet = bytes([16, 16, *range(256)])
            Image.fromarray(lg.render_map(metatiles, sheet, tile, lg.map_palettes(game, number))).save(f"{out}/maps/tiles{number:02d}.png")
            done.add(number)
    return f"pictures of {len(done)} maps"


def art(files, out, source):
    def copy(folder, target):
        shutil.copytree(f"{source}/{folder}", f"{out}/{target}", dirs_exist_ok=True, copy_function=shutil.copyfile)

    dots = "portraits-lang2/dots"
    for folder, target in ((f"{dots}/png", "portraits"), (f"{dots}/movement", "portraits/movement"),
                           (f"{dots}/small_faces", "portraits/small"), ("menu-magic-art/dot-set/icons", "icons"),
                           ("menu-magic-art/dot-set/window", "window"), ("menu-magic-art/dot-set/terrain", "screen/terrain"), ("menu-magic-art/dot-set/font", "font"),
                           ("menu-magic-art/magic-dots/png", "magic"), ("unit-sprites/pc-saturn-feel/terrain", "terrain"),
                           ("other-art/goddess-dots", "goddess"),
                           ("translation-ko/csv", "text")):
        copy(folder, target)
    shutil.copyfile(f"{source}/translation-ko/common.csv", f"{out}/text/common.csv")
    for path in glob.glob(f"{source}/translation-ko/extra/csv/*.csv"):       # 99_title.csv: the scenes outside the scenarios
        shutil.copyfile(path, f"{out}/text/scenario{os.path.basename(path).split('_')[0]}.csv")
    shutil.copyfile(f"{source}/other-art/pictures/{TITLE_PICTURE}.png", f"{out}/title.png")
    os.makedirs(f"{out}/backdrops", exist_ok=True)
    # behind the saved games and the settlement, the last pages, "the end" and the portraits beside the staff
    for name in ("00", "01", "02", "03", "04", "05", "13", "worldmap", "06", "07", "08", "09", *map(str, range(36, 68))):
        shutil.copyfile(f"{source}/other-art/pictures/{name}.png", f"{out}/backdrops/{name}.png")
    names = portrait_names(files, f"{source}/{dots}/png")
    with open(f"{out}/portraits/scenarios.json", "w") as f:
        json.dump(names, f)
    return f"art, faces of {len(names)} scenarios"


def audio(out, source):
    """Music, effects and voices as made by the sound work, and those of the PC-FX release; a zip holds them in one folder."""
    return (sounds_of(f"{source}/audio-lang2/langrisser2_audio.zip", f"{out}/audio")
            + ", PC-FX: " + sounds_of(f"{source}/audio-pcfx/langrisser2_pcfx_audio.zip", f"{out}/audio/pcfx"))


def sounds_of(archive, out):
    with zipfile.ZipFile(archive) as z:
        names = [n for n in z.namelist() if n.endswith((".ogg", ".wav", ".csv", "audio.json")) and "/shouts/" not in n]
        for name in names:
            target = f"{out}/{name.split('/', 1)[1]}"
            os.makedirs(os.path.dirname(target), exist_ok=True)
            with open(target, "wb") as f:
                f.write(z.read(name))
    return f"{len(names)} files of sound"


def main():
    if len(sys.argv) not in (3, 4):
        sys.exit(__doc__)
    files, out = sys.argv[1:3]
    print(original(files, out))
    print(figures(files, out))
    print(screen(files, out))
    print(saturn_tiles(files, out))
    if len(sys.argv) == 4:
        print(art(files, out, sys.argv[3]))
        print(audio(out, sys.argv[3]))


if __name__ == "__main__":
    main()
