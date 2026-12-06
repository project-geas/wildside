// SPDX-License-Identifier: AGPL-3.0-only
namespace Wol.Games.Wild3;

/// <summary>
/// One record of a body: where the record stands in the stage's event data and the opcode the record opens with.
/// <para>
/// The record's opcode is the byte the record opens with. The disc's own vocabulary holds the same numbers in its
/// programs and in the bodies of its things, so an opcode names the same thing in both.
/// </para>
/// </summary>
/// <param name="Address">The address the record stands at.</param>
/// <param name="Opcode">The opcode the record opens with.</param>
public readonly record struct Wild3EventBodyRecord(uint Address, byte Opcode);
