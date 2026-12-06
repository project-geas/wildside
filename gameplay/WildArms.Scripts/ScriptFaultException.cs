// SPDX-License-Identifier: AGPL-3.0-only
using System;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// The fault an interpreter stops with. It names the interpreter, the program, the opcode, the bytes that followed
/// the opcode and the script address, so that an instruction the interpreter does not implement can be found from
/// the fault alone, wherever it appears on the disc.
/// </summary>
public sealed class ScriptFaultException : Exception
{
    public ScriptFaultException(string interpreter, string program, byte opcode, string opcodeName, uint address, int offset, byte[] operands)
        : base($"{interpreter} {program}: opcode 0x{opcode:X2} ({opcodeName}) at {address:X8}, operands {Describe(operands)}")
    {
        Interpreter = interpreter;
        Program = program;
        Opcode = opcode;
        OpcodeName = opcodeName;
        Address = address;
        Offset = offset;
        Operands = operands;
    }

    /// <summary>The interpreter that ran the instruction.</summary>
    public string Interpreter { get; }

    /// <summary>The program the instruction is in.</summary>
    public string Program { get; }

    /// <summary>The opcode byte.</summary>
    public byte Opcode { get; }

    /// <summary>What the opcode is called, or "unimplemented" when the interpreter has no handler for it.</summary>
    public string OpcodeName { get; }

    /// <summary>The script address of the instruction.</summary>
    public uint Address { get; }

    /// <summary>The offset of the instruction within the program, or -1 when it has none.</summary>
    public int Offset { get; }

    /// <summary>The bytes that followed the opcode.</summary>
    public byte[] Operands { get; }

    private static string Describe(byte[] operands) =>
        operands.Length == 0 ? "none" : string.Join(" ", Array.ConvertAll(operands, value => value.ToString("X2")));
}
