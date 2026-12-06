// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// A stage's field: the ground the player walks on, the cells the disc divides it into, and the places the disc names
/// in it.
/// <para>
/// The disc gives a field three things. The region's own numbers give the field's extent: the smallest and largest
/// place in each of the three directions, and the scale the field's own places are written at. The region's cells
/// give the places the field holds and say, of each cell, whether it stands on the field's ground or names a place
/// in it. A cell that stands on the ground carries the normal of the ground it stands on.
/// </para>
/// <para>
/// The stage's own record — the block the disc tags "215" — holds the field's cells: the corners the player walks
/// between, what the disc marks each corner with, and the script that belongs to each cell. The shape of the ground
/// itself is in the region's own mesh, which is read by <see cref="Wild3StageMesh"/>.
/// </para>
/// </summary>
public sealed class Wild3StageField
{
    /// <summary>How many numbers the disc writes in a field's own numbers.</summary>
    public const int NumberCount = 6;

    /// <summary>The region the field is read from.</summary>
    public Wild3StageRegion Region { get; }

    /// <summary>The smallest place the field reaches, in the field's own three directions.</summary>
    public Wild3MapVertex Minimum { get; }

    /// <summary>The largest place the field reaches, in the field's own three directions.</summary>
    public Wild3MapVertex Maximum { get; }

    /// <summary>The scale the disc writes the field's own places at.</summary>
    public float Scale { get; }

    /// <summary>The cells of the map image, as the disc's own region holds them.</summary>
    public IReadOnlyList<Wild3MapCell> MapCells { get; }

    /// <summary>Whether the disc gives the field any extent at all.</summary>
    public bool HasExtent => Maximum.X > Minimum.X && Maximum.Z > Minimum.Z;

    /// <summary>Reads the field of the stage the region belongs to.</summary>
    public Wild3StageField(Wild3StageRegion region)
    {
        Region = region;
        Wild3MapNumbers numbers = region.Numbers;
        Minimum = new Wild3MapVertex(numbers.Float(0), numbers.Float(2), numbers.Float(4), 1);
        Maximum = new Wild3MapVertex(numbers.Float(1), numbers.Float(3), numbers.Float(5), 1);
        Scale = numbers.Words.Count > 8 ? numbers.Float(8) : 1f;
        var cells = new List<Wild3MapCell>();
        foreach (byte[] block in region.CellBlocks)
            cells.AddRange(Wild3MapCell.Read(block));
        MapCells = cells;
        Mesh = region.Mesh is { } packed ? Wild3StageMesh.Read(packed.Expand()) : null;
        Cells = region.Script is { } script ? Wild3StageCell.Read(script.Expand()) : [];
    }

    /// <summary>The mesh the disc packs the field's own ground in, read out of the region's own mesh.</summary>
    public Wild3StageMesh? Mesh { get; }

    /// <summary>
    /// The cells the field is made of, as the disc's own stage record holds them: the corners the player walks
    /// between, what the disc marks each corner with, and each cell's own script.
    /// </summary>
    public IReadOnlyList<Wild3StageCell> Cells { get; }

    /// <summary>How many cells the field is made of.</summary>
    public int CellCount => Cells.Count;

    /// <summary>
    /// The corners of the field's own ground: the places the disc writes the ground's corners at.
    /// </summary>
    public IReadOnlyList<Wild3MapVertex> Ground
    {
        get
        {
            if (Mesh is not { } mesh) return [];
            var places = new List<Wild3MapVertex>(mesh.Corners.Count);
            foreach (Wild3StageMesh.Corner corner in mesh.Corners) places.Add(corner.Place);
            return places;
        }
    }

    /// <summary>The triangles of the field's own ground: three corner indexes for each triangle.</summary>
    public IReadOnlyList<int> Triangles => Mesh?.Triangles ?? [];

    /// <summary>How many triangles the field's own ground holds.</summary>
    public int TriangleCount => Mesh?.TriangleCount ?? 0;

    /// <summary>
    /// The place the player stands on when the stage begins.
    /// <para>
    /// The disc's stage program says where the player begins, and the interpreter runs that program, but what an
    /// instruction of it does is not established, so the interpreter cannot yet say. Until that is known, the player
    /// stands on the disc's own corner nearest the middle of the field: a place the disc itself wrote down and one the
    /// disc's own collision grid holds.
    /// </para>
    /// </summary>
    public Wild3MapVertex? Stand
    {
        get
        {
            float middleX = (Minimum.X + Maximum.X) / 2f;
            float middleZ = (Minimum.Z + Maximum.Z) / 2f;
            Wild3MapVertex? nearest = null;
            float best = float.MaxValue;
            foreach (Wild3StageCell cell in Cells)
                foreach (Wild3MapVertex corner in cell.Places)
                {
                    float dx = corner.X - middleX;
                    float dz = corner.Z - middleZ;
                    float distance = dx * dx + dz * dz;
                    if (distance >= best) continue;
                    best = distance;
                    nearest = corner;
                }
            if (nearest is not null) return nearest;
            IReadOnlyList<Wild3MapVertex> ground = Ground;
            return ground.Count > 0 ? ground[0] : null;
        }
    }
}
