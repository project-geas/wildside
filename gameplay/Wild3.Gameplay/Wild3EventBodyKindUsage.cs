// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One opcode as the disc's bodies use it: how often the bodies hold a record of that opcode, how often the disc's
/// own grammar reads one, how often the walk stops at one, and where the records stand.
/// <para>
/// An opcode the grammar reads is an opcode whose length the disc's own framing says, and an opcode the walk stops
/// at is an opcode the framing does not yet say.
/// </para>
/// </summary>
/// <param name="Opcode">The byte the record opens with.</param>
/// <param name="Count">How often the bodies hold a record of this opcode.</param>
/// <param name="Read">How often the disc's own grammar reads a record of this opcode.</param>
/// <param name="Stopped">How often the walk stops at a record of this opcode.</param>
/// <param name="Addresses">The addresses the records of this opcode stand at.</param>
public sealed record Wild3EventBodyKindUsage(
    byte Opcode,
    int Count,
    int Read,
    int Stopped,
    IReadOnlyList<uint> Addresses);
