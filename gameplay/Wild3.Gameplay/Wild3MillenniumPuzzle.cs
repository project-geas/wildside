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
public readonly record struct Wild3RetailPuzzleBlock(int Col, int Row, int Layer, Wild3PuzzleCell Color);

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

    private readonly List<Wild3PuzzleCell>[,] _stacks;
    private readonly IReadOnlyList<Wild3RetailPuzzleBlock>? _retailBlocks;

    /// <summary>Zero-based Filgaia Millennium Puzzle index (0..19).</summary>
    public int PuzzleIndex { get; }

    /// <summary>Grid width in cells (exact retail chamber width when loaded from disc, or 6 standalone).</summary>
    public int Width { get; }

    /// <summary>Grid height in cells (exact retail chamber depth when loaded from disc, or 6 standalone).</summary>
    public int Height { get; }

    /// <summary>Whether this chamber was decoded directly from the retail disc (<c>d39.bin</c> + <c>STG/STGMAP.BIN</c>).</summary>
    public bool IsRetailDiscLayout => _retailBlocks is not null;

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
        IReadOnlyList<Wild3RetailPuzzleBlock> retailBlocks,
        int rewardItemId,
        int rewardItemCount,
        string rewardItemName)
    {
        PuzzleIndex = Math.Clamp(puzzleIndex, 0, PuzzleCount - 1);
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        _retailBlocks = retailBlocks;
        RewardItemId = rewardItemId;
        RewardItemCount = Math.Max(1, rewardItemCount);
        RewardItemName = rewardItemName;
        _stacks = CreateGrid(Width, Height);
        Reset();
    }

    /// <summary>
    /// Decodes Millennium Puzzle <paramref name="puzzleIndex"/> (<c>0..19</c>) directly from <c>STG/STGMAP.BIN</c>
    /// chamber slice <c>439 + puzzleIndex * 2</c> and <c>STG/STGEVTD.BIN</c> Stage 51 (<c>d39.bin</c>), including all
    /// retail block coordinates, 3D stack heights, colors (<c>ModelSlot 0..3</c>), and chest reward item.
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
        var rawBlocks = new List<(int X, int Y, int Z, Wild3PuzzleCell Color)>();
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
            rawBlocks.Add((pt.X, pt.Y, pt.Z, color));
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
        var blocks = new List<Wild3RetailPuzzleBlock>(rawBlocks.Count);
        foreach (var (x, y, z, color) in rawBlocks)
        {
            int col = (x - minX) / BlockStride + 1;
            int row = (z - minZ) / BlockStride + 1;
            int layer = Math.Max(0, (maxY - y) / BlockStride);
            blocks.Add(new Wild3RetailPuzzleBlock(col, row, layer, color));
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

        return new Wild3MillenniumPuzzle(idx, cols, rows, blocks, rewardItemId, rewardCount, rewardName);
    }

    private static List<Wild3PuzzleCell>[,] CreateGrid(int w, int h)
    {
        var g = new List<Wild3PuzzleCell>[w, h];
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                g[x, y] = [];
        return g;
    }

    /// <summary>Reads the top-most cell at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public Wild3PuzzleCell CellAt(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return Wild3PuzzleCell.Wall;
        List<Wild3PuzzleCell> stack = _stacks[x, y];
        return stack.Count > 0 ? stack[^1] : Wild3PuzzleCell.Empty;
    }

    /// <summary>Number of stacked blocks at (<paramref name="x"/>, <paramref name="y"/>) (0 when empty or wall).</summary>
    public int StackHeightAt(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return 0;
        List<Wild3PuzzleCell> stack = _stacks[x, y];
        return stack.Count > 0 && stack[0] != Wild3PuzzleCell.Wall ? stack.Count : 0;
    }

    /// <summary>Resets the chamber to its initial layout for <see cref="PuzzleIndex"/>.</summary>
    public void Reset()
    {
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                _stacks[x, y].Clear();

        Moves = 0;
        Solved = false;
        RemainingSeconds = _retailBlocks is not null ? 180f : Math.Max(45f, 120f - PuzzleIndex * 3f);

        if (_retailBlocks is not null)
        {
            foreach (Wild3RetailPuzzleBlock b in _retailBlocks)
            {
                if (b.Col >= 0 && b.Col < Width && b.Row >= 0 && b.Row < Height)
                    _stacks[b.Col, b.Row].Add(b.Color);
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
                _stacks[colA, row].Add(colors[c]);
                _stacks[colB, row].Add(colors[c]);
            }
            if (PuzzleIndex >= 5)
                _stacks[GridSize / 2, 0].Add(Wild3PuzzleCell.Wall);
            if (PuzzleIndex >= 12)
                _stacks[GridSize / 2, GridSize - 1].Add(Wild3PuzzleCell.Wall);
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
        Wild3PuzzleCell block = CellAt(x, y);
        if (block is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) return false;
        int nx = x + dx;
        int ny = y + dy;
        if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) return false;
        List<Wild3PuzzleCell> dst = _stacks[nx, ny];
        List<Wild3PuzzleCell> src = _stacks[x, y];
        if (dst.Count > 0 && dst[0] == Wild3PuzzleCell.Wall) return false;
        // Can push onto an empty cell or a lower stack (gravity drop), never uphill onto an equal/taller stack.
        if (dst.Count >= src.Count) return false;

        src.RemoveAt(src.Count - 1);
        dst.Add(block);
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
        // Repeatedly resolve orthogonal same-color matches per height layer, allowing upper blocks to drop and chain.
        ReadOnlySpan<(int Dx, int Dy)> dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        bool clearedAny;
        do
        {
            clearedAny = false;
            int maxLayers = 0;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    if (_stacks[x, y].Count > maxLayers) maxLayers = _stacks[x, y].Count;

            var toRemove = new List<(int X, int Y, int Layer)>();
            for (int layer = 0; layer < maxLayers; layer++)
            {
                var visited = new bool[Width, Height];
                var queue = new Queue<(int X, int Y)>();
                for (int x = 0; x < Width; x++)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        if (visited[x, y] || _stacks[x, y].Count <= layer) continue;
                        Wild3PuzzleCell color = _stacks[x, y][layer];
                        if (color is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) continue;

                        var group = new List<(int X, int Y)>();
                        visited[x, y] = true;
                        queue.Enqueue((x, y));
                        while (queue.Count > 0)
                        {
                            var cur = queue.Dequeue();
                            group.Add(cur);
                            foreach (var (dx, dy) in dirs)
                            {
                                int nx = cur.X + dx;
                                int ny = cur.Y + dy;
                                if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) continue;
                                if (visited[nx, ny] || _stacks[nx, ny].Count <= layer || _stacks[nx, ny][layer] != color) continue;
                                visited[nx, ny] = true;
                                queue.Enqueue((nx, ny));
                            }
                        }
                        if (group.Count >= 2)
                            foreach (var (gx, gy) in group) toRemove.Add((gx, gy, layer));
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
                foreach (Wild3PuzzleCell c in _stacks[x, y])
                    if (c is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall)) count++;
        return count;
    }
}
