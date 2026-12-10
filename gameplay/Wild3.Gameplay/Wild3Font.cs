// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;

namespace Wol.Games.Wild3;

/// <summary>One glyph's proportional metrics read from <c>SCUS_972.03</c> (<c>0x002B3876</c>).</summary>
/// <param name="LeftBearing">Signed horizontal offset in pixels.</param>
/// <param name="Advance">Horizontal advance width in pixels (at 24×24 native size).</param>
public readonly record struct Wild3GlyphMetrics(sbyte LeftBearing, byte Advance);

/// <summary>Which of the retail executable's built-in font faces to read.</summary>
public enum Wild3FontFace
{
    /// <summary>Style 0: 24×24 4bpp primary sans-serif face (<c>0x00477950</c>).</summary>
    Main24 = 0,
    /// <summary>Style 1/2: 24×24 4bpp alternate face (<c>0x0048F6B0</c>).</summary>
    Alt24 = 1,
    /// <summary>Style 3: 24×24 4bpp third face (<c>0x004A7410</c>).</summary>
    Third24 = 3,
    /// <summary>Style 4: 16×16 4bpp compact UI face (<c>0x004BF170</c>).</summary>
    Compact16 = 4,
    /// <summary>Style 5: 16×16 4bpp alternate compact face (<c>0x004C9AF0</c>).</summary>
    Alt16 = 5,
}

/// <summary>
/// Wild Arms 3's retail bitmap font read directly from the installed <c>SCUS_972.03</c> executable:
/// <list type="bullet">
/// <item>Character-to-slot table at <c>0x002B3490</c> (11 groups of <c>{u16 base, u16 firstSlot}</c>).</item>
/// <item>Per-face, per-slot proportional metrics from <c>0x002B35D0</c>, one table of <c>0x2A6</c> bytes for each face
/// style in turn (<c>{sbyte leftBearing, byte advance}</c>): the executable's layout reads
/// <c>0x2B35D0 + style * 0x2A6 + slot * 2</c>.</item>
/// <item>4-bit anti-aliased glyph bitmaps at <c>0x00477950</c> (24×24, 288 bytes/glyph) and <c>0x004BF170</c> (16×16, 128 bytes/glyph).</item>
/// </list>
/// </summary>
public sealed class Wild3Font
{
    /// <summary>Virtual address of the 11-entry character-to-slot table.</summary>
    public const uint GroupTableAddress = 0x002B3490;

    /// <summary>Number of groups in the character-to-slot table.</summary>
    public const int GroupCount = 11;

    /// <summary>Virtual address of the first face's per-slot proportional metrics table (2 bytes per slot).</summary>
    public const uint MetricsTableAddress = 0x002B35D0;

    /// <summary>How many bytes one face's metrics table takes; the faces' tables follow one another.</summary>
    public const int MetricsTableStride = 0x2A6;

    /// <summary>Total number of glyph slots in the built-in font tables.</summary>
    public const int SlotCount = 340;

    private readonly byte[] _elf;
    private readonly ushort[] _groupBase = new ushort[GroupCount];
    private readonly ushort[] _groupFirst = new ushort[GroupCount];

    public Wild3Font(byte[] executable)
    {
        _elf = executable;
        int tableOff = FileOffset(GroupTableAddress);
        for (int i = 0; i < GroupCount; i++)
        {
            _groupBase[i] = BinaryPrimitives.ReadUInt16LittleEndian(_elf.AsSpan(tableOff + i * 4, 2));
            _groupFirst[i] = BinaryPrimitives.ReadUInt16LittleEndian(_elf.AsSpan(tableOff + i * 4 + 2, 2));
        }
    }

    /// <summary>Native pixel size (width and height) of one glyph in <paramref name="face"/>.</summary>
    public static int GlyphSize(Wild3FontFace face) => face is Wild3FontFace.Compact16 or Wild3FontFace.Alt16 ? 16 : 24;

    /// <summary>Virtual address of the glyph bitmap table for <paramref name="face"/>.</summary>
    public static uint FaceAddress(Wild3FontFace face) => face switch
    {
        Wild3FontFace.Main24 => 0x00477950,
        Wild3FontFace.Alt24 => 0x0048F6B0,
        Wild3FontFace.Third24 => 0x004A7410,
        Wild3FontFace.Compact16 => 0x004BF170,
        Wild3FontFace.Alt16 => 0x004C9AF0,
        _ => 0x00477950,
    };

    /// <summary>Maps an ASCII character to the retail Shift-JIS code used by <c>0x11B190</c>, or 0 if unmapped.</summary>
    public static ushort AsciiToCode(char ch)
    {
        if (ch is >= '0' and <= '9') return (ushort)(0x824F + (ch - '0'));
        if (ch is >= 'A' and <= 'Z') return (ushort)(0x8260 + (ch - 'A'));
        if (ch is >= 'a' and <= 'z') return (ushort)(0x8281 + (ch - 'a'));
        return ch switch
        {
            ' ' => 0x8140,
            ',' => 0x8143,
            '.' => 0x8144,
            ':' => 0x8146,
            ';' => 0x8147,
            '?' => 0x8148,
            '!' => 0x8149,
            '-' => 0x815B,
            '/' => 0x815E,
            '\'' => 0x8166,
            // the routine draws a bare parenthesis as the white corner brackets that set off a title, 『 and 』, and only
            // an escaped one (\( and \), which the text decoders turn into the full-width pair) as a parenthesis
            '(' => 0x8177,
            ')' => 0x8178,
            '\uFF08' => 0x8169,
            '\uFF09' => 0x816A,
            '<' => 0x8173,
            '>' => 0x8174,
            '@' => 0x8175,
            '{' => 0x8179,
            '}' => 0x817A,
            '+' => 0x817B,
            '%' => 0x8193,
            '#' => 0x8194,
            '&' => 0x8195,
            '*' => 0x8196,
            _ => 0,
        };
    }

    /// <summary>Maps a Shift-JIS character code to its glyph slot index via <c>0x11B770</c>, or -1 if unmapped.</summary>
    public int SlotOfCode(ushort code)
    {
        byte hi = (byte)(code >> 8);
        byte lo = (byte)(code & 0xFF);
        int group = hi switch
        {
            0x81 when lo is >= 0x40 and < 0x7F => 0,
            0x81 when lo is >= 0x80 and < 0x91 => 1,
            0x81 when lo is >= 0x93 and < 0x98 => 2,
            0x81 when lo is >= 0x99 and < 0xAD => 3,
            0x81 when lo is >= 0xF2 and < 0xF5 => 4,
            0x82 when lo is >= 0x4F and < 0x59 => 5,
            0x82 when lo is >= 0x60 and < 0x7A => 6,
            0x82 when lo is >= 0x81 and < 0x9B => 7,
            0x82 when lo is >= 0x9F and < 0xF2 => 8,
            0x83 when lo is >= 0x40 and < 0x7F => 9,
            0x83 when lo is >= 0x80 and < 0x97 => 10,
            _ => -1,
        };
        if (group < 0) return -1;
        int slot = (code - _groupBase[group]) + _groupFirst[group];
        return slot >= 0 && slot < SlotCount ? slot : -1;
    }

    /// <summary>Maps an ASCII character to its retail glyph slot index, or -1 if unmapped.</summary>
    public int SlotOf(char ch)
    {
        ushort code = AsciiToCode(ch);
        return code == 0 ? -1 : SlotOfCode(code);
    }

    /// <summary>Measures the exact proportional pixel width of <paramref name="text"/> using retail kerning metrics.</summary>
    public float MeasureStringWidth(string text, Wild3FontFace face = Wild3FontFace.Main24)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float total = 0f;
        foreach (char ch in text) total += SlotOf(ch) >= 0 ? AdvanceOf(ch, face) : 7f;
        return total;
    }

    /// <summary>Wraps <paramref name="text"/> into lines fitting within <paramref name="maxWidthPixels"/> using retail proportional metrics.</summary>
    public string WrapText(string text, float maxWidthPixels, Wild3FontFace face = Wild3FontFace.Compact16)
    {
        if (string.IsNullOrEmpty(text) || maxWidthPixels <= 0f) return text;
        var lines = new System.Collections.Generic.List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            string[] words = paragraph.Split(' ');
            string current = "";
            foreach (string word in words)
            {
                string candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && MeasureStringWidth(candidate, face) > maxWidthPixels)
                {
                    lines.Add(current);
                    current = word;
                }
                else
                {
                    current = candidate;
                }
            }
            lines.Add(current);
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// How far the executable's layout moves along after <paramref name="ch"/> in <paramref name="face"/>: the face's
    /// metric advance less one, the space (0x8140) 8 less one. The fifth face (style 5) widens every glyph by 2 and its
    /// space is 6; the compact face (style 4) gives the space 6 and every other glyph its advance less one.
    /// </summary>
    public int AdvanceOf(char ch, Wild3FontFace face = Wild3FontFace.Main24)
    {
        ushort code = AsciiToCode(ch);
        bool space = code == 0x8140;
        if (face == Wild3FontFace.Compact16) return space ? 6 : MetricsOf(SlotOfCode(code), face).Advance - 1;
        int advance = MetricsOf(SlotOfCode(code), face).Advance;
        if (face == Wild3FontFace.Alt16) advance += 2;
        if (space) advance = face == Wild3FontFace.Alt16 ? 6 : 8;
        return advance - 1;
    }

    /// <summary>The proportional metrics of <paramref name="slot"/> in <paramref name="face"/>'s own table.</summary>
    public Wild3GlyphMetrics MetricsOf(int slot, Wild3FontFace face = Wild3FontFace.Main24)
    {
        if (slot < 0 || slot >= SlotCount) return new Wild3GlyphMetrics(0, 12);
        int off = FileOffset(MetricsTableAddress) + (int)face * MetricsTableStride + slot * 2;
        return new Wild3GlyphMetrics((sbyte)_elf[off], _elf[off + 1]);
    }

    /// <summary>
    /// Decodes one glyph's 4-bit anti-aliased pixels into an RGBA8 buffer of <c>size * size * 4</c> bytes
    /// (white RGB with 4-bit alpha expanded to 0..255).
    /// </summary>
    public byte[] DecodeGlyphRgba(Wild3FontFace face, int slot)
    {
        int size = GlyphSize(face);
        int bytesPerGlyph = (size * size) / 2;
        byte[] rgba = new byte[size * size * 4];
        if (slot < 0 || slot >= SlotCount) return rgba;
        int off = FileOffset(FaceAddress(face)) + slot * bytesPerGlyph;
        if (off < 0 || off + bytesPerGlyph > _elf.Length) return rgba;
        for (int i = 0; i < size * size; i++)
        {
            byte packed = _elf[off + (i >> 1)];
            int nib = (i & 1) == 0 ? (packed & 0x0F) : (packed >> 4);
            byte alpha = (byte)Math.Min(255, nib * 34);
            int dst = i * 4;
            rgba[dst] = 255;
            rgba[dst + 1] = 255;
            rgba[dst + 2] = 255;
            rgba[dst + 3] = alpha;
        }
        return rgba;
    }

    /// <summary>
    /// Builds a 16-column RGBA8 atlas sheet containing ASCII slots <c>0x20</c>–<c>0x7E</c> (or all <see cref="SlotCount"/>
    /// slots) for rendering or Godot <c>FontFile</c> upload.
    /// </summary>
    public (byte[] Pixels, int Width, int Height, int Columns) BuildAtlasRgba(Wild3FontFace face, int slotCount = 170)
    {
        int size = GlyphSize(face);
        int cols = 16;
        int rows = (slotCount + cols - 1) / cols;
        int width = cols * size;
        int height = rows * size;
        byte[] atlas = new byte[width * height * 4];
        for (int slot = 0; slot < slotCount; slot++)
        {
            byte[] glyph = DecodeGlyphRgba(face, slot);
            int gx = (slot % cols) * size;
            int gy = (slot / cols) * size;
            for (int y = 0; y < size; y++)
            {
                Buffer.BlockCopy(glyph, y * size * 4, atlas, ((gy + y) * width + gx) * 4, size * 4);
            }
        }
        return (atlas, width, height, cols);
    }

    private static int FileOffset(uint virtualAddress) =>
        (int)(virtualAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
}
