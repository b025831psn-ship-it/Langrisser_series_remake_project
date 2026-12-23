#!/usr/bin/env python3
"""Convert the remastered movies for the PC version.

Usage: pcmovies.py MOVIES_DIR OUT_DIR [NUMBER...]
MOVIES_DIR holds NN_NAME.mp4, NN being the original's number of the movie; OUT_DIR is pc/data/movies. Without numbers
all that the game plays are converted. Godot plays nothing but Ogg Theora, and takes its colours for BT.601 always.
"""
import glob
import os
import subprocess
import sys

PLAYED = [*range(6), *range(8, 17), 26]     # event command 30 (0x06026A18), 0 and 1 from the title
QUALITY = 8                                 # of 10; as large as the source, and no difference to be seen


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    source, out = sys.argv[1:3]
    os.makedirs(out, exist_ok=True)
    for number in map(int, sys.argv[3:] or PLAYED):
        found = glob.glob(f"{source}/{number:02d}_*.mp4")
        if not found:
            print(f"{number:02d}: not there")
            continue
        target, part = f"{out}/{number:02d}.ogv", f"{out}/{number:02d}.part.ogv"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", found[0],
                        "-vf", "scale=in_color_matrix=bt709:in_range=tv:out_color_matrix=bt601:out_range=tv",
                        "-c:v", "libtheora", "-q:v", str(QUALITY), "-g", "64", "-pix_fmt", "yuv420p",
                        "-c:a", "libvorbis", "-q:a", "5", part], check=True)
        os.replace(part, target)
        print(f"{number:02d}: {os.path.getsize(target) / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
