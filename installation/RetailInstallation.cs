// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Wol.Engine.Install;
using Wol.Engine.Install.PS2;

namespace Wol.Games.Wild3.Installation;

/// <summary>
/// The one installation: every file of the player's retail disc, verified against the retail digests and kept byte
/// for byte as the disc holds it (<c>disc/</c>), with the disc's own record of where its files start
/// (<c>install.json</c>, for game tables that address files by sector). Nothing is converted here; the game decodes
/// what it needs from these files as it plays. A new installation is staged beside the old and replaces it only
/// once the disc has verified, so a rejected disc leaves the installation as it was.
/// </summary>
public sealed class RetailInstallation
{
    /// <summary>The record of the installation.</summary>
    public const string RecordName = "install.json";

    /// <summary>The folder the disc's files are copied into.</summary>
    public const string DiscFolder = "disc";

    public string Root { get; }

    public RetailInstallation(string root) => Root = Path.GetFullPath(root);

    public string RecordPath => Path.Combine(Root, RecordName);
    public string DiscPath => Path.Combine(Root, DiscFolder);

    /// <summary>
    /// Installs from the image of the player's disc (a 2048-byte ISO). Throws with a player-facing message on
    /// rejection.
    /// </summary>
    public void Install(string discPath, Action<string> progress)
    {
        Directory.CreateDirectory(Root);
        string stage = Path.Combine(Root, "staging");
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        Directory.CreateDirectory(stage);
        try
        {
            var record = new JsonObject();
            progress("Verifying your Wild Arms 3 disc…");
            using (var disc = PS2Disc.Open(discPath, RetailDisc.Catalog))
            {
                var located = disc.Sectors;
                var sectors = new JsonObject();
                foreach (string path in RetailDisc.Catalog.FileDigests.Keys)
                {
                    string file = Path.Combine(stage, DiscFolder, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllBytes(file, disc.ReadFile(path));
                    sectors[path] = located[path];
                }
                record["volume"] = RetailDisc.VolumeIdentifier;
                record["sectors"] = sectors;
            }
            File.WriteAllText(Path.Combine(stage, RecordName), record.ToJsonString());

            // The disc verified: it replaces the installation.
            if (Directory.Exists(DiscPath)) Directory.Delete(DiscPath, true);
            if (File.Exists(RecordPath)) File.Delete(RecordPath);
            Directory.Move(Path.Combine(stage, DiscFolder), DiscPath);
            File.Move(Path.Combine(stage, RecordName), RecordPath);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    /// <summary>
    /// Why the installation cannot be used, or an empty string when it is complete. The installation is complete when
    /// its record and every file the game reads are present.
    /// </summary>
    public string Check()
    {
        if (!File.Exists(RecordPath)) return "Wild Arms 3 has not been installed from your disc yet.";
        if (!Directory.Exists(DiscPath)) return "The installed Wild Arms 3 files are missing.";
        foreach (string path in RetailDisc.Catalog.FileDigests.Keys)
            if (!File.Exists(Path.Combine(DiscPath, path))) return $"The installed Wild Arms 3 file {path} is missing.";
        return "";
    }

    /// <summary>The path of an installed file, by the path it has on the disc.</summary>
    public string InstalledFile(string path) => Path.Combine(DiscPath, path);
}
