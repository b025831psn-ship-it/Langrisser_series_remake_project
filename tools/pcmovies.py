#!/usr/bin/env python3
"""Convert the remastered movies for the PC version.

Usage: pcmovies.py MOVIES_DIR SOUND_DIR OUT_DIR [NUMBER...] [--whole]
MOVIES_DIR holds NN_NAME.mp4, NN being the original's number of the movie, already in dots
(tools/moviedots.py). The pictures come from the PC-FX release, the sound is that of the Saturn, whose
game this is, from SOUND_DIR (NAME.mp4). OUT_DIR is pc/data/movies. Without numbers all that the game
plays are converted.
--whole keeps the logos of the PC-FX release in the opening.

Godot plays nothing but Ogg Theora, and takes its colours for BT.601 always.
"""
import glob
import os
import subprocess
import sys

PLAYED = [*range(6), *range(8, 17), 26]     # event command 30 (0x06026A18), 0 and 1 from the title
# seconds that the Saturn's sound begins after the PC-FX picture, measured by laying the loudness of both over each other
SOUND_LATER = {0: 2.84, 1: .12, 2: -.03, 3: .03, 4: -.04, 5: .02, 8: .06, 9: .07, 10: .09, 11: -.09, 12: .07, 13: .09, 14: .11, 15: .05,
               16: .46, 26: -.05}
# first and last picture where only the PC-FX release goes on: its opening begins with the logos of NEC and MASAYA and ends
# with "FX" and their names on the title. The Saturn's ends on the title before that and holds it while the music goes on.
PICTURES = 771743 / 51501                   # a second
KEPT = {0: (42, 1700)}
QUALITY = 8                                 # of 10; as large as the source, and no difference to be seen


def length(path):
    return float(subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path],
                                check=True, capture_output=True, text=True).stdout)


def main():
    whole = "--whole" in sys.argv
    if whole:
        sys.argv.remove("--whole")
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
        later, cut = SOUND_LATER[number], ""
        if number in KEPT and not whole:
            first, last = KEPT[number]
            later -= first / PICTURES
            cut = f"trim=start_frame={first}:end_frame={last + 1},setpts=PTS-STARTPTS,"
            shown = (last + 1 - first) / PICTURES
        else:
            shown = length(found[0])
        rest = length(sound) + later - shown    # the last picture stays until the sound is over
        if rest > 0:
            cut += f"tpad=stop_mode=clone:stop_duration={rest:.3f},"
        target, part = f"{out}/{number:02d}.ogv", f"{out}/{number:02d}.part.ogv"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", found[0], "-itsoffset", f"{later:.3f}", "-i", sound,
                        "-map", "0:v", "-map", "1:a", "-af", "aresample=async=1:first_pts=0",
                        "-vf", cut + "scale=in_color_matrix=bt709:in_range=tv:out_color_matrix=bt601:out_range=tv",
                        "-c:v", "libtheora", "-q:v", str(QUALITY), "-g", "64", "-pix_fmt", "yuv420p",
                        "-c:a", "libvorbis", "-q:a", "5", part], check=True)
        os.replace(part, target)
        print(f"{number:02d}: {os.path.getsize(target) / 1e6:.0f} MB")


if __name__ == "__main__":
    main()
