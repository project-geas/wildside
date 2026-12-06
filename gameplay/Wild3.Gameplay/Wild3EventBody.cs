// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One body: the script a thing of the stage's event data names.
/// <para>
/// A thing of the form 0B 14 10 and a number and an address names its own body at that address, and the body runs
/// to the byte before the next thing's record, where the byte 0x00 ends it. The body's records are the disc's own
/// records: a record opens with an opcode and carries the operands that opcode takes.
/// </para>
/// <para>
/// The body a thing names is the thing's own script: the opcode of a program names the thing, and the thing's body
/// says what that opcode does.
/// </para>
/// </summary>
/// <param name="Address">The address the body stands at.</param>
/// <param name="End">The address the body's own end marker stands at.</param>
/// <param name="Records">The records the body holds, in the order the disc writes them.</param>
/// <param name="Complete">Whether the disc's own grammar read the whole body.</param>
/// <param name="StoppedOpcode">The opcode the walk stopped at, when it did not read the whole body.</param>
public sealed record Wild3EventBody(
    uint Address,
    uint End,
    IReadOnlyList<Wild3EventBodyRecord> Records,
    bool Complete,
    byte StoppedOpcode);
