// SPDX-License-Identifier: AGPL-3.0-only
namespace Wol.Games.Wild3;

/// <summary>
/// One kind of record in a cell's own script: the word that ends the records of that kind, how many of them the disc's
/// cells hold, how many corners those records name and how many cells hold them.
/// <para>
/// The word that ends a record is a kind and a flag of the disc's own: its low byte is one of the flags the disc
/// writes at the corners of its cells, and its high byte says what the record is.
/// </para>
/// </summary>
/// <param name="Kind">The word that ends the records of this kind.</param>
/// <param name="Records">How many records of this kind the disc's cells hold.</param>
/// <param name="Corners">How many corners those records name.</param>
/// <param name="Cells">How many cells hold a record of this kind.</param>
public sealed record Wild3StageLinkKind(ushort Kind, int Records, int Corners, int Cells);
