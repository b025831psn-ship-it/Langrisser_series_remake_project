#!/usr/bin/env python3
"""Export the PC version for Windows and pack it with its data.

Usage: pcpack.py OUT.zip all|SCENARIO...
All effects are packed, but music and voices only of the scenarios that are named, or everything with "all". Needs godot with its export
templates; run it anywhere, the paths are taken from this file.
"""
import csv
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

PC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "pc")
FOLDER = "Langrisser2"
ANYWHERE = {0, 21, 22, 26, 31, 33}          # settlement, preparation, story, cleared (two), title
NOT_FOR_PLAYERS = {"golden"}                # recordings for the tests


def rows(name):
    with open(f"{PC}/data/audio/{name}", encoding="utf-8-sig") as f:
        return list(csv.reader(f))[1:]


def sounds(scenarios):
    """Files of music and voices that the scenarios use."""
    music = set(ANYWHERE)
    for row in rows("시나리오별_소리.csv"):
        if row[0] in scenarios:
            music |= {int(row[2]), int(row[3])} | {int(n) for n in re.findall(r"[아적]군 (\d+)", row[4])}
    voices = {row[1] for row in rows("음성.csv") if scenarios & set(re.findall(r"\d+", row[6]))}
    return {f"music/m{n:02d}.ogg" for n in music} | {f"voice/{v}" for v in voices}


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    out, chosen = os.path.abspath(sys.argv[1]), None if sys.argv[2] == "all" else sounds(set(sys.argv[2:]))
    with tempfile.TemporaryDirectory() as work:
        subprocess.run(["godot", "--headless", "--path", f"{PC}/Game", "--export-release", "Windows Desktop", f"{work}/{FOLDER}.exe"],
                       check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        if not os.path.isdir(f"{work}/data_Game_windows_x86_64"):
            sys.exit("the program part is missing: is Game.sln there?")
        shutil.copytree(f"{PC}/data", f"{work}/data", ignore=lambda folder, names: NOT_FOR_PLAYERS & set(names))
        for folder in (f"{work}/data/audio", f"{work}/data/audio/pcfx"):
            for kind in ("music", "voice"):
                for name in os.listdir(f"{folder}/{kind}") if os.path.isdir(f"{folder}/{kind}") else []:
                    if chosen is not None and f"{kind}/{name}" not in chosen:
                        os.remove(f"{folder}/{kind}/{name}")
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=4) as z:
            for folder, _, names in os.walk(work):
                for name in names:
                    path = os.path.join(folder, name)
                    z.write(path, os.path.join(FOLDER, os.path.relpath(path, work)))
    print(f"{out}: {os.path.getsize(out) / 1e6:.0f} MB, {"all" if chosen is None else len(chosen)} pieces of music and voices")


if __name__ == "__main__":
    main()
