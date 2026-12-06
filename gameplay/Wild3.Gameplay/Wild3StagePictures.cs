// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>
/// A stage's pictures: the pictures the disc holds for the stage, and the picture of the player
/// character among them.
/// <para>
/// The disc draws the game's own pictures — the logos, the legal text, the sky — with transparent
/// pixels, and the stage's own pictures opaque. Of the stage's own pictures the disc draws the
/// scenery in the stage's tint of one hue, and draws a character in the character's own colours,
/// so the picture of the player character is the stage's picture whose colours are not of one hue.
/// </para>
/// <para>
/// The disc's stage program may name the pictures the stage shows, but the interpreter cannot
/// run that program yet, so the game takes the picture of the player character by the disc's
/// own rule above.
/// </para>
/// </summary>
public sealed class Wild3StagePictures
{
    /// <summary>Every picture the stage's slice holds, in the order the disc holds them.</summary>
    public IReadOnlyList<Wild3PictureSheet> Pictures { get; }

    /// <summary>The stage's own pictures: the ones the disc draws opaque.</summary>
    public IReadOnlyList<Wild3PictureSheet> StagePictures { get; }

    /// <summary>The picture of the player character, when the stage holds one.</summary>
    public Wild3PictureSheet? PlayerPicture { get; }

    /// <summary>Where the picture of the player character stands in the stage's pictures.</summary>
    public int PlayerIndex { get; } = -1;

    /// <summary>Reads the pictures of the stage that stands in the given slice of the map.</summary>
    public Wild3StagePictures(Wild3Map map, Wild3MapSlice slice)
    {
        Pictures = map.Pictures(slice);
        var stage = new List<Wild3PictureSheet>();
        int hues = 1;
        for (int index = 0; index < Pictures.Count; index++)
        {
            Wild3PictureSheet picture = Pictures[index];
            if (picture.Transparent) continue;
            stage.Add(picture);
            if (picture.HueCount <= hues) continue;
            hues = picture.HueCount;
            PlayerPicture = picture;
            PlayerIndex = index;
        }
        StagePictures = stage;
    }
}
