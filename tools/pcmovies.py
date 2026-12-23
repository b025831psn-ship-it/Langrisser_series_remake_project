#!/usr/bin/env python3
"""Convert the remastered movies for the PC version.

Usage: pcmovies.py MOVIES_DIR SOUND_DIR OUT_DIR [NUMBER...]
MOVIES_DIR holds NN_NAME.mp4, NN being the original's number of the movie. The pictures come from the
PC-FX release; its sound has bangs and is up to four times too quiet, so the Saturn's is laid under them from
SOUND_DIR (NAME.mp4). OUT_DIR is pc/data/movies. Without numbers all that the game plays are converted.
Godot plays nothing but Ogg Theora, and takes its colours for BT.601 always.
"""
import glob
import os
import subprocess
import sys

PLAYED = [*range(6), *range(8, 17), 26]     # event command 30 (0x06026A18), 0 and 1 from the title
# seconds that the Saturn's sound begins after the PC-FX picture, measured by laying the loudness of both over each other
SOUND_LATER = {0: 2.84, 1: .12, 2: -.03}
QUALITY = 8                                 # of 10; as large as the source, and no difference to be seen


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    source, sounds, out = sys.argv[1:4]
    os.makedirs(out, exist_ok=True)
    for number in map(int, sys.argv[4:] or PLAYED):
        found = glob.glob(f"{source}/{number:02d}_*.mp4")
        if not found:
            print(f"{number:02d}: not there")
            continue
        if number not in SOUND_LATER:
            print(f"{number:02d}: how the Saturn's sound lies under it has not been measured yet")
            continue
        sound = f"{sounds}/{os.path.basename(found[0])[3:]}"
        target, part = f"{out}/{number:02d}.ogv", f"{out}/{number:02d}.part.ogv"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", found[0], "-itsoffset", str(SOUND_LATER[number]), "-i", sound,
                        "-map", "0:v", "-map", "1:a", "-af", "aresample=async=1:first_pts=0",
                        "-vf", "scale=in_color_matrix=bt709:in_range=tv:out_color_matrix=bt601:out_range=tv",
                        "-c:v", "libtheora", "-q:v", str(QUALITY), "-g", "64", "-pix_fmt", "yuv420p",
                        "-c:a", "libvorbis", "-q:a", "5", part], check=True)
        os.replace(part, target)
        print(f"{number:02d}: {os.path.getsize(target) / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
