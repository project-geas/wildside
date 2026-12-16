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

    /// <summary>
    /// The field's counters (block 1, a 512-wide 4-bit sheet): the words GELLA (56 by 18 from 456, 80) and TIME (46 by
    /// 18 from 344, 80) and the large digits 0 to 9 (18 by 24 a cell from 0, 56), all in the grey ramp of palette
    /// block 12's first half. The field draws the digits at 13 by 17.
    /// </summary>
    public const int CounterBlock = 1, CounterSheetWidth = 512, CounterWordClut = 12;
    public static readonly (int X, int Y, int Width, int Height) GellaWord = (456, 80, 56, 18), TimeWord = (344, 80, 46, 18);
    public const int CounterDigitX = 0, CounterDigitY = 56, CounterDigitCell = 18, CounterDigitHeight = 24;

    /// <summary>
    /// The damage digits 0 to 9 (block 1, 16 by 16 a cell from 240, 128): a light figure on a dark rim, index 15 being
    /// the cell's ground. A hit's number is drawn in them on the struck enemy, as the longplay's "21" (902 s).
    /// </summary>
    public const int DamageDigitX = 240, DamageDigitY = 128, DamageDigitCell = 16, DamageDigitGround = 15;

    /// <summary>
    /// The damage digits' colours by index, as the longplay shows them: 1 to 3 the black rim, 4 to 10 rising to the
    /// white figure of 11 and above, 0 and the ground clear. No palette block of the disc's colours gives a clear
    /// ground with a black rim and a white figure, so the ramp is the indices' own order.
    /// </summary>
    public static Color32[] DamageDigitPalette()
    {
        var colours = new Color32[16];
        for (int i = 1; i < DamageDigitGround; i++)
        {
            byte v = (byte)Math.Clamp((i - 3) * 32, 0, 255);
            colours[i] = new Color32(v, v, v, 255);
        }
        return colours;
    }

    /// <summary>The words ECN (37 by 18 from 392, 80) and the slash (10 by 16 from 444, 40) of the ECN gauge, same sheet.</summary>
    public static readonly (int X, int Y, int Width, int Height) EcnWord = (392, 80, 37, 18), Slash = (444, 40, 10, 16);

    /// <summary>The word TOOLS: (62 by 18 from 280, 80), same sheet, shown before the field tool's icon.</summary>
    public static readonly (int X, int Y, int Width, int Height) ToolsWord = (280, 80, 62, 18);

    /// <summary>
    /// Retail battle &amp; field floating callout bitmaps on <c>SYS/SYS.BIN</c> block 1 (<c>512</c>-wide 4bpp):
    /// <c>MISS!</c>, <c>NO EFFECT!</c>, <c>BLOWN AWAY!</c>, <c>CONDITION GREEN!</c>, <c>FORCE LEVEL UP!</c>, and
    /// <c>CANCELLED!!</c> (Migrant Encounter cancel).
    /// </summary>
    public static readonly (int X, int Y, int Width, int Height)
        MissWord = (0, 168, 69, 24),
        NoEffectWord = (72, 168, 142, 24),
        BlownAwayWord = (216, 168, 128, 24),
        ConditionGreenWord = (0, 208, 132, 16),
        ForceLevelUpWord = (2, 224, 128, 16),
        CancelledWord = (0, 240, 136, 16);

    /// <summary>Retail <c>SYS[0]</c> 16-colour CLUT blocks for parchment text, battle heal/critical callouts, and window chrome.</summary>
    public const int ParchmentGreenClut = 1, WindowChromeClut = 8, WindowCursorGreenClut = 9, ContinueBannerClut = 10, HealDigitClut = 14, CriticalDigitClut = 15;

    /// <summary>
    /// Retail UI chrome, ECN pyramid gauge, and Game Over <c>CONTINUE? / Yes / No</c> bitmaps on <c>SYS/SYS.BIN</c>
    /// block 2 (<c>512</c>-wide 4bpp).
    /// </summary>
    public static readonly (int X, int Y, int Width, int Height)
        ParchmentTileRect = (0, 0, 32, 32),
        WindowTabRect = (64, 0, 64, 32),
        BevelCursorRect = (128, 0, 34, 28),
        EcnTriOutlineRect = (1, 217, 62, 62),
        EcnTriFillRect = (65, 217, 62, 62),
        EcnTriFullRect = (129, 217, 62, 62),
        ContinueConRect = (256, 64, 128, 64),
        ContinueTinRect = (384, 64, 128, 64),
        ContinueUeRect = (256, 128, 128, 64),
        ContinueYesRect = (256, 192, 105, 64),
        ContinueNoRect = (384, 192, 83, 64);

    /// <summary>Assembled <c>384×64</c> width/height of the retail <c>CONTINUE?</c> Game Over banner from <c>SYS[2]</c>.</summary>
    public const int ContinueBannerWidth = 384, ContinueBannerHeight = 64;

    /// <summary>
    /// Emerald-green outlined palette for positive HP heal damage digits (<c>SYS[1]</c> row 128), preserving dark rim
    /// contrast and transparent ground index 15 matching <see cref="DamageDigitPalette"/>.
    /// </summary>
    public static Color32[] DamageDigitHealPalette()
    {
        var p = new Color32[16];
        for (int i = 0; i < 15; i++)
        {
            byte g = (byte)Math.Min(255, 64 + i * 14);
            byte r = (byte)(i < 4 ? 8 : Math.Min(180, (i - 3) * 14));
            byte b = (byte)(i < 4 ? 16 : Math.Min(160, 24 + (i - 3) * 12));
            p[i] = new Color32(r, g, b, 255);
        }
        p[15] = new Color32(0, 0, 0, 0);
        return p;
    }

    /// <summary>
    /// Golden-amber outlined palette for critical and weakness-exploit damage digits (<c>SYS[1]</c> row 128),
    /// matching retail Wild Arms 3's high-contrast critical numbers with transparent ground index 15.
    /// </summary>
    public static Color32[] DamageDigitCriticalPalette()
    {
        var p = new Color32[16];
        for (int i = 1; i < DamageDigitGround; i++)
        {
            byte r = (byte)(i < 4 ? 24 : Math.Min(255, 110 + (i - 3) * 14));
            byte g = (byte)(i < 4 ? 12 : Math.Min(232, 64 + (i - 3) * 16));
            byte b = (byte)(i < 4 ? 0 : Math.Min(96, (i - 3) * 8));
            p[i] = new Color32(r, g, b, 255);
        }
        return p;
    }

    /// <summary>
    /// Decodes and stitches the retail <c>384×64</c> <c>CONTINUE?</c> banner from <c>SYS/SYS.BIN</c> block 2
    /// (<see cref="ContinueConRect"/> + <see cref="ContinueTinRect"/> + <see cref="ContinueUeRect"/>).
    /// </summary>
    public byte[] DecodeContinueBannerRgba(int clutBlock = ContinueBannerClut, bool secondHalf = true)
    {
        Color32[] pal = Clut16(clutBlock, secondHalf);
        byte[] con = DecodeRectRgba(MarkBlock, MarkSheetWidth, ContinueConRect, pal);
        byte[] tin = DecodeRectRgba(MarkBlock, MarkSheetWidth, ContinueTinRect, pal);
        byte[] ue = DecodeRectRgba(MarkBlock, MarkSheetWidth, ContinueUeRect, pal);
        var dst = new byte[ContinueBannerWidth * ContinueBannerHeight * 4];
        const int partW = 128;
        for (int y = 0; y < ContinueBannerHeight; y++)
        {
            Buffer.BlockCopy(con, y * partW * 4, dst, (y * ContinueBannerWidth) * 4, partW * 4);
            Buffer.BlockCopy(tin, y * partW * 4, dst, (y * ContinueBannerWidth + partW) * 4, partW * 4);
            Buffer.BlockCopy(ue, y * partW * 4, dst, (y * ContinueBannerWidth + partW * 2) * 4, partW * 4);
        }
        return dst;
    }

    /// <summary>
    /// One 16-colour palette out of block 0. The console keeps them as 256-colour tables whose rows of eight are
    /// interleaved: a block of 32 entries holds rows 0, 2, 1, 3 in that order, so the first 16 colours are rows 0 and
    /// 2 and the second 16 rows 1 and 3. Alpha is the console's (128 opaque), doubled.
    /// </summary>
    public Color32[] Clut16(int clutBlock, bool secondHalf)
    {
        var colours = new Color32[16];
        for (int i = 0; i < 16; i++)
        {
            int row = (i < 8 ? 0 : 2) + (secondHalf ? 1 : 0);
            int p = (clutBlock * 32 + row * 8 + (i & 7)) * 4;
            if (p + 3 >= PaletteBytes.Length) continue;
            colours[i] = new Color32(PaletteBytes[p], PaletteBytes[p + 1], PaletteBytes[p + 2], (byte)Math.Min(255, PaletteBytes[p + 3] * 2));
        }
        return colours;
    }

    /// <summary>A rectangle of a 4-bit sheet in a palette, as RGBA row by row.</summary>
    public byte[] DecodeRectRgba(int blockIndex, int sheetWidth, (int X, int Y, int Width, int Height) rect, Color32[] palette)
    {
        var rgba = new byte[rect.Width * rect.Height * 4];
        foreach (Wild3SysBlock block in ExpandedBlocks)
        {
            if (block.Index != blockIndex) continue;
            for (int y = 0; y < rect.Height; y++)
                for (int x = 0; x < rect.Width; x++)
                {
                    int i = (rect.Y + y) * sheetWidth + rect.X + x;
                    if ((i >> 1) >= block.Expanded.Length) continue;
                    Color32 c = palette[(i & 1) == 0 ? block.Expanded[i >> 1] & 0x0F : block.Expanded[i >> 1] >> 4];
                    int o = (y * rect.Width + x) * 4;
                    rgba[o] = c.R; rgba[o + 1] = c.G; rgba[o + 2] = c.B; rgba[o + 3] = c.A;
                }
        }
        return rgba;
    }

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
    /// <summary>The 256-colour palette of block 0 the interface's icons are drawn in (block 0's bytes from 0x4400).</summary>
    public const int IconPalette = 17;

    /// <summary>The 256-colour palette of block 0 the battle's command icons are drawn in (bytes from 0x4000).</summary>
    public const int CommandIconPalette = 16;

    /// <summary>Colours eight-bit palette indexes by 256-colour palette <paramref name="palette256Index"/> of block 0.</summary>
    public byte[] ColourIndexes(ReadOnlySpan<byte> indexes, int palette256Index)
    {
        int palBase = palette256Index * 1024;
        if (palBase < 0 || palBase + 1024 > PaletteBytes.Length) return [];
        byte[] rgba = new byte[indexes.Length * 4];
        for (int i = 0; i < indexes.Length; i++)
        {
            int ci = indexes[i];
            int blk = ci & 0x18;
            if (blk == 0x08) ci += 8;
            else if (blk == 0x10) ci -= 8;
            int p = palBase + ci * 4;
            rgba[i * 4] = PaletteBytes[p];
            rgba[i * 4 + 1] = PaletteBytes[p + 1];
            rgba[i * 4 + 2] = PaletteBytes[p + 2];
            rgba[i * 4 + 3] = (byte)Math.Min(255, PaletteBytes[p + 3] * 2);
        }
        return rgba;
    }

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

    /// <summary>
    /// Decodes the shared 256×256 retail 8bpp ARM weapon texture sheet (Virginia's twin revolvers, Jet's semi-auto,
    /// Clive's sniper rifle, Gallows's shotgun) from <c>SYS/SYS.BIN</c> block 11 / palette 10 (<c>SCUS_972.03 0x00160858</c>).
    /// </summary>
    public byte[] DecodeDrifterArmsTextureRgba() => Decode8BppSheetRgba(11, 256, 10);

    /// <summary>
    /// Retail 128×128 8bpp system overlay/sketch blocks in <c>SYS/SYS.BIN</c> (<c>0x4000</c> expanded each; blocks 4 and 6
    /// are uploaded to GS VRAM as <c>PSMT8</c> at <c>SCUS_972.03 0x001606A4</c> and <c>0x001606D0</c>).
    /// </summary>
    public const int GrainNoiseBlock = 3;
    public const int ToonRampBlock = 4;
    public const int SketchMaskBlock = 5;
    public const int HalftoneSketchBlock = 6;
    public const int OverlaySheetSize = 128;

    /// <summary>
    /// Decodes one 128×128 retail system overlay/sketch sheet from <c>SYS/SYS.BIN</c> blocks <c>3..6</c> into RGBA8.
    /// Uses the matching <c>SYS[0]</c> 256-colour palette (<c>paletteIndex</c>, defaulting to <c>blockIndex - 1</c>, i.e. palettes 2..5).
    /// </summary>
    public byte[] DecodeSystemOverlaySheetRgba(int blockIndex, int paletteIndex = -1)
    {
        if (blockIndex is < GrainNoiseBlock or > HalftoneSketchBlock) return [];
        int pal = paletteIndex >= 0 ? paletteIndex : blockIndex - 1;
        return Decode8BppSheetRgba(blockIndex, OverlaySheetSize, pal);
    }

    /// <summary>
    /// Renders one 60Hz animated RGBA frame of a 4bpp <c>SYS/SYS.BIN</c> UI sheet (such as block 2, width 512)
    /// using retail <c>SCUS_972.03 0x00403390</c> palette-cycling channels applied onto 256-color CLUT
    /// <paramref name="palette256Index"/> (1 = VRAM page 8964) and sub-palette <paramref name="subPalette"/> (8, 9, or 10).
    /// </summary>
    public byte[] RenderUiSheetPaletteAnimFrame(
        int blockIndex,
        int width,
        int palette256Index,
        int subPalette,
        IReadOnlyList<Wild3PaletteAnimChannel> channels,
        int frameIndex)
    {
        Wild3SysBlock? found = null;
        foreach (Wild3SysBlock b in ExpandedBlocks)
            if (b.Index == blockIndex) { found = b; break; }
        if (found is not { } block || width <= 0) return [];
        int pal256Base = palette256Index * 1024;
        if (pal256Base < 0 || pal256Base + 1024 > PaletteBytes.Length) return [];

        Span<byte> subRgba = stackalloc byte[16 * 4];
        int subBaseColor = Math.Clamp(subPalette, 0, 15) * 16;
        for (int c = 0; c < 16; c++)
        {
            int ci = subBaseColor + c;
            int blk = ci & 0x18;
            int phys = blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci;
            int src = pal256Base + phys * 4;
            subRgba[c * 4] = PaletteBytes[src];
            subRgba[c * 4 + 1] = PaletteBytes[src + 1];
            subRgba[c * 4 + 2] = PaletteBytes[src + 2];
            subRgba[c * 4 + 3] = (byte)Math.Min(255, PaletteBytes[src + 3] * 2);
        }

        for (int i = 0; i < channels.Count; i++)
        {
            Wild3PaletteAnimChannel ch = channels[i];
            int rel = ch.ColorIndex - subBaseColor;
            if (rel < 0 || rel >= 16) continue;
            (_, byte r, byte g, byte b) = Wild3Map.SamplePaletteAnimChannel(ch, frameIndex);
            subRgba[rel * 4] = r;
            subRgba[rel * 4 + 1] = g;
            subRgba[rel * 4 + 2] = b;
        }

        int pixelCount = block.Expanded.Length * 2;
        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < block.Expanded.Length; i++)
        {
            byte packed = block.Expanded[i];
            int lo = packed & 0x0F;
            int hi = packed >> 4;
            int d0 = i * 8;
            rgba[d0] = subRgba[lo * 4];
            rgba[d0 + 1] = subRgba[lo * 4 + 1];
            rgba[d0 + 2] = subRgba[lo * 4 + 2];
            rgba[d0 + 3] = subRgba[lo * 4 + 3];
            rgba[d0 + 4] = subRgba[hi * 4];
            rgba[d0 + 5] = subRgba[hi * 4 + 1];
            rgba[d0 + 6] = subRgba[hi * 4 + 2];
            rgba[d0 + 7] = subRgba[hi * 4 + 3];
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

/// <summary>One colour of a console palette: red, green, blue and alpha, 0 to 255.</summary>
public readonly record struct Color32(byte R, byte G, byte B, byte A);
