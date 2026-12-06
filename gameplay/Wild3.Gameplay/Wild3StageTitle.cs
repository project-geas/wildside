// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>
/// The titles of Wild Arms 3's stages, as the retail executable holds them.
/// <para>
/// The executable's string pool carries the stages' titles, each beginning with the stage's own id: "001 World Map"
/// for the world map, "T01 Little Rock" for the first town, "E02 Ka Dingel Top Level" for the second event scene
/// and "D05 From the Top" for the fifth dungeon. A stage's id is the name of its module, in capitals, except for the
/// world map, which the disc numbers 001.
/// </para>
/// <para>
/// A stage may have more than one title: the disc gives D05 three and D50 two. The wording is the disc's own; a
/// title this repository made up cannot reach the screen.
/// </para>
/// </summary>
public sealed class Wild3StageTitle
{
    /// <summary>The id the disc gives the world map.</summary>
    public const string WorldMapId = "001";

    private readonly Dictionary<string, List<string>> _titles;

    private Wild3StageTitle(Dictionary<string, List<string>> titles)
    {
        _titles = titles;
    }

    /// <summary>How many stages the disc titles.</summary>
    public int Count => _titles.Count;

    /// <summary>The ids of the stages, in the order the executable holds them.</summary>
    public IReadOnlyCollection<string> Ids => _titles.Keys;

    /// <summary>Every title the disc holds for the stage with that id, in the order the pool holds them.</summary>
    public IReadOnlyList<string> TitlesOf(string id) =>
        _titles.TryGetValue(id, out List<string>? titles) ? titles : [];

    /// <summary>The first title the disc holds for the stage with that id.</summary>
    /// <exception cref="KeyNotFoundException">The executable does not title a stage with that id.</exception>
    public string Title(string id) =>
        _titles.TryGetValue(id, out List<string>? titles) && titles.Count > 0
            ? titles[0]
            : throw new KeyNotFoundException($"The executable does not title a stage {id}.");

    /// <summary>The first title the disc holds for the stage with that id, when it holds one.</summary>
    public bool TryGet(string id, out string title)
    {
        if (_titles.TryGetValue(id, out List<string>? titles) && titles.Count > 0)
        {
            title = titles[0];
            return true;
        }
        title = "";
        return false;
    }

    /// <summary>
    /// Reads the stage titles out of the retail executable: the strings of its pool that begin with a stage id.
    /// </summary>
    public static Wild3StageTitle Read(byte[] executable)
    {
        var titles = new Dictionary<string, List<string>>();
        int start = 0;
        while (start < executable.Length)
        {
            while (start < executable.Length && executable[start] == 0) start++;
            int end = start;
            while (end < executable.Length && executable[end] != 0) end++;
            if (end > start)
            {
                string text = System.Text.Encoding.ASCII.GetString(executable, start, end - start);
                if (TrySplit(text, out string id, out string title))
                {
                    if (!titles.TryGetValue(id, out List<string>? held))
                    {
                        held = [];
                        titles[id] = held;
                    }
                    held.Add(title);
                }
            }
            start = end + 1;
        }
        if (titles.Count == 0) throw new InvalidDataException("The executable does not title a single stage.");
        return new Wild3StageTitle(titles);
    }

    /// <summary>The id of the stage a module holds, which is the module's own name in capitals.</summary>
    public static string IdOf(string module)
    {
        string name = module.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
            ? module[..^4]
            : module;
        if (name.Equals("outmap", StringComparison.OrdinalIgnoreCase)) return WorldMapId;
        return name.ToUpperInvariant();
    }

    /// <summary>
    /// The tag the disc's map uses for a stage: the stage's id with the kind of stage as the first digit — "001"
    /// for the world map, "213" for the thirteenth event scene, "312" for the twelfth town, "612" for the twelfth
    /// dungeon. The map's blocks begin with these tags.
    /// </summary>
    public static string TagOf(string module)
    {
        string id = IdOf(module);
        if (id == WorldMapId) return "001";
        string kind = id[0] switch
        {
            'E' => "2",
            'T' => "3",
            'D' => "6",
            _ => throw new InvalidDataException($"Wild Arms 3's stage {id} has no tag in the map."),
        };
        return kind + id[1..];
    }

    /// <summary>
    /// Whether a string of the executable's pool is a stage's title. The id is a letter and two or three digits —
    /// "T01", "E16", "E094" — or the world map's own "001"; the pool's other numeric heads belong to other text.
    /// </summary>
    private static bool TrySplit(string text, out string id, out string title)
    {
        id = "";
        title = "";
        int space = text.IndexOf(' ');
        if (space < 1) return false;
        string head = text[..space];
        bool stage = head == WorldMapId;
        if (!stage && head.Length >= 3 && head.Length <= 4 && char.IsAsciiLetter(head[0]))
        {
            stage = true;
            for (int digit = 1; digit < head.Length; digit++)
                if (!char.IsAsciiDigit(head[digit])) { stage = false; break; }
        }
        if (!stage) return false;
        id = head;
        title = text[(space + 1)..];
        return title.Length > 0;
    }
}
