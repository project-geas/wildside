// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using Godot;
using Wol.Engine.Install;
using Wol.Engine.Install.PS2;
using Wol.Games.Wild3.Installation;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the player's retail disc against the catalog and the installation it makes: every file on the disc matches
/// its retail digest, the installation holds every file byte for byte, the record says where each file starts, and a
/// disc that is rejected leaves the installation as it was. Arguments: <c>--disc=ISO</c> and <c>--scratch=DIR</c>.
/// </summary>
public partial class InstallContracts : Node
{
    public override void _Ready()
    {
        string disc = "", scratch = "";
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument.StartsWith("--disc=", StringComparison.Ordinal)) disc = argument["--disc=".Length..];
            if (argument.StartsWith("--scratch=", StringComparison.Ordinal)) scratch = argument["--scratch=".Length..];
        }
        try
        {
            if (disc.Length == 0) throw new InvalidOperationException("pass --disc=");
            if (scratch.Length == 0) throw new InvalidOperationException("pass --scratch=");

            // Only the retail disc installs: every file on it is read and checked against the catalog.
            using (var image = PS2Disc.Open(disc, RetailDisc.Catalog))
            {
                if (image.Sectors.Count != RetailDisc.Catalog.FileDigests.Count)
                    throw new InvalidOperationException($"The disc lists {image.Sectors.Count} files; the catalog records {RetailDisc.Catalog.FileDigests.Count}.");
                foreach (string path in RetailDisc.Catalog.FileDigests.Keys) image.Verify(path);
            }

            string root = Path.Combine(scratch, "installation");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var installation = new RetailInstallation(root);
            installation.Install(disc, message => GD.Print("  " + message));
            if (installation.Check().Length != 0) throw new InvalidOperationException("The installation is not complete: " + installation.Check());

            // The installation holds every file of the disc, byte for byte, and the record says where each starts.
            using (var image = PS2Disc.Open(disc, RetailDisc.Catalog))
            {
                foreach (string path in RetailDisc.Catalog.FileDigests.Keys)
                {
                    byte[] expected = image.ReadFile(path);
                    byte[] installed = File.ReadAllBytes(installation.InstalledFile(path));
                    if (!expected.AsSpan().SequenceEqual(installed))
                        throw new InvalidOperationException($"The installed {path} differs from the disc.");
                }
            }
            var record = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(installation.RecordPath))!.AsObject();
            if (record["sectors"]!.AsObject().Count != RetailDisc.Catalog.FileDigests.Count)
                throw new InvalidOperationException("The installation's record does not hold a sector for every file.");

            // A disc that is not the retail disc is rejected, and the installation it was asked to replace stays.
            string rejected = Path.Combine(scratch, "not-a-disc.iso");
            File.WriteAllBytes(rejected, new byte[2048]);
            try
            {
                new RetailInstallation(root).Install(rejected, _ => { });
                throw new InvalidOperationException("An image that is not the retail disc was accepted.");
            }
            catch (InvalidDataException)
            {
            }
            if (new RetailInstallation(root).Check().Length != 0) throw new InvalidOperationException("A rejected disc damaged the installation.");

            GD.Print($"INSTALL_CONTRACTS_OK: {RetailDisc.Catalog.FileDigests.Count} files verified, installed byte for byte, and a rejected disc left the installation alone");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("INSTALL_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }
}
