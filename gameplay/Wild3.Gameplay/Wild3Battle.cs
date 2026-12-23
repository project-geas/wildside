// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>Outcome of a turn-based Wild Arms 3 battle.</summary>
/// <summary>Active retail battle-wide field zone set by <c>SCUS_972.03</c> <c>Flags1 &amp; 0x20</c> actions (#365..#621).</summary>
public enum Wild3BattleFieldZone
{
    None = 0,
    WaterZone = 1,
    FlamingZone = 2,
    FreezingZone = 3,
    ThunderZone = 4,
    AntiArcanaZone = 5,
    ContaminatedCrust = 6,
    DefenseField = 7,
    ResistanceField = 8,
    HasteField = 9,
    Darkness = 10,
}

public enum Wild3BattleOutcome
{
    Ongoing,
    Victory,
    Defeat,
    Escaped,
}

/// <summary>Battle opening initiative from 0x1F7560: Normal (0), Preemptive (1), Ambush (2), or Surrounded/Pincer (3).</summary>
public enum Wild3EncounterInitiative
{
    Normal = 0,
    Preemptive = 1,
    Ambush = 2,
    Surrounded = 3,
}

/// <summary>One entry in the RFX-sorted turn order for a Wild Arms 3 battle round.</summary>
public readonly record struct Wild3TurnActor(bool IsParty, int Index, string Name, int Reflex);

/// <summary>Command kinds that can be queued for a party member in a full-party Wild Arms 3 battle round.</summary>
public enum Wild3BattleCommandKind
{
    Attack,
    Guard,
    Reload,
    Focus,
    Arcana,
    Gatling,
    LockOn,
    Extension,
    FinestArts,
    Replay,
    Valiant,
    Summon,
    HealArcana,
    ProtectArcana,
    ShieldArcana,
    FragileArcana,
    QuickArcana,
    Escape,
    MediumArcana,
    Mystic,
    Steal,
    Item,
    DraconicGunblaze,
    VehicleAction,
    Accelerator,
    FullGuard,
    EnemyPower,
    Wait,
    UnarmedAttack,
}

/// <summary>Result of opening or leaving a retail post-battle treasure chest (<c>SCUS_972.03 0x002319B0..0x00232904</c>, <c>0x004DBA90</c>).</summary>
public readonly record struct Wild3BattleChestOutcome(
    bool Opened,
    bool HadTrap,
    bool Disarmed,
    int TrapId,
    bool Exploded,
    int DamageDealt,
    Wild3Status InflictedStatus,
    int VitDrained,
    IReadOnlyList<int> AwardedItems,
    string Notice,
    int ExpDrained = 0);

/// <summary>Retail end-of-round monster regeneration (<c>Troll</c>/<c>Hyperion</c>/<c>Afro</c>) or per-member <c>Nega Filgaia</c> <c>Count Counter</c> event (<c>SCUS_972.03 0x0024A140..0x0024A250</c>).</summary>
public readonly record struct Wild3EndOfRoundMonsterEvent(
    int EnemyIndex,
    int TargetMemberIndex,
    int ActionId,
    string ActionName,
    int Damage,
    int HealedHp);

/// <summary>Retail round-start scripted boss action (<c>SCUS_972.03 0x00248ED0</c>: <c>F#85 Humbaba</c>, <c>F#91/92/93 Zeins</c>).</summary>
public readonly record struct Wild3RoundStartBossEvent(
    int EnemyIndex,
    int ActionId,
    string ActionName);

/// <summary>Retail round-start Guard / ARM reload / <c>#51 Force Charge</c> / <c>#52 Life Charge</c> event (<c>SCUS_972.03 0x0014FF80</c>, <c>0x001516C8..0x001518E8</c>).</summary>
public readonly record struct Wild3RoundStartGuardEvent(
    int MemberIndex,
    bool IsSosGuard,
    bool Reloaded,
    int ForceChargeFp,
    int LifeChargeHeal);

/// <summary>Retail on-enemy-death boss seal-break event (<c>SCUS_972.03 0x0024AEE0..0x0024B114</c>: <c>F#128 Nega Filgaia</c> elemental orbs).</summary>
public readonly record struct Wild3BossDeathEffect(
    int DeadEnemyIndex,
    int AffectedEnemyIndex,
    int ElementGroupIndex,
    string StatLabel,
    string ElementGroupLabel);

/// <summary>Result of a retail Confused Drifter's uncontrolled turn (<c>SCUS_972.03 0x00153F80</c> / <c>0x002B4B50</c>).</summary>
public readonly record struct Wild3ConfusedTurnResult(
    bool Executed,
    bool UsedArcana,
    string ActionName,
    bool TargetedAlly,
    int TargetIndex,
    int Amount,
    string Summary);

/// <summary>Result of executing a retail Sandcraft (<c>94..105</c>) or Lombardia (<c>110..117</c>) vehicle combat action.</summary>
public readonly record struct Wild3VehicleActionOutcome(
    bool Succeeded,
    int ActionId,
    string Name,
    int Magnitude,
    bool IsHeal,
    bool IsBuff,
    string Summary);

/// <summary>One party member's queued command for an RFX-ordered battle round.</summary>
public readonly record struct Wild3QueuedCommand(int MemberIndex, Wild3BattleCommandKind Kind, int TargetIndex = 0, int Param = 0, int AllyTargetIndex = -1, Wild3Element ElementOverride = Wild3Element.None, bool Accelerated = false, IReadOnlyList<int>? GatlingTargets = null);

/// <summary>Full retail stat &amp; affinity readout produced by <see cref="Wild3Battle.AnalyzeEnemy"/>.</summary>
public readonly record struct Wild3EnemyAnalysis(
    string Name,
    int Level,
    int Hp,
    int MaxHp,
    int Attack,
    int Defense,
    int Magic,
    int MagicDefense,
    int Reflex,
    Wild3Element WeakElement,
    Wild3Element ResistElement,
    int DropItemId,
    int StealItemId);

/// <summary>One enemy combatant in a battle, seeded from retail <c>BTL/BTLMON.BIN</c> sub-block 7 stats.</summary>
public sealed class Wild3Enemy(
    string name,
    int maxHp,
    int attack,
    int defense,
    int gellaReward,
    int expReward,
    int level = 1,
    int magic = 0,
    int magicDefense = 0,
    int reflex = 0,
    int aim = 50,
    int eva = 10,
    int dropItemId = -1,
    int dropRate = 0,
    int stealItemId = -1,
    int stealRate = 0,
    Wild3Element weakElement = Wild3Element.None,
    Wild3Element resistElement = Wild3Element.None,
    Wild3ElementAffinities affinities = default,
    int monsterId = -1,
    int stealItem2Id = -1,
    int stealRate2 = 0,
    int rareDropItemId = -1,
    int rareDropRate = 0)
{
    public int MonsterId { get; } = monsterId;
    public string Name { get; } = name;
    /// <summary>The names of the monster's actions as the disc lists them; its plain attack is shown by the first.</summary>
    public IReadOnlyList<string> Actions { get; set; } = [];
    /// <summary>Retail action IDs from <c>BTLMON.BIN</c> sub-block 7 (+0x184, stride 0x74), indexing <see cref="Wild3Executable.Actions"/>.</summary>
    public IReadOnlyList<int> ActionIds { get; set; } = [];
    /// <summary>Retail AI &amp; counter-attack rules decoded from <c>BTLMON.BIN</c> sub-block 8 (<c>SCUS_972.03 0x0021B150</c>).</summary>
    public IReadOnlyList<Wild3MonsterAiRule> AiRules { get; set; } = [];
    /// <summary>Optional multi-form stat tables decoded from <c>BTLMON.BIN</c> sub-block 7 (<c>0x8B0</c> stride, up to 4 forms).</summary>
    public IReadOnlyList<Wild3MonsterStats> Forms { get; init; } = [];
    private Wild3MonsterStats[]? _mutableForms;
    internal Wild3MonsterStats GetFormStats(int formIndex) => _mutableForms is not null ? _mutableForms[formIndex] : Forms[formIndex];
    internal void OverrideFormStats(int formIndex, Func<Wild3MonsterStats, Wild3MonsterStats> transform)
    {
        if (formIndex < 0 || formIndex >= Forms.Count) return;
        _mutableForms ??= [.. Forms];
        _mutableForms[formIndex] = transform(_mutableForms[formIndex]);
    }
    /// <summary>Active form index (0..3) for multi-form bosses.</summary>
    public int CurrentFormIndex { get; private set; }
    /// <summary>Last party member targeted by this enemy (<c>Wild3MonsterAiCondition.HasLastTarget</c>), or -1.</summary>
    public int LastTargetMemberIndex { get; set; } = -1;
    /// <summary>Last party member who attacked this enemy (<c>Wild3MonsterAiCondition.HasLastAttacker</c>), or -1.</summary>
    public int LastAttackerMemberIndex { get; set; } = -1;
    /// <summary>Total damaging hits taken by this enemy during the battle (<c>SF = 31</c> <c>#505 Count Counter</c>, <c>0x00211E2C</c>).</summary>
    public int HitsTakenCount { get; set; }
    /// <summary>True when this enemy was merged into an ally by <c>SF = 30</c> (<c>#503 Combine Together</c>, <c>0x0020F180</c>).</summary>
    public bool AbsorbedByCombine { get; set; }
    /// <summary>Applies retail <c>SF = 27</c> (<c>0x0020F0FC</c>, <c>#337 Scale Guard</c> / <c>#540 Book of Prayer</c>): sets DEF and MGR to 999.</summary>
    public void ApplyScaleGuardDefense()
    {
        Defense = Math.Max(Defense, 999);
        MagicDefense = Math.Max(MagicDefense, 999);
        DefenseBoosted = true;
        DefenseHalved = false;
        MagicDefenseBoosted = true;
        MagicDefenseHalved = false;
    }

    /// <summary>Applies retail <c>SCUS_972.03 0x0024A428</c> (<c>F#59/F#60</c> Titan) per-round <c>1.1f</c> ATT and MAG ramp.</summary>
    internal void ScaleTitanAttackAndMagic()
    {
        Attack = Math.Min(999, Math.Max(1, (int)(Attack * 1.1f)));
        Magic = Math.Min(999, Math.Max(0, (int)(Magic * 1.1f)));
    }

    /// <summary>Updates base combat stats directly for retail boss barrier decay (<c>0x0024A4DC</c>), evasion strip (<c>0x00245BB0</c>), and <c>F#128</c> orb seals (<c>0x0024AEE0</c>).</summary>
    internal void SetBaseStats(int? attack = null, int? defense = null, int? magic = null, int? magicDefense = null, int? reflex = null, int? eva = null)
    {
        if (attack.HasValue) Attack = Math.Clamp(attack.Value, 0, 999);
        if (defense.HasValue) Defense = Math.Clamp(defense.Value, 0, 999);
        if (magic.HasValue) Magic = Math.Clamp(magic.Value, 0, 999);
        if (magicDefense.HasValue) MagicDefense = Math.Clamp(magicDefense.Value, 0, 999);
        if (reflex.HasValue) Reflex = Math.Clamp(reflex.Value, 0, 999);
        if (eva.HasValue) Eva = Math.Clamp(eva.Value, 0, 999);
    }
    public int Hp { get; set; } = maxHp;
    public int MaxHp { get; private set; } = maxHp;
    internal void SetMaxHp(int maxHp, bool refillHp = false)
    {
        MaxHp = Math.Max(1, maxHp);
        Hp = refillHp ? MaxHp : Math.Clamp(Hp, 0, MaxHp);
    }
    public int Attack { get; private set; } = attack;
    public int Defense { get; private set; } = defense;
    public int GellaReward { get; } = gellaReward;
    public int ExpReward { get; } = expReward;
    public int Level { get; private set; } = level;
    public int Magic { get; private set; } = magic;
    public int MagicDefense { get; private set; } = magicDefense;
    public int Reflex { get; private set; } = reflex;
    public int Aim { get; private set; } = aim;
    public int Eva { get; private set; } = eva;

    /// <summary>Transitions this enemy to decoded <c>BTLMON.BIN</c> form <paramref name="formIndex"/> (<c>SCUS_972.03 0x00243940</c> / <c>0x0016F8C0</c>).</summary>
    public bool TransformToForm(int formIndex, Wild3Catalog? catalog = null, bool refillHp = false)
    {
        if (formIndex < 0 || formIndex >= Forms.Count) return false;
        Wild3MonsterStats f = GetFormStats(formIndex);
        CurrentFormIndex = formIndex;
        if (f.MaxHp > 0) MaxHp = f.MaxHp;
        Hp = refillHp ? MaxHp : Math.Clamp(Hp, 1, MaxHp);
        if (f.Atp > 0 || f.Dfp > 0 || f.Mag > 0 || f.Mgr > 0 || f.Rfx > 0 || f.Eva > 0)
        {
            Attack = Math.Max(1, f.Atp);
            Defense = Math.Max(0, f.Dfp);
            Magic = f.Mag;
            MagicDefense = f.Mgr;
            Reflex = f.Rfx;
            Aim = f.Aim;
            Eva = f.Eva;
        }
        if (f.Level > 0) Level = f.Level;
        DropItemId = f.DropItemId;
        DropRate = f.DropRate;
        StealItemId = f.StealItemId;
        StealRate = f.StealRate;
        StealItem2Id = f.StealItem2Id;
        StealRate2 = f.StealRate2;
        RareDropItemId = f.RareDropItemId;
        RareDropRate = f.RareDropRate;
        WeakenRate = f.WeakenRate;
        Affinities = f.Affinities;
        WeakElement = f.WeakElement;
        ResistElement = f.ResistElement;
        _affinityOverrides?.Clear();
        TraitFlags = f.TraitFlags;
        StartBuffs = f.StartBuffs;
        ModelScale = f.ModelScale;
        OverheadAnchorY = f.OverheadAnchorY;
        BehaviorFlags = f.BehaviorFlags;
        SpectralAlpha = f.SpectralAlpha;
        BodyRadius = f.BodyRadius;
        ShadowRadius = f.ShadowRadius;
        MoveSpeed = f.MoveSpeed;
        HitAnchorY = f.HitAnchorY;
        BossDeathAnimId = f.BossDeathAnimId;
        ClearAllBuffs();
        ApplyStartBuffs();
        if (HasInnateReflect) Reflecting = true;
        ActionIds = f.Actions ?? [];
        AiRules = f.AiRules ?? [];
        if (catalog is not null)
        {
            var names = new List<string>(ActionIds.Count);
            foreach (int a in ActionIds)
                if (a >= 0 && a < catalog.SkillNames.Count && catalog.SkillNames[a].Length > 0)
                    names.Add(catalog.SkillNames[a]);
            Actions = names;
        }
        return true;
    }
    public int DropItemId { get; internal set; } = dropItemId;
    public int DropRate { get; internal set; } = dropRate;
    public int StealItemId { get; internal set; } = stealItemId;
    public int StealRate { get; internal set; } = stealRate;
    public int StealItem2Id { get; internal set; } = stealItem2Id;
    public int StealRate2 { get; internal set; } = stealRate2;
    /// <summary>Retail rare drop item ID from <c>BTLMON.BIN</c> sub-block 7 (<c>+0x2E</c>, <c>SCUS_972.03</c> <c>0x1FF500</c>).</summary>
    public int RareDropItemId { get; internal set; } = rareDropItemId;
    /// <summary>Retail rare drop percentage from <c>BTLMON.BIN</c> sub-block 7 (<c>+0x30</c>, <c>SCUS_972.03</c> <c>0x1FF434</c>).</summary>
    public int RareDropRate { get; internal set; } = rareDropRate;
    public Wild3Element WeakElement { get; set; } = weakElement;
    public Wild3Element ResistElement { get; private set; } = resistElement;
    public Wild3ElementAffinities Affinities { get; private set; } = affinities;
    private Dictionary<Wild3Element, Wild3Affinity>? _affinityOverrides;

    /// <summary>Overrides <paramref name="element"/>'s affinity in battle (e.g. retail <c>Weaken</c> Action #57, <c>0x20A240</c>).</summary>
    public void SetElementAffinity(Wild3Element element, Wild3Affinity affinity)
    {
        if (element == Wild3Element.None) return;
        (_affinityOverrides ??= [])[element] = affinity;
    }

    /// <summary>Clears any battle-applied elemental affinity overrides.</summary>
    public void ClearElementAffinityOverrides() => _affinityOverrides?.Clear();

    public Wild3Affinity AffinityOf(Wild3Element element)
    {
        if (_affinityOverrides is not null && _affinityOverrides.TryGetValue(element, out Wild3Affinity over))
            return over;
        Wild3Affinity exact = Affinities.Of(element);
        if (exact != Wild3Affinity.Normal) return exact;
        if (element != Wild3Element.None && element == WeakElement) return Wild3Affinity.Weak;
        if (element != Wild3Element.None && element == ResistElement) return Wild3Affinity.Resist;
        return Wild3Affinity.Normal;
    }
    public bool Stolen { get; set; }
    public bool Analyzed { get; set; }

    /// <summary>Formats all non-normal elemental affinities across the 6 retail elements (W=Weak, R=Resist, N=Null, A=Absorb).</summary>
    public string FormatAffinitySummary()
    {
        var weak = new List<string>();
        var res = new List<string>();
        var nul = new List<string>();
        var abs = new List<string>();
        var act = new List<string>();
        ReadOnlySpan<Wild3Element> elems = [Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind, Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark];
        foreach (Wild3Element e in elems)
        {
            switch (AffinityOf(e))
            {
                case Wild3Affinity.Weak: weak.Add(e.ToString()); break;
                case Wild3Affinity.Resist: res.Add(e.ToString()); break;
                case Wild3Affinity.Null: nul.Add(e.ToString()); break;
                case Wild3Affinity.Absorb: abs.Add(e.ToString()); break;
                case Wild3Affinity.Active50:
                case Wild3Affinity.Active100: act.Add(e.ToString()); break;
            }
        }
        var parts = new List<string>();
        if (weak.Count > 0) parts.Add("W:" + string.Join(",", weak));
        if (res.Count > 0) parts.Add("R:" + string.Join(",", res));
        if (nul.Count > 0) parts.Add("N:" + string.Join(",", nul));
        if (act.Count > 0) parts.Add("A+:" + string.Join(",", act));
        if (abs.Count > 0) parts.Add("A:" + string.Join(",", abs));
        return string.Join("  ", parts);
    }

    /// <summary>Formats all non-normal elemental affinities using retail <c>SCUS_972.03 0x002E3448</c> Analyze labels (<c>Weakness</c>, <c>Halved</c>, <c>Resistant</c>, <c>Absorbed</c>).</summary>
    public string FormatRetailAffinitySummary(IReadOnlyList<string>? analyzeLabels)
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
            switch (AffinityOf(e))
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
    public bool AttackHalved { get; set; }
    public int AttackHalvedTurns { get; set; }
    public bool DefenseHalved { get; set; }
    public int DefenseHalvedTurns { get; set; }
    public bool MagicHalved { get; set; }
    public int MagicHalvedTurns { get; set; }
    public bool MagicDefenseHalved { get; set; }
    public int MagicDefenseHalvedTurns { get; set; }
    public bool SpeedHalved { get; set; }
    public int SpeedHalvedTurns { get; set; }
    public int AimHalvedTurns { get; set; }
    public int EvaHalvedTurns { get; set; }
    public int CursedTurns { get; set; }
    /// <summary>Remaining turns for retail enemy ATT Up / Hyper (<c>SCUS_972.03 +0x26F0</c>, 3..6 turns; 0 = legacy synthetic telegraph or inactive).</summary>
    public int ChargedTurns { get; set; }
    /// <summary>True while buffed by retail enemy DEF Up (<c>BuffBits &amp; 0x0002</c>, e.g. Zips up / Epidermal Shell).</summary>
    public bool DefenseBoosted { get; set; }
    public int DefenseBoostedTurns { get; set; }
    /// <summary>True while buffed by retail enemy MAG Up (<c>BuffBits &amp; 0x0004</c>, e.g. Action #467 Great Booster).</summary>
    public bool MagicBoosted { get; set; }
    public int MagicBoostedTurns { get; set; }
    /// <summary>True while buffed by retail enemy MGR Up (<c>BuffBits &amp; 0x0008</c>, e.g. Action #758 Protect).</summary>
    public bool MagicDefenseBoosted { get; set; }
    public int MagicDefenseBoostedTurns { get; set; }
    /// <summary>True while buffed by retail enemy EVA Up (<c>BuffBits &amp; 0x0010</c>, e.g. Action #768 Turbulence).</summary>
    public bool EvaBoosted { get; set; }
    public int EvaBoostedTurns { get; set; }
    /// <summary>True while buffed by retail enemy RFX Up (<c>BuffBits &amp; 0x0020</c>, e.g. Action #769 Quick).</summary>
    public bool SpeedBoosted { get; set; }
    public int SpeedBoostedTurns { get; set; }
    /// <summary>True while buffed by retail enemy AIM Up (<c>BuffBits &amp; 0x4000</c>, e.g. Action #467 Great Booster).</summary>
    public bool AimBoosted { get; set; }
    public int AimBoostedTurns { get; set; }
    /// <summary>True while protected by retail enemy Reflect (<c>BuffBits &amp; 0x0080</c>, e.g. Action #775 Reflect / #259 Arcana Disposal).</summary>
    public bool Reflecting { get; set; }
    /// <summary>Remaining turns for temporary enemy Reflect (<c>SCUS_972.03 +0x26F8</c>, 3..6 turns; 0 = permanent/innate or inactive).</summary>
    public int ReflectTurns { get; set; }
    /// <summary>True while protected by retail enemy Status Lock (<c>BuffBits &amp; 0x0100</c> / <c>BTLMON +0xBA</c>, combatant buff slot 9 = <c>4025</c>: blocks all statuses except Fallen).</summary>
    public bool StatusLocked { get; set; }
    public int StatusLockedTurns { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xAA..+0xBA</c> innate battle-start buffs (<c>SCUS_972.03 0x0016FAB4..0x0016FC94</c>).</summary>
    public Wild3MonsterStartBuffs StartBuffs { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xE0</c> float32 3D monster model scale (<c>SCUS_972.03 0x0021ECBC / 0x002418C8</c>).</summary>
    public float ModelScale { get; set; } = 1f;
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xFC</c> overhead status/target anchor height in PS2 units (<c>110..360</c>, or <c>0</c> when absent).</summary>
    public float OverheadAnchorY { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xDC</c> behavior flags (<c>Hovering/BossDefeatPose/BossDeathDissolve/LargeBody/Spectral</c>).</summary>
    public Wild3MonsterBehaviorFlags BehaviorFlags { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0x14E</c> PS2 GS alpha opacity for <c>Spectral (0x0200)</c> monsters (<c>0.50..0.70</c>, or <c>1.0</c> for opaque monsters).</summary>
    public float SpectralAlpha { get; set; } = 1f;
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xE8</c> body collision radius in PS2 units (<c>20..120+</c>, or <c>0</c> when absent).</summary>
    public float BodyRadius { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xF0</c> ground shadow/reticle radius in PS2 units (<c>30..100+</c>, or <c>0</c> when absent).</summary>
    public float ShadowRadius { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0xE4</c> Cross-Fire movement speed (<c>SCUS_972.03 0x00192E8C</c>: <c>0</c> stationary, <c>80</c> standard, <c>320</c> fast).</summary>
    public float MoveSpeed { get; set; } = 80f;
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0x100</c> body-center hit/VFX anchor height in PS2 units (<c>5..200</c>, or <c>0</c> when absent).</summary>
    public float HitAnchorY { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 <c>+0x138</c> dedicated boss death animation track (<c>SCUS_972.03 0x00200D7C / 0x0024A994</c>, <c>0</c> when standard death clip <c>10</c>).</summary>
    public short BossDeathAnimId { get; set; }
    public bool Charged { get; set; }
    public bool Countering { get; set; }
    /// <summary>True while <c>M#44 Virsago</c>'s <c>#500 Eye for an Eye</c> has armed Slot 2 <c>#644 Counter Drill Arm</c> (<c>SCUS_972.03 0x00248030</c>, cleared at end of round at <c>0x0024A8E8</c>).</summary>
    public bool EyeForAnEyeArmed { get; internal set; }
    /// <summary>True when retail runtime AI mutation has cleared Slot 1's counter (<c>F#71 Asgard</c> Thunder barrier shatter at <c>0x002460E4</c>, <c>F#91/92/93 Zein</c> <c>#501 Intercepts cancelled.</c> at <c>0x0024676C/0x2467A4/0x24682C</c> or non-intercept rounds at <c>0x00248ED0</c>).</summary>
    public bool Slot1CounterDisarmed { get; internal set; }
    /// <summary>True while airborne during <c>F#88 Lombardia</c> or <c>#753 Float</c> (<c>SCUS_972.03 0x0024A608..0x0024A6A8</c>, bit <c>0x2000</c>).</summary>
    public bool Airborne { get; set; }
    /// <summary>True while this enemy carries scripted invulnerability (<c>SCUS_972.03 0x0024A5F4</c>/<c>0x0024A790</c> bit <c>0x04</c>: <c>F#86 Chameleon Man</c> stealth, <c>F#1101 Siegfried</c> turns 1..3).</summary>
    public bool ScriptedInvulnerable { get; set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 byte <c>+0xA8</c> combat traits (<c>SCUS_972.03 0x0016FC9C / 0x00204B64 / 0x0020CDD4 / 0x00213E5C</c>).</summary>
    public Wild3MonsterTraits TraitFlags { get; set; }
    /// <summary>True when <c>+0xA8 &amp; 0x01</c> grants permanent innate Reflect (<c>0x0016FC9C</c>).</summary>
    public bool HasInnateReflect => TraitFlags.HasFlag(Wild3MonsterTraits.InnateReflect);
    /// <summary>True when <c>+0xA8 &amp; 0x02</c> nullifies all magic/Arcana attacks (<c>0x00204BC4 / 0x0020CE50</c>).</summary>
    public bool IsMagicImmune => TraitFlags.HasFlag(Wild3MonsterTraits.MagicImmune);
    /// <summary>True when <c>+0xA8 &amp; 0x08</c> unconditionally nullifies all physical/ARM attacks even during System Chronos (<c>0x00204B64</c>).</summary>
    public bool HasHardPhysicalImmunity => TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalImmune);
    /// <summary>True when <c>+0xA8 &amp; 0x04</c> guards physical/ARM attacks outside System Chronos (<c>0x0014972C..0x0014974C</c>).</summary>
    public bool HasPhysicalGuard => TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalGuard);
    /// <summary>True when <c>+0xA8 &amp; (0x04 | 0x08)</c> nullifies physical/ARM attacks outside System Chronos (<c>0x0014972C / 0x00204B64 / 0x0020CDD4</c>).</summary>
    public bool IsPhysicalImmune => (TraitFlags & (Wild3MonsterTraits.PhysicalGuard | Wild3MonsterTraits.PhysicalImmune)) != Wild3MonsterTraits.None;
    /// <summary>True when <c>+0xA8 &amp; 0x20</c> marks an Undead body (<c>0x00213E5C / 0x002140F8</c>: HP-drain reversal &amp; Critical Instant-KO immunity).</summary>
    public bool IsUndeadBody => TraitFlags.HasFlag(Wild3MonsterTraits.UndeadBody);
    /// <summary>Retail Bronze stage >= 3 zeroes enemy ATT (<c>SCUS_972.03 0x00208764..0x00208784</c>, <c>+0x26D8</c>).</summary>
    public int EffectiveAttack => Status.HasFlag(Wild3Status.Bronze) && (BronzeStage == 0 || BronzeStage >= 3) ? 0 : (AttackHalved ? Attack / 2 : Attack);
    /// <summary>Retail DEF (<c>+0x26DA</c>): <c>Shield (0x26F1)</c> scales incoming physical power by <c>12/16</c> (<c>0x0021242C</c>), NOT DEF.</summary>
    public int EffectiveDefense => DefenseHalved ? Defense / 2 : Defense;
    /// <summary>Retail MAG (<c>+0x26DC</c>): <c>Mighty Might (0x26F2)</c> adds <c>+100%</c> post-MGR magic damage (<c>0x00213BC4</c>), NOT MAG.</summary>
    public int EffectiveMagic => MagicHalved ? Magic / 2 : Magic;
    /// <summary>Retail MGR (<c>+0x26DE</c>): <c>Protect (0x26F3)</c> scales incoming magic power by <c>12/16</c> (<c>0x00212458</c>), NOT MGR.</summary>
    public int EffectiveMagicDefense => MagicDefenseHalved ? MagicDefense / 2 : MagicDefense;
    /// <summary>Retail Bronze stage >= 4 zeroes AIM (<c>SCUS_972.03 0x00208788..0x002087A8</c>, <c>+0x26E0</c>); AIM Up (<c>0x26F6</c>) * 200/100 then AIM Down (<c>0x2706</c>) * 50/100 (<c>0x00207D58..0x002080EC</c>).</summary>
    public int EffectiveAim
    {
        get
        {
            if (Status.HasFlag(Wild3Status.Bronze) && (BronzeStage == 0 || BronzeStage >= 4)) return 0;
            int val = AimBoosted ? Aim * 2 : Aim;
            return AimHalved ? val / 2 : val;
        }
    }
    /// <summary>Retail Bronze stage >= 2 zeroes EVA (<c>SCUS_972.03 0x0020865C..0x0020867C</c>, <c>+0x26E2</c>); EVA Up (<c>0x26F4</c>) * 200/100 then EVA Down (<c>0x2704</c>) * 50/100 (<c>0x00207094..0x002073BC</c>, <c>0x00207CF4..0x0020801C</c>).</summary>
    public int EffectiveEva
    {
        get
        {
            if (Status.HasFlag(Wild3Status.Bronze) && (BronzeStage == 0 || BronzeStage >= 2)) return 0;
            if (Airborne) return 999;
            int val = EvaBoosted ? Eva * 2 : Eva;
            return EvaHalved ? val / 2 : val;
        }
    }
    /// <summary>Retail Bronze stage >= 1 zeroes RFX (<c>SCUS_972.03 0x00208640..0x00208658</c>, <c>+0x26E4</c>); RFX Up (<c>0x26F5</c>) * 150/100 then RFX Down (<c>0x2705</c>) * 50/100 (<c>0x0020702C..0x00207424</c>, <c>0x00207C8C..0x00208084</c>).</summary>
    public int EffectiveReflex
    {
        get
        {
            if (Status.HasFlag(Wild3Status.Bronze)) return 0;
            int val = SpeedBoosted ? Reflex * 3 / 2 : Reflex;
            return SpeedHalved ? val / 2 : val;
        }
    }
    /// <summary>Remaining rounds of retail Elemental Active +50% damage boost (<c>SCUS_972.03 0x00213688 / 0x00213BE8</c>, combatant byte <c>+9980</c>).</summary>
    public int ActiveBoostTurns50 { get; set; }
    /// <summary>Remaining rounds of retail Elemental Active +100% damage boost (<c>SCUS_972.03 0x002136B8 / 0x00213C1C</c>, combatant byte <c>+9981</c>).</summary>
    public int ActiveBoostTurns100 { get; set; }
    public bool HasAnyActiveBuff => Charged || Countering || DefenseBoosted || MagicBoosted || MagicDefenseBoosted || EvaBoosted || SpeedBoosted || AimBoosted || Reflecting || StatusLocked || ActiveBoostTurns50 > 0 || ActiveBoostTurns100 > 0;
    public bool HasAnyDispellableBuff => Charged || Countering || DefenseBoosted || MagicBoosted || MagicDefenseBoosted || EvaBoosted || SpeedBoosted || AimBoosted || (Reflecting && !HasInnateReflect) || StatusLocked || ActiveBoostTurns50 > 0 || ActiveBoostTurns100 > 0;
    public bool HasAnyActiveDebuff => AttackHalved || DefenseHalved || MagicHalved || MagicDefenseHalved || EvaHalved || SpeedHalved || AimHalved || Cursed;
    public void ClearAllBuffs()
    {
        Charged = false; ChargedTurns = 0;
        Countering = false;
        DefenseBoosted = false; DefenseBoostedTurns = 0;
        MagicBoosted = false; MagicBoostedTurns = 0;
        MagicDefenseBoosted = false; MagicDefenseBoostedTurns = 0;
        EvaBoosted = false; EvaBoostedTurns = 0;
        SpeedBoosted = false; SpeedBoostedTurns = 0;
        AimBoosted = false; AimBoostedTurns = 0;
        Reflecting = HasInnateReflect;
        ReflectTurns = 0;
        StatusLocked = false; StatusLockedTurns = 0;
        ActiveBoostTurns50 = 0;
        ActiveBoostTurns100 = 0;
    }

    /// <summary>Clears all 8 retail enemy stat/Curse debuffs and their turn timers (<c>SCUS_972.03 +0x2700..+0x2708</c>).</summary>
    public void ClearAllDebuffs()
    {
        AttackHalved = false; AttackHalvedTurns = 0;
        DefenseHalved = false; DefenseHalvedTurns = 0;
        MagicHalved = false; MagicHalvedTurns = 0;
        MagicDefenseHalved = false; MagicDefenseHalvedTurns = 0;
        EvaHalved = false; EvaHalvedTurns = 0;
        SpeedHalved = false; SpeedHalvedTurns = 0;
        AimHalved = false; AimHalvedTurns = 0;
        Cursed = false; CursedTurns = 0;
    }

    /// <summary>Applies retail <c>BTL/BTLMON.BIN +0xAA..+0xBA</c> timed battle-start buffs (<c>SCUS_972.03 0x0016FAB4..0x0016FC94</c>, 3..6 turns via <c>0x206A80</c>).</summary>
    public void ApplyStartBuffs(Random? rng = null)
    {
        if (StartBuffs == Wild3MonsterStartBuffs.None) return;
        int Roll() => Wild3Battle.RetailBuffDuration(2, rng ?? Random.Shared);
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.AttackUp)) { Charged = true; ChargedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.DefenseUp)) { DefenseBoosted = true; DefenseBoostedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.MagicUp)) { MagicBoosted = true; MagicBoostedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.MagicDefenseUp)) { MagicDefenseBoosted = true; MagicDefenseBoostedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.EvaUp)) { EvaBoosted = true; EvaBoostedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.SpeedUp)) { SpeedBoosted = true; SpeedBoostedTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.Reflect)) { Reflecting = true; if (!HasInnateReflect) ReflectTurns = Roll(); }
        if (StartBuffs.HasFlag(Wild3MonsterStartBuffs.StatusLock)) { StatusLocked = true; StatusLockedTurns = Roll(); }
    }

    /// <summary>Decrements all active timed enemy buff (<c>+0x26F0..+0x26F9</c>) and debuff (<c>+0x2700..+0x2708</c>) counters at end of round (<c>SCUS_972.03 0x0020572C..0x002059F4</c>).</summary>
    public void TickTimedBuffsAndDebuffs()
    {
        if (Charged && ChargedTurns > 0 && --ChargedTurns <= 0) Charged = false;
        if (DefenseBoosted && DefenseBoostedTurns > 0 && --DefenseBoostedTurns <= 0) DefenseBoosted = false;
        if (MagicBoosted && MagicBoostedTurns > 0 && --MagicBoostedTurns <= 0) MagicBoosted = false;
        if (MagicDefenseBoosted && MagicDefenseBoostedTurns > 0 && --MagicDefenseBoostedTurns <= 0) MagicDefenseBoosted = false;
        if (EvaBoosted && EvaBoostedTurns > 0 && --EvaBoostedTurns <= 0) EvaBoosted = false;
        if (SpeedBoosted && SpeedBoostedTurns > 0 && --SpeedBoostedTurns <= 0) SpeedBoosted = false;
        if (AimBoosted && AimBoostedTurns > 0 && --AimBoostedTurns <= 0) AimBoosted = false;
        if (Reflecting && !HasInnateReflect && ReflectTurns > 0 && --ReflectTurns <= 0) Reflecting = false;
        if (StatusLocked && StatusLockedTurns > 0 && --StatusLockedTurns <= 0) StatusLocked = false;
        if (AttackHalved && AttackHalvedTurns > 0 && --AttackHalvedTurns <= 0) AttackHalved = false;
        if (DefenseHalved && DefenseHalvedTurns > 0 && --DefenseHalvedTurns <= 0) DefenseHalved = false;
        if (MagicHalved && MagicHalvedTurns > 0 && --MagicHalvedTurns <= 0) MagicHalved = false;
        if (MagicDefenseHalved && MagicDefenseHalvedTurns > 0 && --MagicDefenseHalvedTurns <= 0) MagicDefenseHalved = false;
        if (EvaHalved && EvaHalvedTurns > 0 && --EvaHalvedTurns <= 0) EvaHalved = false;
        if (SpeedHalved && SpeedHalvedTurns > 0 && --SpeedHalvedTurns <= 0) SpeedHalved = false;
        if (AimHalved && AimHalvedTurns > 0 && --AimHalvedTurns <= 0) AimHalved = false;
        if (Cursed && CursedTurns > 0 && --CursedTurns <= 0) Cursed = false;
    }

    /// <summary>Mirrors target Drifter combat stats onto this enemy (<c>#580 Install Data</c>, <c>M#135 Doppelganger</c>).</summary>
    public void MirrorDrifterStats(int attack, int magic, int defense, int magicDefense)
    {
        Attack = Math.Max(Attack, attack);
        Magic = Math.Max(Magic, magic);
        Defense = Math.Max(Defense, defense);
        MagicDefense = Math.Max(MagicDefense, magicDefense);
    }
    /// <summary>True while afflicted by <c>Curse</c> Arcana (Action #72, <c>0x2082E4..0x208638</c>), doubling vulnerability percentages (capped at 100%).</summary>
    public bool Cursed { get; set; }
    /// <summary>Active retail status ailments on this enemy (Poison, Disease, Sleep, Paralysis, Confusion, Glass, Bronze, Amnesia, Misery).</summary>
    public Wild3Status Status { get; set; }
    /// <summary>Retail 5-stage Bronze petrification counter (<c>SCUS_972.03 0x0020B784</c> / <c>0x00205A78</c>): <c>1..4</c> = countdown <c>4..1</c>, <c>5</c> = fully Bronzed.</summary>
    public int BronzeStage { get; set; }
    /// <summary>True when fully Bronzed (<c>+10009 == 5</c>, or direct <see cref="Wild3Status.Bronze"/> flag with stage 0 for standalone tests).</summary>
    public bool IsFullyBronzed => Status.HasFlag(Wild3Status.Bronze) && (BronzeStage == 0 || BronzeStage >= 5);
    /// <summary>Remaining rounds for temporary battle statuses (<c>SCUS_972.03 0x00206B90</c> / <c>0x002059F8..0x00205A74</c>).</summary>
    public int SleepTurns { get; set; }
    public int ParalysisTurns { get; set; }
    public int ConfusionTurns { get; set; }
    public int GlassTurns { get; set; }
    /// <summary>True while afflicted by <c>Sleep</c> Arcana (Action #42, 32 FP, <c>0x2041C8</c>): guarantees all ARM pellets hit and wakes on physical hit.</summary>
    public bool Asleep
    {
        get => Status.HasFlag(Wild3Status.Sleep);
        set
        {
            if (value) Status |= Wild3Status.Sleep;
            else { Status &= ~Wild3Status.Sleep; SleepTurns = 0; }
        }
    }
    /// <summary>True while afflicted by retail AIM Down (<c>AimDownRate</c> +0x60), halving enemy AIM.</summary>
    public bool AimHalved { get; set; }
    /// <summary>True while afflicted by retail EVA Down (<c>EvaDownRate</c> +0x62), halving enemy EVA.</summary>
    public bool EvaHalved { get; set; }
    /// <summary>Returns the base <c>BTL/BTLMON.BIN</c> sub-block 7 vulnerability percentage for <paramref name="status"/>.</summary>
    public int StatusVulnerabilityRate(Wild3Status status) => status switch
    {
        Wild3Status.Disease => DiseaseRate,
        Wild3Status.Poison => PoisonRate,
        Wild3Status.Sleep => SleepRate,
        Wild3Status.Paralysis => ParalysisRate,
        Wild3Status.Confusion => ConfusionRate,
        Wild3Status.Glass => GlassRate,
        Wild3Status.Bronze => BronzeRate,
        Wild3Status.Amnesia => AmnesiaRate,
        Wild3Status.Misery => MiseryRate,
        Wild3Status.Fallen => FallenRate,
        _ => 0,
    };
    /// <summary>
    /// Returns the enemy's retail status-ailment susceptibility (<c>BTLMON.BIN +0x78..+0x8C</c>, <c>0..100%</c>).
    /// Per <c>SCUS_972.03 0x00208284..0x00208638</c>, <c>Curse</c> (<c>+0x2708</c>) doubles only the 9 special-arcana
    /// vulnerabilities (<c>+0x66..+0x76</c>), NOT status-ailment susceptibilities (<c>+0x78..+0x8C</c>).
    /// </summary>
    public int EffectiveStatusVulnerability(Wild3Status status) => Math.Clamp(StatusVulnerabilityRate(status), 0, 100);
    /// <summary>Retail debuff vulnerability rates from <c>BTLMON.BIN</c> sub-block 7 <c>+0x58..+0x64</c> (<c>0x20AAE8..0x20AE34</c>).</summary>
    public int AttDownRate { get; init; } = 100;
    public int DefDownRate { get; init; } = 100;
    public int MagDownRate { get; init; } = 100;
    public int MgrDownRate { get; init; } = 100;
    public int AimDownRate { get; init; } = 100;
    public int EvaDownRate { get; init; } = 100;
    public int RfxDownRate { get; init; } = 100;
    /// <summary>Retail status vulnerability rates from <c>BTLMON.BIN</c> sub-block 7 <c>+0x78..+0x8C</c> (<c>0x20B340..0x20B788</c>).</summary>
    public int DiseaseRate { get; init; } = 100;
    public int PoisonRate { get; init; } = 100;
    public int SleepRate { get; init; } = 100;
    public int ParalysisRate { get; init; } = 100;
    public int ConfusionRate { get; init; } = 100;
    public int GlassRate { get; init; } = 100;
    public int BronzeRate { get; init; } = 100;
    public int AmnesiaRate { get; init; } = 100;
    public int MiseryRate { get; init; } = 100;
    /// <summary>Retail Undead / Requiem vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x66</c> (<c>0x20B900</c>: 0 or 100).</summary>
    public int UndeadRate { get; init; }
    /// <summary>Retail Eraser vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x6A</c> (<c>0x20DA88</c>).</summary>
    public int EraserRate { get; init; } = 100;
    /// <summary>Retail Grav vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x6C</c> (<c>0x208DB0</c>).</summary>
    public int GravRate { get; init; } = 100;
    /// <summary>Retail Weaken vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x6E</c> (<c>0x20DC84</c>).</summary>
    public int WeakenRate { get; set; } = 100;
    /// <summary>Retail Copy Ability vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x70</c> (<c>0x20DD28</c>).</summary>
    public int CopyAbilityRate { get; init; } = 100;
    /// <summary>Retail Synchronizer vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x72</c> (<c>0x20E2B4</c>).</summary>
    public int SynchronizerRate { get; init; } = 100;
    /// <summary>Retail Exploder vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x74</c> (<c>0x20E3C0</c>).</summary>
    public int ExploderRate { get; init; } = 100;
    /// <summary>Retail Lifedrain (#70) vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x76</c> (<c>0x20E4AC</c>).</summary>
    public int LifedrainRate { get; init; } = 100;
    /// <summary>True when armed with retail <c>#68 Exploder</c> (<c>SCUS_972.03 +0x279A</c>, <c>0x20E444</c>): detonates on next turn (<c>0x157250</c>/<c>0x1E26A0</c>).</summary>
    public bool ExploderArmed { get; set; }
    /// <summary>Retail Instant Death / Fallen vulnerability from <c>BTLMON.BIN</c> sub-block 7 <c>+0x86</c> (<c>0x2099DC</c>).</summary>
    public int FallenRate { get; init; } = 100;
    /// <summary>
    /// Applies retail <c>Curse</c> (<c>SCUS_972.03 0x00208284..0x00208638</c>) to the 9 <c>BTLMON.BIN +0x66..+0x76</c>
    /// special-arcana vulnerabilities (Undead/Eraser/Grav/Weaken/CopyAbility/Synchronizer/Exploder/Lifedrain):
    /// doubles <paramref name="baseRate"/> capped at 100%.
    /// </summary>
    public int EffectiveVulnerability(int baseRate) =>
        Math.Clamp(Cursed ? baseRate * 2 : baseRate, 0, 100);
    public bool Enraged => Alive && MaxHp >= 1000 && Hp <= MaxHp / 4;
    public bool Alive => Hp > 0;
}

/// <summary>
/// Godot-free Wild Arms 3 turn-based battle engine: ARM bullets and Reload, Force Points (FP), Force Abilities
/// (Arcana, Gatling, Mystic, Guardian Summon), Pickpocket/Steal, Elemental Weaknesses, Status Effects, Enemy AI
/// Magic, RFX turn order, AIM/EVA criticals, and Victory rewards/drops applied directly to <see cref="Wild3World"/>.
/// </summary>
/// <summary>Result of executing a Guardian Medium Arcana spell in battle.</summary>
public readonly record struct Wild3ArcanaOutcome(bool Succeeded, int Magnitude, bool IsHeal, string Summary);

public sealed class Wild3Battle
{
    private readonly HashSet<int> _guarding = [];
    // SCUS_972.03 0x00209DF8 / 0x002054C0: enemy slots currently in Guard stance (+0x2798 == 1, cleared at EOR & Reset).
    private readonly HashSet<int> _enemyGuarding = [];
    private readonly HashSet<int> _accelerated = [];
    private readonly Dictionary<int, int> _hasted = [];
    private readonly Dictionary<int, int> _hyper = [];
    // SCUS_972.03 0x005BE698[crewIdx] (0x215BAC/0x1F9848/0x204EB0): Sandcraft #104 dedicated crew RFX 3/2 timer (3..6 actions, non-refreshing, ticks on crew action).
    private readonly Dictionary<int, int> _sandcraftSpeedTurns = [];
    /// <summary>Remaining retail Sandcraft <c>#104</c> speed-boost actions (<c>SCUS_972.03 0x005BE698[crewIdx]</c>, <c>3/2</c> RFX) for <paramref name="memberIndex"/>.</summary>
    public int GetSandcraftSpeedTurns(int memberIndex) => _sandcraftSpeedTurns.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail Lombardia <c>#112</c> speed/evasion turns (<c>SCUS_972.03 0x005BE70A</c>: RFX 3/2, EVA 5/4, non-refreshing).</summary>
    public int LombardiaSpeedTurns { get; private set; }
    /// <summary>Remaining retail Lombardia <c>#113</c> barrier turns (<c>SCUS_972.03 0x005BE70C</c>: halves incoming damage, non-refreshing).</summary>
    public int LombardiaBarrierTurns { get; private set; }
    /// <summary>Remaining retail Lombardia <c>#115</c> Overdrive turns (<c>SCUS_972.03 0x005BE70E</c>: +200% outgoing damage, 2x FP gains, expires into 3 turns Overheat).</summary>
    public int LombardiaOverdriveTurns { get; private set; }
    /// <summary>Remaining retail Lombardia Overdrive exhaustion / Overheat turns (<c>SCUS_972.03 0x005BE710</c>: +200% incoming damage for 3 turns after #115 expires).</summary>
    public int LombardiaOverheatTurns { get; private set; }
    public bool IsMemberHyper(int memberIndex) => _hyper.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaOverdriveTurns > 0);
    public bool IsMemberInspired(int memberIndex) => _inspired.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaOverdriveTurns > 0);
    public bool IsMemberHasted(int memberIndex) => _hasted.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaSpeedTurns > 0) || (IsSandcraftBattle && _sandcraftSpeedTurns.ContainsKey(memberIndex));
    public bool IsMemberTurbulent(int memberIndex) => _turbulence.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaSpeedTurns > 0);
    public bool IsMemberValiant(int memberIndex) => _valiantBuff.ContainsKey(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Hyper</c> (<c>0x26F0</c>), or <c>0</c>.</summary>
    public int GetHyperTurns(int memberIndex) => _hyper.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Mighty Might</c> (<c>0x26F2</c>), or <c>0</c>.</summary>
    public int GetInspiredTurns(int memberIndex) => _inspired.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Valiant</c> (<c>0x26FE</c>), or <c>0</c>.</summary>
    public int GetValiantTurns(int memberIndex) => _valiantBuff.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Quicken</c> (<c>0x26F5</c>), or <c>0</c>.</summary>
    public int GetHastedTurns(int memberIndex) => _hasted.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Turbulence</c> (<c>0x26F4</c>), or <c>0</c>.</summary>
    public int GetTurbulenceTurns(int memberIndex) => _turbulence.GetValueOrDefault(memberIndex);
    /// <summary>Remaining retail buff turns (<c>3..6</c>, <c>0x00206A80</c>) for <c>Status Lock</c> (<c>0x26F9</c>), or <c>0</c>.</summary>
    public int GetStatusLockTurns(int memberIndex) => _statusLockBuff.GetValueOrDefault(memberIndex);
    /// <summary>True while retail <c>#54 Replay</c> (<c>SCUS_972.03 0x00468950 buff=0x1000</c>) is active on <paramref name="memberIndex"/>.</summary>
    public bool IsReplaying(int memberIndex) => _replaying.Contains(memberIndex);
    private readonly HashSet<int> _fullGuarding = [];
    private readonly Dictionary<int, int> _inspired = [];
    // SCUS_972.03 +0x26F8 (0x08($16)): timed 3..6 turn Reflect buff (0x20A854/0x205830), NOT consumed on single bounce (0x14D9F8).
    private readonly Dictionary<int, int> _reflecting = [];
    /// <summary>True when party member <paramref name="memberIndex"/> has Reflect (<c>+0x26F8</c>) active.</summary>
    public bool IsMemberReflecting(int memberIndex) => _reflecting.ContainsKey(memberIndex);
    // SCUS_972.03 +0x2798 distinguishes manual Guard (1, 0x0014FFB0), #31 SOS Guard (2, 0x002192D8), and #25 Defender auto-Guard (3, 0x0014D710).
    private readonly HashSet<int> _sosGuarding = [];
    private readonly HashSet<int> _defenderGuarding = [];
    private readonly HashSet<int> _roundStartGuardProcessed = [];
    /// <summary>True when party member <paramref name="memberIndex"/> is currently Guarding (<c>+0x2798</c> != 0).</summary>
    public bool IsMemberGuarding(int memberIndex) => _guarding.Contains(memberIndex);
    /// <summary>True when party member <paramref name="memberIndex"/> is Guarding via <c>#31 SOS Guard</c> (<c>+0x2798 == 2</c>).</summary>
    public bool IsMemberSosGuarding(int memberIndex) => _sosGuarding.Contains(memberIndex);
    /// <summary>True when party member <paramref name="memberIndex"/> entered Guard via <c>#25 Defender</c> intercept (<c>+0x2798 == 3</c>, <c>0x0014D710</c>).</summary>
    public bool IsMemberDefenderGuarding(int memberIndex) => _defenderGuarding.Contains(memberIndex);
    /// <summary>True when party member <paramref name="memberIndex"/> is in manual Guard (<c>+0x2798 == 1</c> or Full Guard, counted by <c>#65 Arc Impulse</c> <c>0x00209D1C</c>).</summary>
    public bool IsMemberManualGuarding(int memberIndex) =>
        (_guarding.Contains(memberIndex) && !_sosGuarding.Contains(memberIndex) && !_defenderGuarding.Contains(memberIndex))
        || _fullGuarding.Contains(memberIndex);
    public bool IsEnemyGuarding(int enemyIndex) => _enemyGuarding.Contains(enemyIndex);
    private readonly HashSet<int> _invisible = [];
    private readonly Dictionary<int, int> _turbulence = [];
    private readonly Dictionary<int, int> _valiantBuff = [];
    private readonly Dictionary<int, Wild3Element> _attachedElement = [];
    private readonly Dictionary<int, int> _barrierHp = [];
    private readonly Dictionary<int, int> _statusLockBuff = [];
    // SCUS_972.03 0x002133A8..0x00213454 & 0x002055D0..0x0020560C: status 0x271B (0x2b($16)) ignited by Fire on Monster IDs 369..372 (Afro/Todd/Cat(?)/Shady).
    private readonly HashSet<int> _burningAfroEnemies = [];
    /// <summary>True when enemy <paramref name="enemyIndex"/> (Monster IDs 369..372) has caught fire (<c>0x271B</c>, 5% MaxHP EOR burn).</summary>
    public bool IsEnemyBurningAfro(int enemyIndex) => _burningAfroEnemies.Contains(enemyIndex);
    private readonly HashSet<int> _permanence = [];
    private readonly HashSet<int> _replaying = [];
    // SCUS_972.03 +0x26F7 (Lucky buff, +1 tier) & +0x2707 (Luck Down debuff, -1 tier): mutually exclusive 3..6 turn timers (0x207DC4/0x2080F4/0x20A804/0x20AE60).
    private readonly Dictionary<int, int> _partyLuckUpTurns = [];
    private readonly Dictionary<int, int> _partyLuckDownTurns = [];
    /// <summary>Current in-battle Luck tier modifier (<c>-1..+1</c>) for party slot <paramref name="memberIndex"/>.</summary>
    public int GetMemberLuckDelta(int memberIndex) =>
        (_partyLuckUpTurns.ContainsKey(memberIndex) ? 1 : 0) - (_partyLuckDownTurns.ContainsKey(memberIndex) ? 1 : 0);
    private readonly (int Hp, int Mp, int Bullets, Wild3Status Status)[] _initialPartyState;
    private readonly (int Hp, int MaxHp, int Attack, int Defense, int Magic, int MagicDefense, int Reflex, int Eva, Wild3ElementAffinities Affinities)[] _initialEnemyState;
    // SCUS_972.03 0x0016CF90..0x0016CFBC: battle entry copies 0x664890 -> 0x66C4B0 (0x4550 bytes incl. inventory & Gella).
    private readonly int[] _initialInventory;
    private readonly int _initialGella;
    private readonly Dictionary<int, int> _elementNullBoostTurns = [];
    private readonly Dictionary<int, int> _elementAbsorbBoostTurns = [];
    private readonly Dictionary<int, int> _synchronizedEnemyToAlly = [];
    // SCUS_972.03 +0x2700..+0x2706: timed 3..6 turn stat debuffs (0x206B90), unconditionally ticked at 0x2058D8..0x2059F8.
    private readonly Dictionary<int, int> _partyAtkHalved = [];
    private readonly Dictionary<int, int> _partyFragile = [];
    private readonly Dictionary<int, int> _partyMagHalved = [];
    private readonly Dictionary<int, int> _partyFeebleMind = [];
    private readonly Dictionary<int, int> _partyEvaHalved = [];
    private readonly Dictionary<int, int> _partySlowed = [];
    // SCUS_972.03 0x00207D58..0x00207DC0 & 0x0020A79C..0x0020A7EC: party AIM Up buff (+0x26F6 / 9974, BuffBits & 0x4000, AIM * 2).
    private readonly Dictionary<int, int> _partyAimUpTurns = [];
    private readonly Dictionary<int, int> _partyAimHalved = [];
    private readonly Dictionary<int, int> _partyCursed = [];
    // SCUS_972.03 0x0020E444 (+0x279A) & 0x0020A248 (+0x2730): Reflected #68 Exploder bomb & Reflected #57 Weaken on party members.
    private readonly HashSet<int> _partyExploderArmed = [];
    private readonly Dictionary<int, HashSet<Wild3Element>> _partyWeakenedElements = [];
    private readonly HashSet<int> _fledEnemies = [];
    // SCUS_972.03 0x001FF834..0x001FF968: per-enemy stolen item (-0x5B9C) & stolen Gella (-0x5BA0) returned on defeat if enemy did not flee.
    private readonly Dictionary<int, List<int>> _enemyStolenItems = [];
    private readonly Dictionary<int, int> _enemyStolenGella = [];
    // SCUS_972.03 0x00576EA4 (0x0020F7C8 / 0x0021B810 / 0x0021BC28 / 0x00155E3C): round-scoped combo mark set by Flags1&0x02 (#248/#610/#720).
    private int _comboMarkTargetMemberIndex = -1;
    /// <summary>Retail <c>SCUS_972.03 0x00576EA4</c> combo-mark party target set by <c>Flags1 &amp; 0x02</c> (<c>#248 Gob Army</c>, <c>#610 Cannibal Carnival</c>, <c>#720 Premium Combination</c>) until EOR, or <c>-1</c>.</summary>
    public int ComboMarkTargetMemberIndex => _comboMarkTargetMemberIndex;
    // SCUS_972.03 0x001FDDEC / 0x001FDEE4 (-0x5CE0 / -0x5CE2): once-per-round guards for #42 Restoration and #41 Regeneration, cleared at round start (0x15AB5C / 0x208878).
    private readonly HashSet<int> _restorationUsedThisRound = [];
    private readonly HashSet<int> _regenerationUsedThisRound = [];
    private readonly HashSet<int> _canceledThisRound = [];
    public bool IsPartyAtkHalved(int memberIndex) => _partyAtkHalved.ContainsKey(memberIndex);
    public bool IsPartyFragile(int memberIndex) => _partyFragile.ContainsKey(memberIndex);
    public bool IsPartyMagHalved(int memberIndex) => _partyMagHalved.ContainsKey(memberIndex);
    public bool IsPartyFeebleMind(int memberIndex) => _partyFeebleMind.ContainsKey(memberIndex);
    public bool IsPartyEvaHalved(int memberIndex) => _partyEvaHalved.ContainsKey(memberIndex);
    public bool IsPartySlowed(int memberIndex) => _partySlowed.ContainsKey(memberIndex);
    public bool IsPartyAimUp(int memberIndex) => _partyAimUpTurns.ContainsKey(memberIndex);
    public int GetPartyAimUpTurns(int memberIndex) => _partyAimUpTurns.GetValueOrDefault(memberIndex);
    public bool IsPartyAimHalved(int memberIndex) => _partyAimHalved.ContainsKey(memberIndex);
    public bool IsPartyCursed(int memberIndex) => _partyCursed.ContainsKey(memberIndex);
    public bool IsPartyExploderArmed(int memberIndex) => _partyExploderArmed.Contains(memberIndex);
    public bool IsPartyWeakenedTo(int memberIndex, Wild3Element element) =>
        element != Wild3Element.None && _partyWeakenedElements.TryGetValue(memberIndex, out HashSet<Wild3Element>? set) && set.Contains(element);
    /// <summary>True when the most recent turn triggered a retail <c>#68 Exploder</c> detonation (<c>SCUS_972.03 0x00157250/0x001E26A0</c>).</summary>
    public bool LastExploderDetonated { get; private set; }
    /// <summary>Per-ally splash damage dealt by the most recent <c>#68 Exploder</c> detonation (<c>actor.Hp / livingSameSideCount</c>).</summary>
    public int LastExploderBlastDamage { get; private set; }
    private readonly HashSet<int> _luckyShotKills = [];
    /// <summary>Elemental affinity loaded into the Sandcraft Main Cannon via Action #101 (<c>Prepare elemental ammo.</c>).</summary>
    public Wild3Element SandcraftLoadedElement { get; private set; }
    /// <summary>Retail Sandcraft positioning bonus (<c>SCUS_972.03 0x005BE6A2</c>, cleared at EOR <c>0x001FA3BC</c>): 0=front, 1=flanking (+50%), 2=behind (+100%).</summary>
    public int SandcraftPositionState { get; private set; }
    /// <summary>Retail Sandcraft harpoon anchor state (<c>SCUS_972.03 0x005BE6A4</c>): 0=none, 1=anchored (#97, halves enemy RFX at 0x1F9894), 2=reeled in (#98/#99, +100% Sandcraft damage at 0x216814).</summary>
    public int SandcraftHarpoonState { get; private set; }

    /// <summary>
    /// Retail Sandcraft Harpoon Critical deep-hook flag (<c>SCUS_972.03 0x005BE6AA</c>, set at <c>0x002150A4</c>):
    /// absorbs one enemy break-free attempt (<c>0x001F9EA0..0x001F9F0C</c>) without releasing the harpoon anchor.
    /// </summary>
    public bool SandcraftHarpoonCriticalLock { get; private set; }

    /// <summary>
    /// Resolves an enemy attempt to snap an active Sandcraft Harpoon anchor (<c>SCUS_972.03 0x001F9EA0..0x001F9F0C</c>):
    /// if <see cref="SandcraftHarpoonCriticalLock"/> (<c>0x5BE6AA</c>) is set, consumes the lock and keeps the harpoon anchored;
    /// otherwise releases <see cref="SandcraftHarpoonState"/> back to <c>0</c>.
    /// </summary>
    public bool TryEnemyBreakSandcraftHarpoon()
    {
        if (SandcraftHarpoonState is not (1 or 2)) return false;
        if (SandcraftHarpoonCriticalLock)
        {
            SandcraftHarpoonCriticalLock = false;
            return false;
        }
        SandcraftHarpoonState = 0;
        SandcraftHarpoonCriticalLock = false;
        return true;
    }
    private readonly Dictionary<int, ushort> _elementalKillBits = [];

    /// <summary>
    /// Retail elemental killing-blow Gem item ID (<c>SCUS_972.03</c> <c>0x1FFA00..0x1FFD80</c>): maps the 8 element
    /// bits of <see cref="Wild3ActionRecord.ElementBits"/> to items <c>98..105</c> (<c>0x62..0x69</c>), or -1 if none.
    /// </summary>
    public static int ElementalGemItemId(ushort elementBits)
    {
        if ((elementBits & 0x01) != 0) return 100; // Fire Gem (0x64)
        if ((elementBits & 0x02) != 0) return 103; // Ice Gem (0x67)
        if ((elementBits & 0x04) != 0) return 98;  // Earth Gem (0x62)
        if ((elementBits & 0x08) != 0) return 101; // Wind Gem (0x65)
        if ((elementBits & 0x10) != 0) return 99;  // Water Gem (0x63)
        if ((elementBits & 0x20) != 0) return 102; // Thunder Gem (0x66)
        if ((elementBits & 0x40) != 0) return 104; // Light Gem (0x68)
        if ((elementBits & 0x80) != 0) return 105; // Dark Gem (0x69)
        return -1;
    }

    private static ushort ElementBitsOf(Wild3Element element) => element switch
    {
        Wild3Element.Fire => 0x01,
        Wild3Element.Ice => 0x02,
        Wild3Element.Earth => 0x04,
        Wild3Element.Wind => 0x08,
        Wild3Element.Water => 0x10,
        Wild3Element.Thunder => 0x20,
        Wild3Element.Light => 0x40,
        Wild3Element.Dark => 0x80,
        _ => 0,
    };
    private readonly List<int> _droppedItems = [];
    private readonly List<int> _stolenItems = [];

    /// <summary>The most items one victory leaves: the executable counts its spoils at 0x5BECEE and stops at 24.</summary>
    public const int SpoilsLimit = 24;
    private readonly List<string> _leveledUpMembers = [];
    private readonly List<string> _mtcLeveledUpMembers = [];
    private readonly List<Wild3Enemy> _enemies;
    private readonly List<string> _log = [];
    private readonly int[] _coveredBy = [-1, -1, -1, -1];
    private readonly Random _random;
    private readonly Random _buffDurationRandom;

    public int FormationId { get; }
    public Wild3World World { get; }
    public IReadOnlyList<Wild3Enemy> Enemies => _enemies;
    public IReadOnlyList<string> Log => _log;
    public bool IsHorsebackBattle { get; }
    // SCUS_972.03 0x0020B430 & 0x0020B524..0x0020B78C: Horseback (0x58E340 & 0x8000) blocks Confusion, Sleep, Paralysis, Glass, and Bronze.
    private const Wild3Status HorsebackBlockedStatuses = Wild3Status.Confusion | Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass | Wild3Status.Bronze;
    public bool IsSandcraftBattle { get; }

    /// <summary>Whether the formation sets retail <c>BattleModeFlags |= 0x1</c> (<c>SCUS_972.03 0x0016561C</c>), suppressing post-battle treasure chest spawns (<c>0x00233624</c>).</summary>
    public bool IsLinearCorridorBattle { get; }

    /// <summary>Effective battle transport resolved from <see cref="Wild3Executable.FormationCombatMode"/> and <see cref="Wild3World.ActiveTransport"/>.</summary>
    public Wild3Transport EffectiveBattleTransport =>
        IsSandcraftBattle ? Wild3Transport.Sandcraft
        : IsLombardiaBattle ? Wild3Transport.Lombardia
        : IsHorsebackBattle ? Wild3Transport.Horse
        : Wild3Transport.Foot;

    /// <summary>Retail Sandcraft ATT/SHT bonus (<c>SCUS_972.03 0x0018DB30</c> / <c>0x00206D40</c>) for Drifter slot <paramref name="memberIndex"/>.</summary>
    private int SandcraftAttackBonus(int memberIndex)
    {
        if (!IsSandcraftBattle) return 0;
        int legacy = World.SandcraftCannonLevel * 12;
        return World.HasRetailSandcraftParts ? World.ComputeSandcraftBattleBonus(memberIndex).Sht + legacy : legacy;
    }

    /// <summary>
    /// Retail effective party combat DEF (<c>SCUS_972.03 0x0018DC50 / 0x00207560</c> Lombardia,
    /// <c>0x00206CC4..0x00206EF4</c> Sandcraft Slot 5 hull Frame DEF, and Foot/Horseback Drifter DEF).
    /// </summary>
    private int EffectivePartyDefense(int memberIndex, Wild3PartyMember target)
    {
        if (IsLombardiaBattle)
            return Wild3World.ResolveRetailLombardiaCombatStats(World.EffectiveMigrantLevel).Dfp;
        if (IsSandcraftBattle && World.HasRetailSandcraftParts)
            return World.SandcraftFrameDef + World.SandcraftHullLevel * 10;
        return target.Defense
            + Wild3World.ResolveGear(target.EquippedGearId).BonusDefense
            + MediumBonus(target).Dfp
            + (IsSandcraftBattle ? World.SandcraftHullLevel * 10 : 0);
    }

    /// <summary>
    /// Retail effective party combat MGR (<c>SCUS_972.03 0x0018DC50 / 0x00207560</c> Lombardia,
    /// <c>0x00206D04..0x00206EF4</c> Sandcraft Slot 5 hull Frame MGR, and Foot/Horseback Drifter MGR).
    /// </summary>
    private int EffectivePartyMagicDefense(int memberIndex, Wild3PartyMember target)
    {
        if (IsLombardiaBattle)
            return Wild3World.ResolveRetailLombardiaCombatStats(World.EffectiveMigrantLevel).Mgr;
        if (IsSandcraftBattle && World.HasRetailSandcraftParts)
            return World.SandcraftFrameMgr + World.SandcraftHullLevel * 10;
        return target.SpellDefense
            + Wild3World.ResolveGear(target.EquippedGearId).BonusDefense
            + MediumBonus(target).Mgr
            + (IsSandcraftBattle ? World.SandcraftHullLevel * 10 : 0);
    }
    public bool IsLombardiaBattle { get; }
    /// <summary>True for Sandcraft (<c>0x58E340 &amp; 0x08</c>) or Lombardia (<c>0x58E340 &amp; 0x10</c>) shared-hull battles.</summary>
    public bool IsVehicleBattle => IsSandcraftBattle || IsLombardiaBattle;
    /// <summary>Shared battle hull HP for Slot 5 Sandcraft/Lombardia (<c>SCUS_972.03 0x0059E370</c>); 0 on Foot/Horseback.</summary>
    public int VehicleHp { get; private set; }
    /// <summary>Shared battle max hull HP for Slot 5 Sandcraft/Lombardia (<c>0x00664CB0</c>/<c>0x00664D60</c>); 0 on Foot/Horseback.</summary>
    public int VehicleMaxHp { get; private set; }
    /// <summary>Shared battle FP pool for Slot 5 Sandcraft/Lombardia (<c>SCUS_972.03 0x0059E374</c>, <c>-7308(0x5A0000)</c>); 0 on Foot/Horseback.</summary>
    public int VehicleFp { get; private set; }
    private readonly int _initialVehicleHp;

    private void SyncVehicleFp(int newFp)
    {
        if (!IsVehicleBattle) return;
        int clamped = Math.Clamp(newFp, 0, 100);
        VehicleFp = clamped;
        for (int i = 0; i < World.Party.Count; i++)
            World.Party[i].Fp = clamped;
    }

    private void SyncVehicleHpToWorld()
    {
        if (IsSandcraftBattle) World.SetSandcraftHp(VehicleHp);
        else if (IsLombardiaBattle) World.SetLombardiaHp(VehicleHp);
    }

    private void ApplyVehicleBattleHitDamage(int memberIndex, Wild3PartyMember target, int damage)
    {
        int dealt = Math.Max(0, damage);
        VehicleHp = Math.Max(0, VehicleHp - dealt);
        TotalDamageTaken += dealt;
        // SCUS_972.03 0x00217FB0..0x002180C8 (Lombardia: clamp(dmg*10/maxHp, 1, 9) for dmg>=0)
        // vs 0x00216980..0x00216A24 (Sandcraft: min(9, dmg*10/maxHp), 0 on 0 damage).
        int fpGain = DamageTakenFpGain(dealt, Math.Max(1, VehicleMaxHp));
        if (VehicleHp > 0 && fpGain > 0)
            GainForcePoints(target, fpGain);
    }

    /// <summary>
    /// Retail <c>#56 Status Guard</c> (<c>SCUS_972.03 0x0020B09C..0x0020B118</c> for ailments, <c>0x0020B7A4..0x0020B7D4</c> for Fallen):
    /// blocks statuses while Guarding (<c>+0x2798 != 0</c>: Manual Guard, SOS Guard, #25 Defender, or Full Guard).
    /// Non-Fallen ailments exempt the active System Chronos caster (<c>0x0020B0E4..0x0020B110</c>), while Fallen does not (<c>0x0020B7A4..0x0020B7D4</c>).
    /// </summary>
    private bool CanStatusGuardBlock(int memberIndex, Wild3PartyMember member, bool isFallen = false) =>
        SkillRank(member, Wild3PersonalSkill.StatusLock) > 0
        && (_guarding.Contains(memberIndex) || _fullGuarding.Contains(memberIndex))
        && (isFallen || !(SystemChronosActive && SystemChronosCasterIndex == memberIndex));

    // SCUS_972.03 0x0018DC50..0x0018DD78 & 0x00207530..0x002075E0: Lombardia replaces DEF/MGR/RFX from the 20-row
    // Migrant Level table at 0x002E8DA8 while keeping the acting Drifter's own ATT/MAG/AIM/EVA unchanged.
    public int Turn { get; private set; }
    public Wild3BattleOutcome Outcome { get; private set; } = Wild3BattleOutcome.Ongoing;
    /// <summary>True when a scripted story battle ended cleanly via retail <c>BattleModeFlags |= 0x40</c> (<c>SCUS_972.03 0x00244020..0x00245070</c>: <c>F#32/48/58/62/72/1100/1101/1102</c>).</summary>
    public bool ScriptedBattleEnded { get; private set; }
    /// <summary>Most recent mid-battle story event phase written to <c>V[108]</c> (<c>0x66B420</c>) alongside <c>Flag[2045]</c> by <c>SCUS_972.03 0x00244020..0x00245070</c>.</summary>
    public int LastStoryBattleEventPhase { get; private set; }
    private bool _storyEvent1Triggered;
    private bool _storyEvent2Triggered;

    /// <summary>True for boss battles where Escape is forbidden (auto-detected or explicitly set).</summary>
    public bool IsBossBattle { get; }

    /// <summary>Wild Arms 3 Battle Bonus Multiplier (1.0x..2.0x) applied to Victory EXP &amp; Gella.</summary>
    public float BonusMultiplier { get; private set; } = 1.0f;
    private readonly List<string> _bonusTags = [];
    public IReadOnlyList<string> BonusTags => _bonusTags;
    private readonly List<string> _newBestiaryEntries = [];
    public IReadOnlyList<string> NewBestiaryEntries => _newBestiaryEntries;

    private readonly Dictionary<int, int> _protected = new();
    private readonly Dictionary<int, int> _shielded = new();

    /// <summary>True when any party member has retail <c>#27 Protect</c> Arcana (<c>SCUS_972.03 +0x26F3</c>, <c>0x00212458</c>) or Lombardia <c>#113</c> (<c>0x5BE70C</c>) active.</summary>
    public bool PartyProtected => _protected.Count > 0 || (IsLombardiaBattle && LombardiaBarrierTurns > 0);

    /// <summary>True when any party member has retail <c>#26 Shield</c> Arcana (<c>SCUS_972.03 +0x26F1</c>, <c>0x0021242C</c>) or Lombardia <c>#113</c> (<c>0x5BE70C</c>) active.</summary>
    public bool PartyShielded => _shielded.Count > 0 || (IsLombardiaBattle && LombardiaBarrierTurns > 0);

    /// <summary>True when <paramref name="memberIndex"/> has Protect Arcana (<c>+0x26F3</c>) or Lombardia <c>#113</c> (<c>0x5BE70C</c>) active.</summary>
    public bool IsMemberProtected(int memberIndex) => _protected.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaBarrierTurns > 0);

    /// <summary>True when <paramref name="memberIndex"/> has Shield Arcana (<c>+0x26F1</c>) or Lombardia <c>#113</c> (<c>0x5BE70C</c>) active.</summary>
    public bool IsMemberShielded(int memberIndex) => _shielded.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaBarrierTurns > 0);

    /// <summary>
    /// Retail Arcana casting gate (<c>SCUS_972.03 0x0024BBA0..0x0024BC0C</c>): blocks casting when the Drifter is
    /// afflicted with Amnesia (<c>+0x2714</c>), Heartbroken, or under enemy/field Arcana seal (Reset allowed in AntiArcanaZone).
    /// </summary>
    /// <summary>
    /// Retail action incapacitation check (<c>SCUS_972.03</c>): a Drifter afflicted with Sleep (<c>+0x2713</c>),
    /// non-immune Paralysis (<c>+0x2716</c>), Glass (<c>+0x2717</c>), or Full Bronze stage 5 (<c>+0x2719 == 5</c>) cannot act.
    /// </summary>
    private bool IsPartyIncapacitatedToAct(int memberIndex, Wild3PartyMember actor)
    {
        // SCUS_972.03 0x0025B204 & 0x0025D1B0: Lombardia Overheat (0x5BE710 > 0) skips command menu & zeroes all crew command slots.
        if (IsLombardiaBattle && LombardiaOverheatTurns > 0) return true;
        Wild3Status imm = Wild3World.ResolveGear(actor.EquippedGearId).Immunity;
        if (actor.Status.HasFlag(Wild3Status.Paralysis) && !imm.HasFlag(Wild3Status.Paralysis)) return true;
        if ((actor.Status & (Wild3Status.Sleep | Wild3Status.Glass)) != Wild3Status.None) return true;
        return IsPartyFullyBronzed(memberIndex);
    }

    /// <summary>
    /// Retail reflex-skill incapacitation check (<c>SCUS_972.03 0x0014CE30..0x0014CF90</c> #25 Defender,
    /// <c>0x002048B4..0x002049C8</c> #24 ATT Blocker, <c>0x0021431C..0x00214474</c> #23 Counterattack):
    /// blocked by Sleep, Confusion, Paralysis, Glass, Full Bronze (stage 5), and Sandcraft/Lombardia battles.
    /// </summary>
    private bool IsPartyIncapacitatedForReflexSkill(int memberIndex, Wild3PartyMember m) =>
        IsSandcraftBattle
        || IsLombardiaBattle
        || (m.Status & (Wild3Status.Sleep | Wild3Status.Confusion | Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
        || IsPartyFullyBronzed(memberIndex);

    private bool _bypassArcanaSealForMystic;
    private bool CanCastPartyArcana(Wild3PartyMember actor, bool isResetArcana = false)
    {
        int idx = World.Party.IndexOf(actor);
        if (idx >= 0 && IsPartyIncapacitatedToAct(idx, actor)) return false;
        // SCUS_972.03 0x0024BC00..0x0024BC0C / 0x0022275C: only Misery (+0x2714) seals Arcana/Force; Amnesia (+0x2710) only zeroes EXP.
        if (IsHeartbroken(actor)) return false;
        if (_bypassArcanaSealForMystic) return true;
        if (IsArcanaSealedByEnemy) return false;
        if (!isResetArcana && ActiveFieldZone == Wild3BattleFieldZone.AntiArcanaZone) return false;
        return true;
    }

    /// <summary>Sandcraft Main Cannon magazine capacity (<c>SCUS_972.03 0x002D7978 #100/#102/#103</c>).</summary>
    public int SandcraftMaxAmmo { get; }
    /// <summary>Current remaining Sandcraft Main Cannon shells loaded in the magazine.</summary>
    public int SandcraftAmmo { get; private set; }
    /// <summary>Maximum Lombardia missile capacity for the current battle (<c>SCUS_972.03 0x0059E38C</c>).</summary>
    public int LombardiaMaxAmmo { get; }
    /// <summary>Remaining Lombardia missiles (<c>SCUS_972.03 0x0059E38E</c>: decremented by #114 Missile Might at <c>0x002171AC</c>, refilled by #119 Reload at <c>0x00217634</c>).</summary>
    public int LombardiaAmmo { get; private set; }
    /// <summary>
    /// Retail Sandcraft crew Guard stack count (<c>SCUS_972.03 0x005BE696</c>, <c>0x002157A8..0x002157F8</c>):
    /// incremented (<c>0..4</c>) by each crew member guarding in a Sandcraft battle and reset at end of round (<c>0x001FA3C4</c>).
    /// </summary>
    public int SandcraftGuardCount { get; private set; }

    /// <summary>
    /// Retail Lombardia crew Guard counter (<c>SCUS_972.03 0x005BE6FE</c>, <c>0x00217B84..0x00217BBC</c>):
    /// incremented by Lombardia guarding actions and reset at end of round (reduces incoming damage by <c>count / 5</c>).
    /// </summary>
    public int LombardiaGuardCount { get; private set; }

    /// <summary>Arcana kind randomly invoked by the most recent <see cref="PartyRandomizerArcana"/> (<c>#51 Randomizer</c>), or <c>null</c>.</summary>
    public Wild3ArcanaKind? LastRandomizerArcanaKind { get; private set; }
    /// <summary>Summary line emitted by the most recent <see cref="PartyRandomizerArcana"/>.</summary>
    public string LastRandomizerArcanaSummary { get; private set; } = "";
    /// <summary>True when the most recent <see cref="PartyResetArcana"/> (<c>#56 Reset</c>) restarted the battle from Round 1.</summary>
    public bool LastBattleResetTriggered { get; private set; }
    /// <summary>Number of end-of-turn <c>#54 Replay</c> (<c>buff=0x1000</c>) command echoes executed in the most recent round.</summary>
    public int LastReplayEchoCount { get; private set; }
    /// <summary>Status flags most recently mirrored onto a <c>#62 Synchronizer</c>-bound enemy (<c>SCUS_972.03 0x0020E308</c>).</summary>
    public Wild3Status LastSynchronizedMirroredStatus { get; private set; }

    /// <summary>
    /// Retail live battle MaxHP (<c>SCUS_972.03 0x0018DD90..0x0018DEEC</c>, <c>*(combatant + 0x2870)</c>):
    /// applies equipped Medium HP% (<c>0x004DD5C0</c> byte 7), iterative <c>-20%</c> <see cref="Wild3PartyMember.KoCount"/> penalties,
    /// and <c>#146 Corpse Ring</c> 1-HP clamp.
    /// </summary>
    private int EffectiveBattleMaxHp(Wild3PartyMember member) =>
        Wild3World.RetailEffectiveMaxHp(
            member,
            MediumStatBonuses.Count >= 12 ? MediumStatBonuses : null,
            World.RetailAwakenedMediumMask,
            hasCorpseRing: World.GetItemCount(Wild3ItemIds.CorpseRing) > 0,
            mediumPowerUnlocked: World.IsMediumPowerUnlocked);

    /// <summary>
    /// Retail battle SOS threshold (<c>SCUS_972.03 0x0021908C..0x002190C8</c>):
    /// <c>Hp &lt; (EffectiveBattleMaxHp * 20) / 100</c> (strictly below 20% of live effective MaxHP).
    /// </summary>
    private bool IsInBattleSos(Wild3PartyMember member)
    {
        int effMax = EffectiveBattleMaxHp(member);
        return member.Hp > 0 && effMax > 0 && member.Hp < (effMax * 20) / 100;
    }

    /// <summary>
    /// Resolves <paramref name="member"/>'s live effective Personal Skill rank (learned + equipped Medium Gears +
    /// <c>#59 Gun Hero</c> retail <c>0x004DDBF0</c> <c>MaxRank</c> boost via <c>SCUS_972.03 0x0018ED98</c>).
    /// </summary>
    /// <summary>
    /// Retail battle-context Personal Skill rank (<c>SCUS_972.03 0x0018ED30..0x0018ED80</c>):
    /// returns <c>0</c> during Sandcraft (<c>0x58E340 &amp; 0x10</c>) and Lombardia (<c>0x58E340 &amp; 0x08</c>)
    /// vehicle battles; Foot and Horseback battles retain full learned + Medium Gear + Gun Hero ranks.
    /// </summary>
    public int GetEffectiveBattleSkillRank(Wild3PartyMember member, Wild3PersonalSkill skill) =>
        IsSandcraftBattle || IsLombardiaBattle ? 0 : World.GetEffectivePersonalSkillRank(member, skill);

    /// <summary>True when <paramref name="member"/> has retail PS #26 (<c>0x1A</c>) Finest Arts equipped (<c>SCUS_972.03 0x0015AA38 / 0x002127D8</c>).</summary>
    public bool HasFinestArtsSkill(Wild3PartyMember member) => SkillRank(member, Wild3PersonalSkill.FinestArts) > 0;

    private int SkillRank(Wild3PartyMember member, Wild3PersonalSkill skill) =>
        GetEffectiveBattleSkillRank(member, skill);

    // SCUS_972.03 0x00207520..0x00207818: Lombardia enemy stat recalc omits all debuffs (0x2700..0x2707) and
    // computes (stat * 3) / 2 for ATT+/MAG+/MGR+/AIM+/EVA+/RFX+ (0x26F0..0x26F6) without storing back to memory;
    // only Shield (0x26F1, *75/100 on Kind==0 at 0x00217C38) affects Lombardia enemies.
    private int EffectiveEnemyAttack(Wild3Enemy e) => IsLombardiaBattle ? e.Attack : e.EffectiveAttack;
    private int EffectiveEnemyDefense(Wild3Enemy e) => IsLombardiaBattle ? e.Defense : e.EffectiveDefense;
    private int EffectiveEnemyMagic(Wild3Enemy e) => IsLombardiaBattle ? e.Magic : e.EffectiveMagic;
    private int EffectiveEnemyMagicDefense(Wild3Enemy e) => IsLombardiaBattle ? e.MagicDefense : e.EffectiveMagicDefense;
    private int EffectiveEnemyAim(Wild3Enemy e) => IsLombardiaBattle ? e.Aim : e.EffectiveAim;
    private int EffectiveEnemyEva(Wild3Enemy e) => IsLombardiaBattle ? (e.Airborne ? 999 : e.Eva) : e.EffectiveEva;
    private int EffectiveEnemyReflex(Wild3Enemy e) => IsLombardiaBattle ? e.Reflex : e.EffectiveReflex;

    private int EffectiveElementWardRank(Wild3PartyMember target, Wild3Element element) => element switch
    {
        Wild3Element.Fire => Math.Max(0, SkillRank(target, Wild3PersonalSkill.FireWard)),
        Wild3Element.Ice => Math.Max(0, SkillRank(target, Wild3PersonalSkill.IceWard)),
        Wild3Element.Wind => Math.Max(0, SkillRank(target, Wild3PersonalSkill.WindWard)),
        Wild3Element.Earth => Math.Max(0, SkillRank(target, Wild3PersonalSkill.EarthWard)),
        Wild3Element.Thunder => Math.Max(0, SkillRank(target, Wild3PersonalSkill.ThunderWard)),
        Wild3Element.Water => Math.Max(0, SkillRank(target, Wild3PersonalSkill.WaterWard)),
        Wild3Element.Light => Math.Max(0, SkillRank(target, Wild3PersonalSkill.LightWard)),
        Wild3Element.Dark => Math.Max(0, SkillRank(target, Wild3PersonalSkill.DarkWard)),
        _ => 0,
    };

    private int EffectiveStatusSusceptibility(Wild3PartyMember target, Wild3Status status)
    {
        int specificRank = status switch
        {
            Wild3Status.Disease => Math.Max(0, SkillRank(target, Wild3PersonalSkill.DiseaseWard)),
            Wild3Status.Poison => Math.Max(0, SkillRank(target, Wild3PersonalSkill.PoisonWard)),
            Wild3Status.Fallen => Math.Max(0, SkillRank(target, Wild3PersonalSkill.FallenWard)),
            Wild3Status.Bronze => Math.Max(0, SkillRank(target, Wild3PersonalSkill.BronzeWard)),
            Wild3Status.Misery => Math.Max(0, SkillRank(target, Wild3PersonalSkill.MiseryWard)),
            Wild3Status.Amnesia => Math.Max(0, SkillRank(target, Wild3PersonalSkill.AmnesiaWard)),
            Wild3Status.Confusion => Math.Max(0, SkillRank(target, Wild3PersonalSkill.ConfusionWard)),
            Wild3Status.Paralysis => Math.Max(0, SkillRank(target, Wild3PersonalSkill.ParalysisWard)),
            Wild3Status.Glass => Math.Max(0, SkillRank(target, Wild3PersonalSkill.GlassWard)),
            Wild3Status.Sleep => Math.Max(0, SkillRank(target, Wild3PersonalSkill.SleepWard)),
            _ => 0,
        };
        // SCUS_972.03 0x002065B8..0x002067E0: #10 Inoculation protects the 4 lingering statuses (Poison/Disease/Misery/Amnesia);
        // #11 Focus protects the 6 battle-only statuses (Sleep/Paralysis/Confusion/Glass/Bronze/Fallen).
        bool inoculation = status is Wild3Status.Poison or Wild3Status.Disease or Wild3Status.Misery or Wild3Status.Amnesia;
        int groupRank = inoculation ? Math.Max(0, SkillRank(target, Wild3PersonalSkill.Inoculation)) : Math.Max(0, SkillRank(target, Wild3PersonalSkill.Focus));
        int totalRank = specificRank + groupRank + Math.Max(0, SkillRank(target, Wild3PersonalSkill.TotalWard));
        return Math.Max(0, 100 - 25 * totalRank);
    }

    private int EffectivePartyFallenChance(int attackerFp, Wild3PartyMember target)
    {
        if (EffectiveStatusSusceptibility(target, Wild3Status.Fallen) <= 0) return 0;
        int specificSum = Math.Max(0, SkillRank(target, Wild3PersonalSkill.FireWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.IceWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.WindWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.EarthWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.ThunderWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.WaterWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.LightWard))
            + Math.Max(0, SkillRank(target, Wild3PersonalSkill.DarkWard));
        int chance = Math.Clamp(attackerFp, 0, 100) - 32 * Math.Max(0, SkillRank(target, Wild3PersonalSkill.ElementalWard)) - 4 * specificSum;
        return Math.Max(0, chance);
    }

    /// <summary>Retail Battle Core SFX base ID for physical melee hit impacts (<c>SCUS_972.03 0x00148F98..0x00149018</c>: <c>0x4000..0x4002</c> via <c>rand() % 3</c>).</summary>
    public const int RetailMeleeHitBaseSfxId = 0x4000;

    /// <summary>Retail Battle Core SFX ID played when Sandcraft launches Harpoon (<c>ActionId == 97</c>, <c>SCUS_972.03 0x001FCF64..0x001FCF98</c>: <c>0x4000</c>).</summary>
    public const int RetailSandcraftHarpoonSfxId = 0x4000;
    /// <summary>Retail Lombardia aerial &amp; Sandcraft crew weapon fire SFX (<c>SCUS_972.03 0x0025D5FC / 0x0025D9C4</c>: <c>0x4010</c>).</summary>
    public const int RetailVehicleWeaponFireSfxId = 0x4010;

    /// <summary>Resolves the retail physical melee hit impact SFX ID (<c>SCUS_972.03 0x00148F98..0x00149018</c>: <c>0x4000</c>, <c>0x4001</c>, or <c>0x4002</c>).</summary>
    public static int ResolveMeleeHitSfxId(int variant) => RetailMeleeHitBaseSfxId + (Math.Abs(variant) % 3);

    /// <summary>Retail Battle Core SFX ID played on Force Ability activation (<c>SCUS_972.03 0x00194438..0x00194668</c>, <c>Task 5 0x0023CEF4</c>: <c>0x4007</c>).</summary>
    public const int RetailForceActivateSfxId = 0x4007;

    /// <summary>Retail Battle Core SFX ID played on Defend/Guard (<c>ActionId == 3</c>, skipped in Sandcraft, <c>SCUS_972.03 0x00250E24..0x00250E54</c>: <c>0x400C</c>).</summary>
    public const int RetailDefendGuardSfxId = 0x400C;

    /// <summary>Retail Battle Core SFX ID played on Arcana / Guardian Summon cast aura (<c>Kind 1/3</c>, <c>SCUS_972.03 0x00194688..0x001946A8</c>, <c>Task 1 0x001A132C</c>: <c>0x400D</c>).</summary>
    public const int RetailArcanaCastSfxId = 0x400D;

    /// <summary>Retail Battle Core SFX ID played on Battle Item use (<c>Kind == 4</c>, skipped in Sandcraft, <c>SCUS_972.03 0x001946C8..0x001946D8</c>, <c>0x00250E48..0x00250E60</c>: <c>0x400E</c>).</summary>
    public const int RetailBattleItemUseSfxId = 0x400E;

    /// <summary>Retail Battle Core SFX ID played on non-boss enemy dissolve in Vehicle battles (<c>SCUS_972.03 0x0015BDB8..0x0015BDCC</c>: <c>0x4018</c>).</summary>
    public const int RetailEnemyDeathVehicleSfxId = 0x4018;

    /// <summary>Retail Battle Core SFX ID played on non-boss enemy dissolve in Foot battles (<c>SCUS_972.03 0x0015BDC0..0x0015BDDC</c>: <c>0x4027</c>).</summary>
    public const int RetailEnemyDeathFootSfxId = 0x4027;

    /// <summary>Resolves the retail non-boss enemy death dissolve SFX ID (<c>SCUS_972.03 0x0015BDAC..0x0015BDEC</c>, called at <c>0x001FF338</c>): <c>0x4018</c> (Vehicle) or <c>0x4027</c> (Foot).</summary>
    public static int ResolveEnemyDeathSfxId(bool isVehicleBattle) =>
        isVehicleBattle ? RetailEnemyDeathVehicleSfxId : RetailEnemyDeathFootSfxId;

    /// <summary>Retail Battle Core SFX ID played when entering a Horseback Battle (<c>BattleModeFlags &amp; 0x8000</c>, <c>SCUS_972.03 0x001658A4..0x001658BC</c>: <c>0x4024</c>).</summary>
    public const int RetailHorsebackBattleStartSfxId = 0x4024;

    /// <summary>Retail Battle Core SFX ID played when an enemy physical attack (<c>Kind == 0</c>) knocks out a Drifter in a Horseback Battle (<c>SCUS_972.03 0x001FEA68..0x001FEAF8</c>: <c>0x4025</c>).</summary>
    public const int RetailHorsebackDrifterKoSfxId = 0x4025;

    /// <summary>Retail Battle Core SFX ID played when a post-battle treasure chest drops/spawns (<c>SCUS_972.03 0x0023290C -> 0x0026ECE0 -> 0x0026ED64</c>: <c>0x4002</c>).</summary>
    public const int RetailBattleChestSpawnSfxId = 0x4002;

    /// <summary>Retail Battle Core SFX ID played on Battle Chest traps <c>0..10</c> (<c>SCUS_972.03 0x0026F0C4</c>: <c>0x401B</c>).</summary>
    public const int RetailBattleChestTrapSfxId = 0x401B;

    /// <summary>Retail Battle Core SFX ID played on Battle Chest trap <c>11</c> Exploded (<c>SCUS_972.03 0x0026F0B4..0x0026F6EC</c>: <c>0x401C</c>).</summary>
    public const int RetailBattleChestExplodeSfxId = 0x401C;

    /// <summary>Retail Battle Core SFX ID played on end-of-round Poison / Contaminated Crust damage ticks (<c>SCUS_972.03 0x002055B8..0x00205B38</c>: <c>0x401E</c>).</summary>
    public const int RetailPoisonTickSfxId = 0x401E;

    /// <summary>Retail SFX ID played on each Bronze countdown tick (<c>SCUS_972.03 0x00205A9C</c>: <c>16415 = 0x401F</c>).</summary>
    public const int RetailBronzeCountdownTickSfxId = 0x401F;

    /// <summary>Retail Battle Core SFX ID played on Inertia Cancel (<c>SCUS_972.03 0x00156BB4 -> 0x00194CAC -> 0x00251F84</c>: <c>0x4020</c>).</summary>
    public const int RetailInertiaCancelSfxId = 0x4020;

    /// <summary>Retail Battle Core SFX ID played on <c>#68 Exploder</c> detonation (<c>SCUS_972.03 0x00157308 -> 0x00193E90 -> 0x001E2ACC -> 0x0023C184</c>: <c>0x4021</c>).</summary>
    public const int RetailExploderDetonateSfxId = 0x4021;

    /// <summary>Retail Battle Core SFX ID played on Reflect bounce (<c>SCUS_972.03 0x0014DD18 -> 0x00193F10 -> 0x001E22FC -> 0x0024B670</c>: <c>0x4022</c>).</summary>
    public const int RetailReflectSfxId = 0x4022;

    /// <summary>Retail Battle Core SFX ID played when Distortion Barrier absorbs damage (<c>SCUS_972.03 0x00213EF4..0x00213F8C -> 0x0023FCAC</c>: <c>0x4023</c>).</summary>
    public const int RetailDistortionBarrierAbsorbSfxId = 0x4023;

    /// <summary>Retail Battle Core SFX IDs for the action/stat-change banner (<c>SCUS_972.03 0x0023DA10..0x0023DC54</c>).</summary>
    public const int RetailBattleBannerVehicleStatUpSfxId = 0x4015;
    public const int RetailBattleBannerVehicleStatDownSfxId = 0x4016;
    public const int RetailBattleBannerVehicleNormalSfxId = 0x4017;
    public const int RetailBattleBannerFootStatUpSfxId = 0x402A;
    public const int RetailBattleBannerFootStatDownSfxId = 0x402B;
    public const int RetailBattleBannerFootNormalSfxId = 0x402C;

    /// <summary>
    /// Resolves the retail Battle Core banner SFX ID (<c>SCUS_972.03 0x0023DA10..0x0023DC54</c>):
    /// scans banner text for <c>"increased"</c> (<c>*0x2DE75C</c>) or <c>"decreased"</c> (<c>*0x2DE760</c>),
    /// selecting <c>0x4015/0x4016/0x4017</c> in vehicle battles (<c>battleFlags &amp; 0x18</c>) and <c>0x402A/0x402B/0x402C</c> on foot.
    /// </summary>
    public static int ResolveBattleBannerSfxId(string? bannerText, bool isVehicleBattle)
    {
        if (!string.IsNullOrEmpty(bannerText))
        {
            if (bannerText.Contains("increased", StringComparison.OrdinalIgnoreCase))
                return isVehicleBattle ? RetailBattleBannerVehicleStatUpSfxId : RetailBattleBannerFootStatUpSfxId;
            if (bannerText.Contains("decreased", StringComparison.OrdinalIgnoreCase))
                return isVehicleBattle ? RetailBattleBannerVehicleStatDownSfxId : RetailBattleBannerFootStatDownSfxId;
        }
        return isVehicleBattle ? RetailBattleBannerVehicleNormalSfxId : RetailBattleBannerFootNormalSfxId;
    }

    /// <summary>
    /// Resolves the retail per-Drifter ARM gunshot SFX ID in <c>BattleCoreSshd</c> (<c>SCUS_972.03 0x00148DE0..0x00148F04</c>):
    /// Drifter 0 (Virginia) alternates <c>0x400F/0x4010</c>, Drifter 1 (Jet) cycles <c>0x4011/0x4012/0x4013</c>,
    /// Drifter 2 (Clive) fires <c>0x4014</c>, and Drifter 3 (Gallows) fires <c>0x4017</c>.
    /// </summary>
    public static int ResolveDrifterArmGunshotSfxId(int drifterIndex, int shotIndex)
    {
        int s = Math.Abs(shotIndex);
        return drifterIndex switch
        {
            0 => (s % 2 == 0) ? 0x400F : 0x4010,
            1 => (s % 3) switch { 0 => 0x4011, 1 => 0x4012, _ => 0x4013 },
            2 => 0x4014,
            3 => 0x4017,
            _ => 0x400F,
        };
    }

    private readonly Dictionary<int, int> _partyBronzeStage = [];
    private readonly Dictionary<(int Member, Wild3Status Status), int> _partyStatusTurns = [];

    /// <summary>True when end-of-round Poison or Contaminated Crust (not Burning Afro <c>0x271B</c>) dealt damage (<c>SCUS_972.03 0x002055B8..0x00205B38</c>).</summary>
    public bool LastPoisonTicked { get; private set; }

    /// <summary>True when <see cref="TickEndOfRoundStatusDurations"/> ticked at least one Bronze countdown stage (<c>1..4 -> +1</c>).</summary>
    public bool LastBronzeCountdownTicked { get; private set; }

    /// <summary>Resets per-round end-of-round SFX trigger flags (<see cref="LastPoisonTicked"/>, <see cref="LastBronzeCountdownTicked"/>).</summary>
    public void ResetEndOfRoundSfxFlags()
    {
        LastPoisonTicked = false;
        LastBronzeCountdownTicked = false;
    }

    /// <summary>
    /// Retail Luck-scaled temporary status duration in rounds (<c>SCUS_972.03 0x00206B90..0x00206C74</c>):
    /// returns 3..6 rounds for Sleep, Paralysis, and Confusion (higher Luck recovers sooner).
    /// </summary>
    public int RetailTemporaryStatusDuration(int luckTier)
    {
        int luck = Math.Clamp(luckTier, 0, 4);
        if (_random.Next(10) < luck) return 3;
        if (_random.Next(10) < luck + 2) return 4;
        if (_random.Next(10) < luck + 4) return 5;
        return 6;
    }

    /// <summary>Returns the retail 5-stage Bronze counter (<c>0..5</c>) for party member <paramref name="memberIndex"/>.</summary>
    public int GetPartyBronzeStage(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return 0;
        if (!World.Party[memberIndex].Status.HasFlag(Wild3Status.Bronze)) return 0;
        return _partyBronzeStage.TryGetValue(memberIndex, out int stage) ? Math.Clamp(stage, 1, 5) : 5;
    }

    /// <summary>True when party member <paramref name="memberIndex"/> has reached full Bronze petrification (<c>+10009 == 5</c>).</summary>
    public bool IsPartyFullyBronzed(int memberIndex) => GetPartyBronzeStage(memberIndex) >= 5;

    /// <summary>SCUS_972.03 0x0020F9C0..0x0020FA9C: Full Bronze (+0x2719==5 -> 0x0020C220) and Glass (+0x2716!=0 -> 0x0020C4E0) block all buffs, debuffs, and status inflictions.</summary>
    private bool IsPartyBlockedByGlassOrFullBronze(int memberIndex) =>
        memberIndex >= 0 && memberIndex < World.Party.Count && (IsPartyFullyBronzed(memberIndex) || World.Party[memberIndex].Status.HasFlag(Wild3Status.Glass));

    /// <summary>SCUS_972.03 0x0020F9C0..0x0020FA9C: Full Bronze and Glass block all enemy buffs, debuffs, and status inflictions.</summary>
    private static bool IsEnemyBlockedByGlassOrFullBronze(Wild3Enemy enemy) =>
        enemy.IsFullyBronzed || enemy.Status.HasFlag(Wild3Status.Glass);

    /// <summary>SCUS_972.03 0x0020C220 / 0x0020C4E0: Full Bronze permits curing ONLY Bronze; Glass permits curing ONLY Glass (other ailments remain until cleared).</summary>
    private Wild3Status FilterRetailStatusCureMaskForParty(int memberIndex, Wild3Status cureMask)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return Wild3Status.None;
        if (IsPartyFullyBronzed(memberIndex)) return cureMask & Wild3Status.Bronze;
        if (World.Party[memberIndex].Status.HasFlag(Wild3Status.Glass)) return cureMask & Wild3Status.Glass;
        return cureMask;
    }

    /// <summary>SCUS_972.03 0x0020C220 / 0x0020C4E0: Full Bronze permits curing ONLY Bronze; Glass permits curing ONLY Glass on enemies.</summary>
    private static Wild3Status FilterRetailStatusCureMaskForEnemy(Wild3Enemy enemy, Wild3Status cureMask)
    {
        if (enemy.IsFullyBronzed) return cureMask & Wild3Status.Bronze;
        if (enemy.Status.HasFlag(Wild3Status.Glass)) return cureMask & Wild3Status.Glass;
        return cureMask;
    }

    /// <summary>
    /// Retail party total physical ATT (<c>SCUS_972.03 0x002086A0..0x002086FC</c>):
    /// Bronze stage &gt;= 3 zeroes character base ATT (<c>0x26E6 = 0</c>) and resets total ATT (<c>0x26D8</c>)
    /// to bare <see cref="Wild3PartyMember.ArmPower"/> (<c>0x664890 + 0x17C</c>), stripping base ATT and Medium ATT%.
    /// </summary>
    private int EffectivePartyAttackWithMedium(int memberIndex, Wild3PartyMember actor)
    {
        int atk = GetPartyBronzeStage(memberIndex) >= 3 ? Math.Max(0, actor.ArmPower) : actor.Attack + MediumBonus(actor).Atp;
        if (_partyAtkHalved.ContainsKey(memberIndex)) atk /= 2;
        return atk;
    }

    /// <summary>
    /// Retail party unarmed/Finest Arts ATT (<c>SCUS_972.03 0x002124A8..0x00212504</c>, <c>0x002086BC</c>):
    /// <c>Action #2</c> (<c>#26 Finest Arts</c>) strips <see cref="Wild3PartyMember.ArmPower"/> (<c>0x26E6</c> character
    /// ATT + Medium ATT%), and Bronze stage &gt;= 3 zeroes it (<c>sh $zero, 9958</c>).
    /// </summary>
    private int EffectivePartyUnarmedAttackWithMedium(int memberIndex, Wild3PartyMember actor)
    {
        if (GetPartyBronzeStage(memberIndex) >= 3) return 0;
        int atk = Math.Max(0, actor.Attack - actor.ArmPower) + MediumBonus(actor).Atp;
        if (_partyAtkHalved.ContainsKey(memberIndex)) atk /= 2;
        return atk;
    }

    /// <summary>
    /// Retail physical immunity check (<c>SCUS_972.03 0x00204B64</c> + <c>0x0014972C..0x0014974C</c>):
    /// <c>+0xA8 &amp; 0x08</c> (<see cref="Wild3MonsterTraits.PhysicalImmune"/>) always nullifies physical attacks,
    /// whereas <c>+0xA8 &amp; 0x04</c> (<see cref="Wild3MonsterTraits.PhysicalGuard"/>) is bypassed while <see cref="SystemChronosActive"/>.
    /// </summary>
    private bool IsEnemyPhysicallyImmune(Wild3Enemy target) =>
        target.HasHardPhysicalImmunity || (target.HasPhysicalGuard && !SystemChronosActive);

    /// <summary>
    /// Retail <c>EVA &gt;= 999</c> auto-evade check (<c>SCUS_972.03 0x002041BC..0x00204210</c> + <c>0x00204418</c>):
    /// bypassed by <c>Sleep</c>, <c>Paralysis</c>, <c>Glass</c>, full <c>Bronze</c>, and <see cref="SystemChronosActive"/> (<c>0x58E340 &amp; 0x2000</c>).
    /// </summary>
    private bool CanEnemyEvadeAt999(Wild3Enemy target) =>
        !SystemChronosActive
        && EffectiveEnemyEva(target) >= 999
        && !target.Asleep
        && (target.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) == Wild3Status.None
        && !target.IsFullyBronzed;

    /// <summary>
    /// Retail <c>#36 SOS Invisible</c> single-target redirect (<c>SCUS_972.03 0x0014F110..0x0014F180</c>):
    /// redirects single-target enemy physical, magic, and action attacks away from an Invisible Drifter whenever a visible living ally exists.
    /// </summary>
    /// <summary>
    /// Party index of the lone Drifter isolated on-field during a retail <see cref="Wild3EncounterInitiative.Surrounded"/>
    /// battle (<c>SCUS_972.03 0x001F7030</c> + <c>0x0016DB40..0x0016DBC0</c>), or <c>-1</c> when the full party fights
    /// (including after Turn-4 reinforcements arrive at <c>0x001561F8..0x00156274</c> or after Gimel Coin Retry at <c>0x00232E08</c>).
    /// </summary>
    public int SurroundedVictimIndex { get; private set; }
    private readonly int _initialSurroundedVictimIndex;
    private readonly Wild3EncounterInitiative _initialInitiative;

    /// <summary>True once comrades have arrived as Turn-4 reinforcements in a Surrounded battle (<c>SCUS_972.03 0x001561F8..0x00156260</c>, <c>0x00195A34</c>).</summary>
    public bool SurroundedReinforcementsArrived { get; private set; }

    /// <summary>True when Turn-4 Surrounded comrades arrived on the most recent <see cref="ExecuteEndOfRoundMonsterMechanics"/> call.</summary>
    public bool LastSurroundedReinforcementsArrived { get; private set; }

    /// <summary>True when this battle is currently isolating a single Drifter under retail <see cref="Wild3EncounterInitiative.Surrounded"/> rules (<c>0x0016DB40</c>).</summary>
    public bool IsSurroundedSoloBattle => SurroundedVictimIndex >= 0;

    /// <summary>
    /// True when <paramref name="memberIndex"/> is currently on the active battle field
    /// (always true in normal battles; only <see cref="SurroundedVictimIndex"/> in <see cref="Wild3EncounterInitiative.Surrounded"/> battles).
    /// </summary>
    public bool IsPartyMemberOnField(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return false;
        if (!World.IsPartyMemberInActiveSlots(memberIndex)) return false;
        return SurroundedVictimIndex < 0 || memberIndex == SurroundedVictimIndex;
    }

    private int RedirectInvisibleSingleTarget(int memberIndex)
    {
        if (!_invisible.Contains(memberIndex)) return memberIndex;
        for (int vi = 0; vi < World.Party.Count; vi++)
            if (vi != memberIndex && IsPartyMemberOnField(vi) && World.Party[vi].Hp > 0 && !_invisible.Contains(vi)) return vi;
        return memberIndex;
    }

    /// <summary>
    /// Retail party effective MAG (<c>SCUS_972.03 0x00207EEC</c>): halves MAG when MAG Down (<c>+0x2702</c>) is active.
    /// </summary>
    private int EffectivePartyMagicWithMedium(int memberIndex, Wild3PartyMember actor, bool useSpellPower = true)
    {
        int mag = (useSpellPower ? actor.SpellPower : actor.Magic) + MediumBonus(actor).Mag;
        if (_partyMagHalved.ContainsKey(memberIndex)) mag /= 2;
        return mag;
    }

    /// <summary>
    /// Retail party effective AIM (<c>SCUS_972.03 0x00208088</c>, <c>0x00208734</c>):
    /// Bronze stage &gt;= 4 zeroes AIM; AIM Down (<c>+0x2706</c>, <c>DebuffBits &amp; 0x0100</c>) halves AIM.
    /// </summary>
    private int EffectivePartyAimWithMedium(int memberIndex, Wild3PartyMember actor)
    {
        if (GetPartyBronzeStage(memberIndex) >= 4) return 0;
        int aim = actor.Aim + MediumBonus(actor).Aim;
        if (_partyAimUpTurns.ContainsKey(memberIndex)) aim = (aim * 200) / 100;
        if (_partyAimHalved.ContainsKey(memberIndex)) aim /= 2;
        return aim;
    }

    /// <summary>
    /// Retail party unarmed AIM for <c>Action #2</c> (<c>Attack</c> melee strike, <c>SCUS_972.03 0x0018DA20..0x0018DA38</c>,
    /// <c>0x0020425C..0x002042C4</c>, <c>0x00208700..0x0020875C</c>): excludes <see cref="Wild3PartyMember.ArmAim"/>,
    /// zeroes at Bronze stage &gt;= 4, doubles under AIM Up (<c>0x00207D58</c>), and halves under AIM Down.
    /// </summary>
    private int EffectivePartyUnarmedAimWithMedium(int memberIndex, Wild3PartyMember actor)
    {
        if (GetPartyBronzeStage(memberIndex) >= 4) return 0;
        int aim = Math.Max(0, actor.Aim - actor.ArmAim) + MediumBonus(actor).Aim;
        if (_partyAimUpTurns.ContainsKey(memberIndex)) aim = (aim * 200) / 100;
        if (_partyAimHalved.ContainsKey(memberIndex)) aim /= 2;
        return aim;
    }

    /// <summary>
    /// Retail Glass physical shatter (<c>SCUS_972.03 0x002100C8..0x002101A8</c>): any non-evaded, non-blocked physical
    /// hit clears Defend (<c>0x2798 = 0</c>) and Glass (<c>0x2716 = 0</c>) and triggers immediate KO (<c>0x2718 = -1</c>).
    /// </summary>
    private int ApplyPartyGlassShatterKo(int memberIndex, Wild3PartyMember target)
    {
        int shatterDmg = Math.Max(0, target.Hp);
        target.Hp = 0;
        _log.Add($"{target.Name} shattered from Glass!");
        TotalDamageTaken += shatterDmg;
        ApplyPartyKoCleanup(memberIndex, target);
        return shatterDmg;
    }

    /// <summary>Returns the remaining Bronze countdown (<c>4..1</c>) for party member <paramref name="memberIndex"/>, or 0 if not counting down.</summary>
    public int PartyBronzeCountdown(int memberIndex)
    {
        int st = GetPartyBronzeStage(memberIndex);
        return st is >= 1 and < 5 ? 5 - st : 0;
    }

    /// <summary>Returns the remaining Bronze countdown (<c>4..1</c>) for enemy <paramref name="enemyIndex"/>, or 0 if not counting down.</summary>
    public int EnemyBronzeCountdown(int enemyIndex)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3Enemy e = Enemies[enemyIndex];
        return e.Status.HasFlag(Wild3Status.Bronze) && e.BronzeStage is >= 1 and < 5 ? 5 - e.BronzeStage : 0;
    }

    /// <summary>
    /// Retail turn &amp; command-cross actionability check (<c>SCUS_972.03 0x00154650..0x00154754</c>, <c>0x001F4740</c>, <c>0x0022AE88</c>):
    /// false when KO, Sleeping, Paralyzed, Glassed, or fully Bronzed (<c>BronzeStage == 5</c>).
    /// </summary>
    public bool CanPartyMemberAct(int memberIndex)
    {
        if (!IsPartyMemberOnField(memberIndex)) return false;
        // SCUS_972.03 0x00150D6C..0x00150D9C: Ambush (code 2) skips all party actions on Round 1 (0x5BECE8 == 1).
        if (BattleRoundCount == 0 && Initiative == Wild3EncounterInitiative.Ambush) return false;
        // SCUS_972.03 0x0025B204 & 0x0025D1B0: Lombardia Overheat (0x5BE710 > 0) locks out all crew actions.
        if (IsLombardiaBattle && LombardiaOverheatTurns > 0) return false;
        Wild3PartyMember m = World.Party[memberIndex];
        if (m.Hp <= 0 || m.Status.HasFlag(Wild3Status.Fallen)) return false;
        if ((m.Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None) return false;
        return !IsPartyFullyBronzed(memberIndex);
    }

    private void ClearPartyTemporaryBuffs(int memberIndex)
    {
        _shielded.Remove(memberIndex);
        _protected.Remove(memberIndex);
        _inspired.Remove(memberIndex);
        _hasted.Remove(memberIndex);
        _sandcraftSpeedTurns.Remove(memberIndex);
        _hyper.Remove(memberIndex);
        _valiantBuff.Remove(memberIndex);
        _reflecting.Remove(memberIndex);
        _turbulence.Remove(memberIndex);
        _partyAimUpTurns.Remove(memberIndex);
        _attachedElement.Remove(memberIndex);
        _barrierHp.Remove(memberIndex);
        _statusLockBuff.Remove(memberIndex);
        _permanence.Remove(memberIndex);
        _replaying.Remove(memberIndex);
        _invisible.Remove(memberIndex);
        _guarding.Remove(memberIndex);
        _sosGuarding.Remove(memberIndex);
        _defenderGuarding.Remove(memberIndex);
        _fullGuarding.Remove(memberIndex);
    }

    private void ClearPartyStatusTracking(int memberIndex, Wild3Status mask)
    {
        if (mask.HasFlag(Wild3Status.Bronze)) _partyBronzeStage.Remove(memberIndex);
        if (mask.HasFlag(Wild3Status.Sleep)) _partyStatusTurns.Remove((memberIndex, Wild3Status.Sleep));
        if (mask.HasFlag(Wild3Status.Paralysis)) _partyStatusTurns.Remove((memberIndex, Wild3Status.Paralysis));
        if (mask.HasFlag(Wild3Status.Confusion)) _partyStatusTurns.Remove((memberIndex, Wild3Status.Confusion));
        if (mask.HasFlag(Wild3Status.Glass)) _partyStatusTurns.Remove((memberIndex, Wild3Status.Glass));
        SyncDrifterStateToBoundEnemies(memberIndex);
    }

    /// <summary>
    /// Clears the exact 32 bytes cleared by retail Action <c>#43 / #772 Eraser</c>
    /// (<c>SCUS_972.03 0x0020DAD8..0x0020DAE4</c>): buffs <c>+0x26F0..+0x26FF</c> and debuffs/Curse <c>+0x2700..+0x270F</c>,
    /// preserving <c>+0x2790</c> Element Attachment, <c>+0x2796</c> Distortion Barrier, <c>+0x279A</c> SOS Invisible, and <c>0x3E</c> Accelerator.
    /// </summary>
    private void ClearPartyEraserBuffsAndDebuffs(int memberIndex)
    {
        _shielded.Remove(memberIndex);
        _protected.Remove(memberIndex);
        _hasted.Remove(memberIndex);
        _inspired.Remove(memberIndex);
        _hyper.Remove(memberIndex);
        _reflecting.Remove(memberIndex);
        _turbulence.Remove(memberIndex);
        _valiantBuff.Remove(memberIndex);
        _statusLockBuff.Remove(memberIndex);
        _permanence.Remove(memberIndex);
        _replaying.Remove(memberIndex);
        _partyAimUpTurns.Remove(memberIndex);
        _partyLuckUpTurns.Remove(memberIndex);
        _elementNullBoostTurns.Remove(memberIndex);
        _elementAbsorbBoostTurns.Remove(memberIndex);
        _partyAtkHalved.Remove(memberIndex);
        _partyFragile.Remove(memberIndex);
        _partyMagHalved.Remove(memberIndex);
        _partyFeebleMind.Remove(memberIndex);
        _partyEvaHalved.Remove(memberIndex);
        _partySlowed.Remove(memberIndex);
        _partyAimHalved.Remove(memberIndex);
        _partyLuckDownTurns.Remove(memberIndex);
        _partyCursed.Remove(memberIndex);
        SyncDrifterStateToBoundEnemies(memberIndex);
    }

    /// <summary>
    /// Applies consistent retail KO state cleanup across all enemy damage paths: flags <see cref="Wild3Status.Fallen"/>,
    /// clears temporary buffs, debuffs, elemental counters, and status timers, then checks <see cref="TryResurrectOnKo"/>.
    /// </summary>
    private bool HasOtherLivingPartyMember(int memberIndex)
    {
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (i != memberIndex && IsPartyMemberOnField(i) && World.Party[i].Hp > 0) return true;
        }
        return false;
    }

    private void ApplyPartyKoCleanup(int memberIndex, Wild3PartyMember target)
    {
        target.Status = Wild3Status.Fallen;
        ClearPartyTemporaryBuffs(memberIndex);
        ClearPartyStatusTracking(memberIndex, ~Wild3Status.Fallen);
        _partyAimUpTurns.Remove(memberIndex);
        _partyLuckUpTurns.Remove(memberIndex);
        _partyLuckDownTurns.Remove(memberIndex);
        _partyAtkHalved.Remove(memberIndex);
        _partyFragile.Remove(memberIndex);
        _partyMagHalved.Remove(memberIndex);
        _partyFeebleMind.Remove(memberIndex);
        _partyEvaHalved.Remove(memberIndex);
        _partySlowed.Remove(memberIndex);
        _partyAimHalved.Remove(memberIndex);
        _partyCursed.Remove(memberIndex);
        _partyExploderArmed.Remove(memberIndex);
        _partyWeakenedElements.Remove(memberIndex);
        _elementNullBoostTurns.Remove(memberIndex);
        _elementAbsorbBoostTurns.Remove(memberIndex);
        SyncDrifterStateToBoundEnemies(memberIndex);
        TryResurrectOnKo(memberIndex, target);
    }

    /// <summary>
    /// Advances retail end-of-round temporary status timers &amp; 5-stage Bronze countdowns across all living combatants
    /// (<c>SCUS_972.03 0x002059F8..0x00205AF4</c>, <c>0x00205D1C..0x00205F58</c>).
    /// </summary>
    public IReadOnlyList<string> TickEndOfRoundStatusDurations()
    {
        LastBronzeCountdownTicked = false;
        var events = new List<string>();
        if (Outcome != Wild3BattleOutcome.Ongoing) return events;

        // SCUS_972.03 0x002054C0 (sh $zero, 0x2798) & 0x001FA3C4 (sh $zero, 0x5BE696): Guard & Sandcraft crew guard expire at end of round.
        _guarding.Clear();
        _sosGuarding.Clear();
        _defenderGuarding.Clear();
        _roundStartGuardProcessed.Clear();
        _enemyGuarding.Clear();
        _fullGuarding.Clear();
        _canceledThisRound.Clear(); // SCUS_972.03 0x00208A58: sh $zero, +10828
        SandcraftGuardCount = 0;
        SandcraftPositionState = 0; // SCUS_972.03 0x001FA3BC: sh $zero, 0x5BE6A2
        LombardiaGuardCount = 0;
        if (IsLombardiaBattle)
        {
            // SCUS_972.03 0x00205F98..0x002060AC: decrement #112 (0x5BE70A), #113 (0x5BE70C), Overheat (0x5BE710),
            // then #115 Overdrive (0x5BE70E); when Overdrive expires (1 -> 0), arm 3 turns of Overheat (0x5BE710 = 3).
            if (LombardiaSpeedTurns > 0) LombardiaSpeedTurns--;
            if (LombardiaBarrierTurns > 0) LombardiaBarrierTurns--;
            if (LombardiaOverheatTurns > 0) LombardiaOverheatTurns--;
            if (LombardiaOverdriveTurns > 0 && --LombardiaOverdriveTurns == 0)
            {
                LombardiaOverheatTurns = 3;
                events.Add("Lombardia's Overdrive wore off — armor overheated!");
            }
        }

        ReadOnlySpan<Wild3Status> timedStatuses = [Wild3Status.Confusion, Wild3Status.Paralysis, Wild3Status.Sleep, Wild3Status.Glass];
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            Wild3PartyMember m = World.Party[i];
            if (m.Hp <= 0) continue;
            foreach (Wild3Status st in timedStatuses)
            {
                if (!m.Status.HasFlag(st)) { _partyStatusTurns.Remove((i, st)); continue; }
                if (_partyStatusTurns.TryGetValue((i, st), out int rem) && rem > 0)
                {
                    rem--;
                    if (rem <= 0)
                    {
                        m.Status &= ~st;
                        _partyStatusTurns.Remove((i, st));
                        events.Add($"{m.Name} recovered from {st}!");
                    }
                    else
                    {
                        _partyStatusTurns[(i, st)] = rem;
                    }
                }
            }
            if (m.Status.HasFlag(Wild3Status.Bronze) && _partyBronzeStage.TryGetValue(i, out int bst) && bst is >= 1 and < 5)
            {
                bst = Math.Min(5, bst + 1);
                _partyBronzeStage[i] = bst;
                LastBronzeCountdownTicked = true;
                if (bst >= 5)
                {
                    m.Fp = 0;
                    ClearPartyTemporaryBuffs(i);
                    events.Add($"{m.Name} turned to bronze!");
                }
            }
        }

        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            Wild3Enemy e = Enemies[ei];
            if (!e.Alive) continue;
            if (e.Status.HasFlag(Wild3Status.Confusion) && e.ConfusionTurns > 0 && --e.ConfusionTurns <= 0)
            { e.Status &= ~Wild3Status.Confusion; events.Add($"{e.Name} recovered from Confusion!"); }
            if (e.Status.HasFlag(Wild3Status.Paralysis) && e.ParalysisTurns > 0 && --e.ParalysisTurns <= 0)
            { e.Status &= ~Wild3Status.Paralysis; events.Add($"{e.Name} recovered from Paralysis!"); }
            if (e.Status.HasFlag(Wild3Status.Sleep) && e.SleepTurns > 0 && --e.SleepTurns <= 0)
            { e.Status &= ~Wild3Status.Sleep; events.Add($"{e.Name} woke up!"); }
            if (e.Status.HasFlag(Wild3Status.Glass) && e.GlassTurns > 0 && --e.GlassTurns <= 0)
            { e.Status &= ~Wild3Status.Glass; events.Add($"{e.Name} recovered from Glass!"); }
            if (e.ActiveBoostTurns50 > 0) e.ActiveBoostTurns50--;
            if (e.ActiveBoostTurns100 > 0) e.ActiveBoostTurns100--;
            if (e.Status.HasFlag(Wild3Status.Bronze) && e.BronzeStage is >= 1 and < 5)
            {
                e.BronzeStage = Math.Min(5, e.BronzeStage + 1);
                LastBronzeCountdownTicked = true;
                if (e.BronzeStage >= 5)
                {
                    e.ClearAllBuffs();
                    events.Add($"{e.Name} turned to bronze!");
                }
            }
            // SCUS_972.03 0x0020572C..0x002059F4: tick all timed enemy buffs (+0x26F0..+0x26F9) & debuffs (+0x2700..+0x2708).
            e.TickTimedBuffsAndDebuffs();
        }

        // SCUS_972.03 0x00156378 -> 0x00205220..0x00205360: active field zone counts down 0x58E8B4 at EOR and clears when <= 0.
        if (ActiveFieldZone != Wild3BattleFieldZone.None && FieldZoneTurnsRemaining > 0 && --FieldZoneTurnsRemaining <= 0)
        {
            ActiveFieldZone = Wild3BattleFieldZone.None;
            BattleFlagBit0Set = false;
            FieldZoneTurnsRemaining = 0;
            events.Add("The field zone faded away.");
        }

        // SCUS_972.03 0x002054C0 -> 0x00219008..0x002192DC: per-tick SOS check re-applies #31 SOS Guard (+0x2798 = 2)
        // for any living Drifter remaining in SOS after end-of-round Guard reset and status expiration.
        RefreshPartySosGuardStates();
        EvaluateOutcome();
        return events;
    }

    /// <summary>
    /// Executes a Confused Drifter's uncontrolled turn (<c>SCUS_972.03 0x00153F80</c> / <c>0x002B4B50</c>):
    /// 50% chance to cast a random equipped Arcana from <c>{25,29,30,33,34,37,38,45,69}</c> if affordable, otherwise physical ARM attack;
    /// 50% chance to target a random living ally (friendly fire / healing foe), 50% chance to target a random living enemy.
    /// </summary>
    public Wild3ConfusedTurnResult ExecuteConfusedPartyTurn(int memberIndex, Wild3Catalog? catalog = null)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || !CanPartyMemberAct(memberIndex))
            return new Wild3ConfusedTurnResult(false, false, "", false, -1, 0, "");

        bool tryArcana = !IsArcanaSealed && !IsHeartbroken(actor) && _random.Next(2) == 0;
        Wild3ArcanaSpell? pickedSpell = null;
        if (tryArcana)
        {
            IReadOnlyList<Wild3ArcanaSpell> known = Wild3Catalog.ResolveMemberArcana(actor, World);
            var candidates = new List<Wild3ArcanaSpell>();
            foreach (Wild3ArcanaSpell sp in known)
            {
                if (sp.Kind is Wild3ArcanaKind.Heal or Wild3ArcanaKind.Petrify or Wild3ArcanaKind.Pressure or Wild3ArcanaKind.Refrigerate or Wild3ArcanaKind.Cremate or Wild3ArcanaKind.Vortex or Wild3ArcanaKind.Spectre or Wild3ArcanaKind.DarkMatter && !sp.TargetsAllEnemies && actor.Fp >= ResolveArcanaCost(memberIndex, sp.FpCost))
                    candidates.Add(sp);
            }
            if (candidates.Count > 0)
                pickedSpell = candidates[_random.Next(candidates.Count)];
        }

        var livingAllies = new List<int>(World.Party.Count);
        for (int i = 0; i < World.Party.Count; i++)
            if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !IsPartyFullyBronzed(i)) livingAllies.Add(i);
        var livingEnemies = new List<int>(Enemies.Count);
        for (int i = 0; i < Enemies.Count; i++)
            if (Enemies[i].Alive && !Enemies[i].IsFullyBronzed) livingEnemies.Add(i);

        bool targetAlly = livingAllies.Count > 0 && (livingEnemies.Count == 0 || _random.Next(2) == 0);

        if (pickedSpell is { } spell)
        {
            if (spell.Kind == Wild3ArcanaKind.Heal)
            {
                if (!targetAlly && livingEnemies.Count > 0)
                {
                    int ei = livingEnemies[_random.Next(livingEnemies.Count)];
                    int amt = PartyHealArcanaOnEnemy(memberIndex, ei, spell.FpCost);
                    string verb = amt < 0 ? $"damaged {Enemies[ei].Name} for {-amt}" : $"healed {Enemies[ei].Name} (+{amt} HP)";
                    return new Wild3ConfusedTurnResult(true, true, spell.Name, false, ei, Math.Abs(amt), $"{actor.Name} (Confused) cast {spell.Name} and {verb}!");
                }
                if (livingAllies.Count > 0)
                {
                    int ai = livingAllies[_random.Next(livingAllies.Count)];
                    int healed = PartyHealArcana(memberIndex, ai, spell.FpCost);
                    return new Wild3ConfusedTurnResult(true, true, spell.Name, true, ai, healed, $"{actor.Name} (Confused) cast {spell.Name} on {World.Party[ai].Name} (+{healed} HP)!");
                }
            }
            else if (!targetAlly && livingEnemies.Count > 0)
            {
                int ei = livingEnemies[_random.Next(livingEnemies.Count)];
                Wild3ArcanaOutcome res = ExecuteArcanaSpell(memberIndex, spell, ei, memberIndex, extension: false);
                return new Wild3ConfusedTurnResult(true, true, spell.Name, false, ei, res.Magnitude, $"{actor.Name} (Confused) cast {spell.Name} on {Enemies[ei].Name} for {res.Magnitude}!");
            }
            else if (livingAllies.Count > 0)
            {
                int ai = livingAllies[_random.Next(livingAllies.Count)];
                int effCost = ResolveArcanaCost(memberIndex, spell.FpCost);
                actor.Fp = Math.Max(0, actor.Fp - effCost);
                Wild3PartyMember victim = World.Party[ai];
                int mag = EffectivePartyMagicWithMedium(memberIndex, actor, useSpellPower: false);
                int mgr = EffectivePartyMagicDefense(ai, victim);
                if (_partyFeebleMind.ContainsKey(ai)) mgr /= 2;
                // SCUS_972.03 0x0014D8AC..0x0014DC20, 0x00203C98, 0x00210024..0x002100C0, 0x00212D14:
                // Confused ally-target Arcana uses the retail magic pipeline (Reflect, Glass/Bronze5 null, Protect/Guard mMag/16, * 3/4, Elemental Ward, FP reduction, SOS triggers; skips #44 Arcana Blocker on non-reflected ally friendly-fire).
                int dmg;
                bool isVehicle = IsSandcraftBattle || IsLombardiaBattle;
                if (ai != memberIndex && _reflecting.ContainsKey(ai))
                {
                    int casterMgr = actor.SpellDefense + Wild3World.ResolveGear(actor.EquippedGearId).BonusDefense + MediumBonus(actor).Mgr;
                    if (_partyFeebleMind.ContainsKey(memberIndex)) casterMgr /= 2;
                    int reflBase = Math.Max(0, (mag * ArcanaPower - casterMgr) * 3 / 4) * (80 + _random.Next(40)) / 100;
                    dmg = ApplyReflectedMagicToParty(memberIndex, actor, reflBase, spell.Element);
                    Turn++;
                    EvaluateOutcome();
                    return new Wild3ConfusedTurnResult(true, true, spell.Name, true, memberIndex, dmg, $"{victim.Name} reflected {actor.Name}'s {spell.Name} back for {dmg}!");
                }
                // SCUS_972.03 0x00203E98..0x00203EBC: #44 Arcana Blocker returns 0 when attackerSlot < 4 && !reflected (ally friendly-fire skips Arcana Blocker).
                if (IsPartyFullyBronzed(ai) || victim.Status.HasFlag(Wild3Status.Glass))
                {
                    dmg = 0;
                }
                else
                {
                    bool fullGuard = _fullGuarding.Contains(ai);
                    bool guarding = !fullGuard && _guarding.Contains(ai);
                    RecordSosGuardHitActivation(ai, victim, guarding);
                    int mMag = (!isVehicle && _protected.ContainsKey(ai) ? 12 : 16) - (!isVehicle && (guarding || fullGuard) ? 4 : 0);
                    dmg = Math.Max(0, (mag * ArcanaPower * mMag / 16 - mgr) * 3 / 4) * (80 + _random.Next(40)) / 100;
                    dmg = RetailFpDamageReduction(dmg, victim.Fp);
                    dmg = ApplyElementalZoneMultiplier(dmg, spell.Element);
                    if (spell.Element != Wild3Element.None)
                    {
                        int specWard = EffectiveElementWardRank(victim, spell.Element);
                        int allWard = SkillRank(victim, Wild3PersonalSkill.ElementalWard);
                        if (specWard + allWard > 0)
                        {
                            int beforeWard = dmg;
                            dmg = RetailElementalWardDamage(dmg, specWard, allWard);
                            if (beforeWard > 0 && dmg < beforeWard) RecordElementalWardActivation(ai, spell.Element);
                            if (specWard + allWard >= 4)
                            {
                                if (beforeWard > 0) RecordElementalNullCounter(ai);
                                dmg = 0;
                            }
                        }
                    }
                    if (fullGuard) dmg /= 2;
                    if (dmg > 0 && ActiveFieldZone == Wild3BattleFieldZone.ResistanceField) dmg /= 5;
                    dmg = AbsorbWithBarrier(ai, dmg);
                    bool wasInSos = IsInBattleSos(victim);
                    victim.Hp = Math.Max(0, victim.Hp - dmg);
                    if (victim.Hp <= 0) ApplyPartyKoCleanup(ai, victim);
                    else
                    {
                        GainForcePoints(victim, DamageTakenFpGain(dmg, EffectiveBattleMaxHp(victim)));
                        CheckSosEntryTriggers(ai, victim, wasInSos);
                    }
                }
                Turn++;
                EvaluateOutcome();
                return new Wild3ConfusedTurnResult(true, true, spell.Name, true, ai, dmg, $"{actor.Name} (Confused) cast {spell.Name} on {victim.Name} for {dmg}!");
            }
        }

        // Physical ARM attack (or Reload if empty; SCUS_972.03 0x00222780/0x00222848 block ARM Jam & Horseback empty-ARM cell 0)
        if (IsArmJammed)
        {
            Turn++;
            return new Wild3ConfusedTurnResult(true, false, "Attack", false, -1, 0, $"{actor.Name} (Confused): The ARM is jammed!");
        }
        if (actor.Bullets <= 0)
        {
            if (!PartyReload(memberIndex))
            {
                Turn++;
                return new Wild3ConfusedTurnResult(true, false, "Reload", false, -1, 0, $"{actor.Name} (Confused): Melee attacks are not possible from horseback!");
            }
            return new Wild3ConfusedTurnResult(true, false, "Reload", true, memberIndex, 0, $"{actor.Name} (Confused) reloaded {actor.ArmName}.");
        }
        if (!targetAlly && livingEnemies.Count > 0)
        {
            int ei = livingEnemies[_random.Next(livingEnemies.Count)];
            int dmg = PartyAttackCore(memberIndex, ei, ignoreConfusionSkip: true);
            return new Wild3ConfusedTurnResult(true, false, "Attack", false, ei, dmg, $"{actor.Name} (Confused) attacked {Enemies[ei].Name} for {dmg}!");
        }
        if (livingAllies.Count > 0)
        {
            int ai = livingAllies[_random.Next(livingAllies.Count)];
            actor.Bullets = Math.Max(0, actor.Bullets - 1);
            Wild3PartyMember victim = World.Party[ai];
            int atk = EffectivePartyAttackWithMedium(memberIndex, actor);
            int def = EffectivePartyDefense(ai, victim);
            if (IsHorsebackBattle) def = RetailHorsebackStat(def);
            if (_partyFragile.ContainsKey(ai)) def /= 2;
            int dmg;
            // SCUS_972.03 0x00204764..0x00204784: #24 ATT Blocker returns 0 whenever attackerSlot < 4 (ally friendly-fire skips ATT Blocker).
            if (IsPartyFullyBronzed(ai))
            {
                dmg = 0;
            }
            else if (victim.Status.HasFlag(Wild3Status.Glass))
            {
                dmg = ApplyPartyGlassShatterKo(ai, victim);
            }
            else
            {
                bool isVehicle = IsSandcraftBattle || IsLombardiaBattle;
                bool fullGuard = _fullGuarding.Contains(ai);
                bool guarding = !fullGuard && _guarding.Contains(ai);
                RecordSosGuardHitActivation(ai, victim, guarding);
                int mPhys = (!isVehicle && _shielded.ContainsKey(ai) ? 12 : 16) - (!isVehicle && (guarding || fullGuard) ? 4 : 0);
                dmg = Math.Max(0, atk * AttackPower * mPhys / 16 - def) * (80 + _random.Next(40)) / 100;
                dmg = RetailFpDamageReduction(dmg, victim.Fp);
                if (victim.BackRow) dmg = Math.Max(0, dmg * 3 / 4);
                if (fullGuard) dmg /= 2;
                if (dmg > 0 && ActiveFieldZone == Wild3BattleFieldZone.DefenseField) dmg /= 5;
                dmg = AbsorbWithBarrier(ai, dmg);
                bool wasInSos = IsInBattleSos(victim);
                victim.Hp = Math.Max(0, victim.Hp - dmg);
                if (victim.Hp <= 0)
                    ApplyPartyKoCleanup(ai, victim);
                else
                {
                    victim.Status &= ~Wild3Status.Sleep;
                    _partyStatusTurns.Remove((ai, Wild3Status.Sleep));
                    GainForcePoints(victim, DamageTakenFpGain(dmg, EffectiveBattleMaxHp(victim)));
                    CheckSosEntryTriggers(ai, victim, wasInSos);
                }
            }
            Turn++;
            EvaluateOutcome();
            return new Wild3ConfusedTurnResult(true, false, "Attack", true, ai, dmg, $"{actor.Name} (Confused) attacked {victim.Name} for {dmg}!");
        }
        return new Wild3ConfusedTurnResult(false, false, "", false, -1, 0, "");
    }

    /// <summary>
    /// Retail Synchronizer state mirror (<c>SCUS_972.03 0x001FE7A0..0x001FE82C</c>, called at <c>0x20E314</c>/<c>0x20C144</c>/<c>0x200864</c>):
    /// copies ALL non-Fallen statuses (<c>+0x2710..+0x271F</c>) and ALL debuffs/Curse (<c>+0x2700..+0x270F</c>) from
    /// <paramref name="memberIndex"/> to every living synchronized enemy, bypassing enemy resistances and <c>StatusLocked</c>.
    /// </summary>
    private void SyncDrifterStateToBoundEnemies(int memberIndex)
    {
        if (_synchronizedEnemyToAlly.Count == 0 || memberIndex < 0 || memberIndex >= World.Party.Count) return;
        Wild3PartyMember src = World.Party[memberIndex];
        Wild3Status nonKo = src.Status & ~Wild3Status.Fallen;
        int sleepTurns = nonKo.HasFlag(Wild3Status.Sleep)
            ? (_partyStatusTurns.TryGetValue((memberIndex, Wild3Status.Sleep), out int st) ? st : 2) : 0;
        int paraTurns = nonKo.HasFlag(Wild3Status.Paralysis)
            ? (_partyStatusTurns.TryGetValue((memberIndex, Wild3Status.Paralysis), out int pt) ? pt : 2) : 0;
        int confTurns = nonKo.HasFlag(Wild3Status.Confusion)
            ? (_partyStatusTurns.TryGetValue((memberIndex, Wild3Status.Confusion), out int ct) ? ct : 2) : 0;
        int glassTurns = nonKo.HasFlag(Wild3Status.Glass)
            ? (_partyStatusTurns.TryGetValue((memberIndex, Wild3Status.Glass), out int gt) ? gt : 2) : 0;
        int bronzeStage = nonKo.HasFlag(Wild3Status.Bronze) ? GetPartyBronzeStage(memberIndex) : 0;
        bool hasAtk = _partyAtkHalved.TryGetValue(memberIndex, out int atkT);
        bool hasDef = _partyFragile.TryGetValue(memberIndex, out int defT);
        bool hasMag = _partyMagHalved.TryGetValue(memberIndex, out int magT);
        bool hasMgr = _partyFeebleMind.TryGetValue(memberIndex, out int mgrT);
        bool hasEva = _partyEvaHalved.TryGetValue(memberIndex, out int evaT);
        bool hasRfx = _partySlowed.TryGetValue(memberIndex, out int rfxT);
        bool hasAim = _partyAimHalved.TryGetValue(memberIndex, out int aimT);
        bool hasCurse = _partyCursed.TryGetValue(memberIndex, out int curseT);

        foreach (KeyValuePair<int, int> kv in _synchronizedEnemyToAlly)
        {
            if (kv.Value != memberIndex) continue;
            if (kv.Key < 0 || kv.Key >= Enemies.Count || !Enemies[kv.Key].Alive) continue;
            Wild3Enemy foe = Enemies[kv.Key];
            foe.Status = nonKo;
            foe.SleepTurns = sleepTurns;
            foe.ParalysisTurns = paraTurns;
            foe.ConfusionTurns = confTurns;
            foe.GlassTurns = glassTurns;
            foe.BronzeStage = bronzeStage;
            foe.AttackHalved = hasAtk; foe.AttackHalvedTurns = atkT;
            foe.DefenseHalved = hasDef; foe.DefenseHalvedTurns = defT;
            foe.MagicHalved = hasMag; foe.MagicHalvedTurns = magT;
            foe.MagicDefenseHalved = hasMgr; foe.MagicDefenseHalvedTurns = mgrT;
            foe.EvaHalved = hasEva; foe.EvaHalvedTurns = evaT;
            foe.SpeedHalved = hasRfx; foe.SpeedHalvedTurns = rfxT;
            foe.AimHalved = hasAim; foe.AimHalvedTurns = aimT;
            foe.Cursed = hasCurse; foe.CursedTurns = curseT;
            if (nonKo != Wild3Status.None) LastSynchronizedMirroredStatus |= nonKo;
        }
    }

    /// <summary>
    /// Retail Synchronizer Instant-Death propagation (<c>SCUS_972.03 0x001FEBB8..0x001FED38</c>):
    /// when a living Drifter (<c>Hp &gt; 0</c>) suffers <see cref="Wild3Status.Fallen"/> (Instant Death, NOT HP-depletion KO),
    /// every living enemy synchronized to that Drifter also suffers Instant Death.
    /// </summary>
    private void PropagateInstantDeathToBoundEnemies(int memberIndex)
    {
        if (_synchronizedEnemyToAlly.Count == 0) return;
        foreach (KeyValuePair<int, int> kv in _synchronizedEnemyToAlly)
        {
            if (kv.Value != memberIndex) continue;
            if (kv.Key >= 0 && kv.Key < Enemies.Count && Enemies[kv.Key].Alive)
                Enemies[kv.Key].Hp = 0;
        }
    }

    /// <summary>Full battle round count (1 round per 4 actions).</summary>
    public int Round => 1 + Turn / 4;

    /// <summary>Cumulative damage dealt by the party during this battle.</summary>
    public int TotalDamageDealt { get; private set; }

    /// <summary>Cumulative damage taken by the party during this battle.</summary>
    public int TotalDamageTaken { get; private set; }

    /// <summary>End-of-battle performance grade (S, A, B, C) computed on Victory.</summary>
    public char BattleGrade { get; private set; } = 'C';

    /// <summary>Opening battle initiative (Normal, Preemptive, Ambush).</summary>
    public Wild3EncounterInitiative Initiative { get; private set; }

    // SCUS_972.03 0x0020EE50..0x0020EF58, 0x0020008C, 0x002341B4:
    // Lucky Card (combatant flag 0x0800) is per-Drifter (+1.0x EXP); Gella Card (combatant flag 0x0400) is per-enemy (2x enemy Gella).
    private readonly HashSet<int> _luckyCardMembers = [];
    private readonly HashSet<int> _gellaCardEnemies = [];

    /// <summary>True when Lucky Card (<c>0x0800</c>) is active on at least one Drifter this battle.</summary>
    public bool LuckyCardActive => _luckyCardMembers.Count > 0;

    /// <summary>True when Gella Card (<c>0x0400</c>) is active on at least one enemy this battle.</summary>
    public bool GellaCardActive => _gellaCardEnemies.Count > 0;

    /// <summary>True when Drifter <paramref name="memberIndex"/> has Lucky Card (<c>SCUS_972.03 0x0800</c>) active.</summary>
    public bool HasLuckyCard(int memberIndex) => _luckyCardMembers.Contains(memberIndex);

    /// <summary>True when enemy <paramref name="enemyIndex"/> has Gella Card (<c>SCUS_972.03 0x0400</c>) active.</summary>
    public bool HasGellaCard(int enemyIndex) => _gellaCardEnemies.Contains(enemyIndex);

    /// <summary>Retail item IDs dropped by defeated enemies upon <see cref="Wild3BattleOutcome.Victory"/>.</summary>
    public IReadOnlyList<int> DroppedItems => _droppedItems;

    /// <summary>Retail item IDs stolen via <c>#50 Pickpocket</c> during this battle (<c>SCUS_972.03 0x00208F88..0x00208FBC</c> &amp; <c>0x00209074..0x002090B0</c>, <c>0x5BECF0[0x5BEDEC]</c>).</summary>
    public IReadOnlyList<int> StolenItems => _stolenItems;

    /// <summary>Retail <c>#50 Pickpocket</c> result code from <c>SCUS_972.03 0x00208E70..0x00209164</c>: <c>&gt;= 0</c> = stolen item ID, <c>-1</c> = roll failed or inventory at 99 cap, <c>-2</c> = already stolen or enemy has no stealable items (<c>StealRate + StealRate2 == 0</c>).</summary>
    public int LastStealResultCode { get; private set; } = -1;

    /// <summary>Formation battle treasure chest trap ID (<c>0..11</c>, <see cref="Wild3Executable.FormationChestTrapMask"/>).</summary>
    public int ChestTrapId { get; }
    /// <summary>Formation battle treasure chest trap chance percentage (<c>0..175</c>, <see cref="Wild3Executable.FormationChestTrapRate"/>).</summary>
    public int ChestTrapRate { get; }
    /// <summary>True when a victorious non-boss battle spawned an unopened trapped treasure chest awaiting player Open/Leave input.</summary>
    public bool HasPendingBattleChest { get; private set; }
    // SCUS_972.03 0x00231B90 / 0x00231CE0: Glass (+0x2716) & Full Bronze (+0x2719 == 5) protect from chest traps 0..9 before ClearBattleOnlyStatuses.
    private readonly HashSet<int> _chestTrapImmuneMembers = [];
    /// <summary>Outcome of the most recent <see cref="ResolveBattleChest"/> decision, if any.</summary>
    public Wild3BattleChestOutcome? LastBattleChestOutcome { get; private set; }

    /// <summary>Total pre-multiplier base EXP displayed on Results Page 1 upon <see cref="Wild3BattleOutcome.Victory"/>.</summary>
    public int LastBaseExp { get; private set; }
    /// <summary>Leader EXP awarded upon <see cref="Wild3BattleOutcome.Victory"/>.</summary>
    public int LastGainedExp { get; private set; }
    private readonly List<int> _lastGainedExpPerMember = [];
    private readonly List<float> _lastBonusMultiplierPerMember = [];
    /// <summary>Per-Drifter EXP awarded on the most recent battle victory (reflecting each Drifter's PS Bonus EXP, <c>#49 EXP Boost</c>, and Lucky Card, <c>0x233EDC..0x2341EC</c>).</summary>
    public IReadOnlyList<int> LastGainedExpPerMember => _lastGainedExpPerMember;
    /// <summary>Per-Drifter EXP Bonus Rate multiplier displayed on Results Page 1 (<c>0.0f</c> if KO'd or Amnesiac, else <c>RetailExpMultiplierTenths / 10f</c>).</summary>
    public IReadOnlyList<float> LastBonusMultiplierPerMember => _lastBonusMultiplierPerMember;

    private readonly Dictionary<int, int> _bonusTenthsPerMember = [];
    private readonly Dictionary<int, List<int>> _triggeredPsPerMember = [];

    /// <summary>
    /// Retail per-Drifter Personal Skill Bonus EXP tenths (<c>SCUS_972.03 0x00185D70</c>, <c>0x00669A32 + 72*i</c>):
    /// each in-battle Personal Skill activation adds <c>+1</c> tenth (<c>+0.1x</c>), capped at <c>99</c>.
    /// </summary>
    public int GetBonusTenths(int memberIndex) => _bonusTenthsPerMember.GetValueOrDefault(memberIndex, 0);

    /// <summary>Retail Personal Skill record IDs (<c>0..59</c>) activated by <paramref name="memberIndex"/> during this battle (<c>0x00185D70</c>).</summary>
    public IReadOnlyList<int> GetTriggeredPersonalSkills(int memberIndex) =>
        _triggeredPsPerMember.TryGetValue(memberIndex, out List<int>? list) ? list : [];

    /// <summary>
    /// Records one retail Personal Skill activation (<c>SCUS_972.03 0x0023F7B0</c> -&gt; <c>0x00185D70</c>):
    /// appends <paramref name="psRecordIndex"/> to the Drifter's log and increments their Bonus EXP tenths by <c>+1</c> (cap <c>99</c>).
    /// </summary>
    public void RecordPersonalSkillActivation(int memberIndex, int psRecordIndex)
    {
        // SCUS_972.03 0x0023F7B8..0x0023F7C4: Sandcraft (0x10) and Lombardia (0x08) battles suppress PS Bonus EXP activations.
        if (Outcome != Wild3BattleOutcome.Ongoing || IsSandcraftBattle || IsLombardiaBattle
            || memberIndex < 0 || memberIndex >= World.Party.Count) return;
        int cur = _bonusTenthsPerMember.GetValueOrDefault(memberIndex, 0);
        if (cur < 99) _bonusTenthsPerMember[memberIndex] = cur + 1;
        if (!_triggeredPsPerMember.TryGetValue(memberIndex, out List<int>? log))
        {
            log = [];
            _triggeredPsPerMember[memberIndex] = log;
        }
        if (log.Count < 32) log.Add(psRecordIndex);
    }

    private void RecordStatusWardActivation(int memberIndex, Wild3Status status)
    {
        // SCUS_972.03 0x0020BB50..0x0020C018: Status Ward PS IDs #0..#9
        int psId = status switch
        {
            Wild3Status.Poison => 0,
            Wild3Status.Disease => 1,
            Wild3Status.Paralysis => 2,
            Wild3Status.Confusion => 3,
            Wild3Status.Amnesia => 4,
            Wild3Status.Misery => 5,
            Wild3Status.Sleep => 6,
            Wild3Status.Glass => 7,
            Wild3Status.Bronze => 8,
            Wild3Status.Fallen => 9,
            _ => -1,
        };
        if (psId >= 0) RecordPersonalSkillActivation(memberIndex, psId);
    }

    private void RecordElementalWardActivation(int memberIndex, Wild3Element element)
    {
        // SCUS_972.03 0x0020313C..0x00203820: Elemental Ward PS IDs #13..#20
        int psId = element switch
        {
            Wild3Element.Fire => 13,
            Wild3Element.Ice => 14,
            Wild3Element.Wind => 15,
            Wild3Element.Earth => 16,
            Wild3Element.Thunder => 17,
            Wild3Element.Water => 18,
            Wild3Element.Light => 19,
            Wild3Element.Dark => 20,
            _ => -1,
        };
        if (psId >= 0) RecordPersonalSkillActivation(memberIndex, psId);
    }

    private void RecordCriticalPsActivations(int memberIndex, Wild3PartyMember actor)
    {
        // SCUS_972.03 0x00213938 (#22 Critical Hit) & 0x00213990 (#32 SOS Critical)
        if (SkillRank(actor, Wild3PersonalSkill.CriticalHit) > 0) RecordPersonalSkillActivation(memberIndex, 22);
        if (IsInBattleSos(actor) && SkillRank(actor, Wild3PersonalSkill.SosCritical) > 0) RecordPersonalSkillActivation(memberIndex, 32);
    }
    public int LastVitRecoveredHp { get; private set; }

    /// <summary>Each party member's HP and VIT as the battle was won, before VIT paid for the missing HP, by party place.</summary>
    public IReadOnlyList<(int Hp, int Vit)> HpVitBeforeRecovery => _hpVitBeforeRecovery;
    private readonly List<(int Hp, int Vit)> _hpVitBeforeRecovery = [];

    /// <summary>Total Gella awarded upon <see cref="Wild3BattleOutcome.Victory"/>.</summary>
    public int LastGainedGella { get; private set; }

    /// <summary>Names of party members who gained a level upon <see cref="Wild3BattleOutcome.Victory"/>.</summary>
    public IReadOnlyList<string> LeveledUpMembers => _leveledUpMembers;
    /// <summary>Drifters whose Max MTC increased on Battle Victory (<c>SCUS_972.03 0x00234968 -> 0x0018E2E0</c>).</summary>
    public IReadOnlyList<string> MtcLeveledUpMembers => _mtcLeveledUpMembers;

    /// <summary>True when the most recent <see cref="PartyAttack"/> landed a critical hit.</summary>
    public bool LastAttackCritical { get; private set; }
    public bool LastAttackEvaded { get; private set; }
    /// <summary>Sub-hit pellet count that connected on the most recent party ARM attack (<c>SCUS_972.03 0x00204588..0x0020460C</c>).</summary>
    public int LastAttackHitsLanded { get; private set; }
    /// <summary>Hit count rolled on the most recent <c>Familiar</c> Arcana cast (<c>SCUS_972.03 0x00208AF0..0x00208BB0</c>).</summary>
    public int LastFamiliarHits { get; private set; }
    /// <summary>True when the most recent enemy attack was nullified by <c>#24 ATT Blocker</c> or <c>#44 Arcana Blocker</c>.</summary>
    public bool LastAttackBlocked { get; private set; }
    /// <summary>True when <see cref="LastAttackBlocked"/> was triggered by <c>#44 Arcana Blocker</c> (false for <c>#24 ATT Blocker</c>).</summary>
    public bool LastAttackBlockedByArcana { get; private set; }
    /// <summary>True when the most recent KO triggered <c>#29 Resurrection</c> (<c>0x1FEEE0..0x1FF138</c>).</summary>
    public bool LastAttackResurrected { get; private set; }
    /// <summary>Party index of the ally who intercepted via <c>#25 Defender</c> (<c>0x14CFC0..0x14D078</c>) on the most recent hit, or -1.</summary>
    public int LastDefenderCoverIndex { get; private set; } = -1;
    /// <summary>True when the most recent ARM shot triggered <c>#28 DEF Null</c> (<c>0x2101F0..0x210580</c>).</summary>
    public bool LastAttackDefNull { get; private set; }
    /// <summary>True when the most recent empty-magazine shot triggered <c>#27 Auto-Reload</c> (<c>0x214650..0x214A18</c>).</summary>
    public bool LastAutoReloadTriggered { get; private set; }
    /// <summary>True when the most recent ARM Gatling or Finest Arts action unleashed retail <c>#26 Finest Arts</c>.</summary>
    public bool LastFinestArtsTriggered { get; private set; }
    /// <summary>True when the most recent <see cref="PartySummonGuardian"/> cast a party-healing summon (Raftina's Sacred Blood, Action #18).</summary>
    public bool LastSummonHealedParty { get; private set; }
    /// <summary>Number of enemies felled by instant KO on the most recent <see cref="PartySummonGuardian"/> (<c>#19 Justine Attack</c>, <c>SCUS_972.03 0x002097A0</c>).</summary>
    public int LastSummonInstantKoCount { get; private set; }
    /// <summary>True when the most recent <see cref="PartySummonGuardian"/> stopped time (<c>#17 System Chronos</c>, <c>SCUS_972.03 0x00194D50</c>).</summary>
    public bool LastSummonStoppedTime { get; private set; }
    /// <summary>True when the most recent <see cref="PartySummonGuardian"/> failed because <c>actor.Mtc &lt;= 0</c> (<c>SCUS_972.03 0x00157F04</c>: <c>"Insufficient MTC!"</c>).</summary>
    public bool LastSummonInsufficientMtc { get; private set; }
    /// <summary>True while Dan Dairam's <c>#17 System Chronos</c> time-stop is active (<c>SCUS_972.03 0x0058E340</c> bit <c>0x0400</c>).</summary>
    public bool SystemChronosActive { get; private set; }
    /// <summary>Party member index acting solo during <see cref="SystemChronosActive"/> (<c>SCUS_972.03 0x005BED62</c>), or -1.</summary>
    public int SystemChronosCasterIndex { get; private set; } = -1;
    /// <summary>True when entering SOS activated <c>#33 SOS Support</c> (<c>0x219164..0x2191E0</c>).</summary>
    public bool LastSosSupportTriggered { get; private set; }
    /// <summary>True while party member <paramref name="memberIndex"/> is hidden by <c>#36 SOS Invisible</c> (<c>0x219134..0x219160</c>).</summary>
    public bool IsInvisible(int memberIndex) => _invisible.Contains(memberIndex);
    public int LastCounterDamage { get; private set; }
    /// <summary>True when <c>#23 Counterattack</c> triggered at 0 bullets on foot and converted to retail Reload (<c>SCUS_972.03 0x0021415C + 0x00157374..0x00157458</c>).</summary>
    public bool LastCounterReloaded { get; private set; }

    /// <summary>Damage bounced back to the caster by Reflect Arcana on the most recent <see cref="EnemyMagicAttack"/> (0 if none).</summary>
    public int LastReflectedDamage { get; private set; }
    /// <summary>Damage bounced back when hitting an enemy with <see cref="Wild3Enemy.Reflecting"/>.</summary>
    public int LastPartyArcanaReflectedDamage { get; private set; }
    /// <summary>Damage absorbed by Distortion Barrier (<c>+0x2796</c>) during the most recent action (<c>SCUS_972.03 0x00213EF4..0x00213F8C</c>, triggers <c>0x4023</c> VFX/SFX).</summary>
    public int LastDistortionBarrierAbsorbed { get; private set; }
    /// <summary>True when <c>M#186 Scarecrow</c> random-target Reflect (<c>SCUS_972.03 0x0014DA78..0x0014DBA8</c>) redirected a reflected spell onto an enemy instead of a party member.</summary>
    public bool LastReflectedTargetWasEnemy { get; private set; }
    /// <summary>Target index (party or enemy) struck by the most recent reflected party spell, or <c>-1</c>.</summary>
    public int LastReflectedTargetIndex { get; private set; } = -1;
    /// <summary>True when the most recent enemy turn caused the enemy to flee via <c>Flags0 &amp; 0x10</c>.</summary>
    public bool LastEnemyFled { get; private set; }
    /// <summary>Retail item ID stolen from the party on the most recent enemy turn (<c>Flags1 &amp; 0x04</c>), or -1.</summary>
    public int LastEnemyStolenItemId { get; private set; } = -1;
    /// <summary>Amount of Gella stolen from the party on the most recent enemy turn (<c>Flags1 &amp; 0x08</c>).</summary>
    public int LastEnemyStolenGella { get; private set; }
    /// <summary>EXP drained from the party on the most recent enemy turn (<c>Flags0 &amp; 0x08</c>).</summary>
    public int LastEnemyDrainedExp { get; private set; }
    /// <summary>FP drained from the party on the most recent enemy turn (retained for compatibility; retail <c>Flags0 &amp; 0x04</c> is turn cancel).</summary>
    public int LastEnemyDrainedFp { get; private set; }
    /// <summary>True when the most recent enemy action canceled a target's queued turn via <c>Flags0 &amp; 0x04</c> (<c>SCUS_972.03 0x0020FB24 -> 0x001FE840</c>).</summary>
    public bool LastEnemyCanceledTurn { get; private set; }
    private readonly HashSet<int> _canceledPartyTurnsThisRound = [];
    private readonly HashSet<int> _canceledEnemyTurnsThisRound = [];
    private IReadOnlyList<Wild3TurnActor>? _activeRoundTurnOrder;
    /// <summary>Total HP healed by the enemy on the most recent enemy turn.</summary>
    public int LastEnemyHealedHp { get; private set; }
    /// <summary>Enemy index targeted by the last single-ally enemy heal/buff (e.g. Humpty -> Dumpty or Blue Book -> Spartoi), or -1.</summary>
    public int LastEnemyAllyTargetIndex { get; private set; } = -1;
    /// <summary>Retail <c>BuffBits</c> applied by the enemy on the most recent enemy turn.</summary>
    public ushort LastEnemyAppliedBuffBits { get; private set; }
    /// <summary>Retail <c>DebuffBits</c> applied to the party on the most recent enemy turn.</summary>
    public ushort LastEnemyAppliedDebuffBits { get; private set; }
    /// <summary>True when the enemy dispelled active party Arcana buffs (Action #772 Eraser).</summary>
    public bool LastEnemyErasedPartyBuffs { get; private set; }
    /// <summary>Status ailments inflicted on the party during the most recent enemy turn.</summary>
    public Wild3Status LastEnemyInflictedStatus { get; private set; }
    /// <summary>New elemental weakness shifted onto the enemy during the most recent enemy turn, or <see cref="Wild3Element.None"/>.</summary>
    public Wild3Element LastEnemyShiftedWeakness { get; private set; }
    /// <summary>Element the enemy gained resistance to during a weakness shift, or <see cref="Wild3Element.None"/>.</summary>
    public Wild3Element LastEnemyGainedResistance { get; private set; }
    /// <summary>Active battle-wide field zone (<c>Flags1 &amp; 0x20</c>), cleared by <c>Reset</c> Arcana.</summary>
    public Wild3BattleFieldZone ActiveFieldZone { get; private set; }
    /// <summary>Remaining retail EOR turns for <see cref="ActiveFieldZone"/> (<c>SCUS_972.03 0x0058E8B4</c>: 4 on activation, 10000 for Gespenst Darkness).</summary>
    public int FieldZoneTurnsRemaining { get; private set; }
    /// <summary>Field zone newly activated on the most recent enemy turn, or <see cref="Wild3BattleFieldZone.None"/>.</summary>
    public Wild3BattleFieldZone LastEnemyActivatedZone { get; private set; }
    /// <summary>Nega Filgaia dual-element resonance group (<c>0..3</c>: Fire/Wind, Light/Thunder, Ice/Earth, Dark/Water) from Action #504, or -1.</summary>
    public int LastNegaFilgaiaElementGroup { get; private set; } = -1;
    private int _negaFilgaiaCycle;
    /// <summary>True when Action #418 (<c>Fortress of the Gods</c>) triggered malfunction restriction below 25% HP.</summary>
    public bool LastFortressRestricted { get; private set; }
    /// <summary>True when <c>#399 Eject</c> (<c>M#228 Vacuumon</c> / <c>M#230 Voidra</c>) forcibly ejected the party out of battle to the dungeon entrance.</summary>
    public bool LastEnemyEjectedParty { get; private set; }
    /// <summary>Number of elemental Arcana strikes landed by <c>#515 Arcana Disaster</c> (<c>M#383 Nega Filgaia</c>) on the most recent enemy turn (0..8).</summary>
    public int LastArcanaDisasterHitCount { get; private set; }
    /// <summary>Total friendly-fire damage dealt to other grounded enemies by battlefield-wide <c>TargetScope == 0xF</c> attacks (e.g. <c>#420 Earthquake</c>).</summary>
    public int LastEnemyFriendlyFireDamage { get; private set; }
    /// <summary>Status ailments cured on hit by an enemy action carrying even <c>StatusBits</c> (e.g. <c>#240 Bright Blast</c> curing Paralysis <c>0x0400</c>).</summary>
    public Wild3Status LastEnemyCuredPartyStatus { get; private set; }
    /// <summary>Name of the most recent on-death enemy final attack triggered during <see cref="ProcessRetailOnEnemyDeathHooks"/> (e.g. <c>#443 Don't forget me!</c> / <c>#444 Don't forget us!</c>).</summary>
    public string LastEnemyDeathReactionName { get; private set; } = "";
    /// <summary>Total EXP drained by the most recent on-death enemy final attack (<c>#443</c> / <c>#444</c>).</summary>
    public int LastEnemyDeathDrainedExp { get; private set; }
    /// <summary>Clears the one-shot on-death reaction banner fields after presentation.</summary>
    public void ClearLastEnemyDeathReaction() { LastEnemyDeathReactionName = ""; LastEnemyDeathDrainedExp = 0; }
    /// <summary>Retail monster ID of Leprechaun (<c>0x79</c>), which seals Arcana &amp; Enemy Power while alive (<c>SCUS_972.03 0x00198BA0</c>).</summary>
    public const int LeprechaunMonsterId = 121;
    /// <summary>Retail monster ID of Gremlin (<c>0x7A</c>), which jams party ARMs while alive (<c>SCUS_972.03 0x00198AE0</c>).</summary>
    public const int GremlinMonsterId = 122;
    /// <summary>Retail formation ID of Tatzelwurm (<c>0x22</c>), whose <c>SF = 17</c> heal tracks cumulative damage (<c>SCUS_972.03 0x00211430</c>).</summary>
    public const int TatzelwurmFormationId = 34;
    /// <summary>Retail formation ID of Buer (<c>0x51</c>), displaying entrance-light intimidation on start (<c>SCUS_972.03 0x0024A2C0</c>).</summary>
    public const int BuerFormationId = 81;
    /// <summary>Retail monster ID of Tatzelwurm (<c>0x18</c>), using <c>BattleCounter[1] == 5</c> for <c>#202 Recovery</c>.</summary>
    public const int TatzelwurmMonsterId = 24;
    /// <summary>Retail monster ID of Chameleon Man (<c>0x69</c>), toggling <c>BattleCounter[0]</c> for <c>#441 Backstab</c>.</summary>
    public const int ChameleonManMonsterId = 105;
    /// <summary>Retail monster ID of Slickster (<c>0x148</c>), toggling <c>BattleCounter[0]</c> across AI phases.</summary>
    public const int SlicksterMonsterId = 328;
    /// <summary>Retail monster IDs of Nega Filgaia split halves (<c>0x179</c>/<c>0x17A</c>), retaliating via <c>BattleCounter[0..7]</c> (<c>0x0024A1B4</c>).</summary>
    public const int NegaFilgaiaHalfAMonsterId = 377;
    public const int NegaFilgaiaHalfBMonsterId = 378;
    /// <summary>Retail monster IDs referenced by <c>SCUS_972.03 0x002480A0</c> post-AI overrides.</summary>
    public const int HumptyMonsterId = 127, SpartoiMonsterId = 172, BlueBookMonsterId = 234, NegaFilgaiaCloneMonsterId = 381;
    /// <summary>Retail monster ID range (<c>411..418</c>) for Drifter Doppelgangers (<c>SCUS_972.03 0x00248C90</c>).</summary>
    public const int DoppelgangerFirstMonsterId = 411, DoppelgangerLastMonsterId = 418;
    /// <summary>Retail Nebiros formation (<c>107</c>) and Humpty &amp; Dumpty formation (<c>311</c>).</summary>
    public const int NebirosFormationId = 107, HumptyDumptyFormationId = 311;
    /// <summary>Retail monster IDs referenced by <c>SCUS_972.03 0x00249238</c>/<c>0x0024A7A4</c>/<c>0x0024A940</c>.</summary>
    public const int VirsagoMonsterId = 44, DecarabiaMonsterId = 199, DantalionMonsterId = 200, TiamatMonsterId = 309, LeehaltProphetMonsterId = 323, DisasterLuckMonsterId = 431;
    /// <summary>Retail boss formation IDs with round-start (<c>0x00248ED0</c>), cover/intercept (<c>0x00249170</c>), end-of-round (<c>0x0024A05C</c>/<c>0x0024A360</c>), or on-death (<c>0x0024A940</c>) hooks.</summary>
    public const int GoldrakeFormationId = 36, MonoEyeTitanFormationId = 59, HectoEyeTitanFormationId = 60, AsgardSoloFormationId = 61,
        AsgardMelodyFormationId = 66, HumbabaFormationId = 85, ChameleonManFormationId = 86, LombardiaFormationId = 88, SadasFormationId = 89,
        LeehaltMelodyMalikFormationId = 90, EphremZeinFormationId = 91, LuranaireZeinFormationId = 92, ZavergaZeinFormationId = 93,
        MalikMelodyFormationId = 97, OseFormationId = 98, NegaFilgaiaHalvesFormationId = 119, NegaFilgaiaCoreFormationId = 121,
        NegaFilgaiaServantsFormationId = 126, NegaFilgaiaMessengersFormationId = 127, NegaFilgaiaFinalFormationId = 128, NegaFilgaiaFinalMonsterId = 389,
        SiegfriedStoryFormationId = 1101;
    /// <summary>Retail <c>F#121</c> Nega Filgaia core monster/telegraph (<c>0x0024A05C</c>) and <c>F#91</c> Ephrem Zein guaranteed drop (<c>0x0024B148</c>).</summary>
    public const int NegaFilgaiaCoreMonsterId = 380, NegaFilgaiaCoreExposedActionId = 508, DragonIdolItemId = 134, BoneItemId = 153;
    /// <summary>Number of completed battle rounds matching <c>SCUS_972.03 0x005BECE8</c> (current 1-based round is <c>BattleRoundCount + 1</c>).</summary>
    public int BattleRoundCount { get; private set; }
    /// <summary>Retail action ID of the last boss cover/intercept (<c>681..684</c> from <c>0x00249170</c>), or -1.</summary>
    public int LastBossInterceptActionId { get; private set; } = -1;
    /// <summary>Display name of the last boss cover/intercept action, or empty.</summary>
    public string LastBossInterceptActionName { get; private set; } = "";
    /// <summary>Original enemy target index before the last boss cover/intercept, or -1.</summary>
    public int LastBossInterceptOriginalEnemyIndex { get; private set; } = -1;
    /// <summary>Redirected enemy target index after the last boss cover/intercept, or -1.</summary>
    public int LastBossInterceptRedirectedEnemyIndex { get; private set; } = -1;
    private readonly List<int> _lastTiamatDisasterActionIds = [];
    /// <summary>Retail <c>Final Disaster</c> action IDs (<c>#572..#578</c>) unleashed by <c>M#309 Tiamat</c> on its most recent slot-7 turn.</summary>
    public IReadOnlyList<int> LastTiamatDisasterActionIds => _lastTiamatDisasterActionIds;
    private readonly HashSet<int> _processedDeadEnemies = [];
    private readonly List<Wild3BossDeathEffect> _pendingBossDeathEffects = [];
    private int _guaranteedBossDropItemId = -1;

    /// <summary>Drains pending retail on-enemy-death boss effects (e.g. <c>F#128 Nega Filgaia</c> elemental orb unseals).</summary>
    public IReadOnlyList<Wild3BossDeathEffect> DrainBossDeathEffects()
    {
        if (_pendingBossDeathEffects.Count == 0) return [];
        var copy = _pendingBossDeathEffects.ToArray();
        _pendingBossDeathEffects.Clear();
        return copy;
    }

    private void ClearLastBossIntercept()
    {
        LastBossInterceptActionId = -1;
        LastBossInterceptActionName = "";
        LastBossInterceptOriginalEnemyIndex = -1;
        LastBossInterceptRedirectedEnemyIndex = -1;
    }
    /// <summary>True while any living Gremlin (<c>#122</c>) jams party ARM commands (<c>SCUS_972.03 0x00198AE0</c>, <c>BattleCommandNotices[5]</c>).</summary>
    public bool IsArmJammed
    {
        get
        {
            foreach (Wild3Enemy e in Enemies) if (e.Alive && e.MonsterId == GremlinMonsterId) return true;
            return false;
        }
    }
    /// <summary>True when <paramref name="actor"/> is afflicted with <see cref="Wild3Status.Misery"/> (<c>SCUS_972.03 0x00222750..0x0022277C</c>, <c>BattleCommandNotices[2]</c> <c>"Heartbroken..."</c>), sealing both Force and Arcana/Enemy Power.</summary>
    public static bool IsHeartbroken(Wild3PartyMember actor) => actor.Status.HasFlag(Wild3Status.Misery);

    /// <summary>True while any living Leprechaun (<c>#121</c>) seals Arcana &amp; Enemy Power (<c>SCUS_972.03 0x00198BA0</c>, <c>BattleCommandNotices[3]/[4]</c>).</summary>
    public bool IsArcanaSealedByEnemy
    {
        get
        {
            foreach (Wild3Enemy e in Enemies) if (e.Alive && e.MonsterId == LeprechaunMonsterId) return true;
            return false;
        }
    }
    /// <summary>True when Arcana/Enemy Power is sealed either by <c>Anti-Arcana Zone</c> or a living Leprechaun (<c>#121</c>).</summary>
    public bool IsArcanaSealed => ActiveFieldZone == Wild3BattleFieldZone.AntiArcanaZone || IsArcanaSealedByEnemy;
    /// <summary>True for retail Formation <c>81</c> (<c>Buer</c>, <c>SCUS_972.03 0x0024A2C0</c> -> <c>BattleCombatMessages[56]</c>).</summary>
    public bool IsBuerEntranceLightEncounter => FormationId == BuerFormationId;
    /// <summary>True when the most recent enemy turn executed a <c>Flags0 &amp; 0x40</c> non-damaging telegraph/idle action.</summary>
    public bool LastEnemyMessageOnly { get; private set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> <c>ActionSlot +0x1C</c> animation track ID (<c>11..17</c> -&gt; <c>sub[15 + AnimId * 2]</c>, <c>SCUS_972.03 0x001FA2F8</c>) for the most recent enemy action, or <c>-1</c>.</summary>
    public int LastEnemyActionAnimId { get; private set; } = -1;
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> <c>ActionSlot +0x16</c> attack approach mode (<c>SCUS_972.03 0x0014AE3C</c>: <c>0</c>=ranged/in-place, <c>1</c>=melee run-up, <c>2</c>=melee leap, <c>3</c>=special).</summary>
    public int LastEnemyActionApproachMode { get; private set; }
    /// <summary>Retail <c>BTL/BTLMON.BIN</c> <c>ActionSlot +0x22</c> multi-hit impact count (<c>1..7</c> across 77 multi-hit monster skills, <c>SCUS_972.03 0x0014AE80</c>).</summary>
    public int LastEnemyActionHitCount { get; private set; } = 1;

    /// <summary>Resolves the matching retail <c>BTL/BTLMON.BIN</c> <see cref="Wild3MonsterAiRule"/> for <paramref name="actor"/> by slot index or action ID.</summary>
    public static Wild3MonsterAiRule? ResolveEnemyActionRule(Wild3Enemy actor, int slotIndex, int actionId)
    {
        if (slotIndex >= 0)
        {
            for (int i = 0; i < actor.AiRules.Count; i++)
                if (actor.AiRules[i].SlotIndex == slotIndex && (actionId < 0 || actor.AiRules[i].ActionId == actionId))
                    return actor.AiRules[i];
        }
        if (actionId > 0)
        {
            for (int i = 0; i < actor.AiRules.Count; i++)
                if (actor.AiRules[i].ActionId == actionId)
                    return actor.AiRules[i];
        }
        return null;
    }
    /// <summary>True when <c>SF = 34</c> (<c>#466 Kirlian Buster</c>, <c>0x0020F5B4</c>) reduced a party member's effective Max HP.</summary>
    public bool LastKirlianBusterTriggered { get; private set; }
    /// <summary>Number of enemies combined by <c>SF = 30</c> (<c>#503 Combine Together</c>, <c>0x0020F180</c>) on the most recent turn.</summary>
    public int LastCombinedEnemyCount { get; private set; }
    /// <summary>HP healed on a party member by <c>SF = 26</c> (<c>#380 Go Gob-to-Gob!</c>, <c>0x00211AA0</c>) when target HP was below attacker HP.</summary>
    public int LastEqualizedTargetHealedHp { get; private set; }
    private int _vitalizerCount;
    private int _tatzelwurmDamageTaken;
    // SCUS_972.03 0x002481DC..0x0024826C: tracks whether a party member Guarded or used normal Attack/Shoot on F#34 Tatzelwurm (slot 4).
    private bool _tatzelwurmPartyGuardOrBasicAttack;

    /// <summary>
    /// Retail elemental field zone check (<c>SCUS_972.03 0x00201DC0..0x002020FC</c>): returns <c>+1</c> when
    /// <paramref name="element"/> matches the active elemental zone (<c>2.0x</c> damage at <c>0x002137B8</c>),
    /// <c>-1</c> when opposing (<c>Fire&lt;-&gt;Ice</c>, <c>Wind&lt;-&gt;Earth</c>, <c>Water&lt;-&gt;Thunder</c>, <c>Light&lt;-&gt;Dark</c>,
    /// <c>0.25x</c> damage at <c>0x002137CC</c>), or <c>0</c> otherwise.
    /// </summary>
    public static int RetailElementalZoneRelation(Wild3BattleFieldZone zone, Wild3Element element) => (zone, element) switch
    {
        (Wild3BattleFieldZone.FlamingZone, Wild3Element.Fire)
            or (Wild3BattleFieldZone.FreezingZone, Wild3Element.Ice)
            or (Wild3BattleFieldZone.WaterZone, Wild3Element.Water)
            or (Wild3BattleFieldZone.ThunderZone, Wild3Element.Thunder) => 1,
        (Wild3BattleFieldZone.FlamingZone, Wild3Element.Ice)
            or (Wild3BattleFieldZone.FreezingZone, Wild3Element.Fire)
            or (Wild3BattleFieldZone.WaterZone, Wild3Element.Thunder)
            or (Wild3BattleFieldZone.ThunderZone, Wild3Element.Water) => -1,
        _ => 0,
    };

    private int ApplyElementalZoneMultiplier(int damage, Wild3Element element)
    {
        if (damage <= 0 || element == Wild3Element.None) return damage;
        return RetailElementalZoneRelation(ActiveFieldZone, element) switch
        {
            1 => damage * 2,
            -1 => Math.Max(1, damage / 4),
            _ => damage,
        };
    }

    private static Wild3BattleFieldZone ResolveFieldZoneForAction(Wild3ActionRecord? rec, int actionId, Wild3Element element)
    {
        // SCUS_972.03 0x0020F780: ActionTable +0x30 ZoneId drives battle field zones directly from disc data.
        if (rec is { ZoneId: > 0 })
        {
            return rec.Value.ZoneId switch
            {
                1 => Wild3BattleFieldZone.FreezingZone,
                4 => Wild3BattleFieldZone.WaterZone,
                5 => Wild3BattleFieldZone.ThunderZone,
                8 => Wild3BattleFieldZone.DefenseField,
                9 => Wild3BattleFieldZone.ResistanceField,
                10 => Wild3BattleFieldZone.HasteField,
                11 => Wild3BattleFieldZone.ContaminatedCrust,
                12 => Wild3BattleFieldZone.AntiArcanaZone,
                13 => Wild3BattleFieldZone.Darkness,
                _ => Wild3BattleFieldZone.None,
            };
        }
        return actionId switch
        {
            365 => Wild3BattleFieldZone.WaterZone,
            366 => Wild3BattleFieldZone.FlamingZone,
            367 => Wild3BattleFieldZone.FreezingZone,
            404 => Wild3BattleFieldZone.AntiArcanaZone,
            452 => Wild3BattleFieldZone.ContaminatedCrust,
            497 => Wild3BattleFieldZone.DefenseField,
            498 => Wild3BattleFieldZone.ResistanceField,
            499 => Wild3BattleFieldZone.HasteField,
            621 => Wild3BattleFieldZone.ThunderZone,
            _ => element switch
            {
                Wild3Element.Water => Wild3BattleFieldZone.WaterZone,
                Wild3Element.Fire => Wild3BattleFieldZone.FlamingZone,
                Wild3Element.Ice => Wild3BattleFieldZone.FreezingZone,
                Wild3Element.Thunder => Wild3BattleFieldZone.ThunderZone,
                _ => Wild3BattleFieldZone.None,
            },
        };
    }

    private void ActivateFieldZone(Wild3BattleFieldZone zone)
    {
        // SCUS_972.03 0x0020F72C..0x0020F79C: if a field zone is already active (0x58E8B0 & 1), new Flags1&0x20 zone activation fails.
        if (zone == Wild3BattleFieldZone.None || ActiveFieldZone != Wild3BattleFieldZone.None) return;
        ActiveFieldZone = zone;
        BattleFlagBit0Set = true;
        FieldZoneTurnsRemaining = 4; // SCUS_972.03 0x001FD580..0x001FD590: 0x58E8B4 = 4
        LastEnemyActivatedZone = zone;
        Wild3Element zoneElem = zone switch
        {
            Wild3BattleFieldZone.FlamingZone => Wild3Element.Fire,
            Wild3BattleFieldZone.FreezingZone => Wild3Element.Ice,
            Wild3BattleFieldZone.WaterZone => Wild3Element.Water,
            Wild3BattleFieldZone.ThunderZone => Wild3Element.Thunder,
            _ => Wild3Element.None,
        };
        // SCUS_972.03 0x001FD540..0x001FD660: ActivateFieldZone only triggers enemy Active50/Active100 boosts
        // for elemental zones (zoneId < 8), copying 0x58E8B4 (4 turns) directly into Active50/Active100 timers.
        if (zoneElem != Wild3Element.None)
        {
            foreach (Wild3Enemy ally in Enemies)
            {
                if (!ally.Alive) continue;
                Wild3Affinity aff = ally.AffinityOf(zoneElem);
                if (aff == Wild3Affinity.Active100) ally.ActiveBoostTurns100 = FieldZoneTurnsRemaining;
                else if (aff == Wild3Affinity.Active50) ally.ActiveBoostTurns50 = FieldZoneTurnsRemaining;
            }
        }
    }

    private void ClearLastEnemyTurnEffects()
    {
        LastEnemyFled = false;
        LastEnemyStolenItemId = -1;
        LastEnemyStolenGella = 0;
        LastEnemyDrainedExp = 0;
        LastEnemyDrainedFp = 0;
        LastEnemyCanceledTurn = false;
        LastEnemyHealedHp = 0;
        LastEnemyAllyTargetIndex = -1;
        LastEnemyAppliedBuffBits = 0;
        LastEnemyAppliedDebuffBits = 0;
        LastEnemyErasedPartyBuffs = false;
        LastEnemyInflictedStatus = Wild3Status.None;
        LastEnemyShiftedWeakness = Wild3Element.None;
        LastEnemyGainedResistance = Wild3Element.None;
        LastEnemyActivatedZone = Wild3BattleFieldZone.None;
        LastNegaFilgaiaElementGroup = -1;
        LastFortressRestricted = false;
        LastEnemyMessageOnly = false;
        LastEnemyActionAnimId = -1;
        LastEnemyActionApproachMode = 0;
        LastEnemyActionHitCount = 1;
        LastKirlianBusterTriggered = false;
        LastCombinedEnemyCount = 0;
        LastEqualizedTargetHealedHp = 0;
        LastEnemyEjectedParty = false;
        LastArcanaDisasterHitCount = 0;
        LastEnemyFriendlyFireDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        LastEnemyCuredPartyStatus = Wild3Status.None;
        LastEnemyDeathReactionName = "";
        LastEnemyDeathDrainedExp = 0;
    }
    public Wild3Affinity LastElementalAffinity { get; private set; } = Wild3Affinity.Normal;
    /// <summary>Retail action ID selected by the most recent <see cref="EnemyTakeTurn"/> (-1 if none).</summary>
    public int LastEnemyActionId { get; private set; } = -1;
    /// <summary>Retail skill name selected by the most recent <see cref="EnemyTakeTurn"/> (empty if none).</summary>
    public string LastEnemyActionName { get; private set; } = "";
    /// <summary>Retail action ID triggered by an enemy counter-attack (<c>SCUS_972.03 0x0021C190</c>), or -1.</summary>
    public int LastEnemyCounterActionId { get; private set; } = -1;
    /// <summary>Retail skill name triggered by the most recent enemy counter-attack (empty if none).</summary>
    public string LastEnemyCounterActionName { get; private set; } = "";
    /// <summary>Damage dealt by the most recent enemy counter-attack.</summary>
    public int LastEnemyCounterDamage { get; private set; }
    /// <summary>Enemy index that fired the most recent retail counter-attack, or -1.</summary>
    public int LastEnemyCounterEnemyIndex { get; private set; } = -1;
    /// <summary>Party member index targeted by the most recent retail counter-attack, or -1.</summary>
    public int LastEnemyCounterTargetIndex { get; private set; } = -1;
    /// <summary>Enemy index that most recently transitioned <c>BTLMON.BIN</c> forms (<c>SCUS_972.03 0x00243940</c>), or -1.</summary>
    public int LastTransformedEnemyIndex { get; private set; } = -1;
    /// <summary>New active form index (0..3) from the most recent multi-form transition, or -1.</summary>
    public int LastTransformedFormIndex { get; private set; } = -1;
    /// <summary>True when the most recent party attack/Arcana dealt 0 damage due to retail <c>BTLMON.BIN +0xA8</c> Physical or Magic Immunity (<c>0x00204B64 / 0x0020CDD4</c>).</summary>
    public bool LastAttackNullifiedByTrait { get; private set; }
    /// <summary>True when the most recent critical ARM Shoot triggered retail 3/32 Critical Instant-KO (<c>SCUS_972.03 0x00213FB8..0x0021414C</c>).</summary>
    public bool LastAttackCriticalInstantKo { get; private set; }
    /// <summary>Positive HP lost by the attacker when a <c>DrainsHp</c> attack hit an Undead (<c>+0xA8 &amp; 0x20</c>) enemy (<c>SCUS_972.03 0x00213E5C..0x00213EE8</c>).</summary>
    public int LastDrainBackfireDamage { get; private set; }
    /// <summary>Human-readable notice from the most recent <c>SCUS_972.03 0x00245370</c> boss gimmick trigger, or empty.</summary>
    public string LastBossGimmickNotice { get; private set; } = "";
    /// <summary>Enemy index associated with <see cref="LastBossGimmickNotice"/>, or -1.</summary>
    public int LastBossGimmickEnemyIndex { get; private set; } = -1;
    /// <summary>Clears the most recent boss gimmick notice after UI presentation.</summary>
    public void ClearLastBossGimmick() { LastBossGimmickNotice = ""; LastBossGimmickEnemyIndex = -1; }
    private void RecordBossGimmick(int enemyIndex, string notice)
    {
        LastBossGimmickEnemyIndex = enemyIndex;
        LastBossGimmickNotice = notice;
        _log.Add(notice);
    }
    private readonly int[] _battleCounters = new int[16];
    private readonly Wild3Catalog? _catalog;
    private bool _inEnemyCounter;
    private int _lastEnemySlotIndex = -1;
    private bool _siegfriedTeardropSealed;
    private static readonly Wild3Element[] AllRetailElements =
    [
        Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind,
        Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark,
    ];
    private static Wild3Element OppositeRetailElement(Wild3Element element) => element switch
    {
        Wild3Element.Fire => Wild3Element.Ice,
        Wild3Element.Ice => Wild3Element.Fire,
        Wild3Element.Earth => Wild3Element.Wind,
        Wild3Element.Wind => Wild3Element.Earth,
        Wild3Element.Water => Wild3Element.Thunder,
        Wild3Element.Thunder => Wild3Element.Water,
        Wild3Element.Light => Wild3Element.Dark,
        Wild3Element.Dark => Wild3Element.Light,
        _ => Wild3Element.None,
    };
    private static void EscalateNegaFilgaiaElement(Wild3Enemy target, Wild3Element elem, bool allowAbsorb)
    {
        if (elem == Wild3Element.None) return;
        Wild3Affinity cur = target.AffinityOf(elem);
        Wild3Affinity next = cur switch
        {
            Wild3Affinity.Weak => Wild3Affinity.Normal,
            Wild3Affinity.Normal => Wild3Affinity.Resist,
            Wild3Affinity.Resist => Wild3Affinity.Null,
            Wild3Affinity.Null when allowAbsorb => Wild3Affinity.Absorb,
            _ => cur,
        };
        if (next != cur)
        {
            target.SetElementAffinity(elem, next);
            if (cur == Wild3Affinity.Weak && target.WeakElement == elem)
                target.WeakElement = Wild3Element.None;
        }
    }

    /// <summary>Retail battle AI flag bit 0 evaluated by <see cref="Wild3MonsterAiCondition.BattleFlagBit0Clear"/>.</summary>
    public bool BattleFlagBit0Set { get; set; }

    /// <summary>Reads retail battle AI counter <paramref name="index"/> (0..15) used by conditions 17..20.</summary>
    public int GetBattleCounter(int index) => index >= 0 && index < _battleCounters.Length ? _battleCounters[index] : 0;

    /// <summary>Writes retail battle AI counter <paramref name="index"/> (0..15).</summary>
    public void SetBattleCounter(int index, int value)
    {
        if (index >= 0 && index < _battleCounters.Length) _battleCounters[index] = value;
    }

    /// <summary>Increments retail battle AI counter <paramref name="index"/> (0..15) and returns its new value.</summary>
    public int IncrementBattleCounter(int index) =>
        index >= 0 && index < _battleCounters.Length ? ++_battleCounters[index] : 0;

    /// <summary>
    /// Maps <see cref="Wild3Element"/> to its retail <c>SCUS_972.03</c> element index (<c>0..7</c>:
    /// Fire, Ice, Earth, Wind, Water, Thunder, Light, Dark; <c>0x002E3538</c> / <c>0x002EF1B0</c>), or <c>-1</c>.
    /// </summary>
    public static int RetailElementIndex(Wild3Element element) => element switch
    {
        Wild3Element.Fire => 0,
        Wild3Element.Ice => 1,
        Wild3Element.Earth => 2,
        Wild3Element.Wind => 3,
        Wild3Element.Water => 4,
        Wild3Element.Thunder => 5,
        Wild3Element.Light => 6,
        Wild3Element.Dark => 7,
        _ => -1,
    };

    /// <summary>
    /// Returns the retail elemental choices available to <paramref name="memberIndex"/> for <c>#57 Weaken</c>
    /// and <c>#66 Attachment</c> (<c>SCUS_972.03 0x001E8460..0x001E8510</c> &amp; <c>0x002EF1B0</c> byte 2):
    /// scans the caster's 3 equipped Medium slots (<c>0..2</c>) and 4 Arcana per Medium in slot order,
    /// collecting every elemental Arcana element (e.g. Gorg=Earth, Schturdark=Water/Ice, Moor Gault=Fire,
    /// Fengalon=Wind/Thunder, Flash=Light, Luceid=Dark). Returns empty when no elemental Medium is equipped.
    /// </summary>
    public IReadOnlyList<Wild3Element> GetAvailableArcanaElements(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return [];
        Wild3PartyMember actor = World.Party[memberIndex];
        var result = new List<Wild3Element>(8);
        for (int slot = 0; slot < 3; slot++)
        {
            int medId = actor.GetMediumSlot(slot);
            if (medId < 0) continue;
            IReadOnlyList<Wild3ArcanaSpell> spells = Wild3Catalog.ResolveMediumArcana(medId);
            for (int i = 0; i < spells.Count; i++)
            {
                Wild3Element el = spells[i].Element;
                if (el != Wild3Element.None) result.Add(el);
            }
        }
        return result;
    }

    /// <summary>
    /// True when <paramref name="memberIndex"/> has at least one elemental Arcana equipped and may therefore
    /// select <c>#57 Weaken</c> or <c>#66 Attachment</c> in the battle Arcana menu (<c>SCUS_972.03 0x001E8658..0x001E867C</c>).
    /// </summary>
    public bool CanUseElementalSelectorArcana(int memberIndex) => GetAvailableArcanaElements(memberIndex).Count > 0;

    /// <summary>
    /// Applies retail battle-start formation overrides from <c>SCUS_972.03 0x00240E30..0x00243760</c>
    /// (initial boss forms, saved base stats in <c>BattleCounter[0..3]</c>, temporary 999/300 stat barriers,
    /// <c>F#42</c> Raftina Weaken immunity, <c>F#122</c> 4-body elemental clone pairs, drop/steal overrides,
    /// <c>F#313</c> Darkness zone, and <c>F#1100..1102</c> Flag[1944] + story forms).
    /// </summary>
    private void ApplyRetailFormationBattleStartInit()
    {
        // 0x0024206C..0x002420A8: F#313 Gespenst opens shrouded in Zone 13 Darkness (-0x1750 |= 1, -0x174E = 13, -0x174C = 10000);
        // intentionally NOT re-applied by #56 Reset so Reset lifts Darkness (0x0015CD34).
        if (FormationId == 313 && Enemies.Count > 0)
        {
            BattleFlagBit0Set = true;
            ActiveFieldZone = Wild3BattleFieldZone.Darkness;
            FieldZoneTurnsRemaining = 10000;
        }
        if (FormationId is 1100 or SiegfriedStoryFormationId or 1102)
            World.SetFlagSafe(1944, 1);
        ApplyRetailFormationCombatantInit();
    }

    private void ApplyRetailFormationCombatantInit()
    {
        void ShiftStartForm(int enemyIndex, int formIndex)
        {
            if (enemyIndex >= 0 && enemyIndex < Enemies.Count && Enemies[enemyIndex].Forms.Count > formIndex)
                Enemies[enemyIndex].TransformToForm(formIndex, _catalog, refillHp: true);
        }

        switch (FormationId)
        {
            // 0x0024170C..0x00241754: F#36 Goldrake starts at 999,999 HP/MaxHP and sets Form 1 MaxHP=1, EVA=9999.
            case GoldrakeFormationId when Enemies.Count > 0:
                Enemies[0].SetMaxHp(999999, refillHp: true);
                if (Enemies[0].Forms.Count >= 2)
                    Enemies[0].OverrideFormStats(1, static f => f with { MaxHp = 1, Eva = 9999 });
                break;

            // 0x00241758: F#37 Goldrake opens in Form 2.
            case 37:
                ShiftStartForm(0, 2);
                break;

            // 0x00241768: F#42 Raftina clears Enemy[0].WeakenRate (+0x6E) to 0 (player Weaken fails; reflected F#42 Weaken bypasses WeakenRate).
            case 42 when Enemies.Count > 0:
                Enemies[0].WeakenRate = 0;
                break;

            // 0x00241840..0x00241878: F#49 Trask saves base DEF in BattleCounter[1] and raises shell DEF to 999.
            case 49 when Enemies.Count > 0:
                SetBattleCounter(1, Enemies[0].Defense);
                Enemies[0].SetBaseStats(defense: 999);
                break;

            // 0x0024187C..0x0024189C: F#57 Jasna / Vendidurt / Wisrapt open in Form 1.
            case 57:
                ShiftStartForm(0, 1);
                ShiftStartForm(1, 1);
                ShiftStartForm(2, 1);
                break;

            // 0x00241934..0x00241994: F#66 Asgard + Melody switches Melody (slot 1) to Form 1.
            case AsgardMelodyFormationId:
                ShiftStartForm(1, 1);
                break;

            // 0x00241A60: F#312 Asgard + Robed Woman switches Asgard (slot 0) to Form 1 (2600 HP).
            case 312:
                ShiftStartForm(0, 1);
                break;

            // 0x00241A70..0x00241B18: F#71 Asgard + Janus saves base RFX/DEF/MGR in BattleCounter[1..3] and sets RFX=999, DEF=300, MGR=300.
            case 71 when Enemies.Count > 0:
                SetBattleCounter(1, Enemies[0].Reflex);
                SetBattleCounter(2, Enemies[0].Defense);
                SetBattleCounter(3, Enemies[0].MagicDefense);
                Enemies[0].SetBaseStats(defense: 300, magicDefense: 300, reflex: 999);
                break;

            // 0x00241C14..0x00241C50 & 0x00241F70..0x00241FAC: F#53 Slickster, F#78 Malik, F#97 Malik+Melody save Enemy[0] base EVA in BattleCounter[3] and set EVA=999.
            case 53 or 78 or MalikMelodyFormationId when Enemies.Count > 0:
                SetBattleCounter(3, Enemies[0].Eva);
                Enemies[0].SetBaseStats(eva: 999);
                break;

            // 0x00241E7C..0x00241EA4: F#81 Buer forces Form 0 drop to Item #26 (Duplicator) at 100%.
            case BuerFormationId when Enemies.Count > 0:
                Enemies[0].DropItemId = 26;
                Enemies[0].DropRate = 100;
                break;

            // 0x00241EE4..0x00241F24: F#90 Leehalt+Melody+Malik saves Malik (slot 2) base EVA in BattleCounter[3] and sets EVA=999.
            case 90 when Enemies.Count >= 3:
                SetBattleCounter(3, Enemies[2].Eva);
                Enemies[2].SetBaseStats(eva: 999);
                break;

            // 0x00241F50..0x00241F64: F#92 Luranaire Zein x3 zeroes DropRate on clones 1 & 2 so only Enemy[0] drops #96 Booster Kit.
            case 92:
                if (Enemies.Count > 1) Enemies[1].DropRate = 0;
                if (Enemies.Count > 2) Enemies[2].DropRate = 0;
                break;

            // 0x00242050..0x00242058: F#102 Siegfried patches StealItemId to #140 (Teardrop).
            case 102 when Enemies.Count > 0:
                Enemies[0].StealItemId = 140;
                break;

            // 0x0024205C: F#118 Beatrice opens in Form 1 (18,000 HP).
            case 118:
                ShiftStartForm(0, 1);
                break;

            // 0x002421C8..0x002421E8: F#150 Black Box guarantees DropRate=100% (#97 EX File Key) on V[106] == 99.
            case Wild3World.BlackBoxFormationId when Enemies.Count > 0:
                if (Wild3World.BlackBoxEncountersRegister < World.ScriptRegisters.Count
                    && World.ScriptRegisters[Wild3World.BlackBoxEncountersRegister] == 99)
                    Enemies[0].DropRate = 100;
                break;

            // 0x002421EC..0x002421F8: F#1096 Adult Mag ambush guarantees Enemy[0] DropRate=100% (#164 Adventure 10).
            case 1096 when Enemies.Count > 0:
                Enemies[0].DropRate = 100;
                break;

            // 0x002421FC: F#296 Vacuumon opens in Form 1 (600 HP, 100% #139 Dragon Fossil).
            case 296:
                ShiftStartForm(0, 1);
                break;

            // 0x002428C0..0x002429DC: F#122 Nega Filgaia 4-body clones start with distinct Weak/Null element pairs.
            case 122 when Enemies.Count >= 4:
                Enemies[0].SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                Enemies[0].SetElementAffinity(Wild3Element.Ice, Wild3Affinity.Null);
                Enemies[1].SetElementAffinity(Wild3Element.Water, Wild3Affinity.Weak);
                Enemies[1].SetElementAffinity(Wild3Element.Thunder, Wild3Affinity.Null);
                Enemies[2].SetElementAffinity(Wild3Element.Earth, Wild3Affinity.Weak);
                Enemies[2].SetElementAffinity(Wild3Element.Wind, Wild3Affinity.Null);
                Enemies[3].SetElementAffinity(Wild3Element.Light, Wild3Affinity.Weak);
                Enemies[3].SetElementAffinity(Wild3Element.Dark, Wild3Affinity.Null);
                break;

            // 0x002429E0: F#123 Nega Filgaia 2-body switches slot 1 to Form 1 (InnateReflect).
            case 123:
                ShiftStartForm(1, 1);
                break;

            // 0x002429F0: F#126 Nega Filgaia + 2 Spirit Servants switches slot 2 to Form 1 (MagicImmune).
            case NegaFilgaiaServantsFormationId:
                ShiftStartForm(2, 1);
                break;

            // 0x00243400..0x00243598 & 0x0024777C..0x00247AB4: F#128 Final Boss Nega Filgaia saves base RFX/MGR/DEF/MAG in BattleCounter[0..3];
            // while Vanda/Krukmer/Matricaria/Oricoflagamus are active, sealed stats are 999 (0x3E7) and all 8 elements are Normal (each orb's death at 0x0024AEE0..0x0024B058 restores the saved stat and exposes Weak 0x01 on its element pair).
            case NegaFilgaiaFinalFormationId when Enemies.Count >= 5:
            {
                Wild3Enemy nf = Enemies[0];
                SetBattleCounter(0, nf.Reflex);
                SetBattleCounter(1, nf.MagicDefense);
                SetBattleCounter(2, nf.Defense);
                SetBattleCounter(3, nf.Magic);
                nf.SetBaseStats(defense: 999, magic: 999, magicDefense: 999, reflex: 999);
                foreach (Wild3Element el in AllRetailElements)
                    nf.SetElementAffinity(el, Wild3Affinity.Normal);
                break;
            }

            // 0x0024359C..0x002435F8 & 0x0024A770..0x0024A79C: F#1100/1101/1102 set Flag[1944], shift story forms (slot 1 for 1100; slots 0 & 1 for 1101/1102),
            // and F#1101 Siegfried begins with scripted invulnerability (bit 0x04) until end of round 4.
            case 1100:
                ShiftStartForm(1, 1);
                break;
            case SiegfriedStoryFormationId or 1102:
                ShiftStartForm(0, 1);
                ShiftStartForm(1, 1);
                if (FormationId == SiegfriedStoryFormationId && Enemies.Count > 0)
                    Enemies[0].ScriptedInvulnerable = true;
                break;
        }
    }

    private void ClearLastEnemyCounter()
    {
        LastEnemyCounterActionId = -1;
        LastEnemyCounterActionName = "";
        LastEnemyCounterDamage = 0;
        LastEnemyCounterEnemyIndex = -1;
        LastEnemyCounterTargetIndex = -1;
    }

    /// <summary>Retail battle action records read from <c>SCUS_972.03</c> (<c>0x00468950</c>), when supplied.</summary>
    public IReadOnlyList<Wild3ActionRecord> Actions { get; }

    /// <summary>Retail Guardian Medium percentage stat table from <c>SCUS_972.03</c> (<c>0x004DD5C0</c>), when supplied.</summary>
    public IReadOnlyList<Wild3MediumStatPercent> MediumStatBonuses { get; }

    private Wild3MediumBonus MediumBonus(Wild3PartyMember member) =>
        Wild3World.TotalMediumBonus(member, MediumStatBonuses.Count >= 12 ? MediumStatBonuses : null, World.RetailAwakenedMediumMask, World.IsMediumPowerUnlocked);

    /// <summary>Returns the retail action record for <paramref name="actionId"/>, or <c>null</c> when unavailable.</summary>
    public Wild3ActionRecord? GetActionRecord(int actionId) =>
        actionId >= 0 && actionId < Actions.Count ? Actions[actionId] : null;

    public Wild3Battle(int formationId, Wild3World world, IReadOnlyList<Wild3Enemy> enemies, int randomSeed = 0, bool? isBossBattle = null, Wild3EncounterInitiative initiative = Wild3EncounterInitiative.Normal, IReadOnlyList<Wild3ActionRecord>? actions = null, IReadOnlyList<Wild3MediumStatPercent>? mediumStatBonuses = null, Wild3Catalog? catalog = null, int chestTrapId = 0, int chestTrapRate = 0, Wild3FormationCombatMode formationCombatMode = Wild3FormationCombatMode.Foot, bool isLinearCorridorBattle = false)
    {
        FormationId = formationId;
        World = world;
        _enemies = [.. enemies];
        Actions = actions ?? [];
        MediumStatBonuses = mediumStatBonuses ?? (world.MediumStatBonuses.Count >= 12 ? world.MediumStatBonuses : []);
        _catalog = catalog;
        ChestTrapId = Math.Clamp(chestTrapId, 0, 11);
        ChestTrapRate = Math.Max(0, chestTrapRate);
        IsLinearCorridorBattle = isLinearCorridorBattle;
        if (formationCombatMode != Wild3FormationCombatMode.Foot)
        {
            IsSandcraftBattle = formationCombatMode == Wild3FormationCombatMode.Sandcraft;
            IsLombardiaBattle = formationCombatMode == Wild3FormationCombatMode.Lombardia;
            IsHorsebackBattle = formationCombatMode == Wild3FormationCombatMode.Horseback;
        }
        else
        {
            IsHorsebackBattle = world.ActiveTransport == Wild3Transport.Horse;
            IsSandcraftBattle = world.ActiveTransport == Wild3Transport.Sandcraft;
            IsLombardiaBattle = world.ActiveTransport == Wild3Transport.Lombardia;
        }
        SandcraftMaxAmmo = world.HasRetailSandcraftParts && world.SandcraftCannonBlt > 0 ? world.SandcraftCannonBlt : Math.Max(2, 2 + Math.Max(0, world.SandcraftCannonLevel) + (world.EquippedSandcraftCannon > 0 ? 1 : 0));
        SandcraftAmmo = SandcraftMaxAmmo;
        // SCUS_972.03 0x0016FA24..0x0016FA48: Lombardia battle missile capacity = EffectiveMigrantLevel (0x0018CEC0, 1..20).
        LombardiaMaxAmmo = Math.Clamp(world.EffectiveMigrantLevel, 1, Wild3World.MaxMigrantLevel);
        LombardiaAmmo = LombardiaMaxAmmo;
        // SCUS_972.03 0x0016F970..0x0016FA18: Slot 5 shared vehicle combatant loads Sandcraft (0x664CA8/0x664CB0) or Lombardia (0x664D58/0x664D60) HP/MaxHP.
        if (IsSandcraftBattle)
        {
            VehicleMaxHp = world.SandcraftMaxHp;
            VehicleHp = world.SandcraftHp;
        }
        else if (IsLombardiaBattle)
        {
            VehicleMaxHp = world.LombardiaMaxHp;
            VehicleHp = world.LombardiaHp;
        }
        _initialVehicleHp = VehicleHp;
        _initialInventory = world.SnapshotItemCounts();
        _initialGella = world.Gella;
        _initialPartyState = new (int, int, int, Wild3Status)[world.Party.Count];
        for (int i = 0; i < world.Party.Count; i++)
        {
            Wild3PartyMember pm = world.Party[i];
            _initialPartyState[i] = (pm.Hp, pm.Mp, pm.Bullets, pm.Status);
        }
        _initialEnemyState = new (int, int, int, int, int, int, int, int, Wild3ElementAffinities)[_enemies.Count];
        for (int i = 0; i < _enemies.Count; i++)
        {
            Wild3Enemy en = _enemies[i];
            _initialEnemyState[i] = (en.Hp, en.MaxHp, en.Attack, en.Defense, en.Magic, en.MagicDefense, en.Reflex, en.Eva, en.Affinities);
        }
        _random = new Random(randomSeed);
        _buffDurationRandom = new Random(unchecked(randomSeed * 1103515245 + 12345));
        bool detectedBoss = false;
        foreach (Wild3Enemy e in enemies)
            if ((e.ExpReward == 0 && e.GellaReward == 0 && e.MaxHp >= 1000) || e.MaxHp >= 999999) { detectedBoss = true; break; }
        IsBossBattle = isBossBattle ?? detectedBoss;
        // SCUS_972.03 0x0016DACC..0x0016DB38: Boss (formation[1]&1), Sandcraft/Lombardia/Horseback (0x58E340 & 0x8018),
        // and formations 1100..1102 (0x44C..0x44E) force encounter initiative 0x5BECE4 to Normal (0).
        if (IsBossBattle || IsSandcraftBattle || IsLombardiaBattle || IsHorsebackBattle || FormationId is 1100 or 1101 or 1102)
            initiative = Wild3EncounterInitiative.Normal;
        Initiative = initiative;
        _initialInitiative = initiative;
        // SCUS_972.03 0x001F7030..0x001F70F4 & 0x0016DB2C..0x0016DBC0: Surrounded (code 3) isolates ONE Drifter
        // lacking PS #53 Eagle Eye onto the battlefield ([victim, -1, -1, -1]), brings the other 3 as reinforcements
        // entering Turn 4 (0x001561F8..0x00156260 -> 0x00195A34), or restores the 4-Drifter roster at battle end (0x00234F10).
        int surroundedVictim = -1;
        if (initiative == Wild3EncounterInitiative.Surrounded && world.Party.Count >= 2)
        {
            var vulnerable = new List<int>(world.Party.Count);
            for (int i = 0; i < world.Party.Count; i++)
                if (world.IsPartyMemberInActiveSlots(i) && world.Party[i].Hp > 0 && world.GetEffectivePersonalSkillRank(world.Party[i], Wild3PersonalSkill.EagleEye) <= 0)
                    vulnerable.Add(i);
            if (vulnerable.Count > 0)
                surroundedVictim = vulnerable[_random.Next(vulnerable.Count)];
            else
            {
                for (int i = 0; i < world.Party.Count; i++)
                    if (world.IsPartyMemberInActiveSlots(i) && world.Party[i].Hp > 0) { surroundedVictim = i; break; }
            }
        }
        SurroundedVictimIndex = surroundedVictim;
        _initialSurroundedVictimIndex = surroundedVictim;
        foreach (Wild3PartyMember member in world.Party)
        {
            int startEffMax = EffectiveBattleMaxHp(member);
            if (member.Hp > startEffMax) member.Hp = startEffMax;
            // SCUS_972.03 0x0016F730..0x0016F754 (Foot/Horseback): starting FP = member.Level (no Preemptive/Ambush/FP Plus bonus).
            // SCUS_972.03 0x0016F988..0x0016FA28 (Sandcraft/Lombardia): starting FP = EffectiveMigrantLevel * 5.
            int startFp = (IsSandcraftBattle || IsLombardiaBattle)
                ? world.EffectiveMigrantLevel * 5
                : member.Level;
            member.Fp = Math.Clamp(startFp, 1, 100);
        }
        if (IsVehicleBattle)
            SyncVehicleFp(Math.Clamp(world.EffectiveMigrantLevel * 5, 1, 100));
        if (world.UnlockedExExtras.HasFlag(Wild3ExUnlock.MonsterEncyclopedia))
        {
            foreach (Wild3Enemy enemy in Enemies)
                if (enemy.MonsterId >= 0 && world.HasDefeatedMonster(enemy.MonsterId)) enemy.Analyzed = true;
        }
        // SCUS_972.03 0x0016FAB4..0x0016FCB8: apply BTLMON.BIN +0xAA..+0xBA timed start buffs (3..6 turns via 0x206A80) and +0xA8 bit 0 permanent InnateReflect.
        foreach (Wild3Enemy en in Enemies)
        {
            en.ApplyStartBuffs(_buffDurationRandom);
            if (en.HasInnateReflect) en.Reflecting = true;
        }
        // SCUS_972.03 0x001B6FC0..0x001B6FD4: encountering Black Box (F#150) records StageModule (0x664894) into V[107] (0x66B41C).
        if (FormationId == Wild3World.BlackBoxFormationId)
            World.RecordBlackBoxEncounterStage();
        ApplyRetailFormationBattleStartInit();
        RefreshPartySosGuardStates();
        EvaluateOutcome();
    }

    /// <summary>
    /// Executes a complete Wild Arms 3 battle round: resolves all queued party commands and all living enemy turns
    /// interleaved in authentic RFX turn order (<see cref="GetTurnOrder"/>), auto-retargeting fallen enemies and
    /// applying end-of-turn status ticks.
    /// </summary>
    public IReadOnlyList<string> ExecuteQueuedRound(IReadOnlyList<Wild3QueuedCommand> partyCommands, Wild3Catalog? catalog = null)
    {
        var roundLog = new List<string>();
        if (Outcome != Wild3BattleOutcome.Ongoing) return roundLog;
        _restorationUsedThisRound.Clear();
        _regenerationUsedThisRound.Clear();
        _canceledThisRound.Clear(); // SCUS_972.03 0x00208A58: sh $zero, +10828

        var queued = new Wild3QueuedCommand?[World.Party.Count];
        var roundAccelerated = new HashSet<int>();
        foreach (Wild3QueuedCommand cmd in partyCommands)
        {
            if (cmd.MemberIndex >= 0 && cmd.MemberIndex < queued.Length)
            {
                queued[cmd.MemberIndex] = cmd;
                if (cmd.Accelerated && cmd.Kind != Wild3BattleCommandKind.Accelerator
                    && TryResolvePartyMember(cmd.MemberIndex, out _, 25)
                    && _accelerated.Add(cmd.MemberIndex))
                {
                    roundAccelerated.Add(cmd.MemberIndex);
                }
            }
        }

        foreach (Wild3RoundStartBossEvent rs in ExecuteRoundStartBossMechanics())
        {
            string eName = rs.EnemyIndex >= 0 && rs.EnemyIndex < Enemies.Count ? Enemies[rs.EnemyIndex].Name : "Enemy";
            roundLog.Add($"{eName} used {rs.ActionName}!");
        }

        // SCUS_972.03 0x0014FF80 & 0x001516C8..0x001518EC: apply queued manual Guard (+0x2798 = 1) and run
        // round-start ARM reload + #51 Force Charge + #52 Life Charge for every Guarding Drifter (both manual 1 & #31 SOS Guard 2)
        // BEFORE any turn-order actor executes.
        foreach (Wild3RoundStartGuardEvent ge in ExecuteRoundStartGuardAndCharges(partyCommands))
        {
            if (ge.IsSosGuard && ge.MemberIndex >= 0 && ge.MemberIndex < World.Party.Count)
            {
                string mName = World.Party[ge.MemberIndex].Name;
                if (ge.ForceChargeFp > 0) roundLog.Add($"{mName} charged +{ge.ForceChargeFp} FP via Force Charge!");
                if (ge.LifeChargeHeal > 0) roundLog.Add($"{mName} recovered +{ge.LifeChargeHeal} HP via Life Charge!");
            }
        }

        LastReplayEchoCount = 0;
        _canceledPartyTurnsThisRound.Clear();
        _canceledEnemyTurnsThisRound.Clear();
        IReadOnlyList<Wild3TurnActor> order = GetTurnOrder();
        _activeRoundTurnOrder = order;
        bool chronosStartedThisRound = false;
        foreach (Wild3TurnActor turnActor in order)
        {
            if (Outcome != Wild3BattleOutcome.Ongoing) break;
            if (SystemChronosActive && (!turnActor.IsParty || turnActor.Index != SystemChronosCasterIndex)) continue;
            if (turnActor.IsParty)
            {
                if (!TryResolvePartyMember(turnActor.Index, out Wild3PartyMember actor)) continue;
                if (_canceledPartyTurnsThisRound.Remove(turnActor.Index))
                {
                    roundLog.Add($"{actor.Name}'s action was canceled!");
                    continue;
                }
                // SCUS_972.03 0x00154650..0x00154754: Sleep, Paralysis, Glass, and full Bronze (stage 5) skip the turn.
                if (!CanPartyMemberAct(turnActor.Index))
                {
                    string reason = (IsLombardiaBattle && LombardiaOverheatTurns > 0) ? "overheated"
                        : IsPartyFullyBronzed(turnActor.Index) ? "turned to bronze"
                        : actor.Status.HasFlag(Wild3Status.Glass) ? "turned to glass"
                        : actor.Status.HasFlag(Wild3Status.Paralysis) ? "paralyzed"
                        : "asleep";
                    roundLog.Add($"{actor.Name} is {reason} and cannot act!");
                    continue;
                }
                // SCUS_972.03 0x00157170 / 0x00153F80: Confused Drifters execute a random ally/enemy attack or Arcana.
                if (actor.Status.HasFlag(Wild3Status.Confusion))
                {
                    Wild3ConfusedTurnResult conf = ExecuteConfusedPartyTurn(turnActor.Index, catalog);
                    if (conf.Executed && conf.Summary.Length > 0) roundLog.Add(conf.Summary);
                    continue;
                }
                Wild3QueuedCommand cmd = queued[turnActor.Index]
                    ?? new Wild3QueuedCommand(turnActor.Index, Wild3BattleCommandKind.Attack, FirstLivingEnemyIndex());
                // SCUS_972.03 0x00157250..0x00157308: Exploder-armed (+0x279A) party member detonates on turn start unless Reloading at full ammo.
                if (TryDetonateArmedPartyExploder(turnActor.Index, cmd.Kind))
                {
                    roundLog.Add($"{actor.Name}'s fighting fury explodes! ({LastExploderBlastDamage} damage to allies)");
                    continue;
                }
                int enemyTarget = ResolveLivingEnemyTarget(cmd.TargetIndex);
                string skillLabel(string fallback) => catalog is not null ? catalog.ResolveSkillName(fallback) : fallback;
                if (cmd.Accelerated && cmd.Kind != Wild3BattleCommandKind.Accelerator && roundAccelerated.Contains(turnActor.Index))
                {
                    if (TryConsumeAcceleratorCost(turnActor.Index, 25))
                        roundLog.Add($"{actor.Name} activated {skillLabel("Accelerator")}!");
                }

                switch (cmd.Kind)
                {
                    case Wild3BattleCommandKind.Attack:
                    {
                        if (enemyTarget < 0) break;
                        if (IsArmJammed)
                        {
                            roundLog.Add($"{actor.Name}: The ARM is jammed!");
                        }
                        else if (actor.Bullets <= 0)
                        {
                            if (PartyReload(turnActor.Index))
                                roundLog.Add($"{actor.Name} reloaded {actor.ArmName}.");
                            else if (IsHorsebackBattle)
                                roundLog.Add($"{actor.Name}: Melee attacks are not possible from horseback!");
                        }
                        else
                        {
                            int dmg = PartyAttack(turnActor.Index, enemyTarget);
                            roundLog.Add($"{actor.Name} fired at {Enemies[enemyTarget].Name} for {dmg}!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.UnarmedAttack:
                    {
                        if (enemyTarget < 0) break;
                        if (IsArmJammed)
                            roundLog.Add($"{actor.Name}: The ARM is jammed!");
                        else if (IsHorsebackBattle)
                            roundLog.Add($"{actor.Name}: Melee attacks are not possible from horseback!");
                        else
                        {
                            int dmg = PartyUnarmedAttack(turnActor.Index, enemyTarget);
                            roundLog.Add($"{actor.Name} attacked {Enemies[enemyTarget].Name} for {dmg}!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.Guard:
                        PartyGuard(turnActor.Index);
                        roundLog.Add($"{actor.Name} took a defensive stance.");
                        break;
                    case Wild3BattleCommandKind.Reload:
                        if (PartyReload(turnActor.Index))
                            roundLog.Add($"{actor.Name} reloaded {actor.ArmName}.");
                        else if (IsArmJammed)
                            roundLog.Add($"{actor.Name}: The ARM is jammed!");
                        else if (IsHorsebackBattle)
                            roundLog.Add($"{actor.Name}: Melee attacks are not possible from horseback!");
                        break;
                    case Wild3BattleCommandKind.Focus:
                        if (PartyFocus(turnActor.Index))
                            roundLog.Add($"{actor.Name} focused Force (+35 FP).");
                        break;
                    case Wild3BattleCommandKind.Wait:
                        if (PartyWait(turnActor.Index))
                            roundLog.Add($"{actor.Name} waited to charge Force Points (+12 FP).");
                        break;
                    case Wild3BattleCommandKind.Arcana:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = PartyArcana(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : 25);
                        if (dmg > 0) roundLog.Add($"{actor.Name} cast {skillLabel("Arcana")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        break;
                    }
                    case Wild3BattleCommandKind.Gatling:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = cmd.GatlingTargets is { Count: > 0 }
                            ? PartyRetailGatlingTargets(turnActor.Index, cmd.GatlingTargets)
                            : PartyRetailGatling(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : null);
                        if (dmg > 0)
                        {
                            string suffix = LastFinestArtsTriggered ? " -> FINEST ARTS" : "";
                            roundLog.Add($"{actor.Name} unleashed {skillLabel("Gatling")}{suffix} for {dmg}!");
                        }
                        else
                        {
                            roundLog.Add(IsHeartbroken(actor) ? $"{actor.Name}: Heartbroken..." : (IsArmJammed && actor.Bullets > 0) ? $"{actor.Name}: The ARM is jammed!" : (IsHorsebackBattle && actor.Bullets <= 0 ? $"{actor.Name}: No bullets!" : $"{actor.Name}: Insufficient FP!"));
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.LockOn:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = PartyLockOn(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : 25);
                        if (dmg > 0) roundLog.Add($"{actor.Name} used {skillLabel("Lock On")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        else roundLog.Add(IsHeartbroken(actor) ? $"{actor.Name}: Heartbroken..." : IsArmJammed ? $"{actor.Name}: The ARM is jammed!" : (actor.Bullets <= 0 ? $"{actor.Name}: ARM not loaded!" : $"{actor.Name}: Insufficient FP!"));
                        break;
                    }
                    case Wild3BattleCommandKind.Extension:
                    {
                        IReadOnlyList<Wild3ArcanaSpell> spells = Wild3Catalog.ResolveMemberArcana(actor, World);
                        if (spells.Count > 0 && cmd.Param >= 0 && cmd.Param < spells.Count)
                        {
                            Wild3ArcanaSpell extSp = spells[cmd.Param];
                            if (cmd.ElementOverride != Wild3Element.None) extSp = extSp with { Element = cmd.ElementOverride };
                            Wild3ArcanaOutcome res = ExecuteArcanaSpell(turnActor.Index, extSp, enemyTarget, extension: true);
                            if (res.Succeeded) roundLog.Add(res.Summary);
                            if (LastBattleResetTriggered) return roundLog;
                        }
                        else
                        {
                            int dmg = PartyExtension(turnActor.Index, cmd.Param > 0 ? cmd.Param : ExtensionForceFpCost);
                            if (dmg > 0) roundLog.Add($"{actor.Name} cast {skillLabel("Extension")} for {dmg} total damage!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.Accelerator:
                    {
                        if (PartyAccelerator(turnActor.Index, cmd.Param > 0 ? cmd.Param : 25))
                            roundLog.Add($"{actor.Name} activated {skillLabel("Accelerator")}!");
                        else
                            roundLog.Add(IsHeartbroken(actor) ? $"{actor.Name}: Heartbroken..." : $"{actor.Name}: Insufficient FP!");
                        break;
                    }
                    case Wild3BattleCommandKind.FullGuard:
                    {
                        if (PartyFullGuard(turnActor.Index))
                            roundLog.Add($"{actor.Name} raised Full Guard!");
                        else
                            roundLog.Add(IsHeartbroken(actor) ? $"{actor.Name}: Heartbroken..." : $"{actor.Name}: Insufficient FP!");
                        break;
                    }
                    case Wild3BattleCommandKind.FinestArts:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = PartyFinestArts(turnActor.Index, enemyTarget);
                        if (dmg > 0) roundLog.Add($"{actor.Name} unleashed {skillLabel("Finest Arts")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        break;
                    }
                    case Wild3BattleCommandKind.Replay:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = PartyReplay(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : 50);
                        if (dmg > 0) roundLog.Add($"{actor.Name} fired {skillLabel("Replay")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        break;
                    }
                    case Wild3BattleCommandKind.Valiant:
                    {
                        if (enemyTarget < 0) break;
                        int dmg = PartyValiant(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : 50);
                        if (dmg > 0) roundLog.Add($"{actor.Name} used {skillLabel("Valiant")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        break;
                    }
                    case Wild3BattleCommandKind.Summon:
                    {
                        int medId = actor.GetMediumSlot(cmd.Param);
                        int dmg = PartySummonGuardian(turnActor.Index, cmd.Param);
                        string gName = catalog is not null && medId >= 0 && medId < catalog.GuardianNames.Count
                            ? catalog.GuardianNames[medId] : "Guardian";
                        if (LastSummonStoppedTime)
                        {
                            chronosStartedThisRound = true;
                            roundLog.Add($"{actor.Name} summoned {gName}! Time stopped!");
                        }
                        else if (LastSummonInstantKoCount > 0)
                            roundLog.Add($"{actor.Name} summoned {gName} (Fallen x{LastSummonInstantKoCount})!");
                        else if (LastSummonHealedParty && dmg > 0)
                            roundLog.Add($"{actor.Name} summoned {gName} (+{dmg} total HP)!");
                        else if (dmg > 0)
                            roundLog.Add($"{actor.Name} summoned {gName} for {dmg} total damage!");
                        break;
                    }
                    case Wild3BattleCommandKind.HealArcana:
                    {
                        int ally = cmd.TargetIndex >= 0 && cmd.TargetIndex < World.Party.Count ? cmd.TargetIndex : turnActor.Index;
                        int healed = PartyHealArcana(turnActor.Index, ally, cmd.Param > 0 ? cmd.Param : (GetActionRecord(31)?.FpMin ?? 12));
                        if (healed > 0) roundLog.Add($"{actor.Name} cast {skillLabel("Heal")} on {World.Party[ally].Name} (+{healed} HP).");
                        break;
                    }
                    case Wild3BattleCommandKind.ProtectArcana:
                        if (PartyProtectArcana(turnActor.Index, cmd.Param > 0 ? cmd.Param : (GetActionRecord(27)?.FpMin ?? 8)))
                            roundLog.Add($"{actor.Name} cast {skillLabel("Protect")}!");
                        break;
                    case Wild3BattleCommandKind.ShieldArcana:
                        if (PartyShieldArcana(turnActor.Index, cmd.Param > 0 ? cmd.Param : (GetActionRecord(26)?.FpMin ?? 8)))
                            roundLog.Add($"{actor.Name} cast {skillLabel("Shield")}!");
                        break;
                    case Wild3BattleCommandKind.FragileArcana:
                        if (enemyTarget >= 0 && PartyFragileArcana(turnActor.Index, enemyTarget, cmd.Param > 0 ? cmd.Param : (GetActionRecord(35)?.FpMin ?? 6)))
                            roundLog.Add($"{actor.Name} cast {skillLabel("Fragile")} on {Enemies[enemyTarget].Name}!");
                        break;
                    case Wild3BattleCommandKind.QuickArcana:
                    {
                        int ally = cmd.TargetIndex >= 0 && cmd.TargetIndex < World.Party.Count ? cmd.TargetIndex : turnActor.Index;
                        if (PartyQuickArcana(turnActor.Index, ally, cmd.Param > 0 ? cmd.Param : (GetActionRecord(40)?.FpMin ?? 8)))
                            roundLog.Add($"{actor.Name} cast {skillLabel("Quick")} on {World.Party[ally].Name}!");
                        break;
                    }
                    case Wild3BattleCommandKind.Escape:
                        if (PartyEscape(turnActor.Index)) roundLog.Add($"{actor.Name} led the party to escape!");
                        else roundLog.Add($"{actor.Name} couldn't escape!");
                        break;
                    case Wild3BattleCommandKind.EnemyPower:
                    {
                        int allyTgt = cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : -1;
                        int epDmg = PartyUseCopiedEnemyPower(turnActor.Index, cmd.Param, enemyTarget, allyTgt);
                        if (epDmg > 0)
                        {
                            string epName = catalog is not null && cmd.Param >= 0 && cmd.Param < catalog.SkillNames.Count && catalog.SkillNames[cmd.Param].Length > 0
                                ? catalog.SkillNames[cmd.Param] : $"Enemy Power #{cmd.Param}";
                            roundLog.Add($"{actor.Name} unleashed {epName} for {epDmg}!");
                        }
                        else if (LastCopiedPowerSucceeded && LastCopiedPowerSummary.Length > 0)
                        {
                            roundLog.Add(LastCopiedPowerSummary);
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.MediumArcana:
                    {
                        IReadOnlyList<Wild3ArcanaSpell> spells = Wild3Catalog.ResolveMemberArcana(actor, World);
                        if (spells.Count > 0)
                        {
                            Wild3ArcanaSpell sp = spells[Math.Clamp(cmd.Param, 0, spells.Count - 1)];
                            if (cmd.ElementOverride != Wild3Element.None) sp = sp with { Element = cmd.ElementOverride };
                            bool ext = !sp.TargetsAlly && !sp.TargetsAllEnemies && sp.Kind != Wild3ArcanaKind.Reset && LivingEnemyCount >= 2 && actor.Fp >= 50;
                            int allyTarget = sp.TargetsAlly && cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : -1;
                            Wild3ArcanaOutcome res = ExecuteArcanaSpell(turnActor.Index, sp, enemyTarget, allyIndex: allyTarget, extension: ext);
                            if (res.Succeeded) roundLog.Add(res.Summary);
                            if (LastBattleResetTriggered) return roundLog;
                        }
                        else if (enemyTarget >= 0)
                        {
                            int dmg = PartyArcana(turnActor.Index, enemyTarget, 25);
                            if (dmg > 0) roundLog.Add($"{actor.Name} cast {skillLabel("Arcana")} on {Enemies[enemyTarget].Name} for {dmg}!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.Mystic:
                    {
                        int itemId = cmd.Param > 0 ? cmd.Param : SelectBestMysticItem();
                        if (itemId < 0) itemId = Wild3ItemIds.HealBerry;
                        int effect = PartyMystic(turnActor.Index, itemId, 25);
                        if (effect > 0)
                        {
                            string iName = catalog is not null && itemId >= 0 && itemId < catalog.ItemNames.Count ? catalog.ItemNames[itemId] : $"Item #{itemId}";
                            roundLog.Add($"{actor.Name} used {skillLabel("Mystic")} ({iName}, +{effect})!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.Steal:
                    {
                        if (enemyTarget < 0) break;
                        int stolenId = PartySteal(turnActor.Index, enemyTarget);
                        if (stolenId >= 0)
                        {
                            string iName = catalog is not null && stolenId >= 0 && stolenId < catalog.ItemNames.Count ? catalog.ItemNames[stolenId] : $"Item #{stolenId}";
                            roundLog.Add($"{actor.Name} stole {iName} from {Enemies[enemyTarget].Name}!");
                        }
                        break;
                    }
                    case Wild3BattleCommandKind.Item:
                    {
                        int itemId = cmd.Param > 0 ? cmd.Param : Wild3ItemIds.HealBerry;
                        string iName = catalog is not null && itemId >= 0 && itemId < catalog.ItemNames.Count ? catalog.ItemNames[itemId] : $"Item #{itemId}";
                        if (ResolveElementalGemElement(itemId) != Wild3Element.None)
                        {
                            if (enemyTarget >= 0)
                            {
                                int gemDmg = PartyUseElementalGem(turnActor.Index, itemId, enemyTarget);
                                if (gemDmg > 0) roundLog.Add($"{actor.Name} threw {iName} at {Enemies[enemyTarget].Name} for {gemDmg}!");
                            }
                            break;
                        }
                        if (itemId == Wild3ItemIds.TinyFlower)
                        {
                            int lTarget = cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : turnActor.Index;
                            if (PartyUseTinyFlower(turnActor.Index, lTarget))
                                roundLog.Add($"{actor.Name} used {iName} on {World.Party[lTarget].Name} (Luck: {World.Party[lTarget].Luck})!");
                            break;
                        }
                        if (itemId is Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot)
                        {
                            int cTarget = cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : turnActor.Index;
                            if (PartyUseCarrot(turnActor.Index, itemId, cTarget))
                                roundLog.Add($"{actor.Name} used {iName} on {World.Party[cTarget].Name}!");
                            break;
                        }
                        if (itemId == Wild3ItemIds.LuckyCard)
                        {
                            int lcTarget = cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : turnActor.Index;
                            if (PartyUseLuckyCard(turnActor.Index, lcTarget))
                                roundLog.Add($"{actor.Name} used {iName} on {World.Party[lcTarget].Name} (2x EXP)!");
                            break;
                        }
                        if (itemId == Wild3ItemIds.GellaCard)
                        {
                            int gcTarget = enemyTarget >= 0 ? enemyTarget : FirstLivingEnemyIndex();
                            if (PartyUseGellaCard(turnActor.Index, gcTarget))
                                roundLog.Add($"{actor.Name} used {iName} (2x Gella)!");
                            break;
                        }
                        if (itemId == Wild3ItemIds.TeleportOrb)
                        {
                            if (PartyEscapeWithTeleportOrb())
                                roundLog.Add($"{actor.Name} used {iName} to escape!");
                            break;
                        }
                        Wild3Status cureMask = Wild3World.ResolveStatusCureMask(itemId);
                        if (cureMask != Wild3Status.None && itemId != Wild3ItemIds.Ambrosia)
                        {
                            int stAlly = cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count ? cmd.AllyTargetIndex : (cmd.TargetIndex >= 0 && cmd.TargetIndex < World.Party.Count ? cmd.TargetIndex : turnActor.Index);
                            if (World.Party[stAlly].Hp <= 0 || (World.Party[stAlly].Status & cureMask) == Wild3Status.None)
                            {
                                for (int i = 0; i < World.Party.Count; i++)
                                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && (World.Party[i].Status & cureMask) != Wild3Status.None) { stAlly = i; break; }
                            }
                            if (PartyCureStatusItem(itemId, stAlly))
                                roundLog.Add($"{actor.Name} used {iName} on {World.Party[stAlly].Name}!");
                            break;
                        }
                        int ally = turnActor.Index;
                        int fallen = -1;
                        for (int i = 0; i < World.Party.Count; i++)
                        {
                            if (World.Party[i].Hp <= 0) { fallen = i; break; }
                            if (World.Party[i].Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(World.Party[i])) < World.Party[ally].Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(World.Party[ally])))
                                ally = i;
                        }
                        if (cmd.Param <= 0 && fallen >= 0 && World.GetItemCount(Wild3ItemIds.ReviveFruit) > 0)
                        {
                            itemId = Wild3ItemIds.ReviveFruit;
                            iName = catalog is not null && itemId < catalog.ItemNames.Count ? catalog.ItemNames[itemId] : "Revive Fruit";
                            ally = fallen;
                        }
                        else if (cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count)
                        {
                            if (itemId == Wild3ItemIds.Ambrosia)
                                ally = cmd.AllyTargetIndex;
                            else if (itemId == Wild3ItemIds.ReviveFruit && World.Party[cmd.AllyTargetIndex].Hp <= 0)
                                ally = cmd.AllyTargetIndex;
                            else if (itemId != Wild3ItemIds.ReviveFruit && World.Party[cmd.AllyTargetIndex].Hp > 0)
                                ally = cmd.AllyTargetIndex;
                        }
                        else if (itemId is Wild3ItemIds.ReviveFruit or Wild3ItemIds.Ambrosia && fallen >= 0)
                        {
                            ally = fallen;
                        }
                        int healed = PartyUseItem(itemId, ally, turnActor.Index);
                        if (healed > 0)
                            roundLog.Add($"{actor.Name} used {iName} on {World.Party[ally].Name} (+{healed} HP)!");
                        break;
                    }
                    case Wild3BattleCommandKind.DraconicGunblaze:
                    {
                        int dmg = PartyDraconicGunblaze(turnActor.Index, cmd.Param > 0 ? cmd.Param : 50);
                        if (dmg > 0) roundLog.Add($"Lombardia unleashed {skillLabel("Draconic Gun Blaster")} across all foes for {dmg}!");
                        else roundLog.Add($"{actor.Name}: Insufficient FP!");
                        break;
                    }
                    case Wild3BattleCommandKind.VehicleAction:
                    {
                        int vTarget = cmd.Param == 104
                            ? (cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count
                                ? cmd.AllyTargetIndex
                                : (cmd.TargetIndex >= 0 && cmd.TargetIndex < World.Party.Count ? cmd.TargetIndex : turnActor.Index))
                            : enemyTarget;
                        Wild3VehicleActionOutcome vRes = ExecuteVehicleAction(turnActor.Index, cmd.Param, vTarget);
                        if (vRes.Succeeded) roundLog.Add(vRes.Summary);
                        break;
                    }
                }

                // SCUS_972.03 0x002D5A40[29] / 0x00468950 #54 Replay (buff=0x1000): repeat repeatable command at end of turn.
                bool wasReplayCast = cmd.Kind == Wild3BattleCommandKind.MediumArcana
                    && Wild3Catalog.ResolveMemberArcana(actor, World) is { } repSpells
                    && cmd.Param >= 0 && cmd.Param < repSpells.Count
                    && repSpells[cmd.Param].Kind == Wild3ArcanaKind.Replay;
                if (Outcome == Wild3BattleOutcome.Ongoing && !wasReplayCast && actor.Hp > 0 && _replaying.Contains(turnActor.Index))
                {
                    int echoTarget = ResolveLivingEnemyTarget(cmd.TargetIndex);
                    if (cmd.Kind == Wild3BattleCommandKind.Attack && echoTarget >= 0 && actor.Bullets > 0 && !IsArmJammed)
                    {
                        int rDmg = PartyAttack(turnActor.Index, echoTarget);
                        if (rDmg > 0) { LastReplayEchoCount++; roundLog.Add($"[REPLAY] {actor.Name} fired again at {Enemies[echoTarget].Name} for {rDmg}!"); }
                    }
                    else if (cmd.Kind == Wild3BattleCommandKind.MediumArcana && echoTarget >= 0)
                    {
                        IReadOnlyList<Wild3ArcanaSpell> mSp = Wild3Catalog.ResolveMemberArcana(actor, World);
                        if (cmd.Param >= 0 && cmd.Param < mSp.Count && mSp[cmd.Param].Kind is not (Wild3ArcanaKind.Replay or Wild3ArcanaKind.Reset or Wild3ArcanaKind.Escape))
                        {
                            Wild3ArcanaSpell sp = mSp[cmd.Param];
                            if (cmd.ElementOverride != Wild3Element.None) sp = sp with { Element = cmd.ElementOverride };
                            Wild3ArcanaOutcome rRes = ExecuteArcanaSpell(turnActor.Index, sp, echoTarget, cmd.AllyTargetIndex, extension: false);
                            if (rRes.Succeeded) { LastReplayEchoCount++; roundLog.Add($"[REPLAY] {rRes.Summary}"); }
                        }
                    }
                    else if (cmd.Kind == Wild3BattleCommandKind.VehicleAction && (cmd.Param == 104 || echoTarget >= 0))
                    {
                        int vEchoTarget = cmd.Param == 104
                            ? (cmd.AllyTargetIndex >= 0 && cmd.AllyTargetIndex < World.Party.Count
                                ? cmd.AllyTargetIndex
                                : (cmd.TargetIndex >= 0 && cmd.TargetIndex < World.Party.Count ? cmd.TargetIndex : turnActor.Index))
                            : echoTarget;
                        Wild3VehicleActionOutcome rv = ExecuteVehicleAction(turnActor.Index, cmd.Param, vEchoTarget);
                        if (rv.Succeeded) { LastReplayEchoCount++; roundLog.Add($"[REPLAY] {rv.Summary}"); }
                    }
                }
            }
            else
            {
                if (!TryResolveEnemy(turnActor.Index, out Wild3Enemy enemy)) continue;
                if (_canceledEnemyTurnsThisRound.Remove(turnActor.Index))
                {
                    roundLog.Add($"{enemy.Name}'s action was canceled!");
                    continue;
                }
                int targetAlly = FirstLivingPartyIndex();
                if (targetAlly < 0) break;
                string victimName = World.Party[targetAlly].Name;
                int dmg = EnemyTakeTurn(turnActor.Index, targetAlly);
                if (LastExploderDetonated)
                    roundLog.Add($"{enemy.Name}'s fighting fury explodes! ({LastExploderBlastDamage} damage to allies)");
                else if (LastAttackBlocked)
                    roundLog.Add($"{victimName} blocked {enemy.Name}'s {(LastAttackBlockedByArcana ? "magic" : "attack")}!");
                else if (LastReflectedDamage > 0)
                    roundLog.Add($"{victimName} reflected {enemy.Name}'s magic for {LastReflectedDamage}!");
                else if (dmg > 0)
                {
                    string hitLine = $"{enemy.Name} struck {victimName} for {dmg}!";
                    if (LastEnemyDrainedExp > 0) hitLine += $" {victimName}'s EXP decreased!";
                    if (LastEnemyErasedPartyBuffs) hitLine += $" Nullified {victimName}'s Arcana effect!";
                    if (LastEnemyFled) hitLine += $" {enemy.Name} escapes!";
                    roundLog.Add(hitLine);
                }
                else if (LastEnemyStolenItemId >= 0)
                {
                    string sItem = catalog is not null && LastEnemyStolenItemId < catalog.ItemNames.Count && catalog.ItemNames[LastEnemyStolenItemId].Length > 0
                        ? catalog.ItemNames[LastEnemyStolenItemId] : $"Item #{LastEnemyStolenItemId}";
                    roundLog.Add($"{sItem} was stolen!" + (LastEnemyFled ? $" {enemy.Name} escapes!" : ""));
                }
                else if (LastEnemyStolenGella > 0)
                    roundLog.Add($"{LastEnemyStolenGella} Gella were stolen!" + (LastEnemyFled ? $" {enemy.Name} escapes!" : ""));
                else if (LastEnemyEjectedParty)
                    roundLog.Add($"{enemy.Name} casts {LastEnemyActionName}! The party is ejected from battle!");
                else if (LastEnemyFled)
                    roundLog.Add($"{enemy.Name} escapes!");
                else if (LastEnemyHealedHp > 0)
                    roundLog.Add($"{enemy.Name} recovers {LastEnemyHealedHp} HP!");
                else if (LastFortressRestricted)
                    roundLog.Add("Malfunction confirmed... {Fortress of the Gods} restricted. Malfunction protection system initiating... Power at 0%.");
                else if (LastNegaFilgaiaElementGroup is >= 0 and <= 3)
                {
                    string grpLabel = LastNegaFilgaiaElementGroup switch
                    {
                        0 => "Fire/Wind",
                        1 => "Light/Thunder",
                        2 => "Ice/Earth",
                        _ => "Dark/Water",
                    };
                    roundLog.Add($"Nega Filgaia's {grpLabel} increased!");
                }
                else if (LastEnemyActivatedZone != Wild3BattleFieldZone.None)
                    roundLog.Add($"{enemy.Name} activated {LastEnemyActionName}!");
                else if (LastEnemyShiftedWeakness != Wild3Element.None)
                {
                    string gainPart = LastEnemyGainedResistance != Wild3Element.None ? $"Gains resistance to {LastEnemyGainedResistance} element. " : "";
                    roundLog.Add($"{gainPart}Loses resistance to {LastEnemyShiftedWeakness} element.");
                }
                else if (LastEnemyAppliedBuffBits != 0)
                    roundLog.Add($"{enemy.Name}'s ability surged!");
                else if (LastEnemyErasedPartyBuffs)
                    roundLog.Add($"Nullified {victimName}'s Arcana effect!");
                else if (LastKirlianBusterTriggered)
                    roundLog.Add($"{victimName}'s Max HP decreased!");
                else if (LastCombinedEnemyCount > 0)
                    roundLog.Add($"{enemy.Name} combined {LastCombinedEnemyCount} allies!");
                else if (LastEqualizedTargetHealedHp > 0)
                    roundLog.Add($"{victimName} recovered {LastEqualizedTargetHealedHp} HP!");
                else if (LastEnemyDrainedExp > 0)
                    roundLog.Add($"{victimName}'s EXP decreased!");
                else if (LastEnemyDrainedFp > 0)
                    roundLog.Add($"{victimName} lost {LastEnemyDrainedFp} FP!");
                else if (LastEnemyAppliedDebuffBits != 0)
                    roundLog.Add($"{enemy.Name} weakened {victimName}!");
                else if (LastEnemyInflictedStatus != Wild3Status.None)
                    roundLog.Add(LastEnemyInflictedStatus.HasFlag(Wild3Status.Amnesia)
                        ? $"{victimName}'s ability is sealed away!"
                        : $"{enemy.Name} afflicted {victimName} with {LastEnemyInflictedStatus}!");
                else if ((enemy.Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) != 0 || enemy.IsFullyBronzed)
                    roundLog.Add($"{enemy.Name}'s action is cancelled!");
                else if (LastEnemyMessageOnly)
                    roundLog.Add(string.IsNullOrEmpty(LastEnemyActionName) ? $"{enemy.Name} waits." : $"{enemy.Name}: {LastEnemyActionName}");
                else
                    roundLog.Add($"{enemy.Name} missed {victimName}!");
            }
        }

        foreach (int accIdx in roundAccelerated) _accelerated.Remove(accIdx);
        if (SystemChronosActive && !chronosStartedThisRound && Outcome == Wild3BattleOutcome.Ongoing)
        {
            if (!ConsumeSystemChronosTurn())
                roundLog.Add("And time resumes...");
        }
        if (Outcome == Wild3BattleOutcome.Ongoing && !SystemChronosActive)
        {
            foreach (Wild3EndOfRoundMonsterEvent ev in ExecuteEndOfRoundMonsterMechanics())
            {
                string eName = ev.EnemyIndex >= 0 && ev.EnemyIndex < Enemies.Count ? Enemies[ev.EnemyIndex].Name : "Enemy";
                if (ev.HealedHp > 0)
                    roundLog.Add($"{eName} used {ev.ActionName} (+{ev.HealedHp} HP)!");
                else if (ev.TargetMemberIndex >= 0 && ev.TargetMemberIndex < World.Party.Count)
                    roundLog.Add($"{eName} retaliated with {ev.ActionName} on {World.Party[ev.TargetMemberIndex].Name} for {ev.Damage}!");
                else if (ev.ActionName.Length > 0)
                    roundLog.Add($"{eName}: {ev.ActionName}");
            }
            if (LastSurroundedReinforcementsArrived)
                roundLog.Add("Your comrades come to the rescue!");
        }
        if (Outcome == Wild3BattleOutcome.Ongoing)
        {
            ResetEndOfRoundSfxFlags();
            // SCUS_972.03 0x00156334..0x00156384: System Chronos (0x2000) skips 0x00205370 (Poison/Contaminated Crust/Burning Afro
            // damage ticks, buff/debuff/status timers) AND 0x00205220 (field zone countdown) completely.
            if (!SystemChronosActive)
            {
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (!IsPartyMemberOnField(i)) continue;
                    bool hasPoison = i < World.Party.Count
                        && World.Party[i].Status.HasFlag(Wild3Status.Poison)
                        && !Wild3World.ResolveGear(World.Party[i].EquippedGearId).Immunity.HasFlag(Wild3Status.Poison);
                    int tick = ApplyEndOfTurnStatus(i);
                    if (tick > 0)
                        roundLog.Add(hasPoison
                            ? $"{World.Party[i].Name} took {tick} poison damage."
                            : $"{World.Party[i].Name} took {tick} damage from Contaminated Crust.");
                }
                // SCUS_972.03 0x002053B0..0x00205B1C: EOR Poison (MaxHP/5+1) & Burning Afro (MaxHP/20+1) tick across enemy slots 4..15 after all round turns.
                if (Outcome == Wild3BattleOutcome.Ongoing)
                {
                    for (int ei = 0; ei < Enemies.Count; ei++)
                    {
                        if (!Enemies[ei].Alive) continue;
                        bool enemyPoison = Enemies[ei].Status.HasFlag(Wild3Status.Poison);
                        int eTick = ApplyEnemyEndOfTurnStatus(ei);
                        if (eTick > 0)
                            roundLog.Add(enemyPoison
                                ? $"{Enemies[ei].Name} took {eTick} poison damage."
                                : $"{Enemies[ei].Name} took {eTick} burn damage.");
                    }
                }
                if (Outcome == Wild3BattleOutcome.Ongoing) EvaluateOutcome();
                if (Outcome == Wild3BattleOutcome.Ongoing)
                {
                    for (int i = 0; i < World.Party.Count; i++)
                        if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0)
                            TickBuffDurations(i);
                    foreach (string stEvent in TickEndOfRoundStatusDurations())
                        roundLog.Add(stEvent);
                }
            }
        }
        _activeRoundTurnOrder = null;
        return roundLog;
    }

    private int FirstLivingEnemyIndex()
    {
        for (int i = 0; i < Enemies.Count; i++)
            if (Enemies[i].Alive) return i;
        return -1;
    }

    private int ResolveLivingEnemyTarget(int preferred) =>
        preferred >= 0 && preferred < Enemies.Count && Enemies[preferred].Alive ? preferred : FirstLivingEnemyIndex();

    private int FirstLivingPartyIndex()
    {
        for (int i = 0; i < World.Party.Count; i++)
            if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0) return i;
        return -1;
    }

    /// <summary>Computes a party member's effective combat RFX (<c>SCUS_972.03 0x00208640</c>, <c>+0x26E4</c>).</summary>
    private int EffectivePartyReflex(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return 0;
        if (GetPartyBronzeStage(memberIndex) >= 1) return 0; // SCUS_972.03 0x00208640..0x00208658: Bronze >= 1 zeroes RFX.
        Wild3PartyMember m = World.Party[memberIndex];
        // SCUS_972.03 0x0018DD34..0x0018DD4C & 0x002075A4: Lombardia replaces crew RFX from 0x002E8DAE[EffectiveMigrantLevel - 1] (326..466).
        int rfx = IsLombardiaBattle
            ? Wild3World.ResolveRetailLombardiaCombatStats(World.EffectiveMigrantLevel).Rfx
            : m.Rfx + Wild3World.ResolveGear(m.EquippedGearId).BonusRfx + MediumBonus(m).Rfx + (IsHorsebackBattle ? World.HorseStaminaLevel * 5 : 0);
        if (IsHorsebackBattle) rfx = RetailHorsebackStat(rfx); // SCUS_972.03 0x00207B44..0x00207BD4
        if (IsInBattleSos(m) && SkillRank(m, Wild3PersonalSkill.SosRfxBoost) > 0) rfx = RetailSosRfx(rfx, SkillRank(m, Wild3PersonalSkill.SosRfxBoost));
        if (_hasted.ContainsKey(memberIndex) || (IsLombardiaBattle && LombardiaSpeedTurns > 0) || (IsSandcraftBattle && _sandcraftSpeedTurns.ContainsKey(memberIndex))) rfx = rfx * 3 / 2;
        if (_partySlowed.ContainsKey(memberIndex)) rfx = Math.Max(1, rfx / 2);
        return rfx;
    }

    /// <summary>Returns all living combatants sorted by Reflex (<c>RFX</c>) descending, matching Wild Arms 3 turn order.</summary>
    public IReadOnlyList<Wild3TurnActor> GetTurnOrder()
    {
        var order = new List<Wild3TurnActor>(World.Party.Count + Enemies.Count);
        bool hasteField = ActiveFieldZone == Wild3BattleFieldZone.HasteField;
        // SCUS_972.03 0x00150D6C..0x00150D9C: Ambush (2) skips all party actions on Round 1 (0x5BECE8 == 1).
        bool skipPartyRound1 = BattleRoundCount == 0 && Initiative == Wild3EncounterInitiative.Ambush;
        // SCUS_972.03 0x001513B0..0x001513E0: Preemptive (1) skips all enemy actions on Round 1 (0x5BECE8 == 1).
        bool skipEnemyRound1 = BattleRoundCount == 0 && Initiative == Wild3EncounterInitiative.Preemptive;
        if (!skipPartyRound1)
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            Wild3PartyMember m = World.Party[i];
            if (m.Hp > 0)
            {
                int baseRfx;
                if (hasteField)
                {
                    // SCUS_972.03 0x001509F0..0x00150A44: Zone 10 Haste Field replaces every combatant's turn-order RFX with rand() % 100.
                    baseRfx = _random.Next(100);
                }
                else
                {
                    baseRfx = EffectivePartyReflex(i);
                }
                order.Add(new Wild3TurnActor(true, i, m.Name, baseRfx));
            }
        }
        // SCUS_972.03 0x00150A5C..0x00150B74: Manual Action Order (0x58E340 & 0x400000) walks party members in
        // configured rank order and clamps each member's RFX to min(ownRfx, prevRfx - 1) BEFORE Accelerator (0x150C58) & sorting.
        if (World.BattleManualActionOrder && order.Count > 1)
        {
            var byRank = new List<int>(order.Count);
            for (int idx = 0; idx < order.Count; idx++) byRank.Add(idx);
            byRank.Sort((ia, ib) =>
            {
                int cmp = World.GetManualActionRank(order[ia].Index).CompareTo(World.GetManualActionRank(order[ib].Index));
                return cmp != 0 ? cmp : order[ia].Index.CompareTo(order[ib].Index);
            });
            for (int k = 1; k < byRank.Count; k++)
            {
                Wild3TurnActor prev = order[byRank[k - 1]];
                Wild3TurnActor curr = order[byRank[k]];
                if (curr.Reflex >= prev.Reflex)
                    order[byRank[k]] = curr with { Reflex = prev.Reflex - 1 };
            }
        }
        // SCUS_972.03 0x00150C58: Accelerator overrides turn-order RFX to 10000 (0x2710) after Manual Order clamping.
        for (int idx = 0; idx < order.Count; idx++)
        {
            if (order[idx].IsParty && _accelerated.Contains(order[idx].Index))
                order[idx] = order[idx] with { Reflex = 10000 };
        }
        if (!skipEnemyRound1)
        for (int i = 0; i < Enemies.Count; i++)
        {
            Wild3Enemy e = Enemies[i];
            if (!e.Alive) continue;
            // SCUS_972.03 0x001F9894..0x001F98C4: Sandcraft Harpoon state 1 or 2 (0x5BE6A4) halves enemy effective RFX.
            int eRfx = hasteField ? _random.Next(100) : (IsSandcraftBattle && SandcraftHarpoonState >= 1 ? EffectiveEnemyReflex(e) / 2 : EffectiveEnemyReflex(e));
            order.Add(new Wild3TurnActor(false, i, e.Name, eRfx));
        }
        // SCUS_972.03 0x00150CA4..0x00150CFC: selection sort with strict '>' keeps lower retail slot index (0..15) first on RFX ties.
        order.Sort((a, b) =>
        {
            int cmp = b.Reflex.CompareTo(a.Reflex);
            if (cmp != 0) return cmp;
            int slotA = a.IsParty ? a.Index : 4 + a.Index;
            int slotB = b.IsParty ? b.Index : 4 + b.Index;
            return slotA.CompareTo(slotB);
        });
        return order;
    }

    /// <summary>
    /// Rolls retail battle opening initiative from <c>SCUS_972.03</c> <c>0x1F7210..0x1F730C</c> &amp; <c>0x1F7560</c>:
    /// under the normal weight (<c>0x1F7228..0x1F726C</c>), living party holders of Personal Skill <c>#55 Initiative</c>
    /// (<c>0x18EE10(55)</c>) upgrade <see cref="Wild3EncounterInitiative.Normal"/> to <see cref="Wild3EncounterInitiative.Preemptive"/>
    /// when <c>rng.Next(100) &lt;= 25 * count</c>. Under the second weight (<c>0x1F7270..0x1F72A8</c>), a 4-Drifter party
    /// enters <see cref="Wild3EncounterInitiative.Surrounded"/> unless all four hold Personal Skill <c>#53 Eagle Eye</c>
    /// (<c>0x1F7030</c> -> <c>0x18ED30(m, 53)</c>). Any <see cref="Wild3EncounterInitiative.Ambush"/> clears to
    /// <see cref="Wild3EncounterInitiative.Normal"/> when <c>rng.Next(100) &lt;= 25 * eagleEyeCount</c> (<c>0x18EE10(53)</c>).
    /// </summary>
    public static Wild3EncounterInitiative RollEncounterInitiative(
        int normalWeight,
        int enemyFirstWeight,
        int partyFirstWeight,
        int enemyLastWeight,
        IList<Wild3PartyMember> party,
        Random rng,
        Wild3World? world = null,
        bool isOverworld = false)
    {
        int total = normalWeight + enemyFirstWeight + partyFirstWeight + enemyLastWeight;
        if (total <= 0) return Wild3EncounterInitiative.Normal;
        int roll = rng.Next(total);
        if (roll < normalWeight)
        {
            // SCUS_972.03 0x001F75A0..0x001F75B0 vs 0x001F7228..0x001F726C: Dungeon encounters roll #55 Initiative
            // to upgrade Normal -> Preemptive, whereas World Map encounters (0x1F7520) stay Normal.
            if (isOverworld) return Wild3EncounterInitiative.Normal;
            int initCount = 0;
            for (int i = 0; i < Math.Min(4, party.Count); i++)
            {
                if (world is not null && !world.IsPartyMemberInActiveSlots(i)) continue;
                // SCUS_972.03 0x0018EE10(55) -> 0x0018EE60: party PS sum includes all active party slots (even KO'd members).
                int ir = world is not null ? world.GetEffectivePersonalSkillRank(party[i], Wild3PersonalSkill.Initiative) : party[i].InitiativeRank;
                if (ir > 0) initCount += ir;
            }
            if (initCount > 0 && rng.Next(100) <= 25 * initCount)
                return Wild3EncounterInitiative.Preemptive;
            return Wild3EncounterInitiative.Normal;
        }

        Wild3EncounterInitiative code;
        if (roll < normalWeight + enemyFirstWeight)
        {
            int activeCount = world is not null ? world.ActivePartySlotCount : Math.Min(4, party.Count);
            if (activeCount >= 4)
            {
                bool anyWithoutEagleEye = false;
                for (int i = 0; i < Math.Min(4, party.Count); i++)
                {
                    if (world is not null && !world.IsPartyMemberInActiveSlots(i)) continue;
                    int er = world is not null ? world.GetEffectivePersonalSkillRank(party[i], Wild3PersonalSkill.EagleEye) : party[i].EagleEyeRank;
                    if (er <= 0) { anyWithoutEagleEye = true; break; }
                }
                return anyWithoutEagleEye ? Wild3EncounterInitiative.Surrounded : Wild3EncounterInitiative.Normal;
            }
            code = Wild3EncounterInitiative.Ambush;
        }
        else if (roll < normalWeight + enemyFirstWeight + partyFirstWeight)
        {
            return Wild3EncounterInitiative.Preemptive;
        }
        else
        {
            code = Wild3EncounterInitiative.Ambush;
        }

        // 0x1F72C8..0x1F7308 / 0x1F760C..0x1F764C: count active party holders of Personal Skill #53 Eagle Eye (0x35)
        int eagleEyeCount = 0;
        for (int i = 0; i < Math.Min(4, party.Count); i++)
        {
            if (world is not null && !world.IsPartyMemberInActiveSlots(i)) continue;
            // SCUS_972.03 0x0018EE10(53) -> 0x0018EE60: party PS sum includes all active party slots (even KO'd members).
            int er = world is not null ? world.GetEffectivePersonalSkillRank(party[i], Wild3PersonalSkill.EagleEye) : party[i].EagleEyeRank;
            if (er > 0) eagleEyeCount += er;
        }
        if (eagleEyeCount > 0 && rng.Next(100) <= 25 * eagleEyeCount)
            return Wild3EncounterInitiative.Normal;
        return code;
    }

    /// <summary>
    /// Retail <c>Revive Fruit</c> revival HP (<c>SCUS_972.03</c> Action #153, Case 13 <c>0x00210F78..0x00210FA8</c>):
    /// <c>max(1, MaxHp / 4)</c> (25% MaxHP).
    /// </summary>
    public static int RetailReviveFruitHp(int maxHp) => Math.Max(1, maxHp / 4);

    /// <summary>
    /// Retail Gatling FP cost per bullet (<c>SCUS_972.03 0x00222980..0x002229E4</c>, base table at <c>0x002EF6B0</c>):
    /// Virginia=20, Jet=25, Clive=25, Gallows=30 minus the ARM's <c>WGT</c> upgrade value (<c>0..15</c>).
    /// </summary>
    /// <summary>
    /// Retail ARM Critical Hit bonus (<c>SCUS_972.03 0x00149684 -&gt; 0x0018DF80</c>, table <c>0x004DD690</c>):
    /// returns <c>(baseCrt + critLevel) - 1</c> where base CRT is Virginia=2, Jet=3, Clive=4, Gallows=1
    /// (giving <c>1/2/3/0 + critLevel</c>).
    /// </summary>
    public static int RetailArmCritBonus(int drifterIndex, int critLevel)
    {
        int baseMinusOne = drifterIndex switch
        {
            0 => 1, // Virginia (base CRT 2)
            1 => 2, // Jet (base CRT 3)
            2 => 3, // Clive (base CRT 4)
            3 => 0, // Gallows (base CRT 1)
            _ => 0,
        };
        return baseMinusOne + Math.Max(0, critLevel);
    }

    public static int RetailGatlingFpPerBullet(int drifterIndex, int weightLevel)
    {
        int baseFp = drifterIndex switch
        {
            0 => 20, // Virginia
            1 => 25, // Jet
            2 => 25, // Clive
            3 => 30, // Gallows
            _ => 25,
        };
        return Math.Max(1, baseFp - Math.Clamp(weightLevel, 0, 15));
    }

    /// <summary>Retail FP cost per empty-ARM unarmed melee Gatling strike (<c>SCUS_972.03 0x002EF6B0[drifter*4 + 1]</c> = 20 FP).</summary>
    public const int RetailGatlingMeleeFpCost = 20;

    /// <summary>
    /// Retail Gatling 32-slot queue breakdown (<c>SCUS_972.03 0x002224F0..0x00222668</c>): fires loaded ARM bullets
    /// at <see cref="RetailGatlingFpPerBullet"/> FP each, then continues on Foot (<c>!isHorseback</c>) with unarmed
    /// melee <c>Attack</c> (<c>Action #2</c>) strikes at <see cref="RetailGatlingMeleeFpCost"/> (20 FP) each up to 32 total hits.
    /// Horseback (<c>BattleFlags &amp; 0x8000</c>) forbids unarmed melee slots (<c>type == 1</c>).
    /// </summary>
    public static (int LoadedShots, int UnarmedShots, int TotalFpCost) RetailGatlingShotBreakdown(
        int availableFp, int bullets, int drifterIndex, int weightLevel, bool isHorseback = false)
    {
        int fp = Math.Max(0, availableFp);
        int perBullet = RetailGatlingFpPerBullet(drifterIndex, weightLevel);
        int loaded = Math.Min(Math.Min(32, Math.Max(0, bullets)), fp / perBullet);
        int fpSpent = loaded * perBullet;
        int unarmed = isHorseback ? 0 : Math.Min(32 - loaded, (fp - fpSpent) / RetailGatlingMeleeFpCost);
        return (loaded, unarmed, fpSpent + unarmed * RetailGatlingMeleeFpCost);
    }

    /// <summary>
    /// Cumulative FP cost of firing <paramref name="totalShots"/> Gatling hits given loaded <paramref name="bullets"/>.
    /// </summary>
    public static int RetailGatlingCumulativeFpCost(int totalShots, int bullets, int drifterIndex, int weightLevel)
    {
        int shots = Math.Clamp(totalShots, 0, 32);
        int loaded = Math.Min(shots, Math.Max(0, bullets));
        int unarmed = shots - loaded;
        return loaded * RetailGatlingFpPerBullet(drifterIndex, weightLevel) + unarmed * RetailGatlingMeleeFpCost;
    }

    /// <summary>
    /// Maximum total hits fireable in one retail Gatling burst given <paramref name="availableFp"/>,
    /// loaded <paramref name="bullets"/>, <see cref="RetailGatlingFpPerBullet"/>, and Foot unarmed melee continuation.
    /// </summary>
    public static int RetailGatlingShotCount(int availableFp, int bullets, int drifterIndex, int weightLevel, bool isHorseback = false)
    {
        var (loaded, unarmed, _) = RetailGatlingShotBreakdown(availableFp, bullets, drifterIndex, weightLevel, isHorseback);
        return loaded + unarmed;
    }

    /// <summary>
    /// Retail foot/horseback physical hit percentage (<c>SCUS_972.03 0x00204418..0x002044BC</c>):
    /// <c>0</c> if <paramref name="targetEva"/> &gt;= 999, <c>100</c> if <paramref name="targetEva"/> &lt;= 0,
    /// otherwise <c>(attackerAim * 100) / targetEva</c>.
    /// </summary>
    public static int RetailHitPercent(int attackerAim, int targetEva)
    {
        if (targetEva >= 999) return 0;
        if (targetEva <= 0) return 100;
        return Math.Max(0, attackerAim) * 100 / targetEva;
    }

    /// <summary>
    /// Retail ARM sub-hit pellet count per shot (<c>SCUS_972.03 0x00204108..0x00204180</c>, <c>0x002044FC..0x00204584</c>):
    /// Virginia=2, Jet=6, Clive=1, Gallows=8.
    /// </summary>
    public static int RetailPelletCount(int drifterIndex) => drifterIndex switch
    {
        0 => 2, // Virginia (dual pistols)
        1 => 6, // Jet (assault rifle burst)
        2 => 1, // Clive (single-shot rifle)
        3 => 8, // Gallows (shotgun pellets)
        _ => 1,
    };

    /// <summary>
    /// Retail ARM multi-pellet damage scaling (<c>SCUS_972.03 0x002128B4..0x002129C8</c>):
    /// Virginia deals <c>7/10</c> when 1 of 2 hits land (full on 2), Jet deals <c>hits/6</c>, Clive deals full on 1,
    /// and Gallows deals <c>hits/8</c>.
    /// </summary>
    public static int RetailScalePelletDamage(int drifterIndex, int baseDamage, int hitsLanded)
    {
        if (hitsLanded <= 0 || baseDamage <= 0) return 0;
        return drifterIndex switch
        {
            0 => hitsLanded == 1 ? baseDamage * 7 / 10 : baseDamage,
            1 => baseDamage * Math.Min(6, hitsLanded) / 6,
            2 => baseDamage,
            3 => baseDamage * Math.Min(8, hitsLanded) / 8,
            _ => baseDamage,
        };
    }

    private static int ResolveDrifterIndex(Wild3PartyMember actor, int memberIndex) =>
        actor.Drifter >= 0 ? actor.Drifter : actor.Name switch
        {
            "Virginia" => 0,
            "Jet" => 1,
            "Clive" => 2,
            "Gallows" => 3,
            _ => memberIndex & 3,
        };

    /// <summary>
    /// Retail <c>Grav</c> Arcana damage (<c>SCUS_972.03</c> Action #44, Case 3 <c>0x00210780..0x00210800</c>):
    /// <c>min(targetHp / 2, casterMag * 20)</c>.
    /// </summary>
    public static int RetailGravDamage(int targetHp, int casterMag) =>
        Math.Min(Math.Max(0, targetHp) / 2, Math.Max(0, casterMag) * 20);

    /// <summary>
    /// Retail <c>Merciless Queen</c> summon damage (Lolithia, <c>SCUS_972.03</c> Action #14, Case 7 <c>0x00210980..0x00210A58</c>):
    /// <c>min((enemyMaxHp * spentFp) / 100, casterMag * 50)</c>.
    /// </summary>
    public static int RetailMercilessQueenDamage(int enemyMaxHp, int spentFp, int casterMag) =>
        Math.Min((Math.Max(0, enemyMaxHp) * Math.Clamp(spentFp, 1, 100)) / 100, Math.Max(0, casterMag) * 50);

    /// <summary>
    /// Retail <c>Sacred Blood</c> summon healing/revival (Raftina, <c>SCUS_972.03</c> Action #18, Case 8 <c>0x00210A94..0x00210C9C</c>):
    /// living allies heal <c>(maxHp * spentFp) / 100 + 1</c>; fallen allies revive to full HP at <c>100</c> FP,
    /// to <c>(casterMag * power) * roll80To119 / 100 + 1</c> at <c>75..99</c> FP, and stay fallen below <c>75</c> FP.
    /// </summary>
    public static int RetailSacredBloodHeal(int maxHp, int spentFp, bool wasFallen, int casterMag, int power = 8, int roll80To119 = 100)
    {
        int fp = Math.Clamp(spentFp, 1, 100);
        if (wasFallen)
        {
            if (fp < 75) return 0;
            if (fp < 100) return Math.Max(1, (Math.Max(0, casterMag) * Math.Max(1, power)) * Math.Clamp(roll80To119, 80, 119) / 100 + 1);
            return Math.Max(1, (Math.Max(1, maxHp) * fp) / 100 + 1);
        }
        return Math.Max(1, (Math.Max(1, maxHp) * fp) / 100 + 1);
    }

    /// <summary>
    /// Retail Elemental Gem damage (<c>SCUS_972.03</c> Actions #168..#175, Case 16 <c>0x002113E0..0x00211428</c>):
    /// <c>max(0, casterMag * 2 - targetMgr)</c>.
    /// </summary>
    public static int RetailElementalGemDamage(int casterMag, int targetMgr) =>
        Math.Max(0, Math.Max(0, casterMag) * 2 - Math.Max(0, targetMgr));

    /// <summary>
    /// Retail <c>Magnarize</c> Arcana power (<c>SCUS_972.03</c> Action #61, Case 5 <c>0x00210824..0x0021087C</c>):
    /// reads <c>0x26D4</c> (caster current FP) and computes <c>casterFp / 25 + 2</c> (Force Level 0..4 + 2 = Power 2..6).
    /// </summary>
    public static int RetailMagnarizePower(int casterFp) => Math.Max(0, casterFp) / 25 + 2;

    /// <summary>
    /// Retail healing berry &amp; <c>#48 Green Thumb</c> formula (<c>SCUS_972.03</c> <c>0x00210CBC..0x00210F40</c>):
    /// Heal Berry = 300, Potion Berry = 1000, Mega Berry = 3000 (plus <c>(base * greenThumbRank) / 4</c>, i.e. +25% per rank);
    /// Nectar = 9999.
    /// </summary>
    public static int RetailBerryHeal(int itemId, int greenThumbRank = 0)
    {
        int baseHeal = itemId switch
        {
            Wild3ItemIds.HealBerry => 300,
            Wild3ItemIds.PotionBerry => 1000,
            Wild3ItemIds.MegaBerry => 3000,
            _ => 0,
        };
        if (baseHeal <= 0) return 0;
        int rank = Math.Max(0, greenThumbRank);
        return baseHeal + (baseHeal * rank) / 4;
    }

    /// <summary>
    /// Retail per-Drifter EXP multiplier in tenths (<c>SCUS_972.03</c> <c>0x00233EDC..0x00234014</c>, <c>0x002341B4..0x002341EC</c>):
    /// <c>min(99, bonusTenths + 10 + expBoostRank + (luckyCard ? 10 : 0))</c> (10 = 1.0x base, +1 tenth per PS activation,
    /// +1 tenth per <c>#49 EXP Boost</c> rank, +10 tenths for Lucky Card, capped at 9.9x).
    /// </summary>
    public static int RetailExpMultiplierTenths(int bonusTenths, int expBoostRank = 0, bool luckyCard = false) =>
        Math.Clamp(bonusTenths + 10 + Math.Max(0, expBoostRank) + (luckyCard ? 10 : 0), 10, 99);

    /// <summary>
    /// Retail <c>#50 Gella Boost</c> trigger (<c>SCUS_972.03</c> <c>0x00233E80..0x00233ED8</c>):
    /// sums living party <c>#50 Gella Boost</c> ranks (<c>0x18EE10(50)</c>) and adds <c>+baseGella</c> when <c>rand % 100 &lt;= 25 * count</c>.
    /// </summary>
    public static bool RollGellaBoost(int partyGellaBoostRankSum, Random rng) =>
        partyGellaBoostRankSum > 0 && rng.Next(100) <= 25 * partyGellaBoostRankSum;

    /// <summary>
    /// Retail post-battle VIT auto-recovery &amp; <c>#58 Lifebringer</c> formula (<c>SCUS_972.03</c> <c>0x00234A70..0x00234BC0</c>):
    /// <c>pctNeeded = (missing * 100 + 99) / maxHp</c>; <c>vitCost = max(1, pctNeeded / (lifebringerRank + 1))</c>, clamped to available VIT.
    /// </summary>
    /// <summary>
    /// Exact retail post-battle VIT recovery (<c>SCUS_972.03 0x00234A88..0x00234DDC</c>): computes 100x fixed-point
    /// <c>s6 = (maxHp - currentHp) * 100 + 99</c>, <c>vitCost = (s6 / maxHp) / (lifebringerRank + 1)</c>,
    /// per-VIT 100x HP step (<c>s6 / vitCost</c> when <c>vitCost &gt; 0</c>, else <c>vitCost = 1</c> and
    /// <c>max(1, ((maxHp * div) / 100) * 100)</c>), and <c>newHp = min(maxHp, (currentHp * 100 + hpStep100 * vitSpent) / 100)</c>.
    /// </summary>
    public static (int VitSpent, int RecoveredHp) RetailVitRecovery(int currentHp, int maxHp, int currentVit, int lifebringerRank = 0)
    {
        if (currentHp <= 0 || currentHp >= maxHp || currentVit <= 0 || maxHp <= 0) return (0, 0);
        int missing = maxHp - currentHp;
        int s6 = missing * 100 + 99;
        int div = Math.Max(1, lifebringerRank + 1);
        int vitCost = (s6 / maxHp) / div;
        int hpStep100;
        if (vitCost != 0)
        {
            hpStep100 = s6 / vitCost;
        }
        else
        {
            vitCost = 1;
            hpStep100 = ((maxHp * div) / 100) * 100;
            if (hpStep100 == 0) hpStep100 = 1;
        }
        int vitSpent = Math.Min(currentVit, vitCost);
        int newHp = Math.Min(maxHp, (int)(((long)currentHp * 100L + (long)hpStep100 * vitSpent) / 100L));
        int recovered = Math.Max(0, newHp - currentHp);
        return (vitSpent, recovered);
    }

    /// <summary>
    /// Grants Force Points to <paramref name="member"/> (<c>SCUS_972.03 0x001FDB0C..0x001FE078</c>):
    /// blocked by <see cref="Wild3Status.Fallen"/> (<c>+0x2718</c>), <c>Hp &lt;= 0</c>, <see cref="Wild3Status.Glass"/> (<c>+0x2716</c>),
    /// or <see cref="Wild3Status.Bronze"/> stage 5 (<c>+0x2719 == 5</c>); adds <c>+FpAdvanceRank</c> (<c>#38 FP Plus</c>,
    /// <c>0x1FDB58..0x1FDBC4</c>); clamps gain to <c>1</c> under <see cref="Wild3Status.Misery"/> (<c>0x1FDBF0..0x1FDC00</c>);
    /// triggers <c>#42 Restoration</c> (<c>0x1FDDB4</c>) and <c>#41 Regeneration</c> (<c>0x1FDEAC</c>) on crossing 25/50/75/100 FP;
    /// and clears all statuses when crossing to 100 FP with any Medium equipped (<c>0x1FE0FC..0x1FE1C4</c>, <c>0x18D100</c>).
    /// </summary>
    private void GainForcePoints(Wild3PartyMember member, int baseGain, bool allowDuringChronos = false)
    {
        if (baseGain <= 0) return;
        if (SystemChronosActive && !allowDuringChronos) return;
        int mIdx = World.Party.IndexOf(member);
        // SCUS_972.03 0x001FD9B8 (-0x5EB8 = +0x2718 Fallen), 0x001FD9EC (HP == 0), 0x001FDB0C (+0x2719 == 5 Bronze),
        // and 0x001FDB4C (+0x2716 Glass) block FP gain. Sleep (+0x2713) does NOT block FP gain.
        if (member.Hp <= 0
            || member.Status.HasFlag(Wild3Status.Fallen)
            || member.Status.HasFlag(Wild3Status.Glass)
            || (mIdx >= 0 ? IsPartyFullyBronzed(mIdx) : member.Status.HasFlag(Wild3Status.Bronze)))
            return;
        if (IsVehicleBattle)
        {
            if (VehicleHp <= 0) return;
            // SCUS_972.03 0x001FE1F0..0x001FE4A8 (Sandcraft) & 0x001FE4D0..0x001FE77C (Lombardia):
            // Slot 5 shared FP pool (0x59E374); Lombardia #115 Overdrive (0x5BE70E) doubles FP gains (sll 1).
            int vehGain = baseGain;
            if (IsLombardiaBattle && LombardiaOverdriveTurns > 0) vehGain *= 2;
            SyncVehicleFp(member.Fp + vehGain);
            return;
        }
        int memberIndex = mIdx;
        int oldFp = member.Fp;
        int fpPlus = Math.Max(0, SkillRank(member, Wild3PersonalSkill.FpAdvance));
        if (fpPlus > 0 && memberIndex >= 0) RecordPersonalSkillActivation(memberIndex, 38);
        int adjusted = baseGain + fpPlus;
        // SCUS_972.03 0x001FDBF0..0x001FDC00: Misery clamps every FP gain to +1.
        int gain = member.Status.HasFlag(Wild3Status.Misery) ? 1 : adjusted;
        member.Fp = Math.Min(100, member.Fp + gain);
        // SCUS_972.03 0x001FDD04..0x001FE078: Crossing ANY 25-FP Force Level Up boundary (25, 50, 75, or 100 FP)
        // triggers #42 Restoration (clears all statuses + bronze + timers) followed by #41 Regeneration (MaxHP * rank / 10).
        bool crossedForceLevel = (oldFp < 25 && member.Fp >= 25)
            || (oldFp < 50 && member.Fp >= 50)
            || (oldFp < 75 && member.Fp >= 75)
            || (oldFp < 100 && member.Fp >= 100);
        if (crossedForceLevel && member.Hp > 0)
        {
            if (SkillRank(member, Wild3PersonalSkill.Restoration) > 0
                && (memberIndex < 0 || _restorationUsedThisRound.Add(memberIndex)))
            {
                member.Status = Wild3Status.None;
                if (memberIndex >= 0)
                {
                    ClearPartyStatusTracking(memberIndex, ~Wild3Status.None);
                    RecordPersonalSkillActivation(memberIndex, 42);
                }
            }
            if (SkillRank(member, Wild3PersonalSkill.Regeneration) > 0
                && (memberIndex < 0 || _regenerationUsedThisRound.Add(memberIndex)))
            {
                // SCUS_972.03 0x001FDEAC..0x001FDF38 & 0x00219440..0x0021947C: PS#41 queues on Force Level Up;
                // both Disease (+0x2711) and #146 Corpse Ring zero the queued Regeneration heal.
                if (memberIndex >= 0) RecordPersonalSkillActivation(memberIndex, 41);
                if (!member.Status.HasFlag(Wild3Status.Disease) && World.GetItemCount(Wild3ItemIds.CorpseRing) == 0)
                {
                    int regenMax = EffectiveBattleMaxHp(member);
                    member.Hp = Math.Min(regenMax, member.Hp + RetailRegenerationHeal(regenMax, SkillRank(member, Wild3PersonalSkill.Regeneration)));
                    if (memberIndex >= 0) SyncSosExitAfterHeal(memberIndex, member);
                }
            }
        }
        // SCUS_972.03 0x001FE0FC..0x001FE1C4 + 0x0018D100: reaching 100 FP from < 100 FP with at least one
        // Guardian Medium equipped clears all status ailments (Force Max cleanse), even without #42 Restoration.
        if (oldFp < 100 && member.Fp == 100 && member.Hp > 0 && (member.GetMediumSlot(0) is >= 0 and < 12 || member.GetMediumSlot(1) is >= 0 and < 12 || member.GetMediumSlot(2) is >= 0 and < 12))
        {
            member.Status = Wild3Status.None;
            if (memberIndex >= 0) ClearPartyStatusTracking(memberIndex, ~Wild3Status.None);
        }
    }

    /// <summary>
    /// Retail effective Luck tier (<c>SCUS_972.03</c> <c>0x0018DF20..0x0018DF7C</c>, <c>0x00207DC4</c>, <c>0x002080F4</c>, <c>0x00208210..0x00208280</c>):
    /// combines base Luck tier (0..4) with <c>#54 Luck Boost</c> rank and <c>LUCK Up (+1) / Down (-1)</c> buff delta, clamped to <c>0..4</c>.
    /// </summary>
    public static int RetailEffectiveLuckTier(Wild3Luck baseLuck, int luckBoostRank = 0, int luckBuffDelta = 0)
    {
        int tier = baseLuck switch { Wild3Luck.Worst => 0, Wild3Luck.Bad => 1, Wild3Luck.Good => 3, Wild3Luck.Best => 4, _ => 2 };
        return Math.Clamp(tier + Math.Max(0, luckBoostRank) + luckBuffDelta, 0, 4);
    }

    /// <summary>
    /// Retail target-FP incoming damage reduction (<c>SCUS_972.03 0x0021327C..0x002132B8</c>):
    /// scales incoming physical, magic, and summon damage by <c>100 / (100 + targetFp)</c>
    /// (at 0 FP: 100%, at 50 FP: 66.7%, at 100 FP: 50%).
    /// </summary>
    public static int RetailFpDamageReduction(int damage, int targetFp)
    {
        if (damage <= 0) return 0;
        int fp = Math.Clamp(targetFp, 0, 100);
        return (damage * 100) / (100 + fp);
    }

    /// <summary>
    /// Retail <c>Arc Impulse</c> formula (<c>SCUS_972.03</c> Action #65, 32 FP, Case 9 <c>0x00209C20..0x00209E88</c>):
    /// <c>power = livingPartyCount * 3</c> (3/6/9/12), dealing
    /// <c>max(0, (MAG * power - (mgrNullified ? 0 : MGR)) * 3 / 4) * roll80To119 / 100</c>.
    /// </summary>
    public static int RetailArcImpulseDamage(int casterMag, int targetMgr, int livingPartyCount, int roll80To119 = 100, bool mgrNullified = false)
    {
        // SCUS_972.03 0x00209E10..0x00209EA0: #65 Arc Impulse uses raw MAG * (participants * 3) - MGR * defNullMult (bypasses Protect).
        int power = Math.Max(1, livingPartyCount) * 3;
        int raw = Math.Max(0, (Math.Max(0, casterMag) * power - (mgrNullified ? 0 : Math.Max(0, targetMgr))) * 3 / 4);
        return raw * Math.Clamp(roll80To119, 80, 119) / 100;
    }

    /// <summary>
    /// Retail <c>Dark Luceid</c> elemental affinity score (<c>SCUS_972.03</c> Action #71, 32 FP, Case 6
    /// <c>0x00209460..0x00209608</c>): sums across all 8 elements using exact retail bit weights
    /// (<c>0x20 Active100: +3</c>, <c>0x10 Active50: +3</c>, <c>0x04 Null: +2</c>, <c>0x08 Absorb: +1</c>,
    /// <c>0x02 Resist: +1</c>, <c>0x01 Weak: -1</c>).
    /// </summary>
    public static int RetailDarkLuceidScore(Wild3Enemy target)
    {
        int score = 0;
        ReadOnlySpan<Wild3Element> elems = [Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind, Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark];
        foreach (Wild3Element e in elems)
        {
            score += target.AffinityOf(e) switch
            {
                Wild3Affinity.Active100 => 3,
                Wild3Affinity.Active50 => 3,
                Wild3Affinity.Null => 2,
                Wild3Affinity.Absorb => 1,
                Wild3Affinity.Resist => 1,
                Wild3Affinity.Weak => -1,
                _ => 0,
            };
        }
        return score;
    }

    /// <summary>
    /// Retail <c>Dark Luceid</c> formula (<c>SCUS_972.03</c> Action #71, Case 6 <c>0x0020960C..0x00209774</c>):
    /// <c>max(0, (MAG * affinityScore - (mgrNullified ? 0 : MGR)) * 3 / 4) * roll80To119 / 100</c> (bypasses Protect).
    /// </summary>
    public static int RetailDarkLuceidDamage(int casterMag, int targetMgr, int affinityScore, int roll80To119 = 100, bool mgrNullified = false)
    {
        int raw = Math.Max(0, (Math.Max(0, casterMag) * affinityScore - (mgrNullified ? 0 : Math.Max(0, targetMgr))) * 3 / 4);
        return raw * Math.Clamp(roll80To119, 80, 119) / 100;
    }

    /// <summary>Returns the elemental Attachment (<c>Action #66</c>, <c>0x213360</c>) active on <paramref name="memberIndex"/>, or <see cref="Wild3Element.None"/>.</summary>
    public Wild3Element GetAttachedElement(int memberIndex) =>
        _attachedElement.TryGetValue(memberIndex, out Wild3Element elem) ? elem : Wild3Element.None;

    /// <summary>Returns remaining <c>Distortion</c> barrier HP (<c>Action #63</c>, <c>0x20A8D0</c> / <c>0x213F64</c>) on <paramref name="memberIndex"/>.</summary>
    public int GetBarrierHp(int memberIndex) =>
        _barrierHp.TryGetValue(memberIndex, out int hp) ? hp : 0;

    /// <summary>True when <c>Status Lock</c> Arcana (<c>Action #59</c>, <c>0x20A880</c>) shields <paramref name="memberIndex"/> from non-KO status ailments.</summary>
    public bool HasStatusLockBuff(int memberIndex) => _statusLockBuff.ContainsKey(memberIndex);

    /// <summary>Returns the party member index bound to <paramref name="enemyIndex"/> by <c>Synchronizer</c> (Action #62, <c>0x20E308</c>), or -1.</summary>
    public int GetSynchronizedAlly(int enemyIndex) =>
        _synchronizedEnemyToAlly.TryGetValue(enemyIndex, out int ally) ? ally : -1;

    /// <summary>
    /// Retail <c>Vanish</c> instant-banish chance (<c>SCUS_972.03</c> Action #53, 48 FP, <c>0x002092D0..0x00209458</c>):
    /// returns <c>0</c> on bosses (<c>0x58E340 &amp; 0x2000</c>), <c>Glass</c> (<c>+10006</c>), full <c>Bronze</c> (<c>+10009 == 5</c>),
    /// or <c>Synchronized</c> targets (<c>+10140 != -1</c>); otherwise rolls <c>rand() % 100 &lt; target.FallenRate</c> (<c>+10094</c>)
    /// directly without FP or elemental-affinity scaling.
    /// </summary>
    public static int RetailVanishChance(int casterFp, Wild3Enemy target, bool isBoss = false, bool isSynchronized = false, bool systemChronosActive = false)
    {
        _ = casterFp;
        if (isBoss || isSynchronized || systemChronosActive || target.Status.HasFlag(Wild3Status.Glass) || target.IsFullyBronzed) return 0;
        // SCUS_972.03 0x002093FC reads +10094 (FallenRate, BTLMON +0x86), which is outside Curse's +10062..+10078 (+0x66..+0x76) doubling range.
        return Math.Clamp(target.FallenRate, 0, 100);
    }

    /// <summary>
    /// Retail party stat-debuff susceptibility (<c>SCUS_972.03 0x00206244..0x002062D8</c>, <c>+0x2740..+0x274C</c>):
    /// <c>100 - (luckTier * 25) / 4</c> (<c>100% / 94% / 88% / 82% / 75%</c> for Worst..Best Luck) for the 7 stat debuffs
    /// (ATT/DEF/MAG/MGR/AIM/EVA/RFX Down). <c>Luck Down</c> (<c>0x0040</c>) and <c>Curse</c> (<c>0x0080</c>) skip this roll.
    /// </summary>
    public static int RetailPartyStatDebuffSusceptibility(int luckTier) =>
        100 - (Math.Clamp(luckTier, 0, 4) * 25) / 4;

    /// <summary>
    /// Retail party-target <c>Fallen</c> instant-death probability (<c>SCUS_972.03</c> <c>0x002099BC..0x00209C08</c>):
    /// starts from <c>attackerFp</c>, subtracts <c>32 * ElementalWardRank</c> and <c>4 * sum(8 elemental Ward ranks)</c>,
    /// gated by <see cref="RetailStatusSusceptibility"/> for <see cref="Wild3Status.Fallen"/>.
    /// </summary>
    public static int RetailPartyFallenChance(int attackerFp, Wild3PartyMember target)
    {
        if (RetailStatusSusceptibility(target, Wild3Status.Fallen) <= 0) return 0;
        int specificSum = Math.Max(0, target.FireWardRank) + Math.Max(0, target.IceWardRank)
            + Math.Max(0, target.WindWardRank) + Math.Max(0, target.EarthWardRank)
            + Math.Max(0, target.ThunderWardRank) + Math.Max(0, target.WaterWardRank)
            + Math.Max(0, target.LightWardRank) + Math.Max(0, target.DarkWardRank);
        int chance = Math.Clamp(attackerFp, 0, 100) - 32 * Math.Max(0, target.ElementalWardRank) - 4 * specificSum;
        return Math.Clamp(chance, 0, 100);
    }

    /// <summary>Returns the Drifter's learned rank for the retail specific Elemental Ward (<c>#13..#20</c>) matching <paramref name="element"/>.</summary>
    public static int SpecificElementWardRank(Wild3PartyMember target, Wild3Element element) => element switch
    {
        Wild3Element.Fire => Math.Max(0, target.FireWardRank),
        Wild3Element.Ice => Math.Max(0, target.IceWardRank),
        Wild3Element.Wind => Math.Max(0, target.WindWardRank),
        Wild3Element.Earth => Math.Max(0, target.EarthWardRank),
        Wild3Element.Thunder => Math.Max(0, target.ThunderWardRank),
        Wild3Element.Water => Math.Max(0, target.WaterWardRank),
        Wild3Element.Light => Math.Max(0, target.LightWardRank),
        Wild3Element.Dark => Math.Max(0, target.DarkWardRank),
        _ => 0,
    };

    private int AbsorbWithBarrier(int memberIndex, int damage)
    {
        if (damage <= 0 || !_barrierHp.TryGetValue(memberIndex, out int barrier) || barrier <= 0) return damage;
        if (barrier >= damage)
        {
            LastDistortionBarrierAbsorbed += damage;
            barrier -= damage;
            if (barrier > 0) _barrierHp[memberIndex] = barrier;
            else _barrierHp.Remove(memberIndex);
            return 0;
        }
        LastDistortionBarrierAbsorbed += barrier;
        _barrierHp.Remove(memberIndex);
        return damage - barrier;
    }

    /// <summary>
    /// Retail Horseback battle DEF / RFX multiplier (<c>SCUS_972.03</c> <c>0x00207B44..0x00207BD4</c>):
    /// multiplies DEF and RFX by <c>1.25f</c> (<c>0x3FA00000</c>).
    /// </summary>
    public static int RetailHorsebackStat(int stat) => stat <= 0 ? 0 : (int)(stat * 1.25f);

    /// <summary>
    /// Retail Sandcraft crew Guard mitigation (<c>SCUS_972.03 0x00216328..0x00216394</c>):
    /// reduces incoming Sandcraft damage by <c>guardCount * 25%</c>, zeroing damage when all 4 crew members guard.
    /// </summary>
    public static int RetailSandcraftCrewGuardDamage(int damage, int guardCount)
    {
        if (damage <= 0) return 0;
        int g = Math.Clamp(guardCount, 0, 4);
        return g >= 4 ? 0 : Math.Max(0, damage - (damage * g) / 4);
    }

    /// <summary>
    /// Retail Lombardia crew Guard incoming damage reduction (<c>SCUS_972.03 0x00217B84..0x00217BBC</c>):
    /// subtracts <c>damage * guardCount / 5</c> (<c>-20%</c> per guard counter).
    /// </summary>
    public static int RetailLombardiaGuardDamage(int damage, int guardCount)
    {
        if (damage <= 0 || guardCount <= 0) return damage;
        int g = Math.Clamp(guardCount, 0, 5);
        return g >= 5 ? 0 : Math.Max(0, damage - (damage * g) / 5);
    }

    /// <summary>
    /// Retail Lombardia incoming enemy damage 10x hull scaling (<c>SCUS_972.03 0x00217D64..0x00217DE8</c>):
    /// for any non-zero post-Guard/Barrier damage, returns <c>(damage * 100 + jitter0To99) / 10</c> (<c>damage * 10 + 0..9</c>).
    /// </summary>
    public static int RetailLombardiaIncomingScale(int damage, int jitter0To99)
    {
        if (damage <= 0) return 0;
        int jitter = Math.Clamp(jitter0To99, 0, 99);
        return (int)Math.Min(999_999L, ((long)damage * 100 + jitter) / 10);
    }

    private int ApplyVehicleGuardAndBarrier(int memberIndex, int damage)
    {
        if (damage <= 0) return damage;
        if (IsSandcraftBattle && SandcraftGuardCount > 0)
            return RetailSandcraftCrewGuardDamage(damage, SandcraftGuardCount);
        if (IsLombardiaBattle)
        {
            if (LombardiaGuardCount > 0)
                damage = RetailLombardiaGuardDamage(damage, LombardiaGuardCount);
            // SCUS_972.03 0x00217BD8..0x00217C04: Lombardia #113 (0x5BE70C) halves incoming damage.
            if (LombardiaBarrierTurns > 0 || _shielded.ContainsKey(memberIndex))
                damage /= 2;
        }
        return damage;
    }

    private int ApplyLombardiaOverheatDamage(int damage)
    {
        // SCUS_972.03 0x00217E78..0x00217EAC: Lombardia Overdrive Overheat (0x5BE710) adds +200% incoming damage (3x total).
        if (IsLombardiaBattle && LombardiaOverheatTurns > 0 && damage > 0)
            return (int)Math.Min(999_999L, (long)damage * 3);
        return damage;
    }

    private int ApplyVehicleIncomingDamageReduction(int memberIndex, int damage) =>
        ApplyLombardiaOverheatDamage(ApplyVehicleGuardAndBarrier(memberIndex, damage));

    private int ApplyStandardVehicleIncomingDamage(int memberIndex, int damage)
    {
        if (damage <= 0) return damage;
        damage = ApplyVehicleGuardAndBarrier(memberIndex, damage);
        if (IsLombardiaBattle && damage > 0)
            damage = RetailLombardiaIncomingScale(damage, _random.Next(100));
        return ApplyLombardiaOverheatDamage(damage);
    }

    /// <summary>
    /// Retail additive battle damage bonus accumulator (<c>SCUS_972.03</c> <c>0x00213A7C..0x00213DC4</c> &amp; <c>0x0020D2C8..0x0020D3B8</c>):
    /// sums attacker FP% (<c>+baseDamage * fp / 100</c>), <c>Hyper</c> (<c>+baseDamage</c>), <c>ElementNull/Absorb</c> (<c>+50%/+100%</c>),
    /// <c>#37 SOS Power Boost</c> (<c>(baseDamage * rank) / 4</c> while in SOS), <c>Valiant</c> (<c>+(MaxHP - HP)</c>),
    /// and Clive's <c>Lock On</c> (<c>0x40</c>, <c>+baseDamage</c> at <c>0x00213DA4..0x00213DC4</c>) onto <paramref name="baseDamage"/>.
    /// </summary>
    public static int RetailAdditiveDamageBonus(
        int baseDamage,
        bool isHyper = false,
        int sosPowerRank = 0,
        bool isInSos = false,
        int valiantMissingHp = 0,
        bool isElementNullBoost = false,
        bool isElementAbsorbBoost = false,
        int attackerFp = 0,
        bool isLockOn = false)
    {
        if (baseDamage <= 0 && valiantMissingHp <= 0) return 0;
        int bonus = 0;
        if (attackerFp > 0 && baseDamage > 0) bonus += baseDamage * Math.Clamp(attackerFp, 0, 100) / 100;
        if (isHyper && baseDamage > 0) bonus += baseDamage;
        if (isElementNullBoost && baseDamage > 0) bonus += baseDamage / 2;
        if (isElementAbsorbBoost && baseDamage > 0) bonus += baseDamage;
        if (isInSos && sosPowerRank > 0 && baseDamage > 0) bonus += RetailSosPowerBonus(baseDamage, sosPowerRank);
        if (valiantMissingHp > 0) bonus += valiantMissingHp;
        if (isLockOn && baseDamage > 0) bonus += baseDamage;
        return Math.Max(0, baseDamage) + bonus;
    }

    private bool IsEnemyGuardingTarget(Wild3Enemy target)
    {
        if (_enemyGuarding.Count == 0) return false;
        for (int i = 0; i < Enemies.Count; i++)
            if (ReferenceEquals(Enemies[i], target)) return _enemyGuarding.Contains(i);
        return false;
    }

    /// <summary>Retail target <c>Shield (0x26F1)</c> &amp; <c>Guard (0x2798)</c> pre-DEF attack multiplier (<c>SCUS_972.03 0x0021242C / 0x00212508..0x00212574</c>: <c>16</c>, <c>12</c> with Shield or Guard, <c>8</c> with both).</summary>
    private int EnemyShieldMult(Wild3Enemy target) =>
        (target.DefenseBoosted ? 12 : 16) - (IsEnemyGuardingTarget(target) ? 4 : 0);

    /// <summary>Retail target <c>Protect (0x26F3)</c> &amp; <c>Guard (0x2798)</c> pre-MGR magic/summon multiplier (<c>SCUS_972.03 0x00212458 / 0x002129E4..0x00212EE8</c>: <c>16</c>, <c>12</c> with Protect or Guard, <c>8</c> with both).</summary>
    private int EnemyProtectMult(Wild3Enemy target) =>
        (target.MagicDefenseBoosted ? 12 : 16) - (IsEnemyGuardingTarget(target) ? 4 : 0);

    /// <summary>
    /// Applies retail live additive magic damage modifiers (<c>SCUS_972.03 0x00213A7C..0x00213BD8</c>):
    /// attacker FP scaling (<c>+baseDamage * fp / 100</c>, or <c>+100%</c> for Force Abilities, skipped for <c>#61 Magnarize</c>)
    /// and <c>0x26F2</c> Mighty Might (<c>+100%</c>) sum additively on <paramref name="baseDamage"/>.
    /// Note: <c>#37 SOS Power Boost</c> is strictly physical-only in live combat (<c>0x00213C3C: bnez $21</c>).
    /// </summary>
    private int ApplyRetailMagicDamageModifiers(int memberIndex, Wild3PartyMember actor, int baseDamage, int? overrideFp = null, bool skipFpScaling = false)
    {
        if (baseDamage <= 0) return 0;
        int bonus = 0;
        if (!skipFpScaling)
        {
            int fp = Math.Clamp(overrideFp ?? actor.Fp, 0, 100);
            if (fp > 0) bonus += baseDamage * fp / 100;
        }
        if (_inspired.ContainsKey(memberIndex)) bonus += baseDamage;
        return baseDamage + bonus;
    }

    /// <summary>
    /// Retail buff turn duration (<c>SCUS_972.03 0x00206A80..0x00206B7C</c>): 3..6 turns, longer at higher Luck tiers
    /// (<c>delta = luckTier - 2</c>; 3 if <c>rand%10 &lt; 2-delta</c>, 4 if <c>&lt; 4-delta</c>, 5 if <c>&lt; 6-delta</c>, else 6).
    /// </summary>
    public static int RetailBuffDuration(int luckTier, Random rng)
    {
        int d = Math.Clamp(luckTier, 0, 4) - 2;
        if (rng.Next(10) < 2 - d) return 3;
        if (rng.Next(10) < 4 - d) return 4;
        if (rng.Next(10) < 6 - d) return 5;
        return 6;
    }

    /// <summary>
    /// Retail debuff/status turn duration (<c>SCUS_972.03 0x00206B90..0x00206C74</c>): 3..6 turns, shorter at higher Luck tiers
    /// (3 if <c>rand%10 &lt; luckTier</c>, 4 if <c>&lt; luckTier+2</c>, 5 if <c>&lt; luckTier+4</c>, else 6).
    /// </summary>
    public static int RetailDebuffDuration(int luckTier, Random rng)
    {
        int t = Math.Clamp(luckTier, 0, 4);
        if (rng.Next(10) < t) return 3;
        if (rng.Next(10) < t + 2) return 4;
        if (rng.Next(10) < t + 4) return 5;
        return 6;
    }

    /// <summary>
    /// Retail <c>Familiar</c> Arcana hit count roller (<c>SCUS_972.03 0x00208AF0..0x00208BB0</c>):
    /// <c>cap = 60 + luckTier * 10</c> (60..100); repeatedly succeeds while <c>rand() % cap &lt; cap - hits</c>.
    /// </summary>
    public static int RetailFamiliarHitCount(int luckTier, Random rng)
    {
        int cap = 60 + Math.Clamp(luckTier, 0, 4) * 10;
        int hits = 0;
        while (hits < cap && rng.Next(cap) < cap - hits) hits++;
        return hits;
    }

    /// <summary>True when <c>Permanence</c> (<c>Action #67</c>, <c>0x205718</c>) prevents buff decay on <paramref name="memberIndex"/>.</summary>
    public bool IsPermanentBuffed(int memberIndex) => _permanence.Contains(memberIndex);

    /// <summary>Remaining turns of retail elemental-Null physical counter-buff (<c>+50%</c>, <c>9980</c> at <c>0x213688/0x213BE8</c>).</summary>
    public int GetElementNullBoostTurns(int memberIndex) =>
        _elementNullBoostTurns.TryGetValue(memberIndex, out int t) ? t : 0;

    /// <summary>Remaining turns of retail elemental-Absorb physical counter-buff (<c>+100%</c>, <c>9981</c> at <c>0x2136B8/0x213C1C</c>).</summary>
    public int GetElementAbsorbBoostTurns(int memberIndex) =>
        _elementAbsorbBoostTurns.TryGetValue(memberIndex, out int t) ? t : 0;

    /// <summary>Records retail elemental-Null counter-buff (<c>9980</c>, <c>+50%</c> physical damage for 3..6 turns, <c>0x213670</c>).</summary>
    public void RecordElementalNullCounter(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return;
        _elementNullBoostTurns[memberIndex] = RetailBuffDuration(LuckTierOf(memberIndex, World.Party[memberIndex]), _buffDurationRandom);
    }

    /// <summary>Records retail elemental-Absorb counter-buff (<c>9981</c>, <c>+100%</c> physical damage for 3..6 turns, <c>0x2136A0</c>).</summary>
    public void RecordElementalAbsorbCounter(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return;
        _elementAbsorbBoostTurns[memberIndex] = RetailBuffDuration(LuckTierOf(memberIndex, World.Party[memberIndex]), _buffDurationRandom);
    }

    private void SetTimedBuff(Dictionary<int, int> map, int memberIndex)
    {
        // SCUS_972.03 0x0020A5C8..0x0020AA54: active buffs never refresh on recast.
        if (memberIndex < 0 || memberIndex >= World.Party.Count || map.ContainsKey(memberIndex)) return;
        map[memberIndex] = RetailBuffDuration(LuckTierOf(memberIndex, World.Party[memberIndex]), _buffDurationRandom);
    }

    private void SetTimedDebuff(Dictionary<int, int> map, int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count || map.ContainsKey(memberIndex)) return;
        map[memberIndex] = RetailDebuffDuration(LuckTierOf(memberIndex, World.Party[memberIndex]), _buffDurationRandom);
    }

    private static void DecrementTimedBuff(Dictionary<int, int> map, int memberIndex)
    {
        if (!map.TryGetValue(memberIndex, out int t)) return;
        if (t <= 1) map.Remove(memberIndex);
        else map[memberIndex] = t - 1;
    }

    /// <summary>
    /// Advances one turn of timed buff &amp; debuff counters on <paramref name="memberIndex"/> (<c>SCUS_972.03 0x00205718..0x002059F8</c>):
    /// <c>Permanence</c> (<c>0x0a($16)</c>, Action #67) skips decrementing standard buffs (<c>0x00..0x09</c>, <c>0x0e</c>:
    /// Hyper, Shield, Mighty Might, Protect, Turbulence, Quicken, Lucky, Status Lock, Valiant), jumping directly to <c>0x00205890</c>
    /// where <c>Replay</c> (<c>0x0b</c>) is cleared, elemental counter-buffs <c>0x0c</c>/<c>0x0d</c> tick down, and all stat debuffs
    /// (<c>0x10..0x18</c> at <c>0x002058D8..0x002059F8</c>) tick down unconditionally.
    /// </summary>
    public void TickBuffDurations(int memberIndex)
    {
        if (!_permanence.Contains(memberIndex))
        {
            DecrementTimedBuff(_hyper, memberIndex);
            DecrementTimedBuff(_shielded, memberIndex);
            DecrementTimedBuff(_inspired, memberIndex);
            DecrementTimedBuff(_protected, memberIndex);
            DecrementTimedBuff(_turbulence, memberIndex);
            DecrementTimedBuff(_hasted, memberIndex);
            DecrementTimedBuff(_partyAimUpTurns, memberIndex);
            DecrementTimedBuff(_partyLuckUpTurns, memberIndex);
            DecrementTimedBuff(_reflecting, memberIndex);
            DecrementTimedBuff(_statusLockBuff, memberIndex);
            DecrementTimedBuff(_valiantBuff, memberIndex);
        }
        // SCUS_972.03 0x00205890..0x002059F8: runs even while Permanence is active.
        _replaying.Remove(memberIndex);
        DecrementTimedBuff(_elementNullBoostTurns, memberIndex);
        DecrementTimedBuff(_elementAbsorbBoostTurns, memberIndex);
        DecrementTimedBuff(_partyAtkHalved, memberIndex);
        DecrementTimedBuff(_partyFragile, memberIndex);
        DecrementTimedBuff(_partyMagHalved, memberIndex);
        DecrementTimedBuff(_partyFeebleMind, memberIndex);
        DecrementTimedBuff(_partyEvaHalved, memberIndex);
        DecrementTimedBuff(_partySlowed, memberIndex);
        DecrementTimedBuff(_partyAimHalved, memberIndex);
        DecrementTimedBuff(_partyLuckDownTurns, memberIndex);
        DecrementTimedBuff(_partyCursed, memberIndex);
        SyncDrifterStateToBoundEnemies(memberIndex);
    }

    private int LuckTierOf(Wild3PartyMember member)
    {
        int idx = -1;
        for (int i = 0; i < World.Party.Count; i++)
            if (ReferenceEquals(World.Party[i], member)) { idx = i; break; }
        return LuckTierOf(idx, member);
    }

    private int LuckTierOf(int memberIndex, Wild3PartyMember member)
    {
        int delta = memberIndex >= 0 ? GetMemberLuckDelta(memberIndex) : 0;
        return RetailEffectiveLuckTier(member.Luck, SkillRank(member, Wild3PersonalSkill.LuckBoost), delta);
    }

    /// <summary>
    /// Retail <c>#34 SOS RFX Boost</c> (<c>SCUS_972.03</c> <c>0x00208188..0x002081F8</c>):
    /// <c>baseRfx * (sosRfxRank + 2) / 2</c> (1.5x at rank 1, 2.0x at rank 2) while in SOS.
    /// </summary>
    public static int RetailSosRfx(int baseRfx, int sosRfxRank) =>
        sosRfxRank <= 0 ? baseRfx : baseRfx * (sosRfxRank + 2) / 2;

    /// <summary>
    /// Retail <c>#37 SOS Power Boost</c> (<c>SCUS_972.03</c> <c>0x0020D350..0x0020D374</c>):
    /// adds <c>(baseAttack * sosPowerRank) / 4</c> (+25% ATT per rank, up to +100% at rank 4) while in SOS.
    /// </summary>
    public static int RetailSosPowerBonus(int baseAttack, int sosPowerRank) =>
        sosPowerRank <= 0 || baseAttack <= 0 ? 0 : (baseAttack * sosPowerRank) / 4;

    /// <summary>
    /// Retail <c>#52 Life Charge</c> Guard heal (<c>SCUS_972.03</c> <c>0x001517A0..0x00151820</c>):
    /// heals <c>(maxHp * 5 * lifeChargeRank) / 100</c> (5%/10%/15%/20% MaxHP) when Guarding.
    /// </summary>
    public static int RetailLifeChargeHeal(int maxHp, int lifeChargeRank) =>
        maxHp <= 0 || lifeChargeRank <= 0 ? 0 : (maxHp * 5 * Math.Max(0, lifeChargeRank)) / 100;

    private void CheckSosEntryTriggers(int memberIndex, Wild3PartyMember target, bool wasInSos)
    {
        if (!IsInBattleSos(target)) return;
        // SCUS_972.03 0x002190D4..0x002190E4: if already in SOS, skip entry-only #35/#36/#33 and jump to #31 SOS Guard
        if (!wasInSos)
        {
            // SCUS_972.03 0x002190F0..0x0021912C: #35 SOS FP Boost grants +25 * rank FP on entering SOS
            if (SkillRank(target, Wild3PersonalSkill.SosFpBoost) > 0)
            {
                GainForcePoints(target, 25 * SkillRank(target, Wild3PersonalSkill.SosFpBoost));
                RecordPersonalSkillActivation(memberIndex, 35);
            }
            // SCUS_972.03 0x00219134..0x00219160: #36 SOS Invisible sets untargetable/invisible state on entering SOS
            if (SkillRank(target, Wild3PersonalSkill.SosInvisible) > 0)
            {
                _invisible.Add(memberIndex);
                RecordPersonalSkillActivation(memberIndex, 36);
            }
            // SCUS_972.03 0x00219164..0x002191E0 & 0x001565FC..0x00156728 (table 0x002B4B80):
            // #33 SOS Support auto-casts every eligible equipped Support Arcana from
            // [26 Shield, 27 Protect, 39 Turbulence, 40 Quicken, 46 Clearance, 49 Lucky, 59 StatusLock, 64 Hyper, 67 Permanence, 48 Valiant, 63 Distortion]
            // on self at 0 FP spent (category 0x0C != 2 at 0x15A738), gated by CanCastArcana (0x24BBA0: not Amnesiac, FP >= FP-Save cost, Medium equipped).
            if (SkillRank(target, Wild3PersonalSkill.SosSupport) > 0)
            {
                LastSosSupportTriggered = true;
                RecordPersonalSkillActivation(memberIndex, 33);
                ExecuteSosSupportArcana(memberIndex, target);
            }
            // SCUS_972.03 0x002191F4: #34 SOS RFX Boost activation on entering SOS
            if (SkillRank(target, Wild3PersonalSkill.SosRfxBoost) > 0)
                RecordPersonalSkillActivation(memberIndex, 34);
        }
        // SCUS_972.03 0x00219204..0x002192DC & 0x00212560: #31 SOS Guard activates Guard (+0x2798 = 2) in SOS unless Sleep/Paralysis/Glass/Full-Bronze or frozen under another Drifter's System Chronos.
        TryApplySosGuard(memberIndex, target, recordActivation: true);
    }

    private void TryApplySosGuard(int memberIndex, Wild3PartyMember target, bool recordActivation)
    {
        if (!IsInBattleSos(target)) return;
        bool chronosBlocksSosGuard = SystemChronosActive && SystemChronosCasterIndex != memberIndex;
        if (chronosBlocksSosGuard || SkillRank(target, Wild3PersonalSkill.SosGuard) <= 0 || IsPartyIncapacitatedToAct(memberIndex, target))
            return;
        // SCUS_972.03 0x002192CC..0x002192D8: only writes SOS Guard (2) when +0x2798 == 0, never downgrading manual Guard (1).
        if (!_guarding.Contains(memberIndex))
        {
            _guarding.Add(memberIndex);
            _sosGuarding.Add(memberIndex);
        }
        if (recordActivation)
            RecordPersonalSkillActivation(memberIndex, 31);
    }

    /// <summary>
    /// Refreshes <c>#31 SOS Guard</c> (<c>+0x2798 = 2</c>) across living on-field party members already in SOS
    /// (<c>SCUS_972.03 0x00218774..0x0021881C</c>, <c>0x002190D4..0x002192DC</c>) without triggering entry-only
    /// <c>#33/#34/#35/#36</c>.
    /// </summary>
    private void RefreshPartySosGuardStates()
    {
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            Wild3PartyMember m = World.Party[i];
            if (m.Hp <= 0) continue;
            TryApplySosGuard(i, m, recordActivation: false);
        }
    }

    /// <summary>
    /// Clears <c>#31 SOS Guard</c> (<c>+0x2798 == 2 -> 0</c>, preserving manual Guard <c>1</c>) and
    /// <c>#36 SOS Invisible</c> (<c>-0x5E32 -> 0</c>) when a Drifter is healed back out of SOS
    /// (<c>SCUS_972.03 0x002192F4..0x00219354</c>).
    /// </summary>
    private void SyncSosExitAfterHeal(int memberIndex, Wild3PartyMember member)
    {
        if (IsInBattleSos(member)) return;
        if (_sosGuarding.Remove(memberIndex))
            _guarding.Remove(memberIndex);
        _invisible.Remove(memberIndex);
    }

    /// <summary>
    /// Records retail hit-time <c>#31 SOS Guard</c> Bonus-EXP activation (<c>SCUS_972.03 0x00212508..0x00212568</c>,
    /// <c>0x002129E4..0x00212A48</c>, <c>0x00212C4C..0x00212CAC</c>, <c>0x00212E70..0x00212EE0</c>) when taking an
    /// attack while Guarding (<c>+0x2798 != 0</c>) and in SOS (<c>+0x2794 != 0</c>).
    /// </summary>
    private void RecordSosGuardHitActivation(int memberIndex, Wild3PartyMember target, bool guarding)
    {
        if (guarding && IsInBattleSos(target) && SkillRank(target, Wild3PersonalSkill.SosGuard) > 0)
            RecordPersonalSkillActivation(memberIndex, 31);
    }

    /// <summary>Retail 11-entry #33 SOS Support Arcana table from <c>SCUS_972.03 0x002B4B80</c>.</summary>
    public static readonly int[] RetailSosSupportActionIds = [26, 27, 39, 40, 46, 49, 59, 64, 67, 48, 63];

    private void ExecuteSosSupportArcana(int memberIndex, Wild3PartyMember target)
    {
        if (target.Hp <= 0 || !CanCastPartyArcana(target)) return;
        IReadOnlyList<Wild3ArcanaSpell> equippedSpells = Wild3Catalog.ResolveMemberArcana(target, World);
        if (equippedSpells.Count == 0) return;

        foreach (int actionId in RetailSosSupportActionIds)
        {
            Wild3ArcanaSpell? matched = null;
            for (int i = 0; i < equippedSpells.Count; i++)
            {
                if (Wild3Catalog.ArcanaActionId(equippedSpells[i].Kind) == actionId)
                {
                    matched = equippedSpells[i];
                    break;
                }
            }
            if (matched is null) continue;
            int baseCost = GetActionRecord(actionId)?.FpMin ?? matched.Value.FpCost;
            int effCost = ResolveArcanaCost(memberIndex, baseCost);
            if (target.Fp < effCost) continue;
            if (actionId != 46 && IsPartyBlockedByGlassOrFullBronze(memberIndex)) continue;
            // SCUS_972.03 0x0020A5C8..0x0020AA54: skip already-active buffs & Distortion barriers without refreshing or clearing opposing flags.
            switch (actionId)
            {
                case 26: // Shield (+0x26F1, clears Fragile +0x2701)
                    if (!_shielded.ContainsKey(memberIndex)) { SetTimedBuff(_shielded, memberIndex); _partyFragile.Remove(memberIndex); }
                    break;
                case 27: // Protect (+0x26F3, clears FeebleMind +0x2703)
                    if (!_protected.ContainsKey(memberIndex)) { SetTimedBuff(_protected, memberIndex); _partyFeebleMind.Remove(memberIndex); }
                    break;
                case 39: // Turbulence (+0x26F4, clears EVA Down +0x2704)
                    if (!_turbulence.ContainsKey(memberIndex)) { SetTimedBuff(_turbulence, memberIndex); _partyEvaHalved.Remove(memberIndex); }
                    break;
                case 40: // Quicken (+0x26F5, clears Slow +0x2705)
                    if (!_hasted.ContainsKey(memberIndex)) { SetTimedBuff(_hasted, memberIndex); _partySlowed.Remove(memberIndex); }
                    break;
                case 46: // Clearance
                {
                    Wild3Status cleared = target.Status & FilterRetailStatusCureMaskForParty(memberIndex, ~Wild3Status.None);
                    if (cleared != Wild3Status.None)
                    {
                        target.Status &= ~cleared;
                        ClearPartyStatusTracking(memberIndex, cleared);
                    }
                    break;
                }
                case 49: // Lucky / Hox Pox (+0x26F7, clears Luck Down +0x2707)
                    if (!_partyLuckUpTurns.ContainsKey(memberIndex)) { SetTimedBuff(_partyLuckUpTurns, memberIndex); _partyLuckDownTurns.Remove(memberIndex); }
                    break;
                case 59: // Status Lock
                    if (!_statusLockBuff.ContainsKey(memberIndex)) SetTimedBuff(_statusLockBuff, memberIndex);
                    break;
                case 64: // Hyper (clears Valiant, Attachment & ATT Down +0x2700 per 0x20A5F8/0x20EC18)
                    if (!_hyper.ContainsKey(memberIndex))
                    {
                        _valiantBuff.Remove(memberIndex);
                        _attachedElement.Remove(memberIndex);
                        _partyAtkHalved.Remove(memberIndex);
                        SetTimedBuff(_hyper, memberIndex);
                    }
                    break;
                case 67: // Permanence
                    _permanence.Add(memberIndex);
                    break;
                case 48: // Valiant (clears Hyper & Attachment per 0x20AA3C)
                    if (!_valiantBuff.ContainsKey(memberIndex))
                    {
                        _hyper.Remove(memberIndex);
                        _attachedElement.Remove(memberIndex);
                        SetTimedBuff(_valiantBuff, memberIndex);
                    }
                    break;
                case 63: // Distortion (0x0020A8D4: non-refreshing while barrier HP > 0)
                    if (_barrierHp.GetValueOrDefault(memberIndex) <= 0)
                        _barrierHp[memberIndex] = Math.Max(1, EffectiveBattleMaxHp(target) / 4);
                    break;
            }
        }
    }

    /// <summary>
    /// Retail end-of-round hazard tick damage (<c>SCUS_972.03</c> <c>0x00205550..0x002056D0</c>):
    /// computes a single non-stacking tick per combatant in retail overwrite priority:
    /// <c>0x2b($16)</c> Burning Afro (<c>maxHp / 20 + 1</c>, 5%) &lt; Zone 11 Contaminated Crust (<c>maxHp / 10 + 1</c>, 10%, party slots 0..3)
    /// &lt; <c>0x22($16)</c> Poison (<c>maxHp / 5 + 1</c>, 20%).
    /// </summary>
    public static int RetailEndOfRoundHazardDamage(int maxHp, bool hasPoison, bool contaminatedCrust = false, bool burningAfro = false)
    {
        int mh = Math.Max(1, maxHp);
        int dmg = 0;
        if (burningAfro) dmg = mh / 20 + 1;
        if (contaminatedCrust) dmg = mh / 10 + 1;
        if (hasPoison) dmg = mh / 5 + 1;
        return dmg;
    }

    /// <summary>
    /// Retail end-of-round Poison tick damage (<c>SCUS_972.03</c> <c>0x00205690..0x002056CC</c>):
    /// <c>0x22($16)</c> Poison always deals <c>maxHp / 5 + 1</c> (20% MaxHP) regardless of Disease (<c>0x21($16)</c>).
    /// </summary>
    public static int RetailPoisonTickDamage(int maxHp, bool hasDisease = false, bool darkMiasma = false) =>
        Math.Max(1, maxHp) / 5 + 1;

    /// <summary>
    /// Retail <c>#28 DEF Null</c> trigger threshold out of 32 (<c>SCUS_972.03</c> <c>0x00210500..0x00210584</c>):
    /// zeroes target DEF when <c>rand() % 32 &lt; luckTier + defNullRank + 1</c>.
    /// </summary>
    public static int RetailDefNullThreshold(int defNullRank, int luckTier = 2) =>
        defNullRank <= 0 ? 0 : Math.Clamp(luckTier, 0, 4) + defNullRank + 1;

    /// <summary>
    /// Retail <c>#26 Finest Arts</c> base damage (<c>SCUS_972.03</c> <c>0x002127B0..0x002128B4</c>):
    /// <c>effAtk * power * (clamp(finestArtsRank, 1, 4) * 10)</c>, ignoring DEF, before 80..119% variance.
    /// </summary>
    public static int RetailFinestArtsBaseDamage(int effAtk, int power, int finestArtsRank) =>
        Math.Max(1, effAtk * Math.Max(1, power) * Math.Clamp(finestArtsRank, 1, 4) * 10);

    /// <summary>
    /// Retail <c>#30 Power Cancel</c> command-cancel FP cost (<c>SCUS_972.03</c> <c>0x0015584C..0x0015595C</c>,
    /// <c>0x00156A10..0x00156AE4</c>): 0 FP when learned, 25 FP otherwise.
    /// </summary>
    public static int RetailCancelFpCost(int powerCancelRank) => powerCancelRank > 0 ? 0 : 25;

    /// <summary>
    /// Retail FP gained from taking a non-evaded, non-blocked, non-lethal hit in Foot (<c>SCUS_972.03 0x00214B5C..0x00214CD8</c>)
    /// and Lombardia (<c>0x00217FB0..0x002180C0</c>) battles: <c>clamp((damage * 10) / maxHp, 1, 9)</c> for any <c>damage &gt;= 0</c>
    /// (<c>bltz</c> skips only heals, so even a 0-damage non-blocked hit grants +1 FP), passed into <c>AddFP</c> (<c>0x1FD920</c>).
    /// </summary>
    public static int RetailDamageTakenFpGain(int damage, int maxHp) =>
        damage < 0 ? 0 : Math.Clamp(damage * 10 / Math.Max(1, maxHp), 1, 9);

    /// <summary>
    /// Retail FP gained from taking a non-evaded, non-blocked hit in Sandcraft battles (<c>SCUS_972.03 0x00216980..0x00216A24</c>):
    /// <c>min(9, (damage * 10) / maxHp)</c> (<c>0..9</c>, with NO floor of 1 unlike Foot/Lombardia).
    /// </summary>
    public static int RetailSandcraftDamageTakenFpGain(int damage, int maxHp) =>
        damage <= 0 ? 0 : Math.Min(9, damage * 10 / Math.Max(1, maxHp));

    private int DamageTakenFpGain(int damage, int maxHp) =>
        IsSandcraftBattle ? RetailSandcraftDamageTakenFpGain(damage, maxHp) : RetailDamageTakenFpGain(damage, maxHp);

    /// <summary>
    /// Retail Status Ward susceptibility percentage (<c>SCUS_972.03</c> <c>0x00206350..0x00206A64</c>):
    /// starts at 100 and subtracts 25 per rank of individual status ward (<c>#0..#9</c>), matching group ward
    /// (<c>#10 Inoculation</c> for Poison/Disease/Misery/Amnesia; <c>#11 Focus</c> for Confusion/Fallen/Bronze/
    /// Paralysis/Glass/Sleep), and <c>#12 Total Ward</c>.
    /// </summary>
    public static int RetailStatusSusceptibility(Wild3PartyMember target, Wild3Status status)
    {
        int specificRank = status switch
        {
            Wild3Status.Disease => Math.Max(0, target.DiseaseWardRank),
            Wild3Status.Poison => Math.Max(0, target.PoisonWardRank),
            Wild3Status.Fallen => Math.Max(0, target.FallenWardRank),
            Wild3Status.Bronze => Math.Max(0, target.BronzeWardRank),
            Wild3Status.Misery => Math.Max(0, target.MiseryWardRank),
            Wild3Status.Amnesia => Math.Max(0, target.AmnesiaWardRank),
            Wild3Status.Confusion => Math.Max(0, target.ConfusionWardRank),
            Wild3Status.Paralysis => Math.Max(0, target.ParalysisWardRank),
            Wild3Status.Glass => Math.Max(0, target.GlassWardRank),
            Wild3Status.Sleep => Math.Max(0, target.SleepWardRank),
            _ => 0,
        };
        bool inoculation = status is Wild3Status.Poison or Wild3Status.Disease or Wild3Status.Misery or Wild3Status.Amnesia;
        int groupRank = inoculation ? Math.Max(0, target.InoculationRank) : Math.Max(0, target.FocusRank);
        int totalRank = specificRank + groupRank + Math.Max(0, target.TotalWardRank);
        return Math.Max(0, 100 - 25 * totalRank);
    }

    /// <summary>
    /// Retail Elemental Ward damage mitigation (<c>SCUS_972.03</c> <c>0x002038C0..0x00203B60</c>,
    /// <c>0x002118CC..0x00211974</c>): reduces damage by <c>(damage * totalWardRank) / 4</c> (25% per rank, 0 at 4+).
    /// </summary>
    public static int RetailElementalWardDamage(int baseDamage, int specificWardRank, int elementalWardRank)
    {
        if (baseDamage <= 0) return 0;
        int totalRank = Math.Max(0, specificWardRank) + Math.Max(0, elementalWardRank);
        if (totalRank <= 0) return baseDamage;
        return Math.Max(0, baseDamage - (baseDamage * totalRank) / 4);
    }

    /// <summary>
    /// Retail multi-elemental Ward damage scaling (<c>SCUS_972.03 0x002029B0..0x00202FD8</c>):
    /// iterates all 8 element bits in <paramref name="elementBits"/>, adding <c>4</c> to the denominator and
    /// <c>max(0, 4 - elementalWardRank - specificWardRank)</c> to the numerator for each active element,
    /// then multiplies <paramref name="baseDamage"/> by <c>(float)numerator / denominator</c>.
    /// Dual-element actions (<c>#460/#461/#462/#463</c>) average both elements rather than checking only the primary bit.
    /// </summary>
    public static int RetailMultiElementalWardDamage(
        int baseDamage,
        ushort elementBits,
        int elementalWardRank,
        Func<Wild3Element, int> specificWardLookup,
        out bool fullyNullified)
    {
        fullyNullified = false;
        int allWard = Math.Max(0, elementalWardRank);
        int denom = 0;
        int num = 0;
        ReadOnlySpan<(ushort Bit, Wild3Element Elem)> bits =
        [
            (0x01, Wild3Element.Fire),
            (0x02, Wild3Element.Ice),
            (0x04, Wild3Element.Earth),
            (0x08, Wild3Element.Wind),
            (0x10, Wild3Element.Water),
            (0x20, Wild3Element.Thunder),
            (0x40, Wild3Element.Light),
            (0x80, Wild3Element.Dark),
        ];
        foreach ((ushort bit, Wild3Element elem) in bits)
        {
            if ((elementBits & bit) == 0) continue;
            denom += 4;
            int spec = Math.Max(0, specificWardLookup(elem));
            num += Math.Max(0, 4 - allWard - spec);
        }
        if (denom == 0) return Math.Max(0, baseDamage);
        if (num == 0)
        {
            fullyNullified = true;
            return 0;
        }
        if (baseDamage <= 0) return 0;
        if (denom == 4)
        {
            int totalRank = 4 - num;
            return RetailElementalWardDamage(baseDamage, totalRank, 0);
        }
        return Math.Max(0, (int)(baseDamage * ((float)num / denom)));
    }

    private bool IsPartyWeakenedToBits(int memberIndex, Wild3Element primaryElement, ushort elementBits)
    {
        ushort mask = (ushort)(elementBits & 0xFF);
        if (mask == 0) return primaryElement != Wild3Element.None && IsPartyWeakenedTo(memberIndex, primaryElement);
        if ((mask & 0x01) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Fire)) return true;
        if ((mask & 0x02) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Ice)) return true;
        if ((mask & 0x04) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Earth)) return true;
        if ((mask & 0x08) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Wind)) return true;
        if ((mask & 0x10) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Water)) return true;
        if ((mask & 0x20) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Thunder)) return true;
        if ((mask & 0x40) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Light)) return true;
        if ((mask & 0x80) != 0 && IsPartyWeakenedTo(memberIndex, Wild3Element.Dark)) return true;
        return false;
    }

    private int ApplyPartyElementalWard(int memberIndex, Wild3PartyMember target, int damage, Wild3Element element, ushort elementBits, out bool fullyNullified)
    {
        fullyNullified = false;
        ushort mask = (ushort)(elementBits & 0xFF);
        if (mask == 0 && element != Wild3Element.None)
            mask = ElementBitsOf(element);
        if (mask == 0) return damage;
        int allWard = SkillRank(target, Wild3PersonalSkill.ElementalWard);
        int beforeWard = damage;
        int afterWard = RetailMultiElementalWardDamage(damage, mask, allWard, e => EffectiveElementWardRank(target, e), out fullyNullified);
        if (beforeWard > 0 && afterWard < beforeWard)
        {
            Wild3Element recordElem = element != Wild3Element.None ? element : PrimaryElementOf(mask);
            RecordElementalWardActivation(memberIndex, recordElem);
        }
        return afterWard;
    }

    private bool TryAutoReload(Wild3PartyMember actor)
    {
        if (actor.Hp <= 0 || actor.Bullets > 0 || SkillRank(actor, Wild3PersonalSkill.AutoReload) <= 0) return false;
        int idx = World.Party.IndexOf(actor);
        // SCUS_972.03 0x00214794..0x00214900: blocked by Sleep/Paralysis/Glass/Bronze==5/Confusion and vehicles.
        if (idx >= 0 && IsPartyIncapacitatedForReflexSkill(idx, actor)) return false;
        // SCUS_972.03 0x0021491C..0x002149A4: rand() % 16 < (PS#27_rank * 3 + (Luck - 2)).
        if (_random.Next(16) >= RetailLuck32Threshold(SkillRank(actor, Wild3PersonalSkill.AutoReload), LuckTierOf(actor))) return false;
        actor.Bullets = actor.MaxBullets;
        LastAutoReloadTriggered = true;
        if (idx >= 0) RecordPersonalSkillActivation(idx, 27);
        _log.Add($"{actor.Name}'s Auto-Reload refilled their ARM!");
        return true;
    }

    private bool TryRollDefNull(Wild3PartyMember actor, bool isCounterattack = false)
    {
        // SCUS_972.03 0x002101B0..0x00210584: #28 DEF Null triggers ONLY on ActionKind == 0 (Physical),
        // and is suppressed on Counterattack (0x210220), Confusion (0x210478), System Chronos/Duel (0x210494), and incapacitation.
        if (isCounterattack || SystemChronosActive || actor.Status.HasFlag(Wild3Status.Confusion)) return false;
        int idx = World.Party.IndexOf(actor);
        if (idx >= 0 && IsPartyIncapacitatedToAct(idx, actor)) return false;
        if (SkillRank(actor, Wild3PersonalSkill.DefNull) <= 0) return false;
        if (_random.Next(32) >= RetailDefNullThreshold(SkillRank(actor, Wild3PersonalSkill.DefNull), LuckTierOf(actor))) return false;
        LastAttackDefNull = true;
        if (idx >= 0) RecordPersonalSkillActivation(idx, 28);
        return true;
    }

    /// <summary>
    /// True when <paramref name="memberIndex"/> is currently controlled by retail Auto Battle (<c>SCUS_972.03</c>
    /// <c>0x00188B78..0x00188BB4</c> &amp; <c>0x0025AE00..0x0025AE40</c>: <c>actor[+9914] != 0</c> whenever Auto Battle is active).
    /// </summary>
    public bool IsMemberUnderAutoBattle(int memberIndex) =>
        memberIndex >= 0 && memberIndex < World.Party.Count && World.IsAutoBattleActive;

    /// <summary>
    /// Checks retail Inertia Cancel eligibility (<c>SCUS_972.03 0x00155800..0x00155964</c> &amp; <c>0x00156880..0x00156A40</c>):
    /// rejects once-per-round repeats (<c>+10828</c>), Auto Battle (<c>+9914 != 0</c>), Guard (<c>ActionId == 3</c>),
    /// Accelerator (<c>62(s1) != 0</c>), Gatling continuation shots (<c>68(s1) == 0</c>), auto-triggered/counter steps
    /// (<c>72(s1) != 0</c>), and Misery or &lt;25 FP without <c>#30 Power Cancel</c>.
    /// </summary>
    public bool CanPartyCancelCommand(
        int memberIndex,
        Wild3BattleCommandKind? queuedKind = null,
        bool isAccelerated = false,
        bool isGatlingContinuation = false,
        bool isCounterOrAutoTriggered = false)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || memberIndex < 0 || memberIndex >= World.Party.Count) return false;
        // SCUS_972.03 0x00155834 / 0x00156A78: each Drifter can Cancel at most once per round (+10828).
        if (_canceledThisRound.Contains(memberIndex)) return false;
        // SCUS_972.03 0x00155940 / 0x0015695C: Auto Battle (+9914 != 0) forbids mid-round Inertia Cancel.
        if (IsMemberUnderAutoBattle(memberIndex)) return false;
        // SCUS_972.03 0x00156970..0x001569DC: Guard (ActionId==3), Accelerator (62(s1)!=0), Gatling continuation (68(s1)==0), and counter/auto steps (72(s1)!=0) cannot be cancelled.
        if (queuedKind == Wild3BattleCommandKind.Guard || queuedKind == Wild3BattleCommandKind.Accelerator || isAccelerated || isGatlingContinuation || isCounterOrAutoTriggered)
            return false;
        Wild3PartyMember actor = World.Party[memberIndex];
        if (actor.Hp <= 0 || IsPartyIncapacitatedToAct(memberIndex, actor)) return false;
        int pcRank = SkillRank(actor, Wild3PersonalSkill.PowerCancel);
        // SCUS_972.03 0x0015584C..0x00155914: Misery (+0x2714) blocks Cancel and Cancel costs 25 FP UNLESS #30 Power Cancel (0x1E) is learned.
        if (pcRank <= 0 && IsHeartbroken(actor)) return false;
        return actor.Fp >= RetailCancelFpCost(pcRank);
    }

    /// <summary>
    /// Cancels a queued Force/turn command (<c>SCUS_972.03</c> <c>0x0015584C..0x00156AE4</c>): spends 25 FP unless
    /// <c>#30 Power Cancel</c> is learned (0 FP cost, usable even below 25 FP).
    /// </summary>
    public bool PartyCancelCommand(
        int memberIndex,
        Wild3BattleCommandKind? queuedKind = null,
        bool isAccelerated = false,
        bool isGatlingContinuation = false,
        bool isCounterOrAutoTriggered = false)
    {
        if (!CanPartyCancelCommand(memberIndex, queuedKind, isAccelerated, isGatlingContinuation, isCounterOrAutoTriggered)) return false;
        Wild3PartyMember actor = World.Party[memberIndex];
        int pcRank = SkillRank(actor, Wild3PersonalSkill.PowerCancel);
        actor.Fp -= RetailCancelFpCost(pcRank);
        _canceledThisRound.Add(memberIndex);
        if (pcRank > 0) RecordPersonalSkillActivation(memberIndex, 30);
        return true;
    }

    /// <summary>
    /// Retail critical hit multiplier (<c>SCUS_972.03</c> <c>0x216270..0x2162D4</c> &amp; <c>0x213958..0x2139DC</c>):
    /// <c>(int)(baseDamage * (2.0f + 0.25f * (criticalHitRank + sosCriticalRank)))</c> using <c>#22 Critical Hit</c>
    /// and <c>#32 SOS Critical</c> (when in SOS).
    /// </summary>
    public static int RetailCriticalDamage(int baseDamage, int criticalHitRank = 0, int sosCriticalRank = 0) =>
        Math.Max(1, (int)(baseDamage * (2.0f + 0.25f * (Math.Max(0, criticalHitRank) + Math.Max(0, sosCriticalRank)))));

    /// <summary>
    /// Shared retail 32-sided luck/skill threshold (<c>SCUS_972.03</c> <c>0x214478</c> <c>#23 Counterattack</c>,
    /// <c>0x204A1C</c> <c>#24 ATT Blocker</c>, <c>0x14D010</c> <c>#25 Defender</c>):
    /// triggers when <c>rand() % 32 &lt; (luckTier - 2) + skillRank * 3</c>.
    /// </summary>
    public static int RetailLuck32Threshold(int skillRank, int luckTier = 2) =>
        skillRank <= 0 ? 0 : Math.Max(0, (luckTier - 2) + skillRank * 3);

    /// <summary>
    /// Retail Counterattack trigger threshold out of 32 (<c>SCUS_972.03</c> <c>0x214478..0x214510</c>):
    /// <c>rand() % 32 &lt; (luckTier - 2) + counterRank * 3</c> using Personal Skill <c>#23</c> (<c>0x17 Counterattack</c>).
    /// </summary>
    public static int RetailCounterattackThreshold(int counterRank, int luckTier = 2) =>
        (luckTier - 2) + Math.Max(0, counterRank) * 3;

    /// <summary>
    /// Retail <c>#39 FP Save</c> Arcana FP cost (<c>SCUS_972.03</c> <c>0x0024BCC0..0x0024BCE4</c>):
    /// <c>baseFpCost * (8 - clamp(fpSaveRank, 0, 4)) / 8</c> (-12.5% per rank, -50% at rank 4).
    /// </summary>
    public static int RetailFpSaveCost(int baseFpCost, int fpSaveRank = 0) =>
        baseFpCost <= 0 ? baseFpCost : baseFpCost * (8 - Math.Clamp(fpSaveRank, 0, 4)) / 8;

    /// <summary>
    /// Retail <c>#44 Arcana Blocker</c> FP threshold (<c>SCUS_972.03</c> <c>0x00203C98..0x00203D5C</c>):
    /// Rank 1 requires FP &gt;= 100, Rank 2 &gt;= 75, Rank 3 &gt;= 50, Rank 4 &gt;= 25.
    /// </summary>
    public static bool RetailArcanaBlockerTriggers(int fp, int arcanaBlockerRank) => arcanaBlockerRank switch
    {
        <= 0 => false,
        1 => fp >= 100,
        2 => fp >= 75,
        3 => fp >= 50,
        _ => fp >= 25,
    };

    /// <summary>
    /// Retail <c>#41 Regeneration</c> 100-FP heal (<c>SCUS_972.03</c> <c>0x001FE000..0x001FE078</c>):
    /// <c>maxHp * regenerationRank / 10</c> (10% MaxHP at rank 1, 20% at rank 2).
    /// </summary>
    public static int RetailRegenerationHeal(int maxHp, int regenerationRank) =>
        maxHp <= 0 || regenerationRank <= 0 ? 0 : maxHp * Math.Max(0, regenerationRank) / 10;

    /// <summary>
    /// Retail <c>#29 Resurrection</c> trigger threshold out of 32 (<c>SCUS_972.03</c> <c>0x001FEF88..0x001FEFB8</c>):
    /// <c>rand() % 32 &lt; luckTier + resurrectionRank</c> (requires <c>FP &gt; 0</c>).
    /// </summary>
    public static int RetailResurrectionThreshold(int resurrectionRank, int luckTier = 2) =>
        resurrectionRank <= 0 ? 0 : Math.Max(0, luckTier + resurrectionRank);

    /// <summary>
    /// Retail <c>#29 Resurrection</c> revived HP (<c>SCUS_972.03</c> <c>0x001FF0CC..0x001FF130</c>):
    /// <c>max(1, maxHp * currentFp / 100)</c> when <c>currentFp &gt; 0</c>.
    /// </summary>
    public static int RetailResurrectionHp(int maxHp, int currentFp) =>
        maxHp <= 0 || currentFp <= 0 ? 0 : Math.Max(1, maxHp * Math.Min(100, currentFp) / 100);

    private bool TryResurrectOnKo(int memberIndex, Wild3PartyMember target)
    {
        if (target.Hp > 0) return false;
        int idx = memberIndex >= 0 ? memberIndex : World.Party.IndexOf(target);
        // SCUS_972.03 0x001FEE78..0x001FEEF4 & 0x001530B0: #29 Resurrection is skipped if no other party member
        // is alive (total party wipe -> immediate Defeat) or in Sandcraft/Lombardia battles (0x58E340 & 0x2000),
        // except scripted Formation 32 (0x20).
        bool canAttemptResurrection = !IsSandcraftBattle && !IsLombardiaBattle
            && (HasOtherLivingPartyMember(idx) || FormationId == 32);
        bool resurrected = false;
        if (canAttemptResurrection
            && SkillRank(target, Wild3PersonalSkill.Resurrection) > 0 && target.Fp > 0
            && _random.Next(32) < RetailResurrectionThreshold(SkillRank(target, Wild3PersonalSkill.Resurrection), LuckTierOf(target)))
        {
            int resMax = EffectiveBattleMaxHp(target);
            target.Hp = Math.Min(resMax, RetailResurrectionHp(resMax, target.Fp));
            target.Status &= ~Wild3Status.Fallen;
            LastAttackResurrected = true;
            if (idx >= 0) RecordPersonalSkillActivation(idx, 29);
            _log.Add($"{target.Name}'s Resurrection restored {target.Hp} HP!");
            resurrected = true;
        }
        // SCUS_972.03 0x001FF174 -> 0x001FF178..0x001FF214: Resurrection has NO bypass branch around 0x001FF200;
        // BOTH confirmed KO and Resurrection zero target FP to 0 and roll Luck transition Mode 3 (downward-only penalty).
        target.Fp = 0;
        target.Luck = Wild3World.RetailRollLuckTransition(target.Luck, 3, _random);
        return resurrected;
    }

    public int ResolveArcanaCost(int memberIndex, int baseFpCost) =>
        memberIndex >= 0 && memberIndex < World.Party.Count
            ? RetailFpSaveCost(baseFpCost, SkillRank(World.Party[memberIndex], Wild3PersonalSkill.FpSave))
            : baseFpCost;

    /// <summary>
    /// Retail elemental weakness multiplier (<c>SCUS_972.03</c> <c>0x2134EC..0x213554</c>):
    /// <c>(int)(baseDamage * (3.0f + 0.25f * weaknessRank))</c> using Personal Skill <c>#40</c> (<c>0x28 Weakness</c>).
    /// </summary>
    public static int RetailWeaknessDamage(int baseDamage, int weaknessRank = 0) =>
        Math.Max(1, (int)(baseDamage * (3.0f + 0.25f * Math.Max(0, weaknessRank))));

    private int FindEnemyIndex(Wild3Enemy target)
    {
        for (int i = 0; i < _enemies.Count; i++)
            if (ReferenceEquals(_enemies[i], target)) return i;
        return -1;
    }

    private int ApplyEnemyDamage(Wild3Enemy target, int damage, bool wakeSleep = false, bool isMagic = false, Wild3Element element = Wild3Element.None, bool bypassMagicImmune = false, bool bypassFieldZonePenalty = false, bool bypassPhysicalImmune = false, bool isGatling = false, bool isGatlingContinuation = false)
    {
        if (target.ScriptedInvulnerable || target.Airborne) return 0;
        int enemyIdx = FindEnemyIndex(target);
        // SCUS_972.03 0x00204B28/0x0020CDD4 (Kind==0 PhysicalImmune; Kind!=0 bypasses) & 0x00204B84/0x0020D5A0 (Kind==1 MagicImmune; Kind==2/3/4 bypass).
        if ((!isMagic && !bypassPhysicalImmune && IsEnemyPhysicallyImmune(target)) || (isMagic && !bypassMagicImmune && target.IsMagicImmune))
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIdx, target, 0, isMagic, element);
            return 0;
        }
        // SCUS_972.03 0x0015C92C..0x0015C9B0: Zone 8 Defense Field divides Kind==0 physical damage by 5; Zone 9 Resistance Field divides Kind==1/3 magic/summon damage by 5 (Kind==4 Gems bypass).
        if (damage > 0 && !bypassFieldZonePenalty && ((ActiveFieldZone == Wild3BattleFieldZone.DefenseField && !isMagic)
            || (ActiveFieldZone == Wild3BattleFieldZone.ResistanceField && isMagic)))
            damage /= 5;
        // SCUS_972.03 0x0015C9B4..0x0015CA84 (foot/horseback: Level*1000 cap, 100,000 global clamp)
        // vs 0x0015C5E4 / 0x0015C764 (Sandcraft / Lombardia: 999,999 global clamp, no Level*1000 cap).
        if (damage > 0)
        {
            if (!IsSandcraftBattle && !IsLombardiaBattle
                && target.LastAttackerMemberIndex is >= 0 && target.LastAttackerMemberIndex < World.Party.Count)
            {
                int levelCap = Math.Max(1, World.Party[target.LastAttackerMemberIndex].Level) * 1000;
                if (damage > levelCap) damage = levelCap;
            }
            int globalCap = (IsSandcraftBattle || IsLombardiaBattle) ? 999_999 : 100_000;
            if (damage > globalCap) damage = globalCap;
        }
        // SCUS_972.03 0x0015CA8C -> 0x00245370 boss damage modifiers run AFTER Zone /5 and Level*1000 cap:
        bool scriptedBossInstantKill = false;
        if (damage > 0)
        {
            // SCUS_972.03 0x0024563C..0x00245730: F#34 Tatzelwurm (Jet prologue) stores last hit damage in c2 (-5400(0x5c)),
            // accumulates total damage (>=128 & V[45]==0 -> c1=5 at -5404(0x5c)); Gatling finishes immediately (HP=0),
            // while non-Gatling hits cannot reduce HP below 1.
            if (FormationId == TatzelwurmFormationId)
            {
                SetBattleCounter(2, damage);
                int cum = GetBattleCounter(6) + damage;
                SetBattleCounter(6, cum);
                if (cum >= 128 && !_storyEvent1Triggered && GetBattleCounter(1) < 5) SetBattleCounter(1, 5);
                if (isGatling)
                {
                    _tatzelwurmPartyGuardOrBasicAttack = false;
                    scriptedBossInstantKill = true;
                }
            }
            // SCUS_972.03 0x00245734..0x00245818: F#35 Hobgob Boss (Gallows prologue) accumulates damage (>=108 & !magic & V[45]==0 -> c1=5 at -5404(0x5c));
            // 0x0024440C..0x0024446C then fires c0=1 & Party[0].Fp=100; Arcana/magic on slot 0 deals 2x damage & finishes immediately (HP=0).
            if (FormationId == 35)
            {
                int cum = GetBattleCounter(6) + damage;
                SetBattleCounter(6, cum);
                if (cum >= 108 && !isMagic && !_storyEvent1Triggered && GetBattleCounter(1) < 5) SetBattleCounter(1, 5);
                if (isMagic && enemyIdx == 0) { damage *= 2; scriptedBossInstantKill = true; }
            }
            // SCUS_972.03 0x0024581C..0x00245898: F#36 Goldrake (Clive prologue) accumulates damage;
            // reaching >=238 while V[45]==0 sets c1=5 (-5404(0x5c)) and drops HP=0 (shifting Form 0 -> Form 1 when applicable).
            if (FormationId == GoldrakeFormationId)
            {
                int cum = GetBattleCounter(6) + damage;
                SetBattleCounter(6, cum);
                if (cum >= 238 && !_storyEvent1Triggered && GetBattleCounter(1) < 5)
                {
                    SetBattleCounter(1, 5);
                    scriptedBossInstantKill = true;
                }
            }
            // SCUS_972.03 0x0024589C..0x00245918: F#46 Janus/Romero/Dario restores Romero (slot 0) & Dario (slot 2)
            // to MaxHP before applying party damage and clamps lethal hits to HP-1 while V[46] == 0.
            if (FormationId == 46 && World.ScriptRegisters[46] == 0 && enemyIdx is 0 or 2 && target.Hp > 0)
            {
                target.Hp = target.MaxHp;
                if (damage >= target.Hp) damage = Math.Max(0, target.Hp - 1);
            }
            // F#77 / F#97 / F#100 Melody & Melody Clone (0x002462E0 / 0x00246980 / 0x00246AC0): flat -350 damage shield.
            if ((FormationId == 77 && enemyIdx == 0) || ((FormationId is 97 or 100) && enemyIdx == 1))
            {
                if (FormationId == 77) SetBattleCounter(0, 1);
                damage = Math.Max(0, damage - 350);
            }
            // F#88 Lombardia (0x002465DC..0x0024664C): 0x5BECE8 (1-based current round = BattleRoundCount + 1) % 9 in {7, 8, 0} deals 3x damage.
            if (FormationId == LombardiaFormationId && enemyIdx == 0 && ((BattleRoundCount + 1) % 9) is 7 or 8 or 0)
                damage *= 3;
            // F#313 Gespenst (0x00246D90 at 0x0015CA8C before 0x0015CCD4): Light dissipates shroud so the Light hit itself lands.
            if (FormationId == 313 && enemyIdx == 0 && element == Wild3Element.Light && BattleFlagBit0Set)
            {
                BattleFlagBit0Set = false;
                ActiveFieldZone = Wild3BattleFieldZone.None;
                FieldZoneTurnsRemaining = 0;
                RecordBossGimmick(enemyIdx, $"{target.Name}'s darkness dissipated!");
            }
        }
        // SCUS_972.03 0x0015CCD4..0x0015CD64: while F#313 Gespenst is shrouded in Zone 13 darkness (BattleFlagBit0Set && Zone == 13),
        // non-Light party damage skips HP subtraction (0 damage) until Light or a Zone change clears the darkness.
        if (FormationId == 313 && enemyIdx == 0 && BattleFlagBit0Set && ActiveFieldZone == Wild3BattleFieldZone.Darkness && damage > 0)
            return 0;
        // SCUS_972.03 0x00210024..0x0021006C: fully Bronzed (stage 5) targets take no damage (NO EFFECT!).
        if (target.IsFullyBronzed) return 0;
        // SCUS_972.03 0x00210074..0x002101A8: Glass nullifies non-physical/magic attacks (0x210088 -> NO EFFECT)
        // and shatters immediately on any non-evaded, non-blocked physical hit (0x2100C8 -> clears Glass & instant KO).
        if (target.Status.HasFlag(Wild3Status.Glass))
        {
            if (isMagic) return 0;
            bool clampShatterNonLethal = target.Hp > 0 && (
                (FormationId == 46 && World.ScriptRegisters[46] == 0 && enemyIdx is 0 or 2)
                || (FormationId == AsgardMelodyFormationId && BattleRoundCount == 0)
                || (FormationId == 80 && GetBattleCounter(1) != 0 && enemyIdx + 4 != GetBattleCounter(0))
                || (FormationId == MalikMelodyFormationId && GetBattleCounter(2) != 0 && enemyIdx + 4 != GetBattleCounter(1)));
            if (!clampShatterNonLethal && SystemChronosActive && target.Hp > 0 && enemyIdx >= 0)
            {
                if (FormationId == 80 && GetBattleCounter(1) == 0) { SetBattleCounter(0, enemyIdx + 4); SetBattleCounter(1, 1); }
                else if (FormationId == MalikMelodyFormationId && GetBattleCounter(2) == 0) { SetBattleCounter(1, enemyIdx + 4); SetBattleCounter(2, 1); }
            }
            int shatterDmg = clampShatterNonLethal ? Math.Max(0, target.Hp - 1) : target.Hp;
            target.Status &= ~Wild3Status.Glass;
            target.GlassTurns = 0;
            if (clampShatterNonLethal)
            {
                target.Hp = Math.Max(1, target.Hp - shatterDmg);
            }
            else
            {
                target.Hp = 0;
                target.Status |= Wild3Status.Fallen;
                _log.Add($"{target.Name} shattered from Glass!");
            }
            if (shatterDmg > 0) target.HitsTakenCount++;
            ApplyRetailBossPerHitOnEnemy(enemyIdx, target, shatterDmg, isMagic: false, element, isGatling: isGatling, isGatlingContinuation: isGatlingContinuation);
            return shatterDmg;
        }
        // SCUS_972.03 0x00245700 (F#34 non-Gatling), 0x002457E8 (F#35 non-magic), 0x00245DF0 (F#66 Round 1),
        // 0x002463D0..0x002464A0 (F#80), and 0x002469A4..0x00246A68 (F#97): target survives lethal damage at 1 HP.
        bool clampEnemyNonLethal = !scriptedBossInstantKill && target.Hp > 0 && (
            (FormationId == TatzelwurmFormationId && !isGatling)
            || (FormationId == 35 && !isMagic)
            || (FormationId == AsgardMelodyFormationId && BattleRoundCount == 0)
            || (FormationId == 80 && GetBattleCounter(1) != 0 && enemyIdx + 4 != GetBattleCounter(0))
            || (FormationId == MalikMelodyFormationId && GetBattleCounter(2) != 0 && enemyIdx + 4 != GetBattleCounter(1)));
        // SCUS_972.03 0x0024643C..0x002464A0 (F#80) & 0x00246A0C..0x00246A68 (F#97): under System Chronos, record the first lethal hit
        // immediately so a second enemy cannot also be killed during the same time-stop window.
        if (!clampEnemyNonLethal && SystemChronosActive && target.Hp > 0 && enemyIdx >= 0 && (scriptedBossInstantKill || damage >= target.Hp))
        {
            if (FormationId == 80 && GetBattleCounter(1) == 0) { SetBattleCounter(0, enemyIdx + 4); SetBattleCounter(1, 1); }
            else if (FormationId == MalikMelodyFormationId && GetBattleCounter(2) == 0) { SetBattleCounter(1, enemyIdx + 4); SetBattleCounter(2, 1); }
        }
        target.Hp = scriptedBossInstantKill
            ? 0
            : (clampEnemyNonLethal ? Math.Max(1, target.Hp - damage) : Math.Max(0, target.Hp - damage));
        if (damage > 0)
        {
            target.HitsTakenCount++;
            if (FormationId == TatzelwurmFormationId) _tatzelwurmDamageTaken += damage;
            if (target.MonsterId is NegaFilgaiaHalfAMonsterId or NegaFilgaiaHalfBMonsterId
                && target.LastAttackerMemberIndex is >= 0 and < 4)
            {
                // SCUS_972.03 0x00246DE8..0x00246E2C: F#119 Nega Filgaia split halves add +4 per hit into BattleCounter[0..7] for SF=31 #505 Count Counter.
                int slot = (target.MonsterId - NegaFilgaiaHalfAMonsterId) * 4 + target.LastAttackerMemberIndex;
                SetBattleCounter(slot, GetBattleCounter(slot) + 4);
            }
        }
        ApplyRetailBossPerHitOnEnemy(enemyIdx, target, damage, isMagic, element, isGatling: isGatling, isGatlingContinuation: isGatlingContinuation);
        if (wakeSleep && damage > 0) target.Asleep = false;
        return damage;
    }

    /// <summary>
    /// Retail per-hit party-to-enemy boss state machines (<c>SCUS_972.03 0x00245370..0x0024772C</c>):
    /// <c>F#49 Trask</c> Fire+Ice shell shatter, <c>F#71 Asgard</c> Thunder crit barrier shatter,
    /// <c>F#74/76/90/100 Leehalt</c> counter-echo damage tracking, <c>F#81 Buer</c> Light form shift,
    /// <c>F#86 Chameleon Man</c> camouflage break, <c>F#98 Ose</c> Ice form shift, <c>F#104 Hydra</c> Fire enrage,
    /// <c>F#165 Bamulvris</c> Fire/Ice scaling, <c>F#170 Death Mask</c> &lt;10% Form 1 shift,
    /// <c>F#313 Gespenst</c> Light flag clear, <c>F#122</c> 4-body opposite-element adaptation, and <c>F#124/125</c> escalation.
    /// </summary>
    private void ApplyRetailBossPerHitOnEnemy(int enemyIdx, Wild3Enemy target, int damage, bool isMagic, Wild3Element element, bool isGatling = false, bool isGatlingContinuation = false)
    {
        if (enemyIdx < 0) return;
        switch (FormationId)
        {
            // F#49 Trask (0x00245960..0x00245B8C): Fire heats shell (c0=1), followed by Ice thermal-shocks & shatters shell (c0=10), dropping DEF and clearing resistances.
            case 49 when enemyIdx == 0 && damage > 0 && GetBattleCounter(0) != 10:
            {
                int shellState = GetBattleCounter(0);
                if (element == Wild3Element.Fire)
                {
                    if (shellState == 0)
                    {
                        SetBattleCounter(0, 1);
                        RecordBossGimmick(enemyIdx, $"{target.Name}'s shell glows red-hot!");
                    }
                    else
                    {
                        SetBattleCounter(0, 0);
                    }
                }
                else if (element == Wild3Element.Ice && shellState == 1)
                {
                    SetBattleCounter(0, 10);
                    // SCUS_972.03 0x00245B34..0x00245B4C: restores BattleCounter[1] directly (retail Trask base DEF is 0).
                    target.SetBaseStats(defense: GetBattleCounter(1));
                    foreach (Wild3Element el in AllRetailElements)
                        if (target.AffinityOf(el) == Wild3Affinity.Resist)
                            target.SetElementAffinity(el, Wild3Affinity.Normal);
                    RecordBossGimmick(enemyIdx, $"{target.Name}'s shell shattered!");
                }
                else if (shellState == 1 && element != Wild3Element.None)
                {
                    SetBattleCounter(0, 0);
                }
                break;
            }
            // F#71 Asgard + Janus (0x00245FE0..0x002460EC): Thunder weakness/critical hit shatters Asgard's barrier (c0=1).
            case 71 when enemyIdx == 0 && GetBattleCounter(0) == 0 && element == Wild3Element.Thunder
                && (LastElementalAffinity == Wild3Affinity.Weak || LastAttackCritical):
            {
                SetBattleCounter(0, 1);
                target.DefenseBoosted = false;
                target.MagicDefenseBoosted = false;
                // SCUS_972.03 0x00246068..0x002460D8: restores saved RFX (c1), DEF (c2), MGR (c3) from 0x00241A70.
                target.SetBaseStats(defense: GetBattleCounter(2), magicDefense: GetBattleCounter(3), reflex: GetBattleCounter(1));
                target.Slot1CounterDisarmed = true;
                RecordBossGimmick(enemyIdx, $"{target.Name}'s barrier shattered!");
                break;
            }
            // F#74 / F#76 Leehalt (SCUS_972.03 0x002461F0..0x00246244 & 0x001507C0):
            // CommandType == 2 (Gatling) continuation bullets (68(s3) == 0) accumulate BattleCounter[1] += damage;
            // Gatling shot #1 (68(s3) == 1) and all non-Gatling hits (physical or magic) overwrite BattleCounter[1] = damage.
            // (F#75 Balazs shell trigger 0x0024626C..0x002462DC fires on Balazs executing AI Slot 1 in ApplyBossEnemyDamageModifiers.)
            case 74 or 76 when enemyIdx == 0 && damage > 0:
                SetBattleCounter(1, isGatling && isGatlingContinuation ? GetBattleCounter(1) + damage : damage);
                break;
            case 90 or 100 when enemyIdx == 0 && damage > 0:
                SetBattleCounter(1, damage);
                break;

            // F#81 Buer (0x002464A4..0x0024652C): Light element shifts Buer Form 0 -> Form 1 preserving HP.
            case BuerFormationId when enemyIdx == 0 && element == Wild3Element.Light && GetBattleCounter(0) == 0:
            {
                SetBattleCounter(0, 1);
                if (target.Alive && target.Forms.Count >= 2 && target.CurrentFormIndex == 0
                    && target.TransformToForm(1, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = enemyIdx;
                    LastTransformedFormIndex = 1;
                    RecordBossGimmick(enemyIdx, $"{target.Name} recoiled from the light!");
                }
                break;
            }
            // F#86 Chameleon Man (0x00246530..0x002465D8): damaging hit breaks Mimetic Stealth camouflage (c0=1) and clears PhysicalGuard (0x04).
            case ChameleonManFormationId when enemyIdx == 0 && damage > 0 && GetBattleCounter(0) == 0:
                SetBattleCounter(0, 1);
                target.ScriptedInvulnerable = false;
                target.TraitFlags &= ~Wild3MonsterTraits.PhysicalGuard;
                RecordBossGimmick(enemyIdx, $"{target.Name}'s camouflage broke!");
                break;

            // F#98 Ose (0x00246AE4..0x00246B90): Ice element damage shifts Form 0 -> Form 1 for 3 rounds (c0=1, c1=3).
            case OseFormationId when enemyIdx == 0 && element == Wild3Element.Ice && damage > 0 && GetBattleCounter(0) == 0:
            {
                SetBattleCounter(0, 1);
                SetBattleCounter(1, 3);
                if (target.Alive && target.Forms.Count >= 2 && target.CurrentFormIndex == 0
                    && target.TransformToForm(1, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = enemyIdx;
                    LastTransformedFormIndex = 1;
                    RecordBossGimmick(enemyIdx, $"{target.Name}'s armor froze brittle!");
                }
                break;
            }
            // F#104 Hydra (0x00246C28..0x00246CA8): Fire hits increment enrage counter c0 (max 6).
            case 104 when enemyIdx == 0 && element == Wild3Element.Fire && damage > 0 && GetBattleCounter(0) < 6:
            {
                int next = GetBattleCounter(0) + 1;
                SetBattleCounter(0, next);
                RecordBossGimmick(enemyIdx, $"{target.Name} raged from the flames! (x{next})");
                break;
            }
            // F#165 Bamulvris (0x002460F0..0x00246188): Fire increments c1 (Slot 0 boost), Ice increments c2 (Slot 1 boost).
            case 165 when enemyIdx == 0 && damage > 0:
                if (element == Wild3Element.Fire) IncrementBattleCounter(1);
                else if (element == Wild3Element.Ice) IncrementBattleCounter(2);
                break;

            // F#170 Death Mask (0x00246CF4..0x00246D8C): <10% HP in Form 0 shifts to Form 1 preserving HP.
            case 170 when enemyIdx == 0 && damage > 0 && target.Alive && target.CurrentFormIndex == 0 && target.Forms.Count >= 2:
            {
                if ((long)target.Hp * 100 / Math.Max(1, target.MaxHp) < 10 && target.TransformToForm(1, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = enemyIdx;
                    LastTransformedFormIndex = 1;
                    RecordBossGimmick(enemyIdx, $"{target.Name} shifted into final form!");
                }
                break;
            }
            // F#313 Gespenst (0x00246D90..0x00246DE4): Light element clears BattleFlagBit0 (0x58E8B0 & ~1).
            case 313 when enemyIdx == 0 && element == Wild3Element.Light:
                BattleFlagBit0Set = false;
                ActiveFieldZone = Wild3BattleFieldZone.None;
                FieldZoneTurnsRemaining = 0;
                RecordBossGimmick(enemyIdx, $"{target.Name}'s darkness dissipated!");
                break;

            // F#122 Nega Filgaia 4-Body Elemental Clones (0x00246E7C..0x0024723C): hit element becomes Null, opposite element becomes Weak.
            case 122 when element != Wild3Element.None:
            {
                Wild3Element opp = OppositeRetailElement(element);
                foreach (Wild3Element el in AllRetailElements)
                    target.SetElementAffinity(el, Wild3Affinity.Normal);
                target.SetElementAffinity(element, Wild3Affinity.Null);
                if (opp != Wild3Element.None)
                {
                    target.SetElementAffinity(opp, Wild3Affinity.Weak);
                    target.WeakElement = opp;
                }
                RecordBossGimmick(enemyIdx, $"{target.Name} adapted to {element}!");
                break;
            }
            // F#124 / F#125 Nega Filgaia (0x002473DC..0x0024772C): elemental hits escalate affinity (Weak->Normal->Resist->Null->Absorb).
            case 124 or 125 when element != Wild3Element.None:
                EscalateNegaFilgaiaElement(target, element, allowAbsorb: FormationId == 125);
                break;
        }
        // SCUS_972.03 0x00247B70..0x00247F90: per-MonsterId on-hit combat gimmicks (all 6 retail species).
        switch (target.MonsterId)
        {
            // 0x00247B94..0x00247BA8 -> 0x00247F0C..0x00247F8C: M#62 Quox & M#64 Vermithrax shift Form 0 -> Form 1 below 50% HP while alive (preserving HP).
            case 62 or 64 when damage > 0 && target.Alive && target.CurrentFormIndex == 0 && target.Forms.Count >= 2:
                if ((long)target.Hp * 100 / Math.Max(1, target.MaxHp) < 50 && target.TransformToForm(1, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = enemyIdx;
                    LastTransformedFormIndex = 1;
                    RecordBossGimmick(enemyIdx, $"{target.Name} shifted into Form 2!");
                }
                break;

            // 0x00247BDC -> 0x00247BF0..0x00247C34: M#87 Trilobite gains +10 RFX (+0x26E4 / BTLMON +0x24) permanently on each damaging party hit.
            case 87 when damage > 0 && target.LastAttackerMemberIndex is >= 0 and < 4:
                target.SetBaseStats(reflex: target.Reflex + 10);
                RecordBossGimmick(enemyIdx, $"{target.Name} sped up (+10 RFX)!");
                break;

            // 0x00247BD0 -> 0x00247C38..0x00247CCC: M#33 Basilisk inflicts contact Poison on physical ARM hits (gated by Status Guard & Poison Ward).
            case 33 when !isMagic && !IsVehicleBattle && damage > 0 && target.LastAttackerMemberIndex is >= 0 and < 4:
                if (TryApplyContactStatusToParty(target.LastAttackerMemberIndex, Wild3Status.Poison))
                    RecordBossGimmick(enemyIdx, $"{World.Party[target.LastAttackerMemberIndex].Name} was poisoned on contact with {target.Name}!");
                break;

            // 0x00247BC4 -> 0x00247CD0..0x00247DA8: M#182 Walking Dead inflicts contact Paralysis (Luck-scaled duration) on non-Gatling physical hits,
            // skipping attackers Synchronized (+0x279C) with Walking Dead.
            case 182 when !isMagic && !isGatling && !IsVehicleBattle && damage > 0 && target.LastAttackerMemberIndex is >= 0 and < 4:
                if (!(_synchronizedEnemyToAlly.TryGetValue(enemyIdx, out int syncMember) && syncMember == target.LastAttackerMemberIndex)
                    && TryApplyContactStatusToParty(target.LastAttackerMemberIndex, Wild3Status.Paralysis))
                    RecordBossGimmick(enemyIdx, $"{World.Party[target.LastAttackerMemberIndex].Name} was paralyzed on contact with {target.Name}!");
                break;

            // 0x00247BBC -> 0x00247DAC..0x00247EB8: M#106 Black Chameleon swaps Fire <-> Ice Weak (0x01) / Null (0x04) whenever damaged by its weakness.
            case 106 when damage > 0 && LastElementalAffinity == Wild3Affinity.Weak:
                if (target.AffinityOf(Wild3Element.Ice) == Wild3Affinity.Weak)
                {
                    target.SetElementAffinity(Wild3Element.Ice, Wild3Affinity.Null);
                    target.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                    target.WeakElement = Wild3Element.Fire;
                    RecordBossGimmick(enemyIdx, $"{target.Name} shifted weakness to Fire!");
                }
                else if (target.AffinityOf(Wild3Element.Fire) == Wild3Affinity.Weak)
                {
                    target.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Null);
                    target.SetElementAffinity(Wild3Element.Ice, Wild3Affinity.Weak);
                    target.WeakElement = Wild3Element.Ice;
                    RecordBossGimmick(enemyIdx, $"{target.Name} shifted weakness to Ice!");
                }
                break;

            // 0x00247BB8 -> 0x00247EBC..0x00247F08: M#10 Thunderdrake clears PhysicalImmune (0x08) strictly on Active50 (5) or Active100 (6) elemental trigger.
            case 10 when target.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalImmune)
                && LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100:
                target.TraitFlags &= ~Wild3MonsterTraits.PhysicalImmune;
                RecordBossGimmick(enemyIdx, $"{target.Name}'s physical barrier shattered!");
                break;
        }
    }

    private bool TryApplyContactStatusToParty(int memberIndex, Wild3Status status)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return false;
        if (IsHorsebackBattle && (status & HorsebackBlockedStatuses) != Wild3Status.None) return false;
        Wild3PartyMember attacker = World.Party[memberIndex];
        // SCUS_972.03 0x0020F9C0..0x0020FA9C: Glass (+0x2716) and Full Bronze (stage 5, +0x2719==5) block all status infliction;
        // 0x0020B738: already-Bronzed combatants do not stack Bronze stage on re-infliction.
        if (attacker.Hp <= 0 || attacker.Status.HasFlag(status)
            || attacker.Status.HasFlag(Wild3Status.Glass) || IsPartyFullyBronzed(memberIndex))
            return false;
        if (Wild3World.ResolveGear(attacker.EquippedGearId).Immunity.HasFlag(status)
            || _fullGuarding.Contains(memberIndex)
            || _statusLockBuff.ContainsKey(memberIndex))
            return false;
        if (CanStatusGuardBlock(memberIndex, attacker))
        {
            RecordPersonalSkillActivation(memberIndex, 56);
            return false;
        }
        int susceptibility = EffectiveStatusSusceptibility(attacker, status);
        if (susceptibility <= 0 || (susceptibility < 100 && _random.Next(100) >= susceptibility))
        {
            RecordStatusWardActivation(memberIndex, status);
            return false;
        }
        attacker.Status |= status;
        // SCUS_972.03 0x0020B4AC..0x0020B788 & 0x00218F00..0x00218F8C: temporary timers + Glass/Bronze5 FP zero & buff strip.
        if (status is Wild3Status.Sleep or Wild3Status.Paralysis or Wild3Status.Confusion)
            _partyStatusTurns[(memberIndex, status)] = RetailTemporaryStatusDuration(LuckTierOf(attacker));
        else if (status == Wild3Status.Glass)
        {
            attacker.Fp = 0;
            _partyStatusTurns[(memberIndex, Wild3Status.Glass)] = 2;
            ClearPartyTemporaryBuffs(memberIndex);
        }
        else if (status == Wild3Status.Bronze)
        {
            int nextStage = Math.Clamp((_partyBronzeStage.TryGetValue(memberIndex, out int cur) ? cur : 0) + 1, 1, 5);
            _partyBronzeStage[memberIndex] = nextStage;
            if (nextStage >= 5) { attacker.Fp = 0; ClearPartyTemporaryBuffs(memberIndex); }
            EvaluateOutcome();
        }
        SyncDrifterStateToBoundEnemies(memberIndex);
        return true;
    }

    /// <summary>True when the most recent <see cref="PartyHealEnemy"/> reversed into Undead damage or instant KO (<c>BTLMON.BIN +0x66 UndeadRate</c>).</summary>
    public bool LastHealEnemyReversedUndead { get; private set; }

    /// <summary>
    /// Applies a healing spell or item to enemy <paramref name="enemyIndex"/>: heals living enemies (and feeds
    /// <c>F#64 Olivier</c> up to his 8-heal <c>-999,999</c> overfeed self-destruct, <c>SCUS_972.03 0x00245E6C</c>),
    /// or deals Undead heal-reversal damage / instant KO when <see cref="Wild3Enemy.UndeadRate"/> &gt; 0
    /// (<c>SCUS_972.03 0x00210B80</c>). Returns positive HP healed, or negative damage dealt on Undead reversal.
    /// </summary>
    public int PartyHealEnemy(int memberIndex, int enemyIndex, int healAmount, int fpCost = 0, bool isRevive = false, bool isMagicHeal = false)
    {
        LastHealEnemyReversedUndead = false;
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, fpCost) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        actor.Fp = Math.Max(0, actor.Fp - fpCost);
        int amount = Math.Max(1, healAmount);
        if (target.UndeadRate > 0)
        {
            LastHealEnemyReversedUndead = true;
            if (isRevive)
            {
                int rate = target.EffectiveVulnerability(target.UndeadRate);
                if (rate > 0 && (rate >= 100 || _random.Next(100) < rate))
                {
                    int hpWas = target.Hp;
                    target.Hp = 0;
                    _log.Add($"{actor.Name}'s revive purified Undead {target.Name}!");
                    Turn++;
                    EvaluateOutcome();
                    return -Math.Max(1, hpWas);
                }
            }
            int dmg = ApplyEnemyDamage(target, amount, wakeSleep: true, isMagic: isMagicHeal);
            _log.Add($"{actor.Name}'s heal damaged Undead {target.Name} for {dmg}!");
            Turn++;
            EvaluateOutcome();
            return -dmg;
        }
        // SCUS_972.03 0x0015CBF0..0x0015CC30: holding #146 Corpse Ring rewrites any party-originated battle heal (damage < 0)
        // into positive damage = target.Hp - 1, dropping the living target to 1 HP instead of healing.
        if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0)
        {
            int ringDmg = Math.Max(0, target.Hp - 1);
            target.Hp -= ringDmg;
            if (ringDmg > 0)
            {
                TotalDamageDealt += ringDmg;
                target.HitsTakenCount++;
            }
            _log.Add($"Corpse Ring reduced {target.Name} to 1 HP (-{ringDmg})!");
            Turn++;
            EvaluateOutcome();
            return -ringDmg;
        }
        // SCUS_972.03 0x0015C968..0x0015C9B0: Zone 9 ResistanceField divides Kind==1/3 magic/summon heals by 5.
        if (isMagicHeal && ActiveFieldZone == Wild3BattleFieldZone.ResistanceField)
            amount /= 5;
        int actual = target.Status.HasFlag(Wild3Status.Disease) ? 0 : Math.Min(amount, Math.Max(0, target.MaxHp - target.Hp));
        target.Hp += actual;
        if (FormationId == 64 && enemyIndex == 0)
        {
            int feeds = GetBattleCounter(1) + 1;
            SetBattleCounter(1, feeds);
            if (feeds >= 8)
            {
                target.Hp = 0;
                RecordBossGimmick(enemyIndex, $"{target.Name} burst from overfeeding!");
            }
            else
            {
                RecordBossGimmick(enemyIndex, $"{target.Name} grew larger! ({feeds}/8)");
            }
        }
        Turn++;
        EvaluateOutcome();
        return actual;
    }

    /// <summary>Casts <c>Heal</c> or <c>Revive</c> Arcana cross-side onto enemy <paramref name="enemyIndex"/> (Olivier feed / Undead reversal).</summary>
    public int PartyHealArcanaOnEnemy(int memberIndex, int enemyIndex, int fpCost = 12, bool isRevive = false)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        LastAttackNullifiedByTrait = false;
        if (target.IsMagicImmune)
        {
            _invisible.Remove(memberIndex);
            actor.Fp -= effCost;
            LastAttackNullifiedByTrait = true;
            _log.Add($"{target.Name} nullified magic!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        int mag = Math.Max(1, EffectivePartyMagicWithMedium(memberIndex, actor, useSpellPower: false));
        // SCUS_972.03 0x00212068..0x002120CC: Action #31 Heal uses (MAG * 3 / 2) * (80..119) / 100.
        int amount = Math.Max(1, ((mag * 3) / 2) * (80 + _random.Next(40)) / 100);
        return PartyHealEnemy(memberIndex, enemyIndex, amount, effCost, isRevive, isMagicHeal: true);
    }

    /// <summary>Uses a retail healing/revive item (<c>Heal Berry</c>, <c>Mega Berry</c>, <c>Potion Berry</c>, <c>Revive Fruit</c>, <c>Ambrosia</c>) cross-side onto enemy <paramref name="enemyIndex"/>.</summary>
    public int PartyUseHealItemOnEnemy(int memberIndex, int itemId, int enemyIndex)
    {
        int qty = World.GetItemCount(itemId);
        if (qty <= 0) return 0;
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        int gtRank = SkillRank(actor, Wild3PersonalSkill.GreenThumb);
        int amount = itemId switch
        {
            Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry => RetailBerryHeal(itemId, gtRank),
            Wild3ItemIds.ReviveFruit => RetailReviveFruitHp(target.MaxHp),
            Wild3ItemIds.Ambrosia => 9999,
            _ => 0,
        };
        if (amount <= 0) return 0;
        if (gtRank > 0 && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry)
            RecordPersonalSkillActivation(memberIndex, 48);
        World.SetItemCount(itemId, qty - 1);
        return PartyHealEnemy(memberIndex, enemyIndex, amount, fpCost: 0, isRevive: itemId is Wild3ItemIds.ReviveFruit or Wild3ItemIds.Ambrosia);
    }

    /// <summary>Retail Elemental Active duration roll (<c>SCUS_972.03 0x00206A80</c>): 3..6 turns based on Luck tier (default neutral tier 2).</summary>
    private int RollRetailActiveBoostTurns(int luckTier = 2)
    {
        int shift = luckTier - 2;
        if (_random.Next(10) < 2 - shift) return 3;
        if (_random.Next(10) < 4 - shift) return 4;
        if (_random.Next(10) < 6 - shift) return 5;
        return 6;
    }

    /// <summary>Applies retail physical-only post-DEF additive enemy bonuses: <c>0x26F0</c> Hyper/ATT Up (<c>+100%</c>, <c>0x00213B88</c>) and <c>0x26FC/0x26FD</c> Active50/Active100 (<c>+50%/+100%</c>, <c>0x00213BE8..0x00213C2C</c>).</summary>
    private static int ApplyEnemyPhysicalAdditiveBonuses(Wild3Enemy actor, int baseDamage, bool includeHyper)
    {
        if (baseDamage <= 0) return baseDamage;
        int bonus = 0;
        if (includeHyper) bonus += baseDamage;
        if (actor.ActiveBoostTurns50 > 0) bonus += baseDamage / 2;
        if (actor.ActiveBoostTurns100 > 0) bonus += baseDamage;
        return baseDamage + bonus;
    }

    private int ApplyElementalHit(int baseDamage, Wild3Element element, Wild3Enemy target, int weaknessRank = 0, bool wakeSleep = false, bool isMagic = true, int casterMemberIndex = -1, bool skipElementalZone = false, bool bypassMagicImmune = false, bool bypassFieldZonePenalty = false, bool isGatling = false, bool isGatlingContinuation = false)
    {
        if (target.ScriptedInvulnerable || target.Airborne) return 0;
        int enemyIdx = FindEnemyIndex(target);
        if ((!isMagic && IsEnemyPhysicallyImmune(target)) || (isMagic && !bypassMagicImmune && target.IsMagicImmune))
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIdx, target, 0, isMagic, element);
            return 0;
        }
        // SCUS_972.03 0x002133A8..0x00213454: Fire element (bit 0) ignites Monster IDs 369..372 (Afro/Todd/Cat(?)/Shady) with 0x271B (5% MaxHP EOR burn).
        if (element == Wild3Element.Fire && enemyIdx >= 0 && target.MonsterId is >= 369 and <= 372 && _burningAfroEnemies.Add(enemyIdx))
            _log.Add($"{target.Name} caught fire!");
        Wild3Affinity aff = target.AffinityOf(element);
        LastElementalAffinity = aff;
        // SCUS_972.03 0x00213494..0x002137EC: Elemental Affinity runs FIRST (0x2134E4: Weak 3.0+0.25*PS#40, Resist /3,
        // Null 0, Absorb -dmg, Active50/100 0+surge), and Elemental Field Zone (2.0x / 0.25x, skipped for kind=4) runs SECOND (0x213704).
        switch (aff)
        {
            case Wild3Affinity.Weak:
            {
                int weakActor = casterMemberIndex >= 0 ? casterMemberIndex : target.LastAttackerMemberIndex;
                if (weaknessRank > 0 && weakActor >= 0)
                    RecordPersonalSkillActivation(weakActor, 40);
                int dmg = RetailWeaknessDamage(baseDamage, weaknessRank);
                if (!skipElementalZone) dmg = ApplyElementalZoneMultiplier(dmg, element);
                return ApplyEnemyDamage(target, dmg, wakeSleep, isMagic, element, bypassMagicImmune, bypassFieldZonePenalty, isGatling: isGatling, isGatlingContinuation: isGatlingContinuation);
            }
            case Wild3Affinity.Resist:
            {
                int dmg = baseDamage / 3;
                if (!skipElementalZone) dmg = ApplyElementalZoneMultiplier(dmg, element);
                return ApplyEnemyDamage(target, Math.Max(0, dmg), wakeSleep, isMagic, element, bypassMagicImmune, bypassFieldZonePenalty, isGatling: isGatling, isGatlingContinuation: isGatlingContinuation);
            }
            case Wild3Affinity.Null:
                ApplyRetailBossPerHitOnEnemy(enemyIdx, target, 0, isMagic, element);
                return 0;
            case Wild3Affinity.Active50:
            case Wild3Affinity.Active100:
            {
                int turns = RollRetailActiveBoostTurns();
                if (aff == Wild3Affinity.Active100) target.ActiveBoostTurns100 = turns;
                else target.ActiveBoostTurns50 = turns;
                _log.Add($"{target.Name}'s ability surged!");
                ApplyRetailBossPerHitOnEnemy(enemyIdx, target, 0, isMagic, element);
                return 0;
            }
            case Wild3Affinity.Absorb:
            {
                if (!target.Status.HasFlag(Wild3Status.Disease))
                {
                    int heal = baseDamage;
                    if (!skipElementalZone) heal = ApplyElementalZoneMultiplier(heal, element);
                    heal = Math.Max(0, heal);
                    // SCUS_972.03 0x002476D8..0x00247718: F#125 Nega Filgaia overloads (-999,999 instant KO) if absorbed heal overflows MaxHP!
                    if (FormationId == 125 && target.Hp + heal > target.MaxHp)
                    {
                        target.Hp = 0;
                        RecordBossGimmick(enemyIdx, $"{target.Name} overloaded from elemental absorption!");
                        return 0;
                    }
                    target.Hp = Math.Min(target.MaxHp, target.Hp + heal);
                }
                ApplyRetailBossPerHitOnEnemy(enemyIdx, target, 0, isMagic, element);
                return 0;
            }
            default:
            {
                int dmg = !skipElementalZone ? ApplyElementalZoneMultiplier(baseDamage, element) : baseDamage;
                return ApplyEnemyDamage(target, Math.Max(0, dmg), wakeSleep, isMagic, element, bypassMagicImmune, bypassFieldZonePenalty, isGatling: isGatling, isGatlingContinuation: isGatlingContinuation);
            }
        }
    }

    /// <summary>The power of an ordinary attack, from its action record (records 1 and 2 of 0x468950, power at +6).</summary>
    public const int AttackPower = 2;

    /// <summary>Fires party member <paramref name="memberIndex"/>'s ARM at <paramref name="enemyIndex"/>, consuming 1 bullet and granting +15 FP.</summary>
    private bool TryResolvePartyMember(int memberIndex, out Wild3PartyMember actor, int fpCost = 0)
    {
        actor = null!;
        if (fpCost < 0 || Outcome != Wild3BattleOutcome.Ongoing) return false;
        if (!IsPartyMemberOnField(memberIndex)) return false;
        Wild3PartyMember a = World.Party[memberIndex];
        if (a.Hp <= 0 || (fpCost > 0 && a.Fp < fpCost)) return false;
        actor = a;
        return true;
    }

    private bool TryResolveEnemy(int enemyIndex, out Wild3Enemy enemy)
    {
        enemy = null!;
        if (Outcome != Wild3BattleOutcome.Ongoing) return false;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return false;
        Wild3Enemy e = Enemies[enemyIndex];
        if (!e.Alive) return false;
        enemy = e;
        return true;
    }

    private bool TryResolvePartyPair(int memberIndex, int targetMember, out Wild3PartyMember actor, out Wild3PartyMember target, int fpCost = 0)
    {
        target = null!;
        return TryResolvePartyMember(memberIndex, out actor, fpCost) && TryResolvePartyMember(targetMember, out target);
    }

    private bool TryResolvePartyAndEnemy(int memberIndex, int enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, int fpCost = 0)
    {
        target = null!;
        return TryResolvePartyMember(memberIndex, out actor, fpCost) && TryResolveEnemy(enemyIndex, out target);
    }

    public int PartyAttack(int memberIndex, int enemyIndex) => PartyAttackCore(memberIndex, enemyIndex, ignoreConfusionSkip: false);

    /// <summary>
    /// Retail Foot empty-ARM unarmed melee <c>Attack</c> (<c>Action #2</c>, <c>SCUS_972.03 0x002228C0..0x00222930</c>,
    /// <c>0x002124A4..0x00212508</c>, <c>0x0020425C..0x002042C4</c>): spends 0 bullets and 0 FP, uses unarmed character
    /// ATT (excluding <see cref="Wild3PartyMember.ArmPower"/>) and bare character AIM (excluding <see cref="Wild3PartyMember.ArmAim"/>),
    /// grants +6 FP, and is forbidden on Horseback (<c>BattleFlags &amp; 0x8000</c>).
    /// </summary>
    public int PartyUnarmedAttack(int memberIndex, int enemyIndex)
    {
        LastAttackCritical = false;
        LastAttackEvaded = false;
        LastAttackHitsLanded = 0;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        LastAttackNullifiedByTrait = false;
        LastAttackCriticalInstantKo = false;
        LastDrainBackfireDamage = 0;
        ClearLastEnemyCounter();
        ClearLastBossIntercept();
        if (IsArmJammed || IsHorsebackBattle) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target)) return 0;
        if (IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        target.LastAttackerMemberIndex = memberIndex;
        if (FormationId == TatzelwurmFormationId && enemyIndex == 0) _tatzelwurmPartyGuardOrBasicAttack = true;
        _invisible.Remove(memberIndex);
        if (actor.Status.HasFlag(Wild3Status.Confusion) && _random.Next(100) < 50) { Turn++; return 0; }
        bool isAccelerated = _accelerated.Remove(memberIndex);
        int drifter = ResolveDrifterIndex(actor, memberIndex);
        int luckTier = LuckTierOf(actor);
        int critThreshold = (luckTier - 2) * 2 + 5 + RetailArmCritBonus(drifter, actor.CritLevel);
        bool critSuppressed = SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle
            || actor.Status.HasFlag(Wild3Status.Confusion)
            || target.Status.HasFlag(Wild3Status.Glass)
            || target.IsFullyBronzed
            || IsEnemyPhysicallyImmune(target);
        bool rolledCrit = !critSuppressed && _random.Next(48) < critThreshold;
        bool targetIncapacitated = target.Asleep
            || (target.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
            || target.IsFullyBronzed;
        bool hit;
        if (rolledCrit || SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle || targetIncapacitated)
        {
            hit = true;
        }
        else
        {
            int effActorAim = EffectivePartyUnarmedAimWithMedium(memberIndex, actor);
            int hitPct = RetailHitPercent(effActorAim, target.EffectiveEva);
            hit = hitPct >= 100 || (hitPct > 0 && _random.Next(100) < hitPct);
        }
        LastAttackHitsLanded = hit ? 1 : 0;
        if (!hit)
        {
            LastAttackEvaded = true;
            _log.Add($"{target.Name} evaded {actor.Name}'s attack!");
            if (!isAccelerated) GainForcePoints(actor, 6);
            TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, GetAttachedElement(memberIndex), incomingActionId: 2, hitLanded: false);
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        int effAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor);
        int effDef = (isAccelerated || TryRollDefNull(actor)) ? 0 : target.EffectiveDefense;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        int atkPower = AttackPower + attPlusRank;
        int baseDmg = effAtk <= 0 ? 0 : Math.Max(0, effAtk * atkPower * EnemyShieldMult(target) / 16 - effDef) * (80 + _random.Next(40)) / 100;
        int damage = baseDmg;
        if (rolledCrit)
        {
            damage = RetailCriticalDamage(baseDmg, SkillRank(actor, Wild3PersonalSkill.CriticalHit), IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosCritical) : 0);
            RecordCriticalPsActivations(memberIndex, actor);
            LastAttackCritical = true;
        }
        bool hyper = _hyper.ContainsKey(memberIndex);
        damage = ApplyArmDamageModifiers(memberIndex, actor, damage, hyper);
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (damage > 0 && attached != Wild3Element.None)
        {
            damage = ApplyElementalHit(damage, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
            if (!target.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else damage = ApplyEnemyDamage(target, damage, wakeSleep: true);
        TotalDamageDealt += damage;
        _log.Add($"{actor.Name} attacks {target.Name} for {damage}");
        if (!isAccelerated) GainForcePoints(actor, 6);
        int turnBefore = Turn;
        if (target.Alive)
        {
            if (target.AiRules.Count > 0 || target.MonsterId == NegaFilgaiaFinalMonsterId)
                TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 2, hitLanded: damage > 0);
            else if (target.Countering)
                EnemyAttack(enemyIndex, memberIndex);
        }
        Turn = turnBefore + 1;
        EvaluateOutcome();
        return damage;
    }

    private int PartyAttackCore(int memberIndex, int enemyIndex, bool ignoreConfusionSkip, bool isCounterattack = false)
    {
        LastAttackCritical = false;
        LastAttackEvaded = false;
        LastAttackHitsLanded = 0;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        LastAttackNullifiedByTrait = false;
        LastAttackCriticalInstantKo = false;
        LastDrainBackfireDamage = 0;
        ClearLastEnemyCounter();
        ClearLastBossIntercept();
        if (IsArmJammed) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target)) return 0;
        target.LastAttackerMemberIndex = memberIndex;
        if (FormationId == TatzelwurmFormationId && enemyIndex == 0) _tatzelwurmPartyGuardOrBasicAttack = true;
        _invisible.Remove(memberIndex);
        if (actor.Bullets <= 0)
        {
            if (World.AutoReload) { PartyReload(memberIndex); return 0; }
            return 0;
        }
        if (IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        if (!ignoreConfusionSkip && actor.Status.HasFlag(Wild3Status.Confusion) && _random.Next(100) < 50) { Turn++; return 0; }
        actor.Bullets--;
        bool isAccelerated = _accelerated.Remove(memberIndex);
        int effDef = target.EffectiveDefense;
        Wild3MediumBonus med = MediumBonus(actor);
        // SCUS_972.03 0x001495E0..0x00149768: Critical Hit (0x28E0) is rolled before the ARM pellet loop;
        // suppressed when attacker is Confused (+0x2717 at 0x149644), during System Chronos (0x58E340 & 0x2000 at 0x149658),
        // in Sandcraft/Lombardia battles (0x58E340 & 0x18), and against Glass/Full-Bronze/PhysicalImmune targets.
        int drifter = ResolveDrifterIndex(actor, memberIndex);
        int luckTier = LuckTierOf(actor);
        int critThreshold = (luckTier - 2) * 2 + 5 + RetailArmCritBonus(drifter, actor.CritLevel);
        bool critSuppressed = SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle
            || actor.Status.HasFlag(Wild3Status.Confusion)
            || target.Status.HasFlag(Wild3Status.Glass)
            || target.IsFullyBronzed
            || IsEnemyPhysicallyImmune(target);
        bool rolledCrit = !critSuppressed && _random.Next(48) < critThreshold;
        // SCUS_972.03 0x00204418..0x00204628: per-pellet ARM hit/evade test (2/6/1/8 pellets for Virginia/Jet/Clive/Gallows);
        // Critical Hit (0x28E0 at 0x002045C0) guarantees all pellets land regardless of target EVA.
        int pellets = RetailPelletCount(drifter);
        int hitsLanded;
        bool targetIncapacitated = target.Asleep
            || (target.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
            || target.IsFullyBronzed;
        if (rolledCrit || SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle || targetIncapacitated)
        {
            hitsLanded = pellets;
        }
        else
        {
            int effTargetEva = target.EffectiveEva;
            // SCUS_972.03 0x00208700..0x0020875C: Bronze stage >= 4 zeroes combatant AIM (0x26E0 = 0).
            int effActorAim = EffectivePartyAimWithMedium(memberIndex, actor);
            int hitPct = RetailHitPercent(effActorAim, effTargetEva);
            if (hitPct >= 100)
                hitsLanded = pellets;
            else if (hitPct <= 0)
                hitsLanded = 0;
            else
            {
                hitsLanded = 0;
                for (int p = 0; p < pellets; p++)
                    if (_random.Next(100) < hitPct) hitsLanded++;
            }
        }
        LastAttackHitsLanded = hitsLanded;
        if (hitsLanded <= 0)
        {
            LastAttackEvaded = true;
            _log.Add($"{target.Name} evaded {actor.Name}'s shot!");
            if (!isAccelerated) GainForcePoints(actor, 6);
            TryAutoReload(actor);
            // SCUS_972.03 0x0021C3C0 (lhu v1, 86(s5)): party Counterattack/SOS Support actions never trigger enemy counters or advance Turn.
            if (!isCounterattack)
            {
                TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, GetAttachedElement(memberIndex), incomingActionId: 0, hitLanded: false);
                Turn++;
            }
            EvaluateOutcome();
            return 0;
        }
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor);
        if (IsSandcraftBattle)
        {
            effAtk += SandcraftAttackBonus(memberIndex);
            switch (World.SandcraftWeapon)
            {
                case Wild3SandcraftWeapon.Torpedo:
                    effAtk = effAtk * 110 / 100;
                    effDef /= 2;
                    break;
                case Wild3SandcraftWeapon.Beam:
                    effDef = target.EffectiveMagicDefense;
                    break;
                default:
                    effAtk = effAtk * 115 / 100;
                    break;
            }
        }
        // SCUS_972.03 0x00212578..0x00212734 (Accelerator 0x3E) & 0x002101F0..0x00210584 (#28 DEF Null): zero target DEF.
        if (isAccelerated || TryRollDefNull(actor, isCounterattack)) effDef = 0;
        // the executable's attack (0x21259C): (ATT x power - DEF), then 80 to 119 percent; the attack records (1 and 2 of
        // 0x468950) carry power 2, and #46 ATT Plus (0x20D708..0x20D7E0) adds +rank directly to power
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        int atkPower = AttackPower + attPlusRank;
        int mShield = IsSandcraftBattle && World.SandcraftWeapon == Wild3SandcraftWeapon.Beam ? EnemyProtectMult(target) : EnemyShieldMult(target);
        int baseDmg = Math.Max(0, effAtk * atkPower * mShield / 16 - effDef) * (80 + _random.Next(40)) / 100;
        // SCUS_972.03 0x002128B4..0x002129C8: scale ARM damage by landed pellets (Virginia 7/10 for 1/2, Jet hits/6, Gallows hits/8)
        if (hitsLanded < pellets) baseDmg = RetailScalePelletDamage(drifter, baseDmg, hitsLanded);
        // SCUS_972.03 0x00213A54..0x00213A74: Critical Hit (0x28E0) multiplies base damage FIRST, before additive physical modifiers.
        int damage = baseDmg;
        if (rolledCrit)
        {
            damage = RetailCriticalDamage(baseDmg, SkillRank(actor, Wild3PersonalSkill.CriticalHit), IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosCritical) : 0);
            RecordCriticalPsActivations(memberIndex, actor);
            LastAttackCritical = true;
        }
        // SCUS_972.03 0x00213A7C..0x00213E08: FP%, Hyper (+100%), ElementNull (+50%), ElementAbsorb (+100%), #37 SOS Power (+rank*25%),
        // and Valiant (+(MaxHP - HP)) all accumulate additively onto post-crit damage (Valiant is never multiplied by Crit).
        int sosPowRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        if (sosPowRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int valiantMissing = _valiantBuff.ContainsKey(memberIndex) ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        damage = RetailAdditiveDamageBonus(
            damage,
            isHyper: _hyper.ContainsKey(memberIndex),
            sosPowerRank: sosPowRank,
            isInSos: IsInBattleSos(actor),
            valiantMissingHp: valiantMissing,
            isElementNullBoost: GetElementNullBoostTurns(memberIndex) > 0,
            isElementAbsorbBoost: GetElementAbsorbBoostTurns(memberIndex) > 0,
            attackerFp: actor.Fp);
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (attached != Wild3Element.None)
        {
            damage = ApplyElementalHit(damage, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
            if (!target.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else
        {
            damage = ApplyEnemyDamage(target, damage, wakeSleep: true);
        }
        // SCUS_972.03 0x00213FB8..0x0021414C: Accelerator (0x3E) basic ARM Shoot (#1) has a 3/32 (9.375%) chance to instantly KO
        // living Fallen/Undead-vulnerable non-boss, non-Undead (+0xA8 & 0x20) enemies.
        if (isAccelerated && damage > 0 && target.Alive && !IsBossBattle && !IsEnemyPhysicallyImmune(target) && !target.IsUndeadBody
            && !_synchronizedEnemyToAlly.ContainsKey(enemyIndex)
            && (target.FallenRate > 0 || target.UndeadRate > 0) && _random.Next(32) < 3)
        {
            target.Hp = 0;
            LastAttackCriticalInstantKo = true;
            _log.Add($"Accelerator instant KO on {target.Name}!");
        }
        TotalDamageDealt += damage;
        _log.Add($"{actor.Name} shoots {target.Name} for {damage}");
        // SCUS_972.03 0x00214AE0..0x00214B34 & 0x00214684: physical ARM attack (including #23 Counterattack 0x14==0x0A)
        // grants +6 FP via AddFP and rolls #27 Auto-Reload; +6 FP is skipped on Accelerator (0x3E) / Lock On (0x40).
        if (!isAccelerated) GainForcePoints(actor, 6);
        TryAutoReload(actor);
        int turnBefore = Turn;
        if (!isCounterattack && target.Alive)
        {
            if (target.AiRules.Count > 0 || target.MonsterId == NegaFilgaiaFinalMonsterId)
                TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: damage > 0);
            else if (target.Countering)
                EnemyAttack(enemyIndex, memberIndex);
        }
        if (!isCounterattack) Turn = turnBefore + 1;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>Wild Arms 3 Force Ability — Gatling: spends <paramref name="fpCost"/> FP to fire every remaining bullet in one burst.</summary>
    private int RollPartyArmPelletsLanded(int memberIndex, Wild3PartyMember actor, Wild3Enemy target, int drifter)
    {
        int pellets = RetailPelletCount(drifter);
        bool targetIncapacitated = target.Asleep
            || (target.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
            || target.IsFullyBronzed;
        if (SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle || targetIncapacitated)
            return pellets;
        int effTargetEva = target.EffectiveEva;
        int effActorAim = EffectivePartyAimWithMedium(memberIndex, actor);
        int hitPct = RetailHitPercent(effActorAim, effTargetEva);
        if (hitPct >= 100) return pellets;
        if (hitPct <= 0) return 0;
        int hitsLanded = 0;
        for (int p = 0; p < pellets; p++)
            if (_random.Next(100) < hitPct) hitsLanded++;
        return hitsLanded;
    }

    private int ResolvePartyGatlingShot(
        int memberIndex, Wild3PartyMember actor, int enemyIndex, Wild3Enemy target,
        int drifter, int pellets, int effAtk, int shotPower,
        bool hyper, int sosRank, int valiantBonus, Wild3Element attached, ref int anyBulletLanded, bool isGatlingContinuation = false, bool isUnarmedMelee = false)
    {
        // SCUS_972.03 0x00149548..0x00149554: CommandType == 2 (Gatling) branches directly to 0x1496B4 (sh zero, 10464),
        // suppressing Critical Hit on every Gatling shot.
        int landed;
        if (isUnarmedMelee)
        {
            bool targetIncap = target.Asleep
                || (target.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                || target.IsFullyBronzed;
            if (SystemChronosActive || IsSandcraftBattle || IsLombardiaBattle || targetIncap)
                landed = 1;
            else
            {
                int hitPct = RetailHitPercent(EffectivePartyUnarmedAimWithMedium(memberIndex, actor), target.EffectiveEva);
                landed = hitPct >= 100 || (hitPct > 0 && _random.Next(100) < hitPct) ? 1 : 0;
            }
        }
        else
        {
            landed = RollPartyArmPelletsLanded(memberIndex, actor, target, drifter);
        }
        if (landed <= 0) return 0;
        anyBulletLanded++;
        int effDef = TryRollDefNull(actor) ? 0 : target.EffectiveDefense;
        int shotDmg = effAtk <= 0 ? 0 : Math.Max(0, effAtk * shotPower * EnemyShieldMult(target) / 16 - effDef) * (80 + _random.Next(40)) / 100;
        if (!isUnarmedMelee && landed < pellets) shotDmg = RetailScalePelletDamage(drifter, shotDmg, landed);
        shotDmg = RetailAdditiveDamageBonus(shotDmg, hyper, sosRank, IsInBattleSos(actor), valiantBonus, GetElementNullBoostTurns(memberIndex) > 0, GetElementAbsorbBoostTurns(memberIndex) > 0, attackerFp: 100);
        if (attached != Wild3Element.None)
        {
            shotDmg = ApplyElementalHit(shotDmg, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex, isGatling: true, isGatlingContinuation: isGatlingContinuation);
            if (!target.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else shotDmg = ApplyEnemyDamage(target, shotDmg, wakeSleep: true, isGatling: true, isGatlingContinuation: isGatlingContinuation);
        return shotDmg;
    }

    public int PartyGatling(int memberIndex, int enemyIndex, int fpCost = 25)
    {
        ClearLastBossIntercept();
        if (IsArmJammed) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor) || actor.Bullets <= 0) return 0;
        _invisible.Remove(memberIndex);
        LastAttackEvaded = false;
        LastAttackCritical = false;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        int drifter = ResolveDrifterIndex(actor, memberIndex);
        int pellets = RetailPelletCount(drifter);
        int shots = actor.Bullets;
        actor.Bullets = 0;
        actor.Fp -= fpCost;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        bool hyper = _hyper.ContainsKey(memberIndex);
        bool valiant = _valiantBuff.ContainsKey(memberIndex);
        int sosRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        int valiantBonus = valiant ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        // SCUS_972.03 0x001495E0, 0x00204240..0x00204628, 0x002101F0: per-bullet Crit, DEF Null, pellet hit/evade, & per-shot damage application.
        int totalDamage = 0;
        int anyBulletLanded = 0;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        if (sosRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int shotPower = AttackPower + attPlusRank;
        Wild3Element attached = GetAttachedElement(memberIndex);
        for (int s = 0; s < shots && target.Alive; s++)
            totalDamage += ResolvePartyGatlingShot(memberIndex, actor, enemyIndex, target, drifter, pellets, effAtk, shotPower, hyper, sosRank, valiantBonus, attached, ref anyBulletLanded, isGatlingContinuation: s > 0);
        if (anyBulletLanded == 0) LastAttackEvaded = true;
        TotalDamageDealt += totalDamage;
        TryAutoReload(actor);
        target.LastAttackerMemberIndex = memberIndex;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Retail Gatling Force Ability (<c>SCUS_972.03 0x00222980</c>, <c>0x002EF6B0</c>):
    /// each bullet costs <see cref="RetailGatlingFpPerBullet"/> FP (<c>20/25/25/30 - WeightLevel</c>), firing up to
    /// <paramref name="requestedShots"/> (default: maximum affordable loaded bullets).
    /// </summary>
    public int PartyRetailGatling(int memberIndex, int enemyIndex, int? requestedShots = null)
    {
        ClearLastBossIntercept();
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        // SCUS_972.03 0x00223058..0x00223084: Gremlin #122 ARM Jam only blocks Gatling when Bullets > 0; empty-ARM Foot Gatling is unarmed melee.
        if (IsArmJammed && actor.Bullets > 0) return 0;
        int drifter = ResolveDrifterIndex(actor, memberIndex);
        var (maxLoaded, maxUnarmed, _) = RetailGatlingShotBreakdown(actor.Fp, actor.Bullets, drifter, actor.WeightLevel, IsHorsebackBattle);
        int maxShots = maxLoaded + maxUnarmed;
        int shots = requestedShots.HasValue ? Math.Min(Math.Max(0, requestedShots.Value), maxShots) : maxShots;
        if (shots <= 0) return 0;
        int loadedToFire = Math.Min(shots, maxLoaded);
        int unarmedToFire = shots - loadedToFire;
        int fpSpent = loadedToFire * RetailGatlingFpPerBullet(drifter, actor.WeightLevel) + unarmedToFire * RetailGatlingMeleeFpCost;
        _invisible.Remove(memberIndex);
        LastAttackEvaded = false;
        LastAttackCritical = false;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        LastFinestArtsTriggered = false;
        int pellets = RetailPelletCount(drifter);
        bool startedAtFullFp = actor.Fp >= 100;
        actor.Bullets -= loadedToFire;
        actor.Fp -= fpSpent;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        int unarmedAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        bool hyper = _hyper.ContainsKey(memberIndex);
        bool valiant = _valiantBuff.ContainsKey(memberIndex);
        int sosRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        int valiantBonus = valiant ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        int totalDamage = 0;
        int anyBulletLanded = 0;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        if (sosRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int shotPower = AttackPower + attPlusRank;
        Wild3Element attached = GetAttachedElement(memberIndex);
        for (int s = 0; s < shots && target.Alive; s++)
        {
            bool isMelee = s >= loadedToFire;
            totalDamage += ResolvePartyGatlingShot(memberIndex, actor, enemyIndex, target, drifter, pellets, isMelee ? unarmedAtk : effAtk, shotPower, hyper, sosRank, valiantBonus, attached, ref anyBulletLanded, isGatlingContinuation: s > 0, isUnarmedMelee: isMelee);
        }
        if (anyBulletLanded == 0) LastAttackEvaded = true;
        // SCUS_972.03 0x002127B0..0x002128B4 & 0x00213AEC: 100 FP Gatling that empties the clip with #26 Finest Arts chains into Finest Arts!
        // Force Ability uses 100% FP scaling (0x00213AEC) and flows through Element Attachment (0x00213360..0x00213554).
        if (startedAtFullFp && actor.Bullets == 0 && SkillRank(actor, Wild3PersonalSkill.FinestArts) > 0 && target.Alive)
        {
            LastFinestArtsTriggered = true;
            RecordPersonalSkillActivation(memberIndex, 26);
            actor.Fp = 0;
            int faAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
            int faBase = CanEnemyEvadeAt999(target) || faAtk <= 0 ? 0 : RetailFinestArtsBaseDamage(faAtk, shotPower, SkillRank(actor, Wild3PersonalSkill.FinestArts)) * (80 + _random.Next(40)) / 100;
            int faDmg = faBase <= 0 ? 0 : ApplyArmDamageModifiers(memberIndex, actor, faBase, hyper, attackerFpOverride: 100);
            if (faDmg > 0 && attached != Wild3Element.None)
            {
                faDmg = ApplyElementalHit(faDmg, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
                if (!target.Alive)
                {
                    ushort killBits = ElementBitsOf(attached);
                    if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
                }
            }
            else faDmg = ApplyEnemyDamage(target, faDmg, wakeSleep: true);
            totalDamage += faDmg;
        }
        TotalDamageDealt += totalDamage;
        TryAutoReload(actor);
        target.LastAttackerMemberIndex = memberIndex;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Retail multi-target <c>Gatling</c> (<c>SCUS_972.03 0x002EF610</c> / <c>0x00222980</c>): fires each queued bullet
    /// against its chosen enemy target (redirecting to the first living foe if an earlier shot defeated that target),
    /// deducting <see cref="RetailGatlingFpPerBullet"/> per shot and auto-chaining <c>#26 Finest Arts</c> on a 100-FP
    /// empty-clip burst against the last surviving target.
    /// </summary>
    public int PartyRetailGatlingTargets(int memberIndex, IReadOnlyList<int> targetEnemyIndices)
    {
        ClearLastBossIntercept();
        if (targetEnemyIndices is null || targetEnemyIndices.Count == 0) return 0;
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        // SCUS_972.03 0x00223058..0x00223084: Gremlin #122 ARM Jam only blocks Gatling when Bullets > 0.
        if (IsArmJammed && actor.Bullets > 0) return 0;
        int firstLiving = FirstLivingEnemyIndex();
        if (firstLiving < 0) return 0;
        int drifter = ResolveDrifterIndex(actor, memberIndex);
        var (maxLoaded, maxUnarmed, _) = RetailGatlingShotBreakdown(actor.Fp, actor.Bullets, drifter, actor.WeightLevel, IsHorsebackBattle);
        int maxShots = maxLoaded + maxUnarmed;
        int shots = Math.Min(targetEnemyIndices.Count, maxShots);
        if (shots <= 0) return 0;
        int loadedToFire = Math.Min(shots, maxLoaded);
        int unarmedToFire = shots - loadedToFire;
        int fpSpent = loadedToFire * RetailGatlingFpPerBullet(drifter, actor.WeightLevel) + unarmedToFire * RetailGatlingMeleeFpCost;

        _invisible.Remove(memberIndex);
        LastAttackEvaded = false;
        LastAttackCritical = false;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        LastFinestArtsTriggered = false;
        int pellets = RetailPelletCount(drifter);
        bool startedAtFullFp = actor.Fp >= 100;
        actor.Bullets -= loadedToFire;
        actor.Fp -= fpSpent;

        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        int unarmedAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        bool hyper = _hyper.ContainsKey(memberIndex);
        bool valiant = _valiantBuff.ContainsKey(memberIndex);
        int sosRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        int valiantBonus = valiant ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        if (sosRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int shotPower = AttackPower + attPlusRank;
        Wild3Element attached = GetAttachedElement(memberIndex);

        // SCUS_972.03 0x00249334..0x0024964C / 0x002496E0..0x00249844 / 0x002498D4..0x00249A3C / 0x00249AD0..0x00249CE4 / 0x00249D74..0x00249F7C:
        // Gatling (CommandType == 2, 68(s4) != 0) evaluates boss cover ONCE at the start of the burst, picks a single coverer,
        // and redirects every shot in the burst targeting that protected boss onto that same coverer.
        int gatlingCoveredOrig = -1;
        int gatlingCoveredRedirect = -1;
        for (int s = 0; s < shots; s++)
        {
            int probeIdx = ResolveLivingEnemyTarget(targetEnemyIndices[s]);
            if (probeIdx < 0) break;
            int candidate = probeIdx;
            if (TryResolveBossCoverIntercept(ref candidate, isPhysical: true))
            {
                gatlingCoveredOrig = probeIdx;
                gatlingCoveredRedirect = candidate;
                break;
            }
        }

        int totalDamage = 0;
        int anyBulletLanded = 0;
        int lastTargetIdx = firstLiving;
        for (int s = 0; s < shots; s++)
        {
            int rawIdx = targetEnemyIndices[s];
            int tIdx = (gatlingCoveredOrig >= 0 && rawIdx == gatlingCoveredOrig)
                ? ResolveLivingEnemyTarget(gatlingCoveredRedirect)
                : ResolveLivingEnemyTarget(rawIdx);
            if (tIdx < 0) break;
            lastTargetIdx = tIdx;
            Wild3Enemy target = Enemies[tIdx];
            bool isMelee = s >= loadedToFire;
            totalDamage += ResolvePartyGatlingShot(memberIndex, actor, tIdx, target, drifter, pellets, isMelee ? unarmedAtk : effAtk, shotPower, hyper, sosRank, valiantBonus, attached, ref anyBulletLanded, isGatlingContinuation: s > 0, isUnarmedMelee: isMelee);
            target.LastAttackerMemberIndex = memberIndex;
        }
        if (anyBulletLanded == 0) LastAttackEvaded = true;

        int finalIdx = ResolveLivingEnemyTarget(lastTargetIdx);
        if (startedAtFullFp && actor.Bullets == 0 && SkillRank(actor, Wild3PersonalSkill.FinestArts) > 0 && finalIdx >= 0 && Enemies[finalIdx].Alive)
        {
            LastFinestArtsTriggered = true;
            RecordPersonalSkillActivation(memberIndex, 26);
            actor.Fp = 0;
            Wild3Enemy finalTarget = Enemies[finalIdx];
            int faAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
            int faBase = CanEnemyEvadeAt999(finalTarget) || faAtk <= 0 ? 0 : RetailFinestArtsBaseDamage(faAtk, shotPower, SkillRank(actor, Wild3PersonalSkill.FinestArts)) * (80 + _random.Next(40)) / 100;
            int faDmg = faBase <= 0 ? 0 : ApplyArmDamageModifiers(memberIndex, actor, faBase, hyper, attackerFpOverride: 100);
            if (faDmg > 0 && attached != Wild3Element.None)
            {
                faDmg = ApplyElementalHit(faDmg, attached, finalTarget, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
                if (!finalTarget.Alive)
                {
                    ushort killBits = ElementBitsOf(attached);
                    if (killBits != 0) _elementalKillBits[finalIdx] = killBits;
                }
            }
            else faDmg = ApplyEnemyDamage(finalTarget, faDmg, wakeSleep: true);
            totalDamage += faDmg;
        }

        TotalDamageDealt += totalDamage;
        TryAutoReload(actor);
        ClearLastEnemyCounter();
        if (finalIdx >= 0 && Enemies[finalIdx].Alive)
            TryTriggerEnemyCounter(finalIdx, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>Selects the best usable retail item for <see cref="PartyMystic"/> (ReviveFruit for KO, matching status remedy for ailments, or healing berry/Nectar for damage), or -1 if none applies.</summary>
    public int SelectBestMysticItem()
    {
        bool anyKo = false, anyDamagedNonDisease = false, anyNeedNectar = false;
        Wild3Status partyStatuses = Wild3Status.None;
        for (int pi = 0; pi < World.Party.Count; pi++)
        {
            if (!IsPartyMemberOnField(pi)) continue;
            Wild3PartyMember m = World.Party[pi];
            if (m.Hp <= 0) { anyKo = true; continue; }
            partyStatuses |= m.Status;
            int effMax = EffectiveBattleMaxHp(m);
            if (m.Hp < effMax && !m.Status.HasFlag(Wild3Status.Disease)) anyDamagedNonDisease = true;
            if (m.KoCount > 0) anyNeedNectar = true;
        }
        if (anyKo && World.GetItemCount(Wild3ItemIds.ReviveFruit) > 0) return Wild3ItemIds.ReviveFruit;
        if (partyStatuses != Wild3Status.None)
        {
            ReadOnlySpan<int> remedies = [Wild3ItemIds.Medicine, Wild3ItemIds.PixieDust, Wild3ItemIds.Pinwheel, Wild3ItemIds.Antidote, Wild3ItemIds.BreathMint, Wild3ItemIds.ToyHammer, Wild3ItemIds.PeppyAcorn, Wild3ItemIds.SeedPowder, Wild3ItemIds.Magicleanser, Wild3ItemIds.HolyRoot];
            foreach (int rid in remedies)
                if (World.GetItemCount(rid) > 0 && (partyStatuses & Wild3World.ResolveStatusCureMask(rid)) != Wild3Status.None) return rid;
            ReadOnlySpan<int> wardGears = [Wild3ItemIds.HazelSprig, Wild3ItemIds.BlueBracer, Wild3ItemIds.ClearChime, Wild3ItemIds.Moonstone, Wild3ItemIds.AlarmClock, Wild3ItemIds.MemoPen, Wild3ItemIds.HeartLeaf, Wild3ItemIds.SoulFeather, Wild3ItemIds.HolyAnkh];
            foreach (int gid in wardGears)
                if (World.GetItemCount(gid) > 0 && (partyStatuses & Wild3World.ResolveMysticWardGearCureMask(gid)) != Wild3Status.None) return gid;
        }
        if (anyDamagedNonDisease)
        {
            ReadOnlySpan<int> berries = [Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.MegaBerry, Wild3ItemIds.Teardrop];
            foreach (int bid in berries)
            {
                // SCUS_972.03 0x0018CC7C..0x0018CCD4: #146 Corpse Ring disables #0/#1/#2/#13/#15 in Mystic too (#140 Teardrop remains usable).
                if (World.GetItemCount(bid) > 0 && World.IsMysticItemUsable(bid, 0)) return bid;
            }
        }
        if (anyNeedNectar && World.GetItemCount(Wild3ItemIds.Nectar) > 0 && World.IsMysticItemUsable(Wild3ItemIds.Nectar, 0)) return Wild3ItemIds.Nectar;
        return -1;
    }

    /// <summary>Retail Force Level 1 FP cost for Gallows's <c>Extension</c> (<c>SCUS_972.03 0x002E4B3F</c>).</summary>
    public const int ExtensionForceFpCost = 25;

    /// <summary>Returns whether <paramref name="itemId"/> is one of the 22 non-consumed retail Mystic items (<c>SCUS_972.03 0x002E7A88</c> <c>Flags1 &amp; 0x08</c> with <c>(Flags1 &amp; 0x02) == 0</c>).</summary>
    public static bool IsMysticReusableItem(int itemId) =>
        Wild3World.ResolveMysticWardGearCureMask(itemId) != Wild3Status.None
        || Wild3World.ResolveElementalRingElement(itemId) != Wild3Element.None
        || itemId is Wild3ItemIds.ArkScepter or Wild3ItemIds.AndroSeal or Wild3ItemIds.KizimFire or Wild3ItemIds.Teardrop or Wild3ItemIds.Bone;

    /// <summary>Returns whether <paramref name="itemId"/> is one of the 28 retail battle-consumable items (<c>SCUS_972.03 0x002E7A88</c> <c>Flags1 &amp; 0x02</c>).</summary>
    public static bool IsBattleConsumableItem(int itemId) =>
        itemId is Wild3ItemIds.ReviveFruit or Wild3ItemIds.Nectar or Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot
            or Wild3ItemIds.LuckyCard or Wild3ItemIds.GellaCard or Wild3ItemIds.Ambrosia
        || ResolveElementalGemElement(itemId) != Wild3Element.None
        || Wild3World.ResolveStatusCureMask(itemId) != Wild3Status.None
        || RetailBerryHeal(itemId, 0) > 0;

    /// <summary>Returns whether <paramref name="itemId"/> is a retail Mystic-compatible battle item (all 50 <c>Flags1 &amp; 0x08</c> consumables, Ward Gears, Elemental Rings, and reusable Key Items, plus <c>#16 Tiny Flower</c>).</summary>
    public static bool IsMysticItem(int itemId) =>
        itemId is Wild3ItemIds.ReviveFruit or Wild3ItemIds.Nectar or Wild3ItemIds.TinyFlower or Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot
            or Wild3ItemIds.LuckyCard or Wild3ItemIds.GellaCard or Wild3ItemIds.Ambrosia
        || IsMysticReusableItem(itemId)
        || ResolveElementalGemElement(itemId) != Wild3Element.None
        || Wild3World.ResolveStatusCureMask(itemId) != Wild3Status.None
        || RetailBerryHeal(itemId, 0) > 0;

    /// <summary>Computes the retail FP cost for casting <paramref name="spell"/> under Gallows's <c>Extension</c> Force Ability (<c>25 + ResolveArcanaCost</c>).</summary>
    public int ResolveExtensionArcanaCost(int memberIndex, Wild3ArcanaSpell spell)
    {
        Wild3ActionRecord? retailAction = GetActionRecord(Wild3Catalog.ArcanaActionId(spell.Kind));
        int baseFp = retailAction is { FpMin: > 0 } ? retailAction.Value.FpMin : spell.FpCost;
        return ExtensionForceFpCost + ResolveArcanaCost(memberIndex, baseFp);
    }

    /// <summary>Wild Arms 3 Force Ability — Mystic: spends 25 FP and 1 healing berry, Revive Fruit, Ambrosia, Carrot, Lucky/Gella Card, status remedy, or Elemental Gem across all targets.</summary>
    public int PartyMystic(int memberIndex, int itemId = 0, int fpCost = 25)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        int qty = World.GetItemCount(itemId);
        if (qty <= 0) return 0;
        bool hasCorpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
        if (itemId == Wild3ItemIds.ReviveFruit)
        {
            bool anyFallen = false;
            for (int pi = 0; pi < World.Party.Count; pi++) if (IsPartyMemberOnField(pi) && World.Party[pi].Hp <= 0) { anyFallen = true; break; }
            if (!anyFallen) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            int revivedHp = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp > 0) continue;
                int rfMax = EffectiveBattleMaxHp(m);
                m.Hp = hasCorpseRing ? 1 : Math.Min(rfMax, RetailReviveFruitHp(rfMax));
                m.Status = Wild3Status.None;
                ClearPartyStatusTracking(pi, ~Wild3Status.None);
                revivedHp += m.Hp;
            }
            Turn++; return revivedHp;
        }
        Wild3Element gemElem = ResolveElementalGemElement(itemId);
        if (gemElem != Wild3Element.None)
        {
            if (LivingEnemyCount <= 0) return 0;
            _invisible.Remove(memberIndex);
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
            int totalDamage = 0;
            int[] gemDealt = new int[Enemies.Count];
            for (int i = 0; i < Enemies.Count; i++)
            {
                Wild3Enemy enemy = Enemies[i];
                if (!enemy.Alive) continue;
                int effMdf = enemy.EffectiveMagicDefense;
                enemy.LastAttackerMemberIndex = memberIndex;
                // SCUS_972.03 0x002113E0 / 0x0020D5A0 / 0x0015C970: Elemental Gems (kind=4) bypass Protect, Zones (including Zone 8/9), MagicImmune, FP%, and Mighty Might.
                int baseDmg = RetailElementalGemDamage(effMag, effMdf);
                int dmg = ApplyElementalHit(baseDmg, gemElem, enemy, SkillRank(actor, Wild3PersonalSkill.Weakness), casterMemberIndex: memberIndex, skipElementalZone: true, bypassMagicImmune: true, bypassFieldZonePenalty: true);
                if (!enemy.Alive)
                {
                    ushort killBits = ElementBitsOf(gemElem);
                    if (killBits != 0) _elementalKillBits[i] = killBits;
                }
                gemDealt[i] = dmg;
                totalDamage += dmg;
            }
            TotalDamageDealt += totalDamage;
            ClearLastEnemyCounter();
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (!Enemies[i].Alive) continue;
                // SCUS_972.03 0x0021C190 & 0x0021C220: Elemental Gems have Kind==4 and check per-target damage > 0.
                if (TryTriggerEnemyCounter(i, memberIndex, incomingCategory: 4, gemElem, incomingActionId: 0, hitLanded: gemDealt[i] > 0) > 0 || LastEnemyCounterActionId >= 0)
                    break;
            }
            Turn++;
            EvaluateOutcome();
            return totalDamage;
        }
        if (itemId == Wild3ItemIds.TinyFlower)
        {
            int boosted = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && World.Party[pi].Luck < Wild3Luck.Best) boosted++;
            if (boosted == 0) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && World.Party[pi].Luck < Wild3Luck.Best)
                    World.Party[pi].Luck = (Wild3Luck)((int)World.Party[pi].Luck + 1);
            Turn++; return boosted;
        }
        if (itemId is Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot)
        {
            int boost = itemId == Wild3ItemIds.FullCarrot ? 100 : 25;
            bool anyNeedFp = false;
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && World.Party[pi].Fp < 100) { anyNeedFp = true; break; }
            if (!anyNeedFp) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            int gained = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp <= 0) continue;
                int before = m.Fp;
                GainForcePoints(m, boost, allowDuringChronos: true);
                gained += m.Fp - before;
            }
            Turn++; return gained;
        }
        if (itemId == Wild3ItemIds.LuckyCard)
        {
            // SCUS_972.03 0x0020EE50..0x0020EED4: Mystic applies Lucky Card (0x0800) to every living Drifter without it.
            int applied = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && !_luckyCardMembers.Contains(pi)) applied++;
            if (applied == 0) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0) _luckyCardMembers.Add(pi);
            Turn++; return applied;
        }
        if (itemId == Wild3ItemIds.GellaCard)
        {
            // SCUS_972.03 0x0020EEDC..0x0020EF58 & 0x0015A8F8: Mystic applies Gella Card (0x0400) to every living enemy without it (and clears Invisible).
            int applied = 0;
            for (int ei = 0; ei < Enemies.Count; ei++)
                if (Enemies[ei].Alive && !_gellaCardEnemies.Contains(ei)) applied++;
            if (applied == 0) return 0;
            _invisible.Remove(memberIndex);
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            for (int ei = 0; ei < Enemies.Count; ei++)
                if (Enemies[ei].Alive) _gellaCardEnemies.Add(ei);
            Turn++; return applied;
        }
        if (itemId == Wild3ItemIds.Ambrosia)
        {
            bool anyNeedAmb = false;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp <= 0 || m.Status != Wild3Status.None || (hasCorpseRing ? m.Hp > 1 : m.Hp < EffectiveBattleMaxHp(m))) { anyNeedAmb = true; break; }
            }
            if (!anyNeedAmb) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            int total = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                bool wasFallen = m.Hp <= 0;
                int before = Math.Max(0, m.Hp);
                m.Status = Wild3Status.None;
                ClearPartyStatusTracking(pi, ~Wild3Status.None);
                if (hasCorpseRing)
                {
                    if (wasFallen) { m.Hp = 1; total += 1; }
                    else ApplyCorpseRingDropToOneOnParty(pi, m);
                }
                else
                {
                    m.Hp = EffectiveBattleMaxHp(m);
                    SyncSosExitAfterHeal(pi, m);
                    total += Math.Max(0, m.Hp - before);
                }
            }
            Turn++; return Math.Max(1, total);
        }
        if (itemId == Wild3ItemIds.Nectar)
        {
            // SCUS_972.03 0x0020EF60..0x0020F03C: Mystic + Nectar clears KoCount across all living allies (restoring MaxHP only).
            bool anyKoPenalty = false;
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && World.Party[pi].KoCount > 0) { anyKoPenalty = true; break; }
            if (!anyKoPenalty) return 0;
            actor.Fp -= fpCost;
            World.SetItemCount(itemId, qty - 1);
            int cleared = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0 && World.Party[pi].KoCount > 0) { World.Party[pi].KoCount = 0; cleared++; }
            Turn++; return cleared;
        }
        // SCUS_972.03 0x002E7A88[48..55] -> 0x0020EC34 (Actions #192..#199): reusable Elemental Rings attach element to all living allies' ARMs.
        Wild3Element ringElem = Wild3World.ResolveElementalRingElement(itemId);
        if (ringElem != Wild3Element.None)
        {
            int applied = 0;
            int turnBefore = Turn;
            _bypassArcanaSealForMystic = true;
            try
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && PartyAttachmentArcana(memberIndex, i, ringElem, fpCost: 0)) applied++;
            }
            finally { _bypassArcanaSealForMystic = false; }
            if (applied <= 0) return 0;
            actor.Fp -= fpCost;
            Turn = turnBefore + 1;
            return applied;
        }
        // SCUS_972.03 0x00468950 Actions #180 Kizim Fire (Kind=4, elem=Fire, pow=2) & #183 Andro Seal (Kind=4, elem=Dark, pow=2): reusable all-foe Kind==4 items.
        if (itemId is Wild3ItemIds.KizimFire or Wild3ItemIds.AndroSeal)
        {
            if (LivingEnemyCount <= 0) return 0;
            _invisible.Remove(memberIndex);
            Wild3Element keyElem = itemId == Wild3ItemIds.KizimFire ? Wild3Element.Fire : Wild3Element.Dark;
            actor.Fp -= fpCost;
            int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
            int totalDamage = 0;
            int[] keyDealt = new int[Enemies.Count];
            for (int i = 0; i < Enemies.Count; i++)
            {
                Wild3Enemy enemy = Enemies[i];
                if (!enemy.Alive) continue;
                enemy.LastAttackerMemberIndex = memberIndex;
                int baseDmg = RetailElementalGemDamage(effMag, enemy.EffectiveMagicDefense);
                int dmg = ApplyElementalHit(baseDmg, keyElem, enemy, SkillRank(actor, Wild3PersonalSkill.Weakness), casterMemberIndex: memberIndex, skipElementalZone: true, bypassMagicImmune: true, bypassFieldZonePenalty: true);
                if (!enemy.Alive)
                {
                    ushort killBits = ElementBitsOf(keyElem);
                    if (killBits != 0) _elementalKillBits[i] = killBits;
                }
                keyDealt[i] = dmg;
                totalDamage += dmg;
            }
            TotalDamageDealt += totalDamage;
            ClearLastEnemyCounter();
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (!Enemies[i].Alive) continue;
                if (TryTriggerEnemyCounter(i, memberIndex, incomingCategory: 4, keyElem, incomingActionId: 0, hitLanded: keyDealt[i] > 0) > 0 || LastEnemyCounterActionId >= 0)
                    break;
            }
            Turn++;
            EvaluateOutcome();
            return totalDamage;
        }
        // SCUS_972.03 Action #181 Teardrop (SF=17, f0=0x02, reusable): full MaxHP heal on all living non-Diseased allies (or Corpse Ring drop to 1 HP).
        if (itemId == Wild3ItemIds.Teardrop)
        {
            bool anyNeed = false;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp > 0 && ((hasCorpseRing && m.Hp > 1) || (!hasCorpseRing && !m.Status.HasFlag(Wild3Status.Disease) && m.Hp < EffectiveBattleMaxHp(m)))) { anyNeed = true; break; }
            }
            if (!anyNeed) return 0;
            actor.Fp -= fpCost;
            int healed = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp <= 0) continue;
                if (hasCorpseRing)
                {
                    ApplyCorpseRingDropToOneOnParty(pi, m);
                    continue;
                }
                if (m.Status.HasFlag(Wild3Status.Disease)) continue;
                int before = m.Hp;
                m.Hp = EffectiveBattleMaxHp(m);
                SyncSosExitAfterHeal(pi, m);
                healed += m.Hp - before;
            }
            Turn++;
            return hasCorpseRing ? 1 : healed;
        }
        // SCUS_972.03 Action #179 Ark Scepter (0x0015015C..0x0015025C & 0x0024C020): invokes a random Arcana from the caster's
        // equipped Mediums (0x0024C020 checks v1 = caster .. a3 = caster) with Extension (0x00150258 -> 0x0014F330) at 0 extra FP.
        if (itemId == Wild3ItemIds.ArkScepter)
        {
            int enemyIdx = -1;
            for (int i = 0; i < Enemies.Count; i++) if (Enemies[i].Alive) { enemyIdx = i; break; }
            if (enemyIdx < 0) return 0;
            actor.Fp -= fpCost;
            int res;
            _bypassArcanaSealForMystic = true;
            try { res = PartyRandomizerArcana(memberIndex, enemyIdx, fpCost: 0, extension: true, partyWidePool: false); }
            finally { _bypassArcanaSealForMystic = false; }
            return Math.Max(1, res);
        }
        // SCUS_972.03 Action #154 Bone (F#93 Zaverga Zein spoil, reusable): party-wide morale cheer (Quicken + Lucky without consumption).
        if (itemId == Wild3ItemIds.Bone)
        {
            int affected = 0;
            int turnBefore = Turn;
            _bypassArcanaSealForMystic = true;
            try
            {
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (!IsPartyMemberOnField(i) || World.Party[i].Hp <= 0) continue;
                    bool q = PartyQuickArcana(memberIndex, i, fpCost: 0);
                    bool l = PartyLuckUpArcana(memberIndex, i, fpCost: 0);
                    if (q || l) affected++;
                }
            }
            finally { _bypassArcanaSealForMystic = false; }
            if (affected <= 0) return 0;
            actor.Fp -= fpCost;
            Turn = turnBefore + 1;
            return affected;
        }
        // SCUS_972.03 Actions #182, #184..#191 (Ward Gears #37..#45, reusable) & #155..#164 (consumable remedies).
        Wild3Status wardGearMask = Wild3World.ResolveMysticWardGearCureMask(itemId);
        bool reusableCure = wardGearMask != Wild3Status.None;
        Wild3Status cureMask = reusableCure ? wardGearMask : Wild3World.ResolveStatusCureMask(itemId);
        if (cureMask != Wild3Status.None)
        {
            int cured = 0;
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp > 0 && (m.Status & FilterRetailStatusCureMaskForParty(pi, cureMask)) != Wild3Status.None) cured++;
            }
            if (cured == 0) return 0;
            actor.Fp -= fpCost;
            if (!reusableCure) World.SetItemCount(itemId, qty - 1);
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp <= 0) continue;
                Wild3Status removed = m.Status & FilterRetailStatusCureMaskForParty(pi, cureMask);
                if (removed != Wild3Status.None)
                {
                    m.Status &= ~removed;
                    ClearPartyStatusTracking(pi, removed);
                }
            }
            Turn++; return cured;
        }
        int gtMysticRank = SkillRank(actor, Wild3PersonalSkill.GreenThumb);
        int heal = RetailBerryHeal(itemId, gtMysticRank);
        if (heal > 0 && gtMysticRank > 0 && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry)
            RecordPersonalSkillActivation(memberIndex, 48);
        if (heal <= 0) return 0;
        bool anyTarget = false;
        for (int pi = 0; pi < World.Party.Count; pi++)
        {
            if (!IsPartyMemberOnField(pi)) continue;
            Wild3PartyMember m = World.Party[pi];
            if (m.Hp <= 0) continue;
            if (hasCorpseRing) { if (m.Hp > 1) { anyTarget = true; break; } continue; }
            if (m.Status.HasFlag(Wild3Status.Disease)) continue;
            if (m.Hp < EffectiveBattleMaxHp(m)) { anyTarget = true; break; }
        }
        if (!anyTarget) return 0;
        actor.Fp -= fpCost;
        World.SetItemCount(itemId, qty - 1);
        int totalHealed = 0;
        for (int pi = 0; pi < World.Party.Count; pi++)
        {
            if (!IsPartyMemberOnField(pi)) continue;
            Wild3PartyMember member = World.Party[pi];
            if (member.Hp <= 0) continue;
            if (hasCorpseRing)
            {
                ApplyCorpseRingDropToOneOnParty(pi, member);
                continue;
            }
            if (member.Status.HasFlag(Wild3Status.Disease)) continue;
            int before = member.Hp;
            member.Hp = Math.Min(EffectiveBattleMaxHp(member), member.Hp + heal);
            SyncSosExitAfterHeal(pi, member);
            totalHealed += member.Hp - before;
        }
        Turn++;
        return hasCorpseRing ? 1 : totalHealed;
    }

    /// <summary>Selects the best equipped Guardian Medium slot (0..2) on <paramref name="memberIndex"/> (preferring Weak and avoiding Null/Absorb on analyzed <paramref name="targetEnemyIndex"/>), or -1 if none equipped.</summary>
    public int SelectBestMediumSlot(int memberIndex, int targetEnemyIndex = -1)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return -1;
        Wild3PartyMember actor = World.Party[memberIndex];
        Wild3Enemy? target = targetEnemyIndex >= 0 && targetEnemyIndex < Enemies.Count && Enemies[targetEnemyIndex].Alive && Enemies[targetEnemyIndex].Analyzed
            ? Enemies[targetEnemyIndex] : null;
        int bestSlot = -1;
        int bestScore = int.MinValue;
        for (int s = 0; s < 3; s++)
        {
            int medId = actor.GetMediumSlot(s);
            if (medId < 0) continue;
            int score = 0;
            if (target is not null)
            {
                score = target.AffinityOf(Wild3Catalog.GuardianElement(medId)) switch
                {
                    Wild3Affinity.Weak => 3,
                    Wild3Affinity.Normal => 1,
                    Wild3Affinity.Resist => 0,
                    Wild3Affinity.Null => -2,
                    Wild3Affinity.Absorb => -3,
                    Wild3Affinity.Active50 => -3,
                    Wild3Affinity.Active100 => -4,
                    _ => 0,
                };
            }
            if (score > bestScore) { bestScore = score; bestSlot = s; }
        }
        return bestSlot;
    }

    /// <summary>The power of a Guardian's summon, from its action record (records 10 to 21 of 0x468950, power at +6).</summary>
    public const int SummonPower = 8;

    /// <summary>
    /// With at least 1 FP, spends all of <paramref name="memberIndex"/>'s FP to summon the Guardian in
    /// <paramref name="mediumSlot"/> and strike all living enemies with elemental damage.
    /// </summary>
    public int PartySummonGuardian(int memberIndex, int mediumSlot = 0)
    {
        // a summon spends all FP (the longplay's Force menu reads "FP Cost ALL" at 43 FP, and
        // Gallows's summon at 5:50:16 takes him from 77 to 0); the records allow 1 to 100
        LastSummonHealedParty = false;
        LastSummonInstantKoCount = 0;
        LastSummonStoppedTime = false;
        LastSummonInsufficientMtc = false;
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, 1) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        int medId = actor.GetMediumSlot(mediumSlot);
        if (medId < 0) return 0;
        // SCUS_972.03 0x00157F04 / 0x0022315C: Summon requires Current MTC > 0 (0x664A18), else "Insufficient MTC!".
        if (actor.Mtc <= 0)
        {
            LastSummonInsufficientMtc = true;
            _log.Add("Insufficient MTC!");
            return 0;
        }
        int spent = Math.Clamp(actor.Fp, 1, 100);
        int summonActionIdPre = Wild3Catalog.GuardianSummonActionId(medId);
        if (summonActionIdPre == 17 && SystemChronosActive) return 0;
        // SCUS_972.03 0x00159DF4..0x00159DFC: every Guardian Summon spends 1 MTC.
        actor.Mtc = Math.Max(0, actor.Mtc - 1);
        // SCUS_972.03 0x0015A940..0x0015A9AC: offensive Summons (including #19 Justine Attack) clear SOS Invisible (+0x279E);
        // #17 System Chronos and #18 Sacred Blood preserve Invisible.
        if (summonActionIdPre is not (17 or 18)) _invisible.Remove(memberIndex);
        // SCUS_972.03 0x0015A960: #17 System Chronos preserves caster FP to spend 25 FP per solo time-stopped turn.
        if (summonActionIdPre != 17) actor.Fp = 0;
        LastElementalAffinity = Wild3Affinity.Normal;
        Wild3Element elem = Wild3Catalog.GuardianElement(medId);
        int summonActionId = Wild3Catalog.GuardianSummonActionId(medId);
        int fallbackSummonPower = summonActionId switch { 16 => 1, 20 => 16, _ => SummonPower };
        int summonPower = GetActionRecord(summonActionId) is { Power: > 0 } rec ? rec.Power : fallbackSummonPower;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        // SCUS_972.03 Action #17 System Chronos (Dan Dairam, 0x0015A960 / 0x00194D50..0x00194EE0):
        // Freezes time (0x0058E340 bit 0x0400) for all other combatants so the summoner acts solo, spending 25 FP per bonus turn.
        if (summonActionId == 17)
        {
            SystemChronosActive = true;
            SystemChronosCasterIndex = memberIndex;
            LastSummonStoppedTime = true;
            _log.Add($"{actor.Name} stopped time with System Chronos!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        // SCUS_972.03 Action #19 Justine Attack (Justine, 0x0020B7F4 / 0x002097A0..0x00209C08):
        // Boss-immune instant KO (Fallen) with success chance = FP + 10*(weak elements) - 5*(resist/half/null/absorb elements).
        if (summonActionId == 19)
        {
            int koCount = 0;
            if (!IsBossBattle)
            {
                for (int ei = 0; ei < Enemies.Count; ei++)
                {
                    Wild3Enemy enemy = Enemies[ei];
                    // SCUS_972.03 0x0020B7D8 (+0x26F9 StatusLock) & 0x0020F9C0..0x0020FA9C (Bronze==5 / Glass) block #19 Justine Attack.
                    if (!enemy.Alive || enemy.ScriptedInvulnerable || enemy.Airborne
                        || enemy.StatusLocked || enemy.Status.HasFlag(Wild3Status.Glass) || enemy.IsFullyBronzed)
                        continue;
                    int chance = RetailJustineInstantKoChance(spent, enemy);
                    if (chance > 0 && _random.Next(100) < chance)
                    {
                        enemy.Hp = 0;
                        koCount++;
                        World.AwardMtcExp(actor, enemy.Level);
                        _log.Add($"{enemy.Name} fell to Justine Attack!");
                    }
                }
            }
            LastSummonInstantKoCount = koCount;
            Turn++;
            EvaluateOutcome();
            return koCount;
        }
        // SCUS_972.03 Action #18 Sacred Blood (Raftina, 0x20A330 / 0x20F960 / 0x210A94):
        // FP >= 25 cures Poison/Disease/Amnesia/Misery; FP >= 50 cures all 9 ailments; FP >= 75 also revives KO'd allies.
        if (summonActionId == 18)
        {
            LastSummonHealedParty = true;
            Wild3Status cureMask = Wild3Status.None;
            if (spent >= 25) cureMask |= Wild3Status.Poison | Wild3Status.Disease | Wild3Status.Amnesia | Wild3Status.Misery;
            if (spent >= 50) cureMask |= Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Confusion | Wild3Status.Glass | Wild3Status.Bronze;
            int totalHealed = 0;
            for (int mi = 0; mi < World.Party.Count; mi++)
            {
                if (!IsPartyMemberOnField(mi)) continue;
                Wild3PartyMember m = World.Party[mi];
                bool fallen = m.Hp <= 0;
                if (!fallen && cureMask != Wild3Status.None)
                {
                    Wild3Status allowedCure = FilterRetailStatusCureMaskForParty(mi, cureMask);
                    if (allowedCure != Wild3Status.None) { m.Status &= ~allowedCure; ClearPartyStatusTracking(mi, allowedCure); }
                }
                if (!fallen && m.Status.HasFlag(Wild3Status.Disease)) continue;
                int roll = 80 + _random.Next(40);
                int sbMax = EffectiveBattleMaxHp(m);
                int heal = RetailSacredBloodHeal(sbMax, spent, fallen, effMag, summonPower, roll);
                if (heal <= 0) continue;
                // SCUS_972.03 0x0015C968..0x0015C9B0: Zone 9 ResistanceField divides Kind==3 Summon heal (#18 Sacred Blood) by 5.
                if (ActiveFieldZone == Wild3BattleFieldZone.ResistanceField)
                    heal = fallen ? Math.Max(1, heal / 5) : heal / 5;
                if (heal <= 0) continue;
                if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0)
                {
                    if (fallen)
                    {
                        m.Hp = 1;
                        m.Status = Wild3Status.None;
                        ClearPartyStatusTracking(mi, ~Wild3Status.None);
                        totalHealed += 1;
                    }
                    else ApplyCorpseRingDropToOneOnParty(mi, m);
                    continue;
                }
                int before = Math.Max(0, m.Hp);
                m.Hp = Math.Min(EffectiveBattleMaxHp(m), before + heal);
                if (fallen) { m.Status = Wild3Status.None; ClearPartyStatusTracking(mi, ~Wild3Status.None); }
                SyncSosExitAfterHeal(mi, m);
                totalHealed += m.Hp - before;
            }
            Turn++;
            EvaluateOutcome();
            return totalHealed;
        }
        int totalDamage = 0;
        int[] summonDealt = new int[Enemies.Count];
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            Wild3Enemy enemy = Enemies[ei];
            if (!enemy.Alive) continue;
            enemy.LastAttackerMemberIndex = memberIndex;
            // SCUS_972.03 Action #14 Merciless Queen (Lolithia, Case 7 0x210980..0x210A58 -> 0x208D20 GravRate): min(MaxHP * FP / 100, MAG * 50)
            if (summonActionId == 14)
            {
                int mqRate = enemy.EffectiveVulnerability(enemy.GravRate);
                if (mqRate > 0 && (mqRate >= 100 || _random.Next(100) < mqRate))
                {
                    int mqDmg = RetailMercilessQueenDamage(enemy.MaxHp, spent, effMag);
                    int dealtMq = ApplyEnemyDamage(enemy, mqDmg, wakeSleep: true, isMagic: true, bypassMagicImmune: true);
                    summonDealt[ei] = dealtMq;
                    totalDamage += dealtMq;
                    if (!enemy.Alive) World.AwardMtcExp(actor, enemy.Level);
                }
                continue;
            }
            int effMdf = enemy.EffectiveMagicDefense;
            // the executable's summon (0x212CB8/0x212FE4): (MAG x power x mMag/16 - MGR) x spent/100, then 80 to 119 percent.
            // SCUS_972.03 0x0020D5A0: Kind==3 Guardian Summons bypass IsMagicImmune (which checks Kind==1 only), while Zone 9 (0x15C97C) divides Kind==1||3 by 5.
            int baseDmg = Math.Max(0, (effMag * summonPower * EnemyProtectMult(enemy) / 16 - effMdf) * spent / 100) * (80 + _random.Next(40)) / 100;
            if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) baseDmg = baseDmg * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
            Wild3Element hitElem = summonActionId is 10 or 11 or 12 or 13 or 15 or 21 ? elem : Wild3Element.None;
            int dealtSum = ApplyElementalHit(baseDmg, hitElem, enemy, SkillRank(actor, Wild3PersonalSkill.Weakness), isMagic: true, casterMemberIndex: memberIndex, bypassMagicImmune: true);
            summonDealt[ei] = dealtSum;
            totalDamage += dealtSum;
            // the executable's victory (0x1FF74C): killing blow with action #16 (Lucky Shot) guarantees the item drop
            if (!enemy.Alive && summonActionId == 16) _luckyShotKills.Add(ei);
            // SCUS_972.03 0x00200500..0x002005B0 -> 0x0018E220: Guardian Summon (#10..#21) kill awards MTC EXP,
            // and 0x1FF998..0x1FFD80 drops the matching Elemental Gem (98..105).
            if (!enemy.Alive)
            {
                World.AwardMtcExp(actor, enemy.Level);
                // In 0x00468950 only summons #10,#11,#12,#13,#15,#21 carry ElementBits; #14,#16..#20 are non-elemental (0).
                ushort killBits = GetActionRecord(summonActionId) is { } sr
                    ? sr.ElementBits
                    : (summonActionId is 10 or 11 or 12 or 13 or 15 or 21 ? ElementBitsOf(elem) : (ushort)0);
                if (killBits != 0) _elementalKillBits[ei] = killBits;
            }
        }
        TotalDamageDealt += totalDamage;
        ClearLastEnemyCounter();
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            if (!Enemies[ei].Alive) continue;
            Enemies[ei].LastAttackerMemberIndex = memberIndex;
            Wild3Element counterElem = summonActionId is 10 or 11 or 12 or 13 or 15 or 21 ? elem : Wild3Element.None;
            // SCUS_972.03 0x0021C548 & 0x0021C220: Guardian Summons have Kind==3 and check per-target damage > 0.
            if (TryTriggerEnemyCounter(ei, memberIndex, incomingCategory: 3, counterElem, incomingActionId: summonActionId, hitLanded: summonDealt[ei] > 0) > 0 || LastEnemyCounterActionId >= 0)
                break;
        }
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Computes retail <c>SCUS_972.03 0x002097A0..0x00209C08</c> instant-KO chance for <c>#19 Justine Attack</c>:
    /// starts at caster FP (<c>1..100</c>), adds <c>+10</c> per elemental weakness, and subtracts <c>-5</c> per elemental resistance/immunity.
    /// </summary>
    public static int RetailJustineInstantKoChance(int spentFp, Wild3Enemy target)
    {
        int chance = Math.Clamp(spentFp, 0, 100);
        ReadOnlySpan<Wild3Element> allElements =
        [
            Wild3Element.Fire, Wild3Element.Water, Wild3Element.Earth, Wild3Element.Wind,
            Wild3Element.Ice, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark,
        ];
        foreach (Wild3Element el in allElements)
        {
            Wild3Affinity aff = target.AffinityOf(el);
            if (aff == Wild3Affinity.Weak) chance += 10;
            else if (aff is Wild3Affinity.Resist or Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100) chance -= 5;
        }
        return Math.Clamp(chance, 0, 100);
    }

    /// <summary>
    /// Advances Dan Dairam's <c>#17 System Chronos</c> time-stop after one solo caster turn (<c>SCUS_972.03 0x00194E80</c>),
    /// draining 25 FP and returning <c>true</c> while time remains frozen, or <c>false</c> when time resumes.
    /// </summary>
    public bool ConsumeSystemChronosTurn()
    {
        if (!SystemChronosActive) return false;
        if (SystemChronosCasterIndex < 0 || SystemChronosCasterIndex >= World.Party.Count
            || World.Party[SystemChronosCasterIndex].Hp <= 0 || Outcome != Wild3BattleOutcome.Ongoing)
        {
            SystemChronosActive = false;
            SystemChronosCasterIndex = -1;
            _log.Add("And time resumes...");
            return false;
        }
        Wild3PartyMember caster = World.Party[SystemChronosCasterIndex];
        caster.Fp = Math.Max(0, caster.Fp - 25);
        if (caster.Fp <= 0)
        {
            SystemChronosActive = false;
            SystemChronosCasterIndex = -1;
            _log.Add("And time resumes...");
            return false;
        }
        return true;
    }

    /// <summary>
    /// Attempts to pickpocket/steal <paramref name="enemyIndex"/>'s retail <c>BTLMON.BIN</c> steal item.
    /// Returns the stolen retail item ID on success, or -1 if nothing was stolen.
    /// </summary>

    /// <summary>Unleashes Lombardia's signature aerial <c>Draconic Gunblaze</c> (50 FP) across all living enemies during <see cref="IsLombardiaBattle"/>.</summary>
    /// <summary>
    /// Returns the retail <c>SCUS_972.03 0x00468950</c> vehicle combat action IDs available to <paramref name="memberIndex"/>:
    /// Sandcraft crew station actions (<c>94..96</c> Helm, <c>97..99</c> Harpoon, <c>100..102</c> Main Cannon,
    /// <c>103..105</c> Support/Engineer) or Lombardia aerial actions (<c>110..117</c>).
    /// </summary>
    public IReadOnlyList<int> AvailableVehicleActions(int memberIndex)
    {
        if (IsSandcraftBattle)
        {
            return World.GetSandcraftStation(memberIndex) switch
            {
                0 => [94, 95, 96],
                1 => [97, 98, 99],
                2 => [100, 101, 102],
                _ => [103, 104, 105],
            };
        }
        if (IsLombardiaBattle)
            return LombardiaOverheatTurns > 0 ? [] : [110, 111, 112, 113, 114, 115, 116, 117];
        return [];
    }

    /// <summary>Retail Sandcraft Armament sub-menu actions (<c>Right</c> cross cell, icon 24) for <paramref name="memberIndex"/>'s assigned station.</summary>
    public IReadOnlyList<int> AvailableSandcraftArmamentActions(int memberIndex)
    {
        if (!IsSandcraftBattle) return [];
        return World.GetSandcraftStation(memberIndex) switch
        {
            0 => [94, 95],
            1 => [97, 98],
            2 => [100, 101],
            _ => [103, 104],
        };
    }

    /// <summary>Retail Sandcraft 25-FP Force Ability (<c>Left</c> cross cell, icon 20) for <paramref name="memberIndex"/>'s assigned station (<c>96</c>/<c>99</c>/<c>102</c>/<c>105</c>).</summary>
    public int AvailableSandcraftForceAction(int memberIndex)
    {
        if (!IsSandcraftBattle) return -1;
        return World.GetSandcraftStation(memberIndex) switch
        {
            0 => 96,
            1 => 99,
            2 => 102,
            _ => 105,
        };
    }

    /// <summary>Retail Lombardia Dragon ARM abilities (<c>SCUS_972.03 0x0025A940..0x0025AA1C</c>, <c>Right</c> cross cell, icon 26: <c>112</c> Cerebral Matter, <c>113</c> Epidermal Shell, <c>115</c> Mighty Might).</summary>
    public IReadOnlyList<int> AvailableLombardiaDragonArmActions() =>
        IsLombardiaBattle && LombardiaOverheatTurns <= 0 ? [112, 113, 115] : [];

    /// <summary>Retail Lombardia Force abilities (<c>SCUS_972.03 0x0025A880..0x0025A938</c>, <c>Left</c> cross cell, icon 20: <c>116</c> Self-regeneration [25 FP], <c>117</c> Draconic Gun Blaster [ALL FP]).</summary>
    public IReadOnlyList<int> AvailableLombardiaForceActions() =>
        IsLombardiaBattle && LombardiaOverheatTurns <= 0 ? [116, 117] : [];

    /// <summary>
    /// Retail minimum FP required to select/execute a Sandcraft (<c>94..105</c>) or Lombardia (<c>110..119</c>) action
    /// (<c>SCUS_972.03 0x00468950 +0x02</c>, checked at <c>0x002586F4</c>, <c>0x00258824</c>, <c>0x0025A8E4</c>, <c>0x0025A9BC</c>, and <c>0x0025D6A0..0x0025D788</c>).
    /// </summary>
    public static int RetailVehicleActionFpRequirement(int actionId, Wild3ActionRecord? record = null)
    {
        if (record is Wild3ActionRecord r)
            return actionId == 117 ? Math.Max(1, (int)r.FpMin) : r.FpMin;
        return actionId switch
        {
            94 or 97 or 98 => 8,
            95 or 100 => 16,
            96 or 99 or 102 or 105 or 116 => 25,
            101 or 104 => 24,
            103 => 4,
            112 or 113 => 10,
            115 => 50,
            117 => 1,
            _ => 0,
        };
    }

    /// <summary>
    /// Retail FP actually deducted from shared Slot 5 FP (<c>0x0059E374</c>) on execution:
    /// <c>SCUS_972.03 0x001FA630..0x001FA690</c> deducts 25 FP ONLY for Sandcraft Force actions (<c>96/99/102/105</c>);
    /// <c>SCUS_972.03 0x0025E670..0x0025E6D0</c> deducts 25 FP for Lombardia <c>#116</c> and drains all FP for <c>#117</c>;
    /// all other Sandcraft/Lombardia actions (<c>94/95/97/98/100/101/103/104/110/111/112/113/114/115/118/119</c>) spend 0 FP.
    /// </summary>
    public static int RetailVehicleActionFpSpend(int actionId, int currentFp) => actionId switch
    {
        96 or 99 or 102 or 105 or 116 => 25,
        117 => Math.Clamp(currentFp, 1, 100),
        _ => 0,
    };

    /// <summary>
    /// Retail Sandcraft (<c>SCUS_972.03 0x00258690..0x002589A8</c>) and Lombardia (<c>0x0025A850..0x0025AA20</c>, <c>0x0025D6A0..0x0025D788</c>)
    /// vehicle command availability check covering shared Slot 5 FP requirements, position/harpoon state, ammo capacity, and elemental shells.
    /// </summary>
    public bool IsVehicleActionEnabled(int memberIndex, int actionId, out string? disabledReason)
    {
        disabledReason = null;
        if (memberIndex < 0 || memberIndex >= World.Party.Count) { disabledReason = "Invalid crew member."; return false; }
        bool isSandcraftAct = actionId is >= 94 and <= 105;
        bool isLombardiaAct = actionId is >= 110 and <= 119;
        if ((isSandcraftAct && !IsSandcraftBattle) || (isLombardiaAct && !IsLombardiaBattle) || (!isSandcraftAct && !isLombardiaAct))
        {
            disabledReason = "Vehicle action unavailable.";
            return false;
        }
        Wild3PartyMember actor = World.Party[memberIndex];
        string name = _catalog is { SkillNames: { } sn } && actionId < sn.Count && sn[actionId].Length > 0 ? sn[actionId] : $"Action #{actionId}";
        if (IsLombardiaBattle && LombardiaOverheatTurns > 0) { disabledReason = "Lombardia is overheated and cannot act!"; return false; }
        if (IsPartyIncapacitatedToAct(memberIndex, actor)) { disabledReason = $"{actor.Name} cannot act!"; return false; }
        int fpReq = RetailVehicleActionFpRequirement(actionId, GetActionRecord(actionId));
        if (actor.Fp < fpReq) { disabledReason = $"{actor.Name} needs {fpReq} FP for {name}!"; return false; }
        switch (actionId)
        {
            case 94 when SandcraftPositionState >= 2:
                disabledReason = "Already behind the target!";
                return false;
            case 97 or 99 when SandcraftHarpoonState != 0:
                disabledReason = "Harpoon is already anchored!";
                return false;
            case 98 when SandcraftHarpoonState != 1:
                disabledReason = "No harpoon anchor to retract!";
                return false;
            case 100 or 102 when SandcraftAmmo <= 0:
                disabledReason = $"{actor.Name}: No bullets!";
                return false;
            case 101 when !World.HasAnySandcraftShell:
                disabledReason = "No elements available.";
                return false;
            case 103 when SandcraftAmmo >= SandcraftMaxAmmo:
                disabledReason = "Sandcraft ammo is already full!";
                return false;
            case 114 when LombardiaAmmo <= 0:
                disabledReason = "Lombardia: No missiles!";
                return false;
        }
        return true;
    }

    /// <summary>
    /// Executes one of the 12 retail Sandcraft actions (<c>94..105</c>) or 8 Lombardia aerial actions (<c>110..117</c>)
    /// decoded from <c>SCUS_972.03 0x00468950</c> &amp; <c>0x002D9E10</c>.
    /// </summary>
    public Wild3VehicleActionOutcome ExecuteVehicleAction(int memberIndex, int actionId, int enemyIndex = 0)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count)
            return new Wild3VehicleActionOutcome(false, actionId, $"Action #{actionId}", 0, false, false, "Invalid crew member.");
        bool isSandcraftAct = actionId is >= 94 and <= 105;
        bool isLombardiaAct = actionId is >= 110 and <= 119;
        if ((isSandcraftAct && !IsSandcraftBattle) || (isLombardiaAct && !IsLombardiaBattle) || (!isSandcraftAct && !isLombardiaAct))
            return new Wild3VehicleActionOutcome(false, actionId, $"Action #{actionId}", 0, false, false, "Vehicle action unavailable.");

        Wild3PartyMember actor = World.Party[memberIndex];
        Wild3ActionRecord? rec = GetActionRecord(actionId);
        // SCUS_972.03 0x001FA630..0x001FA690 & 0x0025E670..0x0025E6D0:
        // Only #96/#99/#102/#105/#116 deduct 25 FP and #117 drains all FP; all other actions require FpMin (+0x02) without spending FP.
        int fpSpend = RetailVehicleActionFpSpend(actionId, actor.Fp);
        int fpReq = rec is not null ? RetailVehicleActionFpRequirement(actionId, rec) : fpSpend;
        string name = _catalog is { SkillNames: { } sn } && actionId < sn.Count && sn[actionId].Length > 0
            ? sn[actionId]
            : $"Action #{actionId}";
        if (IsLombardiaBattle && LombardiaOverheatTurns > 0)
            return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "Lombardia is overheated and cannot act!");
        if (!TryResolvePartyMember(memberIndex, out _, fpReq) || IsPartyIncapacitatedToAct(memberIndex, actor))
            return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"{actor.Name} needs {fpReq} FP for {name}!");
        // SCUS_972.03 0x0025874C..0x00258980: Sandcraft menu/execution state gates (#94 pos<2, #97/#99 unanchored, #98 anchored-only, #103 not full).
        switch (actionId)
        {
            case 94 when SandcraftPositionState >= 2:
                return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "Already behind the target!");
            case 97 or 99 when SandcraftHarpoonState != 0:
                return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "Harpoon is already anchored!");
            case 98 when SandcraftHarpoonState != 1:
                return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "No harpoon anchor to retract!");
            case 103 when SandcraftAmmo >= SandcraftMaxAmmo:
                return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "Sandcraft ammo is already full!");
        }

        int targetIdx = enemyIndex >= 0 && enemyIndex < _enemies.Count && _enemies[enemyIndex].Alive
            ? enemyIndex
            : FirstLivingEnemyIndex();

        int sandcraftAssistTarget = actionId == 104
            ? (enemyIndex >= 0 && enemyIndex < World.Party.Count && World.Party[enemyIndex].Hp > 0 ? enemyIndex : memberIndex)
            : -1;

        // SCUS_972.03 0x00204E88..0x00204EF8: Sandcraft #104 crew speed timer (0x5BE698[crewIdx]) ticks down by 1 when that crew member acts.
        if (isSandcraftAct && (actionId != 104 || sandcraftAssistTarget != memberIndex))
            TickSandcraftCrewSpeedAfterAction(memberIndex);

        switch (actionId)
        {
            // Sandcraft Helm (94..96): SCUS_972.03 0x004DB630, 0x001FBFD4..0x001FBFF4 (0x5BE6A2), 0x0021583C..0x00215884
            case 94:
                SyncVehicleFp(actor.Fp - fpSpend);
                SandcraftPositionState = Math.Min(2, SandcraftPositionState + 1);
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true,
                    SandcraftPositionState >= 2
                        ? $"{actor.Name} maneuvers behind the target (+100% Sandcraft damage this round)!"
                        : $"{actor.Name} flanks beside the target (+50% Sandcraft damage this round)!");
            case 95:
            {
                // SCUS_972.03 0x00215260..0x002152B0 & 0x0021583C..0x00215884: Flash Bomb rolls rand()%100 < EvaDownRate (+0x274A)
                // only when enemy does not already have EvaHalved (+0x2704 == 0) and is not StatusLocked.
                SyncVehicleFp(actor.Fp - fpSpend);
                bool anyLowered = false;
                foreach (Wild3Enemy e in _enemies)
                {
                    if (!e.Alive || e.EvaHalved || e.StatusLocked || IsEnemyBlockedByGlassOrFullBronze(e)) continue;
                    int rate = Math.Clamp(e.EvaDownRate, 0, 100);
                    if (rate > 0 && (rate >= 100 || _random.Next(100) < rate))
                    {
                        // SCUS_972.03 0x00215848..0x0021586C: writes 9988(s1) (EvaHalved) only and calls 0x206C80 without clearing 9972(s1) (EvaBoosted).
                        e.EvaHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom);
                        e.EvaHalved = true;
                        anyLowered = true;
                    }
                }
                Turn++;
                // SCUS_972.03 0x0021583C..0x00215844: when Flash Bomb resist check fails, s3 stays 0 (no effect / fail).
                return new Wild3VehicleActionOutcome(anyLowered, actionId, name, 0, false, anyLowered,
                    anyLowered ? $"{actor.Name} fires Flash Bomb — enemy EVA lowered!" : $"{actor.Name} fires Flash Bomb — no effect!");
            }
            case 96:
            {
                // SCUS_972.03 0x001FA610 -> 0x00215260..0x002152B0 & 0x0021583C & 0x001FBFD4:
                // Feint & Pursue moves behind target (0x5BE6A2=2, +100% dmg) and rolls EvaDownRate (+0x274A) if not already EvaHalved/StatusLocked.
                SyncVehicleFp(actor.Fp - fpSpend);
                SandcraftPositionState = 2;
                bool lowered = false;
                if (targetIdx >= 0 && _enemies[targetIdx].Alive)
                {
                    Wild3Enemy te = _enemies[targetIdx];
                    if (!te.EvaHalved && !te.StatusLocked && !IsEnemyBlockedByGlassOrFullBronze(te))
                    {
                        int rate = Math.Clamp(te.EvaDownRate, 0, 100);
                        if (rate > 0 && (rate >= 100 || _random.Next(100) < rate))
                        {
                            // SCUS_972.03 0x00215848..0x0021586C: writes 9988(s1) (EvaHalved) only without clearing 9972(s1) (EvaBoosted).
                            te.EvaHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom);
                            te.EvaHalved = true;
                            lowered = true;
                        }
                    }
                }
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true,
                    lowered ? $"{actor.Name} moves behind target with Flash Bomb (+100% damage & enemy EVA down)!" : $"{actor.Name} moves behind target (+100% damage)!");
            }
            // Sandcraft Harpoon (97..99): SCUS_972.03 0x00215004..0x002150A8, 0x0021588C, 0x001FCF64..0x001FD500 (0x5BE6A4 / 0x5BE6AA)
            case 97:
            {
                SyncVehicleFp(actor.Fp - fpSpend);
                int harpoonSht = World.HasRetailSandcraftParts ? World.SandcraftHarpoonSht + World.SandcraftCannonLevel * 12 : World.SandcraftCannonLevel * 12;
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 1, harpoonSht, allEnemies: false, actionId);
                if (!LastAttackEvaded) SandcraftHarpoonState = Math.Max(SandcraftHarpoonState, 1);
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false,
                    LastAttackEvaded ? $"{actor.Name}'s Harpoon missed!" : $"{actor.Name} fires Harpoon for {dmg} and anchors target (enemy RFX halved)!");
            }
            case 98:
                // SCUS_972.03 0x001FD20C..0x001FD24C & 0x00215D3C: Retract Harpoon deals 0 damage and drags anchored foe close (0x5BE6A4: 1 -> 2, +100% Sandcraft damage).
                SyncVehicleFp(actor.Fp - fpSpend);
                if (SandcraftHarpoonState == 1) SandcraftHarpoonState = 2;
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true,
                    SandcraftHarpoonState >= 2
                        ? $"{actor.Name} retracts Harpoon — target dragged close (+100% Sandcraft damage)!"
                        : $"{actor.Name} attempts to retract Harpoon (no anchor attached).");
            case 99:
            {
                // SCUS_972.03 0x001FD45C..0x001FD500: Fire & Retract executes #97 (harpoon hit + anchor) and #98 (retract -> 0x5BE6A4=2) in one turn.
                SyncVehicleFp(actor.Fp - fpSpend);
                int harpoonSht = World.HasRetailSandcraftParts ? World.SandcraftHarpoonSht + World.SandcraftCannonLevel * 12 : World.SandcraftCannonLevel * 12;
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 1, harpoonSht, allEnemies: false, 97);
                if (!LastAttackEvaded) SandcraftHarpoonState = 2;
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false,
                    LastAttackEvaded ? $"{actor.Name}'s Fire & Retract missed!" : $"{actor.Name} fires and retracts Harpoon for {dmg} (+100% Sandcraft damage & enemy RFX halved)!");
            }
            // Sandcraft Main Cannon (100..102): SCUS_972.03 0x002D7978 requires loaded Sandcraft cannon ammo
            case 100:
            {
                if (SandcraftAmmo <= 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"{actor.Name}: No bullets!");
                SyncVehicleFp(actor.Fp - fpSpend);
                SandcraftAmmo--;
                // SCUS_972.03 0x0021594C & 0x00216438: Main Gun applies loaded elemental shell affinity via ApplyElementalHit
                // rather than an invented flat 1.5x non-elemental multiplier.
                Wild3Element shellElem = SandcraftLoadedElement;
                SandcraftLoadedElement = Wild3Element.None;
                int cannonSht = World.HasRetailSandcraftParts ? World.SandcraftCannonSht + World.SandcraftCannonLevel * 12 : World.SandcraftCannonLevel * 12;
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 50, cannonSht, allEnemies: false, actionId, shellElem);
                string elemTag = shellElem != Wild3Element.None ? $" ({shellElem} shell)" : "";
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false, $"{actor.Name} fires Main Gun{elemTag} for {dmg} ({SandcraftAmmo}/{SandcraftMaxAmmo} ammo)!");
            }
            case 101:
            {
                // SCUS_972.03 0x002587B4..0x00258820 & 0x00215A30..0x00215A94: requires at least 1 owned elemental shell (#32..#39);
                // fails with retail BattleCommandNotices[1] ("No elements available.") when none are owned.
                int shellIdx = World.GetSandcraftShellCount(World.SelectedSandcraftShellIndex) > 0
                    ? World.SelectedSandcraftShellIndex
                    : World.FirstOwnedSandcraftShellIndex();
                if (shellIdx < 0 || !World.TryConsumeSandcraftShell(shellIdx))
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "No elements available.");
                SyncVehicleFp(actor.Fp - fpSpend);
                World.SelectSandcraftShell(shellIdx);
                SandcraftLoadedElement = Wild3World.SandcraftShellElement(shellIdx);
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true,
                    $"{SandcraftLoadedElement} elemental properties added!");
            }
            case 102:
            {
                if (SandcraftAmmo <= 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"{actor.Name}: No bullets!");
                SyncVehicleFp(actor.Fp - fpSpend);
                int firedShells = SandcraftAmmo;
                SandcraftAmmo = 0;
                // SCUS_972.03 0x00215A9C..0x00215B68: Full Barrage scales linearly by remaining shells:
                // (ATT * 2 - enemyDEF) * firedShells * 50 * (80..119) / 100, applying loaded elemental shell affinity (0x00216438).
                int scale = 50 * firedShells;
                Wild3Element shellElem = SandcraftLoadedElement;
                SandcraftLoadedElement = Wild3Element.None;
                int cannonSht = World.HasRetailSandcraftParts ? World.SandcraftCannonSht + World.SandcraftCannonLevel * 12 : World.SandcraftCannonLevel * 12;
                // SCUS_972.03 0x00468950[102] (TargetScope=0x01) & 0x00215A9C: Full Barrage fires all remaining shells at one target.
                int dmg = DealVehicleDamage(memberIndex, targetIdx, scale, cannonSht, allEnemies: false, actionId, shellElem);
                string elemTag = shellElem != Wild3Element.None ? $" ({shellElem} shell)" : "";
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false, $"{actor.Name} fires Full Salvo ({firedShells} shells){elemTag} for {dmg}!");
            }
            // Sandcraft Engineer / Support (103..105): #103 reloads magazine, #104 buff=0x0020 (RFX Up)
            case 103:
                SyncVehicleFp(actor.Fp - fpSpend);
                SandcraftAmmo = SandcraftMaxAmmo;
                foreach (Wild3PartyMember m in World.Party) if (m.Hp > 0) m.Bullets = m.MaxBullets;
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"{actor.Name} reloads all Sandcraft ammunition ({SandcraftAmmo}/{SandcraftMaxAmmo})!");
            case 104:
            {
                // SCUS_972.03 0x00215BAC..0x00215C5C: single-crew target (10(v1)); fails (s3=0) if 0x5BE698[target] != 0;
                // otherwise arms target-Luck-scaled 3..6 action timer (0x206A80) on that crew member only without clearing Slow.
                SyncVehicleFp(actor.Fp - fpSpend);
                int crewTarget = sandcraftAssistTarget;
                Wild3PartyMember targetCrew = World.Party[crewTarget];
                Turn++;
                if (_sandcraftSpeedTurns.ContainsKey(crewTarget))
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"{targetCrew.Name}: {name} had no effect!");
                _sandcraftSpeedTurns[crewTarget] = RetailBuffDuration(LuckTierOf(crewTarget, targetCrew), _buffDurationRandom);
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"{actor.Name} assists {targetCrew.Name}'s piloting (RFX UP)!");
            }
            case 105:
            {
                // SCUS_972.03 0x00215C64..0x00215D34 & 0x0015CBEC..0x0015CC34: Sandcraft Repair heals shared Slot 5 VehicleHp by MAG * 100 * (80 + rand() % 40) / 100;
                // Corpse Ring (#146) reverses heals from party casters (< 4), dropping Slot 5 VehicleHp to 1.
                SyncVehicleFp(actor.Fp - fpSpend);
                int totalHeal = 0;
                int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
                int rollPct = 80 + _random.Next(40);
                int retailHeal = Math.Max(1, effMag * 100 * rollPct / 100);
                bool corpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
                if (corpseRing)
                {
                    if (VehicleHp > 1) VehicleHp = 1;
                }
                else
                {
                    int before = VehicleHp;
                    VehicleHp = Math.Min(VehicleMaxHp, VehicleHp + retailHeal);
                    totalHeal = VehicleHp - before;
                }
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, totalHeal, true, false,
                    corpseRing ? $"Corpse Ring reversed {actor.Name}'s repair (Sandcraft dropped to 1 HP)!" : $"{actor.Name} repairs the Sandcraft (+{totalHeal} HP)!");
            }
            // Lombardia Aerial Actions (110..119): SCUS_972.03 0x00216DE0..0x002181B0
            case 110:
            {
                // SCUS_972.03 0x00216FFC..0x002170C0 & 0x00217ECC..0x00217F40: #110 deals (ATT * 2 - DEF) * 10 * (80..119) / 100 and grants +6 FP AFTER damage.
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 10, vehicleBonus: 0, allEnemies: false, actionId);
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false, $"Lombardia strikes with {name} for {dmg}!");
            }
            case 111:
                PartyGuard(memberIndex);
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, "Lombardia defends!");
            // SCUS_972.03 0x002170C8..0x002173D0: dedicated non-refreshing Lombardia timers (#112 0x5BE70A, #113 0x5BE70C, #115 0x5BE70E)
            // fail (s3=0, no effect) when already active and do NOT clear debuffs; #116 heals Slot 5 by MAG*(80..119).
            case 112:
                SyncVehicleFp(actor.Fp - fpSpend);
                Turn++;
                if (LombardiaSpeedTurns > 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"Lombardia: {name} had no effect!");
                LombardiaSpeedTurns = RetailBuffDuration(LuckTierOf(memberIndex, actor), _buffDurationRandom);
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"Lombardia activates {name} (RFX + EVA UP)!");
            case 113:
                SyncVehicleFp(actor.Fp - fpSpend);
                Turn++;
                if (LombardiaBarrierTurns > 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"Lombardia: {name} had no effect!");
                LombardiaBarrierTurns = RetailBuffDuration(LuckTierOf(memberIndex, actor), _buffDurationRandom);
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"Lombardia activates {name} (DEF + MGR UP)!");
            case 114:
            {
                // SCUS_972.03 0x002171A8..0x00217270 & 0x00217ECC: #114 Missile Might consumes 1 missile (0x59E38E), deals (ATT * 2 - DEF) * 16 * (80..119) / 100, and grants 0 FP.
                if (LombardiaAmmo <= 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"Lombardia: No missiles!");
                LombardiaAmmo--;
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 16, vehicleBonus: 0, allEnemies: false, actionId);
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false, $"Lombardia launches {name} for {dmg} ({LombardiaAmmo}/{LombardiaMaxAmmo} missiles)!");
            }
            case 115:
                SyncVehicleFp(actor.Fp - fpSpend);
                Turn++;
                if (LombardiaOverdriveTurns > 0)
                    return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, $"Lombardia: {name} had no effect!");
                LombardiaOverdriveTurns = RetailBuffDuration(LuckTierOf(memberIndex, actor), _buffDurationRandom);
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"Lombardia roars {name} (Overdrive: +200% DMG & 2x FP)!");
            case 116:
            {
                // SCUS_972.03 0x002172E4..0x002173D0 & 0x0015CBEC..0x0015CC34: Lombardia Heal restores shared Slot 5 VehicleHp by MAG * 100 * (80 + rand() % 40) / 100;
                // Corpse Ring (#146) reverses heals from party casters (< 4), dropping Slot 5 VehicleHp to 1.
                SyncVehicleFp(actor.Fp - fpSpend);
                int totalHeal = 0;
                int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
                int rollPct = 80 + _random.Next(40);
                int retailHeal = Math.Max(1, effMag * 100 * rollPct / 100);
                bool corpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
                if (corpseRing)
                {
                    if (VehicleHp > 1) VehicleHp = 1;
                }
                else
                {
                    int before = VehicleHp;
                    VehicleHp = Math.Min(VehicleMaxHp, VehicleHp + retailHeal);
                    totalHeal = VehicleHp - before;
                }
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, totalHeal, true, false,
                    corpseRing ? $"Corpse Ring reversed Lombardia's {name} (Lombardia dropped to 1 HP)!" : $"Lombardia casts {name} (+{totalHeal} HP)!");
            }
            case 117:
            {
                int dmg = PartyDraconicGunblaze(memberIndex, fpSpend);
                return new Wild3VehicleActionOutcome(dmg > 0, actionId, name, dmg, false, false,
                    dmg > 0 ? $"Lombardia unleashes {name} ({fpSpend} FP) for {dmg}!" : $"{actor.Name} needs FP for {name}!");
            }
            case 118:
            {
                // SCUS_972.03 0x002174D4..0x00217628: Lombardia Critical Dive = (ATT * 2 - DEF) * 10 * (80..119)/100 * 3/2 * (2.0 + 0.25 * PS#22).
                int dmg = DealVehicleDamage(memberIndex, targetIdx, 10, vehicleBonus: 0, allEnemies: false, actionId);
                return new Wild3VehicleActionOutcome(true, actionId, name, dmg, false, false, $"Lombardia unleashes critical strike for {dmg}!");
            }
            case 119:
            {
                // SCUS_972.03 0x00217630..0x00217650: Lombardia Reload copies maxAmmo (0x59E38C) -> ammo (0x59E38E).
                LombardiaAmmo = LombardiaMaxAmmo;
                Turn++;
                return new Wild3VehicleActionOutcome(true, actionId, name, 0, false, true, $"Lombardia reloads missiles ({LombardiaAmmo}/{LombardiaMaxAmmo})!");
            }
        }
        return new Wild3VehicleActionOutcome(false, actionId, name, 0, false, false, "Unsupported vehicle action.");
    }

    /// <summary>
    /// Retail explicit Sandcraft Elemental Shell loader (<c>SCUS_972.03 0x002E35E4..0x002E3600</c>, Action #101):
    /// consumes 1 owned shell (<paramref name="elementIndex"/> 0..7 = Fire..Dark) and sets <see cref="SandcraftLoadedElement"/>,
    /// or returns retail <c>BattleCommandNotices[1]</c> (<c>"No elements available."</c>) when none are owned.
    /// </summary>
    public Wild3VehicleActionOutcome PrepareSandcraftElementalShell(int memberIndex, int elementIndex, Wild3Executable? executable = null)
    {
        string noElemNotice = executable is { BattleCommandNotices.Count: > 1 } && executable.BattleCommandNotices[1].Length > 0
            ? executable.BattleCommandNotices[1] : "No elements available.";
        if (!IsSandcraftBattle || memberIndex < 0 || memberIndex >= World.Party.Count)
            return new Wild3VehicleActionOutcome(false, 101, "Prepare elemental ammo.", 0, false, false, noElemNotice);
        if (elementIndex is < 0 or >= 8 || World.GetSandcraftShellCount(elementIndex) <= 0)
            return new Wild3VehicleActionOutcome(false, 101, "Prepare elemental ammo.", 0, false, false, noElemNotice);
        Wild3ActionRecord? rec = GetActionRecord(101);
        int fpReq = rec is not null ? RetailVehicleActionFpRequirement(101, rec) : 0;
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpReq) || IsPartyIncapacitatedToAct(memberIndex, actor))
            return new Wild3VehicleActionOutcome(false, 101, "Prepare elemental ammo.", 0, false, false, $"{World.Party[memberIndex].Name} needs {fpReq} FP!");
        // SCUS_972.03 0x001FA630..0x001FA690: #101 requires FpMin (24) without spending FP (FpSpend == 0).
        SyncVehicleFp(actor.Fp);
        World.TryConsumeSandcraftShell(elementIndex);
        World.SelectSandcraftShell(elementIndex);
        SandcraftLoadedElement = Wild3World.SandcraftShellElement(elementIndex);
        string shellLabel = executable is { SandcraftElementalShellLabels.Count: > 7 } && executable.SandcraftElementalShellLabels[elementIndex].Length > 0
            ? executable.SandcraftElementalShellLabels[elementIndex] : $"{SandcraftLoadedElement} elemental shell";
        Turn++;
        return new Wild3VehicleActionOutcome(true, 101, shellLabel, 0, false, true, $"{actor.Name} loads {shellLabel}!");
    }

    private int DealVehicleDamage(int memberIndex, int targetIdx, int retailScale, int vehicleBonus, bool allEnemies, int actionId, Wild3Element element = Wild3Element.None)
    {
        Wild3PartyMember actor = World.Party[memberIndex];
        // SCUS_972.03 0x00215898/0x0021594C/0x00215A9C (Sandcraft) & 0x0021700C/0x002171BC/0x002174E4 (Lombardia):
        // uses acting Drifter's combat ATT (+9944, including Medium & equipped Sandcraft part SHT) with no synthetic Level*2+20 offset.
        int baseAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + vehicleBonus;
        LastAttackEvaded = false;
        LastAttackCritical = false;
        int total = 0;
        int[] vehDealt = new int[_enemies.Count];
        bool anyHitLanded = false;
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            if (!_enemies[ei].Alive) continue;
            if (!allEnemies && ei != targetIdx) continue;
            Wild3Enemy enemy = _enemies[ei];
            bool sandcraftCrit = false;
            // SCUS_972.03 0x00214D80..0x00215258: Sandcraft #97 (Harpoon), #100 (Main Gun), & #102 (Full Barrage) hit/evade & Critical Hit checks.
            if (IsSandcraftBattle && actionId is 97 or 100 or 102)
            {
                // SCUS_972.03 0x002150B0..0x00215104: Anchored (== 1) or Retracted (== 2) Harpoon skips #100/#102 hit check.
                bool skipHitCheck = (actionId is 100 or 102 && SandcraftHarpoonState >= 1)
                    || enemy.Asleep
                    || (enemy.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                    || enemy.IsFullyBronzed;
                if (!skipHitCheck)
                {
                    int pilotAim = EffectivePartyAimWithMedium(memberIndex, actor)
                        + (World.HasRetailSandcraftParts ? (actionId == 97 ? World.SandcraftHarpoonHit : World.SandcraftCannonHit) : 0);
                    int hitThreshold = 900 + pilotAim - EffectiveEnemyEva(enemy);
                    if (_random.Next(1000) >= hitThreshold)
                    {
                        LastAttackEvaded = true;
                        continue;
                    }
                }
                // SCUS_972.03 0x00215120..0x002151A4 -> 0x00204DA0: Elemental Null/Active50/Active100 sets 10468(s0)=1 and suppresses Critical.
                bool blockedByShellAffinity = element != Wild3Element.None
                    && enemy.AffinityOf(element) is Wild3Affinity.Null or Wild3Affinity.Active50 or Wild3Affinity.Active100;
                bool canSandcraftCrit = actionId == 97 || (actionId is 100 or 102 && SandcraftHarpoonState >= 1);
                if (canSandcraftCrit && !blockedByShellAffinity && !enemy.Status.HasFlag(Wild3Status.Glass) && !enemy.IsFullyBronzed && !enemy.IsPhysicalImmune)
                {
                    int partCrt = actionId == 97 ? World.SandcraftHarpoonCrt : World.SandcraftCannonCrt;
                    int critThresh = 5 + (LuckTierOf(memberIndex, actor) - 2) * 2 + partCrt;
                    if (_random.Next(48) < critThresh)
                    {
                        sandcraftCrit = true;
                        LastAttackCritical = true;
                        if (actionId == 97) SandcraftHarpoonCriticalLock = true; // 0x002150A4 -> 0x5BE6AA = 1
                    }
                }
            }
            anyHitLanded = true;
            // SCUS_972.03 0x00468950: #97/#100/#102/#110/#118 are Kind==0; #114 Missile Might is Kind==2 (bypasses Shield 75/100 at 0x00217C28 & PhysicalImmune at 0x00204B28; all vehicle hits skip Zone 8 DefenseField at 0x0015C878..0x0015C8DC).
            bool isKindZeroVehicle = actionId is 97 or 100 or 102 or 110 or 118;
            // SCUS_972.03 0x002158A8..0x00215B58 (Sandcraft: #97 x1, #100 x50, #102 x50*ammo) & 0x0021700C..0x0021760C (Lombardia: #110 x10, #114 x16, #118 x10*3/2*(2+0.25*PS#22)):
            // exact integer (ATT * 2 - enemyDEF) * retailScale * (80..119) / 100, clamped at >= 0 (NOT forced to 1).
            int effDef = EffectiveEnemyDefense(enemy);
            long raw = Math.Max(0L, ((long)baseAtk * AttackPower - effDef) * retailScale);
            int dmg = (int)Math.Min(999_999L, raw * (80 + _random.Next(40)) / 100L);
            // SCUS_972.03 0x00217564..0x002175F0: Lombardia #118 Critical Dive applies * 3 / 2 then * (2.0f + 0.25f * PS#22).
            if (IsLombardiaBattle && actionId == 118 && dmg > 0)
            {
                int critRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.CriticalHit));
                dmg = (int)Math.Min(999_999L, (long)((dmg * 3 / 2) * (2.0f + 0.25f * critRank)));
            }
            // SCUS_972.03 0x0021624C..0x002162D4: Sandcraft Critical multiplies damage by (2.0 + 0.25 * PS#22 Critical Hit).
            if (sandcraftCrit)
                dmg = RetailCriticalDamage(dmg, SkillRank(actor, Wild3PersonalSkill.CriticalHit), sosCriticalRank: 0);
            // SCUS_972.03 0x002163B0..0x00216400 (Sandcraft) & 0x00217C28..0x00217C74 (Lombardia): Enemy Shield (+0x26F1) scales Kind==0 post-DEF damage by 75/100.
            if (isKindZeroVehicle && enemy.DefenseBoosted) dmg = dmg * 75 / 100;
            enemy.LastAttackerMemberIndex = memberIndex;
            int dealt;
            if (IsSandcraftBattle && element != Wild3Element.None)
            {
                // SCUS_972.03 0x00216438..0x00216898: Sandcraft elemental shell affinity (Weak 3.0+0.25*PS#40, Resist /3,
                // Null/Active 0, Absorb -dmg, no Elemental Field Zone) runs BEFORE additive FP%/Position/Harpoon/Hyper bonuses.
                if (enemy.ScriptedInvulnerable || enemy.Airborne)
                {
                    dealt = 0;
                }
                else if (isKindZeroVehicle && IsEnemyPhysicallyImmune(enemy))
                {
                    LastAttackNullifiedByTrait = true;
                    ApplyRetailBossPerHitOnEnemy(ei, enemy, 0, isMagic: false, element);
                    dealt = 0;
                }
                else
                {
                    if (element == Wild3Element.Fire && enemy.MonsterId is >= 369 and <= 372 && _burningAfroEnemies.Add(ei))
                        _log.Add($"{enemy.Name} caught fire!");
                    Wild3Affinity aff = enemy.AffinityOf(element);
                    LastElementalAffinity = aff;
                    switch (aff)
                    {
                        case Wild3Affinity.Weak:
                        {
                            int weakRank = SkillRank(actor, Wild3PersonalSkill.Weakness);
                            if (weakRank > 0) RecordPersonalSkillActivation(memberIndex, 40);
                            dmg = RetailWeaknessDamage(dmg, weakRank);
                            break;
                        }
                        case Wild3Affinity.Resist:
                            dmg /= 3;
                            break;
                        case Wild3Affinity.Null:
                            dmg = 0;
                            break;
                        case Wild3Affinity.Active50:
                        case Wild3Affinity.Active100:
                        {
                            int turns = RollRetailActiveBoostTurns();
                            if (aff == Wild3Affinity.Active100) enemy.ActiveBoostTurns100 = turns;
                            else enemy.ActiveBoostTurns50 = turns;
                            _log.Add($"{enemy.Name}'s ability surged!");
                            dmg = 0;
                            break;
                        }
                        case Wild3Affinity.Absorb:
                            dmg = -dmg;
                            break;
                    }
                    int addDmg = dmg * Math.Max(0, actor.Fp) / 100;
                    if (SandcraftPositionState == 1) addDmg += dmg / 2;
                    else if (SandcraftPositionState >= 2) addDmg += dmg;
                    if (SandcraftHarpoonState >= 2) addDmg += dmg;
                    if (_hyper.ContainsKey(memberIndex)) addDmg += dmg;
                    dmg += addDmg;
                    if (aff == Wild3Affinity.Absorb)
                    {
                        if (!enemy.Status.HasFlag(Wild3Status.Disease))
                        {
                            int heal = Math.Max(0, -dmg);
                            if (FormationId == 125 && enemy.Hp + heal > enemy.MaxHp)
                            {
                                enemy.Hp = 0;
                                RecordBossGimmick(ei, $"{enemy.Name} overloaded from elemental absorption!");
                            }
                            else
                            {
                                enemy.Hp = Math.Min(enemy.MaxHp, enemy.Hp + heal);
                            }
                        }
                        ApplyRetailBossPerHitOnEnemy(ei, enemy, 0, isMagic: false, element);
                        dealt = 0;
                    }
                    else if (aff is Wild3Affinity.Null or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                    {
                        ApplyRetailBossPerHitOnEnemy(ei, enemy, 0, isMagic: false, element);
                        dealt = 0;
                    }
                    else
                    {
                        dealt = ApplyEnemyDamage(enemy, Math.Max(0, dmg), wakeSleep: true, isMagic: false, element: element, bypassFieldZonePenalty: true, bypassPhysicalImmune: !isKindZeroVehicle);
                    }
                }
            }
            else
            {
                // SCUS_972.03 0x00216734..0x00216898 (Sandcraft) & 0x00217DE8..0x00217EAC (Lombardia): additive +FP% and +100% Sandcraft / +200% Lombardia #115 buffs.
                int addDmg = dmg * Math.Max(0, actor.Fp) / 100;
                if (IsLombardiaBattle && (LombardiaOverdriveTurns > 0 || _hyper.ContainsKey(memberIndex))) addDmg += dmg * 2;
                else if (IsSandcraftBattle)
                {
                    if (SandcraftPositionState == 1) addDmg += dmg / 2;
                    else if (SandcraftPositionState >= 2) addDmg += dmg;
                    if (SandcraftHarpoonState >= 2) addDmg += dmg;
                    if (_hyper.ContainsKey(memberIndex)) addDmg += dmg;
                }
                dmg += addDmg;
                dealt = element != Wild3Element.None
                    ? ApplyElementalHit(dmg, element, enemy, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex, skipElementalZone: true, bypassFieldZonePenalty: true)
                    : ApplyEnemyDamage(enemy, dmg, wakeSleep: true, bypassFieldZonePenalty: true, bypassPhysicalImmune: !isKindZeroVehicle);
            }
            vehDealt[ei] = dealt;
            total += dealt;
            if (!enemy.Alive && element != Wild3Element.None)
            {
                ushort killBits = ElementBitsOf(element);
                if (killBits != 0) _elementalKillBits[ei] = killBits;
            }
        }
        TotalDamageDealt += total;
        // SCUS_972.03 0x0021689C..0x00216928 (Sandcraft: +6 FP on hit / +2 FP on 0 dmg, 0 FP on evade)
        // & 0x00217ECC..0x00217F44 (Lombardia #110/#118: +6 FP on non-evaded hit; #114: 0 FP).
        if (anyHitLanded)
        {
            if (IsSandcraftBattle)
                GainForcePoints(actor, total > 0 ? 6 : 2);
            else if (IsLombardiaBattle && actionId is 110 or 118)
                GainForcePoints(actor, 6);
        }
        ClearLastEnemyCounter();
        int vehicleCounterKind = actionId is 97 or 100 or 102 or 110 or 118 ? 0 : 2;
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            if (!_enemies[ei].Alive) continue;
            if (!allEnemies && ei != targetIdx) continue;
            if (TryTriggerEnemyCounter(ei, memberIndex, incomingCategory: vehicleCounterKind, element, incomingActionId: actionId, hitLanded: vehDealt[ei] > 0) > 0 || LastEnemyCounterActionId >= 0)
                break;
        }
        Turn++;
        EvaluateOutcome();
        return total;
    }

    public int PartyDraconicGunblaze(int memberIndex, int fpCost = 50)
    {
        if (!IsLombardiaBattle || !TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpCost) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        _invisible.Remove(memberIndex);
        int spentFp = Math.Clamp(fpCost, 1, 100);
        SyncVehicleFp(actor.Fp - fpCost);
        // SCUS_972.03 0x002173D8..0x00217494, 0x00217C28, 0x00217E54: Draconic Gunblaze (#117, Kind==2) computes
        // ((pilot.MAG * 100 - target.MGR) * 2) * spentFp / 100 * (80 + rand()%40) / 100, bypassing Enemy Protect (ActionKind!=0),
        // IsMagicImmune (Kind!=1), & ResistanceField (Kind!=1/3), and gains +200% under Lombardia #115 Overdrive.
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int total = 0;
        int[] gbDealt = new int[_enemies.Count];
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            Wild3Enemy enemy = _enemies[ei];
            if (!enemy.Alive) continue;
            int effMgr = EffectiveEnemyMagicDefense(enemy);
            long scaled = Math.Max(0L, ((long)effMag * 100L - effMgr) * 2L) * spentFp / 100L;
            int dmg = (int)Math.Min(999_999L, Math.Max(0L, scaled * (80 + _random.Next(40)) / 100L));
            if (LombardiaOverdriveTurns > 0 || _inspired.ContainsKey(memberIndex)) dmg += dmg * 2;
            enemy.LastAttackerMemberIndex = memberIndex;
            int dealtGb = ApplyEnemyDamage(enemy, dmg, wakeSleep: true, isMagic: true, bypassMagicImmune: true, bypassFieldZonePenalty: true);
            gbDealt[ei] = dealtGb;
            total += dealtGb;
        }
        TotalDamageDealt += total;
        _log.Add($"Lombardia unleashes Draconic Gunblaze across all foes for {total}");
        ClearLastEnemyCounter();
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            if (!_enemies[ei].Alive) continue;
            _enemies[ei].LastAttackerMemberIndex = memberIndex;
            // SCUS_972.03 0x0021C548 & 0x0021C220: #117 Draconic Gunblaze has Kind==2 and checks per-target damage > 0.
            if (TryTriggerEnemyCounter(ei, memberIndex, incomingCategory: 2, Wild3Element.None, incomingActionId: 117, hitLanded: gbDealt[ei] > 0) > 0 || LastEnemyCounterActionId >= 0)
                break;
        }
        Turn++;
        EvaluateOutcome();
        return total;
    }

    /// <summary>
    /// Retail Pickpocket (<c>SCUS_972.03</c> <c>0x208DF0</c>): rolls <c>rand() % 100</c> against the enemy's two
    /// <c>BTLMON.BIN</c> sub-block 7 steal slots (<c>+0x10/+0x14</c> and <c>+0x12/+0x16</c>), caps inventory at 99
    /// (<c>0x63</c>), and sets the stolen flag (<c>0x10</c>) on success.
    /// </summary>
    private int RollStealFromEnemy(Wild3Enemy target)
    {
        // SCUS_972.03 0x00208EAC..0x00208EE4 & 0x002090E8..0x00209160: already-stolen or zero-rate target writes -2 (Nothing to steal).
        if (target.Stolen || (target.StealRate <= 0 && target.StealRate2 <= 0))
        {
            LastStealResultCode = -2;
            return -1;
        }
        int roll = _random.Next(100);
        if (target.StealItemId >= 0 && target.StealRate > 0 && roll < target.StealRate)
        {
            int count = World.GetItemCount(target.StealItemId);
            if (count >= 99) { LastStealResultCode = -1; return -1; }
            target.Stolen = true;
            World.SetItemCount(target.StealItemId, count + 1);
            _stolenItems.Add(target.StealItemId); // SCUS_972.03 0x00208F88..0x00208FBC (0x5BECF0[0x5BEDEC++])
            LastStealResultCode = target.StealItemId;
            return target.StealItemId;
        }
        if (target.StealItem2Id >= 0 && target.StealRate2 > 0 && roll < target.StealRate + target.StealRate2)
        {
            int count = World.GetItemCount(target.StealItem2Id);
            if (count >= 99) { LastStealResultCode = -1; return -1; }
            target.Stolen = true;
            World.SetItemCount(target.StealItem2Id, count + 1);
            _stolenItems.Add(target.StealItem2Id); // SCUS_972.03 0x00209074..0x002090B0 (0x5BECF0[0x5BEDEC++])
            LastStealResultCode = target.StealItem2Id;
            return target.StealItem2Id;
        }
        LastStealResultCode = -1;
        return -1;
    }

    public int PartySteal(int memberIndex, int enemyIndex)
    {
        LastStealResultCode = -1;
        if (IsHorsebackBattle) return -1;
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target) || IsPartyIncapacitatedToAct(memberIndex, actor)) return -1;
        _invisible.Remove(memberIndex);
        // SCUS_972.03 0x00246BE4: F#102 Siegfried #50 Pickpocket seals his #449 Teardrop AI slot (cond=23) and sets c0=1.
        if (FormationId == 102 && enemyIndex == 0 && GetBattleCounter(0) == 0)
        {
            SetBattleCounter(0, 1);
            _siegfriedTeardropSealed = true;
            RecordBossGimmick(enemyIndex, $"{target.Name}'s Teardrop was sealed!");
        }
        // SCUS_972.03 0x00208DF0..0x00209170 & exhaustive 0x001FD920 audit: #50 Pickpocket grants 0 FP.
        Turn++;
        return RollStealFromEnemy(target);
    }

    /// <summary>Reloads party member <paramref name="memberIndex"/>'s ARM to full bullet capacity (<c>SCUS_972.03 0x00191930</c>: 0 base FP).</summary>
    public bool PartyReload(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return false;
        // SCUS_972.03 0x00222780..0x00222864 & 0x00188030..0x00188114: Gremlin (#122) ARM Jam (-6) and Horseback (0x8000, -7) disable empty-ARM cell 0.
        if (IsArmJammed || IsHorsebackBattle) return false;
        actor.Bullets = actor.MaxBullets;
        // SCUS_972.03 0x00151754 / 0x00191930: ARM Reload grants 0 base FP (only #51 Force Charge on Defend grants +25 FP).
        Turn++;
        return true;
    }

    /// <summary>Executes one enemy's physical attack against <paramref name="memberIndex"/>, with optional retail element (<c>SCUS_972.03 0x00213704..0x002138E4</c>).</summary>
    public int EnemyAttack(int enemyIndex, int memberIndex, int? actionPower = null, int aimBonusPercent = 0, Wild3Element element = Wild3Element.None, bool allowInvisibleRedirect = true, bool isPhysicalKind = true, bool allowPhysicalReflex = true, ushort elementBits = 0, bool allowCounterattack = true)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return 0;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        if (!IsPartyMemberOnField(memberIndex)) return 0;
        Wild3Enemy actor = Enemies[enemyIndex];
        LastAttackEvaded = false;
        LastAttackBlocked = false;
        LastAttackBlockedByArcana = false;
        LastAttackResurrected = false;
        LastSosSupportTriggered = false;
        LastDefenderCoverIndex = -1;
        LastCounterDamage = 0;
        LastCounterReloaded = false;
        LastReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        // SCUS_972.03 0x0014F110..0x0014F180 & 0x00219134..0x00219160: #36 SOS Invisible redirects single-target hits (NOT AoE) to a visible living ally when one exists
        if (allowInvisibleRedirect) memberIndex = RedirectInvisibleSingleTarget(memberIndex);
        bool manuallyCovered = memberIndex < _coveredBy.Length && _coveredBy[memberIndex] >= 0 && _coveredBy[memberIndex] < World.Party.Count && World.Party[_coveredBy[memberIndex]].Hp > 0;
        // SCUS_972.03 0x00158618 (Kind==0), 0x0014C9C0 ((0x58E340 & 1)==0: not corridor/Ambush/Surrounded),
        // 0x0014C9E4 (single-target), 0x0014CA0C (NameId==0), 0x0014CCB8..0x0014CCCC (cmd[+0x14]!=2: not counter/auto-action),
        // and 0x0014CFAC..0x0014CFB8 ((0x58E340 & 0x2000)==0: not System Chronos Time Stop).
        bool defenderEligible = allowPhysicalReflex
            && allowInvisibleRedirect
            && !_inEnemyCounter
            && !SystemChronosActive
            && !IsLinearCorridorBattle
            && Initiative is not (Wild3EncounterInitiative.Ambush or Wild3EncounterInitiative.Surrounded);
        if (manuallyCovered)
            memberIndex = _coveredBy[memberIndex];
        else if (defenderEligible && actor.Alive && World.Party[memberIndex].Hp > 0)
        {
            // SCUS_972.03 0x0014CFC0..0x0014D078: #25 Defender intercepts when rand() % 32 < (luckTier - 2) + rank * 3
            for (int di = 0; di < World.Party.Count; di++)
            {
                if (di == memberIndex || !IsPartyMemberOnField(di)) continue;
                Wild3PartyMember ally = World.Party[di];
                if (ally.Hp <= 0 || SkillRank(ally, Wild3PersonalSkill.Defender) <= 0 || IsPartyIncapacitatedForReflexSkill(di, ally)) continue;
                if (_random.Next(32) < RetailLuck32Threshold(SkillRank(ally, Wild3PersonalSkill.Defender), LuckTierOf(ally)))
                {
                    memberIndex = di;
                    LastDefenderCoverIndex = di;
                    // SCUS_972.03 0x0014D6FC..0x0014D738: if covering ally is not already Guarding (+0x2798 == 0), set +0x2798 = 3
                    // so the Defender takes Guard-reduced (mPhys - 4) damage through end-of-round without counting as manual Guard (1) or SOS Guard (2).
                    if (!_guarding.Contains(di))
                    {
                        _guarding.Add(di);
                        _defenderGuarding.Add(di);
                    }
                    RecordPersonalSkillActivation(di, 25);
                    _log.Add($"{ally.Name} jumped in with Defender!");
                    break;
                }
            }
        }
        Wild3PartyMember target = World.Party[memberIndex];
        if (!actor.Alive || target.Hp <= 0) return 0;
        Wild3MediumBonus targetMed = MediumBonus(target);
        int horseEva = IsHorsebackBattle ? World.HorseStaminaLevel * 4 : 0;
        // SCUS_972.03 0x00210024..0x0021006C: fully Bronzed (stage 5) targets take no damage (NO EFFECT!).
        if (IsPartyFullyBronzed(memberIndex)) { Turn++; return 0; }
        // SCUS_972.03 0x002041BC..0x00204214 & 0x0020865C: Sleep, Paralysis, Glass, Bronze==5, and System Chronos bypass all evasion;
        // Bronze stages 2..4 zero EVA (hitPct = 100) while still rolling the 97% Kind==0 hit cap (0x0020447C -> 0x00204658).
        if (!SystemChronosActive && (target.Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) == Wild3Status.None)
        {
            int totalEva = GetPartyBronzeStage(memberIndex) >= 2 ? 0 : (target.Eva + targetMed.Eva + horseEva);
            // SCUS_972.03 0x00207CF4..0x00207D54: Turbulence (9972) multiplies EVA by 200 / 100 (2.0x);
            // 0x0020791C..0x00207974: Lombardia #112 (0x5BE70A) multiplies EVA by 5 / 4 (1.25x).
            if (IsLombardiaBattle && LombardiaSpeedTurns > 0) totalEva = totalEva * 5 / 4;
            else if (_turbulence.ContainsKey(memberIndex)) totalEva *= 2;
            if (_partyEvaHalved.ContainsKey(memberIndex)) totalEva /= 2;
            bool evaded;
            if (IsSandcraftBattle || IsLombardiaBattle)
            {
                // SCUS_972.03 0x00214DF8..0x00214EC0: Sandcraft/Lombardia hit test rand() % 1000 < 900 + AIM - EVA (no BTLMON +0x38 aimBonusPercent).
                evaded = isPhysicalKind && _random.Next(1000) >= 900 + EffectiveEnemyAim(actor) - totalEva;
            }
            else if (totalEva >= 999)
            {
                // SCUS_972.03 0x0020440C..0x0020442C: EVA >= 999 auto-evades even Kind != 0 physical specials (checked before 0x002044C0).
                evaded = true;
            }
            else if (!isPhysicalKind)
            {
                // SCUS_972.03 0x002044C0..0x002044CC: Kind != 0 (e.g. Kind==2 monster physical specials) bypasses AIM/EVA and 97% roll.
                evaded = false;
            }
            else
            {
                int effActorAim = EffectiveEnemyAim(actor);
                // SCUS_972.03 0x00204358..0x00204408: BTLMON ActionSlot +0x38 multiplies monster AIM by (100 + AimBonusPercent) / 100.
                if (aimBonusPercent != 0) effActorAim += effActorAim * aimBonusPercent / 100;
                // SCUS_972.03 0x00204468..0x00204698: foot/horseback Kind==0 enemy hit test:
                // (rand() % 100 < (AIM * 100) / EVA) && (rand() % 100 < 97)
                int hitPct = RetailHitPercent(effActorAim, totalEva);
                evaded = hitPct <= 0 || (hitPct < 100 && _random.Next(100) >= hitPct) || _random.Next(100) >= 97;
            }
            if (evaded)
            {
                LastAttackEvaded = true;
                // SCUS_972.03 0x00214A18..0x00214AA8: evading a Kind==0 attack grants +12 FP via AddFP (Kind != 0 skips).
                if (isPhysicalKind) GainForcePoints(target, 12);
                _log.Add($"{target.Name} evaded {actor.Name}'s attack!");
                Turn++;
                EvaluateOutcome();
                return 0;
            }
        }
        // SCUS_972.03 0x00204710..0x00204AC4: #24 ATT Blocker requires Kind==0 && NameId==0 (allowPhysicalReflex), !SystemChronosActive, and not incapacitated/vehicle.
        if (allowPhysicalReflex && !SystemChronosActive && !IsPartyIncapacitatedForReflexSkill(memberIndex, target) && SkillRank(target, Wild3PersonalSkill.AttBlocker) > 0 && _random.Next(32) < RetailLuck32Threshold(SkillRank(target, Wild3PersonalSkill.AttBlocker), LuckTierOf(target)))
        {
            LastAttackBlocked = true;
            RecordPersonalSkillActivation(memberIndex, 24);
            // SCUS_972.03 0x00214A44..0x00214A64: blocking/nullifying an attack grants +1 FP via AddFP
            GainForcePoints(target, 1);
            _log.Add($"{target.Name} blocked {actor.Name}'s attack with ATT Blocker!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        // SCUS_972.03 0x002100C8..0x002101A8: non-evaded, non-blocked physical hit instantly shatters Glass -> KO.
        if (target.Status.HasFlag(Wild3Status.Glass))
        {
            int shatterDmg = ApplyPartyGlassShatterKo(memberIndex, target);
            Turn++;
            EvaluateOutcome();
            return shatterDmg;
        }
        int effDef = EffectivePartyDefense(memberIndex, target);
        // SCUS_972.03 0x00207B44..0x00207B94: Horseback battle multiplies DEF by 1.25f
        if (IsHorsebackBattle) effDef = RetailHorsebackStat(effDef);
        if (_partyFragile.ContainsKey(memberIndex)) effDef /= 2;
        int atk = EffectiveEnemyAttack(actor);
        bool wasCharged = actor.Charged;
        // SCUS_972.03 0x00213B88 & 0x0020572C: retail timed ATT+ (+0x26F0, ChargedTurns > 0) lasts 3..6 rounds; only legacy synthetic telegraphs (ChargedTurns == 0) consume on hit.
        if (wasCharged && actor.ChargedTurns <= 0) actor.Charged = false;
        // the executable's attack (0x21242C, 0x21256C, 0x21259C): (ATT x power x m / 16 - DEF) at 80 to 119 percent,
        // where m starts at 16, drops to 12 under Shield (0x26F1, skipped in Sandcraft/Lombardia at 0x2163A8/0x217C20), and drops by 4 under Guard (0x2798, lasts full round until 0x2054C0)
        bool isVehicle = IsSandcraftBattle || IsLombardiaBattle;
        bool fullGuard = _fullGuarding.Contains(memberIndex);
        bool guarding = !fullGuard && _guarding.Contains(memberIndex);
        if (!isVehicle) RecordSosGuardHitActivation(memberIndex, target, guarding);
        int mPhys = (!isVehicle && _shielded.ContainsKey(memberIndex) ? 12 : 16) - (!isVehicle && (guarding || fullGuard) ? 4 : 0);
        int atkPower = actionPower is > 0 ? actionPower.Value : AttackPower;
        // SCUS_972.03 0x00215FF4..0x002160A0 (Sandcraft: (ATT*power - DEF) * 50) vs 0x0021242C / 0x00217908 (Foot / Lombardia).
        long physCore = Math.Max(0L, (long)atk * atkPower * mPhys / 16 - effDef);
        if (IsSandcraftBattle) physCore *= 50L;
        int damage = (int)Math.Min(999_999L, physCore * (80 + _random.Next(40)) / 100L);
        // SCUS_972.03 0x0021327C..0x002132B8 / 0x002162D8..0x00216324 / 0x00217B14..0x00217B6C: incoming damage reduced by 100 / (100 + FP) (Slot 5 VehicleFp in Sandcraft/Lombardia)
        damage = RetailFpDamageReduction(damage, target.Fp);
        // SCUS_972.03 0x00216328..0x00216394 (Sandcraft Guard) & 0x00217B6C..0x00217C04 (Lombardia Guard -> #113 Barrier) run BEFORE Elemental Ward (0x2166C0/0x217CE8).
        if (isVehicle)
            damage = ApplyVehicleGuardAndBarrier(memberIndex, damage);
        // SCUS_972.03 0x00213704..0x002138E4 & 0x002029B0..0x00202FD8: Elemental Field Zones (2.0x/0.25x) and Elemental Ward (#13..#20 + #21)
        // average across all active ElementBits; 100% immunity sets 0x28E4 = 1 (Blocked), awarding +1 FP (0x214A5C) and skipping Counterattack.
        ushort effElemBits = (ushort)(elementBits & 0xFF);
        if (effElemBits == 0 && element != Wild3Element.None) effElemBits = ElementBitsOf(element);
        if (effElemBits != 0)
        {
            if (!isVehicle && IsPartyWeakenedToBits(memberIndex, element, effElemBits)) damage *= 3;
            if (!isVehicle) damage = ApplyElementalZoneMultiplier(damage, element != Wild3Element.None ? element : PrimaryElementOf(effElemBits));
            int beforeWard = damage;
            damage = ApplyPartyElementalWard(memberIndex, target, damage, element, effElemBits, out bool wardBlocked);
            if (wardBlocked)
            {
                LastAttackBlocked = true;
                if (beforeWard > 0) RecordElementalNullCounter(memberIndex);
                // SCUS_972.03 0x00214A18..0x00214A60: blocked +1 FP applies to Kind==0 attacks only.
                if (isPhysicalKind && !isVehicle) GainForcePoints(target, 1);
                Turn++;
                EvaluateOutcome();
                return 0;
            }
        }
        // SCUS_972.03 0x00217D64..0x00217EAC: Lombardia 10x hull scale & Overheat (3x) run AFTER Guard/Barrier & Elemental Ward.
        if (IsLombardiaBattle && damage > 0)
            damage = ApplyLombardiaOverheatDamage(RetailLombardiaIncomingScale(damage, _random.Next(100)));
        // SCUS_972.03 0x00213B78..0x00213C30 (Foot) & 0x00216834..0x00216898 (Sandcraft: Kind==0 Active50/100 only; no Hyper 0x26F0 or Mighty Might 0x26F2):
        if (!IsLombardiaBattle)
        {
            if (isPhysicalKind)
                damage = ApplyEnemyPhysicalAdditiveBonuses(actor, damage, includeHyper: !IsSandcraftBattle && wasCharged);
            else if (!isVehicle && actor.MagicBoosted)
                damage += damage;
        }
        if (!isVehicle && target.BackRow) damage = Math.Max(0, damage * 3 / 4);
        if (!isVehicle && fullGuard) damage = damage / 2;
        // SCUS_972.03 0x0015C878..0x0015C964: Zone 8 Defense Field (/5) runs only on foot/horseback Kind==0 physical attacks (Sandcraft/Lombardia return before 0x15C8E4).
        if (!isVehicle && damage > 0 && isPhysicalKind && ActiveFieldZone == Wild3BattleFieldZone.DefenseField) damage /= 5;
        damage = ApplyBossEnemyDamageModifiers(enemyIndex, target, damage);
        if (!isVehicle) damage = AbsorbWithBarrier(memberIndex, damage);
        if (isVehicle)
        {
            ApplyVehicleBattleHitDamage(memberIndex, target, damage);
        }
        else
        {
            bool wasInSos = IsInBattleSos(target);
            target.Hp = Math.Max(0, target.Hp - damage);
            TotalDamageTaken += damage;
            if (target.Hp <= 0)
            {
                ApplyPartyKoCleanup(memberIndex, target);
            }
            else
            {
                target.Status &= ~Wild3Status.Sleep;
                _partyStatusTurns.Remove((memberIndex, Wild3Status.Sleep));
                GainForcePoints(target, DamageTakenFpGain(damage, EffectiveBattleMaxHp(target)));
                CheckSosEntryTriggers(memberIndex, target, wasInSos);
                int targetLuckTier = LuckTierOf(target);
                // SCUS_972.03 0x0021431C..0x00214474: #23 Counter is blocked by Paralysis/Glass/Sleep/Confusion/Bronze==5 and Sandcraft/Lombardia battles.
                bool counterIncapacitated = IsPartyIncapacitatedForReflexSkill(memberIndex, target);
                bool counterAllowed = Actions.Count == 0 || _random.Next(32) < RetailCounterattackThreshold(SkillRank(target, Wild3PersonalSkill.Counter), targetLuckTier);
                // SCUS_972.03 0x00214178..0x0021419C & 0x00214540..0x00214594: #23 Counterattack requires Kind==0 && NameId==0 (allowPhysicalReflex)
                // and queues a standard ARM Shoot (actionId=0, category=0x0A, targetCount=1); rank scales proc chance only, not damage.
                // SCUS_972.03 0x00214514..0x00214594: living Gremlin (#122, 0x198AE0) blocks #23 Counterattack before queueing/logging,
                // priority counter slot 0x5860B6 accepts at most one Counterattack per enemy action (allowCounterattack),
                // and 0x0021415C does NOT gate on Bullets > 0 — on foot, 0-bullet Counterattack converts Shoot (slot 0) to Reload (slot 1, 0x00157374..0x00157458).
                bool canCounterAct = target.Bullets > 0 || !IsHorsebackBattle;
                if (allowPhysicalReflex && allowCounterattack && !SystemChronosActive && !IsArmJammed && SkillRank(target, Wild3PersonalSkill.Counter) > 0 && counterAllowed && canCounterAct && actor.Alive && !counterIncapacitated)
                {
                    RecordPersonalSkillActivation(memberIndex, 23);
                    if (_partyExploderArmed.Contains(memberIndex))
                    {
                        DetonateExploderOnParty(memberIndex);
                        _log.Add($"{target.Name}'s fighting fury explodes! ({LastExploderBlastDamage} damage to allies)");
                    }
                    else if (target.Bullets <= 0)
                    {
                        target.Bullets = target.MaxBullets;
                        LastCounterReloaded = true;
                        _log.Add($"{target.Name} counter-reloaded {target.ArmName}!");
                    }
                    else
                    {
                        int counterDmg = PartyAttackCore(memberIndex, enemyIndex, ignoreConfusionSkip: true, isCounterattack: true);
                        LastCounterDamage = counterDmg;
                        if (counterDmg > 0)
                            _log.Add($"{target.Name} counter-fires at {actor.Name} for {counterDmg}!");
                    }
                }
            }
        }
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>Executes one enemy's magic attack using its retail <c>MAG</c> stat against <paramref name="memberIndex"/>.</summary>
    public int EnemyMagicAttack(int enemyIndex, int memberIndex, int? actionPower = null, Wild3Element element = Wild3Element.None, bool reflectable = true, bool isArcanaKind = true, bool? useThreeQuarterScale = null, bool allowInvisibleRedirect = true, ushort elementBits = 0)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return 0;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        if (!IsPartyMemberOnField(memberIndex)) return 0;
        Wild3Enemy actor = Enemies[enemyIndex];
        if (!actor.Alive || World.Party[memberIndex].Hp <= 0) return 0;
        // SCUS_972.03 0x0014F110..0x0014F180: #36 SOS Invisible redirects single-target enemy magic (NOT AoE) to a visible living ally when one exists.
        if (allowInvisibleRedirect) memberIndex = RedirectInvisibleSingleTarget(memberIndex);
        Wild3PartyMember target = World.Party[memberIndex];
        LastAttackEvaded = false;
        LastAttackBlocked = false;
        LastAttackBlockedByArcana = false;
        LastAttackResurrected = false;
        LastSosSupportTriggered = false;
        LastCounterDamage = 0;
        LastReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        // SCUS_972.03 0x0014D8AC..0x0014DC20: Reflect (+0x26F8) re-targets Kind==1 Arcana (without +0x0A&0x04) back at the caster BEFORE Arcana Blocker (0x203C98),
        // persists for its full 3..6 turn duration (NOT consumed on single bounce), and resolves through full magic/elemental rules.
        if (reflectable && _reflecting.ContainsKey(memberIndex))
        {
            int refPow = actor.Magic > 0 ? EffectiveEnemyMagic(actor) : EffectiveEnemyAttack(actor);
            int refSpellPow = actionPower is > 0 ? actionPower.Value : ArcanaPower;
            int refBase = Math.Max(1, (refPow * refSpellPow * EnemyProtectMult(actor) / 16 - EffectiveEnemyMagicDefense(actor)) * 3 / 4) * (80 + _random.Next(40)) / 100;
            if (actor.MagicBoosted) refBase += refBase;
            int bounced = element != Wild3Element.None
                ? ApplyElementalHit(refBase, element, actor, weaknessRank: 0, wakeSleep: false, isMagic: true)
                : ApplyEnemyDamage(actor, refBase, wakeSleep: false, isMagic: true);
            LastReflectedDamage = bounced;
            TotalDamageDealt += bounced;
            _log.Add($"{target.Name} reflected magic back at {actor.Name} for {bounced}!");
            Turn++; EvaluateOutcome(); return 0;
        }
        // SCUS_972.03 0x00203C74..0x00203D5C: #44 Arcana Blocker checks Kind == 1 (Arcana) ONLY (Kind == 2 monster magic skills bypass it) at FP >= 125 - 25 * rank.
        if (isArcanaKind && RetailArcanaBlockerTriggers(target.Fp, SkillRank(target, Wild3PersonalSkill.ArcanaBlocker)))
        {
            // SCUS_972.03 0x00214A20 & 0x00203C98: #44 Arcana Blocker grants 0 FP (+1 FP on block/null is Kind==0 physical only).
            LastAttackBlocked = true;
            LastAttackBlockedByArcana = true;
            RecordPersonalSkillActivation(memberIndex, 44);
            _log.Add($"{target.Name} blocked {actor.Name}'s magic with Arcana Blocker!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        // SCUS_972.03 0x00210024..0x002100C0: fully Bronzed (stage 5) and Glass targets nullify magic/non-physical attacks BEFORE damage/ward calc (NO EFFECT!).
        if (IsPartyFullyBronzed(memberIndex) || target.Status.HasFlag(Wild3Status.Glass)) { Turn++; return 0; }
        // SCUS_972.03 0x00212A54 / 0x00212B48: magic damage uses caster MAG (0x26DC); fall back to ATT only for synthetic enemies with Magic == 0.
        int rawMag = EffectiveEnemyMagic(actor);
        int rawAtk = EffectiveEnemyAttack(actor);
        int power = actor.Magic > 0 ? rawMag : rawAtk;
        int effMgr = EffectivePartyMagicDefense(memberIndex, target);
        if (_partyFeebleMind.ContainsKey(memberIndex)) effMgr /= 2;
        // the executable's spell (0x212458, 0x212A48, 0x212B48): (MAG x power x m / 16 - MGR) x 3/4 at 80 to 119 percent,
        // where m starts at 16, drops to 12 under Protect (0x26F3), and drops by 4 again under Guard (0x2798, lasts full round until 0x2054C0)
        bool isVehicle = IsSandcraftBattle || IsLombardiaBattle;
        bool fullGuard = _fullGuarding.Contains(memberIndex);
        bool guarding = !fullGuard && _guarding.Contains(memberIndex);
        if (!isVehicle) RecordSosGuardHitActivation(memberIndex, target, guarding);
        int mMag = (!isVehicle && _protected.ContainsKey(memberIndex) ? 12 : 16) - (!isVehicle && (guarding || fullGuard) ? 4 : 0);
        int magPower = actionPower is > 0 ? actionPower.Value : ArcanaPower;
        // SCUS_972.03 0x00212A54..0x00212BD4 / 0x002160A8..0x00216224 (Sandcraft * 50) / 0x002179A8..0x00217AF0 (Lombardia):
        // Kind==1 Arcana & 0x209E58 SF=9 apply * 3 / 4; Kind==2 monster magic skips * 3 / 4.
        long magCore = Math.Max(0L, (long)power * magPower * mMag / 16 - effMgr);
        if (IsSandcraftBattle) magCore *= 50L;
        if (useThreeQuarterScale ?? isArcanaKind) magCore = magCore * 3 / 4;
        int damage = (int)Math.Min(999_999L, magCore * (80 + _random.Next(40)) / 100L);
        // SCUS_972.03 0x0021327C..0x002132B8 / 0x002162D8..0x00216324 / 0x00217B14..0x00217B6C: incoming damage reduced by 100 / (100 + FP) (Slot 5 VehicleFp in Sandcraft/Lombardia)
        damage = RetailFpDamageReduction(damage, target.Fp);
        // SCUS_972.03 0x00216328..0x00216394 (Sandcraft Guard) & 0x00217B6C..0x00217C04 (Lombardia Guard -> #113 Barrier) run BEFORE Elemental Ward (0x2166C0/0x217CE8).
        if (isVehicle)
            damage = ApplyVehicleGuardAndBarrier(memberIndex, damage);
        // SCUS_972.03 0x00213518..0x002138E4 & 0x002029B0..0x00202FD8: Weak (*3) runs FIRST, Elemental Field Zone (2.0x / 0.25x) SECOND,
        // Multi-elemental Elemental Ward THIRD; 100% immunity sets 0x28E4 = 1 (Blocked), skipping damage-taken FP (0x214B4C) & Barrier.
        ushort effElemBits = (ushort)(elementBits & 0xFF);
        if (effElemBits == 0 && element != Wild3Element.None) effElemBits = ElementBitsOf(element);
        if (effElemBits != 0)
        {
            if (!isVehicle && IsPartyWeakenedToBits(memberIndex, element, effElemBits)) damage *= 3;
            if (!isVehicle) damage = ApplyElementalZoneMultiplier(damage, element != Wild3Element.None ? element : PrimaryElementOf(effElemBits));
            int beforeWard = damage;
            damage = ApplyPartyElementalWard(memberIndex, target, damage, element, effElemBits, out bool wardBlocked);
            if (wardBlocked)
            {
                LastAttackBlocked = true;
                if (beforeWard > 0) RecordElementalNullCounter(memberIndex);
                Turn++;
                EvaluateOutcome();
                return 0;
            }
        }
        // SCUS_972.03 0x00217D64..0x00217EAC: Lombardia 10x hull scale & Overheat (3x) run AFTER Guard/Barrier & Elemental Ward.
        if (IsLombardiaBattle && damage > 0)
            damage = ApplyLombardiaOverheatDamage(RetailLombardiaIncomingScale(damage, _random.Next(100)));
        // SCUS_972.03 0x00213B9C..0x00213BD4: Mighty Might (0x26F2) adds +100% post-MGR on foot magic; 0x26F0/0x26FC/0x26FD are physical-only.
        if (!isVehicle && actor.MagicBoosted) damage += damage;
        if (SkillRank(target, Wild3PersonalSkill.Resister) > 0) damage = Math.Max(0, damage * Math.Max(20, 100 - SkillRank(target, Wild3PersonalSkill.Resister) * 15) / 100);
        if (!isVehicle && fullGuard) damage = damage / 2;
        // SCUS_972.03 0x0015C878..0x0015C9B0: Resistance Field (/5) runs only on foot/horseback Kind==1/3 magic (Sandcraft/Lombardia return before 0x15C8E4).
        if (!isVehicle && damage > 0 && ActiveFieldZone == Wild3BattleFieldZone.ResistanceField && isArcanaKind) damage /= 5;
        damage = ApplyBossEnemyDamageModifiers(enemyIndex, target, damage);
        if (!isVehicle) damage = AbsorbWithBarrier(memberIndex, damage);
        if (isVehicle)
        {
            ApplyVehicleBattleHitDamage(memberIndex, target, damage);
        }
        else
        {
            bool wasInSos = IsInBattleSos(target);
            target.Hp = Math.Max(0, target.Hp - damage);
            TotalDamageTaken += damage;
            if (target.Hp <= 0)
                ApplyPartyKoCleanup(memberIndex, target);
            else
            {
                GainForcePoints(target, DamageTakenFpGain(damage, EffectiveBattleMaxHp(target)));
                CheckSosEntryTriggers(memberIndex, target, wasInSos);
            }
        }
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>Maps retail <c>ElementBits</c> (<c>0x00468950 +0x00</c>) to the primary <see cref="Wild3Element"/>.</summary>
    public static Wild3Element PrimaryElementOf(ushort elementBits)
    {
        if ((elementBits & 0x01) != 0) return Wild3Element.Fire;
        if ((elementBits & 0x02) != 0) return Wild3Element.Ice;
        if ((elementBits & 0x04) != 0) return Wild3Element.Earth;
        if ((elementBits & 0x08) != 0) return Wild3Element.Wind;
        if ((elementBits & 0x10) != 0) return Wild3Element.Water;
        if ((elementBits & 0x20) != 0) return Wild3Element.Thunder;
        if ((elementBits & 0x40) != 0) return Wild3Element.Light;
        if ((elementBits & 0x80) != 0) return Wild3Element.Dark;
        return Wild3Element.None;
    }

    /// <summary>
    /// Executes a decoded 60-byte retail <see cref="Wild3ActionRecord"/> (<c>SCUS_972.03 0x00468950</c>) for
    /// <paramref name="enemyIndex"/>, honoring magic sub-kind (<c>+0x0A</c>), 8-element affinity (<c>+0x00</c>),
    /// single vs all-party scope (<c>+0x1E</c>), status infliction (<c>+0x14/+0x16</c>), drain (<c>Flags0 &amp; 0x80</c>),
    /// enemy self-buffs/healing, and party debuffs.
    /// </summary>
    private int ExecuteRetailEnemyAction(int enemyIndex, int memberIndex, Wild3ActionRecord rec, int allyEnemyTargetOverride = -1, Wild3MonsterAiRule? actionRule = null)
    {
        Wild3Enemy actor = Enemies[enemyIndex];
        Wild3MonsterAiRule? resolvedRule = actionRule ?? ResolveEnemyActionRule(actor, _lastEnemySlotIndex, LastEnemyActionId);
        if (resolvedRule is { } ar)
        {
            LastEnemyActionAnimId = ar.AnimId > 0 ? ar.AnimId : -1;
            LastEnemyActionApproachMode = ar.ApproachMode;
            LastEnemyActionHitCount = Math.Max(1, (int)ar.HitCount);
        }
        Wild3Element elem = PrimaryElementOf(rec.ElementBits);
        Wild3Status inflictMask = rec.InflictStatusMask;

        // Non-damaging telegraph / idle / mode-shift actions (Flags0 & 0x40, 32 retail actions).
        if (rec.IsMessageOnly && !rec.IsHeal && rec.BuffBits == 0 && rec.DebuffBits == 0 && inflictMask == Wild3Status.None && !rec.IsBattleFieldZone && !rec.EscapesBattle && !rec.CancelsTargetTurn && !rec.IsSelfDestruct && !rec.IsGroupSelfDestruct && !rec.StealsItem && !rec.StealsGella)
        {
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            LastEnemyMessageOnly = true;
            if (rec.ShiftsWeaknessOrMode || LastEnemyActionId == 781)
                ApplyRetailEnemyModeShift(enemyIndex, actor, memberIndex);
            if (!string.IsNullOrEmpty(LastEnemyActionName))
                _log.Add($"{actor.Name}: {LastEnemyActionName}");
            TryActionTriggeredFormShift(enemyIndex, LastEnemyActionId, rec.Kind);
            Turn++;
            EvaluateOutcome();
            return 0;
        }

        // Self / enemy-party buffs, heals, weakness shifts, combine, and escapes (TargetScope 0, 2, 4, 6, 7) plus #402 Wide Barrier.
        if (rec.TargetsSelfOrAllies || LastEnemyActionId == 402)
        {
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;

            // SF = 30 (SCUS_972.03 0x0020F180..0x0020F398, #503 Combine Together): merge all other living allies into the acting enemy
            // and store the combined count in BattleCounter[0] (0x0020F398: sw v1, -5408(at)) for F#93 Zaverga Zein 4x/9x/16x scaling.
            if (rec.SpecialFormula == 30)
            {
                int count = 0;
                foreach (Wild3Enemy ally in Enemies)
                {
                    if (!ally.Alive) continue;
                    if (!ReferenceEquals(ally, actor))
                    {
                        ally.Hp = 0;
                        ally.AbsorbedByCombine = true;
                    }
                    count++;
                }
                _vitalizerCount = count;
                LastCombinedEnemyCount = count;
                SetBattleCounter(0, count);
            }

            var allyTargets = new List<Wild3Enemy>(Enemies.Count);
            if (allyEnemyTargetOverride >= 0 && allyEnemyTargetOverride < Enemies.Count && Enemies[allyEnemyTargetOverride].Alive)
            {
                allyTargets.Add(Enemies[allyEnemyTargetOverride]);
            }
            else if (rec.SpecialFormula == 14)
            {
                // SF = 14 (SCUS_972.03 0x00211120, #549..#552 Formation): full-HP heal + revive matching F#128 orb (or all KO'd allies in generic fights).
                int orbIdx = FormationId == NegaFilgaiaFinalFormationId ? LastEnemyActionId switch
                {
                    552 => 1, // Vanda
                    551 => 2, // Krukmer
                    550 => 3, // Matricaria
                    549 => 4, // Oricoflagamus
                    _ => -1,
                } : -1;
                if (orbIdx >= 0 && orbIdx < Enemies.Count && !Enemies[orbIdx].AbsorbedByCombine && !_fledEnemies.Contains(orbIdx))
                {
                    allyTargets.Add(Enemies[orbIdx]);
                }
                else
                {
                    for (int ai = 0; ai < Enemies.Count; ai++)
                        if (!Enemies[ai].AbsorbedByCombine && !_fledEnemies.Contains(ai)) allyTargets.Add(Enemies[ai]);
                }
                if (allyTargets.Count == 0) allyTargets.Add(actor);
            }
            else if (rec.SpecialFormula == 29 && actor.MonsterId == 294 && Enemies.Count >= 2 && !Enemies[1].AbsorbedByCombine && !_fledEnemies.Contains(1))
            {
                // SCUS_972.03 0x0021BE3C..0x0021BE6C: M#294 Sadas Jr. slot 1 (#442 Life is beautiful., SF=29) explicitly targets slot 5 (Enemies[1] Sadas) to revive & full-heal him.
                allyTargets.Add(Enemies[1]);
            }
            else if (actor.MonsterId == NegaFilgaiaCloneMonsterId && (_lastEnemySlotIndex == 9 || LastEnemyActionId == 521))
            {
                // SCUS_972.03 0x0021BE6C..0x0021C01C: M#381 Nega Filgaia clones slot 9 (#521) explicitly targets all KO'd clones in slots 4..7 (Enemies[0..3]).
                int maxClone = Math.Min(4, Enemies.Count);
                for (int ai = 0; ai < maxClone; ai++)
                    if (!Enemies[ai].Alive && !Enemies[ai].AbsorbedByCombine && !_fledEnemies.Contains(ai)) allyTargets.Add(Enemies[ai]);
                if (allyTargets.Count == 0) allyTargets.Add(actor);
            }
            else if (actor.MonsterId is 385 or 386 && (_lastEnemySlotIndex == 2 || LastEnemyActionId == 521))
            {
                // SCUS_972.03 0x0021C020..0x0021C06C: M#385/M#386 slot 2 (#521) explicitly targets slots 4 & 6 (Enemies[0] & Enemies[2]), never self (Enemies[1]).
                if (Enemies.Count > 0 && !Enemies[0].AbsorbedByCombine && !_fledEnemies.Contains(0)) allyTargets.Add(Enemies[0]);
                if (Enemies.Count > 2 && !Enemies[2].AbsorbedByCombine && !_fledEnemies.Contains(2)) allyTargets.Add(Enemies[2]);
                if (allyTargets.Count == 0) allyTargets.Add(actor);
            }
            else if (rec.SpecialFormula == 29 && (FormationId is NegaFilgaiaMessengersFormationId or NegaFilgaiaFinalFormationId))
            {
                // SF = 29 (SCUS_972.03 0x00211D60, #510/#521 Blessing of the Planet's Life Force): revives & full-heals all orbs/Messengers.
                for (int ai = 0; ai < Enemies.Count; ai++)
                    if (!Enemies[ai].AbsorbedByCombine && !_fledEnemies.Contains(ai)) allyTargets.Add(Enemies[ai]);
                if (allyTargets.Count == 0) allyTargets.Add(actor);
            }
            else if (rec.TargetsAll || LastEnemyActionId == 402)
            {
                foreach (Wild3Enemy ally in Enemies)
                    if (ally.Alive) allyTargets.Add(ally);
            }
            else if (rec.TargetScope == 2)
            {
                // Retail single-ally scope (e.g. #757 Shield, #758 Protect, #762 Heal, #768 Turbulence, #769 Quick, #775 Reflect, #777 Hyper)
                Wild3Enemy best = actor;
                if (rec.IsHeal || rec.SpecialFormula is 10 or 17 or 28 or 29)
                {
                    foreach (Wild3Enemy ally in Enemies)
                        if (ally.Alive && ally.Hp * 100 / Math.Max(1, ally.MaxHp) < best.Hp * 100 / Math.Max(1, best.MaxHp))
                            best = ally;
                }
                allyTargets.Add(best);
            }
            else
            {
                allyTargets.Add(actor);
            }

            if (allyTargets.Count == 1)
            {
                for (int ei = 0; ei < Enemies.Count; ei++)
                    if (ReferenceEquals(Enemies[ei], allyTargets[0])) { LastEnemyAllyTargetIndex = ei; break; }
            }

            // Healing (Flags0 & 0x02, ActionSubKind == 5, or SCUS_972.03 0x004DB580 SpecialFormula 10/14/17/28/29).
            if (rec.IsHeal || rec.SpecialFormula is 10 or 14 or 17 or 28 or 29)
            {
                int totalHealed = 0;
                foreach (Wild3Enemy ally in allyTargets)
                {
                    if (ally.Status.HasFlag(Wild3Status.Disease) && rec.SpecialFormula != 14) continue;
                    int healAmt = rec.SpecialFormula switch
                    {
                        // SF = 14 (0x211120): full Max HP heal + revive KO'd targets
                        14 => ally.MaxHp,
                        // SF = 17 (0x211430): full Max HP heal (or Tatzelwurm Formation 34 tracked damage counter)
                        17 => FormationId == TatzelwurmFormationId
                            ? Math.Max(1, _tatzelwurmDamageTaken)
                            : Math.Max(0, ally.MaxHp - ally.Hp),
                        // SF = 28 (0x211AF4, #454 Vitalizer): diminishing % of Max HP (50/25/12/6/3/1/0%)
                        28 => _vitalizerCount switch
                        {
                            0 => ally.MaxHp * 50 / 100,
                            1 => ally.MaxHp * 25 / 100,
                            2 => ally.MaxHp * 12 / 100,
                            3 => ally.MaxHp * 6 / 100,
                            4 => ally.MaxHp * 3 / 100,
                            5 => ally.MaxHp / 100,
                            _ => 0,
                        },
                        // SF = 29 (0x211D60, #442/#510/#521): full Max HP heal for all living allies
                        29 => ally.MaxHp,
                        // SF = 10 (SCUS_972.03 0x00210CBC, #250/#352): fixed 300 HP berry heal
                        10 => 300,
                        _ => Math.Max(1, actor.Magic * Math.Max(2, (int)rec.Power)),
                    };
                    bool wasDead = !ally.Alive;
                    if (rec.SpecialFormula is 14 or 29 && wasDead)
                        ally.Status &= ~Wild3Status.Fallen;
                    int before = ally.Hp;
                    ally.Hp = Math.Min(ally.MaxHp, ally.Hp + healAmt);
                    if (wasDead && ally.Alive)
                    {
                        for (int ri = 0; ri < Enemies.Count; ri++)
                            if (ReferenceEquals(Enemies[ri], ally)) { _processedDeadEnemies.Remove(ri); break; }
                    }
                    totalHealed += ally.Hp - before;
                }
                if (rec.SpecialFormula == 17 && FormationId == TatzelwurmFormationId)
                {
                    _vitalizerCount = 1;
                    _tatzelwurmDamageTaken = 0;
                }
                else if (rec.SpecialFormula == 28)
                {
                    _vitalizerCount++;
                }
                LastEnemyHealedHp = totalHealed;
            }

            // Enemy buffs (BuffBits +0x10: 0x0001 ATT, 0x0002 DEF, 0x0004 MAG, 0x0008 MGR, 0x0010 EVA, 0x0020 RFX, 0x0080 Reflect, 0x4000 AIM).
            // SCUS_972.03 0x002152E0 (Sandcraft) & 0x00216BB0 (Lombardia): vehicle-battle enemy stat buffs use a fixed 3-turn duration.
            if (rec.BuffBits != 0)
            {
                int NextEnemyBuffTurns() => IsVehicleBattle ? 3 : RetailBuffDuration(2, _buffDurationRandom);
                foreach (Wild3Enemy ally in allyTargets)
                {
                    if (IsEnemyBlockedByGlassOrFullBronze(ally)) continue;
                    if ((rec.BuffBits & 0x0001) != 0) { if (!ally.Charged) ally.ChargedTurns = NextEnemyBuffTurns(); ally.Charged = true; ally.AttackHalved = false; ally.AttackHalvedTurns = 0; }
                    if ((rec.BuffBits & 0x0002) != 0) { if (!ally.DefenseBoosted) ally.DefenseBoostedTurns = NextEnemyBuffTurns(); ally.DefenseBoosted = true; ally.DefenseHalved = false; ally.DefenseHalvedTurns = 0; }
                    if ((rec.BuffBits & 0x0004) != 0) { if (!ally.MagicBoosted) ally.MagicBoostedTurns = NextEnemyBuffTurns(); ally.MagicBoosted = true; ally.MagicHalved = false; ally.MagicHalvedTurns = 0; }
                    if ((rec.BuffBits & 0x0008) != 0) { if (!ally.MagicDefenseBoosted) ally.MagicDefenseBoostedTurns = NextEnemyBuffTurns(); ally.MagicDefenseBoosted = true; ally.MagicDefenseHalved = false; ally.MagicDefenseHalvedTurns = 0; }
                    if ((rec.BuffBits & 0x0010) != 0) { if (!ally.EvaBoosted) ally.EvaBoostedTurns = NextEnemyBuffTurns(); ally.EvaBoosted = true; ally.EvaHalved = false; ally.EvaHalvedTurns = 0; }
                    if ((rec.BuffBits & 0x0020) != 0) { if (!ally.SpeedBoosted) ally.SpeedBoostedTurns = NextEnemyBuffTurns(); ally.SpeedBoosted = true; ally.SpeedHalved = false; ally.SpeedHalvedTurns = 0; }
                    if (!IsVehicleBattle && (rec.BuffBits & 0x0080) != 0 && !ally.Reflecting) { ally.Reflecting = true; if (!ally.HasInnateReflect) ally.ReflectTurns = NextEnemyBuffTurns(); }
                    if (!IsVehicleBattle && (rec.BuffBits & 0x0100) != 0) { if (!ally.StatusLocked) ally.StatusLockedTurns = NextEnemyBuffTurns(); ally.StatusLocked = true; }
                    if ((rec.BuffBits & 0x4000) != 0) { if (!ally.AimBoosted) ally.AimBoostedTurns = NextEnemyBuffTurns(); ally.AimBoosted = true; ally.AimHalved = false; ally.AimHalvedTurns = 0; }
                }
                LastEnemyAppliedBuffBits = IsVehicleBattle ? (ushort)(rec.BuffBits & 0x403F) : rec.BuffBits;
            }

            // Battle-wide field zones (Flags1 & 0x20: #404 Anti-Arcana Zone, #497 Defense Field, #498 Resistance Field, #499 Haste Field).
            if (rec.IsBattleFieldZone)
                ActivateFieldZone(ResolveFieldZoneForAction(rec, LastEnemyActionId, elem));

            // SF = 27 (SCUS_972.03 0x0020F0FC, #337 Scale Guard / #540 Book of Prayer): sets DEF & MGR to 999.
            if (rec.SpecialFormula == 27)
            {
                foreach (Wild3Enemy ally in allyTargets)
                    ally.ApplyScaleGuardDefense();
                LastEnemyAppliedBuffBits |= 0x000A;
            }
            // SCUS_972.03 0x0015815C..0x00158188: Enemy guard stance (Flags0 & 0x20: #337/#357) sets Guard (+0x2798 = 1, cleared at EOR 0x002054C0) ONLY;
            // it does NOT grant multi-turn Shield (+0x26F1) or clear DefenseHalved (+0x2701).
            else if (rec.IsEnemyGuardStance)
            {
                foreach (Wild3Enemy ally in allyTargets)
                {
                    for (int ei = 0; ei < Enemies.Count; ei++)
                        if (ReferenceEquals(Enemies[ei], ally)) { _enemyGuarding.Add(ei); break; }
                }
                LastEnemyAppliedBuffBits |= 0x0002;
            }

            // #402 Wide Barrier (Asgard + Melody, F#66): raises DEF & MGR barrier across all living allies.
            if (LastEnemyActionId == 402)
            {
                foreach (Wild3Enemy ally in allyTargets)
                {
                    if (IsEnemyBlockedByGlassOrFullBronze(ally)) continue;
                    if (!ally.DefenseBoosted) ally.DefenseBoostedTurns = RetailBuffDuration(2, _buffDurationRandom);
                    ally.DefenseBoosted = true;
                    ally.DefenseHalved = false;
                    ally.DefenseHalvedTurns = 0;
                    if (!ally.MagicDefenseBoosted) ally.MagicDefenseBoostedTurns = RetailBuffDuration(2, _buffDurationRandom);
                    ally.MagicDefenseBoosted = true;
                    ally.MagicDefenseHalved = false;
                    ally.MagicDefenseHalvedTurns = 0;
                }
                LastEnemyAppliedBuffBits |= 0x000A;
            }

            // #418 Fortress of the Gods: full-shield barrier above 25% HP, malfunction restriction & power-0% below 25% HP.
            if (LastEnemyActionId == 418)
            {
                if (actor.Hp * 4 <= actor.MaxHp)
                {
                    actor.Charged = false;
                    LastFortressRestricted = true;
                }
                else if (!IsEnemyBlockedByGlassOrFullBronze(actor))
                {
                    actor.DefenseBoosted = true;
                    actor.MagicDefenseBoosted = true;
                    LastEnemyAppliedBuffBits |= 0x000A;
                }
            }

            if (rec.ShiftsWeaknessOrMode || LastEnemyActionId == 781)
                ApplyRetailEnemyModeShift(enemyIndex, actor, memberIndex);

            if (!string.IsNullOrEmpty(LastEnemyActionName))
                _log.Add($"{actor.Name}: {LastEnemyActionName}");

            // Enemy escape (Flags0 & 0x10, e.g. #220 Escape, #347 Take Out).
            if (rec.EscapesBattle && EnemyFlee(enemyIndex))
                return 0;

            TryActionTriggeredFormShift(enemyIndex, LastEnemyActionId, rec.Kind);
            Turn++;
            EvaluateOutcome();
            return 0;
        }

        // Retail #399 Eject (M#228 Vacuumon / M#230 Voidra, TargetScope=15): forcibly ejects the party out of battle to the dungeon entrance.
        if (LastEnemyActionId == 399)
        {
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            LastEnemyEjectedParty = true;
            SyncVehicleHpToWorld();
            Outcome = Wild3BattleOutcome.Escaped;
            _log.Add($"{actor.Name} casts {(string.IsNullOrEmpty(LastEnemyActionName) ? "Eject" : LastEnemyActionName)}! The party is ejected from battle!");
            Turn++;
            return 0;
        }

        // SCUS_972.03 0x0021BCEC..0x0021BDF0: M#42 Rock Baboon slot 1 (#604 Drill Arm) targets living M#59 Hodac, and M#59 Hodac slot 1 (#650 Bite) targets living M#42 Rock Baboon.
        if ((actor.MonsterId == 42 || actor.MonsterId == 59) && (resolvedRule?.SlotIndex ?? _lastEnemySlotIndex) == 1)
        {
            int rivalMonsterId = actor.MonsterId == 42 ? 59 : 42;
            int rivalIdx = -1;
            for (int ei = 0; ei < Enemies.Count; ei++)
                if (ei != enemyIndex && Enemies[ei].Alive && Enemies[ei].MonsterId == rivalMonsterId) { rivalIdx = ei; break; }
            if (rivalIdx >= 0)
            {
                Wild3Enemy rival = Enemies[rivalIdx];
                LastAttackEvaded = false;
                LastAttackBlocked = false;
                LastAttackBlockedByArcana = false;
                LastCounterDamage = 0;
                LastReflectedDamage = 0;
                LastEnemyAllyTargetIndex = rivalIdx;
                int effAtk = EffectiveEnemyAttack(actor);
                int atkMult = actor.Charged ? 2 : 1;
                int effPow = Math.Max(1, (int)rec.Power);
                int mShield = EnemyShieldMult(rival);
                int raw = Math.Max(0, effAtk * atkMult * effPow * mShield / 16 - EffectiveEnemyDefense(rival)) * (80 + _random.Next(40)) / 100;
                int dealt = ApplyEnemyDamage(rival, raw, wakeSleep: true);
                if (actor.Charged && actor.ChargedTurns <= 0) actor.Charged = false;
                LastEnemyFriendlyFireDamage = dealt;
                if (!rival.Alive) ProcessRetailOnEnemyDeathHooks();
                _log.Add($"{actor.Name} attacks rival {rival.Name} with {(string.IsNullOrEmpty(LastEnemyActionName) ? $"Action #{LastEnemyActionId}" : LastEnemyActionName)} for {dealt}!");
                Turn++;
                EvaluateOutcome();
                return dealt;
            }
        }

        // SCUS_972.03 0x0021BDF0..0x0021BE3C: M#423 Raftina auto-extends all Kind == 1 Arcana to target ALL living party members.
        bool effectiveTargetsAll = rec.TargetsAll || (actor.MonsterId == 423 && rec.Kind == 1);
        // Build target list: Sandcraft/Lombardia battles have ONE shared Slot 5 target (SCUS_972.03 0x0016F970), so AoE hits the vehicle ONCE;
        // Foot/Horseback AoE (TargetScope 3, 5, 0xF or Raftina Kind==1) targets all living on-field Drifters.
        var targets = new List<int>(World.Party.Count);
        if (IsVehicleBattle)
        {
            int vehTarget = (memberIndex >= 0 && memberIndex < World.Party.Count && IsPartyMemberOnField(memberIndex) && World.Party[memberIndex].Hp > 0)
                ? memberIndex
                : FirstLivingPartyIndex();
            if (vehTarget >= 0) targets.Add(vehTarget);
        }
        else if (effectiveTargetsAll)
        {
            for (int i = 0; i < World.Party.Count; i++)
                if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0) targets.Add(i);
        }
        else
        {
            if (!IsPartyMemberOnField(memberIndex)) memberIndex = FirstLivingPartyIndex();
            if (memberIndex >= 0 && IsPartyMemberOnField(memberIndex) && World.Party[memberIndex].Hp > 0)
            {
                // SCUS_972.03 0x0014F110..0x0014F180: single-target enemy actions redirect away from Invisible Drifters when a visible ally exists.
                memberIndex = RedirectInvisibleSingleTarget(memberIndex);
                targets.Add(memberIndex);
            }
        }

        int turnBefore = Turn;
        int totalDamage = 0;
        bool isMagic = rec.IsMagicAttack || elem != Wild3Element.None;

        // Exact SCUS_972.03 0x004DB580 / 0x0020F0B0 SpecialFormula party-targeting handlers.
        // SCUS_972.03 0x00215F44..0x00215FF0 (Sandcraft) & 0x00217860..0x00217904 (Lombardia):
        // in vehicle battles, enemy Flags0 & 0x01 actions ONLY implement SF==17 (self full-heal);
        // any other Flags0 & 0x01 / party-targeting SpecialFormula branches past damage math with 0 damage.
        bool handledSpecialFormula = true;
        if (IsVehicleBattle && ((rec.Flags0 & 0x01) != 0 || rec.SpecialFormula is 3 or 7 or 19 or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 31 or 32 or 33 or 34) && rec.SpecialFormula != 17)
        {
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
        }
        else if (rec.SpecialFormula is 3 or 7 or 19 || (rec.Power == 0 && rec.IsGravityOrFractional && rec.SpecialFormula == 0))
        {
            // SCUS_972.03 SF = 3 (0x210780: min(HP/2, caster.MAG*20), #773 Grav/#451 Graviton/#417 Divide Shot/#401 Barrier Flood),
            // SF = 7 (0x210980 / 0x159D7C: enemy spentFp=25 -> min(MaxHP*25/100, caster.MAG*50), #569 Merciless Queen / #576 Final Disaster),
            // & SF = 19 (0x2114C0/0x2115B8: party target HP/2, #423 Outer World) -> branch via 0x211F28 into common post-raw pipeline 0x2131E8.
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            foreach (int t in targets)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                Wild3PartyMember pm = World.Party[t];
                if (pm.Hp <= 0 || (rec.SpecialFormula != 7 && pm.Hp <= 1) || IsPartyFullyBronzed(t) || pm.Status.HasFlag(Wild3Status.Glass)) continue;
                // SCUS_972.03 0x00203C74: #44 Arcana Blocker checks Kind == 1 (Arcana) only.
                if (rec.Kind == 1 && RetailArcanaBlockerTriggers(pm.Fp, SkillRank(pm, Wild3PersonalSkill.ArcanaBlocker)))
                {
                    // SCUS_972.03 0x00214A20 & 0x00203C98: #44 Arcana Blocker grants 0 FP (+1 FP on block/null is Kind==0 physical only).
                    LastAttackBlocked = true;
                    LastAttackBlockedByArcana = true;
                    RecordPersonalSkillActivation(t, 44);
                    continue;
                }
                int sfCurHp = IsVehicleBattle ? VehicleHp : pm.Hp;
                int sfMaxHp = IsVehicleBattle ? VehicleMaxHp : EffectiveBattleMaxHp(pm);
                int raw = rec.SpecialFormula switch
                {
                    3 => RetailGravDamage(sfCurHp, EffectiveEnemyMagic(actor)),
                    7 => RetailMercilessQueenDamage(sfMaxHp, 25, EffectiveEnemyMagic(actor)),
                    _ => sfCurHp / 2,
                };
                // SCUS_972.03 0x00213210..0x0021322C: Flags1 & 0x01 (#14/#44/#401/#417/#423/#451/#569/#576/#773) forces s5 = 4,
                // bypassing target FP damage reduction (0x213274), Elemental Zones (0x213704), and attacker MagicBoosted (0x213BC0),
                // while still running Elemental Ward (#13..#21, 0x213788), ResistanceField, Vehicle mitigation, and Barrier.
                bool isFixedNoScale = (rec.Flags1 & 0x01) != 0;
                if (!isFixedNoScale)
                    raw = RetailFpDamageReduction(raw, pm.Fp);
                // SCUS_972.03 0x00213704..0x002138E4: Elemental Field Zones (skipped when s5==4) & Elemental Ward (#13..#21)
                if (elem != Wild3Element.None)
                {
                    if (!isFixedNoScale && !IsVehicleBattle)
                        raw = ApplyElementalZoneMultiplier(raw, elem);
                    int specificWard = EffectiveElementWardRank(pm, elem);
                    int totalWard = specificWard + SkillRank(pm, Wild3PersonalSkill.ElementalWard);
                    if (totalWard > 0)
                    {
                        int beforeWard = raw;
                        raw = RetailElementalWardDamage(raw, specificWard, SkillRank(pm, Wild3PersonalSkill.ElementalWard));
                        if (beforeWard > 0 && raw < beforeWard)
                            RecordElementalWardActivation(t, elem);
                        if (totalWard >= 4)
                        {
                            LastAttackBlocked = true;
                            if (beforeWard > 0) RecordElementalNullCounter(t);
                            continue;
                        }
                    }
                }
                // SCUS_972.03 0x00213B9C..0x00213BD4: attacker MagicBoosted (+100%) applies only on foot/horseback when s5 is 1 or 2.
                if (!isFixedNoScale && !IsVehicleBattle && actor.MagicBoosted && rec.Kind is 1 or 2)
                    raw += raw;
                if (IsSandcraftBattle || IsLombardiaBattle)
                    raw = ApplyVehicleIncomingDamageReduction(t, raw);
                else if (raw > 0 && _fullGuarding.Contains(t))
                    raw /= 2;
                if (!IsVehicleBattle && raw > 0 && ActiveFieldZone == Wild3BattleFieldZone.ResistanceField && (rec.Kind == 1 || rec.Kind == 3))
                    raw /= 5;
                raw = ApplyBossEnemyDamageModifiers(enemyIndex, pm, raw);
                int gravDmg = raw > 0 ? (IsVehicleBattle ? raw : AbsorbWithBarrier(t, raw)) : 0;
                totalDamage += gravDmg;
                if (IsVehicleBattle)
                {
                    ApplyVehicleBattleHitDamage(t, pm, gravDmg);
                }
                else
                {
                    bool wasInSos = IsInBattleSos(pm);
                    pm.Hp = Math.Max(0, pm.Hp - gravDmg);
                    TotalDamageTaken += gravDmg;
                    if (pm.Hp == 0)
                        ApplyPartyKoCleanup(t, pm);
                    else
                    {
                        GainForcePoints(pm, DamageTakenFpGain(gravDmg, EffectiveBattleMaxHp(pm)));
                        CheckSosEntryTriggers(t, pm, wasInSos);
                    }
                }
            }
        }
        else if (rec.SpecialFormula is 20 or 23 or 24 or 26 or 32)
        {
            // Direct-return retail SpecialFormulas (0x2115E8, 0x2118CC, 0x2119A8, 0x211AA0, 0x211EE4) all jump directly to 0x214D40,
            // bypassing the common post-raw pipeline and Barrier (0x213F64).
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            foreach (int t in targets)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                Wild3PartyMember pm = World.Party[t];
                if (IsPartyFullyBronzed(t) || pm.Status.HasFlag(Wild3Status.Glass)) continue;
                if (rec.SpecialFormula == 26)
                {
                    // SF = 26 (0x211AA0, #380 Go Gob-to-Gob!): equalizes target HP to attacker HP (heals via flags=4 if target HP < attacker HP).
                    int diff = pm.Hp - actor.Hp;
                    if (diff < 0)
                    {
                        if (!pm.Status.HasFlag(Wild3Status.Disease) && World.GetItemCount(Wild3ItemIds.CorpseRing) <= 0)
                        {
                            int effMax = EffectiveBattleMaxHp(pm);
                            int before = pm.Hp;
                            pm.Hp = Math.Min(effMax, pm.Hp + (-diff));
                            SyncSosExitAfterHeal(t, pm);
                            LastEqualizedTargetHealedHp += Math.Max(0, pm.Hp - before);
                        }
                        continue;
                    }
                    if (diff == 0) continue;
                    int eqDmg = diff;
                    bool wasInSosEq = IsInBattleSos(pm);
                    pm.Hp = Math.Max(0, pm.Hp - eqDmg);
                    TotalDamageTaken += eqDmg;
                    totalDamage += eqDmg;
                    if (pm.Hp == 0) ApplyPartyKoCleanup(t, pm);
                    else if (eqDmg > 0) { GainForcePoints(pm, DamageTakenFpGain(eqDmg, EffectiveBattleMaxHp(pm))); CheckSosEntryTriggers(t, pm, wasInSosEq); }
                    continue;
                }
                int rawDmg;
                if (rec.SpecialFormula == 23)
                {
                    // SF = 23 (0x2118CC..0x2119A0, #488 Spontaneous Combustion): target.Hp - target.Hp * (PS#13 FireWard + PS#21 ElementalWard) / 4.
                    int fireWard = EffectiveElementWardRank(pm, Wild3Element.Fire);
                    int totalFireWard = fireWard + SkillRank(pm, Wild3PersonalSkill.ElementalWard);
                    rawDmg = Math.Max(0, pm.Hp - pm.Hp * totalFireWard / 4);
                    if (totalFireWard > 0 && pm.Hp > 0 && rawDmg < pm.Hp)
                        RecordElementalWardActivation(t, Wild3Element.Fire);
                    if (totalFireWard >= 4)
                    {
                        LastAttackBlocked = true;
                        if (pm.Hp > 0) RecordElementalNullCounter(t);
                        continue;
                    }
                }
                else
                {
                    rawDmg = rec.SpecialFormula switch
                    {
                        // SF = 20 (0x2115E8, #247 Insect Breath): reduces target to 1 HP.
                        20 => Math.Max(0, pm.Hp - 1),
                        // SF = 24 (0x2119A8, #489 Gella Storm): fixed World.Gella % 10000.
                        24 => World.Gella % 10000,
                        // SF = 32 (0x211EE4, #353/#479/#657/#704/#707): attacker's exact missing HP.
                        _ => Math.Max(0, actor.MaxHp - actor.Hp),
                    };
                }
                if (rawDmg <= 0) continue;
                // SCUS_972.03 0x0015CC34..0x0015CC44: #146 Corpse Ring zeroes any HP-draining hit (result_kind == 2).
                if (rec.DrainsHp && World.GetItemCount(Wild3ItemIds.CorpseRing) > 0) continue;
                int dealt = rawDmg;
                int sf20CapHp = IsVehicleBattle ? VehicleHp : pm.Hp;
                if (rec.SpecialFormula == 20 && dealt >= sf20CapHp) dealt = Math.Max(0, sf20CapHp - 1);
                totalDamage += dealt;
                if (IsVehicleBattle)
                {
                    ApplyVehicleBattleHitDamage(t, pm, dealt);
                }
                else
                {
                    bool wasInSos = IsInBattleSos(pm);
                    pm.Hp = Math.Max(0, pm.Hp - dealt);
                    TotalDamageTaken += dealt;
                    if (pm.Hp == 0)
                        ApplyPartyKoCleanup(t, pm);
                    else if (dealt > 0)
                    {
                        GainForcePoints(pm, DamageTakenFpGain(dealt, EffectiveBattleMaxHp(pm)));
                        CheckSosEntryTriggers(t, pm, wasInSos);
                    }
                }
            }
            if (rec.DrainsHp && totalDamage > 0 && actor.Alive && !actor.Status.HasFlag(Wild3Status.Disease))
            {
                int before = actor.Hp;
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + totalDamage);
                LastEnemyHealedHp = actor.Hp - before;
            }
        }
        else if (rec.SpecialFormula is 21 or 22 or 25 or 31)
        {
            // Stat-scaled retail SpecialFormulas (0x21163C Leyline Cannon, 0x211808 Rotten Breath/Barrier Storm,
            // 0x2119F8 Devour, 0x211E2C Count Counter) all branch via 0x211F28 into the common post-raw pipeline at 0x2131E8
            // (target FP reduction, Elemental Zone & Ward, post-DEF/MGR attacker buffs, Barrier, damage-taken FP; no foot Guard 0x2798).
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            int aliveCount = Math.Max(1, LivingEnemyCount);
            bool isPhysicalSf = rec.SpecialFormula == 25;
            bool wasCharged = isPhysicalSf && actor.Charged;
            if (wasCharged && actor.ChargedTurns <= 0) actor.Charged = false;
            int totalDrainCap = 0;
            foreach (int t in targets)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                Wild3PartyMember pm = World.Party[t];
                if (IsPartyFullyBronzed(t)) continue;
                if (pm.Status.HasFlag(Wild3Status.Glass))
                {
                    if (isPhysicalSf) totalDamage += ApplyPartyGlassShatterKo(t, pm);
                    continue;
                }
                int effDef = EffectivePartyDefense(t, pm);
                if (IsHorsebackBattle) effDef = RetailHorsebackStat(effDef);
                if (_partyFragile.ContainsKey(t)) effDef /= 2;
                int effMDef = EffectivePartyMagicDefense(t, pm);
                if (_partyFeebleMind.ContainsKey(t)) effMDef /= 2;
                int variance = 80 + _random.Next(40);
                int raw = rec.SpecialFormula switch
                {
                    // SF = 21 (0x21163C, #405 Leyline Cannon): (MAG * aliveCount - MGR) * (80..119)%
                    21 => Math.Max(0, EffectiveEnemyMagic(actor) * aliveCount - effMDef) * variance / 100,
                    // SF = 22 (0x211808, #332 Rotten Breath / #419 Barrier Storm): (MAG * Power - MGR) * Hp / MaxHp * (80..119)%
                    22 => Math.Max(0, EffectiveEnemyMagic(actor) * Math.Max(1, (int)rec.Power) - effMDef) * Math.Max(1, actor.Hp) / Math.Max(1, actor.MaxHp) * variance / 100,
                    // SF = 25 (0x2119F8, #495 Devour): ((ATT * Power - DEF) + (MaxHp - Hp)) * (80..119)%
                    25 => Math.Max(0, (EffectiveEnemyAttack(actor) * Math.Max(1, (int)rec.Power) - effDef) + Math.Max(0, actor.MaxHp - actor.Hp)) * variance / 100,
                    // SF = 31 (0x211E2C, #505 Count Counter): (MAG * Power - MGR) * HitsTaken * (80..119)%
                    _ => Math.Max(0, EffectiveEnemyMagic(actor) * Math.Max(1, (int)rec.Power) - effMDef) * Math.Max(1, actor.HitsTakenCount) * variance / 100,
                };
                // SCUS_972.03 0x0021327C: target FP damage reduction 100 / (100 + target.FP)
                raw = RetailFpDamageReduction(raw, pm.Fp);
                // SCUS_972.03 0x00213704..0x002138E4: Elemental Field Zones (foot/horseback only) & Elemental Ward (#13..#21)
                if (elem != Wild3Element.None)
                {
                    if (!IsVehicleBattle)
                        raw = ApplyElementalZoneMultiplier(raw, elem);
                    int specificWard = EffectiveElementWardRank(pm, elem);
                    int totalWard = specificWard + SkillRank(pm, Wild3PersonalSkill.ElementalWard);
                    if (totalWard > 0)
                    {
                        int beforeWard = raw;
                        raw = RetailElementalWardDamage(raw, specificWard, SkillRank(pm, Wild3PersonalSkill.ElementalWard));
                        if (beforeWard > 0 && raw < beforeWard)
                            RecordElementalWardActivation(t, elem);
                        if (totalWard >= 4)
                        {
                            LastAttackBlocked = true;
                            if (beforeWard > 0) RecordElementalNullCounter(t);
                            if (isPhysicalSf) GainForcePoints(pm, 1);
                            continue;
                        }
                    }
                }
                // SCUS_972.03 0x00213B78..0x00213C30 (Foot) & 0x00216834..0x00216898 (Sandcraft: Kind==0 Active50/100 only):
                if (!IsLombardiaBattle)
                {
                    if (isPhysicalSf)
                        raw = ApplyEnemyPhysicalAdditiveBonuses(actor, raw, includeHyper: !IsSandcraftBattle && wasCharged);
                    else if (!IsVehicleBattle && actor.MagicBoosted)
                        raw += raw;
                }
                // SCUS_972.03: foot Guard (0x2798) only runs pre-DEF/MGR; Sandcraft/Lombardia Guard + #113 scale post-pipeline.
                if (IsSandcraftBattle || IsLombardiaBattle)
                    raw = ApplyVehicleIncomingDamageReduction(t, raw);
                else if (raw > 0 && _fullGuarding.Contains(t))
                    raw /= 2;
                // SCUS_972.03 0x00213E9C (caster Disease) & 0x0015CC34 (#146 Corpse Ring) zero HP-draining damage and heal.
                if (rec.DrainsHp && (actor.Status.HasFlag(Wild3Status.Disease) || World.GetItemCount(Wild3ItemIds.CorpseRing) > 0))
                    raw = 0;
                int preHp = IsVehicleBattle ? VehicleHp : pm.Hp;
                int dealt = raw > 0 ? (IsVehicleBattle ? raw : AbsorbWithBarrier(t, raw)) : 0;
                totalDamage += dealt;
                // SCUS_972.03 0x00213E70..0x00213E98: non-Undead HP drain caps at target's pre-hit HP.
                totalDrainCap += Math.Min(dealt, preHp);
                if (IsVehicleBattle)
                {
                    ApplyVehicleBattleHitDamage(t, pm, dealt);
                }
                else
                {
                    bool wasInSos = IsInBattleSos(pm);
                    pm.Hp = Math.Max(0, pm.Hp - dealt);
                    TotalDamageTaken += dealt;
                    if (pm.Hp == 0)
                        ApplyPartyKoCleanup(t, pm);
                    else
                    {
                        if (isPhysicalSf)
                        {
                            pm.Status &= ~Wild3Status.Sleep;
                            _partyStatusTurns.Remove((t, Wild3Status.Sleep));
                        }
                        GainForcePoints(pm, DamageTakenFpGain(dealt, EffectiveBattleMaxHp(pm)));
                        CheckSosEntryTriggers(t, pm, wasInSos);
                    }
                }
            }
            if (rec.DrainsHp && totalDrainCap > 0 && actor.Alive && !actor.Status.HasFlag(Wild3Status.Disease))
            {
                int before = actor.Hp;
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + totalDrainCap);
                LastEnemyHealedHp = actor.Hp - before;
            }
        }
        else if (rec.SpecialFormula == 33)
        {
            // SF = 33 (SCUS_972.03 0x0020F3A4, #465/#490 Energy Buster): Luck check (rand(4) < Luck resists); resets EXP to current level floor.
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            foreach (int t in targets)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                Wild3PartyMember pm = World.Party[t];
                int luckTier = LuckTierOf(pm);
                int levelFloorExp = pm.Level >= 2 && pm.Level - 2 < World.ExperienceTable.Count ? World.ExperienceTable[pm.Level - 2] : 0;
                if (_random.Next(4) < luckTier || pm.Experience <= levelFloorExp) continue;
                int drained = pm.Experience - levelFloorExp;
                pm.Experience = levelFloorExp;
                LastEnemyDrainedExp += drained;
            }
        }
        else if (rec.SpecialFormula == 34)
        {
            // SF = 34 (SCUS_972.03 0x0020F5B4, #466 Kirlian Buster): if KoCount == 0, increments KoCount (-20% Effective Max HP) & clamps current HP.
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            bool hasCorpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
            foreach (int t in targets)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                Wild3PartyMember pm = World.Party[t];
                if (pm.KoCount != 0) continue;
                pm.KoCount++;
                int newMax = EffectiveBattleMaxHp(pm);
                if (pm.Hp > newMax) pm.Hp = newMax;
                LastKirlianBusterTriggered = true;
            }
        }
        else
        {
            handledSpecialFormula = false;
        }

        // SCUS_972.03 0x0021216C..0x002121B8 (Flags0 & 0x08, #443 Don't forget me!): single-enemy kamikaze self-destruct
        // dealing exact actor.Hp damage directly (jumps to 0x214D40) and setting actor.Hp = 0.
        // SCUS_972.03 0x002121E4..0x00212424 (Flags1 & 0x10, #444 Don't forget us!, #662 Angry): sums & zeroes all living
        // same-species enemies' HP and deals that summed damage directly.
        if (!handledSpecialFormula && (rec.IsSelfDestruct || rec.IsGroupSelfDestruct))
        {
            handledSpecialFormula = true;
            LastAttackEvaded = false;
            LastAttackBlocked = false;
            LastAttackBlockedByArcana = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            int blastDmg = 0;
            if (rec.IsSelfDestruct)
            {
                blastDmg = actor.Hp;
                actor.Hp = 0;
            }
            else
            {
                foreach (Wild3Enemy ally in Enemies)
                {
                    if (!ally.Alive) continue;
                    bool sameSpecies = actor.MonsterId > 0
                        ? ally.MonsterId == actor.MonsterId
                        : string.Equals(ally.Name, actor.Name, StringComparison.Ordinal);
                    if (!sameSpecies) continue;
                    blastDmg += ally.Hp;
                    ally.Hp = 0;
                }
            }
            ProcessRetailOnEnemyDeathHooks();
            foreach (int t in targets)
            {
                if (Outcome != Wild3BattleOutcome.Ongoing || t < 0 || t >= World.Party.Count) break;
                Wild3PartyMember pm = World.Party[t];
                if (pm.Hp <= 0 || IsPartyFullyBronzed(t)) continue;
                int dealt = blastDmg;
                if (pm.Status.HasFlag(Wild3Status.Glass))
                {
                    if (isMagic) continue;
                    dealt = pm.Hp;
                    pm.Status &= ~Wild3Status.Glass;
                    _partyStatusTurns.Remove((t, Wild3Status.Glass));
                }
                else if (dealt > 0)
                {
                    dealt = AbsorbWithBarrier(t, dealt);
                }
                if (dealt <= 0) continue;
                if (IsVehicleBattle)
                {
                    totalDamage += dealt;
                    ApplyVehicleBattleHitDamage(t, pm, dealt);
                }
                else
                {
                    int preHp = pm.Hp;
                    bool wasInSos = IsInBattleSos(pm);
                    int actual = Math.Min(preHp, dealt);
                    pm.Hp = Math.Max(0, preHp - dealt);
                    TotalDamageTaken += actual;
                    totalDamage += dealt;
                    if (pm.Hp <= 0)
                    {
                        ApplyPartyKoCleanup(t, pm);
                    }
                    else
                    {
                        GainForcePoints(pm, DamageTakenFpGain(dealt, EffectiveBattleMaxHp(pm)));
                        CheckSosEntryTriggers(t, pm, wasInSos);
                    }
                }
            }
        }

        if (!handledSpecialFormula && LastEnemyActionId == 515)
        {
            // Retail M#383 Nega Filgaia Form 6 #515 Arcana Disaster (ActionSubKind=6, Kind=1, Pow=4):
            // casts all 8 elemental attack Arcana (Earth..Dark) consecutively on random living party members.
            handledSpecialFormula = true;
            Wild3Element[] allElements =
            [
                Wild3Element.Earth, Wild3Element.Water, Wild3Element.Ice, Wild3Element.Fire,
                Wild3Element.Wind, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark,
            ];
            int disasterPow = Math.Max(1, (int)rec.Power);
            int strikes = 0;
            int disasterBarrierAbsorbed = 0;
            foreach (Wild3Element strikeElem in allElements)
            {
                if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                var living = new List<int>(World.Party.Count);
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0) living.Add(i);
                if (living.Count == 0) break;
                int picked = living[_random.Next(living.Count)];
                totalDamage += EnemyMagicAttack(enemyIndex, picked, disasterPow, strikeElem, reflectable: rec.IsReflectable, isArcanaKind: rec.Kind == 1);
                disasterBarrierAbsorbed += LastDistortionBarrierAbsorbed;
                strikes++;
            }
            LastDistortionBarrierAbsorbed = disasterBarrierAbsorbed;
            LastArcanaDisasterHitCount = strikes;
            _log.Add($"{actor.Name} unleashes {(string.IsNullOrEmpty(LastEnemyActionName) ? "Arcana Disaster" : LastEnemyActionName)} ({strikes} elemental strikes)!");
        }

        if (!handledSpecialFormula)
        {
            int effectivePower = rec.Power;
            if (effectivePower == 0)
            {
                if (rec.SpecialFormula == 9)
                {
                    // SCUS_972.03 0x00209D6C..0x00209E1C (#385 Will-o'-the-Wisp): counts other living enemies currently in Guard stance (+0x2798 == 1);
                    // power = 3 * (1 + guardingAllies), always magic (MAG - MGR).
                    int guardingAllies = 0;
                    for (int ei = 0; ei < Enemies.Count; ei++)
                        if (ei != enemyIndex && Enemies[ei].Alive && _enemyGuarding.Contains(ei))
                            guardingAllies++;
                    effectivePower = (1 + guardingAllies) * 3;
                    isMagic = true;
                }
                else
                {
                    effectivePower = rec.DrainsHp ? 2 : 0;
                }
            }
            if (effectivePower > 0)
            {
                bool wasCharged = actor.Charged;
                // SCUS_972.03 0x00213E9C (caster Disease) & 0x0015CC34 (#146 Corpse Ring) zero HP-draining damage and heal.
                bool drainBlocked = rec.DrainsHp && (actor.Status.HasFlag(Wild3Status.Disease) || World.GetItemCount(Wild3ItemIds.CorpseRing) > 0);
                int totalDrainCap = 0;
                int actionBarrierAbsorbed = 0;
                bool counterQueuedThisAction = false;
                foreach (int t in targets)
                {
                    if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) break;
                    if (wasCharged) actor.Charged = true;
                    if (drainBlocked) continue;
                    int preHp = World.Party[t].Hp;
                    int dealt = isMagic
                        ? EnemyMagicAttack(enemyIndex, t, effectivePower, elem, reflectable: rec.IsReflectable, isArcanaKind: rec.Kind == 1, useThreeQuarterScale: rec.Kind == 1 || rec.SpecialFormula == 9, allowInvisibleRedirect: !effectiveTargetsAll, elementBits: rec.ElementBits)
                        : EnemyAttack(enemyIndex, t, effectivePower, resolvedRule?.AimBonusPercent ?? 0, elem, allowInvisibleRedirect: !effectiveTargetsAll, isPhysicalKind: rec.Kind == 0, allowPhysicalReflex: rec.Kind == 0 && rec.NameId == 0, elementBits: rec.ElementBits, allowCounterattack: !counterQueuedThisAction);
                    if (!isMagic && (LastCounterDamage > 0 || LastCounterReloaded))
                        counterQueuedThisAction = true;
                    actionBarrierAbsorbed += LastDistortionBarrierAbsorbed;
                    totalDamage += dealt;
                    if (rec.DrainsHp) totalDrainCap += Math.Min(dealt, preHp);
                }
                LastDistortionBarrierAbsorbed = actionBarrierAbsorbed;
                if (wasCharged && actor.ChargedTurns <= 0) actor.Charged = false;
                if (rec.DrainsHp && totalDrainCap > 0 && actor.Alive && !drainBlocked)
                {
                    int before = actor.Hp;
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + totalDrainCap);
                    LastEnemyHealedHp = actor.Hp - before;
                }
                // Retail TargetScope == 0xF battlefield-wide attacks (e.g. #420 Earthquake, Earth AoE):
                // also strike all other living grounded enemies on the field, respecting their elemental affinities.
                if (rec.TargetScope == 0xF && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
                {
                    int ffTotal = 0;
                    int rawBase = Math.Max(1, (isMagic ? EffectiveEnemyMagic(actor) : EffectiveEnemyAttack(actor)) * Math.Max(1, effectivePower));
                    for (int ei = 0; ei < Enemies.Count; ei++)
                    {
                        if (ei == enemyIndex) continue;
                        Wild3Enemy other = Enemies[ei];
                        if (!other.Alive || other.Airborne || other.ScriptedInvulnerable) continue;
                        Wild3Affinity aff = elem != Wild3Element.None ? other.Affinities.Of(elem) : Wild3Affinity.Normal;
                        if (aff == Wild3Affinity.Null) continue;
                        if (aff is Wild3Affinity.Active50 or Wild3Affinity.Active100)
                        {
                            int turns = RollRetailActiveBoostTurns();
                            if (aff == Wild3Affinity.Active100) other.ActiveBoostTurns100 = turns;
                            else other.ActiveBoostTurns50 = turns;
                            continue;
                        }
                        int def = isMagic ? EffectiveEnemyMagicDefense(other) : EffectiveEnemyDefense(other);
                        int dmg = Math.Max(1, rawBase - def / 2);
                        if (aff == Wild3Affinity.Weak) dmg *= 2;
                        else if (aff == Wild3Affinity.Resist) dmg = Math.Max(1, dmg / 2);
                        if (aff == Wild3Affinity.Absorb)
                        {
                            if (!other.Status.HasFlag(Wild3Status.Disease))
                                other.Hp = Math.Min(other.MaxHp, other.Hp + dmg);
                        }
                        else
                        {
                            other.Hp = Math.Max(0, other.Hp - dmg);
                            ffTotal += dmg;
                            if (!other.Alive) ProcessRetailOnEnemyDeathHooks();
                        }
                    }
                    LastEnemyFriendlyFireDamage = ffTotal;
                }
            }
            else
            {
                LastAttackEvaded = false;
                LastAttackBlocked = false;
                LastAttackBlockedByArcana = false;
                LastCounterDamage = 0;
                LastReflectedDamage = 0;
            }
        }

        // SCUS_972.03 0x0020F7C8..0x0020F7F0: Flags1 & 0x02 (#248 Gob Army, #610 Cannibal Carnival, #720 Premium Combination)
        // writes the target party slot to 0x576EA4 so Cond 40 allies pile onto that exact Drifter until EOR (0x00155E3C).
        if (rec.IsMultiEnemyCombo && targets.Count > 0)
            _comboMarkTargetMemberIndex = targets[0];

        // Retail Enemy Steal Item (SCUS_972.03 0x0020F81C..0x0020F884 -> 0x0020C8B0..0x0020CADC, Flags1 & 0x04: #345 Steal, #346 Steals and escapes.):
        // 1 item cap per enemy (-0x5B9C == -1), hit check rand() % 500 < 450 + enemyAIM - targetEVA,
        // picks uniformly from consumable IDs 0..20 excluding #13 (Nectar) and #16 (Tiny Flower), failing if unowned.
        if (rec.StealsItem && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing && !LastAttackEvaded && !LastAttackBlocked
            && (!_enemyStolenItems.TryGetValue(enemyIndex, out List<int>? existingStolen) || existingStolen.Count == 0))
        {
            int stealTgt = targets.Count > 0 ? targets[0] : (memberIndex >= 0 && memberIndex < World.Party.Count ? memberIndex : -1);
            int targetEva = 0;
            if (stealTgt >= 0 && stealTgt < World.Party.Count)
            {
                Wild3PartyMember pmSteal = World.Party[stealTgt];
                if ((pmSteal.Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) == Wild3Status.None && GetPartyBronzeStage(stealTgt) < 2)
                {
                    targetEva = pmSteal.Eva + MediumBonus(pmSteal).Eva + (IsHorsebackBattle ? World.HorseStaminaLevel * 4 : 0);
                    if (IsLombardiaBattle && LombardiaSpeedTurns > 0) targetEva = targetEva * 5 / 4;
                    else if (_turbulence.ContainsKey(stealTgt)) targetEva *= 2;
                    if (_partyEvaHalved.ContainsKey(stealTgt)) targetEva /= 2;
                }
            }
            if (_random.Next(500) < 450 + EffectiveEnemyAim(actor) - targetEva)
            {
                int itemId;
                do { itemId = _random.Next(21); } while (itemId is 13 or 16);
                if (World.GetItemCount(itemId) > 0 && World.TryConsumeItem(itemId))
                {
                    LastEnemyStolenItemId = itemId;
                    _enemyStolenItems[enemyIndex] = [itemId];
                }
            }
        }

        // Retail Enemy Steal Gella (SCUS_972.03 0x0020F8B0..0x0020F8F0 -> 0x0020CAF0..0x0020CC9C, Flags1 & 0x08: #496 Gella Eater only):
        // 1 steal cap per enemy (-0x5BA0 == -1), gated on !evaded && !blocked, steals exact World.Gella / 10 (fails when World.Gella < 10).
        if (rec.StealsGella && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing && !LastAttackEvaded && !LastAttackBlocked
            && !_enemyStolenGella.ContainsKey(enemyIndex))
        {
            int stolen = World.Gella / 10;
            if (stolen > 0)
            {
                World.Gella -= stolen;
                LastEnemyStolenGella = stolen;
                _enemyStolenGella[enemyIndex] = stolen;
            }
        }

        // Retail Turn Cancel (SCUS_972.03 0x0020FB24..0x0020FC9C -> 0x001FE840, Flags0 & 0x04: #204/#372/#378/#408):
        // when the hit lands and attacker.RFX >= target.RFX, cancels the target's remaining queued turn this round.
        if (rec.CancelsTargetTurn && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing && !LastAttackEvaded && !LastAttackBlocked)
        {
            int actorRfx = EffectiveEnemyReflex(actor);
            foreach (int t in targets)
            {
                if (t < 0 || t >= World.Party.Count) continue;
                Wild3PartyMember pm = World.Party[t];
                if (pm.Hp <= 0 || pm.Status.HasFlag(Wild3Status.Glass) || IsPartyFullyBronzed(t)) continue;
                if (actorRfx >= EffectivePartyReflex(t))
                {
                    _canceledPartyTurnsThisRound.Add(t);
                    LastEnemyCanceledTurn = true;
                }
            }
        }

        // Battle-wide elemental zones (Flags1 & 0x20: #365 Water Zone, #366 Flaming Zone, #367 Freezing Zone, #452 Contaminated Crust, #621 Thunder Zone).
        if (rec.IsBattleFieldZone && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
            ActivateFieldZone(ResolveFieldZoneForAction(rec, LastEnemyActionId, elem));

        // #504 Nega Filgaia splits in two!: cycles dual-element resonance (0=Fire/Wind, 1=Light/Thunder, 2=Ice/Earth, 3=Dark/Water).
        if (LastEnemyActionId == 504 && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            int grp = _negaFilgaiaCycle++ & 3;
            LastNegaFilgaiaElementGroup = grp;
            actor.WeakElement = grp switch
            {
                0 => Wild3Element.Ice,
                1 => Wild3Element.Dark,
                2 => Wild3Element.Fire,
                _ => Wild3Element.Light,
            };
        }

        // SCUS_972.03 0x0020D610..0x0020D690: #44 Arcana Blocker blocks ALL Kind == 1 (Arcana) enemy actions
        // (including #43 Eraser, #57 Weaken, statuses, and stat debuffs) before any effect resolves.
        uint arcanaBlockedRecordedMask = 0;
        bool IsTargetBlockedByArcanaBlocker(int targetIdx)
        {
            if (rec.Kind != 1 || targetIdx < 0 || targetIdx >= World.Party.Count) return false;
            Wild3PartyMember pm = World.Party[targetIdx];
            if (!RetailArcanaBlockerTriggers(pm.Fp, SkillRank(pm, Wild3PersonalSkill.ArcanaBlocker))) return false;
            LastAttackBlocked = true;
            LastAttackBlockedByArcana = true;
            uint bit = 1u << targetIdx;
            if ((arcanaBlockedRecordedMask & bit) == 0 && (rec.Power <= 0 || handledSpecialFormula))
            {
                arcanaBlockedRecordedMask |= bit;
                RecordPersonalSkillActivation(targetIdx, 44);
            }
            return true;
        }

        // Enemy Eraser (#43 & #772 Eraser, SCUS_972.03 0x0020D9F4..0x0020DA08 & 0x0020DAA0..0x0020DAE4) dispels active party buffs & debuffs.
        // Note: DebuffBits & 0x0100 (#407 Thumbing) is AIM Down (+0x2706 at SCUS_972.03 0x0020ADCC), NOT Eraser!
        if (LastEnemyActionId is 43 or 772 && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            bool erasedAny = false;
            foreach (int t in targets)
            {
                if (t < 0 || t >= World.Party.Count || World.Party[t].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(t)) continue;
                if (IsTargetBlockedByArcanaBlocker(t)) continue;
                // SCUS_972.03 0x0020DAA0..0x0020DAE4: #43/#772 Eraser succeeds when target has ANY buff (+0x26F0..+0x26FF) OR debuff/Curse (+0x2700..+0x270F),
                // clearing only those 32 bytes (preserving Attachment +0x2790, Distortion +0x2796, and SOS Invisible +0x279A).
                if (PartyMemberHasBuff(t) || PartyMemberHasDebuff(t))
                {
                    ClearPartyEraserBuffsAndDebuffs(t);
                    erasedAny = true;
                }
            }
            if (erasedAny)
                LastEnemyErasedPartyBuffs = true;
        }

        // Retail Enemy #57 Weaken (SCUS_972.03 0x0020DB7C..0x0020DCBC):
        // F#42 Raftina (enemyIndex == 0) forces ALL 8 elemental affinities to Weak (0x01) on each target;
        // other enemies weaken to the action's element (respecting Reflect, Glass/Full-Bronze, and #44 Arcana Blocker).
        if (LastEnemyActionId == 57 && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            ReadOnlySpan<Wild3Element> allEightElements =
            [
                Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind,
                Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark,
            ];
            bool raftinaAll8 = FormationId == 42 && enemyIndex == 0;
            foreach (int t in targets)
            {
                if (t < 0 || t >= World.Party.Count || World.Party[t].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(t)) continue;
                if (rec.IsReflectable && _reflecting.ContainsKey(t))
                {
                    if (!actor.IsMagicImmune && !IsEnemyBlockedByGlassOrFullBronze(actor))
                    {
                        if (raftinaAll8)
                        {
                            foreach (Wild3Element e8 in allEightElements)
                                actor.SetElementAffinity(e8, Wild3Affinity.Weak);
                        }
                        else if (elem != Wild3Element.None && actor.AffinityOf(elem) != Wild3Affinity.Weak)
                        {
                            int effRate = actor.EffectiveVulnerability(actor.WeakenRate);
                            if (effRate > 0 && (effRate >= 100 || _random.Next(100) < effRate))
                                actor.SetElementAffinity(elem, Wild3Affinity.Weak);
                        }
                    }
                    continue;
                }
                if (IsTargetBlockedByArcanaBlocker(t)) continue;
                if (raftinaAll8)
                {
                    if (!_partyWeakenedElements.TryGetValue(t, out HashSet<Wild3Element>? ws))
                        _partyWeakenedElements[t] = ws = [];
                    foreach (Wild3Element e8 in allEightElements) ws.Add(e8);
                    SyncDrifterStateToBoundEnemies(t);
                }
                else if (elem != Wild3Element.None && !IsPartyWeakenedTo(t, elem))
                {
                    if (!_partyWeakenedElements.TryGetValue(t, out HashSet<Wild3Element>? ws))
                        _partyWeakenedElements[t] = ws = [];
                    ws.Add(elem);
                    SyncDrifterStateToBoundEnemies(t);
                }
            }
        }

        // Retail even StatusBits cure mask on hit (e.g. #240 Bright Blast carrying 0x0400 Paralysis cure).
        Wild3Status cureMask = rec.CureStatusMask & ~Wild3Status.Fallen;
        if (cureMask != Wild3Status.None && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            Wild3Status curedAny = Wild3Status.None;
            foreach (int t in targets)
            {
                if (t < 0 || t >= World.Party.Count || World.Party[t].Hp <= 0) continue;
                Wild3PartyMember pm = World.Party[t];
                Wild3Status hitCured = pm.Status & cureMask;
                if (hitCured != Wild3Status.None)
                {
                    pm.Status &= ~hitCured;
                    ClearPartyStatusTracking(t, hitCured);
                    curedAny |= hitCured;
                }
            }
            LastEnemyCuredPartyStatus = curedAny;
        }

        // Apply retail status ailments (+0x14 / +0x16), gated by #44 Arcana Blocker (Kind==1), Status Wards, Status Lock, and Gear immunity.
        // SCUS_972.03 0x0015C878..0x0015C8DC, 0x00215580 (Sandcraft), & 0x00216DE0 (Lombardia): vehicle battles never inflict statuses or Fallen.
        if (inflictMask != Wild3Status.None && !IsVehicleBattle && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            ReadOnlySpan<Wild3Status> allStatuses =
            [
                Wild3Status.Poison, Wild3Status.Disease, Wild3Status.Amnesia, Wild3Status.Misery,
                Wild3Status.Sleep, Wild3Status.Paralysis, Wild3Status.Confusion, Wild3Status.Glass, Wild3Status.Bronze,
            ];
            // SCUS_972.03 0x0020B260..0x0020B2FC: BTLMON ActionSlot +0x3C gates enemy status infliction (0..100%).
            int slotStatusChance = resolvedRule is { } sr ? Math.Clamp((int)sr.StatusChancePercent, 0, 100) : 100;
            foreach (int t in targets)
            {
                if (t < 0 || t >= World.Party.Count || World.Party[t].Hp <= 0) continue;
                if (IsTargetBlockedByArcanaBlocker(t)) continue;
                if (slotStatusChance <= 0) continue;
                // SCUS_972.03 0x0020B260..0x0020B2FC: BTLMON ActionSlot +0x3C StatusChancePercent is rolled ONCE per target before all status checks.
                if (slotStatusChance < 100 && _random.Next(100) >= slotStatusChance) continue;
                if (inflictMask.HasFlag(Wild3Status.Fallen))
                {
                    Wild3PartyMember pm = World.Party[t];
                    // SCUS_972.03 0x0020B7A4..0x0020BA04: Fallen is blocked by Glass/Full-Bronze, FullGuard, Gear Fallen immunity, #59 Status Lock (+0x26F9), and Guard + #56 Status Guard;
                    // normal enemy Fallen rolls rand()%100 < target.FallenRate (0x20B98C..0x20B9C4) and falls through to remaining statuses if target survives.
                    bool fallenBlocked = IsPartyFullyBronzed(t) || pm.Status.HasFlag(Wild3Status.Glass) || _fullGuarding.Contains(t)
                        || _statusLockBuff.ContainsKey(t) || Wild3World.ResolveGear(pm.EquippedGearId).Immunity.HasFlag(Wild3Status.Fallen);
                    if (!fallenBlocked && CanStatusGuardBlock(t, pm, isFallen: true))
                    {
                        RecordPersonalSkillActivation(t, 56);
                        fallenBlocked = true;
                    }
                    if (!fallenBlocked)
                    {
                        int fallenSusc = EffectiveStatusSusceptibility(pm, Wild3Status.Fallen);
                        if (fallenSusc <= 0 || (fallenSusc < 100 && _random.Next(100) >= fallenSusc))
                        {
                            RecordStatusWardActivation(t, Wild3Status.Fallen);
                        }
                        else
                        {
                            bool hadPositiveHp = pm.Hp > 0;
                            pm.Hp = 0;
                            LastEnemyInflictedStatus |= Wild3Status.Fallen;
                            if (hadPositiveHp) PropagateInstantDeathToBoundEnemies(t);
                            ApplyPartyKoCleanup(t, pm);
                        }
                    }
                    if (pm.Hp <= 0) continue;
                }
                foreach (Wild3Status st in allStatuses)
                {
                    if (!inflictMask.HasFlag(st)) continue;
                    if (EnemyInflictStatus(enemyIndex, t, st))
                        LastEnemyInflictedStatus |= st;
                }
            }
        }

        // Retail party stat debuffs & Curse (SCUS_972.03 0x00206244..0x002062D8 & 0x0020AA80..0x0020AED8, +0x12 DebuffBits):
        // Foot/Horseback: 0x0001 ATT, 0x0002 DEF, 0x0004 MAG, 0x0008 MGR, 0x0010 EVA, 0x0020 RFX, 0x0100 AIM (#407 Thumbing) roll
        // rand()%100 < 100 - (LuckTier * 25) / 4; 0x0040 LCK (0x20AE48) and 0x0080 Curse (0x20AE98) apply unconditionally.
        // Sandcraft (0x002154AC..0x00215500): Slot 5 accepts ONLY 0x0002 (Fragile) & 0x0008 (Feeble Mind), unconditionally, for a fixed 3 turns.
        // Lombardia (0x00216C38..0x00216C58): Slot 5 is immune to all debuffs and Curse.
        ushort statDebuffs = (ushort)(rec.DebuffBits & 0x01FF);
        if (statDebuffs != 0 && !IsLombardiaBattle && actor.Alive && Outcome == Wild3BattleOutcome.Ongoing)
        {
            ushort appliedDebuffs = 0;
            if (IsSandcraftBattle)
            {
                if ((statDebuffs & 0x0002) != 0 && _partyFragile.Count == 0)
                {
                    for (int p = 0; p < World.Party.Count; p++)
                        if (World.Party[p].Hp > 0) _partyFragile[p] = 3;
                    if (_partyFragile.Count > 0) appliedDebuffs |= 0x0002;
                }
                if ((statDebuffs & 0x0008) != 0 && _partyFeebleMind.Count == 0)
                {
                    for (int p = 0; p < World.Party.Count; p++)
                        if (World.Party[p].Hp > 0) _partyFeebleMind[p] = 3;
                    if (_partyFeebleMind.Count > 0) appliedDebuffs |= 0x0008;
                }
            }
            else
            {
                foreach (int t in targets)
                {
                    if (t < 0 || t >= World.Party.Count || World.Party[t].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(t)) continue;
                    if (IsTargetBlockedByArcanaBlocker(t)) continue;
                    int debuffRate = RetailPartyStatDebuffSusceptibility(LuckTierOf(World.Party[t]));
                    bool RollStatDebuff() => debuffRate >= 100 || _random.Next(100) < debuffRate;
                    if ((statDebuffs & 0x0001) != 0 && !_partyAtkHalved.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyAtkHalved, t); _hyper.Remove(t); appliedDebuffs |= 0x0001; }
                    if ((statDebuffs & 0x0002) != 0 && !_partyFragile.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyFragile, t); _shielded.Remove(t); appliedDebuffs |= 0x0002; }
                    if ((statDebuffs & 0x0004) != 0 && !_partyMagHalved.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyMagHalved, t); _inspired.Remove(t); appliedDebuffs |= 0x0004; }
                    if ((statDebuffs & 0x0008) != 0 && !_partyFeebleMind.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyFeebleMind, t); _protected.Remove(t); appliedDebuffs |= 0x0008; }
                    if ((statDebuffs & 0x0010) != 0 && !_partyEvaHalved.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyEvaHalved, t); _turbulence.Remove(t); appliedDebuffs |= 0x0010; }
                    if ((statDebuffs & 0x0020) != 0 && !_partySlowed.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partySlowed, t); _hasted.Remove(t); appliedDebuffs |= 0x0020; }
                    if ((statDebuffs & 0x0040) != 0 && !_partyLuckDownTurns.ContainsKey(t)) { SetTimedDebuff(_partyLuckDownTurns, t); _partyLuckUpTurns.Remove(t); appliedDebuffs |= 0x0040; }
                    if ((statDebuffs & 0x0080) != 0 && !_partyCursed.ContainsKey(t)) { SetTimedDebuff(_partyCursed, t); appliedDebuffs |= 0x0080; }
                    if ((statDebuffs & 0x0100) != 0 && !_partyAimHalved.ContainsKey(t) && RollStatDebuff()) { SetTimedDebuff(_partyAimHalved, t); _partyAimUpTurns.Remove(t); appliedDebuffs |= 0x0100; }
                    SyncDrifterStateToBoundEnemies(t);
                }
            }
            LastEnemyAppliedDebuffBits = appliedDebuffs;
        }

        if (totalDamage == 0 && !LastAttackEvaded && !LastAttackBlocked && LastReflectedDamage == 0)
        {
            LastAttackEvaded = false;
            LastCounterDamage = 0;
            LastReflectedDamage = 0;
            if (!string.IsNullOrEmpty(LastEnemyActionName))
                _log.Add($"{actor.Name}: {LastEnemyActionName}");
        }

        // Enemy escape after action/steal (Flags0 & 0x10: #346 Steals and escapes., #698 Ran off with the money..., #643, #661, #705, #737, #784, #785).
        if (rec.EscapesBattle && EnemyFlee(enemyIndex))
            return totalDamage;

        if (actor.Alive && (rec.ShiftsWeaknessOrMode || LastEnemyActionId == 781))
            ApplyRetailEnemyModeShift(enemyIndex, actor, targets.Count > 0 ? targets[0] : memberIndex);
        TryActionTriggeredFormShift(enemyIndex, LastEnemyActionId, rec.Kind);
        Turn = turnBefore + 1;
        EvaluateOutcome();
        return totalDamage;
    }

    private void ApplyRetailEnemyModeShift(int enemyIndex, Wild3Enemy actor, int targetMemberIndex)
    {
        switch (LastEnemyActionId)
        {
            case 781: // Switched elemental weakness! (M#106 Black Chameleon)
            {
                Wild3Element nextWeak = (Wild3Element)((((int)actor.WeakElement) % 8) + 1);
                if (EnemyShiftWeakness(enemyIndex, nextWeak))
                    Turn--;
                break;
            }
            case 225: // Zips up. (M#349 Dario defensive shell)
                if (!actor.DefenseBoosted) actor.DefenseBoostedTurns = RetailBuffDuration(2, _buffDurationRandom);
                actor.DefenseBoosted = true;
                actor.DefenseHalved = false;
                actor.DefenseHalvedTurns = 0;
                LastEnemyAppliedBuffBits |= 0x0002;
                break;
            case 226: // Loses nerve. (M#352 Romero evasion boost, SCUS_972.03 BuffBits=0x0010)
                if (!actor.EvaBoosted) actor.EvaBoostedTurns = RetailBuffDuration(2, _buffDurationRandom);
                actor.EvaBoosted = true;
                actor.EvaHalved = false;
                actor.EvaHalvedTurns = 0;
                LastEnemyAppliedBuffBits |= 0x0010;
                break;
            case 753: // Float (M#135 Doppelganger / M#406 Moss Fungus)
                actor.Airborne = true;
                break;
            case 580: // Install Data (M#135 Doppelganger stat scan)
                if (targetMemberIndex >= 0 && targetMemberIndex < World.Party.Count)
                {
                    Wild3PartyMember scanned = World.Party[targetMemberIndex];
                    actor.MirrorDrifterStats(scanned.Attack, scanned.SpellPower, scanned.Defense, scanned.SpellDefense);
                    LastEnemyAppliedBuffBits |= 0x000F;
                }
                break;
        }
    }

    private static Wild3Status RetailStatusIdToFlag(int statusId) => statusId switch
    {
        0 => Wild3Status.Amnesia,
        1 => Wild3Status.Disease,
        2 => Wild3Status.Poison,
        3 => Wild3Status.Sleep,
        4 => Wild3Status.Misery,
        5 => Wild3Status.Paralysis,
        6 => Wild3Status.Glass,
        7 => Wild3Status.Confusion,
        8 => Wild3Status.Fallen,
        9 => Wild3Status.Bronze,
        _ => Wild3Status.None,
    };

    private static bool EnemyHasDebuff(Wild3Enemy e) =>
        e.AttackHalved || e.DefenseHalved || e.MagicHalved || e.MagicDefenseHalved || e.SpeedHalved || e.AimHalved || e.EvaHalved || e.Cursed;

    // SCUS_972.03 0x00219F20..0x00219F34: special status array covers +0x2710..+0x271F (Amnesia..Bronze & BurningAfro +0x271B), NOT Curse (+0x2708 in debuffs).
    private bool EnemyHasSpecialStatus(int enemyIndex, Wild3Enemy e) => e.Status != Wild3Status.None || _burningAfroEnemies.Contains(enemyIndex);

    // SCUS_972.03 0x00219A00..0x00219A14: buff array covers +0x26F0..+0x26FF (Hyper..Valiant, incl. ElemNull/ElemAbsorb; NOT Invisible +0x279A).
    private bool PartyMemberHasBuff(int idx) =>
        _shielded.ContainsKey(idx) || _protected.ContainsKey(idx)
        || _inspired.ContainsKey(idx) || _hasted.ContainsKey(idx) || _hyper.ContainsKey(idx) || _valiantBuff.ContainsKey(idx)
        || _reflecting.ContainsKey(idx) || _turbulence.ContainsKey(idx) || _permanence.Contains(idx) || _replaying.Contains(idx)
        || _statusLockBuff.ContainsKey(idx) || _elementNullBoostTurns.ContainsKey(idx) || _elementAbsorbBoostTurns.ContainsKey(idx)
        || (_barrierHp.TryGetValue(idx, out int bp) && bp > 0)
        || (_attachedElement.TryGetValue(idx, out Wild3Element ae) && ae != Wild3Element.None)
        || _partyAimUpTurns.ContainsKey(idx)
        || _partyLuckUpTurns.ContainsKey(idx);

    /// <summary>Builds the authoritative battle snapshot for <see cref="Wild3MonsterArchive.SelectNormalTurnSlot"/>.</summary>
    public Wild3MonsterAiContext BuildMonsterAiContext(int enemyIndex)
    {
        Wild3Enemy actor = Enemies[enemyIndex];
        int selfHpPct = Math.Clamp(actor.Hp * 100 / Math.Max(1, actor.MaxHp), 0, 100);
        int aliveAllies = 0, koAllies = 0;
        bool allyHasBuff = false, allyHasDebuff = false, allyHasSpecial = false;
        var allyHpPcts = new List<int>(Enemies.Count);
        var aliveAllyIds = new List<int>(Enemies.Count);
        for (int i = 0; i < Enemies.Count; i++)
        {
            Wild3Enemy e = Enemies[i];
            if (!e.Alive) { koAllies++; continue; }
            aliveAllies++;
            allyHpPcts.Add(Math.Clamp(e.Hp * 100 / Math.Max(1, e.MaxHp), 0, 100));
            if (e.MonsterId >= 0) aliveAllyIds.Add(e.MonsterId);
            if (e.HasAnyActiveBuff) allyHasBuff = true;
            if (EnemyHasDebuff(e)) allyHasDebuff = true;
            if (EnemyHasSpecialStatus(i, e)) allyHasSpecial = true;
        }
        int aliveParty = 0, koParty = 0, incapacitatedParty = 0;
        bool partyHasBuff = false, partyHasDebuff = false, partyHasSpecial = false;
        var partyHpPcts = new List<int>(World.Party.Count);
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            Wild3PartyMember pm = World.Party[i];
            if (pm.Hp <= 0) { koParty++; continue; }
            aliveParty++;
            // SCUS_972.03 0x0021AE70 -> 0x00152650: Cond 32 counts living party members incapacitated by Paralysis/Glass/Sleep/Bronze==5 (or System Chronos freeze).
            bool pmIncap = (pm.Status & (Wild3Status.Paralysis | Wild3Status.Glass | Wild3Status.Sleep)) != Wild3Status.None
                || IsPartyFullyBronzed(i)
                || (SystemChronosActive && i != SystemChronosCasterIndex);
            if (pmIncap) incapacitatedParty++;
            // SCUS_972.03 0x00219638/0x00219890/0x002199F0/0x00219F10/0x0021A070/0x0021A860: AI party scans skip #36 SOS Invisible (-24114/+0x279A).
            if (_invisible.Contains(i)) continue;
            partyHpPcts.Add(Math.Clamp(pm.Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(pm)), 0, 100));
            if (PartyMemberHasBuff(i)) partyHasBuff = true;
            if (PartyMemberHasDebuff(i)) partyHasDebuff = true;
            if (pm.Status != Wild3Status.None) partyHasSpecial = true;
        }
        IReadOnlyList<Wild3TurnActor> roundOrder = _activeRoundTurnOrder ?? GetTurnOrder();
        bool isFirstToAct = roundOrder.Count > 0 && !roundOrder[0].IsParty && roundOrder[0].Index == enemyIndex;
        bool isLastToAct = roundOrder.Count > 0 && !roundOrder[^1].IsParty && roundOrder[^1].Index == enemyIndex;
        bool selfHasStatus = EnemyHasSpecialStatus(enemyIndex, actor);
        return new Wild3MonsterAiContext(
            // SCUS_972.03 0x0016DA78 / 0x001560F0 / 0x001FA3A8 / 0x0021B214: 0x5BECE8 is the 1-based battle ROUND counter, not per-action Turn.
            BattleTurn: BattleRoundCount + 1,
            SelfHpPercent: selfHpPct,
            SelfMonsterId: actor.MonsterId,
            AliveAllies: aliveAllies,
            AliveParty: aliveParty,
            KoAllies: koAllies,
            KoParty: koParty,
            AllyHpPercents: allyHpPcts,
            PartyHpPercents: partyHpPcts,
            AliveAllyMonsterIds: aliveAllyIds,
            SelfHasBuff: actor.HasAnyActiveBuff,
            AllyHasBuff: allyHasBuff,
            PartyHasBuff: partyHasBuff,
            SelfHasDebuff: EnemyHasDebuff(actor),
            AllyHasDebuff: allyHasDebuff,
            PartyHasDebuff: partyHasDebuff,
            SelfHasSpecialStatus: selfHasStatus,
            AllyHasSpecialStatus: allyHasSpecial,
            PartyHasSpecialStatus: partyHasSpecial,
            // SCUS_972.03 0x0021B620..0x0021B680: Cond 27 checks enemy[+0x26FC] (ActiveBoostTurns50) || enemy[+0x26FD] (ActiveBoostTurns100).
            SelfHasStatusCondition: actor.ActiveBoostTurns50 > 0 || actor.ActiveBoostTurns100 > 0,
            // SCUS_972.03 0x0021B810..0x0021B82C: Cond 40 checks global combo-mark 0x576EA4 != -1 (set by #248/#610/#720).
            HasLastTarget: _comboMarkTargetMemberIndex >= 0,
            // SCUS_972.03 0x0021B830..0x0021B868: Cond 41 checks whether this enemy holds a stolen item (+0x2A34 != -1) or stolen Gella (+0x2A30 != -1).
            HasLastAttacker: (_enemyStolenItems.TryGetValue(enemyIndex, out List<int>? stItems) && stItems.Count > 0)
                || (_enemyStolenGella.TryGetValue(enemyIndex, out int stGella) && stGella > 0),
            BattleFlagBit0Set: BattleFlagBit0Set,
            ReadBattleCounter: GetBattleCounter,
            SelfHasBuffId: id => EnemyHasSpecificBuffId(actor, id),
            SelfHasDebuffId: id => EnemyHasSpecificDebuffId(actor, id),
            PartyHasBuffId: id =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasSpecificBuffId(i, id)) return true;
                return false;
            },
            PartyHasDebuffId: id =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasSpecificDebuffId(i, id)) return true;
                return false;
            },
            SelfHasStatusId: id =>
            {
                Wild3Status flag = RetailStatusIdToFlag(id);
                return flag != Wild3Status.None && actor.Status.HasFlag(flag);
            },
            AllyHasStatusId: id =>
            {
                Wild3Status flag = RetailStatusIdToFlag(id);
                if (flag == Wild3Status.None) return false;
                foreach (Wild3Enemy e in Enemies) if (e.Alive && e.Status.HasFlag(flag)) return true;
                return false;
            },
            PartyHasStatusId: id =>
            {
                Wild3Status flag = RetailStatusIdToFlag(id);
                if (flag == Wild3Status.None) return false;
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && World.Party[i].Status.HasFlag(flag)) return true;
                return false;
            },
            FindAllyInHpRange: (a, b) =>
            {
                int lo = Math.Min(a, b), hi = Math.Max(a, b);
                for (int i = 0; i < Enemies.Count; i++)
                {
                    if (!Enemies[i].Alive) continue;
                    int pct = Math.Clamp(Enemies[i].Hp * 100 / Math.Max(1, Enemies[i].MaxHp), 0, 100);
                    if (pct >= lo && pct <= hi) return i;
                }
                return -1;
            },
            FindPartyInHpRange: (a, b) =>
            {
                int lo = Math.Min(a, b), hi = Math.Max(a, b);
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (!IsPartyMemberOnField(i) || World.Party[i].Hp <= 0 || _invisible.Contains(i)) continue;
                    int pct = Math.Clamp(World.Party[i].Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(World.Party[i])), 0, 100);
                    if (pct >= lo && pct <= hi) return i;
                }
                return -1;
            },
            FindAllyWithBuff: () =>
            {
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && Enemies[i].HasAnyActiveBuff) return i;
                return -1;
            },
            FindAllyWithDebuff: () =>
            {
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && EnemyHasDebuff(Enemies[i])) return i;
                return -1;
            },
            FindAllyWithSpecialStatus: () =>
            {
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && EnemyHasSpecialStatus(i, Enemies[i])) return i;
                return -1;
            },
            FindAllyWithStatusId: id =>
            {
                Wild3Status flag = RetailStatusIdToFlag(id);
                if (flag == Wild3Status.None) return -1;
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && Enemies[i].Status.HasFlag(flag)) return i;
                return -1;
            },
            FindAllyByMonsterId: mid =>
            {
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && Enemies[i].MonsterId == mid) return i;
                return -1;
            },
            FindPartyWithBuff: () =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasBuff(i)) return i;
                return -1;
            },
            FindPartyWithBuffId: id =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasSpecificBuffId(i, id)) return i;
                return -1;
            },
            FindPartyWithDebuff: () =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasDebuff(i)) return i;
                return -1;
            },
            FindPartyWithDebuffId: id =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && PartyMemberHasSpecificDebuffId(i, id)) return i;
                return -1;
            },
            FindPartyWithSpecialStatus: () =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && World.Party[i].Status != Wild3Status.None) return i;
                return -1;
            },
            FindPartyWithStatusId: id =>
            {
                Wild3Status flag = RetailStatusIdToFlag(id);
                if (flag == Wild3Status.None) return -1;
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && World.Party[i].Status.HasFlag(flag)) return i;
                return -1;
            },
            FindAllyLackingBuffId: id =>
            {
                if (id is < 0 or > 14) return -1;
                for (int i = 0; i < Enemies.Count; i++)
                    if (Enemies[i].Alive && !EnemyHasSpecificBuffId(Enemies[i], id)) return i;
                return -1;
            },
            SelfLacksBuffId: id => id is >= 0 and <= 14 && !EnemyHasSpecificBuffId(actor, id),
            FindPartyWithoutStatus: () =>
            {
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && !_invisible.Contains(i) && World.Party[i].Status == Wild3Status.None) return i;
                return -1;
            },
            IncapacitatedParty: incapacitatedParty,
            IsFirstToActInRound: isFirstToAct,
            IsLastToActInRound: isLastToAct);
    }

    private bool PartyMemberHasDebuff(int idx) =>
        _partyAtkHalved.ContainsKey(idx) || _partyFragile.ContainsKey(idx)
        || _partyMagHalved.ContainsKey(idx) || _partyFeebleMind.ContainsKey(idx)
        || _partyEvaHalved.ContainsKey(idx) || _partySlowed.ContainsKey(idx)
        || _partyAimHalved.ContainsKey(idx) || _partyLuckDownTurns.ContainsKey(idx) || _partyCursed.ContainsKey(idx);

    // SCUS_972.03 0x00205718..0x002058D8, 0x00219BB4..0x00219DC0, & 0x0021A0E0..0x0021A478: exact per-combatant buff array (+0x26F0..+0x26FE, slots 0..14).
    private static bool EnemyHasSpecificBuffId(Wild3Enemy e, int buffId) => buffId switch
    {
        0 => e.Charged,
        1 => e.DefenseBoosted,
        2 => e.MagicBoosted,
        3 => e.MagicDefenseBoosted,
        4 => e.EvaBoosted,
        5 => e.SpeedBoosted,
        6 => e.AimBoosted,
        8 => e.Reflecting,
        9 => e.StatusLocked,
        12 => e.ActiveBoostTurns50 > 0,
        13 => e.ActiveBoostTurns100 > 0,
        _ => false,
    };

    // SCUS_972.03 0x0021A4A0..0x0021A730: per-combatant debuff array (-24272(at), 0..8).
    private static bool EnemyHasSpecificDebuffId(Wild3Enemy e, int debuffId) => debuffId switch
    {
        0 => e.AttackHalved,
        1 => e.DefenseHalved,
        2 => e.MagicHalved,
        3 => e.MagicDefenseHalved,
        4 => e.EvaHalved,
        5 => e.SpeedHalved,
        6 => e.AimHalved,
        8 => e.Cursed,
        _ => false,
    };

    // SCUS_972.03 0x00205718..0x002058D8, 0x00219BB4..0x00219DC0, & 0x0021A0E0..0x0021A478: exact per-combatant buff array (+0x26F0..+0x26FE, slots 0..14).
    private bool PartyMemberHasSpecificBuffId(int idx, int buffId) => buffId switch
    {
        0 => _hyper.ContainsKey(idx),
        1 => _shielded.ContainsKey(idx),
        2 => _inspired.ContainsKey(idx),
        3 => _protected.ContainsKey(idx),
        4 => _turbulence.ContainsKey(idx),
        5 => _hasted.ContainsKey(idx),
        6 => _partyAimUpTurns.ContainsKey(idx),
        7 => _partyLuckUpTurns.ContainsKey(idx),
        8 => _reflecting.ContainsKey(idx),
        9 => _statusLockBuff.ContainsKey(idx),
        10 => _permanence.Contains(idx),
        11 => _replaying.Contains(idx),
        12 => _elementNullBoostTurns.ContainsKey(idx),
        13 => _elementAbsorbBoostTurns.ContainsKey(idx),
        14 => _valiantBuff.ContainsKey(idx),
        _ => false,
    };

    private bool PartyMemberHasSpecificDebuffId(int idx, int debuffId) => debuffId switch
    {
        0 => _partyAtkHalved.ContainsKey(idx),
        1 => _partyFragile.ContainsKey(idx),
        2 => _partyMagHalved.ContainsKey(idx),
        3 => _partyFeebleMind.ContainsKey(idx),
        4 => _partyEvaHalved.ContainsKey(idx),
        5 => _partySlowed.ContainsKey(idx),
        6 => _partyAimHalved.ContainsKey(idx),
        7 => _partyLuckDownTurns.ContainsKey(idx),
        8 => _partyCursed.ContainsKey(idx),
        _ => false,
    };

    private static string ResolveEnemySlotName(Wild3Enemy enemy, int slotIndex, int actionId)
    {
        if (slotIndex >= 0 && slotIndex < enemy.Actions.Count) return enemy.Actions[slotIndex];
        for (int i = 0; i < enemy.ActionIds.Count; i++)
            if (enemy.ActionIds[i] == actionId && i < enemy.Actions.Count)
                return enemy.Actions[i];
        return enemy.Actions.Count > 0 ? enemy.Actions[0] : $"Action #{actionId}";
    }

    /// <summary>
    /// Evaluates retail monster counter-attack rules (<c>SCUS_972.03 0x0021C190..0x0021C8F0</c>) after a party action
    /// hits or misses <paramref name="enemyIndex"/>, executing the triggered counter skill without advancing <see cref="Turn"/>.
    /// </summary>
    private string ResolveRetailSkillName(int actionId, string fallback) =>
        _catalog is not null && actionId >= 0 && actionId < _catalog.SkillNames.Count && _catalog.SkillNames[actionId].Length > 0
            ? _catalog.SkillNames[actionId]
            : fallback;

    /// <summary>
    /// Retail pre-action boss cover &amp; target-redirect engine (<c>SCUS_972.03 0x00249170..0x00249FC4</c>):
    /// <c>F#47 Janus</c> (<c>#681 Oops, sorry!</c>), <c>F#66 Asgard</c> (<c>#682 Auto Defender</c>),
    /// <c>F#89 Sadas</c> (<c>#683 You ain't layin' a finger on him!</c>), and <c>F#126/127 Nega Filgaia</c> (<c>#684 Sacrifice</c>).
    /// </summary>
    private bool TryResolveBossCoverIntercept(ref int enemyIndex, bool isPhysical, int incomingActionId = -1)
    {
        // SCUS_972.03 0x002491D8 -> 0x00152650(targetSlot): the protected target itself must be alive and conscious
        // (not Sleep/Paralysis/Glass/Bronze-5), and System Chronos (0x58E340 & 0x2000) bypasses all boss cover intercepts.
        if (SystemChronosActive || enemyIndex < 0 || enemyIndex >= Enemies.Count || !IsEnemyConscious(Enemies[enemyIndex])) return false;
        if (incomingActionId >= 0 && GetActionRecord(incomingActionId) is { } rec)
        {
            // SCUS_972.03 0x002491C4..0x002491E0 & 0x0024930C..0x0024931C: Kind == 3 (Summon) and (ActionSubKind & 0x02) != 0
            // (utility/debuff/status/Analyze/Eraser/Pickpocket/Copy Ability) bypass all boss cover intercepts.
            if (rec.Kind == 3 || (rec.ActionSubKind & 0x02) != 0) return false;
        }
        int orig = enemyIndex;
        int redirected = -1;
        int actionId = -1;
        string fallbackName = "";

        switch (FormationId)
        {
            // F#47 Janus + Romero + Dario (0x002492CC..0x00249584): single-target attacks on conscious Janus (1) redirect onto living Romero (0) or Dario (2).
            case 47 when orig == 1 && Enemies.Count >= 3:
            {
                bool rAlive = Enemies[0].Alive;
                bool dAlive = Enemies[2].Alive;
                if (rAlive && dAlive) redirected = _random.Next(2) == 0 ? 0 : 2;
                else if (rAlive) redirected = 0;
                else if (dAlive) redirected = 2;
                if (redirected >= 0) { actionId = 681; fallbackName = "Oops, sorry!"; }
                break;
            }
            // F#66 Asgard + Melody (0x00249678..0x00249864): single-target attacks on conscious Melody (1) redirect onto living Asgard (0).
            case 66 when orig == 1 && Enemies.Count >= 2 && Enemies[0].Alive:
                redirected = 0;
                actionId = 682;
                fallbackName = "Auto Defender";
                break;

            // F#89 Sadas Jr. + Sadas (0x00249868..0x00249A60): single-target attacks on conscious Sadas Jr. (0) redirect onto living Sadas (1).
            case SadasFormationId when orig == 0 && Enemies.Count >= 2 && Enemies[1].Alive:
                redirected = 1;
                actionId = 683;
                fallbackName = "You ain't layin' a finger on him!";
                break;

            // F#126 Nega Filgaia + 2 Spirit Servants (0x00249BC4..0x00249C7C): Servant 0 (Kind==0 physical) skips cover on round % 3 == 0; Servant 2 (Kind!=0) skips cover on round % 4 == 0.
            case NegaFilgaiaServantsFormationId when orig == 1 && Enemies.Count >= 3:
            {
                int currentRound = BattleRoundCount + 1;
                int guardIdx = isPhysical ? 0 : 2;
                bool active = isPhysical ? (currentRound % 3) != 0 : (currentRound % 4) != 0;
                if (active && Enemies[guardIdx].Alive)
                {
                    redirected = guardIdx;
                    actionId = 684;
                    fallbackName = "Sacrifice";
                }
                break;
            }
            // F#127 Nega Filgaia + 2 Messengers (0x00249D08..0x00249F9C): Kind==0 physical attacks redirect to living Messenger 0, else Messenger 2.
            case NegaFilgaiaMessengersFormationId when orig == 1 && isPhysical && Enemies.Count >= 3:
            {
                if (Enemies[0].Alive) redirected = 0;
                else if (Enemies[2].Alive) redirected = 2;
                if (redirected >= 0) { actionId = 684; fallbackName = "Sacrifice"; }
                break;
            }
        }

        if (redirected < 0) return false;
        enemyIndex = redirected;
        LastBossInterceptActionId = actionId;
        LastBossInterceptActionName = ResolveRetailSkillName(actionId, fallbackName);
        LastBossInterceptOriginalEnemyIndex = orig;
        LastBossInterceptRedirectedEnemyIndex = redirected;
        _log.Add($"{Enemies[redirected].Name}: {LastBossInterceptActionName}!");
        return true;
    }

    /// <summary>
    /// Executes retail round-start scripted boss actions (<c>SCUS_972.03 0x00248ED0..0x00249164</c>):
    /// <c>F#85 Humbaba</c> (<c>Turn % 3 == 0</c> -&gt; <c>#438 The stench of death!</c>) and
    /// <c>F#91/92/93 Zeins</c> (<c>#446 Prepare Intercepts</c>).
    /// </summary>
    public IReadOnlyList<Wild3RoundStartBossEvent> ExecuteRoundStartBossMechanics()
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return [];
        EvaluateRetailStoryBattleTriggers(evaluateRoundTimers: true);
        if (Outcome != Wild3BattleOutcome.Ongoing) return [];
        var events = new List<Wild3RoundStartBossEvent>();
        int currentRound = BattleRoundCount + 1;
        switch (FormationId)
        {
            case HumbabaFormationId when (currentRound % 3) == 0 && Enemies.Count >= 1 && IsEnemyConscious(Enemies[0]):
            {
                string nm = ResolveRetailSkillName(438, "The stench of death!");
                events.Add(new Wild3RoundStartBossEvent(0, 438, nm));
                _log.Add($"{Enemies[0].Name}: {nm}");
                break;
            }
            case EphremZeinFormationId when Enemies.Count >= 1 && IsEnemyConscious(Enemies[0]):
            {
                string nm = ResolveRetailSkillName(446, "Prepare Intercepts");
                Enemies[0].Countering = true;
                Enemies[0].Slot1CounterDisarmed = false;
                events.Add(new Wild3RoundStartBossEvent(0, 446, nm));
                _log.Add($"{Enemies[0].Name}: {nm}");
                break;
            }
            case LuranaireZeinFormationId:
            {
                bool prepare = GetBattleCounter(0) < 2;
                string nm = ResolveRetailSkillName(446, "Prepare Intercepts");
                for (int ei = 0; ei < Enemies.Count && ei < 3; ei++)
                {
                    if (!IsEnemyConscious(Enemies[ei])) continue;
                    Enemies[ei].Countering = prepare;
                    Enemies[ei].Slot1CounterDisarmed = !prepare;
                    if (prepare) events.Add(new Wild3RoundStartBossEvent(ei, 446, nm));
                }
                if (events.Count > 0) _log.Add($"{Enemies[events[0].EnemyIndex].Name}: {nm}");
                break;
            }
            case ZavergaZeinFormationId:
            {
                bool prepare = currentRound != 4;
                string nm = ResolveRetailSkillName(446, "Prepare Intercepts");
                for (int ei = 0; ei < Enemies.Count && ei < 4; ei++)
                {
                    if (!IsEnemyConscious(Enemies[ei])) continue;
                    Enemies[ei].Countering = prepare;
                    Enemies[ei].Slot1CounterDisarmed = !prepare;
                    if (prepare) events.Add(new Wild3RoundStartBossEvent(ei, 446, nm));
                }
                if (events.Count > 0) _log.Add($"{Enemies[events[0].EnemyIndex].Name}: {nm}");
                break;
            }
        }
        return events;
    }

    private void AdvanceRetailBattleCountersAfterEnemyTurn(Wild3Enemy actor)
    {
        if (actor.MonsterId == TatzelwurmMonsterId || FormationId == TatzelwurmFormationId)
        {
            SetBattleCounter(1, LastEnemyActionId == 202 ? 0 : GetBattleCounter(1) + 1);
            _tatzelwurmPartyGuardOrBasicAttack = false;
        }
        else if (FormationId == ChameleonManFormationId)
        {
            if (LastEnemyActionId == 440)
            {
                SetBattleCounter(0, 1);
                SetBattleCounter(1, 0);
                actor.ScriptedInvulnerable = true;
                actor.TraitFlags |= Wild3MonsterTraits.PhysicalGuard;
            }
        }
        else if (actor.MonsterId is ChameleonManMonsterId or SlicksterMonsterId)
            SetBattleCounter(0, GetBattleCounter(0) == 0 ? 1 : 0);
        else if (FormationId == 71 && LastFortressRestricted)
            SetBattleCounter(0, 1);
        else if (FormationId == 78 && LastEnemyActionId == 361)
            SetBattleCounter(0, 1);
    }

    /// <summary>
    /// Executes retail end-of-round monster mechanics (<c>SCUS_972.03 0x0024A140..0x0024A250</c>):
    /// <list type="bullet">
    /// <item>Data-driven <see cref="Wild3MonsterAiCondition.DeathOrScripted"/> non-counter self-regeneration
    /// (<c>#133 Troll</c> / <c>#134 Hyperion</c> <c>#556 Restoration</c>, <c>#369 Afro</c> <c>#352 Healing Factor</c>).</item>
    /// <item><c>Nega Filgaia</c> (<c>#377</c>/<c>#378</c>) per-member <c>BattleCounter[0..7]</c> retaliation with
    /// <c>#505 Count Counter</c> (<c>SF = 31</c>).</item>
    /// </list>
    /// </summary>
    public IReadOnlyList<Wild3EndOfRoundMonsterEvent> ExecuteEndOfRoundMonsterMechanics()
    {
        LastSurroundedReinforcementsArrived = false;
        if (Outcome != Wild3BattleOutcome.Ongoing) return [];
        var events = new List<Wild3EndOfRoundMonsterEvent>();
        int savedTurn = Turn;
        // SCUS_972.03 0x00249FE0..0x0024A028: System Chronos (0x58E340 & 0x2000) skips all 0x00249FE0 EOR monster actions
        // (F#75 Balazs shell lower, F#121 #508 core exposure, Troll/Hyperion/Afro regen, and F#119 Count Counter).
        if (!SystemChronosActive)
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            if (Outcome != Wild3BattleOutcome.Ongoing) break;
            Wild3Enemy enemy = Enemies[ei];
            if (!enemy.Alive || enemy.Asleep
                || (enemy.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None || enemy.IsFullyBronzed)
                continue;

            // 1. End-of-round regeneration from BTLMON.BIN DeathOrScripted non-counter heal rules (Troll/Hyperion #556, Afro/Todd #352).
            // Exclude Humpty (#127), whose DeathOrScripted #436 Critical Heal is invoked by F#311 (0x00248A8C) to heal Dumpty.
            if (enemy.MonsterId != HumptyMonsterId && enemy.Hp < enemy.MaxHp && !enemy.Status.HasFlag(Wild3Status.Disease) && enemy.AiRules.Count > 0)
            {
                foreach (Wild3MonsterAiRule rule in enemy.AiRules)
                {
                    if (rule.Condition != Wild3MonsterAiCondition.DeathOrScripted
                        || rule.CounterChance != 0
                        || rule.ActionId <= 0)
                        continue;
                    if (GetActionRecord(rule.ActionId) is not { } rec
                        || (!rec.IsHeal && rec.SpecialFormula is not (10 or 14 or 17 or 28 or 29)))
                        continue;
                    ClearLastEnemyTurnEffects();
                    LastEnemyActionId = rule.ActionId;
                    LastEnemyActionName = ResolveEnemySlotName(enemy, rule.SlotIndex, rule.ActionId);
                    ExecuteRetailEnemyAction(ei, 0, rec);
                    Turn = savedTurn;
                    if (LastEnemyHealedHp > 0)
                        events.Add(new Wild3EndOfRoundMonsterEvent(ei, -1, rule.ActionId, LastEnemyActionName, 0, LastEnemyHealedHp));
                    break;
                }
            }

            // 2. Nega Filgaia (#377/#378, 0x0024A1B4..0x0024A220): per-party-member BattleCounter[0..7] -> #505 Count Counter (SF=31).
            if (enemy.MonsterId is NegaFilgaiaHalfAMonsterId or NegaFilgaiaHalfBMonsterId)
            {
                int baseSlot = (enemy.MonsterId - NegaFilgaiaHalfAMonsterId) * 4;
                Wild3ActionRecord ccRec = GetActionRecord(505)
                    ?? new Wild3ActionRecord(0, 0, 0, 2, 0x01, 0x00, 0, 0, SpecialFormula: 31, TargetScope: 1);
                string ccName = _catalog is { SkillNames.Count: > 505 } && _catalog.SkillNames[505].Length > 0
                    ? _catalog.SkillNames[505] : "Count Counter";
                int savedHits = enemy.HitsTakenCount;
                try
                {
                    for (int m = 0; m < World.Party.Count && m < 4; m++)
                    {
                        int hits = GetBattleCounter(baseSlot + m);
                        if (hits <= 0) continue;
                        SetBattleCounter(baseSlot + m, 0);
                        if (World.Party[m].Hp <= 0 || Outcome != Wild3BattleOutcome.Ongoing) continue;
                        ClearLastEnemyTurnEffects();
                        enemy.HitsTakenCount = hits;
                        LastEnemyActionId = 505;
                        LastEnemyActionName = ccName;
                        int dmg = ExecuteRetailEnemyAction(ei, m, ccRec);
                        Turn = savedTurn;
                        events.Add(new Wild3EndOfRoundMonsterEvent(ei, m, 505, ccName, dmg, 0));
                    }
                }
                finally
                {
                    enemy.HitsTakenCount = savedHits;
                }
            }
        }
        // SCUS_972.03 0x00155E34..0x00155E3C: clear round-scoped combo-mark target (0x576EA4 = -1) at end of round.
        _comboMarkTargetMemberIndex = -1;
        // SCUS_972.03 0x001560DC..0x00156100 & 0x00156334..0x00156384: System Chronos (0x58E340 & 0x2000) freezes
        // BattleTurn (0x5BECE8), Surrounded Turn-4 reinforcements (0x1561F8), and 0x24A360 end-of-round boss timers.
        if (SystemChronosActive)
            return events;
        // 3. Advance BattleTurn (0x5BECE8) and check retail Surrounded Turn-4 comrades rescue (0x001561F8..0x00156274 -> 0x0014E5F0 -> 0x00195A34).
        BattleRoundCount++;
        World.LastBattleRoundCount = BattleRoundCount;
        if (Outcome == Wild3BattleOutcome.Ongoing && IsSurroundedSoloBattle && BattleRoundCount >= 3)
        {
            int soloVictim = SurroundedVictimIndex;
            SurroundedVictimIndex = -1;
            SurroundedReinforcementsArrived = true;
            LastSurroundedReinforcementsArrived = true;
            // SCUS_972.03 0x00195B8C -> 0x0016F690: initialize arriving comrades onto the battlefield (FP = Level, clamped HP).
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (pi == soloVictim || !World.IsPartyMemberInActiveSlots(pi)) continue;
                Wild3PartyMember comrade = World.Party[pi];
                int effMax = EffectiveBattleMaxHp(comrade);
                if (comrade.Hp > effMax) comrade.Hp = effMax;
                comrade.Fp = Math.Clamp(comrade.Level, 1, 100);
            }
            RefreshPartySosGuardStates();
            _log.Add("Your comrades come to the rescue!");
        }
        // 4. Retail end-of-round boss & monster state transitions (SCUS_972.03 0x0024A05C & 0x0024A360..0x0024A930).
        if (Outcome == Wild3BattleOutcome.Ongoing)
        {
            switch (FormationId)
            {
                // F#59 Mono-eye Titan / F#60 Hecto-eye Titan (0x0024A40C): ATT & MAG ramp x1.10 every round.
                case MonoEyeTitanFormationId or HectoEyeTitanFormationId when Enemies.Count >= 1 && Enemies[0].Alive:
                    Enemies[0].ScaleTitanAttackAndMagic();
                    events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "ATT & MAG increased!", 0, 0));
                    break;

                // F#61 / F#66 Asgard (0x0024A494..0x0024A524): High-Power Barrier checks BattleCounter[1] != 0,
                // increments c1 (1 -> 2 -> 3), and when c1 == 3 resets c1 = 0 and restores saved DEF/MGR from c2..c3.
                case AsgardSoloFormationId or AsgardMelodyFormationId when Enemies.Count >= 1 && Enemies[0].Alive && GetBattleCounter(1) != 0:
                {
                    int c1 = GetBattleCounter(1) + 1;
                    SetBattleCounter(1, c1);
                    if (c1 >= 3)
                    {
                        SetBattleCounter(1, 0);
                        int savedDef = GetBattleCounter(2);
                        int savedMgr = GetBattleCounter(3);
                        if (Enemies[0].Forms.Count >= 2 && Enemies[0].CurrentFormIndex != 0)
                            Enemies[0].TransformToForm(0, _catalog, refillHp: false);
                        if (savedDef > 0 || savedMgr > 0)
                            Enemies[0].SetBaseStats(defense: savedDef > 0 ? savedDef : null, magicDefense: savedMgr > 0 ? savedMgr : null);
                        Enemies[0].DefenseBoosted = false;
                        Enemies[0].MagicDefenseBoosted = false;
                        events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Barrier dissipated!", 0, 0));
                    }
                    break;
                }

                // F#75 Balazs (SCUS_972.03 0x0024A08C..0x0024A0CC, inside 0x00249FE0 gated by !SystemChronosActive): clears PhysicalImmune & MagicImmune at round end.
                case 75 when !SystemChronosActive && Enemies.Count >= 1 && Enemies[0].Alive && (Enemies[0].IsPhysicalImmune || Enemies[0].IsMagicImmune):
                    Enemies[0].TraitFlags &= ~(Wild3MonsterTraits.PhysicalImmune | Wild3MonsterTraits.MagicImmune);
                    events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Shell lowered!", 0, 0));
                    break;

                // F#81 Buer (0x0024A528): clears BattleCounter[0] and reverts to Form 0.
                case BuerFormationId when Enemies.Count >= 1 && Enemies[0].Alive && GetBattleCounter(0) == 1:
                    SetBattleCounter(0, 0);
                    if (Enemies[0].Forms.Count >= 2 && Enemies[0].CurrentFormIndex != 0)
                    {
                        if (Enemies[0].TransformToForm(0, _catalog, refillHp: false))
                        {
                            LastTransformedEnemyIndex = 0;
                            LastTransformedFormIndex = 0;
                        }
                    }
                    break;

                // F#86 Chameleon Man (0x0024A580..0x0024A604): after 2 rounds of stealth, clears invulnerability (bit 0x04) & reverts Form 0.
                case ChameleonManFormationId when Enemies.Count >= 1 && Enemies[0].Alive && GetBattleCounter(0) == 1:
                {
                    int c1 = GetBattleCounter(1) + 1;
                    SetBattleCounter(1, c1);
                    if (c1 >= 2)
                    {
                        SetBattleCounter(0, 0);
                        SetBattleCounter(1, 0);
                        Enemies[0].ScriptedInvulnerable = false;
                        Enemies[0].TraitFlags &= ~Wild3MonsterTraits.PhysicalGuard;
                        if (Enemies[0].Forms.Count >= 2 && Enemies[0].CurrentFormIndex != 0)
                            Enemies[0].TransformToForm(0, _catalog, refillHp: false);
                        events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Camouflage faded!", 0, 0));
                    }
                    break;
                }

                // F#88 Lombardia (0x0024A608..0x0024A6AC): BattleRoundCount % 9 == 7 flies airborne (0x2000); % 9 == 1 (round > 1) lands.
                case LombardiaFormationId when Enemies.Count >= 1 && Enemies[0].Alive:
                {
                    int mod = BattleRoundCount % 9;
                    if (mod == 7)
                    {
                        Enemies[0].Airborne = true;
                        events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Soared out of reach!", 0, 0));
                    }
                    else if (mod == 1 && BattleRoundCount > 1)
                    {
                        Enemies[0].Airborne = false;
                        events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Returned to battle!", 0, 0));
                    }
                    break;
                }

                // F#98 Ose (0x0024A6B0): counts down BattleCounter[1] and reverts to Form 0 when 0.
                case OseFormationId when Enemies.Count >= 1 && Enemies[0].Alive && GetBattleCounter(0) == 1:
                {
                    int rem = GetBattleCounter(1) - 1;
                    SetBattleCounter(1, Math.Max(0, rem));
                    if (rem <= 0)
                    {
                        SetBattleCounter(0, 0);
                        if (Enemies[0].Forms.Count >= 2 && Enemies[0].CurrentFormIndex != 0)
                        {
                            if (Enemies[0].TransformToForm(0, _catalog, refillHp: false))
                            {
                                LastTransformedEnemyIndex = 0;
                                LastTransformedFormIndex = 0;
                            }
                        }
                    }
                    break;
                }

                // F#119 Nega Filgaia split halves (0x0024A730): reset BattleCounter[0..7] at round end.
                case NegaFilgaiaHalvesFormationId:
                    for (int ci = 0; ci < 8; ci++) SetBattleCounter(ci, 0);
                    break;

                // F#121 Nega Filgaia (#380, 0x0024A05C..0x0024A088 + 0x00246E30..0x00246E78, gated by !SystemChronosActive):
                // end-of-round #508 "The core is exposed!" shifts Enemy 0 to Form 1 preserving HP.
                case NegaFilgaiaCoreFormationId when !SystemChronosActive && Enemies.Count >= 1 && Enemies[0].Alive && Enemies[0].MonsterId == NegaFilgaiaCoreMonsterId:
                    if (Enemies[0].Forms.Count >= 2 && Enemies[0].CurrentFormIndex != 1
                        && Enemies[0].TransformToForm(1, _catalog, refillHp: false))
                    {
                        LastTransformedEnemyIndex = 0;
                        LastTransformedFormIndex = 1;
                    }
                    events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, NegaFilgaiaCoreExposedActionId, ResolveRetailSkillName(NegaFilgaiaCoreExposedActionId, "The core is exposed!"), 0, 0));
                    break;

                // F#1101 Siegfried (0x0024A770..0x0024A79C): end of round 4 clears scripted invulnerability & PhysicalGuard (bit 0x04).
                case SiegfriedStoryFormationId when BattleRoundCount == 4 && Enemies.Count >= 1 && Enemies[0].Alive:
                    Enemies[0].ScriptedInvulnerable = false;
                    Enemies[0].TraitFlags &= ~Wild3MonsterTraits.PhysicalGuard;
                    events.Add(new Wild3EndOfRoundMonsterEvent(0, -1, -1, "Barrier broken!", 0, 0));
                    break;
            }

            // Universal monster end-of-round rules (0x0024A7A4..0x0024A904): Virsago (#44) clears EVA stance; Decarabia (#199) & Dantalion (#200) flip Form 0 <-> 1.
            for (int ei = 0; ei < Enemies.Count; ei++)
            {
                Wild3Enemy e = Enemies[ei];
                if (!IsEnemyConscious(e)) continue;
                if (e.MonsterId == VirsagoMonsterId)
                    e.EyeForAnEyeArmed = false;
                else if (e.MonsterId is DecarabiaMonsterId or DantalionMonsterId && e.Forms.Count >= 2)
                {
                    int nextForm = e.CurrentFormIndex ^ 1;
                    if (e.TransformToForm(nextForm, _catalog, refillHp: false))
                    {
                        LastTransformedEnemyIndex = ei;
                        LastTransformedFormIndex = nextForm;
                        _log.Add($"{e.Name} shifts to Form {nextForm + 1}!");
                    }
                }
            }
        }
        return events;
    }

    /// <summary>
    /// Retail enemy-to-party boss damage modifiers (<c>SCUS_972.03 0x00245370..0x00246CF0</c>):
    /// <c>F#32</c> Train &amp; <c>F#58</c> <c>#255</c> non-lethal party clamps, <c>F#74/76/90/100</c> Leehalt damage echo,
    /// <c>F#69/87</c> Schrodinger's Family &amp; <c>F#92/93</c> Zein ally-death multipliers, <c>F#104</c> Hydra Fire enrage, and <c>F#165</c> Bamulvris.
    /// </summary>
    private int ApplyBossEnemyDamageModifiers(int enemyIndex, Wild3PartyMember target, int damage)
    {
        // SCUS_972.03 0x00216AC8..0x00216B40: F#82 Balal Quo Naga #236 Current Spark overrides Sandcraft damage to exact Slot 5 VehicleHp.
        if (IsSandcraftBattle && FormationId == 82 && LastEnemyActionId == 236 && VehicleHp > 0)
            return VehicleHp;
        // F#74/76/90/100 Leehalt Slot 0 echo (0x00246254/0x00246680/0x00246A9C): overwrites damage even when base damage is 0.
        if (FormationId is 74 or 76 or 90 or 100 && enemyIndex == 0 && _lastEnemySlotIndex == 0 && GetBattleCounter(1) > 0)
            damage = GetBattleCounter(1);
        // F#75 Balazs (SCUS_972.03 0x0024626C..0x002462DC): when Balazs (attacker slot 4 = Enemy 0) executes AI Slot 1
        // (#423 Outer World), raises PhysicalImmune (0x08) | MagicImmune (0x02) until end of round (0x0024A08C).
        if (FormationId == 75 && enemyIndex == 0 && _lastEnemySlotIndex == 1
            && Enemies.Count > 0 && Enemies[0].Alive
            && (!Enemies[0].IsPhysicalImmune || !Enemies[0].IsMagicImmune))
        {
            Enemies[0].TraitFlags |= Wild3MonsterTraits.PhysicalImmune | Wild3MonsterTraits.MagicImmune;
            RecordBossGimmick(0, $"{Enemies[0].Name} raised an impenetrable shell!");
        }
        if (damage <= 0) return damage;
        switch (FormationId)
        {
            case 69 or 87 when GetBattleCounter(1) > 0 && LastEnemyActionId != 417:
                damage = damage * (2 + GetBattleCounter(1)) / 2;
                break;
            case 92 when GetBattleCounter(0) > 0:
                damage = damage * (2 + GetBattleCounter(0)) / 2;
                break;
            case ZavergaZeinFormationId when GetBattleCounter(0) >= 2:
                damage = GetBattleCounter(0) switch { 2 => damage * 4, 3 => damage * 9, _ => damage * 16 };
                break;
            case 104 when enemyIndex == 0 && GetBattleCounter(0) > 0:
                damage = damage * (2 + GetBattleCounter(0)) / 2;
                break;
            case 165 when enemyIndex == 0:
                if (_lastEnemySlotIndex == 0 && GetBattleCounter(1) > 0) damage = damage * (2 + GetBattleCounter(1)) / 2;
                else if (_lastEnemySlotIndex == 1 && GetBattleCounter(2) > 0) damage = damage * (2 + GetBattleCounter(2)) / 2;
                break;
        }
        // F#32 Opening Train (0x002455DC) & F#58 Janus #255 Ultranegative Rainbow (0x00245C80): non-lethal to living Drifters.
        if (((FormationId == 32 && World.ScriptRegisters[45] == 0) || (FormationId == 58 && LastEnemyActionId == 255)) && target.Hp > 1 && damage >= target.Hp)
            damage = target.Hp - 1;
        return damage;
    }

    private int TryTriggerEnemyCounter(int enemyIndex, int attackerMemberIndex, int incomingCategory, Wild3Element element, int incomingActionId, bool hitLanded)
    {
        if (_inEnemyCounter || Outcome != Wild3BattleOutcome.Ongoing) return 0;
        // SCUS_972.03 0x0021C220..0x0021C238: damage <= 0 (evaded/nullified/0-dmg) skips ALL enemy counters except F#71 Asgard.
        if (!hitLanded && FormationId != 71) return 0;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3Enemy enemy = Enemies[enemyIndex];
        // SCUS_972.03 0x0021C30C..0x0021C3BC: Sleep (+4051), Paralysis (+4053), Confusion (+4054), Glass (+4055), Bronze stage 5 (+4057),
        // and #17 System Chronos (0x58E340 & 0x2000 -> 0x21C3B8) block all monster counters.
        if (SystemChronosActive || !enemy.Alive || enemy.Asleep || (enemy.Status & (Wild3Status.Paralysis | Wild3Status.Confusion | Wild3Status.Glass)) != Wild3Status.None || enemy.IsFullyBronzed || Actions.Count == 0) return 0;
        if (attackerMemberIndex < 0 || attackerMemberIndex >= World.Party.Count || World.Party[attackerMemberIndex].Hp <= 0) return 0;

        // SCUS_972.03 0x0021CC60..0x0021CE74: Final Boss M#389 Nega Filgaia immediately counters any elemental hit
        // with the matching Elemental Orb Formation (#552 Vanda, #551 Krukmer, #550 Matricaria, #549 Oricoflagamus).
        int forcedActionId = -1;
        int forcedSlotIndex = -1;
        int counterActorIndex = enemyIndex;
        // SCUS_972.03 0x0021CC60..0x0021CE74: M#389 Nega Filgaia counters elemental Weakness hits (0x21CC84) starting Round 5+ (0x21CE60: slti $1, $3, 5).
        if (enemy.MonsterId == NegaFilgaiaFinalMonsterId
            && element != Wild3Element.None
            && enemy.AffinityOf(element) == Wild3Affinity.Weak
            && BattleRoundCount + 1 >= 5)
        {
            (forcedActionId, forcedSlotIndex) = element switch
            {
                Wild3Element.Fire or Wild3Element.Wind => (552, 5),
                Wild3Element.Thunder or Wild3Element.Light => (551, 4),
                Wild3Element.Ice or Wild3Element.Earth => (550, 3),
                Wild3Element.Water or Wild3Element.Dark => (549, 2),
                _ => (-1, -1),
            };
        }
        // SCUS_972.03 0x00248030..0x00248054: M#44 Virsago armed by #500 Eye for an Eye counters physical hits 100% with Slot 2 #644 Counter Drill Arm.
        else if (enemy.MonsterId == VirsagoMonsterId && enemy.EyeForAnEyeArmed && incomingCategory == 0 && hitLanded)
        {
            int vIdx = FindRuleIndexByRetailSlot(enemy, 2);
            forcedActionId = vIdx >= 0 && vIdx < enemy.AiRules.Count ? enemy.AiRules[vIdx].ActionId : 644;
            forcedSlotIndex = 2;
        }

        Wild3ActionRecord rec;
        int counterActionId;
        int counterSlotIndex;
        if (forcedActionId > 0 && GetActionRecord(forcedActionId) is { } forcedRec)
        {
            counterActionId = forcedActionId;
            counterSlotIndex = forcedSlotIndex;
            rec = forcedRec;
        }
        else
        {
            if (enemy.AiRules.Count == 0) return 0;
            // SCUS_972.03 0x002145D8 -> 0x0021C4F8 / 0x0021C898: a2 (670(sp)) carries elemental affinity result (1 == Weak).
            bool wasWeaknessHit = element != Wild3Element.None && enemy.AffinityOf(element) == Wild3Affinity.Weak;
            IReadOnlyList<Wild3MonsterAiRule> evalRules = enemy.AiRules;
            if (enemy.Slot1CounterDisarmed)
            {
                var filtered = new List<Wild3MonsterAiRule>(enemy.AiRules.Count);
                for (int ri = 0; ri < enemy.AiRules.Count; ri++)
                {
                    Wild3MonsterAiRule r = enemy.AiRules[ri];
                    filtered.Add(r.SlotIndex == 1 ? r with { CounterChance = 0 } : r);
                }
                evalRules = filtered;
            }
            int ruleIdx = Wild3MonsterArchive.SelectCounterSlot(
                evalRules,
                incomingCategory,
                (byte)ElementBitsOf(element),
                incomingActionId,
                hitLanded,
                // SCUS_972.03 0x0021C7FC..0x0021C858: CounterKind 70 checks enemy[+0x26FC] (ActiveBoostTurns50) || enemy[+0x26FD] (ActiveBoostTurns100).
                enemy.ActiveBoostTurns50 > 0 || enemy.ActiveBoostTurns100 > 0,
                _random.Next,
                incomingWasWeaknessHit: wasWeaknessHit);
            if (ruleIdx < 0 || ruleIdx >= evalRules.Count) return 0;
            Wild3MonsterAiRule rule = evalRules[ruleIdx];
            counterActionId = rule.ActionId;
            counterSlotIndex = rule.SlotIndex;

            // SCUS_972.03 0x0021CA08..0x0021CB24: F#46 Romero (0) / Dario (2) slot-2 counter redirects to conscious Janus (1) slot 1,
            // or cancels the counter entirely (0x21CB20: sh zero, 24758) when Janus is KO'd/incapacitated.
            if (FormationId == 46 && enemyIndex is 0 or 2 && counterSlotIndex == 2)
            {
                if (Enemies.Count < 3 || !IsEnemyConscious(Enemies[1])) return 0;
                counterActorIndex = 1;
                Wild3Enemy janus = Enemies[1];
                int jIdx = FindRuleIndexByRetailSlot(janus, 1);
                if (jIdx >= 0 && jIdx < janus.AiRules.Count) { counterActionId = janus.AiRules[jIdx].ActionId; counterSlotIndex = 1; }
            }
            // SCUS_972.03 0x0021CB28..0x0021CC5C: F#48 / F#62 Schrodinger's Family slots 0/1 slot-2 counter redirects to conscious slot 2,
            // or cancels the counter entirely (0x21CC58: sh zero, 24758) when slot 2 is KO'd/incapacitated.
            else if (FormationId is 48 or 62 && enemyIndex is 0 or 1 && counterSlotIndex == 2)
            {
                if (Enemies.Count < 3 || !IsEnemyConscious(Enemies[2])) return 0;
                counterActorIndex = 2;
                Wild3Enemy leader = Enemies[2];
                int lIdx = FindRuleIndexByRetailSlot(leader, 2);
                if (lIdx >= 0 && lIdx < leader.AiRules.Count) { counterActionId = leader.AiRules[lIdx].ActionId; counterSlotIndex = 2; }
            }
            if (GetActionRecord(counterActionId) is not { } ruleRec) return 0;
            rec = ruleRec;
        }

        Wild3Enemy counterActor = Enemies[counterActorIndex];
        _inEnemyCounter = true;
        int savedTurn = Turn;
        int savedActionId = LastEnemyActionId;
        string savedActionName = LastEnemyActionName;
        int savedSlotIndex = _lastEnemySlotIndex;
        try
        {
            string counterName = ResolveEnemySlotName(counterActor, counterSlotIndex, counterActionId);
            LastEnemyActionId = counterActionId;
            LastEnemyActionName = counterName;
            _lastEnemySlotIndex = counterSlotIndex;
            counterActor.LastTargetMemberIndex = attackerMemberIndex;
            int dmg = ExecuteRetailEnemyAction(counterActorIndex, attackerMemberIndex, rec);
            Turn = savedTurn;
            LastEnemyCounterActionId = counterActionId;
            LastEnemyCounterActionName = counterName;
            LastEnemyCounterDamage = dmg;
            LastEnemyCounterEnemyIndex = counterActorIndex;
            LastEnemyCounterTargetIndex = attackerMemberIndex;
            _log.Add($"{counterActor.Name} counters with {counterName}!");
            return dmg;
        }
        finally
        {
            LastEnemyActionId = savedActionId;
            LastEnemyActionName = savedActionName;
            _lastEnemySlotIndex = savedSlotIndex;
            _inEnemyCounter = false;
        }
    }

    /// <summary>
    /// Enemy AI turn: when retail <see cref="Wild3Enemy.AiRules"/> and <see cref="Actions"/> are loaded, evaluates the
    /// 47-condition priority rule engine (<c>SCUS_972.03 0x0021B120..0x0021BA28</c>) with unconditional random-pool
    /// fallback (excluding <c>CounterOnly</c>/<c>DeathOrScripted</c> slots). Falls back to uniform <see cref="Wild3Enemy.ActionIds"/>
    /// or stat-driven AI when no sub-block 8 rules or retail action table are attached.
    /// </summary>
    /// <summary>
    /// Applies retail end-of-round hazard damage (<c>SCUS_972.03 0x00205550..0x00205714</c>) to <paramref name="enemyIndex"/>:
    /// single non-stacking lethal tick taking <c>Poison (MaxHP/5+1)</c> over <c>Burning Afro 0x271B (MaxHP/20+1)</c>.
    /// </summary>
    public int ApplyEnemyEndOfTurnStatus(int enemyIndex)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3Enemy e = Enemies[enemyIndex];
        if (!e.Alive) return 0;
        bool hasPoison = e.Status.HasFlag(Wild3Status.Poison);
        bool burningAfro = _burningAfroEnemies.Contains(enemyIndex);
        int tick = RetailEndOfRoundHazardDamage(e.MaxHp, hasPoison, contaminatedCrust: false, burningAfro);
        if (tick <= 0) return 0;
        int before = e.Hp;
        e.Hp = Math.Max(0, e.Hp - tick);
        int dealt = before - e.Hp;
        // SCUS_972.03 0x002055B8..0x002055CC & 0x00205B2C: Poison tick sets $fp=1 (0x401E) only when Burning Afro (0x271B) is not active.
        if (dealt > 0 && !burningAfro) LastPoisonTicked = true;
        if (!e.Alive && Outcome == Wild3BattleOutcome.Ongoing) EvaluateOutcome();
        return dealt;
    }

    /// <summary>Executes retail action <paramref name="actionId"/> (<c>SCUS_972.03 0x00468950</c>) for <paramref name="enemyIndex"/> against <paramref name="memberIndex"/>.</summary>
    public int ExecuteEnemyAction(int enemyIndex, int memberIndex, int actionId)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3Enemy actor = Enemies[enemyIndex];
        if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) return 0;
        ClearLastEnemyTurnEffects();
        _lastEnemySlotIndex = -1;
        for (int ri = 0; ri < actor.AiRules.Count; ri++)
        {
            if (actor.AiRules[ri].ActionId == actionId)
            {
                _lastEnemySlotIndex = actor.AiRules[ri].SlotIndex;
                break;
            }
        }
        LastEnemyActionId = actionId;
        LastEnemyActionName = _catalog is not null && actionId >= 0 && actionId < _catalog.SkillNames.Count
            ? _catalog.SkillNames[actionId]
            : (actor.Actions.Count > 0 ? actor.Actions[0] : "");
        return GetActionRecord(actionId) is { } rec
            ? ExecuteRetailEnemyAction(enemyIndex, memberIndex, rec)
            : EnemyAttack(enemyIndex, memberIndex);
    }

    private static bool IsEnemyConscious(Wild3Enemy e) =>
        e.Alive && !e.Asleep && (e.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) == Wild3Status.None && !e.IsFullyBronzed;

    private bool IsPartyMemberConscious(int idx) =>
        idx >= 0 && idx < World.Party.Count && World.Party[idx].Hp > 0
        && (World.Party[idx].Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass | Wild3Status.Fallen)) == Wild3Status.None && !IsPartyFullyBronzed(idx);

    private static int FindRuleIndexByRetailSlot(Wild3Enemy actor, int retailSlot)
    {
        for (int i = 0; i < actor.AiRules.Count; i++)
            if (actor.AiRules[i].SlotIndex == retailSlot && actor.AiRules[i].ActionId > 0)
                return i;
        return retailSlot >= 0 && retailSlot < actor.AiRules.Count && actor.AiRules[retailSlot].ActionId > 0
            ? retailSlot : -1;
    }

    private int CountLivingEnemies()
    {
        int n = 0;
        for (int i = 0; i < Enemies.Count; i++)
            if (Enemies[i].Alive) n++;
        return n;
    }

    /// <summary>
    /// Retail post-AI-selection boss and monster override engine (<c>SCUS_972.03 0x002480A0..0x00248DEC</c>), invoked
    /// immediately after <see cref="Wild3MonsterArchive.SelectNormalTurnSlot"/>.
    /// </summary>
    private int ApplyPostAiSelectBossOverride(int enemyIndex, int selectedRuleIdx, out int allyEnemyTargetOverride)
    {
        allyEnemyTargetOverride = -1;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return selectedRuleIdx;
        Wild3Enemy actor = Enemies[enemyIndex];
        if (actor.AiRules.Count == 0) return selectedRuleIdx;
        int currentSlot = selectedRuleIdx >= 0 && selectedRuleIdx < actor.AiRules.Count
            ? actor.AiRules[selectedRuleIdx].SlotIndex : -1;
        int hpPct = (int)((long)actor.Hp * 100 / Math.Max(1, actor.MaxHp));

        int OverrideSlot(int retailSlot)
        {
            int mapped = FindRuleIndexByRetailSlot(actor, retailSlot);
            return mapped >= 0 ? mapped : selectedRuleIdx;
        }

        // 1. Formation-specific retail boss AI overrides (SCUS_972.03 0x002480E4..0x00248B14).
        switch (FormationId)
        {
            // F#34 Tatzelwurm (0x002481DC..0x0024826C): post-tutorial (c0 == 1) after taking damage (c2 != 0),
            // if a party member Guarded or used normal Attack/Shoot on slot 4, force Slot 0 (#202 Recovery).
            case TatzelwurmFormationId when GetBattleCounter(0) == 1 && GetBattleCounter(2) != 0 && _tatzelwurmPartyGuardOrBasicAttack:
                return OverrideSlot(0);

            // F#46 / F#47 Janus, Romero, Dario (0x00248274 / 0x00248314): Trinity (slot 2) requires both Romero & Dario conscious.
            case 46 when enemyIndex == 1 && currentSlot == 2:
                if (Enemies.Count < 3 || !IsEnemyConscious(Enemies[0]) || !IsEnemyConscious(Enemies[2]))
                    return OverrideSlot(3);
                break;
            case 47 when enemyIndex == 1 && currentSlot == 2:
                if (Enemies.Count < 3 || !IsEnemyConscious(Enemies[0]) || !IsEnemyConscious(Enemies[2]))
                    return OverrideSlot(1);
                break;

            // F#48/62/69/87 Schrodinger's Family (0x002483B4): Alfred/Timid Boy combo slot 1 requires Shady/Cat (slot 3) conscious.
            case 48 or 62 or 69 or 87 when enemyIndex == 1 && currentSlot == 1:
                if (Enemies.Count < 4 || !IsEnemyConscious(Enemies[3]))
                    return OverrideSlot(0);
                break;

            // F#50 Demon Janus (0x00248418): Rising Nova (slot 2) chance rises as HP drops (rand % 100 > hpPct).
            case 50:
                if (_random.Next(100) > hpPct)
                    return OverrideSlot(2);
                break;

            // F#51 Robed Woman (0x00248478): checks Slot 2 (0x593D80, Party[2] Clive) — locks onto slot 0 while Party[2] is conscious.
            case 51:
                if (IsPartyMemberConscious(2))
                    return OverrideSlot(0);
                break;

            // F#54 King of Angolmois (0x002484BC): below 75% HP, redirects slot 2 (#368 The Seventh Moon) to slot 0 or 1.
            case 54 when currentSlot == 2 && hpPct < 75:
                return OverrideSlot(_random.Next(2));

            // F#61 Asgard (0x00248530): BattleCounter[1] != 0 -> Optimize Data (slot 2).
            case 61 when GetBattleCounter(1) != 0:
                return OverrideSlot(2);

            // F#66 Asgard + Melody (0x00248544): BattleCounter[0] != 0 on Asgard (index 0) -> Wide Barrier (slot 4).
            case 66 when enemyIndex == 0 && GetBattleCounter(0) != 0:
                return OverrideSlot(4);

            // F#67 Ring Keeper (0x00248568): when a field zone is already active, redirect away from Anti-Arcana Zone to slot 0 or 1.
            case 67 when BattleFlagBit0Set:
                return OverrideSlot(_random.Next(2));

            // F#71 Asgard + Janus (0x002485A0): BattleCounter[0] != 0 -> Iron Fist (slot 0).
            case 71 when GetBattleCounter(0) != 0:
                return OverrideSlot(0);

            // F#78 Malik (0x002485B4): checks Slot 3 (0x5967E0, Party[3] Gallows) — while Party[3] is conscious and BattleCounter[0] == 0 -> slot 1.
            case 78 when IsPartyMemberConscious(3) && GetBattleCounter(0) == 0:
                return OverrideSlot(1);

            // F#92 Luranaire Zein (0x00248604): BattleCounter[0] == 2 -> Phantom Hazard (slot 1).
            case 92 when GetBattleCounter(0) == 2:
                return OverrideSlot(1);

            // F#93 Zaverga Zein (0x0024861C..0x00248648): 1-based battle round (0x005BECE8 == BattleRoundCount + 1) == 4
            // with 0x21ACF0(side=1, self, min=0, max=1) => CountLivingEnemies() <= 1 -> Slot 1 (#245).
            case 93 when BattleRoundCount + 1 == 4 && CountLivingEnemies() <= 1:
                return OverrideSlot(1);

            // F#107 Nebiros (0x00248650..0x00248654): lh v0, -19856(0x67) reads script register V[0] (0x0066B270) directly.
            case NebirosFormationId:
            {
                int v0Slot = World.ScriptRegisters.Count > 0 ? World.ScriptRegisters[0] : 0;
                return OverrideSlot(v0Slot);
            }

            // F#311 Humpty & Dumpty (0x00248A8C): when Dumpty (index 1) is conscious and < 50% HP, Humpty casts Critical Heal (slot 0) on Dumpty.
            case HumptyDumptyFormationId when enemyIndex == 0 && Enemies.Count >= 2:
            {
                Wild3Enemy dumpty = Enemies[1];
                if (IsEnemyConscious(dumpty) && dumpty.Hp < dumpty.MaxHp / 2)
                {
                    allyEnemyTargetOverride = 1;
                    return OverrideSlot(0);
                }
                break;
            }
        }

        // 2. Universal monster-ID overrides (SCUS_972.03 0x00248B18..0x00248DC8).
        // M#234 Blue Book (0x00248B9C): Quicken (slot 0) targets a conscious Spartoi (#172) lacking SpeedBoosted; else Refrigerate/Pressure (slot 1/2).
        if (actor.MonsterId == BlueBookMonsterId && currentSlot == 0)
        {
            for (int ei = 0; ei < Enemies.Count; ei++)
            {
                Wild3Enemy ally = Enemies[ei];
                if (ally.MonsterId == SpartoiMonsterId && IsEnemyConscious(ally) && !ally.SpeedBoosted)
                {
                    allyEnemyTargetOverride = ei;
                    return selectedRuleIdx;
                }
            }
            return OverrideSlot(1 + _random.Next(2));
        }

        // M#411..M#418 Drifter Doppelgangers (0x00248C90): mirror the corresponding Drifter's Attack (slot 1) or equipped Medium Arcana.
        if (actor.MonsterId is >= DoppelgangerFirstMonsterId and <= DoppelgangerLastMonsterId)
        {
            int drifterIdx = (actor.MonsterId - DoppelgangerFirstMonsterId) / 2;
            if (drifterIdx >= 0 && drifterIdx < World.Party.Count)
            {
                var knownActionIds = new HashSet<int>();
                Wild3PartyMember mirrored = World.Party[drifterIdx];
                for (int slot = 0; slot < 3; slot++)
                {
                    int medId = mirrored.GetMediumSlot(slot);
                    if (medId < 0) continue;
                    foreach (int actId in Wild3Catalog.ResolveRetailMediumArcanaActionIds(medId))
                        knownActionIds.Add(actId);
                }
                var eligible = new List<int>(actor.AiRules.Count);
                for (int i = 0; i < actor.AiRules.Count; i++)
                {
                    Wild3MonsterAiRule r = actor.AiRules[i];
                    if (r.ActionId <= 0) continue;
                    if (r.SlotIndex == 1 || knownActionIds.Contains(r.ActionId))
                        eligible.Add(i);
                }
                if (eligible.Count > 0)
                    return eligible[_random.Next(eligible.Count)];
            }
        }

        // M#381 Nega Filgaia 4-body elemental clones (0x00248D1C): map active elemental affinity to matching spell slot.
        if (actor.MonsterId == NegaFilgaiaCloneMonsterId && currentSlot == 0)
        {
            int elemSlot = actor.WeakElement switch
            {
                Wild3Element.Fire => 0,
                Wild3Element.Water => 2,
                Wild3Element.Wind => 3,
                Wild3Element.Earth => 4,
                Wild3Element.Thunder => 5,
                Wild3Element.Ice => 6,
                Wild3Element.Light => 7,
                Wild3Element.Dark => 8,
                _ => -1,
            };
            if (elemSlot >= 0) return OverrideSlot(elemSlot);
        }

        return selectedRuleIdx;
    }

    public int EnemyTakeTurn(int enemyIndex, int memberIndex)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3Enemy actor = Enemies[enemyIndex];
        if (!actor.Alive || Outcome != Wild3BattleOutcome.Ongoing) return 0;
        ClearLastEnemyTurnEffects();
        LastAttackEvaded = false;
        LastAttackBlocked = false;
        LastAttackBlockedByArcana = false;
        LastCounterDamage = 0;
        LastReflectedDamage = 0;
        LastExploderDetonated = false;
        LastExploderBlastDamage = 0;
        if (actor.Asleep || (actor.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None || actor.IsFullyBronzed)
        {
            _log.Add($"{actor.Name} cannot act!");
            Turn++;
            return 0;
        }
        // SCUS_972.03 0x00157190..0x00157214: Confused enemy (slot >= 4) unconditionally skips its turn (0x1571AC -> 0x1571E8).
        if (actor.Status.HasFlag(Wild3Status.Confusion))
        {
            _log.Add($"{actor.Name} is confused!");
            Turn++;
            return 0;
        }
        // SCUS_972.03 0x00157250..0x0015736C & 0x001E26A0: Exploder-armed (+0x279A) enemy detonates on its turn.
        if (actor.ExploderArmed)
        {
            DetonateExploderOnEnemy(enemyIndex);
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        if (!IsPartyMemberOnField(memberIndex)) memberIndex = FirstLivingPartyIndex();
        actor.LastTargetMemberIndex = memberIndex;
        LastEnemyActionId = -1;
        LastEnemyActionName = actor.Actions.Count > 0 ? actor.Actions[0] : "";
        if (actor.AiRules.Count > 0 && Actions.Count > 0)
        {
            Wild3MonsterAiContext ctx = BuildMonsterAiContext(enemyIndex);
            int ruleIdx = Wild3MonsterArchive.SelectNormalTurnSlot(actor.AiRules, ctx, _random.Next, out int matchedPartyIdx, out int matchedAllyIdx);
            ruleIdx = ApplyPostAiSelectBossOverride(enemyIndex, ruleIdx, out int allyEnemyTargetOverride);
            // SCUS_972.03 0x0021BB60..0x0021BC28: direct single-target actions onto the exact -0x7028(gp) combatant matched by the AI condition.
            if (matchedPartyIdx >= 0 && matchedPartyIdx < World.Party.Count && World.Party[matchedPartyIdx].Hp > 0)
            {
                memberIndex = matchedPartyIdx;
                actor.LastTargetMemberIndex = memberIndex;
            }
            if (allyEnemyTargetOverride < 0 && matchedAllyIdx >= 0 && matchedAllyIdx < Enemies.Count && Enemies[matchedAllyIdx].Alive)
                allyEnemyTargetOverride = matchedAllyIdx;
            if (ruleIdx >= 0 && ruleIdx < actor.AiRules.Count)
            {
                Wild3MonsterAiRule rule = actor.AiRules[ruleIdx];
                _lastTiamatDisasterActionIds.Clear();
                // SCUS_972.03 0x00249238..0x002492BC: M#309 Tiamat slot 7 checks story flags 891..897 (0x37B..0x381).
                // Instruction 0x00249274 is `bnel v0, zero`: set flags (seals broken in Nightmare Castle) SKIP that strike;
                // unset flags (== 0) UNLEASH that Final Disaster slot (6..0).
                if (actor.MonsterId == TiamatMonsterId && rule.SlotIndex == 7)
                {
                    int totalTiamatDmg = 0;
                    int savedTurn = Turn;
                    for (int k = 6; k >= 0; k--)
                    {
                        if (Outcome != Wild3BattleOutcome.Ongoing || (891 + k < World.ValueCount && World[891 + k] != 0)) continue;
                        int fdRuleIdx = FindRuleIndexByRetailSlot(actor, k);
                        if (fdRuleIdx < 0 || fdRuleIdx >= actor.AiRules.Count) continue;
                        Wild3MonsterAiRule fdRule = actor.AiRules[fdRuleIdx];
                        if (GetActionRecord(fdRule.ActionId) is not { } fdRec) continue;
                        _lastTiamatDisasterActionIds.Add(fdRule.ActionId);
                        LastEnemyActionId = fdRule.ActionId;
                        LastEnemyActionName = ResolveEnemySlotName(actor, fdRule.SlotIndex, fdRule.ActionId);
                        totalTiamatDmg += ExecuteRetailEnemyAction(enemyIndex, memberIndex, fdRec, actionRule: fdRule);
                        Turn = savedTurn;
                    }
                    if (_lastTiamatDisasterActionIds.Count > 0)
                    {
                        Turn = savedTurn + 1;
                        AdvanceRetailBattleCountersAfterEnemyTurn(actor);
                        return totalTiamatDmg;
                    }
                }
                // SCUS_972.03 0x00246BE4: F#102 Siegfried's #449 Teardrop is sealed after #50 Pickpocket; fall back to slot 0.
                if (FormationId == 102 && _siegfriedTeardropSealed && rule.ActionId == 449 && actor.AiRules.Count > 0)
                    rule = actor.AiRules[0];
                _lastEnemySlotIndex = rule.SlotIndex;
                LastEnemyActionId = rule.ActionId;
                LastEnemyActionName = ResolveEnemySlotName(actor, rule.SlotIndex, rule.ActionId);
                if (GetActionRecord(rule.ActionId) is { } rec)
                {
                    // SCUS_972.03 0x0021BC28..0x0021BC58: when 0x576EA4 combo mark is active, single-target enemy-to-party actions lock onto it.
                    if (rec.TargetScope == 1 && _comboMarkTargetMemberIndex >= 0 && _comboMarkTargetMemberIndex < World.Party.Count && World.Party[_comboMarkTargetMemberIndex].Hp > 0)
                    {
                        memberIndex = _comboMarkTargetMemberIndex;
                        actor.LastTargetMemberIndex = memberIndex;
                    }
                    int dealt = ExecuteRetailEnemyAction(enemyIndex, memberIndex, rec, allyEnemyTargetOverride, rule);
                    AdvanceRetailBattleCountersAfterEnemyTurn(actor);
                    return dealt;
                }
            }
        }
        if (actor.ActionIds.Count > 0 && Actions.Count > 0)
        {
            int count = Math.Min(actor.ActionIds.Count, 16);
            int slot = _random.Next(count);
            int actionId = actor.ActionIds[slot];
            LastEnemyActionId = actionId;
            if (slot < actor.Actions.Count) LastEnemyActionName = actor.Actions[slot];
            if (GetActionRecord(actionId) is { } rec)
            {
                int dealt = ExecuteRetailEnemyAction(enemyIndex, memberIndex, rec);
                AdvanceRetailBattleCountersAfterEnemyTurn(actor);
                return dealt;
            }
        }
        if (IsBossBattle && actor.Enraged)
        {
            if (actor.Charged)
            {
                _log.Add($"{actor.Name} unleashes a charged assault on the party!");
                return actor.Magic >= actor.Attack ? EnemyMagicAll(enemyIndex) : EnemyAttackAll(enemyIndex);
            }
            if (Turn > 0 && Turn % 5 == 0 && actor.Hp * 2 < actor.MaxHp)
            {
                Wild3Element nextWeak = (Wild3Element)((((int)actor.WeakElement) % 8) + 1);
                if (EnemyShiftWeakness(enemyIndex, nextWeak))
                    return 0;
            }
            if (Turn > 0 && Turn % 4 == 0 && actor.Hp * 4 < actor.MaxHp)
            {
                int healed = EnemyRegenerate(enemyIndex, 8);
                if (healed > 0)
                {
                    _log.Add($"{actor.Name} regenerated +{healed} HP!");
                    return 0;
                }
            }
            if (Turn > 0 && Turn % 3 == 0)
            {
                EnemyCharge(enemyIndex);
                _log.Add($"{actor.Name} gathers dark energy! (Guard or Dispel!)");
                return 0;
            }
        }
        if (actor.Magic > actor.Attack && memberIndex >= 0 && memberIndex < World.Party.Count
            && World.Party[memberIndex].Status == Wild3Status.None && _random.Next(100) < 15)
        {
            Wild3Status ailment = (Turn % 3) switch
            {
                0 => Wild3Status.Poison,
                1 => Wild3Status.Paralysis,
                _ => Wild3Status.Confusion,
            };
            if (EnemyInflictStatus(enemyIndex, memberIndex, ailment))
            {
                _log.Add($"{actor.Name} inflicted {ailment} on {World.Party[memberIndex].Name}!");
                return 0;
            }
        }
        if (actor.Magic > actor.Attack / 2 && _random.Next(100) < 40)
            return EnemyMagicAttack(enemyIndex, memberIndex);
        return EnemyAttack(enemyIndex, memberIndex);
    }

    /// <summary>
    /// Applies retail end-of-round hazard tick (<c>SCUS_972.03 0x00205550..0x00205714</c>, <c>0x001FD710..0x001FD900</c>)
    /// to <paramref name="memberIndex"/>: single non-stacking tick taking <c>Poison (MaxHP/5+1)</c> over
    /// <c>Zone 11 Contaminated Crust (MaxHP/10+1)</c>; lethal (<c>Hp</c> clamps to 0 and triggers KO/Resurrection).
    /// </summary>
    public int ApplyEndOfTurnStatus(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember member)) return 0;
        bool hasPoison = member.Status.HasFlag(Wild3Status.Poison)
            && !Wild3World.ResolveGear(member.EquippedGearId).Immunity.HasFlag(Wild3Status.Poison);
        bool contaminatedCrust = ActiveFieldZone == Wild3BattleFieldZone.ContaminatedCrust;
        int tick = RetailEndOfRoundHazardDamage(EffectiveBattleMaxHp(member), hasPoison, contaminatedCrust, burningAfro: false);
        if (tick <= 0) return 0;
        int before = member.Hp;
        member.Hp = Math.Max(0, member.Hp - tick);
        int actual = before - member.Hp;
        if (actual > 0)
        {
            TotalDamageTaken += actual;
            // SCUS_972.03 0x002055B8..0x002055CC & 0x00205B2C: Poison or Contaminated Crust tick triggers 0x401E.
            LastPoisonTicked = true;
        }
        if (member.Hp <= 0)
        {
            ApplyPartyKoCleanup(memberIndex, member);
            if (Outcome == Wild3BattleOutcome.Ongoing) EvaluateOutcome();
        }
        return actual;
    }

    /// <summary>
    /// Applies retail <c>Zone 11 Contaminated Crust</c> end-of-round hazard (<c>SCUS_972.03 0x00205580..0x00205690</c>):
    /// deals <c>MaxHP / 10 + 1</c> damage to living party member <paramref name="memberIndex"/>.
    /// </summary>
    public int ApplyContaminatedCrustTick(int memberIndex)
    {
        if (ActiveFieldZone != Wild3BattleFieldZone.ContaminatedCrust) return 0;
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember member)) return 0;
        int tick = EffectiveBattleMaxHp(member) / 10 + 1;
        int before = member.Hp;
        member.Hp = Math.Max(0, member.Hp - tick);
        int actual = before - member.Hp;
        if (actual > 0) TotalDamageTaken += actual;
        if (member.Hp <= 0)
            ApplyPartyKoCleanup(memberIndex, member);
        return actual;
    }

    /// <summary>
    /// The power of the first damaging Arcana, from the executable's ability records (0x468950, 60 bytes each, power
    /// at +6): Petrify, Pressure and Refrigerate all carry 2.
    /// </summary>
    public const int ArcanaPower = 2;

    /// <summary>Casts an elemental Force/Arcana skill spending <paramref name="fpCost"/> FP against <paramref name="enemyIndex"/>.</summary>
    /// <summary>
    /// Resolves reflected magic bouncing back onto party caster <paramref name="memberIndex"/>
    /// (<c>SCUS_972.03 0x0020D610..0x0020D690</c> #44 Arcana Blocker, <c>0x00210024</c> Glass/Full-Bronze immunity,
    /// Elemental Wards #13..#21, and <c>Barrier</c>).
    /// </summary>
    private int ApplyReflectedMagicToParty(int memberIndex, Wild3PartyMember actor, int baseDmg, Wild3Element elem)
    {
        if (IsPartyFullyBronzed(memberIndex) || actor.Status.HasFlag(Wild3Status.Glass))
            return 0;
        int abRank = SkillRank(actor, Wild3PersonalSkill.ArcanaBlocker);
        if (abRank > 0 && RetailArcanaBlockerTriggers(actor.Fp, abRank))
        {
            // SCUS_972.03 0x00214A20 & 0x00203C98: #44 Arcana Blocker grants 0 FP (+1 FP on block/null is Kind==0 physical only).
            LastAttackBlocked = true;
            LastAttackBlockedByArcana = true;
            RecordPersonalSkillActivation(memberIndex, 44);
            return 0;
        }
        int bounced = Math.Max(1, ApplyElementalZoneMultiplier(baseDmg, elem));
        int specWard = EffectiveElementWardRank(actor, elem);
        int elemWard = SkillRank(actor, Wild3PersonalSkill.ElementalWard);
        if (specWard > 0 || elemWard > 0)
        {
            int beforeWard = bounced;
            bounced = RetailElementalWardDamage(bounced, specWard, elemWard);
            if (beforeWard > 0 && bounced < beforeWard) RecordElementalWardActivation(memberIndex, elem);
            if (beforeWard > 0 && bounced == 0 && specWard + elemWard >= 4) RecordElementalNullCounter(memberIndex);
        }
        if (bounced <= 0) return 0;
        bounced = AbsorbWithBarrier(memberIndex, bounced);
        actor.Hp = Math.Max(0, actor.Hp - bounced);
        TotalDamageTaken += bounced;
        if (actor.Hp <= 0)
            ApplyPartyKoCleanup(memberIndex, actor);
        return bounced;
    }

    public int PartyArcana(int memberIndex, int enemyIndex, int fpCost = 25, Wild3Element element = Wild3Element.None, int? power = null, bool allowBossIntercept = true, bool skipFpScaling = false, bool forceNonElemental = false, bool bypassProtect = false, bool skipNecronomicon = false, int incomingActionId = 0)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false, incomingActionId: incomingActionId > 0 ? incomingActionId : -1);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastElementalAffinity = Wild3Affinity.Normal;
        LastAttackDefNull = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        LastAttackNullifiedByTrait = false;
        LastDrainBackfireDamage = 0;
        int bestSlot = (!forceNonElemental && element == Wild3Element.None) ? SelectBestMediumSlot(memberIndex, enemyIndex) : -1;
        Wild3Element elem = forceNonElemental ? Wild3Element.None : (element != Wild3Element.None ? element : (bestSlot >= 0 ? Wild3Catalog.GuardianElement(actor.GetMediumSlot(bestSlot)) : Wild3Element.None));
        int effMDef = target.EffectiveMagicDefense;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        // SCUS_972.03 0x0020CE30 / 0x0020D868: #45 Necronomicon adds +rank directly to magic action Power (overwritten by SF=5 #61 Magnarize at 0x0021087C)
        int necroRank = skipNecronomicon ? 0 : Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Necronomicon));
        if (necroRank > 0) RecordPersonalSkillActivation(memberIndex, 45);
        int arcanaPower = (power is > 0 ? power.Value : ArcanaPower) + necroRank;
        // the executable's spell damage (0x212458/0x212B48): (MAG x power x mMag/16 - MGR) x 3/4, at least 0, then 80 to 119 percent (SF=5 #61 Magnarize at 0x00210880 bypasses Protect)
        int protectMult = bypassProtect ? 16 : EnemyProtectMult(target);
        int baseDmg = Math.Max(0, (effMag * arcanaPower * protectMult / 16 - effMDef) * 3 / 4) * (80 + _random.Next(40)) / 100;
        baseDmg = ApplyRetailMagicDamageModifiers(memberIndex, actor, baseDmg, overrideFp: castFp, skipFpScaling: skipFpScaling);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) baseDmg = baseDmg * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        // SCUS_972.03 0x0014D8AC..0x0014DC20: Reflect redirects Kind==1 Arcana BEFORE 0x0020D5D8 checks IsMagicImmune.
        if (target.Reflecting)
        {
            // SCUS_972.03 0x0014D9F8..0x0014DC20 & 0x00205830: Reflect (+0x26F8) persists for its 3..6 turn duration (or permanently if InnateReflect) and is NOT consumed on bounce.
            // SCUS_972.03 0x0014DA78..0x0014DBA8: M#186 (0xBA, Scarecrow) reflects spells to ANY random living combatant (party or enemy).
            int bounced = ApplyReflectedPartyArcana(memberIndex, actor, target, baseDmg, elem, SkillRank(actor, Wild3PersonalSkill.Weakness));
            LastPartyArcanaReflectedDamage = bounced;
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, elem);
            _log.Add($"{target.Name} nullified magic!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        int damage = ApplyElementalHit(baseDmg, elem, target, SkillRank(actor, Wild3PersonalSkill.Weakness), casterMemberIndex: memberIndex);
        if (!target.Alive)
        {
            ushort killBits = ElementBitsOf(elem);
            if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
        }
        TotalDamageDealt += damage;
        target.LastAttackerMemberIndex = memberIndex;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, elem, incomingActionId: incomingActionId, hitLanded: damage > 0);
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>
    /// Resolves a reflected party Arcana (<c>SCUS_972.03 0x0014D9F8..0x0014DC20</c>):
    /// <c>M#186 Scarecrow (0xBA)</c> redirects to a random living combatant across both sides (<c>0x0014DA78..0x0014DBA8</c>);
    /// all other reflecting enemies bounce back to <paramref name="caster"/>.
    /// </summary>
    private int ApplyReflectedPartyArcana(
        int casterMemberIndex,
        Wild3PartyMember caster,
        Wild3Enemy reflectingEnemy,
        int baseDmg,
        Wild3Element elem,
        int weaknessRank)
    {
        LastReflectedTargetWasEnemy = false;
        LastReflectedTargetIndex = casterMemberIndex;
        if (reflectingEnemy.MonsterId == 186)
        {
            var candidates = new List<(bool IsEnemy, int Index)>(World.Party.Count + Enemies.Count);
            for (int pi = 0; pi < World.Party.Count; pi++)
                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0) candidates.Add((false, pi));
            for (int ei = 0; ei < Enemies.Count; ei++)
                if (Enemies[ei].Alive) candidates.Add((true, ei));
            if (candidates.Count > 0)
            {
                (bool isEnemy, int idx) = candidates[_random.Next(candidates.Count)];
                LastReflectedTargetWasEnemy = isEnemy;
                LastReflectedTargetIndex = idx;
                if (isEnemy)
                {
                    Wild3Enemy foeTarget = Enemies[idx];
                    int foeDmg = foeTarget.IsMagicImmune
                        ? 0
                        : ApplyElementalHit(baseDmg, elem, foeTarget, weaknessRank, casterMemberIndex: casterMemberIndex);
                    if (!foeTarget.Alive)
                    {
                        ushort killBits = ElementBitsOf(elem);
                        if (killBits != 0) _elementalKillBits[idx] = killBits;
                    }
                    TotalDamageDealt += foeDmg;
                    _log.Add($"{reflectingEnemy.Name} reflected Arcana onto {foeTarget.Name} for {foeDmg}!");
                    return foeDmg;
                }
                Wild3PartyMember partyTarget = World.Party[idx];
                int partyBounced = ApplyReflectedMagicToParty(idx, partyTarget, baseDmg, elem);
                _log.Add($"{reflectingEnemy.Name} reflected Arcana onto {partyTarget.Name} for {partyBounced}!");
                return partyBounced;
            }
        }
        int bounced = ApplyReflectedMagicToParty(casterMemberIndex, caster, baseDmg, elem);
        _log.Add($"{reflectingEnemy.Name} reflected Arcana back at {caster.Name} for {bounced}!");
        return bounced;
    }

    /// <summary>
    /// Runs retail round-start Guard stance activation (<c>SCUS_972.03 0x0014FF48..0x0014FFB0</c>) and round-start
    /// ARM reload / <c>#51 Force Charge</c> / <c>#52 Life Charge</c> (<c>SCUS_972.03 0x001516C8..0x001518EC</c>)
    /// for every Guarding Drifter (<c>+0x2798 != 0</c>: both manual Guard <c>1</c> and <c>#31 SOS Guard</c> <c>2</c>)
    /// BEFORE any combatant turn executes.
    /// </summary>
    public IReadOnlyList<Wild3RoundStartGuardEvent> ExecuteRoundStartGuardAndCharges(IReadOnlyList<Wild3QueuedCommand> partyCommands)
    {
        var events = new List<Wild3RoundStartGuardEvent>(4);
        _roundStartGuardProcessed.Clear();
        if (Outcome != Wild3BattleOutcome.Ongoing) return events;

        // Pass 1 (0x0014FF48..0x0014FFB0): queued manual Guard sets +0x2798 = 1 immediately before turn execution.
        var manualGuardQueued = new HashSet<int>();
        foreach (Wild3QueuedCommand cmd in partyCommands)
        {
            if (cmd.Kind != Wild3BattleCommandKind.Guard) continue;
            int mi = cmd.MemberIndex;
            if (!TryResolvePartyMember(mi, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(mi, actor)) continue;
            if (SystemChronosActive && mi != SystemChronosCasterIndex) continue;
            if (actor.Status.HasFlag(Wild3Status.Confusion)) continue;
            if (!manualGuardQueued.Add(mi)) continue;
            _guarding.Add(mi);
            _sosGuarding.Remove(mi);
            _defenderGuarding.Remove(mi);
            if (FormationId == TatzelwurmFormationId) _tatzelwurmPartyGuardOrBasicAttack = true;
            if (IsSandcraftBattle) SandcraftGuardCount = Math.Min(4, SandcraftGuardCount + 1);
            else if (IsLombardiaBattle) LombardiaGuardCount = Math.Min(5, LombardiaGuardCount + 1);
            _roundStartGuardProcessed.Add(mi);
        }

        // Pass 2 (0x001516C8..0x001518EC): every on-field non-Confused Drifter with +0x2798 != 0 (manual Guard 1 or #31 SOS Guard 2)
        // reloads ARM bullets (0x191930) and triggers #51 Force Charge (+25 FP) and #52 Life Charge (5%*rank MaxHP).
        for (int mi = 0; mi < World.Party.Count; mi++)
        {
            if (!TryResolvePartyMember(mi, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(mi, actor)) continue;
            if (SystemChronosActive && mi != SystemChronosCasterIndex) continue;
            if (actor.Status.HasFlag(Wild3Status.Confusion)) continue;
            if (!_guarding.Contains(mi)) continue;

            bool isSos = _sosGuarding.Contains(mi);
            bool reloaded = actor.Bullets < actor.MaxBullets;
            actor.Bullets = actor.MaxBullets;
            int fpGained = 0;
            if (SkillRank(actor, Wild3PersonalSkill.ForceCharge) > 0)
            {
                int beforeFp = actor.Fp;
                GainForcePoints(actor, 25);
                fpGained = actor.Fp - beforeFp;
                RecordPersonalSkillActivation(mi, 51);
            }
            int hpHealed = 0;
            if (SkillRank(actor, Wild3PersonalSkill.LifeCharge) > 0)
            {
                RecordPersonalSkillActivation(mi, 52);
                if (!actor.Status.HasFlag(Wild3Status.Disease) && World.GetItemCount(Wild3ItemIds.CorpseRing) == 0)
                {
                    int lcMax = EffectiveBattleMaxHp(actor);
                    int beforeHp = actor.Hp;
                    actor.Hp = Math.Min(lcMax, actor.Hp + RetailLifeChargeHeal(lcMax, SkillRank(actor, Wild3PersonalSkill.LifeCharge)));
                    hpHealed = actor.Hp - beforeHp;
                    SyncSosExitAfterHeal(mi, actor);
                }
            }
            events.Add(new Wild3RoundStartGuardEvent(mi, isSos, reloaded, fpGained, hpHealed));
        }

        return events;
    }

    /// <summary>Sets party member <paramref name="memberIndex"/> to Defend (<c>SCUS_972.03 0x0014FF80</c>/<c>0x00151714</c>): enters Guard stance, reloads ARM bullets, and grants +25 FP only with <c>#51 Force Charge</c> (0 base FP).</summary>
    public void PartyGuard(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return;
        // SCUS_972.03 0x001516C8..0x001516F0: during System Chronos (0x2000), frozen non-caster allies skip Guard, ARM reload, #51 Force Charge, and #52 Life Charge.
        if (SystemChronosActive && memberIndex != SystemChronosCasterIndex) return;
        // If ExecuteRoundStartGuardAndCharges already activated manual Guard + reload + #51/#52 for this round, only advance turn bookkeeping.
        if (_roundStartGuardProcessed.Remove(memberIndex))
        {
            TickSandcraftCrewSpeedAfterAction(memberIndex);
            Turn++;
            return;
        }
        // SCUS_972.03 0x0014FF74 & 0x00151714..0x00151888: Confusion (+0x2717) blocks Guard (+0x2798), ARM reload (0x191930), and #51/#52 triggers.
        bool guardChargeAllowed = !actor.Status.HasFlag(Wild3Status.Confusion);
        if (guardChargeAllowed)
        {
            _guarding.Add(memberIndex);
            _sosGuarding.Remove(memberIndex);
            _defenderGuarding.Remove(memberIndex);
            if (FormationId == TatzelwurmFormationId) _tatzelwurmPartyGuardOrBasicAttack = true;
            // SCUS_972.03 0x002157A8..0x002157F8 & 0x00217B84: Sandcraft (0x5BE696, 0..4) & Lombardia (0x5BE6FE, 0..5) crew Guard counters.
            if (IsSandcraftBattle) SandcraftGuardCount = Math.Min(4, SandcraftGuardCount + 1);
            else if (IsLombardiaBattle) LombardiaGuardCount = Math.Min(5, LombardiaGuardCount + 1);
            actor.Bullets = actor.MaxBullets;
        }
        // SCUS_972.03 0x00151764..0x0015178C / 0x001FD920: Defend has NO base FP gain; only #51 Force Charge grants +25 FP.
        if (guardChargeAllowed && SkillRank(actor, Wild3PersonalSkill.ForceCharge) > 0)
        {
            GainForcePoints(actor, 25);
            RecordPersonalSkillActivation(memberIndex, 51);
        }
        if (guardChargeAllowed && SkillRank(actor, Wild3PersonalSkill.LifeCharge) > 0)
        {
            RecordPersonalSkillActivation(memberIndex, 52);
            if (!actor.Status.HasFlag(Wild3Status.Disease) && World.GetItemCount(Wild3ItemIds.CorpseRing) == 0)
            {
                int lcMax = EffectiveBattleMaxHp(actor);
                actor.Hp = Math.Min(lcMax, actor.Hp + RetailLifeChargeHeal(lcMax, SkillRank(actor, Wild3PersonalSkill.LifeCharge)));
                SyncSosExitAfterHeal(memberIndex, actor);
            }
        }
        TickSandcraftCrewSpeedAfterAction(memberIndex);
        Turn++;
    }

    /// <summary>
    /// Decrements retail Sandcraft <c>#104</c> crew RFX timer (<c>SCUS_972.03 0x00204E88..0x00204EF8</c>, <c>0x5BE698[crewIdx]</c>)
    /// by 1 after the crew member executes any Sandcraft action (<c>#90 Guard</c>, <c>#91 Wait</c>, or <c>#94..#105</c>).
    /// </summary>
    private void TickSandcraftCrewSpeedAfterAction(int memberIndex)
    {
        if (!IsSandcraftBattle || !_sandcraftSpeedTurns.TryGetValue(memberIndex, out int scSpd)) return;
        if (scSpd <= 1) _sandcraftSpeedTurns.Remove(memberIndex);
        else _sandcraftSpeedTurns[memberIndex] = scSpd - 1;
    }

    /// <summary>Spends the turn to focus/charge Force Points (+35 FP) without firing the ARM.</summary>
    public bool PartyFocus(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(memberIndex, actor) || actor.Fp >= 100) return false;
        GainForcePoints(actor, 35);
        Turn++;
        return true;
    }

    /// <summary>
    /// Retail Sandcraft <c>Wait</c> command (<c>SCUS_972.03 0x00215814</c>, <c>0x002F0680[2]</c>, <c>MenuHelps[7]</c>:
    /// <c>"Wait: Charge FP while skipping crew member's turn."</c>): charges +12 FP (<c>0x0C -> 0x1FE1F0</c>) without guarding or reloading personal ARMs.
    /// </summary>
    public bool PartyWait(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return false;
        GainForcePoints(actor, 12);
        TickSandcraftCrewSpeedAfterAction(memberIndex);
        Turn++;
        return true;
    }

    /// <summary>Uses a healing item (0=Heal Berry, 1=Potion Berry, 2=Mega Berry, 13=Nectar full+cure, 15=Ambrosia party full+cure), scaling berries with <paramref name="userMember"/>'s <c>#48 Green Thumb</c> (<c>0x210CBC..0x210F40</c>).</summary>
    public int PartyUseItem(int itemId, int targetMember, int userMember = -1)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return 0;
        if (targetMember < 0 || targetMember >= World.Party.Count) return 0;
        if (userMember >= 0 && (!TryResolvePartyMember(userMember, out Wild3PartyMember itemUser) || IsPartyIncapacitatedToAct(userMember, itemUser))) return 0;
        int qty = World.GetItemCount(itemId);
        if (qty <= 0) return 0;
        if (itemId == Wild3ItemIds.Ambrosia)
        {
            // SCUS_972.03 Action #165 (TargetScope = 0, single ally), Case 15 (0x0021128C..0x002113DC):
            // -9999 full HP restore + revives KO'd target ally (0x201320) + cures all statuses (0x5555 / Bronze).
            // Party-wide Ambrosia requires Virginia's Mystic (PartyMystic).
            Wild3PartyMember ambTarget = World.Party[targetMember];
            int ambMax = EffectiveBattleMaxHp(ambTarget);
            bool hasCorpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
            if (ambTarget.Hp > 0 && (hasCorpseRing ? ambTarget.Hp <= 1 : ambTarget.Hp >= ambMax) && ambTarget.Status == Wild3Status.None) return 0;
            World.SetItemCount(itemId, qty - 1);
            bool wasFallen = ambTarget.Hp <= 0;
            int b = Math.Max(0, ambTarget.Hp);
            ambTarget.Status = Wild3Status.None;
            ClearPartyStatusTracking(targetMember, ~Wild3Status.None);
            if (hasCorpseRing)
            {
                if (wasFallen) { ambTarget.Hp = 1; Turn++; return 1; }
                int drop = ApplyCorpseRingDropToOneOnParty(targetMember, ambTarget);
                Turn++;
                return drop > 0 ? -drop : 1;
            }
            ambTarget.Hp = ambMax;
            SyncSosExitAfterHeal(targetMember, ambTarget);
            Turn++;
            return Math.Max(1, ambTarget.Hp - b);
        }
        if (itemId == Wild3ItemIds.Nectar)
        {
            // SCUS_972.03 0x0020EF60..0x0020F03C: Battle Nectar exclusively clears KoCount (0x1AE) and restores MaxHP.
            Wild3PartyMember necTarget = World.Party[targetMember];
            if (necTarget.Hp <= 0 || necTarget.KoCount <= 0) return 0;
            World.SetItemCount(itemId, qty - 1);
            necTarget.KoCount = 0;
            Turn++;
            return 1;
        }
        if (itemId == Wild3ItemIds.ReviveFruit)
        {
            // SCUS_972.03 Action #153, Case 13 (0x00210F78..0x00210FA8): revives KO'd ally to 25% MaxHP (or 1 HP with #146 Corpse Ring at 0x0015CBF0).
            Wild3PartyMember fallen = World.Party[targetMember];
            if (fallen.Hp > 0) return 0;
            World.SetItemCount(itemId, qty - 1);
            int rfMax = EffectiveBattleMaxHp(fallen);
            fallen.Hp = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0 ? 1 : Math.Min(rfMax, RetailReviveFruitHp(rfMax));
            fallen.Status = Wild3Status.None;
            ClearPartyStatusTracking(targetMember, ~Wild3Status.None);
            Turn++;
            return fallen.Hp;
        }
        int userIdx = userMember >= 0 && userMember < World.Party.Count ? userMember : targetMember;
        int gtRank = SkillRank(World.Party[userIdx], Wild3PersonalSkill.GreenThumb);
        int heal = RetailBerryHeal(itemId, gtRank);
        if (heal <= 0) return 0;
        Wild3PartyMember target = World.Party[targetMember];
        if (target.Hp <= 0) return 0;
        if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0)
        {
            if (target.Hp <= 1) return 0;
            World.SetItemCount(itemId, qty - 1);
            int drop = ApplyCorpseRingDropToOneOnParty(targetMember, target);
            Turn++;
            return -drop;
        }
        if (target.Status.HasFlag(Wild3Status.Disease)) return 0;
        int effMax = EffectiveBattleMaxHp(target);
        if (target.Hp >= effMax) return 0;
        World.SetItemCount(itemId, qty - 1);
        int before = target.Hp;
        target.Hp = Math.Min(effMax, target.Hp + heal);
        SyncSosExitAfterHeal(targetMember, target);
        Turn++;
        int healed = target.Hp - before;
        if (healed > 0 && gtRank > 0 && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry)
            RecordPersonalSkillActivation(userIdx, 48);
        return healed;
    }

    /// <summary>
    /// Wild Arms 3 Force Ability — Clive's Lock On (<c>SCUS_972.03 MenuHelps[24]</c>:
    /// <c>"Doubles the power of your ARM and increases accuracy to 100%."</c>): spends <paramref name="fpCost"/> FP
    /// (default 25) and 1 bullet for a 100%-accurate 2.0x (+ <c>#22 Critical Hit</c>/<c>#32 SOS Critical</c>) ARM strike,
    /// honoring <c>#37 SOS Power Boost</c>, <c>#28 DEF Null</c>, <c>#46 ATT Plus</c>, <c>Valiant</c>, <c>#27 Auto-Reload</c>,
    /// and retail enemy counters.
    /// </summary>
    public int PartyLockOn(int memberIndex, int enemyIndex, int fpCost = 25)
    {
        LastAttackEvaded = false;
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        LastAttackNullifiedByTrait = false;
        ClearLastEnemyCounter();
        ClearLastBossIntercept();
        if (IsArmJammed) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor) || actor.Bullets <= 0) return 0;
        target.LastAttackerMemberIndex = memberIndex;
        _invisible.Remove(memberIndex);
        actor.Bullets--;
        actor.Fp -= fpCost;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        int effDef = target.EffectiveDefense;
        if (TryRollDefNull(actor)) effDef = 0;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        int lockPower = AttackPower + attPlusRank;
        int baseDmg = Math.Max(0, effAtk * lockPower * EnemyShieldMult(target) / 16 - effDef) * (80 + _random.Next(40)) / 100;
        // SCUS_972.03 0x001496C4..0x001496E0: Lock On (0x40) suppresses random Critical Hit (0x28E0 = 0), so #22/#32 do not apply.
        LastAttackCritical = false;
        // SCUS_972.03 0x00194570 + 0x00213AD4..0x00213DC4: Lv1 Force modifier Lock On (CommandType=1, 64(s1)=1)
        // deducts 25 FP before damage calc, scales FP% by remaining actor.Fp (0x213B34, NOT forced 100%), and adds
        // +100% Lock On (0x213DA4), Hyper (+100%), ElementNull/Absorb (+50%/+100%), #37 SOS Power, and Valiant additively.
        int sosPowRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        if (sosPowRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int valiantMissing = _valiantBuff.ContainsKey(memberIndex) ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        int damage = RetailAdditiveDamageBonus(
            baseDmg,
            isHyper: _hyper.ContainsKey(memberIndex),
            sosPowerRank: sosPowRank,
            isInSos: IsInBattleSos(actor),
            valiantMissingHp: valiantMissing,
            isElementNullBoost: GetElementNullBoostTurns(memberIndex) > 0,
            isElementAbsorbBoost: GetElementAbsorbBoostTurns(memberIndex) > 0,
            attackerFp: actor.Fp,
            isLockOn: true);
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (attached != Wild3Element.None)
        {
            damage = ApplyElementalHit(damage, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
            if (!target.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else damage = ApplyEnemyDamage(target, damage, wakeSleep: true);
        TotalDamageDealt += damage;
        TryAutoReload(actor);
        int turnBefore = Turn;
        if (target.Alive)
        {
            if (target.AiRules.Count > 0 || target.MonsterId == NegaFilgaiaFinalMonsterId)
                TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: damage > 0);
            else if (target.Countering)
                EnemyAttack(enemyIndex, memberIndex);
        }
        Turn = turnBefore + 1;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>
    /// Wild Arms 3 Force Ability — Extension: spends <paramref name="fpCost"/> FP (default 25) to cast
    /// <paramref name="memberIndex"/>'s equipped Guardian elemental Arcana against all living enemies.
    /// </summary>
    public int PartyExtension(int memberIndex, int fpCost = 25)
    {
        if (IsArcanaSealed) return 0;
        // SCUS_972.03 0x001575D8 & 0x00157654..0x00157664: Lv1 Force Ability Extension (66(s1)) is blocked by Misery (IsHeartbroken)
        // and spends flat Force FP cost (25, NOT reduced by #46 FP Save).
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpCost) || IsHeartbroken(actor) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        actor.Fp -= fpCost;
        LastElementalAffinity = Wild3Affinity.Normal;
        int firstAlive = -1;
        for (int i = 0; i < Enemies.Count; i++) if (Enemies[i].Alive) { firstAlive = i; break; }
        int bestSlot = SelectBestMediumSlot(memberIndex, firstAlive);
        Wild3Element elem = bestSlot >= 0 ? Wild3Catalog.GuardianElement(actor.GetMediumSlot(bestSlot)) : Wild3Element.None;
        LastAttackDefNull = false;
        int totalDamage = 0;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        LastReflectedTargetWasEnemy = false;
        LastReflectedTargetIndex = -1;
        int extNecroRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Necronomicon));
        if (extNecroRank > 0) RecordPersonalSkillActivation(memberIndex, 45);
        int extPower = ArcanaPower + extNecroRank;
        int[] extDealt = new int[Enemies.Count];
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            Wild3Enemy enemy = Enemies[ei];
            if (!enemy.Alive) continue;
            int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
            int effMDef = enemy.EffectiveMagicDefense;
            // the executable's spell damage runs once a target and holds no count of targets (0x212458/0x212B48)
            int baseDmg = Math.Max(0, (effMag * extPower * EnemyProtectMult(enemy) / 16 - effMDef) * 3 / 4) * (80 + _random.Next(40)) / 100;
            // SCUS_972.03 0x00213AD4..0x00213B38: Extension (66(s1)) casts a Kind==1 Arcana (CommandCategory != 2), scaling by actor.Fp rather than forced +100%.
            baseDmg = ApplyRetailMagicDamageModifiers(memberIndex, actor, baseDmg);
            if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) baseDmg = baseDmg * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
            // SCUS_972.03 0x0014D95C..0x0014DA20: Reflect checks every target even on multi-target Extension Arcana.
            if (enemy.Reflecting)
            {
                int bounced = ApplyReflectedPartyArcana(memberIndex, actor, enemy, baseDmg, elem, SkillRank(actor, Wild3PersonalSkill.Weakness));
                LastPartyArcanaReflectedDamage += bounced;
                continue;
            }
            if (enemy.IsMagicImmune)
            {
                LastAttackNullifiedByTrait = true;
                ApplyRetailBossPerHitOnEnemy(ei, enemy, 0, isMagic: true, elem);
                continue;
            }
            int hit = ApplyElementalHit(baseDmg, elem, enemy, SkillRank(actor, Wild3PersonalSkill.Weakness), casterMemberIndex: memberIndex);
            if (!enemy.Alive)
            {
                ushort killBits = ElementBitsOf(elem);
                if (killBits != 0) _elementalKillBits[ei] = killBits;
            }
            extDealt[ei] = hit;
            totalDamage += hit;
        }
        TotalDamageDealt += totalDamage;
        ClearLastEnemyCounter();
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            if (!Enemies[ei].Alive) continue;
            Enemies[ei].LastAttackerMemberIndex = memberIndex;
            if (TryTriggerEnemyCounter(ei, memberIndex, incomingCategory: 1, elem, incomingActionId: 0, hitLanded: extDealt[ei] > 0) > 0 || LastEnemyCounterActionId >= 0)
                break;
        }
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>Returns a full retail stat and affinity analysis of <paramref name="enemyIndex"/>.</summary>
    public Wild3EnemyAnalysis? AnalyzeEnemy(int enemyIndex)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return null;
        Wild3Enemy e = Enemies[enemyIndex];
        e.Analyzed = true;
        return new Wild3EnemyAnalysis(e.Name, e.Level, e.Hp, e.MaxHp, e.Attack, e.Defense, e.Magic, e.MagicDefense, e.Reflex, e.WeakElement, e.ResistElement, e.DropItemId, e.StealItemId);
    }

    /// <summary>
    /// Wild Arms 3 Gimel Coin Retry: after <see cref="Wild3BattleOutcome.Defeat"/>, spends 1 Gimel Coin (item 24)
    /// to revive the entire party to full HP and restart the battle cleanly.
    /// </summary>
    /// <summary>
    /// Retail Gimel Coin Battle Retry (<c>SCUS_972.03 0x00232DF0..0x00232EB0 -> 0x00232990</c>):
    /// restores the full battle-entry snapshot (<c>0x66C4B0 -> 0x664890</c>: party HP/Bullets/Status, inventory, Gella,
    /// vehicle HP, enemy initial stats/affinities, and <c>V[45..59] = 0</c>), increments <c>ContinueCount</c> (cap 999),
    /// consumes 1 Gimel Coin (<c>0x18</c>), and sets <c>Flag[1947] = 1</c> (<c>0x0018A05C..0x0018A068</c>).
    /// </summary>
    public bool RetryWithGimelCoin()
    {
        if (Outcome != Wild3BattleOutcome.Defeat) return false;
        int coinsNow = World.GetItemCount(Wild3ItemIds.GimelCoin);
        if (coinsNow <= 0) return false;
        RestoreRetailBattleEntrySnapshot(isGimelCoinRetry: true, preRestoreGimelCoins: coinsNow);
        // SCUS_972.03 0x00232E84..0x00232EA0: increment ContinueCount & V[40] up to 999.
        World.RecordRetailContinue();
        // SCUS_972.03 0x0018A05C..0x0018A068: consuming Gimel Coin sets Flag[1947] = 1.
        if (Wild3World.GunnerArenaBossBgmFlag < World.ValueCount)
            World[Wild3World.GunnerArenaBossBgmFlag] = 1;
        return true;
    }

    /// <summary>
    /// Shared retail battle-restart routine (<c>SCUS_972.03 0x00232990</c>, invoked by both <c>#56 Reset</c> Arcana at
    /// <c>0x0020EBCC</c> and Gimel Coin Retry at <c>0x00232E7C</c>): zeroes <c>V[45..59]</c> (<c>0x00232998..0x00232A18</c>),
    /// restores the battle-entry save snapshot (<c>0x66C4B0 -> 0x664890</c>: inventory, Gella, party HP/Bullets/Status,
    /// vehicle HP — skipped on <c>#56 Reset</c> when <c>Flag[645] != 0</c> per <c>0x00232A1C..0x00232A54</c>, always
    /// restored on Gimel Coin Retry per <c>0x00232E2C..0x00232E68</c>), restores enemies to their battle-entry
    /// stats/affinities/HP, and resets all per-battle runtime state.
    /// </summary>
    private void RestoreRetailBattleEntrySnapshot(bool isGimelCoinRetry, int preRestoreGimelCoins = 0)
    {
        // SCUS_972.03 0x00232998..0x00232A18: clear battle-local script variables V[45..59] (0x2D..0x3B).
        for (int reg = 45; reg < 60 && reg < World.ScriptRegisters.Count; reg++)
            World.ScriptRegisters[reg] = 0;

        // SCUS_972.03 0x00232A1C..0x00232A54 vs 0x00232E2C..0x00232E68:
        // Gimel Coin Retry always restores 0x66C4B0 -> 0x664890; #56 Reset skips it while Flag[645] (Gunner's Heaven Arena) is active.
        bool restoreSaveBlock = isGimelCoinRetry || !World.IsGunnerArenaActive;
        if (restoreSaveBlock)
        {
            World.RestoreItemCounts(_initialInventory);
            World.Gella = _initialGella;
        }
        if (isGimelCoinRetry)
        {
            // SCUS_972.03 0x00232EA4..0x00232EA8 -> 0x0016CF90: RemoveItem(0x18) AFTER snapshot restore, then battle re-init
            // re-captures 0x66C4B0 with the decremented Gimel Coin count so repeated retries or #56 Reset cannot refund it.
            int effectiveCoins = Math.Max(World.GetItemCount(Wild3ItemIds.GimelCoin), preRestoreGimelCoins);
            int coinsAfter = Math.Max(0, effectiveCoins - 1);
            World.SetItemCount(Wild3ItemIds.GimelCoin, coinsAfter);
            if (Wild3ItemIds.GimelCoin < _initialInventory.Length)
                _initialInventory[Wild3ItemIds.GimelCoin] = coinsAfter;
        }

        ApplyResetFieldAndStatus();
        _partyBronzeStage.Clear();
        _partyStatusTurns.Clear();
        _guarding.Clear();
        _sosGuarding.Clear();
        _defenderGuarding.Clear();
        _roundStartGuardProcessed.Clear();
        _enemyGuarding.Clear();
        _luckyCardMembers.Clear();
        _gellaCardEnemies.Clear();
        SandcraftGuardCount = 0;
        SandcraftPositionState = 0;
        SandcraftHarpoonState = 0;
        SandcraftHarpoonCriticalLock = false;
        LombardiaGuardCount = 0;
        LombardiaSpeedTurns = 0;
        LombardiaBarrierTurns = 0;
        LombardiaOverdriveTurns = 0;
        LombardiaOverheatTurns = 0;
        _sandcraftSpeedTurns.Clear();
        _accelerated.Clear();
        _fledEnemies.Clear();
        _enemyStolenItems.Clear();
        _enemyStolenGella.Clear();
        _comboMarkTargetMemberIndex = -1;
        _restorationUsedThisRound.Clear();
        _regenerationUsedThisRound.Clear();
        _canceledThisRound.Clear(); // SCUS_972.03 0x00208A58: sh $zero, +10828
        _processedDeadEnemies.Clear();
        _pendingBossDeathEffects.Clear();
        _guaranteedBossDropItemId = -1;
        Array.Clear(_battleCounters);
        Array.Fill(_coveredBy, -1);
        SystemChronosActive = false;
        SystemChronosCasterIndex = -1;
        SandcraftAmmo = SandcraftMaxAmmo;
        LombardiaAmmo = LombardiaMaxAmmo;
        if (IsVehicleBattle)
        {
            VehicleHp = Math.Max(1, _initialVehicleHp);
            SyncVehicleHpToWorld();
            SyncVehicleFp(Math.Clamp(World.EffectiveMigrantLevel * 5, 1, 100));
        }
        else
        {
            VehicleHp = _initialVehicleHp;
        }

        for (int i = 0; i < World.Party.Count; i++)
        {
            Wild3PartyMember pm = World.Party[i];
            if (restoreSaveBlock)
            {
                if (i < _initialPartyState.Length)
                {
                    pm.Hp = _initialPartyState[i].Hp;
                    pm.Mp = isGimelCoinRetry ? pm.MaxMp : _initialPartyState[i].Mp;
                    pm.Bullets = _initialPartyState[i].Bullets;
                    pm.Status = _initialPartyState[i].Status;
                }
                else
                {
                    pm.Hp = EffectiveBattleMaxHp(pm);
                    pm.Mp = pm.MaxMp;
                    pm.Bullets = pm.MaxBullets;
                    pm.Status = Wild3Status.None;
                }
            }
            int initFp = IsVehicleBattle ? World.EffectiveMigrantLevel * 5 : pm.Level;
            pm.Fp = Math.Clamp(initFp, 1, 100);
        }

        for (int i = 0; i < Math.Min(Enemies.Count, _initialEnemyState.Length); i++)
        {
            Wild3Enemy en = Enemies[i];
            var init = _initialEnemyState[i];
            en.Airborne = false;
            en.ScriptedInvulnerable = false;
            en.SetMaxHp(init.MaxHp, refillHp: false);
            en.Hp = init.Hp;
            en.SetBaseStats(attack: init.Attack, defense: init.Defense, magic: init.Magic, magicDefense: init.MagicDefense, reflex: init.Reflex, eva: init.Eva);
            en.SetElementAffinity(Wild3Element.Fire, init.Affinities.Fire);
            en.SetElementAffinity(Wild3Element.Water, init.Affinities.Water);
            en.SetElementAffinity(Wild3Element.Earth, init.Affinities.Earth);
            en.SetElementAffinity(Wild3Element.Wind, init.Affinities.Wind);
            en.SetElementAffinity(Wild3Element.Ice, init.Affinities.Ice);
            en.SetElementAffinity(Wild3Element.Thunder, init.Affinities.Thunder);
            en.SetElementAffinity(Wild3Element.Light, init.Affinities.Light);
            en.SetElementAffinity(Wild3Element.Dark, init.Affinities.Dark);
        }

        _siegfriedTeardropSealed = false;
        _lastEnemySlotIndex = -1;
        ClearLastEnemyTurnEffects();
        ClearLastBossGimmick();
        LastAttackCritical = false;
        LastAttackEvaded = false;
        LastAttackBlocked = false;
        LastAttackBlockedByArcana = false;
        LastCounterDamage = 0;
        LastReflectedDamage = 0;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        // SCUS_972.03 0x00232E04..0x00232E08 & 0x00232EBC..0x00232F50: Gimel Coin Retry clears Initiative (0x576E50=0)
        // and clears Surrounded solo isolation (0x00100000), restarting with the full party; #56 Reset (0x00232990) preserves initial Initiative.
        if (isGimelCoinRetry)
        {
            Initiative = Wild3EncounterInitiative.Normal;
            SurroundedVictimIndex = -1;
        }
        else
        {
            Initiative = _initialInitiative;
            SurroundedVictimIndex = _initialSurroundedVictimIndex;
        }
        SurroundedReinforcementsArrived = false;
        LastSurroundedReinforcementsArrived = false;
        ApplyRetailFormationCombatantInit();
        RefreshPartySosGuardStates();
        Turn = 0;
        BattleRoundCount = 0;
        TotalDamageDealt = 0;
        TotalDamageTaken = 0;
        Outcome = Wild3BattleOutcome.Ongoing;
    }

    /// <summary>
    /// Wild Arms 3 Ultimate Force Ability — Finest Arts: requires 100 FP and 0 ARM bullets; spends 100 FP
    /// to unleash a 5-hit armor-piercing barrage against <paramref name="enemyIndex"/>.
    /// </summary>
    private int ApplyArmDamageModifiers(int memberIndex, Wild3PartyMember actor, int damage, bool isHyper, int? attackerFpOverride = null)
    {
        int sosRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        if (sosRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int valiantMissing = _valiantBuff.ContainsKey(memberIndex) ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        damage = RetailAdditiveDamageBonus(
            damage,
            isHyper: isHyper,
            sosPowerRank: sosRank,
            isInSos: IsInBattleSos(actor),
            valiantMissingHp: valiantMissing,
            isElementNullBoost: GetElementNullBoostTurns(memberIndex) > 0,
            isElementAbsorbBoost: GetElementAbsorbBoostTurns(memberIndex) > 0,
            attackerFp: attackerFpOverride ?? actor.Fp);
        if (IsSandcraftBattle) damage = damage * (100 + World.SandcraftCannonLevel * 12) / 100;
        return damage;
    }

    public int PartyFinestArts(int memberIndex, int enemyIndex)
    {
        ClearLastBossIntercept();
        if (IsArmJammed) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, 100) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor) || actor.Bullets != 0) return 0;
        target.LastAttackerMemberIndex = memberIndex;
        _invisible.Remove(memberIndex);
        LastFinestArtsTriggered = true;
        LastAttackEvaded = false;
        LastAttackNullifiedByTrait = false;
        actor.Fp = 0;
        // SCUS_972.03 0x0020440C..0x00204464: Finest Arts (#2) misses EVA >= 999 targets unless incapacitated.
        if (CanEnemyEvadeAt999(target))
        {
            LastAttackEvaded = true;
            _log.Add($"{target.Name} evaded {actor.Name}'s Finest Arts!");
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        // SCUS_972.03 0x002124A8..0x00212504 & 0x002086BC: Action #2 (Finest Arts) uses unarmed character ATT (excluding ArmPower; 0 at Bronze >= 3).
        int effAtk = EffectivePartyUnarmedAttackWithMedium(memberIndex, actor);
        int faAttPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (faAttPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        int atkPower = AttackPower + faAttPlusRank;
        bool isHyper = _hyper.ContainsKey(memberIndex);
        int totalDamage;
        if (effAtk <= 0)
        {
            totalDamage = 0;
        }
        else if (SkillRank(actor, Wild3PersonalSkill.FinestArts) > 0)
        {
            RecordPersonalSkillActivation(memberIndex, 26);
            // SCUS_972.03 0x002127B0..0x002128B4 & 0x00213AEC: #26 Finest Arts deals (effAtk * power * rank * 10) * (80..119) / 100 with 100% Force FP scaling
            int baseDmg = RetailFinestArtsBaseDamage(effAtk, atkPower, SkillRank(actor, Wild3PersonalSkill.FinestArts)) * (80 + _random.Next(40)) / 100;
            totalDamage = ApplyArmDamageModifiers(memberIndex, actor, Math.Max(1, baseDmg), isHyper, attackerFpOverride: 100);
        }
        else
        {
            int perHit = ApplyArmDamageModifiers(memberIndex, actor, Math.Max(1, effAtk * atkPower), isHyper, attackerFpOverride: 100);
            totalDamage = perHit * 5;
        }
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (totalDamage > 0 && attached != Wild3Element.None)
        {
            totalDamage = ApplyElementalHit(totalDamage, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
            if (!target.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else totalDamage = ApplyEnemyDamage(target, totalDamage, wakeSleep: true);
        TotalDamageDealt += totalDamage;
        target.LastAttackerMemberIndex = memberIndex;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>Wild Arms 3 Force Ability — Replay: spends 50 FP to fire 2 consecutive ARM shots at <paramref name="enemyIndex"/>.</summary>
    public int PartyReplay(int memberIndex, int enemyIndex, int fpCost = 50)
    {
        ClearLastBossIntercept();
        if (IsArmJammed) return 0;
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor) || actor.Bullets <= 0) return 0;
        _invisible.Remove(memberIndex);
        LastAttackDefNull = false;
        LastAutoReloadTriggered = false;
        actor.Fp -= fpCost;
        int shots = Math.Min(2, actor.Bullets);
        actor.Bullets -= shots;
        LastAttackNullifiedByTrait = false;
        ClearLastEnemyCounter();
        target.LastAttackerMemberIndex = memberIndex;
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (target.IsFullyBronzed || IsEnemyPhysicallyImmune(target))
        {
            if (IsEnemyPhysicallyImmune(target)) LastAttackNullifiedByTrait = true;
            TryAutoReload(actor);
            if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: false);
            Turn++;
            EvaluateOutcome();
            return 0;
        }
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor) + SandcraftAttackBonus(memberIndex);
        int baseDef = target.EffectiveDefense;
        bool hyper = _hyper.ContainsKey(memberIndex);
        bool valiant = _valiantBuff.ContainsKey(memberIndex);
        int sosRank = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
        int valiantBonus = valiant ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
        // SCUS_972.03 0x00209190..0x002092B0 & 0x002101F0: rolls #28 DEF Null and 80..119% variance independently per bullet.
        int totalDamage = 0;
        int attPlusRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        if (attPlusRank > 0) RecordPersonalSkillActivation(memberIndex, 46);
        if (sosRank > 0) RecordPersonalSkillActivation(memberIndex, 37);
        int shotPower = AttackPower + attPlusRank;
        int mShield = EnemyShieldMult(target);
        for (int s = 0; s < shots && target.Alive; s++)
        {
            int shotDef = TryRollDefNull(actor) ? 0 : baseDef;
            int shotDmg = Math.Max(0, effAtk * shotPower * mShield / 16 - shotDef) * (80 + _random.Next(40)) / 100;
            // SCUS_972.03 0x00213AEC: Force Ability uses 100% FP scaling.
            shotDmg = RetailAdditiveDamageBonus(shotDmg, hyper, sosRank, IsInBattleSos(actor), valiantBonus, GetElementNullBoostTurns(memberIndex) > 0, GetElementAbsorbBoostTurns(memberIndex) > 0, attackerFp: 100);
            int dealt = attached != Wild3Element.None
                ? ApplyElementalHit(shotDmg, attached, target, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex)
                : ApplyEnemyDamage(target, shotDmg, wakeSleep: true);
            if (!target.Alive && attached != Wild3Element.None)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
            totalDamage += dealt;
        }
        TotalDamageDealt += totalDamage;
        TryAutoReload(actor);
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 0, attached, incomingActionId: 0, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Casts Heal Arcana (retail action <c>#31</c>, 12 FP in <c>0x00468950</c>) to restore HP to living party member
    /// <paramref name="targetMember"/>. Retail <c>0x212028..0x2120cc</c> computes
    /// <c>((MAG * 3) / 2) * (80 + rand() % 40) / 100</c>.
    /// </summary>
    /// <summary>
    /// Applies retail <c>#146 Corpse Ring</c> battle-heal reversal (<c>SCUS_972.03 0x0015CBF0..0x0015CC30</c>)
    /// to living party member <paramref name="memberIndex"/>, reducing HP to <c>1</c> and triggering SOS checks.
    /// </summary>
    private int ApplyCorpseRingDropToOneOnParty(int memberIndex, Wild3PartyMember target)
    {
        int drop = Math.Max(0, target.Hp - 1);
        if (drop <= 0) return 0;
        bool wasInSos = IsInBattleSos(target);
        target.Hp = 1;
        TotalDamageTaken += drop;
        CheckSosEntryTriggers(memberIndex, target, wasInSos);
        _log.Add($"Corpse Ring reduced {target.Name} to 1 HP (-{drop})!");
        return drop;
    }

    public int PartyHealArcana(int memberIndex, int targetMember, int fpCost = 12)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember actor, out Wild3PartyMember target, effCost) || !CanCastPartyArcana(actor)) return 0;
        // SCUS_972.03 0x0015CBF0..0x0015CC30: holding #146 Corpse Ring rewrites any party battle heal into damage = target.Hp - 1.
        if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0)
        {
            if (target.Hp <= 1) return 0;
            actor.Fp -= effCost;
            int drop = ApplyCorpseRingDropToOneOnParty(targetMember, target);
            Turn++;
            return -drop;
        }
        int maxHp = EffectiveBattleMaxHp(target);
        if (target.Hp >= maxHp || target.Status.HasFlag(Wild3Status.Disease)) return 0;
        actor.Fp -= effCost;
        int mag = Math.Max(1, EffectivePartyMagicWithMedium(memberIndex, actor, useSpellPower: false));
        int roll = 80 + _random.Next(40);
        int heal = Math.Max(1, ((mag * 3) / 2) * roll / 100);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) heal = heal * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        // SCUS_972.03 0x0015C968..0x0015C9B0: Zone 9 ResistanceField divides Kind==1 Arcana heal (#31) by 5.
        if (ActiveFieldZone == Wild3BattleFieldZone.ResistanceField) heal /= 5;
        int before = target.Hp;
        target.Hp = Math.Min(maxHp, target.Hp + heal);
        SyncSosExitAfterHeal(targetMember, target);
        Turn++;
        return target.Hp - before;
    }

    /// <summary>
    /// Uses a retail Elemental Gem (items 98..105: Earth/Water/Ice/Fire/Wind/Thunder/Light/Dark Gem,
    /// <c>SCUS_972.03</c> Actions #168..#175, Case 16 <c>0x002113E0..0x00211428</c>):
    /// deals <c>max(0, caster.MAG * 2 - target.MGR)</c> scaled by elemental affinity.
    /// </summary>
    /// <summary>Maps retail Elemental Gem item IDs (<c>98..105</c>) to their <see cref="Wild3Element"/>.</summary>
    public static Wild3Element ResolveElementalGemElement(int itemId) => itemId switch
    {
        98 => Wild3Element.Earth,    // Earth Gem (98)
        99 => Wild3Element.Water,    // Water Gem (99)
        100 => Wild3Element.Fire,    // Fire Gem (100)
        101 => Wild3Element.Wind,    // Wind Gem (101)
        102 => Wild3Element.Thunder, // Thunder Gem (102)
        103 => Wild3Element.Ice,     // Ice Gem (103)
        104 => Wild3Element.Light,   // Light Gem (104)
        105 => Wild3Element.Dark,    // Dark Gem (105)
        _ => Wild3Element.None,
    };

    public int PartyUseElementalGem(int memberIndex, int itemId, int enemyIndex)
    {
        ClearLastBossIntercept();
        Wild3Element elem = ResolveElementalGemElement(itemId);
        if (elem == Wild3Element.None) return 0;
        // SCUS_972.03 0x00468950[#168..#175] (Kind=4, ActionSubKind=0, TargetScope=1): Elemental Gems trigger boss cover on F#47/66/89 and F#126 Servant 2.
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        if (!World.TryConsumeItem(itemId)) return 0;
        _invisible.Remove(memberIndex);
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int effMdf = target.EffectiveMagicDefense;
        target.LastAttackerMemberIndex = memberIndex;
        // SCUS_972.03 0x002113E0 / 0x0020D5A0 / 0x0015C970: Elemental Gems (kind=4) bypass Protect, Zones (including Zone 8/9), MagicImmune, FP%, and Mighty Might.
        int baseDmg = RetailElementalGemDamage(effMag, effMdf);
        int damage = ApplyElementalHit(baseDmg, elem, target, SkillRank(actor, Wild3PersonalSkill.Weakness), casterMemberIndex: memberIndex, skipElementalZone: true, bypassMagicImmune: true, bypassFieldZonePenalty: true);
        if (!target.Alive)
        {
            ushort killBits = ElementBitsOf(elem);
            if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
        }
        TotalDamageDealt += damage;
        ClearLastEnemyCounter();
        if (target.Alive)
            TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 4, elem, incomingActionId: 0, hitLanded: damage > 0);
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>Casts Protect Arcana (retail Action #27, 8 FP, <c>SCUS_972.03 +0x26F3</c>), reducing magic damage taken by <paramref name="targetMember"/> (default: caster).</summary>
    public bool PartyProtectArcana(int memberIndex, int fpCost = 8, int? targetMember = null)
    {
        int tgt = targetMember ?? memberIndex;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_protected.ContainsKey(tgt) || !TryResolvePartyPair(memberIndex, tgt, out Wild3PartyMember actor, out _, effCost) || !CanCastPartyArcana(actor)) return false;
        actor.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(tgt)) { Turn++; return false; }
        SetTimedBuff(_protected, tgt);
        _partyFeebleMind.Remove(tgt);
        SyncDrifterStateToBoundEnemies(tgt);
        Turn++;
        return true;
    }

    /// <summary>Casts Fragile Arcana (retail Action #35, 6 FP), halving <paramref name="enemyIndex"/>'s physical Defense for the battle.</summary>
    /// <summary>
    /// Bounces a reflectable enemy-target debuff Arcana (<c>SCUS_972.03 0x0014D8AC..0x0014DBA8</c>) off
    /// <paramref name="reflectingEnemy"/> onto the caster (or a random living combatant for <c>M#186 Scarecrow</c>).
    /// </summary>
    private void ReflectPartyDebuffArcana(int casterMemberIndex, Wild3Enemy reflectingEnemy, int debuffKind, Wild3Element weakenElement = Wild3Element.None, int casterFp = 0)
    {
        int partyTarget = casterMemberIndex;
        if (reflectingEnemy.MonsterId == 186)
        {
            var candidates = new List<(bool IsEnemy, int Index)>(World.Party.Count + Enemies.Count);
            for (int pi = 0; pi < World.Party.Count; pi++) if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0) candidates.Add((false, pi));
            for (int ei = 0; ei < Enemies.Count; ei++) if (Enemies[ei].Alive) candidates.Add((true, ei));
            if (candidates.Count > 0)
            {
                (bool isEnemy, int idx) = candidates[_random.Next(candidates.Count)];
                LastReflectedTargetWasEnemy = isEnemy;
                LastReflectedTargetIndex = idx;
                if (isEnemy)
                {
                    Wild3Enemy foe = Enemies[idx];
                    if (IsEnemyBlockedByGlassOrFullBronze(foe)) return;
                    bool foeSynced = _synchronizedEnemyToAlly.ContainsKey(idx);
                    int dur = RetailDebuffDuration(2, _buffDurationRandom);
                    switch (debuffKind)
                    {
                        case 0: if (!foeSynced) { foe.AttackHalved = true; foe.AttackHalvedTurns = dur; foe.Charged = false; foe.ChargedTurns = 0; } break;
                        case 1: if (!foeSynced) { foe.DefenseHalved = true; foe.DefenseHalvedTurns = dur; foe.DefenseBoosted = false; foe.DefenseBoostedTurns = 0; } break;
                        case 2: if (!foeSynced) { foe.MagicHalved = true; foe.MagicHalvedTurns = dur; foe.MagicBoosted = false; foe.MagicBoostedTurns = 0; } break;
                        case 3: if (!foeSynced) { foe.MagicDefenseHalved = true; foe.MagicDefenseHalvedTurns = dur; foe.MagicDefenseBoosted = false; foe.MagicDefenseBoostedTurns = 0; } break;
                        case 4: if (!foeSynced) { foe.EvaHalved = true; foe.EvaHalvedTurns = dur; foe.EvaBoosted = false; foe.EvaBoostedTurns = 0; } break;
                        case 5: if (!foeSynced) { foe.SpeedHalved = true; foe.SpeedHalvedTurns = dur; foe.SpeedBoosted = false; foe.SpeedBoostedTurns = 0; } break;
                        case 6: if (!foeSynced) { foe.AimHalved = true; foe.AimHalvedTurns = dur; foe.AimBoosted = false; foe.AimBoostedTurns = 0; } break;
                        case 7: if (!foeSynced) { foe.Cursed = true; foe.CursedTurns = dur; } break;
                        case 8: if (!foeSynced && !foe.StatusLocked) { foe.Asleep = true; foe.SleepTurns = RetailTemporaryStatusDuration(2); } break;
                        case 9: foe.ExploderArmed = true; break;
                        case 10: if (weakenElement != Wild3Element.None && foe.AffinityOf(weakenElement) != Wild3Affinity.Weak) foe.SetElementAffinity(weakenElement, Wild3Affinity.Weak); break;
                        case 11:
                        {
                            int chance = RetailVanishChance(casterFp, foe, IsBossBattle, isSynchronized: foeSynced, systemChronosActive: SystemChronosActive);
                            if (!foe.IsMagicImmune && chance > 0 && _random.Next(100) < chance) foe.Hp = 0;
                            break;
                        }
                        case 12:
                        {
                            int uRate = foe.EffectiveVulnerability(foe.UndeadRate);
                            if (!foe.IsMagicImmune && !foe.Status.HasFlag(Wild3Status.Glass) && !foe.IsFullyBronzed && uRate > 0 && (uRate >= 100 || _random.Next(100) < uRate)) foe.Hp = 0;
                            break;
                        }
                    }
                    return;
                }
                partyTarget = idx;
            }
        }
        LastReflectedTargetWasEnemy = false;
        LastReflectedTargetIndex = partyTarget;
        if (partyTarget < 0 || partyTarget >= World.Party.Count || World.Party[partyTarget].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(partyTarget)) return;
        Wild3PartyMember victim = World.Party[partyTarget];
        if (RetailArcanaBlockerTriggers(victim.Fp, SkillRank(victim, Wild3PersonalSkill.ArcanaBlocker)))
        {
            // SCUS_972.03 0x00214A20 & 0x00203C98: #44 Arcana Blocker grants 0 FP (+1 FP on block/null is Kind==0 physical only).
            RecordPersonalSkillActivation(partyTarget, 44);
            return;
        }
        int partyDebuffRate = RetailPartyStatDebuffSusceptibility(LuckTierOf(victim));
        bool RollPartyDebuff() => partyDebuffRate >= 100 || _random.Next(100) < partyDebuffRate;
        switch (debuffKind)
        {
            case 0: if (!_partyAtkHalved.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyAtkHalved, partyTarget); _hyper.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 1: if (!_partyFragile.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyFragile, partyTarget); _shielded.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 2: if (!_partyMagHalved.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyMagHalved, partyTarget); _inspired.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 3: if (!_partyFeebleMind.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyFeebleMind, partyTarget); _protected.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 4: if (!_partyEvaHalved.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyEvaHalved, partyTarget); _turbulence.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 5: if (!_partySlowed.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partySlowed, partyTarget); _hasted.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 6: if (!_partyAimHalved.ContainsKey(partyTarget) && RollPartyDebuff()) { SetTimedDebuff(_partyAimHalved, partyTarget); _partyAimUpTurns.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 7: if (!_partyCursed.ContainsKey(partyTarget)) { SetTimedDebuff(_partyCursed, partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 13: if (!_partyLuckDownTurns.ContainsKey(partyTarget)) { SetTimedDebuff(_partyLuckDownTurns, partyTarget); _partyLuckUpTurns.Remove(partyTarget); SyncDrifterStateToBoundEnemies(partyTarget); } break;
            case 8: TryApplyContactStatusToParty(partyTarget, Wild3Status.Sleep); break;
            case 9: _partyExploderArmed.Add(partyTarget); break;
            case 10:
                if (weakenElement != Wild3Element.None)
                {
                    if (!_partyWeakenedElements.TryGetValue(partyTarget, out HashSet<Wild3Element>? ws))
                        _partyWeakenedElements[partyTarget] = ws = [];
                    ws.Add(weakenElement);
                }
                break;
            case 11:
                // SCUS_972.03 0x002092D0..0x00209458: Act#53 Vanish reflected onto a party member checks Boss/SystemChronos/Glass/Full-Bronze + Fallen susceptibility.
                if (!IsBossBattle
                    && !SystemChronosActive
                    && !IsPartyFullyBronzed(partyTarget)
                    && !victim.Status.HasFlag(Wild3Status.Glass)
                    && TryApplyContactStatusToParty(partyTarget, Wild3Status.Fallen))
                {
                    bool hadPositiveHp = victim.Hp > 0;
                    victim.Hp = 0;
                    if (hadPositiveHp) PropagateInstantDeathToBoundEnemies(partyTarget);
                    ApplyPartyKoCleanup(partyTarget, victim);
                }
                break;
            case 12:
                // SCUS_972.03 Act#60 Requiem reflected onto a living Drifter: non-Undead party members are unaffected.
                break;
        }
    }

    public bool PartyFragileArcana(int memberIndex, int enemyIndex, int fpCost = 6)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor) || (!target.Reflecting && target.DefenseHalved)) return false;
        _invisible.Remove(memberIndex);
        actor.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (target.Reflecting) { ReflectPartyDebuffArcana(memberIndex, target, 1); Turn++; return false; }
        if (target.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        // SCUS_972.03 0x0020AF50 & 0x0020F9C0..0x0020FA9C: Synchronized, Glass, or Full Bronze skips debuff application.
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(target)) { Turn++; return false; }
        int rate = Math.Clamp(target.DefDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        target.DefenseHalved = true;
        target.DefenseHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom);
        target.DefenseBoosted = false;
        target.DefenseBoostedTurns = 0;
        Turn++;
        return true;
    }

    /// <summary>Casts Quicken Arcana (retail Action #40, 8 FP), boosting <paramref name="targetMember"/>'s RFX in <see cref="GetTurnOrder"/>.</summary>
    public bool PartyQuickArcana(int memberIndex, int targetMember, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_hasted.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember actor, out _, effCost) || !CanCastPartyArcana(actor)) return false;
        actor.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_hasted, targetMember);
        _partySlowed.Remove(targetMember);
        SyncDrifterStateToBoundEnemies(targetMember);
        Turn++;
        return true;
    }

    /// <summary>Enemy attempts to inflict <paramref name="status"/> on <paramref name="memberIndex"/> (blocked by Gear immunity).</summary>
    public bool EnemyInflictStatus(int enemyIndex, int memberIndex, Wild3Status status)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || status == Wild3Status.None || status.HasFlag(Wild3Status.Fallen)) return false;
        if (IsVehicleBattle) return false;
        if (IsHorsebackBattle && (status & HorsebackBlockedStatuses) != Wild3Status.None) return false;
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return false;
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return false;
        if (!Enemies[enemyIndex].Alive) return false;
        Wild3PartyMember target = World.Party[memberIndex];
        // SCUS_972.03 0x0020F9C0..0x0020FA9C (Glass / Bronze==5 block all infliction) & 0x0020B738 (Bronze does not stack on re-infliction).
        if (target.Hp <= 0 || target.Status.HasFlag(status)
            || target.Status.HasFlag(Wild3Status.Glass) || IsPartyFullyBronzed(memberIndex))
            return false;
        if (Wild3World.ResolveGear(target.EquippedGearId).Immunity.HasFlag(status) || _fullGuarding.Contains(memberIndex)) return false;
        // SCUS_972.03 0x0020A880..0x0020A8B8: Action #59 Status Lock Arcana nullifies all non-KO status ailments
        if (_statusLockBuff.ContainsKey(memberIndex)) return false;
        // SCUS_972.03 0x0020B09C..0x0020B238 & 0x0020B7A4..0x0020BA38: #56 Status Guard grants 100% status immunity while Guarding (+0x2798) unless target is the System Chronos caster.
        if (CanStatusGuardBlock(memberIndex, target, isFallen: status == Wild3Status.Fallen))
        {
            RecordPersonalSkillActivation(memberIndex, 56);
            return false;
        }
        // SCUS_972.03 0x00206350..0x00206A64 & 0x0020BB50..0x0020C018: #0..#9/#10/#11/#12 Status Wards reduce susceptibility by 25%/rank
        int susceptibility = EffectiveStatusSusceptibility(target, status);
        if (susceptibility <= 0)
        {
            RecordStatusWardActivation(memberIndex, status);
            return false;
        }
        if (susceptibility < 100 && _random.Next(100) >= susceptibility)
        {
            RecordStatusWardActivation(memberIndex, status);
            return false;
        }
        target.Status |= status;
        // SCUS_972.03 0x0020B4AC..0x0020B788: retail initial turn timers & 5-stage Bronze countdown.
        if (status is Wild3Status.Sleep or Wild3Status.Paralysis or Wild3Status.Confusion)
            _partyStatusTurns[(memberIndex, status)] = RetailTemporaryStatusDuration(LuckTierOf(target));
        else if (status == Wild3Status.Glass)
        {
            target.Fp = 0;
            _partyStatusTurns[(memberIndex, Wild3Status.Glass)] = 2;
            ClearPartyTemporaryBuffs(memberIndex);
        }
        else if (status == Wild3Status.Bronze)
        {
            int nextStage = Math.Clamp((_partyBronzeStage.TryGetValue(memberIndex, out int cur) ? cur : 0) + 1, 1, 5);
            _partyBronzeStage[memberIndex] = nextStage;
            if (nextStage >= 5) { target.Fp = 0; ClearPartyTemporaryBuffs(memberIndex); }
            EvaluateOutcome();
        }
        SyncDrifterStateToBoundEnemies(memberIndex);
        Turn++;
        return true;
    }

    /// <summary>
    /// Uses a retail Lucky Card (item 19, <c>SCUS_972.03 0x0020EE50..0x0020EED4</c>) on one living Drifter
    /// (<paramref name="targetMemberIndex"/>, defaulting to <paramref name="memberIndex"/>), setting combatant flag
    /// <c>0x0800</c> for <c>+1.0x</c> EXP on Victory. Use <see cref="PartyMystic"/> to apply to all living Drifters.
    /// </summary>
    public bool PartyUseLuckyCard(int memberIndex, int targetMemberIndex = -1)
    {
        int targetIdx = targetMemberIndex >= 0 ? targetMemberIndex : memberIndex;
        if (!TryResolvePartyPair(memberIndex, targetIdx, out Wild3PartyMember lcActor, out _) || IsPartyIncapacitatedToAct(memberIndex, lcActor)) return false;
        if (_luckyCardMembers.Contains(targetIdx) || !World.TryConsumeItem(Wild3ItemIds.LuckyCard)) return false;
        _luckyCardMembers.Add(targetIdx);
        Turn++;
        return true;
    }

    /// <summary>
    /// Uses a retail Gella Card (item 20, <c>SCUS_972.03 0x0020EEDC..0x0020EF58</c>) on one living enemy
    /// (<paramref name="enemyIndex"/>, defaulting to the first living enemy), setting combatant flag <c>0x0400</c>
    /// to double that enemy's Gella on defeat. Use <see cref="PartyMystic"/> to apply to all living enemies.
    /// </summary>
    public bool PartyUseGellaCard(int memberIndex, int enemyIndex = -1)
    {
        int targetEi = enemyIndex >= 0 ? enemyIndex : FirstLivingEnemyIndex();
        if (!TryResolvePartyAndEnemy(memberIndex, targetEi, out Wild3PartyMember gcActor, out _) || IsPartyIncapacitatedToAct(memberIndex, gcActor)) return false;
        if (_gellaCardEnemies.Contains(targetEi) || !World.TryConsumeItem(Wild3ItemIds.GellaCard)) return false;
        _invisible.Remove(memberIndex);
        _gellaCardEnemies.Add(targetEi);
        Turn++;
        return true;
    }

    /// <summary>Executes an all-target enemy attack (e.g. boss breath) against every living party member.</summary>
    public int EnemyAttackAll(int enemyIndex)
    {
        if (!TryResolveEnemy(enemyIndex, out Wild3Enemy actor)) return 0;
        LastDistortionBarrierAbsorbed = 0;
        int atk = EffectiveEnemyAttack(actor);
        bool wasCharged = actor.Charged;
        // SCUS_972.03 0x00213B88 & 0x0020572C: retail timed ATT+ (+0x26F0, ChargedTurns > 0) lasts 3..6 rounds; only legacy synthetic telegraphs (ChargedTurns == 0) consume on hit.
        if (wasCharged && actor.ChargedTurns <= 0) actor.Charged = false;
        bool isVehicle = IsSandcraftBattle || IsLombardiaBattle;
        int totalDamage = 0;
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            Wild3PartyMember target = World.Party[i];
            if (target.Hp <= 0 || IsPartyFullyBronzed(i)) continue;
            // SCUS_972.03 0x002048B4..0x00204A34 & 0x00214A5C: #24 ATT Blocker blocks physical hit & grants +1 FP.
            if (!IsPartyIncapacitatedForReflexSkill(i, target) && SkillRank(target, Wild3PersonalSkill.AttBlocker) > 0
                && _random.Next(32) < RetailLuck32Threshold(SkillRank(target, Wild3PersonalSkill.AttBlocker), LuckTierOf(target)))
            {
                RecordPersonalSkillActivation(i, 24);
                GainForcePoints(target, 1);
                continue;
            }
            // SCUS_972.03 0x002100C8..0x002101A8: physical AoE shatters Glass immediately -> KO.
            if (target.Status.HasFlag(Wild3Status.Glass))
            {
                totalDamage += ApplyPartyGlassShatterKo(i, target);
                continue;
            }
            int effDef = EffectivePartyDefense(i, target);
            if (IsHorsebackBattle) effDef = RetailHorsebackStat(effDef);
            if (_partyFragile.ContainsKey(i)) effDef /= 2;
            bool fullGuard = _fullGuarding.Contains(i);
            bool guarding = !fullGuard && _guarding.Contains(i);
            if (!isVehicle) RecordSosGuardHitActivation(i, target, guarding);
            int mPhys = (!isVehicle && _shielded.ContainsKey(i) ? 12 : 16) - (!isVehicle && (guarding || fullGuard) ? 4 : 0);
            // SCUS_972.03 0x0021242C..0x00212D20, 0x0021327C, 0x00213B78, 0x00215FF4..0x00216394 (Sandcraft *50), 0x00217908..0x00217EAC (Lombardia *10):
            long physCore = Math.Max(0L, (long)atk * AttackPower * mPhys / 16 - effDef);
            if (IsSandcraftBattle) physCore *= 50L;
            int dmg = (int)Math.Min(999_999L, physCore * (80 + _random.Next(40)) / 100L);
            dmg = RetailFpDamageReduction(dmg, target.Fp);
            if (isVehicle)
                dmg = ApplyStandardVehicleIncomingDamage(i, dmg);
            if (!IsLombardiaBattle)
                dmg = ApplyEnemyPhysicalAdditiveBonuses(actor, dmg, includeHyper: !IsSandcraftBattle && wasCharged);
            if (!isVehicle && target.BackRow) dmg = Math.Max(0, dmg * 3 / 4);
            if (!isVehicle && fullGuard) dmg = dmg / 2;
            if (!isVehicle && dmg > 0 && ActiveFieldZone == Wild3BattleFieldZone.DefenseField) dmg /= 5;
            if (!isVehicle) dmg = AbsorbWithBarrier(i, dmg);
            if (isVehicle)
            {
                ApplyVehicleBattleHitDamage(i, target, dmg);
                totalDamage += dmg;
                break; // SCUS_972.03: Slot 5 vehicle is a single target; AoE hits the vehicle once.
            }
            bool wasInSos = IsInBattleSos(target);
            target.Hp = Math.Max(0, target.Hp - dmg);
            TotalDamageTaken += dmg;
            if (target.Hp <= 0)
                ApplyPartyKoCleanup(i, target);
            else
            {
                target.Status &= ~Wild3Status.Sleep;
                _partyStatusTurns.Remove((i, Wild3Status.Sleep));
                GainForcePoints(target, DamageTakenFpGain(dmg, EffectiveBattleMaxHp(target)));
                CheckSosEntryTriggers(i, target, wasInSos);
            }
            totalDamage += dmg;
        }
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Uses a retail <c>#16 Tiny Flower</c> (<c>0x002DFB88</c>) in battle on living ally <paramref name="targetMember"/>,
    /// raising their Luck rating by one tier up to <see cref="Wild3Luck.Best"/>.
    /// </summary>
    public bool PartyUseTinyFlower(int memberIndex, int targetMember = -1)
    {
        int targetIdx = targetMember >= 0 && targetMember < World.Party.Count ? targetMember : memberIndex;
        if (!TryResolvePartyPair(memberIndex, targetIdx, out Wild3PartyMember tfActor, out Wild3PartyMember target)
            || IsPartyIncapacitatedToAct(memberIndex, tfActor)
            || target.Luck >= Wild3Luck.Best) return false;
        if (!World.TryConsumeItem(Wild3ItemIds.TinyFlower)) return false;
        target.Luck = (Wild3Luck)((int)target.Luck + 1);
        Turn++;
        return true;
    }

    /// <summary>
    /// Uses a Full Carrot (item 18 -> +100 FP, <c>0x20EE20</c>) or Mini Carrot (item 17 -> +25 FP, <c>0x20EDF4</c>)
    /// on <paramref name="memberIndex"/>, routed through <c>AddFP</c> (<c>0x1FD920</c>) so <c>#38 FP Plus</c>,
    /// <c>#42 Restoration</c>, and <c>#41 Regeneration</c> apply identically to retail.
    /// </summary>
    public bool PartyUseCarrot(int memberIndex, int itemId = Wild3ItemIds.FullCarrot, int targetMember = -1)
    {
        int targetIdx = targetMember >= 0 && targetMember < World.Party.Count ? targetMember : memberIndex;
        if ((itemId != Wild3ItemIds.FullCarrot && itemId != Wild3ItemIds.MiniCarrot)
            || !TryResolvePartyPair(memberIndex, targetIdx, out Wild3PartyMember cActor, out Wild3PartyMember target)
            || IsPartyIncapacitatedToAct(memberIndex, cActor)
            || target.Fp >= 100) return false;
        if (!World.TryConsumeItem(itemId)) return false;
        GainForcePoints(target, itemId == Wild3ItemIds.FullCarrot ? 100 : 25, allowDuringChronos: true);
        Turn++;
        return true;
    }

    /// <summary>Wild Arms 3 Force Ability — Accelerator: spends 25 FP to guarantee first action in <see cref="GetTurnOrder"/>.</summary>
    public bool PartyAccelerator(int memberIndex, int fpCost = 25)
    {
        if (_accelerated.Contains(memberIndex) || !TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return false;
        actor.Fp -= fpCost;
        _accelerated.Add(memberIndex);
        Turn++;
        return true;
    }

    /// <summary>Spends Jet's 25-FP Accelerator cost for an <see cref="Wild3QueuedCommand.Accelerated"/> same-turn follow-up action (<c>SCUS_972.03 0x002EF660</c>).</summary>
    public bool TryConsumeAcceleratorCost(int memberIndex, int fpCost = 25)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return false;
        actor.Fp -= fpCost;
        return true;
    }

    /// <summary>Wild Arms 3 Force Ability — Valiant: spends 50 FP to strike with bonus damage proportional to missing HP.</summary>
    public int PartyValiant(int memberIndex, int enemyIndex, int fpCost = 50)
    {
        ClearLastBossIntercept();
        TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: true);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, fpCost) || IsHeartbroken(actor) || IsPartyIncapacitatedToAct(memberIndex, actor)) return 0;
        _invisible.Remove(memberIndex);
        actor.Fp -= fpCost;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor);
        int effDef = target.EffectiveDefense;
        int missingHpBonus = Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp);
        int valPower = AttackPower + Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Attacker));
        // SCUS_972.03 Case 25 (0x002119F8..0x00211A98) & 0x0021242C: Shield scales ATT*power by 12/16; Hyper adds +100% post-DEF.
        int damage = Math.Max(0, effAtk * valPower * EnemyShieldMult(target) / 16 - effDef + missingHpBonus) * (80 + _random.Next(40)) / 100;
        if (_hyper.ContainsKey(memberIndex)) damage += damage;
        damage = ApplyEnemyDamage(target, damage, wakeSleep: true);
        TotalDamageDealt += damage;
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    // ---- Elemental, Support & Debuff Arcana Suite (retail SCUS_972.03 0x00468950 FpMin) ----
    public int PartyFireArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Fire);
    public int PartyWaterArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Water);
    public int PartyWindArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Wind);
    public int PartyEarthArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Earth);
    public int PartyLightArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Light);
    public int PartyDarkArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Dark);
    public int PartyIceArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Ice);
    public int PartyThunderArcana(int m, int e) => PartyArcana(m, e, 10, Wild3Element.Thunder);

    /// <summary>Casts Shield Arcana (retail Action #26, 8 FP, <c>SCUS_972.03 +0x26F1</c>), reducing physical damage taken by <paramref name="targetMember"/> (default: caster).</summary>
    public bool PartyShieldArcana(int memberIndex, int fpCost = 8, int? targetMember = null)
    {
        int tgt = targetMember ?? memberIndex;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_shielded.ContainsKey(tgt) || !TryResolvePartyPair(memberIndex, tgt, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(tgt)) { Turn++; return false; }
        SetTimedBuff(_shielded, tgt); _partyFragile.Remove(tgt); SyncDrifterStateToBoundEnemies(tgt); Turn++; return true;
    }

    public bool PartyFeebleMindArcana(int memberIndex, int enemyIndex, int fpCost = 16)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.MagicDefenseHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 3); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.MgrDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.MagicDefenseHalved = true; e.MagicDefenseHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.MagicDefenseBoosted = false; e.MagicDefenseBoostedTurns = 0; Turn++; return true;
    }

    public bool PartySlowArcana(int memberIndex, int enemyIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.SpeedHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 5); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.RfxDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.SpeedHalved = true; e.SpeedHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.SpeedBoosted = false; e.SpeedBoostedTurns = 0; EvaluateRetailStoryBattleTriggers(); Turn++; return true;
    }

    /// <summary>Inflicts retail ATT Down (<c>SCUS_972.03 0x00207E1C</c>, <c>ATT * 50 / 100</c>) gated by <c>AttDownRate</c> (<c>+0x58</c>).</summary>
    public bool PartyAttDownArcana(int memberIndex, int enemyIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.AttackHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 0); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.AttDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.AttackHalved = true; e.AttackHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.Charged = false; e.ChargedTurns = 0; Turn++; return true;
    }

    /// <summary>Inflicts retail MAG Down (<c>SCUS_972.03 0x00207EEC</c>, <c>MAG * 50 / 100</c>) gated by <c>MagDownRate</c> (<c>+0x5C</c>).</summary>
    public bool PartyMagDownArcana(int memberIndex, int enemyIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.MagicHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 2); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.MagDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.MagicHalved = true; e.MagicHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.MagicBoosted = false; e.MagicBoostedTurns = 0; Turn++; return true;
    }

    /// <summary>Inflicts retail AIM Down (<c>BTLMON.BIN +0x60</c>, <c>AIM * 50 / 100</c>) gated by <see cref="Wild3Enemy.AimDownRate"/>.</summary>
    public bool PartyAimDownArcana(int memberIndex, int enemyIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.AimHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 6); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.AimDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.AimHalved = true; e.AimHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.AimBoosted = false; e.AimBoostedTurns = 0; Turn++; return true;
    }

    /// <summary>Inflicts retail EVA Down (<c>BTLMON.BIN +0x62</c>, <c>EVA * 50 / 100</c>) gated by <see cref="Wild3Enemy.EvaDownRate"/>.</summary>
    public bool PartyEvaDownArcana(int memberIndex, int enemyIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.EvaHalved)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 4); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int rate = Math.Clamp(e.EvaDownRate, 0, 100);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) { Turn++; return false; }
        e.EvaHalved = true; e.EvaHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.EvaBoosted = false; e.EvaBoostedTurns = 0; Turn++; return true;
    }

    /// <summary>
    /// Attempts to inflict retail status ailment <paramref name="status"/> on <paramref name="enemyIndex"/>,
    /// gated by its <c>BTL/BTLMON.BIN</c> sub-block 7 rate (<c>+0x78..+0x8C</c>, doubled by <c>Curse</c>).
    /// </summary>
    /// <summary>True when the most recent <see cref="TryInflictEnemyStatus"/> was blocked by retail enemy <c>Status Lock</c> (<c>BTLMON +0xBA</c> / <c>BuffBits &amp; 0x0100</c>).</summary>
    public bool LastEnemyStatusBlockedByLock { get; private set; }

    public bool TryInflictEnemyStatus(int enemyIndex, Wild3Status status)
    {
        LastEnemyStatusBlockedByLock = false;
        if (status == Wild3Status.None || !TryResolveEnemy(enemyIndex, out Wild3Enemy e)) return false;
        if (IsHorsebackBattle && (status & HorsebackBlockedStatuses) != Wild3Status.None) return false;
        // SCUS_972.03 0x0020AF50: Synchronized enemy (+0x279C != -1) skips direct status/debuff application.
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex)) return false;
        // SCUS_972.03 0x0020B7D8 (+0x26F9): Status Lock blocks Fallen as well as non-KO statuses.
        if (e.StatusLocked)
        {
            LastEnemyStatusBlockedByLock = true;
            return false;
        }
        // SCUS_972.03 0x0020F9C0..0x0020FA9C (Glass / Bronze==5 block all infliction) & 0x0020B738 (Bronze does not stack on re-infliction).
        if (e.Status.HasFlag(Wild3Status.Glass) || e.IsFullyBronzed
            || (status == Wild3Status.Bronze && e.BronzeStage > 0))
            return false;
        int rate = e.EffectiveStatusVulnerability(status);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) return false;
        if (status == Wild3Status.Fallen)
        {
            if (IsBossBattle) return false;
            e.Hp = 0;
            EvaluateOutcome();
            return true;
        }
        e.Status |= status;
        if (status == Wild3Status.Sleep) e.SleepTurns = RetailTemporaryStatusDuration(2);
        else if (status == Wild3Status.Paralysis) e.ParalysisTurns = RetailTemporaryStatusDuration(2);
        else if (status == Wild3Status.Confusion) e.ConfusionTurns = RetailTemporaryStatusDuration(2);
        else if (status == Wild3Status.Glass) { e.GlassTurns = 2; e.ClearAllBuffs(); }
        else if (status == Wild3Status.Bronze)
        {
            e.BronzeStage = Math.Clamp(e.BronzeStage + 1, 1, 5);
            if (e.BronzeStage >= 5) e.ClearAllBuffs();
        }
        return true;
    }

    /// <summary>Casts Reflect Arcana (retail Action #47, 36 FP, <c>SCUS_972.03 +0x26F8</c>) on <paramref name="targetMember"/>, bouncing enemy magic back for 3..6 turns.</summary>
    public bool PartyReflectArcana(int memberIndex, int targetMember, int fpCost = 36)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_reflecting.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_reflecting, targetMember); Turn++; return true;
    }

    /// <summary>Casts Valiant/Inspire Arcana (retail Action #48, 24 FP) on <paramref name="targetMember"/>, boosting ARM attack damage.</summary>
    public bool PartyInspireArcana(int memberIndex, int targetMember, int fpCost = 24)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_inspired.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_inspired, targetMember); _partyMagHalved.Remove(targetMember); SyncDrifterStateToBoundEnemies(targetMember); Turn++; return true;
    }

    /// <summary>
    /// Casts retail <c>Valiant</c> Arcana buff (<c>SCUS_972.03</c> Action #48, 24 FP, <c>0x0020D38C..0x0020D3AC</c>):
    /// adds flat <c>(MaxHP - HP)</c> damage to <paramref name="targetMember"/>'s physical attacks until KO or dispel.
    /// </summary>
    public bool PartyValiantBuffArcana(int memberIndex, int targetMember, int fpCost = 24)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_valiantBuff.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        // SCUS_972.03 0x0020AA3C..0x0020AA50: casting Valiant clears Hyper (0x26F0) and Element Attachment (0x2790).
        _hyper.Remove(targetMember);
        _attachedElement.Remove(targetMember);
        SetTimedBuff(_valiantBuff, targetMember);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Permanence</c> Arcana (<c>SCUS_972.03</c> Action #67, 48 FP, <c>0x0020AA54</c>, <c>0x00205718</c>):
    /// prevents active buffs on <paramref name="targetMember"/> from ticking down at end of turn until KO or Eraser.
    /// </summary>
    public bool PartyPermanenceArcana(int memberIndex, int targetMember, int fpCost = 48)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_permanence.Contains(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        _permanence.Add(targetMember);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Lucky</c> / <c>Hox Pox</c> Arcana (<c>SCUS_972.03</c> Action #49, 18 FP, <c>0x00207DC4</c>, <c>0x0020A804</c>):
    /// raises <paramref name="targetMember"/>'s Luck tier by +1 (clamped 0..4) and clears any Luck Down debuff.
    /// </summary>
    public bool PartyLuckUpArcana(int memberIndex, int targetMember, int fpCost = 18)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_partyLuckUpTurns.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_partyLuckUpTurns, targetMember);
        _partyLuckDownTurns.Remove(targetMember);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Sleep</c> Arcana (<c>SCUS_972.03</c> Action #42, 32 FP): puts <paramref name="enemyIndex"/> to
    /// sleep when <c>rand() % 100 &lt; EffectiveVulnerability(SleepRate)</c>.
    /// </summary>
    public bool PartySleepArcana(int memberIndex, int enemyIndex, int fpCost = 32)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.Asleep)) return false;
        _invisible.Remove(memberIndex);
        a.Fp -= effCost;
        LastEnemyStatusBlockedByLock = false;
        LastAttackNullifiedByTrait = false;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 8); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        if (IsHorsebackBattle) { Turn++; return false; }
        if (e.StatusLocked)
        {
            LastEnemyStatusBlockedByLock = true;
            Turn++;
            return false;
        }
        int rate = Math.Clamp(e.SleepRate, 0, 100);
        if (rate <= 0 || _random.Next(100) >= rate)
        {
            Turn++;
            return false;
        }
        e.Asleep = true;
        e.SleepTurns = RetailTemporaryStatusDuration(2);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Devastate</c> Arcana (<c>SCUS_972.03</c> Action #34, 20 FP, Power 4, non-elemental magic):
    /// deals <c>max(0, (MAG * (4 + NecronomiconRank) - MGR) * 3 / 4) * (80..119) / 100</c> with <c>#28 DEF Null</c> and <c>#37 SOS Power Boost</c>.
    /// </summary>
    public int PartyDevastateArcana(int memberIndex, int enemyIndex, int fpCost = 20, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastAttackDefNull = false;
        LastAttackNullifiedByTrait = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int effMDef = target.EffectiveMagicDefense;
        int necroRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Necronomicon));
        if (necroRank > 0) RecordPersonalSkillActivation(memberIndex, 45);
        int power = 4 + necroRank;
        int damage = Math.Max(0, (effMag * power * EnemyProtectMult(target) / 16 - effMDef) * 3 / 4) * (80 + _random.Next(40)) / 100;
        damage = ApplyRetailMagicDamageModifiers(memberIndex, actor, damage, overrideFp: castFp);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) damage = damage * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        if (target.Reflecting)
        {
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, actor, target, damage, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        damage = ApplyEnemyDamage(target, damage, isMagic: true);
        TotalDamageDealt += damage;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 34, hitLanded: damage > 0);
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>
    /// Casts retail <c>Familiar</c> Arcana (<c>SCUS_972.03</c> Action #52, 64 FP, Case 4 <c>0x00208AF0</c> / <c>0x00209190</c>):
    /// rolls <see cref="RetailFamiliarHitCount"/> hits based on Luck (<c>cap = 60 + luckTier * 10</c>), each dealing
    /// <c>max(0, (MAG * 2 - MGR) / 8) * (80..119) / 100</c>.
    /// </summary>
    public int PartyFamiliarArcana(int memberIndex, int enemyIndex, int fpCost = 64, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastAttackDefNull = false;
        LastAttackNullifiedByTrait = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        // SCUS_972.03 0x00209190..0x002092C8: #52 Familiar reads MAG*2 - target.MGR directly (bypasses Protect and #28 DEF Null).
        int effMDef = target.EffectiveMagicDefense;
        int hits = RetailFamiliarHitCount(LuckTierOf(memberIndex, actor), _random);
        LastFamiliarHits = hits;
        int perHitBase = ((effMag * 2 - effMDef) / 2) / 4;
        int totalDamage = 0;
        for (int h = 0; h < hits; h++)
            totalDamage += perHitBase * (80 + _random.Next(40)) / 100;
        if (totalDamage < 0) totalDamage = 0;
        totalDamage = ApplyRetailMagicDamageModifiers(memberIndex, actor, totalDamage, overrideFp: castFp);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) totalDamage = totalDamage * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        if (target.Reflecting)
        {
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, actor, target, totalDamage, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        totalDamage = ApplyEnemyDamage(target, totalDamage, isMagic: true);
        TotalDamageDealt += totalDamage;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 52, hitLanded: totalDamage > 0);
        Turn++;
        EvaluateOutcome();
        return totalDamage;
    }

    /// <summary>
    /// Casts retail <c>Turbulence</c> Arcana (<c>SCUS_972.03</c> Action #39, 12 FP, <c>0x00207CF4..0x00207D54</c>):
    /// doubles <paramref name="targetMember"/>'s <c>EVA</c> (<c>* 200 / 100</c>).
    /// </summary>
    public bool PartyTurbulenceArcana(int memberIndex, int targetMember, int fpCost = 12)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_turbulence.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_turbulence, targetMember); _partyEvaHalved.Remove(targetMember); SyncDrifterStateToBoundEnemies(targetMember); Turn++; return true;
    }

    /// <summary>
    /// Casts Attachment Arcana (retail Action #66, 24 FP, <c>SCUS_972.03 0x00213360..0x002133A4</c>),
    /// imbuing <paramref name="targetMember"/>'s physical ARM attacks with <paramref name="element"/>.
    /// </summary>
    public bool PartyAttachmentArcana(int memberIndex, int targetMember, Wild3Element element, int fpCost = 24)
    {
        if (element == Wild3Element.None) return false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember actor, out _, effCost) || !CanCastPartyArcana(actor)) return false;
        actor.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        // SCUS_972.03 0x0020EDDC..0x0020EDE8: casting Element Attachment always clears Hyper (0x26F0) and Valiant (0x26FE).
        _hyper.Remove(targetMember);
        _valiantBuff.Remove(targetMember);
        // SCUS_972.03 0x0020EDA8..0x0020EDB8: skips setting Attachment (+0x2790) when an Attachment is already active.
        if (_attachedElement.ContainsKey(targetMember))
        {
            Turn++;
            return false;
        }
        _attachedElement[targetMember] = element;
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts Arc Impulse (retail Action #65, 32 FP, Case 9 <c>SCUS_972.03 0x00209C20..0x00209EC0</c>):
    /// power scales by <c>3 * (1 + guardingAllyCount)</c> (<c>*(slot + 0x2798) == 1</c>, yielding 3/6/9/12).
    /// </summary>
    public int PartyArcImpulse(int memberIndex, int enemyIndex, int fpCost = 32, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastAttackDefNull = false;
        LastAttackNullifiedByTrait = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        // SCUS_972.03 0x00209CA8..0x00209D60: starts at 1 (caster) and adds +1 for each living ally currently in manual Guard (+0x2798 == 1, excluding #31 SOS Guard 2 & #25 Defender 3).
        int guardParticipants = 1;
        for (int i = 0; i < World.Party.Count; i++)
            if (i != memberIndex && IsPartyMemberOnField(i) && World.Party[i].Hp > 0 && IsMemberManualGuarding(i))
                guardParticipants++;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int effMDef = target.EffectiveMagicDefense;
        int damage = RetailArcImpulseDamage(effMag, effMDef, guardParticipants, 80 + _random.Next(40), false);
        damage = ApplyRetailMagicDamageModifiers(memberIndex, actor, damage, overrideFp: castFp);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) damage = damage * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        if (target.Reflecting)
        {
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, actor, target, damage, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        damage = ApplyEnemyDamage(target, damage, isMagic: true);
        TotalDamageDealt += damage;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 65, hitLanded: damage > 0);
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>
    /// Casts Dark Luceid (retail Action #71, 32 FP, Case 6 <c>SCUS_972.03 0x00209460..0x002096C8</c>):
    /// scales power by target's elemental resistance/immunity/absorb score.
    /// </summary>
    public int PartyDarkLuceid(int memberIndex, int enemyIndex, int fpCost = 32, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastAttackDefNull = false;
        LastAttackNullifiedByTrait = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int effMDef = target.EffectiveMagicDefense;
        int score = RetailDarkLuceidScore(target);
        int damage = RetailDarkLuceidDamage(effMag, effMDef, score, 80 + _random.Next(40), false);
        damage = ApplyRetailMagicDamageModifiers(memberIndex, actor, damage, overrideFp: castFp);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) damage = damage * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;
        if (target.Reflecting)
        {
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, actor, target, damage, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        damage = ApplyEnemyDamage(target, damage, isMagic: true);
        TotalDamageDealt += damage;
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 71, hitLanded: damage > 0);
        Turn++;
        EvaluateOutcome();
        return damage;
    }

    /// <summary>
    /// Casts Exploder (retail Action #68, 64 FP, <c>SCUS_972.03 0x0020E3A0..0x0020E464</c>):
    /// rolls target's <c>ExploderRate</c> (<c>BTLMON +0x74</c>) and transforms the target into a bomb (<c>+0x279A = 1</c>);
    /// when the armed target acts (<c>0x00157250</c> -> <c>0x001E26A0</c>), it detonates for <c>target.Hp / livingSameSideCount</c>
    /// to every other living ally on its side and instantly KOs itself.
    /// </summary>
    public bool PartyExploder(int memberIndex, int enemyIndex, int fpCost = 64)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        actor.Fp -= effCost;
        if (target.Reflecting)
        {
            ReflectPartyDebuffArcana(memberIndex, target, 9);
            Turn++;
            return false;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++;
            return false;
        }
        if (IsEnemyBlockedByGlassOrFullBronze(target)) { Turn++; return false; }
        int effRate = target.EffectiveVulnerability(target.ExploderRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++;
            return false;
        }
        target.ExploderArmed = true;
        _log.Add($"Transformed {target.Name}'s life force into explosives!");
        Turn++;
        return true;
    }

    /// <summary>
    /// Detonates a retail <c>#68 Exploder</c>-armed enemy (<c>SCUS_972.03 0x00157250</c> -> <c>0x001E26A0..0x001E2C2C</c>):
    /// deals <c>actor.Hp / livingEnemies</c> to every other living enemy and instantly KOs the exploding enemy.
    /// </summary>
    private int DetonateExploderOnEnemy(int enemyIndex)
    {
        Wild3Enemy actor = Enemies[enemyIndex];
        actor.ExploderArmed = false;
        int livingCount = 0;
        for (int i = 0; i < Enemies.Count; i++) if (Enemies[i].Alive) livingCount++;
        int blast = livingCount > 0 ? Math.Max(0, actor.Hp / livingCount) : 0;
        LastExploderDetonated = true;
        LastExploderBlastDamage = blast;
        for (int i = 0; i < Enemies.Count; i++)
        {
            if (i == enemyIndex || !Enemies[i].Alive) continue;
            Enemies[i].Hp = Math.Max(0, Enemies[i].Hp - blast);
            if (!Enemies[i].Alive)
            {
                Enemies[i].Status = Wild3Status.Fallen;
                Enemies[i].ExploderArmed = false;
            }
            TotalDamageDealt += blast;
        }
        actor.Hp = 0;
        actor.Status = Wild3Status.Fallen;
        _log.Add($"{actor.Name}'s fighting fury explodes!");
        return blast;
    }

    /// <summary>
    /// Retail <c>SCUS_972.03 0x00157250..0x00157308</c>: detonates an Exploder-armed (<c>+0x279A</c>) Drifter at the start of their turn
    /// unless they selected <see cref="Wild3BattleCommandKind.Reload"/> while already at full ammo.
    /// </summary>
    public bool TryDetonateArmedPartyExploder(int memberIndex, Wild3BattleCommandKind commandKind = Wild3BattleCommandKind.Attack)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || memberIndex < 0 || memberIndex >= World.Party.Count) return false;
        Wild3PartyMember actor = World.Party[memberIndex];
        if (!IsPartyMemberOnField(memberIndex) || actor.Hp <= 0) return false;
        if (!_partyExploderArmed.Contains(memberIndex)) return false;
        if (commandKind == Wild3BattleCommandKind.Reload && actor.Bullets >= actor.MaxBullets) return false;
        DetonateExploderOnParty(memberIndex);
        return true;
    }

    /// <summary>
    /// Detonates a retail <c>#68 Exploder</c>-armed party member (e.g. from Reflected Exploder, <c>SCUS_972.03 0x00157250</c> -> <c>0x001E26A0</c>):
    /// deals <c>actor.Hp / livingParty</c> to every other living Drifter and instantly KOs the exploding Drifter.
    /// </summary>
    private int DetonateExploderOnParty(int memberIndex)
    {
        Wild3PartyMember actor = World.Party[memberIndex];
        _partyExploderArmed.Remove(memberIndex);
        int livingCount = 0;
        for (int i = 0; i < World.Party.Count; i++) if (IsPartyMemberOnField(i) && World.Party[i].Hp > 0) livingCount++;
        int blast = livingCount > 0 ? Math.Max(0, actor.Hp / livingCount) : 0;
        LastExploderDetonated = true;
        LastExploderBlastDamage = blast;
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (i == memberIndex || !IsPartyMemberOnField(i) || World.Party[i].Hp <= 0) continue;
            Wild3PartyMember ally = World.Party[i];
            ally.Hp = Math.Max(0, ally.Hp - blast);
            TotalDamageTaken += blast;
            if (ally.Hp <= 0) ApplyPartyKoCleanup(i, ally);
        }
        actor.Hp = 0;
        ApplyPartyKoCleanup(memberIndex, actor);
        _log.Add($"{actor.Name}'s fighting fury explodes!");
        Turn++;
        EvaluateOutcome();
        return blast;
    }

    /// <summary>Casts Decelerate Arcana (retail Action #28, 8 FP), halving enemy RFX and stripping Slickster/Malik evasion blur (<c>SCUS_972.03 0x00245BA4/0x00246338/0x002466AC/0x002468E0</c>).</summary>
    public bool PartyDecelerateArcana(int memberIndex, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember a, effCost) || !CanCastPartyArcana(a)) return false;
        _invisible.Remove(memberIndex);
        bool anyUnSlowed = false;
        bool anyEvasionStrip = false;
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            Wild3Enemy e = _enemies[ei];
            if (!e.Alive) continue;
            if (!e.SpeedHalved) anyUnSlowed = true;
            if (GetBattleCounter(0) == 0 && ((FormationId is 53 or 78 or 97 && ei == 0) || (FormationId == 90 && ei == 2)))
                anyEvasionStrip = true;
        }
        if (!anyUnSlowed && !anyEvasionStrip) return false;
        a.Fp -= effCost;
        for (int ei = 0; ei < _enemies.Count; ei++)
        {
            Wild3Enemy e = _enemies[ei];
            if (!e.Alive) continue;
            if (!e.SpeedHalved) e.SpeedHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom);
            e.SpeedHalved = true;
            e.SpeedBoosted = false;
            e.SpeedBoostedTurns = 0;
            if (GetBattleCounter(0) == 0 && ((FormationId is 53 or 78 or 97 && ei == 0) || (FormationId == 90 && ei == 2)))
            {
                SetBattleCounter(0, 1);
                // SCUS_972.03 0x00245BB0 / 0x00241C3C: restores saved base EVA from BattleCounter[3].
                e.SetBaseStats(eva: GetBattleCounter(3));
                e.EvaBoosted = false;
                RecordBossGimmick(ei, $"{e.Name}'s speed blur vanished!");
            }
        }
        Turn++; return true;
    }

    /// <summary>
    /// Casts retail <c>Distortion</c> Arcana (<c>SCUS_972.03</c> Action #63, 24 FP, <c>0x0020A8D0..0x0020A988</c>):
    /// shields <paramref name="targetMember"/> with a damage-absorbing barrier of <c>MaxHp / 4</c> HP (cannot overwrite an active barrier).
    /// </summary>
    public bool PartyDistortionArcana(int memberIndex, int targetMember, int fpCost = 24)
    {
        if (GetBarrierHp(targetMember) > 0) return false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out Wild3PartyMember t, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        _barrierHp[targetMember] = Math.Max(1, EffectiveBattleMaxHp(t) / 4);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Status Lock</c> Arcana (<c>SCUS_972.03</c> Action #59, 38 FP, <c>0x0020A880..0x0020A8B8</c>):
    /// nullifies all non-KO status ailments on <paramref name="targetMember"/>.
    /// </summary>
    public bool PartyStatusLockArcana(int memberIndex, int targetMember, int fpCost = 38)
    {
        if (_statusLockBuff.ContainsKey(targetMember)) return false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        SetTimedBuff(_statusLockBuff, targetMember);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Weaken</c> Arcana (<c>SCUS_972.03</c> Action #57, 32 FP, <c>0x0020A240..0x0020A2FC</c>):
    /// overrides <paramref name="enemyIndex"/>'s affinity for <paramref name="element"/> to <see cref="Wild3Affinity.Weak"/>.
    /// </summary>
    public bool PartyWeakenArcana(int memberIndex, int enemyIndex, Wild3Element element, int fpCost = 32)
    {
        if (element == Wild3Element.None) return false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        a.Fp -= effCost;
        // SCUS_972.03 0x0014D8AC & 0x00468950[57] (Kind=1, SubKind=2): Weaken is reflectable and blocked by MagicImmune.
        if (e.Reflecting)
        {
            ReflectPartyDebuffArcana(memberIndex, e, 10, element);
            Turn++;
            return false;
        }
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, e, 0, isMagic: true, element);
            Turn++;
            return false;
        }
        if (IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        // SCUS_972.03 0x0020DC4C..0x0020DC5C: fails if target is already Weak to the chosen element.
        if (e.AffinityOf(element) == Wild3Affinity.Weak)
        {
            Turn++;
            return false;
        }
        int effRate = e.EffectiveVulnerability(e.WeakenRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++;
            return false;
        }
        e.SetElementAffinity(element, Wild3Affinity.Weak);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Vanish</c> Arcana (<c>SCUS_972.03</c> Action #53, 48 FP, <c>0x002097A0..0x00209C18</c>):
    /// attempts to instantly defeat <paramref name="enemyIndex"/> using <see cref="RetailVanishChance"/> (always fails on bosses).
    /// </summary>
    public bool PartyVanishArcana(int memberIndex, int enemyIndex, int fpCost = 48)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        int castFp = a.Fp;
        a.Fp -= effCost;
        // SCUS_972.03 0x00468950[53]: Kind=1, ActionSubKind=0x03 (Reflectable) + 0x0020D5D8 IsMagicImmune.
        if (e.Reflecting)
        {
            ReflectPartyDebuffArcana(memberIndex, e, 11, casterFp: castFp);
            Turn++;
            EvaluateOutcome();
            return false;
        }
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            Turn++;
            return false;
        }
        if (IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        int chance = RetailVanishChance(castFp, e, IsBossBattle, isSynchronized: _synchronizedEnemyToAlly.ContainsKey(enemyIndex), systemChronosActive: SystemChronosActive);
        bool vanished = chance > 0 && _random.Next(100) < chance;
        if (vanished) e.Hp = 0;
        Turn++;
        EvaluateOutcome();
        return vanished;
    }

    /// <summary>Casts retail <c>Eraser</c> Arcana (<c>SCUS_972.03</c> Action #43, 24 FP, <c>0x0020DA68..0x0020DB28</c>) on an enemy, clearing active buffs and overrides.</summary>
    public bool PartyDispelArcana(int memberIndex, int enemyIndex, int fpCost = 24)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        a.Fp -= effCost;
        // SCUS_972.03 0x00468950[43]: ActionSubKind=0x07 bypasses Reflect, but 0x0020D5D8 blocks Kind=1 on IsMagicImmune.
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            Turn++;
            return false;
        }
        int effRate = e.EffectiveVulnerability(e.EraserRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++;
            return false;
        }
        // SCUS_972.03 0x0020DAA0..0x0020DAE4: fails when all 32 buff/debuff bytes (+0x26F0..+0x270F) are 0;
        // clears only buffs & debuffs (preserves Weaken element overrides +0x2730 and Synchronizer link +0x279C).
        if (!e.HasAnyDispellableBuff && !e.HasAnyActiveDebuff)
        {
            Turn++;
            return false;
        }
        e.ClearAllBuffs();
        e.ClearAllDebuffs();
        EvaluateRetailStoryBattleTriggers();
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Curse</c> Arcana (<c>SCUS_972.03</c> Action #72, 48 FP, <c>0x002082E4..0x00208638</c>):
    /// halves <paramref name="enemyIndex"/>'s resistance to status/Arcana effects (doubling vulnerability %, capped at 100%).
    /// </summary>
    public bool PartyCurseArcana(int memberIndex, int enemyIndex, int fpCost = 48)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a) || (!e.Reflecting && e.Cursed)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        a.Fp -= effCost;
        if (e.Reflecting) { ReflectPartyDebuffArcana(memberIndex, e, 7); Turn++; return false; }
        if (e.IsMagicImmune) { LastAttackNullifiedByTrait = true; Turn++; return false; }
        if (_synchronizedEnemyToAlly.ContainsKey(enemyIndex) || IsEnemyBlockedByGlassOrFullBronze(e)) { Turn++; return false; }
        e.Cursed = true;
        e.CursedTurns = RetailDebuffDuration(2, _buffDurationRandom);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>Requiem</c> Arcana (<c>SCUS_972.03</c> Action #60, 24 FP, <c>0x0020B890..0x0020B924</c>):
    /// instantly defeats Undead enemies using <c>BTLMON.BIN</c> sub-block 7 <c>+0x66</c> (<see cref="Wild3Enemy.UndeadRate"/>).
    /// </summary>
    public bool PartyRequiemArcana(int memberIndex, int enemyIndex, int fpCost = 24)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        a.Fp -= effCost;
        // SCUS_972.03 0x00468950[60]: Kind=1, ActionSubKind=0x02 (Reflectable) + 0x0020D5D8 IsMagicImmune.
        if (e.Reflecting)
        {
            ReflectPartyDebuffArcana(memberIndex, e, 12);
            Turn++;
            EvaluateOutcome();
            return false;
        }
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            Turn++;
            return false;
        }
        // SCUS_972.03 0x0020B738..0x0020B924: Glass (+10006) and Full Bronze (+10009 == 5) block #60 Requiem.
        int effRate = (e.Status.HasFlag(Wild3Status.Glass) || e.IsFullyBronzed) ? 0 : e.EffectiveVulnerability(e.UndeadRate);
        bool slain = effRate > 0 && (effRate >= 100 || _random.Next(100) < effRate);
        if (slain) e.Hp = 0;
        Turn++;
        EvaluateOutcome();
        return slain;
    }

    /// <summary>
    /// Casts retail <c>Synchronizer</c> Arcana (<c>SCUS_972.03</c> Action #62, 48 FP, <c>0x0020E2B0..0x0020E36C</c>):
    /// binds <paramref name="enemyIndex"/> to <paramref name="memberIndex"/> using <see cref="Wild3Enemy.SynchronizerRate"/>
    /// (fails if already bound).
    /// </summary>
    public bool PartySynchronizerArcana(int memberIndex, int enemyIndex, int fpCost = 48)
    {
        // SCUS_972.03 0x0020E26C: Horseback (0x58E340 & 0x8000) and vehicle battles block #62 Synchronizer.
        if (IsLombardiaBattle || IsSandcraftBattle || IsHorsebackBattle) return false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return false;
        if (!e.Reflecting && _synchronizedEnemyToAlly.ContainsKey(enemyIndex)) return false;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        a.Fp -= effCost;
        // SCUS_972.03 0x00468950[62]: Kind=1, ActionSubKind=0x02 (Reflectable; 0x0020E28C/0x0020E2FC rejects party/self) + 0x0020D5D8 IsMagicImmune.
        if (e.Reflecting)
        {
            Turn++;
            return false;
        }
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            Turn++;
            return false;
        }
        int effRate = e.EffectiveVulnerability(e.SynchronizerRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++;
            return false;
        }
        _synchronizedEnemyToAlly[enemyIndex] = memberIndex;
        LastSynchronizedMirroredStatus = Wild3Status.None;
        SyncDrifterStateToBoundEnemies(memberIndex);
        Turn++;
        return true;
    }

    /// <summary>Casts retail <c>Eraser</c> Arcana (<c>SCUS_972.03</c> Action #43, 24 FP, <c>0x0020DA68..0x0020DB28</c>) on an ally, clearing all active Arcana buff slots.</summary>
    public bool PartyEraserAllyArcana(int memberIndex, int targetMember, int fpCost = 24)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        // SCUS_972.03 0x0020DAA0..0x0020DAE4: succeeds only when target has at least one buff (+0x26F0..+0x26FF) or debuff (+0x2700..+0x270F),
        // clearing only those 32 bytes (preserving Accelerator, Attachment +0x2790, Distortion +0x2796, and SOS Invisible +0x279A).
        if (!PartyMemberHasBuff(targetMember) && !PartyMemberHasDebuff(targetMember))
        {
            Turn++;
            return false;
        }
        ClearPartyEraserBuffsAndDebuffs(targetMember);
        Turn++;
        return true;
    }

    public bool PartyRemedyArcana(int memberIndex, int targetMember, int fpCost = 32)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out Wild3PartyMember t, effCost) || !CanCastPartyArcana(a) || t.Status == Wild3Status.None) return false;
        Wild3Status cleared = t.Status & FilterRetailStatusCureMaskForParty(targetMember, ~Wild3Status.None);
        if (cleared == Wild3Status.None) return false;
        a.Fp -= effCost; t.Status &= ~cleared; ClearPartyStatusTracking(targetMember, cleared); Turn++; return true;
    }

    /// <summary>
    /// Casts retail <c>Revive</c> Arcana (<c>SCUS_972.03</c> Action #36, 8 FP, Case 2 <c>0x00210628..0x00210748</c>):
    /// revives a KO'd ally with <c>1</c> HP (<c>-1</c> at <c>0x210714</c>) and clears status ailments.
    /// </summary>
    public bool PartyReviveArcana(int memberIndex, int targetMember, int fpCost = 8)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember a, effCost) || !CanCastPartyArcana(a) || targetMember < 0 || targetMember >= World.Party.Count) return false;
        Wild3PartyMember t = World.Party[targetMember];
        if (t.Hp > 0) return false;
        a.Fp -= effCost; t.Hp = 1; t.Status = Wild3Status.None; ClearPartyStatusTracking(targetMember, ~Wild3Status.None); Turn++; return true;
    }


    /// <summary>
    /// Casts retail <c>Magnarize</c> Arcana (<c>Action #61</c>, 32 FP, Case 5 <c>0x210824</c>): deals non-elemental
    /// magic damage with power <c>casterFp / 25 + 2</c> (excluding <c>+FP%</c> double-scaling per <c>0x213AB0</c>).
    /// </summary>
    public int PartyMagnarizeArcana(int memberIndex, int enemyIndex, int fpCost = 32, bool allowBossIntercept = true)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return 0;
        int power = RetailMagnarizePower(World.Party[memberIndex].Fp);
        return PartyArcana(memberIndex, enemyIndex, fpCost, Wild3Element.None, power, allowBossIntercept: allowBossIntercept, skipFpScaling: true, forceNonElemental: true, bypassProtect: true, skipNecronomicon: true, incomingActionId: 61);
    }

    /// <summary>
    /// Casts retail <c>Copy Ability</c> Arcana (<c>SCUS_972.03</c> Action #58, 64 FP, <c>0x0020DCC4..0x0020E098</c>):
    /// checks Reflect (<c>0x0020DCDC</c> self-target fail) and <c>IsMagicImmune</c> (<c>0x0020D5D8</c>), rolls target
    /// <see cref="Wild3Enemy.CopyAbilityRate"/> (doubled by Curse), and copies the monster's retail copyable skills
    /// (<c>ActionSubKind &amp; 1</c> at <c>0x0020DE84</c>) without dealing HP damage (<c>Power = 0</c>).
    /// Returns the number of copied abilities (<c>&gt; 0</c> on success, <c>0</c> on miss/immunity/no copyable actions).
    /// </summary>
    public int PartyCopyAbilityArcana(int memberIndex, int enemyIndex, int fpCost = 64)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        LastAttackNullifiedByTrait = false;
        actor.Fp -= effCost;
        // SCUS_972.03 0x00468950[58]: Kind=1, ActionSubKind=0x02 (Reflectable -> 0x0020DCDC self-target fails cleanly) + 0x0020D5D8 IsMagicImmune.
        if (target.Reflecting)
        {
            Turn++;
            return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            Turn++;
            return 0;
        }
        int rate = target.EffectiveVulnerability(target.CopyAbilityRate);
        if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate))
        {
            Turn++;
            return 0;
        }
        var copiedIds = new List<int>(Wild3PartyMember.MaxCopiedEnemyPowers);
        // SCUS_972.03 0x0020DE84: retail copies enemy actions whose ActionSubKind (+0x0A) bit 0 is set (matching the 98 DescriptionIndex > 0 Enemy Powers).
        bool hasRetailCopyables = false;
        if (Actions.Count > 0)
        {
            foreach (int aid in target.ActionIds)
                if (GetActionRecord(aid) is { } r && ((r.ActionSubKind & 1) != 0 || r.DescriptionIndex > 0)) { hasRetailCopyables = true; break; }
        }
        foreach (int aid in target.ActionIds)
        {
            if (aid <= 0) continue;
            Wild3ActionRecord? aidRec = GetActionRecord(aid);
            if (hasRetailCopyables && aidRec is not { } rec) continue;
            if (hasRetailCopyables && ((aidRec!.Value.ActionSubKind & 1) == 0 && aidRec.Value.DescriptionIndex <= 0)) continue;
            if (!copiedIds.Contains(aid) && copiedIds.Count < Wild3PartyMember.MaxCopiedEnemyPowers)
                copiedIds.Add(aid);
        }
        if (copiedIds.Count > 0) actor.SetCopiedEnemyPowers(copiedIds);
        Turn++;
        return copiedIds.Count;
    }

    /// <summary>True when the most recent <see cref="PartyUseCopiedEnemyPower"/> succeeded (including heals, buffs, debuffs, statuses, Eraser, Grav, and damage).</summary>
    public bool LastCopiedPowerSucceeded { get; private set; }
    /// <summary>Total HP healed across allies by the most recent <see cref="PartyUseCopiedEnemyPower"/> heal skill (e.g. #31/#762 Heal).</summary>
    public int LastCopiedPowerHealedHp { get; private set; }
    /// <summary>Summary message from the most recent <see cref="PartyUseCopiedEnemyPower"/> call.</summary>
    public string LastCopiedPowerSummary { get; private set; } = "";

    /// <summary>
    /// Casts a monster skill previously stored via <see cref="PartyCopyAbilityArcana"/> (<c>Enemy Power</c>,
    /// <c>SCUS_972.03 0x002E3604</c>), executing all 98 retail <c>0x00468950</c> copyable skill categories:
    /// ally heals (<c>#31/#762</c>), party buffs (<c>#26/#27/#39/#40/#47/#64/#757/#758/#768/#769/#775/#777</c>),
    /// enemy debuffs (<c>#28/#35/#41/#759/#765/#770</c>), Eraser (<c>#43/#772</c>), Grav (<c>#44</c>),
    /// 34 status ailment skills (<c>#42/#53/#281..#299/#389/#470..#478</c>), SF=32 missing-HP drain, and elemental/non-elemental magic.
    /// </summary>
    public int PartyUseCopiedEnemyPower(int memberIndex, int actionId, int enemyIndex, int allyTargetIndex = -1)
    {
        LastCopiedPowerSucceeded = false;
        LastCopiedPowerHealedHp = 0;
        LastCopiedPowerSummary = "";
        LastAttackNullifiedByTrait = false;
        LastDrainBackfireDamage = 0;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        LastAttackDefNull = false;
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return 0;
        Wild3PartyMember actor = World.Party[memberIndex];
        if (actor.Hp <= 0 || !CanCastPartyArcana(actor)) return 0;
        bool hasAction = false;
        foreach (int id in actor.CopiedEnemyPowerIds) if (id == actionId) { hasAction = true; break; }
        if (!hasAction) return 0;
        Wild3ActionRecord? rec = GetActionRecord(actionId);
        int rawCost = rec?.FpMin ?? 12;
        int effCost = ResolveArcanaCost(memberIndex, rawCost);
        if (actor.Fp < effCost || Outcome != Wild3BattleOutcome.Ongoing) return 0;

        // 1. Ally-targeted healing Enemy Powers (#31 Heal single ally, #762 Heal all allies; supports L1/R1 cross-target onto enemy via allyTargetIndex == -2).
        if (rec is { IsHeal: true, TargetsSelfOrAllies: true })
        {
            if (allyTargetIndex == -2 && !rec.Value.TargetsAllAllies && enemyIndex >= 0 && enemyIndex < Enemies.Count && Enemies[enemyIndex].Alive)
            {
                if (rec.Value.Kind == 1 && Enemies[enemyIndex].IsMagicImmune)
                {
                    _invisible.Remove(memberIndex);
                    actor.Fp -= effCost;
                    LastAttackNullifiedByTrait = true;
                    LastCopiedPowerSummary = $"{Enemies[enemyIndex].Name} nullified magic!";
                    Turn++;
                    return 0;
                }
                int healPow = Math.Max(1, (int)rec.Value.Power);
                int mag = Math.Max(1, EffectivePartyMagicWithMedium(memberIndex, actor, useSpellPower: false));
                int amount = Math.Max(1, ((mag * healPow * 3) / 2) * (80 + _random.Next(40)) / 100);
                int res = PartyHealEnemy(memberIndex, enemyIndex, amount, fpCost: effCost);
                LastCopiedPowerSucceeded = res != 0;
                LastCopiedPowerSummary = res > 0 ? $"{actor.Name} healed {Enemies[enemyIndex].Name}!" : $"{actor.Name}'s heal struck Undead {Enemies[enemyIndex].Name}!";
                return res < 0 ? -res : 0;
            }
            actor.Fp -= effCost;
            int healMag = Math.Max(1, EffectivePartyMagicWithMedium(memberIndex, actor, useSpellPower: false));
            int healMul = Math.Max(1, (int)rec.Value.Power);
            int sorceryRank = SkillRank(actor, Wild3PersonalSkill.Sorcery);
            int totalHealed = 0;
            int startIdx = rec.Value.TargetsAllAllies ? 0 : Math.Clamp(allyTargetIndex >= 0 ? allyTargetIndex : memberIndex, 0, World.Party.Count - 1);
            int endIdx = rec.Value.TargetsAllAllies ? World.Party.Count - 1 : startIdx;
            bool hasCorpseRing = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
            bool corpseDropped = false;
            for (int pi = startIdx; pi <= endIdx; pi++)
            {
                Wild3PartyMember pm = World.Party[pi];
                if (pm.Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(pi)) continue;
                if (hasCorpseRing)
                {
                    // SCUS_972.03 0x0015CBEC..0x0015CC34: holding #146 Corpse Ring reverses ally healing to 1 HP.
                    ApplyCorpseRingDropToOneOnParty(pi, pm);
                    corpseDropped = true;
                    continue;
                }
                if (pm.Status.HasFlag(Wild3Status.Disease)) continue;
                int maxHp = EffectiveBattleMaxHp(pm);
                int roll = 80 + _random.Next(40);
                int heal = Math.Max(1, ((healMag * healMul * 3) / 2) * roll / 100);
                if (sorceryRank > 0) heal = heal * (100 + sorceryRank * 15) / 100;
                int before = pm.Hp;
                pm.Hp = Math.Min(maxHp, pm.Hp + heal);
                SyncSosExitAfterHeal(pi, pm);
                totalHealed += Math.Max(0, pm.Hp - before);
            }
            LastCopiedPowerHealedHp = totalHealed;
            LastCopiedPowerSucceeded = true;
            LastCopiedPowerSummary = corpseDropped
                ? $"{actor.Name}'s Corpse Ring reversed Heal to 1 HP!"
                : totalHealed > 0
                    ? $"{actor.Name} restored {totalHealed} HP!"
                    : $"{actor.Name} cast Heal!";
            Turn++;
            return 0;
        }

        // 2. Party-targeted buff Enemy Powers (#26/#757 Shield, #27/#758 Protect, #39/#768 Turbulence, #40/#769 Quick, #47/#775 Reflect, #64/#777 Hyper).
        if (rec is { BuffBits: > 0, TargetsSelfOrAllies: true })
        {
            actor.Fp -= effCost;
            ushort bb = rec.Value.BuffBits;
            bool isShieldGroup = bb == 0x0001 && rec.Value.Kind == 0; // SCUS_972.03 #757 Shield (Group)
            int startIdx = (rec.Value.TargetsAllAllies || isShieldGroup) ? 0 : Math.Clamp(allyTargetIndex >= 0 ? allyTargetIndex : memberIndex, 0, World.Party.Count - 1);
            int endIdx = (rec.Value.TargetsAllAllies || isShieldGroup) ? World.Party.Count - 1 : startIdx;
            for (int pi = startIdx; pi <= endIdx; pi++)
            {
                if (World.Party[pi].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(pi)) continue;
                if (((bb & 0x0002) != 0 || isShieldGroup) && !_shielded.ContainsKey(pi)) { SetTimedBuff(_shielded, pi); _partyFragile.Remove(pi); }
                if ((bb & 0x0004) != 0 && !_inspired.ContainsKey(pi)) { SetTimedBuff(_inspired, pi); _partyMagHalved.Remove(pi); }
                if ((bb & 0x0008) != 0 && !_protected.ContainsKey(pi)) { SetTimedBuff(_protected, pi); _partyFeebleMind.Remove(pi); }
                if ((bb & 0x0001) != 0 && !isShieldGroup && !_hyper.ContainsKey(pi)) { SetTimedBuff(_hyper, pi); _valiantBuff.Remove(pi); _attachedElement.Remove(pi); _partyAtkHalved.Remove(pi); }
                if ((bb & 0x0010) != 0 && !_turbulence.ContainsKey(pi)) { SetTimedBuff(_turbulence, pi); _partyEvaHalved.Remove(pi); }
                if ((bb & 0x0020) != 0 && !_hasted.ContainsKey(pi)) { SetTimedBuff(_hasted, pi); _partySlowed.Remove(pi); }
                if ((bb & 0x0040) != 0 && !_partyLuckUpTurns.ContainsKey(pi)) { SetTimedBuff(_partyLuckUpTurns, pi); _partyLuckDownTurns.Remove(pi); }
                if ((bb & 0x0080) != 0 && !_reflecting.ContainsKey(pi)) SetTimedBuff(_reflecting, pi);
                if ((bb & 0x0100) != 0 && !_statusLockBuff.ContainsKey(pi)) SetTimedBuff(_statusLockBuff, pi);
                // SCUS_972.03 0x0020A79C..0x0020AAAC: high-byte BuffBits (0x0400 Distortion, 0x0800 Permanence, 0x1000 Replay, 0x2000 Valiant, 0x4000 AIM Up).
                if ((bb & 0x0400) != 0 && _barrierHp.GetValueOrDefault(pi) <= 0) _barrierHp[pi] = Math.Max(1, EffectiveBattleMaxHp(World.Party[pi]) / 4);
                if ((bb & 0x0800) != 0) _permanence.Add(pi);
                if ((bb & 0x1000) != 0) _replaying.Add(pi);
                if ((bb & 0x2000) != 0 && !_valiantBuff.ContainsKey(pi)) { SetTimedBuff(_valiantBuff, pi); _hyper.Remove(pi); _attachedElement.Remove(pi); }
                if ((bb & 0x4000) != 0 && !_partyAimUpTurns.ContainsKey(pi)) { SetTimedBuff(_partyAimUpTurns, pi); _partyAimHalved.Remove(pi); }
                SyncDrifterStateToBoundEnemies(pi);
            }
            LastCopiedPowerSucceeded = true;
            LastCopiedPowerSummary = $"{actor.Name} bolstered the party!";
            Turn++;
            return 0;
        }

        ClearLastBossIntercept();
        if (!(rec?.TargetsAll ?? false)) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: rec is { Kind: 0 }, incomingActionId: actionId);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out actor, out Wild3Enemy target, effCost)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        bool hitsAll = rec?.TargetsAll ?? false;

        var enemyIndices = new List<int>(hitsAll ? Enemies.Count : 1);
        if (hitsAll)
        {
            for (int ei = 0; ei < Enemies.Count; ei++)
                if (Enemies[ei].Alive) enemyIndices.Add(ei);
        }
        else
        {
            enemyIndices.Add(enemyIndex);
        }

        // 3. Enemy dispel Enemy Powers (#43/#772 Eraser: ActionSubKind == 7, BuffBits == 0).
        if (rec is { ActionSubKind: 7, BuffBits: 0, Power: 0, TargetsSelfOrAllies: false })
        {
            int dispelled = 0;
            foreach (int ei in enemyIndices)
            {
                Wild3Enemy e = Enemies[ei];
                if (rec.Value.Kind == 1 && e.IsMagicImmune) { LastAttackNullifiedByTrait = true; continue; }
                int rate = e.EffectiveVulnerability(e.EraserRate);
                if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) continue;
                bool hadAny = e.HasAnyActiveBuff || e.AttackHalved || e.DefenseHalved || e.MagicHalved || e.MagicDefenseHalved || e.EvaHalved || e.SpeedHalved || e.AimHalved || e.Cursed;
                if (hadAny)
                {
                    e.ClearAllBuffs();
                    e.ClearAllDebuffs();
                    dispelled++;
                }
            }
            LastCopiedPowerSucceeded = dispelled > 0;
            LastCopiedPowerSummary = dispelled > 0 ? $"{actor.Name} erased enemy buffs!" : $"{actor.Name}'s Eraser had no effect!";
            Turn++;
            return 0;
        }

        // 4. Enemy debuff Enemy Powers (#28/#759 Decelerate, #35/#765 Fragile, #41/#770 Feeble Mind).
        if (rec is { DebuffBits: > 0, Power: 0, TargetsSelfOrAllies: false })
        {
            ushort db = rec.Value.DebuffBits;
            int applied = 0;
            foreach (int ei in enemyIndices)
            {
                Wild3Enemy e = Enemies[ei];
                if (rec.Value.IsReflectable && e.Reflecting)
                {
                    if ((db & 0x0001) != 0) ReflectPartyDebuffArcana(memberIndex, e, 0);
                    if ((db & 0x0002) != 0) ReflectPartyDebuffArcana(memberIndex, e, 1);
                    if ((db & 0x0004) != 0) ReflectPartyDebuffArcana(memberIndex, e, 2);
                    if ((db & 0x0008) != 0) ReflectPartyDebuffArcana(memberIndex, e, 3);
                    if ((db & 0x0010) != 0) ReflectPartyDebuffArcana(memberIndex, e, 4);
                    if ((db & 0x0020) != 0) ReflectPartyDebuffArcana(memberIndex, e, 5);
                    if ((db & 0x0040) != 0) ReflectPartyDebuffArcana(memberIndex, e, 13);
                    if ((db & 0x0080) != 0) ReflectPartyDebuffArcana(memberIndex, e, 7);
                    if ((db & 0x0100) != 0) ReflectPartyDebuffArcana(memberIndex, e, 6);
                    continue;
                }
                if (rec.Value.Kind == 1 && e.IsMagicImmune) { LastAttackNullifiedByTrait = true; continue; }
                bool hitAny = false;
                bool Roll(int baseRate) { int r = Math.Clamp(baseRate, 0, 100); return r > 0 && (r >= 100 || _random.Next(100) < r); }
                if ((db & 0x0001) != 0 && !e.AttackHalved && Roll(e.AttDownRate)) { e.AttackHalved = true; e.AttackHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.Charged = false; e.ChargedTurns = 0; hitAny = true; }
                if ((db & 0x0002) != 0 && !e.DefenseHalved && Roll(e.DefDownRate)) { e.DefenseHalved = true; e.DefenseHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.DefenseBoosted = false; e.DefenseBoostedTurns = 0; hitAny = true; }
                if ((db & 0x0004) != 0 && !e.MagicHalved && Roll(e.MagDownRate)) { e.MagicHalved = true; e.MagicHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.MagicBoosted = false; e.MagicBoostedTurns = 0; hitAny = true; }
                if ((db & 0x0008) != 0 && !e.MagicDefenseHalved && Roll(e.MgrDownRate)) { e.MagicDefenseHalved = true; e.MagicDefenseHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.MagicDefenseBoosted = false; e.MagicDefenseBoostedTurns = 0; hitAny = true; }
                if ((db & 0x0010) != 0 && !e.EvaHalved && Roll(e.EvaDownRate)) { e.EvaHalved = true; e.EvaHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.EvaBoosted = false; e.EvaBoostedTurns = 0; hitAny = true; }
                if ((db & 0x0020) != 0 && !e.SpeedHalved && Roll(e.RfxDownRate)) { e.SpeedHalved = true; e.SpeedHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.SpeedBoosted = false; e.SpeedBoostedTurns = 0; hitAny = true; }
                // SCUS_972.03 0x0020AE98..0x0020AED8: Curse (0x0080) applies without resistance roll when not already cursed.
                if ((db & 0x0080) != 0 && !e.Cursed) { e.Cursed = true; e.CursedTurns = RetailDebuffDuration(2, _buffDurationRandom); hitAny = true; }
                if ((db & 0x0100) != 0 && !e.AimHalved && Roll(e.AimDownRate)) { e.AimHalved = true; e.AimHalvedTurns = RetailDebuffDuration(2, _buffDurationRandom); e.AimBoosted = false; e.AimBoostedTurns = 0; hitAny = true; }
                if (hitAny) applied++;
            }
            LastCopiedPowerSucceeded = applied > 0;
            LastCopiedPowerSummary = applied > 0 ? $"{actor.Name} weakened the enemy!" : $"{actor.Name}'s debuff was resisted!";
            Turn++;
            return 0;
        }

        // 5. Pure status ailment Enemy Powers (33 skills: #42/#771 Sleep, #53/#776 Vanish, #281..#299, #389, #470..#478).
        if (rec is { Power: 0, SpecialFormula: 0, TargetsSelfOrAllies: false } && rec.Value.InflictStatusMask != Wild3Status.None)
        {
            Wild3Status mask = rec.Value.InflictStatusMask;
            int inflicted = 0;
            foreach (int ei in enemyIndices)
            {
                Wild3Enemy e = Enemies[ei];
                if (rec.Value.IsReflectable && e.Reflecting)
                {
                    if (mask.HasFlag(Wild3Status.Fallen)) ReflectPartyDebuffArcana(memberIndex, e, 11, casterFp: castFp);
                    if (mask.HasFlag(Wild3Status.Sleep)) ReflectPartyDebuffArcana(memberIndex, e, 8);
                    Wild3Status other = mask & ~(Wild3Status.Fallen | Wild3Status.Sleep);
                    if (other != Wild3Status.None && !IsPartyFullyBronzed(memberIndex) && !actor.Status.HasFlag(Wild3Status.Glass)
                        && !RetailArcanaBlockerTriggers(actor.Fp, SkillRank(actor, Wild3PersonalSkill.ArcanaBlocker)))
                    {
                        foreach (Wild3Status bit in new[] { Wild3Status.Amnesia, Wild3Status.Disease, Wild3Status.Poison, Wild3Status.Misery, Wild3Status.Paralysis, Wild3Status.Glass, Wild3Status.Confusion, Wild3Status.Bronze })
                            if (other.HasFlag(bit)) TryApplyContactStatusToParty(memberIndex, bit);
                    }
                    continue;
                }
                if (rec.Value.Kind == 1 && e.IsMagicImmune) { LastAttackNullifiedByTrait = true; continue; }
                if (ApplyStatusMaskToEnemy(ei, mask)) inflicted++;
            }
            LastCopiedPowerSucceeded = inflicted > 0;
            LastCopiedPowerSummary = inflicted > 0 ? $"{actor.Name} afflicted the enemy with {mask}!" : $"{actor.Name}'s status attack had no effect!";
            Turn++;
            EvaluateOutcome();
            return 0;
        }

        // 6. Gravity Enemy Power (#44 Grav, SF=3).
        if (rec is { SpecialFormula: 3 })
        {
            int gravTotal = 0;
            int gravMag = EffectivePartyMagicWithMedium(memberIndex, actor);
            foreach (int ei in enemyIndices)
            {
                Wild3Enemy e = Enemies[ei];
                if (!e.Alive) continue;
                if (rec.Value.IsReflectable && e.Reflecting)
                {
                    int refDmg = RetailGravDamage(actor.Hp, gravMag);
                    LastPartyArcanaReflectedDamage += ApplyReflectedPartyArcana(memberIndex, actor, e, refDmg, Wild3Element.None, 0);
                    continue;
                }
                if (rec.Value.Kind == 1 && e.IsMagicImmune) { LastAttackNullifiedByTrait = true; continue; }
                // SCUS_972.03 0x00208D20: Grav checks GravRate (+0x2754) directly with no IsBossBattle override.
                int rate = e.EffectiveVulnerability(e.GravRate);
                if (rate <= 0 || (rate < 100 && _random.Next(100) >= rate)) continue;
                int half = RetailGravDamage(e.Hp, gravMag);
                int hit = ApplyEnemyDamage(e, half, wakeSleep: true, isMagic: true);
                gravTotal += hit;
            }
            TotalDamageDealt += gravTotal;
            LastCopiedPowerSucceeded = gravTotal > 0;
            LastCopiedPowerSummary = gravTotal > 0 ? $"{actor.Name} crushed enemy HP for {gravTotal}!" : $"{actor.Name}'s Grav had no effect!";
            Turn++;
            EvaluateOutcome();
            return gravTotal;
        }

        // 7. Damaging Enemy Powers (elemental/non-elemental magic, SF=32 missing-HP drain, DrainsHp, CureStatusMask #240 Bright Blast,
        // ZoneBoostsElement, Necronomicon, Sorcery, SOS Power Boost, DEF Null, Enemy Reflect bounce, & boss per-hit gimmicks).
        int basePower = Math.Max(1, (int)(rec?.Power ?? 3));
        Wild3Element elem = rec is { } r ? PrimaryElementOf(r.ElementBits) : Wild3Element.None;
        bool isMagicEp = rec?.IsMagicAttack ?? true;
        bool isArcanaEp = rec is null || rec.Value.Kind == 1;
        // SCUS_972.03 0x0020D7EC..0x0020D888: #45 Necronomicon applies strictly to Kind == 1 Arcana, NOT Kind == 2 Enemy Powers.
        int epNecroRank = isMagicEp && isArcanaEp ? Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Necronomicon)) : 0;
        if (epNecroRank > 0) RecordPersonalSkillActivation(memberIndex, 45);
        int power = basePower + epNecroRank;
        bool drainsHp = rec?.DrainsHp ?? false;
        bool isSf32 = rec is { SpecialFormula: 32 };
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, actor);
        int dmgSorceryRank = SkillRank(actor, Wild3PersonalSkill.Sorcery);
        // SCUS_972.03 0x002104A8: #28 DEF Null (-0x703C) applies ONLY to ActionKind == 0 (Physical), never magic/Arcana/Kind==2.
        bool defNull = !isSf32 && !isMagicEp && TryRollDefNull(actor);
        int totalDmg = 0;
        foreach (int ei in enemyIndices)
        {
            Wild3Enemy e = Enemies[ei];
            if (!e.Alive) continue;
            int targetHpBefore = e.Hp;
            int hit;
            if (isSf32)
            {
                int missingHp = Math.Max(1, EffectiveBattleMaxHp(actor) - actor.Hp);
                if (rec is { Kind: 1 } && e.IsMagicImmune) { LastAttackNullifiedByTrait = true; continue; }
                hit = ApplyEnemyDamage(e, missingHp, wakeSleep: true, isMagic: isMagicEp);
            }
            else
            {
                int effDefStat = defNull ? 0 : (isMagicEp ? e.EffectiveMagicDefense : e.EffectiveDefense);
                int mDefBuff = isMagicEp ? EnemyProtectMult(e) : EnemyShieldMult(e);
                int statVal = isMagicEp ? effMag : effAtk;
                // SCUS_972.03 0x00212A54..0x00212BD4 (Kind==1 Arcana: *3/4) vs 0x00212C38..0x00212E58 (Kind==2 Enemy Power: no *3/4).
                int rawCore = isMagicEp && isArcanaEp
                    ? Math.Max(0, (statVal * power * mDefBuff / 16 - effDefStat) * 3 / 4)
                    : Math.Max(0, statVal * power * mDefBuff / 16 - effDefStat);
                int baseDmg = rawCore * (80 + _random.Next(40)) / 100;
                if (isMagicEp)
                {
                    // Elemental zone 2.0x/0.25x is applied in ApplyElementalHit (and below on Reflect bounce).
                    baseDmg = ApplyRetailMagicDamageModifiers(memberIndex, actor, baseDmg, overrideFp: castFp);
                    if (dmgSorceryRank > 0) baseDmg = baseDmg * (100 + dmgSorceryRank * 15) / 100;
                    // SCUS_972.03 0x0014D8AC..0x0014DC20: Reflect bounces Kind==1 Arcana without +0x0A&0x04 BEFORE 0x0020D5D8 IsMagicImmune.
                    if ((rec is null || rec.Value.IsReflectable) && e.Reflecting)
                    {
                        int bounced = ApplyReflectedPartyArcana(memberIndex, actor, e, baseDmg, elem, SkillRank(actor, Wild3PersonalSkill.Weakness));
                        LastPartyArcanaReflectedDamage += bounced;
                        LastCopiedPowerSummary = $"{e.Name} reflected Enemy Power for {bounced}!";
                        continue;
                    }
                    if ((rec is null || rec.Value.Kind == 1) && e.IsMagicImmune)
                    {
                        LastAttackNullifiedByTrait = true;
                        ApplyRetailBossPerHitOnEnemy(ei, e, 0, isMagic: true, elem);
                        continue;
                    }
                }
                else
                {
                    // SCUS_972.03 0x00213A7C..0x00213DA0: physical copied Enemy Powers apply retail additive physical modifiers
                    // (+FP%, Hyper +100%, ElementNull +50%, ElementAbsorb +100%, #37 SOS Power Boost, Valiant +(MaxHP-HP)).
                    int epSosPow = IsInBattleSos(actor) ? SkillRank(actor, Wild3PersonalSkill.SosPowerBoost) : 0;
                    if (epSosPow > 0) RecordPersonalSkillActivation(memberIndex, 37);
                    int epValiant = _valiantBuff.ContainsKey(memberIndex) ? Math.Max(0, EffectiveBattleMaxHp(actor) - actor.Hp) : 0;
                    baseDmg = RetailAdditiveDamageBonus(
                        baseDmg,
                        isHyper: _hyper.ContainsKey(memberIndex),
                        sosPowerRank: epSosPow,
                        isInSos: IsInBattleSos(actor),
                        valiantMissingHp: epValiant,
                        isElementNullBoost: GetElementNullBoostTurns(memberIndex) > 0,
                        isElementAbsorbBoost: GetElementAbsorbBoostTurns(memberIndex) > 0,
                        attackerFp: castFp);
                }
                // SCUS_972.03 0x0015C970: Zone 9 ResistanceField (/5) applies strictly to Kind==1 Arcana & Kind==3 Summons, NOT Kind==2 Enemy Powers.
                bool bypassZone9 = isMagicEp && !isArcanaEp;
                if (drainsHp)
                {
                    // SCUS_972.03 0x0015CC34 (#146 Corpse Ring), 0x00213E5C..0x00213EE8 (Undead reversal & caster Disease).
                    if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0) { hit = 0; }
                    else if (e.IsUndeadBody)
                    {
                        int backfire = Math.Min(actor.Hp, Math.Min(Math.Max(1, actor.Level) * 1000, Math.Min(100_000, baseDmg)));
                        if (ActiveFieldZone == Wild3BattleFieldZone.ResistanceField && isArcanaEp && backfire > 0) backfire /= 5;
                        if (e.Status.HasFlag(Wild3Status.Disease)) backfire = 0;
                        if (backfire > 0)
                        {
                            e.Hp = Math.Min(e.MaxHp, e.Hp + backfire);
                            actor.Hp = Math.Max(0, actor.Hp - backfire);
                            LastDrainBackfireDamage += backfire;
                            TotalDamageTaken += backfire;
                            _log.Add($"HP drain backfired on {actor.Name} for {backfire}!");
                            if (actor.Hp <= 0) ApplyPartyKoCleanup(memberIndex, actor);
                        }
                        hit = 0;
                    }
                    else if (actor.Status.HasFlag(Wild3Status.Disease)) { hit = 0; }
                    else
                    {
                        bool bypassMagImm = rec is { Kind: not 1 };
                        hit = ApplyElementalHit(Math.Min(e.Hp, baseDmg), elem, e, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: isMagicEp, casterMemberIndex: memberIndex, bypassMagicImmune: bypassMagImm, bypassFieldZonePenalty: bypassZone9);
                        if (hit > 0) ApplyPartyHpDrain(memberIndex, e, hit, Math.Min(hit, targetHpBefore));
                    }
                }
                else
                {
                    bool bypassMagImm = rec is { Kind: not 1 };
                    hit = ApplyElementalHit(baseDmg, elem, e, SkillRank(actor, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: isMagicEp, casterMemberIndex: memberIndex, bypassMagicImmune: bypassMagImm, bypassFieldZonePenalty: bypassZone9);
                }
            }
            if (rec is { } rCure && rCure.CureStatusMask != Wild3Status.None && e.Alive)
            {
                Wild3Status ec = FilterRetailStatusCureMaskForEnemy(e, rCure.CureStatusMask);
                e.Status &= ~ec;
                if (ec.HasFlag(Wild3Status.Bronze)) e.BronzeStage = 0;
            }
            if (rec is { } rInf && rInf.InflictStatusMask != Wild3Status.None && e.Alive)
                ApplyStatusMaskToEnemy(ei, rInf.InflictStatusMask);
            // SCUS_972.03 0x0020FB24..0x0020FC9C -> 0x001FE840: Flags0 & 0x04 cancels enemy's queued turn if caster RFX >= enemy RFX.
            if (rec is { CancelsTargetTurn: true } && e.Alive && !e.Status.HasFlag(Wild3Status.Glass) && !e.IsFullyBronzed
                && !(e.MonsterId == 405 && ei == 1) && EffectivePartyReflex(memberIndex) >= e.EffectiveReflex)
                _canceledEnemyTurnsThisRound.Add(ei);
            ApplyRetailBossPerHitOnEnemy(ei, e, hit, isMagic: isMagicEp, elem);
            if (!e.Alive && elem != Wild3Element.None)
            {
                ushort killBits = ElementBitsOf(elem);
                if (killBits != 0) _elementalKillBits[ei] = killBits;
            }
            totalDmg += hit;
        }
        TotalDamageDealt += totalDmg;
        LastCopiedPowerSucceeded = totalDmg > 0;
        Turn++;
        EvaluateOutcome();
        return totalDmg;
    }

    private bool ApplyStatusMaskToEnemy(int enemyIndex, Wild3Status mask)
    {
        if (mask == Wild3Status.None || enemyIndex < 0 || enemyIndex >= Enemies.Count || !Enemies[enemyIndex].Alive) return false;
        Wild3Enemy e = Enemies[enemyIndex];
        bool any = false;
        Wild3Status[] bits =
        [
            Wild3Status.Amnesia, Wild3Status.Disease, Wild3Status.Poison, Wild3Status.Sleep,
            Wild3Status.Misery, Wild3Status.Paralysis, Wild3Status.Glass, Wild3Status.Confusion,
            Wild3Status.Bronze, Wild3Status.Fallen,
        ];
        foreach (Wild3Status bit in bits)
        {
            if (!mask.HasFlag(bit) || !e.Alive) continue;
            if (bit == Wild3Status.Sleep)
            {
                if (IsHorsebackBattle || e.Asleep || e.Status.HasFlag(Wild3Status.Glass) || e.IsFullyBronzed) continue;
                if (e.StatusLocked) { LastEnemyStatusBlockedByLock = true; continue; }
                int rate = Math.Clamp(e.SleepRate, 0, 100);
                if (rate > 0 && (rate >= 100 || _random.Next(100) < rate))
                {
                    e.Asleep = true;
                    e.SleepTurns = RetailTemporaryStatusDuration(2);
                    any = true;
                }
            }
            else if (TryInflictEnemyStatus(enemyIndex, bit))
            {
                any = true;
            }
        }
        return any;
    }

    /// <summary>
    /// Casts retail <c>#54 Replay</c> Arcana (<c>SCUS_972.03 0x00468950 buff=0x1000</c>, 100 FP:
    /// <c>"Repeat the previous command at the end of your turn."</c>).
    /// </summary>
    public bool PartyReplayBuffArcana(int memberIndex, int targetMember, int fpCost = 100)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        // SCUS_972.03 0x0020E6AC..0x0020E914: Replay cannot target self, an already-Replaying ally, an incapacitated/Confused ally, or a non-caster during System Chronos.
        if (memberIndex == targetMember
            || _replaying.Contains(targetMember)
            || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out Wild3PartyMember target, effCost)
            || !CanCastPartyArcana(a))
            return false;
        if (IsPartyIncapacitatedToAct(targetMember, target)
            || target.Status.HasFlag(Wild3Status.Confusion)
            || (SystemChronosActive && SystemChronosCasterIndex >= 0 && targetMember != SystemChronosCasterIndex))
            return false;
        a.Fp -= effCost;
        _replaying.Add(targetMember);
        Turn++;
        return true;
    }

    /// <summary>
    /// Casts retail <c>#51 Randomizer</c> Arcana (<c>SCUS_972.03 0x002D5A40[26]</c>, 6 FP):
    /// invokes a random Arcana currently in the caster's equipped Mediums at 0 extra FP regardless of its normal FP cost,
    /// falling back to a random elemental cast when the caster holds no other equipped Medium Arcana.
    /// </summary>
    public int PartyRandomizerArcana(int memberIndex, int enemyIndex, int fpCost = 6, bool extension = false, bool partyWidePool = false)
    {
        LastRandomizerArcanaKind = null;
        LastRandomizerArcanaSummary = "";
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, effCost) || !CanCastPartyArcana(actor)) return 0;
        // SCUS_972.03 0x00150004..0x0015025C & 0x0024BF50 / 0x0024C020:
        // #51 Randomizer pools from caster's equipped Mediums; Act#179 Ark Scepter pools from all living allies' equipped Mediums.
        // Both exclude exactly #51 Randomizer, #55 Escape, #56 Reset, #57 Weaken, and #66 Attachment.
        var pool = new List<Wild3ArcanaSpell>(16);
        var seenKinds = new HashSet<Wild3ArcanaKind>();
        if (partyWidePool)
        {
            for (int pi = 0; pi < World.Party.Count; pi++)
            {
                if (!IsPartyMemberOnField(pi)) continue;
                Wild3PartyMember m = World.Party[pi];
                if (m.Hp <= 0) continue;
                foreach (Wild3ArcanaSpell sp in Wild3Catalog.ResolveMemberArcana(m, World))
                {
                    if (sp.Kind is Wild3ArcanaKind.Randomizer or Wild3ArcanaKind.Escape or Wild3ArcanaKind.Reset or Wild3ArcanaKind.Weaken or Wild3ArcanaKind.Attachment) continue;
                    if (seenKinds.Add(sp.Kind)) pool.Add(sp);
                }
            }
        }
        else
        {
            foreach (Wild3ArcanaSpell sp in Wild3Catalog.ResolveMemberArcana(actor, World))
            {
                if (sp.Kind is Wild3ArcanaKind.Randomizer or Wild3ArcanaKind.Escape or Wild3ArcanaKind.Reset or Wild3ArcanaKind.Weaken or Wild3ArcanaKind.Attachment) continue;
                if (seenKinds.Add(sp.Kind)) pool.Add(sp);
            }
        }
        if (pool.Count > 0)
        {
            actor.Fp -= effCost;
            Wild3ArcanaSpell chosen = pool[_random.Next(pool.Count)];
            // SCUS_972.03 0x001500C0..0x00150154: casts chosen Arcana at 0 extra FP using caster's real remaining FP (no fake FP=100 boost).
            Wild3ArcanaOutcome res = ExecuteArcanaSpell(memberIndex, chosen with { FpCost = 0 }, enemyIndex, allyIndex: memberIndex, extension: extension);
            LastRandomizerArcanaKind = chosen.Kind;
            LastRandomizerArcanaSummary = res.Summary;
            return res.Succeeded ? Math.Max(1, res.Magnitude) : 1;
        }
        ReadOnlySpan<Wild3Element> elems = [Wild3Element.Fire, Wild3Element.Ice, Wild3Element.Earth, Wild3Element.Wind, Wild3Element.Water, Wild3Element.Thunder, Wild3Element.Light, Wild3Element.Dark];
        Wild3Element picked = elems[_random.Next(elems.Length)];
        int dmg = PartyArcana(memberIndex, enemyIndex, fpCost, picked, 2);
        LastRandomizerArcanaKind = Wild3ArcanaKind.Randomizer;
        LastRandomizerArcanaSummary = $"{actor.Name} casts Randomizer ({picked}) for {dmg}!";
        return dmg;
    }

    /// <summary>
    /// Casts retail <c>Reset</c> Arcana (<c>Action #56</c>, 100 FP): clears active battle buffs/debuffs and resets turn state.
    /// </summary>
    private void ApplyResetFieldAndStatus()
    {
        _protected.Clear();
        _shielded.Clear();
        _hasted.Clear();
        _reflecting.Clear();
        _hyper.Clear();
        _valiantBuff.Clear();
        _turbulence.Clear();
        _permanence.Clear();
        _replaying.Clear();
        _statusLockBuff.Clear();
        _barrierHp.Clear();
        _partyAimUpTurns.Clear();
        _partyLuckUpTurns.Clear();
        _partyLuckDownTurns.Clear();
        _attachedElement.Clear();
        _elementNullBoostTurns.Clear();
        _elementAbsorbBoostTurns.Clear();
        _synchronizedEnemyToAlly.Clear();
        _invisible.Clear();
        _inspired.Clear();
        _fullGuarding.Clear();
        _partyAtkHalved.Clear();
        _partyFragile.Clear();
        _partyMagHalved.Clear();
        _partyFeebleMind.Clear();
        _partyEvaHalved.Clear();
        _partySlowed.Clear();
        _partyAimHalved.Clear();
        _partyCursed.Clear();
        _partyExploderArmed.Clear();
        _partyWeakenedElements.Clear();
        LastExploderDetonated = false;
        LastExploderBlastDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        _burningAfroEnemies.Clear();
        ActiveFieldZone = Wild3BattleFieldZone.None;
        FieldZoneTurnsRemaining = 0;
        BattleFlagBit0Set = false;
        foreach (Wild3Enemy e in Enemies)
        {
            e.ExploderArmed = false;
            e.ClearAllDebuffs();
            e.Status = Wild3Status.None;
            e.ClearAllBuffs();
        }
    }

    /// <summary>
    /// Casts retail <c>#56 Reset</c> Arcana (<c>SCUS_972.03 0x002D5A40[31]</c>: <c>"Restart current battle."</c>, 100 FP):
    /// strips all battle buffs/debuffs/zones and restarts the current encounter from Round 1 with battle-start party and enemy state.
    /// </summary>
    public bool PartyResetArcana(int memberIndex, int fpCost = 100)
    {
        LastBattleResetTriggered = false;
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor, effCost) || !CanCastPartyArcana(actor, isResetArcana: true)) return false;
        actor.Fp -= effCost;
        RestoreRetailBattleEntrySnapshot(isGimelCoinRetry: false);
        LastBattleResetTriggered = true;
        return true;
    }

    /// <summary>Executes a Guardian Medium <paramref name="spell"/> for <paramref name="memberIndex"/>, routing to the corresponding elemental, healing, buff, or debuff Arcana handler.</summary>
    public Wild3ArcanaOutcome ExecuteArcanaSpell(int memberIndex, Wild3ArcanaSpell spell, int enemyIndex, int allyIndex = -1, bool extension = false)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count)
            return new Wild3ArcanaOutcome(false, 0, false, "Invalid caster.");
        Wild3PartyMember actor = World.Party[memberIndex];
        int resolveAlly(bool needFallen = false, bool needStatus = false)
        {
            if (allyIndex >= 0 && allyIndex < World.Party.Count) return allyIndex;
            int best = memberIndex;
            for (int i = 0; i < World.Party.Count; i++)
            {
                if (!IsPartyMemberOnField(i)) continue;
                Wild3PartyMember m = World.Party[i];
                if (needFallen) { if (m.Hp <= 0) return i; }
                else if (needStatus) { if (m.Hp > 0 && m.Status != Wild3Status.None) return i; }
                else if (m.Hp > 0 && (World.Party[best].Hp <= 0 || m.Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(m)) < World.Party[best].Hp * 100 / Math.Max(1, EffectiveBattleMaxHp(World.Party[best]))))
                    best = i;
            }
            return best;
        }

        if (IsHeartbroken(actor))
            return new Wild3ArcanaOutcome(false, 0, spell.TargetsAlly, $"{actor.Name}: Heartbroken...");
        if (IsArcanaSealedByEnemy || (ActiveFieldZone == Wild3BattleFieldZone.AntiArcanaZone && spell.Kind != Wild3ArcanaKind.Reset))
            return new Wild3ArcanaOutcome(false, 0, spell.TargetsAlly, "Arcana is sealed!");

        Wild3ActionRecord? retailAction = GetActionRecord(Wild3Catalog.ArcanaActionId(spell.Kind));
        int fpCost = retailAction is { FpMin: > 0 } ? retailAction.Value.FpMin : spell.FpCost;
        int spellPower = retailAction is { Power: > 0 } ? retailAction.Value.Power : ArcanaPower;

        if (extension)
            return ExecuteExtendedArcanaSpell(memberIndex, spell, enemyIndex, fpCost, spellPower);

        switch (spell.Kind)
        {
            case Wild3ArcanaKind.Cremate:
            case Wild3ArcanaKind.Refrigerate:
            case Wild3ArcanaKind.Vortex:
            case Wild3ArcanaKind.Pressure:
            case Wild3ArcanaKind.Petrify:
            case Wild3ArcanaKind.Inspire:
            case Wild3ArcanaKind.Spectre:
            case Wild3ArcanaKind.DarkMatter:
            {
                int dmg = PartyArcana(memberIndex, enemyIndex, fpCost, spell.Element, spellPower);
                if (dmg <= 0 && LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                {
                    string aff = LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100 ? "ACTIVE!" : "IMMUNE!";
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was {aff}");
                }
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                if (dmg <= 0)
                    return new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name} (has {actor.Fp} FP)!");
                string affTag = LastElementalAffinity == Wild3Affinity.Weak ? " WEAK!" : LastElementalAffinity == Wild3Affinity.Resist ? " RESIST" : "";
                string extTag = extension && LivingEnemyCount >= 2 ? "Extension " : "";
                return new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {extTag}{spell.Name} ({spell.Element}) for {dmg}{affTag}!");
            }
            case Wild3ArcanaKind.Heal:
            {
                int target = resolveAlly();
                int healed = PartyHealArcana(memberIndex, target, fpCost);
                return healed > 0
                    ? new Wild3ArcanaOutcome(true, healed, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (+{healed} HP)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Revive:
            {
                int target = resolveAlly(needFallen: true);
                return PartyReviveArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, World.Party[target].Hp, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} needs {fpCost} FP and a fallen ally!");
            }
            case Wild3ArcanaKind.Clearance:
            {
                int target = resolveAlly(needStatus: true);
                return PartyRemedyArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} needs {fpCost} FP and an afflicted ally!");
            }
            case Wild3ArcanaKind.Protect:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyProtectArcana(memberIndex, fpCost, target)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (MGR Up)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Shield:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyShieldArcana(memberIndex, fpCost, target)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (DEF Up)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Quicken:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyQuickArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (RFX Up)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Reflect:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyReflectArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Valiant:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyValiantBuffArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (Valiant)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Fragile:
                return PartyFragileArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts {spell.Name} (Target DFP Halved)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            case Wild3ArcanaKind.FeebleMind:
                return PartyFeebleMindArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts {spell.Name} (Target MGR Halved)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            case Wild3ArcanaKind.Slow:
                return PartySlowArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts {spell.Name} (Target RFX Halved)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            case Wild3ArcanaKind.Decelerate:
                return PartyDecelerateArcana(memberIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts {spell.Name} (All Foes RFX Halved)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            case Wild3ArcanaKind.Eraser:
                return PartyDispelArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts {spell.Name} (Enemy Buffs Dispelled)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            case Wild3ArcanaKind.Analyze:
            {
                int effCost = ResolveArcanaCost(memberIndex, fpCost);
                if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out _, out _, effCost))
                    return new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {effCost} FP and a valid target for {spell.Name}!");
                actor.Fp -= effCost;
                Turn++;
                Wild3EnemyAnalysis info = AnalyzeEnemy(enemyIndex)!.Value;
                return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} analyzes {info.Name} (HP {info.Hp}/{info.MaxHp})!");
            }
            case Wild3ArcanaKind.Devastate:
            {
                int dmg = PartyDevastateArcana(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Turbulence:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyTurbulenceArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (EVA 2x)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Sleep:
                return PartySleepArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} puts target to Sleep!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} missed or needs {fpCost} FP!");
            case Wild3ArcanaKind.Grav:
            {
                int dmg = PartyGravity(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} resisted or needs {fpCost} FP!");
            }
            case Wild3ArcanaKind.Lucky:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyLuckUpArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (LUCK Up)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Pickpocket:
            {
                int effCost = ResolveArcanaCost(memberIndex, fpCost);
                if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out _, out Wild3Enemy pickTarget, effCost) || !CanCastPartyArcana(actor))
                    return new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {effCost} FP for {spell.Name}!");
                _invisible.Remove(memberIndex);
                LastAttackNullifiedByTrait = false;
                actor.Fp -= effCost;
                // SCUS_972.03 0x00468950[50] (Kind=1, ActionSubKind=0x02): Reflectable (0x14D92C -> 0x208E94 party-slot no-op) and blocked by IsMagicImmune (0x20D5A0).
                if (pickTarget.Reflecting)
                {
                    Turn++;
                    return new Wild3ArcanaOutcome(true, 0, false, $"{pickTarget.Name} reflected {actor.Name}'s {spell.Name}!");
                }
                if (pickTarget.IsMagicImmune)
                {
                    LastAttackNullifiedByTrait = true;
                    Turn++;
                    return new Wild3ArcanaOutcome(true, 0, false, $"{pickTarget.Name} nullified {spell.Name}!");
                }
                // SCUS_972.03 0x00246BE4: F#102 Siegfried #50 Pickpocket seals his #449 Teardrop AI slot (cond=23) and sets c0=1.
                if (FormationId == 102 && enemyIndex == 0 && GetBattleCounter(0) == 0)
                {
                    SetBattleCounter(0, 1);
                    _siegfriedTeardropSealed = true;
                    RecordBossGimmick(enemyIndex, $"{pickTarget.Name}'s Teardrop was sealed!");
                }
                Turn++;
                int stolen = RollStealFromEnemy(pickTarget);
                return stolen >= 0
                    ? new Wild3ArcanaOutcome(true, stolen, false, $"{actor.Name} stole item #{stolen}!")
                    : new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} came up empty.");
            }
            case Wild3ArcanaKind.Randomizer:
            {
                int dmg = PartyRandomizerArcana(memberIndex, enemyIndex, fpCost);
                string rSum = LastRandomizerArcanaSummary.Length > 0 ? LastRandomizerArcanaSummary : $"{actor.Name} casts {spell.Name} for {dmg}!";
                return dmg > 0 || LastRandomizerArcanaKind.HasValue || LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100
                    ? new Wild3ArcanaOutcome(true, dmg, false, rSum)
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Familiar:
            {
                int dmg = PartyFamiliarArcana(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Vanish:
                return PartyVanishArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} banished the target!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} failed or needs {fpCost} FP!");
            case Wild3ArcanaKind.Replay:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : -1;
                if (target < 0)
                {
                    for (int i = 0; i < World.Party.Count; i++)
                        if (i != memberIndex && IsPartyMemberOnField(i) && World.Party[i].Hp > 0) { target = i; break; }
                }
                return target >= 0 && PartyReplayBuffArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{World.Party[target].Name}'s action repeats after each turn!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active, self, or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Escape:
            {
                int effCost = ResolveArcanaCost(memberIndex, fpCost);
                // SCUS_972.03 0x00208C20..0x00208D10 & 0x0020E8A8..0x0020EBCC: Escape Arcana requires CanCastPartyArcana,
                // !Confusion, !SystemChronos (or Chronos caster), !IsBossBattle, and rand()%100 < actor.Fp.
                if (!TryResolvePartyMember(memberIndex, out _, effCost)
                    || !CanCastPartyArcana(actor)
                    || actor.Status.HasFlag(Wild3Status.Confusion)
                    || (SystemChronosActive && memberIndex != SystemChronosCasterIndex))
                    return new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} failed or needs {effCost} FP!");
                int castFp = actor.Fp;
                actor.Fp -= effCost;
                Turn++;
                if (IsBossBattle || castFp <= 0 || (castFp < 100 && _random.Next(100) >= castFp))
                    return new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} failed!");
                return Escape()
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} escaped with {spell.Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} failed!");
            }
            case Wild3ArcanaKind.Reset:
                return PartyResetArcana(memberIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} cast {spell.Name} — battle restarted from Round 1!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            case Wild3ArcanaKind.Weaken:
            {
                // SCUS_972.03 0x001E8658..0x001E867C & 0x001E8CA0..0x001E8CA4: #57 Weaken requires >= 1 equipped elemental Arcana unless an explicit element override was supplied.
                IReadOnlyList<Wild3Element> availWk = GetAvailableArcanaElements(memberIndex);
                if (spell.Element == Wild3Element.None && availWk.Count == 0)
                    return new Wild3ArcanaOutcome(false, 0, false, "No elements available.");
                Wild3Element weakElem = spell.Element != Wild3Element.None ? spell.Element : availWk[0];
                return PartyWeakenArcana(memberIndex, enemyIndex, weakElem, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} weakened target to {weakElem}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} resisted or needs {fpCost} FP!");
            }
            case Wild3ArcanaKind.CopyAbility:
            {
                int copied = PartyCopyAbilityArcana(memberIndex, enemyIndex, fpCost);
                return copied > 0
                    ? new Wild3ArcanaOutcome(true, copied, false, $"{actor.Name} copied {copied} enemy ability(s)!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} resisted or needs {fpCost} FP!");
            }
            case Wild3ArcanaKind.StatusLock:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyStatusLockArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Requiem:
                return PartyRequiemArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} laid the undead target to rest!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} failed or needs {fpCost} FP!");
            case Wild3ArcanaKind.Magnarize:
            {
                int dmg = PartyMagnarizeArcana(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Synchronizer:
                return PartySynchronizerArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} synchronized with the target!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} resisted or needs {fpCost} FP!");
            case Wild3ArcanaKind.Distortion:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyDistortionArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, GetBarrierHp(target), true, $"{actor.Name} shields {World.Party[target].Name} with {spell.Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Hyper:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyHyper(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts {spell.Name} on {World.Party[target].Name} (ATT 2x)!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.ArcImpulse:
            {
                int dmg = PartyArcImpulse(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Attachment:
            {
                // SCUS_972.03 0x001E8658..0x001E867C & 0x001E8CA0..0x001E8CA4: #66 Attachment requires >= 1 equipped elemental Arcana unless an explicit element override was supplied.
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                IReadOnlyList<Wild3Element> availAt = GetAvailableArcanaElements(memberIndex);
                if (spell.Element == Wild3Element.None && availAt.Count == 0)
                    return new Wild3ArcanaOutcome(false, 0, true, "No elements available.");
                Wild3Element attElem = spell.Element != Wild3Element.None ? spell.Element : availAt[0];
                return PartyAttachmentArcana(memberIndex, target, attElem, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} imbues {World.Party[target].Name} with {attElem}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Permanence:
            {
                int target = allyIndex >= 0 && allyIndex < World.Party.Count ? allyIndex : memberIndex;
                return PartyPermanenceArcana(memberIndex, target, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} locks {World.Party[target].Name}'s buffs with {spell.Name}!")
                    : new Wild3ArcanaOutcome(false, 0, true, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Exploder:
            {
                bool armed = PartyExploder(memberIndex, enemyIndex, fpCost);
                return armed
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} transforms the target into a bomb with {spell.Name}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} had no effect (or needs {fpCost} FP)!");
            }
            case Wild3ArcanaKind.Lifedrain:
            {
                int dmg = PartyLifeDrain(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.DarkLuceid:
            {
                int dmg = PartyDarkLuceid(memberIndex, enemyIndex, fpCost);
                if (LastPartyArcanaReflectedDamage > 0 || LastDistortionBarrierAbsorbed > 0)
                    return new Wild3ArcanaOutcome(true, 0, false, LastPartyArcanaReflectedDamage > 0
                        ? $"{Enemies[enemyIndex].Name} reflected {spell.Name} back at {actor.Name} for {LastPartyArcanaReflectedDamage}!"
                        : $"{Enemies[enemyIndex].Name} reflected {spell.Name}, absorbed by Distortion Barrier ({LastDistortionBarrierAbsorbed})!");
                if (LastAttackNullifiedByTrait)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s {spell.Name} was IMMUNE!");
                return dmg > 0
                    ? new Wild3ArcanaOutcome(true, dmg, false, $"{actor.Name} casts {spell.Name} for {dmg}!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{actor.Name} needs {fpCost} FP for {spell.Name}!");
            }
            case Wild3ArcanaKind.Curse:
                return PartyCurseArcana(memberIndex, enemyIndex, fpCost)
                    ? new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} cursed the target!")
                    : new Wild3ArcanaOutcome(false, 0, false, $"{spell.Name} unavailable (active or needs {fpCost} FP)!");
            default:
                return new Wild3ArcanaOutcome(false, 0, false, $"Unknown Arcana {spell.Name}.");
        }
    }

    private Wild3ArcanaOutcome ExecuteExtendedArcanaSpell(int memberIndex, Wild3ArcanaSpell spell, int enemyIndex, int fpCost, int spellPower)
    {
        Wild3PartyMember actor = World.Party[memberIndex];
        if (actor.Status.HasFlag(Wild3Status.Misery))
            return new Wild3ArcanaOutcome(false, 0, spell.TargetsAlly, $"{actor.Name} cannot use Extension while afflicted with Misery!");
        int totalExtCost = ExtensionForceFpCost + ResolveArcanaCost(memberIndex, fpCost);
        if (!TryResolvePartyMember(memberIndex, out _, totalExtCost) || !CanCastPartyArcana(actor))
            return new Wild3ArcanaOutcome(false, 0, spell.TargetsAlly, $"{actor.Name} cannot cast Extension {spell.Name} (needs {totalExtCost} FP)!");

        int turnBefore = Turn;
        switch (spell.Kind)
        {
            case Wild3ArcanaKind.Cremate:
            case Wild3ArcanaKind.Refrigerate:
            case Wild3ArcanaKind.Vortex:
            case Wild3ArcanaKind.Pressure:
            case Wild3ArcanaKind.Petrify:
            case Wild3ArcanaKind.Inspire:
            case Wild3ArcanaKind.Spectre:
            case Wild3ArcanaKind.DarkMatter:
            {
                if (LivingEnemyCount <= 0)
                    return new Wild3ArcanaOutcome(false, 0, false, $"No targets for Extension {spell.Name}.");
                int totalDmg = 0;
                int totalReflected = 0;
                int totalBarrierAbsorbed = 0;
                bool anyNullified = false;
                int hits = 0;
                Wild3Affinity bestAff = Wild3Affinity.Normal;
                for (int ei = 0; ei < Enemies.Count; ei++)
                {
                    if (!Enemies[ei].Alive || Outcome != Wild3BattleOutcome.Ongoing) continue;
                    int d = PartyArcana(memberIndex, ei, fpCost: 0, element: spell.Element, power: spellPower, allowBossIntercept: false);
                    totalDmg += d;
                    totalReflected += LastPartyArcanaReflectedDamage;
                    totalBarrierAbsorbed += LastDistortionBarrierAbsorbed;
                    if (LastAttackNullifiedByTrait) anyNullified = true;
                    hits++;
                    if (LastElementalAffinity == Wild3Affinity.Weak) bestAff = Wild3Affinity.Weak;
                    else if (bestAff == Wild3Affinity.Normal && LastElementalAffinity != Wild3Affinity.Normal) bestAff = LastElementalAffinity;
                }
                if (hits == 0)
                    return new Wild3ArcanaOutcome(false, 0, false, $"No targets for Extension {spell.Name}.");
                actor.Fp = Math.Max(0, actor.Fp - totalExtCost);
                Turn = turnBefore + 1;
                LastElementalAffinity = bestAff;
                LastPartyArcanaReflectedDamage = totalReflected;
                LastDistortionBarrierAbsorbed = totalBarrierAbsorbed;
                LastAttackNullifiedByTrait = anyNullified;
                if (totalDmg <= 0 && (totalReflected > 0 || totalBarrierAbsorbed > 0))
                    return new Wild3ArcanaOutcome(true, 0, false, totalReflected > 0
                        ? $"Extension {spell.Name} was reflected back at {actor.Name} for {totalReflected}!"
                        : $"Extension {spell.Name} was reflected and absorbed by Distortion Barrier ({totalBarrierAbsorbed})!");
                if (totalDmg <= 0 && anyNullified)
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s Extension {spell.Name} was IMMUNE!");
                if (totalDmg <= 0 && bestAff is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                {
                    string aff = bestAff == Wild3Affinity.Absorb ? "ABSORBED!" : bestAff is Wild3Affinity.Active50 or Wild3Affinity.Active100 ? "ACTIVE!" : "IMMUNE!";
                    return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s Extension {spell.Name} was {aff}");
                }
                string affTag = bestAff == Wild3Affinity.Weak ? " WEAK!" : bestAff == Wild3Affinity.Resist ? " RESIST" : "";
                return new Wild3ArcanaOutcome(true, totalDmg, false, $"{actor.Name} casts Extension {spell.Name} ({spell.Element}) for {totalDmg}{affTag}!");
            }
            case Wild3ArcanaKind.Heal:
            {
                int totalHealed = 0;
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i)) totalHealed += PartyHealArcana(memberIndex, i, fpCost: 0);
                if (totalHealed <= 0)
                    return new Wild3ArcanaOutcome(false, 0, true, $"Extension {spell.Name} has no injured allies to heal!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, totalHealed, true, $"{actor.Name} casts Extension {spell.Name} on all allies (+{totalHealed} total HP)!");
            }
            case Wild3ArcanaKind.Revive:
            {
                int revived = 0, totalHp = 0;
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (IsPartyMemberOnField(i) && PartyReviveArcana(memberIndex, i, fpCost: 0)) { revived++; totalHp += World.Party[i].Hp; }
                }
                if (revived <= 0)
                    return new Wild3ArcanaOutcome(false, 0, true, $"Extension {spell.Name} needs a fallen ally!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, totalHp, true, $"{actor.Name} casts Extension {spell.Name} (revived {revived} allies)!");
            }
            case Wild3ArcanaKind.Clearance:
            {
                int cured = 0;
                for (int i = 0; i < World.Party.Count; i++)
                    if (IsPartyMemberOnField(i) && PartyRemedyArcana(memberIndex, i, fpCost: 0)) cured++;
                if (cured <= 0)
                    return new Wild3ArcanaOutcome(false, 0, true, $"Extension {spell.Name} needs an afflicted ally!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, cured, true, $"{actor.Name} casts Extension {spell.Name} (cured {cured} allies)!");
            }
            case Wild3ArcanaKind.Protect:
            case Wild3ArcanaKind.Shield:
            {
                int applied = 0;
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (!IsPartyMemberOnField(i)) continue;
                    bool ok = spell.Kind == Wild3ArcanaKind.Protect
                        ? PartyProtectArcana(memberIndex, fpCost: 0, targetMember: i)
                        : PartyShieldArcana(memberIndex, fpCost: 0, targetMember: i);
                    if (ok) applied++;
                }
                if (applied <= 0)
                    return new Wild3ArcanaOutcome(false, 0, true, $"Extension {spell.Name} unavailable (already active)!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                string tag = spell.Kind == Wild3ArcanaKind.Protect ? "Party MGR Up" : "Party DEF Up";
                return new Wild3ArcanaOutcome(true, 0, true, $"{actor.Name} casts Extension {spell.Name} ({tag}, {applied} allies)!");
            }
            case Wild3ArcanaKind.Quicken:
            case Wild3ArcanaKind.Reflect:
            case Wild3ArcanaKind.Valiant:
            case Wild3ArcanaKind.Turbulence:
            case Wild3ArcanaKind.Lucky:
            case Wild3ArcanaKind.StatusLock:
            case Wild3ArcanaKind.Distortion:
            case Wild3ArcanaKind.Hyper:
            case Wild3ArcanaKind.Attachment:
            case Wild3ArcanaKind.Permanence:
            case Wild3ArcanaKind.Replay:
            {
                int applied = 0;
                int totalBarrier = 0;
                IReadOnlyList<Wild3Element> availExtAt = GetAvailableArcanaElements(memberIndex);
                Wild3Element attElem = spell.Element != Wild3Element.None ? spell.Element : (availExtAt.Count > 0 ? availExtAt[0] : Wild3Element.Fire);
                for (int i = 0; i < World.Party.Count; i++)
                {
                    if (!IsPartyMemberOnField(i)) continue;
                    bool ok = spell.Kind switch
                    {
                        Wild3ArcanaKind.Quicken => PartyQuickArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Reflect => PartyReflectArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Valiant => PartyValiantBuffArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Turbulence => PartyTurbulenceArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Lucky => PartyLuckUpArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.StatusLock => PartyStatusLockArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Distortion => PartyDistortionArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Hyper => PartyHyper(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Attachment => PartyAttachmentArcana(memberIndex, i, attElem, fpCost: 0),
                        Wild3ArcanaKind.Permanence => PartyPermanenceArcana(memberIndex, i, fpCost: 0),
                        Wild3ArcanaKind.Replay => PartyReplayBuffArcana(memberIndex, i, fpCost: 0),
                        _ => false,
                    };
                    if (ok)
                    {
                        applied++;
                        if (spell.Kind == Wild3ArcanaKind.Distortion) totalBarrier += GetBarrierHp(i);
                    }
                }
                if (applied <= 0)
                    return new Wild3ArcanaOutcome(false, 0, true, $"Extension {spell.Name} unavailable (already active)!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, totalBarrier, true, $"{actor.Name} casts Extension {spell.Name} on all allies ({applied})!");
            }
            case Wild3ArcanaKind.Analyze:
            {
                int analyzed = 0;
                for (int ei = 0; ei < Enemies.Count; ei++)
                {
                    if (!Enemies[ei].Alive) continue;
                    if (AnalyzeEnemy(ei) is not null) analyzed++;
                }
                if (analyzed <= 0)
                    return new Wild3ArcanaOutcome(false, 0, false, $"No targets for Extension {spell.Name}.");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts Extension {spell.Name} (analyzed {analyzed} foes)!");
            }
            case Wild3ArcanaKind.Fragile:
            case Wild3ArcanaKind.FeebleMind:
            case Wild3ArcanaKind.Slow:
            case Wild3ArcanaKind.Eraser:
            case Wild3ArcanaKind.Sleep:
            case Wild3ArcanaKind.Vanish:
            case Wild3ArcanaKind.Weaken:
            case Wild3ArcanaKind.Requiem:
            case Wild3ArcanaKind.Curse:
            case Wild3ArcanaKind.Exploder:
            {
                int applied = 0;
                bool reflectedOrNullified = false;
                IReadOnlyList<Wild3Element> availExtWk = GetAvailableArcanaElements(memberIndex);
                Wild3Element weakElem = spell.Element != Wild3Element.None ? spell.Element : (availExtWk.Count > 0 ? availExtWk[0] : Wild3Element.Fire);
                for (int ei = 0; ei < Enemies.Count; ei++)
                {
                    if (!Enemies[ei].Alive || Outcome != Wild3BattleOutcome.Ongoing) continue;
                    bool targetRefl = Enemies[ei].Reflecting && spell.Kind != Wild3ArcanaKind.Eraser;
                    bool ok = spell.Kind switch
                    {
                        Wild3ArcanaKind.Fragile => PartyFragileArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.FeebleMind => PartyFeebleMindArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Slow => PartySlowArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Eraser => PartyDispelArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Sleep => PartySleepArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Vanish => PartyVanishArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Weaken => PartyWeakenArcana(memberIndex, ei, weakElem, fpCost: 0),
                        Wild3ArcanaKind.Requiem => PartyRequiemArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Curse => PartyCurseArcana(memberIndex, ei, fpCost: 0),
                        Wild3ArcanaKind.Exploder => PartyExploder(memberIndex, ei, fpCost: 0),
                        _ => false,
                    };
                    if (ok) applied++;
                    else if (targetRefl || LastAttackNullifiedByTrait) reflectedOrNullified = true;
                }
                if (applied <= 0)
                {
                    if (reflectedOrNullified)
                    {
                        actor.Fp = Math.Max(0, actor.Fp - totalExtCost);
                        Turn = turnBefore + 1;
                    }
                    return new Wild3ArcanaOutcome(false, 0, false, $"Extension {spell.Name} had no effect!");
                }
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts Extension {spell.Name} on {applied} foes!");
            }
            case Wild3ArcanaKind.Randomizer:
            {
                // SCUS_972.03 0x001500DC..0x00150154: Extension + #51 Randomizer rolls ONE Arcana and invokes it with Extension (0x14F330).
                int rMag = PartyRandomizerArcana(memberIndex, enemyIndex, fpCost: 0, extension: true);
                string rSum = LastRandomizerArcanaSummary.Length > 0 ? LastRandomizerArcanaSummary : $"{actor.Name} extends {spell.Name}!";
                return new Wild3ArcanaOutcome(rMag > 0 || LastRandomizerArcanaKind.HasValue, rMag, false, rSum);
            }
            case Wild3ArcanaKind.Devastate:
            case Wild3ArcanaKind.Grav:
            case Wild3ArcanaKind.Familiar:
            case Wild3ArcanaKind.Magnarize:
            case Wild3ArcanaKind.ArcImpulse:
            case Wild3ArcanaKind.Lifedrain:
            case Wild3ArcanaKind.DarkLuceid:
            {
                int totalDmg = 0;
                int totalReflected = 0;
                int totalBarrierAbsorbed = 0;
                bool anyNullified = false;
                int hits = 0;
                for (int ei = 0; ei < Enemies.Count; ei++)
                {
                    if (!Enemies[ei].Alive || Outcome != Wild3BattleOutcome.Ongoing) continue;
                    int d = spell.Kind switch
                    {
                        Wild3ArcanaKind.Devastate => PartyDevastateArcana(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.Grav => PartyGravity(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.Familiar => PartyFamiliarArcana(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.Magnarize => PartyMagnarizeArcana(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.ArcImpulse => PartyArcImpulse(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.Lifedrain => PartyLifeDrain(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        Wild3ArcanaKind.DarkLuceid => PartyDarkLuceid(memberIndex, ei, fpCost: 0, allowBossIntercept: false),
                        _ => 0,
                    };
                    totalReflected += LastPartyArcanaReflectedDamage;
                    totalBarrierAbsorbed += LastDistortionBarrierAbsorbed;
                    if (LastAttackNullifiedByTrait) anyNullified = true;
                    if (d > 0 || LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                    {
                        totalDmg += d;
                        hits++;
                    }
                }
                LastPartyArcanaReflectedDamage = totalReflected;
                LastDistortionBarrierAbsorbed = totalBarrierAbsorbed;
                LastAttackNullifiedByTrait = anyNullified;
                if (hits == 0)
                {
                    if (totalReflected > 0 || totalBarrierAbsorbed > 0 || anyNullified)
                    {
                        actor.Fp = Math.Max(0, actor.Fp - totalExtCost);
                        Turn = turnBefore + 1;
                        return totalReflected > 0
                            ? new Wild3ArcanaOutcome(true, 0, false, $"Extension {spell.Name} was reflected back at {actor.Name} for {totalReflected}!")
                            : totalBarrierAbsorbed > 0
                                ? new Wild3ArcanaOutcome(true, 0, false, $"Extension {spell.Name} was reflected and absorbed by Distortion Barrier ({totalBarrierAbsorbed})!")
                                : new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name}'s Extension {spell.Name} was IMMUNE!");
                    }
                    return new Wild3ArcanaOutcome(false, 0, false, $"Extension {spell.Name} had no effect!");
                }
                actor.Fp = Math.Max(0, actor.Fp - totalExtCost);
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, totalDmg, false, $"{actor.Name} casts Extension {spell.Name} for {totalDmg} total damage!");
            }
            case Wild3ArcanaKind.Decelerate:
            {
                if (!PartyDecelerateArcana(memberIndex, fpCost: 0))
                    return new Wild3ArcanaOutcome(false, 0, false, $"Extension {spell.Name} unavailable!");
                actor.Fp -= totalExtCost;
                Turn = turnBefore + 1;
                return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts Extension {spell.Name} (All Foes RFX Halved)!");
            }
            case Wild3ArcanaKind.Reset:
            {
                // SCUS_972.03 0x0020EBCC -> 0x00232990: #56 Reset restores battle-entry FP & Turn=0 cleanly; do not subtract FP or increment Turn post-reset.
                if (!PartyResetArcana(memberIndex, fpCost: 0))
                    return new Wild3ArcanaOutcome(false, 0, false, $"Extension {spell.Name} unavailable!");
                return new Wild3ArcanaOutcome(true, 0, false, $"{actor.Name} casts Extension {spell.Name}!");
            }
            default:
                return ExecuteArcanaSpell(memberIndex, spell, enemyIndex, allyIndex: memberIndex, extension: false);
        }
    }

    public bool PartyCureStatusItem(int itemId, int targetMember)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || targetMember < 0 || targetMember >= World.Party.Count) return false;
        int qty = World.GetItemCount(itemId);
        if (qty <= 0) return false;
        Wild3Status cured = FilterRetailStatusCureMaskForParty(targetMember, Wild3World.ResolveStatusCureMask(itemId));
        Wild3PartyMember target = World.Party[targetMember];
        if (cured == Wild3Status.None || target.Hp <= 0 || (target.Status & cured) == Wild3Status.None) return false;
        World.SetItemCount(itemId, qty - 1);
        target.Status &= ~cured;
        ClearPartyStatusTracking(targetMember, cured);
        Turn++;
        return true;
    }

    /// <summary>Uses the best matching retail status-cure item from inventory on <paramref name="targetMember"/>, returning the item ID or -1.</summary>
    public int PartyCureBestStatusItem(int targetMember)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || targetMember < 0 || targetMember >= World.Party.Count) return -1;
        Wild3PartyMember m = World.Party[targetMember];
        if (m.Hp <= 0 || m.Status == Wild3Status.None) return -1;
        if (m.Status.HasFlag(Wild3Status.Disease) && PartyCureStatusItem(Wild3ItemIds.Medicine, targetMember)) return Wild3ItemIds.Medicine;
        if (m.Status.HasFlag(Wild3Status.Paralysis) && PartyCureStatusItem(Wild3ItemIds.PixieDust, targetMember)) return Wild3ItemIds.PixieDust;
        if (m.Status.HasFlag(Wild3Status.Confusion) && PartyCureStatusItem(Wild3ItemIds.Pinwheel, targetMember)) return Wild3ItemIds.Pinwheel;
        if (m.Status.HasFlag(Wild3Status.Poison) && PartyCureStatusItem(Wild3ItemIds.Antidote, targetMember)) return Wild3ItemIds.Antidote;
        if (m.Status.HasFlag(Wild3Status.Sleep) && PartyCureStatusItem(Wild3ItemIds.BreathMint, targetMember)) return Wild3ItemIds.BreathMint;
        if (m.Status.HasFlag(Wild3Status.Amnesia) && PartyCureStatusItem(Wild3ItemIds.ToyHammer, targetMember)) return Wild3ItemIds.ToyHammer;
        if (m.Status.HasFlag(Wild3Status.Misery) && PartyCureStatusItem(Wild3ItemIds.PeppyAcorn, targetMember)) return Wild3ItemIds.PeppyAcorn;
        if (m.Status.HasFlag(Wild3Status.Glass) && PartyCureStatusItem(Wild3ItemIds.SeedPowder, targetMember)) return Wild3ItemIds.SeedPowder;
        if (m.Status.HasFlag(Wild3Status.Bronze) && PartyCureStatusItem(Wild3ItemIds.Magicleanser, targetMember)) return Wild3ItemIds.Magicleanser;
        if (PartyCureStatusItem(Wild3ItemIds.HolyRoot, targetMember)) return Wild3ItemIds.HolyRoot;
        return -1;
    }

    // ---- Advanced Force, ARM Shot & Support Actions ----
    public bool PartyHyper(int memberIndex, int fpCost = 48) => PartyHyper(memberIndex, memberIndex, fpCost);

    public bool PartyHyper(int memberIndex, int targetMember, int fpCost = 48)
    {
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (_hyper.ContainsKey(targetMember) || !TryResolvePartyPair(memberIndex, targetMember, out Wild3PartyMember a, out _, effCost) || !CanCastPartyArcana(a)) return false;
        a.Fp -= effCost;
        if (IsPartyBlockedByGlassOrFullBronze(targetMember)) { Turn++; return false; }
        // SCUS_972.03 0x0020EC18..0x0020EC28: casting Hyper clears Valiant (0x26FE) and Element Attachment (0x2790).
        _valiantBuff.Remove(targetMember);
        _attachedElement.Remove(targetMember);
        _partyAtkHalved.Remove(targetMember);
        SetTimedBuff(_hyper, targetMember);
        SyncDrifterStateToBoundEnemies(targetMember);
        Turn++;
        return true;
    }

    public int PartyDivide(int memberIndex, int fpCost = 25)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember a, fpCost) || IsHeartbroken(a) || IsPartyIncapacitatedToAct(memberIndex, a)) return 0;
        int alive = 0; foreach (Wild3Enemy e in Enemies) if (e.Alive) alive++;
        if (alive == 0) return 0;
        _invisible.Remove(memberIndex);
        a.Fp -= fpCost;
        int total = 0;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, a);
        if (_hyper.ContainsKey(memberIndex)) effAtk *= 2;
        int share = Math.Max(1, effAtk * (3 + Math.Max(0, SkillRank(a, Wild3PersonalSkill.Attacker))) / alive);
        foreach (Wild3Enemy e in Enemies) { if (!e.Alive) continue; total += ApplyEnemyDamage(e, share, wakeSleep: true); }
        TotalDamageDealt += total; Turn++; EvaluateOutcome(); return total;
    }

    public int PartyDoubleCommand(int memberIndex, int enemyIndex, int fpCost = 75)
    {
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out _, fpCost) || IsHeartbroken(a) || IsPartyIncapacitatedToAct(memberIndex, a) || a.Bullets <= 0) return 0;
        int startTurn = Turn;
        a.Fp -= fpCost;
        int d1 = PartyAttack(memberIndex, enemyIndex);
        int d2 = Enemies[enemyIndex].Alive ? PartyArcana(memberIndex, enemyIndex, 0) : 0;
        Turn = startTurn + 1;
        return d1 + d2;
    }

    public bool PartyFullGuard(int memberIndex)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember a) || IsPartyIncapacitatedToAct(memberIndex, a) || (!IsSandcraftBattle && !IsLombardiaBattle && IsHeartbroken(a))) return false;
        _fullGuarding.Add(memberIndex);
        GainForcePoints(a, 25);
        Turn++; return true;
    }

    /// <summary>
    /// Applies retail HP drain (<c>Flags0 &amp; 0x80</c>, <c>SCUS_972.03 0x00213E5C..0x00213EE8</c>):
    /// heals the caster when draining living targets (blocked by Disease), or reverses the drain into
    /// backfire damage on the caster when targeting an Undead (<c>BTLMON.BIN +0xA8 &amp; 0x20</c>) monster.
    /// </summary>
    private void ApplyPartyHpDrain(int memberIndex, Wild3Enemy target, int dealtDamage, int healAmount)
    {
        if (dealtDamage <= 0 || memberIndex < 0 || memberIndex >= World.Party.Count) return;
        Wild3PartyMember actor = World.Party[memberIndex];
        if (actor.Hp <= 0) return;
        if (target.IsUndeadBody)
        {
            int backfire = Math.Min(actor.Hp, Math.Max(1, dealtDamage));
            actor.Hp = Math.Max(0, actor.Hp - backfire);
            LastDrainBackfireDamage += backfire;
            TotalDamageTaken += backfire;
            _log.Add($"HP drain backfired on {actor.Name} for {backfire}!");
            if (actor.Hp <= 0)
                ApplyPartyKoCleanup(memberIndex, actor);
            return;
        }
        if (!actor.Status.HasFlag(Wild3Status.Disease) && World.GetItemCount(Wild3ItemIds.CorpseRing) <= 0)
        {
            actor.Hp = Math.Min(EffectiveBattleMaxHp(actor), actor.Hp + Math.Max(1, healAmount));
            SyncSosExitAfterHeal(memberIndex, actor);
        }
    }

    /// <summary>
    /// Casts retail <c>#70 Lifedrain</c> Arcana (16 FP, Power 2, non-elemental, <c>Flags0 = 0x80</c>,
    /// <c>SCUS_972.03 0x0020E46C..0x0020E4CC</c>, <c>0x00213E3C..0x00213EF4</c>, <c>0x0015CC34</c>, <c>0x0015CE18</c>):
    /// rolls target's <c>LifedrainRate</c> (<c>BTLMON +0x76</c>), drains <c>min(dmg, target.Hp)</c> HP and transfers 100%
    /// to caster (zeroed by caster Disease or <c>#146 Corpse Ring</c>); against Undead (<c>+0xA8 &amp; 0x20</c>), reverses
    /// the drain to damage the caster and heal the Undead target.
    /// </summary>
    public int PartyLifeDrain(int memberIndex, int enemyIndex, int fpCost = 16, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember actor, out Wild3Enemy target, effCost) || !CanCastPartyArcana(actor)) return 0;
        _invisible.Remove(memberIndex);
        target.LastAttackerMemberIndex = memberIndex;
        int castFp = actor.Fp;
        actor.Fp -= effCost;
        LastElementalAffinity = Wild3Affinity.Normal;
        LastAttackDefNull = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        LastAttackNullifiedByTrait = false;
        LastDrainBackfireDamage = 0;

        int effMDef = target.EffectiveMagicDefense;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, actor);
        int necroRank = Math.Max(0, SkillRank(actor, Wild3PersonalSkill.Necronomicon));
        if (necroRank > 0) RecordPersonalSkillActivation(memberIndex, 45);
        int power = 2 + necroRank;
        int baseDmg = Math.Max(0, (effMag * power * EnemyProtectMult(target) / 16 - effMDef) * 3 / 4) * (80 + _random.Next(40)) / 100;
        baseDmg = ApplyRetailMagicDamageModifiers(memberIndex, actor, baseDmg, overrideFp: castFp);
        if (SkillRank(actor, Wild3PersonalSkill.Sorcery) > 0) baseDmg = baseDmg * (100 + SkillRank(actor, Wild3PersonalSkill.Sorcery) * 15) / 100;

        // SCUS_972.03 0x0014D8AC & 0x00468950[70] (Kind=1, SubKind=0): Lifedrain is reflectable and blocked by MagicImmune.
        if (target.Reflecting)
        {
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, actor, target, baseDmg, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, target, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        // SCUS_972.03 0x0020E46C..0x0020E4CC: roll target's LifedrainRate (BTLMON +0x76).
        int effRate = target.EffectiveVulnerability(target.LifedrainRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++; EvaluateOutcome(); return 0;
        }
        // SCUS_972.03 0x0015CC34..0x0015CC44: #146 Corpse Ring zeroes HP drain (flags == 2).
        if (World.GetItemCount(Wild3ItemIds.CorpseRing) > 0)
        {
            Turn++; EvaluateOutcome(); return 0;
        }
        if (target.IsUndeadBody)
        {
            // SCUS_972.03 0x00213EB4..0x00213EE8 & 0x0015CDE8/0x0015CE18: Undead reverses drain — heals Undead target (unless Diseased) and damages caster.
            int drain = Math.Min(actor.Hp, Math.Min(Math.Max(1, actor.Level) * 1000, Math.Min(100_000, baseDmg)));
            if (ActiveFieldZone == Wild3BattleFieldZone.ResistanceField && drain > 0) drain /= 5;
            if (target.Status.HasFlag(Wild3Status.Disease)) drain = 0;
            if (drain > 0)
            {
                target.Hp = Math.Min(target.MaxHp, target.Hp + drain);
                actor.Hp = Math.Max(0, actor.Hp - drain);
                LastDrainBackfireDamage += drain;
                TotalDamageTaken += drain;
                _log.Add($"HP drain backfired on {actor.Name} for {drain}!");
                if (actor.Hp <= 0) ApplyPartyKoCleanup(memberIndex, actor);
            }
            Turn++; EvaluateOutcome(); return 0;
        }
        // SCUS_972.03 0x00213E70..0x00213EAC: Disease on caster zeroes HP drain on living targets.
        if (actor.Status.HasFlag(Wild3Status.Disease))
        {
            Turn++; EvaluateOutcome(); return 0;
        }
        int clamped = Math.Min(target.Hp, baseDmg);
        int dealt = ApplyEnemyDamage(target, clamped, isMagic: true);
        if (dealt > 0)
        {
            // SCUS_972.03 0x0015CE18: transfers 100% of drained HP to caster.
            actor.Hp = Math.Min(EffectiveBattleMaxHp(actor), actor.Hp + dealt);
            SyncSosExitAfterHeal(memberIndex, actor);
            TotalDamageDealt += dealt;
        }
        ClearLastEnemyCounter();
        if (target.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 70, hitLanded: dealt > 0);
        Turn++;
        EvaluateOutcome();
        return dealt;
    }

    /// <summary>
    /// Casts retail <c>Grav</c> Arcana (<c>SCUS_972.03</c> Action #44, 16 FP, Case 3 <c>0x00210780..0x00210800</c>):
    /// deals <c>min(target.Hp / 2, caster.MAG * 20)</c> gated solely by <see cref="Wild3Enemy.GravRate"/> (<c>0x00208D20</c>, no <c>IsBossBattle</c> override).
    /// </summary>
    public int PartyGravity(int memberIndex, int enemyIndex, int fpCost = 16, bool allowBossIntercept = true)
    {
        ClearLastBossIntercept();
        int effCost = ResolveArcanaCost(memberIndex, fpCost);
        if (allowBossIntercept) TryResolveBossCoverIntercept(ref enemyIndex, isPhysical: false);
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy e, effCost) || !CanCastPartyArcana(a)) return 0;
        _invisible.Remove(memberIndex);
        e.LastAttackerMemberIndex = memberIndex;
        a.Fp -= effCost;
        LastAttackNullifiedByTrait = false;
        LastPartyArcanaReflectedDamage = 0;
        LastDistortionBarrierAbsorbed = 0;
        int effMag = EffectivePartyMagicWithMedium(memberIndex, a);
        if (e.Reflecting)
        {
            int refDmg = RetailGravDamage(a.Hp, effMag);
            LastPartyArcanaReflectedDamage = ApplyReflectedPartyArcana(memberIndex, a, e, refDmg, Wild3Element.None, 0);
            Turn++; EvaluateOutcome(); return 0;
        }
        if (e.IsMagicImmune)
        {
            LastAttackNullifiedByTrait = true;
            ApplyRetailBossPerHitOnEnemy(enemyIndex, e, 0, isMagic: true, Wild3Element.None);
            Turn++; EvaluateOutcome(); return 0;
        }
        int effRate = e.EffectiveVulnerability(e.GravRate);
        if (effRate <= 0 || (effRate < 100 && _random.Next(100) >= effRate))
        {
            Turn++;
            return 0;
        }
        int dmg = RetailGravDamage(e.Hp, effMag);
        dmg = ApplyEnemyDamage(e, dmg, isMagic: true);
        TotalDamageDealt += dmg;
        ClearLastEnemyCounter();
        if (e.Alive) TryTriggerEnemyCounter(enemyIndex, memberIndex, incomingCategory: 1, Wild3Element.None, incomingActionId: 44, hitLanded: dmg > 0);
        Turn++; EvaluateOutcome(); return dmg;
    }

    public bool PartyTransferFp(int fromMember, int toMember, int amount = 25)
    {
        if (amount <= 0 || fromMember == toMember || !TryResolvePartyPair(fromMember, toMember, out Wild3PartyMember src, out Wild3PartyMember dst, amount) || IsPartyIncapacitatedToAct(fromMember, src) || dst.Fp >= 100) return false;
        if (dst.Status.HasFlag(Wild3Status.Fallen) || dst.Status.HasFlag(Wild3Status.Glass) || IsPartyFullyBronzed(toMember)) return false;
        src.Fp -= amount;
        GainForcePoints(dst, amount);
        Turn++;
        return true;
    }

    public bool PartyEscapeWithTeleportOrb()
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || IsBossBattle || !World.TryConsumeItem(Wild3ItemIds.TeleportOrb)) return false;
        FinalizeEscapeOutcome();
        return true;
    }

    public int PartyPierceShot(int memberIndex, int enemyIndex, int fpCost = 15)
    {
        if (!TryResolvePartyAndEnemy(memberIndex, enemyIndex, out Wild3PartyMember a, out Wild3Enemy t, fpCost) || IsPartyIncapacitatedToAct(memberIndex, a) || a.Bullets <= 0) return 0;
        _invisible.Remove(memberIndex);
        int castFp = a.Fp;
        a.Bullets--; a.Fp -= fpCost;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, a);
        int effDef = (t.EffectiveDefense) / 2;
        int dmg = Math.Max(0, effAtk * (AttackPower + Math.Max(0, SkillRank(a, Wild3PersonalSkill.Attacker))) * EnemyShieldMult(t) / 16 - effDef) * (80 + _random.Next(40)) / 100;
        dmg = ApplyArmDamageModifiers(memberIndex, a, dmg, _hyper.ContainsKey(memberIndex), attackerFpOverride: castFp);
        Wild3Element attached = GetAttachedElement(memberIndex);
        if (attached != Wild3Element.None)
        {
            dmg = ApplyElementalHit(dmg, attached, t, SkillRank(a, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
            if (!t.Alive)
            {
                ushort killBits = ElementBitsOf(attached);
                if (killBits != 0) _elementalKillBits[enemyIndex] = killBits;
            }
        }
        else dmg = ApplyEnemyDamage(t, dmg, wakeSleep: true);
        TotalDamageDealt += dmg; Turn++; EvaluateOutcome(); return dmg;
    }

    public int PartyScatterShot(int memberIndex, int fpCost = 20)
    {
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember a, fpCost) || IsPartyIncapacitatedToAct(memberIndex, a) || a.Bullets < 2) return 0;
        _invisible.Remove(memberIndex);
        int castFp = a.Fp;
        a.Bullets -= 2; a.Fp -= fpCost;
        int effAtk = EffectivePartyAttackWithMedium(memberIndex, a);
        bool isHyper = _hyper.ContainsKey(memberIndex);
        int total = 0;
        Wild3Element attached = GetAttachedElement(memberIndex);
        for (int i = 0; i < Enemies.Count; i++)
        {
            Wild3Enemy e = Enemies[i];
            if (!e.Alive) continue;
            int effDef = e.EffectiveDefense;
            int dmg = Math.Max(0, effAtk * (AttackPower + Math.Max(0, SkillRank(a, Wild3PersonalSkill.Attacker))) * EnemyShieldMult(e) / 16 - effDef) * 3 / 4 * (80 + _random.Next(40)) / 100;
            dmg = ApplyArmDamageModifiers(memberIndex, a, dmg, isHyper, attackerFpOverride: castFp);
            if (attached != Wild3Element.None)
            {
                dmg = ApplyElementalHit(dmg, attached, e, SkillRank(a, Wild3PersonalSkill.Weakness), wakeSleep: true, isMagic: false, casterMemberIndex: memberIndex);
                if (!e.Alive)
                {
                    ushort killBits = ElementBitsOf(attached);
                    if (killBits != 0) _elementalKillBits[i] = killBits;
                }
            }
            else dmg = ApplyEnemyDamage(e, dmg, wakeSleep: true);
            total += dmg;
        }
        TotalDamageDealt += total; Turn++; EvaluateOutcome(); return total;
    }

    // ---- Advanced Enemy AI Capabilities ----
    public int EnemyRegenerate(int enemyIndex, int percent = 10)
    {
        if (percent <= 0 || !TryResolveEnemy(enemyIndex, out Wild3Enemy e) || e.Hp >= e.MaxHp || e.Status.HasFlag(Wild3Status.Disease)) return 0;
        int before = e.Hp;
        e.Hp = Math.Min(e.MaxHp, e.Hp + Math.Max(1, e.MaxHp * percent / 100));
        Turn++; return e.Hp - before;
    }

    public bool EnemyCharge(int enemyIndex)
    {
        if (!TryResolveEnemy(enemyIndex, out Wild3Enemy e) || e.Charged) return false;
        e.Charged = true; Turn++; return true;
    }

    public int EnemyDrainAttack(int enemyIndex, int memberIndex)
    {
        int targetHpBefore = memberIndex >= 0 && memberIndex < World.Party.Count ? World.Party[memberIndex].Hp : 0;
        int dmg = EnemyAttack(enemyIndex, memberIndex);
        int drained = Math.Min(dmg, targetHpBefore);
        if (drained > 0 && enemyIndex >= 0 && enemyIndex < Enemies.Count && Enemies[enemyIndex].Alive && !Enemies[enemyIndex].Status.HasFlag(Wild3Status.Disease))
            Enemies[enemyIndex].Hp = Math.Min(Enemies[enemyIndex].MaxHp, Enemies[enemyIndex].Hp + drained);
        return dmg;
    }

    public int EnemyMagicAll(int enemyIndex)
    {
        if (!TryResolveEnemy(enemyIndex, out Wild3Enemy a)) return 0;
        int startTurn = Turn;
        bool wasCharged = a.Charged;
        int total = 0;
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i) || World.Party[i].Hp <= 0) continue;
            if (wasCharged) a.Charged = true;
            total += EnemyMagicAttack(enemyIndex, i);
            if (IsVehicleBattle) break; // SCUS_972.03: Slot 5 vehicle is a single target; AoE hits once.
        }
        if (wasCharged && a.ChargedTurns <= 0) a.Charged = false;
        Turn = startTurn + 1;
        return total;
    }

    /// <summary>Synchronized Crossfire combo: two allies spend 25 FP &amp; 1 bullet each for a 1.5x combined burst.</summary>
    public int PartyCrossfire(int memberA, int memberB, int enemyIndex)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || memberA == memberB) return 0;
        if (memberA < 0 || memberB < 0 || memberA >= World.Party.Count || memberB >= World.Party.Count || enemyIndex < 0 || enemyIndex >= Enemies.Count) return 0;
        Wild3PartyMember a = World.Party[memberA], b = World.Party[memberB];
        Wild3Enemy t = Enemies[enemyIndex];
        if (a.Hp <= 0 || b.Hp <= 0 || !t.Alive || a.Fp < 25 || b.Fp < 25 || a.Bullets <= 0 || b.Bullets <= 0 || IsPartyIncapacitatedToAct(memberA, a) || IsPartyIncapacitatedToAct(memberB, b)) return 0;
        _invisible.Remove(memberA);
        _invisible.Remove(memberB);
        a.Fp -= 25; b.Fp -= 25; a.Bullets--; b.Bullets--;
        int atkA = EffectivePartyAttackWithMedium(memberA, a);
        if (_hyper.ContainsKey(memberA)) atkA *= 2;
        int atkB = EffectivePartyAttackWithMedium(memberB, b);
        if (_hyper.ContainsKey(memberB)) atkB *= 2;
        int effDef = t.EffectiveDefense;
        int rawCf = (atkA * (AttackPower + Math.Max(0, SkillRank(a, Wild3PersonalSkill.Attacker))) + atkB * (AttackPower + Math.Max(0, SkillRank(b, Wild3PersonalSkill.Attacker)))) * EnemyShieldMult(t) / 16;
        int dmg = Math.Max(0, rawCf - effDef) * 3 / 2 * (80 + _random.Next(40)) / 100;
        if (IsSandcraftBattle) dmg = dmg * (100 + World.SandcraftCannonLevel * 12) / 100;
        dmg = ApplyEnemyDamage(t, dmg, wakeSleep: true);
        TotalDamageDealt += dmg;
        _log.Add($"{a.Name} & {b.Name} unleash Crossfire on {t.Name} for {dmg}!");
        Turn++; EvaluateOutcome(); return dmg;
    }

    /// <summary>Assigns <paramref name="protectorIndex"/> to intercept physical attacks aimed at <paramref name="allyIndex"/>.</summary>
    public bool PartyCover(int protectorIndex, int allyIndex)
    {
        if (protectorIndex == allyIndex || allyIndex < 0 || allyIndex >= _coveredBy.Length || _coveredBy[allyIndex] == protectorIndex) return false;
        if (!TryResolvePartyPair(protectorIndex, allyIndex, out Wild3PartyMember protector, out _) || IsPartyIncapacitatedToAct(protectorIndex, protector)) return false;
        _coveredBy[allyIndex] = protectorIndex;
        Turn++; return true;
    }

    /// <summary>Returns the party index of the living ally currently covering <paramref name="allyIndex"/>, or -1 if uncovered.</summary>
    public int GetCoveringAlly(int allyIndex)
    {
        if (allyIndex < 0 || allyIndex >= _coveredBy.Length) return -1;
        int protector = _coveredBy[allyIndex];
        return protector >= 0 && protector < World.Party.Count && World.Party[protector].Hp > 0 ? protector : -1;
    }

    /// <summary>Formats space-prefixed ASCII badges for active per-member buffs on <paramref name="memberIndex"/>.</summary>
    public string FormatMemberBuffTags(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count) return "";
        System.Text.StringBuilder sb = new();
        if (_hyper.ContainsKey(memberIndex)) sb.Append(" [HYPER]");
        if (_inspired.ContainsKey(memberIndex)) sb.Append(" [INSPIRE]");
        if (_reflecting.ContainsKey(memberIndex)) sb.Append(" [REFLECT]");
        if (_hasted.ContainsKey(memberIndex)) sb.Append(" [HASTE]");
        if (_partyAimUpTurns.ContainsKey(memberIndex)) sb.Append(" [AIM+]");
        if (_accelerated.Contains(memberIndex)) sb.Append(" [ACCEL]");
        if (_fullGuarding.Contains(memberIndex)) sb.Append(" [F-GUARD]");
        else if (_guarding.Contains(memberIndex)) sb.Append(" [GUARD]");
        if (GetCoveringAlly(memberIndex) >= 0) sb.Append(" [COVER]");
        if (_partyAtkHalved.ContainsKey(memberIndex)) sb.Append(" [ATT-]");
        if (_partyFragile.ContainsKey(memberIndex)) sb.Append(" [FRAGILE]");
        if (_partyMagHalved.ContainsKey(memberIndex)) sb.Append(" [MAG-]");
        if (_partyFeebleMind.ContainsKey(memberIndex)) sb.Append(" [FEEBLE]");
        if (_partyEvaHalved.ContainsKey(memberIndex)) sb.Append(" [EVA-]");
        if (_partySlowed.ContainsKey(memberIndex)) sb.Append(" [SLOW]");
        if (_partyAimHalved.ContainsKey(memberIndex)) sb.Append(" [AIM-]");
        if (_partyLuckDownTurns.ContainsKey(memberIndex)) sb.Append(" [LCK-]");
        if (_partyCursed.ContainsKey(memberIndex)) sb.Append(" [CURSE]");
        return sb.ToString();
    }

    /// <summary>Formats a HUD badge for <see cref="ActiveFieldZone"/>, or empty string when none is active.</summary>
    public string FormatFieldZoneTag() => ActiveFieldZone switch
    {
        Wild3BattleFieldZone.WaterZone => "[WATER ZONE] ",
        Wild3BattleFieldZone.FlamingZone => "[FLAMING ZONE] ",
        Wild3BattleFieldZone.FreezingZone => "[FREEZING ZONE] ",
        Wild3BattleFieldZone.ThunderZone => "[THUNDER ZONE] ",
        Wild3BattleFieldZone.AntiArcanaZone => "[ANTI-ARCANA ZONE] ",
        Wild3BattleFieldZone.ContaminatedCrust => "[CONTAMINATED CRUST] ",
        Wild3BattleFieldZone.DefenseField => "[DEFENSE FIELD] ",
        Wild3BattleFieldZone.ResistanceField => "[RESISTANCE FIELD] ",
        Wild3BattleFieldZone.HasteField => "[HASTE FIELD] ",
        _ => "",
    };

    /// <summary>Formats space-prefixed ASCII badges for active stances, buffs, and debuffs on <paramref name="enemyIndex"/>.</summary>
    public string FormatEnemyStateTags(int enemyIndex)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return "";
        Wild3Enemy e = Enemies[enemyIndex];
        if (!e.Alive) return "";
        System.Text.StringBuilder sb = new();
        if (e.ActiveBoostTurns100 > 0) sb.Append(" [ACTIVE+100%]");
        else if (e.ActiveBoostTurns50 > 0) sb.Append(" [ACTIVE+50%]");
        if (e.Charged) sb.Append(" [CHARGED!]");
        else if (e.Enraged) sb.Append(" [ENRAGED]");
        if (e.Countering) sb.Append(" [COUNTER]");
        if (e.Reflecting) sb.Append(" [REFLECT]");
        if (e.StatusLocked) sb.Append(" [STATUS LOCK]");
        if (e.IsPhysicalImmune) sb.Append(" [PHYS IMMUNE]");
        if (e.IsMagicImmune) sb.Append(" [MAG IMMUNE]");
        if (e.DefenseBoosted) sb.Append(" [DEF+]");
        if (e.MagicDefenseBoosted) sb.Append(" [MGR+]");
        if (e.EvaBoosted) sb.Append(" [EVA+]");
        if (e.SpeedBoosted) sb.Append(" [RFX+]");
        if (e.AimBoosted) sb.Append(" [AIM+]");
        if (e.DefenseHalved) sb.Append(" [FRAGILE]");
        if (e.MagicDefenseHalved) sb.Append(" [FEEBLE]");
        if (e.SpeedHalved) sb.Append(" [SLOW]");
        if (e.AimHalved) sb.Append(" [AIM-]");
        if (e.EvaHalved) sb.Append(" [EVA-]");
        if (e.Cursed) sb.Append(" [CURSE]");
        if (e.Status.HasFlag(Wild3Status.Sleep)) sb.Append(" [SLP]");
        if (e.Status.HasFlag(Wild3Status.Poison)) sb.Append(" [PSN]");
        if (e.Status.HasFlag(Wild3Status.Paralysis)) sb.Append(" [PAR]");
        if (e.Status.HasFlag(Wild3Status.Confusion)) sb.Append(" [CNF]");
        if (e.Status.HasFlag(Wild3Status.Glass)) sb.Append(" [GLS]");
        if (e.Status.HasFlag(Wild3Status.Bronze))
        {
            sb.Append(e.BronzeStage is >= 1 and < 5 ? $" [BRZ:{5 - e.BronzeStage}]" : " [BRZ]");
        }
        if (e.Status.HasFlag(Wild3Status.Amnesia)) sb.Append(" [AMN]");
        if (e.Status.HasFlag(Wild3Status.Disease)) sb.Append(" [DIS]");
        if (e.Status.HasFlag(Wild3Status.Misery)) sb.Append(" [MIS]");
        return sb.ToString();
    }

    /// <summary>Formats a concise ASCII combat telemetry summary for the Battle Victory card.</summary>
    public string FormatCombatSummary() => $"Turns:{Turn}  Dealt:{TotalDamageDealt}  Taken:{TotalDamageTaken}";

    /// <summary>Spawns a reinforcement enemy mid-battle (e.g. boss summons adds).</summary>
    public bool EnemyCallReinforcement(Wild3Enemy reinforcement)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || reinforcement is null || !reinforcement.Alive || _enemies.Count >= 6) return false;
        if (World.UnlockedExExtras.HasFlag(Wild3ExUnlock.MonsterEncyclopedia)) reinforcement.Analyzed = true;
        _enemies.Add(reinforcement);
        _log.Add($"{reinforcement.Name} joined the battle!");
        Turn++; return true;
    }

    /// <summary>Removes a fleeing non-boss enemy from combat cleanly (fled enemies award no Gella, EXP, drops, or Bestiary entry).</summary>
    public bool EnemyFlee(int enemyIndex)
    {
        // SCUS_972.03 0x0020E8A8..0x0020E8DC: System Chronos (0x58E340 & 0x2000) blocks Escape for everyone except the Chronos caster (0x5BECB0).
        if (SystemChronosActive || IsBossBattle || !TryResolveEnemy(enemyIndex, out Wild3Enemy e)) return false;
        e.Hp = 0;
        e.ClearAllBuffs();
        _fledEnemies.Add(enemyIndex);
        LastEnemyFled = true;
        _log.Add($"{e.Name} fled!");
        Turn++; EvaluateOutcome(); return true;
    }

    /// <summary>Enemy self-destructs: deals heavy damage to all living party members and KOs itself.</summary>
    public int EnemySelfDestruct(int enemyIndex)
    {
        if (!TryResolveEnemy(enemyIndex, out Wild3Enemy e)) return 0;
        int dmg = EnemyAttackAll(enemyIndex);
        e.Hp = 0;
        e.Charged = false;
        e.Countering = false;
        _log.Add($"{e.Name} self-destructed for {dmg} total damage!");
        EvaluateOutcome(); return dmg;
    }

    /// <summary>Shifts <paramref name="enemyIndex"/>'s elemental weakness mid-battle (e.g. barrier-shift boss).</summary>
    public bool EnemyShiftWeakness(int enemyIndex, Wild3Element newWeakness)
    {
        if (newWeakness < Wild3Element.None || newWeakness > Wild3Element.Thunder) return false;
        if (!TryResolveEnemy(enemyIndex, out Wild3Enemy e) || e.WeakElement == newWeakness) return false;
        Wild3Element prevWeak = e.WeakElement;
        if (prevWeak != Wild3Element.None && prevWeak != newWeakness)
        {
            e.SetElementAffinity(prevWeak, Wild3Affinity.Resist);
            LastEnemyGainedResistance = prevWeak;
        }
        e.WeakElement = newWeakness;
        e.SetElementAffinity(newWeakness, Wild3Affinity.Weak);
        LastEnemyShiftedWeakness = newWeakness;
        _log.Add($"{e.Name} shifted weakness to {newWeakness}!");
        Turn++; return true;
    }

    /// <summary>True when at least one living enemy is currently telegraphed as Charged.</summary>
    public bool HasChargedEnemy { get { foreach (Wild3Enemy e in Enemies) if (e.Alive && e.Charged) return true; return false; } }

    /// <summary>Count of currently living enemies in this battle formation.</summary>
    public int LivingEnemyCount { get { int n = 0; foreach (Wild3Enemy e in Enemies) if (e.Alive) n++; return n; } }
    /// <summary>True when fleeing is currently permitted (ongoing non-boss battle).</summary>
    public bool CanEscape => Outcome == Wild3BattleOutcome.Ongoing && !IsBossBattle;

    /// <summary>
    /// Retail Escape check (<c>SCUS_972.03</c> <c>0x208C20</c>): succeeds when <c>rand() % 100 &lt; actor.Fp</c>
    /// and the formation does not block escape (<see cref="IsBossBattle"/>).
    /// </summary>
    public bool PartyEscape(int memberIndex, bool isCounterOrAutoAction = false)
    {
        // SCUS_972.03 0x00208CDC..0x00208D00: action type == 2 (cmd[+0x14] == 2) forces Escape failure (0x6B0CC0 = 0).
        if (Outcome != Wild3BattleOutcome.Ongoing || IsBossBattle || isCounterOrAutoAction) return false;
        // SCUS_972.03 0x0020E8A8..0x0020E8DC: System Chronos (0x58E340 & 0x2000) allows only the Chronos caster (0x5BECB0) to escape.
        if (SystemChronosActive && memberIndex != SystemChronosCasterIndex) return false;
        // SCUS_972.03 0x0020E908: Confusion (+0x2717) blocks Escape.
        if (!TryResolvePartyMember(memberIndex, out Wild3PartyMember actor)
            || IsPartyIncapacitatedToAct(memberIndex, actor)
            || actor.Status.HasFlag(Wild3Status.Confusion))
            return false;
        if (_random.Next(100) >= actor.Fp) return false;
        FinalizeEscapeOutcome();
        return true;
    }

    /// <summary>Attempts to flee from battle. Always returns false during boss battles (<see cref="IsBossBattle"/>).</summary>
    public bool Escape()
    {
        if (Outcome != Wild3BattleOutcome.Ongoing || IsBossBattle) return false;
        FinalizeEscapeOutcome();
        return true;
    }

    /// <summary>
    /// Finalizes retail Battle Escape (<c>SCUS_972.03 0x0020E9D8 -> 0x00231670</c>, <c>0x00234218</c>, <c>0x00117084</c>):
    /// forfeits battle spoils, revives KO'd Drifters to 1 HP with <c>KoCount++</c>, clears battle-only statuses,
    /// and recharges the Encounter Gauge (<c>+1 + sum(PS#43)</c>).
    /// </summary>
    private void FinalizeEscapeOutcome()
    {
        Outcome = Wild3BattleOutcome.Escaped;
        SyncVehicleHpToWorld();
        World.TotalEscapes++;
        _droppedItems.Clear();
        HasPendingBattleChest = false;
        for (int mi = 0; mi < World.Party.Count; mi++)
        {
            if (!IsPartyMemberOnField(mi)) continue;
            Wild3PartyMember member = World.Party[mi];
            if (member.Hp <= 0)
            {
                member.KoCount++;
                member.Hp = 1;
            }
        }
        // SCUS_972.03 0x001E057C -> 0x00172820(5): battle entry advances V[104]/V[103] timers & 8-plot Secret Garden by +5 ticks even on Escape.
        World.AdvanceRetailWorldTimers(5);
        World.RechargeEncounterGauge(World.RetailPostBattleEcnRecharge(IsSandcraftBattle || IsLombardiaBattle));
        ClearBattleOnlyStatuses();
    }

    private void ClearBattleOnlyStatuses()
    {
        // SCUS_972.03 0x00234124..0x002341AC: only Amnesia/Disease/Poison/Misery persist out of battle;
        // Sleep, Confusion, Paralysis, Glass, Bronze, and Fallen clear at battle end.
        foreach (Wild3PartyMember member in World.Party)
            member.Status &= Wild3Status.Amnesia | Wild3Status.Disease | Wild3Status.Poison | Wild3Status.Misery;
        _partyBronzeStage.Clear();
        _partyStatusTurns.Clear();
    }

    /// <summary>Clears <see cref="LastTransformedEnemyIndex"/> after UI presentation.</summary>
    public void ClearLastTransformation()
    {
        LastTransformedEnemyIndex = -1;
        LastTransformedFormIndex = -1;
    }

    private static bool HasCombatFormStats(Wild3MonsterStats f) =>
        f.MaxHp > 0 && f.MaxHp < 999999 && (f.Atp > 0 || f.Dfp > 0 || f.Mag > 0 || (f.Actions is { Length: > 0 }));

    private static bool FormsDiffer(Wild3MonsterStats a, Wild3MonsterStats b)
    {
        if (a.MaxHp != b.MaxHp || a.Atp != b.Atp || a.Dfp != b.Dfp || a.Mag != b.Mag || a.Mgr != b.Mgr || a.Affinities != b.Affinities)
            return true;
        int[] aa = a.Actions ?? [];
        int[] bb = b.Actions ?? [];
        if (aa.Length != bb.Length) return true;
        for (int i = 0; i < aa.Length; i++) if (aa[i] != bb[i]) return true;
        return false;
    }

    private static bool HasExplicitFormShiftAction(Wild3MonsterStats f)
    {
        if (f.Actions is null) return false;
        foreach (int a in f.Actions)
            if (a is 400 or 402 or 426 or 427 or 428 or 449 or 724) return true;
        return false;
    }

    /// <summary>Applies retail action-triggered multi-form switches &amp; boss post-action state machines (<c>SCUS_972.03 0x00245CCC..0x00247AB4</c>, <c>0x0024A864</c>).</summary>
    private void TryActionTriggeredFormShift(int enemyIndex, int actionId, int actionKind = -1)
    {
        if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return;
        Wild3Enemy actor = Enemies[enemyIndex];
        if (!actor.Alive) return;

        // F#61 / F#66 Asgard #400 High-Power Barrier (0x00245CCC..0x00245D8C): checks c1==0 (-5404(0x5c)), sets c1=1,
        // saves base DEF/MGR into c2/c3 (-5400/-5396), and sets DEF=999, MGR=999.
        if (FormationId is 61 or 66 && enemyIndex == 0 && actionId == 400 && GetBattleCounter(1) == 0)
        {
            SetBattleCounter(1, 1);
            SetBattleCounter(2, actor.Defense);
            SetBattleCounter(3, actor.MagicDefense);
            actor.SetBaseStats(defense: 999, magicDefense: 999);
            RecordBossGimmick(enemyIndex, $"{actor.Name} erected a High-Power Barrier!");
        }
        // F#66 Asgard + Melody #402 Wide Barrier (0x00245D90..0x00245DEC): sets BattleFlags |= 0x40 (scripted battle conclusion).
        if (FormationId == AsgardMelodyFormationId && enemyIndex == 0 && actionId == 402)
            ConcludeScriptedBattleCore();
        // F#32 Opening Train #227 Multiblast (0x00245620), F#46 Janus Slot 1 (0x0024591C..0x0024595C), & F#62 Schrodinger #391 (0x00245E50): set c1=1.
        if ((FormationId == 32 && actionId == 227)
            || (FormationId == 46 && enemyIndex == 1 && _lastEnemySlotIndex == 1 && GetBattleCounter(1) == 0)
            || (FormationId == 62 && actionId == 391))
            SetBattleCounter(1, 1);
        // F#91/92/93 Zeins (0x00246744..0x00246830): ANY Kind == 2 Enemy Power (incl. #501 Intercepts cancelled.)
        // disarms the Zein's Slot 1 intercept counter for the remainder of the round (F#91 checks slot 0; F#92/93 any enemy).
        if ((actionKind == 2 || actionId == 501)
            && ((FormationId == EphremZeinFormationId && enemyIndex == 0)
                || FormationId is LuranaireZeinFormationId or ZavergaZeinFormationId))
        {
            actor.Slot1CounterDisarmed = true;
            actor.Countering = false;
            RecordBossGimmick(enemyIndex, $"{actor.Name}'s intercepts were cancelled!");
        }
        // F#121 Nega Filgaia Core #508 The core is exposed! (0x00246E30..0x00246E78): shifts Enemy 0 to Form 1 preserving HP.
        if (FormationId == NegaFilgaiaCoreFormationId && enemyIndex == 0 && actionId == NegaFilgaiaCoreExposedActionId
            && actor.Forms.Count >= 2 && actor.CurrentFormIndex != 1
            && actor.TransformToForm(1, _catalog, refillHp: false))
        {
            LastTransformedEnemyIndex = 0;
            LastTransformedFormIndex = 1;
        }
        // F#102 Siegfried #449 Teardrop (0x00246BA8): sets c1=1.
        if (FormationId == 102 && enemyIndex == 0 && actionId == 449)
            SetBattleCounter(1, 1);
        // F#127 Nega Filgaia + 2 Messengers #521 Blessing of the Planet's Life Force (0x00247730..0x00247778): restores InnateReflect & Reflecting.
        if (FormationId == NegaFilgaiaMessengersFormationId && enemyIndex == 1 && actionId == 521)
        {
            actor.TraitFlags |= Wild3MonsterTraits.InnateReflect;
            actor.Reflecting = true;
            RecordBossGimmick(enemyIndex, $"{actor.Name}'s Reflect barrier was restored!");
        }
        // SCUS_972.03 0x00247F90..0x00248054: per-MonsterId post-action hooks (M#44 Virsago, M#254 Barbarossa).
        if (actor.MonsterId == VirsagoMonsterId && actionId == 500)
        {
            actor.EyeForAnEyeArmed = true;
            RecordBossGimmick(enemyIndex, $"{actor.Name} readied a counter stance!");
        }
        else if (actor.MonsterId == 254 && actionId == 237)
        {
            actor.ActiveBoostTurns50 = 0;
            actor.ActiveBoostTurns100 = 0;
        }
        // F#124 / F#125 Nega Filgaia #515 Arcana Disaster (0x00247424..0x0024753C): escalates all 8 elemental affinities by 1 step.
        if (FormationId is 124 or 125 && actionId == 515)
        {
            foreach (Wild3Element el in AllRetailElements)
                EscalateNegaFilgaiaElement(actor, el, allowAbsorb: FormationId == 125);
            RecordBossGimmick(enemyIndex, $"{actor.Name} shifted all elemental barriers!");
        }
        // F#128 Final Boss Nega Filgaia (0x0024777C..0x00247AB4): #510 Blessing & #549..#552 Elemental Orb Formations seal stats (999) and clear weaknesses.
        if (FormationId == NegaFilgaiaFinalFormationId && actor.MonsterId == NegaFilgaiaFinalMonsterId)
        {
            static void ClearWeak(Wild3Enemy target, Wild3Element el)
            {
                if (target.AffinityOf(el) == Wild3Affinity.Weak)
                {
                    target.SetElementAffinity(el, Wild3Affinity.Normal);
                    if (target.WeakElement == el) target.WeakElement = Wild3Element.None;
                }
            }
            switch (actionId)
            {
                case 510: // Blessing of the Planet's Life Force
                    actor.SetBaseStats(defense: 999, magic: 999, magicDefense: 999, reflex: 999);
                    foreach (Wild3Element el in AllRetailElements) ClearWeak(actor, el);
                    RecordBossGimmick(enemyIndex, $"{actor.Name} sealed all planetary parameters!");
                    break;
                case 552: // Vanda Formation (Fire/Wind -> RFX=999)
                    ClearWeak(actor, Wild3Element.Fire);
                    ClearWeak(actor, Wild3Element.Wind);
                    actor.SetBaseStats(reflex: 999);
                    RecordBossGimmick(enemyIndex, $"{actor.Name}: Vanda Formation sealed RFX!");
                    break;
                case 551: // Krukmer Formation (Thunder/Light -> MGR=999)
                    ClearWeak(actor, Wild3Element.Thunder);
                    ClearWeak(actor, Wild3Element.Light);
                    actor.SetBaseStats(magicDefense: 999);
                    RecordBossGimmick(enemyIndex, $"{actor.Name}: Krukmer Formation sealed MGR!");
                    break;
                case 550: // Matricaria Formation (Ice/Earth -> DEF=999)
                    ClearWeak(actor, Wild3Element.Ice);
                    ClearWeak(actor, Wild3Element.Earth);
                    actor.SetBaseStats(defense: 999);
                    RecordBossGimmick(enemyIndex, $"{actor.Name}: Matricaria Formation sealed DEF!");
                    break;
                case 549: // Oricoflagamus Formation (Water/Dark -> MAG=999)
                    ClearWeak(actor, Wild3Element.Water);
                    ClearWeak(actor, Wild3Element.Dark);
                    actor.SetBaseStats(magic: 999);
                    RecordBossGimmick(enemyIndex, $"{actor.Name}: Oricoflagamus Formation sealed MAG!");
                    break;
            }
        }

        if (actor.Forms.Count < 2) return;
        // SCUS_972.03 0x0024A864 (xori s2, v0, 1): Shelter Charge (#724) / Scissors Attack (#334) toggle Form 0 <-> Form 1.
        if (actionId is 724 or 334)
        {
            int nextForm = actor.CurrentFormIndex ^ 1;
            if (nextForm < actor.Forms.Count && actor.TransformToForm(nextForm, _catalog, refillHp: false))
            {
                LastTransformedEnemyIndex = enemyIndex;
                LastTransformedFormIndex = nextForm;
                _log.Add($"{actor.Name} shifts to Form {nextForm + 1}!");
            }
            return;
        }
        // SCUS_972.03 0x00246B84 / 0x00246BA8 / 0x00246E34: Closes briefly (#426), Annihilator (#427), Anti-Terror Field (#428),
        // High-power barrier (#400), Wide Barrier (#402), Teardrop (#449), The core is exposed! (#508) shift Form 0 -> Form 1 preserving HP.
        if (actionId is 400 or 402 or 426 or 427 or 428 or 449 or 508 && actor.CurrentFormIndex == 0)
        {
            if (actor.TransformToForm(1, _catalog, refillHp: false))
            {
                LastTransformedEnemyIndex = enemyIndex;
                LastTransformedFormIndex = 1;
                _log.Add($"{actor.Name} shifts to Form 2!");
            }
        }
    }

    /// <summary>Evaluates retail HP-threshold multi-form boss transitions (<c>SCUS_972.03 0x00247F58</c>: &lt;50% HP Form 0 -&gt; 1, &lt;25% HP Form 1 -&gt; 2).</summary>
    private void CheckMultiFormTransitions()
    {
        if (!IsBossBattle) return;
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            Wild3Enemy enemy = Enemies[ei];
            if (!enemy.Alive || enemy.Forms.Count < 2) continue;
            int hpPct = (int)((long)enemy.Hp * 100 / Math.Max(1, enemy.MaxHp));
            if (FormationId == GoldrakeFormationId && enemy.CurrentFormIndex == 0) continue;
            if (enemy.CurrentFormIndex == 0
                && hpPct < 50
                && HasCombatFormStats(enemy.Forms[1])
                && FormsDiffer(enemy.Forms[0], enemy.Forms[1])
                && !HasExplicitFormShiftAction(enemy.Forms[0]))
            {
                if (enemy.TransformToForm(1, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = ei;
                    LastTransformedFormIndex = 1;
                    _log.Add($"{enemy.Name} shifts to Form 2!");
                }
            }
            else if (enemy.CurrentFormIndex == 1
                && enemy.Forms.Count > 2
                && hpPct < 25
                && HasCombatFormStats(enemy.Forms[2])
                && FormsDiffer(enemy.Forms[1], enemy.Forms[2]))
            {
                if (enemy.TransformToForm(2, _catalog, refillHp: false))
                {
                    LastTransformedEnemyIndex = ei;
                    LastTransformedFormIndex = 2;
                    _log.Add($"{enemy.Name} shifts to Form 3!");
                }
            }
        }
    }

    /// <summary>
    /// Processes retail on-enemy-death boss hooks (<c>SCUS_972.03 0x0024A940..0x0024B190</c>), updating <c>BattleCounter</c>
    /// state machines (<c>F#32/46/48/62/66/69/76/80/87/92/97/115</c>) and unsealing <c>F#128 Nega Filgaia</c>'s 4 elemental orbs.
    /// </summary>
    private void ProcessRetailOnEnemyDeathHooks()
    {
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            if (Enemies[ei].Alive || !_processedDeadEnemies.Add(ei)) continue;
            Wild3Enemy dead = Enemies[ei];
            // Data-driven BTLMON.BIN on-death final attacks (Condition == 23 with Secondary 22/23: M#178 Remnant #443, M#179 Dust Man #444).
            if (dead.AiRules is { Count: > 0 } deathRules)
            {
                for (int ri = 0; ri < deathRules.Count; ri++)
                {
                    Wild3MonsterAiRule dr = deathRules[ri];
                    if (!dr.IsDeathReactionRule) continue;
                    if (dr.ActionId == 443)
                    {
                        int killerIdx = dead.LastAttackerMemberIndex >= 0 && dead.LastAttackerMemberIndex < World.Party.Count && World.Party[dead.LastAttackerMemberIndex].Hp > 0
                            ? dead.LastAttackerMemberIndex : -1;
                        if (killerIdx < 0)
                            for (int pi = 0; pi < World.Party.Count; pi++)
                                if (IsPartyMemberOnField(pi) && World.Party[pi].Hp > 0) { killerIdx = pi; break; }
                        if (killerIdx >= 0)
                        {
                            Wild3PartyMember victim = World.Party[killerIdx];
                            int drained = Math.Min(victim.Experience, Math.Max(10, victim.Experience / 20));
                            victim.Experience -= drained;
                            LastEnemyDrainedExp += drained;
                            LastEnemyDeathDrainedExp += drained;
                            LastEnemyDeathReactionName = _catalog is { SkillNames.Count: > 443 } && _catalog.SkillNames[443].Length > 0 ? _catalog.SkillNames[443] : "Don't forget me!";
                            _log.Add($"{dead.Name}: {LastEnemyDeathReactionName} {victim.Name}'s EXP decreased by {drained}!");
                        }
                    }
                    else if (dr.ActionId == 444)
                    {
                        int totalDrained = 0;
                        for (int pi = 0; pi < World.Party.Count; pi++)
                        {
                            if (!IsPartyMemberOnField(pi)) continue;
                            Wild3PartyMember pm = World.Party[pi];
                            if (pm.Hp <= 0) continue;
                            int drained = Math.Min(pm.Experience, Math.Max(10, pm.Experience / 20));
                            pm.Experience -= drained;
                            totalDrained += drained;
                        }
                        LastEnemyDrainedExp += totalDrained;
                        LastEnemyDeathDrainedExp += totalDrained;
                        LastEnemyDeathReactionName = _catalog is { SkillNames.Count: > 444 } && _catalog.SkillNames[444].Length > 0 ? _catalog.SkillNames[444] : "Don't forget us!";
                        _log.Add($"{dead.Name}: {LastEnemyDeathReactionName} Party EXP decreased by {totalDrained}!");
                    }
                }
            }
            switch (FormationId)
            {
                case 32 or 46 when ei == 1:
                    SetBattleCounter(0, 1);
                    break;
                // SCUS_972.03 0x0024AB80..0x0024ABE8: F#36 Goldrake transforms Form 0 -> Form 1 on death (refills HP and continues fight).
                case GoldrakeFormationId when ei == 0 && dead.CurrentFormIndex == 0 && dead.Forms.Count >= 2:
                    if (dead.TransformToForm(1, _catalog, refillHp: true))
                    {
                        _processedDeadEnemies.Remove(ei);
                        LastTransformedEnemyIndex = ei;
                        LastTransformedFormIndex = 1;
                        _log.Add($"{dead.Name} shifts to Form 2!");
                    }
                    break;
                case 48 or 62 or 66 when ei == 0:
                    SetBattleCounter(0, 1);
                    break;
                // SCUS_972.03 0x0024AC50..0x0024AD10: only F#69 records the first dead slot in BattleCounter[0]; both F#69 and F#87 set BattleCounter[1] = 4 - living.
                case 69 or 87:
                    if (FormationId == 69 && GetBattleCounter(0) == 0) SetBattleCounter(0, ei + 4);
                    SetBattleCounter(1, Math.Max(0, 4 - CountLivingEnemies()));
                    break;
                // SCUS_972.03 0x00200398..0x00200468: F#70 (Pyrodrake/Leehalt) defeating Pyrodrake (slot 4 = ei 0) ends the battle immediately.
                case 70 when ei == 0:
                    for (int oi = 0; oi < Enemies.Count; oi++)
                    {
                        if (oi == ei || !Enemies[oi].Alive) continue;
                        Enemies[oi].Hp = 0;
                        _fledEnemies.Add(oi);
                        _processedDeadEnemies.Add(oi);
                    }
                    break;
                case 76 when dead.MonsterId == LeehaltProphetMonsterId:
                    SetBattleCounter(0, 1);
                    break;
                case 80:
                    SetBattleCounter(0, ei + 4);
                    SetBattleCounter(1, 1);
                    break;
                case LombardiaFormationId:
                    dead.Airborne = false;
                    break;
                // SCUS_972.03 0x0024AA00..0x0024AAA4: F#90 (Leehalt/Melody/Malik) Melody (ei == 1) death triggers #56 Reset.
                case LeehaltMelodyMalikFormationId when ei == 1:
                    ApplyResetFieldAndStatus();
                    _log.Add($"{dead.Name}: Reset!");
                    break;
                // SCUS_972.03 0x0024B11C..0x0024B170: F#91 Ephrem Zein guarantees #134 Dragon Idol spoil on defeat only if not already Pickpocketed (+0x0E != 0).
                case EphremZeinFormationId when ei == 0 && !dead.Stolen:
                    _guaranteedBossDropItemId = DragonIdolItemId;
                    dead.Stolen = true;
                    break;
                // SCUS_972.03 0x0024AD94..0x0024AE20 + 0x001FF2C4..0x001FF37C: OnEnemyDeath runs before dying slot's active bit clears (t0 = living + 1), so 4 - t0 == 3 - living.
                case LuranaireZeinFormationId:
                    SetBattleCounter(0, Math.Max(0, 3 - CountLivingEnemies()));
                    break;
                // SCUS_972.03 0x001FFFB8..0x001FFFD8: F#93 Zaverga Zein guarantees #153 Bone spoil on defeat.
                case ZavergaZeinFormationId when ei == 0:
                    _guaranteedBossDropItemId = BoneItemId;
                    break;
                // SCUS_972.03 0x0024AA18..0x0024AAA4 & 0x0024AE24: F#97 (Malik/Melody) Melody (ei == 1) death triggers #56 Reset + counter update.
                case MalikMelodyFormationId:
                    if (ei == 1)
                    {
                        ApplyResetFieldAndStatus();
                        _log.Add($"{dead.Name}: Reset!");
                    }
                    SetBattleCounter(1, ei + 4);
                    SetBattleCounter(2, 1);
                    break;
                // SCUS_972.03 0x0024AE40 & 0x00200364..0x00200468: F#115 (Disaster Luck/Tiamat) defeating Tiamat (slot 5 = ei 1) ends the battle immediately;
                // defeating Disaster Luck sets BattleCounter[0] = 1.
                case 115 when ei == 1:
                    for (int oi = 0; oi < Enemies.Count; oi++)
                    {
                        if (oi == ei || !Enemies[oi].Alive) continue;
                        Enemies[oi].Hp = 0;
                        _fledEnemies.Add(oi);
                        _processedDeadEnemies.Add(oi);
                    }
                    break;
                case 115 when dead.MonsterId == DisasterLuckMonsterId:
                    SetBattleCounter(0, 1);
                    break;
                // SCUS_972.03 0x0024AE98..0x0024AED8: F#127 (Messenger/Nega Filgaia/Messenger) defeating either Messenger (slot 4/6 = ei 0/2)
                // strips Nega Filgaia's InnateReflect (+0xA8 & 0x01) and active Reflect barrier.
                case NegaFilgaiaMessengersFormationId when (ei == 0 || ei == 2) && Enemies.Count >= 2 && Enemies[1].Alive:
                    Enemies[1].TraitFlags &= ~Wild3MonsterTraits.InnateReflect;
                    Enemies[1].Reflecting = false;
                    RecordBossGimmick(1, $"{Enemies[1].Name}'s Reflect barrier collapsed!");
                    break;
                // SCUS_972.03 0x0024AEE0..0x0024B114: F#128 Final Boss Nega Filgaia 4 elemental orbs (1=Vanda, 2=Krukmer, 3=Matricaria, 4=Oricoflagamus).
                case NegaFilgaiaFinalFormationId when ei is >= 1 and <= 4 && Enemies.Count >= 5 && Enemies[0].Alive:
                {
                    Wild3Enemy nf = Enemies[0];
                    if (ei == 1)
                    {
                        nf.SetBaseStats(reflex: GetBattleCounter(0));
                        nf.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                        nf.SetElementAffinity(Wild3Element.Wind, Wild3Affinity.Weak);
                        _pendingBossDeathEffects.Add(new Wild3BossDeathEffect(1, 0, 0, "RFX", "Fire/Wind"));
                        _log.Add("Nega Filgaia's RFX returned to normal! Loses resistance to Fire/Wind element.");
                    }
                    else if (ei == 2)
                    {
                        nf.SetBaseStats(magicDefense: GetBattleCounter(1));
                        nf.SetElementAffinity(Wild3Element.Light, Wild3Affinity.Weak);
                        nf.SetElementAffinity(Wild3Element.Thunder, Wild3Affinity.Weak);
                        _pendingBossDeathEffects.Add(new Wild3BossDeathEffect(2, 0, 1, "MGR", "Light/Thunder"));
                        _log.Add("Nega Filgaia's MGR returned to normal! Loses resistance to Light/Thunder element.");
                    }
                    else if (ei == 3)
                    {
                        nf.SetBaseStats(defense: GetBattleCounter(2));
                        nf.SetElementAffinity(Wild3Element.Ice, Wild3Affinity.Weak);
                        nf.SetElementAffinity(Wild3Element.Earth, Wild3Affinity.Weak);
                        _pendingBossDeathEffects.Add(new Wild3BossDeathEffect(3, 0, 2, "DEF", "Ice/Earth"));
                        _log.Add("Nega Filgaia's DEF returned to normal! Loses resistance to Ice/Earth element.");
                    }
                    else
                    {
                        nf.SetBaseStats(magic: GetBattleCounter(3));
                        nf.SetElementAffinity(Wild3Element.Dark, Wild3Affinity.Weak);
                        nf.SetElementAffinity(Wild3Element.Water, Wild3Affinity.Weak);
                        _pendingBossDeathEffects.Add(new Wild3BossDeathEffect(4, 0, 3, "MAG", "Dark/Water"));
                        _log.Add("Nega Filgaia's MAG returned to normal! Loses resistance to Dark/Water element.");
                    }
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Evaluates retail mid-battle story/boss triggers and universal monster stance sync
    /// (<c>SCUS_972.03 0x00244020..0x00245204</c>):
    /// <list type="bullet">
    ///   <item>Universal <c>Critter</c> (<c>M#120</c>, <c>0x00245074..0x00245204</c>): <c>SpeedBoosted</c> (<c>+0x26F5</c>) grants/clears <c>PhysicalGuard</c> (<c>+0xA8 &amp; 0x04</c>).</item>
    ///   <item><c>F#97 Malik &amp; Melody</c> (<c>0x00244E10..0x00244EB0</c>): <c>BattleCounter[0] == 1</c> + <c>Enemies[0].SpeedHalved</c> (<c>+0x2705</c>) strips <c>PhysicalGuard</c> and sets <c>BattleCounter[0] = 2</c>.</item>
    ///   <item><c>F#35</c> (<c>0x0024440C..0x0024446C</c>): <c>BattleCounter[1] &gt;= 5</c> grants <c>Party[0].Fp = 100</c>, <c>BattleCounter[0] = 1</c>, and <c>Flag[2045]</c>.</item>
    ///   <item><c>F#36</c> (<c>0x00244470..0x002444DC</c>): <c>BattleCounter[1] &gt;= 5</c> sets <c>BattleCounter[0] = 1</c> and <c>Flag[2045]</c>.</item>
    ///   <item><c>F#32</c> (<c>0x0024420C..0x00244340</c>): <c>BattleCounter[1] == 1</c> refills living party ARM bullets &amp; triggers <c>Flag[2045]</c>; <c>BattleCounter[0] == 1</c> ends the battle cleanly (<c>0x58E340 |= 0x40</c>).</item>
    ///   <item>Scripted battle conclusions (<c>0x58E340 |= 0x40</c>): <c>F#48/62</c> (<c>c0 == 1</c>), <c>F#1100</c> (Round 3), <c>F#58/72</c> (Round 4), <c>F#1101/1102</c> (Round 5).</item>
    /// </list>
    /// </summary>
    private void ConcludeScriptedBattleCore()
    {
        ScriptedBattleEnded = true;
        Outcome = Wild3BattleOutcome.Victory;
        World.LastBattleRoundCount = Math.Max(1, BattleRoundCount + 1);
        SyncVehicleHpToWorld();
        ClearBattleOnlyStatuses();
    }

    public bool EvaluateRetailStoryBattleTriggers(bool evaluateRoundTimers = false)
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return false;
        bool triggered = false;

        // Universal Monster #120 (Critter, SCUS_972.03 0x00245074..0x00245204): SpeedBoosted (+0x26F5) toggles PhysicalGuard (+0xA8 bit 0x04).
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            Wild3Enemy e = Enemies[ei];
            if (!e.Alive || e.MonsterId != 120) continue;
            bool shouldGuard = e.SpeedBoosted;
            bool hasGuard = e.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalGuard);
            if (shouldGuard && !hasGuard)
            {
                e.TraitFlags |= Wild3MonsterTraits.PhysicalGuard;
                triggered = true;
            }
            else if (!shouldGuard && hasGuard)
            {
                e.TraitFlags &= ~Wild3MonsterTraits.PhysicalGuard;
                triggered = true;
            }
        }

        void TriggerStoryEvent(int phase)
        {
            _storyEvent1Triggered = true;
            LastStoryBattleEventPhase = phase;
            if (World.ValueCount > 2045) World[2045] = 1;
            triggered = true;
        }

        void ConcludeScriptedBattle()
        {
            ConcludeScriptedBattleCore();
            triggered = true;
        }

        int round1Based = BattleRoundCount + 1;
        switch (FormationId)
        {
            case 32: // Opening Train (SCUS_972.03 0x0024420C..0x00244340)
                if (!_storyEvent1Triggered && GetBattleCounter(1) == 1)
                {
                    for (int mi = 0; mi < World.Party.Count && mi < 4; mi++)
                    {
                        Wild3PartyMember pm = World.Party[mi];
                        if (pm.Hp > 0 && pm.MaxBullets > 0) pm.Bullets = pm.MaxBullets;
                    }
                    TriggerStoryEvent(1);
                }
                if (GetBattleCounter(0) == 1)
                    ConcludeScriptedBattle();
                break;

            case 35: // Gallows Prologue Hobgob Boss (SCUS_972.03 0x0024440C..0x0024446C)
                if (!_storyEvent1Triggered && GetBattleCounter(1) >= 5)
                {
                    SetBattleCounter(0, 1);
                    if (World.Party.Count > 0) World.Party[0].Fp = 100;
                    TriggerStoryEvent(1);
                }
                break;

            case GoldrakeFormationId: // F#36 Clive Prologue Goldrake (SCUS_972.03 0x00244470..0x002444DC)
                if (!_storyEvent1Triggered && GetBattleCounter(1) >= 5)
                {
                    SetBattleCounter(0, 1);
                    TriggerStoryEvent(1);
                }
                break;

            case 46: // F#46 Janus + Romero + Dario (SCUS_972.03 0x002444E0..0x002445A0)
                if (!_storyEvent1Triggered && World.ScriptRegisters[45] == 0 && GetBattleCounter(1) == 1)
                {
                    World.ScriptRegisters[45] = 1;
                    if (World.ScriptRegisters.Count > 108) World.ScriptRegisters[108] = 1;
                    TriggerStoryEvent(1);
                }
                if (!_storyEvent2Triggered && World.ScriptRegisters[46] == 0 && GetBattleCounter(0) == 1)
                {
                    _storyEvent2Triggered = true;
                    World.ScriptRegisters[46] = 1;
                    if (World.ScriptRegisters.Count > 108) World.ScriptRegisters[108] = 2;
                    LastStoryBattleEventPhase = 2;
                    if (World.ValueCount > 2045) World[2045] = 1;
                    triggered = true;
                }
                break;

            case 48 or 62: // Schrodinger Family (SCUS_972.03 0x002445A4..0x00244660)
                if (FormationId == 62 && !_storyEvent1Triggered && GetBattleCounter(1) == 1)
                    TriggerStoryEvent(1);
                if (GetBattleCounter(0) == 1)
                    ConcludeScriptedBattle();
                break;

            case 58 or 72: // Timed Janus Story Encounters (SCUS_972.03 0x00244860 / 0x002449F4: Round 4)
                if (evaluateRoundTimers && round1Based >= 4)
                    ConcludeScriptedBattle();
                break;

            case AsgardMelodyFormationId: // F#66 Asgard + Melody (SCUS_972.03 0x0024489C..0x00244954: Round 2 story event)
                if (evaluateRoundTimers && !_storyEvent1Triggered && round1Based >= 2)
                    TriggerStoryEvent(1);
                break;

            case 76: // F#76 Leehalt + Janus (SCUS_972.03 0x00244AA8..0x00244BE4: c0 == 1 story phase shift)
                if (!_storyEvent1Triggered && GetBattleCounter(0) == 1)
                    TriggerStoryEvent(1);
                break;

            case MalikMelodyFormationId: // F#97 Malik & Melody (SCUS_972.03 0x00244E10..0x00244EB0)
                if (GetBattleCounter(0) == 1 && Enemies.Count > 0 && Enemies[0].Alive && Enemies[0].SpeedHalved)
                {
                    Enemies[0].TraitFlags &= ~Wild3MonsterTraits.PhysicalGuard;
                    SetBattleCounter(0, 2);
                    triggered = true;
                }
                break;

            case NebirosFormationId: // F#107 Nebiros (SCUS_972.03 0x00244F18..0x00244F98: per-round story event)
                if (evaluateRoundTimers && GetBattleCounter(1) != round1Based - 1)
                {
                    SetBattleCounter(1, round1Based - 1);
                    TriggerStoryEvent(1);
                }
                break;

            case 1100: // Timed Story Encounter (SCUS_972.03 0x00245000: Round 3)
                if (evaluateRoundTimers && round1Based >= 3)
                    ConcludeScriptedBattle();
                break;

            case SiegfriedStoryFormationId or 1102: // F#1101/1102 Siegfried Story Duel (SCUS_972.03 0x0024503C: Round 5)
                if (evaluateRoundTimers && round1Based >= 5)
                    ConcludeScriptedBattle();
                break;
        }
        return triggered;
    }

    private void EvaluateOutcome()
    {
        if (Outcome != Wild3BattleOutcome.Ongoing) return;
        CheckMultiFormTransitions();
        ProcessRetailOnEnemyDeathHooks();
        EvaluateRetailStoryBattleTriggers(evaluateRoundTimers: false);
        if (Outcome != Wild3BattleOutcome.Ongoing) return;
        bool anyEnemyAlive = false;
        foreach (Wild3Enemy enemy in Enemies)
            if (enemy.Alive) { anyEnemyAlive = true; break; }
        if (!anyEnemyAlive)
        {
            Outcome = Wild3BattleOutcome.Victory;
            World.LastBattleRoundCount = Math.Max(1, BattleRoundCount + 1);
            int totalGella = 0;
            int recoveredStolenGella = 0;
            int totalExp = 0;
            bool anyZavergaGellaCard = false;
            for (int ei = 0; ei < Enemies.Count; ei++)
            {
                if (_fledEnemies.Contains(ei) || Enemies[ei].AbsorbedByCombine) continue;
                Wild3Enemy enemy = Enemies[ei];
                // SCUS_972.03 0x00200050..0x002000DC: Gella Card (combatant flag 0x0400) doubles THIS enemy's GellaReward.
                totalGella += enemy.GellaReward;
                if (_gellaCardEnemies.Contains(ei))
                {
                    totalGella += enemy.GellaReward;
                    anyZavergaGellaCard = true;
                }
                // SCUS_972.03 0x001FF8F4..0x001FF968: defeating an enemy that stole Gella returns it to battle victory Gella.
                if (_enemyStolenGella.TryGetValue(ei, out int recoveredGella) && recoveredGella > 0)
                    recoveredStolenGella += recoveredGella;
                // SCUS_972.03 0x001FF834..0x001FF8F4: defeating an enemy that stole items returns them to battle spoils.
                if (_enemyStolenItems.TryGetValue(ei, out List<int>? recoveredItems))
                {
                    foreach (int recItemId in recoveredItems)
                    {
                        if (_droppedItems.Count >= SpoilsLimit) break;
                        World.SetItemCount(recItemId, World.GetItemCount(recItemId) + 1);
                        _droppedItems.Add(recItemId);
                    }
                }
                totalExp += enemy.ExpReward;
                // SCUS_972.03 0x001FF3E0..0x001FF834: two-stage drop roll (spoils cap at 24).
                // Stage 1 (+0x2E/+0x30 rare drop): rolls rand() % 100 < RareDropRate (or Lucky Shot #16). Under Lucky
                // Shot, when both slots have rates, rand() % (DropRate + RareDropRate + 1) < DropRate selects DropItemId
                // instead of RareDropItemId (0x1FF5E0..0x1FF6A0). Stage 2 (+0x0C/+0x0E normal drop) runs only if Stage 1
                // did not award an item.
                bool luckyKill = _luckyShotKills.Contains(ei);
                bool droppedRareStage = false;
                // SCUS_972.03 0x001FF398 (0x58E340 & 0x8018) & 0x001FF3DC: boss, Horseback (0x8000), Sandcraft (0x10), and Lombardia (0x08) skip Stage 1 rare drop and roll Stage 2 directly
                if (!IsBossBattle && !IsHorsebackBattle && !IsSandcraftBattle && !IsLombardiaBattle && enemy.RareDropItemId >= 0 && enemy.RareDropRate > 0 && _droppedItems.Count < SpoilsLimit
                    && (luckyKill || _random.Next(100) < enemy.RareDropRate))
                {
                    int awarded = enemy.RareDropItemId;
                    if (luckyKill && enemy.DropItemId >= 0 && enemy.DropRate > 0
                        && _random.Next(enemy.DropRate + enemy.RareDropRate + 1) < enemy.DropRate)
                        awarded = enemy.DropItemId;
                    World.SetItemCount(awarded, World.GetItemCount(awarded) + 1);
                    _droppedItems.Add(awarded);
                    droppedRareStage = true;
                }
                if (!droppedRareStage && enemy.DropItemId >= 0 && _droppedItems.Count < SpoilsLimit
                    && (luckyKill || (enemy.DropRate > 0 && _random.Next(100) < enemy.DropRate)))
                {
                    World.SetItemCount(enemy.DropItemId, World.GetItemCount(enemy.DropItemId) + 1);
                    _droppedItems.Add(enemy.DropItemId);
                }
                // SCUS_972.03 0x001FF994..0x001FFD80: elemental killing blow drops one matching Gem per set element bit
                // (up to SpoilsLimit=24), gated by monsterData->+0x08 (ExpReward > 0).
                if (enemy.ExpReward > 0 && _droppedItems.Count < SpoilsLimit && _elementalKillBits.TryGetValue(ei, out ushort killBits) && killBits != 0)
                {
                    for (int bit = 0; bit < 8 && _droppedItems.Count < SpoilsLimit; bit++)
                    {
                        ushort mask = (ushort)(1 << bit);
                        if ((killBits & mask) == 0) continue;
                        int gemId = ElementalGemItemId(mask);
                        if (gemId >= 0)
                        {
                            World.SetItemCount(gemId, World.GetItemCount(gemId) + 1);
                            _droppedItems.Add(gemId);
                        }
                    }
                }
            }
            // SCUS_972.03 0x002000E0..0x00200168: F#93 Zaverga Zein hardcodes baseExp=68,000 (0x109A0) and baseGella=80,000 (0x13880, doubled to 160,000 with Gella Card 0x400).
            if (FormationId == ZavergaZeinFormationId)
            {
                totalExp = 68_000;
                totalGella = anyZavergaGellaCard ? 160_000 : 80_000;
            }
            // SCUS_972.03 0x00233E64..0x00233ED8: 0x5BED40 (baseGella for #50 Gella Boost) holds enemy + Gella Card Gella ONLY;
            // recoveredStolenGella is added to total battle Gella (0x5BECE0) without being doubled by #50 Gella Boost.
            int baseGella = totalGella;
            totalGella += recoveredStolenGella;
            if (_guaranteedBossDropItemId >= 0 && _droppedItems.Count < SpoilsLimit && !_droppedItems.Contains(_guaranteedBossDropItemId))
            {
                World.SetItemCount(_guaranteedBossDropItemId, World.GetItemCount(_guaranteedBossDropItemId) + 1);
                _droppedItems.Add(_guaranteedBossDropItemId);
            }
            _bonusTags.Clear();
            if (LuckyCardActive) _bonusTags.Add("Lucky Card (2x EXP)");
            if (GellaCardActive) _bonusTags.Add("Gella Card (2x Gella)");
            // SCUS_972.03 0x0023F7B0 -> 0x00185D70 -> 0x00233EE8..0x00234014: each Drifter's Bonus EXP tenths
            // starts at 0 (x 1.0 when no Personal Skills triggered, matching early longplay battles) and rises +0.1x per PS trigger.
            int leaderSlot = IsSurroundedSoloBattle ? SurroundedVictimIndex : 0;
            if (!IsSurroundedSoloBattle && !IsPartyMemberOnField(leaderSlot))
            {
                for (int mi = 0; mi < World.Party.Count; mi++)
                    if (IsPartyMemberOnField(mi)) { leaderSlot = mi; break; }
            }
            int leaderBonusTenths = GetBonusTenths(leaderSlot);
            BonusMultiplier = Math.Min(99, 10 + leaderBonusTenths) / 10.0f;
            int gellaBoostHolders = 0, maxExpBoostRank = 0;
            bool anyKo = false;
            for (int mi = 0; mi < World.Party.Count; mi++)
            {
                if (!IsPartyMemberOnField(mi)) continue;
                Wild3PartyMember m = World.Party[mi];
                // SCUS_972.03 0x0018EE10(50) -> 0x0018EE60..0x0018EEF8: party PS sum includes ALL active party slots (even KO'd members).
                gellaBoostHolders += Math.Max(0, SkillRank(m, Wild3PersonalSkill.GellaBoost));
                if (m.Hp <= 0) { anyKo = true; continue; }
                if (SkillRank(m, Wild3PersonalSkill.ExpBoost) > maxExpBoostRank) maxExpBoostRank = SkillRank(m, Wild3PersonalSkill.ExpBoost);
            }
            // SCUS_972.03 0x00200050..0x002000DC + 0x00233E80..0x00233ED8 + 0x0018EE48: per-enemy Gella Card (0x400) already
            // doubled each marked enemy into battle baseGella (0x5BED40), then #50 Gella Boost adds +baseGella when
            // rand % 100 <= 25 * 0x18EE10(50) (0x18EE10 returns 0 in Sandcraft/Lombardia vehicle battles).
            int finalGella = totalGella;
            if (!IsSandcraftBattle && !IsLombardiaBattle && RollGellaBoost(gellaBoostHolders, _random))
            {
                finalGella += baseGella;
                _bonusTags.Add("Gella Boost (2x Gella)");
            }
            if (maxExpBoostRank > 0) _bonusTags.Add($"EXP Boost (+{maxExpBoostRank * 10}%)");
            int baseExp = totalExp;
            LastBaseExp = baseExp;
            LastGainedGella = finalGella;
            LastGainedExp = 0;
            BattleGrade = !anyKo && BonusMultiplier >= 1.5f ? 'S' : (!anyKo ? 'A' : (BonusMultiplier >= 1.25f ? 'B' : 'C'));
            World.TotalBattlesWon++;
            World.TotalGellaEarned += finalGella;
            World.Gella = (int)Math.Min(Wild3EventVm.MaxGella, (long)World.Gella + finalGella);
            _newBestiaryEntries.Clear();
            for (int ei = 0; ei < Enemies.Count; ei++)
            {
                if (_fledEnemies.Contains(ei)) continue;
                Wild3Enemy e = Enemies[ei];
                if (World.RecordDefeatedMonster(e.MonsterId >= 0 ? e.MonsterId : FormationId))
                    _newBestiaryEntries.Add(e.Name);
            }
            World.AdvanceGardenGrowth();
            World.RechargeEncounterGauge(World.RetailPostBattleEcnRecharge(IsSandcraftBattle || IsLombardiaBattle));
            _hpVitBeforeRecovery.Clear();
            _lastGainedExpPerMember.Clear();
            _lastBonusMultiplierPerMember.Clear();
            _mtcLeveledUpMembers.Clear();
            bool hasCorpseRingVictory = World.GetItemCount(Wild3ItemIds.CorpseRing) > 0;
            foreach (Wild3PartyMember member in World.Party) _hpVitBeforeRecovery.Add((member.Hp, member.Vit));
            for (int mi = 0; mi < World.Party.Count; mi++)
            {
                if (!IsPartyMemberOnField(mi))
                {
                    _lastGainedExpPerMember.Add(0);
                    _lastBonusMultiplierPerMember.Add(0.0f);
                    continue;
                }
                Wild3PartyMember member = World.Party[mi];
                if (member.Hp <= 0)
                {
                    // SCUS_972.03 0x00234218..0x00234234 + 0x0018E3C0: KO'd Drifters get 0 EXP, increment KoCount, and revive at 1 HP.
                    member.KoCount++;
                    member.Hp = 1;
                    _lastGainedExpPerMember.Add(0);
                    _lastBonusMultiplierPerMember.Add(0.0f);
                    continue;
                }
                int beforeLevel = member.Level;
                // SCUS_972.03 0x00233EDC..0x00234014 + 0x0023410C..0x002341EC: min(99, bonus + 10 + psRank(i, 49) + (luckyCard && !vehicle ? 10 : 0))
                bool applyLuckyCard = !IsSandcraftBattle && !IsLombardiaBattle && _luckyCardMembers.Contains(mi);
                int multTenths = RetailExpMultiplierTenths(GetBonusTenths(mi), SkillRank(member, Wild3PersonalSkill.ExpBoost), applyLuckyCard);
                bool amnesiac = member.Status.HasFlag(Wild3Status.Amnesia);
                int memberExp = amnesiac ? 0 : baseExp * multTenths / 10;
                _lastGainedExpPerMember.Add(memberExp);
                _lastBonusMultiplierPerMember.Add(amnesiac ? 0.0f : multTenths / 10.0f);
                // SCUS_972.03 0x002347F8 & 0x00234938: EXP is capped at 9,999,999 (0x98967F) or the loaded ExperienceTable ceiling.
                IReadOnlyList<int> levels = World.ExperienceTable;
                int expCap = levels.Count > 0 ? Math.Min(9_999_999, levels[^1]) : 9_999_999;
                if (memberExp > 0)
                    member.Experience = (int)Math.Min(expCap, (long)member.Experience + memberExp);
                while (member.Level < Wild3PartyMember.MaxLevel && member.Level - 1 < levels.Count && member.Experience >= levels[member.Level - 1])
                    member.ApplyLevelUp(World.StatsFor(member), hasCorpseRingVictory, _random, EffectiveBattleMaxHp);
                if (member.Level > beforeLevel) _leveledUpMembers.Add(member.Name);
                // SCUS_972.03 0x00234968 -> 0x0018E2E0: post-battle MTC level-up check
                if (World.CheckAndApplyMtcLevelUp(member) > 0) _mtcLeveledUpMembers.Add(member.Name);
            }
            LastGainedExp = leaderSlot >= 0 && leaderSlot < _lastGainedExpPerMember.Count ? _lastGainedExpPerMember[leaderSlot] : 0;
            // SCUS_972.03 0x00234070..0x002340A8 runs before Level-Up MaxHP delta (0x0018E1E8), so sync post-battle VehicleHp first.
            SyncVehicleHpToWorld();
            if (_leveledUpMembers.Count > 0) World.SyncVehicleMaxHp();
            // SCUS_972.03 0x00234A24..0x00234BC8: post-battle VIT recovery iterates active party slots 0x6648A0[0..3] != -1
            // AFTER KO'd Drifters revive to 1 HP. Under Surrounded (0x0016DB90..0x0016DBA8), 0x6648A0[1..3] remain -1 until
            // state-99 fade-out (0x00234F10..0x00234F74), so only the lone on-field victim spends VIT/heals HP.
            if (!hasCorpseRingVictory)
            {
                for (int mi = 0; mi < World.Party.Count; mi++)
                {
                    if (!IsPartyMemberOnField(mi)) continue;
                    Wild3PartyMember member = World.Party[mi];
                    int vitEffMax = EffectiveBattleMaxHp(member);
                    if (member.Hp < vitEffMax && member.Vit > 0 && !member.Status.HasFlag(Wild3Status.Disease))
                    {
                        (int vitSpent, int recovered) = RetailVitRecovery(member.Hp, vitEffMax, member.Vit, SkillRank(member, Wild3PersonalSkill.Lifebringer));
                        member.Vit -= vitSpent;
                        member.Hp = Math.Min(vitEffMax, member.Hp + recovered);
                        LastVitRecoveredHp += recovered;
                    }
                }
            }
            _chestTrapImmuneMembers.Clear();
            for (int mi = 0; mi < World.Party.Count; mi++)
                if (World.Party[mi].Status.HasFlag(Wild3Status.Glass) || IsPartyFullyBronzed(mi))
                    _chestTrapImmuneMembers.Add(mi);
            ClearBattleOnlyStatuses();
            // SCUS_972.03 0x00233774..0x0023378C: Bosses (formation[1]&1) and Vehicle/Horseback battles (battleFlags & 0x8018: Sandcraft 0x08 / Lombardia 0x10 / Horseback 0x8000) never spawn battle chests.
            if (!IsBossBattle && !IsLinearCorridorBattle && !IsSandcraftBattle && !IsLombardiaBattle && !IsHorsebackBattle && _droppedItems.Count > 0 && ChestTrapRate > 0 && _random.Next(100) < ChestTrapRate)
                HasPendingBattleChest = true;
            return;
        }
        // SCUS_972.03 0x00200C08..0x00200C78: Sandcraft/Lombardia Defeat triggers immediately when Slot 5 VehicleHp reaches 0.
        if (IsVehicleBattle)
        {
            if (VehicleHp <= 0) Outcome = Wild3BattleOutcome.Defeat;
            return;
        }
        // SCUS_972.03 0x00200990..0x00200A48 & 0x00205D1C..0x00205F58: Defeat when every party member is KO or fully Bronzed (stage 5).
        bool anyPartyStanding = false;
        for (int i = 0; i < World.Party.Count; i++)
        {
            if (!IsPartyMemberOnField(i)) continue;
            bool bronzedOut = World.Party[i].Status.HasFlag(Wild3Status.Bronze)
                && _partyBronzeStage.TryGetValue(i, out int bst) && bst >= 5;
            if (World.Party[i].Hp > 0 && !bronzedOut) { anyPartyStanding = true; break; }
        }
        if (!anyPartyStanding) Outcome = Wild3BattleOutcome.Defeat;
    }

    /// <summary>
    /// Resolves a post-battle retail treasure chest prompt (<c>SCUS_972.03 0x002319B0..0x00232904</c>, <c>0x004DBA90</c>):
    /// <paramref name="open"/>=<c>false</c> leaves the chest unopened (forfeiting dropped items); <c>true</c> rolls
    /// <c>#57 Disarm</c> + Luck (<see cref="Wild3World.TryDisarmChestTrap"/>) and on failure triggers trap <see cref="ChestTrapId"/>
    /// (<c>0..1</c> Booby HP halve, <c>2..3</c> Poison gas, <c>4..5</c> Amnesia gas, <c>6..7</c> Disease gas,
    /// <c>8..9</c> Misery gas, <c>10</c> Energy drain VIT, <c>11</c> Exploded destroying chest loot).
    /// </summary>
    public Wild3BattleChestOutcome ResolveBattleChest(bool open, int openerMemberIndex = -1, Wild3Executable? executable = null)
    {
        HasPendingBattleChest = false;
        if (!open)
        {
            foreach (int itemId in _droppedItems)
                World.SetItemCount(itemId, Math.Max(0, World.GetItemCount(itemId) - 1));
            _droppedItems.Clear();
            string leaveText = executable is { BattleChestPrompts.Count: >= 3 } ? executable.BattleChestPrompts[2] : "Leave";
            var left = new Wild3BattleChestOutcome(false, ChestTrapRate > 0, false, ChestTrapId, false, 0, Wild3Status.None, 0, [], $"Left the treasure chest ({leaveText}).");
            LastBattleChestOutcome = left;
            return left;
        }

        // SCUS_972.03 0x002319F4..0x00231A30: chest opener & trap targets skip off-field (Surrounded) and KO'd allies.
        int opener = openerMemberIndex;
        if (opener < 0 || opener >= World.Party.Count || !IsPartyMemberOnField(opener) || World.Party[opener].Hp <= 0)
        {
            opener = SurroundedVictimIndex >= 0 && SurroundedVictimIndex < World.Party.Count ? SurroundedVictimIndex : 0;
            int bestScore = -1;
            for (int i = 0; i < World.Party.Count; i++)
            {
                if (!IsPartyMemberOnField(i)) continue;
                Wild3PartyMember m = World.Party[i];
                if (m.Hp <= 0) continue;
                int score = Wild3World.RetailDisarmThreshold(SkillRank(m, Wild3PersonalSkill.Disarm), Math.Clamp((int)m.Luck + Math.Max(0, SkillRank(m, Wild3PersonalSkill.LuckBoost)), 0, 4));
                if (score > bestScore) { bestScore = score; opener = i; }
            }
        }

        if (ChestTrapRate <= 0)
        {
            var safe = new Wild3BattleChestOutcome(true, false, false, ChestTrapId, false, 0, Wild3Status.None, 0, [.. _droppedItems], "Opened the treasure chest!");
            LastBattleChestOutcome = safe;
            return safe;
        }

        if (World.TryDisarmChestTrap(opener, _random))
        {
            string disarmNotice = executable is { BattleChestNotices.Count: >= 2 } ? executable.BattleChestNotices[1] : "Trap disarmed!";
            var disarmed = new Wild3BattleChestOutcome(true, true, true, ChestTrapId, false, 0, Wild3Status.None, 0, [.. _droppedItems], disarmNotice);
            LastBattleChestOutcome = disarmed;
            return disarmed;
        }

        int totalDamage = 0;
        int totalVitDrain = 0;
        int totalExpDrain = 0;
        Wild3Status inflicted = Wild3Status.None;
        bool exploded = false;
        // SCUS_972.03 0x00231960..0x00231998 & 0x00270D2C: Traps 1, 3, 5, 7, 9 affect the whole party; 0, 2, 4, 6, 8, 10 affect opener only; 11 destroys spoils with 0 damage (0x231670).
        bool partyWide = ChestTrapId is 1 or 3 or 5 or 7 or 9;

        bool IsTrapProtected(int memberIdx, Wild3PartyMember m) =>
            _chestTrapImmuneMembers.Contains(memberIdx)
            || m.Status.HasFlag(Wild3Status.Glass)
            || IsPartyFullyBronzed(memberIdx);

        bool TryApplyTrapStatus(int memberIdx, Wild3Status status)
        {
            Wild3PartyMember m = World.Party[memberIdx];
            if (m.Hp <= 0 || IsTrapProtected(memberIdx, m)) return false;
            if (Wild3World.ResolveGear(m.EquippedGearId).Immunity.HasFlag(status)) return false;
            // SCUS_972.03 0x00231D04..0x002320C8: rolls rand() % 100 < statusSusceptibility (100 - 25*(specific + Inoculation + TotalWard)).
            int rate = EffectiveStatusSusceptibility(m, status);
            if (rate <= 0 || _random.Next(100) >= rate) return false;
            m.Status |= status;
            return true;
        }

        if (ChestTrapId == 11)
        {
            // SCUS_972.03 0x00232160 -> 0x00231670: Exploded chest wipes all battle spoils and deals 0 HP damage.
            exploded = true;
        }
        else
        {
            for (int i = 0; i < World.Party.Count; i++)
            {
                if (!partyWide && i != opener) continue;
                if (!IsPartyMemberOnField(i)) continue;
                Wild3PartyMember m = World.Party[i];
                if (m.Hp <= 0) continue;
                switch (ChestTrapId)
                {
                    case 0:
                    case 1:
                        if (!IsTrapProtected(i, m))
                            totalDamage += World.ApplyChestTrapDamage(i);
                        break;
                    case 2:
                    case 3:
                        if (TryApplyTrapStatus(i, Wild3Status.Poison)) inflicted |= Wild3Status.Poison;
                        break;
                    case 4:
                    case 5:
                        if (TryApplyTrapStatus(i, Wild3Status.Amnesia)) inflicted |= Wild3Status.Amnesia;
                        break;
                    case 6:
                    case 7:
                        if (TryApplyTrapStatus(i, Wild3Status.Disease)) inflicted |= Wild3Status.Disease;
                        break;
                    case 8:
                    case 9:
                        if (TryApplyTrapStatus(i, Wild3Status.Misery)) inflicted |= Wild3Status.Misery;
                        break;
                    case 10:
                    {
                        // SCUS_972.03 0x0023210C..0x0023215C: Energy drain resets opener's EXP to 0x4DBB2C[level] (floor of current level).
                        int floorExp = m.Level >= 2 && m.Level - 2 < World.ExperienceTable.Count
                            ? World.ExperienceTable[m.Level - 2]
                            : 0;
                        if (m.Experience > floorExp)
                        {
                            totalExpDrain += m.Experience - floorExp;
                            m.Experience = floorExp;
                        }
                        break;
                    }
                }
            }
        }
        if (exploded)
        {
            foreach (int itemId in _droppedItems)
                World.SetItemCount(itemId, Math.Max(0, World.GetItemCount(itemId) - 1));
            _droppedItems.Clear();
        }
        _chestTrapImmuneMembers.Clear();
        string trapNotice = executable is not null && executable.BattleChestNotices.Count >= Wild3Executable.BattleChestNoticeCount
            ? executable.FormatBattleChestTrapNotice(ChestTrapId)
            : (exploded ? "The treasure chest exploded!" : "Trap triggered!");
        var outcome = new Wild3BattleChestOutcome(true, true, false, ChestTrapId, exploded, totalDamage, inflicted, totalVitDrain, [.. _droppedItems], trapNotice, totalExpDrain);
        LastBattleChestOutcome = outcome;
        return outcome;
    }

    private static bool IsAutoOffensiveArcana(Wild3ArcanaKind kind) => kind is
        Wild3ArcanaKind.Cremate or Wild3ArcanaKind.Refrigerate or Wild3ArcanaKind.Vortex or
        Wild3ArcanaKind.Pressure or Wild3ArcanaKind.Spectre or Wild3ArcanaKind.DarkMatter or
        Wild3ArcanaKind.Grav or Wild3ArcanaKind.Devastate or Wild3ArcanaKind.Requiem or
        Wild3ArcanaKind.ArcImpulse or Wild3ArcanaKind.Exploder or Wild3ArcanaKind.Lifedrain or
        Wild3ArcanaKind.DarkLuceid;

    /// <summary>
    /// Plans one full party round according to retail Wild Arms 3 Auto Battle settings
    /// (<see cref="Wild3World.AutoBattleMode"/>: <c>All-out Attack</c> or <c>Balanced Attack</c> with per-Drifter
    /// <see cref="Wild3AutoBattleTactic"/> preferences, <c>SCUS_972.03 0x002E3594..0x002E35AC</c>).
    /// </summary>
    public List<Wild3QueuedCommand> PlanAutoBattleRound()
    {
        var planned = new List<Wild3QueuedCommand>(World.Party.Count);
        if (Outcome != Wild3BattleOutcome.Ongoing || LivingEnemyCount <= 0) return planned;

        int defaultTarget = -1;
        int lowestHp = int.MaxValue;
        for (int e = 0; e < Enemies.Count; e++)
        {
            if (Enemies[e].Hp <= 0) continue;
            if (Enemies[e].Hp < lowestHp)
            {
                lowestHp = Enemies[e].Hp;
                defaultTarget = e;
            }
        }
        if (defaultTarget < 0) return planned;

        // SCUS_972.03 0x0024CD74..0x0024D038:
        // Injured scan checks HP < (MaxHP * 30) / 100 excluding Diseased allies (0x1A141), selecting lowest absolute HP (s7);
        // KO scan tracks first KO'd ally (s2) & count (s3); ailment scan tracks first non-Fallen ailed ally (s4) & count (s5).
        int koCount = 0;
        int firstKoAlly = -1;
        int injuredCount = 0;
        int mostInjuredAlly = -1;
        int lowestInjuredHp = int.MaxValue;
        int ailedCount = 0;
        int firstAiledAlly = -1;
        for (int p = 0; p < World.Party.Count; p++)
        {
            if (!IsPartyMemberOnField(p)) continue;
            Wild3PartyMember pm = World.Party[p];
            if (pm.Hp <= 0)
            {
                koCount++;
                if (firstKoAlly < 0) firstKoAlly = p;
                continue;
            }
            if ((pm.Status & ~Wild3Status.Fallen) != Wild3Status.None)
            {
                ailedCount++;
                if (firstAiledAlly < 0) firstAiledAlly = p;
            }
            if (!pm.Status.HasFlag(Wild3Status.Disease))
            {
                int aiEffMax = EffectiveBattleMaxHp(pm);
                if (pm.Hp < (aiEffMax * 30) / 100)
                {
                    injuredCount++;
                    if (pm.Hp < lowestInjuredHp)
                    {
                        lowestInjuredHp = pm.Hp;
                        mostInjuredAlly = p;
                    }
                }
            }
        }
        bool anyKo = koCount > 0;
        bool anyInjured = injuredCount > 0;
        bool anyAilment = ailedCount > 0;

        Wild3QueuedCommand BasicShoot(int idx, Wild3PartyMember m)
        {
            if (IsSandcraftBattle || IsLombardiaBattle)
            {
                IReadOnlyList<int> veh = AvailableVehicleActions(idx);
                foreach (int vAid in veh)
                {
                    if (vAid is 97 or 98 or 99 or 100 or 110 or 114)
                    {
                        int fpNeed = GetActionRecord(vAid)?.FpMin ?? 0;
                        if (m.Fp >= fpNeed) return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.VehicleAction, defaultTarget, vAid);
                    }
                }
                return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.Guard, 0, 0);
            }
            if (IsArmJammed || (IsHorsebackBattle && m.Bullets <= 0))
                return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.Guard, 0, 0);
            // SCUS_972.03 0x0015AA38 & 0x002127D8: #26 Finest Arts requires PS #26 (0x1A) equipped.
            if (m.Bullets <= 0 && m.Fp >= 100 && SkillRank(m, Wild3PersonalSkill.FinestArts) > 0)
                return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.FinestArts, defaultTarget, 0);
            if (m.Bullets <= 0)
                return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.Reload, 0, 0);
            return new Wild3QueuedCommand(idx, Wild3BattleCommandKind.Attack, defaultTarget, 0);
        }

        bool TryPickOffensiveArcana(int mIdx, Wild3PartyMember m, out int spellIndex, out int targetEnemy)
        {
            spellIndex = -1;
            targetEnemy = defaultTarget;
            if (IsHeartbroken(m) || IsArcanaSealed) return false;
            IReadOnlyList<Wild3ArcanaSpell> spells = Wild3Catalog.ResolveMemberArcana(m, World);
            int bestScore = 0;
            for (int si = 0; si < spells.Count; si++)
            {
                Wild3ArcanaSpell sp = spells[si];
                if (sp.TargetsAlly || !IsAutoOffensiveArcana(sp.Kind) || m.Fp < ResolveArcanaCost(mIdx, sp.FpCost)) continue;
                for (int e = 0; e < Enemies.Count; e++)
                {
                    if (Enemies[e].Hp <= 0) continue;
                    Wild3Affinity aff = sp.Element != Wild3Element.None ? Enemies[e].AffinityOf(sp.Element) : Wild3Affinity.Normal;
                    if (aff is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100) continue;
                    int score = aff switch
                    {
                        Wild3Affinity.Weak => 100,
                        Wild3Affinity.Normal => 45,
                        Wild3Affinity.Resist => 12,
                        _ => 0,
                    };
                    if (sp.TargetsAllEnemies && LivingEnemyCount > 1) score += 25;
                    score += Math.Min(sp.FpCost, 32);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        spellIndex = si;
                        targetEnemy = e;
                    }
                }
            }
            return spellIndex >= 0;
        }

        bool CanGallowsExtend(int mIdx, Wild3PartyMember m, Wild3ArcanaSpell sp) =>
            mIdx == 3 && !IsHeartbroken(m) && !IsArcanaSealed && m.Fp >= ResolveExtensionArcanaCost(mIdx, sp);

        int SameSpeciesLivingEnemyCount(int targetIdx)
        {
            if (targetIdx < 0 || targetIdx >= Enemies.Count) return 0;
            Wild3Enemy target = Enemies[targetIdx];
            int count = 0;
            foreach (Wild3Enemy e in Enemies)
            {
                if (!e.Alive) continue;
                bool same = target.MonsterId > 0
                    ? e.MonsterId == target.MonsterId
                    : string.Equals(e.Name, target.Name, StringComparison.Ordinal);
                if (same) count++;
            }
            return count;
        }

        // SCUS_972.03 0x002F01B0 (10-entry support buff fallback priority in 0x0024E014..0x0024E0A8):
        // [26 Shield, 27 Protect, 39 Turbulence, 40 Quicken, 49 Lucky, 59 Status Lock, 64 Hyper, 67 Permanence, 48 Valiant, 63 Distortion].
        Wild3ArcanaKind[] retailAutoBuffPriority =
        [
            Wild3ArcanaKind.Shield,
            Wild3ArcanaKind.Protect,
            Wild3ArcanaKind.Turbulence,
            Wild3ArcanaKind.Quicken,
            Wild3ArcanaKind.Lucky,
            Wild3ArcanaKind.StatusLock,
            Wild3ArcanaKind.Hyper,
            Wild3ArcanaKind.Permanence,
            Wild3ArcanaKind.Valiant,
            Wild3ArcanaKind.Distortion,
        ];

        bool AllyHasSupportBuff(int allyIdx, Wild3ArcanaKind kind) => kind switch
        {
            Wild3ArcanaKind.Shield => _shielded.ContainsKey(allyIdx),
            Wild3ArcanaKind.Protect => _protected.ContainsKey(allyIdx),
            Wild3ArcanaKind.Turbulence => _turbulence.ContainsKey(allyIdx),
            Wild3ArcanaKind.Quicken => _hasted.ContainsKey(allyIdx),
            Wild3ArcanaKind.Lucky => _partyLuckUpTurns.ContainsKey(allyIdx),
            Wild3ArcanaKind.StatusLock => _statusLockBuff.ContainsKey(allyIdx),
            Wild3ArcanaKind.Hyper => _hyper.ContainsKey(allyIdx),
            Wild3ArcanaKind.Permanence => _permanence.Contains(allyIdx),
            Wild3ArcanaKind.Valiant => _valiantBuff.ContainsKey(allyIdx),
            Wild3ArcanaKind.Distortion => _barrierHp.GetValueOrDefault(allyIdx) > 0,
            _ => true,
        };

        Wild3QueuedCommand? TryPickRetailSupportBuff(int mIdx, Wild3PartyMember m, IReadOnlyList<Wild3ArcanaSpell> memberSpells)
        {
            if (memberSpells.Count == 0) return null;
            foreach (Wild3ArcanaKind buffKind in retailAutoBuffPriority)
            {
                int foundSpellIdx = -1;
                for (int si = 0; si < memberSpells.Count; si++)
                {
                    if (memberSpells[si].Kind == buffKind && m.Fp >= ResolveArcanaCost(mIdx, memberSpells[si].FpCost))
                    {
                        foundSpellIdx = si;
                        break;
                    }
                }
                if (foundSpellIdx < 0) continue;
                for (int p = 0; p < World.Party.Count; p++)
                {
                    if (!IsPartyMemberOnField(p) || World.Party[p].Hp <= 0 || IsPartyBlockedByGlassOrFullBronze(p)) continue;
                    if (!AllyHasSupportBuff(p, buffKind))
                        return new Wild3QueuedCommand(mIdx, Wild3BattleCommandKind.MediumArcana, p, foundSpellIdx);
                }
            }
            return null;
        }

        for (int i = 0; i < World.Party.Count; i++)
        {
            Wild3PartyMember actor = World.Party[i];
            if (!CanPartyMemberAct(i)) continue;
            if (SystemChronosActive && i != SystemChronosCasterIndex) continue;

            Wild3AutoBattleTactic tactic = World.AutoBattleMode == Wild3AutoBattleMode.AllOutAttack
                ? Wild3AutoBattleTactic.Shoot
                : World.GetAutoBattleTactic(i);

            if (IsSandcraftBattle || IsLombardiaBattle)
            {
                planned.Add(tactic == Wild3AutoBattleTactic.Guard
                    ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Guard, 0, 0)
                    : BasicShoot(i, actor));
                continue;
            }

            // SCUS_972.03 0x0024D098..0x0024D0FC + 0x0020CCA0: when only 1 living enemy remains (0x21ACF0(2, self, 0, 1))
            // and a basic Shoot's conservative estimated damage (0x0020CCA0) exceeds that enemy's remaining HP,
            // Smart Auto-Battle finishes the battle immediately with Shoot before Revive/Clearance/Heal/Arcana/Force.
            if (tactic is not (Wild3AutoBattleTactic.Guard or Wild3AutoBattleTactic.Shoot)
                && LivingEnemyCount == 1
                && !IsArmJammed
                && actor.Bullets > 0
                && RetailEstimateAutoShootDamage(i, defaultTarget) > Enemies[defaultTarget].Hp)
            {
                planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Attack, defaultTarget, 0));
                continue;
            }

            bool cliveAutoLockOnReady = (i % 4 == 2)
                && actor.Fp >= 100
                && actor.Bullets >= 1
                && !IsArmJammed
                && !IsHeartbroken(actor)
                && RetailEstimateAutoShootDamage(i, defaultTarget) > 0;

            switch (tactic)
            {
                case Wild3AutoBattleTactic.Guard:
                    planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Guard, 0, 0));
                    break;

                case Wild3AutoBattleTactic.Arcana:
                    if (actor.HasCopiedEnemyPowers && !IsHeartbroken(actor) && !IsArcanaSealed)
                    {
                        int chosenEp = -1;
                        foreach (int epId in actor.CopiedEnemyPowerIds)
                        {
                            int fpNeed = ResolveArcanaCost(i, GetActionRecord(epId)?.FpMin ?? 12);
                            if (actor.Fp >= fpNeed) { chosenEp = epId; break; }
                        }
                        planned.Add(chosenEp > 0
                            ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.EnemyPower, defaultTarget, chosenEp)
                            : BasicShoot(i, actor));
                    }
                    // SCUS_972.03 0x0024DE58..0x0024DEA8: Clive at 100 FP fires Lock-On when Shoot estimate > 0.
                    else if (cliveAutoLockOnReady)
                    {
                        planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.LockOn, defaultTarget, 25));
                    }
                    else if (TryPickOffensiveArcana(i, actor, out int arcIdx, out int arcTarget))
                    {
                        // SCUS_972.03 0x0024CAB0..0x0024CBB8 & 0x0024DF04..0x0024DF50: Gallows upgrades offensive Arcana to Extension
                        // when >= 2 living enemies share the target monster species (-24346(at)).
                        IReadOnlyList<Wild3ArcanaSpell> arcSpells = Wild3Catalog.ResolveMemberArcana(actor, World);
                        bool useExt = arcIdx >= 0 && arcIdx < arcSpells.Count
                            && !arcSpells[arcIdx].TargetsAllEnemies
                            && SameSpeciesLivingEnemyCount(arcTarget) >= 2
                            && CanGallowsExtend(i, actor, arcSpells[arcIdx]);
                        planned.Add(new Wild3QueuedCommand(i, useExt ? Wild3BattleCommandKind.Extension : Wild3BattleCommandKind.MediumArcana, arcTarget, arcIdx));
                    }
                    else
                        planned.Add(BasicShoot(i, actor));
                    break;

                case Wild3AutoBattleTactic.ForceAbility:
                    if (IsHeartbroken(actor))
                    {
                        planned.Add(BasicShoot(i, actor));
                    }
                    else if (actor.Bullets <= 0 && actor.Fp >= 100 && SkillRank(actor, Wild3PersonalSkill.FinestArts) > 0)
                    {
                        planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.FinestArts, defaultTarget, 0));
                    }
                    else if (actor.Fp >= 25)
                    {
                        int drifterSlot = i % 4;
                        if (drifterSlot == 0 && (anyKo || anyInjured) && SelectBestMysticItem() is >= 0 and var mItem)
                            planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Mystic, 0, mItem));
                        else if (drifterSlot == 2 && actor.Bullets >= 1)
                            planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.LockOn, defaultTarget, 25));
                        else if (drifterSlot == 3 && TryPickOffensiveArcana(i, actor, out int extArc, out int extTarget))
                        {
                            // SCUS_972.03 0x0024CA50..0x0024CBB8: Gallows Force Ability emits Extension when FP covers Extension + Arcana cost.
                            IReadOnlyList<Wild3ArcanaSpell> extSpells = Wild3Catalog.ResolveMemberArcana(actor, World);
                            bool useExt = extArc >= 0 && extArc < extSpells.Count && CanGallowsExtend(i, actor, extSpells[extArc]);
                            planned.Add(new Wild3QueuedCommand(i, useExt ? Wild3BattleCommandKind.Extension : Wild3BattleCommandKind.MediumArcana, extTarget, extArc));
                        }
                        else if (actor.Bullets >= 2)
                            planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Gatling, defaultTarget, 0));
                        else if (drifterSlot == 1)
                            planned.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Accelerator, 0, 25));
                        else
                            planned.Add(BasicShoot(i, actor));
                    }
                    else
                    {
                        planned.Add(BasicShoot(i, actor));
                    }
                    break;

                case Wild3AutoBattleTactic.HealSupport:
                {
                    // SCUS_972.03 0x0024D100..0x0024DA5C & 0x0024CA50..0x0024CAA0: exact retail support priority:
                    // 1) Revive KO'd allies (Revive Arcana [Gallows Extension when >= 2 KO'd] -> Revive Fruit [Virginia Mystic when >= 2]; never consumes Ambrosia).
                    // 2) Cure status ailments (Clearance Arcana [Gallows Extension when >= 2 ailed] -> exact retail per-status cure item order [Virginia Mystic when >= 2]).
                    // 3) Heal <30% HP non-Diseased allies (Heal Arcana [Gallows Extension when >= 2 injured] -> Potion Berry >= 10 & missing >= 1000 -> Heal Berry [Virginia Mystic when >= 2]; never consumes <10 Potion Berries or Mega Berries).
                    Wild3QueuedCommand? chosen = null;
                    bool canVirginiaMystic = i == 0 && actor.Fp >= 25 && !IsHeartbroken(actor);
                    IReadOnlyList<Wild3ArcanaSpell> spells = IsHeartbroken(actor) || IsArcanaSealed
                        ? []
                        : Wild3Catalog.ResolveMemberArcana(actor, World);
                    if (anyKo)
                    {
                        int koAlly = firstKoAlly >= 0 ? firstKoAlly : 0;
                        for (int si = 0; si < spells.Count && chosen is null; si++)
                            if (spells[si].Kind == Wild3ArcanaKind.Revive && actor.Fp >= ResolveArcanaCost(i, spells[si].FpCost))
                                chosen = koCount >= 2 && CanGallowsExtend(i, actor, spells[si])
                                    ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Extension, koAlly, si)
                                    : new Wild3QueuedCommand(i, Wild3BattleCommandKind.MediumArcana, koAlly, si);
                        // SCUS_972.03 0x0024D150..0x0024D194: Auto-Battle Revive only falls back to #3 Revive Fruit (never consumes #15 Ambrosia).
                        if (chosen is null && World.GetItemCount(Wild3ItemIds.ReviveFruit) > 0)
                            chosen = canVirginiaMystic && koCount >= 2
                                ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Mystic, 0, Wild3ItemIds.ReviveFruit)
                                : new Wild3QueuedCommand(i, Wild3BattleCommandKind.Item, koAlly, Wild3ItemIds.ReviveFruit);
                    }
                    if (chosen is null && anyAilment)
                    {
                        int ailedAlly = firstAiledAlly >= 0 ? firstAiledAlly : i;
                        for (int si = 0; si < spells.Count && chosen is null; si++)
                            if (spells[si].Kind == Wild3ArcanaKind.Clearance && actor.Fp >= ResolveArcanaCost(i, spells[si].FpCost))
                                chosen = ailedCount >= 2 && CanGallowsExtend(i, actor, spells[si])
                                    ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Extension, ailedAlly, si)
                                    : new Wild3QueuedCommand(i, Wild3BattleCommandKind.MediumArcana, ailedAlly, si);
                        if (chosen is null)
                        {
                            // SCUS_972.03 0x0024D208..0x0024D954: exact status-cure item priority order on firstAiledAlly.
                            ReadOnlySpan<(Wild3Status Status, int ItemId)> retailCureItems =
                            [
                                (Wild3Status.Poison, Wild3ItemIds.Antidote),
                                (Wild3Status.Confusion, Wild3ItemIds.Pinwheel),
                                (Wild3Status.Paralysis, Wild3ItemIds.PixieDust),
                                (Wild3Status.Misery, Wild3ItemIds.PeppyAcorn),
                                (Wild3Status.Bronze, Wild3ItemIds.Magicleanser),
                                (Wild3Status.Disease, Wild3ItemIds.Medicine),
                                (Wild3Status.Sleep, Wild3ItemIds.BreathMint),
                                (Wild3Status.Amnesia, Wild3ItemIds.ToyHammer),
                                (Wild3Status.Glass, Wild3ItemIds.SeedPowder),
                            ];
                            Wild3Status targetStatus = World.Party[ailedAlly].Status;
                            foreach ((Wild3Status st, int cureItemId) in retailCureItems)
                            {
                                if (!targetStatus.HasFlag(st) || World.GetItemCount(cureItemId) <= 0 || !World.IsBattleItemUsable(cureItemId)) continue;
                                int sameCount = 0;
                                for (int p = 0; p < World.Party.Count; p++)
                                    if (IsPartyMemberOnField(p) && World.Party[p].Hp > 0 && World.Party[p].Status.HasFlag(st)) sameCount++;
                                chosen = canVirginiaMystic && sameCount >= 2
                                    ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Mystic, 0, cureItemId)
                                    : new Wild3QueuedCommand(i, Wild3BattleCommandKind.Item, ailedAlly, cureItemId);
                                break;
                            }
                        }
                    }
                    if (chosen is null && anyInjured)
                    {
                        int healAlly = mostInjuredAlly >= 0 ? mostInjuredAlly : i;
                        int missingHp = Math.Max(0, EffectiveBattleMaxHp(World.Party[healAlly]) - World.Party[healAlly].Hp);
                        for (int si = 0; si < spells.Count && chosen is null; si++)
                            if (spells[si].Kind == Wild3ArcanaKind.Heal && actor.Fp >= ResolveArcanaCost(i, spells[si].FpCost))
                                chosen = injuredCount >= 2 && CanGallowsExtend(i, actor, spells[si])
                                    ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Extension, healAlly, si)
                                    : new Wild3QueuedCommand(i, Wild3BattleCommandKind.MediumArcana, healAlly, si);
                        // SCUS_972.03 0x0024D9A4..0x0024DA5C: Auto-Battle HP heal strictly checks #1 Potion Berry (only when count >= 10 && missing >= 1000)
                        // then #0 Heal Berry (Mystic when >= 2 injured); it never spends scarce <10 Potion Berries or #2 Mega Berries.
                        if (chosen is null && World.GetItemCount(Wild3ItemIds.PotionBerry) >= 10 && missingHp >= 1000 && World.IsBattleItemUsable(Wild3ItemIds.PotionBerry))
                            chosen = canVirginiaMystic && injuredCount >= 2
                                ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Mystic, 0, Wild3ItemIds.PotionBerry)
                                : new Wild3QueuedCommand(i, Wild3BattleCommandKind.Item, healAlly, Wild3ItemIds.PotionBerry);
                        else if (chosen is null && World.GetItemCount(Wild3ItemIds.HealBerry) > 0 && World.IsBattleItemUsable(Wild3ItemIds.HealBerry))
                            chosen = canVirginiaMystic && injuredCount >= 2
                                ? new Wild3QueuedCommand(i, Wild3BattleCommandKind.Mystic, 0, Wild3ItemIds.HealBerry)
                                : new Wild3QueuedCommand(i, Wild3BattleCommandKind.Item, healAlly, Wild3ItemIds.HealBerry);
                    }
                    // SCUS_972.03 0x0024DE58..0x0024DEA8: Clive at 100 FP fires Lock-On when no emergency support is needed.
                    if (chosen is null && cliveAutoLockOnReady)
                        chosen = new Wild3QueuedCommand(i, Wild3BattleCommandKind.LockOn, defaultTarget, 25);
                    // SCUS_972.03 0x0024E014..0x0024E0A8 (0x002F01B0): fallback to 10-Arcana support buff priority list before basic Shoot.
                    chosen ??= TryPickRetailSupportBuff(i, actor, spells);
                    planned.Add(chosen ?? BasicShoot(i, actor));
                    break;
                }

                default:
                    planned.Add(BasicShoot(i, actor));
                    break;
            }
        }
        return planned;
    }

    /// <summary>
    /// Retail Smart Auto-Battle physical Shoot damage estimator (<c>SCUS_972.03 0x0020CCA0..0x0020D38C</c>, <c>actionId = 1</c>):
    /// computes conservative 90%-floored Shoot damage including <c>#46 ATT Plus</c>, target <c>DEF</c>/<c>FP</c>/<c>Shield</c>,
    /// attached elemental affinity (<c>Weak 3x</c>; <c>Resist/Null/Absorb/Active -> -1</c>), caster <c>FP</c> bonus, and <c>Hyper</c>.
    /// Returns <c>-1</c> when the target is physically immune, Glass/Full-Bronzed, or resists/nullifies/absorbs the attached element.
    /// </summary>
    public int RetailEstimateAutoShootDamage(int memberIndex, int enemyIndex)
    {
        if (memberIndex < 0 || memberIndex >= World.Party.Count || enemyIndex < 0 || enemyIndex >= Enemies.Count)
            return -1;
        Wild3PartyMember actor = World.Party[memberIndex];
        Wild3Enemy target = Enemies[enemyIndex];
        if (!target.Alive || target.IsFullyBronzed || target.Status.HasFlag(Wild3Status.Glass) || IsEnemyPhysicallyImmune(target))
            return -1;

        int power = AttackPower + SkillRank(actor, Wild3PersonalSkill.Attacker);
        int att = EffectivePartyAttackWithMedium(memberIndex, actor);
        if (actor.Bullets <= 0)
        {
            int maxHp = Math.Max(1, EffectiveBattleMaxHp(actor));
            att = att * Math.Max(0, actor.Hp) / maxHp;
        }
        int s2 = att * power - target.EffectiveDefense;
        if (target.DefenseBoosted) s2 = s2 * 75 / 100;
        s2 = (int)(s2 * 0.9f);
        if (_attachedElement.TryGetValue(memberIndex, out Wild3Element attElem) && attElem != Wild3Element.None)
        {
            Wild3Affinity aff = target.AffinityOf(attElem);
            if (aff == Wild3Affinity.Weak) s2 *= 3;
            else if (aff != Wild3Affinity.Normal) return -1;
        }
        int bonus = s2 * Math.Max(0, actor.Fp) / 100;
        if (_hyper.ContainsKey(memberIndex)) bonus += s2;
        return Math.Max(0, s2 + bonus);
    }
}
