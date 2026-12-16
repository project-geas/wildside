// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>
/// One of the battle maps in <c>BTL/BTLDMED.BIN</c>: the place a battle is drawn in. A battle's arena number picks it
/// through the executable's sector table (<see cref="Wild3Executable.BattleMapSectors"/>), and its program in
/// <c>BTL/BTLDMEP.BIN</c> is named for it ("batld04.bin" draws maps 2, 6 and 7).
/// <para>
/// A map opens with a table of block addresses based at <see cref="BaseAddress"/>. From the second block it holds its
/// textures, three blocks each: a 16-byte header whose halfwords at 2 and 6 are the width and height, a 1,024-byte
/// palette, and the packed 8-bit picture. Its model follows as a draw header and a packed mesh in the stage's own
/// format: Gob's Hideout's map 6 is a stone hall 1,960 across, with walls, barrels and torches, as the longplay's
/// first battle shows it (10:02).
/// </para>
/// </summary>
/// <summary>
/// Retail 80-byte battle arena environment descriptor read from block 0 of every <c>BTL/BTLDMED.BIN</c> map
/// (sky/environment mode, background RGB, horizon fog toggle/range/RGB, and ambient RGB).
/// </summary>
public readonly record struct Wild3BattleMapEnvironment(
    int MapId,
    int SkyMode,
    bool FogEnabled,
    int FogStart,
    int FogEnd,
    byte BackgroundR,
    byte BackgroundG,
    byte BackgroundB,
    byte FogR,
    byte FogG,
    byte FogB,
    byte AmbientR,
    byte AmbientG,
    byte AmbientB)
{
    public static readonly Wild3BattleMapEnvironment Default = new(0, 0, false, 400, 2000, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public static Wild3BattleMapEnvironment Read(ReadOnlySpan<byte> block0)
    {
        if (block0.Length < 34) return Default;
        static byte ClampChannel(ReadOnlySpan<byte> b, int off) => (byte)Math.Clamp((int)BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(off, 2)), 0, 255);
        return new Wild3BattleMapEnvironment(
            MapId: BinaryPrimitives.ReadUInt16LittleEndian(block0[0..2]),
            SkyMode: BinaryPrimitives.ReadUInt16LittleEndian(block0[2..4]),
            FogEnabled: BinaryPrimitives.ReadUInt16LittleEndian(block0[4..6]) != 0,
            FogStart: BinaryPrimitives.ReadUInt16LittleEndian(block0[10..12]),
            FogEnd: BinaryPrimitives.ReadUInt16LittleEndian(block0[14..16]),
            BackgroundR: ClampChannel(block0, 16),
            BackgroundG: ClampChannel(block0, 18),
            BackgroundB: ClampChannel(block0, 20),
            FogR: ClampChannel(block0, 22),
            FogG: ClampChannel(block0, 24),
            FogB: ClampChannel(block0, 26),
            AmbientR: ClampChannel(block0, 28),
            AmbientG: ClampChannel(block0, 30),
            AmbientB: ClampChannel(block0, 32));
    }
}

public sealed class Wild3BattleMap
{
    public const string File = "BTL/BTLDMED.BIN";
    public const uint BaseAddress = 0x01D00000;
    public const int SectorBytes = 2048;
    private const int TextureHeaderBytes = 16, PaletteBytes = 1024;

    private static readonly Wild3StageModel EmptyModel = new(false, []);

    /// <summary>The map's textures, in the order its model's materials number them.</summary>
    public IReadOnlyList<Wild3StageTexture> Textures { get; }

    /// <summary>The map's primary arena model (<see cref="Models"/>[0]), or empty on texture/sprite-only aerial maps (Map 11).</summary>
    public Wild3StageModel Model => Models.Count > 0 ? Models[0] : EmptyModel;

    /// <summary>All 3D <c>216</c> models in this battle map in retail disc order (1 on standard arenas, 2–6 on Train, Sandcraft, Horseback, and multi-layer arenas).</summary>
    public IReadOnlyList<Wild3StageModel> Models { get; }

    /// <summary>All embedded billboard <see cref="Wild3SpriteAnimBank"/> blocks in this battle map (torches on 18 <c>batld04</c> arenas, clouds on Lombardia Map 11, ambient VFX on Map 52).</summary>
    public IReadOnlyList<Wild3SpriteAnimBank> SpriteAnimBanks { get; }

    /// <summary>Retail 80-byte block 0 environment settings (sky RGB, fog RGB/range, ambient RGB).</summary>
    public Wild3BattleMapEnvironment Environment { get; }

    private Wild3BattleMap(
        IReadOnlyList<Wild3StageTexture> textures,
        IReadOnlyList<Wild3StageModel> models,
        IReadOnlyList<Wild3SpriteAnimBank> spriteAnimBanks,
        Wild3BattleMapEnvironment environment)
    {
        Textures = textures;
        Models = models;
        SpriteAnimBanks = spriteAnimBanks;
        Environment = environment;
    }

    /// <summary>Resolves the <see cref="Textures"/> index holding <paramref name="bank"/>'s UV sprite sheet.</summary>
    public int ResolveSpriteBankTextureIndex(Wild3SpriteAnimBank bank)
    {
        if (Textures.Count == 0) return -1;
        int maxU = bank.MaxU;
        int maxV = bank.MaxV;
        for (int i = Textures.Count - 1; i >= 0; i--)
        {
            Wild3StageTexture t = Textures[i];
            if (t.Width >= maxU && t.Height >= maxV) return i;
        }
        return Textures.Count - 1;
    }

    /// <summary>Reads the map the sectors <paramref name="sectors"/> of <paramref name="btlDmed"/> hold.</summary>
    public static Wild3BattleMap Read(Stream btlDmed, (int First, int End) sectors)
    {
        byte[] stretch = new byte[(sectors.End - sectors.First) * SectorBytes];
        btlDmed.Seek((long)sectors.First * SectorBytes, SeekOrigin.Begin);
        btlDmed.ReadExactly(stretch);
        return Read(stretch);
    }

    /// <summary>
    /// Reads only the 8bpp CSM1 textures from <paramref name="sectors"/> of <c>BTL/BTLDMED.BIN</c> (used by
    /// texture-only aerial battle maps such as Lombardia Map 11 <c>batldrnv.bin</c> with its 5 sky/cloud sheets).
    /// </summary>
    public static IReadOnlyList<Wild3StageTexture> ReadTextures(Stream btlDmed, (int First, int End) sectors)
    {
        byte[] stretch = new byte[(sectors.End - sectors.First) * SectorBytes];
        btlDmed.Seek((long)sectors.First * SectorBytes, SeekOrigin.Begin);
        btlDmed.ReadExactly(stretch);
        return ReadTextures(stretch);
    }

    /// <summary>Reads only the 8bpp CSM1 textures from a battle map's raw bytes.</summary>
    public static IReadOnlyList<Wild3StageTexture> ReadTextures(byte[] stretch)
    {
        var starts = new List<int>();
        int tableEnd = stretch.Length;
        for (int at = 0; at + 4 <= tableEnd; at += 4)
        {
            uint address = BinaryPrimitives.ReadUInt32LittleEndian(stretch.AsSpan(at));
            if (address < BaseAddress || address - BaseAddress >= (uint)stretch.Length) break;
            int start = (int)(address - BaseAddress);
            if (starts.Count > 0 && start < starts[^1]) break;
            starts.Add(start);
            tableEnd = Math.Min(tableEnd, starts[0]);
        }
        var textures = new List<Wild3StageTexture>();
        int Length(int block) => (block + 1 < starts.Count ? starts[block + 1] : stretch.Length) - starts[block];
        byte[] Bytes(int block) => stretch.AsSpan(starts[block], Length(block)).ToArray();
        int next = 1;
        while (next + 2 < starts.Count && Length(next) == TextureHeaderBytes && Length(next + 1) == PaletteBytes)
        {
            ReadOnlySpan<byte> head = stretch.AsSpan(starts[next], TextureHeaderBytes);
            int width = BinaryPrimitives.ReadUInt16LittleEndian(head[2..]);
            int height = BinaryPrimitives.ReadUInt16LittleEndian(head[6..]);
            ReadOnlySpan<byte> palette = stretch.AsSpan(starts[next + 1], PaletteBytes);
            byte[] picture = new Wild3PackedBlock(Bytes(next + 2)).Expand();
            if (width <= 0 || height <= 0 || picture.Length < width * height) break;
            var rgba = new byte[width * height * 4];
            for (int i = 0; i < width * height; i++)
            {
                int entry = picture[i];
                int run = entry & 0x18;
                if (run == 0x08) entry += 8;
                else if (run == 0x10) entry -= 8;
                ReadOnlySpan<byte> colour = palette.Slice(entry * 4, 4);
                rgba[i * 4] = colour[0];
                rgba[i * 4 + 1] = colour[1];
                rgba[i * 4 + 2] = colour[2];
                rgba[i * 4 + 3] = (byte)Math.Min(255, colour[3] * 2);
            }
            textures.Add(new Wild3StageTexture(textures.Count, width, height, rgba));
            next += 3;
        }
        return textures;
    }

    /// <summary>Reads a map from its own bytes.</summary>
    public static Wild3BattleMap Read(byte[] stretch)
    {
        var starts = new List<int>();
        int tableEnd = stretch.Length;
        for (int at = 0; at + 4 <= tableEnd; at += 4)
        {
            uint address = BinaryPrimitives.ReadUInt32LittleEndian(stretch.AsSpan(at));
            if (address < BaseAddress || address - BaseAddress >= (uint)stretch.Length) break;
            int start = (int)(address - BaseAddress);
            if (starts.Count > 0 && start < starts[^1]) break;
            starts.Add(start);
            tableEnd = Math.Min(tableEnd, starts[0]);
        }
        if (starts.Count == 0) throw new InvalidDataException("The battle map holds no block table.");
        int Length(int block) => (block + 1 < starts.Count ? starts[block + 1] : stretch.Length) - starts[block];
        byte[] Bytes(int block) => stretch.AsSpan(starts[block], Length(block)).ToArray();

        Wild3BattleMapEnvironment environment = starts.Count > 0 && Length(0) >= 34
            ? Wild3BattleMapEnvironment.Read(stretch.AsSpan(starts[0], Length(0)))
            : Wild3BattleMapEnvironment.Default;
        var textures = new List<Wild3StageTexture>();
        int next = 1;
        while (next + 2 < starts.Count && Length(next) == TextureHeaderBytes && Length(next + 1) == PaletteBytes)
        {
            ReadOnlySpan<byte> head = stretch.AsSpan(starts[next], TextureHeaderBytes);
            int width = BinaryPrimitives.ReadUInt16LittleEndian(head[2..]);
            int height = BinaryPrimitives.ReadUInt16LittleEndian(head[6..]);
            ReadOnlySpan<byte> palette = stretch.AsSpan(starts[next + 1], PaletteBytes);
            byte[] picture = new Wild3PackedBlock(Bytes(next + 2)).Expand();
            if (width <= 0 || height <= 0 || picture.Length < width * height)
                throw new InvalidDataException($"Battle map texture {textures.Count} holds {picture.Length} bytes, not {width} by {height}.");
            var rgba = new byte[width * height * 4];
            for (int i = 0; i < width * height; i++)
            {
                // the palette is held in the console's order: entries 8 to 15 and 16 to 23 of every 32 trade places
                int entry = picture[i];
                int run = entry & 0x18;
                if (run == 0x08) entry += 8;
                else if (run == 0x10) entry -= 8;
                ReadOnlySpan<byte> colour = palette.Slice(entry * 4, 4);
                rgba[i * 4] = colour[0];
                rgba[i * 4 + 1] = colour[1];
                rgba[i * 4 + 2] = colour[2];
                rgba[i * 4 + 3] = (byte)Math.Min(255, colour[3] * 2);
            }
            textures.Add(new Wild3StageTexture(textures.Count, width, height, rgba));
            next += 3;
        }

        // Decode all '216\0' models in forward order (preserving primary arena at Models[0] alongside
        // secondary road/train/sky layers) plus all embedded Wild3SpriteAnimBank blocks (torches, clouds).
        var models = new List<Wild3StageModel>();
        var spriteBanks = new List<Wild3SpriteAnimBank>();
        for (int block = next; block < starts.Count; block++)
        {
            int len = Length(block);
            if (len < 4) continue;
            ReadOnlySpan<byte> span = stretch.AsSpan(starts[block], len);
            if (block + 3 < starts.Count && span[0] == (byte)'2' && span[1] == (byte)'1' && span[2] == (byte)'6' && span[3] == 0)
            {
                byte[] stored = Bytes(block + 3);
                if (stored.Length > Wild3PackedBlock.SizeBytes)
                {
                    uint expanded = BinaryPrimitives.ReadUInt32LittleEndian(stored);
                    if (expanded >= 64 && expanded <= 8_000_000 && (expanded & 0xFu) == 0 && new Wild3PackedBlock(stored).TryExpand(out byte[] mesh, out _))
                    {
                        uint firstSection = BinaryPrimitives.ReadUInt32LittleEndian(mesh);
                        if (firstSection >= 4 && firstSection < (uint)mesh.Length && (firstSection & 3u) == 0)
                        {
                            Wild3StageModel model = Wild3Map.ReadModelWithMaterials(Bytes(block + 2), mesh, [], 0, isStaticRoom: true);
                            if (model.Parts.Count > 0) models.Add(model);
                        }
                    }
                }
                block += 3;
                continue;
            }
            if (len >= 48)
            {
                uint h0 = BinaryPrimitives.ReadUInt32LittleEndian(span[0..4]);
                uint h1 = BinaryPrimitives.ReadUInt32LittleEndian(span[4..8]);
                uint h2 = BinaryPrimitives.ReadUInt32LittleEndian(span[8..12]);
                uint h3 = BinaryPrimitives.ReadUInt32LittleEndian(span[12..16]);
                if (h0 == 16u && h1 > h0 && h2 > h1 && h3 > h2 && h3 <= (uint)len
                    && ((h1 - h0) & 3u) == 0 && ((h2 - h1) & 3u) == 0 && ((h3 - h2) & 3u) == 0
                    && Wild3SpriteAnimBank.Parse(span) is { } bank
                    && bank.MaxU <= 1024 && bank.MaxV <= 1024)
                {
                    spriteBanks.Add(bank);
                }
            }
        }
        if (models.Count > 0 || spriteBanks.Count > 0)
            return new Wild3BattleMap(textures, models, spriteBanks, environment);

        // Fallback scan for any packed mesh not preceded by a '216\0' skeleton block.
        for (int block = next + 1; block < starts.Count; block++)
        {
            byte[] stored = Bytes(block);
            if (stored.Length <= Wild3PackedBlock.SizeBytes) continue;
            uint expanded = BinaryPrimitives.ReadUInt32LittleEndian(stored);
            if (expanded < 64 || expanded > 8_000_000 || (expanded & 0xFu) != 0) continue;
            if (!new Wild3PackedBlock(stored).TryExpand(out byte[] mesh, out _)) continue;
            uint firstSection = BinaryPrimitives.ReadUInt32LittleEndian(mesh);
            if (firstSection < 4 || firstSection >= (uint)mesh.Length || (firstSection & 3u) != 0) continue;
            Wild3StageModel model = Wild3Map.ReadModelWithMaterials(Bytes(block - 1), mesh, [], 0, isStaticRoom: true);
            if (model.Parts.Count > 0)
            {
                models.Add(model);
                return new Wild3BattleMap(textures, models, spriteBanks, environment);
            }
        }
        throw new InvalidDataException("The battle map holds no model.");
    }
}
