// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace Wol.Games.Wild3;

/// <summary>
/// Wild Arms 3's title screen: the logo the disc defines and the menu the player chooses from.
/// <para>
/// Every word is the disc's own. A label is taken from the executable's table of words rather than written down here,
/// so a label this repository made up cannot reach the screen: the read fails instead.
/// </para>
/// <para>
/// What is not yet established is the retail menu's exact composition and order. The items below are the front end's
/// own commands as the disc's table names them, and the Settings item is the one this repository adds, worded as the
/// disc words it. "Opening movie" is the one item whose place is unverified: the disc's widget registry groups it
/// with the save screen. When the retail composition is established, only the words below change.
/// </para>
/// </summary>
public sealed class Wild3Title
{
    /// <summary>The menu's items, in the order the title shows them.</summary>
    public enum Item
    {
        /// <summary>Start a new game.</summary>
        NewGame,
        /// <summary>Open the saved games.</summary>
        SaveData,
        /// <summary>Watch the opening movie.</summary>
        OpeningMovie,
        /// <summary>The settings this game adds to the retail menu.</summary>
        Settings,
    }

    /// <summary>One item of the title menu.</summary>
    /// <param name="Id">What the item does.</param>
    /// <param name="Label">The wording the disc gives the item.</param>
    public sealed record MenuItem(Item Id, string Label);

    /// <summary>The startup logo's definition, from the installed executable.</summary>
    public BootLogo BootLogo { get; }

    /// <summary>The menu's items.</summary>
    public IReadOnlyList<MenuItem> Items { get; }

    /// <summary>The retail wording of the menu's items, in the order the title shows them.</summary>
    public IReadOnlyList<string> Labels { get; }

    public Wild3Title(BootLogo bootLogo, IReadOnlyList<MenuItem> items)
    {
        BootLogo = bootLogo;
        Items = items;
        var labels = new string[items.Count];
        for (int index = 0; index < items.Count; index++) labels[index] = items[index].Label;
        Labels = labels;
    }

    /// <summary>
    /// Reads the title screen from the installed executable: its logo and the wording of the menu. Every label is the
    /// disc's own; one the disc does not hold is a fault.
    /// </summary>
    public static Wild3Title Read(Wild3Executable executable)
    {
        var words = executable.Words;
        var items = new[]
        {
            new MenuItem(Item.NewGame, words.Require("New Game")),
            new MenuItem(Item.SaveData, words.Require("Save Data Management")),
            new MenuItem(Item.OpeningMovie, words.Require("Opening movie")),
            new MenuItem(Item.Settings, words.Require("Setting")),
        };
        return new Wild3Title(executable.BootLogo, items);
    }
}
