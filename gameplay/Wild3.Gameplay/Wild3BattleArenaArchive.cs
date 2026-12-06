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
            int p = indices[i] * 4;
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
}
