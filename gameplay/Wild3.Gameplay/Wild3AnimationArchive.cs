// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One paired animation track block (even LZSS <c>213/ANM</c> + odd 432-byte float table) in <c>STG/STGANM.BIN</c> or <c>STG/OUTANM.BIN</c>.</summary>
public readonly record struct Wild3AnimationPair(int PairIndex, int AnimOffset, int AnimLength, int TableOffset, int TableLength);

/// <summary>Decoded header summary of one unpacked <c>213/ANM</c> skeletal animation track.</summary>
public readonly record struct Wild3AnimationTrack(int PairIndex, int UnpackedBytes, int FrameCount, bool HasAnmMagic);

/// <summary>
/// Independent decoder for Wild Arms 3's field and overworld character animation archives
/// (<c>STG/STGANM.BIN</c> with 188 pairs and <c>STG/OUTANM.BIN</c> with 32 pairs, PS2 base <c>0x01D00000</c>).
/// </summary>
public sealed class Wild3AnimationArchive
{
    public const string StageAnimFile = "STG/STGANM.BIN";
    public const string OverworldAnimFile = "STG/OUTANM.BIN";
    public const uint BaseAddress = 0x01D00000;
    /// <summary>Retail track stride per playable Drifter in <c>STG/STGANM.BIN</c> (4 Drifters x 47 slots = 188 pairs).</summary>
    public const int DrifterTrackStride = 47;
    /// <summary>Retail track stride per playable Drifter in <c>STG/OUTANM.BIN</c> (4 Drifters x 8 slots = 32 pairs).</summary>
    public const int OverworldTrackStride = 8;

    /// <summary>All paired animation blocks indexed from the archive's PS2 pointer table.</summary>
    public IReadOnlyList<Wild3AnimationPair> Pairs { get; }

    public Wild3AnimationArchive(ReadOnlySpan<byte> header, long totalLength)
    {
        var offsets = new List<int>();
        for (int i = 0; i + 4 <= header.Length; i += 4)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(i, 4));
            if (ptr < BaseAddress) break;
            long rel = ptr - BaseAddress;
            if (rel >= totalLength) break;
            offsets.Add((int)rel);
        }

        int pairCount = offsets.Count / 2;
        var pairs = new Wild3AnimationPair[pairCount];
        for (int p = 0; p < pairCount; p++)
        {
            int aOff = offsets[p * 2];
            int tOff = offsets[p * 2 + 1];
            int nextOff = (p * 2 + 2 < offsets.Count) ? offsets[p * 2 + 2] : (int)Math.Min(totalLength, int.MaxValue);
            pairs[p] = new Wild3AnimationPair(p, aOff, Math.Max(0, tOff - aOff), tOff, Math.Max(0, nextOff - tOff));
        }
        Pairs = pairs;
    }

    /// <summary>Decompresses animation pair <paramref name="pairIndex"/> and returns its <c>213/ANM</c> track header.</summary>
    public Wild3AnimationTrack? DecodeTrack(Stream stream, int pairIndex)
    {
        if (pairIndex < 0 || pairIndex >= Pairs.Count) return null;
        Wild3AnimationPair pair = Pairs[pairIndex];
        if (pair.AnimLength < 8) return null;

        byte[] packed = new byte[pair.AnimLength];
        stream.Seek(pair.AnimOffset, SeekOrigin.Begin);
        int read = 0;
        while (read < packed.Length)
        {
            int n = stream.Read(packed, read, packed.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 8) return null;

        var block = new Wild3PackedBlock(read == packed.Length ? packed : packed[..read]);
        if (!block.TryExpand(out byte[] unpacked, out _)) return null;
        bool hasAnm = unpacked.Length >= 16
            && unpacked[0] == (byte)'2' && unpacked[1] == (byte)'1' && unpacked[2] == (byte)'3'
            && unpacked[9] == (byte)'A' && unpacked[10] == (byte)'N' && unpacked[11] == (byte)'M';
        int frameCount = unpacked.Length >= 8 ? BinaryPrimitives.ReadUInt16LittleEndian(unpacked.AsSpan(6, 2)) : 0;
        return new Wild3AnimationTrack(pairIndex, unpacked.Length, frameCount, hasAnm);
    }

    /// <summary>
    /// Reads the raw packed <c>213/ANM</c> payload and frame count for <paramref name="pairIndex"/> from an in-memory
    /// archive buffer, returning <c>false</c> for unused 16-byte sentinel slots (<c>46</c>, <c>89..93</c>, <c>137..140</c>).
    /// </summary>
    public bool TryReadPackedTrack(ReadOnlySpan<byte> archiveBytes, int pairIndex, out byte[] packedAnim, out int frameCount)
    {
        packedAnim = [];
        frameCount = 0;
        if (pairIndex < 0 || pairIndex >= Pairs.Count) return false;
        Wild3AnimationPair pair = Pairs[pairIndex];
        if (pair.AnimLength < 24 || pair.AnimOffset < 0 || pair.AnimOffset + pair.AnimLength > archiveBytes.Length) return false;
        byte[] raw = archiveBytes.Slice(pair.AnimOffset, pair.AnimLength).ToArray();
        var block = new Wild3PackedBlock(raw);
        if (!block.TryExpand(out byte[] unpacked, out _)) return false;
        if (unpacked.Length < 16 || unpacked[0] != (byte)'2' || unpacked[1] != (byte)'1' || unpacked[2] != (byte)'3')
            return false;
        frameCount = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(unpacked.AsSpan(6, 2)));
        packedAnim = raw;
        return true;
    }
}
