// SPDX-License-Identifier: AGPL-3.0-only
namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// What one instruction of a program is given: the program's bytes, the reader over its operands, the script's
/// variables, the host the script asks the world through, and the ways the instruction may change where execution
/// goes next.
/// </summary>
public sealed class ScriptContext(
    ScriptMachine machine,
    ScriptProgram program,
    ScriptReader reader,
    IWildArmsHost host,
    ScriptVariables variables,
    byte opcode,
    string opcodeName,
    int address,
    int fallThrough)
{
    /// <summary>The machine that runs the program.</summary>
    public ScriptMachine Machine { get; } = machine;

    /// <summary>The program the instruction is in.</summary>
    public ScriptProgram Program { get; } = program;

    /// <summary>The reader over the instruction's operands.</summary>
    public ScriptReader Reader { get; } = reader;

    /// <summary>The world the script asks for what it needs.</summary>
    public IWildArmsHost Host { get; } = host;

    /// <summary>The script's variables.</summary>
    public ScriptVariables Variables { get; } = variables;

    /// <summary>The opcode byte of the instruction.</summary>
    public byte Opcode { get; } = opcode;

    /// <summary>What the opcode is called.</summary>
    public string OpcodeName { get; } = opcodeName;

    /// <summary>The script address of the instruction.</summary>
    public int Address { get; } = address;

    /// <summary>Where execution continues after the instruction: the byte after the instruction's operands, unless the instruction says otherwise.</summary>
    public int NextOffset => _next ?? fallThrough;

    private int? _next;

    /// <summary>Continues at <paramref name="target"/>, an offset within the program.</summary>
    public void Jump(int target) => _next = target;

    /// <summary>Calls the subroutine at <paramref name="target"/>; the subroutine returns to the next instruction.</summary>
    public void Call(int target)
    {
        Machine.PushFrame(NextOffset, target);
        _next = target;
    }

    /// <summary>Returns from the subroutine the program is in.</summary>
    public void Return()
    {
        if (Machine.Depth == 0)
        {
            Machine.Finish();
            return;
        }
        _next = Machine.PopFrame();
    }

    /// <summary>Waits: the program stops here and is run again when the world is ready.</summary>
    public void Wait() => Machine.Wait();

    /// <summary>Ends the program.</summary>
    public void Finish() => Machine.Finish();

    /// <summary>Aborts the program immediately, clearing all subroutine call frames.</summary>
    public void Abort()
    {
        Machine.ClearFrames();
        Machine.Finish();
    }
}
