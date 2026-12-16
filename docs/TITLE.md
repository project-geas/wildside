# The title screen

What the title screen shows, and where each part comes from. Every fact below was read off the player's own disc.

## The startup logo: the "PS2X" block

The retail executable (`SCUS_972.03`) holds a **"PS2X" block** at file offset 0x24b530 (vaddr 0x349430). It is a
startup-logo definition: the title is drawn as lit letters over a background of four colours, with three lights and an
ambient light. The PlayStation 2 reads a block of this shape out of the disc's executable for its own startup screen,
and the game keeps its own copy of the same parameters (below).

```
PS2X
title0 = ＷＩＬＤＡＲＭＳ
title1 = Ａｄｖａｎｃｅｄ３ｒｄ
bgcola = 64
bgcol0 = 128, 13,  0
bgcol1 = 128, 61, 10
bgcol2 = 128, 38,  5
bgcol3 = 128, 87, 15
lightdir0 =  0.5,  0.5,  0.5
lightdir1 =  0.0, -0.4, -1.0
lightdir2 = -0.5, -0.5,  0.5
lightcolamb = 31, 31, 31
lightcol0   = 62, 62, 55
lightcol1   = 33, 42, 64
lightcol2   = 18, 18, 49
uninstallmes0 =
uninstallmes1 =
uninstallmes2 =
```

The block the US executable holds is the one the Japanese release left behind: it names the Japanese title in
full-width letters and is followed by a copy of the Japanese `SYSTEM.CNF` (`BOOT2 = cdrom0:\SCPS_150.24;1`,
`VER = 1.05`). The words and the colours are the disc's own either way, and the console reads the block out of the
executable at boot, so a US disc shows this title before the game starts.
The numbers are on two scales: the background colours run from 0 to 255, and the lights and the background's alpha run
from 0 to 64.

`gameplay/Wild3.Gameplay/BootLogo.cs` reads the block; `scenes/title/TitleSequence.cs` draws it: the background is the
four colours blended across the 640 by 448 picture, and the title's letters are lit by the three lights and the
ambient light, with the face of the letters tilted so the light falls on them from the top down, the way the disc's own
shaded lettering does.

### The game's own copy of the parameters

The executable also keeps a compiled-in copy of the logo's parameters at vaddr 0x2E1BF0 (file offset 0x1f3cf0): the
four background colours as RGB words, then seven groups of three floats. The runtime copies them into its own
structures at 0x006CCCD0, 0x006CCD10 and 0x006CCD40 (ELF code at 0x28b0e8).

The **background colours agree** with the block. The light parameters do not: the second direction's z is -0.1 there
and -1.0 in the block, and the colour groups are ordered differently. What the game does with them is not established.

## The menu's wording

The executable holds a table of **160 pointers** at vaddr 0x2E408C: the front end's own words, which the game
addresses by index. A few of them:

| Index | Word | | Index | Word |
| --- | --- | --- | --- | --- |
| 20 | `Save` | | 88 | `Continue playing?` |
| 21 | `Load` | | 91 | `Select Medium` |
| 22 | `New Game` | | 107 | `Copy` |
| 23 | `Save Data Management` | | 115 | `EX File` |
| 24 | `Free Space/0000KB` | | 121 | `Opening movie` |
| 39 | `Start a new game?` | | 122 | `Exit movie` |
| 59 | `Setting` | | 124 | `New Game EX` |

The words fall into groups that match the game's screens: the name-entry and password screens, the gardening
screens, the arcana screen, the memory-card screens (`Save`, `Load`, `New Game`, `Save Data Management`), the shop and
upgrade screens, the equipment screens (`Setting`, `Change Equipment`), the hard-disk install screens, the
memory-card management screens, the league screens, the EX-file screens and the ship's screens.

Three entries are Shift-JIS symbols from the Japanese menus (two arrows and a down triangle at index 123); this build
reads the American table's words and leaves those symbols unread.

`gameplay/Wild3.Gameplay/GameStrings.cs` owns the table and `Wild3Title` takes every label from it, so a label this
repository made up cannot reach the screen: the read fails instead.

## What is presented

`scenes/title/TitleSequence.cs` draws the console's 640 by 448 picture on a 4:3 screen and shows the menu in the disc's
words:

| Item | Wording | Where it comes from |
| --- | --- | --- |
| New Game | `New Game` | the disc |
| Save Data Management | `Save Data Management` | the disc |
| Opening movie | `Opening movie` | the disc |
| Setting | `Setting` | the disc's word; the item itself is added here |

"Opening movie" is the one item whose place on the title screen is unverified: the disc's widget registry groups it
with the save screen, and the title's own menu list has not been located. It is the disc's own word for the opening
movie, which the title is where the player reaches it from.

Up and Down move the selection, Start or Circle confirms, and the Settings item opens the shared settings window (the
engine's graphics panel and its controls panel) and the title waits while it is open.

### What `New Game` begins

`New Game` hands over to the stage scene directly; the opening movie plays once at boot, before the title, as a retail
longplay of the US disc shows (movie, then the logos and title, then New Game straight into the opening). The retail's own code says
which stage a new game begins in, and it says it twice: at `0x0028E51C`, where the retail's own "start a new game"
screen — the one that asks the player `Start a new game?` — changes to it, and at `0x002A757C`, where the retail's
title menu changes to it. Both state the same pair: the stage module 18, `d50.bin`, in the map's slice 905, which the
disc's own string pool calls **New Runaway Express**. See `docs/STAGE.md`.

The stage the retail's title screen runs behind itself is a different one — the stage module 71, `t99.bin`, in the
map's slice 904 — and that is the attract stage: the disc gives it no title, and its own module names itself a demo.
`Wild3Executable.NewGameStage` reads the new game's stage out of the installed executable, so the game shows the
stage the disc names rather than one written down here.

## What is not established

- **The retail title menu's exact composition and order.** The items above are the front end's own commands as the
  disc's table names them; the screen's own menu list has not been located. Only the list of words changes when it is.
- **The retail font's glyph pixels.** The font's *indexing* is pinned down: a character-to-slot table of eleven groups
  of {base code, first slot} at vaddr 0x2B3490 (`slot = code − base + first slot`), a per-slot metric table of 2 bytes
  a slot at 0x2B3876, and an ASCII-to-code map in the function at 0x11B190 (`'0'`–`'9'` → 0x824F+, `'A'`–`'Z'` →
  0x8260+, `'a'`–`'z'` → 0x8281+, `' '` → 0x8140). So the space is slot 0, `'0'` is 108, `'A'` is 118, `'z'` is 169.
  The glyph data itself is not located: a scan of the whole executable for glyph-shaped tiles at 8, 4 and 1 bit a pixel
  found none, and the disc's system files hold their assets in a compressed form that is not cracked. The menu is
  therefore drawn with this repository's font.
  The 200-byte grid at vaddr 0x2E4ECC (`ABCDEabcde12345.:;?!FGHIJfghij67890*#/+-KLMNOklmno`, then `PQRSTpqrst`,
  `UVWXYuvwxy`, `Z z`, padded with spaces) is **not** that order: it is the character picker of the name-entry screen,
  which the strings around it (`Enter Name`, `Kana`, `Katakana`, `Alphabet`) give away.
- **The title art.** The executable holds one large image asset: file offset 0x1EA43B, 212,451 bytes, ending with
  `FF D9`. It is not a JPEG — there is no SOF or DHT marker, and the disc ships no JPEG decoder — but the game's own
  compressed image format, which is not cracked yet. The same format is used by the assets in `SYS/SYS.BIN` (whose
  stream uses `0xED` as a frequent opcode byte), so cracking one gives the other. Until then the logo shown here is
  the one the disc's block defines.
- **The boot logos** (the publisher's and the developer's) and the **title music** (`BGM/WA3BGM.DAT`).
- **The opening movie**: the `.PSS` files are MPEG-2 video with the sound in private stream 1, and the engine's own
  decoder plays them — see `docs/MOVIE.md`. The title's `Opening movie` item opens the player over the menu and the
  title waits while the film plays.

## The text widgets

The executable also holds a **registry of the game's text widgets** at vaddr 0x2E7A80 (file offset 0x1E9B80): 105
records of 16 bytes, each {id, id, x, y, colour/flags, string index, value, spare}, the string index counting into the
table above and 0xFFFF meaning none. It is a catalogue of every label the game shows rather than a per-screen list, so
it does not give the title menu its order either. The save-screen's group of it holds the save statistics
(`Number of saves: `, `Number of continues: `, `Number of game overs: `) beside `Opening movie`, `Exit movie`,
`New Game EX` and `Parts Research`, which places those two words with the save screen rather than with the title.


## Checks

```sh
godot-dotnet --headless --path . res://tests/title_contracts.tscn -- --install-root=.work/install-test
godot-dotnet --headless --path . res://tests/movie_contracts.tscn -- --install-root=.work/install-test
gamescope --backend headless -w 1280 -h 720 -W 1280 -H 720 -- \
    godot-dotnet --fixed-fps 60 --display-driver x11 --audio-driver Dummy --path . res://tests/title_contracts.tscn \
    -- --install-root=.work/install-test --capture=.work/captures
gamescope --backend headless -w 1280 -h 720 -W 1280 -H 720 -- \
    godot-dotnet --fixed-fps 60 --display-driver x11 --audio-driver Dummy --path . res://tests/movie_contracts.tscn \
    -- --install-root=.work/install-test --capture=.work/captures
```


## Newly established retail assets (`Wild3Font`, `SYS/SYS.BIN`, `Wild3BgmArchive`)

- **Retail bitmap font (`gameplay/Wild3.Gameplay/Wild3Font.cs`)**: The executable (`SCUS_972.03`) holds the 4-bit anti-aliased glyph bitmaps directly in-image at `0x00477950` (24x24, 288 bytes/glyph, Style 0), `0x0048F6B0` (Style 1/2), `0x004A7410` (Style 3), `0x004BF170` (16x16, 128 bytes/glyph, Style 4), and `0x004C9AF0` (Style 5), indexed by the 11-group table at `0x002B3490` with proportional `(sbyte leftBearing, byte advance)` metrics at `0x002B3876`. `RetailContent.CreateGodotFont()` builds a Godot `FontFile` directly from these bitmaps and metrics.
- **`SYS/SYS.BIN` & `STG/STGOBJ.BIN`**: Pointer-table archives based at `0x01D00000` whose texture/UI blocks decompress with the same LZSS ring expander (`Wild3PackedBlock.Expand()`).
- **Title art & logo**: Drawn from the attract stage (`STG/STGMAP.BIN` slice 904, Pictures 1-3: the gold Wild Arms 3 logo, 768x256 across three 256x256 sheets; Picture 0: the legal lines).
- **Title music & EX File Music Box (`gameplay/Wild3.Gameplay/Wild3BgmArchive.cs`)**: `SCUS_972.03` holds the 126-track sector table for `BGM/WA3BGM.DAT` at `0x002D2800` (2048-byte stereo-interleaved PS2 SPU2 ADPCM at 48 kHz, indexed 1-to-1 by track ID `0..125`), plus the 60-entry EX File Music Box track ID table at `0x002F10D0` and Shift-JIS label pointer table at `0x002E6894` (starting at entry 0 = Track `7` `"TITLE"`, 74.9s; unlocked via `Flag[3968 + trackId] = 1` at `0x001A0600`/`0x001A0664`).

## Retail Title Extras & Memory Card Slots

- Draws the console's title picture as a retail longplay of the US disc shows it: black, the gold logo of slice 904 Pictures 1-3 side by side at (0, 28), and the two legal lines out of Picture 0 at (64, 392) and (64, 416). Picture 0 keeps each 512-wide line as two 256-wide halves 48 rows apart (the "Presents" card at rows 0/64 and 32/96, the legal lines at rows 128/176 and 152/200, `PUSH START button` at row 224). The key art (Picture 43) and the small logo (Picture 42) are not on the retail title. It also uses the retail 24×24 bitmap font (`Wild3Font`), title BGM (`BGM/WA3BGM.DAT`), and system SFX (`SYS/SYS.BIN` block 12).
- Supports 3 Memory Card save slots (`ps_left`/`ps_right`) with non-mutating `Wild3SaveSummary` previews, 30-second idle opening movie attract loop (`MV/WA3OP.PSS`), EX File Sound Test (`PlaySoundTestTrack`), and `M`-key master audio mute.

## The boot and the title, as a retail longplay shows them

Measured off LongplayArchive's "Longplay of Wild Arms 3 (1/4)" (NTSC, US disc), at the console's 60 frames a second;
`scenes/title/TitleSequence.cs` plays it the same way and `tests/TitleContracts.cs` checks it.

| Step | Frames | What the screen shows |
| --- | --- | --- |
| Opening movie | its own length | `BGM/OPEN01.PSS`, from switching on |
| Black | 240 | |
| Presents card | 120 in, 180 held, 120 out | Picture 0 rows 0/64 and 32/96 at (64, 192) and (64, 224) |
| MEDIA.VISION card | 576 | slice 904's Picture 4, a 512 by 256 sheet (plain logo above, logo with its arc below), its halves drawn at (138, 139): straight after the Presents card the logo grows up from its baseline over 136, the arc sweeps in from the left 2 pixels a frame over 176, it holds 152 and fades over 112 |
| Black | 70 | |
| Title arrives | 8 | the logo shrinks from 2.5 times its size about (320, 155) as it fades in |
| Title waits | until Start | `PUSH START button` (Picture 0 row 224 at (192, 320)) blinks 30 frames on, 30 off |
| Start | 120 + 15 | the logo fades out linearly, then 15 frames of black |
| Menu window | | appears in a single frame |

Start skips the movie and the cards.

## The Load window

The window after Start is the retail Load window, measured off the same longplay on the 640 by 448 screen: a dark
`Load` tab at (10, 20), the choices' panel at y 47, the two Memory Cards' panel at y 87 and the description pane at
y 285, all tan with fine dark stripes. The choices are the executable's own words `Load` and `New Game`; this game adds
`Setting` after them. `SLOT 1` and `SLOT 2` each hold 15 files, `01` to `15`, 40 pixels apart, and a card with no save
shows `No Wild Arms 3 save data detected.`

- The window opens with the cursor on SLOT 1's file 01. Left and Right walk a card's 15 files, Up and Down change
  card, and Circle loads the chosen file. Triangle opens copy and delete.
- Up from SLOT 1 (or Cross) goes to the choices, and the files hide: the cards show only their names. Left and Right
  move between the choices; Down from `Load` goes back to the files.
- `New Game` dims the window and asks `Start a new game?` with `YES` over `NO`, the cursor on `NO`. `YES` goes straight
  to the opening stage. `Setting` opens the settings window.

Saves are 30 files, card `n`'s file `f` being file `n * 15 + f`; files 0 to 2 keep their earlier names, so earlier
saves stay where they were. The window writes in the executable's 16 by 16 face (style 4) at its own size, whose widths
are the longplay's (`New Game` 88 pixels against 87, the card note 300 against about 292), in the dialogue's measured ink
(46, 27, 0) and a slot green of (6, 61, 1); its tan stripes are (145, 127, 78) and (133, 118, 67). The box on the chosen
choice stays while the cursor is on the files, as the longplay shows it on `Load`. `SLOT 1` and the file numbers are in
the bold slab-serif face of `SYS/SYS.BIN` block 1: a 512-wide 4-bit sheet (read 256 wide it looks like two images
interleaved row by row) whose row 40 holds 12 by 16 cells `A`-`Z`, `0`-`9`, `:`, `/`, `?`, `!`, `.`, `-` (a space advances one cell), a pixel's
value being its coverage with 13 solid. `SLOT 1` is six cells, 72 pixels, against the longplay's 71. Measured rows on the 448-line screen: the tab's `Load` at
(16, 29), the choices at y 58, the cards from y 103 (87 apart) with `SLOT` 2 and their file numbers 64 below, and the choice box 2
pixels left of and above its word, 10 wider and 21 tall.

A glyph's 4-bit coverage is drawn as twice its share of opaque, clamped: the console's alpha counts 0x80 as opaque, and
the longplay's words carry that much ink (`New Game` sums 46065 of darkness over its background, ours 44598; with a
plain linear coverage, 32291).

The panels sit in a frame with a light outline and light tan between them, and each carries a dotted dark line inside
its left and bottom edges, as the longplay shows. The window is drawn by this game in the measured places and colours:
the retail panel and icon pictures (the tab's outline, the bevelled cursor) are not assembled from `SYS/SYS.BIN` yet, .

## Captures

The engine keeps the screen in linear light (HDR 2D) and the display encodes it to sRGB. The contracts' captures
encode the screen the same way before saving it, so a capture shows what the display shows and can be set beside a
retail capture.
