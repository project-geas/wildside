// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One mono PS2 SPU2 ADPCM sound effect clip inside a retail sound bank.</summary>
public readonly record struct Wild3SfxClip(int Index, int Offset, int ByteLength, byte EndFlag);

/// <summary>One 16-byte PS2 <c>SShd</c> (<c>SNDN2DRV.IRX</c>) tone descriptor mapping a key to an ADPCM offset in <c>BD</c>.</summary>
public readonly record struct Wild3SshdTone(
    byte CenterNote,
    sbyte FineTune,
    int BdOffset,
    ushort Adsr1,
    ushort Adsr2,
    byte Volume,
    byte Pan,
    byte Flags);

/// <summary>One sequenced note event (<c>0xA0</c>) inside a retail <c>SShd</c> SFX track (<c>Velocity == 0</c> is Note-Off).</summary>
public readonly record struct Wild3SshdNoteEvent(int Tick, byte Program, byte Key, byte Velocity);

/// <summary>One sequenced sound effect track inside a retail <c>SShd</c> header.</summary>
public readonly record struct Wild3SshdTrack(int Index, int TotalTicks, IReadOnlyList<Wild3SshdNoteEvent> Events);

/// <summary>
/// Wild Arms 3's PS2 SPU2 ADPCM sound effect bank (<c>SShd</c> header + <c>BD</c> waveform bank):
/// covers <c>SYS/SYS.BIN</c> block 12 (Slot 0 <c>0x8000</c>), <c>STG/STGSE.BIN</c> (Slot 1 shared bank 104
/// <c>0x4000</c> + per-stage Slot 2 <c>0x2000</c> &amp; Slot 3 <c>0x1000</c>), and <c>BTL/BTLSE.BIN</c>
/// (Battle Slot 1 core bank 1 <c>0x4000</c> &amp; Slot 2 magic/effect bank 4 <c>0x2000</c>).
/// </summary>
public sealed class Wild3SfxBank
{
    public const string File = "SYS/SYS.BIN";
    public const uint ArchiveBase = 0x01D00000;
    public const int SystemSfxBlockIndex = 12;
    public const int DefaultSampleRate = 22050;
    public const double Spu2BaseSampleRate = 48000.0;
    public const double TicksPerSecond = 240.0;

    /// <summary>Retail <c>SCUS_972.03</c> <c>SShd</c> addresses for the 4 built-in sound banks.</summary>
    public const uint SystemSshdAddress = 0x0044A37C;
    public const uint FieldSharedSshdAddress = 0x0044BA3C;
    public const int FieldSharedBankIndex = 104;
    public const uint BattleCoreSshdAddress = 0x0044CA9C;
    public const int BattleCoreBankIndex = 1;
    public const uint BattleMagicSshdAddress = 0x0044DA1C;
    public const int BattleMagicBankIndex = 4;

    public const string StageSfxFile = "STG/STGSE.BIN";
    public const uint StageSfxTableAddress = 0x002D29F8;
    public const int StageSfxBankCount = 126;

    public const string BattleSfxFile = "BTL/BTLSE.BIN";
    public const uint BattleSfxTableAddress = 0x002D2BF0;
    public const int BattleSfxBankCount = 205;

    public const int SectorBytes = 2048;

    private const int AdpcmFrameBytes = 16;
    private const int SamplesPerFrame = 28;
    private const double MaxSynthesizedSeconds = 6.0;
    private static readonly double[] FilterPos = [0.0, 60.0 / 64.0, 115.0 / 64.0, 98.0 / 64.0, 122.0 / 64.0];
    private static readonly double[] FilterNeg = [0.0, 0.0, -52.0 / 64.0, -55.0 / 64.0, -60.0 / 64.0];

    private readonly byte[] _bd;
    private readonly List<ProgramRange> _programs = [];
    private readonly Dictionary<int, DecodedBdSample> _decodedOffsetCache = [];

    private readonly record struct ProgramRange(byte MinKey, byte MaxKey, Wild3SshdTone[] Tones);
    private readonly record struct DecodedBdSample(short[] Samples, int LoopStartSample, bool Loops);

    /// <summary>All PS2 SPU2 ADPCM clips indexed sequentially in the waveform bank.</summary>
    public IReadOnlyList<Wild3SfxClip> Clips { get; }

    /// <summary>Whether a valid PS2 <c>SShd</c> header was parsed for this sound bank.</summary>
    public bool HasSshd { get; }

    /// <summary>All sequenced sound effect tracks decoded from the <c>SShd</c> header (empty when no header is attached).</summary>
    public IReadOnlyList<Wild3SshdTrack> Tracks { get; }

    /// <summary>Total number of tone descriptors decoded across all <c>SShd</c> programs.</summary>
    public int ToneCount { get; }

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
        int sshdLen = Math.Max(0, (blockLen - bdLen) - 0x0C);
        (HasSshd, Tracks, ToneCount) = ParseSshd(sysBin.AsSpan(blockOff + 0x0C, sshdLen), _programs);
    }

    private Wild3SfxBank(byte[] rawBd, ReadOnlySpan<byte> sshd)
    {
        _bd = rawBd;
        Clips = ScanClips(_bd);
        (HasSshd, Tracks, ToneCount) = sshd.IsEmpty ? (false, Array.Empty<Wild3SshdTrack>(), 0) : ParseSshd(sshd, _programs);
    }

    /// <summary>Creates a sound bank directly from a raw PS2 SPU2 ADPCM waveform bank (<c>BD</c>).</summary>
    public static Wild3SfxBank FromRawBd(byte[] rawBd) => new(rawBd, ReadOnlySpan<byte>.Empty);

    /// <summary>Creates a sound bank pairing a retail PS2 <c>SShd</c> header with its raw <c>BD</c> waveform bank.</summary>
    public static Wild3SfxBank FromHeaderAndBd(ReadOnlySpan<byte> sshd, byte[] rawBd) => new(rawBd, sshd);

    /// <summary>Reads one raw <c>BD</c> sound bank from a sector-indexed archive (<c>STG/STGSE.BIN</c> or <c>BTL/BTLSE.BIN</c>).</summary>
    public static Wild3SfxBank? ReadArchiveBank(
        byte[] executable,
        uint tableAddress,
        int bankCount,
        Stream archiveStream,
        long archiveLength,
        int bankIndex) =>
        ReadArchiveBankWithHeader(executable, tableAddress, bankCount, archiveStream, archiveLength, bankIndex, ReadOnlySpan<byte>.Empty);

    /// <summary>
    /// Reads one <c>BD</c> sound bank from a sector-indexed archive and pairs it with an <c>SShd</c> header slice
    /// (from <c>STG/STGEVTD.BIN</c>, <c>SCUS_972.03</c>, or <c>BTL/BTLODT.BIN</c>).
    /// </summary>
    public static Wild3SfxBank? ReadArchiveBankWithHeader(
        byte[] executable,
        uint tableAddress,
        int bankCount,
        Stream archiveStream,
        long archiveLength,
        int bankIndex,
        ReadOnlySpan<byte> sshd)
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
        byte[] raw = read == bd.Length ? bd : bd[..read];
        return new Wild3SfxBank(raw, sshd);
    }

    /// <summary>
    /// Reads one <c>BD</c> sound bank from <c>STG/STGSE.BIN</c> or <c>BTL/BTLSE.BIN</c> and pairs it with a built-in
    /// <c>SShd</c> header resident in <c>SCUS_972.03</c> (e.g. <see cref="FieldSharedSshdAddress"/>,
    /// <see cref="BattleCoreSshdAddress"/>, or <see cref="BattleMagicSshdAddress"/>).
    /// </summary>
    public static Wild3SfxBank? ReadArchiveBankWithExecutableHeader(
        byte[] executable,
        uint tableAddress,
        int bankCount,
        Stream archiveStream,
        long archiveLength,
        int bankIndex,
        uint sshdAddress)
    {
        int sshdOff = (int)(sshdAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        ReadOnlySpan<byte> sshd = sshdOff >= 0 && sshdOff + 0x100 <= executable.Length
            ? executable.AsSpan(sshdOff, Math.Min(0x4000, executable.Length - sshdOff))
            : ReadOnlySpan<byte>.Empty;
        return ReadArchiveBankWithHeader(executable, tableAddress, bankCount, archiveStream, archiveLength, bankIndex, sshd);
    }

    /// <summary>Looks up the <c>SShd</c> tone descriptor for (<paramref name="program"/>, <paramref name="key"/>).</summary>
    public bool TryGetTone(int program, int key, out Wild3SshdTone tone)
    {
        if (program >= 0 && program < _programs.Count)
        {
            ProgramRange range = _programs[program];
            int idx = key - range.MinKey;
            if (idx >= 0 && idx < range.Tones.Length)
            {
                tone = range.Tones[idx];
                return true;
            }
        }
        tone = default;
        return false;
    }

    /// <summary>Counts how many parsed <c>SShd</c> tones point to a valid clip start offset inside this bank's <c>BD</c>.</summary>
    public int CountValidBdToneOffsets()
    {
        if (!HasSshd || ToneCount == 0) return 0;
        var clipOffsets = new HashSet<int>(Clips.Count);
        foreach (Wild3SfxClip c in Clips) clipOffsets.Add(c.Offset);
        int valid = 0;
        foreach (ProgramRange range in _programs)
        {
            foreach (Wild3SshdTone tone in range.Tones)
                if (clipOffsets.Contains(tone.BdOffset) || (tone.BdOffset >= 0 && tone.BdOffset + AdpcmFrameBytes <= _bd.Length))
                    valid++;
        }
        return valid;
    }

    /// <summary>
    /// Synthesizes one retail <c>SShd</c> track (<paramref name="trackIndex"/>) into mono 16-bit PCM at
    /// <paramref name="outputSampleRate"/> Hz using exact PS2 SPU2 semitone pitch shifting, velocity/tone gain,
    /// and polyphonic voice mixing. Falls back to raw clip decoding if no <c>SShd</c> header is present.
    /// </summary>
    public byte[] DecodeTrackPcm16(int trackIndex, int outputSampleRate = DefaultSampleRate)
    {
        if (!HasSshd)
            return Clips.Count > 0 ? DecodeClipPcm16(Math.Abs(trackIndex) % Clips.Count) : [];
        if (trackIndex < 0 || trackIndex >= Tracks.Count)
            return [];

        Wild3SshdTrack track = Tracks[trackIndex];
        if (track.Events.Count == 0) return [];

        int maxOutSamples = (int)(MaxSynthesizedSeconds * outputSampleRate);
        var voices = new List<(DecodedBdSample Sample, int StartSample, int EndSample, int ReleaseSamples, double Step, float Gain)>();
        int requiredLength = 0;

        for (int i = 0; i < track.Events.Count; i++)
        {
            Wild3SshdNoteEvent ev = track.Events[i];
            if (ev.Velocity == 0) continue;
            if (!TryGetTone(ev.Program, ev.Key, out Wild3SshdTone tone)) continue;
            DecodedBdSample sample = DecodeOffsetSamples(tone.BdOffset);
            if (sample.Samples.Length == 0) continue;

            int startSample = (int)Math.Round(ev.Tick * outputSampleRate / TicksPerSecond);
            if (startSample >= maxOutSamples) continue;

            double semitones = (ev.Key - tone.CenterNote) + (tone.FineTune / 128.0);
            double pitchRatio = Math.Pow(2.0, semitones / 12.0);
            double step = Math.Clamp(pitchRatio * (Spu2BaseSampleRate / outputSampleRate), 0.0625, 16.0);

            // Pair with the next Note-Off for the same (Program, Key), if present.
            int offTick = -1;
            for (int j = i + 1; j < track.Events.Count; j++)
            {
                Wild3SshdNoteEvent next = track.Events[j];
                if (next.Program == ev.Program && next.Key == ev.Key && next.Velocity == 0)
                {
                    offTick = next.Tick;
                    break;
                }
            }

            int endSample;
            int releaseSamples;
            if (offTick > ev.Tick)
            {
                int holdSamples = Math.Max(1, (int)Math.Round((offTick - ev.Tick) * outputSampleRate / TicksPerSecond));
                releaseSamples = Math.Max(1, outputSampleRate / 60); // ~16ms clean decay
                endSample = Math.Min(maxOutSamples, startSample + holdSamples + releaseSamples);
            }
            else
            {
                int naturalSamples = (int)Math.Ceiling(sample.Samples.Length / step);
                if (sample.Loops)
                {
                    int cap = (int)(1.2 * outputSampleRate);
                    naturalSamples = Math.Min(naturalSamples, cap);
                    releaseSamples = Math.Max(1, outputSampleRate / 8);
                }
                else
                {
                    releaseSamples = 0;
                }
                endSample = Math.Min(maxOutSamples, startSample + Math.Max(1, naturalSamples));
            }

            float gain = (ev.Velocity / 127.0f) * (tone.Volume / 127.0f);
            if (gain <= 0.001f) continue;

            voices.Add((sample, startSample, endSample, releaseSamples, step, gain));
            if (endSample > requiredLength) requiredLength = endSample;
        }

        if (voices.Count == 0 || requiredLength <= 0) return [];

        var mix = new float[requiredLength];
        foreach (var v in voices)
        {
            short[] src = v.Sample.Samples;
            int srcLen = src.Length;
            int loopStart = Math.Clamp(v.Sample.LoopStartSample, 0, Math.Max(0, srcLen - 1));
            int loopLen = Math.Max(1, srcLen - loopStart);
            int releaseStart = v.ReleaseSamples > 0 ? Math.Max(v.StartSample, v.EndSample - v.ReleaseSamples) : v.EndSample;
            double pos = 0.0;

            for (int dst = v.StartSample; dst < v.EndSample; dst++)
            {
                int idx0 = (int)pos;
                if (idx0 >= srcLen)
                {
                    if (!v.Sample.Loops) break;
                    pos = loopStart + ((pos - loopStart) % loopLen);
                    idx0 = (int)pos;
                }
                int idx1 = idx0 + 1 < srcLen ? idx0 + 1 : (v.Sample.Loops ? loopStart : idx0);
                float frac = (float)(pos - idx0);
                float s = src[idx0] + (src[idx1] - src[idx0]) * frac;

                float env = 1.0f;
                if (v.ReleaseSamples > 0 && dst >= releaseStart)
                    env = Math.Clamp((float)(v.EndSample - dst) / v.ReleaseSamples, 0f, 1f);

                mix[dst] += s * v.Gain * env;
                pos += v.Step;
            }
        }

        byte[] pcm = new byte[requiredLength * 2];
        int outOff = 0;
        for (int i = 0; i < requiredLength; i++)
        {
            int val = (int)Math.Round(mix[i]);
            short clamped = (short)Math.Clamp(val, short.MinValue, short.MaxValue);
            WriteSample(clamped, pcm, ref outOff);
        }
        return pcm;
    }

    private DecodedBdSample DecodeOffsetSamples(int bdOffset)
    {
        if (_decodedOffsetCache.TryGetValue(bdOffset, out DecodedBdSample cached))
            return cached;
        if (bdOffset < 0 || bdOffset + AdpcmFrameBytes > _bd.Length)
            return new DecodedBdSample([], 0, false);

        int endOff = bdOffset;
        int loopStartSample = 0;
        bool loops = false;
        int frameCount = 0;
        for (int off = bdOffset; off + AdpcmFrameBytes <= _bd.Length; off += AdpcmFrameBytes)
        {
            byte flag = _bd[off + 1];
            if ((flag & 4) != 0) loopStartSample = frameCount * SamplesPerFrame;
            frameCount++;
            endOff = off + AdpcmFrameBytes;
            if ((flag & 1) != 0)
            {
                loops = (flag & 2) != 0;
                break;
            }
        }

        if (frameCount == 0) return new DecodedBdSample([], 0, false);

        var samples = new short[frameCount * SamplesPerFrame];
        double s1 = 0, s2 = 0;
        int dst = 0;
        for (int f = 0; f < frameCount; f++)
        {
            ReadOnlySpan<byte> frame = _bd.AsSpan(bdOffset + f * AdpcmFrameBytes, AdpcmFrameBytes);
            int shift = frame[0] & 0x0F;
            int filter = (frame[0] >> 4) & 0x07;
            if (filter > 4) filter = 0;
            double fp = FilterPos[filter], fn = FilterNeg[filter];
            for (int i = 0; i < 14; i++)
            {
                byte b = frame[2 + i];
                samples[dst++] = DecodeNibble(b & 0x0F, shift, fp, fn, ref s1, ref s2);
                samples[dst++] = DecodeNibble(b >> 4, shift, fp, fn, ref s1, ref s2);
            }
        }

        var decoded = new DecodedBdSample(samples, loopStartSample, loops);
        _decodedOffsetCache[bdOffset] = decoded;
        return decoded;
    }

    private static (bool HasSshd, IReadOnlyList<Wild3SshdTrack> Tracks, int ToneCount) ParseSshd(
        ReadOnlySpan<byte> sshd,
        List<ProgramRange> programs)
    {
        if (sshd.Length < 0x104
            || sshd[0] != (byte)'S' || sshd[1] != (byte)'S' || sshd[2] != (byte)'h' || sshd[3] != (byte)'d')
            return (false, Array.Empty<Wild3SshdTrack>(), 0);

        uint entrySize = BinaryPrimitives.ReadUInt32LittleEndian(sshd.Slice(8, 4));
        uint offProg = BinaryPrimitives.ReadUInt32LittleEndian(sshd.Slice(0x14, 4));
        if (entrySize != 0x80)
            return (false, Array.Empty<Wild3SshdTrack>(), 0);

        // Parse program/tone descriptors at offProg + 0x304 (48 x 16-byte channel headers + 4-byte lead-in).
        int totalTones = 0;
        int pbase = (int)offProg + 0x304;
        if (pbase >= 0 && pbase + 4 <= sshd.Length)
        {
            int maxProg = BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(pbase, 2));
            if (maxProg <= 16)
            {
                for (int pi = 0; pi <= maxProg; pi++)
                {
                    int offEntry = pbase + 2 + pi * 2;
                    if (offEntry + 2 > sshd.Length) break;
                    int po = pbase + BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(offEntry, 2));
                    if (po + 8 > sshd.Length) { programs.Add(new ProgramRange(0, 0, [])); continue; }
                    byte minKey = sshd[po + 6];
                    byte maxKey = sshd[po + 7];
                    if (maxKey < minKey) { programs.Add(new ProgramRange(minKey, maxKey, [])); continue; }
                    int count = maxKey - minKey + 1;
                    var tones = new Wild3SshdTone[count];
                    int parsed = 0;
                    for (int ki = 0; ki < count; ki++)
                    {
                        int toff = po + 8 + ki * 16;
                        if (toff + 16 > sshd.Length) break;
                        tones[ki] = new Wild3SshdTone(
                            CenterNote: sshd[toff + 2],
                            FineTune: (sbyte)sshd[toff + 3],
                            BdOffset: BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(toff + 4, 2)) * 8,
                            Adsr1: BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(toff + 6, 2)),
                            Adsr2: BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(toff + 8, 2)),
                            Volume: sshd[toff + 11],
                            Pan: sshd[toff + 12],
                            Flags: sshd[toff + 15]);
                        parsed++;
                    }
                    totalTones += parsed;
                    programs.Add(new ProgramRange(minKey, maxKey, parsed == count ? tones : tones[..parsed]));
                }
            }
        }

        // Parse track offset table at 0xF6: u16 w0, u16 w1, u16 maxTrackIndex, u16 offsets[maxTrackIndex + 1].
        // The final track runs up to offProg (matching single-track monster/effect SShd banks where maxTrackIndex == 0).
        int trackCount = BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(0xFA, 2)) + 1;
        int seqRegionEnd = offProg > 0xFC && offProg <= (uint)sshd.Length ? (int)offProg : sshd.Length;
        if (0xFC + trackCount * 2 > seqRegionEnd)
            trackCount = Math.Max(0, (seqRegionEnd - 0xFC) / 2);

        var tracks = new List<Wild3SshdTrack>(trackCount);
        for (int ti = 0; ti < trackCount; ti++)
        {
            int start = 0xF6 + BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(0xFC + ti * 2, 2));
            int end = ti + 1 < trackCount
                ? 0xF6 + BinaryPrimitives.ReadUInt16LittleEndian(sshd.Slice(0xFC + (ti + 1) * 2, 2))
                : seqRegionEnd;
            if (start < 0 || end <= start || end > sshd.Length)
            {
                tracks.Add(new Wild3SshdTrack(ti, 0, Array.Empty<Wild3SshdNoteEvent>()));
                continue;
            }

            var events = new List<Wild3SshdNoteEvent>();
            int tick = 0;
            int j = start;
            while (j < end)
            {
                byte op = sshd[j];
                if (op == 0xFF && j + 2 < end && sshd[j + 1] == 0x2F)
                    break;
                if (op == 0xA0 && j + 4 <= end)
                {
                    byte key = sshd[j + 1];
                    byte vel = sshd[j + 2];
                    byte prog = sshd[j + 3];
                    j += 4;
                    events.Add(new Wild3SshdNoteEvent(tick, prog, key, vel));
                    tick += ReadVlq(sshd, ref j, end);
                }
                else if (op == 0xB0 && j + 6 <= end)
                {
                    j += 6;
                    tick += ReadVlq(sshd, ref j, end);
                }
                else
                {
                    break;
                }
            }

            tracks.Add(new Wild3SshdTrack(ti, tick, events));
        }

        return (true, tracks, totalTones);
    }

    private static int ReadVlq(ReadOnlySpan<byte> data, ref int pos, int end)
    {
        int value = 0;
        for (int n = 0; n < 4 && pos < end; n++)
        {
            byte b = data[pos++];
            value = (value << 7) | (b & 0x7F);
            if ((b & 0x80) == 0) break;
        }
        return value;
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
