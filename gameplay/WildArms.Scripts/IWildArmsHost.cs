// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.WildArms.Scripts;

/// <summary>
/// Everything a Wild Arms event program reaches outside the interpreter. The interpreter owns only the script state
/// (the program counter, the call frames, the variable bank and the per-frame instruction budget); every other word
/// belongs to the game and is reached through this interface, which an implementor answers with its own engine's
/// calls.
/// <para>
/// The interface names no engine type and no Godot type. An implementor that wants a different engine answers the same
/// interface with that engine's calls and gets the same game.
/// </para>
/// </summary>
public interface IWildArmsHost
{
    /// <summary>The game's own values: flags, counters and the numbers a script branches on.</summary>
    int GetGameValue(int id);

    /// <summary>Sets the game's own value <paramref name="id"/>.</summary>
    void SetGameValue(int id, int value);

    /// <summary>Shows a message: the speaker's name, the portrait to draw and the text.</summary>
    void ShowMessage(in WildArmsMessage message);

    /// <summary>Waits until the player has advanced the message that is showing.</summary>
    void WaitForMessage();

    /// <summary>Opens a message window with mode, speaker id, and optional layout rectangle.</summary>
    void OpenWindow(in WildArmsWindow window) { }

    /// <summary>Closes the currently open message window.</summary>
    void CloseMessage() { }

    /// <summary>Starts a sound effect or a music track.</summary>
    void PlaySound(in WildArmsSound sound);

    /// <summary>Stops the sound that <paramref name="sound"/> names.</summary>
    void StopSound(in WildArmsSound sound);

    /// <summary>Moves an actor: the actor, the destination and how the actor walks there.</summary>
    void MoveActor(int actor, in WildArmsMove move);

    /// <summary>Turns an actor to face <paramref name="direction"/>.</summary>
    void FaceActor(int actor, int direction);

    /// <summary>Sets an actor's animated facial expression sequence (<c>Op 0x1D</c>, <c>SCUS_972.03 0x00176A90</c>).</summary>
    void SetActorExpression(int actor, int expressionSequence) { }

    /// <summary>Shows or hides an actor in the active scene.</summary>
    void SetActorVisible(int actor, bool visible) { }

    /// <summary>Shows or hides an actor's ground shadow (Hook <c>2148</c>, <c>SCUS_972.03 0x001BBA30</c>).</summary>
    void SetActorShadow(int actor, bool visible) { }

    /// <summary>Places an actor directly at a 3D position and 3-axis rotation.</summary>
    void PlaceActor(in WildArmsActorPlacement placement) { }

    /// <summary>Starts a concurrent choreography track on an actor.</summary>
    void StartActorTrack(in WildArmsActorTrack track) { }

    /// <summary>Plays a scripted animation on an actor (<c>0x15</c>).</summary>
    void PlayActorAnimation(in WildArmsActorAnimation animation) { }

    /// <summary>Turns an actor's gaze toward another actor.</summary>
    void LookActorAt(int actor, int targetActor) { }

    /// <summary>Attaches a child actor (such as a wheel or prop) to a parent actor slot.</summary>
    void AttachActor(int childActor, int parentActor, int slot) { }

    /// <summary>Scales an actor in 12-bit fixed point (4096 = 1.0).</summary>
    void ScaleActor(int actor, int sx, int sy, int sz) { }

    /// <summary>Rotates an actor smoothly by <paramref name="rotDelta"/> (4096 = 360 degrees) over <paramref name="frames"/>.</summary>
    void RotateActorTimed(int actor, int rotDelta, int frames) { }

    /// <summary>Slides an actor by a relative delta over <paramref name="frames"/>.</summary>
    void SlideActorTimed(int actor, int dx, int dy, int dz, int frames) { }

    /// <summary>Sets an actor's opacity/alpha (0..255).</summary>
    void SetActorAlpha(int actor, int alpha) { }

    /// <summary>Sets an actor's RGB lighting/tint in 12-bit fixed point (4096 = 1.0).</summary>
    void SetActorTint(int actor, int r, int g, int b) { }

    /// <summary>Dresses an actor's model in texture <paramref name="texture"/> of the scene it stands in.</summary>
    void SetActorTexture(int actor, int texture) { }

    /// <summary>Sets the brightness of the field's own models, not its actors, in 12-bit fixed point (4096 = 1.0).</summary>
    void SetFieldBrightness(int r, int g, int b) { }

    /// <summary>Locks or unlocks player field movement control.</summary>
    void SetPlayerControlLocked(bool locked) { }

    /// <summary>Invoked for every <c>0x0E</c> stage or global hook with its <c>V[1..6]</c> argument registers.</summary>
    void InvokeStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6) { }

    /// <summary>
    /// Collects a dungeon Field Gem the script walked into, for the scripted gem hooks
    /// <c>2074</c> and <c>2075</c> (<c>SCUS_972.03 0x001AD1A4</c> / <c>0x001AD948</c>). The retail tick
    /// reads the touched actor's object id and awards it: <c>202</c>/<c>205</c> give VIT and
    /// <c>200</c>/<c>203</c> recharge the encounter gauge, through the same routines the automatic
    /// pickup uses (<c>0x0018E420</c> / <c>0x0018E4B0</c>). Returns the applied VIT/ECN delta.
    /// </summary>
    int CollectScriptedFieldGem(int gemObjectId) => -1;

    /// <summary>Configures a scrolling scenery actor (such as moving terrain).</summary>
    void SetScrollingProp(int actor, int speed, int period, int axis) { }

    /// <summary>The camera the script asks the field to use.</summary>
    void SetCamera(in WildArmsCamera camera);

    /// <summary>Starts a keyframed camera track synchronized to the script's beat counter.</summary>
    void StartCameraTrack(in WildArmsCameraTrack track) { }

    /// <summary>Sets or interpolates the camera eye (<paramref name="isTarget"/>=false) or look-at target (<paramref name="isTarget"/>=true) over <paramref name="frames"/> (<c>hook 2002</c> / <c>hook 2006</c>).</summary>
    void SetCameraPoint(bool isTarget, int x, int y, int z, int frames) { }

    /// <summary>Starts a screen fade or flash transition.</summary>
    void SetFade(in WildArmsFade fade) { }

    /// <summary>Advances the active cutscene beat counter.</summary>
    void SetCutsceneBeat(int beat) { }

    /// <summary>Toggles cinematic letterbox bars.</summary>
    void SetLetterbox(bool enabled) { }

    /// <summary>Applies a scene ambient tint / lighting scale (<c>0x16</c> / <c>0x1F</c>).</summary>
    void SetSceneTint(in WildArmsSceneTint tint) { }

    /// <summary>Applies stage distance fog RGB (0..255) and distance divisor.</summary>
    void SetStageFog(in WildArmsStageFog fog) { }

    /// <summary>Applies a screen-space motion-blur/tint overlay (<c>0x1E</c>).</summary>
    void SetScreenOverlay(in WildArmsScreenOverlay overlay) { }

    /// <summary>Triggers a scripted visual effect or battle event (<c>0x1C</c>).</summary>
    void TriggerEffect(in WildArmsScriptEffect effect) { }

    /// <summary>Invokes a game subsystem menu/service (<c>0x21</c>) with the current accumulator/variable state.</summary>
    void InvokeSubsystem(int subsystemId) { }

    /// <summary>Configures the active party roster slots (<c>0x23</c>).</summary>
    void SetPartyRoster(in WildArmsPartyRoster roster) { }

    /// <summary>
    /// Starts the battle with the formation the script names, drawn on battle map <paramref name="arena"/>; 9998 names
    /// the map of the room the battle comes in.
    /// </summary>
    void StartBattle(int formation, int arena);

    /// <summary>Leaves the running scene for another one, named by the script.</summary>
    void ChangeScene(string scene);

    /// <summary>
    /// The script names a thing: the thing itself, and the two things the instruction's operands name. A thing is
    /// nothing when the stage the script runs in holds no such thing.
    /// </summary>
    void NameThing(WildArmsThing? thing, WildArmsThing? first, WildArmsThing? second);
}
