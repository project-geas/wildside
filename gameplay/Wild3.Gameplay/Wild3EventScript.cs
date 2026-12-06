// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3;

/// <summary>
/// One instruction of the disc's stage program: the opcode, the two bytes that follow it and the address the
/// instruction sits at in the event data.
/// </summary>
/// <param name="Opcode">The opcode byte.</param>
/// <param name="First">The first operand byte.</param>
/// <param name="Second">The second operand byte.</param>
/// <param name="Address">The address the instruction sits at.</param>
public readonly record struct Wild3EventInstruction(byte Opcode, byte First, byte Second, uint Address)
{
    /// <summary>How many operand bytes the instruction takes.</summary>
    public int OperandCount => 2;
}

/// <summary>
/// The disc's stage program: the instructions of the event data's stage script.
/// <para>
/// The framing is the disc's own, and it is the same for every program on the disc: the program is a run of
/// four-byte slots, and a slot is a record of four bytes — the opcode, the two operand bytes the opcode takes, and
/// the byte that ends the record, which is 0x7F. Every program on the disc is exactly 256 slots long, and every
/// opcode takes exactly two operand bytes.
/// <para>
/// The disc leaves some slots empty: a slot the disc wrote nothing in holds four zero bytes, and the byte that
/// ends such a slot is 0x00 rather than 0x7F. An empty slot holds no instruction, and the interpreter steps over
/// it. The world map's own program holds five empty slots and the other programs hold one each.
/// <para>
/// What the opcodes mean is not established. The disc's stage programs use opcode bytes 0x00 to 0xAE, and no byte
/// of any program on the disc lies outside that range. In the world map's own image the opcode byte is the index
/// of the thing it names, and the operand bytes are indexes of the same table; the tables of the other images do
/// not always reach as far as the opcodes their programs use, so an opcode is not always the number of a thing.
/// </para>
/// </summary>
public sealed class Wild3EventScript
{
    /// <summary>The byte that ends a record.</summary>
    public const byte RecordEnd = 0x7F;

    /// <summary>How many bytes one record takes: the opcode, two operand bytes and the byte that ends it.</summary>
    public const int RecordBytes = 4;

    /// <summary>How many operand bytes one record takes.</summary>
    public const int OperandBytes = 2;

    /// <summary>How many slots a program holds: every program on the disc is this long.</summary>
    public const int Slots = 256;

    /// <summary>The opcode that opens a program's own header record.</summary>
    public const byte HeaderOpcode = 0xDF;

    /// <summary>The last opcode the disc's stage programs use: 0xAE.</summary>
    public const byte LastOpcode = 0xAE;

    /// <summary>
    /// The operands every opcode of the disc's programs takes: two bytes, and the byte that ends the record.
    /// </summary>
    public static ScriptOperandLayout OperandLayout { get; } =
        new([ScriptOperand.UInt8, ScriptOperand.UInt8], 0, RecordEnd);

    /// <summary>The program's bytes: every slot, and nothing after the last one.</summary>
    public ReadOnlyMemory<byte> Code { get; }

    /// <summary>The address the program is loaded at.</summary>
    public uint Origin { get; }

    /// <summary>The instructions, in the order the disc gives them. The slots the disc left empty hold none.</summary>
    public IReadOnlyList<Wild3EventInstruction> Instructions { get; }

    /// <summary>The address the program ends at.</summary>
    public uint End => Origin + (uint)Code.Length;

    /// <summary>Reads the program out of the image, starting at <paramref name="origin"/>.</summary>
    public Wild3EventScript(ReadOnlyMemory<byte> image, uint origin)
    {
        Origin = origin;
        var bytes = image.Span;
        var instructions = new List<Wild3EventInstruction>();
        int at = 0;
        while (at + RecordBytes <= bytes.Length)
        {
            ReadOnlySpan<byte> slot = bytes.Slice(at, RecordBytes);
            // A slot the disc wrote nothing in ends with a zero byte rather than with the byte that ends a record.
            if (slot[RecordBytes - 1] == RecordEnd)
                instructions.Add(new Wild3EventInstruction(slot[0], slot[1], slot[2], origin + (uint)at));
            at += RecordBytes;
        }
        Instructions = instructions;
        Code = image.Slice(0, at);
    }
}
