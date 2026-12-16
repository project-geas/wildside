// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// Metadata header for one <c>MWo3</c> battle-effect overlay module inside <c>BTL/BTLOVR.BIN</c>
/// (192 fixed <c>0x20000</c>-byte slots paired 1-to-1 with <c>BTL/BTLODT.BIN</c> entries <c>0..191</c>,
/// sharing the same Media.Vision <c>MWo3</c> format and unified module kind space as <c>STG/STGEVTP.BIN</c>).
/// </summary>
public readonly record struct Wild3BattleOverlayHeader(
    int Index,
    string Name,
    uint Kind,
    uint Base,
    uint DataStart,
    uint DataSize,
    uint DataOffset,
    uint DataEnd);

/// <summary>
/// Runtime timing and cue metadata extracted directly from one <c>BTL/BTLOVR.BIN</c> battle-effect overlay's
/// 60Hz tick bytecode (<c>0x01980000</c>): total 60Hz timeline frames, sprite-bank/camera usage flags, and
/// embedded <c>0x001A0940</c> SFX IDs.
/// </summary>
public sealed record Wild3BattleOverlayCue(
    int Index,
    string Name,
    uint Kind,
    int TimelineFrames,
    bool UsesSpriteAnimBank,
    bool UsesCameraCue,
    IReadOnlyList<uint> SfxIds);

/// <summary>
/// Reader for the installed US retail <c>BTL/BTLOVR.BIN</c> archive (25,165,824 bytes = 192 × 131,072-byte
/// <c>MWo3</c> battle-effect overlay modules loaded at <c>0x01980000</c>).
/// </summary>
public sealed class Wild3BattleOverlayArchive
{
    /// <summary>Path of the archive relative to the disc folder.</summary>
    public const string File = "BTL/BTLOVR.BIN";

    /// <summary>Fixed byte stride of each overlay module slot.</summary>
    public const int ModuleSize = 0x20000;

    /// <summary>Total number of battle-effect overlay modules in the retail archive.</summary>
    public const int Count = 192;

    /// <summary>Expected <c>MWo3</c> magic word at offset +0x00.</summary>
    public const uint Magic = Wild3StageModule.Magic;

    /// <summary>Expected MIPS load base address (<c>0x01980000</c>) for every retail battle overlay.</summary>
    public const uint ExpectedBase = 0x01980000u;

    private const uint SfxPlayAddr = 0x001A0940u;
    private const uint SpriteBankPlayAddr = 0x0017BA70u;
    private const uint CameraCueAddrA = 0x001970E0u;
    private const uint CameraCueAddrB = 0x00197860u;
    private const uint CameraCueAddrC = 0x00197C30u;

    private readonly Wild3BattleOverlayHeader[] _headers;

    /// <summary>All 192 decoded battle-effect overlay headers in slot order (<c>0..191</c>).</summary>
    public IReadOnlyList<Wild3BattleOverlayHeader> Headers => _headers;

    private Wild3BattleOverlayArchive(Wild3BattleOverlayHeader[] headers)
    {
        _headers = headers;
    }

    /// <summary>
    /// Reads and validates all 192 <c>MWo3</c> module headers from an installed <c>BTL/BTLOVR.BIN</c> stream
    /// without buffering the 24 MB body in memory.
    /// </summary>
    public static Wild3BattleOverlayArchive Open(Stream stream)
    {
        if (stream.Length < (long)Count * ModuleSize)
            throw new InvalidDataException($"BTL/BTLOVR.BIN is {stream.Length} bytes, expected at least {(long)Count * ModuleSize}.");

        var headers = new Wild3BattleOverlayHeader[Count];
        Span<byte> head = stackalloc byte[0x40];
        for (int i = 0; i < Count; i++)
        {
            stream.Position = (long)i * ModuleSize;
            int read = stream.Read(head);
            if (read < 0x40)
                throw new InvalidDataException($"BTL/BTLOVR.BIN slot {i} header truncated.");
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(head);
            if (magic != Magic)
                throw new InvalidDataException($"BTL/BTLOVR.BIN slot {i} missing MWo3 magic (0x{magic:X8}).");
            uint kind = BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
            uint baseAddr = BinaryPrimitives.ReadUInt32LittleEndian(head[8..]);
            uint dataStart = BinaryPrimitives.ReadUInt32LittleEndian(head[12..]);
            uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(head[16..]);
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(head[20..]);
            uint dataEnd = BinaryPrimitives.ReadUInt32LittleEndian(head[24..]);
            uint dataEndCopy = BinaryPrimitives.ReadUInt32LittleEndian(head[28..]);
            if (baseAddr != ExpectedBase || dataEnd != dataEndCopy)
                throw new InvalidDataException($"BTL/BTLOVR.BIN slot {i} header invariant mismatch (base=0x{baseAddr:X}, end=0x{dataEnd:X}/0x{dataEndCopy:X}).");
            int nameEnd = 0x20;
            while (nameEnd < 0x40 && head[nameEnd] != 0) nameEnd++;
            string name = Encoding.ASCII.GetString(head.Slice(0x20, nameEnd - 0x20));
            headers[i] = new Wild3BattleOverlayHeader(i, name, kind, baseAddr, dataStart, dataSize, dataOffset, dataEnd);
        }
        return new Wild3BattleOverlayArchive(headers);
    }

    /// <summary>
    /// Extracts the 60Hz timeline duration, sprite/camera cue usage, and embedded <c>0x001A0940</c> SFX IDs
    /// for battle-effect overlay slot <paramref name="index"/> (<c>0..191</c>).
    /// </summary>
    public Wild3BattleOverlayCue? ReadCue(Stream stream, int index)
    {
        if (index < 0 || index >= _headers.Length) return null;
        Wild3BattleOverlayHeader hdr = _headers[index];
        int codeEnd = (int)Math.Clamp(hdr.DataStart, Wild3StageModule.CodeOffset, ModuleSize);
        if (codeEnd <= Wild3StageModule.CodeOffset)
            return new Wild3BattleOverlayCue(index, hdr.Name, hdr.Kind, 0, false, false, []);

        byte[] code = new byte[codeEnd];
        stream.Position = (long)index * ModuleSize;
        int got = stream.Read(code, 0, codeEnd);
        if (got < codeEnd) return null;

        int maxFrame = 0;
        bool usesSpriteBank = false;
        bool usesCameraCue = false;
        var sfxIds = new List<uint>();

        for (int off = Wild3StageModule.CodeOffset; off + 4 <= codeEnd; off += 4)
        {
            uint w = BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan(off, 4));
            uint op = (w >> 26) & 0x3Fu;

            // Detect 60Hz frame counter comparisons: lhu rt, 2(rs) followed by slti/sltiu/addiu constant in 15..1800.
            if (op == 37 && (w & 0xFFFFu) == 2 && off + 8 <= codeEnd)
            {
                for (int fwd = 1; fwd <= 4 && off + fwd * 4 + 4 <= codeEnd; fwd++)
                {
                    uint fw = BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan(off + fwd * 4, 4));
                    uint fop = (fw >> 26) & 0x3Fu;
                    int fimm = (int)(fw & 0xFFFFu);
                    if (fop is 9 or 10 or 11 && fimm is >= 15 and <= 1800)
                    {
                        if (fop == 9 && ((fw >> 21) & 0x1Fu) != 0) continue;
                        if (fimm > maxFrame) maxFrame = fimm;
                        break;
                    }
                }
            }

            if (op != 3) continue; // JAL
            uint target = (w & 0x03FFFFFFu) << 2;
            if (target == SpriteBankPlayAddr) usesSpriteBank = true;
            else if (target is CameraCueAddrA or CameraCueAddrB or CameraCueAddrC) usesCameraCue = true;
            else if (target == SfxPlayAddr)
            {
                uint? hi = null, lo = null;
                ReadOnlySpan<int> offsets = [4, -4, -8, -12, -16];
                for (int k = 0; k < offsets.Length; k++)
                {
                    int bo = off + offsets[k];
                    if (bo < Wild3StageModule.CodeOffset || bo + 4 > codeEnd) continue;
                    uint bw = BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan(bo, 4));
                    uint bop = (bw >> 26) & 0x3Fu;
                    uint brs = (bw >> 21) & 0x1Fu;
                    uint brt = (bw >> 16) & 0x1Fu;
                    uint imm = bw & 0xFFFFu;
                    if (bop == 13 && brt == 4 && lo is null) lo = imm;
                    else if (bop == 9 && brt == 4 && brs == 0 && lo is null) { lo = imm; hi = 0; }
                    else if (bop == 15 && hi is null && brt is 2 or 3 or 4) hi = imm;
                }
                if (hi is { } h && lo is { } l)
                {
                    uint sid = (h << 16) | l;
                    if (!sfxIds.Contains(sid)) sfxIds.Add(sid);
                }
            }
        }

        return new Wild3BattleOverlayCue(index, hdr.Name, hdr.Kind, maxFrame, usesSpriteBank, usesCameraCue, sfxIds);
    }
}
