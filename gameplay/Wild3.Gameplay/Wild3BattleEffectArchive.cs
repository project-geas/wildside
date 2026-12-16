// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One 8bpp LZSS-packed texture triplet indexed inside <c>BTL/BTLDMED.BIN</c> or <c>BTL/BTLANM.BIN</c>.</summary>
public readonly record struct Wild3BattleTextureEntry(
    int HeaderSlot,
    int ClutOffset,
    int PixelOffset,
    int PixelPackedLength,
    int Width,
    int Height);

/// <summary>
/// Independent decoder for Wild Arms 3's PS2 <c>0x01D00000</c> pointer-table battle texture archives
/// (<c>BTL/BTLDMED.BIN</c> Guardian/Medium sheets and <c>BTL/BTLANM.BIN</c> battle VFX sheets).
/// Each texture is stored as a 16-byte dimension/bpp header, a 1024-byte 256-color PS2 RGBA CLUT,
/// and an LZSS-packed (<see cref="Wild3PackedBlock"/>) 8bpp pixel index buffer.
/// </summary>
public sealed class Wild3BattleEffectArchive
{
    public const string GuardianFile = "BTL/BTLDMED.BIN";
    public const string BattleEffectFile = "BTL/BTLANM.BIN";
    public const uint BaseAddress = 0x01D00000;

    /// <summary>Total pointer-table entries found in the archive header.</summary>
    public int EntryCount { get; }

    /// <summary>All valid 8bpp LZSS-packed texture triplets discovered in the archive.</summary>
    public IReadOnlyList<Wild3BattleTextureEntry> Textures { get; }

    public Wild3BattleEffectArchive(Stream stream)
    {
        long totalLength = stream.Length;
        byte[] header = new byte[(int)Math.Min(4096, totalLength)];
        stream.Seek(0, SeekOrigin.Begin);
        int headerRead = ReadExact(stream, header);

        var offsets = new List<int>();
        for (int i = 0; i + 4 <= headerRead; i += 4)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(i, 4));
            if (ptr < BaseAddress) break;
            long rel = ptr - BaseAddress;
            if (rel >= totalLength) break;
            offsets.Add((int)rel);
        }

        EntryCount = offsets.Count;
        var textures = new List<Wild3BattleTextureEntry>();
        byte[] dimBuf = new byte[16];
        for (int i = 0; i + 2 < offsets.Count; i++)
        {
            int len0 = offsets[i + 1] - offsets[i];
            int len1 = offsets[i + 2] - offsets[i + 1];
            int len2 = (i + 3 < offsets.Count ? offsets[i + 3] : (int)Math.Min(totalLength, int.MaxValue)) - offsets[i + 2];
            if (len0 != 16 || len1 != 1024 || len2 < 8) continue;

            stream.Seek(offsets[i], SeekOrigin.Begin);
            if (ReadExact(stream, dimBuf) < 16) continue;
            uint wRaw = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(0, 4));
            uint hRaw = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(4, 4));
            uint bpp = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(12, 4));
            int width = (int)(wRaw > 1024 ? wRaw >> 16 : wRaw);
            int height = (int)(hRaw > 1024 ? hRaw >> 16 : hRaw);
            if (bpp != 8 || width is < 16 or > 512 || height is < 16 or > 512) continue;
            textures.Add(new Wild3BattleTextureEntry(i, offsets[i + 1], offsets[i + 2], len2, width, height));
        }
        Textures = textures;
    }

    /// <summary>
    /// Retail <c>BTL/BTLANM.BIN</c> header slots for the 4 Drifters' individual 128×128 8bpp steed coats
    /// (<c>SCUS_972.03 0x00166B98..0x00166D3C</c>: 0=Virginia snow-white, 18=Jet chestnut, 21=Clive dark bay w/ blaze, 24=Gallows blue-black).
    /// </summary>
    public static readonly int[] DrifterHorseHeaderSlots = [0, 18, 21, 24];

    /// <summary>Decodes the retail 128×128 8bpp steed texture for Drifter <paramref name="drifterIndex"/> (0..3) from <c>BTL/BTLANM.BIN</c>.</summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeDrifterHorseTexture(Stream stream, int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex >= DrifterHorseHeaderSlots.Length) return null;
        int wantSlot = DrifterHorseHeaderSlots[drifterIndex];
        for (int i = 0; i < Textures.Count; i++)
        {
            if (Textures[i].HeaderSlot == wantSlot)
                return DecodeTexture(stream, i);
        }
        return null;
    }

    /// <summary>Decodes 8bpp texture <paramref name="textureIndex"/> into RGBA8 pixels.</summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeTexture(Stream stream, int textureIndex)
    {
        if (textureIndex < 0 || textureIndex >= Textures.Count) return null;
        Wild3BattleTextureEntry entry = Textures[textureIndex];

        byte[] palette = new byte[1024];
        stream.Seek(entry.ClutOffset, SeekOrigin.Begin);
        if (ReadExact(stream, palette) < 1024) return null;

        byte[] packed = new byte[entry.PixelPackedLength];
        stream.Seek(entry.PixelOffset, SeekOrigin.Begin);
        int read = ReadExact(stream, packed);
        if (read < 8) return null;

        byte[] indices = new Wild3PackedBlock(read == packed.Length ? packed : packed[..read]).Expand();
        int pixelCount = entry.Width * entry.Height;
        if (indices.Length < pixelCount) return null;

        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < pixelCount; i++)
        {
            int ci = indices[i];
            int blk = ci & 0x18;
            int p = (blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci) * 4;
            int d = i * 4;
            rgba[d] = palette[p];
            rgba[d + 1] = palette[p + 1];
            rgba[d + 2] = palette[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, palette[p + 3] * 2);
        }
        return (entry.Width, entry.Height, rgba);
    }

    private static int ReadExact(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }
}
