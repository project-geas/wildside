#!/usr/bin/env python3
"""Strips the padding from a 2448-byte-per-sector DVD image, giving the 2048-byte image the engine reads.

A PlayStation 2 DVD ripped with the error correction data kept holds 2448 bytes per sector: 2048 bytes of data
followed by 400 bytes of padding. The engine's PS2 reader reads 2048 bytes per sector, so the padding is removed
here. Offline tool; nothing here ships with the game.

    python tools/strip_dvd_padding.py disc.2448.iso disc.iso
"""
import os
import sys

SECTOR = 2448
DATA = 2048
PER_PASS = 2000


def main():
    if len(sys.argv) != 3:
        sys.exit("usage: strip_dvd_padding.py INPUT OUTPUT")
    source, target = sys.argv[1], sys.argv[2]
    size = os.path.getsize(source)
    if size % SECTOR != 0:
        sys.exit(f"{source} is {size} bytes, not a whole number of {SECTOR}-byte sectors.")
    with open(source, "rb") as reader, open(target, "wb") as writer:
        while True:
            block = reader.read(SECTOR * PER_PASS)
            if not block:
                break
            for sector in range(len(block) // SECTOR):
                start = sector * SECTOR
                writer.write(block[start:start + DATA])
    print(f"{target}: {os.path.getsize(target)} bytes, {os.path.getsize(target) // DATA} sectors")


main()
