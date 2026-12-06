// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One kind of record as the disc's chain bodies use it: how often the chain bodies hold a record of that kind,
/// how often the disc's own grammar reads one, how often the walk stops at one, and where the records stand.
/// <para>
/// The kind is the byte a record opens with. The disc's chain bodies use a good many kinds, and the grammar
/// explains some of them and not others: a kind the grammar reads is a kind whose length the disc's own framing
/// says, and a kind the walk stops at is a kind the framing does not yet say.
/// </para>
/// </summary>
/// <param name="Kind">The byte the record opens with.</param>
/// <param name="Count">How often the chain bodies hold a record of this kind.</param>
/// <param name="Read">How often the disc's own grammar reads a record of this kind.</param>
/// <param name="Stopped">How often the walk stops at a record of this kind.</param>
/// <param name="Addresses">The addresses the records of this kind stand at.</param>
public sealed record Wild3EventKindUsage(
    byte Kind,
    int Count,
    int Read,
    int Stopped,
    IReadOnlyList<uint> Addresses);
