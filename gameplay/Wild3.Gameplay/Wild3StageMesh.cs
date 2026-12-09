// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// A stage's ground: the mesh the disc packs for a stage or for one of the areas of a stage.
/// <para>
/// The disc writes the ground as a run of sixteen-byte records. A record that says how many corners follow opens a
/// piece of ground, and every corner takes three records: the colour the corner is drawn in, the place the corner
/// stands at in the stage's own world, and the place the corner takes on the ground's texture. A piece of ground is either a
/// strip of corners — the corners run on and the strip is read as the triangles that join them — or a run of
/// triangles, each of which keeps its own three corners.
/// </para>
/// <para>
/// Between the pieces of ground the disc writes the area's own tables, and the disc marks the pieces of ground it
/// writes with the words that tell a strip from a run of triangles.
/// </para>
/// <para>
/// The whole ground is drawn from one sheet, and each piece takes a rect of that sheet of its own. The rects reach
/// past the edge of the sheet, so the sheet is sampled wrapped.
/// </para>
/// <para>
/// The ground is the field's own: the pieces stand on the field's ground and take the place on the sheet that the
/// disc's own numbers give the field. The field's own cells are four hundred world units wide and two hundred deep,
/// and the sheet is four hundred world units across, so the ground is the one sheet drawn again and again.
/// </para>
/// </summary>
public sealed class Wild3StageMesh
{
    /// <summary>How many bytes one record of the mesh takes.</summary>
    public const int RecordBytes = 16;

    /// <summary>How many records one corner of the ground takes.</summary>
    public const int CornerRecords = 3;

    /// <summary>The word the disc writes in the third place of a record that opens a strip of the ground.</summary>
    public const uint StripTag = 0x00000412;

    /// <summary>The word the disc writes in the second place of a record that opens a run of triangles.</summary>
    public const uint TriangleTag = 0x911DC000;

    /// <summary>The number the disc writes in the fourth place of a corner's place: the scale of the stage's world.</summary>
    private const float PlaceScale = 1f;

    /// <summary>The number the disc writes for the whole of a colour.</summary>
    public const float ColourWhole = 128f;

    /// <summary>
    /// One piece of the ground: the corners the disc writes for it, the triangles those corners make, and the rect the
    /// piece takes on the ground's one texture.
    /// <para>
    /// The disc writes the ground as pieces, and each piece takes a part of the sheet the ground is drawn from. The
    /// rect is the piece's own: the disc chooses it per piece, and the same rect can come back on two pieces that stand
    /// side by side, so the sheet runs on.
    /// </para>
    /// </summary>
    /// <param name="FirstCorner">The first corner of the piece, in the order the disc writes the corners.</param>
    /// <param name="CornerCount">How many corners the piece holds.</param>
    /// <param name="FirstTriangle">The first triangle of the piece.</param>
    /// <param name="TriangleCount">How many triangles the piece makes.</param>
    /// <param name="X0">The place the piece stands at, sideways.</param>
    /// <param name="Z0">The place the piece stands at, downwards.</param>
    /// <param name="X1">The place the piece ends at, sideways.</param>
    /// <param name="Z1">The place the piece ends at, downwards.</param>
    /// <param name="Y0">The lowest place the piece stands at.</param>
    /// <param name="Y1">The highest place the piece stands at.</param>
    /// <param name="U0">The place the piece's texture begins at, sideways.</param>
    /// <param name="V0">The place the piece's texture begins at, downwards.</param>
    /// <param name="U1">The place the piece's texture ends at, sideways.</param>
    /// <param name="V1">The place the piece's texture ends at, downwards.</param>
    public sealed record Piece(
        int FirstCorner,
        int CornerCount,
        int FirstTriangle,
        int TriangleCount,
        float X0,
        float Z0,
        float X1,
        float Z1,
        float Y0,
        float Y1,
        float U0,
        float V0,
        float U1,
        float V1)
    {
        /// <summary>How wide the piece stands, in the stage's own world.</summary>
        public float Width => X1 - X0;

        /// <summary>How deep the piece stands, in the stage's own world.</summary>
        public float Depth => Z1 - Z0;

        /// <summary>How far the piece stands up from the ground, in the stage's own world.</summary>
        public float Height => Y1 - Y0;
    }

    /// <summary>
    /// One corner of the ground: the colour it is drawn in, the place it stands at in the stage's world, and the place
    /// it takes on the ground's texture.
    /// <para>
    /// The colour is the console's own: red, green and blue, and an alpha. The disc writes the whole of a colour as
    /// the number 128, and every corner of the disc's ground carries the alpha 128, so the ground is drawn opaque and
    /// shaded by the colour each corner carries.
    /// </para>
    /// </summary>
    public sealed record Corner(Wild3MapVertex Colour, Wild3MapVertex Place, Wild3MapVertex Texture);

    /// <summary>The corners of the ground, in the order the disc writes them.</summary>
    public IReadOnlyList<Corner> Corners { get; }

    /// <summary>The pieces of the ground, in the order the disc writes them.</summary>
    public IReadOnlyList<Piece> Pieces { get; }

    /// <summary>The smallest place the ground reaches, in the stage's own world.</summary>
    public Wild3MapVertex Minimum { get; }

    /// <summary>The largest place the ground reaches, in the stage's own world.</summary>
    public Wild3MapVertex Maximum { get; }

    /// <summary>The triangles of the ground: three corner indexes for each triangle.</summary>
    public IReadOnlyList<int> Triangles { get; }

    /// <summary>
    /// For each triangle, whether the disc gives it one face only. A strip's record names the side it faces, and the
    /// console draws that side alone; a run of single triangles names none and shows from both.
    /// </summary>
    public IReadOnlyList<bool> OneSided { get; }

    /// <summary>How many triangles the ground holds.</summary>
    public int TriangleCount => Triangles.Count / 3;

    /// <summary>Reads the ground the disc's own expansion holds.</summary>
    public Wild3StageMesh(IReadOnlyList<Corner> corners, IReadOnlyList<int> triangles, IReadOnlyList<Piece> pieces, IReadOnlyList<bool>? oneSided = null)
    {
        Corners = corners;
        Triangles = triangles;
        OneSided = oneSided ?? new bool[triangles.Count / 3];
        Pieces = pieces;
        float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue;
        float x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
        foreach (Corner corner in corners)
        {
            x0 = MathF.Min(x0, corner.Place.X); x1 = MathF.Max(x1, corner.Place.X);
            y0 = MathF.Min(y0, corner.Place.Y); y1 = MathF.Max(y1, corner.Place.Y);
            z0 = MathF.Min(z0, corner.Place.Z); z1 = MathF.Max(z1, corner.Place.Z);
        }
        Minimum = corners.Count > 0 ? new Wild3MapVertex(x0, y0, z0, 1) : new Wild3MapVertex(0, 0, 0, 1);
        Maximum = corners.Count > 0 ? new Wild3MapVertex(x1, y1, z1, 1) : new Wild3MapVertex(0, 0, 0, 1);
    }

    /// <summary>
    /// Reads the ground out of the disc's own expansion of a mesh.
    /// <para>
    /// The expansion is read record by record. A record that opens a piece of ground says how many corners the piece
    /// holds: for a strip that is the number of corners, and for a run of triangles it is the number of triangles,
    /// each of which takes three corners of its own.
    /// </para>
    /// </summary>
    public static Wild3StageMesh Read(byte[] expansion)
    {
        var corners = new List<Corner>();
        var oneSided = new List<bool>();
        var triangles = new List<int>();
        var pieces = new List<Piece>();
        int records = expansion.Length / RecordBytes;
        int record = 0;
        while (record < records)
        {
            uint second = BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(record * RecordBytes + 4, 4));
            uint third = BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(record * RecordBytes + 8, 4));
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(record * RecordBytes, 4));
            bool strip = third == StripTag;
            bool run = second == TriangleTag;
            if (!strip && !run) { record++; continue; }
            int count = (int)first;
            if (count <= 0) { record++; continue; }
            int needed = strip ? count : count * 3;
            int at = record + 1;
            if (at + needed * CornerRecords > records) break;
            int firstCorner = corners.Count;
            for (int corner = 0; corner < needed; corner++)
            {
                int baseRecord = at + corner * CornerRecords;
                corners.Add(new Corner(
                    ReadNumbers(expansion, baseRecord),
                    ReadNumbers(expansion, baseRecord + 1),
                    ReadNumbers(expansion, baseRecord + 2)));
            }
            int firstTriangle = triangles.Count;
            if (strip)
            {
                // A strip turns each triangle over from the one before, so every second one is named the other way
                // round, and the record's last number (+1 or -1) says which side of the strip is its face: the
                // triangles are named so that side comes round counter-clockwise.
                bool turned = BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(record * RecordBytes + 12, 4)))) > 0f;
                for (int corner = 2; corner < needed; corner++)
                {
                    bool swap = ((corner & 1) == 1) != turned;
                    triangles.Add(firstCorner + corner - 2);
                    triangles.Add(firstCorner + (swap ? corner : corner - 1));
                    triangles.Add(firstCorner + (swap ? corner - 1 : corner));
                    oneSided.Add(true);
                }
            }
            else
            {
                for (int triangle = 0; triangle < count; triangle++)
                {
                    triangles.Add(firstCorner + triangle * 3);
                    triangles.Add(firstCorner + triangle * 3 + 1);
                    triangles.Add(firstCorner + triangle * 3 + 2);
                    oneSided.Add(false);
                }
            }
            // The piece takes a rect of the ground's one texture: the place of its own corners on the sheet.
            float u0 = corners[firstCorner].Texture.X;
            float v0 = corners[firstCorner].Texture.Y;
            float u1 = u0;
            float v1 = v0;
            float x0 = corners[firstCorner].Place.X;
            float y0 = corners[firstCorner].Place.Y;
            float z0 = corners[firstCorner].Place.Z;
            float x1 = x0;
            float y1 = y0;
            float z1 = z0;
            for (int corner = 1; corner < needed; corner++)
            {
                u0 = MathF.Min(u0, corners[firstCorner + corner].Texture.X);
                v0 = MathF.Min(v0, corners[firstCorner + corner].Texture.Y);
                u1 = MathF.Max(u1, corners[firstCorner + corner].Texture.X);
                v1 = MathF.Max(v1, corners[firstCorner + corner].Texture.Y);
                x0 = MathF.Min(x0, corners[firstCorner + corner].Place.X);
                y0 = MathF.Min(y0, corners[firstCorner + corner].Place.Y);
                z0 = MathF.Min(z0, corners[firstCorner + corner].Place.Z);
                x1 = MathF.Max(x1, corners[firstCorner + corner].Place.X);
                y1 = MathF.Max(y1, corners[firstCorner + corner].Place.Y);
                z1 = MathF.Max(z1, corners[firstCorner + corner].Place.Z);
            }
            pieces.Add(new Piece(firstCorner, needed, firstTriangle, (triangles.Count - firstTriangle) / 3, x0, z0, x1, z1, y0, y1, u0, v0, u1, v1));
            record = at + needed * CornerRecords;
        }
        return new Wild3StageMesh(corners, triangles, pieces, oneSided);
    }

    /// <summary>Reads the four numbers of one record.</summary>
    private static Wild3MapVertex ReadNumbers(byte[] expansion, int record)
    {
        int at = record * RecordBytes;
        return new Wild3MapVertex(
            BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(at, 4)))),
            BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(at + 4, 4)))),
            BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(at + 8, 4)))),
            BitConverter.Int32BitsToSingle(unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(expansion.AsSpan(at + 12, 4)))));
    }
}
