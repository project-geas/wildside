# The retail disc

Wild Arms 3, US, SCUS-97203. Every fact below was read off the player's own disc; nothing here is copied from
another source, and nothing from the disc is committed with this repository.

## The image

The CHD is a MODE1 CD image of **2448 bytes per sector**: 2048 bytes of data followed by 400 bytes of zero
padding. 1,310,496 sectors, 3,208,094,208 bytes.

The engine's PS2 reader (`Wol.Engine.Install.PS2Disc`) reads 2048 bytes per sector, so the image has to be
converted. `chdman extractdvd` keeps the source's sector size and its padding, and `chdman extractcd` strips the
padding as it goes. The second one gives the image the reader wants:

```sh
chdman extractcd -i "Wild Arms 3 (USA).chd" -o disc.cue       # writes disc.bin
```

`disc.bin` is then a plain ISO 9660 volume of 1,310,496 sectors of 2048 bytes, 2,683,895,808 bytes in all, with
its primary volume descriptor at sector 16. It is the image the installer takes.

The ISO 9660 volume reports the system identifier `PLAYSTATION` and an **empty volume identifier**; the disc is
identified by its boot line, `BOOT2 = cdrom0:\SCUS_972.03;1`.

## The file tree

42 files, 2,683,174,064 bytes.

| Path | Bytes | What it is |
| --- | --- | --- |
| `SYSTEM.CNF` | 57 | the boot line and the video mode |
| `SCUS_972.03` | 4,081,152 | the game executable (ELF32 MIPS, statically linked; its symbol table is empty) |
| `STG/STGEVTD.BIN` | 59,426,816 | the event data |
| `STG/STGEVTP.BIN` | 20,447,232 | the event programs: 78 stage modules |
| `STG/STGMAP.BIN` | 836,696,064 | the maps |
| `STG/STGANM.BIN` | 2,097,152 | the stage animations |
| `STG/STGOBJ.BIN` | 393,216 | the stage objects |
| `STG/STGOUT.BIN` | 4,132,864 | the stage output data |
| `STG/STGSE.BIN` | 36,390,912 | the stage effects |
| `STG/BTLKAR.BIN` | 5,933,056 | the battle karaoke data |
| `STG/OUTANM.BIN` | 524,288 | the outer animations |
| `BTL/BTLANM.BIN` | 3,840,000 | the battle animations |
| `BTL/BTLDMED.BIN` | 27,389,952 | the battle damage data |
| `BTL/BTLDMEP.BIN` | 5,046,272 | the battle damage data |
| `BTL/BTLMON.BIN` | 155,029,504 | the battle monsters |
| `BTL/BTLODT.BIN` | 59,889,664 | the battle outline data |
| `BTL/BTLOVR.BIN` | 25,165,824 | the battle overruns |
| `BTL/BTLSE.BIN` | 39,995,392 | the battle effects |
| `BGM/WA3BGM.DAT` | 508,708,864 | the music |
| `BGM/*.PSS` | 14 files | the streamed movies, each with its own audio |
| `SYS/SYS.BIN` | 2,097,152 | the system data |
| `SYS/J00.BIN` | 1,048,576 | the system data |
| `MODULES/*` | 7 files | the IOP drivers (`IOPRP242.IMG`, `LIBSD.IRX`, `MCMAN.IRX`, `MCSERV.IRX`, `PADMAN.IRX`, `SIO2MAN.IRX`, `SNDN2DRV.IRX`) |

`installation/retail_digests.json` holds the SHA-256 of every one of them.

## The event programs: `STG/STGEVTP.BIN`

78 modules of exactly 0x40000 bytes. Every module has the same shape:

| Offset | What |
| --- | --- |
| +0x00 | the magic `MWo3` |
| +0x04 | a count: 83 for `outmap.bin`, 60 for `t01.bin`, 57 for `d01.bin`, 13 for `e02.bin`. What it counts is not established. |
| +0x08 | the base `0x008B0000`, the same in every module. The module's own addresses are relative to it. |
| +0x0C | the offset of the module's own data. The module's code runs from +0x80 to here. |
| +0x10 | the size of the module's own data body: the data block is sixteen empty words and then a body of this size. |
| +0x14 | a word of the module's own. What it says is not established. |
| +0x18, +0x1C | the address where the module's own data ends, written twice. |
| +0x20 | the stage's name, as ASCII, zero-padded. |
| +0x80 | the stage's native MIPS code. |

The modules are the world map, thirteen towns, thirty-eight dungeons and the event scenes:

```
outmap.bin  t01.bin .. t13.bin  t98.bin  t99.bin
d01.bin .. d40.bin (d05a.bin .. d05d.bin)  e02.bin .. e16.bin  e21.bin .. e24.bin
```

The code at +0x80 starts with the same prologue in every module (`addiu $sp,$sp,-0x20` and a stack-protector
sequence), so it is native code the game runs directly, not bytecode the game interprets.

The block that follows the code is the module's own data: sixteen empty words and then a body, and the header gives
the body's size in all 78 modules. The body holds the addresses of the code the module runs — the module's own code
and the retail executable's own code — and the names the module gives its stages. Only `t99.bin`, the attract stage the
title screen runs behind itself, names anything: thirty addresses of code and the four names `- Demo Version -`,
`Prologues`, `Ruin of Memories` and `Movie`.

## The event data: `STG/STGEVTD.BIN`

A single memory image the game loads at **0x00700000**:

| Offset | What |
| --- | --- |
| +0x00 | nine header words: pointers into the image, and a count (0x67) |
| +0x24 | seven table addresses |
| +0x40 | the stage data |

The header's pointers resolve to real structures inside the image when it is read at that base: a table of offsets
into a pool of fixed-size records, a marker table, a table of 0x0000FFFF pairs, and a table of float tables (the
stage's positions and scales, for example `0x3F800000` = 1.0f).

The file holds **seventy-eight** of these images, one for every stage module of the game. The retail executable says
where each of them begins: its table at `0x002D3E2C` holds seventy-eight sector numbers, and the image of the stage
module with that number begins at that sector of the file. Seventy-six of the images hold that stage's own program, at
the address the image's own table names; the attract stage's own image and the one behind the retail's opening movie
hold none.

## The executable: `SCUS_972.03`

An ELF32 MIPS program, statically linked, with an empty symbol table. It is **little-endian**: the ELF header's
`EI_DATA` is 1, the first instruction at file 0x2108 is `4e 00 02 3c` = `lui $2,0x4e` read little-endian, and the
game's own pointer tables only resolve to strings when they are read little-endian. The `MWo3` magic of the stage
modules is the little-endian image of the same word.

| Offset | What |
| --- | --- |
| 0x2100 | the loaded segment: vaddr 0x00100000, 0x3DFB00 bytes of file, 0x5C5C80 in memory |
| 0x3E1C00 | the section headers (266 of them) |
| 0x24B530 | the "PS2X" block: the startup logo's definition (see [TITLE.md](TITLE.md)) |
| 0x1E618C | the table of the game's own words, 160 pointers (see [TITLE.md](TITLE.md)) |
| 0x1E9B80 | the registry of the game's text widgets, 105 records of 16 bytes |
| 0x2B4890 | the game's own table of the disc's files: a pointer to the name of each file and three numbers, for `scr00`, `sys`, `j00`, `stganm`, `stgobj`, `stgevtp`, `stgmap`, `stgout`, `stgse`, `stgevtd` and the rest |
| 0x1EA43B | the game's largest image asset, 212,451 bytes, in the game's own compressed format |
| 0x2B3490 | the font's character-to-slot table, and at 0x2B3876 its per-slot metrics |
| 0x2E1BF0 | the game's own copy of the startup logo's parameters |
| 0x30B690 | the inline 8-bit UI icon sprites, 24 by 20 pixels each |
| 0x331D90 | the inline button prompts, 56 by 56 pixels each (they carry "L1", "R2", "SELECT", "START") |

## What is not established

**The bytes the game interprets for a stage are not located yet.** Wild Arms 1 and 2 (`../wildside`) interpreted a
one-byte-opcode language out of `STG/STGEVT.BIN`, whose 120 slots were each a PS-X EXE image. Wild Arms 3's PS2
containers are laid out differently: the event program file holds native code per stage and the event data holds
tables of records, addresses and floats. Where the story and the event logic live — bytecode in one of these files,
or tables the game walks — is the open question, and it decides what the interpreter runs.

Until that is answered the interpreter is honest about it: its opcode table is empty, and a program that meets an
opcode it does not implement stops with a fault naming the interpreter, the opcode, the operands and the script
address, wherever it appears.
