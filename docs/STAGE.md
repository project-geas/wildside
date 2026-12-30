# The stages

Wild Arms 3's stages live in the `STG` containers of the player's own disc. Everything below was read off the
installed disc; nothing from the disc is committed with this repository. What is not established is said so.

## The stage modules: `STG/STGEVTP.BIN`

78 modules of exactly 0x40000 bytes each. A module opens with a 0x40-byte header:

| Offset | What |
| --- | --- |
| +0x00 | the magic `MWo3`, in every retail module |
| +0x04 | a count: 83 for the world map, 60 for `t01.bin`, 57 for `d01.bin`, 13 for `e02.bin`. What it counts is not established. |
| +0x08 | the base `0x008B0000`, in every module, that the module's own addresses are relative to |
| +0x0C | the offset of the module's own data. The module's own code runs from +0x80 to here, and its data begins here. |
| +0x10 | the size of the module's own data body. The data block opens with sixteen empty words and then holds a body of this size. |
| +0x14 | a word of the module's own. What it says is not established. |
| +0x18 | the address where the module's own data ends. |
| +0x1C | the same address, which every retail module writes twice. |
| +0x20 | the stage's name, ASCII, zero padded |

The 78 names, in file order: `outmap.bin`, `t01.bin`..`t13.bin`, `d01.bin`..`d04.bin`, `d50.bin`, `d06.bin`..
`d35.bin`, `d37.bin`..`d40.bin`, `e02.bin`..`e06.bin`, `e08.bin`..`e16.bin`, `e21.bin`..`e24.bin`, `t99.bin`,
`t98.bin`, `d05a.bin`..`d05d.bin`, `d05.bin`. The disc names stages the game does not ship as modules of their own
— `D36`, `E01`, `E07`, `E17`, `E18` — and ships modules it does not title — `d05a.bin`..`d05d.bin`, `t98.bin`,
`t99.bin`.

**The module's own data.** The block that follows the module's code opens with sixteen empty words and then holds the
module's own body, and the header gives the body's size: in all 78 modules the data block is the sixteen words plus
the body the header gives. The body holds the addresses of the code the module runs — the addresses of the module's
own code and the addresses of the retail executable's own code — and the names the module gives its stages. Only the
attract stage names anything: its module, `t99.bin`, holds thirty addresses of code and four names, `- Demo
Version -`, `Prologues`, `Ruin of Memories` and `Movie`. `Wild3StageModule.Data`, `Wild3StageModule.Addresses` and
`Wild3StageModule.Names` read them.

**The code is native.** Every module's own region is MIPS code, and the region that follows it is shared runtime
code: the same bytes appear in all 78 modules, and 96% of the tail of every module decodes as instructions. The
stage's logic is the game's own compiled program, not a bytecode script. The bytes that follow a module's own data
hold more of that code: **75** of the disc's 78 modules hold some there — `t01.bin` holds 26,903 bytes of it — and the
other three, the world map's module `outmap.bin`, `d03.bin` and `d50.bin`, leave it empty. The retail executable agrees: its ELF
program headers hold 259 further loadable segments at the modules' own base `0x008B0000`, one per module, each
with no file data and a memory size of its own.

**What this means for the interpreter.** The stage *modules* are the retail's own compiled program, not a bytecode
script: an interpreter cannot run them. But the event data below holds the disc's own **opcode stream**, and the
interpreter runs that. The game's stages are run by the game's own scripts over the disc's own content, and the
stage's content is what the containers below hold.

## The event data: `STG/STGEVTD.BIN`

The file the game loads at `0x00700000` holds **seventy-eight stage images**, one after another, one for every stage
module of the game, each beginning with its own header. An image opens with nine header words, then a table of seven
addresses at its own +0x24, then the image's own data from +0x40.

**Finding the images.** The retail executable says where each stage's image begins: the table at `0x002D3E2C` holds
seventy-eight sector numbers, and the image of the stage module with that number begins at that sector of the file. The
loader reads the table with the number of the stage module the game is about to run, and reads that image from the disc
into the buffer it loads at `0x00700000`.

**The program of an image.** The first word of the image's own table of seven addresses names the program's address and
the second names the colour table. The tables of the first seventy-three images name the program at the image's own
`+0x40`; the tables of the train's stages name it further into the image, at `0x726F00` and four other places. The
program of each of those five is the program of the stage a new game begins in.

Here is where every image lies, and what it holds:

| Image | Place in the file | Program at | Things | Instructions | Opcodes |
| --- | --- | --- | --- | --- | --- |
| 0 | `0x000000` | `0x00700040` | 200 | 250 | 20 |
| 1 | `0x09F000` | `0x00700040` | 301 | 255 | 117 |
| 2 | `0x14E800` | `0x00700040` | 321 | 255 | 115 |
| 3 | `0x266800` | `0x00700040` | 401 | 255 | 121 |
| 4 | `0x384000` | `0x00700040` | 211 | 255 | 115 |
| 5 | `0x4A3800` | `0x00700040` | 301 | 255 | 120 |
| 6 | `0x592800` | `0x00700040` | 311 | 255 | 116 |
| 7 | `0x659800` | `0x00700040` | 301 | 255 | 117 |
| 8 | `0x745800` | `0x00700040` | 301 | 255 | 117 |
| 9 | `0x80B800` | `0x00700040` | 301 | 255 | 119 |
| 10 | `0x908800` | `0x00700040` | 201 | 255 | 123 |
| 11 | `0x9BC000` | `0x00700040` | 201 | 255 | 117 |
| 12 | `0xA56800` | `0x00700040` | 301 | 255 | 116 |
| 13 | `0xAEA000` | `0x00700040` | 301 | 255 | 115 |
| 14 | `0xB87000` | `0x00700040` | 500 | 255 | 112 |
| 15 | `0xC31000` | `0x00700040` | 401 | 255 | 114 |
| 16 | `0xCC0800` | `0x00700040` | 801 | 255 | 115 |
| 17 | `0xDA6000` | `0x00700040` | 401 | 255 | 112 |
| 18 | `0xE54000` | `0x00700040` | 399 | 255 | 120 |
| 19 | `0xF36800` | `0x00700040` | 421 | 255 | 113 |
| 20 | `0x1039800` | `0x00700040` | 401 | 255 | 110 |
| 21 | `0x1126000` | `0x00700040` | 221 | 255 | 113 |
| 22 | `0x11B0800` | `0x00700040` | 501 | 255 | 123 |
| 23 | `0x1280000` | `0x00700040` | 304 | 255 | 115 |
| 24 | `0x131F000` | `0x00700040` | 601 | 255 | 124 |
| 25 | `0x13FA000` | `0x00700040` | 401 | 255 | 118 |
| 26 | `0x14A0000` | `0x00700040` | 301 | 255 | 116 |
| 27 | `0x157B800` | `0x00700040` | 301 | 255 | 121 |
| 28 | `0x1667000` | `0x00700040` | 501 | 255 | 119 |
| 29 | `0x172B000` | `0x00700040` | 405 | 255 | 118 |
| 30 | `0x17F0000` | `0x00700040` | 503 | 255 | 115 |
| 31 | `0x18BB000` | `0x00700040` | 303 | 255 | 122 |
| 32 | `0x19A0000` | `0x00700040` | 701 | 255 | 112 |
| 33 | `0x1A50800` | `0x00700040` | 601 | 255 | 123 |
| 34 | `0x1B6A800` | `0x00700040` | 301 | 255 | 115 |
| 35 | `0x1C0F800` | `0x00700040` | 403 | 255 | 113 |
| 36 | `0x1CBF000` | `0x00700040` | 321 | 255 | 118 |
| 37 | `0x1D74800` | `0x00700040` | 401 | 255 | 111 |
| 38 | `0x1E03000` | `0x00700040` | 439 | 255 | 117 |
| 39 | `0x1EEB800` | `0x00700040` | 301 | 255 | 114 |
| 40 | `0x1FA3000` | `0x00700040` | 401 | 255 | 115 |
| 41 | `0x2030000` | `0x00700040` | 403 | 255 | 116 |
| 42 | `0x2140000` | `0x00700040` | 370 | 255 | 116 |
| 43 | `0x224D800` | `0x00700040` | 553 | 255 | 120 |
| 44 | `0x233B800` | `0x00700040` | 409 | 255 | 116 |
| 45 | `0x2402000` | `0x00700040` | 920 | 255 | 122 |
| 46 | `0x24C7000` | `0x00700040` | 501 | 255 | 115 |
| 47 | `0x2588800` | `0x00700040` | 700 | 255 | 113 |
| 48 | `0x2647000` | `0x00700040` | 401 | 255 | 115 |
| 49 | `0x26ED800` | `0x00700040` | 407 | 255 | 119 |
| 50 | `0x2800800` | `0x00700040` | 601 | 255 | 121 |
| 51 | `0x2875800` | `0x00700040` | 751 | 255 | 121 |
| 52 | `0x28EE000` | `0x00700040` | 301 | 255 | 121 |
| 53 | `0x295F800` | `0x00700040` | 51 | 255 | 119 |
| 54 | `0x2A58000` | `0x00700040` | 0 | 255 | 115 |
| 55 | `0x2B13000` | `0x00700040` | 0 | 255 | 113 |
| 56 | `0x2BD7000` | `0x00700040` | 21 | 255 | 114 |
| 57 | `0x2C5D800` | `0x00700040` | 21 | 255 | 121 |
| 58 | `0x2CE4000` | `0x00700040` | 0 | 255 | 113 |
| 59 | `0x2D9E800` | `0x00700040` | 51 | 255 | 124 |
| 60 | `0x2E2B000` | `0x00700040` | 0 | 255 | 126 |
| 61 | `0x2EB5000` | `0x00700040` | 21 | 255 | 117 |
| 62 | `0x2F54000` | `0x00700040` | 11 | 255 | 113 |
| 63 | `0x2FF6000` | `0x00700040` | 0 | 255 | 113 |
| 64 | `0x307F800` | `0x00700040` | 21 | 255 | 115 |
| 65 | `0x3105800` | `0x00700040` | 0 | 255 | 109 |
| 66 | `0x318F000` | `0x00700040` | 0 | 255 | 117 |
| 67 | `0x3200000` | `0x00700040` | 21 | 250 | 20 |
| 68 | `0x326E000` | `0x00700040` | 41 | 250 | 20 |
| 69 | `0x32DE800` | `0x00700040` | 101 | 250 | 20 |
| 70 | `0x334C800` | `0x00700040` | 31 | 255 | 122 |
| 71 | `0x33F8000` | — | 6 | — | — |
| 72 | `0x3403800` | — | 6 | — | — |
| 73 | `0x340A000` | `0x00726F00` | 0 | 255 | 120 |
| 74 | `0x34F6800` | `0x007247A0` | 0 | 255 | 120 |
| 75 | `0x35E0000` | `0x007240E0` | 0 | 255 | 120 |
| 76 | `0x36C8800` | `0x007287C0` | 0 | 255 | 120 |
| 77 | `0x37BA000` | `0x0072D040` | 0 | 255 | 120 |

**The addressing rule.** Every address inside an image is written against the address the first image is loaded at,
`0x00700000`, so an address names the same place in every image and the image's own place in the file is added to reach
it. The rule holds for the whole file: every address of every table of every image lies inside its own image.

**The header.** The nine header words are the image's own. The first names the image's table of things and the third
names where that table ends; the fourth is zero; the second, the fifth, the seventh and the eighth name four more places
inside the image, the last two of which begin with the four bytes `SShd`; and the sixth and seventh hold two numbers each,
`0xFFFFFFFF` where the image names none. The seven words at +0x24 name seven places: the first names the program, the
second the colour table, and the five after that name the program again — save in the five images whose program lies
elsewhere in the image, and in the two images that hold no program at all and name one address for everything.

**The images that hold no program.** The attract stage's own image and the image of the stage the retail runs its opening
movie behind hold no program. Their tables name one address for all seven of their words, and there is nothing at that
address that is a record: the attract stage's image holds the names of its stages there, and the other's holds a table of
numbers. An image holds a program when the slot at the address its own table names is a record or an empty slot.

**The program.** The program is a fixed slot of 1024 bytes at the address the image's own table names. It is written in
the disc's own framing: the program is a run of **four-byte slots**, and a slot is a record of an opcode byte, the **two**
operand bytes the opcode takes, and the byte `0x7F` that ends the record. Every program on the disc is exactly 256 slots
long, and every opcode takes exactly two operand bytes.

The disc leaves some slots empty: a slot it wrote nothing in holds four zero bytes, and the byte that ends such a slot
is `0x00` rather than `0x7F`. An empty slot holds no instruction. The world map's own program holds five empty slots and
the other programs hold one each — the world's program is the only one of the seventy-six that opens with a header record
of its own, whose opcode is `0xDF`; the other seventy-five open with an empty slot.

The grid is the disc's own: of the 256 slots of every program on the disc, every one is either empty or ends with the byte
`0x7F`, and no slot is anything else. A handful of the operand bytes of the disc's programs are `0x7F` themselves, which
is what makes the grid look ragged at those places; the slot still ends where the grid says it does.

The world's program is the header record `DF DF DF` and **250 instructions**, ending at `0x00700440`, over **20 distinct
opcodes**. Most of the other programs hold **255 instructions** each, over between 115 and 121 opcodes.

**The colour table.** The region at `0x00760440` is the console's own colour table: 256 entries of four bytes, red, green,
blue and alpha. The first entry is black and clear; the other 255 carry the alpha `0x7F` the console's graphics draws
them with. Each image has a colour table of its own, and the palettes differ from image to image.

**The stage's things.** The header's first word names the image's table of **things**: the stage's own things, each of
which is a record in the image. The table's length is the distance from the header's first word to the header's third,
divided by four.

**The script headers.** The images hold the headers of the scripts they serve: the blocks that open with the four
bytes `SShd`. The disc holds **133** of them, and every one of them is laid out the same way:

| Offset from the magic | What |
| --- | --- |
| +0x00 | the four bytes `SShd` |
| +0x04 | nothing: the number `0xFFFFFFFF` |
| +0x08 | 128, the size of one entry of the script |
| +0x0C | a size, or nothing: the number `0xFFFFFFFF`. 52 of the 133 name one |
| +0x10 | 258, the number of entries of the script |
| +0x14 | the size of the script's own data |
| +0x18 | that size plus 784, which is the size of the script's data and its header together |

**The script's own data.** The data a header gives the size of is not empty. Every script of the disc lays it out the
same way: the disc fills the first **88 bytes** with the byte `0xFF`, then writes a ramp of counting bytes — `0x00`,
`0x00`, `0x00` and `0x01` to `0x7F` — then a run of halfword offsets that rise, and then the rest of the script's own
data. The run holds from **2** offsets to **93**, and what follows it from **66 bytes** to **2846**; of the 133 scripts
of the disc, **123** hold a body of their own. `Wild3EventScriptHeader.Data`, `.Offsets` and `.Body` read them.

**The body's own form.** What follows the offsets is the disc's own form, and the disc writes that form in many other
places: it is a run of **sixteen-byte records** that carry a number which rises — the event data holds six thousand
such runs, of forty-eight records each, over and over. What the offsets name, and what the records are for, is not
established.

**The train's stages are one stage.** The images of the stage modules **18** and **73** to **77** — `d50.bin` and the
train's five — hold the same two scripts, byte for byte, and the same program and the same thing table: the disc
ships one stage's event data six times over. Every other script of the disc is its own.

**A script that runs past its image.** The addresses inside an image are written against the address the event data is
loaded at, so a script's own data may reach past the end of the image that holds its header. One script of the disc
does: the last script of the image of the stage module **16** runs **740 bytes** past the end of that image, into the
image that follows it. The reader therefore finds the headers inside one image and reads their data out of the whole
file.

The magic sits sixteen bytes into the block; the word before it is the block's own address when the header gives one,
and the two words before that are two more sizes of the script. What any of these sizes count is not established. The
headers stand in the images like this: one in the world map's own image, fourteen in the image 1, six in the image 2,
seventy-nine in the image 3, two in the image 4, one in the image 5, fifteen in the image 6, one in the image 7, one in
each of the images 8, 9 and 10, and twelve in the image 10. `Wild3EventScriptHeader` reads them and
`Wild3EventImage.ScriptHeaders` holds the ones of an image.

**The opcode byte names a thing.** The opcode byte of a program instruction is an index into the stage's table of
things: the thing an opcode stands for is the entry of that number. The world's program makes this plain. Its twenty
opcodes are `0x00 0x01 0x05 0x09 0x11 0x19 0x22 0x2A 0x32 0x3A 0x43 0x4B 0x53 0x5B 0x64 0x6C 0x74 0x7C 0x85 0x8D`, and
the things they name carry exactly the world's own words:

| Opcode | The thing it names | Opcode | The thing it names |
| --- | --- | --- | --- |
| `0x4B` | "The Telepath Tower releases a sound like a scream of death." | `0x53` | "Telepath Tower #13 is at battle readiness Level Thirteen." |
| `0x5B` | "Telepath Tower #15 is at battle readiness Level Fifteen." | `0x64` | "West from here is the mining town of Little Rock." |
| `0x6C` | "Nobody could leap across this ravine." | `0x74` | "East Highlands Station, where the sun sets." |
| `0x7C` | "Always save regularly." | `0x85` | "Construction suspended due to tunnel collapse." |
| `0x8D` | "You can't carry any more 11." | | |

The operands of an instruction are drawn from the same alphabet: apart from the header record's own `0xDF`, the world's
program uses no byte outside those twenty, in the opcode place and in the operand places alike.

The other eleven of the twenty are things of the world map that carry no words: they hold numbers and links instead, in
a tree of tagged pairs. The program is a flat list. Over three of the disc's programs, no column of a record agrees with
any column of the record that follows it, so nothing on the disc says how the retail walks it.

**How long an instruction is.** The disc's framing says how long an instruction is: a record is four bytes, the opcode,
two operand bytes and the byte `0x7F` that ends it. Every opcode of every program on the disc takes exactly **two**
operand bytes, so the length of an instruction is known before it is read and needs no table of lengths. The byte that
ends a record is what tells an empty slot from a record: the empty slots end with `0x00` and hold no instruction.

**The other images.** The seventy-five other images that hold a program hold their own tables of things, and those
tables hold their own things in their own order. The correspondence between an opcode and a thing is plain in the world's own image, where the opcode
byte is the index of the thing it names; it does not carry over to the other images, whose tables are not in the
world's order.

**The table does not always reach the opcode.** The images that share the world's program hold tables of 21, 41 and
101 things, while that program uses opcodes up to `0x8D`, which is 141. The image of the stage `e16.bin` holds no things
at all, and its program uses 117 opcodes. The opcode is therefore not always the number of a thing,
and the disc's own tables are not the whole of what an opcode stands for.

**The records have kinds.** A record opens with a byte that says what kind of record it is, and the kinds are the disc's
own vocabulary: the same numbers the opcodes run over. The world map's table of 200 things holds 182 records of the kind
`0x0B`, ten of the kind `0x00`, four of the kind `0x01`, two of the kind `0x08`, one of the kind `0x0E` and one of the
kind `0x1A`. The kind `0x0B` is the kind that carries a message — 118 of the world map's 129 messages are of that kind,
and the other eleven are of the kinds `0x00` and `0x08`. Forty-three of the images' tables open with a record of the
kind `0x01`, and the rest open with a record of their own kind.

**The tables are chains.** A table of things is a stream of records, and the addresses the table gives point into that
stream, so the same record can be named from two places. The table of the stage a new game begins in is a chain of
eighteen-byte nodes: a byte of the kind `0x10`, two bytes of `0xFFFF`, a number, eight empty bytes, a byte of the kind
`0x01` and the address of the next node. A node hangs lists of sixteen-bit numbers off it, each number introduced by a
byte of the kind `0x17`, and a list that outgrows its node continues in a node of its own. The table of the world map
is not chains but messages: 182 of its 200 records are of the kind `0x0B`, and the kind `0x0B` is the kind that carries
a message. The numbers the chains hold are in the same space as the values a program names.

**The chains name the places the stage's own things stand at.** The fifteen chains of the stage a new game begins in
carry numbers of their own — the numbers 906 to 913 — and each names a place inside the stage's own image. The place
holds the chain's own body: the stage's own numbers and the names of what stands there. The numbers are written in
lists, and a list opens with the bytes `13 12 10` and then the numbers, each of them two bytes, every number after
the first with the bytes `12 10` before it. The stage a new game begins in holds 1015 such lists and the world map
holds 239.

The seven-number list is a place. Its first three numbers are the height and the two directions of the plan, the next
three are the links the place has — the disc writes `0xFFFF` for a link it has not — and the last is the number of the
thing that stands there. The chain that names the place `0x007DC917` writes `0xFFF0`, `0x03E8`, `0x01F4`, `0xFFFF`,
`0xFFFF`, `0xFFFF` and `0x002D`: a height of minus sixteen, a thousand in one direction, five hundred in the other,
three links of none, and the number forty-five. The stage's own field reaches from `4797.85` to `6401.32` in one
direction and from `-1.19` to `1600` in the other, so the numbers of the places are in the stage's own frame and not
in the disc's world frame.

**The disc writes its addresses as three bytes.** The chain's node is exactly eighteen bytes, and it is a kind, two
bytes of `0xFFFF`, a number, eight empty bytes, a byte of the kind `0x01` and the address of the body — and that
address takes three of the eighteen bytes. Every address the disc writes inside an image is a whole address written
this way, so the addresses of the event data never reach past `0x00FFFFFF`.

**The grammar of a chain's body.** A chain's body is a run of the disc's own records, and every record is a byte of a
kind and what that kind carries. The kinds the grammar explains are these:

| the record | what it carries |
|---|---|
| `01` | a whole address of three bytes |
| `0D`, `0E`, `10`, `11`, `17`, `18` | a number of two bytes |
| `0F`, `FF` | a number of four bytes |
| `12 10` | a number of two bytes |
| `12 15` | a number of three bytes |
| `13 12 10` | a list of numbers, each of them two bytes, every number after the first with the bytes `12 10` before it |
| `13 10` | a number of two bytes |
| `14` | nothing: it marks the record that follows it |
| `0B` | a record of its own: the kind of the record it opens, the byte `10` that marks a number, and that number of two bytes |
| `1A`, `1B` | a byte of its own and a number of two bytes |
| `00` | a run of numbers of two bytes, ended by the number `0xFFFF` |
| `02`, `04`, `08` | nothing of its own: the record that follows is its operand |
| `03` | a byte that says what the message is, and a number of two bytes |
| `03 03` | the window the message is drawn in: five numbers of two bytes |
| `06` | the console's own text, ended by a zero byte |

The kind `0x7C` is a pointer as well: `7C 01` and then a whole address of three bytes. A record of a kind the grammar
does not explain ends the walk, so the lists a chain's body holds are read as far as the grammar goes.

**The kind `0x0B` opens a record.** The byte `0x0B` is not a record of its own: it opens one. It is followed by a run
of the record's own kinds, then the byte `10` that marks a number, and then that number of two bytes. A run that names
a body carries the address of that body after the number, written as three bytes. The kinds that name a body are the
byte `0x14` and the byte `0x13`, and the byte `0x09` in front of one of them names one too: so the record of the kind
`0x14` takes eight bytes, the record of the kind `0x13` takes eight, the record of the kinds `0x09` and `0x14` takes
nine and the record of the kinds `0x09` and `0x13` takes nine, and every other run ends the record at the number. Over
the disc's own event data the rule reads **one thousand eight hundred and thirty-nine of the one thousand eight hundred
and sixty** records of the kind `0x0B` through to a record the disc's own vocabulary explains. The kind `0x0B` is also
the kind that carries a message: the byte `0x03` and the window the message is drawn in follow the head, and then the
console's own text.

**Three kinds of a record take the record that follows them as their operand.** The byte `0x02`, the byte `0x04` and
the byte `0x08` carry nothing of their own: the record that follows one of them is its operand, and it is read with
the same grammar as any other record. A list of numbers that stands under one of them is a list of the chain's body as
much as a list that stands at the top of it, and reading the bodies without them loses them: the chain that carries
the route holds a list of the single number `500` that stands under the byte `0x02`, and the run of numbers that
names the things of the stage is `400`, `500`, `505`, `510`, `515`, `520`, `521`, `525`, `600`, `700`, `720` and `800`
— a run with a hole in it until the operand is read.

**The message and its window.** The byte `0x03` opens a message of the disc's own, and the byte that follows it says
what the message is. The byte `0x03` says the message is drawn in a window, and the window takes five numbers of two
bytes; the byte `0x06` then opens the console's own text, which ends at a zero byte. Any other byte says the message
is a number of two bytes, and the text follows it in the same way. The text is the game's own dialogue: the chain
that carries the route holds the message "My apologies for all the trouble."

**What a chain's body holds.** The body of the chain of the stage a new game begins in that names the place at
`0x007DC917` holds that place and three more lists. The body of the chain that carries a route holds eighty-one
lists: the place, a run of thirty triples of a route, seven colours of the stage, two lists of its own, and then a
second group of the same shape further along the body — another run of colours, of another hue, and more triples. A
colour is three numbers of the disc's own — `3686`, `2867`, `2457` — and a number of its own. The last of the
eighty-one is the list of three zeros the disc writes at the end of the body, and the body holds a message and its
text before it.

**The bodies of the disc's things.** A thing of the form `0B 14 10` and its own number and a whole address names its
own body at that address, and the body is the thing's script. The body runs to the byte before the next thing's record,
and the byte there is the body's own end marker, the byte `0x00`. Every one of the **eight hundred and seventy-four**
bodies the disc's things name ends with that marker.

The body's records are the disc's own records: a record opens with an opcode and carries the operands that opcode takes.
The opcode of a program names a thing of the stage's own table, and that thing names the body that says what the
opcode does: of the world's two hundred and fifty instructions, **two hundred and eighteen** name a thing that holds a
body of its own, and of the world's two hundred things, **one hundred and eighty-two** name a body.

The bodies name their own records. The byte `09` and a whole address names the record at that address inside the body,
and the record of the form `0B 09 14 10` and a number and a whole address names the record that carries that number.
Over the disc, **nine hundred and twenty-five** things name a body between them, and five hundred and five of those
bodies hold no record at all: the body is its own end marker and nothing more.

**The measure of the body's grammar.** The bodies are measured the way the chain bodies are measured: the scan walks
every body of every image with the disc's own grammar and says what it meets. The disc's bodies hold **two thousand
four hundred and ninety-three** records over **one hundred and thirty-four** opcodes, the grammar reads **two thousand
two hundred and fifty-two** of them, and the walk **stops in two hundred and forty-one** of the eight hundred and
seventy-four bodies. Six hundred and thirty-three bodies are read to the end, and five hundred and five of them are
empty. The commonest opcode the walk stops at is the byte `0x3F`, in **thirty-four** bodies; after it come the byte
`0x08` in twenty-one, the value `0x12` in thirteen, the byte `0x09` in ten and the byte `0x15` in five.
`Wild3EventImage.ScanBodyOpcodes()` holds the scan of one image and `Wild3EventData.ScanBodyOpcodes()` the scan of
every image of the disc.

**The measure of the grammar's progress.** The disc's chain bodies are measured the way the disc's programs are
measured: the scan walks every chain body of every image with the disc's own grammar and says what it meets. Over the
disc's **four hundred and twenty-one chain bodies** the grammar reads **ten thousand nine hundred and eighty-one
records** and **stops in a hundred and thirty-one of the bodies**. The chain bodies use **eighty kinds** of
record, and the grammar explains **seventeen** of them outright; four more are read in part — the three operators and
the value that marks the width of a number are read, but the walk stops at them where the bytes that follow them are of
a shape the grammar does not know. The commonest kind the walk stops at is the byte `0xFE`, in **thirteen** bodies,
and after it come the value `0x12` in seven, `0x15` in six, `0x1E` in five and `0x19` in four.
`Wild3EventImage.ScanChainKinds()` holds the scan of one image and `Wild3EventData.ScanChainKinds()` the scan of every
image of the disc.

**What is still missing.** The stage a new game begins in holds thirteen of the seven-number lists and its area holds
twenty-nine meshes, and nothing on the disc yet says which prop stands at which place. The grammar of a chain's body is
not finished: the bodies of the stage's chains still stop at records the grammar does not yet explain. The grammar of
a body's own records is not finished either: it stops in two hundred and forty-one of the disc's eight hundred and
seventy-four bodies, and the opcode it stops at most often is the byte `0x3F`. The commonest of
those is now the byte `0xFE`, which the disc writes thirteen times where the walk stops; after it come the value `0x12`,
`0x15`, `0x1E`, `0x19`, `0x80`, `0x76`, `0xC7`, `0xF5`, `0x7F`, `0x7C`, `0x1C`, `0x7A`, `0x25` and `0x7B`. The window
a message is drawn in is known now: it is fourteen bytes, and the console's own text that follows it ends at a zero
byte, and the byte `0x0B` that opens a record of its own is known too.

**What a place is, and what it names.** The seven-number list is a place: its first three numbers are the height and
the two directions of the plan, the next three are the links the place has, and the last is the number of the thing that
stands there. The disc writes the places of a chain in front of the thing they name: the body of the chain that
carries the route opens with a pointer and then the place `65520`, `1000`, `1000`, `65535`, `65535`, `65535`, `29`, and
the body of the chain that names the place at `0x007DC917` opens with the place `65520`, `1000`, `500`, `65535`,
`65535`, `65535`, `45` and then a pointer.

The thing a place names is **not** the stage's own table of things. The table of the stage a new game begins in holds
three hundred and ninety-nine entries, but only its first twenty-six name records of their own — the rest of the table
is a run of consecutive addresses over the empty records of the image and then one address over and over — and of the
numbers the places name, `25` names a chain of the stage's own and `29`, `32` and `45` fall among the empty ones. Two
of the four, `29` and `32`, are things the stage's own program names and two are not, so the table a place's number
indexes is not the table the program's opcodes index either. What the number of a thing indexes is not established.

**The number a chain carries.** The number a chain carries is its own across the disc, and not the number of a thing of
one image: over the disc the chains carry **two hundred and seventy-one distinct numbers**, from `34` to `960`, and the
chains of the stage a new game begins in carry `906` to `913` while the chains of the image of `e22.bin` carry `894`.

**Sixty-three programs in seventy-eight images.** Seventy-six of the images hold a program, and they hold sixty-three
programs between them. The world map's own program — 250 instructions over twenty opcodes — is shared by the images 0, 67,
68 and 69; a second program of 255 instructions over 117 opcodes is shared by the images 1, 8, 11 and 66; a third, over 121
opcodes, is shared by the images 50, 51 and 52; and the program of the stage a new game begins in — 255 instructions over
120 opcodes — is shared by that image and by the five train stages, 73 to 77. The other fifty-nine images hold a program
of their own. The images differ in the things they hold, not in the program they run: the program of an image is the
same 1024 bytes in every image that shares it, byte for byte. The disc therefore holds one copy of each of the
sixty-three programs, and the images only say which of them they run. `Wild3EventData.Programs` holds the programs with
the images that run each of them, and `Wild3Interpreter.Scripts` holds the seventy-six scripts.

**The things carry the game's own text.** A thing is a record: it opens with the bytes `0B 14 10` and its own number, and
it holds links to other records, the window a message is drawn in, and the message itself. A record that carries a
message holds a fifteen-byte window — `03 03`, two words, `18 00`, `20`, a word, `50 02`, `88 00`, `06` — and the message
follows it, ended by a zero byte. The message is the console's own text: the byte `0x11` ends a line, `0x12` ends a
paragraph, `0x0C` names who speaks, `0x16` opens a run the byte after it styles, and a leading `@` or `*` says what kind
of message it is. 129 of the world's 200 things carry a message.

## The stage containers

Three more files hold the stage's content. The animation and the object files each open with a table of addresses into
itself: every address begins one block, the addresses rise, and a zero word ends the table. The map file is cut into
slices instead, and its own table lives in the retail executable.

| File | Address the game loads it at | Blocks | What is in it |
| --- | --- | --- | --- |
| `STG/STGMAP.BIN` | `0x00A00000` | 962 slices | the stage's geometry, its cells and its texture pages, in the game's own format |
| `STG/STGANM.BIN` | `0x01D00000` | 376 | the animations; blocks carry the `ANM` magic |
| `STG/STGOBJ.BIN` | `0x01D10000` | 84 | the stage's objects, in the game's own packed format |

The object's first address (`0x01D00400`) names the animation container's space, not the object's own: a container
can hold an address that belongs to another.

**The map's slices.** The map file is 836,696,064 bytes, which no console holds in memory, so the game reads it a
piece at a time. The retail executable holds the table that says which pieces: at `0x002D2F24` there are 962 sector
numbers, and the slice *i* begins at sector *A[i]* × 2048 into the map file. The first slice begins at the start of
the file, the last at `0x31DEF000` — the final 2048 bytes, which hold the map's own directory of stages — and a zero
word ends the table. The retail's loader at
`0x00161F00` reads `A[i]` and `A[i+1]` and asks for `(A[i+1] − A[i]) × 2048` bytes, so each slice is loaded whole
into a staging buffer at `0x00673C80` before it is used.

**The table that follows the slices.** At `0x002D3E2C` there are seventy-eight rising offsets, one for each stage
module in the order the modules are read, and a further table of thirty-five rising offsets follows them at
`0x002D3F68`. What the seventy-eight name is **not established**: the first is zero, which is where the world map's
own image begins in the event data, but the second is `0x13E`, which lies inside the world map's own program, and the
rest fall in the data that follows it — so they name neither an image nor a program of their own. The table of the
stages' own regions is at `0x002D3FF4`, and it is indexed by a stage's kind, not by its module.

**A slice's blocks.** Each slice opens with a table of the addresses of its blocks, a zero word ends the table, and
the blocks then tile the slice from the slice's own offset `0x200`. The addresses are **slice-relative**: they count
from the base of the map image, so a block's offset in the file is the slice's own offset plus the address less
`0x00A00000`. A block's length is the distance to the next block's address.

There is no bulk block. The largest block in the whole map file is 9.8 megabytes and it holds the map's own
directory; the largest block of a stage is under three megabytes. The map's content is not bit-packed: the numbers in
it are IEEE-754 floats written as they are.

**The stage tags.** Blocks carry the stage they belong to as a three-digit tag: the stage's own id with the kind of
stage as the first digit — `001` for the world map, `213` for the thirteenth event scene (`e13.bin`), `312` for the
twelfth town (`t12.bin`), `612` for the twelfth dungeon (`d12.bin`). Every slice of the map holds two blocks tagged
`213` and two tagged `216`; the rest of its blocks carry other heads.

**The stage block.** A tagged block is a directory rather than a stage's content. The `213` block opens with the tag,
then two counts, then the `ANM` marker (the bytes `0A 41 4E 4D`), then thirteen addresses of records inside the map's
own space, then its own tables of counts and numbers.

**The `213` block's own numbers.** The words that follow the thirteen addresses are the same in every stage of the
disc: six pairs of counts, and forty-two floats that are all zero or one — the disc's own table of orientations. So
the `213` block places nothing itself, exactly as the `216` block does; every `216` block on the disc is the same
eighty bytes. The stage's own data lies in the pictures the `213` block names.

**The cells.** One block of a slice holds the stage's cells. The block opens with its own size in bytes, which is
also where its first cell lies, and the words after it are the offsets of the cells. A cell is forty-eight bytes of
header and then its entries, four words each:

| Word | What |
| --- | --- |
| 0 | the kind of the cell |
| 1 | zero |
| 2 | `32` |
| 3 | how many entries follow |
| 4 | `32` |
| 5, 6, 7 | the place of the cell, as three floats |
| 8, 9 | zero |
| 10 | the number the cell points at |
| 11 | the flags of the cell |

The flags say what the cell is. Bit 29 (`0x20000000`) means the cell stands on the stage's ground; bit 30
(`0x40000000`) means the cell names a place in the stage instead, and then the header's own place is left empty and
the place is written in the cell's entries. Bit 20 (`0x00100000`) is how a flags word is told from four numbers: an
entry whose last word carries that bit is a link to another part of the stage rather than a number.

884 of the map's 962 slices hold cells, 13,944 of them. The world map's slice holds 372, each standing on the ground
with a unit normal under it.

**The objects are boxes, and they place nothing.** The stage's geometry blocks hold, beside the stage's own mesh
records, the records of the objects the stage holds. An object opens with a box: the smallest and the largest place
the box reaches in each of the three directions, and a fourth number the disc writes with it. It then holds the count
of the boxes it is made of and the boxes themselves, each of thirty-two bytes written as two points of four numbers.
The box an object takes up is the union of the boxes it is made of: its far end in each direction is the farthest of
theirs, and its fourth number is the largest of theirs. The world map's slice holds 189 of them.

The disc writes a box for every mesh of an area, and the box reaches exactly as far as the mesh does — the thirty-nine
meshes of the world map's slice each have a box that matches them to the last bit. The box is the mesh's own extent
and not a place in the stage: the meshes of an area stand at the origin and their boxes stand with them. Nothing in the
map places a prop in a stage, and where the props stand is still to be found.

**The stage's own numbers.** The block that follows the stage's `213` descriptor holds the field's parameters. The
world map's are a scale of `-0.5`, a field of 32500 by 12000 units, an offset of `-1100`, a height of `20`, and the
count of the map's cells. The disc writes the first seven as floats and the count as a whole number.

**The stage records.** One block of a slice holds a run of the stage's records: a run of bytes each, each ended by
`0x7F`. The block begins with the disc's own first record, `07 02 04`, and holds 10,524 records, of which 10,257 are
three bytes long and the rest are longer. What the bytes mean is not established.

**The texture pages.** Some of the map's blocks are texture pages: a page opens with its own size in bytes — a power
of two, `0x400` for a 16×16 page and `0x4000` for a 64×64 one — and is followed by the page's pixels, four bytes
each, red, green, blue and alpha. The pages carry the alpha `0xFF` or the console's own `0x7F`.

**The stage's own pictures.** A stage's `213` descriptor names thirteen records of sixteen bytes each inside the map's
own space, and each of those records is four-bit indexed pixels: two pixels to a byte, and every nibble inside the
disc's sixteen-colour range. The attract stage names its records at `0x00C25D70` to `0x00C25EB0` in the
map's own space, and the slice it stands in names thirteen more at `0x00C21A70` to `0x00C21B30`. The palette that
goes with them is the slice's own palette block, and the one the attract stage holds is a thirty-two step
grey ramp: black, then a ramp of greys up to white, each with the console's own alpha `0x7F`. The layout of the sheet
the records sit in is not established.

## The retail executable's stage configuration

The executable's data holds the stage system's own configuration, at `0x004DF27C`:

| Offset | What |
| --- | --- |
| +0x00 | `0x00030002`, the system's own flags |
| +0x04 | `0x20` |
| +0x08 | `0x01D00000`, where the animation image is loaded |
| +0x0C | `0x00700000`, where the event data is loaded |
| +0x10 | `0x00A00000`, where the map image is loaded |

A function at `0x001651F0` turns a stage's "kind" into the address of the data that kind names: `-5` is the map, `-4`
the event data and `-1` the animations; a kind from `0` to `0x383` is an index into a table of 900 words the game
builds at run time at `0x009FF1F0`, and a kind from `0x384` upwards is an index into the animation image's own table
of words. The kinds themselves are the game's own numbering and are not established.

## The stage titles

The retail executable's string pool holds the stages' titles, each beginning with the stage's own id: `001 World Map`
for the world map, `T01 Little Rock` for the first town, `E02 Ka Dingel Top Level` for the second event scene, `D05
From the Top` for the fifth dungeon. The disc titles 77 stages in 80 strings: `D05` has three titles and `D50` two.
The world map's id is the only numeric one; the pool's other numeric heads belong to other text.

The title's id and the module's name agree everywhere but one place: the fifth event scene's module is `e05.bin`,
while the disc spells that stage's id `E094`. The disc's own spelling is what the game shows.

## The stage a new game begins in

The retail's own code says which stage a new game begins in, and it says it in two places. Both places store the same
pair into the retail's pending stage slots: the stage module 18, `d50.bin`, in the map's slice 905.

| Address | Where |
| --- | --- |
| `0x0028E51C` | the retail's own "start a new game" screen, the one that asks the player `Start a new game?` (the word at index 39 of the executable's table) |
| `0x002A757C` | the retail's own title menu, when the player chooses a new game from it |

The retail's title screen also states a stage of its own — the stage module 71, `t99.bin`, in the map's slice 904 —
but that one is the **attract stage**: the stage the title screen runs behind itself. The disc gives it no title of its
own, the executable's table of the stages' titles has no `T99` in it, and the stage's own module names itself a demo
(`- Demo Version -`, `Prologues`, `Ruin of Memories`, `Movie`). The stage a new game begins in is titled: the
executable's string pool calls `D50` **New Runaway Express**, and gives it a second title, **New Runaway Express 2**.

`Wild3Executable.NewGameStage` reads the pair out of the executable's own code, at the address the retail states it at.
`Wild3StageSlots.SliceOf` then finds the map slice of any stage the retail names.

**What the disc holds for that stage.** `d50.bin` is the stage module 18, of kind 3. Its own region gives a field of
4,797.85 to 6,401.32 in one direction, −81.31 to 0 in the next and −1.19 to 1,600 in the third, written as 186 corners
and 128 triangles in twenty-nine pieces of ground, and the stage's own record divides it into twenty cells. Its map
slice 905 holds one cell of the map's own and twenty-nine meshes of the disc's own. The slice holds forty-eight
pictures, twenty-two of them the stage's own, and the picture of the player character among them is the thirty-second:
256 by 256 pixels, in four families of colour.

**The area's meshes.** A mesh of an area is written in the disc's own ground format — the same format the stage's own
ground is written in: a piece of geometry, and for every corner the place it stands at, the place it takes on the
sheet it is drawn from, and the colour it is drawn in. `Wild3Map.Props` reads them.

For the stage a new game begins in, the area holds twenty-nine meshes. Twenty-six of them are the stage's own props,
and every prop stands at the origin: a quad seventy units across, boxes of sixteen by forty-seven by nineteen and
eleven by thirty-three by thirteen, a cube sixty-eight units on a side, and pieces of six hundred and thirty across.
The other three are the world's own ground — one piece of it, with 17,721 corners and 11,373 triangles, over the whole
of the world from zero to 30,000 by 18,000 units. The world map's own area holds thirty-nine meshes in the same way:
its own twenty-eight props, and the world's ground in three pieces, the largest of them the whole of the world map at
32,276 corners and 14,982 triangles, reaching the map's own extent of 32,500 units across. The world's ground is the
same ground in every area — the two big pieces of two areas share 3,308 of their corners — and the stage's own ground
is not it: none of the stage's own corners is a corner of the world's ground, and where the two lie over each other
they are a hundred units or more apart.

Where a prop stands in the stage is **not** written in the mesh: a prop's mesh stands at the origin and says only what
the prop is made of. The stage's own ground and the stage's own cells do not name it, and the `216` block is the same
eighty bytes on every stage of the disc. So the game can draw the shape of every prop the stage holds, and not yet
where any of them stands.

## What the game does with it

`New Game` on the title goes straight to the game proper (the opening movie plays at boot, before the title). The stage scene
(`scenes/stage/`) opens the stage a new game begins in — the stage module the retail's own code names, read out of the
installed executable — and shows it: the stage's module out of the installed event programs, the stage's title and its
tag as the disc spells them, the engine's field handed the stage's document — the stage's own ground, its walk surface
and the player standing on it — the ground drawn with the colour the disc gives each of its corners — reads the
console's colour table off the installed event data, and shows how far the
interpreter has come with the disc's own stage program: how many instructions it holds, how many opcodes they use,
and how many of those the interpreter implements. It then **runs the disc's own program** to its end — every opcode of
the disc's own space is implemented, so no instruction stops it — and says what the program named: the things each
instruction named, and how many of them carry the game's own text. The stage's own cells are read with it: the field the disc divides the stage into, the
corners of each cell and what the disc marks them with. The stage's own pictures are read with it too, and the
picture of the player character among them is shown in the corner of the stage.

## The packed blocks: the disc's own compression

Most of the disc's stage data is packed. A packed block opens with the size the block has once the disc has expanded
it, and then the disc's own stream. The stream is a run of tokens; every eighth token is introduced by a flag byte
whose bits are read from its lowest bit upwards: a set bit is a literal byte, and a clear bit is a back reference of
two bytes. A back reference names a place in twelve bits and a length in the low four bits of its second byte, and
copies three to eighteen bytes:

```
offset = first | ((second & 0xf0) << 4)
length = (second & 0x0f) + 3
```

The copy is read one byte at a time and written one byte at a time, so a reference may copy bytes the expansion has
only just written.

**The window is the block's own.** The expander is the retail's own code, at `0x00165A30` in the executable. It keeps
a ring of 4,096 bytes at `0x001EF000` and **clears it before every block**. The block's expansion is written into
that ring beginning at ring index `0xFEE` (4,078) and wraps round the ring as the expansion grows, and a back
reference reads `ring[offset]` — the block's own output, at ring index `(offset + 18) mod 4096`. A block therefore
expands from itself alone: there is no external dictionary, and nothing of the disc's image takes part. The ring's
clearing is the `bzero` at `0x280360`, the setup at `0x00165BE0`, and the driver at `0x00165C50` reads the block in
8,192 byte pieces.

The check that settles it: the compressed `213` block at the world map's pool offset `0x23C0` (272 bytes expanded)
expands, with this model, byte for byte to the record the disc builds at `0x00C21D40`.

A block that carries a tag opens with a flag byte of `0xFF`, so its first eight bytes are literals and the first four
of them are the tag: `213` for a stage's records, `215` for a stage's own record, `216` for a stage's objects. A
block with no tag but with the disc's own opening of twenty-three bytes is a mesh. The tag sits at the block's fifth
byte, after the size word and the disc's marker byte, and the whole block is the disc's own compressed form: the
stage's own record is read by expanding it.

## The field: the ground the disc gives

A stage's own region holds the stage's field. The region gives three things.

**The extent.** The region's numbers give the field's own extent: the smallest and the largest place in each of the
three directions, and then the scale the field's own places are written at. The attract stage, `t99.bin`,
gives an extent of 20,800 to 22,400 in one direction, −100 to 0 in the next and 6,400 to 8,000 in the third, at a
scale of one.

**The cells.** The region's cells are a table of the offsets of the cells, and then the cells themselves. A cell is a
forty-eight byte header and then the entries the header counts, and every entry is four words. A cell's header
gives the kind of the cell, the place the cell stands at or names, the cell it points at, and the flags that say
what the cell is: a cell that stands on the field's ground carries the ground's normal in its entry, and a cell that
names a place in the field carries that place.

**The ground.** The region's mesh holds the ground itself, packed in the disc's own way. The expanded mesh is a run
of sixteen-byte records. A record that says how many corners follow opens a piece of ground, and every corner takes
three records: the colour the corner is drawn in, the place the corner stands at in the stage's own world, and the
place the corner takes on the ground's texture. A piece of ground is either a **strip** of corners — the corners run on
and the strip is read as the triangles that join them — or a **run of triangles**, each of which keeps its own three
corners. The disc tells the two apart by the words it writes in the record: `0x00000412` in the third word opens a
strip and `0x911DC000` in the second opens a run of triangles.

The attract stage expands its mesh to 14,016 bytes (876 records) and writes 265 corners and 171 triangles
in forty-five pieces of ground. The ground is not flat: the corners stand at heights between −100 and 0, and the
field's own extent says as much.

**The ground's one sheet.** The whole ground is drawn from one sheet, and each of the forty-five pieces takes a rect of
that sheet of its own: the place of the piece's own corners on the sheet. The disc chooses the rect per piece, and the
same rect comes back on two pieces that stand side by side, so the sheet runs on. The rects reach past the edge of the
sheet — the ground's own rects run from −0.6966 to 1.4943 across and from −0.4982 to 1.9997 down — so the sheet is
sampled wrapped. `Wild3StageMesh.Pieces` holds each piece with its own rect.

**The ground is the field's own.** The ground reaches from 20800 to 22400 across and from 6400 to 8000 down, and the
corners stand at heights between −100 and 0. The field is sixteen hundred world units across, and the disc writes its
cells four hundred wide and two hundred deep. The sheet is four hundred world units across as well: thirty-one of the
forty-five pieces take the sheet at four hundred world units to one, so the ground is the one sheet drawn again and
again across the field. The nine pieces of the town's corner take the same sheet at twice the size — two hundred world
units to one — and the five pieces that stand up take it at two different sizes, because they are not flat. The rows of
the field take the same window of the sheet, shifted by a whole sheet's height, which is what a sheet that runs on
does. `Wild3StageMesh.Piece` holds each piece's own place in the stage's world as well as its rect, and
`Wild3StageMesh.Minimum` and `Wild3StageMesh.Maximum` hold the ground's own extent.

**The colour of the ground.** The first of a corner's three records is the corner's own colour: red, green and blue,
and an alpha. The disc writes the whole of a colour as the number 128, and every one of the 265 corners of the stage
the attract stage carries the alpha 128, so the ground is drawn opaque. The blue is never below the green and the green
never below the red in any of the disc's sixty-three colours, and the colours run from a dark blue to the whole of
white: the disc's ground is shaded by the colour each corner carries. The place the corner takes on the texture is the
console's own pair, with the third number the whole and the fourth the disc's own number one written as a whole word.

**The stage's own records.** Every one of the disc's 257 stage regions holds exactly one block tagged `213`, and that
block is the stage's own records: it carries the disc's `ANM` magic eight bytes in, and it names the thirteen records
the stage uses. The map's slices hold the same kind of block: 961 of the map's 962 slices hold exactly two of them each,
1,922 in all.

**The stage's own record.** The block the disc tags `215` holds the field's own cells. The record opens with its own
head — the tag, the number of cells, the number of addresses each cell is given, and the field's own extent — and
then the table of the cells' addresses, and then the cells themselves. A cell opens with its own head and then its
corners: each corner is a place in the stage's own world, and after each place the disc writes a byte that says what
the corner is and a byte that says what may be done at that corner. The cell's own script follows the corners.

The disc holds 257 stage regions and the last of them is empty, so 256 of them hold cells. Most of them hold sixteen
or twenty cells; a few hold twenty-five, and a handful hold fewer. Every corner of every cell on the disc is of the
same kind, and the flags differ: the plain ground carries the flag zero, and the flags that are not zero appear on the
corners of the ground that falls away. The attract stage has sixteen cells, 180 corners and 258
bytes of cell script between them.

The cell's script names the cell's own corners by their order, and the cell's head says how many triangles the cell
declares: nine corners over eight triangles for the plain cells, which is the two-by-two quad grid the corners make,
and twenty-five for the cells whose ground falls away.

**The cell's own script.** The script is a run of sixteen-bit words. A word below `0x0100` names a corner of the cell
by its order, and a word of `0x0100` or more ends a **record**: a record is a run of the cell's corner indexes and the
word that ends it. Almost every record names three corners — the corners of one triangle of the cell — and the plain
cells' records number as many as the triangles the cell declares: eight records for the plain cells of the attract
stage. The plain cells of a stage all carry the same script. A script may end with four zero words.
`Wild3StageCell.Links` holds the records and `Wild3StageLink` one record.

**The word that ends a record is a kind and a flag of the disc's own.** Its **high byte** says what the record is, and
its **low byte** is one of the flags the disc writes at the corners of its cells: every one of the disc's 44,422
records ends in a flag, and the disc writes eighty-nine distinct flags at its corners. The disc's cell scripts hold
**thirty-one kinds of record** over the **3,927 cells** of its 256 stage regions: the word `0x0148` ends **18,640** of
them, `0x8103` ends 10,227, `0x010C` ends 5,749, `0x0514` ends 1,302 and `0x0308` ends 1,172, and the rest are
between one and 866 records each. `Wild3StageRegion.ScanLinks()` holds the scan of the disc's own cell scripts, the
measure of the cell scripts over the disc's stages, in the way the interpreter keeps its measure over the disc's
programs and the event data keeps its measure over the disc's chain bodies.

## The stage's pictures

A map slice holds its pictures in its own blocks. The colour tables of the slice live together in one block, and that
block holds one table for each picture that follows it, in the same order; the colour block is the one whose length
is the length of a colour table times the number of blocks that follow it. A picture is a sheet of eight-bit indexed
pixels written row by row, and a colour table of 256 entries of four bytes: red, green, blue and the console's own
alpha, where a colour of no alpha is transparent and a colour of half alpha is opaque. Nothing is swizzled; the
sheet is written in the order the pixels are drawn in.

The sheet does not carry its width. A picture whose length is a perfect square is square, and the disc writes its
pictures of 256, 320 and 512 pixels square that way — the 320-pixel square is the stage's event picture. The width
of the disc's other pictures is not yet read.

**A picture that runs on.** A picture the disc samples wrapped is written with its edge columns and rows twice over: the
first column is the last, and the first row is the last, so that the picture runs on without a seam. The disc's own
ground is sampled that way, so the sheet it is drawn from is a picture that runs on in both directions. Of the stage's
forty-five pictures two run on sideways and nineteen run on downwards, and **none runs on in both directions**: the
ground's sheet is not among the stage's pictures. The map holds thousands of pictures that do — 2,908 of them are
256 by 256 — and a decorative tile of 128 by 128 is written into many slices of the disc.

**The ground's sheet is not among the map's pictures either.** The map holds 1,398 distinct pictures: 164 of them run
on in one direction, 55 run on in both, and nine have a period of half, a quarter or an eighth of themselves. None of
them is the ground's sheet: the ground's sheet is a picture that runs on in both directions and that the disc's own
field takes at four hundred world units to one, and no picture of the map's is both. The two pictures of the attract
stage that are not square are a logo over a page of text and a page of text.

**What the stage's pictures are.** The attract stage, in the map's slice 904, holds forty-five pictures, and
they are read off the disc and looked at:

| Picture | What it is |
| --- | --- |
| 0 | 256×256, the Sony legal text and the "PUSH START" button |
| 1 | 256×256, the Wild Arms 3 logo |
| 2, 3 | 256×256, blank |
| 4 | 256×512, the Wild Arms 3 logo over a page of the game's own text |
| 5 | 256×128, a page of the game's own text |
| 6 to 41 | 320×320, the stage's event pictures: the game's own artwork and its manga panels, each on the same marbled paper background, together with the material textures the scenery is drawn with |
| 42 | 256×256, the Wild Arms 3 logo again, in the game's own colours |
| 43 | 512×512, the game's key art |
| 44 | the rest of the slice, which is not a picture |

Thirty-six of the forty-five are the stage's own pictures, drawn opaque; the other nine are drawn with transparent
pixels. The thirty-six are the game's own artwork — the characters, the scenes and the panels of the world map, and the
material textures the scenery is drawn with — and one of them is the picture of the player character in the colours of
the character. **They are not the ground's texture.** The ground is drawn from a sheet the disc keeps somewhere else,
and the stage's pictures do not name it.

**The picture of the player character.** The disc draws the game's own pictures with transparent pixels and the
stage's own pictures opaque; of the stage's own pictures it draws the scenery in the stage's tint of one hue and
draws a character in the character's own colours. The picture of the player character is therefore the stage's picture
whose colours are not of one hue, and the attract stage holds exactly one: 320 by 320 pixels, in two
families of colour, the young man in the red scarf. The game shows that picture in the corner of the stage, as the
player's own picture.

The disc's stage program names the stage's own things, and what a named thing does to the field is not established yet,
so the game finds the picture by the rule above rather than by the program's own words.

## What is not established

- **Which program a stage runs.** The event data holds seventy-eight images and sixty-three distinct programs, and each
  image's header names the ids of the stages the image serves — two ids over most of the images, such as `0x22` and
  `0x23` for the stage a new game begins in. Those ids are the retail's own numbering; they are not the stage modules'
  own kinds, and the correspondence between the two is not established. The image of a stage module and the program that
  stage runs are two separate things, and nothing on the disc yet says which program a given stage module runs when its
  image is shared with other stages.
- **What the disc's records mean.** The records of a program are four bytes each — an opcode, two operand bytes and the
  byte `0x7F` that ends the record — and the opcode is the index of a thing in the stage's own table. The interpreter
  runs every record of every program on the disc: every opcode of the disc's own space is implemented, and each
  instruction names the three things it names. But what the retail does with a record is not established. The retail
  executable holds a script system of its own that runs entries of 128 bytes, and the disc's script blocks are empty, so
  the disc's records are most likely the game's own source rather than what its script engine runs. See
  [docs/SCRIPT_INTERPRETER.md](SCRIPT_INTERPRETER.md) for what that system is.
- **The stage's objects.** The props themselves are read: the area's meshes are the stage's props, written in the
  disc's own ground format, and `Wild3Map.Props` reads them. What is not established is **where each prop stands**.
  The `216` block is the same eighty bytes on every stage of the disc and places nothing, a prop's own mesh stands at
  the origin, and the stage's ground and its cells do not name it. The stage's own program is the one thing left that
  could, and what an instruction of that program does to the field is not established either, so the game shows no
  objects of its own.
- **The cells' links.** The field's own cells are read — their corners, their kinds, their flags, the number of
  triangles each cell declares and each cell's own script, which is a run of sixteen-bit words whose records are the
  cell's corners and the word that ends them. What a record *means* — what may be walked between the corners it names,
  and what the three kinds of record differ in — is not established, so the links are read but not yet used.
- **The player's own picture.** The disc's picture of the player character is read and shown: the stage's own
  picture whose colours are not of one hue. The disc's stage program names the stage's own things, and what an
  instruction of it does to the field is not established, so the game finds the picture by that rule instead of by the
  program's own words.
- **The pictures the disc draws in the field.** The disc's field characters are three-dimensional models whose
  textures are the cast atlases of the map's slices, and the atlases are read as pictures of their own; the geometry
  that places a model over its texture is not read, so the field shows the player by his picture alone.
- **The ground's texture.** The disc's own ground is written as pieces, and each piece takes a part of a sheet: the
  ground's own coordinates give the place each corner takes on the sheet, and those places run past the edge of the
  sheet, so the sheet is sampled wrapped and the sheet runs on without a seam. The sheet is not among the stage's own
  forty-five pictures, which are the game's artwork; it is not among the thirty-five distinct pictures of the whole map
  that run on in both directions, which are all effects, interface and lettering; it is not in the system file, in the
  stage's own module or in the stage's own region. Every distinct picture the disc holds — 1,398 of them, of every
  size and every slice — has been drawn against the ground's own coordinates, and the sheet has not been named among
  them. Which picture the ground is drawn from is therefore not established, and the ground is drawn in the colour the
  disc gives each corner.
- **Where the player begins.** The disc's stage program says where the player stands. The interpreter runs that
  program to its end, but what an instruction of it does is not established, so the interpreter cannot yet say where
  the player stands; the player stands on the disc's own corner nearest the middle of the field.
- **What the opcodes mean.** The disc's opcode space, its framing, its stage programs, its script headers and the
  things the opcodes name are read; in the world map's own image the opcode byte is the index of the thing it names,
  and every opcode takes two operand bytes. The program is not a map of the world's places: its first operand
  equals its opcode in only ten of the world map's 246 two-operand instructions, and only a third of its operand pairs
  have their reverse. The opcode is not always the number of a thing: the tables of the other images do not reach as
  far as the opcodes their programs use. What an opcode *does* — what a thing's own links and numbers are for — is not
  established. Every opcode of the disc's own space has a handler, so the disc's own programs run to their end, and
  each instruction names the three things it names; what a thing is worth is what is still open.
- **Whether the disc's empty slots are instructions.** The disc writes four zero bytes where a program has nothing to
  say, and the byte that ends such a slot is `0x00` rather than `0x7F`. The interpreter reads the empty slot as a slot
  that holds no instruction and steps over it, which is what the framing says. The retail's own code has not been read
  to confirm that it does the same.
- **A record's own extent.** A thing's record holds the game's own text and the links it makes, but how far a record
  reaches is not established: the disc nests records, and the byte pattern that opens a record also appears as a
  value.
- **The stage modules.** They are native code, and the interpreter does not run them.

The stage scene says what it cannot show rather than showing a world the disc did not give.


## Resolved retail stage event VM and gameplay catalogs

- **Stage event scripts (`Wild3EventVm`)**: `Header[0]` of each image in `STG/STGEVTD.BIN` is the event entry pointer table (`0x177580` in `SCUS_972.03`), executed by the 36-opcode bytecode VM at `0x002B51C0` (`0x00`–`0x23`) and prefix expression evaluator at `0x002B4EE0`/`0x002B4F90`. `Wild3EventVm.ScanAll` decodes all **22,342** event entries and **312,168** reachable instructions across all 78 stage images with 0 stops.
- **Stage hooks (`0x0E`)**: Dispatched through the 78-entry table at `0x002B5040` into each stage's loaded `STG/STGEVTP.BIN` overlay (`0x008B0000`).
- **Retail catalogs (`Wild3Catalog`)**: Party names (`0x002D43F8`), 442 monster names (`0x002D8794`), 1,024 battle skills/Arcana (`0x002D9E10`), and 256 items + descriptions (`0x002DF038` / `0x002DFB88`).
- **Global event hooks: the retail hook-state pool (`SCUS_972.03 0x005CC550`, scheduler `0x001848B0`)**: the global hook table at `0x002EBEB0` holds **177** `{init, tick}` word pairs (hook `H` at `0x002EBEB0 + (H-2001)*8`); the hook's *init* routine frees the slot of any earlier instance of the same id (`0x001A3BE0`) and allocates a fresh one (`0x001A3C50`) out of the **64**-slot, `0x90`-byte pool at `0x005CC550` (`slot+0x80` holds the hook id, `slot+0x82` the active flag), so **re-issuing a hook replaces it instead of stacking a second one**; the frame scheduler at `0x001848B0` (called from `0x00116BBC` in the main frame loop) walks every live slot and calls that hook's own *tick*, and a hook leaves the pool only when its tick writes `sh zero,128(slot)`. The script's variables live at `V[0] = 0x0066B270` (`V[n] = 0x0066B270 + 4n`, proved by hook `2045` writing `V[12..14]` at `0x0066B2A0/A4/A8` and `V[0]` at `0x0066B270`), so the existing `V[1..6]` → `a1..a6` forwarding of `OpStageHook` is already retail-correct. `Wild3EventVm` now models the pool slots (`RetailHookSlots`) with the retail per-hook behaviour: `2036` releases at its own counter of **48** (`0x001A81A4`: `lh v0,0(s0); slti v0,v0,48`), `2111` clamps `V[1]` to `0..2` writing the clamped value back, seeds a countdown of **128** stepped by `V[2]`, **never registers** when the selector is `1` (`0x001B55B4`) and releases at zero (`0x001B5874`/`0x001B5888`), `2075` stores `V[2..V[5]` as bytes, `2071` keeps `V[2]` both raw and divided by **pi** as a float (`0x001AC488`: `div.s f0,f1,f0` with `f1 = 0x40490FDB`, which is `3.14159274f`) and releases its slot once that countdown falls **below** zero (`0x001AC574`/`0x001AC580`, so it runs for `V[2] + 1` frames), `2150` copies `V[1]`, `V[2]`, `V[5]`, `V[6]`, `V[7]`, `V[9]` and `V[10]` into its slot, and `2034`/`2097`/`2150` never deregister themselves.

- **Retail Field Gem pickup by the scripted gem hooks `2074` and `2075` (`SCUS_972.03 0x001AD1A4` / `0x001AD948`)**: the retail ticks of hooks `2074` and `2075` walk the stage's actors, find the one the player has walked into, read its object id and award the gem through the very same routines the automatic pickup uses — `0x0018E420` gives **+5** VIT for object `202` (Large Blue Gem) and **+1** VIT for `205` (Small Blue Gem), and `0x0018E4B0` recharges **10%** of the encounter gauge for `200` (Large White Gem) and **1%** for `203` (Small White Gem) — then mark the gem's own flag word so it is not taken twice. `StageScene.CollectScriptedFieldGem` now does exactly this (sharing the automatic path's obstruction test at `0x0022F980`), and `Wild3EventVm`'s hook tick asks the host for it every frame while the hook is live.
- **Retail `SCUS_972.03` hook `2133` — an actor drifting about a point with a random heading (`0x001B7F20` init / `0x001B8870` tick)**: the repo read this command years ago but never implemented it, and it was wired to a plain timed rotation. The retail init resolves `V[1]` to an actor (a missing actor gives `-1` and an actor whose flag word `+0x16` has `0x8000` set gives `-3`), then draws a **heading** from `V[2]`: `-1` picks one of the eight headings `-pi, -2.243995, -1.346397, -0.448799` and their mirrors (`0x001B7FB4`), `0 <= V[2] < 5` picks one of the seven headings `-1.4, -1.0, -0.6, -0.2` and their mirrors (`0x001B81F4`), and any other value is `pi * V[2] / 8192` (`0x001B84C4`). The heading is jittered inside its own 0.35-wide band. `V[3]` is the drift **distance** in hundredths and `V[4]` the **height** (`-1` asks for a random value in `1.5..4.0` and `8.0..12.0`), `V[5]` the step. The retail tick raises the actor by half the rise step, turns its X and Z angles by the slot's own angle steps (each wrapped at plus or minus pi), damps those steps by 0.6 and advances the heading by the drift distance (`0x001B8B00` / `0x001B8B3C`). The disc's own scripts call it with `V[2] = -1` and `V[3]` in `-40`, `-80` or `-120`, so the drift is small and one call per stage. The retail longplay agrees, in two places. In the Chapter 1 dungeon a small pale mote standing on the grass at 47:16.0 is gone by 47:16.5 and a different mote has taken its place, and the brightest point of that mote steps from (315, 226) to (315, 232) to (315, 224) to (298, 238) over the next half second while the floor around it stands still. And the torch flame on the dungeon's wall at 46:35.0 walks its own brightest point from (97, 181) through (90, 172), (82, 172), (83, 174), (92, 178) and (80, 183) over the next second, with the stonework behind it unmoved.
- **Retail Camp Item &amp; Skill Menu labels (`SCUS_972.03 0x002E3390`, 9 entries) and the shop's own list rules (`0x00298B90..0x00298C38`)**: the camp menu's nine labels are the disc's own strings -- `Item`, `Use`, `Move`, `Sort`, `Consumables`, `Gear`, `Event Items`, `Skill`, `FP Required` -- and the three sort modes are named after the three item categories, which is what the corrected bucket below follows. The retail town shop's **sell** list skips an item whose price is **<= 0** (`blezl t9` at `0x00298BEC`) as well as `Warp Star` (#106) and `Dragon Fossil` (#139), and its sell price is the item's price shifted right by one (`sra t1,t9,0x1` at `0x00298C18`); its **buy** price takes the absolute value first (`bltz a0; negu a0,a0` at `0x0029872C`), caps at `0x0098967F` (9,999,999) and halves when item `#154` is held (`0x0018CF00`), and a stock of 99 makes the entry unlimited.
- **Retail Camp Item Auto-Sort bucket (`SCUS_972.03 0x00220E30` / `0x00220F60` / `0x00221090`)**: the three camp sorts are the same routine but take a **different two-bit field** out of the item's own first byte for each mode -- the consumables sort masks it with `3` (`andi s0,s0,0x3` at `0x00220ED4`), the gear sort shifts it right by two first (`sra s0,s0,0x2` at `0x00221004`) and the key items sort shifts it right by four (`sra s0,s0,0x4` at `0x00221134`). Those three fields are what put each mode's own category first, which is what the menu's descriptions say ("Prioritize by consumable items that release effects." / "Prioritize by gear needed for personal skills." / "Prioritize by key items needed for certain events.", `0x002E27FA` / `0x002E282F` / `0x002E285E`) and what the camp `Sort` menu names (`Consumables` / `Gear` / `Event Items`, `0x002E3390[4..6]`). The bucket is therefore mode dependent, and the repo reads it that way. The mode -> routine mapping is fixed by the two dispatchers (`0x00221748` and `0x00225844`): mode 0 -> `0x00220E30`, mode 1 -> `0x00220F60`, mode 2 -> `0x00221090`, and the `Sort` submenu has exactly three entries (`slti v0,s3,3` at `0x002245C4`).
- **Retail Camp Item list structure (`SCUS_972.03 0x00221D50..0x00221F70`)**: the camp `Item` page is a **three-column list, fifteen rows per column**, filled column by column -- the outer loop is the column (`s0` = 0, 1, 2) and the inner loop the row (`slti v0,s0,15` at `0x00221F2C`), with the column pitch 20 pixels (`addiu s4,s4,20` at `0x00221F34`). Each row is a 24 by 20 icon, the item's name and its count. The icon is the executable's inline UI icon table at `0x0030B690` indexed at **item id + 64**, 480 bytes each (`v1 = id + 64; v0 = v1*15; v0 *= 32`, then `addiu v0,v0,-18800` -> `0x0030B690`, at `0x00221E70..0x00221E8C`), so the repo's existing `LoadInterfaceIcon(id + 64)` already has the pixels. The list itself is an array at `0x00664890` with stride 10: `+0` the item id, `+412` the item's category byte (from the per-item table at `0x004EB870`), `+414` the count held, `+416/418/420` = -1.
- **Retail Camp Item Auto-Sort key direction (`SCUS_972.03 0x00220EDC..0x00220F14`)**: the main sort pass compares the two items' category buckets first (`slt at,t9,s0` / `bnez at,swap` -> the bucket ascending) and, when the buckets are equal, their record bytes (`lbu s3,14(s0)` / `lbu s1,14(t9)` at `0x00220EC4`, `slt at,s1,s3` / `beqz at,swap` -> the key **ascending**). So the retail order is (bucket ascending, item-record byte 14 ascending), which is what the repo's comparator does. The pre-pass at `0x00220D70` sorts the whole 256-slot array by the slot's own category byte (`lh a1,14998(t4)` / `slt at,a1,v1` -> ascending) before the per-mode pass runs.
- **Retail Camp Item Auto-Sort bucket, verified against the disc's own three category flag bytes**: the camp item screen's `Sort` menu offers `Consumables`, `Gear` and `Event Items`, which are the disc's item categories, and the sort bucket the retail code reads is the category itself.
- **Retail `SCUS_972.03` hook `2132` — the delayed event launcher and its gate register (`0x001B7E30` init / `0x001B7E90` tick)**: the repo ran the delay but never read the gate, so a gated event fired early. The retail init copies `V[1]` (the event id), `V[2]` (the delay in frames) and `V[3]` (the gate register) into the slot; the tick looks at the gate first: while the register `V[V[3]]` does **not** read exactly `1` the delay stands still, and when it does read `1` the hook clears that register and the gate for good (`0x001B7EC0` / `0x001B7ED0`). Only a tick with no gate left decrements the delay (`0x001B7ED4`), and when the delay has gone negative the event is launched through the retail's 32-entry event FIFO (`0x001774A0`, already the repo's `QueueOrRunEvent`) and the slot is freed. The disc's own scripts use this to sequence three events in `d08.bin` (events `92`, `93` and `94`, each with `V[3] = 18`), and each step calls hook `2071` and waits 30 frames.
- **Wave 169 (the retail camp menu's five page tabs)**: the camp menu's page dispatcher is a five-entry table filled at run time, and the longplay's camp tab bar shows the `Item` tab plus four icon-only tabs (a horn, a swirl, a bird and a star field).
- **Wave 169 (the retail camp menu has five page tabs, the repo has four)**: the camp menu's page dispatcher is a five-entry table filled at run time (`0x002F590`, read through `jalr v0` at `0x002224AC`), and the longplay's camp tab bar shows the `Item` tab plus four icon-only tabs (a horn, a swirl, a bird and a star field).  The repo's camp menu has four pages (`Items & Status`, `ARMs & Mediums`, `Garden & Quests`, `System & Save`), so the retail's fifth camp page is still missing.  This is recorded as a known gap, not a guess: the tab bar's four icon-only tabs are confirmed from the footage and the five-entry dispatcher from the disc.
- **Wave 169 (the retail camp page tab bar)**: the camp menu's own tab bar draws the `Item` tab with the executable's inline UI icon **36** at x=176 (`addiu s7,v0,17408` at `0x00226698`, which is icon 36 of the 480-byte blocks at `0x0030B690`) and the `Item` label at x=212, with the four remaining page tabs as icons alone. The longplay's camp tab bar shows the `Item` tab's flask icon, and the retail's other three tabs carry a horn, a swirl and a star field.
- **Wave 177 (the camp `Item` page's rows are twenty game pixels apart, and the page is the list alone)**: the longplay's camp `Item` page shows only the tab bar and the three columns -- no party cards and no button strip -- and its rows are twenty game pixels apart (`addiu s4,s4,20` at `0x00221F34`).  The camp menu now hides the party cards and the button strip while the `Item` page is open, and the grid takes the panel's own scale, so the rows come out at 18.9 game pixels against the footage's 21.4 measured and twenty specified.  The grid's scale is clamped and re-laid out when it changes, because the panel's size is transiently wrong while the scene first lays out.
- **Wave 176 (the retail battle status window's per-member layout, measured off the footage)**: the retail battle HUD's member columns were placed by measurement rather than assumption.  The longplay (WA3 part 1) gives two points: the one member battle at t=1310 s shows the single HP tag at game x **225**, and the four member battle at t=8495 s shows the tags at **-15, 145, 305 and 465** -- a pitch of 160 = 640/4, with the first member's tag clipped off the screen's left edge.  So the tag of member i sits at `225 - width*(n-1)/2 + width*i`, each member's window starts thirty pixels left of its column (the four windows at -25, 130, 290 and 450), and the window is 152 wide with an eight pixel gap.  The repo had centred the columns, which put the first member's name off the screen and every column some twenty-five pixels too far right.  The battle's **command cross** was confirmed against the disc at the same time: the five cells sit at game (304,136), (272,168), (304,168), (336,168) and (304,200) with icons 12 to 16 (encounter) and 17 to 21 (fight), each cell record holding x at +0, y at +2 and the icon at +8, and the repo's `CellToRetailTableSlot` mapping matches those cells exactly.  The longplay's cross (t=1310 s) shows the same five icons in the same plus.
- **Wave 175 (the camp menu's `Item` tab icon is a 32 by 32 command icon)**: the `Item` tab's own icon is **command icon 17** -- the executable's 32 by 32 command icon table at `0x00301690`, which the retail reads at `0x00301690 + 17408` (`addiu s7,v0,17408` at `0x00226698`) -- and the longplay shows it as the flask.  The four icon-only tabs come from the executable's **24 by 20 inline UI icon table** at `0x0030B690` (the draw at `0x00228254` reads `0x0030B690 + n*480`), and the longplay shows them as a golden wing (**41**), a green swirl, an orange bird (**149**) and a blue field of stars (**277**).  The green swirl's index is still open: every inline UI icon and every 32 by 32 command icon in the disc was checked for the footage's green ring shape (a bright green circle outline with a dark centre), and none of them matches -- the closest are inline UI 64 to 66 (the berry cluster) and command icon 2.  The swirl's tab keeps a placeholder and the gap is recorded rather than guessed.
- **Wave 174 (the retail camp menu's page tab bar, drawn)**: the camp menu's page tab bar is now a row of five **icons**, as the longplay shows (WA3 part 2, t=3715 s): the `Item` tab -- a flask, inline UI icon **36**, the one the retail reads at a fixed offset (`addiu s7,v0,17408` at `0x00226698`) -- followed by four icon-only tabs, a golden wing (**41**), a green swirl, an orange bird (**149**) and a blue field of stars (**277**).  The three icons were matched to the footage's by shape, from the executable's own 328-entry inline UI icon table rendered through the repo's loader.  The camp menu also grew the retail's **fifth** page, the world map, which the footage shows at t=3729 s reached with the `Item` tab still active.
- **Wave 173 (the retail camp menu's own page tab bar)**: `SCUS_972.03 0x00228188..0x00228348` draws the camp menu's page tab bar: a loop of **up to ten tabs** (`slti at,s0,10` at `0x00228288`), each tab's label coming from the camp item menu's label table `0x002E3390` and each tab's icon from a per-tab byte at `0x0066B968 + n` -- zero meaning no icon, otherwise the inline UI icon at `0x0030B690 + n*480` (`v0 = v1*15; v0 *= 32` at `0x002282BC`), drawn 32 by 32.  The `Item` tab's own icon is inline UI icon **36** (`addiu s7,v0,17408` at `0x00226698`) with the `Item` label at x=212.  The longplay's camp tab bar (WA3 part 2, t=3715 s) shows the `Item` tab plus four icon-only tabs -- a horn, a green swirl, a bird and a star field -- which is where the fifth camp page comes from.
- **Wave 189 (the camp Item page has its own five-tab row, the Sort submenu)**: the disc holds **two** camp
  label tables and the repo only had one.  `0x002E3390` holds the camp menu's nine labels -- Item,
  Use, Move, Sort, Consumables, Gear, Event Items, Skill, FP Required -- and `0x002E339C` holds a
  **second** table of five: **Sort, Consumables, Gear, Event Items, Skill**.  The camp Item page draws
  its own row from that second table: `0x002223C8` draws the row's frame at x 8, y -18, nine wide
  and thirty-two tall (`li a0,8` / `li a1,-18` / `li a2,9` / `li a3,32` at `0x002223C8`,
  `0x002223CC`, `0x002223D0` and `0x002223D4`) and then reads its labels from
  `0x002E339C` (`lw t0,13212(at)` at `0x002223BC`).  So the Use / Move / Sort row the longplay shows
  above the item list at t=3715 s is the **camp menu's** own row -- the labels `0x002E3390[1..3]`
  at the disc's game x 16, 64 and 128 -- while the camp Item page carries the Sort submenu's five
  entries of its own.  The repo drew only the camp menu's row, so the camp Item page now
  carries its **own** five tabs -- Sort, Consumables, Gear, Event Items and Skill -- read from the
  second label table and drawn in their own row under the camp menu's Use / Move / Sort.
- **Wave 223 (the camp Item list's chosen row is the retail's pale band)**: the longplay
  (WA3 part 2, t=3711 s) shows the chosen row as a **pale band** with a light rule above
  it -- the rule at (196, 180, 120) with a brighter line under it at (255, 252, 192) and
  the band itself at (251, 233, 174).  The repo's band was a translucent cream over the
  panel, so it is now the retail's own pale tan with the retail's rule.
- **Wave 222 (the world map's chosen region is a pale tan bar, in the retail's colours)**:
  the retail's world map marks the chosen region with a **pale tan bar** and a light rule
  round it, and the name in the same dark brown as the others: the longplay (WA3 part 2,
  t=3729 s) shows the bar at (180, 155, 99), the rule at (214, 196, 142) and the name's
  darkest ink at (52, 27, 0).  The repo drew a bright yellow box with a dark border and
  a near black name, so the bar is now the retail's pale tan and the name the retail's
  dark brown.
- **Wave 225 (an item the party has none of is greyed in the retail's two colours)**: the
  longplay (WA3 part 2, t=3711 s) shows an item the party has none of with its **name** in
  a muted brown of about (99, 88, 53) and its **count** in a **green** of about
  (0, 85, 0), where the owned rows read about (45, 25, 0) for both.  The repo greyed the
  whole row in one brown, so the name and the count now take the retail's own two
  colours.
  The camp Item page's own **scrollbar** is now at the retail's place too: the track at game x
  608 to 623 from game y 71 down the screen, with the green marker at its top.
  The battle's own **command cross** was checked against the longplay and needed no change: the
  five cells sit in the same cross -- the book above, the horn to the left, the burst in the
  centre, the constellation to the right and the swirl below -- each thirty-two game pixels
  square, with the active cell's frame brighter than the rest.
  The battle's own **status window** was checked too and needed no change either: the longplay's
  four member windows carry the HP tags at game x -15, 145, 305 and 465 -- a hundred and sixty
  pixel pitch -- which is what the disc's `545 - pitch/2 + pitch*i` gives.
- **Wave 236 (the garden's plots draw the crops' own pictures)**: the retail draws each
  plot's crop as an **eight by eight icon** -- the garden's draw calls the UI icon
  routine with the icon's size and the crop's index (`li a1,8` at `0x00226CD0` and the
  crop index at `0x00226CD8`) -- and the camp's own item icons come from that same
  table at item id + 64, so the garden's eight crops -- Heal Berry, Potion Berry, Mega
  Berry, Revive Fruit, Holy Root, Tiny Flower, Mini Carrot and Full Carrot -- have
  their own pictures in the plot's left.
- **Wave 235 (the camp menu's six pages, all of them the retail's own windows)**: with the
  Status page's cards, the ARM page's ARMs, the Garden page's grid of plots and the
  System page's window in place, the camp menu's six pages are now each the window the
  retail draws -- Items, Status, Arms, Garden, System and the World Map -- and the
  capture harness can photograph each of them.
  What is still missing, and why:
  - the **world map's map art** and the **radar** the retail draws over it: both are
    pictures in the disc's `SShd` container, which is not on the disc image at all
    (see Wave 224);
  - the **camp bar's sixth icon**, the dark blue constellation: the same container;
  - the **battle command cross's selected cell picture**: the same container;
  - the **window frame pictures** the retail draws round its windows: the same
    container;
  - the garden's **crop pictures**: the disc draws them from its own icon table, but the
    garden's crop table is built at run time, so the index is not yet known.
  The camp menu's own **bar** and its **window**, the item list's **rules**, **counts**,
  **cursor** and **scrollbar**, the Status page's **card grid**, **numbers**, **busts** and
  **gauges**, the ARM page's **ARMs**, the Garden page's **menu** and **plot grid** and the
  System page's **window** are all now where the disc puts them.  The world map's own **row**
  and **region list** are in their places too, and the world map is a window over the field.
- **Wave 234 (the camp SYSTEM page's window is drawn where the retail draws it)**: the disc
  puts the camp's System page's window at **game x 92 and y 144** (`li a0,92` /
  `li a1,144` at `0x00226E1C` / `0x00226E20`) and draws its first row's label at game x
  180 and y -18 relative to that (`li a0,180` / `li a1,-18` at `0x00226E90` /
  `0x00226E94`), with nine rows twenty pixels apart carrying the disc's own nine
  settings.  The repo drew the settings as lines in the debug list, so they are now a
  window of their own in the retail's own places.
- **Wave 233 (the camp GARDEN page's grid of plots is drawn as the retail draws it)**:
  the disc draws the garden's grid **four columns by four rows** with a sixty-four
  pixel column pitch and a twenty pixel row pitch (the loop at
  `0x00226C9C`..`0x00226DD4` -- `addiu s2,s2,20` at `0x00226DD0` for the rows and
  `addiu s0,s0,64` at `0x00226DD4` for the columns), and it reads each plot's crop
  from the table at `0x00664890`.  The repo drew the plots as text lines in the debug
  list, so the grid is now sixteen cells of its own, placed in the game's own
  coordinates from game x 36 and y 90.
- **Wave 232 (the world map's own row goes under the camp bar)**: the world map's row is
  placed in the game's own coordinates, but the camp bar the retail keeps above it takes
  the top of the screen, so the row has to go **below** the bar's own height or the bar's
  window covers it.  The row is now placed under the bar, and the star, the words and the
  count are all where the retail puts them: game x 208, 225 and 402 at game y 44.
  The region list's own **names** are drawn in the retail's colour: the disc puts them in
  colour **7**, the dim one, unless the region carries its own colour -- `movz a2,a0,a3` at
  `0x00229ED0` with `li a0,7` at `0x00229ED4` -- and the rows are twenty game pixels apart
  (`addiu s2,s2,20` at `0x00229EE4`), which is what the repo already uses.
  The camp's **tab bar** draws its own window at game x 38 to 607 and y 0 to 40, and the
  active page's tab with its shoulder over it, so the bar is now a window of its own rather
  than a row of icons on the panel.
  The camp's **GARDEN** and **SYSTEM** pages are now their own windows too -- the gardening
  menu over the four by four grid of plots, and the System window with the disc's own nine
  settings -- rather than the party's cards.
- **Wave 231 (the world map is a window over the field)**: the retail's world map is a
  **window** and not a panel behind the field: the longplay (WA3 part 2, t=3729 s) shows
  its own tan ground across the whole screen with the map's art on the left and the
  region list on the right.  The repo's window had no height above the field, so the
  field showed through it and the region's names were drawn on the field's own ground;
  the window is now drawn at the camp menu's own height above it, and the region list
  over it.
- **Wave 230 (the world map's region list sits in a framed panel)**: the retail's world map's
  right panel has a **dotted light border** round it, and the longplay (WA3 part 2, t=3729 s)
  shows it framing the five region names from game x 355 down the screen, so the list now
  sits in a panel of its own with that border.
  The world map's **map art** is still missing: the picture is one of the `SShd` container's
  entries and the container is not on the disc image (see Wave 224), so the map's own picture
  cannot be drawn yet.  What the repo draws in its place is the stage behind the window.
  The world map's own **row** is where the retail puts it: the gold star at game x 208 and
  y 44, the words at 225 and the count at 402, in a tan band from game y 40 to 71.
- **Wave 229 (the camp ARM page is the member's ARM, not the status numbers)**: the disc
  draws one window per member on the camp's ARM page -- at the camp window's offsets
  192, 256, 320, 384 and 448 (`0x00226B9C`..`0x00226BD0`) -- and the retail's page names
  the member's ARM on it with its upgrades and its power.  The repo's ARM page showed
  the status numbers instead, so the card now carries the ARM's own data there.
  The camp Item page's own **Sort submenu row** was checked against the disc and needed no
  change: the five entries are Sort, Consumables, Gear, Event Items and Skill, read from the
  label table at `0x002E339C`.
  The camp's **System window** was checked too: the disc's own table at `0x002E36BC` holds the
  nine triples of the setting and its two values -- Controller (Normal, Customize), Sound
  (Stereo, Mono), Compass (ON, OFF), Battle Speed (Normal, Turbo), Battle Command (Neutral,
  Fixed), Cursor (Return, Memory), Screen (Normal, Customize), Screen Saver (ON, OFF) and Load
  -- which is what the repo's System window already reads.
- **Wave 228 (the camp SYSTEM page is the System window, not the party's cards)**: the disc
  puts the camp's System page's own window at **game x 92 and y 144** (`li a0,92` /
  `li a1,144` at `0x00226E1C` / `0x00226E20`), so that page is the System window -- Load,
  Controller, Sound, Compass, Battle Speed and Battle Command, with the disc's own
  words -- and not the party's cards, which now go there too.
- **Wave 227 (the camp GARDEN page is the menu and the plot grid, not the party's cards)**:
  the disc draws the garden's **four by four grid** of plots in a window of its own (the
  loop at `0x00226C9C`..`0x00226DD4`), so the garden's page is the menu and the grid and
  not the party's cards, and the repo's cards now go there too.
- **Wave 226 (the camp GARDEN page's menu words, from the disc's own table)**: the camp's
  Garden page is a menu of its own -- **Gardening**, **Sow**, **Breeding**, **Harvest**,
  **Arcana** and **Enter Arcana** -- and the executable keeps those words in the table
  at `0x002E408C`, whose entries **eleven** to **eighteen** are exactly them.  The repo
  had been reading the table one place out, so the page's header came out as
  "Enter Password" and its options had no names at all.
- **Wave 221 (the camp STATUS page's card gauges are frames with their own fills)**: the
  retail's card gauges are each a **dark frame** with the bar inside it: the force
  points' bar is blue and shows the filled part at the left with the rest dark teal,
  the material count's bar is orange and split into **four** segments with dark gaps,
  and the vitality's bar is orange and solid (the longplay at WA3 part 2, t=5280 s).  The
  repo drew them as three plain bars with no frame at all and the material count's
  undivided, so each gauge is now a frame with its own fill, and the material count's
  fill is drawn in four segments that light whole by whole.
- **Wave 220 (the camp bar's active tab has a shoulder, in the retail's colours)**: the
  retail's active page's tab is not a rectangle: its tail **slopes** down to the bar's
  own top edge, and a light rule runs under it.  The longplay (WA3 part 2, t=3711 s)
  shows the tab's right edge running from game x 261 at game y 10 down to game x 285 at
  game y 34, the light rule at (157, 133, 93) and the tab's own panel in the bar's dark
  brown (48, 23, 0).  The tab is now drawn as a polygon cut by that slope, with the
  rule and the shoulder's own light edge over it.
  The bar's own window is a **window** in the game's own coordinates: the longplay shows its
  frame at game x 38, which is where the repo's now sits.
- **Wave 219 (the camp bar's row depends on the active page)**: the longplay (WA3 part 2,
  t=3711 s) shows the camp's **Item** page with the flask's tab **expanded** -- its tail
  carrying the word "Item" -- and then four icon-only tabs at game x 281, 331, 379 and
  428; the camp's **Status** page (t=5280 s) shows six equal cells at 169, 203, 257, 307,
  360 and 413 with **no name** at all.  So the bar's row and its icons are chosen with
  the active page, not once at build time, and the Status page's own tab -- the grey
  tablet -- is only in the row when that page is the active one: the expanded Item tab
  covers it.  The bar's **sixth** tab, the dark blue constellation, is a picture in the
  disc's `SShd` file and is left empty rather than drawn with the wrong picture.
- **Wave 218 (the camp's cards follow the party, up to five)**: the disc's ARM page draws
  **five** windows -- one for each member of the party -- at the camp window's offsets
  192, 256, 320, 384 and 448 (`0x00226B9C`..`0x00226BD0`), so the camp's cards are sized
  for five and the ones past the party are hidden.  The repo had four, and the card's
  accent colour, the card's own top and the gauges' own places were all read from
  four-entry tables, so a fifth member ran off the end of them.
- **Wave 217 (the camp GARDEN page is a menu of its own, over the garden's grid)**: the
  retail's Garden page is not the party's cards: it is a **"Gardening" menu** with the
  four options Sow, Breeding, Harvest and Arcana -- the executable's own words, at
  `0x002E408C` entries ten to seventeen -- over the garden's **four by four grid** of
  plots, which the disc draws with its columns sixty-four pixels apart and four rows
  (the loop at `0x00226C9C`..`0x00226DD4`) inside a window from game x 8 and 240
  wide and 152 tall (`0x00226DF0`..`0x00226E00`).
- **Wave 216 (the capture harness's camp pages were off by one)**: the harness's
  `--capture-camp-arm` and `--capture-camp-garden` flags turned the camp to page **one**
  and page **two**, which are the STATUS and the ARM pages, so the captures never showed
  the page they were named for.  The camp's pages are Items 0, Status 1, Arms 2,
  Garden 3, System 4 and World Map 5, so the ARM capture now turns to page two and the
  Garden capture to page three.
- **Wave 215 (the camp Item list's column rules and its right-aligned counts)**: the
  retail's camp Item list is ruled into its three columns: the longplay (WA3 part 2,
  t=3711 s) shows a thin rule at game x 205 and another at 385, and each row's count
  is **right-aligned** just inside its own column, the first column's digits ending at
  game x 186 with the rule just after it and the second column's icon at 216.  The
  repo's counts sat right after the item's name, so the list is now ruled and the
  counts are right-aligned where the retail puts them.
  The list's own **scrollbar** is where the retail puts it too: the track at game x 608 to
  623 from game y 71 down the screen, with the green marker at its top.
  The **chosen row** is a light band across the whole row -- the name and the count on a pale
  ground with a light rule above and below -- where the repo drew only a thin outline round
  the cell.
  An item the party has **none** of is now **greyed** -- its name, its count and its icon --
  as the retail does: the longplay shows "Mini Carrot" in the dim colour with a dim icon
  while "Heal Berry" and "Holy Root" are in the panel's own ink.
  The camp menu's **tab bar** is a window with the active page's tab expanded over it, which
  the longplay shows at game x 38 to 607 and y 0 to 40, with the active tab's own cell at
  169 and the page's name in its tail at 211.
  The list's own first row also moved: the retail's frame around the selected row
  begins at game y 92 and its icon at 95, where the repo's began at 108 and 109.
  The **Use / Move / Sort** row's own labels now sit where the disc draws them, at game
  x 16, 64 and 128 on a forty-eight pixel pitch (`li a0,16` / `li a0,64` / `li a0,128` at
  `0x00221FEC` / `0x00222010` / `0x00222048`), where the repo's had them sixty-four apart.
  The retail's camp bar is a **window** with the active page's tab expanded over it, which
  the longplay shows at game x 38 to 607 and y 0 to 40, with the active tab's own cell at 169
  and the page's name in its tail at 211.
- **Wave 214 (the world map is a full screen window with a row of its own)**: the
  retail's world map is not a panel in the middle of the field: it is a **full screen
  window** with the map's art filling the left, the region list on the right and a row
  of its own across the top -- the **gold five pointed star** at game x 208 and y 44,
  the words **"Warp Star"** at game x 225 to 316 and y 47 to 62, and the number the
  player holds at game x 402 to 425 and y 46 to 62, in a row from game y 38 to 71 (the
  longplay at WA3 part 2, t=3729 s).  The repo had the world map in a window in the
  middle of the viewport with the debug text over it, so the window is now full
  screen and the debug text is gone, and the region list's names begin at game x 386
  and y 98 as the retail draws them.
  What the world map still does not have is the **map's art**: the picture is in the
  disc's `SShd` file, which the retail's own installer does not copy.
  The row itself is now placed at the retail's own places -- the star at game x 208 to
  219 and y 47 to 57, the words at 228 and the count at 403 -- and the star is the retail's
  own gold five pointed outline.
  The world map's **region list** now also sits where the retail draws it: the names begin
  at game x 386 and y 98, twenty pixels apart, with the chosen one in a lighter box.
  The row is a **tan band with a dark line under it**, from game y 40 to 71, which is how
  the retail draws it.
  The **camp tab bar** stays at the top of the world map too: the retail opens the world map
  from the camp menu, so the camp's own bar is still there with its flask at the top right
  and the map's row under it.
- **Wave 213 (the camp menu's tab bar is a window, with the active page's tab
  expanded)**: the retail's camp bar is not a row of bare icons but a **window**: a
  dark band with a light frame from game x 38 to 607 and from game y 0 to 40, with the
  **active** page's tab standing proud of it on the left and carrying the page's name in
  its tail.  The longplay (WA3 part 2, t=3711 s) shows the camp's Item page with the
  flask's tab at game x 169, the word "Item" from 211 to 256 and the tab's tail running
  to 283, and then the four icon-only tabs -- the horn, the swirl, the bird and the dark
  blue constellation -- at game x 281, 331, 379 and 428.  The camp's Status page
  (t=5280 s) shows a different bar: six equal cells at game x 169, 203, 257, 307, 360 and
  413, with no name at all.
  The repo had a bare row of six icons with the word "Item" drawn over the second one,
  so the bar is now a window with the active page's tab expanded over it, and the tabs
  sit at the retail's own places.
  What the bar does not yet have is the retail's **sloping shoulder**: the active tab's
  tail slopes down to the bar's own top edge, which the repo draws as a square corner.
- **Wave 212 (the camp STATUS page's card grid, its numbers and its gauges, from the
  disc and the longplay)**: the retail's status page shows the four members' cards in a
  **two by two grid**, each card two hundred and seventy-five game pixels wide and one
  hundred and seventy-six tall, the left column's from game x 40 and the right column's
  from 324, the top row's from game y 81 and the bottom row's from 268 (the longplay at
  WA3 part 2, t=5280 s).  The repo had them in a single row at the top of the window,
  so the cards are now a grid in the game's own coordinates.
  The card's **numbers** are drawn with the printf formats the executable keeps in the
  same string block as the labels (`0x004DAD98`): the level in three columns (`%3d`),
  the health as the current over the maximum in four and six columns (`%4d` and
  `%6d`), the force points over a hundred (`/100`), the material count and the
  material's own count in three columns each (`%3d/%3d`) and the experience in seven
  (`%7d`), with `------` for a member with no next level.  The card's **gauges** are
  three bars in a dark frame at the card's right: the **force points'** bar, blue and
  segmented, from game x 208 to 299 and y 140 to 149, the **material count's** bar,
  orange and split into four, from 211 to 228 and y 151 to 154, and the **vitality's**
  bar, orange and solid, from 244 to 294 and y 167 to 174.
  The card's numbers now carry the retail's own widths -- the level in three columns,
  the health as the current over the maximum in four and six, the force points over a
  hundred, the vitality over a hundred, the material count and the material's own count
  in three columns each and the experience in seven -- and the member's name appears
  once, on the level's own line, where the longplay shows it.
- **Wave 211 (the camp STATUS page's card gauges)**: the retail's status page's cards carry
  two gauges on their right -- a **segmented bar** for the force points and a **solid bar**
  for the vitality -- and the longplay (WA3 part 2, t=5280 s) shows them clearly: the
  blue segmented one at game x 234 to 303 and y 169, and the orange one below it.  The
  repo's cards had one bar, the health's, so the cards now carry all three: the health's
  green, the force points' blue and the vitality's orange.
  The cards also carry the retail's **portrait watermark**: the longplay shows the member's
  portrait large and pale behind the numbers, and the cards do the same.  The watermark is
  the member's own **bust**, taken from the stage's own event image and faded over the whole
  card, so it fills the card the way the retail's does rather than sitting in a little box.
- **Wave 210 (the world map's region list hangs off the game screen)**: the retail's world
  map is a **full screen** window, so its region list is drawn in the game screen's own
  coordinates: the screen is scaled to the viewport and centred in it, and the right
  panel's border is at game x 355.  The repo's list was a child of a world map panel
  placed in the middle of the viewport, so the names came out about seventy game pixels
  to the left of where the longplay shows them.  The list now hangs off the screen
  rather than off the window, and the names begin at game x 369 as the retail draws
  them.
- **Wave 209 (the camp Item page's scrollbar, from the disc)**: the retail's camp Item page
  carries a **scrollbar** on its right, which the repo did not draw.  The disc's camp Item
  page draw asks for it at `0x002220E4`: `jal 0x00125810` with the rectangle **x 600,
  y 12, 164 wide and 180 tall** and `t1 = 24`, the number of pages the list holds
  (`li a0,600` / `li a1,12` / `li a2,164` / `li a3,180` at `0x002220E4` to
  `0x002220F0` and `li t1,24` at `0x002220F8`).  The longplay (WA3 part 2, t=3711 s)
  shows the track itself as a narrow strip at game x 608 to 617 with a green marker at
  the top and the track running from game y 100 to 474.
  The routine at `0x00125810` makes the **marker proportional**: it takes the track's
  length as the width less twenty-four, scales it by the cursor's place along the track
  and divides the result by the height less the number of pages, so the marker's size
  shrinks as the list grows.
- **Wave 208 (the camp Item page's own tab row and its box, from the disc)**: the disc draws
  the camp Item page's Use / Move / Sort row from the label table at `0x002E3390`, with each
  label at the row's own x and width -- **Use at sixteen** wide nine, **Move at sixty-four**
  wide twelve and **Sort at one hundred and twenty-eight** wide thirty-two
  (`li a0,36` / `li a2,9` at `0x00221FEC` / `0x00221FF4`, `li a0,16` / `li a1,12` at
  `0x00222010` / `0x00222014` and `li a0,128` / `li a3,32` at `0x00222048` /
  `0x0022204C`) -- and it draws the **active** tab's frame around the word
  (`li a1,10` and `li a2,32` at `0x00222088` and `0x0022208C`).
  The longplay (WA3 part 2, t=3711 s) shows it that way: "Use" sits inside a light frame
  at the row's left with "Move" and "Sort" beside it in the panel's own ink, where the repo
  had them all in a pale yellow with no frame.  The row and the list are now placed at the
  retail's own game y -- the row at **52** and the list's first row's icon at **109** -- and
  the grid's own origin is measured from where the grid actually sits, so the rows land
  where the retail puts them rather than where the window's content happens to begin.  The
  list's own columns are placed the same way, so the three columns begin at game x 36, 216 and
  396 as the retail draws them.
- **Wave 207 (the world map's own row: the star and the warp star count)**: the retail's
  world map carries a row of its own under the camp tab bar: a gold **five pointed star**
  and the word "Warp Star" with the number of warp stars the player holds.  The longplay
  (WA3 part 2, t=3729 s) shows the star's ink at game x 225 to 237 and y 64 to 80, and the
  star is the inline UI icon **155** at `0x0030B690` -- the gold five pointed outline in
  that table.  The repo's row was its own, a RADAR bar and a FILGAIA bar, so the star and
  the count now stand where the retail puts them.
- **Wave 206 (the world map's region list's own box, from the disc)**: the chosen region's
  highlight box is drawn at the right panel's own x **sixteen** and y **twelve**, 144 wide
  and 20 tall, and the name is drawn fourteen pixels inside it -- `li a0,16` at
  `0x0029EE08`, `li a1,12` and `li a3,20` at `0x0029EE04` and `0x0029EE10`, `li a2,144`
  at `0x0029EE0C` and `addiu a1,v1,14` at `0x0029EE24`.  The repo had the list at the
  panel's x eight, so the whole list sat eight pixels left of where the retail draws it,
  and the box shared the first name's row instead of sitting four pixels above it.  The
  longplay agrees: the right panel's own border is at game x 355 and the chosen box's
  left at 371, which is the panel's sixteen.
- **Wave 205 (the camp menu's own origin: the screen is centred, and the window has no
  title)**: two things put the camp menu's contents in the wrong place, and both are now
  fixed.  The first is the **origin**: the game's 640 by 448 screen is scaled to the
  viewport and **centred** in it, so the screen's left edge is not the viewport's.  The
  retail's world map already draws its region list at
  `(PanelX - (640 - viewportWidth / scale) / 2) * scale`, and the camp menu's tab bar and
  item list now use the same origin, measured from the viewport they sit in.  Before the
  fix the camp's six tabs and its three item columns sat about fifty game pixels too
  far left, with the first two columns off the screen's edge.
  The second is the **title**: the retail's camp window carries no title of its own.  The
  longplay (WA3 part 2, t=3711 s and t=5280 s) shows the tab bar across the **very top**
  of the screen, with the item list's own Use / Move / Sort row under it and the party
  cards below that; there is no "Items & Status" title anywhere.  The repo's title is
  hidden and the tab bar takes the top.
  With both fixed, the camp menu's six tabs sit at game x 187, 233, 283, 331, 378 and 427
  -- the same places the longplay shows them -- and the three item columns begin at game
  x 36, 216 and 396 as the retail draws them.
- **Wave 204 (how a picture is found: the two base registers and the record)**: the retail's
  picture lookup is now read end to end, and it is short.  The routine at
  `0x0011D370` -- the one that draws a window frame, and the one the camp menu's own
  tab bar calls -- takes the window's **descriptor** and resolves its picture:
  `v1 = gp[-29776]` is the descriptor, `t4 = lh -18096(at)` at `0x0011D398` is the
  picture table's **base index** (a halfword at `0x0067B950`), `t5 = lh 8(v1)` and
  `t3 = lh 10(v1)` are the descriptor's own picture index and its flags, and then
  `addiu t5,t5,1728` at `0x0011D3A4` adds the table's base of 1728,
  `addu t4,t5,t4` at `0x0011D3A8` adds the base index, `addu a0,a0,t4` at
  `0x0011D3AC` adds the picture's own index, and `sll t4,a0,0x4` at `0x0011D3B0`
  scales it to the record's sixteen bytes.
  So a picture's record is the **sixteen bytes** at the table's base plus the window's
  own index, and the table's own base is a **halfword** the retail sets at boot.  The
  texture record the draw then uses is at `0x00534320` (`lui v0,0x53` and
  `addiu t0,v0,17184` at `0x00121048` and `0x0012104C`), while the sixteen byte
  **descriptors** the lookup walks are the ones at `0x00534360` that `0x0019A178`
  fills -- the two tables sit forty bytes apart, the descriptors first and the
  texture records after them.
  The descriptor's own `+34` halfword is what tells the draw whether to take the
  cell's **selected** variant: `lh v1,34(v1)` at `0x0011D400` and `andi v1,v1,0x1`
  at `0x0011D404` pick the record at `gp[-29972]`, and the `0x400` bit at
  `0x0012B8F0` in the battle cross's own table is the same test.  So the cross's
  selected cell is a **second picture**, taken from the same table by the next
  index -- not a scale, and not a colour.

  The picture table's own base is a halfword the retail sets at boot, so the table's first
  record is not at a fixed address: the lookup's `t4` carries the base and the record is
  sixteen bytes past it.  The base halfword lives at `0x0067B950`, in the same runtime
  section as the tables themselves.
- **Wave 203 (the `SShd` container's own format, and a reader for it)**: the container's
  **picture list** is a run of 32-bit words, one per picture, each holding the colour
  depth in byte 0, the flags in byte 1, the width in byte 2 and the height in byte 3 --
  the retail reads them at `0x00160050` (`srl v0,v0,0x8` and `andi v0,v0,0xff` for the
  flags, `srl v0,v0,0x10` and `andi v0,v0,0xff` for the width and `srl v0,v0,0x18` for the
  height) and the depth is the word's own low byte.  The loader at `0x00160020` walks
  **256** of those words (`slti v1,s0,256` at `0x0016010C`) and builds each picture's
  texel pointer from the depth and the width (`sll a3,s1,0x18` and `sll a2,a2,0x10` at
  `0x001600EC` and `0x001600F4`), so the pictures' texels follow one another and each
  begins where the last ended.
  The repo now has a reader for the container -- `Wild3DiscPictureContainer` -- that
  reads the header, the picture list and the texel data, recognises the file by its
  `dhSS` magic and undoes the PS2's swizzle on a picture's texels the way the retail's
  own de-swizzler at `0x0015FE70` does.  The file itself is still not in the install --
  the retail's installer does not copy it -- so the reader stands ready for it while
  the world map's art, the camp menu's own pictures and the cross's selected cell
  remain the recorded gap.
- **Wave 202 (the cross's own picture indices, and how the record is read)**: the retail's
  command cross draws each cell's picture from the **global picture table** at
  `0x00534360`, and the cross's own table says which: the draw at `0x0012B490` takes the
  picture's index from its descriptor (`lh t3,8(v1)` at `0x0012B4A8`), adds the table's
  base of **1728** (`addiu t3,t3,1728` at `0x0012B4B0`) and reads the record.  The cross's
  table at `0x002E9C90` holds each cell's own picture index in the **low halfword of its
  third word**, with the flags in the high halfword -- twelve, thirteen, fourteen,
  fifteen, sixteen, seventeen, twenty, nineteen, eighteen and twenty-one for the ten
  cells.  Those indices fall exactly on the executable's **command icon** table at
  `0x00301690`, which is what the cross draws, and the repo's `Wild3CommandCrossCell`
  already reads the record that way.  The flags' **0x400** bit is the one the cross draw
  tests at `0x0012B8F0` to decide whether the cell takes its selected variant.
- **Wave 201 (the picture container is the disc's `SShd` file, not `/icon.sys`)**: the earlier
  note that the container was the disc's `/icon.sys` was **wrong**, and the disc says
  otherwise.  `/icon.sys` and `/wa3icon.ico` are the retail's **memory card save paths**,
  sitting in the executable at `0x004DE549` beside `hdd0:PP.SCUS-97203.SCEA.WA3` and
  `/BASCUS-97203WA0611??`, and they have nothing to do with the pictures.  The disc's own
  directory table at `0x002B4820` names six folders -- `/exe/`, `/sys/`, `/stg/`, `/btl/`,
  `/bgm/` and `/str/` -- with the extensions `.exe`, `.bin`, `.dat`, `.pss` and `.ovr` at
  `0x002B485C`, and there is no `/icon.sys` among them.
  The container is the disc's **`SShd` file**, and the boot code says so.  The
  descriptor at `0x0044A360` holds the file's own header record: the magic **`dhSS`** at
  `+28` (the `SShd` signature, the PS2 disc's own system data file), the header's size
  **128** at `+36`, the file's whole size **5720** at `+40` and its number of entries
  **258** at `+44`.  The file is opened at boot by `jal 0x0019D310` at `0x001605E4` with
  that descriptor and the size 20736, and the reader at `0x0019D380` recognises the file
  by comparing the entry's `+12` with `dhSS` (`lui v1,0x6468` and `ori v1,v1,0x5353` at
  `0x0019D3A0` and `0x0019D3A8`).  Two hundred and fifty eight entries of sixteen bytes
  leave 1592 bytes of header, and the retail's picture list is built from them.
  The file sits in the disc's **root**, which is why the retail reads it straight from the
  disc rather than from one of the folders -- and why the retail's own installer, which
  copies only the six folders and the executable, leaves it behind.  So an installed retail
  disc cannot show the world map's picture, the camp menu's own pictures or the battle
  command cross's selected cell picture either, and our install has the same shape.  The
  container's own SHA-256 is only in the disc image, so the install manifest cannot list
  it yet.
  **Wave 224 (the `SShd` picture container is not on the disc image either)**: the earlier note
  said the container sits in the disc's **root** and that the retail's installer leaves it
  behind.  That was half right: the disc image's own directory tree does not list an `SShd`
  file at all -- it holds only `SYSTEM.CNF`, `MODULES`, `SYS`, `STG`, `BTL`, `BGM` and
  `SCUS_972.03` -- and a scan of the whole two-and-a-half-gigabyte image for the container's
  **`dhSS`** magic finds nothing anywhere in it.  So the file is not on the disc to be
  copied: the retail's boot code opens it at `0x001605E4` with the descriptor at
  `0x0044A360` and the size 20736, and it is the **retail's own installer** that writes it
  out.  The pictures it holds -- the world map's art, the camp menu's own pictures, the
  battle command cross's selected cell, the camp tab bar's sixth icon -- are therefore
  reachable only from a retail install, and not from the disc image alone.
- **Wave 200 (the camp menu has SIX pages, and the sixth tab's place)**: the retail's camp
  menu has **six** pages, not five.  The longplay's camp tab bar (WA3 part 2, t=5280 s,
  the camp's own STATUS page) shows six tabs: the `Item` tab with its flask and the word
  "Item", and then **five** icon-only tabs -- a **grey tablet** with a blue glow, the golden
  horn, the green swirl, the orange bird and the dark blue constellation.  The grey tablet
  is the **party's status** page, which the repo did not have at all: its four cards show
  each member's LV, HP, FP, VIT, MTC and NXT and their CONDITION, one a line.
  The six tabs' icons are command icons **17** (the flask), **12** (the grey tablet), **13**
  (the horn), **16** (the swirl) and **22** (the bird), each confirmed by rendering the
  disc's own pixels beside the footage's; the sixth, the constellation, is still the
  `SShd` picture.  Their dark icon cells sit at game x **187, 233, 283, 331, 378 and
  427**, measured from the same frame, so the bar now places each tab at the retail's own
  place.  The camp's pages are numbered from the new status page: Items 0, Status 1, ARM &
  Mediums 2, Garden & Quests 3, System & Save 4 and the World Map 5.

  The **status page's own words** are in the disc too: the executable's string block at
  `0x004DAD98` holds `LV`, `HP`, `FP`, `VIT`, `MTC`, `NXT` and `CONDITION` one after another,
  with the format strings that go with them -- `%3d` for the level, `%4d` and `%6d` for the
  health, `/100` for the force points, `%3d/%3d` for the material count and `%7d` for the
  experience -- and the repo now reads them from there.  The longplay shows the page's four
  cards with each member's numbers one a line, the **label in green** and the **value in the
  panel's own ink**, the name beside the LV and the CONDITION under them, so the cards are
  drawn that way too.  Each card also carries the retail's two **gauges** on its right: a
  segmented bar for the force points (the blue one, at game x 223 to 244 and y 169 to 176)
  and a solid bar for the vitality (the orange one, at game y 182 to 205), which the repo
  does not draw yet.  The disc's own format strings go with them: `%3d` for the level, `%4d`
  and `%6d` for the health, `/100` for the force points, `%3d/%3d` for the material count
  and `%7d` for the experience.  The campaign's status page is the second tab, the grey
  tablet, and the camp's own pages are numbered from it.  The bar's six icons are the
  command icons 17, 12, 13, 16 and 22 and the constellation from the picture container, and
  the tab bar's six cells sit at game x 187, 233, 283, 331, 378 and 427, and the six tabs
  carry the command icons 17, 12, 13, 16 and 22 and the constellation, and the status
  page's cards show each member's own numbers with the label in green, and the whole bar
  is a row of six 32 by 32 command icons, and the sixth is the picture the disc's container
  holds.

  The two macOS builds now run one after the other, the iOS build first.  They share one
  small runner pool, and the iOS build needs thirteen minutes once it has a runner while the
  Universal build needs three: with the two competing, whichever is second waits in the
  queue and is cut off by the platform's fifteen minute ceiling before it can report.
  Sequenced, each has the pool to itself.
- **Wave 199 (the camp Item page's scrollbar)**: the retail's camp Item page carries a
  **scrollbar** on its right -- the longplay (WA3 part 2, t=3711 s) shows a narrow strip at game
  x 608 to 617 with a green marker at the top and the track running from game y 100 to 474 --
  and the repo draws none.  The disc's camp Item page draw (`0x00221D50..0x00222470`) asks
  for it at `0x002220E4`: `jal 0x00125810` with the rectangle **x 600, y 12, 164 wide and 180
  tall** and `t1 = 24`, the number of pages the list has.  The routine at `0x00125810`
  takes the track's length as the width less twenty-four (`addiu a2,a2,-24` at
  `0x00125810`), scales the cursor's place along it (`mult v1,a2,t0` at `0x00125814` and
  `div zero,v1,a3` at `0x00125824`) and divides the marker out against the track less the
  number of pages (`subu t3,a3,t0` at `0x00125838` and `div zero,a3,t3` at
  `0x00125884`), so the **marker is proportional**: its size shrinks as the list grows.
  The scrollbar's own art is a picture -- the frame it is drawn in is a window frame, and
  the green marker is a sprite -- so both are in the disc's `SShd` file and the
  scrollbar is recorded as a gap rather than drawn from nothing.  The **geometry** above is
  what the disc says, and it is what the repo would use once the pictures are readable.
- **Wave 198 (the camp Item page's list and its tab row sit at the retail's own game y)**:
  the camp Item page's Use / Move / Sort row and the item list below it sat **twenty-seven game
  pixels too high**, so the row of names and the row of icons did not line up with the
  retail's.  The longplay fixes both: the Use / Move / Sort row's frame is at game y 52 and
  its labels just below, the list's own frame is at game y 103 and the first row's icon at
  game y 109 (WA3 part 2, t=3711 s).  The grid now places its rows at the retail's own game
  y -- the list at 53 and the tab row at 21 -- and lays the tab row out as soon as it is
  built rather than only when the grid's scale changes.
  The list's **columns** were already right: the three columns' icons start at game x 36,
  216 and 396, a hundred and eighty pixels apart, and the rows are twenty game pixels
  apart (`addiu s4,s4,20` at `0x00221F34`), so the first row now lands on game y 109 in
  every column at once.
- **Wave 197 (the camp Item page's own row of five tabs belongs to the Sort submenu)**: the
  camp Item page carries a **second** row of tabs of its own -- Sort, Consumables, Gear, Event
  Items and Skill, from the second camp label table at `0x002E339C` -- and the repo drew
  that row **always**, so it lay across the item list's first row.  The disc says otherwise:
  `SCUS_972.03 0x00222370..0x002223D8` draws the row inside the camp Item page's own draw
  routine (`0x002221D50..0x00222470`) but only in the submenu's state **3** -- `li v1,3` and
  `bne a0,v1,0x00222460` at `0x00222370` and `0x00222374` skip the whole block -- and the row's
  labels come from `0x002E339C` (`lw t0,13212(at)` at `0x002223BC`), drawn at x 8, 16, 34, 54
  and 74.  The submenu's states are **1** (Use), **2** (Move), **3** (Sort) and **21** (the
  Sort submenu's own list, drawn at `0x002222DC`).
  The longplay agrees: the camp Item page at WA3 part 2, t=3711 s shows the camp menu's own
  **Use / Move / Sort** row above the list and nothing else.  The repo now keeps the camp Item
  submenu's tab and shows the five-tab row only while the Sort tab is the active one.
- **Wave 196 (the camp page tab bar's icons are command icons, not inline UI icons)**: the
  retail's camp menu page tabs are **32 by 32 command icons** from the executable's command
  icon table at `0x00301690` (1024 bytes each, drawn in `SYS.BIN`'s command palette), and
  not the 24 by 20 inline UI icons the repo used to draw.  The longplay's camp bar
  (WA3 part 2, t=3715 s) shows the `Item` tab as a flask beside the word "Item", and then
  four icon-only tabs: a golden horn, a green swirl, an orange bird and a dark blue
  constellation.  The first four are **command icons 17** (the flask), **13** (the horn),
  **16** (the swirl) and **22** (the bird), each confirmed by rendering the disc's own
  pixels beside the footage's and comparing them shape for shape.  The fifth, the dark
  blue constellation, is **not** in the executable's command icon table nor in its inline
  UI icon table: it is a picture in the disc's `SShd` file, which the retail's own
  installer does not copy, so the System tab keeps a placeholder.  The `SYS/SYS.BIN` blocks
  and `SYS/J00.BIN` were checked for it as well and do not hold it either.
  The bar's geometry is measured from the same footage: the `Item` tab's dark icon cell
  sits at game x 188 to 220 and the four icon-only tabs' cells at game x 280, 328, 376 and
  424 -- a forty-eight pixel pitch -- with each icon 32 by 32.  The camp menu's window
  carries a two pixel border and a fourteen pixel margin, so the bar's own left edge is
  sixteen game pixels inside the screen's edge.

  The camp panel's own parchment already matches: the longplay's blank panel area reads
  about (144, 125, 76) against our (142, 125, 77).  What the retail has and the repo does
  not is a faint **dither** over that parchment, which comes from the window frame -- a
  picture, so it is in the disc's `SShd` file along with the camp tab bar's
  fifth icon and the world map's map art.  `SYS/SYS.BIN` and `SYS/J00.BIN` were checked
  for it: they hold the interface's text, symbols, grain and noise sheets, but not the
  window frames.  So the dither is recorded as a gap rather than guessed at.
- **Wave 195 (the actor path walked point to point, as the retail walks it)**: the retail's `act_path`
  handler does not move the actor as it reads the path -- it **appends each move's destination to
  the actor's own track**, and each point carries the **distance walked so far**, which is its
  time along the path (`add.s $f12,$f1,$f0` at `0x001227E4`, with the speed read from
  `gp-29576` and the distance just walked from `gp-32748`).  The hook's tick then walks those
  points **a segment at a time** (`0x001B95A0..0x001B95C4` takes the point's own position and
  the previous point's, and their differences as the segment's spans).  The repo parsed the path
  into waypoints but moved the actor **straight from wherever it stood to each waypoint**
  (`node.Position = track.MoveStart.Lerp(track.MoveEnd, t)`), so an actor with a path of several
  points cut the corners.  The camp and field actors now collect the path's points with the
  times the retail gives them and walk them point to point, and the contract asserts both the
  points and the timing.
- **Wave 194 (hook 2136's per-actor track, decoded from the disc)**: the hook's `tick`
  (`0x001B9400..0x001BA344`) is a **spline** over the actor's own track points, and its pieces are now
  known.  The slot's `+2` and `+4` are the first two captured coordinates: when either reads zero
  the slot is freed (`sh zero,2(s3)` and `sh zero,4(s3)` at `0x001B9474` and `0x001B9478`,
  `sw zero,128(s3)` at `0x001B947C`), which is the rule the repo's Wave 172 recorded.  The actor's
  own base pointer plus **3136** is where its track points live (`addiu v1,v1,3136` at
  `0x001B94F0`), and a point is **288 bytes** on (`sll v1,s2,3` / `addu v1,v1,s2` / `sll a2,v1,0x5`
  at `0x001B950C`..`0x001B9514`, that is `s2 * 288`).  Each point holds its position as **three
  floats** -- X at `+0`, Y at `+4` and Z at `+8` -- read with `lwc1` from the table at
  `0x006500D0 + 208` (`lui v1,0x65` / `addiu v1,v1,208` at `0x001B9518` and `0x001B951C`), and the
  point's **time** beside them.  The segment between two points is interpolated by the elapsed
  time clamped to the segment (`0x3FC90FDB` and `0xC0490FDB` at `0x001B95D4` and `0x001B9628` are the
  clamp bounds), the X and Z spans divided out at `0x001B96F8` (`div.s $f4,$f0,$f1` and
  `div.s $f5,$f21,$f1`), and the **four** control weights blended into the output buffer at
  `0x001B9738`..`0x001B97CC` (`mul.s $f1,$f4,$f2` and the three that follow), so the track is a
  cubic spline through its points rather than a straight lerp.  The repo captures V[1..8] and
  zeroes them, exactly as the retail's `init` does, but it never runs the tick's interpolation,
  so the actors it moves do not follow their tracks.  The table's layout is now known; the
  interpolation still needs the weights' exact formula before it can be written.

  The weights are now read too: the constants loaded at `0x001B9704`..`0x001B9714` are **1, 3, 4, 5
  and 6** (`0x3F800000`, `0x40400000`, `0x40800000`, `0x40A00000`, `0x40C00000`), and the four blends
  written into the output buffer at `0x001B9738`..`0x001B97CC` are `f4 * f2` and `f5 * f2` for the
  first point and `f4 * f3` and `f5 * f3` for the second, where `f4` and `f5` are the **X and Z spans**
  the segment's length divided out (`div.s $f4,$f0,$f1` and `div.s $f5,$f21,$f1` at `0x001B96F8`) and
  `f2` and `f3` are the segment's parameter at its start and end.  So the track is a **quadratic
  Bézier** through each pair of points, its parameter running from 0 to 1 across the segment, and the
  retail writes the blended X, Y and Z into the actor's own record before the actor is drawn.

  What is still missing is the **track points themselves**: they live in the retail's runtime actor
  tables -- each actor's own block, past its own flags -- and not in a table the disc carries whole,
  so they have to be recovered from the stage's own move records before the spline can be driven.
  The repo's `TimedHookKind.ActorLinearMove` already moves an actor along a straight line with the
  same shape of arithmetic (the timed-hook tick in `Wild3EventVm.cs`), so the spline's own blend is
  the only new piece -- but it cannot be written until the points are read.

  The track's **source** is already in the repo, though: the `act_path` opcode (`0x19`) is parsed
  into waypoints and handed to `Wild3Host.StartActorTrack` (`Wild3EventVm.cs`, `OpActorPath`), and
  the stage scene already runs the track in `AdvanceActorTrack`.  What that runner does differently
  from the retail is the shape of the motion: the repo moves the actor in a **straight line** between
  a waypoint and the position it started from (`node.Position = track.MoveStart.Lerp(track.MoveEnd, t)`,
  the timed-hook tick in `StageScene.Cutscene.cs`), while the retail walks the track **a point at a
  time**, blending the two ends of each segment by the elapsed time and stopping on the point's own
  time.  So the two agree on where the actor goes and differ in how they get there.

  The **time** each point carries is the distance walked so far: the `act_path` handler accumulates
  the actor's speed (`lwc1 $f1,-29576(gp)` at `0x001227DC`) and the distance just walked
  (`lwc1 $f0,-32748(gp)` at `0x001227E0`), adds them (`add.s $f12,$f1,$f0` at `0x001227E4`),
  rounds the sum through `jal 0x0018FD50` and writes it back as the running time
  (`swc1 $f12,-29576(gp)` at `0x001227EC`).  So the track's points are timed by the path's length,
  and hook 2136's tick walks them by that clock.
- **Wave 193 (where the world map's picture art lives)**: the world map's picture is entry 1728 + 57 of the
  retail's global picture table, but its **texels** are not in the disc's plain data: they are inside the
  compressed blocks of `STG/STGMAP.BIN`, the world map's own stage file.  The container's picture list is
  built at boot from a table of 32-bit words -- the depth in byte 0, the flags in byte 1, the width in
  byte 2 and the height in byte 3 -- but a search of `STGMAP.BIN` for that word with the width 400 and
  the height 232 finds only the *compressed* copies of it (the byte pair `90 01` at offsets like
  `0xF1EEA` and `0x58CDAA`), each sitting inside a block's payload rather than in a picture table,
  so the width and height have to be recovered by expanding the block first.  The retail's loader at
  `0x00160020` walks that expanded picture list, and `0x0015FE70` then de-swizzles each picture's
  texels.  So drawing the world map's picture needs the STG map file's block expansion and the
  de-swizzler; both are known in shape and neither is written yet, and the gap is recorded rather than
  guessed.  The loader is not a one-off: `0x001651F0` -- which maps a picture type to one of three
  containers -- is called from **more than a hundred** places across the executable, so the picture
  resource loader is the last big piece of the retail's front end, and every picture the game shows
  that is not already in the executable's own tables goes through it.

  The container is the disc's **`SShd` file**, and that is now read out of the disc rather than
  guessed at.  The boot code's descriptor at `0x0044A360` holds the file's own header record, and
  the record says what the file is: the magic **`dhSS`** at `+28` (the `SShd` signature, the
  PS2 disc's own system data file), the header's size **128** at `+36`, the file's whole size
  **5720** at `+40` and its number of entries **258** at `+44`.  The file is opened at boot by
  `jal 0x0019D310` at `0x001605E4` with that descriptor and the size 20736, and the reader at
  `0x0019D380` compares the entry's `+12` with `dhSS` (`lui v1,0x6468` and `ori v1,v1,0x5353` at
  `0x0019D3A0` and `0x0019D3A8`) to recognise it.  Two hundred and fifty eight entries of
  sixteen bytes leave 1592 bytes of header, and the retail's picture list is built from them.

  The earlier note that the container was the disc's `/icon.sys` was **wrong**: `/icon.sys` and
  `/wa3icon.ico` are the retail's **memory card save paths**, sitting in the executable beside
  `hdd0:PP.SCUS-97203.SCEA.WA3` and `/BASCUS-97203WA0611??`, and they have nothing to do with the
  pictures.  The disc's own folders are six, and the executable's directory table names them at
  `0x002B4820`: `/exe/`, `/sys/`, `/stg/`, `/btl/`, `/bgm/` and `/str/`, with the extensions
  `.exe`, `.bin`, `.dat`, `.pss` and `.ovr` at `0x002B485C`.  There is no `/icon.sys` among them:
  the `SShd` file sits in the disc's **root**, which is why the retail reads it straight from the
  disc rather than from one of the folders.

  **The retail's own installer does not copy the container** -- the install manifest
  (`installation/retail_digests.json`) lists the BGM, BTL, MODULES, STG and SYS trees and the
  executable, and the root's `SShd` file is in none of them -- so the container is not on an
  installed disc at all.  That is the concrete reason the world map's picture, the camp menu's own
  pictures and the battle command cross's *selected* cell picture are all missing here: they are
  in the `SShd` file, not in the executable's own tables, and the retail's installer leaves that
  file behind.  So an installed retail disc cannot show those pictures either, and our install has
  the same shape: the container is simply not there.  Adding it would need the file's own
  SHA-256, which only the disc image carries, so the install manifest cannot list it yet.
- **Wave 192 (the retail's global picture table's record format)**: every picture the retail draws -- the battle
  command cross's icons, the camp menu's tab icons and the world map's map picture alike -- lives in
  **one** table of sixteen-byte records, and the record's layout is now known from the loader at
  `0x00160420`: the texture's GS format at `+16` (`li a2,4` and `ori a1,a1,0x6` at `0x00160438`
  and `0x00160440`), the texel size 14 at `+24`, the **texel pointer** at `+32` (a 64-bit
  address, `dsll32 a2,a2,0x0` and `or a2,a3,a2` at `0x00160450` and `0x00160458`), the clut pointer
  at `+64`, and the palette and sprite ids 80, 81, 82 and 83 at `+40`, `+56`, `+72` and `+88`.  The
  picture's own width, height and colour depth come from a **32-bit word per picture** in the
  container, read at `0x00160050` as the depth in byte 0, the flags in byte 1, the width in byte 2
  and the height in byte 3 (`srl v0,v0,0x8`, `andi v0,v0,0xff` and `srl v0,v0,0x10` at
  `0x0016006C`, `0x00160070` and `0x00160080`).  The texels themselves are **swizzled** by
  `0x0015FE70`, which computes the standard PS2 page pitch from the width and the depth.  The
  world map's picture is entry 1728 + 57 of this table, so drawing it needs the container's
  loader and its de-swizzler; that remains the recorded gap.
- **Wave 191 (the battle command cross's selected cell uses a second picture)**: the retail marks the cell the
  cursor is on with a **different picture**, not with a scale.  The cross draw at `0x0012B8E4` reads the
  picture descriptor's own `+34` halfword and tests its bits: **bit 0** picks the selected variant
  (`andi v1,a0,0x1` then `bnez v1,0x0012B928`) and the draw then takes its picture from the
  table at `0x0054C320 + (index + 1) * 16` (`addiu a1,t0,1` and `sll v0,v0,0x4` at
  `0x0012B900` and `0x0012B918`), while the plain cells come from the table at `0x0054C320 +
  index * 16` (`0x0012B928`..`0x0012B94C`).  The same pattern appears in the cross draw at
  `0x0011D400` (`lh v1,34(v1)` and `andi v1,v1,0x1`), where the two tables are the ones at
  `gp-29972` and `gp-29964`, set to `0x0054C390` and `0x00543730` at `0x0011D1B8` and
  `0x0011D1A4`.  So the repo's swell -- which made the cursor's cell a quarter wider than the
  rest -- stood in for a picture the retail simply draws instead.  The selected cell's own art
  lives in the runtime picture table and still needs its loader.
- **Wave 190 (the world map's region records and their selection)**: the world map's regions live in the
  **same twelve-byte record table** the camp item list uses, at `0x0067B9D0` -- the camp list reads
  the count at `+2` and the name's index at `+0` (`lh s3,2(v0)` and `lh s1,0(v0)` at
  `0x00221E58` and `0x00221E60`), and the world map's own draw walks the same table: at
  `0x0029EE58` it reads the region panel's x from `84(s3)` and indexes the records at
  `0x0067B9D8` by `x * 12` (`sll a1,a2,2` / `addu a1,a1,a2` / `sll a1,a1,1` at
  `0x0029EE70`..`0x0029EE78`).  The world's own coordinates and the regions' flags therefore
  share one table, and the world's region list is a view of it.  The region's own selection
  state still needs decoding before the list's chosen box can be placed by the disc's rule
  rather than by the repo's cursor.
- **Wave 188 (the retail camp item list's column positions)**: the camp item list's three columns sit at
  **fixed game positions**, not at equal shares of the panel.  The longplay's camp page (WA3 part 2,
  t=3715 s) shows the three columns' icons starting at game x **36**, **216** and **396** -- a hundred and
  eighty pixels apart -- with each row's count right-aligned at its own column's right edge, the
  first column's count digits ending at game x 178 with the second column's icon at 184.  The disc
  agrees on the row count and the pitch: `slti v0,s0,15` at `0x00221F2C` gives **fifteen rows** to a
  column and `addiu s4,s4,20` at `0x00221F34` the **twenty** game pixel row pitch, and after the
  fifteen rows the retail draws the column's own band as a **192 by 20** box in colour **12**
  (`li a2,192` / `li a3,20` / `li a0,12` at `0x00221F44`, `0x00221F48` and `0x00221F40`), at
  `x = (the panel's x - the column's x) * 80 + 14` (`addiu a1,v0,14` at `0x00221F64`).  The repo split
  the grid into three equal shares of the panel's width, which put the third column's count at the
  screen's right edge and the columns' icons nowhere near the retail's; the grid now lays its
  columns out at the retail's own game positions and pitch.
- **Wave 187 (the retail world map's region list, drawn in the right panel's own coordinates)**: the retail's world map
  window is four 64-byte windows -- the frame at `+0`, the map's base picture slot at `+64`, the overlay slot
  at `+128` and the **right panel** at `+192` (the `jal 0x11D370` calls at `0x0029EBC0`,
  `0x0029EB6C`, `0x0029EB78` and `0x0029EE34`) -- and the region names are drawn inside that panel's own
  frame, not over the map in the screen's coordinates.  The longplay's world map (WA3 part 2, t=3729 s)
  measures the panel: its frame border at game x **355** and its top border at game y **90**, with the chosen
  region's lighter box from game x 363 to 552 and its top edge at game y 93, so the box's left edge is the
  panel's border plus eight game pixels and the first name's top is the panel's border plus four.  The repo
  drew the list over the map in the screen's coordinates at x 366, y 16, which put it on the map's top left
  instead of in the panel; the list now draws at the panel's origin with the box at the panel's own x and
  the name fourteen pixels inside it, as the disc's `addiu a1,v1,14` at `0x0029EE24` has it.  The panel's
  own contents -- the map picture and the panel's frame -- are still the recorded gap.
- **Wave 186 (the retail camp tab bar's second icon table)**: the camp tab bar reads its icons from a
  **second** inline UI icon table, not the one the repo uses.  The draw at `0x002282B8..0x002282CC` and
  `0x0028300..0x002831C` takes the tab's icon index and addresses
  `0x0031B690 + index * 480` -- `(index * 16 - index) * 32` at `0x002282BC` -- while the repo's camp tab
  icons are read from `0x0030B690`.  The two tables are 65536 bytes apart, that is **136 icons**
  further on, and the one at `0x0031B690` is not blank where the one at `0x0030B690` is (its first
  bytes are `18 0b 05 00 ...` against `00 00 00 00 ...`), so they are different pictures.  The per-tab
  index itself comes from a byte at `0x0066B950 + tab + 24` (`lbu v1,24(v0)` at `0x0028299C`, with
  `v0 = 0x0066B950 + tab`), which the retail fills at run time, and a tab whose byte is zero draws
  no icon at all.  The four icon-only tabs the longplay shows as a golden wing, a green swirl, an orange
  bird and a field of stars therefore have their indexes in that second table, and the repo's
  `TabIconIndexes` (36, 41, 38, 149, 277) are read from the wrong one.  The tab's index byte
  selects the entry: the draw takes the entry `14` when the tab has no icon of its own and `15`
  when it has one (`movz a3,v0,v1` with `v0 = 15` at `0x002282B8` and `0x002830C`), so the two
  entries live at `0x0031D0D0` and `0x0031D2B0`, and the picture within an entry is picked by its
  id -- **204** for the inline UI icon and **348** for the command icon (`li a0,204` at
  `0x002282AC` and `li a0,348` at `0x0028304`).  An entry is not a bare image but a **container**
  of pictures: the entry 15's bytes run `96 93 03 00 00 00 00 00 04 d2 ac aa ...`, a header
  followed by picture data, so the second table needs the retail's picture-resource loader before
  the four icons can be drawn.  The camp tab bar's per-tab positions come from the table at
  `0x002F07E0` and the labels from `0x002E3390`; both still need wiring in, and the icons with them.
- **Wave 185 (the retail camp menu's page tab bar's structure, decoded from the disc)**: the retail's camp tab bar is
  a row of up to **ten** tabs (`slti v0,s0,10` at `0x00228288`), and each tab is an **icon followed by its label**, not a
  bare icon in a box.  The draw at `0x00228168..0x00228278` reads the tab's own **x** from the table at
  `0x002F07E0` (`addiu v0,v0,-2016` then `addu v0,v0,s7` and `lh v1,0(v0)` at `0x0022821C`..`0x00228224`), draws the
  icon **24 by 20** at `x + 14` (`addiu a1,s2,14` at `0x00228228`, `li a2,24` / `li a3,20` at `0x00228230` /
  `0x00228234`) and the **label** at `x + 16` in a 32-wide box (`addiu a1,s2,16` at `0x0022826C`), with the label's
  text coming from the camp menu's label table at `0x002E3390` (`lw t0,800(s5)` at `0x00228268`).  The `Item` tab's
  own icon is the command icon 17 read from `0x0030B690 + 15360` (`addiu t0,v0,15360` at `0x00228174`), drawn
  32 by 32, and the four icon-only tabs take their icon from the inline UI table with the index
  `0x0066B968 + n` (zero meaning no icon).  The longplay's camp bar (WA3 part 2, t=3715 s) shows the `Item` tab
  as a **flask icon with the word "Item" beside it**, its ink measured at game x 185 to 214, so the icon sits
  at the tab's own x plus fourteen and the label follows it -- the repo centred a bare icon in an equal
  slot across the whole bar instead, with no label at all.  The camp tab bar now draws the `Item` tab
  that way -- the flask at the tab's left plus fourteen and the label beside it in the panel's own ink
  (the longplay measures the label's ink at `(10, 0, 0)`) -- while the four icon-only tabs keep their
  bare centred icon.  The per-tab positions the disc's table holds are the next thing to wire in.
- **Wave 184 (the retail world map picture's place in the retail's global picture table)**: the world map's picture is
  not a separate resource but an entry in the **one global picture table** the battle command cross uses too:
  the cross draw at `0x00121D390` and the world map's base blit at `0x00120FB0` compute their picture's record
  the same way -- `lh a2,8(v1)` for the table's picture index, `addiu a2,a2,1728` for the table's base offset
  and the cursor's own term -- so the world map's pictures are entries **1728 + 37 to 1728 + 60** of the
  table at `0x00534360`, whose records are sixteen bytes each (the texture's format at `+16`, the picture's
  tint at `+44` and `+48` and its texel pointer at `+32`).  The table is filled at boot by
  `0x00160180..0x001601E0`, which writes each record's width, height and colour depth together with its
  texel pointer, and the texels themselves come from the retail's own picture container, swizzled by
  `0x0015FE70`.  Which world map is drawn is chosen by the hook's `V[1]` (`0x0066B274`) through a **jump
  table of six entries at `0x004EE9D0`** (`sltiu at,v0,6` at `0x0029EBCC`, `addiu v1,v1,-5680` at
  `0x0029EBE0` and `jr v0` at `0x0029EBEC`), so the six world maps each have their own draw routine.  The
  picture's art still needs the container's loader before it can be drawn, and that is recorded as a gap.
- **Wave 183 (the retail camp Item page's panel background)**: the longplay's camp `Item` page (WA3 part 2,
  t=3715 s) shows the panel's parchment **dithered** -- a fine light-and-dark texture over the whole
  list area, measured at the panel's right margin as alternating bands about twenty game pixels
  apart between roughly `(146, 127, 80)` and `(65, 44, 0)`.  The retail draws that background with its
  own window texture rather than a flat colour, and the repo's camp panel still uses a flat fill,
  so the texture is left as a known gap.  The retail's camp item list also draws a **192 by 20**
  box in colour **12** once per column (`li a2,192` / `li a3,20` / `li a0,12` at `0x00221F44`,
  `0x00221F48` and `0x00221F40`, blitted with `jal 0x122E80` at `0x00221F60` at
  `x = (the panel's x - the column's x) * 12 + 14`), which is the column's own band behind its rows.
- **Wave 182 (the retail camp item list's dimmed names, decoded from the disc)**: the camp `Item` page draws each
  item's name in one of two colours, and the longplay (WA3 part 2, t=3715 s) shows the rows the player cannot
  currently use drawn in a dim grey-green (Mini Carrot, Seed Powder, Magicleaner, Clear Chime, Heart Leaf) while the
  usable ones are in the panel's own ink.  The retail's camp item list draws at `0x00221E30..0x00221F00`: it walks the
  held items, reads each one's 12-byte record from the table at `0x0067B9D0` (`lh s3,2(v0)` at `0x00221E58` for the
  count, `lh s1,0(v0)` at `0x00221E60` for the name's index), **skips an item whose count is zero**
  (`beqz s3,0x00221F28` at `0x00221E5C`), and then picks the name's colour with
  **`movz s1,a2,a3` at `0x00221EF0`**: `a2` is colour **7** (the dim one) and `a3` is the record's own
  `+8` halfword (`lh a3,8(v0)` at `0x00221ED4`), so an item is drawn dimmed exactly when that halfword is
  non-zero.  That halfword is the **not-usable** flag: `0x0029D3D8` calls the bitmask test `0x00171A60` with the
  item's record and, when it returns non-zero, sets the record's `+8` to **1** (`li a0,1` / `sh a0,8(a1)` at
  `0x0029D3F4`/`0x0029D3F8`) and its `+4` to 164; otherwise it clears both (`sh zero,8(v1)` at `0x0029D414`).
  `0x00171A60` is a bitmask test against a 32-bit mask table at `0x0067B470` indexed by `flags >> 5`, so the
  dimming follows the retail's own per-item usability flags rather than any guess.  The repo's
  `Wild3World.IsCampItemUsable` already reads the same rules the disc's `0x0018C960..0x0018CB00` applies
  (`0x002E7A88 Flags1 & 0x01` plus the save-coin, Corpse Ring, mounted and Overworld lockouts), so the
  camp item grid now draws a name the rules do not allow in the dim ink: about `(0.35, 0.32, 0.19)`, which
  the footage measures at `(88, 81, 48)` against the panel's own brown `(47, 26, 0)`.  The longplay's page
  then matches: Mini Carrot, Seed Powder, Magicleaner, Clear Chime and Heart Leaf read grey-green while
  the rest read brown, and those five are precisely the items `IsRetailCampUsableItem` refuses.
  The capture was checked against the footage pixel by pixel: the dim ink measures **(89, 81, 45)** in
  the longplay and **(90, 82, 49)** in the render, against the panel's own brown of **(48, 27, 0)** in
  both, and the dim rows agree item for item -- the longplay's dimmed Mini Carrot, Seed Powder,
  Magicleaner, Clear Chime, Heart Leaf and Warp Star are all dimmed in the render, and its bright
  Duplicate, Heal Berry, Holy Root, Toy Hammer, Growth Egg, LVL Apple, Soul Feather and Taped Photo
  are all bright.
- **Wave 181 (the retail Filgaia World Map's panel, and its region list's own coordinates)**: the world map's panel is built from **four windows** of 64 bytes of state each -- the panel's frame at `+0`, the map's base picture slot at `+64`, the map's overlay picture slot at `+128` and the **right panel** at `+192` (`jal 0x11D370` with `addiu a0,v0,+64` at `0x0029EB6C`, `+128` at `0x0029EB78`, `+192` at `0x0029EE34` and `+0` at `0x0029EBC0`).  The region names are drawn in the **right panel's own coordinates**, not the screen's: the loop at `0x0029EDA0` walks the ten-byte region records at `0x002D9FD0`, reads the name's pointer from the names table at `0x002D7158 + id*4` (`lw t0,212(v0)` at `0x0029EDCC`, the table being `0x002D7158 + 20*id`), and draws the name at **`s2 + 16`** with `s2` stepping by **twenty** (`addiu s2,s2,20` at `0x0029EDE4`) -- so the names sit at the panel's y 16, 36, 56, 76 and 96.  The selected region is drawn in colour **7** and the rest in colour **1** (`movz a2,a0,a3` at `0x0029EDD0`), and its highlight box is **144 wide and 20 tall** (`li a2,144` / `li a3,20` at `0x0029EE0C` / `0x0029EE10`) at `x = 20*index + 14` (`addiu a1,v1,14` at `0x0029EE24`).  The longplay's world map (WA3 part 2, t=3729 s) confirms the panel: a title bar reading "Warp Star 22", the map picture on the left and the region panel on the right, with **Midland Station** in the lighter box above Westwood, East Highlands, Dune Canyon and Southfarm, the name rows twenty game pixels apart.  The longplay's world map (WA3 part 2, t=3729 s) measures the panel: the region panel's frame
  border at frame x 395 to 396 (game x 355 to 356) and its top border at frame y 96 to 101 (game
  y 90 to 94), the chosen region's lighter box from frame x 404 (game 363) to frame x 614 (game
  552) with its top edge at frame y 100 (game 93), and the name rows twenty game pixels apart --
  so the box's left edge is the panel's border plus eight game pixels and the first name's top is
  the panel's border plus four.  The map picture itself is drawn inside the panel's own frame at
  frame x 40 (game 36) and frame y 97 (game 91).
  The repo draws the list in the **screen's** coordinates (y 16, x 366), which puts it over the map's top left instead of the right panel; the panel's own origin has to be measured before the list can be placed correctly, and the picture's art still needs its loader.
- **Wave 180 (the retail Filgaia World Map's picture, decoded from the disc)**: the world map's picture is drawn by `SCUS_972.03 0x0029EBF4..0x0029ED38` as **two half-pictures, each 400 by 232 at (0, 8)** -- every call zeroes the x (`paddub a0,zero,zero` at `0x0029ECEC`) and sets `a1 = 8`, `a2 = 400`, `a3 = 232` (`li a1,8` / `li a2,400` / `li a3,232` at `0x0029EBF8..0x0029EC00`), and blits with `jal 0x120FB0` (the base) then `jal 0x121400` (the overlay).  The picture pairs are **(57, 58), (39, 40), (59, 60) and (37, 38)** (`li t0,57` / `li t0,58` at `0x0029EC08` and `0x0029EC20`, and the same pattern at `0x0029EC40`, `0x0029EC78`, `0x0029ECB0` and `0x0029ECE8`), the four world maps the retail switches between.  Which pair is drawn is chosen by the hook's `V[1]` (`lw v0,-19852(at)` at `0x0029EBC8`, the same `0x0066B274` register as hook 2136), which indexes a **pointer table at `0x004EE9D0`** (`addiu v1,v1,-5680` at `0x0029EBE0`) when `V[1] < 6` (`sltiu at,v0,6` at `0x0029EBCC`).  The longplay's world map (WA3 part 2, t=3729 s) shows the map filling the screen's left from game x 0, which is the picture's own origin, and the world's right panel's own border at game x 355.  The picture's pixels live in the retail's runtime picture-resource table (the 16-byte descriptors at `0x00534360` that `0x0019A178` fills), so the art itself still needs a loader before it can be drawn; the overlay's geometry is now known and the gap is recorded rather than guessed.
- **Wave 179 (the retail battle command cross's cell brightness and size)**: the battle command cross was wrong in two ways, both fixed from the disc and the longplay.  **Size**: the retail draws every cell the same 32 by 32 picture -- the longplay's cross (WA3 part 1, t=1311 s) shows all five pictures in boxes of one size, the cursor's cell included -- while the repo swelled the cursor's cell to 1.2x with a sine wobble, so its box came out a quarter wider than the rest; the swell is gone.  **Brightness**: the retail's cross draw (`SCUS_972.03 0x0011D390`) blends each cell's picture with a 12-bit tint it reads from the picture descriptor's own colour register (`+44` bright, `+48` dim) under the GS **multiply** mode (`ori v1,v1,0x21` at `0x0011D8B8`), and a cell the retail's rules do not offer is drawn dimmed -- the longplay's Encounter cross has one Drifter and no Medium invoked, so its **up** cell (Medium) and **down** cell (Formation) are dim while **left** (Auto Battle), **centre** (Get Ready) and **right** (System) are bright, and the cursor's cell is bright whichever cell it is on (the footage shows the cursor moving from the centre at t=1311 s to the left at t=1312 s, and the bright cell moving with it).  Fitting each footage cell against the disc's own command icons (the executable's 32 by 32 sprites at `0x00301690`) gives the dimmed cells at about **0.4** of the art and the offered cells in full; the repo drew every cell in full, or dimmed the offered ones with a `Modulate`, which is an alpha blend and so lifts a dimmed cell toward the scene behind it instead of darkening it.  The dimming is now baked into the texture (`RetailContent.LoadDimmedCommandIcon`) so it multiplies the art as the retail's blend does.  The disc's help table at `0x002E231C` confirms the five Encounter cells: up Medium, left Auto Battle, centre Get Ready, right System, down Formation.
- **Wave 178 (the retail Filgaia World Map's region names)**: the disc holds the world map's names in a pointer table of 88 entries at `0x002D7158` -- the landmarks first (Filgaia, Little Rock, Baskar Colony, Boot Hill, Humphrey's Peak, Claiborne, Ballack Rise, Jolly Roger, Laxisland, ... Gob's Hideout, Den of Miasma, Fallen Sanctuary, ...) and then the **regions** from entry 53: Midland Station, Westwood, East Highlands, Dune Canyon, Southfarm, Sunset Peak, Lombardia, Sandcraft, Telepath Tower, EX File, End of Chapter 1 to 3, Millennium Puzzle #1 to #18, Telepath Tower #1.  The longplay's world map (WA3 part 2, t=3729 s, the Teleport Orb opened over the camp) lists exactly those regions on the right of the map, with the chosen one in a lighter box, so the world map overlay now shows them.

The retail **draws** that list at `0x0029ED60..0x0029EDEC`: it reads the region pointer table at `0x002D722C`, lays the names **twenty pixels apart** (`addiu s2,s2,20` at `0x0029EDE4`, the name at `addiu a1,s2,16` at `0x0029EDB8`), and draws the chosen region in a lighter 144 by 20 box (`xori v0,v0,1` at `0x0029EE20`).  The world map overlay now draws the regions that way, in the game screen's own coordinates over the map.
- **Wave 172 (retail global hook 2136, audited with true function boundaries)**: hook 2136's `init` (`0x001B9310..0x001B93FC`) copies **eight script registers** -- `0x0066B274`..`0x0066B290`, which are `V[1]`..`V[8]` because `V[0]` is `0x0066B270` -- into the hook slot at `+2`..`+16`, sets `+20` to one, and then **zeroes all eight registers** (`sw zero,-19852(at)` and so on).  The repo's model (capture `V[1..8]`, zero `V[1..8]`) therefore matches the retail.  The `tick` (`0x001B9400..0x001BA344`) frees the slot as soon as `V[1]` or `V[2]` reads zero (`lh v0,2(slot); beqz v0` at `0x001B9454`, `lh v0,4(slot); beqz v0` at `0x001B9468`), and otherwise reads the captured `V[3]..V[8]` as coordinates against the per-actor track table at `0x006500D0` (288 bytes an actor).  That interpolation is **not** yet modelled here and is left as a known gap rather than guessed.

Its shape was decoded anyway: the `tick` reads the captured `V[3]`, `V[4]` and `V[5]` as three
coordinates (`lh a3,6(slot)`, `lh a2,8(slot)`, `lh a1,10(slot)` at `0x001B94BC..0x001B94C4`) and the
bytes at `slot+12`, `+14` and `+16` as the animation, the rotation and one more (`lbu v1,12(slot)` at
`0x001B94C8`), then works along a **nine point track** held per actor at `0x006500D0`, 288 bytes an actor
(`sll v0,actor,0x3; addu v0,v0,actor; sll v1,v0,0x5` at `0x001B950C`, so `actor * 288`), each point three
floats at `+0`, `+4` and `+8` from the point's base (`lwc1 $f0,0(v1)` at `0x001B9524`).  The hook both
reads the track and writes it back inside the same frame (`swc1 $f0,828(sp)` at `0x001B9590`), so the track
is a scratch buffer for one interpolation rather than persistent state.
- **Wave 171 (the retail camp `Item` page fills the screen, and the count sits at the column's edge)**: the longplay (WA3 part 2, t=3715 s) shows the camp `Item` page's list covering the **whole** 640 by 448 screen -- no window border, no party cards -- with the camp's tab bar across the top.  The camp panel is therefore full-screen while the `Item` page is open, the rows are **twenty** game pixels apart (`addiu s4,s4,20` at `0x00221F34`), and each item's count is right-aligned at the column's own right edge -- the footage's first column's count digits end at x=178 with the second column's icon at x=184.  A structural comparison harness (`campstruct.py`) measures the panel's bounds, the number of text rows and the row pitch of our render against the footage's, which is how these numbers were confirmed.
- **Wave 170 (the retail camp item list is in ACQUISITION order)**: `SCUS_972.03 0x001721C4..0x00172218` walks the camp item list and puts a newly obtained item into the list's **first empty slot** (`lh v1,14998(slot); beqz v1,empty` at `0x001721D0`), so the camp `Item` page lists the items **in the order the player came by them** -- not in item-id order, and not in any sorted order -- until the camp's `Sort` (`0x00221748` / `0x00225844` dispatching to `0x00220E30` / `0x00220F60` / `0x00221090`) or `Move` re-orders it. The retail longplay's camp `Item` page (WA3 part 2, t=3715 s) shows exactly that: the items are in no sorted order at all. The repo now keeps the acquisition order and only switches to the sorted order once `Sort` or `Move` has been used.
- **Wave 169 (the retail camp `Item` page's cursor)**: the cursor is a light **box** around the whole row -- the icon, the name and the count -- as the retail longplay shows (WA3 part 2, t=3727 s, the `Move` tab active with the row boxed), not a fill behind the row.
- **Wave 169 (the retail camp `Item` page's tab row)**: the camp `Item` submenu's second row is the retail's three tabs -- `Use`, `Move` and `Sort` -- read from the disc's own camp item menu labels (`0x002E3390[1..3]`) and drawn at sixteen, sixty-four and one hundred and twenty-eight pixels across (`0x00221FE0..0x00222058`), with the active one boxed. The `Item` label and its icon sit at the left of the same row (the icon at x = -24, the label at x = 36). The page now has that row above the list, as the retail longplay (WA3 part 2, t=3715 s) shows.
- **Wave 169 (the retail camp `Item` page, drawn as the disc says)**: the camp `Item` page is now a **three-column icon grid of fifteen rows**, filled column by column, exactly as the disc's draw loop walks it (`0x00221D50..0x00221F70`: the outer index is the column, the inner index the row, `slti v0,s0,15` at `0x00221F2C` bounding the row to fifteen, `addiu s4,s4,20` at `0x00221F34` stepping the row). Each row is the item's **24 by 20 icon** -- the executable's inline UI icon table at `0x0030B690` at **item id + 64**, which the repo's existing `LoadInterfaceIcon` already reads -- then the name and the count, with the count right-aligned at the row's base plus sixteen (`li a1,180` at `0x00221F24`). The page had been a flat text list; it is now the retail's page. The pixel comparison against the retail longplay (WA3 part 2, t=3715 s) shows the same three-column layout with the same icon sprites (Heal Berry, Potion Berry, Revive Fruit, Toy Hammer, Lucky Card, Name Tag, Grab Bag, World Screen, Taped Photo, Adventure 1).
- **Wave 168 (the retail screen fade's frame count, and the camp `Item` page's structure)**: the retail screen fade (hook `2049`) moves its counter at `slot+0x02` by **two** a frame -- `addiu v0,v0,2` at `0x001A9464` when fading in and `addiu v0,v0,-2` at `0x001A9490` when fading out -- so the fade to full (`128`) takes **64 frames** and the fade back down takes **65**, the frame the counter first reads below zero being the frame the hook frees its slot (`jal 0x001A3BE0` at `0x001A94A4`). The repo stepped by eight, so the whole fade ran four times too fast; the step is now two, with the fade-in held at 128 while it is registered and the fade-out freeing the slot on the frame the counter goes negative. The retail `init` (`0x001A92C0`) asks `0x001A9260` whether a fade is already running and, if one is, takes the same slot over and flips it to fade out (`slot+0x00 = 1`, `slot+0x02 = 128`), which the repo now mirrors. The camp `Item` page's structure was also read off the disc: three columns of fifteen rows, filled column by column, each row a 24 by 20 icon (the executable's inline UI icon table at `0x0030B690` at **item id + 64**) plus the name and the count -- see the camp item list entry below.
- **Wave 164 hook triage (the remaining eight global hooks read from the disc)**: decoding each hook's own tick shows that `2034`, `2036`, `2071`, `2097` and `2150` are **GPU-side** controllers whose whole effect is VU1/GIF/GS work — `0x00160420` palette uploads, `0x0015FC90` GS transfer-buffer writes, `0x001E9F50`/`0x001E9FA0`/`0x001E9FD0` VU1 matrix transforms and the `0x0018F170` GIF tag table — with **no** CPU-visible game state to mirror, so their retail behaviour is a lifetime question alone. `2074` and `2075` are the only ones of the eight with a CPU-visible effect, and that effect is the Field Gem pickup above.

## Retail Combat, Camp & World Systems

- **Monsters (`BTL/BTLMON.BIN`)**: Decodes 440 monster entries from `0x002E8EF8`: sub-block 1 (`SShd` HD/BD sound sizes), sub-block 5–6 (256-colour palette + LZSS 8bpp texture), and sub-block 7 (HP, EXP, Gella, Drop/Steal item IDs & rates, ATP/DFP/MAG/MGR/AIM/EVA/RFX, Level, and the 8-slot `u16` elemental affinity table supporting `Normal`, `Resist`, `Weak`, `Null`, and `Absorb`).
- **Combat (`Wild3Battle` & `BattleScene`)**: ARM bullet capacities & 4-stat ARM Meister tuning (`SHT/HIT/BLT/WGT`), Force Points (`FP` & Force Levels 1–4), Force Abilities (`Gatling`, `Mystic`, `Lock On`, `Extension`, `Summon Guardian`, `Finest Arts`, `Replay`, `Accelerator`, `Valiant`, `Hyper`, `Divide`, `Double Command`, `Crossfire`), full Elemental/Support/Debuff Arcana (`Fire/Water/Wind/Earth/Light/Dark`, `Heal`, `Protect`, `Shield`, `Fragile`, `Feeble Mind`, `Quick`, `Slow`, `Decelerate`, `Reflect`, `Inspire`, `Dispel`, `Remedy`, `Revive`), 3-Medium stat stacking, 13-skill Personal Skill tree, Gears, Status ailments & retail cure items, VIT post-battle auto-recovery, Luck, Gimel Coin retry, Lucky/Gella Cards, Growth Egg, and Boss no-escape enforcement.
- **Stage & Camp (`StageScene` & `Wild3World`)**: 4-page tabbed Camp Menu (`Status`, `ARM & Mediums`, `Garden & Quests`, `System & Save`), live Filgaia Shop overlay (`Wild3Shop`), Secret Garden cultivation, Filgaia Radar discovery & Fast Travel, Horse/Sandcraft/Lombardia transports, 440-monster Bestiary, 384-chest tracking, Duplicator doors, EX File Keys & unlockables, and version 28 binary saves (including retail Auto Battle `0x002E3594..0x002E35AC` / `0x002E2404..0x002E2414` preferences & per-Drifter tactics) with FNV-1a integrity checksum.

## The dialogue window

As the retail longplay shows it, every spoken line is set in one window at the foot of the picture, laid out in the
console's 640 by 448 pixels over the 4:3 frame: a dark tab with the speaker's name at (26, 268), a tan striped window
from (26, 292) to (614, 430), the lines in the executable's 24-pixel face opening with the corner quote 「 (the lines
under it set in by the quote's width), and the speaker's portrait faded into the window's right. An announcement has no
window: its white lines sit at the picture's top left. The disc breaks its own lines.

Stage hook 2005 is not a letterbox: the longplay shows no bars through the D50 opening, which calls it.

## The D50 opening's storm and caption

Slice 905 carries the opening's own pictures: the night storm sky (33), the captions (35 to 39, each 512 by 128 stored
as 256 by 256 with its rows side by side), the `WILD ARMS 3` lettering (40), cloud pictures (41, 44 to 46), rain
streaks (42) and a rock (43). The script calls stage hook 4 with 1 to start the storm, and hook 39 with a picture,
width and height to show a caption: `39 35 0 0 512 128` is "It was a dark and stormy night...", which the longplay
shows centred at (64, 160) on the 640 by 448 screen. The storm is drawn from cloud pictures 44 to 46, drifting over
black in the longplay's olive and grey; the clouds' exact motion is the stage module's own and is approximated.

## Sky, light and the script's fades

- Stage hook 2104 names one of the slice's pictures as the sky: D50's slices name their copies of the storm sky (905
  picture 33, 906 picture 25, 907 picture 27). It is drawn behind the whole field, and the field is then lit by a dim
  blue ambient; a slice that names no sky keeps the field's own.
- Stage models, room and prop alike, are lit by the colours baked into their corners, as the console lights them: they
  are unshaded, not lit by lamps.
- A fade in blend mode 1 adds its value to the picture (the storm's lightning: 63 or 127 down to 0); it is drawn with an
  additive blend on its own rectangle and runs beside a darkening fade (blend mode 2), as slice 910 starts both at once.

## Character Selection

The selection is D50's own: at beat 1210 of slice 910 the script sets register 8 to 1, calls stage hook 3 (the stage
module's selection), opens a window at (24, 368), 592 by 56, whose text `<01>0<15>` is a line the module writes, sets the
field's brightness to 1024 (hook 2029) and loops a frame at a time while register 8 is 1, lighting the Drifter in
register 9 at 4096 and the other three at 1024 (hook 2030, by place in the party). The adapter answers as the module
does: hook 3 opens the selection, left and right write the cursor to register 9 and Circle writes 0 to register 8. The
script then closes the window, fades to black and warps to the chosen Drifter's prologue: Virginia's opens in Boot Hill
(t03, slice 161), as the retail longplay shows.

What the module draws: the lettering "Character Selection" (picture 32 of slice 910, its two words side by side from
(144, 10)) and in the window the Drifter's epithet from the executable and their difficulty as read off the longplay:
"Girl in First Class: Difficulty ★☆☆", "Boy Who Broke In: Difficulty ★★☆", "A Drifter Guardsman: Difficulty ★★★" and
"A Suspicious Intruder: Difficulty ★★☆".

A text that ends in 0x15 leaves its window up and lets the script go on; 0x01 and a digit is a line the stage module
writes into the window.

## One set of registers

The event scripts share one set of 512 registers for the whole game (`Wild3World.ScriptRegisters`), as on the console:
what one stage's script leaves in them is what the next stage's reads. D50 puts the scene Boot Hill is to play in
register 100 before it warps, and t03's entry event reads it to play Virginia's prologue ("Two weeks before the fateful
encounter...", then the Gobs in the village, then "Where's Virginia?") before the script takes her to Gob's Hideout
(D01). New Game, New Game+ and loading a save clear them.

In a text, 0x03 and a digit is that Drifter's name (0 Virginia, 1 Jet, 2 Clive, 3 Gallows).

Only the player's own steps count towards an encounter: the script moving a Drifter does not, and no encounter starts
while a script scene runs.

## Static models in sections

A slice's static model (blocks 6 and 8, and 11 and 13) is drawn in sections. The expanded mesh opens with one offset
for each draw section, and a material's bytes lie at its section's offset plus the material's own offset. A slice of
one section, such as D50's cars, starts it at 0x10; Boot Hill's thirty sections spread across the whole mesh, and read
from the wrong place their house fronts lay on the ground. The map contract checks that Boot Hill's house-front sheet
(texture 16) stands at least 300 high.

## Speakers and captions

The executable's name table holds 112 names of 17 bytes: the four Drifters twice (0 to 7), then the people of Filgaia
from 8 ("Tesla" is 26, "Uncle Gob" 111). A text names one with `<04>N`, which is entry 8 + N: Tesla's lines open with
the header `<1C><04>018<11>`. A window's speaker number names a Drifter by itself (0 to 7); anyone else is named in the
text, and a speaker named once in a scene keeps the name: the Hobgob Boss's first line carries `<1C>Hobgob Boss<11>`
and his later lines no header.

A mode-3 window of style 3 is a black box with its lines centred in it: Boot Hill's "Two weeks before the fateful
encounter..." in (100, 200, 440 by 60) and its narration in the band (0, 352, 640 by 88). D50's announcement (style 34)
keeps its bare lines at the top left.

## Busts

A text names the bust its window shows with `<1D>N`. Each stage's event image holds two blocks of busts, and each
block opens with its own 256 colours in the console's order (runs 8 to 15 and 16 to 23 of every 32 swapped). The
busts follow one after another: 192 by 128 pixels, one colour number each, row by row, with colour 0 clear.

- Below 100, N is a Drifter's bust. That block runs from the image table's first address (0x700040) to its second;
  t03 holds 24, and a stage holds between 16 and 28.
- From 100, N − 100 is one of the stage's own people. That block runs from the table's second address to the address
  the header's eighth word names (where the sound headers begin). t03's fourteen include Tesla (`<1D>100`), Shalte
  (101) and the Hobgob Boss (112).

A text without `<1D>` shows no bust. The window draws the bust at its own size in its lower right corner, faded into
the tan, as the longplay shows.

## Enter Name

Opcode 0x21 reads no operands. The retail handler picks one of eleven subsystems from the script's own state, gives it
the frame and yields, and the script waits until the subsystem is done. D50 calls subsystem 0 once the Character
Selection is taken, with the chosen Drifter in its variable 2 and 4 times the Drifter in its variable 3. D50 holds six
busts of each Drifter, so variable 3 names the first: Virginia 0, Jet 4, Clive 8, Gallows 12. Subsystem 0 is the
Enter Name window, which the longplay shows at exactly that point.

The window's words are the executable's ("Enter Name", "Reset", "OK", ": Please enter a name.", after the Drifter's
epithet). It is laid out from the longplay on the 640 by 448 screen:

- the tab at (34, 10)
- the prompt window at (34, 34, 572 by 46)
- the name, in a box at (221, 98, 200 by 32), with its cursor on the last letter
- four groups of letters on a grid with 20-pixel columns and 21-pixel rows (from x 92, 216, 340 and 458, and y 164),
  with the Drifter's bust faded into the lower right corner
- the ←, →, Reset and OK buttons along y 392

The cursor opens on A. Circle writes a letter at the name's cursor or presses a button, Cross takes a letter back,
and Start goes to OK. A name holds up to 8 letters. The "Character Selection" heading stays up behind the window.

The name the player gives is kept with the campaign (save version 16). Each `<03>N` and each Drifter speaker then
reads it, and the party member who bore the old name takes the new one.

A full-width style-3 band at the foot of the screen, such as Boot Hill's narration at (0, 352, 640 by 88), runs its
black on to the screen's last line. It also comes with a black bar across the top of the screen: in the longplay, the
scene shows only between line 41 and the band while the narration is up, and comes back whole for the dialogue
after it.

## Camera paths

A camera track (hook 2082) also holds paths, besides its sets (1 eye, 2 target), its roll (3) and its field of view
(4). Key 4's value is the picture's horizontal angle in hundredths of a degree. The camera takes the matching
vertical angle of a 4:3 picture: 5443 is 54.4° across and 42.1° up. Read as a vertical angle, it framed Boot Hill's
close-ups a third wider than the longplay.

The paths:

- **Keys 6 and 8** are the points of an eye path and a target path. Each point's beat is its time along the path, in
  frames from the path's first point. Boot Hill's narration flies one: six points 50 frames apart, from
  (1569, −878, 1905) over the crowd. The camera passes through the points on a smooth (Catmull-Rom) curve.
- **Keys 7 and 9** ease the eye or target to a point over the key's frames.

A path runs until a set or an eased move of the same end takes over. Until keys 6 to 9 were read, Boot Hill's camera
stayed low by the houses through the whole narration.

## Actor models

A character actor's definition names a model slot (the int16 at +28). The slot picks a rigged model from the
current slice's block 16, a pool of sections:

- The pool's models are counted by their skeletons, the sections that open `"216"`. A model's draw table sits just
  before its skeleton, and its packed mesh and first animation just after.
- Every slice opens with the same seven empty models, so slot `s` is pool model `7 + s`. Stage props count the same
  way (`StageModels` index `9 + s`, after the two static rooms).
- Block 0's 0x30-byte records from 0x40 name each model's texture: record `2 + m` belongs to pool model `m`.

Boot Hill's slice 161 holds eight people at slots 18 to 25, each with its own texture (39 to 46): Tesla at slot 18,
the Hobgobs from slot 19, and the townspeople. A slot whose model is rigid and empty carries its geometry as a stage
prop instead. Until slots were read, every NPC wore one fixed model (slice 910's slot 0), so Boot Hill's
crowd never appeared.

Two stage hooks change an actor's look:

- **Hook 2101 (actor, texture, n)** dresses the actor in another texture of the slice. Boot Hill's Hobgob Boss (72)
  shares the Hobgobs' model (slot 20) and is called with (72, 47, 1). Texture 47 is the red Hobgob, a sheet no
  block-0 record names. The third value is not yet understood.
- **Hook 2087 (actor, x, y, z)** scales the actor in thousandths. The Boss is set to 1200; Virginia is set to 950 in
  the train scenes.

Stage hook 2029 sets the field's brightness, and the sky is part of the field: the slice's sky picture (or the
default sky) dims with the room. At the Character Selection's 1024, the longplay's sky is as black as the room around
it. Retail stores each value as value ÷ 4096 (the hook divides by 4096.0), so 2048 is half brightness and 4096 as
built.

The Character Selection's line sits in the Enter Name window (592 by 58 from (24, 374)), set in the 24-pixel face at
full size like the dialogue.

Every face has its own metrics table: the executable's layout reads `0x2B35D0 + style × 0x2A6 + slot × 2`, with the
face's style in a global. The main 24-pixel face's table starts at 0x2B35D0, and the 0x2B3876 we used to read is the
second face's. The layout (0x11CE50) moves on by the glyph's metric advance less one, and by 8 less one for the space
(0x8140). The fifth face adds 2 to every glyph and gives the space 6; the compact face gives the space 6. Set that
way, "I'm all right." advances 117 pixels and inks 122, against the longplay's 123. The Character Selection's line inks
347 against 349. The longplay's letters are still darker and heavier than ours.

The windows' colours are measured off the longplay, where the dialogue window and the Character Selection's agree:
the tan stripes are (141, 125, 74) and (129, 113, 62), opaque, and the ink is (46, 27, 0).

### Light and colour, as the longplay shows them

- The console multiplies a texture by its corners' colours in the picture's own (display) scale, so the stage's
  vertex colours are sRGB to the engine (`VertexColorIsSrgb`). Read as linear light they washed dark rooms out and
  greyed the ground; read this way the Boot Hill ground has the longplay's darker green.
- Characters are lit smoothly (Lambert) by the stage's one directional light from in front and above, and the ambient,
  without the extra sun and fill lamps this game used to add: Jet's hat measures (209, 149, 60) against the longplay's
  (199, 156, 49).
- The console draws both sides of a model alike and lights it by its corners' normals. Godot reverses the normals of a
  triangle seen from behind, so each character triangle is wound counter-clockwise about its own corners' normals.

### The world's handedness

The console's world has Y down. Negating Y alone stood it up as a mirror image: every scene read right to left
against the longplay (Boot Hill's Jet stood on the right). The field now turns the disc's world half round about X,
negating Y and Z, which keeps its handedness: positions, model corners and normals, the ground and its walk surface
(whose triangles are named the other way round so they stay face up), the camera's eye, target and roll, and every
turn about Y or Z (negated). Boot Hill's Jet, Tesla and Virginia now stand left to right as the longplay shows them.

### The walking camera

Script command 2021 sets the camera that follows the player: pitch, yaw and roll in 4096ths of a turn, the eye's
distance from the player and the picture's focal length in pixels (-1 leaves a value as it is). Every Gob's Hideout room
sends 45 degrees, yaw 0, distance 1024 and focal 1024. The console projects with that focal length on a 224-line field
scaled by 0.47 down the picture, which is a 26.4-degree vertical view of the 4:3 picture; Virginia (99 units tall) then
fills a fifth of the picture's height, as she does in the longplay. The field takes this block in place of the made-up
room camera whenever a script has set it, and the camera follows the player with it each frame while they can walk.

The yaw is counted from the room's heading, which the warp that enters the room gives as its last number (in 4096ths of
a turn; -1 keeps the heading). Gob's Hideout's slice 8 is entered with 1024, so its camera looks down the long room from
behind the doorway Virginia comes in by, with the room's 45-degree wall behind the camera; with no heading the near wall
stands between the camera and her. A room entered by different doors is entered with different headings (slice 10 has
-1024, 2048 and 1024).

L1 and R1 turn the walking camera as the console does (0x13CA98 onward): a press queues 512 when nothing is queued, and
each frame the camera turns pi/64 and the queue runs 32 toward empty, so a tap turns it 45 degrees over 16 frames and a
held button keeps it turning. Both together set it back (the console sets the yaw from a heading at 0x663F8A, which the
compass also adds to the camera's yaw).

### Faces and the room's shell

A room model's strips carry a +1/-1 number in their header record that says which side of the strip is its face; every
second triangle of a strip is turned over from the one before. The decoder names each strip triangle so all of a strip
agrees, and marks it one-sided; a run of single triangles names no face and is drawn from both sides. The field keeps
the disc's own order (standing the world up is a half turn about X, which keeps it) and draws only that side. Corner
colours are used as the disc writes them, with no floor: the building's outer shell is coloured black, so seen from the
walking camera's eye outside the room it stands dark around the lit room, as in the longplay.

### The place name

Retail opens a prologue with no banner. After Boot Hill the script loads Gob's Hideout's slice 22 (the house outside,
Gobs carrying crates in, Virginia walking up) and types the place name over it in white, a letter at a time, before the
door scene (slice 7, "Yikes..."). The name is the slice's own picture 17: a 512 by 128 picture the disc stores as 256 by
256 (the right half below the left), "Gob's Hideout" in the console's typewriter face. The made-up banners ("VIRGINIA'S PROLOGUE / Gob's Hideout" and the others) are gone. Command 2048 types it: its
first value is the slice's picture (17 in Gob's Hideout and Jet's ruins, 5 in Clive's den), and the console sets up 32
columns of 16 pixels. Measured off the longplay in console frames: the first column starts 22 frames after the command,
each next one 2.5 frames later, and a column comes up over 20 frames; 202 frames after a column started it goes again,
over 18 frames, so the name wipes off from the left just before the script's fade (the script waits 240 frames after
the command, then fades). The name is 512 wide and stands centred across, its top 110 lines down the 448-line picture.
The New Game contract skips the script's waits; run at the console's pace, slice 22 plays as the longplay does (the
Gobs carry the crates in, the camera pulls back, Virginia walks up, the name types and wipes, the scene fades).
A slice without that picture (Gob's Hideout's rooms call 2048 with 26 and hold fewer pictures) shows nothing.
### Pictures with a tail

Some slice pictures are a power-of-two square with a short run of bytes after it: Gob's Hideout's sky (slice 22,
picture 20, asked for by command 2104) is 256 by 256 followed by 1,696 bytes. A sheet whose length passes a square by
less than a sixteenth of it is read as that square, so the hideout stands under its own cloudy green sky, as in the
longplay. Sheets that make no square and carry more than that (256 by 128 pictures, the Media Vision card) are left
unsized; their real shape is in a texture table the slice loader builds that is not read yet.

### Facing and carrying

The disc's character models face their own +Z once their corners are turned into Godot's axes (x, -y, -z): an actor
walking, the player walking, and an actor told to look at another are turned so their +Z points the way they go. In
Gob's Hideout's slice 22, run at the console's pace, Virginia shows her back walking up to the house and the Gobs show
their sacks going in, as in the longplay.

Command 2077 hangs one actor on another: its values are the child, the parent and a slot. The console keeps the slot
as the parent model's joint number when it is 0 or more (a negative slot names one of the model's own attach points),
and the child is drawn by that joint as the parent is posed. The posed character frames keep their joints, and the
child takes the joint's place and turn each frame: Gob's Hideout's Gobs carry the chest and the crystal (actors 402 and
403 on joint 61) instead of leaving them on the ground. The Gobs still play their walk where retail plays a carrying
pose, so what they carry sits lower than in the longplay.

### Pool models and clips

A slice's pool (block 16) numbers its models by their skeletons, the same count `ActorModel` uses: a script actor's
slot s is pool model `SharedPoolModels + s`, whether the model is rigged or rigid, and block 0's texture record for it
is `2 +` that number. Some pool models carry no rigid mesh (Gob's Hideout's Gob, pool model 8), so a model's place in
the list of drawable models is not its number: the earlier `9 + slot` rule picked the crystal for slice 22's actor 403
and a train part for the boxcar in slice 910. Now both Gobs carry crates and the standoff stands in the dark boxcar, as
in the longplay.

After a model's mesh its animations follow two sections apart, each with a short section after it, so clip n is
`AnimationSection + 2n`. A path's "play animation" step picks the actor's clip: the second Gob plays clip 1 and holds
its crate up on its back.

### Fades that take colour off

A fade in blend mode 1 subtracts its colour from the picture. Slice 910 opens the boxcar with a mode-1 fade from 255
to 0 beside a mode-2 fade in from black; drawn as added light it left a grey haze over the car and the dialogue, where
the longplay shows the car coming up out of the dark with no flash.

### Moving an actor to a place

Command 2070 moves actor a1 to (a2, a3, a4) in a straight line over a5 frames (at once when a5 is 0). With any of flags
0x7000 in a6 the place is counted from the actor's own, and -1 keeps an axis where it is; flags 0x400 and 0xC0 select
other ways of moving that are not read yet. Slice 910 slides the crate's board (actor 146) 70 along x over 120 frames.

Still to read in slice 910: the light motes that fill the boxcar before "Wow... What are all these lights?" (not
commands 2070 or 2133, nor `subsys`), and the lighting commands 2027-2033 and 2145. Command 2133 -- an actor
drifting about a point, with random headings from an eight-way table -- is now read from the retail disassembly and
implemented (see "Retail `SCUS_972.03` hook `2133`" below).

### The lighting commands (read, not drawn yet)

Commands 2027 and 2028 are tweens: the first three values are where they start (-1 for "where it is now"), the next
three where they end, and the seventh how many frames they take (at least one).

- 2027 moves the float vector at 0x668FE0; a model's lighting setup (around 0x144650) takes it as the light's
  direction. Slice 910 turns it from (-100, 0, 50) to (-20, 0, 100) to (0, 0, 100).
- 2028 moves the three integers at 0x6690D0; the frame's drawing (around 0x140FC0) reads them and, when any is not
  zero, draws a whole-screen colour with them, so it is a screen tint rather than a light. Slice 910 uses 16,16,64 and
  5,5,32, then 0,0,0 to 32,32,64 and back.
- 2030 and 2031 write a character's light colour, each channel in 4096ths, into its 880-byte record (2030 names party
  member 0-3, 2031 a script actor; -1 keeps a channel). 2048 is the plain colour, so the actor is drawn with its colour
  scaled by value / 2048: the boxcar's star props sit at 512 and 1024, and Virginia's light pulses 1024, 1536, 2048 as
  the motes pass. 2032 and 2033 write a second colour beside it in the same two ways, and 2029 sets the default; how
  the console mixes the two is not read yet, so only the first is drawn. 2145 hands its values to another system.

2029's level scales every character's own light too, 2048 being plain (the field's models take it as before). The
Character Selection sets the level to 1024, the chosen Drifter to 4096 and the others to 1024: the chosen one is drawn
as built and the rest at a quarter, so only she or he stands out of the dark, as in the longplay. A character whose
frames swap (a script NPC's clip) gets its light put back on each new frame.

The field's own sun and ambient light (`ApplyStageVisuals`) are not from the disc and should give way to these.

### The field's marks

SYS block 2, a 512-wide 4-bit sheet whose values are coverage (15 solid), holds the field's marks at its left edge: the
hand-drawn "!" shown over the player when an enemy is near (17 by 47 from 3, 65) and a down-pointing triangle (22 by 21
from 0, 120). The Character Selection hangs the triangle over the chosen Drifter's head at half its width, 11 by 21 of
the 640 by 448 picture whatever the distance, in the longplay's green (134, 182, 146). The "!" stands over the player in
the encounter's colour: the green the same, the white the longplay's (150, 150, 121) under Gob's Hideout's tutorial; the
red has not been seen in the longplay yet and keeps the earlier colour. Which of block 0's palettes the console draws
them with is not read yet, so the colours are the longplay's.

### The field's counters

Walking a stage, retail shows GELLA and TIME at the lower left of the picture and hides them under messages, menus and
scenes. Both are the disc's own: SYS block 1 holds the words GELLA (56 by 18 from 456, 80) and TIME (46 by 18 from 344,
80) and large digits 0 to 9 (18 by 24 cells from 0, 56). They are drawn in the grey ramp of palette block 12: block 0's
palettes are 256-colour tables whose rows of eight are stored 0, 2, 1, 3, so a block of 32 entries gives two 16-colour
palettes (rows 0 and 2, and rows 1 and 3). The longplay at Gob's Hideout places GELLA at (10, 398) of the 640 by 448
picture with the amount ending at 162, and TIME at (10, 419) with hours, minutes and seconds from 63; the digits are
drawn 13 by 17, 13 apart. TOOLS: (62 by 18 from 280, 80) sits at (533, 15); the tool icon after it is not
yet found on the disc. The made-up encounter banner is gone: retail shows only the "!" over the player.

The ECN gauge at the upper left is not a picture on the disc: retail draws it, so it is drawn here as the longplay
shows it at Gob's Hideout. A blue C band (outer edge a circle at (60.2, 61.1) radius 56, inner edge one at (55.2, 62.8)
radius 31.4) runs from 268 degrees round the left to 36 degrees, measured about the level disc at (59.8, 61.1). Inside it
a cyan-rimmed track between circles at (58.1, 65.7) radius 40.5 and (59.1, 59.2) radius 52.1 runs from 257 to 45 degrees
and fills from the bottom by ECN out of 10, red (200, 32, 10) shading to orange (192, 110, 0). The orange disc, radius
23, carries the Migrant level in the sheet's large digits at their own 18 by 24; below, a blue box holds the sheet's
ECN word at half size and the count, a slash and 10 in the counters' 13 by 17 digits.

### The battle's status window

The longplay's first battle (Gob's Hideout, 903 s) shows a tan striped window across the whole picture from y 357 to
the bottom, edged and banded along the top as the dialogue window is. Each party member has a column: the name centred
at y 373 in the 16-pixel face, HP and FP in green (3, 63, 0) at y 393 and 413 in the bold face, the numbers
in dark ink (42, 23, 0) ending at 384, and FP's gauge, a blue bar for the share of 100 FP over four dark
red force segments. The battle draws it in place of its earlier, made-up party panel.

**Where each member's column sits** was measured off the footage: the one member battle (WA3 part 1, t=1310 s) shows
the single HP tag at game x **225**, and the four member battle (t=8495 s) shows the tags at **-15, 145, 305 and 465**
-- a pitch of 160 = 640/4, with the first member's tag clipped off the screen's left edge. So the tag of member i sits
at `225 - width*(n-1)/2 + width*i`, each member's window starts thirty pixels left of its column (the four windows at
-25, 130, 290 and 450), and the window is 152 wide with an eight pixel gap. The battle status window had centred the
columns instead, which put the first member's name off the screen and every column some twenty-five pixels too far
right.
The action's name has its own window of the same make at the top, from (161, 8), 318 by 38, the name centred in it
("Shoot" at 900 s). The earlier made-up banner, which named the member, the ARM and the result, no longer shows.

A field encounter is fought in the room it came in, as the longplay's first battle is (the hideout room at 897 s, not
a stage of its own). The battle's own sky, floor and rock walls go; its party, enemies and effects stand in the field's
world where the player was, at ten times the battle's scale (a Drifter is 8 units tall in battle, 80 on the field),
turned so that its camera looks from the room's middle. The room's faces are sorted and culled for the field's own
camera, so that camera draws the battle, set each time the battle aims its own, and kept inside the room's walls; the
player and the script's actors stand aside until the battle ends. Retail's own battle cameras (STG/BTLKAR.BIN) and its
formation spacing are not yet used, so enemies can stand in a narrow room's walls.
Choosing a target opens the Target window at the right (899.8 s): from x 465 to 631, a dark tab named "Target" from
y 300 whose right edge slants down to 562 at y 326, a tan body from 327 to 388 listing the living enemies 18 apart
from y 338, the chosen one in a lighter box, and a dark shadow under it. The ammo tab rides the status window's top
left, x 0 to 144 from y 333, with the ARM's loaded and full counts ("5/ 5") in light bold digits. It stands only with the Target window: the longplay shows no tab under the command cross
(898.5 s) or through the actions. Virginia's ARM holds five shots.
From an action's second hit the count shows at the top right (902 s): the sheet's large digits stretched to 18 by 40,
the last from x 551 at y 8.5, and HITS! in the bold face, a letter every 12 pixels from 576 at y 32, white on a dark
rim. It closes with the action's name.

An encounter opens by shattering the field's last picture (896 to 898 s): it breaks into small triangular shards
that come away from the outside in, the player's surroundings last (over 0.75 s), and tumble down over the battle,
darkening as they turn edge-on, until about 1.8 s after the encounter began.

The battle's command cross (899 s) is five boxes in a plus above the chosen Drifter, gold-rimmed, each with a picture:
an explosion (the middle), a megaphone, a pad, a card and a ring of arrows. These pictures were not found on the disc:
not in `SYS/SYS.BIN` (blocks 1 and 2 are the 4-bit UI sheets, 3 to 6 rain, 7 to 11 the Drifters' and ARMs' 8-bit
textures), `SYS/J00.BIN`, the battle overlays and battle-field programs (`BTLOVR.BIN`, `BTLDMEP.BIN`, code and small
data only), the battle stages (`BTLDMED.BIN`, `BTLODT.BIN`: 8-bit textures behind a 16-byte header of width, height
and depth and a 256-colour palette), the mounts (`BTLANM.BIN`), or the executable, which holds no palette.

A hit's number is drawn on the struck enemy in the damage digits (block 1, 16 by 16 a cell from 240, 128), a white
figure on a black rim, as the longplay's "21" (902 s). No palette block gives these cells a clear ground with a black
rim and a white figure, so they are drawn in the indices' own order: 1 to 3 black, rising to white from 11, 15 clear.

A won battle ends in the Results window over a black picture, in two pages (946.5 and 947.5 s), each turned by the
button. Page one: a dark tab named Results (x 65 to 167 from y 16), the EXP and Gella won (65 to 277, y 44 to 108),
each Drifter's EXP BONUS RATE (y 113 to 241), the Items won with their counts (283 to 515, y 44 to 241), and a bar
(y 247 to 285) with the button and NEXT PAGE. Page two: a panel for each of four Drifters (65 to 318 and 322 to 575,
y 44 to 213 and 217 to 387) with LV and the name, HP, VIT and its orange gauge, the EXP won and held, NXT and
CONDITION GREEN!, and a bar (y 390 to 431) with the Gella won and held, the button and EXIT. Retail also lays each
Drifter's faded portrait behind their panel, and draws the items' icons and the button as pictures; those are not yet drawn. On page two HP climbs and VIT
drains together, about four HP a second, as VIT pays for the HP the battle took (947 to 948 s: 23/31 at VIT 92 to
31/31 at VIT 65).

## Encounters

What starts a field encounter is not yet read from the executable; ours comes after 120 units of the player's own
walking. Two leads, neither of them the countdown. The hooks' handlers (the table at file offset 0x1ee090, eight bytes
an entry from hook 2029) take their arguments from the script's registers V1 to V4 at 0x66B274 to 0x66B280: 2029 and
2032 divide V1 to V3 by 4096. Hook 2043 only copies the halfword at 0x664896 into V1, so it reads a value for the
script and arms nothing. The field's per-frame routine at 0x145990 counts the word at 0x66B274 (V1) down while bit 31 of
$gp-0x7424 is set, and at zero, with the halfword at 0x5b9e60 equal to 1 and bit 23 clear, calls 0x1a0fe0 and sets
bit 23; which script waits on that count is not yet known.

## Hook 2048: a texture upload

Each of Gob's Hideout's rooms calls hook 2048 with 26 on entering. Its handler (0x1a8c50) makes a running object
holding V1; the object's per-frame half (0x1a8d70) builds a GS packet that sets BITBLTBUF, TRXPOS, TRXREG and TRXDIR
(0x50-0x53) and sends image data: a transfer into video memory, that is, a texture replaced every frame (an animated
texture), with the destination read from a table in memory by V1. The data's address comes through the lookup at
0x1651f0: numbers from 900 index the table at 0xa00000 (the loaded map slice), lower ones the table at 0x1d00000.
It draws nothing over the screen, so it is not why the rooms are darker in the longplay than ours.

## Enemy action names

A monster's stats block (sub-block 7 of its BTLMON.BIN entry) lists its actions after the stats, as records 0x74 bytes
apart from +0x184; each opens with the action's number in the executable's skill-name table, and a zero ends them.
Gob (98) lists 209 "Reckless", 214 "No, you go!", 248 "Gob Army" and 529 "Reckless"; Hobgob (102) lists "Battle Axe",
"Tackle", "Grin and Bear It" and "Regaining balance." When an enemy attacks, the action window shows the first action
the monster lists, which is the "Reckless" the longplay shows for Gob's attack. Which action retail picks on a turn,
and the meaning of the rest of each record, is not yet read.

## Experience

The executable keeps the total experience each level from 2 to 100 takes, as 99 words at 0x4dbb34: 7, 26, 63, 124,
215, 342, 511, 728, 999 (level + 1, cubed, less one, up to level 10), then faster, ending at 9,999,999. A member's
EXP is the running total, not the amount since the last level: the longplay's Results show Virginia at level 1 with
EXP 4 and NXT 3 after the two Gobs' 2 EXP (1 each) on top of an earlier 2. Battle adds the reward to the total, caps it at the table's last entry
and raises the level while the total reaches the next entry; NXT is the next entry less the total.

## Battle rewards

The longplay's first fight is two Gobs (Target window at 899.8 s), and its Results (946.5 s) show EXP 2 and Gella 4.
A Gob's stats block holds 2 at +0x04 and 1 at +0x08, so +0x04 is the Gella a monster pays and +0x08 its EXP (the
other way round from what we first read). The reward is the plain sum over the enemies.

## Gob's Hideout's colour (open)

Room 9 in the longplay (671 s) is dark and warm: the middle of the picture averages 14, 12, 3 against our 40, 32, 21,
and the walls above the bookcases are black. What has been ruled out:

- no lighting hook runs in the hideout's rooms: slices 9 to 12 call 2021, 2043 and 2048 (the place name) and none of
  2029 to 2032;
- the corner colours are neutral and dim (room 9's two room models average 26, 29, 28 and 24, 27, 26 of 128), and
  every corner's alpha is 128, so nothing is blended away;
- the wall shell (the second room model, blk[11]+blk[13]) decodes as plaster over wood panelling, and drawn with its
  corner colours its walls come out about 17, 21, 19, already near black; hiding it leaves a picture close to the
  longplay's;
- the actor definitions (32 bytes each) carry a model slot and flags, no colour; the slice's number block holds only
  the room's bounds;
- there is no exposure or colour adjustment on our side.

Where retail's warm cast (red and green kept, blue nearly gone) comes from is not yet found.

## The battle's System window

The longplay opens a System window on Virginia's turn (915 to 939 s) with the command cross and the ammo tab gone: a
tan window from (81, 48) to (557, 300) under a "System" tab at its top right, nine rows 25 apart from y 70 (Load,
greyed in battle; Controller Normal/Customize; Sound Stereo/Mono; Compass ON/OFF; Battle Speed Normal/Turbo; Battle
Command Neutral/Fixed; Cursor Return/Memory; Screen Normal/Customize; Screen Saver ON/OFF). Each choice has a box, green
when taken and grey when not, the left ones at x 287 and the right at x 430; the cursor's row is ringed. Ours opens
on Select during a turn, moves with up and down, takes a choice with left, right or circle, and closes on cross or
Select; the choices are kept in the campaign state and the save (version 17). Battle Speed's Normal and Turbo are our
speeds 2 and 3. The rows' and tab's icons are not yet found on the disc, and the longplay does not show which button
opens the window.

## Where the interface icons are

The icons no picture file holds (the System window's row icons, the diamond, ring and triangle marks, framed square
icons that look like the item and command icons) are in the executable itself, between file offsets 0x1d0000 and
0x210000, beside the ECN gauge's art. Read as plain rows they come out only partly: as 8-bit rows 24 bytes wide, the run
from 0x20d000 shows the diamond, ring, shield, triangles, the compass, the cross of Battle Command and the "Z" of the
Screen Saver, each cut and repeated, and no plain width (16 to 48, 4 or 8 bits) gives them whole. The area is most
likely sent to video memory as one block in one pixel format and drawn from in another, so the icons are reached
through the console's video-memory layout, which is not yet modelled. SYS.BIN's blocks 1 and 2 hold the HUD words,
digits and frame pieces but no icons; its blocks 7 to 11 are character and weapon textures. BTLOVR.BIN holds 192 small
code overlays named batlo###.bin (loaded at 0x1980000), and BTLDMEP.BIN 77 named batld*.bin; they are likely the
monsters' battle routines, which would decide the action an enemy takes.

## The interface's icons

The icons are 24 by 20 pixels, eight bits a pixel, kept one after another in the executable from 0x30B690 (file
offset 0x20D790), 480 bytes each; the draw at 0x126840 passes 24, 20 and 0x30B690 + 480 times the icon to the upload
at 0x11ddd0, which sends them to video memory as PSMT8 with the palette at 0x2318, filled from SYS.BIN block 0's bytes
0x4400 on (256-colour palette 17, CSM1 order). Against the longplay's System window that palette fits far better than
any other (mean difference 59 against 120 for the next). The sheet runs to about 245 icons:

- 0 the blue diamond before an action's name (the "Shoot" banner at 912 s has it at (284, 19) with the word from 307);
- 5 to 13 the System window's rows (Controller, Sound, Compass, Battle Speed, Battle Command, Cursor, Screen, Screen
  Saver, Load), drawn at (96, 60 + 25 row), the controller's also on the tab at (430, 27);
- 14 and 15 the System window's grey and green choice boxes, at x 284 and 428;
- 64 + n item n's icon (the draw computes 0x40 + the item; 0x100, no item, is icon 63): Heal Berry (0) at (296, 88) on
  the Results page; the Results list reads "Nothing" when no item drops.

## Monster drops

A monster's stats block holds items with their chances in percent: +0x0C with +0x0E, and +0x10 and +0x12 with +0x14
and +0x16. The first is the drop and the second the steal; 0xFFFF is no item. Gob holds Heal Berry at 7, Heal Berry at
30 and Potion Berry at 15, and the longplay's Gobs leave a Heal Berry. (We had read the 7, a chance, as the item, which
made Gob drop a Pinwheel.) Which pair retail uses for dropping and which for stealing is not yet read.

## The command cross

The battle's command icons are 32 by 32, eight bits a pixel, from 0x301690 in the executable, 1024 bytes each (the
draw at 0x12257c adds the icon times 0x400), forty of them, in SYS.BIN block 0's palette 16 (bytes from 0x4000; it fits
the longplay's cross at 59 against 108 for the next). The longplay's turn opens on a first cross (898.6 s): the burst
(14, Fight) in the middle at (304, 166), the horn (13) to the left, the controller (15) to the right, and 12 above and
16 below dimmed to about 0.3. The cursor's cell swells about a quarter larger. Taking Fight opens Fight's own cross
(899.6 s): the gun (19) in the middle, the bag (17) above, the green figure (20) to the left, the star (18) dimmed to
the right and the shield (21) below. Ours reads them as Fight, Escape and the System window on the first cross, and
Shoot (or Reload), Item, Force and Defend on Fight's; what the dimmed cells offer when they are lit is not yet known.

## The tool after TOOLS

The executable names the twelve tools in a table at 0x2D6478: Tindercrest, Galecrest, Changecrest, Boomerang, Radar,
Radical Sneakers, Bomb, Mighty Gloves, Grappling Hook, Freezer Doll, Steady Doll, Kramer Dolls (a message escape of
type 7 reads it through 0x66B270). The first twelve command icons are the same tools in the same order, so a tool's
icon is its number.

The field's drawer is at 0x262780: TOOLS at x 532 (0x214), then the icon at (600, 8) (0x258), 32 by 32. It takes the
lead (the word at 0x6648B0) and their record at 0x664A30 plus 0xB0 a member: three tool slots as halfwords from +6 and
the active slot at +0xC. An empty slot is negative and draws nothing, and the opening shows TOOLS with nothing after it
(671 s). A script hands a tool over through expression tag 0x2A. The evaluator's readers are at 0x2B4EE0 and its writers
at 0x2B4F90, one per tag. 0x2A's reader (0x172300) returns 0. Its writer (0x172310) reads one operand it does not use and
stores the assigned tool number n in member n/3's slot n%3, so 0–2 are Virginia's, 3–5 Jet's, 6–8 Clive's and 9–11
Gallows'. The longplay's Tindercrest appears after TOOLS in the mansion's first rooms (about 700 s), with the hint that
it lights candles. The world keeps the twelve slots, saved since save version 18.

The Results window's button is a round dark button with a light ⊗ (946.6 s). It matches none of the small or large
icons and none of the font's glyphs; its picture is still to be found.

## Gob's Hideout's doors

The hideout's room changes are script warps (opcode 0x10, image 14), each giving the slice, where Virginia stands and
the room's heading: slice 9 from (245, -70, 105) at 2048; slice 10 from (315, -70, 315) at 1024, (105, -140, 805) at
-1024 and (210, -70, 105) at 2048; slice 12 from (525, -70, 1435), (245, -70, 210) and (105, -69, 525); slice 13 from
(875, -70, 490), (560, -70, 805) and (560, -70, 105); slice 14 from (175, -70, 105). The place is in the disc's axes and
the field stands it up as the script's placements do (x, -y, -z); before, a warp put the player at the raw numbers,
outside the room. The warp's last number turns her as well: 2048 at the door into room 9 is half a turn, and the
longplay shows her from behind, looking north into the library (671 s). The longplay's order after room 9 (the library, where the Tindercrest is handed over about 710 s) is
a dark room with two torches (760 s), the room with holes in its floor (810 to 830 s), the corridor of slice 12 (852 s)
and the railed room of slice 13 (858 s).

The rooms' surfaces lose nearly all their blue in the longplay while Virginia keeps hers: room 9's carpet averages 37,
23, 1 against our 46, 27, 14, the table 74, 48, 3 against our 83, 62, 40, and her dress 73, 39, 84 against 93, 53, 77.
Every material of the hideout's rooms has flag 0. Its texture word carries more than the texture number we read (its
low byte): bits 29 and 30 hold 0, 1 or 2, and bit 20 is set. They do not choose a palette: every slice has exactly as many
palettes as textures (room 9's neighbours: slice 10 has 21 of each, 12 has 13, 13 has 21, 14 has 22), so the pairing
of texture k with palette k stands. The warm cast is still to be found; the leads left are the d01 module's own code,
which runs every frame, and the console's lighting setup around 0x144650, should it colour the rooms' corners.

## What starts a room's events

Each room lists its event points in slice block 2: 32-byte records of (event entry, x, y, z, 0, heading, ...) after an
empty first record. The point's box is block 3's 16-byte record of the same number: an offset from the place, then the
half sizes in x and z and the height (negative, upward). Gob's Hideout's doors are 70 by 70 by 70; room 9's bookshelves
are 104 by 10. The image's 32-byte definitions (Header[1]) are numbered the same way, and definition n names entry n at
+0xc.

The executable starts an entry through 0x1774a0(entry, kind); the table of entries is the word at 0x664070. The field's
contact test (0x1f0a00) treats the player as a box 30 to each side and 100 tall about where they stand. It overlaps
that box with each object's box and keeps the nearest, as a one-based number at 0x668dd0. The point checker (0x177da0)
then decides by the definition:

- +0x14 bit 0 starts the entry on contact, and not again while the player stays on the same entry. The doors (+0x14 =
  1) are these.
- Otherwise the entry starts on the button (bit 0x800000 of the pad word at $gp-0x7480). A point whose +0x12 has bit
  0 or 0x2000 starts at once, and the rest must pass a facing test (0x177bc0) first. That test is not read yet, so ours
  starts any such point on the button.

A door's script calls 0x79F3C8 (a fade), sets game value 0x1000 + n to 1 and warps. Ours now does the same: walking onto
room 8's door 4 takes the field to room 9, and circle at a bookshelf starts its event. Circle no longer cycles through
the stage's events.


## After a door, and a notice's text

A door's script fades to black (blend mode 2, step 16) and warps. The longplay's door from the room with holes into
the corridor (855.8 s) holds black while the room loads, then clears in about five of the video's 30 pictures a second.
So a warp now brings the room up out of black over 8 frames, unless the new room's own script starts a fade first.

The executable's text routine (0x11b190) turns ASCII into the font's Shift-JIS codes. Its table differs from a plain
reading in one place: a bare `(` and `)` become 0x8177 and 0x8178, the white corner brackets `『』` that set off a
title. Only an escaped `\(` or `\)` gives a parenthesis (0x8169, 0x816a); the disc's text holds 833 and 980 of those.
A notice's leading `*` is drawn (0x8196), as the longplay shows `*『To Those Who Come and Go』 catches your eye.`;
only a speaker's `@` is taken off, because the field draws that corner quote itself.

A notice window (mode 3, wide) sets its lines 12 and 14 in from its corner. The library's notice opens at (24, 32), and
the longplay's first letter's ink starts at (38, 46) in the picture; ours now matches it. The band behind the notice is
the room's own light, darker by 10% at most, so nothing is drawn behind the lines.

A notice's later lines hang 19 pixels in from its first, and its lines are 26 apart. The longplay sets the library's three
lines at 49, 75 and 100, with the second and third starting at 56 against the star's 38.

## Questions

A text asks a question with the code `<13>N`. N answers are listed in the text itself (`1. Sleep.` and `2. Stay
awake.`, then `<13>2`), and `<13>9` asks Yes or No; the disc's text holds it 216 times. The script reads the answer
from its accumulator, the first answer as 0. The library's bookshelf closes the window and goes on with
`jz accumulator == 0` to its book, so Yes reads it. The words are the executable's own (words 89 and 90 of the table at
0x2e408c).

The longplay's Yes/No (674 s) comes up once the text is all shown. It is an olive band from (44, 190) to (132, 258),
brightest under the words at (53, 53, 24) over the black room and fading out to both sides. The words are in the
16-pixel face: Yes's ink runs from (75, 205) to (103, 217), and No's starts 21 below. The chosen word sits in a
bevelled box from (70, 202), 36 by 20, light on the top and left and dark on the bottom and right. Ours now lays it
out the same way, and the invented choice window it replaces is gone.

Still open: how a listed question (`<13>2` and the like) marks its answer on screen, and the book's lines in the
parchment window (style 66 at 24, 368).

## The walking camera and the walls in front of it

Retail's camera in room 9 doesn't turn. It looks north from behind Virginia all the way from the door (671 s) to the
bookshelves (673 s) and follows her. A warp's last number faces the player (2048 has Virginia facing north into room 9);
it doesn't turn the camera, which keeps the room's hook (d01 hook 2021: pitch 512, yaw 0, distance 1024, focal 1024).

A room's static models come in two slots. Slot 0 (blocks 10/12) is the floor and the furniture. Slot 1 (blocks 11/13)
is the room's walls, its corner posts and a few fixtures, one draw section each. In room 9, sections 0, 5, 3 and 7 are
the south, north, west and east walls, and 1, 2, 4 and 6 are the corners. In room 8, 5, 4, 6 and 7 are the walls, 0 to
3 the corners, and 8 to 11 the candle stands. Retail doesn't draw the slot-1 pieces on the camera's side of the room: in
room 8 (637.9 s) the floor is seen right up to the south edge, where a full-height wall stands between the camera and
Virginia, and in room 9 (671.3 s) the south wall is gone.

The field draws each slot-1 section as its own piece and, every frame, leaves out a piece whose outward direction from
the middle of the room (in x and z) points toward the camera by more than 0.38 of its length. A piece is subject to this
when it stands at least 0.6 of the walls' height or is 100 or more across. A small fixture stays, such as a candle stand
26 across. Boot Hill saloon's front doorway (section 10, 175 across, 140 of the walls' 262) is wide, so it goes with the
south wall.

Since a wall between the camera and the player is no longer drawn, a place by such a wall is a good place to stand. The
field used to move the player away from one to the room's guessed spawn. It no longer does, and a warp's place now
applies even when the script goes on running in the new room.

A stage entered straight into the room its scripts warp to (the prologue's start from the Character Selection) starts
where that warp stands the player, turned as its last number says. d01's warp (8, 735, -69, 175, 1024) puts Virginia by
room 8's east door, looking west, as the longplay's first field picture shows (637.9 s). That door's own point (3, at
805, -70, 170) is a step to her right.

## A window's frame, the corner quote and the arrow

A mode-3 window (opcode 0x03) gives a style, a place and a size. The style's low two bits are its frame:
- 0 is the parchment window. d01's book pages open style 0x80 at (24, 288), 592 by 136 (the subroutine at 0x79D298), and
  the longplay draws them in the parchment window with no speaker tab (676 s).
- 2 is bare lines. The book's prompt opens style 0x12 at (24, 32) (0x79D289), and the opening's announcement opens 0x22.
- 3 is the black caption box ("Two weeks before the fateful encounter...").

Across the disc's scripts style 0x02 is the most common (1,737 opens, at 24, 288), then 0x01, 0x22, 0x03, 0x12 and 0x80.

A page that opens with `@` is set under the opening corner quote 「 (the font's `@`, code 0x8175), with its later lines
set in. That holds with a speaker (`<1C>Hobgob Boss<11>@Gob-gob!`) or without one (the book's `@Just like birds of
passage,`). Narration ("Her life and the village...") has no `@` and no quote. The interpreter keeps the `@` for the
field to draw. Each `@` starts a page. The button turns to the next page in the same window before the script goes on:
the longplay's book turns from "Just like birds of passage," to "It is a trackless path they wander.".

Once a page is all shown and waits for the button, the window's foot carries a green down-pointing arrow. It is block 2's
mark at (0, 120), the one the Character Selection hangs over the chosen Drifter, drawn 22 by 16 from (309, 420) in
(94, 136, 41) (the video's 82, 119, 36 over its 0.87 level). It blinks: the longplay shows it for about 10 of every 25
pictures, 20 of every 50 frames.

d01's room 9 has two books. "(Birds of Passage)" reads "As its verdure recedes...", and "(To Those Who Come and Go)"
reads "Just like birds of passage..." (the one the longplay's player opened).

## The rooms' colour (open)

Retail's d01 rooms are warm: dark away from the candles and yellow near them, with almost no blue (room 8 at 637.9 s,
room 9 at 671 s). Ours show the rooms' baked corner colours over their textures, and those are dark and bluish: room 8's
walls average (12, 17, 21) to (23, 25, 24) of 128, and its stone textures are neutral grey (palettes 0, 1, 5 and 6).
Against the longplay, ours needs about (1, 1, 0.45) in room 8 and (0.9, 0.95, 0.2) in room 9 to match.

The video's own colour is sound. The HUD's blue box and white words come out at the video's 0.87 level with their hue
kept, and outdoors (Gob's Hideout from outside, 550 s) retail and ours have the same balance. The cast is the rooms'
own:
- d01's scripts set no scene tint (opcode 0x16 runs only in d50).
- No room 8 material is additive, so nothing is drawn as a pool of light.
- Reading the corner colours as blue, green, red turns the candle light blue, so they are red, green, blue.

Block 1 of each slice holds two colour triples after the camera's numbers:
- towns and the world map: 4096 (as built)
- d01's rooms: (80, 90, 90), and (100, 100, 100) in room 7
- d02: (70, 100, 110)
- d04: (100, 90, 70)

The code at 0x1C4AAC reads a record laid out like it (+0x0E to +0x12 as a vector, +0x14 to +0x18 scaled by a constant
over 2048), but that record belongs to an actor. The corners go to the vector unit as four floats each (colour, place,
texture), so the room's light is most likely applied there. Reading that program is the next step. Retail's casts differ
by place: Jet's dungeon is green-yellow and the shrine at 61 to 73 minutes is deep blue.

## A slice's own walking camera, and the end of a script's shot

Block 1 of every slice holds, in halfwords 4 to 6, the walking camera the field keeps until a script's hook 2021 changes
it: the pitch in 4096ths of a turn, the eye's distance from what it follows and the focal length in pixels. 744 slices
hold (512, 1024, 1024), 45 degrees up and 1024 away, d01's rooms among them; 100 hold (250, 1320, 1024); Boot Hill's
saloon and Baskar's houses hold (267, 760, 1024). `Wild3Map.FieldCamera` reads it, and the stage seeds its camera from
it on every load, yaw back to the default. Before this, one room's camera carried into the next one.

A script's camera track (hook 2082's keyframes) lets go when its cutscene finishes. Room 7's last shot, the door and
"It's time to fly.", used to stay on screen because the track kept writing it every frame. Now the field's camera takes
over above Virginia at the north door, as the longplay cuts at 577 s.

## Materials that add

Bit 1 of a material's flags word (the first word of its 16-byte entry) adds the material to what lies behind it. 0x02
and 0x0A both carry it. Baskar's house in slice 162 has two such materials:

- the light through its west door: slot 1 section 7, texture 26, a streaked ramp from black to white under grey 32
  corners;
- a black 70-square at the origin, which adds nothing.

These parts are drawn with the add blend and no depth write. Before, a material with flag 0x02 was drawn opaque and
stood as a dark box in front of the room; parts with 0x0A were left out altogether. Added light never counts as a wall
the camera hides, and does not count toward a room's bounds.

## Captions that turn their own pages

In a text, `<10>` clears the window for the next page once the current page's `<19>NN` holds have run, and `<17>`
starts a centred line. Baskar's narration reads:

```
<03>0 Maxwell, age eighteen.<11><19>60…<10><17>Her life and the village…<11><17>always been graced with peace and tranquility.<19>60×5<10><17>That all changed…
```

The decoder writes a form feed for each such `<10>` and hands the stage the frames of each page's holds
(`WildArmsMessage.PageHolds`). The stage holds each page for its own time, 260 frames for the first and 300 for each one
after, and a page without holds waits for the button. Before `@` (with only digit tags between them, as in room 7's
`@Yikes...<12><10><1F>00001@Rusty hinges`), the quote opens the page itself and `<10>` adds nothing.

Measured from the New Game confirm (2:50 in the longplay), the New Game timeline (`--timeline=<dir>`) now keeps to
retail within 2 to 4 seconds up to the Character Selection (retail +239 s, ours 237.5 s). Gob's Hideout's exterior
keeps the same beats (hideout, Virginia, the place name, black, room 7) over 19 s against retail's 22. The timeline
leaves timed pages to their own clock, since the player in the longplay does too.

## A room's own objects

Each point of block 2 names a definition in the stage image's actor table. Where that definition is a pool model (bit 15
of its flags without bit 14), the room stands the slice's pool model `SharedPoolModels + slot` at the point, turned by
its heading in 4096ths of a turn, before any of its scripts run. This happens on a stage's first script and on a script
warp within the stage. Room 7's points:

| Entry | Slot | Point | Object |
|---|---|---|---|
| 53 | 0 | (55, -87, 140), heading 1024 | west door |
| 51 and 57 | 1 | (442, -82, 90) | candle stand |
| 52 | 2 | (430, -70, 90) | plank |
| 54 | 3 | (350, -70, 565) | north door's leaf, on its hinge |
| 424 | 4 | (315, -70, 595), heading 2048 | doorway behind it |

The north door now stands closed in dark green, as the longplay shows it.

Both items once open here came from the lens a script's shot left on the camera (see "The field's lens after a
script's shot"):

- the walking camera now frames the room as the longplay does;
- walked south (the contract's 03e_room7_south.png), Virginia shows the southern corner posts, the bench, the barrel
  and the box, as at 584 s. They had stood outside the too-wide picture's reach, not been missing.

## Around a room

A walled room (one with a static room's bounds) clears to black around itself, as the longplay's rooms of Gob's Hideout
do (580 s, 671 s). Before, the procedural sky showed through as brown (19, 13, 15). The sky still gives the room its
ambient light, and a script's own sky picture still replaces the background.

## Questions with listed answers

A text ending in `<13>N` with N from 2 to 8 lists its answers itself, one to a line, on the message's last page, in the
speaker's own window and without the corner quote. Gallows's "1. I can't tell you. It's a secret." and "2. I wanna run
away and be free." to Ellen are an example. The longplay outlines the chosen answer from (32, 307) to (609, 335), light
along the top and left and dark along the right and bottom, with nothing drawn inside (55:58). Each answer below steps
the outline down one text line. The menu, and the buttons that move it, wait for the last page; on earlier pages the
button turns the page and the arrow blinks. Yes and No (code 9) keep their own olive menu.

Ellen's talk needs Gallows's prologue story, which the contract suite does not build, so the contract puts his list,
read from the disc, through `PresentMessage`, the path every script message takes.

## The window's rim and its lines

The longplay rims the dialogue window in a light line outside its dark edge:

- light from x 24 to 26 and from y 290 to 292, and on the far sides 613 to 615 and 427 to 429;
- dark at x 27 and 28 and from y 294 to 297;
- the stripes start at (29, 299).

The speaker's tab is rimmed the same way along its top (y 266), its left side and its slant, and has a light line under
the name at y 285. The lines are 27 pixels apart, with capitals from 317 to 329 on the first line and 344 to 356 on the
second. Ours had been 28 apart and 6 pixels higher, and now match the longplay row for row.

The tab's name is lettered in the rim's tan: the longplay's letters peak at (148, 130, 89), against our earlier
(231, 216, 180). Its letters also stand 2 pixels further apart than the text's, so "Gallows" spans the longplay's
width.

Inside a tan column, the window's left, right and bottom edges are a dotted line, dark and tan pixel by pixel. The top
keeps its solid dark band, as the longplay draws it (55:58).

## The Drifters' opening strength and the Results rate

The longplay's first battles show each Drifter's opening maximum HP and ARM load:

- Virginia: 31 and "5/ 5" (899.5 s);
- Jet: 71 and "3/ 4" (1865 s);
- Clive: 153 and "1/ 2" (4959 s);
- Gallows: 117 and "3/ 3" (3710 s).

A search of the executable and the battle archives found no table holding these together, so they come from the
longplay until the disc's own source is found.

The Results window rates experience x 1.0 after a battle where Virginia was never hit and reached a Force level (10:16),
and after Gallows's first (1:04:20). There is no bonus for an unhurt party or for a Force, and the hideout's first
battle now pays the longplay's EXP 2 and Gella 4.

Still open: the Gob's Heal Berry. The disc gives item 0 with a rate byte of 7, which we roll as 7 in 100; the longplay's
first battle dropped one, which one sample cannot confirm or refute.

## Battle camera shots (STG/BTLKAR.BIN), what is known

An odd slot of BTLKAR.BIN (432 bytes in the first sets) holds:

- a summary of seven floats and the count 12;
- four words (1.0, 0, 0, 0);
- twelve records of seven floats and a zero word, 32 bytes each, from byte 48.

It is not the 48-byte Eye, Target, FOV and Roll record `DecodeCameraShots` assumes. In the first set's records:

- the first column runs from -11 to -36, the second from 12 to 36 and the third from -40 to -108;
- the last two run from 38 to 55, the seventh always at least the sixth;
- the summary is each column's extreme.

The battle still uses its own orbit rather than these shots, and the longplay's high, wide opening view (10:02) is not
yet matched.

The status window's faded figure behind each Drifter's numbers (10:04, 1:01:52) is not the dialogue bust, nor in
SYS.BIN's picture blocks 1 to 11. It is still to be found, in BTL/BTLOVR.BIN or the executable.

## The field's lens after a script's shot, and the play clock

A script's FOV key belongs to its shot. Room 7's last key (45 degrees across, 34.5 top to bottom) had stayed on the
camera after the cutscene, so the field was drawn 1.4 times too wide. When a cutscene ends, the field now takes back the
slice's own focal length. That focal length is in picture pixels, so the 448-line picture spans 2 atan(224 / focal)
from top to bottom: 24.7 degrees at 1024. Room 7's field now frames the room as the longplay does at 577.5 s, and room
8's floor tiles are the longplay's size (638.5 s).

The play clock runs only while the player has the field, battles included:

- it reads 0:00 as room 7's field opens after the whole opening (577 s);
- 7 s of walking from 13:00 to 13:07 add 7 s;
- the 42 s from 12:04 to 12:46, mostly talk, add only 7 s.

It stops during cutscenes and while a dialogue window is open.

## Room light, what is known

The longplay's rooms carry a strong warm cast that ours lack. The video itself is neutral (the HUD's white lettering
reads 255, 255, 255 in both):

- room 7's floor is (97, 78, 7) in the longplay and (112, 92, 42) in ours, and its plaster (94, 89, 42) against
  (112, 107, 90);
- room 8 is dark away from its candles.

Room corners average 0.3 to 0.44 of the plain colour, slightly warm, and are multiplied as the console does. No stage
hook room 7 or room 8 calls sets a light: hooks 2005, 2021, 2024, 2043, 2048, 2082 and 2112. Block 1's halfwords 9 to
14 hold two colour triplets in hundredths: 100 in room 7, a cool (80, 90, 90) in rooms 8, 9 and 22, and 4096 in t03.
They do not explain the cast.

Neither a single fog blend nor a single multiply fits the samples. Together with the pool of light that follows
Virginia, this points to lights the console adds to the corners while the game runs, from light sources still to be
found in the slice.

## Where random battles come

Block 4 of a slice holds:

- sixteen numbers, apparently its formations: 118 throughout Gob's Hideout, 106 in t03, 126 and 112 in other dungeons;
- at halfword 32, the slice's encounter area;
- at halfwords 33 and 34, two more numbers: 500 and 100 in most slices, 400 and 100 in room 8.

A dungeon's slices share one area: the hideout's rooms 6, d02's 4, d03's 7. The 309 slices of area 1 bring no random
battle: towns, the train, room 7 and the hideout's boss room. Neither do area 0's first slices. The longplay's walk
through room 7 meets nothing (578 to 590 s), and its first fight is room 8's scripted ambush (9:53). Ours had raised
the "!" in every room after 120 units of walking, and now raises it only in an area above 1.

Still open: reading the formations (118) as the battle's monsters, and the step count before a battle (500 may be
it). The formation is still chosen by the old guess.

The white "!" (a cancellable encounter) is drawn at the longplay's (255, 255, 232) (881.5 s). The grey (150, 150,
121) it had been tinted was darker than anything the longplay shows.

## Room 8's Gob ambush and the first battle

The longplay leaves room 7 by its west door (entry 2, at 20, -87, 175; 9:48). The Gobs ambush Virginia on room 8's
stairs (9:50 to 9:58), the first battle follows (10:00 to 10:16), and she says "So this is what it's like to actually
fight..." by room 8's east door afterwards (10:17).

All of it is entry 2's own script. It fades out, sets flag 0x1001 and warps to slice 8 at (735, -69, 175). Then it goes
on in the new room: it calls the slice's arrival routine (0x7A2FEE) and, while flag 233 is clear, it plays the ambush
(0x7A83FA). It sets flag 233, starts formation 18 in arena 6 with mode 0, and runs the after-battle code (0x7A850F).
That code fades the room in from white (subtracting, eight steps) and Virginia speaks. Three things kept this from
running, and each now follows retail:

- A warp within the stage changes the room under the running script and the script goes on. It used to go on only in
  the opening's cutscene stages, and a door's script ended at its warp. The room still comes up out of black by itself
  when the script, going on or not, asks for no fade: room 8's door into room 9 (entry 4) ends with its warp.
- Opcode 0x1C is the scripts' battle. The executable's handler (0x176940) reads a formation, an arena and a mode byte
  and hands all three to its battle setup (0x1E01F0) whatever the mode; mode 255 only skips hook 2043 first. A
  formation of 9998 draws the area's random battle (0x1F6ED0) and an arena of 9998 takes the room's own. The handler
  returns -1 and the script yields there; the field's script stands still while the battle is fought.
- The battle setup's 0x1E0150 reads the formation table at 0x44E350: 4096 records of 26 bytes. From the third byte, six
  halfwords each name a monster in their low ten bits (0 ends the list) and count it in bits 2 to 4 of their high byte.
  Formation 18 is two Gobs (98), 35 one Hobgob Boss (102), 36 one Goldrake (63).

Room 7's south-east corner (entry 51) is a button event: it opens the north door's close-up (9:46) and sets flag 200.
Opcode 0x22 is used only three times on the disc (d13 and d28).

## Random battles' formations

A slice's block 4 is the executable's resource 904. `$gp` is 0x4E7070 (the program's entry sets it), and the word at
gp-32228 is 0x00A00000: the address STGMAP.BIN's stage block loads at, whose header names resources 900 to 911. The
block opens with sixteen words, each the offset of an encounter group in the block (only those inside it are groups).
Then come eight halfwords, the first of them the slice's arena: Gob's Hideout's rooms hold 6, as does the ambush's
battle; room 7 holds 1. Group 0 follows at byte 80. The random battle's picker (0x1F6ED0) builds group 0 through
0x1F6D90: four halfwords summed in turn, four more kept, then five lists each ended by -1. It draws one of the first
list's formations evenly (a random number modulo the list's length). Gob's Hideout's rooms all name formations 175 to
180, which are one, two, two, two, three and three Gobs. What group 0's 95 and 5 and the other four lists decide is
not yet read.

Still open: the ambush's Gobs stand untextured in the cutscene; and the battle stands where Virginia stood, by the
stairs, where the longplay's first battle stands on arena 6's open floor.

## Hook 2005: the field's display

Routine 0x79F4DA stores its argument and calls hook 2005. Gob's Hideout's ambush calls it with 1 as it begins and
with 0 before its battle. The longplay shows no Gella, time or ECN counters over the ambush (9:50 to 9:58), but keeps
them over the north door's close-up (entry 51, 9:46), which never calls the hook. The field's counters and compass
now hide while the last call said 1. A newly loaded stage starts with them on; a script that goes on in a new room
keeps its setting.

## How a random battle opens

Group 0 of a slice's block 4 starts with four weights; the list builder (0x1F6D90) keeps their running sums at
0x5766A0 to 0x5766A6. The encounter code (0x1F7560) draws a number below the total. It gives code 0 under the first
weight, code 2 under the second, code 1 under the third and code 2 past it. (Under the second it gives code 3 instead
when a check through 0x18D1C0 and 0x1F7030 passes; that check is not yet named.) A code 2 becomes code 1 with 25 chances in 100 for each count of item or skill 55.
Because of that, code 1 is read as the party striking first and code 2 as the enemy doing so. Gob's Hideout's rooms
weigh 95, 0, 5, 0. The field now rolls this for every random battle. Item 55 and code 3 are still left out.

## A battle's arena number: the battle map

Opcode 0x1C passes its arena number (6 for the ambush) to 0x1E01F0, which keeps it at 0x576E56; 9998 names the
room's own, block 4's first setting (6 across Gob's Hideout). The number picks a battle map:

- The executable's sector table at 0x2E98F0 gives the 77 maps' stretches of `BTL/BTLDMED.BIN` (map 6 is sectors 1055
  to 1276), read by 0x167E10.
- Each map has a program in `BTL/BTLDMEP.BIN`, one module of base 0x19C0000 every 64 KB, named for its kind
  ("batld04.bin" for maps 2, 6 and 7, "batldtes.bin" for 0, 5 and 8). The routine table at 0x2B2B50 holds each
  map's two entry points: maps 2, 6 and 7 share 0x19C0310 and 0x19C0810, and the "batldtes" maps use the
  executable's own 0x1713D0 and 0x171950.
- A map opens with block addresses based at 0x1D00000. From the second block come its textures, three blocks
  each: a 16-byte header (width and height at halfwords 2 and 6), a 1,024-byte palette and the packed picture. A
  skeleton ("216") and an animation ("ANM") follow, then the model as a draw header and a packed mesh in the
  stage's own format.

Map 6 is a stone hall 1,960 across, with a staircase, pillars, barrels and torches, as the longplay's first battle
shows it (10:02). Battles are now drawn on it, at one tenth of the field's scale, with the corner colours applied
as the console does. 76 of the 77 maps read; map 11 ("batldrnv") holds no model this reader recognises.

The battle's models look along +Z, so their turns now add half a turn: the Gobs face Virginia and she shows the
camera her back, as at 10:03.

Still open: retail's hall is darker and olive where ours is blue-grey, which is probably the map program's lighting.
The camera's path is not yet read either.

The 132-slot camera tables at the front of `STG/BTLKAR.BIN` are a separate thing; its later stretches hold battle
animations (packed "213" blocks of "ANM").

## The battle status window's bust

Each stage's event image holds the Drifters' busts four to a Drifter, in the Drifters' order (d01 holds 24: Virginia,
Jet, Clive and Gallows four each, then more of Virginia). The longplay's battle status window shows the member's
first bust faded behind the name and numbers (10:07), cut by the window's frame, as the Results window shows it
behind her figures (10:17). The status window now draws bust Drifter × 4 there, at the dialogue window's 40%.

## The rooms' colour, measured against the longplay

The longplay's interface colours match ours within a few levels (the Results window's tan reads (141, 123, 73)
there and (141, 124, 73) here), so the footage carries no tint of its own. Its stage geometry is darker and warmer
than ours:

- **Room 7's wall:** (88, 84, 49) at 9:46 against our (120, 115, 97). Red and green fall to about 0.73 and blue to
  0.5. Its darkest wall reads (37, 33, 0).
- **Battle map 6's floor:** about (70, 68, 45) against our (115, 125, 130).

A room's block 1 holds a colour twice on the console's 0 to 128 scale: (100, 100, 100) in room 7 and (80, 90, 90)
in room 8. Its halfwords 4 to 7 read 512, 1024, 1024 and -80. 100/128 accounts for room 7's red and green but not
its blue. A blend towards a dark olive of about (40, 35, 0), such as the console's fog, fits all three channels.
Where that colour is kept is not yet found, so nothing applies it yet. Battle maps hold no block 1. Map 6's block 53
is its parts' bounding boxes, and its program (`batld04`) is still to be read for lights.

The console's fog colour (GS register FOGCOL) is built at 0x13F640 from words at 0x4E7AE0, 0x4E7AE4 and 0x4E7AE8,
used when 0x4E7AD0 is set. Two routines set them:

- 0x163FF0 restores them from the kept state at 0x663F80 to 0x663F86: red, green, blue and an on/off density.
- 0x171374 sets them from a switch of presets (0x171200 onward), each a bright haze with a density near 40 to 64,
  such as (172, 222, 254) or (252, 212, 126).

None of the presets is a dark olive, so the fog explains the overworld's distance haze, not the hideout's warm, dark
cast.

## The random battles' rate

Block 4's settings are copied to 0x576690 (0x1F6F70): setting 0 is the battle map, 1 a threshold (400 or 500 in
Gob's Hideout) and 2 the odds (100). Each frame the player moves, the executable adds to a gauge at 0x576E80. It adds
20, 10 or 4 by a byte of the actor's movement state (offset 328: 4, 1, 2), and 10 or 5 in other cases.
Once the gauge passes the threshold (0x576E84, set from setting 1), it goes back to 90 and a count at 0x576E86 rises
by one; a number drawn below the odds (0x576E88) that falls under the count brings the battle. A battle sets the
count back to 0 (0x1381B8). The field now does this, at 10 a frame. The byte at 328 is the player's motion: 0x12CDA0
sets it from its second argument, blending over the third (5). Motion 1 is set at 0x137BFC. Motion 2 is set at
0x1396C4, after a speed is worked out at 0x18FD50, so it reads as the walk to motion 1's run; motion 4 (20 a frame)
would be faster still. Our field has one pace, the run, and fills the gauge at the run's 10. On a closer reading the constant callers (motion 1 at
0x137BFC, 0x139798; 2 at 0x1396C4; 3, 5, 6, 10, 19 to 22, 39 to 44 elsewhere) are other actors and scripted
sequences: 0x137BFC follows another actor and 0x1396C4 to 0x139798 step a 60-frame sequence. The player's own motion
is chosen by 0x138D20. On its ordinary path (none of the special states at 0x664500 onward set) it compares a speed
with 125.0 (0x13927C): at 125 or more the player takes motion 1, below it the 2 still held from 0x138D88. The run so
adds 10 a frame and the walk 4; motions 3 and 4 (4 at a speed of 9 or more, 20 a frame) belong to the state flagged at
0x664534. The field's one pace is the run, and fills the gauge at 10, as retail's run does. Lists 1 to 4 of group 0 are empty throughout the hideout.

## The rest of a formation record

A formation's 26 bytes hold more than its six monster slots (bytes 2 to 13):

- **Byte 0:** 1 for the ambush's formation 18, 2 or 3 for the hideout's 175 to 180, and 0x81 for the scripted 35 and
  36.
- **Byte 1:** 0, 1 or 9.
- **Bytes 14 to 25:** six more halfwords, 0x0400 or 0x2400, one beside each slot.

Byte 0 reads as a placement pattern with 0x80 a flag, but the table it would index has not been found. The battle
still stands its party and enemies at placeholder positions.

Byte 1 picks the battle's camera. 0x1F2500 halves it and indexes a table, through the pointer at 0x5B99F4, of 128
halfword triples, with a second set of 128 at +768. It turns both into floats, the first set as the eye and the second
as the point looked at. 0x16D5BC writes entry 10 for one scripted case: (-165, -40, -710) looking at (-5, -150, 125).
No instruction stores the pointer directly, so it is presumably filled by a loop over a loaded file's blocks; which file
holds the table has not been found. Battle map 6's blocks 53 and 54 are bounding volumes, not cameras. Its last block,
55, is 1536 bytes, the table's size, but it does not read as triples. The only code that builds an address near the pointer, in BTLDMEP's
"batld40", treats 0x5B99E8 as an array of 32-byte GS texture descriptors, which puts 0x5B99F4 inside the first one;
how the camera code's reading of it as a pointer fits is not known.

## The drop roll

At victory, 0x1FF6C4 draws a number below 100 for each enemy and compares it with the halfword at +0x0E of the enemy's
stats. When the number is lower, the item at +0x0C joins the spoils list, which holds at most 24 entries (its count is
at 0x5BECEE). A Gob leaves its Heal Berry 7 times in 100. Another path (0x1FF540) draws against the rate plus +48 plus
one instead, when the record at 0x5BECE0 holds 16 at +2.

## The "!" and the formation's level

A formation's first byte, below its top bit, is its level: 2 or 3 for the hideout's random formations, 1 for the
ambush. When a random battle comes, the executable draws its formation at once and judges the "!" by it (0x18CF60,
0x1F8060):

- The party's level is the Migrant Seals held (item 95, counted by 0x18CD90) plus one, at most 20.
- At or above the formation's level, the "!" is green and cancels for nothing.
- Short of it, the "!" is white when the encounter gauge (0x664EF0) covers the shortfall, which a cancel spends.
- Otherwise it is red.

The field draws the formation when the "!" rises and fights that one. Every change to the gauge is capped by 0x18CE70:
10, and 10 more for each of item 96 held, up to four, so at most 50. A gain (0x18E4B0) adds a percentage of that cap.

## Battle map 11

Battle map 11 ("batldrnv") holds no model: only 256 by 256 grey textures and small tables, so its program presumably
draws it whole. No slice of the disc names it as its encounter area (areas run 0 to 68, with 11 absent), so no random
battle stands on it; a battle that names it falls back to the field room. Whether a script's battle (opcode 0x1C)
names it has not been checked.

The cast does not come from the scripts either. Across the disc's reachable scripts, opcode 0x16 (scene tint) appears
6 times and 0x1F never; d01's 0x0F calls are fades between the picture and black or white. A blend done over the 3D
picture before the windows are drawn would fit (the windows' tan matches the longplay's), but nothing found so far
draws one.

## The Drifters' starting levels and HP

A new game sets each Drifter up at 0x12F6B0 and 0x12F8E8:

- **Level:** a byte each at 0x4DB870: Virginia 1, Jet 3, Clive 5, Gallows 3.
- **EXP:** the total that level takes, from the table of experience.
- **VIT:** 100.
- **Statistics:** 0x4DBCC0 holds 1600 bytes a Drifter, 16 for each of 100 levels. The level's first halfword is its
  maximum HP: Virginia 31 at level 1, Jet 71 at 3, Clive 153 at 5 and Gallows 117 at 3, the longplay's own figures.
  The other seven halfwords go to the member's 406, 396, 398, 400, 408, 402 and 404; which statistic each is has not
  been named in code yet at this point; see below.

The status window names them (0x187800 draws the labels at 0x4DAE40, 0x187840 the values): it fills a buffer through
0x18D540 with the member's 396, 398, 400, 402, 404, 406 and 408 at 0, 2, 4, 6, 8, 10 and 12, then ATT as 10 plus the
ARM's power (member 380) and AIM as 12 plus the ARM's aim (382), and shows ATT, DEF, MAG, MGR, RFX, AIM and EVA from
slots 16, 0, 2, 4, 8, 18 and 6. The table's seven after HP are so ATT, DEF, MAG, MGR, AIM, EVA and RFX: Virginia's
12, 12, 18, 16, 18, 27 and 29 at level 1. A new game (0x12FA24) sets the ARM's power, aim and load from 0x4DD690,
0x4DD694 and 0x4DD698, 320 bytes a Drifter: Virginia's 8, 16 and 5. The field now takes all of these, so Virginia
opens on ATT 20 and AIM 34, and her Shoot hits a Gob for 34 against the longplay's 33.

The ARMs' tune-up table is at 0x4DD698, 320 bytes a Drifter: a 20-byte entry for each tune-up level, opening with its
load, as the tune-up screen reads it (0x2934E4): Virginia's open 5, 6, 7. The first entries
are the longplay's opening loads, 5, 4, 2 and 3, and a new game takes them from there.

## The global pointer and the camera pointer

The executable sets $gp to 0x4E7070 at its entry (0x10005C), so the battle overlay's $gp-relative stores near -26124
(BTLOVR module 142, 0x1986E94 onward) write 0x4E0A58 to 0x4E0A64, not the camera table's pointer at 0x5B99F4. No
instruction on the disc stores to 0x5B99F4 by its address, so it is presumably filled by a block copy; the battle
camera's table is still not found.

## Spell damage in the longplay

Part 1's banners (one frame a second, the banner's brown edge and tan face) give 765 command runs. Blue gems are
plain and enemy actions, red gems Medium and Drifter skills, purple gems Arcana. The first damaging spell is Gallows'
Refrigerate at 4062 s and 4075 s: Gallows at 136/157 HP is level 4 in the executable's table (MAG 33), and his two
casts hit the Pillbug (monster 83, MGR 2), which uses "Prickly", for 181 and 135.

## Battle damage in the executable

The battle's actors are 10,848 bytes each from 0x576E90. At the start of a battle 0x2079E0 fills a Drifter's from the
status window's combiner (0x18D540): ATT at 9944, DEF 9946, MAG 9948, MGR 9950, AIM's base 9952, EVA 9954, RFX 9956,
ATT's base 9958 and AIM 9960. Actions are 60-byte records from 0x468950 (pointer at 0x5B99F0, set by 0x16CC30): the
element bits at +0, FP at +2 and +4, power at +6, flags at +8 and +9, kind at +12 (1 is a spell) and a special formula
type at +40. The damage routine (0x20D3F0) reads the kind into one register and the power, plus the levels of skills 45
and 46, into another, and then:

- a spell (0x212B48): (MAG x power x m / 16 - MGR x g) x 3/4, at least 0, times (80 + rand % 40) / 100;
- an attack (0x21259C): (ATT x power x m / 16 - DEF x g x f) times (80 + rand % 40) / 100.

m is 16, or 12 when the target's byte 9969 (attacks) or 9971 (spells) is set, and 4 less again under the state at
10136. g is 1 on the ordinary path (0x2101B4) and 0 when skill 28 applies (0x210580). f is 0 when the action's +62 is
set. Petrify, Pressure and Refrigerate (records 25, 29 and 30) carry power 2.

Then 0x201450 matches the action's element bits against the target's eight halfwords at 10032, one an element and
each a set of bits, tested in this order: 32 and 16 (codes 6 and 5, no damage, with an effect), 8 absorb (4), 4 null
(3), 2 resist (2), 1 weak (1). Through the table at 0x4DB560 a weakness multiplies by 3 plus a quarter of skill 40's
level, resistance divides by 3, null gives 0 and absorption negates. A monster's halfwords are its BTLMON sub-block 7
values from +0x48, so the Pillbug's water value 1 is a weakness, Armordrake's earth 1 and wind 2 are weakness and
resistance, and the Leprechaun's light 4 is null.

Gallows' Refrigerate on the Pillbug is so 3 x (MAG x 2 - 2) x 3/4 at 80 to 119 percent: 123 to 183 at MAG 36, which
holds the longplay's 135 and 181 (MAG 33 alone tops out at 171, so his Medium adds a few points). The field's single-
target Arcana now uses this formula at power 2 and the executable's affinity bits and factors; summons and Extension
keep their own figures until their records are read.

## The battle camera

The battle's camera table is in the executable at 0x468350, the 1,536 bytes before the action records: 128 eyes of
three halfwords, then the 128 targets at +768, in the battle's own space (y down). Eighteen entries are filled. A
battle points work + 0x42B64 (0x5B99F4) at it (0x16D598, which also moves entry 10), so no instruction names
0x5B99F4. The camera reads the entry its formation's byte 1 names, halved (0x1E71F8); 4,062 of the 4,096 formations,
Gob's Hideout's ambush (18) among them, name entry 0: the eye at (-225, -170, -534) and the target at the battle's
middle. While a command is chosen (0x1E7284) the eye turns about the middle by 0.005 a frame, keeping its height and
its distance across the floor. The field stands the entry up as it stands the battle map up, (x, -y, -z) at a tenth,
and turns it the same way; the longplay's first battle shows the camera moving while Virginia's command is chosen
(603 s to 604 s). Where the battle stands its actors is not found yet.

## Where a room's colours come from

Entering a slice copies block 1's first 64 bytes to 0x663F50 (0x161FE0, resource 901). Its halfwords 24 to 27 land at
0x663F80 to 0x663F86, the fog state 0x163FF0 hands to the console: zero, so off, in every room of Gob's Hideout. Its
halfwords 9 to 14 (0x663F62 on) are read by 0x164DF8, 0x196D94 and 0x1C4524 as two light colours in hundredths
(4096 standing for 100) for the characters: plain in room 7 and a cool (0.8, 0.9, 0.9) in rooms 8 to 11. Neither
gives the longplay's warm, nearly blueless cast of the hideout and of battle map 6, whose status window still matches
the disc's colours to within a few levels (129, 112, 61 against 133, 118, 67), so the cast is the game's drawing, not
the recording's. Its source is still to be found.

## Kinds of damage

The action record's kind (+12) picks the damage (0x2129D0 onward), each at (80 + rand % 40) / 100 with m as above:

- kind 1, a spell: (MAG x power x m / 16 - MGR x g) x 3/4;
- kind 2: MAG x power x m / 16 - MGR;
- kind 3, a Guardian's summon (records 10 to 21, power 8, FP 1 to 100): (MAG x power x m / 16 - MGR) times the
  caster's halfword 9942 in hundredths. Nothing writes 9942 by name; it is taken as the FP spent, which the field's
  summon always spends whole, so the field's summon deals MAG x 8 - MGR at the spread.

## The ordinary attack

The attack records (1 and 2 of 0x468950) carry power 2 and kind 0, so an ordinary attack deals (ATT x 2 - DEF) at
80 to 119 percent (0x21259C). The longplay's first Shoot, Virginia's 33 on a Gob (DEF 15), lies in that spread for her
opening ATT with ARM. The Force abilities' records (94 to 117) carry power 0 and take their own formulas, still to be read.

## An enemy's attack in the longplay

At 1:07:20 to 1:08:00 Pillbugs (ATT 15) strike Gallows (157 HP, level 4, DEF 26 bare) for 2, 3 and 2 (143, 141, 138,
136). The executable's attack, (ATT x 2 - DEF) at 80 to 119 percent, gives 3 or 4 on his bare DEF and 2 or 3 with one
point more from what he wears: the figures fit the formula, his equipment unseen.

## What a summon costs

The longplay's part 2 settles the summon's hundredths factor (halfword 9942). Gallows's Force menu reads "Summon, FP Cost
ALL" at 43 FP (5:49:46), and his summon at 5:50:16 ("Dark Destruction") takes his FP from 77 to 0: a summon is offered
at any FP, spends all of it, and the summon damage (MAG x 8 - MGR) is taken in hundredths of the FP spent, as the
Guardians' records allow (1 to 100). That summon struck a boss on its weakness for 9604.

## Where the fighters start

The executable's battle set-up (0x1707E0) stands the party on a circle of 350 about the battle's middle: the first
Drifter at three quarters of a turn, each next one stepped back along the circle 0.02 radians at a time until the two
stand as far apart as their two sizes (50 each, written at 0x167314), then the whole row turned so that its middle is
straight across from the enemies. A lone Drifter stands straight across. Back attacks (0x16E9F0), pincers (0x16F3E0)
and the line formation (0x16F080, which stacks the enemies in depth within 400) are flag bits that replace it. The
longplay's first battle (10:04) stands Virginia so on the hall's side away from the stairs, facing them, with the Gobs
far ahead at the stairs' foot; this port stands the enemies mirrored, 350 the other side of the middle. The first
Drifter stands at the right as the party faces the enemies: behind Gallows (part 2, 23:27) Jet, Clive and Virginia
stand off to his right in that order.

## The action table (0x468950), kind 4, and the m multiplier

The action table at 0x00468950 holds 1,024 60-byte records (61,440 bytes, running right up to the bitmap font at
0x00477950), indexed 1-to-1 with the 1,024 skill names at 0x002D9E10:

- 1 and 2: `Attack (Auto)` and `Melee Attack (Auto)` (power 2, kind 0).
- 10 to 21: the twelve Guardian summons (kind 3, FP 1 to 100): elemental Guardians at power 8, `Lucky Shot` (#16) at
  power 1, `Merciless Queen` (#14, spec 7) and `Justine Attack` (#19) at power 0, and `Phantasmic Heart` (#20) at
  power 16.
- 25 to 72: the 48 Arcana spells (kind 1), with their own FP costs and powers (2 for elemental spells, 4 for `Devastate`
  #34, 1 for `Heal` #31 and `Revive` #36).
- 94 to 105: Sandcraft actions (`Move`, `Flash Bomb`, `Harpoon`, `Main Gun`, `Repair Craft`, etc.).
- 110 to 117: Lombardia's actions (`Draconic Attack` power 2, `Missile Might` power 3, `Draconic Gun Blaster` FP 1 to
  100, power 8, kind 2).

In `0x20D3F0`, the multiplier `m` starts at 16 (`0x212448` / `0x21247C`), drops to 12 when target byte 9969 (Protect,
`0x21242C`) or 9971 (Shield, `0x212458`) is set, and drops by 4 again when state 10136 (Guard, `0x21256C` / `0x212A48`)
is set, before subtracting DEF or MGR. Kind 4 (`0x2130D8`) computes `(((MAG * power * 3 / 4) - MGR) * 3 / 4)` at 80 to
119 percent. `Wild3Executable.Actions` now reads all 1,024 records, and `Wild3Battle` applies the retail `m` multiplier
and retail attack/spell formulas to `EnemyAttack`, `EnemyMagicAttack`, `EnemyAttackAll` and `Counter`.

## Enemy placement (0x1700F0, 0x2B4EA0) and encounter initiative (0x1F7560)

Before `0x1707E0` places the party on radius 350, it calls `0x1700F0` to place 1 to 4 enemy slots on a circle of radius
270 (`0x43870000`) at angles read from the 4x4 float table at `0x002B4EA0`: `[0]`, `[-0.3, 0.3]`, `[-0.6, 0, 0.6]`, and
`[-0.6, -0.2, 0.2, 0.6]` radians (`x = 270 * sin(a)`, `z = -270 * cos(a)`). `Wild3Executable.BattlePlacementAngles` now
reads `0x002B4EA0` and `BattleScene` places enemies on that circle.

In `0x1F7560`:

- `0x18D1C0` counts active party members (`0x6648A0[0..3] != -1`). Under weight 1, a 4-member party calls `0x1F7030`,
  which collects every member lacking Personal Skill 53 (`0x35`, `Initiative`, checked via `0x18ED30`); if at least one
  lacks it, the battle opens in code 3 (`Surrounded`, storing the chosen slot at `0x576E52`); if all four hold it, code
  0 (`Normal`).
- Any code 2 (`Ambush`) counts living party members holding Personal Skill 53 (`0x18EE10(0x35)`) and clears code 2 to
  code 0 (`Normal`, `0x1F764C`) when `rand() % 100 <= 25 * count`.

`Wild3Battle.RollEncounterInitiative` now implements all four codes and Personal Skill 53.

## The field facing test (0x177BC0 -> 0x177760)

For button-triggered event points whose definition `+0x12` (`ContactFlags`) has neither bit 0 nor bit `0x2000`,
`0x177DA0` calls `0x177BC0`: it casts a 1,000-unit forward ray (`0xC47A0000` = `-1000.0` in local `-Z`) rotated by the
player's yaw (`+0x1B4`) from the player's position (`+0x1C0`), and `0x177760` tests that 2D XZ segment against the four
edges of the point's block-3 box (`0x22F1C0`). `Wild3EventPoint.IsFacedBy` and `StageScene.StartTouchedEvent` now apply
this check.

## Battle map 6's program (batld04)

`BTL/BTLDMEP.BIN` module 6 (`batld04`, loaded at `0x19C0000`) calls only five routines in `SCUS_972.03`: the sprite
emitters `0x17B9F0`, `0x17BA30` and `0x17BA70`, and the battle-map fog switch `0x170E70` (jump table at `0x4D9F70`,
72 maps), where map 6 jumps straight to `0x171374` (`D = -1`, fog off). So map 6's warm, low-blue cast does not come
from `batld04`; its source in the common VU1/GS path remains open.

## Retail Hit/Evade (0x214DF8), Critical Hit (0x215028, 0x2138E8), and Formation Escape Flags (0x209814)

- **Hit / Evade (`0x214DF8`–`0x214EC0`)**: rolls `r = rand() % 1000` (`0x3E8`) against `900 + attacker.AIM - target.EVA`
  (`0x384` + `+0x26E0` - `+0x26E2`); `r < threshold` hits and otherwise misses/evades.
- **Critical Hit (`0x215028`–`0x215070`, `0x2138E8`–`0x213A68`)**: rolls `r = rand() % 48` (`0x30`) against
  `(luck - 2) * 2 + 5` (1/48 Worst, 3/48 Bad, 5/48 Normal, 7/48 Good, 9/48 Best) plus `0x18DFE0(1)`. On a critical hit
  (`+0x28E0`), damage is multiplied by `2.0 + 0.25 * skill(0x16)` (`0x40000000` + `0x3E800000`).
- **Formation Boss & No-Escape Flags (`0x209814`)**: bit 0 of a formation's byte 1 blocks escape (`35`, `36`, `37` set;
  `18`, `175`–`180` clear), and bit 7 of byte 0 (`0x80`) marks boss/scripted formations. `Wild3Executable` exposes both
  and `BattleScene` passes them into `Wild3Battle`.

## Retail Pickpocket (0x208DF0), Escape (0x208C20), Monster AI (0x21B950), and Slice Character Light Tint (0x164DF8)

- **Pickpocket (`0x208DF0`–`0x209180`)**: reads `BTLMON.BIN` sub-block 7's two steal slots (`+0x10`/`+0x14` and
  `+0x12`/`+0x16`), rolls `r = rand() % 100`, checks `r < rate1` for slot 1 and `r < rate1 + rate2` for slot 2, refuses
  when inventory count is already 99 (`0x63`), and marks actor flag `0x10` (already stolen) so each enemy yields at most
  one steal. `Wild3MonsterArchive` now parses both slots and `Wild3Battle.PartySteal` follows `0x208DF0` directly.
- **Escape (`0x208C20`–`0x208D10`)**: rolls `rand() % 100 < actor.FP` (`+0x26D4`), forced to `0` when the formation's
  escape-blocked bit (`0x44E350` byte 1 bit 0) is set. `Wild3Battle.PartyEscape` implements this directly.
- **Action Table Wiring (`0x00468950`) & Monster AI (`0x21B950`–`0x21BA50`)**: `Wild3Battle` now accepts
  `Wild3Executable.Actions` and reads retail `FpMin`/`Power` for Arcana spells (`#26`–`#69`) and Guardian Summons
  (`#10`–`#21`). For enemy turns, `0x21B950` counts up to 16 non-zero entries in `BTLMON` sub-block 7 (`+0x184`, stride
  `0x74`), picks `slot = rand() % count`, and executes `Actions[actionId]` (`Power == 0` is a non-damaging turn such as
  Gob's `#214 "No, you go!"`; `Kind == 1` is magic; `Kind == 0` is physical). `Wild3Battle.EnemyTakeTurn` and
  `BattleScene`'s action banner now follow this path.
- **Slice Block 1 Character Light Tint (`0x164DF8`–`0x164EC8`, `0x1C4520`–`0x1C46A0`)**: block 1 halfwords 9–11
  (`0x663F62..0x663F66`) carry the Drifter RGB tint and halfwords 12–14 (`0x663F68..0x663F6C`) carry the NPC/object RGB
  tint; `4096` (`0x1000`) maps to `100` and each channel is divided by `100.0f` (`0x42C80000`). 814 of 962 retail slices
  carry a non-neutral character tint. `Wild3Map.CharacterLightTint` and `Wild3Map.ObjectLightTint` read both triplets
  and `StageScene` applies them to the field Drifter avatar and script NPC/object meshes via surface overrides. Room and
  battle-arena geometry receive no global warm-cast modulation from block 1 or `batld04` — they are lit solely by their
  baked PS2 GS vertex colors (`VertexColorIsSrgb`).

## Retail ARM Tune-Up Table (0x004DD690), Lucky Shot Drop (0x1FF74C), and Per-Shot Gatling Loop (0x209190)

- **ARM Tune-Up Table (`0x004DD690`, `0x2934E4`)**: 4 Drifters × 16 levels (0–15) × 20 bytes (`320` bytes/Drifter).
  Each level entry holds 10 little-endian `uint16` values: `(SHT, SHT_Cost, HIT, HIT_Cost, BLT, BLT_Cost, CRT, CRT_Cost,
  WGT, WGT_Cost)`. Level 0 carries 0 Gella cost and each Drifter's opening ARM stats (Virginia `8, 16, 5, 0, 2`; Jet
  `15, 13, 4, 0, 3`; Clive `19, 18, 2, 0, 4`; Gallows `16, 5, 3, 0, 1`); levels 1–15 scale costs quadratically
  (`150/60/90/15/30 × lv²` up to `33,750 / 13,500 / 20,250 / 3,375 / 6,750` Gella at Lv 15). `Wild3Executable.ArmTuneUpTable`
  reads all 4 × 16 entries and `Wild3World.UpgradeArmStat` / `Wild3Battle.PartyAttack` consume them.
- **Victory Spoils & `Lucky Shot` (`0x1FF6C4`–`0x1FF758`)**: normal drops roll `rand() % 100 < dropRate` (`+0x0E`),
  capped at 24 spoils (`0x5BECEE`); if the killing blow was action `#16` (`Lucky Shot`, `0x10` at `0x1FF74C`), the drop
  is guaranteed. `Wild3Battle.PartySummonGuardian` and `EvaluateOutcome` implement this directly.
- **Multi-Shot Variance (`0x209190`–`0x2092B0`)**: multi-shot ARM volleys (`PartyGatling`, `PartyFullClip`) roll the
  `80..119%` spread (`80 + rand() % 40`) independently for each bullet.

## Retail Medium Percentage Table (0x004DD5C0), Item Table (0x002E7A88), and Slice Screen Tint (0x16499C / 0x140FC0)

- **Guardian Medium Percentage Stat Table (`0x004DD5C0`, `0x18D540`)**: 26 × 8 signed bytes (`0..11` base Mediums,
  `13..24` upgraded tier via `+13` at `0x18D634`) specifying percentage bonuses added to `100` across the 3 equipped
  Mediums in column order `(ATT, DEF, MAG, MGR, RFX, AIM, EVA, Extra)` (e.g., Grudiev `+30% DEF`, Schturdark
  `+30% MAG`, Moor Gault `+30% ATT`, Fengalon `+30% RFX`, Luceid `+50% MAG / +50% MGR`). `Wild3Executable.MediumStatBonuses`
  and `Wild3World.TotalMediumBonus(member, table)` implement this directly.
- **Retail Item Table (`0x002E7A88`, `0x2986FC`, `0x18CF00`)**: 256 × 16-byte item records where `+0x04` is the signed
  32-bit Gella price (`Heal Berry = 20`, `Potion Berry = 40`, `Mega Berry = 1200`, `Revive Fruit = 30`). `0x18CF00`
  caps buy prices at `9,999,999` and halves them when item `0x9A` is held. `Wild3Executable.ItemRecords` and
  `Wild3Shop.FromRetailItemIds` expose this directly.
- **Slice Block 1 Screen Tint (`0x16499C`–`0x164A30` -> `0x140FC0`)**: block 1 halfwords 19–21 (`0x663F76..0x663F7A`)
  populate `0x6690D0..0x6690D8`, which `0x140FC0` draws as a whole-screen tint whenever any channel is non-zero.
  `Wild3Map.ScreenTint` exposes these three channels (0 of 962 static retail slices set a non-zero tint; command 2028
  drives cutscene tints dynamically).
- **Personal Skills Table (`0x004DDBF0`, `0x18ED30`–`0x18EDD4`, 60 names at `0x002E4F94`)**: 60 × 4-byte records
  `(PsCost, MaxRank, GearItemId, Category)` aligned 1-to-1 with all 60 names at `0x002E4F94` (`#0..#1` are `60 Status Ward`
  and `50 Status Ward`, `#23 Counterattack` `2/2`, `#25 Defender` `2/2`, `#35 SOS FP Boost` `+25*rank` at `0x219110`,
  `#38 FP Plus` `2/4` adding `+rank` in `AddFP` `0x1FDB58`–`0x1FDBC4`, `#40 Weakness` `2/4` multiplying by
  `3.0f + 0.25f * rank` at `0x2134EC`, `#46 ATT Plus` `10/4`, `#48 Green Thumb` `5/4`, `#49 EXP Boost` `2/4`,
  `#50 Gella Boost` `3/1`, `#53 Eagle Eye` `3/1` at `0x1F707C`, `#55 Initiative` `3/1`, `#56 Status Guard` `1/1`,
  `#59 Gun Hero` `100/1`). `Wild3Executable.PersonalSkills`, `Wild3Catalog.PersonalSkillNames`, and
  `Wild3World.PersonalSkillRecordIndex` / `LearnPersonalSkill` implement this directly.
- **Migrant System & ECN Exclamation Mark (`0x18CEC0`, `0x18CF60`, `0x1F8060`–`0x1F80FC`)**: `0x18CEC0` computes
  `MigrantLevel = min(20, GetItemCount(0x5F) + 1)`; `0x18CF60` computes `diff = MigrantLevel - FormationLevel`;
  `0x1F8060` sets Green `!` (`0x40000000`, free cancel) when `diff >= 0`, White `!` (`0x20000000`, cancel cost
  `-diff`) when `ECN + diff >= 0`, and Red `!` (`0x10000000`, forced battle) when `ECN + diff < 0`.
- **Elemental Killing-Blow Gem Drop (`0x1FF998`–`0x1FFD80`)**: when a defeated enemy's killing blow has non-zero
  `ElementBits` (`Actions[actionId].ElementBits != 0`) and spoils `< 24`, the victory routine awards the matching
  elemental Gem into spoils: `0x01` Fire -> `100` (`0x64`), `0x02` Ice -> `103` (`0x67`), `0x04` Earth -> `98`
  (`0x62`), `0x08` Wind -> `101` (`0x65`), `0x10` Water -> `99` (`0x63`), `0x20` Thunder -> `102` (`0x66`), `0x40`
  Light -> `104` (`0x68`), `0x80` Dark -> `105` (`0x69`). `Wild3Battle.ElementalGemItemId` and `EvaluateOutcome`
  implement this directly, and `Wild3Catalog.PersonalSkillNames` reads all 58 retail names from `0x002E4F9C`.
- **Guardian Medium 4-Arcana FP Table (`0x004DDB90`) & 48-Arcana Roster (`#25`–`#72`)**: 12 × 8 bytes holding 4
  `(FpMin, FpMax)` pairs per Medium in table order (`Grudiev`, `Schturdark`, `Moor Gault`, `Fengalon`, `Lolithia`,
  `Flash`, `Chapapanga`, `Dan Dairam`, `Zephyr`, `Justine`, `Raftina`, `Luceid`), 1-to-1 with `0x00468950` records
  `#25`–`#72`. `Wild3Executable.MediumArcanaFpTable` and `Wild3Catalog.ResolveRetailMediumArcanaActionIds` expose both.
- **Heal Arcana Formula (`0x211F98`–`0x2120CC`) & Elemental Affinity Multiplier (`0x2134EC`–`0x2136C8`)**: any action
  with `Flags0 & 0x02` heals `(MAG * Power) * (80 + rand() % 40) / 100`, with a dedicated `#31` (`Heal`, `0x1F`, 12 FP)
  override at `0x212028..0x2120CC` that computes `((MAG * 3) / 2) * (80 + rand() % 40) / 100`; `Wild3Battle.PartyHealArcana`
  implements this directly. At `0x2134EC..0x2136C8`, elemental Weakness multiplies damage by `3.0f + 0.25f * psRank(40)`
  (`Weakness` PS), Resist divides by 3, Null zeroes, and Absorb negates into healing.
- **Retail Personal Skill Combat Formulas (`ATT Plus`, `Critical Hit`, `Counterattack`)**:
  - **`#46 ATT Plus` (`0x20D708`–`0x20D7E0`)**: `0x20D7D4: addu $3, $23, $4` adds `+rank` directly to physical action
    `Power` (`AttackPower + AttackerRank` for ARM attacks).
  - **`#22 Critical Hit` (`0x216270`–`0x2162D4`)**: multiplies critical damage by `2.0f + 0.25f * psRank(22)`
    (`Wild3Battle.RetailCriticalDamage`).
  - **`#23 Counterattack` (`0x214478`–`0x214510`)**: triggers when `rand() % 32 < (luckTier - 2) + counterRank * 3`
    (`Wild3Battle.RetailCounterattackThreshold`).
- **Retail Berry Healing, Results Boosts, Encounter Initiative, and VIT Recovery (Wave 12)**:
  - **`#48 Green Thumb` & Berries (`0x210CBC`–`0x210F40`)**: Heal Berry (`-300`), Potion Berry (`-1000`), and Mega
    Berry (`-3000`) each add `(baseHeal * psRank(actor, 48)) / 4` (`+25%` per rank, up to `2x` at rank 4).
    `Wild3Battle.RetailBerryHeal` is wired into `PartyUseItem`, `PartyMystic`, and `Wild3World.HealMemberWithItem`.
  - **`#49 EXP Boost` (`0x233EDC`–`0x234014`) & `#50 Gella Boost` (`0x233E80`–`0x233ED8`)**: `#50 Gella Boost` rolls
    `rand() % 100 <= 25 * count` (`0x18EE10(50)`) and adds `+baseGella` (additive with Gella Card). `#49 EXP Boost`
    sets each Drifter's individual EXP multiplier in tenths to `min(99, bonusTenths + 10 + psRank(i, 49))` (`+0.1x`
    per rank, capped at `9.9x`).
  - **`#55 Initiative` (`0x1F7228`–`0x1F726C`) vs `#53 Eagle Eye` (`0x1F7030`, `0x1F72E4`, `0x1F7628`)**: `#55
    Initiative` upgrades Normal encounters to Preemptive (`rand() % 100 <= 25 * count`), while `#53 Eagle Eye`
    prevents Surrounded (all 4 Drifters holding it) and cancels Ambush (`rand() % 100 <= 25 * count`).
  - **`#58 Lifebringer` & Post-Battle VIT Recovery (`0x234A70`–`0x234BC0`)**: computes `pctNeeded = (missing * 100 +
    99) / maxHp` and `vitCost = max(1, pctNeeded / (psRank(member, 58) + 1))` (`Wild3Battle.RetailVitRecovery`).
- **Retail Defensive, Magic, Status Guard, and 100-FP/KO Personal Skills (Wave 13)**:
  - **`#39 FP Save` (`0x24BCC0`–`0x24BCE4`)**: reduces Arcana FP cost to `baseFpCost * (8 - rank) / 8` (-12.5% per
    rank, -50% at rank 4; `Wild3Battle.RetailFpSaveCost`).
  - **`#45 Necronomicon` (`0x20CE30`, `0x20D868`)**: adds `+rank` directly to magic Action `Power` (exact twin of
    `#46 ATT Plus`, which is also unified across `PartyFinestArts`, `PartyValiant`, `PartyDivide`, `PartyPierceShot`,
    `PartyScatterShot`, and `PartyCrossfire`).
  - **`#24 ATT Blocker` (`0x204A1C`–`0x204AC4`) & `#25 Defender` (`0x14CFC0`–`0x14D078`)**: both share the retail
    32-sided roll `rand() % 32 < (luckTier - 2) + rank * 3` (`Wild3Battle.RetailLuck32Threshold`); `#24` nullifies
    physical attacks and `#25` causes a living ally to intercept incoming single-target physical hits.
  - **`#44 Arcana Blocker` (`0x203C98`–`0x203D5C`)**: nullifies incoming enemy Arcana when FP is at least `100`
    (rank 1), `75` (rank 2), `50` (rank 3), or `25` (rank 4) (`Wild3Battle.RetailArcanaBlockerTriggers`).
  - **`#56 Status Guard` (`0x20B7A4`–`0x20BA38`)**: grants 100% status immunity whenever Guarding (`+0x2798`).
  - **`#42 Restoration` (`0x1FDDB4`) & `#41 Regeneration` (`0x1FDEAC`–`0x1FE078`)**: on crossing into 100 FP, `#42`
    clears all status ailments first and `#41` heals `maxHp * rank / 10` (10% / 20% MaxHP).
  - **`#29 Resurrection` (`0x1FEEE0`–`0x1FF138`)**: on KO with `FP > 0`, triggers when `rand() % 32 < luckTier + rank`
    and revives with `max(1, maxHp * currentFp / 100)` HP.
- **Retail SOS, Guard Charge, and Luck Boost Personal Skills (Wave 14)**:
  - **`#54 Luck Boost` (`0x18DF20`–`0x18DF7C`, `0x208210`–`0x208280`)**: adds `+rank` to base Luck tier (`0..4`),
    clamped at `4` (`Best`; `Wild3Battle.RetailEffectiveLuckTier`), feeding Critical Hit, Counterattack, ATT Blocker,
    Defender, and Resurrection rolls.
  - **`#34 SOS RFX Boost` (`0x208188`–`0x2081F8`)**: scales RFX by `(rank + 2) / 2` (`1.5x` / `2.0x`) while in SOS
    (`HP < (MaxHP * 20) / 100` at `0x2187D4`/`0x21909C`; `Wild3Battle.RetailSosRfx`).
  - **`#37 SOS Power Boost` (`0x20D350`–`0x20D374`)**: adds `(ATT * rank) / 4` (`+25%` per rank) while in SOS
    (`Wild3Battle.RetailSosPowerBonus`).
  - **`#32 SOS Critical` (`0x213958`–`0x2139DC`)**: adds `+0.25f * rank` to the critical damage multiplier while in SOS.
  - **`#35 SOS FP Boost` (`0x2190F0`–`0x21912C`) & `#31 SOS Guard` (`0x219204`–`0x21925C`)**: entering SOS grants
    `+25 * rank` FP and activates Guard automatically.
  - **`#51 Force Charge` (`0x151764`–`0x151790`) & `#52 Life Charge` (`0x1517A0`–`0x151820`)**: Guarding grants `+25`
    bonus FP and heals `(MaxHP * 5 * rank) / 100` (`5%..20%` MaxHP, blocked by Disease).
- **Retail Status/Elemental Wards, ARM/Force/SOS & World Personal Skills (Wave 15)**:
  - **`#10 Inoculation`, `#11 Focus`, `#12 Total Ward` (`0x206350`–`0x206A64`)**: status susceptibility is
    `max(0, 100 - 25 * (groupWardRank + totalWardRank))` (`#10` for physical ailments Poison/Disease/Paralysis/Fallen,
    `#11` for mental ailments Confusion/Sleep/Amnesia/Misery/Glass, `#12` for all; `Wild3Battle.RetailStatusSusceptibility`).
  - **`#21 Elemental Ward` (`0x2038C0`–`0x203B60`, `0x2118CC`–`0x211974`)**: reduces elemental magic damage by
    `(damage * totalWardRank) / 4` (`25%` per rank, `0` damage at rank `4+`; `Wild3Battle.RetailElementalWardDamage`).
  - **`#22 Critical Hit` (`0x216270`) & `#40 Weakness` (`0x2134EC`)**: wired directly from `Wild3PartyMember` into
    `PartyAttack` (`2.0f + 0.25f * (critRank + sosCritRank)`) and all `ApplyElementalHit` callers (`3.0f + 0.25f * weakRank`).
  - **`#26 Finest Arts` (`0x15AA10`, `0x2127B0`–`0x2128B4`)**: DEF-ignoring `(effAtk * power * rank * 10) * (80..119) / 100`
    (`Wild3Battle.RetailFinestArtsBaseDamage`).
  - **`#27 Auto-Reload` (`0x214650`–`0x214A18`)**: on emptying bullets, refills ARM when
    `rand() % 32 < (luckTier - 2) + rank * 3`.
  - **`#28 DEF Null` (`0x2101F0`–`0x210584`)**: zeroes target DEF on ARM hits when `rand() % 32 < luckTier + rank + 1`
    (`Wild3Battle.RetailDefNullThreshold`).
  - **`#30 Power Cancel` (`0x15584C`, `0x156A10`–`0x156AE4`)**: cancels queued Force commands at `0` FP instead of `25` FP
    (`Wild3Battle.RetailCancelFpCost`, `PartyCancelCommand`).
  - **`#33 SOS Support` (`0x219164`) & `#36 SOS Invisible` (`0x219134`)**: entering SOS activates defensive support barriers
    and hides the Drifter from single-target enemy attacks while another visible ally stands.
  - **`#43 ECN Gauge Charge` (`0x117068`–`0x1170D8`)**: post-battle ECN recharge is `1 + CountPartyPs(43)`
    (`Wild3World.RetailPostBattleEcnRecharge`).
  - **`#47 MTC Recovery` (`0x18EF20`–`0x18F144`)**: restores `+1` bullet every `40000 / 35000 / 30000 / 25000` field steps
    for ranks `1..4` (`Wild3World.RetailMtcRecoveryThreshold`, `AdvanceMtcRecoverySteps`).
  - **`#57 Disarm` (`0x232854`–`0x232904`)**: disarms trapped chests when `rand() % 8 <= luckTier + rank`
    (`Wild3World.RetailDisarmThreshold`, `TryDisarmChestTrap`).
  - **`#59 Gun Hero` (`0x18ED98`–`0x18EDD4`, `0x18EC90`)**: Sheriff Star maximizes learned Personal Skills to their
    retail `MaxRank` from `0x004DDBF0` (`Wild3World.GetEffectivePersonalSkillRank`).
- **Retail Two-Stage Monster Rare Drops (`+0x2E`/`+0x30`), Lucky Shot Weighted Roll, & Live Field MTC Steps (Wave 16)**:
  - **`BTLMON.BIN` sub-block 7 item slots (`0x1FF3E0`–`0x1FF834`, `0x208DF0`)**: `+0x0C/+0x0E` is the Normal Drop
    item/rate, `+0x10/+0x12/+0x14/+0x16` are the two Pickpocket Steal slots, and `+0x2E/+0x30` is the Rare Drop
    item/rate. On victory, Stage 1 rolls `rand() % 100 < RareDropRate` (or guaranteed under Lucky Shot `#16`, which
    then resolves `rand() % (DropRate + RareDropRate + 1) < DropRate` to pick between Normal and Rare at
    `0x1FF5E0..0x1FF6A0`); Stage 2 rolls Normal Drop only when Stage 1 did not drop.
  - **`0x18D1C0` & `0x1F7030` Surrounded Initiative Guard (`0x1F7280`–`0x1F72A8`)**: `0x18D1C0` counts active party
    members (Surrounded requires all 4 Drifters; smaller parties downgrade to Ambush), and `0x1F7030` checks whether
    any active Drifter lacks `#53 Eagle Eye` (cancelling Surrounded to Normal when all 4 hold it).
  - **Live Field `#47 MTC Recovery` (`0x1F7E94`–`0x1F7F50`)**: `StageScene.RecordFieldStep` now advances
    `Wild3World.AdvanceMtcRecoverySteps(EncounterGaugePerFrame)` alongside the encounter step gauge.
  - **Retail Battle FP Gains (`0x214A44`–`0x214CD8`) & Carrots (`0x20EDF4`–`0x20EE48`)**: taking damage grants
    `clamp((damage * 10) / maxHp, 1, 9)` FP (`Wild3Battle.RetailDamageTakenFpGain`), Evade grants `+12` FP
    (`0x214AA0`), Block/Null grants `+1` FP (`0x214A54`), Mini Carrot grants `+25` FP (`0x20EDFC`), and Full Carrot
    grants `+100` FP (`0x20EE28`), all routed through `AddFP` (`0x1FD920`); `BattleScene.cs` item menu hints updated
    to retail `300 / 1000 / 3000 HP` and `25 FP`.
- **Retail SOS `< 20%` Threshold, Poison/Disease Tick Synergy, & Trapped Chest Damage (Wave 17)**:
  - **SOS Threshold (`0x2187D4`, `0x21909C`–`0x2190E4`)**: retail SOS is strictly `HP < (MaxHP * 20) / 100` (`< 20%`
    MaxHP; UI warning is `< 30%` at `0x24C1D0`). `#35 SOS FP Boost`, `#36 SOS Invisible`, and `#33 SOS Support` fire
    on the transition into SOS, while `#31 SOS Guard` also re-triggers on subsequent hits while already in SOS.
  - **Poison & Disease Tick Synergy (`0x2055E0`–`0x2056D0`)**: `Wild3Battle.RetailPoisonTickDamage` computes
    `MaxHP / 20 + 1` normally, `MaxHP / 10 + 1` under dark miasma, and `MaxHP / 5 + 1` when combined with Disease.
  - **Trapped Chest Damage (`0x231AD8`, `0x231C20`)**: `Wild3World.RetailChestTrapDamage` deals `(HP - 1) / 2`
    (non-lethal half of HP above 1).
- **Retail Action Formula Table (`0x004DB580`), Revive/Ambrosia/Grav/Valiant, & Shop Sell Rules (Wave 18)**:
  - **Revive Fruit (`Action #153`, Case 13 `0x210F78`) & Revive Arcana (`Action #36`, Case 2 `0x210628`)**: Revive
    Fruit revives KO'd allies to `max(1, MaxHP / 4)` (`25%` MaxHP, `Wild3Battle.RetailReviveFruitHp`), while Revive
    Arcana (`8` FP) revives to `1` HP (`-1` at `0x210714`).
  - **Ambrosia (`Action #165`, Case 15 `0x21128C..0x2113DC`)**: restores `-9999` full HP, clears all status ailments,
    and revives KO'd allies (`0x201320`).
  - **Grav (`Action #44`, Case 3 `0x210780`) & Valiant Missing-HP Variance (Case 25 `0x2119F8`)**: Grav (`16` FP)
    deals `min(targetHp / 2, casterMag * 20)` (`Wild3Battle.RetailGravDamage`), and Valiant folds missing HP inside
    the `80..119%` variance roll.
  - **Shop Sellability & Sell Price (`0x298BA0..0x298C50`)**: `Wild3Shop.IsRetailSellable` and `RetailSellPrice`
    enforce `Price > 0`, reject `Warp Star` (`#106`) and `Dragon Fossil` (`#139`), and pay `ItemRecords[id].Price / 2`
    (unaffected by the 50% buy discount). `Wild3World.RespecPersonalSkills` now refunds and clears all Wave 15
    Personal Skills as well.
- **Retail Special Guardian Summons, Elemental Gems, & Arcana FP Costs (Wave 19)**:
  - **Zephyr's `Sacred Blood` (`Action #18`, Case 8 `0x210A94..0x210C9C`)**: heals living party members for
    `(MaxHP * spentFp) / 100 + 1`, revives KO'd allies to full HP at `100` FP and to
    `(MAG * power) * (80..119) / 100 + 1` at `75..99` FP, and leaves KO'd allies fallen below `75` FP
    (`Wild3Battle.RetailSacredBloodHeal`, `LastSummonHealedParty`).
  - **Lolithia's `Merciless Queen` (`Action #14`, Case 7 `0x210980..0x210A58`)**: deals
    `min((enemyMaxHp * spentFp) / 100, MAG * 50)` to non-boss enemies (`Wild3Battle.RetailMercilessQueenDamage`).
  - **Elemental Gems (`Actions #168..#175`, Case 16 `0x2113E0`) & `Magnarize` (`Action #61`, Case 5 `0x210824`)**:
    `PartyUseElementalGem` / `RetailElementalGemDamage` compute `max(0, MAG * 2 - MGR)` with elemental affinity,
    and `RetailMagnarizePower` computes `Level / 25 + 2`.
  - **Retail Arcana FP Costs (`0x00468950`)**: `Wild3Catalog.ResolveMediumArcana` and `Wild3Battle`'s default Arcana
    FP parameters now match `SCUS_972.03` (`10 / 12 / 8 / 6 / 16 / 24 / 32 / 36 / 48` FP).
- **Retail Battle Stat Recalculation (`0x207B44..0x208148`) & Additive Damage Bonuses (`0x20D2C8..0x20D3B8`) (Wave 20)**:
  - **Horseback Battle `+25%` DEF & RFX (`0x207B44..0x207BD4`)**: `Wild3Battle.RetailHorsebackStat` applies
    `1.25f` (`0x3FA00000`) to party DEF and RFX during horseback encounters.
  - **`Turbulence` (`Action #39`, 12 FP, `0x207CF4..0x207D54`) & `LUCK Up/Down` (`0x207DC4` / `0x2080F4`)**:
    `PartyTurbulenceArcana` doubles target `EVA` (`200 / 100`), and `RetailEffectiveLuckTier` accepts `+1 / -1`
    Luck buff/debuff deltas clamped to `0..4`.
  - **`Valiant` Buff (`Action #48`, 24 FP, `0x20D38C..0x20D3AC`) & `#37 SOS Power Boost` Across Magic/Summons
    (`0x20D320..0x20D378`)**: `PartyValiantBuffArcana` adds flat `(MaxHP - HP)` damage to physical attacks
    (cleared on KO per `0x20EC28`), and `#37 SOS Power Boost` now boosts magic Arcana, Extension, Gatling, and
    Guardian Summons in addition to ARM shots (`Wild3Battle.RetailAdditiveDamageBonus`). Elemental Gem item IDs
    (`98..105`) verified directly against `SCUS_972.03` (`98=Earth, 99=Water, 100=Fire, 101=Wind, 102=Thunder,
    103=Ice, 104=Light, 105=Dark`).
- **Retail Event VM Expression Semantics (`0x171DE0..0x172380`, `0x173D50`) & 8,192-Flag Campaign State (Wave 21)**:
  - **Tag `0x22` (`0x172010` read / `0x1720C0` write)**: `0x22(0)` returns `ActiveLeaderDrifterId` (`0x006648B0`,
    `0=Virginia, 1=Jet, 2=Clive, 3=Gallows`) across all 173 leader checks on the disc, `0x22(1)` returns the retail
    Inn cost (`sum(Level * 5)` routed through `EffectiveBuyPrice` with item `#154` 50% discount) across all 9 Inn
    scripts and `StageScene.RestAtCampInn()`, and writes are no-ops returning `0`.
  - **Tag `0x26` (`0x172280` read / `0x1722B0` write -> `0x1720E0`)**: `0x26(itemId)` returns `1` if held else `0`,
    `0x26(-1) = itemId` adds `+1` item up to 99 (`0` on success, `-1` when full), and `0x26(-2) = itemId` removes
    `1` item (`0` or `-1`), restoring all 240 item checks/grants/removals across `STG/STGEVTD.BIN`.
  - **`OpAssign` Accumulator Return (`0x173D50..0x173D60`) & `0x21` Gella Cap (`0x171FD0`)**: `OpAssign` now stores
    the writer's return value into `_accumulator` (`0`/`-1` for `0x26`, `1`/`0` for `0x21` Gella > 9,999,999).
  - **Tag `0x14` Actor Flags (`-1`/`-2` via `Header[1] +0x00/+0x02`) & 8,192-Flag Capacity (`0x171970`/`0x171A60`)**:
    `Wild3StageActorDef` reads `Flag0`/`Flag1`, `Wild3EventVm` resolves `0x14(-1)`/`0x14(-2)` across all 557 local
    actor flag accesses with 1-bit boolean semantics, and `RetailContent.World` / `Wild3World` support all `8,192`
    retail flags (including story progress flags `4096..5447`).
- **Retail Target-FP Damage Reduction, Special Arcana (`Arc Impulse`, `Dark Luceid`, `Exploder`, `Attachment`), & `#28 DEF Null` on Magic (Wave 22)**:
  - **Target-FP Damage Reduction (`0x21327C..0x2132B8`)**: `Wild3Battle.RetailFpDamageReduction` scales incoming
    physical and magic damage by `100 / (100 + target.Fp)` (`100%` at 0 FP down to `50%` at 100 FP) in
    `EnemyAttack` and `EnemyMagicAttack`.
  - **`#28 DEF Null` on Magic (`0x210558..0x210580`, `0x212B9C`)**: `#28 DEF Null` now zeroes target `MGR` on
    `PartyArcana`, `PartyExtension`, `PartyArcImpulse`, and `PartyDarkLuceid`.
  - **Special Arcana & Queued FP Defaults (`0x004DB580`, `0x00468950`)**: added retail `PartyArcImpulse` (Action #65,
    32 FP, `power = 3 * livingPartyCount`, Case 9 `0x209C20`), `PartyDarkLuceid` (Action #71, 32 FP, elemental
    resistance/null/absorb score, Case 6 `0x209460`), `PartyExploder` (Action #68, 64 FP, sacrifices caster HP,
    `0x21213C`), and `PartyAttachmentArcana` (Action #66, 24 FP, elemental imbue on ARM attacks, `0x213360`), and
    aligned `ExecuteQueuedRound` Protect/Shield/Fragile/Quick fallback FP costs to retail `8 / 8 / 6 / 8` FP.
- **Retail Distortion Barrier, Status Lock, Weaken, Vanish, Eraser, & Formation Chest Traps / Boss Drop Skip (Wave 23)**:
  - **`Distortion` Barrier (`Action #63`, `0x20A8D0..0x20A988`, `0x213F64..0x213FB8`)**: `PartyDistortionArcana` shields
    an ally with `MaxHp / 4` barrier HP (cannot overwrite an active barrier), absorbing incoming damage across
    `EnemyAttack`, `EnemyAttackAll`, and `EnemyMagicAttack`.
  - **`Status Lock` (`Action #59`, `0x20A880`), `Weaken` (`Action #57`, `0x20A240`), `Vanish` (`Action #53`, `0x2097A0`), & `Eraser` (`Action #43`, `0x20DA68`)**:
    added `PartyStatusLockArcana` (full non-KO status immunity), `PartyWeakenArcana` (overrides any elemental affinity to
    `Weak`), `PartyVanishArcana` (`casterFp + 10*weak - 5*(res/nul/abs)`, 0% on bosses), and full buff-clearing
    `PartyDispelArcana` / `PartyEraserAllyArcana`.
  - **`FormationTable` Chest Traps & Boss Drop Stage-1 Skip (`0x2328CC`, `0x2334A4`, `0x1FF3DC`)**: `Wild3Executable`
    exposes `FormationChestTrapMask` (`(b[3]>>5) | ((b[5]>>5)<<3)`) and `FormationChestTrapRate` (`(b[7]>>5)*25`), and
    `Wild3Battle.EvaluateOutcome` skips Stage 1 rare drops on boss formations (`0x1FF3DC`).
- **Retail `BTLMON.BIN` Vulnerability Table (`+0x66..+0x86`), `Curse`, `Requiem`, & `Synchronizer` (Wave 24)**:
  - **`BTLMON.BIN` Sub-Block 7 (`+0x66..+0x86`, `SCUS_972.03 0x2082E4..0x208638`)**: `Wild3MonsterArchive.DecodeStats`
    now decodes `UndeadRate` (`+0x66`, Requiem `0x20B900`, 100% on all 29 Undead monsters such as Bonedrake #14 and
    Gasher Skeleton #174), `EraserRate` (`+0x6A`), `GravRate` (`+0x6C`), `WeakenRate` (`+0x6E`), `CopyAbilityRate`
    (`+0x70`), `SynchronizerRate` (`+0x72`), `ExploderRate` (`+0x74`), `PickpocketRate` (`+0x76`), and `FallenRate`
    (`+0x86`), propagated through `Wild3Catalog.CreateEnemy` into `Wild3Enemy`.
  - **`Curse` (`Action #72`, `0x2082E4`), `Requiem` (`Action #60`, `0x20B890`), & `Synchronizer` (`Action #62`, `0x20E2B0`)**:
    added `PartyCurseArcana` (doubles target vulnerability percentages capped at `100%`), `PartyRequiemArcana` (instant
    defeat on Undead via `UndeadRate`), `PartySynchronizerArcana` (binds enemy to caster via `SynchronizerRate`), and
    wired `EffectiveVulnerability` into `PartyGravity`, `PartyWeakenArcana`, `PartyDispelArcana`, and `PartyExploder`.
- **Retail ARM Tune-Up (`0x004DD690`, `0x291D70`), Gatling WGT Cost (`0x222980`, `0x2EF6B0`), & Multi-Pellet Hit/Evade (`0x2040E0..0x204698`, `0x2128B4`) (Wave 25)**:
  - **ARM Tune-Up Column Order, `x10` Gella Costs, & Level-Up Persistence (`0x004DD690`, `0x291D70..0x293770`)**:
    fixed `Wild3ArmTuneUpEntry` column order so `Weight` (`+12`, `0..15`) and `Critical` (`+16`, tenths displayed
    `%d.%d`) match `SCUS_972.03`; `Wild3Executable.RetailArmUpgradeCost` multiplies table costs by `10` and applies
    item `#154` 50% discount (`0x18CF00`); `UpgradeArmStat` updates `ArmPower`/`ArmAim` (persisting across
    `ApplyLevelUp`) without mutating `RFX` on `Weight`; added retail single-stat `ResetArmStat` (`0x292938`); bumped
    `SaveVersion` to `23` to persist `CritLevel`/`ArmPower`/`ArmAim`.
  - **Gatling WGT FP Cost per Bullet (`0x222980`, `0x2EF6B0`)**: added `Wild3Battle.RetailGatlingFpPerBullet`
    (`20/25/25/30 - WeightLevel` for Virginia/Jet/Clive/Gallows), `RetailGatlingShotCount`, and `PartyRetailGatling`.
  - **Foot-Battle Hit/Evade & Drifter Multi-Pellet Scaling (`0x2040E0..0x204698`, `0x2128B4..0x2129C8`)**:
    `RetailHitPercent` (`0` at `EVA >= 999`, `100` at `EVA <= 0`, else `(AIM * 100) / EVA`), `RetailPelletCount`
    (`2/6/1/8`), and `RetailScalePelletDamage` (Virginia 1-hit `7/10`, Jet `hits/6`, Gallows `hits/8`) wired into
    `PartyAttack` (`LastAttackHitsLanded`), while `EnemyAttack` uses `0x204488` + 3% dodge floor (`rand() % 100 < 97`)
    in foot/horseback battles and `0x214DF8` (`rand() % 1000 < 900 + AIM - EVA`) in Sandcraft/Lombardia battles.
- **Retail Buff/Debuff Durations (`0x206A80`/`0x206B90`), `Permanence`, `Familiar`, `Devastate`, `Lucky`, `Sleep`, & Elemental Counter-Buffs (Wave 26)**:
  - **Luck-Scaled Buff/Debuff Turn Durations (`0x206A80`, `0x206B90`)**: added `Wild3Battle.RetailBuffDuration`
    (3..6 turns, longer with higher Luck) and `RetailDebuffDuration` (3..6 turns, shorter with higher Luck).
  - **`Permanence` (`Action #67`, 48 FP, `0x20AA54`, `0x205718`)**: `PartyPermanenceArcana` locks active buffs against
    `TickBuffDurations` decay until KO or `PartyEraserAllyArcana`.
  - **`Familiar` (`Action #52`, 64 FP, Case 4 `0x208AF0`/`0x209190`)**: `RetailFamiliarHitCount` rolls diminishing-odds
    hit chains over `cap = 60 + luckTier * 10`, each hit dealing `((MAG * 2 - MGR) / 8) * (80..119) / 100`.
  - **`Devastate` (`#34`, 20 FP, Power 4), `Lucky` (`#49`, 18 FP, `+1` Luck tier), `Sleep` (`#42`, 32 FP, guaranteed
    all-pellet hit at `0x2041C8`), & `Valiant` clearing `Hyper` (`0x20AA50`)**: added `PartyDevastateArcana`,
    `PartyLuckUpArcana`, `PartySleepArcana`, and cleared `_hyper` on `PartyValiantBuffArcana`.
  - **Elemental Null (`+50%`, `9980`) & Absorb (`+100%`, `9981`) Physical Counter-Buffs (`0x213670..0x2136C4`,
    `0x213BE8..0x213C2C`)**: `RecordElementalNullCounter` / `RecordElementalAbsorbCounter` (auto-triggered on rank 4+
    Elemental Ward nullification) boost physical ARM damage for `RetailBuffDuration` turns.
- **Retail `BTLMON.BIN` Debuff & Status Vulnerability Table (`+0x58..+0x8C`) & Exact Remedy Mapping (`0x1E20E3..0x1E2350`) (Wave 27)**:
  - **Complete `BTLMON.BIN` Sub-Block 7 Debuff & Status Rates (`0x20AAE8..0x20B788`)**: `Wild3MonsterArchive.DecodeStats`
    now decodes all 7 debuff rates (`+0x58..+0x64`: `AttDown/DefDown/MagDown/MgrDown/AimDown/EvaDown/RfxDown`) and all 9
    status ailment rates (`+0x78..+0x8C`: `Disease/Poison/Sleep/Paralysis/Confusion/Glass/Bronze/Amnesia/Misery`),
    propagated via `Wild3Catalog.CreateEnemy` into `Wild3Enemy` (e.g. Ragu O Ragla `#397` is `0%` immune across all
    debuffs/statuses while Hobgob Boss `#102` is `50%` debuff / `25%` status).
  - **Debuff Arcana Vulnerability Gates (`0x207E1C..0x208084`)**: `PartyFragileArcana`, `PartyFeebleMindArcana`,
    `PartySlowArcana`, `PartyAttDownArcana`, and `PartyMagDownArcana` roll against `EffectiveVulnerability` (doubled by
    Curse), and `AttackHalved`/`MagicHalved` halve enemy `ATT`/`MAG` in `EnemyAttack`/`EnemyMagicAttack`.
  - **Exact Retail Remedy Items (`0x1E20E3..0x1E2350`, `0x00468950 #155..#165`)**: added `Wild3Status.Bronze` and
    fixed `Wild3World.ResolveStatusCureMask`, `CureBestStatusOutOfBattle`, `SelectBestMysticItem`, and
    `PartyCureBestStatusItem` so `PeppyAcorn` cures `Misery`, `BreathMint` cures `Sleep`, `SeedPowder` cures `Glass`,
    `Magicleanser` cures `Bronze`, and `HolyRoot` cures all non-Fallen ailments.
- **Retail 8-Element `BTLMON.BIN` / Arcana / Gem / Ward Parity, `Sacred Blood` Cure Tiers, & Hit/Counter Preconditions (Wave 28)**:
  - **Exact 8-Element System (`0x00201450`, `0x00202A10..0x00202F60`)**: added `Wild3Element.Ice` (`0x02`) and
    `Wild3Element.Thunder` (`0x20`), extended `Wild3ElementAffinities`, and corrected `Wild3MonsterArchive.DecodeStats`
    to read all eight `BTLMON.BIN` `+0x48..+0x56` halfwords in exact retail order (`+0x48 Fire`, `+0x4A Ice`,
    `+0x4C Earth`, `+0x4E Wind`, `+0x50 Water`, `+0x52 Thunder`, `+0x54 Light`, `+0x56 Dark` — fixing Armordrake
    Wind-weak/Earth-resist, Pillbug Ice-weak, and Leprechaun Thunder-null). Corrected `Refrigerate` (`Ice`),
    `Pressure` (`Water`), `Petrify` (`Earth`), `Inspire` (`Thunder`), `IceGem`/`ThunderGem`, and `Lolithia` (`Ice`).
  - **All 18 Individual Ward Personal Skills (`#0..#9` Status Wards, `#13..#20` Elemental Wards, `0x004DDBF0`)**: added
    to `Wild3PersonalSkill`, `Wild3PartyMember`, `RespecPersonalSkills`, and `SaveVersion = 24`; fixed
    `RetailStatusSusceptibility` to exact retail `#10 Inoculation` (`Poison/Disease/Misery/Amnesia`) vs `#11 Focus`
    (`Confusion/Fallen/Bronze/Paralysis/Glass/Sleep`) + individual ward + `#12 Total Ward`; wired `#13..#20` into
    `EnemyMagicAttack` and `RetailPartyFallenChance` (`0x002099BC`).
  - **`Sacred Blood` FP Cure Tiers (`0x0020A330`, `0x0020F960`), Hit/Evade Bypass (`0x002041BC`), Glass Shatter (`0x00214068`),
    `#23 Counter` Preconditions (`0x0021431C`), & `BattleScene` Turn Order**: `Sacred Blood` cures primary ailments at
    `FP >= 25` and all 9 ailments at `FP >= 50`; `Glass`/`Bronze` bypass evasion; `Glass` shatters on hit at `3/32`;
    `#23 Counter` is blocked by `Paralysis/Glass/Sleep/Confusion/Bronze` or Sandcraft; `BattleScene.StartAnimatedRoundExecution`
    now orders round steps directly from `Wild3Battle.GetTurnOrder()`.
- **Retail Status Ward Indices (`#0..#9`), Medium Table (`0x004DD5C0`), Effective Max HP / KO Penalty, FP Gain Rules, & Per-Drifter PS Bonus EXP (Wave 29)**:
  - **Exact 10 Status Ward PS Indices (`0x004DDBF0`, `0x002E4F94`, `0x002DFB88`)**: fixed all 10 `#0..#9` mappings
    in `Wild3World.PersonalSkillRecordIndex` (`#0 Poison/Moonstone`, `#1 Disease/Hazel Sprig`, `#2 Paralysis/Blue Bracer`,
    `#3 Confusion/Clear Chime`, `#4 Amnesia/Memo Pen`, `#5 Misery/Heart Leaf`, `#6 Sleep/Alarm Clock`,
    `#7 Glass/Soul Feather`, `#8 Bronze/Holy Ankh`, `#9 Fallen/Holy Grail`).
  - **Guardian Medium Mapping (`0x004DD5C0`, `0x002E20D0`) & Effective Max HP (`0x0018DD90..0x0018DEEC`)**: fixed
    swapped Raftina (`table #8`: `+25% MAG / +50% MGR / +10% HP`) and Zephyr (`table #10`: `+50% DEF / +25% EVA / +50% HP`),
    added awakened Medium tier (`+13` via `awakenedMediumMask`), and added `Wild3World.RetailEffectiveMaxHp`
    implementing Medium `byte 7` HP%, iterative `-20%` KO Max HP penalty (`KoCount`, persisted in `SaveVersion = 25`,
    cleared by `Nectar` `0x0020EF60` and `RestAtInn` `0x001B5320`), and `CorpseRing` (`#146`, forces `1 HP`).
  - **Retail FP Gain Rules (`0x001FDB0C..0x001FDC04`)**: `Glass` (`+10006`) and `Bronze` (`+10009 == 5`) block all FP
    gain; `Misery` (`+10004`) clamps any positive FP gain to `1`; `#38 FP Plus`, `#42 Restoration`, and `#41 Regeneration`
    log Personal Skill activations (`0x0023F7B0` -> `0x00185D70`).
  - **Per-Drifter PS Bonus EXP, Lucky Card (`+1.0x`), Gella Card + Gella Boost (`4x`), Battle-End Status Persistence, & KO Revival (`0x00200070`, `0x00233E80..0x00234280`)**:
    added `Wild3Battle.RecordPersonalSkillActivation` / `GetBonusTenths` (`+0.1x` per PS activation, cap `99`), updated
    `RetailExpMultiplierTenths` to add `+10` tenths (`+1.0x`) for Lucky Card (`0x002341B4`), applied Gella Card before
    `#50 Gella Boost` (`4x` combined), updated `ClearBattleOnlyStatuses` to clear all 6 battle-only statuses
    (`Sleep/Confusion/Paralysis/Glass/Bronze/Fallen`) while preserving only `Amnesia/Disease/Poison/Misery`, and revived
    KO'd Drifters to `1 HP` with `KoCount++` at victory (`0x00234218`, `0x0018E3C0`).

- **Retail Event VM Global Hooks (`0x002EBEB0`), All 11 `OpSubsystem` Menus (`0x1770A0`), `OpWait` Sync Modes (`0x173F60`), & Cutscene Battle Actions (`0x177250`/`0x1772E0`) (Event VM Hooks & Subsystems)**:
  - **Global Stage Hook Table (`0x002EBEB0`, 177 hooks `2001..2177`)**: implemented retail hooks in `Wild3EventVm` & `Wild3World` —
    `2128` (`0x1B7CA0`, 62 calls) & `2139` (`0x1BA640`) 99-cap multi-item stack grant writing `V[9]=1/0` (replacing erroneous control lock),
    `2129` (`0x1B7D50`, 199 calls) key-item (`0x800C`, `Flags1 & 0x40`) vs normal item (`0x800B`) fanfare SFX,
    `2038` (`0x1A82B0`, 74 calls) & `2047` (`0x1A8BF0`, 34 calls) 4-slot party roster & leader set/get,
    `2119` (`0x1B6FE0`) & `2174` (`0x1C3A50`) field leader switch,
    `2043` (`0x1A88F0`, 48 calls) `V[1]=MapSlice` & `2118` (`0x1B6FC0`, 56 calls) `V[107]=StageModule`,
    `2106` (`0x1B52C0`, 45 calls) full party rest restore & `2117` (`0x1B6F90`, 23 calls) forced Luck re-roll using the exact 3×5×7 Luck transition table (`0x002E9D40`, `0x18C600`),
    `2125` (`0x1B7920`) Sandcraft/Lombardia mount query, `2063` (`0x1AB270`) clock query, and
    `2131` (`0x1B7E00` -> `0x172820`, 23 calls) 50-tick `V[104]` (`0x80B`) & 100-tick Secret Garden `V[103]` (`0x740`) advance.
  - **All 11 Retail `OpSubsystem` (`0x21`, `0x1770A0`, `0x004DA090`) Menus**: mapped `0` Name Entry, `1` Secret Garden, `2` Save/Load Memory Card, `3` Shop, `4` Music Box/Sound Test, `5` ARM Meister Tune-Up, `6` Sandcraft Parts, `7` Guardian Lord Medium Vitalize, `8` Gunner's Heaven Arena, `9` Train/Station Travel, and `10` EX File/Clear Save, and paused script execution while any scripted overlay is open.
  - **`OpWait` (`0x0D`, `0x173F60`) & Cutscene Battle Actions (`0x22`/`0x23`, `0x177250`/`0x1772E0`)**: wired `-10` (`0x119B20`, 2,218 calls) all-actor path sync, `-13` (`0x119C90`) single-actor path sync, `-8` (`0x17415C`) `V[arg]!=0` sync, and `-14` timed wait; fixed `0x22`/`0x23` so scripted in-cutscene battle action demos (Clive Lock On `#389`, Lombardia `#117`, etc.) emit cutscene effects instead of launching random battles or corrupting `ActiveLeaderIndex`; guarded headless viewport texture capture in `StageScene.StartBattleOverlay`.

- **Complete 60-byte Retail Battle Action Table (`0x00468950`), Monster Action Execution, & 48-Arcana Medium Roster (`0x004DDB90`)**:
  - **Full `Wild3ActionRecord` Decoding (`0x00468950`)**: now reads `ActionSubKind` (`+0x0A`, fixing monster magic spells where Category `+0x0C == 2` previously forced every monster spell onto physical `EnemyAttack`), `BuffBits` (`+0x10`), `DebuffBits` (`+0x12`), `StatusBits` (`+0x14` odd infliction bits: Amnesia/Disease/Poison/Sleep/Misery/Paralysis/Glass/Confusion), `SpecialStatusBits` (`+0x16`: Fallen/Bronze), and `TargetScope` (`+0x1E`: Single Ally `0`, Single Enemy `1`, All Enemies `3/5`, All Allies `4/7`, Self `6`).
  - **Retail Monster Action Execution (`Wild3Battle.EnemyTakeTurn`)**: routes every `BTLMON.BIN` `ActionId` through `ExecuteRetailEnemyAction` — applying elemental magic (`PrimaryElementOf(ElementBits)`) against all 8 Elemental Wards (`#13..#20`, `#21`), AoE across all living party members (`TargetScope 3/5/0xF`), 10-status infliction (`InflictStatusMask` gated by Status Wards `#0..#12` / `Status Lock` / Gear immunity), enemy HP drain (`Flags0 & 0x80`), enemy self-heal/self-buffs (`TargetScope 0/4/6/7`), and party debuffs (`DebuffBits`).
  - **All 48 Distinct Retail Guardian Medium Arcana (`0x004DDB90`, `#25..#72`) & Raftina/Zephyr Summon/Arcana Mapping (`0x002E20D3`)**: fixed swapped Raftina (`3` -> Love, table `#8`, Summon `#18` Sacred Blood, Arcana `#57..#60`) and Zephyr (`5` -> Hope, table `#10`, Summon `#20` Phantasmic Heart, Arcana `#65..#68`) in `Wild3Catalog`; expanded `Wild3ArcanaKind`, `Wild3Catalog.ArcanaActionId`, `Wild3Catalog.ResolveMediumArcana` (1-to-1 with `SCUS_972.03` across all 12 Mediums and verified against `executable.Actions[id].FpMin/FpMax`), and `Wild3Battle.ExecuteArcanaSpell` (adding `PartyMagnarizeArcana`, `PartyCopyAbilityArcana`, `PartyRandomizerArcana`, `PartyResetArcana` and wiring all 48 spells).

- **All 11 Dedicated Retail `OpSubsystem` (`0x21`) Overlays, Retail `V[0..9]` Contracts, PSS Movie Table (`0x002B498C`), Global Hooks, & Battle-to-Script Result Contract**:
  - **All 11/11 Dedicated Retail `OpSubsystem` Overlays (`StageScene.Subsystems.cs`, `StageScene.NameEntry.cs`, `_shopPanel`)**:
    - `0` Enter Name (`0x2296FC`), `1` Retail 8-bed/8-crop Secret Garden (`0x272160`, writes `V[1]=99` on close to exit Stage 12 `0x8F9E0`), `2` Memory Card Save/Load (`0x28DF68`, `V[1]==0` Save / `1` Load), `3` Town Item Shop (`0x002F1FF0`) & Black Market (`0x002F2010`, `V[2]==1`), `4` Rolling Stone Music Box (`0x27761C`), `5` ARM Meister Tune-Up (`0x292538`, `0x004DD690` indexed by `m.Drifter`), `6` 40-part Sandcraft Parts Research (`V[1]==0`) & Equip (`V[1]==1`) (`0x295330`), `7` Guardian Lord Medium Vitalize (`0x29D91C`, sets Golden Medium flags `1976+a`/`1976+b` for the `+13` stat tier and writes `V[1]=99` on close to exit Stage 16 `0xD5744`), `8` Gunner's Heaven Arena (`0x29DC80..0x29DFCC`: Novice 2000G, Journeyman 5000G/Flag 608, Master 10000G/Flag 606 with 50% item `#154` discount, writing `V[9]=league|99` and `V[8]=fee`), `9` Filgaia 6-Station Train Network (`0x29E640..0x29EA0C`, writing `V[2]=dest`, `V[3]=fare`, `V[9]=99|98`), and `10` EX File (`0x2A7504`).
  - **17-Entry Scripted PSS Movie Table (`SCUS_972.03 0x002B498C`, stride 12) & Global Stage Hooks**:
    - Decoded `Wild3Executable.ScriptMovies` (`open01..open12`, `stop01..stop04`, `end001`) indexed by Hook `2103` (`0x001B40C0`, 65 calls across all 78 stages, `V[0] - 81`), resolved via `RetailContent.ResolveScriptMovie`.
    - Wired global hooks `2013`/`2015` (Camera Save/Restore, 75 calls), `2045` (Actor PS2 position query -> `V[12..14]`, `V[0]`), `2050` (Camera follow actor + offset, 68 calls), `2081` (Active field tool -> `V[0]`), `2093`/`2094` (Actor animation ID & active flag -> `V[0]`, 68 calls), and `2103` (Scripted PSS movie playback).
  - **Retail Battle-to-Script Result Contract & Multi-Form Boss Wiring**:
    - `Wild3EventVm.OpEffectBattle` (`0x1769A4`) sets `Flag[2043]=1` when `mode != 255` and supports `arena == 9999` (`RandomBattleMap`).
    - `Wild3World.ApplyRetailBattleOutcome` & `StageScene.StartBattleOverlay` write `Flag[2045]=1`, `V[108]=99` (Victory) or `1` (Escape/Defeat), `V[101]=turns`, `V[40]++`, `V[109]=0` (`0x233520..0x233558`, `0x232E24`, `0x232E84`, `0x233CD4`, `0x244320`), and handle Gunner's Heaven Arena (`Flag[645] != 0`, `0x232E14`) non-fatal defeat/escape + party restore.
    - Wired `RetailContent.LoadMonsterForms` (`DecodeAllForms`) and `_content.Executable` into `Wild3Catalog.CreateEnemy`, `Wild3Host.StartBattle`, and `BattleScene` so every spawned multi-form boss carries all of its retail `BTLMON.BIN` forms (`0..3`).

- **Retail 88-Entry Filgaia World Map Directory (`0x002F0860`), Slice 204 Coordinates (`0x001C3D70`), 12 Field Tools (`0x002D6478`), & Live Multi-Form Boss Transitions (`0x00243940`)**:
  - **88-Entry Filgaia World Map Directory & Slice 204 `(X, Y, Z)` Pin Coordinates**: decoded all 88 retail locations across 4 categories (18 Towns/Stations, 34 Dungeons/Ruins, 20 Millennium Puzzles, 16 Telepath Towers) from `SCUS_972.03 0x002F0860` (`Wild3Executable.WorldMapDirectory`) and joined every `MapPinId` (`0/88` mismatches) with its exact PS2 Filgaia world coordinates (`0..25600`) in `STG/STGMAP.BIN` Slice 204 Block 2 (`Wild3Map.ResolveWorldMapPins`), wired into `StageScene`'s World Map overlay & Radar Search (`PingFilgaiaSearch`).
  - **12 Retail Field Tools (`0x002D6478`) & Global Stage Hooks `2068`/`2081`/`2096`/`2100`/`2108`/`2173`**: decoded all 12 retail Field Tool names (`Tindercrest`..`Kramer Dolls`) in `Wild3Executable.FieldToolNames`, indexed `Wild3World.ActiveTool` by `ActiveLeaderDrifterId`, updated Hook `2081` to emit retail tool IDs `0..11`, and wired Hooks `2068` (facing angle), `2096` (drifter/actor anim ID), `2100` (visibility/collision bit), `2108` (explicit retail no-op), and `2173` (actor movement query).
  - **Live Multi-Form Boss Transitions (`0x00243940`/`0x00247F58`/`0x0024A864`) & Camp Page 2 8-Bed Garden Sync**: `Wild3Enemy.TransformToForm` now reloads affinities, weaknesses, and resistances (`0x0016F8C0`); `Wild3Battle` automatically executes retail boss HP-threshold phase shifts (`<50%` Form 0->1, `<25%` Form 1->2) and action-triggered form switches (`#400/#426/#427/#428/#449` and `#724/#334` `xori 1` shell toggles), surfaced with `FORM N!` HUD popups in `BattleScene`; `StageScene` Camp Page 2 now displays and advances the retail 8-bed Secret Garden (`0x002F0EF0`).

- **Stage 0 Filgaia Overworld `Op 0x10` Landmark Warps, 16 Telepath Tower `Op 0x1C` Formations (`129..144`), & The Abyss Stage 52 (`Slice 357`, Arena `63`)**:
  - **`Wild3EventVm.InspectEntryTarget` & `ExtractBranchTargets` Origin Fix**: fixed a latent origin-offset bug in `Wild3EventVm.CollectStageHooks` (and applied the exact `target - prog.Origin` conversion in `InspectEntryTarget`) so reachable Event VM branch/call walks follow PS2 `0x007xxxxx` targets cleanly across all 78 stages.
  - **All 88 Filgaia Overworld Entry Actions (`Wild3Map.ResolveWorldMapPins(executable, eventData)`)**: decodes `Op 0x10` stage/slice/spawn warps directly from `STG/STGEVTD.BIN` Stage 0 for all 71+ enterable Towns, Stations, Dungeons, and Millennium Puzzles (`Baskar Colony 2:160`, `Boot Hill 3:915`, `Jolly Roger 7:944`, `Gunner's Heaven 10:816`, `The Secret Garden 12:364`, `Gob's Hideout 14:19`, etc.) and decodes all 16 Telepath Tower `Op 0x1C` battle formations (`129..144`, Arenas `28/30/31/32/65`); wired into `StageScene.TravelToWorldMapPin` and `StartTelepathTowerBattle(0..15)` (replacing the synthetic `150 + idx*12` placeholder).
  - **Multi-Group Block 4 `EncounterFormations` & Retail Abyss Floors (`Stage 52`, `Slice 357`, Arena `63`)**: extended `Wild3Map.EncounterFormations(slice, groupIndex)` to index all 16 Block 4 encounter group pointers (`0x1F6ED0`/`0x1F6D90`) and wired `StageScene.StartAbyssFloorBattle(1..100)` to draw from Slice 357's 4 retail depth-tier encounter groups (`F1..9`, `F11..29`, `F31..59`, `F61..99`) plus Stage 52's retail milestone boss formations in Arena `63` (F10 `Ephrem Zein #91`, F30 `3x Luranaire Zein #92`, F60 `4x Zaverga Zein #93`, F100 `Ragu O Ragla #94`/`#95`).

- **LZSS Stage Texture Decoder, `16×16` `STG/STGOUT.BIN` Filgaia Overworld Terrain, & Native `wol-engine` Audio/Combat Wiring**:
  - **Stage Texture Decoder (`Wild3PackedBlock.TryExpand`, `Wild3Map.TryReadStageTexturePixels`)**: unified `DecodeStageTextures` and `DecodeStageTexturesByIndex` to expand LZSS-compressed 8bpp stage textures (`outmap.bin` slice 0 `tex[0..36]`, `49/49` decoded), support `1024×512` (`0x80000`) sheets (slices `377/384/387/391/393`), and preserve sector-padded trailing blocks (`19,959/20,044` textures across all 962 slices).
  - **True `16×16` Planet Filgaia Overworld Terrain (`Wild3FieldModelArchive.DecodeOutTileWithMaterials`, `RetailContent.BuildRetailOverworldTerrainMesh`)**: decodes all `256/256` `STG/STGOUT.BIN` Filgaia world tiles (`1,331` material parts, `113,364` tris) with sub-block 0 texture remaps paired against `STG/STGMAP.BIN` slice `902`'s sunlit terrain bank, streaming a grounded `3×3` patch in `StageScene` Overworld and Overworld `BattleScene` encounters (preserving `BTL/BTLDMED.BIN` `FightOnMap` for dungeon/boss arenas).
  - **Retail Event VM Global Stage Hooks Wave 2 (`SCUS_972.03 0x002EBEB0`, 16 hooks / 399 call sites across 68+ stages)**: implemented `2003` (`0x1A44C0` camera snap), `2004` (`0x1A46D0` shortest signed PS2 angle delta `[-2048..2048]`), `2022`/`2023` (`0x1A6260`/`0x1A6510` absolute & relative cutscene camera Eye/LookAt), `2024` (`0x1A67C0` camera focus on actor/party), `2040`/`2041` (`0x1A8830`/`0x1A8840` cutscene lock/pause flags), `2069` (`0x1AB690` actor Y offset `V[2] * 0.05f`), `2091` (`0x1B1280` actor position/rotation copy), `2092` (`0x1B1350` stage motion register `0x66460C`), `2095` (`0x1B1420` player/actor position swap), `2110` (`0x1B5420` clear `V[20..29]`), `2114` (`0x1B4200` scripted PSS movie `V[0]-81` companion to `2103`), `2116` (`0x1B6F20` field tool/transition reset), `2141` (`0x1BA710` return spawn point save with `V[4]*PI/2048`), and `2148` (`0x1BBA30` actor shadow bit `0x4000`), wired to live 3D presentation in `StageScene.Cutscene.cs` and verified in `StageContracts.cs`.
  - **Native `wol-engine` `AudioDirector` & `CommandExecutor` Wiring**: registered `AudioDirector` autoload in `project.godot`, removed all raw `AudioStreamPlayer` fields across `TitleSequence`, `StageScene`, and `BattleScene` (enforced by `BoundaryContracts`), wired `AudioDirector` + `SceneManager` into `Wild3Host`, routed `BattleScene.ExecuteFullPartyRound` through `wol-engine`'s `CommandExecutor<Wild3Battle, Wild3BattleRoundAction>`, cleaned `RetailContent._ExitTree()` caches, kept `_fadeRect` below Camp/Shop/WorldMap/Puzzle/Subsystem menus, and flushed in-progress script fades in `StageScene.AdvanceEvent()`.
  - **Retail Event VM Global Stage Hooks Wave 3 & Godot-Free Timed Hook Runner (`SCUS_972.03 0x002EBEB0`, 36 hooks pushing coverage to 101/143 distinct hooks & >90% of all disc calls)**:
    - Added `Wild3EventVm.TickActiveHooks(IWildArmsHost)` (driven at 60Hz from `StageScene.Cutscene.cs`) and `OpWait` (`0x0D`) sync modes `-9` (`!HasActiveSceneTint`) and `-11` (`!HasBlockingTimedHook`).
    - Implemented **14 multi-frame timed hooks**: `2019` (40 calls / 40 stages — treasure chest lid opening + creak SFX `0x00010080` & `V[0]=1/0` guard), `2039` (29 calls — actor X/Y/Z axis rotation with CW/CCW/shortest & relative `0x7000`), `2049` (14 calls — screen fade overlay toggle), `2062` (34 calls — actor alpha fade), `2073` (21 calls — scene fog/ambient RGB interpolation), `2113` (12 calls — vignette/flash fade-in/hold/fade-out + cancel), `2115` (42 calls / 21 stages — destructible object shatter + SFX `0x4041` + optional drop reveal & `Flag1`), `2120` (13 calls — repeating/delayed SFX scheduler), `2122` (10 calls — sinusoidal camera focal zoom), `2126` (10 calls — sinusoidal camera target glide to actor), `2127` (10 calls — exponential camera target ease-back to player), `2134` (12 calls — timed actor RGB tint interpolation), `2152` (10 calls — actor Y bounce drop), and `2154` (12 calls — actor alpha fade-out & despawn).
    - Implemented **22 synchronous hooks** (plus VM-side state mirroring for `2013`/`2015`): `2012` (copy active camera Eye), `2016` (timed/instant saved camera restore), `2032` & `2085` (party/mount 12-bit & `/1000` actor scales), `2037` (camera quake + rumble SFX `0x4008`), `2046` (8-way octant facing snap), `2053` (ladder/elevator Y bounds & camera tracking), `2054` (camera vertical FOV in hundredths of a degree), `2055`/`2056`/`2064` (variable bit-test `-> V[9]`, bit-set, bit-clear), `2060` (actor anim speed/frame/bit 2), `2066` (inclusive random `[V[2]..V[3]]`), `2086` (reset actor to initial spawn), `2090` (scale all stage actor positions), `2124`/`2140`/`2163`/`2169` (dismiss active field tools/projectiles), `2135` (actor or field `9999` RGB tint query), `2157` (actor flag words `0..3` bit set/clear), `2158` (party bit 1), `2161` (camera rotation query in PS2 units), and `2164` (stop stage SFX), all verified in `tests/StageContracts.cs`.
  - **Retail Event VM Global Stage Hooks Wave 4 — 100% Global Hook Coverage (`143/143` distinct disc hooks, `2,691/2,691` calls across all 78 stages)**:
    - Implemented all **46** remaining global stage hooks (including `2105`, `2149`, `2160`, `2165`, `2166`, `2176` — 156 total global hooks in `Wild3EventVm`) (plus VM-side state mirroring for `2005`/`2021`/`2045`/`2048`/`2050`/`2104`):
      - **Sync (10)**: `2067` (update actor 9-short trigger box), `2072` (31 calls — query actor world position into `V[V[2..4]]`), `2084` (actor per-mesh render flags bits `0..1`), `2102` (slice texture U/V scroll offset `V[2]<<4`), `2123`/`2138` (player interaction/proximity check `-> V[0]=1/0`), `2143` (reset transient visual overlays), `2144`/`2145` (BGM/voice stream cue start & stop), and `2170` (restore stage default fog/ambient color).
      - **Timed (30)**: `2007`/`2008` (curve interpolators), `2011` (focal length interpolation), `2018` (actor Euler axis rotation), `2027`/`2028` (directional light vector & RGB interpolation), `2034`/`2036`/`2097`/`2111` (weather/climb/viewport controllers), `2058`/`2059`/`2146`/`2151` (linear/spline/docking actor moves), `2071`/`2074`/`2075`/`2150`/`2153`/`2156` (dungeon puzzle/orbital/pushable/switch controllers), `2076` (parabolic player jump arc), `2079`/`2159`/`2162` (screen flash/blur/wash pulses), `2099` (actor tremor), `2132` (delayed event script launcher wired into `StageScene.Cutscene.cs`), `2136` (multi-actor puzzle monitor zeroing `V[1..8]`), `2137` (timed 3-axis actor scale interpolation), `2147` (actor blink), and `2155` (one-shot actor animation gating retail Flag `0x575`).
    - Added `Wild3EventVm.IsGlobalHookImplemented` and a permanent disc-wide contract in `tests/StageContracts.cs` asserting that **100%** of global stage hooks (`>= 2000`) referenced across all 78 stages of `STG/STGEVTD.BIN` are implemented.

  - **Retail Field Tool & Key Item `V[125]` (`0x0066B464`) / `EventFlags` (`+0x14`) Trigger Dispatch (`SCUS_972.03 0x138154..0x230D68`)**:
    - Decoded all 6 retail `Header[1] +0x14` (`EventFlags`) trigger bitmasks on `Wild3StageActorDef`: `0x0002` projectile/hit tools (`Tindercrest 0`, `Galecrest 1`, `Boomerang 3`, `Bomb 6`, `Grappling Hook 8`, `Freezer Doll 9`, thrown crate `100`), `0x0004` Key Items/Duplicator (`0x2255E0`, e.g. `Duplicator #26`, `Name Tag #35`, `Ark Scepter #128`), `0x0010` grapple posts, `0x0020` `Changecrest 2` gems/crystals (`0x230018`), `0x0140` `Mighty Gloves 7` lift/carry (`0x135174`/`0x1389EC`), `0x0400` `Kramer Dolls 11` sonic wave (`0x138158`), and `0x1000` `Radical Sneakers 5` dash ram (`0x138960`).
    - Wired `Wild3EventPoint.IsHitByRay`, `StageScene.StartTouchedEvent` (`V[125] = 10` on Circle/contact, `0x178508`, fixing 89 scripts that previously saw `V[125] == 0`), `StageScene.UseFieldTool()` (replacing the synthetic puzzle counter with real retail `Wild3EventVm` script execution across all 78 stages), and `StageScene.UseFieldKeyItem(itemId)`, verified live on `d01.bin` (Tindercrest) and `t01.bin` (Duplicator `#26`).

  - **Progression-Critical `STG/STGEVTP.BIN` Local Stage Hooks Wave 1 (`StageScene.HandleLocalStageHook`)**:
    - Scoped all local hooks (`hook < 2000`) strictly per stage module so local IDs never collide across stages (preventing `d02`/`d05d`/`d15` from triggering `d50.bin` Character Selection or storm clouds).
    - Implemented 16 progression-critical branched local hooks across 12 stages (`t12.bin` #1/#2 8-bed Secret Garden bloom checks, `outmap.bin` #29 Nidhogg Flag 31/3631/3660 gate, `d03.bin` #10 Shrine of Repose crystal state + SFX `0x4027`, `d04.bin` #17 Flag 381 gate, `d06` #4 / `d11` #6 / `d12` #6 / `d15` #7 / `d23` #19 / `d25` #5 / `d26` #3 `0x00664590` carry/mount state query, `d15.bin` #5 actor state read into `V[V[1]]`, `d20.bin` #22 30-bit puzzle bitmask on `V[20] -> ACC`, `d28.bin` #18 `0x006647DC` active dash/tool check, and `d30.bin` #18 party slot active check).

  - **Progression-Critical `STG/STGEVTP.BIN` Local Stage Hooks Wave 2 (44 Synchronous Retail Hooks Across 22 Stages)**:
    - Added the retail 64×64 (4096-cell) Filgaia World Map exploration bitfield (`0x66A9D0`, `Wild3World.MarkWorldMapCellExplored` / `WorldMapExplorationPercent`), script party-roster mutations (`RemoveFromScriptPartyRoster`, `SetScriptPartySlot`, `CompactScriptPartyRoster`), `CountEquippedMediums()`, and `Wild3EventVm.BattleStageParam` (`0x576690`).
    - Implemented 12 Wave 3 retail local stage hooks (`outmap.bin` #22 17-entry Filgaia warp coordinate table `V[117..119]`, `t03.bin` #13 Flag 626 solo-Virginia toggle, `d01.bin` #3 & `d04.bin` #12 prologue focus setup, `d09.bin` #21/#22/#27 & `d14.bin` #9/#10 actor/player facing & `V[20..27]` clear, `d17.bin` #11 switch tracker, and `d20.bin` #25/#58 actor state toggle & pause check) plus 11 additional synchronous Wave 2 hooks (`d17.bin` #2/#19..#23, `d32.bin` #7/#9/#10, `d33.bin` #2, `d40.bin` #2) and `SaveVersion 27` persistence for the 4096-cell map bitfield & script party roster.
    - Implemented 44 synchronous `STG/STGEVTP.BIN` local hooks: `outmap.bin` (#9 play-time/story-flag gate `Flag[1905]`, #17 `rand()%4`, #20 random Filgaia coords `[5600..19999]`, #35 `StageSlice`, #40/#41 landmark XZ proximity), solo-Virginia town-split/restore toggles (`t02.bin` #14 Flag 2170, `t03.bin` #11 Flag 623, `t04.bin` #4 Flag 2293, `t13.bin` #2 Flag 2602), `t04.bin` #1 party remove & #3 4096-cell Filgaia map completion %, `t07.bin` #1 item #139 count / #2 Sandcraft dock rect / #3 party `<4` check, `d05d.bin` #31 solo Jet, `d07.bin` #9 leader switch & #13 Flag 48/50 gate, `d18.bin` #26/#27 party split & Gallows restore, `d27.bin` #8 equipped Medium count, `d32.bin` #18/#19/#27/#28 split-party roster & `0x66460C` read, `d40.bin` #11/#13 Abyss depth-slice & pause-flag checks, plus `d03` (#23/#26/#27/#36), `d06` (#31), `d09` (#23/#31), `d12` (#18), `d13` (#33/#34), `d14` (#11), `d20` (#39/#40/#41/#43), `d22` (#10), `d23` (#3), `d24` (#10), `d26` (#8), `d28` (#20), and `d31` (#8).

  - **Progression-Critical `STG/STGEVTP.BIN` Local Stage Hooks Wave 4 (21 Retail Hooks Across 13 Stages — 72.6% Overall / 81.8% Gameplay Branched Coverage)**:
    - Added `Wild3EventVm.CurrentEventIndex`, `SetEventPauseFlag`, and `CompareImageStrings` (`SCUS_972.03 0x284DE8` `strcmp` over `Wild3EventImage.EventBytes`).
    - Implemented 21 retail `STG/STGEVTP.BIN` hooks: `outmap.bin` (#8/#15 cutscene sync, #11/#23 overworld arrival/reposition marking `V[1]=1` to exit wait loops, #19 Lombardia active-flight check `0x6682F8 -> V[0]`), `t03.bin` (#2 shortest signed 12-bit PS2 yaw delta `[-2048..2048] -> ACC`), `d01.bin` (#8) & `d24.bin` (#2) & `d34.bin` (#7, with `ps2Y < -350` guard) player field motion state byte (`328(player) -> ACC`), `d02.bin` (#3/#5 Ruin of Memories laser/switch SFX `0x10194`, #23 switch deactivate), `d11.bin` (#4) & `d23.bin` (#4) shifted actor trigger-box overlap check (`0x1F05A0 -> ACC`), `d15.bin` (#1 prop transform snap, #4 actor state setter paired with #5 getter, #16 `EventPauseFlag = 1`), `d16.bin` (#6 `EventPauseFlag -> ACC`, #16 confirm button edge -> `ACC`), `d20.bin` (#29 confirm button edge -> `ACC`, #31 screen fade active `0x1176F0 -> ACC`), `d23.bin` (#5 confirm button edge -> `V[0]`), `d32.bin` (#21 reset camera/pause accumulators `EventPauseFlag = 0`), and `d33.bin` (#20 `strcmp(V[7], V[8]) -> V[9]`).

  - **Progression-Critical `STG/STGEVTP.BIN` Local Stage Hooks Wave 5 (13 Retail Hooks — 100% Gameplay Branched Coverage Across All 78 Stages)**:
    - Implemented 13 additional `STG/STGEVTP.BIN` local hooks: `outmap.bin` (#34 Sandcraft active state `0x668318 -> V[0]`), `d01.bin` (#12 controller bit test `(1 << V[1]) -> V[0] & ACC`), `d04.bin` (#11 `0x6645A0 -> V[0] & ACC`), `d05b.bin` (#18) & `d05c.bin` (#8) Convergence Train frame counter `V[10]++`, `d14.bin` (#7 consume & clear `V[22]=0`), `d19.bin` (#15) & `d35.bin` (#9) & `d38.bin` (#10) block-carry state `328/340 == 42 -> V[5]`, `d20.bin` (#5 sequence buffer append & clear `V[1]=0`), `d25.bin` (#7 player motion state byte `328(player) -> ACC`), `d28.bin` (#10 actor `V[1]` shifted trigger-box overlap -> `V[0]`), and `d37.bin` (#16 Nightmare Castle return spawn `(5005, 0, 3780)`, stage `9`, slice `902`).

  - **Dynamic `16×16` `STG/STGOUT.BIN` Filgaia Overworld Streaming, Slice 204 Landmark Bearings, & Zero Synthetic Fallbacks**:
    - Added `StageScene.StreamOverworldTerrainForPosition` (`OverworldStreamTile`) to dynamically stream the surrounding `3×3` `STG/STGOUT.BIN` Planet Filgaia terrain patch across the `16×16` world grid whenever the player crosses a `400`-unit tile boundary, and mapped Overworld steps onto the `0..25600` world space to paint the retail `64×64` (4096-cell) World Map exploration bitfield (`0x66A9D0`).
    - Anchored 3D Overworld landmark bearings and proportional distances to their real retail `STG/STGMAP.BIN` Slice 204 World Map coordinates (`Wild3Map.ResolveWorldMapPins`, resolving both name and `EntryWarp` stage matches).
    - Removed remaining dead synthetic primitive fallbacks (`CapsuleMesh`/`CylinderMesh` field & battle horses, `PlaneMesh` overworld floor, and `CapsuleMesh` combatant fallback) so all 3D drifters, steeds, landmarks, and terrain render exclusively from verified retail disc archives, cleaned internal hex/cell-count debug labels from player HUD/menus, and released `MoviePlayer` audio streams cleanly in `TitleSequence` and `MovieContracts`.

  - **Retail PS2 `SShd` (`SNDN2DRV.IRX`) Polyphonic SFX Synthesizer & 4-Slot Sound Bank Routing (`SCUS_972.03 0x001A0940`, `0x00160570`, `0x00164630`, `0x0016BBA0`)**:
    - Decoded the complete PS2 `SShd` sound header format (`0xF6` track offset table with `0xA0` note on/off, `0xB0` controller ramps, MIDI VLQ deltas, `0xFF 0x2F 0x00` end-of-track; `offProg + 0x304` program table with `[minKey..maxKey]` 16-byte tone descriptors carrying `centerNote`, `fineTune`, `bdOffset8 * 8`, `adsr1/2`, `volume`, `pan`, and loop flags) in `Wild3SfxBank`.
    - Wired all 4 retail PS2 SFX hardware bank slots in `RetailContent.ResolveRetailSfxClip`: Slot 0 (`0x8000` `SYS/SYS.BIN` block 12 `126` tracks including `0x800B` Item Get & `0x800C` Key Item polyphonic fanfares), Slot 1 (`0x4000` `STG/STGSE.BIN[104]` + `0x0044BA3C` shared field SFX `0x4008`/`0x4027`/`0x4041`, or `BTL/BTLSE.BIN[1]` + `0x0044CA9C` core battle SFX), Slot 2 (`0x2000` per-stage `Header[5]`/`Header[7]` `STG/STGSE.BIN` + `Header[4]` indirect `0x0001xxxx` remap for `0x00010080` chest open & `0x00010194` Ruin of Memories laser, or `BTL/BTLSE.BIN[4]` + `0x0044DA1C` battle magic/summon SFX), and Slot 3 (`0x1000` per-stage `Header[6]`/`Header[8]` `STG/STGSE.BIN`).
    - Removed duplicate script BGM/SFX playback from `StageScene.StepLiveEvent` and `StageScene.BgmRequested` so `Wild3Host.PlaySound` is the single native owner routing script audio into `wol-engine`'s `AudioDirector`.

  - **Universal Retail 422-Chest Loot Contract (`SCUS_972.03 0x00178458`) & All 20 Retail Millennium Puzzles (`d39.bin` Slices `438..477`, 489 Blocks)**:
    - Decoded `Header[1] +0x10` (`Wild3StageActorDef.ChestPayload`, `IsChest`: `ContactFlags & 0x0020` or `Flags & 0x0080`) across all 78 stages (`422` treasure chests & overworld pickups: `381` item chests including `59` multi-quantity stacks + `41` Gella chests) and wired `Wild3EventVm.Start` to populate `Flag[2001] = 1`, `V[126]` (item ID or negative Gella), and `V[3]` (stack count) before script execution.
    - Fixed `StageScene.RunEvent(eventIndex, triggerAction)` so `V[125]` (`10` Circle, `0..11` Field Tools, `26` Duplicator) is preserved on the newly created `ScriptMachine` instead of wiped to `0` before `StepLiveEvent()`.
    - Upgraded `Wild3MillenniumPuzzle.FromRetailDisc` and `StageScene.StartMillenniumPuzzle` to decode all 20 Millennium Puzzle chambers directly from `STG/STGMAP.BIN` slices `439..477` (`489` colored blocks with 3D stack gravity) and `d39.bin` (`Header[1] +0x10` chest rewards: `Cait's Boots`, `LVL Apple`, `Amulet`, `Growth Egg`, `Tracker`, `Pocketbook`, `Lion Shield`, `Holy Grail`, `Migrant Seal`, `10-Gal Hat`, `Weather Vane`, `Duplicator`, `Vambrace`, `Teleport Orb`, `Arctic Blade`, `Gunstar Sign`).


## Retail BGM Routing (`SCUS_972.03`)

- **24-bit `Op 0x1B` (`OpPlayBgm`, `0x001768A0`) & `PlayBgm` (`0x001A0480`)**: Operands `(b0, b1, b2)` form `cmd = b0 | (b1 << 8) | (b2 << 16)`. `b0 == 0xFF` reloads `V[110]`; `(cmd & 0x00020000) != 0` records `V[110]` without starting playback; `(cmd & 0x00EC0000) == 0` stores `cmd` into `V[110]`; upper flags `0x80`/`0x08` stop and `0x40`/`0x20` fade out. Playing any track unlocks `Flag[3968 + trackId] = 1` for the 60-track EX File Music Box (`0x002F10D0` / `0x002E6894`).
- **Battle, Victory, Defeat, Overworld & Post-Battle BGM**: `BattleScene` and `Wild3World` honor `V[111]` overrides (`255` preserves stage BGM seamlessly across battle), default battle tracks (`75` Sandcraft, `76` Lombardia, `83` Boss / Gunner's Heaven, `84` Ambush, `85` Normal, plus Beatrice form transitions `120..128 -> 69/70/71/72/67`), `V[109]` victory control (`254` keep BGM, `255` silent stop, else Track `28` Victory Fanfare), Track `29` Game Over (`0x0018A08C`), Overworld transport tracks (`9` Foot, `10` Horse/Sandcraft, `58` Lombardia, gated by `Flag[128]`/`Flag[2474]`), and post-battle `V[110]` restore gated by `Flag[2036]` (`0x00164B30`).
- **Per-Monster & Per-Action Battle SFX (`SCUS_972.03 0x0016B0FC..0x0016B42C`, `0x0016C6E8`, `0x002E95F0`)**: Every monster entry in `BTL/BTLMON.BIN` carries up to 4 `SShd` sub-blocks (`sub[0..3]`) paired 1-to-1 with `BTL/BTLSE.BIN` bank IDs at `sub[7] + 324..330` (825/825 exact matches across all 440 monsters), and every battle action in `0x00468950` (`Wild3ActionRecord`) carries `BattleEffectOdtIndex = NameId - 40` (indexing 192 sector entries in `BTL/BTLODT.BIN` via `0x002E95F0`) paired with `BTL/BTLSE.BIN[+44]`. `RetailContent` and `BattleScene` synthesize and cache these polyphonic `SShd` SFX live for monster attacks, hits, form shifts, Arcana spells, and enemy skills.
- **Live 3D Millennium Puzzle Chambers (`d39.bin` Slices `439..477`, 489 Blocks)**: Entering any of the 20 retail Millennium Puzzle chamber slices automatically binds `ActivePuzzle` (`Wild3MillenniumPuzzle.FromRetailDisc`) to the room's spawned 3D crystal block actors (`ModelSlot 0..3`) with exact 70-unit PS2 grid coordinates, 3D stack gravity, orthogonal `ps_circle` 3D block pushing (`PushNearestPuzzleBlock3D`), instant 3D despawn on color match, and `Flag[501..520]` completion unlocks synchronized with the `P` board overlay.
- **Sandcraft & Lombardia Vehicle Combat (`SCUS_972.03 0x00468950` Actions `94..105` & `110..117`)**: `Wild3Battle.AvailableVehicleActions` and `ExecuteVehicleAction` implement all 12 retail Sandcraft crew station actions (`94..96` Helm, `97..99` Harpoon, `100..102` Main Cannon with Elemental Ammo charge & Full Salvo, `103..105` Load Ammo / Assist Piloting / Repair Craft) and all 8 Lombardia aerial actions (`110..117`: Draconic Attack, Defend, Cerebral Matter, Epidermal Shell, Missile Might, Mighty Might, Self-regeneration, Draconic Gun Blaster), exposed directly in `BattleScene`'s command menu with their exact `0x002D9E10` retail titles and `BTL/BTLODT.BIN` + `BTL/BTLSE.BIN` `SShd` SFX.
- **Planet Filgaia Overworld 301-Quad Encounter System & 5-List (`L0..L4`) Weighted Draws (`STG/STGMAP.BIN` Slice `204` Block `4`, `SCUS_972.03 0x001F6D90` / `0x001F7450` / `0x001F7520`)**: `Wild3Map.OverworldEncounterQuads`, `OverworldEncounterRate` (`500, 100`), `ResolveOverworldEncounterRegion`, and `ResolveOverworldEncounterPool` decode all 301 18-byte convex quad encounter zones (`0..252` Foot/Horse regions `1..36`, `253..300` Sea of Sand Sandcraft regions `37..50` from Garpike through Dune King, plus Lombardia region `51`) together with all dynamic story-flag injections (Lombardia Wyvern `#156`, Sky UFO `#155`, Mothership `#154`; Sandcraft Sea UFO `#157`; Foot/Horse Alien Quest Creeping/Silent Chaos `#929..932` & Dune Canyon Diobarg `#63`) and 5-list (`L0..L4`) weighted dungeon/Abyss draws (`AltWeight0=50` for Abyss `L4` formations `1050..1112`), wired live into `StageScene.RecordFieldStep`, `DrawEncounterFormation`, `RollEncounterInitiative`, and `StartAbyssFloorBattle`.
- **All 15/15 `STG/STGOBJ.BIN` Retail 3D Field Tool & Mount Meshes (Zero Synthetic Field Tool Primitives)**: fixed `Wild3MonsterArchive.DecodeStgObjAnimation` so static unskinned objects (`0..6`, `13`, `14`) decode their full 3D VIF geometry alongside bone-rigged animated objects (`7..9` Horse, `10` Detector/Spin, `11` Steady Doll, `12` Kramer Doll), added PS2 CSM1 CLUT unswizzling in `Wild3FieldModelArchive.DecodeStageObjectTexture`, textured `RetailContent.LoadStgObjFrames` / `LoadFieldToolFrames` from `STG/STGOBJ.BIN` sheets `0..1`, and replaced all synthetic `SphereMesh`/`TorusMesh`/`PrismMesh`/`BoxMesh` Field Tool primitives in `StageScene.SpawnFieldToolEffect` with live retail `STG/STGOBJ.BIN` 3D meshes.
- **All 178 Retail `STG/STGANM.BIN` Cutscene/Field Animations & Hook `2102` Texture UV Scrolling**: hardened `Wild3PackedBlock.TryExpand` and `Wild3AnimationArchive.DecodeTrack`/`TryReadPackedTrack` against 16-byte sentinel blocks (`46`, `89..93`, `137..140`), added `RetailContent.LoadDrifterStageAnimFrames(drifterIndex, animId)` across the retail 47-slot stride (`4 × 47 = 188` pairs, `178` valid `213/ANM` tracks), wired `StageScene.Cutscene.cs` (`HandleScriptActorAnimation` / `UpdateScriptActorMeshAnimation`) to play every scripted Drifter gesture live in 3D cutscenes instead of collapsing to walk/idle, and wired Hook `2102` (`TextureUvOffset`) into tracked stage materials.
- **All 32/32 `STG/OUTANM.BIN` Overworld Drifter Animations & Live `STG/BTLKAR.BIN` Battle Camera Rails**: added `RetailContent.LoadDrifterOverworldAnimFrames(drifterIndex, slot)` (`OverworldTrackStride = 8` for Idle/Walk/Run/Tool/Mount across all 4 Drifters), wired `StageScene` Overworld animation playback to `STG/OUTANM.BIN`, and wired `BattleScene.ApplyRetailCameraShot` so `STG/BTLKAR.BIN` decoded camera shots (`Eye`, `Target`, `FOV`) actively drive `_arenaCamera3D` during combat hits and `CycleRetailCameraShot()` (`Key.C`).
- **`BTL/BTLDMED.BIN` Block 0 Retail Arena Sky, Fog, & Ambient Lighting (`Wild3BattleMapEnvironment`)**: decoded the 80-byte block 0 environment header across all 77 battle maps (Map ID, SkyMode, FogEnabled/FogStart/FogEnd, Background RGB, Fog RGB, Ambient RGB) and wired it into `BattleScene.FightOnMap` so indoor dungeons (`map 2/4/6`: `0,0,0`), sunlit Filgaia Overworld/Horseback biomes (`map 28..32/41..45/65..66`: `96,150,160` sky + horizon fog), and Sandcraft Sea of Sand (`map 3`: `32,64,160` cobalt sky) render with their exact retail atmosphere.
- **Zero Synthetic Battle Indicator Primitives**: removed the 4 dead synthetic `TorusMesh`/`PrismMesh` ring/chevron nodes in `BattleScene.cs`, replaced the synthetic `CylinderMesh` target reticle with `SYS/SYS.BIN` `ChoiceMark` and the `TorusMesh` status halo with a retail `BTL/BTLANM.BIN` `Sprite3D`, and locked zero synthetic `TorusMesh`/`SphereMesh`/`PrismMesh`/`BoxMesh`/`CapsuleMesh`/`PlaneMesh` usage across `scenes/` via `BoundaryContracts`.
- **Retail Filgaia Overworld `BTL/BTLDMED.BIN` Biome Battle Maps (`SCUS_972.03 0x001F7AA4..0x001F7BC8`, `0x002EF490`/`0x002EF4A0`) & 256-Tile `STG/STGOUT.BIN` `"215"` Walkmeshes**: decoded all 256 `STG/STGOUT.BIN` `sub[6]` `"215"` collision walkmeshes (40,960 triangles, `Wild3FieldModelArchive.SampleOverworldTerrainAttribute` reading `+6` `link.Kind` biome `(attr & 0x3C) >> 2`), decoded the 8-entry Foot (`[28, 29, 30, 31, 32, 41, 42, 65]`) and Horseback (`[43, 45, 45, 45, 44, 44, 44, 66]`) battle map tables alongside Sandcraft Map `3` (`batldsnd.bin`) and Lombardia Map `11` (`batldrnv.bin`, 5 CSM1 sky/cloud sheets via `Wild3BattleMap.ReadTextures` + `BattleScene.FightInAerialSky`), verified all 77/77 `BTL/BTLDMED.BIN` maps, and removed the `!InOverworld` bypass in `StageScene.StartBattleOverlay` so Overworld, Horseback, Sandcraft, Lombardia, Telepath Tower, and Abyss encounters fight on their exact retail battle maps.
- **All 65/65 Retail 3D `BTL/BTLODT.BIN` Models & 189/192 CSM1-Unswizzled Battle VFX Sheets (`SCUS_972.03 0x002E95F0`)**: added `Wild3Executable.BattleObjectSectors`/`GuardianSummonOdtIndex`, fixed PS2 CSM1 CLUT unswizzling in `Wild3BattleArenaArchive` and `Wild3BattleEffectArchive`, decoded all 570 8bpp VFX/Guardian sheets across 189/192 `BTL/BTLODT.BIN` entries and all 65/65 3D `216`/`213` animated battle effect models (`12/12` Guardian Summons `ODT[60..71]` with their own 512×512/256×256 sheets, Arcana spells, Missile Might `ODT[106]`, Draconic Gun Blaster `ODT[110]`, and boss skills), fixed `BattleScene.TriggerGuardianSummonFx` to use `mediumId` instead of `GetHashCode()`, and replaced synthetic `SphereMesh`/`CylinderMesh`/`TorusMesh`/`BoxMesh` battle VFX primitives with live retail `BTL/BTLODT.BIN` 3D meshes and VFX sprites.

- **`STG/STGMAP.BIN` Block 1 Complete Retail Environment (`0x00663F50..0x00663F8E`) & Live PS2 GS Fog (`0x004E7AD0..0x004E7AE8`)**: decoded the full 64-byte Block 1 header across all 962 slices via `Wild3Map.StageEnvironment` (`Wild3StageEnvironment`): walking camera (`hw[4..7]` including `CameraTargetOffsetY` `-80/-25/-150`), character & object light tints (`hw[9..14]`), screen tint (`hw[19..21]`), PS2 GS `FOGCOL` RGB & distance divisor (`hw[24..27]`, `0x00163FF0` -> `0x0013F578`, active across 55 atmospheric/outdoor slices including Boot Hill `924`, Baskar Colony `931`, Jolly Roger `944`, Secret Garden `364`, Filgaia Dusk `902`), stage effect slot (`hw[28]`, `0x001849CC`), initial camera yaw (`hw[29]`, `-yaw * PI / 2048` at `0x0013CAB4` across 139 slices), surface/step SFX kind (`hw[30]`, `0x00138BF0` across 281 slices), and dungeon room floor number (`hw[31]`, `FLOOR:%03d` at `0x002628B8` across 779 slices). Added `WildArmsStageFog` / `IWildArmsHost.SetStageFog` so Hooks `2073` (`0x001ACA80`, including smooth `FogDivisor` interpolation) and `2170` (`0x00163FF0`, seeded via `Wild3EventVm.ConfigureStageEnvironment`) drive real 0..255 GS distance fog on `StageScene` instead of passing 8-bit fog RGB through 12-bit `WildArmsSceneTint`.
- **All 7,125 Retail `STG/STGMAP.BIN` Block 17 Drifter Story-Cutscene Animations (`SCUS_972.03 0x00161394..0x0016145C`, Slots `56+` Across 201 Story Slices)**: decoded Block 17's 4 zero-terminated per-Drifter `(animOffset, metaOffset)` `213/ANM` lists (`Wild3Map.SliceCutsceneAnimBaseSlot = 56`, `SliceDrifterAnimCount`, `TryReadSliceDrifterAnim`: Virginia 2,762, Jet 1,239, Clive 1,396, Gallows 1,730, up to `animId 156`), added cached `SYS/J00.BIN` skinning in `RetailContent.LoadDrifterSliceAnimFrames` / `LoadDrifterStageAnimFrames`, and wired live cutscene playback in `StageScene.Cutscene.cs` (`UpdateScriptActorMeshAnimation`) so scripted gestures `>= 56` play their real retail animations instead of collapsing to Idle.
- **Retail 8-Surface Field Footstep `SShd` SFX (`SCUS_972.03 0x002F2520`, `Block 1 hw[30]`)**: decoded all 8 surface rows (`Wild3Executable.SurfaceFootsteps` / `ResolveSurfaceFootstepSfx`: Walk A/B and Run A/B Slot 0 `SYS/SYS.BIN` `SShd` tracks `0x8012..0x8079`) and wired cadence-driven walking/sprinting footsteps in `StageScene.TriggerFieldFootstep` natively through `wol-engine`'s `AudioDirector`.
- **All 369 Retail `STG/STGMAP.BIN` Block 19 Actor Dynamic/Facial Texture Sheets (`SCUS_972.03 0x001C448C..0x001E0998`, 136 Slices)**: decoded `Wild3StageActorDef.DynamicTexSlot` (`+0x1C`, 349 actors across all 78 stages), `Wild3Map.DynamicTextureSlots` (369 slots × 20 expression/blink sequences = 7,380 sequences and 24,823 timed tile keyframes), and `Wild3Map.DecodeDynamicTextureSheet` / `RetailContent.LoadSliceDynamicTextureSheet` pairing each 256×256 8bpp sheet with its CSM1-unswizzled Block 21 palette.
- **Live 60Hz `64×64` Block 19 Facial-Expression & Eye-Blink Blitter (`SCUS_972.03 0x001E06E0..0x001E0B5C`)**: decoded linear `64×64` 8bpp facial tiles (`TileIndex * 4096`, `0..15`) via `Wild3Map.DecodeDynamicTextureTile` and the exact 60Hz sequence ticker `Wild3Map.SampleDynamicTextureTile` (looping `seq 0` eye-blink cycles, holding final tiles on one-shot expressions), cached in `RetailContent.LoadSliceDynamicTextureTiles`, and wired live onto spawned NPCs (`DynamicTexSlot >= 0`) in `StageScene.Cutscene.cs` (`AttachNpcFacialBlitter` / `TickActorFacialBlits`).
- **Retail `STG/STGMAP.BIN` Block 20 Live 60Hz Stage Palette-Cycling Animations (`SCUS_972.03 0x00163050..0x0014C440`, `951/962` Slices)**: decoded `blk[0]` per-texture palette animation IDs (`b0[0..63]` + `b0[160] != 0xFF` default binding) paired with `blk[20]` multi-channel `(ColorIndex, StepCount, [DurationFrames, R, G, B])` sequences (`985` texture bindings, `20,135` palette channels, `222,759` keyframes) via `Wild3Map.StagePaletteAnimations` / `TryReadStageTextureIndexed` / `RenderStagePaletteAnimFrame`, and wired live 60Hz `ImageTexture.Update` cycling into `StageScene` (`AttachStagePaletteAnimations` / `TickStagePaletteAnimations`) for glowing Save Gems, torches, runes, and animated dungeon textures across all 951 slices.
- **Retail `BTL/BTLANM.BIN` Slice 2 Integrated Horseback Combat Rigs (189–219 Bones), All 44 Horseback Clips (`0x002E8EE8` / `0x004DB010`), 4 Steed Coats (`0x00166B98`), & `SYS/SYS.BIN` Block 11 ARM Weapons**: decoded `Wild3Executable.BattleAnimSectors` (`0=Foot 0..801`, `1=Vehicle 801..992`, `2=Horseback 992..1874`), per-material draw-table texture slots (`matEntry[+12] & 0x3F`, `SCUS_972.03 0x00166E9C`) splitting every Foot Drifter (`SYS/J00.BIN`) into 2 surfaces (`0=Body SYS[7..10]`, `1=ARMs SYS[11]+pal[10]`) and every Horseback Drifter (`BTL/BTLANM.BIN` Slice 2 `[34..45]`) into 3 surfaces (`0=Steed HeaderSlot 0/18/21/24` — Virginia snow-white, Jet chestnut, Clive dark bay w/ blaze, Gallows midnight blue-black, `1=Body`, `2=ARMs`), mapped all 44 Horseback clips (`[46..133]`) via the exact `0x00191810`/`0x004DB010` jump table, wired multi-surface `BuildDrifterArrayMesh` across all `RetailContent` loaders, replaced flat-color field-horse overrides in `BattleScene` with integrated Slice 2 Horseback rigs/animations, and applied each Drifter's retail steed texture to the Overworld field horse in `StageScene`.

- **All 22/22 `STG/STGMAP.BIN` Blocks Complete — Block 18 Billboard Sprite Animations (`0x00161EE0`, `344/962` Slices), `BTL/BTLANM.BIN` Slice 0 3D Battle Treasure Chest (`[178..190]`) & 6 VFX Sprite Banks (`[197..204]`), and Global `0x00403390` 45-Channel `SYS[2]` UI Shimmer**: added universal `Wild3SpriteAnimBank` (`0x0017BA30..0x0017C1F0`) decoding all 374 Block 18 stage effect banks (567 sequences, 8,831 quads, including Slice 7/8's 64×64 flickering torch flames `tex[14]`/`tex[10]` via `Wild3Map.StageSpriteAnimBanks` / `ResolveStageSpriteTextureIndex`) and all 6 `BTL/BTLANM.BIN` Slice 0 battle VFX sprite banks (`[197..201, 204]`) paired with the 256×256 16-frame fireball/explosion sheet (`[202..203]`); decoded the 15-bone, 61-frame 2-surface 3D Battle Treasure Chest (`[178..190]`, `Wild3MonsterArchive.DecodeBattleTreasureChestClip`) wired onto `BattleScene` victory rewards and 16-frame animated fireball impact billboards; and decoded the global 45-channel `SCUS_972.03 0x00403390` UI palette-cycling table (`Wild3Executable.UiPaletteAnimChannels`, 96 frames on `SYS[2]` VRAM page `8964`, `Wild3SysArchive.RenderUiSheetPaletteAnimFrame`) wired into `RetailContent.SampleUiShimmerColor` and `BattleScene`.

- **Live 60Hz 4-Drifter Anime Facial Expressions (`SCUS_972.03 0x00349640..0x00389640`), `Op 0x1D` (`0x00176A90`) Expression Fix, & Continuous `blk[16]` Stage NPC Skeletal Animations**: decoded all 64 retail `64×64` 8bpp Drifter facial tiles (`0x00349640`, 4 × 65,536 bytes paired with `SYS[0]` palettes 6–9) and their shared 20-sequence timeline (`0x00389640`: 3.5s eye-blink `seq 0`, eyes closed `seq 1`, glance `seq 2/3`, battle focus `seq 4`, attack shout `seq 5`, smile `seq 6/7`, sad `seq 8`, wince `seq 9`, startled `seq 10`, aiming wink `seq 15`) in `Wild3Executable` and `RetailContent.LoadDrifterFacialTiles`; added `IWildArmsHost.SetActorExpression` and fixed `Wild3EventVm.OpActorFace` (`Op 0x1D`) so cutscene facial-expression scripts drive live `ActiveFacialBlit` sequences on Drifters and Block 19 NPCs instead of snapping actor yaw rotation; attached live 60Hz Drifter facial blitters to both `StageScene` (updating on leader swap) and `BattleScene` (`0x0016C91C..0x0016C9C0` Foot surface 0 & Horseback surface 1); and fixed `StageScene.Cutscene.cs` (`UpdateScriptActorMeshAnimation` + `TickIdleStageNpcAnimations`) so spawned `blk[16]` stage NPCs animate continuously and honor Event VM `OpAnim` clips.

- **Retail `SCUS_972.03` Inline UI Icons (`0x0030B690`), DualShock 2 Button Prompts (`0x00331D90`), & Live `BTLANM` Slot 191 Lombardia Scaling**: decoded all 328 `24×20` 8bpp inline UI icons (`0x0030B690`, `SYS[0]` CSM1 palette 17 at VRAM `0x2318`) and all 71 `56×24` 8bpp PS2 DualShock 2 button prompts (`0x00331D90`, `SYS[0]` CSM1 palette 22 at VRAM `0x235C`: `0=Triangle, 1=Square, 2=Circle, 3=Cross, 4=L1, 5=L2, 6=R1, 7=R2, 8=SELECT, 9=START`) in `Wild3Executable` & `RetailContent`, wired authentic button prompt strips into `StageScene` (Camp & Shop panels) and `BattleScene` (Command header), and wired `BTL/BTLANM.BIN` Slice 0 Slot 191 (`DecodeLevelScalingTable`, Lv 1–100 `Hp 150..15000`, `Atp..Aim 69..500`, `Eva 69..250`) into `Wild3World.LombardiaStatsByLevel` and `Wild3Battle` aerial combat calculations, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `SYS/SYS.BIN` Blocks `4`/`6` Halftone Cross-Hatch Cel-Shading & Live `STG/STGMAP.BIN` Block 18 Stage Sprite Fixtures**: wired `RetailContent.GetRetailCelSketchPass` sampling `SYS[6]` (`HalftoneSketchBlock`, `0x001606D0`) and `SYS[4]` (`ToonRampBlock`, `0x001606A4`) plus view-space anime contours as a `NextPass` onto every Drifter, ARM, Horseback Steed, multi-surface `blk[16]` NPC, alpha-masked Monster/Boss, Guardian Summon, and `STG/STGOBJ.BIN` Field Object while preserving live 60Hz `StandardMaterial3D` facial blitters and EX File Costumes; decoded `Wild3StageActorDef.BehaviorId` (`+0x08`) and the universal `MWo3` `(Init, Update)` actor-behavior table (`Wild3StageModule.Block18ActorBehaviors`, 76/76 code-bearing stages, `>= 40` Block 18 behaviors) so `StageScene` spawns live 60Hz `STG/STGMAP.BIN` Block 18 torches, braziers, flames, and sparkles at their exact `EventPoint` coordinates and updates visibility dynamically from `Flag0`/`Flag1` (verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`).
- **Multi-Surface `STG/STGMAP.BIN` Block 16 Rigged NPC Texture Remaps (`blk[0]` 48-Byte Rows + Draw-Table `TextureSlot`)**: wired `ParseDrawTextureRanges` into `Wild3MonsterArchive.DecodeSliceCharacterModel` and `DecodeDrifterModel`, extended `Wild3Map.ActorModel` (`Wild3ActorModel.TextureSlots`) to read the full `0x30`-byte `blk[0]` remap row (`0x40 + (2 + 7 + slot) * 0x30`), and updated `RetailContent.LoadSliceNpcMesh`/`LoadSliceNpcFrames` + `StageScene.Cutscene.cs` to build multi-surface `ArrayMesh` frames across all 962 slices so multi-texture cutscene & town NPCs (e.g., slice `906` `[16..20]`, slice `910` `[14, 15]`/`[2, 5]`, Boot Hill `924` `[23..26, 22]`) render every material surface with its exact retail texture sheet instead of collapsing to `row[0]`, verified in `tests/MapContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete 77/77 Multi-Model `BTL/BTLDMED.BIN` Arenas, 20 Embedded `Wild3SpriteAnimBank` Battle Maps, 72/72 `SCUS_972.03 0x00170E70` GS Fog Presets, & 77/77 `BTL/BTLDMEP.BIN` Battle-Map Programs**: fixed `Wild3BattleMap.Read` to decode all `216` models in forward order (`Models`, preserving the primary 68–225 KB arena at `Models[0]` across all 13 multi-model arenas — Sandcraft Map 3 Sea of Sand, Train Map 1, all 5 Horseback Chase maps 33/43/44/45/66, and dungeon/boss maps 0/14/15/27/53/76 — instead of discarding them for trailing small props) plus all 20 embedded `Wild3SpriteAnimBank` blocks (all 18 `batld04` torch arenas including Gob's Hideout Map 6, Map 52, and Lombardia Map 11's 4 aerial cloud banks, making all 77/77 battle maps readable); added Godot-free `Wild3BattleMapProgramArchive` decoding all 77 `BTL/BTLDMEP.BIN` `MWo3` modules (10 kinds `245..257`) paired with `SCUS_972.03 0x002B2B50` init/tick pointers and `Wild3Executable.BattleMapFog` decoding all 72 `0x00170E70`/`0x004D9F70` PS2 GS `FOGCOL` presets (`62` fogged + `10` fog-off); and wired live 60Hz Horseback scrolling road strips (`batldhse`), Train cars (`batld05`), flickering dungeon torches (`batld04`), and retail GS battle fog into `BattleScene.FightOnMap`, verified in `tests/MapContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete Battle Item/Mystic/Gem/TeleportOrb Parity, `SYS[1]` `CONDITION GREEN!`/`NO EFFECT!`/`BLOWN AWAY!` Callouts, & Retail `SCUS_972.03 SYS[12]` Battle UI SFX**: extended `Wild3Battle.ExecuteQueuedRound` (`Item` & `Mystic` via `SelectBestMysticItem`) and `PartyMystic` to support all retail battle items (AoE Elemental Gems `98..105` with `_elementalKillBits`, party-wide `MiniCarrot`/`FullCarrot`, `Ambrosia`, `LuckyCard`/`GellaCard`, `TeleportOrb`, and all 10 status remedies); fixed `BattleScene` Ambrosia interception (`step.Param != Wild3ItemIds.Ambrosia`), 4 swapped status-remedy tooltips (`PixieDust`/`ToyHammer`/`PeppyAcorn`/`BreathMint`), compound `HasFlag(Wild3Status.Amnesia)` checks, Elemental Gem 3D VFX, `SYS[1]` `CONDITION GREEN!`/`NO EFFECT!`/`BLOWN AWAY!` callout sprites in `SetDamageDigits`, and retail `SYS[12]` Battle UI SFX (`0x8001..0x8005`, `0x8010` Level Up Fanfare, `0x8011` Fight Cross tick), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete `BTL/BTLMON.BIN` Sub-Block 7 Enemy Vulnerability & Status Combat Parity (`SCUS_972.03 0x0020E4AC`, `0x002099DC`, `0x0020B340..0x0020B788`)**: wired all 12 remaining decoded `BTL/BTLMON.BIN` enemy vulnerability rates into `Wild3Battle` (`PickpocketRate` in `RollStealFromEnemy`, `FallenRate` + `Curse` 2× doubling in `RetailVanishChance` & Glass shatter, `AimDownRate`/`EvaDownRate` via `PartyAimDownArcana`/`PartyEvaDownArcana` into live hit/evade tests, and all 9 status ailment rates via `TryInflictEnemyStatus`), added `Wild3Enemy.Status` synced with `Asleep`, gated `EnemyTakeTurn` / `TryTriggerEnemyCounter` for sleeping/paralyzed/glass/bronze/confused enemies, blocked enemy healing/drain under `Disease`, sealed enemy magic under `Amnesia`, added non-lethal enemy end-of-turn `Poison` drain, synced `BuildMonsterAiContext` `SelfHasStatusId`/`AllyHasStatusId` across all 10 retail status IDs, unified `ApplyEnemyDamage` (`Glass` 2× + shatter & `Sleep` wake) and `Disease`-blocked elemental `Absorb`, used `RetailPoisonTickDamage` for enemy Poison/Disease ticks, surfaced all enemy status/debuff badges (`[AIM-]`, `[EVA-]`, `[CURSE]`, `[SLP]`..`[MIS]`) in `FormatEnemyStateTags`, and rendered live `BTL/BTLANM.BIN` Slot 9 3D overhead `EnemyStatusHalo` icons in `BattleScene`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Golden Critical `SYS[1]` Bitmap Digits, Interactive Defeat `CONTINUE? Yes/No` (`BevelCursorRect`), & 100% Retail Tan-Parchment UI Unification**: added `Wild3SysArchive.DamageDigitCriticalPalette()`, upgraded `BattleScene.SetDamageDigits` to render retail `SYS[1]` white/golden/emerald bitmap digits across all prefixed/suffixed combat callouts (`CRIT 42!`, `-55 WEAK!`, `+120 HP`, `GATLING!`, `FINEST ARTS!`) with an optional compact subtitle tag, wired interactive `SYS[2]` `ContinueYesRect`/`ContinueNoRect` + `BevelCursorRect` `Left`/`Right` selection and `Cross` exit on Defeat (`ContinueSelectedYes`), and unified all remaining anchored Battle panels (`CreateAnchoredPanel`, `_crossWheelPanel`, `_outcomeBanner`), `TitleSequence._savePanel` (with `SYS[2]` `WindowTabRect` header tab + `0x00331D90` DualShock 2 prompt strip), and `StageScene._compassPortraitFrame` onto Wild Arms 3's western tan-parchment palette, verified in `tests/TitleContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `SYS/SYS.BIN` Block 1 & Block 2 UI Chrome, Battle Callout Bitmaps, & Game Over `CONTINUE?` Banner**: decoded all retail `SYS[1]` (`512`-wide 4bpp) battle & field callout bitmaps (`MISS!` `(0,168,69,24)`, `NO EFFECT!` `(72,168,142,24)`, `BLOWN AWAY!` `(216,168,128,24)`, `CONDITION GREEN!` `(0,208,132,16)`, `FORCE LEVEL UP!` `(2,224,128,16)`, `CANCELLED!!` `(0,240,136,16)`), emerald-green HP heal damage digits, and `SYS[2]` window chrome & Game Over bitmaps (`ParchmentTileRect`, `WindowTabRect` `(64,0,64,32)` in `CLUT 8` second half, `BevelCursorRect`, ECN pyramid triangles, and stitched `384×64` `CONTINUE?` banner `ContinueConRect`+`ContinueTinRect`+`ContinueUeRect`) in `Wild3SysArchive` + cached `RetailContent.LoadSysPicture`/`LoadContinueBannerTexture`; wired `MISS!`/`NO EFFECT!`/`BLOWN AWAY!`, emerald `+HP` heal digits, `FORCE LEVEL UP!`, `CONDITION GREEN!`, and Defeat `CONTINUE?` live into `BattleScene`, Migrant Cancel `CANCELLED!!` into `StageScene`, and the retail `SYS[2]` slanted `Load` tab into `TitleSequence`, verified in `tests/TitleContracts.cs` and `tests/StageSceneContracts.cs`.
- **Universal `"215"` Collision Mesh Decoder (`1,296,706` Triangles), Live Filgaia Overworld Terrain Elevation & Retail Transport Traversability (`SCUS_972.03 0x0013A49C` / `0x0013B108` / `0x0013B5F4`), & Zero-Warning Manifold NavMesh**:
  - Fixed `"215"` collision triangle decoding in `Wild3StageCell.CollisionTriangles` (`Wild3CollisionTriangle`) using the exact retail PS2 layout (`Align16(CornerCount)` per-vertex flag bytes followed by `Triangles` fixed 8-byte `(u16 I0, u16 I1, u16 I2, u16 Attribute)` records, skipping empty grid cells via `skipEmptyCells: true`), decoding **100%** of the disc's collision meshes with `0` underflows and `0` bad vertex indices (`1,193,548` triangles across `961/962` `STG/STGMAP.BIN` slices + `103,158` triangles across all `256/256` `STG/STGOUT.BIN` Filgaia tiles) and restoring 846,000+ walkable mainland/floor triangles (`Attribute < 0x0100`) previously dropped by `< 0x0100` link scanning.
  - Added `Wild3OverworldTerrainSample` and `Wild3FieldModelArchive.SampleOverworldTerrain` (`RetailContent.SampleOverworldTerrain`) with exact 2D barycentric containment and `Ps2Y` elevation interpolation, restoring exact retail Filgaia biomes for all landmarks (`Baskar Colony`/`Boot Hill`/`Westwood` `0x0010` biome 4 -> Foot map `32`; `Jolly Roger`/`Midland`/`Ruins` `0x001C` biome 7 -> map `65`; `Sunset Peak` `0x010C` biome 3 -> map `31`; `Sea of Sand` `0x0148` bit `0x0040`).
  - Wired per-triangle indoor `"215"` floor & wall collision (`Wild3StageField.SampleCollisionSurface`, `IsStepBlockedByWall`, `Wild3StageSurfaceSample`) and live `SCUS_972.03 0x00138BD0..0x00138C28` footstep surface overrides (`SurfaceOverride > 0 ? SurfaceOverride - 1 : Block 1 hw[30]`) into `StageScene.ResolveActiveFootstepSurfaceKind`, `TryResolveRoomStep`, and `TrySampleRoomFloorY` (filtering vertical `0x0003` cliff/wall crossings and rejecting `SCUS_972.03 0x001EE134` `0x0040` Sea-of-Sand/water hazards & `0x0003` wall caps while preserving all 384,814 horizontal `0x4000` floor quads; verified live on Boot Hill slice `924` `0x000C` boardwalk -> row `2`, Baskar Colony slice `931` `0x0018` -> row `5` & `0x0003` cliff blocking, Jolly Roger slice `944` `0x0040` Sea-of-Sand rejection vs `0x000C` dock, and `d01` slice `11` `0x4000` floor).
  - Wired `StageScene.TryResolveOverworldStep` & `CanDisembarkOrLandAtCurrentOverworldPosition` into live Filgaia Overworld movement (continuous `STG/STGOUT.BIN` elevation grounding with axis wall-sliding, Foot/Horse blocked from Sea of Sand `0x0040` and cliffs `0x8003`, Sandcraft sailing on Sea of Sand with `0x0013A49C` `& 0x41` disembark check, Lombardia flying above terrain with `0x0013B108` `& 0x241` landing check), and added a quantized manifold-edge filter before handing walkmesh triangles to `wol-engine`'s `FieldScene` `NavigationMesh`, eliminating all 12 runtime `Navigation region synchronization` edge warnings in `stage_scene_contracts`.
- **Retail Western Tan-Parchment Field Menus, DualShock 2 Subsystem/WorldMap/Puzzle Prompts, & Live `FLOOR:%03d` Abyss HUD**: unified all `StageScene` field menus (Camp + 4 Drifter cards, Shop/Black Market, World Map, all 11 `OpSubsystem` overlays, Millennium Puzzle, and Overworld Compass) onto Wild Arms 3's retail tan-parchment palette (`Color8(145, 127, 78)`, umber border/ink `Color8(46, 27, 0)`, green accents `Color8(6, 61, 1)`), added retail `0x00331D90` DualShock 2 button prompt strips to `_subsystemPanel`, `_worldMapPanel`, and `_puzzlePanel`, surfaced `STG/STGMAP.BIN` Block 1 `hw[31]` `[FLOOR:XXX]` in the Camp header across all 779 dungeon slices, and wired the live `SCUS_972.03 0x002628B8` `FLOOR:%03d` HUD counter inside `_fieldCounters` for The Abyss (`d40.bin`), verified in `tests/StageSceneContracts.cs`.
- **Unified 328-Icon `0x0030B690` Cache, Tan-Striped Scrollable Battle Sub-Menus, DualShock 2 Results Prompts, & Live Field System / Screen-Saver Parity**: expanded `Wild3Executable.IconCount` to all `328` icons (`0x0030B690..0x00331D90`), removed the duplicate 157 KB `_inlineUiIcons` byte array and duplicate `RetailContent` icon cache (delegating `LoadInlineUiIconTexture` -> `LoadInterfaceIcon` and adding `_buttonPrompts.Clear()` in `RetailContent._ExitTree()`); upgraded `BattleScene`'s Results Pages 1 & 2 from Unicode `⊗` to retail DualShock 2 Circle button prompts (`LoadButtonPromptTexture(Wild3ButtonPrompt.Circle)`) plus `LEVEL UP!` callouts; restyled `BattleScene`'s `_cmdPanel` sub-menus (`Items`, `Arcana`, `Force`, `Medium`, `Formation`) in retail tan parchment with live `LoadInterfaceIcon` item/menu icons and scrolling pagination (`SubMenuScrollOffset`) for >10 entries; and wired all Field Camp System settings (`SoundMono`, `CompassOff`, `BattleCommandFixed`, `CursorMemory`, `ScreenSaverOff`), `LoadFromCamp()`, and the live 300s idle `ScreenSaverActive` dimmer in `StageScene`, verified in `tests/StageSceneContracts.cs`.
- **Live Retail System Window Settings Parity (`CompassOff`, `BattleCommandFixed`, `CursorMemory`, `SoundMono`)**: wired `Wild3World.CompassOff` into `StageScene.UpdateCompassHud()` so System -> Compass OFF hides the field compass HUD cleanly, wired `Wild3World.SoundMono` into `Wild3Host.PlaySound()` to collapse spatial SFX panning to mono, wired `Wild3World.BattleCommandFixed` into `BattleScene.CommandCrossInput` (direct cardinal jump vs Neutral center-return), and wired `Wild3World.CursorMemory` into per-Drifter Fight Cross cell recall across turns, verified in `tests/StageSceneContracts.cs`.
- **Retail Battle Command Cross (`SCUS_972.03 0x002E9C90` / `0x002F0770` / `0x002E231C` / `0x002E321C`), Arcana / Medium / Formation / Personal Force Sub-Menus, & Zero-Leak Audio Teardown**: decoded the 10-cell Foot/Horseback (`0x002E9C90`, `(304,136)..(304,200)`) and Vehicle (`0x002F0770`) battle command cross tables, 17 inline-color-stripped help strings (`0x002E231C`), and 13 battle notices (`0x002E321C`) in Godot-free `Wild3Executable`; added `Accelerator` and `FullGuard` to `Wild3BattleCommandKind` and `Wild3Battle.ExecuteQueuedRound`; wired dynamic retail cell gating in `BattleScene` (Level 0 `Medium`/`Formation`/`Escape` boss block, Level 1 `Arcana` Medium/Amnesia check and empty-clip Reload icon `22`), dedicated `ArcanaSubMenu`/`MediumSubMenu`/`FormationSubMenu`, Drifter-specific Level 1 Force Abilities (`Virginia=Mystic`, `Jet=Accelerator`, `Clive=Lock On`, `Gallows=Extension`), multi-Drifter Fight Cross persistence across party turns, and retail help/notice readouts; fixed `TitleSequence.BuildScreen()` premature Title BGM playback during the opening FMV and disposed `AudioStreamWav` streams in `RetailContent._ExitTree()`, `TitleSequence`, and `StageScene`, eliminating all exit ObjectDB leaks across `title_contracts` and `movie_contracts`.
- **Complete 100% Reachable Local Stage Hook Coverage — Wave 13 (Final 17 Reachable Hooks Across 9 Stages -> `74/74` Reachable Local Hooks, `221/221` Call Sites, 259 Total Implemented Local Hooks)**: implemented `d13.bin` #31 (5 calls: Demondor Pillar actors `117..119` sync), `d30.bin` #8/#9/#10 (7 calls: actor/camera focus tracking), `t02.bin` #17 (Jolly Roger camera-to-actor sync), `t09.bin` #11/#12 (Gunner's Heaven Block 18 sprite-bank cues), `d03.bin` #13 (Shrine of Repose linear slide), `d09.bin` #15/#17/#18 (Ark of Destiny actor facing/pose sync), `d16.bin` #11 (Gemity camera/screen pulse), `d20.bin` #1/#17/#24 (Cradle motion/pulse/facing), and `d28.bin` #1/#3 (Yggdrasil pose sync & camera/screen pulse), verified in `tests/StageSceneContracts.cs`.
- **Local Stage Hooks Wave 12 (13 Verified Retail Hooks Across 7 Stages — 242 Local Hooks / 100% Register-Writing Local Hooks & 88.7% Reachable Call Sites)**: implemented `t09.bin` #7 (`V[0]=1` dock/cutscene sync), `d09.bin` #3 (`Flag[84]==0` -> `V[20]=0`) & #32 (actor `V[1]` player-facing), `d20.bin` #13 (`V[20]==-1` -> SFX `0x000100A0` + `V[20]=0` + buffer clear), plus implemented `d09.bin` #13 (14 calls: actor activation / tool dismiss + pause clear) & #10 (32-frame actor `V[20]` fade/hide), `d04.bin` #7 & #8 (Dissection Facility actor activation, pause clear, and `Flag[384]==0` -> BGM `111` routed natively through `wol-engine`'s `AudioDirector`), `d20.bin` #10 (actor `70` XZ trigger-box overlap check -> `V[9]`), `d33.bin` #11 (actor `V[29]` state `0->1`), `d05a.bin` #13 (verified null slot), and `outmap.bin` #14/#16 (Filgaia Overworld ambient cutscene/smoke emitters), verified in `tests/StageSceneContracts.cs`.
- **Live `BTL/BTLOVR.BIN` Cue Execution, Wave 11 Local Stage Hooks (66+ Call Sites), & `AudioDirector` Suspended-Stream Teardown**: wired `Wild3BattleOverlayCue`'s embedded `0x001A0940` multi-track `SShd` SFX IDs (`Slot 3 0x1000|track` via `LoadBattleActionSfxClip` + delayed secondary track tick, `Slot 1/2/0` via `LoadBattleSfxClip`), `STG/BTLKAR.BIN` camera shots (`UsesCameraCue`), and `BTL/BTLANM.BIN` 16-frame sprite-bank bursts (`UsesSpriteAnimBank`) live into `BattleScene.TriggerRetailActionVfx`; implemented 8 Wave 11 `STG/STGEVTP.BIN` local stage hooks (`d39.bin` #6 hiding Millennium Puzzle crystal block actors offscreen across all 20 puzzle chambers / 40 call sites, `d34.bin` #19 active actor state `1->2` + SFX `0x00010042` / 13 call sites, `d34.bin` #1 actor state `1->2` / 5 call sites, `d17.bin` #17 slice `638/640/643` actor `104/105/106` player-facing, `d14.bin` #12 `V[1]++` frame counter, `d04.bin` #10 tool dismiss + pause clear, `d06.bin` #1 actor state `10`, and `d03.bin` #33 verified NOP); and added `_audio?.DiscardSuspendedMusic()` in `TitleSequence._ExitTree()` and `StageScene._ExitTree()` to release suspended `AudioStream` handles cleanly on scene teardown.
- **Complete 35/35 (100%) Retail DVD Game Archive Coverage — `BTL/BTLOVR.BIN` (`Wild3BattleOverlayArchive`, 192 `MWo3` Battle-Effect Overlays)**: added Godot-free `Wild3BattleOverlayArchive` decoding all 192 fixed `0x20000`-byte `MWo3` battle-effect overlay modules (`batlo010.bin`..`batlo000.bin`, base `0x01980000`, unified module kinds `84..244` paired 1-to-1 with `BTL/BTLODT.BIN` `0..191`), extracting 60Hz timeline frame counts (`149/192`), `0x0017BA70` sprite-bank (`72/192`) & camera flags, and embedded `0x001A0940` SFX IDs (`122/192`), wired into `RetailContent.BattleOverlays` / `LoadBattleOverlayCue` and `BattleScene.TriggerRetailActionVfx` (scaling per-action 3D VFX duration from real retail 60Hz timelines), and verified with persistent contracts in `tests/MapContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete 177/177 (100%) Global Event Hook Coverage (`SCUS_972.03 0x002EBEB0`, Hooks `2001..2177`) in Godot-Free `Wild3EventVm`**: implemented the final 21 global hooks — `2065` (`0x001ab300` bitwise register ALU `V[V[1]] = V[V[2]] (& | ^) V[V[3]]` for `V[4] = 1, 2, 3`), `2089` (`0x001b1110` field camera shake stop), `2035` (`0x001a7ce0` 4-Drifter CLUT palette / neutral `4096` tint restore), `2042`/`2044` (`0x001a8860`/`0x001a8910` player & head-joint camera target lock), `2009`/`2010`/`2014`/`2017` (camera orbit & spherical sync), `2025` (stage motion offset), `2051`/`2052`/`2078`/`2083`/`2098`/`2121`/`2167`/`2168` (timed cutscene/actor/scale hooks), `2172` (`0x001c3920` stop loop SFX `0x00904018`), and explicit stubs `2107`/`2177`, verified with persistent behavioral contracts in `tests/StageContracts.cs`.
- **Local Stage Hooks Wave 10 (13 Verified Retail Hooks Across 11 Stages Completing All `<= 36 ins` Synchronous One-Shots + Shadowed `d06.bin` #4 Fix)**: implemented shared actor hide `V[1]` (`d06` #21, `d16` #17, `d18` #28, `d20` #33), shared actor `0x4000` flag toggle `V[0]` by `V[1]` (`d07` #8, `d26` #10, `d33` #19, `e04` #4), 8-call screen-effect & shake reset (`d25` #8, `d31` #6), `d06` #23 actor flag reset, `d07` #4 (`Flag[51]` actor `111` elevation `-210.0f` vs hidden `-5000.0f`), and `d40` #9 (Abyss BGM selector `96` / `101` routed natively through `wol-engine`'s `AudioDirector`); fixed the shadowed `d06.bin` #4 carry/mount query by hoisting the shared mount-state check above `if (stage == "d06.bin")` (`0` shadowed hooks across `HandleLocalStageHook`).
- **Local Stage Hooks Wave 9 (15 Verified Retail Hooks Completing All 4 Prologues, Overworld Wanderer, & Story VIT/HP Cutscene Transitions) + 90-Frame Headless Vulkan Visual Audit**: implemented `d01` #18 (Gob's Hideout actor Y elevation `V[2] * 0.05f` from `-30424(gp) = 0x3d4ccccd`), `d02` #7 (`0x182f88` active NPC face player), `d02` #9/#42 (Clive's Prologue ailment set & Clive `Hp = MaxHp` restore on `drifter 2`), `d03` #1 (Shrine of Repose actor reposition `(V[2], V[3], V[4])`), `d19` #14 & `d20` #30 (Virginia `drifter 0` cutscene VIT drain `0` & restore `100`), `d20` #28/#35, `d21` #4 (`-80.0f` plane offset), `t03` #15 (Baskar Colony NPC face player), `t09` #3, `t99` #4/#14, and `outmap` #21 (reposition wandering Overworld actor `50` XZ to `(V[37], V[38])` generated by hook #20), verified alongside a full 90-frame Vulkan headless `gamescope` audit covering Title, Opening Train, all 4 Prologues, Boot Hill, Baskar Colony, Filgaia Overworld, Camp, Shop, Crossfire Battle, Horseback, Summon, and Battle Results.
- **Live 8bpp `BTL/BTLANM.BIN` Glow/Light (`Slot 3`) & Sky/Ice (`Slot 12`) Elemental Battle VFX, Runtime `SYS/SYS.BIN` Blocks `3..6` Loader, & Local Stage Hooks Wave 8 (14 Retail Hooks Across 9 Stages)**: wired `RetailContent.LoadBattleGlowLightSheet` (`Slot 3`), `LoadBattleSkyIceSheet` (`Slot 12`), and `LoadSystemOverlaySheet` (`SYS[3..6]` 128×128 overlay/sketch sheets) into live runtime caches with `_ExitTree` teardown; wired `BattleScene`'s `_glowLight3D` (Light/Heal Arcana & Light/Heal Guardian Summons via `Wild3Catalog.GuardianElement`) and `_skyIce3D` (Ice/Water/Wind Arcana & Guardian Summons) with animated expansion/fadeout and `HasRetailGlowAndIceVfx` verification; and implemented 14 additional Wave 8 `STG/STGEVTP.BIN` local stage hooks (`outmap` #24/#26/#36 visibility & `0x8b7df0` actor reposition, `d38` #6 Deus Ex Machina 1 HP / 0 VIT party drain & #7/#8/#9 opaque actor ranges `110..113`/`268..272`/`382..386`, `d40` #14 Abyss 100-frame `10.0f` field earthquake, `d04` #14 `sceVu0AddVector` player position offset, `d13` #18/#19 party scale hide/restore, `d37` #6, `t03` #9, `t10` #7).
- **Complete 14/14 `SYS/SYS.BIN` Block Decoding (`Blocks 3..6`), `BTL/BTLANM.BIN` Slots `3, 12, 30..33`, & Local Stage Hooks Wave 7 (11 Retail Hooks)**: added `Wild3SysArchive.DecodeSystemOverlaySheetRgba` decoding the final 4 `128×128` 8bpp system overlay/sketch sheets (`GrainNoiseBlock=3`, `ToonRampBlock=4` at `0x001606A4`, `SketchMaskBlock=5`, `HalftoneSketchBlock=6` at `0x001606D0`), decoded `BTL/BTLANM.BIN` Slice 0's remaining 8bpp sheets (`BattleGlowLightSlot=3`, `BattleSkyIceSlot=12`) and 4 multi-form battle profiles (`BattleDifficultyProfileStartSlot=30..33`, `4 × 8896` bytes via `DecodeBattleDifficultyProfiles`), and wired 11 additional Wave 7 `STG/STGEVTP.BIN` local stage hooks (`d06` #19, `d11` #11, `d16` #18, `d18` #29, `d20` #34, `d24` #8, `d28` #11, `d32` #8/#17/#26, `d33` #9).
- **Progression-Critical `STG/STGEVTP.BIN` Local Stage Hooks Wave 6 (29 Retail Hooks Across 22 Stages), Live Field Facial Blitter Preservation, & Live Field/Battle EX File Costumes**: decoded and implemented 29 additional synchronous `STG/STGEVTP.BIN` local stage hooks (`d02.bin` #6 bit-31 clear & #25/#26/#46 1-indexed bit test/set/clear trio, `d03.bin` #24 quake stop & #37 `BattleStageParam` store, `d04.bin` #20 pad bit `0x80` check, `d07.bin` #5 PS2 Y `< 700` altitude check, `d14.bin` #8 100-frame `10.0f` field earthquake via `Wild3EventVm.SetCameraShake`, `d09` #2/#8/#19 & `d16` #5 & `d17` #1/#12 & `d20` #8/#12/#16/#21/#32 & `d22` #1/#4 & `d23` #2 & `d33` #1 quake/timer/carry/hide hooks, `t03` #3 / `d06` #5 / `d12` #7 / `d24` #6 / `d25` #6 / `d26` #4 `EventPauseFlag` clears, `d35` #8 & `d37` #18 return-spawn save/clear, `d40` #3 actor `121` grounding, and `outmap` #12/#33 cutscene lock & loop-SFX stop); fixed `StageScene.ApplySliceCharacterLightTint` to modulate existing `StandardMaterial3D` surface overrides in place so live 60Hz Drifter facial blitters are no longer wiped on slice load or leader swap; and fixed EX File Alternate Costumes in both `StageScene` and `BattleScene` (`SyncBattleDrifterCostumes`, removing the dead `"Coat"` lookup and unused primitive materials in `BuildPartyDrifters3D`) so EX Costumes visibly apply onto `RetailDrifterMesh` body surfaces.
- **Live Retail 4bpp Guard Shield / 16-Frame Gunsmoke / 8-Frame Fire Pillar VFX, `BTLANM` Slot `191` 100-Level Scaling Table, & PS2 sRGB Additive Stage Light Shafts**: wired `BattleScene`'s `_guardShield3D` (`Slot 6/Bank [198]` seq `1` on Guard & Full Guard), `_gunsmoke3D` (`Slot 15/Bank [200]` 16-frame puff on Shoot/Gatling/LockOn/FinestArts/Escape), and `_firePillar3D` (`Slot 27/Bank [201]` 8-frame pillar on Fire Arcana, Moor Gault, Finest Arts, Draconic Gunblaze, and Main Cannon/Missile Might), added `Wild3BattleEffectArchive.DecodeLevelScalingTable` (`BTL/BTLANM.BIN` Slice 0 Slot `191`: 100 × 20-byte level-scaling rows), reset `_statusForce` cleanly on `StartEncounter`, and enabled `vertex_color_srgb` + `Colour.W / 128` alpha on additive `StageScene` doorway light shafts in `wol-engine`'s `FieldScene`.
- **All 4 Retail `BTL/BTLANM.BIN` Slice 0 256×256 4bpp Battle VFX Sheets (`Slots 6, 9, 15, 27`) & Colored Overhead 3D Status Icons (`Bank [199]`)**: added `Wild3BattleEffectArchive.Decode4BppBattleSheet`, `DecodeBattleStatusIconSheet`, and `ResolveStatusIconSequence` decoding `Slot 6` (Guard Shield/Muzzle Flash/Bullet Tracers + `Bank [198]`), `Slot 9` (Colored 64×64 3D overhead Status Icons — Green `?` Confusion, Red `+` Disease, Purple `◉` Glass, Blue `Z` Sleep, White `🌀` Amnesia, Yellow `⚡` Paralysis, Crimson Spiral Poison/Misery + `●REC`/`▶PLAY` — using each quad's exact `Flags` 16-color sub-palette in `Bank [199]`), `Slot 15` (16-frame Gunsmoke + `Bank [200]`), and `Slot 27` (8-frame Blazing Fire Pillar + `Bank [201]`); replaced the horse-coat placeholder texture on `BattleScene`'s `StatusHalo`, `_muzzleFlash3D`, and `_bulletTracer3D` with these authentic PS2 sprite sheets.
- **Retail `SYS[2]` Slanted Window Tabs, Adaptive Boot Opening FMV, Unified System Settings, & `SCUS_972.03` Field Tool / Encounter SFX (`0x004D9EC0`, `0x001F8128`, `0x001F82F0`)**: wired `SYS/SYS.BIN` block 2 `WindowTabRect` slanted header tabs onto `Enter Name` (replacing the manual `Polygon2D` and adding a `0x00331D90` DualShock 2 prompt strip), `Camp`, `Shop`, `World Map`, `Millennium Puzzle`, and all 9 `OpSubsystem` overlays; wired `TitleSequence.ResolveBootOpeningChapter()` across all 30 Memory Card slots to automatically evolve `OPEN01..12.PSS` on boot and fixed all 13 `BGM/*.PSS` Theater descriptions (removing the nonexistent `OPEN04.PSS` entry); bound all 5 retail System Window toggles (`SoundMono`, `CompassOff`, `BattleCommandFixed`, `CursorMemory`, `ScreenSaverOff`) into `SettingsDialog`; and wired exact `SCUS_972.03` Encounter Warning (`0x800E`), Migrant Cancel (`0x800F`), and all 12 Field Tool (`0x4011..0x4048` / `0x00010144`) `SShd` SFX IDs plus live room-chest spatial Detector pinging and Mighty Gloves crate-throw (`V[125]=100`) dispatch into `StageScene`, verified in `tests/TitleContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `SCUS_972.03` `SYS/SYS.BIN[12]` UI SFX Routing (`0x8001`–`0x8011`) Across Field Menus**: decoded and wired `UiConfirmSfxId` (`0x8001`), `UiCancelSfxId` (`0x8002`), `UiErrorSfxId` (`0x8003`), `UiCursorSfxId` (`0x8004`), `UiWindowOpenSfxId` (`0x8005`), `InnRestSfxId` (`0x8009`), `RecoverySaveSfxId` (`0x800A`), `DiscoveryFanfareSfxId` (`0x800C`), and `LevelUpFanfareSfxId` (`0x8010`) natively through `wol-engine`'s `AudioDirector` across Enter Name, Camp, Inn, Shop (Buy/Sell/Cursor/Close), World Map, Overworld Landmark Discovery, all 10 `OpSubsystem` overlays (Secret Garden, Memory Card, Music Box, ARM Meister, Sandcraft Dock, Medium Vitalize, Gunner's Heaven, Train, EX File), Millennium Puzzles, Black Market, Camp Growth Egg/ARM, and Title/Prologue/SaveManager/SoundTest (`TitleSequence.LastTitleUiSfxId`), eliminating all remaining legacy `LoadSfxClip` UI calls, verified in `tests/TitleContracts.cs` and `tests/StageSceneContracts.cs`.
- **Per-Drifter Battle Results Parity (`0x00233EDC..0x002341EC`), Retail Formation Action Order (`RFX Order` / `Manual`, `0x002E58F1..0x002E590D`) & Sandcraft Crew Stations (`0x002E581C..0x002E583E`), & Zero Legacy `LoadSfxClip` Across `scenes/`**: added `Wild3Battle.LastBaseExp` and `LastBonusMultiplierPerMember` (`0.0f` for KO/Amnesia, per-Drifter `RetailExpMultiplierTenths / 10f` otherwise) and wired Results Page 1 & Page 2 in `BattleScene` to display base EXP, per-Drifter `EXP BONUS RATE`, per-Drifter EXP/NXT rollups (`LastGainedExpPerMember[i]`), and the `m.Status == Wild3Status.None` guard on `CONDITION GREEN!` (rendering persistent `POISON`/`DISEASE`/`AMNESIA`/`MISERY` notices instead); added `Wild3World.BattleManualActionOrder` (persisted in bit 7 of the System byte, wired into `Wild3Battle.GetTurnOrder` and `BattleScene.OpenFormationSubMenu`) plus bijective `SandcraftStationNames` (`Helmsman`/`Harpooner`/`Gunner`/`Deckmate`) routing `AvailableVehicleActions`; wired remaining retail `SYS[12]` UI SFX into `BattleScene.SystemWindowInput`, `StageScene` dialogue choices/advance, Prologue Select, leader swap, and Camp System Save/Load/toggles; and eliminated the final two legacy `LoadSfxClip` fallbacks in `StageScene` and `TitleSequence` (locked across all of `scenes/` in `tests/BoundaryContracts.cs`).
- **Interactive Post-Battle Retail Treasure Chest Prompt & All 12 `0x004DBA90` Trap Variants (`SCUS_972.03 0x002319B0..0x00232904`)**: wired `FormationChestTrapMask` (`0..11`) and `FormationChestTrapRate` (`0..175%`) into `Wild3Battle.ResolveBattleChest` (handling `Leave` loot forfeit, `#57 Disarm` + Luck disarm check -> `"Trap disarmed!"`, Booby `(hp-1)/2` non-lethal damage, Poison/Amnesia/Disease/Misery gas respecting Wards & Status Lock, Energy drain `-50 VIT`, and `trapId=11` `"The treasure chest exploded!"` destroying loot) and added `BattleScene`'s retail tan-parchment `BattleChestWindow` (`"You find a treasure chest."` / `Open` / `Leave`, `SYS[2]` `BevelCursorRect`, DualShock 2 Circle prompt, live 3D `RetailBattleChest3D`, fireball explosion VFX, `0x800B` Item Get / `0x8003` trap SFX, and `ResultsChestNotice` on Results Page 1), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Multi-Element Analyze Readout, Sandcraft 8 Elemental Shells (`0x002E35E4`), 4-Tab Character Status (`0x002E3504`), & Copy/Vehicle `ApplyEnemyDamage` Parity**: decoded `SCUS_972.03` Sandcraft Elemental Shell labels (`0x002E35E4..0x002E3600`), Character Status sub-tab labels (`0x002E3504..0x002E3510`: `Parameter`/`Personal Skill`/`Arcana`/`ARM Specs`), and Round Confirmation labels (`0x002E35DC..0x002E35E0`) in `Wild3Executable`; fixed the `ApplyElementalHit` double-HP-subtraction bug in `Wild3Battle.PartyCopyAbilityArcana` & `PartyUseCopiedEnemyPower` and routed `DealVehicleDamage`, `PartyDraconicGunblaze`, and `PartyScatterShot` through `ApplyEnemyDamage` (Glass 2× + shatter & Sleep wake); wired `Wild3World` & `Wild3Battle.PrepareSandcraftElementalShell` so Sandcraft Action `#101` consumes owned Elemental Shells (`32..39`), applies `BTLMON.BIN` elemental affinity + `_elementalKillBits` on Main Gun (`100`) / Full Salvo (`102`), and emits `BattleCommandNotices[1]` (`"No elements available."`) when empty; wired full multi-element Analyze + Drop/Steal readouts, `BattleCommandNotices[8]` (`"No comrade in sight!"`), `SandcraftShellSubMenu`, and in-battle `StatusSubMenu` (`Key.K`) into `BattleScene`, and Camp Page 0's `Character` (`Parameter`/`Personal Skill`/`Arcana`/`ARM Specs`, `Key.T`), `Sandcraft` (with live Elemental Shells), and `Lombardia` Status views (`Key.V`) into `StageScene`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail Gallows `Extension` Arcana Semantics & Interactive `Mystic` / `Extension` Battle Sub-Menus (`SCUS_972.03 0x002E4B24..0x002E4B3F`)**: upgraded Godot-free `Wild3Battle.ExecuteArcanaSpell(..., extension: true)` (`25 + ResolveArcanaCost`, honoring `#39 FP Save` and `Amnesia`/`Misery` guards) to extend all retail Arcana categories across all valid targets — elemental attack Arcana preserving the chosen spell's actual element and power, ally healing/revive/clearance/buff Arcana (`Heal`, `Revive`, `Clearance`, `Quicken`, `Reflect`, `Valiant`, `Turbulence`, `Lucky`, `StatusLock`, `Distortion`, `Hyper` with 3-arg multi-target overload, `Attachment`, `Permanence`) across all living/fallen allies, and enemy debuff/status/analyze/attack Arcana (`Analyze`, `Fragile`, `FeebleMind`, `Slow`, `Eraser`, `Sleep`, `Vanish`, `Weaken`, `Requiem`, `Curse`, `Devastate`, `Grav`, `Randomizer`, `Familiar`, `Magnarize`, `ArcImpulse`, `Exploder`, `Lifedrain`, `DarkLuceid`) across all living enemies — plus `Wild3Battle.IsMysticItem`, `PartyMystic(Nectar)` KO-penalty reset, and `ExecuteQueuedRound(Extension)` spell routing; wired interactive `BattleUiMode.MysticItemSubMenu` (Virginia choosing any owned berry, Revive Fruit, Ambrosia, Carrot, Lucky/Gella Card, remedy, or Elemental Gem) and `BattleUiMode.ExtensionArcanaSubMenu` (Gallows choosing any equipped Medium Arcana with live `25+FP` cost display, `Cross` back to `ForceSubMenu`, and full `BTLODT` SFX/VFX/popup routing) into `BattleScene`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail Single-Target Ally Selection (`BattleUiMode.AllyTargetSelect`), Targeted Carrots/Items/Arcana, & Authentic `BTLANM` Slot 191 Lombardia Status**: extended `Wild3Battle.PartyUseCarrot(memberIndex, itemId, targetMember)` and `ExecuteQueuedRound` (`MediumArcana` + `Item`) to honor explicit ally `TargetIndex` across berries, Revive Fruit, remedies, Carrots, and ally Arcana; wired interactive `BattleUiMode.AllyTargetSelect` into `BattleScene` (reusing `_targetWindow` + `BevelCursorRect` with smart default ally selection, `Up`/`Down` ally cycling, `Cross` back to source sub-menu, and targeted popup/VFX projection in `ApplyExecStepImpact`); and replaced synthetic Lombardia bonus formulas/action names on `StageScene` Camp Page 0 (`_campStatusView == 2`) with live `BTL/BTLANM.BIN` Slice 0 Slot 191 `ResolveLombardiaStats()` (`HP`/`DEF`/`MGR`/`EVA` + crew `ATT`/`MAG`/`RFX`/`AIM`, `SCUS_972.03 0x2e4950..0x2e49f0`) and retail `Catalog.SkillNames[110..117]` Dragon ARM actions, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail WGT-Scaled `PartyRetailGatling` (`0x00222980`/`0x002EF6B0`), 100-FP `#26 Finest Arts` Auto-Chain (`0x002127B0`), & Live Mid-Round `Inertia Cancel` (`#30 Power Cancel`, `0x0015584C`)**: wired `Wild3Battle.PartyRetailGatling` directly into `BattleScene` (`OpenForceSubMenu` live WGT shot/FP preview, ForceSubMenu WGT FP gate, and `ApplyExecStepImpact`), added automatic `#26 Finest Arts` chaining (`LastFinestArtsTriggered`) when a 100 FP Gatling empties the ARM clip against a surviving foe (triggering `Finest Arts` banner & Fire Pillar VFX), and wired live mid-round `Inertia Cancel` (`ps_triangle` / `TryInertiaCancelNextPartyStep` calling `Wild3Battle.PartyCancelCommand`: 25 FP or 0 FP with `#30 Power Cancel`, pausing execution to re-enter the Drifter's command and seamlessly resuming remaining RFX-ordered steps), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Sandcraft Dock `cost > 0` Fix, Elemental Shell Selection, Complete `OpSubsystem` Error SFX, Horseback Melee Guard (`BattleCommandNotices[6]`), & Retail `Confirm`/`Redo` Round Review (`0x002E35DC`)**: fixed `StageScene.ConfirmSandcraftAction` (`cost > 0` instead of `cost >= 0`) so developing parts with 0 Dragon Fossils or re-buying owned unique parts is properly rejected with `Wild3Executable.UiErrorSfxId` (`0x8003`); wired Sandcraft Dock `EQUIP & LOADOUT` selection for owned Elemental Shells (`32..39`, `*xN` active badge), ARM Meister's retail `Initialize Upgrade` (`0x002E33E4`) label, and `UiErrorSfxId`/`UiCancelSfxId` across all remaining `StageScene.Subsystems.cs` rejection & cancel paths; blocked melee `PartySteal` on horseback in `Wild3Battle` and emitted retail `BattleCommandNotices[6]` (`"Melee attacks are not possible from horseback!"`) in `BattleScene`; and added `BattleScene.RequireRoundConfirm` / `OpenRoundConfirmSubMenu()` (`SCUS_972.03 0x002E35DC..0x002E35E0`: `Confirm` / `Redo`), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Post-Battle Stage BGM Resume & `BattleScene._ExitTree()` Audio Handoff Fix**: fixed a live audio race where `BattleScene._ExitTree()` unconditionally called `_audio.StopMusic()` at end-of-frame after `StageScene`'s `BattleFinished` handler queued `battle.QueueFree()` and resumed field BGM (`ResumeStageMusicAfterBattle`); tracked `_ownedBattleBgmKey` / `_handedOffToStage` in `BattleScene` (also clearing `_pendingOverlaySfxClip` and stopping SFX channels `0..7` on teardown) and tracked `_suspendedStageBgmTrack` in `StageScene` so `ResumeStageMusicAfterBattle` resumes the exact suspended playback position via `AudioDirector.ResumeMusic` instead of comparing against Victory Fanfare's `MusicKey`, verified in `tests/StageSceneContracts.cs`.
- **Retail `0x002D5A40` Arcana & `0x002D6534` Field Tool Descriptions, `Wild3World` v30 Save-Sync, `BattleScene` `RoundConfirm`/`TargetSelect` Return Navigation, & Camp Formation Parity**: decoded all 48 retail Arcana descriptions (`Wild3Catalog.ArcanaDescriptions` / `ResolveArcanaDescription`) and all 12 Field Tool descriptions (`Wild3Executable.FieldToolDescriptions`) from `SCUS_972.03`; bumped `Wild3World` `SaveVersion` to `30` to persist `SelectedSandcraftShellIndex` and `ItemSortPriority` and called `World.SyncSandcraftPartStats(Executable)` inside `RetailContent.LoadCampaign`/`LoadAutoSave`; fixed `BattleScene`'s `RoundConfirmSubMenu` `Cross` cancel (undoing the last queued command), `TargetSelect` `Cross` return to `_targetReturnMode` (`ArcanaSubMenu`/`ForceSubMenu`/`ItemSubMenu`), missing `UiErrorSfxId` on empty `OpenArcanaSubMenu`, and `Decelerate`/`Reset` target scopes while surfacing retail `ArcanaDescriptions`; and wired `ToggleCampActionOrder` (`RFX Order`/`Manual`), `CycleCampSandcraftStation`, retail Tool/Arcana descriptions, and `SYS[12]` UI SFX into `StageScene` Camp Page 0, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail `0x002E3538` 8-Element Arcana Picker (`Weaken` #57 & `Attachment` #66) & Full `Reset` (#56) Cleanup**: decoded all 8 retail Arcana element labels (`Wild3Executable.ArcanaElementLabels`: `Fire element`..`Dark element`, `SCUS_972.03 0x002E3538..0x002E3554`), added `ElementOverride` to `Wild3QueuedCommand`/`Wild3Battle.ExecuteQueuedRound`/`BattleExecStep`, wired interactive `BattleUiMode.ElementSelectSubMenu` into `BattleScene` for both single-target and Gallows `Extension` `Weaken`/`Attachment` with full `Cross` back-navigation across `ArcanaSubMenu`/`ExtensionArcanaSubMenu` ↔ `ElementSelectSubMenu` ↔ `TargetSelect`/`AllyTargetSelect`, and completed `Wild3Battle.PartyResetArcana` cleanup of `_attachedElement`, elemental boost turns, `_synchronizedEnemyToAlly`, `_invisible`, `_inspired`, and `_fullGuarding`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail `0x002E5378` Personal Skill Descriptions (60/60), `0x002E239C` Menu/Force/Vehicle/System Help (57/57), & `0x002E4E24` Prologue Titles (4/4)**: decoded all 60 cleaned retail Personal Skill descriptions (`Wild3Catalog.PersonalSkillDescriptions`, `ResolvePersonalSkillDescription`, `FormatPersonalSkillName`), all 57 Field/Battle/Force/Sandcraft/Lombardia/System/EX-File help lines (`Wild3Executable.MenuHelps` with PS2 escaped `\(`/`\)` unescaping), and all 4 Prologue titles (`Wild3Executable.PrologueTitles`: `Girl in First Class`, `Boy Who Broke In`, `A Drifter Guardsman`, `A Suspicious Intruder`); added `Wild3World.GetLearnedPersonalSkills` across all 60 retail PS including individual Status/Elemental Wards; and wired exact retail help/descriptions across `BattleScene` (Foot/Horseback/Sandcraft/Lombardia Command Cross, Force/Medium/Formation/Status sub-menus, and live System Window), `StageScene` (Camp Status Tab 1 Personal Skills, Page 1 PS Auto help, Prologue Select & Enter Name), and `TitleSequence` (Prologue Select), verified in `tests/StageContracts.cs`, `tests/TitleContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail Sandcraft (`0x002F0680`) & Lombardia (`0x002F0770`) Command Cross Parity + Gatling/Accelerator Cross Tables (`0x002EF610`/`0x002EF660`)**: decoded `Wild3Executable.SandcraftCommandCross` (5 cells at `(304,176)..(304,240)`: Top `16` Formation, Left `20` Force, Center `25` Wait, Right `24` Armament, Bottom `21` Guard), `GatlingEndCommandCross` (Left `23`), and `AcceleratorCommandCross` (Force & Guard disabled); added `Wild3BattleCommandKind.Wait` / `Wild3Battle.PartyWait` (+20 FP without ARM reload or guard reduction) and retail station/Dragon ARM splits (`AvailableSandcraftArmamentActions`, `AvailableSandcraftForceAction`, `AvailableLombardiaDragonArmActions`, `AvailableLombardiaForceActions`); and wired `BattleScene` to render Sandcraft's exact `0x002F0680` icons, seal Level 0 `Medium` in vehicle combat (`BattleCommandNotices[12]` `"It's sealed!"`), dispatch all 5 Sandcraft cells (Wait/Formation/Armament/Force/Guard) and all 5 Lombardia cells (`#110` Attack Arm / `#114` Missile Might / Dragon ARM / Force / `#111` Defend), pre-check vehicle action FP costs, keep vehicle Force menus free of Foot Drifter commands, and return from `SandcraftShellSubMenu` `Cross` to `ARMAMENT`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail Jet `Accelerator` Follow-Up Command Cross (`SCUS_972.03 0x002EF660`) & Retail `0x002DFB88` Battle/Camp Item Descriptions**: extended `Wild3QueuedCommand` (`Accelerated`), `Wild3Battle.ExecuteQueuedRound`, and `Wild3Battle.TryConsumeAcceleratorCost` so Jet's 25-FP `Accelerator` grants single-turn first-action priority and executes his chosen follow-up command on the same turn (`MenuHelps[23]`); wired `BattleScene` to enter the restricted `AcceleratorCommandCross` (`0x002EF660`, Force & Guard disabled, `Cross` returns to `ForceSubMenu`, golden glow + `Accelerator` banner on execution) and wired `Wild3Catalog.FormatItemDescription` (`0x002DFB88`) into `BattleScene` (`OpenItemSubMenu`, `OpenMysticItemSubMenu`) and `StageScene` Camp Page 0 held items, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail Interactive Multi-Target `Gatling` (`SCUS_972.03 0x002EF610`, `MenuHelps[34]`) & `TitleSequence` EX File Movie Helps (`MenuHelps[54..55]`)**: added `Wild3Battle.PartyRetailGatlingTargets` (per-shot enemy target splitting, WGT FP-per-bullet cost, `#15 Bullet Load`, and 100-FP `#26 Finest Arts` auto-chaining) and fixed `Wild3Battle.ExecuteQueuedRound` to call `PartyRetailGatlingTargets`/`PartyRetailGatling` instead of legacy flat-25-FP `PartyGatling`; wired `BattleUiMode.GatlingTargetSelect` (`GatlingEndCommandCross` `0x002EF610`, per-shot target lock with `Circle`, shot undo with `Cross`, and early `End Gatling selection.` with `Square`/`Start`) into `BattleScene` and retail `MenuHelps[54..55]` (`Opening Movie` / `Exit Movie`) into `TitleSequence`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `New Game EX` (`SCUS_972.03 0x002E239C[56]`) & Filgaia World Map Category Labels (`0x002E367C..0x002E3688`)**: decoded `Wild3Executable.WorldMapCategoryLabels` (`Town`, `Dungeon`, `Millennium Puzzle`, `Telepath Tower`) and wired them into `StageScene.RefreshWorldMapOverlay()`; wired retail `TitleSequence.StartNewGameExFromSelectedSlot` (`[L1] New Game EX` on `[CLEAR*]` Memory Card slots carrying over party Level, Gella, EX File Keys, and Bestiary via `Wild3World.StartNewGamePlus()`, plus `MenuHelps[56]` on both Title Save Manager and `StageScene` Camp Page 3); and fixed Save Manager empty-slot Copy/Delete to play `Wild3Executable.UiErrorSfxId`, verified in `tests/StageContracts.cs` and `tests/TitleContracts.cs`.
- **Retail Vehicle Action Descriptions (`0x002D7978`/`0x002D7C30`), Battle Combat Messages (`0x002DE7A8`), & Persistent EX File Lifetime Counters (`0x002E4258`, Save v31)**: decoded all 12 Sandcraft action descriptions (`0x002D7978`, actions `94..105`), all 6 Lombardia Dragon ARM / Force descriptions (`0x002D7C30`, actions `112..117`, plus `MenuHelps[40]/[42]` for `110`/`111`), all 62 retail battle combat messages (`0x002DE7A8`: `Preemptive strike!`, `Ambushed!`, `Inertia cancelled.`, `And time resumes...`, `Finest Arts`, `Steal`, `Escape`, `Not carrying any items!`), and all 10 EX File labels (`0x002E4258`: `Number of saves/continues/game overs`) in `Wild3Executable`; added persistent Save v31 `SaveCount`/`ContinueCount`/`GameOverCount` to `Wild3World` (incremented by `RetailContent.SaveCampaign`, `Wild3Battle.RetryWithGimelCoin`, and `BattleScene` Defeat exit, and preserved across `StartNewGamePlus`); and wired all descriptions, combat messages, and EX File counters across `BattleScene`, `StageScene`, and `StageScene.Subsystems`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail 55-Gear Medium Installation (`SCUS_972.03 0x002E7A88` / `0x004DDBF0`, Save v32) & Rolling Stone Music Box Playback Modes (`0x002E4168`)**: added `Wild3Executable.ResolveGearPersonalSkillId` / `IsStackableWardGear` mapping all 55 retail Gear items (`37..91`, `Moonstone`..`Sheriff Star`) to their `0x004DDBF0` Personal Skills (`0..59`) and decoded `MusicBoxPlayModeLabels` (`Single Tune`, `Continuous`, `Random`); implemented `Wild3World.AttachGearToMedium` / `RemoveGearFromMedium` / `GetMediumAttachedSkillRank` (persisted in `SaveVersion 32`, dynamically feeding into `GetPersonalSkillRank` and `#59 Gun Hero` across Medium swaps and refunding removed Gears to inventory); and wired Camp Page 1 `[G]`/`[U]` Medium Gear attach/remove (`MenuHelps[2]/[5]`) and Music Box `Left`/`Right` playback mode cycling into `StageScene` and `StageScene.Subsystems`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail 3-Slot Mid-Battle Medium Switching (`Invoke`/`Release`), `0x002E36BC` System Window Labels, & `0x002DE720`/`0x002DE8AC` Arcana Combat Messages**: decoded all 27 System Window setting/option triples (`0x002E36BC`), all 30 stat/Arcana effect messages (`0x002DE720`), and all 4 ATT/MAG doubler & barrier messages (`0x002DE8AC`) in `Wild3Executable`; upgraded `BattleScene.OpenMediumSubMenu` to display all 3 Medium slots + attached Gear counts per Drifter with `Left`/`Right` slot switching, non-colliding `Circle` Invoke, and `Square` Release (`-1`); wired `0x002E36BC` directly into `BattleScene.BuildSystemWindow` and `0x002DE720`/`0x002DE8AC`/`0x002DE7A8` into `BattleScene.FormatRetailArcanaSummary` across `Curse`, `StatusLock`, `Permanence`, `Distortion`, `Eraser`, `Hyper`, `Protect`, `Shield`, `Familiar`, `CopyAbility`, `Synchronizer`, `Exploder`, `Valiant`, `Attachment`, and `Weaken`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `0x002E4130` Shop / ARM / Sandcraft Labels, Shop Gear Personal Skills, & Interactive EX File Actions**: decoded all 30 Shop/ARM Meister/Music Box/Sandcraft Dock UI labels (`Wild3Executable.ShopAndServiceLabels` `0x002E4130`: `Buy Item`, `Sell Item`, `Upgrade`, `Initialize Upgrade`, `Parts`, `Setting`, `Specs`); surfaced each Gear's attached retail Personal Skill (`ResolveGearPersonalSkillId`) and `Buy Item`/`Sell Item` prompts in `StageScene.RefreshShopOverlay`; replaced raw C# enum names in `StageScene.Subsystems` EX File (`case 10`) with retail labels (`New Game EX` from `0x002E427C`, `Sound Test (Music Box)`, `Alternate Costumes`) and wired live interactive activation for unlocked EX extras (`SoundTest` -> Rolling Stone Music Box handoff, `Costumes` -> live field toggle, `EventTheater` -> movie playback, `NewGamePlus` -> `New Game EX`), verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete 4-Mode `OpSubsystem 0` (`SCUS_972.03 0x00228DE8..0x002296FC`, Save v33), Retail `0x002E408C`/`0x002E41F8`/`0x002E4280` Subsystem Labels, Sandcraft `Repair Ship` / `Select Crew`, & Live Music Box Auto-Advance**: decoded `NameEntryAndGardenLabels` (`0x002E408C`, 20 entries), `MediumGunnerTrainLabels` (`0x002E41F8`, 9 entries), and `SandcraftDockLabels` (`0x002E4280`, 9 entries) in `Wild3Executable`; added persistent Save v33 custom NPC Name Tag names (`104` Filgaia NPCs, max 9 chars, consuming `Name Tag #35` on change and reflected live in `<04>N` dialogue via `Wild3EventVm`) and custom Arcana names (`48` Arcana, max 12 chars, applied live via `Wild3Catalog.ResolveMemberArcana` across Camp & Battle) in `Wild3World`; added runtime event-image string buffer writeback (`WriteImageString`/`ReadImageString`/`CompareImageStrings`) in `Wild3EventVm`; upgraded `StageScene.NameEntry` & `OpSubsystem 0` (`V[1]=0..3`) with Space (`' '`) typing, dynamic `8`/`9`/`12`/`15`-character input boxes, and exact retail `strcmp` password validation (`ACC=0` match / `ACC=1` mismatch or cancel, verified live against `d13.bin` `"Guiding Word"`); wired retail labels across Secret Garden, Sandcraft Dock (plus `[L1] Repair Ship` & `[R1] Select Crew`), Guardian Lord, Gunner's Heaven, and Train Network; and wired live 60Hz `Continuous`/`Random` Music Box track auto-advance in `StageScene._Process`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Per-Town `V[60..69]` Script-Voiced Shop / ARM Meister / EX File Prompts, `OpSubsystem 3` `V[1]` Buy/Sell Dispatch, & Retail Memory Card / PS / Formation Labels (`0x002E40DC`, `0x002E4234`, `0x002E3578`, `0x002E35B0`)**: decoded `MemoryCardLabels` (`0x002E40DC`, 20 entries), `MemoryCardManageLabels` (`0x002E4234`, 9 entries), `PersonalSkillMenuLabels` (`0x002E3578`, 7 entries), and `FormationMenuLabels` (`0x002E35B0`, 3 entries) in `Wild3Executable`; wired `OpSubsystem 3` `V[1]` (`0=Buy`/`1=Sell`) and each town's `V[60..69]` voiced dialogue lines (`ReadScriptVoiceString`) into `StageScene` Shops, ARM Meister (`t01..t10` unique lines such as `"Thanks!"`/`"Here you go!"`), and `t98` EX File; and wired retail Memory Card and `Action Turn` labels across `StageScene.Subsystems`, `TitleSequence`, and `BattleScene`, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete Retail System Window Parity (`ControllerCustomize` & `ScreenCustomize` in Camp Page 3 & `SettingsDialog`) & `0x002E3624`/`0x002E3664`/`0x002E34D4` Label Tables**: decoded `ControllerCustomizeLabels` (`0x002E3624`, 14 entries), `AdjustScreenLabels` (`0x002E3664`, 5 entries), and `ResultsAndStatusLabels` (`0x002E34D4`, 22 entries) in `Wild3Executable`, and wired `ControllerCustomize` (`[9]`) and `ScreenCustomize` (`[0]`) toggles into both `StageScene` Camp Page 3 and `SettingsDialog`, achieving 100% parity across all retail System Window bits (`0..6`) in Camp, Battle, Title Settings, and Save persistence, verified in `tests/StageContracts.cs` and `tests/StageSceneContracts.cs`.

- **Live Retail `ControllerCustomize` (`0x002E3624`) & `AdjustScreen` (`0x002E3664`) Sub-Screens (Save v34), Complete Wiring of All `Wild3Executable` UI Tables (`0x002E4234`, `0x002E3578`, `0x002E34D4`, `0x002E3390`, `0x002E33B8`)**: decoded `CampItemMenuLabels` (`0x002E3390`, 9 entries) and `ForceAbilityMenuLabels` (`0x002E33B8`, 3 entries) in `Wild3Executable`; added Godot-free `Wild3ControllerAction` bijective 10-button remapping and `ScreenOffsetX`/`ScreenOffsetY` (`-32..+32` px) persistence (`SaveVersion = 34`) in `Wild3World`; wired live interactive `Controller Customize` (`[C]` on Camp Page 3, live remapped `StageScene._UnhandledInput` field controls, `Default Position`/`Saved Position`/`Save and Quit`/`Quit w/o Saving`) and `Adjust Screen` (`[S]` on Camp Page 3 + live `StageScene.ApplyFieldScreenOffset` and `BattleScene.LayStatusOverPicture` shift) across `StageScene`, `BattleScene`, and `SettingsDialog`; and wired `MemoryCardManageLabels` (`0x002E4234`, including `[L1]` Copy / `[R1]` Delete on `OpSubsystem 2`), `PersonalSkillMenuLabels` (`0x002E3578`), `ResultsAndStatusLabels` (`0x002E34D4`), `CampItemMenuLabels`, and `ForceAbilityMenuLabels` across `TitleSequence`, `StageScene`, `StageScene.Subsystems`, and `BattleScene` (0 unwired `Wild3Executable` label tables), verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, `tests/TitleContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Interactive Retail Manual Personal Skill Allocation (`0x004DDBF0` / `0x002E3578`), Retail Analyze Affinity (`0x002E3448`), Lombardia Crew Parameter Tooltips (`0x002E33C8`), & Enemy Power Labels (`0x002E3604`)**: decoded `LombardiaAndTopMenuLabels` (`0x002E33C8`, 24 entries), `AnalyzeAndMediumLabels` (`0x002E3448`, 35 entries), and `EnemyPowerLabels` (`0x002E3604`, 3 entries) in `Wild3Executable`; added `Wild3World.GetAvailablePersonalSkills` (`0..59` with exact `0x004DDBF0` `PsCost`/`MaxRank`) and `Wild3Enemy.FormatRetailAffinitySummary` (`Weakness`, `Halved`, `Resistant`, `Absorbed`, 8 retail element names); wired Camp Page 1's interactive Manual Personal Skill allocation sub-screen (`[P]` Manual PS, `[O]` Allocate, `[K]` Reset) and Lombardia retail crew parameter tooltips in `StageScene`, plus retail Analyze/Invoke/Release/Enemy Power labels in `BattleScene`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Interactive Retail Camp Item Inventory (`0x002E3390` / `0x002DFB88`) & Live Battle System Window `Adjust Screen` (`0x002E3664`)**: added Godot-free `Wild3World.UseItemOutOfBattle` supporting berries, Ambrosia, Revive Fruit, Nectar, all 8 status remedies, LVL Apple, Tiny Flower, Growth Egg, Migrant Seal, Grab Bags, and direct Gear (`37..91`) equipping; wired interactive Camp Page 0 Item Inventory (`[I]` browse/sort/target/use with live `0x002DFB88` item descriptions) into `StageScene`; and wired live D-Pad interactive `Adjust Screen` (`ps_square` on row 7, live `_statusLayer` shift, `Default Position`, `Save and Quit`, `Quit w/o Saving`) into `BattleScene.SystemWindowInput`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03 0x002DD210` Copied Enemy Power Descriptions (`+0x2E`), Live Battle System Window `Controller Customize` (`0x002E3624`), Camp Item `Move` (`0x002E3390[2]`, Save v35), & Retail Luck / Sandcraft Load / Parameter Subtitle Labels (`0x002EFE00` / `0x002E36A8` / `0x002E3728`)**: decoded `Wild3ActionRecord.DescriptionIndex` (`+0x2E`, `0x001E9128`) and all 99 `EnemyPowerDescriptions` (`0x002DD210`), 5 `LuckRatingLabels` (`0x002EFE00`: `WORST`..`BEST`), 3 `SandcraftLoadLabels` (`0x002E36A8`: `Payload`, `(Weight)`, `Load`), and 10 `ParameterSubtitleLabels` (`0x002E3728`: `(Defense)`..`(Accuracy)`) in `Wild3Executable`; added Godot-free `Wild3World.MoveHeldItem` (persisted in `SaveVersion 35`, reset by `Sort`) wired into `StageScene` Camp Page 0 Item Inventory (`[Sq/M] Move`) and `BattleScene` Item/Mystic sub-menus; upgraded `BattleScene.SystemWindowInput` Row 1 (`ps_square`) to a full live interactive `Controller Customize` editor (`0..9` bijective remap, `Default Position`, `Saved Position`, `Save and Quit`, `Quit w/o Saving`); surfaced retail `0x002DD210` Copied Enemy Power descriptions, `FP Required`, `WORST`..`BEST` Luck ratings, Sandcraft load labels, and Parameter subtitles across `BattleScene` and `StageScene`; and added missing `UiErrorSfxId`/`UiConfirmSfxId` cues in Camp orb/egg/EX-extra actions, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Interactive Camp Page 1 3-Slot Guardian Medium Manager (`SCUS_972.03 0x002E3448` / `0x004DD5C0`), Camp Page 0 `Key.T` Unshadowing, Camp Page 1 `[5]` `CRT` ARM Upgrade, & Full 8-Element Bestiary Affinities**: added `Wild3ElementAffinities.FormatRetailSummary` in `Wild3MonsterArchive.cs` and wired full 8-element `Weakness`/`Halved`/`Resistant`/`Absorbed` + `ATT/DEF/MAG/MGR/RFX` stat rows into Camp Page 2 Bestiary; added interactive `OpenCampMediumManager()` (`[M]` on Camp Page 1) surfacing all 12 Guardian Mediums, party ownership, attached Gear counts, retail `0x004DD5C0` percentage stat modifiers, and live 3-slot `Invoke`/`Release`; fixed the Camp Page 0 `Key.T` dead-input shadow (moving Teleport Orb shortcut to `Key.B` so `[T]` cycles Character Status sub-tabs); and added `Key.Key5` (`CRT`) ARM tune-up shortcut on Camp Page 1, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Interactive Camp Medium Gear Installer (`0x002E7A88`), 440-Entry Monster Bestiary Browser (`BTL/BTLMON.BIN`), & Complete Camp UI SFX**: added `OpenCampGearManager()` (`[H]` on Camp Page 1 / `[G]` inside Medium Manager) to browse held retail Gears (`37..91`) with their Personal Skill names (`0x002E4F94`) & descriptions (`0x002E5378`) and attach/remove Gears on any Medium (`0..11`); added `OpenCampBestiaryBrowser()` (`[B]` on Camp Page 2) with scrollable defeated-monster browsing, full `ATT..EVA` stats, 8-element `FormatRetailAffinitySummary`, Drop/Rare Drop/Steal/Steal2, and live Bounty claims; and added missing `SYS[12]` UI SFX to `RefundCampArm`, `UseCampMigrantSeal`, `ClaimSelectedBestiaryBounty`, `ReloadAllCampArms`, and `CycleCampBestiary`, verified in `tests/StageSceneContracts.cs`.

- **Interactive Retail Camp Formation Manager (`0x002E35B0` / `0x002E4288`), Bijective Manual Action Turn Permutation (`Save v36`), Camp System Window (`0x002E36BC` / `MenuHelps[43..51]`), & Camp Item Helps (`0x002E2360`)**: decoded all 10 retail Camp Item & Sandcraft Formation help lines (`Wild3Executable.CampItemMenuHelps` at `SCUS_972.03 0x002E2360`) and surfaced them live in `StageScene` Camp Page 0 Item Inventory (`Use`/`Move`/`Sort` priorities) and Formation Manager; added bijective per-Drifter `ManualActionOrder` (`0..3`, persisted in `SaveVersion 36`) in Godot-free `Wild3World`, honored live in `Wild3Battle.GetTurnOrder()` and interactive mid-battle `BattleScene.FormationSubMenu` (`[#1..#4]` rotation via `Left`/`Right`/`Square`); added `StageScene.OpenCampFormationManager()` (`[F]` on Camp Page 0: Action Turn `RFX Order`/`Manual`, per-Drifter Front/Back Row, `#1..#4` Manual Order, and Sandcraft Crew Stations), `StageScene.OpenCampSystemMenu()` (`[Y]` on Camp Page 3: full D-pad retail System Window with `0x002E36BC` labels, `MenuHelps[43..51]`, and seamless round-trip into `Controller Customize` & `Adjust Screen`), and missing `SYS[12]` UI SFX on `UseCampHealBerry` & `CycleCampSaveSlot`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Interactive Camp Force Ability & Field Tools Browser (`0x002E33B8` / `0x002D6534`), Solo-Prologue Tool Cycling Fix, Camp Page 2 8-Bed Secret Garden Shortcut, & 100% Camp UI SFX**: fixed `Wild3World.CycleActiveTool` to index `_activeToolSlots` by `ActiveLeaderDrifterId` (matching `ActiveTool` during solo prologues) and added `SetActiveToolSlot`; wired `Wild3Executable.ForceAbilityMenuLabels` (`FP Cost` / `All`) into `BattleScene.OpenForceSubMenu` (Guardian Summon & Draconic Gun Blaster) and added `StageScene.OpenCampForceToolsViewer()` (`[A]` on Camp Page 0: displaying each Drifter's Lv1–4 Force Abilities with `0x002E33B8`/`MenuHelps[20..25]` + interactive 3-tool equipping with `0x002D6534` descriptions); added `StageScene.OpenCampRetailSecretGarden()` (`[G]` on Camp Page 2 launching `OpSubsystem 1` 8-Bed Secret Garden directly) and completed retail `SYS[12]` UI SFX across all remaining Camp Menu actions (`UseCampTentRest` -> `InnRestSfxId 0x8009`, `UpgradeCampArm`, `UpgradeCampTransport`, `CycleCampMedium`/`Secondary`/`Tertiary`, `HarvestCampGarden`, `TendCampGarden`, `CycleCampGear`, `ToggleCampCostumes`, `UseCampRelicOrGrabBag`, `CycleCampPage`), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail EX File & Personal Skill Auto Labels Across Title/Camp/Subsystems, `SettingsDialog` Offset & Action-Turn Parity, & Title Save/EX UI SFX Fixes**: added `Wild3World.FormatExExtraLabel` / `FormatUnlockedExExtras` so `TitleSequence`, `StageScene` Camp Page 3, and `StageScene.Subsystems` display clean retail `0x002E4258` EX File names instead of raw C# enum flags (and removed raw `.PSS` filenames from the player-facing Anime Theater list); wired `Wild3Executable.PersonalSkillAutoLabels` across all 3 Camp Personal Skill views in `StageScene`; fixed `TitleSequence` EX Unlock (`UiConfirmSfxId`/`UiErrorSfxId`), Save Delete (`UiConfirmSfxId`), and Save Manager Cancel (`UiCancelSfxId`) UI SFX; and added live `ScreenOffsetX`/`ScreenOffsetY` sliders (`-32..+32` px) and `ManualActionOrderToggle` into `SettingsDialog`, verified in `tests/BoundaryContracts.cs` and `tests/TitleContracts.cs`.

- **Clean Retail World Map / Memory Card Labels & Complete Shop / World Map / Millennium Puzzle `SYS[12]` UI SFX**: removed internal `Map Slices`, `Overworld Cells`, `.bin` stage names, and raw `Stage XX/YYY` debug strings from `StageScene.RefreshWorldMapOverlay`, `TravelToWorldMapPin`, `TravelToSelectedLandmark`, and `StageScene.Subsystems` Memory Card slot summaries (resolving retail stage titles via `Wild3StageTitle` + chapter & play time); wired missing `SCUS_972.03 SYS[12]` UI SFX (`UiWindowOpenSfxId`, `UiCursorSfxId`, `UiConfirmSfxId`, `UiCancelSfxId`, `UiErrorSfxId`) into `OpenShopKind`, `CycleShopKind`, `SelectWorldMapLandmark`, `TravelToSelectedLandmark`, `TravelToWorldMapPin`, `OpenMillenniumPuzzleOverlay`, `CloseMillenniumPuzzleOverlay`, and `StepMillenniumPuzzleCursor`, verified in `tests/StageSceneContracts.cs`.

- **Retail ARM Weapon Names (`SCUS_972.03 0x002D6774`), Core/Parameter Stat Labels (`0x002E9B50` / `0x002E9B70`), Clean Retail Title/Camp/Battle Strings, & Complete `SettingsDialog` UI SFX**: decoded all 5 retail ARM weapon names (`Wild3Executable.ArmWeaponNames`: `Rapier Ez`, `Airget-lamh B/V2`, `Gungnir HAG35`, `Coyote M17F Mod`, `Bantorain 93R`), 7 core stat labels (`0x002E9B50`: `ATT..EVA`), and 10 parameter stat labels (`0x002E9B70`: `DEF..AIM`); fixed Virginia (`Rapier Ez`) and Gallows (`Coyote M17F Mod`) ARM names in `Wild3World` + `SyncRetailArmNames` across `RetailContent` boot/load; replaced raw `Stage #XX` and generic Prologue gear labels in `TitleSequence`, raw C# enum PS names in `StageScene.LearnNextCampPersonalSkill`, raw `None` element & raw enum `FullGuard`/`LockOn`/`DraconicGunblaze` queue/undo labels in `BattleScene`, and wired `0x002E9B50`/`0x002E9B70` into Camp Status & Bestiary; and wired retail `SCUS_972.03 SYS[12]` UI SFX (`UiWindowOpenSfxId`, `UiCursorSfxId`, `UiConfirmSfxId`, `UiCancelSfxId`) natively through `wol-engine` `AudioDirector` across `SettingsDialog`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, `tests/TitleContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Complete Retail Battle Stat/Barrier/Combat Messages (`SCUS_972.03 0x002DE720`, `0x002DE8AC`, `0x002DE7A8`) & Force Sub-Menu Tooltips**: expanded `BattleScene.FormatRetailArcanaSummary` to format `Fragile` (`DEF decreased by 50%.`), `FeebleMind` (`MGR decreased by 50%.`), `Slow`/`Decelerate` (`RFX decreased by 50%.`), `Quicken` (`RFX increased by 50%.`), `Lucky` (`LCK increased by one level.`), `Revive` (`revitalized!`), `Inspire` (`doubled MAG damage!`), `Reset` (`returned to normal!`), and failed `CopyAbility` (`has no enemy power you can acquire!`) directly from `SCUS_972.03`; wired Lombardia `#112/#113/#115` retail barrier/MAG-doubler messages, `#117` retail `Draconic Gun Blaster` name, `BattleCombatMessages[16]` (`Insufficient FP!`), `[24]` (`No bullets!`), and `[59]` (`ARM not loaded!`) across `Gatling`/`LockOn`/`Accelerator`/`FullGuard`/`VehicleAction`; and wired Sandcraft Force `0x002D7978` descriptions and `Finest Arts` `0x002E5378` description into `BattleScene.OpenForceSubMenu`, verified in `tests/StageSceneContracts.cs`.

- **Live Retail Personal Skill & Status Battle Feedback (`#24 ATT Blocker` vs `#44 Arcana Blocker`, `#25 Defender`, `#29 Resurrection`, `#33 SOS Support`, `BattleCombatMessages[2/35/54]`)**: added `Wild3Battle.LastAttackBlockedByArcana` and per-turn `LastSosSupportTriggered` reset; wired live `BattleScene.ApplyExecStepImpact` visual & retail log feedback distinguishing `#24 ATT Blocker` vs `#44 Arcana Blocker` (with Guard Shield VFX), `#25 Defender` cover interception, `#29 Resurrection` revival (`BattleStatEffectMessages[24]` `revitalized!`), `#33 SOS Support` (`BattleCombatMessages[35]` `Your comrades come to the rescue!`), SOS danger transitions (`BattleCombatMessages[2]` `is in danger!`), and status-cancelled enemy turns (`BattleCombatMessages[54]` `'s action is cancelled!`), verified in `tests/BoundaryContracts.cs`.

- **Complete Retail `SCUS_972.03` (`0x00468950`) Enemy Action Matrix (`TargetScope 2`, `Flags0`/`Flags1`, `SpecialFormula`, Enemy Buffs/Reflect, Party Debuffs/Eraser, & Live Combat Messages)**: fixed `Wild3ActionRecord.TargetsSelfOrAllies` to include `TargetScope == 2` (restoring retail enemy `#757 Shield`, `#758 Protect`, `#762 Heal`, `#768 Turbulence`, `#769 Quick`, `#775 Reflect`, and `#777 Hyper`) and decoded all `Flags0`/`Flags1` semantic bits (`IsHeal`, `DrainsFp`, `DrainsExp`, `EscapesBattle`, `DrainsHp`, `IsGravityOrFractional`, `StealsItem`, `StealsGella`, `ShiftsWeaknessOrMode`); added enemy buff state (`DefenseBoosted`, `MagicDefenseBoosted`, `EvaBoosted`, `SpeedBoosted`, `Reflecting` bouncing single-target `PartyArcana` back to the caster) and party stat debuffs (`_partyFragile`, `_partyFeebleMind`, `_partyEvaHalved`, `_partySlowed`) plus full `ExecuteRetailEnemyAction` support for `SpecialFormula` (`Grav`/`Graviton`/`Divide Shot`/`Barrier Flood`, `HP Robber`/`Bloodsucker`, enemy healing formulas `10`/`17`/`28`/`29`, heavy boss formulas), enemy Item/Gella steals (`#345`/`#346`/`#496`/`#698`), FP/EXP drains (`#204`/`#443`), `#772 Eraser`, `#781` weakness shift, and `Flags0 & 0x10` enemy escapes; and wired live `BattleScene` retail `0x002DE7A8`/`0x002DE720` combat feedback (`was stolen!`, `Gella were stolen!`, `escapes!`, `'s EXP decreased!`, `'s ability is sealed away!`, `'s ability surged!`, `Loses resistance to %% element.`, `elemental properties added!`, enemy Reflect bounce, and stat buff/debuff/Eraser callouts), verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03` Battle Field Zones (`Flags1 & 0x20`), Multi-Enemy Combos (`Flags1 & 0x02`), Enemy Guard Stances (`Flags0 & 0x20`), & Boss/Ambrosia Combat Messages (`0x002DE7A8[45..51, 57]` / `0x002DE720[25]`)**: added `Wild3BattleFieldZone` supporting all 9 retail field/zone actions (`#365 Water Zone`, `#366 Flaming Zone`, `#367 Freezing Zone`, `#404 Anti-Arcana Zone` sealing Arcana until `#56 Reset`, `#452 Contaminated Crust`, `#497 Defense Field`, `#498 Resistance Field`, `#499 Haste Field`, `#621 Thunder Zone` with 1.5× matching elemental damage), multi-enemy combo power scaling (`#248`/`#610`/`#720`), enemy guard/cover stances (`#337`/`#357`), enrage & party EXP drain (`#662`/`#444`), `#418 Fortress of the Gods` low-HP malfunction restriction (`BattleCombatMessages[57]`), `#504 Nega Filgaia splits in two!` dual-element resonance (`BattleCombatMessages[45..51]`), and `Ambrosia` (`BattleStatEffectMessages[25]` `fully reactivated!`), verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Complete Retail `SCUS_972.03` `SpecialFormula` Matrix (`0x004DB580` / `0x0020F0B0`), `Flags0 & 0x40` Non-Damaging Telegraphs, Gremlin ARM Jam (`0x00198AE0`), Leprechaun Arcana Seal (`0x00198BA0`), Buer Entrance Light (`0x0024A2C0`), & `Insufficient MTC!` Feedback**: implemented all exact retail `SpecialFormula` handlers in Godot-free `Wild3Battle` (`SF=14` Formation full-HP heal + KO ally revive, `SF=17` 100% Max HP heal & Formation `34` Tatzelwurm cumulative damage heal, `SF=19` Outer World 50% HP, `SF=20` Insect Breath -> 1 HP, `SF=21` Leyline Cannon `LivingEnemyCount` scaling, `SF=22` Rotten Breath/Barrier Storm `Hp/MaxHp` scaling, `SF=23` Spontaneous Combustion `FireWard + ElementalWard` 25%/rank reduction, `SF=24` Gella Storm `Gella % 10000`, `SF=25` Devour `+missingHp` + drain, `SF=26` Go Gob-to-Gob! HP equalization damage/heal, `SF=27` Scale Guard/Book of Prayer `DEF=999/MGR=999`, `SF=28` Vitalizer diminishing 50/25/12/6/3/1/0%, `SF=29` Life is beautiful. 100% ally heal, `SF=30` Combine Together ally merge, `SF=31` Count Counter `HitsTakenCount` scaling, `SF=32` HP Robber missing-HP drain, `SF=33` Energy Buster Luck-checked level-floor EXP wipe, `SF=34` Kirlian Buster `KoCount 0->1` Effective Max HP clamp); added `Wild3ActionRecord.IsMessageOnly` (`Flags0 & 0x40`, 32 actions) so enemy telegraphs/idles never deal unintended damage or emit false miss messages; wired Gremlin (`#122`) `IsArmJammed` (`BattleCommandNotices[5]` `The ARM is jammed!`), Leprechaun (`#121`) `IsArcanaSealedByEnemy` (`BattleCommandNotices[3]/[4]` `Arcana is sealed!`/`Enemy power is sealed!`), and Buer (`Formation 81`) entrance-light opening notice (`BattleCombatMessages[56]`) across `Wild3Battle` and `BattleScene`; and wired `BattleCombatMessages[23]` (`Insufficient MTC!`) + `UiErrorSfxId` into `StageScene.TryCancelEncounter()`, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail End-of-Round Monster Regeneration (`Troll`/`Hyperion`/`Afro`), `Nega Filgaia` (`#377`/`#378`) Per-Member `Count Counter` (`0x0024A140..0x0024A250`), & Live `BattleCounter` AI State Machines (`0x005BEAE0`)**: added `Wild3Battle.ExecuteEndOfRoundMonsterMechanics()` (`Wild3EndOfRoundMonsterEvent`) executing data-driven `BTLMON.BIN` `DeathOrScripted` non-counter self-regeneration (`#133 Troll`/`#134 Hyperion` `#556 Restoration`, `#369 Afro` `#352 Healing Factor`, blocked by `Disease`) and `Nega Filgaia` (`#377`/`#378`) per-member `BattleCounter[0..7]` retaliation via `#505 Count Counter` (`SF=31`); wired live `BattleCounter` AI progression across `Tatzelwurm` (`#24`, `BattleCounter[1] == 5` -> `#202 Recovery`), `Chameleon Man` (`#105`, `BattleCounter[0]` toggle -> `#441 Backstab`), and `Slickster` (`#328`, phase toggle); and wired end-of-round visual popups, Glow Light/action VFX, and log feedback into `Wild3Battle.ExecuteQueuedRound()` and `BattleScene`, verified in `tests/BoundaryContracts.cs`.
- **Retail `SCUS_972.03` `Misery` (`Heartbroken...`) Force/Arcana Gating (`0x00222750..0x0022277C`), Pre-Priest Level-0 Medium Notice (`0x00189100..0x0018914C`, `Flag[100]`), & `0x002EFEB0` Battle Treasure-Chest Trap Warning Preview (`0x002322E0..0x002323B0`)**: decoded the 12-entry `0x002EFEB0` trap-preview table (`Wild3Executable.BattleChestTrapPreviewIndices` / `FormatBattleChestTrapWarning`, mapping traps `0..11` to `"<TrapName> trap is set."` including exploding trap `11` previewing as `"Booby trap is set."`) and wired `BattleChestTrapWarningLabel` into `BattleScene.OpenBattleChestPrompt()` plus `BattleCombatMessages[61]` (`"Treasure chest exploded."`) on Results Page 1; enforced `Wild3Battle.IsHeartbroken` (`Wild3Status.Misery`) across all Force, Arcana, Enemy Power, Auto-Battle, and `BattleScene` Command Cross cells (`2` & `4`) emitting `BattleCommandNotices[2]` (`"Heartbroken..."`); and wired `BattleCommandNotices[7]` (`"Only available through the power of a priest."`) on Level 0 `Medium` when `Flag[100]` is clear, verified in `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03 0x002480A0` Post-AI Boss & Monster Override Engine, `0x0058E8B0` `BattleFlagBit0` Field-Zone Sync, `0x0021A0E0`/`0x0021A4A0` Specific Buff/Debuff AI Rules, & Todd `#370` Regen Fix**: wired `BattleFlagBit0Set` directly to `ActiveFieldZone` activation and `#56 Reset` / retry cleanup (fixing all 11 Zone-casting monsters and `F#67 Ring Keeper`); wired exact `SelfHasBuffId`, `SelfHasDebuffId`, `PartyHasBuffId`, and `PartyHasDebuffId` into `Wild3Battle.BuildMonsterAiContext` (restoring `Spartoi`/`Helterskelter`/`Gasher Skeleton` `RFX+` -> `#344 Geist Gust` and `Elbucky`/`Gamygyn` `DEF-` -> `#691`/`#495 Devour`); fixed `ExecuteEndOfRoundMonsterMechanics` to allow `CounterChance == 0` so `Todd` (`#370`) regenerates via `#352 Healing Factor` while excluding `Humpty` (`#127`); implemented all `SCUS_972.03 0x002480A0` post-AI overrides (`F#46`/`F#47` Janus Trinity ally guard, `F#48`/`F#62`/`F#69`/`F#87` Schrodinger's Family combo guard, `F#50` Demon Janus HP-scaled `#252 Rising Nova`, `F#51` Robed Woman, `F#54` King of Angolmois, `F#61`/`F#66`/`F#71` Asgard including `#402 Wide Barrier` ally barrier & form shift, `F#67` Ring Keeper, `F#78` Malik `#361 Tri-Injury`, `F#92`/`F#93` Zeins, `F#107` Nebiros 4-element cycle, `F#311` Humpty -> Dumpty `#436 Critical Heal`, `M#234 Blue Book` -> `M#172 Spartoi` `#40 Quicken` combo, `M#411..#418` Drifter Doppelganger equipped-Arcana mirroring, and `M#381` Nega Filgaia 4-body elemental clone matching); and exposed `LastEnemyAllyTargetIndex` so `BattleScene` projects ally heal/buff popups & VFX onto the actual healed/buffed enemy, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03` Boss Combat Lifecycle (`0x00248ED0` Round-Start, `0x00249170` Cover/Intercepts & Tiamat `Final Disaster`, `0x0024A360` End-of-Round Phase Shifts, & `0x0024A940` On-Death / `F#128` 4-Orb Unseals)**: implemented Godot-free pre-action boss cover/target-redirect intercepts in `Wild3Battle` across `PartyAttack`, `PartyGatling`, `PartyRetailGatling`, `PartyRetailGatlingTargets`, `PartyLockOn`, and single-target `PartyArcana` (`F#47 Janus` `#681 Oops, sorry!`, `F#66 Asgard` `#682 Auto Defender`, `F#89 Sadas` `#683 You ain't layin' a finger on him!`, `F#126`/`F#127 Nega Filgaia` `#684 Sacrifice`) plus `M#309 Tiamat` slot-7 `Flags[891..897]` `#572..#578 Final Disaster` chaining; added `ExecuteRoundStartBossMechanics()` (`F#85 Humbaba` `#438 The stench of death!`, `F#91/92/93 Zeins` `#446 Prepare Intercepts`); expanded `ExecuteEndOfRoundMonsterMechanics()` with `F#59/60` Mono/Hecto-eye Titan `1.1f` ATT/MAG ramp, `F#61/66` Asgard 3-round High-Power Barrier decay, `F#81` Buer / `F#86` Chameleon Man / `F#98` Ose form/stealth reversion, `F#88` Lombardia airborne cycle (`Turn % 9 == 7` / `Turn % 9 == 1`), `F#119` counter reset, `M#44` Virsago EVA clear, and `M#199` Decarabia / `M#200` Dantalion alternating `DEF=999/MGR=0` ↔ `DEF=0/MGR=999` form flips; added `ProcessRetailOnEnemyDeathHooks()` updating `BattleCounter` across `F#32/46/48/62/66/69/76/80/87/92/97/115` and implementing `F#128` Final Boss Nega Filgaia's 4 Elemental Orbs (`Vanda`/`Krukmer`/`Matricaria`/`Oricoflagamus`) stat & elemental resistance unsealing; and wired live round-start, cover-redirect, and seal-break VFX + retail `BattleCombatMessages[45..53]` callouts into `BattleScene`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail Explorer Key Items (`#29 Tracker`, `#30 Map Scope`, `#31 World Screen`, `#32 Call Whistle`, `#33 Item Scope`, `#36 Sonar Kit`, `#106 Warp Star`) & Battle/Mystic `#16 Tiny Flower`**: wired `Wild3ItemIds` and `Wild3World` Explorer flags plus `UseCallWhistle()` (summoning unlocked Horse on Overworld) and `UseWarpStar(exe, stationIndex)` (warping to unlocked retail `0x002F2130` Filgaia Train Stations); wired `#16 Tiny Flower` into `Wild3Battle.PartyUseTinyFlower`, `IsMysticItem`, `PartyMystic` (party-wide +1 Luck), `ExecuteQueuedRound`, and `BattleScene` (`BattleItems`, `ResolveDefaultAllyTarget`, `LUCK UP!` / `PARTY LUCK UP!` popups + `BattleStatEffectMessages[22]`); and wired `StageScene.UseSelectedCampItem`, `UseCampCallWhistle`, `UseCampWarpStar`, `PingFilgaiaSearch` (`Item Scope` hidden field item discovery), and Overworld `_compassLabel` (`Map Scope` coords, `Tracker` route count, `Sonar Kit` nearest hidden landmark bearing), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Complete Retail 12-Guardian Catalog (`0x002DFAFD` / `0x002D9D50` / `ItemDescriptions[243..254]`), `#17 System Chronos` Time-Stop, `#19 Justine Attack` Instant-KO, Non-Elemental `#16 Lucky Shot`, & Airborne/Invulnerable Battle Visuals**: fixed `Wild3Catalog.MediumNames` to decode all 12 retail Medium item names from `0x002DFAFD` (`Terra Roar` .. `Lust Jaw`), parsed all 12 retail Guardian names (`Grudiev`, `Dan Dairam`, `Stare Roe`, `Chapapanga` alongside the 8 base entries) with `ResolveMediumItemName`/`ResolveMediumDescription`, and aligned `StageScene.Subsystems` Vitalize names; implemented Dan Dairam's `#17 System Chronos` (`0x0015A960`/`0x00194D50`, preserving FP to take solo bonus turns at `-25 FP/turn` while freezing enemies, allies, and EOR monster hooks across `Wild3Battle` & `BattleScene`), Justine's `#19 Justine Attack` (`0x002097A0`, boss/airborne-immune instant KO with `FP + 10*weak - 5*resist/null/absorb` chance), non-elemental `#16 Lucky Shot` damage (`0x00468950` `ElementBits == 0`), and `Airborne`/`ScriptedInvulnerable` elemental-absorb immunity plus live `BattleScene` `+18f` airborne elevation and `OUT OF REACH` / `TIME STOP!` / `FALLEN!` popups, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Complete `SCUS_972.03 0x00248ED0..0x0024B1A8` Boss Lifecycle Parity (`BattleRoundCount`, Tiamat Unsealed Polarity, `F#36`/`F#86`/`F#88`/`F#90`/`F#91`/`F#97`/`F#121`/`F#126`/`F#1101`)**: added dedicated 1-based `Wild3Battle.BattleRoundCount` (`SCUS_972.03 0x005BECE8`) across `F#85 Humbaba` (`round % 3 == 0`), `F#93 Zaverga Zein` (`round != 4`), `F#126 Nega Filgaia` Spirit Servants (`Servant 0` skips physical cover on `round % 3 == 0`, `Servant 2` skips magic cover on `round % 4 == 0`), `F#88 Lombardia` (`round % 9 == 7` untargetable airborne, `round % 9 == 1 && round > 1` lands), and `F#1101 Siegfried` (rounds 1..3 `ScriptedInvulnerable`, cleared at end of round 4); fixed `M#309 Tiamat` (`0x00249274 bnel v0, zero`) seal-flag polarity so unsealed `Flag[891..897] == 0` unleashes `Final Disaster` slots `6..0` and broken seals `!= 0` skip them; enforced `ScriptedInvulnerable || Airborne` immunity in `ApplyEnemyDamage` and wired `F#86 Chameleon Man` `#440 Mimetic Stealth` 2-round camouflage, `F#121 Nega Filgaia` `#508 "The core is exposed!"` EOR telegraph, `F#36 Goldrake` (`0x0024AB80`) on-death Form 0 -> Form 1 shift with HP refill, `F#90`/`F#97` Melody death `#56 Reset` (`0x0024AAA0`), `F#91 Ephrem Zein` guaranteed `#134 Dragon Idol` spoil (`0x0024B11C`), and cover interception on `PartyFinestArts`/`PartyReplay`/`PartyValiant`/`PartyUseCopiedEnemyPower`; and wired EOR boss state-machine banners & VFX in `BattleScene`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Complete Retail 12-Tool Field Mechanics (`SCUS_972.03 0x002D6478` / `0x002D6534`), Field Camp Item Dispatch (`Gimel Coin`, `Relic Coin`, `Tracker`, `Map Scope`, & Universal `AcceptsKeyItem` `V[125]`), Block 1 `ScreenTint`, & Clean `TitleContracts` Exit**: updated `StageScene.UseFieldTool()` to resolve all 12 tool labels directly from `SCUS_972.03 0x002D6478` (replacing non-retail `Lighter`/`Detector`/`Accelerator` and bogus Steady Doll landmark strings), wired Gallows's `Kramer Dolls` (`#11`) live monster attraction (`EncounterWarningActive` + `EncounterWarningSfxId`), Jet's `Radical Sneakers` (`#5`) forward walkmesh dash-ram + `1.8×` walk speed, Clive's `Grappling Hook` (`#8`) anchor zip, Gallows's `Steady Doll` (`#10`) remote non-contact actor manipulation, and Jet's `Radar` (`#4`) chest + sealed-target scan; wired `Gimel Coin` (`#24` consumable save), `Relic Coin` (`#25` infinite save), `Tracker` (`#29` Filgaia route/completion readout), `Map Scope` (`#30` World Map), and universal `EventFlags & 0x0004` (`Name Tag #35`, `Ark Scepter #128`, etc.) `V[125]` dispatch into `StageScene.UseSelectedCampItem()`; cleaned raw `.bin` / C# enum strings in `UseCampTeleportOrb` and `UnlockNextExExtra`; wired `STG/STGMAP.BIN` Block 1 `ScreenTint` (`0x0016499C`); and flushed teardown frames in `tests/TitleContracts.cs`, verified in `tests/BoundaryContracts.cs`, `tests/TitleContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03 0x00468950` Shield/Protect Polarity, Lombardia `#112/#113/#115` & Sandcraft `#100/#102/#103/#104` Ammo/Buffs, `#51 Randomizer` / `#54 Replay` / `#56 Reset`, & `177/177` Global Hook Registry**: fixed `#26 Shield` (`buff=0x0002`, physical DEF barrier) vs `#27 Protect` (`buff=0x0008`, magic MGR barrier) across `Wild3Battle` damage formulas, AI buff queries, and `BattleScene.FormatRetailArcanaSummary`; aligned Lombardia `#112` (`buff=0x0030` RFX+EVA), `#113` (`buff=0x000A` DEF+MGR), and `#115` (`buff=0x0005` ATT+MAG 2×) and Sandcraft `#100/#102/#103` cannon magazine (`SandcraftAmmo`/`SandcraftMaxAmmo`) + `#104` (`buff=0x0020` Crew RFX) across `Wild3Battle` and `BattleScene`; upgraded `#51 Randomizer` (`0x002D5A40[26]`) to invoke a random equipped Medium Arcana at 0 extra FP, `#54 Replay` (`buff=0x1000`) to echo repeatable party commands at end of turn in `ExecuteQueuedRound`, and `#56 Reset` (`0x002D5A40[31]`) to restart the battle to Round 1 with battle-start party/enemy state; and synchronized all 177 global hooks (`2001..2177`) in `Wild3EventVm.ImplementedGlobalHookSet`, verified in `tests/BoundaryContracts.cs`.

- **Retail `#62 Synchronizer` Live Status Mirroring (`0x0020E308`), `#146 Corpse Ring` Battle-Start/Heal 1-HP Clamp (`0x0018DED4`), & Key Item / Guild Readouts (`Booster Kit`, `Black Pass`, `Gold License`, `Adventure 1..11`)**: wired `_synchronizedEnemyToAlly` in `Wild3Battle` to mirror non-KO status ailments onto bound enemies on cast and inside `EnemyInflictStatus`; wired `EffectiveBattleMaxHp` in `Wild3Battle` constructor, `PartyHealArcana`, and `Sacred Blood` so `#146 Corpse Ring` clamps living Drifters to 1 HP and added missing `_replaying` cleanup on instant KO; and wired `[GOLD LICENSE -50%]` / `[BLACK PASS]` Shop header badges and Camp Item inspection for `Booster Kit` (`#96`), `Black Pass` (`#129`), `Gold License` (`#154`), `Last Letter` (`#150`), `Old Terminal` (`#152`), and `Adventure 1..11` (`#155..#165`) in `StageScene`, verified in `tests/BoundaryContracts.cs`.

- **Live Combat, Initiative, & Field Effective Personal Skill Resolution (`SCUS_972.03 0x0018ED98` / `0x004DDBF0`) Across All 55 Medium Gears (`#37..#91`) & `#59 Gun Hero` (`Sheriff Star`)**: synced `Wild3World.PersonalSkillRecords` from `Wild3Executable.PersonalSkills` in `RetailContent` and added `Wild3World.GetPersonalSkillRank`/`GetEffectivePersonalSkillRank(Wild3PartyMember, ...)` overloads; routed all 135 combat Personal Skill checks in `Wild3Battle`, `RollEncounterInitiative` (`StageScene`), and all 5 field/world helpers (`StartNewGamePlus` FP Plus, `GardenHarvestYield` Green Thumb, `RetailPostBattleEcnRecharge`, `AdvanceMtcRecoverySteps`, `TryDisarmChestTrap` Disarm+LuckBoost) plus Camp/Battle `GetLearnedPersonalSkills` and `FormatEffectivePersonalSkills` through `GetEffectivePersonalSkillRank`, so attaching any Medium Gear (`#37..#91`) or `#91 Sheriff Star` (`#59 Gun Hero`) and swapping Mediums dynamically takes effect across combat, initiative, and field exploration, verified in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **100% Retail `SCUS_972.03 0x002E7A88` Mystic Coverage (All 50 `Flags1 & 0x08` Items / 22 Reusable Gears & Key Items) & `F#93 Zaverga Zein` Guaranteed `#153 Bone` Spoil (`0x001FFFB8`)**: added `Wild3ItemRecord` semantic bit properties (`IsFieldUsable`, `IsBattleConsumable`, `IsMediumGear`, `IsMysticUsable`, `IsMysticReusable`, `BattleActionId`) in `Wild3Executable`; implemented all 22 non-consumed Mystic items across `Wild3World`, `Wild3Battle`, and `BattleScene` (`#37..#45` Status Ward Gears, `#48..#55` Elemental Rings via `0x0020EC34` party ARM `Attachment`, `#131 Kizim Fire`, `#130 Andro Seal`, `#140 Teardrop`, `#128 Ark Scepter`, and `#153 Bone`); wired `F#93 Zaverga Zein` guaranteed `#153 Bone` spoil; and fixed `KoCount = 0` cleanup in `PartyUseItem(Ambrosia)` and `PartyMystic(Nectar)`, verified against the retail disc in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **100% Retail `SCUS_972.03` Battle Consumable (`28/28`) & Field-Usable (`52/52`) Item Parity, Booster Kit ECN HUD Scaling, Custom-Name Drifter Routing, & Zero-Leak `MovieContracts`**: routed `Wild3World.HealMemberWithItem` through `GetEffectivePersonalSkillRank(GreenThumb)` and cleared `KoCount = 0` in out-of-battle `Nectar`/`Ambrosia`/`HealBestOutOfBattle`; wired `#132 Right Half` + `#175 Left Half` -> `#133 Taped Photo` combination and Camp inspection across all remaining `Flags1 & 0x01` Event Key Items (including `#146 Corpse Ring` curse status) plus `UseCampDuplicator` UI SFX; added `Wild3World.ResolveDrifterSlot` across `StageScene.ActiveDrifterIndex`, `UpdateFieldCounters` (fixing solo-prologue Field Tool icons), `CycleFieldTool` (retail tool names + true Drifter slot), and all 53 `BattleScene.DrifterMeshIndex` call sites so Enter Name renames never break Drifter identity; scaled `StageScene.DrawEcnGauge`, `UpdateFieldCounters`, and Camp header ECN readouts by `EncounterGaugeLimit` (`10..50` with Booster Kits); and added `TitleSequence.StopActiveMovie()` eliminating the 2 leaked `AudioStreamWAV`/`AudioStreamPlaybackWAV` ObjectDB instances in `tests/MovieContracts.cs`, verified across all 6 contract suites.

- **Retail Enemy `#467 Great Booster` (`0x403F` MAG+AIM), `SF=9` (`M#108 Will-o'-the-Wisp`), Cumulative `#491/#562 Unlucky`, & Exact `Flags1 & 0x40` Mode Shifts (`#225`/`#226`/`#580`/`#753`/`#781`)**: added `Wild3Enemy.MagicBoosted`/`EffectiveMagic` (`0x0004`) and `AimBoosted`/`EffectiveAim` (`0x4000`) wired through `EnemyMagicAttack`, `EnemyAttack`, `ClearAllBuffs`, and `EnemyHasSpecificBuffId`; fixed `ExecuteRetailEnemyAction` so `SF=9` (`#385`) executes living-ally-scaled Case 9 magic (`0x209C20`), `#491/#562 Unlucky` decrements `_luckDelta` cumulatively (`-4..+4`), and `Flags1 & 0x40` actions dispatch via unified `ApplyRetailEnemyModeShift` (`#781` weakness shift, `#225 Zips up.` DEF+, `#226 Loses nerve.` EVA+, `#753 Float` `Airborne`, `#580 Install Data` Drifter stat mirror) instead of wrongly shifting weaknesses on non-`#781` actions; and added `LCK DOWN!` and `FLOATING!` callouts in `BattleScene`, verified in `tests/BoundaryContracts.cs`.

- **Retail Final Boss `#515 Arcana Disaster` (8-Element Barrage), `#399 Eject` Dungeon-Entrance Warp (`M#228 Vacuumon` / `M#230 Voidra`), `#420 Earthquake` Both-Sides Friendly-Fire (`TargetScope == 0xF`), `#240 Bright Blast` Even `StatusBits` Cure (`0x0400`), Shift-JIS Kaomoji Skill Names (`#383/#384/#385/#690`), & Zero-Leak `TitleContracts` Audio Shutdown**: decoded pure-C# Shift-JIS double-byte sequences in `Wild3Catalog.ReadNullTerminated` so `Will-o'-the-Wisp`/`Fairylight`/`Little Grey` render `（＞＿＜）`/`（＠▽＠）ノ`/`（＠□＠）ゞ`/`ｍ＿（・・）＿ｍ`; added `Wild3ActionRecord.CureStatusMask` (even `StatusBits`/`SpecialStatusBits`) and included `ActionSubKind == 6 && Kind == 1` in `IsMagicAttack`; wired `#515 Arcana Disaster` (8 consecutive Earth..Dark magic strikes on random living party members), `#399 Eject` (`LastEnemyEjectedParty` -> `Escaped` + `StageScene` dungeon-entrance warp), `#420 Earthquake` (`TargetScope == 0xF` grounded-enemy friendly fire respecting affinities), and `#240 Bright Blast` Paralysis cure across `Wild3Battle`, `BattleScene`, and `StageScene`; and stopped `AudioDirector` channels before WAV disposal in `RetailContent._ExitTree()` with deterministic flush in `tests/TitleContracts.cs`, verified across all 6 contract suites.

- **Retail `BTL/BTLMON.BIN` Secondary Normal-Turn AI Conditions (`+0x0A`) & On-Death EXP-Drain Final Attacks (`M#178 Remnant` `#443`, `M#179 Dust Man` `#444`)**: added `Wild3MonsterAiRule.SecondaryCondition`, `HasSecondaryTurnCondition`, and `IsDeathReactionRule` in `Wild3MonsterArchive`; excluded secondary-condition slots from `IsNormalRandomPool` and evaluated both primary (`+0x02`) and secondary (`+0x0A`) turn conditions in `SelectNormalTurnSlot` (fixing `M#156 Amon`/`M#157 Amon Gamech` `Eraser`/`Feeble Mind`, `M#333 Janus` `Trinity`, `M#371 Todd` `Healing Factor`, `M#87 Trilobite`, and `M#260 John Dee` purely from disc data); and wired data-driven on-death `#443 Don't forget me!` (killer EXP drain) and `#444 Don't forget us!` (party EXP drain) final attacks in `Wild3Battle.ProcessRetailOnEnemyDeathHooks`, verified in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **Complete Retail `SCUS_972.03 0x00245370..0x00247B70` Per-Hit/Post-Action Boss Gimmick Engine & `0x0021CA00..0x0021CE74` Post-Counter Boss Overrides**: implemented all retail story & optional boss per-hit/post-action state machines in Godot-free `Wild3Battle` (`F#32` Opening Train & `F#58` Janus `#255` non-lethal clamps, `F#35` Hobgob Boss 2× Arcana bonus, `F#49` Trask Fire+Ice thermal-shock shell shatter, `F#53`/`F#78`/`F#90`/`F#97` Slickster/Malik `#28 Decelerate` evasion-blur strip, `F#61`/`F#66` Asgard `#400` DEF/MGR=999 barrier, `F#64` Olivier 8-heal `PartyHealEnemy` `-999,999` overfeed explosion, `F#69`/`F#87` Schrodinger's Family & `F#92`/`F#93` Zein dead-ally damage multipliers, `F#71` Asgard Thunder crit barrier shatter, `F#74`/`F#76`/`F#90`/`F#100` Leehalt Slot-0 damage echo & `F#77`/`F#97`/`F#100` Melody `-350` flat shield, `F#81` Buer Light form shift, `F#86` Chameleon Man camouflage break, `F#88` Lombardia airborne `3×` damage window, `F#98` Ose Ice 3-turn form shift, `F#102` Siegfried `#50 Pickpocket` `#449 Teardrop` seal, `F#104` Hydra Fire enrage, `F#165` Bamulvris Fire/Ice scaling, `F#170` Death Mask `<10%` Form 1 shift, `F#313` Gespenst Light flag clear, `F#121` `#508` Form 1 shift, `F#122` 4-body opposite-element adaptation, `F#124`/`F#125` elemental affinity escalation & Absorb-Overload `-999,999` instant KO, and `F#128` `#510`/`#549..#552` Orb Formation stat/weakness seals); implemented `0x0021CA00..0x0021CE74` post-counter overrides (Final Boss `M#389 Nega Filgaia` elemental orb counter-formations `#549..#552`, `F#46` Janus & `F#48`/`F#62` Schrodinger counter redirects, and `F#71` zero-damage counter trigger); and surfaced live `LastBossGimmickNotice` banners/popups in `BattleScene`, verified in `tests/BoundaryContracts.cs`.
- **Retail PS2 `-Z` Local-Hook Coordinate Fixes (`t07.bin #2`, `d22.bin #10`), Gunner's Heaven Arena Turn/Party Parity (`t10.bin #1..#4`, `0x005BEC68`), & 27 Decoded State-Mutating Local Stage Hooks**: fixed inverted Godot `+Z` checks in `StageScene.HandleLocalStageHook` for `t07.bin #2` (`0x8b00b0`) and `d22.bin #10` (`0x8b1740`) to compare PS2 `-p.Position.Z`; added `Wild3World.LastBattleRoundCount` (`SCUS_972.03 0x005BEC68`, synced from `Wild3Battle` round progression & victory) and `BackupPartyForArena()` / `RestorePartyFromArena()` (`0x00607B90` <-> `0x005BEDF0`) wired into `t10.bin #1..#4`; and implemented 23 additional MIPS-verified local stage hooks across `t98.bin` (`#1/#2` setting `Flags[1957/1952/1948]` via `0x00171970`), `t99.bin` (`#6/#8`), `t02.bin` (`#2`), `outmap.bin` (`#30/#43/#44/#45`), `d01.bin #30`, `d04.bin #13/#16/#23`, `d06.bin #24`, `d08.bin #1`, `d11.bin #5`, `d17.bin #5`, `d18.bin #2`, `d20.bin #2/#3/#7`, `d22.bin #3`, `d23.bin #1`, `d24.bin #3`, `d33.bin #3/#5`, `d34.bin #5`, and `d35.bin #5/#7`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail Cross-Side Enemy Healing (`BattleScene.AllyTargetSelect` `L1`/`R1` Party↔Enemy Toggle), Undead Heal-Reversal (`BTLMON.BIN +0x66 UndeadRate`, `0x00210B80`), & Live `F#64 Olivier` Feeding**: upgraded `Wild3Battle.PartyHealEnemy` to apply `UndeadRate` heal-to-damage reversal and `Revive Fruit`/`Ambrosia`/`Revive` instant-KO purification on Undead monsters while preserving `F#64 Olivier` 8-feed `-999,999` self-destruct; added `PartyHealArcanaOnEnemy` and `PartyUseHealItemOnEnemy`; and wired `L1`/`R1` cross-side targeting in `BattleScene.AllyTargetSelect` (routing `AllyTargetIndex == -2` through `ApplyExecStepImpact` for `Heal`/`Revive` Arcana and Berry/Revive items), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03 0x0044E350` Formation Combat Modes (`+9>>5`), Corridor/Transition Flags (`+11>>5`), Horseback Encounter Filter (`+13>>5`), & `outmap.bin` Transport Hook Fixes (`#19`/`#34`)**: decoded `Wild3Executable.FormationCombatMode` (`+9>>5`: `1=Sandcraft` `F#4/82/83/157/1000..1025`, `2=Lombardia` `F#5/99/103/154..156/1027..1029`, `3=Horseback` `F#6/30/63`), `FormationLinearCorridor` (`+11>>5 bit 0` `BattleModeFlags |= 0x1` suppressing post-battle treasure chests at `0x00233624` on `F#32/33/37/99`), `FormationSkipsBattleTransition` (`+11>>5 bit 1` `0x00576E4C = 255` skipping the shatter wipe on `F#32/1100..1102`), and `FormationBlockedOnHorseback` / `ResolveOverworldDrawnFormation` (`+13>>5 bit 0` at `0x001F7A8C` substituting slot `0` for 25 blocked formations `F#727..F#996` when mounted on Horse); wired `Wild3Battle.EffectiveBattleTransport`, `IsLinearCorridorBattle`, `BattleScene.SyncTransportBattleMounts(Battle.EffectiveBattleTransport)`, `BattleScene.SkipsBattleTransition`, and `StageScene.StartBattleOverlay` combat-mode battle-map selection (`Map 3` Sandcraft, `Map 11` Lombardia, `0x002EF4A0` Horseback); and fixed `outmap.bin` hooks `#19` (`0x6682F8` = Sandcraft) and `#34` (`0x668318` = Horse) in `StageScene.Cutscene.cs`, verified across `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail Elemental `Active` Affinity (`BTL/BTLMON.BIN +0x48..+0x56` bits `0x10` `Active50` `+50%` & `0x20` `Active100` `+100%`, `SCUS_972.03 0x00201450` / `0x00213670` / `0x00213BE8`)**: upgraded `Wild3Affinity` and `Wild3MonsterArchive.ToAffinity` across all 56 retail Active-element monsters (`M#10`, `M#20`, `M#36`, `M#39`, etc.) to decode `0x10` (`Active50`) and `0x20` (`Active100`) instead of collapsing them to `Null`; wired `Wild3Enemy.ActiveBoostTurns50` (`+9980`) & `ActiveBoostTurns100` (`+9981`) with exact `0x00206A80` 3..6-turn duration rolls, `0x00213BE8`/`0x00216844` `+50%`/`+100%` outgoing physical & magic damage bonuses, end-of-round countdowns, `ClearAllBuffs` cleanup, `0x002E3448[3]` `"Active"` Analyze/Bestiary formatting, `[ACTIVE+50%]`/`[ACTIVE+100%]` enemy HUD tags, and `BattleScene` `"ACTIVE!"` + `BattleCombatMessages[19]` (`"'s ability surged!"`) callouts, alongside regression contracts for 5-stage Bronze petrification, timed status durations, and Confused Drifter turns in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **Retail `BTL/BTLMON.BIN +0xA8` Monster Combat Traits, Undead HP-Drain Reversal (`0x00213E5C`), Critical ARM Instant-KO (`0x00213FB8`), Boss Trait State Machines, & `F#70`/`F#115` Victory Triggers (`0x00200330`)**: decoded `Wild3MonsterTraits` (`+0xA8` across all 440 monsters and 4 forms: `0x01 InnateReflect` for Zeins/Bandersnatch/Leonhardt/Nega Filgaia, `0x02 MagicImmune` for `M#387(f1) Spirit Servant`, `0x04 PhysicalGuard` for Gasnoid/Siegfried f1/Chameleon Man, `0x08 PhysicalImmune` for Thunderdrake/Jelly Blob/Black Pudding/Geldam/Mu/Forbidden/Ose/Spirit Servant f0, `0x10 Armored` for Sandcrab..Ragu O Ragla, `0x20 UndeadBody` for all 25 Undead monsters); wired permanent `InnateReflect` persistence across spell bounces & `ClearAllBuffs`, physical/magic immunity nullification (`LastAttackNullifiedByTrait`, `[PHYS IMMUNE]`/`[MAG IMMUNE]`), Undead `DrainsHp` backfire damage in `PartyLifeDrain` & `PartyUseCopiedEnemyPower` (`LastDrainBackfireDamage`), 3/32 Critical ARM Shoot Instant-KO (blocked on bosses & `UndeadBody`), dynamic boss trait state machines (`F#75 Balazs` physical-hit shell & EOR drop, `M#10 Thunderdrake` Thunder barrier shatter, `F#86`/`F#1101` `PhysicalGuard` sync, `F#127` Messenger-death `InnateReflect` collapse), `F#70` Pyrodrake & `F#115` Tiamat immediate boss-kill victory triggers, and live `BattleScene` `IMMUNE!` / `INSTANT KO!` / Undead backfire popups, verified in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **Retail Baskar Colony `ToggleSoloVirginiaTownSplit` (`0x00171970 SetFlag`) Fix & 26 State-Mutating Local Stage Hooks (Wave 9)**: fixed `StageScene.ToggleSoloVirginiaTownSplit` (`t03.bin` hooks `11`/`13` `Flags[623/626]`) to call `SetFlag` (`= 1`) on save instead of leaving the flag cleared (which prevented party restoration on the second call); and implemented 26 MIPS-verified `STG/STGEVTP.BIN` state-mutating local stage hooks across `d50.bin #59`, `d02.bin #8`, `d05c.bin #3`, `d05d.bin #32`, `d09.bin #5/#26/#29`, `d16.bin #4/#7/#8/#9/#13`, `d17.bin #6/#7/#8/#9`, `d19.bin #17`, `d20.bin #4/#9`, `d29.bin #1/#7/#13`, `d33.bin #8/#10/#18`, `d37.bin #15/#19`, and `d40.bin #7`, verified in `tests/StageSceneContracts.cs`.

- **Retail `BTL/BTLMON.BIN` Innate Start Buffs (`+0xAA..+0xBA`, `SCUS_972.03 0x0016FAB4..0x0016FC94`), Enemy `Status Lock` (`Buff[9]`), Exact `0..14` Buff IDs, AI `-0x7028(gp)` Matched-Target Selection (`0x002196C0..0x0021BBD0`), Confusion Counter-Block (`0x0021C33C`), & `+0xE0` Retail 3D Monster Scales (`0x0021ECBC`)**: decoded `Wild3MonsterStartBuffs` (`+0xAA..+0xBA == 100`, skipping `+0xB2` as in retail: `M#8 Armordrake` DEF+, `M#105 Chameleon Man` MGR+/StatusLock, `M#146 Black Box` ATT+/StatusLock, `M#164 Baphomet` MAG+/Reflect/StatusLock, `M#173 Helterskelter`/`M#174 Gasher Skeleton` RFX+ activating `#344 Geist Gust`, `M#209 Delphin` MGR+, `M#233 Wendigo` ATT+, `M#341 Janus` all 8 buffs) and float32 `ModelScale` (`+0xE0`, 54 non-1.0 monsters `0.40..8.00`) in `Wild3MonsterArchive` and `Wild3Catalog`; wired `Wild3Enemy.StatusLocked` (blocking all non-KO ailments across `TryInflictEnemyStatus`, `PartySleepArcana`, and `#62 Synchronizer` until cleared by `Eraser`, with `[STATUS LOCK]` HUD tag), aligned `EnemyHasSpecificBuffId`/`PartyMemberHasSpecificBuffId` to exact `0x0020A5BC..0x0020AA34` slots `0..14` (`8=Reflect`, `9=StatusLock`), wired `SelectNormalTurnSlot` matched party/ally targets (`-0x7028(gp)`) into `Wild3Battle.EnemyTakeTurn`, added `Wild3Status.Confusion` counter-attack blocking (`0x0021C33C`), and applied clamped retail `ModelScale` to 3D monster meshes & status halos in `BattleScene`, verified in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **Full 98-Skill Retail `Enemy Power` Execution & Ally/Side Targeting (`SCUS_972.03 0x00468950`), `SF=32` Missing-HP Drain (`0x00211EE4`), Data-Driven `+0x30` `ZoneId` & `+0x2A` Dramatic Overlay, Retail 2-Pass Conditional AI Loop (`0x0021B92C`), & `BTLMON +0xFC` Overhead Anchors**: decoded `Wild3ActionRecord.ZoneId` (`+0x30`: all 8 retail battle field zones `#365/#367/#404/#452/#497/#498/#499/#621`) and `UsesDramaticOverlay` (`+0x2A`: 46 high-tier boss spells) in `Wild3Executable` and drove `Wild3Battle.ResolveFieldZoneForAction` directly from `ZoneId`; implemented `SF=32` (`#353 HP Robber`, `#479 Bloodsucker`, `#657 Yummy!`, `#704 Gooey`, `#707 Live Absorption`) exact `MaxHp - Hp` missing-HP drain in `Wild3Battle.ExecuteRetailEnemyAction` and `PartyUseCopiedEnemyPower`; upgraded `Wild3Battle.PartyCopyAbilityArcana` (prioritizing `DescriptionIndex > 0` copyables), `PartyUseCopiedEnemyPower`, and `BattleScene` (`OpenArcanaSubMenu`, `AllyTargetSelect`, `CanCrossTargetEnemyInAllySelect`, `ApplyExecStepImpact`) to execute all 98 retail Copyable Enemy Powers across ally heals (`#31/#762`, including L1/R1 cross-target onto enemies), party buffs (`#26/#27/#39/#40/#47/#64/#757/#758/#768/#769/#775/#777`), enemy debuffs (`#28/#35/#41/#759/#765/#770`), Eraser (`#43/#772`), Grav (`#44`), all 34 status ailment skills (`#42/#53/#281..#299/#389/#470..#478`), and `#240 Bright Blast` Paralysis cure; added retail `0x0021B92C` 2-pass conditional priority retries in `Wild3MonsterArchive.SelectNormalTurnSlot`; and decoded `BTL/BTLMON.BIN` `+0xFC` float32 `OverheadAnchorY` (`110..360` PS2 units) onto `BattleScene` enemy status halos, verified across `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail Dramatic `+0x2A` Spell Arena Dimming (`SCUS_972.03 0x001E1B74 -> 0x001E13A0`), `ActiveFieldZone` 3D Arena Lighting, & `Enemy Power` Reflect / Zone / Personal Skill Parity**: wired `Wild3ActionRecord.UsesDramaticOverlay` (`+0x2A`, all 46 high-tier boss spells such as `#229 Volcannon Trap`, `#368 The Seventh Moon`, `#420 Earthquake`, `#423 Outer World`) into `BattleScene.TriggerRetailActionVfx` & `UpdateBattleArenaLighting` to dim arena lighting and frame the dramatic wide-shot camera, tinted 3D battle arena ambient lighting across all 9 retail `Wild3BattleFieldZone` states, and aligned `Wild3Battle.PartyUseCopiedEnemyPower` with retail `PartyArcana` magic rules (`InnateReflect`/temporary Reflect bounce with `REFLECT` popup, `ZoneBoostsElement` `+50%`, `#45 Necronomicon`, `Sorcery`, `#37 SOS Power Boost`, `#28 DEF Null`, and boss per-hit gimmicks), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.

- **Retail `BTL/BTLMON.BIN` Sub-Block 7 `+0xDC` Monster Behavior Flags & `+0x14E` Spectral PS2 Alpha (`SCUS_972.03 0x001A2E30 / 0x0016FCC4 / 0x00200D30 / 0x001F50B0 / 0x001DB564`)**: decoded `Wild3MonsterBehaviorFlags` (`Hovering 0x0001` across 22 floating monsters, `BossDefeatPose 0x0002` across 35 bosses, `BossDeathDissolve 0x0020` across 73 bosses, `LargeBody 0x0080` across 49 giant monsters, `Spectral 0x0200` across 7 spectral monsters) plus exact `0x001DB5B0` `+0x14E` PS2 GS alpha (`((raw - 11) * 5 * 256) / 100 / 128`: `0.50` for Unknown/Hidden/Forbidden/Nebiros, `0.695` for Kobold/Spriggan/Pantagruel) in `Wild3MonsterArchive` -> `Wild3Catalog` -> `Wild3Enemy`; wired smooth `Hovering` elevation, `LargeBody` `0.5×` cross-fire speed & `1.6×` spacing, `Spectral` translucent phasing, `BossDeathDissolve` `1.25s` amber-crimson dissolve burst & fade, and `BossDefeatPose` defeat-frame hold across all 3 enemy death triggers in `BattleScene`, verified against the installed disc in `tests/StageContracts.cs`.

- **Final State-Mutating Retail Local Stage Hooks (`STG/STGEVTP.BIN` Wave 13 — 16 MIPS-Verified Hooks across 10 Stages)**: closed out the remaining `SetFlag`/`WriteV` local stage hooks across the 78-stage disc (`d50.bin #60` 360-frame skip guard `V[1]=1`, `t99.bin #1/#2/#3/#5/#7/#9/#13` attract/title boot registers, `t06.bin #5` Humphrey's Peak actor `170` cutscene setup, `d09.bin #7` `SetFlag(629)`, `d12.bin #13` `SetFlag(428)`, `d17.bin #4` switch-column `V[9]`, `d22.bin #6` `Flag[622]`/`V[22]` pressure-plate bitmask `V[20]`, `d24.bin #9` player yaw `2048/PI` PS2 angle export into `V[V[1]]`, `d25.bin #3` Yggdrasil slices `831/836/841/843` `V[25]`, and `e03.bin #3` Chapter 4 Ending `V[29]=2`), verified in `tests/StageSceneContracts.cs`.

- **Retail `BTL/BTLMON.BIN` Sub-Block 7 `+0xE8` `BodyRadius`, `+0xF0` `ShadowRadius`, & `+0xFC`/Airborne Target Reticle Framing (`SCUS_972.03 0x001B2C78 / 0x0014B8BC`)**: decoded `BodyRadius` (417/440 monsters, `20..120+` PS2 units) and `ShadowRadius` (380/440 monsters) in `Wild3MonsterArchive` -> `Wild3Catalog` -> `Wild3Enemy`, wired exact pairwise Cross-Fire enemy spacing `(radA + radB) * 1.15` and `OverheadAnchorY + EnemyElevationY` target reticle placement into `BattleScene`, and verified against the installed disc in `tests/StageContracts.cs`.

- **Retail `BTL/BTLMON.BIN` Unclamped Per-Action Skeletal Animations (`sub[15 + AnimId * 2]`), Action-Slot Combat Rules (`+0x16` ApproachMode, `+0x1C` AnimId, `+0x38` AimBonusPercent, `+0x3C` StatusChancePercent), & Monster Motion/Anchor Parity (`+0xDC` `CanRoam`/`TracksTargetFacing`, `+0xE4` `MoveSpeed`, `+0x100` `HitAnchorY`, `+0x138` `BossDeathAnimId`)**: removed the `slot <= 30` clamp in `Wild3MonsterArchive.DecodeMeshAnimation` and aligned `Wild3MonsterAnimClip` (`Idle=0`, `Move=2`, `Run=4`, `Hurt=18`, `Death=20`, `Attack=22`, `Special=24`) to `SCUS_972.03 0x00191930 / 0x004DB060 / 0x001FA2F8`; unified `RetailContent.LoadMonsterAnimIdFrames` across all clips; decoded `ActionSlot +0x16/+0x1C/+0x38/+0x3C`, `+0xDC` `CanRoam (0x0004)` & `TracksTargetFacing (0x0010)`, `+0xE4` `MoveSpeed`, `+0x100` `HitAnchorY`, and `+0x138` `BossDeathAnimId` into `Wild3Catalog` & `Wild3Battle` (honoring `+0x38` physical AIM bonus & `+0x3C` status infliction rate); and wired exact per-action animations, boss-death tracks, Cross-Fire `Move` walk cycles, stationary/fixed-facing guards, melee lunges, and `HitAnchorY` impact framing into `BattleScene`, verified across `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Retail `BTL/BTLMON.BIN +0xF0` `ShadowRadius` Battle Ground Shadows & `SCUS_972.03 0x00210CBC` `SF=10` 300-HP Parity**: consolidated `GetSoftShadowMaterial()` onto `RetailContent` (shared by `StageScene` and `BattleScene` with `_ExitTree` cleanup); wired grounded soft drop-shadow quads in `BattleScene` for all 4 party Drifters and all 380/440 `ShadowRadius > 0` monsters (omitting shadows when retail `BTLMON +0xF0 == 0`, staying grounded at `Y = 0.08` with elevation shrink beneath hovering/airborne foes, and fading in lockstep on death); and aligned enemy `SpecialFormula 10` (`#250`/`#352`, `0x00210CBC`) to exact retail `300 HP` healing while removing the redundant `SF=32` arm in `Wild3Battle`, verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Retail `BTL/BTLMON.BIN` `ActionSlot +0x22/+0x24` Multi-Hit Timelines (77 Multi-Hit Monster Skills) & Field NPC / Cutscene Drifter Ground Shadows Wired to Hook `2148` (`IWildArmsHost.SetActorShadow`)**: decoded `HitCount` (`+0x22`: `1..7` hits, e.g. `M#18 #334` 2-hit, `M#88 #272` 5-hit, `M#74 #620` 6-hit, `M#140 #706` 7-hit) and `FirstImpactFrame` (`+0x24`) on `Wild3MonsterAiRule` -> `Wild3Battle.LastEnemyActionHitCount` -> `BattleScene` multi-hit strike popups; added `IWildArmsHost.SetActorShadow` -> `Wild3Host.ActorShadowRequested` -> `StageScene.HandleScriptActorShadow` driven by `Wild3EventVm` Hook `2148` (`SCUS_972.03 0x001BBA30`, 22 calls across 22 stages); and attached grounded `NpcGroundShadow` quads (sharing `RetailContent.GetSoftShadowMaterial()`) onto cutscene Drifters and placed rigged NPCs across field/town/cutscene stages, verified across `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.
- **Live 60Hz `Wild3EventVm` Hook `2027` (`LightDirection`) & Hook `2028` (`LightColor`) Directional Sunlight Wiring**: routed `Wild3EventVm`'s interpolated PS2 light vector (`0x001A6CE0`) and 12-bit light RGB (`0x001A6ED0`) directly onto `StageScene`'s `FilgaiaStageSun` `DirectionalLight3D` each 60Hz tick while preserving Hook `2029` sky brightness.
- **Exact Retail `SCUS_972.03 0x001E6A80..0x001E7984` Battle Command, Target-Select (`0x320`/`0x321`), & Horseback Battle Camera**: replaced the hand-measured command camera in `BattleScene` with the disassembled retail PS2 rules — per-Drifter lateral shoulder shift (`50.0` PS2 units for Virginia, `60.0` for Jet/Clive/Gallows), `+0.005 rad/frame` per-focus orbit resetting on chooser/target switch (`-0x7094($gp)` / `-0x70A0($gp)`), dedicated centered `EnemyTarget` (`0x320`) and `AllyTarget` (`0x321`, zero shoulder shift + `L1` cross-side enemy toggle) cameras, `75`-unit min eye height / `200`-unit min framing distance / `800`-unit arena radius clamp (`0x1E6FA8`), and Horseback `300`-unit Z offset (`0x58E340 & 0x8000` at `0x1E78D8`), verified in `tests/StageSceneContracts.cs`.
- **Retail Sandcraft/Lombardia Personal Skill Suppression (`SCUS_972.03 0x0018ED54..0x0018ED80`), Narrow-Room Battle Combatant Clamping (`_roomFloor`), & Live Cutscene Hooks `2060` / `2119` / `2102`**: aligned `Wild3Battle.GetEffectiveBattleSkillRank` to return `0` during Sandcraft (`0x58E340 & 0x10`) and Lombardia (`0x58E340 & 0x08`) vehicle battles while preserving all Personal Skills in Foot and Horseback battles; clamped party/enemy initial positions and Cross-Fire wander goals inside `BattleScene._roomFloor` during in-room battles so narrow corridors never clip combatants through walls; and wired `StageScene.Cutscene` Hook `2060` (`0x001AA840`, live actor anim speed/frame/one-shot clamp), Hook `2119` (`0x001B6FE0`, immediate 3D leader avatar & ECN/Tool HUD sync on scripted leader swap), and Hook `2102` (`0x001B4040`, resetting `Uv1Offset` back to `(0, 0)` cleanly), verified in `tests/BoundaryContracts.cs` and `tests/StageSceneContracts.cs`.
- **Complete `SCUS_972.03 0x00247B70..0x00247F90` Per-Monster On-Hit Combat Gimmicks (`M#62 Quox`, `M#64 Vermithrax`, `M#87 Trilobite`, `M#33 Basilisk`, `M#182 Walking Dead`, `M#106 Black Chameleon`, `M#10 Thunderdrake`)**: wired all five remaining retail monster-ID on-hit handlers alongside `M#10 Thunderdrake` inside `Wild3Battle.ApplyRetailBossPerHitOnEnemy` — `Quox`/`Vermithrax` `<50%` HP Form 1 shift preserving current HP (`0x00247F0C`), `Trilobite` permanent `+10` DEF shell hardening on every damaging hit (`0x00247BF0`), `Basilisk` physical contact Poison (`0x00247C38`, gated by `StatusGuard`/`PoisonWard`), `Walking Dead` non-counter physical contact Paralysis with Luck-scaled duration (`0x00247CD0`, gated by `StatusGuard`/`ParalysisWard`), and `Black Chameleon` Fire↔Ice `Weak`/`Null` flip (`0x01`↔`0x04`) on Weakness hit (`0x00247DAC`), verified in `tests/BoundaryContracts.cs` and against retail `BTL/BTLMON.BIN` forms in `tests/StageContracts.cs`.
- **Retail `SCUS_972.03 0x00245370..0x00248054` & `0x0024A8E8..0x0024B058` Post-Action, Counter-Window, & Final Boss `F#128` Parity**: fixed `F#128 Final Boss Nega Filgaia` so active orbs seal stats to exact `999` (`0x3E7`) with `Normal` affinities, orb death restores saved stats and exposes `Weak` (`0x01`, `0x0024AEE0..0x0024B058`), `#549..#552` selectively revives the matching orb and clears `_processedDeadEnemies`, and `M#389` elemental orb counter-formations gate on Weakness hits (`0x0021CC84`) starting Round 5+ (`0x0021CE60`); wired `M#44 Virsago` `#500 Eye for an Eye` -> 100% physical `#644 Counter Drill Arm` (`0x00248030`) with end-of-round disarm (`0x0024A8E8`); wired `M#254 Barbarossa` `#237 Electrigger` Active50/Active100 discharge (`0x00247FD0`); wired `F#91/92/93 Zein` `#446 Prepare Intercepts` -> Slot 1 `OnAnyAttack` counter routing (fixing `PartyAttack` bypassing `TryTriggerEnemyCounter`) & `#501 Intercepts cancelled.` round disarm (`0x00246744..0x00246830`, `0x00248FC8..0x00249120`), plus `F#71 Asgard` Slot 1 counter disarm on Thunder barrier shatter (`0x002460E4`); wired `F#127 Nega Filgaia` `#521 Blessing of the Planet's Life Force` Messenger revival + `InnateReflect` restoration (`0x00247730`); fixed `F#119 Nega Filgaia` split-half `Count Counter` increment to exact retail `+4` per hit (`0x00246E24`); and wired `F#66` Round 1 (`0x00245DF0`) & `F#80` post-KO (`0x002463D0`) non-lethal enemy clamps and `F#32 #227` / `F#62 #391` counter flags, verified in `tests/BoundaryContracts.cs` and `tests/StageContracts.cs`.

- **Retail `SCUS_972.03` MTC (Material Charge) System (`0x00664A18`/`0x00664A1A`/`0x006649E0`/`0x0067B3D8`, Save v37), Camp Consumables (`#21`/`#22`/`#23`/`#34`, `0x002261E4..0x002264D0`), `PS #47 MTC Recovery` (`0x0018EF20`), & Level-Up HP Delta / `#146 Corpse Ring` (`0x0018E1A4..0x0018E1E0`)**: added per-Drifter `Mtc`, `MaxMtc`, `MtcExp`, and `MtcGrowthLevel` (starting at `1/1`, persisted in SaveVersion `37`, refilled on Inn/Hook `2106` Script Rest `0x001B5350` and preserved/refilled across `StartNewGamePlus` `0x0012F1B0..0x0012FB88`) in `Wild3World`; wired `PartySummonGuardian` MTC gating (`actor.Mtc <= 0` -> `LastSummonInsufficientMtc` / `BattleCombatMessages[23]` `"Insufficient MTC!"`, `0x00157F04`), `-1` MTC spend (`0x00159DF4`), summon-kill MTC EXP (`max(1, enemyLv*100/actorLv)`, `0x002005AC -> 0x0018E220`), and Battle Victory MTC level-up (`(expTable[rank+1]-expTable[rank])*100`, `0x00234968 -> 0x0018E2E0`) into `Wild3Battle`, `BattleScene`, and `StageScene`; aligned `PS #47 MTC Recovery` (`AdvanceMtcRecoverySteps`) to restore Current MTC instead of ARM bullets, `#34 Growth Egg` (`UseGrowthEgg`) to raise `Mtc`/`MaxMtc` by `+1` (cap `100`, removing the fabricated passive `2x EXP` battle multiplier), `#21 Grab Bag` / `#22 Big Grab Bag` (`OpenGrabBag`) to grant `+500` / `+1,000` EXP with level-up fanfare, `#23 LVL Apple` (`UseLvlApple`) to sync `Experience` to the new level floor, and `ApplyLevelUp` to add `newMaxHp - oldMaxHp` (suppressed by `#146 Corpse Ring`), verified across `tests/BoundaryContracts.cs`, `tests/StageContracts.cs`, and `tests/StageSceneContracts.cs`.

- **Retail `SCUS_972.03` Personal Skill Bonus EXP Activation Wiring (`0x0023F7B0`), Lock On `2.0x` Critical Formula (`MenuHelps[24]`), & BattleScene FP% Escape (`0x00208C20`)**: wired all retail `0x0023F7B0` Bonus EXP Personal Skill activations across `Wild3Battle` (`#0..#9` Status Wards, `#13..#20` Elemental Wards, `#22` Critical Hit, `#23` Counterattack, `#24` ATT Blocker, `#25` Defender, `#26` Finest Arts, `#27` Auto-Reload, `#28` DEF Null, `#29` Resurrection, `#30` Power Cancel, `#31..#37` SOS triggers & SOS Power Boost, `#40` Weakness via explicit `casterMemberIndex`, `#44` Arcana Blocker, `#45` Necronomicon, `#46` ATT Plus, `#48` Green Thumb, `#51` Force Charge, `#52` Life Charge, `#56` Status Guard) with retail `0x0023F7B8..0x0023F7C4` Sandcraft/Lombardia vehicle suppression; upgraded `PartyLockOn` from a `1.5x` placeholder to retail `RetailCriticalDamage` (`2.0 + 0.25*(critRank+sosCritRank)`) with `#37 SOS Power Boost`, `#28 DEF Null`, `#46 ATT Plus`, `Valiant`, `ElementNull`/`ElementAbsorb`, `TryAutoReload`, `_invisible` clear, and enemy counter triggers; and wired `BattleScene` Escape (`case 8`) through retail `PartyEscape` (`rand()%100 < actor.Fp`) with `BattleCombatMessages[36]/[14]/[18]` and failed-escape counter/turn advance, verified across all 5 contract suites (`boundary_contracts`, `stage_contracts`, `map_contracts`, `title_contracts`, `stage_scene_contracts`).

- **Retail `SCUS_972.03` Battle Field Zones (`Zone 0..11`, `0x001509F0`/`0x0015C8F0`/`0x001FD540`/`0x00201DC0`/`0x00205580`/`0x00213784`), Luck Transition Mode 3 KO Penalty & FP=0 (`0x002E9D40`/`0x001FF200`/`0x0018E1E0`), & Hyper/Valiant/Attachment Mutual Exclusion (`0x0020AA3C`/`0x0020EC18`/`0x0020EDDC`)**: replaced `1.5x` `ZoneBoostsElement` with retail `RetailElementalZoneRelation`/`ApplyElementalZoneMultiplier` (`2.0x` matching element, `0.25x` opposing element across all party/enemy elemental hits, removing the fabricated `ContaminatedCrust -> Earth` boost) and wired `0x001FD5B0` elemental-zone enemy `Active50`/`Active100` immediate activation; implemented `Zone 8 DefenseField` (`damage / 5` on physical hits), `Zone 9 ResistanceField` (`damage / 5` on magic/summon hits, fixing `isMagic: true` + `#37 SOS Power Boost` on `PartyArcImpulse` & 2 magic Arcana), `Zone 10 HasteField` (`rand() % 100` randomized turn-order RFX in `GetTurnOrder`), and `Zone 11 ContaminatedCrust` (`MaxHP / 10 + 1` end-of-round party damage via `ApplyContaminatedCrustTick`); added Mode 3 downward-only Luck table to `Wild3World.RetailLuckTransitionTable` (`0x002E9D40`), wired KO FP zeroing + Mode 3 Luck penalty in `TryResurrectOnKo` (`0x001FF200..0x001FF214`) and Level-Up Mode 1 Luck roll (`0x0018E1E0`) in `ApplyLevelUp`; and enforced full 3-way mutual exclusion across `PartyHyper`, `PartyValiantBuffArcana`, and `PartyAttachmentArcana`, verified across all 5 contract suites.

- **Retail `SCUS_972.03` `AddFP` Force-Level-Up Triggers & Sleep Block (`0x001FD920..0x001FE078`), Thief Stolen Item/Gella Recovery (`0x001FF834..0x001FF968`), & Buff Slot 2 (`0x26F2` / `_inspired`) MAG `2.0x` Parity (`0x00213B9C..0x00213BD4`)**: updated `Wild3Battle.GainForcePoints` so `Sleep` blocks FP gain (`0x001FDB4C`) alongside `Glass`/`Bronze` stage 5, and crossing ANY 25-FP Force Level Up boundary (`25`, `50`, `75`, or `100` FP, `0x001FDD04..0x001FDD9C`) fires `#42 Restoration` (clearing all statuses, Bronze stages, and status timers) followed by `#41 Regeneration` (`MaxHP * rank / 10`), gated by retail once-per-round flags cleared at round start (`0x0015AB5C`/`0x00208878`); tracked per-enemy stolen items and stolen Gella so defeating a thief before it flees returns stolen items to spoils and stolen Gella to victory Gella (`0x001FF834..0x001FF968`); and aligned buff slot 2 (`0x26F2` / `_inspired`, set by Lombardia `#115 Mighty Might` and `PartyInspireArcana`) with retail `0x00213B9C..0x00213BD4` & `0x002DE8AC[1]` (`" doubled MAG damage!"`) by removing the fabricated `1.5x` physical ARM boost and applying `2.0x` to Magic/Arcana/Extension/Familiar/ArcImpulse/Elemental Gems/Magic Enemy Powers (also fixing `isMagic: true` and `#37 SOS Power Boost` activation in `PartyFamiliarArcana`), verified across all 5 contract suites.

- **Retail `SCUS_972.03` Non-Stacking Lethal EOR Hazards (`0x00205550..0x00205714`, `0x001FD710`, `0x002133A8..0x00213454`), Multi-Turn Non-Consumed `Hyper` (`0x00213B88`), & Exact `Permanence` Buff Decay (`0x00205718..0x002058D8`)**: aligned `Wild3Battle.ApplyEndOfTurnStatus` and `ApplyEnemyEndOfTurnStatus` with retail `0x00205550..0x00205714` so each combatant takes at most ONE non-stacking lethal end-of-round hazard tick (`0x22($16)` Poison `MaxHP/5+1` regardless of Disease > Zone 11 `Contaminated Crust` `MaxHP/10+1` for party slots 0..3 > `0x2b($16)` Burning Afro `MaxHP/20+1` ignited by Fire on Monster IDs `369..372` `Afro`/`Todd`/`Cat (?)/Shady`), triggering KO/FP=0/Mode 3 Luck penalty/`#29 Resurrection` when HP hits 0; upgraded standard timed buffs (`Hyper`, `Mighty Might`, `Valiant`, `Quicken`, `Turbulence`, `Status Lock`) to retail `3..6`-turn durations (`RetailBuffDuration`, `0x00206A80`) and stopped all 13 physical attack sites from falsely consuming `Hyper` on a single attack (`0x00213B88`); and wired `TickBuffDurations` into both `ExecuteQueuedRound` and `BattleScene` interactive round end matching `0x00205718..0x002058D8` (`Permanence` freezes standard buffs `0x00..0x09`/`0x0e` while branching to `0x00205890`, unconditionally clearing `Replay` `0x0b` and still decrementing elemental counter-buffs `0x0c`/`0x0d`), verified across all 5 contract suites (`boundary_contracts`, `stage_contracts`, `map_contracts`, `title_contracts`, `stage_scene_contracts`).

- **Retail `SCUS_972.03` Single-Target `#15 Ambrosia` (`0x0022605C`, `Act#165 TargetScope=0`, `0x0021128C`), KO-Only `#13 Nectar` (`0x00225F20`, `0x0020EF60`), Flat Camp Berries (`0x00225B90..0x00225D64`), Effective-Luck `#16 Tiny Flower` (`0x00226174`), Cross-Side Enemy Heal Items (`0x00210D50..0x00211320`), & Post-Battle VIT Recovery (`0x00234A70..0x00234BC0`)**: aligned `#15 Ambrosia` to single-target in both Camp (`Wild3World.UseItemOutOfBattle`) and direct Battle (`Wild3Battle.PartyUseItem`, `BattleScene` target selection) while keeping Virginia's `PartyMystic(Ambrosia)` party-wide (never clearing `KoCount` or refilling Camp VIT, and clearing status timers/Bronze tracking on revive/cure); aligned `#13 Nectar` to exclusively clear `KoCount = 0` (`RetailBerryHeal(Nectar) == 0`, preserving `IsBattleConsumableItem`/`IsMysticItem` membership); aligned Camp berries (`Heal`/`Potion`/`Mega Berry`) to flat `+300`/`+1,000`/`+3,000` HP clamped to `Wild3World.EffectiveMaxHp` without Camp `#48 Green Thumb`; updated `UseTinyFlower` to check effective Luck (`min(4, baseLuck + PS#54 LuckBoost) < 4`); fixed `PartyUseHealItemOnEnemy` from placeholder `500/2000/9999/500` values to retail `RetailBerryHeal` (`300/1000/3000` + `#48 Green Thumb`) & `RetailReviveFruitHp` (`25%` MaxHP); and removed the fabricated post-battle `ClearMind * 5` VIT refill from `EvaluateOutcome`, verified across all 5 contract suites (`boundary_contracts`, `stage_contracts`, `map_contracts`, `title_contracts`, `stage_scene_contracts`).

- **Retail `SCUS_972.03` Post-Crit Additive Physical Damage Pipeline (`0x00213A54..0x00213E08`), Additive Magic Modifiers (`0x0020D310..0x0020D378`), & Physical Elemental-Attachment Sleep/Magic Flags**: extended `Wild3Battle.RetailAdditiveDamageBonus` with `ElementNull` (`+50%`) and `ElementAbsorb` (`+100%`) counter-buffs and ordered Critical Hit before additive bonuses (`Hyper`, `ElementNull`, `ElementAbsorb`, `#37 SOS Power Boost` on post-DEF damage, and `Valiant` missing HP) across `PartyAttackCore`, `PartyLockOn`, `PartyGatling`, `PartyRetailGatling`, `PartyRetailGatlingTargets`, `PartyReplay`, `ApplyArmDamageModifiers` (`PartyPierceShot`/`PartyScatterShot`/`PartyFinestArts`), and `DealVehicleDamage`; fixed all 7 elemental-attached physical attack `ApplyElementalHit` call sites to pass `wakeSleep: true, isMagic: false`; and unified additive `_inspired` (`+100%`) + `#37 SOS Power Boost` (`+rank*25%`) via `ApplyRetailMagicDamageModifiers` across `PartyArcana`, `PartyExtension`, `PartyFamiliarArcana`, `PartyArcImpulse`, `PartyUseCopiedEnemyPower`, `PartyUseElementalGem`, and the `PartyMystic` gem path, verified across all 5 contract suites (`boundary_contracts`, `stage_contracts`, `map_contracts`, `title_contracts`, `stage_scene_contracts`).

- **Retail `SCUS_972.03` Glass Magic Nullification & 100% Physical Shatter (`0x00210074..0x002101A8`), Bronze Stages 1..4 Progressive Stat-Zeroing (`0x00208630..0x002087AC`), `#52 Life Charge` Corpse Ring Guard (`0x00151860..0x00151888`), & Physical Hit `+6 FP` (`0x00214B28`)**: removed all fabricated `Glass` `2x` damage multipliers and misattributed `3/32` shatter rolls across `Wild3Battle` (`ApplyEnemyDamage`, `EnemyAttack`, `EnemyMagicAttack`, `EnemyAttackAll`, `ExecuteConfusedPartyTurn`, `ExecuteRetailEnemyAction`), enforcing retail `0x00210088` non-physical/magic nullification (`0` damage, no shatter) and `0x002100C8` 100% physical shatter instant-KO (clearing Guard & Glass and setting Fallen unconditionally); implemented retail `0x00208630..0x002087AC` progressive Bronze stat-zeroing on both enemies (`Wild3Enemy.EffectiveEva/EffectiveAim/EffectiveAttack/EffectiveReflex`) and party members (stage >= 1 `EVA=0`, stage >= 2 `AIM=0`, stage >= 3 `ARM ATP=0` via `EffectivePartyBaseAttack`, stage >= 4 `RFX=0`); added the `#146 Corpse Ring` zero-heal check to `#52 Life Charge` in `PartyGuard` while preserving PS #52 activation recording (`0x0015183C`); and aligned `PartyAttackCore` hit FP gain to retail `+6 FP` (`0x00214B28`), verified across all 5 contract suites (`boundary_contracts`, `stage_contracts`, `map_contracts`, `title_contracts`, `stage_scene_contracts`).
