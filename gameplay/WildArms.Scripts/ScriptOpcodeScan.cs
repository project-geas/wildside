// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// One opcode's use in one program: how often the program uses it, where it occurs and whether the interpreter
/// implements it.
/// </summary>
/// <param name="Opcode">The opcode's byte.</param>
/// <param name="Name">What the opcode is called.</param>
/// <param name="Count">How often the program uses the opcode.</param>
/// <param name="Implemented">Whether the interpreter has a handler for the opcode.</param>
/// <param name="Addresses">The script addresses the opcode occurs at.</param>
public sealed record ScriptOpcodeUsage(
    byte Opcode,
    string Name,
    int Count,
    bool Implemented,
    IReadOnlyList<uint> Addresses);

/// <summary>
/// What a scan of one program found: the opcodes the program uses, whether the walk reached the end of the program
/// and whether every opcode the program uses is implemented.
/// </summary>
public sealed class ScriptOpcodeScan
{
    /// <summary>The opcodes the program uses, in the order of their bytes.</summary>
    public IReadOnlyList<ScriptOpcodeUsage> Usages { get; }

    /// <summary>Whether the walk reached the end of the program.</summary>
    public bool Complete { get; }

    /// <summary>Where the walk stopped, when it did not reach the end of the program.</summary>
    public uint StoppedAt { get; }

    public ScriptOpcodeScan(IReadOnlyList<ScriptOpcodeUsage> usages, bool complete, uint stoppedAt)
    {
        Usages = usages;
        Complete = complete;
        StoppedAt = stoppedAt;
    }

    /// <summary>Whether every opcode the program uses is implemented.</summary>
    public bool EveryOpcodeImplemented
    {
        get
        {
            foreach (ScriptOpcodeUsage usage in Usages)
                if (!usage.Implemented) return false;
            return true;
        }
    }
}
