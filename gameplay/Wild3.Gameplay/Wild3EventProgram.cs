// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// One program the disc's event data holds, and the images that hold it.
/// <para>
/// The disc's seventy-eight images hold sixty-three programs between them, and seventy-six of the images hold a
/// program at all. Four groups of images hold the same program: the world map's own program, which four images hold;
/// a second program, which four images hold; a third, which three images hold; and the program of the stage a new
/// game begins in, which six images hold. The images that hold the same program hold it byte for byte, so the disc
/// holds one copy of each program and the images only say which of them they run.
/// </para>
/// </summary>
public sealed class Wild3EventProgram
{
    /// <summary>The program itself.</summary>
    public Wild3EventScript Program { get; }

    /// <summary>The images that hold the program, in the order the file holds them.</summary>
    public IReadOnlyList<int> Images { get; }

    public Wild3EventProgram(Wild3EventScript program, IReadOnlyList<int> images)
    {
        Program = program;
        Images = images;
    }
}
