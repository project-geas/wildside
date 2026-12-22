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
/// <summary>
/// One indoor stage <c>"215"</c> collision floor sample (<c>SCUS_972.03 0x00138BD0..0x00138C28</c> / <c>0x001D8DF0</c>).
/// When <see cref="SurfaceOverride"/> (<c>(Attribute &amp; 0x001C) &gt;&gt; 2</c>) is non-zero, retail resolves footsteps
/// from <c>SurfaceOverride - 1</c> in <c>0x002F2520</c>; otherwise it falls back to the stage's Block 1 <c>hw[30]</c>.
/// </summary>
public readonly record struct Wild3StageSurfaceSample(ushort Attribute, float FloorY, bool Hit, bool Blocked = false)
{
    public static Wild3StageSurfaceSample Miss => new(0, 0f, false, false);
    /// <summary>Per-triangle footstep surface override (<c>0</c> = stage default, <c>1..7</c> = row <c>SurfaceOverride - 1</c>).</summary>
    public int SurfaceOverride => Hit ? ((Attribute & 0x001C) >> 2) : 0;
    /// <summary>True when the floor quad carries the retail <c>0x4000</c> pit/fall mask (<c>SCUS_972.03 0x001D8D70 / 0x00132D84</c>).</summary>
    public bool HasPlatformFlag => Hit && (Attribute & 0x4000) != 0;
    /// <summary>True when the floor quad carries the retail <c>0x4000</c> pit/abyss fall respawn mask (<c>SCUS_972.03 0x00132D84 / 0x0013C1DC</c>).</summary>
    public bool IsPitFallSurface => Hit && (Attribute & 0x4000) != 0;
    /// <summary>True when the floor quad carries the retail <c>0x2000</c> water/quicksand sink respawn mask (<c>SCUS_972.03 0x00132D8C / 0x0013C1E4</c>).</summary>
    public bool IsWaterSinkSurface => Hit && (Attribute & 0x2000) != 0;
    /// <summary>True when the floor quad triggers a retail field fall/sink respawn and Common Event 2004 (<c>SCUS_972.03 0x00132D84..0x00133518</c>).</summary>
    public bool IsFallRespawnHazard => IsPitFallSurface || IsWaterSinkSurface;
    /// <summary>True when the <c>"215"</c> triangle carries the retail <c>0x0040</c> Sea-of-Sand/water hazard bit (<c>SCUS_972.03 0x001EE134</c>).</summary>
    public bool IsHazardSurface => (Attribute & 0x0040) != 0;
    /// <summary>True when the <c>"215"</c> triangle carries the retail <c>0x0003</c> blocking wall/cliff mask.</summary>
    public bool IsBlockingAttribute => (Attribute & 0x0003) == 3;
    /// <summary>Resolves the active <c>SCUS_972.03 0x002F2520</c> footstep surface index (<c>0..7</c>).</summary>
    public int ResolveFootstepSurfaceKind(int stageDefaultSurfaceKind) =>
        Hit && SurfaceOverride > 0 ? SurfaceOverride - 1 : stageDefaultSurfaceKind;
}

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
        Cells = region.Script is { } script ? Wild3StageCell.Read(script.Expand(), skipEmptyCells: true) : [];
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

    /// <summary>
    /// Samples the stage's retail <c>"215"</c> collision triangles (<c>STG/STGMAP.BIN</c>, Godot <c>(X, -Y, -Z)</c>
    /// space) at (<paramref name="godotX"/>, <paramref name="godotZ"/>), skipping vertical wall triangles (<c>|n.Y| &lt; 0.55</c>) while preserving flat <c>0x4000</c>/<c>0x2000</c> floor quads and returning the walkable surface closest to <paramref name="refY"/> within
    /// <paramref name="maxDeltaY"/>.
    /// </summary>
    public Wild3StageSurfaceSample SampleCollisionSurface(float godotX, float godotZ, float refY, float maxDeltaY = 48f) =>
        SampleCollisionCells(Cells, godotX, godotZ, refY, maxDeltaY);

    /// <summary>
    /// Samples a list of decoded <c>"215"</c> collision cells in Godot <c>(X, -Y, -Z)</c> space at
    /// (<paramref name="godotX"/>, <paramref name="godotZ"/>), skipping vertical wall triangles (<c>|n.Y| &lt; 0.55</c>) while preserving flat <c>0x4000</c>/<c>0x2000</c> floor quads and returning the walkable surface closest to <paramref name="refY"/> within
    /// <paramref name="maxDeltaY"/>.
    /// </summary>
    public static Wild3StageSurfaceSample SampleCollisionCells(IReadOnlyList<Wild3StageCell> cells, float godotX, float godotZ, float refY, float maxDeltaY = 48f)
    {
        if (cells.Count == 0) return Wild3StageSurfaceSample.Miss;
        float bestDiff = float.MaxValue;
        ushort bestAttr = 0;
        float bestY = refY;
        bool found = false;
        float bestBlockedDiff = float.MaxValue;
        ushort blockedAttr = 0;
        float blockedY = refY;
        bool blocked = false;
        for (int ci = 0; ci < cells.Count; ci++)
        {
            Wild3StageCell cell = cells[ci];
            IReadOnlyList<Wild3MapVertex> places = cell.Places;
            IReadOnlyList<Wild3CollisionTriangle> tris = cell.CollisionTriangles;
            for (int ti = 0; ti < tris.Count; ti++)
            {
                Wild3CollisionTriangle tri = tris[ti];
                if (tri.I0 >= places.Count || tri.I1 >= places.Count || tri.I2 >= places.Count) continue;
                Wild3MapVertex pa = places[tri.I0], pb = places[tri.I1], pc = places[tri.I2];
                float ax = pa.X, ay = -pa.Y, az = -pa.Z;
                float bx = pb.X, by = -pb.Y, bz = -pb.Z;
                float cx = pc.X, cy = -pc.Y, cz = -pc.Z;
                float ux = bx - ax, uy = by - ay, uz = bz - az;
                float vx = cx - ax, vy = cy - ay, vz = cz - az;
                float nx = uy * vz - uz * vy;
                float ny = uz * vx - ux * vz;
                float nz = ux * vy - uy * vx;
                float nLenSq = nx * nx + ny * ny + nz * nz;
                // Skip vertical wall triangles (tested by IsStepBlockedByWall); preserve flat walkable floors including 0x4000/0x2000 quads.
                if (nLenSq < 1e-6f || ny * ny < 0.3025f * nLenSq) continue;
                float minX = MathF.Min(ax, MathF.Min(bx, cx)) - 1f;
                float maxX = MathF.Max(ax, MathF.Max(bx, cx)) + 1f;
                if (godotX < minX || godotX > maxX) continue;
                float minZ = MathF.Min(az, MathF.Min(bz, cz)) - 1f;
                float maxZ = MathF.Max(az, MathF.Max(bz, cz)) + 1f;
                if (godotZ < minZ || godotZ > maxZ) continue;
                float denom = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (MathF.Abs(denom) < 1e-4f) continue;
                float inv = 1f / denom;
                float w0 = ((bz - cz) * (godotX - cx) + (cx - bx) * (godotZ - cz)) * inv;
                float w1 = ((cz - az) * (godotX - cx) + (ax - cx) * (godotZ - cz)) * inv;
                float w2 = 1f - w0 - w1;
                if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                float y = w0 * ay + w1 * by + w2 * cy;
                float diff = MathF.Abs(y - refY);
                if (diff > maxDeltaY) continue;
                // SCUS_972.03 0x001EE134 skips 0x0040 (Sea of Sand / water hazard) for on-foot walking, and (attr & 3) == 3 marks blocking caps/cliffs.
                bool isBlockedTri = (tri.Attribute & 0x0040) != 0 || (tri.Attribute & 0x0003) == 3;
                if (!isBlockedTri)
                {
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        bestAttr = tri.Attribute;
                        bestY = y;
                        found = true;
                    }
                }
                else if (diff < bestBlockedDiff)
                {
                    bestBlockedDiff = diff;
                    blockedAttr = tri.Attribute;
                    blockedY = y;
                    blocked = true;
                }
            }
        }
        if (found) return new Wild3StageSurfaceSample(bestAttr, bestY, Hit: true, Blocked: false);
        if (blocked) return new Wild3StageSurfaceSample(blockedAttr, blockedY, Hit: false, Blocked: true);
        return Wild3StageSurfaceSample.Miss;
    }

    /// <summary>
    /// Samples the highest <c>"215"</c> collision surface below <paramref name="refY"/> (in Godot Y-up space,
    /// <c>refY - maxDropY &lt;= y &lt; refY - minDropY</c>) for retail dungeon ledge drops, pit falls (<c>0x4000</c>),
    /// and water/quicksand drops (<c>0x2000</c>, <c>SCUS_972.03 0x00132C30..0x00132E7C</c> &amp; <c>0x0013C578..0x0013C64C</c>).
    /// </summary>
    public static Wild3StageSurfaceSample SampleCollisionDropBelow(
        IReadOnlyList<Wild3StageCell> cells,
        float godotX,
        float godotZ,
        float refY,
        float minDropY = 34f,
        float maxDropY = 600f)
    {
        if (cells.Count == 0) return Wild3StageSurfaceSample.Miss;
        float bestY = float.NegativeInfinity;
        ushort bestAttr = 0;
        bool found = false;
        bool bestBlocked = false;
        float minYAllowed = refY - maxDropY;
        float maxYAllowed = refY - minDropY;
        for (int ci = 0; ci < cells.Count; ci++)
        {
            Wild3StageCell cell = cells[ci];
            IReadOnlyList<Wild3MapVertex> places = cell.Places;
            IReadOnlyList<Wild3CollisionTriangle> tris = cell.CollisionTriangles;
            for (int ti = 0; ti < tris.Count; ti++)
            {
                Wild3CollisionTriangle tri = tris[ti];
                if (tri.I0 >= places.Count || tri.I1 >= places.Count || tri.I2 >= places.Count) continue;
                Wild3MapVertex pa = places[tri.I0], pb = places[tri.I1], pc = places[tri.I2];
                float ax = pa.X, ay = -pa.Y, az = -pa.Z;
                float bx = pb.X, by = -pb.Y, bz = -pb.Z;
                float cx = pc.X, cy = -pc.Y, cz = -pc.Z;
                float ux = bx - ax, uy = by - ay, uz = bz - az;
                float vx = cx - ax, vy = cy - ay, vz = cz - az;
                float nx = uy * vz - uz * vy;
                float ny = uz * vx - ux * vz;
                float nz = ux * vy - uy * vx;
                float nLenSq = nx * nx + ny * ny + nz * nz;
                if (nLenSq < 1e-6f || ny * ny < 0.3025f * nLenSq) continue;
                if (godotX < MathF.Min(ax, MathF.Min(bx, cx)) - 1f || godotX > MathF.Max(ax, MathF.Max(bx, cx)) + 1f) continue;
                if (godotZ < MathF.Min(az, MathF.Min(bz, cz)) - 1f || godotZ > MathF.Max(az, MathF.Max(bz, cz)) + 1f) continue;
                float denom = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (MathF.Abs(denom) < 1e-4f) continue;
                float inv = 1f / denom;
                float w0 = ((bz - cz) * (godotX - cx) + (cx - bx) * (godotZ - cz)) * inv;
                float w1 = ((cz - az) * (godotX - cx) + (ax - cx) * (godotZ - cz)) * inv;
                float w2 = 1f - w0 - w1;
                if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                float y = w0 * ay + w1 * by + w2 * cy;
                if (y < minYAllowed || y > maxYAllowed) continue;
                bool isBlockedTri = (tri.Attribute & 0x0040) != 0 || (tri.Attribute & 0x0003) == 3;
                if (y > bestY)
                {
                    bestY = y;
                    bestAttr = tri.Attribute;
                    bestBlocked = isBlockedTri;
                    found = true;
                }
            }
        }
        if (!found) return Wild3StageSurfaceSample.Miss;
        return new Wild3StageSurfaceSample(bestAttr, bestY, Hit: !bestBlocked, Blocked: bestBlocked);
    }

    /// <summary>
    /// Tests whether a horizontal step from (<paramref name="fromX"/>, <paramref name="fromZ"/>) to
    /// (<paramref name="toX"/>, <paramref name="toZ"/>) at elevation <paramref name="refY"/> crosses any vertical
    /// <c>"215"</c> blocking wall triangle (<c>(Attribute &amp; 0x0003) == 3</c>, <c>|n.Y| &lt; 0.55</c>) overlapping
    /// the actor's vertical span <c>[refY + 8, refY + actorHeight]</c>.
    /// </summary>
    public static bool IsStepBlockedByWall(IReadOnlyList<Wild3StageCell> cells, float fromX, float fromZ, float toX, float toZ, float refY, float actorHeight = 64f)
    {
        if (cells.Count == 0) return false;
        float segMinX = MathF.Min(fromX, toX) - 2f;
        float segMaxX = MathF.Max(fromX, toX) + 2f;
        float segMinZ = MathF.Min(fromZ, toZ) - 2f;
        float segMaxZ = MathF.Max(fromZ, toZ) + 2f;
        float yLo = refY + 8f;
        float yHi = refY + actorHeight;
        for (int ci = 0; ci < cells.Count; ci++)
        {
            Wild3StageCell cell = cells[ci];
            IReadOnlyList<Wild3MapVertex> places = cell.Places;
            IReadOnlyList<Wild3CollisionTriangle> tris = cell.CollisionTriangles;
            for (int ti = 0; ti < tris.Count; ti++)
            {
                Wild3CollisionTriangle tri = tris[ti];
                if ((tri.Attribute & 0x0003) != 3) continue;
                if (tri.I0 >= places.Count || tri.I1 >= places.Count || tri.I2 >= places.Count) continue;
                Wild3MapVertex pa = places[tri.I0], pb = places[tri.I1], pc = places[tri.I2];
                float ax = pa.X, ay = -pa.Y, az = -pa.Z;
                float bx = pb.X, by = -pb.Y, bz = -pb.Z;
                float cx = pc.X, cy = -pc.Y, cz = -pc.Z;
                float maxY = MathF.Max(ay, MathF.Max(by, cy));
                if (maxY < yLo) continue;
                float minY = MathF.Min(ay, MathF.Min(by, cy));
                if (minY > yHi) continue;
                float minX = MathF.Min(ax, MathF.Min(bx, cx));
                float maxX = MathF.Max(ax, MathF.Max(bx, cx));
                if (segMaxX < minX || segMinX > maxX) continue;
                float minZ = MathF.Min(az, MathF.Min(bz, cz));
                float maxZ = MathF.Max(az, MathF.Max(bz, cz));
                if (segMaxZ < minZ || segMinZ > maxZ) continue;
                float ux = bx - ax, uy = by - ay, uz = bz - az;
                float vx = cx - ax, vy = cy - ay, vz = cz - az;
                float nx = uy * vz - uz * vy;
                float ny = uz * vx - ux * vz;
                float nz = ux * vy - uy * vx;
                float nLenSq = nx * nx + ny * ny + nz * nz;
                if (nLenSq < 1e-6f || ny * ny >= 0.3025f * nLenSq) continue;
                if (SegmentsIntersect2D(fromX, fromZ, toX, toZ, ax, az, bx, bz)
                    || SegmentsIntersect2D(fromX, fromZ, toX, toZ, bx, bz, cx, cz)
                    || SegmentsIntersect2D(fromX, fromZ, toX, toZ, cx, cz, ax, az))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect2D(float p1x, float p1z, float p2x, float p2z, float q1x, float q1z, float q2x, float q2z)
    {
        float d1 = Cross2D(q2x - q1x, q2z - q1z, p1x - q1x, p1z - q1z);
        float d2 = Cross2D(q2x - q1x, q2z - q1z, p2x - q1x, p2z - q1z);
        float d3 = Cross2D(p2x - p1x, p2z - p1z, q1x - p1x, q1z - p1z);
        float d4 = Cross2D(p2x - p1x, p2z - p1z, q2x - p1x, q2z - p1z);
        if (((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f)))
            return true;
        return false;
    }

    private static float Cross2D(float ax, float az, float bx, float bz) => ax * bz - az * bx;
}
