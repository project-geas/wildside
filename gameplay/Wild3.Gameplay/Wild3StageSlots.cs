// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One stage of Wild Arms 3 and the map slice it stands in: the stage module the retail game runs the stage from and
/// the slice of the map file the stage's own area lies in.
/// </summary>
/// <param name="Module">The index of the stage module in the stage program file, or -1 when there is none.</param>
/// <param name="Slice">The index of the map slice the stage stands in, or -1 when there is none.</param>
public readonly record struct Wild3StageSlot(int Module, int Slice)
{
    /// <summary>The stage the retail game holds before it has a stage at all.</summary>
    public static readonly Wild3StageSlot None = new(-1, -1);
}

/// <summary>
/// One change of stage the retail's own code makes: the stage it changes to, with the address of the store in the
/// retail's code that says so.
/// </summary>
/// <param name="Slot">The stage it changes to and the map slice it stands in.</param>
/// <param name="ModuleAddress">The address of the retail's own store of the stage module.</param>
/// <param name="SliceAddress">The address of the retail's own store of the map slice.</param>
public sealed record Wild3StageChange(Wild3StageSlot Slot, uint ModuleAddress, uint SliceAddress);

/// <summary>
/// The retail game's stage slots: the stage it is running, the stage it is changing to and the stage it has been
/// asked for.
/// <para>
/// The retail game keeps three pairs of halfwords in its own memory. The stage it is running names a module of the
/// stage program file and the map slice that stage stands in; the map's slice loader reads the slice from the
/// halfword beside the module's, and the event program's loader reads the program from the module's own. The stage
/// it is changing to is the stage the game is loading, and the stage it has been asked for is the stage the game's
/// own script has asked for. A stage change is therefore always a pair: a module and the slice that module stands
/// in, and the retail's code states the pair together.
/// </para>
/// <para>
/// The pair is not a table anywhere on the disc. The retail's own code states it where a change of stage happens —
/// the stage's own module states the stages it changes to, and the retail executable states the stage the game
/// starts on and the stages the world map's script changes to. Reading those statements gives the pairs the retail
/// game uses; the rest of the mapping is state the game builds as it runs.
/// </para>
/// </summary>
public sealed class Wild3StageSlots
{
    /// <summary>The address of the retail game's pending stage module slot, relative to the base of the game.</summary>
    public const uint PendingModuleOffset = 0x4898;

    /// <summary>The address of the retail game's pending map slice slot, relative to the base of the game.</summary>
    public const uint PendingSliceOffset = 0x489A;

    /// <summary>The base address the retail game's stage slots live at.</summary>
    public const uint SlotBase = 0x00660000;

    /// <summary>The stage the game is running.</summary>
    public Wild3StageSlot Current { get; private set; } = Wild3StageSlot.None;

    /// <summary>The stage the game is changing to.</summary>
    public Wild3StageSlot Pending { get; private set; } = Wild3StageSlot.None;

    /// <summary>The stage the game has been asked for.</summary>
    public Wild3StageSlot Requested { get; private set; } = Wild3StageSlot.None;

    /// <summary>
    /// The changes of stage the retail's own code states, in the order the code states them.
    /// </summary>
    public IReadOnlyList<Wild3StageChange> Changes { get; } = [];

    public Wild3StageSlots()
    {
    }

    /// <summary>Takes the changes of stage the retail's own code states.</summary>
    public Wild3StageSlots(IEnumerable<Wild3StageChange> changes)
    {
        var stated = new List<Wild3StageChange>();
        foreach (Wild3StageChange change in changes) stated.Add(change);
        Changes = stated;
    }

    /// <summary>
    /// The map slice the given stage module stands in, or -1 when the retail's own code does not say. The retail
    /// states a change of stage wherever the game moves from one stage to another, so the stages the game's own code
    /// names are the ones whose area is known.
    /// </summary>
    public int SliceOf(int module)
    {
        foreach (Wild3StageChange change in Changes)
            if (change.Slot.Module == module) return change.Slot.Slice;
        return -1;
    }

    /// <summary>
    /// Asks for a change of stage: the stage the game changes to is the one asked for, as the retail game does it.
    /// </summary>
    public void Request(int module, int slice)
    {
        Requested = new Wild3StageSlot(module, slice);
        Pending = Requested;
    }

    /// <summary>
    /// Takes the stage the game is changing to as the stage it is running, as the retail game does it once the stage
    /// has been loaded.
    /// </summary>
    public void Advance()
    {
        Current = Pending;
    }

    /// <summary>
    /// The changes of stage the retail's own code states, read out of that code.
    /// <para>
    /// The retail's code is MIPS. A change of stage is a pair of halfword stores into the pending slots: the stage
    /// module into the pending module slot and the map slice into the pending slice slot. Each value is one the code
    /// makes with an add of an immediate, so the stores are found by watching the code's own constants.
    /// </para>
    /// <para>
    /// A register can hold more than one constant over the course of a routine, and only the one the routine means is
    /// the change of stage. The module is therefore the latest of the register's constants that names a module of the
    /// stage program file, and the slice the latest that names a slice of the map file; a constant that names
    /// neither is not a change of stage.
    /// </para>
    /// </summary>
    /// <param name="code">The retail's own code.</param>
    /// <param name="address">The address the code is loaded at.</param>
    /// <param name="moduleCount">How many stage modules the stage program file holds.</param>
    public static IReadOnlyList<Wild3StageChange> ReadChanges(ReadOnlySpan<byte> code, uint address, int moduleCount)
    {
        var changes = new List<Wild3StageChange>();
        var constants = new List<int>[32];
        for (int register = 0; register < 32; register++) constants[register] = [];
        var modules = new List<(uint Address, int Value)>();
        var slices = new List<(uint Address, int Value)>();
        for (int at = 0; at + 4 <= code.Length; at += 4)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(code[at..]);
            int op = (int)(word >> 26);
            int rs = (int)((word >> 21) & 0x1F);
            int rt = (int)((word >> 16) & 0x1F);
            int rd = (int)((word >> 11) & 0x1F);
            int imm = (int)(word & 0xFFFF);
            int simm = (imm & 0x8000) != 0 ? imm - 0x10000 : imm;
            if (op == 0x0F)
            {
                // A load of the high half of an address: the game's stage slots live at 0x0066xxxx.
                constants[rt].Clear();
                if (imm == (int)(SlotBase >> 16)) constants[rt].Add(int.MinValue);
                continue;
            }
            if (op == 0x09)
            {
                if (rs == 0) constants[rt].Add(simm);
                else constants[rt].Clear();
                continue;
            }
            if (op == 0x29)
            {
                // A halfword store: a change of stage stores into the pending slots.
                if (simm == (int)PendingModuleOffset && constants[rs].Contains(int.MinValue))
                {
                    int value = Latest(constants[rt], 0, moduleCount);
                    if (value >= 0) modules.Add((address + (uint)at, value));
                }
                else if (simm == (int)PendingSliceOffset && constants[rs].Contains(int.MinValue))
                {
                    int value = Latest(constants[rt], 0, Wild3Executable.MapSliceCount);
                    if (value >= 0) slices.Add((address + (uint)at, value));
                }
                continue;
            }
            // Any other instruction that writes a register forgets what the register held.
            int written = op switch
            {
                0x00 => rd,
                0x08 or 0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x0E or 0x0F => rt,
                0x20 or 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 => rt,
                _ => -1,
            };
            if (written >= 0 && written != 0) constants[written].Clear();
        }
        foreach ((uint moduleAddress, int module) in modules)
        {
            foreach ((uint sliceAddress, int slice) in slices)
            {
                if (sliceAddress <= moduleAddress || sliceAddress - moduleAddress > 32) continue;
                changes.Add(new Wild3StageChange(new Wild3StageSlot(module, slice), moduleAddress, sliceAddress));
                break;
            }
        }
        return changes;
    }

    /// <summary>
    /// The latest of a register's constants that lies in a range, or -1 when the register holds none that does.
    /// </summary>
    private static int Latest(List<int> values, int low, int high)
    {
        for (int index = values.Count - 1; index >= 0; index--)
            if (values[index] >= low && values[index] < high) return values[index];
        return -1;
    }
}
