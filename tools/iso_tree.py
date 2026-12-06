#!/usr/bin/env python3
"""Offline disc inspection tool: lists the ISO 9660 tree of a PlayStation 2 DVD image.

Offline analysis only; nothing here ships with the game.
"""
import json
import os
import sys

SECTOR = 2048


class Iso:
    def __init__(self, path):
        self.path = path
        self.size = os.path.getsize(path)
        self.handle = open(path, "rb")

    def read(self, lba, count):
        self.handle.seek(lba * SECTOR)
        return self.handle.read(SECTOR * count)

    def pvd(self):
        pvd = self.read(16, 1)
        if pvd[0] != 1 or pvd[1:6] != b"CD001":
            raise SystemExit("no ISO 9660 primary volume descriptor")
        return pvd

    def entries(self, lba, length):
        data = self.read(lba, (length + SECTOR - 1) // SECTOR)[:length]
        offset = 0
        while offset < len(data):
            size = data[offset]
            if size == 0:
                offset = (offset // SECTOR + 1) * SECTOR
                continue
            record = data[offset:offset + size]
            offset += size
            name_length = record[32]
            name = record[33:33 + name_length].decode("ascii", "replace")
            if name_length == 1 and name in ("\x00", "\x01"):
                continue
            if ";" in name:
                name = name.split(";")[0]
            yield {
                "name": name,
                "lba": int.from_bytes(record[2:6], "little"),
                "size": int.from_bytes(record[10:14], "little"),
                "flags": record[25],
            }

    def walk(self, lba, length, prefix, out):
        for entry in self.entries(lba, length):
            path = prefix + entry["name"]
            if entry["flags"] & 2:
                self.walk(entry["lba"], entry["size"], path + "/", out)
            else:
                entry["path"] = path
                out.append(entry)


def main():
    iso = Iso(sys.argv[1])
    pvd = iso.pvd()
    root = pvd[156:190]
    files = []
    iso.walk(int.from_bytes(root[2:6], "little"), int.from_bytes(root[10:14], "little"), "", files)
    files.sort(key=lambda entry: entry["path"])
    print(f"system id : {pvd[8:40].decode('ascii', 'replace').strip()!r}")
    print(f"volume id : {pvd[40:72].decode('ascii', 'replace').strip()!r}")
    print(f"files     : {len(files)}   bytes: {sum(entry['size'] for entry in files)}")
    if len(sys.argv) > 2 and sys.argv[2] == "--json":
        json.dump(files, open(sys.argv[3], "w"), indent=1)
        return
    for entry in files:
        print(f"{entry['size']:>10}  {entry['lba']:>8}  {entry['path']}")


main()
