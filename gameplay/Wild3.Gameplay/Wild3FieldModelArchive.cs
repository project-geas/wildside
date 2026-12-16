// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One sector-aligned model container inside <c>STG/STGOUT.BIN</c> (overworld/field characters &amp; props).</summary>
public readonly record struct Wild3FieldModelEntry(int Index, long ByteOffset, int ByteLength, uint[] SubBlocks);

/// <summary>One pointer-table block inside <c>STG/STGOBJ.BIN</c> (shared field object meshes and 256x256 texture sheets).</summary>
public readonly record struct Wild3StageObjectEntry(int Index, int ByteOffset, int ByteLength);

/// <summary>
/// Independent decoder for Wild Arms 3's field &amp; overworld model archives (<c>STG/STGOUT.BIN</c> and <c>STG/STGOBJ.BIN</c>).
/// <list type="bullet">
/// <item><c>STG/STGOUT.BIN</c> holds 256 sector-aligned (2048-byte) model containers whose 64-byte header lists up to 7
/// sub-block offsets (<c>0x40, 0x80, ...</c>); sub-block 5 holds LZSS-packed (<see cref="Wild3PackedBlock"/>) VIF/GIF mesh geometry.</item>
/// <item><c>STG/STGOBJ.BIN</c> holds a PS2 pointer table (base <c>0x01D00000</c>) indexing 84 blocks: 256x256 8bpp sheets
/// and LZSS-packed (<see cref="Wild3PackedBlock"/>) field object meshes.</item>
/// </list>
/// </summary>
public sealed class Wild3FieldModelArchive
{
    public const string FieldOutFile = "STG/STGOUT.BIN";
    public const string FieldObjFile = "STG/STGOBJ.BIN";
    public const int SectorBytes = 2048;
    public const uint StageObjBaseAddress = 0x01D00000;

    public IReadOnlyList<Wild3FieldModelEntry> OutModels { get; }
    public IReadOnlyList<Wild3StageObjectEntry> StageObjects { get; }

    public Wild3FieldModelArchive(byte[] stgOutBytes, byte[] stgObjBytes)
    {
        OutModels = IndexOutModels(stgOutBytes);
        StageObjects = IndexStageObjects(stgObjBytes);
    }

    private static IReadOnlyList<Wild3FieldModelEntry> IndexOutModels(byte[] data)
    {
        var offsets = new List<int>();
        for (int off = 0; off + 64 <= data.Length; off += SectorBytes)
        {
            uint b0 = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(off, 4));
            uint b1 = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(off + 4, 4));
            if (b0 == 0x40 && b1 == 0x80) offsets.Add(off);
        }
        var entries = new Wild3FieldModelEntry[offsets.Count];
        for (int i = 0; i < offsets.Count; i++)
        {
            int start = offsets[i];
            int end = i + 1 < offsets.Count ? offsets[i + 1] : data.Length;
            var subs = new uint[7];
            for (int s = 0; s < 7; s++)
                subs[s] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(start + s * 4, 4));
            entries[i] = new Wild3FieldModelEntry(i, start, end - start, subs);
        }
        return entries;
    }

    private static IReadOnlyList<Wild3StageObjectEntry> IndexStageObjects(byte[] data)
    {
        var offsets = new List<int>();
        for (int i = 0; i * 4 + 4 <= data.Length && i < 256; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4, 4));
            if (ptr == 0 || ptr < StageObjBaseAddress) break;
            long rel = ptr - StageObjBaseAddress;
            if (rel >= data.Length) break;
            offsets.Add((int)rel);
        }
        var entries = new Wild3StageObjectEntry[offsets.Count];
        for (int i = 0; i < offsets.Count; i++)
        {
            int start = offsets[i];
            int end = i + 1 < offsets.Count ? offsets[i + 1] : data.Length;
            entries[i] = new Wild3StageObjectEntry(i, start, Math.Max(0, end - start));
        }
        return entries;
    }

    /// <summary>Decodes the LZSS-packed VIF/GIF mesh in sub-block 5 of <c>STG/STGOUT.BIN</c> entry <paramref name="index"/>.</summary>
    public Wild3StageMesh? DecodeOutModelMesh(ReadOnlySpan<byte> stgOutBytes, int index)
    {
        if (index < 0 || index >= OutModels.Count) return null;
        Wild3FieldModelEntry entry = OutModels[index];
        uint b5 = entry.SubBlocks[5];
        uint b6 = entry.SubBlocks[6];
        if (b5 == 0 || b5 >= (uint)entry.ByteLength) return null;
        int start = (int)entry.ByteOffset + (int)b5;
        int len = b6 > b5 && b6 <= (uint)entry.ByteLength ? (int)(b6 - b5) : entry.ByteLength - (int)b5;
        if (start < 0 || len < 8 || start + len > stgOutBytes.Length) return null;
        return TryDecodePackedMesh(stgOutBytes.Slice(start, len).ToArray());
    }

    /// <summary>
    /// Decodes one Filgaia World Map terrain tile (<paramref name="index"/> in <c>0..255</c>, laid out as a
    /// 16×16 grid of 1600×1600-unit tiles across Planet Filgaia) from <c>STG/STGOUT.BIN</c> with its exact
    /// per-material texture bindings from sub-block 0 (texture remap) and sub-block 1 (PS2 draw header).
    /// </summary>
    public Wild3StageModel? DecodeOutTileWithMaterials(ReadOnlySpan<byte> stgOutBytes, int index)
    {
        if (index < 0 || index >= OutModels.Count) return null;
        Wild3FieldModelEntry entry = OutModels[index];
        uint b0 = entry.SubBlocks[0];
        uint b1 = entry.SubBlocks[1];
        uint b2 = entry.SubBlocks[2];
        uint b5 = entry.SubBlocks[5];
        uint b6 = entry.SubBlocks[6];
        if (b5 == 0 || b5 >= (uint)entry.ByteLength) return null;
        int mStart = (int)entry.ByteOffset + (int)b5;
        int mLen = b6 > b5 && b6 <= (uint)entry.ByteLength ? (int)(b6 - b5) : entry.ByteLength - (int)b5;
        if (mStart < 0 || mLen < 8 || mStart + mLen > stgOutBytes.Length) return null;
        byte[] mRaw = stgOutBytes.Slice(mStart, mLen).ToArray();
        var packed = new Wild3PackedBlock(mRaw);
        if (!packed.IsMesh) return null;
        byte[] expanded;
        try { expanded = packed.Expand(); }
        catch (InvalidDataException) { return null; }

        byte[] dRaw = [];
        if (b1 > 0 && b2 > b1 && b2 <= (uint)entry.ByteLength && (int)entry.ByteOffset + (int)b2 <= stgOutBytes.Length)
            dRaw = stgOutBytes.Slice((int)entry.ByteOffset + (int)b1, (int)(b2 - b1)).ToArray();

        // Stage texture remap rows start at offset 0x40 for slot 0; sub-block 0 holds this tile's 64-byte remap table.
        byte[] texRemap = new byte[0x40 + 0x40];
        Array.Fill(texRemap, (byte)0xFF);
        if (b0 > 0 && b1 > b0 && b1 <= (uint)entry.ByteLength && (int)entry.ByteOffset + (int)b1 <= stgOutBytes.Length)
        {
            int rLen = Math.Min(0x40, (int)(b1 - b0));
            stgOutBytes.Slice((int)entry.ByteOffset + (int)b0, rLen).CopyTo(texRemap.AsSpan(0x40, rLen));
        }

        Wild3StageModel model = Wild3Map.ReadModelWithMaterials(dRaw, expanded, texRemap, modelSlot: 0, isStaticRoom: true);
        return model.Parts.Count > 0 ? model : null;
    }

    /// <summary>Decodes an LZSS-packed VIF/GIF mesh from <c>STG/STGOBJ.BIN</c> entry <paramref name="index"/>.</summary>
    public Wild3StageMesh? DecodeStageObjectMesh(ReadOnlySpan<byte> stgObjBytes, int index)
    {
        if (index < 0 || index >= StageObjects.Count) return null;
        Wild3StageObjectEntry entry = StageObjects[index];
        if (entry.ByteLength < 8 || entry.ByteOffset + entry.ByteLength > stgObjBytes.Length) return null;
        return TryDecodePackedMesh(stgObjBytes.Slice(entry.ByteOffset, entry.ByteLength).ToArray());
    }

    private static Wild3StageMesh? TryDecodePackedMesh(byte[] raw)
    {
        try
        {
            var packed = new Wild3PackedBlock(raw);
            if (!packed.IsMesh) return null;
            byte[] expanded = packed.Expand();
            Wild3StageMesh mesh = Wild3StageMesh.Read(expanded);
            return mesh.TriangleCount > 0 ? mesh : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Decodes one 256x256 8bpp shared field object texture sheet (index 0 or 1) from <c>STG/STGOBJ.BIN</c>.</summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeStageObjectTexture(ReadOnlySpan<byte> stgObjBytes, ReadOnlySpan<byte> palette1024, int sheetIndex)
    {
        if (sheetIndex < 0 || sheetIndex > 1 || sheetIndex >= StageObjects.Count || palette1024.Length < 1024)
            return null;
        Wild3StageObjectEntry entry = StageObjects[sheetIndex];
        if (entry.ByteLength < 65536 || entry.ByteOffset + 65536 > stgObjBytes.Length) return null;
        ReadOnlySpan<byte> indices = stgObjBytes.Slice(entry.ByteOffset, 65536);
        byte[] rgba = new byte[256 * 256 * 4];
        for (int i = 0; i < 65536; i++)
        {
            int ci = indices[i];
            int blk = ci & 0x18;
            if (blk == 0x08) ci += 8;
            else if (blk == 0x10) ci -= 8;
            int p = ci * 4;
            int d = i * 4;
            rgba[d] = palette1024[p];
            rgba[d + 1] = palette1024[p + 1];
            rgba[d + 2] = palette1024[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, palette1024[p + 3] * 2);
        }
        return (256, 256, rgba);
    }
}
