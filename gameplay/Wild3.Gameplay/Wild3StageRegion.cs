// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// One stage's own region of the disc's stage region file, <c>STG/STGOUT.BIN</c>.
/// <para>
/// The retail executable holds a table of the regions, indexed by the stage's kind, and the kind is the second word
/// of the stage's own module. Each word of the table is a sector number, so the region begins that many sectors into
/// the file. A region opens with a table of the offsets of its own blocks: the offsets rise, a zero word ends the
/// table, and the blocks then tile the region from its first offset onwards.
/// </para>
/// <para>
/// Every region holds the same seven blocks: a sixty-four byte head, a header, a "216" descriptor, a "213"
/// descriptor that names the thirteen records the stage uses and is marked with the "ANM" magic, the numbers that
/// give the field's own bounds, the stage's packed mesh, and the "215" record that holds the field's own cells.
/// <para>
/// The "215" record is the field: it holds the cells the field is made of, each of which names the corners the
/// player walks between and carries the cell's own script. The "216" descriptor is the same on every stage of the
/// disc and names no placement of its own.
/// </para>
/// </para>
/// <para>
/// The region is read as the retail game reads it: the table is read when the region is made and a block is read
/// when it is asked for, because the file holds every stage's region.
/// </para>
/// </summary>
public sealed class Wild3StageRegion
{
    /// <summary>The file the stage regions are read from, relative to the installation root.</summary>
    public const string File = "STG/STGOUT.BIN";

    /// <summary>The tag of the descriptor that names the records a stage uses.</summary>
    public const string RecordTag = "213";

    /// <summary>The tag of the descriptor that names the stage's objects.</summary>
    public const string ObjectTag = "216";

    /// <summary>The magic the disc writes after the tag of the descriptor that names a stage's records.</summary>
    public static readonly byte[] RecordMagic = [0x0A, 0x41, 0x4E, 0x4D];

    /// <summary>The tag of the block that carries a stage's own script.</summary>
    public const string ScriptTag = "215";

    /// <summary>The tag of the block that carries a stage's own script, as the disc writes it.</summary>
    public static readonly byte[] ScriptTagBytes = [0x32, 0x31, 0x35, 0x00];

    /// <summary>The byte offsets of the thirteen records inside the descriptor that names a stage's records.</summary>
    public static readonly int[] RecordOffsets = [12, 24, 28, 32, 36, 40, 44, 56, 60, 64, 68, 72, 76];

    /// <summary>How many bytes of the region's own table are read.</summary>
    private const int TableBytes = 4096;

    /// <summary>The stage's kind, the index the retail executable's table of the regions is indexed by.</summary>
    public int Kind { get; }

    /// <summary>The file the region is read from.</summary>
    public string Path { get; }

    /// <summary>Where the region begins in the file.</summary>
    public long Offset { get; }

    /// <summary>How long the region is.</summary>
    public long Length { get; }

    /// <summary>The offset of every block of the region, in the order the region's own table gives them.</summary>
    public IReadOnlyList<uint> Blocks { get; }

    /// <summary>
    /// Reads the region of the stage with that kind. The retail executable's table gives the sector the region begins
    /// at, and the region itself gives the offsets of its own blocks.
    /// </summary>
    public Wild3StageRegion(string path, Wild3Executable executable, int kind)
    {
        if (kind < 0 || kind >= executable.StageRegions.Count)
            throw new ArgumentOutOfRangeException(nameof(kind), $"Wild Arms 3 has no stage region of the kind {kind}.");
        Path = path;
        Kind = kind;
        long start = executable.StageRegions[kind];
        long end = kind + 1 < executable.StageRegions.Count ? executable.StageRegions[kind + 1] : start;
        if (end <= start) throw new InvalidDataException($"Wild Arms 3's stage region {kind} is empty.");
        Offset = start;
        Length = end - start;
        var blocks = new List<uint>();
        using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            reader.Seek(start, SeekOrigin.Begin);
            var table = new byte[TableBytes];
            int read = reader.Read(table, 0, table.Length);
            for (int word = 0; (word + 1) * 4 <= read; word++)
            {
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(word * 4));
                if (offset == 0) break;
                if (offset >= (uint)Length) break;
                blocks.Add(offset);
            }
        }
        Blocks = blocks;
    }

    /// <summary>Where a block of the region begins in the file, or -1 when the offset is not in the region.</summary>
    private long OffsetOf(int index)
    {
        if (index < 0 || index >= Blocks.Count)
            throw new ArgumentOutOfRangeException(nameof(index), $"Wild Arms 3's stage region {Kind} holds no block {index}.");
        uint offset = Blocks[index];
        return offset >= (uint)Length ? -1 : Offset + offset;
    }

    /// <summary>How long a block of the region is: until the next block begins, or until the region ends.</summary>
    private long LengthOf(int index)
    {
        long offset = OffsetOf(index);
        if (offset < 0) return 0;
        long end = index + 1 < Blocks.Count ? OffsetOf(index + 1) : Offset + Length;
        if (end < 0) end = Offset + Length;
        return end - offset;
    }

    /// <summary>The bytes of one block of the region.</summary>
    public byte[] Block(int index)
    {
        long offset = OffsetOf(index);
        long length = LengthOf(index);
        if (offset < 0 || length <= 0) return [];
        var bytes = new byte[length];
        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(bytes, 0, bytes.Length);
        if (read != bytes.Length) throw new EndOfStreamException($"Wild Arms 3's stage region {Kind} ends inside block {index}.");
        return bytes;
    }

    /// <summary>The first bytes of one block of the region, without reading the whole block.</summary>
    public byte[] Head(int index, int count)
    {
        long offset = OffsetOf(index);
        long length = LengthOf(index);
        if (offset < 0 || length <= 0) return [];
        int wanted = (int)Math.Min(count, length);
        var head = new byte[wanted];
        using var reader = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        reader.Seek(offset, SeekOrigin.Begin);
        int read = reader.Read(head, 0, wanted);
        if (read != wanted) Array.Resize(ref head, read);
        return head;
    }

    /// <summary>The tag a block of the region begins with, or an empty string when it begins with none.</summary>
    public string TagOf(int index)
    {
        byte[] head = Head(index, 4);
        if (head.Length < 4) return "";
        if (head[3] != 0) return "";
        return Encoding.ASCII.GetString(head, 0, 3);
    }

    /// <summary>
    /// The descriptors the region holds: the one that names the records the stage uses, and the one that names the
    /// stage's objects. A region holds both, and the one that names the records carries the "ANM" magic.
    /// </summary>
    public IReadOnlyList<Wild3StageDescriptor> Descriptors
    {
        get
        {
            var descriptors = new List<Wild3StageDescriptor>();
            for (int index = 0; index < Blocks.Count; index++)
            {
                string tag = TagOf(index);
                if (tag != RecordTag && tag != ObjectTag) continue;
                byte[] block = Block(index);
                descriptors.Add(ReadDescriptor(tag, block));
            }
            return descriptors;
        }
    }

    /// <summary>
    /// The descriptor that names the thirteen records the stage uses, or null when the region holds none. The
    /// descriptor carries the "ANM" magic, which tells it apart from the one that names the stage's objects.
    /// </summary>
    public Wild3StageDescriptor? RecordDescriptor
    {
        get
        {
            foreach (Wild3StageDescriptor descriptor in Descriptors)
            {
                if (descriptor.Tag != RecordTag) continue;
                if (descriptor.Pointers.Count == 0) continue;
                return descriptor;
            }
            return null;
        }
    }

    /// <summary>
    /// The numbers that give the field's own bounds: the block the disc writes after the descriptor that names the
    /// stage's records.
    /// </summary>
    public Wild3MapNumbers Numbers
    {
        get
        {
            int descriptor = -1;
            for (int index = 0; index < Blocks.Count; index++)
            {
                if (TagOf(index) != RecordTag) continue;
                byte[] head = Head(index, 12);
                if (head.Length < 12) continue;
                if (!head.AsSpan(8, 4).SequenceEqual(RecordMagic)) continue;
                descriptor = index;
                break;
            }
            if (descriptor < 0 || descriptor + 1 >= Blocks.Count) return new Wild3MapNumbers([]);
            byte[] block = Block(descriptor + 1);
            var words = new List<uint>();
            for (int word = 0; (word + 1) * 4 <= block.Length; word++)
            {
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(word * 4));
                float number = BitConverter.Int32BitsToSingle(unchecked((int)value));
                if (float.IsNaN(number) || float.IsInfinity(number) || Math.Abs(number) > 1e6f) return new Wild3MapNumbers([]);
                words.Add(value);
            }
            return new Wild3MapNumbers(words);
        }
    }

    /// <summary>
    /// The blocks of the region that hold cells: the blocks the disc writes a cell's header in. A region that holds
    /// none gives nothing.
    /// </summary>
    public IReadOnlyList<byte[]> CellBlocks
    {
        get
        {
            var blocks = new List<byte[]>();
            for (int index = 0; index < Blocks.Count; index++)
            {
                byte[] block = Block(index);
                if (Wild3MapCell.Read(block).Count > 0) blocks.Add(block);
            }
            return blocks;
        }
    }

    /// <summary>
    /// The stage's own record: the block the disc tags "215". A region that holds none gives nothing.
    /// <para>
    /// The block is one of the disc's own packed blocks, so its bytes are the disc's own compressed form and the
    /// record is read by expanding it. The tag sits at the block's fifth byte, after the size word and the disc's
    /// marker byte.
    /// </para>
    /// </summary>
    public Wild3PackedBlock? Script
    {
        get
        {
            for (int index = 0; index < Blocks.Count; index++)
            {
                byte[] head = Head(index, 9);
                if (head.Length < 9) continue;
                if (!head.AsSpan(5, 4).SequenceEqual(ScriptTagBytes)) continue;
                return new Wild3PackedBlock(Block(index));
            }
            return null;
        }
    }

    /// <summary>
    /// The stage's own mesh: the block that begins the way every mesh on the disc begins. A region that holds none
    /// gives nothing.
    /// <para>
    /// The block opens with the size the mesh has once the disc has expanded it, and the disc gives every mesh a
    /// whole number of sixteen-byte items, so the expanded size says how many items the mesh holds.
    /// </para>
    /// </summary>
    public Wild3PackedBlock? Mesh
    {
        get
        {
            for (int index = 0; index < Blocks.Count; index++)
            {
                byte[] head = Head(index, Wild3PackedBlock.SizeBytes + Wild3PackedBlock.MeshHeader.Length);
                if (head.Length <= Wild3PackedBlock.SizeBytes) continue;
                if (!Wild3PackedBlock.IsMeshHeader(head.AsSpan(Wild3PackedBlock.SizeBytes))) continue;
                return new Wild3PackedBlock(Block(index));
            }
            return null;
        }
    }

    /// <summary>
    /// What the disc's own cell scripts hold: every kind of record they use, how many records of each kind the disc's
    /// cells hold, how many cells hold them, and the flags the disc writes at the corners of its cells.
    /// <para>
    /// The scan walks every region of the disc and, in each region, the cells of the region's own "215" record. A
    /// region that holds no cells holds no records. The kinds are listed in the order of their bytes.
    /// </para>
    /// </summary>
    public static Wild3StageLinkScan ScanLinks(string path, Wild3Executable executable)
    {
        var records = new Dictionary<ushort, (int Records, int Corners, int Cells)>();
        var flags = new SortedSet<byte>();
        int regions = 0, cells = 0, total = 0;
        for (int kind = 0; kind < executable.StageRegions.Count; kind++)
        {
            Wild3StageRegion region;
            try { region = new Wild3StageRegion(path, executable, kind); }
            catch (InvalidDataException) { continue; }
            if (region.Script is not { } script) continue;
            IReadOnlyList<Wild3StageCell> own = Wild3StageCell.Read(script.Expand());
            if (own.Count == 0) continue;
            regions++;
            foreach (Wild3StageCell cell in own)
            {
                cells++;
                total += cell.Links.Count;
                foreach (byte flag in cell.Flags) flags.Add(flag);
                foreach (Wild3StageLinkKind link in cell.LinkKinds)
                {
                    if (!records.TryGetValue(link.Kind, out var found)) found = (0, 0, 0);
                    records[link.Kind] = (found.Records + link.Records, found.Corners + link.Corners, found.Cells + 1);
                }
            }
        }
        var kinds = new List<Wild3StageLinkKind>();
        foreach (ushort kind in records.Keys.OrderBy(kind => kind))
            kinds.Add(new Wild3StageLinkKind(kind, records[kind].Records, records[kind].Corners, records[kind].Cells));
        return new Wild3StageLinkScan(kinds, regions, cells, total, flags.ToList());
    }

    /// <summary>
    /// Reads a descriptor: the tag it carries and the addresses it names inside the map image. The descriptor that
    /// names a stage's records holds the addresses at the disc's own offsets, and the "ANM" magic that tells it
    /// apart from the one that names the stage's objects.
    /// </summary>
    private static Wild3StageDescriptor ReadDescriptor(string tag, byte[] block)
    {
        var pointers = new List<uint>();
        var values = new List<float>();
        if (tag == RecordTag && block.Length >= 12 && block.AsSpan(8, 4).SequenceEqual(RecordMagic))
        {
            int last = 0;
            foreach (int at in RecordOffsets)
            {
                if (at + 4 > block.Length) break;
                pointers.Add(BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(at, 4)));
                last = at + 4;
            }
            // The numbers the disc writes after the addresses are the same in every stage: a table of counts and of
            // orientations, and so the descriptor places nothing of its own.
            for (int at = last; at + 4 <= block.Length; at += 4)
                values.Add(BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(at, 4)));
        }
        return new Wild3StageDescriptor(tag, pointers, values);
    }
}
