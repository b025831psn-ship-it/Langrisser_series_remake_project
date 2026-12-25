#!/usr/bin/env python3
"""Looks for texts that do not fit their place on the screen, and for letters the font does not have.

Usage: check_texts.py DATA_DIR        (pc/data)
Needs fontTools. The places are those of TalkWindow, StoryScreen and StatusBar, in dots of the 1600 x 900 screen.
"""
import csv
import glob
import os
import re
import sys

from fontTools.ttLib import TTFont

LARGE = 64
STORY = 1280 - 2 * 8                       # the text moves left as far as it must
TALK = 1600 * (.922 - .106) - 2 * 44       # inside the window's frame
LINES = {"dialogue": 4, "briefing": 8}


def pages(text):
    for page in text.split("[page]"):
        yield [re.sub(r"\[[^\]]*\]", "", re.sub(r"\[name\]", "엘윈", l)) for l in page.replace("[wait]", "").replace("[br]", "\n").strip("\n").split("\n")]


def main(folder):
    font = TTFont(f"{folder}/font/neodgm.ttf")
    glyphs, widths, em = font.getBestCmap(), font["hmtx"], font["head"].unitsPerEm
    width = lambda t: sum(widths[glyphs[ord(c)]][0] if ord(c) in glyphs else em for c in t) * LARGE / em
    for path in sorted(glob.glob(f"{folder}/text/*.csv")):
        name = os.path.basename(path)[:-4]
        for row in csv.DictReader(open(path, encoding="utf-8-sig")):
            if "block" not in row:          # the subtitles of the movies
                continue
            block, n, text = row["block"], int(row["index"]), row.get("ko") or ""
            missing = {c for c in re.sub(r"\[[^\]]*\]", "", text) if ord(c) not in glyphs and c not in "\n・"}
            if missing:
                print(f"{name} {block} {n + 1}: not in the font: {' '.join(sorted(missing))}")
            room = {"dialogue": TALK, "briefing": STORY}.get(block)
            if room is None:
                continue
            for i, lines in enumerate(pages(text)):
                for line in lines:
                    if width(line) > room:
                        print(f"{name} {block} {n + 1} page {i + 1}: {width(line) - room:.0f} dots too wide: {line}")
                if len(lines) + (block == "dialogue" and i == 0) > LINES[block]:
                    print(f"{name} {block} {n + 1} page {i + 1}: {len(lines)} lines")


if __name__ == "__main__":
    main(sys.argv[1])
