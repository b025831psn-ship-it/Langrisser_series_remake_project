#!/usr/bin/env python3
"""Cases for the tests of the PC version's events (pc/Rules.Tests/EventTests.cs), made with the Python models.

Usage: LANG_FILES=FILES_DIR golden_events.py OUT_DIR [CASES]
FILES_DIR is the output of `disc.py extract`. CASES (default 1) multiplies the number of random cases.
Writes OUT_DIR/events.bin.gz. The models themselves are checked against the original by verify/check_events.py, whose way of
drawing battlefields is repeated here without the emulator. The file holds data of the game: it must not go into git.

A case: kind, what is undefined (1), scenario, then four lists with a 16 bit length: arguments, answers, conditions that came
true, event section (empty = that of the scenario); then the state before, and the state after XOR the one before.
"""
import gzip
import random
import struct
import sys

import event_model as M
import events as ev
import lgdata as lg
import rule_model as R
from level_model import s8
from summon_model import cells

CHECK, COMMAND, LEVELS, FIGHT, LOOT, CLEAR, GIVE, CREATE, HIDE, CLEAR_EXP, RESULT, SAVE_HEROES, NEW_GAME = range(13)
SCENARIOS = [*range(1, 99), *range(102, 107)]
ENTRIES = lg.archive(M.g.file("SCEN.DAT"))
C = M.C
LEADERS = [c for c in range(1, 0x77) if any(C[c][3:9])]
SOLDIERS = [c for c in range(0x77, 0xBC) if any(C[c][4:7])]
TREASURES = {8, 9, 13, 14, 15, 18, 19}
KEPT = 24
ALL_UNITS, SCRIPT, NOTHING = 20, 3000, 3990


class Ask:
    """Draws the answers of the player and notes them as the tests give them: rows of a list, not places."""

    def __init__(self, rng):
        self.rng, self.log = rng, []

    def note(self, v):
        self.log.append(v)
        return v

    def second_of_two(self):
        return self.note(self.rng.randrange(2))

    def of_three(self):
        return self.note(self.rng.randrange(3))

    def change(self, a, b):
        return a if b == 255 else (a, b)[self.note(self.rng.randrange(2))]

    def discard(self):
        bag = self.world.save[M.BAG:]
        rows = [] if self.item in TREASURES else [None]
        rows += [i for i in range(40) if bag[4 * i] not in TREASURES and bag[4 * i + 1] == 255]
        if not rows:
            return None
        row = self.note(self.rng.randrange(len(rows)))
        return rows[row] if row else None       # original bug: the first row always means the new item

    def fight(self, m):
        for i in (m.cur, m.target):
            m.u[i][3] = self.note(self.rng.choice([0, m.u[i][3], self.rng.randint(0, m.u[i][3])]))


class World(M.World):
    layer = 0

    def give(self, n):
        self.ask.item, self.ask.world = n, self
        super().give(n)


class Scenario:
    def __init__(self, n):
        self.n, s = n, lg.Scenario(ENTRIES[n - 1])
        self.event = s.unpack(0)
        self.placed = s.unpack(1)
        self.maps = {}
        for k in range(8):
            if 3 + 5 * k + 2 < len(s.offs) and s.offs[3 + 5 * k]:
                try:
                    attr, layout = s.unpack(3 + 5 * k), s.unpack(5 + 5 * k)
                except (ValueError, IndexError):
                    break
                if len(attr) != 512:
                    break
                self.maps[k] = attr[::2], layout[:2 + layout[0] * layout[1]]
        self.records = lg.placements(self.placed)
        self.rows = ev.conditions(self.event)
        self.map_changes = sorted({(c[1], c[2]) for c in ev.disassemble(self.event).values() if c[0] == 0x47})


def world(s, units, save, ask, section=None, layer=0):
    attr, layout = s.maps[layer]
    w, h = layout[:2]
    tile = bytearray(layout[2:]) + bytes(2048 - w * h)
    empty = lambda: bytearray(b"\xff" * 2048)
    e = (section or s.event) + b"\xff" * 4096
    m = World(units, save, e, s.placed, w, h, tile, bytearray(attr[t] for t in tile), empty(), empty(), bytearray(2048),
              attr, layout, ask)

    def change(k):
        m.layer = k
        return s.maps[k]
    m.change_map, m.layer = change, layer
    return m


def state(m):
    """Everything the events may change, always as many bytes."""
    n = m.W * m.H
    none = lambda i: 255 if i is None else i
    if len(m.kept) > KEPT:
        raise M.Undefined("too many kept cells")
    grid = lambda g: bytes(g[:n]) + bytes(2048 - n)
    out = b"".join(m.u) + bytes(m.save) + bytes(4) + bytes([m.W, m.H]) + grid(m.tile) + grid(m.ter)
    out += bytes(m.owner) + bytes(m.member) + bytes(m.side)
    out += bytes([none(m.cur), m.cur_m, none(m.target), m.target_m, none(m.trigger), m.phase, m.start, m.layer, *m.view])
    out += struct.pack(">HHbH", m.rng, m.counter & 0xFFFF, m.end, m.next)
    out += b"".join(bytes(c) for c in m.first)
    out += bytes([len(m.kept)]) + b"".join(bytes(k) for k in m.kept) + bytes(3 * (KEPT - len(m.kept)))
    out += bytes([m.hidden is not None]) + (b"".join(bytes([a]) + b for a, b in m.hidden) if m.hidden else bytes(24))
    return out + sum(1 << i for i in m.turned).to_bytes(3, "big")


class Writer:
    def __init__(self, path):
        self.file = gzip.GzipFile(path, "wb", 6, mtime=0)
        self.count, self.undefined, self.fired, self.seen = {}, 0, set(), set()

    def run(self, kind, m, work, args=b"", section=b""):
        """Notes the state, does the work and notes the state again. False if the original would do something undefined."""
        before, m.fired, m.ask.log = state(m), [], []
        fine = True
        try:
            work()
            after = state(m)
        except M.End:
            after = state(m)
        except (M.Undefined, IndexError, ValueError, TypeError):
            fine, after = False, before
        self.count[kind] = self.count.get(kind, 0) + 1
        self.undefined += not fine
        fired = b"".join(bytes(f) for f in m.fired)
        head = bytes([kind, not fine, m.get(M.SCENARIO, 4) if kind != NEW_GAME else 0])
        lists = b"".join(struct.pack(">H", len(x)) + x for x in (bytes(args), bytes(m.ask.log), fired, section))
        diff = (int.from_bytes(before, "big") ^ int.from_bytes(after, "big")).to_bytes(len(before), "big")
        self.file.write(head + lists + before + diff)
        return fine


# --- a random battlefield

def named(row):
    q, r, _ = row
    if q == 0:
        return r[1:2]
    if q == 1:
        return r[1:2] + r[3:4]
    if q == 2:
        return r[2:3] + r[4:5] if r[1] == 255 else r[2:]
    return r[1:3] if q == 3 and r[1] < 0xF0 else b""


def random_heroes(rng, save):
    for n in range(1, 20):
        h = bytearray(save[M.HEROES + 40 * (n - 1):M.HEROES + 40 * n])
        h[0:2] = bytes([0, rng.choice([x for x, _, _ in M.LEVELS["change"][n]])])
        h[2:6] = bytes([rng.randint(0, 99), rng.randint(0, 200), rng.randint(10, 60), rng.randint(10, 60)])
        h[6:10] = bytes([rng.randint(0, 6), rng.randint(0, 5), rng.randint(0, 5), rng.randint(0, 2)])
        h[10:12] = bytes([rng.randint(1, 10), rng.randint(0, 3)])
        h[12:18] = rng.randbytes(4) + bytes([0, rng.choice([0, 0, 1])])
        h[31:34] = bytes([rng.choice([0, 12, 14, rng.randint(1, 30)]), rng.randint(0, 36), rng.randint(0, 8)])
        h[34:40] = struct.pack(">HHH", rng.choice([0, 5, 300]), rng.randint(0, 15), rng.choice([0, 3, 255]))
        save[M.HEROES + 40 * (n - 1):M.HEROES + 40 * n] = h


def random_unit(rng, i, n, s, m, box, taken, chosen):
    u, r, w, h = m.u[i], next((r for r in s.records if r[25] == n), None), m.W, m.H
    hero = m.save[M.HEROES + 40 * (n - 1):M.HEROES + 40 * n] if n < 20 else None
    cls = r[26] << 8 | r[27] if r else hero[0] << 8 | hero[1] if hero else rng.choice(LEADERS)
    if rng.random() < .04:
        cls = 0x5D
    x1, y1, x2, y2 = box
    x, y = rng.randint(x1, max(x1, x2)), rng.randint(y1, max(y1, y2))
    there, gone = rng.random() < .8, False
    u[71], u[77] = n, rng.choice([1, 1, 3, 4, 4, 8]) if n < 20 or rng.random() < .2 else r[11] if r and r[11] else 4
    for k in range(8):
        if k and rng.random() < .4:
            continue
        c = cls if not k else rng.choice(SOLDIERS) if rng.random() < .95 else 0x8F
        near = [(a, b) for a in range(max(1, x - 3), min(w - 1, x + 4)) for b in range(max(1, y - 3), min(h - 1, y + 4))
                if (a, b) not in taken and (k or abs(a - x) + abs(b - y) < 2)]
        if not near and k:
            continue
        p = (x, y) if not k and ((x, y) in near or not near) else rng.choice(near)
        dead = rng.random() < (.15 if k else .12)
        u[8 * k:8 * k + 6] = bytes([c >> 8, c & 255, rng.choice([0, 0, 1, 8, 16]) | dead << 7,
                                    rng.choice([0, 10, 10, rng.randint(1, 10)]), *p])
        gone = gone or not k and dead
        if there and not gone and not dead:
            taken.add(p)
            z = m.cell(*p)
            m.owner[z], m.member[z], m.side[z] = i, k, u[77]
    u[64:68] = rng.randbytes(4)
    u[68:70] = bytes([rng.choice([0, 0, 1, 2, 4, 8, 0x10]), (0 if there else 128) | rng.choice([0] * 6 + [4, 8, 0x10, 0x20])])
    u[72:77] = bytes([rng.choice([0, 11, 12, 14, 14, rng.randint(1, 36)]), rng.choice([0, 35, rng.randint(1, 36)]),
                      rng.choice([0, 20, 50]), rng.randint(0, 3), rng.choice([0, 1, 2, 8, 0x10, 0x20])])
    u[78], u[81], u[82] = rng.choice(chosen), rng.choice(chosen), rng.randint(0, 3)
    u[83:86] = bytes([rng.randint(10, 99), rng.randint(10, 99), rng.randint(3, 9)])
    u[87] = rng.randint(0, 99)
    u[86] = rng.randint(0, u[87])
    u[88:95] = bytes([rng.randint(0, 99), rng.choice([10, *range(1, 10)]), rng.randint(0, 255), rng.randint(0, 5), rng.randint(0, 9),
                      rng.randint(0, 9), rng.choice([0] * 6 + [1, 4, 8, 3])])
    u[97], u[100] = rng.choice([0, 0, 3, 255]), rng.choice([0x10, 0x20, 0x40, 0x80])


def scatter(rng, s, row=None, section=None):
    m = world(s, blank_units(), new_game(), Ask(rng), section, rng.choice(list(s.maps)))
    w, h, save = m.W, m.H, m.save
    start(m, s)
    want = set(range(1, 12)) | {r[25] for r in s.records}
    for q in s.rows:
        want |= set(named(q))
    want = sorted(x for x in want if 0 < x < 0xF0)
    need = [x for x in named(row) if x in want] if row else []
    chosen = (need + [x for x in rng.sample(want, min(len(want), 20)) if x not in need])[:20]
    if rng.random() < .6 and 1 not in chosen:
        chosen[-1] = 1
    random_heroes(rng, save)
    boxes = [r[4:8] for q, r, _ in s.rows if q == 3] + [(1, 1, w - 2, h - 2)] * 3
    inside = lambda b: (min(b[0], w - 2), min(b[1], h - 2), min(b[2], w - 2), min(b[3], h - 2))
    taken = set()
    for i, n in enumerate(chosen):
        random_unit(rng, i, n, s, m, inside(rng.choice(boxes)), taken, chosen)
    save[M.FLAGS:M.FLAGS + 30] = bytes(rng.choice([0, 0, rng.randrange(256)]) for _ in range(30))
    save[M.STORY:M.STORY + 18] = rng.randbytes(18)
    turns = [ev.u16(r, 2) for q, r, _ in s.rows if q == 4] + [r[2] for q, r, _ in s.rows if q == 0]
    m.put(M.TURN, rng.choice([rng.randint(1, 30)] + [x for x in turns if x]), 4)
    m.phase, n = rng.choice([1, 4]), len(chosen)
    m.cur, m.target = rng.randrange(n), rng.randrange(n)
    m.cur_m, m.target_m = (rng.choice([0, 0, rng.randrange(8)]) for _ in "ab")
    m.trigger = rng.choice([None, rng.randrange(n)])
    fill = rng.choice([5, 20, 38, 40, 40])
    for q in range(40):
        thing = [rng.choice([8, 9, 13, 14, 35, rng.randint(1, 36)]), rng.choice([255, 255, *chosen])] if q < fill else [0, 255]
        save[M.BAG + 4 * q:M.BAG + 4 * q + 2] = bytes(thing)
    m.put(M.TOTAL, rng.choice([5, 65530, rng.randrange(65536)]), 2)
    m.put(M.MONEY, rng.randrange(65536), 2)
    m.rng, m.counter = rng.randrange(65536), rng.randrange(3)
    m.view = rng.randint(0, max(0, w - 11)), rng.randint(0, max(0, h - 9))
    m.kept = [(rng.choice(chosen), rng.randint(1, w - 2), rng.randint(1, h - 2)) for _ in range(rng.randrange(4))]
    m.first = [(rng.randint(1, w - 2), rng.randint(1, h - 2)) for _ in range(20)]
    if row:
        aim(rng, row, m)
    return m, chosen


def aim(rng, row, m):
    """Changes the field so that one condition is likely to come true."""
    q, r, _ = row
    m.set_flag(M.FLAGS, r[0], False)

    def there(i, x=None, y=None):
        u = m.u[i]
        u[69] &= 127
        u[2] &= 127
        if x is not None:
            u[4:6] = bytes([x, y])
            c = m.cell(x, y)
            m.owner[c], m.member[c], m.side[c] = i, 0, u[77]
    if q == 0 and r[1] != 255 and m.find(r[1]) is not None:
        m.cur = m.find(r[1])
        if r[2]:
            m.put(M.TURN, r[2], 4)
    elif q == 1 or q == 2 and r[1] == 255:
        a = r[1:5] if q == 1 else r[2:6]
        if a[0] != 255 and a[1] != 255 and m.find(a[0]) is not None:
            m.cur = m.find(a[0])
        if a[2] != 255 and a[3] != 255 and m.find(a[2]) is not None:
            m.target = m.find(a[2])
    elif q == 2:
        for n in r[2:]:
            i = m.find(n)
            if n and i is not None:
                there(i)
                m.u[i][3] = 0
                if rng.random() < .3:
                    m.u[i][2] = 128
    elif q == 3:
        x, y = rng.randint(r[4], max(r[4], r[6])), rng.randint(r[5], max(r[5], r[7]))
        i = m.find(r[1]) if r[1] < 0xF0 else rng.randrange(6)
        if i is None:
            return
        if r[1] >= 0xF0:
            m.u[i][77], m.u[i][3] = 1 if r[1] < 0xF2 else rng.choice([4, 8]), 5
        elif r[2] and m.find(r[2]) is not None:
            j = m.find(r[2])
            there(j)
            x, y = min(m.W - 2, m.u[j][4] + rng.randint(0, r[3])), m.u[j][5]
        there(i, x, y)
    elif q == 4:
        m.phase = r[1]
        if ev.u16(r, 2):
            m.put(M.TURN, ev.u16(r, 2), 4)


# --- event sections

NOTE = bytes([0x40, 74, 1, 0xFF])       # a script that marks the unit that set it off


def pack(tables):
    """An event section with these rows; every script only marks its unit."""
    out, at = b"", []
    for rows in tables:
        at.append(12 + len(out))
        for r in rows:
            out += r + struct.pack("<H", SCRIPT)
        out += b"\xff"
    out = struct.pack("<6H", *at, NOTHING) + out
    assert len(out) <= SCRIPT
    return (out.ljust(SCRIPT, b"\xff") + NOTE).ljust(NOTHING, b"\xff") + struct.pack("<H", NOTHING + 2) + b"\xff" * 8


def quiet(s):
    return pack([[r for q, r, _ in s.rows if q == t] for t in range(5)])


def made_up(rng, ids, w, h, turn):
    who = lambda: rng.choice([*ids, 0xEE, 255])
    mode = lambda: rng.choice([0, 0, 255, 5])
    tables = [[] for _ in range(5)]
    for t in range(5):
        for _ in range(rng.randint(0, 10)):
            f = bytes([rng.randrange(240)])
            if t == 0:
                r = [who(), rng.choice([0, turn & 255, 3]), 0]
            elif t == 1:
                r = [who(), mode(), who(), mode(), 0]
            elif t == 2:
                n = rng.choice([255, 1, 1, 2, 3])
                r = [255, rng.choice([who(), 0xEF]), mode(), rng.choice([who(), 0xEF]), mode()]
                if n != 255:
                    r = [n, *(rng.choice([0, who(), who()]) for _ in range(n))]
            elif t == 3:
                a, b = rng.randrange(w), rng.randrange(h)
                r = [rng.choice([0xF0, 0xF1, 0xF2, 0xF3, who(), who(), who()]), rng.choice([0, who()]), rng.randint(0, 12),
                     a, b, rng.randint(a, w - 1), rng.randint(b, h - 1)]
            else:
                r = [rng.choice([1, 4]), *struct.pack("<H", rng.choice([0, turn, turn + 1]))]
            tables[t].append(f + bytes(r))
    return pack(tables)


JUMP_A, JUMP_B = [28, 12], [44, 12]     # 3100 and 3116: these places add different amounts of money


def command(rng, ids, s, m, op):
    """One command with random arguments, as an event section with the script at 3000."""
    w, h = m.W, m.H
    some = lambda: rng.choice([*ids] * 2 + [0xEE])
    one = lambda: rng.choice([*ids] * 2 + [0xEE, 0x79, 0xF3])
    byte = lambda: rng.randrange(256)
    xy = lambda: [rng.randint(1, w - 2), rng.randint(1, h - 2)]
    xo = lambda: rng.choice([xy(), xy(), [255, 255]])
    look = lambda: rng.choice([0xF4, 0xF5, 0xF6, 0xF7, some()])
    talk = lambda: [rng.choice([*ids] * 2 + [0x79]), look(), byte(), rng.randrange(2), 1]
    field = lambda: rng.choice([3, *range(72, 77), *range(78, 85), 86, 87, 88, 89, 100])

    def box():
        a, c = xy()
        return [a, c, rng.randint(a, w - 1), rng.randint(c, h - 1)]

    def listed():
        n = rng.randint(0, 4)
        return [rng.randrange(2), n, *(rng.choice([*ids] * 9 + [0xEE, 255]) for _ in range(n)), *JUMP_A]
    if op == 0x1F:
        for _ in range(60):
            m.tile[m.cell(*xy())] = 255
    if op == 0x14:
        q = M.BAG + 4 * rng.randrange(40)
        m.save[q:q + 2] = bytes([14, rng.choice([255, *ids])])
    jump = lambda *a: [*a, *JUMP_A]
    draw = {
        0x00: lambda: [rng.choice([254, 255, 253, some()]), *xy()], 0x02: talk, 0x03: lambda: [rng.randint(1, 36)],
        0x04: lambda: jump(some()), 0x05: lambda: jump(some()), 0x0C: lambda: [rng.randrange(3), byte()],
        0x08: lambda: [rng.randrange(3), rng.randrange(144)], 0x0B: lambda: [rng.randrange(3), rng.randrange(144)],
        0x0D: lambda: [some(), *xo()], 0x0E: lambda: [some()], 0x10: lambda: [one(), field(), byte()],
        0x11: lambda: [one(), byte()], 0x12: lambda: [one(), byte()], 0x14: lambda: [byte()], 0x16: lambda: JUMP_A,
        0x17: lambda: JUMP_A, 0x1D: lambda: jump(*talk()), 0x1E: lambda: [some()], 0x1F: box, 0x20: lambda: rng.sample(range(240), 4),
        0x21: lambda: [*xy(), byte()], 0x22: lambda: [5, 1, rng.choice([255, byte()])],
        0x24: lambda: [some(), byte(), rng.choice([0, 0, 1])], 0x25: lambda: [some(), *xy()],
        0x26: lambda: [some(), some(), rng.randrange(4), *xy()], 0x27: listed, 0x29: lambda: jump(rng.randrange(2)),
        0x2A: lambda: jump(rng.choice([14, 12, byte()]), rng.choice([1, 4]), *rng.choice([box(), [0, 0, w, h]])),
        0x2B: lambda: jump(rng.randrange(2), some()), 0x2C: lambda: jump(rng.choice([*ids] * 2 + [0x4E]), 78, byte()),
        0x2E: lambda: [some(), rng.choice([r[25] for r in s.records] or [1])], 0x34: lambda: [some()],
        0x36: lambda: [some(), *xy()], 0x37: lambda: [some(), rng.randrange(2)], 0x3A: lambda: [some(), rng.choice([0, 0, 1, 3, 4])],
        0x3E: lambda: [some(), look()], 0x3F: lambda: [some(), *xo()], 0x40: lambda: [rng.choice([70, 74, 83, 84, 85, 86]), byte()],
        0x43: lambda: [*talk(), 2, 3, *JUMP_A, *JUMP_B], 0x44: lambda: [some(), some()], 0x45: lambda: [some()],
        0x47: lambda: list(rng.choice(s.map_changes or [(1, 0)])), 0x49: lambda: [rng.randrange(40), byte()],
        0x4A: lambda: [rng.randrange(40), byte()], 0x4B: lambda: [rng.randint(0x77, 0xF0)], 0x4C: lambda: [rng.randrange(32)],
        0x51: lambda: rng.sample(ids, 2), 0x53: lambda: [some(), *xy()], 0x54: lambda: [some(), some()]}
    if op in (0x06, 0x07, 0x09, 0x0A):
        a = jump(rng.randrange(144))
    elif op in (0x19, 0x1A):
        a = jump(rng.randrange(3))
    else:
        a = draw[op]() if op in draw else [byte() for _ in range(ev.LENGTH[op] - 1)]
    e = bytearray(b"\xff" * 3130)
    e[3000:3000 + 1 + len(a)] = bytes([op, *a])
    e[3100:3104] = bytes([0x4E, 1, 0, 0x18 if op == 0x17 else 0xFF])
    e[3116:3120] = b"\x4E\x05\0\xFF"
    return bytes(e)


# --- the start of a scenario

def new_game():
    """0x0601FC64"""
    b = bytearray(M.SAVE_END - M.SAVE)
    b[3] = b[7] = b[0x0F] = b[0x13] = b[0x17] = b[0x23] = 1
    b[M.MONEY + 1] = 50
    for n in range(1, 20):
        r, h = M.g.exe_bytes(0x06071C30 + 20 * (n - 1), 20), M.HEROES + 40 * (n - 1)
        b[h:h + 7] = bytes([*r[0:7]])
        b[h + 10], b[h + 3], b[h + 4], b[h + 5] = r[3], r[4], r[5], r[6]
        b[h + 6] = r[15]
        b[h + 12:h + 16], b[h + 16:h + 18], b[h + 19] = r[8:12], r[12:14], r[14]
        q = (r[16] << 8 | r[17]) - 0x77
        b[h + 20 + (q >> 3)] |= 1 << (q & 7)
    for i in range(40):
        b[M.BAG + 4 * i + 1] = 255
    return b


def blank_units():
    out = [bytearray(b"\xff\xff\0\x0a\0\0\0\0" * 8 + bytes(40)) for _ in range(20)]
    for i, u in enumerate(out):
        u[70] = i
    return out


def start(m, s):
    """What 0x0601FD78 writes into the save for a new scenario."""
    m.put(M.SCENARIO, s.n, 4)
    m.put(M.MAP, M.g.exe_bytes(0x060709B3 + s.n, 1)[0], 4)
    m.put(M.TURN, 0, 4)
    m.save[M.MUSIC:M.MUSIC + 4] = bytes([0, s.placed[0], 0, s.placed[1]])
    m.save[M.FLAGS:M.FLAGS + 30] = bytes(30)


def place_all(m):
    """0x0601C040: everybody but the player's units, with their troops around them, from the first unit to the last"""
    taken = set()

    def put(u, k):
        for a, b in cells(s8(u[4]), s8(u[5])):
            if 0 < a < m.W and 0 < b < m.H and M.COST[C[u[0] << 8 | u[1]][2]][m.ter[m.cell(a, b)]] != -1 and (a, b) not in taken:
                break
        else:
            raise M.Undefined("no place left on the map")
        taken.add((a, b))
        u[8 * k + 4:8 * k + 6] = bytes([a, b])
    for i, u in enumerate(m.u):
        if not m.on_map(i) or u[77] == 1 or not u[4] or not u[5]:
            continue
        if (u[4], u[5]) in taken:
            put(u, 0)
        taken.add((u[4], u[5]))
        for k in range(1, 8):
            if m.alive(i, k):
                put(u, k)
    m.owner[:2048] = m.member[:2048] = b"\xff" * 2048
    m.side[:2048] = bytes(2048)
    m.refresh()


def create(m, s):
    start(m, s)
    m.u[:] = R.load_units(s.placed, bytes(40) + m.save[M.HEROES:M.HEROES + 760])
    place_all(m)


def hide(m):
    """0x0601FD2C, before the opening; in the scenes from 99 on nobody is hidden"""
    if m.get(M.SCENARIO, 4) < 99:
        m.put(M.TURN, 1, 4)
        for u in m.u:
            u[69] |= 128
    m.op_39(None)


# --- all cases

BITS = {0: 1, 1: 2, 2: 4, 3: 8, 4: 0x10}


def random_cases(out, rng, scenarios, times):
    ops = [x for x in ev.LENGTH if x not in (0x18, 0x0F, 0x55)] + [0x27]
    turn = 0
    for _ in range(times):
        for s in scenarios:
            for row in s.rows:
                m, _ = scatter(rng, s, row, q := quiet(s))
                bits = rng.choice([0, 0x7F, rng.randrange(128)]) | BITS[row[0]]
                out.run(CHECK, m, lambda: m.check(bits), [bits], q)
                out.fired |= {(s.n, *f) for f in m.fired}
            m, ids = scatter(rng, s)
            section = made_up(rng, ids, m.W, m.H, m.turn)
            m.e, m.table = section + b"\xff" * 4096, ev.conditions(section)
            out.run(CHECK, m, lambda: m.check(0x7F), [0x7F], section)
            for _ in range(16):
                m, ids = scatter(rng, s)
                op, turn = ops[turn % len(ops)], turn + 1
                if op == 0x2F and (m.W < 33 or m.H < 22):
                    op = 0x2D
                section = command(rng, ids, s, m, op)
                m.e, m.start = section + b"\xff" * 4096, rng.random() < .3
                out.run(COMMAND, m, lambda: m.run(SCRIPT), section[SCRIPT:SCRIPT + 16], section)
            others(out, rng, s)


def others(out, rng, s):
    field = lambda: scatter(rng, s)[0]
    m = field()
    out.run(LEVELS, m, m.level)
    m = field()
    if m.u[m.cur][8 * m.cur_m] == 255:
        m.cur_m = 0
    if m.u[m.target][8 * m.target_m] == 255:
        m.target_m = 0
    m.u[m.cur][8 * m.cur_m + 3] *= rng.randrange(2)
    m.u[m.target][8 * m.target_m + 3] = 0
    out.run(FIGHT, m, m.finish)
    m = field()
    out.run(LOOT, m, m.loot)
    m = field()
    out.run(CLEAR, m, m.clean)
    m = field()
    item = rng.randint(1, 36)
    out.run(GIVE, m, lambda: m.give(item), [item])
    m = field()
    out.run(CLEAR_EXP, m, lambda: R.clear_exp(m.u, s.n))
    m = field()

    def result():
        h = m.save[M.HEROES:M.HEROES + 760]
        m.put(M.MONEY, R.result(m.u, h_view(h), m.get(M.MONEY, 2), s.n), 2)
        m.save[M.HEROES:M.HEROES + 760] = h
    out.run(RESULT, m, result)
    m = field()

    def save():
        h = m.save[M.HEROES:M.HEROES + 760]
        R.save_heroes(m.u, h_view(h))
        m.save[M.HEROES:M.HEROES + 760] = h
    out.run(SAVE_HEROES, m, save)


class h_view:
    """The hero records as rule_model wants them: number 0 at offset 0, 1 at 40. Numbers from 20 on lead nowhere."""

    def __init__(self, heroes):
        self.heroes, self.nowhere = heroes, bytearray(20480)

    def __getitem__(self, k):
        i = k.start if isinstance(k, slice) else k
        b, d = (self.heroes, 40) if 40 <= i < 800 else (self.nowhere, 0)
        return b[slice(k.start - d, k.stop - d) if isinstance(k, slice) else k - d]

    def __setitem__(self, k, v):
        i = k.start if isinstance(k, slice) else k
        b, d = (self.heroes, 40) if 40 <= i < 800 else (self.nowhere, 0)
        b[slice(k.start - d, k.stop - d) if isinstance(k, slice) else k - d] = v


def scripts(out, rng, s):
    """Every real script once, from beginning to end, on a random battlefield."""
    for row in [*s.rows, None]:
        m, _ = scatter(rng, s, row)
        if rng.random() < .6:
            m.save[M.FLAGS:M.FLAGS + 30] = bytes(30)
            m.save[M.STORY:M.STORY + 18] = bytes(rng.choice([0, 255]) for _ in range(18))
        m.kept = []
        bits = BITS[row[0]] if row else 0x80
        out.run(CHECK, m, lambda: m.check(bits), [bits])
        out.seen |= {(s.n, p) for p in m.seen}


def fall(rng, m):
    """Somebody attacks and somebody may lose HP, as between two events of a battle."""
    there = [i for i in range(20) if m.on_map(i)]
    ours, theirs = [i for i in there if m.u[i][77] & 1], [i for i in there if m.u[i][77] & 12]
    if not ours or not theirs:
        return False
    m.cur, m.target, m.cur_m, m.target_m = rng.choice(ours), rng.choice(theirs), 0, 0
    if rng.random() < .15:
        m.cur, m.target = m.target, m.cur
    if rng.random() < .7:
        m.u[m.target][3] = 0
        m.u[m.target][97] = 2
    return True


def play(out, rng, s, random_heroes_too):
    """The real line-up, the opening, and up to 30 turns in which enemies fall. Goes on until something is undefined."""
    save = new_game()
    if random_heroes_too:
        random_heroes(rng, save)
    m = world(s, blank_units(), save, Ask(rng))
    m.view = (0, 0)
    m.rng = rng.randrange(65536)
    if not out.run(CREATE, m, lambda: create(m, s)) or not out.run(HIDE, m, lambda: hide(m)):
        return
    check = lambda bits: out.run(CHECK, m, lambda: m.check(bits), [bits]) and not m.end
    if not check(0x80) or s.n > 98:
        return
    for turn in range(1, 31):
        for side in (1, 4):
            m.put(M.TURN, turn, 4)
            m.phase = side
            if not check(0x10) or not check(0x20) or not out.run(CLEAR, m, m.clean):
                return
            for _ in range(2):
                if not fall(rng, m):
                    continue
                if not check(1) or not check(2) or not check(0x4C) or not out.run(CLEAR, m, m.clean):
                    return
            if not out.run(LEVELS, m, m.level):
                return


def main():
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    rng, times = random.Random(2), int(sys.argv[2]) if len(sys.argv) == 3 else 1
    all_scenarios = [Scenario(n) for n in SCENARIOS]
    out = Writer(f"{sys.argv[1]}/events.bin.gz")
    m = world(all_scenarios[0], blank_units(), bytearray(M.SAVE_END - M.SAVE), Ask(rng))
    out.run(NEW_GAME, m, lambda: m.save.__setitem__(slice(None), new_game()))
    random_cases(out, rng, all_scenarios, times)
    for s in all_scenarios:
        scripts(out, rng, s)
        play(out, rng, s, False)
        play(out, rng, s, True)
    out.file.close()
    rows = sum(len(s.rows) for s in all_scenarios)
    commands = sum(len(ev.disassemble(s.event)) for s in all_scenarios)
    print(f"{sum(out.count.values())} cases {out.count}, undefined {out.undefined}")
    print(f"conditions that came true {len(out.fired)} of {rows}, commands of the scripts run {len(out.seen)} of {commands}")


if __name__ == "__main__":
    main()
