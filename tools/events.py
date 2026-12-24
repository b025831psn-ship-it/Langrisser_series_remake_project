#!/usr/bin/env python3
"""Turn the event scripts of SCEN.DAT into readable text.

Usage: events.py FILES_DIR OUT_DIR
FILES_DIR is the output of `disc.py extract` for track 1. One text file is
written per scenario. See docs/FORMATS.md for the format.
"""
import os
import struct
import sys

import lgdata as lg

# Command lengths, opcode included. 0x27 is variable. Read from the handlers
# of each game's program. 14 and 15 never return; 0F and 55 set no length in
# the program and never occur, so 1 is only the sensible value.
# event_model.py holds the exact effect of every command of part II.
LENGTH = {
    0x00: 4, 0x01: 2, 0x02: 6, 0x03: 2, 0x04: 4, 0x05: 4, 0x06: 4, 0x07: 4, 0x08: 3, 0x09: 4, 0x0A: 4,
    0x0B: 3, 0x0C: 3, 0x0D: 4, 0x0E: 2, 0x0F: 1, 0x10: 4, 0x11: 3, 0x12: 3, 0x13: 1, 0x14: 2, 0x15: 1,
    0x16: 3, 0x17: 3, 0x18: 1, 0x19: 4, 0x1A: 4, 0x1B: 1, 0x1C: 2, 0x1D: 8, 0x1E: 2, 0x1F: 5, 0x20: 5,
    0x21: 4, 0x22: 4, 0x23: 2, 0x24: 4, 0x25: 4, 0x26: 6, 0x28: 1, 0x29: 4, 0x2A: 9, 0x2B: 5, 0x2C: 6,
    0x2D: 1, 0x2E: 3, 0x2F: 1, 0x30: 2, 0x31: 1, 0x32: 2, 0x33: 13, 0x34: 2, 0x35: 1, 0x36: 4, 0x37: 3,
    0x38: 2, 0x39: 1, 0x3A: 3, 0x3B: 2, 0x3C: 4, 0x3D: 2, 0x3E: 3, 0x3F: 4, 0x40: 3, 0x41: 1, 0x42: 4,
    0x43: 12, 0x44: 3, 0x45: 2, 0x46: 2, 0x47: 3, 0x48: 2, 0x49: 3, 0x4A: 3, 0x4B: 2, 0x4C: 2, 0x4D: 1,
    0x4E: 3, 0x4F: 1, 0x50: 2, 0x51: 3, 0x52: 2, 0x53: 4, 0x54: 3, 0x55: 1, 0x56: 1,
}
LENGTH_1 = {**LENGTH, 0x41: 4, 0x47: 2, 0x48: 1, 0x50: 1, 0x53: 2, 0x57: 2}
# Commands that mean something else in part I (docs/LANG1.md).
ONLY_1 = {0x41: "화면 밝게", 0x44: "아무 일도 하지 않음", 0x47: "석화", 0x48: "화면 흔들기", 0x50: "유닛 자리 0~8 숨기고 상태 기억",
          0x53: "여신의 질문 화면", 0x56: "모든 석화 풀기", 0x57: "용병 모두 떠남"}
# Where a command keeps its little-endian jump targets, opcode at 0.
JUMPS = {0x04: (2,), 0x05: (2,), 0x06: (2,), 0x07: (2,), 0x09: (2,), 0x0A: (2,), 0x16: (1,), 0x17: (1,),
         0x19: (2,), 0x1A: (2,), 0x1D: (6,), 0x29: (2,), 0x2A: (7,), 0x2B: (3,), 0x2C: (4,), 0x43: (8, 10)}
JUMP, CALL, RETURN, END = 0x16, 0x17, 0x18, 0xFF
CURRENT = 0x79              # stands for the unit that triggered the event
SIDES = {0xF0: "아군 지휘관", 0xF1: "아군 유닛", 0xF2: "적 지휘관", 0xF3: "적 유닛"}
PHASES = {1: "아군", 4: "적군"}
FIELDS = {3: "HP", 72: "첫 장비", 73: "둘째 장비", 74: "마법 내성", 75: "행동 유형", 76: "AI 표시", 77: "소속", 78: "AI 공격 목표",
          79: "AI 목표 x", 80: "AI 목표 y", 81: "AI 상대 유닛", 82: "AI 거리", 83: "AT", 84: "DF", 85: "이동력", 86: "MP",
          87: "최대 MP", 88: "마법 확률", 89: "레벨", 90: "경험치"}
RECORD = {1: "클래스", 2: "MP", 4: "AT", 5: "DF", 6: "고용 가능한 용병 수", 7: "A 수정", 8: "D 수정", 9: "이동력"}
FACING = {0xF4: "위", 0xF5: "아래", 0xF6: "왼쪽", 0xF7: "오른쪽"}


def u16(data, p):
    return struct.unpack_from("<H", data, p)[0]


def conditions(e):
    """(table, record without its address, script address) for tables 0 to 4."""
    out = []
    for table, p in enumerate(struct.unpack_from("<5H", e)):
        while e[p] != 0xFF:
            size = (6, 8, 0, 10, 6)[table]
            if table == 2:
                size = 8 if e[p + 1] == 0xFF else 4 + e[p + 1]
            out.append((table, e[p:p + size - 2], u16(e, p + size - 2)))
            p += size
    return out


def opening(e):
    return u16(e, u16(e, 10))


def disassemble(e, length=LENGTH):
    """Follow every script from its entry points: {address: command bytes}."""
    todo = [opening(e)] + [t[2] for t in conditions(e)]
    seen = {}
    while todo:
        p = todo.pop()
        while p not in seen:
            op = e[p]
            if op == END:
                seen[p] = e[p:p + 1]
                break
            n = 5 + e[p + 2] if op == 0x27 else length[op]
            seen[p] = e[p:p + n]
            todo += targets(seen[p])
            if op in (JUMP, RETURN):
                break
            p += n
    return seen


def targets(c):
    if c[0] == 0x27:
        return [u16(c, len(c) - 2)]
    return [u16(c, k) for k in JUMPS.get(c[0], ())]


class Printer:
    def __init__(self, game, blocks):
        self.game = game
        self.names = [lg.decode_text(s) for s in blocks[1]]
        self.items = [lg.decode_text(s) for s in blocks[2]]
        self.classes = [lg.decode_text(s, blocks[4], blocks[1]) for s in blocks[3][lg.CLASS_NAME_BASE:]]
        self.spells = [lg.decode_text(s) for s in blocks[0][lg.SPELL_NAME_BASE:]]
        self.lines = [lg.decode_text(s, blocks[4], blocks[1]) for s in blocks[5]]

    def klass(self, n):
        return f"{self.classes[n]}#{n:02X}"

    def unit(self, n):
        if n == CURRENT:
            return "(해당 유닛)"
        if n == 0:
            return "해설"
        if n == 0xF3:
            return "(적 전체)"
        name = lg.unit_name(self.game, self.names, n)
        return f"{name or '?'}#{n:02X}"

    def line(self, n):
        return f"「{self.lines[n - 1]}」" if 0 < n <= len(self.lines) else f"[대사 {n}]"

    def item(self, n):
        return f"{self.items[n - 1] if 0 < n <= len(self.items) else '없음'}#{n:02X}"

    def condition(self, table, r):
        u = self.unit
        if table == 0:
            if r[1] == 0xFF:
                return "아무 유닛 행동 시작"
            return f"{u(r[1])} 행동 시작" + (f", {r[2]}턴" if r[2] else "")
        if table == 1:
            return f"전투 직전: {self.pair(r[1], r[2])} 대 {self.pair(r[3], r[4])}"
        if table == 2:
            if r[1] == 0xFF:
                return f"전투 뒤(결과와 관계없이): {self.pair(r[2], r[3])} 대 {self.pair(r[4], r[5])}"
            who = [u(x) for x in r[2:] if x]
            return ("모두 쓰러짐: " if len(who) > 1 else "쓰러짐: ") + ", ".join(who)
        if table == 3:
            if r[1] in SIDES:
                return f"{SIDES[r[1]]} 진입: ({r[4]},{r[5]})~({r[6]},{r[7]})"
            if r[2]:
                return f"{u(r[1])} 와 {u(r[2])} 의 거리 {r[3]} 이내"
            return f"{u(r[1])} 진입: ({r[4]},{r[5]})~({r[6]},{r[7]})"
        turn = u16(r, 2)
        return f"{PHASES.get(r[1], r[1])} 차례 시작" + (f", {turn}턴" if turn else ", 매 턴")

    def pair(self, who, mode):
        """Mode FF means everybody except this unit, any other value this unit alone."""
        if who == 0xFF:
            return "누구든"
        return f"{self.unit(who)} 외의 누구든" if mode == 0xFF else self.unit(who)

    def command(self, c):
        op, a, u = c[0], c[1:], self.unit
        at = [f"L{t:04X}" for t in targets(c)]
        if self.game.n == 1 and op in ONLY_1:
            more = u(a[0]) if op in (0x47, 0x57) else " ".join(str(x) for x in a) if op == 0x41 else ""
            return f"{ONLY_1[op]} {more}".strip()
        if op == 0x00:
            if a[0] == 0xFD:
                return "커서 숨기기" if a[1] else "커서 보이기"
            return f"화면 바로 이동 ({a[1]},{a[2]})" if a[0] == 0xFE else f"커서 이동 " + (f"({a[1]},{a[2]})" if a[0] == 0xFF else u(a[0]))
        if op == 0x02:
            return f"대사 {u(a[0])} {self.line(a[4])}"
        if op == 0x03:
            return f"아이템 획득 {self.item(a[0])}"
        if op in (0x04, 0x05):
            return f"{u(a[0])} 이(가) 맵에 {'없으면' if op == 4 else '있으면'} {at[0]}"
        if op in (0x06, 0x07, 0x09, 0x0A):
            kind = "진행" if op < 8 else "이야기"
            return f"{kind} 플래그 {a[0]:02X} 이(가) {'꺼져' if op in (6, 9) else '켜져'} 있으면 {at[0]}"
        if op in (0x08, 0x0B):
            return f"{'진행' if op == 8 else '이야기'} 플래그 {a[1]:02X} {'끄기' if a[0] else '켜기'}"
        if op == 0x0C:
            return f"{'아군' if a[0] == 1 else '적군'} 차례 배경음악 {a[1]}"
        if op in (0x0D, 0x36):
            where = "" if a[1] == 0xFF else f" ({a[1]},{a[2]})"
            return f"등장{'(용병 포함)' if op == 0x0D else ''} {u(a[0])}{where}"
        if op == 0x0E:
            return f"퇴장 {u(a[0])}"
        if op == 0x10:
            return f"설정 {u(a[0])} {FIELDS.get(a[1], a[1])} = {self.item(a[2]) if a[1] in (72, 73) and a[2] else a[2]}"
        if op in (0x11, 0x12):
            return f"AI 표시 {u(a[0])} {a[1]:02X} {'켜기' if op == 0x11 else '끄기'}"
        if op == 0x14:
            return f"시나리오 클리어, 다음 {a[0]}"
        if op == 0x15:
            return "게임 오버"
        if op == JUMP:
            return f"이동 {at[0]}"
        if op == CALL:
            return f"부르기 {at[0]}"
        if op == RETURN:
            return "돌아가기"
        if op == 0x1D:
            return f"선택 {u(a[0])} {self.line(a[4])} 두 번째 답이면 {at[0]}"
        if op == 0x1E:
            return f"용병 등장 {u(a[0])}"
        if op == 0x21:
            return f"지형 바꾸기 ({a[0]},{a[1]}) = {a[2]:02X}"
        if op == 0x24:
            return f"경험치 {u(a[0])} +{u16(a, 1)}"
        if op == 0x26:
            return f"텔레포트 {u(a[0])} 가 {u(a[1])} 을(를) " + {0: "사라지게 함", 1: "옮기는 연출만", 2: f"({a[3]},{a[4]}) 에 나타나게 함"}.get(a[2], "?")
        if op == 0x27:
            return f"{', '.join(u(x) for x in a[2:2 + a[1]] if x != 0xFF)} 중 하나라도 맵에 없으면 {at[0]}"
        if op == 0x2A:
            taken = " (있으면 그 아이템을 없앰)" if self.game.n == 1 else ""
            return f"{self.item(a[0])} 을(를) 첫 장비로 낀 진영 {a[1]} 지휘관이 ({a[2]},{a[3]})~({a[4]},{a[5]}) 에 없으면 {at[0]}, 있으면 그 지휘관이 해당 유닛{taken}"
        if op == 0x2B:
            return f"해당 유닛이 {u(a[1])} {'이면' if a[0] else '이(가) 아니면'} {at[0]}"
        if op == 0x2C:
            return f"{u(a[0])} {FIELDS.get(a[1], a[1])} 이(가) {a[2]} 아니면 {at[0]}"
        if op == 0x2E:
            return f"유닛 교체 {u(a[0])} 를 {u(a[1])} (으)로"
        if op == 0x30:
            return f"동영상 {a[0]}" + ("" if self.game.n == 1 or a[0] < 6 or 7 < a[0] < 17 or a[0] == 26 else " (재생하지 않는 번호)")
        if op == 0x33:
            return "음성 준비 " + " ".join(str(u16(a, i)) for i in range(0, 12, 2) if u16(a, i) != 0xFFFF)
        if op == 0x37:
            return f"숨기기 {u(a[0])} {'용병만' if a[1] else '부대 전체'}"
        if op == 0x3A:
            return f"진영 바꾸기 {u(a[0])} = {a[1]}" if a[1] else f"원래 진영으로 {u(a[0])}"
        if op == 0x3B:
            return f"효과음 {a[0]}"
        if op == 0x3E:
            return f"방향 {u(a[0])} {FACING.get(a[1]) or u(a[1]) + ' 쪽'}"
        if op == 0x3F:
            return f"걷기 {u(a[0])} " + ("원래 자리" if a[1] == 0xFF else f"({a[1]},{a[2]})")
        if op == 0x40:
            return f"해당 유닛 {FIELDS.get(a[0], a[0])} +{a[1]}"
        if op == 0x43:
            opts = " / ".join(self.line(x) for x in a[4:7])
            return f"세 갈래 선택 {opts}, 2번 {at[0]}, 3번 {at[1]}"
        if op == 0x46:
            return f"대기 {a[0] + 1}프레임"
        if op == 0x47:
            return f"맵 바꾸기 {a[0]}, 묶음 {a[1]}"
        if text := self.command_same(op, a, at):
            return text
        if op == END:
            return "끝"
        return {0x13: "쓰러진 유닛 처리", 0x28: "유닛 다시 그리기"}.get(op) or f"명령 {op:02X} {a.hex(' ')}".strip() + (
            f" -> {at[0]}" if at else "")

    def command_same(self, op, a, at):
        """More commands whose handlers are the same code in both parts."""
        u = self.unit
        if op == 0x1F:
            return f"가려진 칸을 맵 그림으로 되돌리기 ({a[0]},{a[1]})-({a[2]},{a[3]})"
        if op == 0x20:
            return "진행 플래그 " + ", ".join(f"{x:02X}" for x in a[:4]) + " 가운데 하나를 무작위로 켜기"
        if op == 0x22:
            return f"불 번지기, {a[2]}턴이 되기 전까지만"
        if op == 0x23:
            return f"화면을 하얗게, {(a[0] - 1) * 4 + 1}프레임" if a[0] else "화면 색 되돌리기"
        if op == 0x29:
            return f"해당 유닛의 상태 0x100이 {a[0]} 이(가) 아니면 {at[0]}"
        if op in (0x32, 0x38):
            return f"화면 {'어둡게' if op == 0x32 and a[0] else '밝게'} {a[0] or 4}"
        if op == 0x34:
            return f"자리 기억 {u(a[0])}"
        if op == 0x3C:
            return f"음성 {u16(a, 0)}" + (", 끝까지 기다림" if a[2] else "")
        if op == 0x3D:
            return "화면이 커서를 따라가기" if a[0] else "화면은 두고 커서만 옮기기"
        if op == 0x42:
            return (f"화면 어둡게 {a[0]} {a[1]} {a[2]}" if self.game.n == 1 else "화면의 한 층을 어둡게") if a[0] else "화면 색조 되돌리기"
        if op == 0x51 or op in (0x44, 0x54) and self.game.n + (op == 0x54) > 1:
            return f"{'실제 전투' if op == 0x51 else '마법 ' + self.spells[1 if op == 0x44 else 2]} {u(a[0])} 가 {u(a[1])} 에게"
        if op in (0x25, 0x53) and len(a) == 3:
            return f"마법 {self.spells[3 if op == 0x25 else 4]} {u(a[0])} 가 ({a[1]},{a[2]}) 에"
        if op == 0x45:
            return f"되살리기(맵에는 아직 없음) {u(a[0])}"
        if op == 0x4A:
            return f"주인공 {RECORD.get(a[0], a[0])} {a[1] - 256 if a[1] > 127 else a[1]:+}"
        if op == 0x49:
            return f"주인공 {RECORD.get(a[0], a[0])} = {self.klass(a[1]) if a[0] == 1 else a[1]}"
        if op == 0x4B:
            return f"주인공이 고용할 수 있는 용병 추가 {self.klass(a[0])}"
        if op == 0x4C:
            return f"주인공이 배운 마법 추가 {self.spells[a[0]]}"
        if op == 0x48 and a:
            return "여신의 질문 화면"
        if op == 0x50 and a:
            return f"맵 색 바꾸기 {a[0]}"
        if op == 0x52:
            return f"이야기 창 {a[0]}"
        if op == 0x4E:
            return f"돈 +{u16(a, 0) * 10}P"
        return {0x2D: "홀리 로드를 상대가 빼앗음", 0x2F: "다리 무너뜨리기", 0x31: "랑그릿사 봉인 풀기", 0x35: "기억한 자리로 되돌리기",
                0x39: "맵 비우기", 0x4F: "클리어 연출과 클리어 경험치", 0x41: "화면 흔들기", 0x56: "유닛 자리 0~7 숨기고 상태 기억"}.get(op)


def listing(game, e, blocks):
    length = LENGTH if game.n == 2 else LENGTH_1
    pr, seen = Printer(game, blocks), disassemble(e, length)
    entry = {opening(e): ["시나리오 시작"]}
    for table, record, target in conditions(e):
        entry.setdefault(target, []).append(pr.condition(table, record))
    labels = {t for c in seen.values() for t in targets(c)}
    out, end = [], None
    for p in sorted(seen):
        if p in entry:
            out += [""] + [f"== {x}" for x in entry[p]]
        elif end is not None and p != end:
            out.append("")
        if p in labels:
            out.append(f"L{p:04X}:")
        out.append("    " + pr.command(seen[p]))
        end = p + len(seen[p])
    return "\n".join(out).strip() + "\n"


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    root, out = sys.argv[1:]
    for n in (1, 2):
        game = lg.Game(root, n)
        os.makedirs(f"{out}/lang{n}", exist_ok=True)
        done, failed = 0, []
        entries = list(enumerate(lg.archive(game.file("SCEN.DAT"))))
        # part I: entry 20 holds the opening questions (21) and, as its section 3, the lesson after them (22)
        # part II: entry 98 holds the opening questions (99) and, as its section 3, the lesson after them (100);
        # 100 to 106 are scenes that are only watched
        todo = entries[:lg.SCENARIOS[n]]
        if n == 1:
            todo += [entries[20], (21, entries[20][1])]
        else:
            todo += [entries[98], (99, entries[98][1])] + entries[100:107]
        for i, x in todo:
            sc = lg.Scenario(x)
            try:
                blocks = sc.text()
                if (n, i) in ((1, 21), (2, 99)):       # its lines are in block 6
                    text = listing(game, sc.unpack(3), blocks[:5] + [blocks[6]])
                else:
                    text = listing(game, sc.unpack(0), blocks)
            except (KeyError, IndexError, struct.error) as err:
                failed.append(f"{i + 1} ({type(err).__name__} {err})")
                continue
            with open(f"{out}/lang{n}/{i + 1:02d}.txt", "w", encoding="utf-8") as f:
                f.write(text)
            done += 1
        print(f"lang{n}: {done} scenarios" + (f", failed: {', '.join(failed)}" if failed else ""))


if __name__ == "__main__":
    main()
