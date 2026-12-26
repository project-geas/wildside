// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Godot;
using Wol.Engine;
using Wol.Engine.Audio;
using Wol.Engine.World;
using Wol.Games.Wild3;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Runtime;

/// <summary>
/// The one implementation of the interpreter's host interface: it turns what a Wild Arms 3 script asks for into calls
/// on the shared engine and on the game's own state. This is the only place in the repository that names an engine
/// type for the interpreter's sake.
/// <para>
/// A mechanism the interpreter needs and the engine does not have belongs in wol-engine, not here; this adapter
/// routes what the engine already owns.
/// </para>
/// </summary>
public sealed class Wild3Host : IWildArmsHost
{
    private readonly Wild3World _world;
    private readonly FieldScene? _field;
    private readonly AudioDirector? _audio;
    private readonly SceneManager? _scenes;
    private readonly string[] _actors;
    private readonly AudioStream[] _sounds;
    private readonly Wild3Catalog? _catalog;
    private readonly Func<int, Wild3MonsterStats?>? _monsterStatsLoader;
    private readonly Func<int, IReadOnlyList<Wild3MonsterStats>>? _monsterFormsLoader;
    private readonly Func<int, AudioStream?>? _bgmLoader;
    private readonly Func<int, AudioStream?>? _sfxLoader;
    private readonly Func<float>? _bgmVolume;
    private readonly Func<float>? _sfxVolume;
    private readonly Wild3Executable? _executable;
    private readonly Func<int>? _randomFormationResolver;

    /// <param name="world">The campaign state the script's values live in.</param>
    /// <param name="field">The field scene the script moves actors in, when one is running.</param>
    /// <param name="audio">The engine's sound owner.</param>
    /// <param name="scenes">The engine's scene owner.</param>
    /// <param name="actors">The engine's actor id for each of the script's actor numbers.</param>
    /// <param name="sounds">The sound each of the game's sound numbers plays.</param>
    public Wild3Host(Wild3World world, FieldScene? field, AudioDirector? audio, SceneManager? scenes, string[] actors, AudioStream[] sounds, Wild3Catalog? catalog = null, Func<int, Wild3MonsterStats?>? monsterStatsLoader = null, Func<int, AudioStream?>? bgmLoader = null, Func<int, IReadOnlyList<int>>? formationMonsters = null, Wild3Executable? executable = null, Func<int, IReadOnlyList<Wild3MonsterStats>>? monsterFormsLoader = null, Func<int, AudioStream?>? sfxLoader = null, Func<float>? bgmVolume = null, Func<float>? sfxVolume = null, Func<int>? randomFormationResolver = null)
    {
        _formationMonsters = formationMonsters;
        _randomFormationResolver = randomFormationResolver;
        _world = world;
        _field = field;
        _audio = audio;
        _scenes = scenes;
        _actors = actors;
        _sounds = sounds;
        _catalog = catalog;
        _monsterStatsLoader = monsterStatsLoader;
        _bgmLoader = bgmLoader;
        _sfxLoader = sfxLoader;
        _bgmVolume = bgmVolume;
        _sfxVolume = sfxVolume;
        _executable = executable;
        _monsterFormsLoader = monsterFormsLoader;
    }

    /// <summary>How many things the script has named.</summary>
    public int NamedThings { get; private set; }

    /// <summary>How many of the named things carry the game's own text.</summary>
    public int NamedMessages { get; private set; }

    /// <summary>How many of the named things carry the disc's own numbers.</summary>
    public int NamedNumbers { get; private set; }

    private readonly List<WildArmsMessage> _shownMessages = [];
    private readonly List<WildArmsSound> _playedSounds = [];
    private readonly List<WildArmsSound> _stoppedSounds = [];
    private readonly List<string> _requestedScenes = [];

    /// <summary>Messages shown by the running event script.</summary>
    public IReadOnlyList<WildArmsMessage> ShownMessages => _shownMessages;

    /// <summary>Sounds requested by the running event script.</summary>
    public IReadOnlyList<WildArmsSound> PlayedSounds => _playedSounds;

    /// <summary>Sound or BGM stop requests emitted by the running event script.</summary>
    public IReadOnlyList<WildArmsSound> StoppedSounds => _stoppedSounds;

    /// <summary>Scene transitions requested by the running event script.</summary>
    public IReadOnlyList<string> RequestedScenes => _requestedScenes;

    /// <summary>Raised when a running event script requests a BGM track (Bank 1).</summary>
    public event Action<int>? BgmRequested;

    /// <summary>Raised when a running event script starts a scripted battle formation.</summary>
    public event Action<int, Wild3Battle>? BattleStarted;

    /// <summary>Raised when a running event script requests a stage/scene transition.</summary>
    public event Action<string>? SceneChangeRequested;

    /// <summary>Raised when a running event script moves an actor, allowing the active scene to animate smooth walking instead of teleporting.</summary>
    public event Action<int, WildArmsMove>? ActorMoveRequested;
    public event Action<int, int>? ActorFaceRequested;
    public event Action<int, int>? ActorExpressionRequested;
    public event Action<int, bool>? ActorVisibilityRequested;
    public event Action<int, bool>? ActorShadowRequested;
    public event Action<WildArmsActorPlacement>? ActorPlaceRequested;
    public event Action<WildArmsActorTrack>? ActorTrackRequested;
    public event Action<int, int>? ActorLookRequested;
    public event Action<int, int, int>? ActorAttachRequested;
    public event Action<int, int, int, int>? ActorScaleRequested;
    public event Action<int, int, int>? ActorTimedRotateRequested;
    public event Action<int, int, int, int, int>? ActorSlideRequested;
    public event Action<int, int>? ActorAlphaRequested;
    public event Action<int, int, int, int>? ActorTintRequested;
    public event Action<int, int>? ActorTextureRequested;
    public event Action<bool>? PlayerControlLockRequested;
    public event Action<int, int, int, int, int, int, int>? StageHookInvoked;
    public event Action<int, int, int, int>? ScrollingPropRequested;
    public event Action<WildArmsCamera>? CameraRequested;
    public event Action<WildArmsCameraTrack>? CameraTrackRequested;
    public event Action<bool, int, int, int, int>? CameraPointRequested;
    public event Action<WildArmsFade>? FadeRequested;
    public event Action<int>? CutsceneBeatChanged;
    public event Action<bool>? LetterboxRequested;
    public event Action? MessageCloseRequested;
    public event Action<WildArmsWindow>? WindowOpenRequested;
    public event Action<WildArmsActorAnimation>? ActorAnimationRequested;
    public event Action<WildArmsSceneTint>? SceneTintRequested;
    public event Action<WildArmsStageFog>? StageFogRequested;
    public event Action<WildArmsScreenOverlay>? ScreenOverlayRequested;
    public event Action<WildArmsScriptEffect>? ScriptEffectRequested;
    public event Action<int>? SubsystemRequested;
    public event Action<WildArmsPartyRoster>? PartyRosterRequested;

    public int GetGameValue(int id) => id >= 0 && id < _world.ValueCount ? _world[id] : 0;

    public void SetGameValue(int id, int value) { if (id >= 0 && id < _world.ValueCount) _world[id] = value; }

    public void ShowMessage(in WildArmsMessage message)
    {
        _shownMessages.Add(message);
        if (_field is { } field && _actors.Length > 0)
        {
            var dialogue = new DialogueMessage(message.Text);
            field.OpenDialogue(Actor(0), dialogue, new DialogueStyle(default, default, default, ShowPortrait: message.Portrait >= 0));
        }
    }

    public void WaitForMessage()
    {
        if (_field is { } field) field.AdvanceDialogue();
    }

    public void OpenWindow(in WildArmsWindow window) => WindowOpenRequested?.Invoke(window);

    public void CloseMessage()
    {
        MessageCloseRequested?.Invoke();
    }

    public void PlaySound(in WildArmsSound sound)
    {
        _playedSounds.Add(sound);
        if (sound.Bank == 1)
        {
            _world.UnlockMusicBoxTrack(sound.Sound);
            BgmRequested?.Invoke(sound.Sound);
            if (_audio is { } bgmAudio && _bgmLoader?.Invoke(sound.Sound) is { } bgmStream)
                bgmAudio.PlayMusic(bgmStream, $"bgm:{sound.Sound}", _bgmVolume?.Invoke() ?? 1f);
            return;
        }
        if (_audio is { } audio)
        {
            int number = sound.Bank * 1000 + sound.Sound;
            AudioStream? clip = number >= 0 && number < _sounds.Length ? _sounds[number] : _sfxLoader?.Invoke(sound.Sound);
            if (clip is not null)
            {
                float baseVol = _sfxVolume?.Invoke() ?? 1f;
                float scale = sound.Volume > 0 ? Math.Clamp(sound.Volume / 127f, 0f, 1f) : 1f;
                audio.PlaySound(clip, volume: baseVol * scale, pan: _world.SoundMono ? 0f : Math.Clamp(sound.Pan / 63f, -1f, 1f));
            }
        }
    }

    public void StopSound(in WildArmsSound sound)
    {
        _stoppedSounds.Add(sound);
        if (_audio is not { } audio) return;
        if (sound.Bank == 1)
        {
            if (sound.Pan > 0)
                audio.FadeMusic(0f, ticks: sound.Pan);
            else
                audio.StopMusic();
            return;
        }
        int number = sound.Bank * 1000 + sound.Sound;
        AudioStream? clip = number >= 0 && number < _sounds.Length ? _sounds[number] : _sfxLoader?.Invoke(sound.Sound);
        if (clip is not null)
            audio.StopSound(clip);
    }

    public void MoveActor(int actor, in WildArmsMove move)
    {
        if (ActorMoveRequested is not null)
        {
            ActorMoveRequested.Invoke(actor, move);
            return;
        }
        if (_field is { } field && actor >= 0 && actor < _actors.Length)
        {
            string id = _actors[actor];
            field.PrepareActorMovement(id);
            field.SetActorSpeed(id, move.Speed);
            if (field.Actors.TryGetValue(id, out Node3D? node))
                node.Position = new Vector3(move.X, node.Position.Y, move.Z);
        }
    }

    public void FaceActor(int actor, int direction)
    {
        if (ActorFaceRequested is not null)
        {
            ActorFaceRequested.Invoke(actor, direction);
            return;
        }
        if (_field is { } field && actor >= 0 && actor < _actors.Length)
            field.TurnActor(_actors[actor], direction * Mathf.Pi / 180f, 0);
    }

    public void SetActorExpression(int actor, int expressionSequence) => ActorExpressionRequested?.Invoke(actor, expressionSequence);

    public void SetActorVisible(int actor, bool visible) => ActorVisibilityRequested?.Invoke(actor, visible);
    public void SetActorShadow(int actor, bool visible) => ActorShadowRequested?.Invoke(actor, visible);

    public void PlaceActor(in WildArmsActorPlacement placement) => ActorPlaceRequested?.Invoke(placement);

    public void StartActorTrack(in WildArmsActorTrack track) => ActorTrackRequested?.Invoke(track);

    public void LookActorAt(int actor, int targetActor) => ActorLookRequested?.Invoke(actor, targetActor);

    public void AttachActor(int childActor, int parentActor, int slot) => ActorAttachRequested?.Invoke(childActor, parentActor, slot);

    public void ScaleActor(int actor, int sx, int sy, int sz) => ActorScaleRequested?.Invoke(actor, sx, sy, sz);

    public void RotateActorTimed(int actor, int rotDelta, int frames) => ActorTimedRotateRequested?.Invoke(actor, rotDelta, frames);

    public void SlideActorTimed(int actor, int dx, int dy, int dz, int frames) => ActorSlideRequested?.Invoke(actor, dx, dy, dz, frames);

    public void SetActorAlpha(int actor, int alpha) => ActorAlphaRequested?.Invoke(actor, alpha);
    public void SetActorTint(int actor, int r, int g, int b) => ActorTintRequested?.Invoke(actor, r, g, b);
    public void SetActorTexture(int actor, int texture) => ActorTextureRequested?.Invoke(actor, texture);
    public event Action<int, int, int>? FieldBrightnessRequested;
    public void SetFieldBrightness(int r, int g, int b) => FieldBrightnessRequested?.Invoke(r, g, b);

    public void SetPlayerControlLocked(bool locked) => PlayerControlLockRequested?.Invoke(locked);

    public void InvokeStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6) => StageHookInvoked?.Invoke(hook, a1, a2, a3, a4, a5, a6);

    /// <summary>
    /// Collects the dungeon Field Gem the player has walked into, for the scripted gem hooks
    /// <c>2074</c> and <c>2075</c> (<c>SCUS_972.03 0x001AD1A4</c> / <c>0x001AD948</c>). The stage scene
    /// knows the actors and their places, so it does the work and reports the applied VIT/ECN delta.
    /// </summary>
    public event Func<int, int>? ScriptedFieldGemRequested;

    /// <inheritdoc/>
    public int CollectScriptedFieldGem(int gemObjectId) => ScriptedFieldGemRequested?.Invoke(gemObjectId) ?? -1;

    public void SetScrollingProp(int actor, int speed, int period, int axis) => ScrollingPropRequested?.Invoke(actor, speed, period, axis);

    public void SetCamera(in WildArmsCamera camera)
    {
        if (CameraRequested is not null)
        {
            CameraRequested.Invoke(camera);
            return;
        }
        if (_field is not { } field) return;
        if (camera.FollowActor >= 0 && camera.FollowActor < _actors.Length) field.FollowCamera(_actors[camera.FollowActor]);
        else field.SetCameraPoint(CameraPart.Eye, false, new Vector3(camera.X, camera.Height, camera.Z));
    }

    public void StartCameraTrack(in WildArmsCameraTrack track) => CameraTrackRequested?.Invoke(track);

    public void SetCameraPoint(bool isTarget, int x, int y, int z, int frames) => CameraPointRequested?.Invoke(isTarget, x, y, z, frames);

    public void SetFade(in WildArmsFade fade) => FadeRequested?.Invoke(fade);

    public void SetCutsceneBeat(int beat) => CutsceneBeatChanged?.Invoke(beat);

    public void SetLetterbox(bool enabled) => LetterboxRequested?.Invoke(enabled);

    public void PlayActorAnimation(in WildArmsActorAnimation animation) => ActorAnimationRequested?.Invoke(animation);

    public void SetSceneTint(in WildArmsSceneTint tint) => SceneTintRequested?.Invoke(tint);

    public void SetStageFog(in WildArmsStageFog fog) => StageFogRequested?.Invoke(fog);

    public void SetScreenOverlay(in WildArmsScreenOverlay overlay) => ScreenOverlayRequested?.Invoke(overlay);

    public void TriggerEffect(in WildArmsScriptEffect effect) => ScriptEffectRequested?.Invoke(effect);

    public void InvokeSubsystem(int subsystemId) => SubsystemRequested?.Invoke(subsystemId);

    public void SetPartyRoster(in WildArmsPartyRoster roster) => PartyRosterRequested?.Invoke(roster);

    /// <summary>The active battle started by the script host, if any.</summary>
    public Wild3Battle? ActiveBattle { get; private set; }

    /// <summary>Clears <see cref="ActiveBattle"/> once the battle overlay has finished.</summary>
    public void ClearActiveBattle() => ActiveBattle = null;

    /// <summary>The battle map the script's battle is drawn on, as the script names it (9998: the room's own).</summary>
    public int ActiveBattleArena { get; private set; } = -1;

    /// <summary>
    /// Starts the battle the executable's formation table names: one enemy for each monster the record counts. A
    /// formation that names no monster starts nothing.
    /// </summary>
    public void StartBattle(int formation, int arena)
    {
        // SCUS_972.03 0x001769AC..0x00176A04: OpEffectBattle (0x1C) sentinel formation 9998 draws a live random
        // encounter formation (0x1F6ED0); 9999 draws both a live random encounter formation and random arena (0x1F6F20).
        if (formation is Wild3EventVm.RoomBattleMap or Wild3EventVm.RandomBattleMap)
        {
            if (formation == Wild3EventVm.RandomBattleMap)
                arena = Wild3EventVm.RandomBattleMap;
            formation = _randomFormationResolver?.Invoke() ?? -1;
            if (formation < 0) return;
        }
        ActiveBattleArena = arena;
        IReadOnlyList<int> monsters = _formationMonsters?.Invoke(formation) ?? [];
        if (monsters.Count == 0) return;
        var enemies = new List<Wild3Enemy>(monsters.Count);
        foreach (int monster in monsters)
        {
            IReadOnlyList<Wild3MonsterStats>? forms = _monsterFormsLoader?.Invoke(monster);
            Wild3MonsterStats? stats = forms is { Count: > 0 } ? forms[0] : _monsterStatsLoader?.Invoke(monster);
            enemies.Add(_catalog is not null ? _catalog.CreateEnemy(monster, stats, forms) : new Wild3Enemy($"Monster {monster}", 60, 14, 6, 40, 35, monsterId: monster));
        }
        bool? formationBoss = _executable is { } exe
            ? exe.FormationIsBoss(formation) || exe.FormationEscapeBlocked(formation)
            : null;
        ActiveBattle = new Wild3Battle(formation, _world, enemies, isBossBattle: formationBoss, actions: _executable?.Actions, mediumStatBonuses: _executable?.MediumStatBonuses, catalog: _catalog);
        BattleStarted?.Invoke(formation, ActiveBattle);
    }

    private readonly Func<int, IReadOnlyList<int>>? _formationMonsters;

    public void ChangeScene(string scene)
    {
        _requestedScenes.Add(scene);
        SceneChangeRequested?.Invoke(scene);
        if (_scenes is { } scenes && scene.StartsWith("res://", StringComparison.Ordinal))
            _ = scenes.ChangeScene(scene);
    }

    /// <summary>
    /// The script names a thing: the game counts the things the stage's program named, and how many of them carry
    /// the game's own text. What a thing does to the world is not established by the disc, so the game does not yet
    /// act on it.
    /// </summary>
    public void NameThing(WildArmsThing? thing, WildArmsThing? first, WildArmsThing? second)
    {
        NamedThings += Name(thing);
        NamedThings += Name(first);
        NamedThings += Name(second);
    }

    /// <summary>Counts one named thing, and whether it carries the game's own text and the disc's own numbers.</summary>
    private int Name(WildArmsThing? thing)
    {
        if (thing is not { } named) return 0;
        if (named.Text is not null) NamedMessages++;
        if (named.Numbers is { Count: > 0 }) NamedNumbers++;
        return 1;
    }

    private string Actor(int actor)
    {
        if (actor < 0 || actor >= _actors.Length) throw new ArgumentOutOfRangeException(nameof(actor), $"Wild Arms 3 has no actor {actor}.");
        return _actors[actor];
    }
}
