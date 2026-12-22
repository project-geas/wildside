// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>Cell contents in a Wild Arms 3 Millennium Puzzle block-matching grid.</summary>
public enum Wild3PuzzleCell : byte
{
    Empty = 0,
    Wall = 1,
    Red = 2,
    Blue = 3,
    Green = 4,
    Yellow = 5,
}

/// <summary>One retail 3D block placement decoded from <c>STG/STGMAP.BIN</c> (<c>d39.bin</c> slices 439..477).</summary>
public readonly record struct Wild3RetailPuzzleBlock(int Col, int Row, int Layer, Wild3PuzzleCell Color, int ActorEntry = -1);

/// <summary>
/// Godot-free state machine for Wild Arms 3's 20 Filgaia Millennium Puzzles (<c>d39.bin</c> Stage 51,
/// <c>STG/STGMAP.BIN</c> slices <c>438..477</c>): push colored blocks so that two or more matching blocks touch
/// orthogonally to clear them all before time expires, unlocking the chamber's retail reward chest.
/// </summary>
public sealed class Wild3MillenniumPuzzle
{
    public const int PuzzleCount = 20;
    public const int GridSize = 6;
    public const int RetailStageIndex = 51;
    public const int FirstEntranceSlice = 438;
    public const int FirstChamberSlice = 439;
    public const int FirstChestActorId = 666;
    public const int FirstClearedFlag = 501;
    public const int FirstChestFlag = 521;
    public const int BlockStride = 70;
    /// <summary>Retail <c>d39.bin 0x8b0b24</c> puzzle-cleared fanfare SFX ID (<c>0x10179</c>).</summary>
    public const int RetailSolvedSfxId = 0x10179;
    /// <summary>Retail <c>d39.bin 0x8b0854..0x8b08fc</c> escalating chain-clear SFX ID (<c>0x10171..0x10178</c> for chain steps <c>1..8+</c>).</summary>
    public static int RetailChainClearSfxId(int chainStep) => 0x10170 + Math.Clamp(chainStep, 1, 8);

    private readonly record struct StackSlot(Wild3PuzzleCell Color, int ActorEntry);

    private readonly List<StackSlot>[,] _stacks;
    private readonly IReadOnlyList<Wild3RetailPuzzleBlock>? _retailBlocks;

    /// <summary>Zero-based Filgaia Millennium Puzzle index (0..19).</summary>
    public int PuzzleIndex { get; }

    /// <summary>Grid width in cells (exact retail chamber width when loaded from disc, or 6 standalone).</summary>
    public int Width { get; }

    /// <summary>Grid height in cells (exact retail chamber depth when loaded from disc, or 6 standalone).</summary>
    public int Height { get; }

    /// <summary>PS2 world X coordinate of grid column 0.</summary>
    public int OriginX { get; }

    /// <summary>PS2 world Y coordinate of floor layer 0 (PS2 Y points downward; higher layers subtract <see cref="BlockStride"/>).</summary>
    public int FloorY { get; }

    /// <summary>PS2 world Z coordinate of grid row 0.</summary>
    public int OriginZ { get; }

    /// <summary>Whether this chamber was decoded directly from the retail disc (<c>d39.bin</c> + <c>STG/STGMAP.BIN</c>).</summary>
    public bool IsRetailDiscLayout => _retailBlocks is not null;

    /// <summary>Initial retail disc block placements for this chamber (including <see cref="Wild3RetailPuzzleBlock.ActorEntry"/> IDs).</summary>
    public IReadOnlyList<Wild3RetailPuzzleBlock> InitialRetailBlocks => _retailBlocks ?? [];

    /// <summary>Retail <c>STG/STGMAP.BIN</c> entrance room slice (<c>438, 440, ..., 476</c>).</summary>
    public int EntranceSlice => FirstEntranceSlice + PuzzleIndex * 2;

    /// <summary>Retail <c>STG/STGMAP.BIN</c> block chamber slice (<c>439, 441, ..., 477</c>).</summary>
    public int ChamberSlice => FirstChamberSlice + PuzzleIndex * 2;

    /// <summary>Retail <c>d39.bin</c> puzzle-cleared flag (<c>501..520</c>) that spawns the reward chest.</summary>
    public int RetailClearedFlag => FirstClearedFlag + PuzzleIndex;

    /// <summary>Retail <c>d39.bin</c> chest-opened flag (<c>521..540</c>).</summary>
    public int RetailChestFlag => FirstChestFlag + PuzzleIndex;

    /// <summary>Retail item ID inside this puzzle's reward chest (<c>d39.bin Header[1] +0x10</c>), or <c>-1</c> if standalone.</summary>
    public int RewardItemId { get; }

    /// <summary>Retail reward item quantity (<c>1+</c>) inside this puzzle's reward chest.</summary>
    public int RewardItemCount { get; }

    /// <summary>Retail display name of this puzzle's reward item (e.g. <c>Cait's Boots</c>, <c>Gunstar Sign</c>).</summary>
    public string RewardItemName { get; }

    /// <summary>Remaining time in seconds before the chamber resets.</summary>
    public float RemainingSeconds { get; private set; }

    /// <summary>Total block pushes performed in the current attempt.</summary>
    public int Moves { get; private set; }

    /// <summary>True once every colored block in the chamber has been cleared.</summary>
    public bool Solved { get; private set; }

    /// <summary>Number of colored blocks currently remaining in the chamber (across all height layers).</summary>
    public int RemainingBlocks { get; private set; }

    /// <summary>Number of cascade clear waves resolved by the most recent <see cref="PushBlock"/> call.</summary>
    public int LastChainCount { get; private set; }

    /// <summary>Maps a retail <c>d39.bin</c> chamber slice (<c>439, 441, ..., 477</c>) to puzzle index <c>0..19</c>, or <c>-1</c>.</summary>
    public static int ChamberSliceToPuzzleIndex(int slice)
    {
        if (slice < FirstChamberSlice || slice >= FirstChamberSlice + PuzzleCount * 2) return -1;
        int offset = slice - FirstChamberSlice;
        return (offset & 1) == 0 ? offset / 2 : -1;
    }

    public Wild3MillenniumPuzzle(int puzzleIndex)
    {
        PuzzleIndex = Math.Clamp(puzzleIndex, 0, PuzzleCount - 1);
        Width = GridSize;
        Height = GridSize;
        RewardItemId = -1;
        RewardItemCount = 0;
        RewardItemName = "";
        _stacks = CreateGrid(Width, Height);
        Reset();
    }

    private Wild3MillenniumPuzzle(
        int puzzleIndex,
        int width,
        int height,
        int originX,
        int floorY,
        int originZ,
        IReadOnlyList<Wild3RetailPuzzleBlock> retailBlocks,
        int rewardItemId,
        int rewardItemCount,
        string rewardItemName)
    {
        PuzzleIndex = Math.Clamp(puzzleIndex, 0, PuzzleCount - 1);
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        OriginX = originX;
        FloorY = floorY;
        OriginZ = originZ;
        _retailBlocks = retailBlocks;
        RewardItemId = rewardItemId;
        RewardItemCount = Math.Max(1, rewardItemCount);
        RewardItemName = rewardItemName;
        _stacks = CreateGrid(Width, Height);
        Reset();
    }

    /// <summary>Creates a chamber directly from explicit 3D block placements (sorted bottom-to-top per cell).</summary>
    public static Wild3MillenniumPuzzle FromBlocks(
        int width,
        int height,
        IReadOnlyList<Wild3RetailPuzzleBlock> blocks,
        int puzzleIndex = 0)
    {
        var sorted = new List<Wild3RetailPuzzleBlock>(blocks);
        sorted.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        return new Wild3MillenniumPuzzle(puzzleIndex, width, height, 0, 0, 0, sorted, -1, 1, "");
    }

    /// <summary>Converts a chamber grid coordinate (<paramref name="col"/>, <paramref name="row"/>, <paramref name="layer"/>) to exact PS2 world coordinates.</summary>
    public (int X, int Y, int Z) CellToPs2(int col, int row, int layer) =>
        (OriginX + col * BlockStride, FloorY - layer * BlockStride, OriginZ + row * BlockStride);

    /// <summary>
    /// Decodes Millennium Puzzle <paramref name="puzzleIndex"/> (<c>0..19</c>) directly from <c>STG/STGMAP.BIN</c>
    /// chamber slice <c>439 + puzzleIndex * 2</c> and <c>STG/STGEVTD.BIN</c> Stage 51 (<c>d39.bin</c>), including all
    /// retail block coordinates, 3D stack heights, actor entry IDs, colors (<c>ModelSlot 0..3</c>), and chest reward item.
    /// </summary>
    public static Wild3MillenniumPuzzle FromRetailDisc(
        int puzzleIndex,
        Wild3Map map,
        Wild3EventImage d39Image,
        Wild3Catalog? catalog = null)
    {
        int idx = Math.Clamp(puzzleIndex, 0, PuzzleCount - 1);
        int chamberSlice = FirstChamberSlice + idx * 2;
        if (chamberSlice < 0 || chamberSlice >= map.Slices.Count)
            return new Wild3MillenniumPuzzle(idx);

        IReadOnlyList<Wild3EventPoint> points = map.EventPoints(map.Slices[chamberSlice]);
        var rawBlocks = new List<(int X, int Y, int Z, Wild3PuzzleCell Color, int Entry)>();
        int minX = int.MaxValue, maxX = int.MinValue;
        int minZ = int.MaxValue, maxZ = int.MinValue;
        int maxY = int.MinValue; // PS2 Y is downward (more negative = higher layer)

        foreach (Wild3EventPoint pt in points)
        {
            if (pt.Entry < 0 || pt.Entry >= d39Image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = d39Image.ActorDefinitions[pt.Entry];
            Wild3PuzzleCell color = def.ModelSlot switch
            {
                0 => Wild3PuzzleCell.Red,
                1 => Wild3PuzzleCell.Blue,
                2 => Wild3PuzzleCell.Green,
                3 => Wild3PuzzleCell.Yellow,
                _ => Wild3PuzzleCell.Empty,
            };
            if (color == Wild3PuzzleCell.Empty) continue;
            rawBlocks.Add((pt.X, pt.Y, pt.Z, color, pt.Entry));
            if (pt.X < minX) minX = pt.X;
            if (pt.X > maxX) maxX = pt.X;
            if (pt.Z < minZ) minZ = pt.Z;
            if (pt.Z > maxZ) maxZ = pt.Z;
            if (pt.Y > maxY) maxY = pt.Y;
        }

        if (rawBlocks.Count == 0)
            return new Wild3MillenniumPuzzle(idx);

        // Add 1 cell of walkable perimeter around the retail block bounds so outer blocks can be pushed freely.
        int cols = (maxX - minX) / BlockStride + 3;
        int rows = (maxZ - minZ) / BlockStride + 3;
        int originX = minX - BlockStride;
        int originZ = minZ - BlockStride;
        var blocks = new List<Wild3RetailPuzzleBlock>(rawBlocks.Count);
        foreach (var (x, y, z, color, entry) in rawBlocks)
        {
            int col = (x - originX) / BlockStride;
            int row = (z - originZ) / BlockStride;
            int layer = Math.Max(0, (maxY - y) / BlockStride);
            blocks.Add(new Wild3RetailPuzzleBlock(col, row, layer, color, entry));
        }
        // Sort bottom-to-top so stacks push in exact ascending height order.
        blocks.Sort((a, b) => a.Layer.CompareTo(b.Layer));

        // Decode the exact retail reward chest payload from d39.bin Header[1] +0x10 (ev[666 + idx*2]).
        int rewardItemId = -1;
        int rewardCount = 1;
        string rewardName = "";
        int chestEntry = FirstChestActorId + idx * 2;
        if (chestEntry >= 0 && chestEntry < d39Image.ActorDefinitions.Count)
        {
            Wild3StageActorDef chestDef = d39Image.ActorDefinitions[chestEntry];
            if (chestDef.IsChest && chestDef.ChestItemId >= 0)
            {
                rewardItemId = chestDef.ChestItemId;
                rewardCount = chestDef.ChestItemCount;
                rewardName = catalog is not null && rewardItemId < catalog.ItemNames.Count && catalog.ItemNames[rewardItemId].Length > 0
                    ? catalog.ItemNames[rewardItemId]
                    : $"Item #{rewardItemId}";
            }
        }

        return new Wild3MillenniumPuzzle(idx, cols, rows, originX, maxY, originZ, blocks, rewardItemId, rewardCount, rewardName);
    }

    private static List<StackSlot>[,] CreateGrid(int w, int h)
    {
        var g = new List<StackSlot>[w, h];
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                g[x, y] = [];
        return g;
    }

    /// <summary>Reads the top-most cell at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public Wild3PuzzleCell CellAt(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return Wild3PuzzleCell.Wall;
        List<StackSlot> stack = _stacks[x, y];
        return stack.Count > 0 ? stack[^1].Color : Wild3PuzzleCell.Empty;
    }

    /// <summary>Number of stacked blocks at (<paramref name="x"/>, <paramref name="y"/>) (0 when empty or wall).</summary>
    public int StackHeightAt(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return 0;
        List<StackSlot> stack = _stacks[x, y];
        return stack.Count > 0 && stack[0].Color != Wild3PuzzleCell.Wall ? stack.Count : 0;
    }

    /// <summary>Returns every currently surviving block's grid cell, height layer, color, and retail actor entry ID.</summary>
    public IReadOnlyList<Wild3RetailPuzzleBlock> GetLiveBlocks()
    {
        var list = new List<Wild3RetailPuzzleBlock>(RemainingBlocks);
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                List<StackSlot> stack = _stacks[x, y];
                for (int layer = 0; layer < stack.Count; layer++)
                {
                    if (stack[layer].Color is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) continue;
                    list.Add(new Wild3RetailPuzzleBlock(x, y, layer, stack[layer].Color, stack[layer].ActorEntry));
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Attempts to push the closest reachable colored block to PS2 player position (<paramref name="playerX"/>, <paramref name="playerZ"/>)
    /// one orthogonal grid cell away from the player.
    /// </summary>
    public bool TryPushAtPs2Position(float playerX, float playerZ, out int pushedActorEntry, out bool clearedAny, float maxReach = 135f)
    {
        pushedActorEntry = -1;
        clearedAny = false;
        if (Solved || !IsRetailDiscLayout) return false;

        int bestX = -1, bestY = -1;
        float bestDistSq = maxReach * maxReach;
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                List<StackSlot> stack = _stacks[x, y];
                if (stack.Count == 0 || stack[^1].Color is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) continue;
                (int bx, _, int bz) = CellToPs2(x, y, 0);
                float ddx = bx - playerX;
                float ddz = bz - playerZ;
                float distSq = ddx * ddx + ddz * ddz;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestX = x;
                    bestY = y;
                }
            }
        }
        if (bestX < 0) return false;

        (int targetX, _, int targetZ) = CellToPs2(bestX, bestY, 0);
        float rx = targetX - playerX;
        float rz = targetZ - playerZ;
        int dx = MathF.Abs(rx) >= MathF.Abs(rz) ? (rx >= 0f ? 1 : -1) : 0;
        int dy = dx == 0 ? (rz >= 0f ? 1 : -1) : 0;
        int beforeCount = RemainingBlocks;
        int entry = _stacks[bestX, bestY][^1].ActorEntry;
        if (!PushBlock(bestX, bestY, dx, dy)) return false;
        pushedActorEntry = entry;
        clearedAny = RemainingBlocks < beforeCount;
        return true;
    }

    /// <summary>Resets the chamber to its initial layout for <see cref="PuzzleIndex"/>.</summary>
    public void Reset()
    {
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                _stacks[x, y].Clear();

        Moves = 0;
        LastChainCount = 0;
        Solved = false;
        RemainingSeconds = _retailBlocks is not null ? 180f : Math.Max(45f, 120f - PuzzleIndex * 3f);

        if (_retailBlocks is not null)
        {
            foreach (Wild3RetailPuzzleBlock b in _retailBlocks)
            {
                if (b.Col >= 0 && b.Col < Width && b.Row >= 0 && b.Row < Height)
                    _stacks[b.Col, b.Row].Add(new StackSlot(b.Color, b.ActorEntry));
            }
        }
        else
        {
            // Standalone unit-test fallback layout when no retail disc map is supplied.
            int colorPairs = Math.Clamp(2 + PuzzleIndex / 6, 2, 4);
            var colors = new[] { Wild3PuzzleCell.Red, Wild3PuzzleCell.Blue, Wild3PuzzleCell.Green, Wild3PuzzleCell.Yellow };
            for (int c = 0; c < colorPairs; c++)
            {
                int row = (c + PuzzleIndex) % (GridSize - 2) + 1;
                int colA = 1;
                int colB = GridSize - 2;
                if (_stacks[colA, row].Count > 0) row = (row + 1) % (GridSize - 2) + 1;
                _stacks[colA, row].Add(new StackSlot(colors[c], -1));
                _stacks[colB, row].Add(new StackSlot(colors[c], -1));
            }
            if (PuzzleIndex >= 5)
                _stacks[GridSize / 2, 0].Add(new StackSlot(Wild3PuzzleCell.Wall, -1));
            if (PuzzleIndex >= 12)
                _stacks[GridSize / 2, GridSize - 1].Add(new StackSlot(Wild3PuzzleCell.Wall, -1));
        }

        RemainingBlocks = CountColoredBlocks();
    }

    /// <summary>Advances the puzzle timer by <paramref name="deltaSeconds"/>; resets if time reaches zero.</summary>
    public void Tick(float deltaSeconds)
    {
        if (Solved || deltaSeconds <= 0f) return;
        RemainingSeconds = Math.Max(0f, RemainingSeconds - deltaSeconds);
        if (RemainingSeconds <= 0f) Reset();
    }

    /// <summary>
    /// Pushes the top-most colored block at (<paramref name="x"/>, <paramref name="y"/>) one step in
    /// (<paramref name="dx"/>, <paramref name="dy"/>), settling onto the target stack (gravity) and clearing any
    /// orthogonally connected groups of 2+ matching blocks on the same layer.
    /// </summary>
    public bool PushBlock(int x, int y, int dx, int dy)
    {
        if (Solved || Math.Abs(dx) + Math.Abs(dy) != 1) return false;
        Wild3PuzzleCell blockColor = CellAt(x, y);
        if (blockColor is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) return false;
        int nx = x + dx;
        int ny = y + dy;
        if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) return false;
        List<StackSlot> dst = _stacks[nx, ny];
        List<StackSlot> src = _stacks[x, y];
        if (dst.Count > 0 && dst[0].Color == Wild3PuzzleCell.Wall) return false;
        // Can push onto an empty cell or a lower stack (gravity drop), never uphill onto an equal/taller stack.
        if (dst.Count >= src.Count) return false;

        StackSlot moved = src[^1];
        src.RemoveAt(src.Count - 1);
        dst.Add(moved);
        Moves++;
        ResolveMatches();
        RemainingBlocks = CountColoredBlocks();
        if (RemainingBlocks == 0) Solved = true;
        return true;
    }

    /// <summary>Applies puzzle completion rewards to <paramref name="world"/> once <see cref="Solved"/> is true.</summary>
    public bool ClaimReward(Wild3World world)
    {
        if (!Solved || !world.SolvePuzzle(PuzzleIndex)) return false;
        if (RetailClearedFlag < world.ValueCount)
            world[RetailClearedFlag] = 1;
        if (RewardItemId >= 0)
        {
            world.TryGiveItemStack(RewardItemId, RewardItemCount, force: true);
            if (RetailChestFlag < world.ValueCount)
                world[RetailChestFlag] = 1;
        }
        else
        {
            world.AddGella(500 + PuzzleIndex * 250);
            world.SetItemCount(Wild3ItemIds.GimelCoin, world.GetItemCount(Wild3ItemIds.GimelCoin) + 1);
        }
        return true;
    }

    private void ResolveMatches()
    {
        // Retail d39.bin 0x8b0658..0x8b06dc: checks 3D Euclidean distance squared dx^2 + dy^2 + dz^2 <= 5625.0f (75^2)
        // across BlockStride=70 blocks, matching both horizontal (X/Z) and vertical stack (Y/Layer) same-color neighbors.
        ReadOnlySpan<(int Dx, int Dy, int Dl)> dirs = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        LastChainCount = 0;
        bool clearedAny;
        do
        {
            clearedAny = false;
            int maxLayers = 0;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    if (_stacks[x, y].Count > maxLayers) maxLayers = _stacks[x, y].Count;
            if (maxLayers == 0) break;

            var visited = new bool[Width, Height, maxLayers];
            var queue = new Queue<(int X, int Y, int Layer)>();
            var toRemove = new List<(int X, int Y, int Layer)>();
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    int stackCount = _stacks[x, y].Count;
                    for (int layer = 0; layer < stackCount; layer++)
                    {
                        if (visited[x, y, layer]) continue;
                        Wild3PuzzleCell color = _stacks[x, y][layer].Color;
                        if (color is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) continue;

                        var group = new List<(int X, int Y, int Layer)>();
                        visited[x, y, layer] = true;
                        queue.Enqueue((x, y, layer));
                        while (queue.Count > 0)
                        {
                            var cur = queue.Dequeue();
                            group.Add(cur);
                            foreach (var (dx, dy, dl) in dirs)
                            {
                                int nx = cur.X + dx;
                                int ny = cur.Y + dy;
                                int nl = cur.Layer + dl;
                                if (nx < 0 || nx >= Width || ny < 0 || ny >= Height || nl < 0) continue;
                                if (nl >= _stacks[nx, ny].Count || visited[nx, ny, nl] || _stacks[nx, ny][nl].Color != color) continue;
                                visited[nx, ny, nl] = true;
                                queue.Enqueue((nx, ny, nl));
                            }
                        }
                        if (group.Count >= 2)
                            toRemove.AddRange(group);
                    }
                }
            }

            if (toRemove.Count > 0)
            {
                // Remove from highest layer down per cell so indices stay valid and upper blocks settle cleanly.
                toRemove.Sort((a, b) => b.Layer.CompareTo(a.Layer));
                foreach (var (rx, ry, rl) in toRemove)
                {
                    if (rl >= 0 && rl < _stacks[rx, ry].Count)
                        _stacks[rx, ry].RemoveAt(rl);
                }
                LastChainCount++;
                clearedAny = true;
            }
        }
        while (clearedAny);
    }

    private int CountColoredBlocks()
    {
        int count = 0;
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                foreach (StackSlot slot in _stacks[x, y])
                    if (slot.Color is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall)) count++;
        return count;
    }
}
