// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One list of the disc's own numbers: the numbers a stage writes in a run, and where the run begins.
/// <para>
/// The disc writes a list as three bytes and then the numbers: the byte 0x13, the byte 0x12 and the byte 0x10, and
/// then the numbers themselves, each of them two bytes. Every number after the first is written the same way, with
/// the byte 0x12 and the byte 0x10 before it, so a list is the byte 0x13 and then a run of the disc's own numbers.
/// </para>
/// <para>
/// The numbers are the disc's own sixteen-bit words. The disc writes some of them as whole numbers and some as
/// signed ones: the word 0xFFFF is the disc's way of writing minus one, and the word 0xFFF0 is its way of writing
/// minus sixteen.
/// </para>
/// <para>
/// The stage's own table of things holds a thousand and fifteen lists of numbers for one stage and two hundred and
/// thirty-nine for another. The lists of a chain hold the places the chain's things stand at: the seven-number list
/// is a place, its first three numbers are the height and the two directions of the plan, the next three are the
/// links the place has, and the last is the number of the thing that stands there.
/// </para>
/// </summary>
/// <param name="Address">The address the list begins at.</param>
/// <param name="Values">The numbers, as the disc writes them.</param>
public sealed record Wild3EventNumbers(uint Address, IReadOnlyList<ushort> Values);
