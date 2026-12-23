"""Codec for the bit-packed LZ format used by Langrisser: Dramatic Edition.

Bits are read MSB first. Codes:
  11 bbbbbbbb          literal byte
  100 nnnn             literal 0x00-0x0F
  10100 / 10101        literal 0x10 / 0x30
  10110 / 10111        literal 0x80 / 0xFF
  00 dddd              copy 1 byte   (distance 1-16, 0 means 16)
  010 dddd             copy 2 bytes
  0110 dddd            copy 3 bytes
  01110 dddddddd       copy 2 bytes  (distance 1-256, 0 means 256)
  011110 dddddddd      copy 3 bytes
  0111110 dddddddd     copy 4 bytes
  01111110 nnnn d*8    copy n+5 bytes
  01111111             end of stream
"""


def decompress(data, pos=0, limit=1 << 20):
    """Return (output, bytes consumed)."""
    out = bytearray()
    bit = pos * 8

    def take(n):
        nonlocal bit
        v = 0
        for _ in range(n):
            v = v << 1 | (data[bit >> 3] >> (7 - (bit & 7)) & 1)
            bit += 1
        return v

    def copy(dist, n):
        if dist > len(out):
            raise ValueError("copy reaches before the start of the output")
        for _ in range(n):
            out.append(out[-dist])

    while len(out) < limit:
        if take(1):
            if take(1):
                out.append(take(8))
            elif not take(1):
                out.append(take(4))
            elif not take(1):
                out.append(0x30 if take(1) else 0x10)
            else:
                out.append(0xFF if take(1) else 0x80)
        elif not take(1):
            copy(take(4) or 16, 1)
        elif not take(1):
            copy(take(4) or 16, 2)
        elif not take(1):
            copy(take(4) or 16, 3)
        elif not take(1):
            copy(take(8) or 256, 2)
        elif not take(1):
            copy(take(8) or 256, 3)
        elif not take(1):
            copy(take(8) or 256, 4)
        elif not take(1):
            n = take(4) + 5
            copy(take(8) or 256, n)
        else:
            return bytes(out), (bit + 7) // 8 - pos
    raise ValueError("output limit exceeded")


def compress(data):
    """Optimal parse for the format above (shortest bit stream)."""
    n = len(data)
    inf = 1 << 60
    cost = [inf] * n + [8]
    step = [None] * n
    best = [None] * n
    nxt = [0] * 257
    for i in range(n - 1, -1, -1):
        cur = [0] * 257
        for d in range(1, min(256, i) + 1):
            if data[i] == data[i - d]:
                cur[d] = min(nxt[d] + 1, 20)
        nxt = cur
        near = {}
        for d in range(1, 257):
            m = cur[d]
            if m:
                for size in range(1, m + 1):
                    near.setdefault((d <= 16, size), d)
        best[i] = near
    for i in range(n - 1, -1, -1):
        b = data[i]
        if b < 16:
            c, op = 7, ("n", b)
        elif b in (0x10, 0x30, 0x80, 0xFF):
            c, op = 5, ("s", b)
        else:
            c, op = 10, ("b", b)
        choice = (c + cost[i + 1], op, 1)
        near = best[i]
        for (is_near, size), d in near.items():
            opts = []
            if is_near and size <= 3:
                opts.append(5 + size)
            if size in (2, 3, 4):
                opts.append({2: 13, 3: 14, 4: 15}[size])
            if size >= 5:
                opts.append(20)
            for c in opts:
                t = c + cost[i + size]
                if t < choice[0]:
                    choice = (t, ("m", d, size, c), size)
        cost[i], step[i] = choice[0], choice[1:]
    bits = []
    i = 0
    while i < n:
        op, size = step[i]
        if op[0] == "n":
            bits.append("100" + format(op[1], "04b"))
        elif op[0] == "s":
            bits.append({0x10: "10100", 0x30: "10101", 0x80: "10110", 0xFF: "10111"}[op[1]])
        elif op[0] == "b":
            bits.append("11" + format(op[1], "08b"))
        else:
            _, d, m, c = op
            if c == 5 + m and m <= 3:
                bits.append({1: "00", 2: "010", 3: "0110"}[m] + format(d & 15, "04b"))
            elif m <= 4:
                bits.append({2: "01110", 3: "011110", 4: "0111110"}[m] + format(d & 255, "08b"))
            else:
                bits.append("01111110" + format(m - 5, "04b") + format(d & 255, "08b"))
        i += size
    bits.append("01111111")
    s = "".join(bits)
    s += "0" * (-len(s) % 8)
    return bytes(int(s[k:k + 8], 2) for k in range(0, len(s), 8))
