// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Godot;
using Wol.Engine.World;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Scenes.Stage;

public partial class StageScene
{
    private const float Ps2FrameSeconds = 1f / 60f;
    private const float Ps2RotToRad = (2f * MathF.PI) / 4096f;

    private sealed class ActiveActorTrack
    {
        public int ActorId;
        public IReadOnlyList<WildArmsPathStep> Steps = [];
        public int Index;
        public bool Moving;
        public Vector3 MoveStart;
        public Vector3 MoveEnd;
        public float MoveElapsed;
        public float MoveDuration;
        public bool FaceOnMove;
        public bool Rotating;
        public Vector3 RotStart;
        public Vector3 RotEnd;
        public float RotElapsed;
        public float RotDuration;
        public int CurrentAnim = -1;
        public float AnimTimer;
        public float DelayTimer;
        public float SpeedScale = 1f;
        public bool Finished;
    }

    private sealed class ActiveCameraTrack
    {
        public IReadOnlyList<WildArmsCameraKeyframe> Keyframes = [];
        public int NextIndex;
        public bool Active;
        public bool AutoAdvance;
        public float AutoFrame;

        public Vector3 EyeStart, EyeEnd, EyeCurrent;
        public float EyeElapsed, EyeDuration;
        public bool HasEye;

        public Vector3 TargetStart, TargetEnd, TargetCurrent;
        public float TargetElapsed, TargetDuration;
        public bool HasTarget;

        public float FovStart = 55f, FovEnd = 55f, FovCurrent = 55f;
        public float FovElapsed, FovDuration;

        public float RollCurrent;
        public float RumbleAmp;

        public bool IsInterpolating =>
            (EyeDuration > 0f && EyeElapsed < EyeDuration)
            || (TargetDuration > 0f && TargetElapsed < TargetDuration)
            || (FovDuration > 0f && FovElapsed < FovDuration);
    }

    private sealed class ScrollingPropState
    {
        public int ActorId;
        public float StepPerSecond;
        public float Span;
        public int Axis;
        public Vector3 Origin;
        public float Offset;
    }

    private readonly Dictionary<int, Node3D> _scriptActors = new();
    private readonly Dictionary<int, ActiveActorTrack> _actorTracks = new();
    private readonly List<ScrollingPropState> _scrollingProps = [];
    private readonly List<(int Child, int Parent, int Slot)> _attachedActors = [];
    private readonly ActiveCameraTrack _cameraTrack = new();
    private IReadOnlyList<WildArmsCameraKeyframe>? _savedBeatKeyframes;
    private int _savedBeatNextIndex;
    private CenterContainer? _openingTitleOverlay;
    private float _openingTitleElapsed;
    private float _openingTitleDuration;
    private Control? _starfieldOverlay;
    private bool _starfieldActive;
    private bool _shootingStarActive;
    private OmniLight3D? _arkGlowLight;
    private readonly List<(ColorRect Rect, float BaseAlpha, float Phase, float Speed)> _starDots = [];
    private readonly List<(TextureRect Rect, float BaseX, float Speed)> _skyClouds = [];
    private ColorRect? _shootingStarRect;

    private int _cutsceneBeat;
    private float _cutsceneClock;
    private bool _scriptCutsceneMode;
    private float _dialogueAutoAdvanceTimer;
    private bool _windowIsAnnouncement;


    // Screen fade interpolation state driven by 0x0F FADE.
    private bool _fadeActive;
    private Color _fadeFromColor = Colors.Transparent;
    private Color _fadeToColor = Colors.Transparent;
    private float _fadeElapsed;
    private float _fadeDuration;

    // Cinematic letterbox bars driven by hook 2005.
    private ColorRect? _letterboxTop;
    private ColorRect? _letterboxBottom;
    private ColorRect? _screenOverlayRect;
    
    /// <summary>True when a scripted cutscene event (such as a stage's auto-run <c>ev[0]</c>) is actively controlling the scene.</summary>
    public bool ScriptCutsceneActive => _scriptCutsceneMode && _eventMachine is { Status: ScriptStatus.Running or ScriptStatus.Waiting };

    /// <summary>True when any cutscene (script-driven) is active; kept as a property alias for contracts.</summary>
    public bool OpeningCutsceneActive => ScriptCutsceneActive;

    /// <summary>Current screen fade overlay opacity (0 = clear, 1 = fully faded).</summary>
    public float CurrentFadeAlpha => _fadeRect?.Color.A ?? 0f;

    private void EnsureCutsceneOverlays()
    {
        if (_letterboxTop is not null && _letterboxBottom is not null) return;
        CanvasLayer? parent = _fadeRect?.GetParent() as CanvasLayer;
        if (parent is null)
        {
            parent = new CanvasLayer { Name = "CutsceneOverlayLayer", Layer = 25 };
            AddChild(parent);
        }
        _letterboxTop = new ColorRect
        {
            Name = "LetterboxTop",
            Color = new Color(0f, 0f, 0f, 1f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetBottom = 56f,
        };
        _letterboxBottom = new ColorRect
        {
            Name = "LetterboxBottom",
            Color = new Color(0f, 0f, 0f, 1f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -56f,
        };
        parent.AddChild(_letterboxTop);
        parent.AddChild(_letterboxBottom);
        _screenOverlayRect = new ColorRect
        {
            Name = "ScriptScreenOverlay",
            Color = new Color(0.08f, 0.05f, 0.03f, 0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
        };
        parent.AddChild(_screenOverlayRect);
    }

    private void ClearSliceCutsceneState()
    {
        foreach (KeyValuePair<int, Node3D> kv in _scriptActors)
        {
            if (kv.Key != 0 && kv.Key != -100 && GodotObject.IsInstanceValid(kv.Value))
                kv.Value.QueueFree();
        }
        _scriptActors.Clear();
        _actorTracks.Clear();
        _scrollingProps.Clear();
        _attachedActors.Clear();
        _cameraTrack.Active = false;
        _cameraTrack.AutoAdvance = false;
        _cameraTrack.AutoFrame = 0f;
        _cameraTrack.Keyframes = [];
        _cameraTrack.NextIndex = 0;
        _cameraTrack.HasEye = false;
        _cameraTrack.HasTarget = false;
        _cameraTrack.RumbleAmp = 0f;
        _cutsceneBeat = 0;
        _dialogueAutoAdvanceTimer = 0f;
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        _savedBeatKeyframes = null;
        _savedBeatNextIndex = 0;
        _openingTitleDuration = 0f;
        _openingTitleElapsed = 0f;
        if (_openingTitleOverlay is not null) _openingTitleOverlay.Visible = false;
        _starfieldActive = false;
        _shootingStarActive = false;
        if (_arkGlowLight is not null && GodotObject.IsInstanceValid(_arkGlowLight)) { _arkGlowLight.QueueFree(); _arkGlowLight = null; }
        if (_starfieldOverlay is not null) _starfieldOverlay.Visible = false;

    }

    private void WireCutsceneHostEvents(Wild3Host host)
    {
        host.ActorVisibilityRequested += HandleScriptActorVisible;
        host.ActorPlaceRequested += HandleScriptActorPlace;
        host.ActorTrackRequested += HandleScriptActorTrack;
        host.ActorLookRequested += HandleScriptActorLook;
        host.ActorFaceRequested += HandleScriptActorFace;
        host.ActorAttachRequested += HandleScriptActorAttach;
        host.ActorScaleRequested += HandleScriptActorScale;
        host.ActorTimedRotateRequested += HandleScriptActorTimedRotate;
        host.ActorSlideRequested += HandleScriptActorSlide;
        host.ActorAlphaRequested += HandleScriptActorAlpha;
        host.ActorTintRequested += HandleScriptActorTint;
        host.PlayerControlLockRequested += HandleScriptControlLock;
        host.StageHookInvoked += HandleScriptStageHook;
        host.ScrollingPropRequested += HandleScriptScrollingProp;
        host.CameraTrackRequested += HandleScriptCameraTrack;
        host.CameraPointRequested += HandleScriptCameraPoint;
        host.FadeRequested += HandleScriptFade;
        host.CutsceneBeatChanged += HandleScriptBeatChanged;
        host.LetterboxRequested += HandleScriptLetterbox;
        host.ActorAnimationRequested += HandleScriptActorAnimation;
        host.SceneTintRequested += HandleScriptSceneTint;
        host.ScreenOverlayRequested += HandleScriptScreenOverlay;
        host.PartyRosterRequested += HandleScriptPartyRoster;
        host.WindowOpenRequested += HandleScriptWindowOpen;
        host.ScriptEffectRequested += HandleScriptEffect;
        host.SubsystemRequested += HandleScriptSubsystem;
        host.MessageCloseRequested += () =>
        {
            if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
            _dialogueAutoAdvanceTimer = 0f;
            _windowIsAnnouncement = false;
        };
    }

    private static Vector3 Ps2ToGodotPos(int x, int y, int z) => new(x, -y, z);

    private static Vector3 Ps2ToGodotRot(int rx, int ry, int rz) =>
        new(rx * Ps2RotToRad, ry * Ps2RotToRad, rz * Ps2RotToRad);

    private Node3D? ResolveOrSpawnScriptActor(int actorId)
    {
        if (_field is null) return null;
        if (_scriptActors.TryGetValue(actorId, out Node3D? existing) && GodotObject.IsInstanceValid(existing))
            return existing;

        // Player / Party Drifters: 0 or -100 = Virginia (0), -101 = Jet (1), -102 = Clive (2), -103 = Gallows (3).
        if (actorId == 0 || actorId == -100)
        {
            if (_field.Actors.TryGetValue("0", out Node3D? p0))
            {
                _scriptActors[actorId] = p0;
                return p0;
            }
            return null;
        }
        if (actorId is -101 or -102 or -103)
        {
            int partyIndex = -(actorId + 100); // 1, 2, 3
            Node3D drifterNode = SpawnScriptPartyDrifter(partyIndex);
            _scriptActors[actorId] = drifterNode;
            return drifterNode;
        }

        // Stage-defined NPC or dynamic StageModel prop from Header[1] ActorDefinitions.
        if (_eventImage is not null && actorId >= 0 && actorId < _eventImage.ActorDefinitions.Count)
        {
            Wild3StageActorDef def = _eventImage.ActorDefinitions[actorId];
            if (def.IsCharacter)
            {
                Node3D? npc = SpawnScriptNpc(actorId);
                if (npc is not null)
                {
                    _scriptActors[actorId] = npc;
                    return npc;
                }
            }
            else if (def.IsStageModel)
            {
                Node3D? prop = SpawnScriptStageProp(actorId, def.ModelSlot);
                if (prop is not null)
                {
                    _scriptActors[actorId] = prop;
                    return prop;
                }
            }
        }

        // Fallback pivot node so attachments/tracks never drop coordinates.
        var pivot = new Node3D { Name = $"ScriptActor_{actorId}" };
        _field.AddChild(pivot);
        _scriptActors[actorId] = pivot;
        return pivot;
    }

    private Node3D SpawnScriptPartyDrifter(int partyIndex)
    {
        var root = new Node3D { Name = $"ScriptDrifter_{partyIndex}", Visible = true };
        ArrayMesh[] frames = _content.LoadDrifterIdleFrames(partyIndex);
        ArrayMesh? mesh = frames.Length > 0 ? frames[0] : _content.LoadDrifterMesh(partyIndex);
        if (mesh is not null)
        {
            Aabb b = mesh.GetAabb();
            Vector3 c = b.GetCenter();
            root.AddChild(new MeshInstance3D
            {
                Name = "RetailDrifterMesh",
                Mesh = mesh,
                Position = new Vector3(-c.X, -b.Position.Y, -c.Z),
            });
        }
        _field!.AddChild(root);
        return root;
    }

    private Node3D? SpawnScriptNpc(int actorId)
    {
        if (_map is null || _field is null) return null;
        ArrayMesh[] frames = _content.LoadSliceNpcFrames(_map, StageSlice, 42, 43, 44, 45, 19);
        if (frames.Length == 0)
            frames = _content.LoadSliceNpcFrames(_map, 910, 42, 43, 44, 45, 19);
        if (frames.Length == 0) return null;
        Aabb nb = frames[0].GetAabb();
        Vector3 nc = nb.GetCenter();
        var root = new Node3D { Name = $"ScriptNpc_{actorId}", Visible = true };
        root.AddChild(new MeshInstance3D
        {
            Name = "NpcMesh",
            Mesh = frames[0],
            Position = new Vector3(-nc.X, -nb.Position.Y, -nc.Z),
        });
        _field.AddChild(root);
        return root;
    }

    private Node3D? SpawnScriptStageProp(int actorId, short modelSlot)
    {
        if (_map is null || _field is null || StageSlice < 0 || StageSlice >= _map.Slices.Count || modelSlot < 0) return null;
        IReadOnlyList<Wild3StageModel> sms = _map.StageModels(_map.Slices[StageSlice]);
        int modelIndex = 9 + modelSlot;
        if (modelIndex < 0 || modelIndex >= sms.Count)
        {
            modelIndex = -1;
            int dynIdx = 0;
            for (int i = 0; i < sms.Count; i++)
            {
                if (sms[i].IsStaticRoom) continue;
                if (dynIdx == modelSlot) { modelIndex = i; break; }
                dynIdx++;
            }
        }
        if (modelIndex < 0) return null;
        ArrayMesh? mesh = BuildRetailMapPropMesh(StageSlice, modelIndex);
        if (mesh is null) return null;
        var root = new Node3D { Name = $"ScriptProp_{actorId}_sm{modelIndex}", Visible = true };
        root.AddChild(new MeshInstance3D
        {
            Name = "PropMesh",
            Mesh = mesh,
        });
        _field.AddChild(root);
        return root;
    }

    private void HandleScriptActorVisible(int actorId, bool visible)
    {
        if (!visible && !_scriptActors.ContainsKey(actorId) && actorId != 0 && actorId != -100)
            return;
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is not null)
            node.Visible = visible;
    }

    private void HandleScriptActorPlace(WildArmsActorPlacement placement)
    {
        Node3D? node = ResolveOrSpawnScriptActor(placement.Actor);
        if (node is null) return;
        node.Visible = true;
        node.Position = Ps2ToGodotPos(placement.X, placement.Y, placement.Z);
        node.Rotation = Ps2ToGodotRot(placement.RotX, placement.RotY, placement.RotZ);
    }

    private void HandleScriptActorTrack(WildArmsActorTrack track)
    {
        if (!_scriptCutsceneMode && (track.Actor == 0 || track.Actor == -100)) return;
        _ = ResolveOrSpawnScriptActor(track.Actor);
        var active = new ActiveActorTrack
        {
            ActorId = track.Actor,
            Steps = track.Steps,
            Index = 0,
        };
        _actorTracks[track.Actor] = active;
        AdvanceActorTrack(active, 0f);
    }

    private void HandleScriptActorFace(int actorId, int direction)
    {
        if (!ScriptCutsceneActive) return;
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        node.Rotation = new Vector3(node.Rotation.X, direction * Ps2RotToRad, node.Rotation.Z);
    }

    private void HandleScriptActorLook(int actorId, int targetActorId)
    {
        Node3D? a = ResolveOrSpawnScriptActor(actorId);
        Node3D? b = ResolveOrSpawnScriptActor(targetActorId);
        if (a is null || b is null) return;
        Vector3 dir = b.GlobalPosition - a.GlobalPosition;
        dir.Y = 0f;
        if (dir.LengthSquared() > 1e-4f)
            a.Rotation = new Vector3(a.Rotation.X, Mathf.Atan2(-dir.X, -dir.Z), a.Rotation.Z);
    }

    private void HandleScriptActorAttach(int childActor, int parentActor, int slot)
    {
        _ = ResolveOrSpawnScriptActor(childActor);
        _ = ResolveOrSpawnScriptActor(parentActor);
        _attachedActors.Add((childActor, parentActor, slot));
    }

    private void HandleScriptScrollingProp(int actorId, int stepPerFrame, int periodFrames, int axis)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        float span = MathF.Abs(stepPerFrame * Math.Max(1, periodFrames));
        if (span < 1f) return;
        _scrollingProps.RemoveAll(sp => sp.ActorId == actorId);
        _scrollingProps.Add(new ScrollingPropState
        {
            ActorId = actorId,
            StepPerSecond = stepPerFrame * 60f,
            Span = span,
            Axis = axis,
            Origin = node.Position,
            Offset = 0f,
        });
    }

    private void HandleScriptCameraTrack(WildArmsCameraTrack track)
    {
        if (track.AutoAdvance)
        {
            _openingTitleDuration = 0f;
            if (_openingTitleOverlay is not null) _openingTitleOverlay.Visible = false;
            ApplyOpeningSkyPalette(false);
            if (_cameraTrack.Active && !_cameraTrack.AutoAdvance && _cameraTrack.Keyframes.Count > 0)
            {
                _savedBeatKeyframes = _cameraTrack.Keyframes;
                _savedBeatNextIndex = _cameraTrack.NextIndex;
            }
        }
        else if (!track.AutoAdvance)
        {
            _savedBeatKeyframes = null;
            _savedBeatNextIndex = 0;
        }
        _cameraTrack.Keyframes = track.Keyframes;
        _cameraTrack.NextIndex = 0;
        _cameraTrack.Active = track.Keyframes.Count > 0;
        _cameraTrack.AutoAdvance = track.AutoAdvance;
        _cameraTrack.AutoFrame = 0f;
        _cameraTrack.HasEye = false;
        _cameraTrack.HasTarget = false;
        _cameraTrack.EyeDuration = 0f;
        _cameraTrack.TargetDuration = 0f;
        _cameraTrack.FovDuration = 0f;
        _cameraTrack.RollCurrent = 0f;
        _cameraTrack.RumbleAmp = 0f;
        ConsumeCameraKeyframesForBeat(_cameraTrack.AutoAdvance ? 0 : _cutsceneBeat);
        ApplyCutsceneCamera(0f);
    }

    private void HandleScriptCameraPoint(bool isTarget, int x, int y, int z, int frames)
    {
        _cameraTrack.Active = true;
        Vector3 pos = Ps2ToGodotPos(x, y, z);
        float dur = frames > 0 ? frames * Ps2FrameSeconds : 0f;
        if (!isTarget)
        {
            if (!_cameraTrack.HasEye || dur <= 0f)
            {
                _cameraTrack.EyeStart = pos;
                _cameraTrack.EyeEnd = pos;
                _cameraTrack.EyeCurrent = pos;
                _cameraTrack.EyeElapsed = 0f;
                _cameraTrack.EyeDuration = 0f;
                _cameraTrack.HasEye = true;
            }
            else
            {
                _cameraTrack.EyeStart = _cameraTrack.EyeCurrent;
                _cameraTrack.EyeEnd = pos;
                _cameraTrack.EyeElapsed = 0f;
                _cameraTrack.EyeDuration = dur;
            }
        }
        else
        {
            if (!_cameraTrack.HasTarget || dur <= 0f)
            {
                _cameraTrack.TargetStart = pos;
                _cameraTrack.TargetEnd = pos;
                _cameraTrack.TargetCurrent = pos;
                _cameraTrack.TargetElapsed = 0f;
                _cameraTrack.TargetDuration = 0f;
                _cameraTrack.HasTarget = true;
            }
            else
            {
                _cameraTrack.TargetStart = _cameraTrack.TargetCurrent;
                _cameraTrack.TargetEnd = pos;
                _cameraTrack.TargetElapsed = 0f;
                _cameraTrack.TargetDuration = dur;
            }
        }
        ApplyCutsceneCamera(0f);
    }

    private void HandleScriptFade(WildArmsFade fade)
    {
        if (_fadeRect is null) return;
        float fromAvg = (fade.FromR + fade.FromG + fade.FromB) / (3f * 255f);
        float toAvg = (fade.ToR + fade.ToG + fade.ToB) / (3f * 255f);
        bool isAdditive = fade.BlendMode == 1;
        Color baseColor = isAdditive ? new Color(1f, 1f, 1f, 1f) : new Color(0f, 0f, 0f, 1f);
        _fadeFromColor = new Color(baseColor.R, baseColor.G, baseColor.B, Math.Clamp(fromAvg, 0f, 1f));
        _fadeToColor = new Color(baseColor.R, baseColor.G, baseColor.B, Math.Clamp(toAvg, 0f, 1f));
        int delta = Math.Max(Math.Abs(fade.ToR - fade.FromR), Math.Max(Math.Abs(fade.ToG - fade.FromG), Math.Abs(fade.ToB - fade.FromB)));
        int step = fade.Frames;
        int frameCount = (delta == 0 || step == 0 || step >= 255) ? 0 : Math.Max(1, (delta + step - 1) / step);
        _fadeElapsed = 0f;
        _fadeDuration = frameCount * Ps2FrameSeconds;
        _fadeActive = _fadeDuration > 0f;
        _fadeRect.Color = _fadeActive ? _fadeFromColor : _fadeToColor;
    }

    private void HandleScriptBeatChanged(int beat)
    {
        _cutsceneBeat = beat;
        if (_cameraTrack.AutoAdvance && _savedBeatKeyframes is not null && beat >= 100)
        {
            _cameraTrack.Keyframes = _savedBeatKeyframes;
            _cameraTrack.NextIndex = _savedBeatNextIndex;
            _cameraTrack.AutoAdvance = false;
            _cameraTrack.Active = true;
            _savedBeatKeyframes = null;
            _savedBeatNextIndex = 0;
        }
        ConsumeCameraKeyframesForBeat(beat);
        foreach (ActiveActorTrack track in _actorTracks.Values)
            AdvanceActorTrack(track, 0f);
    }

    private void HandleScriptLetterbox(bool enabled)
    {
        EnsureCutsceneOverlays();
        if (_letterboxTop is not null) _letterboxTop.Visible = enabled;
        if (_letterboxBottom is not null) _letterboxBottom.Visible = enabled;
    }

    private void ConsumeCameraKeyframesForBeat(int beat)
    {
        if (!_cameraTrack.Active) return;
        while (_cameraTrack.NextIndex < _cameraTrack.Keyframes.Count)
        {
            WildArmsCameraKeyframe kf = _cameraTrack.Keyframes[_cameraTrack.NextIndex];
            if (kf.Beat > beat) break;
            _cameraTrack.NextIndex++;
            float dur = kf.Duration > 0 ? kf.Duration * Ps2FrameSeconds : 0f;
            switch (kf.Type)
            {
                case 1: // Eye position
                {
                    Vector3 pos = Ps2ToGodotPos(kf.X, kf.Y, kf.Z);
                    if (!_cameraTrack.HasEye || dur <= 0f)
                    {
                        _cameraTrack.EyeStart = pos;
                        _cameraTrack.EyeEnd = pos;
                        _cameraTrack.EyeCurrent = pos;
                        _cameraTrack.EyeElapsed = 0f;
                        _cameraTrack.EyeDuration = 0f;
                        _cameraTrack.HasEye = true;
                    }
                    else
                    {
                        _cameraTrack.EyeStart = _cameraTrack.EyeCurrent;
                        _cameraTrack.EyeEnd = pos;
                        _cameraTrack.EyeElapsed = 0f;
                        _cameraTrack.EyeDuration = dur;
                    }
                    break;
                }
                case 2: // Look-at target
                {
                    Vector3 pos = Ps2ToGodotPos(kf.X, kf.Y, kf.Z);
                    if (!_cameraTrack.HasTarget || dur <= 0f)
                    {
                        _cameraTrack.TargetStart = pos;
                        _cameraTrack.TargetEnd = pos;
                        _cameraTrack.TargetCurrent = pos;
                        _cameraTrack.TargetElapsed = 0f;
                        _cameraTrack.TargetDuration = 0f;
                        _cameraTrack.HasTarget = true;
                    }
                    else
                    {
                        _cameraTrack.TargetStart = _cameraTrack.TargetCurrent;
                        _cameraTrack.TargetEnd = pos;
                        _cameraTrack.TargetElapsed = 0f;
                        _cameraTrack.TargetDuration = dur;
                    }
                    break;
                }
                case 3: // Roll / tilt
                    _cameraTrack.RollCurrent = kf.Z * Ps2RotToRad;
                    break;
                case 4: // FOV
                {
                    float fov = Math.Clamp(kf.X / 100f, 20f, 88f);
                    if (dur <= 0f)
                    {
                        _cameraTrack.FovStart = fov;
                        _cameraTrack.FovEnd = fov;
                        _cameraTrack.FovCurrent = fov;
                        _cameraTrack.FovElapsed = 0f;
                        _cameraTrack.FovDuration = 0f;
                    }
                    else
                    {
                        _cameraTrack.FovStart = _cameraTrack.FovCurrent;
                        _cameraTrack.FovEnd = fov;
                        _cameraTrack.FovElapsed = 0f;
                        _cameraTrack.FovDuration = dur;
                    }
                    break;
                }
                case 12: // Train/scene rumble
                    _cameraTrack.RumbleAmp = kf.X != 0 ? Math.Clamp(kf.Y / 50f, 0.2f, 2.5f) : 0f;
                    break;
            }
        }
    }

    private void ApplyCutsceneCamera(float dt)
    {
        if (!_cameraTrack.Active || _field is null) return;
        if (_cameraTrack.AutoAdvance && dt > 0f)
        {
            _cameraTrack.AutoFrame += dt * 60f;
            ConsumeCameraKeyframesForBeat((int)_cameraTrack.AutoFrame);
        }
        if (_cameraTrack.EyeDuration > 0f && _cameraTrack.EyeElapsed < _cameraTrack.EyeDuration)
        {
            _cameraTrack.EyeElapsed = MathF.Min(_cameraTrack.EyeDuration, _cameraTrack.EyeElapsed + dt);
            float t = _cameraTrack.EyeElapsed / _cameraTrack.EyeDuration;
            _cameraTrack.EyeCurrent = _cameraTrack.EyeStart.Lerp(_cameraTrack.EyeEnd, t);
        }
        if (_cameraTrack.TargetDuration > 0f && _cameraTrack.TargetElapsed < _cameraTrack.TargetDuration)
        {
            _cameraTrack.TargetElapsed = MathF.Min(_cameraTrack.TargetDuration, _cameraTrack.TargetElapsed + dt);
            float t = _cameraTrack.TargetElapsed / _cameraTrack.TargetDuration;
            _cameraTrack.TargetCurrent = _cameraTrack.TargetStart.Lerp(_cameraTrack.TargetEnd, t);
        }
        if (_cameraTrack.FovDuration > 0f && _cameraTrack.FovElapsed < _cameraTrack.FovDuration)
        {
            _cameraTrack.FovElapsed = MathF.Min(_cameraTrack.FovDuration, _cameraTrack.FovElapsed + dt);
            float t = _cameraTrack.FovElapsed / _cameraTrack.FovDuration;
            _cameraTrack.FovCurrent = Mathf.Lerp(_cameraTrack.FovStart, _cameraTrack.FovEnd, t);
        }
        if (!_cameraTrack.HasEye || !_cameraTrack.HasTarget) return;

        Vector3 rumble = _cameraTrack.RumbleAmp > 0f
            ? new Vector3(
                MathF.Sin(_cutsceneClock * 23f) * _cameraTrack.RumbleAmp * 0.45f,
                MathF.Cos(_cutsceneClock * 31f) * _cameraTrack.RumbleAmp * 0.35f,
                0f)
            : Vector3.Zero;
        Vector3 eye = _cameraTrack.EyeCurrent + rumble;
        Vector3 target = _cameraTrack.TargetCurrent + rumble * 0.4f;
        if (eye.DistanceSquaredTo(target) < 0.01f)
            eye += new Vector3(0f, 10f, 20f);
        _field.SetCameraScriptMode(true);
        _field.SetCameraView(eye, target);
        if (_field.Camera is { } cam)
        {
            cam.Far = 60000f;
            cam.Fov = _cameraTrack.FovCurrent;
            cam.LookAtFromPosition(eye, target, Vector3.Up);
            if (MathF.Abs(_cameraTrack.RollCurrent) > 1e-4f)
                cam.RotateObjectLocal(Vector3.Forward, _cameraTrack.RollCurrent);
        }
    }

    private void AdvanceActorTrack(ActiveActorTrack track, float dt)
    {
        if (track.Finished) return;
        Node3D? node = ResolveOrSpawnScriptActor(track.ActorId);
        if (node is null) { track.Finished = true; return; }

        // Advance active frame delay (-19) and one-shot animation timer (-11 with 0x8000).
        if (track.DelayTimer > 0f)
        {
            track.DelayTimer = MathF.Max(0f, track.DelayTimer - dt);
            if (track.DelayTimer > 0f) return;
        }
        if (track.AnimTimer > 0f)
            track.AnimTimer = MathF.Max(0f, track.AnimTimer - dt);

        // Advance active interpolation.
        if (track.Moving)
        {
            track.MoveElapsed = MathF.Min(track.MoveDuration, track.MoveElapsed + dt);
            float t = track.MoveDuration > 0f ? track.MoveElapsed / track.MoveDuration : 1f;
            node.Position = track.MoveStart.Lerp(track.MoveEnd, t);
            if (track.FaceOnMove)
            {
                Vector3 d = track.MoveEnd - track.MoveStart;
                d.Y = 0f;
                if (d.LengthSquared() > 1e-3f)
                    node.Rotation = new Vector3(node.Rotation.X, Mathf.Atan2(-d.X, -d.Z), node.Rotation.Z);
            }
            UpdateScriptActorMeshAnimation(track.ActorId, node, walking: true);
            if (track.MoveElapsed >= track.MoveDuration)
                track.Moving = false;
        }
        else
        {
            UpdateScriptActorMeshAnimation(track.ActorId, node, walking: false);
        }

        if (track.Rotating)
        {
            track.RotElapsed = MathF.Min(track.RotDuration, track.RotElapsed + dt);
            float t = track.RotDuration > 0f ? track.RotElapsed / track.RotDuration : 1f;
            node.Rotation = new Vector3(
                Mathf.LerpAngle(track.RotStart.X, track.RotEnd.X, t),
                Mathf.LerpAngle(track.RotStart.Y, track.RotEnd.Y, t),
                Mathf.LerpAngle(track.RotStart.Z, track.RotEnd.Z, t));
            if (track.RotElapsed >= track.RotDuration)
                track.Rotating = false;
        }

        // Process ready steps.
        int safety = 0;
        while (track.Index < track.Steps.Count && safety++ < 64)
        {
            WildArmsPathStep step = track.Steps[track.Index];
            switch (step.Kind)
            {
                case WildArmsPathStepKind.WaitBeat:
                    if (_cutsceneBeat < step.A) return;
                    track.Index++;
                    break;
                case WildArmsPathStepKind.WaitComplete:
                    if (track.Moving || track.Rotating || track.AnimTimer > 0f) return;
                    track.Index++;
                    break;
                case WildArmsPathStepKind.Move:
                {
                    if (track.Moving) return;
                    Vector3 dest = Ps2ToGodotPos(step.A, step.B, step.C);
                    if (_hasStaticRoomBounds && step.B == 0)
                        dest.Y = _roomFloorY;
                    int frames = step.D;
                    if (frames == -1 || frames == 0)
                    {
                        node.Visible = true;
                        node.Position = dest;
                    }
                    else
                    {
                        node.Visible = true;
                        track.MoveStart = node.Position;
                        track.MoveEnd = dest;
                        track.MoveElapsed = 0f;
                        track.MoveDuration = Math.Abs(frames) * Ps2FrameSeconds;
                        track.FaceOnMove = frames > 0;
                        track.Moving = true;
                    }
                    track.Index++;
                    if (track.Moving) return;
                    break;
                }
                case WildArmsPathStepKind.Waypoint:
                {
                    if (track.Moving) return;
                    Vector3 dest = Ps2ToGodotPos(step.A, step.B, step.C);
                    if (_hasStaticRoomBounds && step.B == 0)
                        dest.Y = _roomFloorY;
                    float dist = node.Position.DistanceTo(dest);
                    float spd = Math.Max(20f, Math.Abs(step.D) * 4f);
                    node.Visible = true;
                    track.MoveStart = node.Position;
                    track.MoveEnd = dest;
                    track.MoveElapsed = 0f;
                    track.MoveDuration = Math.Max(Ps2FrameSeconds, dist / spd);
                    track.FaceOnMove = true;
                    track.Moving = true;
                    track.Index++;
                    return;
                }
                case WildArmsPathStepKind.Rotate:
                {
                    Vector3 rot = Ps2ToGodotRot(step.A, step.B, step.C);
                    int frames = step.D;
                    if (frames <= 0)
                    {
                        node.Rotation = rot;
                    }
                    else
                    {
                        track.RotStart = node.Rotation;
                        track.RotEnd = rot;
                        track.RotElapsed = 0f;
                        track.RotDuration = frames * Ps2FrameSeconds;
                        track.Rotating = true;
                    }
                    track.Index++;
                    break;
                }
                case WildArmsPathStepKind.PlayAnimation:
                {
                    bool oneShot = (step.A & 0x8000) != 0;
                    track.CurrentAnim = step.A & 0x7FFF;
                    if (oneShot) track.AnimTimer = 0.35f / MathF.Max(0.25f, track.SpeedScale);
                    track.Index++;
                    break;
                }
                case WildArmsPathStepKind.SetTiming:
                    if (step.A > 0)
                    {
                        track.DelayTimer = step.A * Ps2FrameSeconds;
                        track.Index++;
                        return;
                    }
                    track.Index++;
                    break;
                case WildArmsPathStepKind.SetMode:
                    switch (step.A)
                    {
                        case -13:
                            node.Rotation = new Vector3(node.Rotation.X, step.B * Ps2RotToRad, node.Rotation.Z);
                            break;
                        case -20:
                            node.Visible = step.B == 0;
                            break;
                        case -21:
                        case -22:
                            track.SpeedScale = step.B > 0 ? Math.Clamp(step.B / 100f, 0.25f, 4f) : 1f;
                            break;
                    }
                    track.Index++;
                    break;
                default:
                    track.Index++;
                    break;
            }
        }
        if (track.Index >= track.Steps.Count && !track.Moving && !track.Rotating)
            track.Finished = true;
    }

    private void UpdateScriptActorMeshAnimation(int actorId, Node3D node, bool walking)
    {
        if (actorId is 0 or -100 or -101 or -102 or -103)
        {
            int partyIndex = actorId < 0 ? -(actorId + 100) : 0;
            MeshInstance3D? mi = node.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh")
                ?? node.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh");
            if (mi is null) return;
            if (!walking && partyIndex == 0 && StageSlice == 906 && _map is not null
                && _content.LoadVirginiaSeatedMesh(_map) is { } seatedMesh)
            {
                if (!ReferenceEquals(mi.Mesh, seatedMesh))
                {
                    mi.Mesh = seatedMesh;
                    Aabb sb = seatedMesh.GetAabb();
                    Vector3 sc = sb.GetCenter();
                    mi.Position = new Vector3(-sc.X, -sb.Position.Y, -sc.Z);
                }
                return;
            }
            ArrayMesh[] frames = walking
                ? _content.LoadDrifterWalkFrames(partyIndex)
                : _content.LoadDrifterIdleFrames(partyIndex);
            if (frames.Length > 0)
            {
                int idx = (int)(_cutsceneClock * (walking ? 12f : 6f)) % frames.Length;
                if (!ReferenceEquals(mi.Mesh, frames[idx])) mi.Mesh = frames[idx];
            }
        }
        else if (node.GetNodeOrNull<MeshInstance3D>("NpcMesh") is { } npcMi && _map is not null)
        {
            ArrayMesh[] frames = _content.LoadSliceNpcFrames(_map, StageSlice, 42, 43, 44, 45, 19);
            if (frames.Length == 0)
                frames = _content.LoadSliceNpcFrames(_map, 910, 42, 43, 44, 45, 19);
            if (frames.Length > 1)
            {
                int idx = (int)(_cutsceneClock * (walking ? 10f : 5f)) % frames.Length;
                if (!ReferenceEquals(npcMi.Mesh, frames[idx])) npcMi.Mesh = frames[idx];
            }
        }
    }

    private bool IsActorTrackBusy(int actorId) =>
        _actorTracks.TryGetValue(actorId, out ActiveActorTrack? t) && (t.Moving || t.Rotating || t.AnimTimer > 0f);

    private bool AnyActorTrackBusy()
    {
        foreach (ActiveActorTrack t in _actorTracks.Values)
            if (t.Moving || t.Rotating || t.AnimTimer > 0f) return true;
        return false;
    }

    private void TickScriptCutscene(float dt)
    {
        _cutsceneClock += dt;

        // Tick screen fade (0x0F).
        if (_fadeActive && _fadeRect is not null)
        {
            _fadeElapsed = MathF.Min(_fadeDuration, _fadeElapsed + dt);
            float t = _fadeDuration > 0f ? _fadeElapsed / _fadeDuration : 1f;
            _fadeRect.Color = _fadeFromColor.Lerp(_fadeToColor, t);
            if (_fadeElapsed >= _fadeDuration)
                _fadeActive = false;
        }

        // Tick concurrent actor tracks (0x19).
        foreach (ActiveActorTrack track in _actorTracks.Values)
            AdvanceActorTrack(track, dt);

        // Tick attached child actors (hook 56 / 2077): mount wheelsets at their retail bogie axle slots (0..13) and spin.
        foreach ((int childId, int parentId, int slot) in _attachedActors)
        {
            if (_scriptActors.TryGetValue(childId, out Node3D? child) && GodotObject.IsInstanceValid(child)
                && _scriptActors.TryGetValue(parentId, out Node3D? parent) && GodotObject.IsInstanceValid(parent))
            {
                if (slot >= 0 && slot <= 13)
                {
                    Vector3 localOffset = slot switch
                    {
                        0 => new Vector3(-430f, -12f, 0f), // Locomotive front pilot wheel
                        1 => new Vector3(-150f,   9f, 0f), // Locomotive drive wheel 1
                        2 => new Vector3(  20f,   9f, 0f), // Locomotive drive wheel 2
                        3 => new Vector3( 190f,   9f, 0f), // Locomotive drive wheel 3
                        4 => new Vector3(-220f,   0f, 0f), // Tender front axle
                        5 => new Vector3( 220f,   0f, 0f), // Tender rear axle
                        6 or 10 => new Vector3(-440f, -12f, 0f), // Car front bogie axle 1
                        7 or 11 => new Vector3(-320f, -12f, 0f), // Car front bogie axle 2
                        8 or 12 => new Vector3( 320f, -12f, 0f), // Car rear bogie axle 1
                        9 or 13 => new Vector3( 440f, -12f, 0f), // Car rear bogie axle 2
                        _ => Vector3.Zero,
                    };
                    child.Visible = parent.Visible;
                    child.Position = parent.Position + parent.Basis * localOffset;
                    float spin = _scrollingProps.Count > 0 ? _cutsceneClock * 11f : 0f;
                    child.Rotation = new Vector3(parent.Rotation.X, parent.Rotation.Y, parent.Rotation.Z + spin);
                }
                else if (child.Position.DistanceSquaredTo(parent.Position) > 100000f || slot < 0)
                {
                    child.Position = parent.Position;
                }
            }
        }

        // Tick scrolling scenery props (hook 1 / hook 2).
        foreach (ScrollingPropState sp in _scrollingProps)
        {
            if (_scriptActors.TryGetValue(sp.ActorId, out Node3D? node) && GodotObject.IsInstanceValid(node))
            {
                sp.Offset += sp.StepPerSecond * dt;
                if (sp.StepPerSecond >= 0f)
                {
                    while (sp.Offset >= sp.Span) sp.Offset -= sp.Span;
                }
                else
                {
                    while (sp.Offset <= -sp.Span) sp.Offset += sp.Span;
                }
                node.Position = sp.Axis == 1
                    ? sp.Origin + new Vector3(0f, 0f, sp.Offset)
                    : sp.Origin + new Vector3(sp.Offset, 0f, 0f);
            }
        }

        // Tick twinkling starfield, drifting twilight clouds, and shooting star (hook 4 / hook 5).
        if (_starfieldActive && _starfieldOverlay is { Visible: true })
        {
            for (int si = 0; si < _starDots.Count; si++)
            {
                var st = _starDots[si];
                float twinkle = 0.55f + 0.45f * MathF.Sin(_cutsceneClock * st.Speed + st.Phase);
                st.Rect.Color = new Color(0.96f, 0.95f, 1.0f, st.BaseAlpha * twinkle);
            }
            for (int ci = 0; ci < _skyClouds.Count; ci++)
            {
                var cl = _skyClouds[ci];
                float x = (cl.BaseX + _cutsceneClock * cl.Speed) % 1.4f - 0.2f;
                cl.Rect.AnchorLeft = x;
                cl.Rect.AnchorRight = x + 0.36f;
            }
            if (_shootingStarRect is not null)
            {
                float cycle = _cutsceneClock % 4.5f;
                bool showStreak = _shootingStarActive && cycle < 0.75f;
                _shootingStarRect.Visible = showStreak;
                if (showStreak)
                {
                    float u = cycle / 0.75f;
                    float sx = 0.18f + u * 0.58f;
                    float sy = 0.12f + u * 0.24f;
                    _shootingStarRect.AnchorLeft = sx;
                    _shootingStarRect.AnchorRight = sx;
                    _shootingStarRect.AnchorTop = sy;
                    _shootingStarRect.AnchorBottom = sy;
                    float a = MathF.Sin(u * MathF.PI) * 0.92f;
                    _shootingStarRect.Color = new Color(1.0f, 0.96f, 0.84f, a);
                }
            }
        }

        // Tick centered opening title overlay (hook 39: 2s fade-in, 5s hold, 2s fade-out).
        if (_openingTitleDuration > 0f && _openingTitleOverlay is not null)
        {
            _openingTitleElapsed += dt;
            if (_openingTitleElapsed >= _openingTitleDuration)
            {
                _openingTitleOverlay.Visible = false;
                _openingTitleDuration = 0f;
            }
            else
            {
                float alpha = _openingTitleElapsed < 2f
                    ? _openingTitleElapsed / 2f
                    : (_openingTitleElapsed > _openingTitleDuration - 2f
                        ? (_openingTitleDuration - _openingTitleElapsed) / 2f
                        : 1f);
                _openingTitleOverlay.Modulate = new Color(1f, 1f, 1f, Math.Clamp(alpha, 0f, 1f));
                _openingTitleOverlay.Visible = true;
            }
        }

        // Tick camera keyframe track (hook 2082).
        ApplyCutsceneCamera(dt);

        // Tick auto-advance timer on scripted dialogue balloons.
        if (_eventVm is { WaitingForMessage: true } && _dialogueAutoAdvanceTimer > 0f)
        {
            _dialogueAutoAdvanceTimer -= dt;
            if (_dialogueAutoAdvanceTimer <= 0f)
                AdvanceEvent();
        }
    }

    private bool IsScriptWaitSatisfied(Wild3EventVm vm)
    {
        return vm.WaitMode switch
        {
            -1 => !_fadeActive,
            -2 or -6 => !IsActorTrackBusy(vm.WaitArg),
            -3 => _cameraTrack.EyeDuration <= 0f || _cameraTrack.EyeElapsed >= _cameraTrack.EyeDuration,
            -4 => _cameraTrack.TargetDuration <= 0f || _cameraTrack.TargetElapsed >= _cameraTrack.TargetDuration,
            -5 => true,
            _ => true,
        };
    }

    /// <summary>Ends the active scripted cutscene cleanly and hands off to Prologue Select (if prologue hub) or gameplay.</summary>
    public void FinishScriptCutscene()
    {
        _scriptCutsceneMode = false;
        _dialogueAutoAdvanceTimer = 0f;
        HandleScriptLetterbox(false);
        if (_screenOverlayRect is not null) _screenOverlayRect.Visible = false;
        _fadeActive = false;
        if (_fadeRect is not null) _fadeRect.Color = new Color(0f, 0f, 0f, 0f);
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_field is not null) _field.SetCameraScriptMode(false);
        if (_content.World.ValueCount > 500) _content.World[500] = 1;
        if (_content.World.CompletedPrologues == 0
            && string.Equals(StageName, "d50.bin", StringComparison.OrdinalIgnoreCase))
        {
            OpenPrologueSelect();
        }
    }

    private void HandleScriptActorAnimation(WildArmsActorAnimation anim)
    {
        Node3D? node = ResolveOrSpawnScriptActor(anim.Actor);
        if (node is null) return;
        bool walking = (anim.AnimationId & 0xFF) is 1 or 2;
        UpdateScriptActorMeshAnimation(anim.Actor, node, walking);
    }

    private void HandleScriptSceneTint(WildArmsSceneTint tint)
    {
        if (_field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky") is { Environment: { } env })
        {
            float r = Math.Clamp(tint.ToR / 4096f, 0.25f, 1.5f);
            float g = Math.Clamp(tint.ToG / 4096f, 0.25f, 1.5f);
            float b = Math.Clamp(tint.ToB / 4096f, 0.25f, 1.5f);
            env.AmbientLightEnergy = Math.Clamp((r + g + b) / 3f, 0.35f, 1.35f);
        }
    }

    private void HandleScriptScreenOverlay(WildArmsScreenOverlay overlay)
    {
        EnsureCutsceneOverlays();
        if (_screenOverlayRect is null) return;
        float alpha = Math.Clamp(overlay.Alpha / 255f, 0f, 0.65f);
        _screenOverlayRect.Visible = alpha > 0.01f;
        _screenOverlayRect.Color = new Color(0.10f, 0.06f, 0.03f, alpha);
    }

    private void HandleScriptPartyRoster(WildArmsPartyRoster roster)
    {
        if (roster.Slot0 >= 0 && roster.Slot0 < _content.World.Party.Count)
            _content.World.ActiveLeaderIndex = roster.Slot0;
    }

    private void HandleScriptWindowOpen(WildArmsWindow window)
    {
        _windowIsAnnouncement = window.Mode == 3 && window.Width >= 200 && window.Height >= 48;
        if (_dialoguePanel is null) return;
        if (_windowIsAnnouncement)
        {
            Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
            float sx = vp.X / 640f;
            float sy = vp.Y / 224f;
            _dialoguePanel.Position = new Vector2(Math.Clamp(window.X * sx, 24f, vp.X - 360f), Math.Clamp(window.Y * sy, 24f, vp.Y - 180f));
        }
    }

    private void HandleScriptEffect(WildArmsScriptEffect effect)
    {
        if (effect.Mode == 0 && effect.Id > 0 && _fadeRect is not null && !_fadeActive)
        {
            // Brief subtle screen pulse for scripted non-battle visual cues.
            _fadeFromColor = new Color(1f, 0.96f, 0.85f, 0.25f);
            _fadeToColor = new Color(1f, 0.96f, 0.85f, 0f);
            _fadeElapsed = 0f;
            _fadeDuration = 0.18f;
            _fadeActive = true;
        }
    }

    private void HandleScriptActorScale(int actorId, int sx, int sy, int sz)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        float fx = sx > 0 ? Math.Clamp(sx / 4096f, 0.1f, 4f) : 1f;
        float fy = sy > 0 ? Math.Clamp(sy / 4096f, 0.1f, 4f) : 1f;
        float fz = sz > 0 ? Math.Clamp(sz / 4096f, 0.1f, 4f) : 1f;
        node.Scale = new Vector3(fx, fy, fz);
    }

    private void HandleScriptActorTimedRotate(int actorId, int rotDelta, int frames)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        if (!_actorTracks.TryGetValue(actorId, out ActiveActorTrack? t))
        {
            t = new ActiveActorTrack { ActorId = actorId, Steps = [] };
            _actorTracks[actorId] = t;
        }
        t.RotStart = node.Rotation;
        t.RotEnd = node.Rotation + new Vector3(0f, rotDelta * Ps2RotToRad, 0f);
        t.RotElapsed = 0f;
        t.RotDuration = Math.Max(Ps2FrameSeconds, Math.Abs(frames) * Ps2FrameSeconds);
        t.Rotating = true;
        t.Finished = false;
    }

    private void HandleScriptActorSlide(int actorId, int dx, int dy, int dz, int frames)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        if (!_actorTracks.TryGetValue(actorId, out ActiveActorTrack? t))
        {
            t = new ActiveActorTrack { ActorId = actorId, Steps = [] };
            _actorTracks[actorId] = t;
        }
        t.MoveStart = node.Position;
        t.MoveEnd = node.Position + Ps2ToGodotPos(dx, dy, dz);
        t.MoveElapsed = 0f;
        t.MoveDuration = Math.Max(Ps2FrameSeconds, Math.Abs(frames) * Ps2FrameSeconds);
        t.FaceOnMove = false;
        t.Moving = true;
        t.Finished = false;
    }

    private void HandleScriptActorTint(int actorId, int r, int g, int b)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        Color tint = new(
            Math.Clamp(r / 4096f, 0.20f, 1.6f),
            Math.Clamp(g / 4096f, 0.20f, 1.6f),
            Math.Clamp(b / 4096f, 0.20f, 1.6f),
            1f);
        ApplyActorTintRecursive(node, tint);
    }

    private static void ApplyActorTintRecursive(Node node, Color tint)
    {
        if (node is MeshInstance3D mi && mi.Mesh is not null)
        {
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                Material? mat = mi.GetSurfaceOverrideMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s);
                if (mat is StandardMaterial3D std)
                {
                    if (mi.GetSurfaceOverrideMaterial(s) is null)
                    {
                        std = (StandardMaterial3D)std.Duplicate();
                        mi.SetSurfaceOverrideMaterial(s, std);
                    }
                    std.AlbedoColor = new Color(tint.R, tint.G, tint.B, std.AlbedoColor.A);
                }
            }
        }
        foreach (Node child in node.GetChildren())
            ApplyActorTintRecursive(child, tint);
    }

    private void HandleScriptActorAlpha(int actorId, int alpha)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is not null)
            node.Visible = alpha != 0;
    }

    private void HandleScriptControlLock(bool locked)
    {
        if (_field is not null)
        {
            _field.ControlEnabled = !locked;
            _field.EventControlledInput = locked;
        }
    }

    private void HandleScriptStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6)
    {
        if (hook == 4)
        {
            _starfieldActive = !_starfieldActive;
            EnsureStarfieldOverlay();
            if (_starfieldOverlay is not null) _starfieldOverlay.Visible = _starfieldActive;
            if (_starfieldActive) ApplyOpeningSkyPalette(true);
        }
        else if (hook == 5)
        {
            _shootingStarActive = !_shootingStarActive;
        }
        else if (hook == 3 && _field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky") is { Environment: { } env3 })
        {
            float r = Math.Clamp(a1 / 4096f, 0.25f, 1.5f);
            float g = Math.Clamp(a2 / 4096f, 0.25f, 1.5f);
            float b = Math.Clamp(a3 / 4096f, 0.25f, 1.5f);
            env3.AmbientLightColor = new Color(r, g, b);
        }
        else if (hook == 7 && _field is not null)
        {
            if (_arkGlowLight is null || !GodotObject.IsInstanceValid(_arkGlowLight))
            {
                _arkGlowLight = new OmniLight3D
                {
                    Name = "ArkCrateGlowLight",
                    LightColor = new Color(1.0f, 0.88f, 0.48f),
                    LightEnergy = 4.5f,
                    OmniRange = 420f,
                };
                _field.AddChild(_arkGlowLight);
            }
            _arkGlowLight.Position = Ps2ToGodotPos(a1, a2, a3) + new Vector3(0f, 28f, 0f);
            _arkGlowLight.Visible = true;
        }
        else if (hook is 8 or 10 && _arkGlowLight is not null && GodotObject.IsInstanceValid(_arkGlowLight))
        {
            float intensity = Math.Clamp(a2 / 1024f, 0.5f, 3.0f);
            _arkGlowLight.LightEnergy = 3.5f * intensity;
        }
        else if (hook == 39 && a1 == 35)
        {
            ShowCenteredOpeningTitle("WILD ARMS 3", "Prologue  —  New Runaway Express", 9f);
        }
    }

    private void EnsureStarfieldOverlay()
    {
        if (_starfieldOverlay is not null) return;
        _starfieldOverlay = new Control
        {
            Name = "CutsceneStarfieldOverlay",
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 0.72f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _starDots.Clear();
        _skyClouds.Clear();
        uint seed = 0x57413353u;
        for (int i = 0; i < 120; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            float rx = ((seed >> 8) & 0xFFFF) / 65535f;
            seed = seed * 1664525u + 1013904223u;
            float ry = ((seed >> 8) & 0xFFFF) / 65535f;
            seed = seed * 1664525u + 1013904223u;
            float sz = 1.6f + (((seed >> 8) & 0xFF) / 255f) * 2.4f;
            float baseA = (0.30f + (((seed >> 16) & 0xFF) / 255f) * 0.65f) * (1.0f - ry * 0.55f);
            float phase = (((seed >> 24) & 0xFF) / 255f) * MathF.Tau;
            float speed = 1.4f + (i % 5) * 0.55f;
            var dot = new ColorRect
            {
                AnchorLeft = rx,
                AnchorRight = rx,
                AnchorTop = ry,
                AnchorBottom = ry,
                OffsetRight = sz,
                OffsetBottom = sz,
                Color = new Color(0.96f, 0.95f, 1.0f, baseA),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _starfieldOverlay.AddChild(dot);
            _starDots.Add((dot, baseA, phase, speed));
        }
        // Soft feathered radial-gradient cloud wisps (never sharp-edged rectangles).
        var wispGrad = new Gradient();
        wispGrad.SetOffset(0, 0f);
        wispGrad.SetColor(0, new Color(0.62f, 0.36f, 0.34f, 0.22f));
        wispGrad.AddPoint(0.45f, new Color(0.42f, 0.24f, 0.28f, 0.10f));
        wispGrad.SetOffset(wispGrad.GetPointCount() - 1, 1f);
        wispGrad.SetColor(wispGrad.GetPointCount() - 1, new Color(0.20f, 0.12f, 0.20f, 0f));
        var wispTex = new GradientTexture2D
        {
            Gradient = wispGrad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0f),
            Width = 256,
            Height = 96,
        };
        for (int ci = 0; ci < 5; ci++)
        {
            float baseX = ci * 0.27f;
            float topY = 0.54f + (ci % 3) * 0.14f;
            var cloud = new TextureRect
            {
                Texture = wispTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                AnchorLeft = baseX,
                AnchorRight = baseX + 0.42f,
                AnchorTop = topY,
                AnchorBottom = topY + 0.22f,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _starfieldOverlay.AddChild(cloud);
            _skyClouds.Add((cloud, baseX, 0.012f + ci * 0.003f));
        }
        // Shooting star streak (active while hook 5 is enabled).
        _shootingStarRect = new ColorRect
        {
            OffsetRight = 64f,
            OffsetBottom = 2.5f,
            RotationDegrees = 22f,
            Color = new Color(1.0f, 0.96f, 0.84f, 0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _starfieldOverlay.AddChild(_shootingStarRect);
        AddChild(_starfieldOverlay);
        if (_fadeRect is not null) MoveChild(_fadeRect, GetChildCount() - 1);
        if (_openingTitleOverlay is not null)
            MoveChild(_openingTitleOverlay, GetChildCount() - 1);
    }

    private void ApplyOpeningSkyPalette(bool nightSkyActive)
    {
        if (_field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky")?.Environment?.Sky?.SkyMaterial is not ProceduralSkyMaterial skyMat)
            return;
        if (nightSkyActive)
        {
            skyMat.SkyTopColor = new Color(0.03f, 0.05f, 0.15f);
            skyMat.SkyHorizonColor = new Color(0.24f, 0.13f, 0.20f);
            skyMat.GroundHorizonColor = new Color(0.24f, 0.13f, 0.20f);
            skyMat.GroundBottomColor = new Color(0.04f, 0.03f, 0.08f);
            skyMat.SkyCurve = 0.26f;
            skyMat.GroundCurve = 0.26f;
        }
        else
        {
            skyMat.SkyTopColor = new Color(0.16f, 0.24f, 0.48f);
            skyMat.SkyHorizonColor = new Color(0.92f, 0.56f, 0.32f);
            skyMat.GroundHorizonColor = new Color(0.74f, 0.44f, 0.24f);
            skyMat.GroundBottomColor = new Color(0.36f, 0.24f, 0.14f);
            skyMat.SkyCurve = 0.15f;
            skyMat.GroundCurve = 0.02f;
        }
    }

    private void ShowCenteredOpeningTitle(string mainTitle, string subtitle, float durationSeconds)
    {
        if (_openingTitleOverlay is null)
        {
            _openingTitleOverlay = new CenterContainer
            {
                Name = "OpeningTitleOverlay",
                AnchorLeft = 0f,
                AnchorTop = 0f,
                AnchorRight = 1f,
                AnchorBottom = 1f,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
            var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            box.AddThemeConstantOverride("separation", 14);
            var titleLbl = new Label
            {
                Text = mainTitle,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            titleLbl.AddThemeFontSizeOverride("font_size", 56);
            titleLbl.AddThemeColorOverride("font_color", new Color(0.98f, 0.94f, 0.84f));
            titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.05f, 0.03f, 0.9f));
            titleLbl.AddThemeConstantOverride("outline_size", 6);
            var subLbl = new Label
            {
                Text = subtitle,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            subLbl.AddThemeFontSizeOverride("font_size", 24);
            subLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.78f, 0.45f));
            subLbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.05f, 0.03f, 0.85f));
            subLbl.AddThemeConstantOverride("outline_size", 4);
            box.AddChild(titleLbl);
            box.AddChild(subLbl);
            _openingTitleOverlay.AddChild(box);
            AddChild(_openingTitleOverlay);
            if (_fadeRect is not null) MoveChild(_fadeRect, GetChildCount() - 1);
        }
        _openingTitleElapsed = 0f;
        _openingTitleDuration = durationSeconds;
        if (_openingTitleOverlay is not null)
        {
            _openingTitleOverlay.Modulate = new Color(1f, 1f, 1f, 0f);
            _openingTitleOverlay.Visible = true;
        }
    }

    private void HandleScriptSubsystem(int subsystemId)
    {
        switch (subsystemId)
        {
            case 1:
                if (!CampMenuOpen) ToggleCampMenu();
                break;
            case 2:
                OpenShop();
                break;
        }
    }
}
