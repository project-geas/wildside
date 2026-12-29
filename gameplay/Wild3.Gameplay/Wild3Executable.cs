// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// The retail executable of Wild Arms 3, as the installed disc holds it: the ELF program the console loads at
/// <see cref="LoadAddress"/>. The game's own data lives inside it and is addressed by the address it is loaded at.
/// <para>
/// The executable owns the two things the front end reads from it: the table of the game's own words
/// (<see cref="Words"/>) and the definition of the startup logo (<see cref="BootLogo"/>).
/// </para>
/// </summary>
/// <summary>
/// A Drifter's statistics at one level, in the executable's order (0x4DBCC0): maximum HP, then the seven a new game
/// (0x12F8E8) stores at 406, 396, 398, 400, 408, 402 and 404, which the status window (0x187840 with 0x18D540) shows as
/// ATT (406, with the ARM's power), DEF, MAG, MGR, AIM (408, with the ARM's aim), EVA and RFX.
/// </summary>
public readonly record struct Wild3DrifterStats(int MaxHp, int Attack, int Defense, int Magic, int MagicDefense, int Aim, int Evasion, int Reflex);

/// <summary>
/// One 60-byte battle action record from the executable's table at <c>0x00468950</c> (1,024 entries, ending at the
/// bitmap font at <c>0x00477950</c>; pointer at <c>0x5B99F0</c>, set by <c>0x16CC30</c>).
/// </summary>
/// <summary>
/// Retail battle combat mode packed in the top 3 bits of formation byte <c>+9</c> (<c>(b[9] >> 5) &amp; 7</c>,
/// <c>SCUS_972.03 0x001656A0</c>): forces Sandcraft (<c>1</c>), Lombardia (<c>2</c>), or Horseback (<c>3</c>)
/// combat regardless of field transport (e.g. scripted bosses <c>F#63</c>, <c>F#82/83</c>, <c>F#99/103</c>, <c>F#154..157</c>).
/// </summary>
public enum Wild3FormationCombatMode
{
    Foot = 0,
    Sandcraft = 1,
    Lombardia = 2,
    Horseback = 3,
}

public readonly record struct Wild3ActionRecord(
    ushort ElementBits,
    ushort FpMin,
    ushort FpMax,
    ushort Power,
    byte Flags0,
    byte Flags1,
    ushort Kind,
    ushort NameId,
    ushort SpecialFormula,
    ushort ActionSubKind = 0,
    ushort BuffBits = 0,
    ushort DebuffBits = 0,
    ushort StatusBits = 0,
    ushort SpecialStatusBits = 0,
    ushort TargetScope = 1,
    short SfxBankId = -1,
    short DescriptionIndex = 0,
    ushort ZoneId = 0,
    bool UsesDramaticOverlay = false)
{
    /// <summary>Retail <c>BTL/BTLODT.BIN</c> effect archive index (<c>NameId - 40</c>, <c>SCUS_972.03 0x001772AC</c>), or <c>-1</c> if none.</summary>
    public int BattleEffectOdtIndex => NameId >= 40 && NameId - 40 < Wild3BattleArenaArchive.BattleObjectSectorCount ? NameId - 40 : -1;
    /// <summary>True when this action uses magic damage (<c>+0x0A == 1</c>, or <c>Kind == 1</c> with <c>ActionSubKind</c> 0 or 6 such as <c>#515 Arcana Disaster</c>).</summary>
    public bool IsMagicAttack => ActionSubKind == 1 || (ActionSubKind is 0 or 6 && Kind == 1);
    /// <summary>True when retail action byte <c>+0x0A</c> bit 2 (<c>0x04</c>) marks the action as bypassing Reflect (<c>SCUS_972.03 0x0014D92C..0x0014D938</c>, e.g. support Arcana, <c>#43 Eraser</c>, <c>#515 Arcana Disaster</c>).</summary>
    public bool BypassesReflect => (ActionSubKind & 0x04) != 0;
    /// <summary>True when retail Reflect (<c>+0x26F8</c>) can bounce this action (<c>SCUS_972.03 0x0014D8AC..0x0014D938</c>: <c>Kind == 1</c> Arcana without <c>+0x0A &amp; 0x04</c>).</summary>
    public bool IsReflectable => Kind == 1 && !BypassesReflect;

    /// <summary>True when <see cref="TargetScope"/> (<c>+0x1E</c>) targets an entire side (3, 4, 5, 7, or 0xF).</summary>
    public bool TargetsAll => TargetScope is 3 or 4 or 5 or 7 or 0xF;

    /// <summary>True when <see cref="TargetScope"/> (<c>+0x1E</c>) targets the caster or the caster's allies (0, 2, 4, 6, 7).</summary>
    public bool TargetsSelfOrAllies => TargetScope is 0 or 2 or 4 or 6 or 7;

    /// <summary>True when <see cref="TargetScope"/> (<c>+0x1E</c>) targets a single ally (<c>0</c>).</summary>
    public bool TargetsSingleAlly => TargetScope == 0;

    /// <summary>True when <see cref="TargetScope"/> (<c>+0x1E</c>) targets all allies (<c>2</c> or <c>6</c> or <c>7</c>).</summary>
    public bool TargetsAllAllies => TargetScope is 2 or 6 or 7;

    /// <summary>True when retail <c>Flags0</c> bit 1 (<c>0x02</c>) or <c>ActionSubKind == 5</c> marks an HP healing action.</summary>
    public bool IsHeal => (Flags0 & 0x02) != 0 || ActionSubKind == 5;
    /// <summary>True when retail <c>Flags0</c> bit 2 (<c>0x04</c>) cancels the target's queued turn when attacker RFX &gt;= target RFX (<c>SCUS_972.03 0x0020FB24 -> 0x001FE840</c>, #204/#372/#378/#408).</summary>
    public bool CancelsTargetTurn => (Flags0 & 0x04) != 0;
    public bool DrainsFp => CancelsTargetTurn;
    /// <summary>True when retail <c>Flags0</c> bit 3 (<c>0x08</c>) executes single-enemy kamikaze self-destruct dealing actor.Hp (<c>SCUS_972.03 0x0021216C</c>, #443).</summary>
    public bool IsSelfDestruct => (Flags0 & 0x08) != 0;
    public bool DrainsExp => IsSelfDestruct;
    /// <summary>True when retail <c>Flags0</c> bit 4 (<c>0x10</c>) causes the acting enemy to escape from battle.</summary>
    public bool EscapesBattle => (Flags0 & 0x10) != 0;
    /// <summary>True when retail <c>Flags0</c> bit 7 (<c>0x80</c>) drains dealt HP back to the caster.</summary>
    public bool DrainsHp => (Flags0 & 0x80) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 0 (<c>0x01</c>) marks a Gravity / fractional-HP formula action.</summary>
    public bool IsGravityOrFractional => (Flags1 & 0x01) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 2 (<c>0x04</c>) steals a held consumable item from the party.</summary>
    public bool StealsItem => (Flags1 & 0x04) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 3 (<c>0x08</c>) steals Gella from the party.</summary>
    public bool StealsGella => (Flags1 & 0x08) != 0;
    /// <summary>True when retail <c>Flags0</c> bit 5 (<c>0x20</c>) marks an enemy guard/cover stance (e.g. #337 Scale Guard).</summary>
    public bool IsEnemyGuardStance => (Flags0 & 0x20) != 0;
    /// <summary>True when retail <c>Flags0</c> bit 6 (<c>0x40</c>) marks a non-damaging telegraph, idle, or mode-shift action (32 actions).</summary>
    public bool IsMessageOnly => (Flags0 & 0x40) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 1 (<c>0x02</c>) marks a multi-enemy combination attack (#248/#610/#720).</summary>
    public bool IsMultiEnemyCombo => (Flags1 & 0x02) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 4 (<c>0x10</c>) executes same-species group kamikaze self-destruct (<c>SCUS_972.03 0x002121E4..0x00212424</c>, #444/#662).</summary>
    public bool IsGroupSelfDestruct => (Flags1 & 0x10) != 0;
    public bool IsEnrageOrPartyDrain => IsGroupSelfDestruct;
    /// <summary>True when retail <c>Flags1</c> bit 5 (<c>0x20</c>) activates a battle-wide elemental or stat field zone.</summary>
    public bool IsBattleFieldZone => (Flags1 & 0x20) != 0;
    /// <summary>True when retail <c>Flags1</c> bit 6 (<c>0x40</c>) shifts enemy elemental weakness or combat mode.</summary>
    public bool ShiftsWeaknessOrMode => (Flags1 & 0x40) != 0;

    /// <summary>
    /// Decodes the exact retail status ailment infliction mask from <see cref="StatusBits"/> (<c>+0x14</c> odd bits)
    /// and <see cref="SpecialStatusBits"/> (<c>+0x16</c> bits 1/3) in <c>SCUS_972.03 0x00468950</c>.
    /// </summary>
    public Wild3Status InflictStatusMask
    {
        get
        {
            Wild3Status s = Wild3Status.None;
            if ((StatusBits & 0x0002) != 0) s |= Wild3Status.Amnesia;
            if ((StatusBits & 0x0008) != 0) s |= Wild3Status.Disease;
            if ((StatusBits & 0x0020) != 0) s |= Wild3Status.Poison;
            if ((StatusBits & 0x0080) != 0) s |= Wild3Status.Sleep;
            if ((StatusBits & 0x0200) != 0) s |= Wild3Status.Misery;
            if ((StatusBits & 0x0800) != 0) s |= Wild3Status.Paralysis;
            if ((StatusBits & 0x2000) != 0) s |= Wild3Status.Glass;
            if ((StatusBits & 0x8000) != 0) s |= Wild3Status.Confusion;
            if ((SpecialStatusBits & 0x0002) != 0) s |= Wild3Status.Fallen;
            if ((SpecialStatusBits & 0x0008) != 0) s |= Wild3Status.Bronze;
            return s;
        }
    }

    /// <summary>
    /// Decodes the exact retail status ailment cure mask from <see cref="StatusBits"/> (<c>+0x14</c> even bits)
    /// and <see cref="SpecialStatusBits"/> (<c>+0x16</c> bits 0/2) in <c>SCUS_972.03 0x00468950</c>
    /// (e.g. <c>#46 Clearance</c>, <c>#155..#165</c> remedies, <c>#240 Bright Blast</c> curing Paralysis <c>0x0400</c>).
    /// </summary>
    public Wild3Status CureStatusMask
    {
        get
        {
            Wild3Status s = Wild3Status.None;
            if ((StatusBits & 0x0001) != 0) s |= Wild3Status.Amnesia;
            if ((StatusBits & 0x0004) != 0) s |= Wild3Status.Disease;
            if ((StatusBits & 0x0010) != 0) s |= Wild3Status.Poison;
            if ((StatusBits & 0x0040) != 0) s |= Wild3Status.Sleep;
            if ((StatusBits & 0x0100) != 0) s |= Wild3Status.Misery;
            if ((StatusBits & 0x0400) != 0) s |= Wild3Status.Paralysis;
            if ((StatusBits & 0x1000) != 0) s |= Wild3Status.Glass;
            if ((StatusBits & 0x4000) != 0) s |= Wild3Status.Confusion;
            if ((SpecialStatusBits & 0x0001) != 0) s |= Wild3Status.Fallen;
            if ((SpecialStatusBits & 0x0004) != 0) s |= Wild3Status.Bronze;
            return s;
        }
    }
}

/// <summary>
/// One 20-byte ARM tune-up level entry from the executable's table at <c>0x004DD690</c> (4 Drifters x 16 levels,
/// read by <c>0x291D70..0x293770</c>): SHT (+0), HIT (+4), BLT (+8), WGT (+12, Gatling FP reduction 0..15), and
/// CRT (+16, displayed as tenths via <c>%d.%d</c>) stat values and base Gella upgrade costs (multiplied by 10 at
/// <c>0x291DE0..0x29209C</c> and passed through <see cref="Wild3Executable.EffectiveBuyPrice"/>).
/// </summary>
public readonly record struct Wild3ArmTuneUpEntry(
    ushort Shot,
    ushort ShotCost,
    ushort Hit,
    ushort HitCost,
    ushort Bullets,
    ushort BulletsCost,
    ushort Weight,
    ushort WeightCost,
    ushort Critical,
    ushort CriticalCost);

/// <summary>
/// One 8-byte Guardian Medium percentage stat modifier entry from <c>0x004DD5C0</c> (read by <c>0x18D540</c> &amp; <c>0x18DE14</c>):
/// signed percentages added to <c>100</c> across the 3 equipped Mediums for ATT, DEF, MAG, MGR, RFX, AIM, EVA,
/// and Max HP (<c>ExtraPct</c>, read at <c>0x18DE14</c>). Entries 0..11 are the 12 Mediums; entries 13..24 are the upgraded tier (<c>0x18D634</c>).
/// </summary>
public readonly record struct Wild3MediumStatPercent(
    sbyte AtpPct,
    sbyte DfpPct,
    sbyte MagPct,
    sbyte MgrPct,
    sbyte RfxPct,
    sbyte AimPct,
    sbyte EvaPct,
    sbyte ExtraPct);

/// <summary>
/// One 16-byte item record from the executable's table at <c>0x002E7A88</c> (256 entries, read by shop setup
/// <c>0x2986FC..0x298734</c>): <c>+0x04</c> is the signed 32-bit Gella price (adjusted by <c>0x18CF00</c>, which
/// caps at 9,999,999 and halves when item <c>0x9A</c> is held).
/// </summary>
/// <summary>Retail item sort category decoded from <c>SCUS_972.03 0x002E7A88</c> <see cref="Wild3ItemRecord.Flags0"/> (<c>0x14</c>=Consumables, <c>0x21</c>=Gear, <c>0x0A</c>=Event Items).</summary>
public enum Wild3ItemCategory : byte
{
    Consumables = 0,
    Gear = 1,
    EventItems = 2,
}

public readonly record struct Wild3ItemRecord(
    byte Flags0,
    byte Flags1,
    ushort EffectId,
    int Price,
    uint Raw2,
    uint Raw3)
{
    /// <summary>Retail Camp Item Sort category (<c>SCUS_972.03 0x002E358B..0x002E359C</c>) decoded from <see cref="Flags0"/>.</summary>
    public Wild3ItemCategory Category => Flags0 switch
    {
        0x21 => Wild3ItemCategory.Gear,
        0x0A => Wild3ItemCategory.EventItems,
        _ => Wild3ItemCategory.Consumables,
    };

    /// <summary>Retail intra-category Auto-Sort key (<c>SCUS_972.03 0x002E7A88 + id*16 + 14</c>, compared at <c>0x00220EC4/0x00220FF4/0x00221124</c>).</summary>
    public byte SortOrder => (byte)((Raw3 >> 16) & 0xFF);

    /// <summary>
    /// Retail Camp Auto-Sort primary category bucket.
    /// <para>
    /// The three retail camp sorts read the item's own first byte and take a different two-bit field
    /// out of it for each mode: <c>0x00220E30</c> (prioritize consumables) masks it with <c>3</c>
    /// (<c>lbu s0,0(s0); andi s0,s0,0x3</c> at <c>0x00220ED4</c>), <c>0x00220F60</c> (prioritize gear)
    /// shifts it right by two first (<c>sra s0,s0,0x2</c> at <c>0x00221004</c>) and <c>0x00221090</c>
    /// (prioritize key items) shifts it right by four (<c>sra s0,s0,0x4</c> at <c>0x00221134</c>).
    /// The three sorts are otherwise the same routine.
    /// </para>
    /// </summary>
    public int RetailSortPriorityBucket(Wild3ItemCategory mode) => mode switch
    {
        Wild3ItemCategory.Gear => (Flags0 >> 2) & 0x03,
        Wild3ItemCategory.EventItems => (Flags0 >> 4) & 0x03,
        _ => Flags0 & 0x03,
    };

    /// <summary>Retail <c>Flags1 &amp; 0x01</c>: usable on the field or from Camp.</summary>
    public bool IsFieldUsable => (Flags1 & 0x01) != 0;
    /// <summary>Retail <c>Flags1 &amp; 0x02</c>: consumed when used in battle.</summary>
    public bool IsBattleConsumable => (Flags1 & 0x02) != 0;
    /// <summary>Retail <c>Flags1 &amp; 0x04</c>: Gear attachable to a Guardian Medium.</summary>
    public bool IsMediumGear => (Flags1 & 0x04) != 0;
    /// <summary>Retail <c>Flags1 &amp; 0x08</c>: usable via Virginia's <c>Mystic</c> Force Ability (all 50 Mystic items).</summary>
    public bool IsMysticUsable => (Flags1 & 0x08) != 0;
    /// <summary>Retail <c>(Flags1 &amp; 0x08) != 0 &amp;&amp; (Flags1 &amp; 0x02) == 0</c>: reusable in battle via Mystic without consumption (22 Gears/Key Items).</summary>
    public bool IsMysticReusable => (Flags1 & 0x08) != 0 && (Flags1 & 0x02) == 0;
    /// <summary>Retail <c>Flags1 &amp; 0x40</c>: special/key/rare item pickup fanfare (<c>SCUS_972.03 0x001B7D50..0x001B7DAC</c>, plays <c>0x800C</c> instead of <c>0x800B</c>).</summary>
    public bool IsSpecialFanfareItem => (Flags1 & 0x40) != 0;
    /// <summary>Retail <c>0x00468950</c> battle action ID (<c>EffectId + 74</c>), or <c>-1</c> when <c>EffectId == 0xFFFF</c>.</summary>
    public int BattleActionId => EffectId != 0xFFFF ? EffectId + 74 : -1;
}

/// <summary>
/// One 4-byte Personal Skill record from <c>0x004DDBF0</c> (60 entries, read by <c>0x18ED30..0x18EDD4</c>):
/// PS point cost, maximum rank (<c>+1</c>), associated Gear item ID (<c>+2</c>), and category (<c>+3</c>).
/// </summary>
public readonly record struct Wild3PersonalSkillRecord(
    byte PsCost,
    byte MaxRank,
    byte GearItemId,
    byte Category);

/// <summary>Retail Sandcraft part category (<c>partId &gt;&gt; 3</c> at <c>SCUS_972.03 0x00294624</c>).</summary>
public enum Wild3SandcraftCategory
{
    MainCannon = 0,
    Harpoon = 1,
    ArmorFrame = 2,
    Engine = 3,
    ElementalShell = 4,
}

/// <summary>
/// One 20-byte Sandcraft customization part record from <c>0x002E8A88</c> (40 entries: 8 Main Cannons, 8 Harpoons,
/// 8 Armor Frames, 8 Engines, 8 Elemental Shells), paired with names at <c>0x002D7D74</c> and descriptions at
/// <c>0x002D8020</c>. Read by <c>0x00294600</c> (weight/engine), <c>0x002947B0</c> (Dragon Fossil shop), and
/// <c>0x0018DB30</c> (battle stat bonuses).
/// </summary>
/// <summary>
/// One 8-byte Lombardia combat stat row from <c>SCUS_972.03 0x002E8DA8</c> (20 entries indexed by
/// <c>EffectiveMigrantLevel - 1</c>, read by <c>0x0018DD08..0x0018DD4C</c>):
/// <c>+2</c> replaces <c>DEF</c>, <c>+4</c> replaces <c>MGR</c>, and <c>+6</c> replaces <c>RFX</c> in Lombardia aerial battles.
/// </summary>
public readonly record struct Wild3LombardiaMigrantStatRow(
    int MigrantLevel,
    ushort Aux,
    ushort Dfp,
    ushort Mgr,
    ushort Rfx);

public readonly record struct Wild3SandcraftPartRecord(
    int Id,
    Wild3SandcraftCategory Category,
    string Name,
    string Description,
    short DragonFossilCost,
    short Sht,
    short Hit,
    short Blt,
    short Crt,
    short Weight,
    short Defense,
    short MagicDefense,
    short EngineOutput);

/// <summary>
/// One surface row of retail Slot 0 <c>SYS/SYS.BIN</c> <c>SShd</c> footstep SFX IDs from <c>SCUS_972.03 0x002F2520</c>
/// (8 surfaces indexed by <c>STG/STGMAP.BIN</c> block 1 <c>hw[30]</c> at <c>0x00138BF0</c>).
/// </summary>
public readonly record struct Wild3SurfaceFootstepSfx(int WalkSfxA, int WalkSfxB, int RunSfxA, int RunSfxB);

/// <summary>Retail Filgaia World Map directory category (<c>SCUS_972.03 0x002F0860</c>, separated by <c>-1</c> markers).</summary>
public enum Wild3WorldMapCategory
{
    TownOrStation = 0,
    DungeonOrRuin = 1,
    MillenniumPuzzle = 2,
    TelepathTower = 3,
}

/// <summary>
/// One 8-byte Filgaia World Map location entry decoded from <c>SCUS_972.03 0x002F0860</c> (88 entries across
/// 4 categories: 18 Towns/Stations, 34 Dungeons/Ruins, 20 Millennium Puzzles, 16 Telepath Towers).
/// </summary>
public readonly record struct Wild3WorldMapEntry(
    Wild3WorldMapCategory Category,
    short DiscoveryFlag,
    short ClearedFlag,
    short MapPinId,
    short LocationNameIndex,
    string Name);

/// <summary>
/// One station in the 6-station Filgaia Train Network (<c>0x002F2130</c> 6x6 Gella fare matrix, <c>0x002F21C0</c>
/// unlock flag IDs, <c>0x002F21E0</c> world-map (X, Z) coordinates, and <c>0x002D7158[53..58]</c> station names).
/// </summary>
public readonly record struct Wild3TrainStationRecord(
    int Id,
    string Name,
    int UnlockFlag,
    int WorldX,
    int WorldZ,
    IReadOnlyList<int> Fares);

/// <summary>
/// One fast-travel destination in the retail <c>#28 Teleport Orb</c> (<c>SCUS_972.03 0x002EF6D0</c>, 18 entries,
/// plus dynamic <c>-1</c> Lombardia / <c>-2</c> Sandcraft at <c>0x00224CE0..0x00224D94</c>) or <c>#106 Warp Star</c>
/// (<c>SCUS_972.03 0x002EF720</c>, 6 stations) menu, paired with its <c>0x002F0860</c> discovered flag.
/// </summary>
public readonly record struct Wild3TeleportOrbDestination(
    short LocationId,
    short NameIndex,
    short DiscoveredFlag,
    string Name);

/// <summary>
/// Retail PS2 GS battle-map <c>FOGCOL</c> preset decoded directly from <c>SCUS_972.03 0x00170E70</c> and its
/// 72-entry jump table at <c>0x004D9F70</c> (<c>0x004E7AD0..0x004E7AE8</c>: enable, divisor, R, G, B).
/// </summary>
public readonly record struct Wild3BattleMapFog(
    bool Enabled,
    byte R,
    byte G,
    byte B,
    int Divisor)
{
    public static readonly Wild3BattleMapFog Disabled = new(false, 0, 0, 0, 0);
}

public sealed class Wild3Executable
{
    /// <summary>The file the executable is read from, relative to the installation root.</summary>
    public const string File = "SCUS_972.03";

    /// <summary>The address the executable is loaded at.</summary>
    public const uint LoadAddress = 0x00100000;

    /// <summary>The file offset the loaded segment starts at.</summary>
    public const int SegmentOffset = 0x2100;

    /// <summary>The size of the loaded segment.</summary>
    public const int SegmentSize = 0x003DFB00;

    /// <summary>The address of the table of the game's own words.</summary>
    public const uint WordTableAddress = 0x002E408C;

    /// <summary>How many words the table holds.</summary>
    public const int WordCount = 160;

    /// <summary>The address of the table that names the map file's slices.</summary>
    public const uint MapSliceTableAddress = 0x002D2F24;

    /// <summary>How many slices the map file is cut into.</summary>
    public const int MapSliceCount = 962;

    /// <summary>The size of a sector, the unit the map's slice table counts in.</summary>
    public const int SectorBytes = 2048;

    /// <summary>
    /// The address of the table that names each stage's own region in the stage region file. The table is indexed by
    /// the stage's kind, which is the second word of the stage's own module.
    /// </summary>
    public const uint StageRegionTableAddress = 0x002D3FF4;

    /// <summary>How many stage regions the table names.</summary>
    public const int StageRegionCount = 257;

    /// <summary>
    /// The address of the table that names where each stage's own image begins in the event data file. The table is
    /// indexed by the stage module's own index in the stage program file, and each word is a sector — 2048 bytes — of
    /// the event data file.
    /// </summary>
    public const uint StageImageTableAddress = 0x002D3E2C;

    /// <summary>How many stage images the table names.</summary>
    public const int StageImageCount = 78;

    /// <summary>
    /// The address of the retail game's halfword that holds the stage module it is running. The map's slice loader
    /// reads the slice from the halfword beside it.
    /// </summary>
    public const uint CurrentStageModuleAddress = 0x00664894;

    /// <summary>The address of the retail game's halfword that holds the map slice it is running.</summary>
    public const uint CurrentStageSliceAddress = 0x00664896;

    /// <summary>The address of the retail game's halfword that holds the stage module it is changing to.</summary>
    public const uint PendingStageModuleAddress = 0x00664898;

    /// <summary>The address of the retail game's halfword that holds the map slice it is changing to.</summary>
    public const uint PendingStageSliceAddress = 0x0066489A;

    /// <summary>The address of the retail game's halfword that holds the stage module it is asked for.</summary>
    public const uint RequestedStageModuleAddress = 0x006648C4;

    /// <summary>The address of the retail game's halfword that holds the map slice it is asked for.</summary>
    public const uint RequestedStageSliceAddress = 0x006648C6;

    /// <summary>
    /// The address in the retail's own code of the store that says which stage a new game begins in.
    /// <para>
    /// The retail's own "start a new game" screen states the stage there, and so does the retail's own title menu
    /// when the player chooses a new game from it. Both say the same thing: the stage module 18, <c>d50.bin</c>, in
    /// the map's slice 905.
    /// </para>
    /// </summary>
    public const uint NewGameStageModuleAddress = 0x0028E51C;

    /// <summary>
    /// The address in the retail's own code of the store that says which stage the retail's own title menu begins a
    /// new game in. It says the same thing as <see cref="NewGameStageModuleAddress"/>.
    /// </summary>
    public const uint TitleMenuNewGameStageModuleAddress = 0x002A757C;

    private readonly byte[] _bytes;

    /// <summary>The game's own words, in the order the table holds them.</summary>
    public GameStrings Words { get; }

    /// <summary>The startup logo's definition.</summary>
    public BootLogo BootLogo { get; }

    /// <summary>
    /// Where the map file's slices begin, in the order the executable names them. Each word of the table is a sector
    /// number, so the slice begins that many sectors into the map file.
    /// </summary>
    public IReadOnlyList<uint> MapSlices { get; }

    /// <summary>
    /// The interface's icons: 24 by 20 pixels each, eight bits a pixel, kept one after another from 0x30B690 (the draw
    /// at 0x1268xx passes 24, 20 and 0x30B690 + 480 times the icon to the upload at 0x11ddd0, which sends them as
    /// PSMT8). They are coloured by SYS.BIN's palette <see cref="Wild3SysArchive.IconPalette"/>. The first row holds
    /// the action window's blue diamond (0), the System window's row icons (Controller 5, Sound 6, Compass 7, Battle
    /// Speed 8, Battle Command 9, Cursor 10, Screen 11, Screen Saver 12, Load 13) and its grey and green choice boxes
    /// (14, 15); the item icons follow.
    /// </summary>
    public const uint IconSheetAddress = 0x0030B690;
    public const int IconWidth = 24, IconHeight = 20, IconCount = 328;

    private readonly byte[] _icons;

    /// <summary>
    /// The battle's command icons: 32 by 32, eight bits a pixel, from 0x301690, 1024 bytes each (the draw at 0x12257c
    /// adds the icon times 0x400), forty of them up to the small icons; coloured by SYS.BIN's palette
    /// <see cref="Wild3SysArchive.CommandIconPalette"/>. The longplay's first cross (899 s) shows 14 (the burst, Fight)
    /// in the middle with 12, 13 (the horn), 15 (the controller) and 16 around it; Fight's own cross has 19 (the gun) in
    /// the middle with 17, 18, 20 and 21.
    /// </summary>
    public const uint CommandIconAddress = 0x00301690;
    public const int CommandIconSize = 32, CommandIconCount = 40;

    /// <summary>
    /// The camp menu's page tab icons: 32 by 32, eight bits a pixel, from <c>0x0030B690</c>,
    /// 1024 bytes each.  The draw at <c>0x00228188</c> reads them at <c>0x0030B690 + 15360</c>
    /// (the first tab) and the camp <c>Item</c> tab's own icon at <c>0x00226698</c> reads
    /// <c>0x0030B690 + 17408</c>.
    /// </summary>
    public const uint CampTabIconAddress = 0x0030B690;
    public const int CampTabIconSize = 32, CampTabIconCount = 40;

    /// <summary>Retail battle command cross layout table (<c>SCUS_972.03 0x002E9C90</c>): 10 entries of 16 bytes (0..4 Encounter Cross, 5..9 Fight Cross).</summary>
    public const uint FootCommandCrossAddress = 0x002E9C90;
    /// <summary>Retail Lombardia battle command cross table (<c>SCUS_972.03 0x002F0770</c>, referenced at <c>0x0025C148</c>): 10 entries of 16 bytes (0..4 Encounter Cross, 5..9 Missile Might/Force/Attack Arm/Dragon ARM/Guard).</summary>
    public const uint VehicleCommandCrossAddress = 0x002F0770;
    /// <summary>Retail Sandcraft Level 1 battle command cross table (<c>SCUS_972.03 0x002F0680</c>, referenced at <c>0x00259A4C</c>): 5 entries of 16 bytes (Formation/Force/Wait/Armament/Guard).</summary>
    public const uint SandcraftCommandCrossAddress = 0x002F0680;
    /// <summary>Retail Gatling follow-up command cross table (<c>SCUS_972.03 0x002EF610</c>, referenced at <c>0x00223C1C</c>): 5 entries of 16 bytes (Left=23 End Gatling selection).</summary>
    public const uint GatlingEndCommandCrossAddress = 0x002EF610;
    /// <summary>Retail Accelerator command cross table (<c>SCUS_972.03 0x002EF660</c>, referenced at <c>0x00223C94</c>): 5 entries of 16 bytes (Force &amp; Guard disabled).</summary>
    public const uint AcceleratorCommandCrossAddress = 0x002EF660;
    public const int CommandCrossCellCount = 10, SingleLevelCrossCellCount = 5, CommandCrossCellBytes = 16;

    /// <summary>Retail command cross help pointer table (<c>SCUS_972.03 0x002E231C</c>): 0..4 Encounter Cross, 5..9 Fight Cross, 10..16 Camp Cross.</summary>
    public const uint CommandCrossHelpAddress = 0x002E231C;
    public const int CommandCrossHelpCount = 17;

    /// <summary>Retail battle command notice pointer table (<c>SCUS_972.03 0x002E321C</c>): 13 status/denial lines (e.g. No mediums invoked., Arcana is sealed!, You need to reload!).</summary>
    public const uint BattleCommandNoticeAddress = 0x002E321C;
    public const int BattleCommandNoticeCount = 13;

    /// <summary>Retail battle treasure-chest trap notice pointer table (<c>SCUS_972.03 0x002DE80C..0x002DE830</c>): 10 entries (triggered, disarmed, 6 trap names Booby..Energy drain, exploded, trap is set).</summary>
    public const uint BattleChestNoticeAddress = 0x002DE80C;
    public const int BattleChestNoticeCount = 10;

    /// <summary>Retail battle treasure-chest prompt pointer table (<c>SCUS_972.03 0x002E35BC..0x002E35C4</c>): 3 entries ("You find a treasure chest.", "Open", "Leave").</summary>
    public const uint BattleChestPromptAddress = 0x002E35BC;
    public const int BattleChestPromptCount = 3;

    /// <summary>Retail battle treasure-chest trap preview lookup table (<c>SCUS_972.03 0x002EFEB0</c>, read at <c>0x00232300..0x0023238C</c>): 12 signed halfwords mapping trap IDs <c>0..11</c> to trap-name message indices (<c>62..67</c> = Booby..Energy drain, with exploding trap 11 previewing as Booby).</summary>
    public const uint BattleChestTrapPreviewAddress = 0x002EFEB0;
    public const int BattleChestTrapPreviewCount = 12;

    /// <summary>Retail Auto Battle label pointer table (<c>SCUS_972.03 0x002E3594..0x002E35AC</c>): 7 entries (Auto Battle, Auto Battle ON/OFF, Manual, All-out Attack, Balanced Attack, Delete).</summary>
    public const uint AutoBattleLabelAddress = 0x002E3594;
    public const int AutoBattleLabelCount = 7;

    /// <summary>Retail Auto Battle help pointer table (<c>SCUS_972.03 0x002E2404..0x002E2414</c>): 5 entries matching ON/OFF/Manual/All-out/Balanced.</summary>
    public const uint AutoBattleHelpAddress = 0x002E2404;
    public const int AutoBattleHelpCount = 5;

    /// <summary>Retail Personal Skill Auto-Allocation category labels (<c>SCUS_972.03 0x002E3610..0x002E3620</c>): Average, Attack, Defense, Elemental, Status.</summary>
    public const uint PersonalSkillAutoLabelAddress = 0x002E3610;
    public const int PersonalSkillAutoLabelCount = 5;

    /// <summary>Retail Arcana 8-Element picker labels for Weaken (#57) &amp; Attachment (#66) (<c>SCUS_972.03 0x002E3538..0x002E3554</c>): Fire..Dark element.</summary>
    public const uint ArcanaElementLabelAddress = 0x002E3538;
    public const int ArcanaElementLabelCount = 8;

    /// <summary>Retail Sandcraft 8 Elemental Shell labels (<c>SCUS_972.03 0x002E35E4..0x002E3600</c>): Fire..Dark elemental shell.</summary>
    public const uint SandcraftElementalShellLabelAddress = 0x002E35E4;
    public const int SandcraftElementalShellLabelCount = 8;

    /// <summary>Retail Character Status sub-tab labels (<c>SCUS_972.03 0x002E3504..0x002E3510</c>): Parameter, Personal Skill, Arcana, ARM Specs.</summary>
    public const uint StatusSubTabLabelAddress = 0x002E3504;
    public const int StatusSubTabLabelCount = 4;

    /// <summary>Retail Battle Round Confirmation labels (<c>SCUS_972.03 0x002E35DC..0x002E35E0</c>): Confirm, Redo.</summary>
    public const uint RoundConfirmLabelAddress = 0x002E35DC;
    public const int RoundConfirmLabelCount = 2;

    /// <summary>Retail Field/Battle/Force/Vehicle/System/EX-File help pointer table (<c>SCUS_972.03 0x002E239C</c>): 57 entries.</summary>
    public const uint MenuHelpAddress = 0x002E239C;
    public const int MenuHelpCount = 57;

    /// <summary>Retail 4-Drifter Prologue title pointer table (<c>SCUS_972.03 0x002E4E24</c>): Girl in First Class, Boy Who Broke In, A Drifter Guardsman, A Suspicious Intruder.</summary>
    public const uint PrologueTitleAddress = 0x002E4E24;
    public const int PrologueTitleCount = 4;

    /// <summary>Retail Filgaia World Map location category labels (<c>SCUS_972.03 0x002E367C..0x002E3688</c>): Town, Dungeon, Millennium Puzzle, Telepath Tower.</summary>
    public const uint WorldMapCategoryLabelAddress = 0x002E367C;

    /// <summary>
    /// The retail Filgaia World Map's **region** names, a pointer table of 88 entries from
    /// <c>0x002D7158</c>: the landmarks first (Filgaia, Little Rock, Baskar Colony, Boot Hill,
    /// Humphrey's Peak, Claiborne, Ballack Rise, Jolly Roger, Laxisland, Little Twister, Gunner's
    /// Heaven, Station, The Secret Garden, Greenlodge, Gob's Hideout, Den of Miasma, Fallen
    /// Sanctuary, Doomed to Obscurity, Prologue, Ruins of Memory, Serpent's Coils, Ka Dingel, The
    /// Unclean Mark, Lunatic Garden, Sand Canal, Glimmering Emblem, Leyline Observatory, Gemstone
    /// Cave, Fortune Gear, Faraway Lands, Survey Point #17, Infinitum, Nidhogg Pass, Yggdrasil, Iron
    /// Dragon's Nest, The World's Footprint, Ruins of Dreams, Fila del Fia, Caging Tower,
    /// Dissection Facility, Dim Root Path, Cradle of the Metal God, Deus Ex Machina, Sacrificial
    /// Altar, Demondor Pillar, Demondor Pillar-Rear, Mimir's Well, Nightmare Castle, Dragon's Lair,
    /// Ark of Destiny, Decaying Labyrinth, Millennium Puzzle, The Abyss) and then the regions
    /// (Midland Station, Westwood, East Highlands, Dune Canyon, Southfarm, Sunset Peak, Lombardia,
    /// Sandcraft, Telepath Tower, EX File, End of Chapter 1..3, Millennium Puzzle #1..).
    /// </summary>
    public const uint WorldMapRegionNameAddress = 0x002D7158;
    public const int WorldMapRegionNameCount = 88;
    public const int WorldMapCategoryLabelCount = 4;

    /// <summary>Retail Sandcraft battle action description table (<c>SCUS_972.03 0x002D7978</c>): 12 entries matching actions <c>94..105</c>.</summary>
    public const uint SandcraftActionDescriptionAddress = 0x002D7978;
    public const int SandcraftActionDescriptionCount = 12;

    /// <summary>Retail Lombardia Dragon ARM / Force description table (<c>SCUS_972.03 0x002D7C30</c>): 6 entries matching actions <c>112..117</c>.</summary>
    public const uint LombardiaActionDescriptionAddress = 0x002D7C30;
    public const int LombardiaActionDescriptionCount = 6;

    /// <summary>Retail battle combat messages (<c>SCUS_972.03 0x002DE7A8</c>): 62 entries (Preemptive strike!, Ambushed!, Inertia cancelled., And time resumes..., Finest Arts, Steal, Escape, Copy).</summary>
    public const uint BattleCombatMessageAddress = 0x002DE7A8;
    public const int BattleCombatMessageCount = 62;

    /// <summary>Retail EX File screen labels (<c>SCUS_972.03 0x002E4258</c>): EX File, Gella, Migrant Level, Number of saves/continues/game overs, Opening/Exit movie, New Game EX.</summary>
    public const uint ExFileLabelAddress = 0x002E4258;
    public const int ExFileLabelCount = 10;

    /// <summary>Retail Rolling Stone Music Box playback mode labels (<c>SCUS_972.03 0x002E4168..0x002E4170</c>): Single Tune, Continuous, Random.</summary>
    public const uint MusicBoxPlayModeLabelAddress = 0x002E4168;
    public const int MusicBoxPlayModeLabelCount = 3;

    /// <summary>Retail System Window setting labels &amp; choices (<c>SCUS_972.03 0x002E36BC</c>): 9 triples (Controller..Loading, 27 entries).</summary>
    public const uint SystemSettingLabelAddress = 0x002E36BC;
    public const int SystemSettingLabelCount = 27;

    /// <summary>Retail Battle stat/buff/Arcana effect messages (<c>SCUS_972.03 0x002DE720</c>): 30 entries (ATT..LCK, Curse, Revitalized, Status Lock, Permanence, Distortion, Eraser).</summary>
    public const uint BattleStatEffectMessageAddress = 0x002DE720;
    public const int BattleStatEffectMessageCount = 30;

    /// <summary>Retail Battle damage-doubler &amp; barrier messages (<c>SCUS_972.03 0x002DE8AC</c>): 4 entries (doubled ATT/MAG, ATT/MAG barrier).</summary>
    public const uint BattleBarrierMessageAddress = 0x002DE8AC;
    public const int BattleBarrierMessageCount = 4;

    /// <summary>Retail Shop, ARM Meister, Music Box, and Sandcraft Dock UI labels (<c>SCUS_972.03 0x002E4130</c>): 30 entries (Buy Item..Specs).</summary>
    public const uint ShopAndServiceLabelAddress = 0x002E4130;
    public const int ShopAndServiceLabelCount = 30;

    /// <summary>Retail Enter Name / Password / Arcana &amp; Secret Garden UI labels (<c>SCUS_972.03 0x002E408C</c>): 20 entries (Enter Name..Please enter the Arcana name.).</summary>
    public const uint NameEntryAndGardenLabelAddress = 0x002E408C;
    public const int NameEntryAndGardenLabelCount = 20;

    /// <summary>Retail Guardian Lord Medium Vitalize, Gunner's Heaven, &amp; Train Network UI labels (<c>SCUS_972.03 0x002E41F8</c>): 9 entries (Select Medium..Fee).</summary>
    public const uint MediumGunnerTrainLabelAddress = 0x002E41F8;
    public const int MediumGunnerTrainLabelCount = 9;

    /// <summary>Retail Sandcraft Dock extra UI labels (<c>SCUS_972.03 0x002E4280</c>): 9 entries (Parts Research, Repair Ship, Helmsman..Deckmate, Required, Developed).</summary>
    public const uint SandcraftDockLabelAddress = 0x002E4280;
    public const int SandcraftDockLabelCount = 9;

    /// <summary>Retail Memory Card Save/Load UI labels (<c>SCUS_972.03 0x002E40DC</c>): 20 entries (Save, Load, New Game, Save Data Management..Start a new game?).</summary>
    public const uint MemoryCardLabelAddress = 0x002E40DC;
    public const int MemoryCardLabelCount = 20;

    /// <summary>Retail Memory Card Copy/Delete management UI labels (<c>SCUS_972.03 0x002E4234</c>): 9 entries (Please select a process., Copy, Delete..Failed to delete saved data.).</summary>
    public const uint MemoryCardManageLabelAddress = 0x002E4234;
    public const int MemoryCardManageLabelCount = 9;

    /// <summary>Retail Camp Personal Skill allocation labels (<c>SCUS_972.03 0x002E3578</c>): 7 entries (PS points, /, Manual, Auto, Reset, Points required:, Points remaining:).</summary>
    public const uint PersonalSkillMenuLabelAddress = 0x002E3578;
    public const int PersonalSkillMenuLabelCount = 7;

    /// <summary>Retail Formation menu labels (<c>SCUS_972.03 0x002E35B0</c>): 3 entries (Formation, Switch, Action Turn).</summary>
    public const uint FormationMenuLabelAddress = 0x002E35B0;
    public const int FormationMenuLabelCount = 3;

    /// <summary>Retail Controller Customize labels (<c>SCUS_972.03 0x002E3624</c>): 14 entries (Menu, Use Tools..Quit w/o Saving).</summary>
    public const uint ControllerCustomizeLabelAddress = 0x002E3624;
    public const int ControllerCustomizeLabelCount = 14;

    /// <summary>Retail Screen Adjust labels (<c>SCUS_972.03 0x002E3664</c>): 5 entries (Adjust Screen..Quit w/o Saving).</summary>
    public const uint AdjustScreenLabelAddress = 0x002E3664;
    public const int AdjustScreenLabelCount = 5;

    /// <summary>Retail Results, Status, &amp; ARM Spec labels (<c>SCUS_972.03 0x002E34D4</c>): 22 entries (Results..Critical).</summary>
    public const uint ResultsAndStatusLabelAddress = 0x002E34D4;
    public const int ResultsAndStatusLabelCount = 22;

    /// <summary>Retail Camp Item &amp; Skill Menu labels (<c>SCUS_972.03 0x002E3390</c>): 9 entries (Item, Use, Move, Sort, Consumables, Gear, Event Items, Skill, FP Required).</summary>
    public const uint CampItemMenuLabelAddress = 0x002E3390;
    public const int CampItemMenuLabelCount = 9;

    /// <summary>
    /// Retail camp Item page's own tab row labels (<c>SCUS_972.03 0x002E339C</c>): 5 entries
    /// (Sort, Consumables, Gear, Event Items, Skill).  The camp Item page draws its row from this
    /// second table -- <c>lw t0,13212(at)</c> at <c>0x002223BC</c> -- while the camp menu's row
    /// above it comes from <see cref="CampItemMenuLabelAddress"/>.
    /// </summary>
    public const uint CampItemPageLabelAddress = 0x002E339C;
    public const int CampItemPageLabelCount = 5;

    /// <summary>
    /// Retail camp menu STATUS page's own labels, read from the executable's string block at
    /// <c>0x004DAD98</c> (LV, HP, FP, VIT, MTC, NXT and CONDITION).
    /// </summary>
    /// <remarks>
    /// The camp menu's **status** page -- the second tab, the grey tablet -- shows each member's
    /// own numbers, one a line, with the label in green and the value in the panel's own ink.
    /// The longplay (WA3 part 2, t=5280 s) shows the labels LV, HP, FP, VIT, MTC and NXT and the
    /// word CONDITION under them, and the executable's own string block holds them with the
    /// format strings that go with them: <c>%3d</c> for the level, <c>%4d</c> and <c>%6d</c> for
    /// the health, <c>/100</c> for the force points, <c>%3d/%3d</c> for the material count and
    /// <c>%7d</c> for the experience.
    /// </remarks>
    public const uint CampStatusLabelAddress = 0x004DAD98;
    public const int CampStatusLabelCount = 7;

    /// <summary>
    /// The camp STATUS page's labels, each a fixed distance from
    /// <see cref="CampStatusLabelAddress"/>: LV, HP, FP, VIT, MTC, NXT and CONDITION.
    /// </summary>
    /// <remarks>
    /// The executable keeps the status page's words in one string block rather than in a table
    /// of pointers, so each label's place is a fixed distance into it: LV at zero, HP at sixteen,
    /// FP at forty-eight, VIT at sixty-four, MTC at ninety-six, NXT at one hundred and twenty
    /// and CONDITION at one hundred and forty-four.
    /// </remarks>
    public static readonly int[] CampStatusLabelOffsets = [0x00, 0x10, 0x30, 0x40, 0x60, 0x80, 0x90];

    /// <summary>
    /// The camp STATUS page's card **format strings**, each a fixed distance from
    /// <see cref="CampStatusLabelAddress"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The retail draws each member's numbers with a printf format rather than by hand, and the
    /// executable keeps those formats in the same string block as the labels
    /// (<c>SCUS_972.03 0x004DAD98</c>).  Read out of the disc they are:
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>%3d</c> at <c>+0x08</c> -- the level, in three columns;</description></item>
    /// <item><description><c>%4d</c> at <c>+0x18</c>, a slash at <c>+0x20</c> and <c>%6d</c> at
    /// <c>+0x28</c> -- the health, as the current over the maximum;</description></item>
    /// <item><description><c>/100</c> at <c>+0x38</c> -- the force points, over a hundred;</description></item>
    /// <item><description><c>%3d/%3d</c> at <c>+0x68</c> -- the material count and the
    /// material's own count;</description></item>
    /// <item><description><c>%7d</c> at <c>+0x78</c> -- the experience, in seven columns;
    /// </description></item>
    /// <item><description><c>------</c> at <c>+0x88</c> -- the placeholder for a member with
    /// no next level;</description></item>
    /// </list>
    /// </remarks>
    public static readonly int[] CampStatusFormatOffsets = [0x08, 0x18, 0x28, 0x38, 0x68, 0x78, 0x88];



    /// <summary>The camp STATUS page's card format strings, read from the disc.</summary>
    public IReadOnlyList<string> CampStatusFormats { get; }

    /// <summary>Retail Force Ability Menu labels (<c>SCUS_972.03 0x002E33B8</c>): 3 entries (Force Ability, FP Cost, All).</summary>
    public const uint ForceAbilityMenuLabelAddress = 0x002E33B8;
    public const int ForceAbilityMenuLabelCount = 3;

    /// <summary>Retail Lombardia Parameter &amp; Top Menu labels (<c>SCUS_972.03 0x002E33C8</c>): 24 entries (Gatling..Action, incl. Apply crew's attack/magic/reaction/accuracy).</summary>
    public const uint LombardiaAndTopMenuLabelAddress = 0x002E33C8;
    public const int LombardiaAndTopMenuLabelCount = 24;

    /// <summary>Retail Analyze Affinity, Element, Medium &amp; Force labels (<c>SCUS_972.03 0x002E3448</c>): 35 entries (Halved..Extension).</summary>
    public const uint AnalyzeAndMediumLabelAddress = 0x002E3448;
    public const int AnalyzeAndMediumLabelCount = 35;

    /// <summary>Retail Enemy Power &amp; Guard labels (<c>SCUS_972.03 0x002E3604</c>): 3 entries (Enemy Power, Delete Enemy Power, Guard).</summary>
    public const uint EnemyPowerLabelAddress = 0x002E3604;
    public const int EnemyPowerLabelCount = 3;

    /// <summary>Retail Copied Enemy Power &amp; Enemy Arcana description table (<c>SCUS_972.03 0x002DD210</c>, indexed by <see cref="Wild3ActionRecord.DescriptionIndex"/> at <c>+0x2E</c> via <c>0x001E9128</c>): 99 entries.</summary>
    public const uint EnemyPowerDescriptionAddress = 0x002DD210;
    public const int EnemyPowerDescriptionCount = 99;

    /// <summary>Retail 5-tier Luck rating labels (<c>SCUS_972.03 0x002EFE00..0x002EFE10</c>): WORST, BAD, NORMAL, GOOD, BEST.</summary>
    public const uint LuckRatingLabelAddress = 0x002EFE00;
    public const int LuckRatingLabelCount = 5;

    /// <summary>Retail Sandcraft Payload/Weight/Load labels (<c>SCUS_972.03 0x002E36A8..0x002E36B0</c>): 3 entries.</summary>
    public const uint SandcraftLoadLabelAddress = 0x002E36A8;
    public const int SandcraftLoadLabelCount = 3;

    /// <summary>Retail Character Parameter subtitle labels (<c>SCUS_972.03 0x002E3728..0x002E374C</c>): 10 entries ((Defense)..(Accuracy)).</summary>
    public const uint ParameterSubtitleLabelAddress = 0x002E3728;
    public const int ParameterSubtitleLabelCount = 10;

    /// <summary>Retail Camp Item &amp; Sandcraft Formation help lines (<c>SCUS_972.03 0x002E2360..0x002E2384</c>): 10 entries (Use, Move, Sort, Consumables/Gear/Event priority, Sandcraft configuration).</summary>
    public const uint CampItemMenuHelpAddress = 0x002E2360;
    public const int CampItemMenuHelpCount = 10;

    /// <summary>Retail Drifter ARM weapon names (<c>SCUS_972.03 0x002D6774..0x002D6784</c>): 5 entries (Rapier Ez, Airget-lamh B/V2, Gungnir HAG35, Coyote M17F Mod, Bantorain 93R).</summary>
    public const uint ArmWeaponNameAddress = 0x002D6774;
    public const int ArmWeaponNameCount = 5;

    /// <summary>Retail 7-entry core Drifter/Medium stat labels (<c>SCUS_972.03 0x002E9B50..0x002E9B68</c>): ATT, DEF, MAG, MGR, RFX, AIM, EVA.</summary>
    public const uint CoreStatLabelAddress = 0x002E9B50;
    public const int CoreStatLabelCount = 7;

    /// <summary>Retail 10-entry Character Parameter stat labels (<c>SCUS_972.03 0x002E9B70..0x002E9B94</c>): DEF, MAG, MGR, EVA, RFX, SHT, HIT, LCK, ATT, AIM (paired 1-to-1 with <see cref="ParameterSubtitleLabelAddress"/>).</summary>
    public const uint ParameterStatLabelAddress = 0x002E9B70;
    public const int ParameterStatLabelCount = 10;

    /// <summary>Decoded Foot/Horseback battle command cross cells (0..4 Encounter Cross, 5..9 Fight Cross) from <see cref="FootCommandCrossAddress"/>.</summary>
    public IReadOnlyList<Wild3CommandCrossCell> FootCommandCross { get; }

    /// <summary>Decoded Lombardia battle command cross cells (0..4 Encounter Cross, 5..9 Fight Cross) from <see cref="VehicleCommandCrossAddress"/>.</summary>
    public IReadOnlyList<Wild3CommandCrossCell> VehicleCommandCross { get; }

    /// <summary>Decoded Sandcraft Level 1 battle command cross cells (Formation/Force/Wait/Armament/Guard) from <see cref="SandcraftCommandCrossAddress"/>.</summary>
    public IReadOnlyList<Wild3CommandCrossCell> SandcraftCommandCross { get; }

    /// <summary>Decoded Gatling follow-up command cross cells from <see cref="GatlingEndCommandCrossAddress"/>.</summary>
    public IReadOnlyList<Wild3CommandCrossCell> GatlingEndCommandCross { get; }

    /// <summary>Decoded Accelerator restricted command cross cells from <see cref="AcceleratorCommandCrossAddress"/>.</summary>
    public IReadOnlyList<Wild3CommandCrossCell> AcceleratorCommandCross { get; }

    /// <summary>Decoded command cross help strings (inline color codes stripped) from <see cref="CommandCrossHelpAddress"/>.</summary>
    public IReadOnlyList<string> CommandCrossHelp { get; }

    /// <summary>Decoded battle command notice strings from <see cref="BattleCommandNoticeAddress"/>.</summary>
    public IReadOnlyList<string> BattleCommandNotices { get; }

    /// <summary>Decoded battle treasure-chest trap notice strings from <see cref="BattleChestNoticeAddress"/>.</summary>
    public IReadOnlyList<string> BattleChestNotices { get; }

    /// <summary>Decoded battle treasure-chest prompt strings ("You find a treasure chest.", "Open", "Leave") from <see cref="BattleChestPromptAddress"/>.</summary>
    public IReadOnlyList<string> BattleChestPrompts { get; }

    /// <summary>Decoded 12-entry battle treasure-chest trap preview table from <see cref="BattleChestTrapPreviewAddress"/> (<c>62..67</c>).</summary>
    public IReadOnlyList<short> BattleChestTrapPreviewIndices { get; }

    /// <summary>Decoded Auto Battle menu labels from <see cref="AutoBattleLabelAddress"/>.</summary>
    public IReadOnlyList<string> AutoBattleLabels { get; }

    /// <summary>Decoded Auto Battle menu help lines from <see cref="AutoBattleHelpAddress"/>.</summary>
    public IReadOnlyList<string> AutoBattleHelps { get; }

    /// <summary>Decoded Personal Skill auto-allocation category names from <see cref="PersonalSkillAutoLabelAddress"/>.</summary>
    public IReadOnlyList<string> PersonalSkillAutoLabels { get; }

    /// <summary>Decoded Arcana 8-Element picker labels (Fire..Dark element) from <see cref="ArcanaElementLabelAddress"/>.</summary>
    public IReadOnlyList<string> ArcanaElementLabels { get; }

    /// <summary>Decoded Sandcraft 8 Elemental Shell labels (Fire..Dark) from <see cref="SandcraftElementalShellLabelAddress"/>.</summary>
    public IReadOnlyList<string> SandcraftElementalShellLabels { get; }

    /// <summary>Decoded Character Status sub-tab labels (Parameter, Personal Skill, Arcana, ARM Specs) from <see cref="StatusSubTabLabelAddress"/>.</summary>
    public IReadOnlyList<string> StatusSubTabLabels { get; }

    /// <summary>Decoded Battle Round Confirmation labels (Confirm, Redo) from <see cref="RoundConfirmLabelAddress"/>.</summary>
    public IReadOnlyList<string> RoundConfirmLabels { get; }

    /// <summary>Decoded 57-entry Field/Battle/Force/Vehicle/System/EX-File help lines from <see cref="MenuHelpAddress"/>.</summary>
    public IReadOnlyList<string> MenuHelps { get; }

    /// <summary>Decoded 4-Drifter Prologue titles from <see cref="PrologueTitleAddress"/>.</summary>
    public IReadOnlyList<string> PrologueTitles { get; }

    /// <summary>Decoded Filgaia World Map category labels (Town, Dungeon, Millennium Puzzle, Telepath Tower) from <see cref="WorldMapCategoryLabelAddress"/>.</summary>
    public IReadOnlyList<string> WorldMapCategoryLabels { get; }

    /// <summary>
    /// The retail Filgaia World Map's region and landmark names, from
    /// <see cref="WorldMapRegionNameAddress"/>: the landmarks first, then the regions.
    /// </summary>
    public IReadOnlyList<string> WorldMapRegionNames { get; }

    /// <summary>Decoded 12-entry Sandcraft battle action descriptions (actions 94..105) from <see cref="SandcraftActionDescriptionAddress"/>.</summary>
    public IReadOnlyList<string> SandcraftActionDescriptions { get; }

    /// <summary>Decoded 6-entry Lombardia Dragon ARM / Force descriptions (actions 112..117) from <see cref="LombardiaActionDescriptionAddress"/>.</summary>
    public IReadOnlyList<string> LombardiaActionDescriptions { get; }

    /// <summary>Decoded 62-entry retail battle combat messages from <see cref="BattleCombatMessageAddress"/>.</summary>
    public IReadOnlyList<string> BattleCombatMessages { get; }

    /// <summary>Decoded 10-entry retail EX File screen labels from <see cref="ExFileLabelAddress"/>.</summary>
    public IReadOnlyList<string> ExFileLabels { get; }

    /// <summary>Decoded 3-entry Rolling Stone Music Box playback mode labels (Single Tune, Continuous, Random) from <see cref="MusicBoxPlayModeLabelAddress"/>.</summary>
    public IReadOnlyList<string> MusicBoxPlayModeLabels { get; }

    /// <summary>Decoded 27-entry System Window setting labels &amp; option pairs from <see cref="SystemSettingLabelAddress"/>.</summary>
    public IReadOnlyList<string> SystemSettingLabels { get; }

    /// <summary>Decoded 30-entry Battle stat/buff/Arcana effect messages from <see cref="BattleStatEffectMessageAddress"/>.</summary>
    public IReadOnlyList<string> BattleStatEffectMessages { get; }

    /// <summary>Decoded 4-entry Battle ATT/MAG doubler &amp; barrier messages from <see cref="BattleBarrierMessageAddress"/>.</summary>
    public IReadOnlyList<string> BattleBarrierMessages { get; }

    /// <summary>Decoded 30-entry Shop, ARM Meister, Music Box, and Sandcraft Dock UI labels from <see cref="ShopAndServiceLabelAddress"/>.</summary>
    public IReadOnlyList<string> ShopAndServiceLabels { get; }

    /// <summary>Decoded 20-entry Enter Name / Password / Arcana &amp; Secret Garden UI labels from <see cref="NameEntryAndGardenLabelAddress"/>.</summary>
    public IReadOnlyList<string> NameEntryAndGardenLabels { get; }

    /// <summary>Decoded 9-entry Medium Vitalize, Gunner's Heaven, &amp; Train Network UI labels from <see cref="MediumGunnerTrainLabelAddress"/>.</summary>
    public IReadOnlyList<string> MediumGunnerTrainLabels { get; }

    /// <summary>Decoded 9-entry Sandcraft Dock extra UI labels from <see cref="SandcraftDockLabelAddress"/>.</summary>
    public IReadOnlyList<string> SandcraftDockLabels { get; }

    /// <summary>Decoded 20-entry Memory Card Save/Load UI labels from <see cref="MemoryCardLabelAddress"/>.</summary>
    public IReadOnlyList<string> MemoryCardLabels { get; }

    /// <summary>Decoded 9-entry Memory Card Copy/Delete management labels from <see cref="MemoryCardManageLabelAddress"/>.</summary>
    public IReadOnlyList<string> MemoryCardManageLabels { get; }

    /// <summary>Decoded 7-entry Camp Personal Skill allocation labels from <see cref="PersonalSkillMenuLabelAddress"/>.</summary>
    public IReadOnlyList<string> PersonalSkillMenuLabels { get; }

    /// <summary>Decoded 3-entry Formation menu labels from <see cref="FormationMenuLabelAddress"/>.</summary>
    public IReadOnlyList<string> FormationMenuLabels { get; }

    /// <summary>Decoded 14-entry Controller Customize labels from <see cref="ControllerCustomizeLabelAddress"/>.</summary>
    public IReadOnlyList<string> ControllerCustomizeLabels { get; }

    /// <summary>Decoded 5-entry Screen Adjust labels from <see cref="AdjustScreenLabelAddress"/>.</summary>
    public IReadOnlyList<string> AdjustScreenLabels { get; }

    /// <summary>Decoded 22-entry Results, Status, &amp; ARM Spec labels from <see cref="ResultsAndStatusLabelAddress"/>.</summary>
    public IReadOnlyList<string> ResultsAndStatusLabels { get; }

    /// <summary>Decoded 9-entry Camp Item &amp; Skill Menu labels from <see cref="CampItemMenuLabelAddress"/>.</summary>
    public IReadOnlyList<string> CampItemMenuLabels { get; }

    /// <summary>Decoded 5-entry camp Item page's own tab row labels from <see cref="CampItemPageLabelAddress"/>.</summary>
    public IReadOnlyList<string> CampItemPageLabels { get; }

    /// <summary>Decoded the camp STATUS page's own labels from <see cref="CampStatusLabelAddress"/>.</summary>
    public IReadOnlyList<string> CampStatusLabels { get; }

    /// <summary>Decoded 3-entry Force Ability Menu labels from <see cref="ForceAbilityMenuLabelAddress"/>.</summary>
    public IReadOnlyList<string> ForceAbilityMenuLabels { get; }

    /// <summary>Decoded 24-entry Lombardia Parameter &amp; Top Menu labels from <see cref="LombardiaAndTopMenuLabelAddress"/>.</summary>
    public IReadOnlyList<string> LombardiaAndTopMenuLabels { get; }

    /// <summary>Decoded 35-entry Analyze Affinity, Element, Medium &amp; Force labels from <see cref="AnalyzeAndMediumLabelAddress"/>.</summary>
    public IReadOnlyList<string> AnalyzeAndMediumLabels { get; }

    /// <summary>Decoded 3-entry Enemy Power &amp; Guard labels from <see cref="EnemyPowerLabelAddress"/>.</summary>
    public IReadOnlyList<string> EnemyPowerLabels { get; }

    /// <summary>Decoded 99-entry Copied Enemy Power &amp; Enemy Arcana descriptions from <see cref="EnemyPowerDescriptionAddress"/>.</summary>
    public IReadOnlyList<string> EnemyPowerDescriptions { get; }

    /// <summary>Decoded 5-tier retail Luck rating labels (<c>WORST</c>..<c>BEST</c>) from <see cref="LuckRatingLabelAddress"/>.</summary>
    public IReadOnlyList<string> LuckRatingLabels { get; }

    /// <summary>Decoded 3-entry Sandcraft Payload/(Weight)/Load labels from <see cref="SandcraftLoadLabelAddress"/>.</summary>
    public IReadOnlyList<string> SandcraftLoadLabels { get; }

    /// <summary>Decoded 10-entry Character Parameter subtitle labels (<c>(Defense)</c>..<c>(Accuracy)</c>) from <see cref="ParameterSubtitleLabelAddress"/>.</summary>
    public IReadOnlyList<string> ParameterSubtitleLabels { get; }

    /// <summary>Decoded 10-entry Camp Item &amp; Sandcraft Formation help strings from <see cref="CampItemMenuHelpAddress"/>.</summary>
    public IReadOnlyList<string> CampItemMenuHelps { get; }

    /// <summary>Decoded 5-entry retail ARM weapon names (<c>Rapier Ez</c>..<c>Bantorain 93R</c>) from <see cref="ArmWeaponNameAddress"/>.</summary>
    public IReadOnlyList<string> ArmWeaponNames { get; }

    /// <summary>Decoded 7-entry core stat labels (<c>ATT</c>..<c>EVA</c>) from <see cref="CoreStatLabelAddress"/>.</summary>
    public IReadOnlyList<string> CoreStatLabels { get; }

    /// <summary>Decoded 10-entry parameter stat labels (<c>DEF</c>..<c>AIM</c>) paired with <see cref="ParameterSubtitleLabels"/> from <see cref="ParameterStatLabelAddress"/>.</summary>
    public IReadOnlyList<string> ParameterStatLabels { get; }

    /// <summary>Resolves the retail <c>SCUS_972.03 0x002DD210</c> description for battle action <paramref name="actionId"/> via <see cref="Wild3ActionRecord.DescriptionIndex"/> (<c>+0x2E</c>).</summary>
    public string ResolveActionDescription(int actionId)
    {
        if (actionId < 0 || actionId >= Actions.Count) return "";
        short idx = Actions[actionId].DescriptionIndex;
        if (idx > 0 && idx < EnemyPowerDescriptions.Count) return EnemyPowerDescriptions[idx];
        if (idx == 0 && actionId == 25 && EnemyPowerDescriptions.Count > 0) return EnemyPowerDescriptions[0];
        return "";
    }

    /// <summary>Formats <paramref name="luck"/> using the retail <c>SCUS_972.03 0x002EFE00</c> rating label (<c>WORST</c>..<c>BEST</c>).</summary>
    public string FormatLuckRating(Wild3Luck luck)
    {
        int idx = Math.Clamp((int)luck, 0, LuckRatingLabelCount - 1);
        return idx < LuckRatingLabels.Count && LuckRatingLabels[idx].Length > 0
            ? LuckRatingLabels[idx]
            : luck.ToString().ToUpperInvariant();
    }

    /// <summary>Formats retail stat/Arcana effect message <paramref name="index"/> from <see cref="BattleStatEffectMessages"/>, substituting <c>%%</c> tokens with <paramref name="args"/>.</summary>
    public string FormatBattleStatEffectMessage(int index, params string[] args)
    {
        if (index < 0 || index >= BattleStatEffectMessages.Count) return "";
        string msg = BattleStatEffectMessages[index];
        if (args.Length == 0 || !msg.Contains("%%", StringComparison.Ordinal)) return msg;
        foreach (string arg in args)
        {
            int pos = msg.IndexOf("%%", StringComparison.Ordinal);
            if (pos < 0) break;
            msg = string.Concat(msg.AsSpan(0, pos), arg, msg.AsSpan(pos + 2));
        }
        return msg;
    }

    /// <summary>
    /// Resolves a retail Gear item ID (<c>37..91</c>, <see cref="Wild3ItemCategory.Gear"/> in <c>0x002E7A88</c>) to its
    /// attached Personal Skill record index (<c>0..59</c> in <c>0x004DDBF0</c>), or <c>-1</c> if <paramref name="gearItemId"/> is not Gear.
    /// </summary>
    public int ResolveGearPersonalSkillId(int gearItemId)
    {
        if (gearItemId < 0 || gearItemId >= ItemRecords.Count) return -1;
        Wild3ItemRecord rec = ItemRecords[gearItemId];
        if (rec.Category != Wild3ItemCategory.Gear) return -1;
        int psId = (int)(rec.Raw3 & 0xFFu);
        return psId >= 0 && psId < PersonalSkillCount ? psId : -1;
    }

    /// <summary>True when <paramref name="gearItemId"/> is a stackable Ward Gear (<c>0x100</c> flag in <see cref="Wild3ItemRecord.Raw3"/>: Status/Elemental Wards).</summary>
    public bool IsStackableWardGear(int gearItemId)
    {
        if (gearItemId < 0 || gearItemId >= ItemRecords.Count) return false;
        Wild3ItemRecord rec = ItemRecords[gearItemId];
        return rec.Category == Wild3ItemCategory.Gear && (rec.Raw3 & 0x100u) != 0;
    }

    /// <summary>Returns the retail description for Sandcraft action <c>94..105</c> or Lombardia action <c>110..117</c>.</summary>
    public string ResolveVehicleActionDescription(int actionId)
    {
        if (actionId >= 94 && actionId < 94 + SandcraftActionDescriptions.Count)
            return SandcraftActionDescriptions[actionId - 94];
        if (actionId >= 112 && actionId < 112 + LombardiaActionDescriptions.Count)
            return LombardiaActionDescriptions[actionId - 112];
        if (actionId == 110 && MenuHelps.Count > 40) return MenuHelps[40];
        if (actionId == 111 && MenuHelps.Count > 42) return MenuHelps[42];
        return "";
    }

    /// <summary>Formats retail battle combat message <paramref name="index"/> from <see cref="BattleCombatMessages"/>, substituting sequential <c>%%</c> tokens with <paramref name="args"/>.</summary>
    public string FormatBattleCombatMessage(int index, params string[] args)
    {
        if (index < 0 || index >= BattleCombatMessages.Count) return "";
        string msg = BattleCombatMessages[index];
        if (args.Length == 0 || !msg.Contains("%%", StringComparison.Ordinal)) return msg;
        foreach (string arg in args)
        {
            int pos = msg.IndexOf("%%", StringComparison.Ordinal);
            if (pos < 0) break;
            msg = string.Concat(msg.AsSpan(0, pos), arg, msg.AsSpan(pos + 2));
        }
        return msg;
    }

    /// <summary>Returns the retail trap name from <see cref="BattleChestNotices"/> for <c>0x004DBA90</c> trap ID <paramref name="trapId"/> (0..10), or the exploded notice for 11.</summary>
    public string FormatBattleChestTrapNotice(int trapId)
    {
        if (BattleChestNotices.Count < BattleChestNoticeCount) return "";
        if (trapId == 11) return BattleChestNotices[8];
        int nameIdx = 2 + Math.Clamp(trapId / 2, 0, 5);
        return BattleChestNotices[nameIdx] + BattleChestNotices[0];
    }

    /// <summary>
    /// Formats the retail pre-open battle treasure-chest trap warning (<c>SCUS_972.03 0x002322E0..0x002323B0</c>,
    /// <c>0x002EFEB0</c> + <c>BattleCombatMessages[34]</c>), e.g. <c>"Booby trap is set."</c> (including trap 11).
    /// </summary>
    public string FormatBattleChestTrapWarning(int trapId)
    {
        if (BattleChestNotices.Count < BattleChestNoticeCount) return "";
        int nameOffset = trapId >= 0 && trapId < BattleChestTrapPreviewIndices.Count
            ? Math.Clamp(BattleChestTrapPreviewIndices[trapId] - 62, 0, 5)
            : (trapId == 11 ? 0 : Math.Clamp(trapId / 2, 0, 5));
        return BattleChestNotices[2 + nameOffset] + BattleChestNotices[9];
    }

    private readonly byte[] _commandIcons;

    private readonly byte[] _campTabIcons;

    /// <summary>One command icon's palette indexes, row by row, or none when there is no such icon.</summary>
    public byte[] CommandIcon(int index)
    {
        int size = CommandIconSize * CommandIconSize;
        if (index < 0 || index >= CommandIconCount) return [];
        return _commandIcons.AsSpan(index * size, size).ToArray();
    }

    /// <summary>One camp menu page tab icon's palette indexes, row by row, or none when there is no such icon.</summary>
    public byte[] CampTabIcon(int index)
    {
        int size = CampTabIconSize * CampTabIconSize;
        if (index < 0 || index >= CampTabIconCount || (index + 1) * size > _campTabIcons.Length) return [];
        return _campTabIcons.AsSpan(index * size, size).ToArray();
    }

    /// <summary>One interface icon's palette indexes, row by row, or none when there is no such icon.</summary>
    public byte[] Icon(int index)
    {
        int size = IconWidth * IconHeight;
        if (index < 0 || index >= IconCount || (index + 1) * size > _icons.Length) return [];
        return _icons.AsSpan(index * size, size).ToArray();
    }

    /// <summary>
    /// Where the table of battle formations is kept: 4096 records of 26 bytes, the number a script's battle opcode
    /// (0x1C) names being the record's place. The executable's battle setup (0x1E0150) reads a record's six halfwords
    /// from its third byte on: the low ten bits name a monster and stop the list at 0, and bits 2 to 4 of the
    /// halfword's high byte count how many of that monster stand in the battle.
    /// </summary>
    /// <summary>
    /// The battle maps' sector table: the first sector of each of the 77 battle maps in <c>BTL/BTLDMED.BIN</c>, then the
    /// sector the last one ends at. The executable (0x167E10) loads a battle's map by its arena number through it.
    /// </summary>
    /// <summary>
    /// The battle effect / object sector table: the first 2048-byte sector of each of the 192 entries in
    /// <c>BTL/BTLODT.BIN</c>, located directly before <see cref="BattleMapTableAddress"/>.
    /// </summary>
    public const uint BattleObjectTableAddress = 0x002E95F0;
    public const int BattleObjectCount = 192;

    private readonly int[] _battleObjectSectors;

    /// <summary>The sectors battle effect entry <paramref name="odtIndex"/> (<c>0..191</c>) takes in <c>BTL/BTLODT.BIN</c>.</summary>
    public (int First, int End)? BattleObjectSectors(int odtIndex, long fileLength)
    {
        if (odtIndex < 0 || odtIndex >= BattleObjectCount) return null;
        int totalSectors = (int)(fileLength / 2048);
        int first = _battleObjectSectors[odtIndex];
        int end = odtIndex + 1 < BattleObjectCount ? _battleObjectSectors[odtIndex + 1] : totalSectors;
        return end > first && end <= totalSectors ? (first, end) : null;
    }

    /// <summary>
    /// Resolves Guardian Medium <paramref name="mediumId"/> (<c>0..11</c>) to its retail <c>BTL/BTLODT.BIN</c>
    /// summon archive index (<c>60..71</c>) via <see cref="Wild3Catalog.GuardianSummonActionId"/> and
    /// <see cref="Wild3ActionRecord.BattleEffectOdtIndex"/>.
    /// </summary>
    public int GuardianSummonOdtIndex(int mediumId)
    {
        int actionId = Wild3Catalog.GuardianSummonActionId(mediumId);
        return actionId >= 0 && actionId < Actions.Count ? Actions[actionId].BattleEffectOdtIndex : -1;
    }

    public const uint BattleMapTableAddress = 0x002E98F0;
    public const int BattleMapCount = 77;

    /// <summary>Retail Overworld battle map IDs per Filgaia terrain biome (<c>(attr &amp; 0x3C) &gt;&gt; 2</c>, 8 entries) on Foot (<c>0x002EF490</c>) and Horseback (<c>0x002EF4A0</c>), read by <c>0x001F7AA4..0x001F7BC8</c>.</summary>
    public const uint OverworldFootBattleMapTableAddress = 0x002EF490;
    public const uint OverworldHorseBattleMapTableAddress = 0x002EF4A0;
    public const int OverworldBiomeMapCount = 8;
    public const int SandcraftBattleMapId = 3;   // batldsnd.bin
    public const int LombardiaBattleMapId = 11;  // batldrnv.bin

    /// <summary>8-entry retail Filgaia Foot battle map table (<c>0x002EF490</c>: <c>[28, 29, 30, 31, 32, 41, 42, 65]</c>).</summary>
    public IReadOnlyList<int> OverworldFootBattleMaps { get; }

    /// <summary>8-entry retail Filgaia Horseback battle map table (<c>0x002EF4A0</c>: <c>[43, 45, 45, 45, 44, 44, 44, 66]</c>).</summary>
    public IReadOnlyList<int> OverworldHorseBattleMaps { get; }

    /// <summary>Retail 8-surface field footstep <c>SShd</c> SFX table (<c>0x002F2520</c>, stride 128 bytes, read by <c>0x00138BF0</c>).</summary>
    public const uint SurfaceFootstepTableAddress = 0x002F2520;
    public const int SurfaceFootstepCount = 8;
    public const int SurfaceFootstepStride = 128;

    /// <summary>All 8 retail surface footstep <c>SShd</c> SFX rows (<c>0x8012..0x8079</c>) decoded from <c>0x002F2520</c>.</summary>
    public IReadOnlyList<Wild3SurfaceFootstepSfx> SurfaceFootsteps { get; }

    /// <summary>
    /// Global 45-channel retail UI palette-cycling animation table (<c>SCUS_972.03 0x00403390</c>, registered onto
    /// VRAM page <c>8964</c> = <c>SYS/SYS.BIN</c> block 2 palette 1 at <c>0x0016313C..0x00163148</c>).
    /// Animates 3×15 colors (indices <c>129..143</c>, <c>145..159</c>, <c>161..175</c>) over 96 frames for shimmering UI chrome.
    /// </summary>
    public const uint UiPaletteAnimAddress = 0x00403390;
    public const int UiPaletteAnimVramPage = 8964;

    /// <summary>All 45 retail UI palette-cycling channels decoded from <see cref="UiPaletteAnimAddress"/>.</summary>
    public IReadOnlyList<Wild3PaletteAnimChannel> UiPaletteAnimChannels { get; }

    /// <summary>
    /// Retail 4-Drifter 64×64 8bpp facial expression &amp; eye-blink tile sheets (<c>SCUS_972.03 0x00349640..0x00389640</c>,
    /// 4 × 65,536 bytes = 16 tiles per Drifter, blitted onto <c>(0,0,64,64)</c> of <c>SYS/SYS.BIN</c> blocks 7–10 by
    /// <c>0x001E0810</c> / <c>0x001E06E0</c>) and their shared 20-sequence expression timeline (<c>0x00389640</c>).
    /// </summary>
    public const uint DrifterFacialSheetsAddress = 0x00349640;
    public const int DrifterFacialSheetBytes = 0x10000;
    public const int DrifterFacialTileCount = 16;
    public const uint DrifterFacialTimelineAddress = 0x00389640;
    private readonly byte[][] _drifterFacialSheets;

    /// <summary>
    /// Retail inline 24×20 8bpp UI icon sprites (<c>SCUS_972.03 0x0030B690</c>, 328 × 480 bytes, rendered at
    /// <c>0x00126848</c> with <c>SYS/SYS.BIN</c> palette 17 at GS VRAM <c>0x2318</c>).
    /// </summary>
    public const uint InlineUiIconsAddress = 0x0030B690;
    public const int InlineUiIconWidth = 24;
    public const int InlineUiIconHeight = 20;
    public const int InlineUiIconBytes = InlineUiIconWidth * InlineUiIconHeight;
    public const int InlineUiIconCount = 328;
    public const int InlineUiIconPaletteIndex = 17;

    /// <summary>
    /// Retail 56×24 8bpp PS2 DualShock 2 button prompt sprites (<c>SCUS_972.03 0x00331D90</c>, 71 × 1,344 bytes,
    /// rendered at <c>0x001269D8</c> with <c>SYS/SYS.BIN</c> palette 22 at GS VRAM <c>0x235C</c>):
    /// <c>0=Triangle, 1=Square, 2=Circle, 3=Cross, 4=L1, 5=L2, 6=R1, 7=R2, 8=SELECT, 9=START</c>.
    /// </summary>
    public const uint ButtonPromptsAddress = 0x00331D90;
    public const int ButtonPromptWidth = 56;
    public const int ButtonPromptHeight = 24;
    public const int ButtonPromptBytes = ButtonPromptWidth * ButtonPromptHeight;
    public const int ButtonPromptCount = 71;
    public const int ButtonPromptPaletteIndex = 22;

    private readonly byte[] _buttonPrompts;

    /// <summary>Shared 20-sequence Drifter facial expression timeline decoded from <see cref="DrifterFacialTimelineAddress"/>.</summary>
    public Wild3DynamicTextureSlot? DrifterFacialTimeline { get; }

    /// <summary>
    /// Decodes one 64×64 RGBA8 facial expression tile (<paramref name="tileIndex"/> in <c>0..15</c>) for Drifter
    /// <paramref name="drifterIndex"/> (<c>0=Virginia, 1=Jet, 2=Clive, 3=Gallows</c>) from <c>SCUS_972.03 0x00349640</c>
    /// paired with that Drifter's CSM1-unswizzled <c>SYS/SYS.BIN</c> palette (<c>6 + drifterIndex</c>).
    /// </summary>
    public byte[]? DecodeDrifterFacialTile(Wild3SysArchive sysArchive, int drifterIndex, int tileIndex)
    {
        if (drifterIndex < 0 || drifterIndex >= _drifterFacialSheets.Length) return null;
        if (tileIndex < 0 || tileIndex >= DrifterFacialTileCount) return null;
        byte[] sheet = _drifterFacialSheets[drifterIndex];
        int tileOff = tileIndex * 4096;
        if (tileOff + 4096 > sheet.Length) return null;
        int palBase = (6 + drifterIndex) * 1024;
        if (palBase + 1024 > sysArchive.PaletteBytes.Length) return null;

        byte[] rgba = new byte[64 * 64 * 4];
        for (int i = 0; i < 4096; i++)
        {
            int ci = sheet[tileOff + i];
            int blk = ci & 0x18;
            int phys = blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci;
            int p = palBase + phys * 4;
            int d = i * 4;
            rgba[d] = sysArchive.PaletteBytes[p];
            rgba[d + 1] = sysArchive.PaletteBytes[p + 1];
            rgba[d + 2] = sysArchive.PaletteBytes[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, sysArchive.PaletteBytes[p + 3] * 2);
        }
        return rgba;
    }

    /// <summary>
    /// Decodes one 24×20 RGBA8 inline UI icon (<paramref name="iconIndex"/> in <c>0..327</c>) from
    /// <c>SCUS_972.03 0x0030B690</c> paired with CSM1-unswizzled <c>SYS/SYS.BIN</c> palette 17.
    /// </summary>
    public byte[]? DecodeInlineUiIcon(Wild3SysArchive sysArchive, int iconIndex) =>
        Decode8BppExeSprite(sysArchive, _icons, iconIndex, InlineUiIconCount, InlineUiIconBytes, InlineUiIconPaletteIndex);

    /// <summary>
    /// Decodes one 56×24 RGBA8 DualShock 2 button prompt (<paramref name="promptIndex"/> in <c>0..70</c>) from
    /// <c>SCUS_972.03 0x00331D90</c> paired with CSM1-unswizzled <c>SYS/SYS.BIN</c> palette 22.
    /// </summary>
    public byte[]? DecodeButtonPrompt(Wild3SysArchive sysArchive, int promptIndex) =>
        Decode8BppExeSprite(sysArchive, _buttonPrompts, promptIndex, ButtonPromptCount, ButtonPromptBytes, ButtonPromptPaletteIndex);

    private static byte[]? Decode8BppExeSprite(Wild3SysArchive sysArchive, byte[] blob, int index, int count, int stride, int paletteIndex)
    {
        if (index < 0 || index >= count) return null;
        int off = index * stride;
        if (off + stride > blob.Length) return null;
        int palBase = paletteIndex * 1024;
        if (palBase + 1024 > sysArchive.PaletteBytes.Length) return null;

        byte[] rgba = new byte[stride * 4];
        for (int i = 0; i < stride; i++)
        {
            int ci = blob[off + i];
            int blk = ci & 0x18;
            int phys = blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci;
            int p = palBase + phys * 4;
            int d = i * 4;
            rgba[d] = sysArchive.PaletteBytes[p];
            rgba[d + 1] = sysArchive.PaletteBytes[p + 1];
            rgba[d + 2] = sysArchive.PaletteBytes[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, sysArchive.PaletteBytes[p + 3] * 2);
        }
        return rgba;
    }

    private static byte[] ReadExeBlob(byte[] bytes, uint va, int length)
    {
        int off = OffsetOf(va);
        if (off < 0 || off + length > bytes.Length) return [];
        byte[] copy = new byte[length];
        Buffer.BlockCopy(bytes, off, copy, 0, length);
        return copy;
    }

    /// <summary>Resolves the retail Slot 0 <c>SYS/SYS.BIN</c> footstep <c>SShd</c> SFX ID for <paramref name="surfaceKind"/> (<c>0..7</c>).</summary>
    public int ResolveSurfaceFootstepSfx(int surfaceKind, bool sprinting, int stepParity)
    {
        int idx = Math.Clamp(surfaceKind, 0, SurfaceFootsteps.Count - 1);
        Wild3SurfaceFootstepSfx row = SurfaceFootsteps[idx];
        bool second = (stepParity & 1) != 0;
        return sprinting ? (second ? row.RunSfxB : row.RunSfxA) : (second ? row.WalkSfxB : row.WalkSfxA);
    }

    /// <summary>Retail <c>SYS/SYS.BIN[12]</c> Slot 0 UI SFX IDs verified directly from <c>SCUS_972.03</c> (<c>0x00227CE0..0x0028E248</c>).</summary>
    public const int
        UiConfirmSfxId = 0x8001,       // 0x227DB0 (0.57s)
        UiCancelSfxId = 0x8002,        // 0x227E74 (0.21s)
        UiErrorSfxId = 0x8003,         // 0x229584 (0.16s)
        UiCursorSfxId = 0x8004,        // 0x227CE0 (0.06s)
        UiWindowOpenSfxId = 0x8005,    // 0x11ACBC (0.25s)
        DialogueAdvanceSfxId = 0x8006, // 0x1736D8 (0.16s)
        DialogueConfirmSfxId = 0x8007, // 0x17378C (0.17s)
        StatusPageFlipSfxId = 0x8008,  // 0x24E9F4..0x24EC98 (Camp Status sub-tab / page flip)
        InnRestSfxId = 0x8009,         // 0x28E0D0 (2.22s)
        MemoryCardSaveSfxId = 0x8009,  // 0x28E0D0 (Memory Card Save & Gimel/Relic Coin field save)
        RecoverySaveSfxId = 0x800A,    // 0x28E248 (1.67s)
        MemoryCardLoadSfxId = 0x800A,  // 0x28E248 (Memory Card Load)
        ItemGetSfxId = 0x800B,         // 0x1B7D94 (0.57s)
        DiscoveryFanfareSfxId = 0x800C,// 0x1B7D84 (1.67s)
        LevelUpFanfareSfxId = 0x8010,  // 0x226298 (2.94s)
        BattleMenuTickSfxId = 0x8011,  // 0x234780 (0.08s)
        BattleResultTallySfxId = 0x807E; // 0x234C14 (Battle victory VIT/MTC/Gella tally)

    /// <summary>Retail <c>SYS/SYS.BIN[12]</c> Slot 0 SFX ID for the field/overworld <c>[!]</c> encounter warning (<c>SCUS_972.03 0x001F8128</c>).</summary>
    public const int EncounterWarningSfxId = 0x800E;

    /// <summary>Retail <c>SYS/SYS.BIN[12]</c> Slot 0 SFX ID for Migrant Encounter <c>CANCELLED!!</c> (<c>SCUS_972.03 0x001F82F0</c>).</summary>
    public const int EncounterCancelSfxId = 0x800F;

    /// <summary>
    /// Resolves the retail <c>SYS/SYS.BIN[12]</c> item acquisition fanfare SFX (<c>SCUS_972.03 0x001B7D50..0x001B7DAC</c>):
    /// <see cref="DiscoveryFanfareSfxId"/> (<c>0x800C</c>) when <c>0x002E7A89[itemId * 16] &amp; 0x40 != 0</c>, else <see cref="ItemGetSfxId"/> (<c>0x800B</c>).
    /// </summary>
    public int ItemPickupSfxId(int itemId) =>
        itemId >= 0 && itemId < ItemRecords.Count && ItemRecords[itemId].IsSpecialFanfareItem
            ? DiscoveryFanfareSfxId
            : ItemGetSfxId;

    /// <summary>Retail Filgaia Overworld <c>Square</c> Radar Search pulse SFX ID (<c>SCUS_972.03 0x001EACAC</c>: <c>0x2000</c> / <c>8192</c>).</summary>
    public const int OverworldSearchSfxId = 0x2000;

    /// <summary>Retail Filgaia Overworld Horse jump/leap SFX ID (<c>SCUS_972.03 0x0013C4D4..0x0013C4DC</c>: <c>0x2005</c> / <c>8197</c>).</summary>
    public const int HorseJumpSfxId = 0x2005;

    /// <summary>Retail Filgaia Overworld Horseback chasm jump launch SFX ID (<c>SCUS_972.03 0x0013AFBC</c>: <c>0x2002</c> / <c>8194</c>).</summary>
    public const int HorseJumpLaunchSfxId = 0x2002;
    /// <summary>Retail Filgaia Overworld Horseback chasm jump landing SFX ID (<c>SCUS_972.03 0x0013B270</c>: <c>0x2003</c> / <c>8195</c>).</summary>
    public const int HorseJumpLandSfxId = 0x2003;
    /// <summary>Retail Filgaia Overworld Sandcraft cruise engine loop SFX ID (<c>SCUS_972.03 0x0013A5F4..0x0013A5F8</c>: <c>0x2006</c> / <c>8198</c>).</summary>
    public const int SandcraftEngineSfxId = 0x2006;

    /// <summary>Retail Filgaia Overworld Lombardia flight loop SFX ID (<c>SCUS_972.03 0x00139B7C..0x00139B80</c>: <c>0x2007</c> / <c>8199</c>).</summary>
    public const int LombardiaFlightLoopSfxId = 0x2007;

    /// <summary>Retail Filgaia Overworld Lombardia takeoff SFX ID (<c>SCUS_972.03 0x001396DC..0x00139704</c>: <c>0x2008</c> / <c>8200</c>).</summary>
    public const int LombardiaTakeoffSfxId = 0x2008;

    /// <summary>Retail Filgaia Overworld Lombardia landing descent SFX ID (<c>SCUS_972.03 0x00139DA8..0x00139DAC</c>: <c>0x2009</c> / <c>8201</c>).</summary>
    public const int LombardiaLandSfxId = 0x2009;

    /// <summary>Retail Filgaia Overworld Lombardia touchdown completion SFX ID (<c>SCUS_972.03 0x00139EF4..0x00139EF8</c>: <c>0x200A</c> / <c>8202</c>).</summary>
    public const int LombardiaTouchdownSfxId = 0x200A;

    /// <summary>Retail Filgaia Overworld Lombardia homing Dragon Cannon fire SFX ID (<c>SCUS_972.03 0x001ECE30</c>: <c>0x2011</c> / <c>8209</c>).</summary>
    public const int LombardiaShotFireSfxId = 0x2011;

    /// <summary>Retail Filgaia Overworld Lombardia shot impact SFX ID on Telepath Towers (<c>SCUS_972.03 0x001ECC74</c>: <c>0x200F</c> / <c>8207</c>).</summary>
    public const int LombardiaShotHitTowerSfxId = 0x200F;

    /// <summary>Retail Filgaia Overworld Lombardia shot impact SFX ID on Actor 50 / Actor 196 (<c>SCUS_972.03 0x001ECC7C / 0x001ECCE4</c>: <c>0x2010</c> / <c>8208</c>).</summary>
    public const int LombardiaShotHitSpecialSfxId = 0x2010;

    /// <summary>Retail field light/medium crate lift SFX ID (<c>SCUS_972.03 0x00130D30..0x00130D44</c>: <c>0x403C</c> / <c>16444</c>).</summary>
    public const int CrateLiftLightSfxId = 0x403C;

    /// <summary>Retail field heavy crate / Mighty Gloves lift SFX ID (<c>SCUS_972.03 0x00130D24..0x00130D38</c>: <c>0x403D</c> / <c>16445</c>).</summary>
    public const int CrateLiftHeavySfxId = 0x403D;
    /// <summary>Retail light pot/crate shatter SFX (<c>SCUS_972.03 0x00131C5C</c>, <c>16389</c>).</summary>
    public const int CratePotShatterSfxId = 0x4005;
    /// <summary>Retail field Dash-to-Skid brake SFX (<c>SCUS_972.03 0x00139464..0x00139480</c>, <c>16387</c>).</summary>
    public const int FieldSkidSfxId = 0x4003;
    /// <summary>Retail field slide SFX (<c>SCUS_972.03 0x0013378C</c>, <c>16391</c>).</summary>
    public const int FieldSlideSfxId = 0x4007;
    /// <summary>Retail Field Camp Menu open SFX (<c>SCUS_972.03 0x00185274</c>, <c>16441</c>).</summary>
    public const int CampMenuOpenSfxId = 0x4039;
    /// <summary>Retail Field Camp Menu close SFX (<c>SCUS_972.03 0x00185540</c>, <c>16442</c>).</summary>
    public const int CampMenuCloseSfxId = 0x403A;
    /// <summary>Retail Filgaia World Map landmark step SFX (<c>SCUS_972.03 0x0011A318 / 0x0011A7CC</c>, <c>16450</c>).</summary>
    public const int WorldMapLandmarkSfxId = 0x4042;
    /// <summary>Retail field-to-battle encounter transition whoosh SFX (<c>SCUS_972.03 0x00116E3C</c>, <c>16451</c>).</summary>
    public const int FieldBattleTransitionSfxId = 0x4043;
    /// <summary>Retail field ledge/pit/water fall start SFX (<c>SCUS_972.03 0x00132C54</c>, <c>16392</c>).</summary>
    public const int FieldFallSfxId = 0x4008;
    /// <summary>Retail field ledge-drop landing thud SFX (<c>SCUS_972.03 0x00132E6C</c>, <c>16416</c>).</summary>
    public const int FieldLandSfxId = 0x4020;
    /// <summary>Retail dungeon Field Gem pickup chime SFX (<c>SCUS_972.03 0x0022FD68</c>, <c>16394</c>).</summary>
    public const int FieldGemPickupSfxId = 0x400A;
    /// <summary>Retail Grappling Hook anchor latch / solid bounce SFX (<c>SCUS_972.03 0x002303D4</c> / <c>0x00230450</c>, <c>16421</c>).</summary>
    public const int GrappleHookLatchSfxId = 0x4025;

    /// <summary>
    /// Resolves the exact retail <c>SCUS_972.03 0x004D9EC0</c> (<c>0x00133E30..0x00138A14</c>) <c>STG/STGSE.BIN[104]</c>
    /// (<c>0x40xx</c>) or indirect stage (<c>0x00010144</c>) SFX ID for retail Field Tool <paramref name="retailToolId"/> (<c>0..11</c>).
    /// </summary>
    public static int ResolveFieldToolSfxId(int retailToolId) => retailToolId switch
    {
        0 => 0x4011,      // Tindercrest cast/launch (0x133f94; impact 0x4013 at 0x13416c)
        1 => 0x4048,      // Galecrest activate (0x138888; wind burst 0x4014 at 0x134314)
        2 => 0x4011,      // Changecrest cast (0x134620; hit 0x4016 at 0x1347ac)
        3 => 0x4018,      // Boomerang throw/flight loop (0x1349dc; hit/impact 0x4019 at 0x135054)
        4 => 0x401C,      // Radar / Detector scan (0x135268; chest ping 0x401d at 0x135460)
        5 => 0x401E,      // Radical Sneakers / Accelerator dash start (0x135ad0; wall/target ram 0x4020 at 0x135be4)
        6 => 0x4021,      // Bomb place (0x135d7c; detonation/hit 0x4022 at 0x1362f4)
        7 => 0x00010144,  // Mighty Gloves shove (0x138a14; crate lift 0x403c/0x403d)
        8 => 0x4024,      // Grappling Hook fire (0x136868; anchor latch 0x4025 at 0x2303d4)
        9 => 0x4026,      // Freeze Ray (0x1371e8 / 0x137328)
        10 => 0x4029,     // Steady Doll deploy (0x1374f8; remote interact/recall 0x4047 at 0x137ab8/0x137be8)
        11 => 0x4045,     // Kramer Dolls (0x137eb4)
        _ => 0x401C,
    };

    /// <summary>
    /// Resolves the exact retail <c>SCUS_972.03 0x00133D80..0x00138C00</c> secondary hit, chest-ping, ram-impact,
    /// detonation, or remote-interact SFX ID for retail Field Tool <paramref name="retailToolId"/> (<c>0..11</c>).
    /// </summary>
    public static int ResolveFieldToolHitSfxId(int retailToolId) => retailToolId switch
    {
        0 => 0x4013,      // Tindercrest impact (0x13416c)
        1 => 0x4014,      // Galecrest wind burst (0x134314)
        2 => 0x4016,      // Changecrest hit/transform (0x1347ac)
        3 => 0x4019,      // Boomerang hit/impact (0x135054)
        4 => 0x401D,      // Radar / Detector chest detected ping (0x135460)
        5 => 0x4020,      // Radical Sneakers wall/target ram (0x135be4 / 0x135cd4)
        6 => 0x4022,      // Bomb blast/hit (0x1362f4)
        8 => GrappleHookLatchSfxId, // Grappling Hook anchor latch (0x4025 at 0x2303d4)
        10 => 0x4047,     // Steady Doll remote interact/recall (0x137ab8 / 0x137be8)
        _ => ResolveFieldToolSfxId(retailToolId),
    };

    /// <summary>
    /// Resolves the exact retail <c>BTL/BTLDMED.BIN</c> battle map ID for a Filgaia Overworld encounter per
    /// <c>SCUS_972.03 0x001F7AA4..0x001F7BC8</c> given <paramref name="transport"/> and the walkmesh collision
    /// triangle's terrain attribute word <paramref name="terrainAttr"/> (<c>0xFFFF</c> if unknown).
    /// </summary>
    public int ResolveOverworldBattleMap(Wild3Transport transport, ushort terrainAttr = 0xFFFF)
    {
        if (transport == Wild3Transport.Lombardia) return LombardiaBattleMapId;
        if (transport == Wild3Transport.Sandcraft) return SandcraftBattleMapId;
        int biome = terrainAttr == 0xFFFF ? 0 : Math.Clamp((terrainAttr & 0x003C) >> 2, 0, OverworldBiomeMapCount - 1);
        return transport == Wild3Transport.Horse
            ? OverworldHorseBattleMaps[biome]
            : OverworldFootBattleMaps[biome];
    }

    /// <summary>Sector table for the 3 battle animation archives in <c>BTL/BTLANM.BIN</c> (0=Foot, 1=Vehicle, 2=Horseback; <c>SCUS_972.03 0x00166194</c>).</summary>
    public const uint BattleAnimTableAddress = 0x002E8EE8;
    public const int BattleAnimSliceCount = 3;

    private readonly int[] _battleAnimSectors;

    /// <summary>The sectors <c>BTL/BTLANM.BIN</c> slice <paramref name="slice"/> (0=Foot, 1=Vehicle, 2=Horseback) occupies.</summary>
    public (int First, int End)? BattleAnimSectors(int slice) =>
        slice >= 0 && slice < BattleAnimSliceCount && _battleAnimSectors[slice + 1] > _battleAnimSectors[slice]
            ? (_battleAnimSectors[slice], _battleAnimSectors[slice + 1]) : null;

    private readonly int[] _battleMapSectors;

    /// <summary>The sectors battle map <paramref name="map"/> takes in <c>BTL/BTLDMED.BIN</c>, or null past the table.</summary>
    public (int First, int End)? BattleMapSectors(int map) =>
        map >= 0 && map < BattleMapCount && _battleMapSectors[map + 1] > _battleMapSectors[map]
            ? (_battleMapSectors[map], _battleMapSectors[map + 1]) : null;

    /// <summary>Retail 77-entry battle-map init/tick routine pointer table (<c>SCUS_972.03 0x002B2B50</c>).</summary>
    public const uint BattleMapRoutineTableAddress = 0x002B2B50;

    /// <summary>Retail 72-entry battle-map GS fog preset jump table (<c>SCUS_972.03 0x004D9F70</c>, handler <c>0x00170E70</c>).</summary>
    public const uint BattleMapFogJumpTableAddress = 0x004D9F70;
    public const int BattleMapFogPresetCount = 72;

    private readonly (uint Init, uint Tick)[] _battleMapRoutines;
    private readonly Wild3BattleMapFog[] _battleMapFogs;

    /// <summary>The retail (<c>Init</c>, <c>Tick</c>) routine addresses from <c>0x002B2B50</c> for battle map <paramref name="map"/> (<c>0..76</c>).</summary>
    public (uint Init, uint Tick) BattleMapRoutines(int map) =>
        map >= 0 && map < _battleMapRoutines.Length ? _battleMapRoutines[map] : (0u, 0u);

    /// <summary>
    /// The retail PS2 GS <c>FOGCOL</c> preset from <c>0x00170E70</c> / <c>0x004D9F70</c> for battle map
    /// <paramref name="map"/> (<c>0..71</c>), or <see cref="Wild3BattleMapFog.Disabled"/> when fog is off.
    /// </summary>
    public Wild3BattleMapFog BattleMapFog(int map) =>
        map >= 0 && map < _battleMapFogs.Length ? _battleMapFogs[map] : Wild3BattleMapFog.Disabled;

    public const uint FormationTableAddress = 0x0044E350;
    public const int FormationBytes = 26, FormationCount = 4096, FormationKinds = 6;

    private readonly byte[] _formations;

    /// <summary>
    /// A formation's level, its first byte below the top bit: the hideout's random formations are 2 and 3. The
    /// executable (0x18CF60) sets it against the Migrant Seals held, plus one and at most 20, to colour the "!".
    /// </summary>
    public int FormationLevel(int formation) =>
        formation >= 0 && formation < FormationCount ? _formations[formation * FormationBytes] & 0x7F : 0;

    /// <summary>
    /// The monsters a battle formation puts on the field, one entry per monster: Gob's Hideout's ambush (18) is two
    /// Gobs (98), as the longplay shows at 9:58, and the hideout's boss (35) one Hobgob Boss (102). A number past the
    /// table names no monster.
    /// </summary>
    public IReadOnlyList<int> FormationMonsters(int formation)
    {
        if (formation < 0 || formation >= FormationCount) return [];
        ReadOnlySpan<byte> record = _formations.AsSpan(formation * FormationBytes, FormationBytes);
        var monsters = new List<int>();
        for (int kind = 0; kind < FormationKinds; kind++)
        {
            int slot = BinaryPrimitives.ReadUInt16LittleEndian(record[(2 + kind * 2)..]);
            int monster = slot & 0x3FF;
            if (monster == 0) break;
            int count = (record[3 + kind * 2] >> 2) & 7;
            for (int copy = 0; copy < count; copy++) monsters.Add(monster);
        }
        return monsters;
    }

    /// <summary>
    /// Where each Drifter's level-by-level statistics are kept: 1600 bytes a Drifter (Virginia, Jet, Clive, Gallows),
    /// 16 a level for 100 levels, opening with the level's maximum HP. A new game (0x12F8E8) reads its maximum HP from
    /// here at the Drifter's starting level; the longplay's 31, 71, 153 and 117 are Virginia's at 1, Jet's at 3,
    /// Clive's at 5 and Gallows' at 3.
    /// </summary>
    public const uint DrifterStatsAddress = 0x004DBCC0;
    public const int DrifterCount = 4, DrifterStatLevels = 100, DrifterStatBytes = 16;

    /// <summary>Where each Drifter's starting level is kept, a byte each (0x12F6B0).</summary>
    public const uint DrifterStartLevelAddress = 0x004DB870;

    /// <summary>
    /// Where each Drifter's ARM's load is kept: from 0x4DD698, 320 bytes a Drifter, one 20-byte entry for each tune-up
    /// level, opening with its load (the tune-up screen reads it at 0x2934E4). The first entries are the longplay's
    /// opening 5, 4, 2 and 3.
    /// </summary>
    public const uint DrifterArmLoadAddress = 0x004DD698;

    /// <summary>The battle's cameras (0x468350): 128 eyes of three halfwords, then 128 targets 768 bytes on, in the battle's
    /// own space. A battle (0x16D598) points at this table and reads the entry its formation's byte 1 names, halved
    /// (0x1E71F8); 4,062 of the 4,096 formations name entry 0.
    /// </summary>
    public const uint BattleCameraAddress = 0x00468350;
    public const int BattleCameraCount = 128;

    /// <summary>The executable's battle action table (0x00468950): 1,024 records of 60 bytes each (61,440 bytes, running right up
    /// to the bitmap font at 0x00477950). Records 1–2 are ordinary attacks (power 2, kind 0), 10–21 are the 12 Guardian
    /// Summons (kind 3, FP 1–100), 25–72 are the 48 Arcana spells (kind 1), 94–105 are Sandcraft commands, and 110–117
    /// are Lombardia's actions.
    /// </summary>
    public const uint ActionTableAddress = 0x00468950;
    public const int ActionCount = 1024, ActionBytes = 60;

    /// <summary>
    /// The battle placement angle table at <c>0x002B4EA0</c> (0x1700F0): four rows of four floats (radians) for 1 to 4
    /// slots on the circle of radius 270 (<c>0x43870000</c>): [0], [-0.3, 0.3], [-0.6, 0, 0.6], [-0.6, -0.2, 0.2, 0.6].
    /// </summary>
    public const uint BattleAngleTableAddress = 0x002B4EA0;
    public const int BattleAngleRows = 4, BattleAngleCols = 4;

    /// <summary>The 4x4 float angle table (radians) read from <see cref="BattleAngleTableAddress"/>.</summary>
    public IReadOnlyList<IReadOnlyList<float>> BattlePlacementAngles { get; }

    /// <summary>All 1,024 retail battle action records read from <see cref="ActionTableAddress"/>.</summary>
    public IReadOnlyList<Wild3ActionRecord> Actions { get; }

    /// <summary>Returns action record <paramref name="id"/> (0..1023), or null when out of range.</summary>
    public Wild3ActionRecord? Action(int id) => id >= 0 && id < Actions.Count ? Actions[id] : null;

    /// <summary>Each battle camera's eye and target, in the battle's own space (y down).</summary>
    public IReadOnlyList<(int EyeX, int EyeY, int EyeZ, int AtX, int AtY, int AtZ)> BattleCameras { get; }

    /// <summary>The battle camera a formation names: its byte 1, halved.</summary>
    public int FormationCamera(int formation) =>
        formation >= 0 && formation < FormationCount ? _formations[formation * FormationBytes + 1] >> 1 : 0;

    /// <summary>Whether the formation's byte 1 bit 0 blocks escape (0x209814): true for bosses such as 35, 36, 37.</summary>
    public bool FormationEscapeBlocked(int formation) =>
        formation >= 0 && formation < FormationCount && (_formations[formation * FormationBytes + 1] & 1) != 0;

    /// <summary>Whether the formation's byte 0 top bit (0x80) marks a boss/scripted formation (e.g. 35, 36, 37).</summary>
    public bool FormationIsBoss(int formation) =>
        formation >= 0 && formation < FormationCount && (_formations[formation * FormationBytes] & 0x80) != 0;

    /// <summary>
    /// Retail battle treasure chest trap bitmask (<c>SCUS_972.03 0x002328CC..0x002328EC</c>):
    /// 6-bit value packed in top 3 bits of formation bytes +3 and +5 (<c>(b[3] >> 5) | ((b[5] >> 5) &lt;&lt; 3)</c>).
    /// </summary>
    public int FormationChestTrapMask(int formation)
    {
        if (formation < 0 || formation >= FormationCount) return 0;
        int off = formation * FormationBytes;
        return ((_formations[off + 3] >> 5) & 7) | (((_formations[off + 5] >> 5) & 7) << 3);
    }

    /// <summary>
    /// Retail battle treasure chest trap chance percentage (<c>SCUS_972.03 0x002334A4..0x002334C4</c>):
    /// top 3 bits of formation byte +7 multiplied by 25 (<c>0..175%</c>).
    /// </summary>
    public int FormationChestTrapRate(int formation)
    {
        if (formation < 0 || formation >= FormationCount) return 0;
        return ((_formations[formation * FormationBytes + 7] >> 5) & 7) * 25;
    }

    /// <summary>
    /// Retail battle combat mode (<c>SCUS_972.03 0x001656A0</c>): top 3 bits of formation byte <c>+9</c>
    /// (<c>0=Foot</c>, <c>1=Sandcraft</c>, <c>2=Lombardia</c>, <c>3=Horseback</c>).
    /// </summary>
    public Wild3FormationCombatMode FormationCombatMode(int formation)
    {
        if (formation < 0 || formation >= FormationCount) return Wild3FormationCombatMode.Foot;
        int raw = (_formations[formation * FormationBytes + 9] >> 5) & 7;
        return raw is >= 1 and <= 3 ? (Wild3FormationCombatMode)raw : Wild3FormationCombatMode.Foot;
    }

    /// <summary>
    /// Whether the formation sets retail <c>BattleModeFlags |= 0x1</c> (<c>SCUS_972.03 0x0016561C</c>, bit 0 of
    /// <c>(b[11] &gt;&gt; 5)</c>: <c>F#32</c> Opening Train, <c>F#33</c>, <c>F#37</c>, <c>F#99</c>), using fixed
    /// corridor spacing and suppressing post-battle treasure chest spawns (<c>0x00233624</c>).
    /// </summary>
    public bool FormationLinearCorridor(int formation) =>
        formation >= 0 && formation < FormationCount && (((_formations[formation * FormationBytes + 11] >> 5) & 1) != 0);

    /// <summary>
    /// Whether the formation sets retail <c>*(short*)0x00576E4C = 255</c> (<c>SCUS_972.03 0x00165600</c>, bit 1 of
    /// <c>(b[11] &gt;&gt; 5)</c>: <c>F#32</c> Opening Train, <c>F#1100</c>, <c>F#1101</c>, <c>F#1102</c>), skipping
    /// the standard shatter battle transition (<c>0x00277150</c>).
    /// </summary>
    public bool FormationSkipsBattleTransition(int formation) =>
        formation >= 0 && formation < FormationCount && (((_formations[formation * FormationBytes + 11] >> 5) & 2) != 0);

    /// <summary>
    /// Whether the formation is blocked during mounted Horseback Filgaia encounters (<c>SCUS_972.03 0x001F7A8C</c>,
    /// bit 0 of <c>(b[13] &gt;&gt; 5)</c>: 25 formations <c>F#727..F#996</c>) and replaced by slot 0 of the encounter pool.
    /// </summary>
    public bool FormationBlockedOnHorseback(int formation) =>
        formation >= 0 && formation < FormationCount && (((_formations[formation * FormationBytes + 13] >> 5) & 1) != 0);

    /// <summary>
    /// Applies the retail Filgaia Overworld mounted-Horseback encounter filter (<c>SCUS_972.03 0x001F7A40..0x001F7AA8</c>):
    /// when riding a <see cref="Wild3Transport.Horse"/> and <paramref name="drawnFormation"/> has
    /// <see cref="FormationBlockedOnHorseback"/> set, substitutes <paramref name="slot0Formation"/>.
    /// </summary>
    public int ResolveOverworldDrawnFormation(int drawnFormation, int slot0Formation, Wild3Transport transport) =>
        transport == Wild3Transport.Horse && FormationBlockedOnHorseback(drawnFormation) ? slot0Formation : drawnFormation;
    public const int DrifterArmBytes = 320;
    public const uint ArmTuneUpTableAddress = 0x004DD690;
    public const int ArmTuneUpLevels = 16;
    public const int ArmTuneUpEntryBytes = 20;
    public const uint MediumStatTableAddress = 0x004DD5C0;
    public const int MediumStatCount = 26;
    public const int MediumStatEntryBytes = 8;
    /// <summary>Retail 12-Medium x 3-innate Personal Skill ID table (<c>SCUS_972.03 0x002B4630</c>, copied at <c>0x0012FA94..0x0012FAE4</c>).</summary>
    public const uint MediumInnatePersonalSkillTableAddress = 0x002B4630;
    public const int MediumInnatePersonalSkillMediumCount = 12;
    public const int MediumInnatePersonalSkillSlots = 3;
    public const uint ItemTableAddress = 0x002E7A88;
    public const int ItemRecordCount = 256;
    public const int ItemRecordBytes = 16;
    public const uint PersonalSkillTableAddress = 0x004DDBF0;
    public const int PersonalSkillCount = 60;
    public const int PersonalSkillBytes = 4;
    public const uint MediumArcanaFpTableAddress = 0x004DDB90;
    public const int MediumArcanaMediumCount = 12;
    public const int MediumArcanaSlots = 4;
    public const uint SandcraftPartTableAddress = 0x002E8A88;
    public const uint SandcraftNameTableAddress = 0x002D7D74;
    public const uint SandcraftDescTableAddress = 0x002D8020;
    public const int SandcraftPartCount = 40;
    public const int SandcraftPartBytes = 20;
    /// <summary>Retail 20-row Lombardia combat stat override table (<c>SCUS_972.03 0x002E8DA8</c>, indexed by <c>EffectiveMigrantLevel - 1</c> at <c>0x0018DD08</c>).</summary>
    public const uint LombardiaStatTableAddress = 0x002E8DA8;
    public const int LombardiaStatRowCount = 20;
    public const int LombardiaStatRowBytes = 8;
    public const uint FilgaiaLocationTableAddress = 0x002D7158;
    public const int FilgaiaLocationCount = 102;
    public const uint FieldToolNameTableAddress = 0x002D6478;
    public const uint FieldToolDescTableAddress = 0x002D6534;
    public const int FieldToolCount = 12;
    public const uint WorldMapDirectoryAddress = 0x002F0860;
    public const int WorldMapDirectoryEntryBytes = 8;

    /// <summary>
    /// The retail disc's own folder table (<c>SCUS_972.03 0x002B4820</c>): the six folders the
    /// disc holds, each a pointer to its name.
    /// </summary>
    /// <remarks>
    /// The retail reads the disc's files through these folders and their extensions
    /// (<c>0x002B485C</c>: <c>.exe</c>, <c>.bin</c>, <c>.dat</c>, <c>.pss</c> and <c>.ovr</c>).  There
    /// is no picture folder among them: the retail's picture container is the disc's root
    /// <c>SShd</c> file, which the retail reads straight from the disc.  The earlier note that
    /// the container was the disc's <c>/icon.sys</c> was wrong -- <c>/icon.sys</c> and
    /// <c>/wa3icon.ico</c> are the retail's memory card save paths.
    /// </remarks>
    public const uint DiscFolderTableAddress = 0x002B4820;
    public const int DiscFolderCount = 6;

    /// <summary>The retail disc's own folder table, decoded from <see cref="DiscFolderTableAddress"/>.</summary>
    public IReadOnlyList<string> DiscFolders { get; }

    /// <summary>All 12 retail Field Tool names decoded from <c>SCUS_972.03 0x002D6478</c> (Virginia 0..2, Jet 3..5, Clive 6..8, Gallows 9..11).</summary>
    public IReadOnlyList<string> FieldToolNames { get; }

    /// <summary>All 12 retail Field Tool descriptions decoded from <c>SCUS_972.03 0x002D6534</c>, aligned 1-to-1 with <see cref="FieldToolNames"/>.</summary>
    public IReadOnlyList<string> FieldToolDescriptions { get; }

    /// <summary>All 88 retail Filgaia World Map locations decoded from <c>SCUS_972.03 0x002F0860</c> across 4 categories.</summary>
    public IReadOnlyList<Wild3WorldMapEntry> WorldMapDirectory { get; }
    public const uint TrainFareTableAddress = 0x002F2130;
    public const uint TrainFlagTableAddress = 0x002F21C0;
    public const uint TrainCoordTableAddress = 0x002F21E0;
    public const int TrainStationCount = 6;
    public const int TrainLocationNameBase = 53;
    public const uint TeleportOrbTableAddress = 0x002EF6D0;
    public const uint WarpStarTableAddress = 0x002EF720;

    /// <summary>
    /// All 40 retail Sandcraft parts decoded from <c>0x002E8A88</c> with names (<c>0x002D7D74</c>) and descriptions
    /// (<c>0x002D8020</c>): 0..7 Main Cannons, 8..15 Harpoons, 16..23 Armor Frames, 24..31 Engines, 32..39 Shells.
    /// </summary>
    public IReadOnlyList<Wild3SandcraftPartRecord> SandcraftParts { get; }

    /// <summary>All 20 retail Lombardia combat stat rows decoded from <c>SCUS_972.03 0x002E8DA8</c> (Migrant Level 1..20: DEF 302..432, MGR 266..382, RFX 326..466).</summary>
    public IReadOnlyList<Wild3LombardiaMigrantStatRow> LombardiaMigrantStats { get; }

    /// <summary>All 102 retail Filgaia location names decoded from the pointer table at <c>0x002D7158</c>.</summary>
    public IReadOnlyList<string> FilgaiaLocations { get; }

    /// <summary>
    /// All 6 stations of the Filgaia Train Network decoded from <c>0x002F2130</c> (6x6 fare matrix),
    /// <c>0x002F21C0</c> (unlock flags), and <c>0x002F21E0</c> (overworld coordinates).
    /// </summary>
    public IReadOnlyList<Wild3TrainStationRecord> TrainStations { get; }

    /// <summary>All 18 static Filgaia town/station/facility destinations for <c>#28 Teleport Orb</c> decoded from <c>SCUS_972.03 0x002EF6D0</c>.</summary>
    public IReadOnlyList<Wild3TeleportOrbDestination> TeleportOrbDestinations { get; }

    /// <summary>All 6 Filgaia Train Station destinations for <c>#106 Warp Star</c> decoded from <c>SCUS_972.03 0x002EF720</c> (<c>loc 11..16</c>, <c>str 53..58</c>).</summary>
    public IReadOnlyList<Wild3TeleportOrbDestination> WarpStarDestinations { get; }

    /// <summary>
    /// Retail Filgaia Train fare between <paramref name="fromStation"/> and <paramref name="toStation"/>
    /// (<c>SCUS_972.03 0x0029E69C..0x0029E6D0</c>): reads <c>0x002F2130[from][to]</c> and passes it through
    /// <see cref="EffectiveBuyPrice"/> (50% discount when item <c>#154</c> is held). Returns 0 if invalid or same station.
    /// </summary>
    public int TrainFare(int fromStation, int toStation, bool hasDiscountItem = false)
    {
        if (fromStation < 0 || fromStation >= TrainStations.Count || toStation < 0 || toStation >= TrainStationCount)
            return 0;
        int raw = TrainStations[fromStation].Fares[toStation];
        return raw <= 0 ? 0 : EffectiveBuyPrice(raw, hasDiscountItem);
    }
    public const uint SecretGardenThresholdTableAddress = 0x002F0EF0;
    public const int SecretGardenTierCount = 3;
    public const int SecretGardenStageSteps = 4;

    /// <summary>
    /// Retail Secret Garden growth-stage thresholds (<c>SCUS_972.03 0x002F0EF0</c>, read by <c>0x00271150</c>):
    /// 3 tiers (25 / 50 / 100 battles) x 4 progress thresholds ([6,12,17,25], [12,24,36,50], [25,50,75,100]).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<byte>> SecretGardenThresholds { get; }

    /// <summary>
    /// All 12 Guardian Mediums' 4-Arcana FP cost pairs from <c>0x004DDB90</c> (12 Mediums x 4 slots x 2 bytes,
    /// ordered Grudiev..Luceid, matching action records <c>#25..#72</c>).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<(byte FpMin, byte FpMax)>> MediumArcanaFpTable { get; }

    /// <summary>
    /// All 256 retail 16-byte item records from <c>0x002E7A88</c> (<c>0x2986FC</c>).
    /// </summary>
    public IReadOnlyList<Wild3ItemRecord> ItemRecords { get; }

    /// <summary>
    /// All 60 retail 4-byte Personal Skill records from <c>0x004DDBF0</c> (<c>0x18ED30</c>), including skill 53
    /// (<c>0x35</c>, Initiative: cost 3, maxRank 1, gear 85).
    /// </summary>
    public IReadOnlyList<Wild3PersonalSkillRecord> PersonalSkills { get; }

    /// <summary>
    /// Retail shop buy price (<c>0x298728</c> + <c>0x18CF00</c>): takes <c>|Price|</c>, caps at 9,999,999, and halves
    /// when item <c>0x9A</c> is held.
    /// </summary>
    public static int EffectiveBuyPrice(int rawPrice, bool hasDiscountItem = false)
    {
        int p = Math.Min(9_999_999, Math.Abs(rawPrice));
        return hasDiscountItem ? p / 2 : p;
    }

    /// <summary>
    /// Retail ARM Meister upgrade Gella cost (<c>SCUS_972.03 0x00291DE0..0x0029209C</c>):
    /// multiplies the 16-bit table cost from <c>0x004DD690</c> by 10 and applies <see cref="EffectiveBuyPrice"/>
    /// (50% discount when item <c>#154</c> is held).
    /// </summary>
    public static int RetailArmUpgradeCost(ushort tableCost, bool hasDiscountItem = false) =>
        EffectiveBuyPrice(tableCost * 10, hasDiscountItem);

    /// <summary>
    /// All 4 Drifters' 16-level ARM tune-up tables from <c>0x004DD690</c> (<c>0x2934E4</c>): level 0 holds each
    /// Drifter's base ARM stats at 0 Gella; levels 1..15 hold tuned SHT, HIT, BLT, CRT, and WGT stats and costs.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Wild3ArmTuneUpEntry>> ArmTuneUpTable { get; }

    /// <summary>
    /// Guardian Medium percentage stat bonuses from <c>0x004DD5C0</c> (<c>0x18D540</c>): entries 0..11 are the 12
    /// Mediums (Grudiev, Schturdark, Moor Gault, Fengalon, Celesdue/Lolithia, Stare Roe/Flash, Chapapanga, Dan Dairam,
    /// Raftina, Justine, Zephyr, Luceid per <c>0x002E20D0</c>), and entries 13..24 are the upgraded tier (<c>+13</c> at <c>0x18D634</c>).
    /// </summary>
    public IReadOnlyList<Wild3MediumStatPercent> MediumStatBonuses { get; }

    /// <summary>
    /// Retail 12 Guardian Mediums' 3 innate Personal Skill IDs (<c>0..59</c>) decoded from <c>SCUS_972.03 0x002B4630</c>
    /// (indexed by retail Medium table index <c>0..11</c>: Grudiev, Schturdark, Moor Gault, Fengalon, Celesdue, Stare Roe,
    /// Chapapanga, Dan Dairam, Raftina, Justine, Zephyr, Luceid).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<int>> MediumInnatePersonalSkills { get; }

    /// <summary>Each Drifter's ARM load before any tune-up.</summary>
    public IReadOnlyList<int> DrifterArmLoads { get; }

    /// <summary>
    /// Each Drifter's ARM power and aim before any tune-up, 8 and 4 bytes ahead of the load (0x4DD690, 0x4DD694); a new
    /// game (0x12FA24) sets them at the member's 380 and 382, which the status window adds to ATT and AIM.
    /// </summary>
    public IReadOnlyList<(int Power, int Aim)> DrifterArms { get; }

    /// <summary>Each Drifter's statistics at each level from 1 to 100.</summary>
    public IReadOnlyList<IReadOnlyList<Wild3DrifterStats>> DrifterStatsByLevel { get; }

    /// <summary>The level each Drifter begins the game at: 1, 3, 5 and 3.</summary>
    public IReadOnlyList<int> DrifterStartLevels { get; }

    /// <summary>Where the table of experience is kept, and how many levels it reaches.</summary>
    /// <summary>
    /// Retail scripted PSS movie name table (<c>SCUS_972.03 0x002B498C</c>, CD entries <c>19..35</c>: 17 entries x 12 bytes).
    /// Entry <c>18</c> (<c>V[0] = 81</c>, <c>0x002B4980</c>) is <c>WA3BGM.DAT</c>; playable <c>.PSS</c> movies begin at
    /// <c>V[0] = 82</c> (<c>OPEN01.PSS</c>) through <c>V[0] = 98</c> (<c>END001.PSS</c>), matching <c>0x00146F54</c>,
    /// <c>0x001B40D8</c>, <c>0x0028D510</c>, and <c>0x0028D610</c>.
    /// </summary>
    public const uint MovieTableAddress = 0x002B498C;
    public const int MovieTableCount = 17;
    public const int MovieTableStride = 12;
    public const int ScriptMovieBaseIndex = 82;

    /// <summary>All 17 retail PSS movie base names decoded from <c>0x002B498C</c> (<c>open01..open12</c>, <c>stop01..stop04</c>, <c>end001</c>).</summary>
    public IReadOnlyList<string> ScriptMovies { get; }

    /// <summary>Returns the uppercase <c>.PSS</c> filename (e.g. <c>OPEN01.PSS</c>, <c>STOP01.PSS</c>, <c>END001.PSS</c>) for Hook 2103/2114 <paramref name="hookV0"/> (82..98), or null.</summary>
    public string? ScriptMovieFileName(int hookV0)
    {
        int idx = hookV0 - ScriptMovieBaseIndex;
        if (idx < 0 || idx >= ScriptMovies.Count || string.IsNullOrEmpty(ScriptMovies[idx])) return null;
        return $"{ScriptMovies[idx].ToUpperInvariant()}.PSS";
    }

    /// <summary>Retail Town Item Shop stock table (<c>-1</c>-terminated <c>int16</c> item IDs, read by <c>0x2987D0</c>).</summary>
    public const uint RetailItemShopTableAddress = 0x002F1FF0;

    /// <summary>Retail Black Market stock table (<c>-1</c>-terminated <c>int16</c> item IDs, read by <c>0x298B38</c>).</summary>
    public const uint RetailBlackMarketTableAddress = 0x002F2010;

    /// <summary>Retail Town Item Shop item IDs decoded directly from <c>SCUS_972.03 0x002F1FF0</c> (11 entries).</summary>
    public IReadOnlyList<int> RetailItemShopIds { get; }

    /// <summary>Retail Black Market item IDs decoded directly from <c>SCUS_972.03 0x002F2010</c> (25 entries).</summary>
    public IReadOnlyList<int> RetailBlackMarketIds { get; }

    public const uint ExperienceTableAddress = 0x004DBB34;
    public const int ExperienceLevels = 99;

    /// <summary>
    /// The experience a party member must have gathered in all to reach each level from 2 to 100: entry n is the total
    /// for level n + 2. It opens 7, 26, 63 (level + 1, cubed, less one) and ends at 9,999,999; the longplay's Virginia
    /// shows NXT 3 after 4 EXP at level 1.
    /// </summary>
    public IReadOnlyList<int> ExperienceTable { get; }

    /// <summary>
    /// Where each stage's own region begins in the stage region file, in the order the executable's table names them.
    /// The table is indexed by the stage's kind, and each word is a sector number.
    /// </summary>
    public IReadOnlyList<uint> StageRegions { get; }

    /// <summary>
    /// Where each stage's own image begins in the event data file, in the order of the stage modules. The table is
    /// indexed by the stage module's own index, and each word is a sector of the event data file.
    /// <para>
    /// The event data file holds one image for every stage: the world map's image, every town's, every dungeon's and
    /// every event scene's. The retail loads the image of the stage it is running at 0x00700000, so the addresses
    /// inside an image are written against that address.
    /// </para>
    /// </summary>
    public IReadOnlyList<uint> StageImages { get; }

    /// <summary>
    /// The changes of stage the executable's own code states: the stages it changes to and the map slices they stand
    /// in, read out of the executable's own code.
    /// <para>
    /// The executable states two stages of its own: the stage the title screen runs behind itself, which is the
    /// attract stage the module 71, <c>t99.bin</c>, in the map's slice 904, and the stage a new game begins in, which
    /// is the stage module 18, <c>d50.bin</c>, in the map's slice 905.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3StageChange> StageChanges { get; }

    /// <summary>
    /// The stage a new game begins in, as the retail's own code states it: the stage module and the map slice the
    /// retail's "start a new game" screen changes to.
    /// <para>
    /// The retail states the pair in two places, and both say the same thing: where its "start a new game" screen
    /// begins the game, and where its title menu chooses a new game from it.
    /// </para>
    /// </summary>
    public Wild3StageSlot NewGameStage { get; }

    public Wild3Executable(byte[] bytes)
    {
        _bytes = bytes;
        Words = new GameStrings(ReadWords(bytes));
        BootLogo = BootLogo.Read(bytes);
        MapSlices = ReadMapSlices(bytes);
        int experience = OffsetOf(ExperienceTableAddress);
        if (experience < 0 || experience + ExperienceLevels * 4 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the table of experience.");
        var levels = new int[ExperienceLevels];
        for (int index = 0; index < ExperienceLevels; index++)
            levels[index] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(experience + index * 4, 4));
        ExperienceTable = levels;
        int stats = OffsetOf(DrifterStatsAddress), starts = OffsetOf(DrifterStartLevelAddress);
        if (stats < 0 || stats + DrifterCount * DrifterStatLevels * DrifterStatBytes > bytes.Length || starts < 0 || starts + DrifterCount > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Drifters' statistics.");
        var statsByLevel = new IReadOnlyList<Wild3DrifterStats>[DrifterCount];
        var startLevels = new int[DrifterCount];
        for (int drifter = 0; drifter < DrifterCount; drifter++)
        {
            var rows = new Wild3DrifterStats[DrifterStatLevels];
            for (int level = 0; level < DrifterStatLevels; level++)
            {
                int row = stats + (drifter * DrifterStatLevels + level) * DrifterStatBytes;
                var at = new short[8];
                for (int column = 0; column < at.Length; column++)
                    at[column] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(row + column * 2, 2));
                rows[level] = new Wild3DrifterStats(at[0], at[1], at[2], at[3], at[4], at[5], at[6], at[7]);
            }
            statsByLevel[drifter] = rows;
            startLevels[drifter] = bytes[starts + drifter];
        }
        DrifterStatsByLevel = statsByLevel;
        DrifterStartLevels = startLevels;
        int arms = OffsetOf(DrifterArmLoadAddress);
        if (arms < 0 || arms + DrifterCount * DrifterArmBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Drifters' ARMs.");
        var loads = new int[DrifterCount];
        for (int drifter = 0; drifter < DrifterCount; drifter++)
            loads[drifter] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(arms + drifter * DrifterArmBytes, 2));
        DrifterArmLoads = loads;
        var armStats = new (int, int)[DrifterCount];
        for (int drifter = 0; drifter < DrifterCount; drifter++)
            armStats[drifter] = (
                BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(arms - 8 + drifter * DrifterArmBytes, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(arms - 4 + drifter * DrifterArmBytes, 2)));
        DrifterArms = armStats;
        int cameras = OffsetOf(BattleCameraAddress);
        var cameraList = new (int, int, int, int, int, int)[BattleCameraCount];
        for (int k = 0; k < BattleCameraCount; k++)
        {
            short At(int offset) => BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(cameras + offset, 2));
            cameraList[k] = (At(k * 6), At(k * 6 + 2), At(k * 6 + 4), At(768 + k * 6), At(770 + k * 6), At(772 + k * 6));
        }
        BattleCameras = cameraList;
        int actions = OffsetOf(ActionTableAddress);
        if (actions < 0 || actions + ActionCount * ActionBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the battle action table.");
        var actionList = new Wild3ActionRecord[ActionCount];
        for (int a = 0; a < ActionCount; a++)
        {
            ReadOnlySpan<byte> rec = bytes.AsSpan(actions + a * ActionBytes, ActionBytes);
            actionList[a] = new Wild3ActionRecord(
                BinaryPrimitives.ReadUInt16LittleEndian(rec[0..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[2..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[6..]),
                rec[8],
                rec[9],
                BinaryPrimitives.ReadUInt16LittleEndian(rec[12..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[28..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[40..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[10..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[16..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[18..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[20..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[22..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[30..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[44..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[46..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[48..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[42..]) != 0);
        }
        Actions = actionList;
        int angleTable = OffsetOf(BattleAngleTableAddress);
        if (angleTable < 0 || angleTable + BattleAngleRows * BattleAngleCols * 4 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the battle placement angle table.");
        var angleRows = new IReadOnlyList<float>[BattleAngleRows];
        for (int r = 0; r < BattleAngleRows; r++)
        {
            var cols = new float[BattleAngleCols];
            for (int c = 0; c < BattleAngleCols; c++)
                cols[c] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(angleTable + (r * BattleAngleCols + c) * 4, 4));
            angleRows[r] = cols;
        }
        BattlePlacementAngles = angleRows;
        int armTable = OffsetOf(ArmTuneUpTableAddress);
        if (armTable < 0 || armTable + 4 * DrifterArmBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the ARM tune-up table.");
        var armTables = new IReadOnlyList<Wild3ArmTuneUpEntry>[4];
        for (int d = 0; d < 4; d++)
        {
            var armLevels = new Wild3ArmTuneUpEntry[ArmTuneUpLevels];
            for (int lv = 0; lv < ArmTuneUpLevels; lv++)
            {
                ReadOnlySpan<byte> e = bytes.AsSpan(armTable + d * DrifterArmBytes + lv * ArmTuneUpEntryBytes, ArmTuneUpEntryBytes);
                armLevels[lv] = new Wild3ArmTuneUpEntry(
                    BinaryPrimitives.ReadUInt16LittleEndian(e[0..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[2..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[4..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[6..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[8..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[10..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[12..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[14..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[16..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(e[18..]));
            }
            armTables[d] = armLevels;
        }
        ArmTuneUpTable = armTables;
        int medStatTable = OffsetOf(MediumStatTableAddress);
        if (medStatTable < 0 || medStatTable + MediumStatCount * MediumStatEntryBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Guardian Medium stat table.");
        var medStats = new Wild3MediumStatPercent[MediumStatCount];
        for (int m = 0; m < MediumStatCount; m++)
        {
            ReadOnlySpan<byte> ms = bytes.AsSpan(medStatTable + m * MediumStatEntryBytes, MediumStatEntryBytes);
            medStats[m] = new Wild3MediumStatPercent(
                (sbyte)ms[0], (sbyte)ms[1], (sbyte)ms[2], (sbyte)ms[3],
                (sbyte)ms[4], (sbyte)ms[5], (sbyte)ms[6], (sbyte)ms[7]);
        }
        MediumStatBonuses = medStats;
        int innatePsTable = OffsetOf(MediumInnatePersonalSkillTableAddress);
        if (innatePsTable < 0 || innatePsTable + MediumInnatePersonalSkillMediumCount * MediumInnatePersonalSkillSlots > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Guardian Medium innate Personal Skill table.");
        var innatePs = new int[MediumInnatePersonalSkillMediumCount][];
        for (int m = 0; m < MediumInnatePersonalSkillMediumCount; m++)
        {
            int o = innatePsTable + m * MediumInnatePersonalSkillSlots;
            innatePs[m] = [(sbyte)bytes[o], (sbyte)bytes[o + 1], (sbyte)bytes[o + 2]];
        }
        MediumInnatePersonalSkills = innatePs;
        int itemTable = OffsetOf(ItemTableAddress);
        if (itemTable < 0 || itemTable + ItemRecordCount * ItemRecordBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the retail item table.");
        var itemRecs = new Wild3ItemRecord[ItemRecordCount];
        for (int it = 0; it < ItemRecordCount; it++)
        {
            ReadOnlySpan<byte> ir = bytes.AsSpan(itemTable + it * ItemRecordBytes, ItemRecordBytes);
            itemRecs[it] = new Wild3ItemRecord(
                ir[0], ir[1],
                BinaryPrimitives.ReadUInt16LittleEndian(ir[2..]),
                BinaryPrimitives.ReadInt32LittleEndian(ir[4..]),
                BinaryPrimitives.ReadUInt32LittleEndian(ir[8..]),
                BinaryPrimitives.ReadUInt32LittleEndian(ir[12..]));
        }
        ItemRecords = itemRecs;
        int psTable = OffsetOf(PersonalSkillTableAddress);
        if (psTable < 0 || psTable + PersonalSkillCount * PersonalSkillBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Personal Skills table.");
        var psRecs = new Wild3PersonalSkillRecord[PersonalSkillCount];
        for (int ps = 0; ps < PersonalSkillCount; ps++)
        {
            ReadOnlySpan<byte> pr = bytes.AsSpan(psTable + ps * PersonalSkillBytes, PersonalSkillBytes);
            psRecs[ps] = new Wild3PersonalSkillRecord(pr[0], pr[1], pr[2], pr[3]);
        }
        PersonalSkills = psRecs;
        int medFpTable = OffsetOf(MediumArcanaFpTableAddress);
        if (medFpTable < 0 || medFpTable + MediumArcanaMediumCount * MediumArcanaSlots * 2 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Guardian Medium Arcana FP table.");
        var medFpRows = new IReadOnlyList<(byte FpMin, byte FpMax)>[MediumArcanaMediumCount];
        for (int m = 0; m < MediumArcanaMediumCount; m++)
        {
            var slots = new (byte FpMin, byte FpMax)[MediumArcanaSlots];
            for (int s = 0; s < MediumArcanaSlots; s++)
            {
                int off = medFpTable + (m * MediumArcanaSlots + s) * 2;
                slots[s] = (bytes[off], bytes[off + 1]);
            }
            medFpRows[m] = slots;
        }
        MediumArcanaFpTable = medFpRows;
        SandcraftParts = ReadSandcraftParts(bytes);
        LombardiaMigrantStats = ReadLombardiaMigrantStats(bytes);
        FilgaiaLocations = ReadPointerStringTable(bytes, FilgaiaLocationTableAddress, FilgaiaLocationCount, "Filgaia locations");
        FieldToolNames = ReadPointerStringTable(bytes, FieldToolNameTableAddress, FieldToolCount, "field tool names");
        FieldToolDescriptions = ReadPointerStringTable(bytes, FieldToolDescTableAddress, FieldToolCount, "field tool descriptions");
        WorldMapDirectory = ReadWorldMapDirectory(bytes, FilgaiaLocations);
        TrainStations = ReadTrainStations(bytes, FilgaiaLocations);
        TeleportOrbDestinations = ReadFastTravelTable(bytes, TeleportOrbTableAddress, FilgaiaLocations, WorldMapDirectory);
        WarpStarDestinations = ReadFastTravelTable(bytes, WarpStarTableAddress, FilgaiaLocations, WorldMapDirectory);
        int sgTable = OffsetOf(SecretGardenThresholdTableAddress);
        if (sgTable < 0 || sgTable + SecretGardenTierCount * SecretGardenStageSteps > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Secret Garden threshold table.");
        var sgRows = new IReadOnlyList<byte>[SecretGardenTierCount];
        for (int t = 0; t < SecretGardenTierCount; t++)
        {
            var row = new byte[SecretGardenStageSteps];
            for (int st = 0; st < SecretGardenStageSteps; st++)
                row[st] = bytes[sgTable + t * SecretGardenStageSteps + st];
            sgRows[t] = row;
        }
        SecretGardenThresholds = sgRows;
        int icons = OffsetOf(IconSheetAddress);
        if (icons < 0 || icons + IconCount * IconWidth * IconHeight > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the interface's icons.");
        _icons = bytes.AsSpan(icons, IconCount * IconWidth * IconHeight).ToArray();
        int commandIcons = OffsetOf(CommandIconAddress);
        if (commandIcons < 0 || commandIcons + CommandIconCount * CommandIconSize * CommandIconSize > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the battle's command icons.");
        _commandIcons = bytes.AsSpan(commandIcons, CommandIconCount * CommandIconSize * CommandIconSize).ToArray();
        int campTabIcons = OffsetOf(CampTabIconAddress);
        if (campTabIcons < 0 || campTabIcons + CampTabIconCount * CampTabIconSize * CampTabIconSize > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the camp menu's tab icons.");
        _campTabIcons = bytes.AsSpan(campTabIcons, CampTabIconCount * CampTabIconSize * CampTabIconSize).ToArray();
        int battleObjects = OffsetOf(BattleObjectTableAddress);
        if (battleObjects < 0 || battleObjects + BattleObjectCount * 4 > bytes.Length)
            throw new InvalidDataException("The executable holds no battle object sector table.");
        _battleObjectSectors = new int[BattleObjectCount];
        for (int obj = 0; obj < BattleObjectCount; obj++)
            _battleObjectSectors[obj] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(battleObjects + obj * 4));
        int battleAnims = OffsetOf(BattleAnimTableAddress);
        if (battleAnims < 0 || battleAnims + (BattleAnimSliceCount + 1) * 4 > bytes.Length)
            throw new InvalidDataException("The executable holds no battle animation slice table.");
        _battleAnimSectors = new int[BattleAnimSliceCount + 1];
        for (int s = 0; s <= BattleAnimSliceCount; s++)
            _battleAnimSectors[s] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(battleAnims + s * 4));
        int battleMaps = OffsetOf(BattleMapTableAddress);
        if (battleMaps < 0 || battleMaps + (BattleMapCount + 1) * 4 > bytes.Length)
            throw new InvalidDataException("The executable holds no battle map table.");
        _battleMapSectors = new int[BattleMapCount + 1];
        for (int map = 0; map <= BattleMapCount; map++)
            _battleMapSectors[map] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(battleMaps + map * 4));
        _battleMapRoutines = new (uint Init, uint Tick)[BattleMapCount];
        int battleRoutinesOff = OffsetOf(BattleMapRoutineTableAddress);
        if (battleRoutinesOff >= 0 && battleRoutinesOff + BattleMapCount * 8 <= bytes.Length)
        {
            for (int map = 0; map < BattleMapCount; map++)
            {
                _battleMapRoutines[map] = (
                    BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(battleRoutinesOff + map * 8, 4)),
                    BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(battleRoutinesOff + map * 8 + 4, 4)));
            }
        }
        _battleMapFogs = new Wild3BattleMapFog[BattleMapFogPresetCount];
        int fogJumpOff = OffsetOf(BattleMapFogJumpTableAddress);
        if (fogJumpOff >= 0 && fogJumpOff + BattleMapFogPresetCount * 4 <= bytes.Length)
        {
            for (int map = 0; map < BattleMapFogPresetCount; map++)
                _battleMapFogs[map] = DecodeBattleMapFogCase(bytes, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(fogJumpOff + map * 4, 4)));
        }
        int footMapsOff = OffsetOf(OverworldFootBattleMapTableAddress);
        int horseMapsOff = OffsetOf(OverworldHorseBattleMapTableAddress);
        var footMaps = new int[OverworldBiomeMapCount];
        var horseMaps = new int[OverworldBiomeMapCount];
        for (int b = 0; b < OverworldBiomeMapCount; b++)
        {
            footMaps[b] = footMapsOff >= 0 && footMapsOff + (b + 1) * 2 <= bytes.Length
                ? BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(footMapsOff + b * 2, 2))
                : 28;
            horseMaps[b] = horseMapsOff >= 0 && horseMapsOff + (b + 1) * 2 <= bytes.Length
                ? BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(horseMapsOff + b * 2, 2))
                : 43;
        }
        OverworldFootBattleMaps = footMaps;
        OverworldHorseBattleMaps = horseMaps;
        int surfOff = OffsetOf(SurfaceFootstepTableAddress);
        var surfSteps = new Wild3SurfaceFootstepSfx[SurfaceFootstepCount];
        for (int s = 0; s < SurfaceFootstepCount; s++)
        {
            int rowOff = surfOff + s * SurfaceFootstepStride;
            if (surfOff >= 0 && rowOff + 5 * 16 <= bytes.Length)
            {
                surfSteps[s] = new Wild3SurfaceFootstepSfx(
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(rowOff + 1 * 16 + 8, 2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(rowOff + 2 * 16 + 8, 2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(rowOff + 3 * 16 + 8, 2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(rowOff + 4 * 16 + 8, 2)));
            }
        }
        SurfaceFootsteps = surfSteps;
        int uiPalAnimOff = OffsetOf(UiPaletteAnimAddress);
        UiPaletteAnimChannels = uiPalAnimOff >= 0 && uiPalAnimOff < bytes.Length
            ? Wild3Map.ParsePaletteAnimChannels(bytes, uiPalAnimOff)
            : [];
        _buttonPrompts = ReadExeBlob(bytes, ButtonPromptsAddress, ButtonPromptCount * ButtonPromptBytes);
        _drifterFacialSheets = new byte[4][];
        int faceBaseOff = OffsetOf(DrifterFacialSheetsAddress);
        for (int d = 0; d < 4; d++)
        {
            int off = faceBaseOff + d * DrifterFacialSheetBytes;
            _drifterFacialSheets[d] = faceBaseOff >= 0 && off + DrifterFacialSheetBytes <= bytes.Length
                ? bytes.AsSpan(off, DrifterFacialSheetBytes).ToArray()
                : [];
        }
        int faceTlOff = OffsetOf(DrifterFacialTimelineAddress);
        if (faceTlOff >= 0 && faceTlOff + 0x60 <= bytes.Length)
        {
            int seqOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(faceTlOff, 4));
            int keyOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(faceTlOff + 4, 4));
            if (seqOff == 0x10 && keyOff == 0x60 && faceTlOff + keyOff < bytes.Length)
            {
                var seqs = new Wild3DynamicTextureSequence[20];
                int maxKf = 0;
                for (int s = 0; s < 20; s++)
                {
                    int so = faceTlOff + seqOff + s * 4;
                    ushort cnt = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(so, 2));
                    ushort start = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(so + 2, 2));
                    seqs[s] = new Wild3DynamicTextureSequence(cnt, start);
                    if (start + cnt > maxKf) maxKf = start + cnt;
                }
                var kfs = new Wild3DynamicTextureKeyframe[maxKf];
                for (int k = 0; k < maxKf; k++)
                {
                    int ko = faceTlOff + keyOff + k * 4;
                    if (ko + 4 > bytes.Length) break;
                    ushort dur = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ko, 2));
                    ushort tile = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ko + 2, 2));
                    kfs[k] = new Wild3DynamicTextureKeyframe(dur, tile);
                }
                DrifterFacialTimeline = new Wild3DynamicTextureSlot(-1, 0, seqs, kfs);
            }
        }
        int formations = OffsetOf(FormationTableAddress);
        if (formations < 0 || formations + FormationCount * FormationBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the table of battle formations.");
        _formations = bytes.AsSpan(formations, FormationCount * FormationBytes).ToArray();
        StageRegions = ReadStageRegions(bytes);
        StageImages = ReadStageImages(bytes);
        ScriptMovies = ReadScriptMovies(bytes);
        RetailItemShopIds = ReadTerminatedItemIds(bytes, RetailItemShopTableAddress);
        RetailBlackMarketIds = ReadTerminatedItemIds(bytes, RetailBlackMarketTableAddress);
        FootCommandCross = ReadCommandCrossTable(bytes, FootCommandCrossAddress);
        VehicleCommandCross = ReadCommandCrossTable(bytes, VehicleCommandCrossAddress);
        SandcraftCommandCross = ReadCommandCrossTable(bytes, SandcraftCommandCrossAddress, SingleLevelCrossCellCount);
        GatlingEndCommandCross = ReadCommandCrossTable(bytes, GatlingEndCommandCrossAddress, SingleLevelCrossCellCount);
        AcceleratorCommandCross = ReadCommandCrossTable(bytes, AcceleratorCommandCrossAddress, SingleLevelCrossCellCount);
        CommandCrossHelp = ReadPointerStringTable(bytes, CommandCrossHelpAddress, CommandCrossHelpCount);
        BattleCommandNotices = ReadPointerStringTable(bytes, BattleCommandNoticeAddress, BattleCommandNoticeCount);
        BattleChestNotices = ReadPointerStringTable(bytes, BattleChestNoticeAddress, BattleChestNoticeCount);
        BattleChestPrompts = ReadPointerStringTable(bytes, BattleChestPromptAddress, BattleChestPromptCount);
        int trapPrevOff = OffsetOf(BattleChestTrapPreviewAddress);
        var trapPrev = new short[BattleChestTrapPreviewCount];
        if (trapPrevOff >= 0 && trapPrevOff + BattleChestTrapPreviewCount * 2 <= bytes.Length)
        {
            for (int ti = 0; ti < BattleChestTrapPreviewCount; ti++)
                trapPrev[ti] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(trapPrevOff + ti * 2, 2));
        }
        BattleChestTrapPreviewIndices = trapPrev;
        AutoBattleLabels = ReadPointerStringTable(bytes, AutoBattleLabelAddress, AutoBattleLabelCount);
        AutoBattleHelps = ReadPointerStringTable(bytes, AutoBattleHelpAddress, AutoBattleHelpCount);
        PersonalSkillAutoLabels = ReadPointerStringTable(bytes, PersonalSkillAutoLabelAddress, PersonalSkillAutoLabelCount);
        ArcanaElementLabels = ReadPointerStringTable(bytes, ArcanaElementLabelAddress, ArcanaElementLabelCount);
        SandcraftElementalShellLabels = ReadPointerStringTable(bytes, SandcraftElementalShellLabelAddress, SandcraftElementalShellLabelCount);
        StatusSubTabLabels = ReadPointerStringTable(bytes, StatusSubTabLabelAddress, StatusSubTabLabelCount);
        RoundConfirmLabels = ReadPointerStringTable(bytes, RoundConfirmLabelAddress, RoundConfirmLabelCount);
        MenuHelps = ReadPointerStringTable(bytes, MenuHelpAddress, MenuHelpCount);
        PrologueTitles = ReadPointerStringTable(bytes, PrologueTitleAddress, PrologueTitleCount);
        WorldMapCategoryLabels = ReadPointerStringTable(bytes, WorldMapCategoryLabelAddress, WorldMapCategoryLabelCount);
        WorldMapRegionNames = ReadPointerStringTable(bytes, WorldMapRegionNameAddress, WorldMapRegionNameCount);
        SandcraftActionDescriptions = ReadPointerStringTable(bytes, SandcraftActionDescriptionAddress, SandcraftActionDescriptionCount);
        LombardiaActionDescriptions = ReadPointerStringTable(bytes, LombardiaActionDescriptionAddress, LombardiaActionDescriptionCount);
        BattleCombatMessages = ReadPointerStringTable(bytes, BattleCombatMessageAddress, BattleCombatMessageCount);
        ExFileLabels = ReadPointerStringTable(bytes, ExFileLabelAddress, ExFileLabelCount);
        MusicBoxPlayModeLabels = ReadPointerStringTable(bytes, MusicBoxPlayModeLabelAddress, MusicBoxPlayModeLabelCount);
        SystemSettingLabels = ReadPointerStringTable(bytes, SystemSettingLabelAddress, SystemSettingLabelCount);
        BattleStatEffectMessages = ReadPointerStringTable(bytes, BattleStatEffectMessageAddress, BattleStatEffectMessageCount);
        BattleBarrierMessages = ReadPointerStringTable(bytes, BattleBarrierMessageAddress, BattleBarrierMessageCount);
        ShopAndServiceLabels = ReadPointerStringTable(bytes, ShopAndServiceLabelAddress, ShopAndServiceLabelCount);
        NameEntryAndGardenLabels = ReadPointerStringTable(bytes, NameEntryAndGardenLabelAddress, NameEntryAndGardenLabelCount);
        MediumGunnerTrainLabels = ReadPointerStringTable(bytes, MediumGunnerTrainLabelAddress, MediumGunnerTrainLabelCount);
        SandcraftDockLabels = ReadPointerStringTable(bytes, SandcraftDockLabelAddress, SandcraftDockLabelCount);
        MemoryCardLabels = ReadPointerStringTable(bytes, MemoryCardLabelAddress, MemoryCardLabelCount);
        MemoryCardManageLabels = ReadPointerStringTable(bytes, MemoryCardManageLabelAddress, MemoryCardManageLabelCount);
        PersonalSkillMenuLabels = ReadPointerStringTable(bytes, PersonalSkillMenuLabelAddress, PersonalSkillMenuLabelCount);
        FormationMenuLabels = ReadPointerStringTable(bytes, FormationMenuLabelAddress, FormationMenuLabelCount);
        ControllerCustomizeLabels = ReadPointerStringTable(bytes, ControllerCustomizeLabelAddress, ControllerCustomizeLabelCount);
        AdjustScreenLabels = ReadPointerStringTable(bytes, AdjustScreenLabelAddress, AdjustScreenLabelCount);
        ResultsAndStatusLabels = ReadPointerStringTable(bytes, ResultsAndStatusLabelAddress, ResultsAndStatusLabelCount);
        CampItemMenuLabels = ReadPointerStringTable(bytes, CampItemMenuLabelAddress, CampItemMenuLabelCount);
        CampItemPageLabels = ReadPointerStringTable(bytes, CampItemPageLabelAddress, CampItemPageLabelCount);
        CampStatusLabels = ReadSequentialStrings(bytes, CampStatusLabelAddress, CampStatusLabelOffsets);
        CampStatusFormats = ReadSequentialStrings(bytes, CampStatusLabelAddress, CampStatusFormatOffsets);
        DiscFolders = ReadPointerStringTable(bytes, DiscFolderTableAddress, DiscFolderCount);
        ForceAbilityMenuLabels = ReadPointerStringTable(bytes, ForceAbilityMenuLabelAddress, ForceAbilityMenuLabelCount);
        LombardiaAndTopMenuLabels = ReadPointerStringTable(bytes, LombardiaAndTopMenuLabelAddress, LombardiaAndTopMenuLabelCount);
        AnalyzeAndMediumLabels = ReadPointerStringTable(bytes, AnalyzeAndMediumLabelAddress, AnalyzeAndMediumLabelCount);
        EnemyPowerLabels = ReadPointerStringTable(bytes, EnemyPowerLabelAddress, EnemyPowerLabelCount);
        EnemyPowerDescriptions = ReadPointerStringTable(bytes, EnemyPowerDescriptionAddress, EnemyPowerDescriptionCount);
        LuckRatingLabels = ReadPointerStringTable(bytes, LuckRatingLabelAddress, LuckRatingLabelCount);
        SandcraftLoadLabels = ReadPointerStringTable(bytes, SandcraftLoadLabelAddress, SandcraftLoadLabelCount);
        ParameterSubtitleLabels = ReadPointerStringTable(bytes, ParameterSubtitleLabelAddress, ParameterSubtitleLabelCount);
        CampItemMenuHelps = ReadPointerStringTable(bytes, CampItemMenuHelpAddress, CampItemMenuHelpCount);
        ArmWeaponNames = ReadPointerStringTable(bytes, ArmWeaponNameAddress, ArmWeaponNameCount);
        CoreStatLabels = ReadPointerStringTable(bytes, CoreStatLabelAddress, CoreStatLabelCount);
        ParameterStatLabels = ReadPointerStringTable(bytes, ParameterStatLabelAddress, ParameterStatLabelCount);
        StageChanges = Wild3StageSlots.ReadChanges(
            bytes.AsSpan(SegmentOffset, SegmentSize),
            LoadAddress,
            StageImageCount);
        NewGameStage = ReadNewGameStage(StageChanges);
    }

    /// <summary>
    /// The stage the executable's own code states at the place where it begins a new game.
    /// </summary>
    private static Wild3StageSlot ReadNewGameStage(IReadOnlyList<Wild3StageChange> changes)
    {
        foreach (Wild3StageChange change in changes)
            if (change.ModuleAddress == NewGameStageModuleAddress) return change.Slot;
        return Wild3StageSlot.None;
    }

    private static Wild3CommandCrossCell[] ReadCommandCrossTable(byte[] bytes, uint address, int count = CommandCrossCellCount)
    {
        int offset = OffsetOf(address);
        if (offset < 0 || count <= 0 || offset + count * CommandCrossCellBytes > bytes.Length) return [];
        var cells = new Wild3CommandCrossCell[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> rec = bytes.AsSpan(offset + i * CommandCrossCellBytes, CommandCrossCellBytes);
            int x = BinaryPrimitives.ReadUInt16LittleEndian(rec);
            int y = BinaryPrimitives.ReadUInt16LittleEndian(rec[2..]);
            int icon = BinaryPrimitives.ReadUInt16LittleEndian(rec[8..]);
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(rec[10..]);
            bool enabled = BinaryPrimitives.ReadUInt32LittleEndian(rec[12..]) != 0;
            cells[i] = new Wild3CommandCrossCell(x, y, icon, flags, enabled);
        }
        return cells;
    }

    private static string[] ReadPointerStringTable(byte[] bytes, uint tableAddress, int count)
    {
        int table = OffsetOf(tableAddress);
        if (table < 0 || table + count * 4 > bytes.Length) return [];
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + i * 4, 4));
            int off = OffsetOf(ptr);
            if (off < 0) { result[i] = ""; continue; }
            var sb = new StringBuilder();
            for (int k = off; k < bytes.Length && bytes[k] != 0; k++)
            {
                byte b = bytes[k];
                if (b == 0x16) { k++; continue; }
                if (b == (byte)'\\' && k + 1 < bytes.Length && (bytes[k + 1] == (byte)'(' || bytes[k + 1] == (byte)')')) continue;
                if (b >= 0x20 && b < 0x7F) sb.Append((char)b);
            }
            result[i] = sb.ToString();
        }
        return result;
    }

    /// <summary>The executable's bytes.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>The file offset an address of the loaded segment lies at, or -1 when it lies outside it.</summary>
    private static Wild3BattleMapFog DecodeBattleMapFogCase(byte[] bytes, uint targetAddress)
    {
        const uint fogEpilogueAddress = 0x00171374u;
        if (targetAddress < 0x00170E70u || targetAddress >= fogEpilogueAddress) return Wild3BattleMapFog.Disabled;
        int off = OffsetOf(targetAddress);
        if (off < 0) return Wild3BattleMapFog.Disabled;

        Span<int> regs = stackalloc int[32];
        regs.Clear();
        regs[8] = -1; // t0 initialized to -1 at 0x00170E80

        static void ExecMipsReg(uint word, Span<int> r)
        {
            uint op = (word >> 26) & 0x3Fu;
            int rs = (int)((word >> 21) & 0x1Fu);
            int rt = (int)((word >> 16) & 0x1Fu);
            int rd = (int)((word >> 11) & 0x1Fu);
            int imm = (int)(word & 0xFFFFu);
            int simm = imm < 0x8000 ? imm : imm - 0x10000;
            if (op == 9u && rt != 0) r[rt] = r[rs] + simm;              // addiu
            else if (op == 13u && rt != 0) r[rt] = r[rs] | imm;         // ori
            else if (op == 28u && (word & 0x3Fu) == 0x28u && rd != 0)   // R5900 MMI por
                r[rd] = r[rs] | r[rt];
            else if (op == 0u && (word & 0x3Fu) == 0x21u && rd != 0)    // addu
                r[rd] = r[rs] + r[rt];
        }

        for (int step = 0; step < 12 && off + (step + 1) * 4 <= bytes.Length; step++)
        {
            uint pc = targetAddress + (uint)(step * 4);
            if (pc >= fogEpilogueAddress) break;
            uint w = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(off + step * 4, 4));
            uint op = (w >> 26) & 0x3Fu;
            if (op == 4u && ((w >> 21) & 0x1Fu) == 0u && ((w >> 16) & 0x1Fu) == 0u) // b epilogue
            {
                if (off + (step + 2) * 4 <= bytes.Length)
                    ExecMipsReg(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(off + (step + 1) * 4, 4)), regs);
                break;
            }
            ExecMipsReg(w, regs);
        }

        if (regs[8] < 0) return Wild3BattleMapFog.Disabled;
        return new Wild3BattleMapFog(
            true,
            (byte)Math.Clamp(regs[5], 0, 255),
            (byte)Math.Clamp(regs[6], 0, 255),
            (byte)Math.Clamp(regs[7], 0, 255),
            regs[8]);
    }

    public static int OffsetOf(uint address) =>
        address < LoadAddress || address >= LoadAddress + SegmentSize ? -1 : SegmentOffset + (int)(address - LoadAddress);

    /// <summary>The address a file offset of the loaded segment is loaded at, or -1 when it lies outside it.</summary>
    public static uint AddressOf(int offset) =>
        offset < SegmentOffset || offset >= SegmentOffset + SegmentSize ? 0 : LoadAddress + (uint)(offset - SegmentOffset);

    /// <summary>The text at an address of the loaded segment, or an empty string when there is none.</summary>
    public string TextAt(uint address)
    {
        int offset = OffsetOf(address);
        if (offset < 0) return "";
        int end = offset;
        while (end < _bytes.Length && _bytes[end] != 0) end++;
        return Encoding.ASCII.GetString(_bytes, offset, end - offset);
    }

    /// <summary>
    /// Reads the table of the game's own words: a run of pointers, each to a word inside the loaded segment.
    /// </summary>
    private static string[] ReadWords(byte[] bytes)
    {
        int table = OffsetOf(WordTableAddress);
        if (table < 0) throw new InvalidDataException("The executable is too small to hold the table of the game's words.");
        var words = new string[WordCount];
        for (int index = 0; index < WordCount; index++)
        {
            int at = table + index * 4;
            if (at + 4 > bytes.Length) throw new InvalidDataException("The executable's table of words is cut short.");
            uint address = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at, 4));
            int offset = OffsetOf(address);
            if (offset < 0) throw new InvalidDataException($"The executable's word {index} points outside the program.");
            int end = offset;
            while (end < bytes.Length && bytes[end] != 0) end++;
            words[index] = Encoding.ASCII.GetString(bytes, offset, end - offset);
        }
        return words;
    }

    /// <summary>
    /// Reads the table that names the map file's slices: nine hundred and sixty-two sector numbers, each the sector
    /// where a slice begins. The numbers rise, so the slices lie one after another in the map file, and a zero word
    /// ends the table — the table of the event data follows it.
    /// </summary>
    private static uint[] ReadMapSlices(byte[] bytes)
    {
        int table = OffsetOf(MapSliceTableAddress);
        if (table < 0 || table + MapSliceCount * 4 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the table of the map's slices.");
        var slices = new uint[MapSliceCount];
        uint previous = 0;
        for (int index = 0; index < MapSliceCount; index++)
        {
            uint sector = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + index * 4, 4));
            if (index > 0 && sector <= previous) throw new InvalidDataException("The executable's table of the map's slices does not rise.");
            previous = sector;
            slices[index] = sector * SectorBytes;
        }
        return slices;
    }

    /// <summary>
    /// Reads the table that names each stage's own region: sector numbers, each the sector where the region of that
    /// stage's kind begins in the stage region file. The numbers rise, and the last one is the file's own sector count.
    /// </summary>
    private static uint[] ReadStageRegions(byte[] bytes)
    {
        int table = OffsetOf(StageRegionTableAddress);
        if (table < 0 || table + StageRegionCount * 4 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the table of the stages' regions.");
        var regions = new uint[StageRegionCount];
        uint previous = 0;
        for (int index = 0; index < StageRegionCount; index++)
        {
            uint sector = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + index * 4, 4));
            if (index > 0 && sector <= previous) throw new InvalidDataException("The executable's table of the stages' regions does not rise.");
            previous = sector;
            regions[index] = sector * SectorBytes;
        }
        return regions;
    }

    /// <summary>
    /// Reads the table that names each stage's own image: a sector of the event data file, one for each stage module
    /// in the order the modules are read. The sectors rise, because the images follow one another in the file.
    /// </summary>
    private static uint[] ReadStageImages(byte[] bytes)
    {
        int table = OffsetOf(StageImageTableAddress);
        if (table < 0 || table + StageImageCount * 4 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the table of the stages' images.");
        var images = new uint[StageImageCount];
        uint previous = 0;
        for (int index = 0; index < StageImageCount; index++)
        {
            uint sector = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + index * 4, 4));
            if (index > 0 && sector <= previous) throw new InvalidDataException("The executable's table of the stages' images does not rise.");
            previous = sector;
            images[index] = sector * SectorBytes;
        }
        return images;
    }

    /// <summary>Reads a <c>-1</c>-terminated sequence of signed 16-bit retail item IDs from the executable.</summary>
    private static int[] ReadTerminatedItemIds(byte[] bytes, uint virtualAddress)
    {
        int offset = OffsetOf(virtualAddress);
        if (offset < 0 || offset + 2 > bytes.Length)
            throw new InvalidDataException($"The executable is too small to hold the shop table at 0x{virtualAddress:X8}.");
        var ids = new List<int>(32);
        for (int pos = offset; pos + 2 <= bytes.Length; pos += 2)
        {
            short id = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(pos, 2));
            if (id < 0) break;
            ids.Add(id);
        }
        return ids.ToArray();
    }

    private static string[] ReadScriptMovies(byte[] bytes)
    {
        int table = OffsetOf(MovieTableAddress);
        if (table < 0 || table + MovieTableCount * MovieTableStride > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the scripted PSS movie table.");
        var movies = new string[MovieTableCount];
        for (int i = 0; i < MovieTableCount; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + i * MovieTableStride, 4));
            int off = OffsetOf(ptr);
            if (off < 0 || off >= bytes.Length) { movies[i] = ""; continue; }
            int end = off;
            while (end < bytes.Length && bytes[end] != 0) end++;
            movies[i] = Encoding.ASCII.GetString(bytes, off, end - off);
        }
        return movies;
    }

    private static string[] ReadPointerStringTable(byte[] bytes, uint tableAddress, int count, string label)
    {
        int table = OffsetOf(tableAddress);
        if (table < 0 || table + count * 4 > bytes.Length)
            throw new InvalidDataException($"The executable is too small to hold the table of {label}.");
        var list = new string[count];
        for (int i = 0; i < count; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + i * 4, 4));
            int off = OffsetOf(ptr);
            if (off < 0 || off >= bytes.Length)
            {
                list[i] = "";
                continue;
            }
            int end = off;
            while (end < bytes.Length && bytes[end] != 0) end++;
            list[i] = Encoding.ASCII.GetString(bytes, off, end - off);
        }
        return list;
    }

    /// <summary>
    /// Reads a run of null-terminated strings held one after another at fixed distances from a
    /// base address.
    /// </summary>
    private static string[] ReadSequentialStrings(byte[] bytes, uint baseAddress, int[] offsets)
    {
        int at = OffsetOf(baseAddress);
        var list = new string[offsets.Length];
        for (int i = 0; i < offsets.Length; i++)
        {
            int off = at < 0 ? -1 : at + offsets[i];
            if (off < 0 || off >= bytes.Length)
            {
                list[i] = "";
                continue;
            }
            int end = off;
            while (end < bytes.Length && bytes[end] != 0) end++;
            list[i] = Encoding.ASCII.GetString(bytes, off, end - off);
        }
        return list;
    }

    private static Wild3LombardiaMigrantStatRow[] ReadLombardiaMigrantStats(byte[] bytes)
    {
        int table = OffsetOf(LombardiaStatTableAddress);
        if (table < 0 || table + LombardiaStatRowCount * LombardiaStatRowBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Lombardia Migrant stat table.");
        var rows = new Wild3LombardiaMigrantStatRow[LombardiaStatRowCount];
        for (int i = 0; i < LombardiaStatRowCount; i++)
        {
            ReadOnlySpan<byte> rec = bytes.AsSpan(table + i * LombardiaStatRowBytes, LombardiaStatRowBytes);
            rows[i] = new Wild3LombardiaMigrantStatRow(
                i + 1,
                BinaryPrimitives.ReadUInt16LittleEndian(rec[0..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[2..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(rec[6..]));
        }
        return rows;
    }

    private static Wild3SandcraftPartRecord[] ReadSandcraftParts(byte[] bytes)
    {
        int table = OffsetOf(SandcraftPartTableAddress);
        if (table < 0 || table + SandcraftPartCount * SandcraftPartBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Sandcraft customization table.");
        string[] names = ReadPointerStringTable(bytes, SandcraftNameTableAddress, SandcraftPartCount, "Sandcraft part names");
        string[] descs = ReadPointerStringTable(bytes, SandcraftDescTableAddress, SandcraftPartCount, "Sandcraft part descriptions");
        var parts = new Wild3SandcraftPartRecord[SandcraftPartCount];
        for (int i = 0; i < SandcraftPartCount; i++)
        {
            ReadOnlySpan<byte> rec = bytes.AsSpan(table + i * SandcraftPartBytes, SandcraftPartBytes);
            parts[i] = new Wild3SandcraftPartRecord(
                i,
                (Wild3SandcraftCategory)(i >> 3),
                names[i],
                descs[i],
                BinaryPrimitives.ReadInt16LittleEndian(rec[0..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[4..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[6..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[8..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[10..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[12..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[14..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[16..]),
                BinaryPrimitives.ReadInt16LittleEndian(rec[18..]));
        }
        return parts;
    }

    private static Wild3WorldMapEntry[] ReadWorldMapDirectory(byte[] bytes, IReadOnlyList<string> locations)
    {
        int table = OffsetOf(WorldMapDirectoryAddress);
        if (table < 0 || table + WorldMapDirectoryEntryBytes > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Filgaia World Map directory.");
        var list = new List<Wild3WorldMapEntry>(96);
        int category = 0;
        for (int i = 0; i < 128 && table + (i + 1) * WorldMapDirectoryEntryBytes <= bytes.Length; i++)
        {
            ReadOnlySpan<byte> rec = bytes.AsSpan(table + i * WorldMapDirectoryEntryBytes, WorldMapDirectoryEntryBytes);
            short discFlag = BinaryPrimitives.ReadInt16LittleEndian(rec[0..2]);
            short clrFlag = BinaryPrimitives.ReadInt16LittleEndian(rec[2..4]);
            short pinId = BinaryPrimitives.ReadInt16LittleEndian(rec[4..6]);
            short nameIdx = BinaryPrimitives.ReadInt16LittleEndian(rec[6..8]);
            if (discFlag == -2 && clrFlag == -2) break;
            if (discFlag == 0 && clrFlag == 0 && pinId == 0 && nameIdx == 0) break;
            if (discFlag == -1 && clrFlag == -1 && pinId == -1 && nameIdx == -1)
            {
                category++;
                continue;
            }
            string name = nameIdx >= 0 && nameIdx < locations.Count ? locations[nameIdx] : $"Location #{nameIdx}";
            list.Add(new Wild3WorldMapEntry((Wild3WorldMapCategory)Math.Clamp(category, 0, 3), discFlag, clrFlag, pinId, nameIdx, name));
        }
        return [.. list];
    }

    private static Wild3TrainStationRecord[] ReadTrainStations(byte[] bytes, IReadOnlyList<string> locations)
    {
        int fareTable = OffsetOf(TrainFareTableAddress);
        int flagTable = OffsetOf(TrainFlagTableAddress);
        int coordTable = OffsetOf(TrainCoordTableAddress);
        if (fareTable < 0 || fareTable + TrainStationCount * TrainStationCount * 4 > bytes.Length
            || flagTable < 0 || flagTable + TrainStationCount * 4 > bytes.Length
            || coordTable < 0 || coordTable + TrainStationCount * 8 > bytes.Length)
            throw new InvalidDataException("The executable is too small to hold the Filgaia Train Network tables.");
        var stations = new Wild3TrainStationRecord[TrainStationCount];
        for (int i = 0; i < TrainStationCount; i++)
        {
            int flag = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(flagTable + i * 4, 4));
            int wx = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(coordTable + i * 8, 4));
            int wz = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(coordTable + i * 8 + 4, 4));
            var fares = new int[TrainStationCount];
            for (int j = 0; j < TrainStationCount; j++)
                fares[j] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(fareTable + (i * TrainStationCount + j) * 4, 4));
            string name = TrainLocationNameBase + i < locations.Count ? locations[TrainLocationNameBase + i] : $"Station {i}";
            stations[i] = new Wild3TrainStationRecord(i, name, flag, wx, wz, fares);
        }
        return stations;
    }

    private static Wild3TeleportOrbDestination[] ReadFastTravelTable(
        byte[] bytes,
        uint tableAddress,
        IReadOnlyList<string> locations,
        IReadOnlyList<Wild3WorldMapEntry> directory)
    {
        int table = OffsetOf(tableAddress);
        if (table < 0 || table + 4 > bytes.Length) return [];
        var list = new List<Wild3TeleportOrbDestination>(20);
        for (int i = 0; i < 32 && table + (i + 1) * 4 <= bytes.Length; i++)
        {
            short loc = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(table + i * 4, 2));
            short strIdx = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(table + i * 4 + 2, 2));
            if (loc == -1) break;
            short discFlag = 0;
            for (int d = 0; d < directory.Count; d++)
            {
                if (directory[d].MapPinId == loc && directory[d].LocationNameIndex == strIdx)
                {
                    discFlag = directory[d].DiscoveryFlag;
                    break;
                }
            }
            string name = strIdx >= 0 && strIdx < locations.Count ? locations[strIdx] : $"Location #{loc}";
            list.Add(new Wild3TeleportOrbDestination(loc, strIdx, discFlag, name));
        }
        return [.. list];
    }
}

/// <summary>Retail PS2 DualShock 2 button prompt indices in <c>SCUS_972.03 0x00331D90</c> (<c>56×24</c> 8bpp, <c>SYS[0]</c> palette 22).</summary>
public enum Wild3ButtonPrompt
{
    Triangle = 0,
    Square = 1,
    Circle = 2,
    Cross = 3,
    L1 = 4,
    L2 = 5,
    R1 = 6,
    R2 = 7,
    Select = 8,
    Start = 9,
}

/// <summary>One cell of the retail PS2 battle command cross (<c>SCUS_972.03 0x002E9C90</c> / <c>0x002F0770</c>).</summary>
public readonly record struct Wild3CommandCrossCell(int X, int Y, int IconIndex, ushort Flags, bool DefaultEnabled);
