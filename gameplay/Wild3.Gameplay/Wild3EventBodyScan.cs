// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// What the disc's bodies of one image use: every opcode they hold, how many of each the disc's own grammar reads,
/// how many the walk stops at, and how many bodies the walk runs to the end of.
/// <para>
/// This is the measure of the body's grammar over the disc's own data, the same measure the interpreter keeps over
/// the disc's programs: what the disc uses, how much of it the game reads, and where it stops.
/// </para>
/// </summary>
/// <param name="Opcodes">The opcodes the bodies use, in the order of their bytes.</param>
/// <param name="Bodies">How many bodies the image holds.</param>
/// <param name="Read">How many records the disc's own grammar reads over the bodies.</param>
/// <param name="Stopped">How many bodies the walk stops in.</param>
public sealed record Wild3EventBodyScan(
    IReadOnlyList<Wild3EventBodyKindUsage> Opcodes,
    int Bodies,
    int Read,
    int Stopped);
