// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>Retail Wild Arms 3 item IDs from <c>0x002DF038</c> in <c>SCUS_972.03</c>.</summary>
public static class Wild3ItemIds
{
    public const int HealBerry = 0;
    public const int PotionBerry = 1;
    public const int MegaBerry = 2;
    public const int ReviveFruit = 3;
    public const int Antidote = 4;
    public const int Medicine = 5;
    public const int PixieDust = 6;
    public const int Pinwheel = 7;
    public const int ToyHammer = 8;
    public const int PeppyAcorn = 9;
    public const int BreathMint = 10;
    public const int SeedPowder = 11;
    public const int Magicleanser = 12;
    public const int Nectar = 13;
    public const int HolyRoot = 14;
    public const int Ambrosia = 15;
    public const int TinyFlower = 16;
    public const int MiniCarrot = 17;
    public const int FullCarrot = 18;
    public const int LuckyCard = 19;
    public const int GellaCard = 20;
    public const int GrabBag = 21;
    public const int BigGrabBag = 22;
    public const int LvlApple = 23;
    public const int GimelCoin = 24;
    public const int RelicCoin = 25;
    public const int Duplicator = 26;
    public const int ExodusOrb = 27;
    public const int TeleportOrb = 28;
    public const int Tracker = 29;
    public const int MapScope = 30;
    public const int WorldScreen = 31;
    public const int CallWhistle = 32;
    public const int ItemScope = 33;
    public const int GrowthEgg = 34;
    public const int NameTag = 35;
    public const int SonarKit = 36;
    public const int ArkScepter = 128;
    public const int BlackPass = 129;
    public const int RightHalf = 132;
    public const int TapedPhoto = 133;
    public const int LionIdol = 135;
    public const int WolfIdol = 137;
    public const int Paperback = 138;
    public const int MapShred = 147;
    public const int CardKey = 148;
    public const int DreamKey = 151;
    public const int LeftHalf = 175;
    public const int IdCard = 177;
    public const int WhateleyKey = 180;
    public const int LastLetter = 150;
    public const int OldTerminal = 152;
    public const int GoldLicense = 154;
    public const int Adventure1 = 155;
    public const int Adventure11 = 165;
    public const int Moonstone = 37;
    public const int HazelSprig = 38;
    public const int BlueBracer = 39;
    public const int ClearChime = 40;
    public const int MemoPen = 41;
    public const int HeartLeaf = 42;
    public const int AlarmClock = 43;
    public const int SoulFeather = 44;
    public const int HolyAnkh = 45;
    public const int EarthRing = 48;
    public const int WaterRing = 49;
    public const int IceRing = 50;
    public const int FireRing = 51;
    public const int WindRing = 52;
    public const int ThunderRing = 53;
    public const int LightRing = 54;
    public const int DarkRing = 55;
    public const int WeatherVane = 85;
    public const int SheriffStar = 91;
    public const int MigrantSeal = 95;
    /// <summary>The item after the Migrant Seal, each held widening the encounter gauge by 10 (0x18CE70).</summary>
    public const int EncounterGaugeWidener = 96;
    public const int WarpStar = 106;
    public const int AndroSeal = 130;
    public const int KizimFire = 131;
    public const int DragonIdol = 134;
    public const int DragonFossil = 139;
    public const int Teardrop = 140;
    public const int Bone = 153;
    public const int ExFileKey = 97;
    public const int GoddessIdol = 136;
    /// <summary>Retail item #146 (<c>SCUS_972.03 0x0018DED4</c>, <c>0x002DF038</c>): forces Drifter Max HP to 1 while held.</summary>
    public const int CorpseRing = 146;
}

/// <summary>The four tunable ARM parameters at a Wild Arms 3 ARM Meister (SHT, HIT, BLT, WGT).</summary>
public enum Wild3ArmStat
{
    Shot = 0,
    Hit = 1,
    Bullets = 2,
    Weight = 3,
    Critical = 4,
}

/// <summary>Filgaia traversal transport modes in Wild Arms 3.</summary>
public enum Wild3Transport
{
    Foot = 0,
    Horse = 1,
    Sandcraft = 2,
    Lombardia = 3,
}

/// <summary>Retail EX File extras unlocked by spending EX File Keys.</summary>
[Flags]
public enum Wild3ExUnlock
{
    None = 0,
    SoundTest = 1 << 0,
    MonsterEncyclopedia = 1 << 1,
    ArtGallery = 1 << 2,
    EventTheater = 1 << 3,
    MiniGames = 1 << 4,
    ExtraBosses = 1 << 5,
    NewGamePlus = 1 << 6,
    Costumes = 1 << 7,
}

/// <summary>Retail Guardian Medium stat bonuses stacked across a character's 3 equipped Medium slots.</summary>
public readonly record struct Wild3MediumBonus(int Atp, int Dfp, int Mag, int Mgr, int Rfx, int Aim, int Eva);

/// <summary>Retail 3-tier Wild Arms 3 encounter alert state (Green=Free cancel, White=1 ECN, Red=Forced).</summary>
public enum Wild3EncounterTier
{
    GreenFree = 0,
    WhiteCancellable = 1,
    RedForced = 2,
}

/// <summary>Sandcraft weapon loadout for Sea of Sand battles.</summary>
public enum Wild3SandcraftWeapon
{
    Cannon = 0,
    Torpedo = 1,
    Beam = 2,
}

public readonly record struct Wild3Gear(int ItemId, string Name, int BonusDefense, int BonusRfx, Wild3Status Immunity);

/// <summary>One retail Gear item (<c>37..91</c>, <c>SCUS_972.03 0x002E7A88</c>) attached to a Guardian Medium, granting Personal Skill <see cref="PersonalSkillId"/> (<c>0..59</c>).</summary>
public readonly record struct Wild3MediumGearEntry(int GearItemId, int PersonalSkillId);

/// <summary>One retail Personal Skill allocation option (<c>SCUS_972.03 0x004DDBF0</c>) for Camp Manual PS allocation.</summary>
public readonly record struct Wild3PersonalSkillOption(
    Wild3PersonalSkill Skill,
    int RecordIndex,
    int Rank,
    int MaxRank,
    int PsCost,
    byte Category);

/// <summary>Retail Secret Garden crop state (<c>SCUS_972.03 0x00668D44</c>, 8 varieties x 12 bytes).</summary>
public readonly record struct Wild3GardenCropState(
    int CropIndex,
    short ItemId,
    bool Unlocked,
    short HarvestStock,
    short HarvestChancePct,
    short BattlesToMature);

/// <summary>Retail Secret Garden plot state (<c>SCUS_972.03 0x00668D24</c>, 8 beds x 4 bytes).</summary>
public readonly record struct Wild3GardenPlotState(int PlotIndex, short CropIndex, short Progress);

/// <summary>One Gunner's Heaven Arena division decoded from <c>SCUS_972.03 0x0029DC80..0x0029DDB8</c>.</summary>
public readonly record struct Wild3GunnerLeague(
    int Index,
    string Name,
    int BaseFee,
    int Fee,
    int UnlockFlag,
    bool Unlocked,
    bool CanAfford);

/// <summary>Non-mutating preview metadata read from a binary campaign save slot.</summary>
public readonly record struct Wild3SaveSummary(
    string LeaderName,
    int LeaderLevel,
    int Gella,
    int StageModule,
    int MapSlice,
    double PlayTimeSeconds,
    int Chapter = 0,
    bool GameCleared = false,
    float CompletionPercent = 0f,
    int ExFileKeys = 0,
    int DefeatedMonsters = 0);

/// <summary>Wild Arms 3 Personal Skills learned by spending PS Points earned on level-up.</summary>
public enum Wild3PersonalSkill
{
    HpUp = 0,
    FpAdvance = 1,
    Counter = 2,
    Attacker = 3,
    Defender = 4,
    Sorcery = 5,
    Resister = 6,
    Initiative = 7,
    StatusLock = 8,
    GreenThumb = 9,
    GellaBoost = 10,
    ExpBoost = 11,
    ClearMind = 12,
    EagleEye = 13,
    Lifebringer = 14,
    AttBlocker = 15,
    Resurrection = 16,
    FpSave = 17,
    Regeneration = 18,
    Restoration = 19,
    ArcanaBlocker = 20,
    Necronomicon = 21,
    SosGuard = 22,
    SosCritical = 23,
    SosRfxBoost = 24,
    SosFpBoost = 25,
    SosPowerBoost = 26,
    ForceCharge = 27,
    LifeCharge = 28,
    LuckBoost = 29,
    Inoculation = 30,
    Focus = 31,
    TotalWard = 32,
    ElementalWard = 33,
    CriticalHit = 34,
    FinestArts = 35,
    AutoReload = 36,
    DefNull = 37,
    PowerCancel = 38,
    SosSupport = 39,
    SosInvisible = 40,
    Weakness = 41,
    EcnGaugeCharge = 42,
    MtcRecovery = 43,
    Disarm = 44,
    GunHero = 45,
    DiseaseWard = 46,
    PoisonWard = 47,
    FallenWard = 48,
    BronzeWard = 49,
    MiseryWard = 50,
    AmnesiaWard = 51,
    ConfusionWard = 52,
    ParalysisWard = 53,
    GlassWard = 54,
    SleepWard = 55,
    FireWard = 56,
    IceWard = 57,
    WindWard = 58,
    EarthWard = 59,
    ThunderWard = 60,
    WaterWard = 61,
    LightWard = 62,
    DarkWard = 63,
}

/// <summary>Wild Arms 3 elemental affinities for Arcana spells, Guardian Mediums, and monster weaknesses.</summary>
public enum Wild3Element
{
    None = 0,
    Fire = 1,
    Water = 2,
    Wind = 3,
    Earth = 4,
    Light = 5,
    Dark = 6,
    Ice = 7,
    Thunder = 8,
}

/// <summary>End-to-end Wild Arms 3 retail story progression beats from Runaway Express through Final Boss Beatrice.</summary>
public enum Wild3StoryBeat
{
    RunawayExpressIntro = 0,
    VirginiaPrologue = 1,
    JetPrologue = 2,
    ClivePrologue = 3,
    GallowsPrologue = 4,
    TrainHeistJanus = 5,
    Chapter1Filgaia = 6,
    Chapter2Prophets = 7,
    Chapter3Yggdrasil = 8,
    Chapter4Nightmare = 9,
    FinalBossBeatrice = 10,
    GameCleared = 11,
}

/// <summary>Wild Arms 3 character Luck / Condition rating affecting Criticals, Drops, and Evasion.</summary>
public enum Wild3Luck
{
    Worst = 0,
    Bad = 1,
    Normal = 2,
    Good = 3,
    Best = 4,
}

/// <summary>Wild Arms 3 status ailments on a party member.</summary>
[Flags]
public enum Wild3Status
{
    None = 0,
    Poison = 1 << 0,
    Paralysis = 1 << 1,
    Confusion = 1 << 2,
    Sleep = 1 << 3,
    Disease = 1 << 4,
    Amnesia = 1 << 5,
    Misery = 1 << 6,
    Glass = 1 << 7,
    Fallen = 1 << 8,
    Bronze = 1 << 9,
}

/// <summary>Wild Arms 3's signature field exploration tools carried by the four drifters (plus Radar).</summary>
public enum Wild3Tool
{
    Tindercrest = 0,  // Virginia #1
    Boomerang = 1,    // Jet #1
    Bombs = 2,        // Clive #1
    Freezer = 3,      // Gallows #1
    Radar = 4,        // Filgaia Search / Radar
    GaleCrest = 5,    // Virginia #2
    ChangeCrest = 6,  // Virginia #3
    Accelerator = 7,  // Jet #2
    Detector = 8,     // Jet #3
    MightyGloves = 9, // Clive #2
    Lighter = 10,     // Clive #3
    SteadyDoll = 11,  // Gallows #2
    KramerDolls = 12, // Gallows #3
}

/// <summary>One party member's combat and progression state in the campaign roster.</summary>
public sealed class Wild3PartyMember(string name, int level, int maxHp, int maxMp, int attack, int defense, int maxBullets = 6)
{
    public string Name { get; set; } = name;

    /// <summary>Which Drifter the member is (0 Virginia, 1 Jet, 2 Clive, 3 Gallows), or -1 when not one of them.</summary>
    public int Drifter { get; init; } = -1;

    public int Level { get; set; } = level;
    public int Hp { get; set; } = maxHp;
    public int MaxHp { get; set; } = maxHp;
    public int Mp { get; set; } = maxMp;
    public int MaxMp { get; set; } = maxMp;
    public int Attack { get; set; } = attack;
    public int Defense { get; set; } = defense;
    public int Experience { get; set; }
    public int MaxBullets { get; set; } = Math.Max(1, maxBullets);
    public int Bullets { get; set; } = Math.Max(1, maxBullets);
    public int Fp { get; set; } = Math.Clamp(level, 1, 100);
    public int ForceLevel => Fp / 25;
    public int ArmUpgradeLevel { get; set; }
    public int Aim { get; set; } = 85;
    public int Eva { get; set; } = 15;
    public int Rfx { get; set; } = 30;
    public int EquippedMediumId { get; set; } = -1;
    public int MediumSlot1 { get; set; } = -1;
    public int MediumSlot2 { get; set; } = -1;
    public bool BackRow { get; set; }
    public int GetMediumSlot(int slot) => slot switch { 0 => EquippedMediumId, 1 => MediumSlot1, 2 => MediumSlot2, _ => -1 };
    public void SetMediumSlot(int slot, int mediumId)
    {
        switch (slot) { case 0: EquippedMediumId = mediumId; break; case 1: MediumSlot1 = mediumId; break; case 2: MediumSlot2 = mediumId; break; }
    }
    public Wild3Status Status { get; set; } = Wild3Status.None;
    public int PsPoints { get; set; }
    public int HpUpRank { get; set; }
    public int FpAdvanceRank { get; set; }
    public int CounterRank { get; set; }
    public int EquippedGearId { get; set; } = -1;
    /// <summary>Retail maximum MTC capacity (<c>SCUS_972.03 0x00226474 / 0x0018E268 / 0x0018E37C</c>: <c>100</c>).</summary>
    public const int MaxMtcCap = 100;
    public int Vit { get; set; } = 100;
    /// <summary>Current Material Charge (<c>SCUS_972.03 0x00664A18</c>, <c>+0x188</c>): starts at 1, spent on Guardian Summon (<c>0x00159DF4</c>), restored by Inn (<c>0x001B5350</c>) &amp; <c>#47 MTC Recovery</c> (<c>0x0018EF20</c>).</summary>
    public int Mtc { get; set; } = 1;
    /// <summary>Maximum Material Charge (<c>SCUS_972.03 0x00664A1A</c>, <c>+0x18A</c>): starts at 1, raised up to 100 by <c>#34 Growth Egg</c> (<c>0x00226468</c>) &amp; summon-kill MTC EXP (<c>0x0018E2E0</c>).</summary>
    public int MaxMtc { get; set; } = 1;
    /// <summary>Cumulative MTC EXP (<c>SCUS_972.03 0x006649E0</c>, <c>+0x150</c>) earned from Guardian Summon kills (<c>0x002005AC -> 0x0018E220</c>).</summary>
    public int MtcExp { get; set; }
    /// <summary>Retail MTC EXP growth rank (<c>SCUS_972.03 0x0067B3D8</c>, incremented by <c>0x0018E2E0</c> on each MTC level-up).</summary>
    public int MtcGrowthLevel { get; set; }
    public Wild3Luck Luck { get; set; } = Wild3Luck.Normal;
    public string ArmName { get; set; } = name switch { "Virginia" => "Rapier Ez", "Jet" => "Airget-lamh B/V2", "Clive" => "Gungnir HAG35", "Gallows" => "Coyote M17F Mod", _ => "ARM" };
    public int ShotLevel { get; set; }
    public int HitLevel { get; set; }
    public int BulletLevel { get; set; }
    public int WeightLevel { get; set; }
    public int CritLevel { get; set; }
    public int AttackerRank { get; set; }
    public int DefenderRank { get; set; }
    public int SorceryRank { get; set; }
    public int ResisterRank { get; set; }
    public int InitiativeRank { get; set; }
    public int StatusLockRank { get; set; }
    public int GreenThumbRank { get; set; }
    public int GellaBoostRank { get; set; }
    public int ExpBoostRank { get; set; }
    public int ClearMindRank { get; set; }
    public int EagleEyeRank { get; set; }
    public int LifebringerRank { get; set; }
    public int AttBlockerRank { get; set; }
    public int ResurrectionRank { get; set; }
    public int FpSaveRank { get; set; }
    public int RegenerationRank { get; set; }
    public int RestorationRank { get; set; }
    public int ArcanaBlockerRank { get; set; }
    public int NecronomiconRank { get; set; }
    public int SosGuardRank { get; set; }
    public int SosCriticalRank { get; set; }
    public int SosRfxBoostRank { get; set; }
    public int SosFpBoostRank { get; set; }
    public int SosPowerBoostRank { get; set; }
    public int ForceChargeRank { get; set; }
    public int LifeChargeRank { get; set; }
    public int LuckBoostRank { get; set; }
    public int InoculationRank { get; set; }
    public int FocusRank { get; set; }
    public int TotalWardRank { get; set; }
    public int ElementalWardRank { get; set; }
    public int CriticalHitRank { get; set; }
    public int FinestArtsRank { get; set; }
    public int AutoReloadRank { get; set; }
    public int DefNullRank { get; set; }
    public int PowerCancelRank { get; set; }
    public int SosSupportRank { get; set; }
    public int SosInvisibleRank { get; set; }
    public int WeaknessRank { get; set; }
    public int EcnGaugeChargeRank { get; set; }
    public int MtcRecoveryRank { get; set; }
    public int DisarmRank { get; set; }
    public int GunHeroRank { get; set; }
    // Retail SCUS_972.03 individual status wards (#0..#9, 0x00206350..0x002065B0) & elemental wards (#13..#20, 0x00202A40..0x00202F60)
    public int DiseaseWardRank { get; set; }
    public int PoisonWardRank { get; set; }
    public int FallenWardRank { get; set; }
    public int BronzeWardRank { get; set; }
    public int MiseryWardRank { get; set; }
    public int AmnesiaWardRank { get; set; }
    public int ConfusionWardRank { get; set; }
    public int ParalysisWardRank { get; set; }
    public int GlassWardRank { get; set; }
    public int SleepWardRank { get; set; }
    public int FireWardRank { get; set; }
    public int IceWardRank { get; set; }
    public int WindWardRank { get; set; }
    public int EarthWardRank { get; set; }
    public int ThunderWardRank { get; set; }
    public int WaterWardRank { get; set; }
    public int LightWardRank { get; set; }
    public int DarkWardRank { get; set; }
    /// <summary>Retail <c>#47 MTC Recovery</c> field step accumulator (<c>SCUS_972.03</c> <c>0x18EF20..0x18F144</c>).</summary>
    public int MtcStepAccumulator { get; set; }
    /// <summary>Retail KO Max HP penalty counter (<c>SCUS_972.03</c> offset <c>430</c>, <c>0x18E3C0</c>/<c>0x18DE50</c>): each KO reduces effective Max HP by 20% until cured by Nectar (<c>0x20EF60</c>) or Inn (<c>0x1B5320</c>).</summary>
    public int KoCount { get; set; }

    /// <summary>
    /// True when this Drifter is alive and in retail SOS (<c>SCUS_972.03</c> <c>0x002187D4</c>, <c>0x0021909C</c>):
    /// strictly below 20% MaxHP (<c>Hp &lt; (MaxHp * 20) / 100</c>).
    /// </summary>
    public bool IsInSos => Hp > 0 && MaxHp > 0 && Hp < (MaxHp * 20) / 100;

    /// <summary>Formats all learned Personal Skill ranks as a concise summary (or "None" if unspent).</summary>
    public string FormatLearnedPersonalSkills()
    {
        var tags = new List<string>();
        if (HpUpRank > 0) tags.Add($"HP+{HpUpRank}");
        if (FpAdvanceRank > 0) tags.Add($"FP+{FpAdvanceRank}");
        if (CounterRank > 0) tags.Add($"CTR+{CounterRank}");
        if (AttackerRank > 0) tags.Add($"ATK+{AttackerRank}");
        if (DefenderRank > 0) tags.Add($"DEF+{DefenderRank}");
        if (SorceryRank > 0) tags.Add($"MAG+{SorceryRank}");
        if (ResisterRank > 0) tags.Add($"RES+{ResisterRank}");
        if (InitiativeRank > 0) tags.Add($"RFX+{InitiativeRank}");
        if (StatusLockRank > 0) tags.Add($"WARD+{StatusLockRank}");
        if (GreenThumbRank > 0) tags.Add($"GRN+{GreenThumbRank}");
        if (GellaBoostRank > 0) tags.Add($"G+{GellaBoostRank}");
        if (ExpBoostRank > 0) tags.Add($"EXP+{ExpBoostRank}");
        if (ClearMindRank > 0) tags.Add($"VIT+{ClearMindRank}");
        if (EagleEyeRank > 0) tags.Add($"EYE+{EagleEyeRank}");
        if (LifebringerRank > 0) tags.Add($"LIFE+{LifebringerRank}");
        if (AttBlockerRank > 0) tags.Add($"BLK+{AttBlockerRank}");
        if (ResurrectionRank > 0) tags.Add($"RESUR+{ResurrectionRank}");
        if (FpSaveRank > 0) tags.Add($"FPS+{FpSaveRank}");
        if (RegenerationRank > 0) tags.Add($"REGEN+{RegenerationRank}");
        if (RestorationRank > 0) tags.Add($"REST+{RestorationRank}");
        if (ArcanaBlockerRank > 0) tags.Add($"ABLK+{ArcanaBlockerRank}");
        if (NecronomiconRank > 0) tags.Add($"NEC+{NecronomiconRank}");
        if (SosGuardRank > 0) tags.Add($"SG+{SosGuardRank}");
        if (SosCriticalRank > 0) tags.Add($"SCRT+{SosCriticalRank}");
        if (SosRfxBoostRank > 0) tags.Add($"SRFX+{SosRfxBoostRank}");
        if (SosFpBoostRank > 0) tags.Add($"SFP+{SosFpBoostRank}");
        if (SosPowerBoostRank > 0) tags.Add($"SPWR+{SosPowerBoostRank}");
        if (ForceChargeRank > 0) tags.Add($"FCHG+{ForceChargeRank}");
        if (LifeChargeRank > 0) tags.Add($"LCHG+{LifeChargeRank}");
        if (LuckBoostRank > 0) tags.Add($"LCK+{LuckBoostRank}");
        if (InoculationRank > 0) tags.Add($"INOC+{InoculationRank}");
        if (FocusRank > 0) tags.Add($"FOC+{FocusRank}");
        if (TotalWardRank > 0) tags.Add($"TWRD+{TotalWardRank}");
        if (ElementalWardRank > 0) tags.Add($"EWRD+{ElementalWardRank}");
        if (CriticalHitRank > 0) tags.Add($"CRIT+{CriticalHitRank}");
        if (FinestArtsRank > 0) tags.Add($"FA+{FinestArtsRank}");
        if (AutoReloadRank > 0) tags.Add($"ARLD+{AutoReloadRank}");
        if (DefNullRank > 0) tags.Add($"DNULL+{DefNullRank}");
        if (PowerCancelRank > 0) tags.Add($"PCNC+{PowerCancelRank}");
        if (SosSupportRank > 0) tags.Add($"SSUP+{SosSupportRank}");
        if (SosInvisibleRank > 0) tags.Add($"SINV+{SosInvisibleRank}");
        if (WeaknessRank > 0) tags.Add($"WEAK+{WeaknessRank}");
        if (EcnGaugeChargeRank > 0) tags.Add($"ECN+{EcnGaugeChargeRank}");
        if (MtcRecoveryRank > 0) tags.Add($"MTC+{MtcRecoveryRank}");
        if (DisarmRank > 0) tags.Add($"DSRM+{DisarmRank}");
        if (GunHeroRank > 0) tags.Add($"HERO+{GunHeroRank}");
        return tags.Count > 0 ? string.Join(" ", tags) : "None";
    }
    /// <summary>Maximum number of monster skills held by retail Copy Ability / Enemy Power.</summary>
    public const int MaxCopiedEnemyPowers = 4;
    private readonly List<int> _copiedEnemyPowerIds = [];

    /// <summary>Retail monster action IDs copied via <c>Copy Ability</c> (#58), replacing the Fight Cross Arcana slot until cleared via <c>Delete Enemy Power</c>.</summary>
    public IReadOnlyList<int> CopiedEnemyPowerIds => _copiedEnemyPowerIds;

    /// <summary>Whether this Drifter currently holds copied monster skills in place of Medium Arcana.</summary>
    public bool HasCopiedEnemyPowers => _copiedEnemyPowerIds.Count > 0;

    /// <summary>Stores up to <see cref="MaxCopiedEnemyPowers"/> unique copied monster action IDs on this Drifter.</summary>
    public void SetCopiedEnemyPowers(IReadOnlyList<int> actionIds)
    {
        _copiedEnemyPowerIds.Clear();
        foreach (int id in actionIds)
        {
            if (id <= 0 || _copiedEnemyPowerIds.Contains(id)) continue;
            _copiedEnemyPowerIds.Add(id);
            if (_copiedEnemyPowerIds.Count >= MaxCopiedEnemyPowers) break;
        }
    }

    /// <summary>Clears copied Enemy Powers, restoring normal Medium Arcana access (retail <c>Delete Enemy Power</c>, <c>0x002E3608</c>).</summary>
    public void ClearCopiedEnemyPowers() => _copiedEnemyPowerIds.Clear();

    public bool NeedsReload => Bullets <= 0;
    /// <summary>Retail Wild Arms 3 maximum character level (Lv100 starts every battle with 100 FP).</summary>
    public const int MaxLevel = 100;

    /// <summary>
    /// The EXP still needed to reach the next level, against the disc's table of the total each level takes
    /// (<see cref="Wild3World.ExperienceTable"/>); 0 at <see cref="MaxLevel"/> or when no table is held.
    /// </summary>
    public int ExpToNextLevel(IReadOnlyList<int> table) =>
        Level >= MaxLevel || Level < 1 || Level - 1 >= table.Count ? 0 : Math.Max(0, table[Level - 1] - Experience);

    /// <summary>
    /// Applies one retail level-up (<c>SCUS_972.03 0x0018E000..0x0018E200</c>) up to <see cref="MaxLevel"/>:
    /// adds <c>newMaxHp - oldMaxHp</c> to current HP (suppressed when holding <c>#146 Corpse Ring</c> <c>0x92</c> at <c>0x0018E1B4</c>),
    /// and grants +1 PS Point.
    /// </summary>
    public bool ApplyLevelUp(IReadOnlyList<Wild3DrifterStats>? statsByLevel = null, bool hasCorpseRing = false, Random? rng = null, Func<Wild3PartyMember, int>? effectiveMaxHpResolver = null)
    {
        if (Level >= MaxLevel) return false;
        // SCUS_972.03 0x0018E090 & 0x0018E1A4..0x0018E1DC: HP gain on level-up is (newEffectiveMaxHp - oldEffectiveMaxHp)
        // honoring Medium HP% bonuses & KoCount, without clamping down to unbonused base MaxHp.
        int oldEffMax = effectiveMaxHpResolver is not null ? effectiveMaxHpResolver(this) : MaxHp;
        Level++;
        // a Drifter takes the disc's statistics for the new level (0x18E080); others keep the old steps
        if (statsByLevel is not null && Level - 1 < statsByLevel.Count)
            TakeStats(statsByLevel[Level - 1]);
        else
        {
            MaxHp = Math.Min(9999, MaxHp + 25);
            Attack += 4;
            Defense += 3;
            Rfx += 2;
        }
        int newEffMax = effectiveMaxHpResolver is not null ? effectiveMaxHpResolver(this) : MaxHp;
        int deltaHp = Math.Max(0, newEffMax - oldEffMax);
        if (!hasCorpseRing && Hp > 0)
            Hp = Math.Min(newEffMax, Hp + deltaHp);
        Mp = MaxMp;
        PsPoints++;
        // SCUS_972.03 0x0018E1E0 -> 0x0018C600(member, 1): Level-up rolls Luck transition Mode 1.
        if (rng is not null)
            Luck = Wild3World.RetailRollLuckTransition(Luck, 1, rng);
        return true;
    }

    /// <summary>MAG, as the executable's statistics table gives it.</summary>
    public int Magic { get; set; }

    /// <summary>What a spell the member casts works from: MAG once the executable's table has given it, ATT before.</summary>
    public int SpellPower => Magic > 0 ? Magic : Attack;

    /// <summary>What the member meets a spell with: MGR once the executable's table has given it, DEF before.</summary>
    public int SpellDefense => MagicDefense > 0 ? MagicDefense : Defense;

    /// <summary>MGR, as the executable's statistics table gives it.</summary>
    public int MagicDefense { get; set; }

    /// <summary>The ARM's own power, added to the level's ATT (the member's 380).</summary>
    public int ArmPower { get; set; }

    /// <summary>The ARM's own aim, added to the level's AIM (the member's 382).</summary>
    public int ArmAim { get; set; }

    /// <summary>Takes a level's statistics from the executable's table, with the ARM's power and aim on ATT and AIM as the status window shows them (0x18DA00).</summary>
    public void TakeStats(in Wild3DrifterStats stats)
    {
        MaxHp = stats.MaxHp;
        Attack = stats.Attack + ArmPower;
        Defense = stats.Defense;
        Magic = stats.Magic;
        MagicDefense = stats.MagicDefense;
        Aim = stats.Aim + ArmAim;
        Eva = stats.Evasion;
        Rfx = stats.Reflex;
    }

    public int ArmPowerRating => Attack * 2 + MaxBullets * 10 + Aim + ArmUpgradeLevel * 15;
}

/// <summary>
/// Wild Arms 3's campaign state: the values the game's scripts read and write (flags and counters), the party
/// roster, Gella, and the active stage/slice. It is the single authoritative mutable state on the game thread.
/// </summary>
/// <summary>Retail Auto Battle global preference (<c>SCUS_972.03 0x002E35A0..0x002E35A8</c>).</summary>
/// <summary>Retail Personal Skill Auto-Allocation categories (<c>SCUS_972.03 0x002E3610..0x002E3620</c>).</summary>
/// <summary>Retail customizable DualShock 2 field actions (<c>SCUS_972.03 0x002E3624</c> indices <c>0..9</c>).</summary>
public enum Wild3ControllerAction
{
    Menu = 0,
    UseTools = 1,
    Confirm = 2,
    Cancel = 3,
    SelectTools = 4,
    DisplayMap = 5,
    RotateMapRight = 6,
    RotateMapLeft = 7,
    FixCharacter = 8,
    SelectCharacter = 9,
}

public enum Wild3PersonalSkillAutoCategory : byte
{
    Average = 0,
    Attack = 1,
    Defense = 2,
    Elemental = 3,
    Status = 4,
}

/// <summary>Retail on-foot Field Dash / Skid state machine (<c>SCUS_972.03 0x00133820..0x00133B30</c>, struct <c>0x00664534</c>).</summary>
public enum Wild3FieldDashState : byte
{
    Idle = 0,
    Dashing = 1,
    Skidding = 2,
}

public enum Wild3AutoBattleMode : byte
{
    Manual = 0,
    AllOutAttack = 1,
    BalancedAttack = 2,
}

/// <summary>Retail <c>#29 Tracker</c> dungeon door marker state (<c>SCUS_972.03 0x001C6E80..0x001C6F54</c>).</summary>
public enum Wild3TrackerDoorMarker : byte
{
    Hidden = 0,
    Unvisited = 8,
    Visited = 9,
    Backtrack = 10,
}

/// <summary>Per-Drifter individual preference executed under <see cref="Wild3AutoBattleMode.BalancedAttack"/>.</summary>
public enum Wild3AutoBattleTactic : byte
{
    Shoot = 0,
    Guard = 1,
    Arcana = 2,
    ForceAbility = 3,
    HealSupport = 4,
}

public sealed class Wild3World(int valueCount)
{
    private const uint SaveMagic = 0x33415753; // "SWA3"
    private const int SaveVersion = 38;

    /// <summary>Retail event-flag bit capacity in <c>SCUS_972.03</c> (<c>0x171970</c>/<c>0x171A60</c>: 8,192 flags, 4096..5447 story progress).</summary>
    public const int RetailFlagCount = 8192;

    /// <summary>How many values the campaign state holds.</summary>
    public int ValueCount { get; } = valueCount;

    /// <summary>The total EXP each level from 2 to 100 takes, as the executable keeps it; set when the disc is read.</summary>
    public IReadOnlyList<int> ExperienceTable { get; set; } = [];

    /// <summary>Retail 60-entry Personal Skill table (<c>SCUS_972.03 0x004DDBF0</c>), synced from <c>Wild3Executable.PersonalSkills</c>.</summary>
    public IReadOnlyList<Wild3PersonalSkillRecord> PersonalSkillRecords { get; set; } = [];

    /// <summary>Retail 26-entry Guardian Medium percentage stat table (<c>SCUS_972.03 0x002E20D0</c>), synced from <c>Wild3Executable.MediumStatBonuses</c> so Camp/Inn/Field/EventVM <see cref="EffectiveMaxHp"/> always honors Medium <c>+HP%</c>.</summary>
    public IReadOnlyList<Wild3MediumStatPercent> MediumStatBonuses { get; set; } = [];

    /// <summary>Each Drifter's statistics at each level from 1, from the executable (<c>0x4DBCC0</c>); empty when not read.</summary>
    public IReadOnlyList<IReadOnlyList<Wild3DrifterStats>> DrifterStatsByLevel { get; set; } = [];

    /// <summary>Retail 100-level vehicle/Lombardia scaling table (<c>BTL/BTLANM.BIN</c> Slice 0 Slot 191, Lv 1..100).</summary>
    public IReadOnlyList<Wild3LevelScalingRow> LombardiaStatsByLevel { get; set; } = [];

    /// <summary>
    /// Resolves Lombardia's retail aerial-combat stat row from <see cref="LombardiaStatsByLevel"/> for the party's
    /// average Drifter level (<c>1..100</c>), or <c>null</c> when no disc scaling table is loaded.
    /// </summary>
    public Wild3LevelScalingRow? ResolveLombardiaStats()
    {
        if (LombardiaStatsByLevel.Count == 0) return null;
        int avgLv = 1;
        if (_party.Count > 0)
        {
            int sum = 0;
            for (int i = 0; i < _party.Count; i++) sum += Math.Clamp(_party[i].Level, 1, Wild3PartyMember.MaxLevel);
            avgLv = Math.Clamp(sum / _party.Count, 1, LombardiaStatsByLevel.Count);
        }
        return LombardiaStatsByLevel[avgLv - 1];
    }

    /// <summary>A Drifter's statistics row for every level, or null when the table is not read.</summary>
    public IReadOnlyList<Wild3DrifterStats>? StatsFor(Wild3PartyMember member) =>
        member.Drifter >= 0 && member.Drifter < DrifterStatsByLevel.Count ? DrifterStatsByLevel[member.Drifter] : null;

    /// <summary>The level each Drifter begins at, from the executable (<c>0x4DB870</c>); empty when not read.</summary>
    public IReadOnlyList<int> DrifterStartLevels { get; set; } = [];

    /// <summary>Each Drifter's ARM load before any tune-up, from the executable (<c>0x4DD698</c>); empty when not read.</summary>
    public IReadOnlyList<int> DrifterArmLoads { get; set; } = [];

    /// <summary>Each Drifter's ARM power and aim before any tune-up, from the executable; empty when not read.</summary>
    public IReadOnlyList<(int Power, int Aim)> DrifterArms { get; set; } = [];

    /// <summary>Retail ARM weapon names (<c>SCUS_972.03 0x002D6774</c>: Virginia, Jet, Clive, Gallows, Janus) read off the installed disc.</summary>
    public IReadOnlyList<string> DrifterArmNames { get; set; } = [];

    /// <summary>Applies retail <c>SCUS_972.03 0x002D6774</c> ARM weapon names to <see cref="DrifterArmNames"/> and any active party members.</summary>
    public void SyncRetailArmNames(Wild3Executable executable)
    {
        if (executable is null || executable.ArmWeaponNames.Count == 0) return;
        DrifterArmNames = executable.ArmWeaponNames;
        for (int i = 0; i < _party.Count; i++)
        {
            int drifter = _party[i].Drifter >= 0 ? _party[i].Drifter : i;
            if (drifter >= 0 && drifter < DrifterArmNames.Count && DrifterArmNames[drifter].Length > 0)
                _party[i].ArmName = DrifterArmNames[drifter];
        }
    }

    /// <summary>
    /// A Drifter as a new game makes them (0x12F6B0, 0x12F8E8): at their starting level, with that level's maximum HP
    /// and the experience the level takes. Without the executable's tables, level 1 and the longplay's opening HP.
    /// </summary>
    public Wild3PartyMember NewDrifter(string name, int drifter)
    {
        int level = drifter < DrifterStartLevels.Count ? Math.Max(1, DrifterStartLevels[drifter]) : 1;
        int load = drifter < DrifterArmLoads.Count ? DrifterArmLoads[drifter] : DrifterArmLoad[drifter % 4];
        var made = new Wild3PartyMember(name, level, DrifterOpeningHp[drifter % 4], 30, 24 + drifter * 2, 14 + drifter, load)
        {
            Drifter = drifter,
            ArmName = drifter < DrifterArmNames.Count && DrifterArmNames[drifter].Length > 0
                ? DrifterArmNames[drifter]
                : (drifter switch { 0 => "Rapier Ez", 1 => "Airget-lamh B/V2", 2 => "Gungnir HAG35", 3 => "Coyote M17F Mod", _ => "ARM" }),
            ArmPower = drifter < DrifterArms.Count ? DrifterArms[drifter].Power : 0,
            ArmAim = drifter < DrifterArms.Count ? DrifterArms[drifter].Aim : 0,
            Experience = level >= 2 && level - 2 < ExperienceTable.Count ? ExperienceTable[level - 2] : 0,
        };
        if (StatsFor(made) is { } rows && level - 1 < rows.Count)
        {
            made.TakeStats(rows[level - 1]);
            made.Hp = made.MaxHp;
        }
        return made;
    }

    private readonly int[] _values = new int[valueCount];
    private readonly int[] _items = new int[Wild3Catalog.ItemCount];
    private readonly byte[] _bestiary = new byte[56]; // 448 bits for 440 BTLMON.BIN monsters
    private readonly int[] _gardenItem = [-1, -1, -1, -1];
    private readonly int[] _gardenGrowth = new int[4];
    private readonly byte[] _chests = new byte[48]; // 384 bits for Filgaia treasure chests
    private readonly List<Wild3PartyMember> _party = [];

    /// <summary>
    /// The event scripts' registers. There is one set for the whole game, as on the console: what one stage's script
    /// leaves in them is what the next stage's reads, such as the scene D50 asks Boot Hill to play in register 100.
    /// </summary>
    public Wol.Games.WildArms.Scripts.ScriptVariables ScriptRegisters { get; } = new(512);

    /// <summary>The current Gella balance (0..9,999,999).</summary>
    public int Gella { get; set; }

    /// <summary>The active stage module index (-1 if unset).</summary>
    public int StageModule { get; set; } = -1;

    /// <summary>The active map slice index (-1 if unset).</summary>
    public int MapSlice { get; set; } = -1;

    /// <summary>
    /// Saved Overworld/return warp destination (<c>SCUS_972.03 0x00174900..0x00174914</c> &amp;
    /// <c>0x00174A68..0x00174B2C</c>: <c>0x6648C4/0x6648C6/0x664930..0x664938/0x664924</c>), restored by <c>OpWarp(-2, ...)</c>.
    /// </summary>
    public Wild3EventWarp? SavedWarpReturn { get; private set; }

    /// <summary>Records the saved Overworld/return warp target for retail <c>OpWarp(-2, ...)</c>.</summary>
    public void SetSavedWarpReturn(Wild3EventWarp warp) => SavedWarpReturn = warp;

    /// <summary>Clears any saved Overworld/return warp target.</summary>
    public void ClearSavedWarpReturn() => SavedWarpReturn = null;

    /// <summary>Retail Wild Arms 3 maximum Migrant Level (20).</summary>
    public const int MaxMigrantLevel = 20;

    public int MigrantLevel { get; set; } = 1;

    /// <summary>
    /// Retail Migrant Level derived from Migrant Seals held (<c>SCUS_972.03</c> <c>0x18CEC0</c>):
    /// <c>min(20, GetItemCount(95) + 1)</c>.
    /// </summary>
    public int RetailMigrantLevel => Math.Min(MaxMigrantLevel, GetItemCount(Wild3ItemIds.MigrantSeal) + 1);

    /// <summary>Wild Arms 3 Encounter Gauge (ECN, 0..10) spent to cancel random encounters on the field.</summary>
    public int EncounterGauge { get; set; } = 10;

    /// <summary>
    /// How full the encounter gauge can be: 10, and 10 more for each of up to four of item 96 held, as the executable
    /// caps it at every change (0x18CE70).
    /// </summary>
    public int EncounterGaugeLimit => (Math.Min(GetItemCount(Wild3ItemIds.EncounterGaugeWidener), 4) + 1) * 10;

    /// <summary>Index (0..3) of the current lead character on the field, determining the active field Tool.</summary>
    public int ActiveLeaderIndex { get; set; }

    private readonly int[] _scriptPartySlots = [0, 1, 2, 3];
    private bool _hasScriptPartySlots;
    private int _scriptLeaderDrifterId = -1;

    /// <summary>
    /// Retail active field leader Drifter ID (<c>0x006648B0</c>, returned by event expression tag <c>0x22(0)</c> at
    /// <c>0x172024</c>): 0=Virginia, 1=Jet, 2=Clive, 3=Gallows.
    /// </summary>
    /// <summary>
    /// Resolves the canonical retail Drifter slot (<c>0=Virginia, 1=Jet, 2=Clive, 3=Gallows</c>) for
    /// <paramref name="member"/>, honoring <see cref="Wild3PartyMember.Drifter"/> first so custom Enter Name
    /// renames never break Drifter identity, 3D model, Field Tool HUD, or Force Ability routing.
    /// </summary>
    public static int ResolveDrifterSlot(Wild3PartyMember member, int fallback = 0) =>
        member.Drifter is >= 0 and < 4 ? member.Drifter : member.Name switch
        {
            "Virginia" => 0,
            "Jet" => 1,
            "Clive" => 2,
            "Gallows" => 3,
            _ => Math.Clamp(fallback, 0, 3),
        };

    public int ActiveLeaderDrifterId
    {
        get
        {
            if (_party.Count == 0) return _scriptLeaderDrifterId >= 0 ? _scriptLeaderDrifterId : 0;
            int idx = Math.Clamp(ActiveLeaderIndex, 0, _party.Count - 1);
            int drifter = _party[idx].Drifter;
            return drifter >= 0 ? drifter : idx;
        }
    }

    /// <summary>
    /// Sets the retail 4-slot party Drifter IDs (<c>0x6648A0..0x6648A3</c>) and active field leader
    /// (<c>0x6648B0 = slot0</c>) for event hook <c>2038</c> (<c>SCUS_972.03 0x1A82B0</c>).
    /// </summary>
    public void SetScriptPartyRoster(int slot0, int slot1, int slot2, int slot3)
    {
        _scriptPartySlots[0] = slot0;
        _scriptPartySlots[1] = slot1;
        _scriptPartySlots[2] = slot2;
        _scriptPartySlots[3] = slot3;
        _hasScriptPartySlots = true;
        if (slot0 >= 0)
            SetActiveLeaderByDrifterId(slot0, requireInParty: false);
    }

    /// <summary>
    /// Returns the retail active leader Drifter ID and 4-slot party roster (<c>0x6648B0</c>, <c>0x6648A0..0x6648A3</c>)
    /// for event hook <c>2047</c> (<c>SCUS_972.03 0x1A8BF0</c>).
    /// </summary>
    public (int LeaderDrifterId, int Slot0, int Slot1, int Slot2, int Slot3) GetScriptPartyRoster()
    {
        if (_hasScriptPartySlots)
            return (ActiveLeaderDrifterId, _scriptPartySlots[0], _scriptPartySlots[1], _scriptPartySlots[2], _scriptPartySlots[3]);
        int SlotOf(int i) => i < _party.Count ? (_party[i].Drifter >= 0 ? _party[i].Drifter : i) : -1;
        return (ActiveLeaderDrifterId, SlotOf(0), SlotOf(1), SlotOf(2), SlotOf(3));
    }

    /// <summary>
    /// Removes <paramref name="drifterId"/> from the 4-slot retail party roster (<c>0x6648A0..0x6648A3</c>), compacts
    /// remaining slots toward slot 0, and switches active leader to slot 0 (<c>d18.bin:26</c>, <c>t04.bin:1</c>).
    /// </summary>
    public void RemoveFromScriptPartyRoster(int drifterId)
    {
        if (!_hasScriptPartySlots)
        {
            var (_, s0, s1, s2, s3) = GetScriptPartyRoster();
            _scriptPartySlots[0] = s0; _scriptPartySlots[1] = s1; _scriptPartySlots[2] = s2; _scriptPartySlots[3] = s3;
            _hasScriptPartySlots = true;
        }
        for (int i = 0; i < 4; i++)
            if (_scriptPartySlots[i] == drifterId) { _scriptPartySlots[i] = -1; break; }
        CompactScriptPartyRoster();
    }

    /// <summary>Sets a single slot (<c>0..3</c>) of the 4-slot retail party roster (<c>0x6648A0..0x6648A3</c>).</summary>
    public void SetScriptPartySlot(int slotIndex, int drifterId)
    {
        if (slotIndex < 0 || slotIndex >= 4) return;
        if (!_hasScriptPartySlots)
        {
            var (_, s0, s1, s2, s3) = GetScriptPartyRoster();
            _scriptPartySlots[0] = s0; _scriptPartySlots[1] = s1; _scriptPartySlots[2] = s2; _scriptPartySlots[3] = s3;
            _hasScriptPartySlots = true;
        }
        _scriptPartySlots[slotIndex] = drifterId;
    }

    /// <summary>Compacts non-empty slots in the 4-slot retail party roster toward slot 0 and updates active leader (<c>d32.bin:19</c>).</summary>
    public void CompactScriptPartyRoster()
    {
        if (!_hasScriptPartySlots) return;
        int write = 0;
        for (int i = 0; i < 4; i++)
            if (_scriptPartySlots[i] >= 0) _scriptPartySlots[write++] = _scriptPartySlots[i];
        while (write < 4) _scriptPartySlots[write++] = -1;
        if (_scriptPartySlots[0] >= 0) SetActiveLeaderByDrifterId(_scriptPartySlots[0], requireInParty: false);
    }

    /// <summary>Counts total equipped Mediums across all party members (3 slots each, <c>d27.bin:8</c>).</summary>
    public int CountEquippedMediums()
    {
        int total = 0;
        for (int i = 0; i < _party.Count; i++)
            for (int s = 0; s < 3; s++)
                if (_party[i].GetMediumSlot(s) >= 0) total++;
        return total;
    }

    /// <summary>Retail 64×64 (4096-cell) Filgaia World Map exploration bitfield (<c>0x66A9D0</c>, queried by <c>t04.bin:3</c> via <c>0x00171BC0</c>).</summary>
    private readonly ulong[] _exploredWorldMapCells = new ulong[64];

    /// <summary>Total number of Filgaia World Map cells explored (0..4096).</summary>
    public int ExploredWorldMapCellCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _exploredWorldMapCells.Length; i++)
                count += System.Numerics.BitOperations.PopCount(_exploredWorldMapCells[i]);
            return count;
        }
    }

    /// <summary>Retail integer Filgaia World Map completion percentage: <c>(ExploredWorldMapCellCount * 100) / 4096</c> (<c>t04.bin:3</c>).</summary>
    public int WorldMapExplorationPercent => (ExploredWorldMapCellCount * 100) / 4096;

    /// <summary>Returns true if Filgaia World Map cell <paramref name="cellIndex"/> (0..4095) has been explored.</summary>
    public bool IsWorldMapCellExplored(int cellIndex) =>
        cellIndex >= 0 && cellIndex < 4096 && (_exploredWorldMapCells[cellIndex >> 6] & (1UL << (cellIndex & 63))) != 0;

    /// <summary>Marks Filgaia World Map cell <paramref name="cellIndex"/> (0..4095) explored.</summary>
    public void MarkWorldMapCellExplored(int cellIndex)
    {
        if (cellIndex < 0 || cellIndex >= 4096) return;
        _exploredWorldMapCells[cellIndex >> 6] |= 1UL << (cellIndex & 63);
    }

    /// <summary>Marks the Filgaia 64×64 cell covering PS2 overworld position (<paramref name="ps2X"/>, <paramref name="ps2Z"/>) explored.</summary>
    public void MarkOverworldPositionExplored(float ps2X, float ps2Z)
    {
        int cx = Math.Clamp((int)MathF.Floor(ps2X / 400f), 0, 63);
        int cz = Math.Clamp((int)MathF.Floor(ps2Z / 400f), 0, 63);
        MarkWorldMapCellExplored((cz << 6) | cx);
    }

    /// <summary>
    /// Switches the active field leader to <paramref name="drifterId"/> (0..3), matching event hooks <c>2119</c>
    /// (<c>0x1B6FE0</c>, <paramref name="requireInParty"/>=true) and <c>2174</c> (<c>0x1C3A50</c>).
    /// </summary>
    public bool SetActiveLeaderByDrifterId(int drifterId, bool requireInParty)
    {
        if (drifterId < 0 || drifterId >= DrifterCount) return false;
        if (requireInParty && _hasScriptPartySlots)
        {
            bool inSlots = false;
            for (int i = 0; i < 4; i++)
                if (_scriptPartySlots[i] == drifterId) { inSlots = true; break; }
            if (!inSlots) return false;
        }
        int matchedIndex = -1;
        for (int i = 0; i < _party.Count; i++)
        {
            int d = _party[i].Drifter >= 0 ? _party[i].Drifter : i;
            if (d == drifterId) { matchedIndex = i; break; }
        }
        if (matchedIndex >= 0)
        {
            ActiveLeaderIndex = matchedIndex;
            _scriptLeaderDrifterId = drifterId;
            return true;
        }
        if (requireInParty) return false;
        _scriptLeaderDrifterId = drifterId;
        return true;
    }

    /// <summary>
    /// Retail 99-cap item stack grant used by event hooks <c>2128</c> (<c>0x1B7CA0</c>) and <c>2139</c>
    /// (<c>0x1BA640</c>): when <paramref name="force"/> is false, refuses the grant if <c>held + quantity &gt; 99</c>.
    /// </summary>
    public bool TryGiveItemStack(int itemId, int quantity, bool force = false)
    {
        if (itemId < 0 || itemId >= _items.Length || quantity <= 0) return false;
        int held = _items[itemId];
        if (!force && held + quantity > 99) return false;
        _items[itemId] = Math.Min(99, held + quantity);
        return true;
    }

    /// <summary>
    /// True when <paramref name="memberIndex"/> is present in the retail 4-slot active party roster (<c>0x6648A0..0x6648A3</c>).
    /// When no explicit script roster override has been set, all members in <see cref="Party"/> are treated as active.
    /// </summary>
    public bool IsPartyMemberInActiveSlots(int memberIndex)
    {
        if (memberIndex < 0 || memberIndex >= _party.Count) return false;
        if (!_hasScriptPartySlots) return true;
        int drifterId = ResolveDrifterSlot(_party[memberIndex], memberIndex);
        for (int s = 0; s < 4; s++)
            if (_scriptPartySlots[s] == drifterId) return true;
        return false;
    }

    /// <summary>
    /// Counts active Drifters in the retail 4-slot party roster (<c>SCUS_972.03 0x0018D1C0..0x0018D200</c>, <c>0x6648A0[0..3] &gt;= 0</c>).
    /// </summary>
    public int ActivePartySlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _party.Count && count < 4; i++)
                if (IsPartyMemberInActiveSlots(i)) count++;
            return count;
        }
    }

    /// <summary>
    /// Retail Inn stay cost (<c>SCUS_972.03 0x172038..0x1720A8</c>, returned by event expression tag <c>0x22(1)</c>):
    /// sums <c>EffectiveBuyPrice(member.Level * 5, hasDiscountItem: item 154 held)</c> across active party slots (<c>0x6648A0[0..3] &gt;= 0</c>).
    /// </summary>
    public int RetailInnCost()
    {
        bool hasDiscount = GetItemCount(154) > 0;
        int total = 0;
        for (int i = 0; i < _party.Count; i++)
        {
            if (!IsPartyMemberInActiveSlots(i)) continue;
            total += Wild3Executable.EffectiveBuyPrice(Math.Max(0, _party[i].Level) * 5, hasDiscount);
        }
        return total;
    }

    /// <summary>Total campaign play time in seconds, persisted in saves and shown in the Camp Menu.</summary>
    public double PlayTimeSeconds { get; set; }

    /// <summary>Bitmask of Filgaia locations discovered via Radar / Search (up to 64 locations).</summary>
    public ulong DiscoveredLocations { get; set; }

    /// <summary>Current Filgaia transport mode (Foot, Horse, Sandcraft, Lombardia).</summary>
    public Wild3Transport ActiveTransport { get; private set; } = Wild3Transport.Foot;

    /// <summary>Bitmask of unlocked transport modes (bit 0 = Foot is always unlocked).</summary>
    public int UnlockedTransports { get; private set; } = 1;

    /// <summary>Count of unlocked Filgaia transports (1..4: Foot, Horse, Sandcraft, Lombardia).</summary>
    public int UnlockedTransportCount => System.Numerics.BitOperations.PopCount((uint)(UnlockedTransports & 0x0F));

    /// <summary>Movement speed multiplier for <see cref="ActiveTransport"/>.</summary>
    public float TransportSpeedMultiplier => ActiveTransport switch
    {
        Wild3Transport.Horse => 1.8f + HorseStaminaLevel * 0.15f,
        Wild3Transport.Sandcraft => 2.2f + SandcraftHullLevel * 0.1f,
        Wild3Transport.Lombardia => 3.5f + LombardiaLevel * 0.25f,
        _ => 1.0f,
    };

    /// <summary>Returns whether <paramref name="transport"/> has been unlocked for Filgaia traversal.</summary>
    /// <summary>
    /// True when <paramref name="transport"/> is unlocked via either <see cref="UnlockedTransports"/> or its retail
    /// story flag (<c>SCUS_972.03 0x00225570/0x00224D48/0x00224D00</c>: <c>Flag[1996]</c> Horse, <c>Flag[1997]</c> Sandcraft, <c>Flag[1998]</c> Lombardia).
    /// </summary>
    public bool IsTransportUnlocked(Wild3Transport transport)
    {
        if (transport < Wild3Transport.Foot || transport > Wild3Transport.Lombardia) return false;
        if ((UnlockedTransports & (1 << (int)transport)) != 0) return true;
        int flag = transport switch
        {
            Wild3Transport.Horse => HorseUnlockedFlag,
            Wild3Transport.Sandcraft => SandcraftUnlockedFlag,
            Wild3Transport.Lombardia => LombardiaUnlockedFlag,
            _ => -1,
        };
        return flag >= 0 && flag < _values.Length && _values[flag] != 0;
    }

    /// <summary>Unlocks <paramref name="transport"/> for Filgaia traversal and sets its retail story flag (<c>1996..1998</c>).</summary>
    public void UnlockTransport(Wild3Transport transport)
    {
        if (transport < Wild3Transport.Foot || transport > Wild3Transport.Lombardia) return;
        UnlockedTransports |= 1 << (int)transport;
        int flag = transport switch
        {
            Wild3Transport.Horse => HorseUnlockedFlag,
            Wild3Transport.Sandcraft => SandcraftUnlockedFlag,
            Wild3Transport.Lombardia => LombardiaUnlockedFlag,
            _ => -1,
        };
        if (flag >= 0 && flag < _values.Length) _values[flag] = 1;
    }

    /// <summary>Mounts or switches to <paramref name="transport"/> if unlocked.</summary>
    public bool SetTransport(Wild3Transport transport)
    {
        if (!IsTransportUnlocked(transport)) return false;
        ActiveTransport = transport;
        return true;
    }

    /// <summary>Resolves retail Gear stat bonuses for <paramref name="gearItemId"/>.</summary>
    public static Wild3Gear ResolveGear(int gearItemId) => gearItemId switch
    {
        Wild3ItemIds.Moonstone => new Wild3Gear(gearItemId, "Moonstone", 6, 4, Wild3Status.Poison),
        Wild3ItemIds.WeatherVane => new Wild3Gear(gearItemId, "Weather Vane", 4, 12, Wild3Status.None),
        Wild3ItemIds.GoddessIdol => new Wild3Gear(gearItemId, "Goddess Idol", 10, 6, Wild3Status.Poison | Wild3Status.Paralysis),
        Wild3ItemIds.SheriffStar => new Wild3Gear(gearItemId, "Sheriff Star", 20, 20, Wild3Status.Poison | Wild3Status.Paralysis | Wild3Status.Sleep | Wild3Status.Confusion | Wild3Status.Disease | Wild3Status.Amnesia | Wild3Status.Misery | Wild3Status.Glass | Wild3Status.Bronze),
        _ => new Wild3Gear(-1, "None", 0, 0, Wild3Status.None),
    };

    /// <summary>Formats a concise ASCII stat, immunity, and party-equipped summary for retail Gear <paramref name="gearItemId"/>, or empty if not Gear.</summary>
    public string FormatGearSummary(int gearItemId)
    {
        Wild3Gear g = ResolveGear(gearItemId);
        if (g.ItemId < 0) return "";
        int equipped = 0;
        foreach (Wild3PartyMember m in _party) if (m.EquippedGearId == gearItemId) equipped++;
        string imm = g.Immunity == Wild3Status.None ? ""
            : (gearItemId == Wild3ItemIds.SheriffStar ? " [Immune:All]" : $" [Immune:{g.Immunity}]");
        return $"DFP+{g.BonusDefense} RFX+{g.BonusRfx}{imm} (Equipped:{equipped})";
    }

    private bool TryGetPartyMember(int memberIndex, out Wild3PartyMember member)
    {
        if (memberIndex >= 0 && memberIndex < _party.Count)
        {
            member = _party[memberIndex];
            return true;
        }
        member = null!;
        return false;
    }

    public bool EquipGear(int memberIndex, int gearItemId)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        if (gearItemId >= 0 && ResolveGear(gearItemId).ItemId < 0) return false;
        m.EquippedGearId = gearItemId;
        return true;
    }

    /// <summary>Maximum Gear attachment slots per Guardian Medium (<c>SCUS_972.03 0x0022BF80</c>: 5 slots after 3 innate PS).</summary>
    public const int MaxGearSlotsPerMedium = 5;

    private readonly List<Wild3MediumGearEntry>[] _mediumAttachedGears =
    [
        [], [], [], [], [], [], [], [], [], [], [], [],
    ];

    /// <summary>Returns all retail Gears currently attached to Guardian Medium <paramref name="mediumId"/> (<c>0..11</c>).</summary>
    public IReadOnlyList<Wild3MediumGearEntry> GetMediumAttachedGears(int mediumId) =>
        mediumId >= 0 && mediumId < _mediumAttachedGears.Length ? _mediumAttachedGears[mediumId] : [];

    /// <summary>
    /// Attaches one copy of retail Gear <paramref name="gearItemId"/> (<c>37..91</c>, <c>SCUS_972.03 0x002E7A88</c>)
    /// from inventory onto Guardian Medium <paramref name="mediumId"/> (<c>0..11</c>), granting its Personal Skill
    /// (<c>0..59</c>) to whichever Drifter invokes that Medium. Returns the granted Personal Skill ID (<c>0..59</c>), or <c>-1</c>.
    /// </summary>
    public int AttachGearToMedium(int mediumId, int gearItemId, Wild3Executable executable)
    {
        int psId = executable.ResolveGearPersonalSkillId(gearItemId);
        if (psId < 0) return -1;
        // SCUS_972.03 0x0022B1D0..0x0022B258: each Personal Skill may appear at most once per Medium across its 5 Gear slots.
        return AttachGearToMedium(mediumId, gearItemId, psId, maxCopies: 1);
    }

    /// <summary>
    /// Attaches one copy of <paramref name="gearItemId"/> granting Personal Skill <paramref name="psId"/> (<c>0..59</c>)
    /// from inventory onto Guardian Medium <paramref name="mediumId"/> (<c>0..11</c>), enforcing retail 5-slot capacity
    /// and rejecting duplicate Personal Skill IDs on the same Medium (<c>SCUS_972.03 0x0022B1D0..0x0022B258</c>, <c>0x0022BF80</c>).
    /// </summary>
    // Exact retail 12-Medium x 3-innate Personal Skill IDs (SCUS_972.03 0x002B4630, indexed by MediumStatTableIndex 0..11).
    private static readonly int[][] RetailInnateMediumPsByTableIndex =
    [
        [16, 1, 25],  // 0: Grudiev (Earth Ward, Disease Ward, Defender)
        [18, 14, 24], // 1: Schturdark (Water Ward, Ice Ward, ATT Blocker)
        [13, 0, 22],  // 2: Moor Gault (Fire Ward, Poison Ward, Critical Hit)
        [15, 17, 23], // 3: Fengalon (Wind Ward, Thunder Ward, Counterattack)
        [6, 20, 39],  // 4: Celesdue (Sleep Ward, Dark Ward, FP Save)
        [19, 36, 55], // 5: Stare Roe (Light Ward, SOS Invisible, Initiative)
        [49, 54, 50], // 6: Chapapanga (EXP Boost, Luck Boost, Gella Boost)
        [9, 31, 53],  // 7: Dan Dairam (Fallen Ward, SOS Guard, Eagle Eye)
        [10, 35, 52], // 8: Raftina (Inoculation, SOS FP Boost, Life Charge)
        [11, 41, 33], // 9: Justine (Focus, Regeneration, SOS Support)
        [32, 58, 51], // 10: Zephyr (SOS Critical, Lifebringer, Force Charge)
        [38, 40, 42], // 11: Luceid (FP Plus, Weakness, Restoration)
    ];

    /// <summary>
    /// Returns the 3 retail innate Personal Skill IDs (<c>0..59</c>) of catalog Guardian Medium <paramref name="mediumId"/>
    /// (<c>0..11</c>) from <c>SCUS_972.03 0x002B4630</c> (<c>0x0012FA94..0x0012FAE4</c>).
    /// </summary>
    public static ReadOnlySpan<int> RetailMediumInnatePersonalSkills(int mediumId)
    {
        int tableIdx = MediumStatTableIndex(mediumId);
        return tableIdx >= 0 && tableIdx < RetailInnateMediumPsByTableIndex.Length
            ? RetailInnateMediumPsByTableIndex[tableIdx]
            : ReadOnlySpan<int>.Empty;
    }

    /// <summary>
    /// Returns true when <paramref name="member"/> has Personal Skill <paramref name="psId"/> (<c>0..59</c>) on any of
    /// their 3 equipped Guardian Mediums across all 8 slots (3 innate + 5 attached Gears, <c>SCUS_972.03 0x0018EC90..0x0018ED20</c>).
    /// </summary>
    public bool HasPersonalSkillOnEquippedMedium(Wild3PartyMember member, int psId)
    {
        if (psId < 0) return false;
        int m0 = member.GetMediumSlot(0);
        int m1 = member.GetMediumSlot(1);
        int m2 = member.GetMediumSlot(2);
        for (int s = 0; s < 3; s++)
        {
            int med = s == 0 ? m0 : (s == 1 ? m1 : m2);
            if (med < 0 || med >= _mediumAttachedGears.Length) continue;
            if ((s == 1 && med == m0) || (s == 2 && (med == m0 || med == m1))) continue;
            foreach (int innateId in RetailMediumInnatePersonalSkills(med))
                if (innateId == psId) return true;
            foreach (Wild3MediumGearEntry e in _mediumAttachedGears[med])
                if (e.PersonalSkillId == psId) return true;
        }
        return false;
    }

    /// <summary>
    /// Collects all distinct retail Personal Skill IDs (<c>0..59</c>) unlocked on <paramref name="memberIndex"/> by their
    /// 3 equipped Guardian Mediums' 8 slots (3 innate + 5 attached Gears, <c>SCUS_972.03 0x0018E800..0x0018E980</c>).
    /// </summary>
    public HashSet<int> GetEquippedMediumPersonalSkillIds(int memberIndex)
    {
        var ids = new HashSet<int>();
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return ids;
        for (int s = 0; s < 3; s++)
        {
            int med = m.GetMediumSlot(s);
            if (med < 0 || med >= _mediumAttachedGears.Length) continue;
            foreach (int innateId in RetailMediumInnatePersonalSkills(med))
                if (innateId >= 0) ids.Add(innateId);
            foreach (Wild3MediumGearEntry e in _mediumAttachedGears[med])
                if (e.PersonalSkillId >= 0) ids.Add(e.PersonalSkillId);
        }
        return ids;
    }

    public int AttachGearToMedium(int mediumId, int gearItemId, int psId, int maxCopies = 1)
    {
        if (mediumId < 0 || mediumId >= _mediumAttachedGears.Length || psId < 0) return -1;
        int owned = GetItemCount(gearItemId);
        if (owned <= 0) return -1;
        List<Wild3MediumGearEntry> slots = _mediumAttachedGears[mediumId];
        if (slots.Count >= MaxGearSlotsPerMedium) return -1;
        // SCUS_972.03 0x0022B1E0..0x0022B234: loop t0 = 0..7 (3 innate + 5 attached Gears) and reject duplicate Personal Skills.
        foreach (int innateId in RetailMediumInnatePersonalSkills(mediumId))
            if (innateId == psId) return -1;
        int samePsCount = 0;
        foreach (Wild3MediumGearEntry entry in slots)
        {
            if (entry.PersonalSkillId == psId || entry.GearItemId == gearItemId) samePsCount++;
        }
        if (samePsCount >= Math.Max(1, maxCopies)) return -1;
        SetItemCount(gearItemId, owned - 1);
        slots.Add(new Wild3MediumGearEntry(gearItemId, psId));
        return psId;
    }

    /// <summary>
    /// Removes attached Gear at <paramref name="slotIndex"/> from Guardian Medium <paramref name="mediumId"/> (<c>0..11</c>)
    /// per <c>SCUS_972.03 0x0022C070..0x0022C248</c>: permanently consumes/discards the Gear (does NOT return it to inventory)
    /// and refunds any learned PS points (<c>learnedRank * psCost</c>) for its Personal Skill to the Medium's current owner.
    /// Returns the removed Gear item ID, or <c>-1</c> if invalid.
    /// </summary>
    public int RemoveGearFromMedium(int mediumId, int slotIndex, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (mediumId < 0 || mediumId >= _mediumAttachedGears.Length) return -1;
        List<Wild3MediumGearEntry> slots = _mediumAttachedGears[mediumId];
        if (slotIndex < 0 || slotIndex >= slots.Count) return -1;
        Wild3MediumGearEntry removed = slots[slotIndex];
        slots.RemoveAt(slotIndex);
        (int ownerIdx, _) = FindMediumOwner(mediumId);
        if (ownerIdx >= 0 && PersonalSkillFromRecordIndex(removed.PersonalSkillId) is { } skill)
            ResetPersonalSkill(ownerIdx, skill, personalSkills);
        return removed.GearItemId;
    }

    /// <summary>Sums rank bonus granted to <paramref name="member"/> for <paramref name="skill"/> by retail Gears attached to their 3 equipped Guardian Mediums.</summary>
    public int GetMediumAttachedSkillRank(Wild3PartyMember member, Wild3PersonalSkill skill)
    {
        int psId = PersonalSkillRecordIndex(skill);
        if (psId < 0) return 0;
        int bonus = 0;
        int m0 = member.GetMediumSlot(0);
        int m1 = member.GetMediumSlot(1);
        int m2 = member.GetMediumSlot(2);
        for (int s = 0; s < 3; s++)
        {
            int med = s == 0 ? m0 : (s == 1 ? m1 : m2);
            if (med < 0 || med >= _mediumAttachedGears.Length) continue;
            if ((s == 1 && med == m0) || (s == 2 && (med == m0 || med == m1))) continue;
            foreach (Wild3MediumGearEntry e in _mediumAttachedGears[med])
                if (e.PersonalSkillId == psId) bonus++;
        }
        return bonus;
    }

    /// <summary>
    /// Tunes one of the five retail ARM parameters (SHT, HIT, BLT, WGT, CRT) for <paramref name="memberIndex"/>.
    /// When <paramref name="armTuneUpTable"/> (<c>SCUS_972.03</c> <c>0x004DD690</c>) is supplied, uses the exact
    /// retail Gella cost and stat delta for that Drifter and level; otherwise uses the standalone fallback curve.
    /// </summary>
    public int UpgradeArmStat(int memberIndex, Wild3ArmStat stat, IReadOnlyList<IReadOnlyList<Wild3ArmTuneUpEntry>>? armTuneUpTable = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return 0;
        if (stat is not (Wild3ArmStat.Shot or Wild3ArmStat.Hit or Wild3ArmStat.Bullets or Wild3ArmStat.Weight or Wild3ArmStat.Critical)) return 0;
        if (m.ArmUpgradeLevel >= 15) return 0;
        int drifterIdx = armTuneUpTable is not null && m.Drifter >= 0 && m.Drifter < armTuneUpTable.Count ? m.Drifter : memberIndex;
        if (armTuneUpTable is not null && drifterIdx >= 0 && drifterIdx < armTuneUpTable.Count && armTuneUpTable[drifterIdx].Count >= 16)
        {
            IReadOnlyList<Wild3ArmTuneUpEntry> tbl = armTuneUpTable[drifterIdx];
            int curLv = stat switch
            {
                Wild3ArmStat.Shot => m.ShotLevel,
                Wild3ArmStat.Hit => m.HitLevel,
                Wild3ArmStat.Bullets => m.BulletLevel,
                Wild3ArmStat.Weight => m.WeightLevel,
                Wild3ArmStat.Critical => m.CritLevel,
                _ => 15,
            };
            if (curLv >= 15) return 0;
            Wild3ArmTuneUpEntry prev = tbl[curLv];
            Wild3ArmTuneUpEntry next = tbl[curLv + 1];
            ushort rawCost = stat switch
            {
                Wild3ArmStat.Shot => next.ShotCost,
                Wild3ArmStat.Hit => next.HitCost,
                Wild3ArmStat.Bullets => next.BulletsCost,
                Wild3ArmStat.Weight => next.WeightCost,
                Wild3ArmStat.Critical => next.CriticalCost,
                _ => (ushort)0,
            };
            // SCUS_972.03 0x00291DE0..0x0029209C: ARM tune-up cost = tableCost * 10 routed through 0x18CF00 (item #154 50% discount)
            int retailCost = Wild3Executable.RetailArmUpgradeCost(rawCost, GetItemCount(154) > 0);
            if (retailCost <= 0 || Gella < retailCost) return 0;
            Gella -= retailCost;
            m.ArmUpgradeLevel++;
            switch (stat)
            {
                case Wild3ArmStat.Shot:
                {
                    int delta = next.Shot - prev.Shot;
                    m.ShotLevel++;
                    m.ArmPower += delta;
                    m.Attack += delta;
                    break;
                }
                case Wild3ArmStat.Hit:
                {
                    int delta = next.Hit - prev.Hit;
                    m.HitLevel++;
                    m.ArmAim += delta;
                    m.Aim += delta;
                    break;
                }
                case Wild3ArmStat.Bullets:
                    m.BulletLevel++;
                    m.MaxBullets += next.Bullets - prev.Bullets;
                    m.Bullets = m.MaxBullets;
                    break;
                // SCUS_972.03 0x0029280C / 0x0018DFB0 / 0x00222980: WGT reduces Gatling FP/bullet (does not modify RFX)
                case Wild3ArmStat.Weight:
                    m.WeightLevel++;
                    break;
                case Wild3ArmStat.Critical:
                    m.CritLevel++;
                    break;
            }
            return retailCost;
        }
        int cost = 100 * (m.ArmUpgradeLevel + 1);
        if (Gella < cost) return 0;
        Gella -= cost;
        m.ArmUpgradeLevel++;
        switch (stat)
        {
            case Wild3ArmStat.Shot: m.ShotLevel++; m.ArmPower += 8; m.Attack += 8; break;
            case Wild3ArmStat.Hit: m.HitLevel++; m.ArmAim += 5; m.Aim = Math.Min(100, m.Aim + 5); break;
            case Wild3ArmStat.Bullets: m.BulletLevel++; m.MaxBullets++; m.Bullets = m.MaxBullets; break;
            // SCUS_972.03 0x0029280C / 0x0018DFB0 / 0x00222980: WGT reduces Gatling FP/bullet (does not modify RFX)
            case Wild3ArmStat.Weight: m.WeightLevel++; break;
            case Wild3ArmStat.Critical: m.CritLevel++; break;
        }
        return cost;
    }

    /// <summary>
    /// Retail ARM Meister single-stat reset (<c>SCUS_972.03 0x00292938..0x00292AC8</c>): resets one tuned ARM
    /// parameter back to its level-0 baseline and frees its upgrade slots out of the 15-upgrade cap (0 Gella refunded).
    /// </summary>
    public bool ResetArmStat(int memberIndex, Wild3ArmStat stat, IReadOnlyList<IReadOnlyList<Wild3ArmTuneUpEntry>>? armTuneUpTable = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        int levels = stat switch
        {
            Wild3ArmStat.Shot => m.ShotLevel,
            Wild3ArmStat.Hit => m.HitLevel,
            Wild3ArmStat.Bullets => m.BulletLevel,
            Wild3ArmStat.Weight => m.WeightLevel,
            Wild3ArmStat.Critical => m.CritLevel,
            _ => 0,
        };
        if (levels <= 0) return false;
        int drifter = m.Drifter >= 0 ? m.Drifter : memberIndex;
        bool hasTable = armTuneUpTable is not null && drifter >= 0 && drifter < armTuneUpTable.Count && armTuneUpTable[drifter].Count >= 16;
        switch (stat)
        {
            case Wild3ArmStat.Shot:
            {
                int delta = hasTable ? armTuneUpTable![drifter][Math.Min(levels, 15)].Shot - armTuneUpTable[drifter][0].Shot : levels * 8;
                m.ArmPower = Math.Max(0, m.ArmPower - delta);
                m.Attack = Math.Max(1, m.Attack - delta);
                m.ShotLevel = 0;
                break;
            }
            case Wild3ArmStat.Hit:
            {
                int delta = hasTable ? armTuneUpTable![drifter][Math.Min(levels, 15)].Hit - armTuneUpTable[drifter][0].Hit : levels * 5;
                m.ArmAim = Math.Max(0, m.ArmAim - delta);
                m.Aim = Math.Max(0, m.Aim - delta);
                m.HitLevel = 0;
                break;
            }
            case Wild3ArmStat.Bullets:
            {
                int delta = hasTable ? armTuneUpTable![drifter][Math.Min(levels, 15)].Bullets - armTuneUpTable[drifter][0].Bullets : levels;
                m.MaxBullets = Math.Max(1, m.MaxBullets - delta);
                m.Bullets = m.MaxBullets;
                m.BulletLevel = 0;
                break;
            }
            case Wild3ArmStat.Weight:
                // SCUS_972.03 0x0029280C / 0x0018DFB0: ARM Weight only governs Gatling FP/bullet cost, never RFX.
                m.WeightLevel = 0;
                break;
            case Wild3ArmStat.Critical:
                m.CritLevel = 0;
                break;
        }
        m.ArmUpgradeLevel = Math.Max(0, m.ArmUpgradeLevel - levels);
        return true;
    }

    /// <summary>Resets <paramref name="memberIndex"/>'s ARM customizations and refunds 50% of invested Gella.</summary>
    public int RefundArmUpgrades(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return 0;
        if (m.ArmUpgradeLevel <= 0) return 0;
        int totalInvested = 0;
        for (int lv = 1; lv <= m.ArmUpgradeLevel; lv++) totalInvested += 100 * lv;
        int refund = totalInvested / 2;
        int generalUpgrades = Math.Max(0, m.ArmUpgradeLevel - (m.ShotLevel + m.HitLevel + m.BulletLevel + m.WeightLevel + m.CritLevel));
        m.Attack = Math.Max(10, m.Attack - m.ShotLevel * 8 - generalUpgrades * 6);
        m.ArmPower = Math.Max(0, m.ArmPower - m.ShotLevel * 8);
        m.Aim = Math.Max(60, m.Aim - m.HitLevel * 5);
        m.ArmAim = Math.Max(0, m.ArmAim - m.HitLevel * 5);
        m.MaxBullets = Math.Max(1, m.MaxBullets - m.BulletLevel - generalUpgrades);
        m.Bullets = Math.Min(m.Bullets, m.MaxBullets);
        m.ArmUpgradeLevel = m.ShotLevel = m.HitLevel = m.BulletLevel = m.WeightLevel = m.CritLevel = 0;
        Gella = (int)Math.Min(Wild3EventVm.MaxGella, (long)Gella + refund);
        return refund;
    }

    /// <summary>Reloads every party member's ARM to full capacity out of battle.</summary>
    public void ReloadAllParty()
    {
        foreach (Wild3PartyMember m in _party) m.Bullets = m.MaxBullets;
    }

    /// <summary>Records monster <paramref name="monsterId"/> (0..439) as defeated in the campaign Bestiary; returns true if newly discovered.</summary>
    public bool RecordDefeatedMonster(int monsterId)
    {
        if (monsterId < 0 || monsterId >= Wild3MonsterArchive.EntryCount) return false;
        if (HasDefeatedMonster(monsterId)) return false;
        _bestiary[monsterId >> 3] |= (byte)(1 << (monsterId & 7));
        if (DefeatedMonsterCount == Wild3MonsterArchive.EntryCount) AwardExFileKey(1);
        return true;
    }

    /// <summary>True when monster <paramref name="monsterId"/> has been defeated at least once.</summary>
    public bool HasDefeatedMonster(int monsterId) =>
        monsterId >= 0 && monsterId < Wild3MonsterArchive.EntryCount && (_bestiary[monsterId >> 3] & (1 << (monsterId & 7))) != 0;

    /// <summary>Total distinct monster species recorded in the campaign Bestiary.</summary>
    public int DefeatedMonsterCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _bestiary.Length; i++)
                count += System.Numerics.BitOperations.PopCount(_bestiary[i]);
            return count;
        }
    }

    /// <summary>Retail Wild Arms 3 EX File Keys earned for Sound Test, Art Gallery, and New Game+ extras.</summary>
    public int ExFileKeys { get; private set; }

    /// <summary>Current campaign chapter (0 = Character Prologues, 1..4 = Main Chapters).</summary>
    public int CurrentChapter { get; set; }

    /// <summary>Current retail story milestone from Runaway Express intro through Beatrice &amp; Game Cleared.</summary>
    public Wild3StoryBeat StoryBeat { get; private set; } = Wild3StoryBeat.RunawayExpressIntro;

    /// <summary>Advances <see cref="StoryBeat"/> forward and keeps <see cref="CurrentChapter"/> synchronized.</summary>
    public void AdvanceStoryBeat(Wild3StoryBeat beat)
    {
        if (beat < Wild3StoryBeat.RunawayExpressIntro || beat > Wild3StoryBeat.GameCleared) return;
        bool newlyCleared = StoryBeat != Wild3StoryBeat.GameCleared && beat == Wild3StoryBeat.GameCleared;
        if (beat > StoryBeat) StoryBeat = beat;
        CurrentChapter = StoryBeat switch
        {
            <= Wild3StoryBeat.TrainHeistJanus => 0,
            Wild3StoryBeat.Chapter1Filgaia => 1,
            Wild3StoryBeat.Chapter2Prophets => 2,
            Wild3StoryBeat.Chapter3Yggdrasil => 3,
            _ => 4,
        };
        if (newlyCleared) AwardExFileKey(1);
    }

    /// <summary>Returns the retail <c>BTL/BTLMON.BIN</c> boss formation IDs for <paramref name="beat"/>.</summary>
    public static int[] StoryBossFormation(Wild3StoryBeat beat) => beat switch
    {
        Wild3StoryBeat.VirginiaPrologue => [102],          // Hobgob Boss (Hob's Hideout)
        Wild3StoryBeat.JetPrologue => [24],                // Tatzelwurm (Doomed to Obscurity)
        Wild3StoryBeat.ClivePrologue => [63],              // Goldrake (Den of Miasma)
        Wild3StoryBeat.GallowsPrologue => [98, 98],        // Fallen Sanctuary trial
        Wild3StoryBeat.TrainHeistJanus => [310, 348, 351], // Janus + Dario + Romero (Runaway Express)
        Wild3StoryBeat.Chapter2Prophets => [8],            // Armordrake
        Wild3StoryBeat.Chapter3Yggdrasil => [354],         // Siegfried
        Wild3StoryBeat.FinalBossBeatrice => [360],         // Beatrice (Final Boss)
        Wild3StoryBeat.GameCleared => [397],               // Ragu O Ragla (Abyss Floor 100 Superboss)
        _ => [98],
    };

    /// <summary>The four Drifters: 0 Virginia, 1 Jet, 2 Clive, 3 Gallows.</summary>
    public const int DrifterCount = 4;

    /// <summary>The most letters the Enter Name window takes for a Drifter's name.</summary>
    public const int MaxDrifterNameLength = 8;

    private readonly string?[] _drifterNames = new string?[DrifterCount];

    /// <summary>The name the player gave Drifter <paramref name="drifter"/>, or null while they bear the retail name.</summary>
    public string? DrifterName(int drifter) => drifter is >= 0 and < DrifterCount ? _drifterNames[drifter] : null;

    /// <summary>
    /// Names Drifter <paramref name="drifter"/>, as the Enter Name window does, and renames the party member who bore
    /// the old name.
    /// </summary>
    public void NameDrifter(Wild3Catalog catalog, int drifter, string name)
    {
        if (drifter is < 0 or >= DrifterCount || name.Length is 0 or > MaxDrifterNameLength) return;
        string old = _drifterNames[drifter] ?? (drifter < catalog.PartyNames.Count ? catalog.PartyNames[drifter] : "");
        _drifterNames[drifter] = name;
        foreach (Wild3PartyMember member in _party)
            if (member.Name == old) member.Name = name;
    }

    /// <summary>Retail Enter Name max lengths for NPC Name Tag (<c>V[1]=1</c>, <c>0x00228E80</c>), Arcana (<c>V[1]=2</c>, <c>0x00228F04</c>), and Password (<c>V[1]=3</c>, <c>0x00228F74</c>).</summary>
    public const int MaxNpcNameLength = 9;
    public const int MaxArcanaNameLength = 12;
    public const int MaxPasswordLength = 15;
    public const int NpcNameCount = Wild3Catalog.SpeakerCount - Wild3Catalog.PeopleNameBase;
    public const int NameTagItemId = 35;

    private readonly string?[] _npcNames = new string?[NpcNameCount];
    private readonly string?[] _arcanaNames = new string?[Wild3Catalog.ArcanaNameCount];

    /// <summary>The custom Name Tag name given to Filgaia NPC <paramref name="npcId"/> (<c>0..103</c>), or null while bearing the retail name.</summary>
    public string? NpcName(int npcId) => npcId is >= 0 and < NpcNameCount ? _npcNames[npcId] : null;

    /// <summary>
    /// Renames Filgaia NPC <paramref name="npcId"/> (<c>SCUS_972.03 0x00229620</c>, <c>OpSubsystem 0 V[1]=1</c>).
    /// Consumes one <c>Name Tag</c> (<c>#35</c>) when <paramref name="consumeNameTag"/> is true and the name changed.
    /// </summary>
    public bool NameNpc(Wild3Catalog? catalog, int npcId, string name, bool consumeNameTag = true)
    {
        string trimmed = (name ?? "").Trim();
        if (npcId is < 0 or >= NpcNameCount || trimmed.Length is 0 or > MaxNpcNameLength) return false;
        string prev = _npcNames[npcId] ?? catalog?.ResolveSpeakerName(Wild3Catalog.PeopleNameBase + npcId) ?? "";
        if (consumeNameTag && !string.Equals(trimmed, prev, StringComparison.Ordinal))
            TryConsumeItem(NameTagItemId);
        _npcNames[npcId] = trimmed;
        return true;
    }

    /// <summary>The custom name given to retail Arcana <paramref name="arcanaIndex"/> (<c>0..47</c>), or null while bearing the retail name.</summary>
    public string? ArcanaName(int arcanaIndex) => arcanaIndex is >= 0 and < Wild3Catalog.ArcanaNameCount ? _arcanaNames[arcanaIndex] : null;

    /// <summary>Renames retail Arcana <paramref name="arcanaIndex"/> (<c>0..47</c>, <c>SCUS_972.03 0x00229678</c>, <c>OpSubsystem 0 V[1]=2</c>).</summary>
    public bool NameArcana(int arcanaIndex, string name)
    {
        string trimmed = (name ?? "").Trim();
        if (arcanaIndex is < 0 or >= Wild3Catalog.ArcanaNameCount || trimmed.Length is 0 or > MaxArcanaNameLength) return false;
        _arcanaNames[arcanaIndex] = trimmed;
        return true;
    }

    /// <summary>Returns the player's custom Arcana name for <paramref name="kind"/> when set, otherwise <paramref name="defaultName"/>.</summary>
    public string ResolveArcanaDisplayName(Wild3ArcanaKind kind, string defaultName)
    {
        int idx = Wild3Catalog.ArcanaActionId(kind) - 25;
        return idx is >= 0 and < Wild3Catalog.ArcanaNameCount && !string.IsNullOrEmpty(_arcanaNames[idx])
            ? _arcanaNames[idx]!
            : defaultName;
    }

    /// <summary>Configures a solo-drifter party for one of the 4 retail character prologues (0=Virginia, 1=Jet, 2=Clive, 3=Gallows).</summary>
    // Each Drifter's opening maximum HP (used only when the executable's table is not read; NewDrifter reads it from
    // 0x4DBCC0) and ARM load, in the party's order (Virginia, Jet, Clive, Gallows), as the longplay's first battles show
    // them: Virginia 31 and "5/ 5" (899.5 s), Jet 71 and "3/ 4" (1865 s), Clive 153 and
    // "1/ 2" (4959 s), Gallows 117 and "3/ 3" (3710 s).
    private static readonly int[] DrifterOpeningHp = [31, 71, 153, 117];
    private static readonly int[] DrifterArmLoad = [5, 4, 2, 3];

    public void SetPrologueSoloParty(Wild3Catalog catalog, int characterIndex)
    {
        if (catalog.PartyNames.Count == 0) return;
        int idx = Math.Clamp(characterIndex, 0, catalog.PartyNames.Count - 1);
        _party.Clear();
        Wild3PartyMember solo = NewDrifter(_drifterNames[idx] ?? catalog.PartyNames[idx], idx);
        solo.EquippedMediumId = -1;
        _party.Add(solo);
        ActiveLeaderIndex = 0;
        SetScriptPartyRoster(idx, -1, -1, -1);
        StoryBeat = (Wild3StoryBeat)(1 + idx);
    }

    /// <summary>Converges all 4 drifters (Virginia, Jet, Clive, Gallows) into the full party aboard the Runaway Express.</summary>
    public void ConvergeFullParty(Wild3Catalog catalog)
    {
        var ordered = new List<Wild3PartyMember>(catalog.PartyNames.Count);
        for (int i = 0; i < catalog.PartyNames.Count; i++)
        {
            string name = catalog.PartyNames[i];
            Wild3PartyMember? existing = null;
            foreach (Wild3PartyMember m in _party) if (m.Name == name) { existing = m; break; }
            if (existing is not null)
            {
                ordered.Add(existing);
            }
            else
            {
                int medId = FindMediumOwner(i).MemberIndex < 0 ? i : -1;
                Wild3PartyMember joined = NewDrifter(name, i);
                joined.EquippedMediumId = medId;
                ordered.Add(joined);
            }
        }
        _party.Clear();
        _party.AddRange(ordered);
        ActiveLeaderIndex = 0;
        _scriptPartySlots[0] = 0; _scriptPartySlots[1] = 1; _scriptPartySlots[2] = 2; _scriptPartySlots[3] = 3;
        _hasScriptPartySlots = false;
        AdvanceStoryBeat(Wild3StoryBeat.TrainHeistJanus);
    }

    /// <summary>4-bit mask of completed character prologues (bit 0=Virginia, 1=Jet, 2=Clive, 3=Gallows).</summary>
    public int CompletedPrologues { get; private set; }

    /// <summary>64-bit mask of claimed Wanted Monster Guild bounties.</summary>
    public ulong ClaimedBounties { get; private set; }

    /// <summary>Number of completed character prologues (0..4).</summary>
    public int CompletedPrologueCount => System.Numerics.BitOperations.PopCount((uint)(CompletedPrologues & 0x0F));

    /// <summary>Returns the first uncompleted character prologue index (0..3), or 4 (Runaway Express Convergence) once all 4 are complete.</summary>
    public int NextUncompletedPrologue()
    {
        for (int i = 0; i < 4; i++)
            if ((CompletedPrologues & (1 << i)) == 0) return i;
        return 4;
    }

    public bool CompletePrologue(int characterIndex)
    {
        if (characterIndex < 0 || characterIndex >= 4) return false;
        CompletedPrologues |= 1 << characterIndex;
        if ((CompletedPrologues & 0x0F) == 0x0F && CurrentChapter == 0)
            CurrentChapter = 1;
        return true;
    }

    /// <summary>Opens Filgaia treasure chest <paramref name="chestId"/> (0..383), awarding <paramref name="quantity"/> of <paramref name="itemId"/> once.</summary>
    public bool OpenChest(int chestId, int itemId, int quantity = 1)
    {
        if (chestId < 0 || chestId >= 384 || quantity <= 0 || IsChestOpened(chestId)) return false;
        _chests[chestId >> 3] |= (byte)(1 << (chestId & 7));
        if (itemId >= 0 && itemId < Wild3Catalog.ItemCount)
            SetItemCount(itemId, GetItemCount(itemId) + quantity);
        if (OpenedChestCount == 318) AwardExFileKey(1);
        return true;
    }

    /// <summary>True when Filgaia treasure chest <paramref name="chestId"/> has been opened.</summary>
    public bool IsChestOpened(int chestId) =>
        chestId >= 0 && chestId < 384 && (_chests[chestId >> 3] & (1 << (chestId & 7))) != 0;

    /// <summary>Total distinct Filgaia treasure chests opened in this campaign.</summary>
    public int OpenedChestCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _chests.Length; i++)
                count += System.Numerics.BitOperations.PopCount(_chests[i]);
            return count;
        }
    }

    /// <summary>
    /// Retail EX New Game+: resets story flags, prologues, chapter, and stage position while carrying over
    /// Gella, EX File Keys, Migrant Level, and Bestiary progress.
    /// </summary>
    /// <summary>Retail New Game EX flags set by <c>SCUS_972.03 0x002A753C</c> &amp; <c>0x00288690..0x002886A4</c>.</summary>
    public static readonly int[] NewGameExFlags = [1945, 1948, 1952, 1957];

    /// <summary>
    /// Starts retail New Game EX (<c>SCUS_972.03 0x0012F170..0x0012FC08</c>, <c>0x00288680</c>, <c>0x002A753C</c>):
    /// preserves Level, Gella, MaxMtc/MtcExp/MtcGrowthLevel, EX File state, Bestiary, and all held + Medium-attached
    /// <c>#91 Sheriff Star</c>s (capped at 99); resets story flags/registers/chests/Mediums/Personal Skills (PS Points = Level)/
    /// KoCount/Luck(Normal)/Sandcraft starter parts/Secret Garden and sets New Game EX flags <c>1945/1948/1952/1957</c>.
    /// </summary>
    public void StartNewGamePlus()
    {
        // SCUS_972.03 0x0012F240..0x0012F2B8 & 0x0012FBD4..0x0012FC08: count held + Medium-attached #91 Sheriff Stars (cap 99).
        int savedSheriffStars = GetItemCount(Wild3ItemIds.SheriffStar);
        for (int med = 0; med < _mediumAttachedGears.Length; med++)
        {
            foreach (Wild3MediumGearEntry e in _mediumAttachedGears[med])
                if (e.GearItemId == Wild3ItemIds.SheriffStar) savedSheriffStars++;
            _mediumAttachedGears[med].Clear();
        }
        savedSheriffStars = Math.Min(99, savedSheriffStars);

        // SCUS_972.03 0x0012F2C0..0x0012F2E0, 0x0012F7E0..0x0012F874, 0x0015F9F0, 0x0012FBD4..0x0012FC04:
        // wipe inventory, seed New Game starter items (#0 Heal Berry x10, #24 Gimel Coin x10; #25 removed at 0x0015F9F0),
        // and restore only carried-over #91 Sheriff Stars.
        Array.Clear(_items);
        _itemAcquisitionOrder.Clear();
        ItemListIsSorted = false;
        SetItemCount(Wild3ItemIds.HealBerry, 10);
        SetItemCount(Wild3ItemIds.GimelCoin, 10);
        if (savedSheriffStars > 0)
            SetItemCount(Wild3ItemIds.SheriffStar, savedSheriffStars);

        Array.Clear(_values);
        // SCUS_972.03 0x0015F9F8..0x0015FA04 + 0x00288690..0x002886A4 + 0x002A753C: New Game init & New Game EX flags.
        ApplyRetailNewGameInit();
        foreach (int ngFlag in NewGameExFlags)
            if (ngFlag < _values.Length) _values[ngFlag] = 1;
        ScriptRegisters.Clear();
        Array.Clear(_chests);
        StageModule = -1;
        MapSlice = -1;
        SavedWarpReturn = null;
        StoryBeat = Wild3StoryBeat.RunawayExpressIntro;
        OpenedDoors = 0;
        CurrentChapter = 0;
        CompletedPrologues = 0;
        MigrantLevel = 1;
        EncounterGauge = EncounterGaugeLimit; // SCUS_972.03 0x0012F878..0x0012F884 -> 0x18CE70() = 10
        ActiveLeaderIndex = 0;
        ActiveTransport = Wild3Transport.Foot;
        UnlockedTransports = 1; // Foot only (0x0012F2C0)
        _parkedOverworldVehicles.Clear();
        _hasScriptPartySlots = false;
        for (int i = 0; i < 4; i++)
        {
            _scriptPartySlots[i] = i;
            _sandcraftCrewStations[i] = i;
            _manualActionOrder[i] = i;
            _autoBattleTactics[i] = Wild3AutoBattleTactic.Shoot;
        }

        // SCUS_972.03 0x0012F3B4..0x0012F560: reset Secret Garden plots & crops to initial New Game defaults.
        ResetRetailGarden();
        // SCUS_972.03 0x0012F888..0x0012F8D8 & 0x004DBA78: reset field Tool slots to New Game defaults (Jet Boomerang #3, Clive Bombs #6).
        ResetToolSlotsToNewGame();

        // SCUS_972.03 0x0012F98C..0x0012F9DC: reset Sandcraft parts to starter loadout (0, 8, 16, 24).
        Array.Clear(_sandcraftOwnedParts);
        _sandcraftOwnedParts[0] = 1;
        _sandcraftOwnedParts[8] = 1;
        _sandcraftOwnedParts[16] = 1;
        _sandcraftOwnedParts[24] = 1;
        EquippedSandcraftCannon = 0;
        EquippedSandcraftHarpoon = 8;
        EquippedSandcraftFrame = 16;
        EquippedSandcraftEngine = 24;
        _sandcraftOverweightPenalty = 0;

        for (int i = 0; i < _party.Count; i++)
        {
            Wild3PartyMember m = _party[i];
            // SCUS_972.03 0x0012F6DC..0x0012F704: sync Experience to carried-over Level floor in 0x004DBB30
            // (Wild3Executable.ExperienceTable begins at 0x004DBB34 = Level 2, so Level 1 floor is 0 and Level L >= 2 is ExperienceTable[L - 2]).
            m.Experience = m.Level >= 2 && m.Level - 2 < ExperienceTable.Count
                ? ExperienceTable[m.Level - 2]
                : 0;
            // SCUS_972.03 0x0012F714..0x0012F78C & 0x0012FA10..0x0012FA80: unequip Mediums/Gear, reset ARM upgrades, clear KoCount & Personal Skills, set PsPoints = Level.
            RespecPersonalSkills(i);
            m.PsPoints = Math.Max(0, m.Level);
            m.EquippedMediumId = -1;
            m.MediumSlot1 = -1;
            m.MediumSlot2 = -1;
            m.EquippedGearId = -1;
            m.ArmUpgradeLevel = 0;
            m.ShotLevel = 0;
            m.HitLevel = 0;
            m.BulletLevel = 0;
            m.WeightLevel = 0;
            m.CritLevel = 0;
            m.KoCount = 0;
            m.Hp = m.MaxHp;
            m.Mp = m.MaxMp;
            m.Vit = 100;
            m.Mtc = Math.Clamp(m.MaxMtc, 1, Wild3PartyMember.MaxMtcCap);
            m.Status = Wild3Status.None;
            // SCUS_972.03 0x0012F928..0x0012F974: reset base Luck to Normal (2) and starting FP to Level.
            m.Luck = Wild3Luck.Normal;
            m.Bullets = m.MaxBullets;
            m.Fp = Math.Clamp(m.Level, 0, 100);
        }

        // SCUS_972.03 0x0012F9D8..0x0012FA0C: recalculate and restore Sandcraft & Lombardia HP to 100%.
        SyncVehicleMaxHp();
        _sandcraftHp = _sandcraftMaxHp;
        _lombardiaHp = _lombardiaMaxHp;
    }

    /// <summary>
    /// Advances <see cref="PlayTimeSeconds"/> by <paramref name="deltaSeconds"/> and executes retail play-time periodic hooks
    /// (<c>SCUS_972.03 0x00116418..0x00116484</c>): every <c>1,800s</c> (<c>108,000</c> frames = 30 min) calls
    /// <see cref="RerollPartyLuck"/> (<c>mode = 1</c>), and every <c>60s</c> (<c>3,600</c> frames = 1 min) calls
    /// <see cref="AdvanceRetailGarden"/> (<c>+1</c> tick).
    /// </summary>
    public (int GardenTicks, int LuckRerolls) AdvancePlayTime(double deltaSeconds, Random? rng = null)
    {
        if (deltaSeconds <= 0.0) return (0, 0);
        long prevHalfHour = (long)(PlayTimeSeconds / 1800.0);
        long prevMinute = (long)(PlayTimeSeconds / 60.0);
        PlayTimeSeconds += deltaSeconds;
        long currHalfHour = (long)(PlayTimeSeconds / 1800.0);
        long currMinute = (long)(PlayTimeSeconds / 60.0);
        int luckRerolls = (int)Math.Min(int.MaxValue, Math.Max(0L, currHalfHour - prevHalfHour));
        for (int i = 0; i < luckRerolls; i++)
            RerollPartyLuck(mode: 1, rng: rng);
        int gardenTicks = (int)Math.Min(int.MaxValue, Math.Max(0L, currMinute - prevMinute));
        for (int i = 0; i < gardenTicks; i++)
            AdvanceRetailWorldTimers(1, rng);
        return (gardenTicks, luckRerolls);
    }

    /// <summary>10-bit mask of cleared Filgaia Telepath Towers.</summary>
    public int ClearedTelepathTowers { get; private set; }

    /// <summary>Deepest floor cleared in The Abyss (0..100).</summary>
    public int AbyssFloorsCleared { get; private set; }

    /// <summary>20-bit mask of solved Millennium Puzzles.</summary>
    public int SolvedPuzzles { get; private set; }

    /// <summary>Horse stamina upgrade level.</summary>
    public int HorseStaminaLevel { get; private set; }

    /// <summary>Lombardia dragon flight/breath level.</summary>
    public int LombardiaLevel { get; private set; }

    /// <summary>Career statistics persisted in save v11.</summary>
    public long TotalSteps { get; set; }
    public int TotalBattlesWon { get; set; }
    public int TotalEscapes { get; set; }
    public long TotalGellaEarned { get; set; }

    /// <summary>Retail EX File lifetime counters (<c>SCUS_972.03 0x002E4264..0x002E426C</c>): saves, Gimel Coin continues, and game overs.</summary>
    public int SaveCount { get; set; }
    public int ContinueCount { get; set; }
    public int GameOverCount { get; set; }

    /// <summary>Total 1-based rounds taken in the most recent battle (<c>SCUS_972.03 0x005BEC68</c>), accumulated into <c>V[22]</c> by Gunner's Heaven (<c>t10.bin</c> hook 4).</summary>
    public int LastBattleRoundCount { get; set; }

    private (int Hp, int Fp, int Vit, int KoCount, Wild3Status Status, int Mtc, int Bullets)[]? _arenaPartyBackup;

    /// <summary>Snapshots live party HP/FP/VIT/KO/Status/MTC/Bullets before a Gunner's Heaven arena match (<c>SCUS_972.03 0x00116E50..0x00116F10</c> / <c>t10.bin</c> hooks 1..3, full <c>0x370</c>-byte <c>0x00607B90</c> &lt;-&gt; <c>0x005BEDF0</c> copy).</summary>
    public void BackupPartyForArena()
    {
        _arenaPartyBackup = new (int, int, int, int, Wild3Status, int, int)[Party.Count];
        for (int i = 0; i < Party.Count; i++)
        {
            Wild3PartyMember m = Party[i];
            _arenaPartyBackup[i] = (m.Hp, m.Fp, m.Vit, m.KoCount, m.Status, m.Mtc, m.Bullets);
        }
    }

    /// <summary>Restores the Gunner's Heaven arena party snapshot (<c>0x005BEDF0</c> -&gt; <c>0x00607B90</c>), restoring KO count first, clamping HP to <see cref="EffectiveMaxHp"/> (preserving Medium <c>+HP%</c> when <paramref name="mediumStatTable"/> is supplied or omitted), and restoring MTC &amp; ARM bullets; returns true when a snapshot existed.</summary>
    public bool RestorePartyFromArena(IReadOnlyList<Wild3MediumStatPercent>? mediumStatTable = null)
    {
        if (_arenaPartyBackup is null) return false;
        int count = Math.Min(_arenaPartyBackup.Length, Party.Count);
        for (int i = 0; i < count; i++)
        {
            Wild3PartyMember m = Party[i];
            var snap = _arenaPartyBackup[i];
            m.KoCount = Math.Max(0, snap.KoCount);
            int effMax = EffectiveMaxHp(m, mediumStatTable);
            int hpCap = (mediumStatTable is not null || MediumStatBonuses.Count >= 12) ? effMax : Math.Max(effMax, snap.Hp);
            if (GetItemCount(Wild3ItemIds.CorpseRing) > 0) hpCap = Math.Min(hpCap, 1);
            m.Hp = Math.Clamp(snap.Hp, 0, hpCap);
            m.Fp = Math.Clamp(snap.Fp, 0, 100);
            m.Vit = Math.Clamp(snap.Vit, 0, 100);
            m.Status = snap.Status;
            m.Mtc = Math.Clamp(snap.Mtc, 0, Math.Max(0, m.MaxMtc));
            m.Bullets = Math.Clamp(snap.Bullets, 0, Math.Max(0, m.MaxBullets));
        }
        _arenaPartyBackup = null;
        return true;
    }

    /// <summary>Formats a concise ASCII career statistics summary for Camp Page 3.</summary>
    public string FormatCareerSummary() => $"Steps:{TotalSteps}  Wins:{TotalBattlesWon}  Escapes:{TotalEscapes}  Earned:{TotalGellaEarned}G";

    /// <summary>Marks Telepath Tower <paramref name="index"/> (0..15, matching the 16 retail towers in <c>0x002F0860</c>) cleared; awards +1 EX File Key once the first 10 are cleared.</summary>
    public bool ClearTelepathTower(int index)
    {
        if (index < 0 || index >= 16) return false;
        int bit = 1 << index;
        if ((ClearedTelepathTowers & bit) != 0) return false;
        bool wasFirst10Done = (ClearedTelepathTowers & 0x3FF) == 0x3FF;
        ClearedTelepathTowers |= bit;
        if (!wasFirst10Done && (ClearedTelepathTowers & 0x3FF) == 0x3FF) AwardExFileKey(1);
        return true;
    }

    /// <summary>Records clearing Abyss floor <paramref name="floor"/> (1..100); awards +1 EX File Key on floor 100.</summary>
    public bool ClearAbyssFloor(int floor)
    {
        if (floor <= AbyssFloorsCleared || floor > 100) return false;
        AbyssFloorsCleared = floor;
        if (floor == 100) AwardExFileKey(1);
        return true;
    }

    private readonly byte[] _abyssFloorDeck = new byte[100];

    /// <summary>True once retail <c>d40.bin</c> Hook 1 (<c>0x8b0080</c>) has initialized and shuffled the 100-floor Abyss deck (<c>0x8bd8c0</c>).</summary>
    public bool AbyssDeckInitialized { get; private set; }

    /// <summary>Active retail Abyss floor step byte (<c>0x8bd8c8</c>, mirrored in <c>V[21]</c>, <c>0..100</c>).</summary>
    public int AbyssFloorStep { get; private set; }

    /// <summary>Most recent <c>d40.bin</c> floor/exit event entry queued by Hook 2 (<c>0x8b0240</c>) or Hook 9 (<c>0x8b02b0</c>), or <c>-1</c>.</summary>
    public int LastAbyssQueuedEventId { get; private set; } = -1;

    /// <summary>Read-only view of the active 100-floor retail Abyss event deck (<c>0x8bd8d0..0x8bd933</c>).</summary>
    public ReadOnlySpan<byte> AbyssFloorDeck => _abyssFloorDeck;

    /// <summary>
    /// Initializes and shuffles the retail 100-floor Abyss event deck (<c>STG/STGEVTP.BIN d40.bin</c> Hook 1, <c>0x8b0080..0x8b023C</c>):
    /// populates <c>[1..100]</c>, performs 1000 random swaps across <c>[0..94]</c>, then fixes milestone floors
    /// <c>1 -> 96</c>, <c>10 -> 97</c>, <c>30 -> 98</c>, <c>60 -> 99</c>, and <c>100 -> 100</c>.
    /// </summary>
    public void InitializeRetailAbyssDeck(Random? rng = null)
    {
        Random r = rng ?? Random.Shared;
        AbyssFloorStep = 0;
        AbyssDeckInitialized = true;
        LastAbyssQueuedEventId = -1;
        for (int i = 0; i < _abyssFloorDeck.Length; i++)
            _abyssFloorDeck[i] = (byte)(i + 1);
        for (int s = 0; s < 1000; s++)
        {
            int a = r.Next(95);
            int b = r.Next(95);
            (_abyssFloorDeck[a], _abyssFloorDeck[b]) = (_abyssFloorDeck[b], _abyssFloorDeck[a]);
        }
        (_abyssFloorDeck[0], _abyssFloorDeck[95]) = (_abyssFloorDeck[95], _abyssFloorDeck[0]);   // Floor 1 = Event 96
        (_abyssFloorDeck[9], _abyssFloorDeck[96]) = (_abyssFloorDeck[96], _abyssFloorDeck[9]);   // Floor 10 = Event 97
        (_abyssFloorDeck[29], _abyssFloorDeck[97]) = (_abyssFloorDeck[97], _abyssFloorDeck[29]); // Floor 30 = Event 98
        (_abyssFloorDeck[59], _abyssFloorDeck[98]) = (_abyssFloorDeck[98], _abyssFloorDeck[59]); // Floor 60 = Event 99
    }

    /// <summary>
    /// Advances the retail Abyss floor step (<c>STG/STGEVTP.BIN d40.bin</c> Hook 2, <c>0x8b0240..0x8b02A4</c>):
    /// reads low byte of <c>V[21]</c>, increments <c>AbyssFloorStep</c>, writes <c>V[21]</c>, and returns
    /// <c>deck[AbyssFloorStep - 1]</c> to queue via <c>0x1774a0</c>.
    /// </summary>
    public int AdvanceRetailAbyssFloor()
    {
        int cur = 21 < ScriptRegisters.Count ? (ScriptRegisters[21] & 0xFF) : AbyssFloorStep;
        int next = (cur + 1) & 0xFF;
        AbyssFloorStep = next;
        if (21 < ScriptRegisters.Count)
            ScriptRegisters[21] = next;
        int evId = next >= 1 && next <= _abyssFloorDeck.Length ? _abyssFloorDeck[next - 1] : 0;
        LastAbyssQueuedEventId = evId;
        return evId;
    }

    /// <summary>
    /// Resolves the next retail Abyss event entry (<c>STG/STGEVTP.BIN d40.bin</c> Hook 9, <c>0x8b02B0..0x8b0338</c>):
    /// returns <c>96</c> when uninitialized, <c>101</c> when <c>V[29] != 0</c>, else <c>deck[AbyssFloorStep]</c>.
    /// </summary>
    public int ResolveRetailAbyssNextEvent()
    {
        int evId;
        if (!AbyssDeckInitialized)
            evId = 96;
        else if (29 < ScriptRegisters.Count && ScriptRegisters[29] != 0)
            evId = 101;
        else
            evId = AbyssFloorStep >= 0 && AbyssFloorStep < _abyssFloorDeck.Length ? _abyssFloorDeck[AbyssFloorStep] : 100;
        LastAbyssQueuedEventId = evId;
        return evId;
    }

    /// <summary>Count of cleared Filgaia Telepath Towers (0..10).</summary>
    public int ClearedTelepathTowerCount => System.Numerics.BitOperations.PopCount((uint)(ClearedTelepathTowers & 0x3FF));

    /// <summary>Count of solved Millennium Puzzles (0..20).</summary>
    public int SolvedPuzzleCount => System.Numerics.BitOperations.PopCount((uint)(SolvedPuzzles & 0xFFFFF));

    /// <summary>Count of claimed Wanted Monster bounties (0..64).</summary>
    public int ClaimedBountyCount => System.Numerics.BitOperations.PopCount(ClaimedBounties);

    /// <summary>Marks Millennium Puzzle <paramref name="index"/> (0..19) solved; awards +1 EX File Key when all 20 are solved.</summary>
    public bool SolvePuzzle(int index)
    {
        if (index < 0 || index >= 20) return false;
        int bit = 1 << index;
        if ((SolvedPuzzles & bit) != 0) return false;
        SolvedPuzzles |= bit;
        if ((SolvedPuzzles & 0xFFFFF) == 0xFFFFF) AwardExFileKey(1);
        return true;
    }

    /// <summary>Upgrades Horse stamina with Gella (cost = 200 * (level + 1)).</summary>
    public int UpgradeHorse()
    {
        if (HorseStaminaLevel >= 10) return 0;
        int cost = 200 * (HorseStaminaLevel + 1);
        if (Gella < cost) return 0;
        Gella -= cost;
        HorseStaminaLevel++;
        return cost;
    }

    /// <summary>Upgrades Lombardia dragon with Gella (cost = 500 * (level + 1)).</summary>
    public int UpgradeLombardia()
    {
        if (LombardiaLevel >= 10) return 0;
        int cost = 500 * (LombardiaLevel + 1);
        if (Gella < cost) return 0;
        Gella -= cost;
        LombardiaLevel++;
        return cost;
    }

    /// <summary>Uses a Camp Tent / Shelter (consumes 1 Heal Berry or Tiny Flower) on the world map to fully restore party + VIT + ECN.</summary>
    public bool UseCampTent()
    {
        int itemId = GetItemCount(Wild3ItemIds.HolyRoot) > 0 ? Wild3ItemIds.HolyRoot : Wild3ItemIds.HealBerry;
        if (!TryConsumeItem(itemId)) return false;
        RestorePartyAtRest();
        return true;
    }

    /// <summary>True when Wanted Monster bounty slot <paramref name="bountyIndex"/> (0..63) has already been claimed.</summary>
    public bool IsBountyClaimed(int bountyIndex) => bountyIndex >= 0 && bountyIndex < 64 && (ClaimedBounties & (1UL << bountyIndex)) != 0;

    /// <summary>Computes the retail-scaled Wanted Monster Guild Gella bounty for a monster of <paramref name="monsterLevel"/>.</summary>
    public static int CalculateBountyReward(int monsterLevel) => Math.Max(250, Math.Clamp(monsterLevel, 1, 99) * 150);

    public bool ClaimBounty(int bountyIndex, int monsterId, int rewardGella)
    {
        if (bountyIndex < 0 || bountyIndex >= 64 || rewardGella <= 0 || !HasDefeatedMonster(monsterId)) return false;
        ulong bit = 1UL << bountyIndex;
        if ((ClaimedBounties & bit) != 0) return false;
        ClaimedBounties |= bit;
        AddGella(rewardGella);
        AwardExFileKey(1);
        return true;
    }

    /// <summary>Awards <paramref name="amount"/> Gella with overflow-safe <see cref="Wild3EventVm.MaxGella"/> capping and career <see cref="TotalGellaEarned"/> tracking.</summary>
    public int AddGella(int amount)
    {
        if (amount <= 0) return 0;
        int before = Gella;
        Gella = (int)Math.Min(Wild3EventVm.MaxGella, (long)Gella + amount);
        TotalGellaEarned += amount;
        return Gella - before;
    }
    /// <summary>Awards <paramref name="count"/> EX File Keys.</summary>
    public void AwardExFileKey(int count = 1) { if (count > 0) ExFileKeys += count; }

    /// <summary>Sandcraft Cannon upgrade level (Sea of Sand combat).</summary>
    public int SandcraftCannonLevel { get; private set; }

    /// <summary>Sandcraft Hull upgrade level (Sea of Sand combat).</summary>
    public int SandcraftHullLevel { get; private set; }

    /// <summary>Upgrades the Sandcraft's Cannon or Hull with Gella (cost = 300 * (level + 1)).</summary>
    public int UpgradeSandcraft(bool cannon)
    {
        int cur = cannon ? SandcraftCannonLevel : SandcraftHullLevel;
        if (cur >= 10) return 0;
        int cost = 300 * (cur + 1);
        if (Gella < cost) return 0;
        Gella -= cost;
        if (cannon) SandcraftCannonLevel++; else SandcraftHullLevel++;
        return cost;
    }

    /// <summary>Cycles the Sandcraft weapon loadout through Cannon, Torpedo, and Beam.</summary>
    public Wild3SandcraftWeapon CycleSandcraftWeapon()
    {
        SandcraftWeapon = (Wild3SandcraftWeapon)(((int)SandcraftWeapon + 1) % 3);
        return SandcraftWeapon;
    }

    /// <summary>
    /// Owned counts for the 40 retail Sandcraft parts (<c>SCUS_972.03 0x00664D02</c>): parts 0..31 are unique
    /// equipment (0 or 1; New Game starts with 0 Revolver Cannon, 8 Singing Swallow, 16 Econo-Frame, 24 Dragonheart OG)
    /// and parts 32..39 are Elemental Shell ammo stacked up to 99.
    /// </summary>
    private readonly byte[] _sandcraftOwnedParts = CreateDefaultSandcraftParts();

    private static byte[] CreateDefaultSandcraftParts()
    {
        var owned = new byte[Wild3Executable.SandcraftPartCount];
        owned[0] = 1;  // Revolver Cannon
        owned[8] = 1;  // Singing Swallow
        owned[16] = 1; // Econo-Frame
        owned[24] = 1; // Dragonheart OG
        return owned;
    }

    /// <summary>Equipped Sandcraft Main Cannon part ID (<c>0..7</c>, <c>0x00664D2A</c>; default 0 Revolver Cannon).</summary>
    public int EquippedSandcraftCannon { get; private set; } = 0;

    /// <summary>Equipped Sandcraft Harpoon part ID (<c>8..15</c>, <c>0x00664D2B</c>; default 8 Singing Swallow).</summary>
    public int EquippedSandcraftHarpoon { get; private set; } = 8;

    /// <summary>Equipped Sandcraft Armor Frame part ID (<c>16..23</c>, <c>0x00664D2C</c>; default 16 Econo-Frame).</summary>
    public int EquippedSandcraftFrame { get; private set; } = 16;

    /// <summary>Equipped Sandcraft Engine part ID (<c>24..31</c>, <c>0x00664D2D</c>; default 24 Dragonheart OG).</summary>
    public int EquippedSandcraftEngine { get; private set; } = 24;

    /// <summary>True once retail Sandcraft part stats have been synchronized from <see cref="Wild3Executable.SandcraftParts"/>.</summary>
    public bool HasRetailSandcraftParts { get; private set; }

    /// <summary>Cached retail battle stat bonuses from equipped Sandcraft parts (<c>SCUS_972.03 0x0018DB30</c>).</summary>
    public int SandcraftCannonSht { get; private set; }
    public int SandcraftCannonHit { get; private set; }
    public int SandcraftCannonBlt { get; private set; }
    public int SandcraftCannonCrt { get; private set; }
    public int SandcraftHarpoonSht { get; private set; }
    public int SandcraftHarpoonHit { get; private set; }
    public int SandcraftHarpoonCrt { get; private set; }
    public int SandcraftFrameDef { get; private set; }
    public int SandcraftFrameMgr { get; private set; }

    /// <summary>Returns the owned quantity of retail Sandcraft part <paramref name="partId"/> (0..39).</summary>
    public int GetSandcraftPartCount(int partId) =>
        partId >= 0 && partId < _sandcraftOwnedParts.Length ? _sandcraftOwnedParts[partId] : 0;

    /// <summary>Returns the currently equipped Sandcraft part ID for <paramref name="category"/> (0..3), or -1.</summary>
    public int GetEquippedSandcraftPart(Wild3SandcraftCategory category) => category switch
    {
        Wild3SandcraftCategory.MainCannon => EquippedSandcraftCannon,
        Wild3SandcraftCategory.Harpoon => EquippedSandcraftHarpoon,
        Wild3SandcraftCategory.ArmorFrame => EquippedSandcraftFrame,
        Wild3SandcraftCategory.Engine => EquippedSandcraftEngine,
        _ => -1,
    };

    /// <summary>
    /// Synchronizes cached Sandcraft battle stat bonuses from <paramref name="executable"/>'s 40-part table
    /// (<c>SCUS_972.03 0x0018DB30</c>).
    /// </summary>
    public void SyncSandcraftPartStats(Wild3Executable executable)
    {
        if (executable is null || executable.SandcraftParts.Count < Wild3Executable.SandcraftPartCount) return;
        Wild3SandcraftPartRecord cannon = executable.SandcraftParts[Math.Clamp(EquippedSandcraftCannon, 0, 7)];
        Wild3SandcraftPartRecord harpoon = executable.SandcraftParts[Math.Clamp(EquippedSandcraftHarpoon, 8, 15)];
        Wild3SandcraftPartRecord frame = executable.SandcraftParts[Math.Clamp(EquippedSandcraftFrame, 16, 23)];
        SandcraftCannonSht = cannon.Sht;
        SandcraftCannonHit = cannon.Hit;
        SandcraftCannonBlt = cannon.Blt;
        SandcraftCannonCrt = cannon.Crt;
        SandcraftHarpoonSht = harpoon.Sht;
        SandcraftHarpoonHit = harpoon.Hit;
        SandcraftHarpoonCrt = harpoon.Crt;
        SandcraftFrameDef = frame.Defense;
        SandcraftFrameMgr = frame.MagicDefense;
        HasRetailSandcraftParts = true;
        SyncVehicleMaxHp(executable);
    }

    private int _sandcraftBaseMaxHp;
    private int _sandcraftMaxHp;
    private int _sandcraftHp;
    private int _sandcraftOverweightPenalty;
    private int _lombardiaMaxHp;
    private int _lombardiaHp;

    /// <summary>
    /// Retail party base Max HP sum across active Drifters (<c>SCUS_972.03 0x0012EEFC..0x0012EF8C</c>, <c>0x0012F07C..0x0012F10C</c>):
    /// sums each Drifter's level-table base Max HP from <see cref="DrifterStatsByLevel"/> (falling back to <see cref="Wild3PartyMember.MaxHp"/>).
    /// </summary>
    public int RetailPartyBaseHpSum()
    {
        int sum = 0;
        for (int i = 0; i < Party.Count; i++)
        {
            Wild3PartyMember m = Party[i];
            IReadOnlyList<Wild3DrifterStats>? rows = StatsFor(m);
            if (rows is not null && m.Level >= 1 && m.Level - 1 < rows.Count)
                sum += rows[m.Level - 1].MaxHp;
            else
                sum += Math.Max(1, m.MaxHp);
        }
        return sum;
    }

    /// <summary>
    /// Retail unpenalized Sandcraft base Max HP (<c>SCUS_972.03 0x0012EF88..0x0012EFC4</c>):
    /// <c>min(999_999, RetailPartyBaseHpSum() * (EffectiveMigrantLevel + 35) + 20_000)</c>.
    /// </summary>
    public int RetailSandcraftBaseMaxHp()
    {
        long raw = (long)RetailPartyBaseHpSum() * (EffectiveMigrantLevel + 35) + 20_000;
        return (int)Math.Clamp(raw, 1, 999_999);
    }

    /// <summary>
    /// Retail effective Sandcraft Max HP (<c>SCUS_972.03 0x0012EEF0..0x0012F038</c>):
    /// <see cref="RetailSandcraftBaseMaxHp"/> minus <see cref="SandcraftOverweightHpPenalty"/> (clamped &gt;= 1).
    /// </summary>
    public int RetailSandcraftMaxHp(Wild3Executable? executable = null)
    {
        int penalty = executable is not null ? SandcraftOverweightHpPenalty(executable) : _sandcraftOverweightPenalty;
        return Math.Max(1, RetailSandcraftBaseMaxHp() - penalty);
    }

    /// <summary>
    /// Retail Lombardia Max HP (<c>SCUS_972.03 0x0012F070..0x0012F138</c>):
    /// <c>min(999_999, RetailPartyBaseHpSum() * (EffectiveMigrantLevel + 46))</c>.
    /// </summary>
    public int RetailLombardiaMaxHp()
    {
        long raw = (long)RetailPartyBaseHpSum() * (EffectiveMigrantLevel + 46);
        return (int)Math.Clamp(raw, 1, 999_999);
    }

    /// <summary>Current Sandcraft hull HP (<c>SCUS_972.03 0x00664CA8</c>).</summary>
    public int SandcraftHp
    {
        get { EnsureVehicleHpInitialized(); return _sandcraftHp; }
    }

    /// <summary>Current effective Sandcraft Max HP (<c>SCUS_972.03 0x00664CB0</c>).</summary>
    public int SandcraftMaxHp
    {
        get { EnsureVehicleHpInitialized(); return _sandcraftMaxHp; }
    }

    /// <summary>Current Lombardia HP (<c>SCUS_972.03 0x00664D58</c>).</summary>
    public int LombardiaHp
    {
        get { EnsureVehicleHpInitialized(); return _lombardiaHp; }
    }

    /// <summary>Current Lombardia Max HP (<c>SCUS_972.03 0x00664D60</c>).</summary>
    public int LombardiaMaxHp
    {
        get { EnsureVehicleHpInitialized(); return _lombardiaMaxHp; }
    }

    private void EnsureVehicleHpInitialized(Wild3Executable? executable = null)
    {
        if (_sandcraftMaxHp <= 0 || _lombardiaMaxHp <= 0)
            SyncVehicleMaxHp(executable);
    }

    /// <summary>Sets current Sandcraft hull HP, clamped to <c>0..SandcraftMaxHp</c>.</summary>
    public void SetSandcraftHp(int hp, Wild3Executable? executable = null)
    {
        SyncVehicleMaxHp(executable);
        _sandcraftHp = Math.Clamp(hp, 0, _sandcraftMaxHp);
    }

    /// <summary>Sets current Lombardia HP, clamped to <c>0..LombardiaMaxHp</c>.</summary>
    public void SetLombardiaHp(int hp)
    {
        SyncVehicleMaxHp();
        _lombardiaHp = Math.Clamp(hp, 0, _lombardiaMaxHp);
    }

    /// <summary>
    /// Recomputes retail Sandcraft &amp; Lombardia Max HP (<c>SCUS_972.03 0x0012EEF0..0x0012F160</c>),
    /// preserving the base Max HP delta on current HP and clamping Sandcraft HP to its overweight-adjusted cap.
    /// Called on Level-Up (<c>0x0018E1E8</c>), Migrant Seal gain (<c>0x0018D43C</c>), and Sandcraft part equip (<c>0x00295990</c>).
    /// </summary>
    public void SyncVehicleMaxHp(Wild3Executable? executable = null)
    {
        if (executable is not null)
            _sandcraftOverweightPenalty = SandcraftOverweightHpPenalty(executable);
        int newScBase = RetailSandcraftBaseMaxHp();
        int newScEff = Math.Max(1, newScBase - _sandcraftOverweightPenalty);
        if (_sandcraftBaseMaxHp <= 0)
            _sandcraftHp = newScEff;
        else
            _sandcraftHp = Math.Clamp(_sandcraftHp + (newScBase - _sandcraftBaseMaxHp), 0, newScEff);
        _sandcraftBaseMaxHp = newScBase;
        _sandcraftMaxHp = newScEff;

        int newLombMax = RetailLombardiaMaxHp();
        if (_lombardiaMaxHp <= 0)
            _lombardiaHp = newLombMax;
        else
            _lombardiaHp = Math.Clamp(_lombardiaHp + (newLombMax - _lombardiaMaxHp), 0, newLombMax);
        _lombardiaMaxHp = newLombMax;
    }

    /// <summary>
    /// Retail Sandcraft Dock Repair Ship Gella cost (<c>SCUS_972.03 0x00295070..0x002951DC</c>):
    /// <c>hpPct = SandcraftHp * 100 / SandcraftMaxHp</c>;
    /// <c>&lt;20%: 300*M</c>, <c>&lt;40%: 250*M</c>, <c>&lt;60%: 200*M</c>, <c>&lt;80%: 150*M</c>, <c>&lt;100%: 100*M</c>, <c>100%: 0</c>,
    /// where <c>M = EffectiveMigrantLevel</c>.
    /// </summary>
    public int SandcraftRepairCost(Wild3Executable? executable = null)
    {
        SyncVehicleMaxHp(executable);
        if (_sandcraftHp >= _sandcraftMaxHp) return 0;
        int hpPct = (int)((long)_sandcraftHp * 100 / Math.Max(1, _sandcraftMaxHp));
        int mig = EffectiveMigrantLevel;
        if (hpPct < 20) return 300 * mig;
        if (hpPct < 40) return 250 * mig;
        if (hpPct < 60) return 200 * mig;
        if (hpPct < 80) return 150 * mig;
        if (hpPct < 100) return 100 * mig;
        return 0;
    }

    /// <summary>
    /// Repairs the Sandcraft hull to 100% at the Jolly Roger Dock (<c>SCUS_972.03 0x002959E4..0x00295A30</c>),
    /// charging <see cref="SandcraftRepairCost"/> Gella. Returns false if already at 100% HP or Gella is insufficient.
    /// </summary>
    public bool TryRepairSandcraftShip(out int gellaSpent, out int hpRestored, Wild3Executable? executable = null)
    {
        gellaSpent = 0;
        hpRestored = 0;
        SyncVehicleMaxHp(executable);
        if (_sandcraftHp >= _sandcraftMaxHp) return false;
        int cost = SandcraftRepairCost(executable);
        if (Gella < cost) return false;
        Gella -= cost;
        gellaSpent = cost;
        hpRestored = _sandcraftMaxHp - _sandcraftHp;
        _sandcraftHp = _sandcraftMaxHp;
        return true;
    }

    /// <summary>
    /// Computes Sandcraft total weight and engine output (<c>SCUS_972.03 0x00294600</c>), optionally previewing
    /// equipping <paramref name="candidatePartId"/> in place of its category's current part.
    /// </summary>
    public (int TotalWeight, int EngineOutput, bool Overweight) ComputeSandcraftLoad(Wild3Executable executable, int candidatePartId = -1)
    {
        if (executable is null || executable.SandcraftParts.Count < Wild3Executable.SandcraftPartCount)
            return (0, 0, false);
        int cannon = EquippedSandcraftCannon;
        int harpoon = EquippedSandcraftHarpoon;
        int frame = EquippedSandcraftFrame;
        int engine = EquippedSandcraftEngine;
        if (candidatePartId is >= 0 and < 32)
        {
            switch ((Wild3SandcraftCategory)(candidatePartId >> 3))
            {
                case Wild3SandcraftCategory.MainCannon: cannon = candidatePartId; break;
                case Wild3SandcraftCategory.Harpoon: harpoon = candidatePartId; break;
                case Wild3SandcraftCategory.ArmorFrame: frame = candidatePartId; break;
                case Wild3SandcraftCategory.Engine: engine = candidatePartId; break;
            }
        }
        int totalWeight = executable.SandcraftParts[cannon].Weight
            + executable.SandcraftParts[harpoon].Weight
            + executable.SandcraftParts[frame].Weight
            + executable.SandcraftParts[engine].Weight;
        int engineOutput = executable.SandcraftParts[cannon].EngineOutput
            + executable.SandcraftParts[harpoon].EngineOutput
            + executable.SandcraftParts[frame].EngineOutput
            + executable.SandcraftParts[engine].EngineOutput;
        return (totalWeight, engineOutput, totalWeight > engineOutput);
    }

    /// <summary>
    /// Retail Sandcraft overweight HP penalty (<c>SCUS_972.03 0x0012EFF0..0x0012F02C</c>):
    /// <c>max(0, TotalWeight - EngineOutput) * 10</c>.
    /// </summary>
    public int SandcraftOverweightHpPenalty(Wild3Executable executable)
    {
        (int totalWeight, int engineOutput, bool overweight) = ComputeSandcraftLoad(executable);
        return overweight ? (totalWeight - engineOutput) * 10 : 0;
    }

    /// <summary>
    /// Returns the maximum purchasable quantity of Sandcraft part <paramref name="partId"/> (<c>0..39</c>) at the
    /// Sandcraft Dock (<c>SCUS_972.03 0x00295410..0x00295484</c>): <c>0..1</c> for unique parts (<c>0..31</c>) and
    /// <c>0..min(99 - owned, fossils / cost)</c> for stackable Elemental Shells (<c>32..39</c>).
    /// </summary>
    public int MaxBuyableSandcraftPartQuantity(Wild3Executable executable, int partId)
    {
        if (executable is null || partId < 0 || partId >= executable.SandcraftParts.Count) return 0;
        int cost = Math.Max(0, (int)executable.SandcraftParts[partId].DragonFossilCost);
        int held = GetItemCount(Wild3ItemIds.DragonFossil);
        int affordable = cost > 0 ? held / cost : 99;
        if (affordable <= 0) return 0;
        if (partId < 32)
        {
            if (_sandcraftOwnedParts[partId] > 0
                || EquippedSandcraftCannon == partId
                || EquippedSandcraftHarpoon == partId
                || EquippedSandcraftFrame == partId
                || EquippedSandcraftEngine == partId)
                return 0;
            return 1;
        }
        int room = Math.Max(0, 99 - _sandcraftOwnedParts[partId]);
        return Math.Min(room, affordable);
    }

    /// <summary>
    /// Buys <paramref name="quantity"/> copies of retail Sandcraft part <paramref name="partId"/> (0..39) at the Jolly Roger /
    /// Sandcraft Dock shop using Dragon Fossils (item <c>#139</c>, <c>SCUS_972.03 0x002947B0..0x00294920</c>,
    /// <c>0x00295410..0x002956BC</c>). Unique parts (0..31) cap at quantity 1 and cannot be purchased if already owned or
    /// equipped; Elemental Shells (32..39) support bulk research up to stock 99. Returns fossils spent, or 0 if rejected.
    /// </summary>
    public int BuySandcraftPart(Wild3Executable executable, int partId, int quantity = 1)
    {
        if (executable is null || partId < 0 || partId >= executable.SandcraftParts.Count || quantity <= 0) return 0;
        int maxQty = MaxBuyableSandcraftPartQuantity(executable, partId);
        if (quantity > maxQty) return 0;
        int cost = Math.Max(0, (int)executable.SandcraftParts[partId].DragonFossilCost);
        int totalCost = cost * quantity;
        int held = GetItemCount(Wild3ItemIds.DragonFossil);
        if (held < totalCost) return 0;
        if (totalCost > 0) SetItemCount(Wild3ItemIds.DragonFossil, held - totalCost);
        _sandcraftOwnedParts[partId] = (byte)Math.Min(99, _sandcraftOwnedParts[partId] + quantity);
        return totalCost > 0 ? totalCost : quantity;
    }

    /// <summary>
    /// Sells <paramref name="quantity"/> copies of an owned retail Sandcraft part (<paramref name="partId"/> <c>0..39</c>)
    /// at the Sandcraft Dock (<c>SCUS_972.03 0x00294940..0x00294A68</c>, <c>0x002956D0..0x00295730</c>):
    /// pays <c>(DragonFossilCost / 2) * quantity</c> Gella, blocks selling currently equipped unique parts (<c>0..31</c>),
    /// and blocks sales that would reach <c>10,000,000</c> Gella (<c>0x989680</c>). Returns Gella gained, or <c>0</c> if rejected.
    /// </summary>
    public int SellSandcraftPart(Wild3Executable executable, int partId, int quantity = 1)
    {
        if (executable is null || partId < 0 || partId >= executable.SandcraftParts.Count || quantity <= 0)
            return 0;
        int owned = _sandcraftOwnedParts[partId];
        if (owned < quantity) return 0;
        if (partId < 32
            && (EquippedSandcraftCannon == partId
                || EquippedSandcraftHarpoon == partId
                || EquippedSandcraftFrame == partId
                || EquippedSandcraftEngine == partId))
            return 0;
        int unitGella = Math.Max(0, (int)executable.SandcraftParts[partId].DragonFossilCost / 2);
        long totalGain = (long)unitGella * quantity;
        if (Gella + totalGain >= 10_000_000L) return 0;
        _sandcraftOwnedParts[partId] = (byte)(owned - quantity);
        if (totalGain > 0) AddGella((int)totalGain);
        return (int)totalGain;
    }

    /// <summary>
    /// Equips an owned retail Sandcraft part (<paramref name="partId"/> 0..31) into its category slot and refreshes
    /// cached battle stats (<c>SCUS_972.03 0x00294600</c>, <c>0x0018DB30</c>).
    /// </summary>
    public bool EquipSandcraftPart(Wild3Executable executable, int partId, bool rejectOverweight = false)
    {
        if (executable is null || partId < 0 || partId >= 32) return false;
        if (_sandcraftOwnedParts[partId] == 0) return false;
        if (rejectOverweight && ComputeSandcraftLoad(executable, partId).Overweight) return false;
        switch ((Wild3SandcraftCategory)(partId >> 3))
        {
            case Wild3SandcraftCategory.MainCannon: EquippedSandcraftCannon = partId; break;
            case Wild3SandcraftCategory.Harpoon: EquippedSandcraftHarpoon = partId; break;
            case Wild3SandcraftCategory.ArmorFrame: EquippedSandcraftFrame = partId; break;
            case Wild3SandcraftCategory.Engine: EquippedSandcraftEngine = partId; break;
            default: return false;
        }
        SyncSandcraftPartStats(executable);
        return true;
    }

    /// <summary>Selected Sandcraft Elemental Shell index (<c>0..7</c> = Fire, Ice, Earth, Wind, Water, Thunder, Light, Dark; <c>0x002E35E4..0x002E3600</c>).</summary>
    public int SelectedSandcraftShellIndex { get; private set; }

    /// <summary>Maps retail Sandcraft Elemental Shell index (<c>0..7</c> = Fire..Dark) to <see cref="Wild3Element"/>.</summary>
    public static Wild3Element SandcraftShellElement(int elementIndex) => elementIndex switch
    {
        0 => Wild3Element.Fire,
        1 => Wild3Element.Ice,
        2 => Wild3Element.Earth,
        3 => Wild3Element.Wind,
        4 => Wild3Element.Water,
        5 => Wild3Element.Thunder,
        6 => Wild3Element.Light,
        7 => Wild3Element.Dark,
        _ => Wild3Element.None,
    };

    /// <summary>Returns the owned quantity of Sandcraft Elemental Shell <paramref name="elementIndex"/> (<c>0..7</c>, parts <c>32..39</c>).</summary>
    public int GetSandcraftShellCount(int elementIndex) =>
        elementIndex is >= 0 and < 8 ? _sandcraftOwnedParts[32 + elementIndex] : 0;

    /// <summary>True when at least one Sandcraft Elemental Shell (<c>32..39</c>) is in inventory.</summary>
    public bool HasAnySandcraftShell => FirstOwnedSandcraftShellIndex() >= 0;

    /// <summary>Returns the first owned Elemental Shell index (<c>0..7</c>), or <c>-1</c> if none are owned.</summary>
    public int FirstOwnedSandcraftShellIndex()
    {
        for (int i = 0; i < 8; i++)
            if (_sandcraftOwnedParts[32 + i] > 0) return i;
        return -1;
    }

    /// <summary>Selects active Sandcraft Elemental Shell index (<c>0..7</c>) for Gunner's <c>Prepare elemental ammo</c>.</summary>
    public bool SelectSandcraftShell(int elementIndex)
    {
        if (elementIndex is < 0 or >= 8) return false;
        SelectedSandcraftShellIndex = elementIndex;
        return true;
    }

    /// <summary>Adds <paramref name="count"/> shells to Sandcraft Elemental Shell <paramref name="elementIndex"/> (<c>0..7</c>, capped at 99).</summary>
    public void GrantSandcraftShell(int elementIndex, int count)
    {
        if (elementIndex is < 0 or >= 8 || count <= 0) return;
        int partId = 32 + elementIndex;
        _sandcraftOwnedParts[partId] = (byte)Math.Min(99, _sandcraftOwnedParts[partId] + count);
    }

    /// <summary>Consumes one Sandcraft Elemental Shell (<paramref name="elementIndex"/> 0..7 = Fire..Dark, parts 32..39).</summary>
    public bool TryConsumeSandcraftShell(int elementIndex)
    {
        int partId = 32 + elementIndex;
        if (elementIndex < 0 || elementIndex >= 8 || _sandcraftOwnedParts[partId] == 0) return false;
        _sandcraftOwnedParts[partId]--;
        return true;
    }

    /// <summary>
    /// Computes retail Sandcraft battle stat bonuses for Drifter slot <paramref name="drifterSlot"/>
    /// (<c>SCUS_972.03 0x0018DB30</c>): slot 0 = Main Cannon (SHT/HIT), slot 1 = Harpoon (SHT/HIT),
    /// slot 2 = Armor Frame (DEF/MGR), slot 3 = none.
    /// </summary>
    public (int Sht, int Hit, int Def, int Mgr) ComputeSandcraftBattleBonus(int drifterSlot) => drifterSlot switch
    {
        0 => (SandcraftCannonSht, SandcraftCannonHit, 0, 0),
        1 => (SandcraftHarpoonSht, SandcraftHarpoonHit, 0, 0),
        2 => (0, 0, SandcraftFrameDef, SandcraftFrameMgr),
        _ => (0, 0, 0, 0),
    };

    /// <summary>
    /// Retail game flag unlocking Guardian Medium stat/+HP% bonuses and Camp Personal Skill / Gear Equip menus
    /// (<c>SCUS_972.03 0x0018D630</c>, <c>0x0018DDFC</c>, <c>0x0022B338</c>, <c>0x0022C54C</c>; set by Baskar Colony <c>t02.bin 0x2458FF</c>).
    /// </summary>
    public const int RetailMediumPowerUnlockedFlag = 1506;

    /// <summary>
    /// True when Guardian Medium stat/+HP% bonuses and Camp Personal Skill / Gear sub-menus are unlocked
    /// (<c>Flag[1506] != 0</c>, <c>SCUS_972.03 0x0018D630 / 0x0018DDFC / 0x0022B338</c>).
    /// Small synthetic test worlds with <see cref="ValueCount"/> &lt;= 1506 treat Medium powers as unlocked.
    /// </summary>
    public bool IsMediumPowerUnlocked =>
        RetailMediumPowerUnlockedFlag >= _values.Length || _values[RetailMediumPowerUnlockedFlag] != 0;

    /// <summary>
    /// Exact 20-entry retail Lombardia combat stat table from <c>SCUS_972.03 0x002E8DA8</c>
    /// (<c>0x0018DD08..0x0018DD4C</c>, indexed by <c>EffectiveMigrantLevel - 1</c>): replaces DEF, MGR, and RFX in Lombardia battles.
    /// </summary>
    public static readonly (int Dfp, int Mgr, int Rfx)[] RetailLombardiaMigrantStatTable =
    [
        (302, 266, 326), (310, 272, 332), (314, 278, 340), (322, 284, 346), (328, 292, 354),
        (334, 298, 362), (342, 304, 370), (350, 310, 376), (356, 316, 384), (362, 322, 390),
        (370, 328, 398), (378, 334, 406), (384, 340, 414), (390, 346, 422), (398, 352, 428),
        (404, 358, 436), (410, 364, 442), (418, 370, 450), (424, 376, 458), (432, 382, 466),
    ];

    /// <summary>Resolves retail Lombardia battle DEF/MGR/RFX (<c>SCUS_972.03 0x0018DC50 / 0x002E8DA8</c>) for <paramref name="effectiveMigrantLevel"/> (1..20).</summary>
    public static (int Dfp, int Mgr, int Rfx) ResolveRetailLombardiaCombatStats(int effectiveMigrantLevel)
    {
        int idx = Math.Clamp(effectiveMigrantLevel, 1, RetailLombardiaMigrantStatTable.Length) - 1;
        return RetailLombardiaMigrantStatTable[idx];
    }

    /// <summary>First retail game flag marking a Guardian Medium awakened to Gold (<c>SCUS_972.03 0x0029D7F4..0x0029D808</c> &amp; <c>0x0018D624</c>: flags <c>1976..1983</c>).</summary>
    public const int GoldenMediumFlagBase = 1976;

    /// <summary>Number of Guardian Mediums eligible for Guardian Lord Vitalize (<c>0..7</c>).</summary>
    public const int GoldenMediumCount = 8;

    /// <summary>Retail unlock flags for Gunner's Heaven Journeyman (<c>0x0029DCD8</c>) and Master (<c>0x0029DD48</c>) leagues.</summary>
    public const int GunnerJourneymanUnlockFlag = 608;
    public const int GunnerMasterUnlockFlag = 606;

    /// <summary>Retail battle lifecycle flags &amp; Event VM result registers (<c>SCUS_972.03 0x1769A4, 0x232E10..0x233CD4, 0x244320</c>).</summary>
    public const int BattleStartedFlag = 2043;
    public const int BattleEndedFlag = 2045;
    /// <summary>Retail post-battle flag set on every return from battle (<c>SCUS_972.03 0x0028C074</c>) and cleared on top-level <c>OpReturn</c>/<c>OpExit</c> (<c>0x0017307C</c>/<c>0x001731E4</c>).</summary>
    public const int BattleReturnedFlag = 2008;
    /// <summary>Retail post-battle flag set when returning from a non-Victory battle (<c>SCUS_972.03 0x0028C08C</c>) and cleared on top-level <c>OpReturn</c>/<c>OpExit</c> (<c>0x00173084</c>/<c>0x00173204</c>).</summary>
    public const int BattleEscapedOrLostFlag = 2009;
    public const int GunnerArenaActiveFlag = 645;
    /// <summary>Retail flag (<c>Flag[659]</c> / <c>0x293</c>, <c>SCUS_972.03 0x001F7370</c>) enabling dungeon Black Box (<c>F#150</c>) encounter injection.</summary>
    public const int BlackBoxEnabledFlag = 659;
    /// <summary>Retail script register <c>V[106]</c> (<c>SCUS_972.03 0x0066B418</c>) counting Black Box encounters/defeats (<c>0..99</c>).</summary>
    public const int BlackBoxEncountersRegister = 106;
    /// <summary>Retail script register <c>V[107]</c> (<c>SCUS_972.03 0x0066B41C</c>) storing <see cref="StageModule"/> (<c>0x00664894</c>) where Black Box was last encountered (<c>0x001B6FC0</c>).</summary>
    public const int BlackBoxLastStageRegister = 107;
    /// <summary>Legacy alias for <see cref="BlackBoxLastStageRegister"/> (<c>V[107]</c>).</summary>
    public const int BlackBoxLastLevelRegister = BlackBoxLastStageRegister;
    /// <summary>Retail no-save event lockout flag (<c>SCUS_972.03 0x0018C994</c>: Flag <c>2022</c> / <c>0x7E6</c> disables <c>#24/#25</c> save coins).</summary>
    public const int NoSaveEventFlag = 2022;
    /// <summary>Retail no-save zone lockout flag (<c>SCUS_972.03 0x0018C9B0</c>: Flag <c>1962</c> / <c>0x7AA</c> disables <c>#24/#25</c> save coins).</summary>
    public const int NoSaveZoneFlag = 1962;
    /// <summary>Retail Black Box dungeon encounter formation ID (<c>0x96 = 150</c>, <c>SCUS_972.03 0x001F73C0</c>).</summary>
    public const int BlackBoxFormationId = 150;
    /// <summary>Retail EX File Save Count register (<c>V[39]</c>, <c>0x66B30C</c>, incremented up to 999 at <c>SCUS_972.03 0x0028AE90..0x0028AEAC</c>).</summary>
    public const int SaveCountRegister = 39;
    /// <summary>Retail EX File Continue Count register (<c>V[40]</c>, <c>0x66B310</c>, incremented up to 999 on Gimel Coin Retry at <c>SCUS_972.03 0x00232E84..0x00232EA0</c>).</summary>
    public const int ContinueCountRegister = 40;
    /// <summary>Compatibility alias for <see cref="ContinueCountRegister"/> (<c>V[40]</c>, <c>0x66B310</c>).</summary>
    public const int BattleCountRegister = ContinueCountRegister;
    public const int BattleTurnsRegister = 101;
    public const int BattleResultRegister = 108;
    public const int BattleResetRegister = 109;
    /// <summary>Retail Victory BGM register (<c>V[109]</c>, <c>SCUS_972.03 0x0066B424</c>): <c>254</c>=keep current BGM, <c>255</c>=silent stop, else track 28.</summary>
    public const int VictoryBgmRegister = BattleResetRegister;
    /// <summary>Retail Stage/Field BGM command register (<c>V[110]</c>, <c>SCUS_972.03 0x0066B428</c>).</summary>
    public const int StageBgmRegister = 110;
    /// <summary>Retail Battle BGM override register (<c>V[111]</c>, <c>SCUS_972.03 0x0066B42C</c>): <c>0</c>=default, <c>255</c>=keep stage BGM, else track ID.</summary>
    public const int BattleBgmRegister = 111;
    /// <summary>Retail flag (<c>Flag[2036]</c>, <c>SCUS_972.03 0x00164B38</c>) suppressing automatic stage BGM restore after battle.</summary>
    public const int StageBgmRestoreSuppressFlag = 2036;
    /// <summary>Retail Overworld world-state flags (<c>Flag[128]</c> / <c>Flag[2474]</c>, <c>SCUS_972.03 0x001397A0..0x0013A750</c>) gating Overworld transport BGM.</summary>
    public const int OverworldLateStateBgmFlag = 128;
    public const int OverworldBgmOverrideFlag = 2474;
    /// <summary>Base game flag for unlocked EX File Music Box tracks (<c>Flag[3968 + trackId]</c>, <c>SCUS_972.03 0x001A0600</c>).</summary>
    public const int MusicBoxUnlockFlagBase = Wild3BgmArchive.MusicBoxUnlockFlagBase;

    /// <summary>Retail Gunner's Heaven Arena boss-BGM / Gimel Coin retry flag (<c>Flag[1947]</c> / <c>0x79B</c>, <c>SCUS_972.03 0x001657DC</c> / <c>0x0018A064</c>).</summary>
    public const int GunnerArenaBossBgmFlag = 1947;
    /// <summary>Retail Game Over / post-defeat continue counter register (<c>V[41]</c>, <c>0x66B314</c>, capped at 999 at <c>SCUS_972.03 0x0028C190..0x0028C1B0</c>).</summary>
    public const int GameOverCountRegister = 41;
    /// <summary>Retail Baskar Colony discovery flag set on New Game (<c>0x0015FA04</c>) and save load (<c>0x0028C144</c>).</summary>
    public const int BaskarDiscoveredFlag = 3601;
    /// <summary>Retail New Game initialization flag (<c>Flag[3975]</c>, set alongside <c>Flag[3601]</c> at <c>SCUS_972.03 0x0015F9F8..0x0015FA04</c>).</summary>
    public const int NewGameInitFlag = 3975;

    /// <summary>
    /// Applies retail New Game flag initialization (<c>SCUS_972.03 0x0015F9F8..0x0015FA04</c>): sets
    /// <c>Flag[3975] = 1</c> and <c>Flag[3601] = 1</c> (Baskar Colony discovered).
    /// </summary>
    public void ApplyRetailNewGameInit()
    {
        SetFlagSafe(NewGameInitFlag, 1);
        SetFlagSafe(BaskarDiscoveredFlag, 1);
    }

    /// <summary>
    /// Selects the retail chapter-aware Opening anime movie register <c>V[0]</c> (<c>82..93</c>: <c>OPEN01/02/03/05/07/09/10/12.PSS</c>)
    /// matching <c>SCUS_972.03 0x0028D510..0x0028D608</c> (checks <c>Flag[124]</c>, <c>Flag[118]</c>, <c>Flag[91]</c>,
    /// <c>Flag[108]</c>, <c>Flag[105]</c> with 1/16 <c>rand() % 16 == 7</c> rare variant in Chapters 3 &amp; 4).
    /// </summary>
    public static int SelectRetailOpeningMovieId(Func<int, int> getFlag, Random? rng = null)
    {
        int roll = rng is not null ? rng.Next(16) : 0;
        if (getFlag(124) != 0) return roll == 7 ? 93 : 91; // OPEN12 (1/16) : OPEN10
        if (getFlag(118) != 0) return roll == 7 ? 90 : 88; // OPEN09 (1/16) : OPEN07
        if (getFlag(91) != 0) return 86;                   // OPEN05
        if (getFlag(108) != 0) return 84;                  // OPEN03
        if (getFlag(105) != 0) return 83;                  // OPEN02
        return 82;                                         // OPEN01
    }

    /// <summary>Instance overload of <see cref="SelectRetailOpeningMovieId(Func{int, int}, Random?)"/> reading this world's story flags.</summary>
    public int SelectRetailOpeningMovieId(Random? rng = null) =>
        SelectRetailOpeningMovieId(id => id >= 0 && id < _values.Length ? _values[id] : 0, rng);

    /// <summary>
    /// Selects the retail chapter-aware "To Be Continued" ending movie register <c>V[0]</c> (<c>94..97</c>: <c>STOP01..STOP04.PSS</c>)
    /// matching <c>SCUS_972.03 0x0028D610..0x0028D700</c> (called by Global Hook <c>2114</c> at <c>0x001B420C</c>).
    /// </summary>
    public static int SelectRetailEndingMovieId(Func<int, int> getFlag, Random? rng = null)
    {
        int roll = rng is not null ? rng.Next(16) : 0;
        if (getFlag(124) != 0) return roll == 7 ? 97 : 96; // STOP04 (1/16) : STOP03
        if (getFlag(118) != 0) return roll == 7 ? 97 : 95; // STOP04 (1/16) : STOP02
        if (getFlag(91) != 0) return 94;                   // STOP01
        if (getFlag(108) != 0) return 94;                  // STOP01
        if (getFlag(105) != 0) return 94;                  // STOP01
        return 95;                                         // STOP02
    }

    /// <summary>Instance overload of <see cref="SelectRetailEndingMovieId(Func{int, int}, Random?)"/> reading this world's story flags.</summary>
    public int SelectRetailEndingMovieId(Random? rng = null) =>
        SelectRetailEndingMovieId(id => id >= 0 && id < _values.Length ? _values[id] : 0, rng);
    /// <summary>Retail quest flag that removes <c>#146 Corpse Ring</c> on save load (<c>Flag[637]</c>, <c>SCUS_972.03 0x0028C14C..0x0028C160</c>).</summary>
    public const int CorpseRingClearedFlag = 637;

    /// <summary>True while a Gunner's Heaven Arena match is active (<c>Flag[645] != 0</c>, <c>SCUS_972.03 0x00232E14</c>).</summary>
    public bool IsGunnerArenaActive =>
        GunnerArenaActiveFlag < _values.Length && _values[GunnerArenaActiveFlag] != 0;

    /// <summary>
    /// True when Gunner's Heaven formation <paramref name="formationId"/> is a non-final league bout whose party HP/FP/Bullets/Status
    /// carry over to the next bout (<c>SCUS_972.03 0x00153748</c> &amp; <c>0x00276F78..0x00276FCC</c>: <c>158..172</c> excluding
    /// league final bosses <c>160</c> Novice, <c>163</c> Journeyman, and <c>168</c> Master).
    /// </summary>
    public static bool IsGunnerArenaCarryoverFormation(int formationId) =>
        formationId is >= 158 and < 173 and not (160 or 163 or 168);

    /// <summary>
    /// Retail dungeon random-encounter suppression (<c>SCUS_972.03 0x001F71C4..0x001F71EC</c>):
    /// returns true when late-game world state <c>Flag[128] != 0</c> and <c>Flag[2474] == 0</c>.
    /// </summary>
    public bool AreDungeonEncountersSuppressed =>
        OverworldLateStateBgmFlag < _values.Length && _values[OverworldLateStateBgmFlag] != 0
        && !(OverworldBgmOverrideFlag < _values.Length && _values[OverworldBgmOverrideFlag] != 0);

    /// <summary>
    /// Retail dungeon encounter tier/group selector (<c>SCUS_972.03 0x001F7100..0x001F718C</c>):
    /// stage module <c>45</c> uses group <c>1</c> when <c>Party.Count == 1</c> (solo) else <c>0</c>;
    /// stage module <c>52</c> (The Abyss <c>d40.bin</c>) partitions floors into <c>1..10 -> 0</c>,
    /// <c>11..30 -> 1</c>, <c>31..60 -> 2</c>, and <c>61..100 -> 3</c>.
    /// </summary>
    public int ResolveDungeonEncounterGroupIndex(int stageModule, int abyssFloor = -1)
    {
        if (stageModule == 45)
            return ActivePartySlotCount == 1 ? 1 : 0;
        if (stageModule == 52)
        {
            int floor = abyssFloor >= 1
                ? abyssFloor
                : (21 < ScriptRegisters.Count && ScriptRegisters[21] > 0 ? ScriptRegisters[21] : Math.Clamp(AbyssFloorsCleared + 1, 1, 100));
            return floor < 11 ? 0 : (floor < 31 ? 1 : (floor < 61 ? 2 : 3));
        }
        return 0;
    }

    /// <summary>
    /// Returns true when retail dungeon encounter selection should append Black Box (<c>F#150</c>, <c>0x96</c>) to the active dungeon pool
    /// (<c>SCUS_972.03 0x001F7370..0x001F73DC</c>): <c>Flag[659] != 0</c>, <c>V[106] &lt; 99</c>, and <c>V[107] != StageModule</c> (<c>0x00664894</c>).
    /// </summary>
    public bool ShouldInjectBlackBoxEncounter() =>
        BlackBoxEnabledFlag < _values.Length && _values[BlackBoxEnabledFlag] != 0
        && BlackBoxEncountersRegister < ScriptRegisters.Count && ScriptRegisters[BlackBoxEncountersRegister] < 99
        && BlackBoxLastStageRegister < ScriptRegisters.Count
        && ScriptRegisters[BlackBoxLastStageRegister] != StageModule;

    /// <summary>Records <c>V[107] = StageModule</c> (<c>0x00664894</c>) upon encountering Black Box (<c>SCUS_972.03 0x001B6FC0..0x001B6FD4</c>).</summary>
    public void RecordBlackBoxEncounterStage()
    {
        if (BlackBoxLastStageRegister < ScriptRegisters.Count)
            ScriptRegisters[BlackBoxLastStageRegister] = StageModule;
    }

    /// <summary>Legacy alias for <see cref="RecordBlackBoxEncounterStage"/> (<c>SCUS_972.03 0x001B6FC0..0x001B6FD4</c>).</summary>
    public void RecordBlackBoxEncounterLevel() => RecordBlackBoxEncounterStage();

    /// <summary>
    /// Increments retail Save Count (<c>SCUS_972.03 0x0028AE90..0x0028AEAC</c>) up to 999 and syncs <c>V[39]</c> (<see cref="SaveCountRegister"/>).
    /// </summary>
    public void RecordRetailSave()
    {
        if (SaveCount < 999) SaveCount++;
        if (SaveCountRegister < ScriptRegisters.Count)
            ScriptRegisters[SaveCountRegister] = Math.Min(999, SaveCount);
    }

    /// <summary>
    /// Increments retail Gimel Coin Continue Count (<c>SCUS_972.03 0x00232E84..0x00232EA0</c>) up to 999 and syncs <c>V[40]</c> (<see cref="ContinueCountRegister"/>).
    /// </summary>
    public void RecordRetailContinue()
    {
        if (ContinueCount < 999) ContinueCount++;
        if (ContinueCountRegister < ScriptRegisters.Count)
            ScriptRegisters[ContinueCountRegister] = Math.Min(999, ContinueCount);
    }

    /// <summary>
    /// Writes the retail battle-end contract to game flags and script registers (<c>SCUS_972.03 0x233520..0x233558</c>,
    /// <c>0x232E24</c>, <c>0x233CD4</c>, <c>0x244320</c>, <c>0x28C070</c>): <c>Flag[2045]=1</c>,
    /// <c>V[108]=99</c> on Victory else <c>1</c>, <c>V[101]=turnsElapsed</c>, <c>V[109]=0</c>, <c>V[111]=0</c>.
    /// Note: <c>V[40]</c> (<see cref="ContinueCountRegister"/>) is exclusively incremented by Gimel Coin Continue (<c>0x00232E84</c>).
    /// </summary>
    public void ApplyRetailBattleOutcome(Wild3BattleOutcome outcome, int turnsElapsed, Random? rng = null)
    {
        if (BattleEndedFlag < _values.Length) _values[BattleEndedFlag] = 1;
        // SCUS_972.03 0x0028C070..0x0028C098: set Flag[2008]=1 on every battle return, Flag[2009]=1 on non-Victory,
        // and invoke Mode-0 post-battle Luck shift (0x18C710(0)).
        if (BattleReturnedFlag < _values.Length) _values[BattleReturnedFlag] = 1;
        if (outcome != Wild3BattleOutcome.Victory && BattleEscapedOrLostFlag < _values.Length)
            _values[BattleEscapedOrLostFlag] = 1;
        if (BattleResultRegister < ScriptRegisters.Count)
            ScriptRegisters[BattleResultRegister] = outcome == Wild3BattleOutcome.Victory ? 99 : 1;
        if (BattleResetRegister < ScriptRegisters.Count)
            ScriptRegisters[BattleResetRegister] = 0;
        if (BattleTurnsRegister < ScriptRegisters.Count)
            ScriptRegisters[BattleTurnsRegister] = Math.Max(0, turnsElapsed);
        // SCUS_972.03 0x00116FD8..0x00116FDC: clear V[111] battle BGM override on battle exit so it never leaks to the next encounter.
        if (BattleBgmRegister < ScriptRegisters.Count)
            ScriptRegisters[BattleBgmRegister] = 0;
        RerollPartyLuck(mode: 0, rng: rng);
    }

    /// <summary>
    /// Clears retail countdown state on true Game Over (<c>SCUS_972.03 0x0018A074..0x0018A088</c>):
    /// clears <c>Flag[2022] = 0</c> (<see cref="NoSaveEventFlag"/>) and <c>V[101] = 0</c> (<see cref="BattleTurnsRegister"/>).
    /// </summary>
    public void ClearRetailCountdownOnGameOver()
    {
        if (NoSaveEventFlag < _values.Length) _values[NoSaveEventFlag] = 0;
        if (BattleTurnsRegister < ScriptRegisters.Count) ScriptRegisters[BattleTurnsRegister] = 0;
    }

    /// <summary>
    /// Applies retail True Game Over state (<c>SCUS_972.03 0x0018A074..0x0018A088</c> &amp; <c>0x0028C190..0x0028C1B0</c>):
    /// clears <c>Flag[2022]</c> &amp; <c>V[101]</c>, increments <see cref="GameOverCount"/> up to 999, and syncs <c>V[41]</c>.
    /// </summary>
    public void ApplyRetailGameOver()
    {
        ClearRetailCountdownOnGameOver();
        if (GameOverCount < 999) GameOverCount++;
        if (GameOverCountRegister < ScriptRegisters.Count)
            ScriptRegisters[GameOverCountRegister] = Math.Min(999, GameOverCount);
    }

    /// <summary>
    /// Applies retail post-load cleanup (<c>SCUS_972.03 0x0028C144..0x0028C1B0</c>): sets <c>Flag[3601] = 1</c>,
    /// removes 1 copy of <c>#146 Corpse Ring</c> when <c>Flag[637] != 0</c>, and increments <see cref="GameOverCount"/> /
    /// <c>V[41]</c> up to 999 when continuing from Game Over (<c>isContinueAfterGameOver</c>).
    /// </summary>
    public void ApplyRetailLoadGameCleanup(bool isContinueAfterGameOver = false)
    {
        if (BaskarDiscoveredFlag < _values.Length) _values[BaskarDiscoveredFlag] = 1;
        if (CorpseRingClearedFlag < _values.Length && _values[CorpseRingClearedFlag] != 0)
        {
            int rings = GetItemCount(Wild3ItemIds.CorpseRing);
            if (rings > 0) SetItemCount(Wild3ItemIds.CorpseRing, rings - 1);
        }
        if (isContinueAfterGameOver)
        {
            if (GameOverCount < 999) GameOverCount++;
            if (GameOverCountRegister < ScriptRegisters.Count)
                ScriptRegisters[GameOverCountRegister] = Math.Min(999, GameOverCount);
        }
    }

    /// <summary>Records track <paramref name="trackId"/> as heard in the retail EX File Music Box (<c>Flag[3968 + trackId] = 1</c>).</summary>
    public void UnlockMusicBoxTrack(int trackId)
    {
        if (trackId < 0 || trackId >= Wild3BgmArchive.TrackCount) return;
        int flag = MusicBoxUnlockFlagBase + trackId;
        if (flag >= 0 && flag < _values.Length) _values[flag] = 1;
    }

    /// <summary>True when track <paramref name="trackId"/> has been heard and unlocked in the retail EX File Music Box (<c>Flag[3968 + trackId] != 0</c>).</summary>
    public bool IsMusicBoxTrackUnlocked(int trackId)
    {
        if (trackId < 0 || trackId >= Wild3BgmArchive.TrackCount) return false;
        int flag = MusicBoxUnlockFlagBase + trackId;
        return flag >= 0 && flag < _values.Length && _values[flag] != 0;
    }

    /// <summary>
    /// Resolves the retail Filgaia Overworld BGM for <paramref name="transport"/> (<c>SCUS_972.03 0x00139790..0x0013A750</c>),
    /// returning <c>-1</c> when suppressed by late-game world state (<c>Flag[128] != 0 &amp;&amp; Flag[2474] == 0</c>).
    /// </summary>
    public int ResolveOverworldBgm(Wild3Transport transport)
    {
        bool lateWorld = OverworldLateStateBgmFlag < _values.Length && _values[OverworldLateStateBgmFlag] != 0;
        bool overrideAllowed = OverworldBgmOverrideFlag < _values.Length && _values[OverworldBgmOverrideFlag] != 0;
        if (lateWorld && !overrideAllowed) return -1;
        return transport switch
        {
            Wild3Transport.Horse => Wild3BgmArchive.OverworldHorseTrack,
            Wild3Transport.Sandcraft => Wild3BgmArchive.OverworldSandcraftTrack,
            Wild3Transport.Lombardia => Wild3BgmArchive.OverworldLombardiaTrack,
            _ => Wild3BgmArchive.OverworldFootTrack,
        };
    }

    /// <summary>
    /// Resolves the retail battle BGM track (<c>SCUS_972.03 0x00165740..0x00165868</c>): honors <c>V[111]</c> overrides
    /// (<c>255</c> preserves the currently playing stage BGM and returns <c>-1</c>), then Lombardia (<c>0x10</c> -&gt; Track <c>75</c>
    /// <c>BATTLE_07</c>), Boss / Gunner's Heaven (<c>83</c>), Ambush / Surrounded (<c>84</c>), and Normal (<c>85</c>).
    /// Sandcraft (<c>0x08</c>) has no hardcoded override at <c>0x001657A0</c> and falls through to Boss (<c>83</c>) / Normal (<c>85</c>) unless <c>V[111]</c> overrides.
    /// </summary>
    public int ResolveBattleBgm(Wild3Battle battle, int currentPlayingTrack = -1)
    {
        int overrideVal = BattleBgmRegister < ScriptRegisters.Count ? ScriptRegisters[BattleBgmRegister] : 0;
        if (overrideVal != 0)
        {
            int low = overrideVal & 0xFF;
            if (low == 255)
            {
                ScriptRegisters[BattleBgmRegister] = currentPlayingTrack >= 0 ? currentPlayingTrack : 255;
                return -1;
            }
            if (low > 0 && low < Wild3BgmArchive.TrackCount) return low;
        }
        if (battle.IsLombardiaBattle) return Wild3BgmArchive.LombardiaBattleTrack;
        if (battle.IsBossBattle) return Wild3BgmArchive.BossBattleTrack;
        // SCUS_972.03 0x001657CC..0x00165868: in Gunner's Heaven (Flag[645]), keep current arena BGM (-1) unless Flag[1947] requests Track 83 (and clears Flag[1947]).
        if (IsGunnerArenaActive)
        {
            bool bossBgm = GunnerArenaBossBgmFlag < _values.Length && _values[GunnerArenaBossBgmFlag] != 0;
            if (!bossBgm) return -1;
            _values[GunnerArenaBossBgmFlag] = 0;
            return Wild3BgmArchive.BossBattleTrack;
        }
        // SCUS_972.03 0x00165820..0x00165858: both Ambush (2) and Surrounded (3) play Track 84 (AmbushBattleTrack); Normal (0) and Preemptive (1) play Track 85.
        if (battle.Initiative is Wild3EncounterInitiative.Ambush or Wild3EncounterInitiative.Surrounded)
            return Wild3BgmArchive.AmbushBattleTrack;
        return Wild3BgmArchive.NormalBattleTrack;
    }

    /// <summary>
    /// Resolves the retail victory BGM action (<c>SCUS_972.03 0x00234628..0x00234664</c>):
    /// returns <c>-2</c> when <c>V[109] == 254</c> (keep battle BGM playing), <c>-1</c> when <c>V[109] == 255</c>
    /// (stop battle BGM silently), or <see cref="Wild3BgmArchive.VictoryTrack"/> (<c>28</c>).
    /// </summary>
    public int ResolveVictoryBgm()
    {
        int v109 = VictoryBgmRegister < ScriptRegisters.Count ? ScriptRegisters[VictoryBgmRegister] : 0;
        if (v109 == 254) return -2;
        if (v109 == 255) return -1;
        return Wild3BgmArchive.VictoryTrack;
    }

    /// <summary>
    /// Resolves the stage BGM track to restore upon returning from battle (<c>SCUS_972.03 0x00164B30..0x00164B84</c>):
    /// clears <c>Flag[2043]</c>, honors and clears <c>Flag[2036]</c> (returning <c>-1</c> when suppressed),
    /// and otherwise returns <c>V[110] &amp; 0xFF</c> when valid (or <c>0</c> if unset).
    /// </summary>
    public int ConsumeStageBgmRestoreAfterBattle()
    {
        if (BattleStartedFlag < _values.Length) _values[BattleStartedFlag] = 0;
        if (StageBgmRestoreSuppressFlag < _values.Length && _values[StageBgmRestoreSuppressFlag] != 0)
        {
            _values[StageBgmRestoreSuppressFlag] = 0;
            return -1;
        }
        int cmd = StageBgmRegister < ScriptRegisters.Count ? ScriptRegisters[StageBgmRegister] : 0;
        if ((cmd & 0x00E20000) != 0) return -1;
        int track = cmd & 0xFF;
        if (track == 255) return -1;
        return track > 0 && track < Wild3BgmArchive.TrackCount ? track : 0;
    }

    /// <summary>
    /// Restores party HP/status/bullets when returning from a Gunner's Heaven Arena fight (<c>Flag[645] != 0</c>,
    /// <c>SCUS_972.03 0x00232E14..0x00232E6C</c>), preventing arena defeat from triggering a Game Over.
    /// </summary>
    public void RestorePartyForGunnerArenaExit()
    {
        foreach (Wild3PartyMember m in _party)
        {
            m.Hp = m.MaxHp;
            m.Mp = m.MaxMp;
            m.Bullets = m.MaxBullets;
            m.Status = Wild3Status.None;
        }
    }

    /// <summary>True when Guardian Medium <paramref name="mediumIndex"/> (0..7) has been awakened to Gold via flag <c>1976 + mediumIndex</c>.</summary>
    public bool IsMediumGolden(int mediumIndex) =>
        mediumIndex >= 0 && mediumIndex < GoldenMediumCount
        && GoldenMediumFlagBase + mediumIndex < _values.Length
        && _values[GoldenMediumFlagBase + mediumIndex] != 0;

    /// <summary>
    /// Retail bitmask of awakened Golden Mediums (<c>SCUS_972.03 0x0018D624..0x0018D634</c>):
    /// bit <c>idx</c> (<c>0..11</c>) is set when event flag <c>1976 + idx</c> (<c>0x7B8 + idx</c>) is non-zero,
    /// upgrading the Medium stat row in <c>0x004DD5C0</c> by <c>+13</c>.
    /// </summary>
    public int RetailAwakenedMediumMask
    {
        get
        {
            int mask = 0;
            for (int i = 0; i < 12; i++)
                if (GoldenMediumFlagBase + i < _values.Length && _values[GoldenMediumFlagBase + i] != 0)
                    mask |= 1 << i;
            return mask;
        }
    }

    /// <summary>Total count of Guardian Mediums (0..8) currently awakened to Gold.</summary>
    public int GoldenMediumTotalCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < GoldenMediumCount; i++)
                if (IsMediumGolden(i)) count++;
            return count;
        }
    }

    /// <summary>
    /// Guardian Lord Medium Vitalize (<c>SCUS_972.03 0x0029D7F4..0x0029D808</c>): awakens two distinct non-Golden
    /// Guardian Mediums (<c>0..7</c>) to Gold by setting game flags <c>1976 + firstIndex</c> and <c>1976 + secondIndex</c>,
    /// activating their <c>+13</c> Golden Medium stat bonus tier (<c>0x0018D624</c>).
    /// </summary>
    public bool TryVitalizeMediumPair(int firstIndex, int secondIndex)
    {
        if (firstIndex < 0 || firstIndex >= GoldenMediumCount
            || secondIndex < 0 || secondIndex >= GoldenMediumCount
            || firstIndex == secondIndex)
            return false;
        if (IsMediumGolden(firstIndex) || IsMediumGolden(secondIndex))
            return false;
        _values[GoldenMediumFlagBase + firstIndex] = 1;
        _values[GoldenMediumFlagBase + secondIndex] = 1;
        return true;
    }

    /// <summary>
    /// Returns the 3 retail Gunner's Heaven Arena leagues matching <c>SCUS_972.03 0x0029DC80..0x0029DDB8</c>:
    /// Novice (2000G, always open), Journeyman (5000G, Flag 608), and Master (10000G, Flag 606), with item #154's
    /// 50% discount (<c>0x0018CF00</c>) applied to entry fees.
    /// </summary>
    public IReadOnlyList<Wild3GunnerLeague> GetGunnerLeagues()
    {
        bool hasDiscount = GetItemCount(154) > 0;
        int fee0 = hasDiscount ? 1000 : 2000;
        int fee1 = hasDiscount ? 2500 : 5000;
        int fee2 = hasDiscount ? 5000 : 10000;
        bool unlock1 = GunnerJourneymanUnlockFlag < _values.Length && _values[GunnerJourneymanUnlockFlag] != 0;
        bool unlock2 = GunnerMasterUnlockFlag < _values.Length && _values[GunnerMasterUnlockFlag] != 0;
        return
        [
            new Wild3GunnerLeague(0, "Novice League", 2000, fee0, -1, true, Gella >= fee0),
            new Wild3GunnerLeague(1, "Journeyman League", 5000, fee1, GunnerJourneymanUnlockFlag, unlock1, unlock1 && Gella >= fee1),
            new Wild3GunnerLeague(2, "Master League", 10000, fee2, GunnerMasterUnlockFlag, unlock2, unlock2 && Gella >= fee2),
        ];
    }

    /// <summary>Current Filgaia Train Network station index (0..5), or -1 when not at a station.</summary>
    public int CurrentTrainStation { get; set; } = -1;

    /// <summary>
    /// True when train station <paramref name="stationId"/> (0..5) has been unlocked via its retail game flag in
    /// <c>SCUS_972.03 0x002F21C0</c> (<c>0x0029E678 -> 0x171A60</c>).
    /// </summary>
    public bool IsTrainStationUnlocked(Wild3Executable executable, int stationId)
    {
        if (executable is null || stationId < 0 || stationId >= executable.TrainStations.Count) return false;
        int flag = executable.TrainStations[stationId].UnlockFlag;
        return flag >= 0 && flag < _values.Length && _values[flag] != 0;
    }

    /// <summary>
    /// Returns the selectable Filgaia Train destinations from <paramref name="fromStation"/> matching
    /// <c>SCUS_972.03 0x0029E640..0x0029E738</c>: stations 0..4 whose unlock flag is set (skipping
    /// <paramref name="fromStation"/>), with retail Gella fares passed through item #154's 50% discount.
    /// </summary>
    public IReadOnlyList<(int StationId, string Name, int Fare, bool CanAfford)> GetAvailableTrainDestinations(
        Wild3Executable executable, int fromStation)
    {
        var list = new List<(int, string, int, bool)>();
        if (executable is null || fromStation < 0 || fromStation >= executable.TrainStations.Count) return list;
        bool hasDiscount = GetItemCount(154) > 0;
        int limit = Math.Min(5, executable.TrainStations.Count);
        for (int dest = 0; dest < limit; dest++)
        {
            if (dest == fromStation) continue;
            Wild3TrainStationRecord station = executable.TrainStations[dest];
            if (station.UnlockFlag < 0 || station.UnlockFlag >= _values.Length || _values[station.UnlockFlag] == 0) continue;
            int fare = executable.TrainFare(fromStation, dest, hasDiscount);
            list.Add((dest, station.Name, fare, fare > 0 && Gella >= fare));
        }
        return list;
    }

    /// <summary>
    /// Boards the Filgaia Train from <paramref name="fromStation"/> to <paramref name="toStation"/>, validating the
    /// destination unlock flag, fare &gt; 0, and Gella balance (with item #154 50% discount). Returns Gella paid, or -1.
    /// </summary>
    public int TryBoardTrain(Wild3Executable executable, int fromStation, int toStation)
    {
        if (executable is null || fromStation == toStation
            || fromStation < 0 || fromStation >= executable.TrainStations.Count
            || toStation < 0 || toStation >= Math.Min(5, executable.TrainStations.Count))
            return -1;
        if (!IsTrainStationUnlocked(executable, toStation)) return -1;
        int fare = executable.TrainFare(fromStation, toStation, GetItemCount(154) > 0);
        if (fare <= 0 || Gella < fare) return -1;
        Gella -= fare;
        CurrentTrainStation = toStation;
        return fare;
    }

    /// <summary>Returns the Gella cost of the next <see cref="UpgradeActiveTransport"/> call, or 0 when on Foot or already at Lv10 max.</summary>
    public int NextActiveTransportUpgradeCost() => ActiveTransport switch
    {
        Wild3Transport.Horse => HorseStaminaLevel >= 10 ? 0 : 200 * (HorseStaminaLevel + 1),
        Wild3Transport.Sandcraft => Math.Min(SandcraftCannonLevel, SandcraftHullLevel) >= 10 ? 0 : 300 * (Math.Min(SandcraftCannonLevel, SandcraftHullLevel) + 1),
        Wild3Transport.Lombardia => LombardiaLevel >= 10 ? 0 : 500 * (LombardiaLevel + 1),
        _ => 0,
    };

    /// <summary>Upgrades the currently active transport with Gella (Horse stamina, balanced Sandcraft Cannon/Hull, or Lombardia level). Returns Gella spent, or 0.</summary>
    public int UpgradeActiveTransport() => ActiveTransport switch
    {
        Wild3Transport.Horse => UpgradeHorse(),
        Wild3Transport.Sandcraft => SandcraftCannonLevel <= SandcraftHullLevel ? UpgradeSandcraft(cannon: true) : UpgradeSandcraft(cannon: false),
        Wild3Transport.Lombardia => UpgradeLombardia(),
        _ => 0,
    };

    /// <summary>Formats a concise ASCII status string for the active Filgaia transport.</summary>
    public string ActiveTransportUpgradeSummary() => ActiveTransport switch
    {
        Wild3Transport.Horse => $"Horse Lv{HorseStaminaLevel}/10",
        Wild3Transport.Sandcraft => $"Sandcraft:{SandcraftWeapon} C{SandcraftCannonLevel}/H{SandcraftHullLevel}",
        Wild3Transport.Lombardia => $"Lombardia Lv{LombardiaLevel}/10",
        _ => "Foot",
    };

    /// <summary>Secret Garden: plants 1 berry/carrot from inventory into <paramref name="plot"/> (0..3).</summary>
    public bool PlantBerry(int plot, int itemId)
    {
        if (plot < 0 || plot >= 4 || _gardenItem[plot] >= 0) return false;
        if (!TryConsumeItem(itemId)) return false;
        _gardenItem[plot] = itemId;
        _gardenGrowth[plot] = 0;
        return true;
    }

    /// <summary>Advances only the legacy 4-plot garden by 1 step without extra retail ticks.</summary>
    public void AdvanceLegacyGardenOnly()
    {
        for (int i = 0; i < 4; i++)
            if (_gardenItem[i] >= 0 && _gardenGrowth[i] < 3) _gardenGrowth[i]++;
    }

    /// <summary>
    /// Executes retail <c>SCUS_972.03 0x00172820(ticks)</c> shared by play-time minute ticks (<c>0x0011647C</c>, <c>+1</c>),
    /// stage actor transitions (<c>0x00178204/0x00178214</c>, <c>+1/+10</c>), battle entry (<c>0x001E057C</c>, <c>+5</c>),
    /// and Event Hook 2131 (<c>0x001B7E0C</c>, <c>+V[1]</c>): advances <c>V[104]</c> up to 50 (clearing <c>Flag[2059]</c>),
    /// advances <c>V[103]</c> modulo 100 while <c>Flag[1856] != 0</c>, and advances the retail 8-plot Secret Garden by <paramref name="ticks"/>.
    /// </summary>
    public int AdvanceRetailWorldTimers(int ticks, Random? rng = null)
    {
        if (ticks <= 0) return 0;
        if (2059 < _values.Length && _values[2059] != 0 && ScriptRegisters.Count > 104)
        {
            int next = ScriptRegisters[104] + ticks;
            if (next >= 50)
            {
                ScriptRegisters[104] = 50;
                _values[2059] = 0;
            }
            else
            {
                ScriptRegisters[104] = next;
            }
        }
        if (1856 < _values.Length && _values[1856] != 0 && ScriptRegisters.Count > 103)
        {
            int next = ScriptRegisters[103] + ticks;
            if (next >= 100) next -= 100;
            ScriptRegisters[103] = next;
        }
        return AdvanceRetailGarden(ticks, rng);
    }

    /// <summary>Secret Garden: advances legacy 4-plot garden by 1 battle and runs retail <c>0x00172820(5)</c> (<c>SCUS_972.03 0x001E057C</c>).</summary>
    public void AdvanceGardenGrowth()
    {
        AdvanceLegacyGardenOnly();
        AdvanceRetailWorldTimers(5);
    }

    /// <summary>Retail Secret Garden crop count (8 varieties at <c>0x00668D44</c>) and bed count (8 plots at <c>0x00668D24</c>).</summary>
    public const int RetailGardenCropCount = 8;
    public const int RetailGardenPlotCount = 8;

    private static readonly (short ItemId, short BaseChancePct, short BattlesToMature)[] DefaultRetailGardenCrops =
    [
        (0, 70, 25),   // Heal Berry
        (1, 50, 50),   // Potion Berry
        (2, 30, 100),  // Mega Berry
        (3, 60, 25),   // Revive Fruit
        (14, 40, 50),  // Holy Root
        (16, 5, 25),   // Tiny Flower
        (17, 20, 50),  // Mini Carrot
        (18, 10, 100), // Full Carrot
    ];

    private static readonly byte[][] DefaultGardenThresholds =
    [
        [6, 12, 17, 25],
        [12, 24, 36, 50],
        [25, 50, 75, 100],
    ];

    private readonly short[] _retailGardenPlotCrop = [-1, -1, -1, -1, -1, -1, -1, -1];
    private readonly short[] _retailGardenPlotProgress = new short[RetailGardenPlotCount];
    private readonly bool[] _retailGardenCropUnlocked = new bool[RetailGardenCropCount];
    private readonly short[] _retailGardenCropStock = new short[RetailGardenCropCount];
    private readonly short[] _retailGardenCropChance = [70, 50, 30, 60, 40, 5, 20, 10];

    private void ResetRetailGarden()
    {
        Array.Fill(_retailGardenPlotCrop, (short)-1);
        Array.Clear(_retailGardenPlotProgress);
        Array.Clear(_retailGardenCropUnlocked);
        Array.Clear(_retailGardenCropStock);
        for (int i = 0; i < RetailGardenCropCount; i++)
            _retailGardenCropChance[i] = DefaultRetailGardenCrops[i].BaseChancePct;
    }

    /// <summary>Returns the retail Secret Garden state for crop variety <paramref name="cropIndex"/> (0..7).</summary>
    public Wild3GardenCropState GetRetailGardenCrop(int cropIndex)
    {
        if (cropIndex < 0 || cropIndex >= RetailGardenCropCount)
            return new Wild3GardenCropState(-1, -1, false, 0, 0, 0);
        var def = DefaultRetailGardenCrops[cropIndex];
        return new Wild3GardenCropState(
            cropIndex,
            def.ItemId,
            _retailGardenCropUnlocked[cropIndex],
            _retailGardenCropStock[cropIndex],
            _retailGardenCropChance[cropIndex],
            def.BattlesToMature);
    }

    /// <summary>Returns the retail Secret Garden state for plot <paramref name="plotIndex"/> (0..7).</summary>
    public Wild3GardenPlotState GetRetailGardenPlot(int plotIndex) =>
        plotIndex >= 0 && plotIndex < RetailGardenPlotCount
            ? new Wild3GardenPlotState(plotIndex, _retailGardenPlotCrop[plotIndex], _retailGardenPlotProgress[plotIndex])
            : new Wild3GardenPlotState(-1, -1, 0);

    /// <summary>Total unharvested items queued across all 8 retail Secret Garden crops (<c>SCUS_972.03 0x00271070</c>).</summary>
    public int TotalRetailGardenHarvestStock
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < RetailGardenCropCount; i++) sum += _retailGardenCropStock[i];
            return sum;
        }
    }

    /// <summary>
    /// Computes visual growth stage (0..4) for retail Secret Garden plot <paramref name="plotIndex"/> using the
    /// 3x4 threshold table at <c>SCUS_972.03 0x002F0EF0</c> (<c>0x002710E0..0x00271198</c>).
    /// </summary>
    public int GetRetailGardenPlotStage(int plotIndex, Wild3Executable? executable = null)
    {
        if (plotIndex < 0 || plotIndex >= RetailGardenPlotCount) return 0;
        int crop = _retailGardenPlotCrop[plotIndex];
        if (crop < 0 || crop >= RetailGardenCropCount) return 0;
        short battles = DefaultRetailGardenCrops[crop].BattlesToMature;
        int tier = battles >= 100 ? 2 : (battles >= 50 ? 1 : 0);
        IReadOnlyList<byte> thresholds = executable is { SecretGardenThresholds.Count: >= 3 }
            ? executable.SecretGardenThresholds[tier]
            : DefaultGardenThresholds[tier];
        short progress = _retailGardenPlotProgress[plotIndex];
        int stage = 0;
        for (int i = 0; i < thresholds.Count; i++)
            if (progress > thresholds[i]) stage++;
        return stage;
    }

    /// <summary>
    /// Retail Secret Garden Sow (<c>SCUS_972.03 0x00271FB8..0x00272048</c>): first time unlocking
    /// <paramref name="cropIndex"/> consumes 1 of its item; then plants it into <paramref name="plotIndex"/> (0..7)
    /// with progress reset to 0.
    /// </summary>
    public bool SowRetailGardenCrop(int plotIndex, int cropIndex)
    {
        if (plotIndex < 0 || plotIndex >= RetailGardenPlotCount || cropIndex < 0 || cropIndex >= RetailGardenCropCount)
            return false;
        // SCUS_972.03 0x002719F0..0x00271A44: cannot sow an unlocked crop whose HarvestStock is already at 99 (must harvest first).
        if (_retailGardenCropStock[cropIndex] >= 99)
            return false;
        if (!_retailGardenCropUnlocked[cropIndex])
        {
            if (!TryConsumeItem(DefaultRetailGardenCrops[cropIndex].ItemId)) return false;
            _retailGardenCropUnlocked[cropIndex] = true;
        }
        _retailGardenPlotCrop[plotIndex] = (short)cropIndex;
        _retailGardenPlotProgress[plotIndex] = 0;
        return true;
    }

    /// <summary>
    /// Retail Secret Garden Breeding (<c>SCUS_972.03 0x0027205C..0x002720B4</c>): consumes 1 of
    /// <paramref name="cropIndex"/>'s item to permanently increase its harvest chance by +1% (capped at 100%).
    /// </summary>
    public bool BreedRetailGardenCrop(int cropIndex)
    {
        if (cropIndex < 0 || cropIndex >= RetailGardenCropCount || !_retailGardenCropUnlocked[cropIndex])
            return false;
        if (_retailGardenCropChance[cropIndex] >= 100) return false;
        if (!TryConsumeItem(DefaultRetailGardenCrops[cropIndex].ItemId)) return false;
        _retailGardenCropChance[cropIndex]++;
        return true;
    }

    /// <summary>
    /// Advances all 8 retail Secret Garden plots by <paramref name="ticks"/> (<c>SCUS_972.03 0x00270E50..0x00270F7C</c>):
    /// upon reaching <c>BattlesToMature</c>, resets progress to 0, rolls <c>rng.Next(100) &lt; HarvestChancePct</c>
    /// to increment <c>HarvestStock</c> (up to 99), or clears the plot once stock reaches 99. Returns newly stocked items.
    /// </summary>
    public int AdvanceRetailGarden(int ticks = 1, Random? rng = null)
    {
        if (ticks <= 0) return 0;
        Random r = rng ?? Random.Shared;
        int produced = 0;
        for (int plot = 0; plot < RetailGardenPlotCount; plot++)
        {
            int crop = _retailGardenPlotCrop[plot];
            if (crop < 0 || crop >= RetailGardenCropCount) continue;
            short target = DefaultRetailGardenCrops[crop].BattlesToMature;
            int prog = _retailGardenPlotProgress[plot] + ticks;
            if (prog < target)
            {
                _retailGardenPlotProgress[plot] = (short)prog;
                continue;
            }
            _retailGardenPlotProgress[plot] = 0;
            if (_retailGardenCropStock[crop] >= 99)
            {
                _retailGardenPlotCrop[plot] = -1;
                continue;
            }
            if (r.Next(100) < _retailGardenCropChance[crop])
            {
                _retailGardenCropStock[crop]++;
                produced++;
            }
        }
        return produced;
    }

    /// <summary>
    /// Retail Secret Garden Harvest (<c>SCUS_972.03 0x00270F90..0x0027105C</c>): transfers up to
    /// <c>99 - GetItemCount(itemId)</c> of each crop's <c>HarvestStock</c> into inventory and returns total items harvested.
    /// </summary>
    public int HarvestRetailGarden()
    {
        int totalHarvested = 0;
        for (int crop = 0; crop < RetailGardenCropCount; crop++)
        {
            int stock = _retailGardenCropStock[crop];
            if (stock <= 0) continue;
            int itemId = DefaultRetailGardenCrops[crop].ItemId;
            int held = GetItemCount(itemId);
            int take = Math.Min(stock, Math.Max(0, 99 - held));
            if (take <= 0) continue;
            SetItemCount(itemId, held + take);
            _retailGardenCropStock[crop] = (short)(stock - take);
            totalHarvested += take;
        }
        return totalHarvested;
    }

    /// <summary>
    /// Retail Stage-to-Filgaia Location ID resolver (<c>SCUS_972.03 0x0028ACB0..0x0028ADF8</c>): maps
    /// <paramref name="stageModule"/> and campaign flags to the 102-entry location table at <c>0x002D7158</c>
    /// (Stage 72 -&gt; 62 EX File; Stage 11 -&gt; flags 721..726 -&gt; 53..58 Train Stations; flags 108/!2808 -&gt; 63 End of Ch 1;
    /// flags 118/!2254 -&gt; 64 End of Ch 2; flags 619/!2168 -&gt; 65 End of Ch 3).
    /// </summary>
    public int ResolveRetailLocationId(int stageModule)
    {
        bool Flag(int id) => id >= 0 && id < _values.Length && _values[id] != 0;
        if (stageModule == 72) return 62; // EX File
        if (stageModule == 11)
        {
            if (Flag(721)) return 53; // Midland Station
            if (Flag(722)) return 54; // Westwood
            if (Flag(723)) return 55; // East Highlands
            if (Flag(724)) return 56; // Dune Canyon
            if (Flag(725)) return 57; // Southfarm
            if (Flag(726)) return 58; // Sunset Peak
            return 11;                // Station
        }
        if (Flag(108) && !Flag(2808)) return 63; // End of Chapter 1
        if (Flag(118) && !Flag(2254)) return 64; // End of Chapter 2
        if (Flag(619) && !Flag(2168)) return 65; // End of Chapter 3
        return stageModule;
    }

    /// <summary>Returns the planted retail item ID (-1 if empty) and growth stage (0..3) of Secret Garden <paramref name="plot"/> (0..3).</summary>
    public (int ItemId, int Growth) GetGardenPlot(int plot) =>
        plot >= 0 && plot < 4 ? (_gardenItem[plot], _gardenGrowth[plot]) : (-1, 0);

    /// <summary>Bestiary completion percentage (0..100%) across all 440 <c>BTL/BTLMON.BIN</c> monsters.</summary>
    public float BestiaryPercent => DefeatedMonsterCount * 100f / Wild3MonsterArchive.EntryCount;

    /// <summary>Harvests all mature Secret Garden plots (growth &gt;= 3) and returns the number of plots harvested.</summary>
    public int HarvestAllReadyPlots()
    {
        int harvested = 0;
        for (int plot = 0; plot < 4; plot++)
            if (HarvestBerry(plot) >= 0) harvested++;
        return harvested;
    }

    /// <summary>Number of Secret Garden plots currently ready for harvest (growth &gt;= 3).</summary>
    public int ReadyGardenPlots
    {
        get
        {
            int ready = 0;
            for (int i = 0; i < 4; i++) if (_gardenItem[i] >= 0 && _gardenGrowth[i] >= 3) ready++;
            return ready;
        }
    }

    /// <summary>Items yielded per mature Secret Garden plot (base 2 + party GreenThumb PS ranks).</summary>
    public int GardenHarvestYield
    {
        get
        {
            int bonus = 0;
            foreach (Wild3PartyMember m in _party) bonus += GetEffectivePersonalSkillRank(m, Wild3PersonalSkill.GreenThumb);
            return 2 + bonus;
        }
    }

    /// <summary>Plants the first available berry/carrot seed from inventory into empty <paramref name="plot"/> (0..3), returning the planted item ID or -1.</summary>
    public int TryPlantBestAvailableSeed(int plot)
    {
        if (plot < 0 || plot >= 4 || _gardenItem[plot] >= 0) return -1;
        ReadOnlySpan<int> seeds = [Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.MegaBerry, Wild3ItemIds.MiniCarrot, Wild3ItemIds.FullCarrot, Wild3ItemIds.Nectar, Wild3ItemIds.ReviveFruit, Wild3ItemIds.TinyFlower];
        foreach (int id in seeds)
            if (PlantBerry(plot, id)) return id;
        return -1;
    }

    /// <summary>Secret Garden: harvests <paramref name="plot"/> when mature (growth &gt;= 3), yielding <see cref="GardenHarvestYield"/> items.</summary>
    public int HarvestBerry(int plot)
    {
        if (plot < 0 || plot >= 4 || _gardenItem[plot] < 0 || _gardenGrowth[plot] < 3) return -1;
        int itemId = _gardenItem[plot];
        _gardenItem[plot] = -1;
        _gardenGrowth[plot] = 0;
        SetItemCount(itemId, GetItemCount(itemId) + GardenHarvestYield);
        return itemId;
    }

    public bool RestAtInn(int cost = 50, IReadOnlyList<Wild3MediumStatPercent>? mediumStatTable = null, Random? rng = null)
    {
        if (cost < 0 || Gella < cost) return false;
        Gella -= cost;
        RestorePartyAtRest(mediumStatTable, rng);
        return true;
    }

    // Exact retail 4x5x7 Luck transition probability table from SCUS_972.03 0x002E9D40 (read by 0x18C600):
    // mode 0 = mild shift (0x1F81C8), mode 1 = balanced/Inn rest/Level-Up (0x18E1E0/0x1B537C),
    // mode 2 = guaranteed change (Hook 2117 / 0x18C710(2)), mode 3 = KO downward-only shift (0x1FF214).
    // Each row sums to 16; column c (0..6) applies delta (c - 3) clamped to Wild3Luck 0..4.
    private static readonly byte[] RetailLuckTransitionTable =
    [
        // mode 0
        0, 0, 0, 9, 4, 3, 0,
        0, 0, 1, 10, 3, 2, 0,
        0, 1, 2, 10, 2, 1, 0,
        0, 2, 3, 10, 1, 0, 0,
        0, 3, 4, 9, 0, 0, 0,
        // mode 1
        0, 0, 0, 6, 6, 4, 0,
        0, 0, 3, 5, 5, 3, 0,
        0, 2, 4, 4, 4, 2, 0,
        0, 3, 5, 5, 3, 0, 0,
        0, 4, 6, 6, 0, 0, 0,
        // mode 2
        0, 0, 0, 0, 8, 5, 3,
        0, 0, 4, 0, 6, 4, 2,
        0, 2, 6, 0, 6, 2, 0,
        2, 4, 6, 0, 4, 0, 0,
        3, 5, 8, 0, 0, 0, 0,
        // mode 3 (KO penalty, 0x001FF214: downward-only shift)
        0, 0, 0, 16, 0, 0, 0,
        0, 0, 8, 8, 0, 0, 0,
        0, 4, 6, 6, 0, 0, 0,
        4, 4, 4, 4, 0, 0, 0,
        4, 4, 4, 4, 0, 0, 0,
    ];

    /// <summary>
    /// Rolls a retail Luck tier transition (<c>SCUS_972.03 0x18C600</c>, table <c>0x002E9D40</c>) for
    /// <paramref name="current"/> under <paramref name="mode"/> (0=mild, 1=rest/level-up, 2=forced change, 3=KO downward penalty).
    /// </summary>
    public static Wild3Luck RetailRollLuckTransition(Wild3Luck current, int mode, Random rng)
    {
        int m = Math.Clamp(mode, 0, 3);
        int cur = Math.Clamp((int)current, 0, 4);
        int rowBase = (m * 5 + cur) * 7;
        int roll = rng.Next(16) + 1;
        int acc = 0;
        int delta = 0;
        for (int col = 0; col < 7; col++)
        {
            acc += RetailLuckTransitionTable[rowBase + col];
            if (roll <= acc) { delta = col - 3; break; }
        }
        return (Wild3Luck)Math.Clamp(cur + delta, 0, 4);
    }

    /// <summary>Re-rolls Luck for every active party member (<c>0x6648A0[0..3] &gt;= 0</c>) using <see cref="RetailRollLuckTransition"/> (<c>0x18C710</c>, Hook <c>2117</c>).</summary>
    public void RerollPartyLuck(int mode = 2, Random? rng = null)
    {
        Random r = rng ?? Random.Shared;
        for (int i = 0; i < _party.Count; i++)
        {
            if (!IsPartyMemberInActiveSlots(i)) continue;
            _party[i].Luck = RetailRollLuckTransition(_party[i].Luck, mode, r);
        }
    }

    /// <summary>
    /// Performs retail Hook <c>2106</c> (<c>0x1B52C0..0x1B53B0</c>) full party restoration across active party slots (<c>0x6648A0[0..3] &gt;= 0</c>):
    /// clears ailments, refills HP/MP, reloads ARM bullets, restores VIT to 100, rolls Luck (<c>0x18C600</c>), restores Lombardia HP (<c>0x1B5398</c>, leaving
    /// Sandcraft damaged until Dock Repair), and refills ECN gauge (<c>0x18CE70</c>).
    /// </summary>
    public void FullRestoreAtScriptRest(Random? rng = null, IReadOnlyList<Wild3MediumStatPercent>? mediumStatTable = null) =>
        RestorePartyAtRest(mediumStatTable, rng);

    private void RestorePartyAtRest(IReadOnlyList<Wild3MediumStatPercent>? mediumStatTable = null, Random? rng = null)
    {
        Random r = rng ?? Random.Shared;
        for (int i = 0; i < _party.Count; i++)
        {
            if (!IsPartyMemberInActiveSlots(i)) continue;
            Wild3PartyMember m = _party[i];
            m.KoCount = 0; // SCUS_972.03 0x001B5320: Inn rest clears KO Max HP penalty counter
            m.Hp = EffectiveMaxHp(m, mediumStatTable); // SCUS_972.03 0x001B5338 -> 0x0018DD90: fills to EffectiveMaxHp (Medium HP% / Corpse Ring)
            m.Mp = m.MaxMp;
            m.Status = Wild3Status.None;
            m.Bullets = m.MaxBullets;
            m.Vit = 100;
            m.Mtc = Math.Clamp(m.MaxMtc, 1, Wild3PartyMember.MaxMtcCap);
            // SCUS_972.03 0x001B537C -> 0x0018C600(member, 1): Inn rest rolls retail Mode-1 Luck transition.
            m.Luck = RetailRollLuckTransition(m.Luck, 1, r);
        }
        // SCUS_972.03 0x001B5398..0x001B53B0: Inn rest restores Lombardia HP to 100% (Sandcraft requires Dock Repair) and refills ECN Gauge.
        SyncVehicleMaxHp();
        _lombardiaHp = _lombardiaMaxHp;
        EncounterGauge = EncounterGaugeLimit;
    }

    /// <summary>Consumes 1 retail Migrant Seal (item 95) from inventory to raise <see cref="MigrantLevel"/> and refill ECN without lowering <see cref="EffectiveMigrantLevel"/> or vehicle HP.</summary>
    public bool UseMigrantSealItem()
    {
        if (MigrantLevel >= MaxMigrantLevel || GetItemCount(Wild3ItemIds.MigrantSeal) <= 0) return false;
        // Increment MigrantLevel before consuming #95 so EffectiveMigrantLevel and vehicle Max/Current HP never dip transiently.
        MigrantLevel = Math.Min(MaxMigrantLevel, MigrantLevel + 1);
        SetItemCount(Wild3ItemIds.MigrantSeal, GetItemCount(Wild3ItemIds.MigrantSeal) - 1);
        EncounterGauge = EncounterGaugeLimit;
        SyncVehicleMaxHp();
        return true;
    }

    /// <summary>Fast-travels to a Filgaia stage/slice if <paramref name="locationId"/> has been discovered via Radar.</summary>
    public bool FastTravelTo(int stageModule, int mapSlice, int locationId)
    {
        if (!IsLocationDiscovered(locationId)) return false;
        StageModule = stageModule;
        MapSlice = mapSlice;
        return true;
    }

    /// <summary>Reorders two party members in the campaign formation.</summary>
    public bool SwapPartyMembers(int indexA, int indexB)
    {
        if (indexA < 0 || indexA >= _party.Count || indexB < 0 || indexB >= _party.Count || indexA == indexB) return false;
        (_party[indexA], _party[indexB]) = (_party[indexB], _party[indexA]);
        return true;
    }

    /// <summary>Reads a <see cref="Wild3SaveSummary"/> preview from <paramref name="payload"/> without mutating live world state.</summary>
    public static Wild3SaveSummary? ReadSaveSummary(ReadOnlySpan<byte> payload)
    {
        try
        {
            var probe = new Wild3World(64);
            probe.LoadFromBytes(payload);
            int leaderIdx = probe.Party.Count > 0 ? Math.Clamp(probe.ActiveLeaderIndex, 0, probe.Party.Count - 1) : -1;
            string leader = leaderIdx >= 0 ? probe.Party[leaderIdx].Name : "Drifter";
            int level = leaderIdx >= 0 ? probe.Party[leaderIdx].Level : 1;
            return new Wild3SaveSummary(leader, level, probe.Gella, probe.StageModule, probe.MapSlice, probe.PlayTimeSeconds,
                probe.CurrentChapter, probe.StoryBeat == Wild3StoryBeat.GameCleared, probe.CompletionPercent,
                probe.TotalExFileKeys, probe.DefeatedMonsterCount);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Marks Filgaia location <paramref name="locationId"/> (0..63) as discovered via Radar/Search.</summary>
    public bool DiscoverLocation(int locationId)
    {
        if (locationId < 0 || locationId >= 64) return false;
        ulong bit = 1UL << locationId;
        bool isNew = (DiscoveredLocations & bit) == 0;
        DiscoveredLocations |= bit;
        if (isNew && locationId < 8 && (DiscoveredLocations & 0xFFUL) == 0xFFUL) AwardExFileKey(1);
        return isNew;
    }

    /// <summary>Count of discovered Filgaia Overworld Radar landmarks (0..8).</summary>
    public int DiscoveredLandmarkCount => System.Numerics.BitOperations.PopCount(DiscoveredLocations & 0xFFUL);

    /// <summary>Count of Filgaia doors unlocked using retail Duplicators (0..64).</summary>
    public int OpenedDoorCount => System.Numerics.BitOperations.PopCount(OpenedDoors);

    /// <summary>True when Filgaia location <paramref name="locationId"/> has been discovered.</summary>
    public bool IsLocationDiscovered(int locationId) =>
        locationId >= 0 && locationId < 64 && (DiscoveredLocations & (1UL << locationId)) != 0;

    /// <summary>Raises Migrant Level by 1 (Migrant Seal) and refills the Encounter Gauge (ECN) to 10.</summary>
    public void AddMigrantSeal()
    {
        MigrantLevel = Math.Min(MaxMigrantLevel, MigrantLevel + 1);
        EncounterGauge = EncounterGaugeLimit;
        SyncVehicleMaxHp();
    }

    /// <summary>Recharges the Encounter Gauge (ECN) by <paramref name="amount"/>, clamped to 0..EncounterGaugeLimit.</summary>
    public void RechargeEncounterGauge(int amount) =>
        EncounterGauge = Math.Clamp(EncounterGauge + amount, 0, EncounterGaugeLimit);

    /// <summary>Retail first Field Gem pickup tutorial flag (<c>SCUS_972.03 0x0022FD94..0x0022FDB4</c>, sets Flag <c>2016</c> and triggers Event <c>2011</c>).</summary>
    public const int RetailFirstFieldGemFlag = 2016;

    /// <summary>Retail first Field Gem pickup tutorial Common Event (<c>SCUS_972.03 0x0022FDB0: jal 0x177650(0, 2011)</c>).</summary>
    public const int RetailFirstFieldGemEventId = 2011;

    /// <summary>Retail pit/water fall respawn Common Event (<c>SCUS_972.03 0x00133368 / 0x00133518: jal 0x177650(0, 2004)</c>).</summary>
    public const int RetailPitFallEventId = 2004;

    /// <summary>Retail Memory Card / Gimel Coin save completion Common Event (<c>SCUS_972.03 0x0028E870: jal 0x177650(0, 2020)</c>).</summary>
    public const int RetailSaveCompleteEventId = 2020;

    /// <summary>Retail timed dungeon countdown expiry Common Event (<c>SCUS_972.03 0x00116564: jal 0x177650(0, 2021)</c>).</summary>
    public const int RetailCountdownTimeoutEventId = 2021;

    /// <summary>Retail Overworld Sandcraft boarding blocked (&lt; 4 active party members) Common Event (<c>SCUS_972.03 0x0017828C..0x001782AC: jal 0x177650(0, 1959)</c>).</summary>
    public const int OverworldSandcraftNeedsFullPartyEventId = 1959;

    private void RecordFirstFieldGemTutorial()
    {
        // SCUS_972.03 0x0022FD94..0x0022FDB4: if Flag[2016] == 0, set Flag[2016] = 1 and dispatch Common Event 2011.
        if (RetailFirstFieldGemFlag >= _values.Length) return;
        if (_values[RetailFirstFieldGemFlag] != 0) return;
        _values[RetailFirstFieldGemFlag] = 1;
        TriggerRetailCommonEvent(RetailFirstFieldGemEventId, MapSlice);
    }

    /// <summary>
    /// Applies a retail dungeon Field Gem pickup (<c>SCUS_972.03 0x001AD35C..0x001AD3D4</c>, <c>0x0022FCC0..0x0022FDB4</c>):
    /// object <c>202</c> (Large Blue Gem) adds <c>+5</c> VIT and <c>205</c> (Small Blue Gem) adds <c>+1</c> VIT to living active party members
    /// (<c>0x6648A0[0..3] &gt;= 0</c>) via <c>0x0018E420</c> (skipping KO'd members at <c>0x0018E464..0x0018E470</c>, capped at 100);
    /// object <c>200</c> (Large White Gem) adds <c>10%</c> of <see cref="EncounterGaugeLimit"/> and <c>203</c> (Small White Gem) adds <c>1%</c> via <c>0x0018E4B0</c>;
    /// object <c>201</c> (<c>0x0022FD40..0x0022FD64</c>) grants both <c>+5</c> VIT and <c>+10%</c> ECN. Sets <see cref="RetailFirstFieldGemFlag"/>
    /// and dispatches Common Event <c>2011</c> on the first gem pickup (<c>0x0022FD94..0x0022FDB4</c>).
    /// Returns the applied VIT/ECN delta, or <c>-1</c> if <paramref name="gemObjectId"/> is not a retail Field Gem.
    /// </summary>
    public int CollectRetailFieldGem(int gemObjectId)
    {
        switch (gemObjectId)
        {
            case 202:
            case 205:
            {
                int vitAdd = gemObjectId == 202 ? 5 : 1;
                for (int i = 0; i < _party.Count; i++)
                {
                    if (!IsPartyMemberInActiveSlots(i)) continue; // SCUS_972.03 0x0018E440: active party slots 0x6648A0[0..3] != -1
                    Wild3PartyMember m = _party[i];
                    if (m.Hp <= 0) continue; // SCUS_972.03 0x0018E464..0x0018E470: skip KO'd party members
                    m.Vit = Math.Min(100, m.Vit + vitAdd);
                }
                RecordFirstFieldGemTutorial();
                return vitAdd;
            }
            case 200:
            case 203:
            {
                int pct = gemObjectId == 200 ? 10 : 1;
                int ecnAdd = EncounterGaugeLimit * pct / 100;
                RechargeEncounterGauge(ecnAdd);
                RecordFirstFieldGemTutorial();
                return ecnAdd;
            }
            case 201:
            {
                for (int i = 0; i < _party.Count; i++)
                {
                    if (!IsPartyMemberInActiveSlots(i)) continue; // SCUS_972.03 0x0018E440: active party slots 0x6648A0[0..3] != -1
                    Wild3PartyMember m = _party[i];
                    if (m.Hp <= 0) continue; // SCUS_972.03 0x0018E464..0x0018E470: skip KO'd party members
                    m.Vit = Math.Min(100, m.Vit + 5);
                }
                int ecnAdd = EncounterGaugeLimit * 10 / 100;
                RechargeEncounterGauge(ecnAdd);
                RecordFirstFieldGemTutorial();
                return 5 + ecnAdd;
            }
            default:
                return -1;
        }
    }

    /// <summary>
    /// Retail post-battle ECN recharge (<c>SCUS_972.03</c> <c>0x00117068..0x001170D8</c>):
    /// <c>1 + CountPartyPersonalSkill(#43 ECN Gauge Charge)</c>.
    /// </summary>
    public int RetailPostBattleEcnRecharge(bool isVehicleBattle = false)
    {
        // SCUS_972.03 0x00117084 -> 0x0018EE10(43): returns 0 PS sum during Sandcraft/Lombardia vehicle battles (0x58E340 & 0x18),
        // otherwise sums #43 ECN Gauge Charge ranks across active party slots 0x6648A0[0..3] != -1 (+1 base).
        if (isVehicleBattle) return 1;
        int rankSum = 0;
        for (int i = 0; i < Math.Min(4, _party.Count); i++)
        {
            if (!IsPartyMemberInActiveSlots(i)) continue;
            rankSum += Math.Max(0, GetEffectivePersonalSkillRank(_party[i], Wild3PersonalSkill.EcnGaugeCharge));
        }
        return 1 + rankSum;
    }

    /// <summary>
    /// Retail <c>#47 MTC Recovery</c> step threshold per MTC restored (<c>SCUS_972.03</c> <c>0x0018EF20..0x0018F144</c>):
    /// Rank 1 = 40,000, Rank 2 = 35,000, Rank 3 = 30,000, Rank 4 = 25,000; 0 when unlearned.
    /// </summary>
    public static int RetailMtcRecoveryThreshold(int mtcRecoveryRank) => mtcRecoveryRank switch
    {
        1 => 40000,
        2 => 35000,
        3 => 30000,
        >= 4 => 25000,
        _ => 0,
    };

    /// <summary>
    /// Advances each party member's <c>#47 MTC Recovery</c> step accumulator by <paramref name="stepDelta"/>
    /// (<c>SCUS_972.03</c> <c>0x0018EF20..0x0018F144</c>), restoring <c>+1</c> Current MTC (<c>0x664A18</c>, clamped to
    /// <see cref="Wild3PartyMember.MaxMtc"/> <c>0x664A1A</c>) and resetting the accumulator whenever a member reaches their rank threshold.
    /// Returns the total MTC points restored.
    /// </summary>
    /// <summary>
    /// Retail per-frame encounter gauge &amp; <c>#47 MTC Recovery</c> step increments (<c>SCUS_972.03 0x001F7E2C..0x001F7F50</c>):
    /// Lombardia adds <c>+5</c> encounter / <c>0</c> MTC; Sandcraft adds <c>+10</c> encounter / <c>0</c> MTC;
    /// Horse adds <c>+10</c> / <c>+10</c>; Foot adds <c>+20</c> running, <c>+10</c> walking, or <c>+4</c> slow.
    /// </summary>
    public static (int EncounterStepDelta, int MtcRecoveryStepDelta) RetailFieldStepDelta(
        Wild3Transport transport,
        bool isRunning = false,
        bool isSlow = false) => transport switch
    {
        Wild3Transport.Lombardia => (5, 0),
        Wild3Transport.Sandcraft => (10, 0),
        Wild3Transport.Horse => (10, 10),
        _ => isRunning ? (20, 20) : (isSlow ? (4, 4) : (10, 10)),
    };

    /// <summary>
    /// Retail Filgaia Overworld map display mode availability (<c>SCUS_972.03 0x00260A54..0x00260ABC</c>):
    /// Mode 0 (None) is always available; Mode 1 (Minimap) requires <c>#30 Map Scope</c>; Mode 2 (World Map) requires
    /// <c>#31 World Screen</c>; Mode 3 (Combined) requires both <c>#30</c> and <c>#31</c>.
    /// </summary>
    public bool IsOverworldMapModeUnlocked(int mode) => mode switch
    {
        0 => true,
        1 => HasMapScope,
        2 => HasWorldScreen,
        3 => HasMapScope && HasWorldScreen,
        _ => false,
    };

    /// <summary>Retail Filgaia Overworld <c>#36 Sonar Kit</c> Chebyshev detection half-extent in PS2 world units (<c>SCUS_972.03 0x0025F0DC..0x0025F0F8</c>: <c>|dx| &lt;= 3200 &amp;&amp; |dz| &lt;= 3200</c>).</summary>
    public const int RetailSonarKitRangePs2 = 3200;

    /// <summary>Returns true when an undiscovered Overworld pin lies within <see cref="RetailSonarKitRangePs2"/> (<c>3200</c> PS2 units on both X and Z).</summary>
    public static bool IsWithinRetailSonarKitRange(float playerWorldX, float playerWorldZ, float pinWorldX, float pinWorldZ) =>
        MathF.Abs(pinWorldX - playerWorldX) <= RetailSonarKitRangePs2
        && MathF.Abs(pinWorldZ - playerWorldZ) <= RetailSonarKitRangePs2;

    /// <summary>Retail Filgaia Overworld <c>Square</c> Radar Search unlock flag (<c>SCUS_972.03 0x001EAC98</c>: <c>Flag[2163]</c>).</summary>
    public const int RetailOverworldSearchUnlockedFlag = 2163;

    /// <summary>Retail Filgaia Overworld <c>Square</c> Radar Search discovery radius in PS2 world units (<c>SCUS_972.03 0x00231350</c>, <c>0x439D8000 = 315.0f</c>).</summary>
    public const float RetailOverworldSearchRadiusPs2 = 315f;

    /// <summary>Retail Overworld discovery step-back threshold (<c>SCUS_972.03 0x00231374</c>, <c>45.0f</c>) setting <c>Flag[1958]</c>.</summary>
    public const float RetailOverworldStepBackRadiusPs2 = 45f;

    /// <summary>Retail Overworld discovery vehicle-relocation radius (<c>SCUS_972.03 0x002313F8/0x00231480</c>, <c>100.0f</c>) setting <c>Flag[1937]</c> (Lombardia, <c>Flag[1998]</c>/Actor 100) / <c>Flag[1938]</c> (Horse, <c>Flag[1996]</c>/Actor 98).</summary>
    public const float RetailOverworldVehicleClearRadiusPs2 = 100f;

    /// <summary>Retail Overworld Radar Search proximity step-back flag (<c>SCUS_972.03 0x00231264/0x00231390</c>).</summary>
    public const int RetailOverworldStepBackFlag = 1958;

    /// <summary>Retail Overworld Radar Search Lombardia relocation flag (<c>SCUS_972.03 0x00231274/0x00231398..0x00231414</c>, gated by <c>Flag[1998]</c>).</summary>
    public const int RetailOverworldLombardiaRelocateFlag = 1937;

    /// <summary>Retail Overworld Radar Search Horse relocation flag (<c>SCUS_972.03 0x0023127C/0x00231420..0x0023149C</c>, gated by <c>Flag[1996]</c>).</summary>
    public const int RetailOverworldHorseRelocateFlag = 1938;

    /// <summary>Retail ECN warning tutorial guard flags (<c>SCUS_972.03 0x001F7D4C..0x001F7D64</c>): only when BOTH <c>Flag[2012]</c> and <c>Flag[2017]</c> are set is an active <c>"!"</c> preserved across an interruption.</summary>
    public const int RetailEcnTutorialFlagA = 2012;
    public const int RetailEcnTutorialFlagB = 2017;

    /// <summary>
    /// Latches retail's first ECN <c>"!"</c> encounter warning tutorial (<c>SCUS_972.03 0x00130128..0x00130170</c>):
    /// if <c>Flag[2017]</c> (<see cref="RetailEcnTutorialFlagB"/>) is clear, sets it to <c>1</c> and returns
    /// Common Event <c>2012</c> (<see cref="RetailEcnTutorialFlagA"/>); returns <c>-1</c> once already seen.
    /// </summary>
    public int TryTriggerFirstEcnWarningTutorialEvent()
    {
        if (RetailEcnTutorialFlagB >= _values.Length || _values[RetailEcnTutorialFlagB] != 0)
            return -1;
        _values[RetailEcnTutorialFlagB] = 1;
        return RetailEcnTutorialFlagA;
    }

    /// <summary>True when both <c>Flag[2012]</c> and <c>Flag[2017]</c> are non-zero, suppressing retail <c>0x001F7D4C..0x001F7D88</c> ECN warning cancellation on menu/event interruption.</summary>
    public bool ShouldPreserveEncounterWarningOnInterrupt =>
        ReadFlagSafe(RetailEcnTutorialFlagA) && ReadFlagSafe(RetailEcnTutorialFlagB);

    /// <summary>Returns true when an Overworld actor lies within retail <see cref="RetailOverworldSearchRadiusPs2"/> (<c>315.0f</c> PS2 Euclidean XZ units, <c>0x00231318..0x00231368</c>).</summary>
    public static bool IsWithinRetailOverworldSearchRadius(float playerWorldX, float playerWorldZ, float actorWorldX, float actorWorldZ)
    {
        float dx = actorWorldX - playerWorldX;
        float dz = actorWorldZ - playerWorldZ;
        return dx * dx + dz * dz <= RetailOverworldSearchRadiusPs2 * RetailOverworldSearchRadiusPs2;
    }

    private bool ReadFlagSafe(int flagId) => flagId >= 0 && flagId < _values.Length && _values[flagId] != 0;

    /// <summary>Sets retail event/story flag <paramref name="flagId"/> if within this world's flag array bounds.</summary>
    public void SetFlagSafe(int flagId, int value = 1)
    {
        if (flagId >= 0 && flagId < _values.Length) _values[flagId] = value;
    }

    /// <summary>
    /// Retail <c>#36 Sonar Kit</c> Overworld actor visibility gate (<c>SCUS_972.03 0x0025F000..0x0025F084</c>):
    /// requires <see cref="HasSonarKit"/>, <c>Flags &amp; 0x0800</c>, undiscovered <c>Flag0</c>, and either
    /// (<c>Flags &amp; 0x0080</c>: Gella chests with <c>ChestPayload &lt; 0</c> always visible, item chests require <c>Flag[1973]</c>)
    /// or (<c>Flags &amp; 0x0080 == 0</c>: prerequisite <c>Flag[OverworldPrerequisiteFlag]</c> set).
    /// </summary>
    public bool IsOverworldActorSonarVisible(Wild3StageActorDef def)
    {
        if (!HasSonarKit || !def.IsSonarDetectable) return false;
        if (ReadFlagSafe(def.Flag0)) return false;
        if (def.IsOverworldHiddenChest)
            return def.ChestPayload < 0 || ReadFlagSafe(1973);
        return ReadFlagSafe(def.OverworldPrerequisiteFlag);
    }

    /// <summary>
    /// Retail Overworld <c>Square</c> Radar Search eligibility gate (<c>SCUS_972.03 0x00231294..0x002312FC</c>):
    /// requires <c>Flags &amp; 0x0800</c>, undiscovered <c>Flag0</c>, and either
    /// (<c>Flags &amp; 0x0080</c>: Gella chests with <c>ChestPayload &lt; 0</c> always searchable, item chests require <c>Flag[608]</c>)
    /// or (<c>Flags &amp; 0x0080 == 0</c>: prerequisite <c>Flag[OverworldPrerequisiteFlag]</c> set).
    /// </summary>
    public bool IsOverworldActorSearchable(Wild3StageActorDef def)
    {
        if (!def.IsSonarDetectable) return false;
        if (ReadFlagSafe(def.Flag0)) return false;
        if (def.IsOverworldHiddenChest)
            return def.ChestPayload < 0 || ReadFlagSafe(608);
        return ReadFlagSafe(def.OverworldPrerequisiteFlag);
    }

    /// <summary>
    /// Evaluates a retail Overworld <c>Square</c> Radar Search (<c>SCUS_972.03 0x00231250..0x002314CC</c>):
    /// clears <c>Flag[1958]</c>, <c>Flag[1937]</c>, and <c>Flag[1938]</c>, finds the first searchable actor within
    /// <see cref="RetailOverworldSearchRadiusPs2"/> (<c>315.0f</c>), sets <c>Flag[1958]</c> if player XZ distance &lt;= <c>45.0f</c>,
    /// sets <c>Flag[1937]</c> if Lombardia (<c>Flag[1998]</c>) is within <c>100.0f</c>, and sets <c>Flag[1938]</c> if Horse
    /// (<c>Flag[1996]</c>) is within <c>100.0f</c>. Returns the discovered actor's <see cref="Wild3StageActorDef.ActorId"/>, or <c>-1</c>.
    /// </summary>
    public int EvaluateRetailOverworldSearch(
        float playerWorldX,
        float playerWorldZ,
        IEnumerable<(Wild3StageActorDef Def, float WorldX, float WorldZ)> actors,
        (float WorldX, float WorldZ)? lombardiaPos = null,
        (float WorldX, float WorldZ)? horsePos = null)
    {
        SetFlagSafe(RetailOverworldStepBackFlag, 0);
        SetFlagSafe(RetailOverworldLombardiaRelocateFlag, 0);
        SetFlagSafe(RetailOverworldHorseRelocateFlag, 0);
        float stepBackSq = RetailOverworldStepBackRadiusPs2 * RetailOverworldStepBackRadiusPs2;
        float vehClearSq = RetailOverworldVehicleClearRadiusPs2 * RetailOverworldVehicleClearRadiusPs2;
        foreach ((Wild3StageActorDef def, float ax, float az) in actors)
        {
            if (!IsOverworldActorSearchable(def)) continue;
            float dx = ax - playerWorldX;
            float dz = az - playerWorldZ;
            float distSq = dx * dx + dz * dz;
            if (distSq > RetailOverworldSearchRadiusPs2 * RetailOverworldSearchRadiusPs2) continue;
            if (distSq <= stepBackSq)
                SetFlagSafe(RetailOverworldStepBackFlag, 1);
            if (lombardiaPos is { } lomb && IsTransportUnlocked(Wild3Transport.Lombardia))
            {
                float ldx = ax - lomb.WorldX;
                float ldz = az - lomb.WorldZ;
                if (ldx * ldx + ldz * ldz <= vehClearSq)
                    SetFlagSafe(RetailOverworldLombardiaRelocateFlag, 1);
            }
            if (horsePos is { } horse && IsTransportUnlocked(Wild3Transport.Horse))
            {
                float hdx = ax - horse.WorldX;
                float hdz = az - horse.WorldZ;
                if (hdx * hdx + hdz * hdz <= vehClearSq)
                    SetFlagSafe(RetailOverworldHorseRelocateFlag, 1);
            }
            return def.ActorId;
        }
        return -1;
    }

    /// <summary>Retail Overworld landmark landing/disembark exclusion radius (<c>SCUS_972.03 0x002315B0..0x002315E8</c>): 420u for actor 41, 150u for actors 185..194, 80u otherwise.</summary>
    public static float RetailOverworldExclusionRadius(int actorId)
    {
        if (actorId == 41) return 420f;
        if (actorId is >= 185 and < 195) return 150f;
        return 80f;
    }

    /// <summary>
    /// Retail Overworld landmark proximity check blocking Lombardia landing or Sandcraft/Horse disembark
    /// (<c>SCUS_972.03 0x002314F0..0x00231640</c>, called by <c>0x00139CA4</c>): skips vehicle/marker IDs
    /// <c>99, 101..104</c> (and <c>100</c> for Lombardia), checks visible landmarks (<c>Flags &amp; 0x8000</c>),
    /// and blocks when XZ distance &lt; <see cref="RetailOverworldExclusionRadius"/>.
    /// </summary>
    public static bool IsOverworldLandingBlockedByLandmark(
        float ps2X,
        float ps2Z,
        Wild3Transport transport,
        IEnumerable<(int ActorId, float X, float Z, bool Active, short Flags)> landmarks)
    {
        int mode = transport == Wild3Transport.Lombardia ? 1 : (transport == Wild3Transport.Sandcraft ? 2 : 0);
        foreach (var lm in landmarks)
        {
            if (!lm.Active && !(mode == 2 && lm.ActorId == 41)) continue;
            if ((lm.Flags & unchecked((short)0x8000)) == 0) continue;
            if (lm.ActorId is 99 or 101 or 102 or 103 or 104) continue;
            if (mode == 1 && lm.ActorId == 100) continue;
            float r = RetailOverworldExclusionRadius(lm.ActorId);
            float dx = ps2X - lm.X;
            float dz = ps2Z - lm.Z;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    /// <summary>Retail Lombardia flight altitude bounds in PS2 Y-down coordinates (<c>SCUS_972.03 0x001399DC..0x00139AC4</c>): -950u ceiling, -20u floor (-100u inside Demondor Pillar box X=[3800..5200], Z=[18300..19700]).</summary>
    public static float ClampRetailLombardiaAltitudePs2Y(float ps2X, float ps2Z, float ps2Y)
    {
        float minFloorY = -20f;
        if (ps2X >= 3800f && ps2X <= 5200f && ps2Z >= 18300f && ps2Z <= 19700f)
            minFloorY = -100f;
        if (ps2Y > minFloorY) ps2Y = minFloorY;
        if (ps2Y < -950f) ps2Y = -950f;
        return ps2Y;
    }

    /// <summary>Retail story flags gating Filgaia Overworld airborne Actor 50 spawn (<c>0x001C549C</c>) and Lombardia proximity repel (<c>0x00139B90..0x00139C68</c>).</summary>
    public const int AirborneActor50StartFlag = 123;
    public const int AirborneActor50EndFlag = 124;
    public const int AirborneActor50ClearedFlag = 1908;
    public const int LombardiaRepelSfxId = 16393; // 0x4009 (SCUS_972.03 0x00139C68)
    public const float LombardiaRepelSpeed = 45f; // 0x42340000 (SCUS_972.03 0x00139C44)

    /// <summary>True when Filgaia Overworld airborne Actor 50 is active (<c>SCUS_972.03 0x001C549C..0x001C54D0</c>: <c>Flag[123] != 0 &amp;&amp; Flag[124] == 0 &amp;&amp; Flag[1908] == 0</c>).</summary>
    public bool IsAirborneActor50Spawned =>
        ReadFlagSafe(AirborneActor50StartFlag) && !ReadFlagSafe(AirborneActor50EndFlag) && !ReadFlagSafe(AirborneActor50ClearedFlag);

    /// <summary>
    /// Retail Lombardia airborne Actor 50 proximity repel check (<c>SCUS_972.03 0x00139B90..0x00139C68</c>):
    /// active when <c>Flag[123] != 0 &amp;&amp; Flag[1908] == 0</c>, repelling Lombardia when horizontal distance &lt; 100u and |dY| &lt; 100u.
    /// </summary>
    public bool IsLombardiaRepelledByActor50(float lombX, float lombY, float lombZ, float actor50X, float actor50Y, float actor50Z)
    {
        if (!ReadFlagSafe(AirborneActor50StartFlag) || ReadFlagSafe(AirborneActor50ClearedFlag)) return false;
        float dx = lombX - actor50X;
        float dz = lombZ - actor50Z;
        return dx * dx + dz * dz < 100f * 100f && MathF.Abs(lombY - actor50Y) < 100f;
    }

    /// <summary>Retail Lombardia Overworld homing shot lock-on &amp; impact constants (<c>SCUS_972.03 0x001EC990..0x001ECD40</c>).</summary>
    public const float LombardiaShotMinLockRangePs2 = 700f;      // 0x442F0000 (0x1ECA84)
    public const float LombardiaShotMaxLockRangePs2 = 3500f;     // 0x455AC000 (0x1ECA68)
    public const float LombardiaShotMaxLockAngleRad = 0.5235988f; // 0x3F060A92 = 30 deg (0x1ECA38)
    public const float LombardiaShotHitRadiusDefaultPs2 = 100f;  // 0x1ECC2C
    public const float LombardiaShotHitRadiusActor50Ps2 = 40f;   // 0x1ECC34
    public const float LombardiaShotHitMinDeltaYPs2 = -250f;     // 0x1ECC58
    public const float LombardiaShotHitMaxDeltaYPs2 = 46f;       // 0x1ECC50

    /// <summary>
    /// Selects the nearest active Filgaia Overworld target for Lombardia's homing Dragon Cannon lock-on
    /// (<c>SCUS_972.03 0x001EC990..0x001ECAE8</c>): matches active actors with <c>ActorId == 50</c>, <c>ActorId == 196</c>,
    /// or <c>TransitionFlags &amp; 1 != 0</c> within <c>±30°</c> of Lombardia's heading and XZ distance in <c>(700u, 3500u)</c>.
    /// Returns the locked actor's <see cref="Wild3StageActorDef.ActorId"/>, or <c>-1</c>.
    /// </summary>
    public static int FindRetailLombardiaShotTarget(
        float lombPs2X,
        float lombPs2Z,
        float forwardPs2X,
        float forwardPs2Z,
        IEnumerable<(Wild3StageActorDef Def, float WorldX, float WorldZ, bool Active)> actors)
    {
        float fwdLen = MathF.Sqrt(forwardPs2X * forwardPs2X + forwardPs2Z * forwardPs2Z);
        if (fwdLen <= 1e-6f) return -1;
        float fx = forwardPs2X / fwdLen;
        float fz = forwardPs2Z / fwdLen;
        float cosLimit = MathF.Cos(LombardiaShotMaxLockAngleRad);
        float bestDist = LombardiaShotMaxLockRangePs2;
        int bestActorId = -1;
        foreach (var (def, ax, az, active) in actors)
        {
            if (!active) continue;
            if (def.ActorId != 50 && def.ActorId != 196 && !def.ReactsToLombardiaShot) continue;
            float dx = ax - lombPs2X;
            float dz = az - lombPs2Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist <= LombardiaShotMinLockRangePs2 || dist >= bestDist) continue;
            float cosAng = (dx * fx + dz * fz) / dist;
            if (cosAng < cosLimit) continue;
            bestDist = dist;
            bestActorId = def.ActorId;
        }
        return bestActorId;
    }

    /// <summary>
    /// Evaluates Lombardia Overworld Dragon Cannon impact against active Overworld actors
    /// (<c>SCUS_972.03 0x001ECAF0..0x001ECD40</c>): tests <c>TransitionFlags &amp; 1</c> actors within
    /// <c>|dx| &lt; r &amp;&amp; |dz| &lt; r &amp;&amp; dy in [-250, 46)</c> (<c>r = 40u</c> for Actor 50, <c>100u</c> otherwise),
    /// resolves the retail impact SFX (<c>8208</c> on Actor 50 or non-<c>0x8000</c> Actor 196, <c>8207</c> on visible Telepath Towers),
    /// decides whether <c>StartEvent(actorId, 2031)</c> fires (Actor 50 gated by <c>Flag[1908] == 0</c>), and sets <c>Flag[def.Flag1] = 1</c>.
    /// </summary>
    public (int ActorId, int ImpactSfxId, bool TriggerEvent2031) EvaluateRetailLombardiaShotHit(
        float shotPs2X,
        float shotPs2Y,
        float shotPs2Z,
        IEnumerable<(Wild3StageActorDef Def, float WorldX, float WorldY, float WorldZ, bool Active)> actors)
    {
        foreach (var (def, ax, ay, az, active) in actors)
        {
            if (!active || !def.ReactsToLombardiaShot) continue;
            float radius = def.ActorId == 50 ? LombardiaShotHitRadiusActor50Ps2 : LombardiaShotHitRadiusDefaultPs2;
            float dx = MathF.Abs(ax - shotPs2X);
            float dz = MathF.Abs(az - shotPs2Z);
            float dy = ay - shotPs2Y;
            if (dx >= radius || dz >= radius || dy < LombardiaShotHitMinDeltaYPs2 || dy >= LombardiaShotHitMaxDeltaYPs2)
                continue;
            bool visibleFlag = (def.Flags & unchecked((short)0x8000)) != 0;
            int sfxId = -1;
            bool triggerEvent = false;
            if (visibleFlag)
            {
                if (def.ActorId == 50)
                {
                    sfxId = Wild3Executable.LombardiaShotHitSpecialSfxId; // 8208 (0x2010)
                    triggerEvent = !ReadFlagSafe(AirborneActor50ClearedFlag);
                }
                else
                {
                    sfxId = Wild3Executable.LombardiaShotHitTowerSfxId; // 8207 (0x200F)
                    triggerEvent = true;
                }
            }
            else if (def.ActorId == 196)
            {
                sfxId = Wild3Executable.LombardiaShotHitSpecialSfxId; // 8208 (0x2010)
                triggerEvent = true;
            }
            if (def.Flag1 >= 0) SetFlagSafe(def.Flag1, 1);
            return (def.ActorId, sfxId, triggerEvent);
        }
        return (-1, -1, false);
    }

    /// <summary>
    /// Retail field hazard / dungeon trap percentage HP damage (<c>SCUS_972.03 0x00230E88..0x00230F38</c>):
    /// deducts <c>max(1, hp * hpPercent / 100)</c> from each active party member with <c>hp &gt;= 2</c>
    /// (leaving 1 HP untouched and clamping negative values to 1 HP). Returns the active leader's damage taken.
    /// </summary>
    /// <summary>Retail common-event flag fired on the first damaging field hazard (<c>SCUS_972.03 0x0023114C</c>).</summary>
    public const int FieldHazardCommonEventFlag = 2014;
    /// <summary>Retail one-shot tutorial guard flag set alongside <see cref="FieldHazardCommonEventFlag"/> (<c>SCUS_972.03 0x00231134..0x00231144</c>).</summary>
    public const int FirstFieldHazardSeenFlag = 2019;

    public int ApplyRetailFieldHazardDamage(int hpPercent)
    {
        if (hpPercent <= 0) return 0;
        int leaderDamage = 0;
        int activeCount = Math.Min(4, _party.Count);
        int leaderIdx = ActiveLeaderIndex;
        for (int i = 0; i < activeCount; i++)
        {
            Wild3PartyMember m = _party[i];
            int cur = m.Hp;
            int dmg = cur * hpPercent / 100;
            if (dmg == 0 && cur >= 2) dmg = 1;
            int next = cur - dmg;
            if (next < 0) next = 1;
            m.Hp = next;
            if (i == leaderIdx) leaderDamage = dmg;
        }
        return leaderDamage;
    }

    /// <summary>Retail story flag (<c>SCUS_972.03 0x0018E23C / 0x0018EF38 / 0x001873D4</c>) unlocking MTC EXP gain, <c>#47 MTC Recovery</c>, and MTC HUD display.</summary>
    public const int RetailMtcUnlockedFlag = 3002;

    /// <summary>True when <see cref="RetailMtcUnlockedFlag"/> (<c>Flag[3002]</c>) is set.</summary>
    public bool IsMtcSystemUnlocked => ReadFlagSafe(RetailMtcUnlockedFlag);

    /// <summary>
    /// Retail battle-entry special global event intercept (<c>SCUS_972.03 0x001E0218..0x001E0374</c>):
    /// checks Black Box (<c>Flag[659] != 0 &amp;&amp; V[106] &lt; 99 &amp;&amp; F#150</c> -&gt; event <c>2025</c>),
    /// first Overworld Sandcraft battle (<c>Flag[1956] == 0</c> -&gt; sets <c>Flag[1956]</c>, event <c>1955</c>),
    /// and special Overworld encounters (<c>F#154 -&gt; 2028</c>, <c>F#157 -&gt; 2026</c>, <c>F#155 -&gt; 2027</c>,
    /// <c>F#63 -&gt; 2029</c> setting <c>Flag[1970]</c> when <paramref name="flag1970Suppressed"/> is false).
    /// Returns the global event ID, or <c>-1</c> when normal battle entry should proceed.
    /// </summary>
    public int ResolveRetailSpecialEncounterEvent(
        int formationId,
        bool isOverworld,
        bool onSandcraft,
        int blackBoxCountV106 = 0,
        bool flag1970Suppressed = false)
    {
        if (ReadFlagSafe(659) && blackBoxCountV106 < 99 && formationId == 150)
            return 2025;
        if (!isOverworld)
            return -1;
        if (onSandcraft && !ReadFlagSafe(1956))
        {
            if (1956 < _values.Length) _values[1956] = 1;
            return 1955;
        }
        if (formationId == 154) return 2028;
        if (formationId == 157) return 2026;
        if (formationId == 155) return 2027;
        if (formationId == 63)
        {
            if (!flag1970Suppressed && 1970 < _values.Length) _values[1970] = 1;
            return 2029;
        }
        return -1;
    }

    /// <summary>Retail script register <c>V[121]</c> (<c>SCUS_972.03 0x00177708</c>) receiving the active map slice on common-event dispatch.</summary>
    public const int CommonEventSliceRegister = 121;
    /// <summary>First retail battle-local script register (<c>V[45]..V[59]</c>, <c>SCUS_972.03 0x001E0388..0x001E03FC</c>) zeroed on every battle entry.</summary>
    public const int BattleLocalRegisterStart = 45;
    /// <summary>Count of consecutive battle-local script registers (<c>V[45]..V[59]</c>) zeroed on battle entry.</summary>
    public const int BattleLocalRegisterCount = 15;

    private static readonly int[] RetailTransientCommonEventFlags =
        [2002, 2004, 2005, 2007, 2010, 2011, 2012, 2013, 2014, 2020, 2021, 2024, 2025, 2030];

    /// <summary>Most recent retail common-event flag dispatched via <see cref="TriggerRetailCommonEvent"/>, or <c>-1</c>.</summary>
    public int LastTriggeredCommonEventFlag { get; private set; } = -1;

    /// <summary>
    /// Executes the retail common/global event trigger latch (<c>SCUS_972.03 0x00177650..0x00177718</c>):
    /// clears the 14 transient common-event flags (<c>2002, 2004, 2005, 2007, 2010..2014, 2020, 2021, 2024, 2025, 2030</c>),
    /// sets <c>Flag[eventFlagId] = 1</c> when non-negative, and records <c>V[121] = currentStageSlice</c>.
    /// </summary>
    public void TriggerRetailCommonEvent(int eventFlagId, int currentStageSlice = -1)
    {
        foreach (int flag in RetailTransientCommonEventFlags)
            if (flag < _values.Length) _values[flag] = 0;
        if (eventFlagId >= 0 && eventFlagId < _values.Length)
            _values[eventFlagId] = 1;
        if (currentStageSlice >= 0 && CommonEventSliceRegister < ScriptRegisters.Count)
            ScriptRegisters[CommonEventSliceRegister] = currentStageSlice;
        LastTriggeredCommonEventFlag = eventFlagId;
    }

    /// <summary>
    /// Zeroes retail battle-local script registers <c>V[45]..V[59]</c> (<c>SCUS_972.03 0x001E0388..0x001E03FC</c>,
    /// <c>-19676(0x67)..-19620(0x67)</c>) upon normal battle entry.
    /// </summary>
    public void ClearBattleLocalRegisters()
    {
        int end = Math.Min(BattleLocalRegisterStart + BattleLocalRegisterCount, ScriptRegisters.Count);
        for (int i = BattleLocalRegisterStart; i < end; i++)
            ScriptRegisters[i] = 0;
    }

    public int AdvanceMtcRecoverySteps(int stepDelta)
    {
        if (stepDelta <= 0) return 0;
        // SCUS_972.03 0x0018EF38..0x0018EF44: MTC Recovery requires Flag[3002] != 0 on full retail flag arrays.
        if (_values.Length > RetailMtcUnlockedFlag && !IsMtcSystemUnlocked) return 0;
        int restored = 0;
        for (int i = 0; i < _party.Count; i++)
        {
            if (!IsPartyMemberInActiveSlots(i)) continue; // SCUS_972.03 0x0018EF4C..0x0018EF64: active party slots 0x6648A0[0..3]
            Wild3PartyMember m = _party[i];
            int threshold = RetailMtcRecoveryThreshold(GetEffectivePersonalSkillRank(m, Wild3PersonalSkill.MtcRecovery));
            if (threshold <= 0)
            {
                m.MtcStepAccumulator = 0;
                continue;
            }
            m.MtcStepAccumulator += stepDelta;
            if (m.MtcStepAccumulator >= threshold)
            {
                m.MtcStepAccumulator = 0;
                if (m.Mtc < m.MaxMtc)
                {
                    m.Mtc++;
                    restored++;
                }
            }
        }
        return restored;
    }

    /// <summary>
    /// Retail MTC EXP threshold for growth rank <paramref name="mtcGrowthLevel"/> (<c>SCUS_972.03 0x0018E338..0x0018E36C</c>):
    /// <c>(expWith0[rank + 1] - expWith0[rank]) * 100</c> against <c>0x004DBB30</c> (700 at rank 0, 1,900 at rank 1, 3,700 at rank 2...).
    /// </summary>
    public static long RetailMtcLevelUpThreshold(int mtcGrowthLevel, IReadOnlyList<int> experienceTable)
    {
        int rank = Math.Max(0, mtcGrowthLevel);
        if (experienceTable is { Count: > 0 })
        {
            int prev = rank <= 0 ? 0 : (rank - 1 < experienceTable.Count ? experienceTable[rank - 1] : experienceTable[^1]);
            int next = rank < experienceTable.Count ? experienceTable[rank] : experienceTable[^1];
            long delta = Math.Max(0, next - prev);
            return delta > 0 ? delta * 100L : long.MaxValue;
        }
        // Fallback cubic delta matching SCUS_972.03 0x004DBB30 when disc table is not loaded (rank 0 -> 700, rank 1 -> 1900, rank 2 -> 3700)
        long r1 = rank + 1L;
        long r0 = rank;
        long d = (r1 * r1 * r1 + 6L * r1) - (r0 * r0 * r0 + 6L * r0);
        return d * 100L;
    }

    /// <summary>
    /// Awards retail Guardian-Summon kill MTC EXP (<c>SCUS_972.03 0x002005AC -> 0x0018E220</c>):
    /// <c>max(1, (slainEnemyLevel * 100) / actor.Level)</c> when <see cref="Wild3PartyMember.MaxMtc"/> is below 100.
    /// </summary>
    public static int AddMtcExp(Wild3PartyMember member, int slainEnemyLevel)
    {
        if (member is null || member.MaxMtc >= Wild3PartyMember.MaxMtcCap) return 0;
        int enemyLv = Math.Max(1, slainEnemyLevel);
        int actorLv = Math.Max(1, member.Level);
        int gain = Math.Max(1, (enemyLv * 100) / actorLv);
        member.MtcExp = (int)Math.Min(int.MaxValue, (long)member.MtcExp + gain);
        return gain;
    }

    /// <summary>
    /// Instance retail Guardian-Summon kill MTC EXP award (<c>SCUS_972.03 0x0018E220..0x0018E2DC</c>):
    /// enforces <see cref="RetailMtcUnlockedFlag"/> (<c>Flag[3002] != 0</c>) on full retail flag arrays before
    /// delegating to <see cref="AddMtcExp"/>.
    /// </summary>
    public int AwardMtcExp(Wild3PartyMember member, int slainEnemyLevel)
    {
        if (_values.Length > RetailMtcUnlockedFlag && !IsMtcSystemUnlocked) return 0;
        return AddMtcExp(member, slainEnemyLevel);
    }

    /// <summary>
    /// Evaluates post-battle MTC level-ups (<c>SCUS_972.03 0x00234968 -> 0x0018E2E0</c>):
    /// increments <see cref="Wild3PartyMember.Mtc"/>, <see cref="Wild3PartyMember.MaxMtc"/>, and <see cref="Wild3PartyMember.MtcGrowthLevel"/>
    /// while <see cref="Wild3PartyMember.MtcExp"/> meets <see cref="RetailMtcLevelUpThreshold"/> and <c>MaxMtc &lt; 100</c>.
    /// </summary>
    public int CheckAndApplyMtcLevelUp(Wild3PartyMember member)
    {
        if (member is null) return 0;
        int gained = 0;
        while (member.MaxMtc < Wild3PartyMember.MaxMtcCap)
        {
            long threshold = RetailMtcLevelUpThreshold(member.MtcGrowthLevel, ExperienceTable);
            if (threshold <= 0 || member.MtcExp < threshold) break;
            member.MaxMtc++;
            member.Mtc = Math.Min(Wild3PartyMember.MaxMtcCap, member.Mtc + 1);
            member.MtcGrowthLevel++;
            gained++;
        }
        return gained;
    }

    /// <summary>
    /// Retail <c>#57 Disarm</c> trap disarm threshold (<c>SCUS_972.03</c> <c>0x00232854..0x00232904</c>):
    /// disarms when <c>rand() % 8 &lt;= luckTier + disarmRank</c> (100% at <c>luckTier + disarmRank &gt;= 7</c>).
    /// </summary>
    public static int RetailDisarmThreshold(int disarmRank, int luckTier = 2) =>
        Math.Clamp(luckTier, 0, 4) + Math.Clamp(disarmRank, 0, 4);

    /// <summary>
    /// Attempts to disarm a trapped treasure chest using <paramref name="memberIndex"/>'s Luck + <c>#54 Luck Boost</c>
    /// and <c>#57 Disarm</c> rank (<c>SCUS_972.03</c> <c>0x00232854..0x00232904</c>).
    /// </summary>
    public bool TryDisarmChestTrap(int memberIndex, Random? rng = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        int luckTier = Math.Clamp((int)m.Luck + Math.Max(0, GetEffectivePersonalSkillRank(m, Wild3PersonalSkill.LuckBoost)), 0, 4);
        int roll = (rng ?? Random.Shared).Next(8);
        return roll <= RetailDisarmThreshold(GetEffectivePersonalSkillRank(m, Wild3PersonalSkill.Disarm), luckTier);
    }

    /// <summary>
    /// Retail trapped-chest damage (<c>SCUS_972.03</c> <c>0x00231AD8</c>, <c>0x00231C20</c>):
    /// <c>(hp - 1) / 2</c> (halves HP above 1, always non-lethal).
    /// </summary>
    public static int RetailChestTrapDamage(int currentHp) => currentHp <= 1 ? 0 : (currentHp - 1) / 2;

    /// <summary>Applies retail trapped-chest damage (<c>0x231AD8</c>) to <paramref name="memberIndex"/>, returning HP lost.</summary>
    public int ApplyChestTrapDamage(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || m.Hp <= 1) return 0;
        int dmg = RetailChestTrapDamage(m.Hp);
        m.Hp = Math.Max(1, m.Hp - dmg);
        return dmg;
    }

    /// <summary>
    /// The "!" a random battle of <paramref name="formationLevel"/> raises, as the executable judges it (0x1F8060): the
    /// Migrant Level at or above the formation's level is green and free; short of it, a gauge that covers the
    /// shortfall is white; otherwise red.
    /// </summary>
    /// <summary>
    /// Live effective Migrant Level (<c>SCUS_972.03 0x0018CEC0</c>): honors passive <see cref="Wild3ItemIds.MigrantSeal"/>
    /// items held in inventory (<see cref="RetailMigrantLevel"/>) as well as explicit <see cref="MigrantLevel"/> upgrades,
    /// capped at <see cref="MaxMigrantLevel"/> (20).
    /// </summary>
    public int EffectiveMigrantLevel => Math.Min(MaxMigrantLevel, MigrantLevel + GetItemCount(Wild3ItemIds.MigrantSeal));

    /// <summary>
    /// Classifies an encounter's Migrant exclamation mark (<c>SCUS_972.03 0x001F8038..0x001F80FC</c>):
    /// <see cref="Wild3EncounterInitiative.Ambush"/> and <see cref="Wild3EncounterInitiative.Surrounded"/> ALWAYS force
    /// an unskippable <see cref="Wild3EncounterTier.RedForced"/> regardless of Migrant Level or ECN Gauge; otherwise
    /// <c>EffectiveMigrantLevel &gt;= formationLevel</c> is green (free), shortfall covered by ECN is white, else red.
    /// </summary>
    public Wild3EncounterTier EvaluateEncounterTier(int formationLevel, Wild3EncounterInitiative initiative = Wild3EncounterInitiative.Normal)
    {
        if (initiative is Wild3EncounterInitiative.Ambush or Wild3EncounterInitiative.Surrounded)
            return Wild3EncounterTier.RedForced;
        int margin = EffectiveMigrantLevel - formationLevel;
        if (margin >= 0) return Wild3EncounterTier.GreenFree;
        return EncounterGauge + margin >= 0 ? Wild3EncounterTier.WhiteCancellable : Wild3EncounterTier.RedForced;
    }

    /// <summary>Cancels a battle of <paramref name="formationLevel"/>: free on green, the shortfall off the gauge on white, never on red/Ambush/Surrounded (<c>0x1F8038..0x1F80FC</c>).</summary>
    public bool TryCancelEncounter(int formationLevel, Wild3EncounterInitiative initiative = Wild3EncounterInitiative.Normal)
    {
        Wild3EncounterTier tier = EvaluateEncounterTier(formationLevel, initiative);
        if (tier == Wild3EncounterTier.RedForced) return false;
        if (tier == Wild3EncounterTier.WhiteCancellable)
            EncounterGauge -= formationLevel - EffectiveMigrantLevel;
        return true;
    }

    /// <summary>Returns the current learned + Medium-Gear rank of <paramref name="skill"/> on <paramref name="memberIndex"/>.</summary>
    public int GetPersonalSkillRank(int memberIndex, Wild3PersonalSkill skill) =>
        TryGetPartyMember(memberIndex, out Wild3PartyMember m) ? GetPersonalSkillRank(m, skill) : 0;

    /// <summary>Returns only the PS-point learned rank (excluding Medium-attached Gears) of <paramref name="skill"/> on <paramref name="member"/>.</summary>
    public static int GetLearnedPersonalSkillRank(Wild3PartyMember member, Wild3PersonalSkill skill)
    {
        Wild3PartyMember m = member;
        return skill switch
        {
            Wild3PersonalSkill.HpUp => m.HpUpRank,
            Wild3PersonalSkill.FpAdvance => m.FpAdvanceRank,
            Wild3PersonalSkill.Counter => m.CounterRank,
            Wild3PersonalSkill.Attacker => m.AttackerRank,
            Wild3PersonalSkill.Defender => m.DefenderRank,
            Wild3PersonalSkill.Sorcery => m.SorceryRank,
            Wild3PersonalSkill.Resister => m.ResisterRank,
            Wild3PersonalSkill.Initiative => m.InitiativeRank,
            Wild3PersonalSkill.StatusLock => m.StatusLockRank,
            Wild3PersonalSkill.GreenThumb => m.GreenThumbRank,
            Wild3PersonalSkill.GellaBoost => m.GellaBoostRank,
            Wild3PersonalSkill.ExpBoost => m.ExpBoostRank,
            Wild3PersonalSkill.ClearMind => m.ClearMindRank,
            Wild3PersonalSkill.EagleEye => m.EagleEyeRank,
            Wild3PersonalSkill.Lifebringer => m.LifebringerRank,
            Wild3PersonalSkill.AttBlocker => m.AttBlockerRank,
            Wild3PersonalSkill.Resurrection => m.ResurrectionRank,
            Wild3PersonalSkill.FpSave => m.FpSaveRank,
            Wild3PersonalSkill.Regeneration => m.RegenerationRank,
            Wild3PersonalSkill.Restoration => m.RestorationRank,
            Wild3PersonalSkill.ArcanaBlocker => m.ArcanaBlockerRank,
            Wild3PersonalSkill.Necronomicon => m.NecronomiconRank,
            Wild3PersonalSkill.SosGuard => m.SosGuardRank,
            Wild3PersonalSkill.SosCritical => m.SosCriticalRank,
            Wild3PersonalSkill.SosRfxBoost => m.SosRfxBoostRank,
            Wild3PersonalSkill.SosFpBoost => m.SosFpBoostRank,
            Wild3PersonalSkill.SosPowerBoost => m.SosPowerBoostRank,
            Wild3PersonalSkill.ForceCharge => m.ForceChargeRank,
            Wild3PersonalSkill.LifeCharge => m.LifeChargeRank,
            Wild3PersonalSkill.LuckBoost => m.LuckBoostRank,
            Wild3PersonalSkill.Inoculation => m.InoculationRank,
            Wild3PersonalSkill.Focus => m.FocusRank,
            Wild3PersonalSkill.TotalWard => m.TotalWardRank,
            Wild3PersonalSkill.ElementalWard => m.ElementalWardRank,
            Wild3PersonalSkill.CriticalHit => m.CriticalHitRank,
            Wild3PersonalSkill.FinestArts => m.FinestArtsRank,
            Wild3PersonalSkill.AutoReload => m.AutoReloadRank,
            Wild3PersonalSkill.DefNull => m.DefNullRank,
            Wild3PersonalSkill.PowerCancel => m.PowerCancelRank,
            Wild3PersonalSkill.SosSupport => m.SosSupportRank,
            Wild3PersonalSkill.SosInvisible => m.SosInvisibleRank,
            Wild3PersonalSkill.Weakness => m.WeaknessRank,
            Wild3PersonalSkill.EcnGaugeCharge => m.EcnGaugeChargeRank,
            Wild3PersonalSkill.MtcRecovery => m.MtcRecoveryRank,
            Wild3PersonalSkill.Disarm => m.DisarmRank,
            Wild3PersonalSkill.GunHero => m.GunHeroRank,
            Wild3PersonalSkill.DiseaseWard => m.DiseaseWardRank,
            Wild3PersonalSkill.PoisonWard => m.PoisonWardRank,
            Wild3PersonalSkill.FallenWard => m.FallenWardRank,
            Wild3PersonalSkill.BronzeWard => m.BronzeWardRank,
            Wild3PersonalSkill.MiseryWard => m.MiseryWardRank,
            Wild3PersonalSkill.AmnesiaWard => m.AmnesiaWardRank,
            Wild3PersonalSkill.ConfusionWard => m.ConfusionWardRank,
            Wild3PersonalSkill.ParalysisWard => m.ParalysisWardRank,
            Wild3PersonalSkill.GlassWard => m.GlassWardRank,
            Wild3PersonalSkill.SleepWard => m.SleepWardRank,
            Wild3PersonalSkill.FireWard => m.FireWardRank,
            Wild3PersonalSkill.IceWard => m.IceWardRank,
            Wild3PersonalSkill.WindWard => m.WindWardRank,
            Wild3PersonalSkill.EarthWard => m.EarthWardRank,
            Wild3PersonalSkill.ThunderWard => m.ThunderWardRank,
            Wild3PersonalSkill.WaterWard => m.WaterWardRank,
            Wild3PersonalSkill.LightWard => m.LightWardRank,
            Wild3PersonalSkill.DarkWard => m.DarkWardRank,
            _ => 0,
        };
    }

    private static void ClearLearnedPersonalSkillRank(Wild3PartyMember m, Wild3PersonalSkill skill)
    {
        switch (skill)
        {
            case Wild3PersonalSkill.HpUp:
                if (m.HpUpRank > 0)
                {
                    m.MaxHp = Math.Max(50, m.MaxHp - m.HpUpRank * 15);
                    m.Hp = Math.Min(m.Hp, m.MaxHp);
                    m.HpUpRank = 0;
                }
                break;
            case Wild3PersonalSkill.FpAdvance: m.FpAdvanceRank = 0; break;
            case Wild3PersonalSkill.Counter: m.CounterRank = 0; break;
            case Wild3PersonalSkill.Attacker: m.AttackerRank = 0; break;
            case Wild3PersonalSkill.Defender: m.DefenderRank = 0; break;
            case Wild3PersonalSkill.Sorcery: m.SorceryRank = 0; break;
            case Wild3PersonalSkill.Resister: m.ResisterRank = 0; break;
            case Wild3PersonalSkill.Initiative: m.InitiativeRank = 0; break;
            case Wild3PersonalSkill.StatusLock: m.StatusLockRank = 0; break;
            case Wild3PersonalSkill.GreenThumb: m.GreenThumbRank = 0; break;
            case Wild3PersonalSkill.GellaBoost: m.GellaBoostRank = 0; break;
            case Wild3PersonalSkill.ExpBoost: m.ExpBoostRank = 0; break;
            case Wild3PersonalSkill.ClearMind: m.ClearMindRank = 0; break;
            case Wild3PersonalSkill.EagleEye: m.EagleEyeRank = 0; break;
            case Wild3PersonalSkill.Lifebringer: m.LifebringerRank = 0; break;
            case Wild3PersonalSkill.AttBlocker: m.AttBlockerRank = 0; break;
            case Wild3PersonalSkill.Resurrection: m.ResurrectionRank = 0; break;
            case Wild3PersonalSkill.FpSave: m.FpSaveRank = 0; break;
            case Wild3PersonalSkill.Regeneration: m.RegenerationRank = 0; break;
            case Wild3PersonalSkill.Restoration: m.RestorationRank = 0; break;
            case Wild3PersonalSkill.ArcanaBlocker: m.ArcanaBlockerRank = 0; break;
            case Wild3PersonalSkill.Necronomicon: m.NecronomiconRank = 0; break;
            case Wild3PersonalSkill.SosGuard: m.SosGuardRank = 0; break;
            case Wild3PersonalSkill.SosCritical: m.SosCriticalRank = 0; break;
            case Wild3PersonalSkill.SosRfxBoost: m.SosRfxBoostRank = 0; break;
            case Wild3PersonalSkill.SosFpBoost: m.SosFpBoostRank = 0; break;
            case Wild3PersonalSkill.SosPowerBoost: m.SosPowerBoostRank = 0; break;
            case Wild3PersonalSkill.ForceCharge: m.ForceChargeRank = 0; break;
            case Wild3PersonalSkill.LifeCharge: m.LifeChargeRank = 0; break;
            case Wild3PersonalSkill.LuckBoost: m.LuckBoostRank = 0; break;
            case Wild3PersonalSkill.Inoculation: m.InoculationRank = 0; break;
            case Wild3PersonalSkill.Focus: m.FocusRank = 0; break;
            case Wild3PersonalSkill.TotalWard: m.TotalWardRank = 0; break;
            case Wild3PersonalSkill.ElementalWard: m.ElementalWardRank = 0; break;
            case Wild3PersonalSkill.CriticalHit: m.CriticalHitRank = 0; break;
            case Wild3PersonalSkill.FinestArts: m.FinestArtsRank = 0; break;
            case Wild3PersonalSkill.AutoReload: m.AutoReloadRank = 0; break;
            case Wild3PersonalSkill.DefNull: m.DefNullRank = 0; break;
            case Wild3PersonalSkill.PowerCancel: m.PowerCancelRank = 0; break;
            case Wild3PersonalSkill.SosSupport: m.SosSupportRank = 0; break;
            case Wild3PersonalSkill.SosInvisible: m.SosInvisibleRank = 0; break;
            case Wild3PersonalSkill.Weakness: m.WeaknessRank = 0; break;
            case Wild3PersonalSkill.EcnGaugeCharge: m.EcnGaugeChargeRank = 0; break;
            case Wild3PersonalSkill.MtcRecovery: m.MtcRecoveryRank = 0; m.MtcStepAccumulator = 0; break;
            case Wild3PersonalSkill.Disarm: m.DisarmRank = 0; break;
            case Wild3PersonalSkill.GunHero: m.GunHeroRank = 0; break;
            case Wild3PersonalSkill.DiseaseWard: m.DiseaseWardRank = 0; break;
            case Wild3PersonalSkill.PoisonWard: m.PoisonWardRank = 0; break;
            case Wild3PersonalSkill.FallenWard: m.FallenWardRank = 0; break;
            case Wild3PersonalSkill.BronzeWard: m.BronzeWardRank = 0; break;
            case Wild3PersonalSkill.MiseryWard: m.MiseryWardRank = 0; break;
            case Wild3PersonalSkill.AmnesiaWard: m.AmnesiaWardRank = 0; break;
            case Wild3PersonalSkill.ConfusionWard: m.ConfusionWardRank = 0; break;
            case Wild3PersonalSkill.ParalysisWard: m.ParalysisWardRank = 0; break;
            case Wild3PersonalSkill.GlassWard: m.GlassWardRank = 0; break;
            case Wild3PersonalSkill.SleepWard: m.SleepWardRank = 0; break;
            case Wild3PersonalSkill.FireWard: m.FireWardRank = 0; break;
            case Wild3PersonalSkill.IceWard: m.IceWardRank = 0; break;
            case Wild3PersonalSkill.WindWard: m.WindWardRank = 0; break;
            case Wild3PersonalSkill.EarthWard: m.EarthWardRank = 0; break;
            case Wild3PersonalSkill.ThunderWard: m.ThunderWardRank = 0; break;
            case Wild3PersonalSkill.WaterWard: m.WaterWardRank = 0; break;
            case Wild3PersonalSkill.LightWard: m.LightWardRank = 0; break;
            case Wild3PersonalSkill.DarkWard: m.DarkWardRank = 0; break;
        }
    }

    /// <summary>Returns the current learned + Medium-Gear rank of <paramref name="skill"/> on <paramref name="member"/>.</summary>
    public int GetPersonalSkillRank(Wild3PartyMember member, Wild3PersonalSkill skill) =>
        GetLearnedPersonalSkillRank(member, skill) + GetMediumAttachedSkillRank(member, skill);

    /// <summary>
    /// Returns all mapped retail Personal Skills (<c>SCUS_972.03 0x004DDBF0</c>, 0..59) ordered by retail record index
    /// with live current rank, max rank, PS point cost, and Auto-Allocate category for Camp Manual allocation.
    /// </summary>
    public List<Wild3PersonalSkillOption> GetAvailablePersonalSkills(
        int memberIndex,
        IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        var list = new List<Wild3PersonalSkillOption>();
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return list;
        foreach (Wild3PersonalSkill sk in Enum.GetValues<Wild3PersonalSkill>())
        {
            int recIdx = PersonalSkillRecordIndex(sk);
            if (recIdx < 0) continue;
            // SCUS_972.03 0x0018E920..0x0018E930: Camp PS allocation tracks learned rank (434+psId), not Medium Gear count.
            int rank = GetLearnedPersonalSkillRank(m, sk);
            int maxRank = 5;
            int cost = 1;
            byte cat = 0;
            if (personalSkills is not null && recIdx < personalSkills.Count)
            {
                Wild3PersonalSkillRecord rec = personalSkills[recIdx];
                maxRank = Math.Max(1, (int)rec.MaxRank);
                cost = Math.Max(1, (int)rec.PsCost);
                cat = rec.Category;
            }
            list.Add(new Wild3PersonalSkillOption(sk, recIdx, rank, maxRank, cost, cat));
        }
        list.Sort((a, b) => a.RecordIndex.CompareTo(b.RecordIndex));
        return list;
    }

    public List<(Wild3PersonalSkill Skill, int Rank, int RecordIndex)> GetLearnedPersonalSkills(int memberIndex)
    {
        var learned = new List<(Wild3PersonalSkill, int, int)>();
        if (memberIndex < 0 || memberIndex >= Party.Count) return learned;
        foreach (Wild3PersonalSkill sk in Enum.GetValues<Wild3PersonalSkill>())
        {
            int rank = GetEffectivePersonalSkillRank(memberIndex, sk);
            if (rank > 0) learned.Add((sk, rank, PersonalSkillRecordIndex(sk)));
        }
        return learned;
    }

    public int GetEffectivePersonalSkillRank(int memberIndex, Wild3PersonalSkill skill, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null) =>
        TryGetPartyMember(memberIndex, out Wild3PartyMember m) ? GetEffectivePersonalSkillRank(m, skill, personalSkills) : 0;

    /// <summary>
    /// Retail effective Personal Skill rank (<c>SCUS_972.03 0x0018ED30..0x0018EDE8</c>, <c>0x0018EC90</c>):
    /// returns learned rank (capped at retail <c>0x004DDBF0</c> <c>MaxRank</c>), and when <c>#59 Gun Hero</c> is learned,
    /// boosts ONLY skills currently slotted on an equipped Medium (3 innate + 5 attached Gears) to their retail <c>MaxRank</c>.
    /// </summary>
    public int GetEffectivePersonalSkillRank(Wild3PartyMember member, Wild3PersonalSkill skill, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        int rank = GetPersonalSkillRank(member, skill);
        int psIdx = PersonalSkillRecordIndex(skill);
        IReadOnlyList<Wild3PersonalSkillRecord>? records = personalSkills ?? (PersonalSkillRecords.Count > 0 ? PersonalSkillRecords : null);
        int maxRank = (records is not null && psIdx >= 0 && psIdx < records.Count && records[psIdx].MaxRank > 0)
            ? records[psIdx].MaxRank
            : 0;
        if (maxRank > 0 && rank > maxRank)
            rank = maxRank;
        if (skill == Wild3PersonalSkill.GunHero || GetPersonalSkillRank(member, Wild3PersonalSkill.GunHero) <= 0) return rank;
        // SCUS_972.03 0x0018EC90..0x0018EDE8: #59 Gun Hero calls 0x0018EC90 (HasPersonalSkillOnEquippedMedium);
        // skills NOT present on any currently equipped Medium fall through to 0x0018EDD8 and keep their learned rank.
        if (!HasPersonalSkillOnEquippedMedium(member, psIdx)) return rank;
        return maxRank > 0 ? maxRank : rank;
    }

    /// <summary>Formats all effective Personal Skill ranks (learned + Medium Gears + Gun Hero) on <paramref name="memberIndex"/>.</summary>
    public string FormatEffectivePersonalSkills(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return "None";
        var tags = new List<string>();
        foreach (Wild3PersonalSkill sk in Enum.GetValues<Wild3PersonalSkill>())
        {
            int rank = GetEffectivePersonalSkillRank(m, sk);
            if (rank <= 0) continue;
            string code = sk switch
            {
                Wild3PersonalSkill.HpUp => "HP",
                Wild3PersonalSkill.FpAdvance => "FP",
                Wild3PersonalSkill.Counter => "CTR",
                Wild3PersonalSkill.Attacker => "ATK",
                Wild3PersonalSkill.Defender => "DEF",
                Wild3PersonalSkill.Sorcery => "MAG",
                Wild3PersonalSkill.Resister => "RES",
                Wild3PersonalSkill.Initiative => "RFX",
                Wild3PersonalSkill.StatusLock => "WARD",
                Wild3PersonalSkill.GreenThumb => "GRN",
                Wild3PersonalSkill.GellaBoost => "G",
                Wild3PersonalSkill.ExpBoost => "EXP",
                Wild3PersonalSkill.ClearMind => "VIT",
                Wild3PersonalSkill.EagleEye => "EYE",
                Wild3PersonalSkill.Lifebringer => "LIFE",
                Wild3PersonalSkill.AttBlocker => "BLK",
                Wild3PersonalSkill.Resurrection => "RESUR",
                Wild3PersonalSkill.FpSave => "FPS",
                Wild3PersonalSkill.Regeneration => "REGEN",
                Wild3PersonalSkill.Restoration => "REST",
                Wild3PersonalSkill.ArcanaBlocker => "ABLK",
                Wild3PersonalSkill.Necronomicon => "NEC",
                Wild3PersonalSkill.SosGuard => "SG",
                Wild3PersonalSkill.SosCritical => "SCRT",
                Wild3PersonalSkill.SosRfxBoost => "SRFX",
                Wild3PersonalSkill.SosFpBoost => "SFP",
                Wild3PersonalSkill.SosPowerBoost => "SPWR",
                Wild3PersonalSkill.ForceCharge => "FCHG",
                Wild3PersonalSkill.LifeCharge => "LCHG",
                Wild3PersonalSkill.LuckBoost => "LCK",
                Wild3PersonalSkill.Inoculation => "INOC",
                Wild3PersonalSkill.Focus => "FOC",
                Wild3PersonalSkill.TotalWard => "TWRD",
                Wild3PersonalSkill.ElementalWard => "EWRD",
                Wild3PersonalSkill.CriticalHit => "CRIT",
                Wild3PersonalSkill.FinestArts => "FA",
                Wild3PersonalSkill.AutoReload => "ARLD",
                Wild3PersonalSkill.DefNull => "DNULL",
                Wild3PersonalSkill.PowerCancel => "PCNC",
                Wild3PersonalSkill.SosSupport => "SSUP",
                Wild3PersonalSkill.SosInvisible => "SINV",
                Wild3PersonalSkill.Weakness => "WEAK",
                Wild3PersonalSkill.EcnGaugeCharge => "ECN",
                Wild3PersonalSkill.MtcRecovery => "MTC",
                Wild3PersonalSkill.Disarm => "DSRM",
                Wild3PersonalSkill.GunHero => "HERO",
                Wild3PersonalSkill.DiseaseWard => "DISW",
                Wild3PersonalSkill.PoisonWard => "POIW",
                Wild3PersonalSkill.FallenWard => "FALW",
                Wild3PersonalSkill.BronzeWard => "BRZW",
                Wild3PersonalSkill.MiseryWard => "MISW",
                Wild3PersonalSkill.AmnesiaWard => "AMNW",
                Wild3PersonalSkill.ConfusionWard => "CNFW",
                Wild3PersonalSkill.ParalysisWard => "PARW",
                Wild3PersonalSkill.GlassWard => "GLSW",
                Wild3PersonalSkill.SleepWard => "SLPW",
                Wild3PersonalSkill.FireWard => "FIRW",
                Wild3PersonalSkill.IceWard => "ICEW",
                Wild3PersonalSkill.WindWard => "WNDW",
                Wild3PersonalSkill.EarthWard => "ERTW",
                Wild3PersonalSkill.ThunderWard => "THNW",
                Wild3PersonalSkill.WaterWard => "WTRW",
                Wild3PersonalSkill.LightWard => "LGTW",
                Wild3PersonalSkill.DarkWard => "DRKW",
                _ => sk.ToString(),
            };
            tags.Add($"{code}+{rank}");
        }
        return tags.Count > 0 ? string.Join(" ", tags) : "None";
    }

    /// <summary>Spends 1 PS Point on <paramref name="memberIndex"/> to rank up the lowest-ranked Personal Skill across all 13 retail skills.</summary>
    public Wild3PersonalSkill? LearnBalancedPersonalSkill(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || m.PsPoints <= 0) return null;
        ReadOnlySpan<Wild3PersonalSkill> order = [
            Wild3PersonalSkill.Attacker, Wild3PersonalSkill.Defender, Wild3PersonalSkill.HpUp, Wild3PersonalSkill.FpAdvance,
            Wild3PersonalSkill.Counter, Wild3PersonalSkill.Sorcery, Wild3PersonalSkill.Resister, Wild3PersonalSkill.Initiative,
            Wild3PersonalSkill.StatusLock, Wild3PersonalSkill.GreenThumb, Wild3PersonalSkill.GellaBoost, Wild3PersonalSkill.ExpBoost,
            Wild3PersonalSkill.ClearMind
        ];
        Wild3PersonalSkill best = order[0];
        int minRank = int.MaxValue;
        foreach (Wild3PersonalSkill sk in order)
        {
            int r = GetLearnedPersonalSkillRank(m, sk);
            if (r < minRank) { minRank = r; best = sk; }
        }
        return LearnPersonalSkill(memberIndex, best) ? best : null;
    }

    /// <summary>Active retail Personal Skill Auto-Allocation category (<c>Average / Attack / Defense / Elemental / Status</c>).</summary>
    public Wild3PersonalSkillAutoCategory PersonalSkillAutoCategory { get; set; } = Wild3PersonalSkillAutoCategory.Average;

    /// <summary>Cycles <see cref="PersonalSkillAutoCategory"/> through all five retail categories (<c>0x002E3610..0x002E3620</c>).</summary>
    public Wild3PersonalSkillAutoCategory CyclePersonalSkillAutoCategory()
    {
        PersonalSkillAutoCategory = (Wild3PersonalSkillAutoCategory)(((int)PersonalSkillAutoCategory + 1) % 5);
        return PersonalSkillAutoCategory;
    }

    /// <summary>
    /// Spends 1 PS Point on <paramref name="memberIndex"/> according to the selected retail Auto-Allocation category
    /// (<c>SCUS_972.03 0x002E3610..0x002E3620</c>: Average, Attack, Defense, Elemental, Status).
    /// </summary>
    public Wild3PersonalSkill? AutoAllocatePersonalSkill(
        int memberIndex,
        Wild3PersonalSkillAutoCategory category,
        IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || m.PsPoints <= 0) return null;
        if (category == Wild3PersonalSkillAutoCategory.Average)
            return LearnBalancedPersonalSkill(memberIndex);
        if (personalSkills is { Count: >= 60 })
        {
            Wild3PersonalSkill? discBest = null;
            int discMin = int.MaxValue;
            foreach (Wild3PersonalSkill sk in Enum.GetValues<Wild3PersonalSkill>())
            {
                int recIdx = PersonalSkillRecordIndex(sk);
                if (recIdx < 0 || recIdx >= personalSkills.Count) continue;
                if (personalSkills[recIdx].Category != (byte)category) continue;
                // SCUS_972.03 0x0022A5D4..0x0022A5F4: PS allocation caps against learned rank (434+psId), not Gear count.
                int r = GetLearnedPersonalSkillRank(m, sk);
                if (r >= personalSkills[recIdx].MaxRank) continue;
                if (r < discMin) { discMin = r; discBest = sk; }
            }
            if (discBest is { } picked && LearnPersonalSkill(memberIndex, picked, personalSkills))
                return picked;
        }
        ReadOnlySpan<Wild3PersonalSkill> order = category switch
        {
            Wild3PersonalSkillAutoCategory.Attack => [
                Wild3PersonalSkill.Attacker, Wild3PersonalSkill.Counter, Wild3PersonalSkill.FpAdvance,
                Wild3PersonalSkill.CriticalHit, Wild3PersonalSkill.Sorcery, Wild3PersonalSkill.DefNull,
            ],
            Wild3PersonalSkillAutoCategory.Defense => [
                Wild3PersonalSkill.Defender, Wild3PersonalSkill.HpUp, Wild3PersonalSkill.Resister,
                Wild3PersonalSkill.AttBlocker, Wild3PersonalSkill.Regeneration, Wild3PersonalSkill.Resurrection,
            ],
            Wild3PersonalSkillAutoCategory.Elemental => [
                Wild3PersonalSkill.ElementalWard, Wild3PersonalSkill.Sorcery, Wild3PersonalSkill.Resister,
                Wild3PersonalSkill.Weakness, Wild3PersonalSkill.ArcanaBlocker,
            ],
            Wild3PersonalSkillAutoCategory.Status => [
                Wild3PersonalSkill.StatusLock, Wild3PersonalSkill.ClearMind, Wild3PersonalSkill.Initiative,
                Wild3PersonalSkill.TotalWard, Wild3PersonalSkill.Disarm, Wild3PersonalSkill.EagleEye,
            ],
            _ => [Wild3PersonalSkill.Attacker, Wild3PersonalSkill.Defender, Wild3PersonalSkill.HpUp],
        };
        Wild3PersonalSkill best = order[0];
        int minRank = int.MaxValue;
        foreach (Wild3PersonalSkill sk in order)
        {
            int r = GetLearnedPersonalSkillRank(m, sk);
            if (r < minRank) { minRank = r; best = sk; }
        }
        return LearnPersonalSkill(memberIndex, best, personalSkills) ? best : null;
    }

    /// <summary>Clears copied Enemy Powers from party slot <paramref name="memberIndex"/> (retail <c>Delete Enemy Power</c>, <c>0x002E3608</c>).</summary>
    public bool DeleteCopiedEnemyPowers(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || !m.HasCopiedEnemyPowers) return false;
        m.ClearCopiedEnemyPowers();
        return true;
    }

    /// <summary>Active retail Camp Item Sort priority (<c>SCUS_972.03 0x002E358B..0x002E359C</c>: Consumables, Gear, Event Items).</summary>
    public Wild3ItemCategory ItemSortPriority { get; set; } = Wild3ItemCategory.Consumables;

    private readonly List<int> _customItemOrder = [];

    /// <summary>
    /// The retail camp item list's slot order: the order in which the player came by the
    /// items.  <c>SCUS_972.03 0x001721C4..0x00172218</c> walks the camp item list and puts a
    /// newly obtained item into the <b>first empty slot</b> (<c>lh v1,14998(slot); beqz v1</c>),
    /// so the list is in acquisition order until the camp's <c>Sort</c> re-orders it.
    /// </summary>
    private readonly List<int> _itemAcquisitionOrder = [];

    /// <summary>True when the player has customized item bag order via retail Camp <c>Move</c> (<c>0x002E3390[2]</c>).</summary>
    public bool HasCustomItemOrder => _customItemOrder.Count > 0;

    /// <summary>
    /// Cycles <see cref="ItemSortPriority"/> (Consumables -&gt; Gear -&gt; Event Items -&gt;
    /// Consumables) and resets custom <c>Move</c> order.
    /// </summary>
    /// <remarks>
    /// The retail's camp <c>Sort</c> (<c>0x00221748</c> / <c>0x00225844</c> dispatching to
    /// <c>0x00220E30</c> / <c>0x00220F60</c> / <c>0x00221090</c>) re-orders the camp item list, so
    /// from here on it is the sorted order and no longer the acquisition order.
    /// </remarks>
    public Wild3ItemCategory CycleItemSortPriority()
    {
        ItemSortPriority = (Wild3ItemCategory)(((int)ItemSortPriority + 1) % 3);
        _customItemOrder.Clear();
        ItemListIsSorted = true;
        return ItemSortPriority;
    }

    /// <summary>Swaps two held item positions in the player's inventory order (retail Camp <c>Move</c>, <c>SCUS_972.03 0x002E3390[2]</c>).</summary>
    public bool MoveHeldItem(int fromIndex, int toIndex, int maxItemCount, IReadOnlyList<Wild3ItemRecord>? itemRecords = null)
    {
        List<int> held = GetSortedHeldItemIds(maxItemCount, itemRecords);
        if (fromIndex < 0 || fromIndex >= held.Count || toIndex < 0 || toIndex >= held.Count || fromIndex == toIndex)
            return false;
        (held[fromIndex], held[toIndex]) = (held[toIndex], held[fromIndex]);
        _customItemOrder.Clear();
        _customItemOrder.AddRange(held);
        // The retail's camp Move re-orders the list, so it is no longer the acquisition order.
        ItemListIsSorted = true;
        return true;
    }

    /// <summary>Classifies an item ID using retail <see cref="Wild3Executable.ItemRecords"/> (<c>0x002E7A88</c> <c>Flags0</c>), with range fallback when records are absent.</summary>
    public static Wild3ItemCategory ClassifyItemCategory(int itemId, IReadOnlyList<Wild3ItemRecord>? itemRecords = null)
    {
        if (itemRecords is not null && itemId >= 0 && itemId < itemRecords.Count)
            return itemRecords[itemId].Category;
        if (itemId is >= 37 and <= 91) return Wild3ItemCategory.Gear;
        if (itemId >= 128) return Wild3ItemCategory.EventItems;
        return Wild3ItemCategory.Consumables;
    }

    /// <summary>True when the camp item list has been re-ordered by the camp's <c>Sort</c> or <c>Move</c>.</summary>
    public bool ItemListIsSorted { get; private set; }

    /// <summary>
    /// The held item ids in the order the player came by them, which is the camp item list's
    /// order until the camp's <c>Sort</c> or <c>Move</c> re-orders it.
    /// </summary>
    public IReadOnlyList<int> HeldItemIdsInAcquisitionOrder()
    {
        var ids = new List<int>();
        var seen = new HashSet<int>();
        foreach (int id in _itemAcquisitionOrder)
            if (id >= 0 && id < _items.Length && GetItemCount(id) > 0 && seen.Add(id)) ids.Add(id);
        for (int i = 0; i < _items.Length; i++)
            if (GetItemCount(i) > 0 && seen.Add(i)) ids.Add(i);
        return ids;
    }


    /// <summary>
    /// Returns all held item IDs in the order the camp <c>Item</c> page lists them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>SCUS_972.03 0x001721C4..0x00172218</c> puts a newly obtained item into the camp item
    /// list's <b>first empty slot</b>, so until the camp's <c>Sort</c> (<c>0x00220E30</c> /
    /// <c>0x00220F60</c> / <c>0x00221090</c>) or <c>Move</c> re-orders it, the list is in
    /// <b>acquisition order</b>.  The retail longplay's camp <c>Item</c> page (Wild Arms 3
    /// longplay part 2, t=3715 s) shows exactly that: the items are in no sorted order at all.
    /// </para>
    /// <para>
    /// Once sorted, the order is the retail's: the 2-bit bucket the item's own flag byte carries
    /// for the selected mode (the sorts shift it right by two for gear and by four for key items
    /// before masking with 3), then the item record's byte 14.
    /// </para>
    /// </remarks>
    public List<int> GetSortedHeldItemIds(int maxItemCount, IReadOnlyList<Wild3ItemRecord>? itemRecords = null)
    {
        var held = new List<int>();
        var remaining = new List<int>();
        var seen = new HashSet<int>();
        if (_customItemOrder.Count > 0)
        {
            foreach (int id in _customItemOrder)
            {
                if (id >= 0 && id < maxItemCount && GetItemCount(id) > 0 && seen.Add(id))
                    held.Add(id);
            }
        }
        if (!ItemListIsSorted)
        {
            // The retail's camp item list is in acquisition order until Sort re-orders it.
            foreach (int id in _itemAcquisitionOrder)
            {
                if (id >= 0 && id < maxItemCount && GetItemCount(id) > 0 && seen.Add(id))
                    held.Add(id);
            }
            for (int i = 0; i < maxItemCount; i++)
                if (GetItemCount(i) > 0 && seen.Add(i)) remaining.Add(i);
            held.AddRange(remaining);
            return held;
        }
        for (int i = 0; i < maxItemCount; i++)
            if (GetItemCount(i) > 0 && seen.Add(i)) remaining.Add(i);
        remaining.Sort((a, b) =>
        {
            // SCUS_972.03 0x00220E30 / 0x00220F60 / 0x00221090: the retail camp sorts order the items
            // by the 2-bit bucket the item's own flag byte carries for the selected mode (the sorts
            // shift it right by two for gear and by four for key items before masking with 3) and then
            // by byte +14, the item's sort order.
            if (itemRecords is not null && a >= 0 && a < itemRecords.Count && b >= 0 && b < itemRecords.Count)
            {
                Wild3ItemRecord ra = itemRecords[a];
                Wild3ItemRecord rb = itemRecords[b];
                int bucketCmp = ra.RetailSortPriorityBucket(ItemSortPriority).CompareTo(rb.RetailSortPriorityBucket(ItemSortPriority));
                if (bucketCmp != 0) return bucketCmp;
                int orderCmp = ra.SortOrder.CompareTo(rb.SortOrder);
                return orderCmp != 0 ? orderCmp : a.CompareTo(b);
            }
            Wild3ItemCategory ca = ClassifyItemCategory(a, itemRecords);
            Wild3ItemCategory cb = ClassifyItemCategory(b, itemRecords);
            int pa = ca == ItemSortPriority ? 0 : (1 + (int)ca);
            int pb = cb == ItemSortPriority ? 0 : (1 + (int)cb);
            int cmp = pa.CompareTo(pb);
            return cmp != 0 ? cmp : a.CompareTo(b);
        });
        held.AddRange(remaining);
        return held;
    }

    /// <summary>Spends 1 PS Point on <paramref name="memberIndex"/> to rank up <paramref name="skill"/>.</summary>
    /// <summary>Maps a <see cref="Wild3PersonalSkill"/> to its verified index in <c>SCUS_972.03</c> (<c>0x004DDBF0</c> / <c>0x002E4F94</c>, 0..59), or -1 if unmapped.</summary>
    public static int PersonalSkillRecordIndex(Wild3PersonalSkill skill) => skill switch
    {
        Wild3PersonalSkill.PoisonWard => 0,      // Poison Status Ward (0x00, Gear #37 Moonstone, 0x20639C / 0x2DFB88)
        Wild3PersonalSkill.DiseaseWard => 1,     // Disease Status Ward (0x01, Gear #38 Hazel Sprig, 0x206360 / 0x2DFB88)
        Wild3PersonalSkill.ParalysisWard => 2,   // Paralysis Status Ward (0x02, Gear #39 Blue Bracer, 0x206414 / 0x2DFB88)
        Wild3PersonalSkill.ConfusionWard => 3,   // Confusion Status Ward (0x03, Gear #40 Clear Chime, 0x206450 / 0x2DFB88)
        Wild3PersonalSkill.AmnesiaWard => 4,     // Amnesia Status Ward (0x04, Gear #41 Memo Pen, 0x206540 / 0x2DFB88)
        Wild3PersonalSkill.MiseryWard => 5,      // Misery Status Ward (0x05, Gear #42 Heart Leaf, 0x20657C / 0x2DFB88)
        Wild3PersonalSkill.SleepWard => 6,       // Sleep Status Ward (0x06, Gear #43 Alarm Clock, 0x2063D8 / 0x2DFB88)
        Wild3PersonalSkill.GlassWard => 7,       // Glass Status Ward (0x07, Gear #44 Soul Feather, 0x20648C / 0x2DFB88)
        Wild3PersonalSkill.BronzeWard => 8,      // Bronze Status Ward (0x08, Gear #45 Holy Ankh, 0x2064C8 / 0x2DFB88)
        Wild3PersonalSkill.FallenWard => 9,      // Fallen Status Ward (0x09, Gear #46 Holy Grail, 0x206504 / 0x2DFB88)
        Wild3PersonalSkill.Inoculation => 10,    // Inoculation (0x0A, 0x2065BC)
        Wild3PersonalSkill.Focus => 11,          // Focus (0x0B, 0x2066AC)
        Wild3PersonalSkill.TotalWard => 12,      // Total Ward (0x0C, 0x20681C)
        Wild3PersonalSkill.FireWard => 13,       // Fire Ward (0x0D, 0x202C44)
        Wild3PersonalSkill.IceWard => 14,        // Ice Ward (0x0E, 0x202D94)
        Wild3PersonalSkill.WindWard => 15,       // Wind Ward (0x0F, 0x202BA0)
        Wild3PersonalSkill.EarthWard => 16,      // Earth Ward (0x10, 0x202A50)
        Wild3PersonalSkill.ThunderWard => 17,    // Thunder Ward (0x11, 0x202CEC)
        Wild3PersonalSkill.WaterWard => 18,      // Water Ward (0x12, 0x202AF8)
        Wild3PersonalSkill.LightWard => 19,      // Light Ward (0x13, 0x202EEC)
        Wild3PersonalSkill.DarkWard => 20,       // Dark Ward (0x14, 0x202E3C)
        Wild3PersonalSkill.ElementalWard => 21,  // Elemental Ward (0x15, 0x2038DC / 0x2118DC)
        Wild3PersonalSkill.CriticalHit => 22,    // Critical Hit (0x16, 0x216280)
        Wild3PersonalSkill.Counter => 23,        // Counterattack (0x17, 0x2144CC)
        Wild3PersonalSkill.AttBlocker => 24,     // ATT Blocker (0x18, 0x204A1C)
        Wild3PersonalSkill.Defender => 25,       // Defender (0x19, 0x14D010)
        Wild3PersonalSkill.FinestArts => 26,     // Finest Arts (0x1A, 0x15AA38 / 0x212820)
        Wild3PersonalSkill.AutoReload => 27,     // Auto-Reload (0x1B, 0x214670 / 0x214974)
        Wild3PersonalSkill.DefNull => 28,        // DEF Null (0x1C, 0x2101F0 / 0x210528)
        Wild3PersonalSkill.Resurrection => 29,   // Resurrection (0x1D, 0x1FEEEC)
        Wild3PersonalSkill.PowerCancel => 30,    // Power Cancel (0x1E, 0x15585C / 0x156A30)
        Wild3PersonalSkill.SosGuard => 31,       // SOS Guard (0x1F, 0x219204)
        Wild3PersonalSkill.SosCritical => 32,    // SOS Critical (0x20, 0x213958)
        Wild3PersonalSkill.SosSupport => 33,     // SOS Support (0x21, 0x219164)
        Wild3PersonalSkill.SosRfxBoost => 34,    // SOS RFX Boost (0x22, 0x208188)
        Wild3PersonalSkill.SosFpBoost => 35,     // SOS FP Boost (0x23, 0x219110)
        Wild3PersonalSkill.SosInvisible => 36,   // SOS Invisible (0x24, 0x219134)
        Wild3PersonalSkill.SosPowerBoost => 37,  // SOS Power Boost (0x25, 0x20D350)
        Wild3PersonalSkill.FpAdvance => 38,      // FP Plus (0x26, 0x1FDB68)
        Wild3PersonalSkill.FpSave => 39,         // FP Save (0x27, 0x24BCC0)
        Wild3PersonalSkill.Weakness => 40,       // Weakness (0x28, 0x213500)
        Wild3PersonalSkill.Regeneration => 41,   // Regeneration (0x29, 0x1FDEAC)
        Wild3PersonalSkill.Restoration => 42,    // Restoration (0x2A, 0x1FDDB4)
        Wild3PersonalSkill.EcnGaugeCharge => 43, // ECN Gauge Charge (0x2B, 0x117084)
        Wild3PersonalSkill.ArcanaBlocker => 44,  // Arcana Blocker (0x2C, 0x203C98)
        Wild3PersonalSkill.Necronomicon => 45,   // Necronomicon (0x2D, 0x20CE30)
        Wild3PersonalSkill.Attacker => 46,       // ATT Plus (0x2E, 0x20D718)
        Wild3PersonalSkill.MtcRecovery => 47,    // MTC Recovery (0x2F, 0x18EF8C)
        Wild3PersonalSkill.GreenThumb => 48,     // Green Thumb (0x30, 0x210CD8)
        Wild3PersonalSkill.ExpBoost => 49,       // EXP Boost (0x31, 0x233EDC)
        Wild3PersonalSkill.GellaBoost => 50,     // Gella Boost (0x32, 0x233E9C)
        Wild3PersonalSkill.ForceCharge => 51,    // Force Charge (0x33, 0x151764)
        Wild3PersonalSkill.LifeCharge => 52,     // Life Charge (0x34, 0x1517A0)
        Wild3PersonalSkill.EagleEye => 53,       // Eagle Eye (0x35, 0x1F707C / 0x1F72E4)
        Wild3PersonalSkill.LuckBoost => 54,      // Luck Boost (0x36, 0x18DF30)
        Wild3PersonalSkill.Initiative => 55,     // Initiative (0x37, 0x1F7244)
        Wild3PersonalSkill.StatusLock => 56,     // Status Guard (0x38, 0x20B7C8)
        Wild3PersonalSkill.Disarm => 57,         // Disarm (0x39, 0x232874)
        Wild3PersonalSkill.Lifebringer => 58,    // Lifebringer (0x3A, 0x234ADC)
        Wild3PersonalSkill.GunHero => 59,        // Gun Hero (0x3B, 0x18ED98)
        _ => -1,
    };

    /// <summary>Inverse of <see cref="PersonalSkillRecordIndex"/>: maps retail <c>0x004DDBF0</c> index (<c>0..59</c>) to <see cref="Wild3PersonalSkill"/>.</summary>
    public static Wild3PersonalSkill? PersonalSkillFromRecordIndex(int recordIndex) => recordIndex switch
    {
        0 => Wild3PersonalSkill.PoisonWard,
        1 => Wild3PersonalSkill.DiseaseWard,
        2 => Wild3PersonalSkill.ParalysisWard,
        3 => Wild3PersonalSkill.ConfusionWard,
        4 => Wild3PersonalSkill.AmnesiaWard,
        5 => Wild3PersonalSkill.MiseryWard,
        6 => Wild3PersonalSkill.SleepWard,
        7 => Wild3PersonalSkill.GlassWard,
        8 => Wild3PersonalSkill.BronzeWard,
        9 => Wild3PersonalSkill.FallenWard,
        10 => Wild3PersonalSkill.Inoculation,
        11 => Wild3PersonalSkill.Focus,
        12 => Wild3PersonalSkill.TotalWard,
        13 => Wild3PersonalSkill.FireWard,
        14 => Wild3PersonalSkill.IceWard,
        15 => Wild3PersonalSkill.WindWard,
        16 => Wild3PersonalSkill.EarthWard,
        17 => Wild3PersonalSkill.ThunderWard,
        18 => Wild3PersonalSkill.WaterWard,
        19 => Wild3PersonalSkill.LightWard,
        20 => Wild3PersonalSkill.DarkWard,
        21 => Wild3PersonalSkill.ElementalWard,
        22 => Wild3PersonalSkill.CriticalHit,
        23 => Wild3PersonalSkill.Counter,
        24 => Wild3PersonalSkill.AttBlocker,
        25 => Wild3PersonalSkill.Defender,
        26 => Wild3PersonalSkill.FinestArts,
        27 => Wild3PersonalSkill.AutoReload,
        28 => Wild3PersonalSkill.DefNull,
        29 => Wild3PersonalSkill.Resurrection,
        30 => Wild3PersonalSkill.PowerCancel,
        31 => Wild3PersonalSkill.SosGuard,
        32 => Wild3PersonalSkill.SosCritical,
        33 => Wild3PersonalSkill.SosSupport,
        34 => Wild3PersonalSkill.SosRfxBoost,
        35 => Wild3PersonalSkill.SosFpBoost,
        36 => Wild3PersonalSkill.SosInvisible,
        37 => Wild3PersonalSkill.SosPowerBoost,
        38 => Wild3PersonalSkill.FpAdvance,
        39 => Wild3PersonalSkill.FpSave,
        40 => Wild3PersonalSkill.Weakness,
        41 => Wild3PersonalSkill.Regeneration,
        42 => Wild3PersonalSkill.Restoration,
        43 => Wild3PersonalSkill.EcnGaugeCharge,
        44 => Wild3PersonalSkill.ArcanaBlocker,
        45 => Wild3PersonalSkill.Necronomicon,
        46 => Wild3PersonalSkill.Attacker,
        47 => Wild3PersonalSkill.MtcRecovery,
        48 => Wild3PersonalSkill.GreenThumb,
        49 => Wild3PersonalSkill.ExpBoost,
        50 => Wild3PersonalSkill.GellaBoost,
        51 => Wild3PersonalSkill.ForceCharge,
        52 => Wild3PersonalSkill.LifeCharge,
        53 => Wild3PersonalSkill.EagleEye,
        54 => Wild3PersonalSkill.LuckBoost,
        55 => Wild3PersonalSkill.Initiative,
        56 => Wild3PersonalSkill.StatusLock,
        57 => Wild3PersonalSkill.Disarm,
        58 => Wild3PersonalSkill.Lifebringer,
        59 => Wild3PersonalSkill.GunHero,
        _ => null,
    };

    // Exact two-pass retail Auto-Allocate PS ID priority tables (SCUS_972.03 0x002EFA00..0x002EFC80, 0x0022BBF0..0x0022BCC8).
    private static readonly int[] RetailAutoAllocAveragePass1 = [59, 56, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 16, 18, 14, 13, 15, 17, 19, 20, 33, 22, 23, 24, 25, 27, 34, 28, 32, 38, 39, 40, 57, 49, 31, 50, 53, 55, 26, 41, 54, 10, 52, 30, 37, 21, 29, 35, 43, 44, 58, 11, 36, 42, 51, 12, 48, 45, 46, 47];
    private static readonly int[] RetailAutoAllocAttackPass1 = [59, 22, 23, 27, 34, 28, 32, 55, 26, 37, 45, 46, 47];
    private static readonly int[] RetailAutoAllocAttackPass2 = [56, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 16, 18, 14, 13, 15, 17, 19, 20, 24, 25, 33, 38, 39, 40, 57, 49, 31, 50, 53, 41, 54, 10, 52, 30, 21, 29, 35, 43, 44, 58, 11, 36, 42, 51, 12, 48];
    private static readonly int[] RetailAutoAllocDefensePass1 = [59, 56, 24, 25, 31, 41, 53, 52, 43, 44, 36, 42, 51];
    private static readonly int[] RetailAutoAllocDefensePass2 = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 16, 18, 14, 13, 15, 17, 19, 20, 33, 22, 23, 27, 34, 28, 32, 38, 39, 40, 57, 49, 50, 55, 26, 54, 10, 30, 37, 21, 29, 35, 58, 11, 12, 48, 45, 46, 47];
    private static readonly int[] RetailAutoAllocElementalPass1 = [59, 16, 18, 14, 13, 15, 17, 19, 20, 21];
    private static readonly int[] RetailAutoAllocElementalPass2 = [56, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 33, 22, 23, 24, 25, 27, 34, 28, 32, 38, 39, 40, 57, 49, 31, 50, 53, 55, 26, 41, 54, 10, 52, 30, 37, 29, 35, 43, 44, 58, 11, 36, 42, 51, 12, 48, 45, 46, 47];
    private static readonly int[] RetailAutoAllocStatusPass1 = [59, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    private static readonly int[] RetailAutoAllocStatusPass2 = [56, 16, 18, 14, 13, 15, 17, 19, 20, 33, 22, 23, 24, 25, 27, 34, 28, 32, 38, 39, 40, 57, 49, 31, 50, 53, 55, 26, 41, 54, 52, 30, 37, 21, 29, 35, 43, 44, 58, 36, 42, 51, 48, 45, 46, 47];

    /// <summary>
    /// Retail two-pass round-robin Personal Skill Auto-Allocation (<c>SCUS_972.03 0x0022A550..0x0022A720</c>,
    /// <c>0x0022BBF0..0x0022BCC8</c>, tables <c>0x002EFA00..0x002EFC80</c>): sweeps Pass 1 repeatedly adding +1 rank
    /// per eligible skill until exhausted, then sweeps Pass 2 repeatedly until exhausted. Returns total ranks allocated.
    /// </summary>
    public int AutoAllocatePersonalSkillsRetail(
        int memberIndex,
        Wild3PersonalSkillAutoCategory category,
        IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null,
        IReadOnlyCollection<int>? availableSkillIds = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || m.PsPoints <= 0) return 0;
        IReadOnlyList<Wild3PersonalSkillRecord>? records = personalSkills ?? (PersonalSkillRecords.Count > 0 ? PersonalSkillRecords : null);
        (int[] pass1, int[] pass2) = category switch
        {
            Wild3PersonalSkillAutoCategory.Attack => (RetailAutoAllocAttackPass1, RetailAutoAllocAttackPass2),
            Wild3PersonalSkillAutoCategory.Defense => (RetailAutoAllocDefensePass1, RetailAutoAllocDefensePass2),
            Wild3PersonalSkillAutoCategory.Elemental => (RetailAutoAllocElementalPass1, RetailAutoAllocElementalPass2),
            Wild3PersonalSkillAutoCategory.Status => (RetailAutoAllocStatusPass1, RetailAutoAllocStatusPass2),
            _ => (RetailAutoAllocAveragePass1, Array.Empty<int>()),
        };
        HashSet<int>? allowed = availableSkillIds is not null
            ? [.. availableSkillIds]
            : GetEquippedMediumPersonalSkillIds(memberIndex) is { Count: > 0 } eqIds ? eqIds : null;
        int allocated = 0;
        foreach (int[] pass in new[] { pass1, pass2 })
        {
            if (pass.Length == 0) continue;
            bool allocatedAny;
            do
            {
                allocatedAny = false;
                foreach (int psId in pass)
                {
                    if (allowed is not null && !allowed.Contains(psId)) continue;
                    if (PersonalSkillFromRecordIndex(psId) is not { } skill) continue;
                    int maxRank = records is not null && psId < records.Count ? Math.Max(1, (int)records[psId].MaxRank) : 4;
                    int cost = records is not null && psId < records.Count ? Math.Max(1, (int)records[psId].PsCost) : 1;
                    if (GetLearnedPersonalSkillRank(m, skill) >= maxRank || m.PsPoints < cost) continue;
                    if (LearnPersonalSkill(memberIndex, skill, records))
                    {
                        allocated++;
                        allocatedAny = true;
                    }
                }
            } while (allocatedAny && m.PsPoints > 0);
        }
        return allocated;
    }

    /// <summary>
    /// Learns one rank of <paramref name="skill"/> on <paramref name="memberIndex"/>. When
    /// <paramref name="personalSkills"/> (<c>SCUS_972.03</c> <c>0x004DDBF0</c>) is supplied, enforces the retail
    /// <c>PsCost</c> and <c>MaxRank</c> for mapped skills; otherwise spends 1 PS Point.
    /// </summary>
    public bool LearnPersonalSkill(int memberIndex, Wild3PersonalSkill skill, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        int psCost = 1;
        int psIdx = PersonalSkillRecordIndex(skill);
        if (personalSkills is not null && psIdx >= 0 && psIdx < personalSkills.Count)
        {
            Wild3PersonalSkillRecord rec = personalSkills[psIdx];
            // SCUS_972.03 0x0018E920..0x0018E930 & 0x0022A5D4..0x0022A5F4: cap learned rank (434+psId) against 0x004DDBF0 MaxRank.
            if (rec.MaxRank > 0 && GetLearnedPersonalSkillRank(m, skill) >= rec.MaxRank) return false;
            psCost = Math.Max(1, (int)rec.PsCost);
        }
        if (m.PsPoints < psCost) return false;
        switch (skill)
        {
            case Wild3PersonalSkill.HpUp:
                m.HpUpRank++;
                m.MaxHp = Math.Min(9999, m.MaxHp + 15);
                if (m.Hp > 0) m.Hp = Math.Min(m.MaxHp, m.Hp + 15);
                break;
            case Wild3PersonalSkill.FpAdvance: m.FpAdvanceRank++; break;
            case Wild3PersonalSkill.Counter: m.CounterRank++; break;
            case Wild3PersonalSkill.Attacker: m.AttackerRank++; break;
            case Wild3PersonalSkill.Defender: m.DefenderRank++; break;
            case Wild3PersonalSkill.Sorcery: m.SorceryRank++; break;
            case Wild3PersonalSkill.Resister: m.ResisterRank++; break;
            // SCUS_972.03 0x001F7244: #55 Initiative boosts Preemptive Strike rate only (does not modify RFX).
            case Wild3PersonalSkill.Initiative: m.InitiativeRank++; break;
            case Wild3PersonalSkill.StatusLock: m.StatusLockRank++; break;
            case Wild3PersonalSkill.GreenThumb: m.GreenThumbRank++; break;
            case Wild3PersonalSkill.GellaBoost: m.GellaBoostRank++; break;
            case Wild3PersonalSkill.ExpBoost: m.ExpBoostRank++; break;
            case Wild3PersonalSkill.ClearMind: m.ClearMindRank++; break;
            case Wild3PersonalSkill.EagleEye: m.EagleEyeRank++; break;
            case Wild3PersonalSkill.Lifebringer: m.LifebringerRank++; break;
            case Wild3PersonalSkill.AttBlocker: m.AttBlockerRank++; break;
            case Wild3PersonalSkill.Resurrection: m.ResurrectionRank++; break;
            case Wild3PersonalSkill.FpSave: m.FpSaveRank++; break;
            case Wild3PersonalSkill.Regeneration: m.RegenerationRank++; break;
            case Wild3PersonalSkill.Restoration: m.RestorationRank++; break;
            case Wild3PersonalSkill.ArcanaBlocker: m.ArcanaBlockerRank++; break;
            case Wild3PersonalSkill.Necronomicon: m.NecronomiconRank++; break;
            case Wild3PersonalSkill.SosGuard: m.SosGuardRank++; break;
            case Wild3PersonalSkill.SosCritical: m.SosCriticalRank++; break;
            case Wild3PersonalSkill.SosRfxBoost: m.SosRfxBoostRank++; break;
            case Wild3PersonalSkill.SosFpBoost: m.SosFpBoostRank++; break;
            case Wild3PersonalSkill.SosPowerBoost: m.SosPowerBoostRank++; break;
            case Wild3PersonalSkill.ForceCharge: m.ForceChargeRank++; break;
            case Wild3PersonalSkill.LifeCharge: m.LifeChargeRank++; break;
            case Wild3PersonalSkill.LuckBoost: m.LuckBoostRank++; break;
            case Wild3PersonalSkill.Inoculation: m.InoculationRank++; break;
            case Wild3PersonalSkill.Focus: m.FocusRank++; break;
            case Wild3PersonalSkill.TotalWard: m.TotalWardRank++; break;
            case Wild3PersonalSkill.ElementalWard: m.ElementalWardRank++; break;
            case Wild3PersonalSkill.CriticalHit: m.CriticalHitRank++; break;
            case Wild3PersonalSkill.FinestArts: m.FinestArtsRank++; break;
            case Wild3PersonalSkill.AutoReload: m.AutoReloadRank++; break;
            case Wild3PersonalSkill.DefNull: m.DefNullRank++; break;
            case Wild3PersonalSkill.PowerCancel: m.PowerCancelRank++; break;
            case Wild3PersonalSkill.SosSupport: m.SosSupportRank++; break;
            case Wild3PersonalSkill.SosInvisible: m.SosInvisibleRank++; break;
            case Wild3PersonalSkill.Weakness: m.WeaknessRank++; break;
            case Wild3PersonalSkill.EcnGaugeCharge: m.EcnGaugeChargeRank++; break;
            case Wild3PersonalSkill.MtcRecovery: m.MtcRecoveryRank++; break;
            case Wild3PersonalSkill.Disarm: m.DisarmRank++; break;
            case Wild3PersonalSkill.GunHero: m.GunHeroRank++; break;
            case Wild3PersonalSkill.DiseaseWard: m.DiseaseWardRank++; break;
            case Wild3PersonalSkill.PoisonWard: m.PoisonWardRank++; break;
            case Wild3PersonalSkill.FallenWard: m.FallenWardRank++; break;
            case Wild3PersonalSkill.BronzeWard: m.BronzeWardRank++; break;
            case Wild3PersonalSkill.MiseryWard: m.MiseryWardRank++; break;
            case Wild3PersonalSkill.AmnesiaWard: m.AmnesiaWardRank++; break;
            case Wild3PersonalSkill.ConfusionWard: m.ConfusionWardRank++; break;
            case Wild3PersonalSkill.ParalysisWard: m.ParalysisWardRank++; break;
            case Wild3PersonalSkill.GlassWard: m.GlassWardRank++; break;
            case Wild3PersonalSkill.SleepWard: m.SleepWardRank++; break;
            case Wild3PersonalSkill.FireWard: m.FireWardRank++; break;
            case Wild3PersonalSkill.IceWard: m.IceWardRank++; break;
            case Wild3PersonalSkill.WindWard: m.WindWardRank++; break;
            case Wild3PersonalSkill.EarthWard: m.EarthWardRank++; break;
            case Wild3PersonalSkill.ThunderWard: m.ThunderWardRank++; break;
            case Wild3PersonalSkill.WaterWard: m.WaterWardRank++; break;
            case Wild3PersonalSkill.LightWard: m.LightWardRank++; break;
            case Wild3PersonalSkill.DarkWard: m.DarkWardRank++; break;
            default: return false;
        }
        m.PsPoints -= psCost;
        return true;
    }

    /// <summary>Equips Guardian Medium <paramref name="mediumId"/> (0..11, or -1 to unequip) on <paramref name="memberIndex"/>.</summary>
    public bool EquipMedium(int memberIndex, int mediumId) => EquipMediumSlot(memberIndex, 0, mediumId);

    /// <summary>Finds which party member and Medium slot (0..2) currently holds <paramref name="mediumId"/>, or (-1, -1) if unequipped.</summary>
    public (int MemberIndex, int Slot) FindMediumOwner(int mediumId)
    {
        if (mediumId < 0 || mediumId >= Wild3Catalog.GuardianCount) return (-1, -1);
        for (int i = 0; i < _party.Count; i++)
            for (int s = 0; s < 3; s++)
                if (_party[i].GetMediumSlot(s) == mediumId) return (i, s);
        return (-1, -1);
    }

    /// <summary>
    /// Retail HP percentage scaling on Guardian Medium swap/release (<c>SCUS_972.03 0x0022A400..0x0022A448</c>):
    /// <c>max(1, newMaxHp * oldHp / oldMaxHp)</c> for living Drifters, preserving <c>0</c> for KO'd Drifters.
    /// </summary>
    public static int RetailScaleHpOnMediumChange(int oldHp, int oldMaxHp, int newMaxHp)
    {
        if (oldHp <= 0) return 0;
        int safeOldMax = Math.Max(1, oldMaxHp);
        int safeNewMax = Math.Max(1, newMaxHp);
        int scaled = (int)((long)safeNewMax * oldHp / safeOldMax);
        return Math.Clamp(scaled, 1, safeNewMax);
    }

    private void RefundMediumPersonalSkills(int memberIndex, int mediumId, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills)
    {
        if (mediumId < 0 || mediumId >= _mediumAttachedGears.Length) return;
        // SCUS_972.03 0x0022A450..0x0022A4D8: refund learnedRank * psCost across all 8 PS slots (3 innate + 5 attached Gears).
        foreach (int innateId in RetailMediumInnatePersonalSkills(mediumId))
            if (PersonalSkillFromRecordIndex(innateId) is { } sk)
                ResetPersonalSkill(memberIndex, sk, personalSkills);
        foreach (Wild3MediumGearEntry e in _mediumAttachedGears[mediumId])
            if (PersonalSkillFromRecordIndex(e.PersonalSkillId) is { } sk)
                ResetPersonalSkill(memberIndex, sk, personalSkills);
    }

    /// <summary>Equips Guardian Medium <paramref name="mediumId"/> (0..11, or -1) into <paramref name="slot"/> (0..2) on <paramref name="memberIndex"/>, enforcing retail unique Medium ownership across the party.</summary>
    public bool EquipMediumSlot(int memberIndex, int slot, int mediumId)
    {
        if (!TryGetPartyMember(memberIndex, out _) || slot < 0 || slot >= 3) return false;
        if (mediumId < -1 || mediumId >= Wild3Catalog.GuardianCount) return false;
        if (mediumId >= 0)
        {
            for (int i = 0; i < _party.Count; i++)
                for (int s = 0; s < 3; s++)
                    if ((i != memberIndex || s != slot) && _party[i].GetMediumSlot(s) == mediumId)
                        _party[i].SetMediumSlot(s, -1);
        }
        _party[memberIndex].SetMediumSlot(slot, mediumId);
        return true;
    }

    /// <summary>
    /// Retail Camp/Battle Guardian Medium swap/release transaction (<c>SCUS_972.03 0x0022B70C..0x0022B850</c>,
    /// <c>0x0022A400..0x0022A4DC</c>): refunds learned PS points (<c>rank * psCost</c>) on all 8 slots of any unequipped
    /// Medium and scales living HP proportionally (<c>max(1, newMaxHp * oldHp / oldMaxHp)</c>).
    /// </summary>
    public bool SwapMediumSlotRetail(
        int memberIndex,
        int slot,
        int mediumId,
        IReadOnlyList<Wild3MediumStatPercent>? statTable = null,
        IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember target) || slot < 0 || slot >= 3) return false;
        if (mediumId < -1 || mediumId >= Wild3Catalog.GuardianCount) return false;
        int oldMed = target.GetMediumSlot(slot);
        if (oldMed == mediumId) return true;

        int targetOldHp = target.Hp;
        int targetOldMax = EffectiveMaxHp(target, statTable);

        int prevOwnerIdx = -1;
        int prevOwnerOldHp = 0;
        int prevOwnerOldMax = 1;
        if (mediumId >= 0)
        {
            (int ownerIdx, int ownerSlot) = FindMediumOwner(mediumId);
            if (ownerIdx >= 0 && (ownerIdx != memberIndex || ownerSlot != slot))
            {
                prevOwnerIdx = ownerIdx;
                if (ownerIdx != memberIndex)
                {
                    prevOwnerOldHp = _party[ownerIdx].Hp;
                    prevOwnerOldMax = EffectiveMaxHp(_party[ownerIdx], statTable);
                }
            }
        }

        if (oldMed >= 0)
            RefundMediumPersonalSkills(memberIndex, oldMed, personalSkills);
        if (prevOwnerIdx >= 0 && prevOwnerIdx != memberIndex)
            RefundMediumPersonalSkills(prevOwnerIdx, mediumId, personalSkills);

        EquipMediumSlot(memberIndex, slot, mediumId);

        int targetNewMax = EffectiveMaxHp(target, statTable);
        target.Hp = RetailScaleHpOnMediumChange(targetOldHp, targetOldMax, targetNewMax);
        if (prevOwnerIdx >= 0 && prevOwnerIdx != memberIndex)
        {
            Wild3PartyMember prev = _party[prevOwnerIdx];
            prev.Hp = RetailScaleHpOnMediumChange(prevOwnerOldHp, prevOwnerOldMax, EffectiveMaxHp(prev, statTable));
        }
        return true;
    }

    /// <summary>Returns the retail stat bonuses for Guardian Medium <paramref name="mediumId"/> (0..11).</summary>
    public static Wild3MediumBonus ResolveMediumBonus(int mediumId) => mediumId switch
    {
        0 => new Wild3MediumBonus(2, 4, 8, 8, 2, 2, 2),   // Schturdark (Water)
        1 => new Wild3MediumBonus(10, 2, 4, 2, 4, 4, 2),  // Moor Gault (Fire)
        2 => new Wild3MediumBonus(4, 2, 4, 4, 10, 6, 8),  // Fengalon (Wind)
        3 => new Wild3MediumBonus(2, 6, 6, 10, 4, 2, 4),  // Raftina (Light)
        4 => new Wild3MediumBonus(6, 10, 2, 6, 0, 2, 0),  // Justine (Earth)
        5 => new Wild3MediumBonus(4, 4, 4, 4, 10, 10, 6), // Zephyr (Time)
        6 => new Wild3MediumBonus(8, 2, 10, 2, 6, 4, 4),  // Luceid (Dark)
        7 => new Wild3MediumBonus(2, 6, 10, 8, 2, 2, 2),  // Lolithia (Water)
        8 => new Wild3MediumBonus(8, 10, 2, 4, 0, 4, 0),  // Gorg (Earth)
        9 => new Wild3MediumBonus(10, 4, 8, 4, 4, 4, 2),  // Nidhogg (Dark)
        10 => new Wild3MediumBonus(6, 2, 6, 4, 12, 6, 8), // Bamulvris (Wind)
        11 => new Wild3MediumBonus(4, 4, 6, 6, 8, 8, 8),  // Disaster Luck (Light)
        _ => default,
    };

    /// <summary>Computes the combined stat bonus across all 3 equipped Guardian Medium slots of <paramref name="member"/> (deduplicated by Medium ID).</summary>
    public static Wild3MediumBonus TotalMediumBonus(Wild3PartyMember member)
    {
        int m0 = member.EquippedMediumId;
        int m1 = member.MediumSlot1 == m0 ? -1 : member.MediumSlot1;
        int m2 = (member.MediumSlot2 == m0 || member.MediumSlot2 == m1) ? -1 : member.MediumSlot2;
        Wild3MediumBonus b0 = ResolveMediumBonus(m0);
        Wild3MediumBonus b1 = ResolveMediumBonus(m1);
        Wild3MediumBonus b2 = ResolveMediumBonus(m2);
        return new Wild3MediumBonus(
            b0.Atp + b1.Atp + b2.Atp,
            b0.Dfp + b1.Dfp + b2.Dfp,
            b0.Mag + b1.Mag + b2.Mag,
            b0.Mgr + b1.Mgr + b2.Mgr,
            b0.Rfx + b1.Rfx + b2.Rfx,
            b0.Aim + b1.Aim + b2.Aim,
            b0.Eva + b1.Eva + b2.Eva);
    }

    /// <summary>
    /// Retail Guardian Medium percentage stat bonus (<c>SCUS_972.03</c> <c>0x18D540</c>, table at <c>0x004DD5C0</c>):
    /// sums each equipped Medium's percentage modifier across the 3 slots and applies <c>stat * pct / 100</c>.
    /// Falls back to <see cref="TotalMediumBonus(Wild3PartyMember)"/> when <paramref name="statTable"/> is null/empty.
    /// </summary>
    /// <summary>Maps catalog Medium ID (0..11) to its verified <c>0x004DD5C0</c> / <c>0x002E20D0</c> table index (0..11).</summary>
    public static int MediumStatTableIndex(int medId) => medId switch
    {
        0 => 1,  // Schturdark (Water: +30% MAG, +10% HP)
        1 => 2,  // Moor Gault (Fire: +30% ATT)
        2 => 3,  // Fengalon (Wind: +30% RFX)
        3 => 8,  // Raftina (Love, 0x002E20D0 #8: +25% MAG, +50% MGR, +10% HP)
        4 => 9,  // Justine (Courage, 0x002E20D0 #9: +50% ATT, +25% AIM, +20% HP)
        5 => 10, // Zephyr (Hope, 0x002E20D0 #10: +50% DEF, +25% EVA, +50% HP)
        6 => 11, // Luceid (Desire, 0x002E20D0 #11: +50% MAG, +50% MGR)
        7 => 4,  // Lolithia / Celesdue (Ice: +10% MAG, +30% MGR, +30% HP)
        8 => 0,  // Gorg / Grudiev (Earth: +30% DEF, +30% HP)
        9 => 7,  // Nidhogg / Dan Dairam (Time: +10% DEF/MGR/RFX/EVA)
        10 => 5, // Bamulvris / Stare Roe (Thunder: +30% AIM, +20% HP)
        11 => 6, // Disaster Luck / Chapapanga (Luck: +10% AIM, +30% EVA, +10% HP)
        _ => -1,
    };

    public static Wild3MediumBonus TotalMediumBonus(Wild3PartyMember member, IReadOnlyList<Wild3MediumStatPercent>? statTable, int awakenedMediumMask = 0, bool mediumPowerUnlocked = true)
    {
        // SCUS_972.03 0x0018D630..0x0018D640: Medium percentage stat bonuses require Flag[1506] != 0.
        if (!mediumPowerUnlocked) return default;
        if (statTable is null || statTable.Count < 12) return TotalMediumBonus(member);
        int atpPct = 0, dfpPct = 0, magPct = 0, mgrPct = 0, rfxPct = 0, aimPct = 0, evaPct = 0;
        int m0 = member.EquippedMediumId;
        int m1 = member.MediumSlot1 == m0 ? -1 : member.MediumSlot1;
        int m2 = (member.MediumSlot2 == m0 || member.MediumSlot2 == m1) ? -1 : member.MediumSlot2;
        foreach (int med in (ReadOnlySpan<int>)[m0, m1, m2])
        {
            int idx = MediumStatTableIndex(med);
            if (idx < 0) continue;
            // SCUS_972.03 0x0018D624..0x0018D634: flag (1976 + tableIdx) upgrades Medium stat entry by +13
            int entryIdx = ((awakenedMediumMask & (1 << idx)) != 0 && idx + 13 < statTable.Count) ? idx + 13 : idx;
            if (entryIdx >= statTable.Count) continue;
            Wild3MediumStatPercent p = statTable[entryIdx];
            atpPct += p.AtpPct; dfpPct += p.DfpPct; magPct += p.MagPct; mgrPct += p.MgrPct;
            rfxPct += p.RfxPct; aimPct += p.AimPct; evaPct += p.EvaPct;
        }
        // SCUS_972.03 0x0018D88C..0x0018DA38: Medium ATT% & AIM% scale character base stats (0x664A26/0x664A28)
        // BEFORE adding ARM ArmPower (0x664A0C) & ArmAim (0x664A0E).
        int baseAtp = Math.Max(0, member.Attack - member.ArmPower);
        int baseAim = Math.Max(0, member.Aim - member.ArmAim);
        return new Wild3MediumBonus(
            baseAtp * atpPct / 100,
            member.Defense * dfpPct / 100,
            member.Magic * magPct / 100,
            member.SpellDefense * mgrPct / 100,
            member.Rfx * rfxPct / 100,
            baseAim * aimPct / 100,
            member.Eva * evaPct / 100);
    }

    /// <summary>
    /// Retail effective Max HP (<c>SCUS_972.03 0x0018DD90..0x0018DEEC</c>): applies equipped Medium <c>ExtraPct</c>
    /// (<c>byte 7</c> of <c>0x004DD5C0</c>) across the 3 slots, then applies <paramref name="member"/>.<see cref="Wild3PartyMember.KoCount"/>
    /// iterative <c>-20%</c> KO penalties (minimum loss 1, floor 1 HP), and forces <c>1</c> when <see cref="Wild3ItemIds.CorpseRing"/>
    /// (<c>#146</c>) is held.
    /// </summary>
    /// <summary>Live effective Max HP for <paramref name="member"/> (<c>SCUS_972.03 0x0018DD90..0x0018DEEC</c>), applying equipped Medium <c>+HP%</c> (<paramref name="statTable"/> or <see cref="MediumStatBonuses"/>), <c>KoCount</c> penalties, and <c>#146 Corpse Ring</c>.</summary>
    public int EffectiveMaxHp(Wild3PartyMember member, IReadOnlyList<Wild3MediumStatPercent>? statTable = null) =>
        RetailEffectiveMaxHp(
            member,
            statTable ?? (MediumStatBonuses.Count >= 12 ? MediumStatBonuses : null),
            RetailAwakenedMediumMask,
            hasCorpseRing: GetItemCount(Wild3ItemIds.CorpseRing) > 0,
            mediumPowerUnlocked: IsMediumPowerUnlocked);

    public static int RetailEffectiveMaxHp(
        Wild3PartyMember member,
        IReadOnlyList<Wild3MediumStatPercent>? statTable = null,
        int awakenedMediumMask = 0,
        bool hasCorpseRing = false,
        bool mediumPowerUnlocked = true)
    {
        if (hasCorpseRing) return 1;
        int hpPct = 100;
        // SCUS_972.03 0x0018DDF8..0x0018DE00: Medium +HP% bonus requires Flag[1506] != 0.
        if (mediumPowerUnlocked && statTable is not null && statTable.Count >= 12)
        {
            int m0 = member.EquippedMediumId;
            int m1 = member.MediumSlot1 == m0 ? -1 : member.MediumSlot1;
            int m2 = (member.MediumSlot2 == m0 || member.MediumSlot2 == m1) ? -1 : member.MediumSlot2;
            foreach (int med in (ReadOnlySpan<int>)[m0, m1, m2])
            {
                int idx = MediumStatTableIndex(med);
                if (idx < 0) continue;
                int entryIdx = ((awakenedMediumMask & (1 << idx)) != 0 && idx + 13 < statTable.Count) ? idx + 13 : idx;
                if (entryIdx < statTable.Count) hpPct += statTable[entryIdx].ExtraPct;
            }
        }
        int maxHp = Math.Max(1, member.MaxHp * hpPct / 100);
        int kos = Math.Max(0, member.KoCount);
        for (int i = 0; i < kos; i++)
        {
            int loss = Math.Max(1, maxHp * 20 / 100);
            maxHp = Math.Max(1, maxHp - loss);
        }
        return maxHp;
    }

    /// <summary>Bitmask of unlocked retail EX File extras.</summary>
    public Wild3ExUnlock UnlockedExExtras { get; private set; }

    /// <summary>Active Sandcraft weapon loadout (Cannon, Torpedo, Beam).</summary>
    public Wild3SandcraftWeapon SandcraftWeapon { get; set; } = Wild3SandcraftWeapon.Cannon;

    /// <summary>64-bit mask of Filgaia doors unlocked using retail Duplicators (item 26).</summary>
    public ulong OpenedDoors { get; private set; }

    /// <summary>Battle message/animation speed setting (1=Slow, 2=Normal, 3=Fast).</summary>
    public int BattleSpeed { get; set; } = 2;

    /// <summary>
    /// The System window's choices other than Battle Speed, each false for its first (left) choice: Controller
    /// Normal/Customize, Sound Stereo/Mono, Compass ON/OFF, Battle Command Neutral/Fixed, Cursor Return/Memory, Screen
    /// Normal/Customize and Screen Saver ON/OFF.
    /// </summary>
    public bool ControllerCustomize { get; set; }
    public bool SoundMono { get; set; }
    public bool CompassOff { get; set; }
    public bool BattleCommandFixed { get; set; }
    public bool CursorMemory { get; set; }
    public bool ScreenCustomize { get; set; }
    public bool ScreenSaverOff { get; set; }

    /// <summary>Number of customizable controller actions in retail <c>SCUS_972.03 0x002E3624</c> (Menu..Select Character).</summary>
    public const int ControllerActionCount = 10;

    /// <summary>Maximum horizontal/vertical pixel shift for retail Adjust Screen (<c>SCUS_972.03 0x002E3664</c>).</summary>
    public const int MaxScreenOffset = 32;

    /// <summary>Godot input action names corresponding to retail DualShock 2 button slots <c>0..9</c>.</summary>
    public static readonly string[] ControllerButtonActionNames =
        ["ps_triangle", "ps_square", "ps_circle", "ps_cross", "ps_r2", "ps_select", "ps_r1", "ps_l1", "ps_l2", "ps_start"];

    /// <summary>Player-facing DualShock 2 button names corresponding to slots <c>0..9</c>.</summary>
    public static readonly string[] ControllerButtonDisplayNames =
        ["Triangle", "Square", "Circle", "Cross", "R2", "Select", "R1", "L1", "L2", "Start"];

    private readonly byte[] _controllerBindings = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
    private int _screenOffsetX;
    private int _screenOffsetY;

    /// <summary>Saved horizontal screen adjustment in pixels (<c>-32..+32</c>) for retail Adjust Screen.</summary>
    public int ScreenOffsetX
    {
        get => _screenOffsetX;
        set => _screenOffsetX = Math.Clamp(value, -MaxScreenOffset, MaxScreenOffset);
    }

    /// <summary>Saved vertical screen adjustment in pixels (<c>-32..+32</c>) for retail Adjust Screen.</summary>
    public int ScreenOffsetY
    {
        get => _screenOffsetY;
        set => _screenOffsetY = Math.Clamp(value, -MaxScreenOffset, MaxScreenOffset);
    }

    /// <summary>Active screen offset applied to UI/presentation when <see cref="ScreenCustomize"/> is enabled; <c>(0, 0)</c> in Normal mode.</summary>
    public (int X, int Y) EffectiveScreenOffset => ScreenCustomize ? (_screenOffsetX, _screenOffsetY) : (0, 0);

    /// <summary>True if any configured controller action differs from the retail Normal layout.</summary>
    public bool HasCustomControllerBindings
    {
        get
        {
            for (int i = 0; i < ControllerActionCount; i++)
                if (_controllerBindings[i] != i) return true;
            return false;
        }
    }

    /// <summary>Returns the configured button slot (<c>0..9</c>) for <paramref name="action"/> regardless of Normal/Customize toggle.</summary>
    public int GetConfiguredControllerButton(Wild3ControllerAction action)
    {
        int idx = (int)action;
        return idx is >= 0 and < ControllerActionCount ? _controllerBindings[idx] : 0;
    }

    /// <summary>Returns the active button slot (<c>0..9</c>) for <paramref name="action"/> (custom layout when <see cref="ControllerCustomize"/> is true, Normal identity otherwise).</summary>
    public int GetEffectiveControllerButton(Wild3ControllerAction action)
    {
        int idx = (int)action;
        if (idx is < 0 or >= ControllerActionCount) return 0;
        return ControllerCustomize ? _controllerBindings[idx] : idx;
    }

    /// <summary>Returns the Godot input action name (e.g. <c>ps_triangle</c>) currently bound to <paramref name="action"/>.</summary>
    public string GetEffectiveInputAction(Wild3ControllerAction action) =>
        ControllerButtonActionNames[GetEffectiveControllerButton(action)];

    /// <summary>Returns the DualShock 2 button label currently configured for <paramref name="action"/>.</summary>
    public string GetConfiguredControllerButtonName(Wild3ControllerAction action) =>
        ControllerButtonDisplayNames[GetConfiguredControllerButton(action)];

    /// <summary>Bijectively assigns <paramref name="newButtonSlot"/> (<c>0..9</c>) to <paramref name="action"/>, swapping with whichever action previously held that button.</summary>
    public bool SwapControllerBinding(Wild3ControllerAction action, int newButtonSlot)
    {
        int idx = (int)action;
        if (idx is < 0 or >= ControllerActionCount || newButtonSlot is < 0 or >= ControllerActionCount) return false;
        byte prev = _controllerBindings[idx];
        byte target = (byte)newButtonSlot;
        if (prev == target) return false;
        for (int i = 0; i < ControllerActionCount; i++)
        {
            if (_controllerBindings[i] == target)
            {
                _controllerBindings[i] = prev;
                break;
            }
        }
        _controllerBindings[idx] = target;
        ControllerCustomize = true;
        return true;
    }

    /// <summary>Returns a snapshot of the 10 configured button slots for draft/revert operations.</summary>
    public byte[] SnapshotControllerBindings()
    {
        byte[] copy = new byte[ControllerActionCount];
        Array.Copy(_controllerBindings, copy, ControllerActionCount);
        return copy;
    }

    /// <summary>Restores a validated permutation of button slots <c>0..9</c>.</summary>
    public bool SetControllerBindings(ReadOnlySpan<byte> bindings)
    {
        if (bindings.Length != ControllerActionCount) return false;
        int seenMask = 0;
        for (int i = 0; i < ControllerActionCount; i++)
        {
            byte b = bindings[i];
            if (b >= ControllerActionCount) return false;
            int bit = 1 << b;
            if ((seenMask & bit) != 0) return false;
            seenMask |= bit;
        }
        for (int i = 0; i < ControllerActionCount; i++) _controllerBindings[i] = bindings[i];
        return true;
    }

    /// <summary>Resets all 10 controller bindings to the retail Normal DualShock 2 layout.</summary>
    public void ResetControllerBindingsToDefault()
    {
        for (int i = 0; i < ControllerActionCount; i++) _controllerBindings[i] = (byte)i;
    }

    /// <summary>Nudges the retail Adjust Screen offset by (<paramref name="dx"/>, <paramref name="dy"/>) pixels and activates <see cref="ScreenCustomize"/>.</summary>
    public void AdjustScreenOffset(int dx, int dy)
    {
        ScreenOffsetX = _screenOffsetX + dx;
        ScreenOffsetY = _screenOffsetY + dy;
        ScreenCustomize = true;
    }

    /// <summary>Resets retail Adjust Screen offset to <c>(0, 0)</c>.</summary>
    public void ResetScreenOffsetToDefault()
    {
        _screenOffsetX = 0;
        _screenOffsetY = 0;
    }

    /// <summary>
    /// Retail Battle Formation Action Order (<c>SCUS_972.03 0x002E58F1..0x002E590D</c>):
    /// <c>false</c> = <c>RFX Order</c> (default), <c>true</c> = <c>Manual</c> party roster order.
    /// </summary>
    public bool BattleManualActionOrder { get; set; }

    private readonly int[] _manualActionOrder = [0, 1, 2, 3];

    /// <summary>Returns the retail manual battle action turn rank (<c>0</c> = 1st .. <c>3</c> = 4th) assigned to party slot <paramref name="memberIndex"/>.</summary>
    public int GetManualActionRank(int memberIndex) =>
        memberIndex is >= 0 and < 4 ? _manualActionOrder[memberIndex] : Math.Max(0, memberIndex) % 4;

    /// <summary>
    /// Assigns manual action turn rank <paramref name="targetRank"/> (<c>0..3</c>) to party slot <paramref name="memberIndex"/>,
    /// swapping cleanly with the current holder so all four ranks remain uniquely assigned.
    /// </summary>
    public int SetManualActionRank(int memberIndex, int targetRank)
    {
        if (memberIndex is < 0 or >= 4) return 0;
        int rank = ((targetRank % 4) + 4) % 4;
        int current = _manualActionOrder[memberIndex];
        if (current == rank) return rank;
        for (int i = 0; i < 4; i++)
        {
            if (i != memberIndex && _manualActionOrder[i] == rank)
            {
                _manualActionOrder[i] = current;
                break;
            }
        }
        _manualActionOrder[memberIndex] = rank;
        return rank;
    }

    /// <summary>Rotates party slot <paramref name="memberIndex"/>'s manual action turn rank by <paramref name="delta"/> while preserving uniqueness across the active party.</summary>
    public int CycleManualActionRank(int memberIndex, int delta = 1)
    {
        if (memberIndex is < 0 or >= 4) return 0;
        int count = Math.Clamp(_party.Count, 2, 4);
        int current = _manualActionOrder[memberIndex];
        int next = ((current + delta) % count + count) % count;
        return SetManualActionRank(memberIndex, next);
    }

    /// <summary>Resets manual battle action turn ranks to default party slot order (<c>0, 1, 2, 3</c>).</summary>
    public void ResetManualActionOrder()
    {
        for (int i = 0; i < 4; i++) _manualActionOrder[i] = i;
    }

    /// <summary>Retail Sandcraft crew station titles (<c>SCUS_972.03 0x002E581C..0x002E583E</c>).</summary>
    public static readonly string[] SandcraftStationNames = ["Helmsman", "Harpooner", "Gunner", "Deckmate"];
    private readonly int[] _sandcraftCrewStations = [0, 1, 2, 3];

    /// <summary>Returns the retail Sandcraft crew station (<c>0=Helmsman, 1=Harpooner, 2=Gunner, 3=Deckmate</c>) assigned to party slot <paramref name="memberIndex"/>.</summary>
    public int GetSandcraftStation(int memberIndex) =>
        memberIndex is >= 0 and < 4 ? _sandcraftCrewStations[memberIndex] : Math.Max(0, memberIndex) % 4;

    /// <summary>Returns the retail Sandcraft crew station name for party slot <paramref name="memberIndex"/>.</summary>
    public string GetSandcraftStationName(int memberIndex) =>
        SandcraftStationNames[Math.Clamp(GetSandcraftStation(memberIndex), 0, SandcraftStationNames.Length - 1)];

    /// <summary>
    /// Rotates party slot <paramref name="memberIndex"/> to the next Sandcraft crew station, swapping cleanly
    /// with the current holder so all four stations remain uniquely assigned.
    /// </summary>
    public int CycleSandcraftStation(int memberIndex)
    {
        if (memberIndex is < 0 or >= 4) return 0;
        int current = _sandcraftCrewStations[memberIndex];
        int next = (current + 1) % 4;
        for (int i = 0; i < 4; i++)
        {
            if (i != memberIndex && _sandcraftCrewStations[i] == next)
            {
                _sandcraftCrewStations[i] = current;
                break;
            }
        }
        _sandcraftCrewStations[memberIndex] = next;
        return next;
    }

    /// <summary>Retail Auto Battle master toggle (<c>SCUS_972.03 0x002E3598..0x002E359C</c>: Auto Battle ON / OFF).</summary>
    public bool AutoBattleEnabled { get; set; }

    /// <summary>Retail Auto Battle global mode (<c>SCUS_972.03 0x002E35A0..0x002E35A8</c>: Manual, All-out Attack, Balanced Attack).</summary>
    public Wild3AutoBattleMode AutoBattleMode { get; set; } = Wild3AutoBattleMode.Manual;

    /// <summary>Whether Auto Battle will automatically plan and execute party rounds.</summary>
    public bool IsAutoBattleActive => AutoBattleEnabled && AutoBattleMode != Wild3AutoBattleMode.Manual;

    private readonly Wild3AutoBattleTactic[] _autoBattleTactics =
    [
        Wild3AutoBattleTactic.Shoot, Wild3AutoBattleTactic.Shoot, Wild3AutoBattleTactic.Shoot, Wild3AutoBattleTactic.Shoot,
    ];

    /// <summary>Returns party slot <paramref name="memberIndex"/>'s individual Balanced Attack tactic.</summary>
    public Wild3AutoBattleTactic GetAutoBattleTactic(int memberIndex) =>
        memberIndex is >= 0 and < 4 ? _autoBattleTactics[memberIndex] : Wild3AutoBattleTactic.Shoot;

    /// <summary>Sets party slot <paramref name="memberIndex"/>'s individual Balanced Attack tactic.</summary>
    public void SetAutoBattleTactic(int memberIndex, Wild3AutoBattleTactic tactic)
    {
        if (memberIndex is >= 0 and < 4)
            _autoBattleTactics[memberIndex] = tactic;
    }

    /// <summary>Cycles party slot <paramref name="memberIndex"/>'s individual Balanced Attack tactic.</summary>
    public Wild3AutoBattleTactic CycleAutoBattleTactic(int memberIndex)
    {
        if (memberIndex is < 0 or >= 4) return Wild3AutoBattleTactic.Shoot;
        var next = (Wild3AutoBattleTactic)(((int)_autoBattleTactics[memberIndex] + 1) % 5);
        _autoBattleTactics[memberIndex] = next;
        return next;
    }

    /// <summary>Clears party slot <paramref name="memberIndex"/>'s individual tactic back to Shoot (retail Delete, <c>0x002E35AC</c>).</summary>
    public void ClearAutoBattleTactic(int memberIndex)
    {
        if (memberIndex is >= 0 and < 4)
            _autoBattleTactics[memberIndex] = Wild3AutoBattleTactic.Shoot;
    }

    /// <summary>Cycles <see cref="AutoBattleMode"/> (Manual -&gt; All-out Attack -&gt; Balanced Attack -&gt; Manual) and syncs <see cref="AutoBattleEnabled"/>.</summary>
    public Wild3AutoBattleMode CycleAutoBattleMode()
    {
        AutoBattleMode = (Wild3AutoBattleMode)(((int)AutoBattleMode + 1) % 3);
        AutoBattleEnabled = AutoBattleMode != Wild3AutoBattleMode.Manual;
        return AutoBattleMode;
    }

    /// <summary>Returns the retail display name for <see cref="AutoBattleMode"/>.</summary>
    public static string AutoBattleModeName(Wild3AutoBattleMode mode) => mode switch
    {
        Wild3AutoBattleMode.AllOutAttack => "All-out Attack",
        Wild3AutoBattleMode.BalancedAttack => "Balanced Attack",
        _ => "Manual",
    };

    /// <summary>Returns the display name for an individual <see cref="Wild3AutoBattleTactic"/>.</summary>
    public static string AutoBattleTacticName(Wild3AutoBattleTactic tactic) => tactic switch
    {
        Wild3AutoBattleTactic.Guard => "Guard",
        Wild3AutoBattleTactic.Arcana => "Arcana",
        Wild3AutoBattleTactic.ForceAbility => "Force Ability",
        Wild3AutoBattleTactic.HealSupport => "Heal / Support",
        _ => "Shoot",
    };

    /// <summary>
    /// The Drifters' tool slots, three each, as retail keeps them in each member's record (0x664A30 plus 0xB0 a member,
    /// halfwords from +6): a slot holds the disc's tool number (the executable's names at 0x2D6478: Tindercrest,
    /// Galecrest, Changecrest, Boomerang, Radar, Radical Sneakers, Bomb, Mighty Gloves, Grappling Hook, Freezer Doll,
    /// Steady Doll, Kramer Dolls) or -1 while empty. A new game holds none: the longplay's opening shows TOOLS with
    /// nothing after it (671 s) until a script hands the Tindercrest over.
    /// </summary>
    private readonly short[] _toolSlots = [-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1];

    /// <summary>The tool in <paramref name="member"/>'s <paramref name="slot"/>, or -1 when it is empty.</summary>
    public int ToolInSlot(int member, int slot) => member is >= 0 and < 4 && slot is >= 0 and < 3 ? _toolSlots[member * 3 + slot] : -1;

    /// <summary>
    /// Hands tool <paramref name="number"/> over as retail's script does (the writer of expression tag 0x2A, 0x172310):
    /// it goes into member number/3's slot number%3, so each tool has one place.
    /// </summary>
    /// <summary>Retail New Game / New Game EX starting tool slots (<c>SCUS_972.03 0x004DBA78</c>, loaded by <c>0x0012F888..0x0012F8D8</c>): Jet starts with Boomerang (<c>#3</c>) and Clive starts with Bombs (<c>#6</c>).</summary>
    public static readonly short[] RetailStartingToolSlots = [-1, -1, -1, 3, -1, -1, 6, -1, -1, -1, -1, -1];

    /// <summary>Resets all 12 Drifter tool slots to retail New Game defaults (<c>SCUS_972.03 0x004DBA78</c>) and clears active tool slot cursors to 0.</summary>
    public void ResetToolSlotsToNewGame()
    {
        Array.Copy(RetailStartingToolSlots, _toolSlots, _toolSlots.Length);
        Array.Clear(_activeToolSlots);
    }

    public void GiveTool(int number)
    {
        if (number is >= 0 and < 12) _toolSlots[number] = (short)number;
    }

    /// <summary>
    /// Advances the retail countdown timer (<c>SCUS_972.03 0x00116488..0x00116578</c>) by <paramref name="frames"/> 60Hz ticks
    /// when <see cref="NoSaveEventFlag"/> (<c>Flag[2022]</c>) is active: decrements <c>V[101]</c> (<c>0x0066B404</c>) and,
    /// upon reaching <c>0</c>, clears <c>Flag[2022]</c> and returns <c>true</c> (event <c>2021</c> timeout).
    /// </summary>
    public bool TickRetailCountdownTimer(int frames = 1)
    {
        if (frames <= 0 || NoSaveEventFlag >= _values.Length || _values[NoSaveEventFlag] == 0)
            return false;
        if (BattleTurnsRegister >= ScriptRegisters.Count) return false;
        int remaining = ScriptRegisters[BattleTurnsRegister];
        if (remaining <= 0)
        {
            _values[NoSaveEventFlag] = 0;
            return true;
        }
        int next = Math.Max(0, remaining - frames);
        ScriptRegisters[BattleTurnsRegister] = next;
        if (next == 0)
        {
            _values[NoSaveEventFlag] = 0;
            return true;
        }
        return false;
    }

    /// <summary>When true, party members automatically reload when attempting to shoot with 0 bullets.</summary>
    public bool AutoReload { get; set; }

    /// <summary>Unlocks door <paramref name="doorId"/> (0..63) by consuming 1 retail Duplicator (item 26).</summary>
    public bool UnlockDoorWithDuplicator(int doorId)
    {
        if (doorId < 0 || doorId >= 64) return false;
        ulong bit = 1UL << doorId;
        if ((OpenedDoors & bit) != 0) return false;
        int dups = GetItemCount(Wild3ItemIds.Duplicator);
        if (dups <= 0) return false;
        SetItemCount(Wild3ItemIds.Duplicator, dups - 1);
        OpenedDoors |= bit;
        return true;
    }

    /// <summary>True when Duplicator door <paramref name="doorId"/> has been unlocked.</summary>
    public bool IsDoorUnlocked(int doorId) => doorId >= 0 && doorId < 64 && (OpenedDoors & (1UL << doorId)) != 0;

    /// <summary>EXP awarded by the most recent <see cref="OpenGrabBag"/> call (500 for Grab Bag, 1,000 for Big Grab Bag).</summary>
    public int LastGrabBagExpGained { get; private set; }
    /// <summary>Levels gained by the target Drifter on the most recent <see cref="OpenGrabBag"/> call.</summary>
    public int LastGrabBagLevelsGained { get; private set; }

    /// <summary>
    /// Opens a retail Grab Bag (item 21, <c>+500 EXP</c> <c>0x1F4</c>) or Big Grab Bag (item 22, <c>+1,000 EXP</c> <c>0x3E8</c>)
    /// on <paramref name="memberIndex"/> (<c>SCUS_972.03 0x002261E4..0x002263A4</c>), rejecting Drifters at Lv100 and
    /// applying every crossed level-up against <see cref="ExperienceTable"/>.
    /// </summary>
    public bool OpenGrabBag(bool big, int memberIndex = 0, Random? rng = null)
    {
        LastGrabBagExpGained = 0;
        LastGrabBagLevelsGained = 0;
        int itemId = big ? Wild3ItemIds.BigGrabBag : Wild3ItemIds.GrabBag;
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        if (m.Hp <= 0 || m.Level >= Wild3PartyMember.MaxLevel || !TryConsumeItem(itemId)) return false;
        int expGain = big ? 1000 : 500;
        int maxExp = ExperienceTable.Count > 0 ? ExperienceTable[^1] : int.MaxValue;
        m.Experience = (int)Math.Min(maxExp, (long)m.Experience + expGain);
        LastGrabBagExpGained = expGain;
        int beforeLevel = m.Level;
        bool hasCorpseRing = GetItemCount(Wild3ItemIds.CorpseRing) > 0;
        Random r = rng ?? Random.Shared;
        while (m.Level < Wild3PartyMember.MaxLevel && m.Level - 1 < ExperienceTable.Count && m.Experience >= ExperienceTable[m.Level - 1])
            m.ApplyLevelUp(StatsFor(m), hasCorpseRing, r, effectiveMaxHpResolver: p => EffectiveMaxHp(p));
        LastGrabBagLevelsGained = m.Level - beforeLevel;
        if (LastGrabBagLevelsGained > 0) SyncVehicleMaxHp();
        return true;
    }

    /// <summary>Count of unlocked retail EX File extras (0..8).</summary>
    public int UnlockedExCount => System.Numerics.BitOperations.PopCount((uint)UnlockedExExtras & 0xFFu);

    /// <summary>Formats a single EX File extra using retail <c>SCUS_972.03 0x002E4258</c> labels when available.</summary>
    public static string FormatExExtraLabel(Wild3ExUnlock extra, Wild3Executable? executable = null) => extra switch
    {
        Wild3ExUnlock.SoundTest => "Sound Test (Music Box)",
        Wild3ExUnlock.MonsterEncyclopedia => "Monster Encyclopedia",
        Wild3ExUnlock.ArtGallery => "Art Gallery",
        Wild3ExUnlock.EventTheater => "Event Theater",
        Wild3ExUnlock.MiniGames => "Mini-Games",
        Wild3ExUnlock.ExtraBosses => "Extra Bosses",
        Wild3ExUnlock.NewGamePlus => executable is { ExFileLabels.Count: > 9 } && executable.ExFileLabels[9].Length > 0
            ? executable.ExFileLabels[9] : "New Game EX",
        Wild3ExUnlock.Costumes => "Alternate Costumes",
        _ => "None",
    };

    /// <summary>Formats all currently unlocked EX File extras as a readable retail comma-separated summary.</summary>
    public string FormatUnlockedExExtras(Wild3Executable? executable = null)
    {
        if (UnlockedExExtras == Wild3ExUnlock.None) return "None";
        Wild3ExUnlock[] order =
        [
            Wild3ExUnlock.SoundTest, Wild3ExUnlock.MonsterEncyclopedia, Wild3ExUnlock.ArtGallery,
            Wild3ExUnlock.EventTheater, Wild3ExUnlock.MiniGames, Wild3ExUnlock.ExtraBosses,
            Wild3ExUnlock.NewGamePlus, Wild3ExUnlock.Costumes,
        ];
        var parts = new List<string>(8);
        foreach (Wild3ExUnlock flag in order)
            if (UnlockedExExtras.HasFlag(flag)) parts.Add(FormatExExtraLabel(flag, executable));
        return parts.Count > 0 ? string.Join(", ", parts) : "None";
    }

    /// <summary>Base retail game flag for the 4 EX File unlock categories (<c>Flag[3932..3935]</c>, <c>SCUS_972.03 0x002A7028</c> / <c>0x002A72C8</c>).</summary>
    public const int ExFileUnlockFlagBase = 3932;

    /// <summary>
    /// Retail EX File Key cost table (<c>SCUS_972.03 0x004DF3C0</c>, <c>gp - 31920</c>, total 15 keys):
    /// Slot 0 (Music Box / Sound Test, Flag 3932) = 1, Slot 1 (Opening/Event Theater, Flag 3933) = 8,
    /// Slot 2 (Intermission/Art Gallery, Flag 3934) = 4, Slot 3 (New Game EX, Flag 3935) = 2.
    /// </summary>
    public static int RetailExFileKeyCost(int exSlot) => exSlot switch
    {
        0 => 1,
        1 => 8,
        2 => 4,
        3 => 2,
        _ => 0,
    };

    /// <summary>Retail EX File Key cost (<c>SCUS_972.03 0x004DF3C0</c>) for <paramref name="extra"/>.</summary>
    public static int RetailExFileKeyCost(Wild3ExUnlock extra) => extra switch
    {
        Wild3ExUnlock.SoundTest => 1,
        Wild3ExUnlock.EventTheater => 8,
        Wild3ExUnlock.ArtGallery => 4,
        Wild3ExUnlock.NewGamePlus => 2,
        _ => 1,
    };

    private static int RetailExSlotForExtra(Wild3ExUnlock extra) => extra switch
    {
        Wild3ExUnlock.SoundTest => 0,
        Wild3ExUnlock.EventTheater => 1,
        Wild3ExUnlock.ArtGallery => 2,
        Wild3ExUnlock.NewGamePlus => 3,
        _ => -1,
    };

    private static Wild3ExUnlock ExtraForRetailExSlot(int exSlot) => exSlot switch
    {
        0 => Wild3ExUnlock.SoundTest,
        1 => Wild3ExUnlock.EventTheater,
        2 => Wild3ExUnlock.ArtGallery,
        3 => Wild3ExUnlock.NewGamePlus,
        _ => Wild3ExUnlock.None,
    };

    /// <summary>
    /// Unlocks retail EX File slot <paramref name="exSlot"/> (<c>0..3</c>) matching <c>SCUS_972.03 0x002A7230..0x002A72D4</c>:
    /// checks and consumes <see cref="RetailExFileKeyCost(int)"/> copies of Item <c>#97 EX File Key</c> (<c>0x61</c>),
    /// sets <c>Flag[3932 + exSlot] = 1</c>, and activates the matching <see cref="UnlockedExExtras"/> bit.
    /// </summary>
    public bool TryUnlockRetailExFile(int exSlot)
    {
        int cost = RetailExFileKeyCost(exSlot);
        Wild3ExUnlock extra = ExtraForRetailExSlot(exSlot);
        if (cost <= 0 || extra == Wild3ExUnlock.None) return false;
        int flag = ExFileUnlockFlagBase + exSlot;
        bool alreadyFlag = flag < _values.Length && _values[flag] != 0;
        if (alreadyFlag || UnlockedExExtras.HasFlag(extra)) return false;
        int heldKeys = GetItemCount(Wild3ItemIds.ExFileKey);
        if (heldKeys < cost) return false;
        SetItemCount(Wild3ItemIds.ExFileKey, heldKeys - cost);
        if (flag < _values.Length) _values[flag] = 1;
        UnlockedExExtras |= extra;
        return true;
    }

    /// <summary>Combined available EX File Keys (<see cref="ExFileKeys"/> plus held Item <c>#97 EX File Key</c>).</summary>
    public int TotalExFileKeys => Math.Max(0, ExFileKeys) + GetItemCount(Wild3ItemIds.ExFileKey);

    /// <summary>
    /// Unlocks <paramref name="extra"/> using its exact retail <c>SCUS_972.03 0x004DF3C0</c> EX File Key cost
    /// (<c>1/8/4/2</c> for Sound Test / Event Theater / Art Gallery / New Game EX; <c>1</c> for extended extras),
    /// consuming held Item <c>#97 EX File Key</c> first (<c>0x002A7240..0x002A728C</c>), then <see cref="ExFileKeys"/>,
    /// and setting retail <c>Flag[3932..3935]</c> (<c>0x002A72C8</c>).
    /// </summary>
    public bool TryUnlockRetailExExtra(Wild3ExUnlock extra)
    {
        if (extra == Wild3ExUnlock.None || UnlockedExExtras.HasFlag(extra)) return false;
        int slot = RetailExSlotForExtra(extra);
        if (slot >= 0 && ExFileUnlockFlagBase + slot < _values.Length && _values[ExFileUnlockFlagBase + slot] != 0)
        {
            UnlockedExExtras |= extra;
            return false;
        }
        int cost = RetailExFileKeyCost(extra);
        if (cost <= 0 || TotalExFileKeys < cost) return false;
        int heldItems = GetItemCount(Wild3ItemIds.ExFileKey);
        int fromItems = Math.Min(heldItems, cost);
        if (fromItems > 0) SetItemCount(Wild3ItemIds.ExFileKey, heldItems - fromItems);
        int fromLegacy = cost - fromItems;
        if (fromLegacy > 0) ExFileKeys -= fromLegacy;
        UnlockedExExtras |= extra;
        if (slot >= 0 && ExFileUnlockFlagBase + slot < _values.Length)
            _values[ExFileUnlockFlagBase + slot] = 1;
        return true;
    }

    /// <summary>Spends 1 EX File Key (or 1 held Item <c>#97 EX File Key</c>) to unlock <paramref name="extra"/> in the EX File menu and sets its retail <c>Flag[3932..3935]</c>.</summary>
    public bool UnlockExExtra(Wild3ExUnlock extra)
    {
        if (extra == Wild3ExUnlock.None || UnlockedExExtras.HasFlag(extra)) return false;
        if (ExFileKeys > 0) ExFileKeys--;
        else if (!TryConsumeItem(Wild3ItemIds.ExFileKey)) return false;
        UnlockedExExtras |= extra;
        int slot = RetailExSlotForExtra(extra);
        if (slot >= 0 && ExFileUnlockFlagBase + slot < _values.Length)
            _values[ExFileUnlockFlagBase + slot] = 1;
        return true;
    }

    /// <summary>Spends 1 EX File Key (or 1 held Item <c>#97 EX File Key</c>) to unlock the next locked retail EX File extra in order, returning it (or <see cref="Wild3ExUnlock.None"/>).</summary>
    public Wild3ExUnlock UnlockNextExExtra()
    {
        if (ExFileKeys <= 0 && GetItemCount(Wild3ItemIds.ExFileKey) <= 0) return Wild3ExUnlock.None;
        ReadOnlySpan<Wild3ExUnlock> order = [
            Wild3ExUnlock.SoundTest, Wild3ExUnlock.MonsterEncyclopedia, Wild3ExUnlock.ArtGallery, Wild3ExUnlock.EventTheater,
            Wild3ExUnlock.MiniGames, Wild3ExUnlock.ExtraBosses, Wild3ExUnlock.NewGamePlus, Wild3ExUnlock.Costumes
        ];
        foreach (Wild3ExUnlock extra in order)
            if (UnlockExExtra(extra)) return extra;
        return Wild3ExUnlock.None;
    }

    /// <summary>
    /// Uses a retail LVL Apple (item 23, <c>SCUS_972.03 0x002263A4..0x00226440</c>) to grant +1 Level
    /// and sync <see cref="Wild3PartyMember.Experience"/> to the new level's floor in <see cref="ExperienceTable"/>.
    /// </summary>
    public bool UseLvlApple(int memberIndex, Random? rng = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        if (m.Hp <= 0 || m.Level >= Wild3PartyMember.MaxLevel || !TryConsumeItem(Wild3ItemIds.LvlApple)) return false;
        bool hasCorpseRing = GetItemCount(Wild3ItemIds.CorpseRing) > 0;
        m.ApplyLevelUp(StatsFor(m), hasCorpseRing, rng ?? Random.Shared, effectiveMaxHpResolver: p => EffectiveMaxHp(p));
        if (m.Level >= 2 && m.Level - 2 < ExperienceTable.Count)
            m.Experience = ExperienceTable[m.Level - 2];
        SyncVehicleMaxHp();
        return true;
    }

    /// <summary>Uses a retail Tiny Flower (item 16) to raise <paramref name="memberIndex"/>'s Luck rating by 1 step (up to Best).</summary>
    public bool UseTinyFlower(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        // SCUS_972.03 0x002261A0..0x002261D0: checks effective Luck (0x664A2A = min(4, baseLuck + PS#54)) < 4 before incrementing base Luck.
        int effLuck = Math.Min(4, (int)m.Luck + Math.Max(0, GetEffectivePersonalSkillRank(m, Wild3PersonalSkill.LuckBoost)));
        if (m.Hp <= 0 || effLuck >= (int)Wild3Luck.Best || m.Luck >= Wild3Luck.Best || !TryConsumeItem(Wild3ItemIds.TinyFlower)) return false;
        m.Luck = (Wild3Luck)((int)m.Luck + 1);
        return true;
    }

    /// <summary>Opens a locked treasure chest using 1 retail Duplicator (item 26).</summary>
    public bool OpenLockedChest(int chestId, int itemId, int quantity = 1)
    {
        if (chestId < 0 || chestId >= 384 || quantity <= 0 || IsChestOpened(chestId)) return false;
        int dups = GetItemCount(Wild3ItemIds.Duplicator);
        if (dups <= 0) return false;
        SetItemCount(Wild3ItemIds.Duplicator, dups - 1);
        return OpenChest(chestId, itemId, quantity);
    }

    /// <summary>Uses retail Seed Powder (item 11) to instantly mature all planted Secret Garden plots.</summary>
    public bool UseSeedPowder()
    {
        int qty = GetItemCount(Wild3ItemIds.SeedPowder);
        if (qty <= 0) return false;
        bool anyGrowing = false;
        for (int i = 0; i < 4; i++) if (_gardenItem[i] >= 0 && _gardenGrowth[i] < 3) { anyGrowing = true; break; }
        if (!anyGrowing) return false;
        SetItemCount(Wild3ItemIds.SeedPowder, qty - 1);
        for (int i = 0; i < 4; i++) if (_gardenItem[i] >= 0) _gardenGrowth[i] = 3;
        return true;
    }

    /// <summary>
    /// Uses the reusable retail <c>#27 Exodus Orb</c> (<c>SCUS_972.03 0x0018D4D0..0x0018D538</c>,
    /// <c>0x002E7A89[27] = 0x41</c>, non-consumable key item) to warp out of a dungeon to the Filgaia World Map.
    /// </summary>
    public bool UseExodusOrb(int worldMapModule = 0, int worldMapSlice = 0)
    {
        if (GetItemCount(Wild3ItemIds.ExodusOrb) <= 0) return false;
        StageModule = worldMapModule;
        MapSlice = worldMapSlice;
        return true;
    }

    /// <summary>
    /// Uses the reusable retail <c>#28 Teleport Orb</c> (<c>SCUS_972.03 0x0018D4D0..0x0018D538</c>,
    /// <c>0x002E7A89[28] = 0x41</c>, non-consumable key item) to fast-travel directly to <paramref name="destinationStageModule"/>.
    /// </summary>
    public bool UseTeleportOrb(int destinationStageModule, int destinationSlice = 0)
    {
        if (destinationStageModule < 0 || GetItemCount(Wild3ItemIds.TeleportOrb) <= 0) return false;
        StageModule = destinationStageModule;
        MapSlice = Math.Max(0, destinationSlice);
        return true;
    }

    /// <summary>
    /// Builds the exact retail <c>#28 Teleport Orb</c> destination menu (<c>SCUS_972.03 0x00224CE0..0x00224E18</c>):
    /// prepends Lombardia (<c>loc = -1</c>, <c>str = 59</c>) when <c>Flag[1998]</c> is set and Sandcraft
    /// (<c>loc = -2</c>, <c>str = 60</c>) when <c>Flag[1997]</c> is set, followed by all discovered entries from
    /// <c>0x002EF6D0</c> whose <c>0x002F0860</c> discovered flag is non-zero.
    /// </summary>
    /// <summary>Retail Overworld Horse unlock flag (<c>SCUS_972.03 0x00225570</c>: <c>Flag[1996]</c>).</summary>
    public const int HorseUnlockedFlag = 1996;
    /// <summary>Retail Sandcraft unlock flag (<c>SCUS_972.03 0x00224D48</c>: <c>Flag[1997]</c>).</summary>
    public const int SandcraftUnlockedFlag = 1997;
    /// <summary>Retail Lombardia unlock flag (<c>SCUS_972.03 0x00224D00</c>: <c>Flag[1998]</c>).</summary>
    public const int LombardiaUnlockedFlag = 1998;

    public List<Wild3TeleportOrbDestination> GetAvailableTeleportOrbDestinations(Wild3Executable executable)
    {
        var list = new List<Wild3TeleportOrbDestination>(20);
        if (executable is null) return list;
        bool hasLombardia = IsTransportUnlocked(Wild3Transport.Lombardia)
            || (LombardiaUnlockedFlag < _values.Length && _values[LombardiaUnlockedFlag] != 0);
        if (hasLombardia)
        {
            string lName = 59 < executable.FilgaiaLocations.Count ? executable.FilgaiaLocations[59] : "Lombardia";
            list.Add(new Wild3TeleportOrbDestination(-1, 59, (short)LombardiaUnlockedFlag, lName));
        }
        bool hasSandcraft = IsTransportUnlocked(Wild3Transport.Sandcraft)
            || (SandcraftUnlockedFlag < _values.Length && _values[SandcraftUnlockedFlag] != 0);
        if (hasSandcraft)
        {
            string sName = 60 < executable.FilgaiaLocations.Count ? executable.FilgaiaLocations[60] : "Sandcraft";
            list.Add(new Wild3TeleportOrbDestination(-2, 60, (short)SandcraftUnlockedFlag, sName));
        }
        foreach (Wild3TeleportOrbDestination dest in executable.TeleportOrbDestinations)
        {
            if (dest.DiscoveredFlag > 0 && dest.DiscoveredFlag < _values.Length && _values[dest.DiscoveredFlag] != 0)
                list.Add(dest);
        }
        return list;
    }

    /// <summary>True when the party holds retail <c>#29 Tracker</c> (<c>0x002DFB88</c>: tracks travelled Overworld routes).</summary>
    public bool HasTracker => GetItemCount(Wild3ItemIds.Tracker) > 0;
    /// <summary>True when the party holds retail <c>#30 Map Scope</c> (<c>0x002DFB88</c>: projects Overworld coordinates/mini-map).</summary>
    public bool HasMapScope => GetItemCount(Wild3ItemIds.MapScope) > 0;
    /// <summary>True when the party holds retail <c>#31 World Screen</c> (<c>0x002DFB88</c>: displays the entire Filgaia world map).</summary>
    public bool HasWorldScreen => GetItemCount(Wild3ItemIds.WorldScreen) > 0;
    /// <summary>True when the party holds retail <c>#33 Item Scope</c> (<c>0x002DFB88</c>: adds field item search to Search Radar).</summary>
    public bool HasItemScope => GetItemCount(Wild3ItemIds.ItemScope) > 0;
    /// <summary>True when the party holds retail <c>#36 Sonar Kit</c> (<c>0x002DFB88</c>: displays undiscovered symbols/items within Map Scope range).</summary>
    public bool HasSonarKit => GetItemCount(Wild3ItemIds.SonarKit) > 0;
    /// <summary>True when the party holds retail <c>#129 Black Pass</c> (<c>0x002DFB88</c>: Black Market membership card).</summary>
    public bool HasBlackPass => GetItemCount(Wild3ItemIds.BlackPass) > 0;
    /// <summary>True when the party holds retail <c>#154 Gold License</c> (<c>0x002DFB88</c>: 50% off all shop/service guilds).</summary>
    public bool HasGoldLicense => GetItemCount(Wild3ItemIds.GoldLicense) > 0;

    /// <summary>Most recent Filgaia Train Station warped to via <see cref="UseWarpStar"/> (<c>-1</c> if none).</summary>
    public int LastWarpStarStationId { get; private set; } = -1;
    /// <summary>Retail Filgaia Overworld coordinates of the most recent <see cref="UseWarpStar"/> destination.</summary>
    public (int WorldX, int WorldZ) LastWarpStarWorldCoords { get; private set; }

    /// <summary>Retail <c>#29 Tracker</c> active trail toggle flag (<c>SCUS_972.03 0x002254F8..0x00225524</c>, <c>Flag[2035]</c>).</summary>
    public const int RetailTrackerActiveFlag = 2035;
    /// <summary>Retail first Horseback ride tutorial flag (<c>SCUS_972.03 0x0013A9B8..0x0013A9E0</c>, triggers Global Event <c>1989</c>).</summary>
    public const int FirstHorseRideFlag = 1992;
    /// <summary>Retail first Horseback ride Global Event ID (<c>SCUS_972.03 0x0013A9DC</c>).</summary>
    public const int FirstHorseRideEventId = 1989;
    /// <summary>Retail first Sandcraft ride tutorial flag (<c>SCUS_972.03 0x0013A234..0x0013A258</c>, triggers Global Event <c>1990</c>).</summary>
    public const int FirstSandcraftRideFlag = 1993;
    /// <summary>Retail first Sandcraft ride Global Event ID (<c>SCUS_972.03 0x0013A258</c>).</summary>
    public const int FirstSandcraftRideEventId = 1990;
    /// <summary>Retail first Dash / Sprint tutorial flag (<c>SCUS_972.03 0x001392E8..0x00139310</c> &amp; <c>0x0013C428</c>, triggers Global Event <c>2010</c>).</summary>
    public const int FirstDashTutorialFlag = 2015;
    /// <summary>Retail first Dash / Sprint tutorial Global Event ID (<c>SCUS_972.03 0x0013930C</c>).</summary>
    public const int FirstDashTutorialEventId = 2010;
    /// <summary>Retail Horse dismount blocked Common Event ID (<c>SCUS_972.03 0x0013B1D8: jal 0x177650(0, 0x79F)</c>).</summary>
    public const int OverworldHorseDismountBlockedEventId = 1951;
    /// <summary>Retail Sandcraft disembark blocked Common Event ID (<c>SCUS_972.03 0x0013A4FC: jal 0x177650(0, 0x7A8)</c>).</summary>
    public const int OverworldSandcraftDisembarkBlockedEventId = 1960;
    /// <summary>Retail Lombardia landing blocked Common Event ID (<c>SCUS_972.03 0x00139DB8: jal 0x177650(0, 0x7AB)</c>).</summary>
    public const int OverworldLombardiaLandBlockedEventId = 1963;

    /// <summary>Resolves the retail Overworld disembark/landing blocked Common Event ID (<c>1951</c> Horse, <c>1960</c> Sandcraft, <c>1963</c> Lombardia).</summary>
    public static int ResolveOverworldDisembarkBlockedEventId(Wild3Transport transport) => transport switch
    {
        Wild3Transport.Horse => OverworldHorseDismountBlockedEventId,
        Wild3Transport.Sandcraft => OverworldSandcraftDisembarkBlockedEventId,
        Wild3Transport.Lombardia => OverworldLombardiaLandBlockedEventId,
        _ => -1,
    };

    private readonly Dictionary<Wild3Transport, (float WorldX, float WorldZ)> _parkedOverworldVehicles = new();

    /// <summary>Records the parked Filgaia Overworld PS2 coordinates for <paramref name="transport"/> on disembark/landing (<c>SCUS_972.03 0x00139F58</c> / <c>0x0013A6F0</c> / <c>0x0013B2D0</c>).</summary>
    public void SetParkedOverworldVehiclePosition(Wild3Transport transport, float worldX, float worldZ)
    {
        if (transport == Wild3Transport.Foot) return;
        _parkedOverworldVehicles[transport] = (worldX, worldZ);
    }

    /// <summary>Retrieves the parked Filgaia Overworld PS2 coordinates for <paramref name="transport"/> if previously parked.</summary>
    public bool TryGetParkedOverworldVehiclePosition(Wild3Transport transport, out float worldX, out float worldZ)
    {
        if (_parkedOverworldVehicles.TryGetValue(transport, out (float WorldX, float WorldZ) pos))
        {
            worldX = pos.WorldX;
            worldZ = pos.WorldZ;
            return true;
        }
        worldX = 0f;
        worldZ = 0f;
        return false;
    }

    /// <summary>Returns the nearest unlocked parked Filgaia Overworld vehicle within <paramref name="maxDistance"/> PS2 units, or <see cref="Wild3Transport.Foot"/> if none.</summary>
    public Wild3Transport FindNearbyParkedOverworldVehicle(float worldX, float worldZ, float maxDistance = 90f)
    {
        Wild3Transport best = Wild3Transport.Foot;
        float bestDistSq = maxDistance * maxDistance;
        foreach (KeyValuePair<Wild3Transport, (float WorldX, float WorldZ)> kv in _parkedOverworldVehicles)
        {
            if (kv.Key == Wild3Transport.Foot || !IsTransportUnlocked(kv.Key)) continue;
            float dx = kv.Value.WorldX - worldX;
            float dz = kv.Value.WorldZ - worldZ;
            float d2 = dx * dx + dz * dz;
            if (d2 <= bestDistSq)
            {
                bestDistSq = d2;
                best = kv.Key;
            }
        }
        return best;
    }

    /// <summary>True once retail first Dash tutorial (<c>Flag[2015]</c>, <c>SCUS_972.03 0x0013C428</c>) is completed, enabling dash-ram hit state.</summary>
    public bool HasCompletedFirstDashTutorial => ReadFlagSafe(FirstDashTutorialFlag);

    /// <summary>
    /// Evaluates retail first Dash tutorial trigger (<c>SCUS_972.03 0x001392D8..0x00139314</c>):
    /// sets <c>Flag[2015] = 1</c> once and returns Global Event <c>2010</c>, or <c>-1</c> if already seen.
    /// </summary>
    public int TryTriggerFirstDashTutorialEvent()
    {
        if (FirstDashTutorialFlag >= _values.Length || _values[FirstDashTutorialFlag] != 0) return -1;
        _values[FirstDashTutorialFlag] = 1;
        return FirstDashTutorialEventId;
    }

    /// <summary>Retail on-foot base walk / initial dash speed (<c>SCUS_972.03 0x00133960/0x00133968</c>: <c>4.5f</c> PS2 units/frame at 60Hz).</summary>
    public const float RetailFieldWalkSpeedPs2PerFrame = 4.5f;
    /// <summary>Retail on-foot full Dash top speed (<c>SCUS_972.03 0x00133988/0x0013C3F0</c>: <c>9.0f</c> PS2 units/frame = 2.0x walk).</summary>
    public const float RetailFieldMaxDashSpeedPs2PerFrame = 9.0f;
    /// <summary>Retail on-foot Dash acceleration &amp; Skid deceleration (<c>SCUS_972.03 0x001339BC/0x00133A18</c>: <c>0.28125f</c> PS2 units/frame^2 -> 16 frames ramp, 32 frames full skid).</summary>
    public const float RetailFieldDashAccelPs2PerFrame = 0.28125f;
    /// <summary>Retail consecutive walk frames pushing against a ledge edge before entering Edge Brace (<c>SCUS_972.03 0x0013C4B0</c>: <c>4</c> frames).</summary>
    public const int RetailFieldLedgeBraceWalkFrames = 4;
    /// <summary>Retail forward collision probe distance for Ledge Edge Brace (<c>SCUS_972.03 0x001335B0</c>: <c>50.0f</c> PS2 units).</summary>
    public const float RetailFieldLedgeDropProbeDistance = 50.0f;
    /// <summary>Retail downward floor-drop threshold for Ledge Edge Brace (<c>SCUS_972.03 0x00133604</c>: <c>-35.0f</c> PS2 units).</summary>
    public const float RetailFieldLedgeDropProbeDepth = -35.0f;

    /// <summary>
    /// Steps the retail 60Hz on-foot Field Dash / Skid physics state machine (<c>SCUS_972.03 0x00133820..0x00133B30</c>,
    /// reset helper <c>0x0012EB10</c>). Returns the effective movement speed multiplier relative to walk speed
    /// (<c>1.0f</c> walking, <c>1.0f..2.0f</c> dashing, <c>2.0f..0.0f</c> skidding).
    /// </summary>
    public static float StepFieldDashPhysics(
        ref Wild3FieldDashState state,
        ref int phase,
        ref float speedPs2PerFrame,
        bool dashHeld,
        bool moving,
        bool canDash,
        float deltaSeconds)
    {
        if (!canDash || deltaSeconds <= 0f)
        {
            if (!canDash)
            {
                state = Wild3FieldDashState.Idle;
                phase = 0;
                speedPs2PerFrame = 0f;
            }
            return moving ? 1.0f : 0f;
        }

        float frames = deltaSeconds * 60f;
        bool activeDashInput = dashHeld && moving;
        if (activeDashInput)
        {
            if (state == Wild3FieldDashState.Idle)
            {
                state = Wild3FieldDashState.Dashing;
                phase = 1;
                speedPs2PerFrame = RetailFieldWalkSpeedPs2PerFrame;
            }
            else
            {
                if (state == Wild3FieldDashState.Skidding)
                {
                    state = Wild3FieldDashState.Dashing;
                    phase = Math.Max(phase, 2);
                    if (speedPs2PerFrame < RetailFieldWalkSpeedPs2PerFrame)
                        speedPs2PerFrame = RetailFieldWalkSpeedPs2PerFrame;
                }
                speedPs2PerFrame += RetailFieldDashAccelPs2PerFrame * frames;
                if (speedPs2PerFrame >= RetailFieldMaxDashSpeedPs2PerFrame)
                {
                    speedPs2PerFrame = RetailFieldMaxDashSpeedPs2PerFrame;
                    phase = 3; // SCUS_972.03 0x001339F0: full-speed dash reached
                }
            }
            return speedPs2PerFrame / RetailFieldWalkSpeedPs2PerFrame;
        }

        if (state != Wild3FieldDashState.Idle)
        {
            speedPs2PerFrame -= RetailFieldDashAccelPs2PerFrame * frames;
            if (phase < 2)
            {
                // SCUS_972.03 0x00133A90..0x00133AB0: sub-peak dash decelerates smoothly back to walk speed or idle.
                if (moving && speedPs2PerFrame > RetailFieldWalkSpeedPs2PerFrame)
                {
                    state = Wild3FieldDashState.Skidding;
                    return speedPs2PerFrame / RetailFieldWalkSpeedPs2PerFrame;
                }
                state = Wild3FieldDashState.Idle;
                phase = 0;
                speedPs2PerFrame = 0f;
                return moving ? 1.0f : 0f;
            }

            // SCUS_972.03 0x00133A14..0x00133A8C: peak-speed dash enters Skid state (2) and coasts to 0.0f.
            if (speedPs2PerFrame <= 0f)
            {
                state = Wild3FieldDashState.Idle;
                phase = 0;
                speedPs2PerFrame = 0f;
                return moving ? 1.0f : 0f;
            }
            state = Wild3FieldDashState.Skidding;
            return speedPs2PerFrame / RetailFieldWalkSpeedPs2PerFrame;
        }

        return moving ? 1.0f : 0f;
    }

    /// <summary>
    /// Snaps a Drifter's facing yaw to the nearest retail 8-way cardinal/diagonal angle
    /// (<c>SCUS_972.03 0x001336A0..0x00133708</c>: <c>(dir - 4) * PI / 4</c>) on Ledge Edge Brace.
    /// </summary>
    public static float ComputeRetailLedgeBraceYaw(float currentYawRadians)
    {
        const float step = MathF.PI / 4f;
        return MathF.Round(currentYawRadians / step) * step;
    }

    /// <summary>Retail Overworld Horse full gallop speed (<c>SCUS_972.03 0x0013AE80</c>: <c>10.35f</c> PS2 units/frame).</summary>
    public const float RetailHorseGallopSpeedPs2PerFrame = 10.35f;
    /// <summary>Retail Overworld Horse chasm jump duration (<c>SCUS_972.03 0x0013B25C</c>: <c>32</c> frames at 60Hz).</summary>
    public const int RetailHorseJumpFrames = 32;
    /// <summary>Retail Overworld Horse chasm jump horizontal probe/span (<c>SCUS_972.03 0x0013AEBC</c>: <c>331.2f</c> PS2 units = 10.35 * 32).</summary>
    public const float RetailHorseJumpDistancePs2 = 331.2f;
    /// <summary>Retail Overworld Horse jump sinusoidal phase increment (<c>SCUS_972.03 0x0013B234</c>: <c>PI / 32</c> rad/frame).</summary>
    public const float RetailHorseJumpArcStepRad = MathF.PI / 32f;
    /// <summary>Retail Overworld Horse chasm jump peak vertical arc height in PS2 units.</summary>
    public const float RetailHorseJumpPeakHeightPs2 = 42.0f;

    /// <summary>
    /// Evaluates the retail 32-frame sinusoidal Overworld Horse chasm jump arc (<c>SCUS_972.03 0x0013AF28..0x0013AF60</c>,
    /// <c>0x0013B230..0x0013B274</c>) from <paramref name="startY"/> to <paramref name="landY"/>.
    /// </summary>
    public static (float Y, bool Landed) EvaluateRetailHorseJumpArc(
        float startY,
        float landY,
        float frame,
        int totalFrames = RetailHorseJumpFrames,
        float peakHeight = RetailHorseJumpPeakHeightPs2)
    {
        int n = Math.Max(1, totalFrames);
        if (frame >= n) return (landY, true);
        float t = Math.Clamp(frame / n, 0f, 1f);
        float baseY = startY + (landY - startY) * t;
        float arcY = MathF.Sin(t * MathF.PI) * peakHeight;
        return (baseY + arcY, false);
    }

    /// <summary>True while retail <c>#29 Tracker</c> dungeon footprint tracking is toggled ON (<c>Flag[2035] != 0</c>).</summary>
    public bool IsTrackerActive => RetailTrackerActiveFlag < _values.Length && _values[RetailTrackerActiveFlag] != 0;

    /// <summary>
    /// Returns whether retail <c>#29 Tracker</c> can be toggled in <paramref name="stageModule"/>
    /// (<c>SCUS_972.03 0x0018CAC0</c> &amp; <c>0x0025E9A0..0x0025E9DC</c>): rejects Filgaia Overworld (<c>0</c>),
    /// Towns (<c>1..13</c>), Millennium Puzzles (<c>51</c>, <c>d39.bin</c>), and The Abyss (<c>52</c>, <c>d40.bin</c>);
    /// allows standard dungeons (<c>14..50</c>, <c>53+</c>).
    /// </summary>
    public static bool CanUseTrackerInStage(int stageModule) =>
        stageModule > 0 && stageModule is not (>= 1 and <= 13) && stageModule != 51 && stageModule != 52;

    /// <summary>
    /// Toggles retail <c>#29 Tracker</c> (<c>Flag[2035]</c>) in <paramref name="stageModule"/> matching
    /// <c>SCUS_972.03 0x002254E0..0x00225534</c> &amp; <c>0x0025E9A0..0x0025E9DC</c>.
    /// </summary>
    public bool TryToggleRetailTracker(int stageModule)
    {
        if (!HasTracker) return false;
        if (!CanUseTrackerInStage(stageModule))
        {
            // SCUS_972.03 0x002252A8 & 0x002254E8..0x00225530: non-Overworld disallowed stages (Towns 1..13, d39 51, d40 52) write V[125]=29 and dispatch Common Event 2030.
            if (stageModule != 0)
            {
                if (Wild3EventVm.TriggerToolRegister < ScriptRegisters.Count)
                    ScriptRegisters[Wild3EventVm.TriggerToolRegister] = Wild3ItemIds.Tracker;
                TriggerRetailCommonEvent(2030, MapSlice);
            }
            return false;
        }
        if (RetailTrackerActiveFlag < _values.Length)
            _values[RetailTrackerActiveFlag] = _values[RetailTrackerActiveFlag] != 0 ? 0 : 1;
        return true;
    }

    /// <summary>
    /// Classifies a dungeon door actor's <c>#29 Tracker</c> marker icon (<c>SCUS_972.03 0x001C6E80..0x001C6F54</c>):
    /// returns <see cref="Wild3TrackerDoorMarker.Hidden"/> when <c>Flag[2035]</c> is off, the stage disallows Tracker
    /// (<see cref="CanUseTrackerInStage"/>), or the door's prerequisite flag (<c>+0x10 / ChestPayload</c> != -1) is unset;
    /// otherwise returns <see cref="Wild3TrackerDoorMarker.Backtrack"/> (<c>10</c>) if <c>Flag0 == previousRoomFlag</c>,
    /// <see cref="Wild3TrackerDoorMarker.Visited"/> (<c>9</c>) if <c>Flag[Flag0] != 0</c>, or
    /// <see cref="Wild3TrackerDoorMarker.Unvisited"/> (<c>8</c>).
    /// </summary>
    public Wild3TrackerDoorMarker ClassifyRetailTrackerDoor(Wild3StageActorDef doorDef, int stageModule, int previousRoomFlag = -1)
    {
        if (!IsTrackerActive || !CanUseTrackerInStage(stageModule))
            return Wild3TrackerDoorMarker.Hidden;
        if (doorDef.ChestPayload != -1 && !ReadFlagSafe(doorDef.ChestPayload))
            return Wild3TrackerDoorMarker.Hidden;
        if (doorDef.Flag0 >= 0 && doorDef.Flag0 == previousRoomFlag)
            return Wild3TrackerDoorMarker.Backtrack;
        return ReadFlagSafe(doorDef.Flag0) ? Wild3TrackerDoorMarker.Visited : Wild3TrackerDoorMarker.Unvisited;
    }

    /// <summary>Retail Field Projectile / Boomerang lock-on minimum XZ range (<c>SCUS_972.03 0x001D9010</c>, <c>0x42480000 = 50.0f</c>).</summary>
    public const float RetailProjectileLockOnMinRangePs2 = 50f;

    /// <summary>Retail Field Projectile / Boomerang lock-on maximum range &amp; |dy| ceiling (<c>SCUS_972.03 0x001D8FD8</c>, <c>0x440C0000 = 560.0f</c>).</summary>
    public const float RetailProjectileLockOnMaxRangePs2 = 560f;

    /// <summary>
    /// Selects and sorts active field projectile / Boomerang lock-on targets (<c>SCUS_972.03 0x001D8F00..0x001D9190</c>):
    /// requires active actor, <c>Flags &amp; 0x2000 != 0</c>, skips one-shot targets (<c>Flags &amp; 0x10 != 0</c>) whose
    /// <c>Flag1</c> is already set, requires <c>|dy| &lt;= 560.0f</c> and XZ distance in <c>[50.0f, 560.0f]</c>, and returns
    /// matching <see cref="Wild3StageActorDef.ActorId"/>s ordered nearest-first by 3D Euclidean distance.
    /// </summary>
    public IReadOnlyList<int> ResolveRetailProjectileLockOnTargets(
        float playerX,
        float playerY,
        float playerZ,
        IEnumerable<(Wild3StageActorDef Def, float X, float Y, float Z, bool Active)> actors)
    {
        float minSq = RetailProjectileLockOnMinRangePs2 * RetailProjectileLockOnMinRangePs2;
        float maxSq = RetailProjectileLockOnMaxRangePs2 * RetailProjectileLockOnMaxRangePs2;
        var hits = new List<(int ActorId, float Dist3DSq)>();
        foreach ((Wild3StageActorDef def, float ax, float ay, float az, bool active) in actors)
        {
            if (!active || (def.Flags & 0x2000) == 0) continue;
            if ((def.Flags & 0x0010) != 0 && ReadFlagSafe(def.Flag1)) continue;
            float dy = ay - playerY;
            if (MathF.Abs(dy) > RetailProjectileLockOnMaxRangePs2) continue;
            float dx = ax - playerX;
            float dz = az - playerZ;
            float xzSq = dx * dx + dz * dz;
            if (xzSq < minSq || xzSq > maxSq) continue;
            hits.Add((def.ActorId, xzSq + dy * dy));
        }
        hits.Sort((a, b) => a.Dist3DSq.CompareTo(b.Dist3DSq));
        var result = new int[hits.Count];
        for (int i = 0; i < hits.Count; i++) result[i] = hits[i].ActorId;
        return result;
    }

    /// <summary>
    /// Evaluates retail Overworld first-ride vehicle tutorial triggers (<c>SCUS_972.03 0x0013A9B8..0x0013A9E0</c> for Horse,
    /// <c>0x0013A234..0x0013A258</c> for Sandcraft): sets <c>Flag[1992]</c>/<c>Flag[1993]</c> once and returns Global Event
    /// <c>1989</c>/<c>1990</c>, or <c>-1</c> if already seen or not applicable.
    /// </summary>
    public int TryTriggerFirstRideTutorialEvent(Wild3Transport transport)
    {
        if (transport == Wild3Transport.Horse)
        {
            if (FirstHorseRideFlag >= _values.Length || _values[FirstHorseRideFlag] != 0) return -1;
            _values[FirstHorseRideFlag] = 1;
            return FirstHorseRideEventId;
        }
        if (transport == Wild3Transport.Sandcraft)
        {
            if (FirstSandcraftRideFlag >= _values.Length || _values[FirstSandcraftRideFlag] != 0) return -1;
            _values[FirstSandcraftRideFlag] = 1;
            return FirstSandcraftRideEventId;
        }
        return -1;
    }

    /// <summary>
    /// Consumes 1 retail <c>#32 Call Whistle</c> (<c>SCUS_972.03 0x00225538..0x00225594</c>: "Call a horse from anywhere with this whistle. Consumable.")
    /// when on Foot (<c>0x00225550..0x0022556C</c> rejects Horse, Sandcraft, and Lombardia) and Horse transport is unlocked,
    /// immediately mounting <see cref="Wild3Transport.Horse"/>.
    /// </summary>
    public bool UseCallWhistle()
    {
        if (!IsTransportUnlocked(Wild3Transport.Horse) || ActiveTransport != Wild3Transport.Foot) return false;
        if (!TryConsumeItem(Wild3ItemIds.CallWhistle)) return false;
        ActiveTransport = Wild3Transport.Horse;
        return true;
    }

    /// <summary>
    /// Consumes 1 retail <c>#106 Warp Star</c> (<c>SCUS_972.03 0x00224E1C..0x00224EA8</c>, <c>0x002EF720</c>,
    /// <c>0x002E7A89[106] = 0x81</c> consumable) to fast-travel to any unlocked Filgaia Train Station
    /// <paramref name="stationIndex"/> (<c>0..5</c>, including Station 5 Sunset Peak).
    /// </summary>
    public bool UseWarpStar(Wild3Executable executable, int stationIndex, out Wild3TrainStationRecord destination)
    {
        destination = default;
        if (executable is null || stationIndex < 0 || stationIndex >= executable.TrainStations.Count)
            return false;
        bool unlocked = IsTrainStationUnlocked(executable, stationIndex);
        if (!unlocked && stationIndex < executable.WarpStarDestinations.Count)
        {
            short discFlag = executable.WarpStarDestinations[stationIndex].DiscoveredFlag;
            unlocked = discFlag > 0 && discFlag < _values.Length && _values[discFlag] != 0;
        }
        if (!unlocked || !TryConsumeItem(Wild3ItemIds.WarpStar))
            return false;
        destination = executable.TrainStations[stationIndex];
        StageModule = 0;
        MapSlice = 0;
        LastWarpStarStationId = stationIndex;
        LastWarpStarWorldCoords = (destination.WorldX, destination.WorldZ);
        return true;
    }

    /// <summary>
    /// Uses a retail Growth Egg (item 34, <c>SCUS_972.03 0x00226440..0x002264D0</c>: <c>"Raises MTC by one. Consumable."</c>)
    /// on a living Drifter below <see cref="Wild3PartyMember.MaxMtcCap"/> (100), raising both <see cref="Wild3PartyMember.MaxMtc"/>
    /// and <see cref="Wild3PartyMember.Mtc"/> by +1.
    /// </summary>
    public bool UseGrowthEgg(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m) || m.Hp <= 0
            || m.MaxMtc >= Wild3PartyMember.MaxMtcCap || !TryConsumeItem(Wild3ItemIds.GrowthEgg))
            return false;
        m.MaxMtc++;
        m.Mtc = Math.Min(Wild3PartyMember.MaxMtcCap, m.Mtc + 1);
        return true;
    }

    /// <summary>
    /// Validates/consumes a field save coin (<c>SCUS_972.03 0x002DFB88[24..25]</c>):
    /// <see cref="Wild3ItemIds.RelicCoin"/> allows infinite saves anywhere without consumption;
    /// <see cref="Wild3ItemIds.GimelCoin"/> consumes 1 coin to save anywhere.
    /// </summary>
    /// <summary>
    /// True when field save coins (<c>#24 Gimel Coin</c> / <c>#25 Relic Coin</c>) are blocked in Camp
    /// (<c>SCUS_972.03 0x0018C994..0x0018CA08</c>): Flag <c>2022</c>, holding <c>#146 Corpse Ring</c>,
    /// Flag <c>1962</c>, or mounted on Horse/Sandcraft/Lombardia.
    /// </summary>
    public bool IsFieldSaveCoinBlocked =>
        (NoSaveEventFlag < _values.Length && _values[NoSaveEventFlag] != 0)
        || GetItemCount(Wild3ItemIds.CorpseRing) > 0
        || (NoSaveZoneFlag < _values.Length && _values[NoSaveZoneFlag] != 0)
        || ActiveTransport != Wild3Transport.Foot;

    /// <summary>
    /// Retail <c>SCUS_972.03 0x002E7A88</c> <c>Flags1 &amp; 0x01</c> Camp-usable item bitset checked at <c>0x0018C960..0x0018C984</c>:
    /// excludes battle-only items (<c>#3 Revive Fruit</c>, <c>#6/#7/#10/#11/#12</c> battle remedies, <c>#17..#20</c>, <c>#98..#105</c>)
    /// and passive items (<c>#30/#31/#33/#36/#95/#96/#97</c>).
    /// </summary>
    public static bool IsRetailCampUsableItem(int itemId) =>
        itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry
            or Wild3ItemIds.Antidote or Wild3ItemIds.Medicine or Wild3ItemIds.ToyHammer or Wild3ItemIds.PeppyAcorn
            or Wild3ItemIds.Nectar or Wild3ItemIds.HolyRoot or Wild3ItemIds.Ambrosia or Wild3ItemIds.TinyFlower
            or Wild3ItemIds.GrabBag or Wild3ItemIds.BigGrabBag or Wild3ItemIds.LvlApple
            or Wild3ItemIds.GimelCoin or Wild3ItemIds.RelicCoin or Wild3ItemIds.Duplicator
            or Wild3ItemIds.ExodusOrb or Wild3ItemIds.TeleportOrb or Wild3ItemIds.Tracker
            or Wild3ItemIds.CallWhistle or Wild3ItemIds.GrowthEgg or Wild3ItemIds.NameTag
            or Wild3ItemIds.WarpStar
            or Wild3ItemIds.ArkScepter or Wild3ItemIds.BlackPass
            or (>= Wild3ItemIds.RightHalf and <= Wild3ItemIds.Paperback)
            or Wild3ItemIds.CorpseRing or Wild3ItemIds.MapShred or Wild3ItemIds.CardKey
            or Wild3ItemIds.LastLetter or Wild3ItemIds.DreamKey
            or (>= Wild3ItemIds.Adventure1 and <= Wild3ItemIds.LeftHalf)
            or Wild3ItemIds.IdCard or Wild3ItemIds.WhateleyKey;

    /// <summary>
    /// Retail Camp item context-usability gate (<c>SCUS_972.03 0x0018C960..0x0018CB00</c>):
    /// enforces <c>0x002E7A88 Flags1 &amp; 0x01</c> (<see cref="IsRetailCampUsableItem"/>),
    /// <c>#24/#25</c> save-coin lockouts (Flag <c>2022</c>, <c>#146 Corpse Ring</c>, Flag <c>1962</c>, mounted),
    /// <c>#146 Corpse Ring</c> heal lockout (<c>#0/#1/#2/#13/#15</c>), mounted transport lockout (<c>#28/#106</c>),
    /// Overworld lockout (<c>#27/#29</c>), and Dungeon/Town lockout (<c>#28/#32/#106</c>).
    /// </summary>
    public bool IsCampItemUsable(int itemId, bool inOverworld)
    {
        if (!IsRetailCampUsableItem(itemId))
            return false;
        if (IsFieldSaveCoinBlocked && itemId is Wild3ItemIds.GimelCoin or Wild3ItemIds.RelicCoin)
            return false;
        if (GetItemCount(Wild3ItemIds.CorpseRing) > 0
            && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry or Wild3ItemIds.Nectar or Wild3ItemIds.Ambrosia)
            return false;
        bool mounted = ActiveTransport != Wild3Transport.Foot;
        if (inOverworld)
        {
            if (mounted && itemId is Wild3ItemIds.TeleportOrb or Wild3ItemIds.WarpStar)
                return false;
            if (itemId is Wild3ItemIds.ExodusOrb or Wild3ItemIds.Tracker)
                return false;
        }
        else
        {
            if (itemId is Wild3ItemIds.TeleportOrb or Wild3ItemIds.CallWhistle or Wild3ItemIds.WarpStar)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Retail Camp/Field special item common-event dispatch (<c>SCUS_972.03 0x00225488..0x002254C0</c>, <c>0x002255A8..0x00225678</c>):
    /// <c>#132 Right Half</c>, <c>#133 Taped Photo</c>, <c>#147 Map Shred</c>, <c>#150 Last Letter</c>, and <c>#175 Left Half</c>
    /// trigger Common Event <c>2002</c>; <c>#138 Paperback</c> triggers Common Event <c>2030</c>; returns <c>-1</c> otherwise.
    /// </summary>
    /// <summary>
    /// True when <paramref name="stageSlice"/> is one of the 20 retail Millennium Puzzle chamber slices
    /// (<c>439, 441, ..., 477</c>) where all Drifter Field Tools are locked out (<c>SCUS_972.03 0x00138330..0x001383E8</c>).
    /// </summary>
    public static bool IsFieldToolBlockedInSlice(int stageSlice) =>
        stageSlice >= 439 && stageSlice <= 477 && (stageSlice & 1) == 1;

    public static int ResolveRetailFieldItemCommonEvent(int itemId) => itemId switch
    {
        Wild3ItemIds.RightHalf or Wild3ItemIds.TapedPhoto or Wild3ItemIds.MapShred
            or Wild3ItemIds.LastLetter or Wild3ItemIds.LeftHalf => 2002,
        Wild3ItemIds.Paperback => 2030,
        _ => -1,
    };

    /// <summary>
    /// Retail Battle Item Menu usability gate (<c>SCUS_972.03 0x0018CB00..0x0018CB50</c>, mode <c>s4 == 2</c>):
    /// holding <c>#146 Corpse Ring</c> disables <c>#0 Heal Berry</c>, <c>#1 Potion Berry</c>, <c>#2 Mega Berry</c>,
    /// <c>#13 Nectar</c>, and <c>#15 Ambrosia</c> in the Battle Item Menu.
    /// </summary>
    public bool IsBattleItemUsable(int itemId) =>
        !(GetItemCount(Wild3ItemIds.CorpseRing) > 0
          && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry or Wild3ItemIds.Nectar or Wild3ItemIds.Ambrosia);

    /// <summary>
    /// Retail actor-aware Battle/Mystic item usability gate (<c>SCUS_972.03 0x0018CB04..0x0018CCD8</c>, <c>0x0018D200</c>):
    /// enforces both the <c>#146 Corpse Ring</c> heal block (<c>#0/#1/#2/#13/#15</c>) and the <c>#128 Ark Scepter</c>
    /// equipped-Medium requirement for <paramref name="memberIndex"/>.
    /// </summary>
    public bool IsBattleItemUsable(int itemId, int memberIndex) =>
        IsBattleItemUsable(itemId) && IsMysticItemUsable(itemId, memberIndex);

    /// <summary>
    /// Retail Virginia Mystic Item Menu usability gate (<c>SCUS_972.03 0x0018CB90..0x0018CD0C</c>, <c>0x0018D200</c>, <c>0x00221200</c>):
    /// holding <c>#146 Corpse Ring</c> disables <c>#0/#1/#2/#13/#15</c> in Mystic as well as normal Battle Items (<c>0x0018CC7C</c>),
    /// and <c>#128 Ark Scepter</c> requires the caster (<paramref name="memberIndex"/>) to have at least 1 Medium equipped (<c>0x0018CC3C</c>).
    /// </summary>
    public bool IsMysticItemUsable(int itemId, int memberIndex)
    {
        if (GetItemCount(Wild3ItemIds.CorpseRing) > 0
            && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry or Wild3ItemIds.Nectar or Wild3ItemIds.Ambrosia)
            return false;
        if (itemId == Wild3ItemIds.ArkScepter)
        {
            if (!TryGetPartyMember(memberIndex, out Wild3PartyMember caster)) return false;
            return caster.EquippedMediumId >= 0 || caster.MediumSlot1 >= 0 || caster.MediumSlot2 >= 0;
        }
        return true;
    }

    public bool UseFieldSaveCoin(bool relicCoin)
    {
        // SCUS_972.03 0x0018C994..0x0018CA08: Gimel Coin (#24) and Relic Coin (#25) are disabled by Flag 2022, #146 Corpse Ring, Flag 1962, or mounting.
        if (IsFieldSaveCoinBlocked) return false;
        if (relicCoin) return GetItemCount(Wild3ItemIds.RelicCoin) > 0;
        return TryConsumeItem(Wild3ItemIds.GimelCoin);
    }

    /// <summary>
    /// Formats the retail <see cref="Wild3ItemIds.Tracker"/> (<c>Item #29</c>, <c>0x002DFB88[29]</c>:
    /// <c>"Checks previously travelled routes."</c>) route and exploration readout.
    /// </summary>
    public string FormatTrackerRouteSummary()
    {
        TimeSpan t = TimeSpan.FromSeconds(PlayTimeSeconds);
        return $"Tracker: Filgaia {WorldMapExplorationPercent}% ({ExploredWorldMapCellCount}/4096 cells) · {DiscoveredLandmarkCount}/8 landmarks · {OpenedChestCount}/318 chests · {t.ToString(@"hh\:mm\:ss")}";
    }

    /// <summary>Exchanges 1 retail Relic Coin (item 25) at the Black Box for 1,000 Gella.</summary>
    public bool ExchangeRelicCoin()
    {
        if (Gella >= Wild3EventVm.MaxGella || !TryConsumeItem(Wild3ItemIds.RelicCoin)) return false;
        AddGella(1000);
        return true;
    }

    /// <summary>
    /// Resets a single learned Personal Skill on <paramref name="memberIndex"/> (<c>SCUS_972.03 0x0022BD90..0x0022BE38</c>),
    /// refunding <c>learnedRank * psCost</c> (<c>0x004DDBF0</c>, fallback <c>1</c>) to <c>PsPoints</c> and clearing the learned rank.
    /// </summary>
    public int ResetPersonalSkill(int memberIndex, Wild3PersonalSkill skill, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return 0;
        int rank = GetLearnedPersonalSkillRank(m, skill);
        if (rank <= 0) return 0;
        IReadOnlyList<Wild3PersonalSkillRecord>? records = personalSkills ?? (PersonalSkillRecords.Count > 0 ? PersonalSkillRecords : null);
        int psIdx = PersonalSkillRecordIndex(skill);
        int cost = records is not null && psIdx >= 0 && psIdx < records.Count ? Math.Max(1, (int)records[psIdx].PsCost) : 1;
        int refunded = rank * cost;
        ClearLearnedPersonalSkillRank(m, skill);
        m.PsPoints += refunded;
        return refunded;
    }

    /// <summary>
    /// Resets all learned Personal Skill ranks on <paramref name="memberIndex"/>, refunding <c>learnedRank * psCost</c>
    /// (<c>SCUS_972.03 0x0022BD90..0x0022BE38</c>, <c>0x004DDBF0</c>) for every learned skill.
    /// </summary>
    public int RespecPersonalSkills(int memberIndex, IReadOnlyList<Wild3PersonalSkillRecord>? personalSkills = null)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return 0;
        IReadOnlyList<Wild3PersonalSkillRecord>? records = personalSkills ?? (PersonalSkillRecords.Count > 0 ? PersonalSkillRecords : null);
        int refunded = 0;
        foreach (Wild3PersonalSkill skill in Enum.GetValues<Wild3PersonalSkill>())
            refunded += ResetPersonalSkill(memberIndex, skill, records);
        if (refunded > 0) m.MtcStepAccumulator = 0;
        return refunded;
    }

    /// <summary>Overall Filgaia campaign completion percentage (0..100%) across Bestiary, Chests, Telepath Towers, Abyss, and Puzzles.</summary>
    public float CompletionPercent
    {
        get
        {
            float bestiary = Math.Min(1f, DefeatedMonsterCount / 440f);
            float chests = Math.Min(1f, OpenedChestCount / 318f);
            float towers = ClearedTelepathTowerCount / 10f;
            float abyss = Math.Min(1f, AbyssFloorsCleared / 100f);
            float puzzles = SolvedPuzzleCount / 20f;
            return (bestiary + chests + towers + abyss + puzzles) * 20f;
        }
    }

    /// <summary>Revives a KO'd party member (<c>Hp == 0</c>) to retail 25% EffectiveMaxHp (<c>SCUS_972.03</c> <c>0x210F78</c>) using a Revive Fruit (item 3).</summary>
    public bool ReviveMember(int memberIndex, int itemId = Wild3ItemIds.ReviveFruit)
    {
        if (itemId != Wild3ItemIds.ReviveFruit || !TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        if (m.Hp > 0 || !TryConsumeItem(itemId)) return false;
        m.Hp = Wild3Battle.RetailReviveFruitHp(EffectiveMaxHp(m));
        m.Status = Wild3Status.None;
        return true;
    }

    /// <summary>Cures matching status ailments on living <paramref name="memberIndex"/> using <see cref="ResolveStatusCureMask"/>.</summary>
    public bool CureMemberStatus(int memberIndex, int itemId = Wild3ItemIds.Antidote)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        Wild3Status cured = ResolveStatusCureMask(itemId);
        if (cured == Wild3Status.None || m.Hp <= 0 || (m.Status & cured) == Wild3Status.None || !TryConsumeItem(itemId)) return false;
        m.Status &= ~cured;
        return true;
    }

    private readonly int[] _activeToolSlots = new int[4];

    /// <summary>Returns the 3 retail Wild Arms 3 field Tools carried by Drifter <paramref name="memberIndex"/> (0..3).</summary>
    public static IReadOnlyList<Wild3Tool> ResolveMemberTools(int memberIndex) => Math.Clamp(memberIndex, 0, 3) switch
    {
        0 => [Wild3Tool.Tindercrest, Wild3Tool.GaleCrest, Wild3Tool.ChangeCrest],
        1 => [Wild3Tool.Boomerang, Wild3Tool.Accelerator, Wild3Tool.Detector],
        2 => [Wild3Tool.Bombs, Wild3Tool.MightyGloves, Wild3Tool.Lighter],
        _ => [Wild3Tool.Freezer, Wild3Tool.SteadyDoll, Wild3Tool.KramerDolls],
    };

    /// <summary>Returns the currently selected tool slot (0..2) for Drifter <paramref name="memberIndex"/>.</summary>
    public int GetActiveToolSlot(int memberIndex) => _activeToolSlots[Math.Clamp(memberIndex, 0, 3)];

    /// <summary>Equips tool slot <paramref name="toolSlot"/> (<c>0..2</c>) for Drifter <paramref name="drifterIndex"/> (<c>0..3</c>).</summary>
    public Wild3Tool SetActiveToolSlot(int drifterIndex, int toolSlot)
    {
        int idx = Math.Clamp(drifterIndex, 0, 3);
        int slot = ((toolSlot % 3) + 3) % 3;
        _activeToolSlots[idx] = slot;
        return ResolveMemberTools(idx)[slot];
    }

    /// <summary>
    /// Cycles the active lead Drifter's equipped field Tool across their 3 retail slots.
    /// When <paramref name="ownedOnly"/> is true (<c>SCUS_972.03 0x0018E9DC..0x0018EA68</c>), skips unobtained (<c>-1</c>) tool slots.
    /// </summary>
    public Wild3Tool CycleActiveTool(int delta = 1, bool ownedOnly = false)
    {
        int drifter = ActiveLeaderDrifterId;
        int idx = drifter is >= 0 and < 4 ? drifter : Math.Clamp(ActiveLeaderIndex, 0, 3);
        int step = delta >= 0 ? 1 : -1;
        if (!ownedOnly)
        {
            _activeToolSlots[idx] = ((_activeToolSlots[idx] + delta) % 3 + 3) % 3;
            return ActiveTool;
        }
        int start = _activeToolSlots[idx];
        for (int tries = 0; tries < 3; tries++)
        {
            int cand = ((start + step * (tries + 1)) % 3 + 3) % 3;
            if (ToolInSlot(idx, cand) >= 0)
            {
                _activeToolSlots[idx] = cand;
                return ActiveTool;
            }
        }
        return ActiveTool;
    }

    /// <summary>Returns the currently equipped field Tool for <see cref="ActiveLeaderIndex"/>.</summary>
    public Wild3Tool ActiveTool
    {
        get
        {
            int drifter = ActiveLeaderDrifterId;
            int slot = drifter >= 0 && drifter < 4 ? drifter : Math.Clamp(ActiveLeaderIndex, 0, 3);
            return ResolveMemberTools(slot)[GetActiveToolSlot(slot)];
        }
    }

    /// <summary>
    /// Converts <paramref name="tool"/> to its exact <c>SCUS_972.03 0x002D6478</c> retail tool index (<c>0..11</c>):
    /// Virginia 0=Tindercrest, 1=Galecrest, 2=Changecrest; Jet 3=Boomerang, 4=Radar, 5=Radical Sneakers;
    /// Clive 6=Bomb, 7=Mighty Gloves, 8=Grappling Hook; Gallows 9=Freezer Doll, 10=Steady Doll, 11=Kramer Dolls.
    /// </summary>
    public static int ToRetailToolId(Wild3Tool tool) => tool switch
    {
        Wild3Tool.Tindercrest => 0,
        Wild3Tool.GaleCrest => 1,
        Wild3Tool.ChangeCrest => 2,
        Wild3Tool.Boomerang => 3,
        Wild3Tool.Radar or Wild3Tool.Detector => 4,
        Wild3Tool.Accelerator => 5,
        Wild3Tool.Bombs => 6,
        Wild3Tool.MightyGloves => 7,
        Wild3Tool.Lighter => 8,
        Wild3Tool.Freezer => 9,
        Wild3Tool.SteadyDoll => 10,
        Wild3Tool.KramerDolls => 11,
        _ => 0,
    };

    /// <summary>Retail <c>SCUS_972.03 0x002D6478</c> tool index (<c>0..11</c>) of the active leader's equipped tool (queried by Hook 2081).</summary>
    public int ActiveDrifterRetailToolId => ToRetailToolId(ActiveTool);

    /// <summary>Resolves the retail display name for <paramref name="tool"/> from <c>SCUS_972.03 0x002D6478</c>.</summary>
    public static string ResolveRetailToolName(Wild3Tool tool, Wild3Executable? executable = null)
    {
        int id = ToRetailToolId(tool);
        if (executable is not null && id >= 0 && id < executable.FieldToolNames.Count && executable.FieldToolNames[id].Length > 0)
            return executable.FieldToolNames[id];
        return id switch
        {
            0 => "Tindercrest", 1 => "Galecrest", 2 => "Changecrest",
            3 => "Boomerang", 4 => "Radar", 5 => "Radical Sneakers",
            6 => "Bomb", 7 => "Mighty Gloves", 8 => "Grappling Hook",
            9 => "Freezer Doll", 10 => "Steady Doll", 11 => "Kramer Dolls",
            _ => tool.ToString(),
        };
    }

    /// <summary>True when retail World Map entry <paramref name="entry"/> (<c>0x002F0860</c>) has its discovery flag set.</summary>
    public bool IsWorldMapEntryDiscovered(Wild3WorldMapEntry entry) =>
        entry.DiscoveryFlag >= 0 && entry.DiscoveryFlag < _values.Length && _values[entry.DiscoveryFlag] != 0;

    /// <summary>True when retail World Map entry <paramref name="entry"/> (<c>0x002F0860</c>) has its cleared/visited flag set.</summary>
    public bool IsWorldMapEntryCleared(Wild3WorldMapEntry entry) =>
        entry.ClearedFlag >= 0 && entry.ClearedFlag < _values.Length && _values[entry.ClearedFlag] != 0;

    /// <summary>Marks retail World Map entry <paramref name="entry"/> (<c>0x002F0860</c>) discovered by setting its retail discovery flag.</summary>
    public void DiscoverWorldMapEntry(Wild3WorldMapEntry entry)
    {
        if (entry.DiscoveryFlag >= 0 && entry.DiscoveryFlag < _values.Length)
            _values[entry.DiscoveryFlag] = 1;
    }

    /// <summary>True when EX File alternate Drifter outfits are enabled (requires <see cref="Wild3ExUnlock.Costumes"/>).</summary>
    public bool AlternateCostumesActive { get; private set; }

    /// <summary>Toggles EX File alternate Drifter outfits; returns false if <see cref="Wild3ExUnlock.Costumes"/> is not unlocked.</summary>
    public bool ToggleAlternateCostumes()
    {
        if (!UnlockedExExtras.HasFlag(Wild3ExUnlock.Costumes)) return false;
        AlternateCostumesActive = !AlternateCostumesActive;
        return true;
    }

    /// <summary>Toggles <paramref name="memberIndex"/> between Front Row and Back Row (25% physical damage reduction), returning the new <c>BackRow</c> state.</summary>
    public bool ToggleBackRow(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return false;
        m.BackRow = !m.BackRow;
        return m.BackRow;
    }

    /// <summary>
    /// Cycles <see cref="ActiveLeaderIndex"/> across active party roster slots (<c>0x6648A0[0..3]</c>), matching
    /// <c>SCUS_972.03 0x0018EA70..0x0018EC20</c>: returns immediately when <see cref="ActivePartySlotCount"/> &lt;= 1
    /// and skips inactive Drifters.
    /// </summary>
    public int CycleLeader(int delta)
    {
        int count = _party.Count;
        if (count <= 1 || ActivePartySlotCount <= 1 || delta == 0)
            return ActiveLeaderIndex;
        int step = delta > 0 ? 1 : -1;
        int steps = Math.Abs(delta);
        int cur = Math.Clamp(ActiveLeaderIndex, 0, count - 1);
        for (int s = 0; s < steps; s++)
        {
            for (int tries = 0; tries < count; tries++)
            {
                cur = ((cur + step) % count + count) % count;
                if (IsPartyMemberInActiveSlots(cur)) break;
            }
        }
        ActiveLeaderIndex = cur;
        return ActiveLeaderIndex;
    }

    /// <summary>Returns the Gella cost of the next ARM upgrade for <paramref name="member"/>, or 0 if already at the retail Lv15 cap.</summary>
    public static int NextArmUpgradeCost(Wild3PartyMember member) => member.ArmUpgradeLevel >= 15 ? 0 : 100 * (member.ArmUpgradeLevel + 1);

    /// <summary>Upgrades <paramref name="memberIndex"/>'s ARM using Gella (cost = 100 * (ArmUpgradeLevel + 1), max Lv15): +6 ATP, +1 MaxBullets.</summary>
    public int UpgradeArm(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return 0;
        if (m.ArmUpgradeLevel >= 15) return 0;
        int cost = 100 * (m.ArmUpgradeLevel + 1);
        if (Gella < cost) return 0;
        Gella -= cost;
        m.ArmUpgradeLevel++;
        m.Attack += 6;
        m.MaxBullets++;
        m.Bullets = m.MaxBullets;
        return cost;
    }

    /// <summary>Uses a healing berry item out of battle (camp menu) on <paramref name="memberIndex"/>.</summary>
    public int HealMemberWithItem(int itemId, int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out _)) return 0;
        // SCUS_972.03 0x0018CA0C..0x0018CA50: holding #146 Corpse Ring disables Camp healing berries (items 0, 1, 2).
        if (GetItemCount(Wild3ItemIds.CorpseRing) > 0) return 0;
        int qty = GetItemCount(itemId);
        if (qty <= 0) return 0;
        // SCUS_972.03 0x00225B90..0x00225D64: Camp berries heal flat 300/1000/3000 HP (no #48 Green Thumb in Camp),
        // blocked by Disease (0x168 high nibble) and clamped to EffectiveMaxHp (0x6649F0, honoring Medium HP% & KoCount).
        int heal = Wild3Battle.RetailBerryHeal(itemId, greenThumbRank: 0);
        if (heal <= 0) return 0;
        Wild3PartyMember target = _party[memberIndex];
        int effMax = EffectiveMaxHp(target);
        if (target.Hp <= 0 || target.Hp >= effMax) return 0;
        if (target.Status.HasFlag(Wild3Status.Disease)) return 0;
        SetItemCount(itemId, qty - 1);
        int before = target.Hp;
        target.Hp = Math.Min(effMax, target.Hp + heal);
        return target.Hp - before;
    }

    /// <summary>
    /// Uses or equips a specific held item (<paramref name="itemId"/>) out of battle on <paramref name="memberIndex"/>,
    /// handling berries, remedies, Ambrosia, Revive Fruit, Nectar, stat/growth boosters, field utilities, and Gear (37..91).
    /// </summary>
    public bool UseItemOutOfBattle(int itemId, int memberIndex, out string outcome)
    {
        outcome = "";
        if (GetItemCount(itemId) <= 0) { outcome = "Item not held."; return false; }
        bool hasMember = TryGetPartyMember(memberIndex, out Wild3PartyMember m);
        string who = hasMember ? m.Name : "Party";

        // Gear (37..91): equip directly on target Drifter
        if (itemId is >= Wild3ItemIds.Moonstone and <= Wild3ItemIds.SheriffStar)
        {
            if (!hasMember) { outcome = "No Drifter available."; return false; }
            if (EquipGear(memberIndex, itemId))
            {
                outcome = $"{who} equipped {ResolveGear(itemId).Name}.";
                return true;
            }
            outcome = $"{who} already has that Gear equipped.";
            return false;
        }

        // SCUS_972.03 0x0018CA0C..0x0018CA50: holding #146 Corpse Ring disables Camp healing items 0, 1, 2, 13 (Nectar), and 15 (Ambrosia).
        if (GetItemCount(Wild3ItemIds.CorpseRing) > 0
            && itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry or Wild3ItemIds.Nectar or Wild3ItemIds.Ambrosia)
        {
            outcome = "Corpse Ring blocks healing items in Camp.";
            return false;
        }

        switch (itemId)
        {
            case Wild3ItemIds.HealBerry:
            case Wild3ItemIds.PotionBerry:
            case Wild3ItemIds.MegaBerry:
            {
                if (!hasMember) { outcome = "No Drifter available."; return false; }
                int restored = HealMemberWithItem(itemId, memberIndex);
                if (restored > 0)
                {
                    outcome = $"{who} recovered +{restored} HP ({m.Hp}/{EffectiveMaxHp(m)})!";
                    return true;
                }
                outcome = m.Hp <= 0 ? $"{who} is KO'd (use Revive Fruit or Ambrosia)."
                    : m.Status.HasFlag(Wild3Status.Disease) ? $"{who} is Diseased (cure Disease first)."
                    : $"{who}'s HP is already full.";
                return false;
            }
            case Wild3ItemIds.Nectar:
            {
                // SCUS_972.03 0x00225F20..0x00225F84: Camp Nectar requires HP > 0 (blez $18 at 0x225F28) and exclusively clears KoCount (0x664A3E).
                if (!hasMember) { outcome = "No Drifter available."; return false; }
                if (m.Hp <= 0)
                {
                    outcome = $"{who} is KO'd.";
                    return false;
                }
                if (m.KoCount <= 0)
                {
                    outcome = $"{who}'s Max HP is not reduced.";
                    return false;
                }
                SetItemCount(itemId, GetItemCount(itemId) - 1);
                m.KoCount = 0;
                outcome = $"{who}'s Max HP was restored to {EffectiveMaxHp(m)}!";
                return true;
            }
            case Wild3ItemIds.ReviveFruit:
                // SCUS_972.03 0x0018C960..0x0018C984 & 0x00225CCC -> 0x00225D68: #3 Revive Fruit is battle-only (Flags1 & 0x01 == 0).
                outcome = "Revive Fruit can only be used in battle.";
                return false;
            case Wild3ItemIds.Ambrosia:
            {
                // SCUS_972.03 0x0022605C..0x00226170: Camp Ambrosia requires HP > 0 (blez $18 at 0x226064; cannot revive KO'd Drifters),
                // restores full EffectiveMaxHp, and cures all lingering statuses (does NOT refill VIT, clear KoCount, or heal other allies).
                if (!hasMember) { outcome = "No Drifter available."; return false; }
                if (m.Hp <= 0)
                {
                    outcome = $"{who} is KO'd.";
                    return false;
                }
                int effMax = EffectiveMaxHp(m);
                if (m.Hp >= effMax && m.Status == Wild3Status.None)
                {
                    outcome = $"{who} is already fully restored.";
                    return false;
                }
                SetItemCount(itemId, GetItemCount(itemId) - 1);
                m.Hp = effMax;
                m.Status = Wild3Status.None;
                outcome = $"Ambrosia restored {who}'s full HP and status!";
                return true;
            }
            case Wild3ItemIds.RightHalf:
            case Wild3ItemIds.LeftHalf:
            {
                if (GetItemCount(Wild3ItemIds.RightHalf) > 0 && GetItemCount(Wild3ItemIds.LeftHalf) > 0)
                {
                    SetItemCount(Wild3ItemIds.RightHalf, GetItemCount(Wild3ItemIds.RightHalf) - 1);
                    SetItemCount(Wild3ItemIds.LeftHalf, GetItemCount(Wild3ItemIds.LeftHalf) - 1);
                    SetItemCount(Wild3ItemIds.TapedPhoto, GetItemCount(Wild3ItemIds.TapedPhoto) + 1);
                    outcome = "Taped Right Half and Left Half together into Taped Photo!";
                    return true;
                }
                outcome = "Cannot use this item from Camp right now.";
                return false;
            }
            case Wild3ItemIds.LvlApple:
                if (hasMember && UseLvlApple(memberIndex)) { outcome = $"{who} reached Lv{m.Level}!"; return true; }
                outcome = $"{who} is already at maximum level.";
                return false;
            case Wild3ItemIds.TinyFlower:
                if (hasMember && UseTinyFlower(memberIndex)) { outcome = $"{who}'s Luck rose to {m.Luck}!"; return true; }
                outcome = $"{who}'s Luck is already Best.";
                return false;
            case Wild3ItemIds.CallWhistle:
                if (UseCallWhistle()) { outcome = "Call Whistle sounded! Mounted Horse!"; return true; }
                outcome = ActiveTransport == Wild3Transport.Horse ? "Already riding Horse."
                    : ActiveTransport != Wild3Transport.Foot ? "Dismount before using Call Whistle."
                    : "Horse is not yet unlocked.";
                return false;
            case Wild3ItemIds.GrowthEgg:
                if (hasMember && UseGrowthEgg(memberIndex)) { outcome = $"{who}'s MTC rose to {m.Mtc}/{m.MaxMtc}!"; return true; }
                outcome = hasMember && m.MaxMtc >= Wild3PartyMember.MaxMtcCap
                    ? $"{who}'s MTC is already at maximum (100)."
                    : "Cannot use Growth Egg right now.";
                return false;
            case Wild3ItemIds.MigrantSeal:
                if (UseMigrantSealItem()) { outcome = $"Migrant Level rose to Lv{EffectiveMigrantLevel}!"; return true; }
                outcome = "Migrant Level is already at maximum.";
                return false;
            case Wild3ItemIds.GrabBag:
            case Wild3ItemIds.BigGrabBag:
            {
                bool big = itemId == Wild3ItemIds.BigGrabBag;
                int tgtIdx = hasMember ? memberIndex : ActiveLeaderIndex;
                if (OpenGrabBag(big, tgtIdx))
                {
                    string lvSuffix = LastGrabBagLevelsGained > 0 && TryGetPartyMember(tgtIdx, out Wild3PartyMember lvM)
                        ? $" (Reached Lv{lvM.Level}!)" : "";
                    outcome = $"{who} gained +{LastGrabBagExpGained} EXP{lvSuffix}!";
                    return true;
                }
                outcome = hasMember && m.Level >= Wild3PartyMember.MaxLevel
                    ? $"{who} is already at maximum level."
                    : "Could not open Grab Bag.";
                return false;
            }
            default:
            {
                // SCUS_972.03 0x00225D64..0x00226058 & 0x0018C960: only lingering-status remedies (#4/#5/#8/#9/#14) are Camp-usable.
                if (IsRetailCampUsableItem(itemId) && ResolveStatusCureMask(itemId) != Wild3Status.None)
                {
                    if (hasMember && CureMemberStatus(memberIndex, itemId))
                    {
                        outcome = $"{who}'s status condition was cured!";
                        return true;
                    }
                    outcome = $"{who} has no matching status ailment.";
                    return false;
                }
                outcome = "Cannot use this item from Camp right now.";
                return false;
            }
        }
    }

    /// <summary>Applies the best available out-of-battle recovery item (ReviveFruit for KO, Nectar/Medicine for Disease, or Heal/Potion/Mega Berry/Nectar) to <paramref name="memberIndex"/>.</summary>
    public (int ItemId, int RestoredHp) HealBestOutOfBattle(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return (-1, 0);
        if (m.Hp <= 0)
            return ReviveMember(memberIndex, Wild3ItemIds.ReviveFruit) ? (Wild3ItemIds.ReviveFruit, m.Hp) : (-1, 0);
        if (m.Status.HasFlag(Wild3Status.Disease))
        {
            int curedBy = CureBestStatusOutOfBattle(memberIndex);
            return (curedBy, 0);
        }
        if (m.Hp < EffectiveMaxHp(m))
        {
            ReadOnlySpan<int> healers = [Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.MegaBerry];
            foreach (int id in healers)
            {
                int healed = HealMemberWithItem(id, memberIndex);
                if (healed > 0) return (id, healed);
            }
        }
        if (m.Status != Wild3Status.None)
        {
            int curedBy = CureBestStatusOutOfBattle(memberIndex);
            if (curedBy >= 0) return (curedBy, 0);
        }
        if (m.KoCount > 0 && GetItemCount(Wild3ItemIds.Nectar) > 0 && GetItemCount(Wild3ItemIds.CorpseRing) <= 0)
        {
            SetItemCount(Wild3ItemIds.Nectar, GetItemCount(Wild3ItemIds.Nectar) - 1);
            m.KoCount = 0;
            return (Wild3ItemIds.Nectar, 0);
        }
        return (-1, 0);
    }

    /// <summary>Finds the highest-priority party member needing revive, HP healing, or status cure that current inventory can help, and applies the best item.</summary>
    public (int MemberIndex, int ItemId, int RestoredHp) HealBestPartyMemberOutOfBattle()
    {
        if (GetItemCount(Wild3ItemIds.ReviveFruit) > 0)
        {
            for (int i = 0; i < _party.Count; i++)
                if (_party[i].Hp <= 0)
                {
                    var (used, healed) = HealBestOutOfBattle(i);
                    if (used >= 0) return (i, used, healed);
                }
        }
        Span<int> tried = stackalloc int[Math.Min(_party.Count, 16)];
        int triedCount = 0;
        while (triedCount < tried.Length)
        {
            int best = -1, mostMissing = 0;
            for (int i = 0; i < _party.Count; i++)
            {
                bool skip = false;
                for (int t = 0; t < triedCount; t++) if (tried[t] == i) { skip = true; break; }
                if (skip) continue;
                Wild3PartyMember m = _party[i];
                if (m.Hp <= 0) continue;
                int missing = EffectiveMaxHp(m) - m.Hp;
                if (missing > mostMissing) { mostMissing = missing; best = i; }
            }
            if (best < 0) break;
            tried[triedCount++] = best;
            var (used, healed) = HealBestOutOfBattle(best);
            if (used >= 0) return (best, used, healed);
        }
        for (int i = 0; i < _party.Count; i++)
            if (_party[i].Hp > 0 && _party[i].Status != Wild3Status.None)
            {
                var (used, healed) = HealBestOutOfBattle(i);
                if (used >= 0) return (i, used, healed);
            }
        return (-1, -1, 0);
    }

    /// <summary>Maps a retail status-cure item ID to the status flags it cures (single authoritative table for field &amp; battle).</summary>
    /// <summary>
    /// Retail status-remedy cure mask (<c>SCUS_972.03 0x1E20E3..0x1E2350</c>, <c>0x00468950 #155..#165</c>):
    /// Antidote=Poison, Medicine=Disease, PixieDust=Paralysis, Pinwheel=Confusion, ToyHammer=Amnesia,
    /// PeppyAcorn=Misery, BreathMint=Sleep, SeedPowder=Glass, Magicleanser=Bronze, HolyRoot=all except Fallen.
    /// </summary>
    public static Wild3Status ResolveStatusCureMask(int itemId) => itemId switch
    {
        Wild3ItemIds.Antidote => Wild3Status.Poison,
        Wild3ItemIds.Medicine => Wild3Status.Disease,
        Wild3ItemIds.PixieDust => Wild3Status.Paralysis,
        Wild3ItemIds.Pinwheel => Wild3Status.Confusion,
        Wild3ItemIds.ToyHammer => Wild3Status.Amnesia,
        Wild3ItemIds.PeppyAcorn => Wild3Status.Misery,
        Wild3ItemIds.BreathMint => Wild3Status.Sleep,
        Wild3ItemIds.SeedPowder => Wild3Status.Glass,
        Wild3ItemIds.Magicleanser => Wild3Status.Bronze,
        Wild3ItemIds.HolyRoot => ~Wild3Status.Fallen,
        Wild3ItemIds.Ambrosia => ~Wild3Status.None,
        _ => Wild3Status.None,
    };

    /// <summary>
    /// Retail reusable Status Ward Gear cure mask (<c>SCUS_972.03 0x002E7A88[37..45]</c>, Actions <c>#182, #184..#191</c>):
    /// used by Virginia's <c>Mystic</c> without consuming the Gear.
    /// </summary>
    public static Wild3Status ResolveMysticWardGearCureMask(int itemId) => itemId switch
    {
        Wild3ItemIds.Moonstone => Wild3Status.Poison,
        Wild3ItemIds.HazelSprig => Wild3Status.Disease,
        Wild3ItemIds.BlueBracer => Wild3Status.Paralysis,
        Wild3ItemIds.ClearChime => Wild3Status.Confusion,
        Wild3ItemIds.MemoPen => Wild3Status.Amnesia,
        Wild3ItemIds.HeartLeaf => Wild3Status.Misery,
        Wild3ItemIds.AlarmClock => Wild3Status.Sleep,
        Wild3ItemIds.SoulFeather => Wild3Status.Glass,
        Wild3ItemIds.HolyAnkh => Wild3Status.Bronze,
        _ => Wild3Status.None,
    };

    /// <summary>
    /// Retail reusable Elemental Ring ARM attachment (<c>SCUS_972.03 0x0020EC34..0x0020EDA8</c>, Actions <c>#192..#199</c>):
    /// used by Virginia's <c>Mystic</c> to attach the element to all allies' ARMs without consuming the Ring.
    /// </summary>
    public static Wild3Element ResolveElementalRingElement(int itemId) => itemId switch
    {
        Wild3ItemIds.EarthRing => Wild3Element.Earth,
        Wild3ItemIds.WaterRing => Wild3Element.Water,
        Wild3ItemIds.IceRing => Wild3Element.Ice,
        Wild3ItemIds.FireRing => Wild3Element.Fire,
        Wild3ItemIds.WindRing => Wild3Element.Wind,
        Wild3ItemIds.ThunderRing => Wild3Element.Thunder,
        Wild3ItemIds.LightRing => Wild3Element.Light,
        Wild3ItemIds.DarkRing => Wild3Element.Dark,
        _ => Wild3Element.None,
    };

    /// <summary>
    /// Returns whether <paramref name="itemId"/> is a retail inspectable/usable Event or Guild Key Item
    /// (<c>SCUS_972.03 0x002E7A88</c> <c>Flags1 &amp; 0x01</c> EventItems, <c>#35 Name Tag</c>, <c>#152 Old Terminal</c>, <c>#154 Gold License</c>).
    /// </summary>
    public static bool IsInspectableFieldKeyItem(int itemId) => itemId is
        Wild3ItemIds.NameTag
        or Wild3ItemIds.ArkScepter or Wild3ItemIds.BlackPass
        or Wild3ItemIds.RightHalf or Wild3ItemIds.TapedPhoto
        or Wild3ItemIds.DragonIdol or Wild3ItemIds.LionIdol or Wild3ItemIds.GoddessIdol or Wild3ItemIds.WolfIdol
        or Wild3ItemIds.Paperback or Wild3ItemIds.CorpseRing
        or Wild3ItemIds.MapShred or Wild3ItemIds.CardKey or Wild3ItemIds.LastLetter or Wild3ItemIds.DreamKey
        or Wild3ItemIds.OldTerminal or Wild3ItemIds.GoldLicense
        or (>= Wild3ItemIds.Adventure1 and <= Wild3ItemIds.Adventure11)
        or Wild3ItemIds.LeftHalf or Wild3ItemIds.IdCard or Wild3ItemIds.WhateleyKey;

    /// <summary>
    /// Returns whether named retail <c>SCUS_972.03 0x002E7A88</c> <c>Flags1 &amp; 0x01</c> field-usable item
    /// <paramref name="itemId"/> is wired across <see cref="UseItemOutOfBattle"/> and Camp field dispatch.
    /// </summary>
    public static bool IsFieldUsableItemSupported(int itemId) =>
        itemId is Wild3ItemIds.HealBerry or Wild3ItemIds.PotionBerry or Wild3ItemIds.MegaBerry
            or Wild3ItemIds.Nectar or Wild3ItemIds.Ambrosia or Wild3ItemIds.TinyFlower
            or Wild3ItemIds.GrabBag or Wild3ItemIds.BigGrabBag or Wild3ItemIds.LvlApple
            or Wild3ItemIds.GimelCoin or Wild3ItemIds.RelicCoin or Wild3ItemIds.Duplicator
            or Wild3ItemIds.ExodusOrb or Wild3ItemIds.TeleportOrb or Wild3ItemIds.Tracker
            or Wild3ItemIds.CallWhistle or Wild3ItemIds.GrowthEgg or Wild3ItemIds.WarpStar
        || ResolveStatusCureMask(itemId) != Wild3Status.None
        || IsInspectableFieldKeyItem(itemId);

    /// <summary>Uses the best matching retail status-cure item out of battle on <paramref name="memberIndex"/>. Returns the consumed item ID, or -1.</summary>
    public int CureBestStatusOutOfBattle(int memberIndex)
    {
        if (!TryGetPartyMember(memberIndex, out Wild3PartyMember m)) return -1;
        if (m.Hp <= 0 || m.Status == Wild3Status.None) return -1;
        ReadOnlySpan<int> remedies = [
            Wild3ItemIds.Medicine, Wild3ItemIds.PixieDust, Wild3ItemIds.Pinwheel, Wild3ItemIds.Antidote,
            Wild3ItemIds.BreathMint, Wild3ItemIds.ToyHammer, Wild3ItemIds.PeppyAcorn,
            Wild3ItemIds.SeedPowder, Wild3ItemIds.Magicleanser, Wild3ItemIds.HolyRoot,
        ];
        foreach (int itemId in remedies)
        {
            int qty = GetItemCount(itemId);
            if (qty <= 0) continue;
            Wild3Status mask = ResolveStatusCureMask(itemId);
            if ((m.Status & mask) == Wild3Status.None) continue;
            SetItemCount(itemId, qty - 1);
            m.Status &= ~mask;
            return itemId;
        }
        return -1;
    }

    /// <summary>The campaign party roster.</summary>
    public IList<Wild3PartyMember> Party => _party;

    /// <summary>Gets the quantity held of retail item <paramref name="itemId"/>.</summary>
    public int GetItemCount(int itemId) => itemId >= 0 && itemId < _items.Length ? _items[itemId] : 0;

    /// <summary>
    /// Captures a copy of all retail item quantities for the pre-battle save snapshot
    /// (<c>SCUS_972.03 0x0016CF90..0x0016CFBC</c>: <c>0x664890 -> 0x66C4B0</c>, includes inventory at <c>0x668326</c>).
    /// </summary>
    public int[] SnapshotItemCounts() => (int[])_items.Clone();

    /// <summary>
    /// Restores retail item quantities from a pre-battle snapshot (<c>SCUS_972.03 0x00232990 / 0x00232E3C</c>:
    /// <c>0x66C4B0 -> 0x664890</c>), refunding items consumed or stolen during a reset/retried battle.
    /// </summary>
    public void RestoreItemCounts(int[] snapshot)
    {
        if (snapshot is null) return;
        int prevMigrant = GetItemCount(Wild3ItemIds.MigrantSeal);
        int len = Math.Min(_items.Length, snapshot.Length);
        for (int i = 0; i < len; i++) _items[i] = Math.Clamp(snapshot[i], 0, 99);
        for (int i = len; i < _items.Length; i++) _items[i] = 0;
        if (GetItemCount(Wild3ItemIds.MigrantSeal) != prevMigrant && (_sandcraftMaxHp > 0 || _lombardiaMaxHp > 0))
            SyncVehicleMaxHp();
    }

    /// <summary>Appraises one retail Dragon Fossil (item 139) for +2500 Gella.</summary>
    public int AppraiseDragonFossil()
    {
        if (Gella >= Wild3EventVm.MaxGella || !TryConsumeItem(Wild3ItemIds.DragonFossil)) return 0;
        AddGella(2500);
        return 2500;
    }

    /// <summary>Trades <paramref name="fossilCost"/> Dragon Fossils (item 139) at the Black Market for 1 <paramref name="rewardItemId"/>.</summary>
    public bool TradeDragonFossilsForItem(int fossilCost, int rewardItemId)
    {
        if (fossilCost <= 0 || rewardItemId < 0 || rewardItemId >= Wild3Catalog.ItemCount) return false;
        int held = GetItemCount(Wild3ItemIds.DragonFossil);
        int curReward = GetItemCount(rewardItemId);
        if (held < fossilCost || curReward >= 99) return false;
        SetItemCount(Wild3ItemIds.DragonFossil, held - fossilCost);
        SetItemCount(rewardItemId, curReward + 1);
        return true;
    }

    /// <summary>Decrements <paramref name="itemId"/> by 1 if at least one is in inventory, returning true on success.</summary>
    public bool TryConsumeItem(int itemId)
    {
        int qty = GetItemCount(itemId);
        if (qty <= 0) return false;
        SetItemCount(itemId, qty - 1);
        return true;
    }

    /// <summary>Sets the quantity held of retail item <paramref name="itemId"/>.</summary>
    public void SetItemCount(int itemId, int count)
    {
        if (itemId < 0 || itemId >= _items.Length) return;
        int next = Math.Clamp(count, 0, 99);
        int prev = _items[itemId];
        _items[itemId] = next;
        // SCUS_972.03 0x001721C4..0x00172218: a newly obtained item goes into the camp item
        // list's first empty slot, so the list is in acquisition order.
        if (prev <= 0 && next > 0 && !_itemAcquisitionOrder.Contains(itemId))
            _itemAcquisitionOrder.Add(itemId);
        else if (next <= 0)
            _itemAcquisitionOrder.Remove(itemId);
        // SCUS_972.03 0x0018D430..0x0018D448: gaining/losing #95 Migrant Seal recomputes Sandcraft & Lombardia Max HP.
        if (itemId == Wild3ItemIds.MigrantSeal && next != prev && (_sandcraftMaxHp > 0 || _lombardiaMaxHp > 0))
            SyncVehicleMaxHp();
    }

    /// <summary>The value of one of the campaign's values.</summary>
    public int this[int id]
    {
        get => _values[id];
        set => _values[id] = value;
    }

    /// <summary>Clears every value and resets campaign state so a new game starts cleanly.</summary>
    public void Clear()
    {
        Array.Clear(_drifterNames);
        Array.Clear(_npcNames);
        Array.Clear(_arcanaNames);
        Array.Clear(_values);
        ScriptRegisters.Clear();
        Array.Clear(_items);
        Array.Clear(_bestiary);
        Array.Fill(_gardenItem, -1);
        Array.Clear(_gardenGrowth);
        ResetRetailGarden();
        Array.Clear(_chests);
        ExFileKeys = 0;
        SandcraftCannonLevel = 0;
        SandcraftHullLevel = 0;
        Array.Clear(_sandcraftOwnedParts);
        _sandcraftOwnedParts[0] = 1;
        _sandcraftOwnedParts[8] = 1;
        _sandcraftOwnedParts[16] = 1;
        _sandcraftOwnedParts[24] = 1;
        EquippedSandcraftCannon = 0;
        EquippedSandcraftHarpoon = 8;
        EquippedSandcraftFrame = 16;
        EquippedSandcraftEngine = 24;
        SelectedSandcraftShellIndex = 0;
        ItemSortPriority = Wild3ItemCategory.Consumables;
        HasRetailSandcraftParts = false;
        SandcraftCannonSht = SandcraftCannonHit = SandcraftHarpoonSht = SandcraftHarpoonHit = SandcraftFrameDef = SandcraftFrameMgr = 0;
        _sandcraftBaseMaxHp = _sandcraftMaxHp = _sandcraftHp = _sandcraftOverweightPenalty = 0;
        _lombardiaMaxHp = _lombardiaHp = 0;
        CurrentTrainStation = -1;
        CurrentChapter = 0;
        CompletedPrologues = 0;
        ClaimedBounties = 0;
        ClearedTelepathTowers = 0;
        AbyssFloorsCleared = 0;
        SolvedPuzzles = 0;
        HorseStaminaLevel = 0;
        LombardiaLevel = 0;
        TotalSteps = 0;
        TotalBattlesWon = 0;
        TotalEscapes = 0;
        TotalGellaEarned = 0;
        SaveCount = 0;
        ContinueCount = 0;
        GameOverCount = 0;
        UnlockedExExtras = Wild3ExUnlock.None;
        SandcraftWeapon = Wild3SandcraftWeapon.Cannon;
        OpenedDoors = 0;
        BattleSpeed = 2;
        ControllerCustomize = SoundMono = CompassOff = BattleCommandFixed = CursorMemory = ScreenCustomize = ScreenSaverOff = BattleManualActionOrder = false;
        ResetControllerBindingsToDefault();
        ResetScreenOffsetToDefault();
        AutoBattleEnabled = false;
        AutoBattleMode = Wild3AutoBattleMode.Manual;
        for (int i = 0; i < 4; i++) { _autoBattleTactics[i] = Wild3AutoBattleTactic.Shoot; _sandcraftCrewStations[i] = i; _manualActionOrder[i] = i; }
        PersonalSkillAutoCategory = Wild3PersonalSkillAutoCategory.Average;
        Array.Fill(_toolSlots, (short)-1);
        AutoReload = false;
        StoryBeat = Wild3StoryBeat.RunawayExpressIntro;
        _party.Clear();
        Gella = 0;
        StageModule = -1;
        MapSlice = -1;
        SavedWarpReturn = null;
        MigrantLevel = 1;
        EncounterGauge = 10;
        ActiveLeaderIndex = 0;
        PlayTimeSeconds = 0;
        DiscoveredLocations = 0;
        Array.Clear(_exploredWorldMapCells);
        _scriptPartySlots[0] = 0; _scriptPartySlots[1] = 1; _scriptPartySlots[2] = 2; _scriptPartySlots[3] = 3;
        _hasScriptPartySlots = false;
        _scriptLeaderDrifterId = -1;
        foreach (List<Wild3MediumGearEntry> list in _mediumAttachedGears) list.Clear();
        _customItemOrder.Clear();
        ActiveTransport = Wild3Transport.Foot;
        UnlockedTransports = 1;
    }

    /// <summary>Serializes the campaign state into a deterministic binary save boundary payload.</summary>
    public byte[] SaveToBytes()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(SaveMagic);
        writer.Write(SaveVersion);
        writer.Write(Gella);
        writer.Write(StageModule);
        writer.Write(MapSlice);
        writer.Write(_values.Length);
        for (int i = 0; i < _values.Length; i++) writer.Write(_values[i]);
        writer.Write(_party.Count);
        foreach (Wild3PartyMember member in _party)
        {
            writer.Write(member.Name);
            writer.Write(member.Level);
            writer.Write(member.Hp);
            writer.Write(member.MaxHp);
            writer.Write(member.Mp);
            writer.Write(member.MaxMp);
            writer.Write(member.Attack);
            writer.Write(member.Defense);
            writer.Write(member.Experience);
            writer.Write(member.MaxBullets);
            writer.Write(member.Bullets);
            writer.Write(member.Fp);
            writer.Write(member.ArmUpgradeLevel);
            writer.Write(member.Aim);
            writer.Write(member.Eva);
            writer.Write(member.Rfx);
            writer.Write(member.EquippedMediumId);
            writer.Write((int)member.Status);
            writer.Write(member.PsPoints);
            writer.Write(member.HpUpRank);
            writer.Write(member.FpAdvanceRank);
            writer.Write(member.CounterRank);
            writer.Write(member.EquippedGearId);
            writer.Write(member.Vit);
            writer.Write((int)member.Luck);
            writer.Write(member.ShotLevel);
            writer.Write(member.HitLevel);
            writer.Write(member.BulletLevel);
            writer.Write(member.WeightLevel);
            writer.Write(member.AttackerRank);
            writer.Write(member.DefenderRank);
            writer.Write(member.SorceryRank);
            writer.Write(member.ResisterRank);
            writer.Write(member.InitiativeRank);
            writer.Write(member.StatusLockRank);
            writer.Write(member.GreenThumbRank);
            writer.Write(member.GellaBoostRank);
            writer.Write(member.ExpBoostRank);
            writer.Write(member.ClearMindRank);
            writer.Write(member.MediumSlot1);
            writer.Write(member.MediumSlot2);
            writer.Write(member.BackRow);
            writer.Write(member.EagleEyeRank);
            writer.Write(member.LifebringerRank);
            writer.Write(member.AttBlockerRank);
            writer.Write(member.ResurrectionRank);
            writer.Write(member.FpSaveRank);
            writer.Write(member.RegenerationRank);
            writer.Write(member.RestorationRank);
            writer.Write(member.ArcanaBlockerRank);
            writer.Write(member.NecronomiconRank);
            writer.Write(member.SosGuardRank);
            writer.Write(member.SosCriticalRank);
            writer.Write(member.SosRfxBoostRank);
            writer.Write(member.SosFpBoostRank);
            writer.Write(member.SosPowerBoostRank);
            writer.Write(member.ForceChargeRank);
            writer.Write(member.LifeChargeRank);
            writer.Write(member.LuckBoostRank);
            writer.Write(member.InoculationRank);
            writer.Write(member.FocusRank);
            writer.Write(member.TotalWardRank);
            writer.Write(member.ElementalWardRank);
            writer.Write(member.CriticalHitRank);
            writer.Write(member.FinestArtsRank);
            writer.Write(member.AutoReloadRank);
            writer.Write(member.DefNullRank);
            writer.Write(member.PowerCancelRank);
            writer.Write(member.SosSupportRank);
            writer.Write(member.SosInvisibleRank);
            writer.Write(member.WeaknessRank);
            writer.Write(member.EcnGaugeChargeRank);
            writer.Write(member.MtcRecoveryRank);
            writer.Write(member.DisarmRank);
            writer.Write(member.GunHeroRank);
            writer.Write(member.MtcStepAccumulator);
            writer.Write(member.CritLevel);
            writer.Write(member.ArmPower);
            writer.Write(member.ArmAim);
            writer.Write(member.DiseaseWardRank);
            writer.Write(member.PoisonWardRank);
            writer.Write(member.FallenWardRank);
            writer.Write(member.BronzeWardRank);
            writer.Write(member.MiseryWardRank);
            writer.Write(member.AmnesiaWardRank);
            writer.Write(member.ConfusionWardRank);
            writer.Write(member.ParalysisWardRank);
            writer.Write(member.GlassWardRank);
            writer.Write(member.SleepWardRank);
            writer.Write(member.FireWardRank);
            writer.Write(member.IceWardRank);
            writer.Write(member.WindWardRank);
            writer.Write(member.EarthWardRank);
            writer.Write(member.ThunderWardRank);
            writer.Write(member.WaterWardRank);
            writer.Write(member.LightWardRank);
            writer.Write(member.DarkWardRank);
            writer.Write(member.KoCount);
            writer.Write(member.Mtc);
            writer.Write(member.MaxMtc);
            writer.Write(member.MtcExp);
            writer.Write(member.MtcGrowthLevel);
        }
        writer.Write(_items.Length);
        for (int i = 0; i < _items.Length; i++) writer.Write(_items[i]);
        writer.Write(MigrantLevel);
        writer.Write(EncounterGauge);
        writer.Write(ActiveLeaderIndex);
        writer.Write(PlayTimeSeconds);
        writer.Write(DiscoveredLocations);
        writer.Write((int)ActiveTransport);
        writer.Write(UnlockedTransports);
        writer.Write(_bestiary.Length);
        writer.Write(_bestiary);
        writer.Write(ExFileKeys);
        writer.Write(SandcraftCannonLevel);
        writer.Write(SandcraftHullLevel);
        for (int i = 0; i < 4; i++) { writer.Write(_gardenItem[i]); writer.Write(_gardenGrowth[i]); }
        writer.Write(CurrentChapter);
        writer.Write(CompletedPrologues);
        writer.Write(ClaimedBounties);
        writer.Write(_chests.Length);
        writer.Write(_chests);
        writer.Write(ClearedTelepathTowers);
        writer.Write(AbyssFloorsCleared);
        writer.Write(SolvedPuzzles);
        writer.Write(HorseStaminaLevel);
        writer.Write(LombardiaLevel);
        writer.Write(TotalSteps);
        writer.Write(TotalBattlesWon);
        writer.Write(TotalEscapes);
        writer.Write(TotalGellaEarned);
        writer.Write((int)UnlockedExExtras);
        writer.Write((int)SandcraftWeapon);
        writer.Write(OpenedDoors);
        writer.Write(BattleSpeed);
        writer.Write(AutoReload);
        writer.Write((int)StoryBeat);
        for (int i = 0; i < 4; i++) writer.Write(_activeToolSlots[i]);
        writer.Write(AlternateCostumesActive);
        for (int i = 0; i < DrifterCount; i++) writer.Write(_drifterNames[i] ?? "");
        writer.Write((byte)((ControllerCustomize ? 1 : 0) | (SoundMono ? 2 : 0) | (CompassOff ? 4 : 0) | (BattleCommandFixed ? 8 : 0)
            | (CursorMemory ? 16 : 0) | (ScreenCustomize ? 32 : 0) | (ScreenSaverOff ? 64 : 0) | (BattleManualActionOrder ? 128 : 0)));
        foreach (short tool in _toolSlots) writer.Write(tool);
        writer.Write(_sandcraftOwnedParts.Length);
        writer.Write(_sandcraftOwnedParts);
        writer.Write((byte)EquippedSandcraftCannon);
        writer.Write((byte)EquippedSandcraftHarpoon);
        writer.Write((byte)EquippedSandcraftFrame);
        writer.Write((byte)EquippedSandcraftEngine);
        writer.Write(CurrentTrainStation);
        for (int i = 0; i < RetailGardenPlotCount; i++)
        {
            writer.Write(_retailGardenPlotCrop[i]);
            writer.Write(_retailGardenPlotProgress[i]);
        }
        for (int i = 0; i < RetailGardenCropCount; i++)
        {
            writer.Write(_retailGardenCropUnlocked[i]);
            writer.Write(_retailGardenCropStock[i]);
            writer.Write(_retailGardenCropChance[i]);
        }
        for (int i = 0; i < _exploredWorldMapCells.Length; i++)
            writer.Write(_exploredWorldMapCells[i]);
        writer.Write(_hasScriptPartySlots);
        for (int i = 0; i < 4; i++)
            writer.Write(_scriptPartySlots[i]);
        writer.Write(_scriptLeaderDrifterId);
        writer.Write(AutoBattleEnabled);
        writer.Write((byte)AutoBattleMode);
        for (int i = 0; i < 4; i++) writer.Write((byte)_autoBattleTactics[i]);
        for (int i = 0; i < 4; i++) writer.Write((byte)_sandcraftCrewStations[i]);
        writer.Write((byte)PersonalSkillAutoCategory);
        writer.Write(Party.Count);
        foreach (Wild3PartyMember pm in Party)
        {
            writer.Write((byte)pm.CopiedEnemyPowerIds.Count);
            foreach (int epId in pm.CopiedEnemyPowerIds)
                writer.Write(epId);
        }
        writer.Write((byte)Math.Clamp(SelectedSandcraftShellIndex, 0, 7));
        writer.Write((byte)Math.Clamp((int)ItemSortPriority, 0, 2));
        writer.Write(Math.Max(0, SaveCount));
        writer.Write(Math.Max(0, ContinueCount));
        writer.Write(Math.Max(0, GameOverCount));
        for (int med = 0; med < _mediumAttachedGears.Length; med++)
        {
            List<Wild3MediumGearEntry> list = _mediumAttachedGears[med];
            writer.Write((byte)Math.Min(list.Count, 32));
            for (int gi = 0; gi < Math.Min(list.Count, 32); gi++)
            {
                writer.Write((ushort)Math.Clamp(list[gi].GearItemId, 0, ushort.MaxValue));
                writer.Write((byte)Math.Clamp(list[gi].PersonalSkillId, 0, 255));
            }
        }
        int customNpcCount = 0;
        for (int ni = 0; ni < _npcNames.Length; ni++) if (!string.IsNullOrEmpty(_npcNames[ni])) customNpcCount++;
        writer.Write((byte)customNpcCount);
        for (int ni = 0; ni < _npcNames.Length; ni++)
        {
            if (string.IsNullOrEmpty(_npcNames[ni])) continue;
            writer.Write((byte)ni);
            writer.Write(_npcNames[ni]!);
        }
        int customArcanaCount = 0;
        for (int ai = 0; ai < _arcanaNames.Length; ai++) if (!string.IsNullOrEmpty(_arcanaNames[ai])) customArcanaCount++;
        writer.Write((byte)customArcanaCount);
        for (int ai = 0; ai < _arcanaNames.Length; ai++)
        {
            if (string.IsNullOrEmpty(_arcanaNames[ai])) continue;
            writer.Write((byte)ai);
            writer.Write(_arcanaNames[ai]!);
        }
        writer.Write(_controllerBindings);
        writer.Write((sbyte)Math.Clamp(_screenOffsetX, -MaxScreenOffset, MaxScreenOffset));
        writer.Write((sbyte)Math.Clamp(_screenOffsetY, -MaxScreenOffset, MaxScreenOffset));
        writer.Write((ushort)_customItemOrder.Count);
        foreach (int id in _customItemOrder) writer.Write((ushort)Math.Clamp(id, 0, ushort.MaxValue));
        for (int i = 0; i < 4; i++) writer.Write((byte)_manualActionOrder[i]);
        writer.Write(_sandcraftBaseMaxHp);
        writer.Write(_sandcraftMaxHp);
        writer.Write(_sandcraftHp);
        writer.Write(_lombardiaMaxHp);
        writer.Write(_lombardiaHp);
        writer.Flush();
        byte[] body = stream.ToArray();
        uint checksum = ComputeFnv1a(body);
        byte[] framed = new byte[body.Length + 4];
        Buffer.BlockCopy(body, 0, framed, 0, body.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(framed.AsSpan(body.Length, 4), checksum);
        return framed;
    }

    /// <summary>Restores the campaign state in place from a binary payload produced by <see cref="SaveToBytes"/>.</summary>
    public void LoadFromBytes(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 24 || BinaryPrimitives.ReadUInt32LittleEndian(payload) != SaveMagic)
            throw new InvalidDataException("Not a valid Wild Arms 3 campaign save payload.");
        using var stream = new MemoryStream(payload.ToArray(), writable: false);
        using var reader = new BinaryReader(stream, Encoding.UTF8);
        _ = reader.ReadUInt32();
        int version = reader.ReadInt32();
        // a save is made at rest, between scenes: the registers start clear
        ScriptRegisters.Clear();
        if (version is < 1 or > SaveVersion)
            throw new InvalidDataException($"Unsupported Wild Arms 3 save version {version}.");
        if (version >= 11)
        {
            if (payload.Length < 28) throw new InvalidDataException("Truncated v11 save payload.");
            uint expected = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(payload.Length - 4, 4));
            uint actual = ComputeFnv1a(payload[..^4]);
            if (expected != actual)
                throw new InvalidDataException($"Wild Arms 3 save integrity checksum mismatch (expected 0x{expected:X8}, got 0x{actual:X8}).");
        }
        Clear();
        Gella = Math.Clamp(reader.ReadInt32(), 0, Wild3EventVm.MaxGella);
        StageModule = reader.ReadInt32();
        MapSlice = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (count < 0 || count > RetailFlagCount) throw new InvalidDataException($"Invalid save value count {count}.");
        int copy = Math.Min(count, _values.Length);
        for (int i = 0; i < count; i++)
        {
            int val = reader.ReadInt32();
            if (i < copy) _values[i] = val;
        }
        int partyCount = reader.ReadInt32();
        if (partyCount < 0 || partyCount > 16) throw new InvalidDataException($"Invalid save party count {partyCount}.");
        for (int i = 0; i < partyCount; i++)
        {
            string name = reader.ReadString();
            int level = reader.ReadInt32();
            int hp = reader.ReadInt32();
            int maxHp = reader.ReadInt32();
            int mp = reader.ReadInt32();
            int maxMp = reader.ReadInt32();
            int atk = reader.ReadInt32();
            int def = reader.ReadInt32();
            int exp = reader.ReadInt32();
            int maxBullets = version >= 3 ? reader.ReadInt32() : 6;
            int bullets = version >= 3 ? reader.ReadInt32() : maxBullets;
            int fp = version >= 3 ? reader.ReadInt32() : Math.Clamp(level, 1, 100);
            int armUp = version >= 4 ? reader.ReadInt32() : 0;
            int aim = version >= 4 ? reader.ReadInt32() : 85;
            int eva = version >= 4 ? reader.ReadInt32() : 15;
            int rfx = version >= 4 ? reader.ReadInt32() : 30;
            _party.Add(new Wild3PartyMember(name, level, maxHp, maxMp, atk, def, maxBullets)
            {
                Hp = hp,
                Mp = mp,
                Experience = exp,
                Bullets = bullets,
                Fp = fp,
                ArmUpgradeLevel = armUp,
                Aim = aim,
                Eva = eva,
                Rfx = rfx,
                EquippedMediumId = version >= 5 ? reader.ReadInt32() : -1,
                Status = version >= 5 ? (Wild3Status)reader.ReadInt32() : Wild3Status.None,
                PsPoints = version >= 6 ? reader.ReadInt32() : 0,
                HpUpRank = version >= 6 ? reader.ReadInt32() : 0,
                FpAdvanceRank = version >= 6 ? reader.ReadInt32() : 0,
                CounterRank = version >= 6 ? reader.ReadInt32() : 0,
                EquippedGearId = version >= 7 ? reader.ReadInt32() : -1,
                Vit = version >= 10 ? reader.ReadInt32() : 100,
                Luck = version >= 10 ? (Wild3Luck)Math.Clamp(reader.ReadInt32(), 0, 4) : Wild3Luck.Normal,
                ShotLevel = version >= 11 ? reader.ReadInt32() : 0,
                HitLevel = version >= 11 ? reader.ReadInt32() : 0,
                BulletLevel = version >= 11 ? reader.ReadInt32() : 0,
                WeightLevel = version >= 11 ? reader.ReadInt32() : 0,
                AttackerRank = version >= 11 ? reader.ReadInt32() : 0,
                DefenderRank = version >= 11 ? reader.ReadInt32() : 0,
                SorceryRank = version >= 11 ? reader.ReadInt32() : 0,
                ResisterRank = version >= 11 ? reader.ReadInt32() : 0,
                InitiativeRank = version >= 11 ? reader.ReadInt32() : 0,
                StatusLockRank = version >= 11 ? reader.ReadInt32() : 0,
                GreenThumbRank = version >= 11 ? reader.ReadInt32() : 0,
                GellaBoostRank = version >= 11 ? reader.ReadInt32() : 0,
                ExpBoostRank = version >= 11 ? reader.ReadInt32() : 0,
                ClearMindRank = version >= 11 ? reader.ReadInt32() : 0,
                MediumSlot1 = version >= 12 ? reader.ReadInt32() : -1,
                MediumSlot2 = version >= 12 ? reader.ReadInt32() : -1,
                BackRow = version >= 12 && reader.ReadBoolean(),
                EagleEyeRank = version >= 19 ? reader.ReadInt32() : 0,
                LifebringerRank = version >= 19 ? reader.ReadInt32() : 0,
                AttBlockerRank = version >= 20 ? reader.ReadInt32() : 0,
                ResurrectionRank = version >= 20 ? reader.ReadInt32() : 0,
                FpSaveRank = version >= 20 ? reader.ReadInt32() : 0,
                RegenerationRank = version >= 20 ? reader.ReadInt32() : 0,
                RestorationRank = version >= 20 ? reader.ReadInt32() : 0,
                ArcanaBlockerRank = version >= 20 ? reader.ReadInt32() : 0,
                NecronomiconRank = version >= 20 ? reader.ReadInt32() : 0,
                SosGuardRank = version >= 21 ? reader.ReadInt32() : 0,
                SosCriticalRank = version >= 21 ? reader.ReadInt32() : 0,
                SosRfxBoostRank = version >= 21 ? reader.ReadInt32() : 0,
                SosFpBoostRank = version >= 21 ? reader.ReadInt32() : 0,
                SosPowerBoostRank = version >= 21 ? reader.ReadInt32() : 0,
                ForceChargeRank = version >= 21 ? reader.ReadInt32() : 0,
                LifeChargeRank = version >= 21 ? reader.ReadInt32() : 0,
                LuckBoostRank = version >= 21 ? reader.ReadInt32() : 0,
                InoculationRank = version >= 22 ? reader.ReadInt32() : 0,
                FocusRank = version >= 22 ? reader.ReadInt32() : 0,
                TotalWardRank = version >= 22 ? reader.ReadInt32() : 0,
                ElementalWardRank = version >= 22 ? reader.ReadInt32() : 0,
                CriticalHitRank = version >= 22 ? reader.ReadInt32() : 0,
                FinestArtsRank = version >= 22 ? reader.ReadInt32() : 0,
                AutoReloadRank = version >= 22 ? reader.ReadInt32() : 0,
                DefNullRank = version >= 22 ? reader.ReadInt32() : 0,
                PowerCancelRank = version >= 22 ? reader.ReadInt32() : 0,
                SosSupportRank = version >= 22 ? reader.ReadInt32() : 0,
                SosInvisibleRank = version >= 22 ? reader.ReadInt32() : 0,
                WeaknessRank = version >= 22 ? reader.ReadInt32() : 0,
                EcnGaugeChargeRank = version >= 22 ? reader.ReadInt32() : 0,
                MtcRecoveryRank = version >= 22 ? reader.ReadInt32() : 0,
                DisarmRank = version >= 22 ? reader.ReadInt32() : 0,
                GunHeroRank = version >= 22 ? reader.ReadInt32() : 0,
                MtcStepAccumulator = version >= 22 ? reader.ReadInt32() : 0,
                CritLevel = version >= 23 ? reader.ReadInt32() : 0,
                ArmPower = version >= 23 ? reader.ReadInt32() : 0,
                ArmAim = version >= 23 ? reader.ReadInt32() : 0,
                DiseaseWardRank = version >= 24 ? reader.ReadInt32() : 0,
                PoisonWardRank = version >= 24 ? reader.ReadInt32() : 0,
                FallenWardRank = version >= 24 ? reader.ReadInt32() : 0,
                BronzeWardRank = version >= 24 ? reader.ReadInt32() : 0,
                MiseryWardRank = version >= 24 ? reader.ReadInt32() : 0,
                AmnesiaWardRank = version >= 24 ? reader.ReadInt32() : 0,
                ConfusionWardRank = version >= 24 ? reader.ReadInt32() : 0,
                ParalysisWardRank = version >= 24 ? reader.ReadInt32() : 0,
                GlassWardRank = version >= 24 ? reader.ReadInt32() : 0,
                SleepWardRank = version >= 24 ? reader.ReadInt32() : 0,
                FireWardRank = version >= 24 ? reader.ReadInt32() : 0,
                IceWardRank = version >= 24 ? reader.ReadInt32() : 0,
                WindWardRank = version >= 24 ? reader.ReadInt32() : 0,
                EarthWardRank = version >= 24 ? reader.ReadInt32() : 0,
                ThunderWardRank = version >= 24 ? reader.ReadInt32() : 0,
                WaterWardRank = version >= 24 ? reader.ReadInt32() : 0,
                LightWardRank = version >= 24 ? reader.ReadInt32() : 0,
                DarkWardRank = version >= 24 ? reader.ReadInt32() : 0,
                KoCount = version >= 25 ? reader.ReadInt32() : 0,
                Mtc = version >= 37 ? Math.Clamp(reader.ReadInt32(), 0, Wild3PartyMember.MaxMtcCap) : 1,
                MaxMtc = version >= 37 ? Math.Clamp(reader.ReadInt32(), 1, Wild3PartyMember.MaxMtcCap) : 1,
                MtcExp = version >= 37 ? Math.Max(0, reader.ReadInt32()) : 0,
                MtcGrowthLevel = version >= 37 ? Math.Max(0, reader.ReadInt32()) : 0,
            });
            if (_party[^1].Mtc > _party[^1].MaxMtc) _party[^1].Mtc = _party[^1].MaxMtc;
        }
        if (version >= 2)
        {
            int itemCount = reader.ReadInt32();
            if (itemCount < 0 || itemCount > 1024) throw new InvalidDataException($"Invalid save item count {itemCount}.");
            int itemCopy = Math.Min(itemCount, _items.Length);
            for (int i = 0; i < itemCount; i++)
            {
                int qty = reader.ReadInt32();
                if (i < itemCopy) _items[i] = Math.Clamp(qty, 0, 99);
            }
        }
        if (version >= 3)
        {
            MigrantLevel = Math.Clamp(reader.ReadInt32(), 1, MaxMigrantLevel);
            EncounterGauge = Math.Clamp(reader.ReadInt32(), 0, 50);
        }
        if (version >= 4)
        {
            int rawLeader = reader.ReadInt32();
            ActiveLeaderIndex = _party.Count > 0 ? Math.Clamp(rawLeader, 0, _party.Count - 1) : 0;
        }
        if (version >= 5)
        {
            PlayTimeSeconds = Math.Max(0.0, reader.ReadDouble());
        }
        if (version >= 6)
        {
            DiscoveredLocations = reader.ReadUInt64();
        }
        if (version >= 7)
        {
            ActiveTransport = (Wild3Transport)Math.Clamp(reader.ReadInt32(), 0, 3);
            UnlockedTransports = reader.ReadInt32() | 1;
            int bestiaryLen = reader.ReadInt32();
            if (bestiaryLen < 0 || bestiaryLen > 1024) throw new InvalidDataException($"Invalid save bestiary length {bestiaryLen}.");
            byte[] b = reader.ReadBytes(bestiaryLen);
            Array.Copy(b, _bestiary, Math.Min(b.Length, _bestiary.Length));
        }
        if (version >= 8)
        {
            ExFileKeys = Math.Max(0, reader.ReadInt32());
            SandcraftCannonLevel = Math.Clamp(reader.ReadInt32(), 0, 10);
            SandcraftHullLevel = Math.Clamp(reader.ReadInt32(), 0, 10);
            for (int i = 0; i < 4; i++) { _gardenItem[i] = reader.ReadInt32(); _gardenGrowth[i] = Math.Clamp(reader.ReadInt32(), 0, 3); }
        }
        if (version >= 9)
        {
            CurrentChapter = reader.ReadInt32();
            CompletedPrologues = reader.ReadInt32();
            ClaimedBounties = reader.ReadUInt64();
        }
        if (version >= 10)
        {
            int chestLen = reader.ReadInt32();
            if (chestLen < 0 || chestLen > 1024) throw new InvalidDataException($"Invalid save chest length {chestLen}.");
            byte[] c = reader.ReadBytes(chestLen);
            Array.Copy(c, _chests, Math.Min(c.Length, _chests.Length));
        }
        if (version >= 11)
        {
            ClearedTelepathTowers = reader.ReadInt32();
            AbyssFloorsCleared = Math.Clamp(reader.ReadInt32(), 0, 100);
            SolvedPuzzles = reader.ReadInt32();
            HorseStaminaLevel = Math.Clamp(reader.ReadInt32(), 0, 10);
            LombardiaLevel = Math.Clamp(reader.ReadInt32(), 0, 10);
            TotalSteps = Math.Max(0L, reader.ReadInt64());
            TotalBattlesWon = Math.Max(0, reader.ReadInt32());
            TotalEscapes = Math.Max(0, reader.ReadInt32());
            TotalGellaEarned = Math.Max(0L, reader.ReadInt64());
        }
        if (version >= 12)
        {
            UnlockedExExtras = (Wild3ExUnlock)reader.ReadInt32();
            SandcraftWeapon = (Wild3SandcraftWeapon)Math.Clamp(reader.ReadInt32(), 0, 2);
        }
        if (version >= 13)
        {
            OpenedDoors = reader.ReadUInt64();
            BattleSpeed = Math.Clamp(reader.ReadInt32(), 1, 3);
            AutoReload = reader.ReadBoolean();
        }
        if (version >= 14)
        {
            StoryBeat = (Wild3StoryBeat)Math.Clamp(reader.ReadInt32(), 0, (int)Wild3StoryBeat.GameCleared);
        }
        if (version >= 15 && stream.Position + 17 <= stream.Length)
        {
            for (int i = 0; i < 4; i++) _activeToolSlots[i] = Math.Clamp(reader.ReadInt32(), 0, 2);
            AlternateCostumesActive = reader.ReadBoolean() && UnlockedExExtras.HasFlag(Wild3ExUnlock.Costumes);
        }
        if (version >= 16)
        {
            for (int i = 0; i < DrifterCount; i++)
            {
                string name = reader.ReadString();
                _drifterNames[i] = name.Length is > 0 and <= MaxDrifterNameLength ? name : null;
            }
        }
        if (version >= 17)
        {
            byte system = reader.ReadByte();
            ControllerCustomize = (system & 1) != 0; SoundMono = (system & 2) != 0; CompassOff = (system & 4) != 0;
            BattleCommandFixed = (system & 8) != 0; CursorMemory = (system & 16) != 0; ScreenCustomize = (system & 32) != 0;
            ScreenSaverOff = (system & 64) != 0; BattleManualActionOrder = (system & 128) != 0;
        }
        if (version >= 18)
            for (int i = 0; i < _toolSlots.Length; i++)
            {
                short tool = reader.ReadInt16();
                _toolSlots[i] = tool == i ? tool : (short)-1;
            }
        if (version >= 25)
        {
            int partLen = reader.ReadInt32();
            if (partLen < 0 || partLen > 128) throw new InvalidDataException($"Invalid save Sandcraft part count {partLen}.");
            byte[] parts = reader.ReadBytes(partLen);
            Array.Clear(_sandcraftOwnedParts);
            Array.Copy(parts, _sandcraftOwnedParts, Math.Min(parts.Length, _sandcraftOwnedParts.Length));
            EquippedSandcraftCannon = Math.Clamp((int)reader.ReadByte(), 0, 7);
            EquippedSandcraftHarpoon = Math.Clamp((int)reader.ReadByte(), 8, 15);
            EquippedSandcraftFrame = Math.Clamp((int)reader.ReadByte(), 16, 23);
            EquippedSandcraftEngine = Math.Clamp((int)reader.ReadByte(), 24, 31);
            CurrentTrainStation = Math.Clamp(reader.ReadInt32(), -1, Wild3Executable.TrainStationCount - 1);
        }
        if (version >= 26)
        {
            for (int i = 0; i < RetailGardenPlotCount; i++)
            {
                short crop = reader.ReadInt16();
                _retailGardenPlotCrop[i] = crop is >= 0 and < RetailGardenCropCount ? crop : (short)-1;
                _retailGardenPlotProgress[i] = Math.Max((short)0, reader.ReadInt16());
            }
            for (int i = 0; i < RetailGardenCropCount; i++)
            {
                _retailGardenCropUnlocked[i] = reader.ReadBoolean();
                _retailGardenCropStock[i] = Math.Clamp(reader.ReadInt16(), (short)0, (short)99);
                _retailGardenCropChance[i] = Math.Clamp(reader.ReadInt16(), (short)0, (short)100);
            }
        }
        Array.Clear(_exploredWorldMapCells);
        _hasScriptPartySlots = false;
        _scriptLeaderDrifterId = -1;
        if (version >= 27)
        {
            for (int i = 0; i < _exploredWorldMapCells.Length; i++)
                _exploredWorldMapCells[i] = reader.ReadUInt64();
            _hasScriptPartySlots = reader.ReadBoolean();
            for (int i = 0; i < 4; i++)
                _scriptPartySlots[i] = Math.Clamp(reader.ReadInt32(), -1, DrifterCount - 1);
            _scriptLeaderDrifterId = Math.Clamp(reader.ReadInt32(), -1, DrifterCount - 1);
        }
        if (version >= 28 && stream.Position + 10 <= stream.Length)
        {
            AutoBattleEnabled = reader.ReadBoolean();
            AutoBattleMode = (Wild3AutoBattleMode)Math.Clamp((int)reader.ReadByte(), 0, 2);
            for (int i = 0; i < 4; i++)
                _autoBattleTactics[i] = (Wild3AutoBattleTactic)Math.Clamp((int)reader.ReadByte(), 0, 4);
            for (int i = 0; i < 4; i++)
                _sandcraftCrewStations[i] = Math.Clamp((int)reader.ReadByte(), 0, 3);
        }
        if (version >= 29 && stream.Position + 5 <= stream.Length)
        {
            PersonalSkillAutoCategory = (Wild3PersonalSkillAutoCategory)Math.Clamp((int)reader.ReadByte(), 0, 4);
            int epPartyCount = Math.Clamp(reader.ReadInt32(), 0, 16);
            for (int pIdx = 0; pIdx < epPartyCount; pIdx++)
            {
                int epCount = Math.Clamp((int)reader.ReadByte(), 0, Wild3PartyMember.MaxCopiedEnemyPowers);
                var ids = new List<int>(epCount);
                for (int k = 0; k < epCount; k++) ids.Add(reader.ReadInt32());
                if (pIdx < Party.Count) Party[pIdx].SetCopiedEnemyPowers(ids);
            }
        }
        long bodyEnd = version >= 11 ? stream.Length - 4 : stream.Length;
        if (version >= 30 && stream.Position + 2 <= bodyEnd)
        {
            SelectedSandcraftShellIndex = Math.Clamp((int)reader.ReadByte(), 0, 7);
            ItemSortPriority = (Wild3ItemCategory)Math.Clamp((int)reader.ReadByte(), 0, 2);
        }
        if (version >= 31 && stream.Position + 12 <= bodyEnd)
        {
            SaveCount = Math.Max(0, reader.ReadInt32());
            ContinueCount = Math.Max(0, reader.ReadInt32());
            GameOverCount = Math.Max(0, reader.ReadInt32());
            // SCUS_972.03 0x0066B30C..0x0066B314: mirror persisted lifetime counters into V[39..41].
            if (SaveCountRegister < ScriptRegisters.Count)
                ScriptRegisters[SaveCountRegister] = Math.Min(999, SaveCount);
            if (ContinueCountRegister < ScriptRegisters.Count)
                ScriptRegisters[ContinueCountRegister] = Math.Min(999, ContinueCount);
            if (GameOverCountRegister < ScriptRegisters.Count)
                ScriptRegisters[GameOverCountRegister] = Math.Min(999, GameOverCount);
        }
        foreach (List<Wild3MediumGearEntry> list in _mediumAttachedGears) list.Clear();
        if (version >= 32)
        {
            for (int med = 0; med < _mediumAttachedGears.Length && stream.Position < bodyEnd; med++)
            {
                int cnt = reader.ReadByte();
                for (int gi = 0; gi < cnt && stream.Position + 3 <= bodyEnd; gi++)
                {
                    int gearId = reader.ReadUInt16();
                    int psId = reader.ReadByte();
                    if (psId < Wild3Executable.PersonalSkillCount)
                        _mediumAttachedGears[med].Add(new Wild3MediumGearEntry(gearId, psId));
                }
            }
        }
        if (version >= 33 && stream.Position < bodyEnd)
        {
            int npcCnt = reader.ReadByte();
            for (int i = 0; i < npcCnt && stream.Position < bodyEnd; i++)
            {
                int idx = reader.ReadByte();
                string n = reader.ReadString();
                if (idx < _npcNames.Length && n.Length is > 0 and <= MaxNpcNameLength) _npcNames[idx] = n;
            }
            if (stream.Position < bodyEnd)
            {
                int arcCnt = reader.ReadByte();
                for (int i = 0; i < arcCnt && stream.Position < bodyEnd; i++)
                {
                    int idx = reader.ReadByte();
                    string n = reader.ReadString();
                    if (idx < _arcanaNames.Length && n.Length is > 0 and <= MaxArcanaNameLength) _arcanaNames[idx] = n;
                }
            }
        }
        ResetControllerBindingsToDefault();
        ResetScreenOffsetToDefault();
        if (version >= 34 && stream.Position + ControllerActionCount + 2 <= bodyEnd)
        {
            byte[] savedBindings = reader.ReadBytes(ControllerActionCount);
            if (!SetControllerBindings(savedBindings)) ResetControllerBindingsToDefault();
            ScreenOffsetX = reader.ReadSByte();
            ScreenOffsetY = reader.ReadSByte();
        }
        _customItemOrder.Clear();
        _itemAcquisitionOrder.Clear();
        ItemListIsSorted = false;
        if (version >= 35 && stream.Position + 2 <= bodyEnd)
        {
            int ordCount = reader.ReadUInt16();
            for (int oi = 0; oi < ordCount && stream.Position + 2 <= bodyEnd; oi++)
            {
                int id = reader.ReadUInt16();
                if (!_customItemOrder.Contains(id)) _customItemOrder.Add(id);
            }
        }
        ResetManualActionOrder();
        if (version >= 36 && stream.Position + 4 <= bodyEnd)
        {
            byte[] savedOrder = reader.ReadBytes(4);
            int seen = 0;
            bool valid = true;
            for (int i = 0; i < 4; i++)
            {
                if (savedOrder[i] >= 4 || (seen & (1 << savedOrder[i])) != 0) { valid = false; break; }
                seen |= 1 << savedOrder[i];
            }
            if (valid)
                for (int i = 0; i < 4; i++) _manualActionOrder[i] = savedOrder[i];
        }
        _sandcraftBaseMaxHp = _sandcraftMaxHp = _sandcraftHp = _sandcraftOverweightPenalty = 0;
        _lombardiaMaxHp = _lombardiaHp = 0;
        if (version >= 38 && stream.Position + 20 <= bodyEnd)
        {
            _sandcraftBaseMaxHp = Math.Clamp(reader.ReadInt32(), 0, 999_999);
            _sandcraftMaxHp = Math.Clamp(reader.ReadInt32(), 0, 999_999);
            _sandcraftOverweightPenalty = Math.Max(0, _sandcraftBaseMaxHp - _sandcraftMaxHp);
            _sandcraftHp = Math.Clamp(reader.ReadInt32(), 0, Math.Max(0, _sandcraftMaxHp));
            _lombardiaMaxHp = Math.Clamp(reader.ReadInt32(), 0, 999_999);
            _lombardiaHp = Math.Clamp(reader.ReadInt32(), 0, Math.Max(0, _lombardiaMaxHp));
        }
    }

    private static uint ComputeFnv1a(ReadOnlySpan<byte> data)
    {
        uint hash = 2166136261u;
        for (int i = 0; i < data.Length; i++)
        {
            hash ^= data[i];
            hash *= 16777619u;
        }
        return hash;
    }
}
