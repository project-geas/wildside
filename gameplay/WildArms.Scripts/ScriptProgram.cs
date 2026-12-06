// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// One program the interpreter runs: the stage's or scene's script bytes, where they are loaded in memory, the
/// entries the game may start it from and the program it starts with.
/// </summary>
/// <param name="Interpreter">The interpreter that runs this program, named in a fault.</param>
/// <param name="Name">The program's own name, named in a fault.</param>
/// <param name="Origin">The address the program's code is loaded at.</param>
/// <param name="Code">The program's bytes.</param>
/// <param name="Entries">The offsets of the entries the game may start the program from, in entry order.</param>
/// <param name="Init">The offset of the program the interpreter runs first.</param>
public sealed class ScriptProgram(
    string interpreter,
    string name,
    uint origin,
    ReadOnlyMemory<byte> code,
    IReadOnlyList<int> entries,
    int init)
{
    public string Interpreter { get; } = interpreter;
    public string Name { get; } = name;
    public uint Origin { get; } = origin;
    public ReadOnlyMemory<byte> Code { get; } = code;
    public IReadOnlyList<int> Entries { get; } = entries;
    public int Init { get; } = init;

    public int Length => Code.Length;

    /// <summary>True when the address lies in this program's code.</summary>
    public bool Contains(uint address) => address >= Origin && address - Origin < (uint)Code.Length;

    /// <summary>The code offset an address names.</summary>
    public int OffsetOf(uint address)
    {
        if (!Contains(address)) throw new ScriptFaultException(Interpreter, Name, 0, "address", address, -1, []);
        return (int)(address - Origin);
    }

    /// <summary>The address a code offset names.</summary>
    public uint AddressOf(int offset)
    {
        if (offset < 0 || offset > Code.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        return Origin + (uint)offset;
    }
}
