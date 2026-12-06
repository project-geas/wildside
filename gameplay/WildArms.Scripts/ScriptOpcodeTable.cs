// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>Runs one instruction of a program.</summary>
public delegate void ScriptOpcodeHandler(ScriptContext context);

/// <summary>
/// One interpreter's opcode table: one handler per opcode, registered once. A second handler for an opcode is a
/// defect and is refused, so that an opcode is implemented exactly once and applies to every program the
/// interpreter runs.
/// <para>
/// Every opcode also carries the operands it takes. The operands say how long an instruction is, which is what lets
/// the machine continue at the right place and lets the scanner walk a program and list the opcodes it uses.
/// </para>
/// </summary>
public sealed class ScriptOpcodeTable(string interpreter)
{
    private readonly ScriptOpcodeHandler?[] _handlers = new ScriptOpcodeHandler[256];
    private readonly ScriptOperandLayout?[] _layouts = new ScriptOperandLayout?[256];
    private readonly string[] _names = new string[256];

    /// <summary>The interpreter's name, named in a fault.</summary>
    public string Interpreter { get; } = interpreter;

    /// <summary>Declares an opcode: its name and the operands it takes.</summary>
    /// <remarks>
    /// An opcode may be declared before its handler is written: the scanner needs an opcode's operands to find the
    /// next instruction, whether or not the interpreter runs the opcode yet.
    /// </remarks>
    public void Declare(byte opcode, string name, ScriptOperandLayout operands)
    {
        if (_names[opcode] is not null)
            throw new InvalidOperationException($"{Interpreter}: opcode 0x{opcode:X2} is already declared ({_names[opcode]}).");
        _names[opcode] = name;
        _layouts[opcode] = operands;
    }

    /// <summary>Registers the handler for one opcode and declares the opcode with it.</summary>
    public void Register(byte opcode, string name, ScriptOperandLayout operands, ScriptOpcodeHandler handler)
    {
        if (_handlers[opcode] is not null)
            throw new InvalidOperationException($"{Interpreter}: opcode 0x{opcode:X2} already has a handler ({_names[opcode]}).");
        Declare(opcode, name, operands);
        _handlers[opcode] = handler;
    }

    /// <summary>Gives a declared opcode its handler.</summary>
    public void Implement(byte opcode, ScriptOpcodeHandler handler)
    {
        if (_handlers[opcode] is not null)
            throw new InvalidOperationException($"{Interpreter}: opcode 0x{opcode:X2} already has a handler ({_names[opcode]}).");
        if (_names[opcode] is null)
            throw new InvalidOperationException($"{Interpreter}: opcode 0x{opcode:X2} is not declared.");
        _handlers[opcode] = handler;
    }

    /// <summary>The handler for an opcode, when the interpreter implements it.</summary>
    public bool TryGet(byte opcode, out ScriptOpcodeHandler handler)
    {
        if (_handlers[opcode] is { } found)
        {
            handler = found;
            return true;
        }
        handler = null!;
        return false;
    }

    /// <summary>What an opcode is called, or "unimplemented" when the interpreter does not know the opcode.</summary>
    public string NameOf(byte opcode) => _names[opcode] ?? "unimplemented";

    /// <summary>The operands an opcode takes, when the interpreter knows them.</summary>
    public ScriptOperandLayout? LayoutOf(byte opcode) => _layouts[opcode];

    /// <summary>The opcodes the interpreter implements.</summary>
    public IReadOnlyList<byte> Implemented
    {
        get
        {
            var implemented = new List<byte>();
            for (int opcode = 0; opcode < _handlers.Length; opcode++)
                if (_handlers[opcode] is not null) implemented.Add((byte)opcode);
            return implemented;
        }
    }

    /// <summary>
    /// Walks a program and lists the opcodes it uses: how often each occurs, where it occurs and whether the
    /// interpreter implements it. The walk stops at the first opcode the interpreter has not declared, because
    /// without that opcode's operands the next instruction cannot be found. The opcodes are listed in the order of
    /// their bytes.
    /// </summary>
    public ScriptOpcodeScan Scan(ScriptProgram program)
    {
        var counts = new int[256];
        var addresses = new List<uint>[256];
        bool complete = Walk(program, counts, addresses, out uint stoppedAt);
        return Build(counts, addresses, complete, stoppedAt);
    }

    /// <summary>
    /// Walks every program the disc holds and lists the opcodes they use together: how often each occurs across all
    /// of them, where it occurs and whether the interpreter implements it. The walk of each program stops at the
    /// first opcode the interpreter has not declared, because without that opcode's operands the next instruction
    /// cannot be found.
    /// </summary>
    public ScriptOpcodeScan Scan(IReadOnlyList<ScriptProgram> programs)
    {
        var counts = new int[256];
        var addresses = new List<uint>[256];
        bool complete = true;
        uint stoppedAt = 0;
        foreach (ScriptProgram program in programs)
        {
            bool walked = Walk(program, counts, addresses, out uint stopped);
            if (walked) continue;
            complete = false;
            if (stoppedAt == 0) stoppedAt = stopped;
        }
        return Build(counts, addresses, complete, stoppedAt);
    }

    /// <summary>Walks one program, counting the opcodes it uses and where they occur.</summary>
    private bool Walk(ScriptProgram program, int[] counts, List<uint>[] addresses, out uint stoppedAt)
    {
        var code = program.Code.Span;
        int offset = 0;
        stoppedAt = 0;
        while (offset < code.Length)
        {
            byte opcode = code[offset];
            if (_layouts[opcode] is not { } layout)
            {
                counts[opcode]++;
                (addresses[opcode] ??= []).Add(program.AddressOf(offset));
                stoppedAt = program.AddressOf(offset);
                return false;
            }
            int length = layout.LengthOf(code[(offset + 1)..]);
            int next = offset + 1 + length;
            if (length < 0 || next > code.Length)
            {
                counts[opcode]++;
                (addresses[opcode] ??= []).Add(program.AddressOf(offset));
                stoppedAt = program.AddressOf(offset);
                return false;
            }
            // A slot the disc left empty ends with a byte that is not the one its opcode declares, and holds no
            // instruction, so it counts for nothing.
            if (layout is { HasEndByte: true } && code[next - 1] != layout.EndByte)
            {
                offset = next;
                continue;
            }
            counts[opcode]++;
            (addresses[opcode] ??= []).Add(program.AddressOf(offset));
            offset = next;
        }
        return true;
    }

    /// <summary>
    /// Walks every instruction reachable from each program's entry points, following branch targets reported by
    /// <paramref name="branchTargets"/> and stopping fall-through at opcodes for which
    /// <paramref name="stopsFallThrough"/> returns true.
    /// </summary>
    public ScriptOpcodeScan ScanReachable(
        IReadOnlyList<ScriptProgram> programs,
        Func<byte, ReadOnlySpan<byte>, uint, IReadOnlyList<uint>>? branchTargets = null,
        Func<byte, bool>? stopsFallThrough = null)
    {
        var counts = new int[256];
        var addresses = new List<uint>[256];
        bool complete = true;
        uint stoppedAt = 0;
        foreach (ScriptProgram program in programs)
        {
            var code = program.Code.Span;
            var visited = new HashSet<int>();
            var work = new Stack<int>(program.Entries.Count);
            foreach (int entry in program.Entries)
                if (entry >= 0 && entry < code.Length) work.Push(entry);
            while (work.Count > 0)
            {
                int offset = work.Pop();
                while (offset >= 0 && offset < code.Length && visited.Add(offset))
                {
                    byte opcode = code[offset];
                    if (_layouts[opcode] is not { } layout)
                    {
                        counts[opcode]++;
                        (addresses[opcode] ??= []).Add(program.AddressOf(offset));
                        complete = false;
                        if (stoppedAt == 0) stoppedAt = program.AddressOf(offset);
                        break;
                    }
                    int length = layout.LengthOf(code[(offset + 1)..]);
                    int next = offset + 1 + length;
                    if (length < 0 || next > code.Length)
                    {
                        counts[opcode]++;
                        (addresses[opcode] ??= []).Add(program.AddressOf(offset));
                        complete = false;
                        if (stoppedAt == 0) stoppedAt = program.AddressOf(offset);
                        break;
                    }
                    counts[opcode]++;
                    (addresses[opcode] ??= []).Add(program.AddressOf(offset));
                    if (branchTargets is not null)
                    {
                        foreach (uint target in branchTargets(opcode, code.Slice(offset + 1, length), program.Origin))
                        {
                            if (target >= program.Origin && target - program.Origin < (uint)code.Length)
                                work.Push((int)(target - program.Origin));
                        }
                    }
                    if (stopsFallThrough is not null && stopsFallThrough(opcode)) break;
                    offset = next;
                }
            }
        }
        return Build(counts, addresses, complete, stoppedAt);
    }

    /// <summary>Builds the scan of what the walk found.</summary>
    private ScriptOpcodeScan Build(int[] counts, List<uint>[] addresses, bool complete, uint stoppedAt)
    {
        var usages = new List<ScriptOpcodeUsage>();
        for (int opcode = 0; opcode < 256; opcode++)
        {
            if (counts[opcode] == 0) continue;
            usages.Add(new ScriptOpcodeUsage((byte)opcode, NameOf((byte)opcode), counts[opcode], _handlers[(byte)opcode] is not null, addresses[opcode]));
        }
        return new ScriptOpcodeScan(usages, complete, stoppedAt);
    }
}
