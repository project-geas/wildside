// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>
/// The game's own words: the table of strings the retail executable holds, which the game addresses by index.
/// <para>
/// The table is the game's front end's wording: the menu items, the prompts and the messages the player reads. A word
/// this repository makes up cannot reach the screen, because a label is taken from this table and not written down.
/// </para>
/// </summary>
public sealed class GameStrings
{
    private readonly string[] _words;

    public GameStrings(IReadOnlyList<string> words)
    {
        _words = new string[words.Count];
        for (int index = 0; index < words.Count; index++) _words[index] = words[index];
    }

    /// <summary>How many words the table holds.</summary>
    public int Count => _words.Length;

    /// <summary>The word at an index of the table.</summary>
    public string this[int index] => _words[index];

    /// <summary>The index of a word, or -1 when the table does not hold it.</summary>
    public int IndexOf(string word)
    {
        for (int index = 0; index < _words.Length; index++)
            if (_words[index] == word) return index;
        return -1;
    }

    /// <summary>
    /// The wording the executable holds. Throws when it does not, so that a label this repository made up cannot
    /// reach the screen.
    /// </summary>
    public string Require(string word) => IndexOf(word) >= 0
        ? word
        : throw new InvalidDataException($"The executable does not hold the wording \"{word}\".");
}
