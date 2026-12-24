"""The staff of the ending in Korean: roles, headings and the names of the characters are drawn anew into the disc's own
picture; the names of people and companies stay as they are.

    python3 tools/staff_ko.py FONT.ttf pc/data/screen/staff.png OUT.png

FONT is NanumMyeongjo-Bold (Open Font License, github.com/google/fonts). The input must be the disc's picture, as
tools/pcdata.py writes it."""
import sys

from PIL import Image, ImageDraw, ImageFont

BOTH, ONE, TWO = "랑그릿사 I·II", "랑그릿사 I", "랑그릿사 II"
# the picture's lines of text, counted from the top; those left out stay Japanese
LINES = {
    0: BOTH, 1: "<캐스트>", 2: ONE, 3: "레딘", 5: "크리스", 7: "나암", 9: "볼코프", 11: "제시카", 13: "테일러", 15: "알버트",
    17: "호킹", 19: "손", 21: "일자크", 23: "카오스", 25: "보젤", 27: "랜스", 29: "디고스", 31: "제르드", 33: "레티시아", 35: "라이아스",
    37: TWO, 38: "엘윈", 40: "리아나 (라나)", 42: "쉐리", 44: "헤인", 46: "제시카", 48: "레스터", 50: "키스", 52: "로렌", 54: "스코트",
    56: "아론", 58: "베른하르트", 60: "레온", 62: "레아드", 64: "에그베르트", 66: "발가스", 68: "에리자", 70: "이멜다", 72: "보젤",
    74: "카오스", 76: "루시리스", 78: "로우가", 80: "소니아", 82: "발드", 84: "파이어스", 86: "에스트", 88: "오스트", 90: "모건",
    92: "카미라", 94: "사제", 96: "몬스터",
    98: "<녹음 스태프>", 99: "디렉터", 102: "애니메이션 효과", 105: "엔지니어", 109: "녹음 스튜디오", 113: "어시스턴트",
    116: "<애니메이션", 117: "스태프>", 118: ONE, 119: "애니메이션 제작", 121: "콘티·연출", 122: "·작화 감독", 124: "원화", 129: "동화",
    132: "미술", 136: TWO, 137: "연출", 139: "콘티", 142: "작화 감독", 144: "원화", 150: "동화 검수", 152: "동화·채색", 155: "색 지정",
    157: "특수 효과", 159: "미술 감독", 161: "배경", 163: "촬영 감독", 165: "편집", 167: "진행", 170: "제작", 174: "제작 협력",
    177: "애니메이션 제작",
    179: "<스태프>", 180: "메인 프로그램", 182: "테크니컬", 183: "어드바이저", 185: "시나리오", 187: "시나리오 보조", 190: "기획",
    192: "기획 보조", 194: "메인 그래픽", 197: "그래픽", 202: "사운드", 203: "프로듀서", 206: "사운드", 207: "디렉션", 210: "음악",
    215: "디지털 음성", 219: "영업", 222: "판촉", 224: "홍보", 226: "캐릭터", 227: "디자인", 229: "디렉터", 233: "프로듀서",
    235: "제작", 236: "발매원",
}
ENDS = {235: 44, 236: 60}                                   # what follows in the same line is a company's name
COUNT, HEIGHT, SIZE, FINER = 238, 13, 12, 8


def rows(alpha):
    """(first, last, left) of every line of text."""
    found, start = [], None
    for y in range(alpha.height + 1):
        box = alpha.crop((0, y, alpha.width, y + 1)).getbbox() if y < alpha.height else None
        if box and start is None:
            start, left = y, box[0]
        elif box:
            left = min(left, box[0])
        elif start is not None:
            found.append((start, y - 1, left))
            start = None
    return found


def draw(font, text, colours):
    """The text in the picture's own colours: the thinner a dot is covered, the darker it is."""
    font = ImageFont.truetype(font, SIZE * FINER)
    x0, _, x1, _ = font.getbbox(text)
    fine = Image.new("L", (x1 - x0 + FINER, HEIGHT * FINER))
    ImageDraw.Draw(fine).text((-x0, HEIGHT * FINER * .87), text, 255, font=font, anchor="ls")
    dots = fine.resize((-(-fine.width // FINER), HEIGHT), Image.BOX)
    result = Image.new("RGBA", dots.size)
    result.putdata([colours[min(len(colours) - 1, (v - 28) * len(colours) // 170)] if v >= 28 else (0, 0, 0, 0) for v in dots.tobytes()])
    return result


def main(font, source, out):
    image = Image.open(source).convert("RGBA")
    found = rows(image.getchannel("A"))
    if len(found) != COUNT:
        sys.exit(f"{len(found)} lines of text instead of {COUNT}: not the disc's picture")
    colours = sorted({c for _, c in image.getcolors() if c[3]}, key=sum)
    for n, text in LINES.items():
        first, last, left = found[n]
        words = draw(font, text, colours)
        if left + words.width > ENDS.get(n, image.width):
            sys.exit(f"too wide: {text}")
        image.paste((0, 0, 0, 0), (0, first, ENDS.get(n, image.width), last + 1))
        image.alpha_composite(words, (left, first + (last + 1 - first - HEIGHT) // 2))
    image.save(out)


if __name__ == "__main__":
    main(*sys.argv[1:])
