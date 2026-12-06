// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// What the disc's own cell scripts hold: every kind of record they use, how many records of each kind the disc's
/// cells hold, how many cells hold them, and the flags the disc writes at the corners of its cells.
/// <para>
/// This is the measure of the cell scripts over the disc's own stages, the way the interpreter keeps its measure over
/// the disc's programs and the event data keeps its measure over the disc's chain bodies.
/// </para>
/// </summary>
/// <param name="Kinds">Every kind of record the disc's cell scripts use.</param>
/// <param name="Regions">How many of the disc's stage regions hold cells.</param>
/// <param name="Cells">How many cells the disc's regions hold.</param>
/// <param name="Records">How many records the disc's cell scripts hold.</param>
/// <param name="Flags">The flags the disc writes at the corners of its cells.</param>
public sealed record Wild3StageLinkScan(
    IReadOnlyList<Wild3StageLinkKind> Kinds,
    int Regions,
    int Cells,
    int Records,
    IReadOnlyList<byte> Flags);
