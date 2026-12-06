// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>Where a running program is.</summary>
public enum ScriptStatus
{
    /// <summary>No program is running.</summary>
    Idle,
    /// <summary>The program is running and may be run again.</summary>
    Running,
    /// <summary>The program is waiting for the world and will be run again when it is ready.</summary>
    Waiting,
    /// <summary>The program has ended.</summary>
    Finished,
}

/// <summary>
/// One frame of a subroutine call: where the call returns to and which subroutine it entered.
/// </summary>
/// <param name="ReturnOffset">The offset the call returns to.</param>
/// <param name="TargetOffset">The offset of the subroutine the call entered.</param>
public readonly record struct ScriptFrame(int ReturnOffset, int TargetOffset);

/// <summary>
/// The interpreter: it runs one program at a time, decodes each opcode once and runs the one handler for it. It
/// owns the program counter, the call frames, the script's variables and the instruction budget that keeps one
/// frame's work bounded; everything else the program reaches belongs to the host.
/// </summary>
public sealed class ScriptMachine(IWildArmsHost host, ScriptVariables variables, ScriptOpcodeTable opcodes, int instructionBudget)
{
    private readonly List<ScriptFrame> _frames = [];

    /// <summary>The world the program asks for what it needs.</summary>
    public IWildArmsHost Host { get; } = host;

    /// <summary>The script's variables.</summary>
    public ScriptVariables Variables { get; } = variables;

    /// <summary>The opcode table this interpreter runs programs with.</summary>
    public ScriptOpcodeTable Opcodes { get; } = opcodes;

    /// <summary>How many instructions one run may execute before it gives the frame back.</summary>
    public int InstructionBudget { get; } = instructionBudget;

    /// <summary>Where the running program is.</summary>
    public ScriptStatus Status { get; private set; } = ScriptStatus.Idle;

    /// <summary>The running program, when there is one.</summary>
    public ScriptProgram? Program { get; private set; }

    /// <summary>The offset the running program is at.</summary>
    public int ProgramCounter { get; private set; }

    /// <summary>The subroutine calls the running program is inside.</summary>
    public IReadOnlyList<ScriptFrame> Frames => _frames;

    /// <summary>How deep the running program is in subroutine calls.</summary>
    public int Depth => _frames.Count;

    /// <summary>Cumulative count of instructions executed by this machine across all runs.</summary>
    public long TotalInstructionsExecuted { get; private set; }

    /// <summary>Optional pre-fetch program counter hook (e.g. for loop-end wrapping before opcode decode).</summary>
    public Func<int, int>? BeforeFetch { get; set; }

    /// <summary>Starts a program at one of its entries.</summary>
    public void Start(ScriptProgram program, int entry)
    {
        if (entry < 0 || entry >= program.Code.Length)
            throw new ScriptFaultException(program.Interpreter, program.Name, 0, "entry", program.AddressOf(entry), entry, []);
        Program = program;
        ProgramCounter = entry;
        Status = ScriptStatus.Running;
        _frames.Clear();
    }

    /// <summary>Starts a program at its own init program.</summary>
    public void Start(ScriptProgram program) => Start(program, program.Init);

    /// <summary>
    /// Runs the program until the instruction budget is spent, the program waits or the program ends. The budget is
    /// what keeps one frame's work bounded; a program that spends it is run again on the next frame.
    /// </summary>
    public ScriptStatus Run()
    {
        if (Program is not { } program || Status is ScriptStatus.Finished or ScriptStatus.Idle) return Status;
        Status = ScriptStatus.Running;
        int budget = InstructionBudget;
        while (budget > 0)
        {
            budget--;
            if (!Step(program)) break;
            TotalInstructionsExecuted++;
        }
        return Status;
    }

    /// <summary>Runs one instruction. Returns false when the program is no longer running.</summary>
    private bool Step(ScriptProgram program)
    {
        if (BeforeFetch is { } beforeFetch) ProgramCounter = beforeFetch(ProgramCounter);
        if (ProgramCounter < 0 || ProgramCounter >= program.Code.Length)
        {
            Finish();
            return false;
        }
        int instruction = ProgramCounter;
        byte opcode = program.Code.Span[ProgramCounter];
        ScriptOperandLayout? layout = Opcodes.LayoutOf(opcode);
        // The instruction's length comes from the opcode's declared operands, so that every handler continues at the
        // same place whatever it reads.
        int operands = layout?.LengthOf(program.Code.Span[(instruction + 1)..]) ?? 0;
        if (operands < 0)
            throw new ScriptFaultException(Opcodes.Interpreter, program.Name, opcode, Opcodes.NameOf(opcode),
                program.AddressOf(instruction), instruction, ReadOperands(program, instruction + 1, null));
        int fallThrough = instruction + 1 + operands;
        // A record that ends with a byte of its own holds nothing when that byte is not the one the opcode declares:
        // the disc leaves such a slot empty, and the machine steps over it.
        if (layout is { HasEndByte: true } && fallThrough <= program.Code.Length
            && program.Code.Span[fallThrough - 1] != layout.EndByte)
        {
            ProgramCounter = fallThrough;
            return Status == ScriptStatus.Running;
        }
        if (!Opcodes.TryGet(opcode, out var handler))
            // The fault names the operands the opcode declares, or the four bytes that follow it when the
            // interpreter does not know the opcode's shape yet.
            throw new ScriptFaultException(Opcodes.Interpreter, program.Name, opcode, Opcodes.NameOf(opcode),
                program.AddressOf(instruction), instruction, ReadOperands(program, instruction + 1, layout));
        int limit = fallThrough - (layout is { Terminator: not 0 } or { HasEndByte: true } ? 1 : 0);
        var reader = new ScriptReader(program, instruction + 1, limit);
        var context = new ScriptContext(this, program, reader, Host, Variables, opcode, Opcodes.NameOf(opcode),
            (int)program.AddressOf(instruction), fallThrough);
        handler(context);
        ProgramCounter = context.NextOffset;
        return Status == ScriptStatus.Running;
    }

    /// <summary>
    /// The bytes that follow an opcode, as a fault names them: the operands the opcode declares, or the four bytes
    /// that follow it when the interpreter does not know the opcode's shape yet. A terminated layout's operands run
    /// until the terminator, so the fault names them with the terminator that ends them.
    /// </summary>
    private static byte[] ReadOperands(ScriptProgram program, int offset, ScriptOperandLayout? layout)
    {
        int count = layout switch
        {
            null => 4,
            { IsTerminated: true } => Math.Max(0, layout.LengthOf(program.Code.Span[offset..])),
            _ => layout.OperandBytes,
        };
        int read = Math.Min(count, Math.Max(0, program.Code.Length - offset));
        var operands = new byte[read];
        program.Code.Span.Slice(offset, read).CopyTo(operands);
        return operands;
    }

    /// <summary>Records a subroutine call and enters the subroutine.</summary>
    internal void PushFrame(int returnOffset, int targetOffset)
    {
        _frames.Add(new ScriptFrame(returnOffset, targetOffset));
        ProgramCounter = targetOffset;
    }

    /// <summary>Leaves the innermost subroutine and returns where it was called from.</summary>
    internal int PopFrame()
    {
        int index = _frames.Count - 1;
        ScriptFrame frame = _frames[index];
        _frames.RemoveAt(index);
        return frame.ReturnOffset;
    }

    /// <summary>The program waits for the world.</summary>
    internal void Wait() => Status = ScriptStatus.Waiting;

    /// <summary>Clears all subroutine call frames.</summary>
    internal void ClearFrames() => _frames.Clear();

    /// <summary>The program has ended.</summary>
    internal void Finish() => Status = ScriptStatus.Finished;
}
