# The script interpreter and the engine boundary

## The three layers

    THE INTERPRETER owns the script and the game state: opcodes, scheduling, variables, call frames, one campaign
    state and one roster. It never draws, never loads a texture and never names an engine type.

    THE INTERFACE is what the interpreter asks the world to do. It is the reusable artifact: an implementor answers
    it with their engine's calls.

    THE ADAPTER is one implementation of that interface. This repository's answer uses wol-engine.

The engine is one adapter among possible ones. An implementor who wants another engine answers the same interface
with that engine's calls and gets the same game. Nothing in the interface may require wol-engine.

## What lives where

`gameplay/WildArms.Scripts` is the family core. It holds the machine — the program counter, the call frames, the
script's variables, the instruction budget — and the machinery every handler shares: the operand reader, the
opcode table and the fault. It names no title, so Wild Arms 4 and Wild Arms 5 use it as they are.

`gameplay/Wild3.Gameplay` is Wild Arms 3's own layer: the script containers off the disc, the opcode table and the
campaign state (`Wild3World`). It references the family core and nothing else.

`runtime/Wild3Host.cs` is the adapter: the one implementation of `IWildArmsHost`, answering the interpreter with
calls on the engine's field scene, sound owner and scene owner.

The compiler enforces this. The two script libraries are separate assemblies that reference neither Godot nor
wol-engine, and `tests/boundary_contracts.tscn` fails the build if that ever changes.

## The host interface

`IWildArmsHost` is what a Wild Arms script reaches outside itself: the game's own values, a message, a sound, an
actor's move, a facing, the camera, a battle and a scene change. Each is a typed request
(`WildArmsMessage`, `WildArmsSound`, `WildArmsMove`, `WildArmsCamera`) so that the interpreter never sees a
dictionary, a variant or a property bag.

`NameThing` is the request an instruction of the disc's own programs makes. It names the thing the opcode names and the
two things the operands name, as `WildArmsThing` — the kind the disc gives a thing, the game's own text when it
carries any, and the disc's own numbers when the thing carries those. A thing the stage running holds no such thing of
is nothing.

The numbers are how the interpreter hands the stage's own data to the game. A thing that names a place carries the
numbers the disc writes at that place: a chain of a stage names a place in the stage's own image, and the lists of
numbers there are the places the stage's own things stand at, the routes they walk and the colours they are drawn in.
The interpreter resolves the thing and its numbers; the game decides what they mean. The numbers are handed over in the
lists the disc writes them in, because a chain's body holds several of them and the game is the one that knows which is
which.

A mechanism the interpreter needs and the engine does not have belongs in **wol-engine**, not in the adapter.

## The rules the interpreter follows

These are the owner's rules for script execution, from the Xeno/Xenogears plan this project follows.

- One interpreter per script language, one opcode table, every opcode implemented once for every script on every
  disc. An opcode is implemented once and from then on applies everywhere.
- Operand decoding, variables, branches, waits and calls are written once and shared by every handler.
- No special handling: a handler never checks which field, battle or actor it runs in. Where retail behaves
  differently, the difference comes from state. An architecture test fails the build on field, battle or
  actor-number conditions in interpreter code.
- No allowlists: no verified-field lists, declared rosters or per-field fix-up passes. A script runs when every
  opcode it uses is implemented.
- An unimplemented opcode stops with the interpreter, the opcode, the operands and the script address, wherever it
  appears. `ScriptFaultException` carries exactly those.
- Progress is measured per opcode: a scanner lists every opcode the disc's scripts use, its count, where it occurs
  and whether it is implemented.
- The instruction budget keeps one frame's work bounded: a program that spends it is run again on the next frame.

## The machine

`ScriptMachine` runs one program at a time.

    Start(program, entry)  runs a program from one of its entries
    Run()                  runs until the budget is spent, the program waits or it ends
    Wait()                 a program stops here and is run again when the world is ready
    Call(target)           enters a subroutine; Return() comes back to the next instruction
    Jump(target)           continues elsewhere

`ScriptContext` is what a handler is given: the program's bytes, the reader over its operands, the script's
variables, the host, and the ways to change where execution goes next. The fall-through is the first byte after the
operands the handler read.

`ScriptOpcodeTable` holds one handler per opcode and refuses a second one for the same opcode, so that an opcode
is implemented exactly once.

Every opcode also carries its operands (`ScriptOperandLayout`): what they are called and how wide they are. The
operands say how long an instruction is, so the machine continues after them whatever a handler reads, and a
handler that reads past them is a fault rather than a wrong program counter. An opcode may be **declared** before
its handler is written, because the scanner needs an opcode's operands to find the next instruction.

A layout may also be **terminated**: `ScriptOperandLayout.Until(byte)` says the operands run until a byte of their
own ends them, and their length is whatever the program holds.

A layout may instead say that the record **ends with a byte of its own** — `ScriptOperandLayout`'s end byte. The byte
is not an operand, but the record's length counts it, and a record whose end byte is not the one the layout names holds
nothing: the disc leaves such a slot empty, and the machine and the scanner both step over it. Wild Arms 3's disc
frames its instructions that way — an opcode, two operand bytes, and the byte `0x7F` that ends the record — so a
handler reads the operands without the byte that ends the record.

`ScriptOpcodeTable.Scan(program)` walks a program and says what it found: every opcode the program uses, how often
it occurs, the script addresses it occurs at, and whether the interpreter implements it. The walk stops at the first
opcode the interpreter has not declared, because without that opcode's operands the next instruction cannot be
found, and the scan says where it stopped. That is the measure of progress per opcode: a script runs when every
opcode it uses is implemented.

## Wild Arms 3's opcodes

The disc's own event data holds the opcode space. Every byte of every stage program on the disc lies between `0x00` and
`0xAE`, so the script language has **175 opcode bytes, `0x00` to `0xAE`**. The byte `0x7F` ends an instruction and so
is never an opcode of one, `0xAD` is the one byte in the range the disc's programs never use, and the byte `0xDF` opens
a program's own header record rather than an instruction of it. Across the seventy-six scripts the disc holds, **174**
distinct opcodes are used.

The opcode byte is not a bare number: in the world map's own image it is the index of a **thing** in the stage's own
table of things, so an opcode stands for the thing of that number and the thing carries the game's own text and the
links it makes. Nine of the world map's twenty opcodes name things that carry the world's own words — the signpost
that says "West from here is the mining town of Little Rock." is the thing of the number `0x64`. The tables of the
other images hold their own things in their own order, and there the opcode does not name a thing the way it does in
the world map.

The **operand** bytes index the same table. The world map's program says so plainly: the eighteen values it uses as
operands are its own twenty opcodes less the two it never uses as an operand, `0x85` and `0x8D`. The other images'
programs reach no further than `0x9D`, which is inside their own tables.

**What the twenty things of the world map are.** The world map's own program names twenty things, and the world map's own
table says what they are. Nine of them carry the world's own words, and they are the world's signposts: the signpost
that says "West from here is the mining town of Little Rock." is the thing of the number `0x64`, "East Highlands
Station — Where the sun sets" is `0x74`, "Nobody could leap across this ravine" is `0x6C`, "Always save regularly" is
`0x7C`, and "You can't carry any more" is `0x8D`. Nine more open with the kind `0x0B` and carry no words: they hold
numbers and links instead, in a tree of tagged pairs — the thing of the number `0x09`, for instance, holds the number
`0x07D6`, links to three other places in the world map's own image, and then a run of tagged values. The remaining two
are of kinds of their own. The world map's program is therefore a list of the world's own things, most of them
signposts.

**The opcode's body is its script.** A thing of the form `0B 14 10` and its own number and a whole address names its
own body at that address, and the body is the thing's script: a run of the disc's own records, each of which opens with
an opcode and carries the operands that opcode takes. The body runs to the byte before the next thing's record, where
the byte `0x00` ends it, and every one of the eight hundred and seventy-four bodies the disc's things name ends with
that marker. The opcode of a program names the thing, and the thing names the body that says what the opcode does: of
the world map's two hundred and fifty instructions, two hundred and eighteen name a thing that holds a body of its own,
and of the world map's two hundred things, one hundred and eighty-two name one. Over the disc the bodies hold two
thousand four hundred and ninety-three records over one hundred and thirty-four opcodes, and the disc's own grammar
reads two thousand two hundred and fifty-two of them and stops in two hundred and forty-one of the bodies.

The bodies name their own records too: the byte `09` and a whole address names the record at that address inside the
body, and the record of the form `0B 09 14 10` and a number and a whole address names the record that carries that
number. What the retail walks, and in what order, is still not established.

**The record is not a chain.** A record could have been a link into the program, and it is not: over the world map's own
program, over the stage a new game begins in and over a third program, no column of a record agrees with any column of
the record that follows it, at any distance up to three, apart from the world's own `0x00` operands repeating, which is
what the many zero operands give on their own. The program is a flat list, and nothing on the disc says how the retail
walks it.

**Sixty-three programs in seventy-eight images.** Seventy-six of the disc's images hold a program, and they hold
sixty-three programs between them. The world map's program — 250 instructions over twenty opcodes — is held by the
images 0, 67, 68 and 69; a program of 255 instructions over 117 opcodes is held by the images 1, 8, 11 and 66; a
program over 121 opcodes is held by the images 50, 51 and 52; and the program of the stage a new game begins in is held
by that image and by the five train stages. The three images that hold the world map's program hold tables too small for
it — theirs hold 21, 41 and 101 things — so the program they share is the world map's own and not theirs, and only the
world map's own image holds a table the program fits. Two of the images hold no program at all: the attract stage's own
and the one behind the retail's opening movie.

**How long an instruction is.** The disc frames an instruction as an opcode, two operand bytes, and the byte `0x7F`
that ends the record: four bytes. Every opcode of every program on the disc takes exactly **two** operand bytes, so an
instruction's length is known before it is read and needs no table of lengths. The byte that ends the record is what
tells a record from an empty slot: the disc writes four zero bytes where a program has nothing to say, and the byte
that ends such a slot is `0x00` rather than `0x7F`.

## The `SShd` blocks (`SNDN2DRV.IRX` PS2 sound headers)

> **Resolved**: The `SShd` blocks across `SYS/SYS.BIN` (1), `SCUS_972.03` (4), `STG/STGEVTD.BIN` (133 valid stage headers paired with `Header[5]`/`Header[6]` in `STG/STGSE.BIN`), `BTL/BTLODT.BIN` (128), and `BTL/BTLMON.BIN` (827) are Sony PS2 `SNDN2DRV.IRX` sequenced SFX headers (`.HD`), not a second event script language. They are decoded and synthesized directly by `Wild3SfxBank`.

Historically during initial disc exploration, the four bytes `SShd` were catalogued as: and a script's entry is **128 bytes** long: the runner takes
an entry number of `0` to `0x7F` and a second number below `0x80`, and it walks the header's own tree of halfword
indexes to find the entry. The blocks the disc holds are **not** empty. Every script of the disc lays its own data out the same way: eighty-eight
bytes of `0xFF`, then a ramp of counting bytes — `0x00`, `0x00`, `0x00` and `0x01` to `0x7F` — then a run of halfword
offsets that rise, from two of them to ninety-three, and then the rest of the script's own data, from sixty-six bytes
to two thousand eight hundred and forty-six. A hundred and twenty-three of the hundred and thirty-three scripts of the
disc hold a body of their own. What that data is written in, and what the offsets name, is not established: the disc
writes it in the same form in many other places, as runs of sixteen-byte records that carry a number which rises.

So the disc's four-byte records are still best read as the game's own *source*, and these blocks are the disc's own
scripts. **How the two are related, and where a compilation from one to the other would happen, is not established.** The retail
executable never reads the event data at `0x00700000` outside the loader that reads it from the disc, and the stage
modules' own code — which is where the field's logic lives, and which calls two hundred and thirty-three functions in
the retail executable — holds no dispatch over the disc's opcode space either: its tables are of six, forty-one and
sixty-five entries, and no table of a hundred and seventy-five entries is anywhere on the disc.

Nor is there a dispatch table for the opcode space anywhere on the disc: the retail executable holds one table of two
hundred and fifty-six pointers, and it is a self-referential list of its own entries rather than a table of handlers,
and the stage modules' own data blocks hold no long run of pointers into their own code at all.

The interpreter declares **all 175** of them with that layout — an opcode, two operand bytes, and the byte `0x7F` that
ends the record — so there is no allowlist and no subset, and **every one of the 175 opcodes has a handler**.
`Wild3Interpreter.ScanScripts()` walks every script the disc holds — the seventy-six programs of the seventy-eight
images — and reports what they use and how much of it the interpreter implements. The disc's scripts use 174 of the
175 opcodes, and all 174 are implemented: the scan reaches the end of every script and every opcode it lists is
implemented, so every program on the disc runs to its end. The stage scene runs the disc's own program and says what
it named. See [docs/STAGE.md](STAGE.md) for what the disc establishes about the scripts themselves.

## What an opcode does

Every instruction of a disc program names **three things**: the thing the opcode names and the two things its operand
bytes name, all three of them of the stage's own table of things. The disc establishes that much and no more. It does
not say what an individual opcode does beyond naming its three things, and it does not say what a thing *is* beyond the
kind the disc gives it and the game's own text when it carries any. The world map's own image shows the shape plainest
— the signpost that says "West from here is the mining town of Little Rock." is the thing of the number `0x64`, and
the world's program names it — but the retail's own code that would say what naming it *does* has not been found.

So the interpreter implements every opcode the same way: it resolves the three things against the stage's own table and
hands them to the host, and the host decides what a thing means. The rules the owner's plan sets hold exactly. There is
one handler, shared by all 175 opcodes, and it knows nothing about the field, the battle or the actor: an opcode is
implemented once and from then on applies everywhere, and a handler never checks where it runs.

This is deliberately uniform. Inventing a hundred and seventy-four distinct behaviours would be fabrication: the disc
does not carry the evidence for it. **What each opcode does is still an open question**, and it is the same question the
retail's own compiler answers — the disc's records look like the game's *source*, and the retail compiles them into the
script blocks it allocates at runtime. Where that compilation happens, and what the compiled opcodes do, is what the
next step of this work is.



## The retail 36-opcode event VM (`Wild3EventVm`)

The retail executable (`SCUS_972.03`) runs event scripts from `STG/STGEVTD.BIN` (loaded via `0x1651F0(-4)` at `0x00700000`) using a 36-opcode bytecode virtual machine:

- **Loader (`0x1728E0`)**: copies the stage event image header (`0x00700000`) into VM globals (`0x66406C`–`0x6640AC`). `Header[0]` (`0x664070`) is the table of event script entry pointers.
- **Event start (`0x177580`)**: sets the VM program counter (`0x663F90`) to `((uint32_t*)Header[0])[eventIndex]`.
- **Main dispatch loop (`0x178670`–`0x178728`)**: fetches one opcode byte and dispatches through the 36-entry function-pointer table at `0x002B51C0` (`0x00`–`0x23`). A handler returns `-2` to continue the loop, `-1` to yield/end, or a non-negative opcode to resume on the next frame.
- **Expression evaluator (`0x171C10` read / `0x171C40` assign)**: prefix expression bytecode dispatched through `0x002B4EE0` (read) and `0x002B4F90` (write), supporting comparisons (`0x00`–`0x05`), bitwise (`0x06`–`0x08`), logical not (`0x09`), arithmetic (`0x0A`–`0x0E`, with RHS evaluated before LHS), 16-bit immediates (`0x10`), accumulator (`0x11`), random (`0x12`), script variables (`0x13`), game flags (`0x14`), 24-bit values (`0x15`), argument-frame locals (`0x16`), Gella clamped to 9,999,999 (`0x21`), active leader / Inn cost (`0x22`), inventory held/give/take (`0x26`), and tool grants (`0x2A`), with `0x14(-1)`/`0x14(-2)` resolving the active actor's `Header[1] +0x00/+0x02` flags over all 8,192 retail flags.
- **Coverage on the retail disc**: `Wild3EventVm.ScanAll()` decodes **22,342** event script entries and **312,168** reachable instructions across all 78 stage images of `STG/STGEVTD.BIN` with **0 stops** and **32/32** used opcodes implemented (all **36/36** retail opcodes registered once in `Wild3EventVm.Opcodes`).
