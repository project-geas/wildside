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
    /// The bold slab-serif face the Load window writes `SLOT 1` and the file numbers in: block 1 is a 512-wide 4-bit sheet,
    /// and from its row 40 it holds 12 by 16 cells in the order of <see cref="BoldFaceCharacters"/>. A pixel's value is its
    /// coverage, 13 being solid. The face has no space: a space advances one cell.
    /// </summary>
    public const int BoldFaceBlock = 1, BoldFaceSheetWidth = 512, BoldFaceTop = 40, BoldFaceCell = 12, BoldFaceHeight = 16, BoldFaceSolid = 13;
    public const string BoldFaceCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:/?!.-";

    /// <summary>
    /// Block 2 (a 512-wide 4-bit sheet) holds the field's marks at its left edge: the hand-drawn "!" shown over the
    /// player when an enemy is near (17 by 47 from 3, 65) and the down-pointing triangle the Character Selection hangs
    /// over the chosen Drifter (22 by 21 from 0, 120). A pixel's value is its coverage, 15 being solid.
    /// </summary>
    public const int MarkBlock = 2, MarkSheetWidth = 512, MarkSolid = 15;
    public static readonly (int X, int Y, int Width, int Height) EncounterMark = (3, 65, 17, 47), ChoiceMark = (0, 120, 22, 21);

    /// <summary>A rectangle of a 4-bit sheet as coverage, 0 to 255, row by row.</summary>
    public byte[] Coverage(int blockIndex, int sheetWidth, (int X, int Y, int Width, int Height) rect, int solid)
    {
        var coverage = new byte[rect.Width * rect.Height];
        foreach (Wild3SysBlock block in ExpandedBlocks)
        {
            if (block.Index != blockIndex) continue;
            for (int y = 0; y < rect.Height; y++)
                for (int x = 0; x < rect.Width; x++)
                {
                    int i = (rect.Y + y) * sheetWidth + rect.X + x;
                    if ((i >> 1) >= block.Expanded.Length) continue;
                    int value = (i & 1) == 0 ? block.Expanded[i >> 1] & 0x0F : block.Expanded[i >> 1] >> 4;
                    coverage[y * rect.Width + x] = (byte)Math.Min(255, value * 255 / solid);
                }
        }
        return coverage;
    }

    /// <summary>The bold face's row of cells as coverage, 0 to 255, <see cref="BoldFaceSheetWidth"/> by <see cref="BoldFaceHeight"/>.</summary>
    public byte[] BoldFaceCoverage()
    {
        var coverage = new byte[BoldFaceSheetWidth * BoldFaceHeight];
        Wild3SysBlock? found = null;
        foreach (Wild3SysBlock b in ExpandedBlocks)
            if (b.Index == BoldFaceBlock) { found = b; break; }
        if (found is not { } block) return coverage;
        for (int y = 0; y < BoldFaceHeight; y++)
            for (int x = 0; x < BoldFaceSheetWidth; x++)
            {
                int i = (BoldFaceTop + y) * BoldFaceSheetWidth + x;
                if ((i >> 1) >= block.Expanded.Length) continue;
                int value = (i & 1) == 0 ? block.Expanded[i >> 1] & 0x0F : block.Expanded[i >> 1] >> 4;
                coverage[y * BoldFaceSheetWidth + x] = (byte)Math.Min(255, value * 255 / BoldFaceSolid);
            }
        return coverage;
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

    /// <summary>
    /// Decodes an 8-bit indexed sheet from <see cref="ExpandedBlocks"/> (e.g. blocks 7–10 = 256×256 Drifter character
    /// sheets) into RGBA8 pixels using 256-colour CSM1-unswizzled palette <paramref name="palette256Index"/> from block 0.
    /// </summary>
    public byte[] Decode8BppSheetRgba(int blockIndex, int width, int palette256Index)
    {
        Wild3SysBlock? found = null;
        foreach (Wild3SysBlock b in ExpandedBlocks)
            if (b.Index == blockIndex) { found = b; break; }
        if (found is not { } block || width <= 0) return [];
        int palBase = palette256Index * 1024;
        if (palBase < 0 || palBase + 1024 > PaletteBytes.Length) return [];
        byte[] rgba = new byte[block.Expanded.Length * 4];
        for (int i = 0; i < block.Expanded.Length; i++)
        {
            int ci = block.Expanded[i];
            int blk = ci & 0x18;
            if (blk == 0x08) ci += 8;
            else if (blk == 0x10) ci -= 8;
            int p = palBase + ci * 4;
            int dst = i * 4;
            rgba[dst] = PaletteBytes[p];
            rgba[dst + 1] = PaletteBytes[p + 1];
            rgba[dst + 2] = PaletteBytes[p + 2];
            rgba[dst + 3] = (byte)Math.Min(255, PaletteBytes[p + 3] * 2);
        }
        return rgba;
    }

    /// <summary>
    /// Decodes the 256×256 retail character texture sheet (with 64×64 anime face portrait at top-left) for Drifter
    /// <paramref name="drifterIndex"/> (0=Virginia, 1=Jet, 2=Clive, 3=Gallows) from <c>SYS/SYS.BIN</c> blocks 7–10 / palettes 6–9.
    /// </summary>
    public byte[] DecodeDrifterTextureRgba(int drifterIndex)
    {
        int idx = Math.Clamp(drifterIndex, 0, 3);
        return Decode8BppSheetRgba(7 + idx, 256, 6 + idx);
    }

    /// <summary>Reads one RGBA8888 colour from palette <paramref name="paletteIndex"/> (16 colours/palette, PS2 alpha x2).</summary>
    public (byte R, byte G, byte B, byte A) ReadPaletteColorRgba(int paletteIndex, int colorIndex)
    {
        int off = (paletteIndex * 16 + colorIndex) * 4;
        if (off < 0 || off + 4 > PaletteBytes.Length) return (0, 0, 0, 0);
        return (PaletteBytes[off], PaletteBytes[off + 1], PaletteBytes[off + 2], (byte)Math.Min(255, PaletteBytes[off + 3] * 2));
    }
}
