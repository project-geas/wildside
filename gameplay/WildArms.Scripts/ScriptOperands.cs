// SPDX-License-Identifier: AGPL-3.0-only
using System;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// One operand of an opcode: what it is called and how wide it is. The width is what makes an instruction's length
/// known, so that the machine continues at the right place and a scanner can walk a program without running it.
/// </summary>
/// <param name="Name">What the operand is called.</param>
/// <param name="Width">How many bytes the operand takes.</param>
public readonly record struct ScriptOperand(string Name, int Width)
{
    /// <summary>A signed byte.</summary>
    public static ScriptOperand Int8 => new("int8", 1);

    /// <summary>An unsigned byte.</summary>
    public static ScriptOperand UInt8 => new("uint8", 1);

    /// <summary>A signed little-endian half-word.</summary>
    public static ScriptOperand Int16 => new("int16", 2);

    /// <summary>An unsigned little-endian half-word.</summary>
    public static ScriptOperand UInt16 => new("uint16", 2);

    /// <summary>A signed little-endian word.</summary>
    public static ScriptOperand Int32 => new("int32", 4);

    /// <summary>An unsigned little-endian word.</summary>
    public static ScriptOperand UInt32 => new("uint32", 4);

    /// <summary>
    /// The operands run until the layout's terminator byte, and their length is whatever the program holds. A format
    /// that ends each instruction with a byte of its own is read this way.
    /// </summary>
    public static ScriptOperand Terminated => new("terminated", 0);
}

/// <summary>
/// The operands one opcode takes, in the order the handler reads them. The layout says how many bytes the
/// instruction takes, so that the machine continues after the operands and the scanner finds the next instruction
/// without running the program.
/// <para>
/// A layout may also say that the record ends with a byte of its own. The byte that ends the record is not an
/// operand: a record whose end byte is not the one the layout names holds nothing, and the machine steps over it.
/// </para>
/// </summary>
/// <param name="Operands">The operands, in order.</param>
/// <param name="Terminator">
/// The byte that ends the operands, or zero when the operands are of a known width. A terminated layout's operands
/// are of whatever length the program holds, up to and including the terminator.
/// </param>
/// <param name="EndByte">
/// The byte that ends the record, or zero when the record does not end with a byte of its own. The byte is not an
/// operand; the record's length counts it.
/// </param>
/// <summary>Measures how many operand bytes follow an opcode, or returns a negative value when malformed.</summary>
public delegate int ScriptOperandMeasure(ReadOnlySpan<byte> operands);

public sealed record ScriptOperandLayout(
    ScriptOperand[] Operands,
    byte Terminator = 0,
    byte EndByte = 0,
    ScriptOperandMeasure? Measure = null)
{
    /// <summary>The layout of an opcode that takes no operands.</summary>
    public static ScriptOperandLayout None { get; } = new(Array.Empty<ScriptOperand>(), 0);

    /// <summary>A layout whose operands run until the given byte, which ends them.</summary>
    public static ScriptOperandLayout Until(byte terminator) => new([ScriptOperand.Terminated], terminator);

    /// <summary>A layout whose operand byte length is measured from the bytes following the opcode.</summary>
    public static ScriptOperandLayout Measured(ScriptOperandMeasure measure) => new([ScriptOperand.Terminated], 0, 0, measure);

    /// <summary>Whether the operands run until the layout's terminator or are measured dynamically.</summary>
    public bool IsTerminated => Terminator != 0 || Measure is not null;

    /// <summary>Whether the record ends with a byte of its own.</summary>
    public bool HasEndByte => EndByte != 0;

    /// <summary>How many bytes the operands take, for a layout of known width.</summary>
    public int OperandBytes
    {
        get
        {
            int length = 0;
            foreach (ScriptOperand operand in Operands) length += operand.Width;
            return length;
        }
    }

    /// <summary>How many bytes the whole record takes: the opcode, the operands and the byte that ends it.</summary>
    public int Length => OperandBytes + (HasEndByte ? 1 : 0);

    /// <summary>
    /// How many bytes the instruction's operands take, given the bytes that follow the opcode. For a terminated
    /// layout that is the length up to and including the terminator; for the others it is the layout's own width.
    /// </summary>
    public int LengthOf(ReadOnlySpan<byte> operands)
    {
        if (Measure is not null) return Measure(operands);
        if (Terminator == 0) return Length;
        for (int at = 0; at < operands.Length; at++)
            if (operands[at] == Terminator) return at + 1;
        return operands.Length;
    }
}
