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

/// <summary>
/// Godot-free state machine for Wild Arms 3's 20 Filgaia Millennium Puzzles: push colored blocks across a
/// 6x6 chamber so that two or more matching blocks touch orthogonally to clear them all before time expires.
/// </summary>
public sealed class Wild3MillenniumPuzzle
{
    public const int PuzzleCount = 20;
    public const int GridSize = 6;

    private readonly Wild3PuzzleCell[,] _grid = new Wild3PuzzleCell[GridSize, GridSize];

    /// <summary>Zero-based Filgaia Millennium Puzzle index (0..19).</summary>
    public int PuzzleIndex { get; }

    /// <summary>Remaining time in seconds before the chamber resets.</summary>
    public float RemainingSeconds { get; private set; }

    /// <summary>Total block pushes performed in the current attempt.</summary>
    public int Moves { get; private set; }

    /// <summary>True once every colored block in the chamber has been cleared.</summary>
    public bool Solved { get; private set; }

    /// <summary>Number of colored blocks currently remaining on the grid.</summary>
    public int RemainingBlocks { get; private set; }

    public Wild3MillenniumPuzzle(int puzzleIndex)
    {
        PuzzleIndex = Math.Clamp(puzzleIndex, 0, PuzzleCount - 1);
        Reset();
    }

    /// <summary>Reads the cell at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public Wild3PuzzleCell CellAt(int x, int y) =>
        x >= 0 && x < GridSize && y >= 0 && y < GridSize ? _grid[x, y] : Wild3PuzzleCell.Wall;

    /// <summary>Resets the chamber to its initial deterministic layout for <see cref="PuzzleIndex"/>.</summary>
    public void Reset()
    {
        Array.Clear(_grid);
        Moves = 0;
        Solved = false;
        RemainingSeconds = Math.Max(45f, 120f - PuzzleIndex * 3f);

        // Deterministic, guaranteed-solvable paired block layouts scaled by puzzle tier (2..4 color pairs).
        int colorPairs = Math.Clamp(2 + PuzzleIndex / 6, 2, 4);
        var colors = new[] { Wild3PuzzleCell.Red, Wild3PuzzleCell.Blue, Wild3PuzzleCell.Green, Wild3PuzzleCell.Yellow };
        for (int c = 0; c < colorPairs; c++)
        {
            int row = (c + PuzzleIndex) % (GridSize - 2) + 1;
            int colA = 1;
            int colB = GridSize - 2;
            if (_grid[colA, row] != Wild3PuzzleCell.Empty) row = (row + 1) % (GridSize - 2) + 1;
            _grid[colA, row] = colors[c];
            _grid[colB, row] = colors[c];
        }
        if (PuzzleIndex >= 5)
            _grid[GridSize / 2, 0] = Wild3PuzzleCell.Wall;
        if (PuzzleIndex >= 12)
            _grid[GridSize / 2, GridSize - 1] = Wild3PuzzleCell.Wall;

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
    /// Pushes the colored block at (<paramref name="x"/>, <paramref name="y"/>) one step in (<paramref name="dx"/>, <paramref name="dy"/>),
    /// then clears any orthogonally connected groups of 2+ matching blocks.
    /// </summary>
    public bool PushBlock(int x, int y, int dx, int dy)
    {
        if (Solved || Math.Abs(dx) + Math.Abs(dy) != 1) return false;
        Wild3PuzzleCell block = CellAt(x, y);
        if (block is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) return false;
        int nx = x + dx;
        int ny = y + dy;
        if (CellAt(nx, ny) != Wild3PuzzleCell.Empty) return false;

        _grid[x, y] = Wild3PuzzleCell.Empty;
        _grid[nx, ny] = block;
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
        world.AddGella(500 + PuzzleIndex * 250);
        world.SetItemCount(Wild3ItemIds.GimelCoin, world.GetItemCount(Wild3ItemIds.GimelCoin) + 1);
        return true;
    }

    private void ResolveMatches()
    {
        var visited = new bool[GridSize, GridSize];
        var toClear = new List<(int X, int Y)>();
        var queue = new Queue<(int X, int Y)>();
        ReadOnlySpan<(int Dx, int Dy)> dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];

        for (int x = 0; x < GridSize; x++)
        {
            for (int y = 0; y < GridSize; y++)
            {
                Wild3PuzzleCell color = _grid[x, y];
                if (visited[x, y] || color is Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall) continue;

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
                        if (nx < 0 || nx >= GridSize || ny < 0 || ny >= GridSize) continue;
                        if (visited[nx, ny] || _grid[nx, ny] != color) continue;
                        visited[nx, ny] = true;
                        queue.Enqueue((nx, ny));
                    }
                }
                if (group.Count >= 2) toClear.AddRange(group);
            }
        }
        foreach (var (cx, cy) in toClear) _grid[cx, cy] = Wild3PuzzleCell.Empty;
    }

    private int CountColoredBlocks()
    {
        int count = 0;
        for (int x = 0; x < GridSize; x++)
            for (int y = 0; y < GridSize; y++)
                if (_grid[x, y] is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall)) count++;
        return count;
    }
}
