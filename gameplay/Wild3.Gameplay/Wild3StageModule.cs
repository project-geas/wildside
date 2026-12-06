// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Buffers.Binary;

namespace Wol.Games.Wild3;

/// <summary>
/// The header of one stage module in the installed <c>STG/STGEVTP.BIN</c>.
/// <para>
/// The words are named by the role the retail disc establishes for them. What is not established is said so: the
/// module header of all 78 retail modules carries the same magic and base, and the same layout, so a word that is
/// the same in every module is a property of the format rather than of the stage.
/// </para>
/// </summary>
/// <param name="Magic">The magic at +0x00, "MWo3" in every retail module.</param>
/// <param name="Kind">
/// The word at +0x04 (83 for the world map, 60 for <c>t01.bin</c>, 13 for <c>e02.bin</c>). It is the stage's kind: the
/// retail executable's table of the stages' own regions is indexed by it, and every retail module's kind is its own.
/// </param>
/// <param name="Base">The base at +0x08 (0x008B0000 in every retail module) that the module's own addresses are relative to.</param>
/// <param name="DataStart">
/// The offset at +0x0C of the module's own data. The module's own code runs from <see cref="Wild3StageModule.CodeOffset"/>
/// to here, and the module's data begins here.
/// </param>
/// <param name="DataSize">
/// The size at +0x10 of the module's own data body: the data block holds a head of sixteen words and then a body of
/// this size, and the two together are the block the header gives.
/// </param>
/// <param name="DataOffset">The word at +0x14. What it says is not established.</param>
/// <param name="DataEnd">The address at +0x18 where the module's own data ends.</param>
/// <param name="DataEndCopy">The address at +0x1C, which every retail module writes the same as <see cref="DataEnd"/>.</param>
public readonly record struct Wild3ModuleHeader(
    uint Magic,
    uint Kind,
    uint Base,
    uint DataStart,
    uint DataSize,
    uint DataOffset,
    uint DataEnd,
    uint DataEndCopy);

/// <summary>
/// One stage module of Wild Arms 3: a fixed 0x40000-byte block of the installed <c>STG/STGEVTP.BIN</c> with a
/// header, the stage's name, the stage's native code and the stage's own data.
/// <para>
/// A module is the retail's own code for one stage. The code is the console's own MIPS, and the module's data holds
/// the addresses of the code the stage runs and, for the attract stage the title screen runs, the names of the
/// stages the code stands for.
/// </para>
/// </summary>
public sealed class Wild3StageModule
{
    /// <summary>The size of a module in the retail file.</summary>
    public const int ModuleSize = 0x40000;

    /// <summary>How many stage modules the retail file holds.</summary>
    public const int Count = 78;

    /// <summary>The size of the header before the stage's name.</summary>
    public const int HeaderSize = 0x20;

    /// <summary>Where the stage's name is written.</summary>
    public const int NameOffset = 0x20;

    /// <summary>Where the stage's code starts.</summary>
    public const int CodeOffset = 0x80;

    /// <summary>How many words the module's data block opens with before its own body.</summary>
    public const int DataHeadWords = 16;

    /// <summary>The magic every retail module carries, "MWo3".</summary>
    public const uint Magic = 0x336F574D;

    /// <summary>The file the modules are read from, relative to the installation root.</summary>
    public const string File = "STG/STGEVTP.BIN";

    /// <summary>The stage's kind: the index the retail executable's table of the stages' own regions is indexed by.</summary>
    public uint Kind => Header.Kind;

    public int Index { get; }

    /// <summary>The stage's own name, such as "t01.bin" or "outmap.bin".</summary>
    public string Name { get; }

    /// <summary>The module's header.</summary>
    public Wild3ModuleHeader Header { get; }

    /// <summary>The module's bytes.</summary>
    public ReadOnlyMemory<byte> Image { get; }

    public Wild3StageModule(int index, ReadOnlyMemory<byte> image)
    {
        if (image.Length != ModuleSize) throw new InvalidDataException($"Wild Arms 3 stage module {index} is {image.Length} bytes, not {ModuleSize}.");
        var bytes = image.Span;
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (magic != Magic) throw new InvalidDataException($"Wild Arms 3 stage module {index} does not carry the module magic.");
        Header = new Wild3ModuleHeader(
            magic,
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[24..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[28..]));
        Name = ReadName(bytes);
        Index = index;
        Image = image;
        StageChanges = Wild3StageSlots.ReadChanges(
            Image.Span.Slice(CodeOffset, CodeLength),
            Header.Base + CodeOffset,
            Count);
        Addresses = ReadAddresses(Image.Span.Slice((int)Header.DataStart + DataHeadWords * 4, (int)Header.DataSize), Header.Base);
        Names = ReadNames(Image.Span.Slice((int)Header.DataStart + DataHeadWords * 4, (int)Header.DataSize));
    }

    /// <summary>
    /// The addresses of code the module's own body holds: the addresses of the module's own code and the addresses of
    /// the retail executable's own code.
    /// </summary>
    private static IReadOnlyList<uint> ReadAddresses(ReadOnlySpan<byte> body, uint baseAddress)
    {
        var addresses = new List<uint>();
        for (int at = 0; at + 4 <= body.Length; at += 4)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(body[at..]);
            bool module = word >= baseAddress && word < baseAddress + ModuleSize;
            bool executable = word >= Wild3Executable.LoadAddress && word < Wild3Executable.LoadAddress + Wild3Executable.SegmentSize;
            if (module || executable) addresses.Add(word);
        }
        return addresses;
    }

    /// <summary>
    /// The names the module's own body holds: the console's own text, each name ended by a zero. A name is the
    /// console's own letters and the marks that go with them; the numbers the body also holds are not names.
    /// </summary>
    private static IReadOnlyList<string> ReadNames(ReadOnlySpan<byte> body)
    {
        var names = new List<string>();
        int start = 0;
        for (int at = 0; at < body.Length; at++)
        {
            byte value = body[at];
            if (IsNameCharacter(value)) continue;
            if (value == 0 && at - start >= 3)
            {
                names.Add(System.Text.Encoding.ASCII.GetString(body[start..at]));
                start = at + 1;
                continue;
            }
            start = at + 1;
        }
        return names;
    }

    /// <summary>Whether the byte is a character a name of the console's own is written with.</summary>
    private static bool IsNameCharacter(byte value) =>
        value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z'
        or (byte)' ' or (byte)'-' or (byte)'.' or (byte)'_' or (byte)',' or (byte)'!';

    private static string ReadName(ReadOnlySpan<byte> bytes)
    {
        int end = NameOffset;
        while (end < NameOffset + 32 && bytes[end] != 0) end++;
        return System.Text.Encoding.ASCII.GetString(bytes[NameOffset..end]);
    }

    /// <summary>How many bytes of the module the header gives as its own code.</summary>
    public int CodeLength => (int)Header.DataStart - CodeOffset;

    /// <summary>The module's code, from <see cref="CodeOffset"/> to where the module's own data begins.</summary>
    public ReadOnlyMemory<byte> Code => Image.Slice(CodeOffset, CodeLength);

    /// <summary>How many bytes of the module the header gives as its own data.</summary>
    public int DataLength => (int)(Header.DataEnd - Header.Base) - (int)Header.DataStart;

    /// <summary>
    /// The module's own data: the block that follows the module's own code. The block opens with sixteen empty words
    /// and then holds the module's own body.
    /// </summary>
    public ReadOnlyMemory<byte> Data => Image.Slice((int)Header.DataStart, DataLength);

    /// <summary>
    /// The bytes of the module that follow its own data. Seventy-five of the disc's seventy-eight modules hold more
    /// of their own code there; the other three — the world map's module, <c>d03.bin</c> and <c>d50.bin</c> — leave
    /// it empty.
    /// </summary>
    public ReadOnlyMemory<byte> Tail => Image.Slice((int)(Header.DataEnd - Header.Base));

    /// <summary>The module's own body: its data less the sixteen words the block opens with.</summary>
    public ReadOnlyMemory<byte> DataBody => Image.Slice((int)Header.DataStart + DataHeadWords * 4, (int)Header.DataSize);

    /// <summary>
    /// The addresses of code the module's own body holds: the addresses of the module's own code and the addresses of
    /// the retail executable's own code.
    /// </summary>
    public IReadOnlyList<uint> Addresses { get; } = [];

    /// <summary>
    /// The names the module's own body holds: the console's own text, each name ended by a zero.
    /// <para>
    /// Only the attract stage names anything: its module names the four stages its own code stands for.
    /// </para>
    /// </summary>
    public IReadOnlyList<string> Names { get; } = [];

    /// <summary>
    /// The changes of stage the module's own code states: the stages this stage changes to and the map slices they
    /// stand in, read out of the module's own code.
    /// <para>
    /// A stage's code states a change of stage when the stage moves somewhere else — the stage it is on says so when
    /// it begins, and the retail executable says so for the attract stage and for the stage a new game begins in.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3StageChange> StageChanges { get; }

    /// <summary>Reads the stage module at <paramref name="index"/> of the retail file.</summary>
    public static Wild3StageModule Read(ReadOnlyMemory<byte> file, int index)
    {
        if (index < 0 || (long)(index + 1) * ModuleSize > file.Length)
            throw new ArgumentOutOfRangeException(nameof(index), $"Wild Arms 3 has no stage module {index}.");
        return new Wild3StageModule(index, file.Slice(index * ModuleSize, ModuleSize));
    }

    /// <summary>Reads every stage module of the retail file, in file order.</summary>
    public static IReadOnlyList<Wild3StageModule> ReadAll(ReadOnlyMemory<byte> file)
    {
        int count = file.Length / ModuleSize;
        var modules = new Wild3StageModule[count];
        for (int index = 0; index < count; index++) modules[index] = Read(file, index);
        return modules;
    }
}
