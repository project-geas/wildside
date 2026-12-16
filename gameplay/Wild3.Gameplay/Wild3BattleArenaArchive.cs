// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>One battle arena / camera-rail block indexed by <c>STG/BTLKAR.BIN</c>.</summary>
public readonly record struct Wild3BattleArenaEntry(int Slot, int ByteOffset, int ByteLength, bool IsPackedBlock);

/// <summary>One retail 48-byte battle camera shot (Eye, Target, FOV, Roll) decoded from <c>STG/BTLKAR.BIN</c>.</summary>
public readonly record struct Wild3BattleCameraShot(
    float EyeX, float EyeY, float EyeZ,
    float TargetX, float TargetY, float TargetZ,
    float FovDegrees, float Roll);

/// <summary>One battle character/object block indexed by <c>BTL/BTLODT.BIN</c> (base <c>0x01D00000</c>).</summary>
public readonly record struct Wild3BattleObjectEntry(int Index, int ByteOffset, int ByteLength);

/// <summary>
/// Independent decoder for Wild Arms 3's battle arena archive (<c>STG/BTLKAR.BIN</c>, 132-slot header with 124
/// populated entries) and battle actor/object archive (<c>BTL/BTLODT.BIN</c>, PS2 base <c>0x01D00000</c>).
/// </summary>
public sealed class Wild3BattleArenaArchive
{
    public const string ArenaFile = "STG/BTLKAR.BIN";
    public const string BattleObjectFile = "BTL/BTLODT.BIN";
    public const int HeaderSlotCount = 132;
    public const uint BattleObjectBaseAddress = 0x01D00000;
    /// <summary>Virtual address of the 192-entry <c>BTL/BTLODT.BIN</c> sector offset table in <c>SCUS_972.03</c>.</summary>
    public const uint BattleObjectSectorTableAddress = 0x002E95F0;
    /// <summary>Number of sector-indexed battle effect/object entries in <c>BTL/BTLODT.BIN</c>.</summary>
    public const int BattleObjectSectorCount = 192;
    private const int SectorBytes = 2048;

    public IReadOnlyList<Wild3BattleArenaEntry> Arenas { get; }
    public IReadOnlyList<Wild3BattleObjectEntry> BattleObjects { get; }

    /// <summary>Number of paired battle camera choreography + rail sets in <c>STG/BTLKAR.BIN</c>.</summary>
    public int CameraSetCount => Arenas.Count / 2;

    public Wild3BattleArenaArchive(ReadOnlySpan<byte> btlKarHeaderAndData, ReadOnlySpan<byte> btlOdtHeader, long btlOdtLength)
    {
        Arenas = IndexArenas(btlKarHeaderAndData);
        BattleObjects = IndexBattleObjects(btlOdtHeader, btlOdtLength);
    }

    private static IReadOnlyList<Wild3BattleArenaEntry> IndexArenas(ReadOnlySpan<byte> data)
    {
        var raw = new List<(int Slot, int Off)>();
        int slots = Math.Min(HeaderSlotCount, data.Length / 4);
        for (int i = 0; i < slots; i++)
        {
            uint off = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i * 4, 4));
            if (off > 0 && off < (uint)data.Length) raw.Add((i, (int)off));
        }
        var result = new Wild3BattleArenaEntry[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            int start = raw[i].Off;
            int end = i + 1 < raw.Count ? raw[i + 1].Off : data.Length;
            int len = Math.Max(0, end - start);
            bool packed = len >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(start, 4)) is > 0 and < 0x100000
                && (data[start + 4] == 0xFF || data[start + 4] == 0xF9);
            result[i] = new Wild3BattleArenaEntry(raw[i].Slot, start, len, packed);
        }
        return result;
    }

    private static IReadOnlyList<Wild3BattleObjectEntry> IndexBattleObjects(ReadOnlySpan<byte> header, long totalLength)
    {
        var offsets = new List<int>();
        int maxSlots = Math.Min(64, header.Length / 4);
        for (int i = 0; i < maxSlots; i++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(i * 4, 4));
            if (ptr == 0 || ptr < BattleObjectBaseAddress) break;
            long rel = ptr - BattleObjectBaseAddress;
            if (rel >= totalLength) break;
            offsets.Add((int)rel);
        }
        var result = new Wild3BattleObjectEntry[offsets.Count];
        for (int i = 0; i < offsets.Count; i++)
        {
            int start = offsets[i];
            int end = i + 1 < offsets.Count ? offsets[i + 1] : (int)Math.Min(totalLength, int.MaxValue);
            result[i] = new Wild3BattleObjectEntry(i, start, Math.Max(0, end - start));
        }
        return result;
    }

    /// <summary>
    /// Decodes one 256x256 8bpp texture sheet (index 0..3) and its paired 1024-byte PS2 RGBA CLUT from <c>BTL/BTLODT.BIN</c>.
    /// </summary>
    public (int Width, int Height, byte[] RgbaPixels)? DecodeBattleObjectTexture(Stream btlOdtStream, int sheetIndex)
    {
        int clutSlot = 2 + sheetIndex * 3;
        int pixelSlot = 3 + sheetIndex * 3;
        if (sheetIndex < 0 || pixelSlot >= BattleObjects.Count) return null;
        Wild3BattleObjectEntry clut = BattleObjects[clutSlot];
        Wild3BattleObjectEntry pix = BattleObjects[pixelSlot];
        if (clut.ByteLength < 1024 || pix.ByteLength < 65536) return null;

        byte[] palette = new byte[1024];
        btlOdtStream.Seek(clut.ByteOffset, SeekOrigin.Begin);
        if (btlOdtStream.Read(palette, 0, 1024) < 1024) return null;

        byte[] indices = new byte[65536];
        btlOdtStream.Seek(pix.ByteOffset, SeekOrigin.Begin);
        int read = 0;
        while (read < indices.Length)
        {
            int n = btlOdtStream.Read(indices, read, indices.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 65536) return null;

        byte[] rgba = new byte[256 * 256 * 4];
        for (int i = 0; i < 65536; i++)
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
        return (256, 256, rgba);
    }

    /// <summary>
    /// Decodes the retail battle camera rail shots (48-byte IEEE-754 float records: Eye, Target, FOV, Roll)
    /// from odd slot <c>setIndex * 2 + 1</c> of <c>STG/BTLKAR.BIN</c>.
    /// </summary>
    public IReadOnlyList<Wild3BattleCameraShot> DecodeCameraShots(Stream btlKarStream, int setIndex)
    {
        int oddIndex = setIndex * 2 + 1;
        if (setIndex < 0 || oddIndex >= Arenas.Count) return [];
        Wild3BattleArenaEntry entry = Arenas[oddIndex];
        int shotCount = Math.Min(16, entry.ByteLength / 48);
        if (shotCount <= 0) return [];
        int byteCount = shotCount * 48;
        byte[] buf = new byte[byteCount];
        btlKarStream.Seek(entry.ByteOffset, SeekOrigin.Begin);
        int read = 0;
        while (read < byteCount)
        {
            int n = btlKarStream.Read(buf, read, byteCount - read);
            if (n <= 0) break;
            read += n;
        }
        int validCount = read / 48;
        var shots = new List<Wild3BattleCameraShot>(validCount);
        for (int i = 0; i < validCount; i++)
        {
            ReadOnlySpan<byte> rec = buf.AsSpan(i * 48, 48);
            float ex = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(0, 4));
            float ey = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(4, 4));
            float ez = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(8, 4));
            float tx = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(12, 4));
            float ty = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(16, 4));
            float tz = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(20, 4));
            float fov = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(24, 4));
            float roll = BinaryPrimitives.ReadSingleLittleEndian(rec.Slice(28, 4));
            if (!float.IsFinite(ex) || !float.IsFinite(ey) || !float.IsFinite(ez)
                || !float.IsFinite(tx) || !float.IsFinite(ty) || !float.IsFinite(tz)
                || !float.IsFinite(fov) || !float.IsFinite(roll)) continue;
            if (fov is < 10f or > 120f) continue;
            shots.Add(new Wild3BattleCameraShot(ex, ey, ez, tx, ty, tz, fov, roll));
        }
        return shots;
    }

    /// <summary>
    /// Decompresses the LZSS-packed (<see cref="Wild3PackedBlock"/>) battle choreography / camera animation block
    /// from even slot <c>setIndex * 2</c> of <c>STG/BTLKAR.BIN</c>.
    /// </summary>
    public byte[]? DecodeCameraAnimationBlock(Stream btlKarStream, int setIndex)
    {
        int evenIndex = setIndex * 2;
        if (setIndex < 0 || evenIndex >= Arenas.Count) return null;
        Wild3BattleArenaEntry entry = Arenas[evenIndex];
        if (!entry.IsPackedBlock || entry.ByteLength < 8) return null;
        byte[] buf = new byte[entry.ByteLength];
        btlKarStream.Seek(entry.ByteOffset, SeekOrigin.Begin);
        int read = 0;
        while (read < buf.Length)
        {
            int n = btlKarStream.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read >= 8 ? new Wild3PackedBlock(read == buf.Length ? buf : buf[..read]).Expand() : null;
    }

    /// <summary>
    /// Reads the raw sector-aligned entry bytes for <paramref name="odtEntryIndex"/> (<c>0..191</c>) from
    /// <c>BTL/BTLODT.BIN</c> using <see cref="Wild3Executable.BattleObjectSectors"/> (<c>0x002E95F0</c>).
    /// </summary>
    public static byte[]? ReadBattleObjectEntry(
        Wild3Executable executable,
        Stream btlOdtStream,
        long btlOdtLength,
        int odtEntryIndex)
    {
        if (executable.BattleObjectSectors(odtEntryIndex, btlOdtLength) is not { } sec) return null;
        int entryBytes = (sec.End - sec.First) * SectorBytes;
        if (entryBytes < 64) return null;
        byte[] entry = new byte[entryBytes];
        btlOdtStream.Seek((long)sec.First * SectorBytes, SeekOrigin.Begin);
        int read = 0;
        while (read < entry.Length)
        {
            int n = btlOdtStream.Read(entry, read, entry.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read >= 64 ? (read == entry.Length ? entry : entry[..read]) : null;
    }

    /// <summary>
    /// Parses the <c>0x01D00000</c>-based sub-block offset table at the start of a <c>BTL/BTLODT.BIN</c> entry.
    /// </summary>
    public static int[] ParseBattleObjectSubBlocks(ReadOnlySpan<byte> entry)
    {
        if (entry.Length < 16) return [];
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(entry[..4]);
        if ((first & 0xFFFF0000u) != BattleObjectBaseAddress) return [];
        int headerBytes = (int)(first - BattleObjectBaseAddress);
        int maxSlots = Math.Min(256, headerBytes / 4);
        var offsets = new List<int>(maxSlots);
        for (int k = 0; k < maxSlots; k++)
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(k * 4, 4));
            if (ptr < BattleObjectBaseAddress) break;
            int rel = (int)(ptr - BattleObjectBaseAddress);
            if (rel > entry.Length) break;
            offsets.Add(rel);
        }
        return offsets.ToArray();
    }

    /// <summary>
    /// Decodes 8bpp CSM1-unswizzled texture <paramref name="textureIndex"/> (default <c>0</c>, the primary sheet)
    /// directly from <c>BTL/BTLODT.BIN</c> entry <paramref name="odtEntryIndex"/> (<c>0..191</c>). Covers all 570
    /// retail textures across 189/192 battle effect and Guardian Summon packages (including 512×512 Guardian sheets).
    /// </summary>
    public static (int Width, int Height, byte[] RgbaPixels)? DecodeBattleObjectEntryTexture(
        Wild3Executable executable,
        Stream btlOdtStream,
        long btlOdtLength,
        int odtEntryIndex,
        int textureIndex = 0)
    {
        if (textureIndex < 0) return null;
        if (ReadBattleObjectEntry(executable, btlOdtStream, btlOdtLength, odtEntryIndex) is not { } data) return null;
        return DecodeBattleObjectEntryTexture(data, textureIndex);
    }

    /// <summary>Decodes 8bpp CSM1-unswizzled texture <paramref name="textureIndex"/> from an already-read <c>BTL/BTLODT.BIN</c> entry.</summary>
    public static (int Width, int Height, byte[] RgbaPixels)? DecodeBattleObjectEntryTexture(
        ReadOnlySpan<byte> data,
        int textureIndex = 0)
    {
        if (textureIndex < 0) return null;
        int[] offs = ParseBattleObjectSubBlocks(data);
        int found = 0;
        for (int k = 0; k + 2 < offs.Length; k++)
        {
            int o0 = offs[k], o1 = offs[k + 1], o2 = offs[k + 2];
            int o3 = k + 3 < offs.Length ? offs[k + 3] : data.Length;
            if (o1 - o0 != 16 || o2 - o1 != 1024 || o3 <= o2 || o3 > data.Length) continue;
            uint wRaw = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o0, 4));
            uint hRaw = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o0 + 4, 4));
            uint bpp = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o0 + 12, 4));
            int width = (int)(wRaw > 1024 ? wRaw >> 16 : wRaw);
            int height = (int)(hRaw > 1024 ? hRaw >> 16 : hRaw);
            if (bpp != 8 || width is < 16 or > 512 || height is < 16 or > 512) continue;

            if (found != textureIndex) { found++; continue; }

            ReadOnlySpan<byte> palette = data.Slice(o1, 1024);
            ReadOnlySpan<byte> rawPix = data.Slice(o2, o3 - o2);
            int pixelCount = width * height;
            ReadOnlySpan<byte> indices = rawPix;
            if (rawPix.Length < pixelCount)
            {
                if (!new Wild3PackedBlock(rawPix.ToArray()).TryExpand(out byte[] expanded, out _) || expanded.Length < pixelCount)
                    return null;
                indices = expanded;
            }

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
        return null;
    }

    /// <summary>
    /// Decodes a live polyphonic <see cref="Wild3SfxBank"/> for battle effect entry <paramref name="odtEntryIndex"/>
    /// (<c>0..191</c>, indexed by <c>SCUS_972.03 0x002E95F0</c> in <c>BTL/BTLODT.BIN</c>), pairing its <c>SShd</c>
    /// header sub-block with <c>BTL/BTLSE.BIN[btlSeBankIndex]</c> (<c>SCUS_972.03 0x0016C6E8</c>).
    /// </summary>
    public static Wild3SfxBank? LoadBattleEffectSfxBank(
        byte[] executable,
        Stream btlOdtStream,
        long btlOdtLength,
        Stream btlSeStream,
        long btlSeLength,
        int odtEntryIndex,
        int btlSeBankIndex)
    {
        if (odtEntryIndex < 0 || odtEntryIndex >= BattleObjectSectorCount) return null;
        if (btlSeBankIndex < 0 || btlSeBankIndex >= Wild3SfxBank.BattleSfxBankCount) return null;
        int tableOff = (int)(BattleObjectSectorTableAddress - Wild3Executable.LoadAddress + Wild3Executable.SegmentOffset);
        if (tableOff < 0 || tableOff + BattleObjectSectorCount * 4 > executable.Length) return null;

        uint totalSectors = (uint)(btlOdtLength / SectorBytes);
        uint s0 = BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + odtEntryIndex * 4, 4));
        uint s1 = odtEntryIndex + 1 < BattleObjectSectorCount
            ? BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(tableOff + (odtEntryIndex + 1) * 4, 4))
            : totalSectors;
        if (s1 <= s0 || s1 > totalSectors) return null;

        int entryBytes = (int)((s1 - s0) * SectorBytes);
        if (entryBytes < 64) return null;
        byte[] entry = new byte[entryBytes];
        btlOdtStream.Seek((long)s0 * SectorBytes, SeekOrigin.Begin);
        int read = 0;
        while (read < entry.Length)
        {
            int n = btlOdtStream.Read(entry, read, entry.Length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 64) return null;

        // Parse 0x01D00000 sub-block pointer table to find the full SShd sub-block (typically sub[0] at +0x100).
        int firstPtr = (int)(BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(0, 4)) - BattleObjectBaseAddress);
        int ptrCount = firstPtr >= 4 && firstPtr <= 1024 ? Math.Min(64, firstPtr / 4) : 16;
        for (int i = 0; i < ptrCount; i++)
        {
            uint raw0 = BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(i * 4, 4));
            if (raw0 < BattleObjectBaseAddress) break;
            int o0 = (int)(raw0 - BattleObjectBaseAddress);
            int o1 = read;
            for (int j = i + 1; j < ptrCount; j++)
            {
                uint rawNext = BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(j * 4, 4));
                if (rawNext >= BattleObjectBaseAddress)
                {
                    int candidate = (int)(rawNext - BattleObjectBaseAddress);
                    if (candidate > o0 && candidate <= read) { o1 = candidate; break; }
                }
            }
            if (o0 < 0 || o1 <= o0 + 16 || o1 > read) continue;
            if (entry[o0 + 12] == (byte)'S' && entry[o0 + 13] == (byte)'S' && entry[o0 + 14] == (byte)'h' && entry[o0 + 15] == (byte)'d')
            {
                return Wild3SfxBank.ReadArchiveBankWithHeader(
                    executable,
                    Wild3SfxBank.BattleSfxTableAddress,
                    Wild3SfxBank.BattleSfxBankCount,
                    btlSeStream,
                    btlSeLength,
                    btlSeBankIndex,
                    entry.AsSpan(o0 + 12, o1 - (o0 + 12)));
            }
        }
        return null;
    }
}
