// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Wol.Games.Wild3;

/// <summary>Retail <c>BTL/BTLMON.BIN</c> even-stride animation slot offsets from <c>sub[15]</c> (verified across all 431 populated entries).</summary>
/// <summary>Retail <c>BTL/BTLANM.BIN</c> per-Drifter battle clip indices (18 clips per Drifter at slot <c>34 + drifter * 36 + clip * 2</c>).</summary>
public enum Wild3DrifterBattleClip : int
{
    Idle = 0,
    Move = 1,
    Hurt = 2,
    Guard = 3,
    Item = 4,
    Reload = 5,
    Shoot = 6,
    Gatling = 7,
    Special = 8,
    Ko = 12,
    Arcana = 13,
    Dodge = 14,
    Victory = 15,
    LowHp = 16,
    Ready = 17,
}

/// <summary>
/// Retail <c>BTL/BTLMON.BIN</c> even-stride animation sub-block offsets from <c>sub[15]</c> (<c>animId * 2</c>),
/// verified against <c>SCUS_972.03 0x00191930</c> / <c>0x004DB060</c> / <c>0x001FA2F8</c>:
/// <c>0=Idle</c>, <c>1=Move</c>, <c>2=Run</c>, <c>9=Hurt</c>, <c>10=Death</c>, <c>11+=ActionSlot +0x1C</c>.
/// </summary>
public enum Wild3MonsterAnimClip : int
{
    Idle = 0,
    Move = 2,
    Run = 4,
    Hurt = 18,
    Death = 20,
    Attack = 22,
    Special = 24,
}

/// <summary>A monster's affinity for one element, decoded from the bits of <c>BTL/BTLMON.BIN</c> sub-block 7 (<c>+0x48..+0x56</c>).</summary>
public enum Wild3Affinity : byte
{
    Normal = 0,
    Resist = 1,
    Weak = 2,
    Null = 3,
    Absorb = 4,
    /// <summary>Retail bit <c>0x10</c> (<c>SCUS_972.03 0x00201450</c> case 5): deals 0 damage and activates <c>+50%</c> outgoing damage (<c>9980(s0)</c>) for 3..6 turns.</summary>
    Active50 = 5,
    /// <summary>Retail bit <c>0x20</c> (<c>SCUS_972.03 0x00201450</c> case 6): deals 0 damage and activates <c>+100%</c> outgoing damage (<c>9981(s0)</c>) for 3..6 turns.</summary>
    Active100 = 6,
}

/// <summary>
/// Retail monster combat trait bitfield decoded from <c>BTL/BTLMON.BIN</c> sub-block 7 byte <c>+0xA8</c>
/// (<c>SCUS_972.03 0x0014972C / 0x0014DA08 / 0x0016FC9C / 0x00204B64 / 0x0020CDD4 / 0x00213E5C / 0x002140F8</c>).
/// </summary>
[Flags]
public enum Wild3MonsterTraits : byte
{
    None = 0,
    /// <summary>Bit 0 (<c>0x01</c>): permanent innate Reflect barrier (<c>0x0016FC9C</c>, Zeins / Bandersnatch / Leonhardt / Nega Filgaia).</summary>
    InnateReflect = 0x01,
    /// <summary>Bit 1 (<c>0x02</c>): complete magic/Arcana immunity (<c>0x00204BC4 / 0x0020CE50</c>, Spirit Servant f1 / Balazs shell).</summary>
    MagicImmune = 0x02,
    /// <summary>Bit 2 (<c>0x04</c>): physical guard/invulnerability (<c>0x0014972C / 0x0020CDD4</c>, Gasnoid / Siegfried f1 / Chameleon Man stealth).</summary>
    PhysicalGuard = 0x04,
    /// <summary>Bit 3 (<c>0x08</c>): complete physical/ARM immunity (<c>0x00204B64 / 0x0020CDEC</c>, Thunderdrake / Slimes / Ose / Spirit Servant f0 / Balazs shell).</summary>
    PhysicalImmune = 0x08,
    /// <summary>Bit 4 (<c>0x10</c>): armored earth-shell trait (<c>Sandcrab</c> / <c>Scorpius</c> / <c>Rock Buster</c> / <c>Wendigo</c> / <c>Ragu O Ragla</c>).</summary>
    Armored = 0x10,
    /// <summary>Bit 5 (<c>0x20</c>): Undead body (<c>0x00213E5C / 0x002140F8</c>, 25 Undead monsters — reverses <c>DrainsHp</c> onto attacker and grants Critical Instant-KO immunity).</summary>
    UndeadBody = 0x20,
}

/// <summary>
/// Retail battle-start innate monster buffs decoded from <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xAA..+0xBA</c>
/// (<c>SCUS_972.03 0x0016FAB4..0x0016FC94</c>: fields equal to <c>100</c> roll <c>0x00206A80</c> duration into
/// combatant buff slots <c>4016..4025</c>; <c>+0xB2</c> is intentionally skipped as in retail).
/// </summary>
[Flags]
public enum Wild3MonsterStartBuffs : ushort
{
    None = 0,
    /// <summary><c>+0xAA == 100</c> -&gt; buff slot 0 (<c>4016</c>, ATT+): Black Box, Wendigo, Janus.</summary>
    AttackUp = 1 << 0,
    /// <summary><c>+0xAC == 100</c> -&gt; buff slot 1 (<c>4017</c>, DEF+): Armordrake, Janus.</summary>
    DefenseUp = 1 << 1,
    /// <summary><c>+0xAE == 100</c> -&gt; buff slot 2 (<c>4018</c>, MAG+): Baphomet, Janus.</summary>
    MagicUp = 1 << 2,
    /// <summary><c>+0xB0 == 100</c> -&gt; buff slot 3 (<c>4019</c>, MGR+): Chameleon Man, Delphin, Janus.</summary>
    MagicDefenseUp = 1 << 3,
    /// <summary><c>+0xB4 == 100</c> -&gt; buff slot 4 (<c>4020</c>, EVA+): Janus.</summary>
    EvaUp = 1 << 4,
    /// <summary><c>+0xB6 == 100</c> -&gt; buff slot 5 (<c>4021</c>, RFX+): Helterskelter, Gasher Skeleton, Janus.</summary>
    SpeedUp = 1 << 5,
    /// <summary><c>+0xB8 == 100</c> -&gt; buff slot 8 (<c>4024</c>, Reflect): Baphomet, Janus.</summary>
    Reflect = 1 << 6,
    /// <summary><c>+0xBA == 100</c> -&gt; buff slot 9 (<c>4025</c>, Status Lock): Chameleon Man, Black Box, Baphomet, Janus.</summary>
    StatusLock = 1 << 7,
}

/// <summary>
/// Retail monster presentation and behavior flags decoded from <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xDC</c>
/// (<c>SCUS_972.03 0x001A2E30</c>, <c>0x0016FCC4</c>, <c>0x00200D30</c>, <c>0x001F50B0</c>, <c>0x001DB564</c>).
/// </summary>
[Flags]
public enum Wild3MonsterBehaviorFlags : ushort
{
    None = 0,
    /// <summary><c>0x0001</c> (<c>0x001A2E30</c>): 22 hovering/floating monsters (Fairylight, Kesaran Pasaran, Blue Book, Zaverga Zein, Balloonga).</summary>
    Hovering = 0x0001,
    /// <summary><c>0x0002</c> (<c>0x0016FCC4</c>): 35 story/humanoid bosses with dedicated defeat pose (Janus, Leehalt, Hecto-eye Titan, Heimdal Gazzo).</summary>
    BossDefeatPose = 0x0002,
    /// <summary><c>0x0004</c> (<c>0x001F5A18</c>): 403/440 monsters able to roam in Cross-Fire; the 37 stationary monsters omit this bit.</summary>
    CanRoam = 0x0004,
    /// <summary><c>0x0010</c> (<c>0x0014B1DC</c>): 429/440 monsters that turn to face targets; the 11 fixed-facing monsters omit this bit.</summary>
    TracksTargetFacing = 0x0010,
    /// <summary><c>0x0020</c> (<c>0x00200D30 / 0x0024A980</c>): 73 story/optional bosses with boss dissolve finish (Balal Quo Naga, Bad News, Janus, Jasna).</summary>
    BossDeathDissolve = 0x0020,
    /// <summary><c>0x0080</c> (<c>0x001F50B0</c>): 49 large/giant monsters with 2x camera/spacing radius (Armordrake, Pyrodrake, Thunderdrake, Cyclops, Gigantes, Unknown).</summary>
    LargeBody = 0x0080,
    /// <summary><c>0x0200</c>: 7 spectral/phasing monsters (Unknown, Hidden, Forbidden, Nebiros, Kobold, Spriggan, Pantagruel).</summary>
    Spectral = 0x0200,
}

/// <summary>Explicit per-element retail affinities for a monster (zero dictionaries).</summary>
public readonly record struct Wild3ElementAffinities(
    Wild3Affinity Fire = Wild3Affinity.Normal,
    Wild3Affinity Water = Wild3Affinity.Normal,
    Wild3Affinity Wind = Wild3Affinity.Normal,
    Wild3Affinity Earth = Wild3Affinity.Normal,
    Wild3Affinity Light = Wild3Affinity.Normal,
    Wild3Affinity Dark = Wild3Affinity.Normal,
    Wild3Affinity Ice = Wild3Affinity.Normal,
    Wild3Affinity Thunder = Wild3Affinity.Normal)
{
    public Wild3Affinity Of(Wild3Element element) => element switch
    {
        Wild3Element.Fire => Fire,
        Wild3Element.Ice => Ice,
        Wild3Element.Earth => Earth,
        Wild3Element.Wind => Wind,
        Wild3Element.Water => Water,
        Wild3Element.Thunder => Thunder,
        Wild3Element.Light => Light,
        Wild3Element.Dark => Dark,
        _ => Wild3Affinity.Normal,
    };

    /// <summary>Formats all non-normal affinities using retail <c>SCUS_972.03 0x002E3448</c> Analyze labels (<c>Weakness</c>, <c>Halved</c>, <c>Resistant</c>, <c>Absorbed</c>).</summary>
    public string FormatRetailSummary(IReadOnlyList<string>? analyzeLabels)
    {
        string Lbl(int idx, string fb) => analyzeLabels is not null && idx < analyzeLabels.Count && analyzeLabels[idx].Length > 0 ? analyzeLabels[idx] : fb;
        string ElemName(Wild3Element e) => e switch
        {
            Wild3Element.Earth => Lbl(5, "Earth"),
            Wild3Element.Water => Lbl(6, "Water"),
            Wild3Element.Wind => Lbl(7, "Wind"),
            Wild3Element.Fire => Lbl(8, "Fire"),
            Wild3Element.Thunder => Lbl(9, "Thunder"),
            Wild3Element.Ice => Lbl(10, "Ice"),
            Wild3Element.Light => Lbl(11, "Light"),
            Wild3Element.Dark => Lbl(12, "Dark"),
            _ => e.ToString(),
        };
        var weak = new List<string>();
        var res = new List<string>();
        var nul = new List<string>();
        var abs = new List<string>();
        var act = new List<string>();
        ReadOnlySpan<Wild3Element> elems = [Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind, Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark];
        foreach (Wild3Element e in elems)
        {
            switch (Of(e))
            {
                case Wild3Affinity.Weak: weak.Add(ElemName(e)); break;
                case Wild3Affinity.Resist: res.Add(ElemName(e)); break;
                case Wild3Affinity.Null: nul.Add(ElemName(e)); break;
                case Wild3Affinity.Absorb: abs.Add(ElemName(e)); break;
                case Wild3Affinity.Active50:
                case Wild3Affinity.Active100: act.Add(ElemName(e)); break;
            }
        }
        var parts = new List<string>(5);
        if (weak.Count > 0) parts.Add($"{Lbl(2, "Weakness")}:{string.Join(",", weak)}");
        if (res.Count > 0) parts.Add($"{Lbl(0, "Halved")}:{string.Join(",", res)}");
        if (nul.Count > 0) parts.Add($"{Lbl(1, "Resistant")}:{string.Join(",", nul)}");
        if (act.Count > 0) parts.Add($"{Lbl(3, "Active")}:{string.Join(",", act)}");
        if (abs.Count > 0) parts.Add($"{Lbl(4, "Absorbed")}:{string.Join(",", abs)}");
        return string.Join("  ", parts);
    }
}

/// <summary>One decoded monster texture sheet from <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterTexture(int MonsterId, int Width, int Height, byte[] RgbaPixels);

/// <summary>Retail PS2 SPU2 HD/BD sound bank metadata decoded from sub-block 1 (<c>SShd</c>) of <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterSfxInfo(int MonsterId, int HdBytes, int BdBytes);

/// <summary>
/// One per-monster retail <c>SShd</c> + <c>BTL/BTLSE.BIN</c> bank pairing decoded from sub-blocks <c>0..3</c>
/// and the 4 <c>int16</c> bank IDs at <c>sub[7] + 0x144..0x14A</c> (<c>SCUS_972.03 0x0016B0FC..0x0016B42C</c>).
/// </summary>
public readonly record struct Wild3MonsterSfxBankRef(int Slot, int BtlSeBankIndex, int SshdOffset, int SshdLength, int HdBytes, int BdBytes);

/// <summary>Retail 3D monster model &amp; animation payload decoded from sub-blocks 13–31 of <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterModelInfo(int MonsterId, int SkeletonBytes, int ExpandedMeshBytes, int AnimationClipCount);

/// <summary>One 3D vertex decoded from a PS2 VIF <c>0x6C</c> / GIFTag <c>0x00000412</c> strip in <c>BTL/BTLMON.BIN</c> sub-block 14.</summary>
public readonly record struct Wild3MonsterVertex(
    float X, float Y, float Z,
    float Nx, float Ny, float Nz,
    float U, float V,
    int BoneIndex,
    int TextureSlot = 0);

/// <summary>Decoded 3D triangle mesh for a retail Wild Arms 3 monster from <c>BTL/BTLMON.BIN</c> sub-block 14.</summary>
public readonly record struct Wild3MonsterMesh(
    int MonsterId,
    Wild3MonsterVertex[] Vertices,
    int[] Indices,
    int StripCount,
    Matrix4x4[]? Joints = null)
{
    // Joints: the posed joints in the console's own axes (row vectors), as the vertices were placed by them; a script
    // hangs one actor on another's joint by its number.
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// Retail monster AI primary condition opcodes (<c>SCUS_972.03</c> jump table <c>0x004DB6A0</c>, 47 entries,
/// decoded from <c>BTL/BTLMON.BIN</c> sub-block 8 <c>+0x02</c>).
/// </summary>
public enum Wild3MonsterAiCondition : short
{
    None = 0,
    BattleTurnEquals = 1,
    BattleTurnModuloEquals = 2,
    SelfHpPercentRange = 3,
    AllyHpPercentRange = 4,
    PartyHpPercentRange = 5,
    AllyKoCount = 6,
    PartyKoCount = 7,
    AliveAlliesMax = 8,
    AlivePartyMax = 9,
    BattleFieldFlagEquals = 10,
    BattleScriptSlotEquals = 11,
    SelfHasDebuff = 12,
    AllyHasDebuff = 13,
    PartyHasDebuff = 14,
    BattleTurnAtMost = 15,
    BattleTurnAtLeast = 16,
    BattleCounterEquals = 17,
    BattleCounterDivisible = 18,
    BattleCounterAtLeast = 19,
    BattleCounterAtMost = 20,
    AliveAlliesAtLeast = 21,
    DeathOrScripted = 22,
    CounterOnly = 23,
    SelfHasSpecificBuff = 24,
    SelfHasSpecificDebuff = 25,
    SelfHasSpecificStatus = 26,
    SelfHasStatusConditionChance = 27,
    AllyMonsterIdAlive = 28,
    PartyHasSpecificBuff = 29,
    PartyHasSpecificDebuff = 30,
    PartyHasSpecificStatus = 31,
    AlivePartyInRange = 32,
    AllAliveEnemiesSameMonsterId = 33,
    SelfHasBuff = 34,
    AllyHasBuff = 35,
    PartyHasBuff = 36,
    SelfHasSpecialStatus = 37,
    AllyHasSpecialStatus = 38,
    PartyHasSpecialStatus = 39,
    HasLastTarget = 40,
    HasLastAttacker = 41,
    PartyLacksSpecialStatus = 42,
    BattleFlagBit0Clear = 43,
    ReservedSkip = 44,
    AllyHasStatusId = 45,
    PartyHasStatusId = 46,
}

/// <summary>
/// Retail monster AI counter-attack trigger kinds (<c>SCUS_972.03 0x0021C3E8..0x0021C8A0</c>,
/// decoded from <c>BTL/BTLMON.BIN</c> sub-block 8 <c>+0x0A</c>).
/// </summary>
public enum Wild3MonsterCounterKind : short
{
    None = 0,
    OnPhysical = 64,
    OnMagic = 65,
    OnElementBit = 66,
    OnSpecificAction = 67,
    /// <summary>Retail <c>SCUS_972.03 0x0021C4D0..0x0021C508</c>: triggers when <c>rand() % 100 &lt; CounterChance</c> AND elemental affinity result == 1 (Weakness hit).</summary>
    OnHitLanded = 68,
    OnAnyAttack = 69,
    OnStatused = 70,
    /// <summary>Retail <c>SCUS_972.03 0x0021C898..0x0021C8E4</c>: triggers when elemental affinity result != 1 (non-Weakness hit).</summary>
    OnNonHit = 71,
}

/// <summary>
/// One paired monster action &amp; AI rule decoded from <c>BTL/BTLMON.BIN</c> sub-block 7 (<c>+0x170 + slot * 0x74</c>)
/// and sub-block 8 (<c>form * 0x100 + slot * 0x10</c>).
/// </summary>
public readonly record struct Wild3MonsterAiRule(
    int SlotIndex,
    int ActionId,
    int ProbabilityPercent,
    Wild3MonsterAiCondition Condition,
    short Param1,
    short Param2,
    Wild3MonsterCounterKind CounterKind,
    short CounterChance,
    short CounterParam2,
    ushort ApproachMode = 0,
    ushort AnimId = 0,
    short AimBonusPercent = 0,
    short StatusChancePercent = 75,
    ushort HitCount = 1,
    ushort FirstImpactFrame = 1)
{
    /// <summary>Secondary normal-turn AI condition stored in sub-block 8 <c>+0x0A</c> when <c>1..63</c> (otherwise <see cref="Wild3MonsterAiCondition.None"/>).</summary>
    public Wild3MonsterAiCondition SecondaryCondition =>
        (short)CounterKind is > 0 and < 64 ? (Wild3MonsterAiCondition)(short)CounterKind : Wild3MonsterAiCondition.None;

    /// <summary>True when <see cref="SecondaryCondition"/> carries an active normal-turn AI condition (e.g. Amon <c>PartyHasBuff</c>, Janus <c>AliveAlliesAtLeast</c>, Todd <c>AllyHpPercentRange</c>).</summary>
    public bool HasSecondaryTurnCondition => SecondaryCondition is > Wild3MonsterAiCondition.None
        and not (Wild3MonsterAiCondition.DeathOrScripted or Wild3MonsterAiCondition.CounterOnly or Wild3MonsterAiCondition.ReservedSkip);

    /// <summary>True when this slot belongs to the normal unconditional random turn pool (<c>Condition == 0</c> and no active secondary condition).</summary>
    public bool IsNormalRandomPool => ActionId > 0 && Condition == Wild3MonsterAiCondition.None && !HasSecondaryTurnCondition;

    /// <summary>True when retail skips this slot during normal turn selection (<c>Condition 22/23/44</c>).</summary>
    public bool IsReactionOnly => Condition is Wild3MonsterAiCondition.DeathOrScripted
        or Wild3MonsterAiCondition.CounterOnly
        or Wild3MonsterAiCondition.ReservedSkip;

    /// <summary>True when this slot is a retail on-death / scripted reaction rule (<c>Condition == CounterOnly</c> with secondary <c>22</c> or <c>23</c>).</summary>
    public bool IsDeathReactionRule => ActionId > 0
        && Condition == Wild3MonsterAiCondition.CounterOnly
        && SecondaryCondition is Wild3MonsterAiCondition.DeathOrScripted or Wild3MonsterAiCondition.CounterOnly;

    /// <summary>True when this slot carries an active retail counter-attack trigger (<c>64..71</c>).</summary>
    public bool HasCounterRule => ActionId > 0
        && CounterKind is >= Wild3MonsterCounterKind.OnPhysical and <= Wild3MonsterCounterKind.OnNonHit
        && (CounterKind is Wild3MonsterCounterKind.OnSpecificAction or Wild3MonsterCounterKind.OnNonHit || CounterChance > 0);
}

/// <summary>
/// Authoritative battle snapshot evaluated by <see cref="Wild3MonsterArchive.SelectNormalTurnSlot"/>
/// (<c>SCUS_972.03 0x0021B150..0x0021BA28</c>).
/// </summary>
public readonly record struct Wild3MonsterAiContext(
    int BattleTurn,
    int SelfHpPercent,
    int SelfMonsterId,
    int AliveAllies,
    int AliveParty,
    int KoAllies = 0,
    int KoParty = 0,
    IReadOnlyList<int>? AllyHpPercents = null,
    IReadOnlyList<int>? PartyHpPercents = null,
    IReadOnlyList<int>? AliveAllyMonsterIds = null,
    bool SelfHasBuff = false,
    bool AllyHasBuff = false,
    bool PartyHasBuff = false,
    bool SelfHasDebuff = false,
    bool AllyHasDebuff = false,
    bool PartyHasDebuff = false,
    bool SelfHasSpecialStatus = false,
    bool AllyHasSpecialStatus = false,
    bool PartyHasSpecialStatus = false,
    bool SelfHasStatusCondition = false,
    bool HasLastTarget = false,
    bool HasLastAttacker = false,
    bool BattleFlagBit0Set = false,
    Func<int, int>? ReadBattleCounter = null,
    Func<int, bool>? SelfHasBuffId = null,
    Func<int, bool>? SelfHasDebuffId = null,
    Func<int, bool>? SelfHasStatusId = null,
    Func<int, bool>? AllyHasStatusId = null,
    Func<int, bool>? PartyHasBuffId = null,
    Func<int, bool>? PartyHasDebuffId = null,
    Func<int, bool>? PartyHasStatusId = null,
    Func<int, int, int>? FindAllyInHpRange = null,
    Func<int, int, int>? FindPartyInHpRange = null,
    Func<int>? FindAllyWithBuff = null,
    Func<int>? FindAllyWithDebuff = null,
    Func<int>? FindAllyWithSpecialStatus = null,
    Func<int, int>? FindAllyWithStatusId = null,
    Func<int, int>? FindAllyByMonsterId = null,
    Func<int>? FindPartyWithBuff = null,
    Func<int, int>? FindPartyWithBuffId = null,
    Func<int>? FindPartyWithDebuff = null,
    Func<int, int>? FindPartyWithDebuffId = null,
    Func<int>? FindPartyWithSpecialStatus = null,
    Func<int, int>? FindPartyWithStatusId = null,
    Func<int, int>? FindAllyLackingBuffId = null,
    Func<int, bool>? SelfLacksBuffId = null,
    Func<int>? FindPartyWithoutStatus = null,
    int? IncapacitatedParty = null,
    bool IsFirstToActInRound = false,
    bool IsLastToActInRound = false);

/// <summary>
/// Decoded retail monster stats from sub-block 7 (8,896 bytes) of a <c>BTL/BTLMON.BIN</c> monster entry:
/// <c>+0x00</c> HP, <c>+0x04</c> Gella, <c>+0x08</c> EXP, <c>+0x18..+0x24</c> ATP/DFP/MAG/MGR/AIM/EVA/RFX,
/// and <c>+0x2C</c> Level. The monster's actions follow as records 0x74 bytes apart from <c>+0x184</c>, each opening
/// with its number in the executable's table of skill names (Gob's first is 209, "Reckless"); a zero ends them.
/// </summary>
public readonly record struct Wild3MonsterStats(
    int MonsterId,
    int MaxHp,
    int Exp,
    int Gella,
    int Level,
    int Atp,
    int Dfp,
    int Mag,
    int Mgr,
    int Aim,
    int Eva,
    int Rfx,
    int DropItemId = -1,
    int DropRate = 0,
    int StealItemId = -1,
    int StealRate = 0,
    Wild3Element WeakElement = Wild3Element.None,
    Wild3Element ResistElement = Wild3Element.None,
    Wild3ElementAffinities Affinities = default,
    int[]? Actions = null,
    int StealItem2Id = -1,
    int StealRate2 = 0,
    int RareDropItemId = -1,
    int RareDropRate = 0,
    int UndeadRate = 0,
    int EraserRate = 100,
    int GravRate = 100,
    int WeakenRate = 100,
    int CopyAbilityRate = 100,
    int SynchronizerRate = 100,
    int ExploderRate = 100,
    int LifedrainRate = 100,
    int FallenRate = 100,
    int AttDownRate = 100,
    int DefDownRate = 100,
    int MagDownRate = 100,
    int MgrDownRate = 100,
    int AimDownRate = 100,
    int EvaDownRate = 100,
    int RfxDownRate = 100,
    int DiseaseRate = 100,
    int PoisonRate = 100,
    int SleepRate = 100,
    int ParalysisRate = 100,
    int ConfusionRate = 100,
    int GlassRate = 100,
    int BronzeRate = 100,
    int AmnesiaRate = 100,
    int MiseryRate = 100,
    Wild3MonsterAiRule[]? AiRules = null,
    int FormIndex = 0,
    Wild3MonsterTraits TraitFlags = Wild3MonsterTraits.None,
    Wild3MonsterStartBuffs StartBuffs = Wild3MonsterStartBuffs.None,
    float ModelScale = 1f,
    float OverheadAnchorY = 0f,
    Wild3MonsterBehaviorFlags BehaviorFlags = Wild3MonsterBehaviorFlags.None,
    float SpectralAlpha = 1f,
    float BodyRadius = 0f,
    float ShadowRadius = 0f,
    float MoveSpeed = 80f,
    float HitAnchorY = 0f,
    short BossDeathAnimId = 0);

/// <summary>
/// Wild Arms 3's battle monster archive (<c>BTL/BTLMON.BIN</c>): 440 monster entries indexed by the sector table at
/// <c>0x002E8EF8</c> in <c>SCUS_972.03</c>. Each monster holds a <c>0x01D00000</c>-based sub-block table where
/// sub-block 5 is the 256-colour PS2 RGBA palette (1,024 bytes) and sub-block 6 is the LZSS-compressed 8bpp texture
/// sheet expanded by <see cref="Wild3PackedBlock.Expand"/>.
/// </summary>
public sealed class Wild3MonsterArchive
{
    public const string File = "BTL/BTLMON.BIN";
    public const uint SectorTableAddress = 0x002E8EF8;
    public const uint ArchiveBase = 0x01D00000;
    public const int EntryCount = 440;
    public const int SectorBytes = 2048;
    /// <summary>
    /// Sub-block 7 layout: 4 forms × <c>0x8B0</c> bytes = 8,896 bytes; each form holds 16 action slots starting at
    /// <c>+0x170</c> with stride <c>0x74</c> (<c>0x170 + 16 * 0x74 == 0x8B0</c>) and <c>int16 ActionId</c> at <c>+0x14</c> (<c>+0x184</c>).
    /// Sub-block 8 layout: 4 forms × 16 rules × 16 bytes = 1,024 bytes.
    /// </summary>
    public const int ActionFirst = 0x184, ActionSlotBase = 0x170, ActionIdSlotOffset = 0x14, ActionStride = 0x74;
    public const int FormBytes = 0x8B0, FormCount = 4, FormActionSlots = 16, StatsBytes = FormBytes * FormCount;
    public const int AiFormBytes = 0x100, AiRuleBytes = 0x10, AiBlockBytes = AiFormBytes * FormCount;

    private readonly uint[] _sectors = new uint[EntryCount];
    private readonly uint _totalSectors;

    /// <summary>The 440 monster sector offsets read from <c>0x002E8EF8</c>.</summary>
    public IReadOnlyList<uint> Sectors => _sectors;

    public Wild3MonsterArchive(byte[] executable, long archiveByteLength)
    {
        int tableOff = (int)(SectorTableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        _totalSectors = (uint)(archiveByteLength / SectorBytes);
        for (int i = 0; i < EntryCount; i++)
            _sectors[i] = BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + i * 4, 4));
    }

    private byte[]? ReadEntrySlice(Stream btlMonStream, int monsterId, int minBytes, out int read)
    {
        read = 0;
        if (monsterId < 0 || monsterId >= EntryCount) return null;
        uint s0 = _sectors[monsterId];
        uint s1 = monsterId + 1 < EntryCount ? _sectors[monsterId + 1] : _totalSectors;
        if (s1 <= s0) return null;
        byte[] data = new byte[(int)((s1 - s0) * SectorBytes)];
        btlMonStream.Seek((long)s0 * SectorBytes, SeekOrigin.Begin);
        while (read < data.Length)
        {
            int n = btlMonStream.Read(data, read, data.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read >= minBytes ? data : null;
    }

    /// <summary>Reads and decodes the 8-bit indexed texture + 256-colour palette for <paramref name="monsterId"/>.</summary>
    public Wild3MonsterTexture? DecodeTexture(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return null;

        int p4 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4 * 4, 4)) - ArchiveBase);
        int p5 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(5 * 4, 4)) - ArchiveBase);
        int p6 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(6 * 4, 4)) - ArchiveBase);
        int p7 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(7 * 4, 4)) - ArchiveBase);
        if (p5 < 0 || p6 <= p5 || p7 <= p6 || p7 > read || p6 - p5 < 1024) return null;

        ReadOnlySpan<byte> palette = data.AsSpan(p5, 1024);
        byte[] compressed = new byte[p7 - p6];
        Buffer.BlockCopy(data, p6, compressed, 0, compressed.Length);
        byte[] indices = new Wild3PackedBlock(compressed).Expand();
        if (indices.Length < 256) return null;

        int width = 256;
        if (p4 >= 0 && p4 + 8 <= read)
        {
            int hdrW = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p4 + 2, 2));
            if (hdrW is 64 or 128 or 256 or 512 or 1024 && indices.Length >= hdrW)
                width = hdrW;
        }
        int height = indices.Length / width;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            // PS2 CSM1 8bpp CLUT unswizzle: blocks 8..15 and 16..23 are swapped in every 32-entry group.
            int ci = indices[i];
            int blk = ci & 0x18;
            if (blk == 0x08) ci += 8;
            else if (blk == 0x10) ci -= 8;
            int palIdx = ci * 4;
            int dst = i * 4;
            rgba[dst] = palette[palIdx];
            rgba[dst + 1] = palette[palIdx + 1];
            rgba[dst + 2] = palette[palIdx + 2];
            rgba[dst + 3] = (byte)Math.Min(255, palette[palIdx + 3] * 2);
        }
        return new Wild3MonsterTexture(monsterId, width, height, rgba);
    }

    /// <summary>Reads and decodes retail monster stats (form 0) and sub-block 8 AI rules of <paramref name="monsterId"/>.</summary>
    public Wild3MonsterStats? DecodeStats(Stream btlMonStream, int monsterId) =>
        DecodeFormStats(btlMonStream, monsterId, 0);

    /// <summary>Reads and decodes all active retail forms (<c>0..3</c>, <c>0x8B0</c> stride) of <paramref name="monsterId"/>.</summary>
    public IReadOnlyList<Wild3MonsterStats> DecodeAllForms(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return [];
        var forms = new List<Wild3MonsterStats>(FormCount);
        for (int f = 0; f < FormCount; f++)
        {
            if (DecodeFormFromSlice(data, read, monsterId, f) is { } st && (f == 0 || (st.Actions is { Length: > 0 })))
                forms.Add(st);
        }
        return forms;
    }

    /// <summary>Reads and decodes retail monster stats and sub-block 8 AI rules for <paramref name="formIndex"/> (<c>0..3</c>).</summary>
    public Wild3MonsterStats? DecodeFormStats(Stream btlMonStream, int monsterId, int formIndex)
    {
        if (formIndex < 0 || formIndex >= FormCount) return null;
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return null;
        return DecodeFormFromSlice(data, read, monsterId, formIndex);
    }

    private static Wild3MonsterStats? DecodeFormFromSlice(byte[] data, int read, int monsterId, int formIndex)
    {
        int p7 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(7 * 4, 4)) - ArchiveBase);
        int formBase = p7 + formIndex * FormBytes;
        if (p7 < 0 || formBase < 0 || formBase + 0x58 > read) return null;

        int p8 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8 * 4, 4)) - ArchiveBase);
        int aiFormBase = p8 + formIndex * AiFormBytes;
        bool hasAi = p8 >= 0 && aiFormBase >= 0 && aiFormBase + AiFormBytes <= read;

        ReadOnlySpan<byte> s = data.AsSpan(formBase, Math.Min(FormBytes, read - formBase));
        int hp = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x00, 4));
        // Gella before EXP: the longplay's two Gobs (2 and 1 here) pay 4 Gella and 2 EXP
        int gella = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x04, 4));
        int exp = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x08, 4));
        int atp = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x18, 2));
        int dfp = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1A, 2));
        int mag = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1C, 2));
        int mgr = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1E, 2));
        int aim = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x20, 2));
        int eva = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x22, 2));
        int rfx = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x24, 2));
        // items and their chances in percent: +0x0C with +0x0E, then +0x10 and +0x12 with +0x14 and +0x16. Gob holds
        // Heal Berry at 7, Heal Berry at 30 and Potion Berry at 15; the longplay's Gobs leave a Heal Berry. The first
        // pair is the drop: the executable's victory (0x1FF6C4) draws rand % 100 against +0x0E and, under it, adds the
        // +0x0C item to the spoils, at most 24 (0x5BECEE). The second pair is taken as the steal.
        int dropItem = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x0C, 2));
        int dropRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x0E, 2));
        int stealItem = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x10, 2));
        int stealItem2 = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x12, 2));
        int stealRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x14, 2));
        int stealRate2 = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x16, 2));
        // SCUS_972.03 0x001FF430..0x001FF6A4: rare drop item (+0x2E) and rate (+0x30), rolled before +0x0C/+0x0E
        int rareDropItem = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x2E, 2));
        int rareDropRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x30, 2));
        if (dropItem == 0xFFFF) dropRate = 0;
        if (stealItem == 0xFFFF) stealRate = 0;
        if (stealItem2 == 0xFFFF) stealRate2 = 0;
        if (rareDropItem == 0xFFFF) rareDropRate = 0;
        int level = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x2C, 2));
        if (hp <= 0) return null;
        var actions = new List<int>(FormActionSlots);
        var aiRules = new List<Wild3MonsterAiRule>(FormActionSlots);
        for (int slot = 0; slot < FormActionSlots; slot++)
        {
            int slotBase = formBase + ActionSlotBase + slot * ActionStride;
            int at = slotBase + ActionIdSlotOffset;
            if (at + 2 > read || at + 2 > formBase + FormBytes) break;
            int action = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at, 2));
            if (action == 0) break;
            actions.Add(action);
            // SCUS_972.03 0x0014AE3C (+0x16 approach), 0x001FA2F8 (+0x1C animId), 0x00204358 (+0x38 AIM bonus %), 0x0020B260 (+0x3C status chance %).
            ushort approachMode = slotBase + 0x18 <= read ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(slotBase + 0x16, 2)) : (ushort)0;
            ushort animId = slotBase + 0x1E <= read ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(slotBase + 0x1C, 2)) : (ushort)0;
            short aimBonus = slotBase + 0x3A <= read ? BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(slotBase + 0x38, 2)) : (short)0;
            short statusChance = slotBase + 0x3E <= read ? BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(slotBase + 0x3C, 2)) : (short)75;
            // SCUS_972.03 0x0014AE80..0x0014AEB8: BTLMON ActionSlot +0x22 multi-hit strike count (1..7, 77 skills) & +0x24 first 60Hz impact frame.
            ushort rawHits = slotBase + 0x24 <= read ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(slotBase + 0x22, 2)) : (ushort)1;
            ushort hitCount = rawHits > 0 ? rawHits : (ushort)1;
            ushort firstImpactFrame = slotBase + 0x26 <= read ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(slotBase + 0x24, 2)) : (ushort)1;
            if (hasAi)
            {
                ReadOnlySpan<byte> r = data.AsSpan(aiFormBase + slot * AiRuleBytes, AiRuleBytes);
                int prob = r[0] >> 1; // SCUS_972.03 0x0021B1AC..0x0021B1B4: (b0 << 56) >> 57
                var cond = (Wild3MonsterAiCondition)BinaryPrimitives.ReadInt16LittleEndian(r.Slice(2, 2));
                short p1 = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(4, 2));
                short p2 = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(6, 2));
                var counterKind = (Wild3MonsterCounterKind)BinaryPrimitives.ReadInt16LittleEndian(r.Slice(10, 2));
                short counterChance = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(12, 2));
                short counterParam2 = BinaryPrimitives.ReadInt16LittleEndian(r.Slice(14, 2));
                aiRules.Add(new Wild3MonsterAiRule(slot, action, prob, cond, p1, p2, counterKind, counterChance, counterParam2, approachMode, animId, aimBonus, statusChance, hitCount, firstImpactFrame));
            }
            else
            {
                aiRules.Add(new Wild3MonsterAiRule(slot, action, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0, approachMode, animId, aimBonus, statusChance, hitCount, firstImpactFrame));
            }
        }

        // each element's value is a set of bits, which the executable (0x201450) tests in this order: 32 and 16 (no
        // damage, with an effect), 8 absorb, 4 null, 2 resist, 1 weak
        static Wild3Affinity ToAffinity(ushort raw) =>
            (raw & 0x20) != 0 ? Wild3Affinity.Active100
            : (raw & 0x10) != 0 ? Wild3Affinity.Active50
            : (raw & 8) != 0 ? Wild3Affinity.Absorb
            : (raw & 4) != 0 ? Wild3Affinity.Null
            : (raw & 2) != 0 ? Wild3Affinity.Resist
            : (raw & 1) != 0 ? Wild3Affinity.Weak
            : Wild3Affinity.Normal;
        // SCUS_972.03 0x00201450 & 0x00202A10..0x00202F60: exact 8-element BTLMON.BIN +0x48..+0x56 order:
        // +0x48 Fire (0x01), +0x4A Ice (0x02), +0x4C Earth (0x04), +0x4E Wind (0x08),
        // +0x50 Water (0x10), +0x52 Thunder (0x20), +0x54 Light (0x40), +0x56 Dark (0x80).
        var aff = new Wild3ElementAffinities(
            Fire: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x48, 2))),
            Water: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x50, 2))),
            Wind: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4E, 2))),
            Earth: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4C, 2))),
            Light: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x54, 2))),
            Dark: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x56, 2))),
            Ice: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4A, 2))),
            Thunder: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x52, 2))));

        ReadOnlySpan<Wild3Element> allElems =
            [Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind, Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark];
        Wild3Element weak = Wild3Element.None;
        Wild3Element resist = Wild3Element.None;
        foreach (Wild3Element elem in allElems)
        {
            Wild3Affinity a = aff.Of(elem);
            if (a == Wild3Affinity.Weak && weak == Wild3Element.None) weak = elem;
            else if (a is Wild3Affinity.Resist or Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100 && resist == Wild3Element.None) resist = elem;
        }

        // SCUS_972.03 0x002082E4..0x00208638 & 0x0020B900: BTLMON.BIN sub-block 7 +0x66..+0x86 vulnerability table (0..100%)
        int undeadRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x66, 2)) : 0;
        int eraserRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x6A, 2)) : 100;
        int gravRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x6C, 2)) : 100;
        int weakenRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x6E, 2)) : 100;
        int copyAbilityRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x70, 2)) : 100;
        int syncRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x72, 2)) : 100;
        int exploderRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x74, 2)) : 100;
        int lifedrainRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x76, 2)) : 100;
        int fallenRate = s.Length >= 0x88 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x86, 2)) : 100;
        // SCUS_972.03 0x0020AAE8..0x0020B788: BTLMON.BIN sub-block 7 debuff (+0x58..+0x64) & status (+0x78..+0x8C) vulnerabilities
        int attDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x58, 2)) : 100;
        int defDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x5A, 2)) : 100;
        int magDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x5C, 2)) : 100;
        int mgrDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x5E, 2)) : 100;
        int aimDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x60, 2)) : 100;
        int evaDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x62, 2)) : 100;
        int rfxDownRate = s.Length >= 0x66 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x64, 2)) : 100;
        int diseaseRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x78, 2)) : 100;
        int poisonRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x7A, 2)) : 100;
        int sleepRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x7C, 2)) : 100;
        int paralysisRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x7E, 2)) : 100;
        int confusionRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x80, 2)) : 100;
        int glassRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x82, 2)) : 100;
        int bronzeRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x84, 2)) : 100;
        int amnesiaRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x8A, 2)) : 100;
        int miseryRate = s.Length >= 0x8E ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x8C, 2)) : 100;
        // SCUS_972.03 0x0014972C / 0x0016FC9C / 0x00204B64 / 0x0020CDD4 / 0x00213E5C / 0x002140F8:
        // BTLMON.BIN sub-block 7 byte +0xA8 combat trait bitfield (InnateReflect/MagicImmune/PhysicalGuard/PhysicalImmune/Armored/UndeadBody).
        var traitFlags = s.Length > 0xA8 ? (Wild3MonsterTraits)s[0xA8] : Wild3MonsterTraits.None;
        // SCUS_972.03 0x0016FAB4..0x0016FC94: BTLMON.BIN sub-block 7 +0xAA..+0xBA == 100 innate battle-start buffs (+0xB2 skipped in retail).
        Wild3MonsterStartBuffs startBuffs = Wild3MonsterStartBuffs.None;
        if (s.Length >= 0xBC)
        {
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xAA, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.AttackUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xAC, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.DefenseUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xAE, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.MagicUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xB0, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.MagicDefenseUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xB4, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.EvaUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xB6, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.SpeedUp;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xB8, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.Reflect;
            if (BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0xBA, 2)) == 100) startBuffs |= Wild3MonsterStartBuffs.StatusLock;
        }
        // SCUS_972.03 0x0021ECBC / 0x0021FC7C / 0x002418C8: BTLMON.BIN sub-block 7 float32 +0xE0 retail 3D model scale (0.40..8.00).
        float modelScale = 1f;
        if (s.Length >= 0xE4)
        {
            float rawScale = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0xE0, 4)));
            if (float.IsFinite(rawScale) && rawScale > 0.05f && rawScale <= 20f)
                modelScale = rawScale;
        }
        // SCUS_972.03 0x001B2C78 / 0x0014B8BC: BTLMON.BIN sub-block 7 float32 +0xE8 body collision radius (20..120+ PS2 units) & +0xF0 shadow/reticle radius.
        float bodyRadius = 0f;
        float shadowRadius = 0f;
        if (s.Length >= 0xF4)
        {
            float rawBody = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0xE8, 4)));
            if (float.IsFinite(rawBody) && rawBody >= 5f && rawBody <= 500f) bodyRadius = rawBody;
            float rawShadow = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0xF0, 4)));
            if (float.IsFinite(rawShadow) && rawShadow >= 5f && rawShadow <= 500f) shadowRadius = rawShadow;
        }
        // SCUS_972.03 0x00192E8C: BTLMON.BIN sub-block 7 float32 +0xE4 Cross-Fire movement speed (0.0 stationary, 80.0 standard, 320.0 fast).
        float moveSpeed = 80f;
        if (s.Length >= 0xE8)
        {
            float rawSpeed = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0xE4, 4)));
            if (float.IsFinite(rawSpeed) && rawSpeed >= 0f && rawSpeed <= 1000f)
                moveSpeed = rawSpeed;
        }
        // BTLMON.BIN sub-block 7 float32 +0xFC: PS2 Y-down overhead target/status anchor height (-110..-360 -> 110..360 PS2 units).
        float overheadAnchorY = 0f;
        if (s.Length >= 0x100)
        {
            float rawAnchorY = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0xFC, 4)));
            if (float.IsFinite(rawAnchorY) && rawAnchorY <= -20f && rawAnchorY >= -600f)
                overheadAnchorY = -rawAnchorY;
        }
        // BTLMON.BIN sub-block 7 float32 +0x100: PS2 Y-down body-center impact/hit VFX anchor height (-5..-200 -> 5..200 PS2 units, 221 monsters).
        float hitAnchorY = 0f;
        if (s.Length >= 0x104)
        {
            float rawHitY = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(s.Slice(0x100, 4)));
            if (float.IsFinite(rawHitY) && rawHitY <= -5f && rawHitY >= -600f)
                hitAnchorY = -rawHitY;
        }
        // SCUS_972.03 0x00200D7C / 0x0024A994: BTLMON.BIN sub-block 7 s16 +0x138 dedicated boss death animation track (72 bosses).
        short bossDeathAnimId = s.Length >= 0x13A ? BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0x138, 2)) : (short)0;
        // SCUS_972.03 0x001A2E30 / 0x0016FCC4 / 0x001F5A18 / 0x0014B1DC / 0x00200D30 / 0x001F50B0 / 0x001DB564: BTLMON.BIN sub-block 7 u16 +0xDC monster behavior flags.
        var behaviorFlags = s.Length >= 0xDE
            ? (Wild3MonsterBehaviorFlags)(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0xDC, 2)) & 0x02B7)
            : Wild3MonsterBehaviorFlags.None;
        // SCUS_972.03 0x001DB564..0x001DB5E4: Spectral (0x0200) monsters compute PS2 GS alpha = ((s16[+0x14E] - 11) * 5 * 256) / 100 (0..128 -> 0..1).
        float spectralAlpha = 1f;
        if (behaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Spectral) && s.Length >= 0x150)
        {
            int rawAlpha = BinaryPrimitives.ReadInt16LittleEndian(s.Slice(0x14E, 2));
            int ps2Alpha = ((rawAlpha - 11) * 5 * 256) / 100;
            if (ps2Alpha > 0) spectralAlpha = Math.Clamp(ps2Alpha / 128f, 0.25f, 0.90f);
        }

        return new Wild3MonsterStats(
            monsterId, hp, exp, gella, Math.Max(1, level), atp, dfp, mag, mgr, aim, eva, rfx,
            dropRate > 0 ? dropItem : -1, dropRate,
            stealRate > 0 ? stealItem : -1, stealRate,
            weak, resist, aff, actions.ToArray(),
            stealRate2 > 0 ? stealItem2 : -1, stealRate2,
            rareDropRate > 0 ? rareDropItem : -1, rareDropRate,
            undeadRate, eraserRate, gravRate, weakenRate, copyAbilityRate, syncRate, exploderRate, lifedrainRate, fallenRate,
            attDownRate, defDownRate, magDownRate, mgrDownRate, aimDownRate, evaDownRate, rfxDownRate,
            diseaseRate, poisonRate, sleepRate, paralysisRate, confusionRate, glassRate, bronzeRate, amnesiaRate, miseryRate,
            aiRules.ToArray(), formIndex, traitFlags, startBuffs, modelScale, overheadAnchorY, behaviorFlags, spectralAlpha, bodyRadius, shadowRadius,
            moveSpeed, hitAnchorY, bossDeathAnimId);
    }

    /// <summary>
    /// Evaluates the retail monster normal-turn AI rule loop (<c>SCUS_972.03 0x0021B150..0x0021BA28</c>) over
    /// <paramref name="rules"/> and returns the selected slot index (<c>-1</c> if <paramref name="rules"/> is empty).
    /// Conditional rules (<c>1..46</c>, skipping <c>22/23/44</c>) are evaluated in slot order first; if none fire,
    /// a slot with <see cref="Wild3MonsterAiCondition.None"/> is chosen uniformly at random.
    /// </summary>
    public static int SelectNormalTurnSlot(
        IReadOnlyList<Wild3MonsterAiRule> rules,
        in Wild3MonsterAiContext ctx,
        Func<int, int> nextRand) =>
        SelectNormalTurnSlot(rules, ctx, nextRand, out _, out _);

    /// <summary>
    /// Evaluates the retail monster normal-turn AI rule loop (<c>SCUS_972.03 0x0021B150..0x0021BBD0</c>) and also
    /// returns the specific matched party member (<paramref name="matchedPartyIndex"/>, <c>0..3</c>) or matched enemy
    /// ally (<paramref name="matchedAllyIndex"/>) written to <c>-0x7028(gp)</c> by the triggering condition.
    /// </summary>
    public static int SelectNormalTurnSlot(
        IReadOnlyList<Wild3MonsterAiRule> rules,
        in Wild3MonsterAiContext ctx,
        Func<int, int> nextRand,
        out int matchedPartyIndex,
        out int matchedAllyIndex)
    {
        matchedPartyIndex = -1;
        matchedAllyIndex = -1;
        if (rules.Count == 0) return -1;
        static bool InRange(int val, int a, int b) => a <= b ? (val >= a && val <= b) : (val >= b && val <= a);
        static bool AnyInRange(IReadOnlyList<int>? list, int a, int b)
        {
            if (list is null) return false;
            for (int i = 0; i < list.Count; i++)
                if (InRange(list[i], a, b)) return true;
            return false;
        }

        static bool EvalCondition(
            Wild3MonsterAiCondition cond, int p1, int p2, in Wild3MonsterAiContext ctx, Func<int, int> nextRand,
            ref int partyMatch, ref int allyMatch)
        {
            switch (cond)
            {
                case Wild3MonsterAiCondition.BattleTurnEquals: return ctx.BattleTurn == p1;
                case Wild3MonsterAiCondition.BattleTurnModuloEquals: return p1 != 0 && (ctx.BattleTurn % p1) == p2;
                case Wild3MonsterAiCondition.SelfHpPercentRange: return InRange(ctx.SelfHpPercent, p1, p2);
                case Wild3MonsterAiCondition.AllyHpPercentRange:
                    if (ctx.FindAllyInHpRange is not null)
                    {
                        int idx = ctx.FindAllyInHpRange(p1, p2);
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return AnyInRange(ctx.AllyHpPercents, p1, p2);
                case Wild3MonsterAiCondition.PartyHpPercentRange:
                    if (ctx.FindPartyInHpRange is not null)
                    {
                        int idx = ctx.FindPartyInHpRange(p1, p2);
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return AnyInRange(ctx.PartyHpPercents, p1, p2);
                case Wild3MonsterAiCondition.AllyKoCount: return InRange(ctx.KoAllies, p1, p2);
                case Wild3MonsterAiCondition.PartyKoCount: return InRange(ctx.KoParty, p1, p2);
                case Wild3MonsterAiCondition.AliveAlliesMax: return InRange(ctx.AliveAllies, 0, p1);
                case Wild3MonsterAiCondition.AlivePartyMax: return InRange(ctx.AliveParty, 0, p1);
                // SCUS_972.03 0x00219700 (Cond 10): self is FIRST in round turn-order array 0x5BECC0[0].
                case Wild3MonsterAiCondition.BattleFieldFlagEquals: return ctx.IsFirstToActInRound;
                // SCUS_972.03 0x00219720 (Cond 11): self is LAST in round turn-order array 0x5BECC0[last].
                case Wild3MonsterAiCondition.BattleScriptSlotEquals: return ctx.IsLastToActInRound;
                case Wild3MonsterAiCondition.SelfHasDebuff: return ctx.SelfHasDebuff;
                case Wild3MonsterAiCondition.AllyHasDebuff:
                    if (ctx.FindAllyWithDebuff is not null)
                    {
                        int idx = ctx.FindAllyWithDebuff();
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.AllyHasDebuff;
                case Wild3MonsterAiCondition.PartyHasDebuff:
                    if (ctx.FindPartyWithDebuff is not null)
                    {
                        int idx = ctx.FindPartyWithDebuff();
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasDebuff;
                case Wild3MonsterAiCondition.BattleTurnAtMost: return ctx.BattleTurn <= p1;
                case Wild3MonsterAiCondition.BattleTurnAtLeast: return ctx.BattleTurn >= p1;
                case Wild3MonsterAiCondition.BattleCounterEquals: return (ctx.ReadBattleCounter?.Invoke(p1) ?? 0) == p2;
                case Wild3MonsterAiCondition.BattleCounterDivisible: return p2 != 0 && (ctx.ReadBattleCounter?.Invoke(p1) ?? 0) is > 0 and var c && (c % p2) == 0;
                case Wild3MonsterAiCondition.BattleCounterAtLeast: return (ctx.ReadBattleCounter?.Invoke(p1) ?? 0) >= p2;
                case Wild3MonsterAiCondition.BattleCounterAtMost: return (ctx.ReadBattleCounter?.Invoke(p1) ?? 0) <= p2;
                case Wild3MonsterAiCondition.AliveAlliesAtLeast: return InRange(ctx.AliveAllies, p1, 12);
                case Wild3MonsterAiCondition.SelfHasSpecificBuff: return ctx.SelfHasBuffId?.Invoke(p1) ?? ctx.SelfHasBuff;
                case Wild3MonsterAiCondition.SelfHasSpecificDebuff: return ctx.SelfHasDebuffId?.Invoke(p1) ?? ctx.SelfHasDebuff;
                case Wild3MonsterAiCondition.SelfHasSpecificStatus: return ctx.SelfHasStatusId?.Invoke(p1) ?? ctx.SelfHasSpecialStatus;
                case Wild3MonsterAiCondition.SelfHasStatusConditionChance: return ctx.SelfHasStatusCondition && nextRand(100) < p1;
                case Wild3MonsterAiCondition.AllyMonsterIdAlive:
                    if (ctx.FindAllyByMonsterId is not null)
                    {
                        int idx = ctx.FindAllyByMonsterId(p1);
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.AliveAllyMonsterIds is { } ids && ContainsValue(ids, p1);
                case Wild3MonsterAiCondition.PartyHasSpecificBuff:
                    if (ctx.FindPartyWithBuffId is not null)
                    {
                        int idx = ctx.FindPartyWithBuffId(p1);
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasBuffId?.Invoke(p1) ?? ctx.PartyHasBuff;
                case Wild3MonsterAiCondition.PartyHasSpecificDebuff:
                    if (ctx.FindPartyWithDebuffId is not null)
                    {
                        int idx = ctx.FindPartyWithDebuffId(p1);
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasDebuffId?.Invoke(p1) ?? ctx.PartyHasDebuff;
                case Wild3MonsterAiCondition.PartyHasSpecificStatus:
                    if (ctx.FindPartyWithStatusId is not null)
                    {
                        int idx = ctx.FindPartyWithStatusId(p1);
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasStatusId?.Invoke(p1) ?? ctx.PartyHasSpecialStatus;
                case Wild3MonsterAiCondition.PartyHasStatusId:
                    // SCUS_972.03 0x0021B8E0 -> 0x00219A60(0, self, p1): Cond 46 checks if SELF LACKS specific buff p1 (0..14).
                    if (ctx.SelfLacksBuffId is not null) return ctx.SelfLacksBuffId(p1);
                    return ctx.SelfHasBuffId is not null ? !ctx.SelfHasBuffId(p1) : !ctx.SelfHasBuff;
                // SCUS_972.03 0x0021B70C -> 0x0021AE70 -> 0x00152650: Cond 32 counts living INCAPACITATED party members (Paralysis/Glass/Sleep/Bronze==5) in [p1, p2].
                case Wild3MonsterAiCondition.AlivePartyInRange: return InRange(ctx.IncapacitatedParty ?? ctx.AliveParty, p1, p2);
                case Wild3MonsterAiCondition.AllAliveEnemiesSameMonsterId: return ctx.AliveAllyMonsterIds is { Count: > 0 } allIds && AllEqual(allIds, ctx.SelfMonsterId);
                case Wild3MonsterAiCondition.SelfHasBuff: return ctx.SelfHasBuff;
                case Wild3MonsterAiCondition.AllyHasBuff:
                    if (ctx.FindAllyWithBuff is not null)
                    {
                        int idx = ctx.FindAllyWithBuff();
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.AllyHasBuff;
                case Wild3MonsterAiCondition.PartyHasBuff:
                    if (ctx.FindPartyWithBuff is not null)
                    {
                        int idx = ctx.FindPartyWithBuff();
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasBuff;
                case Wild3MonsterAiCondition.SelfHasSpecialStatus: return ctx.SelfHasSpecialStatus;
                case Wild3MonsterAiCondition.AllyHasSpecialStatus:
                    if (ctx.FindAllyWithSpecialStatus is not null)
                    {
                        int idx = ctx.FindAllyWithSpecialStatus();
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.AllyHasSpecialStatus;
                case Wild3MonsterAiCondition.PartyHasSpecialStatus:
                    if (ctx.FindPartyWithSpecialStatus is not null)
                    {
                        int idx = ctx.FindPartyWithSpecialStatus();
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.PartyHasSpecialStatus;
                case Wild3MonsterAiCondition.HasLastTarget: return ctx.HasLastTarget;
                case Wild3MonsterAiCondition.HasLastAttacker: return ctx.HasLastAttacker;
                case Wild3MonsterAiCondition.PartyLacksSpecialStatus:
                    // SCUS_972.03 0x0021B878 -> 0x00219F80(2, self): matches first living Drifter with NO status ailment;
                    // on failure (0x21B884), falls through into Cond 43 (!BattleFlagBit0Set at 0x21B89C).
                    if (ctx.FindPartyWithoutStatus is not null)
                    {
                        int idx = ctx.FindPartyWithoutStatus();
                        if (idx >= 0) { partyMatch = idx; return true; }
                        return !ctx.BattleFlagBit0Set;
                    }
                    return !ctx.PartyHasSpecialStatus || !ctx.BattleFlagBit0Set;
                case Wild3MonsterAiCondition.BattleFlagBit0Clear: return !ctx.BattleFlagBit0Set;
                case Wild3MonsterAiCondition.AllyHasStatusId:
                    // SCUS_972.03 0x0021B8BC -> 0x00219A60(1, self, p1): Cond 45 matches first living ally LACKING specific buff p1 (0..14).
                    if (ctx.FindAllyLackingBuffId is not null)
                    {
                        int idx = ctx.FindAllyLackingBuffId(p1);
                        if (idx >= 0) { allyMatch = idx; return true; }
                        return false;
                    }
                    return ctx.SelfHasBuffId is not null ? !ctx.SelfHasBuffId(p1) : !ctx.AllyHasBuff;
                default: return false;
            }
        }

        // Pass 1 (2 attempts, matching SCUS_972.03 0x0021B198..0x0021B940 0xc0(sp) retry): priority-ordered conditional rules,
        // evaluating both primary (+0x02) and secondary (+0x0A) turn conditions before falling back to Condition == 0 random slots.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                Wild3MonsterAiRule rule = rules[i];
                if (rule.ActionId <= 0 || rule.IsReactionOnly)
                    continue;
                bool hasPrimary = rule.Condition != Wild3MonsterAiCondition.None;
                bool hasSecondary = rule.HasSecondaryTurnCondition;
                if (!hasPrimary && !hasSecondary)
                    continue;
                // 0x0021B1D8: slt v0, prob, (rand % 100); bne -> skip
                if (rule.ProbabilityPercent < nextRand(100))
                    continue;

                int pMatch = -1, aMatch = -1;
                bool matched = true;
                if (hasPrimary)
                    matched = EvalCondition(rule.Condition, rule.Param1, rule.Param2, ctx, nextRand, ref pMatch, ref aMatch);
                if (matched && hasSecondary)
                    matched = EvalCondition(rule.SecondaryCondition, rule.CounterChance, rule.CounterParam2, ctx, nextRand, ref pMatch, ref aMatch);
                if (matched)
                {
                    matchedPartyIndex = pMatch;
                    matchedAllyIndex = aMatch;
                    return i;
                }
            }
        }

        // Pass 2: fallback random draw across Condition == 0 slots (SCUS_972.03 0x0021B9BC..0x0021BA14).
        int normalCount = 0;
        for (int i = 0; i < rules.Count; i++)
            if (rules[i].IsNormalRandomPool) normalCount++;
        if (normalCount > 0)
        {
            int pick = nextRand(normalCount);
            for (int i = 0; i < rules.Count; i++)
            {
                if (!rules[i].IsNormalRandomPool) continue;
                if (pick == 0) return i;
                pick--;
            }
        }
        return nextRand(rules.Count);

        static bool ContainsValue(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == value) return true;
            return false;
        }
        static bool AllEqual(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] != value) return false;
            return true;
        }
    }

    /// <summary>
    /// Evaluates the retail monster counter-attack rule loop (<c>SCUS_972.03 0x0021C3D8..0x0021C8F0</c>) against an
    /// incoming attack (<paramref name="incomingCategory"/>: 0 physical, 1 magic/Arcana; <paramref name="incomingElementMask"/>:
    /// 8-bit element mask Fire..Dark) and returns the triggered counter slot index, or <c>-1</c> if none fires.
    /// </summary>
    public static int SelectCounterSlot(
        IReadOnlyList<Wild3MonsterAiRule> rules,
        int incomingCategory,
        byte incomingElementMask,
        int incomingActionId,
        bool incomingHitLanded,
        bool selfHasStatusCondition,
        Func<int, int> nextRand,
        bool? incomingWasWeaknessHit = null)
    {
        // SCUS_972.03 0x002145D8 -> 0x0021C4F8 / 0x0021C898: CounterKind 68 checks affinityResult == 1 (Weakness hit),
        // and CounterKind 71 checks affinityResult != 1 (non-Weakness hit).
        bool isWeaknessHit = incomingWasWeaknessHit ?? incomingHitLanded;
        for (int i = 0; i < rules.Count; i++)
        {
            Wild3MonsterAiRule rule = rules[i];
            if (rule.ActionId <= 0) continue;
            bool fired = rule.CounterKind switch
            {
                Wild3MonsterCounterKind.OnPhysical => incomingCategory == 0 && rule.CounterChance > 0 && nextRand(100) < rule.CounterChance,
                Wild3MonsterCounterKind.OnMagic => incomingCategory == 1 && rule.CounterChance > 0 && nextRand(100) < rule.CounterChance,
                Wild3MonsterCounterKind.OnElementBit => rule.CounterChance >= 0 && rule.CounterChance < 8 && (incomingElementMask & (1 << rule.CounterChance)) != 0,
                Wild3MonsterCounterKind.OnSpecificAction => incomingActionId == rule.CounterChance,
                Wild3MonsterCounterKind.OnHitLanded => isWeaknessHit && rule.CounterChance > 0 && nextRand(100) < rule.CounterChance,
                Wild3MonsterCounterKind.OnAnyAttack => rule.CounterChance > 0 && nextRand(100) < rule.CounterChance,
                Wild3MonsterCounterKind.OnStatused => selfHasStatusCondition && rule.CounterChance > 0 && nextRand(100) < rule.CounterChance,
                Wild3MonsterCounterKind.OnNonHit => !isWeaknessHit,
                _ => false,
            };
            if (fired) return i;
        }
        return -1;
    }

    /// <summary>Reads the PS2 <c>SShd</c> sound bank sizes (HD/BD bytes) from sub-block 1 of <paramref name="monsterId"/>.</summary>
    public Wild3MonsterSfxInfo? DecodeSfxInfo(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return null;
        int p1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4, 4)) - ArchiveBase);
        if (p1 < 0 || p1 + 16 > read) return null;
        if (data[p1 + 12] != 'S' || data[p1 + 13] != 'S' || data[p1 + 14] != 'h' || data[p1 + 15] != 'd') return null;
        int hdBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p1, 4));
        int bdBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p1 + 4, 4));
        return new Wild3MonsterSfxInfo(monsterId, hdBytes, bdBytes);
    }

    /// <summary>
    /// Reads all populated per-monster <c>SShd</c> sound bank references (slots <c>0..3</c>) for <paramref name="monsterId"/>,
    /// pairing each <c>sub[slot]</c> <c>SShd</c> slice with its exact <c>BTL/BTLSE.BIN</c> bank ID from <c>sub[7] + 324 + slot*2</c>
    /// (<c>SCUS_972.03 0x0016B0FC..0x0016B42C</c>, 825/825 exact matches across all 440 monsters).
    /// </summary>
    public IReadOnlyList<Wild3MonsterSfxBankRef> ReadSfxBankRefs(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return [];
        int p7 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(7 * 4, 4)) - ArchiveBase);
        if (p7 < 0 || p7 + 332 > read) return [];
        var refs = new List<Wild3MonsterSfxBankRef>(4);
        for (int slot = 0; slot < 4; slot++)
        {
            int o0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(slot * 4, 4)) - ArchiveBase);
            int o1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((slot + 1) * 4, 4)) - ArchiveBase);
            if (o0 < 0 || o1 <= o0 + 16 || o1 > read) continue;
            if (data[o0 + 12] != (byte)'S' || data[o0 + 13] != (byte)'S' || data[o0 + 14] != (byte)'h' || data[o0 + 15] != (byte)'d') continue;
            int seBank = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p7 + 324 + slot * 2, 2));
            if (seBank < 0 || seBank >= Wild3SfxBank.BattleSfxBankCount) continue;
            int hdBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(o0, 4));
            int bdBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(o0 + 4, 4));
            refs.Add(new Wild3MonsterSfxBankRef(slot, seBank, o0 + 12, o1 - (o0 + 12), hdBytes, bdBytes));
        }
        return refs;
    }

    /// <summary>
    /// Decodes a live polyphonic <see cref="Wild3SfxBank"/> for <paramref name="monsterId"/> slot <paramref name="slot"/>
    /// (<c>0..3</c>), pairing <c>BTL/BTLMON.BIN</c>'s full <c>SShd</c> sub-block with its matching <c>BTL/BTLSE.BIN</c> ADPCM body.
    /// </summary>
    public Wild3SfxBank? LoadSfxBank(
        Stream btlMonStream,
        Stream btlSeStream,
        long btlSeLength,
        byte[] executable,
        int monsterId,
        int slot = 0)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return null;
        int p7 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(7 * 4, 4)) - ArchiveBase);
        if (p7 < 0 || p7 + 332 > read) return null;

        int chosenSlot = -1;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int startSlot = attempt == 0 ? slot : 0;
            int endSlot = attempt == 0 ? slot + 1 : 4;
            for (int s = Math.Clamp(startSlot, 0, 3); s < Math.Clamp(endSlot, 0, 4); s++)
            {
                int o0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(s * 4, 4)) - ArchiveBase);
                int o1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((s + 1) * 4, 4)) - ArchiveBase);
                if (o0 < 0 || o1 <= o0 + 16 || o1 > read) continue;
                if (data[o0 + 12] != (byte)'S' || data[o0 + 13] != (byte)'S' || data[o0 + 14] != (byte)'h' || data[o0 + 15] != (byte)'d') continue;
                int seBank = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p7 + 324 + s * 2, 2));
                if (seBank < 0 || seBank >= Wild3SfxBank.BattleSfxBankCount) continue;
                chosenSlot = s;
                return Wild3SfxBank.ReadArchiveBankWithHeader(
                    executable,
                    Wild3SfxBank.BattleSfxTableAddress,
                    Wild3SfxBank.BattleSfxBankCount,
                    btlSeStream,
                    btlSeLength,
                    seBank,
                    data.AsSpan(o0 + 12, o1 - (o0 + 12)));
            }
            if (chosenSlot >= 0) break;
        }
        return null;
    }

    /// <summary>Decodes sub-block 13 (skeleton), LZSS-expands sub-block 14 (3D mesh), and counts <c>213</c> animation clips.</summary>
    public Wild3MonsterModelInfo? DecodeModelInfo(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 128, out int read) is not { } data) return null;
        int p13 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(13 * 4, 4)) - ArchiveBase);
        int p14 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14 * 4, 4)) - ArchiveBase);
        int p15 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(15 * 4, 4)) - ArchiveBase);
        if (p13 < 0 || p14 <= p13 || p15 <= p14 || p15 > read) return null;
        if (data[p13] != '2' || data[p13 + 1] != '1' || data[p13 + 2] != '6') return null;

        byte[] meshPacked = new byte[p15 - p14];
        Buffer.BlockCopy(data, p14, meshPacked, 0, meshPacked.Length);
        byte[] meshExpanded = new Wild3PackedBlock(meshPacked).Expand();

        int animCount = 0;
        for (int sub = 15; sub + 1 < 64; sub += 2)
        {
            int a = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(sub * 4, 4)) - ArchiveBase);
            int b = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((sub + 1) * 4, 4)) - ArchiveBase);
            if (a >= 0 && b > a + 8 && b <= read && data[a + 5] == '2' && data[a + 6] == '1' && data[a + 7] == '3')
                animCount++;
        }
        return new Wild3MonsterModelInfo(monsterId, p14 - p13, meshExpanded.Length, animCount);
    }

    /// <summary>
    /// Decodes the 3D PS2 VIF/GIF triangle-strip mesh from LZSS-compressed sub-block 14 of <paramref name="monsterId"/>,
    /// returning 3D positions, unit normals, UVs, bone indices, and triangle indices ready for any 3D renderer.
    /// </summary>
    private static Matrix4x4[]? ComputeRestPoseBones(byte[] data, int read, int p13, int p14, int p15, int p16, bool invertPelvisFrame = false, float sampleFrame = 0f)
    {
        if (p13 < 0 || p14 <= p13 + 0x40 || p15 < 0 || p16 <= p15 + 16 || p16 > read) return null;
        if (data[p13] != (byte)'2' || data[p13 + 1] != (byte)'1' || data[p13 + 2] != (byte)'6') return null;

        int boneCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p13 + 4, 2));
        if (boneCount < 1 || boneCount > 256 || p13 + 0x40 + boneCount * 4 > p14) return null;

        byte[] raw15 = new byte[p16 - p15];
        Buffer.BlockCopy(data, p15, raw15, 0, raw15.Length);
        byte[] anm = (raw15.Length >= 16 && raw15[0] == (byte)'2' && raw15[1] == (byte)'1' && raw15[2] == (byte)'3')
            ? raw15
            : new Wild3PackedBlock(raw15).Expand();
        if (anm.Length < 16 || anm[0] != (byte)'2' || anm[1] != (byte)'1' || anm[2] != (byte)'3') return null;

        int anmBones = BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(4, 2));
        int entryCount = Math.Min(boneCount, anmBones) - 1;
        if (entryCount <= 0) return null;

        int hdrEnd = 0x10 + entryCount * 0x20;
        if (hdrEnd > anm.Length) return null;

        var c0 = new int[entryCount];
        var c1 = new int[entryCount];
        var c2 = new int[entryCount];
        int totalKeys = 0;
        for (int i = 0; i < entryCount; i++)
        {
            int o = 0x10 + i * 0x20;
            c0[i] = BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(o, 2));
            c1[i] = BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(o + 2, 2));
            c2[i] = BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(o + 4, 2));
            totalKeys += c0[i] + c1[i] + c2[i];
        }

        int valPos = (hdrEnd + totalKeys * 2 + 3) & ~3;
        int keyPos = hdrEnd;
        var local = new Matrix4x4[boneCount];
        local[0] = Matrix4x4.Identity;
        for (int b = 1; b < boneCount; b++)
            local[b] = Matrix4x4.Identity;

        static void FindBracket(byte[] buf, int kOff, int count, float frame, out int k0, out int k1, out float alpha)
        {
            if (count <= 1 || frame <= 0f) { k0 = 0; k1 = 0; alpha = 0f; return; }
            int firstT = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(kOff, 2));
            if (frame <= firstT) { k0 = 0; k1 = 0; alpha = 0f; return; }
            int lastT = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(kOff + (count - 1) * 2, 2));
            if (frame >= lastT) { k0 = count - 1; k1 = count - 1; alpha = 0f; return; }
            for (int k = 0; k < count - 1; k++)
            {
                int tA = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(kOff + k * 2, 2));
                int tB = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(kOff + (k + 1) * 2, 2));
                if (frame >= tA && frame <= tB)
                {
                    k0 = k; k1 = k + 1;
                    alpha = tB > tA ? (frame - tA) / (tB - tA) : 0f;
                    return;
                }
            }
            k0 = 0; k1 = 0; alpha = 0f;
        }

        for (int i = 0; i < entryCount; i++)
        {
            int stride = c0[i] * 16 + c1[i] * 12 + c2[i] * 12;
            if (valPos + stride > anm.Length || c0[i] < 1 || c1[i] < 1 || c2[i] < 1) break;
            int kOff0 = keyPos;
            int kOff1 = kOff0 + c0[i] * 2;
            int kOff2 = kOff1 + c1[i] * 2;
            keyPos = kOff2 + c2[i] * 2;

            FindBracket(anm, kOff0, c0[i], sampleFrame, out int qk0, out int qk1, out float qa);
            int qo0 = valPos + qk0 * 16;
            var q0 = Quaternion.Normalize(new Quaternion(
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo0, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo0 + 4, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo0 + 8, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo0 + 12, 4))));
            Quaternion q = q0;
            if (qk1 != qk0 && qa > 0f)
            {
                int qo1 = valPos + qk1 * 16;
                var q1 = Quaternion.Normalize(new Quaternion(
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo1, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo1 + 4, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo1 + 8, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(qo1 + 12, 4))));
                q = Quaternion.Slerp(q0, q1, qa);
            }
            if (!float.IsFinite(q.X)) q = Quaternion.Identity;

            int tBase = valPos + c0[i] * 16;
            FindBracket(anm, kOff1, c1[i], sampleFrame, out int tk0, out int tk1, out float ta);
            int to0 = tBase + tk0 * 12;
            var tv = new Vector3(
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to0, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to0 + 4, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to0 + 8, 4)));
            if (tk1 != tk0 && ta > 0f)
            {
                int to1 = tBase + tk1 * 12;
                var tv1 = new Vector3(
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to1, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to1 + 4, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(to1 + 8, 4)));
                tv = Vector3.Lerp(tv, tv1, ta);
            }

            int sBase = tBase + c1[i] * 12;
            FindBracket(anm, kOff2, c2[i], sampleFrame, out int sk0, out int sk1, out float sa);
            int so0 = sBase + sk0 * 12;
            var sv = new Vector3(
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so0, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so0 + 4, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so0 + 8, 4)));
            if (sk1 != sk0 && sa > 0f)
            {
                int so1 = sBase + sk1 * 12;
                var sv1 = new Vector3(
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so1, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so1 + 4, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(so1 + 8, 4)));
                sv = Vector3.Lerp(sv, sv1, sa);
            }
            valPos += stride;

            // Row-vector System.Numerics convention: v_world = v_local * S * R * T * ParentWorld
            if (invertPelvisFrame && i + 1 >= 7) tv = -tv;
            local[i + 1] = Matrix4x4.CreateScale(sv.X, sv.Y, sv.Z)
                * Matrix4x4.CreateFromQuaternion(q)
                * Matrix4x4.CreateTranslation(tv.X, tv.Y, tv.Z);
            int pelvisBone = boneCount > 7 ? data[p13 + 0x40 + 7 * 4] : 2;
            if (invertPelvisFrame && i + 1 == pelvisBone)
                local[i + 1] = Matrix4x4.CreateRotationX(MathF.PI) * local[i + 1];
        }

        var world = new Matrix4x4[boneCount];
        world[0] = local[0];
        for (int b = 1; b < boneCount; b++)
        {
            int parent = data[p13 + 0x40 + b * 4];
            world[b] = (parent < b) ? local[b] * world[parent] : local[b];
        }
        return world;
    }

    private static Dictionary<int, int> ParseDrawBoneMap(byte[] data, int p12, int p13, byte[] mesh)
    {
        var map = new Dictionary<int, int>();
        if (p12 < 0 || p13 <= p12 + 16) return map;
        int len = p13 - p12;
        for (int h = 0; h + 4 <= len && h < 0x80; h += 4)
        {
            int secOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + h, 4));
            if (secOff == 0) break;
            if (secOff < 0 || secOff + 0x20 > len) continue;
            int meshSecOff = (h + 4 <= mesh.Length)
                ? (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(h, 4))
                : 0;
            if (meshSecOff < 0 || meshSecOff >= mesh.Length) meshSecOff = 0;
            int drawCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + secOff + 4, 4));
            int pairOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + secOff + 8, 4));
            if (pairOff < 0x10 || drawCount <= 0 || drawCount > 512) continue;
            int tableBase = p12 + secOff + pairOff;
            for (int d = 0; d < drawCount && tableBase + (d + 1) * 8 <= p13; d++)
            {
                int boneId = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tableBase + d * 8, 4));
                int meshOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tableBase + d * 8 + 4, 4));
                if (meshOff >= 0)
                    map[meshSecOff + meshOff] = boneId;
            }
        }
        return map;
    }

    /// <summary>
    /// Parses per-material byte ranges and 6-bit texture slot indices (<c>matEntry[+12] &amp; 0x3F</c>) from a PS2 model draw table
    /// (<c>SCUS_972.03 0x00166E9C</c>): e.g. <c>0=Body, 1=ARMs</c> on foot (<c>SYS/J00.BIN</c>) and <c>0=Steed, 1=Body, 2=ARMs</c> on horseback.
    /// </summary>
    private static List<(int Start, int End, int TextureSlot)> ParseDrawTextureRanges(byte[] data, int p12, int p13, byte[] mesh)
    {
        var ranges = new List<(int Start, int End, int TextureSlot)>();
        if (p12 < 0 || p13 <= p12 + 16) return ranges;
        int len = p13 - p12;
        for (int h = 0; h + 4 <= len && h < 0x80; h += 4)
        {
            int secOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + h, 4));
            if (secOff == 0) break;
            if (secOff < 0 || secOff + 0x14 > len) continue;
            int meshSecOff = (h + 4 <= mesh.Length)
                ? (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(h, 4))
                : 0;
            if (meshSecOff < 0 || meshSecOff >= mesh.Length) continue;
            int matCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + secOff + 12, 4));
            int matOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p12 + secOff + 16, 4));
            if (matCount <= 0 || matCount > 64 || matOff < 0x20) continue;
            int matBase = p12 + secOff + matOff;
            for (int m = 0; m < matCount && matBase + (m + 1) * 16 <= p13; m++)
            {
                int relStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(matBase + m * 16 + 4, 4));
                int byteLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(matBase + m * 16 + 8, 4));
                int texSlot = data[matBase + m * 16 + 12] & 0x3F;
                if (relStart >= 0 && byteLen > 0)
                    ranges.Add((meshSecOff + relStart, meshSecOff + relStart + byteLen, texSlot));
            }
        }
        return ranges;
    }

    private static int ResolveTextureSlot(List<(int Start, int End, int TextureSlot)>? ranges, int meshOffset)
    {
        if (ranges is null || ranges.Count == 0) return 0;
        for (int i = 0; i < ranges.Count; i++)
        {
            var r = ranges[i];
            if (meshOffset >= r.Start && meshOffset < r.End)
                return r.TextureSlot;
        }
        return 0;
    }

    private static Wild3MonsterMesh? DecodeVifMesh(
        int id,
        byte[] mesh,
        Matrix4x4[]? worldBones,
        Dictionary<int, int> drawMap,
        List<(int Start, int End, int TextureSlot)>? texRanges = null)
    {
        if (mesh.Length < 32) return null;
        int streamStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(0, 4));
        if (streamStart < 4 || streamStart >= mesh.Length) return null;
        int streamEnd = mesh.Length;

        var vertices = new List<Wild3MonsterVertex>();
        var indices = new List<int>();
        int strips = 0;
        int pos = streamStart;
        int activeSingleBone = 0;

        while (pos + 4 <= streamEnd)
        {
            uint w = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(pos, 4));
            uint cmd = (w >> 24) & 0x7Fu;
            int num = (int)((w >> 16) & 0xFFu);
            if (cmd == 0x6Cu && num >= 1 && pos + 4 + num * 16 <= streamEnd)
            {
                int blockBase = pos + 4;
                uint b0 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(blockBase, 4));
                uint b1 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(blockBase + 4, 4));
                uint b2 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(blockBase + 8, 4));
                uint b3 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(blockBase + 12, 4));

                if (num == 11 && b0 == 0 && b1 == 0 && b2 == 0 && b3 == 0)
                {
                    if (drawMap.TryGetValue(blockBase, out int mappedBone))
                        activeSingleBone = mappedBone;
                    pos += 4 + num * 16;
                    continue;
                }

                int[]? multiSlotBones = null;
                int q = 0;
                if (b0 > 0 && (b0 % 11u) == 0 && b1 == 0 && b2 == 0 && b3 == 0 && (1 + (int)b0) < num)
                {
                    int slotCount = (int)(b0 / 11u);
                    multiSlotBones = new int[slotCount];
                    for (int s = 0; s < slotCount; s++)
                    {
                        int slotOff = blockBase + (1 + s * 11) * 16;
                        multiSlotBones[s] = drawMap.TryGetValue(slotOff, out int sb) ? sb : activeSingleBone;
                    }
                    q = 1 + (int)b0;
                }

                while (q < num)
                {
                    int qOff = blockBase + q * 16;
                    uint u0 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(qOff, 4));
                    uint u2 = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(qOff + 8, 4));
                    int nloop = (int)(u0 & 0x7FFFu);
                    if (u2 == 0x00000412u && nloop >= 3 && q + 1 + nloop * 3 <= num)
                    {
                        int stripFirst = vertices.Count;
                        for (int v = 0; v < nloop; v++)
                        {
                            int vOff = blockBase + (q + 1 + v * 3) * 16;
                            float x = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff, 4));
                            float y = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 4, 4));
                            float z = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 8, 4));
                            float nx = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 16, 4));
                            float ny = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 20, 4));
                            float nz = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 24, 4));
                            float u = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 32, 4));
                            float tv = BinaryPrimitives.ReadSingleLittleEndian(mesh.AsSpan(vOff + 36, 4));
                            int vu3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(vOff + 44, 4));

                            int vBone = activeSingleBone;
                            if (multiSlotBones is not null)
                            {
                                int slotIdx = (vu3 / 11) - 1;
                                if (slotIdx >= 0 && slotIdx < multiSlotBones.Length)
                                    vBone = multiSlotBones[slotIdx];
                            }

                            if (worldBones is not null && vBone >= 0 && vBone < worldBones.Length)
                            {
                                Matrix4x4 boneMat = worldBones[vBone];
                                Vector3 tp = Vector3.Transform(new Vector3(x, y, z), boneMat);
                                Vector3 tn = Vector3.TransformNormal(new Vector3(nx, ny, nz), boneMat);
                                x = tp.X; y = -tp.Y; z = -tp.Z;
                                nx = tn.X; ny = -tn.Y; nz = -tn.Z;
                            }
                            else
                            {
                                y = -y; ny = -ny; z = -z; nz = -nz;
                            }
                            int texSlot = ResolveTextureSlot(texRanges, blockBase);
                            vertices.Add(new Wild3MonsterVertex(x, y, z, nx, ny, nz, u, tv, vBone, texSlot));
                        }
                        for (int t = 0; t < nloop - 2; t++)
                        {
                            int i0 = stripFirst + t;
                            int i1 = stripFirst + t + 1;
                            int i2 = stripFirst + t + 2;
                            if ((t & 1) == 0) { indices.Add(i0); indices.Add(i1); indices.Add(i2); }
                            else { indices.Add(i0); indices.Add(i2); indices.Add(i1); }
                        }
                        strips++;
                        q += 1 + nloop * 3;
                    }
                    else
                    {
                        q++;
                    }
                }
                pos += 4 + num * 16;
            }
            else
            {
                pos += 4;
            }
        }
        return new Wild3MonsterMesh(id, vertices.ToArray(), indices.ToArray(), strips, worldBones);
    }

    public Wild3MonsterMesh? DecodeMesh(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 128, out int read) is not { } data) return null;
        int p12 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12 * 4, 4)) - ArchiveBase);
        int p13 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(13 * 4, 4)) - ArchiveBase);
        int p14 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14 * 4, 4)) - ArchiveBase);
        int p15 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(15 * 4, 4)) - ArchiveBase);
        int p16 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16 * 4, 4)) - ArchiveBase);
        if (p14 <= 0 || p15 <= p14 || p15 > read) return null;

        byte[] packed = new byte[p15 - p14];
        Buffer.BlockCopy(data, p14, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();
        Matrix4x4[]? worldBones = ComputeRestPoseBones(data, read, p13, p14, p15, p16);
        Dictionary<int, int> drawMap = ParseDrawBoneMap(data, p12, p13, mesh);
        return DecodeVifMesh(monsterId, mesh, worldBones, drawMap);
    }

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> evenly spaced skeletal animation frames for a <c>BTL/BTLMON.BIN</c>
    /// monster/boss from its own sub-block <c>15 + clipIndex</c> (<c>213</c>) animation track.
    /// </summary>
    public Wild3MonsterMesh[] DecodeMeshAnimation(Stream btlMonStream, int monsterId, int clipIndex = 0, int sampleCount = 8)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 128, out int read) is not { } data) return [];
        int p12 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12 * 4, 4)) - ArchiveBase);
        int p13 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(13 * 4, 4)) - ArchiveBase);
        int p14 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14 * 4, 4)) - ArchiveBase);
        int p15 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(15 * 4, 4)) - ArchiveBase);
        if (p14 <= 0 || p15 <= p14 || p15 > read) return [];

        int p0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4)) - ArchiveBase);
        int ptrCount = p0 >= 64 && p0 <= 512 && (p0 & 3) == 0 ? p0 / 4 : 32;
        int maxSlot = Math.Max(15, ptrCount - 2);
        int slot = Math.Clamp(15 + clipIndex, 15, maxSlot);
        int pAnim0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(slot * 4, 4)) - ArchiveBase);
        int pAnim1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((slot + 1) * 4, 4)) - ArchiveBase);
        if (pAnim0 < p15 || pAnim1 <= pAnim0 + 16 || pAnim1 > read)
        {
            pAnim0 = p15;
            pAnim1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16 * 4, 4)) - ArchiveBase);
        }

        byte[] packed = new byte[p15 - p14];
        Buffer.BlockCopy(data, p14, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();
        Dictionary<int, int> drawMap = ParseDrawBoneMap(data, p12, p13, mesh);

        static int ProbeAnimFrames(byte[] buf, int limit, int a0, int a1)
        {
            if (a0 <= 0 || a1 <= a0 + 16 || a1 > limit) return 0;
            byte[] raw = new byte[a1 - a0];
            Buffer.BlockCopy(buf, a0, raw, 0, raw.Length);
            byte[] anm = (raw.Length >= 16 && raw[0] == (byte)'2' && raw[1] == (byte)'1' && raw[2] == (byte)'3')
                ? raw
                : new Wild3PackedBlock(raw).Expand();
            return (anm.Length >= 16 && anm[0] == (byte)'2' && anm[1] == (byte)'1' && anm[2] == (byte)'3')
                ? BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(6, 2))
                : 0;
        }

        int animFrames = ProbeAnimFrames(data, read, pAnim0, pAnim1);
        if (animFrames <= 2)
        {
            for (int candSlot = 15; candSlot <= Math.Min(maxSlot, 55); candSlot += 2)
            {
                if ((candSlot + 2) * 4 > read) break;
                int c0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(candSlot * 4, 4)) - ArchiveBase);
                int c1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((candSlot + 1) * 4, 4)) - ArchiveBase);
                if (c0 < p15 || c1 <= c0 + 16 || c1 > read) continue;
                int cf = ProbeAnimFrames(data, read, c0, c1);
                if (cf > 2)
                {
                    pAnim0 = c0;
                    pAnim1 = c1;
                    animFrames = cf;
                    break;
                }
            }
        }

        int count = animFrames > 2 ? Math.Clamp(sampleCount, 1, 16) : 1;
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            Matrix4x4[]? worldBones = ComputeRestPoseBones(data, read, p13, p14, pAnim0, pAnim1, sampleFrame: sf);
            if (DecodeVifMesh(monsterId, mesh, worldBones, drawMap) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    public static Wild3MonsterMesh? DecodeDrifterModel(Stream stgMapStream, int drifterIndex, byte[]? overrideAnimPacked = null, float sampleFrame = 0f)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return null;
        // Slice 0 header: sub[16] holds the overworld character models (base 0x00A00000).
        const uint Slice0Base = 0x00A00000;
        var hdr = new byte[18 * 4];
        stgMapStream.Seek(0, SeekOrigin.Begin);
        int hRead = 0;
        while (hRead < hdr.Length)
        {
            int n = stgMapStream.Read(hdr, hRead, hdr.Length - hRead);
            if (n <= 0) return null;
            hRead += n;
        }
        int sub16Off = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(16 * 4, 4)) - Slice0Base);
        int sub17Off = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(17 * 4, 4)) - Slice0Base);
        if (sub16Off <= 0 || sub17Off <= sub16Off + 0x5B0) return null;

        // Read sub[16] relative pointer table (first 364 u32s cover all 4 Drifters).
        var tblBytes = new byte[364 * 4];
        stgMapStream.Seek(sub16Off, SeekOrigin.Begin);
        int tRead = 0;
        while (tRead < tblBytes.Length)
        {
            int n = stgMapStream.Read(tblBytes, tRead, tblBytes.Length - tRead);
            if (n <= 0) return null;
            tRead += n;
        }

        // (drawIdx, skelIdx, meshIdx, idleAnmIdx) inside sub[16] pointer table:
        (int iDraw, int iSkel, int iMesh, int iAnm) = drifterIndex switch
        {
            0 => (354, 355, 356, 359), // Virginia Maxwell (155 bones, upright standing stance)
            1 => (86, 87, 88, 89), // Jet (109 bones, upright stance)
            2 => (60, 61, 62, 63), // Clive (91 bones, upright 120f stance)
            _ => (112, 113, 114, 115), // Gallows (68 bones, full 8-section upright stance)
        };

        int relDraw = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan(iDraw * 4, 4));
        int relSkel = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan(iSkel * 4, 4));
        int relMesh = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan(iMesh * 4, 4));
        int relMeshEnd = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan((iMesh + 1) * 4, 4));
        int relAnm = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan(iAnm * 4, 4));
        int relAnmEnd = (int)BinaryPrimitives.ReadUInt32LittleEndian(tblBytes.AsSpan((iAnm + 1) * 4, 4));
        if (relDraw <= 0 || relSkel <= relDraw || relMesh <= relSkel || relMeshEnd <= relMesh || relAnm <= relMesh || relAnmEnd <= relAnm)
            return null;

        int sliceStart = sub16Off + relDraw;
        int sliceLen = relAnmEnd - relDraw;
        if (sliceLen <= 0 || sliceLen > 4 * 1024 * 1024) return null;

        var buf = new byte[sliceLen];
        stgMapStream.Seek(sliceStart, SeekOrigin.Begin);
        int read = 0;
        while (read < buf.Length)
        {
            int n = stgMapStream.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < sliceLen) return null;

        int p12 = 0;
        int p13 = relSkel - relDraw;
        int p14 = relMesh - relDraw;
        int p14End = relMeshEnd - relDraw;
        int p15 = relAnm - relDraw;
        int p16 = relAnmEnd - relDraw;

        byte[] packed = new byte[p14End - p14];
        Buffer.BlockCopy(buf, p14, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();

        Matrix4x4[]? worldBones;
        if (overrideAnimPacked is { Length: > 8 })
        {
            int skelLen = p14 - p13;
            var combo = new byte[skelLen + overrideAnimPacked.Length];
            Buffer.BlockCopy(buf, p13, combo, 0, skelLen);
            Buffer.BlockCopy(overrideAnimPacked, 0, combo, skelLen, overrideAnimPacked.Length);
            worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length, invertPelvisFrame: true, sampleFrame: sampleFrame);
        }
        else
        {
            worldBones = ComputeRestPoseBones(buf, read, p13, p14, p15, p16, sampleFrame: sampleFrame);
        }
        Dictionary<int, int> drawMap = ParseDrawBoneMap(buf, p12, p13, mesh);
        List<(int Start, int End, int TextureSlot)> texRanges = ParseDrawTextureRanges(buf, p12, p13, mesh);
        return DecodeVifMesh(drifterIndex, mesh, worldBones, drawMap, texRanges);
    }

    /// <summary>
    /// Decodes one of the 4 playable Drifter field rigs (0=Virginia 155b, 1=Jet 132b, 2=Clive 153b, 3=Gallows 162b)
    /// from <c>SYS/J00.BIN</c> driven by a matching <c>STG/STGANM.BIN</c> packed animation at <paramref name="sampleFrame"/>.
    /// </summary>
    public static Wild3MonsterMesh? DecodeJ00DrifterModel(Stream j00Stream, int drifterIndex, byte[] animPacked, float sampleFrame = 0f)
    {
        if (drifterIndex < 0 || drifterIndex > 3 || animPacked is not { Length: > 8 }) return null;
        const uint J00Base = 0x01D00000;
        var hdr = new byte[12 * 4];
        j00Stream.Seek(0, SeekOrigin.Begin);
        int hRead = 0;
        while (hRead < hdr.Length)
        {
            int n = j00Stream.Read(hdr, hRead, hdr.Length - hRead);
            if (n <= 0) return null;
            hRead += n;
        }
        int drawOff = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan((drifterIndex * 3) * 4, 4)) - J00Base);
        int skelOff = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan((drifterIndex * 3 + 1) * 4, 4)) - J00Base);
        int meshOff = (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan((drifterIndex * 3 + 2) * 4, 4)) - J00Base);
        int meshEnd = drifterIndex < 3
            ? (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(((drifterIndex + 1) * 3) * 4, 4)) - J00Base)
            : (int)j00Stream.Length;
        if (drawOff <= 0 || skelOff <= drawOff || meshOff <= skelOff || meshEnd <= meshOff) return null;

        int sliceLen = meshEnd - drawOff;
        if (sliceLen <= 0 || sliceLen > 4 * 1024 * 1024) return null;
        var buf = new byte[sliceLen];
        j00Stream.Seek(drawOff, SeekOrigin.Begin);
        int read = 0;
        while (read < buf.Length)
        {
            int n = j00Stream.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < (meshOff - drawOff) + 16) return null;

        int p12 = 0;
        int p13 = skelOff - drawOff;
        int p14 = meshOff - drawOff;
        int p14End = read;

        byte[] packed = new byte[p14End - p14];
        Buffer.BlockCopy(buf, p14, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();

        int skelLen = p14 - p13;
        var combo = new byte[skelLen + animPacked.Length];
        Buffer.BlockCopy(buf, p13, combo, 0, skelLen);
        Buffer.BlockCopy(animPacked, 0, combo, skelLen, animPacked.Length);
        Matrix4x4[]? worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length, invertPelvisFrame: false, sampleFrame: sampleFrame);
        Dictionary<int, int> drawMap = ParseDrawBoneMap(buf, p12, p13, mesh);
        List<(int Start, int End, int TextureSlot)> texRanges = ParseDrawTextureRanges(buf, p12, p13, mesh);
        return DecodeVifMesh(drifterIndex, mesh, worldBones, drawMap, texRanges);
    }

    /// <summary>
    /// Decodes a rigged character or NPC model stored in <c>sub[16]</c> of any <c>STG/STGMAP.BIN</c> slice
    /// from its <c>(drawSlot, skelSlot, meshSlot, anmSlot)</c> pointer-table entries at <paramref name="sampleFrame"/>.
    /// </summary>
    public static Wild3MonsterMesh? DecodeSliceCharacterModel(
        Stream stgMapStream,
        long sliceOffset,
        int drawSlot,
        int skelSlot,
        int meshSlot,
        int anmSlot,
        float sampleFrame = 0f,
        int modelId = 0)
    {
        if (sliceOffset < 0 || drawSlot < 0 || skelSlot < 0 || meshSlot < 0 || anmSlot < 0) return null;
        var hdr = new byte[18 * 4];
        stgMapStream.Seek(sliceOffset, SeekOrigin.Begin);
        int hRead = 0;
        while (hRead < hdr.Length)
        {
            int n = stgMapStream.Read(hdr, hRead, hdr.Length - hRead);
            if (n <= 0) return null;
            hRead += n;
        }
        uint baseAddr = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(0, 4)) & 0xFFF00000;
        uint sub16Addr = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(16 * 4, 4));
        uint sub17Addr = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(17 * 4, 4));
        if (sub16Addr < baseAddr || sub17Addr <= sub16Addr) return null;
        int sub16Len = (int)(sub17Addr - sub16Addr);
        if (sub16Len <= 16 || sub16Len > 16 * 1024 * 1024) return null;
        long sub16Off = sliceOffset + (sub16Addr - baseAddr);

        var s16 = new byte[sub16Len];
        stgMapStream.Seek(sub16Off, SeekOrigin.Begin);
        int read = 0;
        while (read < s16.Length)
        {
            int n = stgMapStream.Read(s16, read, s16.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 16) return null;

        int maxSlot = Math.Max(Math.Max(drawSlot, skelSlot), Math.Max(meshSlot, anmSlot)) + 1;
        if ((maxSlot + 1) * 4 > read) return null;
        int offDraw = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan(drawSlot * 4, 4));
        int offSkel = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan(skelSlot * 4, 4));
        int offMesh = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan(meshSlot * 4, 4));
        int offMeshEnd = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan((meshSlot + 1) * 4, 4));
        int offAnm = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan(anmSlot * 4, 4));
        int offAnmEnd = (int)BinaryPrimitives.ReadUInt32LittleEndian(s16.AsSpan((anmSlot + 1) * 4, 4));
        if (offDraw <= 0 || offSkel <= offDraw || offMesh <= offSkel || offMeshEnd <= offMesh || offAnm < 0 || offAnmEnd <= offAnm || offMeshEnd > read || offAnmEnd > read)
            return null;

        byte[] packedMesh = new byte[offMeshEnd - offMesh];
        Buffer.BlockCopy(s16, offMesh, packedMesh, 0, packedMesh.Length);
        byte[] mesh = new Wild3PackedBlock(packedMesh).Expand();

        int skelLen = offMesh - offSkel;
        int anmLen = offAnmEnd - offAnm;
        var combo = new byte[skelLen + anmLen];
        Buffer.BlockCopy(s16, offSkel, combo, 0, skelLen);
        Buffer.BlockCopy(s16, offAnm, combo, skelLen, anmLen);
        Matrix4x4[]? worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length, invertPelvisFrame: false, sampleFrame: sampleFrame);
        Dictionary<int, int> drawMap = ParseDrawBoneMap(s16, offDraw, offSkel, mesh);
        List<(int Start, int End, int TextureSlot)> texRanges = ParseDrawTextureRanges(s16, offDraw, offSkel, mesh);
        return DecodeVifMesh(modelId, mesh, worldBones, drawMap, texRanges);
    }

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> skeletal animation frames for one of the 15 rigged models
    /// in <c>STG/STGOBJ.BIN</c> (each entry uses a 5-pointer stride starting at header slot 8: draw, skel, mesh, anm).
    /// </summary>
    public static Wild3MonsterMesh[] DecodeStgObjAnimation(byte[] stgObjBytes, int objectIndex, int sampleCount = 8)
    {
        if (objectIndex < 0 || objectIndex >= 15 || stgObjBytes.Length < 0x100) return [];
        const uint ObjBase = 0x01D00000;
        int baseSlot = 8 + objectIndex * 5;
        if ((baseSlot + 5) * 4 > stgObjBytes.Length) return [];
        int pDraw = (int)(BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan(baseSlot * 4, 4)) - ObjBase);
        int pSkel = (int)(BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan((baseSlot + 1) * 4, 4)) - ObjBase);
        int pMesh = (int)(BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan((baseSlot + 2) * 4, 4)) - ObjBase);
        int pAnm = (int)(BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan((baseSlot + 3) * 4, 4)) - ObjBase);
        int pEnd = (int)(BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan((baseSlot + 4) * 4, 4)) - ObjBase);
        if (pDraw <= 0 || pSkel <= pDraw || pMesh <= pSkel || pAnm <= pMesh || pEnd <= pAnm || pEnd > stgObjBytes.Length)
            return [];

        byte[] packed = new byte[pAnm - pMesh];
        Buffer.BlockCopy(stgObjBytes, pMesh, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();
        Dictionary<int, int> drawMap = ParseDrawBoneMap(stgObjBytes, pDraw, pSkel, mesh);

        int animFrames = 0;
        byte[] rawAnm = new byte[pEnd - pAnm];
        Buffer.BlockCopy(stgObjBytes, pAnm, rawAnm, 0, rawAnm.Length);
        byte[] anm = (rawAnm.Length >= 16 && rawAnm[0] == (byte)'2' && rawAnm[1] == (byte)'1' && rawAnm[2] == (byte)'3')
            ? rawAnm
            : new Wild3PackedBlock(rawAnm).Expand();
        if (anm.Length >= 16 && anm[0] == (byte)'2' && anm[1] == (byte)'1' && anm[2] == (byte)'3')
            animFrames = BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(6, 2));

        uint drawFlag = pDraw + 20 <= stgObjBytes.Length
            ? BinaryPrimitives.ReadUInt32LittleEndian(stgObjBytes.AsSpan(pDraw + 16, 4))
            : 0u;
        bool riggedAnimated = drawFlag == 1 && animFrames > 2;
        if (!riggedAnimated)
        {
            Wild3StageMesh stageMesh = Wild3StageMesh.Read(mesh);
            if (stageMesh.TriangleCount > 0)
            {
                var verts = new Wild3MonsterVertex[stageMesh.Corners.Count];
                for (int i = 0; i < stageMesh.Corners.Count; i++)
                {
                    Wild3StageMesh.Corner c = stageMesh.Corners[i];
                    verts[i] = new Wild3MonsterVertex(c.Place.X, -c.Place.Y, c.Place.Z, 0f, 1f, 0f, c.Texture.X, c.Texture.Y, 0);
                }
                var idx = new int[stageMesh.Triangles.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = stageMesh.Triangles[i];
                // Compute smooth per-vertex normals from triangle faces.
                var acc = new Vector3[verts.Length];
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    int i0 = idx[t], i1 = idx[t + 1], i2 = idx[t + 2];
                    var v0 = new Vector3(verts[i0].X, verts[i0].Y, verts[i0].Z);
                    var v1 = new Vector3(verts[i1].X, verts[i1].Y, verts[i1].Z);
                    var v2 = new Vector3(verts[i2].X, verts[i2].Y, verts[i2].Z);
                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                    if (n.LengthSquared() > 1e-8f) { n = Vector3.Normalize(n); acc[i0] += n; acc[i1] += n; acc[i2] += n; }
                }
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 n = acc[i].LengthSquared() > 1e-8f ? Vector3.Normalize(acc[i]) : Vector3.UnitY;
                    verts[i] = verts[i] with { Nx = n.X, Ny = n.Y, Nz = n.Z };
                }
                return [new Wild3MonsterMesh(objectIndex, verts, idx, stageMesh.Pieces.Count)];
            }
            return [];
        }
        int count = Math.Clamp(sampleCount, 1, 12);
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            Matrix4x4[]? worldBones = ComputeRestPoseBones(stgObjBytes, stgObjBytes.Length, pSkel, pMesh, pAnm, pEnd, sampleFrame: sf);
            if (DecodeVifMesh(objectIndex, mesh, worldBones, drawMap) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> smooth skeletal frames for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by their real retail battle clip in <c>BTL/BTLANM.BIN</c>.
    /// </summary>
    public static Wild3MonsterMesh[] DecodeDrifterBattleClip(Stream j00Stream, Stream btlAnmStream, int drifterIndex, Wild3DrifterBattleClip clip, int sampleCount = 8)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        int clipIdx = Math.Clamp((int)clip, 0, 17);
        int slot = 34 + drifterIndex * 36 + clipIdx * 2;
        const uint AnmBase = 0x01D00000;
        var ptrBuf = new byte[8];
        btlAnmStream.Seek(slot * 4, SeekOrigin.Begin);
        int pr = 0;
        while (pr < 8)
        {
            int n = btlAnmStream.Read(ptrBuf, pr, 8 - pr);
            if (n <= 0) return [];
            pr += n;
        }
        int a0 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(ptrBuf.AsSpan(0, 4)) - AnmBase);
        int a1 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(ptrBuf.AsSpan(4, 4)) - AnmBase);
        if (a0 <= 0 || a1 <= a0 + 16 || a1 > btlAnmStream.Length) return [];

        byte[] animPacked = new byte[a1 - a0];
        btlAnmStream.Seek(a0, SeekOrigin.Begin);
        int ar = 0;
        while (ar < animPacked.Length)
        {
            int n = btlAnmStream.Read(animPacked, ar, animPacked.Length - ar);
            if (n <= 0) break;
            ar += n;
        }
        if (ar < animPacked.Length) return [];

        byte[] anm = (animPacked.Length >= 16 && animPacked[0] == (byte)'2' && animPacked[1] == (byte)'1' && animPacked[2] == (byte)'3')
            ? animPacked
            : new Wild3PackedBlock(animPacked).Expand();
        int animFrames = (anm.Length >= 16 && anm[0] == (byte)'2' && anm[1] == (byte)'1' && anm[2] == (byte)'3')
            ? BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(6, 2))
            : 1;

        int count = animFrames > 2 ? Math.Clamp(sampleCount, 1, 16) : 1;
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            if (DecodeJ00DrifterModel(j00Stream, drifterIndex, animPacked, sf) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    /// <summary>
    /// Retail <c>SCUS_972.03 0x00191810</c> / jump table <c>0x004DB010</c> translation from foot battle clip (<c>0..17</c>)
    /// to <c>BTL/BTLANM.BIN</c> Slice 2 Horseback battle clip (<c>0..10</c>).
    /// </summary>
    public static int MapFootToHorsebackBattleClip(Wild3DrifterBattleClip clip, bool stationary = false) => (int)clip switch
    {
        0 or 1 => stationary ? 1 : 0, // Gallop (0) or stationary stand (1 when 0x2000 set)
        2 or 3 or 4 or 5 => 3,        // Hurt / Guard / Item / Reload
        6 or 7 or 8 or 9 => 4,        // Shoot / Gatling / Special
        10 => 5,
        11 or 12 or 15 => 6,          // KO / Victory
        13 => 7,                      // Arcana
        14 => 10,                     // Dodge
        16 => 9,                      // Low HP
        17 => 8,                      // Ready
        _ => 0,
    };

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> skeletal frames for Drifter <paramref name="drifterIndex"/> (0..3) mounted
    /// on their integrated 189–219-bone steed rig from <c>BTL/BTLANM.BIN</c> Slice 2 (<c>SCUS_972.03 0x002E8EE8</c>,
    /// sector 992, models at slots <c>34..45</c> and 11 clips/Drifter at slots <c>46..133</c>).
    /// Vertices carry <c>TextureSlot 0=Steed, 1=Body, 2=ARMs</c>.
    /// </summary>
    public static Wild3MonsterMesh[] DecodeDrifterHorsebackBattleClip(
        Wild3Executable executable,
        Stream btlAnmStream,
        int drifterIndex,
        int horsebackClipIndex,
        int sampleCount = 8)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (executable.BattleAnimSectors(2) is not { } sec) return [];
        long sliceBase = (long)sec.First * 2048L;
        long sliceEnd = Math.Min(btlAnmStream.Length, (long)sec.End * 2048L);
        int sliceLen = (int)(sliceEnd - sliceBase);
        if (sliceLen < 148 * 4) return [];

        const uint AnmBase = 0x01D00000;
        var hdr = new byte[148 * 4];
        btlAnmStream.Seek(sliceBase, SeekOrigin.Begin);
        int hr = 0;
        while (hr < hdr.Length)
        {
            int n = btlAnmStream.Read(hdr, hr, hdr.Length - hr);
            if (n <= 0) return [];
            hr += n;
        }

        int ReadSlotOff(int slot) =>
            (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(slot * 4, 4)) - AnmBase);

        int mBaseSlot = 34 + drifterIndex * 3;
        int drawOff = ReadSlotOff(mBaseSlot);
        int skelOff = ReadSlotOff(mBaseSlot + 1);
        int meshOff = ReadSlotOff(mBaseSlot + 2);
        int meshEnd = ReadSlotOff(mBaseSlot + 3);
        if (drawOff <= 0 || skelOff <= drawOff || meshOff <= skelOff || meshEnd <= meshOff || meshEnd > sliceLen)
            return [];

        int clipIdx = Math.Clamp(horsebackClipIndex, 0, 10);
        int animSlot = 46 + (drifterIndex * 11 + clipIdx) * 2;
        int a0 = ReadSlotOff(animSlot);
        int a1 = ReadSlotOff(animSlot + 1);
        if (a0 <= 0 || a1 <= a0 + 16 || a1 > sliceLen) return [];

        var modelBuf = new byte[meshEnd - drawOff];
        btlAnmStream.Seek(sliceBase + drawOff, SeekOrigin.Begin);
        int mr = 0;
        while (mr < modelBuf.Length)
        {
            int n = btlAnmStream.Read(modelBuf, mr, modelBuf.Length - mr);
            if (n <= 0) break;
            mr += n;
        }
        if (mr < (meshOff - drawOff) + 16) return [];

        var animPacked = new byte[a1 - a0];
        btlAnmStream.Seek(sliceBase + a0, SeekOrigin.Begin);
        int ar = 0;
        while (ar < animPacked.Length)
        {
            int n = btlAnmStream.Read(animPacked, ar, animPacked.Length - ar);
            if (n <= 0) break;
            ar += n;
        }
        if (ar < animPacked.Length) return [];

        byte[] anm = (animPacked.Length >= 16 && animPacked[0] == (byte)'2' && animPacked[1] == (byte)'1' && animPacked[2] == (byte)'3')
            ? animPacked
            : new Wild3PackedBlock(animPacked).Expand();
        int animFrames = (anm.Length >= 16 && anm[0] == (byte)'2' && anm[1] == (byte)'1' && anm[2] == (byte)'3')
            ? BinaryPrimitives.ReadUInt16LittleEndian(anm.AsSpan(6, 2))
            : 1;

        int p12 = 0;
        int p13 = skelOff - drawOff;
        int p14 = meshOff - drawOff;
        int skelLen = p14 - p13;

        var packedMesh = new byte[mr - p14];
        Buffer.BlockCopy(modelBuf, p14, packedMesh, 0, packedMesh.Length);
        byte[] mesh = new Wild3PackedBlock(packedMesh).Expand();
        Dictionary<int, int> drawMap = ParseDrawBoneMap(modelBuf, p12, p13, mesh);
        List<(int Start, int End, int TextureSlot)> texRanges = ParseDrawTextureRanges(modelBuf, p12, p13, mesh);

        var combo = new byte[skelLen + animPacked.Length];
        Buffer.BlockCopy(modelBuf, p13, combo, 0, skelLen);
        Buffer.BlockCopy(animPacked, 0, combo, skelLen, animPacked.Length);

        int count = animFrames > 2 ? Math.Clamp(sampleCount, 1, 16) : 1;
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            Matrix4x4[]? worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length, invertPelvisFrame: false, sampleFrame: sf);
            if (DecodeVifMesh(drifterIndex, mesh, worldBones, drawMap, texRanges) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    /// <summary>Decodes a Horseback battle clip for Drifter <paramref name="drifterIndex"/> mapped via <see cref="MapFootToHorsebackBattleClip"/>.</summary>
    public static Wild3MonsterMesh[] DecodeDrifterHorsebackBattleClip(
        Wild3Executable executable,
        Stream btlAnmStream,
        int drifterIndex,
        Wild3DrifterBattleClip clip,
        bool stationary = false,
        int sampleCount = 8) =>
        DecodeDrifterHorsebackBattleClip(executable, btlAnmStream, drifterIndex, MapFootToHorsebackBattleClip(clip, stationary), sampleCount);

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> skeletal animation frames of the retail 15-bone, 61-frame 3D animated
    /// Battle Treasure Chest from <c>BTL/BTLANM.BIN</c> Slice 0 slots <c>[186..190]</c> (<c>SCUS_972.03 0x001674AC..0x00167790</c>).
    /// Texture slots are normalized to <c>0</c> (wooden chest body, slot <c>178+179</c>) and <c>1</c> (front gold clasp, slot <c>182+183</c>).
    /// </summary>
    public static Wild3MonsterMesh[] DecodeBattleTreasureChestClip(Stream btlAnmStream, int sampleCount = 12)
    {
        const uint AnmBase = 0x01D00000;
        const int NeedSlots = 192;
        if (btlAnmStream.Length < NeedSlots * 4) return [];

        byte[] hdr = new byte[NeedSlots * 4];
        btlAnmStream.Seek(0, SeekOrigin.Begin);
        int hr = 0;
        while (hr < hdr.Length)
        {
            int n = btlAnmStream.Read(hdr, hr, hdr.Length - hr);
            if (n <= 0) return [];
            hr += n;
        }
        int ReadSlotOff(int slot) =>
            (int)(BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(slot * 4, 4)) - AnmBase);

        int drawOff = ReadSlotOff(186);
        int skelOff = ReadSlotOff(187);
        int meshOff = ReadSlotOff(188);
        int anmOff = ReadSlotOff(189);
        int anmEnd = ReadSlotOff(190);
        if (drawOff <= 0 || skelOff <= drawOff || meshOff <= skelOff || anmOff <= meshOff || anmEnd <= anmOff || anmEnd > btlAnmStream.Length)
            return [];

        byte[] buf = new byte[anmEnd - drawOff];
        btlAnmStream.Seek(drawOff, SeekOrigin.Begin);
        int br = 0;
        while (br < buf.Length)
        {
            int n = btlAnmStream.Read(buf, br, buf.Length - br);
            if (n <= 0) break;
            br += n;
        }
        if (br < buf.Length) return [];

        int pDraw = 0;
        int pSkel = skelOff - drawOff;
        int pMesh = meshOff - drawOff;
        int pAnm = anmOff - drawOff;
        int meshPackedLen = pAnm - pMesh;
        int anmLen = buf.Length - pAnm;

        byte[] packedMesh = new byte[meshPackedLen];
        Buffer.BlockCopy(buf, pMesh, packedMesh, 0, meshPackedLen);
        byte[] mesh = new Wild3PackedBlock(packedMesh).Expand();

        Dictionary<int, int> drawMap = ParseDrawBoneMap(buf, pDraw, pSkel, mesh);
        List<(int Start, int End, int TextureSlot)> rawRanges = ParseDrawTextureRanges(buf, pDraw, pSkel, mesh);
        int minSlot = int.MaxValue;
        foreach (var r in rawRanges) if (r.TextureSlot < minSlot) minSlot = r.TextureSlot;
        var texRanges = new List<(int Start, int End, int TextureSlot)>(rawRanges.Count);
        foreach (var r in rawRanges)
            texRanges.Add((r.Start, r.End, minSlot < int.MaxValue ? r.TextureSlot - minSlot : r.TextureSlot));

        int skelLen = pMesh - pSkel;
        byte[] combo = new byte[skelLen + anmLen];
        Buffer.BlockCopy(buf, pSkel, combo, 0, skelLen);
        Buffer.BlockCopy(buf, pAnm, combo, skelLen, anmLen);

        int animFrames = (anmLen >= 16 && buf[pAnm] == (byte)'2' && buf[pAnm + 1] == (byte)'1' && buf[pAnm + 2] == (byte)'3')
            ? BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(pAnm + 6, 2))
            : 1;
        int count = animFrames > 2 ? Math.Clamp(sampleCount, 1, 24) : 1;
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            Matrix4x4[]? worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length, invertPelvisFrame: false, sampleFrame: sf);
            if (DecodeVifMesh(186, mesh, worldBones, drawMap, texRanges) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> skeletal animation frames for any 3D <c>216</c>/<c>213</c> battle effect
    /// or Guardian Summon entry (<paramref name="odtEntryIndex"/> in <c>0..191</c>, indexed by
    /// <see cref="Wild3Executable.BattleObjectTableAddress"/> <c>0x002E95F0</c>) from <c>BTL/BTLODT.BIN</c>.
    /// Covers all 65 retail 3D battle effect rigs (12 Guardian Summons, Arcana spells, Missile Might, Gunblaze, and boss skills).
    /// </summary>
    public static Wild3MonsterMesh[] DecodeBattleObjectAnimation(
        Wild3Executable executable,
        Stream btlOdtStream,
        long btlOdtLength,
        int odtEntryIndex,
        int sampleCount = 8)
    {
        if (Wild3BattleArenaArchive.ReadBattleObjectEntry(executable, btlOdtStream, btlOdtLength, odtEntryIndex) is not { } data)
            return [];
        return DecodeBattleObjectAnimation(data, odtEntryIndex, sampleCount);
    }

    /// <summary>Decodes up to <paramref name="sampleCount"/> animated frames from an already-read <c>BTL/BTLODT.BIN</c> entry.</summary>
    public static Wild3MonsterMesh[] DecodeBattleObjectAnimation(byte[] data, int odtEntryIndex, int sampleCount = 8)
    {
        int[] offs = Wild3BattleArenaArchive.ParseBattleObjectSubBlocks(data);
        if (offs.Length < 4) return [];

        // Pick the primary 216 skeletal rig (largest VIF mesh sub-block at s+1, paired with draw header s-1 and 213 anim at s+2 or s-2).
        int bestSlot = -1;
        int bestMeshLen = 0;
        for (int k = 1; k + 1 < offs.Length; k++)
        {
            int o = offs[k];
            if (o < 0 || o + 4 > data.Length) continue;
            if (data[o] != (byte)'2' || data[o + 1] != (byte)'1' || data[o + 2] != (byte)'6') continue;
            int mStart = offs[k + 1];
            int mEnd = k + 2 < offs.Length ? offs[k + 2] : data.Length;
            int mLen = mEnd - mStart;
            if (mLen > bestMeshLen)
            {
                bestMeshLen = mLen;
                bestSlot = k;
            }
        }
        if (bestSlot < 1) return [];

        int s = bestSlot;
        int pDraw = offs[s - 1];
        int pSkel = offs[s];
        int pMesh = offs[s + 1];
        int pMeshEnd = s + 2 < offs.Length ? offs[s + 2] : data.Length;
        if (pDraw <= 0 || pSkel <= pDraw || pMesh <= pSkel || pMeshEnd <= pMesh || pMeshEnd > data.Length) return [];

        int pAnm = -1, pAnmEnd = -1;
        if (s + 2 < offs.Length && offs[s + 2] + 4 <= data.Length
            && data[offs[s + 2]] == (byte)'2' && data[offs[s + 2] + 1] == (byte)'1' && data[offs[s + 2] + 2] == (byte)'3')
        {
            pAnm = offs[s + 2];
            pAnmEnd = s + 3 < offs.Length ? offs[s + 3] : data.Length;
        }
        else if (s >= 2 && offs[s - 2] + 4 <= data.Length
            && data[offs[s - 2]] == (byte)'2' && data[offs[s - 2] + 1] == (byte)'1' && data[offs[s - 2] + 2] == (byte)'3')
        {
            pAnm = offs[s - 2];
            pAnmEnd = offs[s - 1];
        }

        byte[] rawMesh = new byte[pMeshEnd - pMesh];
        Buffer.BlockCopy(data, pMesh, rawMesh, 0, rawMesh.Length);
        byte[] mesh = new Wild3PackedBlock(rawMesh).TryExpand(out byte[] expandedMesh, out _) && expandedMesh.Length >= 32
            ? expandedMesh
            : rawMesh;
        Dictionary<int, int> drawMap = ParseDrawBoneMap(data, pDraw, pSkel, mesh);

        int animFrames = 0;
        if (pAnm > 0 && pAnmEnd > pAnm + 16)
            animFrames = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pAnm + 6, 2));

        int count = animFrames > 2 ? Math.Clamp(sampleCount, 1, 12) : 1;
        var frames = new List<Wild3MonsterMesh>(count);
        for (int f = 0; f < count; f++)
        {
            float sf = count > 1 ? 1f + (f * (animFrames - 1f) / count) : 0f;
            Matrix4x4[]? worldBones = pAnm > 0 && pAnmEnd > pAnm
                ? ComputeRestPoseBones(data, data.Length, pSkel, pMesh, pAnm, pAnmEnd, sampleFrame: sf)
                : ComputeRestPoseBones(data, data.Length, pSkel, pMesh, pMeshEnd, pMeshEnd, sampleFrame: 0f);
            if (DecodeVifMesh(odtEntryIndex, mesh, worldBones, drawMap) is { Vertices.Length: > 0, Indices.Length: > 0 } decoded)
                frames.Add(decoded);
        }
        return frames.ToArray();
    }

    /// <summary>
    /// Decodes <paramref name="sampleCount"/> skeletal animation frames for retail Guardian Medium
    /// <paramref name="mediumIndex"/> (<c>0..11</c>) from <c>BTL/BTLODT.BIN</c> via
    /// <see cref="Wild3Executable.GuardianSummonOdtIndex"/> (<c>0x002E95F0</c>).
    /// </summary>
    public static Wild3MonsterMesh[] DecodeGuardianAnimation(
        Wild3Executable executable,
        Stream btlOdtStream,
        long btlOdtLength,
        int mediumIndex,
        int sampleCount = 8)
    {
        int odtIndex = executable.GuardianSummonOdtIndex(((mediumIndex % 12) + 12) % 12);
        return odtIndex >= 0 ? DecodeBattleObjectAnimation(executable, btlOdtStream, btlOdtLength, odtIndex, sampleCount) : [];
    }
}
