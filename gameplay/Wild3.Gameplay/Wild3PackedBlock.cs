// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// One packed block of Wild Arms 3's stage data: the disc's own way of holding a stage's mesh or a stage's script.
/// <para>
/// A packed block opens with the size of the block it stands for once the disc has expanded it, and then the disc's
/// own bytes. A block that carries a tag opens with a marker byte and the tag — "215" for a stage's own script, "213"
/// for a stage's records — and a mesh carries no tag at all: every mesh on the disc begins with the same
/// twenty-eight bytes, and those bytes are what tells a mesh apart from the other blocks.
/// </para>
/// <para>
/// The expanded size of a mesh is always a whole number of sixteen-byte items, so the disc's own meshes are counted
/// in items and not in bytes.
/// </para>
/// <para>
/// The disc's own expander keeps a ring of <see cref="WindowBytes"/> bytes and writes the block's expansion into it,
/// beginning at ring index <see cref="OutputStart"/> and wrapping round the ring as it grows. A back reference names a
/// place in that ring, so a block expands from itself alone: the ring holds nothing but what the block has already
/// written.
/// </para>
/// </summary>
public sealed class Wild3PackedBlock
{
    /// <summary>How many bytes of a packed block come before the block's body: the size word.</summary>
    public const int SizeBytes = 4;

    /// <summary>Where the tag of a packed block sits: after the size word and the disc's own marker byte.</summary>
    public const int TagOffset = 5;

    /// <summary>How many bytes a packed block's tag takes.</summary>
    public const int TagBytes = 4;

    /// <summary>How many bytes one item of an expanded mesh takes.</summary>
    public const int MeshItemBytes = 16;

    /// <summary>How many bytes the expander's ring holds: four thousand and ninety-six bytes.</summary>
    public const int WindowBytes = 0x1000;

    /// <summary>Where in the expander's ring the expansion begins: ring index four thousand and seventy-eight.</summary>
    public const int OutputStart = 0xFEE;

    /// <summary>The most bytes a back reference can copy: the disc writes the length in the low four bits.</summary>
    public const int ReferenceBase = 3;

    /// <summary>How many tokens a flag byte of the disc's own stream covers.</summary>
    public const int TokensPerFlag = 8;

    /// <summary>How many bytes a back reference of the disc's own stream takes.</summary>
    public const int ReferenceBytes = 2;

    /// <summary>The most bytes a back reference can copy: the disc writes the length in the low four bits.</summary>
    public const int ReferenceLength = 18;

    /// <summary>
    /// The bytes every packed mesh on the disc begins with, after the size word. The disc gives every mesh the same
    /// opening and no other block of the stage data begins this way; the byte that follows the opening is the mesh's
    /// own and differs from mesh to mesh.
    /// </summary>
    public static ReadOnlySpan<byte> MeshHeader =>
    [
        0xf9, 0x10, 0xdc, 0xff, 0xe4, 0xf7, 0x80, 0x02, 0x6c, 0x01, 0x80, 0xea,
        0xe9, 0xf3, 0x0e, 0xdf, 0xfc, 0x09, 0xf9, 0xff, 0x00, 0xe8, 0x03
    ];

    /// <summary>The block as it comes off the disc.</summary>
    public byte[] Stored { get; }

    /// <summary>The size the block has once the disc has expanded it.</summary>
    public uint ExpandedSize { get; }

    /// <summary>The block's body: the bytes after the size word.</summary>
    public byte[] Body { get; }

    /// <summary>The tag the block carries, such as "215", or an empty string when it carries none.</summary>
    public string Tag { get; }

    /// <summary>Whether the block is a mesh: the disc gives every mesh the same opening.</summary>
    public bool IsMesh { get; }

    /// <summary>How many items of the expanded mesh the block stands for.</summary>
    public int MeshItems => IsMesh ? (int)(ExpandedSize / MeshItemBytes) : 0;

    /// <summary>Reads a packed block off the disc.</summary>
    public Wild3PackedBlock(byte[] stored)
    {
        Stored = stored;
        ExpandedSize = stored.Length >= SizeBytes
            ? BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(0, SizeBytes))
            : 0;
        Body = stored.Length > SizeBytes ? stored[SizeBytes..] : [];
        Tag = ReadTag(Body);
        IsMesh = IsMeshHeader(Body);
    }

    /// <summary>Whether a block's body begins the way every mesh on the disc begins.</summary>
    public static bool IsMeshHeader(ReadOnlySpan<byte> body) =>
        body.Length >= MeshHeader.Length && body[..MeshHeader.Length].SequenceEqual(MeshHeader);

    /// <summary>
    /// The tag a block's body carries: three digits the disc writes after its marker byte, or an empty string when the
    /// body carries no tag.
    /// </summary>
    private static string ReadTag(ReadOnlySpan<byte> body)
    {
        int at = TagOffset - SizeBytes;
        if (body.Length < at + TagBytes) return "";
        for (int digit = 0; digit < 3; digit++)
        {
            byte value = body[at + digit];
            if (value < (byte)'0' || value > (byte)'9') return "";
        }
        return Encoding.ASCII.GetString(body.Slice(at, 3));
    }

    /// <summary>
    /// Expands the block the way the disc's own expander does.
    /// <para>
    /// The stream is a run of tokens. Every eighth token is introduced by a flag byte, whose bits are read from its
    /// lowest bit upwards: a set bit is a literal byte, and a clear bit is a back reference of two bytes. A back
    /// reference names a place in the expander's ring of <see cref="WindowBytes"/> bytes and copies three to eighteen
    /// bytes from it. The ring is cleared before the block is expanded, the expansion is written into it beginning at
    /// ring index <see cref="OutputStart"/>, and the copy reads the ring a byte at a time, so a reference may copy
    /// bytes the expansion has only just written.
    /// </para>
    /// </summary>
    public byte[] Expand()
    {
        if (ExpandedSize == 0) return [];
        byte[] ring = new byte[WindowBytes];
        byte[] expansion = new byte[ExpandedSize];
        int source = SizeBytes;
        uint flags = 0;
        int left = 0;
        int written = 0;
        while (written < expansion.Length)
        {
            if (left == 0)
            {
                if (source >= Stored.Length)
                    throw new InvalidDataException($"A packed block of {ExpandedSize} bytes ends before the disc's own stream does.");
                flags = Stored[source++];
                left = TokensPerFlag;
            }
            left--;
            if ((flags & 1) != 0)
            {
                if (source >= Stored.Length)
                    throw new InvalidDataException($"A packed block of {ExpandedSize} bytes ends before the disc's own stream does.");
                byte value = Stored[source++];
                ring[(OutputStart + written) % WindowBytes] = value;
                expansion[written++] = value;
            }
            else
            {
                if (source + ReferenceBytes > Stored.Length)
                    throw new InvalidDataException($"A packed block of {ExpandedSize} bytes ends before the disc's own stream does.");
                byte first = Stored[source++];
                byte second = Stored[source++];
                int offset = first | ((second & 0xf0) << 4);
                int length = (second & 0x0f) + ReferenceBase;
                for (int copied = 0; copied < length; copied++)
                {
                    byte value = ring[(offset + copied) % WindowBytes];
                    ring[(OutputStart + written) % WindowBytes] = value;
                    expansion[written++] = value;
                }
            }
            flags >>= 1;
        }
        return expansion;
    }

    /// <summary>
    /// Attempts to expand this packed block without throwing, also returning how many source bytes were consumed.
    /// Used by stage texture decoding to distinguish LZSS-compressed texture blocks (such as <c>outmap.bin</c> slice 0)
    /// from raw uncompressed 8bpp PS2 textures.
    /// </summary>
    public bool TryExpand(out byte[] expanded, out int consumedBytes)
    {
        expanded = [];
        consumedBytes = 0;
        if (ExpandedSize == 0 || ExpandedSize > 16 * 1024 * 1024 || Stored.Length <= SizeBytes) return false;
        byte[] ring = new byte[WindowBytes];
        byte[] expansion = new byte[ExpandedSize];
        int source = SizeBytes;
        uint flags = 0;
        int left = 0;
        int written = 0;
        while (written < expansion.Length)
        {
            if (left == 0)
            {
                if (source >= Stored.Length) return false;
                flags = Stored[source++];
                left = TokensPerFlag;
            }
            left--;
            if ((flags & 1) != 0)
            {
                if (source >= Stored.Length) return false;
                byte value = Stored[source++];
                ring[(OutputStart + written) % WindowBytes] = value;
                expansion[written++] = value;
            }
            else
            {
                if (source + ReferenceBytes > Stored.Length) return false;
                byte first = Stored[source++];
                byte second = Stored[source++];
                int offset = first | ((second & 0xf0) << 4);
                int length = (second & 0x0f) + ReferenceBase;
                for (int copied = 0; copied < length && written < expansion.Length; copied++)
                {
                    byte value = ring[(offset + copied) % WindowBytes];
                    ring[(OutputStart + written) % WindowBytes] = value;
                    expansion[written++] = value;
                }
            }
            flags >>= 1;
        }
        expanded = expansion;
        consumedBytes = source;
        return true;
    }
}
