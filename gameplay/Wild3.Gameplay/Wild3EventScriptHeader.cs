// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// The header of one script in the disc's event data: the block that opens with the four bytes <c>SShd</c>.
/// <para>
/// The disc holds 133 of them over its seventy-eight images, and every one of them is laid out the same way. Each
/// gives the same two numbers: 128, the size of one entry of the script, and 258, the number of entries the script
/// holds.
/// Each then gives a size that is usually none, and two more: the size of the script's own data, and that size plus
/// 784, which is the size of the script's data and its header together. What the sizes count is not established.
/// </para>
/// <para>
/// The block is found by its magic: the four bytes <c>SShd</c> sit sixteen bytes into it. The word before them is
/// the block's own address when the header gives one, and the two words before that are two sizes of the script.
/// </para>
/// <para>
/// The script's own data is not empty. Every script of the disc lays its data out the same way: the disc fills the
/// first eighty-eight bytes with the byte <c>0xFF</c>, then writes a ramp of the bytes <c>0x00</c>, <c>0x00</c>,
/// <c>0x00</c> and <c>0x01</c> to <c>0x7F</c>, then a run of halfword offsets that rise, and then the rest of the
/// script's own data. The run holds from two to ninety-three offsets and what follows it from sixty-six bytes to
/// two thousand eight hundred and forty-six; of the hundred and thirty-three scripts of the disc, a hundred and
/// twenty-three hold a body of their own.
/// </para>
/// <para>
/// The data that follows the offsets is the disc's own form, and the disc writes it in the same form in many other
/// places: it is a run of sixteen-byte records that carry a number which rises. What the offsets name, and what the
/// records are for, is not established.
/// </para>
/// </summary>
public sealed class Wild3EventScriptHeader
{
    /// <summary>The four bytes that open a script header.</summary>
    public static ReadOnlySpan<byte> Magic => "SShd"u8;

    /// <summary>How far the magic sits from the start of the block that holds it.</summary>
    public const int MagicOffset = 16;

    /// <summary>The size of one entry of a script, the same in every header of the disc.</summary>
    public const uint EntrySize = 128;

    /// <summary>The number of entries of a script, the same in every header of the disc.</summary>
    public const uint EntryCount = 258;

    /// <summary>The difference between the two sizes a header gives.</summary>
    public const uint SizeDifference = 784;

    /// <summary>The number a header gives when it names no size.</summary>
    public const uint NoSize = 0xFFFFFFFF;

    /// <summary>How far into the block the script's own data begins.</summary>
    public const int DataOffset = 44;

    /// <summary>How many bytes of the script's own data the disc fills with the byte 0xFF.</summary>
    public const int FillerBytes = 88;

    /// <summary>How many bytes of the script's own data hold the disc's own ramp.</summary>
    public const int RampBytes = 130;

    /// <summary>The ramp the disc writes at the head of every script's own data.</summary>
    public static ReadOnlySpan<byte> Ramp => RampBytes1;

    /// <summary>The ramp itself: three zero bytes and then the bytes one to one hundred and twenty-seven.</summary>
    private static readonly byte[] RampBytes1 = BuildRamp();

    private static byte[] BuildRamp()
    {
        var ramp = new byte[RampBytes];
        for (int value = 1; value < 128; value++) ramp[value + 2] = (byte)value;
        return ramp;
    }

    /// <summary>The offset of the word that follows the magic.</summary>
    private const int UnknownOffset = 4;

    /// <summary>The offset of the size of one entry, from the magic.</summary>
    private const int EntrySizeOffset = 8;

    /// <summary>The offset of the size the header may name, from the magic.</summary>
    private const int NamedSizeOffset = 12;

    /// <summary>The offset of the number of entries, from the magic.</summary>
    private const int EntryCountOffset = 16;

    /// <summary>The offset of the size of the script's own data, from the magic.</summary>
    private const int DataSizeOffset = 20;

    /// <summary>The offset of the size of the script's data and its header together, from the magic.</summary>
    private const int TotalSizeOffset = 24;

    /// <summary>Where the header's block sits in the event data.</summary>
    public int Offset { get; }

    /// <summary>The block's own address, when the header gives one; zero when it does not.</summary>
    public uint Address { get; }

    /// <summary>The first of the two sizes the header gives, before its magic.</summary>
    public uint FirstSize { get; }

    /// <summary>The second of the two sizes the header gives, before its magic.</summary>
    public uint SecondSize { get; }

    /// <summary>The size of one entry of the script, as the header gives it.</summary>
    public uint EntriesSize { get; }

    /// <summary>The size the header names beside its entry size, or <see cref="NoSize"/> when it names none.</summary>
    public uint NamedSize { get; }

    /// <summary>The number of entries of the script, as the header gives it.</summary>
    public uint Entries { get; }

    /// <summary>The size of the script's own data, as the header gives it.</summary>
    public uint DataSize { get; }

    /// <summary>The size of the script's data and its header together, as the header gives it.</summary>
    public uint TotalSize { get; }

    /// <summary>The script's own data: the block of bytes the header gives the size of.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>The run of offsets that rises at the head of the script's own body.</summary>
    public IReadOnlyList<ushort> Offsets { get; }

    /// <summary>What follows the run of offsets in the script's own data.</summary>
    public ReadOnlyMemory<byte> Body { get; }

    public Wild3EventScriptHeader(int offset, uint address, uint firstSize, uint secondSize,
        uint entriesSize, uint namedSize, uint entries, uint dataSize, uint totalSize,
        ReadOnlyMemory<byte> data)
    {
        Offset = offset;
        Address = address;
        FirstSize = firstSize;
        SecondSize = secondSize;
        EntriesSize = entriesSize;
        NamedSize = namedSize;
        Entries = entries;
        DataSize = dataSize;
        TotalSize = totalSize;
        Data = data.Slice(0, (int)Math.Min(dataSize, (uint)data.Length));

        // The run of offsets rises from the head of the body; the body that follows it does not rise.
        int at = FillerBytes + RampBytes;
        var offsets = new List<ushort>();
        while (at + 2 <= Data.Length)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(Data.Span[at..]);
            if (offsets.Count > 0 && value <= offsets[^1]) break;
            offsets.Add(value);
            at += 2;
        }
        Offsets = offsets;
        Body = Data.Slice(at);
    }

    /// <summary>Reads every script header of the disc's event data.</summary>
    /// <remarks>
    /// A block counts as a header only when it is laid out the way every header of the disc is: the magic, the word
    /// that follows it, the size of one entry, the size the header may name, the number of entries, and the two
    /// sizes. The disc holds one hundred and thirty-four places where the four bytes of the magic sit, and one of
    /// them — in the attract stage's own image — sits in data of another shape, and is not a header.
    /// <para>
    /// The headers are found inside one image of the event data, but their own data is read out of the whole file:
    /// the disc's addresses are written against the address the event data is loaded at, so a script's own data may
    /// run past the end of the image that holds its header. One script of the disc does: the last script of the
    /// image of the stage module 16 runs seven hundred and forty bytes past the end of that image.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<Wild3EventScriptHeader> ReadAll(ReadOnlyMemory<byte> file, int offset, int span)
    {
        var headers = new List<Wild3EventScriptHeader>();
        ReadOnlyMemory<byte> image = file.Slice(offset, span);
        var bytes = image.Span;
        for (int at = 0; at + Magic.Length <= bytes.Length; at++)
        {
            if (!bytes.Slice(at, Magic.Length).SequenceEqual(Magic)) continue;
            int block = at - MagicOffset;
            if (block < 0) continue;
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + UnknownOffset)..]) != NoSize) continue;
            uint entriesSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + EntrySizeOffset)..]);
            if (entriesSize != EntrySize) continue;
            uint entries = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + EntryCountOffset)..]);
            if (entries != EntryCount) continue;
            uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + DataSizeOffset)..]);
            uint totalSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + TotalSizeOffset)..]);
            if (totalSize != dataSize + SizeDifference) continue;
            int dataAt = offset + block + DataOffset;
            int dataLength = (int)Math.Min(dataSize, Math.Max(0, file.Length - dataAt));
            headers.Add(new Wild3EventScriptHeader(
                block,
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[block..]),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[(block + 4)..]),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[(block + 8)..]),
                entriesSize,
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + NamedSizeOffset)..]),
                entries,
                dataSize,
                totalSize,
                file.Slice(dataAt, dataLength)));
            at += Magic.Length - 1;
        }
        return headers;
    }
}
