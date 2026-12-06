// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Wol.Engine.Install.PS2;

namespace Wol.Games.Wild3.Installation;

/// <summary>
/// Wild Arms 3's retail US disc (SCUS-97203): the identity and per-file digests the shared engine's
/// <see cref="PS2Disc"/> verifies, so that only a genuine, unmodified retail disc can be installed.
/// </summary>
public static class RetailDisc
{
    /// <summary>The retail disc records no volume identifier; it is identified by its boot line and its digests.</summary>
    public const string VolumeIdentifier = "";

    /// <summary>The boot line the retail disc's SYSTEM.CNF carries.</summary>
    public const string BootLine = "BOOT2 = cdrom0:\\SCUS_972.03;1";

    /// <summary>SHA-256 of every file on the retail US disc (installation/retail_digests.json).</summary>
    private static readonly Dictionary<string, string> RetailFileDigests = LoadDigests();

    private static Dictionary<string, string> LoadDigests()
    {
        var parsed = Godot.Json.ParseString(Godot.FileAccess.GetFileAsString("res://installation/retail_digests.json"));
        var digests = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, digest) in parsed.AsGodotDictionary()) digests[path.AsString()] = digest.AsString();
        if (digests.Count == 0) throw new InvalidOperationException("The retail digest catalog is missing.");
        return digests;
    }

    /// <summary>The US disc as the shared engine verifies it: identity, boot line and the digests above.</summary>
    public static PS2Catalog Catalog { get; } =
        new("Wild Arms 3 (US, SCUS-97203)", VolumeIdentifier, BootLine, RetailFileDigests);
}
