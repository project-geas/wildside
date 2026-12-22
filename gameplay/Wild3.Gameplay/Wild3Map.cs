// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// One of the four numbers a cell's entry is made of. The disc writes them as floats; what each of the four means
/// depends on the cell, so the record only names them.
/// </summary>
public sealed record Wild3MapVertex(float X, float Y, float Z, float W);

/// <summary>
/// One sixteen-byte entry of a cell.
/// <para>
/// The disc writes an entry either as four numbers — a place in the stage, or the normal of the ground under it — or
/// as a link to another part of the stage. The two are told apart by the last word: a link ends with the disc's
/// flags, whose twenty-first bit the disc sets, and an entry of numbers does not.
/// </para>
/// </summary>
public sealed record Wild3MapEntry(uint First, uint Second, uint Third, uint Last)
{
    /// <summary>The bit the disc sets in the flags of a link.</summary>
    public const uint FlagsBit = 0x00100000;

    /// <summary>Whether the entry is one of the disc's four numbers.</summary>
    public bool IsNumber => (Last & FlagsBit) == 0;

    /// <summary>The entry read as the four numbers the disc writes.</summary>
    public Wild3MapVertex Number => new Wild3MapVertex(
        BitConverter.Int32BitsToSingle(unchecked((int)First)),
        BitConverter.Int32BitsToSingle(unchecked((int)Second)),
        BitConverter.Int32BitsToSingle(unchecked((int)Third)),
        BitConverter.Int32BitsToSingle(unchecked((int)Last)));
}

/// <summary>
/// One cell of a stage: where the cell stands, the number it points at, and the entries it holds.
/// <para>
/// A cell is forty-eight bytes of header and then its entries, four words each. The header gives the cell's own
/// place, the number it points at, and the flags that say what kind of cell it is. What the entries mean is not
/// established for every kind of cell: the world map's cells hold a unit normal, and the cells that name a place in
/// the world hold that place.
/// </para>
/// </summary>
public sealed record Wild3MapCell(
    uint Kind,
    uint Flags,
    uint Pointer,
    float X,
    float Y,
    float Z,
    IReadOnlyList<Wild3MapEntry> Entries)
{
    /// <summary>The flag the disc sets on a cell that stands on the stage's ground.</summary>
    public const uint StandsFlag = 0x20000000;

    /// <summary>The flag the disc sets on a cell that names a place in the stage instead of standing on it.</summary>
    public const uint NamesFlag = 0x40000000;

    /// <summary>Whether the cell stands on the stage's ground rather than naming a place in it.</summary>
    public bool Stands => (Flags & StandsFlag) != 0;

    /// <summary>Whether the cell names a place in the stage rather than standing on it.</summary>
    public bool Names => (Flags & NamesFlag) != 0;

    /// <summary>The entries the disc writes as four numbers.</summary>
    public IReadOnlyList<Wild3MapVertex> Numbers
    {
        get
        {
            var numbers = new List<Wild3MapVertex>();
            foreach (Wild3MapEntry entry in Entries)
                if (entry.IsNumber) numbers.Add(entry.Number);
            return numbers;
        }
    }

    /// <summary>
    /// The cells a block of the disc's own holds: a table of the offsets of the cells, and then the cells themselves.
    /// <para>
    /// The block opens with the size of its own table in bytes. The table is a list of offsets, one for each cell, and
    /// a cell is a forty-eight byte header followed by the entries the header counts.
    /// </para>
    /// </summary>
    public static IReadOnlyList<Wild3MapCell> Read(byte[] block)
    {
        var cells = new List<Wild3MapCell>();
        if (block.Length < Wild3Map.CellHeaderBytes) return cells;
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(block);
        if (first == 0 || first >= (uint)block.Length) return cells;
        var offsets = new List<uint>();
        for (int word = 0; (word + 1) * 4 <= first; word++)
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(word * 4));
            if (value == 0) continue;
            if (value >= (uint)block.Length) break;
            offsets.Add(value);
        }
        for (int cell = 0; cell < offsets.Count; cell++)
        {
            uint start = offsets[cell];
            uint end = cell + 1 < offsets.Count ? offsets[cell + 1] : (uint)block.Length;
            if (start + Wild3Map.CellHeaderBytes > block.Length) break;
            var header = block.AsSpan((int)start, Wild3Map.CellHeaderBytes);
            if (!IsCellHeader(header)) break;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
            if (start + Wild3Map.CellHeaderBytes + count * Wild3Map.EntryBytes > end) break;
            var entries = new List<Wild3MapEntry>();
            for (uint entry = 0; entry < count; entry++)
            {
                int at = (int)start + Wild3Map.CellHeaderBytes + (int)entry * Wild3Map.EntryBytes;
                entries.Add(new Wild3MapEntry(
                    BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at, 4)),
                    BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + 4, 4)),
                    BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + 8, 4)),
                    BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + 12, 4))));
            }
            cells.Add(new Wild3MapCell(
                BinaryPrimitives.ReadUInt32LittleEndian(header),
                BinaryPrimitives.ReadUInt32LittleEndian(header[44..]),
                PointerOf(header),
                BinaryPrimitives.ReadSingleLittleEndian(header[20..]),
                BinaryPrimitives.ReadSingleLittleEndian(header[24..]),
                BinaryPrimitives.ReadSingleLittleEndian(header[28..]),
                entries));
        }
        return cells;
    }

    /// <summary>
    /// Whether a record begins with a cell's header: the empty word, the stride the disc writes twice, the empty word
    /// before the number the cell points at, and the count of the entries that follow.
    /// <para>
    /// The word before that one is not empty: it is zero on a cell that stands on the ground and two on a cell that
    /// names a place, so the header is told apart by the rest of it.
    /// </para>
    /// </summary>
    private static bool IsCellHeader(ReadOnlySpan<byte> header) =>
        BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) == 0 &&
        BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) == Wild3Map.CellHeaderStride &&
        BinaryPrimitives.ReadUInt32LittleEndian(header[16..]) == Wild3Map.CellHeaderStride &&
        PointerOf(header) != 0;

    /// <summary>
    /// The cell a cell's header points at. The disc writes that pointer in one of two words: on a cell that stands on
    /// the ground it is the thirty-seventh word, with its top bit set, and on a cell that names a place in the stage it
    /// is the forty-first word.
    /// </summary>
    private static uint PointerOf(ReadOnlySpan<byte> header)
    {
        uint second = BinaryPrimitives.ReadUInt32LittleEndian(header[40..]);
        if (second != 0) return second;
        return BinaryPrimitives.ReadUInt32LittleEndian(header[36..]) & 0x7FFFFFFF;
    }

    /// <summary>
    /// The place the cell stands at, or names. The disc leaves the header's own place empty on a cell that names a
    /// place, and puts the place in the cell's entries instead.
    /// </summary>
    public Wild3MapVertex Place
    {
        get
        {
            if (!Names) return new Wild3MapVertex(X, Y, Z, 1);
            foreach (Wild3MapVertex number in Numbers)
                if (Math.Abs(number.X) < 1e12f) return number;
            return new Wild3MapVertex(X, Y, Z, 1);
        }
    }
}

/// <summary>
/// One box of the disc: the smallest and the largest place it reaches in each of the three directions, and the
/// fourth number the disc writes with it.
/// <para>
/// The disc writes a box as two points of four numbers: the first holds the two ends of the first direction and the
/// two ends of the second, and the second holds the two ends of the third direction and the fourth number. The
/// fourth number is the far end of a fourth direction whose near end the disc writes as zero.
/// </para>
/// <para>
/// The disc writes a box for every mesh of an area, and the box is the mesh's own extent: the world map's thirty-nine
/// meshes are each written with a box that reaches exactly as far as the mesh does. A box therefore says how big a
/// thing is and not where it stands.
/// </para>
/// </summary>
/// <param name="Minimum">The smallest place the box reaches.</param>
/// <param name="Maximum">The largest place the box reaches.</param>
/// <param name="Fourth">The fourth number the disc writes with the box.</param>
public sealed record Wild3MapBox(Wild3MapVertex Minimum, Wild3MapVertex Maximum, float Fourth);

/// <summary>
/// An object of the stage: the box it takes up, and the boxes it is made of.
/// <para>
/// The disc writes the box the object takes up first and then the boxes it is made of. The box the object takes up
/// is the union of the boxes it is made of: its far end in each direction is the farthest of theirs, and its fourth
/// number is the largest of theirs.
/// </para>
/// </summary>
/// <param name="Box">The box the object takes up.</param>
/// <param name="Boxes">The boxes the object is made of.</param>
public sealed record Wild3MapObject(Wild3MapBox Box, IReadOnlyList<Wild3MapBox> Boxes);

/// <summary>World-space placement (center &amp; extent) derived from a slice's <c>Wild3MapObject</c> bounding boxes for a stage prop mesh.</summary>
public readonly record struct Wild3StagePropPlacement(int PropIndex, float X, float Y, float Z, float ExtentX, float ExtentY, float ExtentZ);

/// <summary>
/// The block that describes a stage: the tag it carries and the records it names inside the map image.
/// <para>
/// The tag is three characters and a zero. The block names its records with addresses inside the map image.
/// </para>
/// </summary>
public sealed record Wild3StageDescriptor(string Tag, IReadOnlyList<uint> Pointers, IReadOnlyList<float> Values);

/// <summary>
/// A stage's own numbers: the words the disc writes where the field's parameters are. The disc writes some of the
/// words as floats and some as whole numbers, so the words are kept as they are and read as the disc wrote them.
/// </summary>
public sealed record Wild3MapNumbers(IReadOnlyList<uint> Words)
{
    /// <summary>The count of the stage's cells that the disc's own numbers name.</summary>
    public int CellCount => Words.Count > 7 ? (int)Words[7] : 0;

    /// <summary>One of the stage's numbers, read as the float the disc wrote it as.</summary>
    public float Float(int index) =>
        index >= 0 && index < Words.Count ? BitConverter.Int32BitsToSingle(unchecked((int)Words[index])) : 0;
}

/// <summary>
/// One slice of the map file: where it begins, how long it is, and the blocks it holds.
/// <para>
/// The map file is a run of slices. Each opens with a table of the addresses of its blocks, a zero word ends the
/// table, and the blocks then tile the slice from the slice's own offset 0x200 onwards.
/// </para>
/// </summary>
/// <summary>One decoded 8bpp PS2 stage texture sheet from <c>STG/STGMAP.BIN</c> sub-block 22+ paired with its CSM1-unswizzled palette from sub-block 21.</summary>
public readonly record struct Wild3StageTexture(int Index, int Width, int Height, byte[] RgbaPixels);

/// <summary>
/// A slice's weights for how a random battle opens: as usual, the enemy first, the party first, the enemy again.
/// </summary>
public readonly record struct Wild3EncounterOpenings(int Normal, int EnemyFirst, int PartyFirst, int EnemyLast);

/// <summary>
/// Retail <c>STG/STGMAP.BIN</c> block 1 (<c>0x00663F50..0x00663F8E</c>, 64 bytes) stage slice environment header:
/// walking camera (<c>hw[4..7]</c>), character/object light tints (<c>hw[9..14]</c>), whole-screen tint (<c>hw[19..21]</c>),
/// PS2 GS <c>FOGCOL</c> RGB &amp; distance divisor (<c>hw[24..27]</c>, <c>0x00163FF0</c>), stage effect slot (<c>hw[28]</c>, <c>0x001849CC</c>),
/// initial camera yaw (<c>hw[29]</c>, <c>0x0013CAB4</c>), surface/step SFX index (<c>hw[30]</c>, <c>0x00138BF0</c>), and room floor number
/// (<c>hw[31]</c>, <c>FLOOR:%03d</c> at <c>0x002628B8</c>).
/// </summary>
public readonly record struct Wild3StageEnvironment(
    int CameraPitch,
    int CameraDistance,
    int CameraFocal,
    int CameraTargetOffsetY,
    float CharacterTintR,
    float CharacterTintG,
    float CharacterTintB,
    float ObjectTintR,
    float ObjectTintG,
    float ObjectTintB,
    int ScreenTintR,
    int ScreenTintG,
    int ScreenTintB,
    int FogR,
    int FogG,
    int FogB,
    int FogDivisor,
    int EffectId,
    int InitialCameraYaw,
    int SurfaceKind,
    int FloorNumber)
{
    public static Wild3StageEnvironment Default => new(0, 0, 0, 0, 1f, 1f, 1f, 1f, 1f, 1f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    public bool HasCamera => CameraPitch > 0 && CameraDistance > 0 && CameraFocal > 0;
    public bool HasFog => FogDivisor > 0;
}

/// <summary>One timed RGB keyframe inside a <c>STG/STGMAP.BIN</c> block 20 (<c>SCUS_972.03 0x0014C000..0x0014C440</c>) palette-cycling channel.</summary>
public readonly record struct Wild3PaletteAnimKeyframe(byte DurationFrames, byte R, byte G, byte B);

/// <summary>One animated logical palette color channel (<c>0..255</c>) inside a <c>STG/STGMAP.BIN</c> block 20 entry.</summary>
public readonly record struct Wild3PaletteAnimChannel(
    byte ColorIndex,
    IReadOnlyList<Wild3PaletteAnimKeyframe> Keyframes,
    int TotalFrames);

/// <summary>
/// One active stage texture palette-cycling binding decoded from <c>STG/STGMAP.BIN</c> block 0 (<c>0x005CE950</c>)
/// and block 20 (<c>SCUS_972.03 0x00163050..0x00163114</c>).
/// </summary>
public readonly record struct Wild3StagePaletteAnim(
    int TextureIndex,
    int AnimId,
    IReadOnlyList<Wild3PaletteAnimChannel> Channels);

/// <summary>One 32-byte 3D billboard sprite quad inside Wild Arms 3's <c>0x0017BA30</c>/<c>0x0017BA70</c> sprite animation format (used by <c>STG/STGMAP.BIN</c> block 18 and <c>BTL/BTLANM.BIN</c> Slice 0 VFX).</summary>
public readonly record struct Wild3SpriteAnimQuad(
    uint Flags,
    int OffsetX,
    int OffsetY,
    short U0,
    short U1,
    short V0,
    short V1,
    float ScaleX,
    float ScaleY,
    float ZBias);

/// <summary>One quad-group slice inside a <see cref="Wild3SpriteAnimBank"/>.</summary>
public readonly record struct Wild3SpriteAnimGroup(ushort QuadCount, ushort FirstQuad);

/// <summary>One timed keyframe inside a <see cref="Wild3SpriteAnimBank"/> (<c>Flags &amp; 0x80</c> = invisible, <c>Flags &amp; 0x7F == 1</c> = hold, <c>2</c> = loop).</summary>
public readonly record struct Wild3SpriteAnimKey(byte Flags, byte DurationFrames, ushort GroupIndex);

/// <summary>One sequence header inside a <see cref="Wild3SpriteAnimBank"/>.</summary>
public readonly record struct Wild3SpriteAnimSequence(ushort KeyCount, ushort StartKey);

/// <summary>
/// One parsed billboard sprite animation bank (<c>SCUS_972.03 0x0017BA30..0x0017C1F0</c>) from either
/// <c>STG/STGMAP.BIN</c> block 18 (<c>0x00161EE0</c>, 344/962 slices) or <c>BTL/BTLANM.BIN</c> Slice 0 (<c>[197..201, 204]</c>).
/// </summary>
public sealed record Wild3SpriteAnimBank(
    IReadOnlyList<Wild3SpriteAnimSequence> Sequences,
    IReadOnlyList<Wild3SpriteAnimKey> Keys,
    IReadOnlyList<Wild3SpriteAnimGroup> Groups,
    IReadOnlyList<Wild3SpriteAnimQuad> Quads)
{
    /// <summary>Maximum U coordinate referenced by any quad in this bank.</summary>
    public int MaxU
    {
        get
        {
            int m = 0;
            foreach (Wild3SpriteAnimQuad q in Quads) m = Math.Max(m, Math.Max((int)q.U0, (int)q.U1));
            return m;
        }
    }

    /// <summary>Maximum V coordinate referenced by any quad in this bank.</summary>
    public int MaxV
    {
        get
        {
            int m = 0;
            foreach (Wild3SpriteAnimQuad q in Quads) m = Math.Max(m, Math.Max((int)q.V0, (int)q.V1));
            return m;
        }
    }

    /// <summary>Parses a single 4-section (<c>h0..h3</c>) billboard sprite animation bank from <paramref name="data"/>.</summary>
    public static Wild3SpriteAnimBank? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16) return null;
        int h0 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[0..4]);
        int h1 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[4..8]);
        int h2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[8..12]);
        int h3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[12..16]);
        if (h0 < 16 || h1 < h0 || h2 < h1 || h3 < h2 || h3 > data.Length) return null;

        int seqCount = (h1 - h0) / 4;
        int keyCount = (h2 - h1) / 4;
        int grpCount = (h3 - h2) / 4;
        int quadCount = (data.Length - h3) / 32;
        if (seqCount <= 0 || keyCount <= 0 || grpCount <= 0 || quadCount <= 0) return null;

        var seqs = new Wild3SpriteAnimSequence[seqCount];
        for (int i = 0; i < seqCount; i++)
        {
            int o = h0 + i * 4;
            seqs[i] = new Wild3SpriteAnimSequence(
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)));
        }
        var keys = new Wild3SpriteAnimKey[keyCount];
        for (int i = 0; i < keyCount; i++)
        {
            int o = h1 + i * 4;
            keys[i] = new Wild3SpriteAnimKey(
                data[o],
                data[o + 1],
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)));
        }
        var grps = new Wild3SpriteAnimGroup[grpCount];
        for (int i = 0; i < grpCount; i++)
        {
            int o = h2 + i * 4;
            grps[i] = new Wild3SpriteAnimGroup(
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o + 2, 2)));
        }
        var quads = new Wild3SpriteAnimQuad[quadCount];
        for (int i = 0; i < quadCount; i++)
        {
            int o = h3 + i * 32;
            quads[i] = new Wild3SpriteAnimQuad(
                BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o + 4, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.Slice(o + 8, 4)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(o + 12, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(o + 14, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(o + 16, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(o + 18, 2)),
                BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 20, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 24, 4)),
                BinaryPrimitives.ReadSingleLittleEndian(data.Slice(o + 28, 4)));
        }
        return new Wild3SpriteAnimBank(seqs, keys, grps, quads);
    }

    /// <summary>
    /// Samples the active billboard quad(s) for sequence <paramref name="sequenceIndex"/> at 60Hz tick
    /// <paramref name="frameIndex"/> per <c>SCUS_972.03 0x0017BAF0..0x0017C100</c>.
    /// </summary>
    public (bool Visible, int KeyIndex, IReadOnlyList<Wild3SpriteAnimQuad> ActiveQuads) SampleFrame(int sequenceIndex, int frameIndex)
    {
        if (sequenceIndex < 0 || sequenceIndex >= Sequences.Count) return (false, -1, []);
        Wild3SpriteAnimSequence seq = Sequences[sequenceIndex];
        int start = seq.StartKey;
        int count = Math.Min((int)seq.KeyCount, Keys.Count - start);
        if (count <= 0) return (false, -1, []);

        int totalDur = 0;
        bool holdsAtEnd = false;
        for (int i = 0; i < count; i++)
        {
            Wild3SpriteAnimKey k = Keys[start + i];
            totalDur += Math.Max(1, (int)k.DurationFrames);
            if ((k.Flags & 0x7F) == 1) holdsAtEnd = true;
        }
        if (totalDur <= 0) totalDur = count;

        int t = holdsAtEnd ? Math.Clamp(frameIndex, 0, totalDur - 1) : ((frameIndex % totalDur) + totalDur) % totalDur;
        int chosenIdx = start + count - 1;
        for (int i = 0; i < count; i++)
        {
            int dur = Math.Max(1, (int)Keys[start + i].DurationFrames);
            if (t < dur)
            {
                chosenIdx = start + i;
                break;
            }
            t -= dur;
        }

        Wild3SpriteAnimKey key = Keys[chosenIdx];
        if ((key.Flags & 0x80) != 0 || key.GroupIndex >= Groups.Count)
            return (false, chosenIdx - start, []);
        Wild3SpriteAnimGroup grp = Groups[key.GroupIndex];
        int qStart = grp.FirstQuad;
        int qCount = Math.Min((int)grp.QuadCount, Quads.Count - qStart);
        if (qCount <= 0) return (false, chosenIdx - start, []);
        var active = new Wild3SpriteAnimQuad[qCount];
        for (int i = 0; i < qCount; i++) active[i] = Quads[qStart + i];
        return (true, chosenIdx - start, active);
    }
}

/// <summary>One timed keyframe inside a <c>STG/STGMAP.BIN</c> block 19 (<c>0x001E08E0</c>) facial/dynamic texture sequence.</summary>
public readonly record struct Wild3DynamicTextureKeyframe(ushort DurationFrames, ushort TileIndex);

/// <summary>One expression/blink sequence (<c>0..19</c>) inside a <c>STG/STGMAP.BIN</c> block 19 descriptor.</summary>
public readonly record struct Wild3DynamicTextureSequence(ushort KeyframeCount, ushort StartKeyframe);

/// <summary>
/// One retail <c>STG/STGMAP.BIN</c> block 19 (<c>SCUS_972.03 0x001C448C..0x001E0998</c>) actor dynamic/facial texture slot
/// bound via <see cref="Wild3StageActorDef.DynamicTexSlot"/> (<c>+0x1C</c>): 20 expression/blink sequences, timed tile
/// keyframes, and a paired 256x256 (65,536-byte) 8bpp pixel sheet.
/// </summary>
public sealed record Wild3DynamicTextureSlot(
    int SlotIndex,
    int SheetOffset,
    IReadOnlyList<Wild3DynamicTextureSequence> Sequences,
    IReadOnlyList<Wild3DynamicTextureKeyframe> Keyframes);

public sealed record Wild3MapSlice(int Index, long Offset, long Length, IReadOnlyList<uint> Blocks);

/// <summary>
/// One of a room's event points: slice block 2 lists them as 32-byte records of the event entry, the place (in the
/// disc's axes) and a heading; the object's box is block 3's 16-byte record of the same number, an offset from the
/// place and its half sizes (the height runs up from the place, so it is negative).
/// </summary>
public readonly record struct Wild3EventPoint(int Entry, short X, short Y, short Z, short Heading,
    short OffsetX, short OffsetY, short OffsetZ, short HalfX, short Height, short HalfZ,
    short RotX = 0, short RotZ = 0,
    short AltX = 0, short AltY = 0, short AltZ = 0,
    short AltRotX = 0, short AltRotY = 0, short AltRotZ = 0)
{
    /// <summary>The forward ray length 0x177BC0 casts (-1000.0, 0xC47A0000 in PS2 local -Z).</summary>
    public const float FacingRayLength = 1000f;

    /// <summary>
    /// Retail's 2D forward-ray vs. box test (0x177BC0 -> 0x177760): true when a player at
    /// (<paramref name="playerX"/>, <paramref name="playerZ"/>) facing (<paramref name="forwardX"/>,
    /// <paramref name="forwardZ"/>) in the disc's XZ plane faces this point's block-3 box.
    /// </summary>
    public bool IsFacedBy(float playerX, float playerZ, float forwardX, float forwardZ)
    {
        float cx = X + OffsetX, cz = Z + OffsetZ;
        float hx = MathF.Abs(HalfX), hz = MathF.Abs(HalfZ);
        if (hx <= 0f || hz <= 0f) return true;
        float minX = cx - hx, maxX = cx + hx, minZ = cz - hz, maxZ = cz + hz;
        if (playerX >= minX && playerX <= maxX && playerZ >= minZ && playerZ <= maxZ) return true;

        float dx = forwardX * FacingRayLength, dz = forwardZ * FacingRayLength;
        float tMin = 0f, tMax = 1f;
        if (MathF.Abs(dx) < 1e-6f)
        {
            if (playerX < minX || playerX > maxX) return false;
        }
        else
        {
            float t1 = (minX - playerX) / dx, t2 = (maxX - playerX) / dx;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) return false;
        }
        if (MathF.Abs(dz) < 1e-6f)
        {
            if (playerZ < minZ || playerZ > maxZ) return false;
        }
        else
        {
            float t1 = (minZ - playerZ) / dz, t2 = (maxZ - playerZ) / dz;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) return false;
        }
        return tMin <= tMax && tMax >= 0f && tMin <= 1f;
    }

    /// <summary>
    /// Retail 2D forward-ray vs. block-3 box hit test for Field Tools up to <paramref name="maxRange"/> PS2 units
    /// (with a proximity radius <paramref name="proximityRadius"/> for adjacent objects), outputting the squared XZ
    /// distance to the box center so the closest hit actor wins.
    /// </summary>
    public bool IsHitByRay(float playerX, float playerZ, float forwardX, float forwardZ, float maxRange, float proximityRadius, out float distanceSq)
    {
        float cx = X + OffsetX, cz = Z + OffsetZ;
        float ox = cx - playerX, oz = cz - playerZ;
        distanceSq = ox * ox + oz * oz;
        float hx = MathF.Max(MathF.Abs(HalfX), 40f), hz = MathF.Max(MathF.Abs(HalfZ), 40f);
        float minX = cx - hx, maxX = cx + hx, minZ = cz - hz, maxZ = cz + hz;
        if (playerX >= minX - proximityRadius && playerX <= maxX + proximityRadius
            && playerZ >= minZ - proximityRadius && playerZ <= maxZ + proximityRadius)
            return true;
        if (maxRange <= 0f) return false;

        float dx = forwardX * maxRange, dz = forwardZ * maxRange;
        float tMin = 0f, tMax = 1f;
        if (MathF.Abs(dx) < 1e-6f)
        {
            if (playerX < minX || playerX > maxX) return false;
        }
        else
        {
            float t1 = (minX - playerX) / dx, t2 = (maxX - playerX) / dx;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) return false;
        }
        if (MathF.Abs(dz) < 1e-6f)
        {
            if (playerZ < minZ || playerZ > maxZ) return false;
        }
        else
        {
            float t1 = (minZ - playerZ) / dz, t2 = (maxZ - playerZ) / dz;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) return false;
        }
        return tMin <= tMax && tMax >= 0f && tMin <= 1f;
    }
}

/// <summary>
/// Where one actor's rigged model lies in a slice's block 16: its draw table, skeleton, packed mesh and first
/// animation sections, and the slice texture its block-0 record names.
/// </summary>
public readonly record struct Wild3ActorModel(
    int DrawSection,
    int SkeletonSection,
    int MeshSection,
    int AnimationSection,
    int TextureIndex,
    IReadOnlyList<int>? TextureSlots = null);

/// <summary>
/// One Filgaia World Map directory landmark resolved to its exact PS2 world coordinates in <c>STG/STGMAP.BIN</c>
/// Slice 204 Block 2 (<c>SCUS_972.03 0x001C3D70</c> / <c>0x0025EAD0</c> joined with <c>0x002F0860</c>).
/// </summary>
public readonly record struct Wild3WorldMapPin(Wild3WorldMapEntry Entry, string Name, short X, short Y, short Z, short Heading, Wild3EventWarp? EntryWarp = null, int BattleFormationId = -1, int BattleArenaId = -1);

/// <summary>
/// One 18-byte convex quad encounter zone in <c>STG/STGMAP.BIN</c> Slice 204 Block 4 (<c>SCUS_972.03 0x001F7450</c>).
/// Quads <c>0..252</c> cover Foot/Horse Filgaia regions (<c>1..36</c>); quads <c>253..300</c> cover Sea of Sand
/// Sandcraft regions (<c>37..50</c>).
/// </summary>
public readonly record struct Wild3OverworldEncounterQuad(
    short X0, short Z0, short X1, short Z1, short X2, short Z2, short X3, short Z3, short RegionId)
{
    /// <summary>Point-in-convex-quad test matching <c>SCUS_972.03 0x001988F0</c>.</summary>
    public bool Contains(float x, float z)
    {
        float c0 = (X1 - X0) * (z - Z0) - (Z1 - Z0) * (x - X0);
        float c1 = (X2 - X1) * (z - Z1) - (Z2 - Z1) * (x - X1);
        float c2 = (X3 - X2) * (z - Z2) - (Z3 - Z2) * (x - X2);
        float c3 = (X0 - X3) * (z - Z3) - (Z0 - Z3) * (x - X3);
        bool hasPos = c0 > 0f || c1 > 0f || c2 > 0f || c3 > 0f;
        bool hasNeg = c0 < 0f || c1 < 0f || c2 < 0f || c3 < 0f;
        return !(hasPos && hasNeg);
    }
}

/// <summary>
/// One decoded Block 4 encounter group (<c>SCUS_972.03 0x001F6D90</c>): opening weights, alternate-list weights
/// (<c>hdr[4..7]</c>), and all five <c>-1</c>-terminated formation lists (<c>L0..L4</c>).
/// </summary>
public sealed record Wild3EncounterGroup(
    Wild3EncounterOpenings Openings,
    short AltWeight0,
    short AltWeight1,
    short AltWeight2,
    short AltWeight3,
    IReadOnlyList<int>[] Lists)
{
    /// <summary>Selects the formation list for <paramref name="initiative"/> per <c>SCUS_972.03 0x001F7210..0x001F7358</c> &amp; <c>0x001F7588..0x001F76A8</c> (0=Normal, 1=Preemptive, 2=Ambush, 3=Surrounded).</summary>
    public IReadOnlyList<int> SelectList(Wild3EncounterInitiative initiative, Random rng)
    {
        int openingSlot = initiative switch
        {
            Wild3EncounterInitiative.Preemptive => 1,
            Wild3EncounterInitiative.Ambush => 2,
            Wild3EncounterInitiative.Surrounded => 3,
            _ => 0,
        };
        int altWeight = openingSlot switch
        {
            0 => AltWeight0,
            1 => AltWeight1,
            2 => AltWeight2,
            _ => AltWeight3,
        };
        int listIndex = 0;
        if (altWeight > 0 && rng.Next(100) >= 100 - altWeight)
            listIndex = openingSlot == 0 ? 4 : openingSlot;
        if (listIndex >= 0 && listIndex < Lists.Length && Lists[listIndex].Count > 0)
            return Lists[listIndex];
        return Lists.Length > 0 ? Lists[0] : [];
    }

    /// <summary>Draws one formation ID from this group using retail <c>L0..L4</c> list weighting, or <c>-1</c> if empty.</summary>
    public int DrawFormation(Wild3EncounterInitiative initiative, Random rng, Wild3World? world = null)
    {
        IReadOnlyList<int> pool = SelectList(initiative, rng);
        if (pool.Count == 0) return -1;
        // SCUS_972.03 0x001F7370..0x001F73DC: append Formation #150 (0x96, Black Box) to non-empty dungeon pool
        // when Flag[659] != 0, V[106] < 99, and V[107] != StageModule (0x00664894).
        if (world is not null && world.ShouldInjectBlackBoxEncounter())
        {
            int pick = rng.Next(pool.Count + 1);
            return pick == pool.Count ? Wild3World.BlackBoxFormationId : pool[pick];
        }
        return pool[rng.Next(pool.Count)];
    }
}

/// <summary>
/// The disc's map file, read the way the retail game reads it: as the image it loads at <see cref="Base"/>, cut into
/// the slices the retail executable's own table names.
/// <para>
/// The map file is 836 megabytes and holds every stage's content, so nothing is read whole. The slices are named by
/// the retail executable, which holds a table of nine hundred and sixty-two sector numbers; each is the sector where a
/// slice begins. A slice's blocks are read when they are asked for.
/// </para>
/// </summary>
public sealed class Wild3Map
{
    /// <summary>The file the map is read from, relative to the installation root.</summary>
    public const string File = "STG/STGMAP.BIN";

    /// <summary>The address the retail game loads the map image at.</summary>
    public const uint Base = 0x00A00000;

    /// <summary>Slice index holding all 214 Filgaia Overworld landmark/pin coordinates (Block 2, <c>SCUS_972.03 0x001C4F90</c>).</summary>
    public const int WorldMapPinSliceIndex = 204;

    /// <summary>How many bytes of a cell's header come before its entries.</summary>
    public const int CellHeaderBytes = 48;

    /// <summary>How many bytes one entry of a cell takes.</summary>
    public const int EntryBytes = 16;

    /// <summary>The third and fifth words of every cell's header.</summary>
    public const uint CellHeaderStride = 32;

    /// <summary>
    /// Base animation slot index for slice-local Drifter cutscene animations in <c>STG/STGMAP.BIN</c> block 17
    /// (<c>SCUS_972.03 0x001613C0</c>: <c>2016 / 36 = 56</c>). Slots <c>0..46</c> come from <c>STG/STGANM.BIN</c>.
    /// </summary>
    public const int SliceCutsceneAnimBaseSlot = 56;

    /// <summary>How many bytes of a block's table are read.</summary>
    private const int TableBytes = 4096;

    /// <summary>The file the map is read from.</summary>
    public string Path { get; }

    /// <summary>The size of the map image, in bytes.</summary>
    public long Length { get; }

    /// <summary>The slices the map file is cut into, in the order the retail executable names them.</summary>
    public IReadOnlyList<Wild3MapSlice> Slices { get; }

    /// <summary>Reads the map file, using the retail executable's own table of its slices.</summary>
    public Wild3Map(string path, Wild3Executable executable)
    {
        Path = path;
        var slices = new List<Wild3MapSlice>();
        using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Length = reader.Length;
            IReadOnlyList<uint> starts = executable.MapSlices;
            for (int index = 0; index < starts.Count; index++)
            {
                long start = starts[index];
                long end = index + 1 < starts.Count ? starts[index + 1] : Length;
                reader.Seek(start, SeekOrigin.Begin);
                var table = new byte[TableBytes];
                int read = reader.Read(table, 0, table.Length);
                var blocks = new List<uint>();
                for (int word = 0; (word + 1) * 4 <= read; word++)
                {
                    uint address = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(word * 4));
                    if (address == 0) break;
                    blocks.Add(address);
                }
                slices.Add(new Wild3MapSlice(index, start, end - start, blocks));
            }
        }
        Slices = slices;
    }

    /// <summary>
    /// Where a block of a slice begins in the file, or -1 when the address is not in the slice. A slice's addresses
    /// count from the base of the map image, so the block lies that far into the slice.
    /// </summary>
    private long OffsetOf(Wild3MapSlice slice, uint address) =>
        address < Base || address - Base >= (uint)slice.Length ? -1 : slice.Offset + (address - Base);

    /// <summary>How long a block of a slice is: until the next block begins, or until the slice ends.</summary>
    private long BlockLength(Wild3MapSlice slice, int index)
    {
        long offset = OffsetOf(slice, slice.Blocks[index]);
        if (offset < 0) return 0;
        long end = index + 1 < slice.Blocks.Count ? OffsetOf(slice, slice.Blocks[index + 1]) : slice.Offset + slice.Length;
        if (end < 0) end = slice.Offset + slice.Length;
        return end - offset;
    }

    /// <summary>The bytes of one block of a slice.</summary>
    /// <summary>
    /// The slice's own walking camera, block 1's halfwords 4 to 6: the pitch in 4096ths of a turn, the eye's distance
    /// from what it follows and the picture's focal length in pixels, the numbers hook 2021 takes. 744 slices hold
    /// (512, 1024, 1024), d01's rooms among them; Boot Hill's saloon holds (267, 760, 1024). Null when the block is
    /// short or a number is not positive.
    /// </summary>
    /// <summary>
    /// Decodes the complete 64-byte retail stage slice environment header from block 1 (<c>0x00663F50..0x00663F8E</c>):
    /// walking camera, character/object light tints, whole-screen tint, PS2 GS <c>FOGCOL</c> RGB and distance divisor
    /// (<c>0x00163FF0</c>), stage effect slot, initial camera yaw (<c>0x0013CAB4</c>), surface SFX kind (<c>0x00138BF0</c>),
    /// and room floor number (<c>FLOOR:%03d</c> at <c>0x002628B8</c>).
    /// </summary>
    /// <summary>
    /// Returns the number of slice-local Drifter cutscene animations in <c>STG/STGMAP.BIN</c> block 17
    /// (<c>SCUS_972.03 0x00161394..0x0016145C</c>) for <paramref name="drifterIndex"/> (<c>0..3</c>: Virginia, Jet, Clive, Gallows).
    /// Block 17 stores 4 zero-terminated lists of <c>(animOffset, metaOffset)</c> pairs loaded into slots <c>56 + k</c>.
    /// </summary>
    public int SliceDrifterAnimCount(Wild3MapSlice slice, int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3 || slice.Blocks.Count <= 17) return 0;
        byte[] b17 = Block(slice, 17);
        if (b17.Length <= 32) return 0;
        int idx = 0;
        for (int d = 0; d <= drifterIndex; d++)
        {
            int count = 0;
            while ((idx + 1) * 4 <= b17.Length)
            {
                uint o0 = BinaryPrimitives.ReadUInt32LittleEndian(b17.AsSpan(idx * 4, 4));
                if (o0 == 0)
                {
                    idx++;
                    break;
                }
                if ((idx + 2) * 4 > b17.Length) break;
                uint o1 = BinaryPrimitives.ReadUInt32LittleEndian(b17.AsSpan((idx + 1) * 4, 4));
                idx += 2;
                if (o0 > 0 && o1 > o0 && o1 <= (uint)b17.Length) count++;
            }
            if (d == drifterIndex) return count;
        }
        return 0;
    }

    /// <summary>
    /// Reads the raw packed <c>213/ANM</c> cutscene animation track and frame count for <paramref name="drifterIndex"/>
    /// (<c>0..3</c>) at retail slot <paramref name="animId"/> (<c>&gt;= 56</c>) from <c>STG/STGMAP.BIN</c> block 17
    /// (<c>SCUS_972.03 0x00161394..0x0016145C</c>).
    /// </summary>
    public bool TryReadSliceDrifterAnim(Wild3MapSlice slice, int drifterIndex, int animId, out byte[] packedAnim, out int frameCount)
    {
        packedAnim = [];
        frameCount = 0;
        int localIndex = animId - SliceCutsceneAnimBaseSlot;
        if (drifterIndex < 0 || drifterIndex > 3 || localIndex < 0 || slice.Blocks.Count <= 17) return false;
        byte[] b17 = Block(slice, 17);
        if (b17.Length <= 32) return false;
        int idx = 0;
        for (int d = 0; d <= drifterIndex; d++)
        {
            int k = 0;
            while ((idx + 1) * 4 <= b17.Length)
            {
                uint o0 = BinaryPrimitives.ReadUInt32LittleEndian(b17.AsSpan(idx * 4, 4));
                if (o0 == 0)
                {
                    idx++;
                    break;
                }
                if ((idx + 2) * 4 > b17.Length) return false;
                uint o1 = BinaryPrimitives.ReadUInt32LittleEndian(b17.AsSpan((idx + 1) * 4, 4));
                idx += 2;
                if (o0 == 0 || o1 <= o0 || o1 > (uint)b17.Length) continue;
                if (d == drifterIndex && k == localIndex)
                {
                    int len = (int)(o1 - o0);
                    if (len < 24) return false;
                    byte[] raw = b17.AsSpan((int)o0, len).ToArray();
                    var block = new Wild3PackedBlock(raw);
                    if (!block.TryExpand(out byte[] unpacked, out _)) return false;
                    if (unpacked.Length < 16 || unpacked[0] != (byte)'2' || unpacked[1] != (byte)'1' || unpacked[2] != (byte)'3'
                        || unpacked[9] != (byte)'A' || unpacked[10] != (byte)'N' || unpacked[11] != (byte)'M')
                        return false;
                    frameCount = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(unpacked.AsSpan(6, 2)));
                    packedAnim = raw;
                    return true;
                }
                k++;
            }
        }
        return false;
    }

    /// <summary>
    /// Decodes all retail facial/dynamic texture animation slots in <c>STG/STGMAP.BIN</c> block 19
    /// (<c>SCUS_972.03 0x001C448C..0x001E0998</c>, 136 slices / 369 slots across the disc). Each slot pairs a
    /// 20-sequence descriptor (<c>blk19[slot * 4]</c>) with a 256x256 8bpp texture sheet (<c>blk19[64 + slot * 4]</c>).
    /// </summary>
    public IReadOnlyList<Wild3DynamicTextureSlot> DynamicTextureSlots(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 19) return [];
        byte[] b19 = Block(slice, 19);
        if (b19.Length < 80) return [];
        var result = new List<Wild3DynamicTextureSlot>();
        for (int slot = 0; slot < 16; slot++)
        {
            int dOffPos = slot * 4;
            int tOffPos = 64 + slot * 4;
            if (tOffPos + 4 > b19.Length) break;
            int dOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(b19.AsSpan(dOffPos, 4));
            int tOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(b19.AsSpan(tOffPos, 4));
            if (dOff <= 0 || dOff + 16 > b19.Length || tOff <= 0 || tOff + 65536 > b19.Length) continue;
            int seqRel = (int)BinaryPrimitives.ReadUInt32LittleEndian(b19.AsSpan(dOff, 4));
            int kfRel = (int)BinaryPrimitives.ReadUInt32LittleEndian(b19.AsSpan(dOff + 4, 4));
            if (seqRel != 0x10 || kfRel <= seqRel || dOff + kfRel > b19.Length) continue;
            int seqCount = (kfRel - seqRel) / 4;
            var seqs = new Wild3DynamicTextureSequence[seqCount];
            int maxKf = 0;
            for (int si = 0; si < seqCount; si++)
            {
                ushort cnt = BinaryPrimitives.ReadUInt16LittleEndian(b19.AsSpan(dOff + seqRel + si * 4, 2));
                ushort start = BinaryPrimitives.ReadUInt16LittleEndian(b19.AsSpan(dOff + seqRel + si * 4 + 2, 2));
                seqs[si] = new Wild3DynamicTextureSequence(cnt, start);
                if (start + cnt > maxKf) maxKf = start + cnt;
            }
            int availKf = Math.Max(0, (b19.Length - (dOff + kfRel)) / 4);
            int kfCount = Math.Min(maxKf, availKf);
            var kfs = new Wild3DynamicTextureKeyframe[kfCount];
            for (int ki = 0; ki < kfCount; ki++)
            {
                ushort dur = BinaryPrimitives.ReadUInt16LittleEndian(b19.AsSpan(dOff + kfRel + ki * 4, 2));
                ushort tile = BinaryPrimitives.ReadUInt16LittleEndian(b19.AsSpan(dOff + kfRel + ki * 4 + 2, 2));
                kfs[ki] = new Wild3DynamicTextureKeyframe(dur, tile);
            }
            result.Add(new Wild3DynamicTextureSlot(slot, tOff, seqs, kfs));
        }
        return result;
    }

    /// <summary>
    /// Decodes a <c>STG/STGMAP.BIN</c> block 19 256x256 8bpp dynamic/facial texture sheet into RGBA8 pixels using
    /// the slice's CSM1-unswizzled palette <paramref name="paletteIndex"/> from block 21.
    /// </summary>
    public Wild3StageTexture? DecodeDynamicTextureSheet(Wild3MapSlice slice, int slotIndex, int paletteIndex = 0)
    {
        if (slice.Blocks.Count <= 21 || slotIndex < 0 || slotIndex >= 16) return null;
        IReadOnlyList<Wild3DynamicTextureSlot> slots = DynamicTextureSlots(slice);
        Wild3DynamicTextureSlot? found = null;
        for (int i = 0; i < slots.Count; i++) if (slots[i].SlotIndex == slotIndex) { found = slots[i]; break; }
        if (found is null) return null;
        byte[] b19 = Block(slice, 19);
        byte[] palBlock = Block(slice, 21);
        if (found.SheetOffset + 65536 > b19.Length || palBlock.Length < 1024) return null;
        int palCount = palBlock.Length / 1024;
        int palIdx = Math.Clamp(paletteIndex, 0, palCount - 1);
        ReadOnlySpan<byte> pal = palBlock.AsSpan(palIdx * 1024, 1024);
        byte[] rgba = new byte[256 * 256 * 4];
        for (int p = 0; p < 65536; p++)
        {
            int ci = b19[found.SheetOffset + p];
            // PS2 CSM1 CLUT unswizzle: swap bits 3 and 4 of palette index (blocks of 8). 
            int csm = (ci & 0xE7) | ((ci & 0x08) << 1) | ((ci & 0x10) >> 1);
            int po = csm * 4;
            int dst = p * 4;
            rgba[dst] = pal[po];
            rgba[dst + 1] = pal[po + 1];
            rgba[dst + 2] = pal[po + 2];
            rgba[dst + 3] = (byte)Math.Min(255, pal[po + 3] * 2);
        }
        return new Wild3StageTexture(slotIndex, 256, 256, rgba);
    }

    /// <summary>
    /// Decodes one linear 64x64 8bpp facial/dynamic tile (<paramref name="tileIndex"/> in <c>0..15</c>, byte offset
    /// <c>SheetOffset + tileIndex * 4096</c>, <c>SCUS_972.03 0x001E07C8..0x001E07D8</c>) from <c>STG/STGMAP.BIN</c>
    /// block 19 into 64x64 RGBA8 bytes using the slice's CSM1-unswizzled block 21 palette.
    /// </summary>
    public byte[]? DecodeDynamicTextureTile(Wild3MapSlice slice, int slotIndex, int tileIndex, int paletteIndex = 0)
    {
        if (slice.Blocks.Count <= 21 || slotIndex < 0 || slotIndex >= 16 || tileIndex < 0 || tileIndex >= 16) return null;
        IReadOnlyList<Wild3DynamicTextureSlot> slots = DynamicTextureSlots(slice);
        Wild3DynamicTextureSlot? found = null;
        for (int i = 0; i < slots.Count; i++) if (slots[i].SlotIndex == slotIndex) { found = slots[i]; break; }
        if (found is null) return null;
        byte[] b19 = Block(slice, 19);
        byte[] palBlock = Block(slice, 21);
        int srcOff = found.SheetOffset + tileIndex * 4096;
        if (srcOff + 4096 > b19.Length || palBlock.Length < 1024) return null;
        int palCount = palBlock.Length / 1024;
        int palIdx = Math.Clamp(paletteIndex, 0, palCount - 1);
        ReadOnlySpan<byte> pal = palBlock.AsSpan(palIdx * 1024, 1024);
        byte[] rgba = new byte[64 * 64 * 4];
        for (int p = 0; p < 4096; p++)
        {
            int ci = b19[srcOff + p];
            int csm = (ci & 0xE7) | ((ci & 0x08) << 1) | ((ci & 0x10) >> 1);
            int po = csm * 4;
            int dst = p * 4;
            rgba[dst] = pal[po];
            rgba[dst + 1] = pal[po + 1];
            rgba[dst + 2] = pal[po + 2];
            rgba[dst + 3] = (byte)Math.Min(255, pal[po + 3] * 2);
        }
        return rgba;
    }

    /// <summary>
    /// Samples the active 64x64 facial/dynamic tile index (<c>0..15</c>) for <paramref name="sequenceIndex"/>
    /// at 60Hz frame <paramref name="elapsedFrames"/> per <c>SCUS_972.03 0x001E09E0..0x001E0B5C</c>:
    /// sequence <c>0</c> loops indefinitely (eye-blink idle); sequences <c>&gt; 0</c> hold their final tile.
    /// </summary>
    public static ushort SampleDynamicTextureTile(Wild3DynamicTextureSlot slot, int sequenceIndex, int elapsedFrames)
    {
        if (slot.Sequences.Count == 0 || slot.Keyframes.Count == 0) return 0;
        int si = Math.Clamp(sequenceIndex, 0, slot.Sequences.Count - 1);
        Wild3DynamicTextureSequence seq = slot.Sequences[si];
        if (seq.KeyframeCount == 0 || seq.StartKeyframe >= slot.Keyframes.Count) return 0;
        int count = Math.Min((int)seq.KeyframeCount, slot.Keyframes.Count - seq.StartKeyframe);
        int totalFrames = 0;
        for (int i = 0; i < count; i++) totalFrames += Math.Max(1, (int)slot.Keyframes[seq.StartKeyframe + i].DurationFrames);
        int f = Math.Max(0, elapsedFrames);
        if (si == 0 && totalFrames > 0) f %= totalFrames;
        int accum = 0;
        for (int i = 0; i < count; i++)
        {
            Wild3DynamicTextureKeyframe kf = slot.Keyframes[seq.StartKeyframe + i];
            accum += Math.Max(1, (int)kf.DurationFrames);
            if (f < accum) return kf.TileIndex;
        }
        return slot.Keyframes[seq.StartKeyframe + count - 1].TileIndex;
    }

    /// <summary>
    /// Decodes the active slice's own <c>"215"</c> collision walkmesh cells (<c>961/962</c> slices, <c>1,193,213</c>
    /// collision triangles) with exact <see cref="Wild3StageCell.CollisionTriangles"/> and surface override attributes.
    /// </summary>
    public IReadOnlyList<Wild3StageCell> ReadSliceCollisionCells(Wild3MapSlice slice)
    {
        int limit = Math.Min(22, slice.Blocks.Count);
        for (int bi = 0; bi < limit; bi++)
        {
            byte[] blk = Block(slice, bi);
            if (blk.Length < 8) continue;
            var packed = new Wild3PackedBlock(blk);
            if (packed.TryExpand(out byte[] expanded, out _)
                && expanded.Length >= 52
                && expanded[0] == (byte)'2' && expanded[1] == (byte)'1' && expanded[2] == (byte)'5' && expanded[3] == 0)
            {
                return Wild3StageCell.Read(expanded, skipEmptyCells: true);
            }
        }
        return [];
    }

    public IReadOnlyList<Wild3StageCell> ReadSliceCollisionCells(int sliceIndex) =>
        sliceIndex >= 0 && sliceIndex < Slices.Count ? ReadSliceCollisionCells(Slices[sliceIndex]) : [];

    public Wild3StageEnvironment StageEnvironment(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 1) return Wild3StageEnvironment.Default;
        byte[] head = Block(slice, 1);
        if (head.Length < 14) return Wild3StageEnvironment.Default;
        static float TintChannel(ReadOnlySpan<byte> span)
        {
            short raw = BinaryPrimitives.ReadInt16LittleEndian(span);
            if (raw == 4096) raw = 100;
            return Math.Clamp(raw / 100f, 0f, 2f);
        }
        int pitch = BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(8));
        int distance = BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(10));
        int focal = BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(12));
        int targetOffsetY = head.Length >= 16 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(14)) : 0;
        float cr = head.Length >= 24 ? TintChannel(head.AsSpan(18)) : 1f;
        float cg = head.Length >= 24 ? TintChannel(head.AsSpan(20)) : 1f;
        float cb = head.Length >= 24 ? TintChannel(head.AsSpan(22)) : 1f;
        float or1 = head.Length >= 30 ? TintChannel(head.AsSpan(24)) : 1f;
        float og1 = head.Length >= 30 ? TintChannel(head.AsSpan(26)) : 1f;
        float ob1 = head.Length >= 30 ? TintChannel(head.AsSpan(28)) : 1f;
        int sr = head.Length >= 44 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(38)) : 0;
        int sg = head.Length >= 44 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(40)) : 0;
        int sb = head.Length >= 44 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(42)) : 0;
        int fogR = head.Length >= 56 ? Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(48)), 0, 255) : 0;
        int fogG = head.Length >= 56 ? Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(50)), 0, 255) : 0;
        int fogB = head.Length >= 56 ? Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(52)), 0, 255) : 0;
        int fogDiv = head.Length >= 56 ? Math.Max(0, (int)BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(54))) : 0;
        int effectId = head.Length >= 58 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(56)) : 0;
        int initYaw = head.Length >= 60 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(58)) : 0;
        int surfaceKind = head.Length >= 62 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(60)) : 0;
        int floorNum = head.Length >= 64 ? BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(62)) : 0;
        return new Wild3StageEnvironment(
            pitch, distance, focal, targetOffsetY,
            cr, cg, cb, or1, og1, ob1,
            sr, sg, sb,
            fogR, fogG, fogB, fogDiv,
            effectId, initYaw, surfaceKind, floorNum);
    }

    public (int Pitch, int Distance, int Focal)? FieldCamera(Wild3MapSlice slice)
    {
        Wild3StageEnvironment env = StageEnvironment(slice);
        return env.HasCamera ? (env.CameraPitch, env.CameraDistance, env.CameraFocal) : null;
    }

    /// <summary>
    /// The slice's character light tint, block 1's halfwords 9 to 11 (<c>0x663F62..0x663F66</c>): the executable
    /// (<c>0x164DF8..0x164EC8</c>) maps the sentinel <c>4096</c> (<c>0x1000</c>) to <c>100</c> and divides each
    /// channel by <c>100.0f</c> before writing it to the four Drifter actors. Returns <c>(1, 1, 1)</c> when block 1
    /// is short.
    /// </summary>
    public (float R, float G, float B) CharacterLightTint(Wild3MapSlice slice)
    {
        Wild3StageEnvironment env = StageEnvironment(slice);
        return (env.CharacterTintR, env.CharacterTintG, env.CharacterTintB);
    }

    /// <summary>
    /// The slice's NPC/object light tint, block 1's halfwords 12 to 14 (<c>0x663F68..0x663F6C</c>): the executable
    /// (<c>0x1C45B8..0x1C4674</c>) applies the same <c>4096 -&gt; 100</c>, <c>/ 100.0f</c> rule to non-Drifter actors.
    /// Returns <c>(1, 1, 1)</c> when block 1 is short.
    /// </summary>
    public (float R, float G, float B) ObjectLightTint(Wild3MapSlice slice)
    {
        Wild3StageEnvironment env = StageEnvironment(slice);
        return (env.ObjectTintR, env.ObjectTintG, env.ObjectTintB);
    }

    /// <summary>
    /// The slice's whole-screen tint RGB, block 1's halfwords 19 to 21 (<c>0x663F76..0x663F7A</c>): the executable
    /// (<c>0x16499C..0x164A30</c>) writes them to <c>0x6690D0..0x6690D8</c>, which <c>0x140FC0</c> draws as a screen
    /// tint whenever any channel is non-zero. Returns <c>(0, 0, 0)</c> when block 1 is short.
    /// </summary>
    public (int R, int G, int B) ScreenTint(Wild3MapSlice slice)
    {
        Wild3StageEnvironment env = StageEnvironment(slice);
        return (env.ScreenTintR, env.ScreenTintG, env.ScreenTintB);
    }

    private const int EncounterHeaderBytes = 80;
    private const int EncounterGroupHeaderBytes = 16;

    /// <summary>
    /// Reads the regular field encounter block. Its first group follows the sixteen offsets and eight settings.
    /// A block with a different layout has no regular field encounter settings.
    /// </summary>
    private ReadOnlySpan<byte> FieldEncounterBlock(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 4) return [];
        byte[] block = Block(slice, 4);
        return block.Length >= EncounterHeaderBytes + EncounterGroupHeaderBytes
            && BinaryPrimitives.ReadUInt32LittleEndian(block) == EncounterHeaderBytes ? block : [];
    }

    /// <summary>
    /// The formations a random battle in the slice draws from. Block 4 (the executable's resource 904) opens with
    /// sixteen words, each the offset of an encounter group in the block; the executable's picker (0x1F6ED0) reads
    /// group 0 through 0x1F6D90: eight halfwords, then five lists each ended by -1, the first naming formations. It
    /// draws one of them evenly. Gob's Hideout's rooms name formations 175 to 180, one to three Gobs, as the longplay's
    /// battles there show (14:42). Empty when the block is short or names none.
    /// </summary>
    public IReadOnlyList<int> EncounterFormations(Wild3MapSlice slice, int groupIndex = 0)
    {
        ReadOnlySpan<byte> block = FieldEncounterBlock(slice);
        if (block.IsEmpty || groupIndex < 0 || groupIndex >= 16) return [];
        int groupOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(block[(groupIndex * 4)..]);
        if (groupOffset < EncounterHeaderBytes || groupOffset + EncounterGroupHeaderBytes > block.Length) return [];
        var formations = new List<int>();
        for (int at = groupOffset + EncounterGroupHeaderBytes; at + 2 <= block.Length; at += 2)
        {
            short formation = BinaryPrimitives.ReadInt16LittleEndian(block[at..]);
            if (formation == -1) return formations;
            if (formation < 0 || formation >= Wild3Executable.FormationCount) return [];
            formations.Add(formation);
        }
        return [];
    }

    /// <summary>
    /// The slice's encounter rate: block 4's settings 1 and 2 (halfwords 33 and 34). The executable (0x1F7F68) fills a
    /// gauge as the player moves and, each time it passes <c>Threshold</c>, sets it back to 90, counts one more pass
    /// and brings a battle when a number drawn below <c>Odds</c> falls under the count. Gob's Hideout's rooms hold 400
    /// or 500, and 100. Null when the block is short.
    /// </summary>
    public (int Threshold, int Odds)? EncounterRate(Wild3MapSlice slice)
    {
        ReadOnlySpan<byte> table = FieldEncounterBlock(slice);
        return table.IsEmpty ? null : (BinaryPrimitives.ReadInt16LittleEndian(table[66..]), BinaryPrimitives.ReadInt16LittleEndian(table[68..]));
    }

    /// <summary>
    /// The four weights a random battle's opening is drawn by: group 0's first four halfwords (0x1F6D90 keeps their
    /// running sums). Gob's Hideout's rooms hold 95, 0, 5 and 0. Null when the block is short.
    /// </summary>
    public Wild3EncounterOpenings? EncounterOpenings(Wild3MapSlice slice)
    {
        ReadOnlySpan<byte> block = FieldEncounterBlock(slice);
        if (block.IsEmpty) return null;
        ReadOnlySpan<byte> head = block[EncounterHeaderBytes..];
        return new Wild3EncounterOpenings(
            BinaryPrimitives.ReadInt16LittleEndian(head), BinaryPrimitives.ReadInt16LittleEndian(head[2..]),
            BinaryPrimitives.ReadInt16LittleEndian(head[4..]), BinaryPrimitives.ReadInt16LittleEndian(head[6..]));
    }

    /// <summary>
    /// The encounter area the slice belongs to: block 4's halfword 32, the first halfword after the sixteen group
    /// offsets. It matches the arena the slice's script battles name (Gob's Hideout's ambush is arena 6).
    /// A dungeon's slices share one number (Gob's Hideout's rooms hold 6, Clive's 4, Gallows's 7). Towns, the train,
    /// room 7 and the hideout's boss room hold 1, and the first slices 0: no random battle comes there, as none does in
    /// the longplay's room 7 (578 to 590 s). -1 when the block is short.
    /// </summary>
    public int EncounterArea(Wild3MapSlice slice)
    {
        ReadOnlySpan<byte> table = FieldEncounterBlock(slice);
        return table.IsEmpty ? -1 : BinaryPrimitives.ReadInt16LittleEndian(table[64..]);
    }

    /// <summary>Header size of Slice 204 Block 4 (64 uint32 pointers + 16-byte settings header = <c>0x110</c>).</summary>
    public const int OverworldEncounterHeaderBytes = 0x110;

    /// <summary>First quad index in Slice 204 Block 4 belonging to Sea of Sand Sandcraft zones (<c>SCUS_972.03 0x001F7560</c>).</summary>
    public const int OverworldSandcraftQuadStart = 253;

    /// <summary>Region slot used by <c>SCUS_972.03 0x001F754C</c> while flying Lombardia.</summary>
    public const int OverworldLombardiaRegion = 51;

    private Wild3OverworldEncounterQuad[]? _cachedOverworldQuads;
    private byte[]? _cachedOverworldEncounterBlock;

    private ReadOnlySpan<byte> OverworldEncounterBlock()
    {
        if (_cachedOverworldEncounterBlock is not null) return _cachedOverworldEncounterBlock;
        if (WorldMapPinSliceIndex >= Slices.Count) return [];
        Wild3MapSlice slice = Slices[WorldMapPinSliceIndex];
        if (slice.Blocks.Count <= 4) return [];
        byte[] block = Block(slice, 4);
        if (block.Length < OverworldEncounterHeaderBytes + EncounterGroupHeaderBytes
            || BinaryPrimitives.ReadUInt32LittleEndian(block) != OverworldEncounterHeaderBytes)
            return [];
        _cachedOverworldEncounterBlock = block;
        return block;
    }

    private static Wild3EncounterGroup? ParseEncounterGroup(ReadOnlySpan<byte> block, int groupOffset)
    {
        if (groupOffset < 0 || groupOffset + EncounterGroupHeaderBytes > block.Length) return null;
        var openings = new Wild3EncounterOpenings(
            BinaryPrimitives.ReadInt16LittleEndian(block[groupOffset..]),
            BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 2)..]),
            BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 4)..]),
            BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 6)..]));
        short w0 = BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 8)..]);
        short w1 = BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 10)..]);
        short w2 = BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 12)..]);
        short w3 = BinaryPrimitives.ReadInt16LittleEndian(block[(groupOffset + 14)..]);
        var lists = new IReadOnlyList<int>[5];
        int at = groupOffset + EncounterGroupHeaderBytes;
        for (int li = 0; li < 5; li++)
        {
            var list = new List<int>();
            while (at + 2 <= block.Length)
            {
                short f = BinaryPrimitives.ReadInt16LittleEndian(block[at..]);
                at += 2;
                if (f == -1) break;
                if (f >= 0 && f < Wild3Executable.FormationCount)
                    list.Add(f);
            }
            lists[li] = list;
        }
        return new Wild3EncounterGroup(openings, w0, w1, w2, w3, lists);
    }

    /// <summary>Decodes one regular dungeon/field encounter group with all five <c>L0..L4</c> lists (<c>0x001F6D90</c>).</summary>
    public Wild3EncounterGroup? EncounterGroup(Wild3MapSlice slice, int groupIndex = 0)
    {
        ReadOnlySpan<byte> block = FieldEncounterBlock(slice);
        if (block.IsEmpty || groupIndex < 0 || groupIndex >= 16) return null;
        int groupOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(block[(groupIndex * 4)..]);
        return groupOffset >= EncounterHeaderBytes ? ParseEncounterGroup(block, groupOffset) : null;
    }

    /// <summary>Retail Filgaia Overworld encounter rate from Slice 204 Block 4 settings (<c>500, 100</c>).</summary>
    public (int Threshold, int Odds)? OverworldEncounterRate()
    {
        ReadOnlySpan<byte> block = OverworldEncounterBlock();
        if (block.IsEmpty) return null;
        return (
            BinaryPrimitives.ReadInt16LittleEndian(block[(OverworldEncounterHeaderBytes - 14)..]),
            BinaryPrimitives.ReadInt16LittleEndian(block[(OverworldEncounterHeaderBytes - 12)..]));
    }

    /// <summary>Decodes all 301 Filgaia Overworld encounter quad polygons from Slice 204 Block 4 (<c>0x001F7450</c>).</summary>
    public IReadOnlyList<Wild3OverworldEncounterQuad> OverworldEncounterQuads()
    {
        if (_cachedOverworldQuads is not null) return _cachedOverworldQuads;
        ReadOnlySpan<byte> block = OverworldEncounterBlock();
        if (block.IsEmpty) return [];
        int start = (int)BinaryPrimitives.ReadUInt32LittleEndian(block);
        int end = (int)BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
        if (start != OverworldEncounterHeaderBytes || end <= start || end > block.Length) return [];
        var quads = new List<Wild3OverworldEncounterQuad>((end - start) / 18);
        for (int off = start; off + 18 <= end; off += 18)
        {
            short x0 = BinaryPrimitives.ReadInt16LittleEndian(block[off..]);
            short z0 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 2)..]);
            short x1 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 4)..]);
            short z1 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 6)..]);
            short x2 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 8)..]);
            short z2 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 10)..]);
            short x3 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 12)..]);
            short z3 = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 14)..]);
            short reg = BinaryPrimitives.ReadInt16LittleEndian(block[(off + 16)..]);
            if (x0 == -1 && z0 == -1) break;
            quads.Add(new Wild3OverworldEncounterQuad(x0, z0, x1, z1, x2, z2, x3, z3, reg));
        }
        _cachedOverworldQuads = quads.ToArray();
        return _cachedOverworldQuads;
    }

    /// <summary>
    /// Resolves the retail Filgaia Overworld encounter region (<c>1..51</c>) at PS2 world coordinates
    /// (<c>0..25600</c>) for <paramref name="transport"/> per <c>SCUS_972.03 0x001F7520</c> / <c>0x001F7450</c>.
    /// </summary>
    public int ResolveOverworldEncounterRegion(float worldX, float worldZ, Wild3Transport transport)
    {
        if (transport == Wild3Transport.Lombardia) return OverworldLombardiaRegion;
        IReadOnlyList<Wild3OverworldEncounterQuad> quads = OverworldEncounterQuads();
        if (quads.Count == 0) return -1;
        int start = transport == Wild3Transport.Sandcraft ? OverworldSandcraftQuadStart : 0;
        for (int i = start; i < quads.Count; i++)
            if (quads[i].Contains(worldX, worldZ))
                return quads[i].RegionId;
        return transport == Wild3Transport.Sandcraft ? 50 : 36;
    }

    /// <summary>Reads Filgaia Overworld encounter group <paramref name="regionId"/> (<c>1..51</c>) from Slice 204 Block 4.</summary>
    public Wild3EncounterGroup? OverworldEncounterGroup(int regionId)
    {
        ReadOnlySpan<byte> block = OverworldEncounterBlock();
        if (block.IsEmpty || regionId < 1 || regionId >= 60) return null;
        int groupOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(block[(regionId * 4)..]);
        return groupOffset >= OverworldEncounterHeaderBytes ? ParseEncounterGroup(block, groupOffset) : null;
    }

    /// <summary>
    /// Resolves the complete retail Filgaia Overworld encounter pool at (<paramref name="worldX"/>, <paramref name="worldZ"/>)
    /// for <paramref name="transport"/>, applying all dynamic <c>SCUS_972.03 0x001F76C8..0x001F7A20</c> story-flag
    /// injections (Lombardia Wyvern #156 / Sky UFO #155 / Mothership #154, Sandcraft UFO #157, Foot/Horse Creeping/Silent
    /// Chaos #929..932 &amp; Dune Canyon Diobarg #63).
    /// </summary>
    public (int RegionId, Wild3EncounterOpenings Openings, IReadOnlyList<int> Formations) ResolveOverworldEncounterPool(
        float worldX, float worldZ, Wild3Transport transport, Wild3World world, Wild3EncounterInitiative initiative, Random rng)
    {
        int regionId = ResolveOverworldEncounterRegion(worldX, worldZ, transport);
        Wild3EncounterGroup? group = OverworldEncounterGroup(regionId);
        Wild3EncounterOpenings openings = group?.Openings ?? new Wild3EncounterOpenings(100, 0, 0, 0);
        var pool = new List<int>();
        if (group is not null)
        {
            IReadOnlyList<int> baseList = group.SelectList(initiative, rng);
            for (int i = 0; i < baseList.Count; i++) pool.Add(baseList[i]);
        }

        if (transport == Wild3Transport.Lombardia)
        {
            if (world[2877] != 0 && world[124] == 0) pool.Add(156);   // Wyvern
            if (world[2445] != 0 && world[2450] == 0) pool.Add(155);  // Sky UFO
            if (world[2449] != 0 && world[2450] == 0) pool.Add(154);  // Mothership
        }
        else if (transport == Wild3Transport.Sandcraft)
        {
            if (world[2444] != 0 && world[2450] == 0) pool.Add(157);  // Sea of Sand UFO
        }
        else
        {
            if (world[2450] != 0 && regionId == 31)
            {
                pool.Add(929); pool.Add(930); pool.Add(931); pool.Add(932);
            }
            else
            {
                if (world[2446] != 0 && world[2450] == 0 && regionId == 31) pool.Add(932);
                if (world[2443] != 0 && world[2450] == 0) { pool.Add(929); pool.Add(930); pool.Add(931); }
            }
            if (world[2579] != 0 && world[2578] == 0 && regionId == 8) pool.Add(63); // Diobarg
        }
        return (regionId, openings, pool);
    }

    /// <summary>The slice's event points (block 2), each with its box from block 3.</summary>
    public IReadOnlyList<Wild3EventPoint> EventPoints(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 3) return [];
        byte[] points = Block(slice, 2), boxes = Block(slice, 3);
        var result = new List<Wild3EventPoint>();
        for (int at = 0; at + 32 <= points.Length; at += 32)
        {
            short entry = BinaryPrimitives.ReadInt16LittleEndian(points.AsSpan(at));
            if (entry <= 0) continue;
            short Half(int field) => entry * 16 + 16 <= boxes.Length ? BinaryPrimitives.ReadInt16LittleEndian(boxes.AsSpan(entry * 16 + field * 2)) : (short)0;
            short Point(int field) => BinaryPrimitives.ReadInt16LittleEndian(points.AsSpan(at + field * 2));
            result.Add(new Wild3EventPoint(
                entry, Point(1), Point(2), Point(3), Point(5),
                Half(0), Half(1), Half(2), Half(3), Half(4), Half(5),
                RotX: Point(4), RotZ: Point(6),
                AltX: Point(7), AltY: Point(8), AltZ: Point(9),
                AltRotX: Point(10), AltRotY: Point(11), AltRotZ: Point(12)));
        }
        return result;
    }

    /// <summary>
    /// Joins all 88 retail Filgaia World Map directory entries (<c>SCUS_972.03 0x002F0860</c>) against
    /// <c>STG/STGMAP.BIN</c> Slice 204 Block 2 (<see cref="WorldMapPinSliceIndex"/>) by <c>MapPinId</c>, returning
    /// each landmark's exact PS2 Filgaia <c>(X, Y, Z)</c> coordinates and retail name (<c>0x002D7158</c>).
    /// </summary>
    public IReadOnlyList<Wild3WorldMapPin> ResolveWorldMapPins(Wild3Executable executable, Wild3EventData? eventData = null)
    {
        if (WorldMapPinSliceIndex >= Slices.Count || executable.WorldMapDirectory.Count == 0) return [];
        IReadOnlyList<Wild3EventPoint> points = EventPoints(Slices[WorldMapPinSliceIndex]);
        var byPin = new Dictionary<int, Wild3EventPoint>(points.Count);
        foreach (Wild3EventPoint ep in points)
            byPin.TryAdd(ep.Entry, ep);
        Wild3EventImage? overworldImage = eventData is { Images.Count: > 0 } ? eventData.ImageAt(0) : null;
        Wild3EventVm? vm = overworldImage is not null ? new Wild3EventVm() : null;
        var resolved = new List<Wild3WorldMapPin>(executable.WorldMapDirectory.Count);
        foreach (Wild3WorldMapEntry entry in executable.WorldMapDirectory)
        {
            if (!byPin.TryGetValue(entry.MapPinId, out Wild3EventPoint ep)) continue;
            string name = entry.LocationNameIndex >= 0 && entry.LocationNameIndex < executable.FilgaiaLocations.Count
                ? executable.FilgaiaLocations[entry.LocationNameIndex]
                : $"Pin #{entry.MapPinId}";
            Wild3OverworldEntryTarget target = overworldImage is not null && vm is not null
                ? vm.InspectEntryTarget(overworldImage, entry.MapPinId)
                : new Wild3OverworldEntryTarget(entry.MapPinId, null);
            resolved.Add(new Wild3WorldMapPin(entry, name, ep.X, ep.Y, ep.Z, ep.Heading, target.Warp, target.BattleFormationId, target.BattleArenaId));
        }
        return resolved;
    }

    public byte[] Block(Wild3MapSlice slice, int index)
    {
        if (index < 0 || index >= slice.Blocks.Count)
            throw new ArgumentOutOfRangeException(nameof(index), $"Wild Arms 3's map slice {slice.Index} holds no block {index}.");
        long offset = OffsetOf(slice, slice.Blocks[index]);
        long length = BlockLength(slice, index);
        if (offset < 0 || length <= 0) return [];
        var bytes = new byte[length];
        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(bytes, 0, bytes.Length);
        if (read != bytes.Length) throw new EndOfStreamException($"Wild Arms 3's map slice {slice.Index} ends inside block {index}.");
        return bytes;
    }

    /// <summary>The models every slice's block 16 opens with, ahead of the models its actors name by slot.</summary>
    public const int SharedPoolModels = 7;

    /// <summary>
    /// The rigged model an actor with model slot <paramref name="modelSlot"/> wears in <paramref name="slice"/>, or
    /// null when the slot names no rigged model there.
    /// <para>
    /// Block 16's models are counted by their skeletons (sections that open <c>"216"</c>); each model's draw table
    /// sits just before its skeleton, its mesh and first animation just after. A model's animations follow its mesh
    /// two sections apart, each followed by a short section of its own: animation n is section
    /// <c>AnimationSection + 2n</c>. Every slice opens with the same
    /// <see cref="SharedPoolModels"/> empty models, so slot <c>s</c> is pool model <c>7 + s</c>, and block 0's
    /// 0x30-byte record <c>2 + 7 + s</c> (from 0x40) names its texture. Boot Hill's slice 161 carries Tesla in slot
    /// 18 and the Hobgobs from slot 19, each with a texture of its own.
    /// </para>
    /// </summary>
    public Wild3ActorModel? ActorModel(Wild3MapSlice slice, int modelSlot)
    {
        if (modelSlot < 0 || slice.Blocks.Count <= 16) return null;
        byte[] pool = Block(slice, 16);
        if (pool.Length < 8) return null;
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(pool);
        if (first < 8 || first % 4 != 0 || first >= (uint)pool.Length) return null;
        int sections = (int)(first / 4);
        int want = SharedPoolModels + modelSlot, model = 0;
        for (int i = 1; i + 2 < sections; i++)
        {
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(pool.AsSpan(i * 4));
            if (start + 8 > (uint)pool.Length || pool[start] != (byte)'2' || pool[start + 1] != (byte)'1' || pool[start + 2] != (byte)'6')
                continue;
            if (model++ != want) continue;
            byte[] textures = Block(slice, 0);
            int record = 0x40 + (2 + want) * 0x30;
            int texture = -1;
            int[]? slots = null;
            if (record < textures.Length)
            {
                int avail = Math.Min(0x30, textures.Length - record);
                int lastValid = -1;
                for (int k = 0; k < avail; k++)
                {
                    byte b = textures[record + k];
                    if (b < 0xFE)
                    {
                        if (texture < 0) texture = b;
                        lastValid = k;
                    }
                }
                if (lastValid >= 0)
                {
                    slots = new int[lastValid + 1];
                    for (int k = 0; k <= lastValid; k++)
                    {
                        byte b = textures[record + k];
                        slots[k] = b < 0xFE ? b : texture;
                    }
                }
                else
                {
                    texture = textures[record];
                }
            }
            return new Wild3ActorModel(i - 1, i, i + 1, i + 2, texture, slots);
        }
        return null;
    }

    /// <summary>
    /// The meshes a slice holds: the blocks and the pool sections that begin the way every mesh on the disc begins.
    /// <para>
    /// A slice keeps most of its areas in a pool: a block that opens with the size of its own table, the table being
    /// groups of five offsets, each naming one of the pool's sections. The sections tile the pool from its first
    /// offset onwards, and one of them is the area's mesh.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3PackedBlock> Meshes(Wild3MapSlice slice)
    {
        var meshes = new List<Wild3PackedBlock>();
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            long offset = OffsetOf(slice, slice.Blocks[index]);
            long length = BlockLength(slice, index);
            if (offset < 0 || length <= Wild3PackedBlock.SizeBytes) continue;
            byte[] head = Read(offset, Wild3PackedBlock.SizeBytes + Wild3PackedBlock.MeshHeader.Length);
            if (head.Length <= Wild3PackedBlock.SizeBytes) continue;
            if (Wild3PackedBlock.IsMeshHeader(head.AsSpan(Wild3PackedBlock.SizeBytes)))
            {
                meshes.Add(new Wild3PackedBlock(Read(offset, (int)length)));
                continue;
            }
            foreach ((uint section, uint size) in PoolSections(slice, index))
            {
                byte[] sectionHead = Read(offset + section, Wild3PackedBlock.SizeBytes + Wild3PackedBlock.MeshHeader.Length);
                if (sectionHead.Length <= Wild3PackedBlock.SizeBytes) continue;
                if (!Wild3PackedBlock.IsMeshHeader(sectionHead.AsSpan(Wild3PackedBlock.SizeBytes))) continue;
                meshes.Add(new Wild3PackedBlock(Read(offset + section, (int)size)));
            }
        }
        return meshes;
    }

    /// <summary>
    /// The meshes of an area, read as the disc writes them.
    /// <para>
    /// A mesh of an area is written in the disc's own ground format, the same format the stage's own ground is
    /// written in: a piece of geometry, and for every corner the place it stands at, the place it takes on the
    /// sheet it is drawn from and the colour it is drawn in.
    /// </para>
    /// <para>
    /// An area holds the stage's own props, and the world's own ground. The mesh of a prop stands at the origin:
    /// it says what the prop is made of, and not where the prop stands in the stage. The stage's own ground is
    /// not among these; the region's own mesh is it.
    /// </para>
    /// </summary>
    /// <summary>Computes world-space placements for each prop mesh in <paramref name="slice"/> from its <see cref="Objects"/> boxes or <see cref="Cells"/>.</summary>
    public IReadOnlyList<Wild3StagePropPlacement> PropPlacements(Wild3MapSlice slice)
    {
        IReadOnlyList<Wild3StageMesh> props = Props(slice);
        if (props.Count == 0) return [];
        IReadOnlyList<Wild3MapObject> objects = Objects(slice);
        IReadOnlyList<Wild3MapCell> cells = objects.Count == 0 ? Cells(slice) : [];
        var result = new List<Wild3StagePropPlacement>(props.Count);
        for (int i = 0; i < props.Count; i++)
        {
            if (i < objects.Count)
            {
                Wild3MapBox box = objects[i].Box;
                float cx = (box.Minimum.X + box.Maximum.X) * 0.5f;
                float cy = (box.Minimum.Y + box.Maximum.Y) * 0.5f;
                float cz = (box.Minimum.Z + box.Maximum.Z) * 0.5f;
                float ex = Math.Abs(box.Maximum.X - box.Minimum.X);
                float ey = Math.Abs(box.Maximum.Y - box.Minimum.Y);
                float ez = Math.Abs(box.Maximum.Z - box.Minimum.Z);
                result.Add(new Wild3StagePropPlacement(i, cx, cy, cz, ex, ey, ez));
            }
            else if (i < cells.Count)
            {
                Wild3MapVertex p = cells[i].Place;
                result.Add(new Wild3StagePropPlacement(i, p.X, p.Y, p.Z, 1f, 1f, 1f));
            }
            else
            {
                result.Add(new Wild3StagePropPlacement(i, 0f, 0f, 0f, 1f, 1f, 1f));
            }
        }
        return result;
    }

    public IReadOnlyList<Wild3StageMesh> Props(Wild3MapSlice slice)
    {
        var props = new List<Wild3StageMesh>();
        foreach (Wild3PackedBlock mesh in Meshes(slice))
            props.Add(Wild3StageMesh.Read(mesh.Expand()));
        return props;
    }

    /// <summary>
    /// The pictures a slice holds: the blocks that follow the slice's colour block, each with the
    /// colour table the disc gives it, in the order the disc holds them.
    /// <para>
    /// The colour tables of a slice live together in one block, and that block holds one table
    /// for each picture that follows it. The colour block is the one whose length is the length
    /// of a colour table times the number of blocks that follow it.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3PictureSheet> Pictures(Wild3MapSlice slice)
    {
        var pictures = new List<Wild3PictureSheet>();
        int colourBlock = -1;
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            int after = slice.Blocks.Count - index - 1;
            if (after <= 0) break;
            if (BlockLength(slice, index) != (long)Wild3PictureSheet.ColourBytes * after) continue;
            colourBlock = index;
            break;
        }
        if (colourBlock < 0) return pictures;
        byte[] tables = Block(slice, colourBlock);
        for (int index = colourBlock + 1; index < slice.Blocks.Count; index++)
        {
            int at = (index - colourBlock - 1) * Wild3PictureSheet.ColourBytes;
            if (at + Wild3PictureSheet.ColourBytes > tables.Length) break;
            var table = new byte[Wild3PictureSheet.ColourBytes];
            Array.Copy(tables, at, table, 0, table.Length);
            pictures.Add(new Wild3PictureSheet(Block(slice, index), table));
        }
        return pictures;
    }

    /// <summary>
    /// The sections a pool block of a slice holds, and how long each of them is. The pool's own table names the
    /// sections; the sections tile the pool from its first offset onwards, so each one reaches to the next.
    /// </summary>
    private IReadOnlyList<(uint Offset, uint Length)> PoolSections(Wild3MapSlice slice, int block)
    {
        var sections = new List<(uint, uint)>();
        long offset = OffsetOf(slice, slice.Blocks[block]);
        long length = BlockLength(slice, block);
        if (offset < 0 || length <= 4) return sections;
        byte[] table = Read(offset, (int)Math.Min(TableBytes, length));
        if (table.Length < 4) return sections;
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(table);
        if (size < 4 || size > length) return sections;
        int groups = (int)((size - 4) / 20);
        var offsets = new List<uint>();
        for (int group = 0; group < groups; group++)
        {
            int at = 4 + group * 5;
            if ((at + 5) * 4 > table.Length) break;
            for (int member = 0; member < 5; member++)
            {
                uint section = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan((at + member) * 4));
                if (section == 0 || section >= (uint)length) continue;
                offsets.Add(section);
            }
        }
        offsets.Sort();
        for (int index = 0; index < offsets.Count; index++)
        {
            uint end = index + 1 < offsets.Count ? offsets[index + 1] : (uint)length;
            sections.Add((offsets[index], end - offsets[index]));
        }
        return sections;
    }

    /// <summary>The bytes of a range of the file.</summary>
    private byte[] Read(long offset, int count)
    {
        if (offset < 0 || count <= 0) return [];
        var bytes = new byte[count];
        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(bytes, 0, count);
        if (read != count) Array.Resize(ref bytes, read);
        return bytes;
    }

    /// <summary>
    /// The blocks of a slice that describe a stage: the ones that begin with the tag "213" or "216". Every slice
    /// holds two of each, one for the stage's own data and one for the stage's objects.
    /// </summary>
    public IReadOnlyList<Wild3StageDescriptor> Descriptors(Wild3MapSlice slice)
    {
        var descriptors = new List<Wild3StageDescriptor>();
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            byte[] block = Block(slice, index);
            if (block.Length < 12) continue;
            if (block[3] != 0) continue;
            var tag = Encoding.ASCII.GetString(block, 0, 3);
            if (tag != "213" && tag != "216") continue;
            descriptors.Add(ReadDescriptor(tag, block));
        }
        return descriptors;
    }

    /// <summary>
    /// Reads one stage descriptor: the addresses it names inside the map image, and the numbers that follow them.
    /// </summary>
    private Wild3StageDescriptor ReadDescriptor(string tag, byte[] block)
    {
        var pointers = new List<uint>();
        int last = -1;
        for (int word = 0; (word + 1) * 4 <= block.Length; word++)
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(word * 4));
            if (value < Base || value - Base >= (uint)Length) continue;
            pointers.Add(value);
            last = word;
        }
        var values = new List<float>();
        for (int word = last + 1; (word + 1) * 4 <= block.Length; word++)
            values.Add(BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(word * 4)));
        return new Wild3StageDescriptor(tag, pointers, values);
    }

    /// <summary>
    /// The cells of a slice: the block that holds them is the one whose table names records that begin with a cell's
    /// header. A slice of the map holds one such block, and the world map's holds three hundred and seventy-two cells.
    /// </summary>
    public IReadOnlyList<Wild3MapCell> Cells(Wild3MapSlice slice)
    {
        IReadOnlyList<Wild3MapCell> best = [];
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            long length = BlockLength(slice, index);
            if (length < CellHeaderBytes) continue;
            IReadOnlyList<Wild3MapCell> cells = Wild3MapCell.Read(Block(slice, index));
            if (cells.Count > best.Count) best = cells;
        }
        return best;
    }

    /// <summary>
    /// The objects of a slice: the records that give an object's middle, its size and the points of its shape. They
    /// sit in the slice's geometry blocks, beside the stage's own mesh records.
    /// </summary>
    public IReadOnlyList<Wild3MapObject> Objects(Wild3MapSlice slice)
    {
        var objects = new List<Wild3MapObject>();
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            long length = BlockLength(slice, index);
            if (length < 4096) continue;
            byte[] block = Block(slice, index);
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(block);
            if (first == 0 || first >= (uint)length || first % 4 != 0) continue;
            int count = (int)(first / 4);
            for (int word = 0; word < count; word++)
            {
                uint at = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(word * 4));
                if (at == 0 || at > (uint)length - 48) continue;
                Wild3MapObject? found = ReadObject(block, (int)at, (int)length);
                if (found != null) objects.Add(found);
            }
        }
        return objects;
    }

    /// <summary>
    /// Reads an object's record when the bytes hold one: the middle and the radius as numbers, then the half of the
    /// box, then the count of the points and the points themselves.
    /// </summary>
    private static Wild3MapObject? ReadObject(byte[] block, int at, int length)
    {
        if (at < 0 || at + 48 > block.Length) return null;
        float minX = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at, 4));
        float maxX = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 4, 4));
        float minY = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 8, 4));
        float maxY = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 12, 4));
        float minZ = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 16, 4));
        float maxZ = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 20, 4));
        float fourth = BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at + 24, 4));
        if (!IsNumber(minX) || !IsNumber(maxX) || !IsNumber(minY) || !IsNumber(maxY)) return null;
        if (!IsNumber(minZ) || !IsNumber(maxZ) || !IsNumber(fourth)) return null;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + 28, 4));
        if (count == 0 || count > 256) return null;
        if (BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + 32, 4)) != 0x3F800000) return null;
        for (int word = 9; word <= 11; word++)
            if (BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at + word * 4, 4)) != 0) return null;
        if (at + 48 + (int)count * 32 > length) return null;
        var boxes = new List<Wild3MapBox>((int)count);
        for (uint entry = 0; entry < count; entry++)
        {
            int where = at + 48 + (int)entry * 32;
            boxes.Add(new Wild3MapBox(
                new Wild3MapVertex(
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 8, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 16, 4)),
                    1),
                new Wild3MapVertex(
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 4, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 12, 4)),
                    BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 20, 4)),
                    1),
                BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(where + 24, 4))));
        }
        return new Wild3MapObject(
            new Wild3MapBox(
                new Wild3MapVertex(minX, minY, minZ, 1),
                new Wild3MapVertex(maxX, maxY, maxZ, 1),
                fourth),
            boxes);
    }

    /// <summary>Whether a number the disc wrote is one the disc means as a number.</summary>
    private static bool IsNumber(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) < 1e7f;

    /// <summary>
    /// A stage's own numbers: the block that follows the stage's own descriptor, where the field's parameters are.
    /// The disc writes the world map's as a scale of -0.5, a field of 32500 by 12000 units and a count of its cells.
    /// </summary>
    public Wild3MapNumbers Values(Wild3MapSlice slice)
    {
        int descriptor = -1;
        for (int index = 0; index < slice.Blocks.Count; index++)
        {
            byte[] head = Head(slice, index, 4);
            if (head.Length < 4) continue;
            if (head[0] == (byte)'2' && head[1] == (byte)'1' && head[2] == (byte)'3' && head[3] == 0)
            {
                descriptor = index;
                break;
            }
        }
        if (descriptor < 0 || descriptor + 1 >= slice.Blocks.Count) return new Wild3MapNumbers([]);
        byte[] block = Block(slice, descriptor + 1);
        var words = new List<uint>();
        for (int word = 0; (word + 1) * 4 <= block.Length; word++)
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(word * 4));
            float number = BitConverter.Int32BitsToSingle(unchecked((int)value));
            if (float.IsNaN(number) || float.IsInfinity(number) || Math.Abs(number) > 1e6f) return new Wild3MapNumbers([]);
            words.Add(value);
        }
        return new Wild3MapNumbers(words);
    }

    /// <summary>
    /// The disc's stage records a block of a slice holds: a run of bytes each, each ended by the byte 0x7F. A block
    /// that holds no records gives none.
    /// </summary>
    public IReadOnlyList<Wild3StageRecord> Records(Wild3MapSlice slice, int index)
    {
        byte[] block = Block(slice, index);
        var records = new List<Wild3StageRecord>();
        int start = 0;
        for (int at = 0; at < block.Length; at++)
        {
            if (block[at] != Wild3StageContainer.RecordEnd) continue;
            records.Add(new Wild3StageRecord(block.AsMemory(start, at - start)));
            start = at + 1;
        }
        return records;
    }

    /// <summary>The first bytes of a block of a slice, without reading the whole block.</summary>
    public byte[] Head(Wild3MapSlice slice, int index, int count)
    {
        long offset = OffsetOf(slice, slice.Blocks[index]);
        long length = BlockLength(slice, index);
        if (offset < 0 || length <= 0) return [];
        int wanted = (int)Math.Min(count, length);
        var head = new byte[wanted];
        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(head, 0, wanted);
        if (read != wanted) Array.Resize(ref head, read);
        return head;
    }

    /// <summary>
    /// The slices of the map that hold the records a stage names.
    /// <para>
    /// The map holds every stage's geometry, and a stage's own descriptor names thirteen records of it. A record's
    /// address counts from the base of the map image, and the blocks of a slice count from the same base, so a
    /// record lies in the block of exactly one slice. The slices that hold the most of the records come first.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3MapSlice> SlicesOf(IReadOnlyList<uint> addresses)
    {
        var counts = new Dictionary<int, int>();
        foreach (Wild3MapSlice slice in Slices)
        {
            for (int index = 0; index < slice.Blocks.Count; index++)
            {
                uint from = slice.Blocks[index];
                uint to = index + 1 < slice.Blocks.Count ? slice.Blocks[index + 1] : Base + (uint)slice.Length;
                int found = 0;
                foreach (uint address in addresses)
                    if (address >= from && address < to) found++;
                if (found == 0) continue;
                counts[slice.Index] = counts.TryGetValue(slice.Index, out int held) ? held + found : found;
            }
        }
        var slices = new List<Wild3MapSlice>();
        foreach (Wild3MapSlice slice in Slices)
            if (counts.ContainsKey(slice.Index)) slices.Add(slice);
        slices.Sort((left, right) => counts[right.Index].CompareTo(counts[left.Index]));
        return slices;
    }

    /// <summary>
    /// Decodes up to <paramref name="maxTextures"/> non-empty 8bpp PS2 stage textures from <paramref name="sliceIndex"/>
    /// (<c>sub[22 + k]</c> paired with its 256-colour CSM1-swizzled RGBA palette at <c>sub[21] + k * 1024</c>).
    /// </summary>
    public IReadOnlyList<Wild3StageTexture> DecodeStageTextures(int sliceIndex, int maxTextures = 16)
    {
        if (sliceIndex < 0 || sliceIndex >= Slices.Count || maxTextures <= 0) return [];
        Wild3MapSlice slice = Slices[sliceIndex];
        if (slice.Blocks.Count <= 22) return [];

        long palOff = OffsetOf(slice, slice.Blocks[21]);
        long palLen = BlockLength(slice, 21);
        int palCount = (int)(palLen / 1024);
        if (palOff < 0 || palCount <= 0) return [];

        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] palAll = new byte[palCount * 1024];
        reader.Seek(palOff, SeekOrigin.Begin);
        int pRead = 0;
        while (pRead < palAll.Length)
        {
            int n = reader.Read(palAll, pRead, palAll.Length - pRead);
            if (n <= 0) break;
            pRead += n;
        }
        if (pRead < 1024) return [];

        var scored = new List<(int Score, int Detail, Wild3StageTexture Tex)>();
        int texCount = slice.Blocks.Count - 22;
        for (int k = 0; k < texCount; k++)
        {
            long tOff = OffsetOf(slice, slice.Blocks[22 + k]);
            long tLen = BlockLength(slice, 22 + k);
            if (!TryReadStageTexturePixels(reader, tOff, tLen, isLastBlock: k == texCount - 1, out int w, out int h, out byte[] raw)
                || w * h < 0x1000)
                continue;

            bool nonZero = false;
            for (int i = 0; i < Math.Min(raw.Length, 512); i++)
            {
                if (raw[i] != 0) { nonZero = true; break; }
            }
            if (!nonZero) continue;

            int palBase = (k % palCount) * 1024;
            byte[] rgba = new byte[w * h * 4];
            long lumaSum = 0;
            long satSum = 0;
            long detailSum = 0;
            int prevLuma = 0;
            int litPixels = 0;
            for (int i = 0; i < w * h; i++)
            {
                int ci = raw[i];
                int blk = ci & 0x18;
                if (blk == 0x08) ci += 8;
                else if (blk == 0x10) ci -= 8;
                int pIdx = palBase + ci * 4;
                int dst = i * 4;
                byte r = palAll[pIdx];
                byte g = palAll[pIdx + 1];
                byte b = palAll[pIdx + 2];
                rgba[dst] = r;
                rgba[dst + 1] = g;
                rgba[dst + 2] = b;
                rgba[dst + 3] = (byte)Math.Min(255, palAll[pIdx + 3] * 2);
                int luma = r + g + b;
                lumaSum += luma;
                if (i > 0) detailSum += Math.Abs(luma - prevLuma);
                prevLuma = luma;
                int cMax = Math.Max(r, Math.Max(g, b));
                int cMin = Math.Min(r, Math.Min(g, b));
                satSum += cMax - cMin;
                if (luma >= 48) litPixels++;
            }
            int avgLuma = (int)(lumaSum / (3L * w * h));
            int avgSat = (int)(satSum / (w * h));
            int avgDetail = (int)(detailSum / (3L * w * h));
            int coveragePct = (int)((litPixels * 100L) / (w * h));
            if (avgLuma < 36 || coveragePct < 60) continue;
            // Prefer detailed tiled 128x128..256x256 stone/wood/sand surfaces; penalize smooth fog/gradients & neon FX sheets.
            int sizeBonus = (w <= 256 && h <= 256 && w >= 128) ? 500 : 100;
            int detailBonus = Math.Min(avgDetail * 10, 320);
            int satPenalty = avgSat > 95 ? (avgSat - 95) * 6 : 0;
            scored.Add((sizeBonus + detailBonus + coveragePct * 3 + avgLuma - satPenalty, avgDetail, new Wild3StageTexture(k, w, h, rgba)));
        }
        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        var result = new List<Wild3StageTexture>(Math.Min(maxTextures, scored.Count));
        for (int i = 0; i < scored.Count && result.Count < maxTextures; i++)
            if (scored[i].Detail >= 6)
                result.Add(scored[i].Tex);
        if (result.Count == 0)
            for (int i = 0; i < scored.Count && result.Count < maxTextures; i++)
                result.Add(scored[i].Tex);
        return result;
    }

    /// <summary>
    /// Decodes all active stage palette-cycling animations in <paramref name="slice"/> from block 0
    /// (<c>b0[0..63]</c> plus <c>b0[160] != 0xFF</c> default binding at <c>SCUS_972.03 0x0016308C</c>) and
    /// block 20 (<c>0x0014C090..0x0014C158</c>, up to 48 channels per animated texture across 951/962 slices).
    /// </summary>
    public IReadOnlyList<Wild3StagePaletteAnim> StagePaletteAnimations(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 21) return [];
        byte[] b0 = Block(slice, 0);
        byte[] b20 = Block(slice, 20);
        if (b0.Length < 164 || b20.Length < 16) return [];

        int firstOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(b20.AsSpan(0, 4));
        if (firstOff < 4 || firstOff > b20.Length || (firstOff & 3) != 0) return [];
        var entryOffsets = new List<int>(firstOff / 4);
        for (int i = 0; i < firstOff; i += 4)
        {
            int o = (int)BinaryPrimitives.ReadUInt32LittleEndian(b20.AsSpan(i, 4));
            if (o == 0) break;
            if (o > 0 && o < b20.Length) entryOffsets.Add(o);
        }
        if (entryOffsets.Count == 0) return [];

        Span<byte> animIds = stackalloc byte[64];
        b0.AsSpan(0, 64).CopyTo(animIds);
        if (b0[160] != 0xFF && b0[160] < 64)
            animIds[b0[160]] = 1;

        var parsedCache = new Dictionary<int, IReadOnlyList<Wild3PaletteAnimChannel>>();
        var result = new List<Wild3StagePaletteAnim>();
        for (int texIdx = 0; texIdx < 64; texIdx++)
        {
            int animId = animIds[texIdx];
            if (animId < 1 || animId > entryOffsets.Count) continue;
            if (!parsedCache.TryGetValue(animId, out IReadOnlyList<Wild3PaletteAnimChannel>? channels))
            {
                channels = ParsePaletteAnimChannels(b20, entryOffsets[animId - 1]);
                parsedCache[animId] = channels;
            }
            if (channels.Count > 0)
                result.Add(new Wild3StagePaletteAnim(texIdx, animId, channels));
        }
        return result;
    }

    /// <summary>
    /// Parses a retail <c>0x0014C090</c> palette-cycling animation stream (up to 48 channels of <c>(colorIndex, stepCount,
    /// [dur, r, g, b]...)</c>) shared by <c>STG/STGMAP.BIN</c> block 20 and <c>SCUS_972.03 0x00403390</c> (<c>SYS[2]</c> UI shimmer).
    /// </summary>
    public static IReadOnlyList<Wild3PaletteAnimChannel> ParsePaletteAnimChannels(ReadOnlySpan<byte> data, int offset = 0)
    {
        if (offset < 0 || offset >= data.Length) return [];
        int pos = offset;
        int chCount = Math.Min(48, (int)data[pos++]);
        var list = new List<Wild3PaletteAnimChannel>(chCount);
        for (int c = 0; c < chCount; c++)
        {
            if (pos + 2 > data.Length) break;
            byte colorIndex = data[pos];
            int stepCount = data[pos + 1];
            pos += 2;
            if (stepCount <= 0 || pos + stepCount * 4 > data.Length) break;
            var kfs = new Wild3PaletteAnimKeyframe[stepCount];
            int totalFrames = 0;
            for (int k = 0; k < stepCount; k++)
            {
                byte dur = data[pos];
                byte r = data[pos + 1];
                byte g = data[pos + 2];
                byte b = data[pos + 3];
                pos += 4;
                kfs[k] = new Wild3PaletteAnimKeyframe(dur, r, g, b);
                totalFrames += Math.Max(1, (int)dur);
            }
            list.Add(new Wild3PaletteAnimChannel(colorIndex, kfs, totalFrames));
        }
        return list;
    }

    /// <summary>
    /// Decodes all 3D billboard sprite animation banks stored in <c>STG/STGMAP.BIN</c> block 18 (<c>SCUS_972.03 0x00161EE0</c>,
    /// 344/962 slices — torch flames, steam clouds, magic runes, waterfall mist, and stage VFX), completing all 22/22 blocks of <c>STG/STGMAP.BIN</c>.
    /// </summary>
    public IReadOnlyList<Wild3SpriteAnimBank> StageSpriteAnimBanks(Wild3MapSlice slice)
    {
        if (slice.Blocks.Count <= 19) return [];
        byte[] b18 = Block(slice, 18);
        if (b18.Length < 16) return [];
        int first = (int)BinaryPrimitives.ReadUInt32LittleEndian(b18.AsSpan(0, 4));
        if (first < 4 || first > b18.Length || (first & 3) != 0) return [];

        var offs = new List<int>(first / 4);
        for (int i = 0; i < first; i += 4)
        {
            int o = (int)BinaryPrimitives.ReadUInt32LittleEndian(b18.AsSpan(i, 4));
            if (o > 0 && o < b18.Length) offs.Add(o);
        }
        if (offs.Count == 0) return [];

        var banks = new List<Wild3SpriteAnimBank>(offs.Count);
        for (int i = 0; i < offs.Count; i++)
        {
            int start = offs[i];
            int end = i + 1 < offs.Count ? offs[i + 1] : b18.Length;
            if (end <= start) continue;
            if (Wild3SpriteAnimBank.Parse(b18.AsSpan(start, end - start)) is { } bank)
                banks.Add(bank);
        }
        return banks;
    }

    /// <summary>
    /// Resolves the stage texture index in <paramref name="slice"/> whose unmapped effect sheet dimensions match
    /// <paramref name="bank"/>'s billboard quad UV bounds (e.g. Slice 7 tex 14 &amp; Slice 8 tex 10 64×64 torch flames).
    /// </summary>
    public int ResolveStageSpriteTextureIndex(Wild3MapSlice slice, Wild3SpriteAnimBank bank)
    {
        if (slice.Blocks.Count <= 22) return -1;
        byte[] b0 = Block(slice, 0);
        if (b0.Length < 3136 + 32) return -1;

        var usedByModels = new HashSet<int>();
        for (int row = 0; row < 64; row++)
        {
            int rStart = 64 + row * 48;
            if (rStart + 48 > b0.Length) break;
            for (int c = 0; c < 48; c++)
            {
                byte v = b0[rStart + c];
                if (v != 0xFF) usedByModels.Add(v);
            }
        }

        int texCount = Math.Min(64, slice.Blocks.Count - 22);
        int needU = Math.Max(16, bank.MaxU);
        int needV = Math.Max(16, bank.MaxV);
        int bestExact = -1;
        int bestFit = -1;
        for (int ti = 0; ti < texCount; ti++)
        {
            if (usedByModels.Contains(ti)) continue;
            int descOff = 3136 + ti * 32;
            if (descOff + 14 > b0.Length) break;
            int w = BinaryPrimitives.ReadUInt16LittleEndian(b0.AsSpan(descOff + 10, 2));
            int h = BinaryPrimitives.ReadUInt16LittleEndian(b0.AsSpan(descOff + 12, 2));
            if (w < needU || h < needV || w > 512 || h > 512) continue;
            if (w == needU && h == needV && bestExact < 0) bestExact = ti;
            if (bestFit < 0) bestFit = ti;
        }
        return bestExact >= 0 ? bestExact : bestFit;
    }

    /// <summary>
    /// Samples the active keyframe index and RGB color of a <c>STG/STGMAP.BIN</c> block 20 palette channel at 60Hz
    /// tick <paramref name="frameIndex"/> (<c>SCUS_972.03 0x0014C000</c>).
    /// </summary>
    public static (int StepIndex, byte R, byte G, byte B) SamplePaletteAnimChannel(Wild3PaletteAnimChannel channel, int frameIndex)
    {
        if (channel.Keyframes.Count == 0) return (0, 0, 0, 0);
        int period = Math.Max(1, channel.TotalFrames);
        int t = ((frameIndex % period) + period) % period;
        for (int i = 0; i < channel.Keyframes.Count; i++)
        {
            Wild3PaletteAnimKeyframe kf = channel.Keyframes[i];
            int dur = Math.Max(1, (int)kf.DurationFrames);
            if (t < dur) return (i, kf.R, kf.G, kf.B);
            t -= dur;
        }
        Wild3PaletteAnimKeyframe last = channel.Keyframes[^1];
        return (channel.Keyframes.Count - 1, last.R, last.G, last.B);
    }

    /// <summary>
    /// Reads one raw 8bpp indexed stage texture and its CSM1-unswizzled logical 256-color RGBA palette from
    /// <c>STG/STGMAP.BIN</c> slice <paramref name="sliceIndex"/> for live 60Hz block 20 palette-cycling updates.
    /// </summary>
    public bool TryReadStageTextureIndexed(
        int sliceIndex,
        int textureIndex,
        out int width,
        out int height,
        out byte[] rawIndices,
        out byte[] logicalPaletteRgba)
    {
        width = 0; height = 0; rawIndices = []; logicalPaletteRgba = [];
        if (sliceIndex < 0 || sliceIndex >= Slices.Count || textureIndex < 0) return false;
        Wild3MapSlice slice = Slices[sliceIndex];
        int texCount = slice.Blocks.Count - 22;
        if (textureIndex >= texCount) return false;

        long palOff = OffsetOf(slice, slice.Blocks[21]);
        long palLen = BlockLength(slice, 21);
        int palCount = (int)(palLen / 1024);
        if (palOff < 0 || palCount <= 0) return false;

        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long tOff = OffsetOf(slice, slice.Blocks[22 + textureIndex]);
        long tLen = BlockLength(slice, 22 + textureIndex);
        if (!TryReadStageTexturePixels(reader, tOff, tLen, isLastBlock: textureIndex == texCount - 1, out width, out height, out rawIndices))
            return false;

        byte[] rawPal = new byte[1024];
        reader.Seek(palOff + (long)(textureIndex % palCount) * 1024L, SeekOrigin.Begin);
        int pr = 0;
        while (pr < 1024)
        {
            int n = reader.Read(rawPal, pr, 1024 - pr);
            if (n <= 0) break;
            pr += n;
        }
        if (pr < 1024) return false;

        logicalPaletteRgba = new byte[1024];
        for (int ci = 0; ci < 256; ci++)
        {
            int srcCi = ci;
            int blk = srcCi & 0x18;
            if (blk == 0x08) srcCi += 8;
            else if (blk == 0x10) srcCi -= 8;
            logicalPaletteRgba[ci * 4] = rawPal[srcCi * 4];
            logicalPaletteRgba[ci * 4 + 1] = rawPal[srcCi * 4 + 1];
            logicalPaletteRgba[ci * 4 + 2] = rawPal[srcCi * 4 + 2];
            logicalPaletteRgba[ci * 4 + 3] = 255;
        }
        return true;
    }

    /// <summary>
    /// Applies block 20 palette-cycling channels at 60Hz <paramref name="frameIndex"/> onto a logical 256-color palette
    /// and writes RGBA8 pixels into <paramref name="destinationRgba"/> (<c>SCUS_972.03 0x0014C3D0..0x0014C414</c>).
    /// </summary>
    public static void RenderStagePaletteAnimFrame(
        ReadOnlySpan<byte> rawIndices,
        ReadOnlySpan<byte> baseLogicalPaletteRgba,
        Wild3StagePaletteAnim anim,
        int frameIndex,
        Span<byte> destinationRgba)
    {
        Span<byte> pal = stackalloc byte[1024];
        baseLogicalPaletteRgba[..1024].CopyTo(pal);
        for (int c = 0; c < anim.Channels.Count; c++)
        {
            Wild3PaletteAnimChannel ch = anim.Channels[c];
            (_, byte r, byte g, byte b) = SamplePaletteAnimChannel(ch, frameIndex);
            int p = ch.ColorIndex * 4;
            pal[p] = r;
            pal[p + 1] = g;
            pal[p + 2] = b;
        }
        int count = Math.Min(rawIndices.Length, destinationRgba.Length / 4);
        for (int i = 0; i < count; i++)
        {
            int p = rawIndices[i] * 4;
            int dst = i * 4;
            destinationRgba[dst] = pal[p];
            destinationRgba[dst + 1] = pal[p + 1];
            destinationRgba[dst + 2] = pal[p + 2];
            destinationRgba[dst + 3] = pal[p + 3];
        }
    }

    /// <summary>
    /// Decodes all 8bpp stage textures in slice <paramref name="sliceIndex"/> in exact disc block order
    /// (<c>blk[22 + k]</c> paired with CSM1-unswizzled palette <c>k</c> from <c>blk[21]</c>), so material
    /// <c>TextureIndex</c> values map 1-to-1 to their true PS2 texture sheets.
    /// </summary>
    public IReadOnlyList<Wild3StageTexture> DecodeStageTexturesByIndex(int sliceIndex)
    {
        if (sliceIndex < 0 || sliceIndex >= Slices.Count) return [];
        Wild3MapSlice slice = Slices[sliceIndex];
        if (slice.Blocks.Count <= 22) return [];

        long palOff = OffsetOf(slice, slice.Blocks[21]);
        long palLen = BlockLength(slice, 21);
        int palCount = (int)(palLen / 1024);
        if (palOff < 0 || palCount <= 0) return [];

        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] palAll = new byte[palCount * 1024];
        reader.Seek(palOff, SeekOrigin.Begin);
        int pRead = 0;
        while (pRead < palAll.Length)
        {
            int n = reader.Read(palAll, pRead, palAll.Length - pRead);
            if (n <= 0) break;
            pRead += n;
        }
        if (pRead < 1024) return [];

        int texCount = slice.Blocks.Count - 22;
        var result = new List<Wild3StageTexture>(texCount);
        for (int k = 0; k < texCount; k++)
        {
            long tOff = OffsetOf(slice, slice.Blocks[22 + k]);
            long tLen = BlockLength(slice, 22 + k);
            if (!TryReadStageTexturePixels(reader, tOff, tLen, isLastBlock: k == texCount - 1, out int w, out int h, out byte[] raw))
                continue;

            int palBase = (k % palCount) * 1024;
            byte[] rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                int ci = raw[i];
                int blk = ci & 0x18;
                if (blk == 0x08) ci += 8;
                else if (blk == 0x10) ci -= 8;
                int pIdx = palBase + ci * 4;
                int dst = i * 4;
                rgba[dst] = palAll[pIdx];
                rgba[dst + 1] = palAll[pIdx + 1];
                rgba[dst + 2] = palAll[pIdx + 2];
                rgba[dst + 3] = 255;
            }
            result.Add(new Wild3StageTexture(k, w, h, rgba));
        }
        return result;
    }

    private static (int Width, int Height) StageTextureDimensions(long byteLength) => byteLength switch
    {
        0x80000 => (1024, 512),
        0x40000 => (512, 512),
        0x20000 => (512, 256),
        0x10000 => (256, 256),
        0x8000 => (256, 128),
        0x4000 => (128, 128),
        0x2000 => (128, 64),
        0x1000 => (64, 64),
        0x800 => (64, 32),
        0x400 => (32, 32),
        0x200 => (32, 16),
        0x100 => (16, 16),
        _ => (0, 0),
    };

    private static bool TryReadStageTexturePixels(
        FileStream reader, long offset, long length, bool isLastBlock,
        out int width, out int height, out byte[] pixels)
    {
        width = 0;
        height = 0;
        pixels = [];
        if (offset < 0 || length < 16 || length > 0x100000) return false;

        // First check whether the block is LZSS-packed (Wild3PackedBlock):
        // outmap.bin slice 0 compresses its first 37 terrain/prop textures with a 4-byte expanded-size header
        // followed by 16-byte-aligned LZSS tokens. Checking TryExpand first also catches compressed blocks
        // whose stored length happens to equal a power of two (such as slice 0 tex[1] at 0x4000 bytes).
        byte[] hdr = new byte[4];
        reader.Seek(offset, SeekOrigin.Begin);
        if (reader.Read(hdr, 0, 4) < 4) return false;
        uint maybeExpanded = BinaryPrimitives.ReadUInt32LittleEndian(hdr);
        (int lw, int lh) = StageTextureDimensions(maybeExpanded);
        int maxPad = isLastBlock ? Wild3Executable.SectorBytes : 16;
        if (lw > 0 && length <= maybeExpanded + maxPad + 0x2000)
        {
            byte[] stored = new byte[length];
            reader.Seek(offset, SeekOrigin.Begin);
            int sRead = 0;
            while (sRead < stored.Length)
            {
                int n = reader.Read(stored, sRead, stored.Length - sRead);
                if (n <= 0) break;
                sRead += n;
            }
            if (sRead == stored.Length && new Wild3PackedBlock(stored).TryExpand(out byte[] expanded, out int consumed))
            {
                int rem = stored.Length - consumed;
                if (rem >= 0 && rem <= maxPad)
                {
                    width = lw;
                    height = lh;
                    pixels = expanded;
                    return true;
                }
            }
        }

        // Uncompressed raw 8bpp PS2 texture: exact power-of-two size, or for the final block in a slice
        // (which runs on to the slice's sector-aligned end), the largest power-of-two size that fits.
        (int w, int h) = StageTextureDimensions(length);
        if (w == 0 && isLastBlock)
        {
            long[] sizes = [0x80000, 0x40000, 0x20000, 0x10000, 0x8000, 0x4000, 0x2000, 0x1000, 0x800, 0x400, 0x200, 0x100];
            foreach (long sz in sizes)
            {
                if (length > sz && length < sz * 2)
                {
                    (w, h) = StageTextureDimensions(sz);
                    break;
                }
            }
        }
        if (w == 0) return false;

        byte[] raw = new byte[w * h];
        reader.Seek(offset, SeekOrigin.Begin);
        int rRead = 0;
        while (rRead < raw.Length)
        {
            int n = reader.Read(raw, rRead, raw.Length - rRead);
            if (n <= 0) break;
            rRead += n;
        }
        if (rRead < raw.Length) return false;
        width = w;
        height = h;
        pixels = raw;
        return true;
    }

    /// <summary>
    /// Reads every 3D stage model in <paramref name="slice"/> with its real per-material texture bindings:
    /// static room models (<c>blk[6]+blk[8]</c> and <c>blk[11]+blk[13]</c>) and dynamic pool models in
    /// <c>blk[16]</c> (6-section stride <c>sec[i-2]</c> draw header + <c>sec[i]</c> mesh).
    /// </summary>
    public IReadOnlyList<Wild3StageModel> StageModels(Wild3MapSlice slice)
    {
        var models = new List<Wild3StageModel>();
        // blk[0] holds the 0x30-byte-per-model global texture remap table starting at 0x40:
        // slot 0 = static blk[8], slot 1 = static blk[13], slot 2+m = blk[16]'s pool model m (counted by skeletons).
        byte[] texRemap = slice.Blocks.Count > 0 ? Block(slice, 0) : [];

        // Static room models: blk[6]+blk[8] (slot 0) and blk[11]+blk[13] (slot 1).
        foreach ((int slot, int drawBlk, int meshBlk) in new[] { (0, 6, 8), (1, 11, 13) })
        {
            if (meshBlk >= slice.Blocks.Count) continue;
            long mOff = OffsetOf(slice, slice.Blocks[meshBlk]);
            long mLen = BlockLength(slice, meshBlk);
            if (mOff < 0 || mLen <= Wild3PackedBlock.SizeBytes + Wild3PackedBlock.MeshHeader.Length) continue;
            byte[] mRaw = Read(mOff, (int)mLen);
            uint expSize = BinaryPrimitives.ReadUInt32LittleEndian(mRaw.AsSpan(0, Wild3PackedBlock.SizeBytes));
            if (expSize < 64 || expSize > 8_000_000 || (expSize & 0xFu) != 0) continue;
            byte[] expanded;
            try { expanded = new Wild3PackedBlock(mRaw).Expand(); }
            catch (InvalidDataException) { continue; }
            byte[] dRaw = Block(slice, drawBlk);
            Wild3StageModel model = ReadModelWithMaterials(dRaw, expanded, texRemap, slot, isStaticRoom: true);
            if (model.Parts.Count > 0) models.Add(model with { RoomSlot = slot });
        }

        // Dynamic prop/object pool in blk[16]: 6-section stride (draw, skel, mesh, anm, pad, next).
        if (slice.Blocks.Count > 16)
        {
            long pOff = OffsetOf(slice, slice.Blocks[16]);
            long pLen = BlockLength(slice, 16);
            if (pOff >= 0 && pLen > 64)
            {
                byte[] pool = Read(pOff, (int)pLen);
                uint first = BinaryPrimitives.ReadUInt32LittleEndian(pool);
                if (first >= 24 && first < (uint)pool.Length && first % 4 == 0)
                {
                    int secCount = (int)(first / 4);
                    var secs = new uint[secCount];
                    for (int s = 0; s < secCount; s++)
                        secs[s] = BinaryPrimitives.ReadUInt32LittleEndian(pool.AsSpan(s * 4, 4));
                    int dynSlot = 0;
                    for (int s = 2; s < secCount; s++)
                    {
                        uint mStart = secs[s];
                        if (mStart == 0 || mStart >= (uint)pool.Length) continue;
                        uint mEnd = (s + 1 < secCount && secs[s + 1] > mStart) ? secs[s + 1] : (uint)pool.Length;
                        int mSize = (int)(mEnd - mStart);
                        if (mSize <= Wild3PackedBlock.SizeBytes + Wild3PackedBlock.MeshHeader.Length) continue;
                        if (!Wild3PackedBlock.IsMeshHeader(pool.AsSpan((int)mStart + Wild3PackedBlock.SizeBytes))) continue;
                        byte[] mBuf = new byte[mSize];
                        Buffer.BlockCopy(pool, (int)mStart, mBuf, 0, mSize);
                        byte[] dBuf = [];
                        if (s >= 2 && secs[s - 2] > 0 && secs[s - 2] < (uint)pool.Length)
                        {
                            uint dStart = secs[s - 2];
                            uint dEnd = (secs[s - 1] > dStart) ? secs[s - 1] : mStart;
                            if (dEnd > dStart && dEnd <= (uint)pool.Length)
                            {
                                dBuf = new byte[dEnd - dStart];
                                Buffer.BlockCopy(pool, (int)dStart, dBuf, 0, dBuf.Length);
                            }
                        }
                        // the pool counts its models by their skeletons ("216"), the section before each mesh
                        int poolModel = -1;
                        for (int k = 1; k < s; k++)
                            if (secs[k] + 3 <= (uint)pool.Length && pool[secs[k]] == (byte)'2' && pool[secs[k] + 1] == (byte)'1' && pool[secs[k] + 2] == (byte)'6')
                                poolModel++;
                        Wild3StageModel model = ReadModelWithMaterials(dBuf, new Wild3PackedBlock(mBuf).Expand(), texRemap, 2 + (poolModel >= 0 ? poolModel : dynSlot), isStaticRoom: false) with { PoolModel = poolModel };
                        dynSlot++;
                        if (model.Parts.Count > 0) models.Add(model);
                    }
                }
            }
        }
        return models;
    }

    private static int RemapTexture(byte[] texRemap, int modelSlot, int localTexId)
    {
        int rowOff = 0x40 + modelSlot * 0x30;
        if (localTexId >= 0 && localTexId < 0x30 && rowOff + localTexId < texRemap.Length)
        {
            byte mapped = texRemap[rowOff + localTexId];
            if (mapped != 0xFF) return mapped;
        }
        return localTexId;
    }

    internal static Wild3StageModel ReadModelWithMaterials(byte[] drawHeader, byte[] expandedMesh, byte[] texRemap, int modelSlot, bool isStaticRoom)
    {
        var parts = new List<Wild3StageModelPart>();
        if (drawHeader.Length >= 0x40)
        {
            uint firstOff = BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(0, 4));
            if (firstOff >= 0x10 && firstOff < (uint)drawHeader.Length && (firstOff & 3u) == 0)
            {
                int secCount = (int)(firstOff / 4);
                for (int si = 0; si < secCount; si++)
                {
                    uint secOff = BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(si * 4, 4));
                    if (secOff == 0 || secOff == 0xFFFFFFFFu || secOff + 0x20 > (uint)drawHeader.Length) continue;
                    int matCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan((int)secOff + 0x0C, 4));
                    if (matCount <= 0 || matCount > 256 || (long)secOff + 0x20 + matCount * 16L > drawHeader.Length) continue;
                    // The expanded mesh opens with one offset for each draw section: a material's bytes lie at its
                    // section's offset plus its own. A slice of one section starts it at 0x10; Boot Hill's thirty
                    // sections spread across the whole mesh.
                    if (si * 4 + 4 > expandedMesh.Length) continue;
                    long sectionStart = BinaryPrimitives.ReadUInt32LittleEndian(expandedMesh.AsSpan(si * 4, 4));
                    if (sectionStart <= 0 || sectionStart >= expandedMesh.Length) continue;
                    for (int m = 0; m < matCount; m++)
                    {
                        int entryOff = (int)secOff + 0x20 + m * 16;
                        uint matFlags = BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(entryOff, 4));
                        // bit 1 adds the material to what is behind it: Baskar's doorway light (texture 26, a streaked
                        // ramp from black to white under grey 32 corners) and a black square at the origin that adds nothing
                        bool isAdditive = (matFlags & 0x02u) != 0;
                        int relOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(entryOff + 4, 4));
                        int byteLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(entryOff + 8, 4));
                        int localTex = (int)(BinaryPrimitives.ReadUInt32LittleEndian(drawHeader.AsSpan(entryOff + 12, 4)) & 0xFFu);
                        int globalTex = RemapTexture(texRemap, modelSlot, localTex);
                        long start = sectionStart + relOff;
                        if (relOff < 0 || byteLen <= 0 || start + byteLen > expandedMesh.Length) continue;
                        byte[] sliceBytes = new byte[byteLen];
                        Buffer.BlockCopy(expandedMesh, (int)start, sliceBytes, 0, byteLen);
                        Wild3StageMesh partMesh = Wild3StageMesh.Read(sliceBytes);
                        if (partMesh.TriangleCount > 0)
                            parts.Add(new Wild3StageModelPart(partMesh, globalTex, isAdditive)
                            {
                                Section = si,
                                SectionFlags = BinaryPrimitives.ReadInt32LittleEndian(drawHeader.AsSpan((int)secOff, 4)),
                                MaterialFlags = matFlags,
                            });
                    }
                }
            }
        }
        if (parts.Count == 0)
        {
            Wild3StageMesh whole = Wild3StageMesh.Read(expandedMesh);
            if (whole.TriangleCount > 0)
                parts.Add(new Wild3StageModelPart(whole, RemapTexture(texRemap, modelSlot, 0)));
        }
        return new Wild3StageModel(isStaticRoom, parts);
    }
}

/// <summary>One material sub-mesh of a stage model with its exact PS2 texture index in the slice.</summary>
public sealed record Wild3StageModelPart(Wild3StageMesh Mesh, int TextureIndex, bool IsAdditive = false)
{
    /// <summary>The draw section of the model the part is drawn in, or -1 for a model read whole.</summary>
    public int Section { get; init; } = -1;

    /// <summary>The first word of the section's 32-byte header.</summary>
    public int SectionFlags { get; init; }

    /// <summary>The first word of the material's 16-byte entry: bit 1 (0x02, 0x0A) draws it added to what is behind.</summary>
    public uint MaterialFlags { get; init; }
}

/// <summary>One 3D stage model (static room geometry or dynamic prop pool entry) with per-material parts.</summary>
public sealed record Wild3StageModel(bool IsStaticRoom, IReadOnlyList<Wild3StageModelPart> Parts)
{
    /// <summary>The model's number in the slice's pool, counted by skeletons as actor slots count them, or -1 for a room.</summary>
    public int PoolModel { get; init; } = -1;

    /// <summary>
    /// Which of the room's two models this is: 0 for the floor and what stands in the room (blocks 6 and 8), 1 for its
    /// walls and corner posts, one draw section each (blocks 11 and 13), or -1 for a pool model.
    /// </summary>
    public int RoomSlot { get; init; } = -1;
}

