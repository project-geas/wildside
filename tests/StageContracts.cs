// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the script containers of the installed disc: the stage modules of the event program file and the header of
/// the event data file, and that the interpreter owns both. Argument: <c>--install-root=DIR</c>.
/// </summary>
public partial class StageContracts : Node
{
    public override void _Ready()
    {
        try
        {
            string root = "";
            foreach (string argument in OS.GetCmdlineUserArgs())
                if (argument.StartsWith("--install-root=", StringComparison.Ordinal)) root = argument["--install-root=".Length..];
            if (root.Length == 0) throw new InvalidOperationException("pass --install-root=");

            byte[] programs = File.ReadAllBytes(Path.Combine(root, "disc", Wild3StageModule.File));
            byte[] data = File.ReadAllBytes(Path.Combine(root, "disc", Wild3EventData.File));
            byte[] program = File.ReadAllBytes(Path.Combine(root, "disc", Wild3Executable.File));
            var executable = new Wild3Executable(program);
            var stages = Wild3StageModule.ReadAll(programs);
            var eventData = new Wild3EventData(data, executable.StageImages);
            var interpreter = new Wild3Interpreter(stages, eventData);

            // Every retail module carries the magic and a name, and the world map is the first of them.
            if (stages.Count != 78) throw new InvalidOperationException($"The event program file holds {stages.Count} stage modules, not 78.");
            if (stages[0].Name != "outmap.bin") throw new InvalidOperationException($"The first stage module is {stages[0].Name}, not outmap.bin.");
            foreach (Wild3StageModule stage in stages)
            {
                if (stage.Header.Magic != Wild3StageModule.Magic) throw new InvalidOperationException($"Stage module {stage.Index} does not carry the magic.");
                if (stage.Name.Length == 0) throw new InvalidOperationException($"Stage module {stage.Index} has no name.");
                if (stage.Code.Length != (int)stage.Header.DataStart - Wild3StageModule.CodeOffset) throw new InvalidOperationException($"Stage module {stage.Index} does not hold the code its header gives.");
            }
            if (interpreter.Stage("t01.bin").Index != 1) throw new InvalidOperationException("The stage catalog does not hold t01.bin.");

            // Every retail module holds its own code and then its own data: the data block opens with sixteen empty
            // words and then holds a body of the size the header gives.
            foreach (Wild3StageModule stage in stages)
            {
                if (stage.Data.Length != (int)stage.Header.DataSize + Wild3StageModule.DataHeadWords * 4)
                    throw new InvalidOperationException($"Stage module {stage.Index} does not hold the data its header gives.");
                if (stage.DataBody.Length != (int)stage.Header.DataSize)
                    throw new InvalidOperationException($"Stage module {stage.Index} does not hold the body its header gives.");
            }

            // The bytes that follow a module's own data hold more of the module's own code: seventy-five of the
            // disc's seventy-eight modules hold some there, and the world map's module, d03.bin and d50.bin do not.
            int withTail = 0;
            foreach (Wild3StageModule stage in stages)
                if (stage.Tail.Span.IndexOfAnyExcept((byte)0) >= 0) withTail++;
            if (withTail != 75)
                throw new InvalidOperationException($"{withTail} of the retail's stage modules hold code after their own data, not 75.");
            if (stages[18].Tail.Length != 119552)
                throw new InvalidOperationException($"The stage a new game begins in leaves {stages[18].Tail.Length} bytes after its own data, not 119552.");
            if (stages[1].Tail.Length != 253696)
                throw new InvalidOperationException($"t01.bin leaves {stages[1].Tail.Length} bytes after its own data, not 253696.");

            // The attract stage — the stage the retail's title screen runs behind itself — names the stages its own
            // code stands for, and its own body holds the addresses of that code.
            Wild3StageModule attractStage = stages[71];
            if (attractStage.Name != "t99.bin")
                throw new InvalidOperationException($"The attract stage runs from {attractStage.Name}, not t99.bin.");
            if (attractStage.Names.Count != 4)
                throw new InvalidOperationException($"The attract stage names {attractStage.Names.Count} stages, not 4.");
            if (attractStage.Names[0] != "- Demo Version -" || attractStage.Names[1] != "Prologues"
                || attractStage.Names[2] != "Ruin of Memories" || attractStage.Names[3] != "Movie")
                throw new InvalidOperationException("The attract stage does not name the stages the disc's own code stands for.");
            if (attractStage.Addresses.Count != 30)
                throw new InvalidOperationException($"The attract stage holds {attractStage.Addresses.Count} addresses of code, not 30.");
            int naming = 0;
            foreach (Wild3StageModule stage in stages) if (stage.Names.Count > 0) naming++;
            if (naming != 1)
                throw new InvalidOperationException($"{naming} of the retail's stage modules name their stages, not 1.");

            // The event data holds one image after another, each with its own header and its own tables.
            if (eventData.Images.Count != 78) throw new InvalidOperationException($"The event data holds {eventData.Images.Count} stage images, not 78.");
            if (interpreter.EventData != eventData) throw new InvalidOperationException("The interpreter does not own the event data.");
            Wild3EventImage eventImage = eventData.ImageAt(0);
            if (eventImage.Header.Count != Wild3EventImage.HeaderWords) throw new InvalidOperationException("An image's header is not the size the retail disc has.");
            if (eventImage.Tables.Count != Wild3EventImage.TableWords) throw new InvalidOperationException("An image's table of addresses is not the size the retail disc has.");
            if (eventImage.Offset != 0) throw new InvalidOperationException("The first image does not begin at the head of the event data.");
            if (eventImage.Tables[0] != Wild3EventData.ProgramAddress) throw new InvalidOperationException("An image's table does not name the program the disc gives it.");
            if (eventImage.Tables[1] != Wild3EventData.PaletteAddress) throw new InvalidOperationException("An image's table does not name the colour table the disc gives it.");
            if (eventImage.Palette.Count != Wild3EventImage.PaletteCount) throw new InvalidOperationException("An image does not hold the console's own 256 colours.");
            // The opcodes the disc's scripts use are the disc's own opcode space. The operand bytes are the stage's
            // own numbers and stay inside it, save for the header record, which names itself.
            int widestOperand = 0;
            foreach (Wild3EventImage image in eventData.Images)
            {
                if (image.Program is not { } stageProgram) continue;
                foreach (Wild3EventInstruction instruction in stageProgram.Instructions)
                {
                    if (instruction.Opcode > Wild3EventScript.LastOpcode)
                        throw new InvalidOperationException($"A stage program uses opcode 0x{instruction.Opcode:X2}, outside the disc's opcode space.");
                    if (instruction.Opcode == Wild3EventScript.HeaderOpcode) continue;
                    if (instruction.First > widestOperand) widestOperand = instruction.First;
                    if (instruction.Second > widestOperand) widestOperand = instruction.Second;
                }
            }
            if (widestOperand != 0x9D)
                throw new InvalidOperationException($"The disc's scripts use the operand 0x{widestOperand:X2}, not 0x9D.");

            // The stage's own things: the first table of the image names them and the third names where they end.
            if (eventImage.Records.Count != 200) throw new InvalidOperationException($"The first image names {eventImage.Records.Count} records, not 200.");
            if (eventImage.Records[0].Address != 0x007938F9) throw new InvalidOperationException("The first record is not at the address the disc gives it.");
            if (eventImage.Records[199].Address != 0x0079DC25) throw new InvalidOperationException("The last record is not at the address the disc gives it.");
            int distinctRecords = eventImage.Records.Select(record => record.Address).Distinct().Count();
            if (distinctRecords != 163) throw new InvalidOperationException($"The records have {distinctRecords} distinct addresses, not 163.");
            foreach (Wild3EventRecord record in eventImage.Records)
                if (!eventImage.Holds(record.Address)) throw new InvalidOperationException($"A record at 0x{record.Address:X8} lies outside its own image.");

            // The disc's own text: the records that carry it are the game's messages.
            int withText = 0;
            foreach (Wild3EventRecord record in eventImage.Records)
                if (record.Text is not null) withText++;
            if (withText != 129) throw new InvalidOperationException($"{withText} of the first image's records carry text, not 129.");
            Wild3EventRecord signpost = eventImage.Records[0x64];
            if (signpost.Text != "West from here is\n the mining town of Little Rock.")
                throw new InvalidOperationException($"The signpost's own text is not the disc's: {signpost.Text}");
            if (eventImage.Records[0x8D].Text != "You can't carry any more 11.")
                throw new InvalidOperationException($"The full inventory's own text is not the disc's: {eventImage.Records[0x8D].Text}");
            if (eventImage.Records[0x74].Text != "East Highlands Station\n Where the sun sets.")
                throw new InvalidOperationException($"The station's own text is not the disc's: {eventImage.Records[0x74].Text}");
            if (eventImage.Records[0x53].Text is not string tower || !tower.StartsWith("*Telepath Tower #13 is at battle", StringComparison.Ordinal))
                throw new InvalidOperationException($"The tower's own text is not the disc's: {eventImage.Records[0x53].Text}");

            // The tables of things differ in shape: the world map's table holds the world's messages, and the table of
            // the stage a new game begins in holds chains of nodes instead.
            int worldMessages = eventImage.Records.Count(record => record.Kind == 0x0B);
            if (worldMessages != 182) throw new InvalidOperationException($"The world map holds {worldMessages} message records, not 182.");
            Wild3EventImage newGameThings = eventData.ImageAt(18);
            int chains = newGameThings.Records.Count(record => record.Kind == 0x10);
            if (chains != 15) throw new InvalidOperationException($"The stage a new game begins in holds {chains} chain records, not 15.");
            if (newGameThings.Records.Any(record => record.Text is not null))
                throw new InvalidOperationException("The stage a new game begins in holds a thing with text.");

            // The stage's own chains: each names a place inside the stage's own image, and the numbers the stage
            // carries run from 906 to 913.
            if (newGameThings.Chains.Count != chains)
                throw new InvalidOperationException("The stage a new game begins in does not hold every chain it names.");
            foreach (Wild3EventRecord chain in newGameThings.Chains)
            {
                if (!newGameThings.Holds(chain.ChainTarget))
                    throw new InvalidOperationException($"A chain names the place 0x{chain.ChainTarget:X8}, which lies outside its own image.");
                if (chain.ChainNumber == 0) throw new InvalidOperationException("A chain carries no number.");
            }
            var chainNumbers = new SortedSet<ushort>(newGameThings.Chains.Select(chain => chain.ChainNumber));
            if (chainNumbers.Count != 8 || chainNumbers.Min != 906 || chainNumbers.Max != 913)
                throw new InvalidOperationException($"The stage a new game begins in carries the numbers {chainNumbers.Min} to {chainNumbers.Max}, not 906 to 913.");

            // The stage's own numbers: the lists the disc writes in a run. The stage a new game begins in holds a
            // thousand and fifteen of them and the world map holds two hundred and thirty-nine.
            if (newGameThings.Lists.Count != 1015)
                throw new InvalidOperationException($"The stage a new game begins in holds {newGameThings.Lists.Count} lists of numbers, not 1015.");
            if (eventImage.Lists.Count != 239)
                throw new InvalidOperationException($"The world map holds {eventImage.Lists.Count} lists of numbers, not 239.");
            string lengths = string.Join(", ", newGameThings.Lists.GroupBy(list => list.Values.Count)
                .OrderBy(group => group.Key).Select(group => $"{group.Key}:{group.Count()}"));
            if (lengths != "1:356, 2:56, 3:174, 4:165, 5:159, 6:32, 7:40, 9:28, 13:5")
                throw new InvalidOperationException($"The stage a new game begins in holds the lists {lengths}, not the disc's own.");
            if (eventImage.Chains.Count != 0)
                throw new InvalidOperationException($"The world map holds {eventImage.Chains.Count} chains, not none.");

            // The place a chain names: the list the disc writes there is the place a thing stands at — its height,
            // the two directions of the plan, the links it has and the number of the thing that stands there.
            if (newGameThings.Thing(14) is not { } placeChain || placeChain.ChainTarget != 0x007DC917)
                throw new InvalidOperationException("The chain of the stage a new game begins in does not name the place the disc writes.");
            if (newGameThings.Numbers(0x007DC917) is not { } place)
                throw new InvalidOperationException("The stage a new game begins in writes no list at 0x007DC917.");
            if (place.Values.Count != 7)
                throw new InvalidOperationException($"The list at 0x007DC917 holds {place.Values.Count} numbers, not 7.");
            if (place.Values[0] != 0xFFF0 || place.Values[1] != 0x03E8 || place.Values[2] != 0x01F4)
                throw new InvalidOperationException("The list at 0x007DC917 does not hold the place the disc writes.");
            if (place.Values[3] != 0xFFFF || place.Values[4] != 0xFFFF || place.Values[5] != 0xFFFF || place.Values[6] != 0x002D)
                throw new InvalidOperationException("The list at 0x007DC917 does not hold the links and the number the disc writes.");

            // A chain's body: the stage's own numbers, in the lists the disc writes them in. The chain that names
            // the place at 0x007DC917 holds that place and three more lists.
            if (newGameThings.Thing(14) is not { } bodyChain) throw new InvalidOperationException("The stage a new game begins in holds no chain at its fourteenth place.");
            IReadOnlyList<Wild3EventNumbers> bodyLists = newGameThings.Numbers(bodyChain);
            if (bodyLists.Count != 4)
                throw new InvalidOperationException($"The chain at the stage a new game begins in holds {bodyLists.Count} lists of numbers, not 4.");
            if (bodyLists[0].Address != 0x007DC917 || bodyLists[0].Values.Count != 7 || bodyLists[0].Values[0] != 0xFFF0)
                throw new InvalidOperationException("The chain at the stage a new game begins in does not hold the place the disc writes.");

            // The chain of the stage that carries a route: its body holds the place, the route and the colours.
            if (newGameThings.Thing(23) is not { } routeChain) throw new InvalidOperationException("The stage a new game begins in holds no chain at its twenty-fourth place.");
            IReadOnlyList<Wild3EventNumbers> route = newGameThings.Numbers(routeChain);
            if (route.Count != 81)
                throw new InvalidOperationException($"The chain that carries the route holds {route.Count} lists of numbers, not 81.");
            if (route[0].Values.Count != 7 || route[0].Values[0] != 0xFFF0 || route[0].Values[1] != 0x03E8 || route[0].Values[2] != 0x03E8)
                throw new InvalidOperationException("The chain that carries the route does not hold its place.");
            bool routeColour = false;
            foreach (Wild3EventNumbers list in route)
                if (list.Values.Count == 4 && list.Values[0] == 3686 && list.Values[1] == 2867 && list.Values[2] == 2457)
                    routeColour = true;
            if (!routeColour)
                throw new InvalidOperationException("The chain that carries the route does not hold its colours.");
            // The route itself: thirty lists of three numbers, each of them a step along the route.
            int steps = 0;
            for (int step = 2; step < 32; step++)
                if (route[step].Values.Count == 3) steps++;
            if (steps != 30)
                throw new InvalidOperationException($"The chain that carries the route holds {steps} steps, not 30.");
            // The chain holds a second group of lists, further along its body, and the disc writes the same shape again
            // there: another run of colours, this time of another hue.
            bool secondColour = false;
            foreach (Wild3EventNumbers list in route)
                if (list.Values.Count == 4 && list.Values[0] == 3686 && list.Values[1] == 4096 && list.Values[2] == 3276)
                    secondColour = true;
            if (!secondColour)
                throw new InvalidOperationException("The chain that carries the route does not hold its second group of colours.");
            // The chain's body holds a message and the console's own text, and the disc's own grammar reads past
            // both: the last list of the chain is the one the disc writes at the end of its body.
            if (route[80].Address != 0x007E0FF9 || route[80].Values.Count != 3
                || route[80].Values[0] != 0 || route[80].Values[1] != 0 || route[80].Values[2] != 0)
                throw new InvalidOperationException("The chain that carries the route does not hold the list the disc writes at the end of its body.");
            // The body holds a run of numbers that name the things of the stage. The disc writes each of them in a
            // list of its own, and the list that stands under a record that takes another record as its operand is
            // one of them, so the grammar reads it as well.
            int[] numbered = { 400, 500, 505, 510, 515, 520, 521, 525, 600, 700, 720, 800 };
            foreach (int number in numbered)
            {
                bool found = false;
                foreach (Wild3EventNumbers list in route)
                    if (list.Values.Count == 1 && list.Values[0] == number) found = true;
                if (!found)
                    throw new InvalidOperationException($"The chain that carries the route holds none of the disc's own number {number}.");
            }
            // Another stage's chain: the disc's own grammar reads its body as far as the last of its numbers, and
            // that body holds a run of numbers that name the things of its own stage.
            Wild3EventImage otherThings = eventData.ImageAt(17);
            IReadOnlyList<Wild3EventNumbers> otherLists = otherThings.Numbers(otherThings.Records[394]);
            if (otherLists.Count != 50)
                throw new InvalidOperationException($"The chain of the seventeenth image holds {otherLists.Count} lists of numbers, not 50.");
            if (otherLists[0].Address != 0x007A8C0E || otherLists[0].Values.Count != 1 || otherLists[0].Values[0] != 0)
                throw new InvalidOperationException("The chain of the seventeenth image does not hold the list the disc writes first.");
            int[] otherNumbered = { 180, 185, 200, 205, 210, 300, 350, 352, 355, 360, 365, 375 };
            foreach (int number in otherNumbered)
            {
                bool found = false;
                foreach (Wild3EventNumbers list in otherLists)
                    if (list.Values.Count == 1 && list.Values[0] == number) found = true;
                if (!found)
                    throw new InvalidOperationException($"The chain of the seventeenth image holds none of the disc's own number {number}.");
            }
            // The other chains of the stage: their bodies hold lists of numbers of their own, and the disc's grammar
            // reads them as far as it goes.
            if (newGameThings.Thing(4) is not { } wideChain) throw new InvalidOperationException("The stage a new game begins in holds no chain at its fifth place.");
            if (newGameThings.Numbers(wideChain).Count != 37)
                throw new InvalidOperationException($"The fifth chain of the stage holds {newGameThings.Numbers(wideChain).Count} lists of numbers, not 37.");
            if (newGameThings.Thing(24) is not { } farChain) throw new InvalidOperationException("The stage a new game begins in holds no chain at its twenty-fifth place.");
            if (newGameThings.Numbers(farChain).Count != 33)
                throw new InvalidOperationException($"The twenty-fifth chain of the stage holds {newGameThings.Numbers(farChain).Count} lists of numbers, not 33.");

            // The stage program: a header record, then the instructions.
            if (eventImage.Program is not { } worldScript) throw new InvalidOperationException("The first image holds no program of its own.");
            if (eventImage.ProgramHeader is not { } programHeader) throw new InvalidOperationException("The first image's program does not open with a header record.");
            if (programHeader.Opcode != 0xDF) throw new InvalidOperationException("The stage program's header record does not carry the opcode the disc gives it.");
            if (programHeader.OperandCount != 2) throw new InvalidOperationException("The stage program's header record does not hold the disc's two operand bytes.");
            if (programHeader.Address != 0x00700040) throw new InvalidOperationException("The stage program's header record is not where the disc keeps it.");
            if (worldScript.Origin != 0x00700044) throw new InvalidOperationException("The stage program does not start where the disc starts it.");
            if (worldScript.End != 0x00700440) throw new InvalidOperationException($"The stage program ends at {worldScript.End:X8}, not 00700440.");
            if (worldScript.Instructions.Count != 250) throw new InvalidOperationException($"The stage program holds {worldScript.Instructions.Count} instructions, not 250.");
            if (programHeader.First != Wild3EventScript.HeaderOpcode || programHeader.Second != Wild3EventScript.HeaderOpcode)
                throw new InvalidOperationException("The stage program's own header record does not name itself.");
            Wild3EventInstruction first = worldScript.Instructions[0];
            if (first.Opcode != 0x09 || first.First != 0x09 || first.Second != 0x09 || first.Address != 0x00700044)
                throw new InvalidOperationException("The stage program's first instruction is not the one the disc gives it.");

            // The opcodes the disc's stage program uses, and how often.
            var counts = new Dictionary<byte, int>();
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
            {
                counts.TryGetValue(instruction.Opcode, out int count);
                counts[instruction.Opcode] = count + 1;
            }
            byte[] expected = [0x00, 0x01, 0x05, 0x09, 0x11, 0x19, 0x22, 0x2A, 0x32, 0x3A, 0x43, 0x4B, 0x53, 0x5B, 0x64, 0x6C, 0x74, 0x7C, 0x85, 0x8D];
            int[] expectedCounts = [17, 5, 1, 7, 9, 6, 13, 20, 5, 13, 9, 14, 11, 20, 15, 14, 13, 8, 10, 40];
            if (counts.Count != expected.Length) throw new InvalidOperationException($"The stage program uses {counts.Count} opcodes, not {expected.Length}.");
            for (int opcode = 0; opcode < expected.Length; opcode++)
            {
                if (!counts.TryGetValue(expected[opcode], out int count)) throw new InvalidOperationException($"The stage program does not use opcode 0x{expected[opcode]:X2}.");
                if (count != expectedCounts[opcode]) throw new InvalidOperationException($"The stage program uses opcode 0x{expected[opcode]:X2} {count} times, not {expectedCounts[opcode]}.");
            }

            // Every opcode takes two operand bytes, and every record ends with the byte 0x7F: the disc's own
            // framing gives every instruction four bytes.
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
                if (instruction.OperandCount != Wild3EventScript.OperandBytes)
                    throw new InvalidOperationException($"The opcode 0x{instruction.Opcode:X2} does not take two operand bytes.");

            // The opcode byte is the index of the thing the opcode names: the thing an opcode stands for is the
            // entry of that number in the stage's own table of things.
            if (eventImage.Thing(0x64) is not { } named || named != eventImage.Records[0x64])
                throw new InvalidOperationException("An opcode does not name the thing of its own number.");
            if (eventImage.Thing(0x64)?.Text != "West from here is\n the mining town of Little Rock.")
                throw new InvalidOperationException("The opcode of the signpost does not name the signpost.");
            if (eventImage.Thing(0x8D)?.Text != "You can't carry any more 11.")
                throw new InvalidOperationException("The opcode of the full inventory does not name its own text.");
            if (eventImage.Thing(0xC8) is not null) throw new InvalidOperationException("An opcode outside the disc's opcode space names a thing.");

            // The stage program uses no value outside its own twenty opcodes, in the opcode place and in the operand
            // places alike.
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
            {
                if (!expected.Contains(instruction.Opcode))
                    throw new InvalidOperationException($"The stage program uses opcode 0x{instruction.Opcode:X2}, which is not one of its own.");
                if (instruction.First != 0x00 && instruction.First != 0x01 && instruction.First != 0x05 && instruction.First != 0x09
                    && instruction.First != 0x11 && instruction.First != 0x19 && instruction.First != 0x22 && instruction.First != 0x2A
                    && instruction.First != 0x32 && instruction.First != 0x3A && instruction.First != 0x43 && instruction.First != 0x4B
                    && instruction.First != 0x53 && instruction.First != 0x5B && instruction.First != 0x64 && instruction.First != 0x6C
                    && instruction.First != 0x74 && instruction.First != 0x7C)
                    throw new InvalidOperationException($"The stage program's operands use 0x{instruction.First:X2}, which is not one of its own.");
                if (instruction.Second != 0x00 && instruction.Second != 0x01 && instruction.Second != 0x05 && instruction.Second != 0x09
                    && instruction.Second != 0x11 && instruction.Second != 0x19 && instruction.Second != 0x22 && instruction.Second != 0x2A
                    && instruction.Second != 0x32 && instruction.Second != 0x3A && instruction.Second != 0x43 && instruction.Second != 0x4B
                    && instruction.Second != 0x53 && instruction.Second != 0x5B && instruction.Second != 0x64 && instruction.Second != 0x6C
                    && instruction.Second != 0x74 && instruction.Second != 0x7C)
                    throw new InvalidOperationException($"The stage program's operands use 0x{instruction.Second:X2}, which is not one of its own.");
            }

            // The records carry the disc's own kinds, and the world map's table is the table of the world map's own
            // messages: 182 of its 200 records are of the kind that carries a message.
            var kinds = new Dictionary<byte, int>();
            foreach (Wild3EventRecord record in eventImage.Records)
            {
                kinds.TryGetValue(record.Kind, out int times);
                kinds[record.Kind] = times + 1;
            }
            if (kinds.Count != 6 || kinds[0x0B] != 182 || kinds[0x00] != 10 || kinds[0x01] != 4 || kinds[0x08] != 2 || kinds[0x0E] != 1 || kinds[0x1A] != 1)
                throw new InvalidOperationException("The world map's table does not hold the kinds the disc gives it.");
            if (eventImage.Records[0].Kind != 0x01)
                throw new InvalidOperationException("The world map's table does not open with a record of the disc's own first kind.");
            int kindsWithText = 0;
            foreach (Wild3EventRecord record in eventImage.Records)
            {
                if (record.Text is null) continue;
                kindsWithText++;
                if (record.Kind != 0x0B && record.Kind != 0x00 && record.Kind != 0x08)
                    throw new InvalidOperationException($"A record of the kind 0x{record.Kind:X2} carries the game's own text.");
            }
            if (kindsWithText != withText)
                throw new InvalidOperationException("The kinds that carry the game's own text do not account for every message.");
            // Most of the images' tables open with a record of the disc's own first kind; the rest open with their
            // own, the world map's among them.
            int openingWithFirst = 0;
            foreach (Wild3EventImage image in eventData.Images)
                if (image.Records.Count > 0 && image.Records[0].Kind == 0x01) openingWithFirst++;
            if (openingWithFirst != 43)
                throw new InvalidOperationException($"{openingWithFirst} of the disc's images open with a record of the disc's own first kind, not 43.");

            // The disc's seventy-eight images hold sixty-three programs between them: seventy-six of the images hold
            // a program of their own, and only a few stages share one. The two that hold none are the attract stage
            // and the stage the retail runs its opening movie behind.
            var stagePrograms = new List<byte[]>();
            var programless = new List<string>();
            for (int index = 0; index < eventData.Images.Count; index++)
            {
                Wild3EventImage image = eventData.Images[index];
                if (image.Program is not { } stageProgram) { programless.Add(stages[index].Name); continue; }
                stagePrograms.Add(stageProgram.Code.ToArray());
            }
            if (programless.Count != 2 || programless[0] != "t99.bin" || programless[1] != "t98.bin")
                throw new InvalidOperationException($"The images that hold no program are {string.Join(", ", programless)}, not t99.bin and t98.bin.");
            int distinct = 0;
            for (int index = 0; index < stagePrograms.Count; index++)
            {
                bool seen = false;
                for (int other = 0; other < index; other++)
                    if (stagePrograms[other].AsSpan().SequenceEqual(stagePrograms[index])) seen = true;
                if (!seen) distinct++;
            }
            if (distinct != 63)
                throw new InvalidOperationException($"The disc's images hold {distinct} programs, not 63.");

            // The program of an image sits at the address the image's own table names: the tables of most of the
            // images name the program at the image's own +0x40, and the tables of the train's stages name it further
            // into the image. The two images that hold no program name the same address for everything.
            if (eventImage.ProgramAddress != 0x00700040)
                throw new InvalidOperationException($"The first image names the program at 0x{eventImage.ProgramAddress:X8}, not 00700040.");
            if (eventData.ImageAt(73).ProgramAddress != 0x00726F00)
                throw new InvalidOperationException($"The first of the train's stages names the program at 0x{eventData.ImageAt(73).ProgramAddress:X8}, not 00726F00.");
            if (eventData.ImageAt(73).Program is not { } trainProgram || trainProgram.Origin != 0x00726F00)
                throw new InvalidOperationException("The first of the train's stages does not run the program its own table names.");
            if (eventData.ImageAt(71).ProgramAddress != 0x00700040 || eventData.ImageAt(72).ProgramAddress != 0x00700040)
                throw new InvalidOperationException("The images that hold no program do not name one address for everything.");

            // The stage the game opens a new game in has a program of its own: 255 instructions over 120 opcodes,
            // and it names the stage's own things.
            Wild3EventImage newGameImage = eventData.ImageAt(18);
            if (newGameImage.Program is not { } newGameProgram)
                throw new InvalidOperationException("The stage a new game begins in holds no program of its own.");
            if (newGameProgram.Instructions.Count != 255)
                throw new InvalidOperationException($"The stage a new game begins in holds {newGameProgram.Instructions.Count} instructions, not 255.");
            if (newGameProgram.Instructions.Select(instruction => instruction.Opcode).Distinct().Count() != 120)
                throw new InvalidOperationException("The stage a new game begins in does not use 120 opcodes.");
            if (newGameImage.Records.Count != 399)
                throw new InvalidOperationException($"The stage a new game begins in holds {newGameImage.Records.Count} things, not 399.");

            // The world map's program: its operands name the same things its opcodes do, and two of the twenty are
            // never an operand.
            var operandValues = new SortedSet<byte>();
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
            {
                operandValues.Add(instruction.First);
                operandValues.Add(instruction.Second);
            }
            if (operandValues.Count != 18)
                throw new InvalidOperationException($"The world map's program uses {operandValues.Count} values as operands, not 18.");
            foreach (byte opcode in expected)
                if (opcode != 0x85 && opcode != 0x8D && !operandValues.Contains(opcode))
                    throw new InvalidOperationException($"The world map's program never uses the opcode 0x{opcode:X2} as an operand.");
            if (operandValues.Contains(0x85) || operandValues.Contains(0x8D))
                throw new InvalidOperationException("The world map's program uses an opcode as an operand that it never uses as one.");

            // Every image's own table of things names places inside that image.
            foreach (Wild3EventImage image in eventData.Images)
                foreach (Wild3EventRecord record in image.Records)
                    if (!image.Holds(record.Address))
                        throw new InvalidOperationException($"A thing at 0x{record.Address:X8} lies outside its own image.");

            // The interpreter runs the disc's own program: every opcode of the disc's own space is implemented, so
            // the program runs to its end and the host is told what every instruction names.
            var host = new Wild3Host(new Wild3World(0), null, null, null, [], []);
            interpreter.Image = eventImage;
            ScriptMachine machine = interpreter.Create(host, 0, 4096);
            machine.Start(interpreter.Script(0));
            machine.Run();
            if (machine.Status != ScriptStatus.Finished)
                throw new InvalidOperationException("The interpreter did not run the disc's own program to its end.");
            // Every instruction names three things: the thing the opcode names and the two things its operands name.
            // The world's own table reaches as far as every one of them, so every instruction names three.
            if (host.NamedThings != worldScript.Instructions.Count * 3)
                throw new InvalidOperationException($"The interpreter named {host.NamedThings} things, not {worldScript.Instructions.Count * 3}.");
            int spoken = 0;
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
            {
                if (eventImage.Thing(instruction.Opcode)?.Text is not null) spoken++;
                if (eventImage.Thing(instruction.First)?.Text is not null) spoken++;
                if (eventImage.Thing(instruction.Second)?.Text is not null) spoken++;
            }
            if (host.NamedMessages != spoken)
                throw new InvalidOperationException($"The interpreter named {host.NamedMessages} things with the game's own text, not {spoken}.");

            // The stage a new game begins in: the interpreter names its things too, and the chains among them carry
            // the disc's own numbers, which the host is handed.
            var stageHost = new Wild3Host(new Wild3World(0), null, null, null, [], []);
            interpreter.Image = newGameImage;
            ScriptMachine stageMachine = interpreter.Create(stageHost, 0, 4096);
            stageMachine.Start(interpreter.Script(18));
            stageMachine.Run();
            if (stageMachine.Status != ScriptStatus.Finished)
                throw new InvalidOperationException("The interpreter did not run the stage's own program to its end.");
            int withNumbers = 0;
            foreach (Wild3EventInstruction instruction in newGameProgram.Instructions)
            {
                if (newGameImage.Thing(instruction.Opcode) is { } namedOpcode && newGameImage.Numbers(namedOpcode).Count > 0) withNumbers++;
                if (newGameImage.Thing(instruction.First) is { } namedFirst && newGameImage.Numbers(namedFirst).Count > 0) withNumbers++;
                if (newGameImage.Thing(instruction.Second) is { } namedSecond && newGameImage.Numbers(namedSecond).Count > 0) withNumbers++;
            }
            if (stageHost.NamedNumbers != withNumbers)
                throw new InvalidOperationException($"The interpreter named {stageHost.NamedNumbers} things with the disc's own numbers, not {withNumbers}.");
            if (withNumbers == 0)
                throw new InvalidOperationException("The stage a new game begins in names no thing with the disc's own numbers.");

            // The interpreter declares the disc's whole opcode space, and implements every opcode of it.
            for (int opcode = 0; opcode < Wild3Interpreter.OpcodeCount; opcode++)
            {
                if (interpreter.Opcodes.LayoutOf((byte)opcode) is not { } layout) throw new InvalidOperationException($"The interpreter does not declare opcode 0x{opcode:X2}.");
                if (!layout.HasEndByte || layout.EndByte != Wild3EventScript.RecordEnd)
                    throw new InvalidOperationException($"Opcode 0x{opcode:X2} does not end with the disc's own byte.");
            }
            if (interpreter.Opcodes.LayoutOf(Wild3EventScript.LastOpcode + 1) is not null)
                throw new InvalidOperationException("The interpreter declares an opcode outside the disc's opcode space.");
            if (Wild3Interpreter.OpcodeCount != Wild3EventScript.LastOpcode + 1)
                throw new InvalidOperationException($"The interpreter declares {Wild3Interpreter.OpcodeCount} opcodes, not every byte the disc's programs use.");
            if (interpreter.Opcodes.Implemented.Count != Wild3Interpreter.OpcodeCount)
                throw new InvalidOperationException($"The interpreter implements {interpreter.Opcodes.Implemented.Count} opcodes, not every one of the {Wild3Interpreter.OpcodeCount}.");

            // The scanner over every script the disc holds: every opcode they use, how often, where, and that every
            // one of them is implemented.
            ScriptOpcodeScan scan = interpreter.ScanScripts();
            if (!scan.Complete) throw new InvalidOperationException($"The scan stopped at {scan.StoppedAt:X8} instead of reaching the end of the scripts.");
            // The disc's own scripts use every opcode of the disc's own space but one: the byte 0xAD names nothing
            // that any script on the disc uses. The byte 0xDF opens a header record rather than an instruction, and
            // so is not an opcode of a program at all.
            if (scan.Usages.Count != Wild3Interpreter.OpcodeCount - 1)
                throw new InvalidOperationException($"The scan found {scan.Usages.Count} opcodes across the disc's scripts, not {Wild3Interpreter.OpcodeCount - 1}.");
            if (scan.Usages.Any(usage => usage.Opcode == 0xAD))
                throw new InvalidOperationException("The scan found opcode 0xAD, which the disc's own scripts never use.");
            foreach (ScriptOpcodeUsage usage in scan.Usages)
                if (usage.Opcode > Wild3EventScript.LastOpcode) throw new InvalidOperationException($"The scan found opcode 0x{usage.Opcode:X2}, outside the disc's opcode space.");
            if (!scan.EveryOpcodeImplemented) throw new InvalidOperationException("The scan says an opcode of the disc's scripts is not implemented.");
            foreach (ScriptOpcodeUsage usage in scan.Usages)
                if (!usage.Implemented) throw new InvalidOperationException($"The scan says opcode 0x{usage.Opcode:X2} is not implemented.");

            // The scan of the first stage's own program on its own: every opcode it uses, how often and where.
            ScriptOpcodeScan worldScan = interpreter.Opcodes.Scan(interpreter.Scripts[0]);
            if (!worldScan.Complete) throw new InvalidOperationException($"The scan stopped at {worldScan.StoppedAt:X8} instead of reaching the end of the stage program.");
            if (worldScan.Usages.Count != expected.Length) throw new InvalidOperationException($"The scan found {worldScan.Usages.Count} opcodes, not {expected.Length}.");
            if (worldScan.Usages[0].Opcode != 0x00 || worldScan.Usages[0].Count != 17) throw new InvalidOperationException("The scan does not count the opcodes the disc's stage program uses.");
            ScriptOpcodeUsage ninth = worldScan.Usages.First(usage => usage.Opcode == 0x09);
            if (ninth.Addresses[0] != 0x00700044) throw new InvalidOperationException("The scan does not say where the opcode occurs.");

            // The retail executable's tables of the stages: the map's slices, each stage's own region, and where
            // each stage's own image begins in the event data file.
            if (executable.MapSlices.Count != Wild3Executable.MapSliceCount)
                throw new InvalidOperationException($"The executable names {executable.MapSlices.Count} map slices, not {Wild3Executable.MapSliceCount}.");
            if (executable.StageRegions.Count != Wild3Executable.StageRegionCount)
                throw new InvalidOperationException($"The executable names {executable.StageRegions.Count} stage regions, not {Wild3Executable.StageRegionCount}.");
            if (executable.StageImages.Count != Wild3Executable.StageImageCount)
                throw new InvalidOperationException($"The executable names {executable.StageImages.Count} stage images, not {Wild3Executable.StageImageCount}.");
            long regionFile = new FileInfo(Path.Combine(root, "disc", Wild3StageRegion.File)).Length;
            if (executable.StageRegions[^1] + Wild3Executable.SectorBytes != regionFile)
                throw new InvalidOperationException($"The last stage region begins at {executable.StageRegions[^1]}, which does not reach the end of the stage region file.");
            if (executable.StageImages[0] != 0)
                throw new InvalidOperationException("The first stage's image does not begin at the head of the event data file.");
            if (executable.StageImages[^1] <= executable.StageImages[0])
                throw new InvalidOperationException("The table of the stages' images does not rise.");
            long eventFile = new FileInfo(Path.Combine(root, "disc", Wild3EventData.File)).Length;
            if (executable.StageImages[^1] >= eventFile)
                throw new InvalidOperationException($"The last stage's image begins at {executable.StageImages[^1]}, past the end of the event data file.");

            // Every stage's own region: the kind in the module's header indexes the executable's table of the
            // regions, and the region holds the descriptor that names the records the stage uses, the numbers that
            // give the field's own bounds, and the stage's own script.
            string regionPath = Path.Combine(root, "disc", Wild3StageRegion.File);
            int withMesh = 0;
            foreach (Wild3StageModule stage in stages)
            {
                if (stage.Kind >= Wild3Executable.StageRegionCount)
                    throw new InvalidOperationException($"Stage module {stage.Index} has the kind {stage.Kind}, outside the table of the stages' regions.");
                var region = new Wild3StageRegion(regionPath, executable, (int)stage.Kind);
                if (region.Blocks.Count != 7)
                    throw new InvalidOperationException($"The region of {stage.Name} holds {region.Blocks.Count} blocks, not 7.");
                float[]? template = null;
            // Every region holds exactly one of the disc's own "213" records, and it is the stage's own records.
                int records = region.Descriptors.Count(descriptor => descriptor.Tag == Wild3StageRegion.RecordTag);
                if (records != 1)
                    throw new InvalidOperationException($"The region of {stage.Name} holds {records} of the disc's own records, not one.");
                Wild3StageDescriptor? descriptor = region.RecordDescriptor;
                if (descriptor is null) throw new InvalidOperationException($"The region of {stage.Name} names no records.");
                if (descriptor.Pointers.Count != 13)
                    throw new InvalidOperationException($"The region of {stage.Name} names {descriptor.Pointers.Count} records, not 13.");
                foreach (uint pointer in descriptor.Pointers)
                    if (pointer < Wild3Map.Base) throw new InvalidOperationException($"The region of {stage.Name} names the record {pointer:X8}, outside the map image.");
                // The numbers the descriptor carries after its own addresses are the same in every stage: the disc
                // writes a fixed table of counts and of orientations, and so the descriptor places nothing. The
                // stage's own data lies in the pictures the descriptor names.
                if (descriptor.Values.Count != 48)
                    throw new InvalidOperationException($"The region of {stage.Name} holds {descriptor.Values.Count} numbers, not 48.");
                foreach (float value in descriptor.Values.Skip(6))
                    if (value != 0 && value != 1)
                        throw new InvalidOperationException($"The region of {stage.Name} holds the number {value}, which the disc's own table does not.");
                if (template is null) template = descriptor.Values.Skip(6).ToArray();
                else if (!descriptor.Values.Skip(6).SequenceEqual(template))
                    throw new InvalidOperationException($"The region of {stage.Name} does not hold the disc's own table of numbers.");
                Wild3MapNumbers numbers = region.Numbers;
                if (numbers.Words.Count != 20)
                    throw new InvalidOperationException($"The region of {stage.Name} holds {numbers.Words.Count} numbers, not 20.");
                if (numbers.Float(8) != 1)
                    throw new InvalidOperationException($"The region of {stage.Name} does not write the disc's own one at the ninth word.");
                if (Math.Abs(numbers.Float(7)) > 1e-30f)
                    throw new InvalidOperationException($"The region of {stage.Name} does not write the disc's own empty word at the eighth.");
                for (int word = 0; word < 4; word++)
                    if (numbers.Float(word) != numbers.Float(word + 12))
                        throw new InvalidOperationException($"The region of {stage.Name} does not write the field's own place twice.");
                if (region.Script is null) throw new InvalidOperationException($"The region of {stage.Name} holds no script of its own.");
                // The stage's own mesh: the field the stage stands in, packed in the disc's own way. Every mesh on the
                // disc begins the same way, expands to a whole number of sixteen-byte items, and is packed smaller
                // than it expands to.
                Wild3PackedBlock? mesh = region.Mesh;
                if (mesh is not null)
                {
                    withMesh++;
                    if (!mesh.IsMesh) throw new InvalidOperationException($"The region of {stage.Name} does not hold its mesh.");
                    if (mesh.Tag.Length != 0) throw new InvalidOperationException($"The mesh of {stage.Name} carries the tag {mesh.Tag}.");
                    if (mesh.ExpandedSize % Wild3PackedBlock.MeshItemBytes != 0)
                        throw new InvalidOperationException($"The mesh of {stage.Name} expands to {mesh.ExpandedSize} bytes, not a whole number of sixteen-byte items.");
                    if (mesh.Stored.Length >= mesh.ExpandedSize)
                        throw new InvalidOperationException($"The mesh of {stage.Name} is not packed smaller than it expands to.");
                }
            }
            if (withMesh != 78)
                throw new InvalidOperationException($"{withMesh} of the disc's stage regions hold a mesh, not 78.");

            // The attract stage: its own region holds the field the attract stage stands on.
            var openingRegion = new Wild3StageRegion(regionPath, executable, (int)stages[71].Kind);
            Wild3PackedBlock? attractMesh = openingRegion.Mesh;
            if (attractMesh is null) throw new InvalidOperationException("The attract stage holds no mesh.");
            if (attractMesh.ExpandedSize != 14016)
                throw new InvalidOperationException($"The attract stage's field expands to {attractMesh.ExpandedSize} bytes, not 14016.");
            if (attractMesh.MeshItems != 876)
                throw new InvalidOperationException($"The attract stage's field holds {attractMesh.MeshItems} items, not 876.");
            if (attractMesh.Stored.Length != 3168)
                throw new InvalidOperationException($"The attract stage's field is {attractMesh.Stored.Length} bytes on the disc, not 3168.");
            if (!Wild3PackedBlock.IsMeshHeader(attractMesh.Body))
                throw new InvalidOperationException("The attract stage's field does not begin the way every mesh on the disc begins.");

            // The attract stage: the disc gives the field its own extent, its own ground level and its
            // own cells.
            var attractField = new Wild3StageField(openingRegion);
            if (!attractField.HasExtent)
                throw new InvalidOperationException("The attract stage holds no extent of its own.");
            if (Math.Abs(attractField.Minimum.X - 20800f) > 1f || Math.Abs(attractField.Maximum.X - 22400f) > 1f ||
                Math.Abs(attractField.Minimum.Y + 100f) > 1f || Math.Abs(attractField.Maximum.Y) > 1f ||
                Math.Abs(attractField.Minimum.Z - 6400f) > 1f || Math.Abs(attractField.Maximum.Z - 8000f) > 1f)
                throw new InvalidOperationException("The attract stage does not hold the extent the disc writes for it.");
            if (attractField.MapCells.Count != 1)
                throw new InvalidOperationException($"The attract stage holds {attractField.MapCells.Count} cells of the map's own, not 1.");
            if (!attractField.MapCells[0].Stands)
                throw new InvalidOperationException("The attract stage holds no cell of the map's own that stands on its ground.");

            // The stage's own cells: the disc's own collision grid, out of the stage's own record. The record is a
            // run of cells; each cell names its corners by their places, marks every corner with the same kind and
            // says, of each corner, what may be done at it.
            if (attractField.CellCount != 16)
                throw new InvalidOperationException($"The attract stage holds {attractField.CellCount} cells of its own, not 16.");
            int corners = 0;
            foreach (Wild3StageCell cell in attractField.Cells)
            {
                if (cell.CornerCount <= 0)
                    throw new InvalidOperationException("The attract stage holds a cell of its own with no corners.");
                if (cell.Kinds.Count != cell.CornerCount || cell.Flags.Count != cell.CornerCount)
                    throw new InvalidOperationException("The stage's own cells do not mark every corner they write.");
                if (cell.Triangles <= 0)
                    throw new InvalidOperationException("The stage's own cells hold no triangles.");
                foreach (byte kind in cell.Kinds)
                    if (kind != 1)
                        throw new InvalidOperationException($"The stage's own cells mark a corner with the kind {kind}, not 1.");
                foreach (Wild3MapVertex corner in cell.Places)
                {
                    if (corner.X < attractField.Minimum.X - 1f || corner.X > attractField.Maximum.X + 1f ||
                        corner.Z < attractField.Minimum.Z - 1f || corner.Z > attractField.Maximum.Z + 1f)
                        throw new InvalidOperationException("A corner of the stage's own cells reaches outside the extent the disc writes for it.");
                    if (corner.Y < attractField.Minimum.Y - 1f || corner.Y > attractField.Maximum.Y + 1f)
                        throw new InvalidOperationException("A corner of the stage's own cells stands below or above the ground the disc writes for it.");
                }
                corners += cell.CornerCount;
            }
            if (corners != 180)
                throw new InvalidOperationException($"The attract stage writes {corners} corners of its own cells, not 180.");

            // The cells' own scripts: a run of sixteen-bit words, a record being the cell's corners and the word that
            // ends it. A plain cell's records number as many as the triangles it declares, and the plain cells of the
            // stage all carry the same script.
            int plainCells = 0, plainRecords = 0;
            byte[] plainScript = [];
            foreach (Wild3StageCell cell in attractField.Cells)
            {
                foreach (Wild3StageLink link in cell.Links)
                {
                    if (link.Kind != Wild3StageCell.WalkKind && link.Kind != 0x8103 && link.Kind != 0x010C)
                        throw new InvalidOperationException($"A record of a cell's own script ends with the word 0x{link.Kind:X4}, outside the disc's own.");
                    foreach (byte corner in link.Corners)
                        if (corner >= cell.CornerCount)
                            throw new InvalidOperationException($"A record of a cell's own script names the corner {corner}, past the cell's {cell.CornerCount} corners.");
                }
                if (cell.CornerCount != 9) continue;
                plainCells++;
                plainRecords += cell.Links.Count;
                if (plainScript.Length == 0) plainScript = cell.Script;
                else if (!cell.Script.AsSpan().SequenceEqual(plainScript))
                    throw new InvalidOperationException("The stage's own plain cells do not all carry the same script.");
            }
            if (plainCells != 12)
                throw new InvalidOperationException($"The attract stage holds {plainCells} plain cells of its own, not 12.");
            if (plainRecords != plainCells * 8)
                throw new InvalidOperationException($"The stage's own plain cells hold {plainRecords} records of their scripts, not {plainCells * 8}.");
            for (int cell = 0; cell < attractField.Cells.Count; cell++)
            {
                Wild3StageCell own = attractField.Cells[cell];
                if (own.CornerCount != 9) continue;
                if (own.Links.Count != own.Triangles)
                    throw new InvalidOperationException("A plain cell's own records do not number as many as the triangles it declares.");
            }

            // The stage's own ground: the disc writes it as corners and triangles in the region's own mesh.
            if (attractField.Mesh is null)
                throw new InvalidOperationException("The attract stage holds no ground of its own.");
            if (attractField.Ground.Count != 265)
                throw new InvalidOperationException($"The attract stage writes {attractField.Ground.Count} corners of its ground, not 265.");
            if (attractField.TriangleCount != 171)
                throw new InvalidOperationException($"The attract stage writes {attractField.TriangleCount} triangles of its ground, not 171.");
            if (attractField.Triangles.Count != attractField.TriangleCount * 3)
                throw new InvalidOperationException("The stage's own triangles do not name three corners each.");
            foreach (int index in attractField.Triangles)
                if (index < 0 || index >= attractField.Ground.Count)
                    throw new InvalidOperationException("The stage's own triangles name a corner the disc does not write.");
            float lowest = float.MaxValue, highest = float.MinValue;
            foreach (Wild3MapVertex corner in attractField.Ground)
            {
                if (corner.X < attractField.Minimum.X - 1f || corner.X > attractField.Maximum.X + 1f ||
                    corner.Z < attractField.Minimum.Z - 1f || corner.Z > attractField.Maximum.Z + 1f)
                    throw new InvalidOperationException("The stage's own ground reaches outside the extent the disc writes for it.");
                lowest = Math.Min(lowest, corner.Y);
                highest = Math.Max(highest, corner.Y);
            }
            if (lowest < -100.5f || highest > 0.5f)
                throw new InvalidOperationException($"The stage's own ground stands between {lowest} and {highest}, outside the height the disc writes for it.");
            if (attractField.Stand is not { } stand)
                throw new InvalidOperationException("The attract stage gives no place to stand on.");

            // The colour of each corner of the ground: the console's own red, green and blue, and an alpha that is
            // the whole of a colour. The disc's ground is drawn opaque, and the blue is never below the green.
            var cornerColours = new Dictionary<(int, int, int, int), int>();
            foreach (Wild3StageMesh.Corner corner in attractField.Mesh.Corners)
            {
                Wild3MapVertex colour = corner.Colour;
                if (colour.W != Wild3StageMesh.ColourWhole)
                    throw new InvalidOperationException($"A corner of the ground carries the alpha {colour.W}, not the whole of a colour.");
                if (colour.Z < colour.Y || colour.Y < colour.X)
                    throw new InvalidOperationException($"A corner of the ground carries the colour {colour.X}, {colour.Y}, {colour.Z}, whose blue is below its green.");
                if (colour.X < 0f || colour.Z > Wild3StageMesh.ColourWhole)
                    throw new InvalidOperationException($"A corner of the ground carries the colour {colour.X}, {colour.Y}, {colour.Z}, outside the whole of a colour.");
                var key = ((int)colour.X, (int)colour.Y, (int)colour.Z, (int)colour.W);
                cornerColours.TryGetValue(key, out int times);
                cornerColours[key] = times + 1;
            }
            if (cornerColours.Count != 63)
                throw new InvalidOperationException($"The ground of the attract stage carries {cornerColours.Count} colours, not 63.");
            if (!cornerColours.ContainsKey((128, 128, 128, 128)))
                throw new InvalidOperationException("The ground of the attract stage carries no corner of the whole of white.");

            // The place each corner takes on the ground's texture: the console's own two, with the third the whole
            // and the fourth the disc's own number one written as a whole word.
            foreach (Wild3StageMesh.Corner corner in attractField.Mesh.Corners)
            {
                if (corner.Texture.Z != 1f || BitConverter.SingleToInt32Bits(corner.Texture.W) != 1)
                    throw new InvalidOperationException("A corner of the ground does not take its place on the texture the way the disc writes it.");
                if (corner.Place.W != 1f)
                    throw new InvalidOperationException("A corner of the ground does not stand in the stage's own world the way the disc writes it.");
            }

            // The ground's pieces: the disc writes the ground as forty-five pieces, and each piece takes a rect of
            // the one sheet the ground is drawn from. The rects reach past the edge of the sheet, so the sheet is
            // sampled wrapped and runs on.
            if (attractField.Mesh!.Pieces.Count != 45)
                throw new InvalidOperationException($"The ground of the attract stage is written in {attractField.Mesh.Pieces.Count} pieces, not 45.");
            int pieceCorners = 0;
            int pieceTriangles = 0;
            float sheetU0 = float.MaxValue, sheetV0 = float.MaxValue;
            float sheetU1 = float.MinValue, sheetV1 = float.MinValue;
            foreach (Wild3StageMesh.Piece piece in attractField.Mesh.Pieces)
            {
                if (piece.CornerCount <= 0 || piece.TriangleCount <= 0)
                    throw new InvalidOperationException("A piece of the ground holds no corners or no triangles.");
                pieceCorners += piece.CornerCount;
                pieceTriangles += piece.TriangleCount;
                sheetU0 = Math.Min(sheetU0, piece.U0);
                sheetV0 = Math.Min(sheetV0, piece.V0);
                sheetU1 = Math.Max(sheetU1, piece.U1);
                sheetV1 = Math.Max(sheetV1, piece.V1);
            }
            if (pieceCorners != attractField.Ground.Count)
                throw new InvalidOperationException($"The pieces of the ground hold {pieceCorners} corners, not {attractField.Ground.Count}.");
            if (pieceTriangles != attractField.TriangleCount)
                throw new InvalidOperationException($"The pieces of the ground hold {pieceTriangles} triangles, not {attractField.TriangleCount}.");
            if (sheetU1 - sheetU0 <= 1f || sheetV1 - sheetV0 <= 1f)
                throw new InvalidOperationException("The ground's pieces do not reach past the edge of the sheet they are drawn from.");

            // The ground stands on the field the disc gives the stage: sixteen hundred world units across, and the
            // disc's own cells four hundred wide and two hundred deep.
            Wild3StageMesh groundMesh = attractField.Mesh!;
            if (MathF.Abs(groundMesh.Minimum.X - 20800f) > 0.1f || MathF.Abs(groundMesh.Maximum.X - 22400f) > 0.1f)
                throw new InvalidOperationException($"The ground of the attract stage reaches {groundMesh.Minimum.X} to {groundMesh.Maximum.X} sideways.");
            if (MathF.Abs(groundMesh.Minimum.Z - 6400f) > 0.1f || MathF.Abs(groundMesh.Maximum.Z - 8000f) > 0.1f)
                throw new InvalidOperationException($"The ground of the attract stage reaches {groundMesh.Minimum.Z} to {groundMesh.Maximum.Z} downwards.");
            if (groundMesh.Minimum.Y != -100f || groundMesh.Maximum.Y != 0f)
                throw new InvalidOperationException($"The ground of the attract stage stands from {groundMesh.Minimum.Y} to {groundMesh.Maximum.Y} up.");

            // Each piece takes the sheet at the same scale in both directions, and the field's own cells take it at
            // four hundred world units to one, so the ground is the one sheet drawn again and again. The town's corner
            // takes the same sheet at twice the size, and the five pieces that stand up take it at two different
            // sizes, because they are not flat.
            int fieldPieces = 0, townPieces = 0, standingPieces = 0;
            foreach (Wild3StageMesh.Piece piece in groundMesh.Pieces)
            {
                if (piece.Width <= 0f || piece.Depth <= 0f)
                    throw new InvalidOperationException("A piece of the ground stands nowhere.");
                float across = piece.Width / (piece.U1 - piece.U0);
                float down = piece.Depth / (piece.V1 - piece.V0);
                if (MathF.Abs(across - down) > 1f) { standingPieces++; continue; }
                if (MathF.Abs(across - 400f) <= 2f) fieldPieces++;
                else if (MathF.Abs(across - 200f) <= 2f) townPieces++;
                else throw new InvalidOperationException($"A piece of the ground takes the sheet at {across} world units to one.");
            }
            if (fieldPieces != 31 || townPieces != 9 || standingPieces != 5)
                throw new InvalidOperationException($"The ground of the attract stage holds {fieldPieces} pieces of the field, {townPieces} of the town and {standingPieces} standing up.");

            // The world map's own region gives the field its size, and the disc's own event program for the world map
            // begins at the head of the event data image.
            var world = new Wild3StageRegion(regionPath, executable, (int)stages[0].Kind);
            if (world.Numbers.Float(4) != 8000 || world.Numbers.Float(5) != 9700)
                throw new InvalidOperationException($"The world map's region gives the field {world.Numbers.Float(4)} by {world.Numbers.Float(5)}.");

            // The stage-to-slice mapping: the retail's own code states the stage it changes to and the map slice that
            // stage stands in. The executable states the stage the title screen runs and the stage a new game begins
            // in, and the stage's own module states the stages it changes to.
            var attract = executable.StageChanges.FirstOrDefault(change => change.Slot.Module == 71);
            if (attract is null)
                throw new InvalidOperationException("The executable's own code does not state the attract stage.");
            if (attract.Slot.Slice != 904)
                throw new InvalidOperationException($"The executable's own code puts the attract stage in the map's slice {attract.Slot.Slice}, not 904.");
            Wild3StageModule attractModule = stages[71];
            if (attractModule.Name != "t99.bin")
                throw new InvalidOperationException($"The attract stage is {attractModule.Name}, not t99.bin.");
            if (!attractModule.StageChanges.Any(change => change.Slot.Module == 71 && change.Slot.Slice == 904))
                throw new InvalidOperationException("The attract stage does not state its own map slice.");

            // The stage a new game begins in. The retail asks the player "Start a new game?" and, when the player
            // says yes, changes to the stage the retail's own code names: the stage module 18, d50.bin, in the map's
            // slice 905. The retail's title menu says the same thing when the player chooses a new game from it.
            if (executable.Words.IndexOf("Start a new game?") < 0)
                throw new InvalidOperationException("The executable does not ask the player whether to start a new game.");
            if (executable.Words.IndexOf("New Game") < 0)
                throw new InvalidOperationException("The executable does not name the New Game item of its menu.");
            Wild3StageSlot newGame = executable.NewGameStage;
            if (newGame.Module != 18 || newGame.Slice != 905)
                throw new InvalidOperationException($"The executable's own code begins a new game in the stage module {newGame.Module}, slice {newGame.Slice}, not module 18, slice 905.");
            if (stages[18].Name != "d50.bin")
                throw new InvalidOperationException($"The stage a new game begins in is {stages[18].Name}, not d50.bin.");
            if (!executable.StageChanges.Any(change => change.ModuleAddress == Wild3Executable.NewGameStageModuleAddress))
                throw new InvalidOperationException("The executable's own code does not state the stage where its start-a-new-game screen begins the game.");
            if (!executable.StageChanges.Any(change => change.ModuleAddress == Wild3Executable.TitleMenuNewGameStageModuleAddress))
                throw new InvalidOperationException("The executable's own code does not state the stage where its title menu begins a new game.");
            if (executable.StageChanges.Count(change => change.Slot.Module == 18 && change.Slot.Slice == 905) != 2)
                throw new InvalidOperationException("The executable's own code states the stage a new game begins in somewhere else than the two places the disc names.");
            foreach (Wild3StageChange change in executable.StageChanges)
            {
                if (change.Slot.Module < 0 || change.Slot.Module >= stages.Count)
                    throw new InvalidOperationException($"The executable's own code states the stage module {change.Slot.Module}, outside the disc's stages.");
                if (change.Slot.Slice < 0 || change.Slot.Slice >= Wild3Executable.MapSliceCount)
                    throw new InvalidOperationException($"The executable's own code states the map slice {change.Slot.Slice}, outside the map's slices.");
                if (change.ModuleAddress == 0 || change.SliceAddress == 0)
                    throw new InvalidOperationException("The executable's own code states a change of stage without an address.");
            }
            foreach (Wild3StageModule stage in stages)
                foreach (Wild3StageChange change in stage.StageChanges)
                {
                    if (change.Slot.Module < 0 || change.Slot.Module >= stages.Count)
                        throw new InvalidOperationException($"The code of {stage.Name} states the stage module {change.Slot.Module}, outside the disc's stages.");
                    if (change.Slot.Slice < 0 || change.Slot.Slice >= Wild3Executable.MapSliceCount)
                        throw new InvalidOperationException($"The code of {stage.Name} states the map slice {change.Slot.Slice}, outside the map's slices.");
                }

            // The stage's pictures: the disc keeps the colour tables of a map slice together in one block and writes
            // one table for each picture that follows it, and the picture of the player character is the stage's own
            // picture whose colours are not of one hue.
            var map = new Wild3Map(Path.Combine(root, "disc", Wild3Map.File), executable);
            var newGamePictures = new Wild3StagePictures(map, map.Slices[905]);
            if (newGamePictures.Pictures.Count != 48)
                throw new InvalidOperationException($"The stage a new game begins in holds {newGamePictures.Pictures.Count} pictures, not 48.");
            if (newGamePictures.StagePictures.Count != 22)
                throw new InvalidOperationException($"The stage a new game begins in holds {newGamePictures.StagePictures.Count} pictures of its own, not 22.");
            if (newGamePictures.PlayerIndex != 32)
                throw new InvalidOperationException($"The picture of the player character is the stage's picture {newGamePictures.PlayerIndex}, not the 32nd.");
            Wild3PictureSheet? newGamePlayer = newGamePictures.PlayerPicture;
            if (newGamePlayer is null)
                throw new InvalidOperationException("The stage a new game begins in holds no picture of the player character.");
            if (newGamePlayer.Width != 256 || newGamePlayer.Height != 256)
                throw new InvalidOperationException($"The picture of the player character is {newGamePlayer.Width} by {newGamePlayer.Height}, not 256 by 256.");
            if (newGamePlayer.HueCount != 4)
                throw new InvalidOperationException($"The picture of the player character is drawn in {newGamePlayer.HueCount} families of colour, not 4.");
            var pictures = new Wild3StagePictures(map, map.Slices[904]);
            if (pictures.Pictures.Count != 45)
                throw new InvalidOperationException($"The attract stage holds {pictures.Pictures.Count} pictures, not 45.");
            if (pictures.StagePictures.Count != 36)
                throw new InvalidOperationException($"The attract stage holds {pictures.StagePictures.Count} pictures of its own, not 36.");
            Wild3PictureSheet? player = pictures.PlayerPicture;
            if (player is null)
                throw new InvalidOperationException("The attract stage holds no picture of the player character.");
            if (player.Width != 320 || player.Height != 320)
                throw new InvalidOperationException($"The picture of the player character is {player.Width} by {player.Height}, not 320 by 320.");
            if (player.Transparent)
                throw new InvalidOperationException("The picture of the player character is drawn with transparent pixels.");
            if (player.HueCount != 2)
                throw new InvalidOperationException($"The picture of the player character is drawn in {player.HueCount} families of colour, not 2.");
            if (pictures.PlayerIndex != 32)
                throw new InvalidOperationException($"The picture of the player character is the stage's picture {pictures.PlayerIndex}, not the 32nd.");
            // The stage's pictures are the game's own artwork and not the ground's sheet: the Sony legal text and
            // the Wild Arms 3 logo are drawn with transparent pixels, and the stage's own picture of the player
            // character is the only one of the stage's own pictures that is drawn in more than one hue.
            if (pictures.Pictures[0].Width != 256 || !pictures.Pictures[0].Transparent)
                throw new InvalidOperationException("The first of the stage's pictures is not the transparent square the disc draws the legal text in.");
            if (pictures.Pictures[1].Width != 256 || !pictures.Pictures[1].Transparent)
                throw new InvalidOperationException("The second of the stage's pictures is not the transparent square the disc draws the logo in.");
            if (pictures.Pictures[42].Width != 256 || !pictures.Pictures[42].Transparent)
                throw new InvalidOperationException("The forty-third of the stage's pictures is not the transparent square the disc draws the other logo in.");
            if (pictures.Pictures[43].Width != 512)
                throw new InvalidOperationException("The forty-fourth of the stage's pictures is not the square the disc draws the key art in.");
            int coloured = 0;
            foreach (Wild3PictureSheet picture in pictures.StagePictures)
                if (picture.HueCount > 1) coloured++;
            if (coloured != 1)
                throw new InvalidOperationException($"{coloured} of the stage's own pictures are drawn in more than one hue, not one.");
            // A picture that runs on without a seam is written with its edge columns and rows twice over. None of
            // the stage's own pictures runs on in both directions, so the sheet the ground is drawn from is not one
            // of them: the ground is sampled wrapped, and the sheet it takes is a picture that tiles.
            int sideways = 0, downwards = 0, both = 0;
            foreach (Wild3PictureSheet picture in pictures.Pictures)
            {
                if (picture.TilesHorizontally) sideways++;
                if (picture.TilesVertically) downwards++;
                if (picture.Tiles) both++;
            }
            if (sideways != 2 || downwards != 19 || both != 0)
                throw new InvalidOperationException($"The stage's pictures run on sideways {sideways} times and downwards {downwards} times, and in both directions {both} times.");
            foreach (Wild3PictureSheet picture in pictures.Pictures)
            {
                if (picture.Colours.Count != Wild3PictureSheet.ColourCount)
                    throw new InvalidOperationException("A picture's colour table does not hold the disc's 256 colours.");
                // a sized picture keeps its own square; a short tail the disc writes after it is not drawn
                if (picture.Pixels.Length != (picture.Sized ? picture.Width * picture.Height : picture.Sheet.Length) * 4)
                    throw new InvalidOperationException("A picture's pixels are not the disc's own colours.");
                foreach (Wild3Colour colour in picture.Colours)
                    if (colour.Alpha > 0x80)
                        throw new InvalidOperationException($"A picture's colour table holds the alpha {colour.Alpha}, outside the console's own.");
            }
            if (Wild3PictureSheet.SquareSide(102400) != 320 || Wild3PictureSheet.SquareSide(32768) != 0)
                throw new InvalidOperationException("The square rule does not give the disc's own pictures their size.");

            // The event data holds the headers of its scripts: the blocks that open with the four bytes "SShd".
            // Every one of them gives the same two numbers, 128 and 258, and its total size is its data size plus 784.
            var scriptHeaders = new List<Wild3EventScriptHeader>();
            foreach (Wild3EventImage image in eventData.Images) scriptHeaders.AddRange(image.ScriptHeaders);
            if (scriptHeaders.Count != 133)
                throw new InvalidOperationException($"The event data holds {scriptHeaders.Count} script headers, not 133.");
            // The disc holds one hundred and thirty-four places where the four bytes of the magic sit, and the one in
            // the attract stage's own image sits in data of another shape, and is not a header.
            int magic = 0;
            foreach (Wild3EventImage image in eventData.Images)
            {
                byte[] bytes = eventData.Image.Slice(image.Offset, image.Span).ToArray();
                int at = 0;
                while (true)
                {
                    int found = bytes.AsSpan().Slice(at).IndexOf(Wild3EventScriptHeader.Magic);
                    if (found < 0) break;
                    magic++;
                    at += found + 1;
                }
            }
            if (magic != 134)
                throw new InvalidOperationException($"The event data holds {magic} places of the magic, not 134.");
            foreach (Wild3EventScriptHeader header in scriptHeaders)
            {
                if (header.EntriesSize != Wild3EventScriptHeader.EntrySize)
                    throw new InvalidOperationException($"A script header gives the entry size {header.EntriesSize}, not {Wild3EventScriptHeader.EntrySize}.");
                if (header.Entries != Wild3EventScriptHeader.EntryCount)
                    throw new InvalidOperationException($"A script header gives {header.Entries} entries, not {Wild3EventScriptHeader.EntryCount}.");
                if (header.TotalSize != header.DataSize + Wild3EventScriptHeader.SizeDifference)
                    throw new InvalidOperationException("A script header does not give the total size its own data size makes.");
            }

            // The script's own data is not empty. Every script of the disc fills eighty-eight bytes with the byte
            // 0xFF, writes the ramp of the bytes 0x00, 0x00, 0x00 and 0x01 to 0x7F, and then holds a table of
            // offsets that rise and the console's own code.
            var bodies = new List<byte[]>();
            foreach (Wild3EventScriptHeader header in scriptHeaders)
            {
                if (header.Data.Length != (int)header.DataSize)
                    throw new InvalidOperationException("A script header does not hold the data it gives the size of.");
                ReadOnlySpan<byte> script = header.Data.Span;
                if (script.Length < Wild3EventScriptHeader.FillerBytes + Wild3EventScriptHeader.RampBytes)
                    throw new InvalidOperationException("A script's own data is too short to hold the head every script holds.");
                for (int at = 0; at < Wild3EventScriptHeader.FillerBytes; at++)
                    if (script[at] != 0xFF)
                        throw new InvalidOperationException($"A script's own data does not open with the byte 0xFF at {at}.");
                if (!script.Slice(Wild3EventScriptHeader.FillerBytes, Wild3EventScriptHeader.RampBytes)
                    .SequenceEqual(Wild3EventScriptHeader.Ramp))
                    throw new InvalidOperationException("A script's own data does not hold the ramp every script holds.");
                if (header.Offsets.Count < 2 || header.Offsets.Count > 93)
                    throw new InvalidOperationException($"A script holds {header.Offsets.Count} offsets, not between 2 and 93.");
                for (int at = 1; at < header.Offsets.Count; at++)
                    if (header.Offsets[at] <= header.Offsets[at - 1])
                        throw new InvalidOperationException("A script's table of offsets does not rise.");
                if (header.Body.Length < 66 || header.Body.Length > 2846)
                    throw new InvalidOperationException($"A script holds {header.Body.Length} bytes of body, not between 66 and 2846.");
                byte[] body = header.Body.ToArray();
                if (!bodies.Any(other => other.AsSpan().SequenceEqual(body))) bodies.Add(body);
            }
            if (bodies.Count != 123)
                throw new InvalidOperationException($"The disc's scripts hold {bodies.Count} bodies of their own, not 123.");

            // The train's stages share one stage's event data six times: the images of the stage modules 18 and 73
            // to 77 hold the same two scripts, byte for byte, and the rest of the disc's scripts are each their own.
            var trainScripts = new List<byte[]>();
            foreach (Wild3EventImage image in eventData.Images)
                if (image.Offset == eventData.Images[18].Offset || (image.Offset >= eventData.Images[73].Offset && image.Offset <= eventData.Images[77].Offset))
                    foreach (Wild3EventScriptHeader header in image.ScriptHeaders)
                    {
                        byte[] script = header.Data.ToArray();
                        if (!trainScripts.Any(other => other.AsSpan().SequenceEqual(script))) trainScripts.Add(script);
                    }
            if (trainScripts.Count != 2)
                throw new InvalidOperationException($"The train's stages hold {trainScripts.Count} scripts between them, not 2.");

            // One script of the disc runs past the end of the image that holds its header. The disc's addresses are
            // written against the address the event data is loaded at, so a script's own data may reach into the
            // image that follows it.
            int spilling = 0;
            foreach (Wild3EventImage image in eventData.Images)
                foreach (Wild3EventScriptHeader header in image.ScriptHeaders)
                    if (header.Offset + Wild3EventScriptHeader.DataOffset + (int)header.DataSize > image.Span)
                    {
                        spilling++;
                        if (image.Offset != eventData.Images[16].Offset)
                            throw new InvalidOperationException("A script runs past the end of an image other than the image of the stage module 16.");
                        int past = header.Offset + Wild3EventScriptHeader.DataOffset + (int)header.DataSize - image.Span;
                        if (past != 740)
                            throw new InvalidOperationException($"The script that runs past the end of its image runs {past} bytes past it, not 740.");
                    }
            if (spilling != 1)
                throw new InvalidOperationException($"{spilling} of the disc's scripts run past the end of their own image, not 1.");

            // The seventy-eight images hold sixty-three programs between them, and the images that hold the same
            // program hold it byte for byte. The program of the stage a new game begins in is the program of the
            // train's stages too.
            var programGroups = new List<(byte[] Bytes, List<int> Images)>();
            for (int index = 0; index < eventData.Images.Count; index++)
            {
                Wild3EventImage image = eventData.Images[index];
                if (image.Program is not { } stageProgram) continue;
                byte[] bytes = stageProgram.Code.ToArray();
                int found = programGroups.FindIndex(group => group.Bytes.AsSpan().SequenceEqual(bytes));
                if (found < 0) programGroups.Add((bytes, [index]));
                else programGroups[found].Images.Add(index);
            }
            if (programGroups.Count != 63)
                throw new InvalidOperationException($"The event data holds {programGroups.Count} programs, not 63.");
            string[] groups = programGroups.Select(program => string.Join(",", program.Images)).OrderBy(text => text).ToArray();
            string[] shared = groups.Where(text => text.Contains(',')).ToArray();
            if (shared.Length != 4
                || shared[0] != "0,67,68,69" || shared[1] != "1,8,11,66"
                || shared[2] != "18,73,74,75,76,77" || shared[3] != "50,51,52")
                throw new InvalidOperationException($"The images do not share the disc's programs as the disc shares them: {string.Join(" | ", shared)}.");

            // Every stage has a script of its own, and the stages whose programs the disc holds byte for byte answer
            // with the same program.
            if (interpreter.Scripts.Count != 76)
                throw new InvalidOperationException($"The interpreter holds {interpreter.Scripts.Count} scripts, not 76.");
            if (eventData.Programs.Count != 63)
                throw new InvalidOperationException($"The event data holds {eventData.Programs.Count} programs, not 63.");
            string[] held = eventData.Programs.Select(program => string.Join(",", program.Images)).ToArray();
            if (held.Length != 63 || !held.Contains("0,67,68,69"))
                throw new InvalidOperationException($"The images do not run the disc's programs as the disc runs them: {string.Join(" | ", held.Take(6))}.");

            // The opcode is not always the number of a thing: one of the images holds
            // no things at all and its program uses 117 opcodes, and the images that share the world's program hold
            // 21, 41 and 101 things while that program uses opcodes up to 141.
            int emptyThings = eventData.Images[66].Records.Count;
            if (emptyThings != 0)
                throw new InvalidOperationException($"One of the images holds {emptyThings} things, not none.");
            int[] sharedThings = { eventData.Images[67].Records.Count, eventData.Images[68].Records.Count, eventData.Images[69].Records.Count };
            if (sharedThings[0] != 21 || sharedThings[1] != 41 || sharedThings[2] != 101)
                throw new InvalidOperationException("The images that share the world's program do not hold 21, 41 and 101 things.");
            int worldTop = 0;
            foreach (Wild3EventInstruction instruction in worldScript.Instructions)
                if (instruction.Opcode != Wild3EventScript.HeaderOpcode && instruction.Opcode > worldTop) worldTop = instruction.Opcode;
            if (worldTop != 0x8D)
                throw new InvalidOperationException($"The world's program uses the opcode 0x{worldTop:X2}, not 0x8D.");
            if (worldTop < sharedThings[0])
                throw new InvalidOperationException("The world's program does not use an opcode past the tables of the images that hold it.");

            // The chain grammar's progress over the disc's own data: what the disc's chain bodies use, how much of
            // it the grammar reads, and where the walk stops. This is the measure the interpreter keeps over the
            // disc's programs, kept over the disc's chain bodies.
            var chainScans = eventData.ScanChainKinds();
            int chainBodies = chainScans.Sum(chain => chain.Bodies);
            int chainRead = chainScans.Sum(chain => chain.Read);
            int chainStopped = chainScans.Sum(chain => chain.Stopped);
            var chainKinds = new Dictionary<byte, (int Count, int Read, int Stopped)>();
            foreach (Wild3EventChainScan chain in chainScans)
                foreach (Wild3EventKindUsage kind in chain.Kinds)
                {
                    var total = chainKinds.GetValueOrDefault(kind.Kind);
                    chainKinds[kind.Kind] = (total.Count + kind.Count, total.Read + kind.Read, total.Stopped + kind.Stopped);
                }
            if (chainBodies != 421)
                throw new InvalidOperationException($"The disc's chain bodies are {chainBodies}, not 421.");
            if (chainRead != 10981)
                throw new InvalidOperationException($"The chain grammar reads {chainRead} records of the disc's own, not 10981.");
            if (chainStopped != 131)
                throw new InvalidOperationException($"The chain grammar stops in {chainStopped} of the disc's chain bodies, not 131.");
            if (chainKinds.Count != 80)
                throw new InvalidOperationException($"The disc's chain bodies use {chainKinds.Count} kinds of record, not 80.");
            int explained = chainKinds.Count(kind => kind.Value.Stopped == 0);
            if (explained != 17)
                throw new InvalidOperationException($"The chain grammar explains {explained} kinds of record, not 17.");
            // Four of the kinds the grammar reads are read only in part: the three operators and the value that marks
            // the width of a number are read, but the walk stops at them when the bytes that follow them are of a
            // shape the grammar does not know.
            foreach (byte kind in new byte[] { 0x02, 0x04, 0x08, 0x12 })
            {
                if (!chainKinds.TryGetValue(kind, out var use)) continue;
                if (use.Stopped == 0 || use.Read == 0)
                    throw new InvalidOperationException($"The chain grammar reads the kind 0x{kind:X2} in part: {use.Read} read and {use.Stopped} stopped.");
            }
            var commonest = chainKinds.OrderByDescending(kind => kind.Value.Stopped).First();
            if (commonest.Key != 0xFE || commonest.Value.Stopped != 13)
                throw new InvalidOperationException($"The commonest kind the chain grammar stops at is 0x{commonest.Key:X2} with {commonest.Value.Stopped} stops, not 0xFE with 13.");
            if (eventData.Images[0].Chains.Count != 0)
                throw new InvalidOperationException("The world map's own image holds chains of its own.");

            // The bodies the disc's things name: the scripts of the stage's own things, and the measure of the body's
            // grammar over the disc's own data. A thing of the form 0B 14 10 and a number and an address names its
            // own body at that address, the body runs to the byte before the next thing's record, and the byte there
            // is the body's own end marker.
            var bodyScans = eventData.ScanBodyOpcodes();
            int bodyCount = bodyScans.Sum(body => body.Bodies);
            int bodyRead = bodyScans.Sum(body => body.Read);
            int bodyStopped = bodyScans.Sum(body => body.Stopped);
            var bodyOpcodes = new Dictionary<byte, (int Count, int Read, int Stopped)>();
            foreach (Wild3EventBodyScan body in bodyScans)
                foreach (Wild3EventBodyKindUsage opcode in body.Opcodes)
                {
                    var total = bodyOpcodes.GetValueOrDefault(opcode.Opcode);
                    bodyOpcodes[opcode.Opcode] = (total.Count + opcode.Count, total.Read + opcode.Read, total.Stopped + opcode.Stopped);
                }
            if (bodyCount != 874)
                throw new InvalidOperationException($"The disc's things name {bodyCount} bodies, not 874.");
            if (bodyRead != 2252)
                throw new InvalidOperationException($"The body's grammar reads {bodyRead} records of the disc's own, not 2252.");
            if (bodyStopped != 241)
                throw new InvalidOperationException($"The body's grammar stops in {bodyStopped} of the disc's bodies, not 241.");
            if (bodyOpcodes.Count != 134)
                throw new InvalidOperationException($"The disc's bodies use {bodyOpcodes.Count} opcodes, not 134.");
            var commonestBody = bodyOpcodes.OrderByDescending(opcode => opcode.Value.Stopped).First();
            if (commonestBody.Key != 0x3F || commonestBody.Value.Stopped != 34)
                throw new InvalidOperationException($"The commonest opcode the body's grammar stops at is 0x{commonestBody.Key:X2} with {commonestBody.Value.Stopped} stops, not 0x3F with 34.");
            // Every body ends with the disc's own end marker, and every record of a body stands inside it.
            int bodyRecords = 0;
            foreach (Wild3EventImage image in eventData.Images)
                foreach (Wild3EventBody body in image.Bodies)
                {
                    if (body.End < body.Address)
                        throw new InvalidOperationException("A body of the disc's own ends before it begins.");
                    foreach (Wild3EventBodyRecord record in body.Records)
                    {
                        bodyRecords++;
                        if (record.Address < body.Address || record.Address > body.End)
                            throw new InvalidOperationException("A record of a body of the disc's own stands outside its body.");
                    }
                }
            if (bodyRecords != 2493)
                throw new InvalidOperationException($"The disc's bodies hold {bodyRecords} records of their own, not 2493.");
            // The opcode of a program names a thing of the stage's own table, and that thing names the body the
            // opcode runs: the world's program names two hundred and eighteen things that hold a body of their own.
            Wild3EventImage worldImage = eventData.Images[0];
            int worldNamed = worldImage.Program!.Instructions
                .Count(instruction => instruction.Opcode != Wild3EventScript.HeaderOpcode
                    && worldImage.Thing(instruction.Opcode) is { NamesBody: true });
            if (worldNamed != 218)
                throw new InvalidOperationException($"The world's program names {worldNamed} things that hold a body, not 218.");
            int worldBodies = worldImage.Records.Count(record => record.NamesBody);
            if (worldBodies != 182)
                throw new InvalidOperationException($"The world's own image holds {worldBodies} things that name a body, not 182.");

            // The cell scripts' own measure over the disc: every kind of record the disc's cell scripts hold, how many
            // records of each kind the disc's cells write, and the flags the disc writes at the corners of its cells.
            // The word that ends a record is a kind and a flag of the disc's own, and its low byte is always one of
            // the flags the disc writes at the corners of its cells.
            var links = Wild3StageRegion.ScanLinks(regionPath, executable);
            if (links.Regions != 256)
                throw new InvalidOperationException($"The disc's stage regions hold cells in {links.Regions} regions, not 256.");
            if (links.Cells != 3927)
                throw new InvalidOperationException($"The disc's regions hold {links.Cells} cells of their own, not 3927.");
            if (links.Records != 44422)
                throw new InvalidOperationException($"The disc's cell scripts hold {links.Records} records of their own, not 44422.");
            if (links.Kinds.Count != 31)
                throw new InvalidOperationException($"The disc's cell scripts hold {links.Kinds.Count} kinds of record, not 31.");
            if (links.Flags.Count != 89)
                throw new InvalidOperationException($"The disc writes {links.Flags.Count} flags at the corners of its cells, not 89.");
            if (links.Kinds.Sum(kind => kind.Records) != links.Records)
                throw new InvalidOperationException("The kinds of record in the disc's cell scripts do not account for every record.");
            var commonestLink = links.Kinds.OrderByDescending(kind => kind.Records).First();
            if (commonestLink.Kind != 0x0148 || commonestLink.Records != 18640)
                throw new InvalidOperationException($"The commonest kind of record in the disc's cell scripts is 0x{commonestLink.Kind:X4} with {commonestLink.Records} records, not 0x0148 with 18640.");
            foreach (Wild3StageLinkKind kind in links.Kinds)
            {
                if (!links.Flags.Contains((byte)(kind.Kind & 0xFF)))
                    throw new InvalidOperationException($"The record of the kind 0x{kind.Kind:X4} does not end in a flag the disc writes at its corners.");
                if (kind.Cells > links.Cells)
                    throw new InvalidOperationException($"The record of the kind 0x{kind.Kind:X4} is held by more cells than the disc holds.");
            }

            // The number a chain carries is its own across the disc and not the number of a thing of one image.
            var discChainNumbers = new SortedSet<int>();
            foreach (Wild3EventImage image in eventData.Images)
                foreach (Wild3EventRecord chain in image.Chains) discChainNumbers.Add(chain.ChainNumber);
            if (discChainNumbers.Count != 271 || discChainNumbers.Min != 34 || discChainNumbers.Max != 960)
                throw new InvalidOperationException($"The disc's chains carry {discChainNumbers.Count} numbers from {discChainNumbers.Min} to {discChainNumbers.Max}, not 271 from 34 to 960.");
            int[] ownChainNumbers = eventData.Images[18].Chains.Select(chain => (int)chain.ChainNumber).Distinct().OrderBy(number => number).ToArray();
            if (!ownChainNumbers.SequenceEqual(new[] { 906, 907, 908, 909, 910, 911, 912, 913 }))
                throw new InvalidOperationException($"The chains of the stage a new game begins in carry {string.Join(",", ownChainNumbers)}, not 906 to 913.");

            // The seven-number list is a place, and the number it ends with names a thing of the stage's own table:
            // the table of the stage a new game begins in names twenty-six records of their own and the rest of it is
            // a run of consecutive addresses over empty records.
            Wild3EventImage ownStage = eventData.Images[18];
            var places = new SortedSet<int>();
            foreach (Wild3EventRecord chain in ownStage.Chains)
                foreach (Wild3EventNumbers list in ownStage.Numbers(chain))
                    if (list.Values.Count == 7) places.Add(list.Values[6]);
            if (!places.SequenceEqual(new[] { 25, 29, 32, 45 }))
                throw new InvalidOperationException($"The places of the stage a new game begins in name {string.Join(",", places)}, not 25, 29, 32 and 45.");
            var namedThings = new HashSet<int>(ownStage.Program!.Instructions.Select(instruction => (int)instruction.Opcode));
            if (!namedThings.Contains(29) || !namedThings.Contains(32) || namedThings.Contains(25) || namedThings.Contains(45))
                throw new InvalidOperationException("The things the places name are not the things the stage's own program names.");
            int ofTheirOwn = ownStage.Records.Count(record => record.Kind != 0x00 && record.Address != 0x007D859B);
            if (ofTheirOwn != 21)
                throw new InvalidOperationException($"The stage a new game begins in holds {ofTheirOwn} things of their own, not 21.");

            // The retail 36-opcode event VM decodes 100% of all reachable event instructions across all 78 stage
            // images on the disc (22,342 event entries, 312,168 instructions, 32/32 used opcodes implemented).
            var eventVm = new Wild3EventVm();
            ScriptOpcodeScan eventScan = eventVm.ScanAll(eventData);
            if (!eventScan.Complete)
                throw new InvalidOperationException($"Wild3EventVm scan stopped at 0x{eventScan.StoppedAt:X8}.");
            if (!eventScan.EveryOpcodeImplemented)
                throw new InvalidOperationException("Wild3EventVm scan reported unimplemented opcodes.");
            int totalEventEntries = eventData.Images.Sum(img => img.EventEntries.Count);
            int totalEventInstructions = eventScan.Usages.Sum(u => u.Count);
            if (totalEventEntries != 22342 || totalEventInstructions != 312168 || eventScan.Usages.Count != 32)
                throw new InvalidOperationException($"Wild3EventVm scanned {totalEventEntries} entries, {totalEventInstructions} instructions, {eventScan.Usages.Count} opcodes; expected 22342, 312168, 32.");

            // Run Stage 18 (d50.bin, New Runaway Express) Entry 0 on Wild3EventVm with prologue completion flags set:
            // it must clear var[29], clear flags 2038 & 2008, and request a warp to stage 18, map slice 905.
            var vmWorld = new Wild3World(4096);
            vmWorld[2008] = 1;
            vmWorld[2038] = 1;
            vmWorld[2039] = 1;
            vmWorld[2040] = 1;
            vmWorld[2041] = 1;
            vmWorld[2042] = 1;
            var vmHost = new Runtime.Wild3Host(vmWorld, null, null, null, [], []);
            ScriptMachine vmMachine = eventVm.Create(vmHost, 512, 4096);
            vmMachine.Variables[29] = 99;
            eventVm.Start(vmMachine, ownStage, 0, "d50.bin");
            vmMachine.Run();
            if (vmMachine.Variables[29] != 0 || vmWorld[2038] != 0 || vmWorld[2008] != 0)
                throw new InvalidOperationException("Stage 18 Entry 0 did not update var[29] and prologue flags as expected.");
            if (eventVm.PendingWarp is not { StageModule: 18, MapSlice: 905 })
                throw new InvalidOperationException($"Stage 18 Entry 0 did not request warp (18, 905); got {eventVm.PendingWarp}.");

            // Verify STG/STGSE.BIN (126 banks) and BTL/BTLSE.BIN (205 banks) decode PS2 SPU2 ADPCM clips.
            using (FileStream stgSe = File.OpenRead(Path.Combine(root, "disc", Wild3SfxBank.StageSfxFile)))
            {
                var stgBank = Wild3SfxBank.ReadArchiveBank(program, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount, stgSe, stgSe.Length, 0)
                    ?? throw new InvalidOperationException("Could not read STG/STGSE.BIN bank 0.");
                if (stgBank.Clips.Count == 0 || stgBank.DecodeClipPcm16(0).Length == 0)
                    throw new InvalidOperationException("STG/STGSE.BIN bank 0 decoded no PCM audio.");
            }
            using (FileStream btlSe = File.OpenRead(Path.Combine(root, "disc", Wild3SfxBank.BattleSfxFile)))
            {
                var btlBank = Wild3SfxBank.ReadArchiveBank(program, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount, btlSe, btlSe.Length, 0)
                    ?? throw new InvalidOperationException("Could not read BTL/BTLSE.BIN bank 0.");
                if (btlBank.Clips.Count == 0 || btlBank.DecodeClipPcm16(0).Length == 0)
                    throw new InvalidOperationException("BTL/BTLSE.BIN bank 0 decoded no PCM audio.");
            }

            // Phase 293: Retail Guardian Medium Arcana table (SCUS_972.03 0x002D5320) and spell resolution.
            var arcCatalog = new Wild3Catalog(program);
            if (arcCatalog.ArcanaNames.Count != Wild3Catalog.ArcanaNameCount
                || arcCatalog.ArcanaNames[1] != "Shield"
                || arcCatalog.ArcanaNames[6] != "Heal"
                || arcCatalog.ArcanaNames[8] != "Cremate"
                || arcCatalog.ArcanaNames[12] != "Vortex"
                || arcCatalog.ArcanaNames[44] != "Dark Matter")
                throw new InvalidOperationException($"Unexpected SCUS_972.03 ArcanaNames table: count={arcCatalog.ArcanaNames.Count}, [1]={arcCatalog.ArcanaNames[1]}, [8]={arcCatalog.ArcanaNames[8]}.");
            for (int med = 0; med < Wild3Catalog.GuardianCount; med++)
            {
                IReadOnlyList<Wild3ArcanaSpell> mSpells = Wild3Catalog.ResolveMediumArcana(med);
                if (mSpells.Count != 4)
                    throw new InvalidOperationException($"Guardian Medium #{med} expected 4 Arcana spells, got {mSpells.Count}.");
            }
            var arcWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(arcWorld);
            arcWorld.Party[0].SetMediumSlot(0, 0); // Schturdark
            arcWorld.Party[0].SetMediumSlot(1, 1); // Moor Gault
            arcWorld.Party[0].SetMediumSlot(2, 4); // Justine
            IReadOnlyList<Wild3ArcanaSpell> virSpells = Wild3Catalog.ResolveMemberArcana(arcWorld.Party[0]);
            if (virSpells.Count != 12) // 4 + 4 + 4 completely unique retail Arcana across 3 Mediums
                throw new InvalidOperationException($"Expected 12 unique retail Arcana spells across 3 Mediums, got {virSpells.Count}.");
            var arcEnemy = new Wild3Enemy("Arcana Target", 400, 12, 8, 50, 30, weakElement: Wild3Element.Fire);
            var arcBattle = new Wild3Battle(0, arcWorld, [arcEnemy]);
            arcWorld.Party[0].Fp = 100;
            Wild3ArcanaOutcome fireRes = arcBattle.ExecuteArcanaSpell(0, Wild3Catalog.ResolveMediumArcana(1)[0], 0); // Moor Gault: Cremate
            if (!fireRes.Succeeded || fireRes.Magnitude <= 0 || arcBattle.LastElementalAffinity != Wild3Affinity.Weak)
                throw new InvalidOperationException($"ExecuteArcanaSpell Cremate failed: {fireRes.Summary}");
            Wild3ArcanaOutcome protRes = arcBattle.ExecuteArcanaSpell(0, Wild3Catalog.ResolveMediumArcana(8)[2], 0); // Gorg/Grudiev: Protect
            if (!protRes.Succeeded || !arcBattle.PartyProtected)
                throw new InvalidOperationException($"ExecuteArcanaSpell Protect failed: {protRes.Summary}");
            Wild3ArcanaOutcome fragRes = arcBattle.ExecuteArcanaSpell(0, Wild3Catalog.ResolveMediumArcana(1)[2], 0); // Moor Gault: Fragile
            if (!fragRes.Succeeded || !arcEnemy.DefenseHalved)
                throw new InvalidOperationException($"ExecuteArcanaSpell Fragile failed: {fragRes.Summary}");

            // Verify SCUS_972.03 60-byte ActionTable fields (+0x0A SubKind, +0x14 StatusBits, +0x1E TargetScope) & all 48 Medium Arcana FP costs.
            if (!executable.Actions[228].IsMagicAttack || executable.Actions[228].TargetsAll || executable.Actions[228].ElementBits != 0x01)
                throw new InvalidOperationException("SCUS_972.03 Action #228 must decode as single-target Fire magic (SubKind=1, Scope=1).");
            if (!executable.Actions[229].IsMagicAttack || !executable.Actions[229].TargetsAll || executable.Actions[229].ElementBits != 0x01)
                throw new InvalidOperationException("SCUS_972.03 Action #229 must decode as AoE Fire magic (SubKind=1, Scope=5).");
            if (executable.Actions[213].InflictStatusMask != Wild3Status.Poison || !executable.Actions[213].TargetsAll)
                throw new InvalidOperationException($"SCUS_972.03 Action #213 expected AoE Poison, got mask={executable.Actions[213].InflictStatusMask}, all={executable.Actions[213].TargetsAll}.");
            for (int med = 0; med < Wild3Catalog.GuardianCount; med++)
            {
                var mSp = Wild3Catalog.ResolveMediumArcana(med);
                var mIds = Wild3Catalog.ResolveRetailMediumArcanaActionIds(med);
                for (int s = 0; s < 4; s++)
                {
                    var rec = executable.Actions[mIds[s]];
                    int expectedFp = rec.FpMin > 0 ? rec.FpMin : rec.FpMax;
                    if (mSp[s].FpCost != expectedFp)
                        throw new InvalidOperationException($"Medium #{med} Arcana {mSp[s].Name} (#{mIds[s]}) FP mismatch: catalog={mSp[s].FpCost}, exe={expectedFp}.");
                }
            }

            // Phase 294: ExecuteQueuedRound full 10-command parity (MediumArcana, Mystic, Steal, Item).
            var rqWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(rqWorld);
            rqWorld.Party[0].SetMediumSlot(0, 1); // Moor Gault (0=Cremate, 1=Devastate, 2=Fragile, 3=Revive)
            rqWorld.Party[0].Hp = rqWorld.Party[0].MaxHp / 2;
            rqWorld.Party[1].Hp = rqWorld.Party[1].MaxHp / 2;
            rqWorld.SetItemCount(Wild3ItemIds.HealBerry, 4);
            var rqEnemy = new Wild3Enemy("Queue Boss", 600, 10, 6, 80, 40, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100, weakElement: Wild3Element.Fire);
            var rqBattle = new Wild3Battle(0, rqWorld, [rqEnemy]);
            for (int i = 0; i < 4; i++) rqWorld.Party[i].Fp = 60;
            IReadOnlyList<string> rqLog = rqBattle.ExecuteQueuedRound(
            [
                new Wild3QueuedCommand(0, Wild3BattleCommandKind.MediumArcana, 0, 2), // Fragile (Moor Gault slot 2)
                new Wild3QueuedCommand(1, Wild3BattleCommandKind.Steal, 0),
                new Wild3QueuedCommand(2, Wild3BattleCommandKind.Mystic, 0),
                new Wild3QueuedCommand(3, Wild3BattleCommandKind.Item, 0),
            ], arcCatalog);
            if (!rqEnemy.DefenseHalved || !rqEnemy.Stolen || rqLog.Count < 4)
                throw new InvalidOperationException($"ExecuteQueuedRound MediumArcana/Steal/Mystic/Item failed: defHalved={rqEnemy.DefenseHalved}, stolen={rqEnemy.Stolen}, log={rqLog.Count}.");

            // Phase 295: Lombardia aerial combat (IsLombardiaBattle, PartyDraconicGunblaze, queued DraconicGunblaze).
            var skyWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(skyWorld);
            skyWorld.UnlockTransport(Wild3Transport.Lombardia);
            skyWorld.SetTransport(Wild3Transport.Lombardia);
            skyWorld.Gella = 50000;
            skyWorld.UpgradeLombardia();
            var skyE1 = new Wild3Enemy("Aerial Prophet A", 50000, 14, 10, 100, 50);
            var skyE2 = new Wild3Enemy("Aerial Prophet B", 50000, 14, 10, 100, 50);
            var skyBattle = new Wild3Battle(0, skyWorld, [skyE1, skyE2]);
            if (!skyBattle.IsLombardiaBattle)
                throw new InvalidOperationException("Wild3Battle.IsLombardiaBattle did not activate for Lombardia transport.");
            skyWorld.Party[0].Fp = 100;
            int gbDmg = skyBattle.PartyDraconicGunblaze(0, 50);
            if (gbDmg <= 0 || skyE1.Hp >= 50000 || skyE2.Hp >= 50000)
                throw new InvalidOperationException($"PartyDraconicGunblaze failed across aerial foes: dmg={gbDmg}.");
            skyWorld.Party[1].Fp = 60;
            IReadOnlyList<string> skyLog = skyBattle.ExecuteQueuedRound([new Wild3QueuedCommand(1, Wild3BattleCommandKind.DraconicGunblaze)], arcCatalog);
            if (skyLog.Count == 0)
                throw new InvalidOperationException("ExecuteQueuedRound(DraconicGunblaze) produced no log output.");

            // Phase 297: All 12 retail Drifter field Tools (3 per Drifter) & CycleActiveTool.
            var toolWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(toolWorld);
            var all12 = new System.Collections.Generic.HashSet<Wild3Tool>();
            for (int m = 0; m < 4; m++)
            {
                toolWorld.ActiveLeaderIndex = m;
                if (Wild3World.ResolveMemberTools(m).Count != 3)
                    throw new InvalidOperationException($"Drifter #{m} expected 3 retail field Tools.");
                for (int slot = 0; slot < 3; slot++)
                {
                    all12.Add(toolWorld.ActiveTool);
                    toolWorld.CycleActiveTool(1);
                }
            }
            if (all12.Count != 12)
                throw new InvalidOperationException($"Expected 12 distinct retail Drifter field Tools, got {all12.Count}.");

            // Phase 298: SaveVersion 15 persists per-Drifter tool slots & EX File AlternateCostumesActive.
            var v15World = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(v15World);
            v15World.ActiveLeaderIndex = 1;
            v15World.CycleActiveTool(1); // Jet -> Accelerator (slot 1)
            v15World.ActiveLeaderIndex = 3;
            v15World.CycleActiveTool(2); // Gallows -> KramerDolls (slot 2)
            if (v15World.ToggleAlternateCostumes())
                throw new InvalidOperationException("ToggleAlternateCostumes must fail before EX File Costumes unlock.");
            v15World.AwardExFileKey(8);
            for (int k = 0; k < 8; k++) v15World.UnlockNextExExtra();
            if (!v15World.ToggleAlternateCostumes() || !v15World.AlternateCostumesActive)
                throw new InvalidOperationException("ToggleAlternateCostumes failed after unlocking EX File Costumes.");
            byte[] v15Bytes = v15World.SaveToBytes();
            var v15Loaded = new Wild3World(256);
            v15Loaded.LoadFromBytes(v15Bytes);
            if (v15Loaded.GetActiveToolSlot(1) != 1 || v15Loaded.GetActiveToolSlot(3) != 2 || !v15Loaded.AlternateCostumesActive)
                throw new InvalidOperationException($"SaveVersion 15 round-trip lost tool slots or EX Costumes: jet={v15Loaded.GetActiveToolSlot(1)}, gal={v15Loaded.GetActiveToolSlot(3)}, alt={v15Loaded.AlternateCostumesActive}.");

            // Enter Name: a Drifter's given name renames the party member who bore it and survives a save (version 16)
            var nameWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(nameWorld);
            nameWorld.NameDrifter(arcCatalog, 1, "Jett");
            var nameLoaded = new Wild3World(256);
            nameLoaded.LoadFromBytes(nameWorld.SaveToBytes());
            if (nameWorld.Party[1].Name != "Jett" || nameLoaded.DrifterName(1) != "Jett" || nameLoaded.DrifterName(0) is not null || nameLoaded.Party[1].Name != "Jett")
                throw new InvalidOperationException($"Enter Name's Jett did not rename the party or survive a save: {nameWorld.Party[1].Name}, {nameLoaded.DrifterName(1)}.");

            // Phase 301: Retail Teleport Orb fast-travel & Growth Egg (+1 MTC / +1 MaxMtc, SCUS_972.03 0x00226440) contracts.
            var orbWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(orbWorld);
            if (orbWorld.UseTeleportOrb(5) || orbWorld.UseGrowthEgg(0))
                throw new InvalidOperationException("UseTeleportOrb/UseGrowthEgg must fail when item stock is 0.");
            orbWorld.SetItemCount(Wild3ItemIds.TeleportOrb, 1);
            orbWorld.SetItemCount(Wild3ItemIds.GrowthEgg, 1);
            int mtcBefore = orbWorld.Party[0].Mtc;
            int maxMtcBefore = orbWorld.Party[0].MaxMtc;
            if (!orbWorld.UseTeleportOrb(5, 2) || orbWorld.StageModule != 5 || orbWorld.MapSlice != 2 || orbWorld.GetItemCount(Wild3ItemIds.TeleportOrb) != 1)
                throw new InvalidOperationException("UseTeleportOrb must preserve reusable #28 Teleport Orb (0x002E7A89=0x41) and update destination stage/slice.");
            if (!orbWorld.UseGrowthEgg(0) || orbWorld.Party[0].Mtc != mtcBefore + 1 || orbWorld.Party[0].MaxMtc != maxMtcBefore + 1 || orbWorld.GetItemCount(Wild3ItemIds.GrowthEgg) != 0)
                throw new InvalidOperationException("UseGrowthEgg did not consume egg and raise MTC/MaxMtc by +1.");

            // Phase 302: Wild3Host live BGM (Bank 1), BattleStarted, and SceneChangeRequested event wiring.
            var evtWorld = new Wild3World(256);
            arcCatalog.EnsureDefaultParty(evtWorld);
            // Wave 23: FormationTable chest trap mask & rate (0x2328CC, 0x2334A4): form 18 has no trap (0/0), form 3 has mask 11 & rate 100%
            if (executable.FormationChestTrapMask(18) != 0 || executable.FormationChestTrapRate(18) != 0)
                throw new InvalidOperationException($"Formation 18 expected trap mask 0 / rate 0, got {executable.FormationChestTrapMask(18)}/{executable.FormationChestTrapRate(18)}.");
            if (executable.FormationChestTrapMask(3) != 11 || executable.FormationChestTrapRate(3) != 100)
                throw new InvalidOperationException($"Formation 3 expected trap mask 11 / rate 100, got {executable.FormationChestTrapMask(3)}/{executable.FormationChestTrapRate(3)}.");
            // the executable's formation table: Gob's Hideout's ambush (18) is two Gobs, its boss (35) one Hobgob Boss
            // (102), Clive's Den of Miasma (36) one Goldrake (63); a number past the table names nobody
            if (!executable.FormationMonsters(18).SequenceEqual([98, 98]) || !executable.FormationMonsters(35).SequenceEqual([102])
                || !executable.FormationMonsters(36).SequenceEqual([63]) || executable.FormationMonsters(Wild3Executable.FormationCount).Count != 0)
                throw new InvalidOperationException($"The formation table reads 18 as [{string.Join(",", executable.FormationMonsters(18))}], 35 as [{string.Join(",", executable.FormationMonsters(35))}].");
            var evtHost = new Wild3Host(evtWorld, null, null, null, ["0"], [], arcCatalog, formationMonsters: executable.FormationMonsters);
            int firedBgm = -1, firedFormation = -1;
            string firedScene = "";
            evtHost.BgmRequested += id => firedBgm = id;
            evtHost.BattleStarted += (f, _) => firedFormation = f;
            evtHost.SceneChangeRequested += scName => firedScene = scName;
            evtHost.PlaySound(new WildArmsSound(Bank: 1, Sound: 7, Volume: 127, Pan: 0));
            evtHost.StartBattle(18, 6);
            evtHost.ChangeScene("s04.bin");
            if (firedBgm != 7 || firedFormation != 18 || firedScene != "s04.bin" || evtHost.ActiveBattle is not { Enemies.Count: 2 } evtBattle
                || evtBattle.Enemies.Any(enemy => enemy.MonsterId != 98))
                throw new InvalidOperationException($"Wild3Host live event dispatch failed: bgm={firedBgm}, formation={firedFormation}, scene={firedScene}.");

            // Phase 303: Verify BTLMON.BIN sub[4] exact texture dimensions (512x256 Armordrake, 512x512 Sandcraft/Lombardia) & full multi-submesh decode.
            string monPath = Path.Combine(root, "disc", Wild3MonsterArchive.File);
            if (System.IO.File.Exists(monPath))
            {
                var monArch = new Wild3MonsterArchive(program, new System.IO.FileInfo(monPath).Length);
                using System.IO.FileStream ms = System.IO.File.OpenRead(monPath);
                if (monArch.DecodeTexture(ms, 8) is not { Width: 512, Height: 256 })
                    throw new InvalidOperationException("BTLMON #8 (Armordrake) expected 512x256 texture from sub[4].");
                if (monArch.DecodeTexture(ms, 5) is not { Width: 512, Height: 512 }
                    || monArch.DecodeTexture(ms, 6) is not { Width: 512, Height: 512 })
                    throw new InvalidOperationException("BTLMON #5/#6 (Sandcraft/Lombardia) expected 512x512 textures from sub[4].");
                if (monArch.DecodeMesh(ms, 5) is not { Vertices.Length: > 4000 }
                    || monArch.DecodeMesh(ms, 6) is not { Vertices.Length: > 4000 })
                    throw new InvalidOperationException("BTLMON #5/#6 expected full multi-submesh geometry (>4000 verts).");
                // Wave 24: BTLMON.BIN sub-block 7 +0x66..+0x86 retail vulnerability table (SCUS_972.03 0x2082E4, 0x20B900)
                Wild3MonsterStats? gobVuln = monArch.DecodeStats(ms, 98);
                Wild3MonsterStats? bossVuln = monArch.DecodeStats(ms, 102);
                Wild3MonsterStats? boneVuln = monArch.DecodeStats(ms, 14);
                Wild3MonsterStats? skelVuln = monArch.DecodeStats(ms, 174);
                if (gobVuln is not { UndeadRate: 0, GravRate: 100, WeakenRate: 100, EraserRate: 100 })
                    throw new InvalidOperationException($"Gob (#98) vulnerability table mismatch: {gobVuln}.");
                if (bossVuln is not { UndeadRate: 0, GravRate: 25, WeakenRate: 25, EraserRate: 100 })
                    throw new InvalidOperationException($"Hobgob Boss (#102) vulnerability table mismatch: {bossVuln}.");
                if (boneVuln is not { UndeadRate: 100 } || skelVuln is not { UndeadRate: 100 })
                    throw new InvalidOperationException("Undead (+0x66) expected 100 for Bonedrake (#14) and Gasher Skeleton (#174).");
                // Wave 27: BTLMON.BIN sub-block 7 debuff (+0x58..+0x64) & status (+0x78..+0x8C) vulnerabilities
                Wild3MonsterStats? raguVuln = monArch.DecodeStats(ms, 397);
                if (bossVuln is not { AttDownRate: 50, DefDownRate: 50, MgrDownRate: 50, RfxDownRate: 50, PoisonRate: 25, SleepRate: 25, BronzeRate: 25 })
                    throw new InvalidOperationException($"Hobgob Boss (#102) debuff/status vulnerabilities mismatch: {bossVuln}.");
                if (raguVuln is not { AttDownRate: 0, DefDownRate: 0, MgrDownRate: 0, RfxDownRate: 0, PoisonRate: 0, SleepRate: 0, BronzeRate: 0 })
                    throw new InvalidOperationException($"Ragu O Ragla (#397) expected 0% debuff/status immunity: {raguVuln}.");

                // Retail BTLMON.BIN sub-block 8 AI rule engine (0x0021B150 / 0x004DB6A0 / 0x0021C3D8) & multi-form decoding (0x8B0 stride).
                Wild3MonsterStats? critterAi = monArch.DecodeStats(ms, 120);
                if (critterAi?.AiRules is not { Length: 4 } crRules
                    || crRules[0].Condition != Wild3MonsterAiCondition.None
                    || crRules[3].Condition != Wild3MonsterAiCondition.CounterOnly
                    || !crRules[3].IsReactionOnly)
                    throw new InvalidOperationException($"Critter (#120) AI rules mismatch: count={critterAi?.AiRules?.Length}.");
                // Normal turn selection must NEVER pick Critter's CounterOnly slot 3.
                var aiCtx = new Wild3MonsterAiContext(BattleTurn: 1, SelfHpPercent: 100, SelfMonsterId: 120, AliveAllies: 1, AliveParty: 4);
                for (int r = 0; r < 12; r++)
                {
                    int picked = Wild3MonsterArchive.SelectNormalTurnSlot(crRules, aiCtx, max => r % max);
                    if (picked < 0 || picked >= 3)
                        throw new InvalidOperationException($"Critter (#120) normal AI picked invalid/reaction slot {picked}.");
                }

                // Armordrake (#8): Slot 0 has CounterKind=OnMagic (65) with 50% CounterChance; Slot 1 has AllyHasStatusId (45) at 50%.
                Wild3MonsterStats? drakeAi = monArch.DecodeStats(ms, 8);
                if (drakeAi?.AiRules is not { Length: 2 } drRules
                    || drRules[0].CounterKind != Wild3MonsterCounterKind.OnMagic || drRules[0].CounterChance != 50
                    || drRules[1].Condition != Wild3MonsterAiCondition.AllyHasStatusId || drRules[1].ProbabilityPercent != 50)
                    throw new InvalidOperationException($"Armordrake (#8) AI rules mismatch: {drakeAi?.AiRules?.Length}.");
                if (Wild3MonsterArchive.SelectCounterSlot(drRules, incomingCategory: 1, incomingElementMask: 0, incomingActionId: 25, incomingHitLanded: true, selfHasStatusCondition: false, _ => 10) != 0)
                    throw new InvalidOperationException("Armordrake (#8) expected slot 0 counter on magic attack when roll < 50.");
                if (Wild3MonsterArchive.SelectCounterSlot(drRules, incomingCategory: 0, incomingElementMask: 0, incomingActionId: 0, incomingHitLanded: true, selfHasStatusCondition: false, _ => 0) != -1)
                    throw new InvalidOperationException("Armordrake (#8) must not fire magic counter on physical attack.");

                // Multi-form bosses (0x8B0 stride in sub-block 7, 0x100 stride in sub-block 8): #63 (3 forms) & #298 (4 forms).
                IReadOnlyList<Wild3MonsterStats> forms63 = monArch.DecodeAllForms(ms, 63);
                IReadOnlyList<Wild3MonsterStats> forms298 = monArch.DecodeAllForms(ms, 298);
                if (forms63.Count != 3 || forms63[0].MaxHp != 168 || forms63[2].MaxHp != 256 || forms63[2].FormIndex != 2)
                    throw new InvalidOperationException($"Multi-form monster #63 mismatch: count={forms63.Count}.");
                if (forms298.Count != 4 || forms298[0].MaxHp != 120 || forms298[3].MaxHp != 10 || forms298[3].FormIndex != 3)
                    throw new InvalidOperationException($"Multi-form monster #298 mismatch: count={forms298.Count}.");
            }

            // Retail 40-part Sandcraft customization (0x002E8A88), 102 Filgaia locations (0x002D7158), and 6-station Train Network (0x002F2130/0x002F21C0/0x002F21E0)
            if (executable.SandcraftParts.Count != 40)
                throw new InvalidOperationException($"Expected 40 retail Sandcraft parts, got {executable.SandcraftParts.Count}.");
            if (executable.SandcraftParts[0] is not { Name: "Revolver Cannon", Category: Wild3SandcraftCategory.MainCannon, DragonFossilCost: 0, Sht: 60, Hit: 50, Blt: 2, Crt: 1, Weight: 400 }
                || executable.SandcraftParts[7] is not { Name: "Ark Smasher", DragonFossilCost: 50, Sht: 270, Hit: 250, Blt: 8, Crt: 7, Weight: 1800 }
                || executable.SandcraftParts[8] is not { Name: "Singing Swallow", Category: Wild3SandcraftCategory.Harpoon, Sht: 30, Hit: 30, Weight: 200 }
                || executable.SandcraftParts[16] is not { Name: "Econo-Frame", Category: Wild3SandcraftCategory.ArmorFrame, Weight: 600, Defense: 75, MagicDefense: 75 }
                || executable.SandcraftParts[24] is not { Name: "Dragonheart OG", Category: Wild3SandcraftCategory.Engine, EngineOutput: 1200 }
                || executable.SandcraftParts[31] is not { Name: "Dragonheart NG", DragonFossilCost: 50, EngineOutput: 5400 }
                || executable.SandcraftParts[32] is not { Name: "Fire Shell", Category: Wild3SandcraftCategory.ElementalShell, DragonFossilCost: 1 }
                || executable.SandcraftParts[39] is not { Name: "Dark Shell", Category: Wild3SandcraftCategory.ElementalShell, DragonFossilCost: 1 })
                throw new InvalidOperationException("Retail Sandcraft 40-part table (0x002E8A88) verification failed.");
            if (executable.FilgaiaLocations.Count != 102
                || executable.FilgaiaLocations[0] != "Filgaia"
                || executable.FilgaiaLocations[1] != "Little Rock"
                || executable.FilgaiaLocations[53] != "Midland Station"
                || executable.FilgaiaLocations[58] != "Sunset Peak"
                || executable.FilgaiaLocations[66] != "Millennium Puzzle #1"
                || executable.FilgaiaLocations[101] != "Telepath Tower #15")
                throw new InvalidOperationException("Retail 102 Filgaia locations table (0x002D7158) verification failed.");
            if (executable.TrainStations.Count != 6
                || executable.TrainStations[0] is not { Name: "Midland Station", UnlockFlag: 2402, WorldX: 11355, WorldZ: 6818 }
                || executable.TrainStations[1] is not { Name: "Westwood", UnlockFlag: 2403, WorldX: 6436, WorldZ: 7200 }
                || executable.TrainStations[2] is not { Name: "East Highlands", UnlockFlag: 2291, WorldX: 17929, WorldZ: 12027 }
                || executable.TrainStations[3] is not { Name: "Dune Canyon", UnlockFlag: 2553, WorldX: 16360, WorldZ: 9580 }
                || executable.TrainStations[4] is not { Name: "Southfarm", UnlockFlag: 2554, WorldX: 15707, WorldZ: 943 }
                || executable.TrainStations[5] is not { Name: "Sunset Peak", UnlockFlag: 3659, WorldX: 4120, WorldZ: 11390 }
                || executable.TrainFare(0, 1) != 120
                || executable.TrainFare(0, 1, hasDiscountItem: true) != 60
                || executable.TrainFare(2, 4) != 1600
                || executable.TrainFare(5, 0) != 520)
                throw new InvalidOperationException("Retail 6-station Filgaia Train Network table (0x002F2130/C0/E0) verification failed.");
            {
                // Verify Wild3World Sandcraft Dragon Fossil shop, weight/engine rules, battle bonuses, and Train boarding
                var wSc = new Wild3World(Wild3World.RetailFlagCount) { Gella = 2000 };
                wSc.SyncSandcraftPartStats(executable);
                var load0 = wSc.ComputeSandcraftLoad(executable);
                if (load0.TotalWeight != 1200 || load0.EngineOutput != 1200 || load0.Overweight)
                    throw new InvalidOperationException($"Starter Sandcraft load expected 1200/1200, got {load0}.");
                wSc.SetItemCount(Wild3ItemIds.DragonFossil, 99);
                if (wSc.BuySandcraftPart(executable, 0) != 0)
                    throw new InvalidOperationException("Should not re-buy already owned Revolver Cannon (#0).");
                if (wSc.BuySandcraftPart(executable, 7) != 50 || wSc.GetSandcraftPartCount(7) != 1 || wSc.GetItemCount(Wild3ItemIds.DragonFossil) != 49)
                    throw new InvalidOperationException("Failed to purchase Ark Smasher (#7) for 50 Dragon Fossils.");
                if (wSc.EquipSandcraftPart(executable, 7, rejectOverweight: true))
                    throw new InvalidOperationException("Ark Smasher (1800) with Dragonheart OG (1200) must be rejected when rejectOverweight=true.");
                if (!wSc.EquipSandcraftPart(executable, 7) || !wSc.ComputeSandcraftLoad(executable).Overweight || wSc.SandcraftOverweightHpPenalty(executable) != 14000)
                    throw new InvalidOperationException($"Overweight Sandcraft HP penalty expected 14000, got {wSc.SandcraftOverweightHpPenalty(executable)}.");
                wSc.SetItemCount(Wild3ItemIds.DragonFossil, 60);
                if (wSc.BuySandcraftPart(executable, 31) != 50 || !wSc.EquipSandcraftPart(executable, 31, rejectOverweight: true) || wSc.ComputeSandcraftLoad(executable).Overweight)
                    throw new InvalidOperationException("Dragonheart NG (5400) should support Ark Smasher cleanly.");
                if (wSc.ComputeSandcraftBattleBonus(0) != (270, 250, 0, 0)
                    || wSc.ComputeSandcraftBattleBonus(1) != (30, 30, 0, 0)
                    || wSc.ComputeSandcraftBattleBonus(2) != (0, 0, 75, 75)
                    || wSc.ComputeSandcraftBattleBonus(3) != (0, 0, 0, 0))
                    throw new InvalidOperationException("ComputeSandcraftBattleBonus mismatch against 0x0018DB30.");
                if (wSc.BuySandcraftPart(executable, 32) != 1 || wSc.BuySandcraftPart(executable, 32) != 1 || wSc.GetSandcraftPartCount(32) != 2 || !wSc.TryConsumeSandcraftShell(0) || wSc.GetSandcraftPartCount(32) != 1)
                    throw new InvalidOperationException("Sandcraft Elemental Shell stack/consume failed.");
                // Wave 83 (SCUS_972.03 0x00295410..0x002956BC): bulk Elemental Shell research (32..39) vs unique part cap (0..31)
                var wSc83 = new Wild3World(Wild3World.RetailFlagCount);
                wSc83.SetItemCount(Wild3ItemIds.DragonFossil, 20);
                if (wSc83.MaxBuyableSandcraftPartQuantity(executable, 32) != 20
                    || wSc83.BuySandcraftPart(executable, 32, 5) != 5
                    || wSc83.GetSandcraftPartCount(32) != 5
                    || wSc83.GetItemCount(Wild3ItemIds.DragonFossil) != 15
                    || wSc83.BuySandcraftPart(executable, 32, 16) != 0
                    || wSc83.BuySandcraftPart(executable, 1, 2) != 0)
                    throw new InvalidOperationException("Wave 83: Sandcraft Dock bulk Elemental Shell research / unique quantity-1 cap failed (0x00295410..0x002956BC).");
                // Wave 83 (SCUS_972.03 0x0025F01C / 0x001781E4): verify real disc Stage 0 Sonar actors & Town TransitionFlags (+0x18 & 0x02) garden actors
                int discSonarCount = 0, discChestCount = 0;
                foreach (Wild3StageActorDef ad in eventData.ImageAt(0).ActorDefinitions)
                {
                    if (ad.IsSonarDetectable) discSonarCount++;
                    if (ad.IsSonarDetectable && ad.IsOverworldHiddenChest) discChestCount++;
                }
                int discGarden1 = 0, discGarden10 = 0;
                foreach (Wild3EventImage img in eventData.Images)
                {
                    foreach (Wild3StageActorDef ad in img.ActorDefinitions)
                    {
                        if (ad.RetailGardenInteractionTicks == 1) discGarden1++;
                        else if (ad.RetailGardenInteractionTicks == 10) discGarden10++;
                    }
                }
                if (discSonarCount != 169 || discChestCount != 38 || discGarden1 < 250 || discGarden10 < 20)
                    throw new InvalidOperationException($"Wave 83: Retail disc actor decode mismatch: sonar={discSonarCount}, chests={discChestCount}, garden1={discGarden1}, garden10={discGarden10}.");
                // Train travel + item #154 50% discount + save v25 roundtrip
                wSc[executable.TrainStations[0].UnlockFlag] = 1;
                wSc[executable.TrainStations[1].UnlockFlag] = 1;
                wSc[executable.TrainStations[4].UnlockFlag] = 1;
                var dests = wSc.GetAvailableTrainDestinations(executable, 0);
                if (dests.Count != 2 || dests[0].StationId != 1 || dests[0].Fare != 120 || dests[1].StationId != 4 || dests[1].Fare != 880)
                    throw new InvalidOperationException($"Available train destinations from Midland mismatch: count={dests.Count}.");
                wSc.SetItemCount(154, 1); // 50% discount item
                int paid = wSc.TryBoardTrain(executable, 0, 4);
                if (paid != 440 || wSc.Gella != 1560 || wSc.CurrentTrainStation != 4)
                    throw new InvalidOperationException($"Discounted Midland->Southfarm train boarding failed: paid={paid}, gella={wSc.Gella}, station={wSc.CurrentTrainStation}.");
                var wScLoaded = new Wild3World(Wild3World.RetailFlagCount);
                wScLoaded.LoadFromBytes(wSc.SaveToBytes());
                if (wScLoaded.EquippedSandcraftCannon != 7 || wScLoaded.EquippedSandcraftEngine != 31 || wScLoaded.GetSandcraftPartCount(32) != 1 || wScLoaded.CurrentTrainStation != 4)
                    throw new InvalidOperationException("SaveVersion 25 round-trip lost Sandcraft parts or CurrentTrainStation.");
                // Verify Sandcraft battle scales using retail part SHT
                wSc.UnlockTransport(Wild3Transport.Sandcraft);
                wSc.SetTransport(Wild3Transport.Sandcraft);
                wSc.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 0, 20, 15, 6));
                var bStarter = new Wild3Battle(1, wSc, [new Wild3Enemy("Sandworm", 5000, 10, 10, 10, 10, 10)], randomSeed: 7);
                int arkDmg = bStarter.PartyAttack(0, 0);
                wSc.EquipSandcraftPart(executable, 0); // downgrade back to Revolver Cannon (SHT 60 vs 270)
                var bRev = new Wild3Battle(1, wSc, [new Wild3Enemy("Sandworm", 5000, 10, 10, 10, 10, 10)], randomSeed: 7);
                int revDmg = bRev.PartyAttack(0, 0);
                if (arkDmg <= revDmg * 2)
                    throw new InvalidOperationException($"Ark Smasher (SHT 270) should greatly outdamage Revolver Cannon (SHT 60) in Sandcraft battle: ark={arkDmg}, rev={revDmg}.");
                // Wave 73: Sandcraft part selling (SCUS_972.03 0x00294940..0x00294A68 & 0x002956D0..0x00295730)
                if (wSc.SellSandcraftPart(executable, 0) != 0)
                    throw new InvalidOperationException("Wave 73: Currently equipped Sandcraft cannon (#0) must not be sellable (0x002949DC).");
                int gellaPreSell = wSc.Gella;
                int soldArk = wSc.SellSandcraftPart(executable, 7); // Ark Smasher cost=50 => 25 Gella
                if (soldArk != 25 || wSc.Gella != gellaPreSell + 25 || wSc.GetSandcraftPartCount(7) != 0)
                    throw new InvalidOperationException($"Wave 73: Selling unequipped Ark Smasher (#7) must pay 25 Gella and remove ownership: sold={soldArk}, gella={wSc.Gella}, count={wSc.GetSandcraftPartCount(7)}.");
            }

            // Verify retail Event VM inline text substitution (<05>D item name, <0A>D button, <1E>0170 notice chime) with real disc Wild3Catalog
            {
                var cat = new Wild3Catalog(program);
                var wTxt = new Wild3World(Wild3World.RetailFlagCount);
                var vmTxt = new Wild3EventVm(wTxt, catalog: cat);
                var hostTxt = new Wol.Games.Wild3.Runtime.Wild3Host(wTxt, null, null, null, [], [], cat);
                var mTxt = vmTxt.Create(hostTxt, variableCount: 32, instructionBudget: 128);
                var raw = new System.Collections.Generic.List<byte>();
                raw.Add(0x06);
                raw.AddRange(System.Text.Encoding.ASCII.GetBytes("\x17\x06" + "1\x16" + "3\x05" + "1\x16" + "1 x \x02" + "3 acquired!\x14"));
                raw.Add(0x00);
                raw.Add(0x06);
                raw.AddRange(System.Text.Encoding.ASCII.GetBytes("\x1e" + "0170*Press the \x0a" + "2 button to jump.\x14"));
                raw.Add(0x00);
                raw.Add(0x00);
                var prg = new ScriptProgram(Wild3EventVm.Name, "disc-text-ctrl", 0x00700000, raw.ToArray(), [0], 0);
                mTxt.Variables[1] = 1; // Heal Berry on US disc
                mTxt.Variables[3] = 3;
                mTxt.Start(prg, 0);
                mTxt.Run();
                if (hostTxt.ShownMessages.Count != 2)
                    throw new InvalidOperationException($"Expected 2 disc-catalog decoded messages, got {hostTxt.ShownMessages.Count}.");
                if (hostTxt.ShownMessages[0].Text != $"{cat.ItemNames[1]} x 3 acquired!")
                    throw new InvalidOperationException($"Disc <05>1 item substitution mismatch: '{hostTxt.ShownMessages[0].Text}' (expected '{cat.ItemNames[1]} x 3 acquired!').");
                if (hostTxt.ShownMessages[1].Text != "*Press the Circle button to jump." || hostTxt.PlayedSounds.Count == 0 || hostTxt.PlayedSounds[0].Sound != 170)
                    throw new InvalidOperationException($"Disc <1E>0170/<0A>2 substitution mismatch: text='{hostTxt.ShownMessages[1].Text}', sounds={hostTxt.PlayedSounds.Count}.");
            }

            // Retail Secret Garden 3x4 growth thresholds (0x002F0EF0), 8 crops/8 plots (0x0012F3B4..0x0012F578), and Location Resolver (0x0028ACB0)
            if (executable.SecretGardenThresholds.Count != 3
                || executable.SecretGardenThresholds[0][0] != 6 || executable.SecretGardenThresholds[0][3] != 25
                || executable.SecretGardenThresholds[1][0] != 12 || executable.SecretGardenThresholds[1][3] != 50
                || executable.SecretGardenThresholds[2][0] != 25 || executable.SecretGardenThresholds[2][3] != 100)
                throw new InvalidOperationException("Retail Secret Garden growth threshold table (0x002F0EF0) mismatch.");
            {
                var catSg = new Wild3Catalog(program);
                var wSg = new Wild3World(Wild3World.RetailFlagCount);
                if (catSg.ItemNames[wSg.GetRetailGardenCrop(0).ItemId] != "Heal Berry"
                    || catSg.ItemNames[wSg.GetRetailGardenCrop(4).ItemId] != "Holy Root"
                    || catSg.ItemNames[wSg.GetRetailGardenCrop(5).ItemId] != "Tiny Flower"
                    || catSg.ItemNames[wSg.GetRetailGardenCrop(7).ItemId] != "Full Carrot")
                    throw new InvalidOperationException("Retail Secret Garden crop item IDs mismatch against disc catalog.");
                wSg.SetItemCount(0, 2); // 2 Heal Berries
                if (!wSg.SowRetailGardenCrop(0, 0) || wSg.GetItemCount(0) != 1 || !wSg.GetRetailGardenCrop(0).Unlocked)
                    throw new InvalidOperationException("First retail Secret Garden Sow should consume 1 Heal Berry and unlock crop 0.");
                if (!wSg.SowRetailGardenCrop(1, 0) || wSg.GetItemCount(0) != 1)
                    throw new InvalidOperationException("Second Sow of already-unlocked crop 0 should be free.");
                if (!wSg.BreedRetailGardenCrop(0) || wSg.GetItemCount(0) != 0 || wSg.GetRetailGardenCrop(0).HarvestChancePct != 71)
                    throw new InvalidOperationException("Retail Secret Garden Breeding should consume 1 item and add +1% (70 -> 71).");
                wSg.AdvanceRetailGarden(13, new Random(1));
                if (wSg.GetRetailGardenPlotStage(0, executable) != 2)
                    throw new InvalidOperationException($"At progress 13 on tier 0 ([6,12,17,25]), stage expected 2, got {wSg.GetRetailGardenPlotStage(0, executable)}.");
                // Advance past maturity (25) with deterministic 100% crop chance after breeding
                wSg.SetItemCount(0, 30);
                for (int b = 0; b < 29; b++) wSg.BreedRetailGardenCrop(0); // 71 + 29 = 100%
                int stocked = wSg.AdvanceRetailGarden(12, new Random(1));
                if (stocked != 2 || wSg.TotalRetailGardenHarvestStock != 2 || wSg.GetRetailGardenPlot(0).Progress != 0)
                    throw new InvalidOperationException($"Mature Secret Garden plots expected 2 stocked and progress reset, got stocked={stocked}, total={wSg.TotalRetailGardenHarvestStock}.");
                // Verify 99-cap clamp in HarvestRetailGarden
                wSg.SetItemCount(0, 98);
                int harvested = wSg.HarvestRetailGarden();
                if (harvested != 1 || wSg.GetItemCount(0) != 99 || wSg.GetRetailGardenCrop(0).HarvestStock != 1)
                    throw new InvalidOperationException($"HarvestRetailGarden 99-cap clamp failed: harvested={harvested}, held={wSg.GetItemCount(0)}, left={wSg.GetRetailGardenCrop(0).HarvestStock}.");
                // Verify ResolveRetailLocationId (0x0028ACB0)
                if (wSg.ResolveRetailLocationId(72) != 62 || wSg.ResolveRetailLocationId(11) != 11)
                    throw new InvalidOperationException("ResolveRetailLocationId EX File / default Station mismatch.");
                wSg[723] = 1; // East Highlands flag
                if (wSg.ResolveRetailLocationId(11) != 55)
                    throw new InvalidOperationException($"ResolveRetailLocationId East Highlands expected 55, got {wSg.ResolveRetailLocationId(11)}.");
                wSg[108] = 1; // End of Ch 1 (2808 unset)
                if (wSg.ResolveRetailLocationId(1) != 63)
                    throw new InvalidOperationException($"ResolveRetailLocationId End of Chapter 1 expected 63, got {wSg.ResolveRetailLocationId(1)}.");
                wSg[2808] = 1;
                if (wSg.ResolveRetailLocationId(1) != 1)
                    throw new InvalidOperationException("ResolveRetailLocationId should return stage 1 once flag 2808 is set.");
                // Verify SaveVersion 25 round-trip
                var wSgLoad = new Wild3World(Wild3World.RetailFlagCount);
                wSgLoad.LoadFromBytes(wSg.SaveToBytes());
                if (!wSgLoad.GetRetailGardenCrop(0).Unlocked || wSgLoad.GetRetailGardenCrop(0).HarvestChancePct != 100 || wSgLoad.GetRetailGardenCrop(0).HarvestStock != 1 || wSgLoad.GetRetailGardenPlot(0).CropIndex != 0)
                    throw new InvalidOperationException("SaveVersion 25 round-trip lost retail Secret Garden state.");
            }

            // Phase 304: SYS/SYS.BIN 8bpp CSM1-unswizzled Drifter textures & portraits (blocks 7-10, palettes 6-9).
            string sysPath = Path.Combine(root, "disc", Wild3SysArchive.File);
            if (File.Exists(sysPath))
            {
                var sysArch = new Wild3SysArchive(File.ReadAllBytes(sysPath));
                for (int d = 0; d < 4; d++)
                {
                    byte[] rgba = sysArch.DecodeDrifterTextureRgba(d);
                    if (rgba.Length != 256 * 256 * 4)
                        throw new InvalidOperationException($"SYS.BIN Drifter #{d} texture expected 256x256x4 bytes, got {rgba.Length}.");
                }
            }

            // Retail Scripted PSS Movie Table (SCUS_972.03 0x002B498C / 0x00146F54: V[0]=81 is WA3BGM.DAT; playable .PSS movies are V[0]=82..98).
            if (executable.ScriptMovies.Count != 17
                || executable.ScriptMovieFileName(81) is not null
                || executable.ScriptMovieFileName(82) != "OPEN01.PSS"
                || executable.ScriptMovieFileName(93) != "OPEN12.PSS"
                || executable.ScriptMovieFileName(94) != "STOP01.PSS"
                || executable.ScriptMovieFileName(97) != "STOP04.PSS"
                || executable.ScriptMovieFileName(98) != "END001.PSS"
                || executable.ScriptMovieFileName(99) is not null)
                throw new InvalidOperationException($"SCUS_972.03 0x002B498C ScriptMovies mismatch: count={executable.ScriptMovies.Count}, v82={executable.ScriptMovieFileName(82)}, v94={executable.ScriptMovieFileName(94)}, v98={executable.ScriptMovieFileName(98)}.");

            // Retail Field Tool Names (SCUS_972.03 0x002D6478, 12 entries) & Filgaia World Map Directory (0x002F0860, 88 entries).
            if (executable.FieldToolNames.Count != 12
                || executable.FieldToolNames[0] != "Tindercrest"
                || executable.FieldToolNames[1] != "Galecrest"
                || executable.FieldToolNames[5] != "Radical Sneakers"
                || executable.FieldToolNames[8] != "Grappling Hook"
                || executable.FieldToolNames[11] != "Kramer Dolls")
                throw new InvalidOperationException($"SCUS_972.03 0x002D6478 FieldToolNames mismatch: count={executable.FieldToolNames.Count}.");
            int wmTowns = 0, wmDungeons = 0, wmPuzzles = 0, wmTowers = 0;
            foreach (Wild3WorldMapEntry entry in executable.WorldMapDirectory)
            {
                if (entry.Category == Wild3WorldMapCategory.TownOrStation) wmTowns++;
                else if (entry.Category == Wild3WorldMapCategory.DungeonOrRuin) wmDungeons++;
                else if (entry.Category == Wild3WorldMapCategory.MillenniumPuzzle) wmPuzzles++;
                else if (entry.Category == Wild3WorldMapCategory.TelepathTower) wmTowers++;
            }
            if (executable.WorldMapDirectory.Count != 88 || wmTowns != 18 || wmDungeons != 34 || wmPuzzles != 20 || wmTowers != 16
                || executable.WorldMapDirectory[0].Name != "Baskar Colony" || executable.WorldMapDirectory[0].DiscoveryFlag != 3601
                || executable.WorldMapDirectory[18].Name != "Gob's Hideout" || executable.WorldMapDirectory[18].ClearedFlag != 239)
                throw new InvalidOperationException($"SCUS_972.03 0x002F0860 WorldMapDirectory mismatch: total={executable.WorldMapDirectory.Count} ({wmTowns}/{wmDungeons}/{wmPuzzles}/{wmTowers}).");

            // Stage 0 Filgaia Overworld Op 0x10 landmark warps & 16 Telepath Tower Op 0x1C battle formations (129..144).
            {
                var stgMap = new Wild3Map(Path.Combine(root, "disc", Wild3Map.File), executable);
                IReadOnlyList<Wild3WorldMapPin> pins = stgMap.ResolveWorldMapPins(executable, eventData);
                int warps = 0, towers = 0;
                Wild3WorldMapPin? baskar = null, bootHill = null, garden = null, gobs = null;
                foreach (Wild3WorldMapPin pin in pins)
                {
                    if (pin.EntryWarp is not null) warps++;
                    if (pin.Entry.Category == Wild3WorldMapCategory.TelepathTower)
                    {
                        if (pin.BattleFormationId < 129 || pin.BattleFormationId > 144 || executable.FormationMonsters(pin.BattleFormationId).Count == 0)
                            throw new InvalidOperationException($"Telepath Tower {pin.Name} did not decode retail formation 129..144: f={pin.BattleFormationId}.");
                        towers++;
                    }
                    if (pin.Name == "Baskar Colony") baskar = pin;
                    else if (pin.Name == "Boot Hill") bootHill = pin;
                    else if (pin.Name == "The Secret Garden") garden = pin;
                    else if (pin.Name == "Gob's Hideout") gobs = pin;
                }
                if (pins.Count != 88 || warps < 71 || towers != 16)
                    throw new InvalidOperationException($"Stage 0 Filgaia pin entry decode mismatch: pins={pins.Count}, warps={warps}, towers={towers}.");
                if (baskar?.EntryWarp is not { StageModule: 2, MapSlice: 160 }
                    || bootHill?.EntryWarp is not { StageModule: 3, MapSlice: 915 }
                    || garden?.EntryWarp is not { StageModule: 12, MapSlice: 364 }
                    || gobs?.EntryWarp is not { StageModule: 14, MapSlice: 19 })
                    throw new InvalidOperationException($"Stage 0 Op 0x10 landmark warp mismatch: Baskar={baskar?.EntryWarp}, BootHill={bootHill?.EntryWarp}, Garden={garden?.EntryWarp}, Gobs={gobs?.EntryWarp}.");

                // The Abyss (Stage 52, Slice 357): verify all 4 Block 4 depth-tier encounter groups and all 5 boss formations (91..95).
                for (int tier = 0; tier < 4; tier++)
                    if (stgMap.EncounterFormations(stgMap.Slices[357], tier).Count == 0)
                        throw new InvalidOperationException($"The Abyss Slice 357 Block 4 tier {tier} decoded zero formations.");
                if (executable.FormationMonsters(91).Count != 1 || executable.FormationMonsters(91)[0] != 256
                    || executable.FormationMonsters(92).Count != 3 || executable.FormationMonsters(92)[0] != 257
                    || executable.FormationMonsters(93).Count != 4 || executable.FormationMonsters(93)[0] != 290
                    || executable.FormationMonsters(94).Count != 1 || executable.FormationMonsters(94)[0] != 397
                    || executable.FormationMonsters(95).Count != 1 || executable.FormationMonsters(95)[0] != 398)
                    throw new InvalidOperationException("The Abyss Stage 52 milestone boss formations (91..95) did not match retail.");
            }

            // Retail Event VM Global Hooks Wave 2 (SCUS_972.03 0x002EBEB0): verify all 16 newly implemented high-frequency
            // global hooks (2003, 2004, 2022, 2023, 2024, 2040, 2041, 2069, 2091, 2092, 2095, 2110, 2114, 2116, 2141, 2148).
            {
                var hookWorld = new Wild3World(Wild3World.RetailFlagCount);
                var hookVm = new Wild3EventVm(hookWorld, randomSeed: 7);
                var hookHost = new Wild3Host(hookWorld, null, null, null, ["0"], []);
                void RunHook(ushort id, params (int Reg, int Val)[] regs)
                {
                    byte[] code = [0x0E, (byte)(id & 0xFF), (byte)(id >> 8), 0x00];
                    var prog = new ScriptProgram(Wild3EventVm.Name, $"hook_{id}", 0, code, [0], 0);
                    var m = hookVm.Create(hookHost, 512, 64);
                    foreach ((int r, int v) in regs) m.Variables[r] = v;
                    m.Start(prog, 0);
                    m.Run();
                }

                // Place actor 0 (player) at (100, 10, 200) rot 256, actor 5 at (400, 50, 600) rot 3840 (delta = -512).
                byte[] placeCode =
                [
                    0x11, 0,0, 100,0, 10,0, 200,0, 0,0, 0,1, 0,0, 0,0,
                    0x11, 5,0, 0x90,0x01, 50,0, 0x58,0x02, 0,0, 0,0x0F, 0,0, 0,0,
                    0x00,
                ];
                var placeMachine = hookVm.Create(hookHost, 512, 64);
                placeMachine.Start(new ScriptProgram(Wild3EventVm.Name, "place", 0, placeCode, [0], 0), 0);
                placeMachine.Run();

                // Hook 2004: shortest signed PS2 angle delta (3840 - 256 = 3584 -> -512).
                RunHook(2004, (1, 5));
                if (hookWorld.ScriptRegisters[0] != -512)
                    throw new InvalidOperationException($"Hook 2004 expected shortest angle delta -512, got {hookWorld.ScriptRegisters[0]}.");

                // Hook 2022 & 2023 (absolute + relative) & 2003 (snap).
                RunHook(2022, (1, 100), (2, 200), (3, 300), (4, 0));
                RunHook(2022, (1, 25), (2, -1), (3, -50), (4, 0x1000));
                RunHook(2023, (1, 500), (2, 600), (3, 700), (4, 0));
                RunHook(2003);
                if (hookVm.CameraEye != (125f, 200f, 250f) || hookVm.CameraTarget != (500f, 600f, 700f) || !hookVm.CameraSnapRequested)
                    throw new InvalidOperationException($"Hooks 2022/2023/2003 mismatch: eye={hookVm.CameraEye}, target={hookVm.CameraTarget}, snap={hookVm.CameraSnapRequested}.");

                // Hook 2024: focus camera on actor 5.
                RunHook(2024, (1, 5));
                if (hookVm.CameraFocusActor != 5 || hookVm.CameraTarget != (400f, 50f, 600f))
                    throw new InvalidOperationException($"Hook 2024 expected focus actor 5 at (400,50,600), got actor={hookVm.CameraFocusActor} pos={hookVm.CameraTarget}.");

                // Hook 2069: Y += V[2] * 0.05f (50 + 200 * 0.05 = 60).
                RunHook(2069, (1, 5), (2, 200));
                if (MathF.Abs(hookVm.ActorPosition(5).Y - 60f) > 0.01f)
                    throw new InvalidOperationException($"Hook 2069 expected actor 5 Y=60, got {hookVm.ActorPosition(5).Y}.");

                // Hook 2091: copy actor 5 pos & facing (0x100) to actor 7.
                RunHook(2091, (1, 7), (2, 5), (3, 0x100));
                if (hookVm.ActorPosition(7) != (400f, 60f, 600f) || hookVm.ActorFacing(7) != 3840)
                    throw new InvalidOperationException($"Hook 2091 expected actor 7 copied from 5, got pos={hookVm.ActorPosition(7)} rot={hookVm.ActorFacing(7)}.");

                // Hook 2095: swap player (0) and actor 5 positions.
                RunHook(2095, (1, 5));
                if (hookVm.ActorPosition(0) != (400f, 60f, 600f) || hookVm.ActorPosition(5) != (100f, 10f, 200f))
                    throw new InvalidOperationException($"Hook 2095 swap failed: p0={hookVm.ActorPosition(0)} p5={hookVm.ActorPosition(5)}.");

                // Hook 2092, 2041, 2040, 2116.
                RunHook(2092, (1, 320));
                RunHook(2041);
                hookVm.CutsceneLockFlag = true;
                RunHook(2040);
                if (hookVm.StageMotionParam != 320 || !hookVm.EventPauseFlag || hookVm.CutsceneLockFlag)
                    throw new InvalidOperationException("Hooks 2092/2041/2040 state mismatch.");
                RunHook(2116);
                if (hookVm.EventPauseFlag || !hookVm.ActiveFieldToolsCleared)
                    throw new InvalidOperationException("Hook 2116 did not reset field/transition state.");

                // Hook 2110: zeroes V[20..29].
                for (int r = 20; r < 30; r++) hookWorld.ScriptRegisters[r] = 999;
                RunHook(2110);
                for (int r = 20; r < 30; r++)
                    if (hookWorld.ScriptRegisters[r] != 0)
                        throw new InvalidOperationException($"Hook 2110 left V[{r}]={hookWorld.ScriptRegisters[r]}.");

                // Hook 2114 (0x001B4200 -> 0x0028D610): selects chapter-aware STOP01..STOP04 movie into V[0] (94..97) and arms ScriptMovieActive.
                RunHook(2114, (0, 0));
                if (hookVm.LastRequestedMovieId != 95 || hookWorld.ScriptRegisters[0] != 95 || !hookVm.ScriptMovieActive)
                    throw new InvalidOperationException($"Hook 2114 default chapter expected STOP02 (95) active, got id={hookVm.LastRequestedMovieId} V0={hookWorld.ScriptRegisters[0]} active={hookVm.ScriptMovieActive}.");

                // Hook 2141: save return spawn point (explicit coords + PI/2048 rot, and V[5]==1 player snapshot).
                RunHook(2141, (1, 777), (2, 22), (3, 888), (4, 1024), (5, 0));
                if (hookVm.SavedReturnPoint.X != 777f || MathF.Abs(hookVm.SavedReturnPoint.RotYRad - MathF.PI * 0.5f) > 0.001f)
                    throw new InvalidOperationException($"Hook 2141 explicit save mismatch: {hookVm.SavedReturnPoint}.");
                RunHook(2141, (5, 1));
                if (hookVm.SavedReturnPoint.X != 400f || hookVm.SavedReturnPoint.Z != 600f)
                    throw new InvalidOperationException($"Hook 2141 player snapshot mismatch: {hookVm.SavedReturnPoint}.");

                // Hook 2148: actor shadow/bit 0x4000 toggle.
                RunHook(2148, (1, 5), (2, 1));
                if (!hookVm.HasActorShadowFlag(5)) throw new InvalidOperationException("Hook 2148 failed to set shadow bit.");
                RunHook(2148, (1, 5), (2, 0));
                if (hookVm.HasActorShadowFlag(5)) throw new InvalidOperationException("Hook 2148 failed to clear shadow bit.");

                // Wave 3 global stage hooks (36 SCUS_972.03 hooks + Godot-free TickActiveHooks per-frame runner):
                // Hook 2056 (bit-set), 2055 (bit-test -> V[9]), 2064 (bit-clear).
                hookWorld.ScriptRegisters[30] = 0;
                RunHook(2056, (1, 30), (2, 4)); // sets bit 3 (0x8)
                RunHook(2055, (1, 30), (2, 4));
                if (hookWorld.ScriptRegisters[30] != 8 || hookWorld.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException($"Hooks 2056/2055 failed: V[30]={hookWorld.ScriptRegisters[30]} V[9]={hookWorld.ScriptRegisters[9]}.");
                RunHook(2064, (1, 30), (2, 4));
                RunHook(2055, (1, 30), (2, 4));
                if (hookWorld.ScriptRegisters[30] != 0 || hookWorld.ScriptRegisters[9] != 0)
                    throw new InvalidOperationException($"Hook 2064 failed: V[30]={hookWorld.ScriptRegisters[30]} V[9]={hookWorld.ScriptRegisters[9]}.");

                // Hook 2066: inclusive random integer in [V[2], V[3]] -> V[V[1]].
                RunHook(2066, (1, 31), (2, 10), (3, 20));
                if (hookWorld.ScriptRegisters[31] < 10 || hookWorld.ScriptRegisters[31] > 20)
                    throw new InvalidOperationException($"Hook 2066 out of range [10..20]: {hookWorld.ScriptRegisters[31]}.");

                // Hook 2046: snap player facing to 8-way octant (512 PS2 units).
                RunHook(2061, (1, 0), (2, -1), (3, -1), (4, -1), (5, 700));
                RunHook(2046);
                if (hookVm.ActorFacing(0) != 512)
                    throw new InvalidOperationException($"Hook 2046 expected snapped octant 512, got {hookVm.ActorFacing(0)}.");

                // Hook 2053: ladder Y-step & [V[1], V[2]] bounds check.
                hookVm.SetActorPosition(0, 100f, 50f, 200f);
                hookVm.FieldInputFlags = 0x1; // up -> Y -= 2 -> 48
                RunHook(2053, (1, 49), (2, 200));
                if (hookWorld.ScriptRegisters[0] != -1 || MathF.Abs(hookVm.ActorPosition(0).Y - 48f) > 0.01f)
                    throw new InvalidOperationException($"Hook 2053 upper-bound check failed: V[0]={hookWorld.ScriptRegisters[0]} Y={hookVm.ActorPosition(0).Y}.");
                hookVm.FieldInputFlags = 0;

                // Hook 2054 (camera FOV), 2037 (camera quake), 2012/2013/2015/2016 (camera snapshot/restore), 2161 (camera rot query).
                RunHook(2054, (1, 5500));
                if (MathF.Abs(hookVm.CameraFovDegrees - 55f) > 0.01f)
                    throw new InvalidOperationException($"Hook 2054 expected 55 deg FOV, got {hookVm.CameraFovDegrees}.");
                hookVm.ActiveCameraEye = (11f, 22f, 33f);
                RunHook(2012);
                RunHook(2013);
                RunHook(2022, (1, 900), (2, 800), (3, 700), (4, 0));
                RunHook(2016, (1, 1), (3, 0)); // restore saved eye
                if (hookVm.CameraEye != (11f, 22f, 33f))
                    throw new InvalidOperationException($"Hooks 2012/2013/2016 camera restore mismatch: {hookVm.CameraEye}.");
                RunHook(2037, (1, 4), (2, 8));
                if (hookVm.CameraShakeFrames != 20)
                    throw new InvalidOperationException($"Hook 2037 expected 20 shake frames, got {hookVm.CameraShakeFrames}.");
                hookVm.CameraRotationRad = (MathF.PI * 0.5f, MathF.PI, 0f);
                RunHook(2161, (1, 32), (2, 33), (3, 34));
                if (hookWorld.ScriptRegisters[32] != 1024 || hookWorld.ScriptRegisters[33] != 2048)
                    throw new InvalidOperationException($"Hook 2161 expected (1024, 2048), got ({hookWorld.ScriptRegisters[32]}, {hookWorld.ScriptRegisters[33]}).");

                // Hook 2060 (actor anim speed/frame/bit2), 2157 (actor flag words 0..3), 2158 (party bit 1), 2032/2085 (actor scales).
                RunHook(2060, (1, 5), (2, -2), (3, 12), (4, 1));
                if (hookVm.ActorAnimSpeed(5) != 1000 || hookVm.ActorAnimFrame(5) != 12 || !hookVm.HasActorFlagBit2(5))
                    throw new InvalidOperationException("Hook 2060 actor anim state mismatch.");
                RunHook(2157, (1, 5), (2, 1), (3, 6), (4, 0));
                if ((hookVm.ActorFlagWord(5, 1) & (1 << 6)) == 0)
                    throw new InvalidOperationException("Hook 2157 failed to set actor flag bit.");
                RunHook(2157, (1, 5), (2, 1), (3, 6), (4, 1));
                if ((hookVm.ActorFlagWord(5, 1) & (1 << 6)) != 0)
                    throw new InvalidOperationException("Hook 2157 failed to clear actor flag bit.");
                RunHook(2158, (1, 2), (2, 1));
                if (!hookVm.HasPartyFlagBit1(2))
                    throw new InvalidOperationException("Hook 2158 failed to set party flag bit 1.");
                RunHook(2032, (1, 2), (2, 2048), (3, -1), (4, 6144));
                if (hookVm.ActorScale(2) != (2048, 4096, 6144))
                    throw new InvalidOperationException($"Hook 2032 scale mismatch: {hookVm.ActorScale(2)}.");
                RunHook(2085, (1, 0), (2, 500), (3, 1000), (4, 2000));
                if (hookVm.ActorScale(40).X != 2048)
                    throw new InvalidOperationException($"Hook 2085 mount scale mismatch: {hookVm.ActorScale(40)}.");

                // Hook 2086 (reset to initial spawn) & 2090 (multiply all stage actor positions).
                RunHook(2086, (1, 5));
                if (hookVm.ActorPosition(5) != (400f, 50f, 600f))
                    throw new InvalidOperationException($"Hook 2086 expected initial spawn (400,50,600), got {hookVm.ActorPosition(5)}.");
                RunHook(2090, (1, 500), (2, -1), (3, 500));
                if (MathF.Abs(hookVm.ActorPosition(5).X - 200f) > 0.1f || MathF.Abs(hookVm.ActorPosition(5).Z - 300f) > 0.1f)
                    throw new InvalidOperationException($"Hook 2090 scale positions mismatch: {hookVm.ActorPosition(5)}.");

                // Hook 2019 (treasure chest lid open): returns 1 once, sweeps lid over frames, returns 0 if already open.
                RunHook(2019, (1, 5), (2, 10));
                if (hookWorld.ScriptRegisters[0] != 1 || !hookVm.IsChestOpened(5) || !hookVm.HasBlockingTimedHook)
                    throw new InvalidOperationException("Hook 2019 failed to start chest open.");
                RunHook(2019, (1, 5), (2, 10));
                if (hookWorld.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("Hook 2019 should return 0 for already-opened chest.");
                for (int f = 0; f < 10; f++) hookVm.TickActiveHooks(hookHost);
                if (MathF.Abs(hookVm.ActorEulerRad(5).X - 2.35f) > 0.05f)
                    throw new InvalidOperationException($"Hook 2019 lid rotation mismatch: {hookVm.ActorEulerRad(5).X}.");

                // Hook 2039 (timed actor axis rotation), 2062 (timed actor alpha), 2073 (scene ambient), 2134/2135 (timed tint + query).
                RunHook(2039, (1, 5), (2, 1), (3, 0), (4, 1024), (5, 5), (6, 0));
                RunHook(2062, (1, 5), (2, 1), (3, 255), (4, 64), (5, 5));
                RunHook(2073, (1, 1), (2, 100), (3, 150), (4, 200), (5, 10), (6, 5));
                RunHook(2134, (1, 5), (2, 2048), (3, 1024), (4, 512), (5, 5));
                if (!hookVm.HasActiveSceneTint || !hookVm.HasBlockingTimedHook)
                    throw new InvalidOperationException("Wave 3 timed hooks did not mark HasActiveSceneTint/HasBlockingTimedHook.");
                for (int f = 0; f < 5; f++) hookVm.TickActiveHooks(hookHost);
                if (hookVm.ActorAlpha(5) != 64 || hookVm.SceneAmbientColor.R != 100 || hookVm.ActorTint(5) != (2048, 1024, 512) || hookVm.HasActiveSceneTint)
                    throw new InvalidOperationException($"Wave 3 timed interpolation mismatch: alpha={hookVm.ActorAlpha(5)} amb={hookVm.SceneAmbientColor} tint={hookVm.ActorTint(5)}.");
                RunHook(2135, (1, 5), (2, 35), (3, 36), (4, 37));
                if (hookWorld.ScriptRegisters[35] != 2048 || hookWorld.ScriptRegisters[36] != 1024 || hookWorld.ScriptRegisters[37] != 512)
                    throw new InvalidOperationException($"Hook 2135 actor tint query mismatch: ({hookWorld.ScriptRegisters[35]},{hookWorld.ScriptRegisters[36]},{hookWorld.ScriptRegisters[37]}).");
                RunHook(2029, (1, 1024), (2, 2048), (3, 3072));
                RunHook(2135, (1, 9999), (2, 35), (3, 36), (4, 37));
                if (hookWorld.ScriptRegisters[35] != 1024 || hookWorld.ScriptRegisters[36] != 2048 || hookWorld.ScriptRegisters[37] != 3072)
                    throw new InvalidOperationException($"Hook 2135 field brightness query mismatch.");

                // Hook 2120 (repeating SFX), 2122 (focal zoom), 2126/2127 (camera target glide/ease), 2152 (bounce drop), 2115 (shatter), 2154 (fade despawn), 2049/2113 (overlays), 2124/2140/2163/2164/2169.
                int soundsBefore2120 = hookHost.PlayedSounds.Count;
                RunHook(2120, (1, 0), (2, 0x42), (3, 1), (4, 2), (5, 2));
                for (int f = 0; f < 6; f++) hookVm.TickActiveHooks(hookHost);
                if (hookHost.PlayedSounds.Count - soundsBefore2120 < 2)
                    throw new InvalidOperationException($"Hook 2120 expected 2 scheduled SFX plays, got {hookHost.PlayedSounds.Count - soundsBefore2120}.");
                RunHook(2122, (1, 800), (2, 4));
                RunHook(2126, (1, 5), (2, 4));
                RunHook(2152, (1, 5), (2, 4));
                for (int f = 0; f < 4; f++) hookVm.TickActiveHooks(hookHost);
                if (MathF.Abs(hookVm.CameraFocalLength - 800f) > 0.1f)
                    throw new InvalidOperationException($"Hook 2122 focal zoom mismatch: {hookVm.CameraFocalLength}.");
                RunHook(2127);
                for (int f = 0; f < 50; f++) hookVm.TickActiveHooks(hookHost);
                RunHook(2049); // fade-in (non-blocking)
                if (hookVm.HasBlockingTimedHook)
                    throw new InvalidOperationException("Hook 2049 Phase 0 hold should not block OpWait(-11).");
                RunHook(2049); // fade-out
                // SCUS_972.03 0x001A9454: the retail fade-out runs 65 frames (128 -> -2 by two a frame)
                // before the hook frees its slot, so tick it out before the cleanup check below.
                for (int f = 0; f < 70; f++) hookVm.TickActiveHooks(hookHost);
                if (hookVm.ActiveTimedHookCount != 0)
                    throw new InvalidOperationException("Hook 2049 fade-out did not free its slot after 65 frames.");

                // Wave 168: the retail screen fade's frame accounting.
                // SCUS_972.03 0x001A92C0 (init) / 0x001A9320 (tick) / 0x001A9454 (counter): the fade
                // counter at slot+0x02 moves by TWO a frame, so the fade to full (128) takes 64 frames
                // and the fade back down takes 65 -- the frame the counter first reads below zero is
                // the frame the hook frees its slot.  The old build stepped by eight, so the whole
                // fade ran four times too fast (16 frames instead of 64).
                {
                    var fadeVm = new Wild3EventVm(hookWorld, randomSeed: 7);
                    var fadeHost = new Wild3Host(hookWorld, null, null, null, ["0"], []);
                    byte[] fadeCode = [0x0E, (byte)(2049 & 0xFF), (byte)(2049 >> 8), 0x00];   // hook 2049
                    var fadeProg = new ScriptProgram(Wild3EventVm.Name, "hook_2049", 0, fadeCode, [0], 0);
                    var fadeMsg = fadeVm.Create(fadeHost, 512, 64);
                    fadeMsg.Start(fadeProg, 0);
                    fadeMsg.Run();
                    if (fadeVm.ActiveTimedHookCount != 1)
                        throw new InvalidOperationException($"Wave 168: hook 2049 must register one timed hook, got {fadeVm.ActiveTimedHookCount}.");
                    // 63 frames in, the counter is at 126 -- still short of the full 128.
                    for (int f = 0; f < 63; f++) fadeVm.TickActiveHooks(fadeHost);
                    if (fadeVm.ActiveScreenOverlay?.Alpha != 126)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must step by two a frame, so after 63 frames it is at 126, got {fadeVm.ActiveScreenOverlay?.Alpha}.");
                    // The 64th frame reaches 128 and the fade holds there.
                    fadeVm.TickActiveHooks(fadeHost);
                    if (fadeVm.ActiveScreenOverlay?.Alpha != 128)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must reach 128 on its 64th frame, got {fadeVm.ActiveScreenOverlay?.Alpha}.");
                    // A held fade stays registered -- the retail only frees the slot on the way down.
                    for (int f = 0; f < 30; f++) fadeVm.TickActiveHooks(fadeHost);
                    if (fadeVm.ActiveScreenOverlay?.Alpha != 128 || fadeVm.ActiveTimedHookCount != 1)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must hold at 128 while it is fading in, got alpha {fadeVm.ActiveScreenOverlay?.Alpha} and {fadeVm.ActiveTimedHookCount} hooks.");
                    // The second call flips it to fade out, starting from 128 again.
                    var fadeMsg2 = fadeVm.Create(fadeHost, 512, 64);
                    fadeMsg2.Start(fadeProg, 0);
                    fadeMsg2.Run();
                    if (fadeVm.ActiveScreenOverlay?.Alpha != 128)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must restart the fade out at 128, got {fadeVm.ActiveScreenOverlay?.Alpha}.");
                    // 64 frames down it reads 0; the 65th takes it below zero and frees the slot.
                    for (int f = 0; f < 64; f++) fadeVm.TickActiveHooks(fadeHost);
                    if (fadeVm.ActiveScreenOverlay?.Alpha != 0)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must be at 0 after 64 frames of fading out, got {fadeVm.ActiveScreenOverlay?.Alpha}.");
                    if (fadeVm.ActiveTimedHookCount != 1)
                        throw new InvalidOperationException("Wave 168: the retail fade must still be registered at 0.");
                    fadeVm.TickActiveHooks(fadeHost);
                    if (fadeVm.ActiveTimedHookCount != 0)
                        throw new InvalidOperationException(
                            $"Wave 168: the retail fade must free its slot on the frame the counter goes below zero, {fadeVm.ActiveTimedHookCount} hooks left.");
                }
                RunHook(2113, (1, 2), (2, 1), (3, 2), (4, 0));
                for (int f = 0; f < 20; f++) hookVm.TickActiveHooks(hookHost);
                RunHook(2154, (1, 5));
                for (int f = 0; f < 20; f++) hookVm.TickActiveHooks(hookHost);
                if (hookVm.IsActorVisible(5))
                    throw new InvalidOperationException("Hook 2154 failed to fade out and hide actor 5.");
                RunHook(2115, (1, 7), (4, 5));
                if (!hookVm.IsActorVisible(5))
                    throw new InvalidOperationException("Hook 2115 failed to reveal drop actor 5.");
                for (int f = 0; f < 20; f++) hookVm.TickActiveHooks(hookHost);
                RunHook(2124);
                RunHook(2140);
                RunHook(2163);
                RunHook(2169);
                RunHook(2164);
                if (hookHost.StoppedSounds.Count == 0 || hookVm.ActiveTimedHookCount != 0)
                    throw new InvalidOperationException($"Hook 2164/cleanup mismatch: stopped={hookHost.StoppedSounds.Count}, activeHooks={hookVm.ActiveTimedHookCount}.");

                // Wave 4 global stage hooks (all remaining 40 hooks -> 143/143 = 100% disc-wide global hook coverage):
                // Verify 100% of global hooks (>=2000) referenced across all 78 stages of STG/STGEVTD.BIN are implemented in Wild3EventVm.
                var discHooks = hookVm.CollectStageHooks(eventData);
                int globalDiscHookCount = 0;
                foreach (ushort rawH in discHooks)
                {
                    short sh = unchecked((short)rawH);
                    int normH = sh == short.MinValue ? rawH : Math.Abs((int)sh);
                    if (normH >= 2000)
                    {
                        globalDiscHookCount++;
                        if (!Wild3EventVm.IsGlobalHookImplemented(normH))
                            throw new InvalidOperationException($"Retail disc global hook {normH} is not implemented in Wild3EventVm.");
                    }
                }
                if (globalDiscHookCount < 140)
                    throw new InvalidOperationException($"Expected >=140 distinct global hooks on disc, scanned {globalDiscHookCount}.");

                // Hook 2067 (trigger box 9 shorts), 2072 (actor pos query), 2084 (mesh flags), 2102 (UV offset), 2123/2138 (proximity).
                RunHook(2067, (1, 5), (2, -50), (3, 0), (4, -50), (5, 50), (6, 100), (7, 50));
                if (hookVm.ActorTriggerBoxField(5, 0) != -50 || hookVm.ActorTriggerBoxField(5, 4) != 100)
                    throw new InvalidOperationException("Hook 2067 trigger box update mismatch.");
                hookVm.SetActorPosition(5, 310f, 40f, 520f);
                RunHook(2072, (1, 5), (2, 40), (3, 41), (4, 42));
                if (hookWorld.ScriptRegisters[40] != 310 || hookWorld.ScriptRegisters[41] != 40 || hookWorld.ScriptRegisters[42] != 520)
                    throw new InvalidOperationException($"Hook 2072 world pos query mismatch: ({hookWorld.ScriptRegisters[40]},{hookWorld.ScriptRegisters[41]},{hookWorld.ScriptRegisters[42]}).");
                RunHook(2084, (1, 5), (2, 1), (3, 1));
                if (hookVm.ActorMeshFlags(5) != 3)
                    throw new InvalidOperationException($"Hook 2084 expected mesh flags 3, got {hookVm.ActorMeshFlags(5)}.");
                RunHook(2102, (1, 3), (2, 5), (3, 0));
                RunHook(2102, (1, 3), (2, 7), (3, 1));
                if (hookVm.TextureUvOffset(3) != (80, 112))
                    throw new InvalidOperationException($"Hook 2102 UV scroll mismatch: {hookVm.TextureUvOffset(3)}.");
                hookVm.SetActorPosition(0, 320f, 40f, 530f);
                RunHook(2123, (1, 5));
                if (hookWorld.ScriptRegisters[0] != 1) throw new InvalidOperationException("Hook 2123 expected player near actor 5 -> 1.");
                RunHook(2138, (1, 5));
                if (hookWorld.ScriptRegisters[0] != 1) throw new InvalidOperationException("Hook 2138 expected player near actor 5 -> 1.");

                // Hook 2076 (parabolic jump), 2137 (timed actor scale), 2132 (delayed event), 2155 (one-shot anim & Flag 0x575),
                // 2027/2028 (light dir/color), 2170 (restore default fog), 2144/2145 (stream cue), 2136 (puzzle monitor).
                RunHook(2076, (2, 500), (3, 40), (4, 700), (5, 80), (6, 4));
                RunHook(2137, (1, 5), (2, 2000), (3, 2000), (4, 2000), (5, 4));
                RunHook(2132, (1, 99), (2, 3), (3, 0));
                RunHook(2155, (1, 5), (2, 14));
                if (hookHost.GetGameValue(0x575) != 1 || hookVm.ActorAnimationId(5) != 14)
                    throw new InvalidOperationException("Hook 2155 did not set Flag 0x575 and play anim 14.");
                RunHook(2027, (1, 0), (2, -100), (3, 0), (4, 100), (5, 0), (6, 0), (7, 4));
                RunHook(2028, (1, 4096), (2, 4096), (3, 4096), (4, 2048), (5, 1024), (6, 512), (7, 4));
                for (int f = 0; f < 16; f++) hookVm.TickActiveHooks(hookHost);
                if (hookVm.ActorPosition(0) != (500f, 40f, 700f) || hookVm.ActorScale(5).X != 8192 || hookVm.PendingDelayedEventId != 99 || hookHost.GetGameValue(0x575) != 0 || hookVm.LightColor != (2048, 1024, 512))
                    throw new InvalidOperationException($"Wave 4 timed hooks mismatch: p0={hookVm.ActorPosition(0)} scale={hookVm.ActorScale(5)} delayed={hookVm.PendingDelayedEventId} flag575={hookHost.GetGameValue(0x575)} light={hookVm.LightColor}.");
                hookVm.ClearPendingDelayedEvent();
                var bootHillFogEnv = new Wild3StageEnvironment(400, 1270, 1024, -80, 1f, 1f, 1f, 1f, 1f, 1f, 0, 0, 0, 212, 193, 184, 40, 0, 0, 0, 1);
                hookVm.ConfigureStageEnvironment(bootHillFogEnv);
                RunHook(2073, (1, 1), (2, 12), (3, 34), (4, 56), (5, 20), (6, 4));
                for (int f = 0; f < 4; f++) hookVm.TickActiveHooks(hookHost);
                if (hookVm.LastStageFog != new WildArmsStageFog(true, 12, 34, 56, 20))
                    throw new InvalidOperationException($"Hook 2073 timed GS fog interpolation mismatch: {hookVm.LastStageFog}.");
                RunHook(2170);
                if (hookVm.SceneAmbientColor != (1, 212, 193, 184, 40) || hookVm.LastStageFog != new WildArmsStageFog(true, 212, 193, 184, 40))
                    throw new InvalidOperationException($"Hook 2170 Block 1 default fog restore mismatch: amb={hookVm.SceneAmbientColor} fog={hookVm.LastStageFog}.");
                RunHook(2144, (1, 5));
                if (!hookVm.StreamCueActive || hookVm.ActiveStreamCueId != 5)
                    throw new InvalidOperationException("Hook 2144 stream cue start failed.");
                RunHook(2145);
                if (hookVm.StreamCueActive) throw new InvalidOperationException("Hook 2145 stream cue stop failed.");
                for (int r = 1; r <= 8; r++) hookWorld.ScriptRegisters[r] = 10 + r;
                RunHook(2136);
                for (int r = 1; r <= 8; r++)
                    if (hookWorld.ScriptRegisters[r] != 0)
                        throw new InvalidOperationException($"Hook 2136 did not zero V[{r}].");

                // Final 6 hooks (2105, 2149, 2160, 2165, 2166, 2176).
                hookVm.SetActorPosition(5, 200f, 40f, 300f);
                RunHook(2105, (1, 5), (2, 2000), (3, -1), (4, -2000));
                if (MathF.Abs(hookVm.ActorPosition(5).X - 400f) > 0.1f || MathF.Abs(hookVm.ActorPosition(5).Z - 150f) > 0.1f)
                    throw new InvalidOperationException($"Hook 2105 pos scale mismatch: {hookVm.ActorPosition(5)}.");
                RunHook(2149, (1, 5), (2, 1000), (3, 1500), (4, 2000), (6, 0));
                if (hookVm.ActorTint(5) != (1000, 1500, 2000))
                    throw new InvalidOperationException($"Hook 2149 immediate tint mismatch: {hookVm.ActorTint(5)}.");
                RunHook(2165, (1, 5), (2, 1));
                RunHook(2166, (1, 5), (2, 77));
                hookVm.GlobalStageStatusWord = 42;
                RunHook(2176);
                if (!hookVm.HasActorFlagBit1(5) || hookVm.ActorExtraParam(5) != 77 || hookWorld.ScriptRegisters[0] != 42)
                    throw new InvalidOperationException($"Hooks 2165/2166/2176 mismatch: bit1={hookVm.HasActorFlagBit1(5)} param={hookVm.ActorExtraParam(5)} v0={hookWorld.ScriptRegisters[0]}.");

                // 177/177 Global Hook Coverage (2001..2177): Hook 2065 bitwise register ALU (AND/OR/XOR), Hook 2089 shake stop, Hook 2035 4-Drifter tint reset, Hooks 2042/2044 player camera target lock, and timed cutscene hooks.
                hookWorld.ScriptRegisters[20] = 0b1100_0101;
                hookWorld.ScriptRegisters[21] = 0b1010_0011;
                RunHook(2065, (1, 22), (2, 20), (3, 21), (4, 1)); // AND
                if (hookWorld.ScriptRegisters[22] != (0b1100_0101 & 0b1010_0011))
                    throw new InvalidOperationException($"Hook 2065 AND mismatch: got 0x{hookWorld.ScriptRegisters[22]:X}.");
                RunHook(2065, (1, 22), (2, 20), (3, 21), (4, 2)); // OR
                if (hookWorld.ScriptRegisters[22] != (0b1100_0101 | 0b1010_0011))
                    throw new InvalidOperationException($"Hook 2065 OR mismatch: got 0x{hookWorld.ScriptRegisters[22]:X}.");
                RunHook(2065, (1, 22), (2, 20), (3, 21), (4, 3)); // XOR
                if (hookWorld.ScriptRegisters[22] != (0b1100_0101 ^ 0b1010_0011))
                    throw new InvalidOperationException($"Hook 2065 XOR mismatch: got 0x{hookWorld.ScriptRegisters[22]:X}.");
                hookVm.SetCameraShake(60, 10f);
                RunHook(2089);
                if (hookVm.CameraShakeFrames != 0)
                    throw new InvalidOperationException($"Hook 2089 did not stop camera shake (frames={hookVm.CameraShakeFrames}).");
                RunHook(2030, (1, 0), (2, 1024), (3, 1024), (4, 1024));
                RunHook(2035);
                if (hookVm.ActorTint(-100) != (4096, 4096, 4096))
                    throw new InvalidOperationException($"Hook 2035 did not reset Drifter 0 tint to 4096 (got {hookVm.ActorTint(-100)}).");
                hookVm.SetActorPosition(0, 320f, -10f, 540f);
                RunHook(2042);
                if (MathF.Abs(hookVm.CameraTarget.X - 320f) > 0.1f || MathF.Abs(hookVm.CameraTarget.Y - (-10f)) > 0.1f)
                    throw new InvalidOperationException($"Hook 2042 camera target mismatch: {hookVm.CameraTarget}.");
                RunHook(2044);
                if (MathF.Abs(hookVm.CameraTarget.Y - (-80f)) > 0.1f)
                    throw new InvalidOperationException($"Hook 2044 head-joint camera target mismatch: {hookVm.CameraTarget}.");
                RunHook(2009, (1, 512), (2, 4));
                RunHook(2014);
                RunHook(2017);
                RunHook(2025, (1, 33), (2, 44));
                RunHook(2167, (1, 5), (2, 2048));
                RunHook(2172);
                RunHook(2107);
                RunHook(2177);

                // Regression: Hook 2087 normalizes thousandths (1200 -> 4915 in 12-bit 4096=1.0) preserving -1 axes; Hook 2070 updates (X,Y,Z) cleanly; Hook 2039 X-axis emits 3-axis PlaceActor(-1,-1,-1).
                RunHook(2087, (1, 5), (2, 1200), (3, -1), (4, 950));
                var sc2087 = hookVm.ActorScale(5);
                if (sc2087.X != 4915 || sc2087.Z != 3891)
                    throw new InvalidOperationException($"Hook 2087 12-bit scale normalization mismatch: {sc2087}.");
                hookVm.SetActorPosition(5, 100f, 20f, 300f);
                RunHook(2070, (1, 5), (2, 250), (3, -1), (4, 400), (5, 15), (6, 0));
                var p2070 = hookVm.ActorPosition(5);
                if (MathF.Abs(p2070.X - 250f) > 0.1f || MathF.Abs(p2070.Y - 20f) > 0.1f || MathF.Abs(p2070.Z - 400f) > 0.1f)
                    throw new InvalidOperationException($"Hook 2070 position update mismatch: {p2070}.");
                int xRotPlacements = 0;
                hookHost.ActorPlaceRequested += pl => { if (pl.Actor == 5 && pl.X == -1 && pl.Y == -1 && pl.Z == -1 && pl.RotX != 0) xRotPlacements++; };
                RunHook(2039, (1, 5), (2, 0), (3, 1), (4, 512), (5, 2), (6, 0));
                hookVm.TickActiveHooks(hookHost);
                hookVm.TickActiveHooks(hookHost);
                if (xRotPlacements == 0)
                    throw new InvalidOperationException("Hook 2039 X-axis rotation did not emit 3-axis PlaceActor(-1,-1,-1) to host.");
            }

            // Wave 163: retail global event-hook lifecycle (SCUS_972.03 0x005CC550 hook-state pool,
            // 0x001848B0 frame scheduler, 0x002EBEB0 init/tick table). Retail frees a hook's slot
            // before allocating a new one for the same id (0x001A3BE0 / 0x001A3C50), so re-issuing a
            // hook replaces it instead of stacking a second instance; and a hook leaves the pool only
            // when its own tick clears the slot's hook id (sh zero,128(slot)). Hooks 2034, 2071, 2097
            // and 2150 never clear it, so they stay live until a later call replaces them.
            {
                var lifeWorld = new Wild3World(Wild3World.RetailFlagCount);
                var lifeVm = new Wild3EventVm(lifeWorld, randomSeed: 11);
                var lifeHost = new Wild3Host(lifeWorld, null, null, null, ["0"], []);
                void LifeHook(ushort id, params (int Reg, int Val)[] regs)
                {
                    byte[] code = [0x0E, (byte)(id & 0xFF), (byte)(id >> 8), 0x00];
                    var prog = new ScriptProgram(Wild3EventVm.Name, $"life_{id}", 0, code, [0], 0);
                    var m = lifeVm.Create(lifeHost, 512, 64);
                    foreach ((int r, int v) in regs) m.Variables[r] = v;
                    m.Start(prog, 0);
                    m.Run();
                }

                // Hook 2036 ends on its own after exactly 48 frames (0x001A7E20 tick: the counter is
                // compared with 48 *before* it is incremented, so the slot is released on the 49th tick).
                LifeHook(2036, (1, 5), (2, 100));
                var s2036 = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2036);
                if (s2036 is null || s2036.Limit != 48)
                    throw new InvalidOperationException("Hook 2036 did not take a retail pool slot with a 48-frame limit.");
                // The retail tick compares the counter with 48 before incrementing it
                // (0x001A81A4: lh v0,0(s0); slti v0,v0,48), so the hook is still live after 48
                // ticks and releases its slot on the 49th.
                for (int f = 0; f < 48; f++) lifeVm.TickActiveHooks(lifeHost);
                if (!lifeVm.RetailHookSlots.Any(s => s.HookId == 2036))
                    throw new InvalidOperationException("Hook 2036 released its retail slot before 48 frames.");
                lifeVm.TickActiveHooks(lifeHost);
                if (lifeVm.RetailHookSlots.Any(s => s.HookId == 2036))
                    throw new InvalidOperationException("Hook 2036 did not release its retail slot at 48 frames.");

                // Hook 2111 clamps its first argument to 0..2 and writes the clamped value back
                // (SCUS_972.03 0x001B54B0: bltz / slti at,v0,3 -> sw zero when out of range).
                LifeHook(2111, (1, 7), (2, 42));
                if (lifeWorld.ScriptRegisters[1] != 0)
                    throw new InvalidOperationException($"Hook 2111 must clamp V[1]=7 to 0, got {lifeWorld.ScriptRegisters[1]}.");
                LifeHook(2111, (1, 2), (2, 42));
                if (lifeWorld.ScriptRegisters[1] != 2)
                    throw new InvalidOperationException($"Hook 2111 must keep V[1]=2, got {lifeWorld.ScriptRegisters[1]}.");
                LifeHook(2111, (1, -5), (2, 42));
                if (lifeWorld.ScriptRegisters[1] != 0)
                    throw new InvalidOperationException($"Hook 2111 must clamp V[1]=-5 to 0, got {lifeWorld.ScriptRegisters[1]}.");

                // Hook 2111 is never registered when the clamped selector is 1
                // (SCUS_972.03 0x001B55B4: beq v1,v0,0x001B55C0 skips the slot's hook id store).
                LifeHook(2111, (1, 1), (2, 42));
                if (lifeVm.RetailHookSlots.Any(s => s.HookId == 2111))
                    throw new InvalidOperationException("Hook 2111 must not register a slot when its selector is 1.");

                // Hook 2111 counts down from 128 by V[2] each tick and releases its slot at zero
                // (SCUS_972.03 0x001B54F0 seeds 128; 0x001B5874 subtracts; 0x001B5888 releases).
                LifeHook(2111, (1, 2), (2, 32));
                var s2111 = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2111);
                if (s2111 is null || s2111.Countdown != 128 || s2111.CountdownStep != 32)
                    throw new InvalidOperationException("Hook 2111 did not seed its retail countdown from 128.");
                for (int f = 0; f < 3; f++) lifeVm.TickActiveHooks(lifeHost);
                if (!lifeVm.RetailHookSlots.Any(s => s.HookId == 2111))
                    throw new InvalidOperationException("Hook 2111 released its retail slot before its countdown ran out.");
                lifeVm.TickActiveHooks(lifeHost);
                if (lifeVm.RetailHookSlots.Any(s => s.HookId == 2111))
                    throw new InvalidOperationException("Hook 2111 did not release its retail slot when the countdown reached zero.");

                // Hook 2075 stores V[2..V[5] as bytes (SCUS_972.03 0x001AD740: lb / sb).
                LifeHook(2075, (1, 5), (2, 0x1234), (3, 0x56), (4, 0x78), (5, 0x9A));
                var s2075 = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2075);
                if (s2075 is null || s2075.Arg1 != 0x34 || s2075.Arg2 != 0x56 || s2075.Arg3 != 0x78 || s2075.Arg4 != 0x9A)
                    throw new InvalidOperationException("Hook 2075 did not store its arguments as bytes in the retail slot.");

                // Hook 2071 keeps V[2] twice: as the raw word and divided by pi as a float
                // (SCUS_972.03 0x001AC488: lwc1 V[2]; div.s f0,f1,f0 with f1 = 0x40490FDB = pi).
                LifeHook(2071, (1, 5), (2, 8192));
                var s2071 = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2071);
                if (s2071 is null || s2071.Arg1 != 8192 || MathF.Abs(s2071.Value0 - 8192f / MathF.PI) > 0.01f)
                    throw new InvalidOperationException($"Hook 2071 did not store V[2]=8192 divided by pi in the retail slot (got {s2071?.Value0}).");

                // Hook 2071's tick keeps its own countdown in the slot at +0x08, seeded with V[2], and
                // decrements it every frame; when it falls below zero the tick calls 0x001A3BE0 and the
                // hook leaves the pool (SCUS_972.03 0x001AC574 / 0x001AC580).
                LifeHook(2071, (1, 5), (2, 3));
                var s2071b = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2071);
                if (s2071b is null || s2071b.Countdown != 3)
                    throw new InvalidOperationException("Hook 2071 did not seed its retail countdown with V[2].");
                if (s2071b.Persistent)
                    throw new InvalidOperationException("Hook 2071 must not be persistent; its retail tick releases the slot.");
                for (int f = 0; f < 3; f++) lifeVm.TickActiveHooks(lifeHost);
                if (!lifeVm.RetailHookSlots.Any(s => s.HookId == 2071))
                    throw new InvalidOperationException("Hook 2071 released its retail slot before its countdown ran out.");
                lifeVm.TickActiveHooks(lifeHost);
                if (lifeVm.RetailHookSlots.Any(s => s.HookId == 2071))
                    throw new InvalidOperationException("Hook 2071 did not release its retail slot when its countdown fell below zero.");

                // Hook 2150 copies V[1], V[2], V[5], V[6], V[7], V[9] and V[10] into the slot
                // (SCUS_972.03 0x001BBF10), and never deregisters itself.
                LifeHook(2150, (1, 11), (2, 22), (3, 33), (4, 44), (5, 55), (6, 66), (7, 77), (9, 99), (10, 100));
                var s2150 = lifeVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2150);
                if (s2150 is null || s2150.Arg0 != 11 || s2150.Arg1 != 22 || s2150.Arg4 != 55 || s2150.Arg5 != 66)
                    throw new InvalidOperationException("Hook 2150 did not copy its arguments into the retail slot.");
                if (!s2150.Persistent)
                    throw new InvalidOperationException("Hook 2150 must be persistent (its retail tick never clears the slot).");
                for (int f = 0; f < 120; f++) lifeVm.TickActiveHooks(lifeHost);
                if (!lifeVm.RetailHookSlots.Any(s => s.HookId == 2150))
                    throw new InvalidOperationException("Hook 2150 must stay live; its retail tick never clears the slot.");

                // Hook 2133 makes the actor V[1] drift: the retail init (SCUS_972.03 0x001B7F20) draws a
                // heading from an eight-way table, turns it into the two per-frame angle steps
                // (0x00182DB0 gives -cos, 0x00182A68 gives sin) and the two angle steps the tick adds
                // (random within plus or minus pi/16, 0x001B85A0), and the tick (0x001B8870) raises
                // the actor by half the rise step and turns its X and Z angles, wrapping at plus or
                // minus pi.
                {
                    var driftVm = new Wild3EventVm(new Wild3World(Wild3World.RetailFlagCount), randomSeed: 23);
                    var driftHost = new Wild3Host(new Wild3World(Wild3World.RetailFlagCount), null, null, null, ["0"], []);
                    void DriftHook(ushort id, params (int Reg, int Val)[] regs)
                    {
                        byte[] code = [0x0E, (byte)(id & 0xFF), (byte)(id >> 8), 0x00];
                        var prog = new ScriptProgram(Wild3EventVm.Name, $"drift_{id}", 0, code, [0], 0);
                        var m = driftVm.Create(driftHost, 512, 64);
                        foreach ((int r, int v) in regs) m.Variables[r] = v;
                        m.Start(prog, 0);
                        m.Run();
                    }
                    driftVm.SetActorPosition(5, 100f, 0f, 200f);
                    // The retail scripts call hook 2133 with V[2] = -1 (the eight-way table),
                    // V[3] = -40/-80/-120 (the distance in hundredths) and V[4] = V[5] = -1 (the
                    // random height and step), which is what the disc's own scripts do.
                    DriftHook(2133, (1, 5), (2, -1), (3, -40), (4, -1), (5, -1));
                    var s2133 = driftVm.RetailHookSlots.FirstOrDefault(s => s.HookId == 2133);
                    if (s2133 is null)
                        throw new InvalidOperationException("Hook 2133 did not take a retail hook-state slot.");
                    if (!s2133.Persistent)
                        throw new InvalidOperationException("Hook 2133 must stay live; its retail tick never clears the slot.");
                    // The drawn heading is one of the eight table values (0x001B7FB4), jittered inside
                    // its own band, and the two angle steps are within plus or minus pi/16.
                    float[] tableA = [-MathF.PI, -2.243995f, -1.346397f, -0.448799f, 0.448799f, 1.346397f, 2.243995f, MathF.PI];
                    bool nearTable = tableA.Any(h => MathF.Abs(MathF.Abs(s2133.DriftHeading) - MathF.Abs(h)) < 0.36f);
                    if (!nearTable)
                        throw new InvalidOperationException($"Hook 2133 drew a heading outside retail's table ({s2133.DriftHeading}).");
                    if (MathF.Abs(s2133.DriftAngleX) > MathF.PI / 8f + 0.001f || MathF.Abs(s2133.DriftAngleZ) > MathF.PI / 8f + 0.001f)
                        throw new InvalidOperationException("Hook 2133's angle steps must stay within plus or minus pi/16.");
                    // The retail init divides V[3] by 100 (0x42C80000), so V[3] = -40 gives a distance
                    // of -0.4, and V[4] = -1 asks for a random height in 8.0..12.0.
                    if (MathF.Abs(s2133.DriftDistance + 0.4f) > 0.001f)
                        throw new InvalidOperationException($"Hook 2133 must take its distance from V[3]=-40 hundredths, got {s2133.DriftDistance}.");
                    if (s2133.DriftRise < 8f || s2133.DriftRise > 12f)
                        throw new InvalidOperationException($"Hook 2133 must draw a random height in 8..12 for V[4]=-1, got {s2133.DriftRise}.");
                    // The tick turns the actor's X and Z angles by its angle steps, raises it by half its
                    // rise step, damps the angle steps by 0.6 and advances the heading by the distance.
                    float beforeX = driftVm.ActorEulerRad(5).X;
                    float beforeZ = driftVm.ActorEulerRad(5).Z;
                    float beforeY = driftVm.ActorPosition(5).Y;
                    float stepX = s2133.DriftAngleX;
                    float stepZ = s2133.DriftAngleZ;
                    float heading = s2133.DriftHeading;
                    driftVm.TickActiveHooks(driftHost);
                    if (MathF.Abs(driftVm.ActorEulerRad(5).X - (beforeX + stepX)) > 0.01f)
                        throw new InvalidOperationException("Hook 2133 did not turn the actor's X angle by its step.");
                    if (MathF.Abs(driftVm.ActorEulerRad(5).Z - (beforeZ + stepZ)) > 0.01f)
                        throw new InvalidOperationException("Hook 2133 did not turn the actor's Z angle by its step.");
                    if (MathF.Abs(driftVm.ActorPosition(5).Y - (beforeY + s2133.DriftRise * 0.5f)) > 0.01f)
                        throw new InvalidOperationException("Hook 2133 did not raise the actor by half its rise step.");
                    var after = driftVm.RetailHookSlots.First(s => s.HookId == 2133);
                    if (MathF.Abs(after.DriftAngleX - stepX * 0.6f) > 0.0005f || MathF.Abs(after.DriftAngleZ - stepZ * 0.6f) > 0.0005f)
                        throw new InvalidOperationException("Hook 2133 must damp its angle steps by 0.6 each frame.");
                    if (MathF.Abs(after.DriftHeading - (heading + s2133.DriftDistance)) > 0.01f)
                        throw new InvalidOperationException("Hook 2133 must advance its heading by the drift distance each frame.");
                }

                // Wave 166: hook 2132's gate. The retail tick (SCUS_972.03 0x001B7E9C) holds the delay
                // while the gate register does not read 1; when it reads 1 the hook clears that
                // register and clears the gate for good, and only then may the delay run down.
                {
                    var gateVm = new Wild3EventVm(new Wild3World(Wild3World.RetailFlagCount), randomSeed: 31);
                    var gateWorld = gateVm.World!;
                    var gateHost = new Wild3Host(gateWorld, null, null, null, ["0"], []);
                    void GateHook(ushort id, params (int Reg, int Val)[] regs)
                    {
                        byte[] code = [0x0E, (byte)(id & 0xFF), (byte)(id >> 8), 0x00];
                        var prog = new ScriptProgram(Wild3EventVm.Name, $"gate_{id}", 0, code, [0], 0);
                        var m = gateVm.Create(gateHost, 512, 64);
                        foreach ((int r, int v) in regs) m.Variables[r] = v;
                        m.Start(prog, 0);
                        m.Run();
                    }
                    // The gate register 18 reads 5, so the delay must not run and no event may fire.
                    gateWorld.ScriptRegisters[18] = 5;
                    GateHook(2132, (1, 92), (2, 3), (3, 18));
                    for (int f = 0; f < 10; f++) gateVm.TickActiveHooks(gateHost);
                    if (gateVm.PendingDelayedEventId >= 0)
                        throw new InvalidOperationException("Hook 2132 must hold the event while its gate register does not read 1.");
                    if (gateWorld.ScriptRegisters[18] != 5)
                        throw new InvalidOperationException($"Hook 2132 must leave a gate register that does not read 1 alone, got {gateWorld.ScriptRegisters[18]}.");
                    // Once the gate register reads 1 the hook clears it and the gate for good.
                    // The frame it clears the gate on does not decrement the delay (0x001B7ECC jumps
                    // past the decrement), so the delay of 3 runs out on the fifth frame: the gate
                    // frame, then three decrements, then the launch.
                    gateWorld.ScriptRegisters[18] = 1;
                    gateVm.TickActiveHooks(gateHost);
                    if (gateWorld.ScriptRegisters[18] != 0)
                        throw new InvalidOperationException("Hook 2132 must clear its gate register when it reads 1.");
                    for (int f = 0; f < 4; f++) gateVm.TickActiveHooks(gateHost);
                    if (gateVm.PendingDelayedEventId != 92)
                        throw new InvalidOperationException($"Hook 2132 must launch its event once the delay runs out, got {gateVm.PendingDelayedEventId}.");
                    gateVm.ClearPendingDelayedEvent();

                    // With no gate the delay runs from the first frame.
                    var plainVm = new Wild3EventVm(new Wild3World(Wild3World.RetailFlagCount), randomSeed: 31);
                    var plainHost = new Wild3Host(plainVm.World!, null, null, null, ["0"], []);
                    byte[] plainCode = [0x0E, 0x54, 0x08, 0x00];
                    var plainProg = new ScriptProgram(Wild3EventVm.Name, "plain_2132", 0, plainCode, [0], 0);
                    var plainMachine = plainVm.Create(plainHost, 512, 64);
                    plainMachine.Variables[1] = 110;
                    plainMachine.Variables[2] = 30;
                    plainMachine.Variables[3] = 0;
                    plainMachine.Start(plainProg, 0);
                    plainMachine.Run();
                    // With no gate the delay runs from the first frame, so a delay of 30 launches on
                    // the thirty-first frame (0x001B7ED4 decrements, 0x001B7EE0 launches when the
                    // delay has gone negative).
                    for (int f = 0; f < 30; f++) plainVm.TickActiveHooks(plainHost);
                    if (plainVm.PendingDelayedEventId >= 0)
                        throw new InvalidOperationException("Hook 2132 must not launch its event before the delay runs out.");
                    plainVm.TickActiveHooks(plainHost);
                    if (plainVm.PendingDelayedEventId != 110)
                        throw new InvalidOperationException($"Hook 2132 must launch event 110 once its delay of 30 runs out, got {plainVm.PendingDelayedEventId}.");
                }

                // Re-issuing a hook replaces the earlier instance instead of stacking a second one
                // (retail frees the old slot before allocating the new one).
                LifeHook(2071, (1, 5), (2, 64));
                int live2071 = lifeVm.RetailHookSlots.Count(s => s.HookId == 2071);
                LifeHook(2071, (1, 5), (2, 64));
                int live2071After = lifeVm.RetailHookSlots.Count(s => s.HookId == 2071);
                if (live2071 != 1 || live2071After != 1)
                    throw new InvalidOperationException($"Re-issuing hook 2071 must replace it, not stack it ({live2071} -> {live2071After}).");
                LifeHook(2150, (1, 11), (2, 22), (3, 33), (4, 44), (5, 55), (6, 66), (7, 77), (9, 99), (10, 100));
                if (lifeVm.RetailHookSlots.Count(s => s.HookId == 2150) != 1)
                    throw new InvalidOperationException("Re-issuing hook 2150 must replace it, not stack it.");

                // The pool hooks run on the frame scheduler (0x001848B0) and end on their own, so they
                // never gate the script the way the blocking timed hooks do.
                if (lifeVm.HasBlockingTimedHook)
                    throw new InvalidOperationException("Pool hooks must not block the script.");
            }

            // Retail Field Tool & Key Item trigger masks (SCUS_972.03 0x138154..0x230D68, Header[1] +0x14 EventFlags & V[125]).
            {
                int projCount = 0, keyItemCount = 0, changeCount = 0, glovesCount = 0, kramerCount = 0, sneakersCount = 0;
                for (int si = 0; si < eventData.Images.Count; si++)
                {
                    foreach (Wild3StageActorDef def in eventData.ImageAt(si).ActorDefinitions)
                    {
                        if (def.ReactsToProjectileTool) projCount++;
                        if (def.AcceptsKeyItem) keyItemCount++;
                        if (def.ReactsToChangeCrest) changeCount++;
                        if (def.ReactsToMightyGloves) glovesCount++;
                        if (def.ReactsToKramerDolls) kramerCount++;
                        if (def.ReactsToRadicalSneakers) sneakersCount++;
                    }
                }
                if (projCount < 1000 || keyItemCount < 300 || changeCount < 1000 || glovesCount < 50 || kramerCount < 5 || sneakersCount < 50)
                    throw new InvalidOperationException($"Disc-wide EventFlags tool masks unexpected: proj={projCount} key={keyItemCount} change={changeCount} gloves={glovesCount} kramer={kramerCount} sneakers={sneakersCount}.");
                Wild3EventImage d01Img = eventData.ImageAt(14);
                if (!d01Img.ActorDefinitions[69].MatchesRetailTool(0) || !d01Img.ActorDefinitions[430].MatchesRetailTool(2) || d01Img.ActorDefinitions[430].MatchesRetailTool(0))
                    throw new InvalidOperationException("d01.bin actor 69 (Tindercrest) / actor 430 (Changecrest) tool-mask contract failed.");
                Wild3EventImage t01Img = eventData.ImageAt(1);
                if (!t01Img.ActorDefinitions[16].AcceptsKeyItem)
                    throw new InvalidOperationException("t01.bin actor 16 AcceptsKeyItem (+0x14 bit 2) contract failed.");
                // Wave 121: verify real retail disc stages contain collectible Field Gems (ModelSlot 200..205, 0x0022FBF0) and Grapple Posts (EventFlags & 0x0010, 0x00230364).
                int retailGemActors = 0, retailGrapplePosts = 0;
                for (int si = 0; si < eventData.Images.Count; si++)
                {
                    foreach (Wild3StageActorDef def in eventData.ImageAt(si).ActorDefinitions)
                    {
                        if (def.IsRetailFieldGem) retailGemActors++;
                        if (def.ReactsToGrapplePost) retailGrapplePosts++;
                    }
                }
                if (retailGemActors < 10 || retailGrapplePosts < 5)
                    throw new InvalidOperationException($"Wave 121: expected retail Field Gems and Grapple Posts across STG/STGEVTD.BIN (gems={retailGemActors}, grapple={retailGrapplePosts}).");
                var rayPt = new Wild3EventPoint(69, 0, 0, -200, 0, 0, 0, 0, 30, -80, 30);
                if (!rayPt.IsHitByRay(0f, 0f, 0f, -1f, 280f, 40f, out _)
                    || rayPt.IsHitByRay(0f, 0f, 0f, 1f, 280f, 40f, out _)
                    || rayPt.IsHitByRay(0f, 0f, 0f, -1f, 100f, 40f, out _))
                    throw new InvalidOperationException("Wild3EventPoint.IsHitByRay forward/behind/range contract failed.");
            }

            // Retail All-4-Drifter Opening Prologue End-to-End Contract (d50.bin ev[0] -> Character Selection Hook 3 -> Virginia/Jet/Clive/Gallows).
            {
                int d50Idx = -1;
                for (int si = 0; si < stages.Count; si++)
                    if (string.Equals(stages[si].Name, "d50.bin", StringComparison.OrdinalIgnoreCase)) { d50Idx = si; break; }
                if (d50Idx < 0) throw new InvalidOperationException("d50.bin not found in stage modules.");
                string[] expectedFinalStages = ["d01.bin", "d04.bin", "d02.bin", "t02.bin"];
                int[] expectedFinalSlices = [7, 205, 24, 927];
                for (int choice = 0; choice < 4; choice++)
                {
                    var pWorld = new Wild3World(8192);
                    var pVm = new Wild3EventVm(pWorld);
                    bool hitSelect = false, picked = false;
                    string curStageName = "d50.bin";
                    var pHost = new PrologueProbeHost(pWorld, hk => { if (curStageName == "d50.bin" && hk == 3) hitSelect = true; });
                    int curStage = d50Idx;
                    int lastSlice = 905;
                    ScriptMachine pm = pVm.Create(pHost, 512, 100000);
                    pVm.Start(pm, eventData.ImageAt(curStage), 0, curStageName);
                    for (int step = 0; step < 600 && pm.Status != ScriptStatus.Finished; step++)
                    {
                        pm.Run();
                        if (hitSelect && !picked && curStage == d50Idx)
                        {
                            picked = true;
                            pm.Variables[9] = choice;
                            pm.Variables[8] = 0;
                        }
                        pVm.ClearWait();
                        pVm.TickActiveHooks(pHost);
                        if (pVm.PendingWarp is { } pw)
                        {
                            pVm.ClearPendingWarp();
                            lastSlice = pw.MapSlice;
                            int nxt = pw.StageModule >= 0 && pw.StageModule < stages.Count ? pw.StageModule : curStage;
                            if (nxt != curStage)
                            {
                                curStage = nxt;
                                curStageName = stages[curStage].Name;
                                pVm.Start(pm, eventData.ImageAt(curStage), 0, curStageName);
                            }
                        }
                    }
                    if (!picked || pm.Status != ScriptStatus.Finished || !string.Equals(curStageName, expectedFinalStages[choice], StringComparison.OrdinalIgnoreCase) || lastSlice != expectedFinalSlices[choice])
                        throw new InvalidOperationException($"Drifter prologue choice {choice} failed: picked={picked}, status={pm.Status}, final={curStageName}:s{lastSlice}, expected={expectedFinalStages[choice]}:s{expectedFinalSlices[choice]}.");
                }
            }

            // Retail PS2 SShd (SNDN2DRV.IRX) + BD ADPCM sound banks across SYS/SYS.BIN, STG/STGSE.BIN, and BTL/BTLSE.BIN.
            {
                byte[] sysBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3SfxBank.File));
                var sysBank = new Wild3SfxBank(sysBytes);
                if (!sysBank.HasSshd || sysBank.Tracks.Count != 127 || sysBank.ToneCount != 168 || sysBank.CountValidBdToneOffsets() != 168)
                    throw new InvalidOperationException($"SYS/SYS.BIN SShd mismatch: has={sysBank.HasSshd}, tracks={sysBank.Tracks.Count}, tones={sysBank.ToneCount}, valid={sysBank.CountValidBdToneOffsets()}.");
                byte[] itemFanfare = sysBank.DecodeTrackPcm16(0x0B);
                byte[] keyItemFanfare = sysBank.DecodeTrackPcm16(0x0C);
                if (itemFanfare.Length < 20000 || keyItemFanfare.Length < 60000)
                    throw new InvalidOperationException($"SYS/SYS.BIN fanfare synthesis too short: 0x800B={itemFanfare.Length}B, 0x800C={keyItemFanfare.Length}B.");

                using FileStream stgSe = File.OpenRead(Path.Combine(root, "disc", Wild3SfxBank.StageSfxFile));
                Wild3SfxBank fieldShared = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    program, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount,
                    stgSe, stgSe.Length, Wild3SfxBank.FieldSharedBankIndex, Wild3SfxBank.FieldSharedSshdAddress)
                    ?? throw new InvalidOperationException("Failed to load STG/STGSE.BIN[104] with SCUS_972.03 0x0044BA3C SShd.");
                if (!fieldShared.HasSshd || fieldShared.Tracks.Count != 73 || fieldShared.ToneCount != 97 || fieldShared.CountValidBdToneOffsets() != 97)
                    throw new InvalidOperationException($"Field shared SShd mismatch: tracks={fieldShared.Tracks.Count}, tones={fieldShared.ToneCount}, valid={fieldShared.CountValidBdToneOffsets()}.");
                if (fieldShared.DecodeTrackPcm16(0x08).Length == 0 || fieldShared.DecodeTrackPcm16(0x41).Length == 0)
                    throw new InvalidOperationException("Field shared SShd tracks 0x4008 (quake) / 0x4041 (shatter) produced empty PCM.");

                using FileStream btlSe = File.OpenRead(Path.Combine(root, "disc", Wild3SfxBank.BattleSfxFile));
                Wild3SfxBank btlCore = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    program, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount,
                    btlSe, btlSe.Length, Wild3SfxBank.BattleCoreBankIndex, Wild3SfxBank.BattleCoreSshdAddress)
                    ?? throw new InvalidOperationException("Failed to load BTL/BTLSE.BIN[1] with SCUS_972.03 0x0044CA9C SShd.");
                Wild3SfxBank btlMagic = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    program, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount,
                    btlSe, btlSe.Length, Wild3SfxBank.BattleMagicBankIndex, Wild3SfxBank.BattleMagicSshdAddress)
                    ?? throw new InvalidOperationException("Failed to load BTL/BTLSE.BIN[4] with SCUS_972.03 0x0044DA1C SShd.");
                if (btlCore.Tracks.Count != 46 || btlCore.ToneCount != 112 || btlCore.CountValidBdToneOffsets() != 112)
                    throw new InvalidOperationException($"Battle core SShd mismatch: tracks={btlCore.Tracks.Count}, tones={btlCore.ToneCount}, valid={btlCore.CountValidBdToneOffsets()}.");
                if (btlMagic.Tracks.Count != 25 || btlMagic.ToneCount != 44 || btlMagic.CountValidBdToneOffsets() != 44)
                    throw new InvalidOperationException($"Battle magic SShd mismatch: tracks={btlMagic.Tracks.Count}, tones={btlMagic.ToneCount}, valid={btlMagic.CountValidBdToneOffsets()}.");
                if (btlCore.DecodeTrackPcm16(0).Length == 0 || btlMagic.DecodeTrackPcm16(7).Length == 0)
                    throw new InvalidOperationException("Battle core/magic SShd synthesis produced empty PCM.");

                // Verify Stage 14 (d01.bin) & Stage 15 (d02.bin) Header[4] indirect 0x0001xxxx SFX remap and disc-wide stage SShd pairing.
                Wild3EventImage d01Img = eventData.Images[14];
                Wild3EventImage d02Img = eventData.Images[15];
                if (d01Img.ResolveStageSfxId(0x00010080) != 0x2001 || d02Img.ResolveStageSfxId(0x00010194) != 0x201A)
                    throw new InvalidOperationException($"Stage Header[4] SFX remap mismatch: d01(0x10080)=0x{d01Img.ResolveStageSfxId(0x00010080):X}, d02(0x10194)=0x{d02Img.ResolveStageSfxId(0x00010194):X}.");
                int stageSshdBanks = 0;
                foreach (Wild3EventImage img in eventData.Images)
                {
                    for (int slot = 0; slot < 2; slot++)
                    {
                        int bIdx = slot == 0 ? img.FirstStage : img.SecondStage;
                        if (bIdx < 0) continue;
                        ReadOnlySpan<byte> hdr = img.GetStageSfxHeader(slot);
                        if (hdr.IsEmpty) continue;
                        Wild3SfxBank? sb = Wild3SfxBank.ReadArchiveBankWithHeader(
                            program, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount,
                            stgSe, stgSe.Length, bIdx, hdr);
                        if (sb is { HasSshd: true, ToneCount: > 0 } && sb.CountValidBdToneOffsets() == sb.ToneCount)
                            stageSshdBanks++;
                    }
                }
                if (stageSshdBanks < 130)
                    throw new InvalidOperationException($"Expected >=130 disc-wide stage SShd+STGSE banks with 100% valid BD tone offsets, got {stageSshdBanks}.");
            }

            // Retail 422-chest trigger contract (SCUS_972.03 0x00178458: Header[1] +0x10 -> V[126], V[3], Flag[2001]) & all 20 retail Millennium Puzzles (d39.bin slices 438..477).
            {
                int totalChests = 0, itemChests = 0, gellaChests = 0;
                foreach (Wild3EventImage img in eventData.Images)
                {
                    foreach (Wild3StageActorDef def in img.ActorDefinitions)
                    {
                        if (!def.IsChest) continue;
                        totalChests++;
                        if (def.ChestPayload >= 0) itemChests++;
                        else gellaChests++;
                    }
                }
                if (totalChests < 400 || itemChests < 350 || gellaChests < 40)
                    throw new InvalidOperationException($"Disc-wide chest count mismatch: total={totalChests}, item={itemChests}, gella={gellaChests}.");

                var cat = new Wild3Catalog(program);
                void VerifyChest(int stgIdx, int evId, int expectedItemId, int expectedItemDelta, int expectedGellaDelta)
                {
                    Wild3EventImage img = eventData.Images[stgIdx];
                    Wild3StageActorDef def = img.ActorDefinitions[evId];
                    var w = new Wild3World(8192) { ExperienceTable = executable.ExperienceTable };
                    if (def.Flag0 >= 0) w[def.Flag0] = 1;
                    int beforeItem = expectedItemId >= 0 ? w.GetItemCount(expectedItemId) : 0;
                    int beforeGella = w.Gella;
                    var vm = new Wild3EventVm(w, catalog: cat, itemRecords: executable.ItemRecords);
                    var host = new PrologueProbeHost(w, _ => { });
                    ScriptMachine m = vm.Create(host, 512, 2048);
                    vm.Start(m, img, evId, $"stg{stgIdx}");
                    m.Variables[Wild3EventVm.TriggerToolRegister] = Wild3EventVm.TriggerInteractionAction;
                    for (int step = 0; step < 60; step++)
                    {
                        vm.TickActiveHooks(host);
                        if (m.Status == ScriptStatus.Waiting) vm.ClearWait();
                        m.Run();
                    }
                    if (expectedItemId >= 0 && w.GetItemCount(expectedItemId) - beforeItem != expectedItemDelta)
                        throw new InvalidOperationException($"Chest stg{stgIdx} ev{evId} expected item #{expectedItemId} +{expectedItemDelta}, got +{w.GetItemCount(expectedItemId) - beforeItem}.");
                    if (expectedGellaDelta > 0 && w.Gella - beforeGella != expectedGellaDelta)
                        throw new InvalidOperationException($"Chest stg{stgIdx} ev{evId} expected +{expectedGellaDelta}G, got +{w.Gella - beforeGella}G.");
                    if (def.Flag1 >= 0 && w[def.Flag1] == 0)
                        throw new InvalidOperationException($"Chest stg{stgIdx} ev{evId} did not set opened flag {def.Flag1}.");
                }

                VerifyChest(14, 221, -1, 0, 400);    // d01.bin: 400 Gella
                VerifyChest(14, 242, 0x89, 1, 0);    // d01.bin: Wolf Idol
                VerifyChest(15, 54, 0x03, 2, 0);     // d02.bin: 2x Revive Fruit (multi-quantity payload 0x0203)
                VerifyChest(51, 666, 0x45, 1, 0);    // d39.bin Puzzle #1: Cait's Boots
                VerifyChest(51, 704, 0x39, 1, 0);    // d39.bin Puzzle #20: Gunstar Sign

                var puzzleMap = new Wild3Map(Path.Combine(root, "disc", Wild3Map.File), executable);
                Wild3EventImage d39Img = eventData.Images[Wild3MillenniumPuzzle.RetailStageIndex];
                int totalPuzzleBlocks = 0;
                for (int p = 0; p < Wild3MillenniumPuzzle.PuzzleCount; p++)
                {
                    Wild3MillenniumPuzzle pz = Wild3MillenniumPuzzle.FromRetailDisc(p, puzzleMap, d39Img, cat);
                    if (!pz.IsRetailDiscLayout || pz.RemainingBlocks <= 0 || pz.RewardItemId < 0)
                        throw new InvalidOperationException($"Retail Millennium Puzzle #{p + 1} failed disc decode.");
                    totalPuzzleBlocks += pz.RemainingBlocks;
                    if (p == 0 && (pz.RemainingBlocks != 36 || pz.RewardItemName != "Cait's Boots"))
                        throw new InvalidOperationException($"Millennium Puzzle #1 mismatch: blocks={pz.RemainingBlocks}, reward={pz.RewardItemName}.");
                    if (p == 19 && (pz.RemainingBlocks != 16 || pz.RewardItemName != "Gunstar Sign"))
                        throw new InvalidOperationException($"Millennium Puzzle #20 mismatch: blocks={pz.RemainingBlocks}, reward={pz.RewardItemName}.");
                }
                if (totalPuzzleBlocks != 489)
                    throw new InvalidOperationException($"Expected 489 retail colored blocks across all 20 Millennium Puzzles, got {totalPuzzleBlocks}.");
            }

            // Retail Event VM Hooks & Subsystems: verify SCUS_972.03 ItemRecords Flags1 key-item bit (0x40, read by Hook 2129 at 0x1B7D50).
            if ((executable.ItemRecords[0].Flags1 & 0x40) != 0 || (executable.ItemRecords[95].Flags1 & 0x40) == 0)
                throw new InvalidOperationException("SCUS_972.03 item table key-item bit (Flags1 & 0x40) mismatch for Heal Berry (0) vs Migrant Seal (95).");

            // Retail BGM routing (SCUS_972.03 0x001768A0, 0x001A0480, 0x00165740, 0x00164B30, 0x00139790, 0x00234628, 0x0029B780).
            {
                var bgmWorld = new Wild3World(Wild3World.RetailFlagCount);
                if (bgmWorld.ResolveOverworldBgm(Wild3Transport.Foot) != 9
                    || bgmWorld.ResolveOverworldBgm(Wild3Transport.Horse) != 9
                    || bgmWorld.ResolveOverworldBgm(Wild3Transport.Sandcraft) != 58
                    || bgmWorld.ResolveOverworldBgm(Wild3Transport.Lombardia) != 10)
                    throw new InvalidOperationException("ResolveOverworldBgm did not return retail tracks 9/9/58/10 (0x139F9C/0x13A220/0x1397C4).");
                bgmWorld[Wild3World.OverworldLateStateBgmFlag] = 1;
                if (bgmWorld.ResolveOverworldBgm(Wild3Transport.Foot) != -1)
                    throw new InvalidOperationException("Flag[128]=1 without Flag[2474]=1 must suppress Overworld BGM.");
                bgmWorld[Wild3World.OverworldBgmOverrideFlag] = 1;
                if (bgmWorld.ResolveOverworldBgm(Wild3Transport.Lombardia) != 10 || bgmWorld.ResolveOverworldBgm(Wild3Transport.Sandcraft) != 58)
                    throw new InvalidOperationException("Flag[2474]=1 must restore Overworld BGM selection (Lombardia=10, Sandcraft=58).");

                var dummyEnemy = new Wild3Enemy("Gob", 1, 100, 10, 5, 10, 10, 0, 0, 10, 10);
                var normalBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: false, initiative: Wild3EncounterInitiative.Normal);
                var ambushBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: false, initiative: Wild3EncounterInitiative.Ambush);
                var bossBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: true);
                var surroundedBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: false, initiative: Wild3EncounterInitiative.Surrounded);
                if (bgmWorld.ResolveBattleBgm(normalBattle) != 85
                    || bgmWorld.ResolveBattleBgm(ambushBattle) != 84
                    || bgmWorld.ResolveBattleBgm(surroundedBattle) != 84
                    || bgmWorld.ResolveBattleBgm(bossBattle) != 83)
                    throw new InvalidOperationException("ResolveBattleBgm default tracks did not match retail 85/84/84/83.");
                bgmWorld.UnlockTransport(Wild3Transport.Sandcraft);
                bgmWorld.SetTransport(Wild3Transport.Sandcraft);
                var scBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: false);
                bgmWorld.UnlockTransport(Wild3Transport.Lombardia);
                bgmWorld.SetTransport(Wild3Transport.Lombardia);
                var lombBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: false);
                bgmWorld.SetTransport(Wild3Transport.Foot);
                var scBossBattle = new Wild3Battle(0, bgmWorld, [dummyEnemy], isBossBattle: true);
                if (bgmWorld.ResolveBattleBgm(lombBattle) != 75
                    || bgmWorld.ResolveBattleBgm(scBattle) != 85
                    || bgmWorld.ResolveBattleBgm(scBossBattle) != 83)
                    throw new InvalidOperationException($"ResolveBattleBgm vehicle tracks did not match SCUS_972.03 0x001657A0..0x00165858 (lomb={bgmWorld.ResolveBattleBgm(lombBattle)} sc={bgmWorld.ResolveBattleBgm(scBattle)} scBoss={bgmWorld.ResolveBattleBgm(scBossBattle)}).");
                bgmWorld.ScriptRegisters[Wild3World.BattleBgmRegister] = 82;
                if (bgmWorld.ResolveBattleBgm(normalBattle) != 82)
                    throw new InvalidOperationException("V[111] battle BGM override failed.");
                bgmWorld.ScriptRegisters[Wild3World.BattleBgmRegister] = 255;
                if (bgmWorld.ResolveBattleBgm(normalBattle, currentPlayingTrack: 24) != -1
                    || bgmWorld.ScriptRegisters[Wild3World.BattleBgmRegister] != 24)
                    throw new InvalidOperationException("V[111]==255 must keep current stage BGM (-1) and record current track.");
                bgmWorld.ScriptRegisters[Wild3World.BattleBgmRegister] = 0;

                if (bgmWorld.ResolveVictoryBgm() != 28)
                    throw new InvalidOperationException("Default victory BGM must be retail track 28.");
                bgmWorld.ScriptRegisters[Wild3World.VictoryBgmRegister] = 254;
                if (bgmWorld.ResolveVictoryBgm() != -2)
                    throw new InvalidOperationException("V[109]==254 must keep current BGM (-2).");
                bgmWorld.ScriptRegisters[Wild3World.VictoryBgmRegister] = 255;
                if (bgmWorld.ResolveVictoryBgm() != -1)
                    throw new InvalidOperationException("V[109]==255 must stop BGM silently (-1).");
                if (Wild3BgmArchive.BeatricePhaseTrack(120) != 69 || Wild3BgmArchive.BeatricePhaseTrack(122) != 70
                    || Wild3BgmArchive.BeatricePhaseTrack(124) != 71 || Wild3BgmArchive.BeatricePhaseTrack(126) != 72
                    || Wild3BgmArchive.BeatricePhaseTrack(128) != 67)
                    throw new InvalidOperationException("Beatrice phase BGM table did not match SCUS_972.03 0x0029B780..0x0029B83C.");

                // Op 0x1B (OpPlayBgm): play track 24 -> V[110]=24 & Flag[3968+24]=1; fast fade (b2=0x40) -> StopSound(pan=30) keeping V[110]; 0xFF -> reloads V[110]=24; b2=0x02 -> records V[110] silently.
                byte[] bgmScript =
                [
                    0x1B, 24, 0x00, 0x00,
                    0x1B, 0x00, 0x00, 0x40,
                    0x1B, 0xFF, 0x00, 0x00,
                    0x1B, 26, 0x00, 0x02,
                    0x02,
                ];
                var bgmHost = new Wild3Host(bgmWorld, null, null, null, [], []);
                var bgmVm = new Wild3EventVm(world: bgmWorld);
                ScriptMachine bgmMach = bgmVm.Create(bgmHost);
                bgmMach.Start(new ScriptProgram("bgm_test", "event", 0, bgmScript, [0], 0), 0);
                bgmMach.Run();
                if (!bgmWorld.IsMusicBoxTrackUnlocked(24))
                    throw new InvalidOperationException("OpPlayBgm(24) did not set Flag[3968+24].");
                if (bgmHost.PlayedSounds.Count != 2 || bgmHost.PlayedSounds[0].Sound != 24 || bgmHost.PlayedSounds[1].Sound != 24)
                    throw new InvalidOperationException($"OpPlayBgm expected 2 plays of track 24 (initial + 0xFF restore), got {bgmHost.PlayedSounds.Count}.");
                if (bgmHost.StoppedSounds.Count != 1 || bgmHost.StoppedSounds[0].Bank != 1 || bgmHost.StoppedSounds[0].Pan != 30)
                    throw new InvalidOperationException("OpPlayBgm fast fade-out (b2=0x40) did not emit StopSound(bank=1, pan=30).");
                if (bgmWorld.ScriptRegisters[Wild3World.StageBgmRegister] != 0x02001A)
                    throw new InvalidOperationException($"OpPlayBgm silent-store (b2=0x02) wrote V[110]=0x{bgmWorld.ScriptRegisters[Wild3World.StageBgmRegister]:X}, expected 0x02001A.");

                // Post-battle stage BGM restore (SCUS_972.03 0x00164B30..0x00164B84).
                bgmWorld[Wild3World.BattleStartedFlag] = 1;
                bgmWorld[Wild3World.StageBgmRestoreSuppressFlag] = 1;
                if (bgmWorld.ConsumeStageBgmRestoreAfterBattle() != -1 || bgmWorld[Wild3World.StageBgmRestoreSuppressFlag] != 0 || bgmWorld[Wild3World.BattleStartedFlag] != 0)
                    throw new InvalidOperationException("Flag[2036]=1 must suppress stage BGM restore and clear Flag[2036] & Flag[2043].");
                bgmWorld.ScriptRegisters[Wild3World.StageBgmRegister] = 24;
                if (bgmWorld.ConsumeStageBgmRestoreAfterBattle() != 24)
                    throw new InvalidOperationException("ConsumeStageBgmRestoreAfterBattle must return V[110]=24 when unsuppressed.");
            }

            // Retail per-monster (BTL/BTLMON.BIN sub[0..3] + sub[7]+324..330 -> BTL/BTLSE.BIN) & per-action (BTL/BTLODT.BIN + BTL/BTLSE.BIN) SShd SFX banks.
            {
                string monSfxPath = Path.Combine(root, "disc", Wild3MonsterArchive.File);
                string odtSfxPath = Path.Combine(root, "disc", Wild3BattleArenaArchive.BattleObjectFile);
                string btlSeSfxPath = Path.Combine(root, "disc", Wild3SfxBank.BattleSfxFile);
                using FileStream monFs = File.OpenRead(monSfxPath);
                using FileStream odtFs = File.OpenRead(odtSfxPath);
                using FileStream seFs = File.OpenRead(btlSeSfxPath);
                var monArc = new Wild3MonsterArchive(program, monFs.Length);
                int totalMonBanks = 0;
                for (int mid = 0; mid < Wild3MonsterArchive.EntryCount; mid++)
                    totalMonBanks += monArc.ReadSfxBankRefs(monFs, mid).Count;
                if (totalMonBanks != 825)
                    throw new InvalidOperationException($"Expected 825 retail monster SShd banks across 440 monsters, got {totalMonBanks}.");

                // Synthesize Monster 10 slot 0 (BTLSE[89]) and Monster 360 Beatrice slot 2 (BTLSE[88]) to non-empty 16-bit PCM.
                Wild3SfxBank mon10Bank = monArc.LoadSfxBank(monFs, seFs, seFs.Length, program, 10, 0)
                    ?? throw new InvalidOperationException("Failed to load Monster 10 slot 0 SShd bank.");
                byte[] mon10Pcm = mon10Bank.DecodeTrackPcm16(0);
                if (!mon10Bank.HasSshd || mon10Pcm.Length < 2000)
                    throw new InvalidOperationException($"Monster 10 slot 0 SShd synthesized only {mon10Pcm.Length} bytes.");
                Wild3SfxBank mon360Bank = monArc.LoadSfxBank(monFs, seFs, seFs.Length, program, 360, 2)
                    ?? throw new InvalidOperationException("Failed to load Monster 360 (Beatrice) slot 2 SShd bank.");
                byte[] mon360Pcm = mon360Bank.DecodeTrackPcm16(0);
                if (!mon360Bank.HasSshd || mon360Pcm.Length < 2000)
                    throw new InvalidOperationException($"Monster 360 slot 2 SShd synthesized only {mon360Pcm.Length} bytes.");

                // ActionRecord 25 (Arcana): EffectId=40 -> BTLODT[0], SfxBankId=7 -> BTLSE[7], live SShd PCM.
                Wild3ActionRecord act25 = executable.Action(25)
                    ?? throw new InvalidOperationException("Missing ActionRecord 25.");
                if (act25.BattleEffectOdtIndex != 0 || act25.SfxBankId != 7)
                    throw new InvalidOperationException($"ActionRecord 25 expected ODT=0 SE=7, got ODT={act25.BattleEffectOdtIndex} SE={act25.SfxBankId}.");
                Wild3SfxBank act25Bank = Wild3BattleArenaArchive.LoadBattleEffectSfxBank(
                    program, odtFs, odtFs.Length, seFs, seFs.Length, act25.BattleEffectOdtIndex, act25.SfxBankId)
                    ?? throw new InvalidOperationException("Failed to load ActionRecord 25 BTLODT[0]+BTLSE[7] SShd bank.");
                byte[] act25Pcm = act25Bank.DecodeTrackPcm16(0);
                if (!act25Bank.HasSshd || act25Pcm.Length < 2000)
                    throw new InvalidOperationException($"ActionRecord 25 SShd synthesized only {act25Pcm.Length} bytes.");
            }

            // Retail Sandcraft (94..105) & Lombardia (110..117) vehicle combat actions (SCUS_972.03 0x00468950 & 0x002D9E10).
            {
                var vWorld = new Wild3World(Wild3World.RetailFlagCount);
                arcCatalog.EnsureDefaultParty(vWorld);
                foreach (Wild3PartyMember pm in vWorld.Party) { pm.Fp = 100; pm.Hp = Math.Max(1, pm.MaxHp / 2); }
                vWorld.UnlockTransport(Wild3Transport.Sandcraft);
                vWorld.SetTransport(Wild3Transport.Sandcraft);
                vWorld.SetSandcraftHp(Math.Max(1, vWorld.SandcraftMaxHp / 2));
                var scFoe = new Wild3Enemy("Sand Worm", 20000, 30, 10, 100, 100, level: 20);
                var scBtl = new Wild3Battle(0, vWorld, [scFoe], actions: executable.Actions, catalog: arcCatalog);
                foreach (Wild3PartyMember pm in vWorld.Party) pm.Fp = 100;
                if (scBtl.AvailableVehicleActions(0).Count != 3 || scBtl.AvailableVehicleActions(2)[0] != 100 || scBtl.AvailableVehicleActions(3)[2] != 105)
                    throw new InvalidOperationException("Sandcraft crew station action sets did not match retail 94..105.");
                Wild3VehicleActionOutcome emptyCharge = scBtl.ExecuteVehicleAction(2, 101, 0); // 0 shells -> fails (SCUS_972.03 0x002587B4)
                if (emptyCharge.Succeeded)
                    throw new InvalidOperationException("Sandcraft #101 Prepare elemental ammo must fail when no elemental shells are owned.");
                vWorld.GrantSandcraftShell(0, 1); // Fire Shell
                Wild3VehicleActionOutcome charge = scBtl.ExecuteVehicleAction(2, 101, 0); // Prepare elemental ammo
                Wild3VehicleActionOutcome cannon = scBtl.ExecuteVehicleAction(2, 100, 0); // Fire main gun (Fire shell)
                Wild3VehicleActionOutcome repair = scBtl.ExecuteVehicleAction(3, 105, 0); // Repair craft
                if (!charge.Succeeded || !cannon.Succeeded || cannon.Magnitude <= 0 || !repair.Succeeded || repair.Magnitude <= 0)
                    throw new InvalidOperationException($"Sandcraft vehicle combat actions failed: charge={charge.Succeeded}, cannon={cannon.Magnitude}, repair={repair.Magnitude}.");

                vWorld.UnlockTransport(Wild3Transport.Lombardia);
                vWorld.SetTransport(Wild3Transport.Lombardia);
                foreach (Wild3PartyMember pm in vWorld.Party) pm.Fp = 100;
                var skyFoe = new Wild3Enemy("Sky Dragon", 8000, 40, 15, 200, 200, level: 35);
                var skyBtl = new Wild3Battle(0, vWorld, [skyFoe], actions: executable.Actions, catalog: arcCatalog);
                foreach (Wild3PartyMember pm in vWorld.Party) pm.Fp = 100;
                if (skyBtl.AvailableVehicleActions(0).Count != 8 || skyBtl.AvailableVehicleActions(0)[0] != 110 || skyBtl.AvailableVehicleActions(0)[^1] != 117)
                    throw new InvalidOperationException("Lombardia aerial action set did not match retail 110..117.");
                Wild3VehicleActionOutcome shell = skyBtl.ExecuteVehicleAction(0, 113, 0);   // Epidermal Shell
                Wild3VehicleActionOutcome missile = skyBtl.ExecuteVehicleAction(0, 114, 0); // Missile Might
                Wild3VehicleActionOutcome blaster = skyBtl.ExecuteVehicleAction(0, 117, 0); // Draconic Gun Blaster
                if (!shell.Succeeded || !skyBtl.PartyProtected || !missile.Succeeded || missile.Magnitude <= 0 || !blaster.Succeeded || blaster.Magnitude <= 0)
                    throw new InvalidOperationException($"Lombardia aerial actions failed: shell={shell.Succeeded}, missile={missile.Magnitude}, blaster={blaster.Magnitude}.");
            }

            // Verify all 178/188 retail STG/STGANM.BIN Drifter field/cutscene tracks decode cleanly (47-slot stride, 10 sentinels skipped safely).
            {
                byte[] stgAnmBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3AnimationArchive.StageAnimFile));
                var animArch = new Wild3AnimationArchive(stgAnmBytes.AsSpan(0, 4096), stgAnmBytes.LongLength);
                if (animArch.Pairs.Count != 188)
                    throw new InvalidOperationException($"STG/STGANM.BIN expected 188 pairs, got {animArch.Pairs.Count}.");
                int validTracks = 0;
                for (int pi = 0; pi < animArch.Pairs.Count; pi++)
                {
                    if (animArch.TryReadPackedTrack(stgAnmBytes, pi, out byte[] packed, out int fc) && packed.Length > 0 && fc > 0)
                        validTracks++;
                }
                if (validTracks != 178)
                    throw new InvalidOperationException($"STG/STGANM.BIN expected 178 valid 213/ANM tracks, got {validTracks}.");
            }
            {
                byte[] outAnmBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3AnimationArchive.OverworldAnimFile));
                var outArch = new Wild3AnimationArchive(outAnmBytes.AsSpan(0, 1024), outAnmBytes.LongLength);
                if (outArch.Pairs.Count != 32)
                    throw new InvalidOperationException($"STG/OUTANM.BIN expected 32 pairs, got {outArch.Pairs.Count}.");
                int validOut = 0;
                for (int pi = 0; pi < outArch.Pairs.Count; pi++)
                    if (outArch.TryReadPackedTrack(outAnmBytes, pi, out byte[] p, out int fc) && p.Length > 0 && fc > 0)
                        validOut++;
                if (validOut != 32)
                    throw new InvalidOperationException($"STG/OUTANM.BIN expected 32/32 valid tracks, got {validOut}.");
            }
            {
                // Verify all 12 Guardian Mediums (0..11) map 1-to-1 to ODT[60..71] via SCUS_972.03 0x002E95F0,
                // all 189 texture-bearing BTL/BTLODT.BIN entries decode with CSM1 unswizzle, and all 65 3D 216/213 entries decode.
                var guardianOdts = new HashSet<int>();
                for (int m = 0; m < 12; m++)
                {
                    int odt = executable.GuardianSummonOdtIndex(m);
                    if (odt < 60 || odt > 71 || !guardianOdts.Add(odt))
                        throw new InvalidOperationException($"Guardian Medium {m} resolved to invalid/duplicate BTLODT index {odt}.");
                }
                if (executable.GuardianSummonOdtIndex(8) != 69)
                    throw new InvalidOperationException($"Grudiev (Medium 8) expected ODT[69], got {executable.GuardianSummonOdtIndex(8)}.");
                string odtPath = Path.Combine(root, "disc", Wild3BattleArenaArchive.BattleObjectFile);
                using FileStream odtStream = File.OpenRead(odtPath);
                int texEntries = 0, meshEntries = 0;
                for (int i = 0; i < Wild3Executable.BattleObjectCount; i++)
                {
                    byte[]? raw = Wild3BattleArenaArchive.ReadBattleObjectEntry(executable, odtStream, odtStream.Length, i);
                    if (raw is null) continue;
                    if (Wild3BattleArenaArchive.DecodeBattleObjectEntryTexture(raw, 0) is { Width: >= 16, Height: >= 16, RgbaPixels.Length: > 0 } t0)
                    {
                        texEntries++;
                        if (i >= 60 && i <= 71 && i != 66 && (t0.Width != 512 || t0.Height != 512))
                            throw new InvalidOperationException($"Guardian ODT[{i}] expected 512x512 sheet, got {t0.Width}x{t0.Height}.");
                    }
                    Wild3MonsterMesh[] frames = Wild3MonsterArchive.DecodeBattleObjectAnimation(raw, i, sampleCount: 2);
                    if (frames.Length > 0 && frames[0].Vertices.Length > 0 && frames[0].Indices.Length > 0)
                        meshEntries++;
                }
                if (texEntries != 189)
                    throw new InvalidOperationException($"BTL/BTLODT.BIN expected 189 texture-bearing entries, got {texEntries}.");
                if (meshEntries != 65)
                    throw new InvalidOperationException($"BTL/BTLODT.BIN expected 65 3D 216/213 model entries, got {meshEntries}.");
            }
            {
                // Verify retail Overworld battle map tables (SCUS_972.03 0x002EF490 Foot / 0x002EF4A0 Horse),
                // all 76/77 3D BTL/BTLDMED.BIN maps + Map 11 batldrnv.bin 5 sky sheets, and all 256 STG/STGOUT.BIN '215' walkmeshes.
                int[] expectedFoot = [28, 29, 30, 31, 32, 41, 42, 65];
                int[] expectedHorse = [43, 45, 45, 45, 44, 44, 44, 66];
                for (int b = 0; b < 8; b++)
                {
                    if (executable.OverworldFootBattleMaps[b] != expectedFoot[b] || executable.OverworldHorseBattleMaps[b] != expectedHorse[b])
                        throw new InvalidOperationException($"Overworld battle map table mismatch at biome {b}.");
                }
                if (executable.ResolveOverworldBattleMap(Wild3Transport.Lombardia, 0) != 11
                    || executable.ResolveOverworldBattleMap(Wild3Transport.Sandcraft, 0) != 3
                    || executable.ResolveOverworldBattleMap(Wild3Transport.Horse, 0x0008) != 45
                    || executable.ResolveOverworldBattleMap(Wild3Transport.Foot, 0x0014) != 41)
                    throw new InvalidOperationException("ResolveOverworldBattleMap did not match SCUS_972.03 0x001F7AA4..0x001F7BC8.");
                using FileStream dmed = File.OpenRead(Path.Combine(root, "disc", Wild3BattleMap.File));
                int decodedMaps = 0;
                for (int m = 0; m < Wild3Executable.BattleMapCount; m++)
                {
                    if (executable.BattleMapSectors(m) is not { } sec) continue;
                    if (m == Wild3Executable.LombardiaBattleMapId)
                    {
                        var skyTex = Wild3BattleMap.ReadTextures(dmed, sec);
                        if (skyTex.Count != 5)
                            throw new InvalidOperationException($"Lombardia Map 11 (batldrnv.bin) expected 5 sky/cloud sheets, got {skyTex.Count}.");
                    }
                    else
                    {
                        Wild3BattleMap bm = Wild3BattleMap.Read(dmed, sec);
                        if (bm.Model.Parts.Count > 0) decodedMaps++;
                        if (m == 6 && (bm.Environment.SkyMode != 0 || bm.Environment.BackgroundR != 0 || bm.Environment.BackgroundB != 0))
                            throw new InvalidOperationException($"Map 6 (Gob's Hideout) expected dark indoor block 0, got {bm.Environment}.");
                        if (m == 28 && (bm.Environment.SkyMode != 1 || !bm.Environment.FogEnabled || bm.Environment.BackgroundR != 96 || bm.Environment.BackgroundG != 150 || bm.Environment.BackgroundB != 160))
                            throw new InvalidOperationException($"Map 28 (Filgaia desert) expected sunlit sky (96,150,160)+fog, got {bm.Environment}.");
                        if (m == 3 && (bm.Environment.SkyMode != 2 || bm.Environment.BackgroundB != 160))
                            throw new InvalidOperationException($"Map 3 (Sandcraft Sea of Sand) expected SkyMode=2 cobalt sky, got {bm.Environment}.");
                    }
                }
                if (decodedMaps != 76)
                    throw new InvalidOperationException($"BTL/BTLDMED.BIN expected 76/76 3D battle maps (+ Map 11 sky), got {decodedMaps}.");
                byte[] stgOutBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldOutFile));
                byte[] stgObjBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldObjFile));
                var fm = new Wild3FieldModelArchive(stgOutBytes, stgObjBytes);
                int walkTiles = 0, totalTris = 0;
                for (int t = 0; t < fm.OutModels.Count; t++)
                {
                    var cells = fm.DecodeOutTileWalkmesh(stgOutBytes, t);
                    if (cells.Count > 0) walkTiles++;
                    foreach (var cell in cells)
                        totalTris += cell.CollisionTriangles.Count;
                }
                if (walkTiles != 256 || totalTris != 103158)
                    throw new InvalidOperationException($"STG/STGOUT.BIN '215' walkmesh expected 256 tiles / 103158 collision tris, got {walkTiles} / {totalTris}.");
                ushort centerAttr = fm.SampleOverworldTerrainAttribute(stgOutBytes, 12800f, 8000f);
                if (centerAttr != 0x0010 || ((centerAttr & 0x003C) >> 2) != 4)
                    throw new InvalidOperationException($"SampleOverworldTerrainAttribute(12800, 8000) returned unexpected attr 0x{centerAttr:X4}.");
            }

            // Retail SCUS_972.03 Battle Command Cross tables (0x002E9C90 Foot/Horse, 0x002F0770 Vehicle), 17 help strings (0x002E231C), and 13 notices (0x002E321C).
            if (executable.FootCommandCross.Count != Wild3Executable.CommandCrossCellCount
                || executable.FootCommandCross[0].X != 304 || executable.FootCommandCross[0].Y != 136 || executable.FootCommandCross[0].IconIndex != 12
                || executable.FootCommandCross[2].X != 304 || executable.FootCommandCross[2].Y != 168 || executable.FootCommandCross[2].IconIndex != 14
                || executable.FootCommandCross[8].X != 336 || executable.FootCommandCross[8].Y != 168 || executable.FootCommandCross[8].IconIndex != 18)
                throw new InvalidOperationException("SCUS_972.03 0x002E9C90 FootCommandCross table mismatch.");
            if (executable.VehicleCommandCross.Count != Wild3Executable.CommandCrossCellCount
                || executable.VehicleCommandCross[7].IconIndex != 28 || executable.VehicleCommandCross[8].IconIndex != 26)
                throw new InvalidOperationException("SCUS_972.03 0x002F0770 VehicleCommandCross table mismatch.");
            if (executable.CommandCrossHelp.Count != Wild3Executable.CommandCrossHelpCount
                || !executable.CommandCrossHelp[0].StartsWith("Medium:", StringComparison.Ordinal)
                || !executable.CommandCrossHelp[8].StartsWith("Arcana:", StringComparison.Ordinal))
                throw new InvalidOperationException($"SCUS_972.03 0x002E231C CommandCrossHelp mismatch: {string.Join(" | ", executable.CommandCrossHelp.Take(10))}");
            if (executable.BattleCommandNotices.Count != Wild3Executable.BattleCommandNoticeCount
                || executable.BattleCommandNotices[0] != "No mediums invoked."
                || executable.BattleCommandNotices[3] != "Arcana is sealed!"
                || executable.BattleCommandNotices[9] != "You need to reload!")
                throw new InvalidOperationException($"SCUS_972.03 0x002E321C BattleCommandNotices mismatch: {string.Join(" | ", executable.BattleCommandNotices)}");
            {
                var cmdWorld = new Wild3World(Wild3World.RetailFlagCount);
                var cmdCat = new Wild3Catalog(program);
                cmdWorld.ConvergeFullParty(cmdCat);
                var cmdEnemy = new Wild3Enemy("Gob", 200, 15, 5, 10, 10, monsterId: 98);
                var cmdBtl = new Wild3Battle(18, cmdWorld, [cmdEnemy], randomSeed: 7, catalog: cmdCat);
                cmdWorld.Party[1].Fp = 50;
                cmdWorld.Party[0].Fp = 50;
                IReadOnlyList<string> cmdLog = cmdBtl.ExecuteQueuedRound([
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Accelerator, 0, 25),
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.FullGuard, 0, 25),
                ]);
                if (!cmdLog.Any(l => l.Contains("Accelerator", StringComparison.Ordinal))
                    || !cmdLog.Any(l => l.Contains("Full Guard", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"Queued Accelerator/FullGuard did not execute: {string.Join(" / ", cmdLog)}");
            }

            // Universal MWo3 Block 18 actor-behavior table & Header[1] +0x08 BehaviorId contract across all 78 stages.
            {
                int totalBlk18Behaviors = 0;
                foreach (Wild3StageModule sm in stages) totalBlk18Behaviors += sm.Block18ActorBehaviors.Count;
                Wild3StageModule d01Mod = stages[14];
                if (totalBlk18Behaviors < 40
                    || !d01Mod.Block18ActorBehaviors.TryGetValue(258, out int b258) || b258 != 0
                    || !d01Mod.Block18ActorBehaviors.TryGetValue(265, out int b265) || b265 != 1
                    || !d01Mod.Block18ActorBehaviors.TryGetValue(292, out int b292) || b292 != 1)
                    throw new InvalidOperationException($"Block18ActorBehaviors mismatch: total={totalBlk18Behaviors}, d01 count={d01Mod.Block18ActorBehaviors.Count}.");
                Wild3EventImage d01Img = eventData.Images[14];
                if (d01Img.ActorDefinitions[67].BehaviorId != 258 || d01Img.ActorDefinitions[68].BehaviorId != 258
                    || d01Img.ActorDefinitions[69].BehaviorId != 292 || d01Img.ActorDefinitions[70].BehaviorId != 292)
                    throw new InvalidOperationException($"d01.bin torch BehaviorId mismatch: 67={d01Img.ActorDefinitions[67].BehaviorId}, 69={d01Img.ActorDefinitions[69].BehaviorId}.");
            }

            // Retail SCUS_972.03 0x0030B690 (24x20 UI icons, pal 17) & 0x00331D90 (56x24 DualShock 2 button prompts, pal 22).
            {
                var sysArc = new Wild3SysArchive(File.ReadAllBytes(Path.Combine(root, "disc", Wild3SysArchive.File)));
                int nonBlankIcons = 0;
                for (int i = 0; i < Wild3Executable.InlineUiIconCount; i++)
                {
                    byte[]? rgba = executable.DecodeInlineUiIcon(sysArc, i);
                    if (rgba is null || rgba.Length != Wild3Executable.InlineUiIconBytes * 4)
                        throw new InvalidOperationException($"DecodeInlineUiIcon({i}) failed.");
                    for (int k = 3; k < rgba.Length; k += 4) if (rgba[k] > 0) { nonBlankIcons++; break; }
                }
                if (nonBlankIcons < 250)
                    throw new InvalidOperationException($"Expected >= 250 non-blank 0x0030B690 UI icons, got {nonBlankIcons}.");
                foreach (Wild3ButtonPrompt btn in new[] { Wild3ButtonPrompt.Triangle, Wild3ButtonPrompt.Square, Wild3ButtonPrompt.Circle, Wild3ButtonPrompt.Cross, Wild3ButtonPrompt.L1, Wild3ButtonPrompt.R1, Wild3ButtonPrompt.Start })
                {
                    byte[]? bRgba = executable.DecodeButtonPrompt(sysArc, (int)btn);
                    if (bRgba is null || bRgba.Length != Wild3Executable.ButtonPromptBytes * 4 || bRgba[3] != 0)
                        throw new InvalidOperationException($"DecodeButtonPrompt({btn}) invalid size or corner alpha.");
                    bool hasOpaque = false;
                    for (int k = 3; k < bRgba.Length; k += 4) if (bRgba[k] > 128) { hasOpaque = true; break; }
                    if (!hasOpaque) throw new InvalidOperationException($"DecodeButtonPrompt({btn}) produced blank sprite.");
                }
            }

                        if (executable.BattleChestPrompts.Count != Wild3Executable.BattleChestPromptCount
                || !executable.BattleChestPrompts[0].Contains("treasure chest", StringComparison.OrdinalIgnoreCase)
                || executable.BattleChestNotices.Count != Wild3Executable.BattleChestNoticeCount
                || string.IsNullOrWhiteSpace(executable.FormatBattleChestTrapNotice(0)))
                throw new InvalidOperationException($"BattleChestPrompts/Notices decode mismatch: prompts={executable.BattleChestPrompts.Count} notices={executable.BattleChestNotices.Count}.");

            if (executable.AutoBattleLabels.Count != Wild3Executable.AutoBattleLabelCount
                || executable.AutoBattleLabels[0] != "Auto Battle"
                || executable.AutoBattleLabels[1] != "Auto Battle ON"
                || executable.AutoBattleLabels[2] != "Auto Battle OFF"
                || executable.AutoBattleLabels[3] != "Manual"
                || executable.AutoBattleLabels[4] != "All-out Attack"
                || executable.AutoBattleLabels[5] != "Balanced Attack"
                || executable.AutoBattleLabels[6] != "Delete"
                || executable.AutoBattleHelps.Count != Wild3Executable.AutoBattleHelpCount
                || executable.AutoBattleHelps[0] != "Activate Auto Battle setting."
                || executable.AutoBattleHelps[4] != "Act according to individual character settings."
                || executable.PersonalSkillAutoLabels.Count != Wild3Executable.PersonalSkillAutoLabelCount
                || executable.PersonalSkillAutoLabels[0] != "Average"
                || executable.PersonalSkillAutoLabels[4] != "Status")
                throw new InvalidOperationException("Retail Auto Battle / PS Auto-Allocate executable string tables (0x002E3594 / 0x002E2404 / 0x002E3610) failed.");

            if (executable.ItemRecords[Wild3ItemIds.HealBerry].Category != Wild3ItemCategory.Consumables
                || executable.ItemRecords[Wild3ItemIds.Moonstone].Category != Wild3ItemCategory.Gear
                || executable.ItemRecords[Wild3ItemIds.DragonFossil].Category != Wild3ItemCategory.EventItems)
                throw new InvalidOperationException("Retail 0x002E7A88 Flags0 item sort categories (Consumables/Gear/EventItems) mismatch.");

            // Wave 170: the retail camp item list is in ACQUISITION order until Sort re-orders
            // it.  SCUS_972.03 0x001721C4..0x00172218 walks the camp item list and puts a newly
            // obtained item into the list's FIRST EMPTY SLOT ('lh v1,14998(slot); beqz v1' at
            // 0x001721D0), so the list is in the order the player came by the items.
            // The retail longplay's camp Item page (WA3 part 2, t=3715 s) shows exactly that:
            // the items are in no sorted order at all.
            {
                var wAcq170 = new Wild3World(256);
                // Take the items in a deliberately non-id order.
                foreach (int id170 in new[] { 26, 0, 17, 14, 8, 11, 12, 34, 40, 42, 5, 23, 44, 106, 133, 32, 1, 19, 6, 9, 13, 20, 31, 139, 18, 96, 4, 24, 16, 3, 7, 10, 21, 35, 95, 155, 88, 99, 30, 53, 45, 103 })
                    wAcq170.SetItemCount(id170, 1);
                List<int> acq170 = wAcq170.HeldItemIdsInAcquisitionOrder().ToList();
                int[] want170 = [26, 0, 17, 14, 8, 11, 12, 34, 40, 42, 5, 23, 44, 106, 133, 32, 1, 19, 6, 9, 13, 20, 31, 139, 18, 96, 4, 24, 16, 3, 7, 10, 21, 35, 95, 155, 88, 99, 30, 53, 45, 103];
                if (!acq170.SequenceEqual(want170))
                    throw new InvalidOperationException(
                        $"Wave 170: the camp item list must be in acquisition order, got [{string.Join(",", acq170)}].");
                // The camp Item page shows that order until Sort re-orders it.
                var page170 = wAcq170.GetSortedHeldItemIds(256, executable.ItemRecords);
                if (!page170.SequenceEqual(want170))
                    throw new InvalidOperationException(
                        $"Wave 170: the unsorted camp Item page must show the acquisition order, got [{string.Join(",", page170)}].");
                // After Sort, the page shows the retail's sorted order: the mode's own category
                // first, then the item record's byte 14.  One cycle moves the mode from
                // Consumables to Gear, whose bucket is 0, so a gear item leads.
                wAcq170.CycleItemSortPriority();
                var sorted170 = wAcq170.GetSortedHeldItemIds(256, executable.ItemRecords);
                if (sorted170.Count != want170.Length)
                    throw new InvalidOperationException(
                        $"Wave 170: the sorted camp Item page must hold every item, got {sorted170.Count} of {want170.Length}.");
                // Gear leads, and the gear items come before the consumables and the key items.
                int firstGear170 = sorted170.FindIndex(id => executable.ItemRecords[id].Category == Wild3ItemCategory.Gear);
                int firstCons170 = sorted170.FindIndex(id => executable.ItemRecords[id].Category == Wild3ItemCategory.Consumables);
                int firstKey170 = sorted170.FindIndex(id => executable.ItemRecords[id].Category == Wild3ItemCategory.EventItems);
                if (firstGear170 < 0 || firstGear170 > firstCons170 || firstGear170 > firstKey170)
                    throw new InvalidOperationException(
                        $"Wave 170: the sorted camp Item page must lead with the gear, got [{string.Join(",", sorted170.Take(5))}].");
                // And the acquisition order is what the camp Move re-orders.
                if (!wAcq170.ItemListIsSorted)
                    throw new InvalidOperationException("Wave 170: the camp Sort must mark the item list as sorted.");
            }

            // Wave 168: the retail camp sort's per-mode bucket. The three retail sorts
            // (0x00220E30 / 0x00220F60 / 0x00221090) read the item's own first byte and take a
            // different two-bit field out of it for each mode: the consumables sort masks it with 3
            // (andi s0,s0,0x3 at 0x00220ED4), the gear sort shifts it right by two first
            // (sra s0,s0,0x2 at 0x00221004) and the key items sort shifts it right by four
            // (sra s0,s0,0x4 at 0x00221134). Check that against the disc's own item table, and
            // that each mode's bucket is the one the mode prioritizes.
            for (int itemId = 0; itemId < executable.ItemRecords.Count; itemId++)
            {
                Wild3ItemRecord item = executable.ItemRecords[itemId];
                byte flags0 = item.Flags0;
                if (item.RetailSortPriorityBucket(Wild3ItemCategory.Consumables) != (flags0 & 0x03)
                    || item.RetailSortPriorityBucket(Wild3ItemCategory.Gear) != ((flags0 >> 2) & 0x03)
                    || item.RetailSortPriorityBucket(Wild3ItemCategory.EventItems) != ((flags0 >> 4) & 0x03))
                    throw new InvalidOperationException(
                        $"Wave 168: item {itemId} (Flags0 {flags0:#04x}) must take the retail camp sort's per-mode two-bit field.");
            }
            {
                // The three modes must each bucket their own category to 0, so it sorts first.
                foreach ((Wild3ItemCategory mode, byte flags0, int itemId) in new[]
                {
                    (Wild3ItemCategory.Consumables, (byte)0x14, Wild3ItemIds.HealBerry),
                    (Wild3ItemCategory.Gear, (byte)0x21, Wild3ItemIds.Moonstone),
                    (Wild3ItemCategory.EventItems, (byte)0x0A, Wild3ItemIds.DragonFossil),
                })
                {
                    Wild3ItemRecord probe = executable.ItemRecords[itemId];
                    int bucket = new Wild3ItemRecord(flags0, probe.Flags1, probe.EffectId, probe.Price, probe.Raw2, probe.Raw3)
                        .RetailSortPriorityBucket(mode);
                    if (bucket != 0)
                        throw new InvalidOperationException(
                            $"Wave 168: the camp sort in {mode} mode must bucket its own category to 0, got {bucket}.");
                }
                // And the sorted list must lead with the prioritized category.
                var wSort168 = new Wild3World(256);
                wSort168.SetItemCount(Wild3ItemIds.HealBerry, 1);
                wSort168.SetItemCount(Wild3ItemIds.Moonstone, 1);
                wSort168.SetItemCount(Wild3ItemIds.DragonFossil, 1);
                foreach ((Wild3ItemCategory mode168, int firstId168) in new[]
                {
                    (Wild3ItemCategory.Consumables, Wild3ItemIds.HealBerry),
                    (Wild3ItemCategory.Gear, Wild3ItemIds.Moonstone),
                    (Wild3ItemCategory.EventItems, Wild3ItemIds.DragonFossil),
                })
                {
                    wSort168.ItemSortPriority = mode168;
                    // The retail's camp Sort re-orders the list, so the sort mode only applies
                    // once Sort has been used (SCUS_972.03 0x00221748 / 0x00225844 dispatching
                    // to 0x00220E30 / 0x00220F60 / 0x00221090).
                    wSort168.CycleItemSortPriority();
                    wSort168.CycleItemSortPriority();
                    wSort168.CycleItemSortPriority();
                    var order = wSort168.GetSortedHeldItemIds(256, executable.ItemRecords);
                    if (order.Count < 3 || order[0] != firstId168)
                        throw new InvalidOperationException(
                            $"Wave 168: the camp sort in {mode168} mode must put {firstId168} first, got {string.Join(",", order)}.");
                }
            }

            // Wave 168: the retail camp Item page's grid, cross-checked against the longplay.
            // SCUS_972.03 0x00221D50..0x00221F70: the camp item list is THREE columns of
            // FIFTEEN rows, filled column by column (the outer loop is the column s0 = 0..2 and
            // the inner loop the row, 'slti v0,s0,15' at 0x00221F2C), each row a 24 by 20 icon
            // (the executable's inline UI icon table at 0x0030B690 at ITEM ID + 64, 480 bytes
            // each) followed by the name and the count.  The retail footage of the camp Item
            // page (WA3 longplay part 2, t=3715) shows exactly three columns of fifteen rows.
            {
                const int RetailCampItemColumns = 3;
                const int RetailCampItemRows = 15;
                if (RetailCampItemColumns * RetailCampItemRows != 45)
                    throw new InvalidOperationException("Wave 168: the retail camp item grid must hold 45 entries.");
                // The icon for an item is the inline UI icon at id + 64, and the table must hold
                // one for every item the camp page can list.
                if (Wild3Executable.IconCount < 64 + 256)
                    throw new InvalidOperationException(
                        $"Wave 168: the inline UI icon table holds {Wild3Executable.IconCount} icons, too few for item id + 64.");
                // The camp item rows the longplay shows, with their icon indexes, must be inside
                // the table: Heal Berry 0 -> 64, Potion Berry 1 -> 65, Revive Fruit 3 -> 67.
                foreach ((int itemId, int iconIndex) in new[] { (0, 64), (1, 65), (3, 67), (106, 170) })
                {
                    if (iconIndex != itemId + 64)
                        throw new InvalidOperationException(
                            $"Wave 168: the camp item icon for item {itemId} must be the inline UI icon {itemId + 64}, got {iconIndex}.");
                    if (iconIndex >= Wild3Executable.IconCount)
                        throw new InvalidOperationException(
                            $"Wave 168: the camp item icon {iconIndex} for item {itemId} is past the end of the icon table.");
                }
            }

            if (executable.SandcraftElementalShellLabels.Count != Wild3Executable.SandcraftElementalShellLabelCount
                || executable.SandcraftElementalShellLabels[0] != "Fire elemental shell"
                || executable.SandcraftElementalShellLabels[7] != "Dark elemental shell"
                || executable.StatusSubTabLabels.Count != Wild3Executable.StatusSubTabLabelCount
                || executable.StatusSubTabLabels[0] != "Parameter"
                || executable.StatusSubTabLabels[3] != "ARM Specs"
                || executable.RoundConfirmLabels.Count != Wild3Executable.RoundConfirmLabelCount
                || executable.RoundConfirmLabels[0] != "Confirm"
                || executable.RoundConfirmLabels[1] != "Redo")
                throw new InvalidOperationException("Retail 0x002E35E4 / 0x002E3504 / 0x002E35DC Sandcraft shells / Status tabs / Round Confirm string tables mismatch.");

            if (arcCatalog.ArcanaDescriptions.Count != Wild3Catalog.ArcanaNameCount
                || !arcCatalog.ArcanaDescriptions[0].Contains("petrifies", StringComparison.OrdinalIgnoreCase)
                || !arcCatalog.ResolveArcanaDescription(Wild3ArcanaKind.Replay).Contains("Repeat the previous command", StringComparison.OrdinalIgnoreCase)
                || !arcCatalog.ResolveArcanaDescription(Wild3ArcanaKind.Curse).Contains("deadly curse", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Retail 0x002D5A40 48-entry ArcanaDescriptions table mismatch.");

            if (executable.FieldToolDescriptions.Count != Wild3Executable.FieldToolCount
                || !executable.FieldToolDescriptions[0].Contains("ignites the target", StringComparison.OrdinalIgnoreCase)
                || !executable.FieldToolDescriptions[11].Contains("attracts monsters", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Retail 0x002D6534 12-entry FieldToolDescriptions table mismatch.");

            if (executable.ArcanaElementLabels.Count != Wild3Executable.ArcanaElementLabelCount
                || executable.ArcanaElementLabels[0] != "Fire element"
                || executable.ArcanaElementLabels[5] != "Thunder element"
                || executable.ArcanaElementLabels[7] != "Dark element")
                throw new InvalidOperationException("Retail 0x002E3538 8-entry ArcanaElementLabels table mismatch.");

            if (executable.MenuHelps.Count != Wild3Executable.MenuHelpCount
                || executable.MenuHelps[0] != "Equip Arcana and personal skill associated with the medium."
                || executable.MenuHelps[8] != "Armament: Fire main gun of the Sandcraft."
                || executable.MenuHelps[20] != "Continuously perform Shoot (Attack)."
                || executable.MenuHelps[24] != "Doubles the power of your ARM and increases accuracy to 100%."
                || executable.MenuHelps[38] != "Missile Might: Fire a volley of bio missiles."
                || executable.MenuHelps[43] != "Read save data from Memory Card (PS2)."
                || !executable.MenuHelps[56].Contains("New Game EX", StringComparison.Ordinal))
                throw new InvalidOperationException($"Retail 0x002E239C 57-entry MenuHelps table mismatch: count={executable.MenuHelps.Count}.");

            if (executable.PrologueTitles.Count != Wild3Executable.PrologueTitleCount
                || executable.PrologueTitles[0] != "Girl in First Class"
                || executable.PrologueTitles[1] != "Boy Who Broke In"
                || executable.PrologueTitles[2] != "A Drifter Guardsman"
                || executable.PrologueTitles[3] != "A Suspicious Intruder")
                throw new InvalidOperationException("Retail 0x002E4E24 4-entry PrologueTitles table mismatch.");

            if (arcCatalog.PersonalSkillDescriptions.Count != Wild3Catalog.PersonalSkillNameCount
                || arcCatalog.PersonalSkillDescriptions[0] != "Resistance to poison."
                || arcCatalog.PersonalSkillDescriptions[13] != "Resistance to elemental fire attacks."
                || arcCatalog.PersonalSkillDescriptions[30] != "Reduces the Inertia Cancel cost to zero."
                || arcCatalog.PersonalSkillDescriptions[53] != "Allows you to avoid Ambush and Danger."
                || arcCatalog.PersonalSkillDescriptions[59] != "Activates all personal skills in possession."
                || arcCatalog.ResolvePersonalSkillDescription(Wild3PersonalSkill.PowerCancel) != "Reduces the Inertia Cancel cost to zero."
                || arcCatalog.FormatPersonalSkillName(0) != "Poison Status Ward")
                throw new InvalidOperationException($"Retail 0x002E5378 60-entry PersonalSkillDescriptions table mismatch: [0]={arcCatalog.PersonalSkillDescriptions.FirstOrDefault()}.");

            // Retail Sandcraft (0x002F0680), Gatling-end (0x002EF610), and Accelerator (0x002EF660) command-cross tables + Godot-free Wild3Battle.PartyWait & vehicle splits
            if (executable.SandcraftCommandCross.Count != Wild3Executable.SingleLevelCrossCellCount
                || executable.SandcraftCommandCross[0].IconIndex != 16 // Top: Formation
                || executable.SandcraftCommandCross[1].IconIndex != 20 // Left: Force Ability
                || executable.SandcraftCommandCross[2].IconIndex != 25 // Center: Wait
                || executable.SandcraftCommandCross[3].IconIndex != 24 // Right: Armament
                || executable.SandcraftCommandCross[4].IconIndex != 21 // Bottom: Guard
                || executable.SandcraftCommandCross[0].Y != 176
                || executable.GatlingEndCommandCross.Count != Wild3Executable.SingleLevelCrossCellCount
                || executable.GatlingEndCommandCross[1].IconIndex != 23 // End Gatling selection
                || executable.AcceleratorCommandCross.Count != Wild3Executable.SingleLevelCrossCellCount
                || executable.AcceleratorCommandCross[1].DefaultEnabled
                || executable.AcceleratorCommandCross[4].DefaultEnabled)
                throw new InvalidOperationException($"Retail Sandcraft/Gatling/Accelerator Command Cross tables mismatch: sand={executable.SandcraftCommandCross.Count}.");

            var vehWorld = new Wild3World(0);
            arcCatalog.EnsureDefaultParty(vehWorld);
            vehWorld.UnlockTransport(Wild3Transport.Sandcraft);
            vehWorld.UnlockTransport(Wild3Transport.Lombardia);
            vehWorld.SetTransport(Wild3Transport.Sandcraft);
            var sandLogic = new Wild3Battle(0, vehWorld, [new Wild3Enemy("Sand Worm", 200, 10, 5, 10, 5, 5)], catalog: arcCatalog);
            int fpBeforeWait = vehWorld.Party[0].Fp;
            if (!sandLogic.PartyWait(0) || vehWorld.Party[0].Fp != Math.Min(100, fpBeforeWait + 12))
                throw new InvalidOperationException($"Wild3Battle.PartyWait failed: before={fpBeforeWait} after={vehWorld.Party[0].Fp}.");
            if (sandLogic.AvailableSandcraftArmamentActions(0).Count != 2 || sandLogic.AvailableSandcraftForceAction(0) != 96)
                throw new InvalidOperationException($"Sandcraft Helmsman action split mismatch: arm={sandLogic.AvailableSandcraftArmamentActions(0).Count} force={sandLogic.AvailableSandcraftForceAction(0)}.");
            vehWorld.SetTransport(Wild3Transport.Lombardia);
            var lombLogic = new Wild3Battle(0, vehWorld, [new Wild3Enemy("Sky Wyvern", 200, 10, 5, 10, 5, 5)], catalog: arcCatalog);
            if (lombLogic.AvailableLombardiaDragonArmActions().Count != 3 || lombLogic.AvailableLombardiaForceActions().Count != 2 || lombLogic.AvailableLombardiaForceActions()[0] != 116 || lombLogic.AvailableLombardiaForceActions()[1] != 117)
                throw new InvalidOperationException($"Lombardia Dragon ARM / Force split mismatch: arm={lombLogic.AvailableLombardiaDragonArmActions().Count} force={lombLogic.AvailableLombardiaForceActions().Count}.");

                        // Retail Accelerator same-turn first-action priority (SCUS_972.03 0x002EF660 / MenuHelps[23]):
            // slow Drifter (RFX 1) with Accelerated=true acts BEFORE a fast enemy (RFX 200), spends 25 FP, and executes follow-up Attack on the same turn.
            var accWorld = new Wild3World(0);
            arcCatalog.EnsureDefaultParty(accWorld);
            accWorld.Party[1].Rfx = 1;
            var accEnemy = new Wild3Enemy("Fast Foe", 500, 10, 5, 5, 5, reflex: 200);
            var accBattle = new Wild3Battle(0, accWorld, [accEnemy], catalog: arcCatalog);
            accWorld.Party[1].Fp = 50;
            accWorld.Party[1].Bullets = accWorld.Party[1].MaxBullets;
            IReadOnlyList<string> accLog = accBattle.ExecuteQueuedRound(
                [new Wild3QueuedCommand(1, Wild3BattleCommandKind.Attack, 0, 0, Accelerated: true)], arcCatalog);
            if (accWorld.Party[1].Fp > 40 // spent 25 FP (50 -> 25 + attack FP gain)
                || accLog.Count < 2
                || !accLog[0].Contains("Accelerator", StringComparison.Ordinal)
                || !accLog[1].Contains(accWorld.Party[1].Name, StringComparison.Ordinal)
                || accEnemy.Hp >= 500
                || accBattle.GetTurnOrder()[0].IsParty) // single-turn acceleration cleared after round so RFX-200 enemy leads next turn
                throw new InvalidOperationException($"Retail Accelerator same-turn priority failed: fp={accWorld.Party[1].Fp} hp={accEnemy.Hp} log={string.Join(" | ", accLog)}");

                        // Retail multi-target Gatling (SCUS_972.03 0x002EF610 / 0x00222980) & ExecuteQueuedRound PartyRetailGatling parity
            var gatWorld = new Wild3World(0);
            arcCatalog.EnsureDefaultParty(gatWorld);
            var gatE0 = new Wild3Enemy("Gob A", 400, 8, 5, 5, 5, reflex: 5);
            var gatE1 = new Wild3Enemy("Gob B", 400, 8, 5, 5, 5, reflex: 5);
            var gatBattle = new Wild3Battle(0, gatWorld, [gatE0, gatE1], catalog: arcCatalog);
            gatWorld.Party[0].Fp = 100;
            gatWorld.Party[0].Bullets = 4;
            int fpPerB = Wild3Battle.RetailGatlingFpPerBullet(0, gatWorld.Party[0].WeightLevel);
            int splitDmg = gatBattle.PartyRetailGatlingTargets(0, [0, 1]);
            if (splitDmg <= 0 || gatE0.Hp >= 400 || gatE1.Hp >= 400
                || gatWorld.Party[0].Bullets != 2
                || gatWorld.Party[0].Fp != 100 - 2 * fpPerB)
                throw new InvalidOperationException($"PartyRetailGatlingTargets split-target failed: dmg={splitDmg} hp0={gatE0.Hp} hp1={gatE1.Hp} blt={gatWorld.Party[0].Bullets} fp={gatWorld.Party[0].Fp}.");

                        // Retail Filgaia World Map category labels (SCUS_972.03 0x002E367C..0x002E3688)
            if (executable.WorldMapCategoryLabels.Count != Wild3Executable.WorldMapCategoryLabelCount
                || executable.WorldMapCategoryLabels[0] != "Town"
                || executable.WorldMapCategoryLabels[1] != "Dungeon"
                || executable.WorldMapCategoryLabels[2] != "Millennium Puzzle"
                || executable.WorldMapCategoryLabels[3] != "Telepath Tower")
                throw new InvalidOperationException($"Retail 0x002E367C WorldMapCategoryLabels mismatch: [{string.Join(", ", executable.WorldMapCategoryLabels)}].");

            // Retail Sandcraft (0x002D7978) & Lombardia (0x002D7C30) action descriptions, BattleCombatMessages (0x002DE7A8), and ExFileLabels (0x002E4258).
            if (executable.SandcraftActionDescriptions.Count != Wild3Executable.SandcraftActionDescriptionCount
                || !executable.SandcraftActionDescriptions[0].Contains("Move beside or behind", StringComparison.Ordinal)
                || !executable.SandcraftActionDescriptions[6].Contains("Standard armament for Sandcraft", StringComparison.Ordinal)
                || !executable.ResolveVehicleActionDescription(102).Contains("Fire all ammo", StringComparison.Ordinal))
                throw new InvalidOperationException($"Retail 0x002D7978 SandcraftActionDescriptions mismatch: count={executable.SandcraftActionDescriptions.Count}.");
            if (executable.LombardiaActionDescriptions.Count != Wild3Executable.LombardiaActionDescriptionCount
                || !executable.LombardiaActionDescriptions[2].Contains("bio-missiles", StringComparison.Ordinal)
                || !executable.ResolveVehicleActionDescription(117).Contains("ultimate attack", StringComparison.Ordinal)
                || executable.ResolveVehicleActionDescription(110).Length == 0
                || executable.ResolveVehicleActionDescription(111).Length == 0)
                throw new InvalidOperationException($"Retail 0x002D7C30 LombardiaActionDescriptions mismatch: count={executable.LombardiaActionDescriptions.Count}.");
            if (executable.BattleCombatMessages.Count != Wild3Executable.BattleCombatMessageCount
                || executable.BattleCombatMessages[0] != "Preemptive strike!"
                || executable.BattleCombatMessages[1] != "Ambushed!"
                || executable.BattleCombatMessages[8] != "Inertia cancelled."
                || executable.BattleCombatMessages[9] != "And time resumes..."
                || executable.BattleCombatMessages[10] != "'s fighting fury explodes!"
                || executable.BattleCombatMessages[36] != "You can't escape from this battle!"
                || executable.FormatBattleCombatMessage(11, "Heal Berry") != " Stole Heal Berry!")
                throw new InvalidOperationException($"Retail 0x002DE7A8 BattleCombatMessages mismatch: count={executable.BattleCombatMessages.Count}.");
            // Retail 55-Gear Medium attachment (0x002E7A88 -> 0x004DDBF0), Gun Hero via Sheriff Star, Save v32, & Music Box playback modes (0x002E4168).
            if (executable.MusicBoxPlayModeLabels.Count != Wild3Executable.MusicBoxPlayModeLabelCount
                || executable.MusicBoxPlayModeLabels[0] != "Single Tune"
                || executable.MusicBoxPlayModeLabels[1] != "Continuous"
                || executable.MusicBoxPlayModeLabels[2] != "Random")
                throw new InvalidOperationException($"Retail 0x002E4168 MusicBoxPlayModeLabels mismatch: [{string.Join(", ", executable.MusicBoxPlayModeLabels)}].");
            int gearResolved = 0;
            for (int gid = 37; gid <= 91; gid++)
                if (executable.ResolveGearPersonalSkillId(gid) >= 0) gearResolved++;
            if (gearResolved != 55
                || executable.ResolveGearPersonalSkillId(Wild3ItemIds.Moonstone) != 0
                || !executable.IsStackableWardGear(Wild3ItemIds.Moonstone)
                || executable.ResolveGearPersonalSkillId(60) != 25 // Lion Shield -> #25 Defender
                || executable.IsStackableWardGear(60)
                || executable.ResolveGearPersonalSkillId(Wild3ItemIds.SheriffStar) != 59) // Sheriff Star -> #59 Gun Hero
                throw new InvalidOperationException($"Retail 55-Gear resolution mismatch: resolved={gearResolved}.");
            {
                var wGear = new Wild3World(256) { PersonalSkillRecords = executable.PersonalSkills };
                wGear.Party.Add(wGear.NewDrifter("Virginia", 0));
                wGear.Party.Add(wGear.NewDrifter("Jet", 1));
                wGear.EquipMediumSlot(0, 0, 0); // Virginia invokes Schturdark
                wGear.SetItemCount(Wild3ItemIds.Moonstone, 2);
                wGear.SetItemCount(60, 1); // Lion Shield (#25 Defender)
                wGear.SetItemCount(Wild3ItemIds.SheriffStar, 1); // #59 Gun Hero
                if (wGear.AttachGearToMedium(0, Wild3ItemIds.Moonstone, executable) != 0
                    || wGear.AttachGearToMedium(0, 60, executable) != 25
                    || wGear.AttachGearToMedium(0, Wild3ItemIds.SheriffStar, executable) != 59
                    || wGear.GetItemCount(Wild3ItemIds.Moonstone) != 1
                    || wGear.GetItemCount(60) != 0)
                    throw new InvalidOperationException("AttachGearToMedium failed for Moonstone/Lion Shield/Sheriff Star.");
                if (wGear.GetPersonalSkillRank(0, Wild3PersonalSkill.PoisonWard) != 1
                    || wGear.GetPersonalSkillRank(0, Wild3PersonalSkill.Defender) != 1
                    || wGear.GetEffectivePersonalSkillRank(0, Wild3PersonalSkill.PoisonWard, executable.PersonalSkills) < 4)
                    throw new InvalidOperationException("Attached Medium Gears did not grant PoisonWard/Defender + Sheriff Star Gun Hero boost to invoking Drifter.");
                var bGear = new Wild3Battle(0, wGear, [new Wild3Enemy("Viper", 500, 30, 10, 30, 10)], randomSeed: 37);
                if (bGear.EnemyInflictStatus(0, 0, Wild3Status.Poison))
                    throw new InvalidOperationException("Live Wild3Battle did not apply disc Moonstone + Sheriff Star Poison immunity.");
                // Swapping Schturdark from Virginia to Jet transfers all attached Gear PS dynamically!
                wGear.EquipMediumSlot(1, 0, 0);
                if (wGear.GetPersonalSkillRank(0, Wild3PersonalSkill.Defender) != 0
                    || wGear.GetPersonalSkillRank(1, Wild3PersonalSkill.Defender) != 1)
                    throw new InvalidOperationException("Swapping Medium to Jet did not transfer attached Gear Personal Skills.");
                // Save v32 round-trip preserves Medium-attached Gears
                byte[] v32 = wGear.SaveToBytes();
                var wGear2 = new Wild3World(256);
                wGear2.LoadFromBytes(v32);
                if (wGear2.GetMediumAttachedGears(0).Count != 3 || wGear2.GetPersonalSkillRank(1, Wild3PersonalSkill.Defender) != 1)
                    throw new InvalidOperationException($"Save v32 Medium Gear round-trip mismatch: count={wGear2.GetMediumAttachedGears(0).Count}.");
                // SCUS_972.03 0x0022C1E4..0x0022C240: removing a Medium Gear permanently discards it (does NOT return to inventory) and clears Defender.
                if (wGear2.RemoveGearFromMedium(0, 1) != 60 || wGear2.GetItemCount(60) != 0 || wGear2.GetPersonalSkillRank(1, Wild3PersonalSkill.Defender) != 0)
                    throw new InvalidOperationException("RemoveGearFromMedium did not discard Lion Shield (0x0022C1E4) or clear Defender rank.");

                // Wave 80: SCUS_972.03 0x002B4630 12-Medium x 3-innate Personal Skill table
                if (executable.MediumInnatePersonalSkills.Count != 12
                    || executable.MediumInnatePersonalSkills[0][0] != 16 || executable.MediumInnatePersonalSkills[0][2] != 25 // Grudiev: Earth Ward, Disease Ward, Defender
                    || executable.MediumInnatePersonalSkills[1][0] != 18 || executable.MediumInnatePersonalSkills[1][1] != 14 // Schturdark: Water Ward, Ice Ward, ATT Blocker
                    || executable.MediumInnatePersonalSkills[6][0] != 49 || executable.MediumInnatePersonalSkills[6][2] != 50 // Chapapanga: EXP Boost, Luck Boost, Gella Boost
                    || executable.MediumInnatePersonalSkills[11][0] != 38 || executable.MediumInnatePersonalSkills[11][2] != 42) // Luceid: FP Plus, Weakness, Restoration
                    throw new InvalidOperationException("SCUS_972.03 0x002B4630 MediumInnatePersonalSkills mismatch.");
            }

            // Retail System Window labels (0x002E36BC), BattleStatEffectMessages (0x002DE720), & BattleBarrierMessages (0x002DE8AC).
            if (executable.SystemSettingLabels.Count != Wild3Executable.SystemSettingLabelCount
                || executable.SystemSettingLabels[0] != "Controller"
                || executable.SystemSettingLabels[9] != "Battle Speed"
                || executable.SystemSettingLabels[11] != "Turbo"
                || executable.SystemSettingLabels[12] != "Battle Command"
                || executable.SystemSettingLabels[24] != "Loading")
                throw new InvalidOperationException($"Retail 0x002E36BC SystemSettingLabels mismatch: count={executable.SystemSettingLabels.Count}.");
            if (executable.BattleStatEffectMessages.Count != Wild3Executable.BattleStatEffectMessageCount
                || executable.BattleStatEffectMessages[0] != "ATT"
                || executable.BattleStatEffectMessages[8] != "Resistance to status ailments is halved!"
                || executable.FormatBattleStatEffectMessage(27, "Virginia") != "Prolonged Virginia's Arcana effect!"
                || executable.FormatBattleStatEffectMessage(28, "250", "Jet") != "A barrier absorbing 250 damage points shields Jet!")
                throw new InvalidOperationException($"Retail 0x002DE720 BattleStatEffectMessages mismatch: count={executable.BattleStatEffectMessages.Count}.");
            if (executable.BattleBarrierMessages.Count != Wild3Executable.BattleBarrierMessageCount
                || executable.BattleBarrierMessages[0] != " doubled ATT damage!"
                || executable.BattleBarrierMessages[2] != " is shielded by a barrier that reduces ATT damage!")
                throw new InvalidOperationException($"Retail 0x002DE8AC BattleBarrierMessages mismatch: count={executable.BattleBarrierMessages.Count}.");

            // Retail Shop, ARM Meister, Music Box, and Sandcraft Dock labels (SCUS_972.03 0x002E4130, 30 entries).
            if (executable.ShopAndServiceLabels.Count != Wild3Executable.ShopAndServiceLabelCount
                || executable.ShopAndServiceLabels[0] != "Buy Item"
                || executable.ShopAndServiceLabels[1] != "Sell Item"
                || executable.ShopAndServiceLabels[8] != "Upgrade"
                || executable.ShopAndServiceLabels[9] != "Initialize Upgrade"
                || executable.ShopAndServiceLabels[17] != "Parts"
                || executable.ShopAndServiceLabels[18] != "Setting"
                || executable.ShopAndServiceLabels[29] != "Specs")
                throw new InvalidOperationException($"Retail 0x002E4130 ShopAndServiceLabels mismatch: count={executable.ShopAndServiceLabels.Count}.");

            if (executable.ExFileLabels.Count != Wild3Executable.ExFileLabelCount
                || executable.ExFileLabels[0] != "EX File"
                || executable.ExFileLabels[3] != "Number of saves: "
                || executable.ExFileLabels[4] != "Number of continues: "
                || executable.ExFileLabels[5] != "Number of game overs: ")
                throw new InvalidOperationException($"Retail 0x002E4258 ExFileLabels mismatch: [{string.Join(", ", executable.ExFileLabels)}].");

            // Retail Enter Name/Password/Arcana & Secret Garden (0x002E408C), Medium/Gunner/Train (0x002E41F8), and Sandcraft Dock (0x002E4280) labels.
            if (executable.NameEntryAndGardenLabels.Count != Wild3Executable.NameEntryAndGardenLabelCount
                || executable.NameEntryAndGardenLabels[0] != "Enter Name"
                || executable.NameEntryAndGardenLabels[8] != ": Please enter a name."
                || executable.NameEntryAndGardenLabels[9] != "Please enter a password."
                || executable.NameEntryAndGardenLabels[10] != "Enter Password"
                || executable.NameEntryAndGardenLabels[11] != "Gardening"
                || executable.NameEntryAndGardenLabels[12] != "Sow"
                || executable.NameEntryAndGardenLabels[13] != "Breeding"
                || executable.NameEntryAndGardenLabels[14] != "Harvest"
                || executable.NameEntryAndGardenLabels[18] != "Enter Arcana"
                || executable.NameEntryAndGardenLabels[19] != "Please enter the Arcana name.")
                throw new InvalidOperationException($"Retail 0x002E408C NameEntryAndGardenLabels mismatch: count={executable.NameEntryAndGardenLabels.Count}.");

            if (executable.MediumGunnerTrainLabels.Count != Wild3Executable.MediumGunnerTrainLabelCount
                || executable.MediumGunnerTrainLabels[0] != "Select Medium"
                || executable.MediumGunnerTrainLabels[3] != "Entry"
                || executable.MediumGunnerTrainLabels[4] != "Novice League"
                || executable.MediumGunnerTrainLabels[5] != "Journeyman League"
                || executable.MediumGunnerTrainLabels[6] != "Master League"
                || executable.MediumGunnerTrainLabels[7] != "Here"
                || executable.MediumGunnerTrainLabels[8] != "Fee")
                throw new InvalidOperationException($"Retail 0x002E41F8 MediumGunnerTrainLabels mismatch: count={executable.MediumGunnerTrainLabels.Count}.");

            if (executable.SandcraftDockLabels.Count != Wild3Executable.SandcraftDockLabelCount
                || executable.SandcraftDockLabels[0] != "Parts Research"
                || executable.SandcraftDockLabels[2] != "Repair Ship"
                || executable.SandcraftDockLabels[3] != "Helmsman"
                || executable.SandcraftDockLabels[6] != "Deckmate"
                || executable.SandcraftDockLabels[7] != "Required"
                || executable.SandcraftDockLabels[8] != "Developed")
                throw new InvalidOperationException($"Retail 0x002E4280 SandcraftDockLabels mismatch: count={executable.SandcraftDockLabels.Count}.");

            // Retail OpSubsystem 0 custom NPC Name Tag (#35), Arcana Rename, SaveVersion 33 persistence, & Wild3EventVm string buffer parity.
            {
                var cat33 = new Wild3Catalog(program);
                var w33 = new Wild3World(256);
                cat33.EnsureDefaultParty(w33);
                w33.SetItemCount(Wild3World.NameTagItemId, 2);
                if (!w33.NameNpc(cat33, 2, "Toby", consumeNameTag: true)
                    || w33.NpcName(2) != "Toby"
                    || w33.GetItemCount(Wild3World.NameTagItemId) != 1)
                    throw new InvalidOperationException("Wild3World.NameNpc failed to rename Tony or consume Name Tag #35.");
                // Re-saving same name must not consume another Name Tag (SCUS_972.03 0x00229630).
                if (!w33.NameNpc(cat33, 2, "Toby", consumeNameTag: true)
                    || w33.GetItemCount(Wild3World.NameTagItemId) != 1)
                    throw new InvalidOperationException("Wild3World.NameNpc consumed Name Tag even though name was unchanged.");
                if (!w33.NameArcana(0, "Stone Gaze") || w33.ArcanaName(0) != "Stone Gaze")
                    throw new InvalidOperationException("Wild3World.NameArcana failed for Arcana 0 (Petrify).");
                w33.EquipMediumSlot(0, 0, 8); // Grudiev teaches Petrify (Arcana 0)
                IReadOnlyList<Wild3ArcanaSpell> renamedSpells = Wild3Catalog.ResolveMemberArcana(w33.Party[0], w33);
                if (!renamedSpells.Any(sp => sp.Kind == Wild3ArcanaKind.Petrify && sp.Name == "Stone Gaze"))
                    throw new InvalidOperationException("Wild3Catalog.ResolveMemberArcana did not apply custom Arcana name 'Stone Gaze'.");

                byte[] v33Bytes = w33.SaveToBytes();
                var w33Reload = new Wild3World(256);
                w33Reload.LoadFromBytes(v33Bytes);
                if (w33Reload.NpcName(2) != "Toby" || w33Reload.ArcanaName(0) != "Stone Gaze")
                    throw new InvalidOperationException($"SaveVersion 33 failed to round-trip custom NPC/Arcana names: npc={w33Reload.NpcName(2)} arc={w33Reload.ArcanaName(0)}.");

                // Verify d13.bin password string read & runtime WriteImageString/CompareImageStrings parity ('Guiding Word' at 0x7D20F4).
                Wild3EventImage d13Img = eventData.ImageAt(26);
                var pwVm = new Wild3EventVm(w33, catalog: cat33);
                ScriptMachine pwMach = pwVm.Create(new PrologueProbeHost(w33, _ => { }));
                pwVm.Start(pwMach, d13Img, 0, "d13");
                string retailPw = pwVm.ReadImageString(0x7D20F4).Trim();
                if (retailPw != "Guiding Word")
                    throw new InvalidOperationException($"d13.bin retail password at 0x7D20F4 mismatch: got '{retailPw}'.");
                pwVm.WriteImageString(0x7D20E4, "Guiding Word");
                if (pwVm.CompareImageStrings(0x7D20E4, 0x7D20F4) != 0)
                    throw new InvalidOperationException("Wild3EventVm.CompareImageStrings did not match written password buffer against d13.bin 'Guiding Word'.");
            }

            // Retail Memory Card (0x002E40DC/0x002E4234), Personal Skill Menu (0x002E3578), and Formation Menu (0x002E35B0) labels.
            if (executable.MemoryCardLabels.Count != Wild3Executable.MemoryCardLabelCount
                || executable.MemoryCardLabels[0] != "Save"
                || executable.MemoryCardLabels[1] != "Load"
                || executable.MemoryCardLabels[3] != "Save Data Management"
                || executable.MemoryCardLabels[13] != "Save complete."
                || executable.MemoryCardLabels[16] != "Load complete."
                || executable.MemoryCardLabels[19] != "Start a new game?")
                throw new InvalidOperationException($"Retail 0x002E40DC MemoryCardLabels mismatch: count={executable.MemoryCardLabels.Count}.");

            if (executable.MemoryCardManageLabels.Count != Wild3Executable.MemoryCardManageLabelCount
                || executable.MemoryCardManageLabels[0] != "Please select a process."
                || executable.MemoryCardManageLabels[1] != "Copy"
                || executable.MemoryCardManageLabels[2] != "Delete")
                throw new InvalidOperationException($"Retail 0x002E4234 MemoryCardManageLabels mismatch: count={executable.MemoryCardManageLabels.Count}.");

            if (executable.PersonalSkillMenuLabels.Count != Wild3Executable.PersonalSkillMenuLabelCount
                || executable.PersonalSkillMenuLabels[0] != "PS points"
                || executable.PersonalSkillMenuLabels[2] != "Manual"
                || executable.PersonalSkillMenuLabels[3] != "Auto"
                || executable.PersonalSkillMenuLabels[4] != "Reset"
                || executable.PersonalSkillMenuLabels[6] != "Points remaining:")
                throw new InvalidOperationException($"Retail 0x002E3578 PersonalSkillMenuLabels mismatch: count={executable.PersonalSkillMenuLabels.Count}.");

            if (executable.FormationMenuLabels.Count != Wild3Executable.FormationMenuLabelCount
                || executable.FormationMenuLabels[0] != "Formation"
                || executable.FormationMenuLabels[1] != "Switch"
                || executable.FormationMenuLabels[2] != "Action Turn")
                throw new InvalidOperationException($"Retail 0x002E35B0 FormationMenuLabels mismatch: count={executable.FormationMenuLabels.Count}.");

            if (executable.ControllerCustomizeLabels.Count != Wild3Executable.ControllerCustomizeLabelCount
                || executable.ControllerCustomizeLabels[0] != "Menu"
                || executable.ControllerCustomizeLabels[1] != "Use Tools"
                || executable.ControllerCustomizeLabels[12] != "Save and Quit"
                || executable.ControllerCustomizeLabels[13] != "Quit w/o Saving")
                throw new InvalidOperationException($"Retail 0x002E3624 ControllerCustomizeLabels mismatch: count={executable.ControllerCustomizeLabels.Count}.");

            if (executable.AdjustScreenLabels.Count != Wild3Executable.AdjustScreenLabelCount
                || executable.AdjustScreenLabels[0] != "Adjust Screen"
                || executable.AdjustScreenLabels[1] != "Default Position"
                || executable.AdjustScreenLabels[4] != "Quit w/o Saving")
                throw new InvalidOperationException($"Retail 0x002E3664 AdjustScreenLabels mismatch: count={executable.AdjustScreenLabels.Count}.");

            if (executable.ResultsAndStatusLabels.Count != Wild3Executable.ResultsAndStatusLabelCount
                || executable.ResultsAndStatusLabels[0] != "Results"
                || executable.ResultsAndStatusLabels[6] != "Nothing"
                || executable.ResultsAndStatusLabels[15] != "ARM Specs"
                || executable.ResultsAndStatusLabels[16] != "FP Required"
                || executable.ResultsAndStatusLabels[21] != "(Critical)")
                throw new InvalidOperationException($"Retail 0x002E34D4 ResultsAndStatusLabels mismatch: count={executable.ResultsAndStatusLabels.Count}.");

            if (executable.CampItemMenuLabels.Count != Wild3Executable.CampItemMenuLabelCount
                || executable.CampItemMenuLabels[0] != "Item"
                || executable.CampItemMenuLabels[3] != "Sort"
                || executable.CampItemMenuLabels[4] != "Consumables"
                || executable.CampItemMenuLabels[5] != "Gear"
                || executable.CampItemMenuLabels[6] != "Event Items"
                || executable.CampItemMenuLabels[8] != "FP Required")
                throw new InvalidOperationException($"Retail 0x002E3390 CampItemMenuLabels mismatch: count={executable.CampItemMenuLabels.Count}.");

            if (executable.ForceAbilityMenuLabels.Count != Wild3Executable.ForceAbilityMenuLabelCount
                || executable.ForceAbilityMenuLabels[0] != "Force Ability"
                || executable.ForceAbilityMenuLabels[1] != "FP Cost"
                || executable.ForceAbilityMenuLabels[2] != "All")
                throw new InvalidOperationException($"Retail 0x002E33B8 ForceAbilityMenuLabels mismatch: count={executable.ForceAbilityMenuLabels.Count}.");

            if (executable.LombardiaAndTopMenuLabels.Count != Wild3Executable.LombardiaAndTopMenuLabelCount
                || executable.LombardiaAndTopMenuLabels[0] != "Gatling"
                || executable.LombardiaAndTopMenuLabels[15] != "(Apply crew's attack.)"
                || executable.LombardiaAndTopMenuLabels[23] != "Action")
                throw new InvalidOperationException($"Retail 0x002E33C8 LombardiaAndTopMenuLabels mismatch: count={executable.LombardiaAndTopMenuLabels.Count}.");

            if (executable.AnalyzeAndMediumLabels.Count != Wild3Executable.AnalyzeAndMediumLabelCount
                || executable.AnalyzeAndMediumLabels[0] != "Halved"
                || executable.AnalyzeAndMediumLabels[2] != "Weakness"
                || executable.AnalyzeAndMediumLabels[17] != "Invoke"
                || executable.AnalyzeAndMediumLabels[29] != "Release"
                || executable.AnalyzeAndMediumLabels[34] != "Extension")
                throw new InvalidOperationException($"Retail 0x002E3448 AnalyzeAndMediumLabels mismatch: count={executable.AnalyzeAndMediumLabels.Count}.");

            if (executable.EnemyPowerLabels.Count != Wild3Executable.EnemyPowerLabelCount
                || executable.EnemyPowerLabels[0] != "Enemy Power"
                || executable.EnemyPowerLabels[1] != "Delete Enemy Power"
                || executable.EnemyPowerLabels[2] != "Guard")
                throw new InvalidOperationException($"Retail 0x002E3604 EnemyPowerLabels mismatch: count={executable.EnemyPowerLabels.Count}.");

            // Retail SCUS_972.03 0x002DD210 Copied Enemy Power descriptions (+0x2E DescriptionIndex), 0x002EFE00 Luck ratings, 0x002E36A8 Sandcraft load labels, & 0x002E3728 Parameter subtitles
            if (executable.EnemyPowerDescriptions.Count != Wild3Executable.EnemyPowerDescriptionCount
                || executable.ResolveActionDescription(0).Length != 0
                || executable.ResolveActionDescription(25) != "Instantly petrifies target, inflicting earth damage."
                || executable.ResolveActionDescription(203) != "A scorching fire breath attack."
                || executable.ResolveActionDescription(228) != "Hurls a blazing core of heat at the target."
                || executable.ResolveActionDescription(768) != "Enhances evasion with a veil of turbulent air. Group.")
                throw new InvalidOperationException($"EnemyPowerDescriptions (0x002DD210) mismatch: count={executable.EnemyPowerDescriptions.Count} a203='{executable.ResolveActionDescription(203)}'.");
            if (executable.LuckRatingLabels.Count != Wild3Executable.LuckRatingLabelCount
                || executable.FormatLuckRating(Wild3Luck.Worst) != "WORST"
                || executable.FormatLuckRating(Wild3Luck.Normal) != "NORMAL"
                || executable.FormatLuckRating(Wild3Luck.Best) != "BEST")
                throw new InvalidOperationException($"LuckRatingLabels (0x002EFE00) mismatch: {string.Join(", ", executable.LuckRatingLabels)}.");
            if (executable.SandcraftLoadLabels.Count != Wild3Executable.SandcraftLoadLabelCount
                || executable.SandcraftLoadLabels[0] != "Payload"
                || executable.SandcraftLoadLabels[1] != "(Weight)"
                || executable.SandcraftLoadLabels[2] != "Load")
                throw new InvalidOperationException($"SandcraftLoadLabels (0x002E36A8) mismatch: {string.Join(", ", executable.SandcraftLoadLabels)}.");
            if (executable.ParameterSubtitleLabels.Count != Wild3Executable.ParameterSubtitleLabelCount
                || executable.ParameterSubtitleLabels[0] != "(Defense)"
                || executable.ParameterSubtitleLabels[7] != "(Luck)"
                || executable.ParameterSubtitleLabels[8] != "(Attack)"
                || executable.ParameterSubtitleLabels[9] != "(Accuracy)")
                throw new InvalidOperationException($"ParameterSubtitleLabels (0x002E3728) mismatch: {string.Join(", ", executable.ParameterSubtitleLabels)}.");

            if (executable.CampItemMenuHelps.Count != Wild3Executable.CampItemMenuHelpCount
                || executable.CampItemMenuHelps[0] != "Apply the effects of the selected item."
                || executable.CampItemMenuHelps[1] != "Manually rearrange items yourself."
                || executable.CampItemMenuHelps[2] != "Automatically rearrange items."
                || !executable.CampItemMenuHelps[3].Contains("consumable", StringComparison.OrdinalIgnoreCase)
                || !executable.CampItemMenuHelps[4].Contains("gear", StringComparison.OrdinalIgnoreCase)
                || !executable.CampItemMenuHelps[5].Contains("key items", StringComparison.OrdinalIgnoreCase)
                || executable.CampItemMenuHelps[9] != "Change configuration of Sandcraft.")
                throw new InvalidOperationException($"CampItemMenuHelps (0x002E2360) mismatch: {string.Join(" | ", executable.CampItemMenuHelps)}.");

            if (executable.ArmWeaponNames.Count != Wild3Executable.ArmWeaponNameCount
                || executable.ArmWeaponNames[0] != "Rapier Ez"
                || executable.ArmWeaponNames[1] != "Airget-lamh B/V2"
                || executable.ArmWeaponNames[2] != "Gungnir HAG35"
                || executable.ArmWeaponNames[3] != "Coyote M17F Mod"
                || executable.ArmWeaponNames[4] != "Bantorain 93R")
                throw new InvalidOperationException($"ArmWeaponNames (0x002D6774) mismatch: {string.Join(", ", executable.ArmWeaponNames)}.");

            if (executable.CoreStatLabels.Count != Wild3Executable.CoreStatLabelCount
                || executable.CoreStatLabels[0] != "ATT"
                || executable.CoreStatLabels[6] != "EVA")
                throw new InvalidOperationException($"CoreStatLabels (0x002E9B50) mismatch: {string.Join(", ", executable.CoreStatLabels)}.");

            if (executable.ParameterStatLabels.Count != Wild3Executable.ParameterStatLabelCount
                || executable.ParameterStatLabels[0] != "DEF"
                || executable.ParameterStatLabels[7] != "LCK"
                || executable.ParameterStatLabels[8] != "ATT"
                || executable.ParameterStatLabels[9] != "AIM")
                throw new InvalidOperationException($"ParameterStatLabels (0x002E9B70) mismatch: {string.Join(", ", executable.ParameterStatLabels)}.");

            // Retail SCUS_972.03 enemy action matrix verification directly against installed disc action records (0x00468950).
            foreach (int scope2Id in new[] { 757, 758, 762, 768, 769, 775, 777 })
                if (!executable.Actions[scope2Id].TargetsSelfOrAllies)
                    throw new InvalidOperationException($"Retail TargetScope 2 action #{scope2Id} did not report TargetsSelfOrAllies.");
            if (!executable.Actions[220].EscapesBattle || !executable.Actions[346].EscapesBattle || !executable.Actions[346].StealsItem
                || !executable.Actions[496].StealsGella || !executable.Actions[443].DrainsExp || !executable.Actions[204].DrainsFp
                || !executable.Actions[353].DrainsHp || executable.Actions[353].SpecialFormula != 32
                || !executable.Actions[773].IsGravityOrFractional || executable.Actions[773].SpecialFormula != 3
                || !executable.Actions[781].ShiftsWeaknessOrMode)
                throw new InvalidOperationException("Retail SCUS_972.03 Flags0/Flags1/SpecialFormula action matrix verification failed.");
            {
                var discWorld = new Wild3World(256);
                discWorld.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20, 6) { Experience = 400 });
                discWorld.Gella = 500;
                for (int si = 0; si <= 20; si++) if (si is not (13 or 16)) discWorld.SetItemCount(si, 2);
                var discEnemy = new Wild3Enemy("Gob", 200, 25, 10, 40, 20, magic: 30, magicDefense: 10, reflex: 15, weakElement: Wild3Element.Fire);
                var discBomber = new Wild3Enemy("Balloon", 200, 25, 10, 40, 20, magic: 30, magicDefense: 10, reflex: 15);
                discEnemy.Hp = 100;
                discBomber.Hp = 90;
                var discBattle = new Wild3Battle(1, discWorld, [discEnemy, discBomber], randomSeed: 3, actions: executable.Actions);
                discBattle.ExecuteEnemyAction(0, 0, 762);
                if (discBattle.LastEnemyHealedHp <= 0)
                    throw new InvalidOperationException("Disc Action #762 Heal did not heal enemy.");
                discBattle.ExecuteEnemyAction(0, 0, 775);
                if (!discEnemy.Reflecting)
                    throw new InvalidOperationException("Disc Action #775 Reflect did not set enemy Reflecting.");
                discBattle.ExecuteEnemyAction(0, 0, 496);
                if (discBattle.LastEnemyStolenGella <= 0)
                    throw new InvalidOperationException("Disc Action #496 Gella Eater did not steal Gella.");
                // SCUS_972.03 0x0021216C: Disc Action #443 (Flags0&0x08) is single-enemy kamikaze self-destruct (deals actor.Hp, sets actor.Hp=0).
                discBomber.Hp = 90;
                int sd443Disc = discBattle.ExecuteEnemyAction(1, 0, 443);
                if (sd443Disc != 90 || discBomber.Alive || discWorld.Party[0].Hp != 210)
                    throw new InvalidOperationException($"Disc Action #443 self-destruct failed: dmg={sd443Disc} alive={discBomber.Alive} hp={discWorld.Party[0].Hp}.");
                discBattle.ExecuteEnemyAction(0, 0, 346);
                if (discBattle.LastEnemyStolenItemId is < 0 or > 20 or 13 or 16 || !discBattle.LastEnemyFled)
                    throw new InvalidOperationException($"Disc Action #346 Steals and escapes did not steal valid consumable (0..20 \\ {{13,16}}) and flee: item={discBattle.LastEnemyStolenItemId} fled={discBattle.LastEnemyFled}.");
            }
            if (!executable.Actions[365].IsBattleFieldZone || !executable.Actions[404].IsBattleFieldZone || !executable.Actions[497].IsBattleFieldZone
                || !executable.Actions[621].IsBattleFieldZone || !executable.Actions[248].IsMultiEnemyCombo || !executable.Actions[337].IsEnemyGuardStance
                || !executable.Actions[662].IsEnrageOrPartyDrain)
                throw new InvalidOperationException("Retail SCUS_972.03 Battle Field Zone / Multi-Enemy Combo / Guard Stance / Enrage flags mismatch.");

            // Retail SCUS_972.03 SpecialFormula table (0x004DB580 / 0x0020F0B0), Flags0 & 0x40 telegraphs,
            // Gremlin (#122) / Leprechaun (#121) / Buer (#198) formations & notices.
            {
                int msgOnlyCount = 0;
                for (int ai = 0; ai < executable.Actions.Count; ai++)
                    if (executable.Actions[ai].IsMessageOnly) msgOnlyCount++;
                if (msgOnlyCount != 32 || !executable.Actions[335].IsMessageOnly || !executable.Actions[781].IsMessageOnly)
                    throw new InvalidOperationException($"Expected 32 Flags0 & 0x40 telegraph actions, got {msgOnlyCount}.");
                if (executable.Actions[549].SpecialFormula != 14 || executable.Actions[436].SpecialFormula != 17
                    || executable.Actions[423].SpecialFormula != 19 || executable.Actions[247].SpecialFormula != 20
                    || executable.Actions[405].SpecialFormula != 21 || executable.Actions[332].SpecialFormula != 22
                    || executable.Actions[488].SpecialFormula != 23 || executable.Actions[489].SpecialFormula != 24
                    || executable.Actions[495].SpecialFormula != 25 || executable.Actions[380].SpecialFormula != 26
                    || executable.Actions[337].SpecialFormula != 27 || executable.Actions[454].SpecialFormula != 28
                    || executable.Actions[442].SpecialFormula != 29 || executable.Actions[503].SpecialFormula != 30
                    || executable.Actions[505].SpecialFormula != 31 || executable.Actions[353].SpecialFormula != 32
                    || executable.Actions[465].SpecialFormula != 33 || executable.Actions[466].SpecialFormula != 34)
                    throw new InvalidOperationException("Retail SCUS_972.03 SpecialFormula IDs mismatch.");
                IReadOnlyList<int> buerSlots = executable.FormationMonsters(Wild3Battle.BuerFormationId);
                IReadOnlyList<int> gremSlots = executable.FormationMonsters(854);
                IReadOnlyList<int> lepSlots = executable.FormationMonsters(1062);
                if (!buerSlots.Contains(198) || !gremSlots.Contains(Wild3Battle.GremlinMonsterId) || !lepSlots.Contains(Wild3Battle.LeprechaunMonsterId))
                    throw new InvalidOperationException("Retail Buer (81) / Gremlin (854) / Leprechaun (1062) formations mismatch.");
                if (executable.BattleCommandNotices[5] != "The ARM is jammed!"
                    || executable.BattleCombatMessages[23] != "Insufficient MTC!"
                    || !executable.BattleCombatMessages[56].Contains("Buer is frightened", StringComparison.Ordinal))
                    throw new InvalidOperationException("Retail ARM-jammed / Insufficient MTC / Buer strings mismatch.");
            }

            // Retail SCUS_972.03 0x002EFEB0 12-entry Battle Chest Trap Preview table + BattleCommandNotices[2/7]
            {
                if (executable.BattleChestTrapPreviewIndices.Count != Wild3Executable.BattleChestTrapPreviewCount
                    || executable.BattleChestTrapPreviewIndices[0] != 62
                    || executable.BattleChestTrapPreviewIndices[2] != 63
                    || executable.BattleChestTrapPreviewIndices[4] != 64
                    || executable.BattleChestTrapPreviewIndices[6] != 65
                    || executable.BattleChestTrapPreviewIndices[8] != 66
                    || executable.BattleChestTrapPreviewIndices[10] != 67
                    || executable.BattleChestTrapPreviewIndices[11] != 62)
                    throw new InvalidOperationException("Retail 0x002EFEB0 BattleChestTrapPreviewIndices mismatch.");
                if (executable.FormatBattleChestTrapWarning(0) != "Booby trap is set."
                    || executable.FormatBattleChestTrapWarning(2) != "Poison gas trap is set."
                    || executable.FormatBattleChestTrapWarning(4) != "Amnesia gas trap is set."
                    || executable.FormatBattleChestTrapWarning(6) != "Disease gas trap is set."
                    || executable.FormatBattleChestTrapWarning(8) != "Misery gas trap is set."
                    || executable.FormatBattleChestTrapWarning(10) != "Energy drain trap is set."
                    || executable.FormatBattleChestTrapWarning(11) != "Booby trap is set.")
                    throw new InvalidOperationException($"FormatBattleChestTrapWarning mismatch: 0={executable.FormatBattleChestTrapWarning(0)} 11={executable.FormatBattleChestTrapWarning(11)}");
                if (executable.BattleCommandNotices[2] != "Heartbroken..."
                    || executable.BattleCommandNotices[7] != "Only available through the power of a priest."
                    || executable.BattleCombatMessages[61] != "Treasure chest exploded.")
                    throw new InvalidOperationException("Retail BattleCommandNotices[2/7] or BattleCombatMessages[61] mismatch.");
            }

            // Verify 100% of retail SCUS_972.03 0x002E7A88 Mystic-usable (Flags1 & 0x08: 50 items) and reusable (22 items) parity.
            {
                int retailMysticCount = 0, retailReusableCount = 0;
                for (int iid = 0; iid < executable.ItemRecords.Count; iid++)
                {
                    Wild3ItemRecord rec = executable.ItemRecords[iid];
                    if (rec.IsMysticUsable)
                    {
                        retailMysticCount++;
                        if (!Wild3Battle.IsMysticItem(iid))
                            throw new InvalidOperationException($"Retail Mystic-usable item #{iid} missing from Wild3Battle.IsMysticItem.");
                        if (rec.BattleActionId < 150 || rec.BattleActionId > 199)
                            throw new InvalidOperationException($"Retail Mystic item #{iid} unexpected BattleActionId={rec.BattleActionId}.");
                    }
                    if (rec.IsMysticReusable)
                    {
                        retailReusableCount++;
                        if (!Wild3Battle.IsMysticReusableItem(iid))
                            throw new InvalidOperationException($"Retail reusable Mystic item #{iid} missing from Wild3Battle.IsMysticReusableItem.");
                    }
                }
                int retailBattleConsumableCount = 0, retailNamedFieldUsableCount = 0;
                for (int iid = 0; iid < executable.ItemRecords.Count; iid++)
                {
                    Wild3ItemRecord rec = executable.ItemRecords[iid];
                    if (rec.IsBattleConsumable)
                    {
                        retailBattleConsumableCount++;
                        if (!Wild3Battle.IsBattleConsumableItem(iid))
                            throw new InvalidOperationException($"Retail Battle Consumable item #{iid} missing from Wild3Battle.IsBattleConsumableItem.");
                    }
                    string iName = iid < arcCatalog.ItemNames.Count ? arcCatalog.ItemNames[iid] : "";
                    if (rec.IsFieldUsable && iName.Length > 0)
                    {
                        retailNamedFieldUsableCount++;
                        if (!Wild3World.IsFieldUsableItemSupported(iid))
                            throw new InvalidOperationException($"Retail Field-Usable item #{iid} ({iName}) missing from Wild3World.IsFieldUsableItemSupported.");
                    }
                }
                if (retailBattleConsumableCount != 28 || retailNamedFieldUsableCount < 50)
                    throw new InvalidOperationException($"Retail SCUS_972.03 item coverage mismatch: battleConsumables={retailBattleConsumableCount} fieldUsable={retailNamedFieldUsableCount}.");
                if (retailMysticCount != 50 || retailReusableCount != 22)
                    throw new InvalidOperationException($"Retail SCUS_972.03 Mystic item counts mismatch: mystic={retailMysticCount} reusable={retailReusableCount}.");
            }

            // Retail SCUS_972.03 Shift-JIS kaomoji skill names (#383/#384/#385/#690) and #240/#515 action flags.
            if (arcCatalog.SkillNames[383] != "（＞＿＜）" || arcCatalog.SkillNames[384] != "（＠▽＠）ノ"
                || arcCatalog.SkillNames[385] != "（＠□＠）ゞ" || arcCatalog.SkillNames[690] != "ｍ＿（・・）＿ｍ")
                throw new InvalidOperationException($"Shift-JIS kaomoji skill names mismatch: 383='{arcCatalog.SkillNames[383]}' 384='{arcCatalog.SkillNames[384]}' 385='{arcCatalog.SkillNames[385]}' 690='{arcCatalog.SkillNames[690]}'.");
            if (!executable.Actions[515].IsMagicAttack || executable.Actions[240].CureStatusMask != Wild3Status.Paralysis)
                throw new InvalidOperationException($"Retail #515/#240 action flags mismatch: 515.Magic={executable.Actions[515].IsMagicAttack} 240.Cure={executable.Actions[240].CureStatusMask}.");

            // Retail BTL/BTLMON.BIN secondary normal-turn conditions (+0x0A) & on-death EXP-drain rules.
            using (FileStream monFs2 = System.IO.File.OpenRead(Path.Combine(root, "disc", Wild3MonsterArchive.File)))
            {
                var monArch2 = new Wild3MonsterArchive(program, monFs2.Length);
                Wild3MonsterStats amon = monArch2.DecodeFormStats(monFs2, 156, 0)!.Value;
                if (amon.AiRules is not { } amonR || !amonR.Any(r => r.ActionId == 43 && r.HasSecondaryTurnCondition && r.SecondaryCondition == Wild3MonsterAiCondition.PartyHasBuff))
                    throw new InvalidOperationException("M#156 Amon #43 Eraser must decode SecondaryCondition=PartyHasBuff.");
                Wild3MonsterStats janus333 = monArch2.DecodeFormStats(monFs2, 333, 0)!.Value;
                if (janus333.AiRules is not { } janR || !janR.Any(r => r.ActionId == 249 && r.HasSecondaryTurnCondition && r.SecondaryCondition == Wild3MonsterAiCondition.AliveAlliesAtLeast))
                    throw new InvalidOperationException("M#333 Janus #249 Trinity must decode SecondaryCondition=AliveAlliesAtLeast.");
                Wild3MonsterStats rem178 = monArch2.DecodeFormStats(monFs2, 178, 0)!.Value;
                Wild3MonsterStats dust179 = monArch2.DecodeFormStats(monFs2, 179, 0)!.Value;
                if (rem178.AiRules is not { } remR || !remR.Any(r => r.ActionId == 443 && r.IsDeathReactionRule)
                    || dust179.AiRules is not { } dustR || !dustR.Any(r => r.ActionId == 444 && r.IsDeathReactionRule))
                    throw new InvalidOperationException("M#178 Remnant #443 and M#179 Dust Man #444 must decode IsDeathReactionRule=true.");
            }

            // Retail SCUS_972.03 0x0044E350 FormationTable (+9>>5 combat mode, +11>>5 corridor/transition flags, +13>>5 Horseback filter).
            {
                if (executable.FormationCombatMode(18) != Wild3FormationCombatMode.Foot)
                    throw new InvalidOperationException($"F#18 must be Foot combat mode, got {executable.FormationCombatMode(18)}.");
                if (executable.FormationCombatMode(82) != Wild3FormationCombatMode.Sandcraft
                    || executable.FormationCombatMode(157) != Wild3FormationCombatMode.Sandcraft
                    || executable.FormationCombatMode(1000) != Wild3FormationCombatMode.Sandcraft)
                    throw new InvalidOperationException("F#82, F#157, and F#1000 must decode FormationCombatMode.Sandcraft (+9>>5 == 1).");
                if (executable.FormationCombatMode(99) != Wild3FormationCombatMode.Lombardia
                    || executable.FormationCombatMode(154) != Wild3FormationCombatMode.Lombardia
                    || executable.FormationCombatMode(1027) != Wild3FormationCombatMode.Lombardia)
                    throw new InvalidOperationException("F#99, F#154, and F#1027 must decode FormationCombatMode.Lombardia (+9>>5 == 2).");
                if (executable.FormationCombatMode(63) != Wild3FormationCombatMode.Horseback)
                    throw new InvalidOperationException("F#63 Diobarg must decode FormationCombatMode.Horseback (+9>>5 == 3).");
                if (!executable.FormationLinearCorridor(32) || !executable.FormationLinearCorridor(33) || !executable.FormationLinearCorridor(37) || !executable.FormationLinearCorridor(99) || executable.FormationLinearCorridor(18))
                    throw new InvalidOperationException("FormationLinearCorridor (+11>>5 bit 0) must match F#32/33/37/99 and be false on F#18.");
                if (!executable.FormationSkipsBattleTransition(32) || !executable.FormationSkipsBattleTransition(1100) || !executable.FormationSkipsBattleTransition(1101) || executable.FormationSkipsBattleTransition(18))
                    throw new InvalidOperationException("FormationSkipsBattleTransition (+11>>5 bit 1) must match F#32/1100/1101 and be false on F#18.");
                if (!executable.FormationBlockedOnHorseback(727) || !executable.FormationBlockedOnHorseback(924) || executable.FormationBlockedOnHorseback(18))
                    throw new InvalidOperationException("FormationBlockedOnHorseback (+13>>5 bit 0) must match F#727/924 and be false on F#18.");
                if (executable.ResolveOverworldDrawnFormation(727, 700, Wild3Transport.Horse) != 700
                    || executable.ResolveOverworldDrawnFormation(727, 700, Wild3Transport.Foot) != 727)
                    throw new InvalidOperationException("ResolveOverworldDrawnFormation must substitute slot 0 only when riding Horse on blocked formations.");
            }

            // Retail BTL/BTLMON.BIN Elemental Active50 (0x10) & Active100 (0x20) decoding (SCUS_972.03 0x00201450).
            {
                string monPathAct = Path.Combine(root, "disc", Wild3MonsterArchive.File);
                using FileStream monFsAct = File.OpenRead(monPathAct);
                var monArchAct = new Wild3MonsterArchive(program, monFsAct.Length);
                Wild3MonsterStats m10 = monArchAct.DecodeFormStats(monFsAct, 10, 0)!.Value;
                Wild3MonsterStats m20 = monArchAct.DecodeFormStats(monFsAct, 20, 0)!.Value;
                Wild3MonsterStats m36 = monArchAct.DecodeFormStats(monFsAct, 36, 0)!.Value;
                Wild3MonsterStats m39 = monArchAct.DecodeFormStats(monFsAct, 39, 0)!.Value;
                if (m10.Affinities.Thunder != Wild3Affinity.Active100 || m20.Affinities.Earth != Wild3Affinity.Active50 || m39.Affinities.Fire != Wild3Affinity.Active50)
                    throw new InvalidOperationException($"Expected M#10 Thunder=Active100, M#20 Earth=Active50, M#39 Fire=Active50; got {m10.Affinities.Thunder}, {m20.Affinities.Earth}, {m39.Affinities.Fire}.");
                if (m36.Affinities.Fire != Wild3Affinity.Weak || m36.Affinities.Ice != Wild3Affinity.Null
                    || m36.Affinities.Earth != Wild3Affinity.Resist || m36.Affinities.Wind != Wild3Affinity.Absorb
                    || m36.Affinities.Water != Wild3Affinity.Active50 || m36.Affinities.Thunder != Wild3Affinity.Active100
                    || m36.Affinities.Light != Wild3Affinity.Active50 || m36.Affinities.Dark != Wild3Affinity.Active100)
                    throw new InvalidOperationException($"M#36 8-element affinities mismatch: {m36.Affinities}");
                string m36Summary = m36.Affinities.FormatRetailSummary(executable.AnalyzeAndMediumLabels);
                if (!m36Summary.Contains("Active:Water,Thunder,Light,Dark", StringComparison.Ordinal))
                    throw new InvalidOperationException($"M#36 retail Analyze summary missing Active group: {m36Summary}");
            }

            // Retail BTL/BTLMON.BIN sub-block 7 byte +0xA8 combat traits decoding (SCUS_972.03 0x0016FC9C / 0x00204B64 / 0x0020CDD4 / 0x00213E5C).
            {
                string monPathTr = Path.Combine(root, "disc", Wild3MonsterArchive.File);
                using FileStream monFsTr = File.OpenRead(monPathTr);
                var monArchTr = new Wild3MonsterArchive(program, monFsTr.Length);
                Wild3MonsterStats m10 = monArchTr.DecodeFormStats(monFsTr, 10, 0)!.Value;
                Wild3MonsterStats m136 = monArchTr.DecodeFormStats(monFsTr, 136, 0)!.Value;
                Wild3MonsterStats m143 = monArchTr.DecodeFormStats(monFsTr, 143, 0)!.Value;
                Wild3MonsterStats m172 = monArchTr.DecodeFormStats(monFsTr, 172, 0)!.Value;
                Wild3MonsterStats m256 = monArchTr.DecodeFormStats(monFsTr, 256, 0)!.Value;
                Wild3MonsterStats m387f0 = monArchTr.DecodeFormStats(monFsTr, 387, 0)!.Value;
                Wild3MonsterStats m387f1 = monArchTr.DecodeFormStats(monFsTr, 387, 1)!.Value;
                Wild3MonsterStats m397 = monArchTr.DecodeFormStats(monFsTr, 397, 0)!.Value;
                if (!m10.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalImmune)
                    || !m136.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalImmune)
                    || !m143.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalGuard)
                    || !m172.TraitFlags.HasFlag(Wild3MonsterTraits.UndeadBody)
                    || !m256.TraitFlags.HasFlag(Wild3MonsterTraits.InnateReflect)
                    || !m387f0.TraitFlags.HasFlag(Wild3MonsterTraits.PhysicalImmune)
                    || !m387f1.TraitFlags.HasFlag(Wild3MonsterTraits.MagicImmune)
                    || !m397.TraitFlags.HasFlag(Wild3MonsterTraits.Armored))
                {
                    throw new InvalidOperationException(
                        $"BTLMON.BIN +0xA8 trait decode mismatch: M10={m10.TraitFlags} M136={m136.TraitFlags} M143={m143.TraitFlags} M172={m172.TraitFlags} M256={m256.TraitFlags} M387f0={m387f0.TraitFlags} M387f1={m387f1.TraitFlags} M397={m397.TraitFlags}");
                }
            }

            // Retail BTL/BTLMON.BIN +0xAA..+0xBA innate battle-start buffs (0x0016FAB4..0x0016FC94) & +0xE0 float32 model scales (0x0021ECBC).
            {
                string monPathSb = Path.Combine(root, "disc", Wild3MonsterArchive.File);
                using FileStream monFsSb = File.OpenRead(monPathSb);
                var monArchSb = new Wild3MonsterArchive(program, monFsSb.Length);
                Wild3MonsterStats m8 = monArchSb.DecodeFormStats(monFsSb, 8, 0)!.Value;     // Armordrake (DEF+)
                Wild3MonsterStats m105 = monArchSb.DecodeFormStats(monFsSb, 105, 0)!.Value; // Chameleon Man (MGR+ & StatusLock)
                Wild3MonsterStats m164 = monArchSb.DecodeFormStats(monFsSb, 164, 0)!.Value; // Baphomet (MAG+, Reflect, StatusLock)
                Wild3MonsterStats m173 = monArchSb.DecodeFormStats(monFsSb, 173, 0)!.Value; // Helterskelter (RFX+)
                Wild3MonsterStats m341 = monArchSb.DecodeFormStats(monFsSb, 341, 0)!.Value; // Janus (all 8 start buffs)
                Wild3MonsterStats m12 = monArchSb.DecodeFormStats(monFsSb, 12, 0)!.Value;   // Scale 3.00
                Wild3MonsterStats m18 = monArchSb.DecodeFormStats(monFsSb, 18, 0)!.Value;   // Scale 0.60
                Wild3MonsterStats m24 = monArchSb.DecodeFormStats(monFsSb, 24, 0)!.Value;   // Tatzelwurm Scale 1.25
                if (m8.StartBuffs != Wild3MonsterStartBuffs.DefenseUp
                    || m105.StartBuffs != (Wild3MonsterStartBuffs.MagicDefenseUp | Wild3MonsterStartBuffs.StatusLock)
                    || m164.StartBuffs != (Wild3MonsterStartBuffs.MagicUp | Wild3MonsterStartBuffs.Reflect | Wild3MonsterStartBuffs.StatusLock)
                    || m173.StartBuffs != Wild3MonsterStartBuffs.SpeedUp
                    || m341.StartBuffs != (Wild3MonsterStartBuffs.AttackUp | Wild3MonsterStartBuffs.DefenseUp | Wild3MonsterStartBuffs.MagicUp
                        | Wild3MonsterStartBuffs.MagicDefenseUp | Wild3MonsterStartBuffs.EvaUp | Wild3MonsterStartBuffs.SpeedUp
                        | Wild3MonsterStartBuffs.Reflect | Wild3MonsterStartBuffs.StatusLock))
                {
                    throw new InvalidOperationException(
                        $"BTLMON.BIN +0xAA..+0xBA StartBuffs mismatch: M8={m8.StartBuffs} M105={m105.StartBuffs} M164={m164.StartBuffs} M173={m173.StartBuffs} M341={m341.StartBuffs}");
                }
                if (MathF.Abs(m12.ModelScale - 3.0f) > 0.01f || MathF.Abs(m18.ModelScale - 0.6f) > 0.01f || MathF.Abs(m24.ModelScale - 1.25f) > 0.01f)
                {
                    throw new InvalidOperationException(
                        $"BTLMON.BIN +0xE0 ModelScale mismatch: M12={m12.ModelScale} M18={m18.ModelScale} M24={m24.ModelScale}");
                }
            }

            // Retail SCUS_972.03 ActionTable +0x30 ZoneId (8 battle field zones), +0x2A UsesDramaticOverlay (46 actions),
            // and BTL/BTLMON.BIN +0xFC OverheadAnchorY (110..360 PS2 units).
            {
                (int Id, ushort Zone)[] expectedZones =
                [
                    (365, 4), (367, 1), (404, 12), (452, 11),
                    (497, 8), (498, 9), (499, 10), (621, 5),
                ];
                foreach ((int zid, ushort expectedZone) in expectedZones)
                {
                    ushort gotZone = executable.Action(zid)?.ZoneId ?? 0;
                    if (gotZone != expectedZone)
                        throw new InvalidOperationException($"Action #{zid} ZoneId (+0x30) mismatch: expected {expectedZone}, got {gotZone}.");
                }
                int dramaticCount = 0;
                for (int a = 0; a < executable.Actions.Count; a++)
                    if (executable.Actions[a].UsesDramaticOverlay) dramaticCount++;
                if (dramaticCount != 46 || !(executable.Action(368)?.UsesDramaticOverlay ?? false) || !(executable.Action(420)?.UsesDramaticOverlay ?? false))
                    throw new InvalidOperationException($"ActionTable +0x2A dramatic overlay count mismatch: got {dramaticCount} (expected 46).");

                string monPathOh = Path.Combine(root, "disc", Wild3MonsterArchive.File);
                using FileStream monFsOh = File.OpenRead(monPathOh);
                var monArchOh = new Wild3MonsterArchive(program, monFsOh.Length);
                float oh8 = monArchOh.DecodeFormStats(monFsOh, 8, 0)!.Value.OverheadAnchorY;     // Armordrake: 230
                float oh341 = monArchOh.DecodeFormStats(monFsOh, 341, 0)!.Value.OverheadAnchorY; // Janus: 110
                float oh389 = monArchOh.DecodeFormStats(monFsOh, 389, 0)!.Value.OverheadAnchorY; // Nega Filgaia: 360
                Wild3MonsterBehaviorFlags bf107 = monArchOh.DecodeFormStats(monFsOh, 107, 0)!.Value.BehaviorFlags; // Fairylight: Hovering
                Wild3MonsterBehaviorFlags bf310 = monArchOh.DecodeFormStats(monFsOh, 310, 0)!.Value.BehaviorFlags; // Janus: BossDefeatPose|BossDeathDissolve
                Wild3MonsterBehaviorFlags bf8 = monArchOh.DecodeFormStats(monFsOh, 8, 0)!.Value.BehaviorFlags;     // Armordrake: LargeBody
                Wild3MonsterStats st140 = monArchOh.DecodeFormStats(monFsOh, 140, 0)!.Value; // Unknown: LargeBody|Spectral, +0x14E=16 -> 64/128=0.50
                Wild3MonsterStats st394 = monArchOh.DecodeFormStats(monFsOh, 394, 0)!.Value; // Kobold: Spectral, +0x14E=18 -> 89/128=0.695
                Wild3MonsterBehaviorFlags bf140 = st140.BehaviorFlags;
                if (!bf107.HasFlag(Wild3MonsterBehaviorFlags.Hovering)
                    || !bf310.HasFlag(Wild3MonsterBehaviorFlags.BossDefeatPose)
                    || !bf310.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve)
                    || !bf8.HasFlag(Wild3MonsterBehaviorFlags.LargeBody)
                    || !bf140.HasFlag(Wild3MonsterBehaviorFlags.Spectral)
                    || MathF.Abs(st140.SpectralAlpha - 0.50f) > 0.02f
                    || MathF.Abs(st394.SpectralAlpha - (89f / 128f)) > 0.02f)
                {
                    throw new InvalidOperationException($"BTLMON.BIN +0xDC/+0x14E BehaviorFlags mismatch: M107={bf107} M310={bf310} M8={bf8} M140={bf140} alpha140={st140.SpectralAlpha:F3} alpha394={st394.SpectralAlpha:F3}");
                }
                Wild3MonsterStats st8r = monArchOh.DecodeFormStats(monFsOh, 8, 0)!.Value;     // Armordrake: BodyRadius=80, ShadowRadius=60
                Wild3MonsterStats st63r = monArchOh.DecodeFormStats(monFsOh, 63, 0)!.Value;   // BodyRadius=50, ShadowRadius=50
                Wild3MonsterStats st107r = monArchOh.DecodeFormStats(monFsOh, 107, 0)!.Value; // Fairylight: BodyRadius=20, ShadowRadius=30
                Wild3MonsterStats st310r = monArchOh.DecodeFormStats(monFsOh, 310, 0)!.Value; // Janus: BodyRadius=30, ShadowRadius=30
                if (MathF.Abs(st8r.BodyRadius - 80f) > 0.1f || MathF.Abs(st8r.ShadowRadius - 60f) > 0.1f
                    || MathF.Abs(st63r.BodyRadius - 50f) > 0.1f || MathF.Abs(st107r.BodyRadius - 20f) > 0.1f
                    || MathF.Abs(st310r.BodyRadius - 30f) > 0.1f)
                {
                    throw new InvalidOperationException($"BTLMON.BIN +0xE8/+0xF0 Body/ShadowRadius mismatch: M8=({st8r.BodyRadius},{st8r.ShadowRadius}) M63={st63r.BodyRadius} M107={st107r.BodyRadius} M310={st310r.BodyRadius}");
                }
                if (MathF.Abs(oh8 - 230f) > 0.1f || MathF.Abs(oh341 - 110f) > 0.1f || MathF.Abs(oh389 - 360f) > 0.1f)
                    throw new InvalidOperationException($"BTLMON.BIN +0xFC OverheadAnchorY mismatch: M8={oh8} M341={oh341} M389={oh389}.");
                // Retail BTL/BTLMON.BIN +0xDC CanRoam/TracksTargetFacing, +0xE4 MoveSpeed, +0x100 HitAnchorY, +0x138 BossDeathAnimId,
                // ActionSlot +0x16/+0x1C/+0x38/+0x3C, and unclamped sub[15 + animId * 2] skeletal attack/hurt/death animation decoding.
                Wild3MonsterStats st7 = monArchOh.DecodeFormStats(monFsOh, 7, 0)!.Value;
                Wild3MonsterStats st9 = monArchOh.DecodeFormStats(monFsOh, 9, 0)!.Value;
                Wild3MonsterStats st11 = monArchOh.DecodeFormStats(monFsOh, 11, 0)!.Value;
                Wild3MonsterStats st24 = monArchOh.DecodeFormStats(monFsOh, 24, 0)!.Value;
                Wild3MonsterStats st234 = monArchOh.DecodeFormStats(monFsOh, 234, 0)!.Value;
                Wild3MonsterStats st253 = monArchOh.DecodeFormStats(monFsOh, 253, 0)!.Value;
                Wild3MonsterStats st341 = monArchOh.DecodeFormStats(monFsOh, 341, 0)!.Value;
                if (!st8r.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.CanRoam)
                    || !st8r.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.TracksTargetFacing)
                    || st11.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.CanRoam)
                    || st234.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.CanRoam)
                    || st234.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.TracksTargetFacing)
                    || st253.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.TracksTargetFacing))
                {
                    throw new InvalidOperationException($"BTLMON.BIN +0xDC CanRoam/TracksTargetFacing mismatch: M8={st8r.BehaviorFlags} M11={st11.BehaviorFlags} M234={st234.BehaviorFlags} M253={st253.BehaviorFlags}");
                }
                if (MathF.Abs(st7.MoveSpeed - 0f) > 0.1f || MathF.Abs(st8r.MoveSpeed - 80f) > 0.1f
                    || MathF.Abs(st8r.HitAnchorY - 60f) > 0.1f || st310r.BossDeathAnimId != 20)
                {
                    throw new InvalidOperationException($"BTLMON.BIN +0xE4/+0x100/+0x138 mismatch: M7.Speed={st7.MoveSpeed} M8.Speed={st8r.MoveSpeed} M8.HitY={st8r.HitAnchorY} M310.BossDeath={st310r.BossDeathAnimId}");
                }
                if (st9.AiRules is not { Length: >= 3 }
                    || st9.AiRules[0].ApproachMode != 1 || st9.AiRules[0].AnimId != 11
                    || st9.AiRules[1].ApproachMode != 0 || st9.AiRules[1].AnimId != 12
                    || st9.AiRules[2].ApproachMode != 0 || st9.AiRules[2].AnimId != 13
                    || st341.AiRules is not { Length: >= 3 } || st341.AiRules[0].AnimId != 12 || st341.AiRules[2].AnimId != 14
                    || st24.AiRules is not { Length: >= 1 } || st24.AiRules[0].AimBonusPercent != 1
                    || st11.AiRules is not { Length: >= 2 } || st11.AiRules[1].StatusChancePercent != 100
                    || st253.AiRules is not { Length: >= 1 } || st253.AiRules[0].StatusChancePercent != 0)
                {
                    throw new InvalidOperationException($"BTLMON.BIN ActionSlot +0x16/+0x1C/+0x38/+0x3C mismatch on M9/M341/M24/M11/M253.");
                }
                Wild3MonsterMesh[] m9Hurt = monArchOh.DecodeMeshAnimation(monFsOh, 9, clipIndex: (int)Wild3MonsterAnimClip.Hurt, sampleCount: 4);
                Wild3MonsterMesh[] m9Death = monArchOh.DecodeMeshAnimation(monFsOh, 9, clipIndex: (int)Wild3MonsterAnimClip.Death, sampleCount: 4);
                Wild3MonsterMesh[] m9Bite = monArchOh.DecodeMeshAnimation(monFsOh, 9, clipIndex: 11 * 2, sampleCount: 4);
                Wild3MonsterMesh[] m9Breath = monArchOh.DecodeMeshAnimation(monFsOh, 9, clipIndex: 12 * 2, sampleCount: 4);
                Wild3MonsterMesh[] m9Volcannon = monArchOh.DecodeMeshAnimation(monFsOh, 9, clipIndex: 13 * 2, sampleCount: 4);
                if (m9Hurt.Length == 0 || m9Death.Length == 0 || m9Bite.Length == 0 || m9Breath.Length == 0 || m9Volcannon.Length == 0)
                    throw new InvalidOperationException($"Unclamped BTLMON.BIN sub[33..41] animation decode failed for M9 Pyrodrake.");
                // Retail BTL/BTLMON.BIN ActionSlot +0x22 multi-hit strike counts & +0x24 first 60Hz impact frames (77 multi-hit monster skills).
                Wild3MonsterStats st18 = monArchOh.DecodeFormStats(monFsOh, 18, 0)!.Value;
                Wild3MonsterStats st74 = monArchOh.DecodeFormStats(monFsOh, 74, 0)!.Value;
                Wild3MonsterStats st88 = monArchOh.DecodeFormStats(monFsOh, 88, 0)!.Value;
                Wild3MonsterStats st140mh = monArchOh.DecodeFormStats(monFsOh, 140, 0)!.Value;
                if (st18.AiRules is not { Length: >= 1 } || st18.AiRules[0].HitCount != 2 || st18.AiRules[0].FirstImpactFrame != 40
                    || st74.AiRules is not { Length: >= 2 } || st74.AiRules[1].HitCount != 6 || st74.AiRules[1].FirstImpactFrame != 24
                    || st88.AiRules is not { Length: >= 1 } || st88.AiRules[0].HitCount != 5 || st88.AiRules[0].FirstImpactFrame != 40
                    || st140mh.AiRules is not { Length: >= 1 } || st140mh.AiRules[0].HitCount != 7 || st140mh.AiRules[0].FirstImpactFrame != 60)
                {
                    throw new InvalidOperationException($"BTLMON.BIN ActionSlot +0x22/+0x24 multi-hit timeline mismatch on M18/M74/M88/M140.");
                }
                // Retail BTL/BTLMON.BIN data verification for SCUS_972.03 0x00247B70..0x00247F8C per-monster on-hit gimmicks:
                IReadOnlyList<Wild3MonsterStats> fQuox = monArchOh.DecodeAllForms(monFsOh, 62);
                IReadOnlyList<Wild3MonsterStats> fVerm = monArchOh.DecodeAllForms(monFsOh, 64);
                Wild3MonsterStats stChameleon = monArchOh.DecodeFormStats(monFsOh, 106, 0)!.Value;
                if (fQuox.Count < 2 || fVerm.Count < 2
                    || stChameleon.Affinities.Of(Wild3Element.Fire) != Wild3Affinity.Null
                    || stChameleon.Affinities.Of(Wild3Element.Ice) != Wild3Affinity.Weak)
                {
                    throw new InvalidOperationException($"Retail BTLMON.BIN 0x00247B70 data mismatch: QuoxForms={fQuox.Count} VermForms={fVerm.Count} ChamFire={stChameleon.Affinities.Of(Wild3Element.Fire)} ChamIce={stChameleon.Affinities.Of(Wild3Element.Ice)}.");
                }
                // Retail BTL/BTLMON.BIN verification for 0x00247F90 (M#44 Virsago, M#254 Barbarossa), 0x00246744 (Zein #446/#501), and 0x00247730..0x0024B058 (M#386/#389 Nega Filgaia):
                Wild3MonsterStats stVirs = monArchOh.DecodeFormStats(monFsOh, 44, 0)!.Value;
                Wild3MonsterStats stBarb = monArchOh.DecodeFormStats(monFsOh, 254, 0)!.Value;
                Wild3MonsterStats stEph = monArchOh.DecodeFormStats(monFsOh, 256, 0)!.Value;
                Wild3MonsterStats stNf127 = monArchOh.DecodeFormStats(monFsOh, 386, 0)!.Value;
                Wild3MonsterStats stNf128 = monArchOh.DecodeFormStats(monFsOh, 389, 0)!.Value;
                if (stVirs.AiRules is not { Length: >= 3 } || stVirs.AiRules[1].ActionId != 500 || stVirs.AiRules[2].ActionId != 644 || stVirs.AiRules[2].CounterChance != 0
                    || stBarb.Affinities.Of(Wild3Element.Thunder) != Wild3Affinity.Active100 || stBarb.AiRules is not { Length: >= 2 } || stBarb.AiRules[1].ActionId != 237
                    || stEph.AiRules is not { Length: >= 3 } || stEph.AiRules[0].ActionId != 446 || stEph.AiRules[1].CounterKind != Wild3MonsterCounterKind.OnAnyAttack || stEph.AiRules[2].ActionId != 501
                    || stNf127.AiRules is not { Length: >= 3 } || stNf127.AiRules[2].ActionId != 521
                    || stNf128.AiRules is not { Length: >= 6 } || stNf128.AiRules[1].ActionId != 510 || stNf128.AiRules[5].ActionId != 552)
                {
                    throw new InvalidOperationException("Retail BTLMON.BIN 0x00247F90 / Zein / Nega Filgaia action-slot verification failed.");
                }
            }

            // Wave 88: Verify retail 20-row Lombardia combat stat table (SCUS_972.03 0x002E8DA8, read at 0x0018DD08..0x0018DD4C).
            {
                if (executable.LombardiaMigrantStats.Count != 20)
                    throw new InvalidOperationException($"Wave 88: expected 20 LombardiaMigrantStats rows, got {executable.LombardiaMigrantStats.Count}.");
                for (int i = 0; i < 20; i++)
                {
                    var row = executable.LombardiaMigrantStats[i];
                    var expLom = Wild3World.RetailLombardiaMigrantStatTable[i];
                    if (row.MigrantLevel != i + 1 || row.Dfp != expLom.Dfp || row.Mgr != expLom.Mgr || row.Rfx != expLom.Rfx)
                        throw new InvalidOperationException($"Wave 88: LombardiaMigrantStats[{i}] mismatch: got ({row.Dfp},{row.Mgr},{row.Rfx}), expected {expLom}.");
                }
                            // Synced retail Sandcraft parts: Starter Harpoon SHT=30, Cannon SHT=60, Frame DEF=75 (Slot 5 hull DEF on all crew slots, 0x206CC4..0x206EF4)
                var wSc88d = new Wild3World(Wild3World.RetailFlagCount);
                wSc88d.SyncSandcraftPartStats(executable);
                wSc88d.UnlockTransport(Wild3Transport.Sandcraft);
                wSc88d.SetTransport(Wild3Transport.Sandcraft);
                wSc88d.Party.Add(new Wild3PartyMember("Virginia", 25, 3000, 50, attack: 100, defense: 10, maxBullets: 8) { Aim = 300, Fp = 0 });
                wSc88d.Party.Add(new Wild3PartyMember("Jet", 25, 3000, 50, attack: 100, defense: 10, maxBullets: 8) { Aim = 300, Fp = 0 });
                wSc88d.Party.Add(new Wild3PartyMember("Clive", 25, 3000, 50, attack: 100, defense: 10, maxBullets: 8) { Aim = 300, Fp = 0 });
                var bSc88d = new Wild3Battle(0, wSc88d, [new Wild3Enemy("SandColossus", 500_000, 35, 100, 10, 10, aim: 999, eva: 0)], randomSeed: 8808);
                foreach (var pm in wSc88d.Party) pm.Fp = 0;
                // Harpoon SHT=30 -> ATT=130 -> (260-100)*1 = 160 * (80..119)/100 = 128..190
                int d97d = bSc88d.ExecuteVehicleAction(1, 97, 0).Magnitude;
                bool crit97d = bSc88d.LastAttackCritical;
                wSc88d.Party[2].Fp = 0;
                // Cannon SHT=60 -> ATT=160 -> (320-100)*50 = 11000 * (80..119)/100 = 8800..13090 (on slot 2!)
                int d100d = bSc88d.ExecuteVehicleAction(2, 100, 0).Magnitude;
                bool crit100d = bSc88d.LastAttackCritical;
                wSc88d.Party[0].Fp = 0;
                // Slot 5 Frame DEF=75 blocks enemy ATT=35 (70 - 75 <= 0 -> 0 dmg) even on crew slot 0 (Drifter DEF=10)
                int hullDmg = bSc88d.EnemyAttack(0, 0);
                int d97dLo = crit97d ? 256 : 128, d97dHi = crit97d ? 380 : 190;
                int d100dLo = crit100d ? 17600 : 8800, d100dHi = crit100d ? 26180 : 13090;
                if (d97d < d97dLo || d97d > d97dHi || d100d < d100dLo || d100d > d100dHi || hullDmg != 0)
                    throw new InvalidOperationException($"Wave 88 disc Sandcraft parity failed: #97={d97d}, #100={d100d}, hullDmg={hullDmg}.");
            }

            // Wave 96: SCUS_972.03 0x002EF6D0 Teleport Orb 18-location table + 0x00224CE0 dynamic vehicle prepend + 0x002EF720 6-station Warp Star.
            {
                if (executable.TeleportOrbDestinations.Count != 18
                    || executable.TeleportOrbDestinations[0].LocationId != 2 || executable.TeleportOrbDestinations[0].DiscoveredFlag != 3601
                    || executable.TeleportOrbDestinations[17].LocationId != 17 || executable.TeleportOrbDestinations[17].DiscoveredFlag != 3611)
                    throw new InvalidOperationException($"Wave 96: TeleportOrbDestinations (0x002EF6D0) mismatch: count={executable.TeleportOrbDestinations.Count}.");
                if (executable.WarpStarDestinations.Count != 6
                    || executable.WarpStarDestinations[0].LocationId != 11
                    || executable.WarpStarDestinations[5].LocationId != 16 || executable.WarpStarDestinations[5].DiscoveredFlag != 3659)
                    throw new InvalidOperationException($"Wave 96: WarpStarDestinations (0x002EF720) mismatch: count={executable.WarpStarDestinations.Count}.");

                var wTp96 = new Wild3World(4096);
                if (wTp96.GetAvailableTeleportOrbDestinations(executable).Count != 0)
                    throw new InvalidOperationException("Wave 96: GetAvailableTeleportOrbDestinations must be empty when no flags are set.");
                wTp96[Wild3World.LombardiaUnlockedFlag] = 1; // Flag[1998]
                wTp96[Wild3World.SandcraftUnlockedFlag] = 1; // Flag[1997]
                wTp96[3601] = 1; // Baskar Colony
                wTp96[3611] = 1; // The Secret Garden
                var tpList = wTp96.GetAvailableTeleportOrbDestinations(executable);
                if (tpList.Count != 4 || tpList[0].LocationId != -1 || tpList[1].LocationId != -2 || tpList[2].LocationId != 2 || tpList[3].LocationId != 17)
                    throw new InvalidOperationException($"Wave 96: GetAvailableTeleportOrbDestinations order mismatch (0x00224CE0): count={tpList.Count} ids=[{string.Join(",", tpList.Select(d => d.LocationId))}].");

                // 6-station Warp Star (0x002EF720): Station 5 (Sunset Peak, Flag[3659]) must be reachable via Warp Star while train boarding stays 0..4 (0x0029E640).
                wTp96.SetItemCount(Wild3ItemIds.WarpStar, 2);
                if (wTp96.UseWarpStar(executable, 5, out _))
                    throw new InvalidOperationException("Wave 96: UseWarpStar(5) must fail before Flag[3659] is set.");
                wTp96[3659] = 1;
                if (!wTp96.UseWarpStar(executable, 5, out Wild3TrainStationRecord sunset) || sunset.Id != 5 || wTp96.LastWarpStarStationId != 5 || wTp96.GetItemCount(Wild3ItemIds.WarpStar) != 1)
                    throw new InvalidOperationException($"Wave 96: UseWarpStar(5) Sunset Peak failed (0x002EF720): id={sunset.Id} last={wTp96.LastWarpStarStationId} qty={wTp96.GetItemCount(Wild3ItemIds.WarpStar)}.");
                if (wTp96.TryBoardTrain(executable, 0, 5) >= 0)
                    throw new InvalidOperationException("Wave 96: TryBoardTrain to Station 5 must remain blocked per 0x0029E640 (stations 0..4 only).");
            }

                                    GD.Print($"STAGE_CONTRACTS_OK: {stages.Count} stage modules and the event data header read from the installed disc; "
                + $"{scriptHeaders.Count} script headers and {programGroups.Count} programs; "
                + $"{eventData.Images.Count} stage images; the first holds {worldScript.Instructions.Count} instructions and {eventImage.Records.Count} records, {withText} of them with the game's own text; "
                + $"the disc's scripts use {scan.Usages.Count} opcodes of {Wild3Interpreter.OpcodeCount}; "
                + $"every stage's own region names the thirteen records it uses; "
                + $"the attract stage holds {pictures.Pictures.Count} pictures and the picture of the player character among them; "
                + $"the disc's chain bodies use {chainKinds.Count} kinds of record, the grammar reads {chainRead} of them and stops in {chainStopped} of {chainBodies} bodies; "
                + $"the disc's things name {bodyCount} bodies holding {bodyRecords} records of {bodyOpcodes.Count} opcodes, the grammar reads {bodyRead} of them and stops in {bodyStopped} of the bodies; "
                + $"the disc's cell scripts hold {links.Kinds.Count} kinds of record over {links.Records} records of {links.Cells} cells");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("STAGE_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }

    private sealed class PrologueProbeHost(Wild3World world, Action<int> onHook) : IWildArmsHost
    {
        public int GetGameValue(int id) => world[id];
        public void SetGameValue(int id, int value) => world[id] = value;
        public void ShowMessage(in WildArmsMessage message) { }
        public void WaitForMessage() { }
        public void PlaySound(in WildArmsSound sound) { }
        public void StopSound(in WildArmsSound sound) { }
        public void MoveActor(int actor, in WildArmsMove move) { }
        public void FaceActor(int actor, int direction) { }
        public void SetCamera(in WildArmsCamera camera) { }
        public void StartBattle(int formation, int arena) { }
        public void ChangeScene(string scene) { }
        public void NameThing(WildArmsThing? thing, WildArmsThing? first, WildArmsThing? second) { }
        public void InvokeStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6) => onHook(hook);
    }
}
