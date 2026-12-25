#!/usr/bin/env python3
"""Export the PC version for Windows and pack it with its data.

Writes OUT_1_게임.zip, OUT_2_영상.zip and OUT_3_소리.zip, to be unpacked in one place.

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
# the shared folder takes no file as large as the whole game
PARTS = {"1_게임": [], "2_영상": ["data/movies/"], "3_소리": ["data/audio/"]}
HOW = """랑그릿사 2 리마스터

1. 압축 파일 세 개(1_게임, 2_영상, 3_소리)를 모두 같은 곳에 풉니다. Langrisser2 폴더 하나로 합쳐집니다.
2. Langrisser2 폴더 안의 Langrisser2.exe를 실행합니다.

세 개를 다 풀지 않으면 영상이나 소리가 빠져 게임이 멈출 수 있습니다.
저장한 게임은 이 폴더가 아니라 윈도우 사용자 폴더에 남으므로, 새 판으로 바꿔도 없어지지 않습니다.
"""
NOT_FOR_PLAYERS = {"golden", "lang1"}       # recordings for the tests; Langrisser I has no screens yet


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
        with open(f"{work}/읽어보기.txt", "w", encoding="utf-8-sig", newline="\r\n") as f:
            f.write(HOW)
        others = [inner for inside in PARTS.values() for inner in inside]
        for part, inside in PARTS.items():
            name = f"{out.removesuffix('.zip')}_{part}.zip"
            with zipfile.ZipFile(name, "w", zipfile.ZIP_DEFLATED, compresslevel=4) as z:
                for folder, _, files in os.walk(work):
                    for file in files:
                        inner = os.path.relpath(os.path.join(folder, file), work)
                        if inner.startswith(tuple(inside)) if inside else not inner.startswith(tuple(others)):
                            z.write(os.path.join(work, inner), os.path.join(FOLDER, inner))
            print(f"{name}: {os.path.getsize(name) / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
