// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3;

/// <summary>
/// One stage's event data off the disc: the stage's own program, the stage's own colour table and the stage's own
/// records.
/// <para>
/// The disc's event data file holds several of these, one after another, each beginning with its own header. Every
/// address inside an image is written against the address the first image is loaded at, 0x00700000, so an address
/// names the same place in every image and the image's own place in the file is added to reach it.
/// </para>
/// <para>
/// The image's own table of addresses names its program: the program is the run of 256 four-byte slots that sits at
/// the address the table's first word gives, and a slot is a record of an opcode, the two operand bytes the opcode
/// takes, and the byte 0x7F that ends the record. The colour table is the console's own 256 colours, four bytes each,
/// at the address the table's second word names. The records are the stage's own messages and the data they hold; the
/// image's first table names them and its third names where they end.
/// </para>
/// <para>
/// Two of the disc's images hold no program at all: the attract stage's own image holds the names of its stages
/// where the program of the other images sits. An image holds a program when the slot at the address its own table
/// names is a record or an empty slot; the two images that hold none have nothing there that is.
/// </para>
/// <para>
/// The opcode byte and the operand bytes are both indexes into the image's own table of things. The world map's own
/// image shows it plainest: the twenty opcodes of the world's program name twenty of the world's own things, and the
/// world's words are the words of those things. The other images' tables hold their own things in their own order,
/// and their tables do not always reach as far as the opcodes their programs use, so an opcode is not always the
/// number of a thing.
/// </para>
/// <para>
/// The image also holds the headers of the scripts it serves: the blocks that open with the four bytes "SShd". The
/// disc holds 133 of them over its seventy-eight images, and every one of them gives the same two numbers, 128 and 258.
/// </para>
/// </summary>
/// <summary>
/// One 32-byte actor or prop definition from a stage event image's <c>Header[1]</c> table. Definition n names event
/// entry n at +0xC; the field reads two words of flags beside it when the player meets the object (0x177da0):
/// <see cref="ContactFlags"/> (+0x12) and <see cref="EventFlags"/> (+0x14).
/// </summary>
public readonly record struct Wild3StageActorDef(
    int ActorId,
    short ModelSlot,
    short Flags,
    short SubFlags,
    short ContactFlags = 0,
    short EventFlags = 0,
    short Flag0 = -1,
    short Flag1 = -1,
    short ChestPayload = 0,
    short DynamicTexSlot = -1,
    short BehaviorId = 0,
    short TransitionFlags = 0,
    short DetectorAltFlag = 0)
{
    /// <summary>The object's event starts as soon as the player touches it (+0x14 bit 0), as a door's does.</summary>
    public bool StartsOnContact => (EventFlags & 1) != 0;

    /// <summary>Projectile/hit Field Tool trigger (<c>SCUS_972.03 0x0022FB04..0x002304A4</c>: <c>+0x12 &amp; 0x8000 == 0</c> and <c>+0x14 &amp; 0x0002 != 0</c>).</summary>
    public bool ReactsToProjectileTool => (ContactFlags & 0x8000) == 0 && (EventFlags & 0x0002) != 0;

    /// <summary>Thrown crate/object impact trigger (<c>SCUS_972.03 0x00230C38..0x00230D58</c>: <c>+0x12 &amp; 0x8001 == 0</c> and <c>+0x14 &amp; 0x0002 != 0</c>).</summary>
    public bool ReactsToThrownObject => (ContactFlags & 0x8001) == 0 && (EventFlags & 0x0002) != 0;

    /// <summary>Key Item / Duplicator trigger (<c>+0x14</c> bit 2, <c>SCUS_972.03 0x2255E0</c>: Duplicator #26, Name Tag #35, Ark Scepter #128).</summary>
    public bool AcceptsKeyItem => (EventFlags & 0x0004) != 0;

    /// <summary>Clive Bomb blast trigger (<c>SCUS_972.03 0x002306C8..0x002309D8</c>: <c>+0x12 &amp; 0x8000 == 0</c>, <c>+0x14 &amp; 0x0008 != 0</c>, and <c>+0x14 &amp; 0x0002 != 0</c>).</summary>
    public bool ReactsToBomb => (ContactFlags & 0x8000) == 0 && (EventFlags & 0x0008) != 0 && ReactsToProjectileTool;

    /// <summary>Grappling Hook anchor post zip trigger (<c>+0x14</c> bit 4, <c>SCUS_972.03 0x00230344..0x0023036C</c>, requires <c>+0x12 &amp; 0x8000 == 0</c> &amp; <c>+0x14 &amp; 0x0002</c>).</summary>
    public bool ReactsToGrapplePost => ReactsToProjectileTool && (EventFlags & 0x0010) != 0;

    /// <summary>Changecrest gem/crystal transform trigger (<c>SCUS_972.03 0x0022FB04..0x00230018</c>: <c>+0x12 &amp; 0x8000 == 0</c> and <c>+0x14 &amp; 0x0020 != 0</c>).</summary>
    public bool ReactsToChangeCrest => (ContactFlags & 0x8000) == 0 && (EventFlags & 0x0020) != 0;

    /// <summary>Mighty Gloves push/lift/carry trigger (<c>SCUS_972.03 0x001389E8..0x00138AAC</c>: <c>+0x14 &amp; 0x0180 != 0</c> or <c>+0x12 &amp; 0x0010 != 0</c>).</summary>
    public bool ReactsToMightyGloves => (EventFlags & 0x0180) != 0 || (ContactFlags & 0x0010) != 0;

    /// <summary>Steady Doll remote interaction trigger (<c>SCUS_972.03 0x00177E40..0x00177E6C</c>: <c>+0x14 &amp; 0x0200 != 0</c> or <c>+0x12 &amp; 0x0022 != 0</c>).</summary>
    public bool ReactsToSteadyDoll => (EventFlags & 0x0200) != 0 || (ContactFlags & 0x0022) != 0;

    /// <summary>Kramer Dolls sonic-wave trigger (<c>+0x14</c> bit 10, <c>SCUS_972.03 0x138158</c>).</summary>
    public bool ReactsToKramerDolls => (EventFlags & 0x0400) != 0;

    /// <summary>Radical Sneakers dash-ram trigger (<c>+0x14</c> bit 12, <c>SCUS_972.03 0x138960</c>).</summary>
    public bool ReactsToRadicalSneakers => (EventFlags & 0x1000) != 0;

    /// <summary>True when retail Field Tool ID <paramref name="retailToolId"/> (<c>0..11</c> or <c>100</c> thrown crate) matches this actor's <c>+0x12/+0x14</c> retail mask (<c>SCUS_972.03 0x00138828..0x00138BC0</c>, <c>0x0022FA70..0x00230D90</c>).</summary>
    public bool MatchesRetailTool(int retailToolId) => retailToolId switch
    {
        0 or 3 or 8 or 9 => ReactsToProjectileTool,
        1 => false, // Galecrest (#1, 0x00134260..0x00134470) is a wind-glide cloak; never fires V[125]=1 / EventFlags & 0x0002.
        2 => ReactsToChangeCrest,
        4 => IsRetailDetectorTarget,
        5 => ReactsToRadicalSneakers,
        6 => ReactsToBomb,
        7 => ReactsToMightyGloves, // Mighty Gloves (#7, 0x001389E8..0x00138AAC) checks +0x14 & 0x0180 or +0x12 & 0x0010 ONLY.
        10 => ReactsToSteadyDoll,
        11 => ReactsToKramerDolls,
        100 => ReactsToThrownObject,
        _ => false,
    };

    /// <summary>
    /// True when a retail projectile Field Tool (<c>0</c>=Tindercrest <c>0x0022FED8..0x0022FEF0</c>,
    /// <c>3</c>=Boomerang <c>0x002301EC..0x00230204</c>, <c>9</c>=Freeze Ray <c>0x002304F4..0x0023050C</c>)
    /// passes through this actor without stopping, allowing it to strike additional targets along its path.
    /// </summary>
    public bool PassesThroughProjectileTool(int retailToolId) => retailToolId switch
    {
        0 or 9 => (ContactFlags & 0x0001) != 0 || (EventFlags & 0x8000) != 0,
        3 => (ContactFlags & 0x0001) != 0 || (EventFlags & 0x4000) != 0,
        _ => false,
    };

    /// <summary>
    /// Whether a button-started point must pass retail's facing test (0x177DA0 -> 0x177BC0): points whose +0x12
    /// (<see cref="ContactFlags"/>) has bit 0 or 0x2000 start at once; the rest require the player's forward ray to
    /// meet the point's box.
    /// </summary>
    public bool RequiresFacing => !StartsOnContact && (ContactFlags & 0x2001) == 0;

    /// <summary>True when this entry represents a rigged NPC character (<c>0xC000</c>).</summary>
    public bool IsCharacter => Flags == -16384;

    /// <summary>
    /// True when this entry is one of the slice's pool models (bit 15 without bit 14): room 7's doors, plank and candle
    /// stand, among them entry 51's 0xA012 beside entry 57's 0x8000 at the same place.
    /// </summary>
    public bool IsStageModel => (Flags & 0xC000) == 0x8000;

    /// <summary>
    /// True when this actor is a retail treasure chest or overworld pickup (<c>SCUS_972.03 0x0017845C..0x00178474</c>:
    /// <c>ContactFlags &amp; 0x0020</c> or <c>Flags &amp; 0x0080</c>), carrying item/Gella loot in <see cref="ChestPayload"/>.
    /// </summary>
    public bool IsChest => (ContactFlags & 0x0020) != 0 || (Flags & 0x0080) != 0;

    /// <summary>
    /// True when Jet's Radar / Detector (<c>SCUS_972.03 0x001350F0..0x0013517C</c>) detects this actor:
    /// either a chest (<c>ContactFlags +0x12 &amp; 0x20</c>) or a liftable/hidden-item object (<c>EventFlags +0x14 &amp; 0x40</c>).
    /// </summary>
    public bool IsRetailDetectorTarget => (ContactFlags & 0x0020) != 0 || (EventFlags & 0x0040) != 0;

    /// <summary>
    /// Resolves the retail collected/opened flag checked by Jet's Detector (<c>SCUS_972.03 0x00135198..0x001351D4</c>):
    /// uses <see cref="DetectorAltFlag"/> (<c>+0x0E</c>) when non-zero and <c>ContactFlags &amp; 0x10</c> is set, otherwise <see cref="Flag1"/> (<c>+0x02</c>).
    /// </summary>
    public int ResolveRetailDetectorFlag() =>
        DetectorAltFlag != 0 && (ContactFlags & 0x0010) != 0 ? DetectorAltFlag : Flag1;

    /// <summary>Retail item ID (<c>0..255</c>) inside this chest when <see cref="ChestPayload"/> is non-negative, else <c>-1</c>.</summary>
    public int ChestItemId => ChestPayload >= 0 ? (ChestPayload & 0xFF) : -1;

    /// <summary>Retail item stack count inside this chest (<c>1</c> when high byte is 0, else <c>ChestPayload &gt;&gt; 8</c>).</summary>
    public int ChestItemCount => ChestPayload >= 0 ? Math.Max(1, ChestPayload >> 8) : 0;

    /// <summary>Retail Gella amount inside this chest when <see cref="ChestPayload"/> is less than <c>-1</c>, else <c>0</c>.</summary>
    public int ChestGella => ChestPayload < -1 ? -ChestPayload : 0;

    /// <summary>True when this Overworld actor carries <c>SCUS_972.03</c> <c>+0x16</c> bit <c>0x0800</c> (<c>#36 Sonar Kit</c> / <c>Square</c> Radar detectable, <c>0x0025F024</c>/<c>0x0023129C</c>).</summary>
    public bool IsSonarDetectable => (Flags & 0x0800) != 0;

    /// <summary>True when this Overworld Sonar actor draws the Yellow/Gold special/treasure blip (<c>+0x16 &amp; 0x0100</c>, <c>0x0025F16C..0x0025F1B8</c>) rather than Cyan.</summary>
    public bool IsSonarMajorBlip => (Flags & 0x0100) != 0;

    /// <summary>True when this Overworld actor is a hidden field/overworld chest (<c>+0x16 &amp; 0x0080</c>, <c>0x0025F048</c>/<c>0x002312C0</c>).</summary>
    public bool IsOverworldHiddenChest => (Flags & 0x0080) != 0;

    /// <summary>Retail Overworld prerequisite flag (<c>+0x10</c>) for non-chest Sonar/Radar actors (<c>0x0025F07C</c>/<c>0x002312F4</c>).</summary>
    public int OverworldPrerequisiteFlag => ChestPayload;

    /// <summary>True when this Overworld actor reacts to Lombardia's homing Dragon Cannon shot (<c>SCUS_972.03 0x001ECB2C..0x001ECB34</c>: <c>TransitionFlags (+0x18) &amp; 0x0001 != 0</c>, covering Actor 50, Telepath Towers 185..194, and Actor 196).</summary>
    public bool ReactsToLombardiaShot => (TransitionFlags & 0x0001) != 0;

    /// <summary>True when this field actor is a liftable crate, barrel, or boulder (<c>SCUS_972.03 0x001307CC / 0x001783DC</c>: <c>ContactFlags (+0x12) &amp; 0x0010 != 0</c>).</summary>
    public bool IsLiftableCrate => (ContactFlags & 0x0010) != 0;

    /// <summary>
    /// Resolves the retail crate lift weight class (<c>SCUS_972.03 0x00130A58..0x00130AE8</c> + <c>0x001C4CF4..0x001C4CF8</c>):
    /// <c>0</c> (light) when <paramref name="halfX"/> &lt; 30; <c>1</c> (medium) when <paramref name="halfX"/> &gt;= 30 with
    /// <see cref="ModelSlot"/> != 206 and <c>EventFlags &amp; 0x0008 != 0</c>; <c>2</c> (heavy, requires Mighty Gloves #7 and
    /// plays SFX <c>0x403D</c>) when <paramref name="halfX"/> &gt;= 30 and (<see cref="ModelSlot"/> == 206 or <c>EventFlags &amp; 0x0008 == 0</c>).
    /// </summary>
    public int ResolveRetailCrateWeightClass(short halfX)
    {
        if (Math.Abs((int)halfX) < 30) return 0;
        if (ModelSlot == 206 || (EventFlags & 0x0008) == 0) return 2;
        return 1;
    }

    /// <summary>True when lifting this crate requires Clive's Mighty Gloves (<c>retailToolId == 7</c>, <c>SCUS_972.03 0x00130A9C..0x00130AE0</c>).</summary>
    public bool RequiresMightyGlovesToLift(short halfX) => ResolveRetailCrateWeightClass(halfX) == 2;

    /// <summary>True when the player can still run/dash while carrying this crate (<c>SCUS_972.03 0x001311B4..0x001311C4</c>: Heavy weight class 2 zeroes dash).</summary>
    public bool AllowsDashWhileCarrying(short halfX) => ResolveRetailCrateWeightClass(halfX) != 2;

    /// <summary>
    /// Snaps a placed medium/heavy crate coordinate to the retail 35-unit PS2 grid
    /// (<c>SCUS_972.03 0x00131C80..0x00131D20</c>: <c>(int)floor((pos + 17.5f) / 35) * 35</c>).
    /// </summary>
    public static short SnapRetailCrateCoordinate(float ps2Coord)
    {
        int q = (int)MathF.Floor((ps2Coord + 17.5f) / 35f);
        return (short)Math.Clamp(q * 35, short.MinValue, short.MaxValue);
    }

    /// <summary>True when this stage actor is a collectible dungeon Field Gem (<c>SCUS_972.03 0x0022FBF0..0x0022FC04</c>: <see cref="ModelSlot"/> <c>200..205</c>).</summary>
    public bool IsRetailFieldGem => ModelSlot is >= 200 and <= 205;

    /// <summary>True when this stage actor builds a dynamic <c>0x4000</c> pit-fall quad (<c>SCUS_972.03 0x001D8D60</c>: <c>ContactFlags &amp; 0x0800 != 0</c>).</summary>
    public bool IsRetailPitFallActor => (ContactFlags & 0x0800) != 0;

    /// <summary>True when this stage actor builds a dynamic <c>0x2000</c> water/quicksand sink quad (<c>SCUS_972.03 0x001D8D68</c>: <c>ContactFlags &amp; 0x0400 != 0</c>).</summary>
    public bool IsRetailWaterSinkActor => (ContactFlags & 0x0400) != 0;

    /// <summary>True when this stage actor builds a dynamic <c>0x0800</c> walkable platform top (<c>SCUS_972.03 0x001D8D34</c>: <c>EventFlags &amp; 0x8000 != 0</c>).</summary>
    public bool IsRetailWalkablePlatformActor => (EventFlags & unchecked((short)0x8000)) != 0;

    /// <summary>
    /// Retail Secret Garden growth ticks triggered upon interacting with this actor (<c>SCUS_972.03 0x001781E4..0x0017821C</c>):
    /// <c>0</c> when <c>TransitionFlags (+0x18) &amp; 0x02 == 0</c>, <c>+1</c> when <c>SubFlags (+0x1A) == 0</c>, and <c>+10</c> when <c>SubFlags != 0</c>.
    /// </summary>
    public int RetailGardenInteractionTicks => (TransitionFlags & 0x0002) == 0 ? 0 : (SubFlags != 0 ? 10 : 1);

    /// <summary>
    /// Evaluates retail stage actor visibility, chest opened state, and alternate pose/box overrides
    /// (<c>SCUS_972.03 0x001C49C0..0x001C4DD8</c>) from <see cref="Flag0"/>, <see cref="Flag1"/>,
    /// <see cref="ContactFlags"/> (<c>+0x12</c>), and <see cref="Flags"/> (<c>+0x16</c>).
    /// </summary>
    public Wild3ResolvedStageActorState ResolveRetailActorState(Wild3EventPoint point, Func<int, int> getFlag)
    {
        bool visible = true;
        bool chestOpened = false;
        short x = point.X, y = point.Y, z = point.Z;
        short rx = point.RotX, ry = point.Heading, rz = point.RotZ;
        short hx = point.HalfX, hy = point.Height, hz = point.HalfZ;
        bool handled = false;

        if ((ContactFlags & 0x0040) != 0)
        {
            handled = true;
        }
        else if ((ContactFlags & 0x0020) != 0)
        {
            if (Flag1 >= 0 && getFlag(Flag1) != 0)
                chestOpened = true;
            else if (Flag0 >= 0 && getFlag(Flag0) == 0)
                visible = false;
            handled = true;
        }
        else
        {
            if ((Flags & 0x0008) != 0)
            {
                if (Flag0 < 0 || getFlag(Flag0) != 0)
                {
                    x = point.AltX; y = point.AltY; z = point.AltZ;
                    rx = point.AltRotX; ry = point.AltRotY; rz = point.AltRotZ;
                }
                handled = true;
            }
            else if ((Flags & 0x0001) != 0)
            {
                if (Flag0 < 0 || getFlag(Flag0) != 0)
                {
                    x = point.AltX; y = point.AltY; z = point.AltZ;
                }
                handled = true;
            }
            else if ((Flags & 0x0002) != 0)
            {
                if (Flag0 < 0 || getFlag(Flag0) != 0)
                {
                    rx = point.AltX; ry = point.AltY; rz = point.AltZ;
                }
                handled = true;
            }

            if ((Flags & 0x0004) != 0)
            {
                if (Flag0 < 0 || getFlag(Flag0) != 0)
                {
                    hx = point.AltRotX; hy = point.AltRotY; hz = point.AltRotZ;
                }
                handled = true;
            }

            if (!handled && (Flags & 0x0010) != 0)
            {
                if (Flag0 >= 0 && getFlag(Flag0) == 0)
                    visible = false;
                handled = true;
            }
        }

        if (!handled)
        {
            if (Flag0 >= 0 && getFlag(Flag0) == 0) visible = false;
            if (Flag1 >= 0 && getFlag(Flag1) != 0) visible = false;
        }

        return new Wild3ResolvedStageActorState(visible, chestOpened, x, y, z, rx, ry, rz, hx, hy, hz);
    }

    /// <summary>
    /// Resolves the topmost liftable crate stacked on <paramref name="basePoint"/> per <c>SCUS_972.03 0x001306D0..0x0013085C</c>:
    /// recursively walks visible <c>ContactFlags &amp; 0x0010</c> crates with <c>dy &lt; -65</c> (PS2 Y-down) and 3D distance &lt;= <c>70.5</c>.
    /// </summary>
    public static Wild3EventPoint ResolveRetailCrateStackTop(
        Wild3EventPoint basePoint,
        IReadOnlyList<Wild3EventPoint> points,
        IReadOnlyList<Wild3StageActorDef> defs,
        Func<int, int> getFlag,
        int maxDepth = 8)
    {
        Wild3EventPoint current = basePoint;
        for (int depth = 0; depth < maxDepth; depth++)
        {
            bool foundAbove = false;
            for (int i = 0; i < points.Count; i++)
            {
                Wild3EventPoint cand = points[i];
                if (cand.Entry == current.Entry || cand.Entry < 0 || cand.Entry >= defs.Count) continue;
                Wild3StageActorDef cDef = defs[cand.Entry];
                if (!cDef.IsLiftableCrate || (cDef.ContactFlags & 0x8000) != 0) continue;
                Wild3ResolvedStageActorState st = cDef.ResolveRetailActorState(cand, getFlag);
                if (!st.Visible) continue;
                float dx = st.X - current.X;
                float dy = st.Y - current.Y;
                float dz = st.Z - current.Z;
                if (dy < -65f && (dx * dx + dy * dy + dz * dz) <= 70.5f * 70.5f)
                {
                    current = cand with { X = st.X, Y = st.Y, Z = st.Z, HalfX = st.HalfX, Height = st.Height, HalfZ = st.HalfZ };
                    foundAbove = true;
                    break;
                }
            }
            if (!foundAbove) break;
        }
        return current;
    }

    /// <summary>
    /// Retail Field Gem crate/chest obstruction check (<c>SCUS_972.03 0x0022F980..0x0022FA60</c>): returns <c>true</c>
    /// when another active actor with <c>ContactFlags &amp; 0x0012 != 0</c> (liftable crate or chest/switch) sits within
    /// <c>35.0f</c> (<c>distSq &lt; 1225.0f</c>) of <paramref name="gemPoint"/>.
    /// </summary>
    public static bool IsRetailFieldGemBlockedByActor(
        Wild3EventPoint gemPoint,
        IReadOnlyList<Wild3EventPoint> points,
        IReadOnlyList<Wild3StageActorDef> defs,
        Func<int, int> getFlag)
    {
        for (int i = 0; i < points.Count; i++)
        {
            Wild3EventPoint cand = points[i];
            if (cand.Entry == gemPoint.Entry || cand.Entry < 0 || cand.Entry >= defs.Count) continue;
            Wild3StageActorDef cDef = defs[cand.Entry];
            if ((cDef.ContactFlags & 0x8000) != 0 || (cDef.ContactFlags & 0x0012) == 0) continue;
            Wild3ResolvedStageActorState st = cDef.ResolveRetailActorState(cand, getFlag);
            if (!st.Visible) continue;
            float dx = st.X - gemPoint.X;
            float dy = st.Y - gemPoint.Y;
            float dz = st.Z - gemPoint.Z;
            if (dx * dx + dy * dy + dz * dz < 1225f) return true;
        }
        return false;
    }

    /// <summary>
    /// Retail thrown-crate actor overlap scan (<c>SCUS_972.03 0x00230B50..0x00230D94</c>): finds every active non-self
    /// <see cref="ReactsToThrownObject"/> actor (<c>ContactFlags &amp; 0x8001 == 0</c>, <c>EventFlags &amp; 0x0002 != 0</c>)
    /// whose collision box overlaps <paramref name="thrownPoint"/> (dispatching <c>V[125] = 100</c> / <c>Flag[2003]</c>).
    /// </summary>
    public static List<Wild3EventPoint> FindRetailThrownCrateHits(
        Wild3EventPoint thrownPoint,
        IReadOnlyList<Wild3EventPoint> points,
        IReadOnlyList<Wild3StageActorDef> defs,
        Func<int, int> getFlag)
    {
        var hits = new List<Wild3EventPoint>();
        float thx = Math.Abs(thrownPoint.HalfX);
        float thz = Math.Abs(thrownPoint.HalfZ);
        for (int i = 0; i < points.Count; i++)
        {
            Wild3EventPoint cand = points[i];
            if (cand.Entry == thrownPoint.Entry || cand.Entry < 0 || cand.Entry >= defs.Count) continue;
            Wild3StageActorDef cDef = defs[cand.Entry];
            if (!cDef.ReactsToThrownObject) continue;
            Wild3ResolvedStageActorState st = cDef.ResolveRetailActorState(cand, getFlag);
            if (!st.Visible) continue;
            if (Math.Abs(st.X - thrownPoint.X) <= thx + Math.Abs(st.HalfX)
                && Math.Abs(st.Z - thrownPoint.Z) <= thz + Math.Abs(st.HalfZ))
                hits.Add(cand with { X = st.X, Y = st.Y, Z = st.Z, HalfX = st.HalfX, Height = st.Height, HalfZ = st.HalfZ });
        }
        return hits;
    }
}

/// <summary>Resolved stage actor visibility, chest opened state, position, rotation, and collision box from <c>SCUS_972.03 0x001C49C0..0x001C4DD8</c>.</summary>
public readonly record struct Wild3ResolvedStageActorState(
    bool Visible,
    bool ChestOpened,
    short X, short Y, short Z,
    short RotX, short RotY, short RotZ,
    short HalfX, short Height, short HalfZ);

public sealed class Wild3EventImage
{
    /// <summary>The address every image's addresses are written against.</summary>
    public const uint AddressBase = 0x00700000;

    /// <summary>How many words an image's header holds.</summary>
    public const int HeaderWords = 9;

    /// <summary>How many words an image's table of addresses holds.</summary>
    public const int TableWords = 7;

    /// <summary>Where the header sits in the image.</summary>
    public const int HeaderOffset = 0x00;

    /// <summary>Where the table of addresses sits in the image.</summary>
    public const int TableOffset = 0x24;

    /// <summary>How many bytes the program's slot takes: 256 slots of four bytes.</summary>
    public const int ProgramBytes = 0x400;

    /// <summary>How many colours the console's colour table holds.</summary>
    public const int PaletteCount = 256;

    /// <summary>How many bytes a colour takes.</summary>
    public const int ColourBytes = 4;

    /// <summary>The byte that opens a list of the disc's own numbers.</summary>
    public const byte ListBegin = 0x13;

    /// <summary>The byte that follows the byte that opens a list of the disc's own numbers.</summary>
    public const byte ListMark = 0x12;

    /// <summary>The byte that marks one number of a list of the disc's own numbers.</summary>
    public const byte NumberMark = 0x10;

    /// <summary>The byte of the kind of a record that carries a whole address.</summary>
    public const byte PointerTag = 0x01;

    /// <summary>The byte of the kind of a record that marks the record that follows it.</summary>
    public const byte MarkTag = 0x14;

    /// <summary>The byte of the kind of a record that names a body.</summary>
    public const byte BodyKind = 0x14;

    /// <summary>The byte of the kind of a record that names a place inside a body.</summary>
    public const byte BranchKind = 0x09;

    /// <summary>
    /// The kind of a record that opens a record of its own: the byte 0x0B, then the kind of the record it opens, then
    /// the byte 0x10 that marks a number, and then the record's own sixteen-bit number. A record of the kind 0x14
    /// carries a whole address after that head, and every other kind of record ends there.
    /// </summary>
    public const byte RecordOpenKind = 0x0B;


    /// <summary>The byte of the kind of a record that carries a run of the disc's own numbers.</summary>
    public const byte RunTag = 0x00;

    /// <summary>
    /// The kind of a record that carries one number of the disc's own and marks the number with a byte of its own:
    /// the byte 0x12 and then the byte that marks the width of the number, and then the number itself.
    /// </summary>
    public const byte ValueKind = 0x12;

    /// <summary>
    /// The kind of a record that takes the record that follows it as its operand: the byte 0x08. The record that
    /// follows one of them is read with the same grammar as any other record.
    /// </summary>
    public const byte MarkedKind = 0x08;

    /// <summary>
    /// The kind of a record that names a whole address the way a pointer does: the byte 0x7C and then the byte 0x01
    /// and then the address, written as three bytes.
    /// </summary>
    public const byte AddressKind = 0x7C;

    /// <summary>The byte that marks a number of the disc's own that is twenty-four bits wide.</summary>
    public const byte WideNumberMark = 0x15;

    /// <summary>
    /// The kind of a record that names a message of the disc's own: the byte 0x03, then a byte of its own that says
    /// what the message is, and then a sixteen-bit number that says which message it is.
    /// </summary>
    public const byte MessageKind = 0x03;

    /// <summary>
    /// The kind of a record that carries the console's own text: the byte 0x06, then the text itself, and then the
    /// zero byte that ends it.
    /// </summary>
    public const byte TextKind = 0x06;

    /// <summary>
    /// The byte that follows the byte of the kind of a message and says the message is drawn in a window: the byte
    /// 0x03, the byte 0x03, and the window's own five numbers.
    /// </summary>
    public const byte WindowTag = 0x03;

    /// <summary>How many bytes the window of a message takes: the two bytes of its kind and five numbers.</summary>
    public const int WindowBytes = 14;

    /// <summary>
    /// The kinds of a record that take the record that follows them as their operand: the byte 0x02, the byte 0x04
    /// and the byte 0x08. The record that follows one of them is the record's own operand, and it is read with the
    /// same grammar as any other record.
    /// </summary>
    public static readonly byte[] OperatorKinds = [0x02, 0x04, 0x08];

    /// <summary>How deep the disc's own records may nest one inside another.</summary>
    private const int MaxDepth = 32;

    /// <summary>The kinds of a record that carry one number of the disc's own.</summary>
    public static readonly byte[] NumberKinds = [0x0D, 0x0E, 0x10, 0x11, 0x17, 0x18];

    /// <summary>
    /// The kinds of a record that carry one number of the disc's own and one byte of its own beside it: the byte 0x1A
    /// and the byte 0x1B, each of them followed by three bytes.
    /// </summary>
    public static readonly byte[] BesideKinds = [0x1A, 0x1B];

    /// <summary>The kinds of a record that carry one number of the disc's own that is thirty-two bits wide.</summary>
    public static readonly byte[] WideKinds = [0x0F, 0xFF];

    /// <summary>How many bytes the address a record names takes: the disc writes its addresses as three bytes.</summary>
    public const int AddressBytes = 3;

    /// <summary>The number that ends a run of the disc's own numbers.</summary>
    public const ushort RunEnd = 0xFFFF;

    /// <summary>The event data file, as the image was read out of it.</summary>
    private readonly ReadOnlyMemory<byte> _file;

    /// <summary>The stage the image's header names first, or -1 when it names none.</summary>
    public int FirstStage { get; }

    /// <summary>The stage the image's header names second, or -1 when it names none.</summary>
    public int SecondStage { get; }

    /// <summary>The image's header words.</summary>
    public IReadOnlyList<uint> Header { get; }

    /// <summary>The image's table of addresses.</summary>
    public IReadOnlyList<uint> Tables { get; }

    /// <summary>The address the image's own table names for the program.</summary>
    public uint ProgramAddress => Tables[0];

    /// <summary>Whether the image holds a program of its own.</summary>
    public bool HasProgram { get; }

    /// <summary>The program's own header record, when the program opens with one.</summary>
    public Wild3EventInstruction? ProgramHeader { get; }

    /// <summary>The stage's own program, when the image holds one.</summary>
    public Wild3EventScript? Program { get; }

    /// <summary>The stage's own colour table: the console's 256 colours.</summary>
    public IReadOnlyList<Wild3Colour> Palette { get; }

    /// <summary>The stage's own records: its messages and the data they hold.</summary>
    public IReadOnlyList<Wild3EventRecord> Records { get; }

    /// <summary>A bust's width in pixels: every bust is 192 by 128 pixels of one byte each.</summary>
    public const int BustWidth = 192;

    /// <summary>A bust's height in pixels.</summary>
    public const int BustHeight = 128;

    /// <summary>The first bust number of the stage's own people; a number below it names a Drifter's bust.</summary>
    public const int PeopleBustBase = 100;

    /// <summary>How many of the Drifters' busts the image holds: from its table's first address to its second.</summary>
    public int DrifterBustCount => BustCount(Tables[0], Tables[1]);

    /// <summary>How many busts of the stage's own people the image holds: from its table's second address to the
    /// address its header's eighth word names.</summary>
    public int PeopleBustCount => BustCount(Tables[1], Header[7]);

    /// <summary>
    /// Decodes bust <paramref name="number"/> as a text's <c>&lt;1D&gt;</c> names it into 192 by 128 RGBA pixels, or
    /// null when the image holds no such bust. A block of busts opens with its own 256 colours in the console's order
    /// and the busts follow it one after another, each a row-major picture of colour numbers; colour 0 is clear.
    /// </summary>
    public byte[]? DecodeBust(int number)
    {
        bool people = number >= PeopleBustBase;
        int index = people ? number - PeopleBustBase : number;
        uint block = people ? Tables[1] : Tables[0];
        if (index < 0 || index >= (people ? PeopleBustCount : DrifterBustCount)) return null;
        ReadOnlySpan<byte> bytes = _file.Span;
        int colours = Offset + OffsetInImage(block);
        int pixels = colours + PaletteCount * 4 + index * BustWidth * BustHeight;
        byte[] rgba = new byte[BustWidth * BustHeight * 4];
        for (int i = 0; i < BustWidth * BustHeight; i++)
        {
            int c = bytes[pixels + i];
            // the console keeps a colour table's eight-colour runs 8 to 15 and 16 to 23 of every 32 swapped
            int stored = (c & 0x18) == 0x08 ? c + 8 : (c & 0x18) == 0x10 ? c - 8 : c;
            int at = colours + stored * 4;
            rgba[i * 4] = bytes[at];
            rgba[i * 4 + 1] = bytes[at + 1];
            rgba[i * 4 + 2] = bytes[at + 2];
            rgba[i * 4 + 3] = (byte)Math.Min(255, bytes[at + 3] * 2);
        }
        return rgba;
    }

    private int BustCount(uint from, uint to)
    {
        long length = (long)to - from - PaletteCount * 4;
        const int bust = BustWidth * BustHeight;
        if (from < AddressBase || length < bust || length % bust != 0) return 0;
        return OffsetInImage(to) <= Span ? (int)(length / bust) : 0;
    }

    /// <summary>The raw bytes of this stage's event image, loaded at <see cref="AddressBase"/>.</summary>
    public ReadOnlyMemory<byte> EventBytes => _file.Slice(Offset, Span);

    /// <summary>The event script entry addresses in the pointer table at <c>Header[0]</c>, matching the retail loader.</summary>
    public IReadOnlyList<uint> EventEntries { get; }

    /// <summary>Stage actor and prop definitions read from <c>Header[1]</c> (32 bytes per actor id).</summary>
    public IReadOnlyList<Wild3StageActorDef> ActorDefinitions { get; }

    /// <summary>The headers of the scripts the image holds: the blocks that open with the four bytes "SShd".</summary>
    public IReadOnlyList<Wild3EventScriptHeader> ScriptHeaders { get; }

    /// <summary>
    /// The stage's own chains: the records that name a place and the things that stand there.
    /// <para>
    /// A chain is a record of the kind 0x10. It opens with the kind, two bytes of its own, the number the chain
    /// carries, and then the place the chain names. The place is inside the image and holds the chain's own body: the
    /// numbers of the things that stand there and the names of what they are.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventRecord> Chains { get; }

    /// <summary>
    /// The bodies the image's things name: the scripts the stage's own things hold.
    /// <para>
    /// A thing of the form 0B 14 10 and a number and an address names its own body at that address, and the body runs
    /// to the byte before the next thing's record, where the byte 0x00 ends it. The body's records are the disc's own
    /// records: a record opens with an opcode and carries the operands that opcode takes.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventBody> Bodies { get; }

    /// <summary>
    /// Every list of the disc's own numbers the image holds, in the order the disc writes them.
    /// <para>
    /// The lists are the stage's own numbers: the places the stage's things stand at, the numbers the stage's script
    /// branches on, and the counts the stage's own records carry.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventNumbers> Lists { get; }

    /// <summary>Reads one image out of the disc's event data.</summary>
    /// <param name="file">The disc's event data.</param>
    /// <param name="offset">Where the image begins in the file.</param>
    /// <param name="span">How many bytes of the file the image takes.</param>
    public Wild3EventImage(ReadOnlyMemory<byte> file, int offset, int span)
    {
        Offset = offset;
        Span = span;
        _file = file;
        var bytes = file.Span;
        var header = new uint[HeaderWords];
        for (int word = 0; word < header.Length; word++)
            header[word] = BitConverter.ToUInt32(bytes.Slice(offset + HeaderOffset + 4 * word));
        Header = header;
        EventEntries = ReadEventEntries(bytes, offset, span, header[0]);
        ActorDefinitions = ReadActorDefinitions(bytes, offset, span, header[1], header[0]);
        var tables = new uint[TableWords];
        for (int word = 0; word < tables.Length; word++)
            tables[word] = BitConverter.ToUInt32(bytes.Slice(offset + TableOffset + 4 * word));
        Tables = tables;
        FirstStage = header[5] == 0xFFFFFFFF ? -1 : (int)header[5];
        SecondStage = header[6] == 0xFFFFFFFF ? -1 : (int)header[6];

        // The image's own table names the address of its program, and the program is the run of slots that sits
        // there. An image that holds no program has nothing that is a record at that address. A program may open with
        // a header record of its own, whose opcode is 0xDF; the instructions follow it.
        uint programAddress = tables[0];
        int programAt = offset + OffsetInImage(programAddress);
        if (programAt + ProgramBytes <= bytes.Length)
        {
            var slot = bytes.Slice(programAt, ProgramBytes).ToArray();
            bool record = slot[Wild3EventScript.RecordBytes - 1] == Wild3EventScript.RecordEnd;
            bool empty = slot[0] == 0 && slot[1] == 0 && slot[2] == 0 && slot[3] == 0;
            if (record || empty)
            {
                int headerLength = 0;
                if (record && slot[0] == Wild3EventScript.HeaderOpcode)
                {
                    headerLength = Wild3EventScript.RecordBytes;
                    ProgramHeader = new Wild3EventInstruction(slot[0], slot[1], slot[2], programAddress);
                }
                HasProgram = true;
                Program = new Wild3EventScript(slot.AsMemory().Slice(headerLength), programAddress + (uint)headerLength);
            }
        }

        int paletteAt = offset + OffsetInImage(tables[1]);
        var palette = new Wild3Colour[PaletteCount];
        for (int colour = 0; colour < palette.Length; colour++)
        {
            int at = paletteAt + colour * ColourBytes;
            palette[colour] = new Wild3Colour(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
        }
        Palette = palette;

        int count = header[2] > header[0] ? (int)((header[2] - header[0]) / 4) : 0;
        var records = new List<Wild3EventRecord>(count);
        for (int index = 0; index < count; index++)
        {
            uint address = BitConverter.ToUInt32(bytes.Slice(offset + OffsetInImage(header[0]) + 4 * index));
            int at = offset + OffsetInImage(address);
            records.Add(new Wild3EventRecord(index, address, bytes.Slice(at, span - (at - offset)).ToArray()));
        }
        Records = records;
        ScriptHeaders = Wild3EventScriptHeader.ReadAll(file, offset, span);
        var chains = new List<Wild3EventRecord>();
        foreach (Wild3EventRecord record in records) if (record.IsChain) chains.Add(record);
        Chains = chains;
        Bodies = ReadBodies(records);
        Lists = ReadLists();
    }

    /// <summary>
    /// Reads the bodies the image's things name. A body runs from the address its thing names to the byte before the
    /// next thing's record, and the byte there is the body's own end marker.
    /// </summary>
    private IReadOnlyList<Wild3EventBody> ReadBodies(IReadOnlyList<Wild3EventRecord> records)
    {
        var addresses = new List<uint>(records.Count);
        foreach (Wild3EventRecord record in records) addresses.Add(record.Address);
        addresses.Sort();
        var bodies = new List<Wild3EventBody>();
        var named = new HashSet<uint>();
        foreach (Wild3EventRecord record in records)
        {
            if (!record.NamesBody) continue;
            uint body = record.BodyAddress;
            if (!named.Add(body)) continue;
            int index = addresses.BinarySearch(body);
            if (index < 0) index = ~index;                     // the first thing's record after the body
            if (index >= addresses.Count) continue;
            uint end = addresses[index] - 1;
            if (end < body || !Holds(end)) continue;
            bodies.Add(ReadBody(body, end));
        }
        bodies.Sort((left, right) => left.Address.CompareTo(right.Address));
        return bodies;
    }

    /// <summary>
    /// Reads the records of one body: they run from the body's own address to the byte before the body's end marker,
    /// and the walk stops at the first record the disc's own grammar does not explain.
    /// </summary>
    private Wild3EventBody ReadBody(uint address, uint end)
    {
        var records = new List<Wild3EventBodyRecord>();
        var bytes = _file.Span;
        int at = OffsetOf(address);
        int limit = OffsetOf(end);
        while (at < limit)
        {
            byte opcode = bytes[at];
            records.Add(new Wild3EventBodyRecord((uint)(AddressBase + at - Offset), opcode));
            int step = NextRecord(bytes, at, limit);
            if (step < 0) return new Wild3EventBody(address, end, records, false, opcode);
            at = step;
        }
        return new Wild3EventBody(address, end, records, true, 0);
    }

    /// <summary>
    /// What the bodies of this image use: every opcode they hold, how many of each the disc's own grammar reads, how
    /// many the walk stops at, and how many bodies the walk runs to the end of.
    /// <para>
    /// The walk is the same walk the bodies are read with, so the scan measures the grammar over the disc's own data
    /// and not over a model of it.
    /// </para>
    /// </summary>
    public Wild3EventBodyScan ScanBodyOpcodes()
    {
        var counts = new int[256];
        var reads = new int[256];
        var stops = new int[256];
        var addresses = new List<uint>[256];
        int read = 0;
        int stopped = 0;
        foreach (Wild3EventBody body in Bodies)
        {
            for (int index = 0; index < body.Records.Count; index++)
            {
                Wild3EventBodyRecord record = body.Records[index];
                counts[record.Opcode]++;
                (addresses[record.Opcode] ??= []).Add(record.Address);
                if (!body.Complete && index + 1 == body.Records.Count) continue;
                reads[record.Opcode]++;
                read++;
            }
            if (body.Complete) continue;
            stopped++;
            stops[body.StoppedOpcode]++;
        }
        var opcodes = new List<Wild3EventBodyKindUsage>();
        for (int opcode = 0; opcode < 256; opcode++)
            if (counts[opcode] > 0)
                opcodes.Add(new Wild3EventBodyKindUsage((byte)opcode, counts[opcode], reads[opcode], stops[opcode], addresses[opcode]));
        return new Wild3EventBodyScan(opcodes, Bodies.Count, read, stopped);
    }

    /// <summary>
    /// Reads every list of the disc's own numbers the image holds.
    /// <para>
    /// A list opens with the bytes 0x13, 0x12 and 0x10 and then the numbers, and every number after the first is
    /// written the same way, with the bytes 0x12 and 0x10 before it. The scan steps over a whole list when it finds
    /// one, so the numbers of one list are never read as the beginning of another.
    /// </para>
    /// </summary>
    private IReadOnlyList<Wild3EventNumbers> ReadLists()
    {
        var lists = new List<Wild3EventNumbers>();
        var bytes = _file.Span;
        int end = Offset + Span;
        int at = Offset;
        while (at < end - 5)
        {
            if (bytes[at] == ListBegin && bytes[at + 1] == ListMark && bytes[at + 2] == NumberMark)
            {
                IReadOnlyList<ushort>? values = ReadList(at, out int next);
                if (values is null) break;
                lists.Add(new Wild3EventNumbers((uint)(AddressBase + at - Offset), values));
                at = next;
                continue;
            }
            at++;
        }
        return lists;
    }

    /// <summary>
    /// Reads the list of the disc's own numbers that opens at a place, and says where the list ends.
    /// </summary>
    private IReadOnlyList<ushort>? ReadList(int at, out int next)
    {
        next = at;
        var bytes = _file.Span;
        int end = Offset + Span;
        if (at + 5 > end) return null;
        if (bytes[at] != ListBegin || bytes[at + 1] != ListMark || bytes[at + 2] != NumberMark) return null;
        var values = new List<ushort>();
        values.Add(BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(at + 3)));
        int p = at + 5;
        while (p + 4 <= end && bytes[p] == ListMark && bytes[p + 1] == NumberMark)
        {
            values.Add(BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(p + 2)));
            p += 4;
        }
        next = p;
        return values;
    }

    /// <summary>
    /// The list of the disc's own numbers at a place in this image, or null when the disc writes no list there.
    /// </summary>
    public Wild3EventNumbers? Numbers(uint address)
    {
        if (!Holds(address)) return null;
        int at = OffsetOf(address);
        IReadOnlyList<ushort>? values = ReadList(at, out _);
        return values is null ? null : new Wild3EventNumbers(address, values);
    }

    /// <summary>
    /// The lists of the disc's own numbers a chain's body holds, as far as the disc's own grammar explains them.
    /// <para>
    /// A chain's body is a run of the disc's own records. A record is a byte of a kind and what that kind carries.
    /// The kinds the disc's grammar explains are: a pointer, which is the byte 0x01 and a whole address written as
    /// three bytes; a list of numbers, which opens with the bytes 0x13, 0x12 and 0x10; a number, which is a byte of
    /// the kind and two bytes of value; a value that marks the width of the number it carries, which is the byte
    /// 0x12 and then the byte that marks the width and then the number; a message, which is the byte 0x03 and then
    /// a byte that says what the message is, which is either the window the message is drawn in or a sixteen-bit
    /// number; the console's own text, which opens with the byte 0x06 and is ended by a zero byte; and the byte
    /// 0x14, which marks the record that follows it. A run of numbers opens with a byte of the kind 0x00 and is
    /// ended by the number 0xFFFF.
    /// <para>
    /// Three kinds of a record take the record that follows them as their operand: the byte 0x02, the byte 0x04 and
    /// the byte 0x08. The record that follows one of them is read with the same grammar as any other record, and a
    /// list of numbers that stands under one of them is a list of the chain's body as much as a list that stands at
    /// the top of it.
    /// </para>
    /// <para>
    /// A record the grammar does not explain ends the walk, so the lists a chain's body holds are read as far as
    /// the grammar goes.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventNumbers> Numbers(Wild3EventRecord record)
    {
        var lists = new List<Wild3EventNumbers>();
        if (!record.IsChain || !Holds(record.ChainTarget)) return lists;
        var bytes = _file.Span;
        int end = Offset + Span;
        int at = OffsetOf(record.ChainTarget);
        while (at >= 0 && at < end)
        {
            byte kind = bytes[at];
            if (kind == ListBegin)
            {
                if (at + 3 > end) break;
                if (bytes[at + 1] == ListMark && bytes[at + 2] == NumberMark)
                {
                    IReadOnlyList<ushort>? values = ReadList(at, out int next);
                    if (values is null) break;
                    lists.Add(new Wild3EventNumbers((uint)(AddressBase + at - Offset), values));
                    at = next;
                    continue;
                }
                if (bytes[at + 1] == NumberMark) { at += 4; continue; }
                break;
            }
            // An operator takes the record that follows it as its operand, and the lists that operand holds are
            // lists of the chain's body as much as the lists that stand at the top of it.
            if (Array.IndexOf(OperatorKinds, kind) >= 0) CollectLists(bytes, at + 1, end, lists);
            int step = NextRecord(bytes, at, end);
            if (step < 0) break;
            at = step;
        }
        return lists;
    }

    /// <summary>
    /// What the chain bodies of this image use: every kind of record they hold, how many of each the disc's own
    /// grammar reads, how many the walk stops at, and where the records stand.
    /// <para>
    /// The walk is the same walk the lists are read with, so the scan measures the grammar over the disc's own data
    /// and not over a model of it: a kind the walk reads is a kind the disc's framing says, and a kind the walk stops
    /// at is a kind the framing does not yet say.
    /// </para>
    /// </summary>
    public Wild3EventChainScan ScanChainKinds()
    {
        var counts = new int[256];
        var reads = new int[256];
        var stops = new int[256];
        var addresses = new List<uint>[256];
        int bodies = 0;
        int read = 0;
        int stopped = 0;
        var bytes = _file.Span;
        int end = Offset + Span;
        foreach (Wild3EventRecord chain in Chains)
        {
            bodies++;
            if (!Holds(chain.ChainTarget)) continue;
            int at = OffsetOf(chain.ChainTarget);
            while (at >= 0 && at < end)
            {
                byte kind = bytes[at];
                counts[kind]++;
                (addresses[kind] ??= []).Add((uint)(AddressBase + at - Offset));
                int step = NextRecord(bytes, at, end);
                if (step < 0)
                {
                    stops[kind]++;
                    stopped++;
                    break;
                }
                reads[kind]++;
                read++;
                at = step;
            }
        }
        var kinds = new List<Wild3EventKindUsage>();
        for (int kind = 0; kind < 256; kind++)
            if (counts[kind] > 0)
                kinds.Add(new Wild3EventKindUsage((byte)kind, counts[kind], reads[kind], stops[kind], addresses[kind]));
        return new Wild3EventChainScan(kinds, bodies, read, stopped);
    }

    /// <summary>
    /// The lists the record at <paramref name="at"/> holds: the list the record is, or, when the record is an
    /// operator, the lists the record's own operand holds.
    /// </summary>
    private void CollectLists(ReadOnlySpan<byte> bytes, int at, int end, List<Wild3EventNumbers> lists)
    {
        if (at < 0 || at >= end) return;
        byte kind = bytes[at];
        if (kind == ListBegin)
        {
            if (at + 3 > end) return;
            if (bytes[at + 1] != ListMark || bytes[at + 2] != NumberMark) return;
            IReadOnlyList<ushort>? values = ReadList(at, out _);
            if (values is not null) lists.Add(new Wild3EventNumbers((uint)(AddressBase + at - Offset), values));
            return;
        }
        if (Array.IndexOf(OperatorKinds, kind) < 0) return;
        CollectLists(bytes, at + 1, end, lists);
    }

    /// <summary>
    /// Where the record that opens at a place ends: the place of the record that follows it, or -1 when the disc's own
    /// grammar does not explain the record that opens there.
    /// </summary>
    private static int NextRecord(ReadOnlySpan<byte> bytes, int at, int end, int depth = 0)
    {
        byte kind = bytes[at];
        if (kind == ListBegin)
        {
            if (at + 3 > end) return -1;
            if (bytes[at + 1] == ListMark && bytes[at + 2] == NumberMark)
            {
                int p = at + 5;                                     // 13 12 10 and a sixteen-bit number
                while (p + 4 <= end && bytes[p] == ListMark && bytes[p + 1] == NumberMark) p += 4;
                return p;
            }
            if (bytes[at + 1] == NumberMark) return at + 4;        // 13 10 and a sixteen-bit number
            return -1;
        }
        if (kind == ValueKind)
        {
            if (at + 2 > end) return -1;
            if (bytes[at + 1] == NumberMark) return at + 4;           // 12 10 and a sixteen-bit number
            if (bytes[at + 1] == WideNumberMark) return at + 5;       // 12 15 and a twenty-four-bit number
            return -1;
        }
        if (kind == AddressKind)
        {
            if (at + 2 > end || bytes[at + 1] != PointerTag) return -1;
            return at + 2 + AddressBytes;                             // 7c 01 and a whole address
        }
        if (kind == PointerTag) return at + 1 + AddressBytes;         // 01 and a whole address
        if (kind == MarkTag) return at + 1;                          // 14, which marks the record that follows
        if (kind == MessageKind)                                     // 03, a byte that says what the message is
        {
            if (at + 2 > end) return -1;
            if (bytes[at + 1] == WindowTag) return at + WindowBytes;  // 03 03 and the window's own five numbers
            return at + 4;                                           // 03, that byte, and a sixteen-bit number
        }
        if (kind == TextKind)                                       // 06, the console's own text, and the zero that ends it
        {
            int p = at + 1;
            while (p < end && bytes[p] != 0) p++;
            return p < end ? p + 1 : -1;
        }
        if (kind == RecordOpenKind)                                  // 0b, the record's own kinds, and its number
        {
            // The record opens with a run of the record's own kinds, then the byte 0x10 and the number the record
            // carries, and then, when the record's kinds name a body, the address of that body written as three bytes.
            int at1 = at + 1;
            while (at1 < end && bytes[at1] != NumberMark) at1++;
            if (at1 + 3 > end) return -1;
            int head = 1 + (at1 - at - 1) + 3;
            if (NamesBody(bytes.Slice(at + 1, at1 - at - 1))) head += AddressBytes;
            return at + head > end ? -1 : at + head;
        }
        if (Array.IndexOf(OperatorKinds, kind) >= 0)                // 02 or 04, and the record that follows it
        {
            if (depth >= MaxDepth) return -1;
            int operand = NextRecord(bytes, at + 1, end, depth + 1);
            return operand < 0 ? -1 : operand;
        }
        if (Array.IndexOf(WideKinds, kind) >= 0) return at + 5;      // 0f or ff and a thirty-two-bit number
        if (Array.IndexOf(BesideKinds, kind) >= 0) return at + 4;    // 1a or 1b and a byte of its own
        if (Array.IndexOf(NumberKinds, kind) >= 0) return at + 3;     // a kind and a sixteen-bit number
        if (kind == RunTag)
        {
            int p = at + 1;
            while (p + 2 <= end)
            {
                ushort value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(p));
                p += 2;
                if (value == RunEnd) break;
            }
            return p;
        }
        return -1;
    }

    /// <summary>
    /// Whether a record's own kinds name a body: the kinds 0x14 and 0x13 name one, and the kind 0x09 in front of one
    /// of them names one too.
    /// <para>
    /// The disc writes a record of the form 0B and a run of kinds and the byte 0x10 and a number, and the run says
    /// what the record is. A run that names a body carries the address of that body after the number.
    /// </para>
    /// </summary>
    private static bool NamesBody(ReadOnlySpan<byte> kinds)
    {
        if (kinds.Length == 1) return kinds[0] == MarkTag || kinds[0] == BodyKind;
        if (kinds.Length == 2) return kinds[0] == BranchKind && (kinds[1] == MarkTag || kinds[1] == BodyKind);
        return false;
    }

    /// <summary>
    /// The thing an opcode names: the stage's own table is indexed by the opcode, so the thing an opcode stands for
    /// is the entry of that number. A table that holds no entry for the opcode names no thing. The operand bytes of an
    /// instruction index the same table.
    /// <para>
    /// This is the world's own image that shows it plainest: nine of the twenty opcodes of the world's program name
    /// things that carry the world's own words. The images whose tables are in the same order answer the same way;
    /// the tables of the other images hold their own things in their own order, and for those the opcode does not
    /// name the thing the way it does here.
    /// <para>
    /// The table does not always reach as far as the opcode: one of the images holds no things at all and its program
    /// uses 117 opcodes, and the images that share the world's program hold 21, 41 and 101 things while that program
    /// uses opcodes up to 141. The opcode is therefore not always the number of a thing.
    /// </para>
    /// </summary>
    public Wild3EventRecord? Thing(int opcode) =>
        opcode >= 0 && opcode < Records.Count ? Records[opcode] : null;

    /// <summary>Where the image begins in the disc's event data.</summary>
    public int Offset { get; }

    /// <summary>How many bytes of the disc's event data the image takes.</summary>
    public int Span { get; }

    /// <summary>Where an address the image names sits in the file.</summary>
    public int OffsetOf(uint address) => Offset + OffsetInImage(address);

    /// <summary>How far into the image an address the image names sits.</summary>
    public static int OffsetInImage(uint address) => (int)(address - AddressBase);

    /// <summary>Whether an address the image names lies inside the image.</summary>
    public bool Holds(uint address) =>
        address >= AddressBase && OffsetInImage(address) < Span;

    /// <summary>Builds a <see cref="ScriptProgram"/> covering this image's event scripts for <see cref="Wild3EventVm"/>.</summary>
    public ScriptProgram ToEventProgram(string name)
    {
        var entries = new int[EventEntries.Count];
        for (int i = 0; i < EventEntries.Count; i++)
            entries[i] = OffsetInImage(EventEntries[i]);
        int init = entries.Length > 0 ? entries[0] : 0;
        return new ScriptProgram(Wild3EventVm.Name, name, AddressBase, EventBytes, entries, init);
    }

    /// <summary>Reads a 12-byte-per-record camera keyframe track (<c>type, beat, x, y, z, dur</c>, terminated by <c>type == 0</c>) from <paramref name="address"/>.</summary>
    public WildArmsCameraTrack ReadCameraTrack(uint address, bool autoAdvance = false)
    {
        if (!Holds(address)) return new WildArmsCameraTrack([], autoAdvance);
        ReadOnlySpan<byte> data = EventBytes.Span;
        int pos = OffsetInImage(address);
        var frames = new List<WildArmsCameraKeyframe>();
        while (pos + 12 <= data.Length && frames.Count < 8192)
        {
            short type = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos, 2));
            short beat = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos + 2, 2));
            short x = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos + 4, 2));
            short y = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos + 6, 2));
            short z = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos + 8, 2));
            short dur = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pos + 10, 2));
            if (type == 0) break;
            if (type < 0 || type > 32) break;
            frames.Add(new WildArmsCameraKeyframe(type, beat, x, y, z, dur));
            pos += 12;
        }
        return new WildArmsCameraTrack(frames, autoAdvance);
    }

    /// <summary>
    /// Resolves a retail PS2 SFX ID through this stage event image's <c>Header[4]</c> indirect remap table
    /// (<c>SCUS_972.03 0x001A0980..0x001A09B4</c>): when bit <c>0x00010000</c> is set (e.g. <c>0x00010080</c> chest
    /// open or <c>0x00010194</c> Ruin of Memories laser), reads <c>((int16*)Header[4])[2 * (id &amp; 0xFFF) + 1]</c>
    /// and maps it onto Stage Primary Slot 2 (<c>| 0x2000</c>). Returns <c>-1</c> if the slot is unmapped.
    /// </summary>
    public int ResolveStageSfxId(int sfxId)
    {
        if ((sfxId & 0x00010000) == 0) return sfxId;
        if (Header.Count < 5 || Header[4] < AddressBase) return -1;
        int tableOff = OffsetInImage(Header[4]);
        int entryOff = tableOff + (sfxId & 0x0FFF) * 4 + 2;
        if (tableOff < 0 || entryOff + 2 > Span) return -1;
        short mapped = BinaryPrimitives.ReadInt16LittleEndian(_file.Span.Slice(Offset + entryOff, 2));
        return mapped < 0 ? -1 : (mapped | 0x2000);
    }

    /// <summary>
    /// Returns the raw PS2 <c>SShd</c> sound header slice for this stage's primary (<paramref name="slot"/> 0,
    /// <c>Header[7]</c> paired with <see cref="FirstStage"/>) or secondary (<paramref name="slot"/> 1,
    /// <c>Header[8]</c> paired with <see cref="SecondStage"/>) <c>STG/STGSE.BIN</c> bank.
    /// </summary>
    public ReadOnlySpan<byte> GetStageSfxHeader(int slot)
    {
        int headerIndex = slot == 0 ? 7 : slot == 1 ? 8 : -1;
        if (headerIndex < 0 || Header.Count <= headerIndex) return ReadOnlySpan<byte>.Empty;
        uint ptr = Header[headerIndex];
        if (ptr < AddressBase) return ReadOnlySpan<byte>.Empty;
        int rel = OffsetInImage(ptr) + 12;
        int abs = Offset + rel;
        if (rel < 0 || abs + 0x100 > _file.Length) return ReadOnlySpan<byte>.Empty;
        ReadOnlySpan<byte> tail = _file.Span[abs..];
        if (!tail[..4].SequenceEqual("SShd"u8)) return ReadOnlySpan<byte>.Empty;
        // Slice cleanly up to the next header or end of image (with a bounded ceiling for trailing Stage 16 headers).
        int maxLen = Math.Min(tail.Length, Math.Max(Span - rel, 0x4000));
        if (slot == 0 && Header.Count > 8 && Header[8] > ptr)
            maxLen = Math.Min(maxLen, (int)(Header[8] - ptr) - 12);
        return maxLen >= 0x100 ? tail[..maxLen] : ReadOnlySpan<byte>.Empty;
    }

    private static IReadOnlyList<Wild3StageActorDef> ReadActorDefinitions(
        ReadOnlySpan<byte> file, int offset, int span, uint tableAddress, uint endAddress)
    {
        if (tableAddress < AddressBase || endAddress <= tableAddress) return [];
        int start = OffsetInImage(tableAddress);
        int end = Math.Min(OffsetInImage(endAddress), span);
        if (start < 0 || start >= end) return [];
        int count = (end - start) / 32;
        var defs = new List<Wild3StageActorDef>(count);
        for (int i = 0; i < count; i++)
        {
            int at = offset + start + i * 32;
            short flag0 = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at, 2));
            short flag1 = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 2, 2));
            short modelSlot = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 4, 2));
            short behaviorId = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 8, 2));
            short flags = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 22, 2));
            short transitionFlags = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 24, 2));
            short subFlags = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 26, 2));
            short detectorAltFlag = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 14, 2));
            short chestPayload = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 16, 2));
            short contactFlags = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 18, 2));
            short eventFlags = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 20, 2));
            short dynamicTexSlot = BinaryPrimitives.ReadInt16LittleEndian(file.Slice(at + 28, 2));
            defs.Add(new Wild3StageActorDef(i, modelSlot, flags, subFlags, contactFlags, eventFlags, flag0, flag1, chestPayload, dynamicTexSlot, behaviorId, transitionFlags, detectorAltFlag));
        }
        return defs;
    }

    private static IReadOnlyList<uint> ReadEventEntries(ReadOnlySpan<byte> file, int offset, int span, uint tableAddress)
    {
        if (tableAddress < AddressBase) return [];
        int start = OffsetInImage(tableAddress);
        if (start < 0 || start >= span) return [];
        var entries = new List<uint>();
        int minTarget = span;
        int at = start;
        while (at + 4 <= Math.Min(minTarget, span))
        {
            uint target = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(offset + at, 4));
            if (target < AddressBase) break;
            int rel = OffsetInImage(target);
            if (rel < 0 || rel >= span) break;
            entries.Add(target);
            if (rel > at && rel < minTarget) minTarget = rel;
            at += 4;
        }
        return entries;
    }
}
