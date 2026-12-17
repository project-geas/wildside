// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

using System.Linq;

namespace Wol.Games.Wild3;

/// <summary>
/// Wild Arms 3's retail gameplay catalogs read directly from <c>SCUS_972.03</c>:
/// <list type="bullet">
/// <item>4 party member names at <c>0x002D43F8</c> (17-byte stride: Virginia, Jet, Clive, Gallows).</item>
/// <item>442 combatant / monster names at <c>0x002D8794</c>.</item>
/// <item>1,024 battle skill / Arcana / Force names at <c>0x002D9E10</c>.</item>
/// <item>256 item names at <c>0x002DF038</c> and their 256 descriptions at <c>0x002DFB88</c>.</item>
/// </list>
/// </summary>
/// <summary>Retail Wild Arms 3 Guardian Medium Arcana spell kinds.</summary>
public enum Wild3ArcanaKind
{
    Cremate,
    Refrigerate,
    Vortex,
    Pressure,
    Spectre,
    DarkMatter,
    Heal,
    Revive,
    Clearance,
    Protect,
    Shield,
    Quicken,
    Reflect,
    Valiant,
    Fragile,
    FeebleMind,
    Slow,
    Decelerate,
    Eraser,
    Petrify,
    Inspire,
    Analyze,
    Devastate,
    Turbulence,
    Sleep,
    Grav,
    Lucky,
    Pickpocket,
    Randomizer,
    Familiar,
    Vanish,
    Replay,
    Escape,
    Reset,
    Weaken,
    CopyAbility,
    StatusLock,
    Requiem,
    Magnarize,
    Synchronizer,
    Distortion,
    Hyper,
    ArcImpulse,
    Attachment,
    Permanence,
    Exploder,
    Lifedrain,
    DarkLuceid,
    Curse,
}

/// <summary>A single Guardian Medium Arcana spell unlocked by equipping a Medium.</summary>
public readonly record struct Wild3ArcanaSpell(
    Wild3ArcanaKind Kind,
    string Name,
    int FpCost,
    Wild3Element Element,
    bool TargetsAlly,
    bool TargetsAllEnemies = false);

public sealed class Wild3Catalog
{
    public const uint PartyNameTableAddress = 0x002D43F8;
    public const int PartyNameStride = 17;
    public const int PartyCount = 4;
    /// <summary>
    /// The names the texts call people by: the four Drifters twice (0 to 7), then the people of Filgaia from 8 ("Tesla"
    /// is 26, "Uncle Gob" 111). A text names one with <c>&lt;04&gt;N</c>, which is entry 8 + N.
    /// </summary>
    public const int SpeakerCount = 112;

    /// <summary>Where the people of Filgaia start among the names, after the Drifters' two sets.</summary>
    public const int PeopleNameBase = 8;

    public const uint MonsterNameTableAddress = 0x002D8794;
    public const int MonsterCount = 442;

    public const uint SkillNameTableAddress = 0x002D9E10;
    public const int SkillCount = 1024;

    public const uint ItemNameTableAddress = 0x002DF038;
    public const uint ItemDescTableAddress = 0x002DFB88;
    public const int ItemCount = 256;

    public const uint GuardianNameAddress = 0x002D9D50;
    public const int GuardianCount = 12;

    /// <summary>Retail 12 Guardian Medium item names at <c>0x002DFAFD</c> (<c>ItemNames[243..254]</c>: Terra Roar .. Lust Jaw).</summary>
    public const uint MediumNameAddress = 0x002DFAFD;
    public const int MediumNameCount = 12;
    public const int MediumItemFirstId = 243;

    public const uint ArcanaNameTableAddress = 0x002D5320;
    public const uint ArcanaDescTableAddress = 0x002D5A40;
    public const int ArcanaNameStride = 19;
    public const int ArcanaNameCount = 48;

    public const uint PersonalSkillNameTableAddress = 0x002E4F94;
    public const uint PersonalSkillDescTableAddress = 0x002E5378;
    public const int PersonalSkillNameCount = 60;

    /// <summary>The 4 playable party member names from <c>0x002D43F8</c>.</summary>
    public IReadOnlyList<string> PartyNames { get; }

    /// <summary>Retail character / NPC speaker names from <c>0x002D43F8</c> (17-byte stride).</summary>
    public IReadOnlyList<string> SpeakerNames { get; }

    /// <summary>All 442 retail monster / combatant names from <c>0x002D8794</c>.</summary>
    public IReadOnlyList<string> MonsterNames { get; }

    /// <summary>All 1,024 retail battle skill / Arcana names from <c>0x002D9E10</c>.</summary>
    public IReadOnlyList<string> SkillNames { get; }

    /// <summary>All 256 retail item names from <c>0x002DF038</c>.</summary>
    public IReadOnlyList<string> ItemNames { get; }

    /// <summary>All 256 retail item descriptions from <c>0x002DFB88</c>.</summary>
    public IReadOnlyList<string> ItemDescriptions { get; }

    /// <summary>The 12 retail Guardian names parsed from <c>SCUS_972.03</c> (<c>0x002D9D48..0x002D9D95</c> &amp; <c>ItemDescriptions[243..254]</c>: Schturdark, Moor Gault, Fengalon, Raftina, Justine, Zephyr, Luceid, Lolithia, Grudiev, Dan Dairam, Stare Roe, Chapapanga).</summary>
    public IReadOnlyList<string> GuardianNames { get; }

    /// <summary>The 12 retail Medium item names from <c>0x002DFAFD</c> (<c>ItemNames[243..254]</c>: Terra Roar, Aqua Wisp, Fiery Rage, ..., Lust Jaw).</summary>
    public IReadOnlyList<string> MediumNames { get; }

    /// <summary>The 48 retail Arcana names from <c>0x002D5320</c> (19-byte stride: Petrify, Shield, Protect, ...).</summary>
    public IReadOnlyList<string> ArcanaNames { get; }

    /// <summary>The 48 retail Arcana help descriptions from <c>0x002D5A40</c>, aligned 1-to-1 with <see cref="ArcanaNames"/>.</summary>
    public IReadOnlyList<string> ArcanaDescriptions { get; }

    /// <summary>All 60 retail Personal Skill names from <c>0x002E4F94</c> (60 Status Ward .. Gun Hero), aligned 1-to-1 with <c>0x004DDBF0</c>.</summary>
    public IReadOnlyList<string> PersonalSkillNames { get; }

    /// <summary>All 60 retail Personal Skill help descriptions from <c>0x002E5378</c>, aligned 1-to-1 with <see cref="PersonalSkillNames"/>.</summary>
    public IReadOnlyList<string> PersonalSkillDescriptions { get; }

    public Wild3Catalog(byte[] executable)
    {
        PartyNames = ReadFixedStrideStrings(executable, PartyNameTableAddress, PartyCount, PartyNameStride);
        SpeakerNames = ReadFixedStrideStrings(executable, PartyNameTableAddress, SpeakerCount, PartyNameStride);
        MonsterNames = ReadPointerStringTable(executable, MonsterNameTableAddress, MonsterCount);
        SkillNames = ReadPointerStringTable(executable, SkillNameTableAddress, SkillCount);
        ItemNames = ReadPointerStringTable(executable, ItemNameTableAddress, ItemCount);
        ItemDescriptions = ReadPointerStringTable(executable, ItemDescTableAddress, ItemCount);
        MediumNames = ReadContiguousNullTerminated(executable, MediumNameAddress, MediumNameCount);
        IReadOnlyList<string> rawBossGuardians = ReadContiguousNullTerminated(executable, GuardianNameAddress, 8);
        var guardians = new string[GuardianCount];
        for (int i = 0; i < 8 && i < rawBossGuardians.Count; i++)
            guardians[i] = rawBossGuardians[i];
        // Indices 8..11 correspond to Terra Roar (Item 243 -> Grudiev), Cosmic Cog (Item 250 -> Dan Dairam),
        // Flash Hit (Item 248 -> Stare Roe), and Lucky Hand (Item 249 -> Chapapanga) in SCUS_972.03 ItemDescriptions.
        guardians[8] = ExtractGuardianFromMediumDesc(ItemDescriptions, 243, "Grudiev");
        guardians[9] = ExtractGuardianFromMediumDesc(ItemDescriptions, 250, "Dan Dairam");
        guardians[10] = ExtractGuardianFromMediumDesc(ItemDescriptions, 248, "Stare Roe");
        guardians[11] = ExtractGuardianFromMediumDesc(ItemDescriptions, 249, "Chapapanga");
        GuardianNames = guardians;
        ArcanaNames = ReadFixedStrideStrings(executable, ArcanaNameTableAddress, ArcanaNameCount, ArcanaNameStride);
        ArcanaDescriptions = ReadPointerStringTable(executable, ArcanaDescTableAddress, ArcanaNameCount);
        PersonalSkillNames = ReadPointerStringTable(executable, PersonalSkillNameTableAddress, PersonalSkillNameCount);
        IReadOnlyList<string> rawPsDescs = ReadPointerStringTable(executable, PersonalSkillDescTableAddress, PersonalSkillNameCount);
        var cleanPsDescs = new string[rawPsDescs.Count];
        for (int i = 0; i < rawPsDescs.Count; i++) cleanPsDescs[i] = CleanRetailInlineTags(rawPsDescs[i]);
        PersonalSkillDescriptions = cleanPsDescs;
    }

    /// <summary>Finds the first retail item ID matching <paramref name="name"/> (case-insensitive), or -1.</summary>
    public int FindItemId(string name) => FindByName(ItemNames, name);

    /// <summary>Finds the first retail monster ID matching <paramref name="name"/> (case-insensitive), or -1.</summary>
    public int FindMonsterId(string name) => FindByName(MonsterNames, name);

    /// <summary>Returns the retail Arcana description from <see cref="ArcanaDescriptions"/> for <paramref name="kind"/>, or empty when unavailable.</summary>
    public string ResolveArcanaDescription(Wild3ArcanaKind kind)
    {
        int idx = ArcanaActionId(kind) - 25;
        return idx >= 0 && idx < ArcanaDescriptions.Count ? ArcanaDescriptions[idx] : "";
    }

    /// <summary>Returns the cleaned retail Personal Skill description from <see cref="PersonalSkillDescriptions"/> (<c>0x002E5378</c>) for retail index <paramref name="psIndex"/> (<c>0..59</c>).</summary>
    public string ResolvePersonalSkillDescription(int psIndex) =>
        psIndex >= 0 && psIndex < PersonalSkillDescriptions.Count ? PersonalSkillDescriptions[psIndex] : "";

    /// <summary>Returns the cleaned retail Personal Skill description from <see cref="PersonalSkillDescriptions"/> (<c>0x002E5378</c>) for <paramref name="skill"/>.</summary>
    public string ResolvePersonalSkillDescription(Wild3PersonalSkill skill) =>
        ResolvePersonalSkillDescription(Wild3World.PersonalSkillRecordIndex(skill));

    /// <summary>Formats a retail Personal Skill display name from <see cref="PersonalSkillNames"/> (<c>0x002E4F94</c>), stripping inline icon escapes and highlight braces.</summary>
    public string FormatPersonalSkillName(int psIndex)
    {
        if (psIndex < 0 || psIndex >= PersonalSkillNames.Count) return "";
        string cleaned = CleanRetailInlineTags(PersonalSkillNames[psIndex]);
        if (psIndex < 10)
        {
            if (cleaned.Length >= 3 && char.IsAsciiDigit(cleaned[0]) && char.IsAsciiDigit(cleaned[1]) && cleaned[2] == ' ')
                cleaned = cleaned[3..].TrimStart();
            if (cleaned.Equals("Status Ward", StringComparison.OrdinalIgnoreCase))
            {
                ReadOnlySpan<string> statusLabels = ["Poison", "Disease", "Paralysis", "Confusion", "Amnesia", "Misery", "Sleep", "Glass", "Bronze", "Fallen"];
                return $"{statusLabels[psIndex]} Status Ward";
            }
        }
        return cleaned;
    }

    private static string CleanRetailInlineTags(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '\x0b' && i + 2 < raw.Length) { i += 2; continue; }
            if (c == '\x16' && i + 1 < raw.Length) { i++; continue; }
            if (c == '\\' && i + 1 < raw.Length && (raw[i + 1] == '(' || raw[i + 1] == ')')) continue;
            if (c == '{' || c == '}') continue;
            if (c >= ' ') sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>Returns the canonical retail skill name from <see cref="SkillNames"/> matching <paramref name="name"/>, or <paramref name="name"/> if absent.</summary>
    public string ResolveSkillName(string name)
    {
        int id = FindSkillId(name);
        return id >= 0 ? SkillNames[id] : name;
    }

    /// <summary>
    /// Formats a retail item description from <see cref="ItemDescriptions"/> by replacing PS2 inline icon
    /// escape tags (e.g. <c> 60{poison}</c>, <c>{fallen}</c>) with readable capitalized names.
    /// </summary>
    public string FormatItemDescription(int itemId)
    {
        if (itemId < 0 || itemId >= ItemDescriptions.Count) return "";
        string raw = ItemDescriptions[itemId];
        if (raw.IndexOf('{') < 0) return raw;
        var sb = new StringBuilder(raw.Length);
        int i = 0;
        while (i < raw.Length)
        {
            // Retail PS2 status icon tags appear as " NN{status}" where NN are two ASCII digits.
            if (i + 3 < raw.Length && raw[i] == ' ' && char.IsAsciiDigit(raw[i + 1]) && char.IsAsciiDigit(raw[i + 2]) && raw[i + 3] == '{')
            {
                int close = raw.IndexOf('}', i + 4);
                if (close > i + 4)
                {
                    if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                    sb.Append(char.ToUpperInvariant(raw[i + 4]));
                    sb.Append(raw, i + 5, close - (i + 5));
                    i = close + 1;
                    continue;
                }
            }
            if (raw[i] == '{')
            {
                int close = raw.IndexOf('}', i + 1);
                if (close > i + 1)
                {
                    sb.Append(char.ToUpperInvariant(raw[i + 1]));
                    sb.Append(raw, i + 2, close - (i + 2));
                    i = close + 1;
                    continue;
                }
            }
            sb.Append(raw[i++]);
        }
        return sb.ToString();
    }

    /// <summary>Finds the first retail battle skill/Arcana ID matching <paramref name="name"/> (case-insensitive), or -1.</summary>
    public int FindSkillId(string name) => FindByName(SkillNames, name);

    /// <summary>Formats a retail item's name and description from <c>0x002DF038</c> / <c>0x002DFB88</c>.</summary>
    public string ItemSummary(int itemId)
    {
        if (itemId < 0 || itemId >= ItemNames.Count) return $"Item #{itemId}";
        string name = ItemNames[itemId].Length > 0 ? ItemNames[itemId] : $"Item #{itemId}";
        string desc = itemId < ItemDescriptions.Count ? ItemDescriptions[itemId] : "";
        return desc.Length > 0 ? $"{name}: {desc}" : name;
    }

    /// <summary>Formats a retail monster's name and decoded <c>BTLMON.BIN</c> stats.</summary>
    public string MonsterSummary(int monsterId, Wild3MonsterStats? stats = null)
    {
        string name = monsterId >= 0 && monsterId < MonsterNames.Count && MonsterNames[monsterId].Length > 0
            ? MonsterNames[monsterId] : $"Monster #{monsterId}";
        return stats is { } st
            ? $"{name} (Lv{st.Level}, HP {st.MaxHp}, EXP {st.Exp}, Gella {st.Gella}, Weak:{st.WeakElement})"
            : name;
    }

    private static string ExtractGuardianFromMediumDesc(IReadOnlyList<string> descriptions, int itemId, string fallback)
    {
        if (itemId < 0 || itemId >= descriptions.Count) return fallback;
        string desc = descriptions[itemId];
        int marker = desc.IndexOf("Guardian, ", StringComparison.Ordinal);
        if (marker < 0) return fallback;
        string tail = desc[(marker + "Guardian, ".Length)..].TrimEnd('.', ' ');
        return tail.Length > 0 ? tail : fallback;
    }

    /// <summary>Maps an internal <c>0..11</c> Guardian Medium ID to its retail <c>0x002DFAFD</c> table index (<c>0=Terra Roar .. 11=Lust Jaw</c>).</summary>
    public static int MediumTableIndex(int mediumId) => mediumId switch
    {
        8 => 0,  // Terra Roar (Grudiev)
        0 => 1,  // Aqua Wisp (Schturdark)
        1 => 2,  // Fiery Rage (Moor Gault)
        2 => 3,  // Gale Claw (Fengalon)
        7 => 4,  // Moon Spark (Lolithia)
        10 => 5, // Flash Hit (Stare Roe)
        11 => 6, // Lucky Hand (Chapapanga)
        9 => 7,  // Cosmic Cog (Dan Dairam)
        3 => 8,  // Love Charm (Raftina)
        4 => 9,  // Brave Seal (Justine)
        5 => 10, // Hope Shard (Zephyr)
        6 => 11, // Lust Jaw (Luceid)
        _ => -1,
    };

    /// <summary>Returns the retail Medium item name from <c>0x002DFAFD</c> for internal <paramref name="mediumId"/> (<c>0..11</c>).</summary>
    public string ResolveMediumItemName(int mediumId)
    {
        int ti = MediumTableIndex(mediumId);
        return ti >= 0 && ti < MediumNames.Count ? MediumNames[ti] : "";
    }

    /// <summary>Returns the cleaned retail Medium description from <c>0x002DFB88</c> (<c>ItemDescriptions[243..254]</c>) for <paramref name="mediumId"/> (<c>0..11</c>).</summary>
    public string ResolveMediumDescription(int mediumId)
    {
        int ti = MediumTableIndex(mediumId);
        return ti >= 0 ? FormatItemDescription(MediumItemFirstId + ti) : "";
    }

    public string GuardianSummary(int mediumId)
    {
        if (mediumId < 0 || mediumId >= GuardianNames.Count) return "None";
        return $"{GuardianNames[mediumId]} ({GuardianElement(mediumId)})";
    }

    private static int FindByName(IReadOnlyList<string> table, string name)
    {
        for (int i = 0; i < table.Count; i++)
            if (table[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>Resolves a retail speaker id from opcode <c>0x03</c> to its character name, or empty when unknown.</summary>
    public string ResolveSpeakerName(int speakerId)
    {
        if (speakerId < 0 || speakerId >= SpeakerNames.Count) return "";
        string name = SpeakerNames[speakerId];
        return name.Length > 0 && name[0] >= 0x20 && name[0] < 0x7F ? name : "";
    }

    /// <summary>Creates an enemy combatant for <paramref name="monsterId"/> using retail <c>BTLMON.BIN</c> stats when provided.</summary>
    public Wild3Enemy CreateEnemy(int monsterId, Wild3MonsterStats? stats = null, IReadOnlyList<Wild3MonsterStats>? forms = null)
    {
        int id = Math.Clamp(monsterId, 0, MonsterNames.Count - 1);
        string name = MonsterNames[id].Length > 0 ? MonsterNames[id] : $"Monster {id}";
        if (stats is { } s)
            return new Wild3Enemy(name, s.MaxHp, Math.Max(1, s.Atp), Math.Max(0, s.Dfp), s.Gella, s.Exp, s.Level, s.Mag, s.Mgr, s.Rfx, s.Aim, s.Eva, s.DropItemId, s.DropRate, s.StealItemId, s.StealRate, s.WeakElement, s.ResistElement, s.Affinities, monsterId: id, stealItem2Id: s.StealItem2Id, stealRate2: s.StealRate2, rareDropItemId: s.RareDropItemId, rareDropRate: s.RareDropRate)
            {
                Actions = (s.Actions ?? []).Where(a => a < SkillNames.Count && SkillNames[a].Length > 0).Select(a => SkillNames[a]).ToArray(),
                ActionIds = s.Actions ?? [],
                AiRules = s.AiRules ?? [],
                Forms = forms is { Count: > 0 } ? forms : [s],
                UndeadRate = s.UndeadRate,
                EraserRate = s.EraserRate,
                GravRate = s.GravRate,
                WeakenRate = s.WeakenRate,
                CopyAbilityRate = s.CopyAbilityRate,
                SynchronizerRate = s.SynchronizerRate,
                ExploderRate = s.ExploderRate,
                PickpocketRate = s.PickpocketRate,
                FallenRate = s.FallenRate,
                AttDownRate = s.AttDownRate,
                DefDownRate = s.DefDownRate,
                MagDownRate = s.MagDownRate,
                MgrDownRate = s.MgrDownRate,
                AimDownRate = s.AimDownRate,
                EvaDownRate = s.EvaDownRate,
                RfxDownRate = s.RfxDownRate,
                DiseaseRate = s.DiseaseRate,
                PoisonRate = s.PoisonRate,
                SleepRate = s.SleepRate,
                ParalysisRate = s.ParalysisRate,
                ConfusionRate = s.ConfusionRate,
                GlassRate = s.GlassRate,
                BronzeRate = s.BronzeRate,
                AmnesiaRate = s.AmnesiaRate,
                MiseryRate = s.MiseryRate,
                TraitFlags = s.TraitFlags,
                StartBuffs = s.StartBuffs,
                ModelScale = s.ModelScale,
                OverheadAnchorY = s.OverheadAnchorY,
                BehaviorFlags = s.BehaviorFlags,
                SpectralAlpha = s.SpectralAlpha,
                BodyRadius = s.BodyRadius,
                ShadowRadius = s.ShadowRadius,
                MoveSpeed = s.MoveSpeed,
                HitAnchorY = s.HitAnchorY,
                BossDeathAnimId = s.BossDeathAnimId,
                Reflecting = s.TraitFlags.HasFlag(Wild3MonsterTraits.InnateReflect) || s.StartBuffs.HasFlag(Wild3MonsterStartBuffs.Reflect),
            };
        int tier = 1 + (id / 32);
        return new Wild3Enemy(name, maxHp: 45 + tier * 20, attack: 10 + tier * 3, defense: 4 + tier * 2, gellaReward: 25 + tier * 15, expReward: 20 + tier * 12, monsterId: id);
    }

    /// <summary>Seeds <paramref name="world"/>'s party roster with the 4 retail party members when empty.</summary>
    public void EnsureDefaultParty(Wild3World world)
    {
        if (world.Party.Count > 0) return;
        for (int i = 0; i < PartyNames.Count; i++)
        {
            Wild3PartyMember drifter = world.NewDrifter(PartyNames[i], i);
            drifter.EquippedMediumId = i;
            world.Party.Add(drifter);
        }
    }

    /// <summary>Returns the retail elemental affinity for Guardian Medium <paramref name="mediumId"/> (0..11).</summary>
    public static Wild3Element GuardianElement(int mediumId) => mediumId switch
    {
        0 => Wild3Element.Water,       // Schturdark (Assault Tide 0x10)
        1 => Wild3Element.Fire,        // Moor Gault (Vapor Blast 0x01)
        2 => Wild3Element.Wind,        // Fengalon (Hi-Speed Ripper 0x08)
        3 or 10 or 11 => Wild3Element.Light, // Raftina, Flash (Augoeides 0x40), Chapapanga
        4 or 8 => Wild3Element.Earth,  // Justine, Grudiev (Planet Breaker 0x04)
        6 or 9 => Wild3Element.Dark,   // Luceid (Dark Destruction 0x80), Dan Dairam
        7 => Wild3Element.Ice,         // Lolithia (Ice Medium)
        _ => Wild3Element.None,
    };

    /// <summary>
    /// Maps a <see cref="Wild3ArcanaKind"/> to its retail action record index in <c>SCUS_972.03</c> (<c>0x00468950</c>).
    /// </summary>
    public static int ArcanaActionId(Wild3ArcanaKind kind) => kind switch
    {
        Wild3ArcanaKind.Petrify => 25,
        Wild3ArcanaKind.Shield => 26,
        Wild3ArcanaKind.Protect => 27,
        Wild3ArcanaKind.Slow or Wild3ArcanaKind.Decelerate => 28,
        Wild3ArcanaKind.Pressure => 29,
        Wild3ArcanaKind.Refrigerate => 30,
        Wild3ArcanaKind.Heal => 31,
        Wild3ArcanaKind.Analyze => 32,
        Wild3ArcanaKind.Cremate => 33,
        Wild3ArcanaKind.Devastate => 34,
        Wild3ArcanaKind.Fragile => 35,
        Wild3ArcanaKind.Revive => 36,
        Wild3ArcanaKind.Vortex => 37,
        Wild3ArcanaKind.Inspire => 38,
        Wild3ArcanaKind.Turbulence => 39,
        Wild3ArcanaKind.Quicken => 40,
        Wild3ArcanaKind.FeebleMind => 41,
        Wild3ArcanaKind.Sleep => 42,
        Wild3ArcanaKind.Eraser => 43,
        Wild3ArcanaKind.Grav => 44,
        Wild3ArcanaKind.Spectre => 45,
        Wild3ArcanaKind.Clearance => 46,
        Wild3ArcanaKind.Reflect => 47,
        Wild3ArcanaKind.Valiant => 48,
        Wild3ArcanaKind.Lucky => 49,
        Wild3ArcanaKind.Pickpocket => 50,
        Wild3ArcanaKind.Randomizer => 51,
        Wild3ArcanaKind.Familiar => 52,
        Wild3ArcanaKind.Vanish => 53,
        Wild3ArcanaKind.Replay => 54,
        Wild3ArcanaKind.Escape => 55,
        Wild3ArcanaKind.Reset => 56,
        Wild3ArcanaKind.Weaken => 57,
        Wild3ArcanaKind.CopyAbility => 58,
        Wild3ArcanaKind.StatusLock => 59,
        Wild3ArcanaKind.Requiem => 60,
        Wild3ArcanaKind.Magnarize => 61,
        Wild3ArcanaKind.Synchronizer => 62,
        Wild3ArcanaKind.Distortion => 63,
        Wild3ArcanaKind.Hyper => 64,
        Wild3ArcanaKind.ArcImpulse => 65,
        Wild3ArcanaKind.Attachment => 66,
        Wild3ArcanaKind.Permanence => 67,
        Wild3ArcanaKind.Exploder => 68,
        Wild3ArcanaKind.DarkMatter => 69,
        Wild3ArcanaKind.Lifedrain => 70,
        Wild3ArcanaKind.DarkLuceid => 71,
        Wild3ArcanaKind.Curse => 72,
        _ => -1,
    };

    /// <summary>
    /// Maps a Guardian Medium index (<c>0x002D9D50</c>) to its retail summon action record index (<c>#10..#21</c>) in
    /// <c>SCUS_972.03</c> (<c>0x00468950</c>).
    /// </summary>
    public static int GuardianSummonActionId(int mediumId) => mediumId switch
    {
        0 => 11, // Schturdark -> Assault Tide (Water, pwr 8)
        1 => 12, // Moor Gault -> Vapor Blast (Fire, pwr 8)
        2 => 13, // Fengalon -> Hi-Speed Ripper (Wind, pwr 8)
        3 => 18, // Raftina (Love, table #8) -> Sacred Blood (pwr 8)
        4 => 19, // Justine (Courage, table #9) -> Justine Attack
        5 => 20, // Zephyr (Hope, table #10) -> Phantasmic Heart (pwr 16)
        6 => 21, // Luceid -> Dark Destruction (Dark, pwr 8)
        7 => 14, // Lolithia -> Merciless Queen
        8 => 10, // Gorg / Grudiev -> Planet Breaker (Earth, pwr 8)
        9 => 17, // Nidhogg / Dan Dairam -> System Chronos (pwr 8)
        10 => 15, // Bamulvris / Flash -> Augoeides (Light, pwr 8)
        11 => 16, // Disaster Luck / Chapapanga -> Lucky Shot (pwr 1)
        _ => -1,
    };

    /// <summary>
    /// Maps a <see cref="GuardianNames"/> Medium index (<c>0..11</c>) to its 4 retail Arcana action record IDs in
    /// <c>SCUS_972.03</c> (<c>0x00468950</c>, records <c>#25..#72</c>, matching <c>0x004DDB90</c>).
    /// </summary>
    public static IReadOnlyList<int> ResolveRetailMediumArcanaActionIds(int mediumId)
    {
        int tableIndex = mediumId switch
        {
            8 => 0,  // Gorg / Grudiev (#25..#28: Petrify, Shield, Protect, Decelerate)
            0 => 1,  // Schturdark (#29..#32: Pressure, Refrigerate, Heal, Analyze)
            1 => 2,  // Moor Gault (#33..#36: Cremate, Devastate, Fragile, Revive)
            2 => 3,  // Fengalon (#37..#40: Vortex, Inspire, Turbulence, Quicken)
            7 => 4,  // Lolithia (#41..#44: Feeble Mind, Sleep, Eraser, Grav)
            10 => 5, // Bamulvris / Flash (#45..#48: Spectre, Clearance, Reflect, Valiant)
            11 => 6, // Disaster Luck / Chapapanga (#49..#52: Hox Pox, Pickpocket, Randomizer, Familiar)
            9 => 7,  // Nidhogg / Dan Dairam (#53..#56: Vanish, Replay, Escape, Reset)
            3 => 8,  // Raftina (Love, #57..#60: Weaken, Copy Ability, Status Lock, Requiem)
            4 => 9,  // Justine (Courage, #61..#64: Magnarize, Synchronizer, Distortion, Hyper)
            5 => 10, // Zephyr (Hope, #65..#68: Arc Impulse, Attachment, Permanence, Exploder)
            6 => 11, // Luceid (#69..#72: Dark Matter, Lifedrain, Dark Luceid, Curse)
            _ => -1,
        };
        if (tableIndex < 0) return [];
        int first = 25 + tableIndex * 4;
        return [first, first + 1, first + 2, first + 3];
    }


    /// <summary>
    /// Returns the exact 4 retail Arcana spells unlocked by Guardian Medium <paramref name="mediumId"/> (0..11),
    /// matching <c>SCUS_972.03 0x004DDB90</c> and <c>0x00468950</c> (<c>#25..#72</c>) 1-to-1 across all 48 Arcana.
    /// </summary>
    public static IReadOnlyList<Wild3ArcanaSpell> ResolveMediumArcana(int mediumId) => mediumId switch
    {
        // 0: Schturdark (#29..#32)
        0 =>
        [
            new(Wild3ArcanaKind.Pressure, "Pressure", 10, Wild3Element.Water, false),
            new(Wild3ArcanaKind.Refrigerate, "Refrigerate", 10, Wild3Element.Ice, false),
            new(Wild3ArcanaKind.Heal, "Heal", 12, Wild3Element.None, true),
            new(Wild3ArcanaKind.Analyze, "Analyze", 4, Wild3Element.None, false),
        ],
        // 1: Moor Gault (#33..#36)
        1 =>
        [
            new(Wild3ArcanaKind.Cremate, "Cremate", 10, Wild3Element.Fire, false),
            new(Wild3ArcanaKind.Devastate, "Devastate", 20, Wild3Element.None, false),
            new(Wild3ArcanaKind.Fragile, "Fragile", 6, Wild3Element.None, false),
            new(Wild3ArcanaKind.Revive, "Revive", 8, Wild3Element.None, true),
        ],
        // 2: Fengalon (#37..#40)
        2 =>
        [
            new(Wild3ArcanaKind.Vortex, "Vortex", 10, Wild3Element.Wind, false),
            new(Wild3ArcanaKind.Inspire, "Inspire", 10, Wild3Element.Thunder, false),
            new(Wild3ArcanaKind.Turbulence, "Turbulence", 12, Wild3Element.None, true),
            new(Wild3ArcanaKind.Quicken, "Quicken", 8, Wild3Element.None, true),
        ],
        // 3: Raftina (Love, #57..#60)
        3 =>
        [
            new(Wild3ArcanaKind.Weaken, "Weaken", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.CopyAbility, "Copy Ability", 64, Wild3Element.None, false),
            new(Wild3ArcanaKind.StatusLock, "Status Lock", 38, Wild3Element.None, true),
            new(Wild3ArcanaKind.Requiem, "Requiem", 24, Wild3Element.None, false),
        ],
        // 4: Justine (Courage, #61..#64)
        4 =>
        [
            new(Wild3ArcanaKind.Magnarize, "Magnarize", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.Synchronizer, "Synchronizer", 48, Wild3Element.None, false),
            new(Wild3ArcanaKind.Distortion, "Distortion", 24, Wild3Element.None, true),
            new(Wild3ArcanaKind.Hyper, "Hyper", 48, Wild3Element.None, true),
        ],
        // 5: Zephyr (Hope, #65..#68)
        5 =>
        [
            new(Wild3ArcanaKind.ArcImpulse, "Arc Impulse", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.Attachment, "Attachment", 24, Wild3Element.None, true),
            new(Wild3ArcanaKind.Permanence, "Permanence", 48, Wild3Element.None, true),
            new(Wild3ArcanaKind.Exploder, "Exploder", 64, Wild3Element.None, false),
        ],
        // 6: Luceid (#69..#72)
        6 =>
        [
            new(Wild3ArcanaKind.DarkMatter, "Dark Matter", 10, Wild3Element.Dark, false),
            new(Wild3ArcanaKind.Lifedrain, "Lifedrain", 16, Wild3Element.None, false),
            new(Wild3ArcanaKind.DarkLuceid, "Dark Luceid", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.Curse, "Curse", 48, Wild3Element.None, false),
        ],
        // 7: Lolithia (#41..#44)
        7 =>
        [
            new(Wild3ArcanaKind.FeebleMind, "Feeble Mind", 16, Wild3Element.None, false),
            new(Wild3ArcanaKind.Sleep, "Sleep", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.Eraser, "Eraser", 24, Wild3Element.None, false),
            new(Wild3ArcanaKind.Grav, "Grav", 16, Wild3Element.None, false),
        ],
        // 8: Gorg / Grudiev (#25..#28)
        8 =>
        [
            new(Wild3ArcanaKind.Petrify, "Petrify", 10, Wild3Element.Earth, false),
            new(Wild3ArcanaKind.Shield, "Shield", 8, Wild3Element.None, true),
            new(Wild3ArcanaKind.Protect, "Protect", 8, Wild3Element.None, true),
            new(Wild3ArcanaKind.Decelerate, "Decelerate", 8, Wild3Element.None, false, TargetsAllEnemies: true),
        ],
        // 9: Nidhogg / Dan Dairam (#53..#56)
        9 =>
        [
            new(Wild3ArcanaKind.Vanish, "Vanish", 48, Wild3Element.None, false),
            new(Wild3ArcanaKind.Replay, "Replay", 100, Wild3Element.None, true),
            new(Wild3ArcanaKind.Escape, "Escape", 5, Wild3Element.None, true),
            new(Wild3ArcanaKind.Reset, "Reset", 100, Wild3Element.None, false),
        ],
        // 10: Bamulvris / Flash (#45..#48)
        10 =>
        [
            new(Wild3ArcanaKind.Spectre, "Spectre", 10, Wild3Element.Light, false),
            new(Wild3ArcanaKind.Clearance, "Clearance", 32, Wild3Element.None, true),
            new(Wild3ArcanaKind.Reflect, "Reflect", 36, Wild3Element.None, true),
            new(Wild3ArcanaKind.Valiant, "Valiant", 24, Wild3Element.None, true),
        ],
        // 11: Disaster Luck / Chapapanga (#49..#52)
        11 =>
        [
            new(Wild3ArcanaKind.Lucky, "Hox Pox", 18, Wild3Element.None, true),
            new(Wild3ArcanaKind.Pickpocket, "Pickpocket", 32, Wild3Element.None, false),
            new(Wild3ArcanaKind.Randomizer, "Randomizer", 6, Wild3Element.None, false),
            new(Wild3ArcanaKind.Familiar, "Familiar", 64, Wild3Element.None, false),
        ],
        _ => [],
    };

    /// <summary>Returns the deduplicated Arcana spell list unlocked by all 3 Guardian Medium slots equipped on <paramref name="member"/>, applying any custom Arcana names from <paramref name="world"/>.</summary>
    public static IReadOnlyList<Wild3ArcanaSpell> ResolveMemberArcana(Wild3PartyMember member, Wild3World? world = null)
    {
        var spells = new List<Wild3ArcanaSpell>();
        var seen = new HashSet<Wild3ArcanaKind>();
        for (int slot = 0; slot < 3; slot++)
        {
            int mediumId = member.GetMediumSlot(slot);
            if (mediumId < 0) continue;
            foreach (Wild3ArcanaSpell spell in ResolveMediumArcana(mediumId))
            {
                if (!seen.Add(spell.Kind)) continue;
                string displayName = world is not null ? world.ResolveArcanaDisplayName(spell.Kind, spell.Name) : spell.Name;
                spells.Add(displayName == spell.Name ? spell : spell with { Name = displayName });
            }
        }
        return spells;
    }

    private static IReadOnlyList<string> ReadContiguousNullTerminated(byte[] elf, uint virtualAddress, int count)
    {
        int at = FileOffset(virtualAddress);
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            if (at < 0 || at >= elf.Length) { result[i] = ""; continue; }
            int end = at;
            while (end < elf.Length && elf[end] != 0) end++;
            result[i] = Encoding.Latin1.GetString(elf, at, end - at).Trim();
            at = end + 1;
        }
        return result;
    }

    private static IReadOnlyList<string> ReadFixedStrideStrings(byte[] elf, uint virtualAddress, int count, int stride)
    {
        int start = FileOffset(virtualAddress);
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            int off = start + i * stride;
            result[i] = ReadNullTerminated(elf, off, stride);
        }
        return result;
    }

    private static IReadOnlyList<string> ReadPointerStringTable(byte[] elf, uint tableVirtualAddress, int count)
    {
        int tableOff = FileOffset(tableVirtualAddress);
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(elf.AsSpan(tableOff + i * 4, 4));
            int off = FileOffset(ptr);
            result[i] = off >= 0 && off < elf.Length ? ReadNullTerminated(elf, off, 256) : "";
        }
        return result;
    }

    private static string ReadNullTerminated(byte[] elf, int offset, int maxLen)
    {
        int end = offset;
        int limit = Math.Min(elf.Length, offset + maxLen);
        bool hasHigh = false;
        while (end < limit && elf[end] != 0)
        {
            if (elf[end] >= 0x80) hasHigh = true;
            end++;
        }
        if (!hasHigh)
            return Encoding.Latin1.GetString(elf, offset, end - offset).Trim();
        var sb = new StringBuilder(end - offset);
        for (int i = offset; i < end; i++)
        {
            byte b = elf[i];
            if (b < 0x80) { sb.Append((char)b); continue; }
            if (i + 1 < end && ((b >= 0x81 && b <= 0x9F) || (b >= 0xE0 && b <= 0xFC)))
            {
                byte c = elf[++i];
                sb.Append(DecodeShiftJisPair(b, c));
                continue;
            }
            sb.Append((char)b);
        }
        return sb.ToString().Trim();
    }

    private static char DecodeShiftJisPair(byte b1, byte b2)
    {
        if (b1 == 0x81)
        {
            return b2 switch
            {
                0x40 => ' ',
                0x45 => '・', // ・
                0x51 => '＿', // ＿
                0x55 => 'ゞ', // ゞ
                0x69 => '（', // （
                0x6A => '）', // ）
                0x83 => '＜', // ＜
                0x84 => '＞', // ＞
                0x97 => '＠', // ＠
                0xA0 => '□', // □
                0xA4 => '▽', // ▽
                _ => '?',
            };
        }
        if (b1 == 0x82)
        {
            if (b2 >= 0x4F && b2 <= 0x58) return (char)('０' + (b2 - 0x4F));
            if (b2 >= 0x60 && b2 <= 0x79) return (char)('Ａ' + (b2 - 0x60));
            if (b2 >= 0x81 && b2 <= 0x9A) return (char)('ａ' + (b2 - 0x81));
            if (b2 >= 0x9F && b2 <= 0xF1) return (char)('ぁ' + (b2 - 0x9F));
        }
        if (b1 == 0x83)
        {
            if (b2 >= 0x40 && b2 <= 0x7E) return (char)('ァ' + (b2 - 0x40));
            if (b2 >= 0x80 && b2 <= 0x96) return (char)('ム' + (b2 - 0x80));
        }
        return '?';
    }

    private static int FileOffset(uint virtualAddress) =>
        (int)(virtualAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
}
