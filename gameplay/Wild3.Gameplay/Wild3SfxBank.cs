// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One mono PS2 SPU2 ADPCM sound effect clip inside a retail sound bank.</summary>
public readonly record struct Wild3SfxClip(int Index, int Offset, int ByteLength, byte EndFlag);

/// <summary>
/// Wild Arms 3's system sound effects bank (<c>SYS/SYS.BIN</c>, block 12): an <c>SShd</c> header followed by a
/// 393,504-byte PS2 SPU2 ADPCM waveform bank (<c>BD</c>) at offset <c>0x2000</c> containing 37 system SFX clips.
/// </summary>
public sealed class Wild3SfxBank
{
    public const string File = "SYS/SYS.BIN";
    public const uint ArchiveBase = 0x01D00000;
    public const int SystemSfxBlockIndex = 12;
    public const int DefaultSampleRate = 22050;

    public const string StageSfxFile = "STG/STGSE.BIN";
    public const uint StageSfxTableAddress = 0x002D29F8;
    public const int StageSfxBankCount = 126;

    public const string BattleSfxFile = "BTL/BTLSE.BIN";
    public const uint BattleSfxTableAddress = 0x002D2BF0;
    public const int BattleSfxBankCount = 205;

    public const int SectorBytes = 2048;

    private const int AdpcmFrameBytes = 16;
    private const int SamplesPerFrame = 28;
    private static readonly double[] FilterPos = [0.0, 60.0 / 64.0, 115.0 / 64.0, 98.0 / 64.0, 122.0 / 64.0];
    private static readonly double[] FilterNeg = [0.0, 0.0, -52.0 / 64.0, -55.0 / 64.0, -60.0 / 64.0];

    private readonly byte[] _bd;

    /// <summary>All PS2 SPU2 ADPCM clips indexed in the waveform bank.</summary>
    public IReadOnlyList<Wild3SfxClip> Clips { get; }

    public Wild3SfxBank(byte[] sysBin)
    {
        uint startPtr = BinaryPrimitives.ReadUInt32LittleEndian(sysBin.AsSpan(SystemSfxBlockIndex * 4, 4));
        uint endPtr = BinaryPrimitives.ReadUInt32LittleEndian(sysBin.AsSpan((SystemSfxBlockIndex + 1) * 4, 4));
        int blockOff = (int)(startPtr - ArchiveBase);
        int blockLen = (int)(endPtr - startPtr);
        int bdLen = (int)BinaryPrimitives.ReadUInt32LittleEndian(sysBin.AsSpan(blockOff + 4, 4));
        int bdOff = blockOff + (blockLen - bdLen);
        _bd = new byte[bdLen];
        Buffer.BlockCopy(sysBin, bdOff, _bd, 0, bdLen);
        Clips = ScanClips(_bd);
    }

    private Wild3SfxBank(byte[] rawBd, bool _)
    {
        _bd = rawBd;
        Clips = ScanClips(_bd);
    }

    /// <summary>Creates a sound bank directly from a raw PS2 SPU2 ADPCM waveform bank (<c>BD</c>).</summary>
    public static Wild3SfxBank FromRawBd(byte[] rawBd) => new(rawBd, true);

    /// <summary>Reads one raw <c>BD</c> sound bank from a sector-indexed archive (<c>STG/STGSE.BIN</c> or <c>BTL/BTLSE.BIN</c>).</summary>
    public static Wild3SfxBank? ReadArchiveBank(
        byte[] executable,
        uint tableAddress,
        int bankCount,
        Stream archiveStream,
        long archiveLength,
        int bankIndex)
    {
        if (bankIndex < 0 || bankIndex >= bankCount) return null;
        int tableOff = (int)(tableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        uint totalSectors = (uint)(archiveLength / SectorBytes);
        uint s0 = BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + bankIndex * 4, 4));
        uint s1 = bankIndex + 1 < bankCount
            ? BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + (bankIndex + 1) * 4, 4))
            : totalSectors;
        if (s1 <= s0) return null;
        byte[] bd = new byte[(s1 - s0) * SectorBytes];
        archiveStream.Seek((long)s0 * SectorBytes, SeekOrigin.Begin);
        int read = 0;
        while (read < bd.Length)
        {
            int n = archiveStream.Read(bd, read, bd.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return FromRawBd(read == bd.Length ? bd : bd[..read]);
    }

    private static IReadOnlyList<Wild3SfxClip> ScanClips(byte[] bd)
    {
        var clips = new List<Wild3SfxClip>();
        int clipStart = 0;
        for (int off = 0; off + AdpcmFrameBytes <= bd.Length; off += AdpcmFrameBytes)
        {
            byte flag = bd[off + 1];
            if ((flag & 1) != 0)
            {
                int clipEnd = off + AdpcmFrameBytes;
                if (clipEnd - clipStart >= 32)
                    clips.Add(new Wild3SfxClip(clips.Count, clipStart, clipEnd - clipStart, flag));
                clipStart = clipEnd;
            }
        }
        return clips;
    }

    /// <summary>Decodes clip <paramref name="clipIndex"/> into 16-bit signed mono PCM bytes.</summary>
    /// <summary>Returns the exact playback duration in seconds of clip <paramref name="clipIndex"/> (22.05 kHz PS2 ADPCM).</summary>
    public double ClipDurationSeconds(int clipIndex)
    {
        if (clipIndex < 0 || clipIndex >= Clips.Count) return 0.0;
        long samples = (Clips[clipIndex].ByteLength / 16) * 28L;
        return (double)samples / DefaultSampleRate;
    }

    public byte[] DecodeClipPcm16(int clipIndex)
    {
        if (clipIndex < 0 || clipIndex >= Clips.Count) return [];
        Wild3SfxClip clip = Clips[clipIndex];
        int frames = clip.ByteLength / AdpcmFrameBytes;
        byte[] pcm = new byte[frames * SamplesPerFrame * 2];
        double s1 = 0, s2 = 0;
        int dst = 0;
        for (int f = 0; f < frames; f++)
        {
            ReadOnlySpan<byte> frame = _bd.AsSpan(clip.Offset + f * AdpcmFrameBytes, AdpcmFrameBytes);
            int shift = frame[0] & 0x0F;
            int filter = (frame[0] >> 4) & 0x07;
            if (filter > 4) filter = 0;
            double fp = FilterPos[filter], fn = FilterNeg[filter];
            for (int i = 0; i < 14; i++)
            {
                byte b = frame[2 + i];
                WriteSample(DecodeNibble(b & 0x0F, shift, fp, fn, ref s1, ref s2), pcm, ref dst);
                WriteSample(DecodeNibble(b >> 4, shift, fp, fn, ref s1, ref s2), pcm, ref dst);
            }
        }
        return pcm;
    }

    private static short DecodeNibble(int nibble, int shift, double fp, double fn, ref double s1, ref double s2)
    {
        int signed = (nibble << 28) >> 28;
        double sample = (signed << 12) >> shift;
        sample += s1 * fp + s2 * fn;
        s2 = s1;
        s1 = sample;
        return (short)Math.Clamp((int)Math.Round(sample), short.MinValue, short.MaxValue);
    }

    private static void WriteSample(short sample, byte[] dst, ref int offset)
    {
        dst[offset++] = (byte)(sample & 0xFF);
        dst[offset++] = (byte)((sample >> 8) & 0xFF);
    }
}
