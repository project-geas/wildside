// SPDX-License-Identifier: AGPL-3.0-only
using System;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// Reads a program's operands. One reader per instruction: it starts after the opcode byte and is where the operand
/// decoding happens, so that every handler reads its operands the same way. The reader stops at the end of the
/// instruction's declared operands, so a handler that reads past them is a fault rather than a wrong program counter.
/// </summary>
/// <param name="program">The program the instruction is in.</param>
/// <param name="offset">The offset the reader starts at, just after the opcode byte.</param>
/// <param name="limit">The offset the instruction's operands end at.</param>
public sealed class ScriptReader(ScriptProgram program, int offset, int limit)
{
    private readonly ScriptProgram _program = program;
    private readonly int _limit = limit;

    private ReadOnlySpan<byte> Code => _program.Code.Span;

    /// <summary>The offset the reader is at, within the program's code.</summary>
    public int Offset { get; private set; } = offset;

    /// <summary>The address the reader is at.</summary>
    public uint Address => _program.AddressOf(Offset);

    private void Need(int count)
    {
        if (Offset < 0 || Offset + count > _limit)
            throw new ScriptFaultException(_program.Interpreter, _program.Name, 0, "operand",
                _program.AddressOf(Math.Min(Offset, Code.Length)), Offset, []);
    }

    /// <summary>How many operand bytes remain to be read in this instruction.</summary>
    public int Remaining => _limit - Offset;

    public byte ReadByte()
    {
        Need(1);
        return Code[Offset++];
    }

    public sbyte ReadSByte() => (sbyte)ReadByte();

    public uint ReadUInt24()
    {
        Need(3);
        uint value = (uint)(Code[Offset] | (Code[Offset + 1] << 8) | (Code[Offset + 2] << 16));
        Offset += 3;
        return value;
    }

    public ushort ReadUInt16()
    {
        Need(2);
        ushort value = (ushort)(Code[Offset] | (Code[Offset + 1] << 8));
        Offset += 2;
        return value;
    }

    public short ReadInt16() => (short)ReadUInt16();

    public uint ReadUInt32()
    {
        Need(4);
        uint value = (uint)(Code[Offset] | (Code[Offset + 1] << 8) | (Code[Offset + 2] << 16) | (Code[Offset + 3] << 24));
        Offset += 4;
        return value;
    }

    public int ReadInt32() => (int)ReadUInt32();

    /// <summary>Skips <paramref name="count"/> bytes, for an operand the handler does not read.</summary>
    public void Skip(int count)
    {
        Need(count);
        Offset += count;
    }

    /// <summary>Reads <paramref name="count"/> bytes without copying them.</summary>
    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        Need(count);
        ReadOnlySpan<byte> value = Code.Slice(Offset, count);
        Offset += count;
        return value;
    }
}
