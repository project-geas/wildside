// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One picture in the retail disc's <c>SShd</c> container: the PS2 disc's own system data file,
/// the one that holds the retail's pictures.
/// </summary>
/// <remarks>
/// <para>
/// Each picture's own shape is a **32-bit word**: the colour depth in byte 0, the flags in byte
/// 1, the width in byte 2 and the height in byte 3.  The retail reads them at
/// <c>SCUS_972.03 0x00160050</c> -- <c>srl v0,v0,0x8</c> and <c>andi v0,v0,0xff</c> for the
/// flags, <c>srl v0,v0,0x10</c> and <c>andi v0,v0,0xff</c> for the width and
/// <c>srl v0,v0,0x18</c> for the height -- and the depth is the word's own low byte.
/// </para>
/// <para>
/// The texels themselves are **swizzled** the way the PS2's graphics memory is: the loader
/// computes the page's pitch from the width and the depth and the de-swizzler at
/// <c>0x0015FE70</c> walks the picture's blocks.  <see cref="Deswizzle"/> undoes that.
/// </para>
/// </remarks>
/// <param name="Index">The picture's place in the container, counting from zero.</param>
/// <param name="Depth">The colour depth: 4 or 8 bits a pixel.</param>
/// <param name="Flags">The picture's own flags.</param>
/// <param name="Width">The picture's width in pixels.</param>
/// <param name="Height">The picture's height in pixels.</param>
/// <param name="TexelOffset">Where the picture's texels begin, in bytes from the container's texel data.</param>
public readonly record struct Wild3DiscPicture(
    int Index,
    int Depth,
    int Flags,
    int Width,
    int Height,
    int TexelOffset);

/// <summary>
/// The retail disc's <c>SShd</c> container: the PS2 disc's own system data file, which holds the
/// retail's pictures.
/// </summary>
/// <remarks>
/// <para>
/// The container is a single file in the disc's **root**.  The boot code's descriptor at
/// <c>SCUS_972.03 0x0044A360</c> holds the file's own header record: the magic <c>dhSS</c> at
/// <c>+28</c> (the <c>SShd</c> signature), the header's size **128** at <c>+36</c>, the file's
/// whole size **5720** at <c>+40</c> and its number of entries **258** at <c>+44</c>.  The file
/// is opened at boot by <c>jal 0x0019D310</c> at <c>0x001605E4</c> with that descriptor and the
/// size 20736, and the reader at <c>0x0019D380</c> recognises it by comparing the entry's
/// <c>+12</c> with <c>dhSS</c>.
/// </para>
/// <para>
/// The container's **picture list** is a run of 32-bit words, one per picture, each holding the
/// colour depth in byte 0, the flags in byte 1, the width in byte 2 and the height in byte 3.
/// The retail's loader at <c>0x00160020</c> walks that list and builds each picture's texel
/// pointer from the depth and the width -- <c>sll a3,s1,0x18</c> and <c>sll a2,a2,0x10</c> at
/// <c>0x001600EC</c> and <c>0x001600F4</c> -- and the list it walks holds **256** entries
/// (<c>slti v1,s0,256</c> at <c>0x0016010C</c>).
/// </para>
/// <para>
/// The container is **not** copied by the retail's own installer, which copies only the disc's
/// six folders and the executable, so an installed retail disc cannot show these pictures
/// either.  That is why the world map's map art, the camp menu's own pictures and the battle
/// command cross's selected cell are missing from an install.
/// </para>
/// </remarks>
public sealed class Wild3DiscPictureContainer
{
    /// <summary>The container file's magic, <c>dhSS</c> -- the <c>SShd</c> signature.</summary>
    public const uint Magic = 0x64685353;

    /// <summary>The container file's header size, in bytes.</summary>
    public const int HeaderSize = 128;

    /// <summary>The container file's whole size, in bytes.</summary>
    public const int FileSize = 5720;

    /// <summary>How many pictures the container's file names.</summary>
    public const int EntryCount = 258;

    /// <summary>How many entries the retail's picture list holds.</summary>
    public const int ListCount = 256;

    /// <summary>The pictures the container holds, in the container's own order.</summary>
    public IReadOnlyList<Wild3DiscPicture> Pictures { get; }

    /// <summary>The container's texel data: the pictures' own bytes, swizzled.</summary>
    public byte[] Texels { get; }

    /// <summary>
    /// Reads the container from the file's own bytes.
    /// </summary>
    /// <remarks>
    /// The file begins with a 128-byte header and the picture list follows it, one 32-bit word
    /// per picture; the texels come after the list.
    /// </remarks>
    public Wild3DiscPictureContainer(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var pictures = new List<Wild3DiscPicture>(ListCount);
        int listAt = HeaderSize;
        int texelsAt = listAt + ListCount * 4;
        int texelBytes = Math.Max(0, file.Length - texelsAt);
        int texelsSoFar = 0;
        for (int i = 0; i < ListCount && listAt + i * 4 + 4 <= file.Length; i++)
        {
            uint word = (uint)(file[listAt + i * 4]
                | (file[listAt + i * 4 + 1] << 8)
                | (file[listAt + i * 4 + 2] << 16)
                | (file[listAt + i * 4 + 3] << 24));
            int depth = (int)(word & 0xFF);
            int flags = (int)((word >> 8) & 0xFF);
            int width = (int)((word >> 16) & 0xFF);
            int height = (int)((word >> 24) & 0xFF);
            // The loader builds the texel pointer from the depth and the width, so the
            // pictures' own texels follow one another: each begins where the last ended.
            int texelOffset = texelsSoFar;
            int bytes = width * height * (depth == 4 ? 1 : 2);
            texelsSoFar += bytes;
            pictures.Add(new Wild3DiscPicture(i, depth, flags, width, height, texelOffset));
        }
        Pictures = pictures;
        Texels = new byte[texelBytes];
        if (texelBytes > 0) Array.Copy(file, texelsAt, Texels, 0, texelBytes);
    }

    /// <summary>
    /// Whether the bytes are the container's file.
    /// </summary>
    /// <remarks>
    /// The retail's reader at <c>0x0019D380</c> recognises the file by the <c>dhSS</c> magic at
    /// the header record's <c>+12</c>.
    /// </remarks>
    public static bool IsContainer(byte[] file) =>
        file is { Length: >= 16 } && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12)) == Magic;

    /// <summary>
    /// Undoes the PS2's swizzle on one picture's texels, giving them back in reading order.
    /// </summary>
    /// <remarks>
    /// The PS2 stores a texture in 16 by 16 blocks with each block's eight words in a swizzled
    /// order, so the de-swizzler walks the blocks and the words inside them.  The retail's own
    /// de-swizzler is at <c>SCUS_972.03 0x0015FE70</c>.
    /// </remarks>
    /// <returns>The picture's pixels, row by row, at <paramref name="depth"/> bits a pixel.</returns>
    public byte[] Deswizzle(Wild3DiscPicture picture)
    {
        int width = picture.Width;
        int height = picture.Height;
        if (width <= 0 || height <= 0) return [];
        int bytesPerPixel = picture.Depth == 4 ? 1 : 2;
        int rowBytes = width * bytesPerPixel;
        var pixels = new byte[rowBytes * height];

        // The PS2's block order: 16 by 16 blocks, and inside a block the words go
        // 0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15.
        int[] wordOrder = [0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15];
        int blocksWide = (width + 15) / 16;
        int blocksHigh = (height + 15) / 16;
        for (int by = 0; by < blocksHigh; by++)
        {
            for (int bx = 0; bx < blocksWide; bx++)
            {
                int blockBase = (by * blocksWide + bx) * 256;
                for (int word = 0; word < 16; word++)
                {
                    int srcWord = wordOrder[word];
                    for (int half = 0; half < 2; half++)
                    {
                        int src = blockBase + srcWord * 16 + half * 8;
                        for (int i = 0; i < 8; i++)
                        {
                            int fileIndex = src + i;
                            if (fileIndex >= Texels.Length) break;
                            int sx = bx * 16 + (srcWord % 4) * 4 + i % 4;
                            int sy = by * 16 + (srcWord / 4) * 4 + i / 4;
                            if (sx >= width || sy >= height) continue;
                            int dst = sy * rowBytes + sx * bytesPerPixel;
                            if (dst + bytesPerPixel > pixels.Length) continue;
                            if (bytesPerPixel == 2)
                            {
                                pixels[dst] = Texels[fileIndex];
                                pixels[dst + 1] = Texels[fileIndex + 1 < Texels.Length ? fileIndex + 1 : fileIndex];
                            }
                            else
                            {
                                pixels[dst] = Texels[fileIndex];
                            }
                        }
                    }
                }
            }
        }
        return pixels;
    }
}
