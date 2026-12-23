// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>One music track entry in <c>BGM/WA3BGM.DAT</c>, read from the sector table at <c>0x002D2800</c> in <c>SCUS_972.03</c>.</summary>
/// <param name="Index">Zero-based track index (0..125).</param>
/// <param name="SectorOffset">Start sector (2048-byte sectors) inside <c>BGM/WA3BGM.DAT</c>.</param>
/// <param name="SectorCount">Length in 2048-byte sectors.</param>
public readonly record struct Wild3BgmTrack(int Index, uint SectorOffset, uint SectorCount)
{
    /// <summary>Start byte offset in <c>BGM/WA3BGM.DAT</c>.</summary>
    public long ByteOffset => (long)SectorOffset * Wild3BgmArchive.SectorBytes;

    /// <summary>Length in bytes.</summary>
    public long ByteLength => (long)SectorCount * Wild3BgmArchive.SectorBytes;
}

/// <summary>One entry of the retail EX File Music Box (<c>SCUS_972.03 0x002F10D0</c> track ID + <c>0x002E6894</c> label).</summary>
/// <param name="Index">Zero-based Music Box order (0..59).</param>
/// <param name="TrackId">Track index inside <c>BGM/WA3BGM.DAT</c> (0..125).</param>
/// <param name="RetailLabel">ASCII-normalized label decoded from <c>SCUS_972.03</c> (e.g. <c>TITLE</c>, <c>FIELD_01</c>, <c>BATTLE_01</c>).</param>
public readonly record struct Wild3MusicBoxEntry(int Index, int TrackId, string RetailLabel);

/// <summary>Decoded stereo 16-bit PCM track with detected SPU-ADPCM loop sample bounds.</summary>
public readonly record struct Wild3BgmDecoded(byte[] Pcm16Stereo, int LoopStartSample, int LoopEndSample, int SampleRate);

/// <summary>
/// Wild Arms 3's streaming music archive (<c>BGM/WA3BGM.DAT</c>): 126 stereo PS2 SPU2 ADPCM tracks indexed 1-to-1 by
/// the sector table at <c>0x002D2800</c> in <c>SCUS_972.03</c>, interleaved in 2048-byte (<c>0x800</c>) blocks per channel,
/// together with the 60-entry retail EX File Music Box table (<c>0x002F10D0</c> / <c>0x002E6894</c>).
/// </summary>
public sealed class Wild3BgmArchive
{
    /// <summary>Relative path of the music archive inside the disc installation.</summary>
    public const string File = "BGM/WA3BGM.DAT";

    /// <summary>Virtual address of the 126-entry sector table in <c>SCUS_972.03</c>.</summary>
    public const uint SectorTableAddress = 0x002D2800;

    /// <summary>Virtual address of the 60-entry <c>int16</c> Music Box track list (<c>-1</c>-terminated) in <c>SCUS_972.03</c>.</summary>
    public const uint MusicBoxTableAddress = 0x002F10D0;

    /// <summary>Virtual address of the 60-entry <c>uint32</c> Shift-JIS label pointer table for the Music Box in <c>SCUS_972.03</c>.</summary>
    public const uint MusicBoxTitleTableAddress = 0x002E6894;

    /// <summary>Base game flag set by <c>PlayBgm</c> (<c>SCUS_972.03 0x001A0600</c>/<c>0x001A0664</c>): <c>Flag[3968 + trackId] = 1</c>.</summary>
    public const int MusicBoxUnlockFlagBase = 3968;

    /// <summary>Number of tracks in <c>BGM/WA3BGM.DAT</c>.</summary>
    public const int TrackCount = 126;

    /// <summary>Retail Title Screen BGM (<c>0x002F10D0[0]</c>, <c>TITLE</c>, 74.9s).</summary>
    public const int TitleTrack = 7;

    /// <summary>Retail Filgaia Overworld on-foot BGM (<c>SCUS_972.03 0x00139F9C</c>/<c>0x0013A740</c>, <c>FIELD_01</c>).</summary>
    public const int OverworldFootTrack = 9;

    /// <summary>Retail Filgaia Overworld horseback BGM (<c>SCUS_972.03 0x0013A7D0..0x0013B4E0</c> keeps <c>FIELD_01</c> Track 9).</summary>
    public const int OverworldHorseTrack = 9;

    /// <summary>Retail Filgaia Overworld Sandcraft BGM (<c>SCUS_972.03 0x0013A220</c>, <c>FIELD_02</c>).</summary>
    public const int OverworldSandcraftTrack = 58;

    /// <summary>Retail Filgaia Overworld Lombardia flight BGM (<c>SCUS_972.03 0x001397C4</c>, <c>FIELD_03</c>).</summary>
    public const int OverworldLombardiaTrack = 10;

    /// <summary>Retail default normal battle BGM (<c>SCUS_972.03 0x0016582C</c>, <c>BATTLE_01</c>).</summary>
    public const int NormalBattleTrack = 85;

    /// <summary>Retail ambush / pinched battle BGM (<c>SCUS_972.03 0x00165838</c>, <c>BATTLE_02</c>).</summary>
    public const int AmbushBattleTrack = 84;

    /// <summary>Retail boss &amp; Gunner's Heaven battle BGM (<c>SCUS_972.03 0x001657C8</c>/<c>0x00165814</c>, <c>BATTLE_03</c>).</summary>
    public const int BossBattleTrack = 83;

    /// <summary>Retail Lombardia aerial battle BGM (<c>SCUS_972.03 0x001657A0..0x001657B4</c>, <c>BattleFlags &amp; 0x10</c>, <c>BATTLE_07</c>).</summary>
    public const int LombardiaBattleTrack = 75;

    /// <summary>Retail special/scripted battle BGM (<c>0x002F10D0[30]</c>, <c>BATTLE_08</c>; played via <c>V[111]</c>).</summary>
    public const int SandcraftBattleTrack = 76;

    /// <summary>Retail battle victory fanfare BGM (<c>SCUS_972.03 0x0023465C</c>/<c>0x00234E24</c>, <c>BATTLE_10</c>).</summary>
    public const int VictoryTrack = 28;

    /// <summary>Retail party-defeat / Game Over BGM (<c>SCUS_972.03 0x0018A08C</c>, <c>BATTLE_11</c>).</summary>
    public const int DefeatTrack = 29;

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

    /// <summary>All 60 retail EX File Music Box entries decoded from <c>SCUS_972.03 0x002F10D0</c> / <c>0x002E6894</c>.</summary>
    public IReadOnlyList<Wild3MusicBoxEntry> MusicBoxEntries { get; }

    private readonly Dictionary<int, string> _musicBoxLabels = [];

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
        MusicBoxEntries = ReadMusicBoxEntries(executable, _musicBoxLabels);
    }

    /// <summary>Returns the retail EX File Music Box label (e.g. <c>TITLE</c>, <c>FIELD_01</c>, <c>BATTLE_01</c>) for <paramref name="trackIndex"/>, or null if not listed.</summary>
    public string? MusicBoxLabel(int trackIndex) =>
        _musicBoxLabels.TryGetValue(trackIndex, out string? label) ? label : null;

    /// <summary>
    /// Resolves the retail multi-form Final Boss (Beatrice) battle phase BGM (<c>SCUS_972.03 0x0029B780..0x0029B83C</c>),
    /// or <c>-1</c> if <paramref name="formId"/> does not trigger a phase music change.
    /// </summary>
    public static int BeatricePhaseTrack(int formId) => formId switch
    {
        120 => 69,
        122 => 70,
        124 => 71,
        126 => 72,
        128 => 67,
        _ => -1,
    };

    private static IReadOnlyList<Wild3MusicBoxEntry> ReadMusicBoxEntries(byte[] executable, Dictionary<int, string> labels)
    {
        int idBase = (int)(MusicBoxTableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        int ptrBase = (int)(MusicBoxTitleTableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        if (idBase < 0 || ptrBase < 0 || idBase + 2 > executable.Length) return [];

        var list = new List<Wild3MusicBoxEntry>(64);
        for (int i = 0; i < 128; i++)
        {
            int idOff = idBase + i * 2;
            if (idOff + 2 > executable.Length) break;
            short trackId = BinaryPrimitives.ReadInt16LittleEndian(executable.AsSpan(idOff, 2));
            if (trackId < 0) break;

            string label = $"TRACK_{trackId:D3}";
            int ptrOff = ptrBase + i * 4;
            if (ptrOff + 4 <= executable.Length)
            {
                uint strVa = BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(ptrOff, 4));
                if (strVa >= Wild3Executable.LoadAddress)
                {
                    int strOff = (int)(strVa - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
                    if (strOff >= 0 && strOff < executable.Length)
                    {
                        string decoded = DecodeRetailSjisLabel(executable, strOff);
                        if (decoded.Length > 0) label = decoded;
                    }
                }
            }
            list.Add(new Wild3MusicBoxEntry(i, trackId, label));
            labels.TryAdd(trackId, label);
        }
        return list;
    }

    private static string DecodeRetailSjisLabel(byte[] data, int offset)
    {
        var sb = new StringBuilder(24);
        int i = offset;
        while (i < data.Length && data[i] != 0 && sb.Length < 64)
        {
            byte b0 = data[i++];
            if (b0 < 0x80)
            {
                sb.Append((char)b0);
                continue;
            }
            if (i >= data.Length) break;
            byte b1 = data[i++];
            if (b0 == 0x82 && b1 >= 0x4F && b1 <= 0x58)
                sb.Append((char)('0' + (b1 - 0x4F)));
            else if (b0 == 0x82 && b1 >= 0x60 && b1 <= 0x79)
                sb.Append((char)('A' + (b1 - 0x60)));
            else if (b0 == 0x82 && b1 >= 0x81 && b1 <= 0x9A)
                sb.Append((char)('a' + (b1 - 0x81)));
            else if (b0 == 0x81 && b1 == 0x51)
                sb.Append('_');
            else if (b0 == 0x81 && b1 == 0x40)
                sb.Append(' ');
            else if (b0 == 0x81 && b1 == 0x5B)
                sb.Append('-');
        }
        return sb.ToString().Trim();
    }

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

    /// <summary>
    /// Decodes up to <paramref name="maxSeconds"/> of track <paramref name="trackIndex"/> from
    /// <paramref name="bgmStream"/> into 16-bit signed interleaved stereo PCM bytes.
    /// </summary>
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
