// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One retail 8896-byte (4 × 0x8B0 multi-form) battle profile from <c>BTL/BTLANM.BIN</c> Slice 0 slots <c>30..33</c>.</summary>
public readonly record struct Wild3BattleDifficultyProfile(
    int TierIndex,
    ushort BaseHp,
    ushort WeightA,
    ushort WeightB,
    int FormCount);

/// <summary>One 20-byte row of the retail 100-level combat stat scaling table in <c>BTL/BTLANM.BIN</c> Slice 0 slot <c>191</c>.</summary>
public readonly record struct Wild3LevelScalingRow(
    ushort Hp,
    ushort Atp,
    ushort Dfp,
    ushort Mgr,
    ushort Rfx,
    ushort Pry,
    ushort Aim,
    ushort Eva,
    ushort ParamA,
    ushort ParamB);

/// <summary>One 8bpp LZSS-packed texture triplet indexed inside <c>BTL/BTLDMED.BIN</c> or <c>BTL/BTLANM.BIN</c>.</summary>
public readonly record struct Wild3BattleTextureEntry(
    int HeaderSlot,
    int ClutOffset,
    int PixelOffset,
    int PixelPackedLength,
    int Width,
    int Height);

/// <summary>
/// Independent decoder for Wild Arms 3's PS2 <c>0x01D00000</c> pointer-table battle texture archives
/// (<c>BTL/BTLDMED.BIN</c> Guardian/Medium sheets and <c>BTL/BTLANM.BIN</c> battle VFX sheets).
/// Each texture is stored as a 16-byte dimension/bpp header, a 1024-byte 256-color PS2 RGBA CLUT,
/// and an LZSS-packed (<see cref="Wild3PackedBlock"/>) 8bpp pixel index buffer.
/// </summary>
public sealed class Wild3BattleEffectArchive
{
    public const string GuardianFile = "BTL/BTLDMED.BIN";
    public const string BattleEffectFile = "BTL/BTLANM.BIN";
    public const uint BaseAddress = 0x01D00000;

    private readonly int[] _offsets;
    private readonly long _totalLength;

    /// <summary>Total pointer-table entries found in the archive header.</summary>
    public int EntryCount { get; }

    /// <summary>All valid 8bpp LZSS-packed texture triplets discovered in the archive.</summary>
    public IReadOnlyList<Wild3BattleTextureEntry> Textures { get; }

    /// <summary>Retail <c>BTL/BTLANM.BIN</c> Slice 0 slots holding the 6 shared battle VFX billboard sprite animation banks (<c>0x0017BA30</c>).</summary>
    public static readonly int[] BattleSpriteAnimBankSlots = [197, 198, 199, 200, 201, 204];

    /// <summary>Retail <c>BTL/BTLANM.BIN</c> Slice 0 16-frame 256×256 8bpp fireball/explosion palette (202) and LZSS pixel sheet (203).</summary>
    public const int BattleFireballPaletteSlot = 202;
    public const int BattleFireballPixelSlot = 203;
    public const int BattleFireballSpriteBankSlot = 204;

    /// <summary>
    /// Retail <c>BTL/BTLANM.BIN</c> Slice 0 256×256 4bpp battle VFX sheets paired 1-to-1 with sprite banks <c>[198..201]</c>:
    /// <c>6</c>=Guard Shield/Muzzle Flash/Tracers (<c>[198]</c>), <c>9</c>=Colored Overhead Status Icons (<c>[199]</c>),
    /// <c>15</c>=16-frame Gunsmoke (<c>[200]</c>), <c>27</c>=8-frame Blazing Fire Pillar (<c>[201]</c>).
    /// </summary>
    public const int BattleGuardMuzzleSlot = 6;
    public const int BattleStatusIconsSlot = 9;
    public const int BattleGunsmokeSlot = 15;
    public const int BattleFirePillarSlot = 27;
    public const int BattleGuardMuzzleBankSlot = 198;
    public const int BattleStatusIconsBankSlot = 199;
    public const int BattleGunsmokeBankSlot = 200;
    public const int BattleFirePillarBankSlot = 201;
    public const int BattleGlowLightSlot = 3;
    public const int BattleSkyIceSlot = 12;
    public const int BattleDifficultyProfileStartSlot = 30;
    public const int BattleDifficultyProfileCount = 4;
    public const int BattleLevelScalingSlot = 191;

    public Wild3BattleEffectArchive(Stream stream)
    {
        long totalLength = stream.Length;
        _totalLength = totalLength;
        byte[] header = new byte[(int)Math.Min(4096, totalLength)];
        stream.Seek(0, SeekOrigin.Begin);
        int headerRead = ReadExact(stream, header);

        var offsets = new List<int>();
        for (int i = 0; i + 4 <= headerRead; i += 4)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(i, 4));
            if (ptr < BaseAddress) break;
            long rel = ptr - BaseAddress;
            if (rel >= totalLength) break;
            offsets.Add((int)rel);
        }

        _offsets = offsets.ToArray();
        EntryCount = _offsets.Length;
        var textures = new List<Wild3BattleTextureEntry>();
        byte[] dimBuf = new byte[16];
        for (int i = 0; i + 2 < offsets.Count; i++)
        {
            int len0 = offsets[i + 1] - offsets[i];
            int len1 = offsets[i + 2] - offsets[i + 1];
            int len2 = (i + 3 < offsets.Count ? offsets[i + 3] : (int)Math.Min(totalLength, int.MaxValue)) - offsets[i + 2];
            if (len0 != 16 || len1 != 1024 || len2 < 8) continue;

            stream.Seek(offsets[i], SeekOrigin.Begin);
            if (ReadExact(stream, dimBuf) < 16) continue;
            uint wRaw = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(0, 4));
            uint hRaw = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(4, 4));
            uint bpp = BinaryPrimitives.ReadUInt32LittleEndian(dimBuf.AsSpan(12, 4));
            int width = (int)(wRaw > 1024 ? wRaw >> 16 : wRaw);
            int height = (int)(hRaw > 1024 ? hRaw >> 16 : hRaw);
            if (bpp != 8 || width is < 16 or > 512 || height is < 16 or > 512) continue;
            textures.Add(new Wild3BattleTextureEntry(i, offsets[i + 1], offsets[i + 2], len2, width, height));
        }
        Textures = textures;
    }

    /// <summary>
    /// Retail <c>BTL/BTLANM.BIN</c> header slots for the 4 Drifters' individual 128×128 8bpp steed coats
    /// (<c>SCUS_972.03 0x00166B98..0x00166D3C</c>: 0=Virginia snow-white, 18=Jet chestnut, 21=Clive dark bay w/ blaze, 24=Gallows blue-black).
    /// </summary>
    public static readonly int[] DrifterHorseHeaderSlots = [0, 18, 21, 24];

    /// <summary>Decodes the retail 128×128 8bpp steed texture for Drifter <paramref name="drifterIndex"/> (0..3) from <c>BTL/BTLANM.BIN</c>.</summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeDrifterHorseTexture(Stream stream, int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex >= DrifterHorseHeaderSlots.Length) return null;
        int wantSlot = DrifterHorseHeaderSlots[drifterIndex];
        for (int i = 0; i < Textures.Count; i++)
        {
            if (Textures[i].HeaderSlot == wantSlot)
                return DecodeTexture(stream, i);
        }
        return null;
    }

    /// <summary>Reads the raw bytes of pointer-table slot <paramref name="slot"/> from <paramref name="stream"/>.</summary>
    public byte[]? ReadSlotBytes(Stream stream, int slot)
    {
        if (slot < 0 || slot >= _offsets.Length) return null;
        int start = _offsets[slot];
        int end = slot + 1 < _offsets.Length ? _offsets[slot + 1] : (int)Math.Min(_totalLength, int.MaxValue);
        int len = end - start;
        if (len <= 0) return null;
        byte[] buf = new byte[len];
        stream.Seek(start, SeekOrigin.Begin);
        int read = ReadExact(stream, buf);
        return read == len ? buf : buf[..read];
    }

    /// <summary>
    /// Decodes one of the 4 retail 64×64 8bpp 3D Battle Treasure Chest textures (<paramref name="partIndex"/> in <c>0..3</c>:
    /// 0=side wood, 1=lid wood, 2=front gold clasp, 3=framed panel) from <c>BTL/BTLANM.BIN</c> Slice 0 slots <c>[178..185]</c>
    /// (<c>SCUS_972.03 0x001673D4..0x001674A8</c>).
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeBattleChestTexture(Stream stream, int partIndex)
    {
        if (partIndex < 0 || partIndex > 3) return null;
        return DecodePaletteAndPackedSheet(stream, 178 + partIndex * 2, 179 + partIndex * 2, 64, 64);
    }

    /// <summary>
    /// Decodes the retail 256×256 16-frame 4×4 fireball/explosion 8bpp sprite sheet from <c>BTL/BTLANM.BIN</c> Slice 0
    /// slots <c>202</c> (CLUT) and <c>203</c> (LZSS pixels), paired with billboard sprite bank slot <c>204</c>.
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeBattleFireballSheet(Stream stream) =>
        DecodePaletteAndPackedSheet(stream, BattleFireballPaletteSlot, BattleFireballPixelSlot, 256, 256);

    /// <summary>
    /// Decodes one shared retail battle VFX billboard sprite animation bank from <c>BTL/BTLANM.BIN</c> Slice 0
    /// (<see cref="BattleSpriteAnimBankSlots"/>: <c>197, 198, 199, 200, 201, 204</c>).
    /// </summary>
    public Wild3SpriteAnimBank? DecodeBattleSpriteAnimBank(Stream stream, int slot) =>
        ReadSlotBytes(stream, slot) is { Length: >= 16 } raw ? Wild3SpriteAnimBank.Parse(raw) : null;

    /// <summary>
    /// Decodes a 256×256 4bpp battle VFX sheet (<see cref="BattleGuardMuzzleSlot"/>=6, <see cref="BattleStatusIconsSlot"/>=9,
    /// <see cref="BattleGunsmokeSlot"/>=15, <see cref="BattleFirePillarSlot"/>=27) from <c>BTL/BTLANM.BIN</c> Slice 0
    /// using CSM1-unswizzled 16-color <paramref name="subPalette"/> (<c>0..15</c>).
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? Decode4BppBattleSheet(Stream stream, int headerSlot, int subPalette = 0)
    {
        byte[]? palette = ReadSlotBytes(stream, headerSlot + 1);
        byte[]? packed = ReadSlotBytes(stream, headerSlot + 2);
        if (palette is null || palette.Length < 1024 || packed is null || packed.Length < 8) return null;
        byte[] nibbles = new Wild3PackedBlock(packed).Expand();
        const int width = 256, height = 256;
        if (nibbles.Length < width * height / 2) return null;

        int subBase = Math.Clamp(subPalette, 0, 15) * 16;
        Span<byte> subRgba = stackalloc byte[16 * 4];
        for (int c = 0; c < 16; c++)
        {
            int ci = subBase + c;
            int blk = ci & 0x18;
            int phys = blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci;
            int p = phys * 4;
            subRgba[c * 4] = palette[p];
            subRgba[c * 4 + 1] = palette[p + 1];
            subRgba[c * 4 + 2] = palette[p + 2];
            subRgba[c * 4 + 3] = (byte)Math.Min(255, palette[p + 3] * 2);
        }

        byte[] rgba = new byte[width * height * 4];
        int bytesNeeded = width * height / 2;
        for (int i = 0; i < bytesNeeded; i++)
        {
            byte b = nibbles[i];
            int lo = b & 0x0F;
            int hi = b >> 4;
            int d0 = i * 8;
            rgba[d0] = subRgba[lo * 4];
            rgba[d0 + 1] = subRgba[lo * 4 + 1];
            rgba[d0 + 2] = subRgba[lo * 4 + 2];
            rgba[d0 + 3] = subRgba[lo * 4 + 3];
            rgba[d0 + 4] = subRgba[hi * 4];
            rgba[d0 + 5] = subRgba[hi * 4 + 1];
            rgba[d0 + 6] = subRgba[hi * 4 + 2];
            rgba[d0 + 7] = subRgba[hi * 4 + 3];
        }
        return (width, height, rgba);
    }

    /// <summary>
    /// Decodes the composite 256×256 colored 3D overhead Battle Status Icons sheet from <c>BTL/BTLANM.BIN</c> Slice 0
    /// slot <c>9</c> paired with sprite bank <c>[199]</c>, rendering each status icon with its exact retail <c>quad.Flags</c>
    /// 16-color sub-palette (Green <c>?</c> Confusion, Red <c>+</c> Disease, Purple <c>◉</c> Glass/Venom, Blue <c>Z</c> Sleep,
    /// White <c>🌀</c> Amnesia, Yellow <c>⚡</c> Paralysis, Crimson Spiral Poison/Misery, plus <c>●REC</c>/<c>▶PLAY</c>).
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeBattleStatusIconSheet(Stream stream)
    {
        Wild3SpriteAnimBank? bank = DecodeBattleSpriteAnimBank(stream, BattleStatusIconsBankSlot);
        if (bank is null) return Decode4BppBattleSheet(stream, BattleStatusIconsSlot, 0);
        const int width = 256, height = 256;
        byte[] composite = new byte[width * height * 4];
        var cache = new Dictionary<int, byte[]>();
        for (int s = 0; s < bank.Sequences.Count; s++)
        {
            (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> quads) = bank.SampleFrame(s, 0);
            if (!vis || quads.Count == 0) continue;
            Wild3SpriteAnimQuad q = quads[0];
            int subPal = Math.Clamp((int)q.Flags, 0, 15);
            if (!cache.TryGetValue(subPal, out byte[]? layer))
            {
                if (Decode4BppBattleSheet(stream, BattleStatusIconsSlot, subPal) is not { } dec) continue;
                layer = dec.RgbaPixels;
                cache[subPal] = layer;
            }
            int x0 = Math.Clamp((int)q.U0, 0, width);
            int x1 = Math.Clamp((int)q.U1, 0, width);
            int y0 = Math.Clamp((int)q.V0, 0, height);
            int y1 = Math.Clamp((int)q.V1, 0, height);
            for (int y = y0; y < y1; y++)
            {
                int rowBytes = (x1 - x0) * 4;
                if (rowBytes <= 0) continue;
                int off = (y * width + x0) * 4;
                Buffer.BlockCopy(layer, off, composite, off, rowBytes);
            }
        }
        return (width, height, composite);
    }

    /// <summary>Decodes the 4 retail 8896-byte (4 × 0x8B0 multi-form) battle profile blocks in <c>BTL/BTLANM.BIN</c> Slice 0 slots <c>30..33</c>.</summary>
    public IReadOnlyList<Wild3BattleDifficultyProfile> DecodeBattleDifficultyProfiles(Stream stream)
    {
        const int FormStride = 0x8B0;
        var list = new List<Wild3BattleDifficultyProfile>(BattleDifficultyProfileCount);
        for (int t = 0; t < BattleDifficultyProfileCount; t++)
        {
            byte[]? raw = ReadSlotBytes(stream, BattleDifficultyProfileStartSlot + t);
            if (raw is null || raw.Length < FormStride) continue;
            ushort baseHp = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(0, 2));
            ushort weightA = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(24, 2));
            ushort weightB = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(26, 2));
            list.Add(new Wild3BattleDifficultyProfile(t, baseHp, weightA, weightB, raw.Length / FormStride));
        }
        return list;
    }

    /// <summary>Decodes all 100 rows (Levels 1–100, 20 bytes/row) of the retail stat scaling table in <c>BTL/BTLANM.BIN</c> Slice 0 slot <c>191</c>.</summary>
    public IReadOnlyList<Wild3LevelScalingRow> DecodeLevelScalingTable(Stream stream)
    {
        byte[]? raw = ReadSlotBytes(stream, BattleLevelScalingSlot);
        if (raw is null || raw.Length < 20) return [];
        int count = raw.Length / 20;
        var rows = new Wild3LevelScalingRow[count];
        for (int i = 0; i < count; i++)
        {
            int o = i * 20;
            rows[i] = new Wild3LevelScalingRow(
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 2, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 4, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 6, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 8, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 10, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 12, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 14, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 16, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o + 18, 2)));
        }
        return rows;
    }

    /// <summary>Maps a <see cref="Wild3Status"/> ailment flag to its retail <c>BTL/BTLANM.BIN</c> bank <c>[199]</c> icon sequence (<c>0..6</c>).</summary>
    public static int ResolveStatusIconSequence(Wild3Status status) =>
        status.HasFlag(Wild3Status.Confusion) ? 0
        : status.HasFlag(Wild3Status.Disease) ? 1
        : status.HasFlag(Wild3Status.Glass) ? 2
        : status.HasFlag(Wild3Status.Sleep) ? 3
        : status.HasFlag(Wild3Status.Amnesia) ? 4
        : status.HasFlag(Wild3Status.Paralysis) ? 5
        : status.HasFlag(Wild3Status.Poison) || status.HasFlag(Wild3Status.Misery) ? 6
        : 2;

    private (int Width, int Height, byte[] RgbaPixels)? DecodePaletteAndPackedSheet(Stream stream, int palSlot, int pixSlot, int width, int height)
    {
        byte[]? palette = ReadSlotBytes(stream, palSlot);
        byte[]? packed = ReadSlotBytes(stream, pixSlot);
        if (palette is null || palette.Length < 1024 || packed is null || packed.Length < 8) return null;
        byte[] indices = new Wild3PackedBlock(packed).Expand();
        int pixelCount = width * height;
        if (indices.Length < pixelCount) return null;

        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < pixelCount; i++)
        {
            int ci = indices[i];
            int blk = ci & 0x18;
            int p = (blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci) * 4;
            int d = i * 4;
            rgba[d] = palette[p];
            rgba[d + 1] = palette[p + 1];
            rgba[d + 2] = palette[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, palette[p + 3] * 2);
        }
        return (width, height, rgba);
    }

    /// <summary>Decodes 8bpp texture <paramref name="textureIndex"/> into RGBA8 pixels.</summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeTexture(Stream stream, int textureIndex)
    {
        if (textureIndex < 0 || textureIndex >= Textures.Count) return null;
        Wild3BattleTextureEntry entry = Textures[textureIndex];

        byte[] palette = new byte[1024];
        stream.Seek(entry.ClutOffset, SeekOrigin.Begin);
        if (ReadExact(stream, palette) < 1024) return null;

        byte[] packed = new byte[entry.PixelPackedLength];
        stream.Seek(entry.PixelOffset, SeekOrigin.Begin);
        int read = ReadExact(stream, packed);
        if (read < 8) return null;

        byte[] indices = new Wild3PackedBlock(read == packed.Length ? packed : packed[..read]).Expand();
        int pixelCount = entry.Width * entry.Height;
        if (indices.Length < pixelCount) return null;

        byte[] rgba = new byte[pixelCount * 4];
        for (int i = 0; i < pixelCount; i++)
        {
            int ci = indices[i];
            int blk = ci & 0x18;
            int p = (blk == 0x08 ? ci + 8 : blk == 0x10 ? ci - 8 : ci) * 4;
            int d = i * 4;
            rgba[d] = palette[p];
            rgba[d + 1] = palette[p + 1];
            rgba[d + 2] = palette[p + 2];
            rgba[d + 3] = (byte)Math.Min(255, palette[p + 3] * 2);
        }
        return (entry.Width, entry.Height, rgba);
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
}
