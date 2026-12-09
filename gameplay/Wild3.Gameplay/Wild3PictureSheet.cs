// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One of the pictures the disc holds: a sheet of eight-bit indexed pixels and the colour table
/// that gives each of the sheet's 256 indexes a colour.
/// <para>
/// The disc writes the pixels row by row, one byte per pixel, and it keeps the colour tables of a
/// map slice together in one block, one table for each picture that follows the block, in the
/// same order. A colour's alpha is the console's own: a colour of no alpha is transparent and a
/// colour of half alpha is opaque.
/// </para>
/// <para>
/// The sheet does not carry its width. A picture whose length is a perfect square is square, and
/// the disc writes its pictures of 256, 320 and 512 pixels square that way; the width of any
/// other picture is not yet read from the disc.
/// </para>
/// <para>
/// A picture that is sampled wrapped is written with its edge columns and rows twice over: the
/// first column is the last column, and the first row is the last row, so that the sheet runs on
/// without a seam. The disc's own ground is sampled that way, and the sheet it is drawn from is
/// therefore a picture that tiles.
/// </para>
/// </summary>
public sealed class Wild3PictureSheet
{
    /// <summary>How many colours a picture's colour table holds.</summary>
    public const int ColourCount = 256;

    /// <summary>How many bytes a picture's colour table takes.</summary>
    public const int ColourBytes = ColourCount * 4;

    /// <summary>How many families of hue the disc's colours are told apart by.</summary>
    public const int HueFamilies = 6;

    /// <summary>How far apart two channels of a colour must be before the colour counts as coloured.</summary>
    public const byte ColourSpread = 24;

    /// <summary>The picture's width in pixels, or zero when the disc's width of it is not yet known.</summary>
    public int Width { get; }

    /// <summary>The picture's height in pixels, or zero when the disc's width of it is not yet known.</summary>
    public int Height { get; }

    /// <summary>The picture's pixels as the disc writes them: one byte per pixel, row by row.</summary>
    public byte[] Sheet { get; }

    /// <summary>The picture's colour table, in the order the disc gives it.</summary>
    public IReadOnlyList<Wild3Colour> Colours { get; }

    /// <summary>
    /// The picture's pixels as colours: red, green, blue and alpha, four bytes each. The
    /// console's own alpha is scaled to the whole of a byte, so a colour the disc draws
    /// transparent is transparent here too.
    /// </summary>
    public byte[] Pixels { get; }

    /// <summary>Whether the disc's width of this picture is known.</summary>
    public bool Sized => Width > 0;

    /// <summary>Whether the disc draws any colour of this picture transparent.</summary>
    public bool Transparent { get; }

    /// <summary>How many families of hue the picture's colours fall in.</summary>
    public int HueCount { get; }

    /// <summary>Whether the picture runs on sideways without a seam: its first column is its last.</summary>
    public bool TilesHorizontally { get; }

    /// <summary>Whether the picture runs on downwards without a seam: its first row is its last.</summary>
    public bool TilesVertically { get; }

    /// <summary>Whether the picture runs on in both directions without a seam.</summary>
    public bool Tiles => TilesHorizontally && TilesVertically;

    /// <summary>
    /// Reads a picture sheet: the disc's indexed pixels and the colour table that gives them
    /// their colours.
    /// </summary>
    public Wild3PictureSheet(byte[] sheet, byte[] colourTable)
    {
        if (colourTable.Length < ColourBytes)
            throw new ArgumentException($"A picture's colour table holds {colourTable.Length} bytes, not {ColourBytes}.", nameof(colourTable));
        Sheet = sheet;
        var colours = new Wild3Colour[ColourCount];
        for (int index = 0; index < ColourCount; index++)
        {
            int at = index * 4;
            colours[index] = new Wild3Colour(colourTable[at], colourTable[at + 1], colourTable[at + 2], colourTable[at + 3]);
        }
        Colours = colours;
        int side = SquareSide(sheet.Length);
        if (side == 0) side = SquareWithTail(sheet.Length);
        if (side > 0)
        {
            Width = side;
            Height = side;
        }
        int drawn = side > 0 ? side * side : sheet.Length;
        var pixels = new byte[drawn * 4];
        for (int index = 0; index < drawn; index++)
        {
            int ci = sheet[index];
            int blk = ci & 0x18;
            if (blk == 0x08) ci += 8;
            else if (blk == 0x10) ci -= 8;
            Wild3Colour colour = colours[ci];
            int at = index * 4;
            pixels[at] = colour.Red;
            pixels[at + 1] = colour.Green;
            pixels[at + 2] = colour.Blue;
            pixels[at + 3] = (byte)Math.Min(255, colour.Alpha * 255 / 128);
        }
        Pixels = pixels;
        var families = new bool[HueFamilies];
        bool transparent = false;
        foreach (Wild3Colour colour in colours)
        {
            if (colour.Alpha == 0) transparent = true;
            int family = Family(colour);
            if (family >= 0) families[family] = true;
        }
        Transparent = transparent;
        int hues = 0;
        foreach (bool family in families) if (family) hues++;
        HueCount = hues;
        TilesHorizontally = Width > 1 && EdgeIsTwice(sheet, Width, Height, true);
        TilesVertically = Height > 1 && EdgeIsTwice(sheet, Width, Height, false);
    }

    /// <summary>Whether the sheet's edge columns or rows are written twice over, so the picture runs on.</summary>
    private static bool EdgeIsTwice(byte[] sheet, int width, int height, bool across)
    {
        for (int line = 0; line < (across ? height : width); line++)
        {
            int first = across ? line * width : line;
            int last = across ? line * width + width - 1 : (height - 1) * width + line;
            if (sheet[first] != sheet[last]) return false;
        }
        return true;
    }

    /// <summary>
    /// The side of the square a sheet holds when the disc writes a short tail after it, or zero. Gob's Hideout's sky
    /// (slice 22, picture 20) is 256 by 256 with 1,696 bytes after it; a tail under a sixteenth of the square is not
    /// part of the picture.
    /// </summary>
    public static int SquareWithTail(int length)
    {
        int side = 1;
        while ((side * 2) * (side * 2) <= length) side *= 2;
        int tail = length - side * side;
        return side >= 16 && tail > 0 && tail * 16 < side * side ? side : 0;
    }

    /// <summary>
    /// The side of the square a sheet of that length makes, or zero when the length makes no
    /// square. A picture whose length is a perfect square is a square picture.
    /// </summary>
    public static int SquareSide(int length)
    {
        if (length <= 0) return 0;
        int side = (int)Math.Round(Math.Sqrt(length));
        return side * side == length ? side : 0;
    }

    /// <summary>
    /// The family of hue a colour falls in, or -1 when the colour is grey and has no hue. A
    /// colour whose channels lie far apart is coloured; the rest are the greys of the console's
    /// own colour table.
    /// </summary>
    private static int Family(Wild3Colour colour)
    {
        int max = Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));
        int min = Math.Min(colour.Red, Math.Min(colour.Green, colour.Blue));
        if (max - min < ColourSpread) return -1;
        double hue;
        if (max == colour.Red) hue = (colour.Green - colour.Blue) / (double)(max - min) / 6.0;
        else if (max == colour.Green) hue = (colour.Blue - colour.Red) / (double)(max - min) / 6.0 + 2.0 / 6.0;
        else hue = (colour.Red - colour.Green) / (double)(max - min) / 6.0 + 4.0 / 6.0;
        if (hue < 0) hue += 1.0;
        int family = (int)(hue * HueFamilies);
        return family >= HueFamilies ? HueFamilies - 1 : family;
    }
}
