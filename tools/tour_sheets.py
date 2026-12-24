"""Joins the pictures of a tour (tools/tour.sh) into sheets of nine, each with its line from the log: tour_sheets.py FOLDER"""
import re
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ACROSS, DOWN, W, H, LINE = 3, 3, 640, 360, 20

folder = Path(sys.argv[1])
font_file = Path(__file__).parent.parent / "pc/Game/fonts"
fonts = sorted(font_file.glob("*.[ot]tf"))
font = ImageFont.truetype(str(fonts[0]), 15) if fonts else ImageFont.load_default()
labels = re.findall(r"^picture (\d+) (.*)$", (folder / "log.txt").read_text(errors="replace"), re.M)
for old in folder.glob("sheet*.jpg"):
    old.unlink()
for first in range(0, len(labels), ACROSS * DOWN):
    part = labels[first:first + ACROSS * DOWN]
    rows = -(-len(part) // ACROSS)
    sheet = Image.new("RGB", (ACROSS * W, rows * (H + LINE)), "black")
    draw = ImageDraw.Draw(sheet)
    for i, (number, label) in enumerate(part):
        x, y = i % ACROSS * W, i // ACROSS * (H + LINE)
        sheet.paste(Image.open(folder / f"{number}.png").convert("RGB").resize((W, H), Image.LANCZOS), (x, y + LINE))
        draw.text((x + 4, y), f"{folder.name} {number} {label}", "white", font)
    sheet.save(folder / f"sheet{first // (ACROSS * DOWN)}.jpg", quality=88)
