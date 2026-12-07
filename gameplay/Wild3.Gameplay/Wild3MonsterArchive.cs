// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Wol.Games.Wild3;

/// <summary>Retail <c>BTL/BTLMON.BIN</c> sub-block 7 elemental affinity code (<c>+0x48..+0x56</c>).</summary>
public enum Wild3Affinity : byte
{
    Normal = 0,
    Resist = 1,
    Weak = 2,
    Null = 3,
    Absorb = 4,
}

/// <summary>Explicit per-element retail affinities for a monster (zero dictionaries).</summary>
public readonly record struct Wild3ElementAffinities(
    Wild3Affinity Fire = Wild3Affinity.Normal,
    Wild3Affinity Water = Wild3Affinity.Normal,
    Wild3Affinity Wind = Wild3Affinity.Normal,
    Wild3Affinity Earth = Wild3Affinity.Normal,
    Wild3Affinity Light = Wild3Affinity.Normal,
    Wild3Affinity Dark = Wild3Affinity.Normal)
{
    public Wild3Affinity Of(Wild3Element element) => element switch
    {
        Wild3Element.Fire => Fire,
        Wild3Element.Water => Water,
        Wild3Element.Wind => Wind,
        Wild3Element.Earth => Earth,
        Wild3Element.Light => Light,
        Wild3Element.Dark => Dark,
        _ => Wild3Affinity.Normal,
    };
}

/// <summary>One decoded monster texture sheet from <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterTexture(int MonsterId, int Width, int Height, byte[] RgbaPixels);

/// <summary>Retail PS2 SPU2 HD/BD sound bank metadata decoded from sub-block 1 (<c>SShd</c>) of <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterSfxInfo(int MonsterId, int HdBytes, int BdBytes);

/// <summary>Retail 3D monster model &amp; animation payload decoded from sub-blocks 13–31 of <c>BTL/BTLMON.BIN</c>.</summary>
public readonly record struct Wild3MonsterModelInfo(int MonsterId, int SkeletonBytes, int ExpandedMeshBytes, int AnimationClipCount);

/// <summary>One 3D vertex decoded from a PS2 VIF <c>0x6C</c> / GIFTag <c>0x00000412</c> strip in <c>BTL/BTLMON.BIN</c> sub-block 14.</summary>
public readonly record struct Wild3MonsterVertex(
    float X, float Y, float Z,
    float Nx, float Ny, float Nz,
    float U, float V,
    int BoneIndex);

/// <summary>Decoded 3D triangle mesh for a retail Wild Arms 3 monster from <c>BTL/BTLMON.BIN</c> sub-block 14.</summary>
public readonly record struct Wild3MonsterMesh(
    int MonsterId,
    Wild3MonsterVertex[] Vertices,
    int[] Indices,
    int StripCount)
{
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// Decoded retail monster stats from sub-block 7 (8,896 bytes) of a <c>BTL/BTLMON.BIN</c> monster entry:
/// <c>+0x00</c> HP, <c>+0x04</c> EXP, <c>+0x08</c> Gella, <c>+0x18..+0x24</c> ATP/DFP/MAG/MGR/AIM/EVA/RFX,
/// and <c>+0x2C</c> Level.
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
    Wild3ElementAffinities Affinities = default);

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

    /// <summary>Reads and decodes retail monster stats from sub-block 7 of <paramref name="monsterId"/>.</summary>
    public Wild3MonsterStats? DecodeStats(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 64, out int read) is not { } data) return null;

        int p7 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(7 * 4, 4)) - ArchiveBase);
        if (p7 < 0 || p7 + 0x58 > read) return null;

        ReadOnlySpan<byte> s = data.AsSpan(p7, 0x58);
        int hp = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x00, 4));
        int exp = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x04, 4));
        int gella = (int)BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(0x08, 4));
        int atp = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x18, 2));
        int dfp = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1A, 2));
        int mag = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1C, 2));
        int mgr = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x1E, 2));
        int aim = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x20, 2));
        int eva = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x22, 2));
        int rfx = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x24, 2));
        int dropItem = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x0E, 2));
        int stealItem = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x12, 2));
        int dropRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x14, 2));
        int stealRate = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x16, 2));
        int level = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x2C, 2));
        if (hp <= 0) return null;

        static Wild3Affinity ToAffinity(ushort raw) => raw <= 4 ? (Wild3Affinity)raw : Wild3Affinity.Normal;
        var aff = new Wild3ElementAffinities(
            Fire: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x48, 2))),
            Water: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4A, 2))),
            Wind: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4C, 2))),
            Earth: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x4E, 2))),
            Light: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x52, 2))),
            Dark: ToAffinity(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(0x54, 2))));

        ReadOnlySpan<Wild3Element> allElems =
            [Wild3Element.Fire, Wild3Element.Water, Wild3Element.Wind, Wild3Element.Earth, Wild3Element.Light, Wild3Element.Dark];
        Wild3Element weak = Wild3Element.None;
        Wild3Element resist = Wild3Element.None;
        foreach (Wild3Element elem in allElems)
        {
            Wild3Affinity a = aff.Of(elem);
            if (a == Wild3Affinity.Weak && weak == Wild3Element.None) weak = elem;
            else if (a is Wild3Affinity.Resist or Wild3Affinity.Null or Wild3Affinity.Absorb && resist == Wild3Element.None) resist = elem;
        }

        return new Wild3MonsterStats(
            monsterId, hp, exp, gella, Math.Max(1, level), atp, dfp, mag, mgr, aim, eva, rfx,
            dropRate > 0 ? dropItem : -1, dropRate,
            stealRate > 0 ? stealItem : -1, stealRate,
            weak, resist, aff);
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
    private static Matrix4x4[]? ComputeRestPoseBones(byte[] data, int read, int p13, int p14, int p15, int p16)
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
        var local = new Matrix4x4[boneCount];
        local[0] = Matrix4x4.Identity;
        for (int b = 1; b < boneCount; b++)
            local[b] = Matrix4x4.Identity;

        for (int i = 0; i < entryCount; i++)
        {
            int stride = c0[i] * 16 + c1[i] * 12 + c2[i] * 12;
            if (valPos + stride > anm.Length || c0[i] < 1 || c1[i] < 1 || c2[i] < 1) break;
            float qx = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(valPos, 4));
            float qy = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(valPos + 4, 4));
            float qz = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(valPos + 8, 4));
            float qw = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(valPos + 12, 4));
            int tOff = valPos + c0[i] * 16;
            float tx = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(tOff, 4));
            float ty = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(tOff + 4, 4));
            float tz = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(tOff + 8, 4));
            int sOff = tOff + c1[i] * 12;
            float sx = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(sOff, 4));
            float sy = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(sOff + 4, 4));
            float sz = BinaryPrimitives.ReadSingleLittleEndian(anm.AsSpan(sOff + 8, 4));
            valPos += stride;

            var q = Quaternion.Normalize(new Quaternion(qx, qy, qz, qw));
            if (!float.IsFinite(q.X)) q = Quaternion.Identity;
            // Row-vector System.Numerics convention: v_world = v_local * S * R * T * ParentWorld
            local[i + 1] = Matrix4x4.CreateScale(sx, sy, sz)
                * Matrix4x4.CreateFromQuaternion(q)
                * Matrix4x4.CreateTranslation(tx, ty, tz);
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

    private static List<(int Offset, int BoneId)> ParseDrawBoneTable(byte[] data, int p12, int p13, byte[] mesh)
    {
        var list = new List<(int Offset, int BoneId)>();
        if (p12 < 0 || p13 <= p12 + 16) return list;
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
                {
                    int absOff = Math.Max(0, meshSecOff + meshOff - 16);
                    list.Add((absOff, boneId));
                }
            }
        }
        list.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        return list;
    }

    public Wild3MonsterMesh? DecodeMesh(Stream btlMonStream, int monsterId)
    {
        if (ReadEntrySlice(btlMonStream, monsterId, 128, out int read) is not { } data) return null;
        int p12 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12 * 4, 4)) - ArchiveBase);
        int p13 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(13 * 4, 4)) - ArchiveBase);
        int p14 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14 * 4, 4)) - ArchiveBase);
        int p15 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(15 * 4, 4)) - ArchiveBase);
        int p16 = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16 * 4, 4)) - ArchiveBase);
        if (p14 < 0 || p15 <= p14 || p15 > read) return null;

        byte[] packed = new byte[p15 - p14];
        Buffer.BlockCopy(data, p14, packed, 0, packed.Length);
        byte[] mesh = new Wild3PackedBlock(packed).Expand();

        Matrix4x4[]? worldBones = ComputeRestPoseBones(data, read, p13, p14, p15, p16);
        List<(int Offset, int BoneId)> drawBones = ParseDrawBoneTable(data, p12, p13, mesh);
        if (mesh.Length < 32) return null;

        int streamStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(0, 4));
        if (streamStart < 4 || streamStart >= mesh.Length) return null;
        int streamEnd = mesh.Length;

        var vertices = new List<Wild3MonsterVertex>();
        var indices = new List<int>();
        int strips = 0;
        int pos = streamStart;
        int drawIdx = 0;
        while (pos + 4 <= streamEnd)
        {
            while (drawIdx + 1 < drawBones.Count && drawBones[drawIdx + 1].Offset <= pos)
                drawIdx++;
            int activeBone = (drawIdx < drawBones.Count && drawBones[drawIdx].Offset <= pos)
                ? drawBones[drawIdx].BoneId
                : 0;
            bool hasBoneMatrix = worldBones is not null && activeBone >= 0 && activeBone < worldBones.Length;
            Matrix4x4 boneMat = hasBoneMatrix ? worldBones![activeBone] : Matrix4x4.Identity;

            uint w = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(pos, 4));
            uint cmd = (w >> 24) & 0x7Fu;
            int num = (int)((w >> 16) & 0xFFu);
            if (cmd == 0x6Cu && num >= 4 && pos + 4 + num * 16 <= streamEnd)
            {
                int q = 0;
                int blockBase = pos + 4;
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
                            int bone = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(vOff + 44, 4));
                            if (hasBoneMatrix)
                            {
                                Vector3 tp = Vector3.Transform(new Vector3(x, y, z), boneMat);
                                Vector3 tn = Vector3.TransformNormal(new Vector3(nx, ny, nz), boneMat);
                                x = tp.X; y = -tp.Y; z = tp.Z;
                                nx = tn.X; ny = -tn.Y; nz = tn.Z;
                            }
                            else
                            {
                                y = -y; ny = -ny;
                            }
                            vertices.Add(new Wild3MonsterVertex(x, y, z, nx, ny, nz, u, tv, activeBone > 0 ? activeBone : bone));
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
                        break;
                    }
                }
                pos += 4 + num * 16;
            }
            else
            {
                pos += 4;
            }
        }
        return vertices.Count > 0 ? new Wild3MonsterMesh(monsterId, vertices.ToArray(), indices.ToArray(), strips) : null;
    }

    /// <summary>
    /// Decodes one of the 4 playable Drifters' high-poly PS2 3D skeletal models (0=Virginia, 1=Jet, 2=Clive, 3=Gallows)
    /// from <c>STG/STGMAP.BIN</c> slice 0 sub-block 16 using their upright standing rest pose.
    /// </summary>
    public static Wild3MonsterMesh? DecodeDrifterModel(Stream stgMapStream, int drifterIndex, byte[]? overrideAnimPacked = null)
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
            2 => (60, 61, 62, 69), // Clive (91 bones, upright 120f stance)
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
            worldBones = ComputeRestPoseBones(combo, combo.Length, 0, skelLen, skelLen, combo.Length);
        }
        else
        {
            worldBones = ComputeRestPoseBones(buf, read, p13, p14, p15, p16);
        }
        List<(int Offset, int BoneId)> drawBones = ParseDrawBoneTable(buf, p12, p13, mesh);
        if (mesh.Length < 32) return null;

        int streamStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(0, 4));
        if (streamStart < 4 || streamStart >= mesh.Length) return null;
        int streamEnd = mesh.Length;

        var vertices = new List<Wild3MonsterVertex>();
        var indices = new List<int>();
        int strips = 0;
        int pos = streamStart;
        int drawIdx = 0;
        while (pos + 4 <= streamEnd)
        {
            while (drawIdx + 1 < drawBones.Count && drawBones[drawIdx + 1].Offset <= pos)
                drawIdx++;
            int activeBone = (drawIdx < drawBones.Count && drawBones[drawIdx].Offset <= pos)
                ? drawBones[drawIdx].BoneId
                : 0;
            bool hasBoneMatrix = worldBones is not null && activeBone >= 0 && activeBone < worldBones.Length;
            Matrix4x4 boneMat = hasBoneMatrix ? worldBones![activeBone] : Matrix4x4.Identity;

            uint w = BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(pos, 4));
            uint cmd = (w >> 24) & 0x7Fu;
            int num = (int)((w >> 16) & 0xFFu);
            if (cmd == 0x6Cu && num >= 4 && pos + 4 + num * 16 <= streamEnd)
            {
                int q = 0;
                int blockBase = pos + 4;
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
                            int bone = (int)BinaryPrimitives.ReadUInt32LittleEndian(mesh.AsSpan(vOff + 44, 4));
                            if (hasBoneMatrix)
                            {
                                Vector3 tp = Vector3.Transform(new Vector3(x, y, z), boneMat);
                                Vector3 tn = Vector3.TransformNormal(new Vector3(nx, ny, nz), boneMat);
                                x = tp.X; y = -tp.Y; z = tp.Z;
                                nx = tn.X; ny = -tn.Y; nz = tn.Z;
                            }
                            else
                            {
                                y = -y; ny = -ny;
                            }
                            vertices.Add(new Wild3MonsterVertex(x, y, z, nx, ny, nz, u, tv, activeBone > 0 ? activeBone : bone));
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
                        break;
                    }
                }
                pos += 4 + num * 16;
            }
            else
            {
                pos += 4;
            }
        }
        return vertices.Count > 0 ? new Wild3MonsterMesh(1 + drifterIndex, vertices.ToArray(), indices.ToArray(), strips) : null;
    }

    public int CountValidStatEntries(Stream btlMonStream)
    {
        int count = 0;
        for (int i = 0; i < EntryCount; i++)
            if (DecodeStats(btlMonStream, i) is not null) count++;
        return count;
    }
}
