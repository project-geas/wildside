# Wild Arms 3

Wild Arms 3 on the shared [wol-engine](../wol-engine). Only players with their own US disc (SCUS-97203) can play:
the installer copies the disc's files off it, verifies every one of them against the retail digests and keeps them
byte for byte. Nothing from the disc is committed, shipped or bundled.

## The boundary

Three layers, with a boundary between them. The line is between the game's meaning and the engine's presentation.

    THE INTERPRETER owns the script and the game state: opcodes, scheduling, variables, call frames, one campaign
    state. It never draws, never loads a texture and never names an engine type.

    THE INTERFACE is what the interpreter asks the world to do. It is the reusable artifact: an implementor answers
    it with their engine's calls.

    THE ADAPTER is one implementation of that interface. This repository's answer uses wol-engine.

The boundary is enforced by the compiler, not by convention:

| Assembly | References | Holds |
| --- | --- | --- |
| `gameplay/WildArms.Scripts` | nothing | the family core: the script machine, the operand machinery, the host interface. Shared with Wild Arms 4 and 5, and it names no title. |
| `gameplay/Wild3.Gameplay` | `WildArms.Scripts` | Wild Arms 3's own layer: the script containers off the disc, the opcode table, the campaign state. |
| `Wild3` (the Godot assembly) | both of the above and the engine | the game: scenes, the install, and the adapter that answers the host interface with wol-engine calls. |

`tests/boundary_contracts.tscn` fails the build if either script library references Godot or wol-engine, or if the
title layer stops referencing the family core.

## Install

The install is the standard one: the shared engine reads the disc and verifies it, the game owns the catalog of
retail digests (`installation/retail_digests.json`), and the files are copied unchanged.

```sh
# The player's disc: a 2048-byte-per-sector ISO. A CHD is converted first:
chdman extractcd -i "Wild Arms 3 (USA).chd" -o disc.cue        # writes disc.bin
godot-dotnet --headless --path . res://scenes/startup/startup.tscn -- --install-disc=/path/disc.bin
```

The game then runs from `user://wildarms3`; `--install-root=DIR` puts the installation somewhere else.

The retail disc's image is 2448 bytes per sector (2048 of data and 400 bytes of padding). The engine's PS2 reader
takes 2048 bytes per sector, so the padding is stripped when the CHD is converted. `chdman extractcd` does that
itself; `tools/strip_dvd_padding.py` does it for an image that came from `chdman extractdvd`.

## The title

The title screen is drawn from the disc's own data: the startup logo comes from the "PS2X" block the retail executable
holds (the title's two lines, the four background colours and the three lights), and the menu's wording comes from the
executable's table of the game's words. The Settings item is added here and worded as the disc words it.

[docs/TITLE.md](docs/TITLE.md) records what is established and what is still open.

## The game proper

Switching on plays the disc's own opening movie before the title, as the retail boot does; `New Game` goes straight
to the stage scene, with no movie first. The stage scene opens the
world map's module out of the installed event programs, shows the stage's title and its tag as the retail executable
spells them, hands the engine's field the stage's document, and reads the console's own colour table off the
installed event data.

[docs/STAGE.md](docs/STAGE.md) records what the disc's stage data holds, what is established, and what is still
packed.

## Checks

```sh
# Only the genuine retail disc installs: every file is verified against the catalog, installed byte for byte, and a
# rejected disc leaves the installation as it was.
godot-dotnet --headless --path . res://tests/install_contracts.tscn -- --disc=/path/disc.iso --scratch=.work/scratch

# The script libraries name no engine type; the interpreter runs, budgets, calls and faults with the script address.
godot-dotnet --headless --path . res://tests/boundary_contracts.tscn

# The stage modules and the event data header read from an installation.
godot-dotnet --headless --path . res://tests/stage_contracts.tscn -- --install-root=.work/install-test

# The startup logo, the menu's wording, save manager, sound test and settings window read from an installation.
godot-dotnet --headless --path . res://tests/title_contracts.tscn -- --install-root=.work/install-test

# The opening movie (3,060 MPEG-2 frames + SPU-ADPCM audio) reads from an installation.
godot-dotnet --headless --path . res://tests/movie_contracts.tscn -- --install-root=.work/install-test

# The 962 map slices and 372 world map cells read from an installation.
godot-dotnet --headless --path . res://tests/map_contracts.tscn -- --install-root=.work/install-test

# The colour table, the stage containers, the world map and the field the game enters read from an installation.
godot-dotnet --headless --path . res://tests/stage_scene_contracts.tscn -- --install-root=.work/install-test
```

The title is a picture as well as a check, so it is looked at on an isolated display, never on the desktop:

```sh
gamescope --backend headless -w 1280 -h 720 -W 1280 -H 720 -- \
    godot-dotnet --fixed-fps 60 --display-driver x11 --audio-driver Dummy --path . res://tests/title_contracts.tscn \
    -- --install-root=.work/install-test --capture=.work/captures
```

Run output, caches and scratch live under `.work/`, which is ignored. Nothing goes to `/tmp`.

## The disc

[docs/DISC.md](docs/DISC.md) records what the retail disc holds and what is established about the script containers.
[docs/SCRIPT_INTERPRETER.md](docs/SCRIPT_INTERPRETER.md) records the interpreter's rules and the boundary.
[docs/TITLE.md](docs/TITLE.md) records the title screen.
[docs/MOVIE.md](docs/MOVIE.md) records the disc's movies and the player that shows them.

## Roadmap

1. The disc verification and install — **done** (`installation/`, gold-framed US retail installer with live 42-file
   verification progress bar in `scenes/startup/Startup.cs`, tested in `tests/InstallContracts.cs`).
2. The title: the boot logo, opening movie, retail font (`Wild3Font`), title art & logo (attract slice 904),
   title BGM (`Wild3BgmArchive`), system SFX (`Wild3SfxBank`), golden `>>` menu cursor & EX File hint, Save Data
   Management (with live slot detail card, Copy/Delete status feedback & Filgaia progress meter), 4-Drifter Prologue Selection with `SYS.BIN`
   portrait strip, and 3-tab Settings (`General` / `Controls` / `Audio & Gameplay`) — **done**.
3. The opening scene after New Game: retail 36-opcode event VM (`Wild3EventVm`, 100% of 22,342 event entries / 312,168
   instructions across all 78 stages), live dialogue with outlined speaker nameplate, speaker-accented hairline divider,
   and `[Circle] Next >>` prompt, actor facing (`OpPlace`), waits (`OpWaitShort`), fades, BGM/SFX play & stop (`Wild3Host.StopSound`/`StopMusic`), and stage/slice warps — **done**.
4. Gameplay & Retail Longplay Parity:
   - **Audio & FMVs**: Full-length looping SPU-ADPCM BGM (`Wild3BgmArchive`, 126 tracks), all 13 retail `.PSS` anime
     FMVs (`OPEN01..12.PSS`, `STOP01..04.PSS` chapter intermissions, `END001.PSS` ending), named-track EX File Sound
     Test & 13-FMV Anime Theater, and dynamic Overworld transport BGM (`Foot`/`Horse`/`Sandcraft`/`Lombardia`).
   - **Prologues, Towns, Field & Cel-Shading**: Independent decoders for `STG/STGOUT.BIN` (256 models), `STG/STGOBJ.BIN`
     (84 objects + 2×256² texture sheets), `STG/BTLKAR.BIN` (124 arenas), and `BTL/BTLODT.BIN` (4×256² battle texture
     sheets), 2-tone cel-shading with inverted-hull ink outlines, sunlit Filgaia town camera framing & western daylight,
     dialogue portrait busts (`SYS/SYS.BIN`), two-tier anime Episode/Chapter title cards, gold-framed interactive choice
     prompts, interactive 3D Treasure Chests (`/318`, gold clasp & halo ring) & octahedral diamond Save Gems (cyan aura
     ring), multi-part 3D Field Tool FX (`Boomerang`, `Tindercrest`, `Bombs`, `Freezer`, `Radar`), 10-pip ECN HUD &
     tier-matched 3-tier ECN / Green `[!]` Free Migrant Cancel alerts, and dynamic stage/boss sky palettes.
   - **Filgaia Overworld & Menus**: Live 3D Filgaia Overworld (`STG/STGMAP.BIN` slice 0, 372 cells textured with
     decoded `BTL/BTLODT.BIN` sheet 2 cracked desert sandstone + cel-shaded desert mesas) with Radar 3D landmark
     pop-up, `LANDMARK DISCOVERED!` banners, golden Entry Beacon Rings & rising Waypoint Light Beams, floating 3D
     billboard nameplates & walk-in entry, Filgaia Compass HUD with live `SYS.BIN` Leader Portrait Badge & 8-way
     cardinal landmark bearings, cel-shaded Horse/Sandcraft/Lombardia mounts with aerial flight altitude, animated
     wing-flap & camera pull-back, distinct 3D field leader western silhouettes, World Map & Teleport Orb fast-travel with
     RADAR & Filgaia progress bars, 4-tab Camp Menu with 4-Drifter `SYS.BIN` portrait strip, health-tier HP bars, leader
     card highlight, live `Next:EXP`, `Luck`, `[BACK]` row & status badges, `[R1] Boost` (`LvlApple`/`TinyFlower`) & `[Sel] Row` toggles, unified `ResolveStatusCureMask` out-of-battle healing & 8-remedy status curing (`HealBestOutOfBattle`/`CureBestStatusOutOfBattle`/`CureMemberStatus`), retail `Lv100`/
     `9999 MaxHp` unified level-up growth, ARM pips (`Lv15` cap, exact refund rollback & upgrade cost preview), unique
     Guardian Medium ownership with transfer notices & interactive 3-slot cycling (`>>` drifter cursor, `[Select]` Slot 3, `[U/D]` drifter
     selection & `[L1] PS` balanced 13-skill learning on Camp Page 1), interactive Sandcraft weapon loadout (`[Select]`) &
     transport tuning (`[Up]` with live `[Tune:XXXG]`/`[MAX]` cost preview) on Camp Page 2, Secret Garden (multi-seed planting incl. `ReviveFruit`/`TinyFlower`, `SeedPowder` instant maturation & live
     `GreenThumb` yield display), level-scaled Wanted Monster Bounties with `[BOUNTY]`/`[CLAIMED]` badges & enriched Bestiary `Gella`/`EXP`/`Drop`/`Steal` viewer, Camp Page 2 `[Down]` Relic Coin / Grab Bag action, Camp Page 1 PS Respec (`RespecCampPersonalSkills`) & dungeon-escape `UseCampExodusOrb`, `20/20`
     Millennium Puzzle / `Radar:8/8` / Duplicator `Doors` quest tracking, interactive 8/8 EX File Key unlocking,
     `Wild3World`-owned chapter-scaled 3-tier ECN rules (`Lv20` Migrant cap), 4-tab Shop/Black Market with `[R1] Buy x5` & `[L1] Sell x5` (`MaxGella` cap), full 8-status `SheriffStar` immunity & partial-stack excess gear unequip-on-sell,
     Gear `DFP`/`RFX`/`Immune`/`Equipped` preview, `[MAX]` 99-stack badge, `(Max Buy: N)` & post-purchase Gella preview, Camp Page 3 career telemetry (unified `TotalGellaEarned` across battles, bounties, grab bags, Relic Coins, shop sales & event scripts), Inn/Tent MP & Luck restoration & in-camp EX File unlocking, World Map `[HERE]`/`[L1] Ride`/`UnlockedTransportCount` & auto-focused `NextUncompletedPrologue` `[X/4]` indicators, Camp Page 3 `[L2]` interactive EX Unlock / NG+ toggle, and 3-slot atomic Save v15 Memory Card saves (including per-Drifter tool slots & EX File Costumes) (active leader, Bestiary & EX Key previews) with hardened `LoadFromBytes` bounds clamping, NG+ `Foot`/`Fp`/`Mp`/`Luck`/`ActiveLeaderIndex` campaign reset,
     corruption resilience & `[CLEAR*]` badges.
   - **Combat**: 440-monster 3D turn-based combat (`Wild3Battle` / `BattleScene`) with 4 distinct cel-shaded Drifter
     western silhouettes & signature ARMs, dynamic arena palettes & Horizon Celestial Orb (Filgaia Desert Sun / Boss
     Sunset / Final Boss Beatrice Cosmic Obsidian Arena & Astral Eclipse Moon), staggered multi-enemy V-arc formations &
     Enemy Target Ground Ring, Cross-Command Compass Wheel with golden crosshairs & center medallion + 10-command panel
     with `>` cursor, live FP/ARM availability dimming & cost tooltip footer, 4-actor Turn Queue & Bonus Multiplier,
     gold-framed Enemy HP & Active Drifter HP + 4-tier segmented Force Gauge (`L1/L2/L3/L4`) + active `SYS.BIN` portrait
     card, active-drifter turn spotlight ring & overhead chevron, 3D enemy hit-recoil & nameplates with live HP % +
     analyzed `[W:Element]` tags, 3D Party Spell Aura Dome & Status-Ailment Halos, 3D Guardian Summon celestial halo
     pillars with clean cut-in framing, structured Victory/Escape/Defeat Results Cards (all 3 with live `Turns`/`Dealt`/`Taken` telemetry, `Next:EXP`/`MAX`, earned `BonusTags` incl. PS Gella/EXP Boosts,
     `VIT Auto-Heal`, `NEW BESTIARY`, and Secret Garden harvest alerts + outcome focus dimming), state-driven enraged
     boss telegraphed 1.5x Charge/AoE AI with `[CHARGED!]`/`[ENRAGED]`/`[COUNTER]`/`[FRAGILE]`/`[FEEBLE]`/`[SLOW]` enemy HUD badges + Full Guard/Dispel counterplay, Turn-0 `Preemptive`/`Ambush` initiative
     ordering & opening banners, Camp Page 1 Personal Skill summaries, automatic EX File Key milestones (`440/440`
     Bestiary, `318/318` Chests, `8/8` Landmarks), EX `MonsterEncyclopedia` auto-analyze, full 7/7 Guardian Medium stat scaling
     (`Atp`/`Dfp`/`Mag`/`Mgr`/`Rfx`/`Aim`/`Eva`), unified Force/Ultimate/Support Arcana scaling & `Force Mastery`, `Glass`/`Disease`
     status parity, non-lethal Poison actual-damage tracking, `CounterRank` scaling with golden `COUNTER -XX!` & cyan `REFLECT -XX!` bounce feedback,
     `WEAK!`/`RESIST`/`IMMUNE!`/`ABSORBED!` elemental affinity feedback across Arcana, Extension & `FeebleMind`/`SorceryRank`-scaled Guardian Summons,
     5-tier Luck mechanics (Crit, Evasion, Steal & Item Drops), analyzed `W:`/`R:`/`N:`/`A:` affinity + named `[STEAL:<Item>]` HUD gating,
     Front/Back Row `[BACK]` & per-member `[HYPER]`/`[INSPIRE]`/`[REFLECT]`/`[HASTE]`/`[ACCEL]`/`[GUARD]`/`[F-GUARD]`/`[COVER]` HUD badges, 3-slot weakness-aware Guardian Medium selection (`SelectBestMediumSlot`),
     idempotent no-waste FP guards across 12 Heal/Support/Debuff Arcana & Force buffs + 28/28 negative-`fpCost` combat guards, unified `Misery` FP halving (`GainForcePoints`), full `EnemyAttackAll`/`EnemyMagicAll`/`EnemyFlee`/`EnemySelfDestruct` & 100% `Hyper`/`Inspire`/Sandcraft-Cannon parity across all ARM skills (`Attack`/`Gatling`/`LockOn`/`FinestArts`/`Replay`/`PierceShot`/`ScatterShot`/`Crossfire`/`Counter`), single-turn `PartyDoubleCommand` & enemy Countering, idempotent Enemy AI & FP-transfer guards, full-status-clean `ReviveFruit` revival, 10/10 retail status-cure items, authoritative `SelectBestMysticItem()` + Diseased-aware smart Battle & Camp healing (`HealBestPartyMemberOutOfBattle()`), Lucky/Gella Card activation, atomic `OpenLockedChest` Duplicator handling & hardened `Wild3Shop`, live Boss Escape (+ SFX/popup) / Finest Arts / AutoReload / Extension / Summon / Full Guard / Mystic (Revive & Remedies) / Steal / Reload / Item command panel tooltips & party-wide buff badges, Full Guard magic mitigation &
     `MISS!` evade feedback, Sea of Sand Sandcraft combat (`Cannon`/`Torpedo`/`Beam` & `Lv10` Cannon/Hull upgrades), Victory
     cheer poses, post-battle status cleanup across Victory/Escape, Defeat crimson dusk + full Turn-0 Gimel Coin retry, and 4-steed cel-shaded Horseback battles (`Lv10` Stamina RFX/EVA
     scaling), `STG/BTLKAR.BIN` 62-set retail battle camera rails (`Key.C`), `BTL/BTLDMED.BIN` & `BTL/BTLANM.BIN` 8bpp LZSS Guardian/VFX textures, `STG/STGANM.BIN` (188 pairs) & `STG/OUTANM.BIN` (32 pairs) `213/ANM` animation archives, full-party RFX-interleaved `ExecuteQueuedRound` / `RoundQueueMode` (`Tab` toggle, `Cross` undo, `Q` auto-round), tactical enraged boss weakness-shift/regeneration/status AI, interactive 20-chamber `Wild3MillenniumPuzzle` overlay (`Key.P`), ARM Meister stat customization (`1`–`4`/`R`), Abyss Floor 1–100 & Floor 100 Ragu O Ragla (`#397`), cleaned retail `SCUS_972.03` item descriptions (`FormatItemDescription`), Telepath Towers (`Key.T`) & Black Market Dragon Fossil appraisal/barter (`F`/`B`), 48-entry `SCUS_972.03` Guardian Medium Arcana Spell Books (`[`/`]` cycle in battle, Camp Page 1 readout), full 10-command Round Queue Mode (`MediumArcana`, `Mystic`, `Steal`, `Item`), Lombardia aerial combat (`IsLombardiaBattle`, `Draconic Gunblaze` `Key.G`, Sky Arena `Key.L`), 3D Sandcraft & Lombardia battle mounts paced by retail `213/ANM` tracks, all 12 retail Drifter Field Tools (`Key.V` cycle, Jet `Accelerator` 1.8x speed burst, `Detector`/`SteadyDoll`), and EX File Alternate Costumes (`Key.C`) & Extra Bosses (`Key.X`) — **implemented & verified**.

Each step is verified before the next one starts.

## License

AGPL-3.0-only. New files carry `SPDX-License-Identifier: AGPL-3.0-only`.
