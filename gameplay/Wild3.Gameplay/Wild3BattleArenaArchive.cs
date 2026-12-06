// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One battle arena / camera-rail block indexed by <c>STG/BTLKAR.BIN</c>.</summary>
public readonly record struct Wild3BattleArenaEntry(int Slot, int ByteOffset, int ByteLength, bool IsPackedBlock);

/// <summary>One battle character/object block indexed by <c>BTL/BTLODT.BIN</c> (base <c>0x01D00000</c>).</summary>
public readonly record struct Wild3BattleObjectEntry(int Index, int ByteOffset, int ByteLength);

/// <summary>
/// Independent decoder for Wild Arms 3's battle arena archive (<c>STG/BTLKAR.BIN</c>, 132-slot header with 124
/// populated entries) and battle actor/object archive (<c>BTL/BTLODT.BIN</c>, PS2 base <c>0x01D00000</c>).
/// </summary>
public sealed class Wild3BattleArenaArchive
{
    public const string ArenaFile = "STG/BTLKAR.BIN";
    public const string BattleObjectFile = "BTL/BTLODT.BIN";
    public const int HeaderSlotCount = 132;
    public const uint BattleObjectBaseAddress = 0x01D00000;

    public IReadOnlyList<Wild3BattleArenaEntry> Arenas { get; }
    public IReadOnlyList<Wild3BattleObjectEntry> BattleObjects { get; }

    public Wild3BattleArenaArchive(ReadOnlySpan<byte> btlKarHeaderAndData, ReadOnlySpan<byte> btlOdtHeader, long btlOdtLength)
    {
        Arenas = IndexArenas(btlKarHeaderAndData);
        BattleObjects = IndexBattleObjects(btlOdtHeader, btlOdtLength);
    }

    private static IReadOnlyList<Wild3BattleArenaEntry> IndexArenas(ReadOnlySpan<byte> data)
    {
        var raw = new List<(int Slot, int Off)>();
        int slots = Math.Min(HeaderSlotCount, data.Length / 4);
        for (int i = 0; i < slots; i++)
        {
            uint off = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i * 4, 4));
            if (off > 0 && off < (uint)data.Length) raw.Add((i, (int)off));
        }
        var result = new Wild3BattleArenaEntry[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            int start = raw[i].Off;
            int end = i + 1 < raw.Count ? raw[i + 1].Off : data.Length;
            int len = Math.Max(0, end - start);
            bool packed = len >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(start, 4)) is > 0 and < 0x100000
                && (data[start + 4] == 0xFF || data[start + 4] == 0xF9);
            result[i] = new Wild3BattleArenaEntry(raw[i].Slot, start, len, packed);
        }
        return result;
    }

    private static IReadOnlyList<Wild3BattleObjectEntry> IndexBattleObjects(ReadOnlySpan<byte> header, long totalLength)
    {
        var offsets = new List<int>();
        int maxSlots = Math.Min(64, header.Length / 4);
        for (int i = 0; i < maxSlots; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(i * 4, 4));
            if (ptr == 0 || ptr < BattleObjectBaseAddress) break;
            long rel = ptr - BattleObjectBaseAddress;
            if (rel >= totalLength) break;
            offsets.Add((int)rel);
        }
        var result = new Wild3BattleObjectEntry[offsets.Count];
        for (int i = 0; i < offsets.Count; i++)
        {
            int start = offsets[i];
            int end = i + 1 < offsets.Count ? offsets[i + 1] : (int)Math.Min(totalLength, int.MaxValue);
            result[i] = new Wild3BattleObjectEntry(i, start, Math.Max(0, end - start));
        }
        return result;
    }

    /// <summary>
    /// Decodes one 256x256 8bpp texture sheet (index 0..3) and its paired 1024-byte PS2 RGBA CLUT from <c>BTL/BTLODT.BIN</c>.
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeBattleObjectTexture(Stream btlOdtStream, int sheetIndex)
    {
        int clutSlot = 2 + sheetIndex * 3;
        int pixelSlot = 3 + sheetIndex * 3;
        if (sheetIndex < 0 || pixelSlot >= BattleObjects.Count) return null;
        Wild3BattleObjectEntry clut = BattleObjects[clutSlot];
        Wild3BattleObjectEntry pix = BattleObjects[pixelSlot];
        if (clut.ByteLength < 1024 || pix.ByteLength < 65536) return null;

        byte[] palette = new byte[1024];
        btlOdtStream.Seek(clut.ByteOffset, SeekOrigin.Begin);
        if (btlOdtStream.Read(palette, 0, 1024) < 1024) return null;

        byte[] indices = new byte[65536];
        btlOdtStream.Seek(pix.ByteOffset, SeekOrigin.Begin);
        int read = 0;
        while (read < indices.Length)
        {
            int n = btlOdtStream.Read(indices, read, indices.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 65536) return null;

        byte[] rgba = new byte[256 * 256 * 4];
        for (int i = 0; i < 65536; i++)
        {
            int p = indices[i] * 4;
            int d = i * 4;
            rgba[d] = palette[p];
            rgba[d + 1] = palette[p + 1];
            rgba[d + 2] = palette[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, palette[p + 3] * 2);
        }
        return (256, 256, rgba);
    }
}
