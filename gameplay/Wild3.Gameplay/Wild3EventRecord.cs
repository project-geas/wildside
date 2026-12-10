// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>
/// One record of a stage's event data: the game's own message and the window it is drawn in.
/// <para>
/// A record is a tagged tree. It opens with the byte 0x0B and its own number, and it ends with the same number
/// again. Inside it the byte 0x03 opens the window the message is drawn in, and the message follows that window and
/// ends with a zero byte. The message is the game's own text: it carries the console's control bytes for line breaks,
/// for a paragraph and for a styled run.
/// </para>
/// <para>
/// The byte a record opens with is its kind, and the kinds are the disc's own vocabulary: the same numbers the
/// opcodes run over. The kind 0x0B is the kind that carries a message — 118 of the world map's 129 messages are of
/// that kind — and the first record of every image's table is of the kind 0x01.
/// </para>
/// <para>
/// Not every record carries a message. A record that holds only links or only numbers has no text.
/// </para>
/// </summary>
public sealed class Wild3EventRecord
{
    /// <summary>The byte that opens a record.</summary>
    public const byte RecordBegin = 0x0B;

    /// <summary>The tag that carries a record's number.</summary>
    public const byte NumberTag = 0x14;

    /// <summary>The tag that opens the window a message is drawn in.</summary>
    public const byte WindowTag = 0x03;

    /// <summary>The tag that opens the text of a message.</summary>
    public const byte TextTag = 0x06;

    /// <summary>The kind of a chain: the record that names a place and the things that stand there.</summary>
    public const byte ChainKind = 0x10;

    /// <summary>
    /// The kind that names a body: the record of the form 0B 14 10 and a number and an address, which carries the
    /// address of the body a thing holds.
    /// </summary>
    public const byte BodyKind = 0x14;

    /// <summary>The tag that names a place: a whole address follows it.</summary>
    public const byte PointerTag = 0x01;

    /// <summary>How many bytes a chain's own node takes: the kind, the number it carries and what it names.</summary>
    private const int ChainNodeBytes = 32;

    /// <summary>How many bytes the address a chain names takes: the disc writes its addresses as three bytes.</summary>
    private const int AddressBytes = 3;

    /// <summary>How many bytes the window of a message takes.</summary>
    public const int WindowBytes = 15;

    /// <summary>The console's byte that ends a line.</summary>
    public const byte LineBreak = 0x11;

    /// <summary>The console's byte that ends a paragraph.</summary>
    public const byte ParagraphBreak = 0x12;

    /// <summary>The console's byte that ends the line and names who says it.</summary>
    public const byte SpeakerBreak = 0x0C;

    /// <summary>The console's byte that opens a styled run, which the byte after it names.</summary>
    public const byte RunStart = 0x16;

    /// <summary>How far a record is read to find the window its message is drawn in.</summary>
    public const int SearchBytes = 1024;

    /// <summary>The record's own number in the stage's record table.</summary>
    public int Index { get; }

    /// <summary>The address the record sits at in the stage's event data.</summary>
    public uint Address { get; }

    /// <summary>The record's own kind: the byte the record opens with.</summary>
    public byte Kind { get; }

    /// <summary>The number the record carries, or zero when it carries none.</summary>
    public ushort Number { get; }

    /// <summary>The game's own text, or null when the record carries none.</summary>
    public string? Text { get; }

    /// <summary>The number a chain carries, when the record is a chain; zero when it is not.</summary>
    public ushort ChainNumber { get; }

    /// <summary>The place a chain names, when the record is a chain; zero when it is not.</summary>
    public uint ChainTarget { get; }

    /// <summary>Whether the record is a chain.</summary>
    public bool IsChain => Kind == ChainKind;

    /// <summary>
    /// Whether the record names a body: the record of the form 0B 14 10 and a number and an address, which carries
    /// the address of the body a thing holds.
    /// </summary>
    public bool NamesBody { get; }

    /// <summary>The body the record names, when the record names one; zero when it names none.</summary>
    public uint BodyAddress { get; }

    /// <summary>Reads one record out of a stage's event data.</summary>
    /// <param name="index">The record's own number in the stage's record table.</param>
    /// <param name="address">The address the record sits at.</param>
    /// <param name="image">The bytes of the stage's event data, from the record's address on.</param>
    public Wild3EventRecord(int index, uint address, ReadOnlyMemory<byte> image)
    {
        Index = index;
        Address = address;
        var bytes = image.Span;
        Kind = bytes.Length > 0 ? bytes[0] : (byte)0;
        Number = bytes.Length >= 5 && bytes[0] == RecordBegin && bytes[2] == Wild3EventImage.NumberMark
            ? (ushort)(bytes[3] | (bytes[4] << 8))
            : (ushort)0;
        Text = ReadText(bytes);
        ChainNumber = Kind == ChainKind && bytes.Length >= 5
            ? (ushort)(bytes[3] | (bytes[4] << 8))
            : (ushort)0;
        ChainTarget = ReadChainTarget(bytes, address);
        NamesBody = Kind == RecordBegin && bytes.Length >= 8 && bytes[1] == BodyKind && bytes[2] == Wild3EventImage.NumberMark;
        BodyAddress = NamesBody
            ? Wild3EventImage.AddressBase | (uint)(bytes[5] | (bytes[6] << 8) | (bytes[7] << 16))
            : 0;
    }

    /// <summary>
    /// Finds the place a chain names: the node is a run of bytes and the place it names follows the first byte 0x01
    /// in it as a whole address. A node that names no place has none.
    /// </summary>
    private static uint ReadChainTarget(ReadOnlySpan<byte> bytes, uint address)
    {
        int limit = Math.Min(bytes.Length - 4, ChainNodeBytes);
        for (int at = 0; at < limit; at++)
        {
            if (bytes[at] != PointerTag) continue;
            uint target = Wild3EventImage.AddressBase
                | (uint)(bytes[at + 1] | (bytes[at + 2] << 8) | (bytes[at + 3] << 16));
            if (target < address) continue;
            if (target - address >= (uint)bytes.Length) continue;
            return target;
        }
        return 0;
    }

    /// <summary>Finds the record's text: the run that follows the window the message is drawn in.</summary>
    private static string? ReadText(ReadOnlySpan<byte> bytes)
    {
        int window = FindWindow(bytes);
        if (window < 0) return null;
        int start = window + WindowBytes;
        if (start >= bytes.Length || bytes[start] == 0) return null;
        int end = start;
        while (end < bytes.Length && bytes[end] != 0) end++;
        if (end >= bytes.Length) return null;
        return Decode(bytes[start..end]);
    }

    /// <summary>Finds the window a message is drawn in: the tag that opens it and the four groups it holds.</summary>
    private static int FindWindow(ReadOnlySpan<byte> bytes)
    {
        int limit = Math.Min(bytes.Length, SearchBytes);
        for (int at = 0; at + WindowBytes <= limit; at++)
        {
            if (bytes[at] != WindowTag || bytes[at + 1] != WindowTag) continue;
            if (bytes[at + 6] != 0x18 || bytes[at + 7] != 0x00) continue;
            if (bytes[at + 10] != 0x50 || bytes[at + 11] != 0x02) continue;
            if (bytes[at + 12] != 0x88 || bytes[at + 13] != 0x00 || bytes[at + 14] != TextTag) continue;
            return at;
        }
        return -1;
    }

    /// <summary>
    /// Turns the console's control bytes into readable text: a line break, a paragraph and a speaker's name become
    /// line breaks, and a styled run and the tags around it are dropped.
    /// </summary>
    private static string Decode(ReadOnlySpan<byte> text)
    {
        var builder = new StringBuilder(text.Length);
        int at = 0;
        while (at < text.Length)
        {
            byte c = text[at];
            switch (c)
            {
                case LineBreak:
                case SpeakerBreak:
                    builder.Append('\n');
                    at++;
                    break;
                case ParagraphBreak:
                    builder.Append('\n').Append('\n');
                    at++;
                    break;
                case RunStart:
                    at += 2;              // the run and the byte that names it
                    break;
                case 0x05:                // a style the console draws the text with
                case 0x10:                // the tag that opens the text
                case TextTag:
                    at++;
                    break;
                case 0x13:                // <13>N: the question the text asks, drawn as a menu and not as text
                    at += at + 1 < text.Length && text[at + 1] is >= (byte)'0' and <= (byte)'9' ? 2 : 1;
                    break;
                case (byte)'\\' when at + 1 < text.Length && text[at + 1] is (byte)'(' or (byte)')':
                    // an escaped parenthesis is drawn as one; a bare one is the corner brackets of a title
                    builder.Append(text[at + 1] == (byte)'(' ? '\uFF08' : '\uFF09');
                    at += 2;
                    break;
                default:
                    builder.Append((char)c);
                    at++;
                    break;
            }
        }
        string text2 = builder.ToString();
        // The disc marks the kind of a message with a byte of its own before the message begins.
        // '@' opens a speaker's lines and is dropped; '*' opens a notice and the window draws it
        if (text2.Length > 0 && text2[0] == '@') text2 = text2[1..];
        return text2;
    }
}
