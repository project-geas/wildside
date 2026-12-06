// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>One decompressed block inside <c>SYS/SYS.BIN</c> (based at <c>0x01D00000</c>).</summary>
public readonly record struct Wild3SysBlock(int Index, int Offset, int StoredLength, byte[] Expanded);

/// <summary>
/// Wild Arms 3's system asset archive (<c>SYS/SYS.BIN</c>): 14 blocks indexed by a <c>0x01D00000</c>-based pointer
/// table: block 0 holds 24,576 bytes of RGBA palettes, blocks 1–11 are LZSS-compressed UI/font/window sheets
/// expanded by <see cref="Wild3PackedBlock.Expand"/>, and block 12 is the system SFX bank (<see cref="Wild3SfxBank"/>).
/// </summary>
public sealed class Wild3SysArchive
{
    public const string File = "SYS/SYS.BIN";
    public const uint BaseAddress = 0x01D00000;
    public const int BlockCount = 14;
    public const int PaletteBlockIndex = 0;

    /// <summary>Raw palette bytes from block 0 (24,576 bytes of PS2 RGBA entries).</summary>
    public byte[] PaletteBytes { get; }

    /// <summary>LZSS-expanded blocks 1–11 (UI frames, dialogue borders, icons, system sheets).</summary>
    public IReadOnlyList<Wild3SysBlock> ExpandedBlocks { get; }

    public Wild3SysArchive(byte[] sysBin)
    {
        var ptrs = new uint[BlockCount];
        for (int i = 0; i < BlockCount; i++)
            ptrs[i] = BinaryPrimitives.ReadUInt32LittleEndian(sysBin.AsSpan(i * 4, 4));

        int palOff = (int)(ptrs[0] - BaseAddress);
        int palLen = (int)(ptrs[1] - ptrs[0]);
        PaletteBytes = new byte[palLen];
        Buffer.BlockCopy(sysBin, palOff, PaletteBytes, 0, palLen);

        var blocks = new List<Wild3SysBlock>(11);
        for (int i = 1; i <= 11; i++)
        {
            int off = (int)(ptrs[i] - BaseAddress);
            int len = (int)(ptrs[i + 1] - ptrs[i]);
            byte[] stored = new byte[len];
            Buffer.BlockCopy(sysBin, off, stored, 0, len);
            byte[] expanded = new Wild3PackedBlock(stored).Expand();
            blocks.Add(new Wild3SysBlock(i, off, len, expanded));
        }
        ExpandedBlocks = blocks;
    }

    /// <summary>
    /// Decodes a 4-bit indexed sheet from <see cref="ExpandedBlocks"/> (e.g. block 2 = 512×280 UI/window frames)
    /// into RGBA8 pixels using 16-colour palette <paramref name="paletteIndex"/> from block 0.
    /// </summary>
    public byte[] Decode4BppSheetRgba(int blockIndex, int width, int paletteIndex = 0)
    {
        Wild3SysBlock? found = null;
        foreach (Wild3SysBlock b in ExpandedBlocks)
            if (b.Index == blockIndex) { found = b; break; }
        if (found is not { } block || width <= 0) return [];
        int pixelCount = block.Expanded.Length * 2;
        int palOff = paletteIndex * 16 * 4;
        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < pixelCount; i++)
        {
            byte packed = block.Expanded[i >> 1];
            int idx = (i & 1) == 0 ? (packed & 0x0F) : (packed >> 4);
            int p = palOff + idx * 4;
            int dst = i * 4;
            if (p + 3 < PaletteBytes.Length)
            {
                rgba[dst] = PaletteBytes[p];
                rgba[dst + 1] = PaletteBytes[p + 1];
                rgba[dst + 2] = PaletteBytes[p + 2];
                rgba[dst + 3] = (byte)Math.Min(255, PaletteBytes[p + 3] * 2);
            }
        }
        return rgba;
    }

    /// <summary>Reads one RGBA8888 colour from palette <paramref name="paletteIndex"/> (16 colours/palette, PS2 alpha x2).</summary>
    public (byte R, byte G, byte B, byte A) ReadPaletteColorRgba(int paletteIndex, int colorIndex)
    {
        int off = (paletteIndex * 16 + colorIndex) * 4;
        if (off < 0 || off + 4 > PaletteBytes.Length) return (0, 0, 0, 0);
        return (PaletteBytes[off], PaletteBytes[off + 1], PaletteBytes[off + 2], (byte)Math.Min(255, PaletteBytes[off + 3] * 2));
    }
}
