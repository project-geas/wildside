// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One colour of the console's own colour table: the red, green, blue and alpha the disc gives it.
/// </summary>
/// <param name="Red">The red, 0 to 255.</param>
/// <param name="Green">The green, 0 to 255.</param>
/// <param name="Blue">The blue, 0 to 255.</param>
/// <param name="Alpha">The alpha, 0 to 255.</param>
public readonly record struct Wild3Colour(byte Red, byte Green, byte Blue, byte Alpha);

/// <summary>
/// Wild Arms 3's event data: the installed <c>STG/STGEVTD.BIN</c>, read as the images the game loads it as.
/// <para>
/// The file holds one image for every stage module of the game, one after another, each beginning with its own
/// header. Every header opens with nine words and holds a table of seven addresses. The first address of the table
/// names the image's program, the second names the console's colour table, and the header's own first word names the
/// image's records. The header's fifth and sixth words name the stage ids the image serves.
/// </para>
/// <para>
/// The addresses are written against the address the retail loads an image at, 0x00700000, so an address names the
/// same place in every image and the image's own place in the file is added to reach it.
/// </para>
/// <para>
/// Where each stage's image begins in the file is stated by the retail executable, which names the sector of the file
/// each stage module's image begins at.
/// </para>
/// </summary>
public sealed class Wild3EventData
{
    /// <summary>The file the event data is read from, relative to the installation root.</summary>
    public const string File = "STG/STGEVTD.BIN";

    /// <summary>The address the retail disc loads the event data at.</summary>
    public const uint Base = Wild3EventImage.AddressBase;

    /// <summary>The address the tables of most of the disc's images name for the program.</summary>
    public const uint ProgramAddress = 0x00700040;

    /// <summary>The address the image's tables name for the colour table of the world map's image.</summary>
    public const uint PaletteAddress = 0x00760440;

    /// <summary>The image's bytes.</summary>
    public ReadOnlyMemory<byte> Image { get; }

    /// <summary>The images the file holds, in the order the file holds them.</summary>
    public IReadOnlyList<Wild3EventImage> Images { get; }

    /// <summary>The programs the file holds, and the images that hold each of them.</summary>
    public IReadOnlyList<Wild3EventProgram> Programs { get; }

    /// <summary>
    /// Reads the event data out of the installed file, as the images the retail executable names.
    /// </summary>
    /// <param name="image">The disc's event data.</param>
    /// <param name="imageOffsets">Where each stage's own image begins in the file, in the order of the stage modules.</param>
    public Wild3EventData(ReadOnlyMemory<byte> image, IReadOnlyList<uint> imageOffsets)
    {
        Image = image;
        Images = ReadImages(image, imageOffsets);
        Programs = ReadPrograms(Images);
    }

    /// <summary>
    /// Finds the programs the file holds. The images that run the same program hold it byte for byte, so the file
    /// holds one copy of each program and the images only say which of them they run. The images that hold no
    /// program of their own run none.
    /// </summary>
    private static IReadOnlyList<Wild3EventProgram> ReadPrograms(IReadOnlyList<Wild3EventImage> images)
    {
        var groups = new List<List<int>>();
        for (int index = 0; index < images.Count; index++)
        {
            if (images[index].Program is not { } program) continue;
            ReadOnlySpan<byte> code = program.Code.Span;
            int found = -1;
            for (int group = 0; group < groups.Count; group++)
                if (images[groups[group][0]].Program!.Code.Span.SequenceEqual(code)) { found = group; break; }
            if (found < 0)
            {
                groups.Add([index]);
                continue;
            }
            groups[found].Add(index);
        }
        var programs = new List<Wild3EventProgram>(groups.Count);
        foreach (List<int> group in groups) programs.Add(new Wild3EventProgram(images[group[0]].Program!, group));
        return programs;
    }

    /// <summary>
    /// What the disc's chain bodies use, over every image of the disc: one scan for each image, in the order the
    /// file holds them.
    /// <para>
    /// The scan is the measure of the chain grammar's progress over the disc's own data: what the disc's chain
    /// bodies use, how much of it the game reads, and where the walk stops.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventChainScan> ScanChainKinds()
    {
        var scans = new List<Wild3EventChainScan>(Images.Count);
        foreach (Wild3EventImage image in Images) scans.Add(image.ScanChainKinds());
        return scans;
    }

    /// <summary>
    /// What the disc's bodies use, over every image of the disc: one scan for each image, in the order the file holds
    /// them.
    /// <para>
    /// The bodies are the scripts the stage's own things hold, and the scan is the measure of the body's grammar over
    /// the disc's own data: what the disc uses, how much of it the game reads, and where it stops.
    /// </para>
    /// </summary>
    public IReadOnlyList<Wild3EventBodyScan> ScanBodyOpcodes()
    {
        var scans = new List<Wild3EventBodyScan>(Images.Count);
        foreach (Wild3EventImage image in Images) scans.Add(image.ScanBodyOpcodes());
        return scans;
    }

    /// <summary>The image of the stage module with the given index, in the order the modules are read.</summary>
    public Wild3EventImage ImageAt(int index) => Images[index];

    /// <summary>Total number of executable event script entries across all 78 stage images.</summary>
    public int TotalEventEntries
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Images.Count; i++) total += Images[i].EventEntries.Count;
            return total;
        }
    }

    /// <summary>Finds all (stageIndex, recordIndex) pairs whose retail text contains <paramref name="query"/> (case-insensitive).</summary>
    public IReadOnlyList<(int StageIndex, int RecordIndex, string Text)> FindRecordsContainingText(string query, int maxResults = 32)
    {
        var matches = new List<(int, int, string)>();
        if (string.IsNullOrEmpty(query) || maxResults <= 0) return matches;
        for (int s = 0; s < Images.Count && matches.Count < maxResults; s++)
        {
            var records = Images[s].Records;
            for (int r = 0; r < records.Count && matches.Count < maxResults; r++)
            {
                if (records[r].Text is { } txt && txt.Contains(query, StringComparison.OrdinalIgnoreCase))
                    matches.Add((s, r, txt));
            }
        }
        return matches;
    }

    /// <summary>Finds the images the file holds, at the places the retail executable names.</summary>
    /// <remarks>
    /// The executable's table of the stages' images names the sector of the file each stage module's image begins at,
    /// so the images are found at those places and each image takes the file from its own place to the next.
    /// </remarks>
    private static IReadOnlyList<Wild3EventImage> ReadImages(ReadOnlyMemory<byte> image, IReadOnlyList<uint> imageOffsets)
    {
        var bytes = image.Span;
        var images = new List<Wild3EventImage>(imageOffsets.Count);
        for (int index = 0; index < imageOffsets.Count; index++)
        {
            int offset = (int)imageOffsets[index];
            int span = index + 1 < imageOffsets.Count
                ? (int)imageOffsets[index + 1] - offset
                : bytes.Length - offset;
            images.Add(new Wild3EventImage(image, offset, span));
        }
        return images;
    }
}
