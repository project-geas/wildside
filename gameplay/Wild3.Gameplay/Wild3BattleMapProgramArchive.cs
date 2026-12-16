// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// Metadata header for one <c>MWo3</c> battle-map program module inside <c>BTL/BTLDMEP.BIN</c>
/// (77 fixed <c>0x10000</c>-byte slots paired 1-to-1 with <c>BTL/BTLDMED.BIN</c> battle maps <c>0..76</c>,
/// loaded at <c>0x019C0000</c>).
/// </summary>
public readonly record struct Wild3BattleMapProgramHeader(
    int MapId,
    string Name,
    uint Kind,
    uint Base,
    uint DataStart,
    uint DataSize,
    uint DataOffset,
    uint DataEnd);

/// <summary>
/// Decoded runtime capability metadata for one <c>BTL/BTLDMEP.BIN</c> battle-map program module:
/// its retail <c>MWo3</c> kind (<c>245..257</c>), <c>SCUS_972.03 0x002B2B50</c> init/tick routine pointers,
/// fog-switch (<c>0x00170E70</c>) and billboard sprite-bank (<c>0x0017BA70</c>) usage, and arena motion mode.
/// </summary>
public readonly record struct Wild3BattleMapProgramInfo(
    int MapId,
    string Name,
    uint Kind,
    uint InitRoutine,
    uint TickRoutine,
    bool CallsFogSwitch,
    bool UsesSpriteAnimBank)
{
    /// <summary>True for <c>batldhse.bin</c> (<c>kind=248</c>: Horseback Chase maps 33, 43, 44, 45, 66).</summary>
    public bool IsHorsebackChase => Kind == Wild3BattleMapProgramArchive.KindHorsebackChase;

    /// <summary>True for <c>batld05.bin</c> (<c>kind=252</c>: Runaway Express Train map 1).</summary>
    public bool IsTrainChase => Kind == Wild3BattleMapProgramArchive.KindTrainChase;

    /// <summary>True for <c>batldsnd.bin</c> (<c>kind=246</c>: Sandcraft Sea of Sand map 3).</summary>
    public bool IsSandcraftSea => Kind == Wild3BattleMapProgramArchive.KindSandcraftSea;

    /// <summary>True for <c>batldrnv.bin</c> (<c>kind=247</c>: Lombardia Aerial Sky map 11).</summary>
    public bool IsAerialSky => Kind == Wild3BattleMapProgramArchive.KindAerialSky;

    /// <summary>True for arenas that scroll road/canyon/sea strips at 60Hz (<c>batldhse</c> or <c>batld05</c>).</summary>
    public bool ScrollsHorizon => IsHorsebackChase || IsTrainChase;
}

/// <summary>
/// Reader for the installed US retail <c>BTL/BTLDMEP.BIN</c> archive (5,046,272 bytes = 77 × 65,536-byte
/// <c>MWo3</c> battle-map program modules loaded at <c>0x019C0000</c>).
/// </summary>
public sealed class Wild3BattleMapProgramArchive
{
    public const string File = "BTL/BTLDMEP.BIN";
    public const int ModuleSize = 0x10000;
    public const int Count = Wild3Executable.BattleMapCount;
    public const uint Magic = Wild3StageModule.Magic;
    public const uint ExpectedBase = 0x019C0000u;

    public const uint KindStandard = 245;
    public const uint KindSandcraftSea = 246;
    public const uint KindAerialSky = 247;
    public const uint KindHorsebackChase = 248;
    public const uint KindSpecial02 = 249;
    public const uint KindAmbientSprites = 251;
    public const uint KindTrainChase = 252;
    public const uint KindAmbientSprites06 = 253;
    public const uint KindAtmospheric29 = 254;
    public const uint KindUnderwater40 = 257;

    private const uint FogSwitchAddr = 0x00170E70u;
    private const uint SpriteBankPlayAddr = 0x0017BA70u;

    private readonly Wild3BattleMapProgramHeader[] _headers;

    /// <summary>All 77 decoded battle-map program headers in map order (<c>0..76</c>).</summary>
    public IReadOnlyList<Wild3BattleMapProgramHeader> Headers => _headers;

    private Wild3BattleMapProgramArchive(Wild3BattleMapProgramHeader[] headers)
    {
        _headers = headers;
    }

    /// <summary>Reads and validates all 77 <c>MWo3</c> battle-map module headers from <c>BTL/BTLDMEP.BIN</c>.</summary>
    public static Wild3BattleMapProgramArchive Open(Stream stream)
    {
        if (stream.Length < (long)Count * ModuleSize)
            throw new InvalidDataException($"BTL/BTLDMEP.BIN is {stream.Length} bytes, expected at least {(long)Count * ModuleSize}.");

        var headers = new Wild3BattleMapProgramHeader[Count];
        Span<byte> head = stackalloc byte[0x40];
        for (int i = 0; i < Count; i++)
        {
            stream.Position = (long)i * ModuleSize;
            int read = stream.Read(head);
            if (read < 0x40)
                throw new InvalidDataException($"BTL/BTLDMEP.BIN slot {i} header truncated.");
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(head);
            if (magic != Magic)
                throw new InvalidDataException($"BTL/BTLDMEP.BIN slot {i} missing MWo3 magic (0x{magic:X8}).");
            uint kind = BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
            uint baseAddr = BinaryPrimitives.ReadUInt32LittleEndian(head[8..]);
            uint dataStart = BinaryPrimitives.ReadUInt32LittleEndian(head[12..]);
            uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(head[16..]);
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(head[20..]);
            uint dataEnd = BinaryPrimitives.ReadUInt32LittleEndian(head[24..]);
            uint dataEndCopy = BinaryPrimitives.ReadUInt32LittleEndian(head[28..]);
            if (baseAddr != ExpectedBase || dataEnd != dataEndCopy)
                throw new InvalidDataException($"BTL/BTLDMEP.BIN slot {i} header invariant mismatch (base=0x{baseAddr:X}, end=0x{dataEnd:X}/0x{dataEndCopy:X}).");
            int nameEnd = 0x20;
            while (nameEnd < 0x40 && head[nameEnd] != 0) nameEnd++;
            string name = Encoding.ASCII.GetString(head.Slice(0x20, nameEnd - 0x20));
            headers[i] = new Wild3BattleMapProgramHeader(i, name, kind, baseAddr, dataStart, dataSize, dataOffset, dataEnd);
        }
        return new Wild3BattleMapProgramArchive(headers);
    }

    /// <summary>
    /// Scans the MIPS code section of battle-map module <paramref name="mapId"/> (<c>0..76</c>) for retail
    /// <c>0x00170E70</c> fog-switch and <c>0x0017BA70</c> sprite-bank emitter calls, paired with its
    /// <c>SCUS_972.03 0x002B2B50</c> init/tick routine pointers when <paramref name="executable"/> is provided.
    /// </summary>
    public Wild3BattleMapProgramInfo ReadInfo(Stream stream, int mapId, Wild3Executable? executable = null)
    {
        if (mapId < 0 || mapId >= _headers.Length)
            throw new ArgumentOutOfRangeException(nameof(mapId), $"Battle map program ID {mapId} is out of range (0..{_headers.Length - 1}).");

        Wild3BattleMapProgramHeader h = _headers[mapId];
        int codeBytes = (int)Math.Min(h.DataStart, (uint)(ModuleSize - 0x40));
        bool callsFog = h.Kind == KindStandard; // batldtes delegates init to SCUS_972.03 0x001713D0 which invokes 0x00170E70
        bool usesSpriteBank = false;
        if (codeBytes >= 4)
        {
            byte[] code = new byte[codeBytes];
            stream.Position = (long)mapId * ModuleSize + 0x40;
            stream.ReadExactly(code);
            for (int off = 0; off + 4 <= code.Length; off += 4)
            {
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan(off, 4));
                if ((word >> 26) != 3u) continue; // jal
                uint target = (word & 0x03FFFFFFu) << 2;
                if (target == FogSwitchAddr) callsFog = true;
                else if (target == SpriteBankPlayAddr) usesSpriteBank = true;
            }
        }
        (uint initFn, uint tickFn) = executable?.BattleMapRoutines(mapId) ?? (0u, 0u);
        return new Wild3BattleMapProgramInfo(mapId, h.Name, h.Kind, initFn, tickFn, callsFog, usesSpriteBank);
    }
}
