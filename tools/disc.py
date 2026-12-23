#!/usr/bin/env python3
"""Raw CD track reader: verify sectors, list and extract the ISO9660 file system.

Usage:
  disc.py verify  TRACK.bin
  disc.py list    TRACK.bin [--base LBA]
  disc.py extract TRACK.bin OUTDIR [--base LBA]
  disc.py voices  TRACK1.bin OUTDIR --xa TRACK2.bin

--base is the disc LBA at which the track file starts (0 for track 1).
"voices" decodes the CD-XA .ADP files, which track 1 lists but track 2 holds,
to WAV. It needs ffmpeg.
Handles MODE1/2352 and MODE2/2352 (form 1 and form 2) sectors.
"""
import argparse
import os
import struct
import subprocess
import sys
import threading
from concurrent.futures import ThreadPoolExecutor

RAW = 2352
SYNC = b"\x00" + b"\xff" * 10 + b"\x00"

_EDC = []
for _i in range(256):
    _r = _i
    for _ in range(8):
        _r = (_r >> 1) ^ (0xD8018001 if _r & 1 else 0)
    _EDC.append(_r)


def edc(data):
    r = 0
    t = _EDC
    for b in data:
        r = (r >> 8) ^ t[(r ^ b) & 0xFF]
    return r


class Track:
    def __init__(self, path, base=0):
        self.f = open(path, "rb")
        self.count = os.path.getsize(path) // RAW
        self.base = base

    def raw(self, lba):
        self.f.seek((lba - self.base) * RAW)
        return self.f.read(RAW)

    def user(self, lba):
        s = self.raw(lba)
        if s[15] == 1:
            return s[16:2064]
        if s[18] & 0x20:
            return s[24:2348]
        return s[24:2072]

    def read(self, lba, size):
        out = bytearray()
        while len(out) < size:
            out += self.user(lba)[:2048]
            lba += 1
        return bytes(out[:size])


def walk(track):
    pvd = track.user(track.base + 16) if track.base == 0 else None
    if pvd is None or pvd[1:6] != b"CD001":
        pvd = None
        for lba in range(track.base, track.base + min(track.count, 400)):
            u = track.user(lba)
            if u[:6] == b"\x01CD001":
                pvd = u
                break
    if pvd is None:
        return
    root = pvd[156:190]

    def directory(lba, size, prefix):
        data = track.read(lba, size)
        for off in range(0, size, 2048):
            p = off
            while p < off + 2048 and p < size and data[p]:
                n = data[p]
                rec = data[p:p + n]
                p += n
                name = rec[33:33 + rec[32]]
                if name in (b"\0", b"\1"):
                    continue
                name = name.decode("ascii", "replace").split(";")[0]
                e_lba, e_size = struct.unpack_from("<I", rec, 2)[0], struct.unpack_from("<I", rec, 10)[0]
                yield prefix + name, e_lba, e_size, rec[25]
                if rec[25] & 2:
                    yield from directory(e_lba, e_size, prefix + name + "/")

    yield from directory(struct.unpack_from("<I", root, 2)[0], struct.unpack_from("<I", root, 10)[0], "")


def verify(track):
    stats = {"mode1": 0, "form1": 0, "form2": 0, "nosync": 0, "bad": 0}
    bad = []
    for i in range(track.count):
        s = track.raw(track.base + i)
        if s[:12] != SYNC:
            stats["nosync"] += 1
            continue
        if s[15] == 1:
            stats["mode1"] += 1
            ok = edc(s[:2064]) == struct.unpack_from("<I", s, 2064)[0]
        elif s[18] & 0x20:
            stats["form2"] += 1
            stored = struct.unpack_from("<I", s, 2348)[0]
            ok = stored == 0 or edc(s[16:2348]) == stored
        else:
            stats["form1"] += 1
            ok = edc(s[16:2072]) == struct.unpack_from("<I", s, 2072)[0]
        if not ok:
            stats["bad"] += 1
            bad.append(track.base + i)
    return stats, bad


def voices(index, xa, out):
    jobs = [(name, lba, size) for name, lba, size, flags in walk(index) if name.endswith(".ADP")]

    def one(job):
        name, lba, size = job
        dst = os.path.join(out, name[:-4] + ".wav")
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        with lock:
            raw = b"".join(xa.raw(lba + i) for i in range((size + 2047) // 2048))
        subprocess.run(["ffmpeg", "-v", "quiet", "-y", "-f", "psxstr", "-i", "-", dst], input=raw)
        return os.path.exists(dst) and os.path.getsize(dst) > 1000

    lock = threading.Lock()
    with ThreadPoolExecutor(os.cpu_count()) as pool:
        ok = list(pool.map(one, jobs))
    print(f"{sum(ok)} of {len(jobs)} voice files decoded")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("cmd", choices=["verify", "list", "extract", "voices"])
    ap.add_argument("track")
    ap.add_argument("out", nargs="?")
    ap.add_argument("--base", type=int, default=0)
    ap.add_argument("--xa")
    a = ap.parse_args()
    t = Track(a.track, a.base)
    if a.cmd == "verify":
        stats, bad = verify(t)
        print(stats, bad[:20])
        sys.exit(1 if bad else 0)
    if a.cmd in ("extract", "voices") and not a.out:
        ap.error(f"{a.cmd} needs OUTDIR")
    if a.cmd == "voices":
        if not a.xa:
            ap.error("voices needs --xa")
        voices(t, Track(a.xa, t.count), a.out)
        return
    for name, lba, size, flags in walk(t):
        inside = t.base <= lba < t.base + t.count
        print(f"{lba:7d} {size:10d} {flags:02x} {'' if inside else '(other track) '}{name}")
        if a.cmd == "extract" and inside and not flags & 2:
            parts = [p for p in name.split("/") if p not in ("", ".", "..")]
            dst = os.path.join(a.out, *parts)
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            with open(dst, "wb") as o:
                o.write(t.read(lba, size))


if __name__ == "__main__":
    main()
