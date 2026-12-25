#!/usr/bin/env python3
"""Convert the disc's files and the remastered art for the PC version.

Usage: pcdata.py [-1] FILES_DIR OUT_DIR [ART_DIR]
FILES_DIR is the output of `disc.py extract`. ART_DIR is the folder with the remastered pictures and the
translation and the sounds (portraits-lang2, menu-magic-art, other-art, translation-ko, audio-lang2); without it only the disc's data is written.
The HD-2D stages (OUT_DIR/stages/mapNN) come from elsewhere and are left alone.

With -1 it writes OUT_DIR/lang1: the same folders for Langrisser I, with everything that is not the same picture or sound as in
OUT_DIR itself. Music, effects, screams, icons, windows and spells are shared.
"""
import glob
import json
import os
import shutil
import struct
import sys
import zipfile

from PIL import Image

import lgdata as lg
from lgcomp import decompress

FIGURES = {1: [*range(32, 181), 202, 203], 2: [*range(30, 204), 229, 230]}       # entries of IMG.DAT: units, weapons and explosions
SCENES = {1: 21, 2: 107}                    # entries of SCEN.DAT with maps
TITLE_PICTURE = 33                          # entry of BG.DAT
FACES_PER_SLOT = 3                          # FACE.DAT repeats portrait, eyes, mouth


def original(files, out, n=2):
    """The files the rules read directly (GameTables, ScenarioFile): numbers of the original, unpacked but unchanged."""
    game = lg.Game(files, n)
    folder = f"{out}/original"
    os.makedirs(folder, exist_ok=True)
    for name, target in ((None, "program.bin"), ("CLASS.DAT", "class.bin"), ("FIGHT.DAT", "fight.bin")):
        with open(f"{folder}/{target}", "wb") as f:
            f.write(game.file(name) if name else game.exe)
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


def figures(files, out, game=2):
    """Units and fight effects as the game has them in memory: number of 16 colour palettes, palettes, 4bpp dots."""
    os.makedirs(f"{out}/original/figures", exist_ok=True)
    entries = lg.archive(lg.Game(files, game).file("IMG.DAT"))
    for n in FIGURES[game]:
        with open(f"{out}/original/figures/{n:03d}.bin", "wb") as f:
            f.write(decompress(entries[n])[0])
    return f"{len(FIGURES[game])} figures"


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
    # the small letters again and the large figures of HP; what is their shadow elsewhere is the panel's own colour here
    figures = picture(0xE8, None, 16, [letters[0]])
    figures.putdata([(0, 0, 0, 0) if d[:3] == letters[0][3] else d for d in figures.getdata()])
    figures.save(f"{folder}/fight_letters.png")
    # "VS", AT, DF, ground, four tiles wide
    signs = decompress(lg.archive(game.file("MAP.DAT"))[7])[0]
    signs = struct.unpack(f">{(len(signs) - 2) // 2}H", signs[2:])
    picture(1, signs, 4, [common]).save(f"{folder}/fight_signs.png")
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
    staff(game, out)
    return "letters, status bar, cursor, pictures over the map"


def staff(game, out):
    """0x06013678: the names of the staff, three entries of BG.DAT one below the other, 128 dots wide."""
    entries = lg.archive(game.file("BG.DAT"))[68:71]
    colours = [tuple((v >> s & 31) * 255 // 31 for s in (0, 5, 10)) for v in struct.unpack(">16H", entries[-1][:32])]
    dots = [d for e in entries for b in e[32:32 + 0x20000] for d in (b >> 4, b & 15)]
    image = Image.new("RGBA", (128, len(dots) // 128))
    image.putdata([colours[d] + (255,) if d else (0, 0, 0, 0) for d in dots])
    image.save(f"{out}/screen/staff.png")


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


def saturn_tiles(files, out, n=2):
    """The 256 pictures that each map of the game is put together from, those too that only a spell or an event shows."""
    game = lg.Game(files, n)
    entries, numbers = lg.archive(game.file("SCEN.DAT")), game.exe_bytes(lg.MAP_ID_TABLE[n], SCENES[n])
    layers = [(k, n, g) for k, e in enumerate(entries[:SCENES[n]]) if len(e) > 4096 for n, g in enumerate(lg.Scenario(e).maps())]
    dots = {(g[0], g[1]): g[3] for _, _, g in layers if g[3]}
    number_of = {g[2]: numbers[k] for k, n, g in reversed(layers) if n == 0}
    last_scene, its_map = 104, 40       # the ending scene 105 takes its only map again with other colours, under this number
    layers += [(k, 1, g) for k, n, g in layers if k == last_scene]
    os.makedirs(f"{out}/maps", exist_ok=True)
    done = set()
    for k, n, (attr, metatiles, layout, tile) in layers:
        number = numbers[k] if n == 0 else its_map if k == last_scene else number_of.get(layout)
        tile = tile or dots.get((attr, metatiles))
        if tile and number and number not in done:
            sheet = bytes([16, 16, *range(256)])
            Image.fromarray(lg.render_map(metatiles, sheet, tile, lg.map_palettes(game, number))).save(f"{out}/maps/tiles{number:02d}.png")
            done.add(number)
    return f"pictures of {len(done)} maps"


def portrait_names(files, folder, n=2):
    """For every scenario the picture of each face number, counted from 1; the pictures are numbered as in extract.py.
    And for every picture its own point x, y, which 0x06015358 puts at the place where a portrait is wanted."""
    entries = lg.archive(lg.Game(files, n).file("FACE.DAT"))
    done = {name[:3]: name[:-4] for name in os.listdir(folder)}
    seen, table, points = {}, {}, {}
    for k in range(0, len(entries) - 1, 2):
        offsets = lg.nested_offsets(entries[k]) or ()
        pictures = {}
        for q in sorted(set(offsets)):
            try:
                z = decompress(entries[k], q)[0]
            except (ValueError, IndexError):
                continue
            if lg.portrait(z) is not None:
                pictures[q] = done.get(f"{seen.setdefault(z, len(seen) + 1):03d}")
                if pictures[q]:
                    points[pictures[q]] = [z[516], z[517]]
        table[k // 2 + 1] = [pictures.get(q) for q in offsets[::FACES_PER_SLOT]]
    return table, points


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
    shutil.copyfile(f"{source}/translation-ko/movies.csv", f"{out}/text/movies.csv")                         # under the movies
    for path in glob.glob(f"{source}/translation-ko/extra/csv/*.csv"):       # 99_title.csv: the scenes outside the scenarios
        shutil.copyfile(path, f"{out}/text/scenario{os.path.basename(path).split('_')[0]}.csv")
    shutil.copyfile(f"{source}/other-art/pictures/{TITLE_PICTURE}.png", f"{out}/title.png")
    # from power-on to the title: made by other-art/src/start_up.py; the opening of I is that of OUT_DIR/lang1
    if os.path.isdir(f"{source}/other-art/start"):
        shutil.copytree(f"{source}/other-art/start", f"{out}/start", dirs_exist_ok=True)
        if os.path.exists(f"{out}/lang1/movies/17.ogv"):
            shutil.copyfile(f"{out}/lang1/movies/17.ogv", f"{out}/start/17.ogv")
    os.makedirs(f"{out}/backdrops", exist_ok=True)
    # behind the saved games and the settlement, the last pages, "the end" and the portraits beside the staff
    for name in ("00", "01", "02", "03", "04", "05", "13", "worldmap", "06", "07", "08", "09", *map(str, range(36, 68))):
        shutil.copyfile(f"{source}/other-art/pictures/{name}.png", f"{out}/backdrops/{name}.png")
    names, points = portrait_names(files, f"{source}/{dots}/png")
    for name, content in (("scenarios", names), ("points", points)):
        with open(f"{out}/portraits/{name}.json", "w") as f:
            json.dump(content, f)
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


def first(files, out, source):
    """Langrisser I: what it has of its own, and the pictures of II that it uses under other numbers."""
    print(original(files, out, 1))
    print(figures(files, out, 1))
    print(saturn_tiles(files, out, 1))
    if not source:
        return
    for folder in ("portraits/movement", "portraits/small", "units", "text", "stages", "audio", "movies"):
        os.makedirs(f"{out}/{folder}", exist_ok=True)

    # portraits: 57 of its own; the others are the same picture as one of II, eyes and mouth too
    folders = {1: f"{source}/portraits-lang1/dots", 2: f"{source}/portraits-lang2/dots"}
    with open(f"{folders[1]}/all_101.json") as f:
        table = json.load(f)
    small, moves, places = {}, {}, {}
    for n, folder in folders.items():
        with open(f"{folder}/movement/pieces.json") as f:
            places[n] = json.load(f)
    for name, x in table.items():
        folder, twin = folders[x["game"]], x["portrait"][:-4]
        shutil.copyfile(f"{folder}/png/{twin}.png", f"{out}/portraits/{name}.png")
        for path in glob.glob(f"{folder}/movement/{glob.escape(twin)}_*.png"):
            shutil.copyfile(path, f"{out}/portraits/movement/{name}{os.path.basename(path)[len(twin):]}")
        if twin in places[x["game"]]:
            moves[name] = {part: [p and p | {"file": name + p["file"][len(twin):]} for p in pieces or []]
                           for part, pieces in places[x["game"]][twin].items()}
        if x["small_face"]:
            small[name] = f"{name}.png"
            shutil.copyfile(f"{folder}/small_faces/{x['small_face']}", f"{out}/portraits/small/{name}.png")
    names, points = portrait_names(files, f"{out}/portraits", 1)
    for name, content in (("scenarios", names), ("points", points), ("movement/pieces", moves), ("small/small_faces", small)):
        with open(f"{out}/portraits/{name}.json", "w") as f:
            json.dump(content, f)

    # units: 51 of its own, 94 of II under numbers of II
    own, theirs = f"{source}/unit-sprites/lang1-new", f"{source}/unit-sprites/pc-saturn-feel/game_units"
    with open(f"{own}/same_as_lang2.json") as f:
        twins = {int(a): b for a, b in json.load(f).items()}
    with open(f"{theirs}/pieces.json") as f:
        places = json.load(f)
    with open(f"{own}/game_units/pieces.json") as f:
        pieces = json.load(f)
    mine = [int(os.path.basename(p)[:3]) for p in glob.glob(f"{own}/game_units/*.bin")]
    for n in mine:
        shutil.copyfile(f"{own}/game_units/{n:03d}.bin", f"{out}/units/{n:03d}.bin")
    for n, twin in twins.items():
        if n in mine or not os.path.exists(f"{theirs}/{twin:03d}.bin"):
            continue
        shutil.copyfile(f"{theirs}/{twin:03d}.bin", f"{out}/units/{n:03d}.bin")
        pieces |= {f"{n}:{key.split(':', 1)[1]}": place for key, place in places.items() if key.split(":", 1)[0] == str(twin)}
    with open(f"{out}/units/pieces.json", "w") as f:
        json.dump(pieces, f)

    for path in glob.glob(f"{source}/translation-ko-lang1/csv/*.csv") + [f"{source}/translation-ko-lang1/movies.csv"]:
        shutil.copyfile(path, f"{out}/text/{os.path.basename(path)}")
    shutil.copytree(f"{source}/hd2d-maps-lang1/stages", f"{out}/stages", dirs_exist_ok=True, copy_function=shutil.copyfile)
    for path in glob.glob(f"{source}/movie-remaster/lang1/ogv/*.ogv"):
        shutil.copyfile(path, f"{out}/movies/{os.path.basename(path)}")
    print(sounds_of(f"{source}/audio-lang1/langrisser1_audio.zip", f"{out}/audio"))
    print(f"{len(table)} portraits, {len(mine) + len(twins)} units, text, {len(os.listdir(f'{out}/stages'))} stages, movies")


def main():
    if sys.argv[1:2] == ["-1"] and len(sys.argv) in (4, 5):
        first(sys.argv[2], f"{sys.argv[3]}/lang1", sys.argv[4] if len(sys.argv) == 5 else None)
        return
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
