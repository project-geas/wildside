// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the boundary between the script interpreter and the engine: the script libraries name neither Godot nor
/// wol-engine, and the interpreter runs a program, keeps its budget, calls and returns, and stops with a fault that
/// names the interpreter, the opcode, the operands and the script address.
/// </summary>
public partial class BoundaryContracts : Node
{
    public override void _Ready()
    {
        try
        {
            foreach (Type type in new[] { typeof(ScriptMachine), typeof(Wild3Interpreter), typeof(Wild3EventVm) })
            {
                foreach (AssemblyName referenced in type.Assembly.GetReferencedAssemblies())
                {
                    string name = referenced.Name ?? "";
                    if (name.StartsWith("Godot", StringComparison.Ordinal) || name.StartsWith("Wol.Engine", StringComparison.Ordinal))
                        throw new InvalidOperationException($"{type.Assembly.GetName().Name} references {name}; the script libraries name no engine type.");
                }
            }
            if (!typeof(Wild3Interpreter).Assembly.GetReferencedAssemblies().Any(reference => reference.Name == "WildArms.Scripts"))
                throw new InvalidOperationException("The Wild Arms 3 library does not reference the family core: it references "
                    + string.Join(", ", typeof(Wild3Interpreter).Assembly.GetReferencedAssemblies().Select(reference => reference.Name)) + ".");

            // Native wol-engine integration contracts: BattleScene uses wol-engine CommandExecutor and all game scenes
            // route audio through AudioDirector (zero raw AudioStreamPlayer fields).
            if (!typeof(Wol.Engine.Combat.ICombatRules<Wild3Battle, Wol.Games.Wild3.Scenes.Battle.Wild3BattleRoundAction>).IsAssignableFrom(typeof(Wol.Games.Wild3.Scenes.Battle.BattleScene)))
                throw new InvalidOperationException("BattleScene does not implement wol-engine ICombatRules.");
            foreach (Type sceneType in new[]
            {
                typeof(Wol.Games.Wild3.Scenes.Title.TitleSequence),
                typeof(Wol.Games.Wild3.Scenes.Stage.StageScene),
                typeof(Wol.Games.Wild3.Scenes.Battle.BattleScene),
                typeof(Wol.Games.Wild3.Runtime.Wild3Host),
            })
            {
                foreach (FieldInfo f in sceneType.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (f.FieldType == typeof(AudioStreamPlayer))
                        throw new InvalidOperationException($"{sceneType.Name}.{f.Name} uses raw AudioStreamPlayer instead of wol-engine AudioDirector.");
                }
            }
            // Zero synthetic 3D VFX/prop/character primitives in game scenes (all models & VFX must come from the verified retail disc).
            string scenesRoot = ProjectSettings.GlobalizePath("res://scenes");
            if (Directory.Exists(scenesRoot))
            {
                string[] forbiddenPrimitives = ["new TorusMesh", "new SphereMesh", "new PrismMesh", "new BoxMesh", "new CapsuleMesh", "new PlaneMesh", "LoadSfxClip("];
                foreach (string csFile in Directory.EnumerateFiles(scenesRoot, "*.cs", SearchOption.AllDirectories))
                {
                    string src = File.ReadAllText(csFile);
                    foreach (string prim in forbiddenPrimitives)
                        if (src.Contains(prim, StringComparison.Ordinal))
                            throw new InvalidOperationException($"{Path.GetFileName(csFile)} instantiates forbidden synthetic primitive '{prim}'.");
                }
            }

            // A program runs, spends its budget and keeps its place.
            var host = new RecordingHost();
            var opcodes = new ScriptOpcodeTable("contract.stage");
            opcodes.Register(0x10, "set", new ScriptOperandLayout([ScriptOperand.UInt8, ScriptOperand.Int32]), context => context.Variables[context.Reader.ReadByte()] = context.Reader.ReadInt32());
            opcodes.Register(0x11, "call", new ScriptOperandLayout([ScriptOperand.UInt16]), context => context.Call(context.Reader.ReadUInt16()));
            opcodes.Register(0x12, "ret", ScriptOperandLayout.None, context => context.Return());
            opcodes.Register(0x13, "wait", ScriptOperandLayout.None, context => context.Wait());
            // An opcode may be declared before its handler is written: the scanner needs its operands to walk a program.
            opcodes.Declare(0x20, "declared", new ScriptOperandLayout([ScriptOperand.UInt8]));
            var program = new ScriptProgram("contract.stage", "contract", 0x8000_0000, new byte[]
            {
                0x10, 0x00, 0x2A, 0x00, 0x00, 0x00,   // 0: set var[0] = 42
                0x13,                                  // 6: wait
                0x11, 0x12, 0x00,                      // 7: call 0x12 (the subroutine at 18)
                0x10, 0x02, 0x09, 0x00, 0x00, 0x00,   // 10: set var[2] = 9
                0x00, 0x00,                            // 16
                0x10, 0x01, 0x07, 0x00, 0x00, 0x00,   // 18: set var[1] = 7
                0x12,                                  // 24: ret
            }, [0], 0);
            var machine = new ScriptMachine(host, new ScriptVariables(4), opcodes, instructionBudget: 2);
            machine.Start(program);
            machine.Run();
            if (machine.Status != ScriptStatus.Waiting) throw new InvalidOperationException("The program did not wait where it was told to.");
            if (machine.Variables[0] != 42) throw new InvalidOperationException("The program did not store its value.");
            machine.Run();
            if (machine.Variables[1] != 7) throw new InvalidOperationException("The call did not run the subroutine.");
            machine.Run();
            if (machine.Variables[2] != 9) throw new InvalidOperationException("The subroutine did not return.");
            if (machine.Depth != 0) throw new InvalidOperationException("The subroutine call was not left.");

            // A record whose end byte is not the one its opcode declares holds nothing: the machine steps over it
            // and the scanner counts for nothing.
            var ended = new ScriptOpcodeTable("contract.stage");
            ended.Declare(0x00, "empty", new ScriptOperandLayout([ScriptOperand.UInt8, ScriptOperand.UInt8], 0, 0x7F));
            ended.Register(0x10, "set", new ScriptOperandLayout([ScriptOperand.UInt8, ScriptOperand.UInt8], 0, 0x7F),
                context => context.Variables[context.Reader.ReadByte()] = context.Reader.ReadByte());
            var endedProgram = new ScriptProgram("contract.stage", "ended", 0x8000_0000, new byte[]
            {
                0x00, 0x00, 0x00, 0x00,   // 0: a slot that holds nothing
                0x10, 0x00, 0x2A, 0x7F,  // 4: set var[0] = 42
            }, [0], 0);
            var endedMachine = new ScriptMachine(host, new ScriptVariables(2), ended, instructionBudget: 8);
            endedMachine.Start(endedProgram);
            endedMachine.Run();
            if (endedMachine.Variables[0] != 42) throw new InvalidOperationException("The machine did not step over the empty slot.");
            if (endedMachine.Status != ScriptStatus.Finished) throw new InvalidOperationException("The machine did not finish the program.");
            var endedScan = ended.Scan(endedProgram);
            if (!endedScan.Complete) throw new InvalidOperationException("The scan stopped at the empty slot.");
            if (endedScan.Usages.Count != 1 || endedScan.Usages[0].Opcode != 0x10 || endedScan.Usages[0].Count != 1)
                throw new InvalidOperationException("The scan counted the slot that holds nothing.");

            // An opcode the interpreter does not implement stops with the interpreter, the opcode, the operands and
            // the script address.
            var faulting = new ScriptOpcodeTable("contract.stage");
            var fault = new ScriptProgram("contract.stage", "contract", 0x8000_0000, new byte[] { 0x2A, 0x11, 0x22, 0x33 }, [0], 0);
            var faultingMachine = new ScriptMachine(host, new ScriptVariables(2), faulting, instructionBudget: 4);
            faultingMachine.Start(fault);
            try
            {
                faultingMachine.Run();
                throw new InvalidOperationException("An unimplemented opcode did not stop the interpreter.");
            }
            catch (ScriptFaultException caught)
            {
                if (caught.Interpreter != "contract.stage") throw new InvalidOperationException("The fault does not name the interpreter.");
                if (caught.Opcode != 0x2A) throw new InvalidOperationException("The fault does not name the opcode.");
                if (caught.Operands.Length != 3 || caught.Operands[0] != 0x11) throw new InvalidOperationException("The fault does not name the operands.");
                if (caught.Address != 0x8000_0000) throw new InvalidOperationException("The fault does not name the script address.");
            }

            // The scanner lists every opcode the program uses, how often, where it occurs and whether it is implemented.
            var scanned = new ScriptProgram("contract.stage", "scan", 0x8000_0000, new byte[]
            {
                0x10, 0x00, 0x2A, 0x00, 0x00, 0x00,   // 0: set var[0] = 42
                0x13,                                  // 6: wait
                0x10, 0x01, 0x07, 0x00, 0x00, 0x00,   // 7: set var[1] = 7
                0x12,                                  // 13: ret
            }, [0], 0);
            var scan = opcodes.Scan(scanned);
            if (!scan.Complete) throw new InvalidOperationException("The scan did not reach the end of the program.");
            if (scan.Usages.Count != 3) throw new InvalidOperationException($"The scan found {scan.Usages.Count} opcodes, not 3.");
            if (scan.Usages[0].Opcode != 0x10 || scan.Usages[0].Count != 2) throw new InvalidOperationException("The scan does not count the opcodes.");
            if (scan.Usages[0].Addresses.Count != 2 || scan.Usages[0].Addresses[0] != 0x8000_0000 || scan.Usages[0].Addresses[1] != 0x8000_0007)
                throw new InvalidOperationException("The scan does not say where the opcode occurs.");
            if (!scan.Usages[0].Implemented) throw new InvalidOperationException("The scan does not say that the opcode is implemented.");
            if (!scan.EveryOpcodeImplemented) throw new InvalidOperationException("The scan does not say that every opcode is implemented.");

            // An opcode the interpreter has declared but not implemented is listed, and is not implemented.
            var partly = new ScriptProgram("contract.stage", "partly", 0x8000_0000, new byte[] { 0x20, 0x05 }, [0], 0);
            var partlyScan = opcodes.Scan(partly);
            if (!partlyScan.Complete) throw new InvalidOperationException("The scan stopped at an opcode whose operands are known.");
            if (partlyScan.Usages.Count != 1 || partlyScan.Usages[0].Opcode != 0x20) throw new InvalidOperationException("The scan does not list the declared opcode.");
            if (partlyScan.Usages[0].Implemented) throw new InvalidOperationException("The scan says an opcode without a handler is implemented.");
            if (partlyScan.EveryOpcodeImplemented) throw new InvalidOperationException("The scan says every opcode is implemented.");

            // An opcode the interpreter does not know stops the walk, and the scan says where.
            var unknown = new ScriptProgram("contract.stage", "unknown", 0x8000_0000, new byte[]
            {
                0x10, 0x00, 0x2A, 0x00, 0x00, 0x00,
                0x2A,
            }, [0], 0);
            var unknownScan = opcodes.Scan(unknown);
            if (unknownScan.Complete) throw new InvalidOperationException("The scan walked past an opcode it does not know.");
            if (unknownScan.Usages.Count != 2) throw new InvalidOperationException($"The scan found {unknownScan.Usages.Count} opcodes, not 2.");
            if (unknownScan.Usages[1].Opcode != 0x2A) throw new InvalidOperationException("The scan does not list the unknown opcode.");
            if (unknownScan.StoppedAt != 0x8000_0006) throw new InvalidOperationException("The scan does not say where it stopped.");

            // The retail 36-opcode Wild Arms 3 event VM runs expressions (rhs-then-lhs operand order), branches,
            // subroutine calls, text messages, and warps without referencing any engine type.
            var eventVm = new Wild3EventVm();
            var eventHost = new RecordingHost();
            var eventMachine = eventVm.Create(eventHost, 64, 128);
            // var[1] = 10 - 3 (= 7); if (var[1] != 7) jump end; warp(18, 905, 0, 0, 0, 0); ret
            byte[] sampleEvent =
            [
                // 0x00: ASSIGN (rhs: sub(3, 10) -> 0x0B 0x10 0x03 0x00 0x10 0x0A 0x00; lhs: var[1] -> 0x13 0x10 0x01 0x00)
                0x08, 0x0B, 0x10, 0x03, 0x00, 0x10, 0x0A, 0x00, 0x13, 0x10, 0x01, 0x00,
                // 0x0C: JZ (expr: var[1] == 7 -> 0x00 0x10 0x07 0x00 0x13 0x10 0x01 0x00) -> 0x00700025
                0x0B, 0x00, 0x10, 0x07, 0x00, 0x13, 0x10, 0x01, 0x00, 0x25, 0x00, 0x70,
                // 0x18: WARP (18, 905, 0, 0, 0, 0)
                0x10, 0x12, 0x00, 0x89, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                // 0x25: RET
                0x00,
            ];
            var eventProgram = new ScriptProgram(Wild3EventVm.Name, "vm-contract", Wild3EventImage.AddressBase, sampleEvent, [0], 0);
            eventMachine.Start(eventProgram, 0);
            eventMachine.Run();
            if (eventMachine.Variables[1] != 7)
                throw new InvalidOperationException($"Wild3EventVm evaluated 10 - 3 as {eventMachine.Variables[1]}, not 7.");
            if (eventVm.PendingWarp is not { StageModule: 18, MapSlice: 905 })
                throw new InvalidOperationException("Wild3EventVm did not execute the conditional warp.");

            // Campaign state (Wild3World) round-trips deterministically through its binary save boundary.
            var worldA = new Wild3World(64) { Gella = 12345, StageModule = 18, MapSlice = 905 };
            worldA[29] = 7;
            worldA.SetItemCount(0, 5);
            worldA.MigrantLevel = 4;
            worldA.EncounterGauge = 7;
            worldA.Party.Add(new Wild3PartyMember("Virginia", 3, 210, 40, 28, 19, maxBullets: 6) { Hp = 180, Experience = 55, Bullets = 4, Fp = 35 });
            byte[] saved = worldA.SaveToBytes();
            var worldB = new Wild3World(64);
            worldB.LoadFromBytes(saved);
            if (worldB.Gella != 12345 || worldB.StageModule != 18 || worldB.MapSlice != 905 || worldB[29] != 7 || worldB.Party.Count != 1 || worldB.Party[0].Name != "Virginia" || worldB.Party[0].Hp != 180 || worldB.GetItemCount(0) != 5 || worldB.MigrantLevel != 4 || worldB.EncounterGauge != 7 || worldB.Party[0].Bullets != 4 || worldB.Party[0].Fp != 35)
                throw new InvalidOperationException("Wild3World v3 save/load round-trip did not preserve campaign state (Migrant/ECN/ARM/FP).");

            // Turn-based combat (Wild3Battle) operates directly on Wild3World with zero engine dependencies.
            var battle = new Wild3Battle(1, worldB, [new Wild3Enemy("Sand Stag", 50, 12, 5, 100, 60)]);
            battle.PartyAttack(0, 0);
            if (battle.Outcome != Wild3BattleOutcome.Victory)
                throw new InvalidOperationException($"Expected battle victory after 51 damage to 50 HP enemy; got {battle.Outcome}.");
            // the longplay's bonus rate stays x 1.0 for an unhurt party (10:16)
            if (worldB.Gella != 12445)
                throw new InvalidOperationException($"Expected Gella 12445 (the enemy's 100 at the longplay's x 1.0 rate) after victory; got {worldB.Gella}.");

            // Guard and Item healing in Wild3Battle.
            worldB.SetItemCount(0, 2);
            worldB.Party[0].Hp = 100;
            var battle2 = new Wild3Battle(2, worldB, [new Wild3Enemy("Balloon", 200, 20, 4, 50, 40)]);
            battle2.PartyGuard(0);
            int guardedDmg = battle2.EnemyAttack(0, 0);
            battle2.TickEndOfRoundStatusDurations();
            int unguardedDmg = battle2.EnemyAttack(0, 0);
            if (guardedDmg >= unguardedDmg)
                throw new InvalidOperationException($"Guard did not reduce damage: guarded={guardedDmg}, unguarded={unguardedDmg}.");
            // Wild Arms 3 Force Points (FP) and ARM Bullets / Reload.
            worldB.Party[0].Fp = Math.Max(worldB.Party[0].Fp, 25);
            int fpBefore = worldB.Party[0].Fp;
            int arcDmg = battle2.PartyArcana(0, 0, 25);
            if (arcDmg <= 0 || worldB.Party[0].Fp != fpBefore - 25) throw new InvalidOperationException("PartyArcana did not spend FP and deal damage.");
            worldB.Party[0].Bullets = 0;
            if (battle2.PartyAttack(0, 0) != 0) throw new InvalidOperationException("PartyAttack fired with 0 ARM bullets.");
            if (!battle2.PartyReload(0) || worldB.Party[0].Bullets != worldB.Party[0].MaxBullets)
                throw new InvalidOperationException("PartyReload did not refill ARM bullets.");
            int healedHp = battle2.PartyUseItem(0, 0);
            if (healedHp <= 0 || worldB.GetItemCount(0) != 1)
                throw new InvalidOperationException("Heal Berry did not heal and decrement item count.");

            // Wild3EventVm bound to Wild3World mutates Gella (0x21), Items (0x26), and Tools (0x2A) per SCUS_972.03 (0x171FD0, 0x1722B0, 0x172310).
            var unifiedVm = new Wild3EventVm(worldB);
            var unifiedMachine = unifiedVm.Create(eventHost, 16, 64);
            int item0Before = worldB.GetItemCount(0);
            // ASSIGN Gella = 500; ASSIGN 0x26(-1) = 0 (+1 Heal Berry); ASSIGN tool[0] = 3 (retail's 0x2A writer hands the boomerang over); RET
            byte[] unifiedCode =
            [
                0x08, 0x10, 0xF4, 0x01, 0x21,
                0x08, 0x10, 0x00, 0x00, 0x26, 0x10, 0xFF, 0xFF,
                0x08, 0x10, 0x03, 0x00, 0x2A, 0x10, 0x00, 0x00,
                0x00,
            ];
            unifiedMachine.Start(new ScriptProgram(Wild3EventVm.Name, "unified", Wild3EventImage.AddressBase, unifiedCode, [0], 0), 0);
            unifiedMachine.Run();
            if (worldB.Gella != 500 || worldB.GetItemCount(0) != item0Before + 1)
                throw new InvalidOperationException($"Wild3EventVm did not mutate Wild3World directly: Gella={worldB.Gella}, Item[0]={worldB.GetItemCount(0)}.");
            if (worldB.ToolInSlot(1, 0) != 3 || worldB.ToolInSlot(0, 0) != -1)
                throw new InvalidOperationException("Assigning tool 3 through tag 0x2A must put the boomerang in Jet's first slot and leave the rest empty.");

            // Shift-JIS 2-byte event text decoding: 0x8163 ("...") and 0x8260 ("A") and 0x8149 ("!").
            var sjisHost = new RecordingHost();
            var sjisVm = new Wild3EventVm();
            var sjisMachine = sjisVm.Create(sjisHost, 16, 64);
            byte[] sjisCode = [0x06, 0x82, 0x60, 0x81, 0x63, 0x81, 0x49, 0x00, 0x00];
            sjisMachine.Start(new ScriptProgram(Wild3EventVm.Name, "sjis", Wild3EventImage.AddressBase, sjisCode, [0], 0), 0);
            sjisMachine.Run();
            if (sjisHost.Messages.Count != 1 || sjisHost.Messages[0].Text != "A...!")
                throw new InvalidOperationException($"Shift-JIS event text decoded to \"{(sjisHost.Messages.Count > 0 ? sjisHost.Messages[0].Text : "")}\", not \"A...!\".");

            // Inline retail dialogue colour (0x16 + digit) & accumulator substitution (0x02 + slot): "500 Gella!".
            var tagHost = new RecordingHost();
            var tagVm = new Wild3EventVm();
            var tagMachine = tagVm.Create(tagHost, 16, 64);
            byte[] tagCode =
            [
                0x08, 0x10, 0xF4, 0x01, 0x11, // ASSIGN acc = 500
                0x06, 0x16, 0x33, 0x02, 0x31, 0x20, 0x47, 0x65, 0x6C, 0x6C, 0x61, 0x16, 0x31, 0x21, 0x00,
                0x00,
            ];
            tagMachine.Start(new ScriptProgram(Wild3EventVm.Name, "tags", Wild3EventImage.AddressBase, tagCode, [0], 0), 0);
            tagMachine.Run();
            if (tagHost.Messages.Count != 1 || tagHost.Messages[0].Text != "500 Gella!")
                throw new InvalidOperationException($"Inline dialogue tags decoded to \"{(tagHost.Messages.Count > 0 ? tagHost.Messages[0].Text : "")}\", not \"500 Gella!\".");

            // Wild Arms 3 Force Abilities (Gatling & Mystic), RFX turn order, 100% drop roll, and ARM Upgrade.
            worldB.Gella = 500;
            int spentUpgrade = worldB.UpgradeArm(0);
            if (spentUpgrade != 100 || worldB.Party[0].ArmUpgradeLevel != 1 || worldB.Party[0].MaxBullets != 7)
                throw new InvalidOperationException("Wild3World.UpgradeArm did not spend Gella and upgrade ARM.");
            worldB.Party[0].Hp = 50;
            worldB.SetItemCount(0, 2);
            var dropBattle = new Wild3Battle(98, worldB, [new Wild3Enemy("Gob", 80, 10, 10, 1, 2, level: 1, reflex: 17, dropItemId: 7, dropRate: 100)], randomSeed: 1);
            var turnOrder = dropBattle.GetTurnOrder();
            if (turnOrder.Count != 2 || !turnOrder[0].IsParty)
                throw new InvalidOperationException("GetTurnOrder did not sort faster RFX party member ahead of Gob.");
            worldB.Party[0].Fp = 50;
            int mysticHeal = dropBattle.PartyMystic(0, 0, 25);
            if (mysticHeal <= 0 || worldB.Party[0].Hp != worldB.Party[0].MaxHp)
                throw new InvalidOperationException("PartyMystic did not heal party with Heal Berry.");
            int gatlingDmg = dropBattle.PartyGatling(0, 0, 25);
            if (gatlingDmg <= 0 || dropBattle.Outcome != Wild3BattleOutcome.Victory || dropBattle.DroppedItems.Count != 1 || dropBattle.DroppedItems[0] != 7)
                throw new InvalidOperationException($"PartyGatling / retail drop failed: dmg={gatlingDmg}, outcome={dropBattle.Outcome}, drops={dropBattle.DroppedItems.Count}.");

            // Round 3: Guardian Mediums, Summon (100 FP, 2x Elemental Weakness), Steal, Status/Poison/Revive, PlayTime v5 save.
            worldB.PlayTimeSeconds = 123.5;
            worldB.EquipMedium(0, 1); // Moor Gault (Fire)
            worldB.Party[0].Status = Wild3Status.Poison;
            byte[] savedV5 = worldB.SaveToBytes();
            var worldC = new Wild3World(64) { ExperienceTable = [100, 300, 600, 1000, 1500, 2100] };
            worldC.LoadFromBytes(savedV5);
            if (worldC.Party[0].EquippedMediumId != 1 || worldC.Party[0].Status != Wild3Status.Poison || Math.Abs(worldC.PlayTimeSeconds - 123.5) > 0.01)
                throw new InvalidOperationException("Wild3World v5 save/load did not preserve Guardian Medium, Status, and PlayTime.");

            worldC.SetItemCount(Wild3ItemIds.Antidote, 1);
            if (!worldC.CureMemberStatus(0) || worldC.Party[0].Status != Wild3Status.None)
                throw new InvalidOperationException("CureMemberStatus did not cure Poison.");
            worldC.Party[0].Hp = 0;
            worldC.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
            if (!worldC.ReviveMember(0) || worldC.Party[0].Hp <= 0)
                throw new InvalidOperationException("ReviveMember did not revive KO'd party member.");

            var elemBattle = new Wild3Battle(
                10,
                worldC,
                [
                    new Wild3Enemy("Ice Wolf", 120, 14, 10, 50, 200, level: 5, magic: 20, stealItemId: 1, stealRate: 100, weakElement: Wild3Element.Fire),
                    new Wild3Enemy("Ice Cub", 80, 10, 8, 30, 150, level: 4, magic: 12, weakElement: Wild3Element.Fire),
                ],
                randomSeed: 2);
            int stolen = elemBattle.PartySteal(0, 0);
            if (stolen != 1) throw new InvalidOperationException($"PartySteal did not steal item 1 (got {stolen}).");
            int magHit = elemBattle.EnemyMagicAttack(0, 0);
            if (magHit <= 0) throw new InvalidOperationException("EnemyMagicAttack did not deal magic damage.");
            worldC.Party[0].Fp = 100;
            worldC.Party[0].Experience = worldC.ExperienceTable[Math.Clamp(worldC.Party[0].Level - 1, 0, worldC.ExperienceTable.Count - 1)] - 1;
            int sumDmg = elemBattle.PartySummonGuardian(0);
            if (sumDmg <= 0 || elemBattle.Outcome != Wild3BattleOutcome.Victory || elemBattle.LastGainedExp != 350 || elemBattle.LeveledUpMembers.Count == 0)
                throw new InvalidOperationException($"Guardian Summon / Victory summary failed: sumDmg={sumDmg}, outcome={elemBattle.Outcome}, exp={elemBattle.LastGainedExp}.");

            // Round 4: Personal Skills (PS Points), Wild3Shop Buy/Sell, Lock On, Extension, Analyze, Gimel Coin Retry, Migrant Seal, Radar Discovery (save v6).
            if (worldC.Party[0].PsPoints <= 0)
                throw new InvalidOperationException("Level-up did not award PS Points.");
            int maxHpBeforePs = worldC.Party[0].MaxHp;
            if (!worldC.LearnPersonalSkill(0, Wild3PersonalSkill.HpUp) || worldC.Party[0].MaxHp != maxHpBeforePs + 15)
                throw new InvalidOperationException("LearnPersonalSkill(HpUp) did not spend PS Point and increase MaxHp.");
            worldC.Party[0].PsPoints += 2;
            worldC.LearnPersonalSkill(0, Wild3PersonalSkill.FpAdvance);
            worldC.LearnPersonalSkill(0, Wild3PersonalSkill.Counter);

            worldC.AddMigrantSeal();
            if (worldC.MigrantLevel < 2 || worldC.EncounterGauge != 10)
                throw new InvalidOperationException("AddMigrantSeal did not raise MigrantLevel and refill ECN.");
            if (!worldC.DiscoverLocation(12) || !worldC.IsLocationDiscovered(12))
                throw new InvalidOperationException("DiscoverLocation did not mark Filgaia location 12.");

            var shop = Wild3Shop.CreateDefaultTownShop();
            worldC.Gella = 1000;
            worldC.SetItemCount(Wild3ItemIds.GimelCoin, 0);
            if (!shop.Buy(worldC, 4, 1) || worldC.GetItemCount(Wild3ItemIds.GimelCoin) != 1 || worldC.Gella != 500)
                throw new InvalidOperationException("Wild3Shop.Buy(Gimel Coin) did not spend 500 Gella and add Gimel Coin.");
            int soldGella = shop.Sell(worldC, Wild3ItemIds.HealBerry, 1);
            if (soldGella != 25)
                throw new InvalidOperationException($"Wild3Shop.Sell(Heal Berry) earned {soldGella}, expected 25.");

            byte[] savedV6 = worldC.SaveToBytes();
            var worldD = new Wild3World(64);
            worldD.LoadFromBytes(savedV6);
            if (worldD.Party[0].HpUpRank != 1 || worldD.Party[0].FpAdvanceRank != 1 || worldD.Party[0].CounterRank != 1 || !worldD.IsLocationDiscovered(12))
                throw new InvalidOperationException("Wild3World v6 save/load did not preserve Personal Skills and DiscoveredLocations.");

            var forceBattle = new Wild3Battle(
                20,
                worldD,
                [
                    new Wild3Enemy("Boss", 5000, 999, 10, 100, 100, level: 10, weakElement: Wild3Element.Fire),
                    new Wild3Enemy("Add", 3000, 10, 10, 50, 50, level: 8, weakElement: Wild3Element.Fire),
                ],
                randomSeed: 3);
            if (forceBattle.AnalyzeEnemy(0) is not { Name: "Boss", WeakElement: Wild3Element.Fire })
                throw new InvalidOperationException("AnalyzeEnemy did not return retail enemy stats & weakness.");
            worldD.Party[0].Bullets = worldD.Party[0].MaxBullets;
            worldD.Party[0].Fp = 50;
            int lockDmg = forceBattle.PartyLockOn(0, 0, 25);
            int extDmg = forceBattle.PartyExtension(0, 25);
            if (lockDmg <= 0 || extDmg <= 0)
                throw new InvalidOperationException($"PartyLockOn ({lockDmg}) or PartyExtension ({extDmg}) failed.");
            forceBattle.EnemyAttack(0, 0);
            if (forceBattle.Outcome != Wild3BattleOutcome.Defeat)
                throw new InvalidOperationException("Expected Defeat from 999 ATP boss.");
            if (!forceBattle.RetryWithGimelCoin() || forceBattle.Outcome != Wild3BattleOutcome.Ongoing || worldD.Party[0].Hp != worldD.Party[0].MaxHp)
                throw new InvalidOperationException("RetryWithGimelCoin did not spend Gimel Coin and revive party.");

            // Round 5: ARM 4-stat tuning, Gears, Transport, Bestiary, Inn Rest, Full Carrot, Accelerator, Valiant, Boss no-escape, save v7.
            worldD.Gella = 2000;
            if (worldD.UpgradeArmStat(0, Wild3ArmStat.Hit) <= 0 || worldD.UpgradeArmStat(0, Wild3ArmStat.Weight) <= 0)
                throw new InvalidOperationException("UpgradeArmStat(Hit/Weight) failed.");
            worldD.EquipGear(0, Wild3ItemIds.SheriffStar);
            worldD.UnlockTransport(Wild3Transport.Horse);
            if (!worldD.SetTransport(Wild3Transport.Horse) || worldD.TransportSpeedMultiplier < 1.5f)
                throw new InvalidOperationException("Transport unlock/mount (Horse) failed.");
            worldD.Party[0].Hp = 10;
            worldD.Party[0].Status = Wild3Status.Poison;
            if (!worldD.RestAtInn(50) || worldD.Party[0].Hp != worldD.Party[0].MaxHp || worldD.Party[0].Status != Wild3Status.None)
                throw new InvalidOperationException("RestAtInn did not restore HP and clear Status.");
            if (!worldD.HasDefeatedMonster(10) || worldD.DefeatedMonsterCount < 1)
                throw new InvalidOperationException("Bestiary did not record defeated monster 10.");

            byte[] savedV7 = worldD.SaveToBytes();
            var worldE = new Wild3World(64);
            worldE.LoadFromBytes(savedV7);
            if (worldE.Party[0].EquippedGearId != Wild3ItemIds.SheriffStar || worldE.ActiveTransport != Wild3Transport.Horse || !worldE.HasDefeatedMonster(10))
                throw new InvalidOperationException("Wild3World v7 save/load did not preserve Gear, Transport, and Bestiary.");

            // Armordrake's DEF 187 asks the strength of the party that meets it: the retail attack is ATT x 2 - DEF
            worldE.SetTransport(Wild3Transport.Foot);
            int openingAttack = worldE.Party[0].Attack;
            worldE.Party[0].Attack = 200;
            var bossBattle = new Wild3Battle(8, worldE, [new Wild3Enemy("Armordrake", 7000, 149, 187, 0, 0, level: 29, reflex: 84)], randomSeed: 5);
            if (!bossBattle.IsBossBattle || bossBattle.Escape())
                throw new InvalidOperationException("Boss battle (Armordrake) allowed Escape.");
            worldE.SetItemCount(Wild3ItemIds.FullCarrot, 1);
            if (!bossBattle.PartyUseCarrot(0, Wild3ItemIds.FullCarrot) || worldE.Party[0].Fp != 100)
                throw new InvalidOperationException("Full Carrot did not raise FP to 100.");
            if (!bossBattle.PartyAccelerator(0, 25) || !bossBattle.GetTurnOrder()[0].IsParty)
                throw new InvalidOperationException("PartyAccelerator did not grant priority turn order.");
            worldE.Party[0].Hp = 50;
            int valDmg = bossBattle.PartyValiant(0, 0, 50);
            if (valDmg <= 100)
                throw new InvalidOperationException($"PartyValiant missing-HP damage too low ({valDmg}).");

            // Round 6: Finest Arts (100 FP & 0 bullets), Replay (50 FP), Heal/Protect Arcana, Status infliction & Paralysis, Migrant Seal item, FastTravel, SwapPartyMembers, SaveSummary.
            worldE.Party[0].Fp = 100;
            int healArc = bossBattle.PartyHealArcana(0, 0, 15);
            if (healArc <= 0) throw new InvalidOperationException("PartyHealArcana did not restore HP.");
            if (!bossBattle.PartyProtectArcana(0, 20) || !bossBattle.PartyProtected)
                throw new InvalidOperationException("PartyProtectArcana did not activate PartyProtected.");
            worldE.Party[0].Bullets = 2;
            worldE.Party[0].Fp = 50;
            int repDmg = bossBattle.PartyReplay(0, 0, 50);
            if (repDmg <= 0 || worldE.Party[0].Bullets != 0)
                throw new InvalidOperationException($"PartyReplay failed: dmg={repDmg}, bullets={worldE.Party[0].Bullets}.");
            worldE.Party[0].Attack = openingAttack;
            worldE.Party[0].Fp = 100;
            int finestDmg = bossBattle.PartyFinestArts(0, 0);
            if (finestDmg <= 0 || worldE.Party[0].Fp != 0)
                throw new InvalidOperationException($"PartyFinestArts failed: dmg={finestDmg}.");

            // Gear immunity (Sheriff Star blocks Paralysis); unequipping lets Paralysis apply and skip PartyAttack.
            if (bossBattle.EnemyInflictStatus(0, 0, Wild3Status.Paralysis))
                throw new InvalidOperationException("Sheriff Star did not block Paralysis.");
            worldE.EquipGear(0, -1);
            if (!bossBattle.EnemyInflictStatus(0, 0, Wild3Status.Paralysis))
                throw new InvalidOperationException("EnemyInflictStatus did not inflict Paralysis when unequipped.");
            worldE.Party[0].Bullets = 3;
            if (bossBattle.PartyAttack(0, 0) != 0)
                throw new InvalidOperationException("Paralyzed party member was allowed to shoot.");

            // Migrant Seal item, FastTravel, SwapPartyMembers, and non-mutating ReadSaveSummary.
            int migBefore = worldE.MigrantLevel;
            worldE.SetItemCount(Wild3ItemIds.MigrantSeal, 1);
            if (!worldE.UseMigrantSealItem() || worldE.MigrantLevel != migBefore + 1 || worldE.GetItemCount(Wild3ItemIds.MigrantSeal) != 0)
                throw new InvalidOperationException("UseMigrantSealItem did not consume item 95 and raise MigrantLevel.");
            if (!worldE.FastTravelTo(18, 905, 12) || worldE.FastTravelTo(18, 905, 63))
                throw new InvalidOperationException("FastTravelTo did not enforce Radar location discovery.");
            worldE.Party.Add(new Wild3PartyMember("Jet", 2, 190, 30, 25, 15));
            if (!worldE.SwapPartyMembers(0, 1) || worldE.Party[0].Name != "Jet")
                throw new InvalidOperationException("SwapPartyMembers did not reorder party formation.");
            if (Wild3World.ReadSaveSummary(worldE.SaveToBytes()) is not { LeaderName: "Jet", StageModule: 18 })
                throw new InvalidOperationException("Wild3World.ReadSaveSummary did not preview save metadata.");

            // Round 7: Null/Absorb affinities, EX File Keys, Secret Garden, Sandcraft upgrades, Lucky/Gella Cards, Preemptive/Ambush, EnemyAttackAll, save v8.
            worldE.AwardExFileKey(2);
            worldE.Gella = 1000;
            if (worldE.UpgradeSandcraft(true) != 300 || worldE.SandcraftCannonLevel != 1)
                throw new InvalidOperationException("UpgradeSandcraft(cannon) failed.");
            worldE.SetItemCount(Wild3ItemIds.HealBerry, 2);
            if (!worldE.PlantBerry(0, Wild3ItemIds.HealBerry))
                throw new InvalidOperationException("PlantBerry(0) failed.");
            for (int g = 0; g < 3; g++) worldE.AdvanceGardenGrowth();
            if (worldE.ReadyGardenPlots != 1 || worldE.HarvestBerry(0) != Wild3ItemIds.HealBerry || worldE.GetItemCount(Wild3ItemIds.HealBerry) != 3)
                throw new InvalidOperationException("Secret Garden growth/harvest failed.");

            byte[] savedV8 = worldE.SaveToBytes();
            var worldF = new Wild3World(64);
            worldF.LoadFromBytes(savedV8);
            if (worldF.ExFileKeys != 2 || worldF.SandcraftCannonLevel != 1)
                throw new InvalidOperationException("Wild3World v8 save/load did not preserve EX File Keys and Sandcraft upgrades.");

            // Absorb heals enemy; Null deals 0; Preemptive grants +25 FP on foot (SCUS_972.03 0x16DAE4 suppresses Horseback/Vehicle/Boss); Lucky/Gella Cards double rewards; EnemyAttackAll hits all allies.
            worldF.SetTransport(Wild3Transport.Foot);
            var aff = new Wild3ElementAffinities(Light: Wild3Affinity.Absorb, Dark: Wild3Affinity.Null);
            var lep = new Wild3Enemy("Leprechaun", 200, 10, 5, 100, 100, level: 5, affinities: aff) { Hp = 100 };
            var cardBattle = new Wild3Battle(121, worldF, [lep], randomSeed: 7, initiative: Wild3EncounterInitiative.Preemptive);
            if (worldF.Party[0].Fp < 25)
                throw new InvalidOperationException("Preemptive initiative did not grant +25 FP.");
            worldF.Party[0].Fp = 50;
            int nullDmg = cardBattle.PartyArcana(0, 0, 25, Wild3Element.Dark);
            if (nullDmg != 0 || lep.Hp != 100)
                throw new InvalidOperationException("Null affinity did not negate Dark Arcana damage.");
            int absDmg = cardBattle.PartyArcana(0, 0, 25, Wild3Element.Light);
            if (absDmg != 0 || lep.Hp <= 100)
                throw new InvalidOperationException("Absorb affinity did not heal Leprechaun on Light Arcana.");
            int allHit = cardBattle.EnemyAttackAll(0);
            if (allHit <= 0)
                throw new InvalidOperationException("EnemyAttackAll did not hit living party members.");
            worldF.SetItemCount(Wild3ItemIds.LuckyCard, 1);
            worldF.SetItemCount(Wild3ItemIds.GellaCard, 1);
            if (!cardBattle.PartyUseLuckyCard(0) || !cardBattle.PartyUseGellaCard(0))
                throw new InvalidOperationException("LuckyCard / GellaCard failed to activate.");
            lep.Hp = 1;
            worldF.Party[0].Bullets = 3;
            worldF.Party[0].Status = Wild3Status.None;
            cardBattle.PartyAttack(0, 0);
            if (cardBattle.Outcome != Wild3BattleOutcome.Victory || cardBattle.LastGainedExp < 200 || cardBattle.LastGainedGella < 200)
                throw new InvalidOperationException($"Lucky/Gella Card 2x rewards failed: exp={cardBattle.LastGainedExp}, gella={cardBattle.LastGainedGella}.");

            // Round 8: Prologues -> Chapter 1, Wanted Bounties, Nectar/Ambrosia, PartyFocus, ForceLevel, Analyzed flag, EventVM 0x2A, save v9.
            for (int ch = 0; ch < 4; ch++) worldF.CompletePrologue(ch);
            if (worldF.CurrentChapter != 1 || worldF.CompletedPrologues != 0x0F)
                throw new InvalidOperationException($"Prologue completion did not advance to Chapter 1 (ch={worldF.CurrentChapter}, mask={worldF.CompletedPrologues}).");
            int exBeforeBounty = worldF.ExFileKeys;
            if (!worldF.ClaimBounty(0, 121, 500) || worldF.ClaimBounty(0, 121, 500) || worldF.ExFileKeys != exBeforeBounty + 1)
                throw new InvalidOperationException("ClaimBounty failed or allowed double claim.");

            byte[] savedV9 = worldF.SaveToBytes();
            var worldG = new Wild3World(64);
            worldG.LoadFromBytes(savedV9);
            if (worldG.CurrentChapter != 1 || worldG.CompletedPrologues != 0x0F || worldG.ClaimedBounties != 1UL)
                throw new InvalidOperationException("Wild3World v9 save/load did not preserve Chapter, Prologues, and ClaimedBounties.");

            var ambBattle = new Wild3Battle(5, worldG, [new Wild3Enemy("Slime", 100, 10, 5, 10, 10)]);
            worldG.Party[0].Fp = 10;
            ambBattle.PartyFocus(0);
            if (worldG.Party[0].Fp != 45 || worldG.Party[0].ForceLevel != 1)
                throw new InvalidOperationException($"PartyFocus / ForceLevel mismatch: FP={worldG.Party[0].Fp}, FLv={worldG.Party[0].ForceLevel}.");
            worldG.Party[0].Hp = 10;
            worldG.Party[0].Status = Wild3Status.Poison;
            worldG.SetItemCount(Wild3ItemIds.Ambrosia, 1);
            int ambHeal = ambBattle.PartyUseItem(Wild3ItemIds.Ambrosia, 0);
            if (ambHeal <= 0 || worldG.Party[0].Hp != worldG.Party[0].MaxHp || worldG.Party[0].Status != Wild3Status.None)
                throw new InvalidOperationException("Ambrosia did not restore full party HP and cure status.");
            ambBattle.AnalyzeEnemy(0);
            if (!ambBattle.Enemies[0].Analyzed)
                throw new InvalidOperationException("AnalyzeEnemy did not mark enemy as Analyzed.");

            // Round 9: VIT post-battle auto-recovery, Luck, Fragile/Quick Arcana, Treasure Chests, EX New Game+, save v10.
            if (!worldG.OpenChest(7, Wild3ItemIds.HealBerry, 2) || worldG.OpenChest(7, Wild3ItemIds.HealBerry, 2) || !worldG.IsChestOpened(7) || worldG.OpenedChestCount != 1)
                throw new InvalidOperationException("OpenChest failed or allowed double-open.");
            worldG.Party[0].Luck = Wild3Luck.Best;
            worldG.Party[0].Vit = 100;
            worldG.Party[0].Hp = worldG.Party[0].MaxHp / 2;
            var vitBattle = new Wild3Battle(30, worldG, [new Wild3Enemy("Cactus", 10, 5, 40, 20, 20, reflex: 20)]);
            worldG.Party[0].Fp = 60;
            if (!vitBattle.PartyFragileArcana(0, 0, 20) || !vitBattle.Enemies[0].DefenseHalved)
                throw new InvalidOperationException("PartyFragileArcana did not halve enemy defense.");
            if (!vitBattle.PartyQuickArcana(0, 0, 20))
                throw new InvalidOperationException("PartyQuickArcana did not haste party member.");
            worldG.Party[0].Bullets = 3;
            vitBattle.PartyAttack(0, 0);
            if (vitBattle.Outcome != Wild3BattleOutcome.Victory || worldG.Party[0].Hp != worldG.Party[0].MaxHp || worldG.Party[0].Vit >= 100)
                throw new InvalidOperationException($"VIT post-battle auto-recovery failed: HP={worldG.Party[0].Hp}/{worldG.Party[0].MaxHp}, VIT={worldG.Party[0].Vit}.");

            byte[] savedV10 = worldG.SaveToBytes();
            var worldH = new Wild3World(64);
            worldH.LoadFromBytes(savedV10);
            if (worldH.Party[0].Luck != Wild3Luck.Best || worldH.Party[0].Vit != worldG.Party[0].Vit || !worldH.IsChestOpened(7))
                throw new InvalidOperationException("Wild3World v10 save/load did not preserve VIT, Luck, and OpenedChests.");

            int ngpGella = worldH.Gella;
            int ngpKeys = worldH.ExFileKeys;
            worldH.StartNewGamePlus();
            if (worldH.CurrentChapter != 0 || worldH.OpenedChestCount != 0 || worldH.Gella != ngpGella || worldH.ExFileKeys != ngpKeys)
                throw new InvalidOperationException("StartNewGamePlus did not reset story/chests while preserving Gella and EX File Keys.");

            // 100-item parity contract: full PS tree, ARM refund, Telepath Towers, Abyss, Puzzles, Horse/Lombardia, Camp Tent, Black Market/Gear shops, v11 FNV-1a checksum.
            worldH.Gella = 10000;
            worldH.Party[0].PsPoints = 10;
            foreach (Wild3PersonalSkill ps in new[] { Wild3PersonalSkill.Attacker, Wild3PersonalSkill.Defender, Wild3PersonalSkill.Sorcery, Wild3PersonalSkill.Resister, Wild3PersonalSkill.Initiative, Wild3PersonalSkill.StatusLock, Wild3PersonalSkill.GreenThumb, Wild3PersonalSkill.GellaBoost, Wild3PersonalSkill.ExpBoost, Wild3PersonalSkill.ClearMind })
                if (!worldH.LearnPersonalSkill(0, ps)) throw new InvalidOperationException($"LearnPersonalSkill({ps}) failed.");
            for (int t = 0; t < 10; t++) worldH.ClearTelepathTower(t);
            worldH.ClearAbyssFloor(100);
            worldH.SolvePuzzle(0);
            if (worldH.UpgradeHorse() <= 0 || worldH.UpgradeLombardia() <= 0)
                throw new InvalidOperationException("Horse / Lombardia upgrade failed.");
            worldH.SetItemCount(Wild3ItemIds.HealBerry, 2);
            if (!worldH.UseCampTent()) throw new InvalidOperationException("UseCampTent failed.");
            worldH.UpgradeArmStat(0, Wild3ArmStat.Shot);
            if (worldH.RefundArmUpgrades(0) <= 0) throw new InvalidOperationException("RefundArmUpgrades failed.");

            var bmShop = Wild3Shop.CreateBlackMarketShop();
            var gearShop = Wild3Shop.CreateGearShop();
            if (!bmShop.Buy(worldH, 0, 1) || !gearShop.Buy(worldH, 0, 1))
                throw new InvalidOperationException("BlackMarket / Gear shop buy failed.");

            byte[] v11 = worldH.SaveToBytes();
            var worldI = new Wild3World(64);
            worldI.LoadFromBytes(v11);
            if (worldI.AbyssFloorsCleared != 100 || worldI.ClearedTelepathTowers != 0x3FF || worldI.SolvedPuzzles != 1)
                throw new InvalidOperationException("Wild3World v11 save/load did not preserve Abyss, Telepath Towers, and Puzzles.");
            byte[] corrupted = (byte[])v11.Clone();
            corrupted[30] ^= 0xFF;
            bool rejectedCorrupt = false;
            try { worldI.LoadFromBytes(corrupted); } catch (System.IO.InvalidDataException) { rejectedCorrupt = true; }
            if (!rejectedCorrupt) throw new InvalidOperationException("Wild3World v11 checksum failed to reject corrupted save payload.");

            // Full Arcana, Force, Status, and Enemy AI contract.
            var fullBattle = new Wild3Battle(50, worldI, [new Wild3Enemy("Golem", 2000, 30, 30, 100, 100, magic: 30, magicDefense: 20, reflex: 40)]);
            worldI.Party[0].Fp = 100;
            worldI.Party[0].Bullets = 6;
            if (!fullBattle.PartyShieldArcana(0) || !fullBattle.PartyFeebleMindArcana(0, 0) || !fullBattle.PartySlowArcana(0, 0) || !fullBattle.PartyDispelArcana(0, 0))
                throw new InvalidOperationException("Support/Debuff Arcana suite failed.");
            worldI.Party[0].Fp = 100;
            if (fullBattle.PartyFireArcana(0, 0) <= 0 || fullBattle.PartyWaterArcana(0, 0) <= 0 || fullBattle.PartyWindArcana(0, 0) <= 0 || fullBattle.PartyEarthArcana(0, 0) <= 0)
                throw new InvalidOperationException("Elemental Arcana suite failed.");
            worldI.Party[0].Fp = 100;
            if (fullBattle.PartyLifeDrain(0, 0) <= 0 || fullBattle.PartyGravity(0, 0) <= 0 || fullBattle.PartyPierceShot(0, 0) <= 0 || fullBattle.PartyScatterShot(0) <= 0)
                throw new InvalidOperationException("Advanced Force/ARM shots failed.");
            worldI.Party[0].Fp = 100;
            if (!fullBattle.PartyHyper(0) || fullBattle.PartyDivide(0) <= 0 || !fullBattle.PartyFullGuard(0))
                throw new InvalidOperationException("Hyper / Divide / FullGuard failed.");
            if (fullBattle.EnemyRegenerate(0) <= 0 || !fullBattle.EnemyCharge(0) || fullBattle.EnemyDrainAttack(0, 0) <= 0 || fullBattle.EnemyMagicAll(0) <= 0)
                throw new InvalidOperationException("Enemy AI Regen/Charge/Drain/MagicAll failed.");
            worldI.Party[0].Status = Wild3Status.Confusion;
            worldI.SetItemCount(Wild3ItemIds.Pinwheel, 1);
            if (!fullBattle.PartyCureStatusItem(Wild3ItemIds.Pinwheel, 0) || worldI.Party[0].Status != Wild3Status.None)
                throw new InvalidOperationException("PartyCureStatusItem(Pinwheel) did not cure Confusion.");
            worldI.SetItemCount(Wild3ItemIds.TeleportOrb, 1);
            if (!fullBattle.PartyEscapeWithTeleportOrb() || fullBattle.Outcome != Wild3BattleOutcome.Escaped)
                throw new InvalidOperationException("PartyEscapeWithTeleportOrb failed.");

            // 100-item Round 2 contract: 3-Medium slots, EX File unlocks, retail items, PS Respec, Completion%, Crossfire, Cover, Reinforcements, Element Shift, Horseback, save v12.
            worldI.EquipMediumSlot(0, 0, 0); // Schturdark
            worldI.EquipMediumSlot(0, 1, 1); // Moor Gault
            worldI.EquipMediumSlot(0, 2, 2); // Fengalon
            var medBonus = Wild3World.TotalMediumBonus(worldI.Party[0]);
            if (medBonus.Atp != 16 || medBonus.Rfx != 16)
                throw new InvalidOperationException($"3-Medium stacked bonus mismatch: ATP={medBonus.Atp}, RFX={medBonus.Rfx}.");
            worldI.AwardExFileKey(1);
            if (!worldI.UnlockExExtra(Wild3ExUnlock.SoundTest) || !worldI.UnlockedExExtras.HasFlag(Wild3ExUnlock.SoundTest))
                throw new InvalidOperationException("UnlockExExtra(SoundTest) failed.");
            worldI.SetItemCount(Wild3ItemIds.LvlApple, 1);
            worldI.SetItemCount(Wild3ItemIds.TinyFlower, 1);
            worldI.SetItemCount(Wild3ItemIds.Duplicator, 1);
            worldI.SetItemCount(Wild3ItemIds.SeedPowder, 1);
            worldI.SetItemCount(Wild3ItemIds.RelicCoin, 1);
            worldI.SetItemCount(Wild3ItemIds.ExodusOrb, 1);
            worldI.Party[0].Luck = Wild3Luck.Normal;
            if (!worldI.UseLvlApple(0) || !worldI.UseTinyFlower(0) || !worldI.OpenLockedChest(200, Wild3ItemIds.HealBerry, 1) || !worldI.ExchangeRelicCoin() || !worldI.UseExodusOrb())
                throw new InvalidOperationException("Retail consumables (LvlApple/TinyFlower/Duplicator/RelicCoin/ExodusOrb) failed.");
            worldI.SetItemCount(Wild3ItemIds.HealBerry, 1);
            worldI.PlantBerry(1, Wild3ItemIds.HealBerry);
            if (!worldI.UseSeedPowder() || worldI.ReadyGardenPlots < 1)
                throw new InvalidOperationException("UseSeedPowder did not mature Garden plot.");
            if (worldI.RespecPersonalSkills(0) <= 0 || worldI.CompletionPercent <= 0f)
                throw new InvalidOperationException("RespecPersonalSkills or CompletionPercent failed.");

            byte[] v12 = worldI.SaveToBytes();
            var worldJ = new Wild3World(64);
            worldJ.LoadFromBytes(v12);
            if (worldJ.Party[0].MediumSlot1 != 1 || worldJ.Party[0].MediumSlot2 != 2 || !worldJ.UnlockedExExtras.HasFlag(Wild3ExUnlock.SoundTest))
                throw new InvalidOperationException("Wild3World v12 save/load did not preserve 3-Medium slots and EX File unlocks.");

            worldJ.SetTransport(Wild3Transport.Horse);
            var tacBattle = new Wild3Battle(60, worldJ, [new Wild3Enemy("Wyvern", 500, 20, 10, 50, 50)]);
            if (!tacBattle.IsHorsebackBattle)
                throw new InvalidOperationException("Expected Horseback battle when Horse transport is active.");
            worldJ.Party[0].Fp = 50; worldJ.Party[0].Bullets = 4;
            worldJ.Party[1].Fp = 50; worldJ.Party[1].Bullets = 4;
            if (tacBattle.PartyCrossfire(0, 1, 0) <= 0 || tacBattle.Log.Count == 0)
                throw new InvalidOperationException("PartyCrossfire or Battle Log failed.");
            if (!tacBattle.PartyCover(1, 0) || !tacBattle.EnemyShiftWeakness(0, Wild3Element.Water))
                throw new InvalidOperationException("PartyCover or EnemyShiftWeakness failed.");
            if (!tacBattle.EnemyCallReinforcement(new Wild3Enemy("Imp", 50, 40, 4, 10, 10)) || tacBattle.Enemies.Count != 2)
                throw new InvalidOperationException("EnemyCallReinforcement failed.");
            if (tacBattle.EnemySelfDestruct(1) <= 0 || tacBattle.Enemies[1].Alive)
                throw new InvalidOperationException("EnemySelfDestruct failed.");

            // Save v13: Duplicator Doors, GrabBag/BigGrabBag, BattleSpeed, AutoReload, Reflect/Inspire/Decelerate Arcana, GrowthEgg 2x EXP.
            worldJ.SetItemCount(Wild3ItemIds.Duplicator, 1);
            if (!worldJ.UnlockDoorWithDuplicator(5) || !worldJ.IsDoorUnlocked(5))
                throw new InvalidOperationException("UnlockDoorWithDuplicator(5) failed.");
            worldJ.SetItemCount(Wild3ItemIds.BigGrabBag, 1);
            if (!worldJ.OpenGrabBag(true) || worldJ.GetItemCount(Wild3ItemIds.BigGrabBag) != 0)
                throw new InvalidOperationException("OpenGrabBag(big) failed.");
            worldJ.BattleSpeed = 3;
            worldJ.AutoReload = true;
            byte[] v13 = worldJ.SaveToBytes();
            var worldK = new Wild3World(64);
            worldK.LoadFromBytes(v13);
            if (!worldK.IsDoorUnlocked(5) || worldK.BattleSpeed != 3 || !worldK.AutoReload)
                throw new InvalidOperationException("Wild3World v13 save/load did not preserve OpenedDoors, BattleSpeed, AutoReload.");

            worldK.SetItemCount(Wild3ItemIds.GrowthEgg, 1);
            var refBattle = new Wild3Battle(70, worldK, [new Wild3Enemy("Mage", 200, 15, 10, 50, 100, magic: 40, reflex: 60)]);
            worldK.Party[0].Fp = 100;
            if (!refBattle.PartyReflectArcana(0, 0) || !refBattle.PartyInspireArcana(0, 0) || !refBattle.PartyDecelerateArcana(0))
                throw new InvalidOperationException("Reflect / Inspire / Decelerate Arcana failed.");
            int mageHpBefore = refBattle.Enemies[0].Hp;
            refBattle.EnemyMagicAttack(0, 0);
            if (refBattle.Enemies[0].Hp >= mageHpBefore)
                throw new InvalidOperationException("Reflect Arcana did not bounce enemy magic back onto Mage.");
            refBattle.Enemies[0].Hp = 1;
            worldK.Party[0].Bullets = 3;
            refBattle.PartyAttack(0, 0);
            if (refBattle.Outcome != Wild3BattleOutcome.Victory || refBattle.LastGainedExp != 100)
                throw new InvalidOperationException($"Holding GrowthEgg must not passively double EXP (0x226440 raises MTC): exp={refBattle.LastGainedExp}.");

            // Retail STG/STGEVTD.BIN inline dialogue decoding contract: <1D>000 tag, <1C>Speaker<11>, and <02>1..9 variable slots.
            {
                var vm = new Wild3EventVm();
                var dlgHost = new RecordingHost();
                var m = vm.Create(dlgHost, 32, 32);
                m.Variables[1] = 42;
                m.Variables[2] = 313;
                byte[] textPayload = System.Text.Encoding.ASCII.GetBytes("\x06\x1D" + "000\x1C" + "Someone\x11" + "There are \x02" + "2 chests, \x02" + "1 opened.\x00\x00");
                var prog = new ScriptProgram("dlg_test", "wild3_event", 0, textPayload, [0], 0);
                m.Start(prog, 0);
                m.Run();
                if (dlgHost.Messages.Count != 1
                    || dlgHost.Messages[0].Speaker != "Someone"
                    || dlgHost.Messages[0].Text != "There are 313 chests, 42 opened.")
                    throw new InvalidOperationException($"Wild3EventVm inline 0x02/0x1C decode mismatch: speaker={dlgHost.Messages.FirstOrDefault().Speaker}, text={dlgHost.Messages.FirstOrDefault().Text}");
            }

            // Phase 152: Save v14 full-state round-trip & corruption-resilience contract.
            {
                var w1 = new Wild3World(64);
                w1.Party.Add(new Wild3PartyMember("Virginia", 3, 210, 40, 28, 19, maxBullets: 6));
                w1.Gella = 12345;
                w1.PlayTimeSeconds = 3661.0;
                w1.BattleSpeed = 3;
                w1.AutoReload = true;
                w1.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                w1.RecordDefeatedMonster(0);
                w1.RecordDefeatedMonster(439);
                w1.OpenChest(7, Wild3ItemIds.HealBerry, 3);
                for (int li = 0; li < 8; li++) w1.DiscoverLocation(li);
                w1.PlantBerry(0, Wild3ItemIds.HealBerry);
                w1.AdvanceGardenGrowth();
                w1.Party[0].Vit = 65;
                w1.Party[0].AttackerRank = 2;
                w1.Party[0].CounterRank = 1;

                byte[] blob = w1.SaveToBytes();
                Wild3SaveSummary? sum = Wild3World.ReadSaveSummary(blob);
                if (sum is not { GameCleared: true, Gella: 12345 } || sum.Value.CompletionPercent <= 0f)
                    throw new InvalidOperationException($"Save v14 ReadSaveSummary mismatch: {sum}");

                var w2 = new Wild3World(64);
                w2.LoadFromBytes(blob);
                if (w2.Gella != 12345 || w2.DefeatedMonsterCount != 2 || !w2.HasDefeatedMonster(439)
                    || !w2.IsChestOpened(7) || w2.ExFileKeys != 2 || w2.GetGardenPlot(0).Growth != 1
                    || w2.Party[0].Vit != 65 || w2.Party[0].FormatLearnedPersonalSkills() != "CTR+1 ATK+2"
                    || w2.BattleSpeed != 3 || !w2.AutoReload || w2.StoryBeat != Wild3StoryBeat.GameCleared)
                    throw new InvalidOperationException("Save v14 round-trip did not preserve full campaign state.");

                // Truncated and bad-magic payloads must be rejected cleanly.
                if (Wild3World.ReadSaveSummary(blob.AsSpan(0, 8)) is not null)
                    throw new InvalidOperationException("ReadSaveSummary accepted a truncated save payload.");
                if (Wild3World.ReadSaveSummary(new byte[] { 0x00, 0x01, 0x02, 0x03 }) is not null)
                    throw new InvalidOperationException("ReadSaveSummary accepted a corrupted save payload.");
            }

            // Phase 154: Wild3Shop.MaxBuyable respects both Gella budget and 99-stack inventory cap.
            {
                var shopWorld = new Wild3World(64) { Gella = 150 };
                Wild3Shop townShop = Wild3Shop.CreateDefaultTownShop();
                int unitCost = townShop.Stock[0].BuyPrice;
                int expected = Math.Min(99, 150 / unitCost);
                if (townShop.MaxBuyable(shopWorld, 0) != expected)
                    throw new InvalidOperationException($"Wild3Shop.MaxBuyable expected {expected}, got {townShop.MaxBuyable(shopWorld, 0)}.");
                shopWorld.Gella = 999999;
                shopWorld.SetItemCount(townShop.Stock[0].ItemId, 95);
                if (townShop.MaxBuyable(shopWorld, 0) != 4)
                    throw new InvalidOperationException($"Wild3Shop.MaxBuyable did not respect 99-stack cap (got {townShop.MaxBuyable(shopWorld, 0)}).");
            }

            // Phase 156: Retail Guardian Medium unique physical ownership & TotalMediumBonus deduplication.
            {
                var medWorld = new Wild3World(64);
                medWorld.Party.Add(new Wild3PartyMember("Virginia", 1, 180, 30, 24, 14, maxBullets: 6));
                medWorld.Party.Add(new Wild3PartyMember("Jet", 1, 200, 30, 26, 15, maxBullets: 5));
                medWorld.EquipMediumSlot(0, 0, 0); // Schturdark -> Virginia Slot 0
                if (medWorld.FindMediumOwner(0) != (0, 0))
                    throw new InvalidOperationException("FindMediumOwner did not return (0, 0) for Schturdark.");
                medWorld.EquipMediumSlot(1, 1, 0); // Transfer Schturdark -> Jet Slot 1
                if (medWorld.Party[0].EquippedMediumId != -1 || medWorld.FindMediumOwner(0) != (1, 1))
                    throw new InvalidOperationException("EquipMediumSlot did not unequip Schturdark from Virginia on transfer to Jet.");
                medWorld.EquipMediumSlot(1, 2, 0); // Move Schturdark on Jet from Slot 1 -> Slot 2
                if (medWorld.Party[1].MediumSlot1 != -1 || medWorld.Party[1].MediumSlot2 != 0 || medWorld.FindMediumOwner(0) != (1, 2))
                    throw new InvalidOperationException("EquipMediumSlot did not cleanly migrate Medium between slots on the same member.");
                medWorld.EquipMediumSlot(1, 2, -1); // Unequip
                if (medWorld.FindMediumOwner(0) != (-1, -1))
                    throw new InvalidOperationException("FindMediumOwner did not return (-1, -1) after unequip.");
                // Verify TotalMediumBonus deduplicates if a legacy save ever contained duplicate Medium IDs.
                medWorld.Party[0].EquippedMediumId = 1;
                medWorld.Party[0].MediumSlot1 = 1;
                medWorld.Party[0].MediumSlot2 = 1;
                if (Wild3World.TotalMediumBonus(medWorld.Party[0]) != Wild3World.ResolveMediumBonus(1))
                    throw new InvalidOperationException("TotalMediumBonus double-counted duplicate Medium IDs.");
            }

            // Phase 157: Guardian Medium MAG/MGR scaling & Full Guard magic mitigation contract.
            {
                var wNoMed = new Wild3World(64);
                wNoMed.Party.Add(new Wild3PartyMember("Virginia", 5, 500, 30, 30, 20, maxBullets: 6) { Fp = 100 });
                var eNoMed = new Wild3Enemy("Dummy", 2000, 40, 20, 0, 0, magic: 50, magicDefense: 20);
                var bNoMed = new Wild3Battle(0, wNoMed, [eNoMed], randomSeed: 7);
                wNoMed.Party[0].Fp = 100;
                int arcBase = bNoMed.PartyArcana(0, 0, 25, Wild3Element.None);
                int eMagBase = bNoMed.EnemyMagicAttack(0, 0);

                var wMed = new Wild3World(64);
                wMed.Party.Add(new Wild3PartyMember("Virginia", 5, 500, 30, 30, 20, maxBullets: 6) { Fp = 100 });
                wMed.EquipMediumSlot(0, 0, 6); // Luceid (+10 MAG)
                wMed.EquipMediumSlot(0, 1, 3); // Raftina (+10 MGR)
                var eMed = new Wild3Enemy("Dummy", 2000, 40, 20, 0, 0, magic: 50, magicDefense: 20);
                var bMed = new Wild3Battle(0, wMed, [eMed], randomSeed: 7);
                wMed.Party[0].Fp = 100;
                int arcBoosted = bMed.PartyArcana(0, 0, 25, Wild3Element.None);
                int eMagMitigated = bMed.EnemyMagicAttack(0, 0);
                if (arcBoosted <= arcBase)
                    throw new InvalidOperationException($"Medium MAG did not amplify PartyArcana: base={arcBase}, boosted={arcBoosted}.");
                if (eMagMitigated >= eMagBase)
                    throw new InvalidOperationException($"Medium MGR did not mitigate EnemyMagicAttack: base={eMagBase}, mitigated={eMagMitigated}.");
                bMed.PartyFullGuard(0);
                int eMagFullGuard = bMed.EnemyMagicAttack(0, 0);
                if (eMagFullGuard >= eMagMitigated)
                    throw new InvalidOperationException($"FullGuard did not reduce EnemyMagicAttack: mitigated={eMagMitigated}, fullGuard={eMagFullGuard}.");
            }

            // Phase 158: Guardian Medium EVA physical evasion & LastAttackEvaded contract (completes 7/7 Medium stats).
            {
                var wEva = new Wild3World(64);
                wEva.Party.Add(new Wild3PartyMember("Jet", 10, 5000, 30, 30, 20, maxBullets: 5) { Luck = Wild3Luck.Best });
                wEva.EquipMediumSlot(0, 0, 2);  // Fengalon (+8 EVA)
                wEva.EquipMediumSlot(0, 1, 10); // Bamulvris (+8 EVA)
                wEva.EquipMediumSlot(0, 2, 11); // Disaster Luck (+8 EVA) -> +24 EVA + 10 Best Luck = 34% dodge
                var eEva = new Wild3Enemy("Brawler", 2000, 30, 10, 0, 0, aim: 50);
                var bEva = new Wild3Battle(0, wEva, [eEva], randomSeed: 42);
                int evades = 0, hits = 0;
                for (int t = 0; t < 120; t++)
                {
                    int dmg = bEva.EnemyAttack(0, 0);
                    if (bEva.LastAttackEvaded)
                    {
                        if (dmg != 0) throw new InvalidOperationException("Evaded attack dealt non-zero damage.");
                        evades++;
                    }
                    else hits++;
                }
                if (evades == 0 || hits == 0)
                    throw new InvalidOperationException($"Expected both evades and hits with +24 EVA + Best Luck, got evades={evades}, hits={hits}.");
            }

            // Phase 159: Sea of Sand Sandcraft combat parity (Cannon/Torpedo/Beam loadouts & Cannon/Hull upgrades).
            {
                var wFoot = new Wild3World(64) { Gella = 5000 };
                wFoot.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 30, 150, 20, maxBullets: 6));
                var bFoot = new Wild3Battle(0, wFoot, [new Wild3Enemy("SandWorm", 5000, 60, 200, 0, 0, magicDefense: 20)], randomSeed: 11);
                if (bFoot.IsSandcraftBattle) throw new InvalidOperationException("Foot battle flagged IsSandcraftBattle.");
                int footDmg = bFoot.PartyAttack(0, 0);
                int footTaken = bFoot.EnemyAttack(0, 0);

                var wSand = new Wild3World(64) { Gella = 5000, SandcraftWeapon = Wild3SandcraftWeapon.Cannon };
                wSand.UnlockTransport(Wild3Transport.Sandcraft);
                wSand.SetTransport(Wild3Transport.Sandcraft);
                wSand.UpgradeSandcraft(cannon: true);
                wSand.UpgradeSandcraft(cannon: true);  // Cannon Lv2
                wSand.UpgradeSandcraft(cannon: false);
                wSand.UpgradeSandcraft(cannon: false); // Hull Lv2
                wSand.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 30, 150, 20, maxBullets: 6));
                var bSand = new Wild3Battle(0, wSand, [new Wild3Enemy("SandWorm", 5000, 60, 200, 0, 0, magicDefense: 20)], randomSeed: 11);
                if (!bSand.IsSandcraftBattle) throw new InvalidOperationException("Sandcraft battle did not set IsSandcraftBattle.");
                // the retail attack rolls 80 to 119 percent and may land a critical: the weapons are weighed over twenty fights
                int cannonDmg = 0, torpedoDmg = 0;
                for (int seed = 1; seed <= 20; seed++)
                {
                    wSand.Party[0].Bullets = wSand.Party[0].MaxBullets;
                    wSand.SandcraftWeapon = Wild3SandcraftWeapon.Cannon;
                    cannonDmg += new Wild3Battle(0, wSand, [new Wild3Enemy("SandWorm", 5000, 60, 200, 0, 0, magicDefense: 20)], randomSeed: seed).PartyAttack(0, 0);
                    wSand.Party[0].Bullets = wSand.Party[0].MaxBullets;
                    wSand.SandcraftWeapon = Wild3SandcraftWeapon.Torpedo;
                    torpedoDmg += new Wild3Battle(0, wSand, [new Wild3Enemy("SandWorm", 5000, 60, 200, 0, 0, magicDefense: 20)], randomSeed: seed).PartyAttack(0, 0);
                }
                cannonDmg /= 20;
                torpedoDmg /= 20;
                int sandTaken = bSand.EnemyAttack(0, 0);
                if (cannonDmg <= footDmg)
                    throw new InvalidOperationException($"Sandcraft Cannon Lv2 did not beat Foot damage: foot={footDmg}, cannon={cannonDmg}.");
                if (torpedoDmg <= cannonDmg)
                    throw new InvalidOperationException($"Sandcraft Torpedo did not pierce high-DEF target better than Cannon: cannon={cannonDmg}, torpedo={torpedoDmg}.");
                if (sandTaken >= footTaken)
                    throw new InvalidOperationException($"Sandcraft Hull Lv2 did not mitigate enemy damage: foot={footTaken}, sand={sandTaken}.");
            }

            // Phase 161: Retail ARM Lv15 upgrade cap, NextArmUpgradeCost, and exact RefundArmUpgrades rollback contract.
            {
                var wArm = new Wild3World(64) { Gella = 100000 };
                wArm.Party.Add(new Wild3PartyMember("Clive", 5, 240, 30, 32, 16, maxBullets: 2));
                int baseAtk = wArm.Party[0].Attack;
                int baseCap = wArm.Party[0].MaxBullets;
                if (Wild3World.NextArmUpgradeCost(wArm.Party[0]) != 100)
                    throw new InvalidOperationException("NextArmUpgradeCost at Lv0 was not 100G.");
                for (int i = 0; i < 15; i++)
                {
                    if (wArm.UpgradeArm(0) <= 0)
                        throw new InvalidOperationException($"UpgradeArm failed at step {i}.");
                }
                if (wArm.UpgradeArm(0) != 0 || Wild3World.NextArmUpgradeCost(wArm.Party[0]) != 0)
                    throw new InvalidOperationException("UpgradeArm did not enforce retail Lv15 cap.");
                int refundedGella = wArm.RefundArmUpgrades(0);
                if (refundedGella != 6000 || wArm.Party[0].ArmUpgradeLevel != 0 || wArm.Party[0].Attack != baseAtk || wArm.Party[0].MaxBullets != baseCap)
                    throw new InvalidOperationException($"RefundArmUpgrades rollback mismatch: refund={refundedGella}, atk={wArm.Party[0].Attack}/{baseAtk}, cap={wArm.Party[0].MaxBullets}/{baseCap}.");
            }

            // Phase 162: Retail New Game+ StoryBeat/OpenedDoors reset & EX File MonsterEncyclopedia auto-analyze contract.
            {
                var wEx = new Wild3World(64);
                wEx.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 30, 30, 20, maxBullets: 6));
                wEx.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                wEx.SetItemCount(Wild3ItemIds.Duplicator, 1);
                wEx.UnlockDoorWithDuplicator(3);
                wEx.RecordDefeatedMonster(12);
                wEx.AwardExFileKey(1);

                // Before unlocking MonsterEncyclopedia, defeated monster 12 starts unanalyzed.
                var ePre = new Wild3Enemy("KnownFoe", 300, 20, 10, 10, 10, monsterId: 12);
                _ = new Wild3Battle(0, wEx, [ePre], randomSeed: 5);
                if (ePre.Analyzed)
                    throw new InvalidOperationException("Enemy started analyzed without MonsterEncyclopedia EX unlock.");

                if (!wEx.UnlockExExtra(Wild3ExUnlock.MonsterEncyclopedia))
                    throw new InvalidOperationException("Failed to unlock MonsterEncyclopedia EX extra.");

                // Start New Game+: StoryBeat and OpenedDoors reset while Bestiary & UnlockedExExtras carry over.
                wEx.StartNewGamePlus();
                if (wEx.StoryBeat != Wild3StoryBeat.RunawayExpressIntro || wEx.OpenedDoors != 0 || !wEx.HasDefeatedMonster(12) || !wEx.UnlockedExExtras.HasFlag(Wild3ExUnlock.MonsterEncyclopedia))
                    throw new InvalidOperationException("StartNewGamePlus did not reset StoryBeat/OpenedDoors while preserving Bestiary & EX unlocks.");

                var eKnown = new Wild3Enemy("KnownFoe", 300, 20, 10, 10, 10, monsterId: 12);
                var eUnknown = new Wild3Enemy("NewFoe", 300, 20, 10, 10, 10, monsterId: 99);
                _ = new Wild3Battle(0, wEx, [eKnown, eUnknown], randomSeed: 5);
                if (!eKnown.Analyzed || eUnknown.Analyzed)
                    throw new InvalidOperationException($"MonsterEncyclopedia auto-analyze mismatch: known={eKnown.Analyzed}, unknown={eUnknown.Analyzed}.");
            }

            // the "!" as the executable judges it (0x1F8060): the Migrant Level against the formation's level, the gauge
            // covering a shortfall, which a cancel spends
            {
                var wEcn = new Wild3World(64) { MigrantLevel = 1, EncounterGauge = 3 };
                if (wEcn.EvaluateEncounterTier(3) != Wild3EncounterTier.WhiteCancellable)
                    throw new InvalidOperationException("Migrant Lv1 with 3 in the gauge should cancel a level 3 battle white.");
                if (!wEcn.TryCancelEncounter(3) || wEcn.EncounterGauge != 1)
                    throw new InvalidOperationException("A white cancel should spend the two levels the party falls short by.");
                if (wEcn.EvaluateEncounterTier(3) != Wild3EncounterTier.RedForced || wEcn.TryCancelEncounter(3))
                    throw new InvalidOperationException("A gauge of 1 short by 2 should be red and not cancel.");
                if (wEcn.EvaluateEncounterTier(2) != Wild3EncounterTier.WhiteCancellable)
                    throw new InvalidOperationException("A gauge of 1 short by 1 should be white.");
                wEcn.SetItemCount(Wild3ItemIds.MigrantSeal, 2);
                wEcn.UseMigrantSealItem();
                wEcn.UseMigrantSealItem();
                int gaugeBefore = wEcn.EncounterGauge;
                if (wEcn.EvaluateEncounterTier(3) != Wild3EncounterTier.GreenFree || !wEcn.TryCancelEncounter(3) || wEcn.EncounterGauge != gaugeBefore)
                    throw new InvalidOperationException("Migrant Lv3 against a level 3 battle should be green and free.");
                // the gauge holds 10, and 10 more for each of up to four of item 96 (0x18CE70)
                if (wEcn.EncounterGaugeLimit != 10)
                    throw new InvalidOperationException("The encounter gauge should hold 10 with no item 96.");
                wEcn.SetItemCount(Wild3ItemIds.EncounterGaugeWidener, 2);
                wEcn.RechargeEncounterGauge(100);
                if (wEcn.EncounterGaugeLimit != 30 || wEcn.EncounterGauge != 30)
                    throw new InvalidOperationException($"Two of item 96 should let the gauge hold 30, not {wEcn.EncounterGauge}.");
                wEcn.SetItemCount(Wild3ItemIds.EncounterGaugeWidener, 9);
                if (wEcn.EncounterGaugeLimit != 50)
                    throw new InvalidOperationException("The encounter gauge stops at 50.");

                // Retail encounter initiative (0x1F7210..0x1F730C, 0x1F7560, #53 Eagle Eye vs #55 Initiative):
                var wInit = new Wild3World(64);
                wInit.Party.Add(new Wild3PartyMember("Virginia", 1, 31, 12, 12, 18));
                wInit.Party.Add(new Wild3PartyMember("Jet", 3, 71, 20, 18, 14));
                wInit.Party.Add(new Wild3PartyMember("Clive", 5, 153, 30, 26, 20));
                if (Wild3Battle.RollEncounterInitiative(0, 100, 0, 0, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Ambush)
                    throw new InvalidOperationException("A 3-member party under enemyFirst weight should open in Ambush (code 2).");
                wInit.Party.Add(new Wild3PartyMember("Gallows", 3, 117, 18, 20, 28));
                if (Wild3Battle.RollEncounterInitiative(0, 100, 0, 0, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Surrounded)
                    throw new InvalidOperationException("A 4-member party lacking Eagle Eye under enemyFirst weight should open in Surrounded (code 3).");
                foreach (var pm in wInit.Party) pm.EagleEyeRank = 1;
                if (Wild3Battle.RollEncounterInitiative(0, 100, 0, 0, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Normal)
                    throw new InvalidOperationException("A 4-member party all holding Personal Skill #53 (Eagle Eye) should clear code 3 to Normal (code 0).");
                if (Wild3Battle.RollEncounterInitiative(0, 0, 0, 100, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Normal)
                    throw new InvalidOperationException("4x Personal Skill #53 (Eagle Eye, 100% check) should clear Ambush (code 2) to Normal (code 0).");
                if (Wild3Battle.RollEncounterInitiative(100, 0, 0, 0, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Normal)
                    throw new InvalidOperationException("Normal weight without #55 Initiative must stay Normal.");
                foreach (var pm in wInit.Party) pm.InitiativeRank = 1;
                if (Wild3Battle.RollEncounterInitiative(100, 0, 0, 0, wInit.Party, new Random(1)) != Wild3EncounterInitiative.Preemptive)
                    throw new InvalidOperationException("4x Personal Skill #55 (Initiative, 0x1F7244, 100% check) must upgrade Normal to Preemptive.");

                // Retail field facing test (0x177BC0 -> 0x177760) & +0x12 ContactFlags gating (0x177DA0):
                var shelf = new Wild3EventPoint(51, 200, -70, 300, 0, 0, 0, 0, 50, -70, 20);
                if (!shelf.IsFacedBy(200f, 250f, 0f, 1f))
                    throw new InvalidOperationException("Facing north toward a north bookshelf should pass 0x177BC0.");
                if (shelf.IsFacedBy(200f, 250f, 0f, -1f))
                    throw new InvalidOperationException("Facing away from a bookshelf should fail 0x177BC0.");
                if (!shelf.IsFacedBy(200f, 300f, 0f, -1f))
                    throw new InvalidOperationException("Standing inside a point's box should pass 0x177BC0.");
                if (!new Wild3StageActorDef(1, 0, 0, 0, ContactFlags: 0, EventFlags: 0).RequiresFacing
                    || new Wild3StageActorDef(1, 0, 0, 0, ContactFlags: 0x0001, EventFlags: 0).RequiresFacing
                    || new Wild3StageActorDef(1, 0, 0, 0, ContactFlags: 0x2000, EventFlags: 0).RequiresFacing)
                    throw new InvalidOperationException("Wild3StageActorDef.RequiresFacing did not match 0x177DA0 (+0x12 bits 0 and 0x2000).");
            }

            // Phase 164: Retail Glass (SCUS_972.03 0x00210074..0x002100C0: nullifies non-physical/magic attacks) & Disease contract.
            {
                var wSt = new Wild3World(64);
                wSt.Party.Add(new Wild3PartyMember("Gallows", 5, 500, 30, 30, 20, maxBullets: 4));
                var eSt = new Wild3Enemy("Caster", 200, 20, 10, 10, 10, magic: 40);
                var bSt = new Wild3Battle(0, wSt, [eSt], randomSeed: 9);
                int normalMagic = bSt.EnemyMagicAttack(0, 0);
                wSt.Party[0].Status = Wild3Status.Glass;
                int glassMagic = new Wild3Battle(0, wSt, [eSt], randomSeed: 9).EnemyMagicAttack(0, 0);
                if (normalMagic <= 0 || glassMagic != 0 || !wSt.Party[0].Status.HasFlag(Wild3Status.Glass))
                    throw new InvalidOperationException($"Glass must nullify EnemyMagicAttack without shattering (0x210088): normal={normalMagic}, glass={glassMagic}, status={wSt.Party[0].Status}.");

                // Disease blocks VIT post-battle auto-recovery and out-of-battle Heal Berry, but Nectar cures & heals.
                wSt.Party[0].Status = Wild3Status.Disease;
                wSt.Party[0].Hp = 100;
                wSt.Party[0].Vit = 100;
                eSt.Hp = 1;
                bSt.PartyAttack(0, 0);
                if (bSt.Outcome != Wild3BattleOutcome.Victory || bSt.LastVitRecoveredHp != 0 || wSt.Party[0].Hp != 100)
                    throw new InvalidOperationException($"Disease did not block VIT post-battle auto-heal: vitRec={bSt.LastVitRecoveredHp}, hp={wSt.Party[0].Hp}.");
                wSt.SetItemCount(Wild3ItemIds.HealBerry, 1);
                wSt.SetItemCount(Wild3ItemIds.Nectar, 1);
                wSt.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                if (wSt.HealMemberWithItem(Wild3ItemIds.HealBerry, 0) != 0 || wSt.GetItemCount(Wild3ItemIds.HealBerry) != 1)
                    throw new InvalidOperationException("Disease did not block camp HealBerry.");
                // SCUS_972.03 0x00225F20: Nectar is KO-MaxHP-only (does not heal or cure Disease); Ambrosia (0x0022605C) cures Disease & restores HP.
                if (wSt.UseItemOutOfBattle(Wild3ItemIds.Nectar, 0, out _) || wSt.GetItemCount(Wild3ItemIds.Nectar) != 1)
                    throw new InvalidOperationException("Camp Nectar must NOT trigger when KoCount == 0 (0x00225F20).");
                if (!wSt.UseItemOutOfBattle(Wild3ItemIds.Ambrosia, 0, out _) || wSt.Party[0].Status != Wild3Status.None || wSt.Party[0].Hp != wSt.Party[0].MaxHp)
                    throw new InvalidOperationException("Camp Ambrosia (0x0022605C) did not cure Disease and restore HP.");
            }

            // Phase 165: Force Abilities (Gatling, Mystic, PierceShot, ScatterShot) Medium ATP, Force Mastery & Disease parity.
            {
                var wF1 = new Wild3World(64);
                wF1.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 30, 20, maxBullets: 4));
                var bF1 = new Wild3Battle(0, wF1, [new Wild3Enemy("Target", 5000, 20, 20, 10, 10)], randomSeed: 3);
                wF1.Party[0].Fp = 100;
                int gatBase = bF1.PartyGatling(0, 0);

                var wF2 = new Wild3World(64);
                wF2.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 30, 20, maxBullets: 4));
                wF2.EquipMediumSlot(0, 0, 1); // Moor Gault (+10 ATP)
                var eF2 = new Wild3Enemy("Target", 5000, 20, 20, 10, 10);
                var bF2 = new Wild3Battle(0, wF2, [eF2], randomSeed: 3);
                wF2.Party[0].Fp = 100;
                int gatMed = bF2.PartyGatling(0, 0);
                if (gatMed <= gatBase || bF2.TotalDamageDealt != gatMed)
                    throw new InvalidOperationException($"PartyGatling did not apply Medium ATP or track TotalDamageDealt: base={gatBase}, med={gatMed}, dealt={bF2.TotalDamageDealt}.");

                // Mystic Heal Berry blocked by Disease; Mystic Ambrosia cures Disease & heals (Nectar 0x0020EF60 is KO-only).
                wF2.Party[0].Hp = 100;
                wF2.Party[0].Status = Wild3Status.Disease;
                wF2.Party[0].Fp = 100;
                wF2.SetItemCount(Wild3ItemIds.HealBerry, 1);
                wF2.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                if (bF2.PartyMystic(0, Wild3ItemIds.HealBerry) != 0 || wF2.Party[0].Hp != 100)
                    throw new InvalidOperationException("PartyMystic HealBerry healed a Diseased ally.");
                if (bF2.PartyMystic(0, Wild3ItemIds.Ambrosia) <= 0 || wF2.Party[0].Status != Wild3Status.None || wF2.Party[0].Hp != wF2.Party[0].MaxHp)
                    throw new InvalidOperationException("PartyMystic Ambrosia did not cure Disease and restore HP.");
            }

            // Phase 166: Extension, FinestArts, Replay, Summon & Arcana Medium scaling + TotalDamageDealt + Gimel Coin Charge reset.
            {
                var wU = new Wild3World(64);
                wU.Party.Add(new Wild3PartyMember("Clive", 10, 500, 30, 35, 20, maxBullets: 2));
                wU.EquipMediumSlot(0, 0, 1); // Moor Gault (+10 ATP, +4 MAG)
                var eU = new Wild3Enemy("Colossus", 9000, 50, 20, 10, 10, magicDefense: 20);
                var bU = new Wild3Battle(0, wU, [eU], randomSeed: 13);
                wU.Party[0].Fp = 100;
                int d1 = bU.PartyExtension(0);
                wU.Party[0].Fp = 100;
                int d2 = bU.PartyReplay(0, 0); // spends 2 bullets -> Bullets == 0
                wU.Party[0].Fp = 100;
                int d3 = bU.PartyFinestArts(0, 0);
                if (d1 <= 0 || d2 <= 0 || d3 <= 0 || bU.TotalDamageDealt != d1 + d2 + d3)
                    throw new InvalidOperationException($"Force ability TotalDamageDealt mismatch: sum={d1 + d2 + d3}, tracked={bU.TotalDamageDealt}.");
                bU.EnemyCharge(0);
                wU.Party[0].Hp = 1;
                bU.EnemyAttack(0, 0);
                wU.SetItemCount(Wild3ItemIds.GimelCoin, 1);
                if (bU.Outcome != Wild3BattleOutcome.Defeat || !bU.RetryWithGimelCoin() || eU.Charged)
                    throw new InvalidOperationException("RetryWithGimelCoin did not cleanly reset Defeat and enemy Charged state.");
            }

            // Phase 167: Support Arcana parity (PartyHealArcana Medium MAG/Sorcery scaling + Disease block + Force Mastery).
            {
                var wS1 = new Wild3World(64);
                wS1.Party.Add(new Wild3PartyMember("Virginia", 5, 600, 30, 30, 20, maxBullets: 6) { Hp = 100 });
                var bS1 = new Wild3Battle(0, wS1, [new Wild3Enemy("Slime", 500, 10, 10, 10, 10)], randomSeed: 17);
                wS1.Party[0].Fp = 100;
                int healBase = bS1.PartyHealArcana(0, 0);

                var wS2 = new Wild3World(64);
                wS2.Party.Add(new Wild3PartyMember("Virginia", 5, 600, 30, 30, 20, maxBullets: 6) { Hp = 100, SorceryRank = 2 });
                wS2.EquipMediumSlot(0, 0, 6); // Luceid (+10 MAG)
                var eS2 = new Wild3Enemy("Slime", 500, 10, 10, 10, 10);
                var bS2 = new Wild3Battle(0, wS2, [eS2], randomSeed: 17);
                wS2.Party[0].Fp = 100;
                int healBoosted = bS2.PartyHealArcana(0, 0);
                if (healBoosted <= healBase)
                    throw new InvalidOperationException($"PartyHealArcana did not scale with Medium MAG/Sorcery: base={healBase}, boosted={healBoosted}.");

                wS2.Party[0].Hp = 100;
                wS2.Party[0].Status = Wild3Status.Disease;
                if (bS2.PartyHealArcana(0, 0) != 0)
                    throw new InvalidOperationException("PartyHealArcana healed a Diseased target.");
                if (!bS2.PartyRemedyArcana(0, 0) || wS2.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyRemedyArcana did not cure Disease.");
                eS2.Hp = 1;
                bS2.PartyAttack(0, 0);
                if (bS2.BonusTags.Contains("Force Mastery (+0.5x)"))
                    throw new InvalidOperationException("Support Arcana tagged a Force bonus; the longplay's rate stays x 1.0 after a Force.");
            }

            // Phase 168: CounterRank scaling, Medium ATP, TotalDamageDealt, LastCounterDamage & Paralysis block contract.
            {
                var wC1 = new Wild3World(64);
                wC1.Party.Add(new Wild3PartyMember("Jet", 10, 800, 30, 30, 20, maxBullets: 5) { CounterRank = 1 });
                var bC1 = new Wild3Battle(0, wC1, [new Wild3Enemy("Brawler", 3000, 30, 20, 10, 10)], randomSeed: 19);
                bC1.EnemyAttack(0, 0);
                int ctrR1 = bC1.LastCounterDamage;

                var wC2 = new Wild3World(64);
                wC2.Party.Add(new Wild3PartyMember("Jet", 10, 800, 30, 30, 20, maxBullets: 5) { CounterRank = 3 });
                wC2.EquipMediumSlot(0, 0, 1); // Moor Gault (+10 ATP)
                var bC2 = new Wild3Battle(0, wC2, [new Wild3Enemy("Brawler", 3000, 30, 20, 10, 10)], randomSeed: 19);
                bC2.EnemyAttack(0, 0);
                int ctrR3 = bC2.LastCounterDamage;
                if (ctrR1 <= 0 || ctrR3 <= ctrR1 || bC2.TotalDamageDealt != ctrR3)
                    throw new InvalidOperationException($"CounterRank scaling or TotalDamageDealt mismatch: r1={ctrR1}, r3={ctrR3}, dealt={bC2.TotalDamageDealt}.");

                wC2.Party[0].Status = Wild3Status.Paralysis;
                bC2.EnemyAttack(0, 0);
                if (bC2.LastCounterDamage != 0)
                    throw new InvalidOperationException("Paralyzed drifter should not counter-fire.");
            }

            // Phase 169: Wild3Battle.CanEscape contract for regular vs boss battles & post-escape state.
            {
                var wEsc = new Wild3World(64);
                wEsc.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 25, 15, maxBullets: 6));
                var bBoss = new Wild3Battle(0, wEsc, [new Wild3Enemy("Boss", 2000, 40, 20, 100, 100)], isBossBattle: true);
                if (bBoss.CanEscape || bBoss.Escape())
                    throw new InvalidOperationException("Boss battle allowed Escape.");
                var bReg = new Wild3Battle(0, wEsc, [new Wild3Enemy("Scout", 100, 10, 5, 10, 10)], isBossBattle: false);
                if (!bReg.CanEscape || !bReg.Escape() || bReg.CanEscape)
                    throw new InvalidOperationException("Regular battle CanEscape/Escape transition failed.");
            }

            // Phase 171: Secret Garden GardenHarvestYield & TryPlantBestAvailableSeed contract.
            {
                var wG = new Wild3World(64);
                wG.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 25, 15, maxBullets: 6) { GreenThumbRank = 2 });
                if (wG.GardenHarvestYield != 4)
                    throw new InvalidOperationException($"GardenHarvestYield expected 4 (base 2 + GreenThumb 2), got {wG.GardenHarvestYield}.");
                wG.SetItemCount(Wild3ItemIds.FullCarrot, 1);
                int planted = wG.TryPlantBestAvailableSeed(0);
                if (planted != Wild3ItemIds.FullCarrot || wG.GetItemCount(Wild3ItemIds.FullCarrot) != 0)
                    throw new InvalidOperationException($"TryPlantBestAvailableSeed expected FullCarrot, got {planted}.");
                wG.AdvanceGardenGrowth(); wG.AdvanceGardenGrowth(); wG.AdvanceGardenGrowth();
                if (wG.HarvestAllReadyPlots() != 1 || wG.GetItemCount(Wild3ItemIds.FullCarrot) != 4)
                    throw new InvalidOperationException($"Secret Garden harvest yield mismatch: FullCarrot qty={wG.GetItemCount(Wild3ItemIds.FullCarrot)}.");
            }

            // Phase 172: Wanted Monster Bounty reward scaling & IsBountyClaimed contract.
            {
                if (Wild3World.CalculateBountyReward(1) != 250 || Wild3World.CalculateBountyReward(10) != 1500 || Wild3World.CalculateBountyReward(50) != 7500)
                    throw new InvalidOperationException("CalculateBountyReward scaling mismatch.");
                var wB = new Wild3World(64) { Gella = 0 };
                wB.RecordDefeatedMonster(15);
                if (wB.IsBountyClaimed(15))
                    throw new InvalidOperationException("Unclaimed bounty reported IsBountyClaimed=true.");
                int reward = Wild3World.CalculateBountyReward(10);
                if (!wB.ClaimBounty(15, 15, reward) || !wB.IsBountyClaimed(15) || wB.Gella != 1500 || wB.ExFileKeys != 1)
                    throw new InvalidOperationException("ClaimBounty did not award scaled Gella, EX File Key, and mark claimed.");
                if (wB.ClaimBounty(15, 15, reward))
                    throw new InvalidOperationException("ClaimBounty allowed duplicate claim.");
            }

            // Phase 173: Sequential EX File Key unlocking (UnlockNextExExtra & UnlockedExCount 0..8) contract.
            {
                var wExSeq = new Wild3World(64);
                if (wExSeq.UnlockedExCount != 0 || wExSeq.UnlockNextExExtra() != Wild3ExUnlock.None)
                    throw new InvalidOperationException("UnlockNextExExtra succeeded with 0 keys.");
                wExSeq.AwardExFileKey(9);
                for (int i = 1; i <= 8; i++)
                {
                    Wild3ExUnlock got = wExSeq.UnlockNextExExtra();
                    if (got == Wild3ExUnlock.None || wExSeq.UnlockedExCount != i)
                        throw new InvalidOperationException($"UnlockNextExExtra failed at step {i}: got={got}, count={wExSeq.UnlockedExCount}.");
                }
                if (wExSeq.UnlockNextExExtra() != Wild3ExUnlock.None || wExSeq.ExFileKeys != 1)
                    throw new InvalidOperationException($"UnlockNextExExtra did not stop cleanly at 8/8: keys={wExSeq.ExFileKeys}.");
            }

            // Phase 174: Wild3World.HealBestOutOfBattle (ReviveFruit KO, Medicine/Nectar Disease, PotionBerry fallback) contract.
            {
                var wH = new Wild3World(64);
                wH.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 25, 15, maxBullets: 6) { Hp = 0, Status = Wild3Status.Fallen });
                wH.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
                var (revItem, revHp) = wH.HealBestOutOfBattle(0);
                // SCUS_972.03 Action #153 Case 13 (0x210F78): Revive Fruit revives to 25% MaxHP (400 / 4 = 100)
                if (revItem != Wild3ItemIds.ReviveFruit || revHp != 100 || wH.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException($"HealBestOutOfBattle KO revive failed: item={revItem}, hp={revHp}.");
                wH.SetItemCount(Wild3ItemIds.PotionBerry, 1);
                var (potItem, potHp) = wH.HealBestOutOfBattle(0);
                if (potItem != Wild3ItemIds.PotionBerry || potHp != 300 || wH.Party[0].Hp != 400)
                    throw new InvalidOperationException($"HealBestOutOfBattle PotionBerry fallback failed: item={potItem}, hp={potHp}.");
                wH.Party[0].Hp = 100;
                wH.Party[0].Status = Wild3Status.Disease;
                wH.SetItemCount(Wild3ItemIds.Medicine, 1);
                var (medItem, _) = wH.HealBestOutOfBattle(0);
                if (medItem != Wild3ItemIds.Medicine || wH.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("HealBestOutOfBattle did not cure Disease with Medicine.");
            }

            // Phase 175: Wild3Battle.PartyCureBestStatusItem smart retail ailment-cure selection contract.
            {
                var wCu = new Wild3World(64);
                wCu.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 25, 15, maxBullets: 6));
                var bCu = new Wild3Battle(0, wCu, [new Wild3Enemy("Miasma", 500, 15, 10, 10, 10)], randomSeed: 23);
                wCu.Party[0].Status = Wild3Status.Paralysis;
                if (bCu.PartyCureBestStatusItem(0) != -1)
                    throw new InvalidOperationException("PartyCureBestStatusItem succeeded with empty inventory.");
                wCu.SetItemCount(Wild3ItemIds.PixieDust, 1);
                if (bCu.PartyCureBestStatusItem(0) != Wild3ItemIds.PixieDust || wCu.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyCureBestStatusItem did not use PixieDust for Paralysis.");
                wCu.Party[0].Status = Wild3Status.Glass;
                wCu.SetItemCount(Wild3ItemIds.SeedPowder, 1);
                if (bCu.PartyCureBestStatusItem(0) != Wild3ItemIds.SeedPowder || wCu.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyCureBestStatusItem did not use SeedPowder for Glass (0x1E226A).");
                wCu.Party[0].Status = Wild3Status.Bronze;
                wCu.SetItemCount(Wild3ItemIds.Magicleanser, 1);
                if (bCu.PartyCureBestStatusItem(0) != Wild3ItemIds.Magicleanser || wCu.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyCureBestStatusItem did not use Magicleanser for Bronze (0x1E2297).");
            }

            // The executable's spell damage: (MAG x 2 - MGR) x 3/4 at 80 to 119 percent, tripled on a weakness. Gallows
            // (MAG 36 here) casting Refrigerate on the water-weak Pillbug (MGR 2) gives 52 before the spread, so 123 to
            // 183, which holds the longplay's 135 and 181.
            {
                var wSp = new Wild3World(64);
                wSp.Party.Add(new Wild3PartyMember("Gallows", 4, 157, 30, 24, 26) { Magic = 36, MagicDefense = 32 });
                for (int seed = 0; seed < 40; seed++)
                {
                    var bug = new Wild3Enemy("Pillbug", 54000, 15, 64, 0, 0, magicDefense: 2,
                        affinities: new Wild3ElementAffinities(Ice: Wild3Affinity.Weak));
                    var bSp = new Wild3Battle(0, wSp, [bug], randomSeed: seed);
                    wSp.Party[0].Fp = 0;
                    int hit = bSp.PartyArcana(0, 0, 0, Wild3Element.Ice);
                    if (hit < 3 * (52 * 80 / 100) || hit > 3 * (52 * 119 / 100) || hit % 3 != 0)
                        throw new InvalidOperationException($"Refrigerate on a water-weak MGR 2 foe at MAG 36 (0 FP baseline) hit for {hit}, outside the executable's 123 to 183.");
                }
            }

            // Phase 176: Wild3Battle.LastElementalAffinity (Weak, Resist, Null, Absorb) contract.
            {
                var wEl = new Wild3World(64);
                wEl.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 30, 20, maxBullets: 6));
                var eWeak = new Wild3Enemy("IceImp", 1000, 10, 10, 10, 10, weakElement: Wild3Element.Fire);
                var eRes = new Wild3Enemy("FireImp", 1000, 10, 10, 10, 10, resistElement: Wild3Element.Fire);
                var eAbs = new Wild3Enemy("Magma", 1000, 10, 10, 10, 10, affinities: new Wild3ElementAffinities(Wild3Affinity.Absorb, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal)) { Hp = 500 };
                var bEl = new Wild3Battle(0, wEl, [eWeak, eRes, eAbs], randomSeed: 29);
                wEl.Party[0].Fp = 100;
                int dW = bEl.PartyArcana(0, 0, 25, Wild3Element.Fire);
                if (dW <= 0 || bEl.LastElementalAffinity != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Expected Weak affinity, got {bEl.LastElementalAffinity}.");
                int dR = bEl.PartyArcana(0, 1, 25, Wild3Element.Fire);
                if (dR <= 0 || dR >= dW || bEl.LastElementalAffinity != Wild3Affinity.Resist)
                    throw new InvalidOperationException($"Expected Resist affinity with lower dmg, got {bEl.LastElementalAffinity} ({dR} vs {dW}).");
                int dA = bEl.PartyArcana(0, 2, 25, Wild3Element.Fire);
                if (dA != 0 || bEl.LastElementalAffinity != Wild3Affinity.Absorb || eAbs.Hp <= 500)
                    throw new InvalidOperationException($"Expected Absorb affinity healing enemy, got {bEl.LastElementalAffinity}, hp={eAbs.Hp}.");
            }

            // A summon spends all the caster's FP, however much, and deals in proportion: the longplay's Force menu reads
            // "FP Cost ALL" at 43 FP, and Gallows's summon (5:50:16) takes him from 77 to 0.
            {
                long full = 0, part = 0;
                for (int seed = 1; seed <= 20; seed++)
                {
                    var wAll = new Wild3World(64);
                    wAll.Party.Add(new Wild3PartyMember("Gallows", 20, 900, 100, 60, 40, maxBullets: 6) { Magic = 120, Mtc = 2, MaxMtc = 2 });
                    wAll.EquipMediumSlot(0, 0, 1);
                    var bAll = new Wild3Battle(0, wAll, [new Wild3Enemy("Target", 99999, 10, 10, 10, 10)], randomSeed: seed);
                    wAll.Party[0].Fp = 43;
                    part += bAll.PartySummonGuardian(0);
                    if (wAll.Party[0].Fp != 0)
                        throw new InvalidOperationException($"A summon at 43 FP left {wAll.Party[0].Fp} FP; retail spends all.");
                    wAll.Party[0].Fp = 100;
                    full += bAll.PartySummonGuardian(0);
                }
                if (part <= 0 || part * 100 < full * 30 || part * 100 > full * 56)
                    throw new InvalidOperationException($"A summon at 43 FP dealt {part} against {full} at 100; retail deals in proportion to the FP spent.");
            }

            // Phase 177: Guardian Summon Null/Absorb affinity + Luck/Aim-boosted PartySteal idempotency contract.
            {
                var wSm = new Wild3World(64);
                wSm.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 30, 20, maxBullets: 6) { Luck = Wild3Luck.Best });
                wSm.EquipMediumSlot(0, 0, 1); // Moor Gault (Fire)
                wSm.EquipMediumSlot(0, 1, 5); // Zephyr (+10 AIM)
                var eNull = new Wild3Enemy("FireNull", 1000, 10, 10, 10, 10, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100,
                    affinities: new Wild3ElementAffinities(Wild3Affinity.Null, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal, Wild3Affinity.Normal));
                var bSm = new Wild3Battle(0, wSm, [eNull], randomSeed: 31);
                wSm.Party[0].Fp = 100;
                int sDmg = bSm.PartySummonGuardian(0);
                if (sDmg != 0 || bSm.LastElementalAffinity != Wild3Affinity.Null || wSm.Party[0].Fp != 0)
                    throw new InvalidOperationException($"Guardian Summon Null affinity mismatch: dmg={sDmg}, aff={bSm.LastElementalAffinity}, fp={wSm.Party[0].Fp}.");
                // Retail 0x208DF0: 100% steal rate -> guaranteed first steal, -1 on second attempt once Stolen (0x10) is set.
                if (bSm.PartySteal(0, 0) != Wild3ItemIds.HealBerry || !eNull.Stolen || bSm.PartySteal(0, 0) != -1)
                    throw new InvalidOperationException("Retail PartySteal or Stolen idempotency failed.");
            }

            // Phase 178: Retail lethal Poison (SCUS_972.03 0x00205690 MaxHP/5+1, 0x001FD710 -> 0x001FE910 KO) & TotalDamageTaken contract.
            {
                var wP = new Wild3World(64);
                wP.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 30, 25, 15, maxBullets: 6) { Hp = 10, Status = Wild3Status.Poison });
                var bP = new Wild3Battle(0, wP, [new Wild3Enemy("Viper", 300, 10, 10, 10, 10)], randomSeed: 37);
                int actual1 = bP.ApplyEndOfTurnStatus(0);
                int actual2 = bP.ApplyEndOfTurnStatus(0);
                if (actual1 != 10 || actual2 != 0 || wP.Party[0].Hp != 0 || !wP.Party[0].Status.HasFlag(Wild3Status.Fallen) || bP.TotalDamageTaken != 10)
                    throw new InvalidOperationException($"Retail lethal Poison tick tracking mismatch: a1={actual1}, a2={actual2}, hp={wP.Party[0].Hp}, status={wP.Party[0].Status}, taken={bP.TotalDamageTaken}.");
            }

            // Phase 179: PartyUseCarrot guards against wasting Carrots at 100 FP + Lucky/Gella Card activation contract.
            {
                var wC = new Wild3World(64);
                wC.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 25, 15, maxBullets: 6));
                wC.SetItemCount(Wild3ItemIds.FullCarrot, 1);
                var bC = new Wild3Battle(0, wC, [new Wild3Enemy("Slime", 300, 10, 10, 10, 10)], randomSeed: 41);
                wC.Party[0].Fp = 100;
                if (bC.PartyUseCarrot(0, Wild3ItemIds.FullCarrot) || wC.GetItemCount(Wild3ItemIds.FullCarrot) != 1)
                    throw new InvalidOperationException("PartyUseCarrot wasted a FullCarrot at 100 FP.");
                wC.Party[0].Fp = 20;
                if (!bC.PartyUseCarrot(0, Wild3ItemIds.FullCarrot) || wC.Party[0].Fp != 100 || wC.GetItemCount(Wild3ItemIds.FullCarrot) != 0)
                    throw new InvalidOperationException("PartyUseCarrot did not refill FP to 100.");
            }

            // Phase 181: Horseback Stamina RFX/EVA combat scaling & Lv10 transport upgrade cap contract.
            {
                var wHb = new Wild3World(64) { Gella = 100000 };
                wHb.UnlockTransport(Wild3Transport.Horse);
                wHb.SetTransport(Wild3Transport.Horse);
                for (int i = 0; i < 10; i++) if (wHb.UpgradeHorse() <= 0) throw new InvalidOperationException($"UpgradeHorse failed at {i}.");
                if (wHb.UpgradeHorse() != 0 || wHb.HorseStaminaLevel != 10)
                    throw new InvalidOperationException("UpgradeHorse did not enforce Lv10 cap.");
                wHb.Party.Add(new Wild3PartyMember("Virginia", 5, 5000, 30, 25, 15, maxBullets: 6) { Rfx = 10 });
                // Horse Lv10 adds 15 + 50 = +65 RFX -> outspeeds RFX 60 enemy; also grants +40 mounted EVA.
                var bHb = new Wild3Battle(0, wHb, [new Wild3Enemy("Bandit", 2000, 25, 10, 10, 10, reflex: 60, aim: 50)], randomSeed: 43);
                var order = bHb.GetTurnOrder();
                if (!order[0].IsParty)
                    throw new InvalidOperationException("Horseback Stamina Lv10 RFX bonus did not outspeed RFX 60 enemy.");
                int horseEvades = 0;
                for (int t = 0; t < 30; t++) { bHb.EnemyAttack(0, 0); if (bHb.LastAttackEvaded) horseEvades++; }
                if (horseEvades == 0)
                    throw new InvalidOperationException("Horseback Stamina Lv10 mounted EVA produced 0 evades in 30 attacks.");
            }

            // Phase 182: Wild3Shop bulk buy & equipped-gear unequip on selling last copy contract.
            {
                var wSh = new Wild3World(64) { Gella = 10000 };
                wSh.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 25, 15, maxBullets: 6));
                Wild3Shop gShop = Wild3Shop.CreateGearShop();
                if (!gShop.Buy(wSh, 0, 2) || wSh.GetItemCount(Wild3ItemIds.Moonstone) != 2)
                    throw new InvalidOperationException("Wild3Shop bulk Buy(2) failed.");
                wSh.EquipGear(0, Wild3ItemIds.Moonstone);
                // Selling 1 of 2 leaves Moonstone equipped; selling the last copy unequips it.
                if (gShop.Sell(wSh, Wild3ItemIds.Moonstone, 1) <= 0 || wSh.Party[0].EquippedGearId != Wild3ItemIds.Moonstone)
                    throw new InvalidOperationException("Selling spare gear copy unexpectedly unequipped it.");
                if (gShop.Sell(wSh, Wild3ItemIds.Moonstone, 1) <= 0 || wSh.Party[0].EquippedGearId != -1)
                    throw new InvalidOperationException("Selling last copy of equipped gear did not unequip it.");
            }

            // Phase 183: Retail Wild Arms 3 Level 100 cap (UseLvlApple, ApplyLevelUp, Battle EXP, 100 starting FP) contract.
            {
                var wMax = new Wild3World(64);
                wMax.Party.Add(new Wild3PartyMember("Virginia", 99, 5000, 30, 120, 80, maxBullets: 6));
                wMax.SetItemCount(Wild3ItemIds.LvlApple, 2);
                if (!wMax.UseLvlApple(0) || wMax.Party[0].Level != 100 || wMax.GetItemCount(Wild3ItemIds.LvlApple) != 1)
                    throw new InvalidOperationException("UseLvlApple failed from Lv99 -> Lv100.");
                if (wMax.UseLvlApple(0) || wMax.Party[0].Level != 100 || wMax.GetItemCount(Wild3ItemIds.LvlApple) != 1)
                    throw new InvalidOperationException("UseLvlApple did not enforce retail Lv100 cap without wasting item.");
                var eMax = new Wild3Enemy("Boss", 1, 10, 0, 0, 50000);
                var bMax = new Wild3Battle(0, wMax, [eMax], randomSeed: 47);
                if (wMax.Party[0].Fp != 100)
                    throw new InvalidOperationException($"Lv100 drifter did not start battle at 100 FP (got {wMax.Party[0].Fp}).");
                bMax.PartyAttack(0, 0);
                if (bMax.Outcome != Wild3BattleOutcome.Victory || wMax.Party[0].Level != 100)
                    throw new InvalidOperationException($"Lv100 battle victory exceeded cap: lv={wMax.Party[0].Level}, exp={wMax.Party[0].Experience}.");
            }

            // EXP is a running total measured against a cumulative table (the disc's opens 7, 26, 63).
            {
                int[] levels = [7, 26, 63];
                var mExp = new Wild3PartyMember("Jet", 1, 200, 30, 26, 15, maxBullets: 5);
                mExp.Experience = 4;
                if (mExp.ExpToNextLevel(levels) != 3)
                    throw new InvalidOperationException($"Expected NXT 3 at 4 EXP on level 1 as the longplay shows, got {mExp.ExpToNextLevel(levels)}.");
                var wLv = new Wild3World(64) { ExperienceTable = levels };
                wLv.Party.Add(mExp);
                var bLv = new Wild3Battle(0, wLv, [new Wild3Enemy("Gob", 1, 1, 0, 0, 30)], randomSeed: 5);
                bLv.PartyAttack(0, 0);
                if (bLv.Outcome != Wild3BattleOutcome.Victory || mExp.Experience < 34 || mExp.Level != 3 || mExp.ExpToNextLevel(levels) != 63 - mExp.Experience)
                    throw new InvalidOperationException($"34 EXP or more in all did not make level 3 counting to 63: lv={mExp.Level} exp={mExp.Experience}.");
                mExp.Level = Wild3PartyMember.MaxLevel;
                if (mExp.ExpToNextLevel(levels) != 0)
                    throw new InvalidOperationException("Expected 0 EXP remaining at Lv100.");
            }

            // the drop: the executable's victory (0x1FF6C4) draws below 100 against the enemy's own rate, luck aside,
            // and the spoils stop at 24
            {
                var wLk = new Wild3World(64);
                wLk.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 30, 15, maxBullets: 6) { Luck = Wild3Luck.Best });
                for (int trial = 0; trial < 10; trial++)
                {
                    wLk.Party[0].Bullets = 6;
                    var always = new Wild3Enemy("Goblin", 1, 5, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100);
                    var bLk = new Wild3Battle(0, wLk, [always], randomSeed: 100 + trial);
                    bLk.PartyAttack(0, 0);
                    if (bLk.Outcome != Wild3BattleOutcome.Victory || bLk.DroppedItems.Count != 1 || bLk.DroppedItems[0] != Wild3ItemIds.HealBerry)
                        throw new InvalidOperationException($"A rate of 100 did not leave its item on trial {trial}.");
                    wLk.Party[0].Bullets = 6;
                    var never = new Wild3Enemy("Goblin", 1, 5, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 0);
                    var bNo = new Wild3Battle(0, wLk, [never], randomSeed: 200 + trial);
                    bNo.PartyAttack(0, 0);
                    if (bNo.DroppedItems.Count != 0)
                        throw new InvalidOperationException($"Best Luck made a rate of 0 leave an item on trial {trial}; retail draws against the rate alone.");
                }
                if (Wild3Battle.SpoilsLimit != 24)
                    throw new InvalidOperationException("A victory's spoils stop at 24 in the executable (0x5BECEE).");
            }

            // Phase 186: Retail 20/20 Millennium Puzzles EX File Key milestone & unified quest counter properties.
            {
                var wPz = new Wild3World(64);
                for (int i = 0; i < 19; i++)
                {
                    if (!wPz.SolvePuzzle(i)) throw new InvalidOperationException($"SolvePuzzle({i}) failed.");
                }
                if (wPz.SolvedPuzzleCount != 19 || wPz.ExFileKeys != 0)
                    throw new InvalidOperationException($"Unexpected state at 19/20 puzzles: count={wPz.SolvedPuzzleCount}, keys={wPz.ExFileKeys}.");
                if (!wPz.SolvePuzzle(19) || wPz.SolvedPuzzleCount != 20 || wPz.ExFileKeys != 1)
                    throw new InvalidOperationException($"20/20 Millennium Puzzles did not award +1 EX File Key: count={wPz.SolvedPuzzleCount}, keys={wPz.ExFileKeys}.");
                if (wPz.SolvePuzzle(19) || wPz.ExFileKeys != 1)
                    throw new InvalidOperationException("Duplicate SolvePuzzle(19) was not idempotent.");
            }

            // Phase 187: Wild3EventVm ResetExecutionState clears Accumulator + Wild3World DiscoveredLandmarkCount & OpenedDoorCount.
            {
                var vmIso = new Wild3EventVm();
                var mIso = vmIso.Create(new RecordingHost(), 32, 32);
                // Execute 0x05 (push const 77 -> accumulator) then 0x00 (end).
                byte[] code = [0x05, 0x00, 0x4D, 0x00, 0x00, 0x00];
                mIso.Start(new ScriptProgram("acc_test", "wild3.event", 0, code, [0], 0), 0);
                mIso.Run();
                vmIso.ResetExecutionState();
                if (vmIso.Accumulator != 0)
                    throw new InvalidOperationException($"Wild3EventVm.ResetExecutionState did not clear Accumulator (got {vmIso.Accumulator}).");

                var wCnt = new Wild3World(64);
                wCnt.DiscoverLocation(0);
                wCnt.DiscoverLocation(3);
                wCnt.SetItemCount(Wild3ItemIds.Duplicator, 2);
                wCnt.UnlockDoorWithDuplicator(1);
                wCnt.UnlockDoorWithDuplicator(4);
                if (wCnt.DiscoveredLandmarkCount != 2 || wCnt.OpenedDoorCount != 2)
                    throw new InvalidOperationException($"Counter mismatch: landmarks={wCnt.DiscoveredLandmarkCount}, doors={wCnt.OpenedDoorCount}.");
            }

            // Phase 188: Wild3World.ToggleBackRow & 25% physical damage mitigation contract.
            {
                var wRow = new Wild3World(64);
                wRow.Party.Add(new Wild3PartyMember("Clive", 5, 500, 30, 30, 20, maxBullets: 2));
                var bRow = new Wild3Battle(0, wRow, [new Wild3Enemy("Bandit", 1000, 40, 10, 10, 10)], randomSeed: 53);
                int frontDmg = bRow.EnemyAttack(0, 0);
                if (!wRow.ToggleBackRow(0) || !wRow.Party[0].BackRow)
                    throw new InvalidOperationException("ToggleBackRow did not enable BackRow.");
                int backDmg = bRow.EnemyAttack(0, 0);
                if (backDmg >= frontDmg)
                    throw new InvalidOperationException($"BackRow did not mitigate physical damage: front={frontDmg}, back={backDmg}.");
                if (wRow.ToggleBackRow(0) || wRow.Party[0].BackRow)
                    throw new InvalidOperationException("ToggleBackRow did not return to Front Row.");
            }

            // Phase 189: Wild3Enemy.FormatAffinitySummary across Weak, Resist, Null, Absorb & Normal.
            {
                var eNorm = new Wild3Enemy("Plain", 100, 10, 10, 5, 5);
                if (eNorm.FormatAffinitySummary().Length != 0)
                    throw new InvalidOperationException("All-Normal enemy should have empty FormatAffinitySummary.");
                var eMix = new Wild3Enemy("Chimera", 500, 20, 10, 10, 10,
                    affinities: new Wild3ElementAffinities(Wild3Affinity.Weak, Wild3Affinity.Absorb, Wild3Affinity.Normal, Wild3Affinity.Resist, Wild3Affinity.Normal, Wild3Affinity.Null));
                string sum = eMix.FormatAffinitySummary();
                if (sum != "W:Fire  R:Earth  N:Dark  A:Water")
                    throw new InvalidOperationException($"FormatAffinitySummary mismatch: {sum}");
            }

            // Phase 191: Wild3Battle.SelectBestMediumSlot across 3 Medium slots (Weak preference & Slot 0 empty fallback).
            {
                var wMs = new Wild3World(64);
                wMs.Party.Add(new Wild3PartyMember("Virginia", 5, 400, 30, 30, 20, maxBullets: 6));
                wMs.EquipMediumSlot(0, 0, 0); // Schturdark (Water)
                wMs.EquipMediumSlot(0, 1, 1); // Moor Gault (Fire)
                var eIce = new Wild3Enemy("IceBeast", 1000, 10, 10, 10, 10, weakElement: Wild3Element.Fire) { Analyzed = true };
                var bMs = new Wild3Battle(0, wMs, [eIce], randomSeed: 59);
                if (bMs.SelectBestMediumSlot(0, 0) != 1)
                    throw new InvalidOperationException($"SelectBestMediumSlot did not pick Fire Medium in Slot 1 for Fire-weak analyzed enemy (got {bMs.SelectBestMediumSlot(0, 0)}).");
                wMs.EquipMediumSlot(0, 0, -1); // Unequip Slot 0 -> should still pick Slot 1 even on unanalyzed enemy.
                eIce.Analyzed = false;
                if (bMs.SelectBestMediumSlot(0, 0) != 1)
                    throw new InvalidOperationException($"SelectBestMediumSlot did not fall back to Slot 1 when Slot 0 is empty (got {bMs.SelectBestMediumSlot(0, 0)}).");
            }

            // Phase 192: PartyArcana & PartyExtension 3-slot Medium weakness selection contract.
            {
                var wA3 = new Wild3World(64);
                wA3.Party.Add(new Wild3PartyMember("Gallows", 5, 400, 30, 30, 20, maxBullets: 4));
                wA3.EquipMediumSlot(0, 0, 0); // Schturdark (Water)
                wA3.EquipMediumSlot(0, 2, 1); // Moor Gault (Fire) in Slot 2
                var eF = new Wild3Enemy("Frost", 2000, 10, 10, 10, 10, weakElement: Wild3Element.Fire, resistElement: Wild3Element.Water) { Analyzed = true };
                var bA3 = new Wild3Battle(0, wA3, [eF], randomSeed: 61);
                wA3.Party[0].Fp = 100;
                int dArc = bA3.PartyArcana(0, 0, 25); // default element -> picks Slot 2 (Fire -> Weak!)
                if (dArc <= 0 || bA3.LastElementalAffinity != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"PartyArcana did not select Fire Medium in Slot 2: aff={bA3.LastElementalAffinity}.");
                int dExt = bA3.PartyExtension(0, 25);
                if (dExt <= 0 || bA3.LastElementalAffinity != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"PartyExtension did not select Fire Medium in Slot 2: aff={bA3.LastElementalAffinity}.");
            }

            // Phase 194: LearnBalancedPersonalSkill & GetPersonalSkillRank cover all 13 retail Personal Skills.
            {
                var wPs = new Wild3World(64);
                wPs.Party.Add(new Wild3PartyMember("Virginia", 14, 500, 30, 30, 20, maxBullets: 6) { PsPoints = 13 });
                var learnedSet = new System.Collections.Generic.HashSet<Wild3PersonalSkill>();
                for (int i = 0; i < 13; i++)
                {
                    Wild3PersonalSkill? sk = wPs.LearnBalancedPersonalSkill(0);
                    if (sk is null || !learnedSet.Add(sk.Value) || wPs.GetPersonalSkillRank(0, sk.Value) != 1)
                        throw new InvalidOperationException($"LearnBalancedPersonalSkill failed at step {i}: {sk}.");
                }
                if (wPs.Party[0].PsPoints != 0 || wPs.LearnBalancedPersonalSkill(0) is not null)
                    throw new InvalidOperationException("LearnBalancedPersonalSkill did not exhaust 13 PS Points cleanly.");
            }

            // Phase 195: Retail Misery halves FP gains consistently across Guard, Focus, Reload, and on-hit damage.
            {
                var wMis = new Wild3World(64);
                wMis.Party.Add(new Wild3PartyMember("Virginia", 5, 500, 30, 30, 20, maxBullets: 6));
                var bMis = new Wild3Battle(0, wMis, [new Wild3Enemy("Shade", 1000, 20, 10, 10, 10)], randomSeed: 67);
                wMis.Party[0].Fp = 0;
                wMis.Party[0].ForceChargeRank = 1;
                wMis.Party[0].Status = Wild3Status.Misery;
                // SCUS_972.03 0x001FDBF0..0x001FDC00: Misery clamps any positive FP gain to 1.
                bMis.PartyGuard(0); // +25 Force Charge -> +1 under Misery
                if (wMis.Party[0].Fp != 1)
                    throw new InvalidOperationException($"Misery did not clamp Force Charge Guard FP gain to 1 (got {wMis.Party[0].Fp}).");
                bMis.PartyFocus(0); // +35 -> +1 under Misery -> 2
                if (wMis.Party[0].Fp != 2)
                    throw new InvalidOperationException($"Misery did not clamp PartyFocus FP gain to 1 (got {wMis.Party[0].Fp}).");
                int misHit = bMis.EnemyAttack(0, 0);
                if (misHit <= 0 || wMis.Party[0].Fp != 3)
                    throw new InvalidOperationException($"Misery did not clamp retail EnemyAttack on-hit FP gain to +1 (hit={misHit}, fp={wMis.Party[0].Fp}).");
            }

            // Phase 196: EnemyAttackAll defensive parity (Medium DFP, BackRow, FullGuard, Glass, Fallen, TotalDamageTaken).
            {
                var wAoe = new Wild3World(64);
                wAoe.Party.Add(new Wild3PartyMember("Virginia", 5, 500, 30, 25, 20, maxBullets: 6) { Status = Wild3Status.Glass });
                wAoe.Party.Add(new Wild3PartyMember("Clive", 5, 500, 30, 25, 20, maxBullets: 2) { BackRow = true });
                wAoe.EquipMediumSlot(1, 0, 4); // Justine (+10 DFP)
                var bAoe = new Wild3Battle(0, wAoe, [new Wild3Enemy("Wyvern", 2000, 60, 20, 50, 50)], randomSeed: 71);
                bAoe.PartyFullGuard(1);
                int total = bAoe.EnemyAttackAll(0);
                int dmgGlass = 500 - wAoe.Party[0].Hp;
                int dmgTank = 500 - wAoe.Party[1].Hp;
                if (total != dmgGlass + dmgTank || bAoe.TotalDamageTaken != total || dmgTank * 4 >= dmgGlass)
                    throw new InvalidOperationException($"EnemyAttackAll parity mismatch: glass={dmgGlass}, tank={dmgTank}, total={total}, tracked={bAoe.TotalDamageTaken}.");
            }

            // Phase 197: PartyValiant, PartyDivide, PartyGravity, PartyTransferFp, and PartyCrossfire retail parity.
            {
                var wF = new Wild3World(32);
                wF.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 0, 30, 20, maxBullets: 6) { AttackerRank = 3 });
                wF.Party.Add(new Wild3PartyMember("Jet", 10, 500, 0, 30, 20, maxBullets: 6) { AttackerRank = 3, Status = Wild3Status.Misery });
                wF.EquipMediumSlot(0, 0, 0); // Fiery Rage
                int medAtp = Wild3World.TotalMediumBonus(wF.Party[0]).Atp;
                var e1 = new Wild3Enemy("Golem", 2000, 40, 100, 50, 50) { DefenseHalved = true };
                var bF = new Wild3Battle(0, wF, [e1], randomSeed: 73);
                wF.Party[0].Fp = 100; wF.Party[1].Fp = 100;
                if (bF.PartyTransferFp(0, 1, 25))
                    throw new InvalidOperationException("PartyTransferFp must reject recipient already at 100 FP.");
                wF.Party[1].Fp = 20;
                if (!bF.PartyTransferFp(0, 1, 20) || wF.Party[0].Fp != 80 || wF.Party[1].Fp != 21) // SCUS_972.03 0x001FDBF0: Misery clamps FP gain to +1
                    throw new InvalidOperationException($"PartyTransferFp Misery parity mismatch: src={wF.Party[0].Fp}, dst={wF.Party[1].Fp}.");
                wF.Party[0].Hp = 400; // 100 missing HP
                int effAtk0 = 30 + medAtp;
                int effAtk1 = 30;
                // retail #46 ATT Plus (0x20D708) + Case 25 (0x2119F8): (effAtk * 5 - 50 + 100 missing HP) * (80..119) / 100
                int valiantLow = Math.Max(0, effAtk0 * 5 - 50 + 100) * 80 / 100;
                int valiantHigh = Math.Max(0, effAtk0 * 5 - 50 + 100) * 119 / 100;
                int valiantDmg = bF.PartyValiant(0, 0, 50);
                if (medAtp <= 0 || valiantDmg < valiantLow || valiantDmg > valiantHigh || bF.TotalDamageDealt != valiantDmg)
                    throw new InvalidOperationException($"PartyValiant parity mismatch: dmg={valiantDmg}, expected {valiantLow} to {valiantHigh}, tracked={bF.TotalDamageDealt}.");
                wF.Party[0].Fp = 100; wF.Party[1].Fp = 100;
                int divideDmg = bF.PartyDivide(0, 25);
                if (divideDmg != effAtk0 * 6)
                    throw new InvalidOperationException($"PartyDivide parity mismatch: dmg={divideDmg}, expected={effAtk0 * 6}.");
                int crossDmg = bF.PartyCrossfire(0, 1, 0);
                // half again on the pair's retail attack with #46 ATT Plus (Power = 2+3=5)
                int crossBase = Math.Max(0, (effAtk0 + effAtk1) * 5 - 50) * 3 / 2;
                if (crossDmg < crossBase * 80 / 100 || crossDmg > crossBase * 119 / 100)
                    throw new InvalidOperationException($"PartyCrossfire parity mismatch: dmg={crossDmg}, expected {crossBase * 80 / 100} to {crossBase * 119 / 100}.");
            }
            // Phase 198: Sandcraft weapon loadout cycling and active transport upgrade summary.
            {
                var wT = new Wild3World(32) { Gella = 2000 };
                if (wT.UpgradeActiveTransport() != 0 || wT.ActiveTransportUpgradeSummary() != "Foot")
                    throw new InvalidOperationException("Foot transport should not upgrade.");
                wT.UnlockTransport(Wild3Transport.Sandcraft);
                wT.SetTransport(Wild3Transport.Sandcraft);
                if (wT.CycleSandcraftWeapon() != Wild3SandcraftWeapon.Torpedo || wT.CycleSandcraftWeapon() != Wild3SandcraftWeapon.Beam || wT.CycleSandcraftWeapon() != Wild3SandcraftWeapon.Cannon)
                    throw new InvalidOperationException("CycleSandcraftWeapon did not cycle Cannon->Torpedo->Beam->Cannon.");
                wT.CycleSandcraftWeapon(); // Torpedo
                int c1 = wT.UpgradeActiveTransport(); // Cannon Lv1 (300G)
                int c2 = wT.UpgradeActiveTransport(); // Hull Lv1 (300G)
                if (c1 != 300 || c2 != 300 || wT.SandcraftCannonLevel != 1 || wT.SandcraftHullLevel != 1 || wT.ActiveTransportUpgradeSummary() != "Sandcraft:Torpedo C1/H1")
                    throw new InvalidOperationException($"UpgradeActiveTransport Sandcraft mismatch: c1={c1}, c2={c2}, summary={wT.ActiveTransportUpgradeSummary()}.");
            }
            // Phase 199: Combat telemetry summary and GetCoveringAlly live protector check.
            {
                var wC = new Wild3World(32);
                wC.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 0, 30, 20));
                wC.Party.Add(new Wild3PartyMember("Clive", 5, 250, 0, 35, 25));
                var bC = new Wild3Battle(0, wC, [new Wild3Enemy("Bandit", 300, 40, 10, 20, 20)], randomSeed: 79);
                if (bC.GetCoveringAlly(0) != -1 || !bC.PartyCover(1, 0) || bC.GetCoveringAlly(0) != 1)
                    throw new InvalidOperationException("GetCoveringAlly did not report active protector.");
                int dealt = bC.PartyAttack(0, 0);
                int taken = bC.EnemyAttack(0, 0);
                string summary = bC.FormatCombatSummary();
                if (summary != $"Turns:{bC.Turn}  Dealt:{dealt}  Taken:{taken}")
                    throw new InvalidOperationException($"FormatCombatSummary mismatch: {summary}");
                wC.Party[1].Hp = 0;
                if (bC.GetCoveringAlly(0) != -1)
                    throw new InvalidOperationException("GetCoveringAlly must return -1 once protector falls.");
            }
            // Phase 201: Wild3EventVm ClearWait preserves Accumulator mid-script; ResetExecutionState clears it between scripts.
            {
                var evVm = new Wild3EventVm();
                var evMachine = evVm.Create(new RecordingHost());
                // Opcode 0x08 (Assign): value = 0x10 0x4D 0x00 (77), target = 0x11 (accumulator), then 0x00 (end).
                evMachine.Start(new ScriptProgram(Wild3EventVm.Name, "acc_test", 0, new byte[] { 0x08, 0x10, 0x4D, 0x00, 0x11, 0x00 }, [0], 0));
                evMachine.Run();
                if (evVm.Accumulator != 77)
                    throw new InvalidOperationException($"Wild3EventVm Accumulator expected 77, got {evVm.Accumulator}.");
                evVm.ClearWait();
                if (evVm.Accumulator != 77)
                    throw new InvalidOperationException($"Wild3EventVm.ClearWait must preserve Accumulator mid-script, got {evVm.Accumulator}.");
                evVm.ResetExecutionState();
                if (evVm.Accumulator != 0)
                    throw new InvalidOperationException($"Wild3EventVm.ResetExecutionState must clear Accumulator to 0, got {evVm.Accumulator}.");
            }
            // Phase 202: Out-of-battle status curing (CureBestStatusOutOfBattle & full-HP HealBestOutOfBattle).
            {
                var wS = new Wild3World(32);
                wS.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 0, 20, 15) { Status = Wild3Status.Poison | Wild3Status.Misery });
                wS.SetItemCount(Wild3ItemIds.Antidote, 1);
                wS.SetItemCount(Wild3ItemIds.PeppyAcorn, 1);
                var (id1, h1) = wS.HealBestOutOfBattle(0);
                if (id1 != Wild3ItemIds.Antidote || h1 != 0 || wS.Party[0].Status != Wild3Status.Misery || wS.GetItemCount(Wild3ItemIds.Antidote) != 0)
                    throw new InvalidOperationException($"HealBestOutOfBattle Poison cure mismatch: id={id1}, status={wS.Party[0].Status}.");
                var (id2, h2) = wS.HealBestOutOfBattle(0);
                if (id2 != Wild3ItemIds.PeppyAcorn || h2 != 0 || wS.Party[0].Status != Wild3Status.None || wS.GetItemCount(Wild3ItemIds.PeppyAcorn) != 0)
                    throw new InvalidOperationException($"HealBestOutOfBattle Misery cure mismatch (PeppyAcorn 0x1E220F): id={id2}, status={wS.Party[0].Status}.");
            }
            // Phase 203: Wild3Shop.Sell overflow-safe MaxGella capping.
            {
                var wCap = new Wild3World(32) { Gella = Wild3EventVm.MaxGella - 10 };
                wCap.SetItemCount(Wild3ItemIds.HealBerry, 5);
                int earned = Wild3Shop.CreateDefaultTownShop().Sell(wCap, Wild3ItemIds.HealBerry, 5);
                if (earned != 125 || wCap.Gella != Wild3EventVm.MaxGella || wCap.GetItemCount(Wild3ItemIds.HealBerry) != 0)
                    throw new InvalidOperationException($"Wild3Shop.Sell MaxGella cap mismatch: earned={earned}, gella={wCap.Gella}.");
            }
            // Phase 204: ReadSaveSummary active leader/Bestiary/EX Keys and StartNewGamePlus Foot/FP reset.
            {
                var wNg = new Wild3World(32);
                wNg.Party.Add(new Wild3PartyMember("Virginia", 12, 400, 0, 30, 20) { Fp = 99 });
                wNg.Party.Add(new Wild3PartyMember("Clive", 15, 500, 0, 40, 25) { Fp = 88, FpAdvanceRank = 2 });
                wNg.ActiveLeaderIndex = 1;
                wNg.AwardExFileKey(3);
                wNg.RecordDefeatedMonster(10);
                wNg.RecordDefeatedMonster(20);
                wNg.UnlockTransport(Wild3Transport.Lombardia);
                wNg.SetTransport(Wild3Transport.Lombardia);
                Wild3SaveSummary? sum = Wild3World.ReadSaveSummary(wNg.SaveToBytes());
                if (sum is not { } s || s.LeaderName != "Clive" || s.LeaderLevel != 15 || s.ExFileKeys != 3 || s.DefeatedMonsters != 2)
                    throw new InvalidOperationException($"ReadSaveSummary mismatch: {sum}");
                wNg.StartNewGamePlus();
                if (wNg.ActiveTransport != Wild3Transport.Foot || wNg.Party[0].Fp != 12 || wNg.Party[1].Fp != 25)
                    throw new InvalidOperationException($"StartNewGamePlus Foot/FP reset mismatch: transport={wNg.ActiveTransport}, fp0={wNg.Party[0].Fp}, fp1={wNg.Party[1].Fp}.");
            }
            // Phase 205: Wild3World.FormatCareerSummary.
            {
                var wCar = new Wild3World(32) { TotalSteps = 123, TotalBattlesWon = 4, TotalEscapes = 1, TotalGellaEarned = 950 };
                if (wCar.FormatCareerSummary() != "Steps:123  Wins:4  Escapes:1  Earned:950G")
                    throw new InvalidOperationException($"FormatCareerSummary mismatch: {wCar.FormatCareerSummary()}");
            }
            // Phase 206: Dispel neutralizes boss Charged AoE telegraph.
            {
                var wD = new Wild3World(32);
                wD.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 0, 30, 20));
                wD.Party.Add(new Wild3PartyMember("Jet", 20, 500, 0, 30, 20));
                var boss = new Wild3Enemy("Boss", 1000, 50, 10, 100, 100) { Hp = 200, Charged = true };
                var bD = new Wild3Battle(0, wD, [boss], randomSeed: 83, isBossBattle: true);
                wD.Party[0].Fp = 30;
                if (!bD.PartyDispelArcana(0, 0, 15) || boss.Charged)
                    throw new InvalidOperationException("PartyDispelArcana did not clear boss.Charged.");
                bD.EnemyTakeTurn(0, 0);
                if (wD.Party[1].Hp != 500)
                    throw new InvalidOperationException("Dispelled boss should not unleash AoE hitting non-targeted ally.");
            }
            // Phase 207: Wild3Battle.HasChargedEnemy and LivingEnemyCount state queries.
            {
                var wQ = new Wild3World(32);
                wQ.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 0, 30, 20));
                var foeA = new Wild3Enemy("A", 100, 20, 5, 10, 10) { Charged = true };
                var foeB = new Wild3Enemy("B", 100, 20, 5, 10, 10);
                var bQ = new Wild3Battle(0, wQ, [foeA, foeB], randomSeed: 89);
                if (!bQ.HasChargedEnemy || bQ.LivingEnemyCount != 2)
                    throw new InvalidOperationException($"Initial battle state query mismatch: charged={bQ.HasChargedEnemy}, alive={bQ.LivingEnemyCount}.");
                foeA.Hp = 0;
                if (bQ.HasChargedEnemy || bQ.LivingEnemyCount != 1)
                    throw new InvalidOperationException($"Post-KO battle state query mismatch: charged={bQ.HasChargedEnemy}, alive={bQ.LivingEnemyCount}.");
            }
            // Phase 208: CompletedPrologueCount and Chapter 1 StoryBeat lockstep.
            {
                var wP = new Wild3World(32);
                for (int i = 0; i < 4; i++) wP.CompletePrologue(i);
                if (wP.CompletedPrologueCount != 4 || wP.CurrentChapter != 1)
                    throw new InvalidOperationException($"CompletePrologue lockstep mismatch: count={wP.CompletedPrologueCount}, ch={wP.CurrentChapter}, beat={wP.StoryBeat}.");
            }
            // Phase 209: Retail Migrant Level cap (MaxMigrantLevel = 20) and Migrant Seal guard.
            {
                var wM = new Wild3World(32) { MigrantLevel = 19 };
                wM.SetItemCount(Wild3ItemIds.MigrantSeal, 2);
                if (!wM.UseMigrantSealItem() || wM.MigrantLevel != Wild3World.MaxMigrantLevel || wM.GetItemCount(Wild3ItemIds.MigrantSeal) != 1)
                    throw new InvalidOperationException($"First MigrantSeal to Lv20 failed: lv={wM.MigrantLevel}, qty={wM.GetItemCount(Wild3ItemIds.MigrantSeal)}.");
                if (wM.UseMigrantSealItem() || wM.MigrantLevel != Wild3World.MaxMigrantLevel || wM.GetItemCount(Wild3ItemIds.MigrantSeal) != 1)
                    throw new InvalidOperationException("UseMigrantSealItem must not waste a seal at Lv20.");
                wM.AddMigrantSeal();
                if (wM.MigrantLevel != Wild3World.MaxMigrantLevel)
                    throw new InvalidOperationException($"AddMigrantSeal exceeded cap: lv={wM.MigrantLevel}.");
            }
            // Phase 211 / Wave 12: Post-battle retail Gella Boost (#50, 0x233E80) & EXP Boost (#49, 0x233EDC), status clearing, MaxGella safety.
            {
                var wV = new Wild3World(32) { Gella = Wild3EventVm.MaxGella - 5 };
                wV.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 0, 80, 20) { GellaBoostRank = 4, ExpBoostRank = 1 });
                wV.Party.Add(new Wild3PartyMember("Jet", 10, 300, 0, 60, 20) { Status = Wild3Status.Sleep | Wild3Status.Confusion | Wild3Status.Poison });
                var bV = new Wild3Battle(0, wV, [new Wild3Enemy("Slime", 10, 5, 0, 100, 100)], randomSeed: 97);
                bV.PartyAttack(0, 0);
                if (bV.Outcome != Wild3BattleOutcome.Victory || wV.Gella != Wild3EventVm.MaxGella)
                    throw new InvalidOperationException($"Victory outcome/MaxGella mismatch: outcome={bV.Outcome}, gella={wV.Gella}.");
                if (wV.Party[1].Status != Wild3Status.Poison)
                    throw new InvalidOperationException($"Post-battle status cleanup mismatch: expected Poison only, got {wV.Party[1].Status}.");
                bool hasGellaTag = false, hasExpTag = false;
                foreach (string t in bV.BonusTags) { if (t.Contains("Gella Boost (2x Gella)")) hasGellaTag = true; if (t.Contains("EXP Boost (+10%)")) hasExpTag = true; }
                if (!hasGellaTag || !hasExpTag)
                    throw new InvalidOperationException($"Missing retail Gella/EXP Boost BonusTags: {string.Join(", ", bV.BonusTags)}");
                // Per-Drifter EXP Boost: Virginia (+10% -> 110), Jet (+0% -> 100).
                if (bV.LastGainedExpPerMember.Count != 2 || bV.LastGainedExpPerMember[0] != 110 || bV.LastGainedExpPerMember[1] != 100)
                    throw new InvalidOperationException($"Per-Drifter EXP Boost (#49, 0x233EDC) mismatch: [{string.Join(",", bV.LastGainedExpPerMember)}].");
            }
            // Phase 212: Escape and PartyEscapeWithTeleportOrb clear battle-only statuses while preserving persistent ailments.
            {
                var wE = new Wild3World(32);
                wE.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 0, 20, 15) { Status = Wild3Status.Paralysis | Wild3Status.Sleep | Wild3Status.Disease });
                var bE1 = new Wild3Battle(0, wE, [new Wild3Enemy("Gob", 50, 10, 5, 10, 10)], randomSeed: 101);
                if (!bE1.Escape() || wE.Party[0].Status != Wild3Status.Disease)
                    throw new InvalidOperationException($"Escape status cleanup mismatch: {wE.Party[0].Status}");
                wE.Party[0].Status = Wild3Status.Confusion | Wild3Status.Poison;
                wE.SetItemCount(Wild3ItemIds.TeleportOrb, 1);
                var bE2 = new Wild3Battle(0, wE, [new Wild3Enemy("Gob", 50, 10, 5, 10, 10)], randomSeed: 102);
                if (!bE2.PartyEscapeWithTeleportOrb() || wE.Party[0].Status != Wild3Status.Poison)
                    throw new InvalidOperationException($"TeleportOrb Escape status cleanup mismatch: {wE.Party[0].Status}");
            }
            // Phase 213: RetryWithGimelCoin performs a clean Turn-0 battle reset (buffs, debuffs, telemetry, No Damage eligibility).
            {
                var wR = new Wild3World(32);
                wR.SetItemCount(Wild3ItemIds.GimelCoin, 1);
                wR.Party.Add(new Wild3PartyMember("Virginia", 10, 50, 0, 100, 10));
                var eR = new Wild3Enemy("Boss", 50, 200, 10, 50, 50) { DefenseHalved = true, SpeedHalved = true, Charged = true };
                var bR = new Wild3Battle(0, wR, [eR], randomSeed: 109, isBossBattle: true);
                wR.Party[0].Fp = 50;
                bR.PartyProtectArcana(0, 20);
                bR.EnemyAttack(0, 0); // KOs Virginia -> Defeat
                if (bR.Outcome != Wild3BattleOutcome.Defeat || !bR.RetryWithGimelCoin())
                    throw new InvalidOperationException("Expected Defeat and successful Gimel Coin retry.");
                if (bR.Turn != 0 || bR.TotalDamageTaken != 0 || bR.PartyProtected || eR.DefenseHalved || eR.SpeedHalved || eR.Charged)
                    throw new InvalidOperationException("RetryWithGimelCoin did not fully reset per-battle state.");
                bR.PartyAttack(0, 0); // Clean 1-shot Victory on retry
                if (bR.Outcome != Wild3BattleOutcome.Victory || bR.BonusMultiplier != 1.0f)
                    throw new InvalidOperationException($"A clean Gimel Coin retry should win at the longplay's x 1.0 rate: mult={bR.BonusMultiplier}.");
            }
            // Phase 214: Wild3Battle.PartyUseItem guards KO, Disease, and full-HP targets before consuming berries.
            {
                var wI = new Wild3World(32);
                wI.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 0, 20, 15) { Hp = 0, Status = Wild3Status.Fallen });
                wI.Party.Add(new Wild3PartyMember("Jet", 5, 300, 0, 20, 15) { Hp = 100, Status = Wild3Status.Disease });
                wI.Party.Add(new Wild3PartyMember("Clive", 5, 300, 0, 20, 15));
                wI.SetItemCount(Wild3ItemIds.HealBerry, 3);
                wI.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                var bI = new Wild3Battle(0, wI, [new Wild3Enemy("Gob", 100, 10, 5, 10, 10)], randomSeed: 113);
                if (bI.PartyUseItem(Wild3ItemIds.HealBerry, 0) != 0 || wI.Party[0].Hp != 0 || wI.GetItemCount(Wild3ItemIds.HealBerry) != 3)
                    throw new InvalidOperationException("HealBerry must not revive KO target or consume item.");
                if (bI.PartyUseItem(Wild3ItemIds.HealBerry, 1) != 0 || wI.GetItemCount(Wild3ItemIds.HealBerry) != 3)
                    throw new InvalidOperationException("HealBerry must not be consumed on Diseased target.");
                if (bI.PartyUseItem(Wild3ItemIds.HealBerry, 2) != 0 || wI.GetItemCount(Wild3ItemIds.HealBerry) != 3)
                    throw new InvalidOperationException("HealBerry must not be consumed on full-HP target.");
                if (bI.PartyUseItem(Wild3ItemIds.Ambrosia, 1) != 200 || wI.Party[1].Status != Wild3Status.None || wI.Party[0].Hp != 0 || wI.GetItemCount(Wild3ItemIds.Ambrosia) != 0)
                    throw new InvalidOperationException("Single-target Ambrosia (Act#165) should cure Disease and restore missing HP on target 1 only.");
            }
            // Phase 215: Mystic + ReviveFruit party-wide revive and full-HP Mystic/Ambrosia waste guards.
            {
                var wMy = new Wild3World(32);
                wMy.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 0, 20, 15));
                wMy.Party.Add(new Wild3PartyMember("Jet", 10, 200, 0, 20, 15) { Hp = 0, Status = Wild3Status.Fallen });
                wMy.Party.Add(new Wild3PartyMember("Clive", 10, 300, 0, 20, 15) { Hp = 0, Status = Wild3Status.Fallen });
                wMy.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
                wMy.SetItemCount(Wild3ItemIds.HealBerry, 1);
                wMy.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                var bMy = new Wild3Battle(0, wMy, [new Wild3Enemy("Gob", 100, 10, 5, 10, 10)], randomSeed: 127);
                wMy.Party[0].Fp = 50;
                if (bMy.PartyMystic(0, Wild3ItemIds.HealBerry, 25) != 0 || wMy.Party[0].Fp != 50 || wMy.GetItemCount(Wild3ItemIds.HealBerry) != 1)
                    throw new InvalidOperationException("PartyMystic must not waste FP or berry when living allies are full HP.");
                // SCUS_972.03 Action #153 Case 13 (0x210F78): Mystic + ReviveFruit revives to 25% MaxHP (200/4=50, 300/4=75 -> total 125)
                int rev = bMy.PartyMystic(0, Wild3ItemIds.ReviveFruit, 25);
                if (rev != 125 || wMy.Party[1].Hp != 50 || wMy.Party[2].Hp != 75 || wMy.GetItemCount(Wild3ItemIds.ReviveFruit) != 0)
                    throw new InvalidOperationException($"Mystic+ReviveFruit failed: rev={rev}, hp1={wMy.Party[1].Hp}, hp2={wMy.Party[2].Hp}.");
                wMy.Party[1].Hp = 200; wMy.Party[2].Hp = 300;
                if (bMy.PartyUseItem(Wild3ItemIds.Ambrosia, 0) != 0 || wMy.GetItemCount(Wild3ItemIds.Ambrosia) != 1)
                    throw new InvalidOperationException("Ambrosia must not be wasted when all party members are alive, full HP, and healthy.");
            }
            // Phase 216: Mystic + Status Remedy party-wide cure (Antidote & Medicine).
            {
                var wRem = new Wild3World(32);
                wRem.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 0, 20, 15) { Status = Wild3Status.Poison });
                wRem.Party.Add(new Wild3PartyMember("Jet", 10, 200, 0, 20, 15) { Status = Wild3Status.Poison | Wild3Status.Disease });
                wRem.SetItemCount(Wild3ItemIds.Antidote, 1);
                wRem.SetItemCount(Wild3ItemIds.Medicine, 1);
                var bRem = new Wild3Battle(0, wRem, [new Wild3Enemy("Gob", 100, 10, 5, 10, 10)], randomSeed: 131);
                wRem.Party[0].Fp = 60;
                int c1 = bRem.PartyMystic(0, Wild3ItemIds.Antidote, 25);
                if (c1 != 2 || wRem.Party[0].Status != Wild3Status.None || wRem.Party[1].Status != Wild3Status.Disease)
                    throw new InvalidOperationException($"Mystic+Antidote mismatch: cured={c1}, s0={wRem.Party[0].Status}, s1={wRem.Party[1].Status}.");
                int c2 = bRem.PartyMystic(0, Wild3ItemIds.Medicine, 25);
                if (c2 != 1 || wRem.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException($"Mystic+Medicine mismatch: cured={c2}, s1={wRem.Party[1].Status}.");
            }
            // Phase 217: RestAtInn and UseCampTent restore MP, normalize Bad/Worst Luck while preserving Good/Best, and reject negative cost.
            {
                var wInn = new Wild3World(32) { Gella = 100 };
                wInn.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 40, 20, 15) { Hp = 50, Mp = 5, Luck = Wild3Luck.Worst });
                wInn.Party.Add(new Wild3PartyMember("Jet", 5, 200, 40, 20, 15) { Luck = Wild3Luck.Best });
                if (wInn.RestAtInn(-10))
                    throw new InvalidOperationException("RestAtInn must reject negative cost.");
                if (!wInn.RestAtInn(50) || wInn.Gella != 50 || wInn.Party[0].Mp != 40 || wInn.Party[0].Luck != Wild3Luck.Normal || wInn.Party[1].Luck != Wild3Luck.Best)
                    throw new InvalidOperationException($"RestAtInn parity mismatch: mp={wInn.Party[0].Mp}, luck0={wInn.Party[0].Luck}, luck1={wInn.Party[1].Luck}.");
            }
            // Phase 218: UseSeedPowder growing-plot guard and ExchangeRelicCoin MaxGella guard.
            {
                var wG = new Wild3World(32) { Gella = Wild3EventVm.MaxGella };
                wG.SetItemCount(Wild3ItemIds.SeedPowder, 2);
                wG.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                wG.SetItemCount(Wild3ItemIds.HealBerry, 1);
                if (wG.UseSeedPowder() || wG.GetItemCount(Wild3ItemIds.SeedPowder) != 2)
                    throw new InvalidOperationException("UseSeedPowder must not be consumed when no plots are growing.");
                if (wG.ExchangeRelicCoin() || wG.GetItemCount(Wild3ItemIds.RelicCoin) != 1)
                    throw new InvalidOperationException("ExchangeRelicCoin must not be consumed at MaxGella.");
                wG.PlantBerry(0, Wild3ItemIds.HealBerry);
                if (!wG.UseSeedPowder() || wG.ReadyGardenPlots != 1 || wG.GetItemCount(Wild3ItemIds.SeedPowder) != 1)
                    throw new InvalidOperationException("UseSeedPowder did not mature growing plot.");
                if (wG.UseSeedPowder() || wG.GetItemCount(Wild3ItemIds.SeedPowder) != 1)
                    throw new InvalidOperationException("UseSeedPowder must not be consumed when all plots are already mature.");
            }
            // Phase 219: Unified AddGella career tracking across ClaimBounty, OpenGrabBag, and ExchangeRelicCoin.
            {
                var wGe = new Wild3World(32);
                wGe.Party.Add(new Wild3PartyMember("Virginia", 1, 200, 0, 20, 10));
                wGe.RecordDefeatedMonster(12);
                wGe.ClaimBounty(0, 12, 450);
                wGe.SetItemCount(Wild3ItemIds.BigGrabBag, 1);
                wGe.OpenGrabBag(big: true, 0);
                wGe.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                wGe.ExchangeRelicCoin();
                if (wGe.Gella != 1450 || wGe.TotalGellaEarned != 1450 || wGe.Party[0].Experience != 1000)
                    throw new InvalidOperationException($"AddGella/GrabBag tracking mismatch: gella={wGe.Gella}, earned={wGe.TotalGellaEarned}, exp={wGe.Party[0].Experience}.");
            }
            // Phase 221: Reflect Arcana LastReflectedDamage/TotalDamageDealt tracking and Support Arcana Force Mastery.
            {
                var wRef = new Wild3World(32);
                wRef.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 0, 30, 20));
                var foe = new Wild3Enemy("Mage", 40, 20, 10, 50, 50, magic: 45);
                var bRef = new Wild3Battle(0, wRef, [foe], randomSeed: 137);
                wRef.Party[0].Fp = 50;
                if (!bRef.PartyReflectArcana(0, 0, 25))
                    throw new InvalidOperationException("PartyReflectArcana failed.");
                int dmgToParty = bRef.EnemyMagicAttack(0, 0);
                if (dmgToParty != 0 || bRef.LastReflectedDamage <= 0 || bRef.TotalDamageDealt != bRef.LastReflectedDamage || bRef.Outcome != Wild3BattleOutcome.Victory || bRef.BonusMultiplier != 1.0f)
                    throw new InvalidOperationException($"Reflect parity mismatch: dmg={dmgToParty}, ref={bRef.LastReflectedDamage}, dealt={bRef.TotalDamageDealt}, mult={bRef.BonusMultiplier}.");
            }
            // Phase 222: Single authoritative ResolveStatusCureMask (Pinwheel=Confusion, PeppyAcorn=Sleep) and healthy-target guards.
            {
                if (Wild3World.ResolveStatusCureMask(Wild3ItemIds.Pinwheel) != Wild3Status.Confusion
                    || Wild3World.ResolveStatusCureMask(Wild3ItemIds.PeppyAcorn) != Wild3Status.Misery
                    || Wild3World.ResolveStatusCureMask(Wild3ItemIds.BreathMint) != Wild3Status.Sleep
                    || Wild3World.ResolveStatusCureMask(Wild3ItemIds.SeedPowder) != Wild3Status.Glass
                    || Wild3World.ResolveStatusCureMask(Wild3ItemIds.Magicleanser) != Wild3Status.Bronze
                    || Wild3World.ResolveStatusCureMask(Wild3ItemIds.HolyRoot) != ~Wild3Status.Fallen)
                    throw new InvalidOperationException("ResolveStatusCureMask retail mapping mismatch (0x1E20E3..0x1E2350).");
                var wCu = new Wild3World(32);
                wCu.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 0, 20, 15));
                wCu.SetItemCount(Wild3ItemIds.Antidote, 1);
                var bCu = new Wild3Battle(0, wCu, [new Wild3Enemy("Gob", 100, 10, 5, 10, 10)], randomSeed: 139);
                wCu.Party[0].Fp = 40;
                if (bCu.PartyCureStatusItem(Wild3ItemIds.Antidote, 0) || wCu.GetItemCount(Wild3ItemIds.Antidote) != 1)
                    throw new InvalidOperationException("PartyCureStatusItem must not waste Antidote on healthy target.");
                if (bCu.PartyRemedyArcana(0, 0, 20) || wCu.Party[0].Fp != 40)
                    throw new InvalidOperationException("PartyRemedyArcana must not waste FP on healthy target.");
            }
            // Phase 223: Idempotent / no-waste FP guards across Heal, Support, Debuff Arcana & Force buffs.
            {
                var wId = new Wild3World(16);
                wId.Party.Add(new Wild3PartyMember("Virginia", 12, 300, 50, 35, 25));
                var bId = new Wild3Battle(0, wId, [new Wild3Enemy("Golem", 500, 20, 15, 10, 10)], randomSeed: 140);
                wId.Party[0].Fp = 100;
                if (bId.PartyHealArcana(0, 0, 15) != 0 || wId.Party[0].Fp != 100)
                    throw new InvalidOperationException("PartyHealArcana must not waste FP on full-HP ally.");
                if (!bId.PartyProtectArcana(0, 20) || bId.PartyProtectArcana(0, 20) || wId.Party[0].Fp != 80)
                    throw new InvalidOperationException("PartyProtectArcana must reject redundant cast without spending FP.");
                if (!bId.PartyShieldArcana(0, 20) || bId.PartyShieldArcana(0, 20) || wId.Party[0].Fp != 60)
                    throw new InvalidOperationException("PartyShieldArcana must reject redundant cast without spending FP.");
                if (!bId.PartyFragileArcana(0, 0, 20) || bId.PartyFragileArcana(0, 0, 20) || wId.Party[0].Fp != 40)
                    throw new InvalidOperationException("PartyFragileArcana must reject redundant cast without spending FP.");
                if (!bId.PartyFeebleMindArcana(0, 0, 20) || bId.PartyFeebleMindArcana(0, 0, 20) || wId.Party[0].Fp != 20)
                    throw new InvalidOperationException("PartyFeebleMindArcana must reject redundant cast without spending FP.");
                if (!bId.PartySlowArcana(0, 0, 20) || bId.PartySlowArcana(0, 0, 20) || wId.Party[0].Fp != 0)
                    throw new InvalidOperationException("PartySlowArcana must reject redundant cast without spending FP.");
                wId.Party[0].Fp = 100;
                if (bId.PartyDecelerateArcana(0, 30) || wId.Party[0].Fp != 100)
                    throw new InvalidOperationException("PartyDecelerateArcana must not spend FP when all living enemies are already slowed.");
                if (!bId.PartyQuickArcana(0, 0, 20) || bId.PartyQuickArcana(0, 0, 20) || wId.Party[0].Fp != 80)
                    throw new InvalidOperationException("PartyQuickArcana must reject redundant cast without spending FP.");
                if (!bId.PartyReflectArcana(0, 0, 25) || bId.PartyReflectArcana(0, 0, 25) || wId.Party[0].Fp != 55)
                    throw new InvalidOperationException("PartyReflectArcana must reject redundant cast without spending FP.");
                if (!bId.PartyInspireArcana(0, 0, 20) || bId.PartyInspireArcana(0, 0, 20) || wId.Party[0].Fp != 35)
                    throw new InvalidOperationException("PartyInspireArcana must reject redundant cast without spending FP.");
                if (!bId.PartyAccelerator(0, 25) || bId.PartyAccelerator(0, 25) || wId.Party[0].Fp != 10)
                    throw new InvalidOperationException("PartyAccelerator must reject redundant cast without spending FP.");
                wId.Party[0].Fp = 100;
                if (!bId.PartyHyper(0, 50) || bId.PartyHyper(0, 50) || wId.Party[0].Fp != 50)
                    throw new InvalidOperationException("PartyHyper must reject redundant cast without spending FP.");
            }
            // Phase 224: Hyper/Inspire ARM shot & Crossfire parity + FormatMemberBuffTags().
            {
                var wHy = new Wild3World(16);
                wHy.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 40, 20, maxBullets: 6));
                wHy.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 40, 20, maxBullets: 6));
                var bHy = new Wild3Battle(0, wHy, [new Wild3Enemy("GolemA", 5000, 20, 20, 10, 10), new Wild3Enemy("GolemB", 5000, 20, 20, 10, 10)], randomSeed: 141);
                // Compare at equal 0 post-cost FP so Hyper (+100% additive) isolates cleanly from retail +FP% scaling (0x00213A7C).
                wHy.Party[0].Fp = 15;
                int basePierce = bHy.PartyPierceShot(0, 0, 15);
                wHy.Party[0].Fp = 65;
                bHy.PartyHyper(0, 50);
                if (!bHy.FormatMemberBuffTags(0).Contains("[HYPER]"))
                    throw new InvalidOperationException("FormatMemberBuffTags missing [HYPER].");
                int hyperPierce = bHy.PartyPierceShot(0, 0, 15);
                // each shot rolls the retail 80 to 119 percent afresh, so the doubled shot lies within that roll of twice the first
                if (hyperPierce < basePierce * 2 * 80 / 119 || hyperPierce > basePierce * 2 * 119 / 80)
                    throw new InvalidOperationException($"PartyPierceShot Hyper mismatch: base={basePierce}, hyper={hyperPierce}.");
                // SCUS_972.03 0x00213B88 / 0x0020572C: Hyper (0x26F0) is a 3..6 turn timed buff, NOT consumed by a single attack.
                if (!bHy.FormatMemberBuffTags(0).Contains("[HYPER]") || bHy.GetHyperTurns(0) is < 3 or > 6)
                    throw new InvalidOperationException($"PartyPierceShot must NOT consume Hyper (turns={bHy.GetHyperTurns(0)}).");
                bHy.PartyEraserAllyArcana(0, 0, 0);
                wHy.Party[0].Bullets = 6; wHy.Party[0].Fp = 20;
                int baseScatter = bHy.PartyScatterShot(0, 20);
                wHy.Party[0].Fp = 70;
                bHy.PartyHyper(0, 50);
                int hyperScatter = bHy.PartyScatterShot(0, 20);
                if (hyperScatter < baseScatter * 2 * 80 / 119 || hyperScatter > baseScatter * 2 * 119 / 80)
                    throw new InvalidOperationException($"PartyScatterShot Hyper mismatch: base={baseScatter}, hyper={hyperScatter}.");
                bHy.PartyEraserAllyArcana(0, 0, 0);
                wHy.Party[0].Bullets = 6; wHy.Party[0].Fp = 50;
                int baseRep = bHy.PartyReplay(0, 0, 50);
                wHy.Party[0].Fp = 100;
                bHy.PartyHyper(0, 50);
                int hyperRep = bHy.PartyReplay(0, 0, 50);
                if (hyperRep < baseRep * 2 * 80 / 119 || hyperRep > baseRep * 2 * 119 / 80)
                    throw new InvalidOperationException($"PartyReplay Hyper mismatch: base={baseRep}, hyper={hyperRep}.");
                bHy.PartyEraserAllyArcana(0, 0, 0);
                wHy.Party[0].Bullets = 6; wHy.Party[1].Bullets = 6; wHy.Party[0].Fp = 100; wHy.Party[1].Fp = 100;
                int baseCf = bHy.PartyCrossfire(0, 1, 0);
                wHy.Party[0].Fp = 100; wHy.Party[1].Fp = 100;
                bHy.PartyHyper(0, 50); bHy.PartyHyper(1, 50);
                int hyperCf = bHy.PartyCrossfire(0, 1, 0);
                if (hyperCf < baseCf * 2 - 2)
                    throw new InvalidOperationException($"PartyCrossfire Hyper mismatch: base={baseCf}, hyper={hyperCf}.");
                wHy.Party[0].Fp = 100;
                bHy.PartyReflectArcana(0, 0, 25);
                bHy.PartyQuickArcana(0, 0, 20);
                bHy.PartyInspireArcana(0, 0, 20);
                bHy.PartyAccelerator(0, 25);
                bHy.PartyCover(1, 0);
                string tags = bHy.FormatMemberBuffTags(0);
                if (!tags.Contains("[INSPIRE]") || !tags.Contains("[REFLECT]") || !tags.Contains("[HASTE]") || !tags.Contains("[ACCEL]") || !tags.Contains("[COVER]"))
                    throw new InvalidOperationException($"FormatMemberBuffTags missing expected badges: {tags}");
            }
            // Phase 225: EvaluateOutcome Defeat preservation on EnemySelfDestruct, zero rewards for EnemyFlee, single-turn EnemyMagicAll.
            {
                var wFl = new Wild3World(16);
                wFl.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 50, 30, 20));
                wFl.Party.Add(new Wild3PartyMember("Jet", 10, 300, 50, 30, 20));
                var bFl = new Wild3Battle(0, wFl, [new Wild3Enemy("Runner", 100, 10, 5, 500, 500, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100, monsterId: 77)], randomSeed: 142);
                int tBefore = bFl.Turn;
                bFl.EnemyMagicAll(0);
                if (bFl.Turn != tBefore + 1)
                    throw new InvalidOperationException($"EnemyMagicAll must increment Turn by 1, got {bFl.Turn - tBefore}.");
                if (!bFl.EnemyFlee(0) || bFl.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException("EnemyFlee did not end battle cleanly.");
                if (bFl.LastGainedGella != 0 || bFl.LastGainedExp != 0 || bFl.DroppedItems.Count != 0 || wFl.HasDefeatedMonster(77))
                    throw new InvalidOperationException($"Fled enemy must not award Gella/EXP/Drops/Bestiary: gella={bFl.LastGainedGella}, exp={bFl.LastGainedExp}.");

                var wSd = new Wild3World(16);
                wSd.Party.Add(new Wild3PartyMember("Virginia", 1, 10, 10, 10, 1));
                var bomb = new Wild3Enemy("Bomb", 200, 500, 10, 999, 999);
                bomb.Charged = true;
                var bSd = new Wild3Battle(0, wSd, [bomb], randomSeed: 143);
                bSd.EnemySelfDestruct(0);
                if (bSd.Outcome != Wild3BattleOutcome.Defeat || bomb.Charged)
                    throw new InvalidOperationException($"EnemySelfDestruct party wipe must remain Defeat and clear Charged: outcome={bSd.Outcome}, charged={bomb.Charged}.");
            }
            // Phase 226: Wild3World.CureMemberStatus ResolveStatusCureMask parity, ReviveMember item guard, HealBestOutOfBattle Disease fallback.
            {
                var wCm = new Wild3World(16);
                wCm.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 50, 30, 20));
                wCm.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wCm.SetItemCount(Wild3ItemIds.Antidote, 2);
                wCm.SetItemCount(Wild3ItemIds.HolyRoot, 1);
                wCm.Party[0].Status = Wild3Status.Disease;
                if (wCm.CureMemberStatus(0, Wild3ItemIds.Antidote) || wCm.GetItemCount(Wild3ItemIds.Antidote) != 2)
                    throw new InvalidOperationException("CureMemberStatus must not cure Disease with Antidote.");
                if (wCm.CureMemberStatus(0, Wild3ItemIds.HealBerry) || wCm.GetItemCount(Wild3ItemIds.HealBerry) != 2)
                    throw new InvalidOperationException("CureMemberStatus must reject non-remedy HealBerry.");
                var (itemUsed, hpRestored) = wCm.HealBestOutOfBattle(0);
                if (itemUsed != Wild3ItemIds.HolyRoot || hpRestored != 0 || wCm.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException($"HealBestOutOfBattle must cure full-HP Disease via HolyRoot (0x1E22E6): item={itemUsed}, status={wCm.Party[0].Status}.");
                wCm.Party[0].Hp = 0;
                wCm.Party[0].Status = Wild3Status.Fallen | Wild3Status.Poison;
                if (wCm.CureMemberStatus(0, Wild3ItemIds.Antidote) || wCm.GetItemCount(Wild3ItemIds.Antidote) != 2)
                    throw new InvalidOperationException("CureMemberStatus must not run on KO target.");
                if (wCm.ReviveMember(0, Wild3ItemIds.HealBerry) || wCm.GetItemCount(Wild3ItemIds.HealBerry) != 2)
                    throw new InvalidOperationException("ReviveMember must reject non-ReviveFruit item.");
            }
            // Phase 228: Guardian Summon FeebleMind + SorceryRank scaling & Wild3Shop.Sell TotalGellaEarned parity.
            {
                var wSu = new Wild3World(16);
                wSu.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 50, 40, 20));
                wSu.Party[0].EquippedMediumId = 0; // Fire medium
                var eSu1 = new Wild3Enemy("BossA", 5000, 20, 20, 10, 10, magicDefense: 100);
                var bSu1 = new Wild3Battle(0, wSu, [eSu1], randomSeed: 144);
                wSu.Party[0].Fp = 100;
                int baseSum = bSu1.PartySummonGuardian(0, 0);

                var wSu2 = new Wild3World(16);
                wSu2.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 50, 40, 20) { SorceryRank = 2 });
                wSu2.Party[0].EquippedMediumId = 0;
                var eSu2 = new Wild3Enemy("BossB", 5000, 20, 20, 10, 10, magicDefense: 100) { MagicDefenseHalved = true };
                var bSu2 = new Wild3Battle(0, wSu2, [eSu2], randomSeed: 144);
                wSu2.Party[0].Fp = 100;
                int boostedSum = bSu2.PartySummonGuardian(0, 0);
                if (boostedSum <= baseSum)
                    throw new InvalidOperationException($"PartySummonGuardian did not scale with FeebleMind/SorceryRank: base={baseSum}, boosted={boostedSum}.");

                var shopSell = Wild3Shop.CreateDefaultTownShop();
                wSu.SetItemCount(Wild3ItemIds.HealBerry, 2);
                long earnedBefore = wSu.TotalGellaEarned;
                int sold = shopSell.Sell(wSu, Wild3ItemIds.HealBerry, 2);
                if (sold != 50 || wSu.TotalGellaEarned != earnedBefore + 50)
                    throw new InvalidOperationException($"Wild3Shop.Sell did not record TotalGellaEarned: sold={sold}, totalEarned={wSu.TotalGellaEarned}.");
            }
            // Phase 229: Wild3EventVm.Gella TotalGellaEarned tracking & StartNewGamePlus MP/Luck/ActiveLeaderIndex parity.
            {
                var wNg = new Wild3World(16);
                wNg.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 60, 40, 20) { Mp = 5, Luck = Wild3Luck.Worst });
                wNg.Party.Add(new Wild3PartyMember("Jet", 20, 400, 60, 40, 20) { Luck = Wild3Luck.Best });
                wNg.ActiveLeaderIndex = 1;
                var vmG = new Wild3EventVm(wNg);
                vmG.Gella = 750;
                if (wNg.Gella != 750 || wNg.TotalGellaEarned != 750)
                    throw new InvalidOperationException($"Wild3EventVm.Gella increase must update TotalGellaEarned: gella={wNg.Gella}, total={wNg.TotalGellaEarned}.");
                vmG.Gella = 250; // spend should not decrease career TotalGellaEarned
                if (wNg.Gella != 250 || wNg.TotalGellaEarned != 750)
                    throw new InvalidOperationException("Wild3EventVm.Gella spend must not reduce TotalGellaEarned.");
                wNg.StartNewGamePlus();
                if (wNg.ActiveLeaderIndex != 0 || wNg.Party[0].Mp != wNg.Party[0].MaxMp || wNg.Party[0].Luck != Wild3Luck.Normal || wNg.Party[1].Luck != Wild3Luck.Best)
                    throw new InvalidOperationException("StartNewGamePlus did not restore ActiveLeaderIndex, MP, and Luck parity.");
            }
            // Phase 231: PartyLockOn full retail scaling (Medium ATP/Fragile/AttackerRank/Inspire/Hyper/TotalDamageDealt) & ReviveFruit full status cleanup.
            {
                var wLo = new Wild3World(16);
                wLo.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 40, 20, maxBullets: 6));
                wLo.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 40, 20, maxBullets: 6));
                var eLo = new Wild3Enemy("Golem", 5000, 20, 60, 10, 10);
                var bLo = new Wild3Battle(0, wLo, [eLo], randomSeed: 145);
                wLo.Party[0].Fp = 100;
                int baseLo = bLo.PartyLockOn(0, 0, 25);
                if (bLo.TotalDamageDealt != baseLo)
                    throw new InvalidOperationException($"PartyLockOn did not record TotalDamageDealt: expected={baseLo}, actual={bLo.TotalDamageDealt}.");
                eLo.DefenseHalved = true;
                wLo.Party[0].AttackerRank = 2;
                wLo.Party[0].Fp = 100;
                bLo.PartyHyper(0, 50);
                int boostedLo = bLo.PartyLockOn(0, 0, 25);
                if (boostedLo <= baseLo * 2)
                    throw new InvalidOperationException($"PartyLockOn did not scale with Fragile/AttackerRank/Hyper: base={baseLo}, boosted={boostedLo}.");

                wLo.Party[1].Hp = 0;
                wLo.Party[1].Status = Wild3Status.Fallen | Wild3Status.Poison | Wild3Status.Disease;
                wLo.SetItemCount(Wild3ItemIds.ReviveFruit, 2);
                if (bLo.PartyUseItem(Wild3ItemIds.ReviveFruit, 1) <= 0 || wLo.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyUseItem(ReviveFruit) did not clear all statuses on revival.");
                wLo.Party[1].Hp = 0;
                wLo.Party[1].Status = Wild3Status.Fallen | Wild3Status.Glass;
                wLo.Party[0].Fp = 50;
                if (bLo.PartyMystic(0, Wild3ItemIds.ReviveFruit, 25) <= 0 || wLo.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException("PartyMystic(ReviveFruit) did not clear all statuses on revival.");
            }
            // Phase 232: FormatEnemyStateTags, Sandcraft Cannon scaling on Gatling/LockOn/Replay, single-turn Countering.
            {
                var wEn = new Wild3World(16);
                wEn.Party.Add(new Wild3PartyMember("Virginia", 15, 500, 50, 30, 20, maxBullets: 6));
                wEn.UnlockTransport(Wild3Transport.Sandcraft); wEn.SetTransport(Wild3Transport.Sandcraft);
                wEn.Gella = 10000;
                var eEn = new Wild3Enemy("SandWorm", 5000, 20, 40, 10, 10) { Countering = true, DefenseHalved = true, MagicDefenseHalved = true, SpeedHalved = true, Charged = true };
                var bEn = new Wild3Battle(0, wEn, [eEn], randomSeed: 146);
                string eTags = bEn.FormatEnemyStateTags(0);
                if (!eTags.Contains("[CHARGED!]") || !eTags.Contains("[COUNTER]") || !eTags.Contains("[FRAGILE]") || !eTags.Contains("[FEEBLE]") || !eTags.Contains("[SLOW]"))
                    throw new InvalidOperationException($"FormatEnemyStateTags missing expected badges: {eTags}");
                int tPre = bEn.Turn;
                bEn.PartyAttack(0, 0);
                if (bEn.Turn != tPre + 1)
                    throw new InvalidOperationException($"PartyAttack against Countering enemy must increment Turn by 1, got {bEn.Turn - tPre}.");
                wEn.Party[0].Fp = 100;
                int baseLock = bEn.PartyLockOn(0, 0, 25);
                wEn.UpgradeSandcraft(cannon: true);
                wEn.UpgradeSandcraft(cannon: true);
                wEn.Party[0].Fp = 100;
                int cannonLock = bEn.PartyLockOn(0, 0, 25);
                if (cannonLock <= baseLock)
                    throw new InvalidOperationException($"Sandcraft Cannon did not scale PartyLockOn: base={baseLock}, cannon={cannonLock}.");
            }
            // Phase 233: Single-turn PartyDoubleCommand, [GUARD]/[F-GUARD] FormatMemberBuffTags, RetryWithGimelCoin MP & telemetry reset.
            {
                var wDc = new Wild3World(16);
                wDc.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 60, 30, 20, maxBullets: 6) { Mp = 10 });
                wDc.SetItemCount(Wild3ItemIds.GimelCoin, 1);
                var bDc = new Wild3Battle(0, wDc, [new Wild3Enemy("Golem", 5000, 999, 20, 10, 10)], randomSeed: 147);
                wDc.Party[0].Fp = 100;
                int tDc = bDc.Turn;
                if (bDc.PartyDoubleCommand(0, 0, 75) <= 0 || bDc.Turn != tDc + 1)
                    throw new InvalidOperationException($"PartyDoubleCommand must advance Turn by 1, got {bDc.Turn - tDc}.");
                bDc.PartyGuard(0);
                if (!bDc.FormatMemberBuffTags(0).Contains("[GUARD]"))
                    throw new InvalidOperationException("FormatMemberBuffTags missing [GUARD].");
                bDc.PartyFullGuard(0);
                if (!bDc.FormatMemberBuffTags(0).Contains("[F-GUARD]"))
                    throw new InvalidOperationException("FormatMemberBuffTags missing [F-GUARD].");
                // Wipe party and verify Gimel Coin Retry restores MP and clears transient flags.
                bDc.EnemyAttack(0, 0);
                bDc.EnemyAttack(0, 0);
                if (bDc.Outcome == Wild3BattleOutcome.Defeat)
                {
                    if (!bDc.RetryWithGimelCoin() || wDc.Party[0].Mp != wDc.Party[0].MaxMp || bDc.LastAttackCritical || bDc.LastReflectedDamage != 0)
                        throw new InvalidOperationException("RetryWithGimelCoin did not restore MP and clear transient battle flags.");
                }
            }
            // Phase 236: Wild3World.LoadFromBytes boundary clamping (ActiveLeaderIndex <= Party.Count - 1, MigrantLevel, career non-negative).
            {
                var wSv = new Wild3World(16);
                wSv.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 30, 25, 15));
                wSv.ActiveLeaderIndex = 3; // out of range for 1-member party
                byte[] svBytes = wSv.SaveToBytes();
                var wLd = new Wild3World(16);
                wLd.LoadFromBytes(svBytes);
                if (wLd.ActiveLeaderIndex != 0 || wLd.MigrantLevel < 1 || wLd.MigrantLevel > Wild3World.MaxMigrantLevel)
                    throw new InvalidOperationException($"LoadFromBytes did not clamp ActiveLeaderIndex/MigrantLevel: leader={wLd.ActiveLeaderIndex}, migrant={wLd.MigrantLevel}.");
            }
            // Phase 237: Charged 1.5x EnemyAttackAll/EnemyMagicAll burst & Counter Inspire scaling.
            {
                var wCh = new Wild3World(16);
                wCh.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 40, 20, maxBullets: 6) { CounterRank = 1 });
                wCh.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 50, 40, 20, maxBullets: 6));
                var eCh = new Wild3Enemy("Boss", 5000, 60, 20, 10, 10, magic: 60);
                var bCh = new Wild3Battle(0, wCh, [eCh], isBossBattle: true, randomSeed: 148);
                int baseAoe = bCh.EnemyAttackAll(0);
                eCh.Charged = true;
                int chargedAoe = bCh.EnemyAttackAll(0);
                if (chargedAoe <= baseAoe || eCh.Charged)
                    throw new InvalidOperationException($"Charged EnemyAttackAll must deal 1.5x and clear Charged: base={baseAoe}, charged={chargedAoe}.");
                int baseMagAoe = bCh.EnemyMagicAll(0);
                eCh.MagicBoosted = true;
                int boostedMagAoe = bCh.EnemyMagicAll(0);
                eCh.MagicBoosted = false;
                if (boostedMagAoe <= baseMagAoe)
                    throw new InvalidOperationException($"MagicBoosted (0x26F2) EnemyMagicAll must deal 2x across party: base={baseMagAoe}, boosted={boostedMagAoe}.");
                bCh.EnemyAttack(0, 0);
                int baseCtr = bCh.LastCounterDamage;
                if (baseCtr <= 0)
                    throw new InvalidOperationException($"Counter-attack failed to deal damage: base={baseCtr}.");
                // SCUS_972.03 0x00213BC4 & 0x002DE8AC[1]: buff slot 2 (_inspired) doubles MAG damage (2.0x), not physical Counterattacks.
                wCh.Party[0].Fp = 100;
                int baseArc237 = bCh.PartyArcana(0, 0, fpCost: 10);
                wCh.Party[0].Fp = 100;
                bCh.PartyInspireArcana(0, 0, 20);
                int inspArc237 = bCh.PartyArcana(0, 0, fpCost: 10);
                if (inspArc237 < baseArc237 * 13 / 10)
                    throw new InvalidOperationException($"Buff slot 2 (_inspired, 0x00213BC4) did not double MAG Arcana damage: base={baseArc237}, inspired={inspArc237}.");
            }
            // Phase 238: SheriffStar full status immunity, EquipGear non-gear guard, Wild3Shop.Sell partial-stack excess gear unequip.
            {
                var wGe = new Wild3World(16);
                wGe.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 30, 20));
                wGe.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 30, 20));
                if (wGe.EquipGear(0, Wild3ItemIds.HealBerry))
                    throw new InvalidOperationException("EquipGear must reject non-Gear HealBerry.");
                if (!wGe.EquipGear(0, Wild3ItemIds.SheriffStar))
                    throw new InvalidOperationException("EquipGear failed for SheriffStar.");
                var bGe = new Wild3Battle(0, wGe, [new Wild3Enemy("Hexer", 200, 10, 10, 10, 10)], randomSeed: 149);
                if (bGe.EnemyInflictStatus(0, 0, Wild3Status.Disease) || bGe.EnemyInflictStatus(0, 0, Wild3Status.Sleep) || bGe.EnemyInflictStatus(0, 0, Wild3Status.Glass))
                    throw new InvalidOperationException("SheriffStar must block Disease, Sleep, and Glass.");
                wGe.SetItemCount(Wild3ItemIds.Moonstone, 2);
                wGe.EquipGear(0, Wild3ItemIds.Moonstone);
                wGe.EquipGear(1, Wild3ItemIds.Moonstone);
                Wild3Shop.CreateGearShop().Sell(wGe, Wild3ItemIds.Moonstone, 1);
                if (wGe.Party[0].EquippedGearId != Wild3ItemIds.Moonstone || wGe.Party[1].EquippedGearId != -1)
                    throw new InvalidOperationException("Wild3Shop.Sell partial stack must unequip excess gear copy.");
            }
            // Phase 239: Idempotent & validity guards on EnemyInflictStatus, EnemyRegenerate, EnemyCharge, EnemyShiftWeakness, PartyTransferFp.
            {
                var wEg = new Wild3World(16);
                wEg.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 30, 20));
                wEg.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 30, 20));
                var eEg = new Wild3Enemy("Boss", 500, 20, 20, 10, 10, weakElement: Wild3Element.Fire);
                var bEg = new Wild3Battle(0, wEg, [eEg], randomSeed: 150);
                if (bEg.EnemyInflictStatus(0, 0, Wild3Status.Fallen))
                    throw new InvalidOperationException("EnemyInflictStatus must reject Fallen on living ally.");
                if (!bEg.EnemyInflictStatus(0, 0, Wild3Status.Poison) || bEg.EnemyInflictStatus(0, 0, Wild3Status.Poison))
                    throw new InvalidOperationException("EnemyInflictStatus must reject redundant status infliction.");
                if (bEg.EnemyRegenerate(0, 10) != 0 || bEg.EnemyRegenerate(0, -5) != 0)
                    throw new InvalidOperationException("EnemyRegenerate must reject full-HP or non-positive percent.");
                if (!bEg.EnemyCharge(0) || bEg.EnemyCharge(0))
                    throw new InvalidOperationException("EnemyCharge must reject redundant charge.");
                if (bEg.EnemyShiftWeakness(0, Wild3Element.Fire) || !bEg.EnemyShiftWeakness(0, Wild3Element.Water))
                    throw new InvalidOperationException("EnemyShiftWeakness must reject no-op same-element shift.");
                if (bEg.PartyTransferFp(0, 1, 0) || bEg.PartyTransferFp(0, 1, -10))
                    throw new InvalidOperationException("PartyTransferFp must reject non-positive transfer amount.");
            }
            // Phase 241: ClaimBounty positive-reward guard, Secret Garden ReviveFruit/TinyFlower breeding, unique Medium ownership on ConvergeFullParty.
            {
                var wGd = new Wild3World(16);
                wGd.RecordDefeatedMonster(5);
                if (wGd.ClaimBounty(0, 5, 0) || wGd.ClaimBounty(0, 5, -100) || wGd.IsBountyClaimed(0))
                    throw new InvalidOperationException("ClaimBounty must reject non-positive rewardGella.");
                wGd.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
                wGd.SetItemCount(Wild3ItemIds.TinyFlower, 1);
                if (wGd.TryPlantBestAvailableSeed(0) != Wild3ItemIds.ReviveFruit || wGd.TryPlantBestAvailableSeed(1) != Wild3ItemIds.TinyFlower)
                    throw new InvalidOperationException("TryPlantBestAvailableSeed did not plant ReviveFruit/TinyFlower.");
            }
            // Phase 242: Wild3World.FormatGearSummary for Gear Shop stat/immunity/equipped preview.
            {
                var wGs = new Wild3World(16);
                wGs.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 30, 25, 15));
                if (wGs.FormatGearSummary(Wild3ItemIds.HealBerry).Length != 0)
                    throw new InvalidOperationException("FormatGearSummary must return empty string for non-Gear.");
                wGs.EquipGear(0, Wild3ItemIds.SheriffStar);
                string gs = wGs.FormatGearSummary(Wild3ItemIds.SheriffStar);
                if (!gs.Contains("DFP+20") || !gs.Contains("RFX+20") || !gs.Contains("[Immune:All]") || !gs.Contains("(Equipped:1)"))
                    throw new InvalidOperationException($"FormatGearSummary SheriffStar mismatch: {gs}");
                string ms = wGs.FormatGearSummary(Wild3ItemIds.Moonstone);
                if (!ms.Contains("DFP+6") || !ms.Contains("Poison") || !ms.Contains("(Equipped:0)"))
                    throw new InvalidOperationException($"FormatGearSummary Moonstone mismatch: {ms}");
            }
            // Phase 243: Wild3World.NextUncompletedPrologue progression (0..3 -> 4 Convergence).
            {
                var wPr = new Wild3World(16);
                if (wPr.NextUncompletedPrologue() != 0)
                    throw new InvalidOperationException("NextUncompletedPrologue must start at 0.");
                wPr.CompletePrologue(0);
                if (wPr.NextUncompletedPrologue() != 1)
                    throw new InvalidOperationException("NextUncompletedPrologue must advance to 1.");
                wPr.CompletePrologue(2);
                if (wPr.NextUncompletedPrologue() != 1)
                    throw new InvalidOperationException("NextUncompletedPrologue must stay at lowest uncompleted (1).");
                wPr.CompletePrologue(1);
                if (wPr.NextUncompletedPrologue() != 3)
                    throw new InvalidOperationException("NextUncompletedPrologue must advance to 3.");
                wPr.CompletePrologue(3);
                if (wPr.NextUncompletedPrologue() != 4)
                    throw new InvalidOperationException("NextUncompletedPrologue must return 4 once all 4 prologues complete.");
            }
            // Phase 244: Wild3World.UnlockedTransportCount (1..4).
            {
                var wTr = new Wild3World(16);
                if (wTr.UnlockedTransportCount != 1)
                    throw new InvalidOperationException($"UnlockedTransportCount must start at 1 (Foot), got {wTr.UnlockedTransportCount}.");
                wTr.UnlockTransport(Wild3Transport.Horse);
                wTr.UnlockTransport(Wild3Transport.Sandcraft);
                wTr.UnlockTransport(Wild3Transport.Lombardia);
                if (wTr.UnlockedTransportCount != 4)
                    throw new InvalidOperationException($"UnlockedTransportCount expected 4, got {wTr.UnlockedTransportCount}.");
            }
            // Phase 245: LearnPersonalSkill invalid-enum PsPoints guard, HpUp KO/9999-cap parity, UseLvlApple KO guard.
            {
                var wPs = new Wild3World(16);
                wPs.Party.Add(new Wild3PartyMember("Virginia", 10, 9995, 30, 25, 15) { Hp = 0, PsPoints = 3 });
                if (wPs.LearnPersonalSkill(0, (Wild3PersonalSkill)99) || wPs.Party[0].PsPoints != 3)
                    throw new InvalidOperationException("LearnPersonalSkill must not consume PsPoints for invalid skill enum.");
                if (!wPs.LearnPersonalSkill(0, Wild3PersonalSkill.HpUp) || wPs.Party[0].MaxHp != 9999 || wPs.Party[0].Hp != 0)
                    throw new InvalidOperationException($"HpUp must cap MaxHp at 9999 and not revive KO drifter: hp={wPs.Party[0].Hp}, max={wPs.Party[0].MaxHp}.");
                wPs.SetItemCount(Wild3ItemIds.LvlApple, 1);
                if (wPs.UseLvlApple(0) || wPs.GetItemCount(Wild3ItemIds.LvlApple) != 1)
                    throw new InvalidOperationException("UseLvlApple must not consume apple or revive KO drifter.");
            }
            // Phase 246: NextActiveTransportUpgradeCost preview & UseTinyFlower KO guard.
            {
                var wTu = new Wild3World(16);
                wTu.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 30, 25, 15) { Hp = 0, Luck = Wild3Luck.Normal });
                wTu.SetItemCount(Wild3ItemIds.TinyFlower, 1);
                if (wTu.UseTinyFlower(0) || wTu.GetItemCount(Wild3ItemIds.TinyFlower) != 1)
                    throw new InvalidOperationException("UseTinyFlower must reject KO drifter without consuming item.");
                if (wTu.NextActiveTransportUpgradeCost() != 0)
                    throw new InvalidOperationException("Foot transport must have 0 upgrade cost.");
                wTu.UnlockTransport(Wild3Transport.Horse);
                wTu.SetTransport(Wild3Transport.Horse);
                if (wTu.NextActiveTransportUpgradeCost() != 200)
                    throw new InvalidOperationException($"Horse Lv0 upgrade cost expected 200, got {wTu.NextActiveTransportUpgradeCost()}.");
                wTu.UnlockTransport(Wild3Transport.Sandcraft);
                wTu.SetTransport(Wild3Transport.Sandcraft);
                if (wTu.NextActiveTransportUpgradeCost() != 300)
                    throw new InvalidOperationException($"Sandcraft Lv0 upgrade cost expected 300, got {wTu.NextActiveTransportUpgradeCost()}.");
                wTu.UnlockTransport(Wild3Transport.Lombardia);
                wTu.SetTransport(Wild3Transport.Lombardia);
                if (wTu.NextActiveTransportUpgradeCost() != 500)
                    throw new InvalidOperationException($"Lombardia Lv0 upgrade cost expected 500, got {wTu.NextActiveTransportUpgradeCost()}.");
            }
            // Phase 248: PartyFocus 100-FP guard, PartyCover idempotency, EnemyCallReinforcement alive guard & EX MonsterEncyclopedia auto-analyze.
            {
                var wRf = new Wild3World(16);
                wRf.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 30, 20));
                wRf.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 30, 20));
                wRf.AwardExFileKey(1);
                wRf.UnlockExExtra(Wild3ExUnlock.MonsterEncyclopedia);
                var bRf = new Wild3Battle(0, wRf, [new Wild3Enemy("Boss", 500, 20, 20, 10, 10)], randomSeed: 151);
                wRf.Party[0].Fp = 100;
                if (bRf.PartyFocus(0))
                    throw new InvalidOperationException("PartyFocus must reject actor already at 100 FP.");
                if (!bRf.PartyCover(1, 0) || bRf.PartyCover(1, 0))
                    throw new InvalidOperationException("PartyCover must reject redundant cover assignment.");
                var deadAdd = new Wild3Enemy("DeadImp", 50, 10, 5, 10, 10) { Hp = 0 };
                if (bRf.EnemyCallReinforcement(deadAdd))
                    throw new InvalidOperationException("EnemyCallReinforcement must reject dead reinforcement.");
                var liveAdd = new Wild3Enemy("LiveImp", 50, 10, 5, 10, 10);
                if (!bRf.EnemyCallReinforcement(liveAdd) || !liveAdd.Analyzed)
                    throw new InvalidOperationException("EnemyCallReinforcement must auto-analyze reinforcement when MonsterEncyclopedia EX extra is unlocked.");
            }
            // Phase 251: Wild3Battle.SelectBestMysticItem priority (ReviveFruit > Remedy > Berry > Nectar > -1).
            {
                var wMy = new Wild3World(16);
                wMy.Party.Add(new Wild3PartyMember("Virginia", 15, 300, 50, 30, 20));
                wMy.Party.Add(new Wild3PartyMember("Jet", 15, 300, 50, 30, 20));
                wMy.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wMy.SetItemCount(Wild3ItemIds.Antidote, 2);
                wMy.SetItemCount(Wild3ItemIds.ReviveFruit, 2);
                var bMy = new Wild3Battle(0, wMy, [new Wild3Enemy("Gob", 200, 10, 5, 10, 10)], randomSeed: 152);
                if (bMy.SelectBestMysticItem() != -1)
                    throw new InvalidOperationException("SelectBestMysticItem must return -1 when party is full HP & healthy.");
                wMy.Party[0].Hp = 100;
                if (bMy.SelectBestMysticItem() != Wild3ItemIds.HealBerry)
                    throw new InvalidOperationException("SelectBestMysticItem did not pick HealBerry for damaged party.");
                wMy.Party[1].Status = Wild3Status.Poison;
                if (bMy.SelectBestMysticItem() != Wild3ItemIds.Antidote)
                    throw new InvalidOperationException("SelectBestMysticItem did not prioritize Antidote for Poisoned party.");
                wMy.Party[1].Hp = 0;
                if (bMy.SelectBestMysticItem() != Wild3ItemIds.ReviveFruit)
                    throw new InvalidOperationException("SelectBestMysticItem did not prioritize ReviveFruit for KO ally.");
            }
            // Phase 253: Wild3EventVm OpPlace 3-axis rotY facing, OpActorHide (0x18), OpWait (0x0D), and OpPlayBgm(0) StopSound.
            {
                var vm253 = new Wild3EventVm();
                var host253 = new RecordingHost();
                var m253 = vm253.Create(host253);
                // 0x11 place(actor=2, x=10, y=0, z=20, rotX=0, rotY=90, rotZ=0, flags=0), 0x1B bgm(0), 0x18 act_hide(0), 0x0D wait(1), 0x00 ret
                byte[] progBytes = [
                    0x11, 2, 0, 10, 0, 0, 0, 20, 0, 0, 0, 90, 0, 0, 0, 0, 0,
                    0x1B, 0, 0, 0,
                    0x18, 0, 0,
                    0x0D, 1, 0,
                    0x00
                ];
                var prog253 = new ScriptProgram(Wild3EventVm.Name, "phase253", 0, progBytes, [0], 0);
                m253.Start(prog253, 0);
                m253.Run();
                if (vm253.ActorFacing(2) != 90 || vm253.WaitFrames != 1 || vm253.CurrentBgmId != 0)
                    throw new InvalidOperationException($"Phase 253 EventVM mismatch: facing={vm253.ActorFacing(2)}, wait={vm253.WaitFrames}, bgm={vm253.CurrentBgmId}.");
            }
            // Op 0x1D (act_face, SCUS_972.03 0x00176A90): sets facial expression sequence (0..19) via SetActorExpression
            // without corrupting actor yaw facing.
            {
                var vmFace = new Wild3EventVm();
                var hostFace = new RecordingHost();
                var mFace = vmFace.Create(hostFace);
                // 0x11 place(actor=7, rotY=1024), 0x1D act_face(actor=-100, seq=5), 0x1D act_face(actor=7, seq=9), 0x00 ret
                byte[] faceBytes = [
                    0x11, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00, 0x04, 0, 0, 0, 0,
                    0x1D, 0x9C, 0xFF, 5, 0,
                    0x1D, 7, 0, 9, 0,
                    0x00
                ];
                var progFace = new ScriptProgram(Wild3EventVm.Name, "op1d_face", 0, faceBytes, [0], 0);
                mFace.Start(progFace, 0);
                mFace.Run();
                if (vmFace.ActorExpression(-100) != 5 || vmFace.ActorExpression(7) != 9
                    || vmFace.ActorFacing(7) != 1024
                    || hostFace.Expressions.Count != 2
                    || hostFace.Expressions[0] != (-100, 5)
                    || hostFace.Expressions[1] != (7, 9))
                    throw new InvalidOperationException($"Op 0x1D facial expression mismatch: exp(-100)={vmFace.ActorExpression(-100)} exp(7)={vmFace.ActorExpression(7)} yaw(7)={vmFace.ActorFacing(7)}.");
            }

            // Phase 254: OpenLockedChest Duplicator-loot & 99-cap atomicity + invalid chest rejection without burning Duplicator.
            {
                var w254 = new Wild3World(64);
                w254.SetItemCount(Wild3ItemIds.Duplicator, 2);
                if (w254.OpenLockedChest(-1, Wild3ItemIds.HealBerry, 1) || w254.OpenLockedChest(5, Wild3ItemIds.HealBerry, 0) || w254.GetItemCount(Wild3ItemIds.Duplicator) != 2)
                    throw new InvalidOperationException("OpenLockedChest must reject invalid chestId/quantity without consuming a Duplicator.");
                if (!w254.OpenLockedChest(210, Wild3ItemIds.Duplicator, 3) || w254.GetItemCount(Wild3ItemIds.Duplicator) != 4)
                    throw new InvalidOperationException($"OpenLockedChest lost looted Duplicators: count={w254.GetItemCount(Wild3ItemIds.Duplicator)}.");
                w254.SetItemCount(Wild3ItemIds.Duplicator, 99);
                if (!w254.OpenLockedChest(211, Wild3ItemIds.Duplicator, 1) || w254.GetItemCount(Wild3ItemIds.Duplicator) != 99)
                    throw new InvalidOperationException($"OpenLockedChest at 99-cap lost Duplicator: count={w254.GetItemCount(Wild3ItemIds.Duplicator)}.");
                if (w254.OpenLockedChest(211, Wild3ItemIds.HealBerry, 1) || w254.GetItemCount(Wild3ItemIds.Duplicator) != 99)
                    throw new InvalidOperationException("OpenLockedChest must reject already-opened chest without consuming a Duplicator.");
            }

            // Phase 255: Wild3Host.StopSound records StoppedSounds for OpPlayBgm(0) (Bank=1) and SFX (Bank=0).
            {
                var w255 = new Wild3World(64);
                var host255 = new Wol.Games.Wild3.Runtime.Wild3Host(w255, null, null, null, [], []);
                var vm255 = new Wild3EventVm(w255);
                var m255 = new ScriptMachine(host255, new ScriptVariables(64), vm255.Opcodes, 64);
                byte[] bytes255 = [0x1B, 0x05, 0x00, 0x00, 0x1B, 0x00, 0x00, 0x00, 0x00];
                m255.Start(new ScriptProgram(Wild3EventVm.Name, "phase255", 0, bytes255, [0], 0), 0);
                m255.Run();
                if (host255.PlayedSounds.Count != 1 || host255.StoppedSounds.Count != 1 || host255.StoppedSounds[0].Bank != 1)
                    throw new InvalidOperationException($"Wild3Host StopSound mismatch: played={host255.PlayedSounds.Count}, stopped={host255.StoppedSounds.Count}.");
            }

            // Phase 256: Wild3World.HealBestPartyMemberOutOfBattle skips unhealable KO/Diseased allies and prioritizes ReviveFruit.
            {
                var w256 = new Wild3World(64);
                w256.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 30, 25, 15, maxBullets: 6) { Hp = 0, Status = Wild3Status.Fallen });
                w256.Party.Add(new Wild3PartyMember("Jet", 10, 200, 30, 25, 15, maxBullets: 5) { Hp = 80, Status = Wild3Status.Disease });
                w256.Party.Add(new Wild3PartyMember("Clive", 10, 200, 30, 25, 15, maxBullets: 2) { Hp = 120 });
                w256.SetItemCount(Wild3ItemIds.HealBerry, 2);
                var r1 = w256.HealBestPartyMemberOutOfBattle();
                if (r1.MemberIndex != 2 || r1.ItemId != Wild3ItemIds.HealBerry || r1.RestoredHp <= 0)
                    throw new InvalidOperationException($"Expected HealBerry to skip KO/Diseased and heal Clive (2), got idx={r1.MemberIndex}, item={r1.ItemId}.");
                w256.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
                var r2 = w256.HealBestPartyMemberOutOfBattle();
                if (r2.MemberIndex != 0 || r2.ItemId != Wild3ItemIds.ReviveFruit || w256.Party[0].Hp <= 0)
                    throw new InvalidOperationException($"Expected ReviveFruit to prioritize KO Virginia (0), got idx={r2.MemberIndex}, item={r2.ItemId}.");
                w256.Party[0].Hp = w256.Party[0].MaxHp;
                w256.Party[1].Hp = w256.Party[1].MaxHp;
                w256.Party[2].Hp = w256.Party[2].MaxHp;
                w256.SetItemCount(Wild3ItemIds.Medicine, 1);
                var r3 = w256.HealBestPartyMemberOutOfBattle();
                if (r3.MemberIndex != 1 || r3.ItemId != Wild3ItemIds.Medicine || w256.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException($"Expected Medicine to cure Diseased Jet (1), got idx={r3.MemberIndex}, item={r3.ItemId}.");
            }

            // Phase 257: Wild3Shop invalid-entry/negative-price guards + PartyFinestArts Sandcraft Cannon scaling.
            {
                var w257 = new Wild3World(64) { Gella = 5000 };
                var badShop = new Wild3Shop([new Wild3ShopEntry(-1, 50), new Wild3ShopEntry(Wild3ItemIds.HealBerry, -100)]);
                if (badShop.Buy(w257, 0, 1) || badShop.Buy(w257, 1, 1) || badShop.MaxBuyable(w257, 0) != 0 || badShop.MaxBuyable(w257, 1) != 0 || w257.Gella != 5000)
                    throw new InvalidOperationException("Wild3Shop must reject invalid item IDs and negative buy prices without altering Gella.");
                w257.UnlockTransport(Wild3Transport.Sandcraft);
                w257.SetTransport(Wild3Transport.Sandcraft);
                w257.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 30, 30, 20, maxBullets: 6) { Bullets = 0 });
                var b257 = new Wild3Battle(0, w257, [new Wild3Enemy("SandTitan", 9999, 20, 20, 10, 10)], randomSeed: 57);
                w257.Party[0].Fp = 100;
                int baseFinest = b257.PartyFinestArts(0, 0);
                w257.UpgradeSandcraft(cannon: true);
                w257.UpgradeSandcraft(cannon: true);
                w257.Party[0].Fp = 100;
                int cannonFinest = b257.PartyFinestArts(0, 0);
                if (cannonFinest <= baseFinest)
                    throw new InvalidOperationException($"Sandcraft Cannon did not scale PartyFinestArts: base={baseFinest}, cannon={cannonFinest}.");
            }

            // Phase 258: Sandcraft Cannon scaling across PierceShot/ScatterShot/Crossfire + negative fpCost guards + Inspire +50% on Valiant/Divide.
            {
                var w258 = new Wild3World(64) { Gella = 5000 };
                w258.UnlockTransport(Wild3Transport.Sandcraft);
                w258.SetTransport(Wild3Transport.Sandcraft);
                w258.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 30, 40, 20, maxBullets: 6));
                w258.Party.Add(new Wild3PartyMember("Jet", 10, 400, 30, 40, 20, maxBullets: 6));
                var b258 = new Wild3Battle(0, w258, [new Wild3Enemy("SandLeviathan", 99999, 20, 20, 10, 10)], randomSeed: 58);
                w258.Party[0].Fp = 100; w258.Party[1].Fp = 100;
                if (b258.PartyValiant(0, 0, -5) != 0 || b258.PartyDivide(0, -5) != 0 || b258.PartyGravity(0, 0, -5) != 0 || b258.PartyPierceShot(0, 0, -5) != 0 || b258.PartyScatterShot(0, -5) != 0)
                    throw new InvalidOperationException("Force/ARM skills must reject negative fpCost.");
                int p0 = b258.PartyPierceShot(0, 0, 15);
                int s0 = b258.PartyScatterShot(0, 20);
                int c0 = b258.PartyCrossfire(0, 1, 0);
                w258.UpgradeSandcraft(cannon: true);
                w258.UpgradeSandcraft(cannon: true);
                w258.Party[0].Bullets = 6; w258.Party[1].Bullets = 6; w258.Party[0].Fp = 100; w258.Party[1].Fp = 100;
                int p2 = b258.PartyPierceShot(0, 0, 15);
                int s2 = b258.PartyScatterShot(0, 20);
                int c2 = b258.PartyCrossfire(0, 1, 0);
                if (p2 <= p0 || s2 <= s0 || c2 <= c0)
                    throw new InvalidOperationException($"Sandcraft Cannon scaling failed: pierce {p0}->{p2}, scatter {s0}->{s2}, cross {c0}->{c2}.");
                w258.Party[0].Fp = 100;
                int divBase = b258.PartyDivide(0, 25);
                w258.Party[0].Fp = 100;
                b258.PartyInspireArcana(0, 0, 20);
                int divInsp = b258.PartyDivide(0, 25);
                if (divInsp != divBase)
                    throw new InvalidOperationException($"0x26F2 (_inspired) is MAG-only (0x00213B9C) and must not alter physical PartyDivide: base={divBase}, inspired={divInsp}.");
                w258.Party[0].Fp = 100;
                b258.PartyHyper(0, 48);
                int divHyp = b258.PartyDivide(0, 25);
                if (divHyp != divBase * 2)
                    throw new InvalidOperationException($"0x26F0 (Hyper) must double physical PartyDivide: base={divBase}, hyper={divHyp}.");
            }

            // Phase 259: Negative fpCost rejection across all Force/Arcana/Mystic/ARM combat methods.
            {
                var w259 = new Wild3World(64);
                w259.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 30, 40, 20, maxBullets: 6));
                w259.SetItemCount(Wild3ItemIds.HealBerry, 2);
                var b259 = new Wild3Battle(0, w259, [new Wild3Enemy("Golem", 5000, 20, 20, 10, 10)], randomSeed: 59);
                w259.Party[0].Fp = 50;
                if (b259.PartyGatling(0, 0, -1) != 0 || b259.PartyMystic(0, Wild3ItemIds.HealBerry, -1) != 0 || b259.PartyArcana(0, 0, -1) != 0 ||
                    b259.PartyLockOn(0, 0, -1) != 0 || b259.PartyExtension(0, -1) != 0 || b259.PartyReplay(0, 0, -1) != 0 ||
                    b259.PartyHealArcana(0, 0, -1) != 0 || b259.PartyProtectArcana(0, -1) || b259.PartyFragileArcana(0, 0, -1) ||
                    b259.PartyQuickArcana(0, 0, -1) || b259.PartyAccelerator(0, -1) || b259.PartyShieldArcana(0, -1) ||
                    b259.PartyFeebleMindArcana(0, 0, -1) || b259.PartySlowArcana(0, 0, -1) || b259.PartyReflectArcana(0, 0, -1) ||
                    b259.PartyInspireArcana(0, 0, -1) || b259.PartyDecelerateArcana(0, -1) || b259.PartyDispelArcana(0, 0, -1) ||
                    b259.PartyRemedyArcana(0, 0, -1) || b259.PartyReviveArcana(0, 0, -1) || b259.PartyHyper(0, -1) ||
                    b259.PartyDoubleCommand(0, 0, -1) != 0 || b259.PartyLifeDrain(0, 0, -1) != 0 || w259.Party[0].Fp != 50)
                    throw new InvalidOperationException($"Negative fpCost was not rejected cleanly across combat methods (Fp={w259.Party[0].Fp}).");
            }

            // Phase 261: Wild3EventVm OpExit & OpWinClose clean wait/arg state + OpActorPath moves cleanly.
            {
                var w261 = new Wild3World(64);
                var host261 = new RecordingHost();
                var vm261 = new Wild3EventVm(w261);
                var m261 = new ScriptMachine(host261, new ScriptVariables(64), vm261.Opcodes, 64);
                // 0x13 (args_begin), 0x06 (text "Hi\0"), 0x04 (win_close), 0x19 (act_path actor=1, waypoint x=10,y=0,z=20,spd=5, end=-1), 0x02 (exit)
                byte[] bytes261 = [
                    0x13,
                    0x06, (byte)'H', (byte)'i', 0x00,
                    0x04,
                    0x19, 0x01, 0x00, 0x0A, 0x00, 0x00, 0x00, 0x14, 0x00, 0x05, 0x00, 0xFF, 0xFF,
                    0x02
                ];
                m261.Start(new ScriptProgram(Wild3EventVm.Name, "phase261", 0, bytes261, [0], 0), 0);
                m261.Run();
                if (!vm261.WaitingForMessage || m261.Status != ScriptStatus.Waiting)
                    throw new InvalidOperationException("Phase 261 expected OpText to set WaitingForMessage.");
                m261.Run();
                if (vm261.WaitingForMessage || vm261.WaitFrames != 0 || m261.Status != ScriptStatus.Finished)
                    throw new InvalidOperationException($"Phase 261 EventVM exit/close cleanup mismatch: waiting={vm261.WaitingForMessage}, wait={vm261.WaitFrames}, status={m261.Status}.");
            }

            // Phase 262: AdvanceStoryBeat idempotent GameCleared EX Key + out-of-range beat guard + DecodeEventText clamped ActiveLeaderIndex.
            {
                var w262 = new Wild3World(64);
                w262.AdvanceStoryBeat((Wild3StoryBeat)99);
                if (w262.StoryBeat != Wild3StoryBeat.RunawayExpressIntro || w262.ExFileKeys != 0)
                    throw new InvalidOperationException("AdvanceStoryBeat accepted out-of-range beat.");
                w262.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                int keysAfterFirstClear = w262.ExFileKeys;
                w262.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                w262.AdvanceStoryBeat(Wild3StoryBeat.Chapter1Filgaia);
                if (keysAfterFirstClear != 1 || w262.ExFileKeys != 1)
                    throw new InvalidOperationException($"AdvanceStoryBeat awarded duplicate GameCleared EX Keys: first={keysAfterFirstClear}, after={w262.ExFileKeys}.");
                w262.Party.Add(new Wild3PartyMember("Virginia", 1, 180, 30, 24, 14, maxBullets: 6));
                w262.ActiveLeaderIndex = 99;
                var host262 = new RecordingHost();
                var vm262 = new Wild3EventVm(w262);
                var m262 = new ScriptMachine(host262, new ScriptVariables(64), vm262.Opcodes, 64);
                byte[] bytes262 = [0x06, 0x02, (byte)'0', (byte)'!', 0x00, 0x00];
                m262.Start(new ScriptProgram(Wild3EventVm.Name, "phase262", 0, bytes262, [0], 0), 0);
                m262.Run();
                if (host262.Messages.Count != 1 || host262.Messages[0].Text != "Virginia!")
                    throw new InvalidOperationException($"DecodeEventText did not clamp ActiveLeaderIndex cleanly: got '{(host262.Messages.Count > 0 ? host262.Messages[0].Text : "")}'.");
            }

            // Phase 263: UpgradeArmStat invalid enum guard + CompletePrologue preserves Runaway Express convergence beat.
            {
                var w263 = new Wild3World(64) { Gella = 1000 };
                w263.Party.Add(new Wild3PartyMember("Virginia", 1, 180, 30, 24, 14, maxBullets: 6));
                if (w263.UpgradeArmStat(0, (Wild3ArmStat)99) != 0 || w263.Gella != 1000 || w263.Party[0].ArmUpgradeLevel != 0)
                    throw new InvalidOperationException("UpgradeArmStat must reject invalid Wild3ArmStat enum without spending Gella.");
                for (int p = 0; p < 4; p++) w263.CompletePrologue(p);
                if (w263.CurrentChapter != 1 || w263.NextUncompletedPrologue() != 4 || w263.StoryBeat >= Wild3StoryBeat.Chapter1Filgaia)
                    throw new InvalidOperationException($"CompletePrologue state mismatch: beat={w263.StoryBeat}, ch={w263.CurrentChapter}.");
            }

            // Phase 264: UnlockTransport/SetTransport enum range guards (incl. shift wrap-around) + ApplyLevelUp restores Mp.
            {
                var w264 = new Wild3World(64);
                w264.UnlockTransport((Wild3Transport)32);
                w264.UnlockTransport((Wild3Transport)(-1));
                if (w264.UnlockedTransports != 1 || w264.SetTransport((Wild3Transport)32) || w264.SetTransport((Wild3Transport)(-1)) || w264.ActiveTransport != Wild3Transport.Foot)
                    throw new InvalidOperationException("UnlockTransport/SetTransport must reject out-of-range Wild3Transport values.");
                var m264 = new Wild3PartyMember("Gallows", 5, 220, 40, 26, 16, maxBullets: 4) { Mp = 5 };
                if (!m264.ApplyLevelUp() || m264.Mp != m264.MaxMp)
                    throw new InvalidOperationException($"ApplyLevelUp did not restore Mp to MaxMp: Mp={m264.Mp}, MaxMp={m264.MaxMp}.");
            }

            // Phase 268: Reflect bounces Enraged/Charged 1.5x magic back & clears Charged + EnemyShiftWeakness enum guard.
            {
                var w268 = new Wild3World(64);
                w268.Party.Add(new Wild3PartyMember("Virginia", 15, 500, 50, 35, 25, maxBullets: 6));
                var boss268 = new Wild3Enemy("Archmage", 2000, 40, 20, 100, 100, magic: 80);
                var b268 = new Wild3Battle(0, w268, [boss268], randomSeed: 68);
                if (b268.EnemyShiftWeakness(0, (Wild3Element)99))
                    throw new InvalidOperationException("EnemyShiftWeakness must reject out-of-range Wild3Element.");
                var b268a = new Wild3Battle(0, w268, [new Wild3Enemy("Archmage", 2000, 40, 20, 100, 100, magic: 80)], randomSeed: 68);
                w268.Party[0].Fp = 100;
                b268a.PartyReflectArcana(0, 0, 25);
                b268a.EnemyMagicAttack(0, 0);
                int baseBounce = b268a.LastReflectedDamage;
                var boss268b = new Wild3Enemy("Archmage", 2000, 40, 20, 100, 100, magic: 80) { MagicBoosted = true };
                var b268b = new Wild3Battle(0, w268, [boss268b], randomSeed: 68);
                w268.Party[0].Fp = 100;
                b268b.PartyReflectArcana(0, 0, 25);
                b268b.EnemyMagicAttack(0, 0);
                int boostedBounce = b268b.LastReflectedDamage;
                if (baseBounce <= 0 || boostedBounce != baseBounce * 2)
                    throw new InvalidOperationException($"MagicBoosted (0x26F2) Reflect bounce mismatch: base={baseBounce}, boosted={boostedBounce}.");
            }
            // Full 36-opcode Wild3EventVm contract: verify 0x03 (mode 3), 0x05, 0x15, 0x16, 0x17, 0x18, 0x1A, 0x1B (play/stop/restore), 0x1C, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23.
            {
                var vmAll = new Wild3EventVm();
                var hostAll = new RecordingHost();
                var mAll = vmAll.Create(hostAll);
                byte[] fullOps = [
                    // 0x03 win_open mode=3 spk=-9 rect=(34, 24, 32, 592, 136)
                    0x03, 3, 0xF7, 0xFF, 34, 0, 24, 0, 32, 0, 0x50, 0x02, 136, 0,
                    // 0x15 act_anim(actor=0, anim=16385, flags=0)
                    0x15, 0, 0, 0x01, 0x40, 0, 0,
                    // 0x16 scene_tint(4096,4096,4096 -> 3198,3198,3198, 4096)
                    0x16, 0x00, 0x10, 0x00, 0x10, 0x00, 0x10, 0x7E, 0x0C, 0x7E, 0x0C, 0x7E, 0x0C, 0x00, 0x10,
                    // 0x17 act_show(121), 0x18 act_hide(121)
                    0x17, 121, 0,
                    0x18, 121, 0,
                    // 0x1A sfx(15, vol=32, flags=0)
                    0x1A, 15, 32, 0,
                    // 0x1B bgm(5, 0), bgm(0, 0), bgm(255, 0) -> restores track 5!
                    0x1B, 5, 0, 0,
                    0x1B, 0, 0, 0,
                    0x1B, 0xFF, 0, 0,
                    // 0x1C effect_battle(id=42, param=7, mode=0)
                    0x1C, 42, 0, 7, 0, 0,
                    // 0x1E screen_overlay(alpha=96, 0, 0, 640, 224)
                    0x1E, 96, 0, 0, 0, 0, 0, 0x80, 0x02, 224, 0,
                    // 0x1F scene_tint_move(3198.. -> 4096.., 4096)
                    0x1F, 0x7E, 0x0C, 0x7E, 0x0C, 0x7E, 0x0C, 0x00, 0x10, 0x00, 0x10, 0x00, 0x10, 0x00, 0x10,
                    // 0x20 act_look(151, 150)
                    0x20, 151, 0, 150, 0,
                    // 0x21 subsys
                    0x21,
                    // 0x22 battle_formation(389)
                    0x22, 0x85, 0x01,
                    // 0x23 party_roster(4, 0, 1, 2, 3)
                    0x23, 4, 0, 0, 0, 1, 0, 2, 0, 3, 0,
                    // 0x05 win_close_wait
                    0x05,
                    0x00
                ];
                mAll.Start(new ScriptProgram(Wild3EventVm.Name, "all36", 0, fullOps, [0], 0), 0);
                mAll.Run();
                // 0x1C starts its battle and yields, as the retail handler (0x176940) returns -1
                if (mAll.Status != ScriptStatus.Waiting || vmAll.LastScriptEffect is not { Id: 42 } || vmAll.ActiveScreenOverlay is not null)
                    throw new InvalidOperationException("Opcode 0x1C effect_battle did not yield after starting its battle.");
                vmAll.ClearWait();
                mAll.Run();
                // 0x21 gives the frame to its subsystem and yields, as the retail handler does
                if (mAll.Status != ScriptStatus.Waiting || vmAll.LastEffectOrBattle == 389)
                    throw new InvalidOperationException("Opcode 0x21 subsys did not yield to its subsystem.");
                vmAll.ClearWait();
                mAll.Run();
                if (vmAll.LastActorAnimation is not { Actor: 0, AnimationId: 16385 })
                    throw new InvalidOperationException("Opcode 0x15 act_anim did not decode properly.");
                if (vmAll.LastSceneTint is not { ToR: 4096, FromR: 3198 })
                    throw new InvalidOperationException("Opcode 0x16/0x1F scene_tint did not decode properly.");
                if (vmAll.CurrentBgmId != 5)
                    throw new InvalidOperationException($"Opcode 0x1B BGM restore (0xFF) expected 5, got {vmAll.CurrentBgmId}.");
                if (vmAll.LastScriptEffect is not { Id: 42, Parameter: 7, Mode: 0 })
                    throw new InvalidOperationException("Opcode 0x1C effect_battle did not decode properly.");
                if (vmAll.ActiveScreenOverlay is not { Alpha: 96, Width: 640, Height: 224 })
                    throw new InvalidOperationException("Opcode 0x1E screen_overlay did not decode properly.");
                if (vmAll.LastEffectOrBattle != 389)
                    throw new InvalidOperationException($"Opcode 0x22 battle_formation expected 389, got {vmAll.LastEffectOrBattle}.");
                if (vmAll.LastPartyRoster is not { Count: 4, Slot0: 0, Slot1: 1, Slot2: 2, Slot3: 3 })
                    throw new InvalidOperationException("Opcode 0x23 party_roster did not decode properly.");
                if (mAll.Status != ScriptStatus.Waiting || vmAll.WaitMode != -5)
                    throw new InvalidOperationException("Opcode 0x05 win_close_wait did not yield with WaitMode=-5.");
            }
            // Wave 3 Step 1: Retail Pickpocket (0x208DF0 two-slot steal + 99 cap) and Escape (0x208C20 FP% roll).
            {
                var wSt = new Wild3World(16);
                wSt.Party.Add(new Wild3PartyMember("Virginia", 5, 200, 30, 20, 15) { Fp = 0 });
                // Two-slot steal: slot 1 (HealBerry, 30%), slot 2 (PotionBerry, 70%) -> guaranteed steal of one or the other.
                bool sawSlot1 = false, sawSlot2 = false;
                for (int seed = 0; seed < 40; seed++)
                {
                    var gob = new Wild3Enemy("Gob", 100, 15, 5, 10, 10,
                        stealItemId: Wild3ItemIds.HealBerry, stealRate: 30,
                        stealItem2Id: Wild3ItemIds.PotionBerry, stealRate2: 70);
                    var bSt = new Wild3Battle(0, wSt, [gob], randomSeed: seed);
                    int got = bSt.PartySteal(0, 0);
                    if (got == Wild3ItemIds.HealBerry) sawSlot1 = true;
                    else if (got == Wild3ItemIds.PotionBerry) sawSlot2 = true;
                    if (!gob.Stolen || bSt.PartySteal(0, 0) != -1)
                        throw new InvalidOperationException("Pickpocket (0x208DF0) must set Stolen flag and disallow second steal.");
                }
                if (!sawSlot1 || !sawSlot2)
                    throw new InvalidOperationException($"Pickpocket (0x208DF0) must roll both steal slots: sawSlot1={sawSlot1}, sawSlot2={sawSlot2}.");

                // 99-item cap check (0x208F50: count == 0x63 -> fail without setting Stolen).
                wSt.SetItemCount(Wild3ItemIds.HealBerry, 99);
                var capGob = new Wild3Enemy("Gob", 100, 15, 5, 10, 10, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100);
                var bCap = new Wild3Battle(0, wSt, [capGob], randomSeed: 1);
                if (bCap.PartySteal(0, 0) != -1 || capGob.Stolen)
                    throw new InvalidOperationException("Pickpocket (0x208DF0) must refuse steal when item count is already 99.");

                // Retail Escape (0x208C20): rand() % 100 < actor.Fp, blocked on boss formations.
                wSt.Party[0].Fp = 0;
                var bEsc0 = new Wild3Battle(0, wSt, [new Wild3Enemy("Gob", 100, 15, 5, 10, 10)], randomSeed: 7);
                if (bEsc0.PartyEscape(0))
                    throw new InvalidOperationException("PartyEscape (0x208C20) must fail at 0 FP.");
                wSt.Party[0].Fp = 100;
                if (!bEsc0.PartyEscape(0) || bEsc0.Outcome != Wild3BattleOutcome.Escaped)
                    throw new InvalidOperationException("PartyEscape (0x208C20) must succeed at 100 FP on non-boss formation.");
                var bEscBoss = new Wild3Battle(0, wSt, [new Wild3Enemy("Boss", 100, 15, 5, 10, 10)], randomSeed: 7, isBossBattle: true);
                if (bEscBoss.PartyEscape(0))
                    throw new InvalidOperationException("PartyEscape (0x208C20) must fail on boss/no-escape formations even at 100 FP.");
            }
            // Wave 3 Step 2: Wild3Battle consumes Wild3Executable.Actions (0x00468950) for Arcana FP/Power and Summon Power.
            {
                var synthActions = new Wild3ActionRecord[128];
                synthActions[11] = new Wild3ActionRecord(0x10, 1, 100, 8, 0, 0, 0, 0, 0);   // Assault Tide (pwr 8)
                synthActions[20] = new Wild3ActionRecord(0x00, 1, 100, 16, 0, 0, 0, 0, 0);  // Phantasmic Heart (pwr 16)
                synthActions[27] = new Wild3ActionRecord(0x00, 8, 0, 0, 0, 0, 7, 0, 0);     // Protect (fp 8)
                synthActions[30] = new Wild3ActionRecord(0x02, 10, 0, 2, 0, 0, 1, 0, 0);    // Refrigerate (fp 10, pwr 2)
                var wAct = new Wild3World(16);
                wAct.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20) { Magic = 40, Fp = 10 });
                wAct.EquipMediumSlot(0, 0, 0); // Schturdark (med 0 -> #11 Assault Tide)
                var bAct = new Wild3Battle(0, wAct, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10)], randomSeed: 5, actions: synthActions);
                wAct.Party[0].Fp = 10;
                // Refrigerate fallback FP is 15, but retail action #30 has FpMin=10 -> succeeds at 10 FP!
                Wild3ArcanaOutcome refRes = bAct.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Refrigerate, "Refrigerate", 15, Wild3Element.Water, false), 0);
                if (!refRes.Succeeded || wAct.Party[0].Fp != 0)
                    throw new InvalidOperationException($"ExecuteArcanaSpell must use retail action #30 FpMin=10: ok={refRes.Succeeded}, fp={wAct.Party[0].Fp}.");
                wAct.Party[0].Fp = 8;
                Wild3ArcanaOutcome protRes = bAct.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Protect, "Protect", 20, Wild3Element.Earth, true), 0);
                if (!protRes.Succeeded || wAct.Party[0].Fp != 0 || !bAct.PartyProtected)
                    throw new InvalidOperationException($"ExecuteArcanaSpell must use retail action #27 FpMin=8: ok={protRes.Succeeded}, fp={wAct.Party[0].Fp}.");
                // Summon power comparison: #20 Phantasmic Heart (pwr 16) vs #11 Assault Tide (pwr 8) with same seed & FP.
                var wS1 = new Wild3World(16);
                wS1.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20) { Magic = 40 });
                wS1.EquipMediumSlot(0, 0, 0); // Schturdark -> #11 (pwr 8)
                var bS1 = new Wild3Battle(0, wS1, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10, magicDefense: 10)], randomSeed: 12, actions: synthActions);
                wS1.Party[0].Fp = 100;
                int dmg8 = bS1.PartySummonGuardian(0, 0);
                var wS2 = new Wild3World(16);
                wS2.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20) { Magic = 40 });
                wS2.EquipMediumSlot(0, 0, 5); // Zephyr -> #20 Phantasmic Heart (pwr 16)
                var bS2 = new Wild3Battle(0, wS2, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10, magicDefense: 10)], randomSeed: 12, actions: synthActions);
                wS2.Party[0].Fp = 100;
                int dmg16 = bS2.PartySummonGuardian(0, 0);
                if (dmg16 <= dmg8)
                    throw new InvalidOperationException($"Summon must read retail Power from Actions: pwr16={dmg16} should exceed pwr8={dmg8}.");
            }
            // Wave 3 Step 3: Retail monster AI action selection (0x21B950 + BTLMON sub-block 7 actions).
            {
                var gobActions = new Wild3ActionRecord[540];
                gobActions[209] = new Wild3ActionRecord(0, 0, 0, 2, 0, 0, 0, 0, 0); // Reckless (pwr 2, physical)
                gobActions[214] = new Wild3ActionRecord(0, 0, 0, 0, 0, 0, 2, 0, 0); // No, you go! (pwr 0)
                gobActions[248] = new Wild3ActionRecord(0, 0, 0, 3, 0, 0, 0, 0, 0); // Gob Army (pwr 3, physical)
                gobActions[529] = new Wild3ActionRecord(0, 0, 0, 3, 0, 0, 0, 0, 0); // Reckless (pwr 3, physical)
                var wAi = new Wild3World(16);
                wAi.Party.Add(new Wild3PartyMember("Virginia", 5, 5000, 30, 10, 15));
                var gob = new Wild3Enemy("Gob", 200, 25, 5, 10, 10, aim: 200, eva: 0)
                {
                    Actions = ["Reckless", "No, you go!", "Gob Army", "Reckless"],
                    ActionIds = [209, 214, 248, 529],
                };
                var bAi = new Wild3Battle(0, wAi, [gob], randomSeed: 3, actions: gobActions);
                var seenIds = new System.Collections.Generic.HashSet<int>();
                bool sawZeroPower = false, sawDamaging = false;
                for (int t = 0; t < 40; t++)
                {
                    int dmg = bAi.EnemyTakeTurn(0, 0);
                    seenIds.Add(bAi.LastEnemyActionId);
                    if (bAi.LastEnemyActionId == 214)
                    {
                        if (dmg != 0 || bAi.LastEnemyActionName != "No, you go!")
                            throw new InvalidOperationException($"Gob #214 'No, you go!' must deal 0 dmg and record name, got dmg={dmg}, name='{bAi.LastEnemyActionName}'.");
                        sawZeroPower = true;
                    }
                    else if (dmg > 0)
                    {
                        sawDamaging = true;
                    }
                }
                if (seenIds.Count < 3 || !sawZeroPower || !sawDamaging)
                    throw new InvalidOperationException($"Monster AI (0x21B950) must sample across Gob's action slots: seen={seenIds.Count}, zero={sawZeroPower}, dmg={sawDamaging}.");
            }
            // Wave 4 Step 2 / Wave 25: Retail ARM tune-up table (0x004DD690, 0x291D70) SHT/HIT/BLT/WGT/CRT order and x10 Gella costs.
            {
                var virgTbl = new Wild3ArmTuneUpEntry[16];
                virgTbl[0] = new Wild3ArmTuneUpEntry(8, 0, 16, 0, 5, 0, 0, 0, 2, 0);
                virgTbl[1] = new Wild3ArmTuneUpEntry(15, 150, 32, 60, 6, 90, 1, 15, 3, 30);
                var armTables = new System.Collections.Generic.IReadOnlyList<Wild3ArmTuneUpEntry>[] { virgTbl };
                var wArm = new Wild3World(16) { Gella = 10000 };
                wArm.Party.Add(new Wild3PartyMember("Virginia", 1, 31, 20, 10, 15, maxBullets: 5) { Drifter = 0, Attack = 20, Aim = 34, ArmPower = 8, ArmAim = 16 });
                int rfxBefore = wArm.Party[0].Rfx;
                int shotCost = wArm.UpgradeArmStat(0, Wild3ArmStat.Shot, armTables);
                int hitCost = wArm.UpgradeArmStat(0, Wild3ArmStat.Hit, armTables);
                int bltCost = wArm.UpgradeArmStat(0, Wild3ArmStat.Bullets, armTables);
                int wgtCost = wArm.UpgradeArmStat(0, Wild3ArmStat.Weight, armTables);
                int crtCost = wArm.UpgradeArmStat(0, Wild3ArmStat.Critical, armTables);
                if (shotCost != 1500 || hitCost != 600 || bltCost != 900 || wgtCost != 150 || crtCost != 300
                    || wArm.Party[0].Attack != 27 || wArm.Party[0].ArmPower != 15 || wArm.Party[0].Aim != 50 || wArm.Party[0].ArmAim != 32
                    || wArm.Party[0].MaxBullets != 6 || wArm.Party[0].WeightLevel != 1 || wArm.Party[0].CritLevel != 1 || wArm.Party[0].Rfx != rfxBefore)
                    throw new InvalidOperationException($"Retail ARM tune-up (0x004DD690/0x291D70) mismatch: costs=({shotCost},{hitCost},{bltCost},{wgtCost},{crtCost}), att={wArm.Party[0].Attack}, aim={wArm.Party[0].Aim}, blt={wArm.Party[0].MaxBullets}, wgt={wArm.Party[0].WeightLevel}, crt={wArm.Party[0].CritLevel}, rfx={wArm.Party[0].Rfx}.");
            }
            // Wave 4 Step 3: Retail Lucky Shot (#16) guaranteed drop rule (0x1FF74C) even at 0% normal DropRate.
            {
                var wLs = new Wild3World(16);
                wLs.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 20) { Magic = 60, Fp = 100 });
                wLs.EquipMediumSlot(0, 0, 11); // Disaster Luck / Chapapanga -> action #16 Lucky Shot
                var eRare = new Wild3Enemy("RareGob", 10, 10, 5, 10, 10, dropItemId: Wild3ItemIds.PotionBerry, dropRate: 0);
                var bLs = new Wild3Battle(0, wLs, [eRare], randomSeed: 9);
                wLs.Party[0].Fp = 100;
                bLs.PartySummonGuardian(0, 0);
                if (bLs.Outcome != Wild3BattleOutcome.Victory || bLs.DroppedItems.Count != 1 || bLs.DroppedItems[0] != Wild3ItemIds.PotionBerry)
                    throw new InvalidOperationException($"Lucky Shot (#16, 0x1FF74C) must guarantee enemy drop: outcome={bLs.Outcome}, drops={bLs.DroppedItems.Count}.");
            }
            // Wave 5 Step 1: Retail Guardian Medium percentage stat bonuses (0x004DD5C0 / 0x18D540).
            {
                var medTbl = new Wild3MediumStatPercent[12];
                medTbl[1] = new Wild3MediumStatPercent(0, 0, 30, 0, 0, 0, 0, 10);  // Schturdark (+30% MAG)
                medTbl[2] = new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0);   // Moor Gault (+30% ATT)
                medTbl[11] = new Wild3MediumStatPercent(0, 0, 50, 50, 0, 0, 0, 0); // Luceid (+50% MAG, +50% MGR)
                var wMed = new Wild3World(16);
                wMed.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 100, 50, 40) { Attack = 100, Magic = 80, MagicDefense = 60 });
                wMed.EquipMediumSlot(0, 0, 0); // Schturdark (+30% MAG)
                wMed.EquipMediumSlot(0, 1, 1); // Moor Gault (+30% ATT)
                wMed.EquipMediumSlot(0, 2, 6); // Luceid (+50% MAG, +50% MGR)
                Wild3MediumBonus pct = Wild3World.TotalMediumBonus(wMed.Party[0], medTbl);
                if (pct.Atp != 30 || pct.Mag != 64 || pct.Mgr != 30)
                    throw new InvalidOperationException($"Retail Medium percentage bonus (0x004DD5C0) mismatch: atp={pct.Atp}, mag={pct.Mag}, mgr={pct.Mgr}.");
            }
            // Wave 5 Step 4: Retail item table (0x002E7A88) & Discount Card (0x18CF00) shop pricing.
            {
                var items = new Wild3ItemRecord[4];
                items[0] = new Wild3ItemRecord(0x14, 0x9B, 0x004C, 20, 0, 0);   // Heal Berry 20G
                items[2] = new Wild3ItemRecord(0x14, 0x9B, 0x004E, 1200, 0, 0); // Mega Berry 1200G
                Wild3Shop shopFull = Wild3Shop.FromRetailItemIds([0, 2], items, hasDiscountItem: false);
                Wild3Shop shopDisc = Wild3Shop.FromRetailItemIds([0, 2], items, hasDiscountItem: true);
                if (shopFull.Stock[0].BuyPrice != 20 || shopFull.Stock[1].BuyPrice != 1200
                    || shopDisc.Stock[0].BuyPrice != 10 || shopDisc.Stock[1].BuyPrice != 600)
                    throw new InvalidOperationException("Retail shop pricing (0x002E7A88 / 0x18CF00) mismatch.");
            }
            // Wave 6: Wild3Battle consumes MediumStatBonuses (0x004DD5C0) for percentage ATT scaling in live combat.
            {
                var medTbl = new Wild3MediumStatPercent[12];
                medTbl[2] = new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0); // Moor Gault (+30% ATT)
                var wB1 = new Wild3World(16);
                wB1.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 100, 50, 40) { Attack = 100 });
                var bPlain = new Wild3Battle(0, wB1, [new Wild3Enemy("Dummy", 5000, 10, 20, 10, 10)], randomSeed: 4, mediumStatBonuses: medTbl);
                int dmgPlain = bPlain.PartyAttack(0, 0);
                var wB2 = new Wild3World(16);
                wB2.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 100, 50, 40) { Attack = 100 });
                wB2.EquipMediumSlot(0, 0, 1); // Moor Gault (+30% ATT -> +30 ATT)
                var bBuff = new Wild3Battle(0, wB2, [new Wild3Enemy("Dummy", 5000, 10, 20, 10, 10)], randomSeed: 4, mediumStatBonuses: medTbl);
                int dmgBuff = bBuff.PartyAttack(0, 0);
                if (dmgBuff <= dmgPlain)
                    throw new InvalidOperationException($"Wild3Battle must apply retail Medium percentage bonuses (0x004DD5C0): plain={dmgPlain}, buff={dmgBuff}.");
            }
            // Wave 7: Retail MigrantLevel (0x18CEC0), ECN cancel clamping (0x1F8060), and PersonalSkill PsCost/MaxRank (0x004DDBF0).
            {
                var wMig = new Wild3World(16) { MigrantLevel = 25, EncounterGauge = 10 };
                wMig.SetItemCount(Wild3ItemIds.MigrantSeal, 25);
                if (wMig.RetailMigrantLevel != 20)
                    throw new InvalidOperationException($"RetailMigrantLevel (0x18CEC0) must cap at 20, got {wMig.RetailMigrantLevel}.");
                // Formation Lv 22 vs clamped Migrant Lv 20 -> White tier, costs 2 ECN (10 -> 8).
                if (wMig.EvaluateEncounterTier(22) != Wild3EncounterTier.WhiteCancellable || !wMig.TryCancelEncounter(22) || wMig.EncounterGauge != 8)
                    throw new InvalidOperationException($"TryCancelEncounter (0x1F8060) must clamp MigrantLevel to 20: ecn={wMig.EncounterGauge}.");
                var psTbl = new Wild3PersonalSkillRecord[60];
                psTbl[55] = new Wild3PersonalSkillRecord(3, 1, 87, 1); // Initiative (#55 in 0x004DDBF0): cost 3, maxRank 1
                wMig.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20) { PsPoints = 2 });
                if (wMig.LearnPersonalSkill(0, Wild3PersonalSkill.Initiative, psTbl))
                    throw new InvalidOperationException("LearnPersonalSkill (0x004DDBF0) must reject Initiative when PsPoints < 3.");
                wMig.Party[0].PsPoints = 6;
                if (!wMig.LearnPersonalSkill(0, Wild3PersonalSkill.Initiative, psTbl) || wMig.Party[0].PsPoints != 3 || wMig.Party[0].InitiativeRank != 1)
                    throw new InvalidOperationException("LearnPersonalSkill (0x004DDBF0) must deduct 3 PS Points for Initiative.");
                if (wMig.LearnPersonalSkill(0, Wild3PersonalSkill.Initiative, psTbl))
                    throw new InvalidOperationException("LearnPersonalSkill (0x004DDBF0) must enforce MaxRank=1 for Initiative.");
            }
            // Wave 8: Retail elemental killing-blow Gem drops (0x1FF998..0x1FFD80, items 98..105).
            {
                if (Wild3Battle.ElementalGemItemId(0x01) != 100 || Wild3Battle.ElementalGemItemId(0x02) != 103
                    || Wild3Battle.ElementalGemItemId(0x04) != 98 || Wild3Battle.ElementalGemItemId(0x08) != 101
                    || Wild3Battle.ElementalGemItemId(0x10) != 99 || Wild3Battle.ElementalGemItemId(0x20) != 102
                    || Wild3Battle.ElementalGemItemId(0x40) != 104 || Wild3Battle.ElementalGemItemId(0x80) != 105)
                    throw new InvalidOperationException("ElementalGemItemId (0x1FFA00..0x1FFD80) bitmask mapping mismatch.");
                var wGem = new Wild3World(16);
                wGem.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 20) { Magic = 60, Fp = 50 });
                var eFire = new Wild3Enemy("Gob", 10, 10, 5, 10, 10);
                var bGem = new Wild3Battle(0, wGem, [eFire], randomSeed: 3);
                wGem.Party[0].Fp = 50;
                bGem.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (bGem.Outcome != Wild3BattleOutcome.Victory || bGem.DroppedItems.Count != 1 || bGem.DroppedItems[0] != 100 || wGem.GetItemCount(100) != 1)
                    throw new InvalidOperationException($"Fire Arcana kill must drop Fire Gem (100): outcome={bGem.Outcome}, drops={bGem.DroppedItems.Count}.");
            }
            // Wave 9: Retail 12-Medium 4-Arcana action ID mapping (#25..#72, matching 0x004DDB90) & Heal (#31, 0x212028) formula.
            {
                var sch = Wild3Catalog.ResolveRetailMediumArcanaActionIds(0);
                var moor = Wild3Catalog.ResolveRetailMediumArcanaActionIds(1);
                var time = Wild3Catalog.ResolveRetailMediumArcanaActionIds(9);
                var luc = Wild3Catalog.ResolveRetailMediumArcanaActionIds(6);
                if (sch.Count != 4 || sch[0] != 29 || sch[3] != 32
                    || moor[0] != 33 || moor[3] != 36
                    || time[0] != 53 || time[3] != 56
                    || luc[0] != 69 || luc[3] != 72)
                    throw new InvalidOperationException("ResolveRetailMediumArcanaActionIds did not match #25..#72.");

                var wH = new Wild3World(16);
                wH.Party.Add(new Wild3PartyMember("Virginia", 10, 1000, 40, 20, 20) { Hp = 100, Magic = 100 });
                var bH = new Wild3Battle(0, wH, [new Wild3Enemy("Gob", 200, 10, 10, 10, 10)], randomSeed: 5);
                wH.Party[0].Fp = 50;
                int healed = bH.PartyHealArcana(0, 0);
                // Retail #31 Heal (0x212028): 12 FP, ((100 * 3) / 2) * [80..119] / 100 => 120..178.
                if (wH.Party[0].Fp != 38 || healed < 120 || healed > 178)
                    throw new InvalidOperationException($"Retail Heal (#31, 0x212028) mismatch: fp={wH.Party[0].Fp}, healed={healed}.");
            }
            // Wave 10: Retail 60-entry PS alignment (0x002E4F94 + 0x004DDBF0), FP Plus (#38, 0x1FDB58), and Weakness (#40, 0x2134EC).
            {
                if (Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.Counter) != 23
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.Defender) != 25
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.FpAdvance) != 38
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.Initiative) != 55)
                    throw new InvalidOperationException("PersonalSkillRecordIndex did not match 60-entry 0x004DDBF0 alignment.");
                if (Wild3Battle.RetailWeaknessDamage(100, 0) != 300 || Wild3Battle.RetailWeaknessDamage(100, 2) != 350
                    || Wild3Battle.RetailWeaknessDamage(100, 4) != 400)
                    throw new InvalidOperationException("RetailWeaknessDamage (0x2134EC) must compute 3.0f + 0.25f * rank.");
                var wFp0 = new Wild3World(16);
                wFp0.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { FpAdvanceRank = 0 });
                var bFp0 = new Wild3Battle(0, wFp0, [new Wild3Enemy("Gob", 500, 10, 5, 10, 10)], randomSeed: 9);
                wFp0.Party[0].Fp = 10;
                bFp0.PartyFocus(0);
                var wFp4 = new Wild3World(16);
                wFp4.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { FpAdvanceRank = 4 });
                var bFp4 = new Wild3Battle(0, wFp4, [new Wild3Enemy("Gob", 500, 10, 5, 10, 10)], randomSeed: 9);
                wFp4.Party[0].Fp = 10;
                bFp4.PartyFocus(0);
                if (wFp4.Party[0].Fp != wFp0.Party[0].Fp + 4)
                    throw new InvalidOperationException($"FP Plus (#38, 0x1FDB58) must add +rank to FP gains: base={wFp0.Party[0].Fp}, fpPlus4={wFp4.Party[0].Fp}.");
            }
            // Wave 11: Retail ATT Plus (#46, 0x20D708), Critical Hit (#22, 0x216270), and Counterattack (#23, 0x214478).
            {
                if (Wild3Battle.RetailCriticalDamage(100, 0) != 200 || Wild3Battle.RetailCriticalDamage(100, 2) != 250
                    || Wild3Battle.RetailCriticalDamage(100, 4) != 300)
                    throw new InvalidOperationException("RetailCriticalDamage (0x216270) must compute 2.0f + 0.25f * rank.");
                if (Wild3Battle.RetailCounterattackThreshold(0, 2) != 0 || Wild3Battle.RetailCounterattackThreshold(1, 2) != 3
                    || Wild3Battle.RetailCounterattackThreshold(2, 2) != 6 || Wild3Battle.RetailCounterattackThreshold(2, 4) != 8)
                    throw new InvalidOperationException("RetailCounterattackThreshold (0x214478) must compute (luck - 2) + rank * 3.");
                var wA0 = new Wild3World(16);
                wA0.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 100, 20, 20) { Attack = 100, AttackerRank = 0 });
                var bA0 = new Wild3Battle(0, wA0, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 11);
                int dmgA0 = bA0.PartyAttack(0, 0);
                var wA2 = new Wild3World(16);
                wA2.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 100, 20, 20) { Attack = 100, AttackerRank = 2 });
                var bA2 = new Wild3Battle(0, wA2, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 11);
                int dmgA2 = bA2.PartyAttack(0, 0);
                // With DEF=0, Power=2 vs Power=2+2=4 doubles damage exactly.
                if (dmgA2 != dmgA0 * 2)
                    throw new InvalidOperationException($"ATT Plus (#46, 0x20D708) must add +rank to Power: r0={dmgA0}, r2={dmgA2}.");
            }
            // Wave 12: Retail Green Thumb (#48, 0x210CBC..0x210F40), EXP Boost (#49, 0x233EDC), Gella Boost (#50, 0x233E80),
            // Eagle Eye (#53) vs Initiative (#55, 0x1F7244), and Lifebringer (#58, 0x234A70..0x234BC0).
            {
                if (Wild3Battle.RetailBerryHeal(Wild3ItemIds.HealBerry, 0) != 300
                    || Wild3Battle.RetailBerryHeal(Wild3ItemIds.HealBerry, 2) != 450
                    || Wild3Battle.RetailBerryHeal(Wild3ItemIds.HealBerry, 4) != 600
                    || Wild3Battle.RetailBerryHeal(Wild3ItemIds.PotionBerry, 4) != 2000
                    || Wild3Battle.RetailBerryHeal(Wild3ItemIds.MegaBerry, 4) != 6000)
                    throw new InvalidOperationException("RetailBerryHeal (#48 Green Thumb, 0x210CBC) must add (base * rank) / 4.");
                var wGr = new Wild3World(16);
                wGr.Party.Add(new Wild3PartyMember("Virginia", 10, 1000, 40, 20, 20) { Hp = 100, GreenThumbRank = 4 });
                wGr.Party.Add(new Wild3PartyMember("Jet", 10, 1000, 40, 20, 20) { Hp = 100, GreenThumbRank = 0 });
                wGr.SetItemCount(Wild3ItemIds.HealBerry, 3);
                var bGr = new Wild3Battle(0, wGr, [new Wild3Enemy("Gob", 200, 10, 10, 10, 10)], randomSeed: 7);
                int hUser = bGr.PartyUseItem(Wild3ItemIds.HealBerry, 1, userMember: 0);
                if (hUser != 600)
                    throw new InvalidOperationException($"PartyUseItem with rank-4 Green Thumb user must heal 600, got {hUser}.");
                wGr.Party[0].Fp = 50;
                wGr.Party[0].Hp = 100;
                wGr.Party[1].Hp = 100;
                int hMystic = bGr.PartyMystic(0, Wild3ItemIds.HealBerry);
                if (hMystic != 1200)
                    throw new InvalidOperationException($"PartyMystic with rank-4 Green Thumb must heal 600 per Drifter (1200), got {hMystic}.");
                if (Wild3Battle.RetailExpMultiplierTenths(0, 0) != 10
                    || Wild3Battle.RetailExpMultiplierTenths(0, 4) != 14
                    || Wild3Battle.RetailExpMultiplierTenths(90, 4) != 99)
                    throw new InvalidOperationException("RetailExpMultiplierTenths (#49, 0x233EDC) must add +1 tenth/rank capped at 99.");
                // Gella Card (+base) and Gella Boost (+base) are additive (3x base = 300 on 100G enemy).
                var wGb = new Wild3World(16);
                wGb.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 40, 80, 20) { GellaBoostRank = 4 });
                wGb.SetItemCount(Wild3ItemIds.GellaCard, 1);
                var bGb = new Wild3Battle(0, wGb, [new Wild3Enemy("Gob", 10, 5, 0, 100, 50)], randomSeed: 9);
                bGb.PartyUseGellaCard(0);
                bGb.PartyAttack(0, 0);
                // SCUS_972.03 0x00200070..0x002000DC + 0x00233EC4..0x00233ED8: Gella Card doubles enemy Gella into baseGella (200),
                // then #50 Gella Boost doubles baseGella to 400 (4x combined).
                if (bGb.LastGainedGella != 400)
                    throw new InvalidOperationException($"Gella Card + 100% Gella Boost (#50, 0x200090 + 0x233EC4) must yield 4x (400), got {bGb.LastGainedGella}.");
                // Lifebringer (#58, 0x234A70..0x234BC0): 500 missing / 1000 max -> pctNeeded=50; rank 0 -> 50 VIT, rank 4 -> 10 VIT.
                var (vit0, rec0) = Wild3Battle.RetailVitRecovery(500, 1000, 100, lifebringerRank: 0);
                var (vit4, rec4) = Wild3Battle.RetailVitRecovery(500, 1000, 100, lifebringerRank: 4);
                if (vit0 != 50 || rec0 != 500 || vit4 != 10 || rec4 != 500)
                    throw new InvalidOperationException($"RetailVitRecovery (#58 Lifebringer, 0x234A70) mismatch: r0=({vit0},{rec0}), r4=({vit4},{rec4}).");
                if (Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.EagleEye) != 53
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.Lifebringer) != 58)
                    throw new InvalidOperationException("PersonalSkillRecordIndex must map EagleEye->53 and Lifebringer->58.");
                // SaveVersion 19 round-trip preserves EagleEyeRank and LifebringerRank.
                wGb.Party[0].EagleEyeRank = 1;
                wGb.Party[0].LifebringerRank = 3;
                var wGbLoaded = new Wild3World(16);
                wGbLoaded.LoadFromBytes(wGb.SaveToBytes());
                if (wGbLoaded.Party[0].EagleEyeRank != 1 || wGbLoaded.Party[0].LifebringerRank != 3)
                    throw new InvalidOperationException("SaveVersion 19 round-trip lost EagleEyeRank/LifebringerRank.");
            }
            // Wave 13: Retail FP Save (#39), Necronomicon (#45), ATT Blocker (#24), Defender (#25),
            // Arcana Blocker (#44), Status Guard (#56), Regeneration (#41), Restoration (#42), Resurrection (#29),
            // and complete ATT Plus (#46) Power addition parity across all ARM skills.
            {
                if (Wild3Battle.RetailFpSaveCost(20, 0) != 20
                    || Wild3Battle.RetailFpSaveCost(20, 2) != 15
                    || Wild3Battle.RetailFpSaveCost(20, 4) != 10
                    || Wild3Battle.RetailFpSaveCost(12, 4) != 6)
                    throw new InvalidOperationException("RetailFpSaveCost (#39, 0x24BCC0) must compute base * (8 - rank) / 8.");
                if (Wild3Battle.RetailArcanaBlockerTriggers(100, 0)
                    || Wild3Battle.RetailArcanaBlockerTriggers(99, 1) || !Wild3Battle.RetailArcanaBlockerTriggers(100, 1)
                    || Wild3Battle.RetailArcanaBlockerTriggers(74, 2) || !Wild3Battle.RetailArcanaBlockerTriggers(75, 2)
                    || Wild3Battle.RetailArcanaBlockerTriggers(49, 3) || !Wild3Battle.RetailArcanaBlockerTriggers(50, 3)
                    || Wild3Battle.RetailArcanaBlockerTriggers(24, 4) || !Wild3Battle.RetailArcanaBlockerTriggers(25, 4))
                    throw new InvalidOperationException("RetailArcanaBlockerTriggers (#44, 0x203C98) threshold mismatch.");
                if (Wild3Battle.RetailRegenerationHeal(1000, 1) != 100 || Wild3Battle.RetailRegenerationHeal(1000, 2) != 200)
                    throw new InvalidOperationException("RetailRegenerationHeal (#41, 0x1FE000) must heal maxHp * rank / 10.");
                if (Wild3Battle.RetailResurrectionThreshold(4, 2) != 6 || Wild3Battle.RetailResurrectionHp(500, 40) != 200 || Wild3Battle.RetailResurrectionHp(500, 0) != 0)
                    throw new InvalidOperationException("Resurrection (#29, 0x1FEEE0..0x1FF130) threshold/HP mismatch.");
                // Live FP Save + Necronomicon (#45) test:
                var wN0 = new Wild3World(16);
                wN0.Party.Add(new Wild3PartyMember("Gallows", 10, 400, 100, 20, 20) { Magic = 100, FpSaveRank = 4, NecronomiconRank = 0 });
                var bN0 = new Wild3Battle(0, wN0, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 19);
                wN0.Party[0].Fp = 50;
                int n0 = bN0.PartyArcana(0, 0, 20, Wild3Element.None);
                if (wN0.Party[0].Fp != 40)
                    throw new InvalidOperationException($"FP Save rank 4 must halve 20 FP to 10 FP (50->40), got {wN0.Party[0].Fp}.");
                var wN2 = new Wild3World(16);
                wN2.Party.Add(new Wild3PartyMember("Gallows", 10, 400, 100, 20, 20) { Magic = 100, NecronomiconRank = 2 });
                var bN2 = new Wild3Battle(0, wN2, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 19);
                wN2.Party[0].Fp = 50;
                int n2 = bN2.PartyArcana(0, 0, 20, Wild3Element.None);
                // With MGR=0, Power 2 vs Power 2+2=4 doubles spell damage exactly.
                if (Math.Abs(n2 - n0 * 2) > 1)
                    throw new InvalidOperationException($"Necronomicon (#45, 0x20CE30) must add +rank to magic Power: r0={n0}, r2={n2}.");
                // Live Arcana Blocker (#44) blocks enemy magic at FP >= 25 (rank 4).
                var wBlk = new Wild3World(16);
                wBlk.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { ArcanaBlockerRank = 4 });
                var bBlk = new Wild3Battle(0, wBlk, [new Wild3Enemy("Mage", 500, 50, 10, 10, 10, magic: 80)], randomSeed: 5);
                wBlk.Party[0].Fp = 25;
                int blkDmg = bBlk.EnemyMagicAttack(0, 0);
                if (blkDmg != 0 || !bBlk.LastAttackBlocked)
                    throw new InvalidOperationException($"Arcana Blocker rank 4 at 25 FP must nullify magic: dmg={blkDmg}, blocked={bBlk.LastAttackBlocked}.");
                // Live Status Guard (#56, 0x20B7A4) grants 100% immunity while Guarding, not when unguarded.
                var wSg = new Wild3World(16);
                wSg.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { StatusLockRank = 1 });
                var bSg = new Wild3Battle(0, wSg, [new Wild3Enemy("Bug", 500, 10, 10, 10, 10)], randomSeed: 5);
                bSg.PartyGuard(0);
                if (bSg.EnemyInflictStatus(0, 0, Wild3Status.Poison))
                    throw new InvalidOperationException("Status Guard (#56, 0x20B7A4) must block status while Guarding.");
                // Live 100-FP Restoration (#42) + Regeneration (#41) on crossing to 100 FP (clears Disease first, then heals 20%).
                var wReg = new Wild3World(16);
                wReg.Party.Add(new Wild3PartyMember("Clive", 10, 500, 40, 20, 20) { Hp = 200, ForceChargeRank = 1, RestorationRank = 1, RegenerationRank = 2, Status = Wild3Status.Disease | Wild3Status.Poison });
                var bReg = new Wild3Battle(0, wReg, [new Wild3Enemy("Gob", 500, 10, 10, 10, 10)], randomSeed: 5);
                wReg.Party[0].Fp = 90;
                bReg.PartyGuard(0); // +25 Force Charge -> crosses 90 -> 100
                if (wReg.Party[0].Status != Wild3Status.None || wReg.Party[0].Hp != 300)
                    throw new InvalidOperationException($"100-FP Restoration+Regeneration (0x1FDDB4/0x1FE000) expected status=None hp=300, got status={wReg.Party[0].Status} hp={wReg.Party[0].Hp}.");
                // Live Defender (#25, 0x14CFC0) and ATT Blocker (#24, 0x204A1C) and Resurrection (#29, 0x1FEEE0) trigger across seeds.
                bool sawDefender = false, sawAttBlock = false, sawResurrect = false;
                for (int seed = 1; seed <= 80 && (!sawDefender || !sawAttBlock || !sawResurrect); seed++)
                {
                    var wDef = new Wild3World(16);
                    wDef.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { Hp = 500 });
                    wDef.Party.Add(new Wild3PartyMember("Clive", 10, 500, 40, 20, 20) { Hp = 500, DefenderRank = 2, Luck = Wild3Luck.Best });
                    var bDef = new Wild3Battle(0, wDef, [new Wild3Enemy("Gob", 500, 50, 10, 10, 10, aim: 200)], randomSeed: seed);
                    bDef.EnemyAttack(0, 0);
                    if (bDef.LastDefenderCoverIndex == 1) sawDefender = true;

                    var wAb = new Wild3World(16);
                    wAb.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { AttBlockerRank = 2, Luck = Wild3Luck.Best });
                    var bAb = new Wild3Battle(0, wAb, [new Wild3Enemy("Gob", 500, 50, 10, 10, 10, aim: 200)], randomSeed: seed);
                    if (bAb.EnemyAttack(0, 0) == 0 && bAb.LastAttackBlocked) sawAttBlock = true;

                    var wRs = new Wild3World(16);
                    wRs.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { Hp = 1, ResurrectionRank = 4, Luck = Wild3Luck.Best });
                    wRs.Party.Add(new Wild3PartyMember("Clive", 10, 500, 40, 20, 20) { Hp = 500 });
                    var bRs = new Wild3Battle(0, wRs, [new Wild3Enemy("Boss", 500, 200, 10, 10, 10, aim: 200)], randomSeed: seed);
                    wRs.Party[0].Fp = 60;
                    bRs.EnemyAttack(0, 0);
                    if (bRs.LastAttackResurrected && wRs.Party[0].Hp == 300 && wRs.Party[0].Fp == 0) sawResurrect = true;
                }
                if (!sawDefender || !sawAttBlock || !sawResurrect)
                    throw new InvalidOperationException($"Wave 13 live triggers failed: defender={sawDefender}, attBlock={sawAttBlock}, resurrect={sawResurrect}.");
                // SaveVersion 20 round-trip preserves all 7 Wave 13 PS ranks.
                var wS20 = new Wild3World(16);
                wS20.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20)
                {
                    AttBlockerRank = 2, ResurrectionRank = 4, FpSaveRank = 3, RegenerationRank = 2,
                    RestorationRank = 1, ArcanaBlockerRank = 4, NecronomiconRank = 2
                });
                var wS20L = new Wild3World(16);
                wS20L.LoadFromBytes(wS20.SaveToBytes());
                var pm20 = wS20L.Party[0];
                if (pm20.AttBlockerRank != 2 || pm20.ResurrectionRank != 4 || pm20.FpSaveRank != 3 || pm20.RegenerationRank != 2
                    || pm20.RestorationRank != 1 || pm20.ArcanaBlockerRank != 4 || pm20.NecronomiconRank != 2)
                    throw new InvalidOperationException("SaveVersion 20 round-trip lost Wave 13 Personal Skill ranks.");
            }
            // Wave 14: Retail SOS skills (#31/#32/#34/#35/#37), Guard Charge (#51/#52), and Luck Boost (#54).
            {
                if (Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Worst, 0) != 0
                    || Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Normal, 2) != 4
                    || Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Good, 4) != 4)
                    throw new InvalidOperationException("RetailEffectiveLuckTier (#54, 0x18DF20) must clamp baseLuck + rank to 4.");
                if (Wild3Battle.RetailSosRfx(40, 1) != 60 || Wild3Battle.RetailSosRfx(40, 2) != 80)
                    throw new InvalidOperationException("RetailSosRfx (#34, 0x208188) must compute baseRfx * (rank + 2) / 2.");
                if (Wild3Battle.RetailSosPowerBonus(100, 1) != 25 || Wild3Battle.RetailSosPowerBonus(100, 4) != 100)
                    throw new InvalidOperationException("RetailSosPowerBonus (#37, 0x20D350) must compute (att * rank) / 4.");
                if (Wild3Battle.RetailLifeChargeHeal(1000, 1) != 50 || Wild3Battle.RetailLifeChargeHeal(1000, 4) != 200)
                    throw new InvalidOperationException("RetailLifeChargeHeal (#52, 0x1517A0) must compute (maxHp * 5 * rank) / 100.");
                if (Wild3Battle.RetailCriticalDamage(100, 0, 4) != 300 || Wild3Battle.RetailCriticalDamage(100, 2, 2) != 300)
                    throw new InvalidOperationException("RetailCriticalDamage (#32 SOS Critical, 0x213958) must add +0.25f * sosRank.");
                // Live Guard #51 Force Charge (+25 FP) + #52 Life Charge (+20% MaxHP at rank 4).
                var wChg = new Wild3World(16);
                wChg.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { Hp = 200, ForceChargeRank = 1, LifeChargeRank = 4 });
                var bChg = new Wild3Battle(0, wChg, [new Wild3Enemy("Gob", 500, 10, 10, 10, 10)], randomSeed: 3);
                wChg.Party[0].Fp = 10;
                // SCUS_972.03 0x00151764/0x001517A0: Guard gives 0 base FP + 25 Force Charge = 35 FP; +100 HP Life Charge -> 300 HP.
                bChg.PartyGuard(0);
                if (wChg.Party[0].Fp != 35 || wChg.Party[0].Hp != 300)
                    throw new InvalidOperationException($"Force/Life Charge (0x151764/0x1517A0) expected fp=35 hp=300, got fp={wChg.Party[0].Fp} hp={wChg.Party[0].Hp}.");
                // Live SOS entry triggers: #35 SOS FP Boost (+50 FP at rank 2) + #31 SOS Guard + #34 SOS RFX Boost (2x RFX).
                var wSos = new Wild3World(16);
                wSos.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 20, 20) { Hp = 200, Rfx = 30, SosFpBoostRank = 2, SosGuardRank = 1, SosRfxBoostRank = 2 });
                var bSos = new Wild3Battle(0, wSos, [new Wild3Enemy("Gob", 500, 80, 10, 10, 10, aim: 200)], randomSeed: 3);
                wSos.Party[0].Fp = 10;
                int hitDmg = bSos.EnemyAttack(0, 0); // drops 200 -> <=100 (SOS): +retail hit FP + 50 SOS FP Boost
                int expectedSosFp = 10 + Wild3Battle.RetailDamageTakenFpGain(hitDmg, 400) + 50;
                if (!wSos.Party[0].IsInSos || wSos.Party[0].Fp != expectedSosFp)
                    throw new InvalidOperationException($"SOS FP Boost (#35, 0x219110) mismatch: dmg={hitDmg}, hp={wSos.Party[0].Hp}, fp={wSos.Party[0].Fp}, expected={expectedSosFp}.");
                var orderSos = bSos.GetTurnOrder();
                if (orderSos[0].Reflex != 60)
                    throw new InvalidOperationException($"SOS RFX Boost (#34, 0x208188) rank 2 must double RFX 30->60, got {orderSos[0].Reflex}.");
                // Live SOS Power Boost (#37): rank 4 doubles ATT (and thus damage with DEF=0).
                var wSp0 = new Wild3World(16);
                wSp0.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 20, 20) { Hp = 50, Attack = 100, SosPowerBoostRank = 0 });
                var bSp0 = new Wild3Battle(0, wSp0, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 11);
                wSp0.Party[0].Fp = 0;
                int sp0 = bSp0.PartyAttack(0, 0);
                var wSp4 = new Wild3World(16);
                wSp4.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 20, 20) { Hp = 50, Attack = 100, SosPowerBoostRank = 4 });
                var bSp4 = new Wild3Battle(0, wSp4, [new Wild3Enemy("Dummy", 5000, 10, 0, 10, 10)], randomSeed: 11);
                wSp4.Party[0].Fp = 0;
                int sp4 = bSp4.PartyAttack(0, 0);
                if (sp4 != sp0 * 2)
                    throw new InvalidOperationException($"SOS Power Boost (#37, 0x20D350) rank 4 must double ATT in SOS: r0={sp0}, r4={sp4}.");
                // SaveVersion 21 round-trip preserves all 8 Wave 14 PS ranks.
                var wS21 = new Wild3World(16);
                wS21.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20)
                {
                    SosGuardRank = 1, SosCriticalRank = 3, SosRfxBoostRank = 2, SosFpBoostRank = 4,
                    SosPowerBoostRank = 4, ForceChargeRank = 1, LifeChargeRank = 3, LuckBoostRank = 2
                });
                var wS21L = new Wild3World(16);
                wS21L.LoadFromBytes(wS21.SaveToBytes());
                var pm21 = wS21L.Party[0];
                if (pm21.SosGuardRank != 1 || pm21.SosCriticalRank != 3 || pm21.SosRfxBoostRank != 2 || pm21.SosFpBoostRank != 4
                    || pm21.SosPowerBoostRank != 4 || pm21.ForceChargeRank != 1 || pm21.LifeChargeRank != 3 || pm21.LuckBoostRank != 2)
                    throw new InvalidOperationException("SaveVersion 21 round-trip lost Wave 14 Personal Skill ranks.");
            }
            // Wave 15: Status/Elemental Wards (#10/#11/#12/#21), Critical/Weakness (#22/#40), Finest Arts (#26),
            // Auto-Reload (#27), DEF Null (#28), Power Cancel (#30), SOS Support/Invisible (#33/#36), ECN Charge (#43),
            // MTC Recovery (#47), Disarm (#57), and Gun Hero (#59).
            {
                var mW = new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { InoculationRank = 2, FocusRank = 1, TotalWardRank = 2 };
                if (Wild3Battle.RetailStatusSusceptibility(mW, Wild3Status.Poison) != 0
                    || Wild3Battle.RetailStatusSusceptibility(mW, Wild3Status.Confusion) != 25)
                    throw new InvalidOperationException("Status Ward (#10/#11/#12, 0x206350) susceptibility mismatch.");
                var wImm = new Wild3World(16);
                wImm.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20) { TotalWardRank = 4 });
                var bImm = new Wild3Battle(0, wImm, [new Wild3Enemy("Slime", 100, 10, 0, 10, 10)], randomSeed: 3);
                if (bImm.EnemyInflictStatus(0, 0, Wild3Status.Poison) || bImm.EnemyInflictStatus(0, 0, Wild3Status.Confusion))
                    throw new InvalidOperationException("Total Ward rank 4 (#12) must grant 100% status immunity.");
                if (Wild3Battle.RetailElementalWardDamage(400, 0, 1) != 300
                    || Wild3Battle.RetailElementalWardDamage(400, 2, 1) != 100
                    || Wild3Battle.RetailElementalWardDamage(400, 0, 4) != 0)
                    throw new InvalidOperationException("Elemental Ward (#21, 0x2118CC) damage mitigation mismatch.");
                var wEw = new Wild3World(16);
                wEw.Party.Add(new Wild3PartyMember("Gallows", 10, 500, 40, 20, 10) { ElementalWardRank = 4 });
                var bEw = new Wild3Battle(0, wEw, [new Wild3Enemy("Mage", 100, 60, 0, 10, 10)], randomSeed: 5);
                if (bEw.EnemyMagicAttack(0, 0, element: Wild3Element.Fire) != 0 || !bEw.LastAttackBlocked)
                    throw new InvalidOperationException("Elemental Ward rank 4 (#21, 0x202FE0/0x2138E4) must nullify elemental enemy magic damage.");
                if (bEw.EnemyMagicAttack(0, 0, element: Wild3Element.None) <= 0)
                    throw new InvalidOperationException("Elemental Ward rank 4 (#21, 0x203828..0x20386C) must NOT reduce non-elemental magic.");
                if (Wild3Battle.RetailFinestArtsBaseDamage(50, 2, 4) != 4000)
                    throw new InvalidOperationException("Finest Arts (#26, 0x2127B0) base damage formula mismatch.");
                var wFa = new Wild3World(16);
                wFa.Party.Add(new Wild3PartyMember("Jet", 10, 500, 40, 50, 20) { Bullets = 0, FinestArtsRank = 4 });
                var bFa = new Wild3Battle(0, wFa, [new Wild3Enemy("Boss", 9999, 10, 999, 10, 10)], randomSeed: 7);
                wFa.Party[0].Fp = 100;
                int faDmg = bFa.PartyFinestArts(0, 0);
                // SCUS_972.03 0x002127B0..0x002128B4 + 0x00213AEC: base 4000 * (80..119%) * 2 (Force Ability +100% FP) = 6400..9520.
                if (faDmg < 6400 || faDmg > 9598)
                    throw new InvalidOperationException($"Finest Arts rank 4 (#26) out of retail 2x (0x213AEC) 80..119% band of 4000: got {faDmg}.");
                if (Wild3Battle.RetailDefNullThreshold(0, 4) != 0 || Wild3Battle.RetailDefNullThreshold(4, 4) != 9)
                    throw new InvalidOperationException("DEF Null (#28, 0x210500) threshold mismatch.");
                bool sawDefNull = false, sawAutoReload = false;
                for (int seed = 0; seed < 40 && (!sawDefNull || !sawAutoReload); seed++)
                {
                    var wDr = new Wild3World(16);
                    wDr.Party.Add(new Wild3PartyMember("Clive", 10, 500, 40, 30, 20, maxBullets: 2)
                        { Bullets = 1, Luck = Wild3Luck.Best, DefNullRank = 4, AutoReloadRank = 2 });
                    var bDr = new Wild3Battle(0, wDr, [new Wild3Enemy("Shell", 5000, 10, 999, 10, 10)], randomSeed: seed);
                    int hit = bDr.PartyAttack(0, 0);
                    if (bDr.LastAttackDefNull && hit > 0) sawDefNull = true;
                    if (bDr.LastAutoReloadTriggered && wDr.Party[0].Bullets == 2) sawAutoReload = true;
                }
                if (!sawDefNull) throw new InvalidOperationException("DEF Null (#28) did not trigger against 999-DEF enemy.");
                if (!sawAutoReload) throw new InvalidOperationException("Auto-Reload (#27, 0x214974) did not refill ARM on empty magazine.");
                if (Wild3Battle.RetailCancelFpCost(0) != 25 || Wild3Battle.RetailCancelFpCost(1) != 0)
                    throw new InvalidOperationException("Power Cancel (#30) FP cost mismatch.");
                var wPc = new Wild3World(16);
                wPc.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { PowerCancelRank = 1 });
                wPc.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 20, 20) { PowerCancelRank = 0 });
                var bPc = new Wild3Battle(0, wPc, [new Wild3Enemy("Dummy", 200, 10, 0, 10, 10)], randomSeed: 1);
                wPc.Party[0].Fp = 0;
                wPc.Party[1].Fp = 10;
                if (!bPc.PartyCancelCommand(0) || bPc.PartyCancelCommand(1))
                    throw new InvalidOperationException("Power Cancel (#30, 0x156A10) gate mismatch.");
                var wSi = new Wild3World(16);
                wSi.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 0) { Hp = 120, SosSupportRank = 1, SosInvisibleRank = 1 });
                wSi.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 20, 0) { Hp = 400 });
                wSi.EquipMediumSlot(0, 0, 8); // SCUS_972.03 0x001566BC -> 0x0024BD30: Gorg/Grudiev unlocks #26 Shield & #27 Protect for #33 SOS Support
                var bSi = new Wild3Battle(0, wSi, [new Wild3Enemy("Hit", 500, 30, 0, 10, 10)], randomSeed: 2);
                bSi.EnemyAttack(0, 0);
                if (!bSi.IsInvisible(0) || !bSi.LastSosSupportTriggered || !bSi.PartyProtected || !bSi.PartyShielded)
                    throw new InvalidOperationException("SOS Support (#33) / SOS Invisible (#36) did not activate on entering SOS.");
                int cliveHpBefore = wSi.Party[1].Hp;
                int virgHpBefore = wSi.Party[0].Hp;
                bSi.EnemyAttack(0, 0);
                if (wSi.Party[0].Hp != virgHpBefore || wSi.Party[1].Hp >= cliveHpBefore)
                    throw new InvalidOperationException("SOS Invisible (#36) did not redirect single-target enemy attack to visible ally.");
                var wEc = new Wild3World(16) { EncounterGauge = 2 };
                wEc.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 100, 20) { EcnGaugeChargeRank = 1 });
                wEc.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 100, 20) { EcnGaugeChargeRank = 1 });
                if (wEc.RetailPostBattleEcnRecharge() != 3)
                    throw new InvalidOperationException("ECN Gauge Charge (#43) recharge count mismatch.");
                var bEc = new Wild3Battle(0, wEc, [new Wild3Enemy("Tiny", 1, 1, 0, 1, 1)], randomSeed: 1);
                bEc.PartyAttack(0, 0);
                if (wEc.EncounterGauge != 5)
                    throw new InvalidOperationException($"ECN Gauge Charge (#43, 0x117084) post-battle ECN expected 5, got {wEc.EncounterGauge}.");
                if (Wild3World.RetailMtcRecoveryThreshold(1) != 40000 || Wild3World.RetailMtcRecoveryThreshold(2) != 35000
                    || Wild3World.RetailMtcRecoveryThreshold(3) != 30000 || Wild3World.RetailMtcRecoveryThreshold(4) != 25000)
                    throw new InvalidOperationException("MTC Recovery (#47) retail step thresholds mismatch.");
                var wMtc = new Wild3World(16);
                wMtc.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 20, 20, maxBullets: 4) { Mtc = 1, MaxMtc = 3, MtcRecoveryRank = 4 });
                if (wMtc.AdvanceMtcRecoverySteps(24999) != 0 || wMtc.Party[0].Mtc != 1)
                    throw new InvalidOperationException("MTC Recovery (#47) triggered prematurely below 25000 steps.");
                if (wMtc.AdvanceMtcRecoverySteps(1) != 1 || wMtc.Party[0].Mtc != 2 || wMtc.Party[0].MtcStepAccumulator != 0)
                    throw new InvalidOperationException("MTC Recovery (#47) did not restore +1 MTC at 25000 steps.");
                var wDis = new Wild3World(16);
                wDis.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 20, 20) { Luck = Wild3Luck.Best, DisarmRank = 3 });
                var disRng = new Random(42);
                for (int k = 0; k < 32; k++)
                    if (!wDis.TryDisarmChestTrap(0, disRng))
                        throw new InvalidOperationException("Disarm (#57, 0x232874) must be 100% when luckTier + rank >= 7.");
                var wGh = new Wild3World(16);
                wGh.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 40, 20, 20)
                {
                    InoculationRank = 1, FocusRank = 2, TotalWardRank = 3, ElementalWardRank = 4,
                    CriticalHitRank = 1, FinestArtsRank = 2, AutoReloadRank = 1, DefNullRank = 3,
                    PowerCancelRank = 1, SosSupportRank = 1, SosInvisibleRank = 1, WeaknessRank = 2,
                    EcnGaugeChargeRank = 1, MtcRecoveryRank = 3, DisarmRank = 4, GunHeroRank = 1,
                    MtcStepAccumulator = 12345
                });
                var ghRecs = new Wild3PersonalSkillRecord[60];
                ghRecs[40] = new Wild3PersonalSkillRecord(2, 4, 75, 0);
                if (wGh.GetEffectivePersonalSkillRank(0, Wild3PersonalSkill.Weakness, ghRecs) != 4)
                    throw new InvalidOperationException("Gun Hero (#59, 0x18ED98) did not maximize learned Weakness PS to retail MaxRank 4.");
                var wGhL = new Wild3World(16);
                wGhL.LoadFromBytes(wGh.SaveToBytes());
                var pm22 = wGhL.Party[0];
                if (pm22.InoculationRank != 1 || pm22.FocusRank != 2 || pm22.TotalWardRank != 3 || pm22.ElementalWardRank != 4
                    || pm22.CriticalHitRank != 1 || pm22.FinestArtsRank != 2 || pm22.AutoReloadRank != 1 || pm22.DefNullRank != 3
                    || pm22.PowerCancelRank != 1 || pm22.SosSupportRank != 1 || pm22.SosInvisibleRank != 1 || pm22.WeaknessRank != 2
                    || pm22.EcnGaugeChargeRank != 1 || pm22.MtcRecoveryRank != 3 || pm22.DisarmRank != 4 || pm22.GunHeroRank != 1
                    || pm22.MtcStepAccumulator != 12345)
                    throw new InvalidOperationException("SaveVersion 22 round-trip lost Wave 15 Personal Skill fields.");
            }
            // Wave 16: Retail two-stage Rare Drop (+0x2E/+0x30) + Normal Drop (+0x0C/+0x0E) & Lucky Shot weighted roll (0x1FF3E0..0x1FF834).
            {
                // 100% Rare Drop takes priority over Normal Drop and skips Stage 2 (at most 1 drop per defeated monster).
                var wRd = new Wild3World(16);
                wRd.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 200, 20));
                var eRare = new Wild3Enemy("RareTester", 1, 1, 0, 10, 10, dropItemId: 0, dropRate: 100, rareDropItemId: 53, rareDropRate: 100);
                var bRd = new Wild3Battle(0, wRd, [eRare], randomSeed: 3);
                bRd.PartyAttack(0, 0);
                if (bRd.DroppedItems.Count != 1 || bRd.DroppedItems[0] != 53 || wRd.GetItemCount(53) != 1 || wRd.GetItemCount(0) != 0)
                    throw new InvalidOperationException($"Rare Drop Stage 1 (+0x2E/+0x30, 0x1FF430) mismatch: count={bRd.DroppedItems.Count}, item={(bRd.DroppedItems.Count > 0 ? bRd.DroppedItems[0] : -1)}.");
                // When RareDropRate is 0, Stage 2 awards Normal Drop (+0x0C/+0x0E).
                var wNd = new Wild3World(16);
                wNd.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 200, 20));
                var eNorm = new Wild3Enemy("NormTester", 1, 1, 0, 10, 10, dropItemId: 6, dropRate: 100, rareDropItemId: 53, rareDropRate: 0);
                var bNd = new Wild3Battle(0, wNd, [eNorm], randomSeed: 3);
                bNd.PartyAttack(0, 0);
                if (bNd.DroppedItems.Count != 1 || bNd.DroppedItems[0] != 6)
                    throw new InvalidOperationException("Normal Drop Stage 2 (+0x0C/+0x0E) failed when RareDropRate=0.");
                // Retail FP gain on damage (clamp(dmg*10/maxHp, 1, 9), 0x214B9C..0x214CD0) & Mini Carrot (+25 FP, 0x20EDF4).
                if (Wild3Battle.RetailDamageTakenFpGain(0, 500) != 0
                    || Wild3Battle.RetailDamageTakenFpGain(1, 500) != 1
                    || Wild3Battle.RetailDamageTakenFpGain(250, 500) != 5
                    || Wild3Battle.RetailDamageTakenFpGain(499, 500) != 9)
                    throw new InvalidOperationException("RetailDamageTakenFpGain (0x214B9C) mismatch.");
                var wMc = new Wild3World(16);
                wMc.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { FpAdvanceRank = 2 });
                wMc.SetItemCount(Wild3ItemIds.MiniCarrot, 1);
                var bMc = new Wild3Battle(0, wMc, [new Wild3Enemy("Dummy", 200, 10, 0, 10, 10)], randomSeed: 1);
                wMc.Party[0].Fp = 10;
                if (!bMc.PartyUseCarrot(0, Wild3ItemIds.MiniCarrot) || wMc.Party[0].Fp != 37)
                    throw new InvalidOperationException($"Mini Carrot (+25 FP + #38 FP Plus rank 2 = +27, 0x20EDF4) expected 37 FP, got {wMc.Party[0].Fp}.");
            }
            // Wave 17: Retail SOS < 20% threshold (0x2187D4/0x21909C), #31 SOS Guard re-trigger, Poison/Disease tick (0x2055E0..0x2056D0), and Chest Trap damage (0x231AD8).
            {
                var mSosEdge = new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { Hp = 80 };
                if (mSosEdge.IsInSos)
                    throw new InvalidOperationException("SOS threshold (0x21909C) is strictly < 20% MaxHP (80/400 must not be SOS).");
                mSosEdge.Hp = 79;
                if (!mSosEdge.IsInSos)
                    throw new InvalidOperationException("SOS threshold (0x21909C) must be active at 79/400 (< 20% MaxHP).");
                if (Wild3Battle.RetailEndOfRoundHazardDamage(400, hasPoison: false, contaminatedCrust: false, burningAfro: true) != 21
                    || Wild3Battle.RetailEndOfRoundHazardDamage(400, hasPoison: false, contaminatedCrust: true, burningAfro: false) != 41
                    || Wild3Battle.RetailEndOfRoundHazardDamage(400, hasPoison: true, contaminatedCrust: true, burningAfro: true) != 81
                    || Wild3Battle.RetailPoisonTickDamage(400, hasDisease: false) != 81
                    || Wild3Battle.RetailPoisonTickDamage(400, hasDisease: true) != 81)
                    throw new InvalidOperationException("RetailEndOfRoundHazardDamage / RetailPoisonTickDamage (0x002055D0..0x002056CC) mismatch.");
                var wPd = new Wild3World(16);
                wPd.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 20, 20) { Hp = 300, Status = Wild3Status.Poison | Wild3Status.Disease });
                var bPd = new Wild3Battle(0, wPd, [new Wild3Enemy("Viper", 500, 10, 0, 10, 10)], randomSeed: 1);
                if (bPd.ApplyEndOfTurnStatus(0) != 81 || wPd.Party[0].Hp != 219)
                    throw new InvalidOperationException("Poison + Disease synergy (0x205690) must tick MaxHP/5 + 1 = 81.");
                var wTrap = new Wild3World(16);
                wTrap.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 20, 20) { Hp = 101 });
                if (wTrap.ApplyChestTrapDamage(0) != 50 || wTrap.Party[0].Hp != 51)
                    throw new InvalidOperationException("RetailChestTrapDamage (0x231AD8) must deal (hp - 1) / 2.");
            }
            // Wave 18: retail Revive Fruit (25% MaxHP, 0x210F78), Revive Arcana (1 HP / 8 FP, 0x210628), Ambrosia KO revive (0x21128C), Grav (0x210780), Shop sellability/price (0x298BA0), and full RespecPersonalSkills.
            {
                if (Wild3Battle.RetailReviveFruitHp(400) != 100 || Wild3Battle.RetailReviveFruitHp(3) != 1)
                    throw new InvalidOperationException("RetailReviveFruitHp mismatch.");
                if (Wild3Battle.RetailGravDamage(1000, 100) != 500 || Wild3Battle.RetailGravDamage(1000, 10) != 200)
                    throw new InvalidOperationException("RetailGravDamage mismatch.");
                var w18 = new Wild3World(32);
                w18.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 0, 30, 15) { Magic = 15, Fp = 50 });
                w18.Party.Add(new Wild3PartyMember("Jet", 10, 400, 0, 30, 15) { Hp = 0, Status = Wild3Status.Fallen });
                var b18 = new Wild3Battle(0, w18, [new Wild3Enemy("Golem", 1000, 20, 10, 50, 50)], randomSeed: 18);
                w18.Party[0].Fp = 50;
                if (!b18.PartyReviveArcana(0, 1) || w18.Party[1].Hp != 1 || w18.Party[0].Fp != 42)
                    throw new InvalidOperationException($"Revive Arcana retail parity mismatch: hp={w18.Party[1].Hp}, fp={w18.Party[0].Fp}.");
                w18.Party[1].Hp = 0; w18.Party[1].Status = Wild3Status.Fallen;
                w18.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                int amb = b18.PartyUseItem(Wild3ItemIds.Ambrosia, 1);
                if (amb != 400 || w18.Party[1].Hp != 400 || w18.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException($"Ambrosia KO revive parity mismatch: healed={amb}, hp1={w18.Party[1].Hp}.");
                int grav = b18.PartyGravity(0, 0); // min(1000/2=500, 15*20=300) = 300, costs 16 FP
                if (grav != 300 || w18.Party[0].Fp != 26)
                    throw new InvalidOperationException($"Grav Arcana retail parity mismatch: dmg={grav}, fp={w18.Party[0].Fp}.");
                var mockItems = new Wild3ItemRecord[256];
                mockItems[Wild3ItemIds.MegaBerry] = new Wild3ItemRecord(0, 0, 0, 1200, 0, 0);
                mockItems[Wild3ItemIds.WarpStar] = new Wild3ItemRecord(0, 0, 0, 100, 0, 0);
                mockItems[Wild3ItemIds.DragonFossil] = new Wild3ItemRecord(0, 0, 0, 100, 0, 0);
                mockItems[Wild3ItemIds.Duplicator] = new Wild3ItemRecord(0, 0, 0, 0, 0, 0);
                if (Wild3Shop.RetailSellPrice(Wild3ItemIds.MegaBerry, mockItems) != 600 ||
                    Wild3Shop.IsRetailSellable(Wild3ItemIds.WarpStar, mockItems) ||
                    Wild3Shop.IsRetailSellable(Wild3ItemIds.DragonFossil, mockItems) ||
                    Wild3Shop.IsRetailSellable(Wild3ItemIds.Duplicator, mockItems))
                    throw new InvalidOperationException("Wild3Shop retail sellability/price mismatch.");
                w18.SetItemCount(Wild3ItemIds.MegaBerry, 2);
                w18.SetItemCount(Wild3ItemIds.WarpStar, 1);
                var sh18 = Wild3Shop.CreateDefaultTownShop();
                if (sh18.Sell(w18, Wild3ItemIds.WarpStar, 1, mockItems) != 0 || w18.GetItemCount(Wild3ItemIds.WarpStar) != 1)
                    throw new InvalidOperationException("Wild3Shop.Sell must reject unsellable Warp Star.");
                if (sh18.Sell(w18, Wild3ItemIds.MegaBerry, 2, mockItems) != 1200)
                    throw new InvalidOperationException("Wild3Shop.Sell did not use retail ItemRecords Price/2.");
                w18.Party[0].PsPoints = 0;
                w18.Party[0].InoculationRank = 2;
                w18.Party[0].ElementalWardRank = 3;
                w18.Party[0].FinestArtsRank = 1;
                w18.Party[0].MtcRecoveryRank = 4;
                w18.Party[0].MtcStepAccumulator = 12345;
                w18.Party[0].GunHeroRank = 1;
                int respec = w18.RespecPersonalSkills(0);
                if (respec != 11 || w18.Party[0].PsPoints != 11 || w18.Party[0].MtcRecoveryRank != 0 || w18.Party[0].MtcStepAccumulator != 0 || w18.Party[0].GunHeroRank != 0)
                    throw new InvalidOperationException($"RespecPersonalSkills Wave 15 refund mismatch: respec={respec}, ps={w18.Party[0].PsPoints}.");
            }
            // Wave 19: retail Sacred Blood (#18, 0x210A94), Merciless Queen (#14, 0x210980), Elemental Gem (0x2113E0), Magnarize (0x210824), and 0x00468950 Arcana FP costs.
            {
                if (Wild3Battle.RetailMagnarizePower(1) != 2 || Wild3Battle.RetailMagnarizePower(50) != 4 || Wild3Battle.RetailMagnarizePower(99) != 5)
                    throw new InvalidOperationException("RetailMagnarizePower (0x210824) mismatch.");
                if (Wild3Battle.RetailElementalGemDamage(40, 25) != 55 || Wild3Battle.RetailElementalGemDamage(10, 50) != 0)
                    throw new InvalidOperationException("RetailElementalGemDamage (0x2113E0) mismatch.");
                if (Wild3Battle.RetailMercilessQueenDamage(1000, 60, 50) != 600 || Wild3Battle.RetailMercilessQueenDamage(10000, 100, 50) != 2500)
                    throw new InvalidOperationException("RetailMercilessQueenDamage (0x210980) mismatch.");
                if (Wild3Battle.RetailSacredBloodHeal(400, 50, false, 30) != 201 ||
                    Wild3Battle.RetailSacredBloodHeal(400, 50, true, 30) != 0 ||
                    Wild3Battle.RetailSacredBloodHeal(400, 80, true, 30, 8, 100) != 241 ||
                    Wild3Battle.RetailSacredBloodHeal(400, 100, true, 30) != 401)
                    throw new InvalidOperationException("RetailSacredBloodHeal (0x210A94) mismatch.");
                // Live Sacred Blood (#18, Raftina = medium 3) & Merciless Queen (#14, Lolithia = medium 7)
                var w19 = new Wild3World(32);
                w19.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 30, 15) { Magic = 30, Hp = 100 });
                w19.Party[0].Mtc = 3;
                w19.Party[0].MaxMtc = 3;
                w19.Party.Add(new Wild3PartyMember("Jet", 20, 400, 0, 30, 15) { Hp = 0, Status = Wild3Status.Fallen });
                w19.EquipMediumSlot(0, 0, 3); // Raftina -> #18 Sacred Blood
                w19.EquipMediumSlot(0, 1, 7); // Lolithia -> #14 Merciless Queen
                var e19 = new Wild3Enemy("Golem", 2000, 10, 10, 10, 10, magicDefense: 20, weakElement: Wild3Element.Fire);
                var b19 = new Wild3Battle(0, w19, [e19], randomSeed: 19);
                w19.Party[0].Fp = 50;
                int sb50 = b19.PartySummonGuardian(0, 0); // living heals 201 (100->301), fallen stays KO (<75 FP)
                if (!b19.LastSummonHealedParty || sb50 != 201 || w19.Party[0].Hp != 301 || w19.Party[1].Hp != 0 || e19.Hp != 2000)
                    throw new InvalidOperationException($"Sacred Blood 50 FP mismatch: healed={sb50}, hp0={w19.Party[0].Hp}, hp1={w19.Party[1].Hp}.");
                w19.Party[0].Fp = 100;
                int sb100 = b19.PartySummonGuardian(0, 0); // revives Jet to full 400 + tops Virginia 301->400 = 499
                if (!b19.LastSummonHealedParty || sb100 != 499 || w19.Party[0].Hp != 400 || w19.Party[1].Hp != 400 || w19.Party[1].Status != Wild3Status.None)
                    throw new InvalidOperationException($"Sacred Blood 100 FP revive mismatch: healed={sb100}, hp1={w19.Party[1].Hp}.");
                w19.Party[0].Fp = 50;
                int mq = b19.PartySummonGuardian(0, 1); // Lolithia: min(2000*50/100=1000, effMag*50) = 1000
                if (b19.LastSummonHealedParty || mq != 1000 || e19.Hp != 1000)
                    throw new InvalidOperationException($"Merciless Queen 50 FP mismatch: dmg={mq}, enemyHp={e19.Hp}.");
                // Elemental Gem (Fire Gem #100 against Fire-weak target: (effMag*2 - 20) * 3)
                w19.SetItemCount(100, 1);
                int effMag19 = 30 + Wild3World.TotalMediumBonus(w19.Party[0]).Mag;
                int gemDmg = b19.PartyUseElementalGem(0, 100, 0);
                int expectedGem = Math.Max(0, effMag19 * 2 - 20) * 3;
                if (gemDmg != expectedGem || w19.GetItemCount(100) != 0)
                    throw new InvalidOperationException($"Elemental Gem (0x2113E0) mismatch: got={gemDmg}, expected={expectedGem}.");
                // Retail 0x00468950 Arcana FP costs in ResolveMediumArcana (exact 12x4 = 48 retail roster)
                if (Wild3Catalog.ResolveMediumArcana(0)[0].FpCost != 10 || // Pressure
                    Wild3Catalog.ResolveMediumArcana(0)[2].FpCost != 12 || // Heal
                    Wild3Catalog.ResolveMediumArcana(1)[2].FpCost != 6 ||  // Fragile
                    Wild3Catalog.ResolveMediumArcana(1)[3].FpCost != 8 ||  // Revive
                    Wild3Catalog.ResolveMediumArcana(10)[2].FpCost != 36)  // Reflect (Flash/Bamulvris)
                    throw new InvalidOperationException("ResolveMediumArcana retail 0x00468950 FP costs mismatch.");
            }
            // Wave 20: retail Horseback 1.25x DEF/RFX (0x207B44), Turbulence 2x EVA (0x207CF4), Valiant buff +missingHP (0x20D38C), #37 SOS Power Boost on magic/summon (0x20D320), and LUCK Up/Down (0x207DC4/0x2080F4).
            {
                if (Wild3Battle.RetailHorsebackStat(100) != 125 || Wild3Battle.RetailHorsebackStat(41) != 51)
                    throw new InvalidOperationException("RetailHorsebackStat (0x207B44) mismatch.");
                if (Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Normal, 0, +1) != 3 ||
                    Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Normal, 0, -1) != 1 ||
                    Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Worst, 0, -1) != 0 ||
                    Wild3Battle.RetailEffectiveLuckTier(Wild3Luck.Best, 0, +1) != 4)
                    throw new InvalidOperationException("RetailEffectiveLuckTier buff delta (0x207DC4/0x2080F4) mismatch.");
                if (Wild3Battle.RetailAdditiveDamageBonus(100, isHyper: true, sosPowerRank: 2, isInSos: true, valiantMissingHp: 350) != 600)
                    throw new InvalidOperationException("RetailAdditiveDamageBonus (0x20D2C8..0x20D3B8) mismatch.");
                var wVal0 = new Wild3World(16);
                wVal0.Party.Add(new Wild3PartyMember("Clive", 10, 500, 0, 40, 20) { Hp = 200 });
                var bVal0 = new Wild3Battle(0, wVal0, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10)], randomSeed: 20);
                wVal0.Party[0].Fp = 6;
                int dNoVal = bVal0.PartyAttack(0, 0);
                var wVal1 = new Wild3World(16);
                wVal1.Party.Add(new Wild3PartyMember("Clive", 10, 500, 0, 40, 20) { Hp = 200 });
                var bVal1 = new Wild3Battle(0, wVal1, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10)], randomSeed: 20);
                wVal1.Party[0].Fp = 30;
                if (!bVal1.PartyValiantBuffArcana(0, 0) || wVal1.Party[0].Fp != 6)
                    throw new InvalidOperationException("PartyValiantBuffArcana (#48, 24 FP) failed.");
                int dWithVal = bVal1.PartyAttack(0, 0);
                if (dWithVal != dNoVal + 300)
                    throw new InvalidOperationException($"Valiant buff (0x20D38C) must add +300 missing HP: base={dNoVal}, valiant={dWithVal}.");
                var wSm0 = new Wild3World(16);
                wSm0.Party.Add(new Wild3PartyMember("Gallows", 10, 400, 0, 20, 20) { Hp = 50, Magic = 60, SosPowerBoostRank = 0 });
                var bSm0 = new Wild3Battle(0, wSm0, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10, magicDefense: 10)], randomSeed: 21);
                wSm0.Party[0].Fp = 0;
                int mNoSos = bSm0.PartyArcana(0, 0, 0);
                var wSm4 = new Wild3World(16);
                wSm4.Party.Add(new Wild3PartyMember("Gallows", 10, 400, 0, 20, 20) { Hp = 50, Magic = 60, SosPowerBoostRank = 4 });
                var bSm4 = new Wild3Battle(0, wSm4, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10, magicDefense: 10)], randomSeed: 21);
                wSm4.Party[0].Fp = 0;
                int mWithSos = bSm4.PartyArcana(0, 0, 0);
                if (mWithSos != mNoSos)
                    throw new InvalidOperationException($"#37 SOS Power Boost (0x00213C3C: bnez $21) is physical-only in live combat; magic must stay {mNoSos}, got {mWithSos}.");
                var wTurb = new Wild3World(16);
                wTurb.Party.Add(new Wild3PartyMember("Jet", 10, 400, 0, 20, 20) { Eva = 500 });
                var bTurb = new Wild3Battle(0, wTurb, [new Wild3Enemy("Gob", 100, 30, 10, 10, 10, aim: 0)], randomSeed: 22);
                wTurb.Party[0].Fp = 20;
                if (!bTurb.PartyTurbulenceArcana(0, 0) || wTurb.Party[0].Fp != 8)
                    throw new InvalidOperationException("PartyTurbulenceArcana (#39, 12 FP) failed.");
                int tDmg = bTurb.EnemyAttack(0, 0);
                if (tDmg != 0 || !bTurb.LastAttackEvaded)
                    throw new InvalidOperationException($"Turbulence 2x EVA (0x207CF4) must evade hit: dmg={tDmg}, evaded={bTurb.LastAttackEvaded}.");
                var wHb = new Wild3World(16);
                wHb.UnlockTransport(Wild3Transport.Horse);
                wHb.SetTransport(Wild3Transport.Horse);
                wHb.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 0, 20, 20) { Rfx = 45 });
                var bHb = new Wild3Battle(0, wHb, [new Wild3Enemy("Bandit", 100, 10, 10, 10, 10, reflex: 10)]);
                int hbRfx = bHb.GetTurnOrder()[0].Reflex;
                if (hbRfx != Wild3Battle.RetailHorsebackStat(45 + 15))
                    throw new InvalidOperationException($"Horseback 1.25x RFX (0x207B98) expected {Wild3Battle.RetailHorsebackStat(60)}, got {hbRfx}.");
            }
            // Wave 21: Retail Event VM 0x22 (leader/Inn cost), 0x26 (item held/give/take + ACC return), 0x21 clamp ACC, 0x14 (-1/-2 actor flags & 8192 flags).
            {
                var wEv = new Wild3World(Wild3World.RetailFlagCount);
                wEv.Party.Add(new Wild3PartyMember("Jet", 4, 100, 0, 20, 10) { Drifter = 1 });
                wEv.Party.Add(new Wild3PartyMember("Clive", 6, 150, 0, 25, 15) { Drifter = 2 });
                wEv.ActiveLeaderIndex = 0; // Jet (Drifter=1)
                if (wEv.ActiveLeaderDrifterId != 1)
                    throw new InvalidOperationException($"ActiveLeaderDrifterId expected 1 (Jet), got {wEv.ActiveLeaderDrifterId}.");
                if (wEv.RetailInnCost() != 50) // (4*5) + (6*5) = 50
                    throw new InvalidOperationException($"RetailInnCost expected 50, got {wEv.RetailInnCost()}.");
                wEv.SetItemCount(154, 1); // 0x9A 50% discount item (0x18CF00)
                if (wEv.RetailInnCost() != 25) // (20/2) + (30/2) = 25
                    throw new InvalidOperationException($"Discounted RetailInnCost expected 25, got {wEv.RetailInnCost()}.");

                var vm21 = new Wild3EventVm(wEv);
                var flagHost = new FlagMapHost();
                var m21 = vm21.Create(flagHost, 32, 256);
                vm21.SetCurrentEventFlags(4183, 1077);
                // V[0]=0x22(0); V[1]=0x22(1); 0x26(-1)=32 (+1 item 32); V[2]=ACC; V[3]=0x26(32); 0x26(-2)=32 (-1 item 32); V[4]=ACC; V[5]=0x26(32);
                // 0x14(-1)=1; 0x14(-2)=1; V[6]=0x14(-1); V[7]=0x14(-2); 0x21=10000000; V[8]=ACC; RET
                byte[] code21 =
                [
                    0x08, 0x22, 0x10, 0x00, 0x00, 0x13, 0x10, 0x00, 0x00,
                    0x08, 0x22, 0x10, 0x01, 0x00, 0x13, 0x10, 0x01, 0x00,
                    0x08, 0x10, 0x20, 0x00, 0x26, 0x10, 0xFF, 0xFF,
                    0x08, 0x11, 0x13, 0x10, 0x02, 0x00,
                    0x08, 0x26, 0x10, 0x20, 0x00, 0x13, 0x10, 0x03, 0x00,
                    0x08, 0x10, 0x20, 0x00, 0x26, 0x10, 0xFE, 0xFF,
                    0x08, 0x11, 0x13, 0x10, 0x04, 0x00,
                    0x08, 0x26, 0x10, 0x20, 0x00, 0x13, 0x10, 0x05, 0x00,
                    0x08, 0x10, 0x01, 0x00, 0x14, 0x10, 0xFF, 0xFF,
                    0x08, 0x10, 0x01, 0x00, 0x14, 0x10, 0xFE, 0xFF,
                    0x08, 0x14, 0x10, 0xFF, 0xFF, 0x13, 0x10, 0x06, 0x00,
                    0x08, 0x14, 0x10, 0xFE, 0xFF, 0x13, 0x10, 0x07, 0x00,
                    0x08, 0x15, 0x80, 0x96, 0x98, 0x21,
                    0x08, 0x11, 0x13, 0x10, 0x08, 0x00,
                    0x00,
                ];
                m21.Start(new ScriptProgram(Wild3EventVm.Name, "wave21", Wild3EventImage.AddressBase, code21, [0], 0), 0);
                m21.Run();
                if (m21.Variables[0] != 1 || m21.Variables[1] != 25)
                    throw new InvalidOperationException($"EventVM 0x22(0/1) expected (1, 25), got ({m21.Variables[0]}, {m21.Variables[1]}).");
                if (m21.Variables[2] != 0 || m21.Variables[3] != 1 || m21.Variables[4] != 0 || m21.Variables[5] != 0 || wEv.GetItemCount(32) != 0)
                    throw new InvalidOperationException($"EventVM 0x26 give/check/take mismatch: V2={m21.Variables[2]} V3={m21.Variables[3]} V4={m21.Variables[4]} V5={m21.Variables[5]} cnt={wEv.GetItemCount(32)}.");
                if (m21.Variables[6] != 1 || m21.Variables[7] != 1 || flagHost.GetGameValue(4183) != 1 || flagHost.GetGameValue(1077) != 1)
                    throw new InvalidOperationException($"EventVM 0x14(-1/-2) actor flag resolution failed: f4183={flagHost.GetGameValue(4183)}, f1077={flagHost.GetGameValue(1077)}.");
                if (wEv.Gella != Wild3EventVm.MaxGella || m21.Variables[8] != 1)
                    throw new InvalidOperationException($"EventVM 0x21 Gella cap ACC expected (9999999, 1), got ({wEv.Gella}, {m21.Variables[8]}).");

                // 0x26(-1) at 99 cap returns -1 in ACC (0x172144..0x1721A8)
                wEv.SetItemCount(32, 99);
                byte[] codeCap = [0x08, 0x10, 0x20, 0x00, 0x26, 0x10, 0xFF, 0xFF, 0x00];
                m21.Start(new ScriptProgram(Wild3EventVm.Name, "wave21_cap", Wild3EventImage.AddressBase, codeCap, [0], 0), 0);
                m21.Run();
                if (vm21.Accumulator != -1 || wEv.GetItemCount(32) != 99)
                    throw new InvalidOperationException($"EventVM 0x26(-1) at 99-cap expected ACC=-1, got {vm21.Accumulator}.");

                // Save/load round-trip with 8192 retail flags including story flag 4183
                wEv[4183] = 1;
                var wEvLoaded = new Wild3World(Wild3World.RetailFlagCount);
                wEvLoaded.LoadFromBytes(wEv.SaveToBytes());
                if (wEvLoaded[4183] != 1)
                    throw new InvalidOperationException("8192-flag save round-trip did not preserve story flag 4183.");
            }
            // Wave 22: Retail FP damage reduction (0x21327C), #28 DEF Null on magic, Attachment (0x213360), Arc Impulse (0x209C20), Dark Luceid (0x209460), Exploder (0x212180), & queued Arcana FP costs.
            {
                if (Wild3Battle.RetailFpDamageReduction(200, 0) != 200
                    || Wild3Battle.RetailFpDamageReduction(200, 50) != 133
                    || Wild3Battle.RetailFpDamageReduction(200, 100) != 100)
                    throw new InvalidOperationException("RetailFpDamageReduction (0x21327C) mismatch at 0/50/100 FP.");

                // EnemyAttack deals half damage at 100 FP compared to 0 FP with same seed
                var wFp0 = new Wild3World(64);
                wFp0.Party.Add(new Wild3PartyMember("Virginia", 10, 1000, 0, 20, 10));
                var bFp0 = new Wild3Battle(0, wFp0, [new Wild3Enemy("Ogre", 500, 100, 10, 10, 10)], randomSeed: 7);
                wFp0.Party[0].Fp = 0;
                int dmgFp0 = bFp0.EnemyAttack(0, 0);

                var wFp100 = new Wild3World(64);
                wFp100.Party.Add(new Wild3PartyMember("Virginia", 10, 1000, 0, 20, 10));
                var bFp100 = new Wild3Battle(0, wFp100, [new Wild3Enemy("Ogre", 500, 100, 10, 10, 10)], randomSeed: 7);
                wFp100.Party[0].Fp = 100;
                int dmgFp100 = bFp100.EnemyAttack(0, 0);
                if (dmgFp0 <= 0 || dmgFp100 != dmgFp0 / 2)
                    throw new InvalidOperationException($"EnemyAttack FP damage reduction expected {dmgFp0 / 2} at 100 FP vs {dmgFp0} at 0 FP, got {dmgFp100}.");

                // Arc Impulse (Action #65, 32 FP): 4 living allies -> power 12
                if (Wild3Battle.RetailArcImpulseDamage(50, 100, 4, 100, false) != 375
                    || Wild3Battle.RetailArcImpulseDamage(50, 100, 4, 100, true) != 450)
                    throw new InvalidOperationException("RetailArcImpulseDamage (0x209C20) mismatch.");

                // Dark Luceid (Action #71, 32 FP, SCUS_972.03 0x002094AC..0x002095E4): Active100(+3)/Active50(+3)/Null(+2)/Absorb(+1)/Resist(+1)/Weak(-1)
                var dlAff = new Wild3ElementAffinities(
                    Fire: Wild3Affinity.Active50,
                    Water: Wild3Affinity.Null,
                    Wind: Wild3Affinity.Weak);
                var dlEnemy = new Wild3Enemy("Wraith", 2000, 20, 10, 10, 10, magicDefense: 40, affinities: dlAff);
                if (Wild3Battle.RetailDarkLuceidScore(dlEnemy) != 4
                    || Wild3Battle.RetailDarkLuceidDamage(50, 40, 4, 100) != 120)
                    throw new InvalidOperationException($"RetailDarkLuceid (0x209460) mismatch: score={Wild3Battle.RetailDarkLuceidScore(dlEnemy)}.");

                var w22 = new Wild3World(64);
                w22.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 0, 60, 20) { Magic = 50, Fp = 100, Bullets = 5 });
                w22.Party.Add(new Wild3PartyMember("Jet", 20, 400, 0, 50, 20) { Fp = 100 });
                var b22 = new Wild3Battle(0, w22, [new Wild3Enemy("Golem", 5000, 20, 10, 10, 10, magicDefense: 20, weakElement: Wild3Element.Fire)], randomSeed: 3);
                w22.Party[0].Fp = 100;
                if (!b22.PartyAttachmentArcana(0, 0, Wild3Element.Fire) || b22.GetAttachedElement(0) != Wild3Element.Fire || w22.Party[0].Fp != 76)
                    throw new InvalidOperationException("PartyAttachmentArcana (Action #66, 24 FP) failed.");
                int attDmg = b22.PartyAttack(0, 0);
                if (attDmg <= 0 || b22.LastElementalAffinity != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Attached Fire ARM shot expected Weak affinity, got {b22.LastElementalAffinity}.");
                w22.Party[0].Fp = 100;
                int aiDmg = b22.PartyArcImpulse(0, 0);
                if (aiDmg <= 0 || w22.Party[0].Fp != 68)
                    throw new InvalidOperationException($"PartyArcImpulse expected >0 dmg and 68 FP remaining, got dmg={aiDmg} fp={w22.Party[0].Fp}.");
                w22.Party[1].Fp = 100;
                if (!b22.PartyExploder(1, 0) || !b22.Enemies[0].ExploderArmed || w22.Party[1].Hp != 400 || w22.Party[1].Fp != 36)
                    throw new InvalidOperationException($"PartyExploder (Action #68, 0x20E3A0) expected target armed and caster alive at 36 FP, got armed={b22.Enemies[0].ExploderArmed} hp={w22.Party[1].Hp} fp={w22.Party[1].Fp}.");

                // ExecuteQueuedRound retail FP defaults: Protect 8 FP, Shield 8 FP, Fragile 6 FP, Quick 8 FP
                var wQ = new Wild3World(64);
                wQ.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 0, 20, 20) { Fp = 10 });
                var bQ = new Wild3Battle(0, wQ, [new Wild3Enemy("Gob", 200, 10, 10, 10, 10, reflex: 1)]);
                bQ.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.FragileArcana, 0)]);
                if (!bQ.Enemies[0].DefenseHalved || wQ.Party[0].Fp != 4)
                    throw new InvalidOperationException($"Queued FragileArcana retail default expected 6 FP (4 left), got fp={wQ.Party[0].Fp}.");
            }
            // Wave 23: Retail Distortion barrier (0x20A8D0/0x213F64), Status Lock (0x20A880), Weaken (0x20A240), Vanish (0x2097A0), Eraser (0x20DA68), & Boss Stage-1 drop skip (0x1FF3DC).
            {
                var w23 = new Wild3World(64);
                w23.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 40, 10) { Magic = 50, Fp = 100 });
                var fireAbsorb = new Wild3ElementAffinities(Fire: Wild3Affinity.Absorb, Water: Wild3Affinity.Weak);
                var foe23 = new Wild3Enemy("Guardian", 5000, 120, 10, 10, 10, magicDefense: 10, affinities: fireAbsorb, dropItemId: 0, dropRate: 100, rareDropItemId: 7, rareDropRate: 100);
                var b23 = new Wild3Battle(0, w23, [foe23], randomSeed: 3);
                w23.Party[0].Fp = 100;

                // Distortion (Action #63, 24 FP): MaxHp / 4 = 100 barrier, rejects overwrite, absorbs incoming EnemyAttack damage
                if (!b23.PartyDistortionArcana(0, 0) || b23.GetBarrierHp(0) != 100 || w23.Party[0].Fp != 76)
                    throw new InvalidOperationException($"Distortion expected 100 barrier and 76 FP, got barrier={b23.GetBarrierHp(0)} fp={w23.Party[0].Fp}.");
                if (b23.PartyDistortionArcana(0, 0))
                    throw new InvalidOperationException("Distortion must not overwrite an existing active barrier (0x20A8D4).");
                int hpBeforeBarrier = w23.Party[0].Hp;
                int hitDmg = b23.EnemyAttack(0, 0);
                if (b23.GetBarrierHp(0) == 100 && hitDmg > 0)
                    throw new InvalidOperationException("Distortion barrier failed to absorb incoming damage (0x213F64).");
                if (hpBeforeBarrier - w23.Party[0].Hp != hitDmg)
                    throw new InvalidOperationException("HP delta after barrier absorption mismatch.");

                // Status Lock (Action #59, 38 FP): blocks non-KO status ailments; Eraser clears it
                w23.Party[0].Fp = 100;
                if (!b23.PartyStatusLockArcana(0, 0) || !b23.HasStatusLockBuff(0) || w23.Party[0].Fp != 62)
                    throw new InvalidOperationException("PartyStatusLockArcana (Action #59, 38 FP) failed.");
                if (b23.EnemyInflictStatus(0, 0, Wild3Status.Poison))
                    throw new InvalidOperationException("Status Lock Arcana must block Poison infliction.");
                if (!b23.PartyEraserAllyArcana(0, 0) || b23.HasStatusLockBuff(0))
                    throw new InvalidOperationException("PartyEraserAllyArcana (Action #43, 24 FP) failed to clear Status Lock.");

                // Weaken (Action #57, 32 FP): overrides Fire Absorb to Fire Weak
                w23.Party[0].Fp = 100;
                if (!b23.PartyWeakenArcana(0, 0, Wild3Element.Fire) || foe23.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Weak)
                    throw new InvalidOperationException("PartyWeakenArcana (Action #57) did not override Fire Absorb to Weak.");

                // Vanish (Action #53, 48 FP, SCUS_972.03 0x002092D0..0x00209458): 0% on bosses/Glass/Bronze/Sync, else target FallenRate
                if (Wild3Battle.RetailVanishChance(80, foe23, isBoss: true) != 0)
                    throw new InvalidOperationException("Vanish must be 0% against boss formations (0x209814).");
                if (Wild3Battle.RetailVanishChance(80, foe23, isBoss: false) != 100)
                    throw new InvalidOperationException($"Vanish chance expected 100, got {Wild3Battle.RetailVanishChance(80, foe23, false)}.");
                w23.Party[0].Fp = 80;
                if (!b23.PartyVanishArcana(0, 0) || foe23.Alive || b23.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException("PartyVanishArcana at 100% chance failed to defeat non-boss target.");

                // Boss Stage-1 drop skip (0x1FF3DC): Boss skips RareDropItemId (7) and awards normal DropItemId (0)
                var wBoss = new Wild3World(64);
                wBoss.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 200, 10) { Bullets = 5 });
                var bossDropFoe = new Wild3Enemy("Boss", 1, 10, 0, 10, 10, dropItemId: 0, dropRate: 100, rareDropItemId: 7, rareDropRate: 100);
                var bBoss = new Wild3Battle(35, wBoss, [bossDropFoe], randomSeed: 1, isBossBattle: true);
                bBoss.PartyAttack(0, 0);
                if (bBoss.DroppedItems.Count != 1 || bBoss.DroppedItems[0] != 0)
                    throw new InvalidOperationException($"Boss drop (0x1FF3DC) expected normal drop [0] (skipping rare stage [7]), got [{string.Join(",", bBoss.DroppedItems)}].");
            }
            // Wave 24: Retail BTLMON.BIN +0x66..+0x86 vulnerabilities, Curse (#72, 0x2082E4), Requiem (#60, 0x20B890), & Synchronizer (#62, 0x20E2B0).
            {
                var w24 = new Wild3World(64);
                w24.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 40, 10) { Magic = 50, Fp = 100 });
                var living = new Wild3Enemy("Gob", 500, 20, 10, 10, 10) { UndeadRate = 0, GravRate = 0, WeakenRate = 0, EraserRate = 0, SynchronizerRate = 25 };
                var undead = new Wild3Enemy("Bonedrake", 500, 20, 10, 10, 10) { UndeadRate = 100, SynchronizerRate = 100 };
                var b24 = new Wild3Battle(0, w24, [living, undead], randomSeed: 5);

                // Requiem (#60, 24 FP): fails on living (UndeadRate=0), instant-defeats undead (UndeadRate=100)
                w24.Party[0].Fp = 100;
                if (b24.PartyRequiemArcana(0, 0) || !living.Alive || w24.Party[0].Fp != 76)
                    throw new InvalidOperationException("Requiem must fail on non-undead (UndeadRate=0) while spending 24 FP.");
                if (!b24.PartyRequiemArcana(0, 1) || undead.Alive)
                    throw new InvalidOperationException("Requiem must defeat undead enemy (UndeadRate=100).");

                // 0% Grav/Weaken/Eraser immunity gates
                w24.Party[0].Fp = 100;
                if (b24.PartyGravity(0, 0) != 0 || b24.PartyWeakenArcana(0, 0, Wild3Element.Fire) || b24.PartyDispelArcana(0, 0))
                    throw new InvalidOperationException("0% Grav/Weaken/Eraser vulnerability rates must resist those Arcana.");

                // Curse (#72, 48 FP): doubles vulnerability rate (25 -> 50, 75 -> 100 cap)
                w24.Party[0].Fp = 100;
                if (!b24.PartyCurseArcana(0, 0) || !living.Cursed || w24.Party[0].Fp != 52)
                    throw new InvalidOperationException("PartyCurseArcana (Action #72, 48 FP) failed.");
                if (living.EffectiveVulnerability(25) != 50 || living.EffectiveVulnerability(75) != 100)
                    throw new InvalidOperationException("Curse EffectiveVulnerability must double capped at 100 (0x208328).");

                // Synchronizer (#62, 48 FP): binds enemy to caster, rejects double-bind
                var syncEnemy = new Wild3Enemy("Slime", 500, 10, 10, 10, 10) { SynchronizerRate = 100 };
                var bSync = new Wild3Battle(0, w24, [syncEnemy], randomSeed: 1);
                w24.Party[0].Fp = 100;
                if (!bSync.PartySynchronizerArcana(0, 0) || bSync.GetSynchronizedAlly(0) != 0 || w24.Party[0].Fp != 52)
                    throw new InvalidOperationException("PartySynchronizerArcana (Action #62, 48 FP) failed.");
                w24.Party[0].Fp = 100;
                if (bSync.PartySynchronizerArcana(0, 0))
                    throw new InvalidOperationException("Synchronizer must reject already-bound target (0x20E2DC).");
            }
            // Wave 25: Retail ARM x10 + item #154 discount, level-up ArmPower/ArmAim persistence, ResetArmStat, Gatling WGT FP/bullet, and foot hit/evade + multi-pellet scaling.
            {
                var virgTbl = new Wild3ArmTuneUpEntry[16];
                virgTbl[0] = new Wild3ArmTuneUpEntry(8, 0, 16, 0, 5, 0, 0, 0, 2, 0);
                virgTbl[1] = new Wild3ArmTuneUpEntry(15, 150, 32, 60, 6, 90, 1, 15, 3, 30);
                var armTables = new System.Collections.Generic.IReadOnlyList<Wild3ArmTuneUpEntry>[] { virgTbl };
                var w25 = new Wild3World(64) { Gella = 5000 };
                w25.SetItemCount(154, 1); // Black Pass 50% discount (0x18CF00)
                w25.Party.Add(new Wild3PartyMember("Virginia", 1, 31, 0, 20, 10, maxBullets: 5) { Drifter = 0, ArmPower = 8, ArmAim = 16, Aim = 34 });
                int discShot = w25.UpgradeArmStat(0, Wild3ArmStat.Shot, armTables);
                int discCrt = w25.UpgradeArmStat(0, Wild3ArmStat.Critical, armTables);
                if (discShot != 750 || discCrt != 150)
                    throw new InvalidOperationException($"ARM tune-up item #154 50% discount expected 750/150, got {discShot}/{discCrt}.");
                // Level-up TakeStats preserves upgraded ArmPower (15) & ArmAim (16)
                var lvStats = new Wild3DrifterStats[] { new(31, 12, 10, 10, 10, 18, 10, 15), new(45, 16, 12, 12, 12, 20, 12, 18) };
                w25.Party[0].ApplyLevelUp(lvStats);
                if (w25.Party[0].Attack != 31 || w25.Party[0].Aim != 36)
                    throw new InvalidOperationException($"ApplyLevelUp clobbered tuned ARM stats: att={w25.Party[0].Attack}, aim={w25.Party[0].Aim}.");
                // v23 Save/Load persists CritLevel, ArmPower, ArmAim
                byte[] v23Bytes = w25.SaveToBytes();
                var w25Load = new Wild3World(64);
                w25Load.LoadFromBytes(v23Bytes);
                if (w25Load.Party[0].CritLevel != 1 || w25Load.Party[0].ArmPower != 15 || w25Load.Party[0].ArmAim != 16)
                    throw new InvalidOperationException("SaveVersion 23 did not persist CritLevel/ArmPower/ArmAim.");
                // Retail ResetArmStat (0x292938): frees upgrade slots with 0 Gella refund
                int gellaBeforeReset = w25.Gella;
                if (!w25.ResetArmStat(0, Wild3ArmStat.Shot, armTables) || w25.Party[0].ShotLevel != 0 || w25.Party[0].ArmPower != 8 || w25.Party[0].ArmUpgradeLevel != 1 || w25.Gella != gellaBeforeReset)
                    throw new InvalidOperationException("ResetArmStat (0x292938) did not reset SHT cleanly.");

                // Retail Gatling FP/bullet (0x222980, 0x2EF6B0): Virginia 20-WGT, Jet 25-WGT, Clive 25-WGT, Gallows 30-WGT
                if (Wild3Battle.RetailGatlingFpPerBullet(0, 0) != 20 || Wild3Battle.RetailGatlingFpPerBullet(0, 15) != 5
                    || Wild3Battle.RetailGatlingFpPerBullet(1, 5) != 20 || Wild3Battle.RetailGatlingFpPerBullet(2, 10) != 15
                    || Wild3Battle.RetailGatlingFpPerBullet(3, 0) != 30 || Wild3Battle.RetailGatlingFpPerBullet(3, 15) != 15)
                    throw new InvalidOperationException("RetailGatlingFpPerBullet (0x222980/0x2EF6B0) mismatch.");
                var wGat = new Wild3World(16);
                wGat.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 0, 60, 20, maxBullets: 5) { Drifter = 0, WeightLevel = 10, Fp = 35 });
                var bGat = new Wild3Battle(0, wGat, [new Wild3Enemy("Target", 5000, 10, 10, 10, 10)], randomSeed: 7);
                wGat.Party[0].Fp = 35; // 20 - 10 = 10 FP/bullet -> 3 shots for 30 FP, leaving 5 FP & 2 bullets
                int gatDmg = bGat.PartyRetailGatling(0, 0);
                if (gatDmg <= 0 || wGat.Party[0].Bullets != 2 || wGat.Party[0].Fp != 5)
                    throw new InvalidOperationException($"PartyRetailGatling expected 3 shots (2 bullets / 5 FP left), got dmg={gatDmg}, blt={wGat.Party[0].Bullets}, fp={wGat.Party[0].Fp}.");

                // Retail Hit/Evade (0x204418..0x204698) & Drifter multi-pellet scaling (0x2128B4..0x2129C8)
                if (Wild3Battle.RetailHitPercent(50, 999) != 0 || Wild3Battle.RetailHitPercent(50, 0) != 100 || Wild3Battle.RetailHitPercent(50, 100) != 50)
                    throw new InvalidOperationException("RetailHitPercent (0x204418) mismatch.");
                if (Wild3Battle.RetailPelletCount(0) != 2 || Wild3Battle.RetailPelletCount(1) != 6 || Wild3Battle.RetailPelletCount(2) != 1 || Wild3Battle.RetailPelletCount(3) != 8)
                    throw new InvalidOperationException("RetailPelletCount (0x204108) must be 2/6/1/8.");
                if (Wild3Battle.RetailScalePelletDamage(0, 100, 1) != 70 || Wild3Battle.RetailScalePelletDamage(0, 100, 2) != 100
                    || Wild3Battle.RetailScalePelletDamage(1, 120, 3) != 60 || Wild3Battle.RetailScalePelletDamage(3, 160, 4) != 80)
                    throw new InvalidOperationException("RetailScalePelletDamage (0x2128B4) mismatch.");
                var wMiss = new Wild3World(16);
                wMiss.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 0, 60, 20, maxBullets: 5) { Drifter = 0, Aim = 50 });
                var bMiss = new Wild3Battle(0, wMiss, [new Wild3Enemy("Ghost", 500, 10, 10, 10, 10, eva: 999)], randomSeed: 3);
                int missDmg = bMiss.PartyAttack(0, 0);
                if (missDmg != 0 || !bMiss.LastAttackEvaded || bMiss.LastAttackHitsLanded != 0)
                    throw new InvalidOperationException($"EVA >= 999 (0x204418) must evade PartyAttack: dmg={missDmg}, evaded={bMiss.LastAttackEvaded}, hits={bMiss.LastAttackHitsLanded}.");
            }
            // Wave 26: Retail Buff/Debuff Durations (0x206A80/0x206B90), Permanence (#67), Familiar (#52), Devastate (#34), Lucky (#49), Sleep (#42), Valiant->Hyper clear, & Null/Absorb physical counter-buff.
            {
                var rngDur = new Random(123);
                int sumWorstBuff = 0, sumBestBuff = 0, sumWorstDebuff = 0, sumBestDebuff = 0;
                for (int i = 0; i < 400; i++)
                {
                    int bW = Wild3Battle.RetailBuffDuration(0, rngDur);
                    int bB = Wild3Battle.RetailBuffDuration(4, rngDur);
                    int dW = Wild3Battle.RetailDebuffDuration(0, rngDur);
                    int dB = Wild3Battle.RetailDebuffDuration(4, rngDur);
                    if (bW is < 3 or > 6 || bB is < 3 or > 6 || dW is < 3 or > 6 || dB is < 3 or > 6)
                        throw new InvalidOperationException("RetailBuffDuration/RetailDebuffDuration must stay in 3..6 turns.");
                    sumWorstBuff += bW; sumBestBuff += bB; sumWorstDebuff += dW; sumBestDebuff += dB;
                }
                if (sumBestBuff <= sumWorstBuff || sumBestDebuff >= sumWorstDebuff)
                    throw new InvalidOperationException($"Luck duration bias mismatch (0x206A80/0x206B90): buff={sumWorstBuff}/{sumBestBuff}, debuff={sumWorstDebuff}/{sumBestDebuff}.");

                var w26 = new Wild3World(64);
                w26.Party.Add(new Wild3PartyMember("Gallows", 20, 400, 0, 50, 20, maxBullets: 5) { Drifter = 3, Magic = 80, Luck = Wild3Luck.Normal, Fp = 100 });
                var e26 = new Wild3Enemy("Dummy", 5000, 20, 10, 10, 10, magicDefense: 16, eva: 500) { SleepRate = 100 };
                var b26 = new Wild3Battle(0, w26, [e26], randomSeed: 17);

                // Valiant clears Hyper (0x20AA50)
                w26.Party[0].Fp = 100;
                if (!b26.PartyHyper(0) || !b26.PartyValiantBuffArcana(0, 0))
                    throw new InvalidOperationException("Hyper + Valiant setup failed.");
                // Permanence (#67, 48 FP, SCUS_972.03 0x00205718..0x002058D8) freezes standard buffs (0x00..0x09, 0x0e: Valiant/Hyper/etc.)
                // while branching to 0x00205890 where elemental counter-buffs 0x0c/0x0d still tick down.
                int valiantBefore = b26.GetValiantTurns(0);
                if (valiantBefore is < 3 or > 6) throw new InvalidOperationException($"Valiant buff turns expected 3..6, got {valiantBefore}.");
                b26.RecordElementalNullCounter(0);
                int nullBefore = b26.GetElementNullBoostTurns(0);
                if (nullBefore is < 3 or > 6) throw new InvalidOperationException($"Elemental Null boost turns expected 3..6, got {nullBefore}.");
                w26.Party[0].Fp = 100;
                if (!b26.PartyPermanenceArcana(0, 0) || !b26.IsPermanentBuffed(0) || w26.Party[0].Fp != 52)
                    throw new InvalidOperationException("PartyPermanenceArcana (#67, 48 FP) failed.");
                b26.TickBuffDurations(0);
                if (b26.GetValiantTurns(0) != valiantBefore)
                    throw new InvalidOperationException($"Permanence (0x00205718) must freeze Valiant (0x0e): before={valiantBefore}, after={b26.GetValiantTurns(0)}.");
                if (b26.GetElementNullBoostTurns(0) != nullBefore - 1)
                    throw new InvalidOperationException($"Permanence (0x00205890) must still decrement ElementNull (0x0c): before={nullBefore}, after={b26.GetElementNullBoostTurns(0)}.");
                // Eraser clears Permanence & elemental counter-buffs
                w26.Party[0].Fp = 100;
                b26.PartyEraserAllyArcana(0, 0);
                if (b26.IsPermanentBuffed(0) || b26.GetElementNullBoostTurns(0) != 0)
                    throw new InvalidOperationException("PartyEraserAllyArcana must clear Permanence and counter-buffs.");
                // Without Permanence, TickBuffDurations decrements
                b26.RecordElementalAbsorbCounter(0);
                int absBefore = b26.GetElementAbsorbBoostTurns(0);
                b26.TickBuffDurations(0);
                if (b26.GetElementAbsorbBoostTurns(0) != absBefore - 1)
                    throw new InvalidOperationException("TickBuffDurations must decrement counter-buff when Permanence is inactive.");

                // Elemental Absorb (+100%) physical counter-buff doubles PartyAttack damage vs baseline (0x213C1C)
                var wNoC = new Wild3World(16);
                wNoC.Party.Add(new Wild3PartyMember("Clive", 20, 400, 0, 60, 20, maxBullets: 5) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var bNoC = new Wild3Battle(0, wNoC, [new Wild3Enemy("T", 5000, 10, 10, 10, 10, eva: 10)], randomSeed: 99);
                int dmgPlain = bNoC.PartyAttack(0, 0);
                var wAbs = new Wild3World(16);
                wAbs.Party.Add(new Wild3PartyMember("Clive", 20, 400, 0, 60, 20, maxBullets: 5) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var bAbs = new Wild3Battle(0, wAbs, [new Wild3Enemy("T", 5000, 10, 10, 10, 10, eva: 10)], randomSeed: 99);
                bAbs.RecordElementalAbsorbCounter(0);
                int dmgAbs = bAbs.PartyAttack(0, 0);
                if (dmgAbs < dmgPlain * 3 / 2)
                    throw new InvalidOperationException($"Elemental Absorb counter-buff (+100%, 0x213C1C) expected ~2x damage: plain={dmgPlain}, abs={dmgAbs}.");

                // Lucky (#49, 18 FP), Sleep (#42, 32 FP, guarantees all 8 Gallows pellets on 500-EVA foe), Devastate (#34, 20 FP), Familiar (#52, 64 FP)
                w26.Party[0].Fp = 100;
                if (!b26.PartyLuckUpArcana(0, 0) || w26.Party[0].Fp != 82 || b26.PartyLuckUpArcana(0, 0))
                    throw new InvalidOperationException("PartyLuckUpArcana (#49, 18 FP) failed or allowed double-cast.");
                w26.Party[0].Fp = 100;
                if (!b26.PartySleepArcana(0, 0) || !e26.Asleep || w26.Party[0].Fp != 68)
                    throw new InvalidOperationException("PartySleepArcana (#42, 32 FP) failed.");
                int sleepHit = b26.PartyAttack(0, 0);
                if (sleepHit <= 0 || b26.LastAttackHitsLanded != 8 || e26.Asleep)
                    throw new InvalidOperationException($"Sleep target (0x2041C8) must guarantee all 8 Gallows pellets and wake on hit: dmg={sleepHit}, hits={b26.LastAttackHitsLanded}, asleep={e26.Asleep}.");
                w26.Party[0].Fp = 100;
                int devDmg = b26.PartyDevastateArcana(0, 0);
                if (devDmg <= 0 || w26.Party[0].Fp != 80)
                    throw new InvalidOperationException($"PartyDevastateArcana (#34, 20 FP, pow 4) failed: dmg={devDmg}, fp={w26.Party[0].Fp}.");
                w26.Party[0].Fp = 100;
                int famDmg = b26.PartyFamiliarArcana(0, 0);
                if (famDmg <= 0 || b26.LastFamiliarHits <= 0 || w26.Party[0].Fp != 36)
                    throw new InvalidOperationException($"PartyFamiliarArcana (#52, 64 FP, 0x208AF0/0x209190) failed: dmg={famDmg}, hits={b26.LastFamiliarHits}, fp={w26.Party[0].Fp}.");
            }
            // Wave 27: Retail BTLMON.BIN debuff/status vulnerability gates (+0x58..+0x8C) and ATT/MAG Down halving (0x207E1C/0x207EEC).
            {
                var w27 = new Wild3World(32);
                w27.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 0, 50, 10) { Fp = 100, Eva = 0 });
                var immuneBoss = new Wild3Enemy("Ragu", 9999, 100, 50, 0, 0, magic: 100) { AttDownRate = 0, DefDownRate = 0, MagDownRate = 0, MgrDownRate = 0, RfxDownRate = 0, SleepRate = 0 };
                var bImm = new Wild3Battle(0, w27, [immuneBoss], randomSeed: 1);
                w27.Party[0].Fp = 100;
                if (bImm.PartyFragileArcana(0, 0) || bImm.PartyFeebleMindArcana(0, 0) || bImm.PartySlowArcana(0, 0) || bImm.PartyAttDownArcana(0, 0) || bImm.PartyMagDownArcana(0, 0) || bImm.PartySleepArcana(0, 0))
                    throw new InvalidOperationException("0% BTLMON.BIN debuff/status vulnerabilities (Ragu O Ragla) must resist debuffs and Sleep.");
                var vulnFoe = new Wild3Enemy("Foe", 9999, 100, 20, 0, 0, magic: 100, aim: 100) { AttDownRate = 100, MagDownRate = 100 };
                var bVuln = new Wild3Battle(0, w27, [vulnFoe], randomSeed: 1);
                w27.Party[0].Fp = 100;
                if (!bVuln.PartyAttDownArcana(0, 0) || !vulnFoe.AttackHalved || !bVuln.PartyMagDownArcana(0, 0) || !vulnFoe.MagicHalved)
                    throw new InvalidOperationException("PartyAttDownArcana / PartyMagDownArcana (0x207E1C/0x207EEC) failed on 100%-vulnerable enemy.");
            }
            // Wave 28: Exact 8-element BTLMON/Arcana/Gem/Ward parity, all 18 individual Ward PS (#0..#9, #13..#20),
            // retail Inoculation vs Focus split (0x2065BC), party Fallen formula (0x2099BC), Sacred Blood FP>=25/50 cure tiers
            // (0x20A330), Glass/Bronze evade bypass (0x2041BC), and #23 Counter incapacitation preconditions (0x21431C).
            {
                var w28 = new Wild3World(32);
                var m28 = new Wild3PartyMember("Virginia", 20, 1000, 0, 60, 20, maxBullets: 6)
                {
                    Magic = 50,
                    MagicDefense = 10,
                    Eva = 500,
                    Fp = 100,
                    CounterRank = 4,
                    FireWardRank = 2,
                    IceWardRank = 1,
                    ElementalWardRank = 2,
                    DiseaseWardRank = 1,
                    MiseryWardRank = 1,
                    ParalysisWardRank = 2,
                    InoculationRank = 1,
                    FocusRank = 1,
                };
                w28.Party.Add(m28);
                // Inoculation (#10) applies to Poison/Disease/Misery/Amnesia; Focus (#11) applies to Paralysis/Fallen/Glass/Sleep/Confusion/Bronze.
                if (Wild3Battle.RetailStatusSusceptibility(m28, Wild3Status.Misery) != 50
                    || Wild3Battle.RetailStatusSusceptibility(m28, Wild3Status.Paralysis) != 25
                    || Wild3Battle.RetailStatusSusceptibility(m28, Wild3Status.Fallen) != 75)
                    throw new InvalidOperationException("Inoculation (#10) / Focus (#11) + individual status ward susceptibility mismatch (0x206350..0x206810).");
                // Party Fallen chance (0x2099BC): 100 - 32*2 (ElemWard) - 4*(2+1) (FireWard+IceWard) = 24
                if (Wild3Battle.RetailPartyFallenChance(100, m28) != 24)
                    throw new InvalidOperationException($"RetailPartyFallenChance expected 24, got {Wild3Battle.RetailPartyFallenChance(100, m28)}.");
                // Specific Elemental Ward (#13 Fire Ward rank 2) + #21 Elemental Ward rank 2 = rank 4 -> nullifies Fire magic & records counter-buff
                var e28 = new Wild3Enemy("Ifrit", 5000, 80, 10, 0, 0, magic: 80, aim: 10,
                    affinities: new Wild3ElementAffinities(Ice: Wild3Affinity.Weak, Thunder: Wild3Affinity.Null));
                var b28 = new Wild3Battle(0, w28, [e28], randomSeed: 5);
                int fireDmg = b28.EnemyMagicAttack(0, 0, actionPower: 4, element: Wild3Element.Fire);
                if (fireDmg != 0 || b28.GetElementNullBoostTurns(0) <= 0)
                    throw new InvalidOperationException($"FireWard(2)+ElementalWard(2) must nullify Fire magic and grant counter-buff, got dmg={fireDmg}.");
                // Ice Gem (103) hits Ice weakness & Thunder Gem (102) hits Thunder Null
                w28.SetItemCount(103, 1);
                w28.SetItemCount(102, 1);
                int iceGemDmg = b28.PartyUseElementalGem(0, 103, 0);
                if (iceGemDmg <= 0 || b28.LastElementalAffinity != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Ice Gem (103) must deal Ice Weak damage, got dmg={iceGemDmg}, aff={b28.LastElementalAffinity}.");
                int thGemDmg = b28.PartyUseElementalGem(0, 102, 0);
                if (thGemDmg != 0 || b28.LastElementalAffinity != Wild3Affinity.Null)
                    throw new InvalidOperationException($"Thunder Gem (102) must hit Thunder Null, got dmg={thGemDmg}, aff={b28.LastElementalAffinity}.");
                // Bronze target cannot evade (0x2041E0) and cannot Counter (0x2143C0)
                m28.Status = Wild3Status.Bronze;
                m28.Hp = 1000;
                b28.EnemyAttack(0, 0);
                if (b28.LastAttackEvaded || b28.LastCounterDamage != 0)
                    throw new InvalidOperationException("Bronze target must not evade (0x2041E0) and must not Counter (0x2143C0).");
                // Sacred Blood (#18, 0x20A330) FP>=25 cures primary ailments; FP>=50 cures all 9 ailments
                // (Cast by healthy ally Gallows since Fully Bronzed m28 cannot act per 0x00159E00.)
                m28.Status = Wild3Status.Poison | Wild3Status.Disease | Wild3Status.Bronze;
                m28.Hp = 500;
                var m28Caster = new Wild3PartyMember("Gallows", 25, 1000, 40, 20, 60) { Mtc = 2, MaxMtc = 2, Fp = 30 };
                w28.Party.Add(m28Caster);
                w28.EquipMediumSlot(1, 0, 3); // Raftina -> #18 Sacred Blood
                int sb25 = b28.PartySummonGuardian(1, 0);
                if (sb25 <= 0 || m28.Status != Wild3Status.Bronze)
                    throw new InvalidOperationException($"Sacred Blood at 30 FP must cure Poison/Disease and leave Bronze, got status={m28.Status}, heal={sb25}.");
                m28Caster.Fp = 55;
                b28.PartySummonGuardian(1, 0);
                if (m28.Status != Wild3Status.None)
                    throw new InvalidOperationException($"Sacred Blood at 55 FP must cure Bronze too, got status={m28.Status}.");
                // SaveVersion 24 round-trip of individual Ward PS ranks
                var w28L = new Wild3World(32);
                w28L.LoadFromBytes(w28.SaveToBytes());
                var m28L = w28L.Party[0];
                if (m28L.DiseaseWardRank != 1 || m28L.MiseryWardRank != 1 || m28L.ParalysisWardRank != 2 || m28L.FireWardRank != 2 || m28L.IceWardRank != 1)
                    throw new InvalidOperationException("SaveVersion 24 round-trip lost individual Ward PS ranks.");
            }
            // Wave 29: Exact 10 Status Ward PS indices (#0..#9, 0x004DDBF0/0x002DFB88), Raftina/Zephyr Medium mapping (0x004DD5C0/0x002E20D0),
            // Effective Max HP (Medium HP% + KO -20% penalty + Corpse Ring #146, 0x0018DD90..0x0018DEEC), Glass/Bronze FP block (0x001FDB0C/4C),
            // Per-Drifter PS Bonus EXP (0x0023F7B0/0x00185D70), Lucky Card +1.0x (0x002341B4), ClearBattleOnlyStatuses (0x00234124), and KO->1HP revival (0x00234218).
            {
                if (Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.PoisonWard) != 0
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.DiseaseWard) != 1
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.ParalysisWard) != 2
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.ConfusionWard) != 3
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.AmnesiaWard) != 4
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.MiseryWard) != 5
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.SleepWard) != 6
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.GlassWard) != 7
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.BronzeWard) != 8
                    || Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.FallenWard) != 9)
                    throw new InvalidOperationException("Wave 29: Status Ward PS indices #0..#9 must match SCUS_972.03 0x004DDBF0/0x002DFB88.");
                // Raftina (catalog 3 -> table 8: +25% MAG, +50% MGR, +10% HP) vs Zephyr (catalog 5 -> table 10: +50% DEF, +25% EVA, +50% HP)
                var med29 = new Wild3MediumStatPercent[26];
                med29[8] = new Wild3MediumStatPercent(0, 0, 25, 50, 0, 0, 0, 10);   // Raftina
                med29[10] = new Wild3MediumStatPercent(0, 50, 0, 0, 0, 0, 25, 50);  // Zephyr
                med29[2] = new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0);     // Moor Gault base
                med29[15] = new Wild3MediumStatPercent(50, 0, 0, 0, 0, 0, 0, 0);    // Moor Gault awakened (+13)
                var mRaf = new Wild3PartyMember("Virginia", 20, 1000, 100, 100, 100) { Defense = 100, Magic = 100, MagicDefense = 100, Eva = 100, EquippedMediumId = 3 };
                var bRaf = Wild3World.TotalMediumBonus(mRaf, med29);
                if (bRaf.Mag != 25 || bRaf.Mgr != 50 || bRaf.Dfp != 0)
                    throw new InvalidOperationException($"Wave 29: Raftina (table #8) must grant +25% MAG/+50% MGR, got mag={bRaf.Mag}, mgr={bRaf.Mgr}, dfp={bRaf.Dfp}.");
                var mZeph = new Wild3PartyMember("Jet", 20, 1000, 100, 100, 100) { Defense = 100, Magic = 100, MagicDefense = 100, Eva = 100, EquippedMediumId = 5 };
                var bZeph = Wild3World.TotalMediumBonus(mZeph, med29);
                if (bZeph.Dfp != 50 || bZeph.Eva != 25 || bZeph.Mag != 0)
                    throw new InvalidOperationException($"Wave 29: Zephyr (table #10) must grant +50% DEF/+25% EVA, got dfp={bZeph.Dfp}, eva={bZeph.Eva}, mag={bZeph.Mag}.");
                var mMg = new Wild3PartyMember("Clive", 20, 1000, 100, 100, 100) { EquippedMediumId = 1 };
                if (Wild3World.TotalMediumBonus(mMg, med29, awakenedMediumMask: 1 << 2).Atp != 50)
                    throw new InvalidOperationException("Wave 29: Awakened Moor Gault (+13) must grant +50% ATT.");
                // RetailEffectiveMaxHp: Zephyr +50% HP -> 1500; 1 KO (-20%) -> 1200; 2 KOs -> 960; Corpse Ring (#146) -> 1
                if (Wild3World.RetailEffectiveMaxHp(mZeph, med29) != 1500)
                    throw new InvalidOperationException($"Wave 29: Zephyr +50% MaxHP must be 1500, got {Wild3World.RetailEffectiveMaxHp(mZeph, med29)}.");
                mZeph.KoCount = 2;
                if (Wild3World.RetailEffectiveMaxHp(mZeph, med29) != 960
                    || Wild3World.RetailEffectiveMaxHp(mZeph, med29, hasCorpseRing: true) != 1)
                    throw new InvalidOperationException("Wave 29: KO -20% penalty (1500->1200->960) or Corpse Ring (#146 -> 1) failed.");
                // Glass & Bronze block FP gain (0x001FDB0C/0x001FDB4C); FP Plus (#38) increments Bonus EXP tenths (+0.1x)
                var w29 = new Wild3World(16);
                w29.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 50, 80, 20) { Fp = 0, FpAdvanceRank = 2, ExpBoostRank = 2, Status = Wild3Status.Glass | Wild3Status.Poison });
                w29.Party.Add(new Wild3PartyMember("Jet", 10, 500, 50, 80, 20) { Hp = 0, Vit = 0, Status = Wild3Status.Bronze | Wild3Status.Amnesia });
                var b29 = new Wild3Battle(0, w29, [new Wild3Enemy("Gob", 10, 5, 0, 100, 100, eva: 0)], randomSeed: 11);
                w29.Party[0].Fp = 0;
                b29.PartyWait(0); // Glass blocks FP gain
                if (w29.Party[0].Fp != 0 || b29.GetBonusTenths(0) != 0)
                    throw new InvalidOperationException($"Wave 29: Glass must block FP gain (fp={w29.Party[0].Fp}, bonus={b29.GetBonusTenths(0)}).");
                w29.Party[0].Status = Wild3Status.Bronze | Wild3Status.Poison;
                b29.PartyWait(0); // Bronze blocks FP gain
                if (w29.Party[0].Fp != 0)
                    throw new InvalidOperationException($"Wave 29: Bronze must block FP gain (fp={w29.Party[0].Fp}).");
                w29.Party[0].Status = Wild3Status.Poison;
                b29.PartyWait(0); // +12 + 2 (FP Plus #38 -> +1 bonus tenth!)
                if (w29.Party[0].Fp != 14 || b29.GetBonusTenths(0) != 1)
                    throw new InvalidOperationException($"Wave 29: FP Plus (#38) must add +2 FP and +1 Bonus EXP tenth (fp={w29.Party[0].Fp}, bonus={b29.GetBonusTenths(0)}).");
                w29.SetItemCount(Wild3ItemIds.LuckyCard, 1);
                b29.PartyUseLuckyCard(0);
                // Inflict stage-1 Bronze (still able to act; stage 5 & Glass incapacitate per SCUS_972.03) on member 0 and Glass+Bronze on member 1 to test ClearBattleOnlyStatuses clears them while keeping Poison/Amnesia
                w29.Party[0].Status = Wild3Status.Poison;
                b29.EnemyInflictStatus(0, 0, Wild3Status.Bronze);
                w29.Party[1].Status = Wild3Status.Amnesia | Wild3Status.Glass | Wild3Status.Bronze;
                b29.PartyAttack(0, 0);
                // Expected multTenths for Virginia: 10 (base) + 2 (FP Plus on Guard + Attack; stage-1 Bronze still gains FP per 0x1FDB4C) + 2 (ExpBoost) + 10 (LuckyCard) = 24 -> 240 EXP!
                if (b29.Outcome != Wild3BattleOutcome.Victory || b29.LastGainedExpPerMember[0] != 240 || b29.LastGainedExpPerMember[1] != 0)
                    throw new InvalidOperationException($"Wave 29: Per-Drifter Bonus EXP + Lucky Card (+1.0x) mismatch: exp0={b29.LastGainedExpPerMember[0]}, exp1={b29.LastGainedExpPerMember[1]}.");
                if (w29.Party[0].Status != Wild3Status.Poison || w29.Party[1].Status != Wild3Status.Amnesia)
                    throw new InvalidOperationException($"Wave 29: ClearBattleOnlyStatuses must clear Glass/Bronze and preserve Poison/Amnesia (s0={w29.Party[0].Status}, s1={w29.Party[1].Status}).");
                if (w29.Party[1].Hp != 1 || w29.Party[1].KoCount != 1)
                    throw new InvalidOperationException($"Wave 29: KO'd Drifter at victory must increment KoCount=1 and revive to 1 HP (hp={w29.Party[1].Hp}, ko={w29.Party[1].KoCount}).");
                // SaveVersion 25 round-trip preserves KoCount; RestAtInn clears KoCount
                var w29Loaded = new Wild3World(16);
                w29Loaded.LoadFromBytes(w29.SaveToBytes());
                if (w29Loaded.Party[1].KoCount != 1)
                    throw new InvalidOperationException("Wave 29: SaveVersion 25 did not preserve KoCount.");
                w29Loaded.Gella = 100;
                w29Loaded.RestAtInn(50);
                if (w29Loaded.Party[1].KoCount != 0)
                    throw new InvalidOperationException("Wave 29: RestAtInn did not clear KoCount (0x001B5320).");
            }
            // Retail Event VM Hooks & Subsystems: retail global stage hooks (0x002EBEB0: 2038/2043/2047/2106/2117/2118/2119/2125/2128/2129/2131/2139/2174),
            // Luck transition table (0x002E9D40), OpWait (-8/-10/-13/-14), and Op 0x22/0x23 scripted cutscene battle actions.
            {
                var w29 = new Wild3World(8192);
                w29.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 25) { Drifter = 0, Hp = 120, Bullets = 1, Vit = 30, Status = Wild3Status.Poison, Luck = Wild3Luck.Normal });
                w29.Party.Add(new Wild3PartyMember("Jet", 10, 420, 45, 22, 30) { Drifter = 1, Luck = Wild3Luck.Good });
                w29.Party.Add(new Wild3PartyMember("Clive", 10, 500, 55, 28, 15) { Drifter = 2, Luck = Wild3Luck.Bad });
                w29.Party.Add(new Wild3PartyMember("Gallows", 10, 440, 38, 24, 18) { Drifter = 3, Luck = Wild3Luck.Worst });
                w29.StageModule = 12;
                w29.MapSlice = 215;

                // Verify Luck transition mode 2 (0x002E9D40 / 0x18C710(2)) NEVER keeps the same Luck tier.
                for (int tier = 0; tier <= 4; tier++)
                {
                    var rng = new Random(tier + 7);
                    for (int trial = 0; trial < 32; trial++)
                    {
                        Wild3Luck rolled = Wild3World.RetailRollLuckTransition((Wild3Luck)tier, 2, rng);
                        if ((int)rolled == tier)
                            throw new InvalidOperationException($"RetailRollLuckTransition mode=2 must always change Luck tier {tier}.");
                    }
                }

                var items29 = new Wild3ItemRecord[128];
                items29[0] = new Wild3ItemRecord(0x14, 0x00, 0, 20, 0, 0);   // Heal Berry (normal)
                items29[95] = new Wild3ItemRecord(0x14, 0x40, 0, 0, 0, 0);   // Migrant Seal (key item bit 0x40)

                var host29 = new RecordingHost();
                var vm29 = new Wild3EventVm(w29, randomSeed: 123, itemRecords: items29);
                var m29 = vm29.Create(host29, variableCount: 256);

                // Run Hooks 2038, 2047, 2119, 2174, 2043, 2118, 2125, 2106, 2117, 2128, 2139, 2129, 2131, plus 0x22/0x23.
                static byte[] HookBytes(ushort h) => [0x0E, (byte)(h & 0xFF), (byte)(h >> 8)];
                var code29 = new System.Collections.Generic.List<byte>();
                // 2038 (set roster to Clive=2, Jet=1, -1, -1)
                code29.AddRange(HookBytes(2038));
                // 2047 (read roster into V[0..4])
                code29.AddRange(HookBytes(2047));
                // 2043 (V[1]=MapSlice), 2118 (V[107]=StageModule), 2125 (V[0]=mounted>=Sandcraft)
                code29.AddRange(HookBytes(2043));
                code29.AddRange(HookBytes(2118));
                code29.AddRange(HookBytes(2125));
                // 2106 (full restore) & 2117 (forced luck reroll)
                code29.AddRange(HookBytes(2106));
                code29.AddRange(HookBytes(2117));
                // 0x22(389) & 0x23(4, 2, -1, -1, -1): scripted cutscene action, must NOT start battle!
                code29.AddRange([0x22, 0x85, 0x01]);
                code29.AddRange([0x23, 4, 0, 2, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
                code29.Add(0x00);

                m29.Variables[1] = 2; m29.Variables[2] = 1; m29.Variables[3] = -1; m29.Variables[4] = -1;
                w29.UnlockTransport(Wild3Transport.Sandcraft);
                w29.SetTransport(Wild3Transport.Sandcraft);
                m29.Start(new ScriptProgram(Wild3EventVm.Name, "wave29", 0, code29.ToArray(), [0], 0), 0);
                m29.Run();

                if (w29.ActiveLeaderDrifterId != 2 || w29.ActiveLeaderIndex != 2)
                    throw new InvalidOperationException($"Hook 2038 did not set leader to Clive (2), got drifter={w29.ActiveLeaderDrifterId}, idx={w29.ActiveLeaderIndex}.");
                if (m29.Variables[1] != 215 || m29.Variables[107] != 12)
                    throw new InvalidOperationException($"Hook 2043/2118 slice/stage mismatch: V[1]={m29.Variables[1]}, V[107]={m29.Variables[107]}.");
                if (m29.Variables[0] != 1)
                    throw new InvalidOperationException($"Hook 2125 expected 1 on Sandcraft, got {m29.Variables[0]}.");
                if (w29.Party[0].Hp != w29.Party[0].MaxHp || w29.Party[0].Status != Wild3Status.None || w29.Party[0].Vit != 100 || w29.Party[0].Bullets != w29.Party[0].MaxBullets)
                    throw new InvalidOperationException("Hook 2106 did not perform full party rest restoration.");
                if (host29.BattlesStarted != 0 || vm29.LastScriptBattleAction != 389 || vm29.LastScriptActionCaster != 4 || vm29.LastScriptActionTargetCount != 1)
                    throw new InvalidOperationException($"Op 0x22/0x23 mismatch: battles={host29.BattlesStarted}, action={vm29.LastScriptBattleAction}, caster={vm29.LastScriptActionCaster}, targets={vm29.LastScriptActionTargetCount}.");

                // Test Hook 2128 (99-cap grant -> V[9]), Hook 2139 (V[7] qty), Hook 2129 (0x800B vs 0x800C), Hook 2131 (V[104]/V[103] + Garden).
                var flagHost29 = new FlagMapHost();
                flagHost29.SetGameValue(0x80B, 1);
                flagHost29.SetGameValue(0x740, 1);
                var vm29b = new Wild3EventVm(w29, randomSeed: 1, itemRecords: items29);
                var m29b = vm29b.Create(flagHost29, variableCount: 256);
                w29.SetItemCount(0, 96);
                m29b.Variables[1] = 0; m29b.Variables[3] = 3; m29b.Variables[4] = 0;
                byte[] grantOk = [.. HookBytes(2128), 0x00];
                m29b.Start(new ScriptProgram(Wild3EventVm.Name, "h2128a", 0, grantOk, [0], 0), 0);
                m29b.Run();
                if (m29b.Variables[9] != 1 || w29.GetItemCount(0) != 99)
                    throw new InvalidOperationException($"Hook 2128 fit grant failed: V[9]={m29b.Variables[9]}, count={w29.GetItemCount(0)}.");
                // Overflow check (99 + 1 > 99 -> V[9] = 0)
                m29b.Variables[1] = 0; m29b.Variables[3] = 1; m29b.Variables[4] = 0;
                m29b.Start(new ScriptProgram(Wild3EventVm.Name, "h2128b", 0, grantOk, [0], 0), 0);
                m29b.Run();
                if (m29b.Variables[9] != 0 || w29.GetItemCount(0) != 99)
                    throw new InvalidOperationException($"Hook 2128 overflow must set V[9]=0, got V[9]={m29b.Variables[9]}.");
                // Hook 2139 (V[7] qty)
                m29b.Variables[1] = 95; m29b.Variables[7] = 2; m29b.Variables[4] = 0;
                m29b.Start(new ScriptProgram(Wild3EventVm.Name, "h2139", 0, new byte[] { 0x0E, 0x5B, 0x08, 0x00 }, [0], 0), 0);
                m29b.Run();
                if (m29b.Variables[9] != 1 || w29.GetItemCount(95) != 2)
                    throw new InvalidOperationException($"Hook 2139 grant failed: V[9]={m29b.Variables[9]}, count={w29.GetItemCount(95)}.");
                // Hook 2129 key item (0x800C) vs normal item (0x800B)
                host29.Sounds.Clear();
                m29.Variables[1] = 0;
                m29.Start(new ScriptProgram(Wild3EventVm.Name, "h2129a", 0, new byte[] { 0x0E, 0x51, 0x08, 0x00 }, [0], 0), 0);
                m29.Run();
                m29.Variables[1] = 95;
                m29.Start(new ScriptProgram(Wild3EventVm.Name, "h2129b", 0, new byte[] { 0x0E, 0x51, 0x08, 0x00 }, [0], 0), 0);
                m29.Run();
                if (host29.Sounds.Count != 2 || host29.Sounds[0].Sound != 0x800B || host29.Sounds[1].Sound != 0x800C)
                    throw new InvalidOperationException("Hook 2129 must play 0x800B for normal item and 0x800C for key item (Flags1 & 0x40).");
                // Hook 2131 (50-cap V[104] clears 0x80B; 100-wrap V[103] advances Secret Garden)
                w29.SetItemCount(Wild3ItemIds.HealBerry, 2);
                w29.PlantBerry(0, Wild3ItemIds.HealBerry);
                m29b.Variables[1] = 55; m29b.Variables[104] = 0; m29b.Variables[103] = 60;
                m29b.Start(new ScriptProgram(Wild3EventVm.Name, "h2131", 0, new byte[] { 0x0E, 0x53, 0x08, 0x00 }, [0], 0), 0);
                m29b.Run();
                if (m29b.Variables[104] != 50 || flagHost29.GetGameValue(0x80B) != 0 || m29b.Variables[103] != 15 || w29.GetGardenPlot(0).Growth != 1)
                    throw new InvalidOperationException($"Hook 2131 mismatch: V[104]={m29b.Variables[104]}, f80B={flagHost29.GetGameValue(0x80B)}, V[103]={m29b.Variables[103]}, growth={w29.GetGardenPlot(0).Growth}.");
                // OpWait -10 and -8 decode
                m29.Start(new ScriptProgram(Wild3EventVm.Name, "w10", 0, new byte[] { 0x0D, 0xF6, 0xFF, 0x0D, 0xF8, 0xFF, 0x08, 0x00, 0x00 }, [0], 0), 0);
                m29.Run();
                if (vm29.WaitMode != -10) throw new InvalidOperationException($"OpWait -10 expected WaitMode=-10, got {vm29.WaitMode}.");
                vm29.ClearWait();
                m29.Run();
                if (vm29.WaitMode != -8 || vm29.WaitArg != 8) throw new InvalidOperationException($"OpWait -8(8) mismatch: mode={vm29.WaitMode}, arg={vm29.WaitArg}.");
            }
            // Retail 60-byte Action Table (0x00468950), Monster Action Execution (EnemyTakeTurn), & 48-Arcana Roster (0x004DDB90).
            {
                // Verify all 12 Guardian Mediums expose 48 completely unique retail Arcana matching ResolveRetailMediumArcanaActionIds 1-to-1.
                var uniqueKinds = new System.Collections.Generic.HashSet<Wild3ArcanaKind>();
                for (int med = 0; med < Wild3Catalog.GuardianCount; med++)
                {
                    var spells = Wild3Catalog.ResolveMediumArcana(med);
                    var aids = Wild3Catalog.ResolveRetailMediumArcanaActionIds(med);
                    if (spells.Count != 4 || aids.Count != 4)
                        throw new InvalidOperationException($"Medium #{med} expected 4 Arcana spells.");
                    for (int s = 0; s < 4; s++)
                    {
                        if (!uniqueKinds.Add(spells[s].Kind))
                            throw new InvalidOperationException($"Duplicate Arcana {spells[s].Kind} across 12 Mediums.");
                        if (Wild3Catalog.ArcanaActionId(spells[s].Kind) != aids[s])
                            throw new InvalidOperationException($"Medium #{med} slot {s} ({spells[s].Kind}) mapped to action {Wild3Catalog.ArcanaActionId(spells[s].Kind)}, expected {aids[s]}.");
                    }
                }
                if (uniqueKinds.Count != 48)
                    throw new InvalidOperationException($"Expected 48 unique retail Arcana, got {uniqueKinds.Count}.");

                // Test EnemyTakeTurn with 60-byte retail ActionSubKind=1 (Magic), ElementBits=0x01 (Fire), TargetScope=5 (AoE), and #13 Fire Ward.
                var wAct = new Wild3World(32);
                wAct.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 40, 20, 20) { FireWardRank = 4 }); // 100% Fire null
                wAct.Party.Add(new Wild3PartyMember("Jet", 20, 600, 40, 20, 20) { FireWardRank = 0 });      // takes Fire AoE
                var actTable = new Wild3ActionRecord[240];
                // Action #229: Fire AoE Magic (Category Kind=2, SubKind=1, ElementBits=0x01, Power=3, TargetScope=5)
                actTable[229] = new Wild3ActionRecord(0x01, 24, 24, 3, 0, 0, 2, 0x7D, 0, ActionSubKind: 1, TargetScope: 5);
                // Action #213: Poison AoE (Category Kind=2, SubKind=0, StatusBits=0x0020 Poison, TargetScope=5)
                actTable[213] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, 2, 0xA1, 0, ActionSubKind: 0, StatusBits: 0x0020, TargetScope: 5);
                // Action #235: Drain Magic (Category Kind=2, SubKind=1, Power=2, Flags0=0x80 Drain, TargetScope=1)
                actTable[235] = new Wild3ActionRecord(0x00, 0, 0, 2, 0x80, 0, 2, 0, 0, ActionSubKind: 1, TargetScope: 1);

                var fireDragon = new Wild3Enemy("Fire Dragon", 500, 20, 20, 100, 100, magic: 60, magicDefense: 10) { ActionIds = [229], Actions = ["Fire Breath"], Charged = true };
                var bFire = new Wild3Battle(0, wAct, [fireDragon], randomSeed: 1, actions: actTable);
                int aoeDmg = bFire.EnemyTakeTurn(0, 0);
                if (aoeDmg <= 0 || wAct.Party[0].Hp != 600 || wAct.Party[1].Hp >= 600 || bFire.Turn != 1 || fireDragon.Charged)
                    throw new InvalidOperationException($"Retail Fire AoE (#229) mismatch: dmg={aoeDmg}, p0Hp={wAct.Party[0].Hp}, p1Hp={wAct.Party[1].Hp}, turn={bFire.Turn}, charged={fireDragon.Charged}.");

                // Test Poison AoE (#213): Virginia has PoisonWardRank=4 (immune), Jet gets Poisoned.
                wAct.Party[0].PoisonWardRank = 4;
                var poisonFoe = new Wild3Enemy("Venom Toad", 300, 10, 10, 50, 50) { ActionIds = [213], Actions = ["Toxic Mist"] };
                var bPois = new Wild3Battle(0, wAct, [poisonFoe], randomSeed: 2, actions: actTable);
                bPois.EnemyTakeTurn(0, 0);
                if (wAct.Party[0].Status.HasFlag(Wild3Status.Poison) || !wAct.Party[1].Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException($"Retail Poison AoE (#213) ward mismatch: p0={wAct.Party[0].Status}, p1={wAct.Party[1].Status}.");

                // Test Enemy Drain (#235): heals enemy by damage dealt.
                var drainFoe = new Wild3Enemy("Vampire", 400, 10, 10, 50, 50, magic: 50) { ActionIds = [235], Actions = ["Blood Drain"] };
                drainFoe.Hp -= 200;
                int hpBeforeDrain = drainFoe.Hp;
                var bDrain = new Wild3Battle(0, wAct, [drainFoe], randomSeed: 3, actions: actTable);
                int drained = bDrain.EnemyTakeTurn(0, 1);
                if (drained <= 0 || drainFoe.Hp <= hpBeforeDrain)
                    throw new InvalidOperationException($"Retail Enemy Drain (#235) did not heal enemy: drained={drained}, before={hpBeforeDrain}, after={drainFoe.Hp}.");

                // Test ExecuteArcanaSpell dispatch across newly wired retail Arcana (Devastate, Magnarize, Lifedrain, Analyze, Distortion, Hyper, Permanence, Curse, Reset).
                var w48 = new Wild3World(32);
                w48.Party.Add(new Wild3PartyMember("Virginia", 50, 1000, 80, 40, 40) { Hp = 500, Fp = 100 });
                var dummy48 = new Wild3Enemy("Arcana Dummy", 5000, 20, 20, 100, 100, magicDefense: 10) { CopyAbilityRate = 100, ActionIds = [229] };
                var b48 = new Wild3Battle(0, w48, [dummy48], randomSeed: 4, actions: actTable);
                foreach (Wild3ArcanaSpell sp in new[]
                {
                    Wild3Catalog.ResolveMediumArcana(0)[3], // Analyze
                    Wild3Catalog.ResolveMediumArcana(1)[1], // Devastate
                    Wild3Catalog.ResolveMediumArcana(2)[2], // Turbulence
                    Wild3Catalog.ResolveMediumArcana(4)[0], // Magnarize
                    Wild3Catalog.ResolveMediumArcana(4)[2], // Distortion
                    Wild3Catalog.ResolveMediumArcana(4)[3], // Hyper
                    Wild3Catalog.ResolveMediumArcana(3)[1], // Raftina: Copy Ability
                    Wild3Catalog.ResolveMediumArcana(5)[2], // Zephyr: Permanence
                    Wild3Catalog.ResolveMediumArcana(6)[1], // Lifedrain
                    Wild3Catalog.ResolveMediumArcana(6)[3], // Curse
                    Wild3Catalog.ResolveMediumArcana(9)[3], // Reset
                })
                {
                    w48.Party[0].Fp = 100;
                    int turnBefore48 = b48.Turn;
                    Wild3ArcanaOutcome res = b48.ExecuteArcanaSpell(0, sp, 0, allyIndex: 0);
                    if (!res.Succeeded || (sp.Kind == Wild3ArcanaKind.Reset ? b48.Turn != 0 : b48.Turn != turnBefore48 + 1))
                        throw new InvalidOperationException($"ExecuteArcanaSpell failed for retail Arcana {sp.Kind}: {res.Summary}, turn={b48.Turn}");
                }
                // Pickpocket (#50) spends exactly 32 FP (no +10 free-Steal gain) and increments Turn; Escape (#55) spends 5 FP and escapes non-boss battles.
                w48.Party[0].Fp = 50;
                int turnBeforePick = b48.Turn;
                Wild3ArcanaOutcome pickRes = b48.ExecuteArcanaSpell(0, Wild3Catalog.ResolveMediumArcana(11)[1], 0);
                if (!pickRes.Succeeded || w48.Party[0].Fp != 18 || b48.Turn != turnBeforePick + 1)
                    throw new InvalidOperationException($"Pickpocket (#50) mismatch: ok={pickRes.Succeeded}, fp={w48.Party[0].Fp}, turn={b48.Turn}.");
                w48.Party[0].Fp = 100;
                Wild3ArcanaOutcome escRes = b48.ExecuteArcanaSpell(0, Wild3Catalog.ResolveMediumArcana(9)[2], 0);
                if (!escRes.Succeeded || w48.Party[0].Fp != 95 || b48.Outcome != Wild3BattleOutcome.Escaped)
                    throw new InvalidOperationException($"Escape (#55) mismatch: ok={escRes.Succeeded}, fp={w48.Party[0].Fp}, outcome={b48.Outcome}.");
            }
            // Retail Event VM text control codes (<05>D item name, <0A>D DualShock 2 button, <1E>NNNN chime SFX, <02>D zero preservation, <14> auto-continue)
            // and stride-8 0x002EBEB0 global stage hooks (2001, 2026, 2057, 2061, 2088, 2109, 2130, 2142, 2171, 2175, negative hook normalization)
            {
                var wVm = new Wild3World(Wild3World.RetailFlagCount);
                wVm.Party.Add(new Wild3PartyMember("Virginia", 5, 120, 0, 20, 12, 5));
                wVm.Party.Add(new Wild3PartyMember("Jet", 5, 110, 0, 18, 11, 4) { Hp = 0 }); // KO'd
                var recHost = new RecordingHost();
                var vm = new Wild3EventVm(wVm);
                var mach = vm.Create(recHost, variableCount: 32, instructionBudget: 256);
                var textBytes = new System.Collections.Generic.List<byte>();
                textBytes.Add(0x06);
                textBytes.AddRange(System.Text.Encoding.ASCII.GetBytes("\x1e" + "0170\x17\x06" + "1\x16" + "3\x05" + "1\x16" + "1 x \x02" + "3 (\x02" + "2%): Press \x0a" + "2, \x0a" + "3, \x0a" + "4/\x0a" + "6, \x0a" + "7\x14"));
                textBytes.Add(0x00);
                void EmitHook(short id)
                {
                    textBytes.Add(0x0E);
                    textBytes.Add((byte)(id & 0xFF));
                    textBytes.Add((byte)((id >> 8) & 0xFF));
                }
                EmitHook(2026);
                EmitHook(2130);
                EmitHook(2142);
                EmitHook(2171);
                EmitHook(2175);
                EmitHook(2061);
                textBytes.Add(0x00);

                var prog = new ScriptProgram(Wild3EventVm.Name, "vm-text-hooks", 0x00700000, textBytes.ToArray(), [0], 0);
                mach.Variables[1] = 0;
                mach.Variables[2] = 0;
                mach.Variables[3] = 5;
                mach.Variables[4] = 100;
                mach.Variables[5] = 1024;
                mach.Start(prog, 0);
                mach.Run();
                if (recHost.Messages.Count != 1)
                    throw new InvalidOperationException($"Expected 1 message from text control test, got {recHost.Messages.Count}.");
                string msg = recHost.Messages[0].Text;
                if (msg != "Item #0 x 5 (0%): Press Circle, Cross, L1/R1, R2")
                    throw new InvalidOperationException($"Decoded event text mismatch: got '{msg}'.");
                if (recHost.Sounds.Count < 2 || recHost.Sounds[0].Sound != 170)
                    throw new InvalidOperationException($"Expected <1E>0170 to emit SFX 170 and hook 2130 to emit SFX, got {recHost.Sounds.Count} sounds.");
                if (vm.PendingPreloadStageModule != 0 || vm.PendingPreloadMapSlice != 0)
                    throw new InvalidOperationException($"Hook 2026 preload mismatch: mod={vm.PendingPreloadStageModule}, slice={vm.PendingPreloadMapSlice}.");
                if (mach.Variables[0] != 1)
                    throw new InvalidOperationException($"Hook 2142 expected V[0]=1 when FieldInteractive=true, got {mach.Variables[0]}.");
                if (vm.PlayerFlagBit2)
                    throw new InvalidOperationException("Hook 2171 with V[1]=0 expected PlayerFlagBit2=false.");
                if (mach.Variables[9] != 1)
                    throw new InvalidOperationException($"Hook 2175 for alive Virginia (slot 0) expected V[9]=1, got {mach.Variables[9]}.");
                if (vm.ActorFacing(0) != 1024)
                    throw new InvalidOperationException($"Hook 2061 expected ActorFacing(0)=1024, got {vm.ActorFacing(0)}.");

                var bytes2 = new System.Collections.Generic.List<byte>();
                void EmitHook2(short id) { bytes2.Add(0x0E); bytes2.Add((byte)(id & 0xFF)); bytes2.Add((byte)((id >> 8) & 0xFF)); }
                EmitHook2(2088); // V[1]=1 -> RadarActive=true
                EmitHook2(2175); // V[1]=1 -> Jet is KO -> V[9]=0
                EmitHook2(2171); // V[1]=1 -> PlayerFlagBit2=true
                bytes2.Add(0x00);
                var prog2 = new ScriptProgram(Wild3EventVm.Name, "vm-hooks-2", 0x00700000, bytes2.ToArray(), [0], 0);
                mach.Variables[1] = 1;
                mach.Start(prog2, 0);
                mach.Run();
                if (!vm.RadarActive || mach.Variables[9] != 0 || !vm.PlayerFlagBit2)
                    throw new InvalidOperationException($"Hooks 2088/2175/2171 mismatch: radar={vm.RadarActive}, alive={mach.Variables[9]}, bit2={vm.PlayerFlagBit2}.");

                var bytes3 = new System.Collections.Generic.List<byte>();
                void EmitHook3(short id) { bytes3.Add(0x0E); bytes3.Add((byte)(id & 0xFF)); bytes3.Add((byte)((id >> 8) & 0xFF)); }
                EmitHook3(2088);  // V[1]=2 -> queries RadarActive -> V[0]=1
                EmitHook3(2001);  // FieldInputFlags has 0x00800000 -> clears V[0]=0
                EmitHook3(-2088); // negative hook id normalized to 2088
                EmitHook3(2057);  // clears RadarActive & sets ActiveFieldToolsCleared
                bytes3.Add(0x00);
                var prog3 = new ScriptProgram(Wild3EventVm.Name, "vm-hooks-3", 0x00700000, bytes3.ToArray(), [0], 0);
                vm.FieldInputFlags = 0x00800000;
                mach.Variables[1] = 2;
                mach.Start(prog3, 0);
                mach.Run();
                if (vm.RadarActive || !vm.ActiveFieldToolsCleared || vm.LastStageHook != 2057)
                    throw new InvalidOperationException($"Hooks -2088/2057 mismatch: radar={vm.RadarActive}, cleared={vm.ActiveFieldToolsCleared}.");
            }
            {
                // Retail Monster AI rule engine (0x0021B120), counter-attack engine (0x0021C190), and multi-form boss transition.
                var aiWorld = new Wild3World(32);
                aiWorld.Party.Add(new Wild3PartyMember("Virginia", 15, 500, 30, 12, 12) { Aim = 100, Eva = 0, MaxBullets = 8, Bullets = 8 });
                var actions = new Wild3ActionRecord[12];
                actions[1] = new Wild3ActionRecord(0x00, 0, 0, 2, 0, 0, 2, 1, 0, ActionSubKind: 0, TargetScope: 1); // physical power 2
                actions[2] = new Wild3ActionRecord(0x01, 0, 0, 3, 0, 0, 2, 2, 0, ActionSubKind: 1, TargetScope: 1); // fire magic power 3
                actions[3] = new Wild3ActionRecord(0x00, 0, 0, 4, 0, 0, 2, 3, 0, ActionSubKind: 0, TargetScope: 1); // counter physical power 4
                actions[4] = new Wild3ActionRecord(0x02, 0, 0, 2, 0, 0, 2, 4, 0, ActionSubKind: 1, TargetScope: 1); // ice counter power 2
                var form0 = new Wild3MonsterStats(900, 400, 10, 10, Level: 10, Atp: 25, Dfp: 8, Mag: 20, Mgr: 8, Aim: 80, Eva: 0, Rfx: 10, Actions: [1, 2, 3, 4]);
                var form1 = new Wild3MonsterStats(900, 800, 10, 10, Level: 12, Atp: 40, Dfp: 12, Mag: 35, Mgr: 12, Aim: 90, Eva: 0, Rfx: 15, Actions: [2], FormIndex: 1);
                var aiEnemy = new Wild3Enemy("RuleTester", 400, 25, 8, 10, 10, level: 10, magic: 20, magicDefense: 8, reflex: 10, aim: 100, eva: 0, monsterId: 900)
                {
                    Actions = ["Slash", "FireBreath", "PhysCounter", "IceCounter"],
                    ActionIds = [1, 2, 3, 4],
                    Forms = [form0, form1],
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                        new Wild3MonsterAiRule(1, 2, 100, Wild3MonsterAiCondition.SelfHpPercentRange, 0, 50, Wild3MonsterCounterKind.None, 0, 0),
                        new Wild3MonsterAiRule(2, 3, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnPhysical, 100, 0),
                        new Wild3MonsterAiRule(3, 4, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnElementBit, 0, 0), // Fire bit 0
                    ],
                };
                var aiBattle = new Wild3Battle(1, aiWorld, [aiEnemy], randomSeed: 7, actions: actions);
                // Full HP (100%): SelfHpPercentRange(0..50) false & CounterOnly slots excluded -> must pick slot 0 (Action 1).
                for (int k = 0; k < 6; k++)
                {
                    aiWorld.Party[0].Hp = 500;
                    aiBattle.EnemyTakeTurn(0, 0);
                    if (aiBattle.LastEnemyActionId != 1)
                        throw new InvalidOperationException($"Monster AI at 100% HP must exclude CounterOnly and pick Action #1, got #{aiBattle.LastEnemyActionId}.");
                }
                // Drop to 40% HP: SelfHpPercentRange(0..50) fires -> must pick Action #2 ("FireBreath").
                aiEnemy.Hp = 160;
                aiBattle.EnemyTakeTurn(0, 0);
                if (aiBattle.LastEnemyActionId != 2 || aiBattle.LastEnemyActionName != "FireBreath")
                    throw new InvalidOperationException($"Monster AI at 40% HP did not trigger SelfHpPercentRange rule: got #{aiBattle.LastEnemyActionId} ({aiBattle.LastEnemyActionName}).");

                // Physical attack triggers OnPhysical CounterOnly slot 2 (Action #3) without double-advancing Turn.
                aiWorld.Party[0].Hp = 500;
                aiEnemy.Hp = 400;
                int turnBefore = aiBattle.Turn;
                aiBattle.PartyAttack(0, 0);
                if (aiBattle.LastEnemyCounterActionId != 3 || aiBattle.LastEnemyCounterActionName != "PhysCounter" || aiBattle.Turn != turnBefore + 1)
                    throw new InvalidOperationException($"OnPhysical monster counter mismatch: id={aiBattle.LastEnemyCounterActionId}, name={aiBattle.LastEnemyCounterActionName}, turnDelta={aiBattle.Turn - turnBefore}.");

                // Fire Arcana triggers OnElementBit(0) CounterOnly slot 3 (Action #4).
                aiWorld.Party[0].Fp = 50;
                aiWorld.Party[0].Hp = 500;
                aiBattle.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (aiBattle.LastEnemyCounterActionId != 4 || aiBattle.LastEnemyCounterActionName != "IceCounter")
                    throw new InvalidOperationException($"OnElementBit(Fire) monster counter mismatch: id={aiBattle.LastEnemyCounterActionId}, name={aiBattle.LastEnemyCounterActionName}.");

                // Multi-form boss TransformToForm updates stats, MaxHp, and ActionIds cleanly.
                if (!aiEnemy.TransformToForm(1, refillHp: true) || aiEnemy.CurrentFormIndex != 1 || aiEnemy.MaxHp != 800 || aiEnemy.Hp != 800 || aiEnemy.Attack != 40 || aiEnemy.ActionIds.Count != 1)
                    throw new InvalidOperationException($"Multi-form TransformToForm(1) failed: form={aiEnemy.CurrentFormIndex}, hp={aiEnemy.Hp}/{aiEnemy.MaxHp}, atk={aiEnemy.Attack}.");
            }
            {
                // Retail Gunner's Heaven Arena leagues (SCUS_972.03 0x0029DC80..0x0029DDB8) & Guardian Lord Medium Vitalize (0x0029D7F4).
                var subWorld = new Wild3World(2048);
                subWorld.Gella = 6000;
                var leagues0 = subWorld.GetGunnerLeagues();
                if (leagues0.Count != 3 || !leagues0[0].Unlocked || leagues0[0].Fee != 2000 || !leagues0[0].CanAfford
                    || leagues0[1].Unlocked || leagues0[1].Fee != 5000 || leagues0[2].Unlocked || leagues0[2].Fee != 10000)
                    throw new InvalidOperationException("Initial Gunner's Heaven league table did not match SCUS_972.03 0x29DC80.");
                subWorld[Wild3World.GunnerJourneymanUnlockFlag] = 1;
                subWorld[Wild3World.GunnerMasterUnlockFlag] = 1;
                subWorld.SetItemCount(154, 1); // 0x9A Discount item halves fees via 0x18CF00
                var leagues1 = subWorld.GetGunnerLeagues();
                if (!leagues1[1].Unlocked || leagues1[1].Fee != 2500 || !leagues1[1].CanAfford
                    || !leagues1[2].Unlocked || leagues1[2].Fee != 5000 || !leagues1[2].CanAfford)
                    throw new InvalidOperationException("Discounted/unlocked Gunner's Heaven league table mismatch.");

                // Guardian Lord Medium Vitalize: pair of distinct non-Golden Mediums sets flags 1976 + idx.
                if (subWorld.TryVitalizeMediumPair(0, 0) || subWorld.GoldenMediumTotalCount != 0)
                    throw new InvalidOperationException("TryVitalizeMediumPair must reject identical medium indices.");
                if (!subWorld.TryVitalizeMediumPair(0, 3) || !subWorld.IsMediumGolden(0) || !subWorld.IsMediumGolden(3)
                    || subWorld[Wild3World.GoldenMediumFlagBase + 0] != 1 || subWorld[Wild3World.GoldenMediumFlagBase + 3] != 1
                    || subWorld.GoldenMediumTotalCount != 2)
                    throw new InvalidOperationException("TryVitalizeMediumPair(0, 3) did not set retail Golden Medium flags 1976 & 1979.");
                if (subWorld.TryVitalizeMediumPair(0, 4))
                    throw new InvalidOperationException("TryVitalizeMediumPair must reject already-Golden mediums.");
            }
            {
                // Retail global hooks 2081 (ActiveTool), 2093 (ActorAnim), 2094 (ActorVisible), 2103 (PSS Movie V[0]=81..97).
                var hkWorld = new Wild3World(256);
                hkWorld.CycleActiveTool(1);
                var hkVm = new Wild3EventVm(hkWorld);
                var hkHost = new FlagMapHost();
                var hkMachine = hkVm.Create(hkHost);
                var code = new System.Collections.Generic.List<byte>();
                // OpActorShow(7): 0x17, 7, 0
                code.AddRange([0x17, 0x07, 0x00]);
                // OpActorAnim(7, anim=19, flags=0): 0x15, 7,0, 19,0, 0,0
                code.AddRange([0x15, 0x07, 0x00, 0x13, 0x00, 0x00, 0x00]);
                // V[1] = 7; hook(2093) -> V[0] = 19
                code.AddRange([0x08, 0x10, 0x07, 0x00, 0x13, 0x10, 0x01, 0x00]);
                code.AddRange([0x0E, 0x2D, 0x08]); // 2093 = 0x082D
                // V[2] = V[0]
                code.AddRange([0x08, 0x13, 0x10, 0x00, 0x00, 0x13, 0x10, 0x02, 0x00]);
                // hook(2094) -> V[0] = 1 (actor 7 visible)
                code.AddRange([0x0E, 0x2E, 0x08]); // 2094 = 0x082E
                // V[3] = V[0]
                code.AddRange([0x08, 0x13, 0x10, 0x00, 0x00, 0x13, 0x10, 0x03, 0x00]);
                // OpActorHide(7); hook(2094) -> V[0] = 0; V[4] = V[0]
                code.AddRange([0x18, 0x07, 0x00]);
                code.AddRange([0x0E, 0x2E, 0x08]);
                code.AddRange([0x08, 0x13, 0x10, 0x00, 0x00, 0x13, 0x10, 0x04, 0x00]);
                // hook(2081) -> V[0] = (int)ActiveTool; V[5] = V[0]
                code.AddRange([0x0E, 0x21, 0x08]); // 2081 = 0x0821
                code.AddRange([0x08, 0x13, 0x10, 0x00, 0x00, 0x13, 0x10, 0x05, 0x00]);
                // V[0] = 93 (stop01); hook(2103) -> LastRequestedMovieId = 93
                code.AddRange([0x08, 0x10, 0x5D, 0x00, 0x13, 0x10, 0x00, 0x00]);
                code.AddRange([0x0E, 0x37, 0x08]); // 2103 = 0x0837
                code.Add(0x00); // ret
                var prog = new ScriptProgram(Wild3EventVm.Name, "hook_2081_2093_2094_2103", 0x00700000, code.ToArray(), [0], 0);
                hkMachine.Start(prog, 0);
                hkMachine.Run();
                if (hkMachine.Variables[2] != 19 || hkMachine.Variables[3] != 1 || hkMachine.Variables[4] != 0
                    || hkMachine.Variables[5] != hkWorld.ActiveDrifterRetailToolId || hkVm.LastRequestedMovieId != 93)
                    throw new InvalidOperationException($"Global hooks 2081/2093/2094/2103 mismatch: V2={hkMachine.Variables[2]}, V3={hkMachine.Variables[3]}, V4={hkMachine.Variables[4]}, V5={hkMachine.Variables[5]}, movie={hkVm.LastRequestedMovieId}.");
            }
            {
                // Retail Battle-to-Script Result Contract (SCUS_972.03 0x1769A4, 0x233520, 0x232E14, 0x244320).
                var boWorld = new Wild3World(2500);
                boWorld.Party.Add(new Wild3PartyMember("Virginia", 100, 20, 10, 10, 10, 10));
                boWorld.ApplyRetailBattleOutcome(Wild3BattleOutcome.Victory, turnsElapsed: 7);
                if (boWorld[Wild3World.BattleEndedFlag] != 1
                    || boWorld.ScriptRegisters[Wild3World.BattleResultRegister] != 99
                    || boWorld.ScriptRegisters[Wild3World.BattleTurnsRegister] != 7
                    || boWorld.ScriptRegisters[Wild3World.BattleCountRegister] != 1
                    || boWorld.ScriptRegisters[Wild3World.BattleResetRegister] != 0)
                    throw new InvalidOperationException("ApplyRetailBattleOutcome(Victory) did not match SCUS_972.03 0x233520.");
                boWorld.ApplyRetailBattleOutcome(Wild3BattleOutcome.Defeat, turnsElapsed: 25);
                if (boWorld.ScriptRegisters[Wild3World.BattleResultRegister] != 1
                    || boWorld.ScriptRegisters[Wild3World.BattleCountRegister] != 2)
                    throw new InvalidOperationException("ApplyRetailBattleOutcome(Defeat) did not write V[108]=1.");
                boWorld[Wild3World.GunnerArenaActiveFlag] = 1;
                boWorld.Party[0].Hp = 0;
                boWorld.Party[0].Status = Wild3Status.Poison;
                if (!boWorld.IsGunnerArenaActive)
                    throw new InvalidOperationException("IsGunnerArenaActive did not read Flag[645].");
                boWorld.RestorePartyForGunnerArenaExit();
                if (boWorld.Party[0].Hp != boWorld.Party[0].MaxHp || boWorld.Party[0].Status != Wild3Status.None)
                    throw new InvalidOperationException("RestorePartyForGunnerArenaExit did not restore party HP/status.");

                // OpEffectBattle (0x1C) sets Flag[2043] when mode != 255, skips Flag[2043] when mode == 255.
                var bVm = new Wild3EventVm(boWorld);
                var bHost = new FlagMapHost();
                var bMachine = bVm.Create(bHost);
                var bProg = new ScriptProgram(Wild3EventVm.Name, "op1c_flag2043", 0x00700000, new byte[] { 0x1C, 0x12, 0x00, 0x06, 0x00, 0x00, 0x00 }, [0], 0);
                bMachine.Start(bProg, 0);
                bMachine.Run();
                if (bHost.GetGameValue(Wild3World.BattleStartedFlag) != 1)
                    throw new InvalidOperationException("OpEffectBattle (mode=0) did not set Flag[2043]=1.");
                var bHost255 = new FlagMapHost();
                var bMachine255 = bVm.Create(bHost255);
                var bProg255 = new ScriptProgram(Wild3EventVm.Name, "op1c_mode255", 0x00700000, new byte[] { 0x1C, 0x12, 0x00, 0x06, 0x00, 0xFF, 0x00 }, [0], 0);
                bMachine255.Start(bProg255, 0);
                bMachine255.Run();
                if (bHost255.GetGameValue(Wild3World.BattleStartedFlag) != 0)
                    throw new InvalidOperationException("OpEffectBattle (mode=255) must skip setting Flag[2043].");
            }
            {
                // Retail Field Tool ID mapping (0x002D6478) & World Map Directory flag queries (0x002F0860).
                if (Wild3World.ToRetailToolId(Wild3Tool.Tindercrest) != 0
                    || Wild3World.ToRetailToolId(Wild3Tool.GaleCrest) != 1
                    || Wild3World.ToRetailToolId(Wild3Tool.Boomerang) != 3
                    || Wild3World.ToRetailToolId(Wild3Tool.Radar) != 4
                    || Wild3World.ToRetailToolId(Wild3Tool.Accelerator) != 5
                    || Wild3World.ToRetailToolId(Wild3Tool.Lighter) != 8
                    || Wild3World.ToRetailToolId(Wild3Tool.KramerDolls) != 11
                    || Wild3World.ResolveRetailToolName(Wild3Tool.Lighter) != "Grappling Hook"
                    || Wild3World.ResolveRetailToolName(Wild3Tool.Accelerator) != "Radical Sneakers")
                    throw new InvalidOperationException("Retail Field Tool mapping (0x002D6478) mismatch.");
                var wmWorld = new Wild3World(4096);
                var gobEntry = new Wild3WorldMapEntry(Wild3WorldMapCategory.DungeonOrRuin, 3613, 239, 19, 14, "Gob's Hideout");
                if (wmWorld.IsWorldMapEntryDiscovered(gobEntry))
                    throw new InvalidOperationException("WorldMapEntry should start undiscovered.");
                wmWorld.DiscoverWorldMapEntry(gobEntry);
                wmWorld[239] = 1;
                if (!wmWorld.IsWorldMapEntryDiscovered(gobEntry) || !wmWorld.IsWorldMapEntryCleared(gobEntry))
                    throw new InvalidOperationException("WorldMapEntry discovery/cleared retail flags (3613/239) mismatch.");
            }
            // Retail multi-form boss transitions (SCUS_972.03 0x00243940 / 0x00247F58 / 0x0024A864) and global stage hooks 2068/2096/2100/2108/2173.
            {
                var mfWorld = new Wild3World(256);
                mfWorld.Party.Add(new Wild3PartyMember("Virginia", 500, 120, 40, 30, 20, 20));
                var f0 = new Wild3MonsterStats(63, 200, 10, 10, 1, 40, 20, 20, 10, 20, 10, 20,
                    WeakElement: Wild3Element.Fire, ResistElement: Wild3Element.None,
                    Affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Weak), Actions: [262]);
                var f1 = new Wild3MonsterStats(63, 200, 10, 10, 2, 80, 50, 40, 20, 20, 10, 25,
                    WeakElement: Wild3Element.Ice, ResistElement: Wild3Element.Fire,
                    Affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Resist, Ice: Wild3Affinity.Weak), Actions: [211, 389]);
                var f2 = new Wild3MonsterStats(63, 200, 10, 10, 3, 110, 60, 55, 25, 20, 10, 30,
                    WeakElement: Wild3Element.Thunder, ResistElement: Wild3Element.Ice,
                    Affinities: new Wild3ElementAffinities(Ice: Wild3Affinity.Resist, Thunder: Wild3Affinity.Weak), Actions: [211, 389]);
                var boss = new Wild3Enemy("Goldrake", 200, 40, 20, 10, 10, 1, 20, 10, 20, 20, 10,
                    weakElement: Wild3Element.Fire, resistElement: Wild3Element.None, affinities: f0.Affinities, monsterId: 63)
                {
                    Forms = [f0, f1, f2],
                    ActionIds = [262],
                };
                var mfBattle = new Wild3Battle(63, mfWorld, [boss], randomSeed: 7, isBossBattle: true);
                boss.Hp = 95; // attack drops below 50% HP -> Form 1 (0x00247F58)
                mfBattle.PartyAttack(0, 0);
                if (boss.CurrentFormIndex != 1 || boss.Attack != 80 || boss.WeakElement != Wild3Element.Ice || boss.Affinities.Fire != Wild3Affinity.Resist || mfBattle.LastTransformedFormIndex != 1)
                    throw new InvalidOperationException($"HP-threshold Form 0->1 shift failed: form={boss.CurrentFormIndex}, atp={boss.Attack}, weak={boss.WeakElement}, fire={boss.Affinities.Fire}.");
                boss.Hp = 45; // attack drops below 25% HP -> Form 2
                mfBattle.PartyAttack(0, 0);
                if (boss.CurrentFormIndex != 2 || boss.Attack != 110 || boss.WeakElement != Wild3Element.Thunder || mfBattle.LastTransformedFormIndex != 2)
                    throw new InvalidOperationException($"HP-threshold Form 1->2 shift failed: form={boss.CurrentFormIndex}, atp={boss.Attack}, weak={boss.WeakElement}.");

                // Action-triggered shell toggle (#724 Shelter Charge / #334 Scissors Attack, 0x0024A864 xori 1).
                var actions = new Wild3ActionRecord[750];
                actions[334] = new Wild3ActionRecord(334, 0, 0, 0, 0, 0, 2, 10, 0, 0, 0, 0, 1);
                actions[426] = new Wild3ActionRecord(426, 0, 0, 0, 0, 2, 2, 0, 0, 0, 0, 0, 6);
                actions[724] = new Wild3ActionRecord(724, 0, 0, 0, 0, 0, 2, 10, 0, 0, 0, 0, 1);
                var sf0 = new Wild3MonsterStats(199, 730, 0, 0, 10, 100, 999, 100, 50, 20, 10, 20, Actions: [724]);
                var sf1 = new Wild3MonsterStats(199, 730, 0, 0, 10, 100, 0, 100, 50, 20, 10, 20, Actions: [334]);
                var decarabia = new Wild3Enemy("Decarabia", 730, 100, 999, 0, 0, 10, 100, 50, 20, 20, 10, monsterId: 199)
                {
                    Forms = [sf0, sf1],
                    ActionIds = [724],
                };
                var shellBattle = new Wild3Battle(199, mfWorld, [decarabia], randomSeed: 3, actions: actions);
                decarabia.Hp = 500;
                shellBattle.EnemyTakeTurn(0, 0); // executes #724 -> toggles Form 0 -> Form 1 (DFP 999 -> 0) preserving HP 500
                if (decarabia.CurrentFormIndex != 1 || decarabia.Defense != 0 || decarabia.Hp != 500)
                    throw new InvalidOperationException($"Shelter Charge (#724) form toggle failed: form={decarabia.CurrentFormIndex}, dfp={decarabia.Defense}, hp={decarabia.Hp}.");
                shellBattle.EnemyTakeTurn(0, 0); // executes #334 -> toggles Form 1 -> Form 0 (DFP 0 -> 999) preserving HP 500
                if (decarabia.CurrentFormIndex != 0 || decarabia.Defense != 999 || decarabia.Hp != 500)
                    throw new InvalidOperationException($"Scissors Attack (#334) form toggle failed: form={decarabia.CurrentFormIndex}, dfp={decarabia.Defense}, hp={decarabia.Hp}.");

                // Global stage hooks 2068 (actor facing), 2096 (drifter anim), 2100 (visibility bit), 2108 (no-op), 2173 (actor moving).
                var hVm = new Wild3EventVm(mfWorld);
                var hHost = new FlagMapHost();
                var hMachine = hVm.Create(hHost);
                // OpFace(0, 1024): 0x1A, 0,0, 0x00,0x04; OpActorAnim(2, 47, 0): 0x15, 2,0, 47,0, 0,0; V[1]=-1; Hook 2068 -> V[0]=1024;
                // V[2]=V[0]; V[1]=-102; Hook 2096 -> V[0]=47; V[3]=V[0]; V[1]=5; V[2]=1; Hook 2100; Hook 2108; Hook 2173 -> V[0]=1.
                var hCode = new System.Collections.Generic.List<byte>();
                hCode.AddRange([0x0E, 0x0D, 0x08]); // Hook 2061: face actor V[1]=0 to V[5]=1024
                hCode.AddRange([0x15, 0x02, 0x00, 0x2F, 0x00, 0x00, 0x00]); // OpActorAnim actor 2 -> 47
                hCode.AddRange([0x08, 0x10, 0xFF, 0xFF, 0x13, 0x10, 0x01, 0x00]); // V[1] = -1
                hCode.AddRange([0x0E, 0x14, 0x08]); // Hook 2068 (V[1] = -1 -> active player facing)
                hCode.Add(0x00);
                var hProg = new ScriptProgram(Wild3EventVm.Name, "hook2068", 0x00700000, hCode.ToArray(), [0], 0);
                hMachine.Variables[1] = 0;
                hMachine.Variables[5] = 1024;
                hMachine.Start(hProg, 0);
                hMachine.Run();
                if (hMachine.Variables[0] != 1024)
                    throw new InvalidOperationException($"Hook 2068 did not read active player facing 1024: V[0]={hMachine.Variables[0]}.");

                var hProg2 = new ScriptProgram(Wild3EventVm.Name, "hook2096", 0x00700000, new byte[] { 0x0E, 0x30, 0x08, 0x00 }, [0], 0);
                hMachine.Variables[0] = 0;
                hMachine.Variables[1] = -102; // drifter 2 (-100 - (-102) = 2)
                hMachine.Start(hProg2, 0);
                hMachine.Run();
                if (hMachine.Variables[0] != 47)
                    throw new InvalidOperationException($"Hook 2096 did not read drifter 2 anim 47: V[0]={hMachine.Variables[0]}.");

                var hProg3 = new ScriptProgram(Wild3EventVm.Name, "hook2100_2173", 0x00700000, new byte[] { 0x0E, 0x34, 0x08, 0x0E, 0x3C, 0x08, 0x0E, 0x7D, 0x08, 0x00 }, [0], 0);
                hVm.SetActorMoving(5, true);
                hMachine.Variables[0] = 0;
                hMachine.Variables[1] = 5;
                hMachine.Variables[2] = 1;
                hMachine.Start(hProg3, 0);
                hMachine.Run();
                if (!hVm.IsActorVisible(5) || hMachine.Variables[0] != 1)
                    throw new InvalidOperationException($"Hooks 2100/2108/2173 mismatch: vis={hVm.IsActorVisible(5)}, V[0]={hMachine.Variables[0]}.");
            }
                        // SaveVersion 27 round-trip: 4096-cell Filgaia World Map bitfield (0x66A9D0) and 4-slot script party roster.
            {
                var w27 = new Wild3World(32);
                w27.Party.Add(new Wild3PartyMember("Virginia", 5, 220, 0, 22, 14) { Drifter = 0 });
                w27.Party.Add(new Wild3PartyMember("Jet", 5, 240, 0, 26, 15) { Drifter = 1 });
                w27.Party.Add(new Wild3PartyMember("Clive", 5, 260, 0, 28, 17) { Drifter = 2 });
                w27.Party.Add(new Wild3PartyMember("Gallows", 5, 250, 0, 20, 16) { Drifter = 3 });
                for (int c = 0; c < 2048; c++) w27.MarkWorldMapCellExplored(c);
                w27.SetScriptPartyRoster(0, 2, -1, -1);
                w27.SetActiveLeaderByDrifterId(2, requireInParty: true);
                byte[] saved27 = w27.SaveToBytes();
                var loaded27 = new Wild3World(32);
                loaded27.LoadFromBytes(saved27);
                if (loaded27.ExploredWorldMapCellCount != 2048 || loaded27.WorldMapExplorationPercent != 50)
                    throw new InvalidOperationException($"Save v27 world-map bitfield round-trip failed: cells={loaded27.ExploredWorldMapCellCount}, pct={loaded27.WorldMapExplorationPercent}.");
                if (loaded27.GetScriptPartyRoster() != (2, 0, 2, -1, -1))
                    throw new InvalidOperationException($"Save v27 script party roster round-trip failed: {loaded27.GetScriptPartyRoster()}.");
            }

            // Retail BTL/BTLMON.BIN sub-block 7 enemy vulnerability rates (PickpocketRate, FallenRate, AimDownRate, EvaDownRate,
            // and all 9 status ailment rates + Curse doubling) and live incapacitated/Disease/Poison/Glass combat rules.
            {
                var wv = new Wild3World(32);
                wv.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 30, 10) { Aim = 100, Fp = 100 });
                var immuneFoe = new Wild3Enemy("Iron Guard", 400, 20, 5, 10, 10, eva: 50, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100)
                {
                    LifedrainRate = 0,
                    FallenRate = 0,
                    AimDownRate = 0,
                    EvaDownRate = 0,
                    PoisonRate = 0,
                    DiseaseRate = 0,
                    ParalysisRate = 0,
                    GlassRate = 0,
                };
                var vulnFoe = new Wild3Enemy("Soft Slime", 320, 20, 5, 10, 10, eva: 80, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100)
                {
                    LifedrainRate = 100,
                    FallenRate = 50,
                    AimDownRate = 100,
                    EvaDownRate = 100,
                    PoisonRate = 100,
                    DiseaseRate = 100,
                    SleepRate = 100,
                    ParalysisRate = 100,
                    GlassRate = 100,
                    AmnesiaRate = 100,
                };
                var bv = new Wild3Battle(1, wv, [immuneFoe, vulnFoe]);
                // SCUS_972.03 0x00208DF0: Pickpocket rolls StealRate directly and is NOT gated by BTLMON +0x76 (which is Action #70 LifedrainRate at 0x0020E4AC).
                if (bv.PartySteal(0, 0) != Wild3ItemIds.HealBerry || !immuneFoe.Stolen)
                    throw new InvalidOperationException("Pickpocket (0x208DF0) must ignore BTLMON +0x76 LifedrainRate.");
                if (bv.PartySteal(0, 1) != Wild3ItemIds.HealBerry || !vulnFoe.Stolen)
                    throw new InvalidOperationException("Pickpocket failed to steal from enemy with StealRate == 100.");
                wv.Party[0].Magic = 60; wv.Party[0].Fp = 100;
                if (bv.PartyLifeDrain(0, 0, 16) != 0)
                    throw new InvalidOperationException("LifedrainRate == 0 (+0x76, 0x0020E4AC) must block Action #70 Lifedrain.");
                if (bv.PartyLifeDrain(0, 1, 16) <= 0)
                    throw new InvalidOperationException("LifedrainRate == 100 (+0x76, 0x0020E4AC) failed to land Action #70 Lifedrain.");
                if (Wild3Battle.RetailVanishChance(100, immuneFoe, isBoss: false) != 0)
                    throw new InvalidOperationException("FallenRate == 0 must yield 0% Vanish chance (SCUS_972.03 0x002099DC).");
                if (Wild3Battle.RetailVanishChance(100, vulnFoe, isBoss: false) != 50)
                    throw new InvalidOperationException($"FallenRate == 50 expected 50% Vanish chance, got {Wild3Battle.RetailVanishChance(100, vulnFoe, false)}.");
                vulnFoe.Cursed = true;
                if (Wild3Battle.RetailVanishChance(100, vulnFoe, isBoss: false) != 100)
                    throw new InvalidOperationException("Curse must double non-zero FallenRate (50% -> 100%) on Vanish.");
                if (bv.PartyAimDownArcana(0, 0) || immuneFoe.AimHalved || !bv.PartyAimDownArcana(0, 1) || !vulnFoe.AimHalved)
                    throw new InvalidOperationException("PartyAimDownArcana did not honor BTLMON.BIN AimDownRate.");
                if (bv.PartyEvaDownArcana(0, 0) || immuneFoe.EvaHalved || !bv.PartyEvaDownArcana(0, 1) || !vulnFoe.EvaHalved)
                    throw new InvalidOperationException("PartyEvaDownArcana did not honor BTLMON.BIN EvaDownRate.");
                if (bv.TryInflictEnemyStatus(0, Wild3Status.Poison) || bv.TryInflictEnemyStatus(0, Wild3Status.Disease) || bv.TryInflictEnemyStatus(0, Wild3Status.Paralysis))
                    throw new InvalidOperationException("TryInflictEnemyStatus must respect 0% BTLMON.BIN status rates.");
                if (!bv.TryInflictEnemyStatus(1, Wild3Status.Sleep) || !vulnFoe.Asleep)
                    throw new InvalidOperationException("TryInflictEnemyStatus(Sleep) failed to sync Wild3Enemy.Asleep.");
                int hpBeforeSleepTurn = wv.Party[0].Hp;
                if (bv.EnemyTakeTurn(1, 0) != 0 || wv.Party[0].Hp != hpBeforeSleepTurn)
                    throw new InvalidOperationException("Sleeping enemy did not skip its turn in EnemyTakeTurn.");
                if (!bv.TryInflictEnemyStatus(1, Wild3Status.Poison) || !bv.TryInflictEnemyStatus(1, Wild3Status.Disease))
                    throw new InvalidOperationException("TryInflictEnemyStatus(Poison/Disease) failed on 100%-vulnerable enemy.");
                int hpBeforePoison = vulnFoe.Hp;
                bv.EnemyTakeTurn(1, 0);
                int expectedPoisonDiseaseTick = Wild3Battle.RetailPoisonTickDamage(vulnFoe.MaxHp, hasDisease: true);
                if (hpBeforePoison - vulnFoe.Hp != expectedPoisonDiseaseTick)
                    throw new InvalidOperationException($"Poison+Disease enemy end-of-turn tick expected {expectedPoisonDiseaseTick}, got {hpBeforePoison - vulnFoe.Hp}.");
                if (bv.EnemyRegenerate(1, 20) != 0)
                    throw new InvalidOperationException("Diseased enemy must not heal via EnemyRegenerate.");
                Wild3MonsterAiContext aiCtx = bv.BuildMonsterAiContext(1);
                if (aiCtx.SelfHasStatusId?.Invoke(1) != true || aiCtx.SelfHasStatusId?.Invoke(2) != true || aiCtx.SelfHasStatusId?.Invoke(3) != true || aiCtx.AllyHasStatusId?.Invoke(2) != true)
                    throw new InvalidOperationException("BuildMonsterAiContext SelfHasStatusId/AllyHasStatusId must report all retail enemy status IDs (Disease=1, Poison=2, Sleep=3).");
                vulnFoe.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Absorb);
                int hpBeforeAbsorb = vulnFoe.Hp;
                bv.PartyArcana(0, 1, fpCost: 0, element: Wild3Element.Fire);
                if (vulnFoe.Hp > hpBeforeAbsorb)
                    throw new InvalidOperationException("Diseased enemy must not heal from elemental Absorb.");
                string tags = bv.FormatEnemyStateTags(1);
                if (!tags.Contains("[AIM-]") || !tags.Contains("[EVA-]") || !tags.Contains("[CURSE]") || !tags.Contains("[SLP]") || !tags.Contains("[PSN]") || !tags.Contains("[DIS]"))
                    throw new InvalidOperationException($"FormatEnemyStateTags missing active enemy debuff/status tags: '{tags}'.");
                if (!bv.TryInflictEnemyStatus(1, Wild3Status.Glass))
                    throw new InvalidOperationException("TryInflictEnemyStatus(Glass) failed on 100%-vulnerable enemy.");
                bv.PartyAttack(0, 1);
                if (vulnFoe.Alive)
                    throw new InvalidOperationException("Physical hit on Glass-afflicted enemy with 100% effective FallenRate did not shatter it.");
            }

            // Retail ExecuteQueuedRound Item/Mystic parity (Gems, Carrots, Cards, Ambrosia, Remedies, TeleportOrb) & PartyMystic AoE Gems/Carrots.
            {
                var wm = new Wild3World(32);
                wm.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 0, 60, 10) { Fp = 100 });
                wm.Party.Add(new Wild3PartyMember("Jet", 20, 400, 0, 40, 10) { Fp = 20 });
                wm.Party[0].Status = Wild3Status.Poison;
                wm.Party[1].Hp = 0;
                wm.SetItemCount(Wild3ItemIds.Antidote, 2);
                wm.SetItemCount(Wild3ItemIds.MiniCarrot, 3);
                wm.SetItemCount(Wild3ItemIds.LuckyCard, 2);
                wm.SetItemCount(Wild3ItemIds.GellaCard, 2);
                wm.SetItemCount(Wild3ItemIds.Ambrosia, 2);
                wm.SetItemCount(Wild3ItemIds.TeleportOrb, 2);
                wm.SetItemCount(100, 2); // Fire Gem
                var e1 = new Wild3Enemy("Gob A", 40, 10, 5, 10, 10, magicDefense: 0);
                var e2 = new Wild3Enemy("Gob B", 40, 10, 5, 10, 10, magicDefense: 0);
                e1.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                e2.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                var bm = new Wild3Battle(1, wm, [e1, e2]);
                // ExecuteQueuedRound Item: Antidote cures Poison on member 0
                bm.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.Antidote)]);
                if (wm.Party[0].Status.HasFlag(Wild3Status.Poison) || wm.GetItemCount(Wild3ItemIds.Antidote) != 1)
                    throw new InvalidOperationException("ExecuteQueuedRound Item(Antidote) failed to cure Poison.");
                // ExecuteQueuedRound Item: Ambrosia revives Jet + heals full party
                bm.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.Ambrosia)]);
                if (wm.Party[1].Hp != wm.Party[1].MaxHp || wm.GetItemCount(Wild3ItemIds.Ambrosia) != 1)
                    throw new InvalidOperationException("ExecuteQueuedRound Item(Ambrosia) failed to revive fallen ally.");
                // ExecuteQueuedRound Item: LuckyCard & GellaCard
                bm.ExecuteQueuedRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.LuckyCard),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.GellaCard),
                ]);
                if (!bm.LuckyCardActive || !bm.GellaCardActive)
                    throw new InvalidOperationException("ExecuteQueuedRound Item(LuckyCard/GellaCard) did not activate multipliers.");
                // PartyMystic MiniCarrot boosts FP across all living allies
                wm.Party[0].Fp = 50; wm.Party[1].Fp = 10;
                int mysticFp = bm.PartyMystic(0, Wild3ItemIds.MiniCarrot, 25);
                if (mysticFp < 50 || wm.Party[1].Fp < 35)
                    throw new InvalidOperationException($"PartyMystic(MiniCarrot) failed to boost party FP: gained={mysticFp}, jetFp={wm.Party[1].Fp}.");
                // PartyMystic Fire Gem hits all living enemies and triggers Victory
                wm.Party[0].Fp = 50;
                int mysticGemDmg = bm.PartyMystic(0, 100, 25);
                if (mysticGemDmg <= 0 || bm.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"PartyMystic(Fire Gem) expected AoE Victory, got dmg={mysticGemDmg}, outcome={bm.Outcome}.");
                // ExecuteQueuedRound Item: TeleportOrb escapes non-boss battle
                var e3 = new Wild3Enemy("Gob C", 100, 10, 5, 10, 10);
                var bmEsc = new Wild3Battle(2, wm, [e3]);
                bmEsc.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.TeleportOrb)]);
                if (bmEsc.Outcome != Wild3BattleOutcome.Escaped || wm.GetItemCount(Wild3ItemIds.TeleportOrb) != 1)
                    throw new InvalidOperationException($"ExecuteQueuedRound Item(TeleportOrb) failed to escape: outcome={bmEsc.Outcome}.");
            }

            // Retail Per-Drifter Battle Results (LastBaseExp + LastBonusMultiplierPerMember + LastGainedExpPerMember),
            // Formation Action Order (RFX Order vs Manual + SaveVersion 27 persistence), and Sandcraft Crew Stations.
            {
                var wf = new Wild3World(256);
                wf.Party.Clear();
                wf.Party.Add(new Wild3PartyMember("Virginia", 5, 300, 30, 15, 20, maxBullets: 8) { Rfx = 30, ExpBoostRank = 2 }); // x1.2 (+0.2x)
                wf.Party.Add(new Wild3PartyMember("Jet", 5, 300, 30, 15, 20, maxBullets: 4) { Rfx = 70 }); // fastest RFX, x1.0
                wf.Party.Add(new Wild3PartyMember("Clive", 5, 300, 30, 15, 20, maxBullets: 2) { Rfx = 15, Hp = 0 }); // KO'd -> x0.0, 0 EXP
                wf.Party.Add(new Wild3PartyMember("Gallows", 5, 300, 30, 15, 20, maxBullets: 6) { Rfx = 25, Status = Wild3Status.Amnesia }); // Amnesia -> x0.0, 0 EXP

                // Manual vs RFX Order turn sequence (preserving enemy RFX interleaving & Accelerator)
                var eMid = new Wild3Enemy("Gob", 10, 10, 5, 20, 100, level: 5, reflex: 50, monsterId: 1);
                var bOrder = new Wild3Battle(1, wf, [eMid]);
                wf.BattleManualActionOrder = false;
                var rfxOrd = bOrder.GetTurnOrder();
                if (!rfxOrd[0].IsParty || rfxOrd[0].Index != 1 || rfxOrd[1].IsParty)
                    throw new InvalidOperationException($"RFX Order expected Jet(70) then Enemy(50), got {rfxOrd[0].Name} then {rfxOrd[1].Name}.");
                wf.BattleManualActionOrder = true;
                var manOrd = bOrder.GetTurnOrder();
                // SCUS_972.03 0x00150A5C..0x00150B74: Virginia(30, rank 0) clamps Jet(70, rank 1) to 29 -> Enemy(50) -> Virginia(30) -> Jet(29)
                if (manOrd[0].IsParty || !manOrd[1].IsParty || manOrd[1].Index != 0 || !manOrd[2].IsParty || manOrd[2].Index != 1)
                    throw new InvalidOperationException($"Manual Order (0x00150A5C) expected Enemy -> Virginia -> Jet, got {string.Join(", ", manOrd.Select(a => a.Name))}.");

                // Save round-trip preserves BattleManualActionOrder without breaking SaveVersion 27
                byte[] savedBytes = wf.SaveToBytes();
                var wf2 = new Wild3World(256);
                wf2.LoadFromBytes(savedBytes);
                if (!wf2.BattleManualActionOrder)
                    throw new InvalidOperationException("Wild3World.BattleManualActionOrder did not survive save round-trip.");

                // Sandcraft crew station rotation remains bijective and drives AvailableVehicleActions
                wf.UnlockTransport(Wild3Transport.Sandcraft);
                wf.SetTransport(Wild3Transport.Sandcraft);
                var bSand = new Wild3Battle(2, wf, [new Wild3Enemy("Garpike", 50, 10, 5, 10, 50, 10, monsterId: 1)]);
                if (wf.GetSandcraftStationName(0) != "Helmsman" || bSand.AvailableVehicleActions(0)[0] != 94)
                    throw new InvalidOperationException("Default Sandcraft slot 0 should be Helmsman (94..96).");
                wf.CycleSandcraftStation(0); // swaps Virginia -> Harpooner, Jet -> Helmsman
                if (wf.GetSandcraftStationName(0) != "Harpooner" || wf.GetSandcraftStationName(1) != "Helmsman"
                    || bSand.AvailableVehicleActions(0)[0] != 97 || bSand.AvailableVehicleActions(1)[0] != 94)
                    throw new InvalidOperationException("CycleSandcraftStation did not swap stations and vehicle action lists cleanly.");

                // Per-Drifter Battle Results (LastBaseExp, LastBonusMultiplierPerMember, LastGainedExpPerMember)
                wf.SetTransport(Wild3Transport.Foot);
                var eKill = new Wild3Enemy("Gob", 1, 10, 0, 10, 100, 20, monsterId: 1);
                var bRes = new Wild3Battle(3, wf, [eKill]);
                bRes.RecordPersonalSkillActivation(0, 22); // +0.1x for Virginia -> total x1.3 (1.0 + 0.2 ExpBoost + 0.1 PS)
                bRes.PartyAttack(0, 0);
                if (bRes.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException("Expected victory for per-Drifter Results contract.");
                if (bRes.LastBaseExp != 100 || bRes.LastBonusMultiplierPerMember.Count != 4
                    || Math.Abs(bRes.LastBonusMultiplierPerMember[0] - 1.3f) > 0.01f
                    || Math.Abs(bRes.LastBonusMultiplierPerMember[1] - 1.0f) > 0.01f
                    || Math.Abs(bRes.LastBonusMultiplierPerMember[2] - 0.0f) > 0.01f
                    || Math.Abs(bRes.LastBonusMultiplierPerMember[3] - 0.0f) > 0.01f
                    || bRes.LastGainedExpPerMember[0] != 130 || bRes.LastGainedExpPerMember[1] != 100
                    || bRes.LastGainedExpPerMember[2] != 0 || bRes.LastGainedExpPerMember[3] != 0)
                    throw new InvalidOperationException($"Per-Drifter Results mismatch: base={bRes.LastBaseExp} mults=[{string.Join(",", bRes.LastBonusMultiplierPerMember)}] exps=[{string.Join(",", bRes.LastGainedExpPerMember)}].");
            }

            // Retail Post-Battle Treasure Chest contract (SCUS_972.03 0x002319B0..0x00232904, 0x004DBA90):
            // Disarm (#57), Booby (HP halve), Poison gas, Energy drain (VIT), Exploded (destroys loot), and Leave.
            {
                // 1) Guaranteed Disarm (Luck Best + DisarmRank 3 => threshold 7 >= max roll 7)
                var wDisarm = new Wild3World(256);
                wDisarm.Party.Clear();
                wDisarm.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { Luck = Wild3Luck.Best, DisarmRank = 3 });
                var eDrop1 = new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100);
                var bDisarm = new Wild3Battle(2, wDisarm, [eDrop1], randomSeed: 7, chestTrapId: 0, chestTrapRate: 100);
                bDisarm.PartyAttack(0, 0);
                if (!bDisarm.HasPendingBattleChest)
                    throw new InvalidOperationException("Expected HasPendingBattleChest=true for 100% drop + 100% trap rate non-boss battle.");
                Wild3BattleChestOutcome oDisarm = bDisarm.ResolveBattleChest(open: true);
                if (!oDisarm.Opened || !oDisarm.Disarmed || oDisarm.AwardedItems.Count != 1 || wDisarm.Party[0].Hp != 400)
                    throw new InvalidOperationException($"Disarmed battle chest failed: {oDisarm}.");

                // 2) Leave forfeits dropped items cleanly
                var wLeave = new Wild3World(256);
                wLeave.Party.Clear();
                wLeave.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20));
                int berriesBefore = wLeave.GetItemCount(Wild3ItemIds.HealBerry);
                var bLeave = new Wild3Battle(2, wLeave, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: 3, chestTrapId: 0, chestTrapRate: 100);
                bLeave.PartyAttack(0, 0);
                Wild3BattleChestOutcome oLeave = bLeave.ResolveBattleChest(open: false);
                if (oLeave.Opened || bLeave.DroppedItems.Count != 0 || wLeave.GetItemCount(Wild3ItemIds.HealBerry) != berriesBefore)
                    throw new InvalidOperationException($"Leaving battle chest did not forfeit drops cleanly: {oLeave}.");

                // 3) Exploded trap (trapId=11, SCUS_972.03 0x00232160 -> 0x00231670) destroys dropped items with 0 HP damage when Disarm fails
                bool sawExploded = false;
                for (int seed = 1; seed <= 30 && !sawExploded; seed++)
                {
                    var wExp = new Wild3World(256);
                    wExp.Party.Clear();
                    wExp.Party.Add(new Wild3PartyMember("Virginia", 10, 401, 40, 20, 20) { Luck = Wild3Luck.Worst, DisarmRank = 0 });
                    int before = wExp.GetItemCount(Wild3ItemIds.HealBerry);
                    var bExp = new Wild3Battle(2, wExp, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: seed, chestTrapId: 11, chestTrapRate: 100);
                    bExp.PartyAttack(0, 0);
                    Wild3BattleChestOutcome oExp = bExp.ResolveBattleChest(open: true);
                    if (!oExp.Disarmed)
                    {
                        if (!oExp.Exploded || oExp.DamageDealt != 0 || wExp.Party[0].Hp != 401 || bExp.DroppedItems.Count != 0 || wExp.GetItemCount(Wild3ItemIds.HealBerry) != before)
                            throw new InvalidOperationException($"Exploded battle chest (trapId=11, 0x00231670) contract failed: {oExp}, hp={wExp.Party[0].Hp}.");
                        sawExploded = true;
                    }
                }
                if (!sawExploded) throw new InvalidOperationException("Failed to exercise untrapped Exploded battle chest within 30 seeds.");

                // 4) Poison gas (trapId=2) & Energy drain (trapId=10)
                bool sawPoison = false, sawDrain = false;
                for (int seed = 1; seed <= 30 && (!sawPoison || !sawDrain); seed++)
                {
                    if (!sawPoison)
                    {
                        var wp = new Wild3World(256); wp.Party.Clear();
                        wp.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { Luck = Wild3Luck.Worst, DisarmRank = 0 });
                        var bp = new Wild3Battle(2, wp, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: seed, chestTrapId: 2, chestTrapRate: 100);
                        bp.PartyAttack(0, 0);
                        var op = bp.ResolveBattleChest(open: true);
                        if (!op.Disarmed) { if (!op.InflictedStatus.HasFlag(Wild3Status.Poison) || !wp.Party[0].Status.HasFlag(Wild3Status.Poison)) throw new InvalidOperationException($"Poison gas trap failed: {op}."); sawPoison = true; }
                    }
                    if (!sawDrain)
                    {
                        var wd = new Wild3World(256) { ExperienceTable = [7, 26, 63, 124, 215, 342, 511, 728, 999, 1463] }; wd.Party.Clear();
                        wd.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { Luck = Wild3Luck.Worst, DisarmRank = 0, Vit = 80, Experience = 1200 });
                        var bd = new Wild3Battle(2, wd, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: seed, chestTrapId: 10, chestTrapRate: 100);
                        bd.PartyAttack(0, 0);
                        var od = bd.ResolveBattleChest(open: true);
                        // SCUS_972.03 0x0023210C..0x0023215C: Trap 10 resets opener EXP to 0x4DBB2C[10]=999 (does NOT drain VIT).
                        if (!od.Disarmed) { if (wd.Party[0].Experience != 999 || od.ExpDrained <= 0 || wd.Party[0].Vit != 80) throw new InvalidOperationException($"Energy drain trap (0x0023210C) failed: {od}, exp={wd.Party[0].Experience}, vit={wd.Party[0].Vit}."); sawDrain = true; }
                    }
                }
                if (!sawPoison || !sawDrain) throw new InvalidOperationException("Failed to exercise Poison/Energy drain battle chest traps.");
            }

            // Retail Auto Battle & Tactics (SCUS_972.03 0x002E3594..0x002E35AC): All-out Attack, Balanced Attack per-Drifter tactics, and Save v28 persistence.
            {
                var wAuto = new Wild3World(256);
                wAuto.Party.Clear();
                wAuto.Party.Add(new Wild3PartyMember("Virginia", 15, 600, 45, 25, 25) { Fp = 30, Bullets = 6, MaxBullets = 6 });
                wAuto.Party.Add(new Wild3PartyMember("Jet", 15, 600, 50, 25, 28) { Fp = 0, Bullets = 0, MaxBullets = 4 });
                wAuto.Party.Add(new Wild3PartyMember("Clive", 15, 600, 60, 30, 18) { Fp = 100, Bullets = 0, MaxBullets = 2 });
                wAuto.Party.Add(new Wild3PartyMember("Gallows", 15, 600, 40, 25, 22) { Fp = 30, Bullets = 4, MaxBullets = 4 });
                wAuto.Party[0].SetMediumSlot(0, 0); // Schturdark (Water/Heal)
                wAuto.Party[3].SetMediumSlot(0, 1); // Moor Gault (Fire/Cremate)
                wAuto.SetItemCount(Wild3ItemIds.HealBerry, 3);
                wAuto.AutoBattleEnabled = true;
                wAuto.AutoBattleMode = Wild3AutoBattleMode.AllOutAttack;
                var eWeakFire = new Wild3Enemy("IceGolem", 10, 500, 10, 20, 15, weakElement: Wild3Element.Fire, resistElement: Wild3Element.Water);
                var eLow = new Wild3Enemy("Gob", 5, 80, 5, 10, 10);
                var bAuto = new Wild3Battle(2, wAuto, [eWeakFire, eLow], randomSeed: 7);
                wAuto.Party[0].Fp = 30; wAuto.Party[1].Fp = 0; wAuto.Party[2].Fp = 100; wAuto.Party[3].Fp = 30;
                var planAllOut = bAuto.PlanAutoBattleRound();
                if (planAllOut.Count != 4
                    || planAllOut[0] is not { Kind: Wild3BattleCommandKind.Attack, TargetIndex: 1 }
                    || planAllOut[1] is not { Kind: Wild3BattleCommandKind.Reload }
                    || planAllOut[2] is not { Kind: Wild3BattleCommandKind.FinestArts, TargetIndex: 1 }
                    || planAllOut[3] is not { Kind: Wild3BattleCommandKind.Attack, TargetIndex: 1 })
                    throw new InvalidOperationException($"All-out Attack Auto Battle plan mismatch: {string.Join(", ", planAllOut)}.");

                wAuto.AutoBattleMode = Wild3AutoBattleMode.BalancedAttack;
                wAuto.SetAutoBattleTactic(0, Wild3AutoBattleTactic.HealSupport);
                wAuto.SetAutoBattleTactic(1, Wild3AutoBattleTactic.Guard);
                wAuto.SetAutoBattleTactic(2, Wild3AutoBattleTactic.ForceAbility);
                wAuto.SetAutoBattleTactic(3, Wild3AutoBattleTactic.Arcana);
                wAuto.Party[1].Hp = 200; // < 65% HP triggers Virginia HealSupport
                wAuto.Party[2].Bullets = 2; // Clive LockOn (25 FP, bullets >= 1)
                var planBal = bAuto.PlanAutoBattleRound();
                if (planBal.Count != 4
                    || planBal[0].Kind is not (Wild3BattleCommandKind.MediumArcana or Wild3BattleCommandKind.Mystic or Wild3BattleCommandKind.Item)
                    || planBal[1].Kind != Wild3BattleCommandKind.Guard
                    || planBal[2].Kind != Wild3BattleCommandKind.LockOn
                    || planBal[3] is not { Kind: Wild3BattleCommandKind.MediumArcana, TargetIndex: 0 })
                    throw new InvalidOperationException($"Balanced Attack Auto Battle plan mismatch: {string.Join(", ", planBal)}.");

                // ClearAutoBattleTactic (Delete) & Save v28 roundtrip
                wAuto.CycleSandcraftStation(0);
                byte[] save28 = wAuto.SaveToBytes();
                var wLoaded28 = new Wild3World(256);
                wLoaded28.LoadFromBytes(save28);
                if (!wLoaded28.AutoBattleEnabled || wLoaded28.AutoBattleMode != Wild3AutoBattleMode.BalancedAttack
                    || wLoaded28.GetAutoBattleTactic(0) != Wild3AutoBattleTactic.HealSupport
                    || wLoaded28.GetAutoBattleTactic(3) != Wild3AutoBattleTactic.Arcana
                    || wLoaded28.GetSandcraftStation(0) != wAuto.GetSandcraftStation(0))
                    throw new InvalidOperationException("Save v28 Auto Battle / Sandcraft station roundtrip failed.");
                wLoaded28.ClearAutoBattleTactic(3);
                if (wLoaded28.GetAutoBattleTactic(3) != Wild3AutoBattleTactic.Shoot)
                    throw new InvalidOperationException("ClearAutoBattleTactic (Delete) did not reset tactic to Shoot.");
            }

            // Retail Enemy Power (Copy Ability #58 persistence + Delete Enemy Power 0x002E3608) & 5-category Personal Skill Auto-Allocation (0x002E3610) + Save v29.
            {
                var wEp = new Wild3World(256);
                wEp.Party.Clear();
                wEp.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 60, 40, 25) { Magic = 45, PsPoints = 5 });
                wEp.Party[0].SetMediumSlot(0, 3); // Raftina
                var eCopy = new Wild3Enemy("FireDrake", 1000, 20, 15, 10, 10, level: 15) { CopyAbilityRate = 100, ActionIds = [200, 201] };
                var bEp = new Wild3Battle(2, wEp, [eCopy], randomSeed: 11);
                wEp.Party[0].Fp = 100;
                int copyDmg = bEp.PartyCopyAbilityArcana(0, 0, fpCost: 64);
                if (copyDmg <= 0 || !wEp.Party[0].HasCopiedEnemyPowers || wEp.Party[0].CopiedEnemyPowerIds.Count != 2 || wEp.Party[0].CopiedEnemyPowerIds[0] != 200)
                    throw new InvalidOperationException($"Copy Ability did not persist monster ActionIds: dmg={copyDmg}, count={wEp.Party[0].CopiedEnemyPowerIds.Count}.");
                wEp.Party[0].Fp = 50;
                int epDmg = bEp.PartyUseCopiedEnemyPower(0, 200, 0);
                if (epDmg <= 0)
                    throw new InvalidOperationException("PartyUseCopiedEnemyPower did not execute copied monster skill #200.");
                wEp.Party[0].Status = Wild3Status.Amnesia;
                if (bEp.PartyUseCopiedEnemyPower(0, 200, 0) != 0)
                    throw new InvalidOperationException("Amnesia must block PartyUseCopiedEnemyPower.");
                wEp.Party[0].Status = Wild3Status.None;

                // 5-category Personal Skill Auto-Allocation
                if (wEp.AutoAllocatePersonalSkill(0, Wild3PersonalSkillAutoCategory.Attack) != Wild3PersonalSkill.Attacker
                    || wEp.AutoAllocatePersonalSkill(0, Wild3PersonalSkillAutoCategory.Defense) != Wild3PersonalSkill.Defender
                    || wEp.AutoAllocatePersonalSkill(0, Wild3PersonalSkillAutoCategory.Elemental) != Wild3PersonalSkill.ElementalWard
                    || wEp.AutoAllocatePersonalSkill(0, Wild3PersonalSkillAutoCategory.Status) != Wild3PersonalSkill.StatusLock)
                    throw new InvalidOperationException("5-category Personal Skill Auto-Allocation did not prioritize expected category skills.");

                wEp.PersonalSkillAutoCategory = Wild3PersonalSkillAutoCategory.Elemental;
                byte[] save29 = wEp.SaveToBytes();
                var wLoaded29 = new Wild3World(256);
                wLoaded29.LoadFromBytes(save29);
                if (wLoaded29.PersonalSkillAutoCategory != Wild3PersonalSkillAutoCategory.Elemental
                    || !wLoaded29.Party[0].HasCopiedEnemyPowers
                    || wLoaded29.Party[0].CopiedEnemyPowerIds.Count != 2
                    || wLoaded29.Party[0].CopiedEnemyPowerIds[1] != 201)
                    throw new InvalidOperationException("Save v29 Enemy Power / PersonalSkillAutoCategory roundtrip failed.");
                wLoaded29.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wLoaded29.SetItemCount(Wild3ItemIds.Moonstone, 1);
                wLoaded29.SetItemCount(Wild3ItemIds.DragonFossil, 3);
                wLoaded29.ItemSortPriority = Wild3ItemCategory.Gear;
                var sortedGear = wLoaded29.GetSortedHeldItemIds(256);
                if (sortedGear.Count < 3 || sortedGear[0] != Wild3ItemIds.Moonstone)
                    throw new InvalidOperationException($"ItemSortPriority=Gear did not prioritize Moonstone first (got {string.Join(",", sortedGear)}).");
                wLoaded29.ItemSortPriority = Wild3ItemCategory.EventItems;
                var sortedEv = wLoaded29.GetSortedHeldItemIds(256);
                if (sortedEv[0] != Wild3ItemIds.DragonFossil)
                    throw new InvalidOperationException($"ItemSortPriority=EventItems did not prioritize DragonFossil first (got {sortedEv[0]}).");
                if (!wLoaded29.DeleteCopiedEnemyPowers(0) || wLoaded29.Party[0].HasCopiedEnemyPowers)
                    throw new InvalidOperationException("DeleteCopiedEnemyPowers did not clear CopiedEnemyPowerIds.");

                // Copy Ability & Enemy Power subtract enemy HP exactly once (no ApplyElementalHit double subtraction).
                var wCopy = new Wild3World(16);
                wCopy.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 100, 45, 20, 8) { Magic = 45, Fp = 100 });
                var copyFoe = new Wild3Enemy("Golem", 5000, 20, 10, 50, 50, level: 10) { CopyAbilityRate = 100, ActionIds = [215] };
                var bCopy = new Wild3Battle(0, wCopy, [copyFoe], randomSeed: 7);
                wCopy.Party[0].Fp = 100;
                int beforeCopyHp = copyFoe.Hp;
                int copyCount = bCopy.PartyCopyAbilityArcana(0, 0, fpCost: 16);
                if (copyCount != 1 || copyFoe.Hp != beforeCopyHp)
                    throw new InvalidOperationException($"PartyCopyAbilityArcana retail 0-damage copy mismatch: copied={copyCount}, hp={copyFoe.Hp}/{beforeCopyHp}.");
                int beforeEpHp = copyFoe.Hp;
                int epOnceDmg = bCopy.PartyUseCopiedEnemyPower(0, 215, 0);
                if (epOnceDmg <= 0 || beforeEpHp - copyFoe.Hp != epOnceDmg)
                    throw new InvalidOperationException($"PartyUseCopiedEnemyPower HP delta mismatch: dmg={epOnceDmg}, delta={beforeEpHp - copyFoe.Hp}.");

                // Sandcraft Elemental Shells: PrepareSandcraftElementalShell gates empty inventory with "No elements available.",
                // consumes 1 owned shell, sets SandcraftLoadedElement, and applies BTLMON elemental weakness + ApplyEnemyDamage (Glass 2x + Sleep wake).
                var wShell = new Wild3World(16);
                wShell.Party.Add(new Wild3PartyMember("Virginia", 25, 600, 100, 55, 25, 8) { Fp = 100 });
                wShell.Party.Add(new Wild3PartyMember("Jet", 25, 600, 100, 55, 25, 6) { Fp = 100 });
                wShell.Party.Add(new Wild3PartyMember("Clive", 25, 600, 100, 55, 25, 2) { Fp = 100 });
                wShell.Party.Add(new Wild3PartyMember("Gallows", 25, 600, 100, 55, 25, 4) { Fp = 100 });
                wShell.UnlockTransport(Wild3Transport.Sandcraft);
                wShell.SetTransport(Wild3Transport.Sandcraft);
                var fireWeakFoe = new Wild3Enemy("Sand Golem", 9000, 20, 10, 50, 50, level: 15, weakElement: Wild3Element.Fire);
                fireWeakFoe.Asleep = true;
                var bShell = new Wild3Battle(0, wShell, [fireWeakFoe], randomSeed: 11);
                foreach (var pm in wShell.Party) pm.Fp = 100;
                var emptyLoad = bShell.PrepareSandcraftElementalShell(2, 0);
                if (emptyLoad.Succeeded || !emptyLoad.Summary.Contains("No elements available", StringComparison.Ordinal))
                    throw new InvalidOperationException($"PrepareSandcraftElementalShell with 0 shells should fail with 'No elements available.', got: {emptyLoad.Summary}");
                wShell.GrantSandcraftShell(0, 2); // 2 Fire elemental shells
                var fireLoad = bShell.PrepareSandcraftElementalShell(2, 0);
                if (!fireLoad.Succeeded || bShell.SandcraftLoadedElement != Wild3Element.Fire || wShell.GetSandcraftShellCount(0) != 1)
                    throw new InvalidOperationException($"PrepareSandcraftElementalShell Fire failed: ok={fireLoad.Succeeded} elem={bShell.SandcraftLoadedElement} left={wShell.GetSandcraftShellCount(0)}");
                int hpBeforeFireCannon = fireWeakFoe.Hp;
                var fireShot = bShell.ExecuteVehicleAction(2, 100, 0);
                if (!fireShot.Succeeded || fireShot.Magnitude <= 0 || bShell.LastElementalAffinity != Wild3Affinity.Weak || bShell.SandcraftLoadedElement != Wild3Element.None || fireWeakFoe.Asleep || hpBeforeFireCannon - fireWeakFoe.Hp != fireShot.Magnitude)
                    throw new InvalidOperationException($"Sandcraft Fire shell Main Gun failed: dmg={fireShot.Magnitude} aff={bShell.LastElementalAffinity} loaded={bShell.SandcraftLoadedElement} asleep={fireWeakFoe.Asleep}");

                // PartyScatterShot & PartyDraconicGunblaze route through ApplyEnemyDamage (waking Sleep and honoring Glass 2x).
                var wGun = new Wild3World(16);
                wGun.Party.Add(new Wild3PartyMember("Virginia", 25, 600, 100, 40, 20, 8) { Fp = 100 });
                wGun.UnlockTransport(Wild3Transport.Lombardia);
                wGun.SetTransport(Wild3Transport.Lombardia);
                var sleepFoe = new Wild3Enemy("Sky Drake", 5000, 20, 10, 50, 50, level: 15);
                sleepFoe.Asleep = true;
                var bGun = new Wild3Battle(0, wGun, [sleepFoe], randomSeed: 3);
                wGun.Party[0].Fp = 100;
                int gbDmg = bGun.PartyDraconicGunblaze(0, fpCost: 50);
                if (gbDmg <= 0 || sleepFoe.Asleep)
                    throw new InvalidOperationException($"PartyDraconicGunblaze failed to route through ApplyEnemyDamage (dmg={gbDmg}, asleep={sleepFoe.Asleep}).");
                sleepFoe.Asleep = true;
                int scDmg = bGun.PartyScatterShot(0, fpCost: 25);
                if (scDmg <= 0 || sleepFoe.Asleep)
                    throw new InvalidOperationException($"PartyScatterShot failed to route through ApplyEnemyDamage (dmg={scDmg}, asleep={sleepFoe.Asleep}).");

                // Horseback battles block melee PartySteal (SCUS_972.03 BattleCommandNotices[6]).
                var wHorse = new Wild3World(16);
                wHorse.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 100, 40, 20, 8));
                wHorse.UnlockTransport(Wild3Transport.Horse);
                wHorse.SetTransport(Wild3Transport.Horse);
                var hFoe = new Wild3Enemy("Bandit", 500, 20, 10, 50, 50, level: 10, stealItemId: Wild3ItemIds.HealBerry) { LifedrainRate = 100 };
                var bHorse = new Wild3Battle(0, wHorse, [hFoe], randomSeed: 5);
                if (bHorse.PartySteal(0, 0) != -1 || hFoe.Stolen)
                    throw new InvalidOperationException("Horseback PartySteal should be blocked (melee attacks not possible from horseback).");
            }

            // Retail Gallows Extension Arcana (25 FP + spell cost across all allies/foes), IsMysticItem, PartyHyper(target), & Nectar KO reset.
            {
                if (!Wild3Battle.IsMysticItem(Wild3ItemIds.HealBerry)
                    || !Wild3Battle.IsMysticItem(Wild3ItemIds.LuckyCard)
                    || !Wild3Battle.IsMysticItem(Wild3ItemIds.GellaCard)
                    || !Wild3Battle.IsMysticItem(Wild3ItemIds.MiniCarrot)
                    || !Wild3Battle.IsMysticItem(100)
                    || Wild3Battle.IsMysticItem(Wild3ItemIds.TeleportOrb))
                    throw new InvalidOperationException("Wild3Battle.IsMysticItem classification mismatch.");

                var wExt = new Wild3World(256);
                wExt.Party.Clear();
                wExt.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 45, 25, 45, maxBullets: 8) { Hp = 200, Fp = 100 });
                wExt.Party.Add(new Wild3PartyMember("Jet", 20, 600, 45, 25, 35, maxBullets: 4) { Hp = 0, KoCount = 2, Fp = 40 });
                wExt.Party.Add(new Wild3PartyMember("Clive", 20, 600, 55, 25, 35, maxBullets: 2) { Hp = 0, KoCount = 1, Fp = 40 });
                wExt.Party.Add(new Wild3PartyMember("Gallows", 20, 600, 40, 25, 65, maxBullets: 6) { Hp = 250, Fp = 100 });
                wExt.EquipMediumSlot(3, 0, 0); // Fiery Rage (Cremate)
                wExt.EquipMediumSlot(3, 1, 1); // Water Wasp (Heal/Refrigerate)
                var eF1 = new Wild3Enemy("Ice Slime A", 5000, 20, 10, 10, 10, level: 10);
                var eF2 = new Wild3Enemy("Ice Slime B", 5000, 20, 10, 10, 10, level: 10);
                eF1.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                eF2.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
                var bExt = new Wild3Battle(10, wExt, [eF1, eF2]);
                wExt.Party[3].Fp = 100;

                // Extension + Revive revives BOTH fallen allies (Jet & Clive) for 25 + 8 = 33 FP
                var revSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Revive, "Revive", 8, Wild3Element.Light, TargetsAlly: true, TargetsAllEnemies: false);
                var revOut = bExt.ExecuteArcanaSpell(3, revSpell, 0, extension: true);
                if (!revOut.Succeeded || wExt.Party[1].Hp <= 0 || wExt.Party[2].Hp <= 0 || wExt.Party[3].Fp != 67)
                    throw new InvalidOperationException($"Extension Revive failed: ok={revOut.Succeeded}, jetHp={wExt.Party[1].Hp}, cliveHp={wExt.Party[2].Hp}, fp={wExt.Party[3].Fp}");

                // Extension + Heal heals ALL 4 injured allies in one cast
                int hpSumBefore = wExt.Party.Sum(p => p.Hp);
                var healSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Heal, "Heal", 8, Wild3Element.Water, TargetsAlly: true, TargetsAllEnemies: false);
                var healOut = bExt.ExecuteArcanaSpell(3, healSpell, 0, extension: true);
                if (!healOut.Succeeded || wExt.Party.Sum(p => p.Hp) <= hpSumBefore || wExt.Party[0].Hp <= 200 || wExt.Party[3].Hp <= 250)
                    throw new InvalidOperationException($"Extension Heal did not heal whole party: ok={healOut.Succeeded}, mag={healOut.Magnitude}");

                // Extension + Hyper buffs all 4 living allies and clears Valiant
                wExt.Party[3].Fp = 100;
                var hyperSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Hyper, "Hyper", 24, Wild3Element.Fire, TargetsAlly: true, TargetsAllEnemies: false);
                var hyperOut = bExt.ExecuteArcanaSpell(3, hyperSpell, 0, extension: true);
                if (!hyperOut.Succeeded || !bExt.IsMemberHyper(0) || !bExt.IsMemberHyper(1) || !bExt.IsMemberHyper(2) || !bExt.IsMemberHyper(3))
                    throw new InvalidOperationException($"Extension Hyper did not buff all 4 allies: {hyperOut.Summary}");

                // Extension + Analyze scans ALL living enemies
                wExt.Party[3].Fp = 100;
                var anSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Analyze, "Analyze", 4, Wild3Element.None, TargetsAlly: false, TargetsAllEnemies: false);
                var anOut = bExt.ExecuteArcanaSpell(3, anSpell, 0, extension: true);
                if (!anOut.Succeeded || !eF1.Analyzed || !eF2.Analyzed)
                    throw new InvalidOperationException($"Extension Analyze did not scan both enemies: {anOut.Summary}");

                // Extension + Fragile halves DFP on BOTH living enemies
                wExt.Party[3].Fp = 100;
                var fragSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Fragile, "Fragile", 6, Wild3Element.Earth, TargetsAlly: false, TargetsAllEnemies: false);
                var fragOut = bExt.ExecuteArcanaSpell(3, fragSpell, 0, extension: true);
                if (!fragOut.Succeeded || !eF1.DefenseHalved || !eF2.DefenseHalved)
                    throw new InvalidOperationException($"Extension Fragile did not debuff both enemies: {fragOut.Summary}");

                // Extension + Cremate uses Fire element (WEAK!) against BOTH living enemies and spends 25+8=33 FP
                wExt.Party[3].Fp = 100;
                int e1HpBefore = eF1.Hp, e2HpBefore = eF2.Hp;
                var cremSpell = new Wild3ArcanaSpell(Wild3ArcanaKind.Cremate, "Cremate", 8, Wild3Element.Fire, TargetsAlly: false, TargetsAllEnemies: false);
                var cremOut = bExt.ExecuteArcanaSpell(3, cremSpell, 0, extension: true);
                if (!cremOut.Succeeded || eF1.Hp >= e1HpBefore || eF2.Hp >= e2HpBefore || bExt.LastElementalAffinity != Wild3Affinity.Weak || wExt.Party[3].Fp != 67)
                    throw new InvalidOperationException($"Extension Cremate mismatch: ok={cremOut.Succeeded}, e1={eF1.Hp}/{e1HpBefore}, e2={eF2.Hp}/{e2HpBefore}, aff={bExt.LastElementalAffinity}, fp={wExt.Party[3].Fp}");

                // ExecuteQueuedRound(Extension, param: 0) routes to Gallows's equipped spell 0 (Cremate)
                wExt.Party[3].Fp = 100;
                int e1BeforeQ = eF1.Hp, e2BeforeQ = eF2.Hp;
                var extLog = bExt.ExecuteQueuedRound([new Wild3QueuedCommand(3, Wild3BattleCommandKind.Extension, 0, 0)]);
                if (eF1.Hp >= e1BeforeQ || eF2.Hp >= e2BeforeQ || !extLog.Any(l => l.Contains("Extension", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"ExecuteQueuedRound(Extension) did not hit both enemies via equipped Arcana: log={string.Join("; ", extLog)}");

                // Misery blocks Extension & Amnesia blocks Arcana
                wExt.Party[3].Status = Wild3Status.Misery;
                wExt.Party[3].Fp = 100;
                if (bExt.ExecuteArcanaSpell(3, cremSpell, 0, extension: true).Succeeded)
                    throw new InvalidOperationException("Misery must block Extension.");
                wExt.Party[3].Status = Wild3Status.Amnesia;
                if (bExt.ExecuteArcanaSpell(3, cremSpell, 0, extension: false).Succeeded)
                    throw new InvalidOperationException("Amnesia must block Arcana.");
                wExt.Party[3].Status = Wild3Status.None;

                // PartyMystic(Nectar) clears KoCount across all living allies
                wExt.SetItemCount(Wild3ItemIds.Nectar, 2);
                wExt.Party[0].Fp = 100;
                wExt.Party[1].KoCount = 3;
                wExt.Party[1].Hp = 100;
                if (bExt.PartyMystic(0, Wild3ItemIds.Nectar, 25) <= 0 || wExt.Party[1].KoCount != 0)
                    throw new InvalidOperationException($"PartyMystic(Nectar) did not clear KoCount (got {wExt.Party[1].KoCount}).");

                // PartyUseCarrot & ExecuteQueuedRound(Item/MediumArcana) honor explicit ally target index
                wExt.SetItemCount(Wild3ItemIds.MiniCarrot, 3);
                wExt.SetItemCount(Wild3ItemIds.HealBerry, 3);
                wExt.Party[0].Fp = 50;
                wExt.Party[2].Fp = 10;
                wExt.Party[2].Hp = 100;
                wExt.Party[1].Hp = 50; // lower HP than Clive, to verify explicit TargetIndex=2 is honored!
                bExt.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.MiniCarrot, AllyTargetIndex: 2)]);
                if (wExt.Party[2].Fp < 35 || wExt.GetItemCount(Wild3ItemIds.MiniCarrot) != 2)
                    throw new InvalidOperationException($"ExecuteQueuedRound(Item:MiniCarrot, target:2) expected Clive FP>=35 & qty=2, got fp={wExt.Party[2].Fp}, qty={wExt.GetItemCount(Wild3ItemIds.MiniCarrot)}.");
                int cliveBeforeHeal = wExt.Party[2].Hp;
                bExt.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Item, 0, Wild3ItemIds.HealBerry, AllyTargetIndex: 2)]);
                if (wExt.Party[2].Hp <= cliveBeforeHeal)
                    throw new InvalidOperationException($"ExecuteQueuedRound(Item:HealBerry, target:2) did not heal Clive (hp={wExt.Party[2].Hp}).");

                // 100 FP PartyRetailGatling emptying the clip with #26 Finest Arts chains into Finest Arts!
                var wFa = new Wild3World(256);
                wFa.Party.Clear();
                wFa.Party.Add(new Wild3PartyMember("Clive", 25, 800, 60, 20, 20, maxBullets: 2) { FinestArtsRank = 2, WeightLevel = 0 });
                var bossFa = new Wild3Enemy("Boss Dummy", 99999, 10, 10, 10, 10);
                var bFa = new Wild3Battle(50, wFa, [bossFa]);
                wFa.Party[0].Fp = 100;
                int faChainDmg = bFa.PartyRetailGatling(0, 0);
                if (!bFa.LastFinestArtsTriggered || wFa.Party[0].Bullets != 0 || wFa.Party[0].Fp != 0 || faChainDmg < 500)
                    throw new InvalidOperationException($"100 FP Gatling -> Finest Arts chain failed: triggered={bFa.LastFinestArtsTriggered}, blt={wFa.Party[0].Bullets}, fp={wFa.Party[0].Fp}, dmg={faChainDmg}.");
            }

            // Wild3World v30 save/load parity (SelectedSandcraftShellIndex + ItemSortPriority) & Decelerate TargetsAllEnemies
            {
                var wSave = new Wild3World(16);
                wSave.GrantSandcraftShell(5, 3);
                wSave.SelectSandcraftShell(5);
                wSave.ItemSortPriority = Wild3ItemCategory.Gear;
                byte[] payload = wSave.SaveToBytes();
                var wLoad = new Wild3World(16);
                wLoad.LoadFromBytes(payload);
                if (wLoad.SelectedSandcraftShellIndex != 5 || wLoad.ItemSortPriority != Wild3ItemCategory.Gear)
                    throw new InvalidOperationException($"v30 save/load did not preserve SandcraftShell/ItemSortPriority: shell={wLoad.SelectedSandcraftShellIndex} sort={wLoad.ItemSortPriority}.");
                wLoad.Clear();
                if (wLoad.SelectedSandcraftShellIndex != 0 || wLoad.ItemSortPriority != Wild3ItemCategory.Consumables)
                    throw new InvalidOperationException("Wild3World.Clear() did not reset SelectedSandcraftShellIndex and ItemSortPriority.");
                var grd = Wild3Catalog.ResolveMediumArcana(8);
                Wild3ArcanaSpell decel = grd.First(sp => sp.Kind == Wild3ArcanaKind.Decelerate);
                if (!decel.TargetsAllEnemies)
                    throw new InvalidOperationException("Grudiev Decelerate Arcana must set TargetsAllEnemies=true.");
            }

            // Retail Weaken/Attachment ElementOverride via ExecuteQueuedRound (single + Extension) and PartyResetArcana full cleanup
            {
                var wEl = new Wild3World(16);
                wEl.Party.Add(wEl.NewDrifter("Virginia", 0));
                wEl.Party.Add(wEl.NewDrifter("Gallows", 3));
                wEl.Party[0].EquippedMediumId = 3; // Raftina: [0]=Weaken
                wEl.Party[1].EquippedMediumId = 5; // Zephyr: [1]=Attachment
                var foeEl = new Wild3Enemy("Elemental Test", 300, 10, 5, 10, 10) { WeakenRate = 100 };
                var bEl = new Wild3Battle(0, wEl, [foeEl], randomSeed: 7);
                wEl.Party[0].Fp = 100;
                wEl.Party[1].Fp = 100;
                bEl.ExecuteQueuedRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.MediumArcana, TargetIndex: 0, Param: 0, ElementOverride: Wild3Element.Ice),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Extension, TargetIndex: 0, Param: 1, ElementOverride: Wild3Element.Light),
                ]);
                if (foeEl.AffinityOf(Wild3Element.Ice) != Wild3Affinity.Weak || foeEl.AffinityOf(Wild3Element.Fire) == Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Weaken ElementOverride(Ice) did not force Ice weakness: Ice={foeEl.AffinityOf(Wild3Element.Ice)} Fire={foeEl.AffinityOf(Wild3Element.Fire)}.");
                if (bEl.GetAttachedElement(0) != Wild3Element.Light || bEl.GetAttachedElement(1) != Wild3Element.Light)
                    throw new InvalidOperationException($"Extension Attachment ElementOverride(Light) did not imbue all allies: p0={bEl.GetAttachedElement(0)} p1={bEl.GetAttachedElement(1)}.");
                wEl.Party[0].Fp = 100;
                if (!bEl.PartyResetArcana(0, 100) || bEl.GetAttachedElement(0) != Wild3Element.None || bEl.GetAttachedElement(1) != Wild3Element.None)
                    throw new InvalidOperationException("PartyResetArcana did not clear attached elements on allies.");
            }

            // Save v31 EX File lifetime counters (SaveCount / ContinueCount / GameOverCount) & Gimel Coin ContinueCount increment.
            {
                var wCnt = new Wild3World(256);
                wCnt.Party.Add(wCnt.NewDrifter("Virginia", 0));
                wCnt.SaveCount = 7;
                wCnt.ContinueCount = 2;
                wCnt.GameOverCount = 1;
                wCnt.SetItemCount(Wild3ItemIds.GimelCoin, 1);
                var bCnt = new Wild3Battle(1, wCnt, [new Wild3Enemy("Gob", 200, 999, 10, 5, 5)], randomSeed: 3);
                wCnt.Party[0].Hp = 1;
                bCnt.EnemyTakeTurn(0, 0);
                if (bCnt.Outcome != Wild3BattleOutcome.Defeat || !bCnt.RetryWithGimelCoin() || wCnt.ContinueCount != 3)
                    throw new InvalidOperationException($"RetryWithGimelCoin ContinueCount failed: outcome={bCnt.Outcome} cont={wCnt.ContinueCount}.");
                byte[] savedV31 = wCnt.SaveToBytes();
                var wReload = new Wild3World(256);
                wReload.LoadFromBytes(savedV31);
                if (wReload.SaveCount != 7 || wReload.ContinueCount != 3 || wReload.GameOverCount != 1)
                    throw new InvalidOperationException($"Save v31 EX File counters round-trip mismatch: sv={wReload.SaveCount} ct={wReload.ContinueCount} go={wReload.GameOverCount}.");
                wReload.StartNewGamePlus();
                if (wReload.SaveCount != 7 || wReload.ContinueCount != 3 || wReload.GameOverCount != 1)
                    throw new InvalidOperationException($"StartNewGamePlus must preserve EX File lifetime counters: sv={wReload.SaveCount} ct={wReload.ContinueCount} go={wReload.GameOverCount}.");
                wReload.Clear();
                if (wReload.SaveCount != 0 || wReload.ContinueCount != 0 || wReload.GameOverCount != 0)
                    throw new InvalidOperationException("World.Clear() did not clear EX File lifetime counters.");
            }

            // Save v34 retail Controller Customize (0x002E3624) & Adjust Screen (0x002E3664) state
            {
                var wSys = new Wild3World(64);
                if (wSys.GetEffectiveInputAction(Wild3ControllerAction.Menu) != "ps_triangle"
                    || wSys.GetEffectiveInputAction(Wild3ControllerAction.UseTools) != "ps_square"
                    || wSys.EffectiveScreenOffset != (0, 0))
                    throw new InvalidOperationException("Wild3World default Controller/Screen settings mismatch.");

                if (!wSys.SwapControllerBinding(Wild3ControllerAction.Menu, (int)Wild3ControllerAction.UseTools)
                    || !wSys.ControllerCustomize
                    || !wSys.HasCustomControllerBindings
                    || wSys.GetEffectiveInputAction(Wild3ControllerAction.Menu) != "ps_square"
                    || wSys.GetEffectiveInputAction(Wild3ControllerAction.UseTools) != "ps_triangle")
                    throw new InvalidOperationException("Wild3World.SwapControllerBinding bijective swap failed.");

                wSys.ControllerCustomize = false;
                if (wSys.GetEffectiveInputAction(Wild3ControllerAction.Menu) != "ps_triangle")
                    throw new InvalidOperationException("Controller Normal mode must restore default identity action mapping.");
                wSys.ControllerCustomize = true;

                wSys.AdjustScreenOffset(12, -50); // Y clamps to -32
                if (!wSys.ScreenCustomize || wSys.ScreenOffsetX != 12 || wSys.ScreenOffsetY != -Wild3World.MaxScreenOffset
                    || wSys.EffectiveScreenOffset != (12, -Wild3World.MaxScreenOffset))
                    throw new InvalidOperationException($"Wild3World.AdjustScreenOffset clamping failed: ({wSys.ScreenOffsetX},{wSys.ScreenOffsetY}).");

                byte[] v34Bytes = wSys.SaveToBytes();
                var wSysReload = new Wild3World(64);
                wSysReload.LoadFromBytes(v34Bytes);
                if (!wSysReload.ControllerCustomize
                    || wSysReload.GetEffectiveInputAction(Wild3ControllerAction.Menu) != "ps_square"
                    || wSysReload.GetEffectiveInputAction(Wild3ControllerAction.UseTools) != "ps_triangle"
                    || !wSysReload.ScreenCustomize
                    || wSysReload.EffectiveScreenOffset != (12, -Wild3World.MaxScreenOffset))
                    throw new InvalidOperationException("Save v34 ControllerCustomize/AdjustScreen round-trip mismatch.");

                wSysReload.Clear();
                wSysReload.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 30, 20, 20) { PsPoints = 5 });
                var psOpts = wSysReload.GetAvailablePersonalSkills(0);
                if (psOpts.Count < 40 || psOpts[0].RecordIndex != 0)
                    throw new InvalidOperationException($"GetAvailablePersonalSkills mismatch: count={psOpts.Count}");
                var eAn = new Wild3Enemy("Gob", 200, 10, 10, 10, 10,
                    affinities: new Wild3ElementAffinities(Wild3Affinity.Weak, Wild3Affinity.Absorb, Wild3Affinity.Normal, Wild3Affinity.Resist, Wild3Affinity.Normal, Wild3Affinity.Null));
                string anSum = eAn.FormatRetailAffinitySummary(["Halved", "Resistant", "Weakness", "Active", "Absorbed", "Earth", "Water", "Wind", "Fire", "Thunder", "Ice", "Light", "Dark"]);
                if (!anSum.Contains("Weakness:Fire", StringComparison.Ordinal) || !anSum.Contains("Halved:Earth", StringComparison.Ordinal)
                    || !anSum.Contains("Resistant:Dark", StringComparison.Ordinal) || !anSum.Contains("Absorbed:Water", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatRetailAffinitySummary mismatch: {anSum}");
                wSysReload.Party[0].Hp = 100;
                wSysReload.SetItemCount(Wild3ItemIds.HealBerry, 2);
                if (!wSysReload.UseItemOutOfBattle(Wild3ItemIds.HealBerry, 0, out string healOut)
                    || wSysReload.Party[0].Hp <= 100 || wSysReload.GetItemCount(Wild3ItemIds.HealBerry) != 1)
                    throw new InvalidOperationException($"UseItemOutOfBattle HealBerry failed: {healOut}");
                wSysReload.SetItemCount(Wild3ItemIds.Moonstone, 1);
                if (!wSysReload.UseItemOutOfBattle(Wild3ItemIds.Moonstone, 0, out string gearOut)
                    || wSysReload.Party[0].EquippedGearId != Wild3ItemIds.Moonstone)
                    throw new InvalidOperationException($"UseItemOutOfBattle Gear equip failed: {gearOut}");
                if (wSysReload.HasCustomControllerBindings || wSysReload.ScreenOffsetX != 0 || wSysReload.ScreenOffsetY != 0)
                    throw new InvalidOperationException("Wild3World.Clear() did not reset ControllerCustomize/AdjustScreen.");

                // Save v35 retail Camp Item Move (0x002E3390[2]) custom bag ordering
                wSysReload.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wSysReload.SetItemCount(Wild3ItemIds.PotionBerry, 2);
                wSysReload.SetItemCount(Wild3ItemIds.ReviveFruit, 2);
                var beforeMove = wSysReload.GetSortedHeldItemIds(256);
                if (beforeMove.Count < 3 || !wSysReload.MoveHeldItem(0, 2, 256) || !wSysReload.HasCustomItemOrder)
                    throw new InvalidOperationException("MoveHeldItem did not swap held item order.");
                var afterMove = wSysReload.GetSortedHeldItemIds(256);
                if (afterMove[0] != beforeMove[2] || afterMove[2] != beforeMove[0])
                    throw new InvalidOperationException($"MoveHeldItem order mismatch: expected [{beforeMove[2]}, ..., {beforeMove[0]}], got [{afterMove[0]}, ..., {afterMove[2]}].");
                byte[] v35Bytes = wSysReload.SaveToBytes();
                var wMoveReload = new Wild3World(256);
                wMoveReload.LoadFromBytes(v35Bytes);
                var reloadedMove = wMoveReload.GetSortedHeldItemIds(256);
                if (!wMoveReload.HasCustomItemOrder || reloadedMove[0] != beforeMove[2] || reloadedMove[2] != beforeMove[0])
                    throw new InvalidOperationException("Save v35 did not persist custom Camp Item Move order.");
                wMoveReload.CycleItemSortPriority();
                if (wMoveReload.HasCustomItemOrder)
                    throw new InvalidOperationException("CycleItemSortPriority did not reset custom Move order.");

                var affStruct = new Wild3ElementAffinities(Fire: Wild3Affinity.Weak, Water: Wild3Affinity.Absorb, Ice: Wild3Affinity.Resist, Dark: Wild3Affinity.Null);
                string affStr = affStruct.FormatRetailSummary(null);
                if (!affStr.Contains("Weakness:Fire", StringComparison.Ordinal) || !affStr.Contains("Halved:Ice", StringComparison.Ordinal)
                    || !affStr.Contains("Resistant:Dark", StringComparison.Ordinal) || !affStr.Contains("Absorbed:Water", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Wild3ElementAffinities.FormatRetailSummary mismatch: {affStr}");

                // Retail bijective Manual Action Order permutation (Save v36) & Wild3Battle.GetTurnOrder()
                var wOrd = new Wild3World(256);
                wOrd.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 40, 20, 20, maxBullets: 8) { Rfx = 40 });
                wOrd.Party.Add(new Wild3PartyMember("Jet", 10, 300, 40, 20, 20, maxBullets: 4) { Rfx = 60 });
                wOrd.Party.Add(new Wild3PartyMember("Clive", 10, 300, 40, 20, 20, maxBullets: 2) { Rfx = 20 });
                wOrd.Party.Add(new Wild3PartyMember("Gallows", 10, 300, 40, 20, 20, maxBullets: 6) { Rfx = 10 });
                wOrd.BattleManualActionOrder = true;
                wOrd.SetManualActionRank(3, 0); // Gallows 1st, Virginia swapped to 4th
                wOrd.SetManualActionRank(2, 1); // Clive 2nd, Jet swapped to 3rd
                if (wOrd.GetManualActionRank(3) != 0 || wOrd.GetManualActionRank(2) != 1
                    || wOrd.GetManualActionRank(1) != 2 || wOrd.GetManualActionRank(0) != 3)
                    throw new InvalidOperationException($"Bijective ManualActionOrder mismatch: [{wOrd.GetManualActionRank(0)},{wOrd.GetManualActionRank(1)},{wOrd.GetManualActionRank(2)},{wOrd.GetManualActionRank(3)}].");
                byte[] v36Bytes = wOrd.SaveToBytes();
                var wOrdReload = new Wild3World(256);
                wOrdReload.LoadFromBytes(v36Bytes);
                if (!wOrdReload.BattleManualActionOrder || wOrdReload.GetManualActionRank(3) != 0 || wOrdReload.GetManualActionRank(2) != 1
                    || wOrdReload.GetManualActionRank(1) != 2 || wOrdReload.GetManualActionRank(0) != 3)
                    throw new InvalidOperationException("Save v36 did not persist bijective ManualActionOrder.");
                var bOrd = new Wild3Battle(1, wOrdReload, [new Wild3Enemy("Gob", 10, 10, 5, 20, 50, level: 1, reflex: 5, monsterId: 1)]);
                var partyTurnSlots = bOrd.GetTurnOrder().Where(t => t.IsParty).Select(t => t.Index).ToArray();
                if (partyTurnSlots.Length != 4 || partyTurnSlots[0] != 3 || partyTurnSlots[1] != 2 || partyTurnSlots[2] != 1 || partyTurnSlots[3] != 0)
                    throw new InvalidOperationException($"ManualActionOrder turn order mismatch: expected [3,2,1,0], got [{string.Join(",", partyTurnSlots)}].");

                // Solo-prologue Drifter tool indexing (Jet solo in slot 0 has Drifter == 1) & SetActiveToolSlot
                var wSoloJet = new Wild3World(256);
                wSoloJet.Party.Add(new Wild3PartyMember("Jet", 1, 100, 10, 10, 10) { Drifter = 1 });
                wSoloJet.ActiveLeaderIndex = 0;
                if (wSoloJet.ActiveTool != Wild3Tool.Boomerang)
                    throw new InvalidOperationException($"Solo Jet default tool should be Boomerang, got {wSoloJet.ActiveTool}.");
                if (wSoloJet.CycleActiveTool(1) != Wild3Tool.Accelerator || wSoloJet.GetActiveToolSlot(1) != 1 || wSoloJet.GetActiveToolSlot(0) != 0)
                    throw new InvalidOperationException($"Solo Jet CycleActiveTool did not advance drifter 1 slot: tool={wSoloJet.ActiveTool} s0={wSoloJet.GetActiveToolSlot(0)} s1={wSoloJet.GetActiveToolSlot(1)}.");
                if (wSoloJet.SetActiveToolSlot(1, 2) != Wild3Tool.Detector || wSoloJet.ActiveTool != Wild3Tool.Detector)
                    throw new InvalidOperationException($"SetActiveToolSlot(1, 2) did not equip Detector: got {wSoloJet.ActiveTool}.");

                // Retail EX File extra formatting
                wSoloJet.AwardExFileKey(2);
                wSoloJet.UnlockExExtra(Wild3ExUnlock.SoundTest);
                wSoloJet.UnlockExExtra(Wild3ExUnlock.NewGamePlus);
                string exSummary = wSoloJet.FormatUnlockedExExtras();
                if (!exSummary.Contains("Sound Test (Music Box)", StringComparison.Ordinal) || !exSummary.Contains("New Game EX", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatUnlockedExExtras mismatch: {exSummary}");

                // Retail SCUS_972.03 0x002D6774 default ARM names (Rapier Ez & Coyote M17F Mod)
                var pV = new Wild3PartyMember("Virginia", 1, 100, 30, 24, 14, 6);
                var pG = new Wild3PartyMember("Gallows", 1, 100, 30, 24, 14, 6);
                if (pV.ArmName != "Rapier Ez" || pG.ArmName != "Coyote M17F Mod")
                    throw new InvalidOperationException($"Retail default ARM names mismatch: V={pV.ArmName} G={pG.ArmName}.");

                // Verify LastAttackBlockedByArcana distinguishes #44 Arcana Blocker from #24 ATT Blocker
                var wBlk = new Wild3World(16);
                wBlk.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 30, 30, 20, 6) { ArcanaBlockerRank = 4 });
                var bBlk = new Wild3Battle(1, wBlk, [new Wild3Enemy("Gob", 200, 30, 10, 5, 10, magic: 40, monsterId: 98)], randomSeed: 1);
                wBlk.Party[0].Fp = 100;
                bBlk.EnemyMagicAttack(0, 0);
                if (!bBlk.LastAttackBlocked || !bBlk.LastAttackBlockedByArcana)
                    throw new InvalidOperationException($"Arcana Blocker did not set LastAttackBlockedByArcana: blk={bBlk.LastAttackBlocked} arc={bBlk.LastAttackBlockedByArcana}");
            }

            // Retail SCUS_972.03 enemy action matrix: TargetScope 2 heals/buffs/Reflect, Flags0/Flags1 escape/steal/drain/shift, SpecialFormula Grav/HP-drain, and party debuffs/Eraser.
            {
                var acts = new Wild3ActionRecord[800];
                acts[204] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x04, Flags1: 0, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Laughing Gas (FP drain)
                acts[220] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x10, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6); // Escape
                acts[346] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x10, Flags1: 0x04, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Steals and escapes
                acts[353] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x81, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 32, ActionSubKind: 0, TargetScope: 1); // HP Robber
                acts[443] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x08, Flags1: 0, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1); // EXP drain
                acts[496] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x08, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Gella Eater
                acts[758] = new Wild3ActionRecord(0, 24, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, BuffBits: 0x0008, TargetScope: 2); // Protect
                acts[759] = new Wild3ActionRecord(0, 24, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0020, TargetScope: 3); // Decelerate
                acts[762] = new Wild3ActionRecord(0, 36, 0, 2, Flags0: 0x02, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 5, TargetScope: 2); // Heal
                acts[765] = new Wild3ActionRecord(0, 18, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0002, TargetScope: 3); // Fragile
                acts[769] = new Wild3ActionRecord(0, 24, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, BuffBits: 0x0020, TargetScope: 2); // Quick
                acts[770] = new Wild3ActionRecord(0, 48, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0008, TargetScope: 3); // Feeble Mind
                acts[772] = new Wild3ActionRecord(0, 72, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, TargetScope: 3); // Eraser
                acts[773] = new Wild3ActionRecord(0, 48, 0, 0, Flags0: 0x01, Flags1: 0x01, Kind: 1, NameId: 0, SpecialFormula: 3, ActionSubKind: 0, TargetScope: 3); // Grav
                acts[775] = new Wild3ActionRecord(0, 96, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, BuffBits: 0x0080, TargetScope: 2); // Reflect
                acts[781] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x40, Flags1: 0x40, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6); // Weakness shift
                if (!acts[762].TargetsSelfOrAllies || !acts[775].TargetsSelfOrAllies || !acts[346].EscapesBattle || !acts[346].StealsItem || !acts[496].StealsGella || !acts[443].DrainsExp || !acts[204].DrainsFp)
                    throw new InvalidOperationException("Wild3ActionRecord semantic flag properties mismatch.");

                var wMat = new Wild3World(256);
                wMat.Party.Add(new Wild3PartyMember("Virginia", 10, 300, 30, 20, 20, 6) { Experience = 500, Fp = 80 });
                wMat.Gella = 1000;
                // SCUS_972.03 0x0020C9BC: Enemy Steal Item picks uniformly from consumable IDs 0..20 excluding #13 (Nectar) and #16 (Tiny Flower).
                for (int si = 0; si <= 20; si++) if (si is not (13 or 16)) wMat.SetItemCount(si, 3);
                wMat.Party[0].Hp = 200;
                var e1 = new Wild3Enemy("Caster", 300, 30, 10, 50, 25, magic: 40, magicDefense: 20, reflex: 20, weakElement: Wild3Element.Fire);
                var e2 = new Wild3Enemy("Thief", 200, 25, 10, 50, 25, magic: 20, magicDefense: 10, reflex: 20);
                e1.Hp = 150;
                var bMat = new Wild3Battle(1, wMat, [e1, e2], randomSeed: 11, actions: acts);

                // TargetScope 2 Heal, Protect, Quick, Reflect
                bMat.ExecuteEnemyAction(0, 0, 762);
                if (bMat.LastEnemyHealedHp <= 0 || e1.Hp <= 150)
                    throw new InvalidOperationException($"TargetScope 2 Heal (#762) did not heal enemy: hp={e1.Hp} healed={bMat.LastEnemyHealedHp}");
                bMat.ExecuteEnemyAction(0, 0, 758);
                bMat.ExecuteEnemyAction(0, 0, 769);
                bMat.ExecuteEnemyAction(0, 0, 775);
                if (!e1.MagicDefenseBoosted || !e1.SpeedBoosted || !e1.Reflecting || e1.EffectiveMagicDefense != e1.MagicDefense || e1.EffectiveReflex <= e1.Reflex)
                    throw new InvalidOperationException("TargetScope 2 enemy buffs (#758/#769/#775) did not apply.");

                // Enemy Reflect bounces single-target PartyArcana back to caster & persists for its timed 3..6 turn duration (SCUS_972.03 0x14D9F8/0x205830)
                int hpBeforeBounce = wMat.Party[0].Hp;
                var bounceRes = bMat.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Cremate, "Cremate", 10, Wild3Element.Fire, false), 0);
                if (!bounceRes.Succeeded || bMat.LastPartyArcanaReflectedDamage <= 0 || !e1.Reflecting || wMat.Party[0].Hp >= hpBeforeBounce)
                    throw new InvalidOperationException($"Enemy Reflect did not bounce PartyArcana persistently: ok={bounceRes.Succeeded} bounced={bMat.LastPartyArcanaReflectedDamage} refl={e1.Reflecting}");

                // Party debuffs (#765 Fragile, #770 FeebleMind, #759 Decelerate) cancel opposite buffs (Protect/Quicken), & Eraser (#772) dispels remaining buffs (Turbulence)
                wMat.Party[0].Fp = 90;
                bMat.PartyProtectArcana(0);
                bMat.PartyQuickArcana(0, 0);
                bMat.PartyTurbulenceArcana(0, 0);
                bMat.ExecuteEnemyAction(0, 0, 765);
                bMat.ExecuteEnemyAction(0, 0, 770);
                bMat.ExecuteEnemyAction(0, 0, 759);
                if (!bMat.IsPartyFragile(0) || !bMat.IsPartyFeebleMind(0) || !bMat.IsPartySlowed(0) || bMat.PartyProtected)
                    throw new InvalidOperationException("Enemy party debuffs (#765/#770/#759) did not register or failed to cancel opposite buffs.");
                bMat.ExecuteEnemyAction(0, 0, 772);
                if (!bMat.LastEnemyErasedPartyBuffs || bMat.IsMemberTurbulent(0))
                    throw new InvalidOperationException("Enemy Eraser (#772) did not dispel remaining party buffs.");

                // Grav (#773), HP Robber (#353), FP Drain (#204), EXP Drain (#443), Weakness Shift (#781)
                wMat.Party[0].Hp = 180;
                int gravDmg = bMat.ExecuteEnemyAction(0, 0, 773);
                if (gravDmg <= 0 || wMat.Party[0].Hp < 1 || wMat.Party[0].Hp >= 180)
                    throw new InvalidOperationException($"Enemy Grav (#773) did not halve HP non-lethally: dmg={gravDmg} hp={wMat.Party[0].Hp}");
                e1.Hp = 260;
                int drainDmg = bMat.ExecuteEnemyAction(0, 0, 353);
                if (drainDmg != 40 || bMat.LastEnemyHealedHp != 40 || e1.Hp != 300)
                    throw new InvalidOperationException($"Enemy HP Robber (#353) did not drain HP: dmg={drainDmg} healed={bMat.LastEnemyHealedHp}");
                wMat.Party[0].Fp = 50;
                // SCUS_972.03 0x0020FB24 -> 0x001FE840: #204 (Flags0&0x04) is RFX-gated Turn Cancel, not FP drain.
                bMat.ExecuteEnemyAction(0, 0, 204);
                if (!bMat.LastEnemyCanceledTurn || wMat.Party[0].Fp != 50)
                    throw new InvalidOperationException($"Enemy Turn Cancel (#204) failed: canceled={bMat.LastEnemyCanceledTurn} fp={wMat.Party[0].Fp}");
                bMat.ExecuteEnemyAction(0, 0, 781);
                if (bMat.LastEnemyShiftedWeakness == Wild3Element.None || bMat.LastEnemyGainedResistance != Wild3Element.Fire || e1.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Resist || e1.WeakElement == Wild3Element.Fire)
                    throw new InvalidOperationException("Enemy weakness shift (#781) did not shift WeakElement and grant resistance to previous weakness.");
                // SCUS_972.03 0x0021216C: #443 (Flags0&0x08) is single-enemy kamikaze self-destruct (deals actor.Hp, sets actor.Hp=0), not EXP drain.
                wMat.Party[0].Hp = 400; e1.Hp = 120;
                int sd443 = bMat.ExecuteEnemyAction(0, 0, 443);
                if (sd443 != 120 || e1.Alive || wMat.Party[0].Hp != 280 || wMat.Party[0].Experience != 500)
                    throw new InvalidOperationException($"Enemy Self-Destruct (#443) failed: dmg={sd443} alive={e1.Alive} hp={wMat.Party[0].Hp} exp={wMat.Party[0].Experience}");

                // Gella Steal (#496) & Item Steal + Escape (#346)
                bMat.ExecuteEnemyAction(1, 0, 496);
                if (bMat.LastEnemyStolenGella <= 0 || wMat.Gella >= 1000)
                    throw new InvalidOperationException("Enemy Gella Eater (#496) did not steal Gella.");
                bMat.ExecuteEnemyAction(1, 0, 346);
                int stolenMat = bMat.LastEnemyStolenItemId;
                if (stolenMat is < 0 or > 20 or 13 or 16 || !bMat.LastEnemyFled || e2.Alive || wMat.GetItemCount(stolenMat) != 2)
                    throw new InvalidOperationException($"Enemy Steals and Escapes (#346) failed: item={stolenMat} fled={bMat.LastEnemyFled} alive={e2.Alive}");

                // Battle Field Zones (#366 Flaming Zone, #404 Anti-Arcana Zone, #497 Defense Field), #337 Scale Guard, #418 Fortress of the Gods, #504 Nega Filgaia, #662 Angry
                acts[337] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x21, Flags1: 0x00, Kind: 2, NameId: 0, SpecialFormula: 27, ActionSubKind: 2, TargetScope: 6);
                acts[366] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15);
                acts[404] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6);
                acts[418] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x01, Flags1: 0x00, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6);
                acts[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6);
                acts[504] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x00, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1);
                acts[662] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x10, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1);
                if (!acts[366].IsBattleFieldZone || !acts[404].IsBattleFieldZone || !acts[337].IsEnemyGuardStance || !acts[662].IsEnrageOrPartyDrain)
                    throw new InvalidOperationException("Wild3ActionRecord zone/stance/enrage flags mismatch.");

                var wZone = new Wild3World(256);
                wZone.Party.Add(new Wild3PartyMember("Virginia", 15, 400, 40, 20, 20, 6) { Fp = 100 });
                var eZone = new Wild3Enemy("Boss", 400, 30, 15, 50, 25, magic: 30, magicDefense: 10, reflex: 20);
                var bZone = new Wild3Battle(1, wZone, [eZone], randomSeed: 7, actions: acts);
                bZone.ExecuteEnemyAction(0, 0, 404);
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.AntiArcanaZone)
                    throw new InvalidOperationException("Action #404 did not activate AntiArcanaZone.");
                var sealedRes = bZone.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Cremate, "Cremate", 10, Wild3Element.Fire, false), 0);
                if (sealedRes.Succeeded || !sealedRes.Summary.Contains("Arcana is sealed!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"AntiArcanaZone did not seal Cremate: ok={sealedRes.Succeeded} msg={sealedRes.Summary}");
                // Reset (#56) clears AntiArcanaZone
                wZone.Party[0].Fp = 100;
                var resetZone = bZone.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Reset, "Reset", 100, Wild3Element.None, false), 0);
                if (!resetZone.Succeeded || bZone.ActiveFieldZone != Wild3BattleFieldZone.None)
                    throw new InvalidOperationException("Reset Arcana did not clear ActiveFieldZone.");
                bZone.ExecuteEnemyAction(0, 0, 366);
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || bZone.FieldZoneTurnsRemaining != 4)
                    throw new InvalidOperationException("Action #366 did not activate 4-turn FlamingZone.");
                // SCUS_972.03 0x0020F72C: cannot overwrite an active zone; Reset clears it first.
                bZone.ExecuteEnemyAction(0, 0, 497);
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone)
                    throw new InvalidOperationException("Action #497 must not overwrite active FlamingZone (0x0020F72C).");
                wZone.Party[0].Fp = 100;
                bZone.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Reset, "Reset", 100, Wild3Element.None, false), 0);
                bZone.ExecuteEnemyAction(0, 0, 497);
                // SCUS_972.03 0x001FD540..0x001FD660: DefenseField activates Zone 8 without granting Shield (DefenseBoosted).
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.DefenseField || eZone.DefenseBoosted
                    || !bZone.FormatFieldZoneTag().Contains("DEFENSE FIELD", StringComparison.Ordinal))
                    throw new InvalidOperationException("Action #497 did not activate DefenseField without spurious DefenseBoosted.");
                bZone.ExecuteEnemyAction(0, 0, 504);
                if (bZone.LastNegaFilgaiaElementGroup != 0 || eZone.WeakElement != Wild3Element.Ice)
                    throw new InvalidOperationException($"Action #504 Nega Filgaia cycle 0 failed: grp={bZone.LastNegaFilgaiaElementGroup} weak={eZone.WeakElement}");
                eZone.Hp = 50; // <= 25% MaxHp triggers malfunction restriction on #418
                bZone.ExecuteEnemyAction(0, 0, 418);
                if (!bZone.LastFortressRestricted)
                    throw new InvalidOperationException("Action #418 below 25% HP did not set LastFortressRestricted.");
                // SCUS_972.03 0x002121E4..0x00212424: #662 (Flags1&0x10) is same-species group kamikaze self-destruct.
                wZone.Party[0].Hp = 400;
                int sd662 = bZone.ExecuteEnemyAction(0, 0, 662);
                if (sd662 != 50 || eZone.Alive || bZone.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"Action #662 group self-destruct failed: dmg={sd662} alive={eZone.Alive} outcome={bZone.Outcome}");
            }

            // Retail SCUS_972.03 SpecialFormula matrix (0x004DB580 / 0x0020F0B0), Flags0 & 0x40 telegraphs,
            // Gremlin (#122) ARM jamming, Leprechaun (#121) Arcana/Enemy Power sealing, and Buer Formation 81.
            {
                var sfActs = new Wild3ActionRecord[800];
                sfActs[247] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 20, TargetScope: 1);  // Insect Breath -> 1 HP
                sfActs[332] = new Wild3ActionRecord(0, 0, 0, 4, 0x01, 0x00, 0, 0, SpecialFormula: 22, TargetScope: 1);  // Rotten Breath (Hp/MaxHp)
                sfActs[335] = new Wild3ActionRecord(0, 0, 0, 0, 0x40, 0x00, 0, 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Flags0 & 0x40 telegraph
                sfActs[337] = new Wild3ActionRecord(0, 0, 0, 0, 0x21, 0x00, 0, 0, SpecialFormula: 27, ActionSubKind: 2, TargetScope: 6); // Scale Guard DEF/MGR=999
                sfActs[353] = new Wild3ActionRecord(0, 0, 0, 0, 0x81, 0x00, 0, 0, SpecialFormula: 32, TargetScope: 1);  // HP Robber (missing HP + drain)
                sfActs[380] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 26, TargetScope: 1);  // Go Gob-to-Gob! (equalize)
                sfActs[405] = new Wild3ActionRecord(4, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 21, TargetScope: 1);  // Leyline Cannon (alive count)
                sfActs[423] = new Wild3ActionRecord(0, 0, 0, 2, 0x01, 0x01, 0, 0, SpecialFormula: 19, TargetScope: 5);  // Outer World (50% HP)
                sfActs[436] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 17, TargetScope: 0);  // Critical Heal (100% Max HP)
                sfActs[442] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 29, TargetScope: 7);  // Life is beautiful. (all 100%)
                sfActs[454] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 28, TargetScope: 6);  // Vitalizer (50/25/12/6/3/1/0%)
                sfActs[465] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 33, ActionSubKind: 2, TargetScope: 1); // Energy Buster (EXP floor)
                sfActs[466] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 34, TargetScope: 1);  // Kirlian Buster (KoCount 0->1)
                sfActs[488] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 23, TargetScope: 1);  // Spontaneous Combustion (Fire/Elem Ward)
                sfActs[489] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 24, TargetScope: 1);  // Gella Storm (Gella % 10000)
                sfActs[495] = new Wild3ActionRecord(0, 0, 0, 2, 0x81, 0x00, 0, 0, SpecialFormula: 25, TargetScope: 1);  // Devour (+missing HP + drain)
                sfActs[503] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 30, ActionSubKind: 2, TargetScope: 6); // Combine Together
                sfActs[505] = new Wild3ActionRecord(0, 0, 0, 2, 0x01, 0x00, 0, 0, SpecialFormula: 31, TargetScope: 1);  // Count Counter (*HitsTaken)
                sfActs[549] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 14, TargetScope: 0);  // Formation (full heal + revive)

                var wSf = new Wild3World(256);
                wSf.ExperienceTable = [100, 300, 600, 1000];
                wSf.Gella = 12345;
                wSf.Party.Add(new Wild3PartyMember("Virginia", 2, 5000, 40, 10, 20, 6) { Experience = 250, Luck = Wild3Luck.Worst, KoCount = 0 });

                var eSf0 = new Wild3Enemy("Boss", 1000, 40, 20, 100, 100, level: 20, magic: 40, magicDefense: 20, reflex: 15, aim: 99, eva: 0, monsterId: 50);
                var eSf1 = new Wild3Enemy("Add", 400, 20, 10, 50, 50, level: 10, magic: 20, magicDefense: 10, reflex: 10, aim: 99, eva: 0, monsterId: 51);
                var bSf = new Wild3Battle(1, wSf, [eSf0, eSf1], randomSeed: 7, actions: sfActs);

                // Flags0 & 0x40 non-damaging telegraph even on TargetScope 1
                int hpPreMsg = wSf.Party[0].Hp;
                int msgDmg = bSf.ExecuteEnemyAction(0, 0, 335);
                if (msgDmg != 0 || wSf.Party[0].Hp != hpPreMsg || !bSf.LastEnemyMessageOnly)
                    throw new InvalidOperationException($"Flags0 & 0x40 telegraph dealt damage or missed flag: dmg={msgDmg} msgOnly={bSf.LastEnemyMessageOnly}");

                // SF=24 Gella Storm = Gella % 10000 = 2345
                int gellaDmg = bSf.ExecuteEnemyAction(0, 0, 489);
                if (gellaDmg != 2345 || wSf.Party[0].Hp != 5000 - 2345)
                    throw new InvalidOperationException($"SF=24 Gella Storm expected 2345, got {gellaDmg}");

                // SF=19 Outer World = 50% current HP (at FP=0; routes through 0x21327C FP reduction)
                wSf.Party[0].Hp = 2000;
                wSf.Party[0].Fp = 0;
                int owDmg = bSf.ExecuteEnemyAction(0, 0, 423);
                if (owDmg != 1000 || wSf.Party[0].Hp != 1000)
                    throw new InvalidOperationException($"SF=19 Outer World expected 1000, got {owDmg} hp={wSf.Party[0].Hp}");

                // SF=20 Insect Breath -> 1 HP
                int ibDmg = bSf.ExecuteEnemyAction(0, 0, 247);
                if (ibDmg != 999 || wSf.Party[0].Hp != 1)
                    throw new InvalidOperationException($"SF=20 Insect Breath expected 999 -> 1 HP, got {ibDmg} hp={wSf.Party[0].Hp}");

                // SF=26 Go Gob-to-Gob!: heals when target HP (1) < attacker HP (1000), damages when target HP (2500) > attacker HP (1000)
                bSf.ExecuteEnemyAction(0, 0, 380);
                if (wSf.Party[0].Hp != 1000 || bSf.LastEqualizedTargetHealedHp != 999)
                    throw new InvalidOperationException($"SF=26 Go Gob-to-Gob heal failed: hp={wSf.Party[0].Hp} healed={bSf.LastEqualizedTargetHealedHp}");
                wSf.Party[0].Hp = 2500;
                int eqDmg = bSf.ExecuteEnemyAction(0, 0, 380);
                if (eqDmg != 1500 || wSf.Party[0].Hp != 1000)
                    throw new InvalidOperationException($"SF=26 Go Gob-to-Gob damage failed: dmg={eqDmg} hp={wSf.Party[0].Hp}");

                // SF=23 Spontaneous Combustion: FireWard(1) + ElementalWard(1) = 2/4 = 50% reduction -> 500 dmg; 4/4 -> 0 dmg
                wSf.Party[0].Hp = 1000;
                wSf.Party[0].FireWardRank = 1;
                wSf.Party[0].ElementalWardRank = 1;
                int scDmg = bSf.ExecuteEnemyAction(0, 0, 488);
                if (scDmg != 500 || wSf.Party[0].Hp != 500)
                    throw new InvalidOperationException($"SF=23 Spontaneous Combustion 50% ward failed: dmg={scDmg} hp={wSf.Party[0].Hp}");
                wSf.Party[0].FireWardRank = 2;
                wSf.Party[0].ElementalWardRank = 2;
                int scNull = bSf.ExecuteEnemyAction(0, 0, 488);
                if (scNull != 0 || wSf.Party[0].Hp != 500)
                    throw new InvalidOperationException($"SF=23 Spontaneous Combustion 100% ward failed: dmg={scNull}");

                // SF=32 HP Robber: attacker missing HP (1000 - 650 = 350) + drain back to attacker
                wSf.Party[0].Hp = 2000;
                eSf0.Hp = 650;
                int robDmg = bSf.ExecuteEnemyAction(0, 0, 353);
                if (robDmg != 350 || eSf0.Hp != 1000 || bSf.LastEnemyHealedHp != 350)
                    throw new InvalidOperationException($"SF=32 HP Robber failed: dmg={robDmg} enemyHp={eSf0.Hp}");

                // SF=21 Leyline Cannon, SF=22 Rotten Breath, SF=25 Devour, SF=31 Count Counter
                eSf0.Hp = 500;
                eSf0.HitsTakenCount = 4;
                if (bSf.ExecuteEnemyAction(0, 0, 405) <= 0 || bSf.ExecuteEnemyAction(0, 0, 332) <= 0
                    || bSf.ExecuteEnemyAction(0, 0, 495) <= 0 || bSf.ExecuteEnemyAction(0, 0, 505) <= 0)
                    throw new InvalidOperationException("SF=21/22/25/31 stat-scaled SpecialFormulas dealt 0 damage.");

                // SF=33 Energy Buster: wipes EXP above Level 2 floor (100) when Luck == Worst
                bSf.ExecuteEnemyAction(0, 0, 465);
                if (wSf.Party[0].Experience != 100 || bSf.LastEnemyDrainedExp != 150)
                    throw new InvalidOperationException($"SF=33 Energy Buster failed: exp={wSf.Party[0].Experience} drained={bSf.LastEnemyDrainedExp}");

                // SF=34 Kirlian Buster: KoCount 0 -> 1, clamps Hp to RetailEffectiveMaxHp (5000 * 0.8 = 4000); second cast no effect
                wSf.Party[0].Hp = 5000;
                bSf.ExecuteEnemyAction(0, 0, 466);
                if (!bSf.LastKirlianBusterTriggered || wSf.Party[0].KoCount != 1 || wSf.Party[0].Hp != 4000)
                    throw new InvalidOperationException($"SF=34 Kirlian Buster failed: trig={bSf.LastKirlianBusterTriggered} ko={wSf.Party[0].KoCount} hp={wSf.Party[0].Hp}");
                bSf.ExecuteEnemyAction(0, 0, 466);
                if (bSf.LastKirlianBusterTriggered || wSf.Party[0].KoCount != 1)
                    throw new InvalidOperationException("SF=34 Kirlian Buster re-triggered when KoCount != 0.");

                // SF=27 Scale Guard: DEF=999, MGR=999
                bSf.ExecuteEnemyAction(0, 0, 337);
                if (eSf0.Defense < 999 || eSf0.MagicDefense < 999)
                    throw new InvalidOperationException($"SF=27 Scale Guard failed: def={eSf0.Defense} mgr={eSf0.MagicDefense}");

                // SF=28 Vitalizer: diminishing 50% -> 25% -> 12%
                eSf0.Hp = 100;
                bSf.ExecuteEnemyAction(0, 0, 454);
                if (eSf0.Hp != 600) throw new InvalidOperationException($"SF=28 Vitalizer #1 expected 600, got {eSf0.Hp}");
                eSf0.Hp = 100;
                bSf.ExecuteEnemyAction(0, 0, 454);
                if (eSf0.Hp != 350) throw new InvalidOperationException($"SF=28 Vitalizer #2 expected 350, got {eSf0.Hp}");

                // SF=17 Critical Heal (full Max HP) & SF=14 Formation (full heal + revive KO ally) & SF=29 (all 100%)
                eSf0.Hp = 100;
                bSf.ExecuteEnemyAction(0, 0, 436);
                if (eSf0.Hp != 1000) throw new InvalidOperationException($"SF=17 full heal expected 1000, got {eSf0.Hp}");
                eSf1.Hp = 0;
                bSf.ExecuteEnemyAction(0, 0, 549);
                if (!eSf1.Alive || eSf1.Hp != 400) throw new InvalidOperationException($"SF=14 Formation failed to revive KO ally: hp={eSf1.Hp}");
                eSf0.Hp = 200; eSf1.Hp = 50;
                bSf.ExecuteEnemyAction(0, 0, 442);
                if (eSf0.Hp != 1000 || eSf1.Hp != 400) throw new InvalidOperationException($"SF=29 Life is beautiful failed: {eSf0.Hp}/{eSf1.Hp}");

                // SF=30 Combine Together: absorbs living allies
                bSf.ExecuteEnemyAction(0, 0, 503);
                if (eSf1.Alive || !eSf1.AbsorbedByCombine || bSf.LastCombinedEnemyCount != 2)
                    throw new InvalidOperationException($"SF=30 Combine Together failed: addAlive={eSf1.Alive} absorbed={eSf1.AbsorbedByCombine} cnt={bSf.LastCombinedEnemyCount}");

                // Gremlin (#122) ARM jamming & Leprechaun (#121) Arcana/Enemy Power sealing & Buer Formation 81
                var wSeal = new Wild3World(256);
                wSeal.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20, 6) { Fp = 100, Bullets = 4, EquippedMediumId = 0 });
                wSeal.Party[0].SetCopiedEnemyPowers([353]);
                var gremlin = new Wild3Enemy("Gremlin", 100, 10, 5, 10, 10, monsterId: Wild3Battle.GremlinMonsterId);
                var bGrem = new Wild3Battle(854, wSeal, [gremlin], randomSeed: 3, actions: sfActs);
                if (!bGrem.IsArmJammed || bGrem.PartyAttack(0, 0) != 0 || bGrem.PartyLockOn(0, 0) != 0 || bGrem.PartyRetailGatling(0, 0) != 0)
                    throw new InvalidOperationException("Gremlin (#122) failed to jam ARM commands.");
                var leprechaun = new Wild3Enemy("Leprechaun", 100, 10, 5, 10, 10, monsterId: Wild3Battle.LeprechaunMonsterId);
                var bLep = new Wild3Battle(1062, wSeal, [leprechaun], randomSeed: 3, actions: sfActs);
                if (!bLep.IsArcanaSealedByEnemy || !bLep.IsArcanaSealed || bLep.PartyArcana(0, 0) != 0 || bLep.PartyExtension(0) != 0 || bLep.PartyUseCopiedEnemyPower(0, 353, 0) != 0)
                    throw new InvalidOperationException("Leprechaun (#121) failed to seal Arcana and Enemy Power.");
                var buer = new Wild3Enemy("Buer", 400, 20, 10, 100, 100, monsterId: 198);
                var bBuer = new Wild3Battle(Wild3Battle.BuerFormationId, wSeal, [buer], randomSeed: 3, actions: sfActs);
                if (!bBuer.IsBuerEntranceLightEncounter)
                    throw new InvalidOperationException("Formation 81 Buer did not report IsBuerEntranceLightEncounter.");
            }

                        // Retail end-of-round monster regeneration (Troll/Hyperion #556, Afro #352), Nega Filgaia (#377/#378) per-member
            // Count Counter retaliation (0x0024A1B4), and live BattleCounter AI progression (Tatzelwurm, Chameleon Man, Slickster).
            {
                var eorActs = new Wild3ActionRecord[600];
                eorActs[202] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 17, TargetScope: 6); // Recovery
                eorActs[352] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 10, TargetScope: 0); // Healing Factor
                eorActs[358] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);  // Eliminate Scanner
                eorActs[360] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1);
                eorActs[441] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);  // Backstab
                eorActs[505] = new Wild3ActionRecord(0, 0, 0, 2, 0x01, 0x00, 0, 0, SpecialFormula: 31, TargetScope: 1); // Count Counter
                eorActs[556] = new Wild3ActionRecord(0, 0, 0, 5, 0x02, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 6);  // Restoration

                // Troll (#133) end-of-round Restoration via DeathOrScripted non-counter AI rule (blocked by Disease)
                var wEor = new Wild3World(256);
                wEor.Party.Add(new Wild3PartyMember("Virginia", 15, 2000, 50, 20, 20, 6) { Fp = 50, Bullets = 6 });
                var troll = new Wild3Enemy("Troll", 1000, 30, 10, 50, 50, magic: 40, monsterId: 133)
                {
                    Hp = 500,
                    AiRules = [new Wild3MonsterAiRule(0, 556, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bTroll = new Wild3Battle(1, wEor, [troll], randomSeed: 5, actions: eorActs);
                var trollEvs = bTroll.ExecuteEndOfRoundMonsterMechanics();
                if (trollEvs.Count != 1 || trollEvs[0].ActionId != 556 || trollEvs[0].HealedHp <= 0 || troll.Hp <= 500)
                    throw new InvalidOperationException($"Troll end-of-round Restoration failed: count={trollEvs.Count} hp={troll.Hp}");
                troll.Hp = 500;
                troll.Status |= Wild3Status.Disease;
                if (bTroll.ExecuteEndOfRoundMonsterMechanics().Count != 0 || troll.Hp != 500)
                    throw new InvalidOperationException("Disease did not block Troll end-of-round Restoration.");

                // Nega Filgaia (#377) per-member hit tracking into BattleCounter[0..3] & end-of-round #505 Count Counter
                var nega = new Wild3Enemy("Nega Filgaia", 5000, 40, 10, 100, 100, magic: 50, magicDefense: 10, reflex: 20, aim: 99, eva: 0, monsterId: Wild3Battle.NegaFilgaiaHalfAMonsterId);
                var bNega = new Wild3Battle(121, wEor, [nega], randomSeed: 5, actions: eorActs);
                bNega.PartyAttack(0, 0);
                bNega.PartyAttack(0, 0);
                if (bNega.GetBattleCounter(0) != 8)
                    throw new InvalidOperationException($"Nega Filgaia #377 did not record +4/hit (8 for 2 hits) in BattleCounter[0]: got {bNega.GetBattleCounter(0)}");
                int vHpBeforeCc = wEor.Party[0].Hp;
                var negaEvs = bNega.ExecuteEndOfRoundMonsterMechanics();
                if (negaEvs.Count != 1 || negaEvs[0].ActionId != 505 || negaEvs[0].Damage <= 0 || wEor.Party[0].Hp >= vHpBeforeCc || bNega.GetBattleCounter(0) != 0)
                    throw new InvalidOperationException($"Nega Filgaia end-of-round Count Counter failed: cnt={negaEvs.Count} hp={wEor.Party[0].Hp}/{vHpBeforeCc} c0={bNega.GetBattleCounter(0)}");

                // Tatzelwurm (#24, Formation 34): BattleCounter[1] increments 0->5 -> fires #202 Recovery (SF=17 cumulative damage heal) & resets to 0
                var tatz = new Wild3Enemy("Tatzelwurm", 2000, 20, 10, 100, 100, magic: 20, monsterId: Wild3Battle.TatzelwurmMonsterId)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 202, 100, Wild3MonsterAiCondition.BattleCounterEquals, 1, 5, Wild3MonsterCounterKind.None, 0, 0),
                        new Wild3MonsterAiRule(1, 360, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                    ],
                };
                var bTatz = new Wild3Battle(Wild3Battle.TatzelwurmFormationId, wEor, [tatz], randomSeed: 5, actions: eorActs);
                int tatzHit = bTatz.PartyAttack(0, 0);
                for (int t = 0; t < 5; t++) bTatz.EnemyTakeTurn(0, 0);
                if (bTatz.GetBattleCounter(1) != 5)
                    throw new InvalidOperationException($"Tatzelwurm BattleCounter[1] expected 5 after 5 turns, got {bTatz.GetBattleCounter(1)}");
                int hpBeforeRec = tatz.Hp;
                bTatz.EnemyTakeTurn(0, 0);
                if (bTatz.LastEnemyActionId != 202 || tatz.Hp != Math.Min(tatz.MaxHp, hpBeforeRec + tatzHit) || bTatz.GetBattleCounter(1) != 0)
                    throw new InvalidOperationException($"Tatzelwurm turn-6 Recovery failed: act={bTatz.LastEnemyActionId} hp={tatz.Hp} c1={bTatz.GetBattleCounter(1)}");

                // Chameleon Man (#105): BattleCounter[0] toggles 0 -> 1 -> fires #441 Backstab -> toggles back to 0
                var cham = new Wild3Enemy("Chameleon Man", 500, 20, 10, 50, 50, monsterId: Wild3Battle.ChameleonManMonsterId)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 441, 100, Wild3MonsterAiCondition.BattleCounterEquals, 0, 1, Wild3MonsterCounterKind.None, 0, 0),
                        new Wild3MonsterAiRule(1, 360, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                    ],
                };
                var bCham = new Wild3Battle(1, wEor, [cham], randomSeed: 5, actions: eorActs);
                bCham.EnemyTakeTurn(0, 0);
                if (bCham.GetBattleCounter(0) != 1) throw new InvalidOperationException("Chameleon Man did not toggle BattleCounter[0] to 1.");
                bCham.EnemyTakeTurn(0, 0);
                if (bCham.LastEnemyActionId != 441 || bCham.GetBattleCounter(0) != 0)
                    throw new InvalidOperationException($"Chameleon Man did not fire #441 Backstab on BattleCounter[0]==1: act={bCham.LastEnemyActionId} c0={bCham.GetBattleCounter(0)}");
            }

            // Retail SCUS_972.03 0x00222750..0x0022277C: Misery ("Heartbroken...") seals BOTH Force and Arcana/Enemy Power and Auto-Battle skips them.
            {
                var wHb = new Wild3World(256);
                wHb.Party.Add(new Wild3PartyMember("Virginia", 12, 400, 100, 30, 20, maxBullets: 6)
                {
                    Bullets = 6,
                    Status = Wild3Status.Misery,
                });
                wHb.Party[0].SetMediumSlot(0, 0);
                wHb.Party[0].SetCopiedEnemyPowers([360]);
                wHb.SetItemCount(0, 3);
                var hbEnemy = new Wild3Enemy("Gob", 300, 20, 5, 10, 10, 10);
                var bHb = new Wild3Battle(1, wHb, [hbEnemy], randomSeed: 7);
                if (bHb.PartyArcana(0, 0, 10) != 0)
                    throw new InvalidOperationException("Misery did not block PartyArcana.");
                if (bHb.PartyUseCopiedEnemyPower(0, 360, 0) != 0)
                    throw new InvalidOperationException("Misery did not block PartyUseCopiedEnemyPower.");
                var hbArcRes = bHb.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Cremate, "Cremate", 10, Wild3Element.Fire, false, false), 0);
                if (hbArcRes.Succeeded || !hbArcRes.Summary.Contains("Heartbroken...", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Misery ExecuteArcanaSpell mismatch: ok={hbArcRes.Succeeded} msg={hbArcRes.Summary}");
                if (bHb.PartyGatling(0, 0) != 0 || bHb.PartyRetailGatling(0, 0) != 0 || bHb.PartyLockOn(0, 0) != 0
                    || bHb.PartyMystic(0, 0) != 0 || bHb.PartySummonGuardian(0, 0) != 0 || bHb.PartyAccelerator(0)
                    || bHb.PartyValiant(0, 0) != 0 || bHb.PartyHyper(0) || bHb.PartyDivide(0) != 0 || bHb.PartyFullGuard(0))
                    throw new InvalidOperationException("Misery did not block all Force abilities.");
                wHb.AutoBattleMode = Wild3AutoBattleMode.Manual;
                wHb.SetAutoBattleTactic(0, Wild3AutoBattleTactic.ForceAbility);
                var autoForce = bHb.PlanAutoBattleRound();
                if (autoForce.Count != 1 || autoForce[0].Kind != Wild3BattleCommandKind.Attack)
                    throw new InvalidOperationException($"Auto-Battle ForceAbility under Misery should fall back to Shoot/Attack, got {autoForce.FirstOrDefault().Kind}");
                wHb.SetAutoBattleTactic(0, Wild3AutoBattleTactic.Arcana);
                var autoArc = bHb.PlanAutoBattleRound();
                if (autoArc.Count != 1 || autoArc[0].Kind != Wild3BattleCommandKind.Attack)
                    throw new InvalidOperationException($"Auto-Battle Arcana under Misery should fall back to Shoot/Attack, got {autoArc.FirstOrDefault().Kind}");
                wHb.Party[0].Status = Wild3Status.None;
                if (bHb.PartyArcana(0, 0, 10) <= 0)
                    throw new InvalidOperationException("Clearing Misery did not restore PartyArcana.");
            }

            // Retail 0x002480A0 post-AI boss & monster overrides, 0x0058E8B0 BattleFlagBit0 zone sync,
            // 0x0021A0E0/0x0021A4A0 specific buff/debuff AI rules, and Todd #370 end-of-round Healing Factor.
            {
                static Wild3World MakeAiWorld()
                {
                    var w = new Wild3World(256);
                    w.Party.Add(new Wild3PartyMember("Virginia", 15, 2000, 50, 20, 20, 6) { Fp = 100, Bullets = 6 });
                    w.Party.Add(new Wild3PartyMember("Jet", 15, 2000, 50, 20, 20, 6) { Fp = 50, Bullets = 6 });
                    return w;
                }

                var acts = new Wild3ActionRecord[790];
                acts[1] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[25] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[26] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, BuffBits: 0x0002, TargetScope: 0);
                acts[29] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[30] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[40] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, BuffBits: 0x0020, TargetScope: 0);
                acts[227] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[228] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[229] = new Wild3ActionRecord(0, 0, 0, 4, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[230] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[231] = new Wild3ActionRecord(0, 0, 0, 4, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[233] = new Wild3ActionRecord(0, 0, 0, 4, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[235] = new Wild3ActionRecord(0, 0, 0, 4, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[238] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[242] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[243] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[244] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[245] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[249] = new Wild3ActionRecord(0, 0, 0, 4, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[252] = new Wild3ActionRecord(0, 0, 0, 5, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[342] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[344] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[350] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[352] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 10, TargetScope: 0);
                acts[358] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[361] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, StatusBits: 0x020A, TargetScope: 1);
                acts[365] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x20, 0, 0, SpecialFormula: 0, TargetScope: 6);
                acts[368] = new Wild3ActionRecord(0, 0, 0, 3, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[387] = new Wild3ActionRecord(0, 0, 0, 0, 0x40, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 6);
                acts[402] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[404] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x20, 0, 0, SpecialFormula: 0, TargetScope: 6);
                acts[427] = new Wild3ActionRecord(0, 0, 0, 4, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[436] = new Wild3ActionRecord(0, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 17, TargetScope: 0);
                acts[495] = new Wild3ActionRecord(0, 0, 0, 2, 0x81, 0x00, 0, 0, SpecialFormula: 25, TargetScope: 1);
                acts[598] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[645] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[691] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[759] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, DebuffBits: 0x0002, TargetScope: 1);

                // 1) BattleFlagBit0Set synced with ActiveFieldZone + F#67 Ring Keeper suppresses Anti-Arcana Zone once active
                var wZone = MakeAiWorld();
                var rk = new Wild3Enemy("Ring Keeper", 4800, 40, 20, 10, 10, monsterId: 267)
                {
                    Hp = 2000,
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 645, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 243, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(2, 404, 100, Wild3MonsterAiCondition.SelfHpPercentRange, 0, 50, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bRk = new Wild3Battle(67, wZone, [rk], randomSeed: 1, actions: acts);
                bRk.EnemyTakeTurn(0, 0);
                if (bRk.LastEnemyActionId != 404 || bRk.ActiveFieldZone != Wild3BattleFieldZone.AntiArcanaZone || !bRk.BattleFlagBit0Set)
                    throw new InvalidOperationException($"Ring Keeper zone sync failed: act={bRk.LastEnemyActionId} zone={bRk.ActiveFieldZone} flag={bRk.BattleFlagBit0Set}");
                bRk.EnemyTakeTurn(0, 0);
                if (bRk.LastEnemyActionId == 404)
                    throw new InvalidOperationException("Ring Keeper spammed Anti-Arcana Zone while BattleFlagBit0Set was active.");
                wZone.Party[0].Fp = 100;
                bRk.PartyResetArcana(0);
                if (bRk.BattleFlagBit0Set || bRk.ActiveFieldZone != Wild3BattleFieldZone.None)
                    throw new InvalidOperationException("PartyResetArcana did not clear BattleFlagBit0Set and ActiveFieldZone.");

                // 2) Blue Book (#234) + Spartoi (#172) retail Quicken -> SelfHasSpecificBuff(5) Geist Gust combo
                var wCombo = MakeAiWorld();
                var bb = new Wild3Enemy("Blue Book", 60, 15, 5, 10, 10, monsterId: 234)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 40, 100, Wild3MonsterAiCondition.AllyMonsterIdAlive, 172, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 30, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(2, 29, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var sp = new Wild3Enemy("Spartoi", 128, 25, 10, 10, 10, monsterId: 172)
                {
                    DefenseBoosted = true,
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 342, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 344, 100, Wild3MonsterAiCondition.SelfHasSpecificBuff, 5, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bCombo = new Wild3Battle(1, wCombo, [bb, sp], randomSeed: 3, actions: acts);
                bCombo.EnemyTakeTurn(1, 0);
                if (bCombo.LastEnemyActionId != 342)
                    throw new InvalidOperationException($"Spartoi with DEF+ only should use #342 Slash, got #{bCombo.LastEnemyActionId}");
                bCombo.EnemyTakeTurn(0, 0);
                if (bCombo.LastEnemyActionId != 40 || !sp.SpeedBoosted || bCombo.LastEnemyAllyTargetIndex != 1)
                    throw new InvalidOperationException($"Blue Book Quicken -> Spartoi failed: act={bCombo.LastEnemyActionId} spRfx={sp.SpeedBoosted} ally={bCombo.LastEnemyAllyTargetIndex}");
                bCombo.EnemyTakeTurn(0, 0);
                if (bCombo.LastEnemyActionId is not (30 or 29))
                    throw new InvalidOperationException($"Blue Book should redirect away from Quicken when all Spartoi are hasted, got #{bCombo.LastEnemyActionId}");
                bCombo.EnemyTakeTurn(1, 0);
                if (bCombo.LastEnemyActionId != 344)
                    throw new InvalidOperationException($"Hasted Spartoi should trigger SelfHasSpecificBuff(5) #344 Geist Gust, got #{bCombo.LastEnemyActionId}");

                // 3) PartyHasSpecificDebuff(1 = DEF-/Fragile) for Gamygyn (#167 -> #495 Devour)
                var wGam = MakeAiWorld();
                var gam = new Wild3Enemy("Gamygyn", 300, 30, 10, 10, 10, monsterId: 167)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 495, 100, Wild3MonsterAiCondition.PartyHasSpecificDebuff, 1, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 342, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bGam = new Wild3Battle(1, wGam, [gam], randomSeed: 2, actions: acts);
                bGam.EnemyTakeTurn(0, 0);
                if (bGam.LastEnemyActionId != 342)
                    throw new InvalidOperationException($"Gamygyn without party Fragile should use #342, got #{bGam.LastEnemyActionId}");
                bGam.ExecuteEnemyAction(0, 0, 759);
                bGam.EnemyTakeTurn(0, 0);
                if (bGam.LastEnemyActionId != 495)
                    throw new InvalidOperationException($"Gamygyn with party DEF-/Fragile should trigger #495 Devour, got #{bGam.LastEnemyActionId}");

                // 4) Todd (#370) DeathOrScripted Healing Factor with CounterKind=OnPhysical(0) + F#311 Humpty -> Dumpty Critical Heal
                var wHd = MakeAiWorld();
                var humpty = new Wild3Enemy("Humpty", 3600, 30, 20, 10, 10, monsterId: 127)
                {
                    Hp = 2000,
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 436, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 26, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var dumpty = new Wild3Enemy("Dumpty", 3600, 30, 20, 10, 10, monsterId: 128)
                {
                    Hp = 1000,
                    AiRules = [new Wild3MonsterAiRule(0, 229, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0)],
                };
                var bHd = new Wild3Battle(311, wHd, [humpty, dumpty], randomSeed: 5, actions: acts);
                if (bHd.ExecuteEndOfRoundMonsterMechanics().Count != 0)
                    throw new InvalidOperationException("Humpty (#127) must not self-regenerate during end-of-round mechanics.");
                bHd.EnemyTakeTurn(0, 0);
                if (bHd.LastEnemyActionId != 436 || dumpty.Hp != dumpty.MaxHp || bHd.LastEnemyAllyTargetIndex != 1)
                    throw new InvalidOperationException($"F#311 Humpty -> Dumpty Critical Heal failed: act={bHd.LastEnemyActionId} dumptyHp={dumpty.Hp} ally={bHd.LastEnemyAllyTargetIndex}");

                var todd = new Wild3Enemy("Todd", 1820, 30, 15, 10, 10, monsterId: 370)
                {
                    Hp = 1000,
                    AiRules = [new Wild3MonsterAiRule(2, 352, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0)],
                };
                var bTodd = new Wild3Battle(62, MakeAiWorld(), [todd], randomSeed: 4, actions: acts);
                var toddEvs = bTodd.ExecuteEndOfRoundMonsterMechanics();
                if (toddEvs.Count != 1 || toddEvs[0].ActionId != 352 || todd.Hp <= 1000)
                    throw new InvalidOperationException($"Todd (#370) end-of-round #352 Healing Factor failed: count={toddEvs.Count} hp={todd.Hp}");

                // 5) F#46 Janus Trinity guard, F#66 Asgard Wide Barrier (#402), F#107 Nebiros cycle, M#411 Doppelganger, M#381 Nega Filgaia clone
                var romero = new Wild3Enemy("Romero", 300, 20, 10, 10, 10, monsterId: 352) { Hp = 0 };
                var janus46 = new Wild3Enemy("Janus", 520, 30, 10, 10, 10, monsterId: 332)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(2, 249, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(3, 227, 100, Wild3MonsterAiCondition.BattleTurnEquals, 99, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var dario = new Wild3Enemy("Dario", 300, 20, 10, 10, 10, monsterId: 349);
                var bF46 = new Wild3Battle(46, MakeAiWorld(), [romero, janus46, dario], randomSeed: 1, actions: acts);
                bF46.EnemyTakeTurn(1, 0);
                if (bF46.LastEnemyActionId != 227)
                    throw new InvalidOperationException($"F#46 Janus with KO'd Romero should override Trinity -> #227 Multiblast, got #{bF46.LastEnemyActionId}");

                var asgard66 = new Wild3Enemy("Asgard", 4500, 40, 25, 10, 10, monsterId: 344)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(3, 645, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(4, 402, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var melody66 = new Wild3Enemy("Melody", 2800, 20, 15, 10, 10, monsterId: 326);
                var bF66 = new Wild3Battle(66, MakeAiWorld(), [asgard66, melody66], randomSeed: 1, actions: acts);
                bF66.SetBattleCounter(0, 1);
                bF66.EnemyTakeTurn(0, 0);
                if (bF66.LastEnemyActionId != 402 || !asgard66.DefenseBoosted || !melody66.MagicDefenseBoosted)
                    throw new InvalidOperationException($"F#66 Asgard Wide Barrier failed: act={bF66.LastEnemyActionId} asgDef={asgard66.DefenseBoosted} melMgr={melody66.MagicDefenseBoosted}");

                var nebiros = new Wild3Enemy("Nebiros", 20000, 40, 20, 10, 10, monsterId: 158)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 229, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(1, 231, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(2, 233, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(3, 235, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bNeb = new Wild3Battle(107, MakeAiWorld(), [nebiros], randomSeed: 1, actions: acts);
                int[] expectedNeb = [229, 231, 233, 235];
                for (int k = 0; k < 4; k++)
                {
                    bNeb.EnemyTakeTurn(0, 0);
                    if (bNeb.LastEnemyActionId != expectedNeb[k])
                        throw new InvalidOperationException($"F#107 Nebiros turn {k} expected #{expectedNeb[k]}, got #{bNeb.LastEnemyActionId}");
                }

                var wDop = MakeAiWorld();
                wDop.Party[0].SetMediumSlot(0, 8);
                wDop.Party[0].SetMediumSlot(1, -1);
                wDop.Party[0].SetMediumSlot(2, -1);
                var dop = new Wild3Enemy("Virginia?", 1000, 20, 10, 10, 10, monsterId: 411)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(1, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(2, 25, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(3, 29, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bDop = new Wild3Battle(1, wDop, [dop], randomSeed: 7, actions: acts);
                for (int k = 0; k < 10; k++)
                {
                    bDop.EnemyTakeTurn(0, 0);
                    if (bDop.LastEnemyActionId == 29)
                        throw new InvalidOperationException("M#411 Drifter Doppelganger cast unequipped Arcana #29 Pressure.");
                }

                var nfClone = new Wild3Enemy("Nega Filgaia", 5800, 40, 20, 10, 10, weakElement: Wild3Element.Ice, monsterId: 381)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 228, 100, Wild3MonsterAiCondition.BattleTurnModuloEquals, 1, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(6, 238, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bNfClone = new Wild3Battle(122, MakeAiWorld(), [nfClone], randomSeed: 1, actions: acts);
                bNfClone.EnemyTakeTurn(0, 0);
                if (bNfClone.LastEnemyActionId != 238)
                    throw new InvalidOperationException($"M#381 Nega Filgaia Ice clone expected #238 Arctic Lance, got #{bNfClone.LastEnemyActionId}");
            }

            // Retail SCUS_972.03 boss combat lifecycle: 0x00249170 cover/intercepts & Tiamat Final Disaster,
            // 0x00248ED0 round-start boss actions, 0x0024A360 end-of-round phase shifts, and 0x0024A940 on-death & F#128 4-orb unseals.
            {
                static Wild3World MakeBossWorld()
                {
                    var w = new Wild3World(1024);
                    w.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 120, 40, 80, 6) { Fp = 100, Bullets = 6 });
                    w.Party.Add(new Wild3PartyMember("Jet", 30, 3000, 120, 40, 80, 6) { Fp = 100, Bullets = 6 });
                    return w;
                }

                var acts = new Wild3ActionRecord[790];
                acts[1] = new Wild3ActionRecord(0, 0, 0, 2, 0x00, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 1);
                acts[243] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);
                acts[361] = new Wild3ActionRecord(0, 0, 0, 0, 0x00, 0x00, 0, 0, SpecialFormula: 0, StatusBits: 0x020A, TargetScope: 1);
                acts[400] = new Wild3ActionRecord(0, 0, 0, 0, 0x40, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 6);
                acts[501] = new Wild3ActionRecord(0, 0, 0, 0, 0x40, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 6);
                for (int fd = 572; fd <= 578; fd++)
                    acts[fd] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 5);

                // A) F#47 Janus (#681 Oops, sorry!) redirects attack on Janus (1) -> Romero (0) or Dario (2)
                var rom47 = new Wild3Enemy("Romero", 820, 20, 10, 0, 0, monsterId: 353);
                var jan47 = new Wild3Enemy("Janus", 999, 25, 10, 0, 0, monsterId: 333);
                var dar47 = new Wild3Enemy("Dario", 910, 20, 10, 0, 0, monsterId: 350);
                var b47 = new Wild3Battle(47, MakeBossWorld(), [rom47, jan47, dar47], randomSeed: 1, actions: acts);
                b47.PartyAttack(0, 1);
                if (b47.LastBossInterceptActionId != 681 || jan47.Hp != 999 || (rom47.Hp == 820 && dar47.Hp == 910))
                    throw new InvalidOperationException($"F#47 Janus intercept failed: act={b47.LastBossInterceptActionId} janHp={jan47.Hp} romHp={rom47.Hp} darHp={dar47.Hp}");

                // B) F#66 Asgard + Melody (#682 Auto Defender) redirects Melody (1) -> Asgard (0); stops when Asgard KO
                var asg66 = new Wild3Enemy("Asgard", 4500, 30, 10, 0, 0, monsterId: 344);
                var mel66 = new Wild3Enemy("Melody", 4800, 25, 10, 0, 0, monsterId: 326);
                var b66 = new Wild3Battle(66, MakeBossWorld(), [asg66, mel66], randomSeed: 1, actions: acts);
                b66.PartyAttack(0, 1);
                if (b66.LastBossInterceptActionId != 682 || b66.LastBossInterceptRedirectedEnemyIndex != 0 || mel66.Hp != 4800 || asg66.Hp >= 4500)
                    throw new InvalidOperationException($"F#66 Asgard Auto Defender failed: act={b66.LastBossInterceptActionId} redir={b66.LastBossInterceptRedirectedEnemyIndex} melHp={mel66.Hp}");
                asg66.Hp = 0;
                b66.PartyAttack(0, 1);
                if (b66.LastBossInterceptActionId != -1 || mel66.Hp >= 4800)
                    throw new InvalidOperationException($"F#66 Melody should be hittable after Asgard KO: act={b66.LastBossInterceptActionId} melHp={mel66.Hp}");

                // C) F#89 Sadas Jr. + Sadas (#683) redirects Sadas Jr. (0) -> Sadas (1)
                var sjr = new Wild3Enemy("Sadas Jr.", 2000, 20, 10, 0, 0, monsterId: 294);
                var sad = new Wild3Enemy("Sadas", 3000, 25, 10, 0, 0, monsterId: 295);
                var b89 = new Wild3Battle(89, MakeBossWorld(), [sjr, sad], randomSeed: 1, actions: acts);
                b89.PartyAttack(0, 0);
                if (b89.LastBossInterceptActionId != 683 || b89.LastBossInterceptRedirectedEnemyIndex != 1 || sjr.Hp != 2000 || sad.Hp >= 3000)
                    throw new InvalidOperationException($"F#89 Sadas intercept failed: act={b89.LastBossInterceptActionId} sjrHp={sjr.Hp} sadHp={sad.Hp}");

                // D) F#126 Spirit Servants (physical -> 0, magic -> 2 on Turn % 3 != 0) & F#127 Messengers (physical only -> 0)
                var s0 = new Wild3Enemy("Spirit Servant", 3000, 20, 10, 0, 0, monsterId: 387);
                var nf126 = new Wild3Enemy("Nega Filgaia", 9000, 30, 10, 0, 0, monsterId: 385);
                var s2 = new Wild3Enemy("Spirit Servant", 3000, 20, 10, 0, 0, monsterId: 387);
                var b126 = new Wild3Battle(126, MakeBossWorld(), [s0, nf126, s2], randomSeed: 1, actions: acts);
                b126.PartyAttack(0, 1); // Turn starts at 1 (1 % 3 != 0) -> redirects physical to Servant 0
                if (b126.LastBossInterceptActionId != 684 || b126.LastBossInterceptRedirectedEnemyIndex != 0)
                    throw new InvalidOperationException($"F#126 physical Sacrifice failed: act={b126.LastBossInterceptActionId} redir={b126.LastBossInterceptRedirectedEnemyIndex}");
                b126.PartyArcana(0, 1, 10, Wild3Element.Fire); // Turn=2 (2 % 3 != 0) -> redirects magic to Servant 2
                if (b126.LastBossInterceptActionId != 684 || b126.LastBossInterceptRedirectedEnemyIndex != 2)
                    throw new InvalidOperationException($"F#126 magic Sacrifice failed: act={b126.LastBossInterceptActionId} redir={b126.LastBossInterceptRedirectedEnemyIndex}");

                var m0 = new Wild3Enemy("Messenger", 3000, 20, 10, 0, 0, monsterId: 388);
                var nf127 = new Wild3Enemy("Nega Filgaia", 9000, 30, 10, 0, 0, monsterId: 386);
                var m2 = new Wild3Enemy("Messenger", 3000, 20, 10, 0, 0, monsterId: 388);
                var b127 = new Wild3Battle(127, MakeBossWorld(), [m0, nf127, m2], randomSeed: 1, actions: acts);
                b127.PartyAttack(0, 1);
                if (b127.LastBossInterceptActionId != 684 || b127.LastBossInterceptRedirectedEnemyIndex != 0)
                    throw new InvalidOperationException($"F#127 physical Sacrifice failed: act={b127.LastBossInterceptActionId} redir={b127.LastBossInterceptRedirectedEnemyIndex}");
                b127.PartyArcana(0, 1, 10, Wild3Element.Fire);
                if (b127.LastBossInterceptActionId != -1 || nf127.Hp >= 9000)
                    throw new InvalidOperationException($"F#127 magic should bypass Messenger Sacrifice: act={b127.LastBossInterceptActionId} nfHp={nf127.Hp}");

                // E) M#309 Tiamat slot 7 (SCUS_972.03 0x00249274 bnel v0, zero): unsealed flags (== 0) UNLEASH Final Disaster; sealed flags (!= 0) SKIP.
                var wTia = MakeBossWorld();
                for (int s = 0; s < 7; s++) wTia[891 + s] = 1;
                wTia[891 + 0] = 0; // unsealed -> fires slot 0 (#573)
                wTia[891 + 5] = 0; // unsealed -> fires slot 5 (#572)
                var tiamat = new Wild3Enemy("Tiamat", 36000, 40, 20, 0, 0, monsterId: 309)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(0, 573, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(5, 572, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new Wild3MonsterAiRule(7, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bTia = new Wild3Battle(115, wTia, [tiamat], randomSeed: 1, actions: acts);
                bTia.EnemyTakeTurn(0, 0);
                if (bTia.LastTiamatDisasterActionIds.Count != 2 || bTia.LastTiamatDisasterActionIds[0] != 572 || bTia.LastTiamatDisasterActionIds[1] != 573)
                    throw new InvalidOperationException($"M#309 Tiamat Final Disaster chain failed: [{string.Join(",", bTia.LastTiamatDisasterActionIds)}]");
                wTia[891 + 0] = 1;
                wTia[891 + 5] = 1;
                bTia.EnemyTakeTurn(0, 0);
                if (bTia.LastTiamatDisasterActionIds.Count != 0)
                    throw new InvalidOperationException($"M#309 Tiamat with all 7 seals set should skip Final Disaster, got [{string.Join(",", bTia.LastTiamatDisasterActionIds)}]");

                // F) Round-start F#85 Humbaba & F#92 Luranaire Zein + F#92 on-death BattleCounter[0]=2 -> Phantom Hazard
                var z0 = new Wild3Enemy("Luranaire Zein", 100, 20, 10, 0, 0, monsterId: 257)
                {
                    AiRules =
                    [
                        new Wild3MonsterAiRule(1, 243, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnAnyAttack, 100, 0),
                        new Wild3MonsterAiRule(2, 501, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var z1 = new Wild3Enemy("Luranaire Zein", 100, 20, 10, 0, 0, monsterId: 257);
                var z2 = new Wild3Enemy("Luranaire Zein", 100, 20, 10, 0, 0, monsterId: 257);
                var b92 = new Wild3Battle(92, MakeBossWorld(), [z0, z1, z2], randomSeed: 1, actions: acts);
                if (b92.ExecuteRoundStartBossMechanics().Count != 3)
                    throw new InvalidOperationException("F#92 should emit 3 Prepare Intercepts at round start while all 3 Zeins live.");
                z1.Hp = 1; z2.Hp = 1;
                b92.PartyAttack(0, 1);
                b92.PartyAttack(0, 2);
                if (b92.GetBattleCounter(0) != 2 || b92.ExecuteRoundStartBossMechanics().Count != 0)
                    throw new InvalidOperationException($"F#92 on-death counter failed: c0={b92.GetBattleCounter(0)}");
                b92.EnemyTakeTurn(0, 0);
                if (b92.LastEnemyActionId != 243)
                    throw new InvalidOperationException($"F#92 last surviving Zein should cast #243 Phantom Hazard, got #{b92.LastEnemyActionId}");

                // G) End-of-round: F#59 Titan 1.1x ATT/MAG ramp, F#61 Asgard 3-turn barrier decay, M#199 Decarabia form flip
                var titan = new Wild3Enemy("Mono-eye Titan", 5000, 100, 20, 0, 0, magic: 80, monsterId: 275);
                var b59 = new Wild3Battle(59, MakeBossWorld(), [titan], randomSeed: 1, actions: acts);
                b59.ExecuteEndOfRoundMonsterMechanics();
                if (titan.Attack != 110 || titan.Magic != 88)
                    throw new InvalidOperationException($"F#59 Titan 1.1x ramp failed: ATT={titan.Attack} MAG={titan.Magic}");

                var asg61 = new Wild3Enemy("Asgard", 2600, 40, 120, 0, 0, magicDefense: 100, monsterId: 343)
                {
                    AiRules = [new Wild3MonsterAiRule(3, 400, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0)],
                };
                var b61 = new Wild3Battle(61, MakeBossWorld(), [asg61], randomSeed: 1, actions: acts);
                b61.EnemyTakeTurn(0, 0); // casts #400 High-power barrier erected. -> BattleCounter[0]=1
                if (b61.GetBattleCounter(0) != 1 || b61.GetBattleCounter(2) != 120)
                    throw new InvalidOperationException($"F#61 Asgard barrier counter init failed: c0={b61.GetBattleCounter(0)} c2={b61.GetBattleCounter(2)}");
                b61.ExecuteEndOfRoundMonsterMechanics();
                b61.ExecuteEndOfRoundMonsterMechanics();
                if (b61.GetBattleCounter(0) != 1 || b61.GetBattleCounter(1) != 2)
                    throw new InvalidOperationException("F#61 Asgard barrier expired prematurely before 3 rounds.");
                b61.ExecuteEndOfRoundMonsterMechanics();
                if (b61.GetBattleCounter(0) != 0 || b61.GetBattleCounter(1) != 0)
                    throw new InvalidOperationException("F#61 Asgard barrier did not expire after 3 rounds.");

                var decForms = new Wild3MonsterStats[]
                {
                    new(199, 730, 100, 50, 20, 180, 999, 170, 0, 40, 40, 20, -1, 0, -1, 0, Wild3Element.None, Wild3Element.None, default, []),
                    new(199, 730, 100, 50, 20, 180, 0, 170, 999, 40, 40, 20, -1, 0, -1, 0, Wild3Element.None, Wild3Element.None, default, []),
                };
                var decarabia = new Wild3Enemy("Decarabia", 730, 180, 999, 50, 100, magic: 170, magicDefense: 0, monsterId: 199) { Forms = decForms };
                var bDec = new Wild3Battle(1, MakeBossWorld(), [decarabia], randomSeed: 1, actions: acts);
                bDec.ExecuteEndOfRoundMonsterMechanics();
                if (decarabia.CurrentFormIndex != 1 || decarabia.Defense != 0 || decarabia.MagicDefense != 999)
                    throw new InvalidOperationException($"M#199 Decarabia EOR form flip 0->1 failed: form={decarabia.CurrentFormIndex} DEF={decarabia.Defense} MGR={decarabia.MagicDefense}");
                bDec.ExecuteEndOfRoundMonsterMechanics();
                if (decarabia.CurrentFormIndex != 0 || decarabia.Defense != 999 || decarabia.MagicDefense != 0)
                    throw new InvalidOperationException($"M#199 Decarabia EOR form flip 1->0 failed: form={decarabia.CurrentFormIndex} DEF={decarabia.Defense} MGR={decarabia.MagicDefense}");

                // H) F#128 Final Boss Nega Filgaia + 4 Elemental Orbs (Vanda, Krukmer, Matricaria, Oricoflagamus)
                var nfFinal = new Wild3Enemy("Nega Filgaia", 30000, 400, 280, 0, 0, magic: 420, magicDefense: 230, reflex: 130, monsterId: 389);
                var orb1 = new Wild3Enemy("Vanda", 10, 100, 10, 0, 0, monsterId: 409);
                var orb2 = new Wild3Enemy("Krukmer", 10, 100, 10, 0, 0, monsterId: 410);
                var orb3 = new Wild3Enemy("Matricaria", 10, 100, 10, 0, 0, monsterId: 436);
                var orb4 = new Wild3Enemy("Oricoflagamus", 10, 100, 10, 0, 0, monsterId: 437);
                var b128 = new Wild3Battle(128, MakeBossWorld(), [nfFinal, orb1, orb2, orb3, orb4], randomSeed: 1, actions: acts);
                if (nfFinal.Reflex != 999 || nfFinal.MagicDefense != 999 || nfFinal.Defense != 999 || nfFinal.Magic != 999
                    || nfFinal.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Normal || nfFinal.AffinityOf(Wild3Element.Dark) != Wild3Affinity.Normal)
                    throw new InvalidOperationException($"F#128 initial 4-orb seal failed: RFX={nfFinal.Reflex} MGR={nfFinal.MagicDefense} DEF={nfFinal.Defense} MAG={nfFinal.Magic}");
                b128.PartyAttack(0, 1); // destroy Vanda -> restores RFX & sets Fire/Wind Weak (0x01 at 0x0024AEEC)
                var eff1 = b128.DrainBossDeathEffects();
                if (eff1.Count != 1 || eff1[0].StatLabel != "RFX" || nfFinal.Reflex != 130
                    || nfFinal.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Weak || nfFinal.AffinityOf(Wild3Element.Wind) != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"F#128 Vanda unseal failed: count={eff1.Count} RFX={nfFinal.Reflex} fire={nfFinal.AffinityOf(Wild3Element.Fire)}");
                b128.PartyAttack(0, 2); // destroy Krukmer -> restores MGR & sets Light/Thunder Weak
                var eff2 = b128.DrainBossDeathEffects();
                if (eff2.Count != 1 || eff2[0].StatLabel != "MGR" || nfFinal.MagicDefense != 230 || nfFinal.AffinityOf(Wild3Element.Light) != Wild3Affinity.Weak || nfFinal.AffinityOf(Wild3Element.Thunder) != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"F#128 Krukmer unseal failed: MGR={nfFinal.MagicDefense}");
                b128.PartyAttack(0, 3); // destroy Matricaria -> restores DEF & sets Ice/Earth Weak
                var eff3 = b128.DrainBossDeathEffects();
                if (eff3.Count != 1 || eff3[0].StatLabel != "DEF" || nfFinal.Defense != 280 || nfFinal.AffinityOf(Wild3Element.Ice) != Wild3Affinity.Weak || nfFinal.AffinityOf(Wild3Element.Earth) != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"F#128 Matricaria unseal failed: DEF={nfFinal.Defense}");
                b128.PartyAttack(0, 4); // destroy Oricoflagamus -> restores MAG & sets Dark/Water Weak
                var eff4 = b128.DrainBossDeathEffects();
                if (eff4.Count != 1 || eff4[0].StatLabel != "MAG" || nfFinal.Magic != 420 || nfFinal.AffinityOf(Wild3Element.Dark) != Wild3Affinity.Weak || nfFinal.AffinityOf(Wild3Element.Water) != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"F#128 Oricoflagamus unseal failed: MAG={nfFinal.Magic}");

                // I) BattleRoundCount parity across F#126 (Servant 0 mod 3, Servant 2 mod 4), F#85 Humbaba, F#93 Zaverga Zein,
                // F#1101 Siegfried invulnerability, F#86 Chameleon Man stealth, F#88 Lombardia airborne cycle, F#121 Core telegraph,
                // F#36 Goldrake on-death Form 0->1, F#90/F#97 Melody #56 Reset, F#91 Ephrem Zein #134 Dragon Idol, and FinestArts/Replay/Valiant/CopiedPower cover.
                b126.ExecuteEndOfRoundMonsterMechanics(); // BattleRoundCount = 1 (next round = 2)
                b126.ExecuteEndOfRoundMonsterMechanics(); // BattleRoundCount = 2 (next round = 3: 3%3==0 skips physical, 3%4!=0 keeps magic)
                b126.PartyAttack(0, 1);
                if (b126.LastBossInterceptActionId != -1)
                    throw new InvalidOperationException($"F#126 round 3 physical should bypass Servant 0 (3%3==0), got act={b126.LastBossInterceptActionId}");
                b126.PartyArcana(0, 1, 10, Wild3Element.Fire);
                if (b126.LastBossInterceptActionId != 684 || b126.LastBossInterceptRedirectedEnemyIndex != 2)
                    throw new InvalidOperationException($"F#126 round 3 magic should still redirect to Servant 2 (3%4!=0), got act={b126.LastBossInterceptActionId}");
                b126.ExecuteEndOfRoundMonsterMechanics(); // BattleRoundCount = 3 (next round = 4: 4%3!=0 keeps physical, 4%4==0 skips magic)
                b126.PartyAttack(0, 1);
                if (b126.LastBossInterceptActionId != 684 || b126.LastBossInterceptRedirectedEnemyIndex != 0)
                    throw new InvalidOperationException($"F#126 round 4 physical should redirect to Servant 0 (4%3!=0), got act={b126.LastBossInterceptActionId}");
                b126.PartyArcana(0, 1, 10, Wild3Element.Fire);
                if (b126.LastBossInterceptActionId != -1)
                    throw new InvalidOperationException($"F#126 round 4 magic should bypass Servant 2 (4%4==0), got act={b126.LastBossInterceptActionId}");

                var hum85 = new Wild3Enemy("Humbaba", 5000, 40, 20, 0, 0, monsterId: 283);
                var b85 = new Wild3Battle(85, MakeBossWorld(), [hum85], randomSeed: 1, actions: acts);
                b85.PartyAttack(0, 0); b85.PartyAttack(1, 0); // Turn=2, still BattleRoundCount=0 (round 1)
                if (b85.ExecuteRoundStartBossMechanics().Count != 0)
                    throw new InvalidOperationException("F#85 Humbaba fired #438 on round 1 instead of round 3.");
                b85.ExecuteEndOfRoundMonsterMechanics(); b85.ExecuteEndOfRoundMonsterMechanics(); // BattleRoundCount=2 -> round 3
                var rs85 = b85.ExecuteRoundStartBossMechanics();
                if (rs85.Count != 1 || rs85[0].ActionId != 438)
                    throw new InvalidOperationException($"F#85 Humbaba round 3 expected #438, got count={rs85.Count}");

                var sieg1101 = new Wild3Enemy("Siegfried", 24000, 100, 20, 0, 0, monsterId: 354);
                var b1101 = new Wild3Battle(1101, MakeBossWorld(), [sieg1101], randomSeed: 1, actions: acts);
                if (!sieg1101.ScriptedInvulnerable || b1101.PartyAttack(0, 0) != 0)
                    throw new InvalidOperationException("F#1101 Siegfried must start ScriptedInvulnerable and take 0 damage on round 1.");
                for (int r = 1; r <= 3; r++) b1101.ExecuteEndOfRoundMonsterMechanics();
                if (!sieg1101.ScriptedInvulnerable)
                    throw new InvalidOperationException("F#1101 Siegfried invulnerability cleared prematurely before round 4.");
                var eorSieg4 = b1101.ExecuteEndOfRoundMonsterMechanics();
                if (sieg1101.ScriptedInvulnerable || eorSieg4.Count == 0 || b1101.PartyAttack(0, 0) <= 0)
                    throw new InvalidOperationException($"F#1101 Siegfried round 4 barrier break failed: invuln={sieg1101.ScriptedInvulnerable} events={eorSieg4.Count}");

                acts[440] = new Wild3ActionRecord(0, 0, 0, 0, 0x40, 0x00, 0, 0, SpecialFormula: 0, TargetScope: 6);
                var cham86 = new Wild3Enemy("Chameleon Man", 14000, 60, 20, 0, 0, monsterId: 105)
                {
                    AiRules = [new Wild3MonsterAiRule(1, 440, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0)],
                };
                var b86 = new Wild3Battle(86, MakeBossWorld(), [cham86], randomSeed: 1, actions: acts);
                b86.EnemyTakeTurn(0, 0); // #440 Mimetic Stealth
                if (!cham86.ScriptedInvulnerable || b86.PartyAttack(0, 0) != 0)
                    throw new InvalidOperationException("F#86 Chameleon Man #440 Mimetic Stealth did not activate ScriptedInvulnerable.");
                b86.ExecuteEndOfRoundMonsterMechanics();
                if (!cham86.ScriptedInvulnerable)
                    throw new InvalidOperationException("F#86 Chameleon Man camouflage faded after 1 round instead of 2.");
                b86.ExecuteEndOfRoundMonsterMechanics();
                if (cham86.ScriptedInvulnerable || b86.PartyAttack(0, 0) <= 0)
                    throw new InvalidOperationException("F#86 Chameleon Man camouflage did not fade after 2 rounds.");

                var lomb88 = new Wild3Enemy("Lombardia", 15000, 80, 20, 0, 0, monsterId: 356);
                var b88 = new Wild3Battle(88, MakeBossWorld(), [lomb88], randomSeed: 1, actions: acts);
                for (int r = 1; r <= 6; r++) b88.ExecuteEndOfRoundMonsterMechanics();
                if (lomb88.Airborne) throw new InvalidOperationException("F#88 Lombardia went airborne before round 7.");
                b88.ExecuteEndOfRoundMonsterMechanics(); // round 7
                if (!lomb88.Airborne || b88.PartyArcana(0, 0, 10, Wild3Element.Fire) != 0)
                    throw new InvalidOperationException("F#88 Lombardia did not become untargetable/airborne on round 7.");
                for (int r = 8; r <= 10; r++) b88.ExecuteEndOfRoundMonsterMechanics(); // round 10 -> 10 % 9 == 1
                if (lomb88.Airborne || b88.PartyArcana(0, 0, 10, Wild3Element.Fire) <= 0)
                    throw new InvalidOperationException("F#88 Lombardia did not land on round 10.");

                var nfCore = new Wild3Enemy("Nega Filgaia", 5800, 100, 0, 0, 0, monsterId: 380);
                var b121 = new Wild3Battle(121, MakeBossWorld(), [nfCore], randomSeed: 1, actions: acts);
                var eor121 = b121.ExecuteEndOfRoundMonsterMechanics();
                if (eor121.Count != 1 || eor121[0].ActionId != 508)
                    throw new InvalidOperationException($"F#121 Nega Filgaia core telegraph failed: count={eor121.Count}");

                var goldForms = new Wild3MonsterStats[]
                {
                    new(63, 168, 0, 0, 6, 27, 31, 12, 26, 30, 48, 32, -1, 0, -1, 0, Wild3Element.Earth, Wild3Element.Ice, default, []),
                    new(63, 168, 64, 60, 1, 42, 31, 12, 26, 4, 999, 32, 1, 100, -1, 0, Wild3Element.Earth, Wild3Element.Ice, default, []),
                };
                var gold36 = new Wild3Enemy("Goldrake", 168, 27, 31, 0, 0, monsterId: 63) { Forms = goldForms };
                var b36 = new Wild3Battle(36, MakeBossWorld(), [gold36], randomSeed: 1, isBossBattle: true, actions: acts);
                gold36.Hp = 50; // <50% HP must NOT prematurely shift Form 0 -> Form 1
                b36.PartyArcana(0, 0, 0, Wild3Element.None, power: 1);
                if (gold36.CurrentFormIndex == 0 && gold36.Hp > 0)
                {
                    gold36.Hp = 1;
                    b36.PartyArcana(0, 0, 0, Wild3Element.None, power: 50); // lethal -> Form 0 dies -> transforms to Form 1 with refilled HP
                }
                if (gold36.CurrentFormIndex != 1 || !gold36.Alive || gold36.Hp != 168 || b36.Outcome != Wild3BattleOutcome.Ongoing)
                    throw new InvalidOperationException($"F#36 Goldrake on-death Form 0->1 failed: form={gold36.CurrentFormIndex} hp={gold36.Hp} outcome={b36.Outcome}");

                var leehalt90 = new Wild3Enemy("Leehalt", 3000, 40, 20, 0, 0, monsterId: 390) { DefenseBoosted = true };
                var melody90 = new Wild3Enemy("Melody", 1, 40, 20, 0, 0, monsterId: 404);
                var malik90 = new Wild3Enemy("Malik", 3000, 40, 20, 0, 0, monsterId: 408);
                var b90 = new Wild3Battle(90, MakeBossWorld(), [leehalt90, melody90, malik90], randomSeed: 1, actions: acts);
                b90.PartyProtectArcana(0, 0);
                b90.PartyAttack(0, 1); // kill Melody -> triggers #56 Reset
                if (b90.PartyProtected || leehalt90.DefenseBoosted)
                    throw new InvalidOperationException($"F#90 Melody death did not trigger #56 Reset: prot={b90.PartyProtected} defUp={leehalt90.DefenseBoosted}");

                var w91 = MakeBossWorld();
                var eph91 = new Wild3Enemy("Ephrem Zein", 1, 40, 0, 0, 0, monsterId: 256);
                var b91 = new Wild3Battle(91, w91, [eph91], randomSeed: 1, actions: acts);
                b91.PartyAttack(0, 0);
                if (b91.Outcome != Wild3BattleOutcome.Victory || w91.GetItemCount(Wild3Battle.DragonIdolItemId) < 1)
                    throw new InvalidOperationException($"F#91 Ephrem Zein did not guarantee #134 Dragon Idol drop: outcome={b91.Outcome} count={w91.GetItemCount(Wild3Battle.DragonIdolItemId)}");

                var wCov = MakeBossWorld();
                wCov.Party[0].Fp = 100;
                wCov.Party[0].Bullets = 0;
                wCov.Party[0].SetCopiedEnemyPowers([1]);
                var asgCov = new Wild3Enemy("Asgard", 4500, 30, 10, 0, 0, monsterId: 344);
                var melCov = new Wild3Enemy("Melody", 4800, 25, 10, 0, 0, monsterId: 326);
                var bCov = new Wild3Battle(66, wCov, [asgCov, melCov], randomSeed: 1, actions: acts);
                bCov.PartyFinestArts(0, 1);
                if (bCov.LastBossInterceptActionId != 682 || melCov.Hp != 4800)
                    throw new InvalidOperationException($"F#66 Finest Arts cover intercept failed: act={bCov.LastBossInterceptActionId} melHp={melCov.Hp}");
                wCov.Party[0].Fp = 100; wCov.Party[0].Bullets = 4;
                bCov.PartyReplay(0, 1);
                if (bCov.LastBossInterceptActionId != 682 || melCov.Hp != 4800)
                    throw new InvalidOperationException($"F#66 Replay cover intercept failed: act={bCov.LastBossInterceptActionId} melHp={melCov.Hp}");
                wCov.Party[0].Fp = 100;
                bCov.PartyValiant(0, 1);
                if (bCov.LastBossInterceptActionId != 682 || melCov.Hp != 4800)
                    throw new InvalidOperationException($"F#66 Valiant cover intercept failed: act={bCov.LastBossInterceptActionId} melHp={melCov.Hp}");
                wCov.Party[0].Fp = 100;
                bCov.PartyUseCopiedEnemyPower(0, 1, 1);
                if (bCov.LastBossInterceptActionId != 682 || melCov.Hp != 4800)
                    throw new InvalidOperationException($"F#66 Copied Enemy Power cover intercept failed: act={bCov.LastBossInterceptActionId} melHp={melCov.Hp}");
            }

            // Retail Guardian Summons: #17 System Chronos (Dan Dairam), #19 Justine Attack (Justine), non-elemental #16 Lucky Shot (Chapapanga), & Airborne Absorb guard.
            {
                var wSum = new Wild3World(1024);
                wSum.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 120, 40, 80, 6) { Fp = 55, Bullets = 6, Rfx = 200, Mtc = 10, MaxMtc = 10 });
                wSum.Party.Add(new Wild3PartyMember("Jet", 30, 3000, 120, 40, 80, 6) { Fp = 100, Bullets = 6, Rfx = 10, Mtc = 10, MaxMtc = 10 });
                wSum.Party.Add(new Wild3PartyMember("Clive", 30, 3000, 120, 40, 80, 6) { Fp = 100, Bullets = 6, Mtc = 10, MaxMtc = 10 });
                wSum.Party[0].SetMediumSlot(0, 9);  // Dan Dairam (#17 System Chronos)
                wSum.Party[1].SetMediumSlot(0, 4);  // Justine (#19 Justine Attack)
                wSum.Party[2].SetMediumSlot(0, 11); // Chapapanga (#16 Lucky Shot)
                var eChron = new Wild3Enemy("Titan", 12000, 100, 10, 0, 0, monsterId: 59);
                var bChron = new Wild3Battle(59, wSum, [eChron], randomSeed: 17);
                wSum.Party[0].Fp = 55;
                int attBefore = eChron.Attack;
                var stopLog = bChron.ExecuteQueuedRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.Summon, 0, 0),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Attack, 0, 0),
                ]);
                if (!bChron.SystemChronosActive || bChron.SystemChronosCasterIndex != 0 || !bChron.LastSummonStoppedTime || wSum.Party[0].Fp != 55)
                    throw new InvalidOperationException($"#17 System Chronos did not freeze time or preserve FP: active={bChron.SystemChronosActive} fp={wSum.Party[0].Fp}");
                if (eChron.Attack != attBefore || stopLog.Any(l => l.Contains("Titan")))
                    throw new InvalidOperationException("#17 System Chronos failed to freeze enemy action / EOR Titan ramp.");
                // Bonus solo turn 1: 55 -> 30 FP (time stays frozen)
                bChron.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard, 0, 0)]);
                if (!bChron.SystemChronosActive || wSum.Party[0].Fp != 30)
                    throw new InvalidOperationException($"#17 System Chronos bonus turn 1 mismatch: active={bChron.SystemChronosActive} fp={wSum.Party[0].Fp}");
                // Bonus solo turn 2: 30 -> 5 FP (still frozen)
                bChron.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard, 0, 0)]);
                if (!bChron.SystemChronosActive || wSum.Party[0].Fp != 5)
                    throw new InvalidOperationException($"#17 System Chronos bonus turn 2 mismatch: active={bChron.SystemChronosActive} fp={wSum.Party[0].Fp}");
                // Bonus solo turn 3: 5 -> 0 FP (time resumes and EOR mechanics run)
                var resumeLog = bChron.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard, 0, 0)]);
                if (bChron.SystemChronosActive || wSum.Party[0].Fp != 0 || !resumeLog.Any(l => l.Contains("time resumes", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"#17 System Chronos did not resume time at 0 FP: active={bChron.SystemChronosActive} fp={wSum.Party[0].Fp}");
                // RetryWithGimelCoin clears SystemChronosActive (requires Defeat outcome)
                wSum.Party[0].Fp = 50;
                bChron.PartySummonGuardian(0, 0);
                wSum.Party[0].Hp = 1;
                wSum.Party[1].Hp = 0;
                wSum.Party[2].Hp = 0;
                for (int k = 0; k < 10 && bChron.Outcome != Wild3BattleOutcome.Defeat; k++)
                    bChron.EnemyAttack(0, 0, actionPower: 500);
                wSum.SetItemCount(Wild3ItemIds.GimelCoin, 1);
                if (!bChron.RetryWithGimelCoin() || bChron.SystemChronosActive || bChron.SystemChronosCasterIndex != -1)
                    throw new InvalidOperationException("RetryWithGimelCoin did not clear SystemChronosActive.");

                // #19 Justine Attack: formula, boss immunity, airborne immunity, and normal instant KO.
                var weakAff = new Wild3ElementAffinities(Fire: Wild3Affinity.Weak, Water: Wild3Affinity.Weak, Light: Wild3Affinity.Resist);
                var weakDummy = new Wild3Enemy("Weakling", 500, 5, 5, 10, 10, affinities: weakAff);
                if (Wild3Battle.RetailJustineInstantKoChance(50, weakDummy) != 65)
                    throw new InvalidOperationException($"RetailJustineInstantKoChance formula mismatch: got {Wild3Battle.RetailJustineInstantKoChance(50, weakDummy)}");
                var bJustBoss = new Wild3Battle(88, wSum, [new Wild3Enemy("BossDummy", 5000, 5, 5, 10, 10, monsterId: 356)], randomSeed: 19, isBossBattle: true);
                wSum.Party[1].Fp = 100;
                if (bJustBoss.PartySummonGuardian(1, 0) != 0 || !bJustBoss.Enemies[0].Alive)
                    throw new InvalidOperationException("#19 Justine Attack must be boss-immune.");
                var fireAbsorb = new Wild3ElementAffinities(Fire: Wild3Affinity.Absorb);
                var airDummy = new Wild3Enemy("Flyer", 500, 5, 5, 10, 10, affinities: fireAbsorb) { Airborne = true };
                var groundedDummy = new Wild3Enemy("Grounded", 500, 5, 5, 10, 10);
                var bJustNorm = new Wild3Battle(1, wSum, [airDummy, groundedDummy], randomSeed: 19, isBossBattle: false);
                wSum.Party[1].Fp = 100;
                int koCount = bJustNorm.PartySummonGuardian(1, 0);
                if (koCount != 1 || !airDummy.Alive || groundedDummy.Alive || bJustNorm.LastSummonInstantKoCount != 1)
                    throw new InvalidOperationException($"#19 Justine Attack instant-KO mismatch: ko={koCount} airAlive={airDummy.Alive} groundAlive={groundedDummy.Alive}");
                // Airborne enemy must not be healed by absorbed elemental summon either
                airDummy.Hp = 200;
                wSum.Party[0].SetMediumSlot(0, 1); // Moor Gault (Fire)
                wSum.Party[0].Fp = 100;
                bJustNorm.PartySummonGuardian(0, 0);
                if (airDummy.Hp != 200)
                    throw new InvalidOperationException($"Airborne enemy was healed by absorbed element: hp={airDummy.Hp}");

                // #16 Lucky Shot (Chapapanga): non-elemental damage hits Light-Absorb enemy.
                var lightAbsorbAff = new Wild3ElementAffinities(Light: Wild3Affinity.Absorb);
                var lightAbsorbEnemy = new Wild3Enemy("LightAbsorb", 500, 5, 1, 10, 10, affinities: lightAbsorbAff);
                var bLucky = new Wild3Battle(2, wSum, [lightAbsorbEnemy], randomSeed: 16, isBossBattle: false);
                wSum.Party[2].Fp = 100;
                int luckyDmg = bLucky.PartySummonGuardian(2, 0);
                if (luckyDmg <= 0 || lightAbsorbEnemy.Hp >= 500)
                    throw new InvalidOperationException($"#16 Lucky Shot should deal non-elemental damage to Light-Absorb enemy: dmg={luckyDmg} hp={lightAbsorbEnemy.Hp}");
            }

            // Retail Explorer Key Items (#29..#33, #36, #106) & Battle/Mystic #16 Tiny Flower.
            {
                var wExp = new Wild3World(256);
                wExp.Party.Add(new Wild3PartyMember("Virginia", 20, 1200, 60, 30, 50, 6) { Luck = Wild3Luck.Normal, Fp = 50 });
                wExp.Party.Add(new Wild3PartyMember("Jet", 20, 1200, 60, 30, 50, 6) { Luck = Wild3Luck.Bad, Fp = 50 });
                wExp.SetItemCount(Wild3ItemIds.Tracker, 1);
                wExp.SetItemCount(Wild3ItemIds.MapScope, 1);
                wExp.SetItemCount(Wild3ItemIds.WorldScreen, 1);
                wExp.SetItemCount(Wild3ItemIds.ItemScope, 1);
                wExp.SetItemCount(Wild3ItemIds.SonarKit, 1);
                if (!wExp.HasTracker || !wExp.HasMapScope || !wExp.HasWorldScreen || !wExp.HasItemScope || !wExp.HasSonarKit)
                    throw new InvalidOperationException("Explorer key item flags did not reflect inventory.");
                wExp.SetItemCount(Wild3ItemIds.CallWhistle, 1);
                if (wExp.UseCallWhistle())
                    throw new InvalidOperationException("Call Whistle must fail when Horse is not unlocked.");
                wExp.UnlockTransport(Wild3Transport.Horse);
                if (!wExp.UseCallWhistle() || wExp.ActiveTransport != Wild3Transport.Horse || wExp.GetItemCount(Wild3ItemIds.CallWhistle) != 0)
                    throw new InvalidOperationException("Call Whistle did not mount Horse and consume 1 whistle.");

                // Battle #16 Tiny Flower single-target and Mystic party-wide Luck boost
                wExp.SetItemCount(Wild3ItemIds.TinyFlower, 2);
                var bTf = new Wild3Battle(1, wExp, [new Wild3Enemy("Dummy", 2000, 10, 10, 0, 0)], randomSeed: 16);
                wExp.Party[0].Fp = 50;
                if (!Wild3Battle.IsMysticItem(Wild3ItemIds.TinyFlower))
                    throw new InvalidOperationException("TinyFlower must be a valid Mystic item.");
                if (!bTf.PartyUseTinyFlower(0, 1) || wExp.Party[1].Luck != Wild3Luck.Normal || wExp.GetItemCount(Wild3ItemIds.TinyFlower) != 1)
                    throw new InvalidOperationException($"PartyUseTinyFlower failed: luck={wExp.Party[1].Luck} qty={wExp.GetItemCount(Wild3ItemIds.TinyFlower)}");
                int boosted = bTf.PartyMystic(0, Wild3ItemIds.TinyFlower);
                if (boosted != 2 || wExp.Party[0].Luck != Wild3Luck.Good || wExp.Party[1].Luck != Wild3Luck.Good || wExp.GetItemCount(Wild3ItemIds.TinyFlower) != 0)
                    throw new InvalidOperationException($"Mystic TinyFlower failed: boosted={boosted} l0={wExp.Party[0].Luck} l1={wExp.Party[1].Luck}");
            }


            // Retail Field Item IDs (Tracker #29, Map Scope #30, Name Tag #35, Ark Scepter #128), Gimel/Relic Coin field saves, & Tracker route readout.
            {
                if (Wild3ItemIds.Tracker != 29 || Wild3ItemIds.MapScope != 30 || Wild3ItemIds.NameTag != 35 || Wild3ItemIds.ArkScepter != 128)
                    throw new InvalidOperationException("Retail Wild3ItemIds constants mismatch.");
                var wFld = new Wild3World(256);
                if (wFld.UseFieldSaveCoin(relicCoin: false) || wFld.UseFieldSaveCoin(relicCoin: true))
                    throw new InvalidOperationException("UseFieldSaveCoin must fail when no coin is held.");
                wFld.SetItemCount(Wild3ItemIds.GimelCoin, 2);
                if (!wFld.UseFieldSaveCoin(relicCoin: false) || wFld.GetItemCount(Wild3ItemIds.GimelCoin) != 1)
                    throw new InvalidOperationException("Gimel Coin field save must consume 1 coin.");
                wFld.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                if (!wFld.UseFieldSaveCoin(relicCoin: true) || !wFld.UseFieldSaveCoin(relicCoin: true) || wFld.GetItemCount(Wild3ItemIds.RelicCoin) != 1)
                    throw new InvalidOperationException("Relic Coin field save must be reusable without consumption.");
                wFld.MarkWorldMapCellExplored(0);
                wFld.MarkWorldMapCellExplored(1);
                string tr = wFld.FormatTrackerRouteSummary();
                if (!tr.Contains("Tracker: Filgaia", StringComparison.Ordinal) || !tr.Contains("2/4096", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatTrackerRouteSummary mismatch: '{tr}'.");
            }


            // Retail SCUS_972.03 0x00468950 parity: #26 Shield (Physical) vs #27 Protect (Magic), Lombardia #112/#113/#115, Sandcraft ammo/#104, #51 Randomizer, #54 Replay, #56 Reset restart, & 177/177 global hook registration.
            {
                // 1. All 177 global hooks (2001..2177) registered in Wild3EventVm.IsGlobalHookImplemented.
                for (int hk = 2001; hk <= 2177; hk++)
                    if (!Wild3EventVm.IsGlobalHookImplemented(hk))
                        throw new InvalidOperationException($"Wild3EventVm.IsGlobalHookImplemented({hk}) returned false.");

                // 2. #26 Shield reduces physical damage (buff=0x0002), #27 Protect reduces magic damage (buff=0x0008).
                var wSp1 = new Wild3World(64);
                wSp1.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 40, 6) { MagicDefense = 20, Fp = 100 });
                var bSpBase = new Wild3Battle(1, wSp1, [new Wild3Enemy("Hit", 5000, 120, 10, 10, 10, magic: 120)], randomSeed: 42);
                wSp1.Party[0].Fp = 92;
                int physBase = bSpBase.EnemyAttack(0, 0);
                int magBase = bSpBase.EnemyMagicAttack(0, 0, actionPower: 4, element: Wild3Element.Fire);

                var wSp2 = new Wild3World(64);
                wSp2.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 40, 6) { MagicDefense = 20, Fp = 100 });
                var bSpShield = new Wild3Battle(1, wSp2, [new Wild3Enemy("Hit", 5000, 120, 10, 10, 10, magic: 120)], randomSeed: 42);
                wSp2.Party[0].Fp = 100;
                if (!bSpShield.PartyShieldArcana(0, 8) || !bSpShield.PartyShielded)
                    throw new InvalidOperationException("#26 Shield did not activate PartyShielded.");
                int physShield = bSpShield.EnemyAttack(0, 0);
                int magShield = bSpShield.EnemyMagicAttack(0, 0, actionPower: 4, element: Wild3Element.Fire);
                if (physShield >= physBase || magShield != magBase)
                    throw new InvalidOperationException($"#26 Shield must reduce physical only: phys {physShield}/{physBase}, mag {magShield}/{magBase}.");

                var wSp3 = new Wild3World(64);
                wSp3.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 40, 6) { MagicDefense = 20, Fp = 100 });
                var bSpProt = new Wild3Battle(1, wSp3, [new Wild3Enemy("Hit", 5000, 120, 10, 10, 10, magic: 120)], randomSeed: 42);
                wSp3.Party[0].Fp = 100;
                if (!bSpProt.PartyProtectArcana(0, 8) || !bSpProt.PartyProtected)
                    throw new InvalidOperationException("#27 Protect did not activate PartyProtected.");
                int physProt = bSpProt.EnemyAttack(0, 0);
                int magProt = bSpProt.EnemyMagicAttack(0, 0, actionPower: 4, element: Wild3Element.Fire);
                if (physProt != physBase || magProt >= magBase)
                    throw new InvalidOperationException($"#27 Protect must reduce magic only: phys {physProt}/{physBase}, mag {magProt}/{magBase}.");

                // 3. Lombardia #112 (RFX+EVA), #113 (DEF+MGR), #115 (ATT+MAG 2x).
                var wLom = new Wild3World(64);
                wLom.UnlockTransport(Wild3Transport.Lombardia);
                wLom.SetTransport(Wild3Transport.Lombardia);
                wLom.Party.Add(new Wild3PartyMember("Virginia", 30, 2500, 80, 40, 60, 6) { Fp = 100 });
                var bLom = new Wild3Battle(10, wLom, [new Wild3Enemy("Wyvern", 5000, 60, 20, 10, 10)], randomSeed: 11);
                wLom.Party[0].Fp = 100;
                if (!bLom.ExecuteVehicleAction(0, 112, 0).Succeeded || !bLom.IsMemberHasted(0) || !bLom.IsMemberTurbulent(0) || bLom.PartyShielded)
                    throw new InvalidOperationException("Lombardia #112 must boost RFX + EVA (buff=0x0030).");
                if (!bLom.ExecuteVehicleAction(0, 113, 0).Succeeded || !bLom.PartyShielded || !bLom.PartyProtected)
                    throw new InvalidOperationException("Lombardia #113 must activate both DEF + MGR barriers (buff=0x000A).");
                if (!bLom.ExecuteVehicleAction(0, 115, 0).Succeeded || !bLom.IsMemberHyper(0) || !bLom.IsMemberInspired(0))
                    throw new InvalidOperationException("Lombardia #115 must activate both ATT 2x + MAG 2x (buff=0x0005).");

                // 4. Sandcraft #100/#102 ammo consumption, empty rejection, #103 reload, #104 RFX-only support.
                var wSc = new Wild3World(64);
                wSc.UnlockTransport(Wild3Transport.Sandcraft);
                wSc.SetTransport(Wild3Transport.Sandcraft);
                wSc.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 80, 40, 60, 6) { Fp = 100 });
                var bSc = new Wild3Battle(11, wSc, [new Wild3Enemy("Sandworm", 8000, 60, 20, 10, 10)], randomSeed: 12);
                wSc.Party[0].Fp = 100;
                int startAmmo = bSc.SandcraftAmmo;
                if (startAmmo < 2 || !bSc.ExecuteVehicleAction(0, 100, 0).Succeeded || bSc.SandcraftAmmo != startAmmo - 1)
                    throw new InvalidOperationException($"Sandcraft #100 did not consume 1 cannon shell: {bSc.SandcraftAmmo}/{startAmmo}.");
                if (!bSc.ExecuteVehicleAction(0, 102, 0).Succeeded || bSc.SandcraftAmmo != 0)
                    throw new InvalidOperationException($"Sandcraft #102 Full Salvo did not expend remaining ammo: {bSc.SandcraftAmmo}.");
                if (bSc.ExecuteVehicleAction(0, 100, 0).Succeeded)
                    throw new InvalidOperationException("Sandcraft #100 must fail when SandcraftAmmo == 0.");
                wSc.Party[0].Fp = 100;
                if (!bSc.ExecuteVehicleAction(0, 103, 0).Succeeded || bSc.SandcraftAmmo != bSc.SandcraftMaxAmmo)
                    throw new InvalidOperationException($"Sandcraft #103 did not reload SandcraftAmmo: {bSc.SandcraftAmmo}/{bSc.SandcraftMaxAmmo}.");
                if (!bSc.ExecuteVehicleAction(0, 104, 0).Succeeded || !bSc.IsMemberHasted(0) || bSc.PartyProtected)
                    throw new InvalidOperationException("Sandcraft #104 Support must grant Crew RFX UP (buff=0x0020) without PartyProtected.");

                // 5. #51 Randomizer invokes random possessed Arcana at 0 extra FP regardless of its normal cost.
                var wRnd = new Wild3World(64);
                wRnd.Party.Add(new Wild3PartyMember("Gallows", 30, 2500, 60, 30, 80, 6) { Fp = 10 });
                wRnd.Party[0].SetMediumSlot(0, 11); // Chapapanga (Hox Pox, Pickpocket, Randomizer, Familiar)
                wRnd.Party[0].SetMediumSlot(1, 1);  // Moor Gault (Cremate, Devastate, Fragile, Revive)
                var bRnd = new Wild3Battle(2, wRnd, [new Wild3Enemy("Target", 5000, 40, 10, 10, 10)], randomSeed: 51);
                wRnd.Party[0].Fp = 10;
                int rndMag = bRnd.PartyRandomizerArcana(0, 0, fpCost: 6);
                if (rndMag <= 0 || !bRnd.LastRandomizerArcanaKind.HasValue || bRnd.LastRandomizerArcanaKind == Wild3ArcanaKind.Randomizer || wRnd.Party[0].Fp != 4)
                    throw new InvalidOperationException($"#51 Randomizer did not invoke possessed Arcana at 6 FP total: mag={rndMag} kind={bRnd.LastRandomizerArcanaKind} fp={wRnd.Party[0].Fp}.");

                // 6. #54 Replay (buff=0x1000) echoes repeatable command in ExecuteQueuedRound; #56 Reset restarts battle to Round 1.
                var wRep = new Wild3World(64);
                wRep.Party.Add(new Wild3PartyMember("Virginia", 30, 2500, 120, 40, 60, 6) { Fp = 100, Bullets = 6 });
                wRep.Party.Add(new Wild3PartyMember("Jet", 30, 2500, 120, 40, 60, 6) { Fp = 100, Bullets = 6 });
                wRep.Party[0].SetMediumSlot(0, 9); // Dan Dairam (Vanish, Replay, Escape, Reset)
                wRep.Party[1].SetMediumSlot(0, 9);
                var repFoe = new Wild3Enemy("Boss", 10000, 10, 10, 10, 10);
                var bRep = new Wild3Battle(3, wRep, [repFoe], randomSeed: 54);
                wRep.Party[1].Fp = 100;
                var repRes = bRep.ExecuteArcanaSpell(1, new Wild3ArcanaSpell(Wild3ArcanaKind.Replay, "Replay", 100, Wild3Element.None, true), 0, allyIndex: 0);
                if (!repRes.Succeeded || !bRep.IsReplaying(0))
                    throw new InvalidOperationException($"#54 Replay Arcana did not activate IsReplaying(0): ok={repRes.Succeeded}");
                int bulletsBefore = wRep.Party[0].Bullets;
                var echoLog = bRep.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Attack, 0)]);
                if (bRep.LastReplayEchoCount != 1 || wRep.Party[0].Bullets != bulletsBefore - 2 || !echoLog.Any(l => l.Contains("[REPLAY]")))
                    throw new InvalidOperationException($"#54 Replay did not echo Attack at end of turn: echoes={bRep.LastReplayEchoCount} bullets={wRep.Party[0].Bullets}/{bulletsBefore}.");
                // #56 Reset restarts battle from Round 1 (restores enemy HP, bullets, Turn=0, BattleRoundCount=0, clears Replay)
                wRep.Party[0].Fp = 100;
                if (!bRep.PartyResetArcana(0, 100) || !bRep.LastBattleResetTriggered || repFoe.Hp != 10000 || bRep.Turn != 0 || bRep.BattleRoundCount != 0 || bRep.IsReplaying(0) || wRep.Party[0].Bullets != 6)
                    throw new InvalidOperationException($"#56 Reset did not restart battle cleanly: reset={bRep.LastBattleResetTriggered} foeHp={repFoe.Hp} turn={bRep.Turn} round={bRep.BattleRoundCount} bullets={wRep.Party[0].Bullets}.");
            }

            // Retail #62 Synchronizer live status mirroring & #146 Corpse Ring battle-start / heal MaxHP=1 clamping.
            {
                var wSync = new Wild3World(64);
                wSync.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 60, 20, 60, 6) { Fp = 100 });
                var syncEnemy = new Wild3Enemy("SyncFoe", 5000, 50, 10, 10, 10) { SynchronizerRate = 100 };
                var bSync = new Wild3Battle(5, wSync, [syncEnemy], randomSeed: 62);
                wSync.Party[0].Fp = 100;
                if (!bSync.PartySynchronizerArcana(0, 0, 48) || bSync.GetSynchronizedAlly(0) != 0)
                    throw new InvalidOperationException("#62 Synchronizer did not bind enemy 0 to ally 0.");
                if (!bSync.EnemyInflictStatus(0, 0, Wild3Status.Poison) || !syncEnemy.Status.HasFlag(Wild3Status.Poison) || !bSync.LastSynchronizedMirroredStatus.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException($"#62 Synchronizer did not mirror Poison to bound enemy: status={syncEnemy.Status}.");

                var wCr = new Wild3World(64);
                wCr.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                wCr.Party.Add(new Wild3PartyMember("Jet", 25, 2000, 60, 20, 60, 6) { Hp = 1500, Fp = 100 });
                wCr.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 60, 20, 60, 6) { Hp = 1500, Fp = 100 });
                var bCr = new Wild3Battle(6, wCr, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10)], randomSeed: 146);
                if (wCr.Party[0].Hp != 1)
                    throw new InvalidOperationException($"#146 Corpse Ring must clamp living HP to 1 at battle start: hp={wCr.Party[0].Hp}.");
                wCr.Party[0].Fp = 50;
                bCr.PartyHealArcana(0, 0, 12);
                wCr.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wCr.SetItemCount(Wild3ItemIds.ReviveFruit, 2);
                wCr.SetItemCount(Wild3ItemIds.Ambrosia, 2);
                bCr.PartyUseItem(Wild3ItemIds.HealBerry, 0, 0);
                bCr.PartyMystic(0, Wild3ItemIds.HealBerry);
                wCr.Party[0].Hp = 0;
                bCr.PartyUseItem(Wild3ItemIds.ReviveFruit, 0, 1);
                if (wCr.Party[0].Hp != 1)
                    throw new InvalidOperationException($"#146 Corpse Ring must clamp ReviveFruit to 1 HP: hp={wCr.Party[0].Hp}.");
                wCr.Party[0].Hp = 0;
                bCr.PartyUseItem(Wild3ItemIds.Ambrosia, 0, 1);
                if (wCr.Party[0].Hp != 1)
                    throw new InvalidOperationException($"#146 Corpse Ring must clamp Ambrosia to 1 HP: hp={wCr.Party[0].Hp}.");
                wCr.Party[0].Fp = 50;
                bCr.PartyMystic(0, Wild3ItemIds.Ambrosia);
                if (wCr.Party[0].Hp != 1)
                    throw new InvalidOperationException($"#146 Corpse Ring must clamp all battle healing and revives to 1 HP: hp={wCr.Party[0].Hp}.");
            }

            // Live combat, initiative, and field Personal Skill resolution through Medium Gears (#37..#91) + #59 Gun Hero (0x0018ED98).
            {
                var psRecs = new Wild3PersonalSkillRecord[60];
                psRecs[0] = new Wild3PersonalSkillRecord(1, 4, 37, 4);   // Poison Ward (Moonstone #37)
                psRecs[13] = new Wild3PersonalSkillRecord(1, 4, 48, 3);  // Fire Ward (Fire Ring #48)
                psRecs[43] = new Wild3PersonalSkillRecord(4, 1, 78, 2);  // ECN Gauge Charge (#78)
                psRecs[47] = new Wild3PersonalSkillRecord(10, 4, 82, 1); // MTC Recovery (#82)
                psRecs[53] = new Wild3PersonalSkillRecord(3, 1, 85, 2);  // Eagle Eye (Weather Vane #85)
                psRecs[55] = new Wild3PersonalSkillRecord(3, 1, 87, 1);  // Initiative (#87)
                psRecs[57] = new Wild3PersonalSkillRecord(2, 4, 89, 0);  // Disarm (#89)
                psRecs[59] = new Wild3PersonalSkillRecord(100, 1, 91, 0);// Gun Hero (Sheriff Star #91)

                var wPs = new Wild3World(64) { PersonalSkillRecords = psRecs };
                wPs.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 60, 20, 60, 6) { Bullets = 2, Fp = 50, Luck = Wild3Luck.Normal });
                wPs.Party.Add(new Wild3PartyMember("Jet", 25, 2000, 60, 20, 60, 6) { Bullets = 2, Fp = 50, Luck = Wild3Luck.Normal });
                wPs.EquipMediumSlot(0, 0, 0);
                wPs.EquipMediumSlot(0, 2, 5);
                // Slot 0 Medium 0 (4 retail gear slots): Moonstone (#37, PS#0), Fire Ring (#48, PS#13), MTC (#82, PS#47), Sheriff Star (#91, PS#59)
                foreach ((int gId, int psId) in new (int, int)[] { (37, 0), (48, 13), (82, 47), (91, 59) })
                {
                    wPs.SetItemCount(gId, 1);
                    if (wPs.AttachGearToMedium(0, gId, psId) != psId)
                        throw new InvalidOperationException($"AttachGearToMedium failed for gear={gId} ps={psId}.");
                }
                // Slot 2 Medium 5: ECN Gauge Charge (#78, PS#43) & Disarm (#89, PS#57) — also verifies multi-slot Medium Gear aggregation!
                foreach ((int gId, int psId) in new (int, int)[] { (78, 43), (89, 57) })
                {
                    wPs.SetItemCount(gId, 1);
                    if (wPs.AttachGearToMedium(5, gId, psId) != psId)
                        throw new InvalidOperationException($"AttachGearToMedium failed for medium 5 gear={gId} ps={psId}.");
                }
                // Live battle: Moonstone rank 1 + Gun Hero => rank 4 (0% Poison susceptibility), Fire Ring rank 1 + Gun Hero => rank 4 (0 Fire damage).
                var bPs = new Wild3Battle(7, wPs, [new Wild3Enemy("Mage", 5000, 120, 10, 120, 10)], randomSeed: 18);
                if (bPs.EnemyInflictStatus(0, 0, Wild3Status.Poison))
                    throw new InvalidOperationException("Medium Gear Moonstone + #59 Gun Hero must grant 100% Poison immunity in live combat.");
                if (bPs.EnemyMagicAttack(0, 0, 4, Wild3Element.Fire) != 0)
                    throw new InvalidOperationException("Medium Gear Fire Ring + #59 Gun Hero must negate Fire magic damage in live combat.");
                // Live field: ECN Gauge Charge Gear + MTC Recovery rank 1 boosted by Gun Hero to rank 4 (25,000 steps) + Disarm boosted to rank 4 (100% at Luck Normal=2, threshold 6).
                if (wPs.RetailPostBattleEcnRecharge() != 2)
                    throw new InvalidOperationException($"Medium Gear ECN Gauge Charge must increase post-battle recharge to 2: got {wPs.RetailPostBattleEcnRecharge()}.");
                wPs.Party[0].MaxMtc = 4;
                wPs.Party[0].Mtc = 2;
                if (wPs.AdvanceMtcRecoverySteps(25000) != 1 || wPs.Party[0].Mtc != 3)
                    throw new InvalidOperationException($"Medium Gear MTC Recovery + #59 Gun Hero must restore 1 MTC at 25,000 steps: mtc={wPs.Party[0].Mtc}.");
                // Live initiative: 4 Weather Vanes (#85 Eagle Eye) on equipped Mediums prevent Surrounded.
                wPs.Party.Add(new Wild3PartyMember("Clive", 25, 2000, 60, 20, 60, 6));
                wPs.Party.Add(new Wild3PartyMember("Gallows", 25, 2000, 60, 20, 60, 6));
                wPs.SetItemCount(85, 4);
                for (int i = 0; i < 4; i++)
                {
                    wPs.EquipMediumSlot(i, 1, i + 1);
                    if (wPs.AttachGearToMedium(i + 1, 85, 53) != 53)
                        throw new InvalidOperationException($"AttachGearToMedium failed for Weather Vane on medium {i + 1}.");
                }
                if (Wild3Battle.RollEncounterInitiative(0, 100, 0, 0, wPs.Party, new Random(1), wPs) != Wild3EncounterInitiative.Normal)
                    throw new InvalidOperationException("Medium Gear Weather Vane (#85 Eagle Eye) must prevent Surrounded encounters.");
                string psFmt = wPs.FormatEffectivePersonalSkills(0);
                if (!psFmt.Contains("POIW+4", StringComparison.Ordinal) || !psFmt.Contains("FIRW+4", StringComparison.Ordinal) || !psFmt.Contains("HERO+1", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatEffectivePersonalSkills must reflect attached Medium Gears + Gun Hero: '{psFmt}'.");
                // Swapping Medium 0 from Virginia to Jet transfers Sheriff Star + Moonstone immunity live.
                wPs.EquipMediumSlot(1, 0, 0);
                if (bPs.EnemyInflictStatus(0, 1, Wild3Status.Poison))
                    throw new InvalidOperationException("Swapping Medium with Moonstone + Sheriff Star to Jet must transfer live Poison immunity.");
            }

            // Retail 22 non-consumed Mystic Ward Gears (#37..#45), Elemental Rings (#48..#55), Key Items (#128/#130/#131/#140/#153), F#93 Bone spoil, and Ambrosia/Nectar KoCount parity.
            {
                var wMy = new Wild3World(64);
                wMy.Party.Add(new Wild3PartyMember("Virginia", 30, 1200, 60, 20, 80, 6) { Hp = 400, Fp = 100, Status = Wild3Status.Poison, KoCount = 2 });
                wMy.Party.Add(new Wild3PartyMember("Jet", 30, 1200, 60, 20, 40, 6) { Hp = 500, Fp = 50, Status = Wild3Status.Poison | Wild3Status.Bronze, KoCount = 1 });
                wMy.EquipMediumSlot(0, 0, 2); // Fiery Rage for Ark Scepter Randomizer pool
                wMy.SetItemCount(Wild3ItemIds.Moonstone, 1);
                wMy.SetItemCount(Wild3ItemIds.HolyAnkh, 1);
                wMy.SetItemCount(Wild3ItemIds.FireRing, 1);
                wMy.SetItemCount(Wild3ItemIds.Teardrop, 1);
                wMy.SetItemCount(Wild3ItemIds.KizimFire, 1);
                wMy.SetItemCount(Wild3ItemIds.AndroSeal, 1);
                wMy.SetItemCount(Wild3ItemIds.ArkScepter, 1);
                wMy.SetItemCount(Wild3ItemIds.Bone, 1);
                wMy.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                wMy.SetItemCount(Wild3ItemIds.Nectar, 1);
                var bMy = new Wild3Battle(Wild3Battle.ZavergaZeinFormationId, wMy, [new Wild3Enemy("Zaverga Zein", 5000, 80, 10, 80, 10, monsterId: 300)], randomSeed: 42);

                // Reusable Ward Gears cure party ailments without consumption.
                wMy.Party[0].Fp = 100;
                if (bMy.PartyMystic(0, Wild3ItemIds.Moonstone) != 2 || wMy.GetItemCount(Wild3ItemIds.Moonstone) != 1
                    || wMy.Party[0].Status.HasFlag(Wild3Status.Poison) || wMy.Party[1].Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("Mystic #37 Moonstone must cure party Poison without consuming the Gear.");
                if (bMy.PartyMystic(0, Wild3ItemIds.HolyAnkh) != 1 || wMy.GetItemCount(Wild3ItemIds.HolyAnkh) != 1
                    || wMy.Party[1].Status.HasFlag(Wild3Status.Bronze))
                    throw new InvalidOperationException("Mystic #45 Holy Ankh must cure party Bronze without consuming the Gear.");

                // Reusable Elemental Rings attach element to all living allies' ARMs (SCUS_972.03 0x0020EC34).
                wMy.Party[0].Fp = 100;
                if (bMy.PartyMystic(0, Wild3ItemIds.FireRing) != 2 || wMy.GetItemCount(Wild3ItemIds.FireRing) != 1
                    || bMy.GetAttachedElement(0) != Wild3Element.Fire || bMy.GetAttachedElement(1) != Wild3Element.Fire)
                    throw new InvalidOperationException("Mystic #51 Fire Ring must attach Fire to all living allies' ARMs without consuming the Ring.");

                // Reusable #140 Teardrop heals all living allies up to EffectiveBattleMaxHp (0x0018DD90: Virginia KoCount=2 -> 768, Jet KoCount=1 -> 960; total healed 368+460=828).
                wMy.Party[0].Fp = 100;
                int tearHeal = bMy.PartyMystic(0, Wild3ItemIds.Teardrop);
                if (tearHeal != 828 || wMy.Party[0].Hp != 768 || wMy.Party[1].Hp != 960 || wMy.GetItemCount(Wild3ItemIds.Teardrop) != 1)
                    throw new InvalidOperationException($"Mystic #140 Teardrop must heal living party to EffectiveBattleMaxHp (768/960) without consumption: healed={tearHeal} hp0={wMy.Party[0].Hp} hp1={wMy.Party[1].Hp}.");

                // Reusable #131 Kizim Fire, #130 Andro Seal, #128 Ark Scepter, #153 Bone.
                wMy.Party[0].Fp = 100;
                int kfDmg = bMy.PartyMystic(0, Wild3ItemIds.KizimFire);
                wMy.Party[0].Fp = 100;
                int asDmg = bMy.PartyMystic(0, Wild3ItemIds.AndroSeal);
                wMy.Party[0].Fp = 100;
                int arkRes = bMy.PartyMystic(0, Wild3ItemIds.ArkScepter);
                wMy.Party[0].Fp = 100;
                int boneRes = bMy.PartyMystic(0, Wild3ItemIds.Bone);
                if (kfDmg <= 0 || asDmg <= 0 || arkRes <= 0 || boneRes != 2
                    || wMy.GetItemCount(Wild3ItemIds.KizimFire) != 1 || wMy.GetItemCount(Wild3ItemIds.AndroSeal) != 1
                    || wMy.GetItemCount(Wild3ItemIds.ArkScepter) != 1 || wMy.GetItemCount(Wild3ItemIds.Bone) != 1)
                    throw new InvalidOperationException($"Reusable Key Item Mystic failure: kf={kfDmg} as={asDmg} ark={arkRes} bone={boneRes}.");

                // PartyMystic(Nectar) & PartyUseItem(Nectar) clear KoCount = 0 (0x0020EF60); Ambrosia does NOT clear KoCount.
                wMy.Party[0].Fp = 100;
                if (bMy.PartyMystic(0, Wild3ItemIds.Nectar) <= 0 || wMy.Party[0].KoCount != 0 || wMy.Party[1].KoCount != 0)
                    throw new InvalidOperationException("Mystic #13 Nectar must trigger on KoCount > 0 and clear KoCount.");
                wMy.Party[0].KoCount = 3;
                wMy.Party[0].Hp = 100;
                if (bMy.PartyUseItem(Wild3ItemIds.Ambrosia, 0) <= 0 || wMy.Party[0].KoCount != 3)
                    throw new InvalidOperationException("PartyUseItem #15 Ambrosia must restore HP without clearing KoCount (0x0021128C).");
                wMy.SetItemCount(Wild3ItemIds.Nectar, 1);
                wMy.Party[0].KoCount = 2;
                if (bMy.PartyUseItem(Wild3ItemIds.Nectar, 0) <= 0 || wMy.Party[0].KoCount != 0)
                    throw new InvalidOperationException("PartyUseItem #13 Nectar must return >0 and clear KoCount = 0 at full HP.");

                // F#93 Zaverga Zein guarantees #153 Bone spoil on defeat (SCUS_972.03 0x001FFFB8..0x001FFFD8).
                bMy.Enemies[0].Hp = 1;
                int beforeBone = wMy.GetItemCount(Wild3ItemIds.Bone);
                bMy.PartyAttack(0, 0);
                if (bMy.Outcome != Wild3BattleOutcome.Victory || wMy.GetItemCount(Wild3ItemIds.Bone) != beforeBone + 1)
                    throw new InvalidOperationException($"F#93 Zaverga Zein defeat must guarantee #153 Bone spoil: outcome={bMy.Outcome} bones={wMy.GetItemCount(Wild3ItemIds.Bone)}.");
                // Retail SCUS_972.03 0x005BEC68 LastBattleRoundCount (1-round & 2-round victory) and Gunner's Heaven arena party backup/restore (t10.bin #1..#4).
                if (wMy.LastBattleRoundCount != 1)
                    throw new InvalidOperationException($"1-round victory must record LastBattleRoundCount=1, got {wMy.LastBattleRoundCount}.");
                var bTwo = new Wild3Battle(0, wMy, [new Wild3Enemy("Gob", 2000, 10, 0, 10, 0, monsterId: 1)], randomSeed: 7);
                bTwo.ExecuteEndOfRoundMonsterMechanics();
                bTwo.Enemies[0].Hp = 1;
                bTwo.PartyAttack(0, 0);
                if (bTwo.Outcome != Wild3BattleOutcome.Victory || wMy.LastBattleRoundCount != 2)
                    throw new InvalidOperationException($"2-round victory must record LastBattleRoundCount=2, got {wMy.LastBattleRoundCount}.");
                wMy.Party[0].Hp = 777;
                wMy.Party[0].Fp = 45;
                wMy.Party[0].Status = Wild3Status.Poison;
                wMy.BackupPartyForArena();
                wMy.Party[0].Hp = 10;
                wMy.Party[0].Fp = 99;
                wMy.Party[0].Status = Wild3Status.Bronze;
                if (!wMy.RestorePartyFromArena() || wMy.Party[0].Hp != 777 || wMy.Party[0].Fp != 45 || wMy.Party[0].Status != Wild3Status.Poison)
                    throw new InvalidOperationException("Wild3World.RestorePartyFromArena did not restore snapshotted Gunner's Heaven party state.");
                if (wMy.RestorePartyFromArena())
                    throw new InvalidOperationException("Wild3World.RestorePartyFromArena must clear snapshot after restore.");
            }

            // Retail out-of-battle Medium-Gear GreenThumb healing, Nectar/Ambrosia KoCount cleanup, RightHalf+LeftHalf->TapedPhoto, and custom-name ResolveDrifterSlot.
            {
                var wFld = new Wild3World(64);
                wFld.Party.Add(new Wild3PartyMember("Ace", 20, 1000, 60, 20, 40, 6) { Drifter = 1, Hp = 100, KoCount = 2 });
                wFld.Party.Add(new Wild3PartyMember("Doc", 20, 1000, 60, 20, 40, 6) { Drifter = 2, Hp = 1000, KoCount = 1 });
                if (Wild3World.ResolveDrifterSlot(wFld.Party[0]) != 1 || Wild3World.ResolveDrifterSlot(wFld.Party[1]) != 2)
                    throw new InvalidOperationException("ResolveDrifterSlot must honor Drifter ID over custom Enter Name renames.");

                // SCUS_972.03 0x00225B90..0x00225C2C: Camp HealBerry heals flat 300 HP (NO #48 Green Thumb in Camp; Green Thumb runs in Battle only).
                wFld.EquipMediumSlot(0, 0, 0);
                int gtPsId = Wild3World.PersonalSkillRecordIndex(Wild3PersonalSkill.GreenThumb);
                wFld.SetItemCount(75, 1);
                wFld.AttachGearToMedium(0, 75, gtPsId);
                wFld.SetItemCount(Wild3ItemIds.HealBerry, 2);
                int campHeal = wFld.HealMemberWithItem(Wild3ItemIds.HealBerry, 0);
                if (campHeal != 300)
                    throw new InvalidOperationException($"Camp HealMemberWithItem (0x00225BFC) must heal flat 300 HP without Green Thumb: got {campHeal}.");

                // Out-of-battle Nectar clears KoCount = 0 (0x00225F20); Ambrosia (0x0022605C) is single-target HP+status and does NOT clear KoCount.
                wFld.SetItemCount(Wild3ItemIds.Nectar, 2);
                if (!wFld.UseItemOutOfBattle(Wild3ItemIds.Nectar, 1, out _) || wFld.Party[1].KoCount != 0)
                    throw new InvalidOperationException("Out-of-battle Nectar must trigger on KoCount > 0 at full HP and clear KoCount.");
                wFld.Party[1].KoCount = 3;
                var (bestUsed, _) = wFld.HealBestOutOfBattle(1);
                if (bestUsed != Wild3ItemIds.Nectar || wFld.Party[1].KoCount != 0)
                    throw new InvalidOperationException($"HealBestOutOfBattle must use Nectar to clear KoCount: used={bestUsed} ko={wFld.Party[1].KoCount}.");
                wFld.Party[0].KoCount = 2;
                wFld.Party[0].Hp = 100;
                wFld.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                int effMax0 = wFld.EffectiveMaxHp(wFld.Party[0]);
                if (!wFld.UseItemOutOfBattle(Wild3ItemIds.Ambrosia, 0, out _) || wFld.Party[0].Hp != effMax0 || wFld.Party[0].KoCount != 2)
                    throw new InvalidOperationException($"Out-of-battle Ambrosia (0x0022605C) must restore EffectiveMaxHp ({effMax0}) without clearing KoCount: hp={wFld.Party[0].Hp}, ko={wFld.Party[0].KoCount}.");

                // Right Half (#132) + Left Half (#175) -> Taped Photo (#133).
                wFld.SetItemCount(Wild3ItemIds.RightHalf, 1);
                wFld.SetItemCount(Wild3ItemIds.LeftHalf, 1);
                if (!wFld.UseItemOutOfBattle(Wild3ItemIds.RightHalf, 0, out string photoMsg)
                    || wFld.GetItemCount(Wild3ItemIds.RightHalf) != 0 || wFld.GetItemCount(Wild3ItemIds.LeftHalf) != 0
                    || wFld.GetItemCount(Wild3ItemIds.TapedPhoto) != 1 || !photoMsg.Contains("Taped Photo", StringComparison.Ordinal))
                    throw new InvalidOperationException($"RightHalf+LeftHalf must combine into TapedPhoto: msg={photoMsg}.");
            }

            // Retail #467 Great Booster (0x403F MAG+AIM buffs), SF=9 (#385 Will-o'-the-Wisp), #491/#562 Unlucky cumulative Luck down, and exact Flags1 & 0x40 mode shifts (#225/#226/#580/#753/#781).
            {
                var wModes = new Wild3World(64);
                wModes.Party.Add(new Wild3PartyMember("Virginia", 40, 2500, 180, 90, 60, 6) { Drifter = 0, Hp = 2500 });
                var actions = new Wild3ActionRecord[800];
                actions[225] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x40, Flags1: 0x40, Kind: 2, NameId: 225, SpecialFormula: 0, ActionSubKind: 2, BuffBits: 0x0002, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 6, SfxBankId: 0);
                actions[226] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x40, Flags1: 0x40, Kind: 2, NameId: 226, SpecialFormula: 0, ActionSubKind: 2, BuffBits: 0x0010, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 6, SfxBankId: 0);
                actions[385] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x01, Flags1: 0x00, Kind: 1, NameId: 385, SpecialFormula: 9, ActionSubKind: 0, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                actions[467] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x00, Kind: 2, NameId: 467, SpecialFormula: 0, ActionSubKind: 0, BuffBits: 0x403F, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 0, SfxBankId: 0);
                actions[491] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x00, Kind: 2, NameId: 491, SpecialFormula: 0, ActionSubKind: 3, BuffBits: 0, DebuffBits: 0x0040, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                actions[580] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x40, Kind: 2, NameId: 580, SpecialFormula: 0, ActionSubKind: 0, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                actions[753] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x40, Flags1: 0x40, Kind: 2, NameId: 753, SpecialFormula: 0, ActionSubKind: 0, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                actions[781] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x40, Flags1: 0x40, Kind: 2, NameId: 781, SpecialFormula: 0, ActionSubKind: 0, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 6, SfxBankId: 0);

                static Wild3MonsterAiRule AlwaysUse(int actId) => new(0, actId, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0);
                var dario = new Wild3Enemy("Dario", 500, 40, 20, 40, 10, weakElement: Wild3Element.Fire, monsterId: 349) { AiRules = [AlwaysUse(225)] };
                var romero = new Wild3Enemy("Romero", 500, 40, 20, 40, 10, weakElement: Wild3Element.Ice, monsterId: 352) { AiRules = [AlwaysUse(226)] };
                var wisp = new Wild3Enemy("Will-o'-the-Wisp", 500, 40, 20, 90, 10, monsterId: 108) { AiRules = [AlwaysUse(385)] };
                var pumpkin = new Wild3Enemy("Great Pumpkin", 500, 40, 20, 80, 10, monsterId: 78, magic: 80, aim: 100) { AiRules = [AlwaysUse(467)] };
                var melchom = new Wild3Enemy("Melchom", 500, 40, 20, 40, 10, monsterId: 103) { AiRules = [AlwaysUse(491)] };
                var doppel = new Wild3Enemy("Doppelganger", 500, 40, 20, 40, 10, monsterId: 135) { AiRules = [AlwaysUse(580)] };
                var fungus = new Wild3Enemy("Moss Fungus", 500, 40, 20, 40, 10, monsterId: 406) { AiRules = [AlwaysUse(753)] };
                var chamel = new Wild3Enemy("Black Chameleon", 500, 40, 20, 40, 10, weakElement: Wild3Element.Fire, monsterId: 106) { AiRules = [AlwaysUse(781)] };
                var bModes = new Wild3Battle(0, wModes, [dario, romero, wisp, pumpkin, melchom, doppel, fungus, chamel], randomSeed: 7, actions: actions);

                bModes.EnemyTakeTurn(0, 0); // #225 Zips up.: DEF+, must NOT shift weakness
                if (!dario.DefenseBoosted || dario.WeakElement != Wild3Element.Fire || bModes.LastEnemyShiftedWeakness != Wild3Element.None)
                    throw new InvalidOperationException("#225 Zips up. must boost DEF without shifting elemental weakness.");

                bModes.EnemyTakeTurn(1, 0); // #226 Loses nerve.: EVA+ (BuffBits 0x0010), must NOT shift weakness
                if (!romero.EvaBoosted || romero.DefenseHalved || romero.WeakElement != Wild3Element.Ice || bModes.LastEnemyShiftedWeakness != Wild3Element.None)
                    throw new InvalidOperationException("#226 Loses nerve. must boost EVA (0x0010) without shifting elemental weakness.");

                int wispDmg = bModes.EnemyTakeTurn(2, 0); // #385 SF=9 Will-o'-the-Wisp magic
                if (wispDmg <= 0)
                    throw new InvalidOperationException($"#385 SF=9 Will-o'-the-Wisp must deal >0 living-ally-scaled magic damage: got {wispDmg}.");

                bModes.EnemyTakeTurn(3, 0); // #467 Great Booster 0x403F
                if (!pumpkin.Charged || !pumpkin.DefenseBoosted || !pumpkin.MagicBoosted || !pumpkin.MagicDefenseBoosted
                    || !pumpkin.EvaBoosted || !pumpkin.SpeedBoosted || !pumpkin.AimBoosted
                    || pumpkin.EffectiveMagic != 80 || pumpkin.EffectiveAim != 200)
                    throw new InvalidOperationException("#467 Great Booster (0x403F) must boost ATT, DEF, MAG, MGR, EVA, RFX, and AIM.");

                bModes.PartyLuckUpArcana(0, 0, fpCost: 0); // +0x26F7 Lucky (+1)
                bModes.EnemyTakeTurn(4, 0); // SCUS_972.03 0x20AE84..0x20AE88: #491 Unlucky sets +0x2707 (-1) and clears +0x26F7 Lucky
                if (bModes.GetMemberLuckDelta(0) != -1)
                    throw new InvalidOperationException($"#491 Unlucky must clear Lucky (+0x26F7) and apply Luck Down (+0x2707, -1): got {bModes.GetMemberLuckDelta(0)}.");
                bModes.EnemyTakeTurn(4, 0); // 0x20AE60: already active, does not stack below -1
                if (bModes.GetMemberLuckDelta(0) != -1)
                    throw new InvalidOperationException($"Repeat #491 Unlucky must not stack below -1 (0x20AE60): got {bModes.GetMemberLuckDelta(0)}.");

                bModes.EnemyTakeTurn(5, 0); // #580 Install Data clones Virginia's stats
                if (doppel.Attack < wModes.Party[0].Attack || doppel.Magic < wModes.Party[0].SpellPower || doppel.Defense < wModes.Party[0].Defense || doppel.MagicDefense < wModes.Party[0].SpellDefense)
                    throw new InvalidOperationException($"#580 Install Data must mirror target Drifter stats: atk={doppel.Attack} mag={doppel.Magic}.");

                bModes.EnemyTakeTurn(6, 0); // #753 Float lifts Moss Fungus airborne
                if (!fungus.Airborne || fungus.WeakElement != Wild3Element.None)
                    throw new InvalidOperationException("#753 Float must set Airborne=true without shifting weakness.");

                bModes.EnemyTakeTurn(7, 0); // #781 Switched elemental weakness! still shifts weakness
                if (chamel.WeakElement == Wild3Element.Fire || bModes.LastEnemyShiftedWeakness == Wild3Element.None)
                    throw new InvalidOperationException("#781 Switched elemental weakness! must shift Black Chameleon's weakness.");
            }

            // Retail #515 Arcana Disaster (8 elemental strikes), #399 Eject, #420 Earthquake (Scope=0xF both-sides), and #240 Bright Blast (0x0400 Paralysis cure).
            {
                var wSpec = new Wild3World(64);
                wSpec.Party.Add(new Wild3PartyMember("Virginia", 60, 4000, 120, 80, 60, 6) { Drifter = 0, Hp = 4000 });
                wSpec.Party.Add(new Wild3PartyMember("Jet", 60, 4000, 120, 80, 60, 6) { Drifter = 1, Hp = 4000 });
                var acts = new Wild3ActionRecord[600];
                acts[240] = new Wild3ActionRecord(0x0040, 0, 0, 3, Flags0: 0, Flags1: 0, Kind: 2, NameId: 240, SpecialFormula: 0, ActionSubKind: 1, BuffBits: 0, DebuffBits: 0, StatusBits: 0x0400, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                acts[399] = new Wild3ActionRecord(0x0000, 0, 0, 0, Flags0: 0, Flags1: 0, Kind: 2, NameId: 399, SpecialFormula: 0, ActionSubKind: 2, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 15, SfxBankId: 0);
                acts[420] = new Wild3ActionRecord(0x0004, 0, 0, 2, Flags0: 0, Flags1: 0, Kind: 2, NameId: 420, SpecialFormula: 0, ActionSubKind: 0, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 15, SfxBankId: 0);
                acts[515] = new Wild3ActionRecord(0x0000, 0, 0, 4, Flags0: 0, Flags1: 0, Kind: 1, NameId: 515, SpecialFormula: 0, ActionSubKind: 6, BuffBits: 0, DebuffBits: 0, StatusBits: 0, SpecialStatusBits: 0, TargetScope: 1, SfxBankId: 0);
                if (!acts[515].IsMagicAttack)
                    throw new InvalidOperationException("#515 Arcana Disaster (ActionSubKind=6, Kind=1) must report IsMagicAttack=true.");
                if (acts[240].CureStatusMask != Wild3Status.Paralysis)
                    throw new InvalidOperationException($"#240 Bright Blast (StatusBits=0x0400) must decode CureStatusMask=Paralysis, got {acts[240].CureStatusMask}.");

                static Wild3MonsterAiRule UseAct(int actId) => new(0, actId, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0);

                // #515 Arcana Disaster: 8 consecutive elemental strikes
                var nega = new Wild3Enemy("Nega Filgaia", 9999, 120, 40, 120, 20, monsterId: 383, magic: 160) { AiRules = [UseAct(515)] };
                var bDis = new Wild3Battle(128, wSpec, [nega], randomSeed: 3, actions: acts);
                int disDmg = bDis.EnemyTakeTurn(0, 0);
                if (bDis.LastArcanaDisasterHitCount != 8 || disDmg <= 0)
                    throw new InvalidOperationException($"#515 Arcana Disaster must land 8 elemental strikes with >0 damage: hits={bDis.LastArcanaDisasterHitCount} dmg={disDmg}.");

                // #420 Earthquake (Scope=0xF): hits party AND other grounded enemy, skips airborne enemy
                var triffid = new Wild3Enemy("Triffid", 1000, 140, 20, 40, 10, monsterId: 73) { AiRules = [UseAct(420)] };
                var grounded = new Wild3Enemy("Gob", 1000, 40, 20, 40, 10, monsterId: 2);
                var flying = new Wild3Enemy("Floating", 1000, 40, 20, 40, 10, monsterId: 406) { Airborne = true };
                var bEq = new Wild3Battle(0, wSpec, [triffid, grounded, flying], randomSeed: 5, actions: acts);
                bEq.EnemyTakeTurn(0, 0);
                if (bEq.LastEnemyFriendlyFireDamage <= 0 || grounded.Hp >= 1000 || flying.Hp != 1000)
                    throw new InvalidOperationException($"#420 Earthquake (Scope=0xF) must damage grounded enemies and skip airborne ones: ff={bEq.LastEnemyFriendlyFireDamage} gHp={grounded.Hp} fHp={flying.Hp}.");

                // #240 Bright Blast (0x0400): cures Paralysis on hit
                wSpec.Party[0].Hp = 4000;
                wSpec.Party[0].Status = Wild3Status.Paralysis;
                var fairy = new Wild3Enemy("Fairylight", 800, 40, 20, 100, 10, monsterId: 107, magic: 100) { AiRules = [UseAct(240)] };
                var bBright = new Wild3Battle(0, wSpec, [fairy], randomSeed: 9, actions: acts);
                bBright.EnemyTakeTurn(0, 0);
                if (wSpec.Party[0].Status.HasFlag(Wild3Status.Paralysis) || bBright.LastEnemyCuredPartyStatus != Wild3Status.Paralysis)
                    throw new InvalidOperationException($"#240 Bright Blast must cure Paralysis on hit: status={wSpec.Party[0].Status} cured={bBright.LastEnemyCuredPartyStatus}.");

                // #399 Eject (Vacuumon / Voidra): forcibly ejects party out of battle
                var vacuumon = new Wild3Enemy("Vacuumon", 800, 40, 20, 40, 10, monsterId: 228) { AiRules = [UseAct(399)] };
                var bEject = new Wild3Battle(0, wSpec, [vacuumon], randomSeed: 11, actions: acts);
                bEject.EnemyTakeTurn(0, 0);
                if (!bEject.LastEnemyEjectedParty || bEject.Outcome != Wild3BattleOutcome.Escaped)
                    throw new InvalidOperationException($"#399 Eject must set LastEnemyEjectedParty=true and Outcome=Escaped: ejected={bEject.LastEnemyEjectedParty} outcome={bEject.Outcome}.");
            }

            // Retail BTLMON.BIN secondary normal-turn AI conditions (+0x0A: Amon Eraser/Feeble Mind, Janus Trinity, Todd Healing Factor) and on-death EXP-drain final attacks (M#178 Remnant #443, M#179 Dust Man #444).
            {
                var amonRules = new Wild3MonsterAiRule[]
                {
                    new(0, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    new(1, 43, 100, Wild3MonsterAiCondition.None, 0, 0, (Wild3MonsterCounterKind)Wild3MonsterAiCondition.PartyHasBuff, 0, 0),
                };
                if (!amonRules[1].HasSecondaryTurnCondition || amonRules[1].IsNormalRandomPool)
                    throw new InvalidOperationException("Secondary-condition AI rule (PartyHasBuff at +0x0A) must not enter IsNormalRandomPool.");
                var ctxNoBuff = new Wild3MonsterAiContext(BattleTurn: 1, SelfHpPercent: 100, SelfMonsterId: 156, AliveAllies: 1, AliveParty: 1);
                var ctxBuff = ctxNoBuff with { PartyHasBuff = true };
                if (Wild3MonsterArchive.SelectNormalTurnSlot(amonRules, ctxNoBuff, _ => 0) != 0)
                    throw new InvalidOperationException("Amon Eraser with SecondaryCondition=PartyHasBuff must not fire when party has no buffs.");
                if (Wild3MonsterArchive.SelectNormalTurnSlot(amonRules, ctxBuff, _ => 0) != 1)
                    throw new InvalidOperationException("Amon Eraser with SecondaryCondition=PartyHasBuff must fire in Pass 1 when party has a buff.");

                var wDeath = new Wild3World(64);
                wDeath.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 500, 40, 60, 6) { Drifter = 0, Hp = 1000, Experience = 5000 });
                wDeath.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 500, 40, 60, 6) { Drifter = 1, Hp = 1000, Experience = 5000 });
                var rem = new Wild3Enemy("Remnant", 10, 10, 1, 10, 10, monsterId: 178)
                {
                    AiRules = [new(1, 443, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, (Wild3MonsterCounterKind)23, 0, 0)],
                };
                var dust = new Wild3Enemy("Dust Man", 10, 10, 1, 10, 10, monsterId: 179)
                {
                    AiRules = [new(1, 444, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, (Wild3MonsterCounterKind)22, 0, 0)],
                };
                var bDeath = new Wild3Battle(0, wDeath, [rem, dust], randomSeed: 1);
                bDeath.PartyAttack(0, 0);
                if (wDeath.Party[0].Experience >= 5000 || wDeath.Party[1].Experience != 5000 || bDeath.LastEnemyDeathDrainedExp <= 0)
                    throw new InvalidOperationException($"M#178 Remnant #443 must drain killer EXP on death: p0={wDeath.Party[0].Experience} p1={wDeath.Party[1].Experience}.");
                int p0AfterRem = wDeath.Party[0].Experience;
                bDeath.PartyAttack(0, 1);
                if (wDeath.Party[0].Experience >= p0AfterRem || wDeath.Party[1].Experience >= 5000)
                    throw new InvalidOperationException($"M#179 Dust Man #444 must drain party EXP on death: p0={wDeath.Party[0].Experience} p1={wDeath.Party[1].Experience}.");
            }

            // Retail SCUS_972.03 0x00245370..0x00247B70 per-hit/post-action boss gimmicks & 0x0021CA00..0x0021CE74 post-counter overrides.
            {
                static Wild3World MakeGimmickWorld()
                {
                    var w = new Wild3World(1024);
                    w.Party.Add(new Wild3PartyMember("Virginia", 40, 2000, 120, 40, 120, 8) { Fp = 100, Bullets = 8 });
                    w.Party.Add(new Wild3PartyMember("Jet", 40, 2000, 120, 40, 80, 8) { Fp = 100, Bullets = 8 });
                    return w;
                }
                var gActs = new Wild3ActionRecord[800];
                gActs[1] = new Wild3ActionRecord(0x0000, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, -1, 0);
                gActs[255] = new Wild3ActionRecord(0x0000, 0, 0, 40, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 1, -1, 0);
                gActs[449] = new Wild3ActionRecord(0x0000, 0, 0, 10, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[510] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[549] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[550] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[551] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[552] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 6, -1, 0);
                gActs[587] = new Wild3ActionRecord(0x0000, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, -1, 0);

                // 1) F#49 Trask: Fire heats shell (c0=1), Ice shatters shell (c0=10), dropping DEF and clearing resistances.
                var traskAff = new Wild3ElementAffinities(Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist, Wild3Affinity.Resist);
                var trask = new Wild3Enemy("Trask", 5000, 60, 800, 100, 100, magic: 40, magicDefense: 10, reflex: 20, aim: 90, eva: 0, affinities: traskAff, monsterId: 281);
                var bTrask = new Wild3Battle(49, MakeGimmickWorld(), [trask], randomSeed: 1, actions: gActs);
                bTrask.PartyFireArcana(0, 0);
                if (bTrask.GetBattleCounter(0) != 1 || trask.Defense != 800)
                    throw new InvalidOperationException($"F#49 Trask Fire did not heat shell: c0={bTrask.GetBattleCounter(0)} DEF={trask.Defense}");
                bTrask.PartyIceArcana(0, 0);
                if (bTrask.GetBattleCounter(0) != 10 || trask.Defense >= 400 || trask.AffinityOf(Wild3Element.Earth) != Wild3Affinity.Normal)
                    throw new InvalidOperationException($"F#49 Trask Fire->Ice shell shatter failed: c0={bTrask.GetBattleCounter(0)} DEF={trask.Defense} earth={trask.AffinityOf(Wild3Element.Earth)}");

                // 2) F#53 Slickster: #28 Decelerate strips high EVA blur (c0=1).
                var slick = new Wild3Enemy("Slickster", 3000, 60, 40, 100, 100, eva: 999, monsterId: 328);
                var bSlick = new Wild3Battle(53, MakeGimmickWorld(), [slick], randomSeed: 1, actions: gActs);
                if (!bSlick.PartyDecelerateArcana(0) || bSlick.GetBattleCounter(0) != 1 || slick.Eva > 15)
                    throw new InvalidOperationException($"F#53 Slickster Decelerate EVA strip failed: c0={bSlick.GetBattleCounter(0)} EVA={slick.Eva}");

                // 3) F#64 Olivier: healing 8 times triggers -999,999 overfeed self-destruct!
                var olivier = new Wild3Enemy("Olivier", 20000, 100, 100, 100, 100, monsterId: 286) { Hp = 10000 };
                var bOliv = new Wild3Battle(64, MakeGimmickWorld(), [olivier], randomSeed: 1, actions: gActs);
                for (int feed = 1; feed <= 7; feed++)
                {
                    bOliv.PartyHealEnemy(0, 0, 100);
                    if (!olivier.Alive || bOliv.GetBattleCounter(1) != feed)
                        throw new InvalidOperationException($"F#64 Olivier feed {feed} state mismatch: alive={olivier.Alive} c1={bOliv.GetBattleCounter(1)}");
                }
                bOliv.PartyHealEnemy(0, 0, 100);
                if (olivier.Alive || bOliv.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"F#64 Olivier 8th feed did not self-destruct: hp={olivier.Hp} outcome={bOliv.Outcome}");

                // 3b) Retail Undead heal-damage reversal & Revive Fruit instant KO (BTLMON.BIN +0x66 UndeadRate, 0x00210B80)
                var wUnd = MakeGimmickWorld();
                wUnd.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wUnd.SetItemCount(Wild3ItemIds.ReviveFruit, 1);
                var zombie = new Wild3Enemy("Skeleton", 2000, 30, 10, 0, 0, monsterId: 172) { UndeadRate = 100 };
                var bUnd = new Wild3Battle(0, wUnd, [zombie], randomSeed: 1, actions: gActs);
                int undBerry = bUnd.PartyUseHealItemOnEnemy(0, Wild3ItemIds.HealBerry, 0);
                if (undBerry != -300 || !bUnd.LastHealEnemyReversedUndead || zombie.Hp != 1700 || wUnd.GetItemCount(Wild3ItemIds.HealBerry) != 1)
                    throw new InvalidOperationException($"Undead HealBerry reversal failed: res={undBerry} rev={bUnd.LastHealEnemyReversedUndead} hp={zombie.Hp}");
                int undRev = bUnd.PartyUseHealItemOnEnemy(0, Wild3ItemIds.ReviveFruit, 0);
                if (undRev >= 0 || zombie.Alive || wUnd.GetItemCount(Wild3ItemIds.ReviveFruit) != 0)
                    throw new InvalidOperationException($"Undead ReviveFruit instant-KO failed: res={undRev} hp={zombie.Hp}");

                // 4) F#71 Asgard: Thunder weakness/crit hit shatters barrier (c0=1) & restores DEF/MGR.
                var asg71 = new Wild3Enemy("Asgard", 6000, 60, 999, 100, 100, magicDefense: 999, weakElement: Wild3Element.Thunder, monsterId: 345);
                var bAsg71 = new Wild3Battle(71, MakeGimmickWorld(), [asg71], randomSeed: 1, actions: gActs);
                bAsg71.PartyThunderArcana(0, 0);
                if (bAsg71.GetBattleCounter(0) != 1 || asg71.Defense >= 900 || asg71.MagicDefense >= 900)
                    throw new InvalidOperationException($"F#71 Asgard Thunder barrier shatter failed: c0={bAsg71.GetBattleCounter(0)} DEF={asg71.Defense} MGR={asg71.MagicDefense}");

                // 5) F#74 Leehalt counter-echo & F#77 Melody -350 flat shield.
                var leehalt = new Wild3Enemy("Leehalt", 5000, 10, 10, 100, 100, magic: 10, magicDefense: 10, aim: 200, eva: 0, monsterId: 322)
                {
                    AiRules = [new(0, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bLee = new Wild3Battle(74, MakeGimmickWorld(), [leehalt], randomSeed: 1, actions: gActs);
                int leeHit = bLee.PartyAttack(0, 0);
                int hpBeforeEcho = bLee.World.Party[0].Hp;
                bLee.EnemyTakeTurn(0, 0);
                int echoTaken = hpBeforeEcho - bLee.World.Party[0].Hp;
                if (leeHit <= 0 || echoTaken != leeHit)
                    throw new InvalidOperationException($"F#74 Leehalt Slot 0 echo mismatch: dealt={leeHit} echoed={echoTaken}");

                var melody77 = new Wild3Enemy("Melody", 5000, 10, 10, 100, 100, eva: 0, monsterId: 326);
                var bMel77 = new Wild3Battle(77, MakeGimmickWorld(), [melody77], randomSeed: 1, actions: gActs);
                int melDmg = bMel77.PartyAttack(0, 0);
                if (melDmg != 0 || bMel77.GetBattleCounter(0) != 1)
                    throw new InvalidOperationException($"F#77 Melody -350 flat shield failed: dmg={melDmg} c0={bMel77.GetBattleCounter(0)}");

                // 6) F#102 Siegfried #50 Pickpocket seals #449 Teardrop.
                var sieg102 = new Wild3Enemy("Siegfried", 9000, 100, 20, 100, 100, monsterId: 354)
                {
                    AiRules =
                    [
                        new(0, 1, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                        new(4, 449, 100, Wild3MonsterAiCondition.BattleTurnEquals, 1, 0, Wild3MonsterCounterKind.None, 0, 0),
                    ],
                };
                var bSieg102 = new Wild3Battle(102, MakeGimmickWorld(), [sieg102], randomSeed: 1, actions: gActs);
                bSieg102.PartySteal(0, 0);
                bSieg102.EnemyTakeTurn(0, 0);
                if (bSieg102.GetBattleCounter(0) != 1 || bSieg102.LastEnemyActionId == 449)
                    throw new InvalidOperationException($"F#102 Siegfried Pickpocket did not seal #449 Teardrop: c0={bSieg102.GetBattleCounter(0)} act={bSieg102.LastEnemyActionId}");

                // 7) F#32 Opening Train & F#58 Janus #255 non-lethal clamps.
                var wTrain = MakeGimmickWorld();
                wTrain.Party[0].Hp = 10;
                var trainJanus = new Wild3Enemy("Janus", 500, 400, 10, 0, 0, aim: 200, eva: 0, monsterId: 331);
                var b32 = new Wild3Battle(32, wTrain, [trainJanus], randomSeed: 1, actions: gActs);
                b32.EnemyAttack(0, 0, actionPower: 20);
                if (wTrain.Party[0].Hp != 1)
                    throw new InvalidOperationException($"F#32 Opening Train lethal hit should clamp Drifter to 1 HP, got {wTrain.Party[0].Hp}");

                var w58 = MakeGimmickWorld();
                w58.Party[0].Hp = 10;
                var janus58 = new Wild3Enemy("Janus", 5000, 100, 10, 0, 0, magic: 400, aim: 200, monsterId: 340)
                {
                    AiRules = [new(0, 255, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b58 = new Wild3Battle(58, w58, [janus58], randomSeed: 1, actions: gActs);
                b58.EnemyTakeTurn(0, 0);
                if (w58.Party[0].Hp != 1)
                    throw new InvalidOperationException($"F#58 Janus #255 Ultranegative Rainbow should clamp Drifter to 1 HP, got {w58.Party[0].Hp}");

                // 8) F#81 Buer Light form shift, F#98 Ose Ice form shift, F#170 Death Mask <10% Form 1, F#313 Gespenst Light flag clear, F#104 Hydra Fire enrage.
                var twoForms = new Wild3MonsterStats[]
                {
                    new(198, 2000, 0, 0, 20, 60, 40, 40, 40, 40, 40, 20),
                    new(198, 2000, 0, 0, 20, 80, 20, 60, 20, 40, 40, 30),
                };
                var buer81 = new Wild3Enemy("Buer", 2000, 60, 40, 0, 0, monsterId: 198) { Forms = twoForms };
                var bBuer81 = new Wild3Battle(Wild3Battle.BuerFormationId, MakeGimmickWorld(), [buer81], randomSeed: 1, actions: gActs);
                bBuer81.PartyLightArcana(0, 0);
                if (buer81.CurrentFormIndex != 1 || bBuer81.GetBattleCounter(0) != 1)
                    throw new InvalidOperationException($"F#81 Buer Light form shift failed: form={buer81.CurrentFormIndex} c0={bBuer81.GetBattleCounter(0)}");

                var ose98 = new Wild3Enemy("Ose", 2000, 60, 40, 0, 0, monsterId: 291) { Forms = twoForms };
                var bOse98 = new Wild3Battle(Wild3Battle.OseFormationId, MakeGimmickWorld(), [ose98], randomSeed: 1, actions: gActs);
                bOse98.PartyIceArcana(0, 0);
                if (ose98.CurrentFormIndex != 1 || bOse98.GetBattleCounter(1) != 3)
                    throw new InvalidOperationException($"F#98 Ose Ice form shift failed: form={ose98.CurrentFormIndex} c1={bOse98.GetBattleCounter(1)}");

                var dm170 = new Wild3Enemy("Death Mask", 1000, 60, 10, 0, 0, monsterId: 191) { Hp = 120, Forms = twoForms };
                var bDm170 = new Wild3Battle(170, MakeGimmickWorld(), [dm170], randomSeed: 1, actions: gActs);
                bDm170.PartyAttack(0, 0);
                if (dm170.Alive && dm170.CurrentFormIndex != 1)
                    throw new InvalidOperationException($"F#170 Death Mask <10% Form 1 shift failed: hp={dm170.Hp} form={dm170.CurrentFormIndex}");

                var gesp313 = new Wild3Enemy("Gespenst", 4000, 60, 40, 0, 0, monsterId: 187);
                var bGesp = new Wild3Battle(313, MakeGimmickWorld(), [gesp313], randomSeed: 1, actions: gActs) { BattleFlagBit0Set = true };
                bGesp.PartyLightArcana(0, 0);
                if (bGesp.BattleFlagBit0Set)
                    throw new InvalidOperationException("F#313 Gespenst Light hit did not clear BattleFlagBit0Set.");

                var hydra104 = new Wild3Enemy("Hydra", 5000, 60, 20, 0, 0, aim: 200, eva: 0, monsterId: 269);
                var bHydra = new Wild3Battle(104, MakeGimmickWorld(), [hydra104], randomSeed: 1, actions: gActs);
                bHydra.PartyFireArcana(0, 0);
                bHydra.PartyFireArcana(0, 0);
                if (bHydra.GetBattleCounter(0) != 2)
                    throw new InvalidOperationException($"F#104 Hydra Fire enrage counter expected 2, got {bHydra.GetBattleCounter(0)}");

                // 9) F#122 Nega Filgaia opposite-element shift & F#125 Nega Filgaia escalation + Absorb-Overload -999,999 KO!
                var nf122 = new Wild3Enemy("Nega Filgaia", 5000, 60, 20, 0, 0, monsterId: 381);
                var bNf122 = new Wild3Battle(122, MakeGimmickWorld(), [nf122], randomSeed: 1, actions: gActs);
                bNf122.PartyFireArcana(0, 0);
                if (nf122.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Null || nf122.AffinityOf(Wild3Element.Ice) != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"F#122 opposite-element shift failed: fire={nf122.AffinityOf(Wild3Element.Fire)} ice={nf122.AffinityOf(Wild3Element.Ice)}");

                var nf125 = new Wild3Enemy("Nega Filgaia", 5000, 60, 20, 0, 0, monsterId: 384) { Hp = 4990 };
                var bNf125 = new Wild3Battle(125, MakeGimmickWorld(), [nf125], randomSeed: 1, actions: gActs);
                // Fire escalation: Normal -> Resist -> Null -> Absorb -> 4th Fire overflows MaxHP and instant-kills!
                bNf125.PartyFireArcana(0, 0);
                if (nf125.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Resist)
                    throw new InvalidOperationException($"F#125 1st Fire expected Resist, got {nf125.AffinityOf(Wild3Element.Fire)}");
                bNf125.PartyFireArcana(0, 0);
                if (nf125.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Null)
                    throw new InvalidOperationException($"F#125 2nd Fire expected Null, got {nf125.AffinityOf(Wild3Element.Fire)}");
                bNf125.PartyFireArcana(0, 0);
                if (nf125.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Absorb)
                    throw new InvalidOperationException($"F#125 3rd Fire expected Absorb, got {nf125.AffinityOf(Wild3Element.Fire)}");
                nf125.Hp = 4990;
                bNf125.PartyFireArcana(0, 0);
                if (nf125.Alive || bNf125.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"F#125 Absorb-Overload did not instant-kill Nega Filgaia: hp={nf125.Hp} outcome={bNf125.Outcome}");

                // 10) SCUS_972.03 0x0021CC60..0x0021CE74 & 0x0024791C: Final Boss M#389 Nega Filgaia elemental orb counter-formations
                // fire only on Weakness hits (0x21CC84) starting Round 5+ (0x21CE60: slti $1, $3, 5), reviving the matching orb and re-sealing stat=999 + Weak->Normal.
                var nf389 = new Wild3Enemy("Nega Filgaia", 30000, 100, 100, 0, 0, magic: 100, magicDefense: 100, reflex: 100, weakElement: Wild3Element.Fire, monsterId: 389);
                nf389.SetElementAffinity(Wild3Element.Water, Wild3Affinity.Weak);
                var b389 = new Wild3Battle(Wild3Battle.NegaFilgaiaFinalFormationId, MakeGimmickWorld(), [nf389], randomSeed: 1, actions: gActs);
                b389.PartyFireArcana(0, 0); // Round 1 (< 5): must NOT counter with #552 yet
                if (b389.LastEnemyCounterActionId != -1)
                    throw new InvalidOperationException($"M#389 must not orb-counter on Round 1 (< 5): got act={b389.LastEnemyCounterActionId}");
                for (int r = 0; r < 4; r++) b389.ExecuteEndOfRoundMonsterMechanics(); // advance to Round 5
                b389.PartyFireArcana(0, 0);
                if (b389.LastEnemyCounterActionId != 552 || nf389.Reflex != 999 || nf389.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Normal)
                    throw new InvalidOperationException($"M#389 Round 5+ Fire Weakness -> #552 Vanda Formation counter failed: act={b389.LastEnemyCounterActionId} RFX={nf389.Reflex} fire={nf389.AffinityOf(Wild3Element.Fire)}");
                b389.PartyFireArcana(0, 0); // Fire is now Normal (not Weak): must NOT counter again
                if (b389.LastEnemyCounterActionId != -1)
                    throw new InvalidOperationException($"M#389 must not orb-counter on non-Weakness Fire hit: got act={b389.LastEnemyCounterActionId}");
                b389.PartyWaterArcana(0, 0); // Water is Weak on Round 5+: triggers #549 Oricoflagamus Formation
                if (b389.LastEnemyCounterActionId != 549 || nf389.Magic != 999)
                    throw new InvalidOperationException($"M#389 Water Weakness -> #549 Oricoflagamus Formation counter failed: act={b389.LastEnemyCounterActionId} MAG={nf389.Magic}");

                var r46 = new Wild3Enemy("Romero", 2000, 20, 10, 0, 0, monsterId: 352)
                {
                    AiRules = [new(2, 587, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnPhysical, 100, 0)],
                };
                var j46 = new Wild3Enemy("Janus", 2000, 40, 10, 0, 0, monsterId: 332)
                {
                    AiRules = [new(1, 587, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var d46 = new Wild3Enemy("Dario", 2000, 20, 10, 0, 0, monsterId: 349);
                var b46c = new Wild3Battle(46, MakeGimmickWorld(), [r46, j46, d46], randomSeed: 1, actions: gActs);
                b46c.PartyAttack(0, 0);
                if (b46c.LastEnemyCounterEnemyIndex != 1)
                    throw new InvalidOperationException($"F#46 Romero slot-2 counter should redirect to Janus (index 1), got {b46c.LastEnemyCounterEnemyIndex}");
            }

            // Retail SCUS_972.03 0x0044E350 FormationCombatMode (+9>>5) & FormationLinearCorridor (+11>>5 bit 0) parity.
            {
                var fw = new Wild3World(256);
                fw.Party.Clear();
                fw.Party.Add(new Wild3PartyMember("Virginia", 10, 500, 80, 40, 40));
                fw.SetTransport(Wild3Transport.Foot);
                var bSand = new Wild3Battle(82, fw, [new Wild3Enemy("SandBoss", 500, 20, 10, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                if (!bSand.IsSandcraftBattle || bSand.IsLombardiaBattle || bSand.IsHorsebackBattle || bSand.EffectiveBattleTransport != Wild3Transport.Sandcraft)
                    throw new InvalidOperationException("FormationCombatMode.Sandcraft must force Sandcraft combat even when field ActiveTransport is Foot.");
                var bLomb = new Wild3Battle(99, fw, [new Wild3Enemy("SkyBoss", 500, 20, 10, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Lombardia);
                if (!bLomb.IsLombardiaBattle || bLomb.IsSandcraftBattle || bLomb.IsHorsebackBattle || bLomb.EffectiveBattleTransport != Wild3Transport.Lombardia)
                    throw new InvalidOperationException("FormationCombatMode.Lombardia must force Lombardia aerial combat even when field ActiveTransport is Foot.");
                var bHorse = new Wild3Battle(63, fw, [new Wild3Enemy("Diobarg", 500, 20, 10, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Horseback);
                if (!bHorse.IsHorsebackBattle || bHorse.IsSandcraftBattle || bHorse.IsLombardiaBattle || bHorse.EffectiveBattleTransport != Wild3Transport.Horse)
                    throw new InvalidOperationException("FormationCombatMode.Horseback must force Horseback combat even when field ActiveTransport is Foot.");
                // Retail SCUS_972.03 0x0018ED54..0x0018ED80: Sandcraft (0x10) and Lombardia (0x08) battles disable all Personal Skills; Foot & Horseback keep them.
                fw.Party[0].FpAdvanceRank = 4;
                fw.Party[0].AttackerRank = 3;
                fw.Party[0].CounterRank = 2;
                var bFootPs = new Wild3Battle(1, fw, [new Wild3Enemy("Gob", 200, 10, 5, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Foot);
                int footFp = fw.Party[0].Fp;
                var bHorsePs = new Wild3Battle(63, fw, [new Wild3Enemy("Diobarg", 200, 10, 5, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Horseback);
                int horseFp = fw.Party[0].Fp;
                var bSandPs = new Wild3Battle(82, fw, [new Wild3Enemy("SandBoss", 200, 10, 5, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                int sandFp = fw.Party[0].Fp;
                var bLombPs = new Wild3Battle(99, fw, [new Wild3Enemy("SkyBoss", 200, 10, 5, 0, 0)], formationCombatMode: Wild3FormationCombatMode.Lombardia);
                int lombFp = fw.Party[0].Fp;
                if (bFootPs.GetEffectiveBattleSkillRank(fw.Party[0], Wild3PersonalSkill.Attacker) != 3
                    || bHorsePs.GetEffectiveBattleSkillRank(fw.Party[0], Wild3PersonalSkill.Counter) != 2
                    || bSandPs.GetEffectiveBattleSkillRank(fw.Party[0], Wild3PersonalSkill.Attacker) != 0
                    || bLombPs.GetEffectiveBattleSkillRank(fw.Party[0], Wild3PersonalSkill.Counter) != 0
                    || footFp != 30 || horseFp != 30 || sandFp != 10 || lombFp != 10)
                    throw new InvalidOperationException($"Retail vehicle PS suppression mismatch: footFp={footFp} horseFp={horseFp} sandFp={sandFp} lombFp={lombFp}.");

                // Linear-corridor battles (SCUS_972.03 0x0016561C / 0x00233624, e.g. F#32 Opening Train) must never spawn post-battle treasure chests.
                var linEnemy = new Wild3Enemy("Bandit", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100);
                var bLin = new Wild3Battle(32, fw, [linEnemy], isBossBattle: false, chestTrapId: 1, chestTrapRate: 100, isLinearCorridorBattle: true);
                bLin.PartyAttack(0, 0);
                if (bLin.Outcome != Wild3BattleOutcome.Victory || bLin.HasPendingBattleChest)
                    throw new InvalidOperationException("Linear-corridor battle (BattleModeFlags & 0x1) must suppress post-battle treasure chest spawns.");
            }

            // Retail Elemental Active affinity (BTLMON.BIN +0x48..+0x56 bits 0x10 Active50 +50% & 0x20 Active100 +100%, SCUS_972.03 0x00201450 / 0x00213670 / 0x00213BE8).
            {
                var aw = new Wild3World(256);
                aw.Party.Clear();
                aw.Party.Add(new Wild3PartyMember("Virginia", 20, 9999, 60, 10, 40) { Fp = 50 });
                var eAct = new Wild3Enemy("Elemental", 5000, 120, 20, 0, 0, magic: 120, affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Active50, Thunder: Wild3Affinity.Active100));
                var bAct = new Wild3Battle(10, aw, [eAct], randomSeed: 42);
                int basePhys = bAct.EnemyAttack(0, 0);
                aw.Party[0].Hp = 9999;

                aw.Party[0].Fp = 100;
                int hit50 = bAct.PartyArcana(0, 0, 25, Wild3Element.Fire);
                if (hit50 != 0 || bAct.LastElementalAffinity != Wild3Affinity.Active50 || eAct.ActiveBoostTurns50 is < 3 or > 6 || !bAct.FormatEnemyStateTags(0).Contains("[ACTIVE+50%]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Active50 hit mismatch: dmg={hit50} aff={bAct.LastElementalAffinity} turns={eAct.ActiveBoostTurns50} tags={bAct.FormatEnemyStateTags(0)}");
                string retAff = eAct.FormatRetailAffinitySummary(["Halved", "Resistant", "Weakness", "Active", "Absorbed", "Earth", "Water", "Wind", "Fire", "Thunder", "Ice", "Light", "Dark"]);
                if (!retAff.Contains("Active:Fire,Thunder", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatRetailAffinitySummary must group Active50/Active100 under Active: {retAff}");

                // Active50 (+50%) and Active100 (+100%) boost outgoing PHYSICAL EnemyAttack (0x00213BD8: bnez $21), NOT magic; ClearAllBuffs clears both.
                aw.Party[0].Eva = 0;
                var bBase = new Wild3Battle(10, aw, [new Wild3Enemy("E0", 5000, 120, 20, 0, 0, magic: 120, aim: 100)], randomSeed: 77);
                var b50 = new Wild3Battle(10, aw, [new Wild3Enemy("E50", 5000, 120, 20, 0, 0, magic: 120, aim: 100) { ActiveBoostTurns50 = 3 }], randomSeed: 77);
                var b100 = new Wild3Battle(10, aw, [new Wild3Enemy("E100", 5000, 120, 20, 0, 0, magic: 120, aim: 100) { ActiveBoostTurns100 = 3 }], randomSeed: 77);
                aw.Party[0].Hp = 9999; aw.Party[0].Fp = 0; int d0 = bBase.EnemyAttack(0, 0);
                aw.Party[0].Hp = 9999; aw.Party[0].Fp = 0; int d50 = b50.EnemyAttack(0, 0);
                aw.Party[0].Hp = 9999; aw.Party[0].Fp = 0; int d100 = b100.EnemyAttack(0, 0);
                if (d0 <= 0 || d50 != d0 + d0 / 2 || d100 != d0 * 2)
                    throw new InvalidOperationException($"Active50/Active100 physical damage scaling mismatch: d0={d0} d50={d50} d100={d100}");
                aw.Party[0].Hp = 9999; aw.Party[0].Fp = 0; int m0 = bBase.EnemyMagicAttack(0, 0);
                aw.Party[0].Hp = 9999; aw.Party[0].Fp = 0; int m100 = b100.EnemyMagicAttack(0, 0);
                if (m0 <= 0 || m100 != m0)
                    throw new InvalidOperationException($"Active100 must NOT boost EnemyMagicAttack (0x00213BE0): m0={m0} m100={m100}");

                aw.Party[0].Fp = 100;
                int hit100 = bAct.PartyArcana(0, 0, 25, Wild3Element.Thunder);
                if (hit100 != 0 || bAct.LastElementalAffinity != Wild3Affinity.Active100 || eAct.ActiveBoostTurns100 is < 3 or > 6 || !bAct.FormatEnemyStateTags(0).Contains("[ACTIVE+100%]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Active100 hit mismatch: dmg={hit100} aff={bAct.LastElementalAffinity} turns={eAct.ActiveBoostTurns100}");
                int t100Before = eAct.ActiveBoostTurns100;
                bAct.TickEndOfRoundStatusDurations();
                if (eAct.ActiveBoostTurns100 != t100Before - 1)
                    throw new InvalidOperationException("TickEndOfRoundStatusDurations must decrement ActiveBoostTurns100.");
                eAct.ClearAllBuffs();
                if (eAct.ActiveBoostTurns50 != 0 || eAct.ActiveBoostTurns100 != 0 || eAct.HasAnyActiveBuff)
                    throw new InvalidOperationException("ClearAllBuffs must clear ActiveBoostTurns50 and ActiveBoostTurns100.");
            }

            // Retail SCUS_972.03 battle status-ailment lifecycle: #10 Inoculation vs #11 Focus polarity (0x002065B8..0x002067E0),
            // 5-stage Bronze countdown & stage-5 damage immunity / party Defeat (0x0020B784 / 0x00205A78 / 0x00200990 / 0x00210024),
            // 0x00206B90 temporary status durations & natural recovery, 0x00154650 incapacitated turn-skip, and 0x00153F80 Confusion override.
            {
                var wi = new Wild3World(16);
                wi.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 80, 20, 40, 6) { Bullets = 6 });
                wi.Party.Add(new Wild3PartyMember("Jet", 20, 500, 80, 20, 40, 6) { Bullets = 6 });
                wi.Party[0].InoculationRank = 4;
                wi.Party[1].FocusRank = 4;
                var bi = new Wild3Battle(1, wi, [new Wild3Enemy("StatusTester", 5000, 40, 10, 0, 0)], randomSeed: 7);
                if (bi.EnemyInflictStatus(0, 0, Wild3Status.Poison) || bi.EnemyInflictStatus(0, 0, Wild3Status.Disease)
                    || bi.EnemyInflictStatus(0, 0, Wild3Status.Amnesia) || bi.EnemyInflictStatus(0, 0, Wild3Status.Misery))
                    throw new InvalidOperationException("Inoculation rank 4 must block all 4 lingering statuses (Poison/Disease/Amnesia/Misery).");
                if (!bi.EnemyInflictStatus(0, 0, Wild3Status.Sleep))
                    throw new InvalidOperationException("Inoculation must not block battle-only Sleep (covered by #11 Focus).");
                if (bi.EnemyInflictStatus(0, 1, Wild3Status.Sleep) || bi.EnemyInflictStatus(0, 1, Wild3Status.Paralysis)
                    || bi.EnemyInflictStatus(0, 1, Wild3Status.Confusion) || bi.EnemyInflictStatus(0, 1, Wild3Status.Glass)
                    || bi.EnemyInflictStatus(0, 1, Wild3Status.Bronze))
                    throw new InvalidOperationException("Focus rank 4 must block all battle-only statuses (Sleep/Paralysis/Confusion/Glass/Bronze).");
                if (!bi.EnemyInflictStatus(0, 1, Wild3Status.Amnesia))
                    throw new InvalidOperationException("Focus must not block lingering Amnesia (covered by #10 Inoculation).");

                var wb = new Wild3World(16);
                wb.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 80, 0, 40, 6) { Bullets = 6 });
                var bb = new Wild3Battle(1, wb, [new Wild3Enemy("Basilisk", 5000, 120, 10, 0, 0)], randomSeed: 3);
                if (!bb.EnemyInflictStatus(0, 0, Wild3Status.Bronze) || bb.GetPartyBronzeStage(0) != 1 || bb.PartyBronzeCountdown(0) != 4
                    || bb.IsPartyFullyBronzed(0) || !bb.CanPartyMemberAct(0))
                    throw new InvalidOperationException($"Initial Bronze infliction must start at stage 1 (countdown 4, actionable): st={bb.GetPartyBronzeStage(0)} cd={bb.PartyBronzeCountdown(0)}.");
                int stage1Dmg = bb.EnemyAttack(0, 0);
                if (stage1Dmg <= 0)
                    throw new InvalidOperationException($"Bronze stage 1 must still take damage before full petrification (got {stage1Dmg}).");
                for (int round = 2; round <= 4; round++)
                {
                    bb.TickEndOfRoundStatusDurations();
                    if (bb.GetPartyBronzeStage(0) != round || !bb.LastBronzeCountdownTicked || bb.Outcome != Wild3BattleOutcome.Ongoing)
                        throw new InvalidOperationException($"Bronze countdown tick expected stage {round} and Ongoing, got stage={bb.GetPartyBronzeStage(0)} outcome={bb.Outcome}.");
                }
                bb.TickEndOfRoundStatusDurations();
                if (bb.GetPartyBronzeStage(0) != 5 || !bb.IsPartyFullyBronzed(0) || bb.CanPartyMemberAct(0) || bb.Outcome != Wild3BattleOutcome.Defeat)
                    throw new InvalidOperationException($"Bronze stage 5 on sole party member must trigger Defeat: stage={bb.GetPartyBronzeStage(0)} outcome={bb.Outcome}.");

                var wb2 = new Wild3World(16);
                wb2.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 80, 10, 40, 6) { Bullets = 6 });
                wb2.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 80, 10, 40, 6) { Bullets = 6 });
                var bb2 = new Wild3Battle(1, wb2, [new Wild3Enemy("Basilisk", 5000, 150, 10, 0, 0)], randomSeed: 5);
                // SCUS_972.03 0x0020B738: Bronze does not stack on re-infliction; stage 5 is reached via 4 EOR ticks.
                bb2.EnemyInflictStatus(0, 0, Wild3Status.Bronze);
                for (int k = 0; k < 4; k++) bb2.TickEndOfRoundStatusDurations();
                if (!bb2.IsPartyFullyBronzed(0) || bb2.Outcome != Wild3BattleOutcome.Ongoing)
                    throw new InvalidOperationException("Bronze stage 5 on 1 of 2 living members must keep battle Ongoing.");
                int dmgOnBronze5 = bb2.EnemyAttack(0, 0);
                int magOnBronze5 = bb2.EnemyMagicAttack(0, 0, element: Wild3Element.Fire);
                if (dmgOnBronze5 != 0 || magOnBronze5 != 0)
                    throw new InvalidOperationException($"Fully Bronzed (stage 5) party member must take 0 damage, got phys={dmgOnBronze5} mag={magOnBronze5}.");
                if (!bb2.TryInflictEnemyStatus(0, Wild3Status.Bronze) || bb2.Enemies[0].BronzeStage != 1 || !bb2.FormatEnemyStateTags(0).Contains("[BRZ:4]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Enemy Bronze stage 1 must show [BRZ:4], got '{bb2.FormatEnemyStateTags(0)}'.");
                for (int t = 0; t < 4; t++) bb2.TickEndOfRoundStatusDurations();
                if (!bb2.Enemies[0].IsFullyBronzed || bb2.PartyAttack(1, 0) != 0)
                    throw new InvalidOperationException("Fully Bronzed (stage 5) enemy must be immune to incoming damage.");

                var wt = new Wild3World(16);
                wt.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 80, 10, 40, 6) { Bullets = 6 });
                wt.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 80, 10, 40, 6) { Bullets = 6 });
                var bt = new Wild3Battle(1, wt, [new Wild3Enemy("SandDummy", 5000, 5, 0, 0, 0) { Asleep = true }], randomSeed: 11);
                if (!bt.EnemyInflictStatus(0, 0, Wild3Status.Glass) || bt.CanPartyMemberAct(0))
                    throw new InvalidOperationException("Glassed Drifter must not be able to act.");
                int bulletsBeforeSkip = wt.Party[0].Bullets;
                var skipLog = bt.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Attack, 0), new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard, 0)]);
                if (wt.Party[0].Bullets != bulletsBeforeSkip || !skipLog.Any(l => l.Contains("cannot act", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"ExecuteQueuedRound must skip Glassed Drifter without spending bullets: log={string.Join(" | ", skipLog)}");
                if (!wt.Party[0].Status.HasFlag(Wild3Status.Glass))
                    throw new InvalidOperationException("Glass should remain active after only 1 end-of-round tick.");
                bt.TickEndOfRoundStatusDurations();
                if (wt.Party[0].Status.HasFlag(Wild3Status.Glass) || !bt.CanPartyMemberAct(0))
                    throw new InvalidOperationException("Glass must recover naturally after 2 end-of-round ticks.");

                if (!bt.EnemyInflictStatus(0, 0, Wild3Status.Sleep))
                    throw new InvalidOperationException("EnemyInflictStatus(Sleep) failed.");
                bool wokeNaturally = false;
                for (int r = 1; r <= 6; r++)
                {
                    bt.TickEndOfRoundStatusDurations();
                    if (!wt.Party[0].Status.HasFlag(Wild3Status.Sleep)) { wokeNaturally = true; break; }
                }
                if (!wokeNaturally)
                    throw new InvalidOperationException("Sleep must recover naturally within 3..6 rounds.");

                if (!bt.EnemyInflictStatus(0, 1, Wild3Status.Confusion))
                    throw new InvalidOperationException("EnemyInflictStatus(Confusion) failed.");
                Wild3ConfusedTurnResult confRes = bt.ExecuteConfusedPartyTurn(1);
                if (!confRes.Executed || !confRes.Summary.Contains("(Confused)", StringComparison.Ordinal))
                    throw new InvalidOperationException($"ExecuteConfusedPartyTurn did not run retail Confusion action: {confRes}");
            }

            // Retail BTL/BTLMON.BIN +0xA8 monster combat traits (InnateReflect, MagicImmune, PhysicalGuard, PhysicalImmune, UndeadBody),
            // Undead HP-drain reversal (0x00213E5C), 3/32 Critical ARM Shoot Instant-KO (0x00213FB8), F#75 Balazs shell,
            // M#10 Thunderdrake Thunder barrier shatter (0x00247EBC), F#127 Messenger Reflect collapse (0x0024AE98),
            // and F#70 Pyrodrake / F#115 Tiamat boss-kill victory triggers (0x00200330..0x00200468).
            {
                var tw = new Wild3World(256);
                tw.Party.Clear();
                tw.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 120, 20, 80) { Fp = 100, Bullets = 8, MaxBullets = 8 });

                // PhysicalImmune (0x08) & PhysicalGuard (0x04): block PartyAttack, allow PartyArcana, display [PHYS IMMUNE].
                var slime = new Wild3Enemy("Jelly Blob", 500, 20, 10, 10, 10, monsterId: 136) { TraitFlags = Wild3MonsterTraits.PhysicalImmune };
                var bSlime = new Wild3Battle(18, tw, [slime], randomSeed: 5);
                if (!bSlime.FormatEnemyStateTags(0).Contains("[PHYS IMMUNE]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected [PHYS IMMUNE] tag on Jelly Blob: {bSlime.FormatEnemyStateTags(0)}");
                int physOnSlime = bSlime.PartyAttack(0, 0);
                if (physOnSlime != 0 || !bSlime.LastAttackNullifiedByTrait || slime.Hp != 500)
                    throw new InvalidOperationException($"PhysicalImmune must nullify PartyAttack: dmg={physOnSlime} nullified={bSlime.LastAttackNullifiedByTrait} hp={slime.Hp}");
                int magOnSlime = bSlime.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (magOnSlime <= 0 || slime.Hp >= 500)
                    throw new InvalidOperationException($"Magic must damage PhysicalImmune enemy: dmg={magOnSlime}");

                // MagicImmune (0x02): blocks PartyArcana & ExecuteArcanaSpell cleanly, allows PartyAttack, displays [MAG IMMUNE].
                var servant = new Wild3Enemy("Spirit Servant", 500, 20, 10, 10, 10, monsterId: 387) { TraitFlags = Wild3MonsterTraits.MagicImmune };
                var bServ = new Wild3Battle(126, tw, [servant], randomSeed: 5);
                tw.Party[0].Fp = 100;
                if (!bServ.FormatEnemyStateTags(0).Contains("[MAG IMMUNE]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected [MAG IMMUNE] tag on MagicImmune Spirit Servant: {bServ.FormatEnemyStateTags(0)}");
                Wild3ArcanaOutcome arcOnServ = bServ.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Vortex, "Vortex", 10, Wild3Element.Wind, false, false), 0);
                if (!arcOnServ.Succeeded || arcOnServ.Magnitude != 0 || !bServ.LastAttackNullifiedByTrait || servant.Hp != 500)
                    throw new InvalidOperationException($"MagicImmune must nullify Arcana cleanly: ok={arcOnServ.Succeeded} dmg={arcOnServ.Magnitude} nullified={bServ.LastAttackNullifiedByTrait}");
                int physOnServ = bServ.PartyAttack(0, 0);
                if (physOnServ <= 0 || servant.Hp >= 500)
                    throw new InvalidOperationException($"Physical must damage MagicImmune enemy: dmg={physOnServ}");

                // InnateReflect (0x01): initialized Reflecting=true at battle start, persists across multiple bounces and ClearAllBuffs.
                var zein = new Wild3Enemy("Ephrem Zein", 1000, 30, 15, 10, 10, monsterId: 256) { TraitFlags = Wild3MonsterTraits.InnateReflect };
                var bZein = new Wild3Battle(91, tw, [zein], randomSeed: 7);
                if (!zein.Reflecting) throw new InvalidOperationException("InnateReflect (+0xA8 & 0x01) must set Reflecting=true at battle start.");
                tw.Party[0].Fp = 100; tw.Party[0].Hp = 1000;
                int z1 = bZein.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (z1 != 0 || bZein.LastPartyArcanaReflectedDamage <= 0 || !zein.Reflecting)
                    throw new InvalidOperationException("InnateReflect must bounce Arcana and remain active.");
                zein.ClearAllBuffs();
                if (!zein.Reflecting) throw new InvalidOperationException("ClearAllBuffs must preserve InnateReflect.");

                // UndeadBody (0x20): PartyLifeDrain reverses drain — damages caster and heals Undead target (0x00213EB4..0x00213EE8, 0x0015CE18).
                var spartoi = new Wild3Enemy("Spartoi", 800, 20, 10, 10, 10, monsterId: 172) { Hp = 500, TraitFlags = Wild3MonsterTraits.UndeadBody };
                var bUnd = new Wild3Battle(18, tw, [spartoi], randomSeed: 3);
                tw.Party[0].Fp = 100; tw.Party[0].Hp = 800;
                int ldDmg = bUnd.PartyLifeDrain(0, 0, 16);
                if (ldDmg != 0 || bUnd.LastDrainBackfireDamage <= 0 || tw.Party[0].Hp != 800 - bUnd.LastDrainBackfireDamage || spartoi.Hp != Math.Min(spartoi.MaxHp, 500 + bUnd.LastDrainBackfireDamage))
                    throw new InvalidOperationException($"PartyLifeDrain on UndeadBody (+0xA8 & 0x20) must reverse drain onto caster and heal Undead: dmg={ldDmg} backfire={bUnd.LastDrainBackfireDamage} casterHp={tw.Party[0].Hp} foeHp={spartoi.Hp}");

                // 3/32 Accelerator (0x3E) ARM Shoot Instant-KO (0x00213FB8): triggers on non-boss normal enemy, blocked on UndeadBody & bosses.
                bool sawAccelKo = false;
                for (int seed = 1; seed <= 800 && !sawAccelKo; seed++)
                {
                    tw.Party[0].Hp = 1000; tw.Party[0].Fp = 50; tw.Party[0].Bullets = 8;
                    var gob = new Wild3Enemy("Gob", 9999, 10, 10, 5, 5, monsterId: 98) { FallenRate = 100 };
                    var bKo = new Wild3Battle(18, tw, [gob], randomSeed: seed, isBossBattle: false);
                    bKo.PartyAccelerator(0, 25);
                    bKo.PartyAttack(0, 0);
                    if (bKo.LastAttackCriticalInstantKo && !gob.Alive) sawAccelKo = true;
                }
                if (!sawAccelKo) throw new InvalidOperationException("Expected retail 3/32 Accelerator (0x3E) ARM Shoot Instant-KO on non-boss enemy.");
                for (int seed = 1; seed <= 120; seed++)
                {
                    tw.Party[0].Hp = 1000; tw.Party[0].Fp = 50; tw.Party[0].Bullets = 8;
                    var und = new Wild3Enemy("Spartoi", 9999, 10, 10, 5, 5, monsterId: 172) { FallenRate = 100, TraitFlags = Wild3MonsterTraits.UndeadBody };
                    var bNoKo = new Wild3Battle(18, tw, [und], randomSeed: seed, isBossBattle: false);
                    bNoKo.PartyAccelerator(0, 25);
                    bNoKo.PartyAttack(0, 0);
                    if (bNoKo.LastAttackCriticalInstantKo)
                        throw new InvalidOperationException("UndeadBody (+0xA8 & 0x20) must be immune to Accelerator ARM Shoot Instant-KO.");
                }
                tw.Party[0].CritLevel = 0;

                // F#75 Balazs (0x0024626C / 0x0024A08C): physical hit raises PhysicalImmune|MagicImmune, EOR lowers shell.
                var balazs = new Wild3Enemy("Balazs", 5000, 40, 20, 100, 100, monsterId: 150);
                var bBal = new Wild3Battle(75, tw, [balazs], randomSeed: 11, isBossBattle: true);
                tw.Party[0].Bullets = 8; tw.Party[0].Fp = 100;
                bBal.PartyAttack(0, 0);
                if (!balazs.IsPhysicalImmune || !balazs.IsMagicImmune)
                    throw new InvalidOperationException("F#75 Balazs must raise PhysicalImmune|MagicImmune after a physical hit.");
                if (bBal.PartyArcana(0, 0, 10, Wild3Element.Fire) != 0)
                    throw new InvalidOperationException("F#75 Balazs shell must block follow-up magic in the same round.");
                bBal.ExecuteEndOfRoundMonsterMechanics();
                if (balazs.IsPhysicalImmune || balazs.IsMagicImmune)
                    throw new InvalidOperationException("F#75 Balazs must lower PhysicalImmune|MagicImmune at end of round.");

                // M#10 Thunderdrake (0x00247EBC): Thunder hit shatters PhysicalImmune (0x08).
                var tdrake = new Wild3Enemy("Thunderdrake", 2000, 40, 20, 100, 100, monsterId: 10, affinities: new Wild3ElementAffinities(Thunder: Wild3Affinity.Null)) { TraitFlags = Wild3MonsterTraits.PhysicalImmune };
                var bTd = new Wild3Battle(18, tw, [tdrake], randomSeed: 13);
                tw.Party[0].Bullets = 8; tw.Party[0].Fp = 100;
                if (bTd.PartyAttack(0, 0) != 0 || !tdrake.IsPhysicalImmune)
                    throw new InvalidOperationException("M#10 Thunderdrake must block physical attacks before Thunder hit.");
                bTd.PartyArcana(0, 0, 10, Wild3Element.Thunder);
                if (tdrake.IsPhysicalImmune)
                    throw new InvalidOperationException("Thunder hit on M#10 Thunderdrake must shatter PhysicalImmune (0x08).");
                if (bTd.PartyAttack(0, 0) <= 0)
                    throw new InvalidOperationException("M#10 Thunderdrake must take physical damage after barrier shatter.");

                // SCUS_972.03 0x00247B70..0x00247F8C: remaining 5 retail MonsterId on-hit combat gimmicks:
                // (a) M#87 Trilobite (0x00247BF0): +10 DEF permanently on each damaging hit.
                var trilo = new Wild3Enemy("Trilobite", 500, 20, 10, 0, 0, monsterId: 87);
                var bTri = new Wild3Battle(18, tw, [trilo], randomSeed: 21);
                tw.Party[0].Bullets = 8;
                int defBefore = trilo.Defense;
                if (bTri.PartyAttack(0, 0) <= 0 || trilo.Defense != defBefore + 10)
                    throw new InvalidOperationException($"M#87 Trilobite must gain +10 DEF on hit: before={defBefore} after={trilo.Defense}.");

                // (b) M#33 Basilisk (0x00247C38): physical hit inflicts contact Poison; magic hit does not.
                tw.Party[0].Status = Wild3Status.None; tw.Party[0].PoisonWardRank = 0; tw.Party[0].Fp = 100;
                var basi = new Wild3Enemy("Basilisk", 1000, 20, 10, 0, 0, monsterId: 33);
                var bBasi = new Wild3Battle(18, tw, [basi], randomSeed: 23);
                bBasi.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (tw.Party[0].Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("M#33 Basilisk must not inflict contact Poison on magic Arcana.");
                tw.Party[0].Bullets = 8;
                bBasi.PartyAttack(0, 0);
                if (!tw.Party[0].Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("M#33 Basilisk physical hit must inflict contact Poison (0x00247C38).");
                tw.Party[0].Status = Wild3Status.None;

                // (c) M#182 Walking Dead (0x00247CD0): physical hit inflicts contact Paralysis (temporary status).
                tw.Party[0].Status = Wild3Status.None; tw.Party[0].ParalysisWardRank = 0; tw.Party[0].Bullets = 8;
                var wdead = new Wild3Enemy("Walking Dead", 1000, 20, 10, 0, 0, monsterId: 182);
                var bWd = new Wild3Battle(18, tw, [wdead], randomSeed: 29);
                bWd.PartyAttack(0, 0);
                if (!tw.Party[0].Status.HasFlag(Wild3Status.Paralysis))
                    throw new InvalidOperationException("M#182 Walking Dead physical hit must inflict contact Paralysis (0x00247CD0).");
                tw.Party[0].Status = Wild3Status.None;

                // (d) M#106 Black Chameleon (0x00247DAC): Weakness hit flips Fire <-> Ice (Weak 0x01 <-> Null 0x04; starts Fire=Null, Ice=Weak).
                var bcham = new Wild3Enemy("Black Chameleon", 2000, 20, 10, 0, 0, monsterId: 106,
                    affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Null, Ice: Wild3Affinity.Weak));
                var bBc = new Wild3Battle(18, tw, [bcham], randomSeed: 31);
                tw.Party[0].Fp = 100;
                bBc.PartyArcana(0, 0, 10, Wild3Element.Ice);
                if (bcham.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Weak || bcham.AffinityOf(Wild3Element.Ice) != Wild3Affinity.Null)
                    throw new InvalidOperationException($"M#106 Black Chameleon must flip Ice->Fire weakness after Ice hit: Fire={bcham.AffinityOf(Wild3Element.Fire)} Ice={bcham.AffinityOf(Wild3Element.Ice)}.");
                tw.Party[0].Fp = 100;
                bBc.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (bcham.AffinityOf(Wild3Element.Ice) != Wild3Affinity.Weak || bcham.AffinityOf(Wild3Element.Fire) != Wild3Affinity.Null)
                    throw new InvalidOperationException($"M#106 Black Chameleon must flip Fire->Ice weakness after Fire hit.");

                // (e) M#62 Quox & M#64 Vermithrax (0x00247F0C): <50% HP while alive in Form 0 transforms to Form 1 preserving HP.
                var qForms = new[]
                {
                    new Wild3MonsterStats(62, 1, 500, 40, 0, 30, 10, 10, 10, 10, 0, 0, 0, 0, 0, 0, default),
                    new Wild3MonsterStats(62, 1, 500, 60, 0, 50, 20, 15, 10, 10, 0, 0, 0, 0, 0, 0, default),
                };
                var quox = new Wild3Enemy("Quox", 500, 40, 0, 0, 0, monsterId: 62) { Forms = qForms };
                var bQuox = new Wild3Battle(18, tw, [quox], randomSeed: 37);
                quox.Hp = 260; tw.Party[0].Bullets = 8; tw.Party[0].Attack = 30;
                bQuox.PartyAttack(0, 0);
                if (!quox.Alive || quox.CurrentFormIndex != 1 || bQuox.LastTransformedEnemyIndex != 0 || bQuox.LastTransformedFormIndex != 1)
                    throw new InvalidOperationException($"M#62 Quox must shift to Form 1 below 50% HP preserving HP: hp={quox.Hp} form={quox.CurrentFormIndex}.");

                // F#127 Nega Filgaia + 2 Messengers (0x0024AE98 & 0x00247730): defeating a Messenger strips InnateReflect; #521 restores Messenger + InnateReflect.
                var postActs = new Wild3ActionRecord[700];
                postActs[237] = new Wild3ActionRecord(0x0020, 0, 0, 2, 0x00, 0x00, 1, 0, 0, ActionSubKind: 1, TargetScope: 1); // Electrigger
                postActs[241] = new Wild3ActionRecord(0x0040, 0, 0, 3, 0x00, 0x00, 1, 0, 0, ActionSubKind: 1, TargetScope: 1); // Luminous Impact
                postActs[500] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0x40, 0x00, 2, 0, 0, ActionSubKind: 2, TargetScope: 1); // Eye for an Eye
                postActs[501] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0x40, 0x00, 2, 0, 0, ActionSubKind: 2, TargetScope: 1); // Intercepts cancelled.
                postActs[521] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 29, ActionSubKind: 0, TargetScope: 7); // Blessing of the Planet's Life Force
                postActs[552] = new Wild3ActionRecord(0x0000, 0, 0, 0, 0x01, 0x00, 0, 0, SpecialFormula: 14, ActionSubKind: 0, TargetScope: 0); // Vanda Formation
                postActs[644] = new Wild3ActionRecord(0x0000, 0, 0, 4, 0x00, 0x00, 0, 0, 0, ActionSubKind: 0, TargetScope: 1); // Counter Drill Arm
                postActs[227] = new Wild3ActionRecord(0x0000, 0, 0, 2, 0x00, 0x00, 0, 0, 0, ActionSubKind: 0, TargetScope: 1); // Multiblast
                postActs[391] = new Wild3ActionRecord(0x0000, 0, 0, 2, 0x00, 0x00, 0, 0, 0, ActionSubKind: 0, TargetScope: 1); // Unbreakable spell?

                var msg1 = new Wild3Enemy("Messenger", 10, 10, 0, 0, 0, monsterId: 388);
                var nf127 = new Wild3Enemy("Nega Filgaia", 5000, 50, 20, 0, 0, monsterId: 386) { TraitFlags = Wild3MonsterTraits.InnateReflect };
                var msg2 = new Wild3Enemy("Messenger", 500, 10, 0, 0, 0, monsterId: 388);
                var b127 = new Wild3Battle(127, tw, [msg1, nf127, msg2], randomSeed: 17, isBossBattle: true, actions: postActs);
                tw.Party[0].Bullets = 8;
                if (!nf127.Reflecting || !nf127.HasInnateReflect) throw new InvalidOperationException("F#127 Nega Filgaia must start with InnateReflect.");
                b127.PartyAttack(0, 0);
                if (msg1.Alive || nf127.Reflecting || nf127.HasInnateReflect)
                    throw new InvalidOperationException("Defeating a Messenger in F#127 must strip Nega Filgaia's InnateReflect.");
                b127.ExecuteEnemyAction(1, 0, 521);
                if (!msg1.Alive || !nf127.HasInnateReflect || !nf127.Reflecting)
                    throw new InvalidOperationException($"F#127 #521 Blessing must revive Messenger and restore InnateReflect: msgAlive={msg1.Alive} innate={nf127.HasInnateReflect} refl={nf127.Reflecting}.");

                // M#44 Virsago (SCUS_972.03 0x00248030 & 0x0024A8E8): #500 Eye for an Eye arms #644 Counter Drill Arm until end of round.
                var virs = new Wild3Enemy("Virsago", 900, 40, 10, 0, 0, monsterId: 44)
                {
                    AiRules =
                    [
                        new(0, 604, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new(1, 500, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                        new(2, 644, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bVirs = new Wild3Battle(18, tw, [virs], randomSeed: 29, actions: postActs);
                tw.Party[0].Bullets = 8; tw.Party[0].Hp = 1000;
                bVirs.PartyAttack(0, 0);
                if (bVirs.LastEnemyCounterActionId != -1)
                    throw new InvalidOperationException($"M#44 Virsago must not counter before #500 Eye for an Eye: got #{bVirs.LastEnemyCounterActionId}.");
                bVirs.ExecuteEnemyAction(0, 0, 500);
                if (!virs.EyeForAnEyeArmed) throw new InvalidOperationException("M#44 Virsago #500 Eye for an Eye did not set EyeForAnEyeArmed.");
                bVirs.PartyAttack(0, 0);
                if (bVirs.LastEnemyCounterActionId != 644)
                    throw new InvalidOperationException($"M#44 Virsago armed with #500 must counter physical hits with #644 Counter Drill Arm: got #{bVirs.LastEnemyCounterActionId}.");
                bVirs.ExecuteEndOfRoundMonsterMechanics();
                if (virs.EyeForAnEyeArmed) throw new InvalidOperationException("M#44 Virsago EOR (0x0024A8E8) did not clear EyeForAnEyeArmed.");

                // M#254 Barbarossa (SCUS_972.03 0x00247FD0): #237 Electrigger discharges ActiveBoostTurns50 & ActiveBoostTurns100.
                var barb = new Wild3Enemy("Barbarossa", 2000, 40, 10, 0, 0, magic: 40, monsterId: 254);
                barb.SetElementAffinity(Wild3Element.Thunder, Wild3Affinity.Active100);
                var bBarb = new Wild3Battle(18, tw, [barb], randomSeed: 31, actions: postActs);
                tw.Party[0].Fp = 100;
                bBarb.PartyArcana(0, 0, fpCost: 0, element: Wild3Element.Thunder);
                if (barb.ActiveBoostTurns100 <= 0) throw new InvalidOperationException("M#254 Barbarossa Thunder Active100 did not activate.");
                bBarb.ExecuteEnemyAction(0, 0, 237);
                if (barb.ActiveBoostTurns50 != 0 || barb.ActiveBoostTurns100 != 0)
                    throw new InvalidOperationException($"M#254 Barbarossa #237 Electrigger did not discharge Active boosts: 50={barb.ActiveBoostTurns50} 100={barb.ActiveBoostTurns100}.");

                // F#91 Ephrem Zein (SCUS_972.03 0x00248FC8 & 0x00246744): #446 arms Slot 1 #241 Luminous Impact; #501 Intercepts cancelled. disarms it.
                var eph = new Wild3Enemy("Ephrem Zein", 5000, 40, 10, 0, 0, magic: 40, monsterId: 256)
                {
                    AiRules =
                    [
                        new(0, 446, 100, Wild3MonsterAiCondition.DeathOrScripted, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                        new(1, 241, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnAnyAttack, 100, 0),
                        new(2, 501, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnPhysical, 0, 0),
                    ],
                };
                var bEph = new Wild3Battle(Wild3Battle.EphremZeinFormationId, tw, [eph], randomSeed: 33, isBossBattle: true, actions: postActs);
                bEph.ExecuteRoundStartBossMechanics();
                tw.Party[0].Bullets = 8; tw.Party[0].Hp = 1000;
                bEph.PartyAttack(0, 0);
                if (bEph.LastEnemyCounterActionId != 241)
                    throw new InvalidOperationException($"F#91 Ephrem Zein armed with #446 must counter via Slot 1 #241 Luminous Impact, got #{bEph.LastEnemyCounterActionId}.");
                bEph.ExecuteEnemyAction(0, 0, 501);
                if (!eph.Slot1CounterDisarmed) throw new InvalidOperationException("F#91 #501 Intercepts cancelled. did not disarm Slot 1 counter.");
                bEph.PartyAttack(0, 0);
                if (bEph.LastEnemyCounterActionId != -1)
                    throw new InvalidOperationException($"F#91 after #501 Intercepts cancelled. must not counter: got #{bEph.LastEnemyCounterActionId}.");

                // F#66 Asgard+Melody Round 1 non-lethal clamp (0x00245DF0) & F#80 Prophets post-KO non-lethal clamp (0x002463D0) & F#32 #227 / F#62 #391 flags.
                var asg66 = new Wild3Enemy("Asgard", 10, 20, 0, 0, 0, monsterId: 344);
                var mel66 = new Wild3Enemy("Melody", 10, 20, 0, 0, 0, monsterId: 326);
                var b66Clamp = new Wild3Battle(Wild3Battle.AsgardMelodyFormationId, tw, [asg66, mel66], randomSeed: 35, isBossBattle: true, actions: postActs);
                tw.Party[0].Bullets = 8;
                b66Clamp.PartyAttack(0, 0);
                if (asg66.Hp != 1) throw new InvalidOperationException($"F#66 Round 1 must clamp lethal damage to 1 HP (0x00245DF0): hp={asg66.Hp}.");
                var p80a = new Wild3Enemy("Leehalt", 10, 20, 0, 0, 0, monsterId: 324);
                var p80b = new Wild3Enemy("Melody", 10, 20, 0, 0, 0, monsterId: 327);
                var b80Clamp = new Wild3Battle(80, tw, [p80a, p80b], randomSeed: 37, isBossBattle: true, actions: postActs);
                tw.Party[0].Bullets = 8;
                b80Clamp.PartyAttack(0, 0); // kills slot 0 -> c0=4, c1=1
                b80Clamp.PartyAttack(0, 1); // slot 1 (slot 5 != c0) clamped to 1 HP
                if (p80a.Alive || p80b.Hp != 1) throw new InvalidOperationException($"F#80 non-lethal clamp failed: p0Alive={p80a.Alive} p1Hp={p80b.Hp}.");
                var b32Flag = new Wild3Battle(32, tw, [new Wild3Enemy("Janus", 500, 20, 0, 0, 0, monsterId: 351)], randomSeed: 39, actions: postActs);
                b32Flag.ExecuteEnemyAction(0, 0, 227);
                if (b32Flag.GetBattleCounter(1) != 1) throw new InvalidOperationException("F#32 #227 Multiblast did not set BattleCounter[1]=1.");
                var b62Flag = new Wild3Battle(62, tw, [new Wild3Enemy("Maya", 500, 20, 0, 0, 0, monsterId: 364)], randomSeed: 41, actions: postActs);
                b62Flag.ExecuteEnemyAction(0, 0, 391);
                if (b62Flag.GetBattleCounter(1) != 1) throw new InvalidOperationException("F#62 #391 Unbreakable spell? did not set BattleCounter[1]=1.");

                // F#70 Pyrodrake/Leehalt & F#115 Disaster Luck/Tiamat (0x00200330..0x00200468): killing main boss ends battle immediately.
                var b70 = new Wild3Battle(70, tw, [new Wild3Enemy("Pyrodrake", 10, 10, 0, 50, 50, monsterId: 9), new Wild3Enemy("Leehalt", 9999, 10, 0, 999, 999, monsterId: 322)], randomSeed: 19, isBossBattle: true);
                tw.Party[0].Bullets = 8;
                b70.PartyAttack(0, 0);
                if (b70.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"F#70 defeating Pyrodrake (slot 0) must end battle immediately, got {b70.Outcome}.");

                var b115 = new Wild3Battle(115, tw, [new Wild3Enemy("Disaster Luck", 9999, 10, 0, 0, 0, monsterId: 431), new Wild3Enemy("Tiamat", 10, 10, 0, 500, 500, monsterId: 309)], randomSeed: 23, isBossBattle: true);
                tw.Party[0].Bullets = 8;
                b115.PartyAttack(0, 1);
                if (b115.Outcome != Wild3BattleOutcome.Victory)
                    throw new InvalidOperationException($"F#115 defeating Tiamat (slot 1) must end battle immediately, got {b115.Outcome}.");
            }

            // Retail BTL/BTLMON.BIN +0xAA..+0xBA innate battle-start buffs (SCUS_972.03 0x0016FAB4..0x0016FC94),
            // enemy StatusLocked (Buff[9] = 4025), exact 0..14 buff IDs (0x0020A5BC..0x0020AA34),
            // AI -0x7028(gp) matched-target selection (0x002196C0..0x0021BBD0), and Confusion counter block (0x0021C33C).
            {
                var sw = new Wild3World(256);
                sw.Party.Clear();
                sw.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 120, 20, 80) { Fp = 100, Bullets = 8, MaxBullets = 8 });
                sw.Party.Add(new Wild3PartyMember("Jet", 25, 1000, 120, 20, 80) { Fp = 100, Bullets = 8, MaxBullets = 8 });

                // Janus (+0xAA..+0xBA) starts with all 8 buffs including StatusLock & Reflect; Eraser strips them cleanly.
                var janus = new Wild3Enemy("Janus", 5000, 50, 20, 100, 100, monsterId: 341)
                {
                    StartBuffs = Wild3MonsterStartBuffs.AttackUp | Wild3MonsterStartBuffs.DefenseUp | Wild3MonsterStartBuffs.MagicUp
                        | Wild3MonsterStartBuffs.MagicDefenseUp | Wild3MonsterStartBuffs.EvaUp | Wild3MonsterStartBuffs.SpeedUp
                        | Wild3MonsterStartBuffs.Reflect | Wild3MonsterStartBuffs.StatusLock,
                    ModelScale = 1.25f,
                };
                var bJan = new Wild3Battle(58, sw, [janus], randomSeed: 7, isBossBattle: true);
                if (!janus.Charged || !janus.DefenseBoosted || !janus.MagicBoosted || !janus.MagicDefenseBoosted
                    || !janus.EvaBoosted || !janus.SpeedBoosted || !janus.Reflecting || !janus.StatusLocked)
                    throw new InvalidOperationException("StartBuffs (+0xAA..+0xBA) must initialize all 8 enemy battle-start buffs.");
                if (!bJan.FormatEnemyStateTags(0).Contains("[STATUS LOCK]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected [STATUS LOCK] HUD tag on StatusLocked enemy: {bJan.FormatEnemyStateTags(0)}");
                if (bJan.TryInflictEnemyStatus(0, Wild3Status.Poison) || !bJan.LastEnemyStatusBlockedByLock || janus.Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("Enemy StatusLocked (+0xBA / Buff[9]) must block non-KO status ailments.");
                // Sleep (Action #42, subkind=0x03) bounces off Janus's Reflect back onto Virginia (SCUS_972.03 0x14D8AC).
                if (bJan.PartySleepArcana(0, 0, 10) || bJan.LastEnemyStatusBlockedByLock || janus.Asleep || !sw.Party[0].Status.HasFlag(Wild3Status.Sleep))
                    throw new InvalidOperationException("PartySleepArcana (A#42) must bounce off Reflect back onto the caster (SCUS_972.03 0x14D8AC).");
                // Without Reflect, Enemy StatusLocked blocks PartySleepArcana cleanly.
                janus.Reflecting = false;
                sw.Party[1].Fp = 100;
                if (bJan.PartySleepArcana(1, 0, 10) || !bJan.LastEnemyStatusBlockedByLock || janus.Asleep)
                    throw new InvalidOperationException("Enemy StatusLocked must also block PartySleepArcana when Reflect is not active.");
                janus.Reflecting = true;
                // Eraser (Action #43, subkind=0x07, non-reflectable) clears StatusLocked and all start buffs (except InnateReflect which Janus does not have).
                sw.Party[1].Fp = 100;
                if (!bJan.PartyDispelArcana(1, 0, 10) || janus.StatusLocked || janus.Reflecting || janus.DefenseBoosted)
                    throw new InvalidOperationException("Eraser must strip enemy StatusLocked and temporary StartBuffs.");
                if (!bJan.TryInflictEnemyStatus(0, Wild3Status.Poison) || !janus.Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("Status infliction must succeed after Eraser removes StatusLocked.");

                // Exact retail buff IDs 8 (Reflect) & 9 (StatusLock) in BuildMonsterAiContext.
                var bId = new Wild3Battle(18, sw, [new Wild3Enemy("Baphomet", 1000, 30, 10, 0, 0, monsterId: 164)
                {
                    StartBuffs = Wild3MonsterStartBuffs.Reflect | Wild3MonsterStartBuffs.StatusLock,
                }], randomSeed: 9);
                Wild3MonsterAiContext bCtx = bId.BuildMonsterAiContext(0);
                if (!bCtx.SelfHasBuffId!(8) || !bCtx.SelfHasBuffId!(9) || bCtx.SelfHasBuffId!(6))
                    throw new InvalidOperationException("SelfHasBuffId must map 8=Reflect and 9=StatusLock per SCUS_972.03 0x0020A5BC..0x0020AA34.");

                // Retail -0x7028(gp) AI matched-target selection (0x0021BB60 / 0x0021BBD0):
                // Party-status condition targets the exact afflicted Drifter (Jet=1, not default Virginia=0);
                // Ally-HP condition heals the exact injured ally (Ally 1, not full-HP Ally 0).
                var actions = new Wild3ActionRecord[800];
                actions[209] = new Wild3ActionRecord(0, 0, 0, 2, 0, 0, 0, 0, 0, TargetScope: 1); // single-target physical on party
                actions[762] = new Wild3ActionRecord(0, 0, 0, 20, 0x02, 0, 6, 0, 0, TargetScope: 2); // single-target ally heal
                sw.Party[0].Hp = 1000; sw.Party[0].Status = Wild3Status.None;
                sw.Party[1].Hp = 1000; sw.Party[1].Status = Wild3Status.Sleep;
                var hunter = new Wild3Enemy("Hunter", 1000, 80, 10, 0, 0, monsterId: 99)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 209, 100, Wild3MonsterAiCondition.PartyHasSpecificStatus, 3, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bTgt = new Wild3Battle(18, sw, [hunter], randomSeed: 5, actions: actions);
                int dealtTgt = bTgt.EnemyTakeTurn(0, memberIndex: 0);
                if (dealtTgt <= 0 || sw.Party[1].Hp >= 1000 || sw.Party[0].Hp != 1000 || hunter.LastTargetMemberIndex != 1)
                    throw new InvalidOperationException($"AI -0x7028(gp) party matched target must strike sleeping Jet(1), not Virginia(0): vHp={sw.Party[0].Hp} jHp={sw.Party[1].Hp} last={hunter.LastTargetMemberIndex}");

                sw.Party[1].Status = Wild3Status.None;
                var healer = new Wild3Enemy("Healer", 1000, 30, 10, 0, 0, magic: 60, monsterId: 100)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 762, 100, Wild3MonsterAiCondition.AllyHpPercentRange, 0, 50, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var injured = new Wild3Enemy("Injured", 1000, 30, 10, 0, 0, monsterId: 101) { Hp = 200 };
                var bHeal = new Wild3Battle(18, sw, [healer, injured], randomSeed: 5, actions: actions);
                bHeal.EnemyTakeTurn(0, memberIndex: 0);
                if (injured.Hp <= 200 || bHeal.LastEnemyAllyTargetIndex != 1)
                    throw new InvalidOperationException($"AI -0x7028(gp) ally matched target must heal injured ally(1): hp={injured.Hp} allyTarget={bHeal.LastEnemyAllyTargetIndex}");

                // Retail Confusion counter-attack block (SCUS_972.03 0x0021C33C, combatant byte +4054).
                var counterMon = new Wild3Enemy("Counterer", 2000, 50, 10, 0, 0, monsterId: 102)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 209, 100, Wild3MonsterAiCondition.CounterOnly, 0, 0, Wild3MonsterCounterKind.OnPhysical, 100, 0)],
                    Status = Wild3Status.Confusion,
                };
                var bConf = new Wild3Battle(18, sw, [counterMon], randomSeed: 11, actions: actions);
                sw.Party[0].Hp = 1000; sw.Party[0].Bullets = 8;
                bConf.PartyAttack(0, 0);
                if (bConf.LastCounterDamage != 0)
                    throw new InvalidOperationException($"Confused enemy must never counter-attack (0x0021C33C), got counterDmg={bConf.LastCounterDamage}.");
            }

            // Retail SF=32 missing-HP drain (SCUS_972.03 0x00211EE4), full 98-skill Copy Ability Enemy Power parity
            // (heals/buffs/debuffs/Eraser/Grav/statuses/SF=32), data-driven ActionRecord.ZoneId (+0x30), & 2-pass AI loop (0x0021B92C).
            {
                var epW = new Wild3World(256);
                epW.Party.Clear();
                epW.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 120, 20, 80) { Fp = 100, Bullets = 8, MaxBullets = 8, Magic = 60 });
                epW.Party.Add(new Wild3PartyMember("Jet", 25, 1000, 120, 20, 80) { Hp = 500, Fp = 100, Bullets = 8, MaxBullets = 8, Magic = 40 });

                var acts = new Wild3ActionRecord[800];
                // #31 Heal (single ally), #762 Heal (all allies)
                acts[31] = new Wild3ActionRecord(0, 12, 12, 1, Flags0: 0x02, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 5, TargetScope: 0, DescriptionIndex: 6);
                acts[762] = new Wild3ActionRecord(0, 36, 36, 2, Flags0: 0x02, Flags1: 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 5, TargetScope: 2, DescriptionIndex: 83);
                // #26 Shield, #757 Shield (Group: Kind=0, BuffBits=0x0001), #27 Protect, #64 Hyper
                acts[26] = new Wild3ActionRecord(0, 8, 8, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, BuffBits: 0x0002, TargetScope: 0, DescriptionIndex: 1);
                acts[757] = new Wild3ActionRecord(0, 24, 24, 0, 0, 0, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, BuffBits: 0x0001, TargetScope: 2, DescriptionIndex: 78);
                acts[64] = new Wild3ActionRecord(0, 48, 48, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, BuffBits: 0x0001, TargetScope: 0, DescriptionIndex: 21);
                // #35 Fragile (debuff), #43 Eraser (dispel), #44 Grav (SF=3), #281 Numb Light (Amnesia 0x0002), #42 Sleep (0x0080)
                acts[35] = new Wild3ActionRecord(0, 6, 6, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0002, TargetScope: 1, DescriptionIndex: 9);
                acts[43] = new Wild3ActionRecord(0, 24, 24, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, TargetScope: 1, DescriptionIndex: 16);
                acts[44] = new Wild3ActionRecord(0, 16, 16, 0, Flags0: 0x01, Flags1: 0x01, Kind: 1, NameId: 0, SpecialFormula: 3, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 17);
                acts[281] = new Wild3ActionRecord(0, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, StatusBits: 0x0002, TargetScope: 1, DescriptionIndex: 43);
                acts[42] = new Wild3ActionRecord(0, 32, 32, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, StatusBits: 0x0080, TargetScope: 1, DescriptionIndex: 15);
                // #240 Bright Blast (Light damage + Paralysis cure 0x0400)
                acts[240] = new Wild3ActionRecord(0x40, 16, 16, 3, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, StatusBits: 0x0400, TargetScope: 1, DescriptionIndex: 36);
                // #353 HP Robber (SF=32 missing-HP drain, Flags0=0x81)
                acts[353] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x81, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 32, ActionSubKind: 0, TargetScope: 1);
                // Synthetic action with ZoneId=12 (AntiArcanaZone) on a non-404 ID to prove +0x30 data-driven resolution
                acts[790] = new Wild3ActionRecord(0, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 12);
                // Non-copyable plain bite (#209, DescriptionIndex == 0)
                acts[209] = new Wild3ActionRecord(0, 0, 0, 2, 0, 0, Kind: 0, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1, DescriptionIndex: 0);

                // 1) SF=32 missing-HP drain (SCUS_972.03 0x00211EE4)
                var leech = new Wild3Enemy("Vampire", 1000, 40, 10, 10, 10, monsterId: 120)
                {
                    Hp = 650,
                    AiRules = [new Wild3MonsterAiRule(0, 353, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bSf32 = new Wild3Battle(18, epW, [leech], randomSeed: 3, actions: acts);
                int sf32Dmg = bSf32.EnemyTakeTurn(0, 0);
                if (sf32Dmg != 350 || epW.Party[0].Hp != 650 || leech.Hp != 1000 || bSf32.LastEnemyHealedHp != 350)
                    throw new InvalidOperationException($"SF=32 (#353 HP Robber) must deal exact missing HP 350 and drain +350: dmg={sf32Dmg} vHp={epW.Party[0].Hp} eHp={leech.Hp} heal={bSf32.LastEnemyHealedHp}");

                // 2) Data-driven ActionRecord.ZoneId (+0x30) activates AntiArcanaZone on arbitrary action ID #790
                var zoner = new Wild3Enemy("Zoner", 1000, 40, 10, 10, 10, monsterId: 121)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 790, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bZone = new Wild3Battle(18, epW, [zoner], randomSeed: 5, actions: acts);
                bZone.EnemyTakeTurn(0, 0);
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.AntiArcanaZone)
                    throw new InvalidOperationException($"ActionRecord.ZoneId=12 must activate AntiArcanaZone regardless of action ID, got {bZone.ActiveFieldZone}.");

                // 3) Copy Ability prioritizes retail DescriptionIndex > 0 skills over non-copyable plain attacks (#209)
                epW.Party[0].Hp = 1000; epW.Party[0].Fp = 100;
                epW.Party[1].Hp = 500;
                var copyTarget = new Wild3Enemy("Mimic", 2000, 30, 10, 0, 0, monsterId: 122)
                {
                    ActionIds = [209, 31, 757, 35, 43, 44, 281, 42],
                    DefenseBoosted = true,
                    Status = Wild3Status.Paralysis,
                };
                var bEpFull = new Wild3Battle(18, epW, [copyTarget], randomSeed: 7, actions: acts);
                bEpFull.PartyCopyAbilityArcana(0, 0, fpCost: 10);
                if (epW.Party[0].CopiedEnemyPowerIds.Contains(209) || !epW.Party[0].CopiedEnemyPowerIds.Contains(31))
                    throw new InvalidOperationException($"Copy Ability must prioritize DescriptionIndex>0 retail copyables over #209: [{string.Join(",", epW.Party[0].CopiedEnemyPowerIds)}]");

                // Execute copied #31 Heal on Jet (ally 1), #757 Shield (Group), #64 Hyper, #35 Fragile, #43 Eraser, #44 Grav, #281 Amnesia, #42 Sleep, #240 Bright Blast
                epW.Party[0].SetCopiedEnemyPowers([31, 757, 64, 43]);
                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 31, 0, allyTargetIndex: 1);
                if (!bEpFull.LastCopiedPowerSucceeded || bEpFull.LastCopiedPowerHealedHp <= 0 || epW.Party[1].Hp <= 500)
                    throw new InvalidOperationException($"Copied #31 Heal failed to heal Jet: ok={bEpFull.LastCopiedPowerSucceeded} healed={bEpFull.LastCopiedPowerHealedHp} jetHp={epW.Party[1].Hp}");

                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 757, 0);
                if (!bEpFull.LastCopiedPowerSucceeded || !bEpFull.PartyShielded)
                    throw new InvalidOperationException("Copied #757 Shield (Group) must set PartyShielded.");

                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 64, 0, allyTargetIndex: 0);
                if (!bEpFull.LastCopiedPowerSucceeded || !bEpFull.BuildMonsterAiContext(0).PartyHasBuffId!(0))
                    throw new InvalidOperationException("Copied #64 Hyper must apply Hyper buff to target ally.");

                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 43, 0);
                if (!bEpFull.LastCopiedPowerSucceeded || copyTarget.DefenseBoosted)
                    throw new InvalidOperationException("Copied #43 Eraser must strip enemy temporary buffs.");

                epW.Party[0].SetCopiedEnemyPowers([35, 44, 281, 42]);
                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 35, 0);
                if (!bEpFull.LastCopiedPowerSucceeded || !copyTarget.DefenseHalved)
                    throw new InvalidOperationException("Copied #35 Fragile must inflict DefenseHalved.");

                epW.Party[0].Fp = 100;
                int beforeGrav = copyTarget.Hp;
                int gravHit = bEpFull.PartyUseCopiedEnemyPower(0, 44, 0);
                if (gravHit != beforeGrav / 2 || copyTarget.Hp != beforeGrav - gravHit)
                    throw new InvalidOperationException($"Copied #44 Grav must halve enemy HP: hit={gravHit} before={beforeGrav} after={copyTarget.Hp}");

                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 281, 0);
                if (!bEpFull.LastCopiedPowerSucceeded || !copyTarget.Status.HasFlag(Wild3Status.Amnesia))
                    throw new InvalidOperationException("Copied #281 Numb Light must inflict Amnesia (StatusBits 0x0002).");

                epW.Party[0].Fp = 100;
                bEpFull.PartyUseCopiedEnemyPower(0, 42, 0);
                if (!bEpFull.LastCopiedPowerSucceeded || !copyTarget.Asleep)
                    throw new InvalidOperationException("Copied #42 Sleep must put enemy to sleep.");

                epW.Party[0].SetCopiedEnemyPowers([240]);
                epW.Party[0].Fp = 100;
                int bbDmg = bEpFull.PartyUseCopiedEnemyPower(0, 240, 0);
                if (bbDmg <= 0 || copyTarget.Status.HasFlag(Wild3Status.Paralysis))
                    throw new InvalidOperationException("Copied #240 Bright Blast must deal Light damage and cure Paralysis (CureStatusMask).");

                // 4) Retail 2-pass conditional AI loop (SCUS_972.03 0x0021B92C): Pass 0 fails prob roll (90 > 50), Pass 1 succeeds (10 <= 50).
                var aiRules2Pass = new Wild3MonsterAiRule[]
                {
                    new(0, 209, 50, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                    new(1, 210, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0),
                };
                int rollCall = 0;
                int pickedSlot = Wild3MonsterArchive.SelectNormalTurnSlot(aiRules2Pass, new Wild3MonsterAiContext(BattleTurn: 1, SelfHpPercent: 100, SelfMonsterId: 0, AliveAllies: 1, KoAllies: 0, AliveParty: 2, KoParty: 0), max => rollCall++ == 0 ? 90 : 10);
                if (pickedSlot != 0)
                    throw new InvalidOperationException($"SelectNormalTurnSlot must retry conditional loop on Pass 1 (0x0021B92C) before Pass 2 fallback; got slot {pickedSlot}.");
            }

            // Retail Enemy Power Reflect bounce (InnateReflect vs temporary Reflect), elemental ZoneBoostsElement (+50%), & Necronomicon/Sorcery parity.
            {
                var refW = new Wild3World(256);
                refW.Party.Clear();
                refW.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 120, 20, 80) { Fp = 100, Bullets = 8, MaxBullets = 8, Magic = 60 });
                var refActs = new Wild3ActionRecord[400];
                refActs[33] = new Wild3ActionRecord(0x01, 16, 16, 3, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 24); // Cremate (Kind=1 Arcana, reflectable)
                refActs[228] = new Wild3ActionRecord(0x01, 16, 16, 3, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 24); // Caloric Sphere (Kind=2 monster skill, bypasses Reflect)
                refActs[365] = new Wild3ActionRecord(0x10, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 4); // Water Zone
                refActs[230] = new Wild3ActionRecord(0x10, 16, 16, 3, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 26); // Hydro Launcher (Water)

                var reflector = new Wild3Enemy("Zeins", 2000, 30, 10, 0, 0, monsterId: 150) { TraitFlags = Wild3MonsterTraits.InnateReflect };
                var bRef = new Wild3Battle(18, refW, [reflector], randomSeed: 3, actions: refActs);
                refW.Party[0].SetCopiedEnemyPowers([33, 228, 230]);
                // SCUS_972.03 0x0014D8AC..0x0014D938: Kind==1 Arcana bounces off InnateReflect; Kind==2 monster skill bypasses Reflect!
                int refHit = bRef.PartyUseCopiedEnemyPower(0, 33, 0);
                if (refHit != 0 || bRef.LastPartyArcanaReflectedDamage <= 0 || refW.Party[0].Hp >= 1000 || !reflector.Reflecting)
                    throw new InvalidOperationException($"Copied Kind==1 Arcana #33 must bounce off InnateReflect enemy without consuming Reflect: hit={refHit} bounced={bRef.LastPartyArcanaReflectedDamage} hp={refW.Party[0].Hp} refl={reflector.Reflecting}");
                refW.Party[0].Hp = 1000; refW.Party[0].Fp = 100;
                int bypassHit = bRef.PartyUseCopiedEnemyPower(0, 228, 0);
                if (bypassHit <= 0 || refW.Party[0].Hp != 1000)
                    throw new InvalidOperationException($"Copied Kind==2 Monster Skill #228 must bypass Reflect (0x0014D8BC): hit={bypassHit} hp={refW.Party[0].Hp}");

                // Water Zone boosts copied Water Enemy Power #230 by +50%
                var plainFoe = new Wild3Enemy("Dummy", 4000, 10, 10, 0, 0, magicDefense: 10, monsterId: 151)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 365, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var bZ = new Wild3Battle(18, refW, [plainFoe], randomSeed: 5, actions: refActs);
                refW.Party[0].Hp = 1000; refW.Party[0].Fp = 100;
                int beforeZoneDmg = bZ.PartyUseCopiedEnemyPower(0, 230, 0);
                bZ.EnemyTakeTurn(0, 0); // activates Water Zone (ZoneId=4)
                refW.Party[0].Fp = 100;
                int inZoneDmg = bZ.PartyUseCopiedEnemyPower(0, 230, 0);
                if (bZ.ActiveFieldZone != Wild3BattleFieldZone.WaterZone || inZoneDmg <= beforeZoneDmg)
                    throw new InvalidOperationException($"Water Zone must boost copied Water Enemy Power #230 (+50%): zone={bZ.ActiveFieldZone} before={beforeZoneDmg} after={inZoneDmg}");
            }

            // Retail BTL/BTLMON.BIN ActionSlot (+0x16 ApproachMode, +0x1C AnimId, +0x38 AimBonusPercent, +0x3C StatusChancePercent) combat contracts.
            {
                var asWorld = new Wild3World(256);
                asWorld.Party.Add(asWorld.NewDrifter("Virginia", 0));
                asWorld.Party[0].Hp = 1000;
                asWorld.Party[0].MaxHp = 1000;
                asWorld.Party[0].Eva = 400; // High EVA so base AIM=40 rarely hits, whereas +500% AIM bonus reliably hits.
                var asActs = new Wild3ActionRecord[300];
                // Action #282: physical strike with Poison infliction (StatusBits=0x0020)
                asActs[282] = new Wild3ActionRecord(0, 0, 0, 2, 0, 0, 0, 0, 0, ActionSubKind: 0, StatusBits: 0x0020, TargetScope: 1);

                // StatusChancePercent == 0 (+0x3C = 0) must suppress non-Fallen status infliction, while AnimId/ApproachMode are reported.
                var zeroStatusFoe = new Wild3Enemy("ZeroStatusFoe", 500, 40, 10, 0, 0, monsterId: 253, aim: 400)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 282, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0, ApproachMode: 1, AnimId: 12, AimBonusPercent: 0, StatusChancePercent: 0)],
                };
                var bZeroSt = new Wild3Battle(1, asWorld, [zeroStatusFoe], randomSeed: 7, actions: asActs);
                for (int k = 0; k < 5; k++)
                {
                    asWorld.Party[0].Hp = 1000;
                    asWorld.Party[0].Status = Wild3Status.None;
                    bZeroSt.EnemyTakeTurn(0, 0);
                    if (bZeroSt.LastEnemyActionAnimId != 12 || bZeroSt.LastEnemyActionApproachMode != 1)
                        throw new InvalidOperationException($"Expected LastEnemyActionAnimId=12 & ApproachMode=1, got ({bZeroSt.LastEnemyActionAnimId}, {bZeroSt.LastEnemyActionApproachMode}).");
                    if (asWorld.Party[0].Status != Wild3Status.None)
                        throw new InvalidOperationException($"ActionSlot +0x3C StatusChancePercent=0 must not inflict Poison (got {asWorld.Party[0].Status}).");
                }

                // StatusChancePercent == 100 (+0x3C = 100) must deterministically inflict Poison when unwarded.
                var fullStatusFoe = new Wild3Enemy("FullStatusFoe", 500, 40, 10, 0, 0, monsterId: 11, aim: 400)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 282, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0, ApproachMode: 0, AnimId: 13, AimBonusPercent: 0, StatusChancePercent: 100)],
                };
                asWorld.Party[0].Status = Wild3Status.None;
                var bFullSt = new Wild3Battle(1, asWorld, [fullStatusFoe], randomSeed: 7, actions: asActs);
                bFullSt.EnemyTakeTurn(0, 0);
                if (!asWorld.Party[0].Status.HasFlag(Wild3Status.Poison) || bFullSt.LastEnemyActionAnimId != 13 || bFullSt.LastEnemyActionApproachMode != 0)
                    throw new InvalidOperationException($"ActionSlot +0x3C StatusChancePercent=100 failed: status={asWorld.Party[0].Status} anim={bFullSt.LastEnemyActionAnimId} app={bFullSt.LastEnemyActionApproachMode}.");

                // ActionSlot +0x38 AimBonusPercent (+500%) must boost physical hit rate against high-EVA Drifter.
                asWorld.Party[0].Status = Wild3Status.None;
                asWorld.Party[0].Eva = 400;
                var lowAimFoe = new Wild3Enemy("AimFoe", 500, 60, 10, 0, 0, monsterId: 24, aim: 40);
                var bAimBase = new Wild3Battle(1, asWorld, [lowAimFoe], randomSeed: 123, actions: asActs);
                int hitsBase = 0, hitsBoosted = 0;
                for (int k = 0; k < 40; k++)
                {
                    asWorld.Party[0].Hp = 1000;
                    bAimBase.EnemyAttack(0, 0, actionPower: 2, aimBonusPercent: 0);
                    if (!bAimBase.LastAttackEvaded) hitsBase++;
                    asWorld.Party[0].Hp = 1000;
                    bAimBase.EnemyAttack(0, 0, actionPower: 2, aimBonusPercent: 500);
                    if (!bAimBase.LastAttackEvaded) hitsBoosted++;
                }
                if (hitsBoosted <= hitsBase + 10)
                    throw new InvalidOperationException($"ActionSlot +0x38 AimBonusPercent=+500% must significantly raise hit rate: base={hitsBase}/40 boosted={hitsBoosted}/40.");
            }

            // Retail SCUS_972.03 0x00210CBC SpecialFormula 10 (#250/#352 enemy berry heal): fixed 300 HP (not MaxHp / 5).
            {
                var sf10W = new Wild3World(256);
                sf10W.Party.Add(sf10W.NewDrifter("Virginia", 0));
                var sf10Acts = new Wild3ActionRecord[360];
                sf10Acts[352] = new Wild3ActionRecord(0, 0, 0, 3, 0x01, 0x00, 2, 0, SpecialFormula: 10, TargetScope: 0);
                var sf10Foe = new Wild3Enemy("GobHeal", 5000, 40, 10, 0, 0, monsterId: 120)
                {
                    Hp = 1000,
                    AiRules = [new Wild3MonsterAiRule(0, 352, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var sf10B = new Wild3Battle(1, sf10W, [sf10Foe], randomSeed: 3, actions: sf10Acts);
                sf10B.EnemyTakeTurn(0, 0);
                if (sf10Foe.Hp != 1300 || sf10B.LastEnemyHealedHp != 300)
                    throw new InvalidOperationException($"SF=10 (0x00210CBC) must heal exactly 300 HP: hp={sf10Foe.Hp} healed={sf10B.LastEnemyHealedHp}.");
            }

            // Retail BTL/BTLMON.BIN ActionSlot +0x22 multi-hit count (LastEnemyActionHitCount) & IWildArmsHost.SetActorShadow boundary check.
            {
                var mhW = new Wild3World(256);
                mhW.Party.Add(mhW.NewDrifter("Virginia", 0));
                mhW.Party[0].Hp = 1000;
                mhW.Party[0].MaxHp = 1000;
                var mhActs = new Wild3ActionRecord[710];
                mhActs[706] = new Wild3ActionRecord(0, 0, 0, 2, 0x01, 0x00, 0, 0, 0, ActionSubKind: 0, TargetScope: 1);
                var mhFoe = new Wild3Enemy("MultiHitFoe", 500, 40, 10, 0, 0, monsterId: 140, aim: 300)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 706, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.None, 0, 0, ApproachMode: 1, AnimId: 11, AimBonusPercent: 0, StatusChancePercent: 75, HitCount: 7, FirstImpactFrame: 60)],
                };
                var mhB = new Wild3Battle(1, mhW, [mhFoe], randomSeed: 9, actions: mhActs);
                mhB.EnemyTakeTurn(0, 0);
                if (mhB.LastEnemyActionHitCount != 7)
                    throw new InvalidOperationException($"Expected LastEnemyActionHitCount=7 for M#140 #706, got {mhB.LastEnemyActionHitCount}.");
            }

            // Retail SCUS_972.03 MTC (Material Charge) lifecycle, Camp consumables (#21/#22/#23/#34), PS #47 MTC Recovery, & Level-Up HP delta / Corpse Ring parity.
            {
                var wM = new Wild3World(256);
                wM.ExperienceTable = [7, 26, 63, 124, 215, 342, 511, 728, 999, 1463];
                wM.Party.Add(new Wild3PartyMember("Virginia", 1, 200, 0, 20, 10, maxBullets: 6) { Magic = 80 });
                wM.EquipMediumSlot(0, 0, 1); // Schturdark
                var vm0 = wM.Party[0];
                if (vm0.Mtc != 1 || vm0.MaxMtc != 1 || vm0.MtcExp != 0 || vm0.MtcGrowthLevel != 0)
                    throw new InvalidOperationException($"New Drifter must start at MTC 1/1 (0x12F70C): {vm0.Mtc}/{vm0.MaxMtc}.");
                // Growth Egg (#34, 0x00226440): +1 MaxMtc & +1 Mtc, capped at 100
                wM.SetItemCount(Wild3ItemIds.GrowthEgg, 2);
                if (!wM.UseGrowthEgg(0) || vm0.Mtc != 2 || vm0.MaxMtc != 2 || wM.GetItemCount(Wild3ItemIds.GrowthEgg) != 1)
                    throw new InvalidOperationException($"GrowthEgg must raise MTC to 2/2: {vm0.Mtc}/{vm0.MaxMtc}.");
                vm0.MaxMtc = 100; vm0.Mtc = 100;
                if (wM.UseGrowthEgg(0) || wM.GetItemCount(Wild3ItemIds.GrowthEgg) != 1)
                    throw new InvalidOperationException("GrowthEgg must not consume at MaxMtc cap 100 (0x00226474).");
                vm0.MaxMtc = 1; vm0.Mtc = 1;
                // Guardian Summon spend (0x00159DF4), Insufficient MTC reject (0x00157F04), Summon-kill MTC EXP (0x002005AC -> 0x0018E220), & Victory MTC level-up (0x00234968 -> 0x0018E2E0)
                var eM = new Wild3Enemy("Foe", 10, 5, 0, 0, 0, level: 8); // 8*100 / 1 = 800 MTC EXP >= 700 threshold (rank 0)
                var bM = new Wild3Battle(1, wM, [eM], randomSeed: 7);
                vm0.Fp = 50;
                int sDmg = bM.PartySummonGuardian(0, 0);
                if (sDmg <= 0 || bM.Outcome != Wild3BattleOutcome.Victory || vm0.MtcExp != 800 || vm0.MaxMtc != 2 || vm0.Mtc != 1 || vm0.MtcGrowthLevel != 1 || !bM.MtcLeveledUpMembers.Contains("Virginia"))
                    throw new InvalidOperationException($"Summon kill MTC EXP/level-up mismatch: dmg={sDmg}, mtc={vm0.Mtc}/{vm0.MaxMtc}, mtcExp={vm0.MtcExp}, rank={vm0.MtcGrowthLevel}.");
                // Insufficient MTC rejection (0x00157F04): at Mtc=0, summon fails without spending FP
                vm0.Mtc = 0;
                var bM2 = new Wild3Battle(2, wM, [new Wild3Enemy("Foe2", 500, 5, 0, 0, 0)], randomSeed: 8);
                vm0.Fp = 60;
                if (bM2.PartySummonGuardian(0, 0) != 0 || !bM2.LastSummonInsufficientMtc || vm0.Fp != 60)
                    throw new InvalidOperationException($"Summon at Mtc=0 must fail with LastSummonInsufficientMtc and preserve FP: ins={bM2.LastSummonInsufficientMtc}, fp={vm0.Fp}.");
                // Inn / Script Rest (0x001B5350) restores Mtc = MaxMtc
                wM.FullRestoreAtScriptRest(new Random(1));
                if (vm0.Mtc != vm0.MaxMtc)
                    throw new InvalidOperationException($"FullRestoreAtScriptRest must refill Mtc to MaxMtc: {vm0.Mtc}/{vm0.MaxMtc}.");
                // SaveVersion 37 round-trip of Mtc, MaxMtc, MtcExp, MtcGrowthLevel
                vm0.Mtc = 1;
                byte[] v37 = wM.SaveToBytes();
                var wMReload = new Wild3World(256);
                wMReload.LoadFromBytes(v37);
                if (wMReload.Party[0].Mtc != 1 || wMReload.Party[0].MaxMtc != 2 || wMReload.Party[0].MtcExp != 800 || wMReload.Party[0].MtcGrowthLevel != 1)
                    throw new InvalidOperationException("SaveVersion 37 did not preserve Mtc/MaxMtc/MtcExp/MtcGrowthLevel.");
                // Grab Bag (#21, +500 EXP) & Big Grab Bag (#22, +1,000 EXP) with level-ups (0x002261E4..0x002263A4)
                var wGb = new Wild3World(64);
                wGb.ExperienceTable = [7, 26, 63, 124, 215, 342, 511, 728, 999, 1463, 2072];
                wGb.Party.Add(new Wild3PartyMember("Jet", 1, 200, 0, 20, 10) { Hp = 100 });
                wGb.SetItemCount(Wild3ItemIds.GrabBag, 1);
                wGb.SetItemCount(Wild3ItemIds.BigGrabBag, 1);
                if (!wGb.OpenGrabBag(big: false, 0) || wGb.Party[0].Experience != 500 || wGb.Party[0].Level != 7 || wGb.LastGrabBagLevelsGained != 6)
                    throw new InvalidOperationException($"GrabBag (#21) must award +500 EXP & level up to Lv7: exp={wGb.Party[0].Experience}, lv={wGb.Party[0].Level}.");
                // Level-up HP delta check (0x0018E1A4..0x0018E1DC): Jet started at 100/200 HP, gained 6*25=150 MaxHp -> 250/350 (NOT full-healed to 350!)
                if (wGb.Party[0].MaxHp != 350 || wGb.Party[0].Hp != 250)
                    throw new InvalidOperationException($"Retail level-up must add deltaMaxHp (100+150=250/350), not full-heal: {wGb.Party[0].Hp}/{wGb.Party[0].MaxHp}.");
                // Corpse Ring (#146, 0x0018E1B4) suppresses level-up HP gain, and LVL Apple (#23, 0x00226400) syncs Experience floor
                wGb.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                wGb.SetItemCount(Wild3ItemIds.LvlApple, 1);
                if (!wGb.UseLvlApple(0) || wGb.Party[0].Level != 8 || wGb.Party[0].Hp != 250 || wGb.Party[0].Experience != 511)
                    throw new InvalidOperationException($"UseLvlApple+CorpseRing mismatch: lv={wGb.Party[0].Level}, hp={wGb.Party[0].Hp}, exp={wGb.Party[0].Experience}.");
                if (!wGb.OpenGrabBag(big: true, 0) || wGb.Party[0].Experience != 1511 || wGb.Party[0].Level != 11)
                    throw new InvalidOperationException($"BigGrabBag (#22) must award +1,000 EXP (511->1511, Lv11): exp={wGb.Party[0].Experience}, lv={wGb.Party[0].Level}.");
            }

            // Retail SCUS_972.03 0x0023F7B0 Personal Skill Bonus EXP Activation wiring & Lock On 2.0x Critical formula (Wave 2).
            {
                var wPs2 = new Wild3World(64);
                var p0 = new Wild3PartyMember("Virginia", 20, 1000, 100, 100, 50, 6) { Rfx = 60, Luck = Wild3Luck.Best, PsPoints = 200 };
                wPs2.Party.Add(p0);
                foreach (var sk in new[]
                {
                    Wild3PersonalSkill.Attacker, Wild3PersonalSkill.Attacker,
                    Wild3PersonalSkill.CriticalHit, Wild3PersonalSkill.CriticalHit,
                    Wild3PersonalSkill.Weakness, Wild3PersonalSkill.Weakness,
                    Wild3PersonalSkill.Necronomicon, Wild3PersonalSkill.Necronomicon,
                    Wild3PersonalSkill.GreenThumb, Wild3PersonalSkill.GreenThumb,
                    Wild3PersonalSkill.ForceCharge, Wild3PersonalSkill.LifeCharge,
                    Wild3PersonalSkill.StatusLock, Wild3PersonalSkill.PowerCancel,
                    Wild3PersonalSkill.PoisonWard, Wild3PersonalSkill.PoisonWard, Wild3PersonalSkill.PoisonWard, Wild3PersonalSkill.PoisonWard,
                    Wild3PersonalSkill.FireWard, Wild3PersonalSkill.FireWard, Wild3PersonalSkill.FireWard, Wild3PersonalSkill.FireWard,
                    Wild3PersonalSkill.SosGuard, Wild3PersonalSkill.SosCritical, Wild3PersonalSkill.SosSupport,
                    Wild3PersonalSkill.SosRfxBoost, Wild3PersonalSkill.SosFpBoost, Wild3PersonalSkill.SosInvisible,
                    Wild3PersonalSkill.SosPowerBoost, Wild3PersonalSkill.SosPowerBoost,
                    Wild3PersonalSkill.Defender, Wild3PersonalSkill.ArcanaBlocker,
                })
                    wPs2.LearnPersonalSkill(0, sk);
                wPs2.SetItemCount(Wild3ItemIds.HealBerry, 2);
                var fireWeakAff = new Wild3ElementAffinities(Fire: Wild3Affinity.Weak);
                var ePs = new Wild3Enemy("PsTarget", 50000, 100, 10, 0, 0, affinities: fireWeakAff, magic: 60, magicDefense: 10);
                var bPs = new Wild3Battle(1, wPs2, [ePs], randomSeed: 42);
                p0.Fp = 100;
                // Lock On (0x40, additive +100% Force FP + 100% Lock On = 3x, no random Crit per 0x001496C4) triggers #46 ATT Plus;
                // Critical PartyAttack (0x28E0) triggers #22 Critical Hit.
                int loDmg = bPs.PartyLockOn(0, 0);
                if (bPs.LastAttackCritical || loDmg < 500)
                    throw new InvalidOperationException($"Retail PartyLockOn (3x additive, no Crit 0x1496C4) mismatch: crit={bPs.LastAttackCritical}, dmg={loDmg}.");
                p0.CritLevel = 48;
                bPs.PartyAttack(0, 0);
                var trig = bPs.GetTriggeredPersonalSkills(0);
                if (!bPs.LastAttackCritical || !trig.Contains(46) || !trig.Contains(22))
                    throw new InvalidOperationException($"PartyLockOn/Critical PartyAttack failed to record #46/#22 Bonus EXP activations: [{string.Join(",", trig)}].");
                // Fire Arcana against Fire-Weak enemy triggers #45 Necronomicon and #40 Weakness
                p0.Fp = 100;
                bPs.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Fire);
                trig = bPs.GetTriggeredPersonalSkills(0);
                if (!trig.Contains(45) || !trig.Contains(40))
                    throw new InvalidOperationException($"PartyArcana failed to record #45/#40 activations: [{string.Join(",", trig)}].");
                // Unguarded with #0 Poison Ward (rank 4) blocks Poison and records #0
                bPs.EnemyInflictStatus(0, 0, Wild3Status.Poison);
                if (!bPs.GetTriggeredPersonalSkills(0).Contains(0))
                    throw new InvalidOperationException("Poison Ward rank 4 did not record #0 activation.");
                // Guard triggers #51 Force Charge and #52 Life Charge (when hurt)
                p0.Hp = 500;
                bPs.PartyGuard(0);
                trig = bPs.GetTriggeredPersonalSkills(0);
                if (!trig.Contains(51) || !trig.Contains(52))
                    throw new InvalidOperationException($"PartyGuard failed to record #51/#52 activations: [{string.Join(",", trig)}].");
                // Guarding with #56 Status Guard blocks Confusion and records #56
                bPs.EnemyInflictStatus(0, 0, Wild3Status.Confusion);
                if (!bPs.GetTriggeredPersonalSkills(0).Contains(56))
                    throw new InvalidOperationException("Guarded Status Guard did not record #56 activation.");
                bPs.PartyUseItem(0, Wild3ItemIds.HealBerry, 0); // records #48 Green Thumb
                if (!bPs.GetTriggeredPersonalSkills(0).Contains(48))
                    throw new InvalidOperationException("PartyUseItem HealBerry did not record #48 Green Thumb activation.");
                // Enemy Fire magic triggers #13 Fire Ward (or #44 Arcana Blocker)
                bPs.EnemyMagicAttack(0, 0, actionPower: 3, element: Wild3Element.Fire);
                if (!bPs.GetTriggeredPersonalSkills(0).Contains(13) && !bPs.GetTriggeredPersonalSkills(0).Contains(44))
                    throw new InvalidOperationException($"Enemy Fire magic did not record #13 Fire Ward or #44 Arcana Blocker: [{string.Join(",", bPs.GetTriggeredPersonalSkills(0))}].");
                // Power Cancel records #30
                bPs.PartyCancelCommand(0);
                if (!bPs.GetTriggeredPersonalSkills(0).Contains(30))
                    throw new InvalidOperationException("PartyCancelCommand did not record #30 Power Cancel activation.");
                // Enemy hit dropping p0 into SOS (<=25% HP) triggers #31/#33/#34/#35/#36; SOS Lock On records #37/#32
                p0.Hp = 260;
                for (int tries = 0; tries < 10 && !p0.IsInSos; tries++)
                    bPs.EnemyAttack(0, 0, actionPower: 1);
                if (!p0.IsInSos) p0.Hp = 100;
                trig = bPs.GetTriggeredPersonalSkills(0);
                if (!trig.Contains(31) || !trig.Contains(33) || !trig.Contains(34) || !trig.Contains(35) || !trig.Contains(36))
                    throw new InvalidOperationException($"SOS entry failed to record #31/#33/#34/#35/#36 activations: hp={p0.Hp}, [{string.Join(",", trig)}].");
                p0.Fp = 100; p0.Bullets = 6; p0.CritLevel = 48;
                bPs.PartyLockOn(0, 0);
                bPs.PartyAttack(0, 0);
                trig = bPs.GetTriggeredPersonalSkills(0);
                if (!trig.Contains(37) || !trig.Contains(32))
                    throw new InvalidOperationException($"SOS LockOn/Critical PartyAttack missed #37/#32 activations: [{string.Join(",", trig)}].");
                if (bPs.GetBonusTenths(0) < 10)
                    throw new InvalidOperationException($"Expected >=10 Bonus EXP tenths from PS activations, got {bPs.GetBonusTenths(0)}.");
                // SCUS_972.03 0x0023F7B8..0x0023F7C4: Sandcraft and Lombardia battles MUST suppress PS Bonus EXP activations!
                var bSandPs = new Wild3Battle(1, wPs2, [new Wild3Enemy("SandFoe", 5000, 10, 0, 0, 0)], randomSeed: 7, formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                bSandPs.RecordPersonalSkillActivation(0, 46);
                if (bSandPs.GetBonusTenths(0) != 0 || bSandPs.GetTriggeredPersonalSkills(0).Count != 0)
                    throw new InvalidOperationException("Sandcraft battle must suppress 0x0023F7B0 PS Bonus EXP activations.");
                var bLombPs = new Wild3Battle(1, wPs2, [new Wild3Enemy("SkyFoe", 5000, 10, 0, 0, 0)], randomSeed: 7, formationCombatMode: Wild3FormationCombatMode.Lombardia);
                bLombPs.RecordPersonalSkillActivation(0, 46);
                if (bLombPs.GetBonusTenths(0) != 0 || bLombPs.GetTriggeredPersonalSkills(0).Count != 0)
                    throw new InvalidOperationException("Lombardia battle must suppress 0x0023F7B0 PS Bonus EXP activations.");
            }

            // Retail SCUS_972.03 Wave 3: Battle Zones (#0..#11: 2.0x/0.25x elemental + Active50/100 trigger, Zone 8/9 /5 dmg,
            // Zone 10 HasteField random RFX, Zone 11 ContaminatedCrust MaxHP/10+1 EOR), Luck Mode 3 KO penalty + FP=0, & Hyper/Valiant/Attach mutual exclusion.
            {
                // 1. Luck Mode 3 (0x002E9D40 / 0x001FF214): downward-only shift; Worst never rises; Best drops over rolls.
                var rngL3 = new Random(123);
                bool anyDrop = false;
                for (int k = 0; k < 64; k++)
                {
                    if (Wild3World.RetailRollLuckTransition(Wild3Luck.Worst, 3, rngL3) != Wild3Luck.Worst)
                        throw new InvalidOperationException("Luck Mode 3 must never raise Worst luck.");
                    Wild3Luck next = Wild3World.RetailRollLuckTransition(Wild3Luck.Best, 3, rngL3);
                    if (next > Wild3Luck.Best) throw new InvalidOperationException("Luck Mode 3 exceeded Best.");
                    if (next < Wild3Luck.Best) anyDrop = true;
                }
                if (!anyDrop) throw new InvalidOperationException("Luck Mode 3 never lowered Best luck across 64 rolls.");

                // 2. KO zeroes FP (0x001FF200) and rolls Mode 3 Luck penalty (0x001FF214); Level-up rolls Mode 1 (0x0018E1E0).
                var wKo = new Wild3World(64);
                var mKo = new Wild3PartyMember("Jet", 10, 100, 0, 50, 0) { Hp = 10, Luck = Wild3Luck.Best };
                wKo.Party.Add(mKo);
                var eKo = new Wild3Enemy("Slayer", 5000, 500, 10, 0, 0);
                var bKo = new Wild3Battle(1, wKo, [eKo], randomSeed: 99);
                mKo.Fp = 85;
                bKo.EnemyAttack(0, 0, actionPower: 5);
                if (mKo.Hp != 0 || mKo.Fp != 0)
                    throw new InvalidOperationException($"Retail KO must zero FP (0x001FF200): hp={mKo.Hp}, fp={mKo.Fp}.");
                bool luckChangedOnLvUp = false;
                var lvRng = new Random(7);
                for (int k = 0; k < 20; k++)
                {
                    var mLv = new Wild3PartyMember("Clive", 1, 200, 0, 20, 10) { Luck = Wild3Luck.Normal };
                    mLv.ApplyLevelUp(null, false, lvRng);
                    if (mLv.Luck != Wild3Luck.Normal) { luckChangedOnLvUp = true; break; }
                }
                if (!luckChangedOnLvUp) throw new InvalidOperationException("ApplyLevelUp with rng did not roll Luck Mode 1 (0x0018E1E0).");

                // 3. Elemental Field Zone (0x00201DC0 / 0x00213784..0x002137EC / 0x001FD5B0): FlamingZone 2.0x Fire, 0.25x Ice, Active100 trigger.
                if (Wild3Battle.RetailElementalZoneRelation(Wild3BattleFieldZone.FlamingZone, Wild3Element.Fire) != 1
                    || Wild3Battle.RetailElementalZoneRelation(Wild3BattleFieldZone.FlamingZone, Wild3Element.Ice) != -1
                    || Wild3Battle.RetailElementalZoneRelation(Wild3BattleFieldZone.WaterZone, Wild3Element.Thunder) != -1
                    || Wild3Battle.RetailElementalZoneRelation(Wild3BattleFieldZone.ContaminatedCrust, Wild3Element.Earth) != 0)
                    throw new InvalidOperationException("RetailElementalZoneRelation mismatch.");
                var zActs = new Wild3ActionRecord[640];
                zActs[366] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 0);
                zActs[452] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 11);
                zActs[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 8);
                zActs[498] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 9);
                zActs[499] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 10);

                var wZ = new Wild3World(64);
                var mZ = new Wild3PartyMember("Virginia", 20, 1000, 100, 100, 20, 6) { Magic = 120, Rfx = 1 };
                wZ.Party.Add(mZ);
                var fireAct100 = new Wild3ElementAffinities(Fire: Wild3Affinity.Active100);
                var eZoneNeutral = new Wild3Enemy("NeutralFoe", 50000, 100, 10, 0, 0, magic: 100, magicDefense: 10);
                var eZoneAct = new Wild3Enemy("FlameCore", 50000, 100, 10, 0, 0, affinities: fireAct100);
                var bZ0 = new Wild3Battle(1, wZ, [eZoneNeutral, eZoneAct], randomSeed: 12);
                mZ.Fp = 100;
                int baseFire = bZ0.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Fire);
                mZ.Fp = 100;
                int baseIce = bZ0.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Ice);
                var bZ1 = new Wild3Battle(1, wZ, [new Wild3Enemy("NeutralFoe", 50000, 100, 10, 0, 0, magic: 100, magicDefense: 10), eZoneAct], randomSeed: 12, actions: zActs);
                bZ1.ExecuteEnemyAction(0, 0, 366);
                if (bZ1.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || eZoneAct.ActiveBoostTurns100 <= 0)
                    throw new InvalidOperationException($"FlamingZone activation must trigger enemy Active100 (0x001FD5B0): zone={bZ1.ActiveFieldZone}, act100={eZoneAct.ActiveBoostTurns100}.");
                mZ.Fp = 100;
                int boostedFire = bZ1.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Fire);
                mZ.Fp = 100;
                int suppressedIce = bZ1.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Ice);
                if (boostedFire < baseFire * 14 / 10 || suppressedIce > baseIce * 4 / 10)
                    throw new InvalidOperationException($"FlamingZone 2.0x/0.25x mismatch: baseFire={baseFire} boostedFire={boostedFire} baseIce={baseIce} suppressedIce={suppressedIce}.");

                // 4. Zone 8 DefenseField (/5 physical) & Zone 9 ResistanceField (/5 magic) (0x0015C92C..0x0015C9B0).
                var bDefBase = new Wild3Battle(1, wZ, [new Wild3Enemy("Tank", 50000, 100, 10, 0, 0, magic: 100, magicDefense: 10)], randomSeed: 15);
                mZ.Bullets = 6; mZ.Fp = 100;
                int basePhys = bDefBase.PartyAttack(0, 0);
                mZ.Fp = 100;
                int baseMag = bDefBase.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.None);
                var bDefZone = new Wild3Battle(1, wZ, [new Wild3Enemy("Tank", 50000, 100, 10, 0, 0, magic: 100, magicDefense: 10)], randomSeed: 15, actions: zActs);
                bDefZone.ExecuteEnemyAction(0, 0, 497);
                mZ.Bullets = 6; mZ.Fp = 100;
                int defFieldPhys = bDefZone.PartyAttack(0, 0);
                mZ.Fp = 100;
                int defFieldMag = bDefZone.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.None);
                if (defFieldPhys > basePhys / 3 || defFieldMag < baseMag * 6 / 10)
                    throw new InvalidOperationException($"Zone 8 DefenseField must divide physical by 5 only: basePhys={basePhys} defPhys={defFieldPhys} baseMag={baseMag} defMag={defFieldMag}.");
                mZ.Fp = 100;
                bDefZone.PartyResetArcana(0);
                bDefZone.ExecuteEnemyAction(0, 0, 498);
                mZ.Fp = 100;
                int resFieldMag = bDefZone.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.None);
                if (resFieldMag > baseMag / 3)
                    throw new InvalidOperationException($"Zone 9 ResistanceField must divide magic by 5: baseMag={baseMag} resMag={resFieldMag}.");

                // 5. Zone 10 HasteField (0x001509F0): replaces turn-order RFX with rand()%100 so RFX=1 Drifter can outspeed RFX=250 foe.
                var bHaste = new Wild3Battle(1, wZ, [new Wild3Enemy("Speedster", 50000, 10, 10, 0, 0, reflex: 250)], randomSeed: 21, actions: zActs);
                bHaste.ExecuteEnemyAction(0, 0, 499);
                bool slowDrifterWentFirst = false;
                for (int t = 0; t < 24; t++)
                {
                    if (bHaste.GetTurnOrder()[0].IsParty) { slowDrifterWentFirst = true; break; }
                }
                if (!slowDrifterWentFirst)
                    throw new InvalidOperationException("Zone 10 HasteField did not randomize turn order RFX (0x001509F0).");

                // 6. Zone 11 ContaminatedCrust (0x00205580..0x00205690): deals MaxHP / 10 + 1 damage to living party members at EOR.
                var bCrust = new Wild3Battle(1, wZ, [new Wild3Enemy("CrustFoe", 50000, 10, 10, 0, 0)], randomSeed: 31, actions: zActs);
                bCrust.ExecuteEnemyAction(0, 0, 452);
                mZ.Hp = 1000;
                int crustDmg = bCrust.ApplyContaminatedCrustTick(0);
                if (crustDmg != 101 || mZ.Hp != 899)
                    throw new InvalidOperationException($"Zone 11 ContaminatedCrust must deal MaxHP/10+1 (101): dmg={crustDmg}, hp={mZ.Hp}.");

                // 7. Buff mutual exclusion (0x0020AA3C, 0x0020EC18, 0x0020EDDC): Hyper <-> Valiant <-> Element Attachment.
                var bMx = new Wild3Battle(1, wZ, [new Wild3Enemy("Dummy", 5000, 10, 10, 0, 0)], randomSeed: 41);
                mZ.Fp = 100;
                bMx.PartyHyper(0, 0);
                if (!bMx.IsMemberHyper(0)) throw new InvalidOperationException("PartyHyper failed.");
                mZ.Fp = 100;
                bMx.PartyAttachmentArcana(0, 0, Wild3Element.Fire);
                if (bMx.IsMemberHyper(0) || bMx.GetAttachedElement(0) != Wild3Element.Fire)
                    throw new InvalidOperationException("PartyAttachmentArcana must clear Hyper (0x0020EDDC).");
                mZ.Fp = 100;
                bMx.PartyValiantBuffArcana(0, 0);
                if (bMx.GetAttachedElement(0) != Wild3Element.None || !bMx.IsMemberValiant(0))
                    throw new InvalidOperationException("PartyValiantBuffArcana must clear Element Attachment (0x0020AA3C).");
                mZ.Fp = 100;
                bMx.PartyHyper(0, 0);
                if (bMx.IsMemberValiant(0) || !bMx.IsMemberHyper(0))
                    throw new InvalidOperationException("PartyHyper must clear Valiant (0x0020EC28).");
                mZ.Fp = 100;
                bMx.PartyAttachmentArcana(0, 0, Wild3Element.Ice);
                mZ.Fp = 100;
                bMx.PartyHyper(0, 0);
                if (bMx.GetAttachedElement(0) != Wild3Element.None || !bMx.IsMemberHyper(0))
                    throw new InvalidOperationException("PartyHyper must clear Element Attachment (0x0020EC18).");
            }

            // Retail SCUS_972.03 Wave 4: AddFP Force Level Up 25/50/75/100 #42 Restoration + #41 Regeneration & Sleep FP block (0x001FD920..0x001FE078),
            // Stolen Item / Stolen Gella recovery on thief defeat (0x001FF834..0x001FF968), & 0x26F2 (_inspired) MAG 2.0x parity (0x00213BC4).
            {
                // 1. Sleep blocks taking Guard (0x00154650); crossing 25 FP triggers #42 Restoration + #41 Regeneration (0x001FDD04..0x001FE078).
                var wFp = new Wild3World(64);
                var mFp = new Wild3PartyMember("Gallows", 10, 1000, 50, 50, 20, 6)
                    { Hp = 500, Status = Wild3Status.Sleep, RestorationRank = 1, RegenerationRank = 2 };
                wFp.Party.Add(mFp);
                var eFp = new Wild3Enemy("DummyFp", 5000, 10, 5, 0, 0);
                var bFp = new Wild3Battle(1, wFp, [eFp], randomSeed: 77);
                mFp.Fp = 20;
                mFp.ForceChargeRank = 1;
                bFp.PartyGuard(0); // blocked while asleep (incapacitated to act)
                if (mFp.Fp != 20)
                    throw new InvalidOperationException($"Sleep must block Guard action: fp={mFp.Fp}.");
                mFp.Status = Wild3Status.Poison | Wild3Status.Disease;
                bFp.PartyGuard(0); // 20 -> 45 FP (+25 Force Charge) crosses 25 FP Force Level Up -> Restoration cures Poison+Disease, Regeneration heals +200 HP!
                if (mFp.Fp != 45 || mFp.Status != Wild3Status.None || mFp.Hp != 700
                    || !bFp.GetTriggeredPersonalSkills(0).Contains(42) || !bFp.GetTriggeredPersonalSkills(0).Contains(41))
                    throw new InvalidOperationException($"Crossing 25 FP must trigger #42 Restoration & #41 Regeneration: fp={mFp.Fp} st={mFp.Status} hp={mFp.Hp}.");

                // 2. Stolen item & stolen Gella are recovered when defeating the thief enemy (0x001FF834..0x001FF968).
                var wThief = new Wild3World(64) { Gella = 1000 };
                wThief.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 300, 20, 6));
                for (int si = 0; si <= 20; si++) if (si is not (13 or 16)) wThief.SetItemCount(si, 2);
                var tActs = new Wild3ActionRecord[700];
                tActs[345] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x04, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Steal Item (no flee)
                tActs[496] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x08, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Steal Gella (no flee)
                var eThief = new Wild3Enemy("Bandit", 100, 10, 0, 50, 20, aim: 200);
                var bThief = new Wild3Battle(1, wThief, [eThief], randomSeed: 88, actions: tActs);
                bThief.ExecuteEnemyAction(0, 0, 345); // steals 1 consumable (0..20 \ {13, 16}) -> 1 left
                int thiefItem = bThief.LastEnemyStolenItemId;
                bThief.ExecuteEnemyAction(0, 0, 496); // steals 100 Gella -> 900 left
                if (thiefItem is < 0 or > 20 or 13 or 16 || wThief.GetItemCount(thiefItem) != 1 || wThief.Gella != 900)
                    throw new InvalidOperationException($"Bandit steal setup mismatch: item={thiefItem} count={wThief.GetItemCount(Math.Max(0, thiefItem))} gella={wThief.Gella}.");
                bThief.PartyAttack(0, 0); // defeats Bandit -> returns stolen item & +100 Gella (+50 reward = 1050)
                if (bThief.Outcome != Wild3BattleOutcome.Victory || wThief.GetItemCount(thiefItem) != 2
                    || !bThief.DroppedItems.Contains(thiefItem) || wThief.Gella != 1050)
                    throw new InvalidOperationException($"Defeating thief must return stolen item & Gella (0x001FF834..0x001FF968): item={thiefItem} count={wThief.GetItemCount(thiefItem)}, gella={wThief.Gella}.");

                // 3. Lombardia #115 Mighty Might (_inspired = 0x26F2) doubles MAG damage (2.0x) on Elemental Gems & Arcana (0x00213BC4).
                var wMag2 = new Wild3World(64);
                var mMag2 = new Wild3PartyMember("Virginia", 20, 1000, 50, 80, 20, 6) { Magic = 100 };
                wMag2.Party.Add(mMag2);
                wMag2.SetItemCount(100, 2); // Fire Gem x2
                var bMag2 = new Wild3Battle(1, wMag2, [new Wild3Enemy("Target", 50000, 10, 0, 0, 0, magicDefense: 10)], randomSeed: 55);
                mMag2.Fp = 0;
                int gemBase = bMag2.PartyUseElementalGem(0, 100, 0);
                mMag2.Fp = 20;
                bMag2.PartyInspireArcana(0, 0, 20);
                int gemInspired = bMag2.PartyUseElementalGem(0, 100, 0);
                if (gemInspired != gemBase)
                    throw new InvalidOperationException($"Elemental Gem (kind=4, 0x00213BBC) must bypass 0x26F2 Mighty Might: base={gemBase}, inspired={gemInspired}.");
            }

            // Wave 5 retail parity (SCUS_972.03 0x00205550..0x002058D8, 0x001FD710, 0x002133A8..0x00213454, 0x00213B88):
            // Non-stacking lethal EOR Poison/Contaminated Crust/Burning Afro hazards, multi-turn non-consumed Hyper, and exact Permanence decay.
            {
                // 1. Poison (20%) + Zone 11 Contaminated Crust (10%) do NOT stack in ExecuteQueuedRound (single MaxHP/5+1 = 201 tick, NOT 302).
                var wH = new Wild3World(64);
                var mH = new Wild3PartyMember("Virginia", 20, 1000, 30, 20, 30, 6) { Hp = 1000, Fp = 50, Status = Wild3Status.Poison };
                wH.Party.Add(mH);
                var hActs = new Wild3ActionRecord[460];
                hActs[452] = new Wild3ActionRecord(0, 0, 0, 0, 0, 0, 0, 0, 0, ZoneId: 11);
                var bH = new Wild3Battle(0, wH, [new Wild3Enemy("Slime", 5000, 1, 10, 1, 10) { Asleep = true }], randomSeed: 501, actions: hActs);
                bH.ExecuteEnemyAction(0, 0, 452);
                bH.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard, 0)]);
                if (mH.Hp != 799)
                    throw new InvalidOperationException($"Poison + ContaminatedCrust must take single 20% Poison tick (201 -> 799 HP), got HP={mH.Hp}.");

                // 2. Lethal EOR Poison triggers KO -> FP=0 + Mode 3 Luck penalty (0x001FD710 -> 0x001FE910 -> 0x001FF214), and #29 Resurrection saves on rank 4.
                var wKoP = new Wild3World(64);
                var mKoP = new Wild3PartyMember("Jet", 20, 1000, 30, 20, 30, 6) { Hp = 50, Fp = 80, Luck = Wild3Luck.Best, Status = Wild3Status.Poison };
                wKoP.Party.Add(mKoP);
                var bKoP = new Wild3Battle(0, wKoP, [new Wild3Enemy("Slime", 5000, 1, 10, 1, 10)], randomSeed: 502);
                int pDmg = bKoP.ApplyEndOfTurnStatus(0);
                if (pDmg != 50 || mKoP.Hp != 0 || mKoP.Fp != 0 || !mKoP.Status.HasFlag(Wild3Status.Fallen) || bKoP.Outcome != Wild3BattleOutcome.Defeat)
                    throw new InvalidOperationException($"Lethal Poison must KO + zero FP + Defeat: dmg={pDmg}, hp={mKoP.Hp}, fp={mKoP.Fp}, outcome={bKoP.Outcome}.");

                bool poisonedResSaved = false;
                for (int seed = 1; seed <= 40 && !poisonedResSaved; seed++)
                {
                    var wResP = new Wild3World(64);
                    var mResP = new Wild3PartyMember("Clive", 20, 1000, 30, 20, 30, 6) { Hp = 50, Luck = Wild3Luck.Best, Status = Wild3Status.Poison, ResurrectionRank = 4 };
                    wResP.Party.Add(mResP);
                    wResP.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 30, 20, 30, 6) { Hp = 1000 });
                    var bResP = new Wild3Battle(0, wResP, [new Wild3Enemy("Slime", 5000, 1, 10, 1, 10)], randomSeed: seed);
                    mResP.Fp = 80;
                    bResP.ApplyEndOfTurnStatus(0);
                    if (bResP.LastAttackResurrected && mResP.Hp == 800 && mResP.Fp == 0 && mResP.Status == Wild3Status.None)
                        poisonedResSaved = true;
                }
                if (!poisonedResSaved)
                    throw new InvalidOperationException("#29 Resurrection never saved Drifter from lethal EOR Poison across 40 seeds.");

                // 3. Burning Afro (0x271B, 0x002133A8..0x00213454): Fire ignites Monster IDs 369..372 (Afro/Todd/Cat(?)/Shady) for 5% EOR burn (non-stacking with 20% Poison).
                var wAfro = new Wild3World(64);
                var mAfro = new Wild3PartyMember("Gallows", 20, 1000, 40, 20, 30, 6) { Fp = 100 };
                wAfro.Party.Add(mAfro);
                var afro = new Wild3Enemy("Afro", 1000, 10, 10, 10, 10, monsterId: 369);
                var nonAfro = new Wild3Enemy("Slime", 1000, 10, 10, 10, 10, monsterId: 10);
                var bAfro = new Wild3Battle(0, wAfro, [afro, nonAfro], randomSeed: 504);
                bAfro.PartyArcana(0, 0, fpCost: 0, element: Wild3Element.Ice);
                if (bAfro.IsEnemyBurningAfro(0))
                    throw new InvalidOperationException("Non-Fire attack must NOT ignite Burning Afro (0x271B).");
                bAfro.PartyArcana(0, 1, fpCost: 0, element: Wild3Element.Fire);
                if (bAfro.IsEnemyBurningAfro(1))
                    throw new InvalidOperationException("Fire attack must NOT ignite Burning Afro on MonsterId outside 369..372.");
                bAfro.PartyArcana(0, 0, fpCost: 0, element: Wild3Element.Fire);
                if (!bAfro.IsEnemyBurningAfro(0))
                    throw new InvalidOperationException("Fire attack must ignite Burning Afro (0x271B) on MonsterId 369.");
                afro.Hp = 1000;
                int burnTick = bAfro.ApplyEnemyEndOfTurnStatus(0);
                if (burnTick != 51 || afro.Hp != 949)
                    throw new InvalidOperationException($"Burning Afro (0x2055DC) must tick MaxHP/20+1 = 51, got tick={burnTick}, hp={afro.Hp}.");
                afro.Status |= Wild3Status.Poison;
                int poisonOverBurn = bAfro.ApplyEnemyEndOfTurnStatus(0);
                if (poisonOverBurn != 201 || afro.Hp != 748)
                    throw new InvalidOperationException($"Enemy Poison (20%) must overwrite Burning Afro (5%) without stacking: tick={poisonOverBurn}, hp={afro.Hp}.");

                // 4. Multi-turn Hyper (0x26F0) persists across attacks and expires via ExecuteQueuedRound TickBuffDurations; Permanence freezes standard buffs while still clearing Replay (0x0b) & ticking 0x0c/0x0d.
                var wBuf = new Wild3World(64);
                var mBuf = new Wild3PartyMember("Clive", 20, 1000, 80, 20, 40, 6) { Drifter = 2, Aim = 100, Fp = 100, Luck = Wild3Luck.Normal };
                var mBufAlly = new Wild3PartyMember("Jet", 20, 1000, 80, 20, 40, 6) { Drifter = 1, Aim = 100, Fp = 100, Luck = Wild3Luck.Normal };
                wBuf.Party.Add(mBuf);
                wBuf.Party.Add(mBufAlly);
                var bBuf = new Wild3Battle(0, wBuf, [new Wild3Enemy("Dummy", 20000, 1, 0, 1, 0) { Asleep = true }], randomSeed: 505);
                bBuf.PartyHyper(0, 0, 0);
                int hTurns = bBuf.GetHyperTurns(0);
                if (hTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Hyper initial duration must be 3..6 turns, got {hTurns}.");
                bBuf.PartyAttack(0, 0);
                bBuf.PartyAttack(0, 0);
                if (!bBuf.IsMemberHyper(0) || bBuf.GetHyperTurns(0) != hTurns)
                    throw new InvalidOperationException($"Physical attacks must NOT consume Hyper: active={bBuf.IsMemberHyper(0)}, turns={bBuf.GetHyperTurns(0)}.");
                // ExecuteQueuedRound ticks Hyper down by 1 per round until expiration
                bBuf.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard, 0)]);
                if (bBuf.GetHyperTurns(0) != hTurns - 1)
                    throw new InvalidOperationException($"ExecuteQueuedRound must decrement Hyper turns by 1: expected {hTurns - 1}, got {bBuf.GetHyperTurns(0)}.");
                // Cast Permanence + Inspired + Replay + ElementAbsorbCounter: Permanence freezes Hyper & Inspired, but STILL clears Replay (0x0b) and decrements ElementAbsorb (0x0d).
                mBuf.Fp = 100;
                bBuf.PartyInspireArcana(0, 0, 0);
                mBufAlly.Fp = 100;
                bBuf.ExecuteArcanaSpell(1, new Wild3ArcanaSpell(Wild3ArcanaKind.Replay, "Replay", 0, Wild3Element.None, true), 0, allyIndex: 0);
                bBuf.RecordElementalAbsorbCounter(0);
                bBuf.PartyPermanenceArcana(0, 0, 0);
                int hFrozen = bBuf.GetHyperTurns(0);
                int iFrozen = bBuf.GetInspiredTurns(0);
                int absBeforeP = bBuf.GetElementAbsorbBoostTurns(0);
                bBuf.TickBuffDurations(0);
                if (bBuf.GetHyperTurns(0) != hFrozen || bBuf.GetInspiredTurns(0) != iFrozen)
                    throw new InvalidOperationException($"Permanence must freeze Hyper ({bBuf.GetHyperTurns(0)}/{hFrozen}) and Inspired ({bBuf.GetInspiredTurns(0)}/{iFrozen}).");
                if (bBuf.IsReplaying(0))
                    throw new InvalidOperationException("TickBuffDurations (0x00205890) must unconditionally clear Replay (0x0b) even under Permanence.");
                if (bBuf.GetElementAbsorbBoostTurns(0) != absBeforeP - 1)
                    throw new InvalidOperationException($"TickBuffDurations (0x002058B8) must decrement ElementAbsorb (0x0d) even under Permanence: {bBuf.GetElementAbsorbBoostTurns(0)} vs {absBeforeP - 1}.");
            }

            // Wave 6 retail parity (SCUS_972.03 0x00225B90..0x002261E4, 0x0020EF60, 0x0021128C, Act#165, 0x00234A70):
            // Single-target Ambrosia (Camp & Battle) vs Mystic party-wide, KO-only Nectar, flat Camp berries, effective-Luck Tiny Flower, cross-side enemy heal items, and post-battle VIT recovery.
            {
                // 1. Single-target Ambrosia in Camp & Battle (Act#165 TargetScope=0) vs Mystic party-wide Ambrosia
                var wAmb = new Wild3World(64);
                var a0 = new Wild3PartyMember("Virginia", 20, 1000, 40, 20, 30, 6) { Hp = 100, Vit = 20, Status = Wild3Status.Poison };
                var a1 = new Wild3PartyMember("Jet", 20, 1000, 40, 20, 30, 6) { Hp = 100, Vit = 20, Status = Wild3Status.Disease };
                wAmb.Party.Add(a0);
                wAmb.Party.Add(a1);
                wAmb.SetItemCount(Wild3ItemIds.Ambrosia, 3);
                if (!wAmb.UseItemOutOfBattle(Wild3ItemIds.Ambrosia, 0, out _) || a0.Hp != 1000 || a0.Status != Wild3Status.None || a0.Vit != 20 || a1.Hp != 100 || a1.Status != Wild3Status.Disease)
                    throw new InvalidOperationException($"Camp Ambrosia (0x0022605C) must heal/cure ONLY target 0 without touching VIT or ally 1: a0=({a0.Hp},{a0.Vit},{a0.Status}), a1=({a1.Hp},{a1.Status}).");

                a0.Hp = 100; a0.Status = Wild3Status.Poison;
                a1.Hp = 0; a1.Status = Wild3Status.Fallen;
                var bAmb = new Wild3Battle(0, wAmb, [new Wild3Enemy("Dummy", 5000, 1, 10, 1, 10)], randomSeed: 601);
                int ambSingle = bAmb.PartyUseItem(Wild3ItemIds.Ambrosia, 1);
                if (ambSingle != 1000 || a1.Hp != 1000 || a1.Status != Wild3Status.None || a0.Hp != 100 || !a0.Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException($"Battle PartyUseItem(Ambrosia, 1) (Act#165 TargetScope=0) must restore ONLY ally 1: single={ambSingle}, a0={a0.Hp}/{a0.Status}, a1={a1.Hp}/{a1.Status}.");
                a1.Hp = 200; a0.Fp = 100;
                int ambMystic = bAmb.PartyMystic(0, Wild3ItemIds.Ambrosia, 25);
                if (ambMystic <= 0 || a0.Hp != 1000 || a0.Status != Wild3Status.None || a1.Hp != 1000)
                    throw new InvalidOperationException($"PartyMystic(Ambrosia) must widen full restore to entire party: m={ambMystic}, a0={a0.Hp}, a1={a1.Hp}.");

                // 2. KO-only Nectar (0x00225F20 Camp & 0x0020EF60 Battle): never heals HP or cures status, only clears KoCount > 0
                if (Wild3Battle.RetailBerryHeal(Wild3ItemIds.Nectar, 4) != 0)
                    throw new InvalidOperationException("RetailBerryHeal(Nectar) must be 0.");
                a0.Hp = 200; a0.Status = Wild3Status.Disease; a0.KoCount = 0;
                wAmb.SetItemCount(Wild3ItemIds.Nectar, 2);
                if (bAmb.PartyUseItem(Wild3ItemIds.Nectar, 0) != 0 || wAmb.GetItemCount(Wild3ItemIds.Nectar) != 2)
                    throw new InvalidOperationException("Battle Nectar must do nothing when KoCount == 0.");
                a0.KoCount = 2;
                if (bAmb.PartyUseItem(Wild3ItemIds.Nectar, 0) != 1 || a0.KoCount != 0 || a0.Hp != 200 || !a0.Status.HasFlag(Wild3Status.Disease))
                    throw new InvalidOperationException($"Battle Nectar (0x0020EF60) must clear KoCount only without healing HP or curing Disease: ko={a0.KoCount}, hp={a0.Hp}, st={a0.Status}.");

                // 3. Camp Tiny Flower (0x00226174..0x002261E4): respects effective Luck (baseLuck + PS#54 LuckUp) < Best
                var wTf = new Wild3World(64);
                var mTf = new Wild3PartyMember("Clive", 20, 1000, 40, 20, 30, 6) { Luck = Wild3Luck.Good, LuckBoostRank = 1 }; // effective Luck = Best (4)
                wTf.Party.Add(mTf);
                wTf.SetItemCount(Wild3ItemIds.TinyFlower, 1);
                if (wTf.UseTinyFlower(0) || wTf.GetItemCount(Wild3ItemIds.TinyFlower) != 1)
                    throw new InvalidOperationException("Camp Tiny Flower (0x002261A0) must reject when effective Luck (base + PS#54) is already Best.");
                mTf.LuckBoostRank = 0;
                if (!wTf.UseTinyFlower(0) || mTf.Luck != Wild3Luck.Best || wTf.GetItemCount(Wild3ItemIds.TinyFlower) != 0)
                    throw new InvalidOperationException("Camp Tiny Flower must raise base Luck from Good to Best when effective Luck < 4.");

                // 4. Cross-side PartyUseHealItemOnEnemy uses retail Berry/ReviveFruit amounts (300/1000/3000 + GreenThumb, 25% MaxHP ReviveFruit)
                var wUnd = new Wild3World(64);
                var mUnd = new Wild3PartyMember("Gallows", 20, 1000, 40, 20, 30, 6) { GreenThumbRank = 2 }; // +50%
                wUnd.Party.Add(mUnd);
                wUnd.SetItemCount(Wild3ItemIds.HealBerry, 1);
                wUnd.SetItemCount(Wild3ItemIds.PotionBerry, 1);
                var eUnd = new Wild3Enemy("Skeleton", 5000, 10, 10, 10, 10) { UndeadRate = 100 };
                var bUnd = new Wild3Battle(0, wUnd, [eUnd], randomSeed: 602);
                int hbUnd = bUnd.PartyUseHealItemOnEnemy(0, Wild3ItemIds.HealBerry, 0);
                int pbUnd = bUnd.PartyUseHealItemOnEnemy(0, Wild3ItemIds.PotionBerry, 0);
                if (hbUnd != -450 || pbUnd != -1500 || eUnd.Hp != 3050)
                    throw new InvalidOperationException($"Cross-side Undead berry damage must match retail 300/1000 + GreenThumb (+50% = -450/-1500), got {hbUnd}/{pbUnd}, hp={eUnd.Hp}.");

                // 5. Post-battle VIT recovery (0x00234A70..0x00234BC0): ClearMind must NOT fabricate +rank*5 VIT gain on victory
                var wVit = new Wild3World(64);
                var mVit = new Wild3PartyMember("Jet", 20, 1000, 100, 20, 30, 6) { Hp = 1000, Vit = 50, ClearMindRank = 4 };
                wVit.Party.Add(mVit);
                var bVit = new Wild3Battle(0, wVit, [new Wild3Enemy("Rat", 1, 1, 0, 1, 1)], randomSeed: 603);
                bVit.PartyAttack(0, 0);
                if (bVit.Outcome != Wild3BattleOutcome.Victory || mVit.Vit != 50)
                    throw new InvalidOperationException($"Post-battle VIT (0x00234A70) must NOT fabricate ClearMind VIT refill: vit={mVit.Vit}.");
            }

            // Wave 7 retail parity (SCUS_972.03 0x00213A54..0x00213E08, 0x0020D310..0x0020D378, 0x0015C92C):
            // Post-crit additive physical damage stacking (Valiant never doubled by Crit/LockOn, Hyper+ElementAbsorb=3x additive,
            // #37 SOS Power on post-DEF damage), additive magic MightyMight+SOS Power (3x not 4x), and physical isMagic=false on elemental-attached Gatling/Replay/PierceShot/ScatterShot.
            {
                // 1. Valiant (0x26FE) is NEVER doubled by Lock On Critical Hit (0x00213A60 -> 0x00213D70)
                var wLv0 = new Wild3World(64);
                var mLv0 = new Wild3PartyMember("Clive", 20, 1000, 0, 50, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Hp = 200 };
                wLv0.Party.Add(mLv0);
                var bLv0 = new Wild3Battle(0, wLv0, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 701);
                mLv0.Fp = 100;
                int lockBase = bLv0.PartyLockOn(0, 0, 25);

                var wLv1 = new Wild3World(64);
                var mLv1 = new Wild3PartyMember("Clive", 20, 1000, 0, 50, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Hp = 200 };
                wLv1.Party.Add(mLv1);
                var bLv1 = new Wild3Battle(0, wLv1, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 701);
                mLv1.Fp = 100;
                bLv1.PartyValiantBuffArcana(0, 0, 0);
                int lockVal = bLv1.PartyLockOn(0, 0, 25);
                if (lockVal != lockBase + 800)
                    throw new InvalidOperationException($"Lock On Crit must NOT double Valiant missing HP (+800, 0x00213D70): base={lockBase}, valiant={lockVal}.");

                // 2. Hyper (+100%) + ElementAbsorb (+100%) stack ADDITIVELY (3x, not 4x, 0x00213B88 + 0x00213C1C)
                var wHa0 = new Wild3World(64);
                var mHa0 = new Wild3PartyMember("Clive", 20, 1000, 0, 60, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst };
                wHa0.Party.Add(mHa0);
                var bHa0 = new Wild3Battle(0, wHa0, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 702);
                mHa0.Fp = 0;
                int haBase = bHa0.PartyAttack(0, 0);

                var wHa1 = new Wild3World(64);
                var mHa1 = new Wild3PartyMember("Clive", 20, 1000, 0, 60, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst };
                wHa1.Party.Add(mHa1);
                var bHa1 = new Wild3Battle(0, wHa1, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 702);
                mHa1.Fp = 0;
                bHa1.PartyHyper(0, 0, 0);
                bHa1.RecordElementalAbsorbCounter(0);
                int haBoosted = bHa1.PartyAttack(0, 0);
                if (haBoosted != haBase * 3)
                    throw new InvalidOperationException($"Hyper (+100%) + ElementAbsorb (+100%) must stack additively to 3x (0x00213B88..0x00213C2C): base={haBase}, boosted={haBoosted}.");

                // 3. #37 SOS Power Boost scales post-DEF damage (+rank*25%), NOT effAtk before DEF subtraction (0x00213CF0)
                var wSosD0 = new Wild3World(64);
                var mSosD0 = new Wild3PartyMember("Clive", 20, 1000, 0, 60, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Hp = 100, Luck = Wild3Luck.Worst };
                wSosD0.Party.Add(mSosD0);
                var bSosD0 = new Wild3Battle(0, wSosD0, [new Wild3Enemy("Tank", 20000, 1, 80, 1, 1)], randomSeed: 703);
                mSosD0.Fp = 0;
                int sosDef0 = bSosD0.PartyAttack(0, 0);

                var wSosD4 = new Wild3World(64);
                var mSosD4 = new Wild3PartyMember("Clive", 20, 1000, 0, 60, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Hp = 100, Luck = Wild3Luck.Worst, SosPowerBoostRank = 4 };
                wSosD4.Party.Add(mSosD4);
                var bSosD4 = new Wild3Battle(0, wSosD4, [new Wild3Enemy("Tank", 20000, 1, 80, 1, 1)], randomSeed: 703);
                mSosD4.Fp = 0;
                int sosDef4 = bSosD4.PartyAttack(0, 0);
                // With effAtk=60, power=2, DEF=80: base = (120-80)=40; post-DEF +100% = 2*base (whereas pre-DEF effAtk*2 would be (240-80)=160 = 4*base!)
                if (sosDef4 != sosDef0 * 2)
                    throw new InvalidOperationException($"#37 SOS Power Boost (0x00213CF0) must scale post-DEF damage (2x at rank 4), NOT pre-DEF ATK (4x): r0={sosDef0}, r4={sosDef4}.");

                // 4. Magic Mighty Might (0x26F2) doubles Arcana (2x) while #37 SOS Power Boost is physical-only in live combat (0x00213C3C)
                var wMagS0 = new Wild3World(64);
                var mMagS0 = new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Hp = 100, Magic = 80 };
                wMagS0.Party.Add(mMagS0);
                var bMagS0 = new Wild3Battle(0, wMagS0, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 20)], randomSeed: 704);
                mMagS0.Fp = 0;
                int magSBase = bMagS0.PartyArcana(0, 0, 0, Wild3Element.Fire);

                var wMagS1 = new Wild3World(64);
                var mMagS1 = new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Hp = 100, Magic = 80, SosPowerBoostRank = 4 };
                wMagS1.Party.Add(mMagS1);
                var bMagS1 = new Wild3Battle(0, wMagS1, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 20)], randomSeed: 704);
                mMagS1.Fp = 0;
                bMagS1.PartyInspireArcana(0, 0, 0);
                int magSBoth = bMagS1.PartyArcana(0, 0, 0, Wild3Element.Fire);
                if (magSBoth != magSBase * 2)
                    throw new InvalidOperationException($"Mighty Might (+100%) on Arcana must deal 2x (0x00213BC4; SOS Power is physical-only at 0x00213C3C): base={magSBase}, both={magSBoth}.");

                // 5. Elemental-attached Gatling / Replay / PierceShot / ScatterShot are PHYSICAL (isMagic: false, wakeSleep: true):
                //    bypass IsMagicImmune, blocked by IsPhysicalImmune, and wake sleeping foes!
                var wPg = new Wild3World(64);
                var mPg = new Wild3PartyMember("Virginia", 20, 1000, 80, 20, 30, maxBullets: 6) { Drifter = 0, Aim = 100 };
                wPg.Party.Add(mPg);
                var magImmFoe = new Wild3Enemy("MagicImmuneFoe", 10000, 1, 10, 1, 1) { TraitFlags = Wild3MonsterTraits.MagicImmune, Asleep = true };
                var physImmFoe = new Wild3Enemy("PhysImmuneFoe", 10000, 1, 10, 1, 1) { TraitFlags = Wild3MonsterTraits.PhysicalImmune };
                var bPg = new Wild3Battle(0, wPg, [magImmFoe, physImmFoe], randomSeed: 705);
                mPg.Fp = 100;
                bPg.PartyAttachmentArcana(0, 0, Wild3Element.Fire, 0);
                int gatOnMagImm = bPg.PartyGatling(0, 0, 0);
                if (gatOnMagImm <= 0 || magImmFoe.Asleep)
                    throw new InvalidOperationException($"Elemental-attached Gatling must be physical (bypass MagicImmune & wake Sleep): dmg={gatOnMagImm}, asleep={magImmFoe.Asleep}.");
                mPg.Bullets = 6; mPg.Fp = 100;
                int gatOnPhysImm = bPg.PartyGatling(0, 1, 0);
                if (gatOnPhysImm != 0)
                    throw new InvalidOperationException($"Elemental-attached Gatling must be nullified by PhysicalImmune: dmg={gatOnPhysImm}.");
                mPg.Bullets = 6; mPg.Fp = 100;
                int pierceOnMagImm = bPg.PartyPierceShot(0, 0, 0);
                if (pierceOnMagImm <= 0)
                    throw new InvalidOperationException($"Elemental-attached PierceShot must bypass MagicImmune: dmg={pierceOnMagImm}.");
            }

            // Retail SCUS_972.03 Wave 8: Glass magic nullification & 100% physical shatter (0x00210074..0x002101A8),
            // Bronze stages 1..4 progressive stat-zeroing (0x00208630..0x002087AC), #52 Life Charge Corpse Ring guard
            // (0x00151860..0x00151888), and +6 FP physical hit gain (0x00214B28).
            {
                // 1. Enemy Glass: magic nullified (0 dmg, no shatter), physical 100% instant shatter even with FallenRate == 0.
                var wGl = new Wild3World(16);
                wGl.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 80, 40, 20, 6) { Magic = 90, Fp = 50 });
                var eGl = new Wild3Enemy("GlassFoe", 4000, 30, 10, 10, 10, eva: 0) { FallenRate = 0, GlassRate = 100 };
                eGl.Status |= Wild3Status.Glass;
                var bGl = new Wild3Battle(0, wGl, [eGl], randomSeed: 5);
                int glArc = bGl.PartyArcana(0, 0, fpCost: 8, element: Wild3Element.Fire);
                if (glArc != 0 || !eGl.Alive || eGl.Hp != 4000 || !eGl.Status.HasFlag(Wild3Status.Glass))
                    throw new InvalidOperationException($"Wave 8: Glass enemy must nullify magic without shattering (dmg={glArc}, hp={eGl.Hp}, status={eGl.Status}).");
                int glPhys = bGl.PartyAttack(0, 0);
                if (glPhys != 4000 || eGl.Alive || eGl.Hp != 0 || eGl.Status.HasFlag(Wild3Status.Glass) || !eGl.Status.HasFlag(Wild3Status.Fallen))
                    throw new InvalidOperationException($"Wave 8: Physical hit must 100% shatter Glass enemy even with FallenRate=0 (dmg={glPhys}, hp={eGl.Hp}, status={eGl.Status}).");

                // 2. Party Glass: magic nullified, physical 100% instant shatter (clearing Guard & Glass, setting Fallen).
                var wPgl = new Wild3World(16);
                wPgl.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 40, 30, 20, 6) { Status = Wild3Status.Glass });
                wPgl.Party.Add(new Wild3PartyMember("Jet", 20, 600, 40, 30, 20, 6));
                var ePgl = new Wild3Enemy("Striker", 2000, 40, 10, 10, 10, magic: 60, aim: 100);
                var bPgl = new Wild3Battle(0, wPgl, [ePgl], randomSeed: 13);
                bPgl.PartyGuard(0);
                int pGlMag = bPgl.EnemyMagicAttack(0, 0);
                if (pGlMag != 0 || wPgl.Party[0].Hp != 600 || !wPgl.Party[0].Status.HasFlag(Wild3Status.Glass))
                    throw new InvalidOperationException($"Wave 8: Party Glass must nullify EnemyMagicAttack (dmg={pGlMag}, hp={wPgl.Party[0].Hp}).");
                int pGlPhys = bPgl.EnemyAttack(0, 0);
                if (pGlPhys != 600 || wPgl.Party[0].Hp != 0 || wPgl.Party[0].Status.HasFlag(Wild3Status.Glass) || !wPgl.Party[0].Status.HasFlag(Wild3Status.Fallen))
                    throw new InvalidOperationException($"Wave 8: Physical EnemyAttack must 100% shatter Glass party member (dmg={pGlPhys}, hp={wPgl.Party[0].Hp}, status={wPgl.Party[0].Status}).");

                // 3. Enemy Bronze stages 1..4 exact retail stat-zeroing (SCUS_972.03 0x00208640..0x002087AC):
                // Stage 1: RFX (+0x26E4)=0, Stage 2: EVA (+0x26E2)=0, Stage 3: ATT (+0x26D8)=0, Stage 4: AIM (+0x26E0)=0.
                var eBr = new Wild3Enemy("BronzeFoe", 1000, 80, 20, 10, 10, reflex: 50, aim: 60, eva: 40);
                eBr.Status |= Wild3Status.Bronze;
                eBr.BronzeStage = 1;
                if (eBr.EffectiveReflex != 0 || eBr.EffectiveEva != 40 || eBr.EffectiveAttack != 80 || eBr.EffectiveAim != 60)
                    throw new InvalidOperationException($"Wave 16: Enemy Bronze stage 1 must zero RFX only: rfx={eBr.EffectiveReflex} eva={eBr.EffectiveEva} atk={eBr.EffectiveAttack} aim={eBr.EffectiveAim}.");
                eBr.BronzeStage = 2;
                if (eBr.EffectiveReflex != 0 || eBr.EffectiveEva != 0 || eBr.EffectiveAttack != 80 || eBr.EffectiveAim != 60)
                    throw new InvalidOperationException($"Wave 16: Enemy Bronze stage 2 must zero RFX+EVA: rfx={eBr.EffectiveReflex} eva={eBr.EffectiveEva} atk={eBr.EffectiveAttack} aim={eBr.EffectiveAim}.");
                eBr.BronzeStage = 3;
                if (eBr.EffectiveReflex != 0 || eBr.EffectiveEva != 0 || eBr.EffectiveAttack != 0 || eBr.EffectiveAim != 60)
                    throw new InvalidOperationException($"Wave 16: Enemy Bronze stage 3 must zero RFX+EVA+ATT: rfx={eBr.EffectiveReflex} eva={eBr.EffectiveEva} atk={eBr.EffectiveAttack} aim={eBr.EffectiveAim}.");
                eBr.BronzeStage = 4;
                if (eBr.EffectiveReflex != 0 || eBr.EffectiveEva != 0 || eBr.EffectiveAttack != 0 || eBr.EffectiveAim != 0)
                    throw new InvalidOperationException($"Wave 16: Enemy Bronze stage 4 must zero RFX+EVA+ATT+AIM: rfx={eBr.EffectiveReflex} eva={eBr.EffectiveEva} atk={eBr.EffectiveAttack} aim={eBr.EffectiveAim}.");

                // 4. Party Bronze stages 1..4 (0x00208640..0x0020875C): Stage 1 RFX=0 (EVA intact), Stage 2 EVA=0, Stage 3 base ATT=0 (bare ArmPower), Stage 4 AIM=0.
                var wPbr = new Wild3World(16);
                wPbr.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 120, 120, 20, 6) { ArmPower = 20, Eva = 999, Aim = 100, Rfx = 80 });
                var eBrTgt = new Wild3Enemy("Target", 5000, 20, 10, 10, 10, reflex: 10, aim: 10, eva: 50);
                var bPbr = new Wild3Battle(0, wPbr, [eBrTgt], randomSeed: 7);
                bPbr.EnemyInflictStatus(0, 0, Wild3Status.Bronze); // stage 1: RFX=0, EVA still 999
                Wild3TurnActor vaOrder = bPbr.GetTurnOrder().First(a => a.IsParty && a.Index == 0);
                if (vaOrder.Reflex != 0)
                    throw new InvalidOperationException($"Wave 16: Party Bronze stage 1 must zero turn-order RFX (got {vaOrder.Reflex}).");
                int st1Hit = bPbr.EnemyAttack(0, 0);
                if (!bPbr.LastAttackEvaded || st1Hit != 0)
                    throw new InvalidOperationException($"Wave 16: Party Bronze stage 1 keeps 999 EVA intact (evaded={bPbr.LastAttackEvaded}, dmg={st1Hit}).");
                bPbr.TickEndOfRoundStatusDurations(); // stage 2: EVA=0
                int st2Hit = bPbr.EnemyAttack(0, 0);
                if (bPbr.LastAttackEvaded || st2Hit <= 0)
                    throw new InvalidOperationException($"Wave 16: Party Bronze stage 2 must zero EVA so 999 EVA cannot evade (evaded={bPbr.LastAttackEvaded}, dmg={st2Hit}).");
                bPbr.TickEndOfRoundStatusDurations(); // stage 3: base ATT=0, ATT=ArmPower (20 vs 120)
                bPbr.TickEndOfRoundStatusDurations(); // stage 4: AIM=0
                int st4Shot = bPbr.PartyAttack(0, 0);
                if (!bPbr.LastAttackEvaded || st4Shot != 0)
                    throw new InvalidOperationException($"Wave 16: Party Bronze stage 4 must zero AIM so shot misses EVA>0 foe (evaded={bPbr.LastAttackEvaded}, dmg={st4Shot}).");
                var eUnarmed = new Wild3Enemy("UnarmedCheck", 5000, 10, 10, 10, 10, eva: 0);
                var wUn = new Wild3World(16);
                wUn.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 120, 120, 20, 6) { ArmPower = 20, Aim = 100, Rfx = 80 });
                var bUn = new Wild3Battle(0, wUn, [eUnarmed], randomSeed: 21);
                int armedDmg = bUn.PartyAttack(0, 0);
                bUn.EnemyInflictStatus(0, 0, Wild3Status.Bronze); // stage 1
                bUn.TickEndOfRoundStatusDurations(); // stage 2
                bUn.TickEndOfRoundStatusDurations(); // stage 3 (base ATT=0 -> bare ArmPower 20 instead of 120)
                int br3Dmg = bUn.PartyAttack(0, 0);
                if (br3Dmg >= armedDmg / 2)
                    throw new InvalidOperationException($"Wave 16: Party Bronze stage 3 must strip base ATT leaving bare ArmPower (full={armedDmg}, br3={br3Dmg}).");

                // 5. #52 Life Charge Corpse Ring (#146) zero-heal guard (0x00151860..0x00151888) & +6 FP physical hit gain (0x00214B28).
                var wLc = new Wild3World(16);
                wLc.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 80, 20, 20, 6) { Hp = 1, Fp = 0, LifeChargeRank = 4 });
                wLc.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                var bLc = new Wild3Battle(0, wLc, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10, eva: 0)], randomSeed: 3);
                bLc.PartyGuard(0);
                if (wLc.Party[0].Hp != 1 || !bLc.GetTriggeredPersonalSkills(0).Contains(52))
                    throw new InvalidOperationException($"Wave 8: #52 Life Charge with Corpse Ring must activate #52 and heal 0 HP (hp={wLc.Party[0].Hp}).");
                var wFp6 = new Wild3World(16);
                wFp6.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 80, 20, 20, 6) { Fp = 0 });
                var bFp6 = new Wild3Battle(0, wFp6, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10, eva: 0)], randomSeed: 3);
                wFp6.Party[0].Fp = 0;
                int hit6 = bFp6.PartyAttack(0, 0);
                if (hit6 <= 0 || wFp6.Party[0].Fp != 6)
                    throw new InvalidOperationException($"Wave 8: Physical ARM hit must grant retail +6 FP (0x214B28), got dmg={hit6}, fp={wFp6.Party[0].Fp}.");
            }

            // Retail SCUS_972.03 Wave 9: Attacker FP% additive damage scaling (0x00213A7C..0x00213B74),
            // #61 Magnarize FP-based power excluding +FP% double-dip (0x00210824 & 0x00213AB0),
            // and Glass / Full Bronze (stage 5) immediately zeroing party FP (0x00218EF8..0x00218F90).
            {
                // 1. RetailAdditiveDamageBonus: +FP% stacks additively with Hyper (100 FP + Hyper = 3x, not 4x).
                if (Wild3Battle.RetailAdditiveDamageBonus(100, isHyper: true, attackerFp: 100) != 300)
                    throw new InvalidOperationException("Wave 9: RetailAdditiveDamageBonus(100, Hyper, 100 FP) must equal 300.");

                // 2. Physical PartyAttack +FP% scaling (0 FP vs 100 FP = 2x, 100 FP + Hyper = 3x additive).
                var wFpA0 = new Wild3World(16);
                wFpA0.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var bFpA0 = new Wild3Battle(0, wFpA0, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1, eva: 0)], randomSeed: 901);
                wFpA0.Party[0].Fp = 0;
                int p0 = bFpA0.PartyAttack(0, 0);

                var wFpA1 = new Wild3World(16);
                wFpA1.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var bFpA1 = new Wild3Battle(0, wFpA1, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1, eva: 0)], randomSeed: 901);
                wFpA1.Party[0].Fp = 100;
                int p100 = bFpA1.PartyAttack(0, 0);

                var wFpA2 = new Wild3World(16);
                wFpA2.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var bFpA2 = new Wild3Battle(0, wFpA2, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1, eva: 0)], randomSeed: 901);
                wFpA2.Party[0].Fp = 100;
                bFpA2.PartyHyper(0, 0, 0);
                int p100Hy = bFpA2.PartyAttack(0, 0);
                if (p100 != p0 * 2 || p100Hy != p0 * 3)
                    throw new InvalidOperationException($"Wave 9: Physical +FP% additive scaling mismatch: p0={p0}, p100={p100}, p100+Hyper={p100Hy}.");

                // 3. Magic PartyArcana: 100 FP + Mighty Might + SOS Power rank 4 stack additively to 4x (not 8x).
                var wFpM0 = new Wild3World(16);
                wFpM0.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Hp = 100, Magic = 80 });
                var bFpM0 = new Wild3Battle(0, wFpM0, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 20)], randomSeed: 902);
                wFpM0.Party[0].Fp = 0;
                int m0 = bFpM0.PartyArcana(0, 0, 0, Wild3Element.Fire);

                var wFpM1 = new Wild3World(16);
                wFpM1.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Hp = 100, Magic = 80, SosPowerBoostRank = 4 });
                var bFpM1 = new Wild3Battle(0, wFpM1, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 20)], randomSeed: 902);
                wFpM1.Party[0].Fp = 100;
                bFpM1.PartyInspireArcana(0, 0, 0);
                int mAll = bFpM1.PartyArcana(0, 0, 0, Wild3Element.Fire);
                if (mAll != m0 * 3)
                    throw new InvalidOperationException($"Wave 17: Magic 100 FP (+100%) + Mighty Might (+100%) stack additively to 3x (SOS Power is physical-only at 0x00213C3C): m0={m0}, mAll={mAll}.");

                // 4. #61 Magnarize uses caster current FP (0x210824), NOT Level, and skips +FP% double-dip (0x213AB0).
                var wMgLow = new Wild3World(16);
                wMgLow.Party.Add(new Wild3PartyMember("Gallows", 5, 1000, 0, 20, 20) { Magic = 80 });
                var bMgLow = new Wild3Battle(0, wMgLow, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 0)], randomSeed: 903);
                wMgLow.Party[0].Fp = 32; // Force Level 1 -> Power = 1 + 2 = 3
                int mgFp32 = bMgLow.PartyMagnarizeArcana(0, 0, 32);

                var wMgHi = new Wild3World(16);
                wMgHi.Party.Add(new Wild3PartyMember("Gallows", 5, 1000, 0, 20, 20) { Magic = 80 });
                var bMgHi = new Wild3Battle(0, wMgHi, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 0)], randomSeed: 903);
                wMgHi.Party[0].Fp = 100; // Force Level 4 -> Power = 4 + 2 = 6 (exact 2x of Power 3 with MGR=0, no +FP% double-dip!)
                int mgFp100 = bMgHi.PartyMagnarizeArcana(0, 0, 32);

                var wMgLv99 = new Wild3World(16);
                wMgLv99.Party.Add(new Wild3PartyMember("Gallows", 99, 1000, 0, 20, 20) { Magic = 80 });
                var bMgLv99 = new Wild3Battle(0, wMgLv99, [new Wild3Enemy("Dummy", 20000, 1, 10, 1, 1, magicDefense: 0)], randomSeed: 903);
                wMgLv99.Party[0].Fp = 32; // Same FP=32, Lv 99 must deal identical damage to Lv 5!
                int mgLv99Fp32 = bMgLv99.PartyMagnarizeArcana(0, 0, 32);
                if (mgFp32 <= 0 || mgFp100 != mgFp32 * 2 || mgLv99Fp32 != mgFp32)
                    throw new InvalidOperationException($"Wave 9: #61 Magnarize must scale by caster FP (not Level) without +FP% double-dip: fp32_lv5={mgFp32}, fp100_lv5={mgFp100}, fp32_lv99={mgLv99Fp32}.");

                // 5. Glass (0x218F8C) and Full Bronze stage 5 (0x218F44) immediately zero party FP.
                var wZfp = new Wild3World(16);
                wZfp.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 40, 20, 20, 6));
                wZfp.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 40, 20, 20, 6));
                var bZfp = new Wild3Battle(0, wZfp, [new Wild3Enemy("Caster", 5000, 10, 10, 10, 10)], randomSeed: 904);
                wZfp.Party[0].Fp = 80;
                wZfp.Party[1].Fp = 80;
                bZfp.EnemyInflictStatus(0, 0, Wild3Status.Glass);
                if (wZfp.Party[0].Fp != 0)
                    throw new InvalidOperationException($"Wave 9: Glass infliction must immediately zero party FP (0x218F8C), got {wZfp.Party[0].Fp}.");
                bZfp.EnemyInflictStatus(0, 1, Wild3Status.Bronze); // stage 1
                if (wZfp.Party[1].Fp != 80)
                    throw new InvalidOperationException($"Wave 9: Bronze stage 1 must preserve FP, got {wZfp.Party[1].Fp}.");
                for (int t = 0; t < 3; t++) bZfp.TickEndOfRoundStatusDurations(); // stages 2, 3, 4
                if (wZfp.Party[1].Fp != 80)
                    throw new InvalidOperationException($"Wave 9: Bronze stage 4 must preserve FP, got {wZfp.Party[1].Fp}.");
                bZfp.TickEndOfRoundStatusDurations(); // stage 5 -> FP = 0!
                if (wZfp.Party[1].Fp != 0 || !bZfp.IsPartyFullyBronzed(1))
                    throw new InvalidOperationException($"Wave 9: Bronze stage 5 transition must zero party FP (0x218F44), got fp={wZfp.Party[1].Fp}.");
            }

            // Retail SCUS_972.03 Wave 10:
            // - Lock On (0x40) suppresses random Critical Hit (0x001496C4) and adds +100% additively (0x00213DA4)
            // - Accelerator (0x3E) ignores target DEF (0x00212578..0x00212734), skips +6 FP on hit (0x00214AFC), & drives 3/32 Shoot Instant-KO (0x00213FB8)
            // - True Critical Hit (0x28E0) guarantees all ARM pellets hit (0x002045C0) & is suppressed in Sandcraft/Lombardia (0x001496E4)
            // - Guard (0x2798) lasts the full round across multiple enemy hits & clears at EOR (0x002054C0)
            // - Sandcraft crew Guard (0x005BE696, 0x002157A8, 0x00216328) stacks -25% per crew member (4 crew = 0 damage)
            // - Party KO in EnemyAttack clears all temporary buffs & Bronze tracking cleanly
            {
                // 1. Lock On additive +100% (3x base, 4x with Hyper) and no Critical Hit / #22 trigger (0x1496C4 & 0x213DA4)
                var wLo10 = new Wild3World(16);
                var mLo10 = new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, CritLevel = 48, Luck = Wild3Luck.Best };
                mLo10.PsPoints = 4;
                wLo10.Party.Add(mLo10);
                wLo10.LearnPersonalSkill(0, Wild3PersonalSkill.CriticalHit);
                wLo10.LearnPersonalSkill(0, Wild3PersonalSkill.CriticalHit);
                var bLo10Base = new Wild3Battle(0, wLo10, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 1001);
                mLo10.Fp = 0; mLo10.CritLevel = 0; mLo10.Luck = Wild3Luck.Worst;
                int shoot0 = bLo10Base.PartyAttack(0, 0); // 1x baseDmg

                var wLo10A = new Wild3World(16);
                var mLo10A = new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, CritLevel = 48, Luck = Wild3Luck.Best };
                mLo10A.PsPoints = 4;
                wLo10A.Party.Add(mLo10A);
                wLo10A.LearnPersonalSkill(0, Wild3PersonalSkill.CriticalHit);
                wLo10A.LearnPersonalSkill(0, Wild3PersonalSkill.CriticalHit);
                var bLo10A = new Wild3Battle(0, wLo10A, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 1001);
                mLo10A.Fp = 50;
                int lockOnly = bLo10A.PartyLockOn(0, 0, 25); // 1 + 1 (Force FP) + 1 (Lock On) = 3x

                var wLo10B = new Wild3World(16);
                var mLo10B = new Wild3PartyMember("Clive", 20, 1000, 0, 80, 20, maxBullets: 6) { Drifter = 2, Aim = 100, CritLevel = 48, Luck = Wild3Luck.Best };
                wLo10B.Party.Add(mLo10B);
                var bLo10B = new Wild3Battle(0, wLo10B, [new Wild3Enemy("Dummy", 20000, 1, 20, 1, 1)], randomSeed: 1001);
                mLo10B.Fp = 50;
                bLo10B.PartyHyper(0, 0, 0);
                int lockHyper = bLo10B.PartyLockOn(0, 0, 25); // 1 + 1 + 1 + 1 = 4x (NOT 6x!)
                // Note: PartyAttack consumed 1 extra RNG draw for crit roll before variance; compare via RetailAdditiveDamageBonus + direct ratio bounds
                if (bLo10A.LastAttackCritical || bLo10A.GetTriggeredPersonalSkills(0).Contains(22))
                    throw new InvalidOperationException("Wave 10: Lock On (0x40) must suppress Critical Hit and #22 activation (0x001496C4).");
                if (Wild3Battle.RetailAdditiveDamageBonus(100, isHyper: false, attackerFp: 100, isLockOn: true) != 300
                    || Wild3Battle.RetailAdditiveDamageBonus(100, isHyper: true, attackerFp: 100, isLockOn: true) != 400)
                    throw new InvalidOperationException("Wave 10: RetailAdditiveDamageBonus Lock On must be 3x base / 4x Hyper.");
                if (lockHyper != lockOnly * 4 / 3)
                    throw new InvalidOperationException($"Wave 10: Hyper + Lock On must scale 4:3 additively (not 2x multiplicative): lockOnly={lockOnly}, lockHyper={lockHyper}, shoot0={shoot0}.");

                // 2. Accelerator (0x3E) ignores target DEF (0x212578..0x212734) and skips +6 FP on hit (0x214AFC); non-accel Crit never triggers 3/32 KO
                var wAcc = new Wild3World(16);
                wAcc.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 0, 50, 20, maxBullets: 6) { Drifter = 1, Aim = 100, Luck = Wild3Luck.Worst });
                var armored = new Wild3Enemy("IronShell", 5000, 10, 500, 0, 0, eva: 0);
                var bAcc = new Wild3Battle(0, wAcc, [armored], randomSeed: 1002);
                wAcc.Party[0].Fp = 25;
                int normalHitArmored = bAcc.PartyAttack(0, 0); // 50*2 - 500 = 0
                wAcc.Party[0].Fp = 25;
                bAcc.PartyAccelerator(0, 25); // FP -> 0
                int accelHitArmored = bAcc.PartyAttack(0, 0); // DEF ignored -> 50*2 * (80..119%) > 70, FP stays 0!
                if (normalHitArmored != 0 || accelHitArmored < 70 || wAcc.Party[0].Fp != 0)
                    throw new InvalidOperationException($"Wave 10: Accelerator (0x3E) must ignore DEF and skip +6 FP: normal={normalHitArmored}, accel={accelHitArmored}, fp={wAcc.Party[0].Fp}.");
                for (int s = 1; s <= 120; s++)
                {
                    wAcc.Party[0].CritLevel = 48; wAcc.Party[0].Bullets = 6;
                    var gob = new Wild3Enemy("Gob", 9999, 10, 10, 0, 0) { FallenRate = 100 };
                    var bNoAcc = new Wild3Battle(18, wAcc, [gob], randomSeed: s, isBossBattle: false);
                    bNoAcc.PartyAttack(0, 0);
                    if (bNoAcc.LastAttackCriticalInstantKo)
                        throw new InvalidOperationException("Wave 10: Non-accelerated Critical Shoot must NOT trigger 0x3E Accelerator 3/32 Instant-KO.");
                }

                // 3. Critical Hit (0x28E0) guarantees all ARM pellets hit against high-EVA enemy (0x2045C0) & is suppressed in Sandcraft/Lombardia (0x1496E4)
                var wCrit = new Wild3World(16);
                wCrit.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 0, 50, 20, maxBullets: 6) { Drifter = 3, Aim = 1, CritLevel = 48, Luck = Wild3Luck.Best });
                var evasive = new Wild3Enemy("Mirage", 5000, 10, 0, 0, 0, eva: 999);
                var bCrit = new Wild3Battle(0, wCrit, [evasive], randomSeed: 1003);
                int critHit = bCrit.PartyAttack(0, 0);
                if (!bCrit.LastAttackCritical || bCrit.LastAttackHitsLanded != 8 || critHit <= 0)
                    throw new InvalidOperationException($"Wave 10: Critical Hit (0x2045C0) must land all 8 Gallows pellets vs 999 EVA: crit={bCrit.LastAttackCritical}, hits={bCrit.LastAttackHitsLanded}, dmg={critHit}.");
                var bSandNoCrit = new Wild3Battle(0, wCrit, [new Wild3Enemy("Worm", 5000, 10, 0, 0, 0)], randomSeed: 1003, formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                wCrit.Party[0].Bullets = 6;
                bSandNoCrit.PartyAttack(0, 0);
                if (bSandNoCrit.LastAttackCritical)
                    throw new InvalidOperationException("Wave 10: Sandcraft battle (0x1496E4) must suppress regular Critical Hits.");
                var bLombNoCrit = new Wild3Battle(0, wCrit, [new Wild3Enemy("Drake", 5000, 10, 0, 0, 0)], randomSeed: 1003, formationCombatMode: Wild3FormationCombatMode.Lombardia);
                wCrit.Party[0].Bullets = 6;
                bLombNoCrit.PartyAttack(0, 0);
                if (bLombNoCrit.LastAttackCritical)
                    throw new InvalidOperationException("Wave 10: Lombardia battle (0x1496E4) must suppress regular Critical Hits.");

                // 4. Guard (0x2798) lasts the ENTIRE round across multiple enemy hits & keeps #56 Status Lock, clearing at EOR (0x2054C0)
                var wGrd = new Wild3World(16);
                var mGrd = new Wild3PartyMember("Virginia", 20, 2000, 0, 20, 20, maxBullets: 6) { Defense = 10, Eva = 0, PsPoints = 4 };
                wGrd.Party.Add(mGrd);
                wGrd.LearnPersonalSkill(0, Wild3PersonalSkill.StatusLock);
                var bGrd = new Wild3Battle(0, wGrd, [new Wild3Enemy("Hitter", 5000, 100, 0, 0, 0, aim: 200)], randomSeed: 1004);
                mGrd.Fp = 0;
                bGrd.PartyGuard(0);
                mGrd.Fp = 0;
                int gHit1 = bGrd.EnemyAttack(0, 0);
                mGrd.Fp = 0;
                int gHit2 = bGrd.EnemyAttack(0, 0);
                bool statusBlockedAfterHit = !bGrd.EnemyInflictStatus(0, 0, Wild3Status.Poison);
                bGrd.TickEndOfRoundStatusDurations(); // clears Guard at EOR (0x2054C0)
                mGrd.Fp = 0;
                int unguardedHit = bGrd.EnemyAttack(0, 0);
                if (gHit1 <= 0 || gHit2 <= 0 || gHit2 >= unguardedHit || !statusBlockedAfterHit)
                    throw new InvalidOperationException($"Wave 10: Guard (0x2798) must persist all round until EOR: hit1={gHit1}, hit2={gHit2}, afterEor={unguardedHit}, statusBlocked={statusBlockedAfterHit}.");

                // 5. Sandcraft crew Guard stacking (0x005BE696, 0x002157A8, 0x00216328): 1..4 crew = -25%..-100% (4 = 0 dmg), resets at EOR
                var wScg = new Wild3World(16);
                for (int k = 0; k < 4; k++)
                    wScg.Party.Add(new Wild3PartyMember($"Crew{k}", 20, 2000, 0, 20, 20, maxBullets: 6) { Defense = 0, Eva = 0 });
                var bScg = new Wild3Battle(0, wScg, [new Wild3Enemy("SandBoss", 5000, 200, 0, 0, 0, aim: 200)], randomSeed: 1005, formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                if (Wild3Battle.RetailSandcraftCrewGuardDamage(400, 1) != 300
                    || Wild3Battle.RetailSandcraftCrewGuardDamage(400, 2) != 200
                    || Wild3Battle.RetailSandcraftCrewGuardDamage(400, 3) != 100
                    || Wild3Battle.RetailSandcraftCrewGuardDamage(400, 4) != 0)
                    throw new InvalidOperationException("Wave 10: RetailSandcraftCrewGuardDamage must reduce 25% per crew guard (4 = 0).");
                for (int k = 0; k < 4; k++) bScg.PartyGuard(k);
                if (bScg.SandcraftGuardCount != 4 || bScg.EnemyAttack(0, 0) != 0)
                    throw new InvalidOperationException($"Wave 10: 4 Sandcraft crew guarding must reduce incoming damage to 0 (count={bScg.SandcraftGuardCount}).");
                bScg.TickEndOfRoundStatusDurations();
                if (bScg.SandcraftGuardCount != 0)
                    throw new InvalidOperationException($"Wave 10: SandcraftGuardCount must reset to 0 at EOR (got {bScg.SandcraftGuardCount}).");

                // 6. KO via EnemyAttack clears all temporary buffs & Bronze countdown cleanly
                var wKoC = new Wild3World(16);
                var mKoC = new Wild3PartyMember("Clive", 20, 200, 0, 20, 20, maxBullets: 6) { Defense = 0, Eva = 0 };
                wKoC.Party.Add(mKoC);
                var bKoC = new Wild3Battle(0, wKoC, [new Wild3Enemy("Slayer", 5000, 500, 0, 0, 0, aim: 200)], randomSeed: 1006);
                mKoC.Fp = 100;
                bKoC.PartyHyper(0, 0, 0);
                bKoC.PartyQuickArcana(0, 0, 0);
                bKoC.EnemyInflictStatus(0, 0, Wild3Status.Bronze);
                bKoC.EnemyAttack(0, 0);
                if (mKoC.Hp != 0 || bKoC.IsMemberHyper(0) || bKoC.IsMemberHasted(0) || bKoC.GetPartyBronzeStage(0) != 0)
                    throw new InvalidOperationException($"Wave 10: KO via EnemyAttack must clear Hyper/Haste/Bronze stage: hp={mKoC.Hp}, hyper={bKoC.IsMemberHyper(0)}, haste={bKoC.IsMemberHasted(0)}, bronze={bKoC.GetPartyBronzeStage(0)}.");
            }

            // Wave 11: Retail SCUS_972.03 Arcana Amnesia/AntiArcanaZone gating (0x24BC08), #23 Counterattack standard ARM Shoot
            // (0x214190..0x214598), #33 SOS Support 11-entry table (0x2B4B80), per-combatant timed Shield/Protect (+0x26F1/+0x26F3),
            // and Boss/Vehicle/F#1100..1102 ambush suppression (0x16DACC..0x16DB38).
            {
                // 1. Amnesia (+0x2714) blocks ALL Party*Arcana & PartyHyper; AntiArcanaZone blocks regular Arcana but permits Reset & Mystic items.
                var wAmn = new Wild3World(64);
                wAmn.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 35) { Fp = 100, Hp = 200, Status = Wild3Status.Amnesia });
                wAmn.Party.Add(new Wild3PartyMember("Jet", 20, 400, 40, 20, 20) { Hp = 0 });
                var bAmn = new Wild3Battle(0, wAmn, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10)], randomSeed: 5);
                wAmn.Party[0].Fp = 100;
                if (bAmn.PartyHealArcana(0, 0) != 0 || bAmn.PartyProtectArcana(0) || bAmn.PartyShieldArcana(0)
                    || bAmn.PartyQuickArcana(0, 0) || bAmn.PartyFragileArcana(0, 0) || bAmn.PartyFeebleMindArcana(0, 0)
                    || bAmn.PartyReviveArcana(0, 1) || bAmn.PartyRemedyArcana(0, 0) || bAmn.PartyHyper(0, 0) || bAmn.PartyResetArcana(0))
                    throw new InvalidOperationException("Wave 11: Amnesia (0x24BC08) must block all direct Party*Arcana and PartyHyper casts.");

                wAmn.Party[0].Status = Wild3Status.None;
                wAmn.SetItemCount(Wild3ItemIds.FireRing, 1);
                var antiZoneActions = new Wild3ActionRecord[405];
                antiZoneActions[404] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 12);
                var bZone = new Wild3Battle(0, wAmn, [new Wild3Enemy("Sealer", 2000, 10, 10, 10, 10)], randomSeed: 5, actions: antiZoneActions);
                bZone.ExecuteEnemyAction(0, 0, 404);
                wAmn.Party[0].Fp = 100;
                if (bZone.ActiveFieldZone != Wild3BattleFieldZone.AntiArcanaZone)
                    throw new InvalidOperationException("Wave 11: Action #404 must activate AntiArcanaZone.");
                if (bZone.PartyHealArcana(0, 0) != 0 || bZone.PartyProtectArcana(0) || bZone.PartyShieldArcana(0)
                    || bZone.PartyQuickArcana(0, 0) || bZone.PartyHyper(0, 0))
                    throw new InvalidOperationException("Wave 11: AntiArcanaZone must block direct support/heal Party*Arcana and PartyHyper.");
                if (bZone.PartyMystic(0, Wild3ItemIds.FireRing, 25) <= 0)
                    throw new InvalidOperationException("Wave 11: Mystic Elemental Ring item must still succeed under AntiArcanaZone.");
                wAmn.Party[0].Fp = 100;
                if (!bZone.PartyResetArcana(0) || bZone.ActiveFieldZone != Wild3BattleFieldZone.None)
                    throw new InvalidOperationException("Wave 11: PartyResetArcana must succeed inside AntiArcanaZone and clear it.");

                // 2. #23 Counterattack (0x214540..0x214594): standard ARM Shoot (no rank damage bonus; inherits Hyper, Attachment, PhysicalImmune, +6 FP).
                var wC1 = new Wild3World(64);
                wC1.Party.Add(new Wild3PartyMember("Clive", 20, 800, 50, 20, 10, maxBullets: 4) { CounterRank = 1 });
                var bC1 = new Wild3Battle(0, wC1, [new Wild3Enemy("Golem", 5000, 20, 10, 10, 10)], randomSeed: 42);
                wC1.Party[0].Fp = 0;
                bC1.EnemyAttack(0, 0);
                int r1Ctr = bC1.LastCounterDamage;
                int fpAfterCtr = wC1.Party[0].Fp;

                var wC4 = new Wild3World(64);
                wC4.Party.Add(new Wild3PartyMember("Clive", 20, 800, 50, 20, 10, maxBullets: 4) { CounterRank = 4 });
                var bC4 = new Wild3Battle(0, wC4, [new Wild3Enemy("Golem", 5000, 20, 10, 10, 10)], randomSeed: 42);
                wC4.Party[0].Fp = 0;
                bC4.EnemyAttack(0, 0);
                int r4Ctr = bC4.LastCounterDamage;
                if (r1Ctr <= 0 || r1Ctr != r4Ctr)
                    throw new InvalidOperationException($"Wave 11: #23 Counterattack rank must not multiply damage (0x214550 queues standard Shoot): r1={r1Ctr}, r4={r4Ctr}.");
                if (fpAfterCtr < 6)
                    throw new InvalidOperationException($"Wave 11: Counterattack ARM Shoot must grant +6 FP on hit (0x214AE0..0x214B34), got fp={fpAfterCtr}.");

                var wCh = new Wild3World(64);
                wCh.Party.Add(new Wild3PartyMember("Clive", 20, 800, 50, 20, 10, maxBullets: 4) { CounterRank = 4 });
                var bCh = new Wild3Battle(0, wCh, [new Wild3Enemy("Golem", 5000, 20, 10, 10, 10)], randomSeed: 42);
                wCh.Party[0].Fp = 48;
                bCh.PartyHyper(0, 0, 48); // Hyper (+100% additive) with FP back to 0
                bCh.EnemyAttack(0, 0);
                if (bCh.LastCounterDamage <= r4Ctr)
                    throw new InvalidOperationException($"Wave 11: Counterattack must inherit Hyper (+100%): base={r4Ctr}, hyper={bCh.LastCounterDamage}.");

                var wCi = new Wild3World(64);
                wCi.Party.Add(new Wild3PartyMember("Clive", 20, 800, 50, 20, 10, maxBullets: 4) { CounterRank = 4 });
                var physImmFoe = new Wild3Enemy("Ghost", 5000, 20, 10, 10, 10) { TraitFlags = Wild3MonsterTraits.PhysicalImmune };
                var bCi = new Wild3Battle(0, wCi, [physImmFoe], randomSeed: 42);
                bCi.EnemyAttack(0, 0);
                if (bCi.LastCounterDamage != 0)
                    throw new InvalidOperationException($"Wave 11: Counterattack against PhysicalImmune enemy must deal 0, got {bCi.LastCounterDamage}.");

                // 3. #33 SOS Support (0x2B4B80 + 0x24BBA0): Medium-equipped support Arcana on self only, 0 FP spent, Amnesia blocks, FP Save reduces gate.
                var wSosNone = new Wild3World(64);
                wSosNone.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 0) { Hp = 105, SosSupportRank = 1 });
                var bSosNone = new Wild3Battle(0, wSosNone, [new Wild3Enemy("Hit", 500, 60, 0, 10, 10)], randomSeed: 2);
                wSosNone.Party[0].Fp = 60;
                bSosNone.EnemyAttack(0, 0);
                if (!bSosNone.LastSosSupportTriggered || bSosNone.PartyShielded || bSosNone.PartyProtected)
                    throw new InvalidOperationException("Wave 11: #33 SOS Support without Mediums equipped must cast no Support Arcana (0x24BD30).");

                var wSos = new Wild3World(64);
                wSos.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 0) { Hp = 105, SosSupportRank = 1 });
                wSos.Party.Add(new Wild3PartyMember("Clive", 20, 400, 40, 20, 20) { Hp = 400 });
                wSos.EquipMediumSlot(0, 0, 8); // Gorg (#26 Shield, #27 Protect)
                wSos.EquipMediumSlot(0, 1, 2); // Fengalon (#39 Turbulence, #40 Quicken)
                wSos.EquipMediumSlot(0, 2, 4); // Justine (#63 Distortion, #64 Hyper)
                var bSos = new Wild3Battle(0, wSos, [new Wild3Enemy("Hit", 500, 60, 0, 10, 10)], randomSeed: 2);
                wSos.Party[0].Fp = 60;
                bSos.EnemyAttack(0, 0);
                if (!bSos.IsMemberShielded(0) || !bSos.IsMemberProtected(0) || !bSos.IsMemberTurbulent(0)
                    || !bSos.IsMemberHasted(0) || !bSos.IsMemberHyper(0) || bSos.GetBarrierHp(0) <= 0)
                    throw new InvalidOperationException("Wave 11: #33 SOS Support (0x2B4B80) did not cast all 6 equipped Support Arcana on self.");
                if (bSos.IsMemberShielded(1) || bSos.IsMemberProtected(1) || bSos.IsMemberHyper(1))
                    throw new InvalidOperationException("Wave 11: #33 SOS Support must target self only (0x156690), not ally 1.");
                if (wSos.Party[0].Fp < 60)
                    throw new InvalidOperationException($"Wave 11: #33 SOS Support (category 0x0C != 2) must not spend FP, got fp={wSos.Party[0].Fp}.");

                // Amnesia blocks SOS Support; FP Save lowers Hyper (48 -> 24) gate; Flash (#48 Valiant, idx 9) overwrites Justine (#64 Hyper, idx 7) & #46 Clearance cures Poison.
                var wSosAmn = new Wild3World(64);
                wSosAmn.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 0) { Hp = 105, SosSupportRank = 1, Status = Wild3Status.Amnesia });
                wSosAmn.EquipMediumSlot(0, 0, 8);
                var bSosAmn = new Wild3Battle(0, wSosAmn, [new Wild3Enemy("Hit", 500, 60, 0, 10, 10)], randomSeed: 2);
                wSosAmn.Party[0].Fp = 60;
                bSosAmn.EnemyAttack(0, 0);
                if (bSosAmn.IsMemberShielded(0) || bSosAmn.IsMemberProtected(0))
                    throw new InvalidOperationException("Wave 11: Amnesia (0x24BC08) must block #33 SOS Support Arcana.");

                var wSosVal = new Wild3World(64);
                wSosVal.Party.Add(new Wild3PartyMember("Virginia", 20, 400, 40, 20, 0) { Hp = 105, SosSupportRank = 1, FpSaveRank = 4, Status = Wild3Status.Poison });
                wSosVal.EquipMediumSlot(0, 0, 4);  // Justine (#64 Hyper, 48 -> 24 with FP Save 4)
                wSosVal.EquipMediumSlot(0, 1, 10); // Flash (#46 Clearance, #48 Valiant)
                var bSosVal = new Wild3Battle(0, wSosVal, [new Wild3Enemy("Hit", 500, 60, 0, 10, 10)], randomSeed: 2);
                wSosVal.Party[0].Fp = 24;
                bSosVal.EnemyAttack(0, 0);
                if (wSosVal.Party[0].Status != Wild3Status.None || !bSosVal.IsMemberValiant(0) || bSosVal.IsMemberHyper(0))
                    throw new InvalidOperationException($"Wave 11: SOS Support order (0x2B4B80: Clearance/Hyper/Valiant) + FP Save mismatch: status={wSosVal.Party[0].Status}, valiant={bSosVal.IsMemberValiant(0)}, hyper={bSosVal.IsMemberHyper(0)}.");

                // 4. Per-combatant timed Shield (+0x26F1) & Protect (+0x26F3): single target, Extension all-allies, EOR expiry & Permanence freeze, per-ally Eraser.
                var wSp = new Wild3World(64);
                wSp.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 40, 20, 20));
                wSp.Party.Add(new Wild3PartyMember("Jet", 20, 600, 40, 20, 20));
                var bSp = new Wild3Battle(0, wSp, [new Wild3Enemy("Tester", 2000, 40, 10, 10, 10)], randomSeed: 3);
                wSp.Party[0].Fp = 100;
                if (!bSp.PartyShieldArcana(0, 8, targetMember: 0) || !bSp.IsMemberShielded(0) || bSp.IsMemberShielded(1))
                    throw new InvalidOperationException("Wave 11: Single-target Shield must buff only targetMember 0.");
                if (!bSp.PartyProtectArcana(0, 8, targetMember: 0) || !bSp.IsMemberProtected(0) || bSp.IsMemberProtected(1))
                    throw new InvalidOperationException("Wave 11: Single-target Protect must buff only targetMember 0.");
                bSp.PartyPermanenceArcana(0, 0, 0);
                for (int t = 0; t < 8; t++) bSp.TickBuffDurations(0);
                if (!bSp.IsMemberShielded(0) || !bSp.IsMemberProtected(0))
                    throw new InvalidOperationException("Wave 11: Permanence must prevent Shield/Protect expiry (0x205718).");
                var extShield = new Wild3ArcanaSpell(Wild3ArcanaKind.Shield, "Shield", 8, Wild3Element.None, true);
                wSp.Party[0].Fp = 100;
                if (!bSp.ExecuteArcanaSpell(0, extShield, 0, extension: true).Succeeded || !bSp.IsMemberShielded(1))
                    throw new InvalidOperationException("Wave 11: Extension Shield must apply to all unbuffed living allies.");
                for (int t = 0; t < 8; t++) bSp.TickBuffDurations(1);
                if (bSp.IsMemberShielded(1))
                    throw new InvalidOperationException("Wave 11: Shield (+0x26F1) without Permanence must expire after 3..6 turns.");
                wSp.Party[0].Fp = 100;
                bSp.PartyShieldArcana(0, 0, targetMember: 1);
                bSp.PartyEraserAllyArcana(0, 0, 0);
                if (bSp.IsMemberShielded(0) || bSp.IsMemberProtected(0) || !bSp.IsMemberShielded(1))
                    throw new InvalidOperationException("Wave 11: Single-target Eraser must clear only target 0's Shield/Protect, preserving ally 1.");

                // 5. Boss / Vehicle / Formations 1100..1102 ambush & preemptive suppression (SCUS_972.03 0x0016DACC..0x0016DB38).
                var wAmb = new Wild3World(64);
                wAmb.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20));
                var mobAmb = new Wild3Enemy("Foe", 500, 20, 10, 10, 10);
                var bBossAmb = new Wild3Battle(5, wAmb, [mobAmb], isBossBattle: true, initiative: Wild3EncounterInitiative.Preemptive);
                if (bBossAmb.Initiative != Wild3EncounterInitiative.Normal || wAmb.Party[0].Fp != 10)
                    throw new InvalidOperationException($"Wave 11: Boss battle must suppress Preemptive (0x16DACC): init={bBossAmb.Initiative}, fp={wAmb.Party[0].Fp}.");
                foreach (var mode in new[] { Wild3FormationCombatMode.Sandcraft, Wild3FormationCombatMode.Lombardia, Wild3FormationCombatMode.Horseback })
                {
                    var bVeh = new Wild3Battle(5, wAmb, [mobAmb], initiative: Wild3EncounterInitiative.Ambush, formationCombatMode: mode);
                    if (bVeh.Initiative != Wild3EncounterInitiative.Normal || wAmb.Party[0].Fp != 10)
                        throw new InvalidOperationException($"Wave 11: {mode} must suppress Ambush (0x16DAE4): init={bVeh.Initiative}, fp={wAmb.Party[0].Fp}.");
                }
                foreach (int fid in new[] { 1100, 1101, 1102 })
                {
                    var bSpec = new Wild3Battle(fid, wAmb, [mobAmb], initiative: Wild3EncounterInitiative.Surrounded);
                    if (bSpec.Initiative != Wild3EncounterInitiative.Normal)
                        throw new InvalidOperationException($"Wave 11: Formation #{fid} must suppress Surrounded (0x16DAF8..0x16DB28), got {bSpec.Initiative}.");
                }
            }

            // Wave 12: Retail SCUS_972.03 Finest Arts / Replay Force Ability +100% FP scaling (0x213AEC) & Element Attachment,
            // #25 Defender / #24 ATT Blocker / #23 Counterattack incapacitation & vehicle gates (0x14CE30 / 0x2048B4),
            // and consistent Sleep/Paralysis/Glass/Full-Bronze action gating.
            {
                // 1. Finest Arts Element Attachment (3.0x Weak, 0 Null) + PartyRetailGatling Finest Arts 2x Force FP scaling.
                var wFaEl = new Wild3World(64);
                wFaEl.Party.Add(new Wild3PartyMember("Jet", 40, 500, 40, 50, 20) { Bullets = 0, FinestArtsRank = 4 });
                var fireWeak = new Wild3Enemy("IceBoss", 40000, 10, 999, 10, 10, affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Weak));
                var bFaEl = new Wild3Battle(0, wFaEl, [fireWeak], randomSeed: 7);
                wFaEl.Party[0].Fp = 100;
                bFaEl.PartyAttachmentArcana(0, 0, Wild3Element.Fire, fpCost: 0);
                int faFireWeak = bFaEl.PartyFinestArts(0, 0);
                // 4000 * (80..119%) * 2 (Force FP) * 3 (Weak) = 19200..28794
                if (faFireWeak < 19200 || faFireWeak > 28800)
                    throw new InvalidOperationException($"Wave 12: Fire-attached Finest Arts vs Fire-Weak must deal 2x(Force)*3x(Weak) of 4000: got {faFireWeak}.");

                var fireNull = new Wild3Enemy("FireBoss", 40000, 10, 999, 10, 10, affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Null));
                var bFaNull = new Wild3Battle(0, wFaEl, [fireNull], randomSeed: 7);
                wFaEl.Party[0].Fp = 100;
                bFaNull.PartyAttachmentArcana(0, 0, Wild3Element.Fire, fpCost: 0);
                if (bFaNull.PartyFinestArts(0, 0) != 0)
                    throw new InvalidOperationException("Wave 12: Fire-attached Finest Arts vs Fire-Null enemy must deal 0.");

                // PartyRetailGatling chained Finest Arts also uses 100% Force FP (0x213AEC).
                var wRg = new Wild3World(64);
                wRg.Party.Add(new Wild3PartyMember("Jet", 10, 500, 40, 50, 20, maxBullets: 1) { Bullets = 1, FinestArtsRank = 4 });
                var bRg = new Wild3Battle(0, wRg, [new Wild3Enemy("Tank", 40000, 10, 999, 10, 10)], randomSeed: 7);
                wRg.Party[0].Fp = 100;
                int rgTotal = bRg.PartyRetailGatling(0, 0);
                if (!bRg.LastFinestArtsTriggered || rgTotal < 6400)
                    throw new InvalidOperationException($"Wave 12: PartyRetailGatling Finest Arts must include +100% Force FP scaling: triggered={bRg.LastFinestArtsTriggered}, dmg={rgTotal}.");

                // PartyReplay uses +100% Force FP regardless of remaining post-spend FP.
                var wRepA = new Wild3World(64);
                wRepA.Party.Add(new Wild3PartyMember("Clive", 20, 500, 40, 60, 20, maxBullets: 2) { Bullets = 2 });
                var bRepA = new Wild3Battle(0, wRepA, [new Wild3Enemy("Dummy", 20000, 10, 10, 10, 10)], randomSeed: 11);
                wRepA.Party[0].Fp = 50; // post-spend 0
                int rep50 = bRepA.PartyReplay(0, 0, 50);

                var wRepB = new Wild3World(64);
                wRepB.Party.Add(new Wild3PartyMember("Clive", 20, 500, 40, 60, 20, maxBullets: 2) { Bullets = 2 });
                var bRepB = new Wild3Battle(0, wRepB, [new Wild3Enemy("Dummy", 20000, 10, 10, 10, 10)], randomSeed: 11);
                wRepB.Party[0].Fp = 100; // post-spend 50
                int rep100 = bRepB.PartyReplay(0, 0, 50);
                if (rep50 <= 0 || rep50 != rep100)
                    throw new InvalidOperationException($"Wave 12: PartyReplay Force Ability must use fixed 100% FP scaling (0x213AEC): at50={rep50}, at100={rep100}.");

                // 2. #25 Defender & #24 ATT Blocker blocked by Sleep/Paralysis/Confusion/Glass/Bronze5 & Sandcraft/Lombardia.
                foreach (Wild3Status bad in new[] { Wild3Status.Sleep, Wild3Status.Paralysis, Wild3Status.Confusion, Wild3Status.Glass })
                {
                    var wDef = new Wild3World(64);
                    wDef.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 40, 40, 10));
                    wDef.Party.Add(new Wild3PartyMember("Clive", 20, 500, 40, 40, 10) { DefenderRank = 4, Luck = Wild3Luck.Best, Status = bad });
                    var bDef = new Wild3Battle(0, wDef, [new Wild3Enemy("Hitter", 2000, 30, 10, 10, 10)], randomSeed: 1);
                    for (int k = 0; k < 25; k++)
                    {
                        wDef.Party[0].Hp = 500;
                        wDef.Party[1].Status = bad;
                        bDef.EnemyAttack(0, 0);
                        if (bDef.LastDefenderCoverIndex == 1)
                            throw new InvalidOperationException($"Wave 12: #25 Defender (0x14CE30) must not trigger while afflicted with {bad}.");
                    }

                    var wBlk = new Wild3World(64);
                    wBlk.Party.Add(new Wild3PartyMember("Jet", 20, 500, 40, 40, 10) { AttBlockerRank = 4, Luck = Wild3Luck.Best, Status = bad });
                    var bBlk = new Wild3Battle(0, wBlk, [new Wild3Enemy("Hitter", 2000, 30, 10, 10, 10)], randomSeed: 1);
                    for (int k = 0; k < 25; k++)
                    {
                        wBlk.Party[0].Hp = 500;
                        wBlk.Party[0].Status = bad;
                        bBlk.EnemyAttack(0, 0);
                        if (bBlk.LastAttackBlocked)
                            throw new InvalidOperationException($"Wave 12: #24 ATT Blocker (0x2048B4) must not trigger while afflicted with {bad}.");
                    }
                }
                // Sandcraft / Lombardia also block #25 Defender & #24 ATT Blocker
                var wVehBlk = new Wild3World(64);
                wVehBlk.Party.Add(new Wild3PartyMember("Jet", 20, 500, 40, 40, 10) { AttBlockerRank = 4, Luck = Wild3Luck.Best });
                wVehBlk.Party.Add(new Wild3PartyMember("Clive", 20, 500, 40, 40, 10) { DefenderRank = 4, Luck = Wild3Luck.Best });
                var bVehBlk = new Wild3Battle(0, wVehBlk, [new Wild3Enemy("Worm", 2000, 30, 10, 10, 10)], randomSeed: 1, formationCombatMode: Wild3FormationCombatMode.Sandcraft);
                for (int k = 0; k < 25; k++)
                {
                    wVehBlk.Party[0].Hp = 500;
                    bVehBlk.EnemyAttack(0, 0);
                    if (bVehBlk.LastAttackBlocked || bVehBlk.LastDefenderCoverIndex >= 0)
                        throw new InvalidOperationException("Wave 12: Sandcraft battle must suppress #24 ATT Blocker and #25 Defender.");
                }

                // 3. Direct Party Action incapacitation gate (Glass / Full Bronze / Sleep / Paralysis).
                var wInc = new Wild3World(64);
                wInc.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 40, 40, 20, maxBullets: 4) { Bullets = 4, Hp = 200 });
                var bInc = new Wild3Battle(0, wInc, [new Wild3Enemy("Foe", 2000, 20, 10, 10, 10)], randomSeed: 3);
                wInc.Party[0].Fp = 100;
                wInc.Party[0].Status = Wild3Status.Glass;
                if (bInc.PartyAttack(0, 0) != 0 || bInc.PartyGatling(0, 0) != 0 || bInc.PartyRetailGatling(0, 0) != 0
                    || bInc.PartyLockOn(0, 0) != 0 || bInc.PartyReplay(0, 0) != 0 || bInc.PartyArcana(0, 0) != 0 || bInc.PartyHealArcana(0, 0) != 0)
                    throw new InvalidOperationException("Wave 12: Glass status must block direct ARM shots, Force Abilities, and Arcana.");
                wInc.Party[0].Status = Wild3Status.None;
                bInc.EnemyInflictStatus(0, 0, Wild3Status.Bronze); for (int bs = 0; bs < 4; bs++) bInc.TickEndOfRoundStatusDurations();
                wInc.Party[0].Fp = 100;
                if (!bInc.IsPartyFullyBronzed(0) || bInc.PartyAttack(0, 0) != 0 || bInc.PartyLockOn(0, 0) != 0 || bInc.PartyArcana(0, 0) != 0)
                    throw new InvalidOperationException("Wave 12: Full Bronze (stage 5) must block direct ARM shots, Force Abilities, and Arcana.");
            }

            // Wave 13 (SCUS_972.03 parity): #29 Resurrection FP=0 + Luck Mode 3 + last-survivor/vehicle gate (0x001FEE78..0x001FF218),
            // unified ApplyPartyKoCleanup on secondary KO sites, Arcana/Force incapacitation gates, and Lombardia #114/#117/#118/#119.
            {
                // 1. #29 Resurrection zeroes FP, clears buffs/statuses, and rolls Luck Mode 3 when another ally lives; blocked on solo last-survivor wipe & vehicle battles.
                bool resSawLuckDrop = false;
                bool resVerified = false;
                for (int seed = 1; seed <= 80; seed++)
                {
                    var wRes = new Wild3World(32);
                    wRes.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 40, 20, 20) { Hp = 1, ResurrectionRank = 4, Luck = Wild3Luck.Best, Status = Wild3Status.Poison });
                    wRes.Party.Add(new Wild3PartyMember("Clive", 20, 500, 40, 20, 20) { Hp = 500 });
                    var bRes = new Wild3Battle(0, wRes, [new Wild3Enemy("Boss", 500, 200, 10, 10, 10, aim: 200)], randomSeed: seed);
                    wRes.Party[0].Fp = 50;
                    bRes.PartyShieldArcana(1, fpCost: 0, targetMember: 0);
                    bRes.EnemyAttack(0, 0);
                    if (bRes.LastAttackResurrected)
                    {
                        if (wRes.Party[0].Hp != 250 || wRes.Party[0].Fp != 0 || wRes.Party[0].Status != Wild3Status.None)
                            throw new InvalidOperationException($"Wave 13: Resurrection must restore MaxHP*FP/100, zero FP, and clear statuses (hp={wRes.Party[0].Hp}, fp={wRes.Party[0].Fp}, st={wRes.Party[0].Status}).");
                        if (bRes.IsMemberShielded(0))
                            throw new InvalidOperationException("Wave 13: KO cleanup before Resurrection must clear temporary buffs (#26 Shield).");
                        resVerified = true;
                        if (wRes.Party[0].Luck < Wild3Luck.Best) resSawLuckDrop = true;
                    }
                }
                if (!resVerified || !resSawLuckDrop)
                    throw new InvalidOperationException($"Wave 13: Resurrection fallthrough (0x001FF200..0x001FF214) check failed: verified={resVerified}, luckDrop={resSawLuckDrop}.");

                // Last-survivor total wipe must skip #29 Resurrection (0x001FEE78 -> 0x001530B0).
                for (int seed = 1; seed <= 40; seed++)
                {
                    var wWipe = new Wild3World(32);
                    wWipe.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 40, 20, 20) { Hp = 1, ResurrectionRank = 4, Luck = Wild3Luck.Best });
                    var bWipe = new Wild3Battle(0, wWipe, [new Wild3Enemy("Boss", 500, 200, 10, 10, 10, aim: 200)], randomSeed: seed);
                    wWipe.Party[0].Fp = 100;
                    bWipe.EnemyAttack(0, 0);
                    if (bWipe.LastAttackEvaded) continue;
                    if (bWipe.LastAttackResurrected || wWipe.Party[0].Hp != 0 || bWipe.Outcome != Wild3BattleOutcome.Defeat)
                        throw new InvalidOperationException($"Wave 13: Last-survivor wipe must NOT trigger #29 Resurrection (seed={seed}, hp={wWipe.Party[0].Hp}, outcome={bWipe.Outcome}).");
                }

                // 2. Reflected Arcana KO & Glass Shatter KO must run full ApplyPartyKoCleanup (clearing Shield/Protect/Hyper/FP).
                var wRef = new Wild3World(32);
                wRef.Party.Add(new Wild3PartyMember("Gallows", 20, 500, 30, 10, 120) { Hp = 10, Fp = 80 });
                wRef.Party.Add(new Wild3PartyMember("Clive", 20, 500, 30, 10, 30) { Hp = 500, Fp = 80 });
                var refFoe = new Wild3Enemy("Mirror", 5000, 10, 10, 10, 10) { Reflecting = true };
                var bRef = new Wild3Battle(0, wRef, [refFoe], randomSeed: 7);
                bRef.PartyShieldArcana(1, fpCost: 0, targetMember: 0);
                bRef.PartyProtectArcana(1, fpCost: 0, targetMember: 0);
                bRef.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Fire, power: 4);
                if (wRef.Party[0].Hp != 0 || wRef.Party[0].Fp != 0 || bRef.IsMemberShielded(0) || bRef.IsMemberProtected(0))
                    throw new InvalidOperationException("Wave 13: Reflected Arcana KO must clear Shield/Protect buffs and zero FP via ApplyPartyKoCleanup.");

                // 3. CanCastPartyArcana on PartyArcImpulse / PartyDarkLuceid / PartyExploder, and incapacitation on PartySummonGuardian / PartyValiant.
                var wGate = new Wild3World(32);
                wGate.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 40, 20, 60) { Fp = 100, Status = Wild3Status.Amnesia, Mtc = 5 });
                wGate.Party[0].SetMediumSlot(0, 0);
                wGate.Party.Add(new Wild3PartyMember("Jet", 20, 500, 40, 20, 60) { Fp = 100, Status = Wild3Status.Sleep, Mtc = 5 });
                wGate.Party[1].SetMediumSlot(0, 0);
                var bGate = new Wild3Battle(0, wGate, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10) { ExploderRate = 100 }], randomSeed: 9);
                if (bGate.PartyArcImpulse(0, 0) != 0 || bGate.PartyDarkLuceid(0, 0) != 0 || bGate.PartyExploder(0, 0))
                    throw new InvalidOperationException("Wave 13: Amnesia must block PartyArcImpulse, PartyDarkLuceid, and PartyExploder.");
                if (bGate.PartySummonGuardian(1, 0) != 0 || bGate.PartyValiant(1, 0) != 0)
                    throw new InvalidOperationException("Wave 13: Sleep incapacitation must block PartySummonGuardian and PartyValiant.");

                // 4. Lombardia #114 Missile Might ammo + #119 Reload + #118 Critical Dive + #117 Draconic Gunblaze FP/MGR scaling.
                var wLom13 = new Wild3World(32);
                wLom13.Party.Add(new Wild3PartyMember("Virginia", 30, 800, 60, 30, 60) { Fp = 100 });
                wLom13.UnlockTransport(Wild3Transport.Lombardia);
                wLom13.SetTransport(Wild3Transport.Lombardia);
                var bLom13 = new Wild3Battle(0, wLom13, [new Wild3Enemy("SkyBoss", 50000, 20, 10, 10, 10)], randomSeed: 11);
                int startMissiles = bLom13.LombardiaAmmo;
                for (int m = 0; m < startMissiles; m++)
                {
                    if (!bLom13.ExecuteVehicleAction(0, 114, 0).Succeeded)
                        throw new InvalidOperationException($"Wave 13: Lombardia #114 Missile Might failed with ammo remaining ({m}/{startMissiles}).");
                }
                if (bLom13.LombardiaAmmo != 0 || bLom13.ExecuteVehicleAction(0, 114, 0).Succeeded)
                    throw new InvalidOperationException("Wave 13: Lombardia #114 must consume missiles and refuse to fire at 0 ammo (0x002171AC).");
                if (!bLom13.ExecuteVehicleAction(0, 119, 0).Succeeded || bLom13.LombardiaAmmo != bLom13.LombardiaMaxAmmo)
                    throw new InvalidOperationException("Wave 13: Lombardia #119 Reload must refill missiles to LombardiaMaxAmmo (0x00217634).");
                var critDive = bLom13.ExecuteVehicleAction(0, 118, 0);
                if (!critDive.Succeeded || critDive.Magnitude <= 0)
                    throw new InvalidOperationException("Wave 13: Lombardia #118 Critical Dive must execute and deal positive damage (0x002174D4).");
                // #117 Draconic Gunblaze scales proportionally with FP spent (100 FP > 25 FP on identical seed).
                var wGb1 = new Wild3World(32); wGb1.Party.Add(new Wild3PartyMember("Virginia", 30, 800, 60, 30, 60) { Fp = 100 });
                wGb1.UnlockTransport(Wild3Transport.Lombardia); wGb1.SetTransport(Wild3Transport.Lombardia);
                var bGb1 = new Wild3Battle(0, wGb1, [new Wild3Enemy("SkyBoss", 50000, 20, 10, 10, 10)], randomSeed: 42);
                wGb1.Party[0].Fp = 100;
                int gb100 = bGb1.PartyDraconicGunblaze(0, 100);
                var wGb2 = new Wild3World(32); wGb2.Party.Add(new Wild3PartyMember("Virginia", 30, 800, 60, 30, 60));
                wGb2.UnlockTransport(Wild3Transport.Lombardia); wGb2.SetTransport(Wild3Transport.Lombardia);
                var bGb2 = new Wild3Battle(0, wGb2, [new Wild3Enemy("SkyBoss", 50000, 20, 10, 10, 10)], randomSeed: 42);
                wGb2.Party[0].Fp = 100;
                int gb25 = bGb2.PartyDraconicGunblaze(0, 25);
                if (gb25 <= 0 || gb100 < gb25 * 3)
                    throw new InvalidOperationException($"Wave 13: #117 Draconic Gunblaze must scale proportionally with spent FP (100FP={gb100}, 25FP={gb25}).");
            }

            // Wave 14 (SCUS_972.03 parity): Gatling per-pellet hit/evade & EVA>=999 miss (0x00204240..0x00204628),
            // #44 Arcana Blocker & Elemental Ward on Reflected Arcana (0x0020D610..0x0020D690),
            // Elemental Gem kind==4 skipping +FP% (0x00213AC8), and complete incapacitation gating.
            {
                // 1. Gatling misses EVA>=999 target (Slickster/Malik blur) and sets LastAttackEvaded=true, while hitting once Sleep incapacitates it.
                var wGatEv = new Wild3World(32);
                wGatEv.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 60, 20, 40, maxBullets: 6) { Aim = 120 });
                var blurFoe = new Wild3Enemy("Slickster", 5000, 10, 10, 10, 10, eva: 999);
                var bGatEv = new Wild3Battle(0, wGatEv, [blurFoe], randomSeed: 17);
                wGatEv.Party[0].Fp = 100;
                int missGat = bGatEv.PartyRetailGatling(0, 0, requestedShots: 2);
                if (missGat != 0 || !bGatEv.LastAttackEvaded || blurFoe.Hp != 5000)
                    throw new InvalidOperationException($"Wave 14: Gatling must miss EVA>=999 target (dmg={missGat}, evaded={bGatEv.LastAttackEvaded}).");
                blurFoe.Status |= Wild3Status.Sleep;
                int hitGat = bGatEv.PartyRetailGatling(0, 0, requestedShots: 2);
                if (hitGat <= 0 || bGatEv.LastAttackEvaded)
                    throw new InvalidOperationException($"Wave 14: Gatling must hit incapacitated EVA>=999 target (dmg={hitGat}).");

                // 2. #44 Arcana Blocker nullifies Reflected Arcana bouncing back onto caster (0x0020D610..0x0020D690).
                var wRefAb = new Wild3World(32);
                wRefAb.Party.Add(new Wild3PartyMember("Gallows", 20, 600, 30, 10, 100) { ArcanaBlockerRank = 4 });
                var mirFoe = new Wild3Enemy("Mirror", 5000, 10, 10, 10, 10) { Reflecting = true };
                var bRefAb = new Wild3Battle(0, wRefAb, [mirFoe], randomSeed: 21);
                wRefAb.Party[0].Fp = 60;
                bRefAb.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Fire, power: 4);
                if (bRefAb.LastPartyArcanaReflectedDamage != 0 || !bRefAb.LastAttackBlockedByArcana || wRefAb.Party[0].Hp != 600)
                    throw new InvalidOperationException($"Wave 14: #44 Arcana Blocker must nullify reflected Arcana (dmg={bRefAb.LastPartyArcanaReflectedDamage}, blocked={bRefAb.LastAttackBlockedByArcana}, hp={wRefAb.Party[0].Hp}).");

                // 3. Elemental Gem (kind==4) bypasses +FP% scaling at 0x00213AC8 (0 FP == 100 FP damage).
                var wGem = new Wild3World(32);
                wGem.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 40, 20, 100));
                wGem.SetItemCount(100, 2);
                var bGem = new Wild3Battle(0, wGem, [new Wild3Enemy("Dummy", 50000, 10, 10, 10, 10, magicDefense: 20)], randomSeed: 23);
                wGem.Party[0].Fp = 0;
                int gem0 = bGem.PartyUseElementalGem(0, 100, 0);
                wGem.Party[0].Fp = 100;
                int gem100 = bGem.PartyUseElementalGem(0, 100, 0);
                if (gem0 <= 0 || gem100 != gem0)
                    throw new InvalidOperationException($"Wave 14: Elemental Gem (kind=4) must NOT scale with +FP% (fp0={gem0}, fp100={gem100}).");

                // 4. Incapacitation blocks PartyMystic, PartyDivide, PartySteal, PartyTransferFp, PartyEscape.
                var wInc14 = new Wild3World(32);
                wInc14.Party.Add(new Wild3PartyMember("Virginia", 20, 600, 40, 20, 40) { Status = Wild3Status.Sleep });
                wInc14.Party.Add(new Wild3PartyMember("Jet", 20, 600, 40, 20, 40));
                wInc14.SetItemCount(Wild3ItemIds.HealBerry, 2);
                var bInc14 = new Wild3Battle(0, wInc14, [new Wild3Enemy("Foe", 5000, 10, 10, 10, 10, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100)], randomSeed: 29);
                wInc14.Party[0].Fp = 100;
                if (bInc14.PartyMystic(0, Wild3ItemIds.HealBerry) != 0 || bInc14.PartyDivide(0) != 0 || bInc14.PartySteal(0, 0) != -1 || bInc14.PartyTransferFp(0, 1) || bInc14.PartyEscape(0))
                    throw new InvalidOperationException("Wave 14: Sleep incapacitation must block PartyMystic, PartyDivide, PartySteal, PartyTransferFp, and PartyEscape.");
            }

            // Wave 15: Golden Medium Awakening (+13 stat tier 0x0018D624), EffectiveBattleMaxHp (0x0018DD90 / 0x2870), Passive Migrant Seals (0x0018CEC0), & Remaining Incapacitation Gates (0x00154650).
            {
                var med15 = new Wild3MediumStatPercent[26];
                med15[2] = new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0);     // Moor Gault base (+30% ATT)
                med15[15] = new Wild3MediumStatPercent(50, 0, 0, 0, 0, 0, 0, 0);    // Moor Gault awakened (+50% ATT)
                med15[10] = new Wild3MediumStatPercent(0, 50, 0, 0, 0, 0, 25, 50);  // Zephyr (+50% DEF, +25% EVA, +50% HP)

                // 15A: Awakened Golden Medium (+13) applies in live Wild3Battle.
                var wBase = new Wild3World(2100);
                wBase.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 100, 30, 30, 6) { Aim = 200 });
                wBase.EquipMediumSlot(0, 0, 1); // Moor Gault -> tableIdx 2
                var bBase15 = new Wild3Battle(0, wBase, [new Wild3Enemy("Foe", 9999, 10, 0, 10, 0, reflex: 10, eva: 1)], randomSeed: 123, mediumStatBonuses: med15);
                wBase.Party[0].Fp = 0;
                int dmgBase15 = bBase15.PartyAttack(0, 0);

                var wGold = new Wild3World(2100);
                wGold.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 100, 30, 30, 6) { Aim = 200 });
                wGold.EquipMediumSlot(0, 0, 1); // Moor Gault -> tableIdx 2
                if (!wGold.TryVitalizeMediumPair(0, 2) || wGold.RetailAwakenedMediumMask != ((1 << 0) | (1 << 2)))
                    throw new InvalidOperationException($"Wave 15A: RetailAwakenedMediumMask mismatch: mask={wGold.RetailAwakenedMediumMask}.");
                var bGold15 = new Wild3Battle(0, wGold, [new Wild3Enemy("Foe", 9999, 10, 0, 10, 0, reflex: 10, eva: 1)], randomSeed: 123, mediumStatBonuses: med15);
                wGold.Party[0].Fp = 0;
                int dmgGold15 = bGold15.PartyAttack(0, 0);
                if (dmgGold15 <= dmgBase15)
                    throw new InvalidOperationException($"Wave 15A: Golden Moor Gault (+50% ATT) must deal more damage than base (+30% ATT): gold={dmgGold15} base={dmgBase15}.");

                // 15B: EffectiveBattleMaxHp (Zephyr +50% -> 1500) governs SOS threshold, Regeneration, Life Charge, and Revive Fruit.
                var wZeph15 = new Wild3World(2100);
                var vZeph = new Wild3PartyMember("Virginia", 25, 1000, 100, 30, 30, 6) { Aim = 200, Hp = 299 };
                vZeph.SosPowerBoostRank = 1;
                vZeph.RegenerationRank = 1;
                vZeph.LifeChargeRank = 1;
                wZeph15.Party.Add(vZeph);
                wZeph15.Party.Add(new Wild3PartyMember("Jet", 25, 1000, 80, 30, 30, 6));
                wZeph15.EquipMediumSlot(0, 0, 5); // Zephyr -> tableIdx 10 (+50% HP -> 1500)
                wZeph15.SetItemCount(Wild3ItemIds.ReviveFruit, 2);

                var bSosIn = new Wild3Battle(0, wZeph15, [new Wild3Enemy("Foe", 9999, 10, 0, 10, 0, reflex: 10, eva: 1)], randomSeed: 77, mediumStatBonuses: med15);
                vZeph.Fp = 0;
                int dmgSosIn = bSosIn.PartyAttack(0, 0); // Hp=299 < 1500*20/100 (300) -> SOS active!

                vZeph.Hp = 300;
                vZeph.Bullets = vZeph.MaxBullets;
                var bSosOut = new Wild3Battle(0, wZeph15, [new Wild3Enemy("Foe", 9999, 10, 0, 10, 0, reflex: 10, eva: 1)], randomSeed: 77, mediumStatBonuses: med15);
                vZeph.Fp = 0;
                int dmgSosOut = bSosOut.PartyAttack(0, 0); // Hp=300 >= 300 -> NOT SOS!
                if (dmgSosIn <= dmgSosOut)
                    throw new InvalidOperationException($"Wave 15B: Zephyr 1500 EffectiveMaxHp SOS threshold (300) must trigger at 299 HP: in={dmgSosIn} out={dmgSosOut}.");

                // #52 Life Charge (5% of 1500 = +75) + #41 Regeneration (10% of 1500 = +150) on Guard with Force Charge reaching 100 FP.
                vZeph.ForceChargeRank = 1;
                vZeph.Hp = 1000;
                vZeph.Fp = 95;
                bSosOut.PartyGuard(0); // +25 Force Charge hits 100 -> Regen (+150 -> 1150), then Life Charge (+75 -> 1225)!
                if (vZeph.Hp != 1225)
                    throw new InvalidOperationException($"Wave 15B: Zephyr Regen (+150) + Life Charge (+75) must heal 1000 -> 1225, got {vZeph.Hp}.");

                // Revive Fruit revives to 25% of 1500 = 375.
                vZeph.Hp = 0;
                int revHp15 = bSosOut.PartyUseItem(Wild3ItemIds.ReviveFruit, 0, userMember: 1);
                if (revHp15 != 375 || vZeph.Hp != 375)
                    throw new InvalidOperationException($"Wave 15B: Revive Fruit with Zephyr (+50% HP) must revive to 375 HP, got {revHp15}/{vZeph.Hp}.");

                // KoCount=1 (-20% -> 800): constructor clamp + post-battle VIT recovery (0x234A8C) uses 800, not 1000.
                var wKo15 = new Wild3World(2100);
                var mKo15 = new Wild3PartyMember("Clive", 20, 1000, 80, 30, 30, 6) { Hp = 1000, KoCount = 1, Vit = 50, Aim = 200 };
                wKo15.Party.Add(mKo15);
                var bKo15 = new Wild3Battle(0, wKo15, [new Wild3Enemy("Gob", 1, 10, 0, 10, 0, reflex: 1, eva: 1)], randomSeed: 11);
                if (mKo15.Hp != 800)
                    throw new InvalidOperationException($"Wave 15B: Battle start must clamp KoCount=1 HP to 800, got {mKo15.Hp}.");
                mKo15.Hp = 750;
                bKo15.PartyAttack(0, 0); // Victory -> VIT recovers 50 HP against effMax=800: ceil(50*100/800) = 6 VIT (5099/800=6), NOT 25 VIT!
                if (bKo15.Outcome != Wild3BattleOutcome.Victory || mKo15.Hp != 800 || mKo15.Vit != 44)
                    throw new InvalidOperationException($"Wave 15B: Post-battle VIT recovery with KoCount=1 must spend 6 VIT to reach 800 HP: hp={mKo15.Hp} vit={mKo15.Vit}.");

                // 15C: Passive Migrant Seals in inventory raise EffectiveMigrantLevel (0x0018CEC0).
                var wMig15 = new Wild3World(64) { EncounterGauge = 10 };
                wMig15.SetItemCount(Wild3ItemIds.MigrantSeal, 4); // 4 seals -> EffectiveMigrantLevel = 5
                if (wMig15.EffectiveMigrantLevel != 5 || wMig15.EvaluateEncounterTier(5) != Wild3EncounterTier.GreenFree
                    || wMig15.EvaluateEncounterTier(7) != Wild3EncounterTier.WhiteCancellable
                    || !wMig15.TryCancelEncounter(7) || wMig15.EncounterGauge != 8)
                    throw new InvalidOperationException($"Wave 15C: Passive Migrant Seals (4) must yield EffectiveMigrantLevel=5 and cancel Lv7 for 2 ECN: lvl={wMig15.EffectiveMigrantLevel} ecn={wMig15.EncounterGauge}.");

                // 15D: Remaining incapacitation gates (Paralysis blocks Guard/Focus/Wait/Reload/Items/Cards/Accelerator/FullGuard).
                var wInc15 = new Wild3World(64);
                var mInc15 = new Wild3PartyMember("Virginia", 20, 600, 60, 20, 40, 6) { Hp = 300, Bullets = 0, Status = Wild3Status.Paralysis, Luck = Wild3Luck.Normal };
                wInc15.Party.Add(mInc15);
                wInc15.SetItemCount(Wild3ItemIds.HealBerry, 2);
                wInc15.SetItemCount(Wild3ItemIds.LuckyCard, 2);
                wInc15.SetItemCount(Wild3ItemIds.GellaCard, 2);
                wInc15.SetItemCount(Wild3ItemIds.TinyFlower, 2);
                wInc15.SetItemCount(Wild3ItemIds.MiniCarrot, 2);
                var bInc15 = new Wild3Battle(0, wInc15, [new Wild3Enemy("Foe", 5000, 10, 10, 10, 10)], randomSeed: 31);
                mInc15.Fp = 50;
                bInc15.PartyGuard(0);
                if (bInc15.Turn != 0 || bInc15.PartyReload(0) || bInc15.PartyFocus(0) || bInc15.PartyWait(0)
                    || bInc15.PartyUseLuckyCard(0) || bInc15.PartyUseGellaCard(0) || bInc15.PartyUseTinyFlower(0)
                    || bInc15.PartyUseCarrot(0, Wild3ItemIds.MiniCarrot) || bInc15.PartyAccelerator(0) || bInc15.PartyFullGuard(0)
                    || bInc15.PartyUseItem(Wild3ItemIds.HealBerry, 0, userMember: 0) != 0)
                    throw new InvalidOperationException("Wave 15D: Paralysis must block Guard/Reload/Focus/Wait/Cards/TinyFlower/Carrot/Accelerator/FullGuard/UseItem.");
            }

            // Wave 16: Retail AimBoosted 200% (0x00207D58..0x00207DBC) & Medium ATT%/AIM% scaling base stats without ArmPower/ArmAim (0x0018D88C..0x0018DA38).
            {
                var eAim = new Wild3Enemy("Sniper", 500, 30, 10, 10, 10, aim: 60) { AimBoosted = true };
                if (eAim.EffectiveAim != 120)
                    throw new InvalidOperationException($"Wave 16: AimBoosted (0x26F6, 0x00207D58) must double AIM (60 -> 120), got {eAim.EffectiveAim}.");

                var med16 = new Wild3MediumStatPercent[12];
                med16[2] = new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0); // Moor Gault (+30% ATT)
                med16[5] = new Wild3MediumStatPercent(0, 0, 0, 0, 0, 30, 0, 0); // Stare Roe (+30% AIM)
                var m16 = new Wild3PartyMember("Virginia", 20, 800, 30, 150, 30, 6) { ArmPower = 50, Aim = 140, ArmAim = 40 };
                m16.EquippedMediumId = 1; // Moor Gault -> idx 2
                m16.MediumSlot1 = 10;     // Stare Roe -> idx 5
                var b16 = Wild3World.TotalMediumBonus(m16, med16);
                // Base ATT = 150 - 50 = 100 -> +30% = +30 (NOT 150*30%=45); Base AIM = 140 - 40 = 100 -> +30% = +30 (NOT 140*30%=42)
                if (b16.Atp != 30 || b16.Aim != 30)
                    throw new InvalidOperationException($"Wave 16: Medium ATT%/AIM% (0x0018D88C) must exclude ArmPower/ArmAim: atp={b16.Atp} aim={b16.Aim}.");
            }

            // Wave 17: SCUS_972.03 0x0021242C..0x00213EE8 live combat modifiers:
            // Enemy Shield (0x26F1) & Protect (0x26F3) 12/16 pre-DEF/MGR, Enemy MagicBoosted (0x26F2) +100% post-MGR,
            // Enemy Charged (0x26F0) + Active50/100 physical-only additive post-DEF, #37 SOS Power Boost physical-only, and HP-drain target-HP clamp.
            {
                // 1. Enemy Shield (0x26F1) cuts physical ATT*Power by 12/16 even when DEF=0 (Accelerator / DEF Null).
                var wSh0 = new Wild3World(16);
                wSh0.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 0, 100, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var eSh0 = new Wild3Enemy("Armordrake", 20000, 20, 0, 10, 10, eva: 0);
                var bSh0 = new Wild3Battle(0, wSh0, [eSh0], randomSeed: 1701);
                wSh0.Party[0].Fp = 0;
                int noShield = bSh0.PartyAttack(0, 0);

                var wSh1 = new Wild3World(16);
                wSh1.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 0, 100, 20, maxBullets: 6) { Drifter = 2, Aim = 100, Luck = Wild3Luck.Worst });
                var eSh1 = new Wild3Enemy("Armordrake", 20000, 20, 0, 10, 10, eva: 0) { DefenseBoosted = true };
                if (eSh1.EffectiveDefense != 0)
                    throw new InvalidOperationException($"Wave 17: Enemy Shield (0x26F1) must not alter EffectiveDefense: got {eSh1.EffectiveDefense}.");
                var bSh1 = new Wild3Battle(0, wSh1, [eSh1], randomSeed: 1701);
                wSh1.Party[0].Fp = 0;
                int withShield = bSh1.PartyAttack(0, 0);
                if (withShield != noShield * 3 / 4)
                    throw new InvalidOperationException($"Wave 17: Enemy Shield (0x0021242C) must scale ATT*Power by 12/16 even at DEF=0: noShield={noShield}, withShield={withShield}.");

                // 2. Enemy Protect (0x26F3) cuts magic/summon MAG*Power by 12/16 even when MGR=0.
                var wPr0 = new Wild3World(16);
                wPr0.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Magic = 100 });
                var ePr0 = new Wild3Enemy("MageFoe", 20000, 20, 10, 10, 10, magicDefense: 0);
                var bPr0 = new Wild3Battle(0, wPr0, [ePr0], randomSeed: 1702);
                wPr0.Party[0].Fp = 0;
                int noProt = bPr0.PartyArcana(0, 0, 0, Wild3Element.Fire);

                var wPr1 = new Wild3World(16);
                wPr1.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 0, 20, 20) { Magic = 100 });
                var ePr1 = new Wild3Enemy("MageFoe", 20000, 20, 10, 10, 10, magicDefense: 0) { MagicDefenseBoosted = true };
                var bPr1 = new Wild3Battle(0, wPr1, [ePr1], randomSeed: 1702);
                wPr1.Party[0].Fp = 0;
                int withProt = bPr1.PartyArcana(0, 0, 0, Wild3Element.Fire);
                if (withProt > noProt * 3 / 4 || withProt < noProt * 3 / 4 - 1)
                    throw new InvalidOperationException($"Wave 17: Enemy Protect (0x00212458) must scale MAG*Power by 12/16 even at MGR=0: noProt={noProt}, withProt={withProt}.");

                // 3. Enemy MagicBoosted (0x26F2) adds +100% post-MGR on EnemyMagicAttack; Charged (0x26F0) does NOT boost EnemyMagicAttack.
                var wEm = new Wild3World(16);
                wEm.Party.Add(new Wild3PartyMember("Virginia", 20, 5000, 0, 20, 40) { MagicDefense = 40, Eva = 0 });
                var eM0 = new Wild3Enemy("Caster", 5000, 40, 20, 10, 10, magic: 80, aim: 100);
                var eM1 = new Wild3Enemy("Caster", 5000, 40, 20, 10, 10, magic: 80, aim: 100) { MagicBoosted = true };
                var eM2 = new Wild3Enemy("Caster", 5000, 40, 20, 10, 10, magic: 80, aim: 100) { Charged = true };
                var bm0 = new Wild3Battle(0, wEm, [eM0], randomSeed: 1703); wEm.Party[0].Hp = 5000; wEm.Party[0].Fp = 0; int em0 = bm0.EnemyMagicAttack(0, 0);
                var bm1 = new Wild3Battle(0, wEm, [eM1], randomSeed: 1703); wEm.Party[0].Hp = 5000; wEm.Party[0].Fp = 0; int em1 = bm1.EnemyMagicAttack(0, 0);
                var bm2 = new Wild3Battle(0, wEm, [eM2], randomSeed: 1703); wEm.Party[0].Hp = 5000; wEm.Party[0].Fp = 0; int em2 = bm2.EnemyMagicAttack(0, 0);
                if (em0 <= 0 || em1 != em0 * 2 || em2 != em0)
                    throw new InvalidOperationException($"Wave 17: EnemyMagicAttack must double under MagicBoosted (0x26F2) and ignore Charged (0x26F0): em0={em0} em1={em1} em2={em2}.");

                // 4. Enemy Charged (0x26F0 +100%) + Active100 (0x26FD +100%) stack additively post-DEF to 3x on physical EnemyAttack.
                var eP0 = new Wild3Enemy("Brute", 5000, 100, 20, 10, 10, aim: 100);
                var eP1 = new Wild3Enemy("Brute", 5000, 100, 20, 10, 10, aim: 100) { Charged = true, ActiveBoostTurns100 = 3 };
                var bp0 = new Wild3Battle(0, wEm, [eP0], randomSeed: 1704); wEm.Party[0].Hp = 5000; wEm.Party[0].Fp = 0; int ep0 = bp0.EnemyAttack(0, 0);
                var bp1 = new Wild3Battle(0, wEm, [eP1], randomSeed: 1704); wEm.Party[0].Hp = 5000; wEm.Party[0].Fp = 0; int ep1 = bp1.EnemyAttack(0, 0);
                if (ep0 <= 0 || ep1 != ep0 * 3)
                    throw new InvalidOperationException($"Wave 17: Enemy Charged + Active100 must stack additively post-DEF to 3x (0x00213B88..0x00213C2C): ep0={ep0} ep1={ep1}.");

                // 5. #37 SOS Power Boost does NOT boost Guardian Summons in live combat (0x00213C3C: bnez $21).
                var wSu0 = new Wild3World(16);
                wSu0.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20) { Hp = 100, Magic = 80, EquippedMediumId = 1, Mtc = 3, MaxMtc = 3, SosPowerBoostRank = 0 });
                var wSu4 = new Wild3World(16);
                wSu4.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20) { Hp = 100, Magic = 80, EquippedMediumId = 1, Mtc = 3, MaxMtc = 3, SosPowerBoostRank = 4 });
                int su0 = new Wild3Battle(0, wSu0, [new Wild3Enemy("Dummy", 20000, 10, 10, 10, 10, magicDefense: 0)], randomSeed: 1705).PartySummonGuardian(0, 0);
                int su4 = new Wild3Battle(0, wSu4, [new Wild3Enemy("Dummy", 20000, 10, 10, 10, 10, magicDefense: 0)], randomSeed: 1705).PartySummonGuardian(0, 0);
                if (su0 <= 0 || su4 != su0)
                    throw new InvalidOperationException($"Wave 17: #37 SOS Power Boost must not boost Guardian Summons (0x00213C3C): su0={su0} su4={su4}.");

                // 6. Non-Undead HP drain clamps healed HP to target's pre-hit HP (SCUS_972.03 0x00213E70..0x00213E98).
                var wDr = new Wild3World(16);
                wDr.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20) { Hp = 100, Magic = 200 });
                var eLow = new Wild3Enemy("LowHp", 500, 10, 10, 10, 10, magicDefense: 0) { Hp = 12 };
                var bDr = new Wild3Battle(0, wDr, [eLow, new Wild3Enemy("Bystander", 5000, 10, 10, 10, 10)], randomSeed: 1706);
                int drDmg = bDr.PartyLifeDrain(0, 0, fpCost: 16);
                if (drDmg != 12 || wDr.Party[0].Hp != 112)
                    throw new InvalidOperationException($"Wave 17/27: PartyLifeDrain must clamp drained & healed HP to target's pre-hit HP 12 (0x00213E70/0x0015CE18): dmg={drDmg}, hp={wDr.Party[0].Hp}.");
            }

            // Wave 18: SCUS_972.03 Manual Action Order RFX clamping (0x00150A5C), Accelerator 10000 RFX (0x00150C58),
            // kind=4 Elemental Gem Protect/Zone/Mighty-Might exclusions (0x002113E0/0x00213704/0x00213BBC),
            // PartyHealArcanaOnEnemy retail Heal formula (0x00212068), and #146 Corpse Ring post-battle VIT skip (0x00234A24).
            {
                // 1. Manual Action Order clamps later party RFX to prev-1; Accelerator (10000) beats a 1500-RFX hasted boss.
                var w18 = new Wild3World(16);
                w18.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 20, 20, 6) { Rfx = 40 });
                w18.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 50, 20, 20, 6) { Rfx = 120 });
                w18.BattleManualActionOrder = true;
                var eFast = new Wild3Enemy("Ragu", 5000, 50, 20, 10, 10, reflex: 999) { SpeedBoosted = true }; // EffectiveReflex = 1498
                var b18 = new Wild3Battle(0, w18, [eFast], randomSeed: 1801);
                var ordBefore = b18.GetTurnOrder();
                if (ordBefore[0].IsParty || ordBefore[1].Index != 0 || ordBefore[1].Reflex != 40 || ordBefore[2].Index != 1 || ordBefore[2].Reflex != 39)
                    throw new InvalidOperationException($"Wave 18: Manual Action Order RFX clamp mismatch: {string.Join(", ", ordBefore.Select(x => $"{x.Name}:{x.Reflex}"))}.");
                w18.Party[1].Fp = 50; if (!b18.PartyAccelerator(1)) throw new InvalidOperationException("Wave 18: PartyAccelerator failed.");
                var ordAcc = b18.GetTurnOrder();
                if (!ordAcc[0].IsParty || ordAcc[0].Index != 1 || ordAcc[0].Reflex != 10000)
                    throw new InvalidOperationException($"Wave 18: Accelerator must override RFX to 10000 (0x00150C58) above 1498-RFX boss: got {ordAcc[0].Name}:{ordAcc[0].Reflex}.");

                // 2. Elemental Gem (kind=4) bypasses enemy Protect (0x26F3) and Elemental Field Zones (0x00213704).
                var wG18 = new Wild3World(16);
                wG18.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20, 6) { Magic = 100 });
                wG18.SetItemCount(100, 3); // Fire Gem x3
                var zActs18 = new Wild3ActionRecord[405];
                zActs18[366] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 0);
                var eG18 = new Wild3Enemy("Dummy", 20000, 10, 10, 10, 10, magicDefense: 20);
                var bG18 = new Wild3Battle(0, wG18, [eG18], actions: zActs18, randomSeed: 1802);
                int gBase = bG18.PartyUseElementalGem(0, 100, 0);
                eG18.MagicDefenseBoosted = true;
                int gProt = bG18.PartyUseElementalGem(0, 100, 0);
                bG18.ExecuteEnemyAction(0, 0, 366);
                int gZone = bG18.PartyUseElementalGem(0, 100, 0);
                if (bG18.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || gBase != 180 || gProt != 180 || gZone != 180)
                    throw new InvalidOperationException($"Wave 18: Elemental Gem (kind=4) must bypass Protect and Zones: base={gBase} prot={gProt} zone={gZone}.");

                // 3. PartyHealArcanaOnEnemy uses retail Heal (#31) formula ((MAG*3/2)*(80..119)/100), not placeholder Magic*4+40.
                var wHe = new Wild3World(16);
                wHe.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20, 6) { Magic = 100 });
                var eHe = new Wild3Enemy("Slime", 5000, 10, 10, 10, 10) { Hp = 100 };
                var bHe = new Wild3Battle(0, wHe, [eHe], randomSeed: 1803);
                int heAmt = bHe.PartyHealArcanaOnEnemy(0, 0, fpCost: 12);
                if (heAmt < 120 || heAmt > 179)
                    throw new InvalidOperationException($"Wave 18: PartyHealArcanaOnEnemy must use retail Heal (150 * 80..119% = 120..178): got {heAmt}.");

                // 4. Holding #146 Corpse Ring skips post-battle VIT recovery completely (SCUS_972.03 0x00234A24).
                var wCrV = new Wild3World(16);
                wCrV.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 200, 20, 6) { Hp = 1, Vit = 100, Aim = 100 });
                wCrV.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                var bCrV = new Wild3Battle(0, wCrV, [new Wild3Enemy("Imp", 10, 1, 0, 10, 10, eva: 0)], randomSeed: 1804);
                bCrV.PartyAttack(0, 0);
                if (bCrV.Outcome != Wild3BattleOutcome.Victory || wCrV.Party[0].Vit != 100 || bCrV.LastVitRecoveredHp != 0)
                    throw new InvalidOperationException($"Wave 18: #146 Corpse Ring must skip post-battle VIT recovery (0x00234A24): outcome={bCrV.Outcome} vit={wCrV.Party[0].Vit} rec={bCrV.LastVitRecoveredHp}.");
            }


            // Wave 19 retail SCUS_972.03 parity:
            // - GainForcePoints (0x001FD920..0x001FE1C8 + 0x0018D100): Sleep does NOT block FP gain (Fallen/Glass/Bronze5 do); reaching 100 FP with >=1 equipped Medium cures all statuses without #42 Restoration.
            // - #27 Auto-Reload (0x00214684..0x002149A4): rand() % 16 < rank*3 + Luck - 2, suppressed by incapacitation/vehicle (still runs on Counterattack 0x14==0x0A).
            // - Elemental physical EnemyAttack & EnemyMagicAttack (0x00210024/0x00213704..0x002138E4): elemental physical honors Zone+Ward (4/4 block -> +1 FP, no damage-taken FP); magic checks Glass before Ward and skips damage-taken FP on 4/4 block.
            // - SpecialFormula 21/22/25/31 (0x00211F28 -> 0x002131E8): apply target FP reduction, Elemental Zone/Ward, MagicBoosted/Charged, and skip foot Guard 0x2798.
            // - ApplyElementalHit (0x00213494..0x002137EC): Affinity runs before Elemental Field Zone; SF=33 Energy Buster includes #54 Luck Boost.
            {
                // 1. Sleep allows FP gain on incoming magic hit (0x1FD9B8 checks +0x2718 Fallen, not +0x2713 Sleep); 100 FP with Medium equipped cleanses statuses (0x1FE0FC/0x18D100).
                var wSlp = new Wild3World(64);
                var mSlp = new Wild3PartyMember("Virginia", 10, 1000, 30, 30, 10)
                    { Status = Wild3Status.Sleep, EquippedMediumId = 0 };
                var mNoMed = new Wild3PartyMember("Jet", 10, 1000, 30, 30, 10)
                    { Status = Wild3Status.Poison, EquippedMediumId = -1 };
                wSlp.Party.Add(mSlp);
                wSlp.Party.Add(mNoMed);
                var eSlp = new Wild3Enemy("Caster", 5000, 10, 5, 0, 0, magic: 40);
                var bSlp = new Wild3Battle(0, wSlp, [eSlp], randomSeed: 1901);
                mSlp.Fp = 20;
                int slpDmg = bSlp.EnemyMagicAttack(0, 0, actionPower: 2);
                if (slpDmg <= 0 || mSlp.Fp <= 20)
                    throw new InvalidOperationException($"Wave 19: Sleep must NOT block FP gain (0x001FD9B8 checks Fallen, not Sleep): dmg={slpDmg} fp={mSlp.Fp}.");
                // Reaching 100 FP from <100 with EquippedMediumId=0 cleanses Poison+Sleep even with RestorationRank=0.
                mSlp.Status = Wild3Status.Poison | Wild3Status.Amnesia;
                mSlp.Fp = 95;
                bSlp.PartyWait(0); // +12 FP -> 100 FP with Medium equipped -> clears all statuses!
                if (mSlp.Fp != 100 || mSlp.Status != Wild3Status.None)
                    throw new InvalidOperationException($"Wave 19: reaching 100 FP with Medium equipped must cleanse statuses (0x001FE0FC/0x0018D100): fp={mSlp.Fp} st={mSlp.Status}.");
                // Without any equipped Medium and without #42 Restoration, reaching 100 FP does NOT clear statuses.
                mNoMed.Fp = 95;
                bSlp.PartyWait(1);
                if (mNoMed.Fp != 100 || !mNoMed.Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException($"Wave 19: reaching 100 FP without Medium or #42 Restoration must preserve Poison: fp={mNoMed.Fp} st={mNoMed.Status}.");

                // 2. #27 Auto-Reload uses rand() % 16 < rank*3 + (Luck - 2) (at rank=4, Luck=Best -> threshold=14/16=87.5%, far above 14/32=43.75%)
                //    and is blocked by Confusion/incapacitation & vehicles (0x00214794..0x00214900).
                int arHits = 0;
                for (int seed = 0; seed < 80; seed++)
                {
                    var wAr = new Wild3World(64);
                    wAr.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 100, 50, 20, maxBullets: 2)
                        { Bullets = 1, Luck = Wild3Luck.Best, AutoReloadRank = 4 });
                    var bAr = new Wild3Battle(0, wAr, [new Wild3Enemy("Dummy", 5000, 10, 0, 0, 0, eva: 0)], randomSeed: seed);
                    bAr.PartyAttack(0, 0);
                    if (bAr.LastAutoReloadTriggered) arHits++;
                }
                if (arHits < 55)
                    throw new InvalidOperationException($"Wave 19: #27 Auto-Reload (0x00214928, rand()%16 < 14 = 87.5%) expected >=55/80 procs, got {arHits}/80.");
                // #27 Auto-Reload is suppressed in Sandcraft/Lombardia battles (0x002148F4).
                int arVehHits = 0;
                for (int seed = 0; seed < 30; seed++)
                {
                    var wArV = new Wild3World(64);
                    wArV.UnlockTransport(Wild3Transport.Sandcraft);
                    wArV.SetTransport(Wild3Transport.Sandcraft);
                    wArV.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 100, 50, 20, maxBullets: 2)
                        { Bullets = 1, Luck = Wild3Luck.Best, AutoReloadRank = 4 });
                    var bArV = new Wild3Battle(0, wArV, [new Wild3Enemy("Sandworm", 5000, 10, 0, 0, 0, eva: 0)], randomSeed: seed);
                    bArV.PartyAttack(0, 0);
                    if (bArV.LastAutoReloadTriggered) arVehHits++;
                }
                if (arVehHits != 0)
                    throw new InvalidOperationException($"Wave 19: #27 Auto-Reload must be suppressed in vehicle battles (0x002148F4): got {arVehHits}/30.");

                // 3. Elemental physical EnemyAttack honors Elemental Ward (4/4 nullifies -> LastAttackBlocked, +1 FP, no Counterattack)
                //    and EnemyMagicAttack skips damage-taken FP on 4/4 Elemental Ward block (0x2138E4/0x214B4C) & checks Glass before Ward.
                var wEp = new Wild3World(64);
                wEp.Party.Add(new Wild3PartyMember("Gallows", 10, 1000, 40, 20, 10)
                    { FireWardRank = 2, ElementalWardRank = 2, CounterRank = 4, Luck = Wild3Luck.Best });
                var bEp = new Wild3Battle(0, wEp, [new Wild3Enemy("FlameWolf", 5000, 100, 0, 0, 0, aim: 999, magic: 100)], randomSeed: 1903);
                wEp.Party[0].Fp = 10;
                int firePhys = bEp.EnemyAttack(0, 0, actionPower: 2, element: Wild3Element.Fire);
                if (firePhys != 0 || !bEp.LastAttackBlocked || wEp.Party[0].Fp != 11 || bEp.LastCounterDamage != 0)
                    throw new InvalidOperationException($"Wave 19: Elemental physical 4/4 Ward block (0x2138E4/0x214A5C) failed: dmg={firePhys} blk={bEp.LastAttackBlocked} fp={wEp.Party[0].Fp} cnt={bEp.LastCounterDamage}.");
                wEp.Party[0].Fp = 10;
                int fireMag = bEp.EnemyMagicAttack(0, 0, actionPower: 2, element: Wild3Element.Fire);
                if (fireMag != 0 || !bEp.LastAttackBlocked || wEp.Party[0].Fp != 10)
                    throw new InvalidOperationException($"Wave 19: Elemental magic 4/4 Ward block must skip damage-taken FP (0x2138E4/0x214B4C): dmg={fireMag} blk={bEp.LastAttackBlocked} fp={wEp.Party[0].Fp}.");

                // 4. SpecialFormula 21/22/25/31 (0x211F28 -> 0x2131E8): apply target FP reduction (100 FP = 50% dmg) and ignore foot Guard (0x2798).
                var sfActs19 = new Wild3ActionRecord[600];
                sfActs19[405] = new Wild3ActionRecord(0x01, 0, 0, 0, Flags0: 0x01, Flags1: 0x00, Kind: 1, NameId: 0, SpecialFormula: 21, TargetScope: 1); // Fire Leyline Cannon
                var wSf0 = new Wild3World(64);
                wSf0.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 10));
                var bSf0 = new Wild3Battle(0, wSf0, [new Wild3Enemy("EyeA", 5000, 10, 0, 0, 0, magic: 200), new Wild3Enemy("EyeB", 5000, 10, 0, 0, 0, magic: 200)], randomSeed: 1904, actions: sfActs19);
                wSf0.Party[0].Fp = 0;
                int sfDmgFp0 = bSf0.ExecuteEnemyAction(0, 0, 405);
                var wSf100 = new Wild3World(64);
                wSf100.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 10));
                var bSf100 = new Wild3Battle(0, wSf100, [new Wild3Enemy("EyeA", 5000, 10, 0, 0, 0, magic: 200), new Wild3Enemy("EyeB", 5000, 10, 0, 0, 0, magic: 200)], randomSeed: 1904, actions: sfActs19);
                wSf100.Party[0].Fp = 100;
                int sfDmgFp100 = bSf100.ExecuteEnemyAction(0, 0, 405);
                var wSfGuard = new Wild3World(64);
                wSfGuard.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 10));
                var bSfGuard = new Wild3Battle(0, wSfGuard, [new Wild3Enemy("EyeA", 5000, 10, 0, 0, 0, magic: 200), new Wild3Enemy("EyeB", 5000, 10, 0, 0, 0, magic: 200)], randomSeed: 1904, actions: sfActs19);
                bSfGuard.PartyGuard(0);
                wSfGuard.Party[0].Fp = 0;
                int sfDmgGuard = bSfGuard.ExecuteEnemyAction(0, 0, 405);
                if (sfDmgFp0 <= 0 || sfDmgFp100 != sfDmgFp0 / 2 || sfDmgGuard != sfDmgFp0)
                    throw new InvalidOperationException($"Wave 19: SF=21 (0x211F28 -> 0x2131E8) must apply FP reduction & skip foot Guard: fp0={sfDmgFp0} fp100={sfDmgFp100} guard={sfDmgGuard}.");
                // SF=21 with Fire element is nullified by FireWard(2)+ElementalWard(2).
                wSf0.Party[0].FireWardRank = 2;
                wSf0.Party[0].ElementalWardRank = 2;
                int sfBlocked = bSf0.ExecuteEnemyAction(0, 0, 405);
                if (sfBlocked != 0 || !bSf0.LastAttackBlocked)
                    throw new InvalidOperationException($"Wave 19: SF=21 with Fire element must be nullified by 4/4 Fire+Elemental Ward: dmg={sfBlocked} blk={bSf0.LastAttackBlocked}.");

                // 5. SF=33 Energy Buster (0x20F3A4) uses LuckTierOf(pm) including #54 Luck Boost (Worst(0) + LuckBoost(4) = tier 4 -> always resists rand(4) < 4).
                sfActs19[465] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x01, Flags1: 0x00, Kind: 0, NameId: 0, SpecialFormula: 33, ActionSubKind: 2, TargetScope: 1);
                var wEb = new Wild3World(64);
                wEb.Party.Add(new Wild3PartyMember("Virginia", 2, 1000, 40, 20, 10) { Experience = 500, Luck = Wild3Luck.Worst, LuckBoostRank = 4 });
                var bEb = new Wild3Battle(0, wEb, [new Wild3Enemy("Buster", 5000, 10, 0, 0, 0)], randomSeed: 1905, actions: sfActs19);
                bEb.ExecuteEnemyAction(0, 0, 465);
                if (wEb.Party[0].Experience != 500 || bEb.LastEnemyDrainedExp != 0)
                    throw new InvalidOperationException($"Wave 19: SF=33 Energy Buster must include #54 Luck Boost (Worst+4=Best resists): exp={wEb.Party[0].Experience} drained={bEb.LastEnemyDrainedExp}.");
            }


            // Wave 20 retail SCUS_972.03 parity:
            // - Vehicle battles skip Stage 1 Rare Drop (0x001FF398: 0x58E340 & 0x8018) and suppress #50 Gella Boost (0x0018EE48).
            // - PartyGuard #51 Force Charge & #52 Life Charge blocked by Confusion (0x00151714) and restricted to pilot slot 0 in vehicle battles (0x001516DC).
            // - DealVehicleDamage uses full enemy DEF (0x002158A8/0x0021701C) rather than DEF/2; PartyDraconicGunblaze triggers magic counters (incomingCategory=1, 0x002173D8).
            // - Fallback ARM Weight upgrade & RefundArmUpgrades do not mutate RFX (0x0029280C / 0x0018DFB0).
            {
                // 1. Sandcraft battle skips Stage 1 Rare Drop (0x1FF398) and suppresses #50 Gella Boost (0x18EE48).
                var wVehDrop = new Wild3World(64) { Gella = 0 };
                wVehDrop.UnlockTransport(Wild3Transport.Sandcraft);
                wVehDrop.SetTransport(Wild3Transport.Sandcraft);
                wVehDrop.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 100, 200, 20, maxBullets: 6) { GellaBoostRank = 4 });
                var eVehDrop = new Wild3Enemy("SandBeast", 10, 10, 0, gellaReward: 100, expReward: 10, eva: 0,
                    dropItemId: Wild3ItemIds.HealBerry, dropRate: 100, rareDropItemId: Wild3ItemIds.FullCarrot, rareDropRate: 100);
                var bVehDrop = new Wild3Battle(0, wVehDrop, [eVehDrop], randomSeed: 2001);
                bVehDrop.PartyAttack(0, 0);
                if (bVehDrop.Outcome != Wild3BattleOutcome.Victory
                    || bVehDrop.DroppedItems.Contains(Wild3ItemIds.FullCarrot)
                    || !bVehDrop.DroppedItems.Contains(Wild3ItemIds.HealBerry)
                    || bVehDrop.LastGainedGella != 100)
                    throw new InvalidOperationException($"Wave 20: Vehicle battle must skip Stage 1 Rare Drop (0x1FF398) and #50 Gella Boost (0x18EE48): drops=[{string.Join(",", bVehDrop.DroppedItems)}] gella={bVehDrop.LastGainedGella}.");

                // 2. PartyGuard #51 Force Charge & #52 Life Charge blocked by Confusion (0x151714) and restricted to pilot slot 0 in Sandcraft (0x1516DC).
                var wGc = new Wild3World(64);
                wGc.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 50, 20)
                    { Hp = 500, Status = Wild3Status.Confusion, ForceChargeRank = 1, LifeChargeRank = 4 });
                var bGc = new Wild3Battle(0, wGc, [new Wild3Enemy("Dummy", 5000, 10, 0, 0, 0)], randomSeed: 2002);
                wGc.Party[0].Fp = 10;
                wGc.Party[0].Bullets = 1;
                bGc.PartyGuard(0);
                if (wGc.Party[0].Fp != 10 || wGc.Party[0].Hp != 500 || wGc.Party[0].Bullets != 1)
                    throw new InvalidOperationException($"Wave 20: Confusion must block ARM reload, #51 Force Charge & #52 Life Charge on Guard (0x151714): fp={wGc.Party[0].Fp} hp={wGc.Party[0].Hp} bullets={wGc.Party[0].Bullets}.");

                var wGv = new Wild3World(64);
                wGv.UnlockTransport(Wild3Transport.Sandcraft);
                wGv.SetTransport(Wild3Transport.Sandcraft);
                wGv.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 50, 20) { Hp = 500, ForceChargeRank = 1, LifeChargeRank = 4 });
                wGv.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 50, 50, 20) { Hp = 500, ForceChargeRank = 1, LifeChargeRank = 4 });
                var bGv = new Wild3Battle(0, wGv, [new Wild3Enemy("SandBeast", 5000, 10, 0, 0, 0)], randomSeed: 2003);
                wGv.Party[0].Fp = 10; wGv.Party[1].Fp = 10;
                bGv.PartyGuard(0);
                bGv.PartyGuard(1);
                if (wGv.Party[0].Fp != 10 || wGv.Party[0].Hp != 500 || wGv.Party[1].Fp != 10 || wGv.Party[1].Hp != 500)
                    throw new InvalidOperationException($"Wave 20: Sandcraft Guard gives 0 FP and suppresses #51/#52 via 0x18ED30 on all crew: p0=({wGv.Party[0].Fp},{wGv.Party[0].Hp}) p1=({wGv.Party[1].Fp},{wGv.Party[1].Hp}).");

                // 3. PartyDraconicGunblaze (#117) triggers OnMagic (category 1) counter, NOT OnPhysical (category 0) (0x2173D8).
                var acts20 = new Wild3ActionRecord[500];
                acts20[200] = new Wild3ActionRecord(0, 0, 0, 2, Flags0: 0x01, Flags1: 0x00, Kind: 0, NameId: 0, SpecialFormula: 0, TargetScope: 1);
                var wDg = new Wild3World(64);
                wDg.UnlockTransport(Wild3Transport.Lombardia);
                wDg.SetTransport(Wild3Transport.Lombardia);
                wDg.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 80, 100, 20));
                var eDg = new Wild3Enemy("SkyDragon", 50000, 10, 10, 0, 0, magicDefense: 10)
                    { AiRules = [new Wild3MonsterAiRule(0, 200, 100, Wild3MonsterAiCondition.None, 0, 0, Wild3MonsterCounterKind.OnMagic, 100, 0)] };
                var bDg = new Wild3Battle(0, wDg, [eDg], randomSeed: 2004, actions: acts20);
                wDg.Party[0].Fp = 100;
                int dgDmg = bDg.PartyDraconicGunblaze(0, 50);
                if (dgDmg <= 0 || bDg.LastEnemyCounterActionId != 200)
                    throw new InvalidOperationException($"Wave 20: #117 Draconic Gunblaze must trigger OnMagic counter (0x2173D8): dmg={dgDmg} cnt={bDg.LastEnemyCounterActionId}.");

                // 4. Fallback ARM Weight upgrade & RefundArmUpgrades must preserve RFX (0x29280C / 0x18DFB0).
                var wWgt = new Wild3World(64) { Gella = 5000 };
                wWgt.Party.Add(new Wild3PartyMember("Clive", 10, 500, 30, 30, 20) { Rfx = 42 });
                wWgt.UpgradeArmStat(0, Wild3ArmStat.Weight);
                int rfxAfterWgt = wWgt.Party[0].Rfx;
                wWgt.RefundArmUpgrades(0);
                if (rfxAfterWgt != 42 || wWgt.Party[0].Rfx != 42)
                    throw new InvalidOperationException($"Wave 20: ARM Weight upgrade/refund must not modify RFX (0x29280C): after={rfxAfterWgt} refunded={wWgt.Party[0].Rfx}.");
            }

            
            // Wave 21 SCUS_972.03 parity:
            // 1. DebuffBits & 0x0100 (#407 Thumbing) applies timed AIM Down (+0x2706, 0x20ADCC) and does NOT erase party buffs (only #772 Eraser does).
            // 2. All 8 party stat debuffs are timed 3..6 turns (0x206B90), clear opposite buffs (0x20AA54..0x20AE98), and tick down unconditionally even under Permanence (0x2058D8..0x2059F8).
            // 3. Party buff spells clear opposite party debuffs; enemy debuff spells clear opposite enemy buffs.
            // 4. SF=3 (0x210780) caps at min(HP/2, caster.MAG*20) and both SF=3 & SF=19 (0x2114C0) route through 0x2131E8 (target FP reduction, Elemental Zone/Ward, MagicBoosted).
            {
                var w21Acts = new Wild3ActionRecord[800];
                w21Acts[407] = new Wild3ActionRecord(0, 0, 0, 2, Flags0: 0, Flags1: 0, Kind: 0, NameId: 407, SpecialFormula: 0, ActionSubKind: 0, DebuffBits: 0x0100, TargetScope: 1); // Thumbing (AIM Down)
                w21Acts[759] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 759, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0020, TargetScope: 1); // Slow
                w21Acts[765] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 765, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0002, TargetScope: 1); // Fragile
                w21Acts[773] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x01, Flags1: 0x01, Kind: 1, NameId: 773, SpecialFormula: 3, ActionSubKind: 0, TargetScope: 1); // Grav (SF=3)
                w21Acts[423] = new Wild3ActionRecord(0x0001, 0, 0, 0, Flags0: 0x01, Flags1: 0, Kind: 1, NameId: 423, SpecialFormula: 19, ActionSubKind: 0, TargetScope: 1); // Outer World (SF=19, Fire)

                var w21 = new Wild3World(256);
                w21.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 40, 20, 30, 8) { Fp = 100, Luck = Wild3Luck.Normal });
                var e21 = new Wild3Enemy("Tester", 2000, 20, 10, 10, 10, magic: 10, magicDefense: 10, reflex: 10);
                var b21 = new Wild3Battle(1, w21, [e21], randomSeed: 7, actions: w21Acts);

                // (1) #407 Thumbing sets AIM Down (0x0100) without erasing Shield/Permanence
                b21.PartyShieldArcana(0, fpCost: 0);
                b21.PartyPermanenceArcana(0, 0, fpCost: 0);
                b21.ExecuteEnemyAction(0, 0, 407);
                if (b21.LastEnemyErasedPartyBuffs || !b21.IsPartyAimHalved(0) || !b21.PartyShielded)
                    throw new InvalidOperationException("Wave 21: #407 Thumbing (DebuffBits & 0x0100) must apply AIM Down without erasing buffs.");

                // (2) Fragile clears Shield and ticks down unconditionally even while Permanence keeps other buffs active
                b21.PartyTurbulenceArcana(0, 0, fpCost: 0);
                b21.ExecuteEnemyAction(0, 0, 765);
                if (!b21.IsPartyFragile(0) || b21.PartyShielded)
                    throw new InvalidOperationException("Wave 21: Fragile (0x0002) must clear Shield (+0x26F1).");
                for (int turn = 0; turn < 6; turn++)
                    b21.TickBuffDurations(0);
                if (b21.IsPartyFragile(0) || b21.IsPartyAimHalved(0) || !b21.IsMemberTurbulent(0))
                    throw new InvalidOperationException("Wave 21: Party debuffs must expire in <=6 turns even under Permanence while Turbulence stays locked.");

                // (3) Shield clears Fragile; PartyFragileArcana clears enemy DefenseBoosted
                b21.ExecuteEnemyAction(0, 0, 765);
                b21.PartyShieldArcana(0, fpCost: 0);
                if (b21.IsPartyFragile(0) || !b21.PartyShielded)
                    throw new InvalidOperationException("Wave 21: PartyShieldArcana must clear Fragile debuff.");
                e21.DefenseBoosted = true;
                b21.PartyFragileArcana(0, 0, fpCost: 0);
                if (!e21.DefenseHalved || e21.DefenseBoosted)
                    throw new InvalidOperationException("Wave 21: PartyFragileArcana must clear enemy DefenseBoosted.");

                // (4) SF=3 caps at caster.MAG*20 (10*20=200 < 500) AND applies target FP reduction (100/(100+100)=50% -> 100 dmg)
                w21.Party[0].Hp = 1000;
                w21.Party[0].Fp = 100;
                int sf3Dmg = b21.ExecuteEnemyAction(0, 0, 773);
                if (sf3Dmg != 100)
                    throw new InvalidOperationException($"Wave 21: SF=3 must cap at MAG*20 (200) and apply FP 100/(100+100) -> 100 dmg, got {sf3Dmg}.");

                // (5) SF=19 routes through Elemental Ward (4/4 Fire Ward blocks Fire SF=19 completely)
                w21.Party[0].Hp = 800;
                w21.Party[0].Fp = 0;
                w21.Party[0].FireWardRank = 4;
                int sf19Dmg = b21.ExecuteEnemyAction(0, 0, 423);
                if (sf19Dmg != 0 || !b21.LastAttackBlocked || w21.Party[0].Hp != 800)
                    throw new InvalidOperationException($"Wave 21: SF=19 must route through Elemental Ward (4/4 blocks), got dmg={sf19Dmg} blocked={b21.LastAttackBlocked}.");
            }


            // Wave 22 SCUS_972.03 parity:
            // 1. Sandcraft Wait grants +12 FP (0x215814), NOT +20 FP.
            // 2. No non-retail Enraged (+25% ATT/MAG at HP <= 25%) damage boost on bosses (0x208150..0x208284).
            // 3. EnemyMagicAttack uses actor.EffectiveMagic (0x212A54/0x212B48) rather than Math.Max(MAG, ATT) when Magic > 0.
            // 4. Lombardia Guard reduces damage by -20%/guard (0x217B84) and #113 Epidermal Shell halves incoming damage (0x217BD8).
            // 5. Sandcraft #98 Harpoon inflicts retail EVA Down (0x215860) and vehicle buffs clear opposite debuffs.
            {
                // (1) Sandcraft Wait +12 FP
                var w22 = new Wild3World(256);
                w22.UnlockTransport(Wild3Transport.Sandcraft);
                w22.SetTransport(Wild3Transport.Sandcraft);
                w22.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 10 });
                var e22 = new Wild3Enemy("Boss", 2000, 100, 20, 10, 10, magic: 20, magicDefense: 10, reflex: 10);
                var b22Wait = new Wild3Battle(1, w22, [e22], randomSeed: 42);
                w22.Party[0].Fp = 10;
                if (!b22Wait.PartyWait(0) || w22.Party[0].Fp != 22)
                    throw new InvalidOperationException($"Wave 22: Sandcraft Wait (0x215814) must grant +12 FP, got {w22.Party[0].Fp}.");

                // (2) Boss at <=25% HP deals identical physical damage to full-HP boss with same seed (no non-retail Enraged * 5/4)
                var w22Full = new Wild3World(256);
                w22Full.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 0 });
                var e22Full = new Wild3Enemy("Boss", 2000, 100, 20, 10, 10, magic: 20, magicDefense: 10, reflex: 10);
                var b22Full = new Wild3Battle(1, w22Full, [e22Full], randomSeed: 99, isBossBattle: true);
                int dmgFull = b22Full.EnemyAttack(0, 0);

                var w22Low = new Wild3World(256);
                w22Low.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 0 });
                var e22Low = new Wild3Enemy("Boss", 2000, 100, 20, 10, 10, magic: 20, magicDefense: 10, reflex: 10) { Hp = 400 };
                var b22Low = new Wild3Battle(1, w22Low, [e22Low], randomSeed: 99, isBossBattle: true);
                int dmgLow = b22Low.EnemyAttack(0, 0);
                if (dmgFull != dmgLow)
                    throw new InvalidOperationException($"Wave 22: Boss below 25% HP must not get non-retail Enraged +25% boost: full={dmgFull}, low={dmgLow}.");

                // (3) EnemyMagicAttack uses EffectiveMagic (20), NOT high Attack (100)
                var w22Mag = new Wild3World(256);
                w22Mag.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 0 });
                var e22MagA = new Wild3Enemy("MageA", 500, 100, 20, 10, 10, magic: 20);
                var e22MagB = new Wild3Enemy("MageB", 500, 20, 20, 10, 10, magic: 20);
                int magA = new Wild3Battle(1, w22Mag, [e22MagA], randomSeed: 77).EnemyMagicAttack(0, 0);
                w22Mag.Party[0].Hp = 2000; w22Mag.Party[0].Fp = 0;
                int magB = new Wild3Battle(1, w22Mag, [e22MagB], randomSeed: 77).EnemyMagicAttack(0, 0);
                if (magA != magB)
                    throw new InvalidOperationException($"Wave 22: EnemyMagicAttack must use MAG only (0x212A54), not ATT: att100={magA}, att20={magB}.");

                // (4) Lombardia Guard (-20%) & #113 Epidermal Shell (/2)
                if (Wild3Battle.RetailLombardiaGuardDamage(1000, 1) != 800 || Wild3Battle.RetailLombardiaGuardDamage(1000, 2) != 600 || Wild3Battle.RetailLombardiaGuardDamage(1000, 5) != 0)
                    throw new InvalidOperationException("Wave 22: RetailLombardiaGuardDamage (0x217B84) mismatch.");
                var w22Lom = new Wild3World(256);
                w22Lom.UnlockTransport(Wild3Transport.Lombardia);
                w22Lom.SetTransport(Wild3Transport.Lombardia);
                w22Lom.Party.Add(new Wild3PartyMember("Virginia", 20, 5000, 40, 10, 10, 8) { Fp = 0 });
                var e22Lom1 = new Wild3Enemy("SkyFoe", 5000, 200, 20, 10, 10);
                var b22LomBase = new Wild3Battle(1, w22Lom, [e22Lom1], randomSeed: 55);
                w22Lom.Party[0].Fp = 0;
                int lomBase = b22LomBase.EnemyAttack(0, 0);
                w22Lom.Party[0].Hp = 5000; w22Lom.Party[0].Fp = 0;
                var e22Lom2 = new Wild3Enemy("SkyFoe", 5000, 200, 20, 10, 10);
                var b22LomShell = new Wild3Battle(1, w22Lom, [e22Lom2], randomSeed: 55);
                w22Lom.Party[0].Fp = 50;
                b22LomShell.ExecuteVehicleAction(0, 113, 0); // #113 Epidermal Shell (/2)
                w22Lom.Party[0].Fp = 0;
                int lomShell = b22LomShell.EnemyAttack(0, 0);
                if (lomBase <= 0 || lomShell != lomBase / 2)
                    throw new InvalidOperationException($"Wave 22: Lombardia #113 (0x217BD8) must halve damage: base={lomBase}, shell={lomShell}.");

                // (5) Sandcraft #98 Harpoon inflicts EVA Down (0x215860)
                var w22Sc = new Wild3World(256);
                w22Sc.UnlockTransport(Wild3Transport.Sandcraft);
                w22Sc.SetTransport(Wild3Transport.Sandcraft);
                w22Sc.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 100 });
                var e22Sc = new Wild3Enemy("SandFoe", 5000, 50, 20, 10, 10) { EvaBoosted = true };
                var b22Sc = new Wild3Battle(1, w22Sc, [e22Sc], randomSeed: 33);
                w22Sc.Party[0].Fp = 100;
                b22Sc.ExecuteVehicleAction(0, 95, 0);
                if (!e22Sc.EvaHalved || e22Sc.EvaBoosted)
                    throw new InvalidOperationException("Wave 22: Sandcraft #95 Flash Bomb (0x215860) must inflict EVA Down and clear EvaBoosted.");
            }


            // Wave 23 SCUS_972.03 parity:
            // 1. Party Reflect (+0x26F8) persists across multiple enemy spells (0x14D9F8), runs before #44 Arcana Blocker, applies enemy elemental affinities on bounce, expires in 3..6 turns (0x205830), and is locked by Permanence.
            // 2. Enemy temporary #775 Reflect persists across bounces and expires in 3..6 end-of-round ticks.
            // 3. Confused party member cannot enter Guard (+0x2798 at 0x14FF74) and cannot cast Escape Arcana (0x20E908).
            // 4. #62 Synchronizer is blocked in Lombardia/Sandcraft battles (0x20E270).
            {
                var w23 = new Wild3World(256);
                w23.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 100, ArcanaBlockerRank = 4, Luck = Wild3Luck.Normal });
                var fireAbsorbFoe = new Wild3Enemy("Ifrit", 2000, 30, 10, 10, 10, magic: 60, magicDefense: 5,
                    affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Absorb));
                var b23 = new Wild3Battle(1, w23, [fireAbsorbFoe], randomSeed: 23);
                w23.Party[0].Fp = 100;
                if (!b23.PartyReflectArcana(0, 0, fpCost: 0))
                    throw new InvalidOperationException("Wave 23: PartyReflectArcana failed.");
                // Reflect runs BEFORE #44 Arcana Blocker (100 FP, rank 4) and persists after bounce #1 and #2
                fireAbsorbFoe.Hp = 1000;
                int hit1 = b23.EnemyMagicAttack(0, 0, actionPower: 3, element: Wild3Element.Fire);
                if (hit1 != 0 || b23.LastAttackBlockedByArcana || !b23.IsMemberReflecting(0) || fireAbsorbFoe.Hp <= 1000)
                    throw new InvalidOperationException($"Wave 23: Reflect must precede Arcana Blocker, persist, and heal Fire-Absorb caster: hit={hit1} blk={b23.LastAttackBlockedByArcana} refl={b23.IsMemberReflecting(0)} foeHp={fireAbsorbFoe.Hp}.");
                int hit2 = b23.EnemyMagicAttack(0, 0, actionPower: 3, element: Wild3Element.Ice);
                if (hit2 != 0 || !b23.IsMemberReflecting(0) || b23.LastReflectedDamage <= 0)
                    throw new InvalidOperationException("Wave 23: Party Reflect must bounce a second spell without expiring on first hit.");
                // Permanence locks Reflect across 6 ticks; without Permanence it expires in <=6 ticks
                b23.PartyPermanenceArcana(0, 0, fpCost: 0);
                for (int t = 0; t < 6; t++) b23.TickBuffDurations(0);
                if (!b23.IsMemberReflecting(0))
                    throw new InvalidOperationException("Wave 23: Permanence must keep Reflect (+0x26F8) locked across 6 turns.");
                b23.PartyEraserAllyArcana(0, 0, fpCost: 0);
                b23.PartyReflectArcana(0, 0, fpCost: 0);
                for (int t = 0; t < 6; t++) b23.TickBuffDurations(0);
                if (b23.IsMemberReflecting(0))
                    throw new InvalidOperationException("Wave 23: Party Reflect must expire within 6 turns without Permanence (0x205830).");

                // Enemy temporary #775 Reflect persists across bounces and expires within 6 rounds
                var acts23 = new Wild3ActionRecord[800];
                acts23[775] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0, Kind: 1, NameId: 775, SpecialFormula: 0, ActionSubKind: 3, BuffBits: 0x0080, TargetScope: 2);
                var e23Ref = new Wild3Enemy("Reflector", 2000, 30, 10, 10, 10, magic: 40);
                var b23E = new Wild3Battle(1, w23, [e23Ref], randomSeed: 24, actions: acts23);
                b23E.ExecuteEnemyAction(0, 0, 775);
                if (!e23Ref.Reflecting || e23Ref.ReflectTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Wave 23: Enemy #775 Reflect must roll 3..6 turns, got refl={e23Ref.Reflecting} turns={e23Ref.ReflectTurns}.");
                w23.Party[0].Fp = 100;
                b23E.PartyArcana(0, 0, 10, Wild3Element.Fire);
                if (!e23Ref.Reflecting)
                    throw new InvalidOperationException("Wave 23: Enemy #775 Reflect must persist after bouncing a single spell.");
                for (int r = 0; r < 6; r++) b23E.TickEndOfRoundStatusDurations();
                if (e23Ref.Reflecting)
                    throw new InvalidOperationException("Wave 23: Enemy temporary #775 Reflect must expire after <=6 rounds.");

                // Confused Drifter cannot enter Guard (+0x2798 at 0x14FF74) or cast Escape Arcana (0x20E908)
                var w23C = new Wild3World(256);
                w23C.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 50, Status = Wild3Status.Confusion });
                var b23C = new Wild3Battle(1, w23C, [new Wild3Enemy("Foe", 1000, 100, 10, 10, 10)], randomSeed: 25);
                b23C.PartyGuard(0);
                if (b23C.IsMemberGuarding(0))
                    throw new InvalidOperationException("Wave 23: Confused party member must not enter Guard (+0x2798 at 0x14FF74).");
                var escRes = b23C.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Escape, "Escape", 12, Wild3Element.None, true), 0);
                if (escRes.Succeeded || b23C.Outcome == Wild3BattleOutcome.Escaped)
                    throw new InvalidOperationException("Wave 23: Confused party member must not succeed at Escape Arcana (0x20E908).");

                // #62 Synchronizer blocked in Lombardia battles (0x20E270)
                var w23V = new Wild3World(256);
                w23V.UnlockTransport(Wild3Transport.Lombardia);
                w23V.SetTransport(Wild3Transport.Lombardia);
                w23V.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 40, 20, 30, 8) { Fp = 100 });
                var b23V = new Wild3Battle(1, w23V, [new Wild3Enemy("SkyFoe", 2000, 50, 10, 10, 10)], randomSeed: 26);
                w23V.Party[0].Fp = 100;
                if (b23V.PartySynchronizerArcana(0, 0, fpCost: 48))
                    throw new InvalidOperationException("Wave 23: #62 Synchronizer must be blocked in Lombardia battles (0x20E270).");
            }

            // Wave 24 SCUS_972.03 parity:
            // 1. Timed Enemy StartBuffs (0x16FAB4..0x16FC94), timed enemy buffs/debuffs/Curse (0x20572C..0x2059F4), & persistent timed ATT+ (0x213B88).
            // 2. Retail Reflect gate: Kind==1 && (ActionSubKind & 0x04) == 0 (0x14D8AC..0x14D938), PartyExtension Reflect/MagicImmune, & M#186 Scarecrow random-target Reflect (0x14DA78).
            // 3. Dungeon Black Box F#150 encounter injection (0x1F7370..0x1F73DC) & V[107]=Party[0].Level recording (0x1B6FC0).
            {
                var w24 = new Wild3World(2000);
                w24.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 100, 30, 60) { Fp = 100, Magic = 90, Bullets = 8, MaxBullets = 8 });
                var e24 = new Wild3Enemy("TimedBoss", 5000, 80, 30, 100, 100, magic: 80, magicDefense: 20)
                {
                    StartBuffs = Wild3MonsterStartBuffs.AttackUp | Wild3MonsterStartBuffs.DefenseUp | Wild3MonsterStartBuffs.StatusLock,
                };
                var b24 = new Wild3Battle(1, w24, [e24], randomSeed: 40);
                if (!e24.Charged || e24.ChargedTurns is < 3 or > 6 || !e24.DefenseBoosted || e24.DefenseBoostedTurns is < 3 or > 6 || !e24.StatusLocked || e24.StatusLockedTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Wave 24: Enemy StartBuffs must roll 3..6 turns (0x16FAB4): chg={e24.ChargedTurns} def={e24.DefenseBoostedTurns} lock={e24.StatusLockedTurns}.");
                // Timed retail ATT+ (+0x26F0) must NOT be consumed by a single EnemyAttack (0x213B88).
                b24.EnemyAttack(0, 0);
                if (!e24.Charged || e24.ChargedTurns < 3)
                    throw new InvalidOperationException($"Wave 24: Timed retail ATT+ must persist across attacks (0x213B88): chg={e24.Charged} turns={e24.ChargedTurns}.");
                for (int r = 0; r < 6; r++) b24.TickEndOfRoundStatusDurations();
                if (e24.Charged || e24.DefenseBoosted || e24.StatusLocked)
                    throw new InvalidOperationException($"Wave 24: Timed enemy StartBuffs must expire within 6 rounds (0x20572C): chg={e24.Charged} def={e24.DefenseBoosted} lock={e24.StatusLocked}.");

                // Timed enemy debuffs (Fragile + Curse) roll 3..6 turns and expire via TickEndOfRoundStatusDurations (0x2058D8..0x2059F4).
                w24.Party[0].Fp = 100;
                if (!b24.PartyFragileArcana(0, 0, fpCost: 6) || e24.DefenseHalvedTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Wave 24: PartyFragileArcana must roll 3..6 turn debuff timer, got {e24.DefenseHalvedTurns}.");
                if (!b24.PartyCurseArcana(0, 0, fpCost: 48) || e24.CursedTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Wave 24: PartyCurseArcana must roll 3..6 turn timer (0x2059D8), got {e24.CursedTurns}.");
                for (int r = 0; r < 6; r++) b24.TickEndOfRoundStatusDurations();
                if (e24.DefenseHalved || e24.Cursed)
                    throw new InvalidOperationException($"Wave 24: Enemy debuffs/Curse must expire within 6 rounds: def={e24.DefenseHalved} curse={e24.Cursed}.");

                // Enemy magic Reflect gate (0x14D8AC..0x14D938): Kind==1 Arcana (#761) reflects; Kind==2 monster skill (#228) & #515 Arcana Disaster (ActionSubKind=6, bit 0x04) bypass Reflect!
                var act24 = new Wild3ActionRecord[800];
                act24[761] = new Wild3ActionRecord(0x01, 0, 0, 3, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1); // Kind=1 reflectable Arcana
                act24[228] = new Wild3ActionRecord(0x01, 0, 0, 3, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1); // Kind=2 monster skill -> bypasses Reflect
                act24[515] = new Wild3ActionRecord(0x00, 0, 0, 4, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 6, TargetScope: 1); // #515 Arcana Disaster (+0x0A & 0x04) -> bypasses Reflect
                if (!act24[761].IsReflectable || act24[228].IsReflectable || act24[515].IsReflectable)
                    throw new InvalidOperationException("Wave 24: Wild3ActionRecord.IsReflectable mismatch for #761/#228/#515.");

                var w24R = new Wild3World(2000);
                w24R.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 100, 30, 60) { Fp = 100, Magic = 90 });
                var casterFoe = new Wild3Enemy("Mage", 4000, 40, 20, 10, 10, magic: 90, magicDefense: 10)
                {
                    ActionIds = [761], Actions = ["Cremate"],
                    AiRules = [new Wild3MonsterAiRule(0, 761, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b24R = new Wild3Battle(1, w24R, [casterFoe], randomSeed: 41, actions: act24);
                b24R.PartyReflectArcana(0, 0, fpCost: 25);
                int hpBefore761 = w24R.Party[0].Hp;
                b24R.EnemyTakeTurn(0, 0);
                if (w24R.Party[0].Hp != hpBefore761 || b24R.LastReflectedDamage <= 0)
                    throw new InvalidOperationException($"Wave 24: Enemy Kind==1 Arcana #761 must bounce off party Reflect: hp={w24R.Party[0].Hp} refl={b24R.LastReflectedDamage}.");
                // Kind==2 monster skill #228 bypasses party Reflect
                casterFoe.AiRules = [new Wild3MonsterAiRule(0, 228, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)];
                int dmg228 = b24R.EnemyTakeTurn(0, 0);
                if (dmg228 <= 0 || b24R.LastReflectedDamage != 0)
                    throw new InvalidOperationException($"Wave 24: Enemy Kind==2 monster skill #228 must bypass party Reflect (0x14D8BC): dmg={dmg228} refl={b24R.LastReflectedDamage}.");
                // #515 Arcana Disaster (+0x0A & 0x04) bypasses party Reflect
                casterFoe.AiRules = [new Wild3MonsterAiRule(0, 515, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)];
                int dmg515 = b24R.EnemyTakeTurn(0, 0);
                if (dmg515 <= 0 || b24R.LastReflectedDamage != 0)
                    throw new InvalidOperationException($"Wave 24: Enemy #515 Arcana Disaster (+0x0A & 0x04) must bypass party Reflect (0x14D92C): dmg={dmg515} refl={b24R.LastReflectedDamage}.");

                // PartyExtension reflects off reflecting enemies (0x14D95C) & skips IsMagicImmune enemies
                var w24E = new Wild3World(2000);
                w24E.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 100, 30, 60) { Fp = 100, Magic = 90 });
                var reflFoe = new Wild3Enemy("ReflectFoe", 4000, 40, 20, 10, 10, magicDefense: 10) { TraitFlags = Wild3MonsterTraits.InnateReflect };
                var immFoe = new Wild3Enemy("ImmuneFoe", 4000, 40, 20, 10, 10, magicDefense: 10) { TraitFlags = Wild3MonsterTraits.MagicImmune };
                var b24E = new Wild3Battle(1, w24E, [reflFoe, immFoe], randomSeed: 42);
                int extDealt = b24E.PartyExtension(0, fpCost: 25);
                if (extDealt != 0 || b24E.LastPartyArcanaReflectedDamage <= 0 || immFoe.Hp != 4000 || reflFoe.Hp != 4000)
                    throw new InvalidOperationException($"Wave 24: PartyExtension must bounce off Reflect and nullify on MagicImmune: dealt={extDealt} refl={b24E.LastPartyArcanaReflectedDamage} immHp={immFoe.Hp}.");

                // M#186 Scarecrow (0xBA) random-target Reflect (0x14DA78..0x14DBA8): hits both party AND enemy targets across repeated casts.
                var w24S = new Wild3World(2000);
                w24S.Party.Add(new Wild3PartyMember("Virginia", 25, 5000, 100, 30, 60) { Fp = 100, Magic = 90 });
                var scarecrow = new Wild3Enemy("Scarecrow", 9000, 40, 20, 10, 10, magicDefense: 10, monsterId: 186) { TraitFlags = Wild3MonsterTraits.InnateReflect };
                var b24S = new Wild3Battle(1, w24S, [scarecrow], randomSeed: 43);
                bool hitParty = false, hitEnemy = false;
                for (int k = 0; k < 20; k++)
                {
                    w24S.Party[0].Fp = 100;
                    w24S.Party[0].Hp = 5000;
                    scarecrow.Hp = 9000;
                    b24S.PartyArcana(0, 0, fpCost: 16);
                    if (b24S.LastReflectedTargetWasEnemy) hitEnemy = true; else hitParty = true;
                }
                if (!hitParty || !hitEnemy)
                    throw new InvalidOperationException($"Wave 24: M#186 Scarecrow Reflect must redirect randomly across party & enemies (0x14DA78): hitParty={hitParty} hitEnemy={hitEnemy}.");

                // Dungeon Black Box F#150 encounter injection (0x1F7370..0x1F73DC) & V[107]=Party[0].Level recording (0x1B6FC0).
                var wBb = new Wild3World(2000);
                wBb.Party.Add(new Wild3PartyMember("Virginia", 18, 1000, 50, 20, 40));
                var grpBb = new Wild3EncounterGroup(new Wild3EncounterOpenings(100, 0, 0, 0), 0, 0, 0, 0, [[11], [11], [11], [11], [11]]);
                if (wBb.ShouldInjectBlackBoxEncounter())
                    throw new InvalidOperationException("Wave 24: Black Box must not inject when Flag[659] is 0.");
                wBb[Wild3World.BlackBoxEnabledFlag] = 1;
                if (!wBb.ShouldInjectBlackBoxEncounter())
                    throw new InvalidOperationException("Wave 24: Black Box must inject when Flag[659]=1, V[106]<99, V[107]!=Party[0].Level.");
                var rngBb = new Random(7);
                bool saw150 = false, saw11 = false;
                for (int k = 0; k < 30; k++)
                {
                    int fId = grpBb.DrawFormation(Wild3EncounterInitiative.Normal, rngBb, wBb);
                    if (fId == Wild3World.BlackBoxFormationId) saw150 = true;
                    if (fId == 11) saw11 = true;
                }
                if (!saw150 || !saw11)
                    throw new InvalidOperationException($"Wave 24: Dungeon DrawFormation must mix F#150 into pool (0x1F73C0): saw150={saw150} saw11={saw11}.");
                // Starting F#150 battle records V[107] = Party[0].Level (0x1B6FC0), suppressing repeat injection until Virginia levels up!
                var _ = new Wild3Battle(Wild3World.BlackBoxFormationId, wBb, [new Wild3Enemy("Black Box", 500, 20, 10, 10, 10, monsterId: 146)], randomSeed: 1);
                if (wBb.ScriptRegisters[Wild3World.BlackBoxLastLevelRegister] != 18 || wBb.ShouldInjectBlackBoxEncounter())
                    throw new InvalidOperationException($"Wave 24: Starting F#150 must record V[107]=Party[0].Level=18 (0x1B6FC0): v107={wBb.ScriptRegisters[Wild3World.BlackBoxLastLevelRegister]}.");
                // V[106] == 99 permanently disables Black Box injection even after level-up.
                wBb.Party[0].Level = 19;
                if (!wBb.ShouldInjectBlackBoxEncounter())
                    throw new InvalidOperationException("Wave 24: Black Box should re-enable after Party[0].Level changes.");
                wBb.ScriptRegisters[Wild3World.BlackBoxEncountersRegister] = 99;
                if (wBb.ShouldInjectBlackBoxEncounter())
                    throw new InvalidOperationException("Wave 24: Black Box must stop injecting when V[106] >= 99 (0x1F7390).");
            }

            // Wave 25 SCUS_972.03 parity:
            // 1. Per-Drifter Lucky Card (0x0800, 0x20EE50 / 0x2341B4) & Per-Enemy Gella Card (0x0400, 0x20EEDC / 0x20008C) + Mystic party/enemy-wide application.
            {
                var w25C = new Wild3World(16);
                w25C.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 200, 40, 60, 6) { Fp = 50, Aim = 200 });
                w25C.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 200, 40, 60, 6) { Fp = 50, Aim = 200 });
                w25C.SetItemCount(Wild3ItemIds.LuckyCard, 2);
                w25C.SetItemCount(Wild3ItemIds.GellaCard, 2);
                var e25a = new Wild3Enemy("Gob A", 10, 5, 0, 100, 100, eva: 0);
                var e25b = new Wild3Enemy("Gob B", 10, 5, 0, 100, 100, eva: 0);
                var b25C = new Wild3Battle(0, w25C, [e25a, e25b], randomSeed: 7);
                if (!b25C.PartyUseLuckyCard(0, 0) || b25C.PartyUseLuckyCard(0, 0) || !b25C.HasLuckyCard(0) || b25C.HasLuckyCard(1))
                    throw new InvalidOperationException("Wave 25: Direct Lucky Card must mark only target Drifter (0x0800) and reject duplicate on same Drifter.");
                if (!b25C.PartyUseGellaCard(0, 0) || b25C.PartyUseGellaCard(0, 0) || !b25C.HasGellaCard(0) || b25C.HasGellaCard(1))
                    throw new InvalidOperationException("Wave 25: Direct Gella Card must mark only target Enemy (0x0400) and reject duplicate on same Enemy.");
                b25C.PartyAttack(0, 0);
                b25C.PartyAttack(0, 1);
                if (b25C.Outcome != Wild3BattleOutcome.Victory || b25C.LastGainedExpPerMember[0] != 400 || b25C.LastGainedExpPerMember[1] != 200 || b25C.LastGainedGella != 300)
                    throw new InvalidOperationException($"Wave 25: Per-Drifter Lucky Card & Per-Enemy Gella Card mismatch: exp0={b25C.LastGainedExpPerMember[0]} exp1={b25C.LastGainedExpPerMember[1]} gella={b25C.LastGainedGella}.");

                var w25M = new Wild3World(16);
                w25M.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 200, 40, 60, 6) { Fp = 100, Aim = 200 });
                w25M.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 200, 40, 60, 6) { Fp = 50, Aim = 200 });
                w25M.SetItemCount(Wild3ItemIds.LuckyCard, 1);
                w25M.SetItemCount(Wild3ItemIds.GellaCard, 1);
                var b25M = new Wild3Battle(0, w25M, [new Wild3Enemy("Gob A", 10, 5, 0, 100, 100, eva: 0), new Wild3Enemy("Gob B", 10, 5, 0, 100, 100, eva: 0)], randomSeed: 8);
                w25M.Party[0].Fp = 100;
                if (b25M.PartyMystic(0, Wild3ItemIds.LuckyCard, 25) != 2 || !b25M.HasLuckyCard(0) || !b25M.HasLuckyCard(1))
                    throw new InvalidOperationException("Wave 25: Mystic Lucky Card must mark all living Drifters.");
                if (b25M.PartyMystic(0, Wild3ItemIds.GellaCard, 25) != 2 || !b25M.HasGellaCard(0) || !b25M.HasGellaCard(1))
                    throw new InvalidOperationException("Wave 25: Mystic Gella Card must mark all living enemies.");
                b25M.PartyAttack(0, 0);
                b25M.PartyAttack(0, 1);
                if (b25M.LastGainedExpPerMember[0] != 400 || b25M.LastGainedExpPerMember[1] != 400 || b25M.LastGainedGella != 400)
                    throw new InvalidOperationException($"Wave 25: Mystic Lucky/Gella Card all-target rewards mismatch: exp0={b25M.LastGainedExpPerMember[0]} exp1={b25M.LastGainedExpPerMember[1]} gella={b25M.LastGainedGella}.");
            }
            // 2. F#93 Zaverga Zein hardcoded 68,000 EXP / 80,000 Gella (160,000 with Gella Card 0x400, SCUS_972.03 0x002000E0..0x00200168).
            {
                var w25Z = new Wild3World(16);
                w25Z.Party.Add(new Wild3PartyMember("Virginia", 40, 2000, 400, 60, 60, 6) { Fp = 50, Aim = 200 });
                w25Z.SetItemCount(Wild3ItemIds.GellaCard, 1);
                var b25Z = new Wild3Battle(Wild3Battle.ZavergaZeinFormationId, w25Z, [new Wild3Enemy("Zaverga Zein", 10, 5, 0, 1, 1, eva: 0)], randomSeed: 9);
                b25Z.PartyUseGellaCard(0, 0);
                b25Z.PartyAttack(0, 0);
                if (b25Z.Outcome != Wild3BattleOutcome.Victory || b25Z.LastBaseExp != 68_000 || b25Z.LastGainedGella != 160_000)
                    throw new InvalidOperationException($"Wave 25: F#93 Zaverga Zein must award 68000 EXP and 160000 Gella (with Gella Card), got exp={b25Z.LastBaseExp} gella={b25Z.LastGainedGella}.");
            }
            // 3. Post-battle VIT recovery runs AFTER KO'd Drifter revives to 1 HP & takes -20% KoCount penalty (SCUS_972.03 0x234218 + 0x234A24).
            {
                var w25V = new Wild3World(16);
                w25V.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 300, 40, 40, 6) { Aim = 200, Vit = 100 });
                w25V.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 300, 40, 40, 6) { Hp = 0, Vit = 100, KoCount = 0 });
                var b25V = new Wild3Battle(0, w25V, [new Wild3Enemy("Gob", 10, 5, 0, 10, 10, eva: 0)], randomSeed: 10);
                b25V.PartyAttack(0, 0);
                if (w25V.Party[1].KoCount != 1 || w25V.Party[1].Hp != 800 || w25V.Party[1].Vit != 1)
                    throw new InvalidOperationException($"Wave 25: KO'd Drifter with Vit=100 must recover from 1 HP to 800 via VIT loop (0x234A24): ko={w25V.Party[1].KoCount} hp={w25V.Party[1].Hp} vit={w25V.Party[1].Vit}.");
            }
            // 4. Elemental Gem drop zero-EXP gate (0x1FF998): ExpReward == 0 skips Gem drop.
            {
                var w25G = new Wild3World(16);
                w25G.Party.Add(new Wild3PartyMember("Virginia", 30, 1000, 100, 40, 200, 6) { Fp = 100 });
                var b25G0 = new Wild3Battle(0, w25G, [new Wild3Enemy("ZeroExpPart", 10, 5, 0, 0, 0, eva: 0)], randomSeed: 11);
                b25G0.PartyFireArcana(0, 0);
                if (b25G0.Outcome != Wild3BattleOutcome.Victory || b25G0.DroppedItems.Count != 0)
                    throw new InvalidOperationException($"Wave 25: ExpReward==0 enemy must NOT drop Elemental Gem (0x1FF998): drops={b25G0.DroppedItems.Count}.");
            }
            // 5. System Chronos suppresses random Critical Hits (SCUS_972.03 0x00149658) & preserves SOS Invisible (0x0015A960), while offensive actions clear Invisible.
            {
                var w25S = new Wild3World(16);
                var v25 = new Wild3PartyMember("Virginia", 30, 1000, 50, 40, 80, 15) { Hp = 220, Fp = 100, Mtc = 5, Luck = Wild3Luck.Best, CritLevel = 45, SosInvisibleRank = 1, Aim = 200 };
                v25.SetMediumSlot(0, 9); // Dan Dairam (#17 System Chronos)
                v25.SetMediumSlot(1, 3); // Raftina (#18 Sacred Blood)
                v25.SetMediumSlot(2, 1); // Moor Gault (offensive Fire Summon)
                w25S.Party.Add(v25);
                var foe25 = new Wild3Enemy("Hitter", 99999, 100, 0, 10, 10, magic: 80, aim: 999, eva: 0);
                var b25S = new Wild3Battle(0, w25S, [foe25], randomSeed: 12);
                v25.Fp = 100;
                b25S.EnemyMagicAttack(0, 0, actionPower: 2);
                if (!b25S.IsInvisible(0))
                    throw new InvalidOperationException($"Wave 25: Failed to activate SOS Invisible on crossing <20% HP (hp={v25.Hp}).");
                b25S.PartySummonGuardian(0, 0); // #17 System Chronos preserves Invisible
                if (!b25S.SystemChronosActive || !b25S.IsInvisible(0))
                    throw new InvalidOperationException($"Wave 25: #17 System Chronos must preserve SOS Invisible (0x15A960): chronos={b25S.SystemChronosActive} inv={b25S.IsInvisible(0)}.");
                v25.Bullets = 10;
                for (int shot = 0; shot < 5; shot++)
                {
                    b25S.PartyAttack(0, 0);
                    if (b25S.LastAttackCritical)
                        throw new InvalidOperationException("Wave 25: Random Critical Hit must be suppressed during System Chronos (0x149658).");
                }
                if (b25S.IsInvisible(0))
                    throw new InvalidOperationException("Wave 25: Offensive attack must clear SOS Invisible (0x15A938).");
            }
            // 6. Synchronizer mirrored statuses initialize enemy timed status durations (SleepTurns 3..6).
            {
                var w25Cf = new Wild3World(16);
                w25Cf.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 60, 40, 100, 6) { Fp = 100 });
                var syncFoe = new Wild3Enemy("SyncFoe", 500, 10, 0, 10, 10, eva: 0);
                var b25Cf = new Wild3Battle(0, w25Cf, [syncFoe], randomSeed: 13);
                w25Cf.Party[0].Fp = 100;
                b25Cf.PartySynchronizerArcana(0, 0);
                b25Cf.EnemyInflictStatus(0, 0, Wild3Status.Sleep);
                if (!syncFoe.Asleep || syncFoe.SleepTurns < 3 || syncFoe.SleepTurns > 6)
                    throw new InvalidOperationException($"Wave 25: Synchronizer mirrored Sleep must set enemy SleepTurns 3..6, got asleep={syncFoe.Asleep} turns={syncFoe.SleepTurns}.");
            }
            // Wave 26 SCUS_972.03 parity:
            // 1. PartyCancelCommand: Misery blocks Cancel unless #30 Power Cancel is learned (0x15584C..0x155914), and incapacitation always blocks Cancel.
            {
                var w26Pc = new Wild3World(16);
                w26Pc.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 60, 40, 60, 6) { Fp = 50, Status = Wild3Status.Misery });
                w26Pc.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 60, 40, 60, 6) { Fp = 0, PowerCancelRank = 1, Status = Wild3Status.Misery });
                w26Pc.Party.Add(new Wild3PartyMember("Clive", 20, 1000, 60, 40, 60, 6) { Fp = 50, PowerCancelRank = 1, Status = Wild3Status.Sleep });
                var b26Pc = new Wild3Battle(0, w26Pc, [new Wild3Enemy("Gob", 100, 10, 0, 10, 10)], randomSeed: 1);
                w26Pc.Party[0].Fp = 50; w26Pc.Party[1].Fp = 0; w26Pc.Party[2].Fp = 50;
                if (b26Pc.PartyCancelCommand(0))
                    throw new InvalidOperationException("Wave 26: Misery must block PartyCancelCommand without #30 Power Cancel (0x155894).");
                if (!b26Pc.PartyCancelCommand(1) || w26Pc.Party[1].Fp != 0)
                    throw new InvalidOperationException("Wave 26: #30 Power Cancel must allow 0-FP Cancel even under Misery (0x15585C).");
                if (b26Pc.PartyCancelCommand(2))
                    throw new InvalidOperationException("Wave 26: Incapacitated (Sleep) Drifter must not be able to PartyCancelCommand.");
            }
            // 2. Gatling per-shot Critical Hit (0x1495E0 / 0x2045C0) & per-shot damage application (wakes Sleep on shot 1).
            {
                var w26G = new Wild3World(16);
                w26G.Party.Add(new Wild3PartyMember("Clive", 30, 1000, 100, 40, 40, 4) { Bullets = 4, Aim = 200, Luck = Wild3Luck.Best, CritLevel = 45, CriticalHitRank = 2 });
                var sleepFoe = new Wild3Enemy("Sleeper", 99999, 10, 10, 10, 10, eva: 0) { Asleep = true };
                var b26G = new Wild3Battle(0, w26G, [sleepFoe], randomSeed: 2);
                w26G.Party[0].Fp = 100;
                int gatDmg = b26G.PartyRetailGatling(0, 0, requestedShots: 2);
                if (gatDmg <= 0 || !b26G.LastAttackCritical || sleepFoe.Asleep)
                    throw new InvalidOperationException($"Wave 26: Gatling must roll per-shot Critical Hit (0x1495E0) and wake Sleep per shot: dmg={gatDmg} crit={b26G.LastAttackCritical} asleep={sleepFoe.Asleep}.");
            }
            // 3. Special offensive & debuff Arcana obey Reflect (0x14D8AC) & MagicImmune (#34 Devastate, #52 Familiar, #65 Arc Impulse, #71 Dark Luceid, #44 Grav, #35 Fragile, #42 Sleep, #72 Curse) + #45 Necronomicon PS activation on Devastate.
            {
                var w26R = new Wild3World(16);
                w26R.Party.Add(new Wild3PartyMember("Gallows", 30, 2000, 60, 40, 150, 6) { NecronomiconRank = 2 });
                var reflFoe = new Wild3Enemy("ReflFoe", 5000, 10, 10, 10, 10, magicDefense: 10) { Reflecting = true, ReflectTurns = 4 };
                var immFoe = new Wild3Enemy("ImmFoe", 5000, 10, 10, 10, 10, magicDefense: 10) { TraitFlags = Wild3MonsterTraits.MagicImmune };
                var b26R = new Wild3Battle(0, w26R, [reflFoe, immFoe], randomSeed: 3);
                w26R.Party[0].Fp = 100;
                int devRefl = b26R.PartyDevastateArcana(0, 0);
                if (devRefl != 0 || b26R.LastPartyArcanaReflectedDamage <= 0 || b26R.GetBonusTenths(0) <= 0)
                    throw new InvalidOperationException($"Wave 26: #34 Devastate must bounce off Reflect and record #45 Necronomicon activation: dmg={devRefl} refl={b26R.LastPartyArcanaReflectedDamage} bonus={b26R.GetBonusTenths(0)}.");
                w26R.Party[0].Fp = 100;
                int devImm = b26R.PartyDevastateArcana(0, 1);
                if (devImm != 0 || !b26R.LastAttackNullifiedByTrait || immFoe.Hp != 5000)
                    throw new InvalidOperationException($"Wave 26: #34 Devastate must nullify on MagicImmune: dmg={devImm} null={b26R.LastAttackNullifiedByTrait} hp={immFoe.Hp}.");
                w26R.Party[0].Fp = 100;
                int gravImm = b26R.PartyGravity(0, 1);
                if (gravImm != 0 || !b26R.LastAttackNullifiedByTrait || immFoe.Hp != 5000)
                    throw new InvalidOperationException($"Wave 26: #44 Grav must nullify on MagicImmune: dmg={gravImm} null={b26R.LastAttackNullifiedByTrait}.");
                w26R.Party[0].Fp = 100;
                if (b26R.PartyFragileArcana(0, 0) || reflFoe.DefenseHalved || !b26R.IsPartyFragile(0))
                    throw new InvalidOperationException("Wave 26: #35 Fragile must bounce off enemy Reflect back onto casting Drifter.");
                w26R.Party[0].Fp = 100;
                if (b26R.PartyCurseArcana(0, 0) || reflFoe.Cursed || !b26R.IsPartyCursed(0))
                    throw new InvalidOperationException("Wave 26: #72 Curse must bounce off enemy Reflect back onto casting Drifter (+0x2708).");
            }
            // 4. #55 Initiative does NOT add +10 RFX when learned (SCUS_972.03 0x001F7244: Preemptive rate only).
            {
                var w26I = new Wild3World(16);
                w26I.Party.Add(new Wild3PartyMember("Jet", 10, 500, 40, 20, 20, 6) { Rfx = 45, PsPoints = 10 });
                if (!w26I.LearnPersonalSkill(0, Wild3PersonalSkill.Initiative) || w26I.Party[0].Rfx != 45)
                    throw new InvalidOperationException($"Wave 26: #55 Initiative must NOT modify RFX (expected 45, got {w26I.Party[0].Rfx}).");
            }
            // Wave 27: SCUS_972.03 BTLMON +0x76 LifedrainRate vs Pickpocket (0x208DF0 / 0x20E4AC), Lifedrain non-elemental 100% transfer & Disease/CorpseRing zeroing (0x213E3C / 0x15CC34 / 0x15CE18),
            // Arc Impulse guarding-ally scaling (0x209C20), Exploder target-bomb detonation (0x20E3A0 / 0x157250 / 0x1E26A0), Weaken already-Weak & Reflect (0x20DC34), Attachment non-overwrite (0x20EDA8),
            // and foot/horseback party Level*1000 damage cap (0x15C9B4..0x15CA84).
            {
                // 1. Lifedrain (#70): non-elemental (not Dark — Dark Absorb enemy is still drained), 100% transfer, Disease & #146 Corpse Ring zero it.
                var w27L = new Wild3World(32);
                w27L.Party.Add(new Wild3PartyMember("Gallows", 20, 1000, 100, 20, 20) { Hp = 200, Magic = 100, EquippedMediumId = 0 });
                var darkAbsorbFoe = new Wild3Enemy("Shadow", 2000, 10, 10, 10, 10, magicDefense: 0, affinities: new Wild3ElementAffinities(Dark: Wild3Affinity.Absorb)) { LifedrainRate = 100 };
                var b27L = new Wild3Battle(0, w27L, [darkAbsorbFoe], randomSeed: 2701);
                int ld100 = b27L.PartyLifeDrain(0, 0, 16);
                if (ld100 <= 0 || w27L.Party[0].Hp != 200 + ld100)
                    throw new InvalidOperationException($"Wave 27: Lifedrain must be non-elemental and transfer 100% HP (0x0015CE18): dmg={ld100}, hp={w27L.Party[0].Hp}.");
                w27L.Party[0].Status = Wild3Status.Disease;
                w27L.Party[0].Fp = 100;
                int hpBeforeDis = w27L.Party[0].Hp;
                int foeBeforeDis = darkAbsorbFoe.Hp;
                if (b27L.PartyLifeDrain(0, 0, 16) != 0 || w27L.Party[0].Hp != hpBeforeDis || darkAbsorbFoe.Hp != foeBeforeDis)
                    throw new InvalidOperationException("Wave 27: Caster Disease must zero Lifedrain damage and heal (0x00213E9C).");
                w27L.Party[0].Status = Wild3Status.None;
                w27L.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                w27L.Party[0].Fp = 100;
                if (b27L.PartyLifeDrain(0, 0, 16) != 0 || darkAbsorbFoe.Hp != foeBeforeDis)
                    throw new InvalidOperationException("Wave 27: #146 Corpse Ring must zero HP drain (0x0015CC34).");

                // 2. Arc Impulse (#65, 0x209C20): scales by 1 + guarding allies (+0x2798 == 1), NOT total living party count.
                var w27A = new Wild3World(32);
                for (int i = 0; i < 4; i++)
                    w27A.Party.Add(new Wild3PartyMember($"P{i}", 50, 1000, 100, 20, 20) { Magic = 100 });
                var b27A0 = new Wild3Battle(0, w27A, [new Wild3Enemy("Dummy", 50000, 10, 10, 10, 10, magicDefense: 0)], randomSeed: 2702);
                w27A.Party[0].Fp = 100;
                int arcSolo = b27A0.PartyArcImpulse(0, 0); // 4 living, 0 guarding => power = 3
                var b27A3 = new Wild3Battle(0, w27A, [new Wild3Enemy("Dummy", 50000, 10, 10, 10, 10, magicDefense: 0)], randomSeed: 2702);
                w27A.Party[0].Fp = 100;
                b27A3.PartyGuard(1);
                b27A3.PartyGuard(2);
                b27A3.PartyGuard(3);
                int arcGuard3 = b27A3.PartyArcImpulse(0, 0); // 3 allies guarding => power = 12 (4x solo!)
                if (arcSolo <= 0 || Math.Abs(arcGuard3 - arcSolo * 4) > 8)
                    throw new InvalidOperationException($"Wave 27: Arc Impulse must scale by 1+guarding allies (0x209C20): solo={arcSolo}, guard3={arcGuard3}.");

                // 3. Exploder (#68, 0x20E3A0 / 0x157250 / 0x1E26A0): arms enemy bomb, detonates on enemy's next turn for Hp/livingEnemies to allies & self-KOs.
                var w27E = new Wild3World(32);
                w27E.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 100, 20, 20) { Magic = 50 });
                w27E.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 100, 20, 20));
                var bombFoe = new Wild3Enemy("Bomb", 900, 10, 10, 10, 10) { ExploderRate = 100 };
                var buddy1 = new Wild3Enemy("Buddy1", 1000, 10, 10, 10, 10);
                var buddy2 = new Wild3Enemy("Buddy2", 1000, 10, 10, 10, 10);
                var b27E = new Wild3Battle(0, w27E, [bombFoe, buddy1, buddy2], randomSeed: 2703);
                w27E.Party[0].Fp = 100;
                if (!b27E.PartyExploder(0, 0) || !bombFoe.ExploderArmed || w27E.Party[0].Hp != 1000)
                    throw new InvalidOperationException("Wave 27: PartyExploder must arm target without harming caster.");
                b27E.EnemyTakeTurn(0, 0); // 900 / 3 = 300 to buddy1 & buddy2, bombFoe self-KOs
                if (!b27E.LastExploderDetonated || b27E.LastExploderBlastDamage != 300 || bombFoe.Alive || buddy1.Hp != 700 || buddy2.Hp != 700)
                    throw new InvalidOperationException($"Wave 27: Exploder detonation mismatch (0x1E26A0): det={b27E.LastExploderDetonated}, blast={b27E.LastExploderBlastDamage}, bombAlive={bombFoe.Alive}, b1={buddy1.Hp}, b2={buddy2.Hp}.");
                // Reflected Exploder arms caster and detonates on caster's next queued turn (900/2 or 1000/2 = 500 to Jet, Virginia KOs).
                var refFoe = new Wild3Enemy("Mirror", 5000, 10, 10, 10, 10) { Reflecting = true };
                var b27ER = new Wild3Battle(0, w27E, [refFoe], randomSeed: 2704);
                w27E.Party[0].Fp = 100;
                if (b27ER.PartyExploder(0, 0) || !b27ER.IsPartyExploderArmed(0))
                    throw new InvalidOperationException("Wave 27: Reflected Exploder must arm caster.");
                b27ER.ExecuteQueuedRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.Attack, 0),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard, -1),
                ]);
                if (w27E.Party[0].Hp != 0 || w27E.Party[1].Hp > 500)
                    throw new InvalidOperationException($"Wave 27: Reflected Exploder party detonation mismatch: p0Hp={w27E.Party[0].Hp}, p1Hp={w27E.Party[1].Hp}.");

                // 4. Weaken (#57, 0x20DC34): fails if already Weak, reflects onto caster (3x incoming element damage).
                var w27W = new Wild3World(32);
                w27W.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 100, 20, 20) { Magic = 50, MagicDefense = 0 });
                var weakFoe = new Wild3Enemy("IceCube", 5000, 10, 10, 10, 10, weakElement: Wild3Element.Fire) { WeakenRate = 100 };
                var refWeakenFoe = new Wild3Enemy("Mirror", 5000, 10, 10, 10, 10, magic: 40) { Reflecting = true };
                var b27W = new Wild3Battle(0, w27W, [weakFoe, refWeakenFoe], randomSeed: 2705);
                w27W.Party[0].Fp = 100;
                if (b27W.PartyWeakenArcana(0, 0, Wild3Element.Fire))
                    throw new InvalidOperationException("Wave 27: Weaken must fail when target is already Weak to that element (0x20DC4C).");
                w27W.Party[0].Fp = 100;
                if (b27W.PartyWeakenArcana(0, 1, Wild3Element.Fire) || !b27W.IsPartyWeakenedTo(0, Wild3Element.Fire))
                    throw new InvalidOperationException("Wave 27: Reflected Weaken must weaken caster to Fire.");

                // 5. Attachment (#66, 0x20EDA8): does NOT overwrite an existing Attachment.
                var w27At = new Wild3World(32);
                w27At.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 100, 20, 20));
                var b27At = new Wild3Battle(0, w27At, [new Wild3Enemy("Dummy", 5000, 10, 10, 10, 10)], randomSeed: 2706);
                w27At.Party[0].Fp = 100;
                if (!b27At.PartyAttachmentArcana(0, 0, Wild3Element.Fire) || b27At.GetAttachedElement(0) != Wild3Element.Fire)
                    throw new InvalidOperationException("Wave 27: Initial Attachment Fire failed.");
                w27At.Party[0].Fp = 100;
                if (b27At.PartyAttachmentArcana(0, 0, Wild3Element.Ice) || b27At.GetAttachedElement(0) != Wild3Element.Fire)
                    throw new InvalidOperationException($"Wave 27: Attachment must not overwrite an existing Attachment (0x20EDA8): got {b27At.GetAttachedElement(0)}.");

                // 6. Retail foot/horseback Level*1000 damage cap (SCUS_972.03 0x0015C9B4..0x0015CA84).
                var w27C = new Wild3World(32);
                w27C.Party.Add(new Wild3PartyMember("Virginia", 3, 1000, 100, 999, 20, 6) { Magic = 999, Bullets = 6 });
                var b27C = new Wild3Battle(0, w27C, [new Wild3Enemy("Sponge", 99999, 10, 0, 10, 10, magicDefense: 0)], randomSeed: 2707);
                w27C.Party[0].Fp = 100;
                int cappedMagic = b27C.PartyArcana(0, 0, 10, Wild3Element.Fire, power: 12);
                if (cappedMagic != 3000)
                    throw new InvalidOperationException($"Wave 27: Level 3 party hit must cap at Level*1000 = 3000 (0x0015C9EC): got {cappedMagic}.");
            }
            // Wave 28 SCUS_972.03 parity:
            // 1. PartyMagnarizeArcana (#61) stays strictly non-elemental even with elemental Mediums equipped (0x00468950[61]).
            // 2. PartyArcana checks Reflect BEFORE IsMagicImmune (0x0014D8AC before 0x0020D5D8).
            // 3. All enemy-targeting Kind=1 Arcana honor IsMagicImmune (0x0020D5D8) and Reflect (Vanish #53, Requiem #60, Synchronizer #62, Copy Ability #58).
            // 4. Copy Ability (#58, 0x0020DCC4) deals 0 HP damage and returns copied count.
            // 5. Escape (#55, 0x00208C20) requires CanCastPartyArcana and rolls rand()%100 < actor.Fp.
            // 6. Replay (#54, 0x0020E6AC..0x0020E914) rejects self-target, incapacitated/Confused targets, and System Chronos non-caster; Eraser clears Replay.
            // 7. ResetArmStat(Weight) does not decrement RFX (0x0029280C); Wild3ShopEntry preserves raw Price/2 sell price under item #154 discount & Black Market 50x markup (0x00298C18).
            {
                // 1 & 2. Magnarize non-elemental + PartyArcana Reflect before IsMagicImmune
                var w28 = new Wild3World(64);
                w28.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 100, 20, 30) { Magic = 120, MagicDefense = 10 });
                w28.Party[0].SetMediumSlot(0, 1); // Fiery Rage (Fire)
                var fireAbsorbFoe = new Wild3Enemy("Ifrit", 5000, 10, 10, 10, 10, magicDefense: 0);
                fireAbsorbFoe.SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Absorb);
                var refImmFoe = new Wild3Enemy("ReflectImmune", 5000, 10, 10, 10, 10, magicDefense: 0) { TraitFlags = Wild3MonsterTraits.MagicImmune, Reflecting = true };
                var b28 = new Wild3Battle(0, w28, [fireAbsorbFoe, refImmFoe], randomSeed: 2801);
                w28.Party[0].Fp = 100;
                int magDmg = b28.PartyMagnarizeArcana(0, 0, 32);
                if (magDmg <= 0 || fireAbsorbFoe.Hp >= 5000)
                    throw new InvalidOperationException($"Wave 28: Magnarize (#61) must remain non-elemental against Fire-Absorb foe even with Fire Medium equipped: dmg={magDmg}, hp={fireAbsorbFoe.Hp}.");
                w28.Party[0].Fp = 100;
                int hpBeforeBounce = w28.Party[0].Hp;
                int refImmDmg = b28.PartyArcana(0, 1, 10, Wild3Element.Fire, power: 2);
                if (refImmDmg != 0 || b28.LastPartyArcanaReflectedDamage <= 0 || w28.Party[0].Hp >= hpBeforeBounce || b28.LastAttackNullifiedByTrait)
                    throw new InvalidOperationException($"Wave 28: PartyArcana must resolve Reflect BEFORE IsMagicImmune (0x0014D8AC): dmg={refImmDmg}, bounced={b28.LastPartyArcanaReflectedDamage}, nullified={b28.LastAttackNullifiedByTrait}.");

                // 3 & 4. MagicImmune + Reflect on Vanish, Requiem, Synchronizer, Copy Ability, Debuffs, Eraser, Heal-on-enemy
                var w28M = new Wild3World(64);
                w28M.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 100, 20, 30) { Magic = 120 });
                var immFoe = new Wild3Enemy("NullMage", 5000, 10, 10, 10, 10)
                {
                    TraitFlags = Wild3MonsterTraits.MagicImmune,
                    DefDownRate = 100, MgrDownRate = 100, RfxDownRate = 100, AttDownRate = 100, MagDownRate = 100,
                    AimDownRate = 100, EvaDownRate = 100, SleepRate = 100, EraserRate = 100, UndeadRate = 100,
                    SynchronizerRate = 100, CopyAbilityRate = 100, ActionIds = [215], DefenseBoosted = true,
                };
                var refVanishFoe = new Wild3Enemy("ReflectVanish", 5000, 10, 10, 10, 10)
                {
                    Reflecting = true, UndeadRate = 100, SynchronizerRate = 100, CopyAbilityRate = 100, ActionIds = [215],
                };
                var b28M = new Wild3Battle(0, w28M, [immFoe, refVanishFoe], randomSeed: 2802);
                w28M.Party[0].Fp = 100; if (b28M.PartyFragileArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Fragile.");
                w28M.Party[0].Fp = 100; if (b28M.PartyFeebleMindArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Feeble Mind.");
                w28M.Party[0].Fp = 100; if (b28M.PartySlowArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Slow.");
                w28M.Party[0].Fp = 100; if (b28M.PartySleepArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Sleep.");
                w28M.Party[0].Fp = 100; if (b28M.PartyCurseArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Curse.");
                w28M.Party[0].Fp = 100; if (b28M.PartyDispelArcana(0, 0) || !b28M.LastAttackNullifiedByTrait || !immFoe.DefenseBoosted) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Eraser.");
                w28M.Party[0].Fp = 100; if (b28M.PartyVanishArcana(0, 0) || !b28M.LastAttackNullifiedByTrait || !immFoe.Alive) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Vanish.");
                w28M.Party[0].Fp = 100; if (b28M.PartyRequiemArcana(0, 0) || !b28M.LastAttackNullifiedByTrait || !immFoe.Alive) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Requiem.");
                w28M.Party[0].Fp = 100; if (b28M.PartySynchronizerArcana(0, 0) || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Synchronizer.");
                w28M.Party[0].Fp = 100; if (b28M.PartyCopyAbilityArcana(0, 0) != 0 || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Copy Ability.");
                w28M.Party[0].Fp = 100; if (b28M.PartyHealArcanaOnEnemy(0, 0) != 0 || !b28M.LastAttackNullifiedByTrait) throw new InvalidOperationException("Wave 28: IsMagicImmune must block Heal-on-enemy.");
                // Reflected Copy Ability, Synchronizer, Requiem fail cleanly on caster; Reflected Vanish at 100 FP KOs unprotected caster
                w28M.Party[0].Fp = 100; if (b28M.PartyCopyAbilityArcana(0, 1) != 0 || w28M.Party[0].HasCopiedEnemyPowers) throw new InvalidOperationException("Wave 28: Reflected Copy Ability must fail cleanly (0x0020DCDC).");
                w28M.Party[0].Fp = 100; if (b28M.PartySynchronizerArcana(0, 1) || b28M.GetSynchronizedAlly(1) >= 0) throw new InvalidOperationException("Wave 28: Reflected Synchronizer must fail cleanly (0x0020E28C).");
                w28M.Party[0].Fp = 100; if (b28M.PartyRequiemArcana(0, 1) || w28M.Party[0].Hp <= 0 || !refVanishFoe.Alive) throw new InvalidOperationException("Wave 28: Reflected Requiem must not KO living Drifter or enemy.");
                w28M.Party[0].Fp = 100; if (b28M.PartyVanishArcana(0, 1) || w28M.Party[0].Hp != 0 || !refVanishFoe.Alive) throw new InvalidOperationException("Wave 28: Reflected Vanish at 100 FP must KO unprotected caster.");

                // 5. Escape (#55): blocked by Amnesia (CanCastPartyArcana) and rolls rand()%100 < castFp (0x00208C20)
                var w28Esc = new Wild3World(32);
                w28Esc.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 20, 20) { Status = Wild3Status.Amnesia });
                var b28Esc = new Wild3Battle(0, w28Esc, [new Wild3Enemy("Rat", 500, 10, 10, 10, 10)], randomSeed: 2803);
                w28Esc.Party[0].Fp = 100;
                var amnEsc = b28Esc.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Escape, "Escape", 5, Wild3Element.None, true), 0);
                if (amnEsc.Succeeded || b28Esc.Outcome == Wild3BattleOutcome.Escaped)
                    throw new InvalidOperationException("Wave 28: Amnesia must block Escape Arcana (#55).");
                w28Esc.Party[0].Status = Wild3Status.None;
                int lowFpSuccesses = 0;
                for (int trial = 0; trial < 20; trial++)
                {
                    var bTrial = new Wild3Battle(0, w28Esc, [new Wild3Enemy("Rat", 500, 10, 10, 10, 10)], randomSeed: 2900 + trial);
                    w28Esc.Party[0].Fp = 5; // 5% retail escape chance
                    if (bTrial.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Escape, "Escape", 5, Wild3Element.None, true), 0).Succeeded)
                        lowFpSuccesses++;
                }
                if (lowFpSuccesses == 20)
                    throw new InvalidOperationException("Wave 28: Escape Arcana (#55) at 5 FP must not succeed 100% of the time (0x00208C20 rand()%100 < FP).");

                // 6. Replay (#54) self/status/System Chronos gates (0x0020E6AC..0x0020E914) + Eraser clears Replay
                var w28Rep = new Wild3World(32);
                w28Rep.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 20, 20));
                w28Rep.Party.Add(new Wild3PartyMember("Jet", 20, 1000, 50, 20, 20));
                var b28Rep = new Wild3Battle(0, w28Rep, [new Wild3Enemy("Dummy", 2000, 10, 10, 10, 10)], randomSeed: 2804);
                w28Rep.Party[0].Fp = 100;
                if (b28Rep.PartyReplayBuffArcana(0, 0, 100))
                    throw new InvalidOperationException("Wave 28: Replay (#54) must reject self-target (0x0020E6AC).");
                w28Rep.Party[1].Status = Wild3Status.Sleep;
                if (b28Rep.PartyReplayBuffArcana(0, 1, 100))
                    throw new InvalidOperationException("Wave 28: Replay (#54) must reject Sleeping target (0x0020E7E4).");
                w28Rep.Party[1].Status = Wild3Status.Confusion;
                if (b28Rep.PartyReplayBuffArcana(0, 1, 100))
                    throw new InvalidOperationException("Wave 28: Replay (#54) must reject Confused target (0x0020E908).");
                w28Rep.Party[1].Status = Wild3Status.None;
                if (!b28Rep.PartyReplayBuffArcana(0, 1, 100) || !b28Rep.IsReplaying(1))
                    throw new InvalidOperationException("Wave 28: Replay (#54) on healthy ally failed.");
                w28Rep.Party[0].Fp = 100;
                if (!b28Rep.PartyEraserAllyArcana(0, 1, 24) || b28Rep.IsReplaying(1))
                    throw new InvalidOperationException("Wave 28: PartyEraserAllyArcana must clear Replay (+0x26FB at 0x0020DAD8).");

                // 7. ResetArmStat(Weight) preserves RFX & Wild3ShopEntry preserves raw Price/2 sell price under item #154 discount
                var w28Arm = new Wild3World(32) { Gella = 100000 };
                w28Arm.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 20, 42));
                int rfxBeforeWgt = w28Arm.Party[0].Rfx;
                if (w28Arm.UpgradeArmStat(0, Wild3ArmStat.Weight) <= 0 || w28Arm.UpgradeArmStat(0, Wild3ArmStat.Weight) <= 0)
                    throw new InvalidOperationException("Wave 28: UpgradeArmStat(Weight) failed.");
                if (!w28Arm.ResetArmStat(0, Wild3ArmStat.Weight) || w28Arm.Party[0].Rfx != rfxBeforeWgt)
                    throw new InvalidOperationException($"Wave 28: ResetArmStat(Weight) corrupted RFX: got {w28Arm.Party[0].Rfx}, expected {rfxBeforeWgt}.");
                var shopItems28 = new Wild3ItemRecord[10];
                shopItems28[0] = new Wild3ItemRecord(0, 0, 0, 500, 0, 0);
                var discShop28 = Wild3Shop.FromRetailItemIds([0], shopItems28, hasDiscountItem: true);
                if (discShop28.Stock[0].BuyPrice != 250 || discShop28.Stock[0].SellPrice != 250)
                    throw new InvalidOperationException($"Wave 28: Discounted shop must keep SellPrice=rawPrice/2 (250), got buy={discShop28.Stock[0].BuyPrice}, sell={discShop28.Stock[0].SellPrice}.");
            }
            // Wave 29 SCUS_972.03 parity:
            // 1. Vehicle battles (Sandcraft 0x0015C5E4 / Lombardia 0x0015C764) clamp damage at 999,999 (not foot 100,000 / Level*1000).
            // 2. PartyUseCopiedEnemyPower: Reflect & IsMagicImmune across Debuff/Status/Grav/Eraser/Damage/Heal-on-enemy,
            //    retail *3/4*(80..119)% magic formula & physical ATT scaling, Eraser ClearAllDebuffs, Corpse Ring / Undead drain reversal.
            // 3. ExecuteExtendedArcanaSpell: CanCastPartyArcana gating (Amnesia blocks Extension Analyze) & FP consumption when all targets Reflect/Nullify.
            {
                // 1. Lombardia / Sandcraft 999,999 damage clamp (0x0015C5E4 / 0x0015C764)
                var w29V = new Wild3World(64);
                w29V.UnlockTransport(Wild3Transport.Lombardia);
                w29V.SetTransport(Wild3Transport.Lombardia);
                w29V.Party.Add(new Wild3PartyMember("Virginia", 10, 5000, 100, 800_000, 40) { Magic = 9999, Fp = 100 });
                var skyBoss = new Wild3Enemy("SkyBoss", 1_500_000, 10, 0, 10, 10, magicDefense: 0);
                var b29V = new Wild3Battle(1, w29V, [skyBoss], randomSeed: 2901);
                w29V.Party[0].Fp = 100;
                int skyDmg = b29V.PartyDraconicGunblaze(0, 100);
                if (skyDmg <= 100_000 || skyDmg > 999_999)
                    throw new InvalidOperationException($"Wave 29: Lombardia damage must exceed foot 100,000 cap and clamp at 999,999 (0x0015C764): got {skyDmg}.");

                // 2. PartyUseCopiedEnemyPower Reflect/MagicImmune, Eraser debuffs, Grav Boss/Reflect, physical ATT & Undead drain reversal
                var w29Ep = new Wild3World(64);
                w29Ep.Party.Add(new Wild3PartyMember("Virginia", 25, 2000, 100, 150, 40) { Attack = 150, Magic = 20, Fp = 100 });
                var epActs29 = new Wild3ActionRecord[300];
                epActs29[35] = new Wild3ActionRecord(0, 6, 6, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 3, DebuffBits: 0x0002, TargetScope: 1, DescriptionIndex: 10); // Fragile (Kind=1, Reflectable)
                epActs29[43] = new Wild3ActionRecord(0, 24, 24, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 7, TargetScope: 1, DescriptionIndex: 11); // Eraser
                epActs29[44] = new Wild3ActionRecord(0, 16, 16, 0, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 3, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 12); // Grav
                epActs29[210] = new Wild3ActionRecord(0, 10, 10, 4, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1, DescriptionIndex: 13); // Physical Enemy Power (uses ATT=150, not MAG=20)
                epActs29[211] = new Wild3ActionRecord(0, 16, 16, 4, Flags0: 0x80, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 14); // Magic HP Drain Enemy Power
                w29Ep.Party[0].SetCopiedEnemyPowers([35, 43, 44, 210, 211]);

                var refEpFoe = new Wild3Enemy("RefFoe", 4000, 10, 0, 10, 10, magicDefense: 0) { Reflecting = true, DefDownRate = 100, GravRate = 100 };
                var immEpFoe = new Wild3Enemy("ImmFoe", 4000, 10, 0, 10, 10, magicDefense: 0) { TraitFlags = Wild3MonsterTraits.MagicImmune, DefDownRate = 100, EraserRate = 100, DefenseHalved = true };
                var debEpFoe = new Wild3Enemy("DebFoe", 4000, 10, 0, 10, 10, magicDefense: 0) { EraserRate = 100, DefenseHalved = true };
                var undeadEpFoe = new Wild3Enemy("Zombie", 4000, 10, 0, 10, 10, magicDefense: 0) { Hp = 2000, TraitFlags = Wild3MonsterTraits.UndeadBody };
                var b29Ep = new Wild3Battle(0, w29Ep, [refEpFoe, immEpFoe, debEpFoe, undeadEpFoe], randomSeed: 2902, actions: epActs29);
                // Copied #35 Fragile reflects onto caster
                w29Ep.Party[0].Fp = 100;
                b29Ep.PartyUseCopiedEnemyPower(0, 35, 0);
                if (refEpFoe.DefenseHalved || !b29Ep.IsPartyFragile(0))
                    throw new InvalidOperationException("Wave 29: Copied reflectable #35 Fragile must reflect onto caster.");
                // Copied #35 Fragile & #43 Eraser blocked by IsMagicImmune
                w29Ep.Party[0].Fp = 100;
                b29Ep.PartyUseCopiedEnemyPower(0, 35, 1);
                if (!b29Ep.LastAttackNullifiedByTrait || immEpFoe.DefenseHalved == false)
                    throw new InvalidOperationException("Wave 29: Copied Kind=1 #35 Fragile must be blocked by IsMagicImmune.");
                w29Ep.Party[0].Fp = 100;
                b29Ep.PartyUseCopiedEnemyPower(0, 43, 1);
                if (!b29Ep.LastAttackNullifiedByTrait || !immEpFoe.DefenseHalved)
                    throw new InvalidOperationException("Wave 29: Copied Kind=1 #43 Eraser must be blocked by IsMagicImmune.");
                // Copied #43 Eraser clears enemy debuffs (0x20DAD8)
                w29Ep.Party[0].Fp = 100;
                b29Ep.PartyUseCopiedEnemyPower(0, 43, 2);
                if (!b29Ep.LastCopiedPowerSucceeded || debEpFoe.DefenseHalved)
                    throw new InvalidOperationException("Wave 29: Copied #43 Eraser must clear enemy debuffs (0x0020DAD8).");
                // Copied #44 Grav reflects off Reflecting enemy
                w29Ep.Party[0].Fp = 100;
                int hpPreGrav = w29Ep.Party[0].Hp;
                int gRef = b29Ep.PartyUseCopiedEnemyPower(0, 44, 0);
                if (gRef != 0 || b29Ep.LastPartyArcanaReflectedDamage <= 0 || w29Ep.Party[0].Hp >= hpPreGrav)
                    throw new InvalidOperationException($"Wave 29: Copied #44 Grav must bounce off Reflect: hit={gRef}, refl={b29Ep.LastPartyArcanaReflectedDamage}.");
                w29Ep.Party[0].SetCopiedEnemyPowers([210, 211]);
                // Physical Enemy Power #210 uses ATT (150 * 4 = 600 * 0.8..1.19 >= 480) instead of MAG (20 * 4 = 80)
                w29Ep.Party[0].Hp = 2000; w29Ep.Party[0].Fp = 100;
                int physEpDmg = b29Ep.PartyUseCopiedEnemyPower(0, 210, 2);
                if (physEpDmg < 400)
                    throw new InvalidOperationException($"Wave 29: Physical Enemy Power must scale from ATT (150), not MAG (20): got {physEpDmg}.");
                // DrainsHp Enemy Power #211 against Undead reverses drain: heals Undead & damages caster (0x213EB4)
                w29Ep.Party[0].Magic = 120; w29Ep.Party[0].Hp = 2000; w29Ep.Party[0].Fp = 100;
                int undeadPreHp = undeadEpFoe.Hp;
                int drainUndead = b29Ep.PartyUseCopiedEnemyPower(0, 211, 3);
                if (drainUndead != 0 || b29Ep.LastDrainBackfireDamage <= 0 || undeadEpFoe.Hp <= undeadPreHp || w29Ep.Party[0].Hp >= 2000)
                    throw new InvalidOperationException($"Wave 29: DrainsHp Enemy Power on Undead must reverse drain (heal Undead, damage caster): dmg={drainUndead}, backfire={b29Ep.LastDrainBackfireDamage}, undeadHp={undeadEpFoe.Hp}/{undeadPreHp}.");

                // 3. Extension CanCastPartyArcana gating & FP spend when all targets Reflect/Nullify
                var w29Ext = new Wild3World(64);
                w29Ext.Party.Add(new Wild3PartyMember("Gallows", 25, 2000, 60, 20, 30) { Magic = 80, Status = Wild3Status.Amnesia });
                var refExtFoe = new Wild3Enemy("RefOnly", 4000, 10, 0, 10, 10, magicDefense: 0) { Reflecting = true };
                var b29Ext = new Wild3Battle(0, w29Ext, [refExtFoe], randomSeed: 2903);
                w29Ext.Party[0].Fp = 100;
                var amnExtAn = b29Ext.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Analyze, "Analyze", 4, Wild3Element.None, false), 0, extension: true);
                if (amnExtAn.Succeeded || w29Ext.Party[0].Fp != 100)
                    throw new InvalidOperationException("Wave 29: Amnesia must block Extension Analyze.");
                w29Ext.Party[0].Status = Wild3Status.None;
                w29Ext.Party[0].Fp = 100;
                int fpBeforeExtRef = w29Ext.Party[0].Fp;
                b29Ext.ExecuteArcanaSpell(0, new Wild3ArcanaSpell(Wild3ArcanaKind.Devastate, "Devastate", 20, Wild3Element.None, false), 0, extension: true);
                if (w29Ext.Party[0].Fp >= fpBeforeExtRef || b29Ext.LastPartyArcanaReflectedDamage <= 0)
                    throw new InvalidOperationException($"Wave 29: Extension Devastate reflected by all foes must still spend FP: fp={w29Ext.Party[0].Fp}/{fpBeforeExtRef}, refl={b29Ext.LastPartyArcanaReflectedDamage}.");

                // 4. Grav (#44, 0x00208D20): gated solely by BTLMON GravRate (not hardcoded IsBossBattle)
                var bossGravVuln = new Wild3Enemy("BossGrav25", 2000, 10, 10, 10, 10) { GravRate = 100 };
                var bossGravImm = new Wild3Enemy("BossGrav0", 2000, 10, 10, 10, 10) { GravRate = 0 };
                var b29G = new Wild3Battle(18, w29Ext, [bossGravVuln, bossGravImm], isBossBattle: true, randomSeed: 2904); // F#18 = Boss
                w29Ext.Party[0].Fp = 100;
                int bgHit = b29G.PartyGravity(0, 0);
                w29Ext.Party[0].Fp = 100;
                int bgMiss = b29G.PartyGravity(0, 1);
                if (!b29G.IsBossBattle || bgHit != 1000 || bgMiss != 0)
                    throw new InvalidOperationException($"Wave 29: Grav (0x00208D20) must use GravRate on bosses without hardcoded IsBossBattle block: boss={b29G.IsBossBattle}, hit={bgHit}, miss={bgMiss}.");
            }
            // Wave 30 SCUS_972.03 parity:
            // 1. Kind==3 Guardian Summons bypass IsMagicImmune (0x0020D5A0), obey ResistanceField /5 (0x0015C97C) & Level*1000 cap (0x0015C9B4),
            //    and use retail fallback Power (#16 Lucky Shot=1, #20 Phantasmic Heart=16) even without Actions loaded.
            // 2. #14 Merciless Queen (0x00210980..0x00210A58 -> 0x00208D20) uses GravRate (no hardcoded IsBossBattle override).
            // 3. Kind==4 Elemental Gems bypass IsMagicImmune (0x0020D5A0) and ResistanceField (0x0015C970), and obey Level*1000 cap.
            // 4. Kind==2 copied monster magic Enemy Powers bypass IsMagicImmune (0x0020D5A0 checks Kind==1 only).
            {
                var w30 = new Wild3World(64);
                w30.Party.Add(new Wild3PartyMember("Gallows", 5, 2000, 100, 50, 20) { Magic = 900, Mtc = 5, MaxMtc = 5 });
                w30.EquipMediumSlot(0, 0, 5); // Zephyr -> #20 Phantasmic Heart (Power 16, non-elemental)
                w30.EquipMediumSlot(0, 1, 7); // Lolithia -> #14 Merciless Queen (GravRate)
                w30.EquipMediumSlot(0, 2, 11); // Chapapanga -> #16 Lucky Shot (Power 1)
                w30.SetItemCount(100, 5); // Fire Gem (Kind==4)
                var magImmBoss = new Wild3Enemy("MagImmBoss", 50000, 10, 0, 10, 10, magicDefense: 0) { TraitFlags = Wild3MonsterTraits.MagicImmune, GravRate = 100 };
                var b30 = new Wild3Battle(18, w30, [magImmBoss], isBossBattle: true, randomSeed: 3001);
                // Summon #20 Phantasmic Heart bypasses IsMagicImmune AND caps at Level 5 * 1000 = 5000 (0x0015C9B4)
                w30.Party[0].Fp = 100;
                int sum30Dmg = b30.PartySummonGuardian(0, 0);
                if (sum30Dmg != 5000)
                    throw new InvalidOperationException($"Wave 30: Kind==3 Summon must bypass IsMagicImmune (0x0020D5A0) and cap at Level*1000 (5000): got {sum30Dmg}.");
                // #14 Merciless Queen uses GravRate (0x00208D20) even on bosses with GravRate > 0 and bypasses IsMagicImmune
                w30.Party[0].Fp = 100;
                int mqDmg = b30.PartySummonGuardian(0, 1);
                if (mqDmg != 5000)
                    throw new InvalidOperationException($"Wave 30: #14 Merciless Queen must obey GravRate on bosses & cap at Level*1000 (5000): got {mqDmg}.");
                // Fallback Power without Actions: #16 Lucky Shot (Power 1) deals far less than #20 Phantasmic Heart (Power 16)
                w30.Party[0].Level = 50; w30.Party[0].Magic = 60; w30.Party[0].Mtc = 5;
                w30.Party[0].Fp = 100;
                int luckyDmg = b30.PartySummonGuardian(0, 2); // Power 1 (~48..71)
                w30.Party[0].Fp = 100;
                int zephyrDmg = b30.PartySummonGuardian(0, 0); // Power 16 (~768..1142)
                if (luckyDmg <= 0 || zephyrDmg < luckyDmg * 8)
                    throw new InvalidOperationException($"Wave 30: Summon fallback Power mismatch (#16=1 vs #20=16): lucky={luckyDmg}, zephyr={zephyrDmg}.");
                // Elemental Gem (Kind==4) bypasses IsMagicImmune & ResistanceField (Zone 9), while Kind==3 Summon IS divided by 5 in ResistanceField (0x0015C97C)
                var z30Acts = new Wild3ActionRecord[500];
                z30Acts[498] = new Wild3ActionRecord(0, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 9); // ResistanceField
                var b30Gem = new Wild3Battle(0, w30, [new Wild3Enemy("MagImmGem", 20000, 10, 0, 10, 10, magicDefense: 0) { TraitFlags = Wild3MonsterTraits.MagicImmune }], randomSeed: 3002, actions: z30Acts);
                int gemNormal = b30Gem.PartyUseElementalGem(0, 100, 0);
                b30Gem.ExecuteEnemyAction(0, 0, 498);
                int gemInResField = b30Gem.PartyUseElementalGem(0, 100, 0);
                w30.Party[0].Fp = 100;
                int zephyrResField = b30Gem.PartySummonGuardian(0, 0);
                if (b30Gem.ActiveFieldZone != Wild3BattleFieldZone.ResistanceField || gemNormal <= 0 || gemInResField != gemNormal || zephyrResField > zephyrDmg / 3)
                    throw new InvalidOperationException($"Wave 30: Kind==4 Gem must bypass ResistanceField while Kind==3 Summon divides /5: zone={b30Gem.ActiveFieldZone}, gem={gemNormal}/{gemInResField}, sum={zephyrDmg}/{zephyrResField}.");
                // Copied Kind==2 monster magic Enemy Power bypasses IsMagicImmune (0x0020D5A0 checks Kind==1 only)
                var acts30 = new Wild3ActionRecord[250];
                acts30[228] = new Wild3ActionRecord(0x01, 16, 16, 3, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1, DescriptionIndex: 24);
                var b30Ep = new Wild3Battle(0, w30, [new Wild3Enemy("MagImmEp", 20000, 10, 0, 10, 10, magicDefense: 0) { TraitFlags = Wild3MonsterTraits.MagicImmune }], randomSeed: 3003, actions: acts30);
                w30.Party[0].SetCopiedEnemyPowers([228]);
                w30.Party[0].Fp = 100;
                int epKind2Dmg = b30Ep.PartyUseCopiedEnemyPower(0, 228, 0);
                if (epKind2Dmg <= 0)
                    throw new InvalidOperationException($"Wave 30: Copied Kind==2 monster magic Enemy Power must bypass IsMagicImmune (0x0020D5A0): got {epKind2Dmg}.");
            }
            {
                // Wave 31 (SCUS_972.03 0x00203C74, 0x0015C970, 0x00210980, 0x002115E8..0x00211F20, 0x00209D6C):
                // 1) #44 Arcana Blocker & ResistanceField apply to Kind==1 enemy Arcana, NOT Kind==2 monster magic skills
                var acts31 = new Wild3ActionRecord[600];
                acts31[201] = new Wild3ActionRecord(0x00, 0, 0, 10, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1); // Kind==1 Arcana
                acts31[202] = new Wild3ActionRecord(0x00, 0, 0, 10, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1); // Kind==2 Monster Magic
                acts31[247] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 20, ActionSubKind: 1, TargetScope: 1); // SF 20 Insect Breath
                acts31[353] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 32, ActionSubKind: 1, TargetScope: 1); // SF 32 Missing HP
                acts31[357] = new Wild3ActionRecord(0x00, 0, 0, 0, 0x20, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 0); // Enemy Guard stance
                acts31[380] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 26, ActionSubKind: 1, TargetScope: 1); // SF 26 Go Gob-to-Gob
                acts31[385] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 9, ActionSubKind: 1, TargetScope: 1); // SF 9 Will-o'-the-Wisp
                acts31[488] = new Wild3ActionRecord(0x01, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 23, ActionSubKind: 1, TargetScope: 1); // SF 23 Spontaneous Combustion
                acts31[489] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 24, ActionSubKind: 1, TargetScope: 1); // SF 24 Gella Storm
                acts31[569] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 7, ActionSubKind: 1, TargetScope: 1); // SF 7 Merciless Queen

                var w31 = new Wild3World(64) { Gella = 12345 };
                w31.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 50, 10) { Magic = 50, MagicDefense = 10, Fp = 100, ArcanaBlockerRank = 4 });
                var b31 = new Wild3Battle(0, w31, [new Wild3Enemy("Mage31", 5000, 100, 0, 10, 10, magic: 200, magicDefense: 0)], randomSeed: 3101, actions: acts31);
                int kind1Dmg = b31.ExecuteEnemyAction(0, 0, 201);
                if (kind1Dmg != 0 || !b31.LastAttackBlockedByArcana)
                    throw new InvalidOperationException($"Wave 31: Kind==1 enemy Arcana must be blocked by #44 Arcana Blocker: dmg={kind1Dmg}, blocked={b31.LastAttackBlockedByArcana}.");
                int kind2Dmg = b31.ExecuteEnemyAction(0, 0, 202);
                if (kind2Dmg <= 0 || b31.LastAttackBlockedByArcana)
                    throw new InvalidOperationException($"Wave 31: Kind==2 monster magic skill must bypass #44 Arcana Blocker (0x00203C74): dmg={kind2Dmg}, blocked={b31.LastAttackBlockedByArcana}.");

                // 2) Non-elemental Reflect in EnemyMagicAttack must pass isMagic: true (does NOT shatter Glass enemy caster)
                var w31Ref = new Wild3World(64);
                w31Ref.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 50, 10) { Magic = 50, MagicDefense = 10, Fp = 100 });
                var glassCaster = new Wild3Enemy("GlassMage", 5000, 50, 0, 10, 10, magic: 200, magicDefense: 0) { Status = Wild3Status.Glass };
                var b31Ref = new Wild3Battle(0, w31Ref, [glassCaster], randomSeed: 3102, actions: acts31);
                b31Ref.PartyReflectArcana(0, 0);
                b31Ref.EnemyMagicAttack(0, 0, actionPower: 10, element: Wild3Element.None, reflectable: true);
                if (!glassCaster.Alive || glassCaster.Hp != 5000 || b31Ref.LastReflectedDamage != 0)
                    throw new InvalidOperationException($"Wave 31: Non-elemental reflected EnemyMagicAttack must use isMagic:true and NOT shatter Glass enemy: alive={glassCaster.Alive}, hp={glassCaster.Hp}, ref={b31Ref.LastReflectedDamage}.");

                // 3) SF 7 enemy Merciless Queen (#569): spentFp=25 -> min(MaxHP*25/100, MAG*50), bypasses #44 Arcana Blocker, can KO at 1 HP
                var w31Sf7 = new Wild3World(64);
                w31Sf7.Party.Add(new Wild3PartyMember("Virginia", 30, 4000, 100, 50, 10) { Magic = 50, MagicDefense = 10, Fp = 0, ArcanaBlockerRank = 4 });
                var b31Sf7 = new Wild3Battle(0, w31Sf7, [new Wild3Enemy("QueenFoe", 5000, 50, 0, 10, 10, magic: 100, magicDefense: 0)], randomSeed: 3103, actions: acts31);
                w31Sf7.Party[0].Fp = 0;
                int sf7Dmg = b31Sf7.ExecuteEnemyAction(0, 0, 569);
                if (sf7Dmg != 1000)
                    throw new InvalidOperationException($"Wave 31: Enemy SF 7 Merciless Queen must deal min(MaxHP*25/100, MAG*50)=1000 (0x00159D7C/0x00210980): got {sf7Dmg}.");
                w31Sf7.Party[0].Hp = 1;
                w31Sf7.Party[0].Fp = 100;
                int sf7Ko = b31Sf7.ExecuteEnemyAction(0, 0, 569);
                if (sf7Ko <= 0 || w31Sf7.Party[0].Hp != 0)
                    throw new InvalidOperationException($"Wave 31: Enemy SF 7 must hit & KO party at 1 HP and bypass #44 Arcana Blocker (Kind==2): dealt={sf7Ko}, hp={w31Sf7.Party[0].Hp}.");

                // 4) Direct-return SF 20/23/24/26/32 jump to 0x214D40 bypassing Barrier (0x213F64); SF 26 heal respects Disease
                var w31Dir = new Wild3World(64) { Gella = 12345 };
                w31Dir.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 50, 10) { Magic = 50, MagicDefense = 10, Fp = 100 });
                var enemyDir = new Wild3Enemy("DirFoe", 5000, 50, 0, 10, 10, magic: 100, magicDefense: 0) { Hp = 4200 }; // missing 800
                var b31Dir = new Wild3Battle(0, w31Dir, [enemyDir], randomSeed: 3104, actions: acts31);
                b31Dir.PartyDistortionArcana(0, 0);
                int initBar31 = b31Dir.GetBarrierHp(0);
                if (initBar31 <= 0) throw new InvalidOperationException("Wave 31: Distortion must erect Barrier.");
                int sf24Dmg = b31Dir.ExecuteEnemyAction(0, 0, 489); // Gella % 10000 = 2345
                if (sf24Dmg != 2345 || b31Dir.GetBarrierHp(0) != initBar31)
                    throw new InvalidOperationException($"Wave 31: SF 24 Gella Storm must bypass Barrier (0x002119A8 -> 0x00214D40): dealt={sf24Dmg}, barrier={b31Dir.GetBarrierHp(0)}/{initBar31}.");
                int sf32Dmg = b31Dir.ExecuteEnemyAction(0, 0, 353); // missing 800
                if (sf32Dmg != 800 || b31Dir.GetBarrierHp(0) != initBar31)
                    throw new InvalidOperationException($"Wave 31: SF 32 must bypass Barrier (0x00211EE4 -> 0x00214D40): dealt={sf32Dmg}, barrier={b31Dir.GetBarrierHp(0)}/{initBar31}.");
                int sf20Dmg = b31Dir.ExecuteEnemyAction(0, 0, 247); // reduce to 1 HP
                if (w31Dir.Party[0].Hp != 1 || b31Dir.GetBarrierHp(0) != initBar31)
                    throw new InvalidOperationException($"Wave 31: SF 20 Insect Breath must bypass Barrier and leave 1 HP (0x002115E8): hp={w31Dir.Party[0].Hp}, dealt={sf20Dmg}, barrier={b31Dir.GetBarrierHp(0)}/{initBar31}.");
                // SF 26 heal blocked by Disease
                w31Dir.Party[0].Status = Wild3Status.Disease;
                b31Dir.ExecuteEnemyAction(0, 0, 380);
                if (w31Dir.Party[0].Hp != 1)
                    throw new InvalidOperationException($"Wave 31: SF 26 Go Gob-to-Gob heal must respect Disease: hp={w31Dir.Party[0].Hp}.");
                w31Dir.Party[0].Status = Wild3Status.None;
                w31Dir.Party[0].Hp = 1000;
                w31Dir.Party[0].FireWardRank = 4;
                int sf23Immune = b31Dir.ExecuteEnemyAction(0, 0, 488);
                if (sf23Immune != 0 || !b31Dir.LastAttackBlocked || w31Dir.Party[0].Hp != 1000)
                    throw new InvalidOperationException($"Wave 31: SF 23 Spontaneous Combustion at FireWard 4 must deal 0 and set LastAttackBlocked: dmg={sf23Immune}, blocked={b31Dir.LastAttackBlocked}.");

                // 5) SF 9 Will-o'-the-Wisp (0x00209D6C): power = 3 * (1 + other guarding enemies), always magic even under Amnesia
                var w31Wisp = new Wild3World(64);
                w31Wisp.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 50, 999) { Magic = 50, MagicDefense = 1, Fp = 0 }); // DEF 999 vs MGR 1
                var wisp0 = new Wild3Enemy("Wisp0", 5000, 10, 0, 10, 10, magic: 100, magicDefense: 0) { Status = Wild3Status.Amnesia };
                var wisp1 = new Wild3Enemy("Wisp1", 5000, 10, 0, 10, 10, magic: 100, magicDefense: 0);
                var wisp2 = new Wild3Enemy("Wisp2", 5000, 10, 0, 10, 10, magic: 100, magicDefense: 0);
                var b31Wisp = new Wild3Battle(0, w31Wisp, [wisp0, wisp1, wisp2], randomSeed: 3105, actions: acts31);
                w31Wisp.Party[0].Fp = 0;
                // 0 guarding allies -> power = 3 -> (100*3)*3/4 = 225 * (80..119)% = 180..267
                int wispBase = b31Wisp.ExecuteEnemyAction(0, 0, 385);
                if (wispBase < 170 || wispBase > 280)
                    throw new InvalidOperationException($"Wave 31: SF 9 Will-o'-the-Wisp with 0 guarding allies must use power=3 magic (even under Amnesia): got {wispBase}.");
                // Make allies 1 and 2 enter Guard stance (#357) -> power = 3 * (1 + 2) = 9 -> (100*9)*3/4 = 675 * (80..119)% = 540..803
                b31Wisp.ExecuteEnemyAction(1, 0, 357);
                b31Wisp.ExecuteEnemyAction(2, 0, 357);
                if (!b31Wisp.IsEnemyGuarding(1) || !b31Wisp.IsEnemyGuarding(2))
                    throw new InvalidOperationException("Wave 31: Enemy guard stance (#357) must mark _enemyGuarding.");
                w31Wisp.Party[0].Fp = 0;
                int wispBoosted = b31Wisp.ExecuteEnemyAction(0, 0, 385);
                if (wispBoosted < 520 || wispBoosted > 820)
                    throw new InvalidOperationException($"Wave 31: SF 9 Will-o'-the-Wisp with 2 guarding allies must use power=9: got {wispBoosted}.");
                b31Wisp.TickEndOfRoundStatusDurations();
                if (b31Wisp.IsEnemyGuarding(1) || b31Wisp.IsEnemyGuarding(2))
                    throw new InvalidOperationException("Wave 31: TickEndOfRoundStatusDurations must clear _enemyGuarding (0x002054C0).");
            }
            {
                // Wave 32 (SCUS_972.03 0x002155C0..0x00216928 Sandcraft & 0x00216DE0..0x002181B0 Lombardia):
                // 1) Lombardia FP gains: #110 & #118 grant +6 FP after damage, #114 Missile Might grants 0 FP
                var w32L = new Wild3World(64);
                w32L.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32L.UnlockTransport(Wild3Transport.Lombardia); w32L.SetTransport(Wild3Transport.Lombardia);
                var b32L = new Wild3Battle(0, w32L, [new Wild3Enemy("SkyFoe32", 99999, 20, 100, 10, 10)], randomSeed: 3201);
                w32L.Party[0].Fp = 10;
                b32L.ExecuteVehicleAction(0, 110, 0);
                if (w32L.Party[0].Fp != 16)
                    throw new InvalidOperationException($"Wave 32: Lombardia #110 must grant +6 FP (0x00217F20): expected 16, got {w32L.Party[0].Fp}.");
                b32L.ExecuteVehicleAction(0, 118, 0);
                if (w32L.Party[0].Fp != 22)
                    throw new InvalidOperationException($"Wave 32: Lombardia #118 Critical Dive must grant +6 FP (0x00217F38): expected 22, got {w32L.Party[0].Fp}.");
                b32L.ExecuteVehicleAction(0, 114, 0);
                if (w32L.Party[0].Fp != 22)
                    throw new InvalidOperationException($"Wave 32: Lombardia #114 Missile Might must grant 0 FP (0x00217ECC): expected 22, got {w32L.Party[0].Fp}.");

                // 2) Vehicle +FP% additive damage (0x00217E00), post-DEF 75% Enemy Shield (0x00217C38), and #115 +200% buff (0x00217E54)
                var w32A = new Wild3World(64); w32A.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32A.UnlockTransport(Wild3Transport.Lombardia); w32A.SetTransport(Wild3Transport.Lombardia);
                var b32A = new Wild3Battle(0, w32A, [new Wild3Enemy("SkyFoeA", 99999, 20, 100, 10, 10)], randomSeed: 3202);
                w32A.Party[0].Fp = 0;
                int lom0Fp = b32A.ExecuteVehicleAction(0, 110, 0).Magnitude;

                var w32B = new Wild3World(64); w32B.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32B.UnlockTransport(Wild3Transport.Lombardia); w32B.SetTransport(Wild3Transport.Lombardia);
                var b32B = new Wild3Battle(0, w32B, [new Wild3Enemy("SkyFoeB", 99999, 20, 100, 10, 10)], randomSeed: 3202);
                w32B.Party[0].Fp = 100;
                int lom100Fp = b32B.ExecuteVehicleAction(0, 110, 0).Magnitude;
                if (lom0Fp <= 0 || lom100Fp != lom0Fp * 2)
                    throw new InvalidOperationException($"Wave 32: Lombardia +FP% additive bonus (0x00217E00) must double damage at 100 FP: 0FP={lom0Fp}, 100FP={lom100Fp}.");

                var w32S = new Wild3World(64); w32S.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32S.UnlockTransport(Wild3Transport.Lombardia); w32S.SetTransport(Wild3Transport.Lombardia);
                var b32S = new Wild3Battle(0, w32S, [new Wild3Enemy("SkyShield", 99999, 20, 100, 10, 10) { DefenseBoosted = true }], randomSeed: 3202);
                w32S.Party[0].Fp = 0;
                int lomShielded = b32S.ExecuteVehicleAction(0, 110, 0).Magnitude;
                if (lomShielded != lom0Fp * 75 / 100)
                    throw new InvalidOperationException($"Wave 32: Vehicle Enemy Shield (+0x26F1) must scale post-DEF by 75/100 (0x00217C38): base={lom0Fp}, shielded={lomShielded}.");

                var w32Buff = new Wild3World(64); w32Buff.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32Buff.UnlockTransport(Wild3Transport.Lombardia); w32Buff.SetTransport(Wild3Transport.Lombardia);
                var b32Buff = new Wild3Battle(0, w32Buff, [new Wild3Enemy("SkyBuff", 99999, 20, 100, 10, 10)], randomSeed: 3202);
                w32Buff.Party[0].Fp = 50;
                b32Buff.ExecuteVehicleAction(0, 115, 0);
                w32Buff.Party[0].Fp = 0;
                int lomBuffed = b32Buff.ExecuteVehicleAction(0, 110, 0).Magnitude;
                if (lomBuffed != lom0Fp * 3)
                    throw new InvalidOperationException($"Wave 32: Lombardia #115 must add +200% (3x total at 0 FP, 0x00217E54): base={lom0Fp}, buffed={lomBuffed}.");

                // 3) #117 Draconic Gunblaze (Kind==2) bypasses Enemy Protect, IsMagicImmune, & ResistanceField, and gains +200% from #115
                var acts32 = new Wild3ActionRecord[500];
                acts32[498] = new Wild3ActionRecord(0, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 9);
                var w32G1 = new Wild3World(64); w32G1.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32G1.UnlockTransport(Wild3Transport.Lombardia); w32G1.SetTransport(Wild3Transport.Lombardia);
                var b32G1 = new Wild3Battle(0, w32G1, [new Wild3Enemy("SkyGb1", 99999, 20, 10, 10, 10, magicDefense: 50)], randomSeed: 3203, actions: acts32);
                w32G1.Party[0].Fp = 100;
                int gbBase32 = b32G1.PartyDraconicGunblaze(0, 100);

                var w32G2 = new Wild3World(64); w32G2.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32G2.UnlockTransport(Wild3Transport.Lombardia); w32G2.SetTransport(Wild3Transport.Lombardia);
                var b32G2 = new Wild3Battle(0, w32G2, [new Wild3Enemy("SkyGb2", 99999, 20, 10, 10, 10, magicDefense: 50) { MagicDefenseBoosted = true, TraitFlags = Wild3MonsterTraits.MagicImmune }], randomSeed: 3203, actions: acts32);
                b32G2.ExecuteEnemyAction(0, 0, 498); // ResistanceField
                w32G2.Party[0].Fp = 100;
                int gbBypass32 = b32G2.PartyDraconicGunblaze(0, 100);
                if (gbBase32 <= 0 || gbBypass32 != gbBase32)
                    throw new InvalidOperationException($"Wave 32: #117 Draconic Gunblaze (Kind==2) must bypass Protect, IsMagicImmune, & ResistanceField: base={gbBase32}, bypass={gbBypass32}.");

                // 4) Sandcraft attack FP gain (+6 hit / +2 0-dmg, 0x0021689C) & #105 Repair respects Disease
                var w32Sc = new Wild3World(64); w32Sc.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 100, 100, 50));
                w32Sc.UnlockTransport(Wild3Transport.Sandcraft); w32Sc.SetTransport(Wild3Transport.Sandcraft);
                var b32Sc = new Wild3Battle(0, w32Sc, [new Wild3Enemy("SandFoe", 99999, 20, 10, 10, 10), new Wild3Enemy("PhysImm", 99999, 20, 10, 10, 10) { TraitFlags = Wild3MonsterTraits.PhysicalImmune }], randomSeed: 3204);
                w32Sc.Party[0].Fp = 20;
                b32Sc.ExecuteVehicleAction(0, 100, 0); // hit (+6)
                if (w32Sc.Party[0].Fp != 26)
                    throw new InvalidOperationException($"Wave 32: Sandcraft #100 hit must grant +6 FP (0x00216920): expected 26, got {w32Sc.Party[0].Fp}.");
                b32Sc.ExecuteVehicleAction(0, 100, 1); // 0 dmg vs PhysicalImmune (+2)
                if (w32Sc.Party[0].Fp != 28)
                    throw new InvalidOperationException($"Wave 32: Sandcraft #100 0-damage must grant +2 FP (0x0021690C): expected 28, got {w32Sc.Party[0].Fp}.");
                w32Sc.Party[0].Hp = 1000;
                w32Sc.Party[0].Status = Wild3Status.Disease;
                w32Sc.Party[0].Fp = 50;
                b32Sc.ExecuteVehicleAction(0, 105, 0);
                if (w32Sc.Party[0].Hp != 1000)
                    throw new InvalidOperationException($"Wave 32: Sandcraft #105 Repair must respect Disease: hp={w32Sc.Party[0].Hp}.");
            }
            {
                // Wave 33 (SCUS_972.03 0x0018EE60, 0x00233EE8, 0x00231670..0x00232168):
                // 1) #50 Gella Boost (0x18EE60) sums ALL party slots including KO'd Drifters; LastGainedExp reflects leader #49 EXP Boost & KO/Amnesia
                var w33 = new Wild3World(64);
                w33.Party.Add(new Wild3PartyMember("Virginia", 20, 500, 100, 200, 20) { ExpBoostRank = 4 });
                w33.Party.Add(new Wild3PartyMember("Jet", 20, 500, 100, 50, 20) { Hp = 0, Status = Wild3Status.Fallen, GellaBoostRank = 4 });
                var b33 = new Wild3Battle(0, w33, [new Wild3Enemy("RichGob", 1, 10, 0, gellaReward: 100, expReward: 100)], randomSeed: 3301);
                b33.PartyAttack(0, 0);
                // KO'd Jet has GellaBoostRank 4 -> 25*4 = 100% -> guaranteed 2x Gella (200); Virginia has ExpBoostRank 4 -> 1.4x EXP (140)
                if (b33.LastGainedGella != 200 || b33.LastGainedExp != 140 || b33.LastGainedExpPerMember[0] != 140)
                    throw new InvalidOperationException($"Wave 33: #50 Gella Boost (KO ally, 0x18EE60) & LastGainedExp (#49 EXP Boost) mismatch: gella={b33.LastGainedGella}, exp={b33.LastGainedExp}/{b33.LastGainedExpPerMember[0]}.");

                // 2) Battle Chest Trap 10 (0x23210C) is opener-only EXP reset (ally 1 untouched)
                bool checkedT10Solo = false;
                for (int seed = 1; seed <= 30 && !checkedT10Solo; seed++)
                {
                    var wt = new Wild3World(64) { ExperienceTable = [7, 26, 63, 124, 215, 342, 511, 728, 999, 1463] };
                    wt.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 200, 20) { Luck = Wild3Luck.Worst, Experience = 1250 });
                    wt.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 50, 20) { Experience = 1300 });
                    var bt = new Wild3Battle(2, wt, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: seed, chestTrapId: 10, chestTrapRate: 100);
                    bt.PartyAttack(0, 0);
                    var ot = bt.ResolveBattleChest(open: true, openerMemberIndex: 0);
                    if (!ot.Disarmed)
                    {
                        if (wt.Party[0].Experience != 999 || wt.Party[1].Experience != 1310)
                            throw new InvalidOperationException($"Wave 33: Trap 10 Energy drain must reset opener EXP to 999 only without touching ally 1: p0={wt.Party[0].Experience}, p1={wt.Party[1].Experience}.");
                        checkedT10Solo = true;
                    }
                }
                if (!checkedT10Solo) throw new InvalidOperationException("Wave 33: Failed to trigger Trap 10 within 30 seeds.");

                // 3) Battle Chest Status Traps use Inoculation/TotalWard/Glass immunity (0x231CE0..0x231D28), NOT Guard-only #54 Status Lock
                bool checkedTrapWards = false;
                for (int seed = 1; seed <= 30 && !checkedTrapWards; seed++)
                {
                    var ww = new Wild3World(64);
                    // Opener 0 has Inoculation 4 (immune to Poison); Ally 1 has StatusLock 1 only (NOT immune out of Guard); Ally 2 has Glass (immune!)
                    ww.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 200, 20) { Luck = Wild3Luck.Worst, InoculationRank = 4 });
                    ww.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 50, 20) { StatusLockRank = 1 });
                    ww.Party.Add(new Wild3PartyMember("Clive", 10, 400, 40, 50, 20) { Status = Wild3Status.Glass });
                    var bw = new Wild3Battle(2, ww, [new Wild3Enemy("Gob", 1, 10, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100)], randomSeed: seed, chestTrapId: 3, chestTrapRate: 100);
                    bw.PartyAttack(0, 0);
                    var ow = bw.ResolveBattleChest(open: true, openerMemberIndex: 0);
                    if (!ow.Disarmed)
                    {
                        if (ww.Party[0].Status.HasFlag(Wild3Status.Poison) || !ww.Party[1].Status.HasFlag(Wild3Status.Poison) || ww.Party[2].Status.HasFlag(Wild3Status.Poison))
                            throw new InvalidOperationException($"Wave 33: Trap 3 Poison Gas immunity mismatch (Inoculation/StatusLock/Glass): p0={ww.Party[0].Status}, p1={ww.Party[1].Status}, p2={ww.Party[2].Status}.");
                        checkedTrapWards = true;
                    }
                }
                if (!checkedTrapWards) throw new InvalidOperationException("Wave 33: Failed to trigger Trap 3 within 30 seeds.");
            }
            {
                // Wave 34 (SCUS_972.03 0x0020B430, 0x0020B524..0x0020B7DC, 0x0020E26C, 0x001FF398, 0x0018EE60):
                // 1) Horseback (0x8000) blocks Confusion/Sleep/Paralysis/Glass/Bronze on both party & enemies, allows Poison/Disease/Amnesia/Misery,
                //    blocks #62 Synchronizer, and skips Stage 1 Rare Drop (0x58E340 & 0x8018)
                var w34H = new Wild3World(64);
                w34H.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 100, 300, 30) { Fp = 100 });
                w34H.UnlockTransport(Wild3Transport.Horse); w34H.SetTransport(Wild3Transport.Horse);
                var foe34 = new Wild3Enemy("HorseFoe", 5000, 20, 0, 10, 10, dropItemId: Wild3ItemIds.HealBerry, dropRate: 100, rareDropItemId: Wild3ItemIds.Ambrosia, rareDropRate: 100);
                var b34H = new Wild3Battle(0, w34H, [foe34], randomSeed: 3401);
                foreach (Wild3Status blocked in new[] { Wild3Status.Confusion, Wild3Status.Sleep, Wild3Status.Paralysis, Wild3Status.Glass, Wild3Status.Bronze })
                {
                    if (b34H.EnemyInflictStatus(0, 0, blocked))
                        throw new InvalidOperationException($"Wave 34: Horseback must block {blocked} on party (0x0020B430/0x0020B524).");
                    if (b34H.TryInflictEnemyStatus(0, blocked))
                        throw new InvalidOperationException($"Wave 34: Horseback must block {blocked} on enemy (0x0020B430/0x0020B524).");
                }
                if (!b34H.EnemyInflictStatus(0, 0, Wild3Status.Poison) || !b34H.TryInflictEnemyStatus(0, Wild3Status.Poison))
                    throw new InvalidOperationException("Wave 34: Horseback must still allow Poison (0x0020B428).");
                w34H.Party[0].Fp = 100;
                if (b34H.PartySleepArcana(0, 0) || foe34.Asleep)
                    throw new InvalidOperationException("Wave 34: Horseback must block #42 Sleep Arcana on enemies (0x0020B524).");
                w34H.Party[0].Fp = 100;
                if (b34H.PartySynchronizerArcana(0, 0))
                    throw new InvalidOperationException("Wave 34: Horseback must block #62 Synchronizer (0x0020E26C).");
                // Horseback skips Stage 1 Rare Drop (Ambrosia) and rolls Stage 2 normal drop (HealBerry)
                foe34.Hp = 1;
                b34H.PartyAttack(0, 0);
                if (b34H.DroppedItems.Contains(Wild3ItemIds.Ambrosia) || !b34H.DroppedItems.Contains(Wild3ItemIds.HealBerry))
                    throw new InvalidOperationException($"Wave 34: Horseback (0x8000) must skip Stage 1 Rare Drop (0x001FF398): drops=[{string.Join(',', b34H.DroppedItems)}].");

                // 2) Enemy Fallen (0x0020B7A4..0x0020B7DC): blocked by #59 Status Lock, Guard + #56 Status Guard, and Glass; enemy StatusLocked blocks Fallen
                var acts34 = new Wild3ActionRecord[300];
                acts34[250] = new Wild3ActionRecord(0, 0, 0, 0, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, SpecialStatusBits: 0x0002, TargetScope: 1); // Fallen
                var w34F = new Wild3World(64);
                w34F.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 100, 50, 30) { StatusLockRank = 1 });
                w34F.Party.Add(new Wild3PartyMember("Jet", 25, 1000, 100, 50, 30));
                var reaper34 = new Wild3Enemy("Reaper34", 5000, 20, 0, 10, 10, magic: 100) { StatusLocked = true };
                var b34F = new Wild3Battle(0, w34F, [reaper34], randomSeed: 3402, actions: acts34);
                b34F.PartyGuard(0); // Virginia guards with #56 Status Guard -> blocks Fallen
                b34F.ExecuteEnemyAction(0, 0, 250);
                if (w34F.Party[0].Hp <= 0 || !b34F.GetTriggeredPersonalSkills(0).Contains(56))
                    throw new InvalidOperationException($"Wave 34: Guard + #56 Status Guard must block Fallen (0x0020B7A8): hp={w34F.Party[0].Hp}.");
                w34F.Party[1].Fp = 100;
                b34F.PartyStatusLockArcana(1, 1); // Jet casts #59 Status Lock -> blocks Fallen
                b34F.ExecuteEnemyAction(0, 1, 250);
                if (w34F.Party[1].Hp <= 0)
                    throw new InvalidOperationException($"Wave 34: #59 Status Lock Arcana must block Fallen (0x0020B7D8): hp={w34F.Party[1].Hp}.");
                if (b34F.TryInflictEnemyStatus(0, Wild3Status.Fallen) || !b34F.LastEnemyStatusBlockedByLock)
                    throw new InvalidOperationException("Wave 34: Enemy StatusLocked (+0x26F9) must block Fallen (0x0020B7D8).");

                // 3) RollEncounterInitiative (0x0018EE10): KO'd party member's #55 Initiative & #53 Eagle Eye still count
                var w34Init = new Wild3World(64);
                w34Init.Party.Add(new Wild3PartyMember("Virginia", 25, 1000, 100, 50, 30));
                w34Init.Party.Add(new Wild3PartyMember("Jet", 25, 1000, 100, 50, 30) { Hp = 0, Status = Wild3Status.Fallen, InitiativeRank = 4, EagleEyeRank = 4 });
                if (Wild3Battle.RollEncounterInitiative(100, 0, 0, 0, w34Init.Party, new Random(1), w34Init) != Wild3EncounterInitiative.Preemptive)
                    throw new InvalidOperationException("Wave 34: KO'd party member's #55 Initiative rank must count in 0x0018EE10.");
                if (Wild3Battle.RollEncounterInitiative(0, 0, 0, 100, w34Init.Party, new Random(1), w34Init) != Wild3EncounterInitiative.Normal)
                    throw new InvalidOperationException("Wave 34: KO'd party member's #53 Eagle Eye rank must count in 0x0018EE10.");
            }
            {
                // Wave 35 (SCUS_972.03 0x0018DF80/0x004DD690, 0x00149644, 0x0018E090..0x0018E1DC, 0x00117084):
                // 1) RetailArmCritBonus (0x18DF80): Virginia=1, Jet=2, Clive=3, Gallows=0 (+ CritLevel)
                if (Wild3Battle.RetailArmCritBonus(0, 0) != 1 || Wild3Battle.RetailArmCritBonus(1, 0) != 2
                    || Wild3Battle.RetailArmCritBonus(2, 0) != 3 || Wild3Battle.RetailArmCritBonus(3, 0) != 0
                    || Wild3Battle.RetailArmCritBonus(2, 15) != 18)
                    throw new InvalidOperationException("Wave 35: RetailArmCritBonus (0x0018DF80/0x004DD690) mismatch.");

                // 2) Confused attacker cannot score Critical Hits (0x00149644)
                var w35C = new Wild3World(64);
                w35C.Party.Add(new Wild3PartyMember("Clive", 25, 2000, 100, 100, 20) { Drifter = 2, Luck = Wild3Luck.Best, CritLevel = 15, Status = Wild3Status.Confusion, Bullets = 99, MaxBullets = 99 });
                var b35C = new Wild3Battle(0, w35C, [new Wild3Enemy("Dummy35", 99999, 10, 0, 10, 10, eva: 0)], randomSeed: 3501);
                int hitsLandedConf = 0;
                for (int shot = 0; shot < 40; shot++)
                {
                    if (b35C.PartyAttack(0, 0) > 0) hitsLandedConf++;
                    if (b35C.LastAttackCritical)
                        throw new InvalidOperationException("Wave 35: Confused attacker must never score Critical Hit (0x00149644).");
                }
                if (hitsLandedConf < 5)
                    throw new InvalidOperationException($"Wave 35: Expected >= 5 non-skipped Confused shots, got {hitsLandedConf}.");

                // 3) ApplyLevelUp EffectiveMaxHp delta (0x0018E090..0x0018E1DC): preserves Medium HP% bonus in battle without slashing HP to base MaxHp, and honors KoCount on LVL Apple
                var w35Lv = new Wild3World(64) { ExperienceTable = [10, 20, 30] };
                var medTable35 = new Wild3MediumStatPercent[12];
                medTable35[1] = new Wild3MediumStatPercent(0, 0, 0, 0, 0, 0, 0, 20); // +20% MaxHP Medium (idx 0 = Fiery Rage / id 0)
                var m35 = new Wild3PartyMember("Virginia", 1, 1000, 50, 200, 20) { Hp = 1200 };
                w35Lv.Party.Add(m35);
                w35Lv.EquipMediumSlot(0, 0, 0);
                var b35Lv = new Wild3Battle(0, w35Lv, [new Wild3Enemy("ExpSlime", 1, 1, 0, gellaReward: 1, expReward: 15)], randomSeed: 3502, mediumStatBonuses: medTable35);
                m35.Hp = 1200; // full EffectiveBattleMaxHp (1000 * 1.20)
                b35Lv.PartyAttack(0, 0); // Levels up 1 -> 2: base MaxHp 1000 -> 1025, EffectiveBattleMaxHp 1200 -> 1230 (+30 HP!)
                if (w35Lv.EffectiveMaxHp(m35, medTable35) != 1230 || m35.Hp != 1230)
                    throw new InvalidOperationException($"Wave 35: Battle ApplyLevelUp must add EffectiveMaxHp delta without slashing HP to base MaxHp (0x0018E1A4): hp={m35.Hp}, effMax={w35Lv.EffectiveMaxHp(m35, medTable35)}.");

                var w35Ko = new Wild3World(64) { ExperienceTable = [10, 20, 30] };
                var m35Ko = new Wild3PartyMember("Jet", 1, 1000, 50, 50, 20) { KoCount = 1, Hp = 800 }; // EffectiveMaxHp = 800
                w35Ko.Party.Add(m35Ko);
                w35Ko.SetItemCount(Wild3ItemIds.LvlApple, 1);
                w35Ko.UseLvlApple(0); // base MaxHp 1000 -> 1025, EffectiveMaxHp 800 -> 820 (+20 HP!)
                if (w35Ko.EffectiveMaxHp(m35Ko) != 820 || m35Ko.Hp != 820)
                    throw new InvalidOperationException($"Wave 35: Out-of-battle ApplyLevelUp must honor KoCount EffectiveMaxHp (0x0018E1A4): hp={m35Ko.Hp}, effMax={w35Ko.EffectiveMaxHp(m35Ko)}.");

                // 4) #43 ECN Gauge Charge (0x00117084 -> 0x0018EE10): sums ranks across party members (not boolean holder count)
                var w35Ecn = new Wild3World(64);
                w35Ecn.Party.Add(new Wild3PartyMember("Virginia", 10, 400, 40, 20, 20) { EcnGaugeChargeRank = 3 });
                w35Ecn.Party.Add(new Wild3PartyMember("Jet", 10, 400, 40, 20, 20) { EcnGaugeChargeRank = 2 });
                if (w35Ecn.RetailPostBattleEcnRecharge() != 6)
                    throw new InvalidOperationException($"Wave 35: #43 ECN Gauge Charge (0x00117084/0x0018EE10) must sum ranks (1+3+2=6), got {w35Ecn.RetailPostBattleEcnRecharge()}.");
            }
            // Wave 36 SCUS_972.03 parity:
            // (1) ApplyEnemyDamage order (0x15C8D8..0x15CA90): Zone /5 -> Level*1000 cap -> 0x245370 Boss modifiers (Melody -350, Hobgob 2x)
            // (2) F#313 Gespenst Zone 13 shroud (0x24206C / 0x15CCD4): auto-opens shrouded, blocks non-Light damage, Light dispels & damages
            // (3) #146 Corpse Ring party heal-to-1-HP reversal (0x15CBF0..0x15CC30) on PartyHealEnemy / PartyHealArcanaOnEnemy
            // (4) Zone 9 ResistanceField /5 on #31 Heal & #18 Sacred Blood (0x15C968..0x15C9B0)
            // (5) #50 Pickpocket Arcana gating (Amnesia/Misery), Reflect, IsMagicImmune, and F#102 Siegfried Teardrop seal (0x14D92C/0x208E94/0x246BE4)
            {
                // 1) Melody (F#77) under Zone 8 DefenseField: raw ~1000 physical -> /5 (~200) -> -350 = 0 (NOT (1000-350)/5 = 130)
                var w36Mel = new Wild3World(64);
                w36Mel.Party.Add(new Wild3PartyMember("Virginia", 20, 800, 500, 20, 20) { Aim = 200, Fp = 0 });
                var mel36 = new Wild3Enemy("Melody", 5000, 10, 0, 10, 0, eva: 0);
                var z36Acts = new Wild3ActionRecord[500];
                z36Acts[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 8);
                z36Acts[498] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 6, ZoneId: 9);
                var b36Mel = new Wild3Battle(77, w36Mel, [mel36], randomSeed: 1, actions: z36Acts);
                b36Mel.ExecuteEnemyAction(0, 0, 497);
                int melDmg = b36Mel.PartyAttack(0, 0);
                if (melDmg != 0)
                    throw new InvalidOperationException($"Wave 36: Melody -350 (0x15CA8C) must run AFTER DefenseField /5 (0x15C938): expected 0, got {melDmg}.");

                // 2) F#313 Gespenst auto-opens with BattleFlagBit0Set=true, blocks non-Light damage (0x15CCD4), Light dispels & damages
                var w36G = new Wild3World(64);
                w36G.Party.Add(new Wild3PartyMember("Virginia", 30, 800, 200, 20, 20) { Magic = 200, Aim = 200, Fp = 100 });
                var gesp36 = new Wild3Enemy("Gespenst", 4000, 40, 10, 0, 10, eva: 0, monsterId: 187);
                var b36G = new Wild3Battle(313, w36G, [gesp36], randomSeed: 1);
                if (!b36G.BattleFlagBit0Set)
                    throw new InvalidOperationException("Wave 36: F#313 Gespenst must initialize shrouded (BattleFlagBit0Set=true, 0x00242080).");
                int shroudDmg = b36G.PartyAttack(0, 0);
                if (shroudDmg != 0 || gesp36.Hp != 4000 || !b36G.BattleFlagBit0Set)
                    throw new InvalidOperationException($"Wave 36: Shrouded F#313 Gespenst must block non-Light damage (0x0015CCD4): dmg={shroudDmg}, hp={gesp36.Hp}, flag={b36G.BattleFlagBit0Set}.");
                int lightDmg = b36G.PartyArcana(0, 0, fpCost: 10, element: Wild3Element.Light, power: 2);
                if (lightDmg <= 0 || gesp36.Hp >= 4000 || b36G.BattleFlagBit0Set)
                    throw new InvalidOperationException($"Wave 36: Light hit on F#313 Gespenst must dispel shroud and deal damage: dmg={lightDmg}, hp={gesp36.Hp}, flag={b36G.BattleFlagBit0Set}.");

                // 3) #146 Corpse Ring party heal-to-1-HP reversal (0x0015CC00..0x0015CC30)
                var w36Cr = new Wild3World(64);
                w36Cr.Party.Add(new Wild3PartyMember("Virginia", 30, 1000, 50, 20, 20) { Magic = 100, Fp = 100 });
                w36Cr.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                var crEnemy = new Wild3Enemy("Golem", 5000, 40, 20, 0, 10);
                var b36Cr = new Wild3Battle(1, w36Cr, [crEnemy], randomSeed: 1);
                int crRes = b36Cr.PartyHealArcanaOnEnemy(0, 0, fpCost: 12);
                if (crRes != -4999 || crEnemy.Hp != 1)
                    throw new InvalidOperationException($"Wave 36: #146 Corpse Ring party heal (0x0015CC1C) must drop target to 1 HP: res={crRes}, hp={crEnemy.Hp}.");

                // 4) Zone 9 ResistanceField divides #31 Heal & #18 Sacred Blood by 5 (0x0015C968..0x0015C9B0)
                var w36Rf = new Wild3World(64);
                w36Rf.Party.Add(new Wild3PartyMember("Gallows", 30, 2000, 50, 20, 20) { Hp = 100, Magic = 200, Fp = 100, Mtc = 2 });
                w36Rf.Party[0].SetMediumSlot(0, 3); // Raftina (#18 Sacred Blood)
                var b36RfNorm = new Wild3Battle(1, w36Rf, [new Wild3Enemy("Slime", 500, 10, 5, 0, 5)], randomSeed: 42);
                int healNorm = b36RfNorm.PartyHealArcana(0, 0, fpCost: 12);
                w36Rf.Party[0].Hp = 100; w36Rf.Party[0].Fp = 100;
                var b36RfZone = new Wild3Battle(1, w36Rf, [new Wild3Enemy("Slime", 500, 10, 5, 0, 5)], randomSeed: 42, actions: z36Acts);
                b36RfZone.ExecuteEnemyAction(0, 0, 498);
                int healZone = b36RfZone.PartyHealArcana(0, 0, fpCost: 12);
                if (healZone != healNorm / 5)
                    throw new InvalidOperationException($"Wave 36: ResistanceField must divide #31 Heal by 5 (0x0015C970): norm={healNorm}, zone={healZone}.");
                w36Rf.Party[0].Hp = 100; w36Rf.Party[0].Fp = 50; w36Rf.Party[0].Mtc = 2;
                int sbZone = b36RfZone.PartySummonGuardian(0, mediumSlot: 0);
                // 50% of 2000 + 1 = 1001, / 5 = 200
                if (sbZone != 200)
                    throw new InvalidOperationException($"Wave 36: ResistanceField must divide #18 Sacred Blood (Kind==3) by 5 (0x0015C97C): expected 200, got {sbZone}.");

                // 5) #50 Pickpocket Arcana: blocked by Amnesia/Misery, Reflect, IsMagicImmune, and seals F#102 Siegfried Teardrop
                var pickSpell = Wild3Catalog.ResolveMediumArcana(11)[1]; // #50 Pickpocket (32 FP)
                var w36Pk = new Wild3World(64);
                w36Pk.Party.Add(new Wild3PartyMember("Virginia", 30, 1000, 50, 20, 20) { Fp = 100, Status = Wild3Status.Amnesia });
                var pkFoe = new Wild3Enemy("Siegfried", 5000, 40, 20, 0, 10, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100);
                var b36Pk = new Wild3Battle(102, w36Pk, [pkFoe], randomSeed: 1);
                if (b36Pk.ExecuteArcanaSpell(0, pickSpell, 0).Succeeded || pkFoe.Stolen)
                    throw new InvalidOperationException("Wave 36: Amnesia must block #50 Pickpocket Arcana.");
                w36Pk.Party[0].Status = Wild3Status.None;
                w36Pk.Party[0].Fp = 100;
                pkFoe.Reflecting = true;
                Wild3ArcanaOutcome pkRefl = b36Pk.ExecuteArcanaSpell(0, pickSpell, 0);
                if (!pkRefl.Succeeded || pkFoe.Stolen || b36Pk.GetBattleCounter(0) != 0)
                    throw new InvalidOperationException("Wave 36: Reflect must bounce #50 Pickpocket without stealing or sealing Siegfried.");
                pkFoe.Reflecting = false;
                var immFoe = new Wild3Enemy("MagicNull", 5000, 40, 20, 0, 10, stealItemId: Wild3ItemIds.HealBerry, stealRate: 100) { TraitFlags = Wild3MonsterTraits.MagicImmune };
                var b36PkImm = new Wild3Battle(1, w36Pk, [immFoe], randomSeed: 1);
                w36Pk.Party[0].Fp = 100;
                Wild3ArcanaOutcome pkImm = b36PkImm.ExecuteArcanaSpell(0, pickSpell, 0);
                if (!pkImm.Succeeded || immFoe.Stolen || !b36PkImm.LastAttackNullifiedByTrait)
                    throw new InvalidOperationException("Wave 36: IsMagicImmune must nullify #50 Pickpocket without stealing.");
                w36Pk.Party[0].Fp = 100;
                Wild3ArcanaOutcome pkSieg = b36Pk.ExecuteArcanaSpell(0, pickSpell, 0);
                if (!pkSieg.Succeeded || !pkFoe.Stolen || b36Pk.GetBattleCounter(0) != 1)
                    throw new InvalidOperationException($"Wave 36: #50 Pickpocket Arcana on F#102 Siegfried must steal and seal Teardrop (c0=1): ok={pkSieg.Succeeded}, stolen={pkFoe.Stolen}, c0={b36Pk.GetBattleCounter(0)}.");
            }
            // Wave 37: SCUS_972.03 Kind==2 magic/Enemy Power formula (0x212C38..0x212E58, no *3/4, no #45 Necronomicon, no #28 DEF Null),
            // enemy DrainsHp under #146 Corpse Ring (0x15CC34) & caster Disease (0x213E9C), F#313 Gespenst Zone 13 Darkness (0x24206C/0x15CD28),
            // Mystic Kind==4 KizimFire/AndroSeal/Gems Invisible clear & MagicImmune/Zone9 bypass, Inn Rest EffectiveMaxHp (0x1B5338), & Camp CorpseRing gating (0x18CA0C).
            {
                // 1) Kind==2 EnemyMagicAttack omits *3/4 compared to Kind==1 Arcana (0x00212C38 vs 0x00212A54)
                var w37Mag = new Wild3World(32);
                w37Mag.Party.Add(new Wild3PartyMember("Virginia", 20, 5000, 30, 10, 10) { Hp = 5000, Fp = 0 });
                var foeK1 = new Wild3Enemy("Mage1", 5000, 10, 10, 0, 0, magic: 100);
                var foeK2 = new Wild3Enemy("Mage2", 5000, 10, 10, 0, 0, magic: 100);
                var b37K1 = new Wild3Battle(1, w37Mag, [foeK1], randomSeed: 37);
                int k1Dmg = b37K1.EnemyMagicAttack(0, 0, actionPower: 4, isArcanaKind: true);
                w37Mag.Party[0].Hp = 5000; w37Mag.Party[0].Fp = 0;
                var b37K2 = new Wild3Battle(1, w37Mag, [foeK2], randomSeed: 37);
                int k2Dmg = b37K2.EnemyMagicAttack(0, 0, actionPower: 4, isArcanaKind: false);
                if (k1Dmg <= 0 || k2Dmg <= k1Dmg || Math.Abs(k1Dmg * 4 - k2Dmg * 3) > 8)
                    throw new InvalidOperationException($"Wave 37: Kind==2 EnemyMagicAttack must omit *3/4 (0x212C38): k1={k1Dmg}, k2={k2Dmg}.");

                // 2) PartyUseCopiedEnemyPower: Kind==2 omits *3/4 and ignores #45 Necronomicon (0x20D7EC) & #28 DEF Null (0x212D00)
                var w37Ep = new Wild3World(32);
                w37Ep.Party.Add(new Wild3PartyMember("Gallows", 40, 1500, 30, 10, 10) { Magic = 80, Fp = 100, NecronomiconRank = 4, DefNullRank = 4, Luck = Wild3Luck.Best });
                var epActs = new Wild3ActionRecord[500];
                epActs[33] = new Wild3ActionRecord(0x01, 16, 16, 4, 0, 0, Kind: 1, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1);
                epActs[228] = new Wild3ActionRecord(0x01, 16, 16, 4, 0, 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1);
                w37Ep.Party[0].SetCopiedEnemyPowers([33, 228]);
                var epTarget1 = new Wild3Enemy("Dummy1", 9000, 10, 10, 0, 0, magicDefense: 60);
                var epTarget2 = new Wild3Enemy("Dummy2", 9000, 10, 10, 0, 0, magicDefense: 60);
                var b37EpK2 = new Wild3Battle(1, w37Ep, [epTarget2], randomSeed: 37, actions: epActs);
                int epK2 = b37EpK2.PartyUseCopiedEnemyPower(0, 228, 0);
                if (epK2 <= 0 || b37EpK2.GetTriggeredPersonalSkills(0).Contains(45) || b37EpK2.LastAttackDefNull)
                    throw new InvalidOperationException($"Wave 37: Kind==2 Enemy Power must NOT trigger #45 Necronomicon or #28 DEF Null: dmg={epK2}, necro={b37EpK2.GetTriggeredPersonalSkills(0).Contains(45)}, defNull={b37EpK2.LastAttackDefNull}.");
                w37Ep.Party[0].Fp = 100; w37Ep.Party[0].NecronomiconRank = 0; w37Ep.Party[0].DefNullRank = 0;
                var b37EpK1 = new Wild3Battle(1, w37Ep, [epTarget1], randomSeed: 37, actions: epActs);
                int epK1 = b37EpK1.PartyUseCopiedEnemyPower(0, 33, 0);
                if (epK1 <= 0 || epK2 <= epK1)
                    throw new InvalidOperationException($"Wave 37: Kind==2 Enemy Power must omit *3/4 vs Kind==1 Arcana: k1={epK1}, k2={epK2}.");

                // 3) Enemy DrainsHp attacks zeroed by #146 Corpse Ring (0x15CC34) & caster Disease (0x213E9C), across standard & SF=25
                var drainActs = new Wild3ActionRecord[500];
                drainActs[202] = new Wild3ActionRecord(0x00, 0, 0, 3, 0x80, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1);
                drainActs[495] = new Wild3ActionRecord(0x00, 0, 0, 3, 0x80, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 25, ActionSubKind: 1, TargetScope: 1);
                var w37Dr = new Wild3World(32);
                w37Dr.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 30, 10, 10) { Hp = 2000, Defense = 10, Fp = 0 });
                var drFoe202 = new Wild3Enemy("Vamp", 2000, 120, 10, 0, 0, magic: 120)
                {
                    Hp = 1000, Status = Wild3Status.Disease,
                    AiRules = [new Wild3MonsterAiRule(0, 202, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var drFoe495 = new Wild3Enemy("Devourer", 2000, 120, 10, 0, 0, magic: 120)
                {
                    Hp = 1000, Status = Wild3Status.Disease,
                    AiRules = [new Wild3MonsterAiRule(0, 495, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b37Dr = new Wild3Battle(1, w37Dr, [drFoe202, drFoe495], randomSeed: 37, actions: drainActs);
                int disDr1 = b37Dr.EnemyTakeTurn(0, 0);
                int disDr2 = b37Dr.EnemyTakeTurn(1, 0);
                if (disDr1 != 0 || disDr2 != 0 || w37Dr.Party[0].Hp != 2000 || drFoe202.Hp != 1000 || drFoe495.Hp != 1000)
                    throw new InvalidOperationException($"Wave 37: Enemy caster Disease must zero DrainsHp damage & heal (0x213E9C): d1={disDr1}, d2={disDr2}, pHp={w37Dr.Party[0].Hp}, e1={drFoe202.Hp}, e2={drFoe495.Hp}.");
                drFoe202.Status = Wild3Status.None;
                drFoe495.Status = Wild3Status.None;
                w37Dr.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                w37Dr.Party[0].Hp = 1;
                int crDr1 = b37Dr.EnemyTakeTurn(0, 0);
                int crDr2 = b37Dr.EnemyTakeTurn(1, 0);
                if (crDr1 != 0 || crDr2 != 0 || w37Dr.Party[0].Hp != 1 || drFoe202.Hp != 1000 || drFoe495.Hp != 1000)
                    throw new InvalidOperationException($"Wave 37: #146 Corpse Ring must zero enemy DrainsHp damage & heal (0x15CC34): d1={crDr1}, d2={crDr2}, pHp={w37Dr.Party[0].Hp}, e1={drFoe202.Hp}, e2={drFoe495.Hp}.");

                // 4) F#313 Gespenst opens in Zone 13 Darkness (0x24206C); overwriting Zone 13 lifts shroud (0x15CD28)
                var w37G = new Wild3World(32);
                w37G.Party.Add(new Wild3PartyMember("Virginia", 30, 1500, 120, 20, 20, 6) { Magic = 120, Fp = 100, Aim = 200 });
                var zoneActs = new Wild3ActionRecord[500];
                zoneActs[365] = new Wild3ActionRecord(0x10, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 4);
                var gesp37 = new Wild3Enemy("Gespenst", 4000, 60, 10, 0, 0, eva: 0, monsterId: 187)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 365, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b37G = new Wild3Battle(313, w37G, [gesp37], randomSeed: 37, actions: zoneActs);
                if (b37G.ActiveFieldZone != Wild3BattleFieldZone.Darkness || !b37G.BattleFlagBit0Set)
                    throw new InvalidOperationException($"Wave 37: F#313 Gespenst must open with Darkness (Zone 13) + BattleFlagBit0Set: zone={b37G.ActiveFieldZone}, flag={b37G.BattleFlagBit0Set}.");
                if (b37G.PartyAttack(0, 0) != 0)
                    throw new InvalidOperationException("Wave 37: Gespenst shroud must block physical damage while Darkness Zone 13 is active.");
                // SCUS_972.03 0x0020F72C: active Zone 13 blocks WaterZone overwrite; Reset (#56) or Light lifts Darkness.
                b37G.EnemyTakeTurn(0, 0);
                if (b37G.ActiveFieldZone != Wild3BattleFieldZone.Darkness || b37G.FieldZoneTurnsRemaining != 10000)
                    throw new InvalidOperationException($"Wave 37: Zone 13 Darkness must block Flags1&0x20 overwrite (0x20F72C): zone={b37G.ActiveFieldZone}, rem={b37G.FieldZoneTurnsRemaining}.");
                w37G.Party[0].Fp = 100;
                b37G.PartyResetArcana(0);
                if (b37G.ActiveFieldZone != Wild3BattleFieldZone.None || b37G.PartyAttack(0, 0) <= 0)
                    throw new InvalidOperationException($"Wave 37: Resetting Zone 13 Darkness must lift Gespenst shroud (0x15CD34): zone={b37G.ActiveFieldZone}, hp={gesp37.Hp}.");

                // 5) PartyMystic KizimFire (#180) & AndroSeal (#183) (Kind==4): bypass IsMagicImmune & Zone 9 ResistanceField, set LastAttackerMemberIndex, & clear Invisible
                var w37My = new Wild3World(32);
                w37My.Party.Add(new Wild3PartyMember("Virginia", 30, 1500, 60, 20, 20) { Hp = 100, Magic = 120, Fp = 100, SosInvisibleRank = 1 });
                w37My.SetItemCount(Wild3ItemIds.KizimFire, 1);
                w37My.SetItemCount(Wild3ItemIds.AndroSeal, 1);
                var rfActs = new Wild3ActionRecord[500];
                rfActs[498] = new Wild3ActionRecord(0x00, 0, 0, 0, 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 9);
                var immZoneFoe = new Wild3Enemy("NullZone", 8000, 20, 10, 0, 0, magicDefense: 10)
                {
                    TraitFlags = Wild3MonsterTraits.MagicImmune,
                    AiRules = [new Wild3MonsterAiRule(0, 498, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b37My = new Wild3Battle(1, w37My, [immZoneFoe], randomSeed: 37, actions: rfActs);
                b37My.EnemyTakeTurn(0, 0); // activate ResistanceField (Zone 9)
                int kfPlain = b37My.PartyMystic(0, Wild3ItemIds.KizimFire);
                w37My.Party[0].Fp = 100;
                int asPlain = b37My.PartyMystic(0, Wild3ItemIds.AndroSeal);
                if (kfPlain <= 0 || asPlain <= 0 || immZoneFoe.LastAttackerMemberIndex != 0 || b37My.IsInvisible(0))
                    throw new InvalidOperationException($"Wave 37: Mystic KizimFire/AndroSeal (Kind==4) must bypass MagicImmune, set LastAttacker, & clear Invisible: kf={kfPlain}, as={asPlain}, lastAtk={immZoneFoe.LastAttackerMemberIndex}, inv={b37My.IsInvisible(0)}.");

                // 6) Inn Rest / FullRestoreAtScriptRest uses EffectiveMaxHp (0x001B5338) & Camp CorpseRing blocks healing items 0,1,2,13,15 (0x0018CA0C)
                var w37Rest = new Wild3World(32);
                w37Rest.Gella = 500;
                var m37 = new Wild3PartyMember("Virginia", 20, 1000, 40, 20, 20) { Hp = 200, KoCount = 2 };
                m37.SetMediumSlot(0, 10); // Zephyr (+50% HP)
                var med37 = new Wild3MediumStatPercent[12];
                med37[Wild3World.MediumStatTableIndex(10)] = new Wild3MediumStatPercent(0, 0, 0, 0, 0, 0, 0, 50);
                w37Rest.Party.Add(m37);
                w37Rest.RestAtInn(50, med37);
                if (m37.Hp != 1500)
                    throw new InvalidOperationException($"Wave 37: RestAtInn must restore HP to EffectiveMaxHp (1500 with +50% Medium), got {m37.Hp}.");
                w37Rest.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                w37Rest.SetItemCount(Wild3ItemIds.Nectar, 2);
                w37Rest.SetItemCount(Wild3ItemIds.Ambrosia, 2);
                m37.KoCount = 1;
                m37.Status = Wild3Status.Poison;
                if (w37Rest.UseItemOutOfBattle(Wild3ItemIds.Nectar, 0, out _) || w37Rest.UseItemOutOfBattle(Wild3ItemIds.Ambrosia, 0, out _))
                    throw new InvalidOperationException("Wave 37: #146 Corpse Ring must disable Camp Nectar (#13) and Ambrosia (#15) (0x0018CA0C).");
                w37Rest.FullRestoreAtScriptRest(new Random(37), med37);
                if (m37.Hp != 1)
                    throw new InvalidOperationException($"Wave 37: FullRestoreAtScriptRest with #146 Corpse Ring must clamp HP to EffectiveMaxHp (1), got {m37.Hp}.");
            }
            {
                // Wave 38 (SCUS_972.03 0x001FE6A0, 0x00205F98..0x002060AC, 0x0020786C, 0x00215BAC..0x00215D34, 0x002170C8..0x002173D0, 0x00217E54..0x00217EAC):
                // 1) Lombardia #115 Overdrive (0x5BE70E): non-refreshing 3..6 timer, doubles ALL FP gains (0x1FE6A4),
                //    and on expiration arms 3 turns of Overheat (0x5BE710) with +200% (3x) incoming damage (0x217E94).
                var w38L = new Wild3World(64);
                w38L.UnlockTransport(Wild3Transport.Lombardia);
                w38L.SetTransport(Wild3Transport.Lombardia);
                w38L.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 30, 50, 6) { Fp = 50, Eva = 0 });
                var b38L = new Wild3Battle(0, w38L, [new Wild3Enemy("SkyBoss38", 99999, 120, 20, 10, 10, aim: 999)], randomSeed: 3801);
                w38L.Party[0].Fp = 50;
                if (!b38L.ExecuteVehicleAction(0, 115, 0).Succeeded || b38L.LombardiaOverdriveTurns is < 3 or > 6)
                    throw new InvalidOperationException($"Wave 38: Lombardia #115 Overdrive must arm 3..6 turns (0x5BE70E), got {b38L.LombardiaOverdriveTurns}.");
                int odStart = b38L.LombardiaOverdriveTurns;
                b38L.TickEndOfRoundStatusDurations();
                if (b38L.LombardiaOverdriveTurns != odStart - 1)
                    throw new InvalidOperationException($"Wave 38: Lombardia Overdrive must decrement by 1 at EOR: {odStart} -> {b38L.LombardiaOverdriveTurns}.");
                // Non-refresh while active (0x217284)
                b38L.ExecuteVehicleAction(0, 115, 0);
                if (b38L.LombardiaOverdriveTurns != odStart - 1)
                    throw new InvalidOperationException($"Wave 38: Lombardia #115 must not refresh while active: expected {odStart - 1}, got {b38L.LombardiaOverdriveTurns}.");
                // Double FP gain during Overdrive (0x1FE6A4: #110 grants +6 * 2 = +12 FP)
                w38L.Party[0].Fp = 10;
                b38L.ExecuteVehicleAction(0, 110, 0);
                if (w38L.Party[0].Fp != 22)
                    throw new InvalidOperationException($"Wave 38: Lombardia #115 Overdrive must double FP gains (+12 for #110, 0x1FE6A4): expected 22, got {w38L.Party[0].Fp}.");
                // Tick Overdrive down to 0 -> must arm 3 turns of Overheat (0x5BE710 = 3)
                while (b38L.LombardiaOverdriveTurns > 0) b38L.TickEndOfRoundStatusDurations();
                if (b38L.LombardiaOverheatTurns != 3)
                    throw new InvalidOperationException($"Wave 38: Lombardia Overdrive expiry must arm 3 turns of Overheat (0x5BE710): got {b38L.LombardiaOverheatTurns}.");
                // Verify Overheat deals 3x (+200%) incoming damage compared to an identical non-overheated Lombardia battle
                var w38Base = new Wild3World(64);
                w38Base.UnlockTransport(Wild3Transport.Lombardia);
                w38Base.SetTransport(Wild3Transport.Lombardia);
                w38Base.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 30, 50, 6) { Fp = 0, Eva = 0 });
                var b38Base = new Wild3Battle(0, w38Base, [new Wild3Enemy("SkyBoss38B", 99999, 120, 20, 10, 10, aim: 999)], randomSeed: 3802);
                w38Base.Party[0].Fp = 0;
                var w38Heat = new Wild3World(64);
                w38Heat.UnlockTransport(Wild3Transport.Lombardia);
                w38Heat.SetTransport(Wild3Transport.Lombardia);
                w38Heat.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 30, 50, 6) { Fp = 0, Eva = 0 });
                var b38Heat = new Wild3Battle(0, w38Heat, [new Wild3Enemy("SkyBoss38H", 99999, 120, 20, 10, 10, aim: 999)], randomSeed: 3802);
                b38Heat.ExecuteVehicleAction(0, 115, 0);
                while (b38Heat.LombardiaOverdriveTurns > 0) b38Heat.TickEndOfRoundStatusDurations();
                w38Heat.Party[0].Fp = 0;
                int dmgNormalLom = b38Base.EnemyAttack(0, 0);
                int dmgOverheatLom = b38Heat.EnemyAttack(0, 0);
                if (dmgNormalLom <= 0 || dmgOverheatLom != dmgNormalLom * 3)
                    throw new InvalidOperationException($"Wave 38: Lombardia Overheat (0x5BE710) must deal 3x incoming damage (0x217E94): normal={dmgNormalLom}, overheat={dmgOverheatLom}.");
                // Overheat decrements 3 -> 2 -> 1 -> 0 across 3 EORs
                b38Heat.TickEndOfRoundStatusDurations();
                b38Heat.TickEndOfRoundStatusDurations();
                b38Heat.TickEndOfRoundStatusDurations();
                if (b38Heat.LombardiaOverheatTurns != 0)
                    throw new InvalidOperationException($"Wave 38: Lombardia Overheat must expire after 3 EORs, got {b38Heat.LombardiaOverheatTurns}.");

                // 2) Lombardia #114 Missile Might (0x2171DC: 16/10 = 1.6x of #110) & #112/#113 non-refresh timers
                var w38M1 = new Wild3World(64); w38M1.UnlockTransport(Wild3Transport.Lombardia); w38M1.SetTransport(Wild3Transport.Lombardia);
                w38M1.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 30, 50, 6) { Fp = 0 });
                var b38M1 = new Wild3Battle(0, w38M1, [new Wild3Enemy("Target", 99999, 10, 20, 10, 10)], randomSeed: 3803);
                w38M1.Party[0].Fp = 0;
                int dmg110 = b38M1.ExecuteVehicleAction(0, 110, 0).Magnitude;
                var w38M2 = new Wild3World(64); w38M2.UnlockTransport(Wild3Transport.Lombardia); w38M2.SetTransport(Wild3Transport.Lombardia);
                w38M2.Party.Add(new Wild3PartyMember("Virginia", 30, 9999, 100, 30, 50, 6) { Fp = 0 });
                var b38M2 = new Wild3Battle(0, w38M2, [new Wild3Enemy("Target", 99999, 10, 20, 10, 10)], randomSeed: 3803);
                w38M2.Party[0].Fp = 0;
                int dmg114 = b38M2.ExecuteVehicleAction(0, 114, 0).Magnitude;
                if (dmg110 <= 0 || Math.Abs(dmg114 - dmg110 * 16 / 10) > 2)
                    throw new InvalidOperationException($"Wave 38: Lombardia #114 Missile Might must be 16/10 (1.6x) of #110 (0x2171DC): #110={dmg110}, #114={dmg114}.");

                // 3) Lombardia #116 Heal (0x2172E4) & Sandcraft #105 Repair (0x215C64) use MAG * (80..119), independent of MaxHp
                var w38H = new Wild3World(64); w38H.UnlockTransport(Wild3Transport.Lombardia); w38H.SetTransport(Wild3Transport.Lombardia);
                w38H.Party.Add(new Wild3PartyMember("Virginia", 30, 99999, 50, 30, 20, 6) { Hp = 1, Fp = 100, Magic = 40 });
                var b38H = new Wild3Battle(0, w38H, [new Wild3Enemy("Target", 99999, 10, 20, 10, 10)], randomSeed: 3804);
                w38H.Party[0].Fp = 100;
                int lomHeal = b38H.ExecuteVehicleAction(0, 116, 0).Magnitude;
                // MAG=40 -> 40 * (80..119) = 3200..4760 (old synthetic 35% of 99999 would be ~35000!)
                if (lomHeal < 40 * 80 || lomHeal > 40 * 119)
                    throw new InvalidOperationException($"Wave 38: Lombardia #116 Heal must be MAG*(80..119) (3200..4760, 0x2172E4), got {lomHeal}.");

                var w38R = new Wild3World(64); w38R.UnlockTransport(Wild3Transport.Sandcraft); w38R.SetTransport(Wild3Transport.Sandcraft);
                w38R.Party.Add(new Wild3PartyMember("Virginia", 30, 99999, 50, 30, 20, 6) { Hp = 1, Fp = 100, Magic = 35 });
                var b38R = new Wild3Battle(0, w38R, [new Wild3Enemy("Target", 99999, 10, 20, 10, 10)], randomSeed: 3805);
                w38R.Party[0].Fp = 100;
                int scHeal = b38R.ExecuteVehicleAction(0, 105, 0).Magnitude;
                // MAG=35 -> 35 * (80..119) = 2800..4165 (old synthetic 40% of 99999 would be ~40000!)
                if (scHeal < 35 * 80 || scHeal > 35 * 119)
                    throw new InvalidOperationException($"Wave 38: Sandcraft #105 Repair must be MAG*(80..119) (2800..4165, 0x215C64), got {scHeal}.");

                // 4) Sandcraft #104 (0x5BE698[crewIdx]): non-refreshing 3..6 timer, persists across EOR, ticks down on crew Sandcraft action (0x204EB0)
                var w38Sc = new Wild3World(64); w38Sc.UnlockTransport(Wild3Transport.Sandcraft); w38Sc.SetTransport(Wild3Transport.Sandcraft);
                w38Sc.Party.Add(new Wild3PartyMember("Virginia", 30, 5000, 80, 30, 50, 6) { Fp = 100, Rfx = 40 });
                var b38Sc = new Wild3Battle(0, w38Sc, [new Wild3Enemy("SandFoe38", 99999, 10, 20, 10, 10)], randomSeed: 3806);
                w38Sc.Party[0].Fp = 100;
                b38Sc.ExecuteVehicleAction(0, 104, 0);
                int scSpd0 = b38Sc.GetSandcraftSpeedTurns(0);
                if (scSpd0 is < 3 or > 6 || !b38Sc.IsMemberHasted(0))
                    throw new InvalidOperationException($"Wave 38: Sandcraft #104 must arm 3..6 action timer (0x5BE698), got {scSpd0}.");
                b38Sc.TickEndOfRoundStatusDurations();
                if (b38Sc.GetSandcraftSpeedTurns(0) != scSpd0)
                    throw new InvalidOperationException($"Wave 38: Sandcraft #104 timer must NOT tick at EOR (ticks on crew action 0x204EB0): {scSpd0} -> {b38Sc.GetSandcraftSpeedTurns(0)}.");
                b38Sc.ExecuteVehicleAction(0, 100, 0);
                if (b38Sc.GetSandcraftSpeedTurns(0) != scSpd0 - 1)
                    throw new InvalidOperationException($"Wave 38: Sandcraft #104 timer must decrement on crew action (0x204EB0): {scSpd0} -> {b38Sc.GetSandcraftSpeedTurns(0)}.");
            }
            {
                // Wave 39 (SCUS_972.03 0x0020B738, 0x0020B7D8, 0x0020C8B0..0x0020CC9C, 0x0020F9C0..0x0020FA9C, 0x00213A7C..0x00213DA0, 0x0015C970):
                // 1) #19 Justine Attack blocked by enemy StatusLocked (0x20B7D8), Glass (0x20FA38), & Full Bronze (0x20F9C0).
                var w39J = new Wild3World(64);
                var m39J = new Wild3PartyMember("Virginia", 30, 2000, 80, 60, 30, 6) { Fp = 100, Mtc = 5 };
                m39J.SetMediumSlot(0, 4); // Justine (Action #19)
                w39J.Party.Add(m39J);
                var eLocked = new Wild3Enemy("LockedFoe", 5000, 10, 10, 10, 10) { StatusLocked = true };
                var eGlass = new Wild3Enemy("GlassFoe", 5000, 10, 10, 10, 10) { Status = Wild3Status.Glass, GlassTurns = 2 };
                var eBronze = new Wild3Enemy("BronzeFoe", 5000, 10, 10, 10, 10) { Status = Wild3Status.Bronze, BronzeStage = 5 };
                var eOpen = new Wild3Enemy("OpenFoe", 5000, 10, 10, 10, 10);
                var b39J = new Wild3Battle(0, w39J, [eLocked, eGlass, eBronze, eOpen], randomSeed: 3901);
                m39J.Fp = 100;
                int koJustine = b39J.PartySummonGuardian(0, 0);
                if (koJustine != 1 || !eLocked.Alive || !eGlass.Alive || !eBronze.Alive || eOpen.Alive)
                    throw new InvalidOperationException($"Wave 39: #19 Justine Attack must be blocked by StatusLocked/Glass/Bronze5 (0x20B7D8/0x20F9C0): ko={koJustine}, locked={eLocked.Alive}, glass={eGlass.Alive}, bronze={eBronze.Alive}, open={eOpen.Alive}.");

                // 2) Bronze re-infliction does NOT stack (0x20B738), & Glass/Bronze5 block all status infliction on enemies and party (0x20F9C0..0x20FA9C).
                var w39B = new Wild3World(64);
                w39B.Party.Add(new Wild3PartyMember("Virginia", 30, 2000, 80, 60, 30, 6));
                var e39B = new Wild3Enemy("StatueFoe", 5000, 10, 10, 10, 10);
                var b39B = new Wild3Battle(0, w39B, [e39B], randomSeed: 3902);
                if (!b39B.EnemyInflictStatus(0, 0, Wild3Status.Bronze) || b39B.GetPartyBronzeStage(0) != 1)
                    throw new InvalidOperationException("Wave 39: Initial party Bronze infliction failed.");
                if (b39B.EnemyInflictStatus(0, 0, Wild3Status.Bronze) || b39B.GetPartyBronzeStage(0) != 1)
                    throw new InvalidOperationException($"Wave 39: Re-inflicting Bronze on party must not advance stage (0x20B738), got stage {b39B.GetPartyBronzeStage(0)}.");
                if (!b39B.TryInflictEnemyStatus(0, Wild3Status.Bronze) || e39B.BronzeStage != 1)
                    throw new InvalidOperationException("Wave 39: Initial enemy Bronze infliction failed.");
                if (b39B.TryInflictEnemyStatus(0, Wild3Status.Bronze) || e39B.BronzeStage != 1)
                    throw new InvalidOperationException($"Wave 39: Re-inflicting Bronze on enemy must not advance stage (0x20B738), got stage {e39B.BronzeStage}.");
                e39B.Status = Wild3Status.Glass; e39B.GlassTurns = 2; e39B.BronzeStage = 0;
                if (b39B.TryInflictEnemyStatus(0, Wild3Status.Poison) || e39B.Status.HasFlag(Wild3Status.Poison))
                    throw new InvalidOperationException("Wave 39: Glass enemy must block all status infliction (0x20FA38).");

                // 3) Enemy Steal Gella (0x20CAF0): exact Gella/10 (0 when Gella < 10) and 1-steal cap per enemy (-0x5BA0 == -1).
                var acts39 = new Wild3ActionRecord[500];
                acts39[345] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x04, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1);
                acts39[496] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x00, Flags1: 0x08, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1);
                var w39S = new Wild3World(64) { Gella = 9 };
                w39S.Party.Add(new Wild3PartyMember("Virginia", 20, 1000, 50, 50, 20, 6) { Eva = 0 });
                w39S.SetItemCount(Wild3ItemIds.Nectar, 5);     // #13 excluded from Enemy Steal Item
                w39S.SetItemCount(Wild3ItemIds.TinyFlower, 5); // #16 excluded from Enemy Steal Item
                w39S.SetItemCount(25, 5);                      // >20 excluded from Enemy Steal Item
                var b39S = new Wild3Battle(0, w39S, [new Wild3Enemy("Thief39", 5000, 10, 10, 10, 10, aim: 200)], randomSeed: 3903, actions: acts39);
                b39S.ExecuteEnemyAction(0, 0, 496);
                if (b39S.LastEnemyStolenGella != 0 || w39S.Gella != 9)
                    throw new InvalidOperationException($"Wave 39: Enemy Steal Gella must steal 0 when Gella < 10 (0x20CB70): stolen={b39S.LastEnemyStolenGella}, gella={w39S.Gella}.");
                w39S.Gella = 55;
                b39S.ExecuteEnemyAction(0, 0, 496); // 55 / 10 = 5 (not 10!)
                if (b39S.LastEnemyStolenGella != 5 || w39S.Gella != 50)
                    throw new InvalidOperationException($"Wave 39: Enemy Steal Gella must steal exact Gella/10 (5 of 55, 0x20CB48): stolen={b39S.LastEnemyStolenGella}, gella={w39S.Gella}.");
                b39S.ExecuteEnemyAction(0, 0, 496); // second steal by same enemy blocked (-0x5BA0 != -1)
                if (b39S.LastEnemyStolenGella != 0 || w39S.Gella != 50)
                    throw new InvalidOperationException($"Wave 39: Same enemy must not steal Gella twice (0x20CB28): stolen={b39S.LastEnemyStolenGella}, gella={w39S.Gella}.");
                // Enemy Steal Item must never steal #13 Nectar, #16 Tiny Flower, or itemId > 20 (0x20C9BC..0x20CA24)
                for (int r = 0; r < 10; r++) b39S.ExecuteEnemyAction(0, 0, 345);
                if (w39S.GetItemCount(Wild3ItemIds.Nectar) != 5 || w39S.GetItemCount(Wild3ItemIds.TinyFlower) != 5 || w39S.GetItemCount(25) != 5)
                    throw new InvalidOperationException("Wave 39: Enemy Steal Item must exclude #13 Nectar, #16 Tiny Flower, and items > 20 (0x20C9BC).");
                // Stock all 19 stealable slots -> first steal succeeds, second steal by same enemy is blocked (-0x5B9C != -1)
                for (int si = 0; si <= 20; si++) if (si is not (13 or 16)) w39S.SetItemCount(si, 2);
                b39S.ExecuteEnemyAction(0, 0, 345);
                int firstItem39 = b39S.LastEnemyStolenItemId;
                b39S.ExecuteEnemyAction(0, 0, 345);
                if (firstItem39 < 0 || b39S.LastEnemyStolenItemId != -1)
                    throw new InvalidOperationException($"Wave 39: Same enemy must hold at most 1 stolen item (0x20C8EC): first={firstItem39}, second={b39S.LastEnemyStolenItemId}.");

                // 4) PartyUseCopiedEnemyPower: physical Kind==2 gets +FP%/Hyper additive bonuses (0x213A7C), & magic Kind==2 bypasses Zone 9 ResistanceField (0x15C970).
                acts39[300] = new Wild3ActionRecord(0, 0, 0, 4, Flags0: 0, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1); // physical Kind==2
                acts39[301] = new Wild3ActionRecord(0, 0, 0, 4, Flags0: 0, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 1, TargetScope: 1); // magic Kind==2
                acts39[498] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 9); // ResistanceField
                var w39P0 = new Wild3World(64);
                var m39P0 = new Wild3PartyMember("Virginia", 30, 2000, 80, 100, 30, 6) { Magic = 100 };
                m39P0.SetCopiedEnemyPowers([300, 301]);
                w39P0.Party.Add(m39P0);
                var b39P0 = new Wild3Battle(0, w39P0, [new Wild3Enemy("Dummy39", 99999, 10, 20, 10, 10, magicDefense: 20)], randomSeed: 3904, actions: acts39);
                m39P0.Fp = 0;
                int physEp0 = b39P0.PartyUseCopiedEnemyPower(0, 300, 0);
                var w39P1 = new Wild3World(64);
                var m39P1 = new Wild3PartyMember("Virginia", 30, 2000, 80, 100, 30, 6) { Magic = 100 };
                m39P1.SetCopiedEnemyPowers([300, 301]);
                w39P1.Party.Add(m39P1);
                var b39P1 = new Wild3Battle(0, w39P1, [new Wild3Enemy("Dummy39", 99999, 10, 20, 10, 10, magicDefense: 20)], randomSeed: 3904, actions: acts39);
                m39P1.Fp = 100;
                int physEp100 = b39P1.PartyUseCopiedEnemyPower(0, 300, 0);
                if (physEp0 <= 0 || physEp100 != physEp0 * 2)
                    throw new InvalidOperationException($"Wave 39: Physical copied Enemy Power must scale with +FP% (0x213A7C): 0FP={physEp0}, 100FP={physEp100}.");
                m39P0.Fp = 0;
                int magEpBase = b39P0.PartyUseCopiedEnemyPower(0, 301, 0);
                b39P1.ExecuteEnemyAction(0, 0, 498); // ResistanceField
                m39P1.Fp = 0;
                int magEpZone9 = b39P1.PartyUseCopiedEnemyPower(0, 301, 0);
                if (magEpBase <= 0 || magEpZone9 != magEpBase)
                    throw new InvalidOperationException($"Wave 39: Kind==2 magic copied Enemy Power must bypass Zone 9 ResistanceField (0x15C970): base={magEpBase}, zone9={magEpZone9}.");
                // 5) ActivateFieldZone (0x001FD540..0x001FD660): Zones 8/9/10 must not grant Shield/Protect/Quicken to enemies.
                acts39[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 8);
                acts39[499] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 10);
                if (b39P1.Enemies[0].MagicDefenseBoosted)
                    throw new InvalidOperationException("Wave 39: ResistanceField must not grant MagicDefenseBoosted (0x001FD540).");
                m39P1.Fp = 100; b39P1.PartyResetArcana(0);
                b39P1.ExecuteEnemyAction(0, 0, 497);
                if (b39P1.ActiveFieldZone != Wild3BattleFieldZone.DefenseField || b39P1.Enemies[0].DefenseBoosted)
                    throw new InvalidOperationException("Wave 39: DefenseField must not grant DefenseBoosted (0x001FD540).");
                m39P1.Fp = 100; b39P1.PartyResetArcana(0);
                b39P1.ExecuteEnemyAction(0, 0, 499);
                if (b39P1.ActiveFieldZone != Wild3BattleFieldZone.HasteField || b39P1.Enemies[0].SpeedBoosted)
                    throw new InvalidOperationException("Wave 39: HasteField must not grant SpeedBoosted (0x001FD540).");
            }

            // Wave 40: SCUS_972.03 parity for Field Zone 4-turn EOR expiry & non-overwrite (0x1FD540/0x205220/0x20F72C),
            // Flags0&0x08 (#443) & Flags1&0x10 (#444/#662) kamikaze self-destruct (0x21216C..0x212424),
            // Flags0&0x04 (#204) RFX-gated Turn Cancel (0x20FB24->0x1FE840), and Glass/Bronze Sleep gating on copied EP.
            {
                var acts40 = new Wild3ActionRecord[700];
                acts40[204] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x04, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1); // Laughing Gas (Turn Cancel)
                acts40[366] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 0); // FlamingZone
                acts40[443] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0x08, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1); // Don't forget me!
                acts40[444] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x10, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 0, TargetScope: 1); // Don't forget us!
                acts40[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 8); // DefenseField
                acts40[310] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 1, StatusBits: 0x0080); // Sleep

                // 1) Field Zone 4-turn EOR expiration, exact Active100=4 sync, & non-overwrite guard (0x1FD540/0x205220/0x20F72C)
                var w40Z = new Wild3World(64);
                w40Z.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20));
                var e40Act = new Wild3Enemy("FireAct40", 5000, 10, 10, 10, 10, affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Active100));
                var b40Z = new Wild3Battle(0, w40Z, [e40Act], randomSeed: 4001, actions: acts40);
                b40Z.ExecuteEnemyAction(0, 0, 366);
                if (b40Z.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || b40Z.FieldZoneTurnsRemaining != 4 || e40Act.ActiveBoostTurns100 != 4)
                    throw new InvalidOperationException($"Wave 40: ActivateFieldZone must set 4-turn zone & Active100=4 (0x1FD590/0x1FD600): zone={b40Z.ActiveFieldZone}, rem={b40Z.FieldZoneTurnsRemaining}, act100={e40Act.ActiveBoostTurns100}.");
                b40Z.ExecuteEnemyAction(0, 0, 497);
                if (b40Z.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || b40Z.LastEnemyActivatedZone != Wild3BattleFieldZone.None)
                    throw new InvalidOperationException($"Wave 40: Active zone must block overwrite (0x20F72C): zone={b40Z.ActiveFieldZone}, last={b40Z.LastEnemyActivatedZone}.");
                for (int t = 0; t < 3; t++) b40Z.TickEndOfRoundStatusDurations();
                if (b40Z.ActiveFieldZone != Wild3BattleFieldZone.FlamingZone || b40Z.FieldZoneTurnsRemaining != 1)
                    throw new InvalidOperationException($"Wave 40: Field zone should still have 1 turn after 3 EOR ticks: zone={b40Z.ActiveFieldZone}, rem={b40Z.FieldZoneTurnsRemaining}.");
                b40Z.TickEndOfRoundStatusDurations();
                if (b40Z.ActiveFieldZone != Wild3BattleFieldZone.None || b40Z.BattleFlagBit0Set || b40Z.FieldZoneTurnsRemaining != 0)
                    throw new InvalidOperationException($"Wave 40: Field zone must expire on 4th EOR tick (0x205220): zone={b40Z.ActiveFieldZone}, flag={b40Z.BattleFlagBit0Set}, rem={b40Z.FieldZoneTurnsRemaining}.");

                // 2) Flags1&0x10 (#444 Don't forget us!): sums & zeroes ONLY same-species enemies' HP (0x2121E4..0x212424)
                var w40K = new Wild3World(64);
                w40K.Party.Add(new Wild3PartyMember("Virginia", 20, 5000, 50, 999, 20) { Hp = 5000 });
                var bmb1 = new Wild3Enemy("BombA", 300, 10, 10, 10, 10, monsterId: 77);
                var bmb2 = new Wild3Enemy("BombB", 450, 10, 10, 10, 10, monsterId: 77);
                var oth = new Wild3Enemy("Other", 600, 10, 10, 10, 10, monsterId: 88);
                var b40K = new Wild3Battle(0, w40K, [bmb1, bmb2, oth], randomSeed: 4002, actions: acts40);
                int grpDmg = b40K.ExecuteEnemyAction(0, 0, 444);
                if (grpDmg != 750 || bmb1.Alive || bmb2.Alive || !oth.Alive || oth.Hp != 600 || w40K.Party[0].Hp != 4250)
                    throw new InvalidOperationException($"Wave 40: Flags1&0x10 must sum & KO same-species HP only (0x2121E4): dmg={grpDmg}, alive=({bmb1.Alive},{bmb2.Alive},{oth.Alive}), partyHp={w40K.Party[0].Hp}.");

                // 3) Flags0&0x04 (#204): RFX-gated Turn Cancel in ExecuteQueuedRound (0x20FB24 -> 0x1FE840), no FP drain
                var w40C = new Wild3World(64);
                w40C.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 100, 20, 20, 6) { Rfx = 10, Fp = 50, Bullets = 6 });
                var fastLaugh = new Wild3Enemy("FastJester", 5000, 10, 10, 10, 10, reflex: 80)
                {
                    AiRules = [new Wild3MonsterAiRule(0, 204, 100, Wild3MonsterAiCondition.BattleTurnAtLeast, 0, 0, Wild3MonsterCounterKind.None, 0, 0)],
                };
                var b40C = new Wild3Battle(0, w40C, [fastLaugh], randomSeed: 4003, actions: acts40);
                w40C.Party[0].Fp = 50;
                var cancelLog = b40C.ExecuteQueuedRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Attack, 0)]);
                if (w40C.Party[0].Bullets != 6 || w40C.Party[0].Fp != 50 || fastLaugh.Hp != 5000 || !cancelLog.Any(l => l.Contains("canceled", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"Wave 40: Fast #204 must cancel slower Drifter's queued turn without draining FP: bullets={w40C.Party[0].Bullets}, fp={w40C.Party[0].Fp}, foeHp={fastLaugh.Hp}.");
                // Slower enemy (RFX < target RFX) must fail the RFX check and NOT cancel
                var slowLaugh = new Wild3Enemy("SlowJester", 5000, 10, 10, 10, 10, reflex: 5);
                var b40CSlow = new Wild3Battle(0, w40C, [slowLaugh], randomSeed: 4004, actions: acts40);
                b40CSlow.ExecuteEnemyAction(0, 0, 204);
                if (b40CSlow.LastEnemyCanceledTurn)
                    throw new InvalidOperationException("Wave 40: Slower attacker (RFX < target RFX) must not trigger Flags0&0x04 turn cancel (0x20FB9C).");

                // 4) Copied Enemy Power Sleep must be blocked under Glass / Full Bronze (0x20F9C0..0x20FA9C)
                var w40Sl = new Wild3World(64);
                var m40Sl = new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20) { Fp = 100 };
                m40Sl.SetCopiedEnemyPowers([310]);
                w40Sl.Party.Add(m40Sl);
                var glassFoe = new Wild3Enemy("GlassSleepFoe", 5000, 10, 10, 10, 10) { SleepRate = 100, Status = Wild3Status.Glass, GlassTurns = 2 };
                var b40Sl = new Wild3Battle(0, w40Sl, [glassFoe], randomSeed: 4005, actions: acts40);
                b40Sl.PartyUseCopiedEnemyPower(0, 310, 0);
                if (glassFoe.Asleep)
                    throw new InvalidOperationException("Wave 40: Glass must block Sleep via copied Enemy Power (0x20FA38).");
            }

            // Wave 41: SCUS_972.03 parity for Defend/PartyGuard (0 base FP; +25 only via #51 Force Charge; Confusion skips ARM reload),
            // EnemyAttackAll (no non-retail 3/4 split, #24 ATT Blocker, DefenseField /5), EnemyMagicAll timed ChargedTurns, & PartyTransferFp.
            {
                // 1) PartyGuard: 0 base FP without #51 Force Charge, +25 FP with #51 Force Charge (0x00151714..0x0015178C)
                var w41G = new Wild3World(64);
                w41G.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20, maxBullets: 6) { Bullets = 2 });
                w41G.Party.Add(new Wild3PartyMember("Clive", 20, 2000, 50, 20, 20, maxBullets: 2) { Bullets = 0, ForceChargeRank = 1 });
                var b41G = new Wild3Battle(0, w41G, [new Wild3Enemy("Dummy41", 5000, 10, 10, 10, 10)], randomSeed: 4101);
                w41G.Party[0].Fp = 10; w41G.Party[1].Fp = 10;
                b41G.PartyGuard(0);
                b41G.PartyGuard(1);
                if (w41G.Party[0].Fp != 10 || w41G.Party[0].Bullets != 6 || w41G.Party[1].Fp != 35 || w41G.Party[1].Bullets != 2)
                    throw new InvalidOperationException($"Wave 41: Defend must grant 0 base FP (reloading ARM) and +25 FP only with #51 Force Charge: p0=({w41G.Party[0].Fp},{w41G.Party[0].Bullets}) p1=({w41G.Party[1].Fp},{w41G.Party[1].Bullets}).");

                // 2) EnemyAttackAll: no 3/4 split penalty, honors DefenseField /5 & #24 ATT Blocker (+1 FP)
                var acts41 = new Wild3ActionRecord[500];
                acts41[497] = new Wild3ActionRecord(0, 0, 0, 0, Flags0: 0, Flags1: 0x20, Kind: 2, NameId: 0, SpecialFormula: 0, ActionSubKind: 2, TargetScope: 15, ZoneId: 8);
                var w41A = new Wild3World(64);
                w41A.Party.Add(new Wild3PartyMember("Virginia", 20, 5000, 50, 20, 20));
                var e41A = new Wild3Enemy("Sweeper41", 5000, 100, 10, 10, 10, magic: 80) { Charged = true, ChargedTurns = 3 };
                var b41A = new Wild3Battle(0, w41A, [e41A], randomSeed: 4102, actions: acts41);
                w41A.Party[0].Fp = 0;
                // EnemyMagicAll must preserve timed ChargedTurns > 0 (Mighty Might)
                b41A.EnemyMagicAll(0);
                if (!e41A.Charged || e41A.ChargedTurns != 3)
                    throw new InvalidOperationException($"Wave 41: EnemyMagicAll must preserve timed ChargedTurns > 0: charged={e41A.Charged}, turns={e41A.ChargedTurns}.");
                e41A.Charged = false; e41A.ChargedTurns = 0;
                w41A.Party[0].Hp = 5000; w41A.Party[0].Fp = 0;
                int aoeNorm = b41A.EnemyAttackAll(0); // (100*2 - 20) = 180 * (0.80..1.19) => 144..214 (would have been 108..160 with old *3/4 bug)
                b41A.ExecuteEnemyAction(0, 0, 497); // DefenseField
                w41A.Party[0].Hp = 5000; w41A.Party[0].Fp = 0;
                int aoeDefField = b41A.EnemyAttackAll(0);
                if (aoeNorm < 144 || aoeDefField > aoeNorm / 3)
                    throw new InvalidOperationException($"Wave 41: EnemyAttackAll must drop non-retail 3/4 split & honor DefenseField /5: norm={aoeNorm}, defField={aoeDefField}.");

                // 3) PartyTransferFp: rejects Glass/Full Bronze recipients without wasting source FP
                var w41T = new Wild3World(64);
                w41T.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20));
                w41T.Party.Add(new Wild3PartyMember("Jet", 20, 2000, 50, 20, 20) { Status = Wild3Status.Glass });
                var b41T = new Wild3Battle(0, w41T, [new Wild3Enemy("DummyT", 5000, 10, 10, 10, 10)], randomSeed: 4103);
                w41T.Party[0].Fp = 50; w41T.Party[1].Fp = 10;
                if (b41T.PartyTransferFp(0, 1, 25) || w41T.Party[0].Fp != 50)
                    throw new InvalidOperationException($"Wave 41: PartyTransferFp must reject Glass recipient without spending FP: src={w41T.Party[0].Fp}.");
            }

            // Wave 42: SCUS_972.03 parity for #71 Dark Luceid exact bit weights & Protect bypass (0x209460),
            // #53 Vanish FallenRate & Glass/Bronze/Sync/Boss gates (0x2092D0), #60 Requiem Glass/Bronze gates (0x20B738),
            // #65 Arc Impulse (0x209E10), #52 Familiar (0x209190), #61 Magnarize (0x210824), and PartyMystic status tracking cleanup.
            {
                // 1) Dark Luceid exact bit weights: Active100(+3), Active50(+3), Null(+2), Absorb(+1), Resist(+1), Weak(-1)
                var w42Aff = new Wild3ElementAffinities(
                    Fire: Wild3Affinity.Active100,   // +3
                    Water: Wild3Affinity.Active50,   // +3
                    Earth: Wild3Affinity.Null,       // +2
                    Wind: Wild3Affinity.Absorb,      // +1
                    Ice: Wild3Affinity.Resist,       // +1
                    Thunder: Wild3Affinity.Weak);    // -1 => sum = 9
                var e42Dl = new Wild3Enemy("AffCheck", 5000, 10, 10, 10, 10, magicDefense: 20, affinities: w42Aff);
                int dlScore = Wild3Battle.RetailDarkLuceidScore(e42Dl);
                if (dlScore != 9)
                    throw new InvalidOperationException($"Wave 42: Dark Luceid score expected 9 (+3+3+2+1+1-1), got {dlScore}.");

                // 2) Vanish (0x2092D0): pure FallenRate (independent of FP & elemental affinities), blocked by Boss/Glass/FullBronze/Synchronized
                var e42Van = new Wild3Enemy("VanFoe", 2000, 10, 10, 10, 10,
                    affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Absorb, Water: Wild3Affinity.Null, Earth: Wild3Affinity.Resist)) { FallenRate = 75 };
                if (Wild3Battle.RetailVanishChance(48, e42Van, isBoss: false) != 75)
                    throw new InvalidOperationException($"Wave 42: Vanish must use raw FallenRate=75 regardless of 48 FP or resistances, got {Wild3Battle.RetailVanishChance(48, e42Van, false)}.");
                if (Wild3Battle.RetailVanishChance(100, e42Van, isBoss: false, isSynchronized: true) != 0)
                    throw new InvalidOperationException("Wave 42: Vanish must return 0% on Synchronized targets (+10140 != -1).");
                e42Van.Status = Wild3Status.Glass;
                if (Wild3Battle.RetailVanishChance(100, e42Van, isBoss: false) != 0)
                    throw new InvalidOperationException("Wave 42: Vanish must return 0% on Glass targets (+10006 != 0).");
                e42Van.Status = Wild3Status.Bronze; e42Van.BronzeStage = 5;
                if (Wild3Battle.RetailVanishChance(100, e42Van, isBoss: false) != 0)
                    throw new InvalidOperationException("Wave 42: Vanish must return 0% on Full Bronze targets (+10009 == 5).");

                // Synchronized enemy & Glass/Full-Bronze Requiem live battle checks + reflected Vanish in Boss battle
                var w42V = new Wild3World(64);
                w42V.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20));
                var e42Sync = new Wild3Enemy("SyncTarget", 2000, 10, 10, 10, 10) { FallenRate = 100, SynchronizerRate = 100, UndeadRate = 100 };
                var b42V = new Wild3Battle(0, w42V, [e42Sync], randomSeed: 4201);
                w42V.Party[0].Fp = 100;
                if (!b42V.PartySynchronizerArcana(0, 0, 48))
                    throw new InvalidOperationException("Wave 42: Synchronizer setup failed.");
                w42V.Party[0].Fp = 100;
                if (b42V.PartyVanishArcana(0, 0, 48) || !e42Sync.Alive)
                    throw new InvalidOperationException("Wave 42: PartyVanishArcana must fail on Synchronized target.");
                e42Sync.Status = Wild3Status.Glass;
                w42V.Party[0].Fp = 100;
                if (b42V.PartyRequiemArcana(0, 0, 24) || !e42Sync.Alive)
                    throw new InvalidOperationException("Wave 42: PartyRequiemArcana must be blocked by Glass.");
                e42Sync.Status = Wild3Status.Bronze; e42Sync.BronzeStage = 5;
                w42V.Party[0].Fp = 100;
                if (b42V.PartyRequiemArcana(0, 0, 24) || !e42Sync.Alive)
                    throw new InvalidOperationException("Wave 42: PartyRequiemArcana must be blocked by Full Bronze.");

                // Reflected Vanish onto party member in Boss battle must fail (0x20939C)
                var w42BossV = new Wild3World(64);
                w42BossV.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20));
                var e42BossRef = new Wild3Enemy("RefBoss", 5000, 10, 10, 10, 10) { Reflecting = true };
                var b42BossV = new Wild3Battle(35, w42BossV, [e42BossRef], randomSeed: 4202, isBossBattle: true);
                w42BossV.Party[0].Fp = 100;
                b42BossV.PartyVanishArcana(0, 0, 48);
                if (w42BossV.Party[0].Hp <= 0)
                    throw new InvalidOperationException("Wave 42: Reflected Vanish in a boss battle must not KO caster (0x20939C).");

                // 3) Protect bypass on #65 Arc Impulse (0x209E10), #71 Dark Luceid (0x20960C), #52 Familiar (0x209190), #61 Magnarize (0x210824)
                //    + #52 Familiar bypasses #28 DEF Null + #61 Magnarize ignores #45 Necronomicon
                static int RunSpecialArcana(int kind, bool targetProtected, int necroRank = 0, int defNullRank = 0)
                {
                    var w = new Wild3World(64);
                    var m = new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20)
                    {
                        Magic = 100,
                        NecronomiconRank = necroRank,
                        DefNullRank = defNullRank,
                    };
                    w.Party.Add(m);
                    var e = new Wild3Enemy("ProtDummy", 50000, 10, 10, 10, 10, magicDefense: 60,
                        affinities: new Wild3ElementAffinities(Fire: Wild3Affinity.Active50, Water: Wild3Affinity.Null))
                    {
                        MagicDefenseBoosted = targetProtected,
                        MagicDefenseBoostedTurns = targetProtected ? 5 : 0,
                    };
                    var b = new Wild3Battle(0, w, [e], randomSeed: 4242);
                    m.Fp = 100;
                    return kind switch
                    {
                        0 => b.PartyArcImpulse(0, 0, 32),
                        1 => b.PartyDarkLuceid(0, 0, 32),
                        2 => b.PartyFamiliarArcana(0, 0, 64),
                        3 => b.PartyMagnarizeArcana(0, 0, 32),
                        _ => 0,
                    };
                }
                int aiNoP = RunSpecialArcana(0, false), aiP = RunSpecialArcana(0, true);
                int dlNoP = RunSpecialArcana(1, false), dlP = RunSpecialArcana(1, true);
                int fmNoP = RunSpecialArcana(2, false), fmP = RunSpecialArcana(2, true), fmDefNull = RunSpecialArcana(2, false, defNullRank: 4);
                int mgNoP = RunSpecialArcana(3, false), mgP = RunSpecialArcana(3, true), mgNecro = RunSpecialArcana(3, false, necroRank: 4);
                if (aiNoP <= 0 || aiNoP != aiP)
                    throw new InvalidOperationException($"Wave 42: #65 Arc Impulse must bypass Protect: noProt={aiNoP}, prot={aiP}.");
                if (dlNoP <= 0 || dlNoP != dlP)
                    throw new InvalidOperationException($"Wave 42: #71 Dark Luceid must bypass Protect: noProt={dlNoP}, prot={dlP}.");
                if (fmNoP <= 0 || fmNoP != fmP || fmNoP != fmDefNull)
                    throw new InvalidOperationException($"Wave 42: #52 Familiar must bypass Protect & #28 DEF Null: noProt={fmNoP}, prot={fmP}, defNull={fmDefNull}.");
                if (mgNoP <= 0 || mgNoP != mgP || mgNoP != mgNecro)
                    throw new InvalidOperationException($"Wave 42: #61 Magnarize must bypass Protect & #45 Necronomicon: noProt={mgNoP}, prot={mgP}, necro={mgNecro}.");

                // 4) PartyMystic status cure clears Bronze stage tracking (not just status bit)
                var w42M = new Wild3World(64);
                w42M.Party.Add(new Wild3PartyMember("Virginia", 20, 2000, 50, 20, 20));
                w42M.SetItemCount(Wild3ItemIds.HolyAnkh, 1); // Reusable Bronze Ward Gear (#45 -> Act#191)
                var b42M = new Wild3Battle(0, w42M, [new Wild3Enemy("BronzeFoe", 5000, 10, 10, 10, 10)], randomSeed: 4205);
                b42M.EnemyInflictStatus(0, 0, Wild3Status.Bronze);
                b42M.TickEndOfRoundStatusDurations(); // Bronze advances stage 1 -> 2
                w42M.Party[0].Fp = 50;
                if (b42M.GetPartyBronzeStage(0) < 2 || b42M.PartyMystic(0, Wild3ItemIds.HolyAnkh, 25) <= 0 || b42M.GetPartyBronzeStage(0) != 0)
                    throw new InvalidOperationException($"Wave 42: PartyMystic Bronze cure must reset BronzeStage to 0, got {b42M.GetPartyBronzeStage(0)}.");
            }

            // Wave 43: SCUS_972.03 Sandcraft (#94..#99, #102, 0x5BE6A2/0x5BE6A4 positioning & harpoon bonuses, 0x1F9894 RFX halving)
            // & Lombardia #117 Draconic Gunblaze pilot MAG scaling (0x2173D8).
            {
                // 1) Sandcraft #94 (+50% -> +100%, EOR reset 0x1FA3BC), #95/#96 EVA Down (0x21583C), #97/#98/#99 Harpoon (0x5BE6A4 -> +100% & enemy RFX/2)
                static int FireSandcraftMainGun(int posState, int harpoonAction)
                {
                    var w = new Wild3World(64);
                    w.UnlockTransport(Wild3Transport.Sandcraft);
                    w.SetTransport(Wild3Transport.Sandcraft);
                    w.Party.Add(new Wild3PartyMember("Virginia", 25, 3000, 80, 40, 40, 6));
                    var e = new Wild3Enemy("SandDummy", 99999, 20, 20, 10, 10, reflex: 60);
                    var b = new Wild3Battle(0, w, [e], randomSeed: 4301);
                    w.Party[0].Fp = 100;
                    for (int s = 0; s < posState; s++) b.ExecuteVehicleAction(0, 94, 0);
                    if (harpoonAction == 97) b.ExecuteVehicleAction(0, 97, 0);
                    else if (harpoonAction == 98) { b.ExecuteVehicleAction(0, 97, 0); b.ExecuteVehicleAction(0, 98, 0); }
                    else if (harpoonAction == 99) b.ExecuteVehicleAction(0, 99, 0);
                    w.Party[0].Fp = 0; // Isolate position/harpoon bonuses from FP%
                    return b.ExecuteVehicleAction(0, 100, 0).Magnitude;
                }
                int scBase = FireSandcraftMainGun(0, 0);
                int scFlank = FireSandcraftMainGun(1, 0);      // +50% (same RNG draw as scBase)
                int scBehind = FireSandcraftMainGun(2, 0);     // +100% (same RNG draw as scBase)
                int scAnchor = FireSandcraftMainGun(0, 97);    // state=1 (+0%, 1 prior RNG draw from #97)
                int scReeled = FireSandcraftMainGun(0, 98);    // state=2 (+100%, same prior RNG draw as scAnchor)
                int scCombo99 = FireSandcraftMainGun(0, 99);   // state=2 (+100%, same prior RNG draw as scAnchor)
                int scBoth = FireSandcraftMainGun(2, 99);      // +100% behind + 100% reeled = 3x scAnchor
                if (scBase <= 0 || scFlank != scBase + scBase / 2 || scBehind != scBase * 2
                    || scAnchor <= 0 || scReeled != scAnchor * 2 || scCombo99 != scAnchor * 2 || scBoth != scAnchor * 3)
                    throw new InvalidOperationException($"Wave 43: Sandcraft 0x5BE6A2/0x5BE6A4 bonuses mismatch: base={scBase}, flank={scFlank}, behind={scBehind}, anchor={scAnchor}, reeled={scReeled}, combo99={scCombo99}, both={scBoth}.");

                // #96 Feint & Pursue sets SandcraftPositionState=2 & EVA Down with 0 direct damage; EOR clears SandcraftPositionState (0x1FA3BC);
                // Harpoon state >= 1 halves enemy RFX in ComputeTurnOrder (0x1F9894); #102 Full Barrage is single-target (Scope=0x01).
                var w43S = new Wild3World(64);
                w43S.UnlockTransport(Wild3Transport.Sandcraft);
                w43S.SetTransport(Wild3Transport.Sandcraft);
                w43S.Party.Add(new Wild3PartyMember("Virginia", 25, 3000, 80, 40, 45, 6));
                var e43A = new Wild3Enemy("SandA", 50000, 20, 20, 10, 10, reflex: 60);
                var e43B = new Wild3Enemy("SandB", 50000, 20, 20, 10, 10, reflex: 60);
                var b43S = new Wild3Battle(0, w43S, [e43A, e43B], randomSeed: 4302);
                w43S.Party[0].Fp = 100;
                var r96 = b43S.ExecuteVehicleAction(0, 96, 0);
                if (!r96.Succeeded || r96.Magnitude != 0 || b43S.SandcraftPositionState != 2 || !e43A.EvaHalved || e43A.Hp != 50000)
                    throw new InvalidOperationException($"Wave 43: #96 Feint & Pursue must set pos=2 & EVA Down with 0 dmg: mag={r96.Magnitude}, pos={b43S.SandcraftPositionState}, evaDown={e43A.EvaHalved}.");
                b43S.TickEndOfRoundStatusDurations();
                if (b43S.SandcraftPositionState != 0)
                    throw new InvalidOperationException("Wave 43: EOR must clear SandcraftPositionState (0x1FA3BC).");
                var orderBefore = b43S.GetTurnOrder(); // Enemy RFX 60 > Virginia RFX 45
                if (orderBefore[0].IsParty)
                    throw new InvalidOperationException("Wave 43: Expected enemy (RFX 60) ahead of Virginia (RFX 45) before Harpoon.");
                w43S.Party[0].Fp = 100;
                b43S.ExecuteVehicleAction(0, 97, 0); // Anchors harpoon (state=1 -> enemy RFX halved to 30 < 45)
                var orderAfter = b43S.GetTurnOrder();
                if (!orderAfter[0].IsParty || b43S.SandcraftHarpoonState != 1)
                    throw new InvalidOperationException("Wave 43: Sandcraft Harpoon state >= 1 must halve enemy RFX in turn order (0x1F9894).");
                int hpB0 = e43B.Hp;
                w43S.Party[0].Fp = 100;
                var r102 = b43S.ExecuteVehicleAction(0, 102, 0);
                if (!r102.Succeeded || r102.Magnitude <= 0 || e43B.Hp != hpB0)
                    throw new InvalidOperationException($"Wave 43: #102 Full Barrage (Scope=0x01) must hit single target only: mag={r102.Magnitude}, foeB={e43B.Hp}/{hpB0}.");

                // 2) Lombardia #117 Draconic Gunblaze scales from pilot MAG (9948(s4), 0x2173D8), not pilot ATT
                var w43Low = new Wild3World(64); w43Low.UnlockTransport(Wild3Transport.Lombardia); w43Low.SetTransport(Wild3Transport.Lombardia);
                w43Low.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 200, 30, 50) { Magic = 20 });
                var b43Low = new Wild3Battle(0, w43Low, [new Wild3Enemy("SkyTarget", 99999, 20, 10, 10, 10, magicDefense: 10)], randomSeed: 4305);
                w43Low.Party[0].Fp = 100;
                int gbLowMag = b43Low.PartyDraconicGunblaze(0, 100);

                var w43Hi = new Wild3World(64); w43Hi.UnlockTransport(Wild3Transport.Lombardia); w43Hi.SetTransport(Wild3Transport.Lombardia);
                w43Hi.Party.Add(new Wild3PartyMember("Virginia", 30, 3000, 20, 30, 50) { Magic = 200 });
                var b43Hi = new Wild3Battle(0, w43Hi, [new Wild3Enemy("SkyTarget", 99999, 20, 10, 10, 10, magicDefense: 10)], randomSeed: 4305);
                w43Hi.Party[0].Fp = 100;
                int gbHiMag = b43Hi.PartyDraconicGunblaze(0, 100);
                if (gbHiMag <= gbLowMag)
                    throw new InvalidOperationException($"Wave 43: #117 Draconic Gunblaze must scale from pilot MAG (0x2173D8), not ATT: hiMag={gbHiMag}, lowMag={gbLowMag}.");
            }
            GD.Print("BOUNDARY_CONTRACTS_OK: the script libraries name no engine type; the interpreter runs, budgets, calls and faults with the script address; the scanner lists the opcodes a program uses");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("BOUNDARY_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }

    private sealed class FlagMapHost : IWildArmsHost
    {
        private readonly System.Collections.Generic.Dictionary<int, int> _flags = [];
        public int GetGameValue(int id) => _flags.TryGetValue(id, out int v) ? v : 0;
        public void SetGameValue(int id, int value) => _flags[id] = value;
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
    }

    /// <summary>A host that records what the program asked for and answers nothing.</summary>
    private sealed class RecordingHost : IWildArmsHost
    {
        public int GetGameValue(int id) => 0;
        public void SetGameValue(int id, int value) { }
        public System.Collections.Generic.List<WildArmsMessage> Messages { get; } = [];
        public System.Collections.Generic.List<WildArmsSound> Sounds { get; } = [];
        public int BattlesStarted { get; private set; }
        public System.Collections.Generic.List<(int Actor, int Sequence)> Expressions { get; } = [];
        public void SetActorExpression(int actor, int expressionSequence) => Expressions.Add((actor, expressionSequence));
        public void ShowMessage(in WildArmsMessage message) => Messages.Add(message);
        public void WaitForMessage() { }
        public void PlaySound(in WildArmsSound sound) => Sounds.Add(sound);
        public void StopSound(in WildArmsSound sound) { }
        public void MoveActor(int actor, in WildArmsMove move) { }
        public void FaceActor(int actor, int direction) { }
        public void SetCamera(in WildArmsCamera camera) { }
        public void StartBattle(int formation, int arena) => BattlesStarted++;
        public void ChangeScene(string scene) { }
        public void NameThing(WildArmsThing? thing, WildArmsThing? first, WildArmsThing? second) { }
    }
}
