// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wol.Games.Wild3;

/// <summary>A colour the startup logo is drawn with.</summary>
/// <param name="R">The red channel.</param>
/// <param name="G">The green channel.</param>
/// <param name="B">The blue channel.</param>
/// <param name="A">The alpha channel.</param>
public readonly record struct TitleColour(byte R, byte G, byte B, byte A = 255);

/// <summary>A direction a light falls from.</summary>
/// <param name="X">The direction's x.</param>
/// <param name="Y">The direction's y.</param>
/// <param name="Z">The direction's z.</param>
public readonly record struct TitleDirection(float X, float Y, float Z);

/// <summary>
/// Wild Arms 3's startup logo: the "PS2X" block the retail executable holds, which names the two lines of the title,
/// the four colours of the logo's background, the three lights that fall on the title and the ambient light.
/// <para>
/// The block is read from the installed executable, so the logo is drawn from the disc's own values and not from this
/// repository's. The same executable keeps a compiled-in copy of the background colours and of the light parameters
/// (the four colours agree with the block), which is how the game itself carries them.
/// </para>
/// <para>
/// The block the retail executable holds is the one the Japanese release left behind: it names the Japanese title and
/// carries a copy of the Japanese SYSTEM.CNF beside it. The words and the colours are the disc's own either way.
/// </para>
/// </summary>
/// <param name="Title0">The first line of the title.</param>
/// <param name="Title1">The second line of the title.</param>
/// <param name="BackgroundAlpha">The background's alpha.</param>
/// <param name="BackgroundColours">The background's four colours, in the order the block gives them.</param>
/// <param name="LightDirections">The directions the three lights fall from.</param>
/// <param name="Ambient">The ambient light.</param>
/// <param name="LightColours">The three lights' colours, in the order the block gives them.</param>
public sealed record BootLogo(
    string Title0,
    string Title1,
    int BackgroundAlpha,
    IReadOnlyList<TitleColour> BackgroundColours,
    IReadOnlyList<TitleDirection> LightDirections,
    TitleColour Ambient,
    IReadOnlyList<TitleColour> LightColours)
{
    /// <summary>The block's magic.</summary>
    public const string Magic = "PS2X";

    /// <summary>How many background colours the block names.</summary>
    public const int BackgroundCount = 4;

    /// <summary>How many lights the block names.</summary>
    public const int LightCount = 3;

    /// <summary>
    /// Reads the startup logo's definition from the retail executable. Throws when the executable does not hold a
    /// block this parser understands.
    /// </summary>
    public static BootLogo Read(ReadOnlySpan<byte> executable)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int start = Find(executable, Magic);
        if (start < 0) throw new InvalidDataException("The executable holds no startup logo definition.");
        int at = start + Magic.Length;
        while (at < executable.Length)
        {
            int end = IndexOf(executable, "\r\n"u8, at);
            if (end < 0) break;
            var line = executable[at..end];
            at = end + 2;
            if (line.Length == 0) continue;
            if (!TrySplit(line, out string key, out string value)) break;
            values[key] = value;
        }
        return new BootLogo(
            Text(values, "title0"),
            Text(values, "title1"),
            Number(values, "bgcola"),
            Colours(values, "bgcol", BackgroundCount),
            Directions(values, "lightdir", LightCount),
            Colour(values, "lightcolamb"),
            Colours(values, "lightcol", LightCount));
    }

    /// <summary>
    /// The title's lines as they are drawn: the block writes them in full-width forms, which the console's own font
    /// carries and a plain font does not, so they are folded back to their ordinary letters here.
    /// </summary>
    public IReadOnlyList<string> Lines => new[] { Fold(Title0), Fold(Title1) };

    /// <summary>Folds a full-width letter to its ordinary one.</summary>
    private static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (char letter in text)
        {
            if (letter >= '！' && letter <= '～') folded.Append((char)(letter - '！' + '!'));
            else if (letter == '　') folded.Append(' ');
            else folded.Append(letter);
        }
        return folded.ToString();
    }

    private static int Find(ReadOnlySpan<byte> executable, string magic)
    {
        var needle = Encoding.ASCII.GetBytes(magic);
        for (int at = 0; at + needle.Length <= executable.Length; at++)
            if (executable.Slice(at, needle.Length).SequenceEqual(needle)) return at;
        return -1;
    }

    private static int IndexOf(ReadOnlySpan<byte> executable, ReadOnlySpan<byte> needle, int from)
    {
        for (int at = from; at + needle.Length <= executable.Length; at++)
            if (executable.Slice(at, needle.Length).SequenceEqual(needle)) return at;
        return -1;
    }

    /// <summary>Splits a "key = value" line. A line that is not one ends the block.</summary>
    private static bool TrySplit(ReadOnlySpan<byte> line, out string key, out string value)
    {
        key = "";
        value = "";
        int equals = line.IndexOf((byte)'=');
        if (equals <= 0) return false;
        var name = Trim(line[..equals]);
        foreach (byte character in name)
            if (!(char.IsAsciiLetterOrDigit((char)character) || character == (byte)'_')) return false;
        key = Encoding.UTF8.GetString(name);
        value = Encoding.UTF8.GetString(Trim(line[(equals + 1)..]));
        return true;
    }

    /// <summary>Trims the spaces and tabs at both ends of a line.</summary>
    private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> line)
    {
        int start = 0;
        int end = line.Length;
        while (start < end && (line[start] == (byte)' ' || line[start] == (byte)'\t')) start++;
        while (end > start && (line[end - 1] == (byte)' ' || line[end - 1] == (byte)'\t')) end--;
        return line[start..end];
    }

    private static string Text(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out string? value) ? value : throw new InvalidDataException($"The startup logo's definition has no {key}.");

    private static int Number(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out string? value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            ? number
            : throw new InvalidDataException($"The startup logo's definition has no {key}.");

    private static IReadOnlyList<TitleColour> Colours(IReadOnlyDictionary<string, string> values, string key, int count)
    {
        var colours = new TitleColour[count];
        for (int index = 0; index < count; index++)
        {
            int[] channels = Numbers(values, key + index, 3);
            colours[index] = new TitleColour((byte)channels[0], (byte)channels[1], (byte)channels[2]);
        }
        return colours;
    }

    private static TitleColour Colour(IReadOnlyDictionary<string, string> values, string key)
    {
        int[] channels = Numbers(values, key, 3);
        return new TitleColour((byte)channels[0], (byte)channels[1], (byte)channels[2]);
    }

    private static IReadOnlyList<TitleDirection> Directions(IReadOnlyDictionary<string, string> values, string key, int count)
    {
        var directions = new TitleDirection[count];
        for (int index = 0; index < count; index++)
        {
            float[] numbers = Floats(values, key + index, 3);
            directions[index] = new TitleDirection(numbers[0], numbers[1], numbers[2]);
        }
        return directions;
    }

    private static int[] Numbers(IReadOnlyDictionary<string, string> values, string key, int count)
    {
        if (!values.TryGetValue(key, out string? value)) throw new InvalidDataException($"The startup logo's definition has no {key}.");
        string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != count) throw new InvalidDataException($"The startup logo's {key} does not hold {count} numbers.");
        var numbers = new int[count];
        for (int index = 0; index < count; index++)
            if (!int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[index]))
                throw new InvalidDataException($"The startup logo's {key} does not hold numbers.");
        return numbers;
    }

    private static float[] Floats(IReadOnlyDictionary<string, string> values, string key, int count)
    {
        if (!values.TryGetValue(key, out string? value)) throw new InvalidDataException($"The startup logo's definition has no {key}.");
        string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != count) throw new InvalidDataException($"The startup logo's {key} does not hold {count} numbers.");
        var numbers = new float[count];
        for (int index = 0; index < count; index++)
            if (!float.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index]))
                throw new InvalidDataException($"The startup logo's {key} does not hold numbers.");
        return numbers;
    }
}
