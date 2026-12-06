// SPDX-License-Identifier: AGPL-3.0-only
using System;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// The script's own variables: the words a program reads and writes while it runs. They are the interpreter's
/// state, not the game's; the game's own values live behind <see cref="IWildArmsHost"/>.
/// </summary>
public sealed class ScriptVariables(int count)
{
    /// <summary>The number of variables the script has.</summary>
    public int Count { get; } = count;

    private readonly int[] _values = new int[count];

    /// <summary>The value of one variable.</summary>
    public int this[int index]
    {
        get => _values[index];
        set => _values[index] = value;
    }

    /// <summary>Clears every variable, so the next run of a program starts from the same state.</summary>
    public void Clear() => Array.Clear(_values);
}
