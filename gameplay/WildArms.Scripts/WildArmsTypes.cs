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
/// <param name="AutoAdvanceFrames">Optional frame duration after which a scripted message auto-advances (0 = wait for input).</param>
/// <param name="Choice">The question the message asks: 0 for none, otherwise the code the text gives it.</param>
/// <param name="PageHolds">
/// For a text that turns its own pages, the frames each page is held, one for each page a form feed ('\f') in the text
/// separates; null when the text is one page or waits for the player.
/// </param>
public readonly record struct WildArmsMessage(string Speaker, int Portrait, string Text, int AutoAdvanceFrames = 0, int Choice = 0, IReadOnlyList<int>? PageHolds = null);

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

/// <summary>A direct 3D actor placement with 3-axis rotation in fixed-point turns (4096 = 360 degrees).</summary>
public readonly record struct WildArmsActorPlacement(
    int Actor,
    int X,
    int Y,
    int Z,
    int RotX,
    int RotY,
    int RotZ,
    int Flags);

/// <summary>One command inside a concurrent scripted actor track.</summary>
public enum WildArmsPathStepKind
{
    Waypoint,
    Move,
    Rotate,
    PlayAnimation,
    WaitBeat,
    WaitComplete,
    SetTiming,
    SetMode,
    MoveAtSpeed,
}

/// <summary>A single step in a concurrent actor choreography track.</summary>
public readonly record struct WildArmsPathStep(WildArmsPathStepKind Kind, int A, int B = 0, int C = 0, int D = 0);

/// <summary>A concurrent per-actor choreography track driven by script beat counters and frame timers.</summary>
public readonly record struct WildArmsActorTrack(int Actor, IReadOnlyList<WildArmsPathStep> Steps);

/// <summary>The camera the script asks for: where it looks, what it follows and how it moves.</summary>
/// <param name="X">The camera's field x.</param>
/// <param name="Z">The camera's field z.</param>
/// <param name="Height">The camera's height above the field.</param>
/// <param name="FollowActor">The actor the camera follows, or -1 for a fixed camera.</param>
/// <param name="Speed">How fast the camera moves to its new place.</param>
public readonly record struct WildArmsCamera(int X, int Z, int Height, int FollowActor, int Speed);

/// <summary>A single keyframe inside a scripted camera track.</summary>
public readonly record struct WildArmsCameraKeyframe(int Type, int Beat, int X, int Y, int Z, int Duration);

/// <summary>A concurrent keyframed camera track synchronized to the script's beat counter.</summary>
public readonly record struct WildArmsCameraTrack(IReadOnlyList<WildArmsCameraKeyframe> Keyframes, bool AutoAdvance = false);

/// <summary>A screen fade or flash transition requested by a script.</summary>
public readonly record struct WildArmsFade(byte FromR, byte FromG, byte FromB, byte ToR, byte ToG, byte ToB, byte BlendMode, byte Frames);

/// <summary>A dialogue or announcement window opened by opcode <c>0x03</c>.</summary>
public readonly record struct WildArmsWindow(byte Mode, short SpeakerId, short Style, short X, short Y, short Width, short Height);

/// <summary>An actor animation command requested by opcode <c>0x15</c>.</summary>
public readonly record struct WildArmsActorAnimation(int Actor, int AnimationId, int Flags);

/// <summary>A scene ambient tint / color scale transition requested by opcodes <c>0x16</c> / <c>0x1F</c> (4096 = 1.0).</summary>
public readonly record struct WildArmsSceneTint(int FromR, int FromG, int FromB, int ToR, int ToG, int ToB, int DurationOrSpeed);

/// <summary>A stage distance-fog state (0..255 RGB and distance divisor) set by retail stage hooks or map headers.</summary>
public readonly record struct WildArmsStageFog(bool Enabled, int R, int G, int B, int DistanceDivisor);

/// <summary>A screen-space blur/tint overlay requested by opcode <c>0x1E</c>.</summary>
public readonly record struct WildArmsScreenOverlay(int Alpha, int X, int Y, int Width, int Height);

/// <summary>A visual effect or scripted encounter trigger requested by opcode <c>0x1C</c>.</summary>
public readonly record struct WildArmsScriptEffect(int Id, int Parameter, int Mode);

/// <summary>A scripted party roster configuration requested by opcode <c>0x23</c>.</summary>
public readonly record struct WildArmsPartyRoster(int Count, int Slot0, int Slot1, int Slot2, int Slot3);
