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

    /// <summary>Starts a sound effect or a music track.</summary>
    void PlaySound(in WildArmsSound sound);

    /// <summary>Stops the sound that <paramref name="sound"/> names.</summary>
    void StopSound(in WildArmsSound sound);

    /// <summary>Moves an actor: the actor, the destination and how the actor walks there.</summary>
    void MoveActor(int actor, in WildArmsMove move);

    /// <summary>Turns an actor to face <paramref name="direction"/>.</summary>
    void FaceActor(int actor, int direction);

    /// <summary>The camera the script asks the field to use.</summary>
    void SetCamera(in WildArmsCamera camera);

    /// <summary>Starts the battle with the formation the script names.</summary>
    void StartBattle(int formation);

    /// <summary>Leaves the running scene for another one, named by the script.</summary>
    void ChangeScene(string scene);

    /// <summary>
    /// The script names a thing: the thing itself, and the two things the instruction's operands name. A thing is
    /// nothing when the stage the script runs in holds no such thing.
    /// </summary>
    void NameThing(WildArmsThing? thing, WildArmsThing? first, WildArmsThing? second);
}
