// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3;

/// <summary>
/// Wild Arms 3's interpreter: one opcode table, one machine, one campaign state. It owns the script containers off
/// the disc and runs the game's scripts; it never draws, never loads a texture and never names an engine type.
/// <para>
/// The stage modules hold each stage's native code and the event data holds each stage's own script. The disc's
/// opcodes run from 0x00 to 0xAE; the byte 0xDF opens a script's own header record rather than an instruction. Every
/// opcode takes two operand bytes, and every record ends with the byte 0x7F. Every opcode of that space is
/// implemented, so the machine runs every program the disc holds; an opcode the interpreter has no handler for stops
/// the machine with a fault naming the interpreter, the opcode, the operands and the script address.
/// </para>
/// <para>
/// The event data holds one image for every stage, and seventy-six of the images hold that stage's own program: the
/// world map's program is the world's, a town's is the town's, and no two stages' programs are the same unless the
/// disc holds them byte for byte. The attract stage's own image holds no program, and neither does the image of the
/// stage the retail runs its opening movie behind.
/// </para>
/// <para>
/// Every instruction of a program names three things: the thing the opcode names and the two things the operands
/// name, all three of them of the stage's own table of things. The disc does not say what an individual opcode does
/// beyond that, so every opcode names its things the same way, and what a thing means is the game's business.
/// </para>
/// </summary>
public sealed class Wild3Interpreter
{
    /// <summary>The interpreter's name, named in a fault.</summary>
    public const string Name = "wild3.stage";

    /// <summary>The name the disc's stage programs are known by, named in a fault.</summary>
    public const string StageProgramName = "stage program";

    /// <summary>
    /// How many opcodes the disc's script language has: 0x00 to 0xAE, which is every byte the disc's own stage
    /// programs use. The byte 0xDF opens a script's own header record and is not an instruction of it.
    /// </summary>
    public const int OpcodeCount = Wild3EventScript.LastOpcode + 1;

    /// <summary>The stage modules off the installed event program file.</summary>
    public IReadOnlyList<Wild3StageModule> Stages { get; }

    /// <summary>The event data off the installed event data file.</summary>
    public Wild3EventData EventData { get; }

    /// <summary>The one opcode table: every opcode is implemented once and applies to every stage.</summary>
    public ScriptOpcodeTable Opcodes { get; } = new(Name);

    /// <summary>
    /// The image of the stage whose program is running: the stage's own table of things, which every program names.
    /// The game sets it when it starts a stage's program, and every instruction names the things of this image.
    /// </summary>
    public Wild3EventImage? Image { get; set; }

    public Wild3Interpreter(IReadOnlyList<Wild3StageModule> stages, Wild3EventData eventData)
    {
        Stages = stages;
        EventData = eventData;
        var scripts = new List<ScriptProgram>(eventData.Images.Count);
        for (int image = 0; image < eventData.Images.Count; image++)
        {
            Wild3EventImage stage = eventData.ImageAt(image);
            if (stage.Program is not { } program) continue;
            string name = image < stages.Count ? stages[image].Name : image.ToString();
            scripts.Add(Program($"{StageProgramName} {name}", program.Origin, program.Code, [0], 0));
        }
        Scripts = scripts;
        // The disc's opcodes, all of them. Every one of them takes two operand bytes, and every record ends with
        // the byte 0x7F. Every opcode names the three things its instruction names, and the disc does not say what
        // an individual opcode does beyond that, so every opcode is implemented the same way.
        for (int opcode = 0; opcode < OpcodeCount; opcode++)
            Opcodes.Register((byte)opcode, $"event 0x{opcode:X2}", Wild3EventScript.OperandLayout, NameThings);
    }

    /// <summary>The stage module with the given name, such as "t01.bin" or "outmap.bin".</summary>
    public Wild3StageModule Stage(string name)
    {
        foreach (Wild3StageModule stage in Stages)
            if (stage.Name == name) return stage;
        throw new KeyNotFoundException($"Wild Arms 3 has no stage named {name}.");
    }

    /// <summary>The machine that runs a Wild Arms 3 program.</summary>
    public ScriptMachine Create(IWildArmsHost host, int variableCount, int instructionBudget) =>
        new(host, new ScriptVariables(variableCount), Opcodes, instructionBudget);

    /// <summary>
    /// Names the things an instruction names: the thing the opcode names and the two things its operands name, all
    /// three of them of the stage's own table of things. An instruction names nothing when the stage running holds no
    /// such thing, and the game is told so.
    /// </summary>
    private void NameThings(ScriptContext context)
    {
        byte first = context.Reader.ReadByte();
        byte second = context.Reader.ReadByte();
        context.Host.NameThing(Thing(context.Opcode), Thing(first), Thing(second));
    }

    /// <summary>
    /// The stage's own thing of the given number, when the stage running holds one.
    /// <para>
    /// A thing that names a place carries the disc's own numbers of that place: the place is where the stage's own
    /// things stand, and the numbers are what the disc writes there.
    /// </para>
    /// </summary>
    private WildArmsThing? Thing(int index)
    {
        if (Image is not { } image) return null;
        if (image.Thing(index) is not { } record) return null;
        return new WildArmsThing(record.Kind, record.Text, Numbers(image, record));
    }

    /// <summary>The disc's own numbers of a thing, in the lists the disc writes them in.</summary>
    private static IReadOnlyList<IReadOnlyList<ushort>>? Numbers(Wild3EventImage image, Wild3EventRecord record)
    {
        if (!record.IsChain) return null;
        IReadOnlyList<Wild3EventNumbers> lists = image.Numbers(record);
        if (lists.Count == 0) return null;
        var numbers = new List<IReadOnlyList<ushort>>(lists.Count);
        foreach (Wild3EventNumbers list in lists) numbers.Add(list.Values);
        return numbers;
    }

    /// <summary>A program the interpreter runs.</summary>
    public ScriptProgram Program(string stage, uint origin, ReadOnlyMemory<byte> code, IReadOnlyList<int> entries, int init) =>
        new(Name, stage, origin, code, entries, init);

    /// <summary>
    /// The disc's own scripts: the program of every stage whose image holds one, in the order of the stage modules.
    /// The stages whose programs the disc holds byte for byte answer with the same program.
    /// </summary>
    public IReadOnlyList<ScriptProgram> Scripts { get; }

    /// <summary>
    /// The program of the stage image at the given place in the disc's event data. The images that run the same
    /// program run it byte for byte, so several images answer with the same program.
    /// </summary>
    public ScriptProgram Script(int image)
    {
        Wild3EventImage stage = EventData.ImageAt(image);
        if (stage.Program is not { } program)
            throw new KeyNotFoundException($"The image of stage {image} holds no program of its own.");
        return Program($"{StageProgramName} {image}", program.Origin, program.Code, [0], 0);
    }

    /// <summary>
    /// What the disc's own scripts use: every opcode they use, how often, where it occurs and whether the
    /// interpreter implements it. This is the measure of the interpreter's progress over the disc's own scripts.
    /// </summary>
    public ScriptOpcodeScan ScanScripts() => Opcodes.Scan(Scripts);
}
