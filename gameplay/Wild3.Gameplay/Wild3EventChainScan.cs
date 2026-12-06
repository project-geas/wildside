// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// What the disc's chain bodies of one image use: every kind of record they hold, how many of each the disc's own
/// grammar reads, how many the walk stops at, and how many bodies the walk runs to the end of.
/// <para>
/// This is the measure of the chain grammar's progress over the disc's own data, the same measure the interpreter
/// keeps over the disc's programs: what the disc uses, how much of it the game reads, and where it stops.
/// </para>
/// </summary>
/// <param name="Kinds">The kinds the chain bodies use, in the order of their bytes.</param>
/// <param name="Bodies">How many chain bodies the image holds.</param>
/// <param name="Read">How many records the disc's own grammar reads over the chain bodies.</param>
/// <param name="Stopped">How many chain bodies the walk stops in.</param>
public sealed record Wild3EventChainScan(
    IReadOnlyList<Wild3EventKindUsage> Kinds,
    int Bodies,
    int Read,
    int Stopped);
