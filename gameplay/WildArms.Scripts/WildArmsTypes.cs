// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// A thing the script names: what kind of thing the disc says it is, the game's own text when it carries any, and
/// the disc's own numbers when the thing carries those.
/// <para>
/// The numbers are the ones the disc writes at the place the thing names, in the lists the disc writes them in.
/// They are the disc's own sixteen-bit words, and the game reads them as the disc wrote them.
/// </para>
/// </summary>
/// <param name="Kind">The kind of thing the disc gives it.</param>
/// <param name="Text">The game's own text, or null when the thing carries none.</param>
/// <param name="Numbers">The disc's own numbers, in the lists the disc writes them in, or null when it carries none.</param>
public readonly record struct WildArmsThing(int Kind, string? Text, IReadOnlyList<IReadOnlyList<ushort>>? Numbers = null);

/// <summary>A message the script shows: the speaker, the portrait beside the text and the text itself.</summary>
/// <param name="Speaker">The name above the text; empty when nobody speaks.</param>
/// <param name="Portrait">The portrait the speaker is drawn with, or -1 for none.</param>
/// <param name="Text">The text of the message.</param>
public readonly record struct WildArmsMessage(string Speaker, int Portrait, string Text);

/// <summary>A sound the script starts: what kind of sound it is, which one, and how loud and where.</summary>
/// <param name="Bank">The sound bank the sound is in.</param>
/// <param name="Sound">The sound within the bank.</param>
/// <param name="Volume">The volume, 0 to 127.</param>
/// <param name="Pan">The stereo position, -63 to 63.</param>
public readonly record struct WildArmsSound(int Bank, int Sound, int Volume, int Pan);

/// <summary>A move the script asks for: the actor, where it goes and how it gets there.</summary>
/// <param name="Actor">The actor that moves.</param>
/// <param name="X">The destination's field x, in whole field units.</param>
/// <param name="Z">The destination's field z, in whole field units.</param>
/// <param name="Speed">How fast the actor walks, in field units a second.</param>
/// <param name="Wait">Whether the script waits for the move to finish.</param>
public readonly record struct WildArmsMove(int Actor, int X, int Z, int Speed, bool Wait);

/// <summary>The camera the script asks for: where it looks, what it follows and how it moves.</summary>
/// <param name="X">The camera's field x.</param>
/// <param name="Z">The camera's field z.</param>
/// <param name="Height">The camera's height above the field.</param>
/// <param name="FollowActor">The actor the camera follows, or -1 for a fixed camera.</param>
/// <param name="Speed">How fast the camera moves to its new place.</param>
public readonly record struct WildArmsCamera(int X, int Z, int Height, int FollowActor, int Speed);
