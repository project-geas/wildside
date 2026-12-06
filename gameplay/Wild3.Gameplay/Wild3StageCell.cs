// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One record of a cell's own script: the cell's corners the record names, and the word that ends it.
/// <para>
/// The disc's own cell scripts carry four kinds of record: 0x0148 ends 9,223 of the disc's records, 0x8103 ends 275,
/// 0x010C ends 122 and 0x0308 ends one.
/// </para>
/// </summary>
/// <param name="Corners">The cell's corners the record names, by their order in the cell.</param>
/// <param name="Kind">The word that ends the record.</param>
public readonly record struct Wild3StageLink(IReadOnlyList<byte> Corners, ushort Kind);

/// <summary>
/// One cell of a stage's field: the corners the disc writes for it, what the disc marks each corner with, and the
/// cell's own script.
/// <para>
/// The disc writes a stage's field as a run of cells. A cell names its corners by their places in the stage's own
/// world, and after each place the disc writes a byte that says what the corner is and a byte that says what may be
/// done at that corner. The cell's own script follows the corners, and it names the cell's corners by their order.
/// <para>
/// The script is a run of sixteen-bit words. A word below 0x0100 names a corner of the cell by its order, and a word
/// of 0x0100 or more ends a record. Almost every record names three corners — the corners of one triangle of the
/// cell — and a plain cell's records number as many as the triangles the cell declares. The word that ends a record
/// is a kind and a flag of the disc's own: its high byte says what the record is and its low byte is one of the
/// flags the disc writes at the corners of its cells. The disc's cell scripts hold thirty-one kinds of record, of
/// which 0x0148 is the commonest; <see cref="Wild3StageRegion.ScanLinks"/> measures them over the disc's own
/// stages.
/// </para>
/// <para>
/// The cells are the disc's own collision grid: the corners are the points the player walks between and the flag on a
/// corner is what the disc marks the corner with. Every corner of every cell on the disc is of the same kind; the
/// flags differ from cell to cell.
/// </para>
/// </summary>
public sealed class Wild3StageCell
{
    /// <summary>How many bytes one corner of a cell takes in the disc's own record.</summary>
    public const int PlaceBytes = 16;

    /// <summary>How many bytes the disc writes for one corner after its place: its kind and its flag.</summary>
    public const int CornerBytes = 2;

    /// <summary>How many bytes the head of the disc's own stage record takes before the table of the cells.</summary>
    private const int RecordHeadBytes = 48;

    /// <summary>How many bytes the head of one cell takes: four addresses and four words.</summary>
    private const int CellHeadBytes = 32;

    /// <summary>The tag the disc writes at the head of the record that holds the cells.</summary>
    public static readonly byte[] Tag = [0x32, 0x31, 0x35, 0x00];

    /// <summary>The least word that ends a record of a cell's own script.</summary>
    public const ushort RecordEnd = 0x0100;

    /// <summary>The word that ends the plain record of a cell's own script.</summary>
    public const ushort WalkKind = 0x0148;

    /// <summary>How many corners a record of a cell's own script names, in almost every record on the disc.</summary>
    public const int RecordCorners = 3;

    /// <summary>The corners of the cell, as the disc writes them.</summary>
    public IReadOnlyList<Wild3MapVertex> Places { get; }

    /// <summary>What the disc says each corner is. Every corner of every cell on the disc is of the same kind.</summary>
    public IReadOnlyList<byte> Kinds { get; }

    /// <summary>What the disc says may be done at each corner.</summary>
    public IReadOnlyList<byte> Flags { get; }

    /// <summary>How many triangles the disc writes for the cell.</summary>
    public int Triangles { get; }

    /// <summary>The cell's own script, as the disc writes it.</summary>
    public byte[] Script { get; }

    /// <summary>The records of the cell's own script: the corners each names and the word that ends it.</summary>
    public IReadOnlyList<Wild3StageLink> Links { get; }

    /// <summary>
    /// The kinds of record the cell's own script holds: the word that ends them, how many of them there are and how
    /// many corners they name.
    /// </summary>
    public IReadOnlyList<Wild3StageLinkKind> LinkKinds { get; }

    /// <summary>How many corners the cell holds.</summary>
    public int CornerCount => Places.Count;

    private Wild3StageCell(
        IReadOnlyList<Wild3MapVertex> places,
        IReadOnlyList<byte> kinds,
        IReadOnlyList<byte> flags,
        int triangles,
        byte[] script)
    {
        Places = places;
        Kinds = kinds;
        Flags = flags;
        Triangles = triangles;
        Script = script;
        Links = ReadLinks(script);
        LinkKinds = ReadLinkKinds(Links);
    }

    /// <summary>
    /// Reads the kinds of record a cell's own script holds: the word that ends them, how many of them there are and how
    /// many corners they name. The kinds are listed in the order the cell's own script holds them.
    /// </summary>
    private static IReadOnlyList<Wild3StageLinkKind> ReadLinkKinds(IReadOnlyList<Wild3StageLink> links)
    {
        var kinds = new List<Wild3StageLinkKind>();
        var counts = new Dictionary<ushort, (int Records, int Corners)>();
        var order = new List<ushort>();
        foreach (Wild3StageLink link in links)
        {
            if (!counts.TryGetValue(link.Kind, out var found))
            {
                found = (0, 0);
                order.Add(link.Kind);
            }
            counts[link.Kind] = (found.Records + 1, found.Corners + link.Corners.Count);
        }
        foreach (ushort kind in order)
            kinds.Add(new Wild3StageLinkKind(kind, counts[kind].Records, counts[kind].Corners, 1));
        return kinds;
    }

    /// <summary>
    /// Reads the records of a cell's own script. The script is a run of sixteen-bit words; a word of 0x0100 or more
    /// ends a record, and the corner indexes before it are the corners the record names.
    /// </summary>
    private static IReadOnlyList<Wild3StageLink> ReadLinks(byte[] script)
    {
        var links = new List<Wild3StageLink>();
        var corners = new List<byte>();
        for (int at = 0; at + 2 <= script.Length; at += 2)
        {
            ushort word = BinaryPrimitives.ReadUInt16LittleEndian(script.AsSpan(at));
            if (word < RecordEnd) { corners.Add((byte)word); continue; }
            links.Add(new Wild3StageLink(corners, word));
            corners = [];
        }
        return links;
    }

    /// <summary>
    /// Reads the cells out of the disc's own stage record: the expansion of the block the disc tags "215".
    /// <para>
    /// The record opens with its own head, which says how many cells it holds and how many addresses each cell is
    /// given, and with the field's own extent. The table of the cells' addresses follows, then the cells themselves,
    /// each of which opens with its own head and its corners.
    /// </para>
    /// </summary>
    public static IReadOnlyList<Wild3StageCell> Read(byte[] expansion)
    {
        var cells = new List<Wild3StageCell>();
        if (expansion.Length < RecordHeadBytes + 4) return cells;
        if (!expansion.AsSpan(0, Tag.Length).SequenceEqual(Tag)) return cells;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(expansion.AsSpan(4));
        int table = RecordHeadBytes;
        if (count <= 0 || table + count * 4 > expansion.Length) return cells;
        var offsets = new int[count];
        for (int cell = 0; cell < count; cell++)
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(table + cell * 4));
            if (offset < RecordHeadBytes || offset >= (uint)expansion.Length) return cells;
            offsets[cell] = (int)offset;
        }
        for (int cell = 0; cell < count; cell++)
        {
            int at = offsets[cell];
            if (at + CellHeadBytes > expansion.Length) break;
            int corners = BinaryPrimitives.ReadUInt16LittleEndian(expansion.AsSpan(at + 16));
            int triangles = BinaryPrimitives.ReadUInt16LittleEndian(expansion.AsSpan(at + 18));
            int body = at + CellHeadBytes;
            if (corners <= 0 || body + corners * (PlaceBytes + CornerBytes) > expansion.Length) break;
            var places = new List<Wild3MapVertex>(corners);
            for (int corner = 0; corner < corners; corner++)
            {
                int place = body + corner * PlaceBytes;
                places.Add(new Wild3MapVertex(
                    BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(place, 4)))),
                    BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(place + 4, 4)))),
                    BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(place + 8, 4)))),
                    BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(place + 12, 4))))));
            }
            int marks = body + corners * PlaceBytes;
            var kinds = new byte[corners];
            var flags = new byte[corners];
            for (int corner = 0; corner < corners; corner++)
            {
                kinds[corner] = expansion[marks + corner];
                flags[corner] = expansion[marks + corners + corner];
            }
            int script = marks + corners * CornerBytes;
            int end = cell + 1 < count ? offsets[cell + 1] : expansion.Length;
            if (end < script) end = script;
            var bytes = new byte[end - script];
            Array.Copy(expansion, script, bytes, 0, bytes.Length);
            cells.Add(new Wild3StageCell(places, kinds, flags, triangles, bytes));
        }
        return cells;
    }
}
