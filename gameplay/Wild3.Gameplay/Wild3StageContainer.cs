// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>
/// One record of the disc's stage data: a run of bytes ended by 0x7F.
/// <para>
/// The framing is what the disc establishes: a run of records, each ended by the byte 0x7F. Most of the disc's
/// records are three bytes long, and the rest are longer. What the bytes mean is not established, so the record
/// names its bytes and nothing more.
/// </para>
/// </summary>
/// <param name="Bytes">The record's bytes, without the byte that ends it.</param>
public sealed record Wild3StageRecord(ReadOnlyMemory<byte> Bytes)
{
    /// <summary>How many bytes the record holds.</summary>
    public int Length => Bytes.Length;
}

/// <summary>
/// One of the disc's stage containers — the animation and the object files — read as the memory image the retail
/// game loads. The map file is not one of these: it is cut into slices, and <see cref="Wild3Map"/> owns it.
/// <para>
/// The file opens with a table of addresses into itself: each address begins one block, the addresses rise, and a
/// zero word ends the table. A container can hold an address that is not its own — the object container's first
/// address names the animation container's space — so an address is only turned into bytes by the container that
/// holds it.
/// </para>
/// <para>
/// The table is read when the container is made and a block is read when it is asked for, because the game does not
/// keep these files in memory. A block's head can be read on its own.
/// </para>
/// <para>
/// What a block holds is read as far as the disc establishes it. The animation's blocks carry the "ANM" magic and the
/// object's blocks are the game's own packed bytes.
/// </para>
/// </summary>
public sealed class Wild3StageContainer
{
    /// <summary>The file the animations are read from, relative to the installation root.</summary>
    public const string AnimationFile = "STG/STGANM.BIN";

    /// <summary>The file the objects are read from, relative to the installation root.</summary>
    public const string ObjectFile = "STG/STGOBJ.BIN";

    /// <summary>The address the retail game loads the animation image at.</summary>
    public const uint AnimationBase = 0x01D00000;

    /// <summary>The address the retail game loads the object image at.</summary>
    public const uint ObjectBase = 0x01D10000;

    /// <summary>The byte that ends each of the disc's stage records.</summary>
    public const byte RecordEnd = 0x7F;

    /// <summary>How many bytes of the file's table are read.</summary>
    private const int TableBytes = 4096;

    /// <summary>How many bytes of a block are read to look for the disc's stage records.</summary>
    private const int RecordBytes = 64 * 1024;

    /// <summary>The file this container is read from.</summary>
    public string File { get; }

    /// <summary>The address the image is loaded at.</summary>
    public uint BaseAddress { get; }

    /// <summary>The address of every block, in the order the table gives them.</summary>
    public IReadOnlyList<uint> Blocks { get; }

    /// <summary>The size of the image, in bytes.</summary>
    public long Length { get; }

    /// <summary>Reads the container's table from the file at <paramref name="path"/>.</summary>
    public Wild3StageContainer(string path, uint baseAddress)
    {
        File = path;
        BaseAddress = baseAddress;
        var blocks = new List<uint>();
        using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Length = reader.Length;
            var table = new byte[TableBytes];
            int read = reader.Read(table, 0, TableBytes);
            for (int word = 0; (word + 1) * 4 <= read; word++)
            {
                uint address = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(word * 4));
                if (address == 0) break;
                blocks.Add(address);
            }
        }
        Blocks = blocks;
    }

    /// <summary>Whether an address names a place in this image.</summary>
    public bool Contains(uint address) => address >= BaseAddress && address - BaseAddress < (uint)Length;

    /// <summary>Where a block begins in the file, or -1 when the address is not in this image.</summary>
    private long OffsetOf(int index)
    {
        if (index < 0 || index >= Blocks.Count)
            throw new ArgumentOutOfRangeException(nameof(index), $"Wild Arms 3's {File} holds no block {index}.");
        uint address = Blocks[index];
        if (!Contains(address)) return -1;
        return address - BaseAddress;
    }

    /// <summary>Where a block ends in the file: at the next block's address, or at the end of the image.</summary>
    private long EndOf(int index)
    {
        uint address = Blocks[index];
        uint end = index + 1 < Blocks.Count ? Blocks[index + 1] : (uint)(BaseAddress + Length);
        if (!Contains(end)) end = (uint)(BaseAddress + Length);
        return end - BaseAddress;
    }

    /// <summary>
    /// The head of one block: the first <paramref name="count"/> bytes of it, without reading the whole block. The
    /// map's biggest block is 828 megabytes long, so a block is never read whole to look at its head, and a head
    /// never reaches into the next block.
    /// </summary>
    public byte[] Head(int index, int count)
    {
        long offset = OffsetOf(index);
        if (offset < 0) return [];
        int length = (int)Math.Min(count, Math.Max(0, EndOf(index) - offset));
        var head = new byte[length];
        using var reader = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(head, 0, length);
        if (read < length) Array.Resize(ref head, read);
        return head;
    }

    /// <summary>The bytes of one block: from its address to the next block's address, or to the end of the image.</summary>
    public byte[] Block(int index)
    {
        long offset = OffsetOf(index);
        if (offset < 0) return [];
        long length = EndOf(index) - offset;
        if (length <= 0) return [];
        var bytes = new byte[length];
        using var reader = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(bytes, 0, bytes.Length);
        if (read != bytes.Length) throw new EndOfStreamException($"Wild Arms 3's {File} ends inside block {index}.");
        return bytes;
    }

    /// <summary>The blocks that begin with the given tag, such as "213" or "ANM".</summary>
    public IEnumerable<int> BlocksWithTag(string tag)
    {
        var letters = System.Text.Encoding.ASCII.GetBytes(tag);
        for (int index = 0; index < Blocks.Count; index++)
        {
            if (OffsetOf(index) < 0) continue;
            var head = Head(index, letters.Length);
            if (head.Length < letters.Length) continue;
            bool same = true;
            for (int letter = 0; letter < letters.Length; letter++)
                if (head[letter] != letters[letter]) { same = false; break; }
            if (same) yield return index;
        }
    }

    /// <summary>
    /// The stage tag a block begins with: three digits, the stage's own id with the kind of stage as the first
    /// digit — "001" for the world map, "213" for the thirteenth event scene, "312" for the twelfth town.
    /// </summary>
    public string? StageTag(int index)
    {
        var head = Head(index, 3);
        if (head.Length < 3) return null;
        foreach (byte digit in head)
            if (digit < (byte)'0' || digit > (byte)'9') return null;
        return System.Text.Encoding.ASCII.GetString(head);
    }

    /// <summary>
    /// The disc's stage records a block holds: a run of bytes each, each ended by <see cref="RecordEnd"/>. A block
    /// that holds no records gives none. Only the block's head is read, because the map's biggest block is 828
    /// megabytes long.
    /// </summary>
    public IReadOnlyList<Wild3StageRecord> Records(int index)
    {
        byte[] block = Head(index, RecordBytes);
        var records = new List<Wild3StageRecord>();
        int start = 0;
        for (int at = 0; at < block.Length; at++)
        {
            if (block[at] != RecordEnd) continue;
            records.Add(new Wild3StageRecord(block.AsMemory(start, at - start)));
            start = at + 1;
        }
        return records;
    }
}
