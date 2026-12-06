// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One music track entry in <c>BGM/WA3BGM.DAT</c>, read from the sector table at <c>0x002D2800</c> in <c>SCUS_972.03</c>.</summary>
/// <param name="Index">Zero-based track index (0..125).</param>
/// <param name="SectorOffset">Start sector (2048-byte sectors) inside <c>BGM/WA3BGM.DAT</c>.</param>
/// <param name="SectorCount">Length in 2048-byte sectors.</param>
/// <summary>Decoded stereo 16-bit PCM track with detected SPU-ADPCM loop sample bounds.</summary>
public readonly record struct Wild3BgmDecoded(byte[] Pcm16Stereo, int LoopStartSample, int LoopEndSample, int SampleRate);

public readonly record struct Wild3BgmTrack(int Index, uint SectorOffset, uint SectorCount)
{
    /// <summary>Start byte offset in <c>BGM/WA3BGM.DAT</c>.</summary>
    public long ByteOffset => (long)SectorOffset * Wild3BgmArchive.SectorBytes;

    /// <summary>Length in bytes.</summary>
    public long ByteLength => (long)SectorCount * Wild3BgmArchive.SectorBytes;
}

/// <summary>
/// Wild Arms 3's streaming music archive (<c>BGM/WA3BGM.DAT</c>): 126 stereo PS2 SPU2 ADPCM tracks indexed by
/// the sector table at <c>0x002D2800</c> in <c>SCUS_972.03</c>, interleaved in 2048-byte (<c>0x800</c>) blocks per channel.
/// </summary>
public sealed class Wild3BgmArchive
{
    /// <summary>Relative path of the music archive inside the disc installation.</summary>
    public const string File = "BGM/WA3BGM.DAT";

    /// <summary>Virtual address of the 126-entry sector table in <c>SCUS_972.03</c>.</summary>
    public const uint SectorTableAddress = 0x002D2800;

    /// <summary>Number of tracks in <c>BGM/WA3BGM.DAT</c>.</summary>
    public const int TrackCount = 126;

    /// <summary>Bytes per CD/DVD sector and per channel interleave block.</summary>
    public const int SectorBytes = 2048;

    /// <summary>Standard PS2 SPU2 streaming sample rate in Hz.</summary>
    public const int SampleRate = 48000;

    private const int AdpcmFrameBytes = 16;
    private const int SamplesPerFrame = 28;

    private static readonly double[] FilterPos = [0.0, 60.0 / 64.0, 115.0 / 64.0, 98.0 / 64.0, 122.0 / 64.0];
    private static readonly double[] FilterNeg = [0.0, 0.0, -52.0 / 64.0, -55.0 / 64.0, -60.0 / 64.0];

    /// <summary>All 126 tracks indexed by <c>SCUS_972.03</c>.</summary>
    public IReadOnlyList<Wild3BgmTrack> Tracks { get; }

    public Wild3BgmArchive(byte[] executable, long archiveByteLength)
    {
        int tableOff = (int)(SectorTableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        uint totalSectors = (uint)(archiveByteLength / SectorBytes);
        var tracks = new Wild3BgmTrack[TrackCount];
        for (int i = 0; i < TrackCount; i++)
        {
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + i * 4, 4));
            uint next = i + 1 < TrackCount
                ? BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + (i + 1) * 4, 4))
                : totalSectors;
            uint count = next >= start ? next - start : 0;
            tracks[i] = new Wild3BgmTrack(i, start, count);
        }
        Tracks = tracks;
    }

    /// <summary>
    /// Decodes up to <paramref name="maxSeconds"/> of track <paramref name="trackIndex"/> from
    /// <paramref name="bgmStream"/> into 16-bit signed interleaved stereo PCM bytes.
    /// </summary>
    /// <summary>Returns the exact duration in seconds of track <paramref name="trackIndex"/> from its stereo ADPCM sector count.</summary>
    public double TrackLengthSeconds(int trackIndex)
    {
        if (trackIndex < 0 || trackIndex >= Tracks.Count) return 0.0;
        long pairs = Tracks[trackIndex].SectorCount / 2;
        return (pairs * 3584.0) / SampleRate;
    }

    /// <summary>Returns the combined duration in seconds across all 126 tracks in <c>BGM/WA3BGM.DAT</c>.</summary>
    public double TotalDurationSeconds()
    {
        double total = 0.0;
        for (int i = 0; i < Tracks.Count; i++) total += TrackLengthSeconds(i);
        return total;
    }

    public byte[] DecodeTrackPcm16(Stream bgmStream, int trackIndex, int maxSeconds = 15) =>
        DecodeTrackWithLoop(bgmStream, trackIndex, maxSeconds).Pcm16Stereo;

    /// <summary>
    /// Decodes track <paramref name="trackIndex"/> into 16-bit stereo PCM along with detected SPU-ADPCM loop points.
    /// Pass <paramref name="maxSeconds"/> &lt;= 0 to decode the entire full-length retail track.
    /// </summary>
    public Wild3BgmDecoded DecodeTrackWithLoop(Stream bgmStream, int trackIndex, int maxSeconds = 0)
    {
        Wild3BgmTrack track = Tracks[trackIndex];
        int framesPerInterleave = SectorBytes / AdpcmFrameBytes;
        int samplesPerInterleave = framesPerInterleave * SamplesPerFrame;
        long totalPairs = track.SectorCount / 2;
        long maxPairs = maxSeconds > 0
            ? Math.Min(totalPairs, ((long)maxSeconds * SampleRate + samplesPerInterleave - 1) / samplesPerInterleave)
            : totalPairs;
        if (maxPairs <= 0) return new Wild3BgmDecoded([], 0, 0, SampleRate);

        byte[] pcm = new byte[maxPairs * samplesPerInterleave * 4];
        byte[] block = new byte[SectorBytes * 2];
        double l1 = 0, l2 = 0, r1 = 0, r2 = 0;
        int dst = 0;
        int loopStartSample = 0;
        int loopEndSample = -1;

        bgmStream.Seek(track.ByteOffset, SeekOrigin.Begin);
        for (long pair = 0; pair < maxPairs; pair++)
        {
            int read = ReadExact(bgmStream, block);
            if (read < block.Length) break;
            for (int f = 0; f < framesPerInterleave; f++)
            {
                ReadOnlySpan<byte> lf = block.AsSpan(f * AdpcmFrameBytes, AdpcmFrameBytes);
                ReadOnlySpan<byte> rf = block.AsSpan(SectorBytes + f * AdpcmFrameBytes, AdpcmFrameBytes);
                int currentSample = dst / 4;
                byte flags = lf[1];
                if ((flags & 0x04) != 0 && loopStartSample == 0) loopStartSample = currentSample;
                DecodeFrameStereo(lf, rf, ref l1, ref l2, ref r1, ref r2, pcm, ref dst);
                if ((flags & 0x01) != 0)
                {
                    loopEndSample = dst / 4;
                    break;
                }
            }
            if (loopEndSample >= 0) break;
        }
        byte[] trimmed = dst == pcm.Length ? pcm : pcm[..dst];
        int totalSamples = trimmed.Length / 4;
        return new Wild3BgmDecoded(trimmed, Math.Clamp(loopStartSample, 0, totalSamples), loopEndSample >= 0 ? loopEndSample : totalSamples, SampleRate);
    }

    private static int ReadExact(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static void DecodeFrameStereo(
        ReadOnlySpan<byte> leftFrame,
        ReadOnlySpan<byte> rightFrame,
        ref double l1, ref double l2,
        ref double r1, ref double r2,
        byte[] dst, ref int offset)
    {
        int lShift = leftFrame[0] & 0x0F;
        int lFilter = (leftFrame[0] >> 4) & 0x07;
        if (lFilter > 4) lFilter = 0;
        int rShift = rightFrame[0] & 0x0F;
        int rFilter = (rightFrame[0] >> 4) & 0x07;
        if (rFilter > 4) rFilter = 0;

        double lp = FilterPos[lFilter], ln = FilterNeg[lFilter];
        double rp = FilterPos[rFilter], rn = FilterNeg[rFilter];

        for (int i = 0; i < 14; i++)
        {
            byte lb = leftFrame[2 + i];
            byte rb = rightFrame[2 + i];
            WriteSample(DecodeNibble(lb & 0x0F, lShift, lp, ln, ref l1, ref l2), dst, ref offset);
            WriteSample(DecodeNibble(rb & 0x0F, rShift, rp, rn, ref r1, ref r2), dst, ref offset);
            WriteSample(DecodeNibble(lb >> 4, lShift, lp, ln, ref l1, ref l2), dst, ref offset);
            WriteSample(DecodeNibble(rb >> 4, rShift, rp, rn, ref r1, ref r2), dst, ref offset);
        }
    }

    private static short DecodeNibble(int nibble, int shift, double fPos, double fNeg, ref double s1, ref double s2)
    {
        int signed = (nibble << 28) >> 28;
        double sample = (signed << 12) >> shift;
        sample += s1 * fPos + s2 * fNeg;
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
