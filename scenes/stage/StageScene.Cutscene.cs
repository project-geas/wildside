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

        /// <summary>
        /// The points the path walks through, each with the time it is reached.
        ///
        /// SCUS_972.03 <c>0x00122700..0x00122860</c>: the retail's <c>act_path</c> handler does not
        /// move the actor as it reads the path -- it **appends a point** to the actor's own track
        /// (the point's pointer is stored at `gp-29980` and the count at `gp-29984` grows by nine
        /// points a path), and each point carries the time it is reached, which is the distance
        /// walked so far (`add.s $f12,$f1,$f0` at <c>0x001227E4</c>).  The actor is then walked along
        /// those points by the hook's tick, a segment at a time.
        /// </summary>
        public List<ActorTrackPoint> Points = [];

        /// <summary>The point the track is walking towards, and the one it came from.</summary>
        public int PointIndex;

        /// <summary>The time along the path the track has reached.</summary>
        public float TrackTime;
    }

    /// <summary>One point of an actor's path, with the time along the path it is reached.</summary>
    private readonly record struct ActorTrackPoint(Vector3 Position, float Time);

    /// <summary>
    /// The points an actor's path walks through, with the time along the path each is reached.
    ///
    /// SCUS_972.03 <c>0x00122700..0x00122860</c>: the retail's <c>act_path</c> handler appends the
    /// path's points to the actor's own track rather than moving the actor as it reads them, and
    /// each point carries the distance walked so far, which is its time along the path.
    /// </summary>
    public static IReadOnlyList<(Vector3 Position, float Time)> CollectActorTrackPointsForTest(
        IReadOnlyList<WildArmsPathStep> steps)
    {
        List<ActorTrackPoint> points = CollectActorTrackPoints(steps);
        var result = new List<(Vector3 Position, float Time)>(points.Count);
        foreach (ActorTrackPoint point in points) result.Add((point.Position, point.Time));
        return result;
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

        // a path of keys 6 (eye) and 8 (target): each key's beat is its time along the path, in frames
        public List<(float Frame, Vector3 At)> EyePath = [], TargetPath = [];
        public float EyePathClock, TargetPathClock;
        public readonly HashSet<int> PathKeysTaken = [];

        public bool IsInterpolating =>
            (EyeDuration > 0f && EyeElapsed < EyeDuration)
            || (TargetDuration > 0f && TargetElapsed < TargetDuration)
            || (FovDuration > 0f && FovElapsed < FovDuration)
            || EyePath.Count > 0 || TargetPath.Count > 0;

        /// <summary>Where a path stands <paramref name="clock"/> frames in, through its points on a Catmull-Rom curve.</summary>
        public static Vector3 OnPath(List<(float Frame, Vector3 At)> path, float clock)
        {
            if (clock <= path[0].Frame) return path[0].At;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                if (clock > path[i + 1].Frame) continue;
                float span = path[i + 1].Frame - path[i].Frame;
                float t = span > 0f ? (clock - path[i].Frame) / span : 1f;
                Vector3 before = path[Math.Max(0, i - 1)].At, after = path[Math.Min(path.Count - 1, i + 2)].At;
                return path[i].At.CubicInterpolate(path[i + 1].At, before, after, t);
            }
            return path[^1].At;
        }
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
    // each script NPC's animation frames, decoded from the model its definition's slot names
    private readonly Dictionary<Node3D, ArrayMesh[]> _scriptNpcFrames = new();
    private readonly Dictionary<int, int> _scriptActorAnimId = new();
    private readonly Dictionary<int, (int Speed, int Frame, bool OneShotClamp, float StartClock)> _hook2060AnimOverrides = new();
    private readonly Dictionary<int, List<StandardMaterial3D>> _stageTextureMaterials = new();

    /// <summary>Active Hook <c>2060</c> (<c>SCUS_972.03 0x001AA840</c>) animation speed override for <paramref name="actorId"/>, or <c>1000</c> when default.</summary>
    public int ActiveHook2060AnimSpeed(int actorId) =>
        _hook2060AnimOverrides.TryGetValue(actorId, out var ov) ? ov.Speed : 1000;
    private readonly Dictionary<int, ActiveActorTrack> _actorTracks = new();
    private readonly List<ScrollingPropState> _scrollingProps = [];
    private readonly List<(int Child, int Parent, int Slot)> _attachedActors = [];
    private readonly Dictionary<Node3D, Wild3ActorModel> _scriptNpcModels = [];

    private sealed class ActiveFacialBlit
    {
        public int ActorId;
        public required MeshInstance3D Mesh;
        public required Wild3DynamicTextureSlot Slot;
        public required Image?[] Tiles;
        public required Image BaseImage;
        public required Image WorkImage;
        public required ImageTexture LiveTexture;
        public int Sequence;
        public int FrameCounter;
        public int LastTile = -1;
    }
    private sealed class ActiveStagePaletteAnim
    {
        public Wild3StagePaletteAnim Anim;
        public int Width;
        public int Height;
        public byte[] RawIndices = [];
        public byte[] BaseLogicalPalette = [];
        public byte[] RgbaScratch = [];
        public Image WorkImage = null!;
        public ImageTexture LiveTexture = null!;
        public int[] LastSteps = [];
        public int FrameCounter;
    }

    private sealed class ActiveStageSpriteAnim
    {
        public Wild3SpriteAnimBank Bank = null!;
        public int TextureIndex;
        public Sprite3D? Billboard;
        public int FrameCounter;
        public int LastKeyIndex = -1;
        public bool IsPlacedFixture;
        public int ActorId = -1;
        public short Flag0 = -1;
        public short Flag1 = -1;
        public Vector3 BasePosition;
        public float PixelSize = 0.65f;
    }

    private readonly List<ActiveFacialBlit> _actorFacialBlits = [];
    private readonly List<ActiveStagePaletteAnim> _stagePaletteAnims = [];
    private readonly List<ActiveStageSpriteAnim> _stageSpriteAnims = [];

    /// <summary>Number of live <c>STG/STGMAP.BIN</c> block 18 (<c>0x00161EE0</c>) billboard sprite animation banks/fixtures active in the current room.</summary>
    public int ActiveStageSpriteAnimCount => _stageSpriteAnims.Count;

    /// <summary>Number of placed, visible <c>STG/STGMAP.BIN</c> block 18 3D stage sprite fixtures (torches, flames, braziers, sparkles) in the current room.</summary>
    public int ActiveVisibleStageSpriteFixtureCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _stageSpriteAnims.Count; i++)
                if (_stageSpriteAnims[i].IsPlacedFixture && _stageSpriteAnims[i].Billboard is { Visible: true } bb && GodotObject.IsInstanceValid(bb))
                    n++;
            return n;
        }
    }

    /// <summary>Returns the active facial expression sequence (<c>0..19</c>) currently driving <paramref name="actorId"/>, or <c>-1</c> if none.</summary>
    public int CurrentActorFacialSequence(int actorId)
    {
        int key = actorId == -100 ? 0 : actorId;
        for (int i = 0; i < _actorFacialBlits.Count; i++)
            if (_actorFacialBlits[i].ActorId == key || _actorFacialBlits[i].ActorId == actorId)
                return _actorFacialBlits[i].Sequence;
        return -1;
    }

    private void ClearStagePaletteAnimations()
    {
        _stagePaletteAnims.Clear();
        foreach (ActiveStageSpriteAnim sa in _stageSpriteAnims)
            if (sa.Billboard is not null && GodotObject.IsInstanceValid(sa.Billboard))
                sa.Billboard.QueueFree();
        _stageSpriteAnims.Clear();
    }

    private bool EvaluateStageSpriteFixtureFlags(short flag0, short flag1)
    {
        if (_content is null) return true;
        Wild3World world = _content.World;
        bool has0 = flag0 >= 0 && flag0 < world.ValueCount;
        bool has1 = flag1 >= 0 && flag1 < world.ValueCount;
        if (has0 && has1 && flag0 == flag1) return world[flag0] != 0;
        if (has0 && world[flag0] == 0) return false;
        if (has1 && world[flag1] != 0) return false;
        return true;
    }

    private void AttachStageSpriteAnimations(int sliceIndex, Godot.Collections.Dictionary? fieldTextures = null)
    {
        foreach (ActiveStageSpriteAnim sa in _stageSpriteAnims)
            if (sa.Billboard is not null && GodotObject.IsInstanceValid(sa.Billboard))
                sa.Billboard.QueueFree();
        _stageSpriteAnims.Clear();
        if (_map is null || sliceIndex < 0 || sliceIndex >= _map.Slices.Count) return;
        Wild3MapSlice slice = _map.Slices[sliceIndex];
        IReadOnlyList<Wild3SpriteAnimBank> banks = _map.StageSpriteAnimBanks(slice);
        if (banks.Count == 0) return;

        ImageTexture? ResolveTex(int texIdx)
        {
            if (texIdx < 0) return null;
            if (fieldTextures is not null && fieldTextures.TryGetValue($"stage_tex_{texIdx}", out Variant tv) && tv.AsGodotObject() is ImageTexture ft)
                return ft;
            return _content?.LoadSliceTexture(_map, sliceIndex, texIdx);
        }

        // Data-driven retail placement: match every room EventPoint whose Header[1] BehaviorId (+0x08) invokes
        // Block 18 (jal 0x00161EE0) in the active stage's MWo3 actor-behavior table (e.g. torches, flames, sparkles).
        int placedCount = 0;
        if (_eventImage is { } img && Stage is { Block18ActorBehaviors.Count: > 0 } stageMod && _eventPoints.Count > 0)
        {
            foreach (Wild3EventPoint point in _eventPoints)
            {
                if (point.Entry < 0 || point.Entry >= img.ActorDefinitions.Count) continue;
                Wild3StageActorDef def = img.ActorDefinitions[point.Entry];
                if (!stageMod.Block18ActorBehaviors.TryGetValue(def.BehaviorId, out int bankIdx)) continue;
                if (bankIdx < 0 || bankIdx >= banks.Count) bankIdx = 0;
                Wild3SpriteAnimBank bank = banks[bankIdx];
                int texIdx = _map.ResolveStageSpriteTextureIndex(slice, bank);
                ImageTexture? tex = ResolveTex(texIdx);
                if (tex is null) continue;
                const float pixelSize = 0.65f;
                (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> q0) = bank.SampleFrame(0, 0);
                Rect2 rect = q0.Count > 0
                    ? new Rect2(q0[0].U0, q0[0].V0, Math.Max(1, q0[0].U1 - q0[0].U0), Math.Max(1, q0[0].V1 - q0[0].V0))
                    : new Rect2(0, 0, tex.GetWidth(), tex.GetHeight());
                Vector3 basePos = Ps2ToGodotPos(point.X, point.Y, point.Z);
                float liftY = q0.Count > 0 ? (-q0[0].OffsetY - rect.Size.Y * 0.5f) * pixelSize : rect.Size.Y * 0.5f * pixelSize;
                bool activeNow = vis && EvaluateStageSpriteFixtureFlags(def.Flag0, def.Flag1);
                var billboard = new Sprite3D
                {
                    Name = $"StageBlk18Fixture_{point.Entry}_b{bankIdx}",
                    Texture = tex,
                    RegionEnabled = true,
                    RegionRect = rect,
                    PixelSize = pixelSize,
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    Shaded = false,
                    Transparent = true,
                    DoubleSided = true,
                    Position = basePos + new Vector3(0f, liftY, 0f),
                    Visible = activeNow,
                };
                if (_field is not null && GodotObject.IsInstanceValid(_field))
                    _field.AddChild(billboard);
                _stageSpriteAnims.Add(new ActiveStageSpriteAnim
                {
                    Bank = bank,
                    TextureIndex = texIdx,
                    Billboard = billboard,
                    FrameCounter = (point.Entry * 7) % 31, // subtle phase stagger across wall torches
                    LastKeyIndex = -1,
                    IsPlacedFixture = true,
                    ActorId = point.Entry,
                    Flag0 = def.Flag0,
                    Flag1 = def.Flag1,
                    BasePosition = basePos,
                    PixelSize = pixelSize,
                });
                placedCount++;
            }
        }

        // Preserve one standby ticker entry per slice bank when no EventPoint fixtures matched yet.
        if (placedCount == 0)
        {
            foreach (Wild3SpriteAnimBank bank in banks)
            {
                int texIdx = _map.ResolveStageSpriteTextureIndex(slice, bank);
                Sprite3D? billboard = null;
                if (ResolveTex(texIdx) is { } tex)
                {
                    (_, _, IReadOnlyList<Wild3SpriteAnimQuad> q0) = bank.SampleFrame(0, 0);
                    Rect2 rect = q0.Count > 0
                        ? new Rect2(q0[0].U0, q0[0].V0, Math.Max(1, q0[0].U1 - q0[0].U0), Math.Max(1, q0[0].V1 - q0[0].V0))
                        : new Rect2(0, 0, tex.GetWidth(), tex.GetHeight());
                    billboard = new Sprite3D
                    {
                        Name = $"StageBlk18Sprite_{_stageSpriteAnims.Count}",
                        Texture = tex,
                        RegionEnabled = true,
                        RegionRect = rect,
                        PixelSize = 0.65f,
                        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                        Shaded = false,
                        Transparent = true,
                        Visible = false,
                    };
                    if (_field is not null && GodotObject.IsInstanceValid(_field))
                        _field.AddChild(billboard);
                }
                _stageSpriteAnims.Add(new ActiveStageSpriteAnim
                {
                    Bank = bank,
                    TextureIndex = texIdx,
                    Billboard = billboard,
                    FrameCounter = 0,
                    LastKeyIndex = -1,
                });
            }
        }
    }

    private void TickStageSpriteAnimations()
    {
        for (int i = _stageSpriteAnims.Count - 1; i >= 0; i--)
        {
            ActiveStageSpriteAnim sa = _stageSpriteAnims[i];
            int frame = ++sa.FrameCounter;
            (bool vis, int keyIdx, IReadOnlyList<Wild3SpriteAnimQuad> quads) = sa.Bank.SampleFrame(0, frame);
            if (sa.Billboard is { } bb && GodotObject.IsInstanceValid(bb))
            {
                if (sa.IsPlacedFixture)
                    bb.Visible = vis && quads.Count > 0 && EvaluateStageSpriteFixtureFlags(sa.Flag0, sa.Flag1);
                if (keyIdx != sa.LastKeyIndex)
                {
                    sa.LastKeyIndex = keyIdx;
                    if (vis && quads.Count > 0)
                    {
                        Wild3SpriteAnimQuad q = quads[0];
                        float h = Math.Max(1, q.V1 - q.V0);
                        bb.RegionRect = new Rect2(q.U0, q.V0, Math.Max(1, q.U1 - q.U0), h);
                        if (sa.IsPlacedFixture)
                        {
                            float liftY = (-q.OffsetY - h * 0.5f) * sa.PixelSize;
                            bb.Position = sa.BasePosition + new Vector3(0f, liftY, 0f);
                        }
                    }
                }
            }
            else
            {
                sa.LastKeyIndex = keyIdx;
            }
        }
    }

    private void AttachStagePaletteAnimations(int sliceIndex, Godot.Collections.Dictionary fieldTextures)
    {
        _stagePaletteAnims.Clear();
        if (_map is null || sliceIndex < 0 || sliceIndex >= _map.Slices.Count) return;
        IReadOnlyList<Wild3StagePaletteAnim> anims = _map.StagePaletteAnimations(_map.Slices[sliceIndex]);
        if (anims.Count == 0) return;
        foreach (Wild3StagePaletteAnim anim in anims)
        {
            string key = $"stage_tex_{anim.TextureIndex}";
            if (!fieldTextures.TryGetValue(key, out Variant texVar) || texVar.AsGodotObject() is not ImageTexture liveTex)
                continue;
            if (!_map.TryReadStageTextureIndexed(sliceIndex, anim.TextureIndex, out int w, out int h, out byte[] raw, out byte[] basePal))
                continue;
            var scratch = new byte[w * h * 4];
            Wild3Map.RenderStagePaletteAnimFrame(raw, basePal, anim, 0, scratch);
            Image workImg = Image.CreateFromData(w, h, false, Image.Format.Rgba8, scratch);
            liveTex.Update(workImg);
            var lastSteps = new int[anim.Channels.Count];
            for (int c = 0; c < anim.Channels.Count; c++)
                lastSteps[c] = Wild3Map.SamplePaletteAnimChannel(anim.Channels[c], 0).StepIndex;
            _stagePaletteAnims.Add(new ActiveStagePaletteAnim
            {
                Anim = anim,
                Width = w,
                Height = h,
                RawIndices = raw,
                BaseLogicalPalette = basePal,
                RgbaScratch = scratch,
                WorkImage = workImg,
                LiveTexture = liveTex,
                LastSteps = lastSteps,
                FrameCounter = 0,
            });
        }
    }

    private void TickStagePaletteAnimations()
    {
        for (int i = _stagePaletteAnims.Count - 1; i >= 0; i--)
        {
            ActiveStagePaletteAnim pa = _stagePaletteAnims[i];
            if (!GodotObject.IsInstanceValid(pa.LiveTexture)) { _stagePaletteAnims.RemoveAt(i); continue; }
            int frame = ++pa.FrameCounter;
            bool changed = false;
            for (int c = 0; c < pa.Anim.Channels.Count; c++)
            {
                int step = Wild3Map.SamplePaletteAnimChannel(pa.Anim.Channels[c], frame).StepIndex;
                if (step != pa.LastSteps[c])
                {
                    pa.LastSteps[c] = step;
                    changed = true;
                }
            }
            if (!changed) continue;
            Wild3Map.RenderStagePaletteAnimFrame(pa.RawIndices, pa.BaseLogicalPalette, pa.Anim, frame, pa.RgbaScratch);
            pa.WorkImage.SetData(pa.Width, pa.Height, false, Image.Format.Rgba8, pa.RgbaScratch);
            pa.LiveTexture.Update(pa.WorkImage);
        }
    }

    /// <summary>Number of live 60Hz <c>STG/STGMAP.BIN</c> block 20 stage palette-cycling textures active in the current room.</summary>
    public int ActiveStagePaletteAnimCount => _stagePaletteAnims.Count;
    public int ActiveFacialBlitCount => _actorFacialBlits.Count;
    private readonly Dictionary<int, Color> _actorLight = [];

    /// <summary>The level every character's own light is multiplied by (stage hook 2029, 2048 the plain level).</summary>
    private Color _actorLevel = Colors.White;

    /// <summary>Draws every character again with its own light times the level.</summary>
    private void RelightActors()
    {
        var done = new HashSet<Node3D>();
        foreach (KeyValuePair<int, Node3D> kv in _scriptActors)
        {
            if (!GodotObject.IsInstanceValid(kv.Value) || !done.Add(kv.Value)) continue;
            Color own = _actorLight.TryGetValue(kv.Key, out Color held) ? held
                : kv.Key == -100 && _actorLight.TryGetValue(0, out Color first) ? first : Colors.White;
            LightActor(kv.Value, own * _actorLevel);
        }
    }

    private readonly Dictionary<(Material, Color), BaseMaterial3D> _litMaterials = [];

    /// <summary>Draws every mesh of an actor with its colour scaled by the actor's light.</summary>
    private void LightActor(Node3D actor, Color light)
    {
        foreach (Node child in actor.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mi || mi.Mesh is null) continue;
            if (mi.Mesh.GetSurfaceCount() == 1 && mi.Mesh.SurfaceGetMaterial(0) is BaseMaterial3D one)
            {
                // a character swaps its posed frame every few frames: its one material is held across the swap
                mi.MaterialOverride = Lit(one);
                continue;
            }
            for (int surface = 0; surface < mi.Mesh.GetSurfaceCount(); surface++)
                if (mi.Mesh.SurfaceGetMaterial(surface) is BaseMaterial3D own)
                    mi.SetSurfaceOverrideMaterial(surface, Lit(own));
        }

        BaseMaterial3D Lit(BaseMaterial3D own)
        {
            if (_litMaterials.TryGetValue((own, light), out BaseMaterial3D? kept)) return kept;
            var lit = (BaseMaterial3D)own.Duplicate();
            lit.AlbedoColor = new Color(own.AlbedoColor.R * light.R, own.AlbedoColor.G * light.G, own.AlbedoColor.B * light.B, own.AlbedoColor.A);
            _litMaterials[(own, light)] = lit;
            return lit;
        }
    }
    private readonly ActiveCameraTrack _cameraTrack = new();
    private IReadOnlyList<WildArmsCameraKeyframe>? _savedBeatKeyframes;
    private int _savedBeatNextIndex;
    private Control? _openingTitleOverlay;
    private float _openingTitleElapsed;
    private float _openingTitleDuration;
    private Control? _cloudOverlay;
    private bool _cloudsActive;
    private IReadOnlyList<Wild3PictureSheet>? _slicePictures;
    private int _slicePicturesOf = -1;
    private OmniLight3D? _arkGlowLight;
    private readonly List<(TextureRect Rect, float Speed)> _cloudLayers = [];
    private CanvasLayer? _skyBackdrop;

    /// <summary>The storm's three bands, lit as the retail longplay shows them: olive, blue grey and dark olive.</summary>
    private static readonly Color[] CloudTints =
    [
        new(0.40f, 0.38f, 0.17f, 1f), new(0.24f, 0.26f, 0.28f, 1f), new(0.26f, 0.26f, 0.12f, 1f),
    ];

    private int _cutsceneBeat;
    private float _cutsceneClock;
    private bool _scriptCutsceneMode;
    private float _dialogueAutoAdvanceTimer;
    private int[]? _dialoguePageHolds;
    private bool _windowIsAnnouncement;
    // the open window is the parchment window by its own style, so its lines are drawn in it even with no speaker
    private bool _windowFramed;

    /// <summary>Where a notice window's lines start: 12 and 14 in from its corner, or null with no notice window.</summary>
    private Vector2? _announcementTextAt;
    private Rect2? _captionBox;
    private ColorRect? _captionFill;


    // Screen fade interpolation state driven by 0x0F FADE.
    private bool _fadeActive;

    /// <summary>
    /// The script's additive fades (blend mode 1, such as the storm's lightning) add their value to the picture, as the
    /// console does; they are drawn on their own rectangle with an additive blend, apart from the darkening fades.
    /// </summary>
    private ColorRect? _flashRect;
    private Color _flashFrom, _flashTo;
    private float _flashElapsed, _flashDuration;
    private bool _flashActive;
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
        _scriptNpcFrames.Clear();
        _scriptActorAnimId.Clear();
        _hook2060AnimOverrides.Clear();
        _stageTextureMaterials.Clear();
        _scriptNpcModels.Clear();
        _actorFacialBlits.Clear();
        _actorLight.Clear();
        _actorLevel = Colors.White;
        _litMaterials.Clear();
        if (_field is not null && GodotObject.IsInstanceValid(_field) && _field.Actors.TryGetValue("0", out Node3D? playerLit) && GodotObject.IsInstanceValid(playerLit))
            foreach (Node child in playerLit.FindChildren("*", "MeshInstance3D", true, false))
                if (child is MeshInstance3D mi) mi.MaterialOverride = null;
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
        _placeName?.QueueFree();
        _placeName = null;
        _cloudsActive = false;
        SetSkyBackdrop(-1);
        FieldSkyBrightness = 1f;
        if (_skyBackdrop?.GetChildOrNull<TextureRect>(0) is { } skyPicture) skyPicture.SelfModulate = Colors.White;
        if (_field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky")?.Environment is { } skyEnv) skyEnv.BackgroundEnergyMultiplier = 1f;
        if (_arkGlowLight is not null && GodotObject.IsInstanceValid(_arkGlowLight)) { _arkGlowLight.QueueFree(); _arkGlowLight = null; }
        if (_cloudOverlay is not null) _cloudOverlay.Visible = false;

    }

    private void WireCutsceneHostEvents(Wild3Host host)
    {
        host.ActorVisibilityRequested += HandleScriptActorVisible;
        host.ActorShadowRequested += HandleScriptActorShadow;
        host.ActorPlaceRequested += HandleScriptActorPlace;
        host.ActorTrackRequested += HandleScriptActorTrack;
        host.ActorLookRequested += HandleScriptActorLook;
        host.ActorFaceRequested += HandleScriptActorFace;
        host.ActorExpressionRequested += HandleScriptActorExpression;
        host.ActorAttachRequested += HandleScriptActorAttach;
        host.ActorScaleRequested += HandleScriptActorScale;
        host.ActorTimedRotateRequested += HandleScriptActorTimedRotate;
        host.ActorSlideRequested += HandleScriptActorSlide;
        host.ActorAlphaRequested += HandleScriptActorAlpha;
        host.ActorTintRequested += HandleScriptActorTint;
        host.ActorTextureRequested += HandleScriptActorTexture;
        host.FieldBrightnessRequested += HandleScriptFieldBrightness;
        host.PlayerControlLockRequested += HandleScriptControlLock;
        host.StageHookInvoked += HandleScriptStageHook;
        host.ScriptedFieldGemRequested += CollectScriptedFieldGem;
        host.ScrollingPropRequested += HandleScriptScrollingProp;
        host.CameraTrackRequested += HandleScriptCameraTrack;
        host.CameraPointRequested += HandleScriptCameraPoint;
        host.FadeRequested += HandleScriptFade;
        host.CutsceneBeatChanged += HandleScriptBeatChanged;
        host.LetterboxRequested += HandleScriptLetterbox;
        host.ActorAnimationRequested += HandleScriptActorAnimation;
        host.SceneTintRequested += HandleScriptSceneTint;
        host.StageFogRequested += HandleScriptStageFog;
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
            _windowFramed = false;
            _announcementTextAt = null;
        };
    }

    /// <summary>
    /// The console's world has Y down; turning it half round about X (Y and Z both negated) stands it up without
    /// mirroring it, so the field reads left to right as the longplay shows it.
    /// </summary>
    private static Vector3 Ps2ToGodotPos(int x, int y, int z) => new(x, -y, -z);

    private static Vector3 Ps2ToGodotRot(int rx, int ry, int rz) =>
        new(rx * Ps2RotToRad, -ry * Ps2RotToRad, -rz * Ps2RotToRad);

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
                int leader = actorId == 0 ? ActiveDrifterIndex() : 0;
                AttachDrifterFacialBlitter(0, leader, p0);
                return p0;
            }
            return null;
        }
        if (actorId is -101 or -102 or -103)
        {
            int partyIndex = -(actorId + 100); // 1, 2, 3
            Node3D drifterNode = SpawnScriptPartyDrifter(partyIndex);
            _scriptActors[actorId] = drifterNode;
            AttachDrifterFacialBlitter(actorId, partyIndex, drifterNode);
            return drifterNode;
        }

        // Stage-defined NPC or dynamic StageModel prop from Header[1] ActorDefinitions.
        if (_eventImage is not null && actorId >= 0 && actorId < _eventImage.ActorDefinitions.Count)
        {
            Wild3StageActorDef def = _eventImage.ActorDefinitions[actorId];
            if (def.IsCharacter)
            {
                // a slot whose pool model is rigid (an empty skeleton) carries its geometry as a stage prop
                Node3D? npc = SpawnScriptNpc(actorId, def.ModelSlot) ?? SpawnScriptStageProp(actorId, def.ModelSlot);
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
            root.AddChild(new MeshInstance3D
            {
                Name = "NpcGroundShadow",
                Mesh = new QuadMesh { Size = new Vector2(28f, 28f), Orientation = PlaneMesh.OrientationEnum.Y },
                Position = new Vector3(0f, 0.45f, 0f),
                MaterialOverride = GetSoftShadowMaterial(),
            });
        }
        _field!.AddChild(root);
        return root;
    }

    private Node3D? SpawnScriptNpc(int actorId, short modelSlot)
    {
        if (_map is null || _field is null || StageSlice < 0 || StageSlice >= _map.Slices.Count) return null;
        if (_map.ActorModel(_map.Slices[StageSlice], modelSlot) is not { } model) return null;
        ArrayMesh[] frames = _content.LoadSliceNpcFrames(_map, StageSlice, model.DrawSection, model.SkeletonSection, model.MeshSection, model.AnimationSection, model.TextureIndex, model.TextureSlots);
        if (frames.Length == 0) return null;
        Aabb nb = frames[0].GetAabb();
        if (nb.Size.Y < 1f) return null;
        Vector3 nc = nb.GetCenter();
        var root = new Node3D { Name = $"ScriptNpc_{actorId}", Visible = true };
        var npcMesh = new MeshInstance3D
        {
            Name = "NpcMesh",
            Mesh = frames[0],
            Position = new Vector3(-nc.X, -nb.Position.Y, -nc.Z),
        };
        ApplySliceCharacterLightTint(npcMesh, isObject: true);
        root.AddChild(npcMesh);
        float shSize = Math.Clamp(MathF.Max(nb.Size.X, nb.Size.Z) * 0.9f, 20f, 52f);
        bool shVis = _eventVm is null || !_eventVm.HasActorShadowFlag(actorId);
        root.AddChild(new MeshInstance3D
        {
            Name = "NpcGroundShadow",
            Mesh = new QuadMesh { Size = new Vector2(shSize, shSize), Orientation = PlaneMesh.OrientationEnum.Y },
            Position = new Vector3(0f, 0.45f, 0f),
            MaterialOverride = GetSoftShadowMaterial(),
            Visible = shVis,
        });
        _field.AddChild(root);
        _scriptNpcFrames[root] = frames;
        _scriptNpcModels[root] = model;
        AttachNpcFacialBlitter(actorId, npcMesh, model);
        return root;
    }

    private void AttachNpcFacialBlitter(int actorId, MeshInstance3D npcMesh, Wild3ActorModel model)
    {
        if (_map is null || _eventImage is null || StageSlice < 0 || StageSlice >= _map.Slices.Count) return;
        if (actorId < 0 || actorId >= _eventImage.ActorDefinitions.Count) return;
        short dynSlot = _eventImage.ActorDefinitions[actorId].DynamicTexSlot;
        if (dynSlot < 0) return;
        IReadOnlyList<Wild3DynamicTextureSlot> slots = _map.DynamicTextureSlots(_map.Slices[StageSlice]);
        Wild3DynamicTextureSlot? found = null;
        for (int i = 0; i < slots.Count; i++) if (slots[i].SlotIndex == dynSlot) { found = slots[i]; break; }
        if (found is null || npcMesh.Mesh is not { } mesh || mesh.GetSurfaceCount() == 0) return;
        StandardMaterial3D? srcMat = npcMesh.GetSurfaceOverrideMaterial(0) as StandardMaterial3D ?? mesh.SurfaceGetMaterial(0) as StandardMaterial3D;
        if (srcMat?.AlbedoTexture?.GetImage() is not { } srcImg) return;
        Image baseImg = (Image)srcImg.Duplicate();
        if (baseImg.GetFormat() != Image.Format.Rgba8) baseImg.Convert(Image.Format.Rgba8);
        if (baseImg.GetWidth() < 64 || baseImg.GetHeight() < 64) return;
        Image?[] tiles = _content.LoadSliceDynamicTextureTiles(_map, StageSlice, dynSlot, Math.Max(0, model.TextureIndex));
        if (tiles.Length == 0 || tiles[0] is null) return;
        Image workImg = (Image)baseImg.Duplicate();
        var liveTex = ImageTexture.CreateFromImage(workImg);
        if (srcMat.Duplicate() is not StandardMaterial3D liveMat) return;
        liveMat.AlbedoTexture = liveTex;
        npcMesh.SetSurfaceOverrideMaterial(0, liveMat);
        _actorFacialBlits.Add(new ActiveFacialBlit
        {
            ActorId = actorId,
            Mesh = npcMesh,
            Slot = found,
            Tiles = tiles,
            BaseImage = baseImg,
            WorkImage = workImg,
            LiveTexture = liveTex,
            Sequence = 0,
            FrameCounter = 0,
        });
    }

    private void AttachDrifterFacialBlitter(int actorId, int drifterIndex, Node3D root, bool replaceExisting = false)
    {
        if (_content.Executable?.DrifterFacialTimeline is not { } timeline) return;
        MeshInstance3D? mi = root.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh")
            ?? root.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh");
        if (mi is null) return;
        for (int i = _actorFacialBlits.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_actorFacialBlits[i].Mesh, mi))
            {
                if (!replaceExisting) return;
                _actorFacialBlits.RemoveAt(i);
            }
        }
        Image?[] tiles = _content.LoadDrifterFacialTiles(drifterIndex);
        if (tiles.Length == 0 || tiles[0] is null) return;
        if (_content.LoadDrifterTexture(drifterIndex)?.GetImage() is not { } srcImg) return;
        Image baseImg = (Image)srcImg.Duplicate();
        if (baseImg.GetFormat() != Image.Format.Rgba8) baseImg.Convert(Image.Format.Rgba8);
        if (baseImg.GetWidth() < 64 || baseImg.GetHeight() < 64) return;
        Image workImg = (Image)baseImg.Duplicate();
        var liveTex = ImageTexture.CreateFromImage(workImg);
        var liveMat = new StandardMaterial3D
        {
            AlbedoTexture = liveTex,
            Roughness = 0.85f,
            Metallic = 0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.35f,
        };
        mi.SetSurfaceOverrideMaterial(0, liveMat);
        _actorFacialBlits.Add(new ActiveFacialBlit
        {
            ActorId = actorId,
            Mesh = mi,
            Slot = timeline,
            Tiles = tiles,
            BaseImage = baseImg,
            WorkImage = workImg,
            LiveTexture = liveTex,
            Sequence = 0,
            FrameCounter = 0,
        });
    }

    private void HandleScriptActorExpression(int actorId, int expressionSequence)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        int lookupId = actorId == -100 ? 0 : actorId;
        int seq = Math.Clamp(expressionSequence, 0, 19);
        for (int i = 0; i < _actorFacialBlits.Count; i++)
        {
            ActiveFacialBlit fb = _actorFacialBlits[i];
            if (fb.ActorId == lookupId || fb.ActorId == actorId)
            {
                fb.Sequence = seq;
                fb.FrameCounter = 0;
                fb.LastTile = -1;
                return;
            }
        }
    }

    private void TickIdleStageNpcAnimations()
    {
        if (_scriptActors.Count == 0 || _scriptNpcFrames.Count == 0) return;
        foreach (KeyValuePair<int, Node3D> kv in _scriptActors)
        {
            if (_actorTracks.ContainsKey(kv.Key)) continue;
            if (!GodotObject.IsInstanceValid(kv.Value) || !kv.Value.Visible) continue;
            if (_scriptNpcFrames.ContainsKey(kv.Value))
                UpdateScriptActorMeshAnimation(kv.Key, kv.Value, walking: false);
        }
    }

    private void TickActorFacialBlits()
    {
        for (int i = _actorFacialBlits.Count - 1; i >= 0; i--)
        {
            ActiveFacialBlit fb = _actorFacialBlits[i];
            if (!GodotObject.IsInstanceValid(fb.Mesh)) { _actorFacialBlits.RemoveAt(i); continue; }
            ushort tile = Wild3Map.SampleDynamicTextureTile(fb.Slot, fb.Sequence, fb.FrameCounter++);
            if (tile == fb.LastTile || tile >= fb.Tiles.Length || fb.Tiles[tile] is not { } tileImg) continue;
            fb.LastTile = tile;
            fb.WorkImage.BlitRect(tileImg, new Rect2I(0, 0, 64, 64), Vector2I.Zero);
            fb.LiveTexture.Update(fb.WorkImage);
        }
    }

    /// <summary>
    /// Stands the room's own objects before its scripts run: each point of block 2 whose definition is a pool model puts
    /// that model there, turned by the point's heading. Room 7's north door leaf (entry 54, slot 3) hangs on its hinge at
    /// (350, -70, 565), the dark doorway behind it (entry 424) and the west door (entry 53, turned 1024) stand so, as the
    /// longplay shows them at 577 s. A script that names the entry later moves the same object.
    /// </summary>
    private void StandRoomObjects()
    {
        if (_eventImage is not { } image) return;
        foreach (Wild3EventPoint point in _eventPoints)
        {
            if (point.Entry < 0 || point.Entry >= image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = image.ActorDefinitions[point.Entry];
            if (!def.IsStageModel || def.ModelSlot < 0) continue;
            Wild3ResolvedStageActorState state = def.ResolveRetailActorState(
                point,
                flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            var spawned = ResolveOrSpawnScriptActor(point.Entry);
            if (spawned is not { } node) continue;
            node.Visible = state.Visible;
            node.Position = Ps2ToGodotPos(state.X, state.Y, state.Z);
            node.Rotation = Ps2ToGodotRot(state.RotX, state.RotY, state.RotZ);
        }
        AttachStageSpriteAnimations(StageSlice);
    }

    private Node3D? SpawnScriptStageProp(int actorId, short modelSlot)
    {
        if (_map is null || _field is null || StageSlice < 0 || StageSlice >= _map.Slices.Count || modelSlot < 0) return null;
        IReadOnlyList<Wild3StageModel> sms = _map.StageModels(_map.Slices[StageSlice]);
        // an actor's slot names the slice's pool model past the models every slice shares, as for characters
        int modelIndex = -1;
        for (int i = 0; i < sms.Count; i++)
            if (sms[i].PoolModel == Wild3Map.SharedPoolModels + modelSlot) { modelIndex = i; break; }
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

    private void HandleScriptActorShadow(int actorId, bool shadowBitSet)
    {
        if (ResolveOrSpawnScriptActor(actorId) is not { } node) return;
        // SCUS_972.03 0x001BBA30 (Hook 2148): bit 0x4000 hides/suppresses actor ground shadow when V[2] != 0 and restores it when V[2] == 0.
        bool visible = !shadowBitSet;
        if (node.GetNodeOrNull<MeshInstance3D>("NpcGroundShadow") is { } npcSh) npcSh.Visible = visible;
        if (node.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/DrifterGroundShadow") is { } drSh) drSh.Visible = visible;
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
        // (-1, -1, -1) is no place: the actor stays where it stands. Room 7's script shows actor 0 that way after the
        // warp has stood her at the north door (328, -70, 525), where the longplay's field opens on her (577 s)
        if ((placement.X, placement.Y, placement.Z) != (-1, -1, -1))
            node.Position = Ps2ToGodotPos(placement.X, placement.Y, placement.Z);
        node.Rotation = Ps2ToGodotRot(placement.RotX, placement.RotY, placement.RotZ);
    }

    private void HandleScriptActorTrack(WildArmsActorTrack track)
    {
        if (!_scriptCutsceneMode && (track.Actor == 0 || track.Actor == -100)) return;
        Node3D? node = ResolveOrSpawnScriptActor(track.Actor);
        var active = new ActiveActorTrack
        {
            ActorId = track.Actor,
            Steps = track.Steps,
            Index = 0,
        };
        // SCUS_972.03 0x00122700..0x00122860: the retail's act_path handler appends the path's
        // points to the actor's own track rather than moving the actor as it reads them, and each
        // point carries the time it is reached -- the distance walked so far.  The points are
        // collected here so the track can be walked a segment at a time, as the retail's hook
        // 2136 tick does.
        active.Points = CollectActorTrackPoints(track.Steps);
        _actorTracks[track.Actor] = active;
        AdvanceActorTrack(active, 0f);
    }

    /// <summary>
    /// The points an actor's path walks through, each with the time along the path it is reached.
    /// </summary>
    /// <remarks>
    /// The retail's <c>act_path</c> handler (<c>SCUS_972.03 0x00122700..0x00122860</c>) reads the
    /// path's steps and appends each move's destination to the actor's own track, with the running
    /// time being the distance walked so far.  The points are collected here in the same order so
    /// that the track can be walked point to point.
    /// </remarks>
    private static List<ActorTrackPoint> CollectActorTrackPoints(IReadOnlyList<WildArmsPathStep> steps)
    {
        var points = new List<ActorTrackPoint>();
        float time = 0f;
        Vector3 previous = Vector3.Zero;
        bool havePrevious = false;
        foreach (WildArmsPathStep step in steps)
        {
            Vector3 destination;
            float duration;
            switch (step.Kind)
            {
                case WildArmsPathStepKind.Move:
                    destination = new(step.A, step.B, step.C);
                    duration = Math.Abs(step.D) * Ps2FrameSeconds;
                    break;
                case WildArmsPathStepKind.MoveAtSpeed:
                    destination = new(step.A, step.B, step.C);
                    duration = 0f;
                    break;
                case WildArmsPathStepKind.Waypoint:
                    destination = new(step.A, step.B, step.C);
                    duration = 0f;
                    break;
                default:
                    continue;
            }
            if (!havePrevious)
            {
                previous = destination;
                havePrevious = true;
                time = 0f;
                points.Add(new ActorTrackPoint(destination, time));
                continue;
            }
            // The retail times each point by the distance walked so far.
            time += (destination - previous).Length();
            previous = destination;
            points.Add(new ActorTrackPoint(destination, time));
        }
        return points;
    }

    private void HandleScriptActorFace(int actorId, int direction)
    {
        if (!ScriptCutsceneActive && (actorId == 0 || actorId == -100)) return;
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        node.Rotation = new Vector3(node.Rotation.X, -direction * Ps2RotToRad, node.Rotation.Z);
    }

    private void HandleScriptActorLook(int actorId, int targetActorId)
    {
        // SCUS_972.03 0x00176E60..0x00177094: opcode 0x20 copies target's exact 3D position and rotation onto actor.
        Node3D? a = ResolveOrSpawnScriptActor(actorId);
        Node3D? b = ResolveOrSpawnScriptActor(targetActorId);
        if (a is null || b is null) return;
        a.Position = b.Position;
        a.Rotation = b.Rotation;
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
        _cameraTrack.EyePath = [];
        _cameraTrack.TargetPath = [];
        _cameraTrack.PathKeysTaken.Clear();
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
        _scriptFadeCount++;
        if (_fadeRect is null) return;
        float fromAvg = (fade.FromR + fade.FromG + fade.FromB) / (3f * 255f);
        float toAvg = (fade.ToR + fade.ToG + fade.ToB) / (3f * 255f);
        // blend mode 1 takes its colour off the screen: slice 910 opens the boxcar with a fade from 255 to 0 in this
        // mode beside a fade in from black, and the longplay shows the car coming up out of the dark, never a flash
        bool isAdditive = fade.BlendMode == 1;
        int delta = Math.Max(Math.Abs(fade.ToR - fade.FromR), Math.Max(Math.Abs(fade.ToG - fade.FromG), Math.Abs(fade.ToB - fade.FromB)));
        int step = fade.Frames;
        int frameCount = (delta == 0 || step == 0 || step >= 255) ? 0 : Math.Max(1, (delta + step - 1) / step);
        if (isAdditive)
        {
            if (_flashRect is null)
            {
                _flashRect = new ColorRect
                {
                    Name = "ScriptFlash",
                    AnchorRight = 1,
                    AnchorBottom = 1,
                    Color = Colors.Black,
                    Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Sub },
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                _fadeRect.AddSibling(_flashRect);
            }
            // the subtracting fade runs beside the darkening one, as the console runs both at once
            _flashFrom = new Color(fade.FromR / 255f, fade.FromG / 255f, fade.FromB / 255f, 1f);
            _flashTo = new Color(fade.ToR / 255f, fade.ToG / 255f, fade.ToB / 255f, 1f);
            _flashElapsed = 0f;
            _flashDuration = frameCount * Ps2FrameSeconds;
            _flashActive = _flashDuration > 0f;
            _flashRect.Color = _flashActive ? _flashFrom : _flashTo;
            return;
        }
        _fadeFromColor = new Color(0f, 0f, 0f, Math.Clamp(fromAvg, 0f, 1f));
        _fadeToColor = new Color(0f, 0f, 0f, Math.Clamp(toAvg, 0f, 1f));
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
            if (_cameraTrack.PathKeysTaken.Contains(_cameraTrack.NextIndex - 1)) continue;
            float dur = kf.Duration > 0 ? kf.Duration * Ps2FrameSeconds : 0f;
            switch (kf.Type)
            {
                case 6: // the eye's path: this key and the 6s after it, up to the next eye key of another kind
                case 8: // the target's path, of 8s
                {
                    var path = new List<(float Frame, Vector3 At)>();
                    for (int k = _cameraTrack.NextIndex - 1; k < _cameraTrack.Keyframes.Count; k++)
                    {
                        WildArmsCameraKeyframe point = _cameraTrack.Keyframes[k];
                        if (point.Type == kf.Type)
                        {
                            path.Add((point.Beat - kf.Beat, Ps2ToGodotPos(point.X, point.Y, point.Z)));
                            _cameraTrack.PathKeysTaken.Add(k);
                        }
                        // an eye path ends at the next eye set (1) or eased move (7); a target path at 2 or 9
                        else if (kf.Type == 6 ? point.Type is 1 or 7 : point.Type is 2 or 9) break;
                    }
                    if (kf.Type == 6)
                    {
                        _cameraTrack.EyePath = path;
                        _cameraTrack.EyePathClock = 0f;
                        _cameraTrack.EyeCurrent = path[0].At;
                        _cameraTrack.EyeDuration = 0f;
                        _cameraTrack.HasEye = true;
                    }
                    else
                    {
                        _cameraTrack.TargetPath = path;
                        _cameraTrack.TargetPathClock = 0f;
                        _cameraTrack.TargetCurrent = path[0].At;
                        _cameraTrack.TargetDuration = 0f;
                        _cameraTrack.HasTarget = true;
                    }
                    break;
                }
                case 7: // the eye eases to a point over the key's frames
                    _cameraTrack.EyePath = [];
                    _cameraTrack.EyeStart = _cameraTrack.EyeCurrent;
                    _cameraTrack.EyeEnd = Ps2ToGodotPos(kf.X, kf.Y, kf.Z);
                    _cameraTrack.EyeElapsed = 0f;
                    _cameraTrack.EyeDuration = _cameraTrack.HasEye ? dur : 0f;
                    if (!_cameraTrack.HasEye) _cameraTrack.EyeCurrent = _cameraTrack.EyeEnd;
                    _cameraTrack.HasEye = true;
                    break;
                case 9: // the target eases to a point
                    _cameraTrack.TargetPath = [];
                    _cameraTrack.TargetStart = _cameraTrack.TargetCurrent;
                    _cameraTrack.TargetEnd = Ps2ToGodotPos(kf.X, kf.Y, kf.Z);
                    _cameraTrack.TargetElapsed = 0f;
                    _cameraTrack.TargetDuration = _cameraTrack.HasTarget ? dur : 0f;
                    if (!_cameraTrack.HasTarget) _cameraTrack.TargetCurrent = _cameraTrack.TargetEnd;
                    _cameraTrack.HasTarget = true;
                    break;
                case 1: // Eye position
                {
                    _cameraTrack.EyePath = [];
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
                    _cameraTrack.TargetPath = [];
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
                    _cameraTrack.RollCurrent = -kf.Z * Ps2RotToRad;
                    break;
                case 4: // FOV
                {
                    // the key holds the picture's horizontal angle in hundredths of a degree; the camera takes the
                    // vertical angle of the 4:3 picture, which frames Boot Hill's close-ups as tight as retail's
                    float across = Math.Clamp(kf.X / 100f, 20f, 88f) * Mathf.Pi / 180f;
                    float fov = 2f * Mathf.Atan(Mathf.Tan(across / 2f) * 3f / 4f) * 180f / Mathf.Pi;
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
        if (_cameraTrack.EyePath.Count > 0)
        {
            _cameraTrack.EyePathClock += dt * 60f;
            _cameraTrack.EyeCurrent = ActiveCameraTrack.OnPath(_cameraTrack.EyePath, _cameraTrack.EyePathClock);
        }
        if (_cameraTrack.TargetPath.Count > 0)
        {
            _cameraTrack.TargetPathClock += dt * 60f;
            _cameraTrack.TargetCurrent = ActiveCameraTrack.OnPath(_cameraTrack.TargetPath, _cameraTrack.TargetPathClock);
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

        float quakeAmp = _cameraTrack.RumbleAmp + (_eventVm is { CameraShakeFrames: > 0 } ? _eventVm.CameraShakeIntensity : 0f);
        Vector3 rumble = quakeAmp > 0f
            ? new Vector3(
                MathF.Sin(_cutsceneClock * 23f) * quakeAmp * 0.45f,
                MathF.Cos(_cutsceneClock * 31f) * quakeAmp * 0.35f,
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

        // Walk the path's points, as the retail's hook 2136 tick does: SCUS_972.03
        // 0x001B95A0..0x001B95C4 reads the point's own position and the previous point's, takes
        // their differences as the segment's spans, and blends the two ends of the segment by the
        // time along the path -- which the act_path handler measured as the distance walked so far.
        if (track.Points.Count > 1 && !track.Moving)
        {
            ActorTrackPoint from = track.Points[track.PointIndex];
            ActorTrackPoint to = track.Points[Math.Min(track.PointIndex + 1, track.Points.Count - 1)];
            float span = to.Time - from.Time;
            float t = span > 1e-4f ? Math.Clamp((track.TrackTime - from.Time) / span, 0f, 1f) : 1f;
            Vector3 blended = from.Position.Lerp(to.Position, t);
            if (blended.DistanceSquaredTo(node.Position) > 1e-4f)
            {
                node.Visible = true;
                node.Position = blended;
                Vector3 d = to.Position - from.Position;
                d.Y = 0f;
                if (d.LengthSquared() > 1e-3f)
                    node.Rotation = new Vector3(node.Rotation.X, Mathf.Atan2(d.X, d.Z), node.Rotation.Z);
                UpdateScriptActorMeshAnimation(track.ActorId, node, walking: true);
            }
            if (track.TrackTime >= to.Time && track.PointIndex + 1 < track.Points.Count)
            {
                track.PointIndex++;
                track.TrackTime = to.Time;
            }
            else if (track.PointIndex + 1 >= track.Points.Count)
            {
                node.Position = to.Position;
                UpdateScriptActorMeshAnimation(track.ActorId, node, walking: false);
            }
        }

        // Advance active interpolation.  When the path has a point list the walk above drives the
        // actor, so the straight move only stands in for the paths without one.
        if (track.Moving && track.Points.Count <= 1)
        {
            track.MoveElapsed = MathF.Min(track.MoveDuration, track.MoveElapsed + dt);
            float t = track.MoveDuration > 0f ? track.MoveElapsed / track.MoveDuration : 1f;
            node.Position = track.MoveStart.Lerp(track.MoveEnd, t);
            if (track.FaceOnMove)
            {
                Vector3 d = track.MoveEnd - track.MoveStart;
                d.Y = 0f;
                if (d.LengthSquared() > 1e-3f)
                    node.Rotation = new Vector3(node.Rotation.X, Mathf.Atan2(d.X, d.Z), node.Rotation.Z);
            }
            UpdateScriptActorMeshAnimation(track.ActorId, node, walking: true);
            if (track.MoveElapsed >= track.MoveDuration)
                track.Moving = false;
        }
        else if (!track.Moving)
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
                    // SCUS_972.03 0x0013DE64..0x0013DEAC: -1 in any X/Y/Z axis preserves the actor's current coordinate.
                    Vector3 rawDest = Ps2ToGodotPos(step.A, step.B, step.C);
                    Vector3 dest = new(
                        step.A == -1 ? node.Position.X : rawDest.X,
                        step.B == -1 ? node.Position.Y : rawDest.Y,
                        step.C == -1 ? node.Position.Z : rawDest.Z);
                    if (!_scriptCutsceneMode && _hasStaticRoomBounds && step.B == 0)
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
                case WildArmsPathStepKind.MoveAtSpeed:
                {
                    if (track.Moving) return;
                    // SCUS_972.03 0x0013DB10..0x0013DD38 & 0x001763BC..0x00176574: move to (X,Y,Z) at |speed|/100 PS2 units/frame
                    // with -1 axis preservation; negative speed slides without turning to face (bit 0x200).
                    Vector3 rawDest = Ps2ToGodotPos(step.A, step.B, step.C);
                    Vector3 dest = new(
                        step.A == -1 ? node.Position.X : rawDest.X,
                        step.B == -1 ? node.Position.Y : rawDest.Y,
                        step.C == -1 ? node.Position.Z : rawDest.Z);
                    if (!_scriptCutsceneMode && _hasStaticRoomBounds && step.B == 0)
                        dest.Y = _roomFloorY;
                    float distXZ = MathF.Sqrt((dest.X - node.Position.X) * (dest.X - node.Position.X)
                        + (dest.Z - node.Position.Z) * (dest.Z - node.Position.Z));
                    float unitsPerFrame = MathF.Max(0.01f, Math.Abs(step.D) / 100f);
                    int frames = step.D == 0 ? 1 : Math.Max(1, (int)MathF.Round(distXZ / unitsPerFrame));
                    node.Visible = true;
                    track.MoveStart = node.Position;
                    track.MoveEnd = dest;
                    track.MoveElapsed = 0f;
                    track.MoveDuration = frames * Ps2FrameSeconds;
                    track.FaceOnMove = step.D >= 0;
                    track.Moving = true;
                    track.Index++;
                    return;
                }
                case WildArmsPathStepKind.Waypoint:
                {
                    if (track.Moving) return;
                    Vector3 dest = Ps2ToGodotPos(step.A, step.B, step.C);
                    if (!_scriptCutsceneMode && _hasStaticRoomBounds && step.B == 0)
                        dest.Y = _roomFloorY;
                    float dist = node.Position.DistanceTo(dest);
                    float spd = Math.Max(20f, Math.Abs(step.D) * 4f);
                    node.Visible = true;
                    // The retail's act_path handler does not move the actor here: it appends the
                    // waypoint to the actor's own track and lets the hook's tick walk the points.
                    // The track's clock runs on the distance walked so far, so the waypoint is
                    // reached after its own length at the waypoint's speed.
                    if (track.Points.Count > 1)
                    {
                        float remaining = MathF.Max(0f, dist);
                        track.TrackTime += remaining / spd;
                        track.Moving = true;
                        track.MoveStart = node.Position;
                        track.MoveEnd = dest;
                        track.MoveElapsed = 0f;
                        track.MoveDuration = Math.Max(Ps2FrameSeconds, remaining / spd);
                        track.FaceOnMove = true;
                    }
                    else
                    {
                        track.MoveStart = node.Position;
                        track.MoveEnd = dest;
                        track.MoveElapsed = 0f;
                        track.MoveDuration = Math.Max(Ps2FrameSeconds, dist / spd);
                        track.FaceOnMove = true;
                        track.Moving = true;
                    }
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
                        case -19:
                            // SCUS_972.03 0x0013D950..0x0013DA1C: set actor facial expression (0x1E0810 Drifter / 0x1E08E0 NPC).
                            HandleScriptActorExpression(track.ActorId, step.B);
                            break;
                        case -22:
                            // SCUS_972.03 0x0013D8B0..0x0013D8DC: sh 1, 350(actor) hides actor (matching OpActorHide 0x175FC0).
                            node.Visible = false;
                            break;
                        case -20:
                        case -21:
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
            int clip = _actorTracks.TryGetValue(actorId, out ActiveActorTrack? dTrack) && dTrack.CurrentAnim > 0
                ? dTrack.CurrentAnim
                : (_scriptActorAnimId.TryGetValue(actorId, out int sa) ? sa : (_eventVm?.ActorAnimationId(actorId) ?? 0));
            if (!walking && clip == 0 && partyIndex == 0 && StageSlice == 906 && _map is not null
                && _content.LoadVirginiaSeatedMesh(_map) is { } seatedMesh)
            {
                if (!ReferenceEquals(mi.Mesh, seatedMesh))
                {
                    mi.Mesh = seatedMesh;
                    mi.Position = Vector3.Zero;
                }
                return;
            }
            ArrayMesh[] frames = walking
                ? _content.LoadDrifterWalkFrames(partyIndex)
                : (clip > 0 ? _content.LoadDrifterStageAnimFrames(partyIndex, clip, _map, StageSlice) : _content.LoadDrifterIdleFrames(partyIndex));
            if (frames.Length > 0)
            {
                int idx = ResolveCutsceneAnimFrameIndex(actorId, frames.Length, walking ? 12f : (clip > 0 ? 8f : 6f));
                if (!ReferenceEquals(mi.Mesh, frames[idx]))
                {
                    mi.Mesh = frames[idx];
                    Color own = _actorLight.TryGetValue(actorId, out Color held) ? held : Colors.White;
                    if (own * _actorLevel != Colors.White) LightActor(node, own * _actorLevel);
                }
            }
        }
        else if (node.GetNodeOrNull<MeshInstance3D>("NpcMesh") is { } npcMi && _scriptNpcFrames.TryGetValue(node, out ArrayMesh[]? frames))
        {
            // the script's "play animation" picks the model's clip: animation n is the model's section 2n past its first
            int clip = _actorTracks.TryGetValue(actorId, out ActiveActorTrack? clipTrack) && clipTrack.CurrentAnim > 0
                ? clipTrack.CurrentAnim
                : (_scriptActorAnimId.TryGetValue(actorId, out int sa) ? sa : (_eventVm?.ActorAnimationId(actorId) ?? 0));
            if (clip > 0 && _map is not null && _scriptNpcModels.TryGetValue(node, out Wild3ActorModel model)
                && _content.LoadSliceNpcFrames(_map, StageSlice, model.DrawSection, model.SkeletonSection, model.MeshSection,
                    model.AnimationSection + 2 * clip, model.TextureIndex, model.TextureSlots) is { Length: > 0 } clipFrames)
                frames = clipFrames;
            if (frames.Length > 1)
            {
                int idx = ResolveCutsceneAnimFrameIndex(actorId, frames.Length, walking ? 10f : 5f);
                if (!ReferenceEquals(npcMi.Mesh, frames[idx]))
                {
                    npcMi.Mesh = frames[idx];
                    // a new frame drops the surfaces' own materials: the actor's light goes back on
                    Color own = _actorLight.TryGetValue(actorId, out Color held) ? held : Colors.White;
                    if (own * _actorLevel != Colors.White) LightActor(node, own * _actorLevel);
                }
            }
        }
    }

    private int ResolveCutsceneAnimFrameIndex(int actorId, int frameCount, float baseFps)
    {
        if (frameCount <= 1) return 0;
        if (_hook2060AnimOverrides.TryGetValue(actorId, out var ov))
        {
            if (ov.Speed == 0) return Math.Clamp(ov.Frame, 0, frameCount - 1);
            float raw = ov.Frame + (_cutsceneClock - ov.StartClock) * baseFps * (ov.Speed / 1000f);
            int frame = (int)MathF.Floor(raw);
            if (ov.OneShotClamp) return Math.Clamp(frame, 0, frameCount - 1);
            int wrapped = frame % frameCount;
            return wrapped < 0 ? wrapped + frameCount : wrapped;
        }
        return (int)(_cutsceneClock * baseFps) % frameCount;
    }

    private bool IsActorTrackBusy(int actorId) =>
        _actorTracks.TryGetValue(actorId, out ActiveActorTrack? t) && (t.Moving || t.Rotating || t.AnimTimer > 0f || t.DelayTimer > 0f);

    private bool AnyActorTrackBusy()
    {
        foreach (ActiveActorTrack t in _actorTracks.Values)
            if (t.Moving || t.Rotating || t.AnimTimer > 0f || t.DelayTimer > 0f) return true;
        return false;
    }

    private void TickScriptCutscene(float dt)
    {
        _cutsceneClock += dt;

        // Tick screen fade (0x0F).
        if (_flashActive && _flashRect is not null)
        {
            _flashElapsed = MathF.Min(_flashDuration, _flashElapsed + dt);
            _flashRect.Color = _flashFrom.Lerp(_flashTo, _flashDuration > 0f ? _flashElapsed / _flashDuration : 1f);
            if (_flashElapsed >= _flashDuration) _flashActive = false;
        }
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
                // command 2077 keeps the slot as the parent's joint number (a negative slot names one of the model's
                // own attach points instead): the child's model hangs from that joint as the parent is posed this frame
                if (parent.GetNodeOrNull<MeshInstance3D>("NpcMesh") is { Mesh: { } posed } parentMesh
                    && _content.JointsOf(posed) is { } joints && slot >= 0 && slot < joints.Length)
                {
                    Vector3 childOffset = child.GetChildCount() > 0 && child.GetChild(0) is Node3D childMesh ? childMesh.Position : Vector3.Zero;
                    child.Visible = parent.Visible;
                    child.GlobalTransform = parent.GlobalTransform * new Transform3D(Basis.Identity, parentMesh.Position)
                        * joints[slot] * new Transform3D(Basis.Identity, -childOffset);
                }
                else if (slot >= 0 && slot <= 13)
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

        // Drift the opening's storm clouds (hook 4), each layer at its own pace, wrapping round.
        if (_cloudsActive && _cloudOverlay is { Visible: true })
        {
            LayOverPicture(_cloudOverlay);
            foreach ((TextureRect layer, float speed) in _cloudLayers)
            {
                float x = layer.Position.X - speed * dt;
                if (x < -640f) x += 1280f;
                layer.Position = new Vector2(x, layer.Position.Y);
            }
        }

        if (_openingTitleOverlay is { Visible: true }) LayOverPicture(_openingTitleOverlay);
        if (_placeName is not null)
        {
            LayOverPicture(_placeName);
            _placeNameFrames += dt / Ps2FrameSeconds;
            for (int column = 0; column < _placeName.GetChildCount(); column++)
                if (_placeName.GetChild(column) is TextureRect cell)
                {
                    float age = _placeNameFrames - PlaceNameDelayFrames - PlaceNameColumnFrames * column;
                    float alpha = Math.Min(Math.Clamp(age / PlaceNameFadeFrames, 0f, 1f), Math.Clamp(1f - (age - PlaceNameHoldFrames) / PlaceNameWipeFrames, 0f, 1f));
                    cell.Modulate = new Color(1f, 1f, 1f, alpha);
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

        // Tick Godot-free Wild3EventVm multi-frame global hooks at 60Hz (Wave 3: 2019/2039/2049/2062/2073/2113/2115/2120/2122/2126/2127/2134/2152/2154).
        if (_eventVm is not null && _eventHost is not null)
        {
            if (_field?.Camera is { } activeCam)
            {
                Vector3 p = activeCam.GlobalPosition;
                _eventVm.ActiveCameraEye = (p.X, -p.Y, -p.Z);
                Vector3 r = activeCam.GlobalRotation;
                _eventVm.CameraRotationRad = (r.X, -r.Y, r.Z);
            }
            _vmHookTickAccum += dt;
            int ticks = 0;
            while (_vmHookTickAccum >= Ps2FrameSeconds && ticks < 4)
            {
                _vmHookTickAccum -= Ps2FrameSeconds;
                float prevFocal = _eventVm.CameraFocalLength;
                (float X, float Y, float Z) prevLightDir = _eventVm.LightDirection;
                (int R, int G, int B) prevLightColor = _eventVm.LightColor;
                _eventVm.TickActiveHooks(_eventHost);
                TickActorFacialBlits();
                TickStagePaletteAnimations();
                TickStageSpriteAnimations();
                TickIdleStageNpcAnimations();
                if (MathF.Abs(_eventVm.CameraFocalLength - prevFocal) > 1e-3f)
                {
                    _fieldCameraFocal = _eventVm.CameraFocalLength;
                    if (!_cameraTrack.Active) ApplyFieldCamera();
                }
                // SCUS_972.03 0x001A6CE0 (Hook 2027) & 0x001A6ED0 (Hook 2028): apply interpolated directional sunlight vector & RGB onto FilgaiaStageSun.
                if ((_eventVm.LightDirection != prevLightDir || _eventVm.LightColor != prevLightColor)
                    && _field?.GetNodeOrNull<DirectionalLight3D>("FilgaiaStageSun") is { } stageSun)
                {
                    if (_eventVm.LightDirection != prevLightDir)
                    {
                        var ldir = new Vector3(_eventVm.LightDirection.X, -_eventVm.LightDirection.Y, -_eventVm.LightDirection.Z);
                        if (ldir.LengthSquared() > 1e-4f)
                        {
                            Vector3 norm = ldir.Normalized();
                            Vector3 up = MathF.Abs(norm.Y) > 0.95f ? Vector3.Forward : Vector3.Up;
                            stageSun.LookAtFromPosition(Vector3.Zero, norm, up);
                        }
                    }
                    if (_eventVm.LightColor != prevLightColor)
                    {
                        float lr = Math.Clamp(_eventVm.LightColor.R / 4096f, 0.05f, 1.5f);
                        float lg = Math.Clamp(_eventVm.LightColor.G / 4096f, 0.05f, 1.5f);
                        float lb = Math.Clamp(_eventVm.LightColor.B / 4096f, 0.05f, 1.5f);
                        stageSun.LightColor = new Color(Math.Min(1f, lr), Math.Min(1f, lg), Math.Min(1f, lb));
                        stageSun.LightEnergy = Math.Clamp((lr + lg + lb) / 3f * 1.1f, 0.15f, 1.8f);
                    }
                }
                if (_eventVm.PendingDelayedEventId >= 0)
                {
                    int delayedId = _eventVm.PendingDelayedEventId;
                    _eventVm.ClearPendingDelayedEvent();
                    QueueOrRunEvent(delayedId);
                }
                ticks++;
            }
            if (_vmHookTickAccum > Ps2FrameSeconds * 4f) _vmHookTickAccum = 0f;
            if (_stageTextureMaterials.Count > 0)
            {
                foreach (KeyValuePair<int, List<StandardMaterial3D>> kv in _stageTextureMaterials)
                {
                    (short u, short v) = _eventVm.TextureUvOffset(kv.Key);
                    var offset = new Vector3(u / 4096f, v / 4096f, 0f);
                    foreach (StandardMaterial3D mat in kv.Value)
                        if (GodotObject.IsInstanceValid(mat) && mat.Uv1Offset != offset) mat.Uv1Offset = offset;
                }
            }
        }

        // Tick camera keyframe track (hook 2082) or apply field-mode camera quake (hook 2037).
        ApplyCutsceneCamera(dt);
        if (!_cameraTrack.Active && _eventVm is { CameraShakeFrames: > 0 } && _field?.Camera is { } fieldQuakeCam)
        {
            float amp = _eventVm.CameraShakeIntensity;
            fieldQuakeCam.HOffset = MathF.Sin(_cutsceneClock * 23f) * amp * 0.45f;
            fieldQuakeCam.VOffset = MathF.Cos(_cutsceneClock * 31f) * amp * 0.35f;
        }
        else if (!_cameraTrack.Active && _field?.Camera is { } resetQuakeCam && (resetQuakeCam.HOffset != 0f || resetQuakeCam.VOffset != 0f))
        {
            resetQuakeCam.HOffset = 0f;
            resetQuakeCam.VOffset = 0f;
        }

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
        // The field's script stands still while any scripted overlay (Name Entry, Battle, Shop, Camp, Map, Puzzle) is open.
        if (NameEntryOpen || BattleOverlayOpen || ShopOpen || CampMenuOpen || WorldMapOpen || PuzzleOverlayOpen || SubsystemOverlayOpen || (_movieBackdrop is { Visible: true } && GodotObject.IsInstanceValid(_movieBackdrop)))
            return false;
        return vm.WaitMode switch
        {
            -1 => !_fadeActive && !_flashActive,
            -2 or -6 or -13 => !IsActorTrackBusy(vm.WaitArg),
            -3 => _cameraTrack.EyeDuration <= 0f || _cameraTrack.EyeElapsed >= _cameraTrack.EyeDuration,
            -4 => _cameraTrack.TargetDuration <= 0f || _cameraTrack.TargetElapsed >= _cameraTrack.TargetDuration,
            -5 => true,
            -8 => ReadScriptRegister(vm.WaitArg) != 0,
            -9 => !vm.HasActiveSceneTint,
            -10 => !AnyActorTrackBusy(),
            -11 => !vm.HasBlockingTimedHook,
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
        if (_flashRect is not null) _flashRect.Color = Colors.Black;
        _flashActive = false;
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_content.World.ValueCount > 500) _content.World[500] = 1;
        if (_content.World.CompletedPrologues == 0
            && string.Equals(StageName, "d50.bin", StringComparison.OrdinalIgnoreCase))
        {
            // the Character Selection is drawn over the standoff the opening ends on: the script's camera stays
            OpenPrologueSelect();
            return;
        }
        // the script's camera lets go: room 7's last shot (the door, "It's time to fly.") gives way to the field's camera
        // over Virginia, as the longplay cuts at 577 s
        _cameraTrack.Active = false;
        _cameraTrack.HasEye = false;
        _cameraTrack.HasTarget = false;
        if (_field is not null)
        {
            // the field's own camera takes the player up again where the script left them
            _field.SetCameraScriptMode(false);
            _field.FollowCamera("0");
            // and with its own lens: the script's last FOV key (room 7's 45 degrees across) is the shot's, not the
            // field's, and the longplay's room 7 field is framed at the slice's focal length (579 s)
            ApplyFieldCamera();
        }
    }

    private void HandleScriptActorAnimation(WildArmsActorAnimation anim)
    {
        Node3D? node = ResolveOrSpawnScriptActor(anim.Actor);
        if (node is null) return;
        int clip = anim.AnimationId & 0xFF;
        _scriptActorAnimId[anim.Actor] = clip;
        _hook2060AnimOverrides.Remove(anim.Actor);
        bool walking = clip == 1;
        UpdateScriptActorMeshAnimation(anim.Actor, node, walking);
    }

    private void HandleScriptSceneTint(WildArmsSceneTint tint)
    {
        if (_field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky") is { Environment: { } env })
        {
            // SCUS_972.03 0x00176D58..0x00176D70: duration == 0 disables scene tint (restores neutral ambient).
            if (tint.DurationOrSpeed == 0 && tint.ToR == 0 && tint.ToG == 0 && tint.ToB == 0)
            {
                env.AmbientLightColor = Colors.White;
                env.AmbientLightEnergy = 1.0f;
                return;
            }
            // SCUS_972.03 0x00176D74..0x00176DE8: bit 0x8000 (DurationOrSpeed < 0) sets target RGB from FromR/G/B.
            int tr = tint.DurationOrSpeed < 0 ? tint.FromR : tint.ToR;
            int tg = tint.DurationOrSpeed < 0 ? tint.FromG : tint.ToG;
            int tb = tint.DurationOrSpeed < 0 ? tint.FromB : tint.ToB;
            float r = Math.Clamp(tr / 4096f, 0.20f, 1.5f);
            float g = Math.Clamp(tg / 4096f, 0.20f, 1.5f);
            float b = Math.Clamp(tb / 4096f, 0.20f, 1.5f);
            float avg = (r + g + b) / 3f;
            float maxC = MathF.Max(0.01f, MathF.Max(r, MathF.Max(g, b)));
            env.AmbientLightColor = new Color(Math.Clamp(r / maxC, 0.25f, 1f), Math.Clamp(g / maxC, 0.25f, 1f), Math.Clamp(b / maxC, 0.25f, 1f));
            env.AmbientLightEnergy = Math.Clamp(avg, 0.35f, 1.35f);
        }
    }

    private void HandleScriptStageFog(WildArmsStageFog fog)
    {
        ApplyStageFog(fog.Enabled, fog.R, fog.G, fog.B, fog.DistanceDivisor);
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
        // a window's frame is its style's low two bits: 0 the parchment window (d01's book pages, style 0x80 at 24, 288),
        // 2 bare lines (the library's notice, 0x12 at 24, 32) and 3 the black caption box
        _windowIsAnnouncement = window.Mode == 3 && (window.Style & 3) >= 2 && window.Width >= 200 && window.Height >= 48;
        _windowFramed = window.Mode == 3 && (window.Style & 3) == 0 && window.Width >= 200 && window.Height >= 48;
        // the longplay's library notice opens its window at (24, 32) and its first letter's ink starts at (38, 46)
        _announcementTextAt = _windowIsAnnouncement ? new Vector2(window.X + 12f, window.Y + 14f) : null;
        // style 3 is a black box with its lines centred in it: "Two weeks before the fateful encounter..." in
        // (100, 200, 440 by 60) and the narration's band (0, 352, 640 by 88) in Boot Hill
        _captionBox = _windowIsAnnouncement && (window.Style & 3) == 3
            ? new Rect2(window.X, window.Y, window.Width, window.Height)
            : null;
    }

    private void HandleScriptEffect(WildArmsScriptEffect effect)
    {
        // The effect's picture is the stage module's own and is not drawn yet; the screen is left as it is rather than
        // flashed with a pulse the console does not show.
    }

    private void HandleScriptActorScale(int actorId, int sx, int sy, int sz)
    {
        Node3D? node = ResolveOrSpawnScriptActor(actorId);
        if (node is null) return;
        // IWildArmsHost.ScaleActor uses 12-bit fixed point (4096 = 1.0): 2032/2085/2087/2137 all normalize to 4096 = 1.0.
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
        t.RotEnd = node.Rotation + new Vector3(0f, -rotDelta * Ps2RotToRad, 0f);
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
            Math.Clamp(r / 4096f, 0f, 2f),
            Math.Clamp(g / 4096f, 0f, 2f),
            Math.Clamp(b / 4096f, 0f, 2f),
            1f);
        ApplyActorTintRecursive(node, tint);
    }

    /// <summary>Dresses a script NPC in another texture of the current slice, keeping its model and animation.</summary>
    private void HandleScriptActorTexture(int actorId, int texture)
    {
        if (_map is null || StageSlice < 0 || StageSlice >= _map.Slices.Count) return;
        if (ResolveOrSpawnScriptActor(actorId)?.GetNodeOrNull<MeshInstance3D>("NpcMesh") is not { Mesh: { } mesh } mi) return;
        if (_content.LoadSliceTexture(_map, StageSlice, texture) is not { } tex) return;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if ((mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s)) is not StandardMaterial3D std) continue;
            if (mi.GetSurfaceOverrideMaterial(s) is null)
            {
                std = (StandardMaterial3D)std.Duplicate();
                mi.SetSurfaceOverrideMaterial(s, std);
            }
            std.AlbedoTexture = tex;
        }
    }

    /// <summary>Brightens or darkens the field's own models, leaving its actors as they are.</summary>
    /// <summary>How bright the field's sky is drawn, 1 as built; stage hook 2029 sets it with the field.</summary>
    public float FieldSkyBrightness { get; private set; } = 1f;

    private void HandleScriptFieldBrightness(int r, int g, int b)
    {
        if (_field is null) return;
        // the characters keep their own light: the player, the Drifters and every script actor the stage defines as a
        // character; the stage's models and props are the field
        var actors = new HashSet<Node>();
        if (_field.Actors.TryGetValue("0", out Node3D? player)) actors.Add(player);
        foreach (KeyValuePair<int, Node3D> kv in _scriptActors)
        {
            bool character = kv.Key < 0
                || (_eventImage is not null && kv.Key < _eventImage.ActorDefinitions.Count && _eventImage.ActorDefinitions[kv.Key].IsCharacter);
            if (character) actors.Add(kv.Value);
        }
        var tint = new Color(Math.Clamp(r / 4096f, 0f, 2f), Math.Clamp(g / 4096f, 0f, 2f), Math.Clamp(b / 4096f, 0f, 2f));
        // the sky is the field's too: at the Character Selection's 1024 the longplay's sky is as dark as the room
        if (_skyBackdrop?.GetChildOrNull<TextureRect>(0) is { } skyPicture) skyPicture.SelfModulate = tint;
        if (_field.GetNodeOrNull<WorldEnvironment>("FilgaiaSky")?.Environment is { } skyEnv)
            skyEnv.BackgroundEnergyMultiplier = (tint.R + tint.G + tint.B) / 3f;
        FieldSkyBrightness = (tint.R + tint.G + tint.B) / 3f;
        // the characters' own lights are scaled by the same level, 2048 being plain: at the Character Selection's 1024
        // the chosen Drifter (4096) is drawn as built and the rest (1024) at a quarter, as in the longplay
        _actorLevel = new Color(Math.Clamp(r / 2048f, 0f, 4f), Math.Clamp(g / 2048f, 0f, 4f), Math.Clamp(b / 2048f, 0f, 4f));
        RelightActors();
        var stack = new Stack<Node>();
        stack.Push(_field);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (actors.Contains(node)) continue;
            if (node is MeshInstance3D { Mesh: not null } mi)
            {
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    if ((mi.GetSurfaceOverrideMaterial(s) ?? mi.MaterialOverride ?? mi.Mesh.SurfaceGetMaterial(s)) is StandardMaterial3D std)
                        std.AlbedoColor = new Color(tint.R, tint.G, tint.B, std.AlbedoColor.A);
                }
            }
            foreach (Node child in node.GetChildren()) stack.Push(child);
        }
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

    /// <summary>
    /// True while the scripts have turned the field's display off with hook 2005: Gob's Hideout's ambush (0x7A83FA)
    /// calls it with 1 as it begins and 0 as it ends (through 0x79F4DA), and the longplay shows no counters over it
    /// (9:50 to 9:58), where the north door's close-up, which never calls it, keeps them (9:46).
    /// </summary>
    private bool _scriptHidesFieldDisplay;

    internal void HandleScriptStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6)
    {
        if (hook == 2005) _scriptHidesFieldDisplay = a1 != 0;
        if (hook == 2061 && ResolveOrSpawnScriptActor(a1) is { } repoNode)
        {
            // SCUS_972.03 0x001aa9f0: reposition player (a1==0) or actor a1 to (a2, a3, a4) and yaw a5, preserving any -1 axis.
            Vector3 ps2 = new(repoNode.Position.X, -repoNode.Position.Y, -repoNode.Position.Z);
            float nx = a2 == -1 ? ps2.X : a2;
            float ny = a3 == -1 ? ps2.Y : a3;
            float nz = a4 == -1 ? ps2.Z : a4;
            if (a2 != -1 || a3 != -1 || a4 != -1)
                repoNode.Position = Ps2ToGodotPos((int)nx, (int)ny, (int)nz);
            if (a5 != -1)
                repoNode.Rotation = new Vector3(repoNode.Rotation.X, -a5 * Ps2RotToRad, repoNode.Rotation.Z);
        }
        if (hook < 2000)
        {
            HandleLocalStageHook(hook, a1, a2, a3, a4, a5, a6);
            return;
        }
        if (hook == 2013)
        {
            // SCUS_972.03 0x001a50c0 (38 calls): save active field camera state (0x669140 -> 0x68CCB0).
            _savedFieldCameraPitch = _fieldCameraPitch;
            _savedFieldCameraYaw = _fieldCameraYaw;
            _savedFieldCameraDefaultYaw = _fieldCameraDefaultYaw;
            _savedFieldCameraDistance = _fieldCameraDistance;
            _savedFieldCameraFocal = _fieldCameraFocal;
            _hasSavedFieldCamera = true;
        }
        else if (hook == 2015)
        {
            // SCUS_972.03 0x001a5240 (37 calls): restore saved field camera state (0x68CCB0 -> 0x669140).
            if (_hasSavedFieldCamera)
            {
                _fieldCameraPitch = _savedFieldCameraPitch;
                _fieldCameraYaw = _savedFieldCameraYaw;
                _fieldCameraDefaultYaw = _savedFieldCameraDefaultYaw;
                _fieldCameraDistance = _savedFieldCameraDistance;
                _fieldCameraFocal = _savedFieldCameraFocal;
                ApplyFieldCamera();
            }
        }
        else if (hook == 2045)
        {
            // SCUS_972.03 0x001a89c0: query player (-2) or actor V[1]'s PS2 position into V[12..14] and status into V[0].
            int actorQuery = a1 == -2 ? 0 : a1;
            if (ResolveOrSpawnScriptActor(actorQuery) is { } posNode)
            {
                WriteScriptRegister(12, (int)MathF.Round(posNode.Position.X));
                WriteScriptRegister(13, (int)MathF.Round(-posNode.Position.Y));
                WriteScriptRegister(14, (int)MathF.Round(-posNode.Position.Z));
                WriteScriptRegister(0, 1);
            }
            else
            {
                WriteScriptRegister(0, 0);
            }
        }
        else if (hook == 2050)
        {
            // SCUS_972.03 0x001a94e0 (68 calls): aim field camera target at actor V[1] (-1=player) + offset (V[2], V[3], V[4]).
            int followActor = a1 == -1 ? 0 : a1;
            if (ResolveOrSpawnScriptActor(followActor) is { } targetNode)
            {
                Vector3 targetPos = targetNode.Position + new Vector3(a2, -a3, -a4);
                HandleScriptCameraPoint(isTarget: true, (int)MathF.Round(targetPos.X), (int)MathF.Round(-targetPos.Y), (int)MathF.Round(-targetPos.Z), a5);
            }
        }
        else if (hook == 2024)
        {
            // SCUS_972.03 0x001a67c0 (47 calls): focus cutscene camera target on actor V[1] (-1/0=player, -100..-103=party 0..3).
            int focusActor = a1 == -1 ? 0 : (a1 <= -100 && a1 >= -103 ? (-100 - a1) : a1);
            if (ResolveOrSpawnScriptActor(focusActor) is { } focusNode)
            {
                Vector3 p = focusNode.Position;
                HandleScriptCameraPoint(isTarget: true, (int)MathF.Round(p.X), (int)MathF.Round(-p.Y), (int)MathF.Round(-p.Z), 0);
            }
        }
        else if (hook == 2069)
        {
            // SCUS_972.03 0x001ab690 (16 calls): adjust visible actor V[1] (-1=player) Y position by V[2] * 0.05f.
            int actorId = a1 == -1 ? 0 : a1;
            if (ResolveOrSpawnScriptActor(actorId) is { Visible: true } yNode)
                yNode.Position = new Vector3(yNode.Position.X, yNode.Position.Y - a2 * 0.05f, yNode.Position.Z);
        }
        else if (hook == 2091)
        {
            // SCUS_972.03 0x001b1280 (34 calls): copy actor V[2]'s 3D position (and facing when (V[3] & 0x100) != 0) to actor V[1].
            int dstId = a1 == -1 ? 0 : a1;
            int srcId = a2 == -1 ? 0 : a2;
            if (ResolveOrSpawnScriptActor(dstId) is { } dstNode && ResolveOrSpawnScriptActor(srcId) is { } srcNode)
            {
                dstNode.Position = srcNode.Position;
                if ((a3 & 0x100) != 0) dstNode.Rotation = srcNode.Rotation;
            }
        }
        else if (hook == 2095)
        {
            // SCUS_972.03 0x001b1420 (33 calls): swap player (actor 0) 3D position with actor V[1].
            if (a1 > 0 && ResolveOrSpawnScriptActor(0) is { } p0Node && ResolveOrSpawnScriptActor(a1) is { } otherNode)
            {
                (p0Node.Position, otherNode.Position) = (otherNode.Position, p0Node.Position);
            }
        }
        else if (hook is 2103 or 2114)
        {
            // SCUS_972.03 0x001b40c0 / 0x001b4200 (121 combined calls): play retail PSS anime movie indexed by V[0] - 81 (0x002B498C).
            int movieReg = ReadScriptRegister(0);
            if (_content.ResolveScriptMovie(movieReg) is { } moviePath)
            {
                LastScriptedMoviePath = moviePath;
                bool isEnd = movieReg == Wild3Executable.ScriptMovieBaseIndex + Wild3Executable.MovieTableCount - 1;
                if (!string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
                    StartFullscreenMovie(moviePath, "ScriptMovieBackdrop", $"Retail Movie {movieReg}", isEnding: isEnd);
            }
        }
        else if (hook == 2021)
        {
            // The field camera's block: pitch, yaw and roll in 4096ths of a turn, the eye's distance from what it follows,
            // and the picture's focal length in pixels. -1 leaves a value as it is; a last argument of 0 sets it at once.
            if (a1 is not (-1 or -2)) _fieldCameraPitch = a1 * Ps2RotToRad;
            if (a2 is not (-1 or -2)) _fieldCameraYaw = _fieldCameraDefaultYaw = -a2 * Ps2RotToRad;
            _fieldCameraTurnLeft = 0f;
            if (a4 is not (-1 or -2)) _fieldCameraDistance = a4;
            if (a5 is not (-1 or -2)) _fieldCameraFocal = a5;
            if (a6 == 0) ApplyFieldCamera();
        }
        else if (hook == 2070 && (a6 & 0x7C0) == 0)
        {
            // move actor a1 to (a2, a3, a4) over a5 frames in a straight line; with any of flags 0x7000 the place is
            // taken from the actor's own, and -1 keeps an axis where it is (slice 910 slides the crate's board open)
            if (ResolveOrSpawnScriptActor(a1) is { } mover)
            {
                bool relative = (a6 & 0x7000) != 0;
                Vector3 now = new(mover.Position.X, -mover.Position.Y, -mover.Position.Z);
                float Axis(int value, float current) => value == -1 ? current : relative ? current + value : value;
                Vector3 to = new(Axis(a2, now.X), Axis(a3, now.Y), Axis(a4, now.Z));
                Vector3 delta = to - now;
                if (a5 > 0) HandleScriptActorSlide(a1, (int)delta.X, (int)delta.Y, (int)delta.Z, a5);
                else mover.Position = Ps2ToGodotPos((int)to.X, (int)to.Y, (int)to.Z);
            }
        }
        else if (hook is 2030 or 2031)
        {
            // a character's light colour, per channel in 4096ths with 2048 the plain colour (-1 keeps a channel):
            // 2030 names a party member (0-3), 2031 a script actor
            int actor = hook == 2030 ? (a1 == 0 ? 0 : -100 - a1) : a1;
            Color now = _actorLight.TryGetValue(actor, out Color held) ? held : Colors.White;
            var light = new Color(a2 == -1 ? now.R : a2 / 2048f, a3 == -1 ? now.G : a3 / 2048f, a4 == -1 ? now.B : a4 / 2048f);
            _actorLight[actor] = light;
            if (ResolveOrSpawnScriptActor(actor) is { } lit) LightActor(lit, light * _actorLevel);
        }
        else if (hook == 2048)
        {
            // the place name, typed: the slice's picture a1, when the slice carries one
            TypePlaceName(a1);
        }
        else if (hook == 2054 && a1 > 0)
        {
            // SCUS_972.03 0x001aa000: set camera vertical FOV in hundredths of a degree (e.g. 4500 = 45.0 deg).
            float fovDeg = Math.Clamp(a1 / 100f, 10f, 120f);
            _cameraTrack.FovCurrent = fovDeg;
            if (_field?.Camera is { } fovCam) fovCam.Fov = fovDeg;
        }
        else if (hook == 2060)
        {
            // SCUS_972.03 0x001aa840 (15 calls / 15 stages): live actor anim speed (a2: -1 keep, -2=1000, -3=-1000, 0 freeze), frame (a3), & one-shot flag (a4).
            int targetActor = a1 == -1 ? 0 : a1;
            var prev = _hook2060AnimOverrides.TryGetValue(targetActor, out var existing) ? existing : (1000, 0, false, _cutsceneClock);
            int speed = a2 == -1 ? prev.Item1 : (a2 == -2 ? 1000 : (a2 == -3 ? -1000 : a2));
            int frame = a3 == -1 ? prev.Item2 : Math.Max(0, a3);
            _hook2060AnimOverrides[targetActor] = (speed, frame, a4 != 0, _cutsceneClock);
            if (ResolveOrSpawnScriptActor(targetActor) is { } animNode)
                UpdateScriptActorMeshAnimation(targetActor, animNode, walking: false);
        }
        else if (hook == 2119)
        {
            // SCUS_972.03 0x001b6fe0: Wild3EventVm swapped active field leader to V[0] -> immediately refresh live 3D avatar & ECN/Tool HUD.
            SyncFieldAvatarAppearance();
            RefreshEcnHud();
        }
        else if (hook == 2104 && a1 >= 0)
        {
            // the slice's sky picture behind the field: 905 names its storm sky (picture 33), 906 its own copy (25)
            SetSkyBackdrop(a1);
        }
    }

    /// <summary>
    /// Dispatches stage-local <c>Op 0x0E</c> module hooks (<c>hook &lt; 2000</c>) from <c>STG/STGEVTP.BIN</c>, scoped
    /// strictly to each stage module so local IDs never collide across stages.
    /// </summary>
    internal void HandleLocalStageHook(int hook, int a1, int a2, int a3, int a4, int a5, int a6)
    {
        string stage = StageName.ToLowerInvariant();
        if (stage == "d50.bin")
        {
            if (hook == 4)
            {
                // d50.bin local hook 4: opening storm clouds over black, out of the slice's own cloud pictures
                _cloudsActive = a1 != 0;
                EnsureCloudOverlay();
                if (_cloudOverlay is not null) _cloudOverlay.Visible = _cloudsActive;
                if (_cloudsActive) ApplyOpeningSkyPalette(true);
            }
            else if (hook == 3)
            {
                // d50.bin local hook 3: Character Selection — module keeps chosen Drifter in V[9] and clears V[8] on confirm
                OpenPrologueSelect();
                _prologueSelectByScript = true;
                WriteScriptRegister(9, SelectedPrologueIndex);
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
            else if (hook == 39)
            {
                // d50.bin local hook 39: slice picture overlay (a4 by a5 centred, e.g. opening caption picture 35, 512x128)
                ShowSlicePicture(a1, a4, a5, 9f);
            }
            else if (hook is 59 or 60)
            {
                // STG/STGEVTP.BIN d50.bin hooks 59 (0x8d2280) & 60 (0x8d2300): Opening Train 360-frame / confirm skip guard completing V[1] = 1.
                WriteScriptRegister(1, 1);
            }
            return;
        }
        if (stage == "t12.bin")
        {
            // STG/STGEVTP.BIN t12.bin hooks 1 (0x8b0080) & 2 (0x8b00d0): Secret Garden 8-bed bloom checks (Progress >= 100).
            if (hook == 1)
            {
                bool anyBloomed = false;
                for (int b = 0; b < Wild3World.RetailGardenPlotCount; b++)
                    if (_content.World.GetRetailGardenPlot(b).Progress >= 100) { anyBloomed = true; break; }
                WriteScriptRegister(0, anyBloomed ? 1 : 0);
            }
            else if (hook == 2)
            {
                bool allBloomed = true;
                for (int b = 0; b < Wild3World.RetailGardenPlotCount; b++)
                    if (_content.World.GetRetailGardenPlot(b).Progress < 100) { allBloomed = false; break; }
                WriteScriptRegister(0, allBloomed ? 1 : 0);
            }
            return;
        }
        if (stage == "outmap.bin")
        {
            if (hook == 8)
            {
                // STG/STGEVTP.BIN outmap.bin hook 8 (0x8b27b0 / 0x8b2810): Overworld Call Whistle (Event 198) Horse summon clearance check.
                // Signals completion via V[9]=1 and clearance via V[0]=0 (on Foot/Overworld) so Event 198 exits its while(V[9]==0) wait loop.
                bool canSummon = InOverworld && _content.World.ActiveTransport == Wild3Transport.Foot;
                WriteScriptRegister(0, canSummon ? 0 : 1);
                WriteScriptRegister(9, 1);
                _eventVm?.SetAccumulator(0);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN outmap.bin hook 9 (0x8b2f10..0x8b3218, jump table 0x8b89a0):
                // ClearFlag(1905), then derive seconds = (playTimeFrames/60) % 60 -> secOnes = seconds % 10, secTens = (seconds / 10) * 10.
                // Sets Flag[1905] = 1 when the mode 1..10 condition matches (mode == 0 or >= 11 leaves Flag[1905] = 0).
                int mode = ReadScriptRegister(0);
                int totalSec = Math.Max(0, (int)_content.World.PlayTimeSeconds);
                int seconds = totalSec % 60;
                int secOnes = seconds % 10;
                int secTens = (seconds / 10) * 10;
                bool setFlag = mode switch
                {
                    1 => secOnes == 0 || _content.World[2150] == 0,
                    2 => secTens == 0 || secOnes == 1,
                    3 => secTens == 10 || secOnes == 2 || _content.World[2270] == 0,
                    4 => secTens == 20 || secOnes == 3 || _content.World[2301] == 0,
                    5 => secOnes == 4 || _content.World[2350] == 0,
                    6 => secOnes == 5 || _content.World[2373] == 0,
                    7 => secTens == 30 || secOnes == 6 || _content.World[2412] == 0,
                    8 => secTens == 40 || secOnes == 7 || _content.World[2451] == 0,
                    9 => secOnes == 8 || _content.World[2475] == 0,
                    10 => secTens == 50 || secOnes == 9 || _content.World[2514] == 0,
                    _ => false,
                };
                _content.World[1905] = setFlag ? 1 : 0;
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN outmap.bin hook 10 (0x8b3220 -> 0x230de0(0, -1, 0)): Filgaia Overworld knockback repel & clear pause.
                TriggerRetailFieldHazard(0, -1, forceReapply: false);
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN outmap.bin hook 11 (0x8b3430 / 0x8b3a30): Filgaia Overworld cutscene reposition by V[0] (10..17, 56); V[1]=1 when ready.
                WriteScriptRegister(1, 1);
            }
            else if (hook == 14)
            {
                // STG/STGEVTP.BIN outmap.bin hook 14 (0x8b3fc0 / 0x8b4030): Overworld 90-frame ambient cutscene emitter init.
                _eventVm?.SetAccumulator(0);
            }
            else if (hook == 15)
            {
                // STG/STGEVTP.BIN outmap.bin hook 15 (0x8b4d10): Filgaia Overworld cutscene camera orbit sync.
                _eventVm?.SetAccumulator(0);
            }
            else if (hook == 16)
            {
                // STG/STGEVTP.BIN outmap.bin hook 16 (0x8b5810 / 0x8b58b0): Overworld ambient landmark smoke emitter around (5521, -50, 3953).
                _eventVm?.SetAccumulator(0);
            }
            else if (hook == 17)
            {
                // STG/STGEVTP.BIN outmap.bin hook 17 (0x8b59d0): V[0] = rand() % 4.
                WriteScriptRegister(0, _encounterRandom.Next(4));
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN outmap.bin hook 19 (0x8b5af0): Filgaia Sandcraft active state (0x6682F8 != 0, matching SCUS_972.03 0x001F7AD8 -> Map 3) -> V[0].
                WriteScriptRegister(0, _content.World.ActiveTransport == Wild3Transport.Sandcraft ? 1 : 0);
            }
            else if (hook == 20)
            {
                // STG/STGEVTP.BIN outmap.bin hook 20 (0x8b5b30): random Filgaia coordinates (5600..19999) -> V[37], V[38].
                WriteScriptRegister(37, _encounterRandom.Next(14400) + 5600);
                WriteScriptRegister(38, _encounterRandom.Next(14400) + 5600);
            }
            else if (hook == 21)
            {
                // STG/STGEVTP.BIN outmap.bin hook 21 (0x8b5ba0): reposition wandering Overworld actor 50 XZ to (V[37], V[38]).
                if (ResolveOrSpawnScriptActor(50) is { } wanderer)
                    wanderer.Position = new Vector3(ReadScriptRegister(37), wanderer.Position.Y, -ReadScriptRegister(38));
            }
            else if (hook == 22)
            {
                // STG/STGEVTP.BIN outmap.bin hook 22 (0x8b5c30): 17 Filgaia warp coordinates by CurrentMapSlice -> V[117..119].
                (int X, int Y, int Z)? coord = StageSlice switch
                {
                    1 => (12510, -150, 25290), 2 => (10758, -100, 12998), 3 => (445, -100, 15714),
                    4 => (11910, -99, 23130), 5 => (7010, -210, 11788), 6 => (14130, -300, 11890),
                    7 => (5468, -100, 15527), 8 => (18980, -199, 17780), 9 => (8256, -99, 6105),
                    10 => (15784, -99, 2030), 11 => (6694, -99, 14559), 12 => (7101, -119, 9630),
                    13 => (11944, -100, 21132), 14 => (9480, -207, 19560), 15 => (872, -99, 18994),
                    16 => (11290, -100, 7320), 17 => (8190, -294, 17695),
                    _ => null,
                };
                if (coord is { } c)
                {
                    WriteScriptRegister(117, c.X);
                    WriteScriptRegister(118, c.Y);
                    WriteScriptRegister(119, c.Z);
                }
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN outmap.bin hook 23 (0x8b5f30 / 0x8b5fd0): Filgaia Overworld reposition to (15017, 0, 5606) and mark V[1]=1 ready.
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? player))
                    player.Position = new Vector3(15017f, 0f, -5606f);
                WriteScriptRegister(1, 1);
            }
            else if (hook == 24)
            {
                // STG/STGEVTP.BIN outmap.bin hook 24 (0x8b6010): enable visibility/active bit 0x02 on Overworld actor V[1].
                HandleScriptActorVisible(a1, true);
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN outmap.bin hook 26 (0x8b68e0): set (V[2]==1) or clear (V[2]!=1) bit 0x04 on Overworld actor V[1].
                HandleScriptActorVisible(a1, a2 == 1);
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN outmap.bin hook 12 (0x8b3a70): set cutscene lock bit (0x00800000 on -29732(gp)).
                if (_eventVm is not null) _eventVm.CutsceneLockFlag = true;
            }
            else if (hook == 29)
            {
                // STG/STGEVTP.BIN outmap.bin hook 29 (0x8b7a80): Nidhogg / Filgaia world gate check -> V[1].
                bool ok = _content.World[31] != 0 && !(_content.World[3631] != 0 && _content.World[3660] != 0);
                WriteScriptRegister(1, ok ? 1 : 0);
            }
            else if (hook == 33)
            {
                // STG/STGEVTP.BIN outmap.bin hook 33 (0x8b7d50): stop active stage loop SFX 0x2006 (0x00802006).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 34)
            {
                // STG/STGEVTP.BIN outmap.bin hook 34 (0x8b7d90): Filgaia Horse mounted state (0x668318 != 0, matching SCUS_972.03 0x001F7B18 -> 0x2EF4A0) -> V[0].
                WriteScriptRegister(0, _content.World.ActiveTransport == Wild3Transport.Horse ? 1 : 0);
            }
            else if (hook == 35)
            {
                // STG/STGEVTP.BIN outmap.bin hook 35 (0x8b7dc0 -> 0x172e70): current map slice -> V[0].
                WriteScriptRegister(0, StageSlice);
            }
            else if (hook == 36)
            {
                // STG/STGEVTP.BIN outmap.bin hook 36 (0x8b7e70 -> 0x8b7df0): reposition Overworld actor V[1] to PS2 coords (V[2], V[3], V[4]).
                if (ResolveOrSpawnScriptActor(a1) is { } movedActor)
                    movedActor.Position = Ps2ToGodotPos(a2, a3, a4);
            }
            else if (hook == 40)
            {
                // STG/STGEVTP.BIN outmap.bin hook 40 (0x8b8490): player XZ distance to actor 98 < 100.0 -> V[0].
                bool near = false;
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? p) && _scriptActors.TryGetValue(98, out Node3D? a98))
                {
                    float dx = p.Position.X - a98.Position.X, dz = p.Position.Z - a98.Position.Z;
                    near = dx * dx + dz * dz < 100f * 100f;
                }
                WriteScriptRegister(0, near ? 1 : 0);
            }
            else if (hook == 30)
            {
                // STG/STGEVTP.BIN outmap.bin hook 30 (0x8b7af0): when V[2] == 0, clear Overworld event pause & cutscene lock.
                if (a2 == 0)
                {
                    _eventVm?.SetEventPauseFlag(false);
                    if (_eventVm is not null) _eventVm.CutsceneLockFlag = false;
                }
            }
            else if (hook == 41)
            {
                // STG/STGEVTP.BIN outmap.bin hook 41 (0x8b8520): nearest landmark actor 1..78 within XZ <= 200.0 -> V[0].
                int found = 0;
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? p))
                {
                    for (int aid = 1; aid < 79; aid++)
                    {
                        if (!_scriptActors.TryGetValue(aid, out Node3D? node) || !node.Visible) continue;
                        float dx = p.Position.X - node.Position.X, dz = p.Position.Z - node.Position.Z;
                        if (dx * dx + dz * dz <= 200f * 200f) { found = aid; break; }
                    }
                }
                WriteScriptRegister(0, found);
            }
            else if (hook is 43 or 44 or 45)
            {
                // STG/STGEVTP.BIN outmap.bin hooks 43 (0x8b2858), 44 (0x8b2a5c), 45 (0x8b2d4c): Filgaia vehicle/actor arrival completion -> V[0]=0, V[9]=1.
                WriteScriptRegister(0, 0);
                WriteScriptRegister(9, 1);
            }
            return;
        }
        if (stage == "t02.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN t02.bin hook 2 (0x8b03f0): toggle Jolly Roger ambient stage task -> V[0] = 1 (active) / 0 (stopped).
                _t02AmbientTaskActive = !_t02AmbientTaskActive;
                WriteScriptRegister(0, _t02AmbientTaskActive ? 1 : 0);
            }
            else if (hook == 14)
            {
                // STG/STGEVTP.BIN t02.bin hook 14 (0x8b2370): Jolly Roger solo-Virginia party split/restore via Flag 2170 & V[20..24].
                ToggleSoloVirginiaTownSplit(2170, setFlagOnSave: false);
            }
            else if (hook == 17)
            {
                // STG/STGEVTP.BIN t02.bin hook 17 (0x8b4a30 / 0x8b4ad0 -> 0x12e0c0): Jolly Roger camera-to-actor vector sync.
                if (_field is { Camera: { } cam02 } && _field.Actors.TryGetValue("0", out Node3D? p02))
                {
                    Vector3 target = p02.GlobalPosition + new Vector3(0f, 35f, 0f);
                    if (cam02.GlobalPosition.DistanceSquaredTo(target) > 1f)
                        cam02.LookAt(target, Vector3.Up);
                }
            }
            return;
        }
        if (stage == "t03.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN t03.bin hook 2 (0x8b0500): shortest signed 12-bit PS2 yaw delta [-2048..2048] (actor V[1] - player) -> ACC (-2 if missing).
                int targetActor = a1 == -1 ? (_eventVm?.CurrentEventIndex ?? -1) : a1;
                int delta = -2;
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? player) && _scriptActors.TryGetValue(targetActor, out Node3D? actor))
                {
                    int pAng = (int)MathF.Round(player.Rotation.Y * (2048f / MathF.PI));
                    int aAng = (int)MathF.Round(actor.Rotation.Y * (2048f / MathF.PI));
                    delta = ((aAng - pAng) % 4096 + 4096) % 4096;
                    if (delta > 2048) delta -= 4096;
                }
                _eventVm?.SetAccumulator(delta);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN t03.bin hook 3 (0x8b0590): clear EventPauseFlag (0x668DD2 = 0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN t03.bin hook 11 (0x8b1b80 -> 0x171970 SetFlag): Baskar Colony solo-Virginia party split/restore via Flag 623 & V[20..24].
                ToggleSoloVirginiaTownSplit(623, setFlagOnSave: true);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN t03.bin hook 9 (0x8b1ab0 -> 0x1b0aa0): clear shading/overlay flags on Baskar Colony cutscene prop slot 41.
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN t03.bin hook 13 (0x8b1d80 -> 0x171970 SetFlag): Baskar Colony solo-Virginia party split/restore via Flag 626 & V[20..24].
                ToggleSoloVirginiaTownSplit(626, setFlagOnSave: true);
            }
            else if (hook == 15)
            {
                // STG/STGEVTP.BIN t03.bin hook 15 (0x8b2550 -> 0x182f88): turn active talking Baskar NPC to face player.
                FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            return;
        }
        if (stage == "t09.bin")
        {
            if (hook == 3)
            {
                // STG/STGEVTP.BIN t09.bin hook 3 (0x8b02d0): mark stage task state flag 2(v1)=1.
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN t09.bin hook 7 (0x8b1140 / 0x8b1270): Gunner's Heaven / dock sync -> V[0] = 1 when ready.
                WriteScriptRegister(0, 1);
            }
            else if (hook is 11 or 12)
            {
                // STG/STGEVTP.BIN t09.bin hooks 11 (0x8b2a60) & 12 (0x8b2d60 -> 0x17b6f0): Gunner's Heaven Block 18 sprite-bank effect cues.
                _eventVm?.SetAccumulator(0);
            }
            return;
        }
        if (stage == "t98.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN t98.bin hook 1 (0x8b0080 -> 0x143970): EX File room sprite/object reset.
                _eventVm?.SetAccumulator(0);
            }
            else if (hook == 2)
            {
                // STG/STGEVTP.BIN t98.bin hook 2 (0x8b0090 -> 0x288680 -> 0x171970 SetFlag): set EX File room flags 1957, 1952, 1948.
                _content.World[1957] = 1;
                _content.World[1952] = 1;
                _content.World[1948] = 1;
            }
            return;
        }
        if (stage == "t99.bin")
        {
            if (hook == 4)
            {
                // STG/STGEVTP.BIN t99.bin hook 4 (0x8b0af0): toggle bit 31 (0x80000000) on -29732(gp).
                if (_eventVm is not null) _eventVm.CutsceneLockFlag = !_eventVm.CutsceneLockFlag;
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN t99.bin hook 6 (0x8b14b0 -> 0x288680): set attract flags 1957, 1952, 1948 preserving V[8].
                int savedV8 = ReadScriptRegister(8);
                _content.World[1957] = 1;
                _content.World[1952] = 1;
                _content.World[1948] = 1;
                WriteScriptRegister(8, savedV8);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN t99.bin hook 8 (0x8b15b0 / 0x8b1610): attract stage frame timer V[9]++ (init clears V[9]=0).
                WriteScriptRegister(9, ReadScriptRegister(9) + 1);
            }
            else if (hook is 1 or 2 or 5 or 7 or 9)
            {
                // STG/STGEVTP.BIN t99.bin hooks 1 (0x8b00e0), 2 (0x8b0410), 5 (0x8b0bd0), 7 (0x8b1550), 9 (0x8b1700): attract/title step completion -> V[1] = 1.
                WriteScriptRegister(1, 1);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN t99.bin hook 3 (0x8b0860): attract title idle-cycle defaults (V[2]=1, V[3]=20000, V[9]=3600).
                WriteScriptRegister(2, 1);
                WriteScriptRegister(3, 20000);
                WriteScriptRegister(9, 3600);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN t99.bin hook 13 (0x8b2110): attract stage boot init flag -> V[0] = 1.
                WriteScriptRegister(0, 1);
            }
            else if (hook == 14)
            {
                // STG/STGEVTP.BIN t99.bin hook 14 (0x8b21b0): explicit retail no-op (jr ra; nop).
            }
            return;
        }
        if (stage == "t10.bin")
        {
            if (hook is 1 or 2 or 3)
            {
                // STG/STGEVTP.BIN t10.bin hooks 1..3 (0x8b0080/0x8b0290/0x8b04a0): Gunner's Heaven arena party restore/backup (0x5BEDF0 <-> 0x607B90), clear cutscene lock, and zero V[45..54] (0x8b01f4..0x8b0250).
                if (!_content.World.RestorePartyFromArena(_content.Executable?.MediumStatBonuses))
                    _content.World.BackupPartyForArena();
                for (int r = 45; r <= 54; r++)
                    WriteScriptRegister(r, 0);
                if (_eventVm is not null) _eventVm.CutsceneLockFlag = false;
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN t10.bin hook 4 (0x8b06b0): accumulate last battle round count (0x005BEC68) into V[22] for Gunner's Heaven arena turn records.
                WriteScriptRegister(22, ReadScriptRegister(22) + _content.World.LastBattleRoundCount);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN t10.bin hook 7 (0x8b0d00): mirror EventPauseFlag (0x668DD2 -> 0x668DD0).
                WriteScriptRegister(0, (_eventVm?.EventPauseFlag ?? false) ? 1 : 0);
            }
            return;
        }
        if (stage == "t04.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN t04.bin hook 1 (0x8b0080): remove Drifter V[1] from active party roster and compact.
                RemovePartyMemberLocalHook(a1);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN t04.bin hook 3 (0x8b02a0): Filgaia 4096-cell World Map completion % -> V[1].
                WriteScriptRegister(1, _content.World.WorldMapExplorationPercent);
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN t04.bin hook 4 (0x8b0330): Claiborne solo-Virginia party split/restore via Flag 2293 & V[20..24].
                ToggleSoloVirginiaTownSplit(2293, setFlagOnSave: false);
            }
            return;
        }
        if (stage == "t07.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN t07.bin hook 1 (0x8b0080 -> 0x18cd90): count of item #139 -> V[2].
                WriteScriptRegister(2, _content.World.GetItemCount(139));
            }
            else if (hook == 2)
            {
                // STG/STGEVTP.BIN t07.bin hook 2 (0x8b00b0): Sandcraft/player PS2 XZ in [14793..15348] x [5398..5722] -> V[9].
                bool inZone = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p)
                    && p.Position.X >= 14793f && p.Position.X <= 15348f
                    && -p.Position.Z >= 5398f && -p.Position.Z <= 5722f;
                WriteScriptRegister(9, inZone ? 1 : 0);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN t07.bin hook 3 (0x8b0150): any empty slot in 4-member party roster -> V[20].
                var (_, s0, s1, s2, s3) = _content.World.GetScriptPartyRoster();
                WriteScriptRegister(20, (s0 < 0 || s1 < 0 || s2 < 0 || s3 < 0) ? 1 : 0);
            }
            return;
        }
        if (stage == "t13.bin" && hook == 2)
        {
            // STG/STGEVTP.BIN t13.bin hook 2 (0x8b0270): Humphrey's Peak solo-Virginia party split/restore via Flag 2602 & V[20..24].
            ToggleSoloVirginiaTownSplit(2602, setFlagOnSave: false);
            return;
        }
        if (stage == "d03.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d03.bin hook 1 (0x8b0590): reposition Shrine of Repose actor V[1] to PS2 (V[2], V[3], V[4]).
                if (ResolveOrSpawnScriptActor(a1) is { } shrineActor)
                    shrineActor.Position = Ps2ToGodotPos(a2, a3, a4);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d03.bin hook 10 (0x8b32e0, 13 calls): Shrine of Repose crystal state update + chime SFX 0x4027.
                _eventVm?.SetActorAnimState(a1, a2);
                PlaySfxClip(_content.ResolveRetailSfxClip(0x4027, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                WriteScriptRegister(20, 1);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d03.bin hook 13 (0x8b4510 / 0x8b45e0): Shrine of Repose actor V[1] linear slide by (V[2], V[3]).
                if (_scriptActors.TryGetValue(a1, out Node3D? s13))
                    s13.Position += Ps2ToGodotPos(a2, 0, a3);
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN d03.bin hook 23 (0x8b6e10): actor V[1] visibility flag 0x02 -> V[9].
                bool vis = _scriptActors.TryGetValue(a1, out Node3D? node) && node.Visible;
                WriteScriptRegister(9, vis ? 1 : 0);
            }
            else if (hook == 24)
            {
                // STG/STGEVTP.BIN d03.bin hook 24 (0x8b6e80 -> 0x12eb10): stop field camera shake & reset player state.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN d03.bin hook 26 (0x8b6f90): store (short)V[1] into 0x66460C.
                _eventVm?.SetStageMotionParam((short)a1);
            }
            else if (hook == 27)
            {
                // STG/STGEVTP.BIN d03.bin hook 27 (0x8b6fb0): read actor V[1] state halfword -> V[0].
                WriteScriptRegister(0, _eventVm?.ActorAnimationId(a1) ?? 0);
            }
            else if (hook == 33)
            {
                // STG/STGEVTP.BIN d03.bin hook 33 (0x1a3d50 / 0x1a3d60): verified retail NOP stub.
            }
            else if (hook == 36)
            {
                // STG/STGEVTP.BIN d03.bin hook 36 (0x8b9650): read 0x576690 -> V[26], reset 0x576690 = 1.
                WriteScriptRegister(26, _eventVm?.BattleStageParam ?? 1);
                _eventVm?.SetBattleStageParam(1);
            }
            else if (hook == 37)
            {
                // STG/STGEVTP.BIN d03.bin hook 37 (0x8b9680): store (short)V[26] into BattleStageParam (0x576690).
                _eventVm?.SetBattleStageParam((short)ReadScriptRegister(26));
            }
            return;
        }
        if (stage == "d05a.bin" && hook == 13)
        {
            // STG/STGEVTP.BIN d05a.bin hook 13 (0x00000000 / 0x00000000): verified null hook table slot.
            return;
        }
        if ((stage == "d05b.bin" && hook == 18) || (stage == "d05c.bin" && hook == 8))
        {
            // STG/STGEVTP.BIN d05b:18 (0x8b4b10) & d05c:8 (0x8b1eb0): Convergence Train frame counter V[10]++.
            WriteScriptRegister(10, ReadScriptRegister(10) + 1);
            return;
        }
        if (stage == "d05c.bin" && hook == 3)
        {
            // STG/STGEVTP.BIN d05c.bin hook 3 (0x8b0330): clear d05c cutscene sync register V[8] = 0.
            WriteScriptRegister(8, 0);
            return;
        }
        if (stage == "d05d.bin" && hook == 31)
        {
            // STG/STGEVTP.BIN d05d.bin hook 31 (0x8ba4e0): switch active roster to solo Jet (slot0=1, slots 1..3=-1, leader=1).
            _content.World.SetScriptPartyRoster(1, -1, -1, -1);
            SyncFieldAvatarAppearance();
            return;
        }
        if (stage == "d05d.bin" && hook == 32)
        {
            // STG/STGEVTP.BIN d05d.bin hook 32 (0x8ba550): select next incomplete branch from Flags[2039..2042] (2/0/1/3) -> V[9], clear V[8] = 0.
            int nextBranch = _content.World[2039] == 0 ? 2
                : _content.World[2040] == 0 ? 0
                : _content.World[2041] == 0 ? 1
                : 3;
            WriteScriptRegister(9, nextBranch);
            WriteScriptRegister(8, 0);
            return;
        }
        if ((stage == "d06.bin" && hook == 4) || (stage == "d11.bin" && hook == 6)
            || (stage == "d15.bin" && hook == 7) || (stage == "d23.bin" && hook == 19)
            || (stage == "d25.bin" && hook == 5) || (stage == "d26.bin" && hook == 3))
        {
            // STG/STGEVTP.BIN shared field hazard knockback query (SCUS_972.03 0x00664590 == 1 || 2) -> V[0].
            WriteScriptRegister(0, FieldKnockbackState is 1 or 2 ? 1 : 0);
            return;
        }
        if ((stage == "d06.bin" && hook == 21) || (stage == "d16.bin" && hook == 17)
            || (stage == "d18.bin" && hook == 28) || (stage == "d20.bin" && hook == 33))
        {
            // STG/STGEVTP.BIN shared hide/disable actor V[1] (d06:21 0x8b3d20, d16:17 0x8b2c90, d18:28 0x8b7ad0, d20:33 0x8b58c0).
            HandleScriptActorVisible(a1, false);
            return;
        }
        if ((stage == "d07.bin" && hook == 8) || (stage == "d26.bin" && hook == 10)
            || (stage == "d33.bin" && hook == 19) || (stage == "e04.bin" && hook == 4))
        {
            // STG/STGEVTP.BIN shared toggle actor V[0] flag 0x4000 by V[1] != 0 (d07:8 0x8b13c0, d26:10 0x8b2b50, d33:19 0x8b3e00, e04:4 0x8b1270).
            HandleScriptActorVisible(ReadScriptRegister(0), a1 != 0);
            return;
        }
        if ((stage == "d01.bin" && hook == 30) || (stage == "d04.bin" && hook is 13 or 23)
            || (stage == "d08.bin" && hook == 1) || (stage == "d11.bin" && hook == 5)
            || (stage == "d18.bin" && hook == 2) || (stage == "d23.bin" && hook == 1)
            || (stage == "d24.bin" && hook == 3) || (stage == "d34.bin" && hook == 5))
        {
            // STG/STGEVTP.BIN shared dungeon push/crank/climb interaction completion (clears lock bit on -29732(gp), writes V[0]=1).
            if (_eventVm is not null) _eventVm.CutsceneLockFlag = false;
            WriteScriptRegister(0, 1);
            return;
        }
        if ((stage == "d04.bin" && hook == 16) || (stage == "d35.bin" && hook == 7))
        {
            // STG/STGEVTP.BIN d04:16 (0x8b2950) & d35:7 (0x8b2c40): clear cutscene lock bit on -29732(gp).
            if (_eventVm is not null) _eventVm.CutsceneLockFlag = false;
            return;
        }
        if (stage == "d06.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d06.bin hook 1 (0x8b0ec0): set actor V[1] state halfword (198(actor)) = 10.
                _eventVm?.SetActorAnimState(a1, 10);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d06.bin hook 5 (0x8b1700): clear EventPauseFlag (0x668DD2 = 0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d06.bin hook 19 (0x8b3190 -> 0x12eb10..0x12ecb0): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN d06.bin hook 23 (0x8b3e60 -> 0x163e90): clear all 256 stage actor active flags (+124=0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 24)
            {
                // STG/STGEVTP.BIN d06.bin hook 24 (0x8b3ed0 / 0x8b3f30): 360-frame / confirm wait completion -> V[1] = 1.
                WriteScriptRegister(1, 1);
            }
            else if (hook == 31)
            {
                // STG/STGEVTP.BIN d06.bin hook 31 (0x8b79c0): if CurrentMapSlice == 49 -> V[25] = 0.
                if (StageSlice == 49) WriteScriptRegister(25, 0);
            }
            return;
        }
        if (stage == "d07.bin")
        {
            if (hook == 4)
            {
                // STG/STGEVTP.BIN d07.bin hook 4 (0x8b0c70): if Flag[51]!=0 position actor 111 at PS2 Y=-210.0f, else hide at -5000.0f.
                bool open51 = _content.World[51] != 0;
                HandleScriptActorVisible(111, open51);
                if (open51 && _scriptActors.TryGetValue(111, out Node3D? actor111))
                    actor111.Position = new Vector3(actor111.Position.X, 210f, actor111.Position.Z);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d07.bin hook 5 (0x8b0cf0): player PS2 Y < 700.0 -> ACC (1 if below 700, else 0).
                bool below = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p) && -p.Position.Y < 700f;
                _eventVm?.SetAccumulator(below ? 1 : 0);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d07.bin hook 9 (0x8b1450): switch active field leader to V[0] if present in party.
                if (_content.World.SetActiveLeaderByDrifterId(ReadScriptRegister(0), requireInParty: true))
                    SyncFieldAvatarAppearance();
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d07.bin hook 13 (0x8b21a0): when Flag[48]==0, V[23]==0 -> ClearFlag(50, 0x1719f0), else SetFlag(50, 0x171970).
                if (_content.World[48] == 0)
                    _content.World[50] = ReadScriptRegister(23) != 0 ? 1 : 0;
            }
            return;
        }
        if (stage == "d09.bin")
        {
            if (hook == 3)
            {
                // STG/STGEVTP.BIN d09.bin hook 3 (0x8b05e0 / 0x8b0640): if Flag[84]==0, clear puzzle register V[20]=0.
                if (_content.World[84] == 0) WriteScriptRegister(20, 0);
            }
            else if (hook is 2 or 19)
            {
                // STG/STGEVTP.BIN d09.bin hooks 2 (0x8b05a0 -> 0x12ee30) & 19 (0x8b05c0 -> 0x12eb10): clear field camera shake/effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d09.bin hook 8 (0x8b14d0 -> 0x230de0(V[28], V[29], 1)): retail field hazard damage & knockback.
                TriggerRetailFieldHazard(ReadScriptRegister(28), ReadScriptRegister(29), forceReapply: true);
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook is 21 or 22)
            {
                // STG/STGEVTP.BIN d09.bin hooks 21 (0x8b7a20) & 22 (0x8b7ad0): turn actor V[1] to face player, clear V[1]=0.
                WriteScriptRegister(1, 0);
                FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN d09.bin hook 23 (0x8b7b80): toggle V[29] (0 <-> 1).
                WriteScriptRegister(29, ReadScriptRegister(29) == 0 ? 1 : 0);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d09.bin hook 10 (0x8b1960 / 0x8b1060): fade out over 32 frames and hide actor V[20].
                HandleScriptActorVisible(ReadScriptRegister(20), false);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d09.bin hook 13 (0x8b2150, 14 calls): if V[1]==0 activate current actor (state=1),
                // else trigger retail field hazard 0x230de0(5, -1, 0) and clear pause flag (0x668DE2=0).
                if (a1 == 0)
                {
                    int activeActor = _eventVm?.CurrentEventIndex ?? 0;
                    if (_eventVm is not null && _eventVm.ActorAnimationId(activeActor) == 0)
                        _eventVm.SetActorAnimState(activeActor, 1);
                }
                else
                {
                    TriggerRetailFieldHazard(5, -1, forceReapply: false);
                    _eventVm?.SetEventPauseFlag(false);
                }
            }
            else if (hook is 15 or 17 or 18)
            {
                // STG/STGEVTP.BIN d09.bin hooks 15 (0x8b36b0), 17 (0x8b4ed0 -> 0x182f88), 18 (0x8b5820 -> 0x182db0):
                // Ark of Destiny actor facing/pose synchronization tasks.
                if (a1 > 0) FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 27)
            {
                // STG/STGEVTP.BIN d09.bin hook 27 (0x8b8840): clear V[20..27] = 0.
                for (int r = 20; r <= 27; r++) WriteScriptRegister(r, 0);
            }
            else if (hook == 31)
            {
                // STG/STGEVTP.BIN d09.bin hook 31 (0x8ba940): if Flag[2652]==0 && Flag[629]==0 -> ClearFlag(85, 0x1719f0).
                if (_content.World[2652] == 0 && _content.World[629] == 0)
                    _content.World[85] = 0;
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d09.bin hook 5 (0x8b1140): allocate lowest clear bit (0..31) in V[21].
                int mask = ReadScriptRegister(21);
                for (int bit = 0; bit < 32; bit++)
                {
                    if ((mask & (1 << bit)) == 0) { WriteScriptRegister(21, mask | (1 << bit)); break; }
                }
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d09.bin hook 7 (0x8b67c0 -> 0x171970): complete Ark of Destiny barrier sequence -> SetFlag(629).
                _content.World[629] = 1;
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN d09.bin hook 26 (0x8b80a0 -> 0x1719f0): while Flag[89] is clear, reset puzzle Flag[740] = 0.
                if (_content.World[89] == 0) _content.World[740] = 0;
            }
            else if (hook == 29)
            {
                // STG/STGEVTP.BIN d09.bin hook 29 (0x8b8470 -> 0x1719f0): while Flag[81] is clear, reset puzzle Flag[753] = 0.
                if (_content.World[81] == 0) _content.World[753] = 0;
            }
            else if (hook == 32)
            {
                // STG/STGEVTP.BIN d09.bin hook 32 (0x8ba980 / 0x8baa70 -> 0x182f88): turn actor V[1] to face player.
                FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            return;
        }
        if (stage == "d01.bin")
        {
            if (hook == 3)
            {
                // STG/STGEVTP.BIN d01.bin hook 3 (0x8b0590): Gob's Hideout player camera focus setup.
                WriteScriptRegister(1, -1); WriteScriptRegister(2, 0); WriteScriptRegister(3, -80);
                WriteScriptRegister(4, 0); WriteScriptRegister(5, 0x8000);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d01.bin hook 8 (0x8b0c20): player movement state byte (328(player)) -> ACC.
                _eventVm?.SetAccumulator(PlayerFieldMotionStateByte());
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d01.bin hook 12 (0x8b1380): test controller bit (1 << V[1]) against pad mask -> V[0] & ACC.
                int bit = a1 >= 0 && a1 < 31 ? (1 << a1) : 0;
                int pad = IsConfirmActionPressed() ? 0x00800000 : 0;
                int res = pad & bit;
                WriteScriptRegister(0, res);
                _eventVm?.SetAccumulator(res);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d01.bin hook 18 (0x8b1fb0): offset Gob's Hideout actor V[1] PS2 Y by V[2] * 0.05f (-30424(gp) = 0x3d4ccccd).
                int targetId = a1 == -1 ? StageSlice : a1;
                if (_scriptActors.TryGetValue(targetId, out Node3D? actor))
                    actor.Position = new Vector3(actor.Position.X, actor.Position.Y - a2 * 0.05f, actor.Position.Z);
            }
            return;
        }
        if (stage == "d02.bin")
        {
            if (hook is 3 or 5)
            {
                // STG/STGEVTP.BIN d02.bin hooks 3 (0x8b5490, 22 calls) & 5 (0x8b5a40, 12 calls): Ruin of Memories laser/switch cue (SFX 0x10194).
                PlaySfxClip(_content.ResolveRetailSfxClip(0x00010194, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN d02.bin hook 6 (0x8b67c0): clear bit 31 on V[24] (V[24] &= 0x7FFFFFFF).
                WriteScriptRegister(24, ReadScriptRegister(24) & 0x7FFFFFFF);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d02.bin hook 7 (0x8b67e0 -> 0x182f88): turn active talking Temple of Memory actor to face player.
                FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d02.bin hook 9 (0x8b6a50, Clive's Prologue): clear Clive's cutscene ailment & restore Clive HP to MaxHp (drifter 2: +348 -> +344).
                foreach (Wild3PartyMember m in _content.World.Party)
                    if (m.Drifter == 2) { m.Hp = m.MaxHp; break; }
            }
            else if (hook == 42)
            {
                // STG/STGEVTP.BIN d02.bin hook 42 (0x8b4340, Clive's Prologue): set Clive's cutscene ailment nibble (drifter 2 +361 |= 0x0F).
                _eventVm?.SetStageMotionParam(0x0F);
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN d02.bin hook 23 (0x8b3130, 22 calls): clear laser/switch index V[1] active byte.
                _d02SwitchesDisabled.Add(a1);
            }
            else if (hook == 25)
            {
                // STG/STGEVTP.BIN d02.bin hook 25 (0x8b34f0): 1-indexed bit test V[9] = (V[V[1]] >> (V[2] - 1)) & 1.
                int shift = Math.Clamp(a2 - 1, 0, 31);
                WriteScriptRegister(9, (ReadScriptRegister(a1) >> shift) & 1);
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN d02.bin hook 26 (0x8b3530): 1-indexed bit set V[V[1]] |= (1 << (V[2] - 1)).
                int shift = Math.Clamp(a2 - 1, 0, 31);
                WriteScriptRegister(a1, ReadScriptRegister(a1) | (1 << shift));
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d02.bin hook 8 (0x8b6880/0x8b68d0 -> 0x171970): Clive's Prologue Shrine puzzle sets Flag[25] = 1.
                _content.World[25] = 1;
            }
            else if (hook == 28)
            {
                // STG/STGEVTP.BIN d02.bin hook 28 (0x8b37d0/0x8b3860 -> 0x230de0(5, -1, 0)): Temple of Memory laser hazard gated by Flag[2037] == 0.
                if (_content.World[2037] == 0)
                    TriggerRetailFieldHazard(5, -1, forceReapply: false);
            }
            else if (hook == 46)
            {
                // STG/STGEVTP.BIN d02.bin hook 46 (0x8b3570): 1-indexed bit clear V[V[1]] &= ~(1 << (V[2] - 1)).
                int shift = Math.Clamp(a2 - 1, 0, 31);
                WriteScriptRegister(a1, ReadScriptRegister(a1) & ~(1 << shift));
            }
            return;
        }
        if (stage == "d04.bin")
        {
            if (hook == 7)
            {
                // STG/STGEVTP.BIN d04.bin hook 7 (0x8b0e10): activate Dissection Facility actor if idle.
                int activeActor = _eventVm?.CurrentEventIndex ?? 0;
                if (_eventVm is not null && _eventVm.ActorAnimationId(activeActor) == 0)
                    _eventVm.SetActorAnimState(activeActor, 1);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d04.bin hook 8 (0x8b1460, 2 calls): if V[1]==0 activate current actor,
                // else dismiss field tool, clear pause flag, and if Flag[384]==0 switch BGM to track 111.
                if (a1 == 0)
                {
                    int activeActor = _eventVm?.CurrentEventIndex ?? 0;
                    if (_eventVm is not null && _eventVm.ActorAnimationId(activeActor) == 0)
                        _eventVm.SetActorAnimState(activeActor, 1);
                }
                else
                {
                    _eventVm?.SetEventPauseFlag(false);
                    if (_content.World[384] == 0)
                    {
                        WriteScriptRegister(Wild3World.StageBgmRegister, 111);
                        _content.World.UnlockMusicBoxTrack(111);
                        if (_audio is not null && _content.LoadBgmTrack(111, maxSeconds: 0) is { } d04Bgm)
                            _audio.PlayMusic(d04Bgm, "bgm:111", _content.EffectiveBgmVolumeLinear);
                    }
                }
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d04.bin hook 10 (0x8b1c20 -> 0x230de0(5, -1, 0)): retail field hazard 5% HP damage & knockback.
                TriggerRetailFieldHazard(5, -1, forceReapply: false);
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d04.bin hook 11 (0x8b1fa0): Sacrificial Altar field puzzle state (0x6645A0) -> V[0] & ACC.
                int st = _eventVm?.StageMotionParam ?? 0;
                WriteScriptRegister(0, st);
                _eventVm?.SetAccumulator(st);
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d04.bin hook 12 (0x8b2020): Sacrificial Altar player camera focus setup (calls 0x1a67c0 / hook 2024).
                WriteScriptRegister(1, -1); WriteScriptRegister(2, 0); WriteScriptRegister(3, -80);
                WriteScriptRegister(4, 0); WriteScriptRegister(5, 0x8000);
            }
            else if (hook == 14)
            {
                // STG/STGEVTP.BIN d04.bin hook 14 (0x8b2840 -> 0x1ea2d0): sceVu0AddVector player position by PS2 (V[1], V[2], V[3]).
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? p))
                    p.Position += Ps2ToGodotPos(a1, a2, a3);
            }
            else if (hook == 17)
            {
                // STG/STGEVTP.BIN d04.bin hook 17 (0x8b2bc0): Sacrificial Altar Flag 381 gate -> V[0].
                WriteScriptRegister(0, _content.World[381] != 0 ? 1 : 0);
            }
            else if (hook == 20)
            {
                // STG/STGEVTP.BIN d04.bin hook 20 (0x8b30f0): test pad bit 0x80 -> ACC (1 if pressed, else 0).
                bool leftOrCancel = Input.IsActionPressed("ps_left") || Input.IsActionPressed("ui_left");
                _eventVm?.SetAccumulator(leftOrCancel ? 1 : 0);
            }
            return;
        }
        if (stage == "d12.bin")
        {
            if (hook == 6)
            {
                // STG/STGEVTP.BIN d12.bin hook 6 (0x8b24c0): field hazard knockback query (SCUS_972.03 0x00664590 == 1 || 2) -> V[20].
                WriteScriptRegister(20, FieldKnockbackState is 1 or 2 ? 1 : 0);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d12.bin hook 7 (0x8b2500): clear EventPauseFlag (0x668DD2 = 0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d12.bin hook 13 (0x8b3370 -> 0x171a60/0x171970): Gemstones/Cradle twin-actor alignment -> SetFlag(428).
                if (_content.World[428] == 0) _content.World[428] = 1;
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d12.bin hook 18 (0x8b4420): slice 121/129 -> V[25]=0; slice 125 -> V[27]=Flag[423].
                if (StageSlice is 121 or 129) WriteScriptRegister(25, 0);
                else if (StageSlice == 125) WriteScriptRegister(27, _content.World[423] != 0 ? 1 : 0);
            }
            return;
        }
        if (stage == "d11.bin")
        {
            if (hook == 4)
            {
                // STG/STGEVTP.BIN d11.bin hook 4 (0x8b0680, 2 calls): player inside current actor box shifted by (V[2], V[3], V[4]) -> ACC.
                int actorId = _eventVm?.CurrentEventIndex ?? -1;
                _eventVm?.SetAccumulator(IsPlayerInsideShiftedActorBox(actorId, a2, a3, a4) ? 1 : 0);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d11.bin hook 11 (0x8b1800 -> 0x172a90): restore stage room BGM / clear pause.
                _eventVm?.SetEventPauseFlag(false);
            }
            return;
        }
        if (stage == "d15.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d15.bin hook 1 (0x8b0240, 32 calls): snap stage prop actor V[1] visual transform to logical position.
                if (_scriptActors.TryGetValue(a1, out Node3D? prop) && _eventVm is not null)
                {
                    var pos = _eventVm.ActorPosition(a1);
                    prop.Position = new Vector3(pos.X, -pos.Y, -pos.Z);
                }
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN d15.bin hook 4 (0x8b05b0, 24 calls): write actor V[1] state halfword = V[2] (paired with d15:5 getter).
                _eventVm?.SetActorAnimState(a1, a2);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d15.bin hook 5 (0x8b0640, 9 calls): read actor V[2] state halfword into V[V[1]].
                if (a1 >= 0 && _eventVm is not null)
                    WriteScriptRegister(a1, _eventVm.ActorAnimationId(a2));
            }
            else if (hook == 16)
            {
                // STG/STGEVTP.BIN d15.bin hook 16 (0x8b2f20, 33 calls): set EventPauseFlag (0x664578 = 1) and reset camera pause state.
                _eventVm?.SetEventPauseFlag(true);
            }
            return;
        }
        if (stage == "d16.bin")
        {
            if (hook == 5)
            {
                // STG/STGEVTP.BIN d16.bin hook 5 (0x8b0970 -> 0x12ee30): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN d16.bin hook 6 (0x8b0990): EventPauseFlag (0x664578 == 1) -> ACC.
                _eventVm?.SetAccumulator((_eventVm.EventPauseFlag) ? 1 : 0);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d16.bin hook 11 (0x8b19a0 -> 0x235940/0x1988c0): Gemity camera & screen-effect pulse.
                _eventVm?.SetCameraShake(12, 2.5f);
            }
            else if (hook == 16)
            {
                // STG/STGEVTP.BIN d16.bin hook 16 (0x8b2c70): confirm/action button bit (-29824(gp) & 0x800000) -> ACC.
                _eventVm?.SetAccumulator(IsConfirmActionPressed() ? 1 : 0);
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN d16.bin hook 4 (0x8b0830): toggle room pressure-plate state V[20] (0 <-> 1).
                WriteScriptRegister(20, ReadScriptRegister(20) == 0 ? 1 : 0);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d16.bin hook 7 (0x8b09b0): when Flag[612] is clear, toggle pressure-plate state V[20] (0 <-> 1).
                if (_content.World[612] == 0)
                    WriteScriptRegister(20, ReadScriptRegister(20) == 0 ? 1 : 0);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d16.bin hook 8 (0x8b0be0): when Flag[613] is clear, set pressure-plate mask bit 0x10 in V[24].
                if (_content.World[613] == 0)
                    WriteScriptRegister(24, ReadScriptRegister(24) | 0x10);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d16.bin hook 9 (0x8b0e60): when Flag[616] is clear, set pressure-plate mask bit 0x10 in V[24].
                if (_content.World[616] == 0)
                    WriteScriptRegister(24, ReadScriptRegister(24) | 0x10);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d16.bin hook 13 (0x8b20d0): advance V[21] state when Flag[610] is clear.
                if (_content.World[610] == 0)
                    WriteScriptRegister(21, ReadScriptRegister(21) + 1);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d16.bin hook 18 (0x8b2d10): enable visibility/active flag 0x02 on actor V[1].
                HandleScriptActorVisible(a1, true);
            }
            return;
        }
        if (stage == "d13.bin")
        {
            if (hook == 18)
            {
                // STG/STGEVTP.BIN d13.bin hook 18 (0x8bb380): zero scale (+346=0) / hide party field models 0..3.
                HandleScriptActorVisible(0, false);
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d13.bin hook 19 (0x8bb3f0): restore full 1000‰ scale (+346=1000) / show party field models 0..3.
                HandleScriptActorVisible(0, true);
            }
            else if (hook == 31)
            {
                // STG/STGEVTP.BIN d13.bin hook 31 (0x8be410 / 0x8be470, 5 calls): Demondor Pillar follower sync on actors 117..119.
                for (int aid = 117; aid <= 119; aid++)
                    FaceActorTowardPlayer(aid, reverseToPlayer: false);
            }
            else if (hook == 33)
            {
                // STG/STGEVTP.BIN d13.bin hook 33 (0x8beb40): read 0x576690 -> V[20], reset 0x576690 = 1.
                WriteScriptRegister(20, _eventVm?.BattleStageParam ?? 1);
                _eventVm?.SetBattleStageParam(1);
            }
            else if (hook == 34)
            {
                // STG/STGEVTP.BIN d13.bin hook 34 (0x8beb70): save (short)V[20] -> 0x576690.
                _eventVm?.SetBattleStageParam((short)ReadScriptRegister(20));
            }
            else if (hook == 35)
            {
                // STG/STGEVTP.BIN d13.bin hook 35 (0x8beb90 -> 0x18cec0): current Migrant Level (min(20, MigrantSeals + 1)) -> V[0].
                WriteScriptRegister(0, _content.World.EffectiveMigrantLevel);
            }
            return;
        }
        if (stage == "d14.bin")
        {
            if (hook == 7)
            {
                // STG/STGEVTP.BIN d14.bin hook 7 (0x8b0980, 6 calls): consume V[22] into actor slot and clear V[22]=0.
                WriteScriptRegister(22, 0);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d14.bin hook 8 (0x8b0db0 -> 0x12eb10): start 100-frame, 10.0f field earthquake.
                _eventVm?.SetCameraShake(100, 10f);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d14.bin hook 9 (0x8b0e00): turn actor V[1] to face player, clear V[1]=0.
                WriteScriptRegister(1, 0);
                FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d14.bin hook 10 (0x8b0eb0): turn player to face actor V[1], clear V[1]=0.
                WriteScriptRegister(1, 0);
                FaceActorTowardPlayer(a1, reverseToPlayer: true);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d14.bin hook 11 (0x8b0f50 -> 0x171970): SetFlag(58).
                _content.World[58] = 1;
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d14.bin hook 12 (0x8b11a0 / 0x8b1200): frame counter incrementing V[1]++ (0x66B274).
                WriteScriptRegister(1, ReadScriptRegister(1) + 1);
            }
            return;
        }
        if (stage == "d17.bin")
        {
            if (hook == 4)
            {
                // STG/STGEVTP.BIN d17.bin hook 4 (0x8b0560..0x8b0988): puzzle switch-column completion updates V[9].
                WriteScriptRegister(9, Math.Max(1, ReadScriptRegister(9)));
                return;
            }
            if (hook == 5)
            {
                // STG/STGEVTP.BIN d17.bin hook 5 (0x8b12a0): consume puzzle trigger V[20] and clear V[20] = 0.
                WriteScriptRegister(20, 0);
                return;
            }
            if (hook is 6 or 7 or 8)
            {
                // STG/STGEVTP.BIN d17.bin hooks 6 (0x8b1ad0), 7 (0x8b2770), 8 (0x8b3520): clear Flag[627] and reset puzzle registers V[24]=0, V[21]=0 (+ V[23]=0 on hook 7).
                _content.World[627] = 0;
                WriteScriptRegister(24, 0);
                WriteScriptRegister(21, 0);
                if (hook == 7) WriteScriptRegister(23, 0);
                return;
            }
            if (hook == 9)
            {
                // STG/STGEVTP.BIN d17.bin hook 9 (0x8b0bd0): consume V[29]=0 and report V[9]=1 when Flag[630] is evaluated.
                WriteScriptRegister(29, 0);
                WriteScriptRegister(9, 1);
                return;
            }
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d17.bin hook 1 (0x8b00e0 -> 0x12ee30): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 2)
            {
                // STG/STGEVTP.BIN d17.bin hook 2 (0x8b0100 -> 0x230de0(V[28], V[29], 0)): read & clear V[28]/V[29], trigger field hazard.
                int hpPct = ReadScriptRegister(28);
                int kbDir = ReadScriptRegister(29);
                WriteScriptRegister(28, 0);
                WriteScriptRegister(29, 0);
                TriggerRetailFieldHazard(hpPct, kbDir, forceReapply: false);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d17.bin hook 11 (0x8b4140, 8 calls): mark switch index V[22] active and clear V[22]=0.
                int sw = ReadScriptRegister(22);
                if (sw >= 0) _d17SwitchesActivated.Add(sw);
                WriteScriptRegister(22, 0);
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d17.bin hook 12 (0x8b0140 -> 0x230dc0): clear field hazard invuln/knockback state (0x664520/0x664526 = 0).
                ClearFieldKnockbackState();
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 17)
            {
                // STG/STGEVTP.BIN d17.bin hook 17 (0x8b6350 -> 0x182f88): face slice actor (638->104, 640->105, 643->106) toward player.
                int faceActor = StageSlice switch { 643 => 106, 640 => 105, 638 => 104, _ => -1 };
                if (faceActor >= 0) FaceActorTowardPlayer(faceActor, reverseToPlayer: false);
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d17.bin hook 19 (0x8b6b90): V[24] = 0.
                WriteScriptRegister(24, 0);
            }
            else if (hook == 20)
            {
                // STG/STGEVTP.BIN d17.bin hook 20 (0x8b6ba0): V[24] = 1.
                WriteScriptRegister(24, 1);
            }
            else if (hook == 21)
            {
                // STG/STGEVTP.BIN d17.bin hook 21 (0x8b6bc0): if Flag[632]==0 -> V[21]=1, V[24]=1, V[25]=8, V[26]=0.
                if (_content.World[632] == 0)
                {
                    WriteScriptRegister(21, 1); WriteScriptRegister(24, 1);
                    WriteScriptRegister(25, 8); WriteScriptRegister(26, 0);
                }
            }
            else if (hook == 22)
            {
                // STG/STGEVTP.BIN d17.bin hook 22 (0x8b6c10): if Flag[630]==0 -> init puzzle state V[21..26,29].
                if (_content.World[630] == 0)
                {
                    WriteScriptRegister(21, 1); WriteScriptRegister(22, 0); WriteScriptRegister(23, 0);
                    WriteScriptRegister(24, 1); WriteScriptRegister(25, 10); WriteScriptRegister(26, 0); WriteScriptRegister(29, 1);
                }
            }
            else if (hook == 23)
            {
                // STG/STGEVTP.BIN d17.bin hook 23 (0x8b6c80): if Flag[631]==0 -> init puzzle state V[21..26,29].
                if (_content.World[631] == 0)
                {
                    WriteScriptRegister(21, 1); WriteScriptRegister(22, 0); WriteScriptRegister(23, 0);
                    WriteScriptRegister(24, 1); WriteScriptRegister(25, 13); WriteScriptRegister(26, 0); WriteScriptRegister(29, 1);
                }
            }
            return;
        }
        if (stage == "d18.bin")
        {
            if (hook == 12)
            {
                // STG/STGEVTP.BIN d18.bin hook 12 (0x8b3060): field hazard idle check (SCUS_972.03 0x00664520 == 0) -> V[0].
                WriteScriptRegister(0, !FieldHazardActive ? 1 : 0);
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN d18.bin hook 26 (0x8b7960): remove Drifter V[1] from active party roster and compact.
                RemovePartyMemberLocalHook(a1);
            }
            else if (hook == 27)
            {
                // STG/STGEVTP.BIN d18.bin hook 27 (0x8b7ab0): restore Gallows (3) into party slot 3.
                _content.World.SetScriptPartySlot(3, 3);
            }
            else if (hook == 29)
            {
                // STG/STGEVTP.BIN d18.bin hook 29 (0x8b7b50): enable visibility/active flag 0x02 on actor V[1].
                HandleScriptActorVisible(a1, true);
            }
            return;
        }
        if (stage == "d20.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN d20.bin hook 2 (0x8b0190): when V[29]==2, reset 8-tile puzzle state and clear V[29]=0.
                if (ReadScriptRegister(29) == 2)
                {
                    _d20SequenceBuffer.Clear();
                    WriteScriptRegister(29, 0);
                }
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN d20.bin hook 4 (0x8b0400/0x8b0440): when Flag[73]==0 and V[29]!=0, consume V[29]=0.
                if (_content.World[73] == 0 && ReadScriptRegister(29) != 0)
                    WriteScriptRegister(29, 0);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d20.bin hook 9 (0x8b0b40 -> 0x171970): when Flag[72]==0, set Flag[72]=1 and Flag[628]=1.
                if (_content.World[72] == 0)
                {
                    _content.World[72] = 1;
                    _content.World[628] = 1;
                }
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN d20.bin hook 3 (0x8b0300): when Flag[73]==0, initialize & shuffle 8-tile puzzle permutation [0..7].
                if (_content.World[73] == 0)
                {
                    for (int i = 0; i < _d20TileOrder.Length; i++) _d20TileOrder[i] = (byte)i;
                    for (int i = _d20TileOrder.Length - 1; i > 0; i--)
                    {
                        int j = _encounterRandom.Next(i + 1);
                        (_d20TileOrder[i], _d20TileOrder[j]) = (_d20TileOrder[j], _d20TileOrder[i]);
                    }
                }
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d20.bin hook 7 (0x8b0a40): when Flag[74]==0 and player PS2 XZ in [165..395] x [585..815], zero-extend V[21].
                if (_content.World[74] == 0 && _field is not null && _field.Actors.TryGetValue("0", out Node3D? p20)
                    && p20.Position.X > 165f && p20.Position.X < 395f
                    && -p20.Position.Z > 585f && -p20.Position.Z < 815f)
                {
                    WriteScriptRegister(21, ReadScriptRegister(21) & 0xFFFF);
                }
            }
            else if (hook is 1 or 17 or 24)
            {
                // STG/STGEVTP.BIN d20.bin hooks 1 (0x8b36a0), 17 (0x8b3b10 -> 0x1988c0), 24 (0x8b2da0 -> 0x182f88):
                // Cradle actor motion, screen-effect pulse, and player-facing sync.
                if (hook == 17) _eventVm?.SetCameraShake(10, 2.0f);
                else if (a1 > 0) FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d20.bin hook 5 (0x8b0850, 8 calls): record (byte)V[1] into stage sequence buffer and clear V[1]=0.
                _d20SequenceBuffer.Add((byte)(a1 & 0xFF));
                WriteScriptRegister(1, 0);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d20.bin hook 8 (0x8b0af0 -> 0x230de0(5, -1, 1)): retail field hazard 5% HP damage & knockback.
                TriggerRetailFieldHazard(5, -1, forceReapply: true);
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d20.bin hook 10 (0x8b0dc0): V[9]=1 if EventPauseFlag==1 and player XZ is inside actor 70's trigger box, else 0.
                bool inside = _eventVm is { EventPauseFlag: true } && IsPlayerInsideShiftedActorBox(70, 0, 0, 0);
                WriteScriptRegister(9, inside ? 1 : 0);
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d20.bin hook 12 (0x8b0fc0 -> 0x12ee30): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d20.bin hook 13 (0x8b0fe0 / 0x8b1140): if V[20]==-1 play stage SFX 0x100A0, clear V[20]=0 & puzzle buffer.
                if (ReadScriptRegister(20) == -1)
                {
                    PlaySfxClip(_content.ResolveRetailSfxClip(0x000100A0, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                    WriteScriptRegister(20, 0);
                    _d20SequenceBuffer.Clear();
                }
            }
            else if (hook == 16)
            {
                // STG/STGEVTP.BIN d20.bin hook 16 (0x8b2d50): park actor V[20] offscreen at PS2 Y = -5000.0f.
                HandleScriptActorVisible(ReadScriptRegister(20), false);
            }
            else if (hook == 21)
            {
                // STG/STGEVTP.BIN d20.bin hook 21 (0x8b2840): consume puzzle trigger V[22] (1 or 2) and clear V[22] = 0.
                WriteScriptRegister(22, 0);
            }
            else if (hook == 22)
            {
                // STG/STGEVTP.BIN d20.bin hook 22 (0x8b2b90, 25 calls): 30-bit puzzle bitmask on V[20] -> ACC (bits 0..11 == 0 && bits 17..29 == 1).
                int mask = ReadScriptRegister(20);
                bool solved = (mask & 0x00000FFF) == 0 && (mask & 0x3FFE0000) == 0x3FFE0000;
                _eventVm?.SetAccumulator(solved ? 1 : 0);
            }
            else if (hook == 25)
            {
                // STG/STGEVTP.BIN d20.bin hook 25 (0x8b41f0): toggle actor V[1] state halfword (0 <-> 1) and clear V[1]=0.
                if (a1 != 0 && _eventVm is not null)
                {
                    WriteScriptRegister(1, 0);
                    _eventVm.SetActorAnimState(a1, _eventVm.ActorAnimationId(a1) == 0 ? 1 : 0);
                }
            }
            else if (hook == 28)
            {
                // STG/STGEVTP.BIN d20.bin hook 28 (0x8b5810): explicit retail no-op (jr ra; lw v0, -29720(gp)).
            }
            else if (hook == 29)
            {
                // STG/STGEVTP.BIN d20.bin hook 29 (0x8b5820): confirm/action button bit (-29824(gp) & 0x800000) -> ACC.
                _eventVm?.SetAccumulator(IsConfirmActionPressed() ? 1 : 0);
            }
            else if (hook == 30)
            {
                // STG/STGEVTP.BIN d20.bin hook 30 (0x8b5840): clear Virginia's cutscene ailment & restore Virginia VIT to 100 (drifter 0 +414 = 100).
                foreach (Wild3PartyMember m in _content.World.Party)
                    if (m.Drifter == 0) { m.Vit = 100; break; }
            }
            else if (hook == 31)
            {
                // STG/STGEVTP.BIN d20.bin hook 31 (0x8b5880 -> 0x1176f0): screen fade in progress -> ACC.
                _eventVm?.SetAccumulator(_fadeActive ? 1 : 0);
            }
            else if (hook == 32)
            {
                // STG/STGEVTP.BIN d20.bin hook 32 (0x8b58a0): player carrying block (328(player) == 42) -> ACC.
                _eventVm?.SetAccumulator(PlayerFieldMotionStateByte() == 42 ? 1 : 0);
            }
            else if (hook == 34)
            {
                // STG/STGEVTP.BIN d20.bin hook 34 (0x8b5940): enable visibility/active flag 0x02 on actor V[1].
                HandleScriptActorVisible(a1, true);
            }
            else if (hook == 35)
            {
                // STG/STGEVTP.BIN d20.bin hook 35 (0x8b59c0): set stage fade ramp state (0x664660=99, 0x664662=128).
                _eventVm?.SetStageMotionParam(99);
            }
            else if (hook == 39)
            {
                // STG/STGEVTP.BIN d20.bin hook 39 (0x8ba4b0 -> 0x1719f0): if Flag[78]==0 -> ClearFlag(736..739).
                if (_content.World[78] == 0)
                {
                    _content.World[736] = 0;
                    _content.World[737] = 0;
                    _content.World[738] = 0;
                    _content.World[739] = 0;
                }
            }
            else if (hook == 40)
            {
                // STG/STGEVTP.BIN d20.bin hook 40 (0x8ba500): clear V[20..23] = 0.
                WriteScriptRegister(20, 0);
                WriteScriptRegister(21, 0);
                WriteScriptRegister(22, 0);
                WriteScriptRegister(23, 0);
            }
            else if (hook == 41)
            {
                // STG/STGEVTP.BIN d20.bin hook 41 (0x8ba550): V[20] = -1, V[21] = 0.
                WriteScriptRegister(20, -1);
                WriteScriptRegister(21, 0);
            }
            else if (hook == 43)
            {
                // STG/STGEVTP.BIN d20.bin hook 43 (0x8ba530): V[21] = 0, V[29] = 2.
                WriteScriptRegister(21, 0);
                WriteScriptRegister(29, 2);
            }
            else if (hook == 58)
            {
                // STG/STGEVTP.BIN d20.bin hook 58 (0x8bddd0): if cutscene/event pause active -> V[9] = 1.
                if (ScriptCutsceneActive || (_eventVm?.EventPauseFlag ?? false))
                    WriteScriptRegister(9, 1);
            }
            return;
        }
        if (stage == "d22.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d22.bin hook 1 (0x8b00e0 -> 0x12ee30): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN d22.bin hook 3 (0x8b05e0 / 0x8b0700): 32-frame puzzle rotation completion -> V[9] = 1.
                WriteScriptRegister(9, 1);
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN d22.bin hook 4: player movement state byte (328(player)) -> ACC.
                _eventVm?.SetAccumulator(PlayerFieldMotionStateByte());
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN d22.bin hook 6 (0x8b08f0..0x8b0aec): if Flag[622]==0 && V[22]!=0, set pressure-plate bit (1 << (eventId - 231)) in V[20].
                if (_content.World[622] == 0 && ReadScriptRegister(22) != 0)
                {
                    int bit = Math.Clamp((_eventVm?.CurrentEventIndex ?? 231) - 231, 0, 15);
                    WriteScriptRegister(20, ReadScriptRegister(20) | (1 << bit));
                }
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d22.bin hook 10 (0x8b1740): player PS2 XZ in [210..280] x [1680..1750] -> V[9].
                bool inRect = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p)
                    && p.Position.X >= 210f && p.Position.X <= 280f
                    && -p.Position.Z >= 1680f && -p.Position.Z <= 1750f;
                WriteScriptRegister(9, inRect ? 1 : 0);
            }
            return;
        }
        if (stage == "d23.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN d23.bin hook 2 (0x8b0ae0 -> 0x230de0(5, -1, 0)): retail field hazard 5% HP damage & knockback.
                TriggerRetailFieldHazard(5, -1, forceReapply: false);
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN d23.bin hook 3 (0x8b0b50): EventPauseFlag (0x664578 == 1) -> V[0].
                WriteScriptRegister(0, (_eventVm?.EventPauseFlag ?? false) ? 1 : 0);
            }
            else if (hook == 4)
            {
                // STG/STGEVTP.BIN d23.bin hook 4 (0x8b0b80): player inside current actor box shifted by (V[2], V[3], V[4]) -> ACC.
                int actorId = _eventVm?.CurrentEventIndex ?? -1;
                _eventVm?.SetAccumulator(IsPlayerInsideShiftedActorBox(actorId, a2, a3, a4) ? 1 : 0);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d23.bin hook 5 (0x8b0cc0): confirm/action button bit (-29824(gp) & 0x800000) -> V[0], ACC=0.
                WriteScriptRegister(0, IsConfirmActionPressed() ? 1 : 0);
                _eventVm?.SetAccumulator(0);
            }
            return;
        }
        if (stage == "d24.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN d24.bin hook 2 (0x8b01e0, 7 calls): player movement state byte (328(player)) -> ACC.
                _eventVm?.SetAccumulator(PlayerFieldMotionStateByte());
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN d24.bin hook 6: clear EventPauseFlag (0x668DD2 = 0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d24.bin hook 8 (0x8b1380 -> 0x12eb10): start 100-frame, 10.0f field earthquake.
                _eventVm?.SetCameraShake(100, 10f);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d24.bin hook 9 (0x8b13f0): convert player yaw (radians) to PS2 0..4095 angle (yaw * 2048/PI) into V[V[1]].
                float yaw = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p) ? p.Rotation.Y : 0f;
                int ps2Angle = (int)(yaw * (2048f / MathF.PI));
                if (a1 >= 0 && a1 < _content.World.ScriptRegisters.Count)
                    WriteScriptRegister(a1, ps2Angle);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d24.bin hook 10 (0x8b1590): if CurrentMapSlice == 714 -> V[25] = 0.
                if (StageSlice == 714) WriteScriptRegister(25, 0);
            }
            return;
        }
        if (stage == "d25.bin")
        {
            if (hook == 3)
            {
                // STG/STGEVTP.BIN d25.bin hook 3 (0x8b0830/0x8b08a0): Yggdrasil slices 831/836/841/843 puzzle completion -> V[25] = 1 (or 0 on reset V[2]==2).
                if (a2 == 2) WriteScriptRegister(25, 0);
                else if (StageSlice is 831 or 836 or 841 or 843) WriteScriptRegister(25, 1);
            }
            else if (hook == 6)
            {
                // STG/STGEVTP.BIN d25.bin hook 6: clear EventPauseFlag (0x668DD2 = 0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d25.bin hook 7 (0x8b2560): player movement state byte (328(player)) -> ACC.
                _eventVm?.SetAccumulator(PlayerFieldMotionStateByte());
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d25.bin hook 8 (0x8b2570 -> 0x12eb10..0x12ecb0): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
                _eventVm?.SetEventPauseFlag(false);
            }
            return;
        }
        if (stage == "d31.bin" && hook == 2)
        {
            // STG/STGEVTP.BIN d31.bin hook 2 (0x8b0420 -> 0x230de0(5, 0/2/4/6, 0)): retail 5% HP directional knockback hazard.
            TriggerRetailFieldHazard(5, 0, forceReapply: false);
            return;
        }
        if (stage == "d31.bin" && hook == 5)
        {
            // STG/STGEVTP.BIN d31.bin hook 5 (0x8b1200 -> 0x230de0(5, -2, 0)): retail 5% HP hazard damage without knockback (dir=-2).
            TriggerRetailFieldHazard(5, -2, forceReapply: false);
            return;
        }
        if (stage == "d31.bin" && hook == 6)
        {
            // STG/STGEVTP.BIN d31.bin hook 6 (0x8b13c0 -> 0x12eb10..0x12ecb0): clear field camera shake & screen effects.
            _eventVm?.SetCameraShake(0, 0f);
            _eventVm?.SetEventPauseFlag(false);
            return;
        }
        if (stage == "d19.bin" && hook == 14)
        {
            // STG/STGEVTP.BIN d19.bin hook 14 (0x8b38c0): set Virginia's cutscene ailment nibble=1 & drain Virginia VIT to 0 (drifter 0 +414 = 0).
            foreach (Wild3PartyMember m in _content.World.Party)
                if (m.Drifter == 0) { m.Vit = 0; break; }
            return;
        }
        if (stage == "d19.bin" && hook == 17)
        {
            // STG/STGEVTP.BIN d19.bin hook 17 (0x8b48d0): test actor/player X in [455.0f, 910.0f] -> V[20] = 1 else 0.
            bool inZone = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p19) && p19.Position.X is >= 455f and <= 910f;
            WriteScriptRegister(20, inZone ? 1 : 0);
            return;
        }
        if (stage == "d29.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d29.bin hook 1 (0x8b0080): copy current map slice ID into V[0].
                WriteScriptRegister(0, StageSlice);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d29.bin hook 7 (0x8b1210/0x8b12f0): set tool-trigger register V[125] = 99 and increment V[20].
                WriteScriptRegister(125, 99);
                WriteScriptRegister(20, ReadScriptRegister(20) + 1);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d29.bin hook 9 (0x8b1ae0 -> 0x230de0(5, -1, 1)): retail 5% HP field hazard & knockback.
                TriggerRetailFieldHazard(5, -1, forceReapply: true);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d29.bin hook 13 (0x8b2390/0x8b2440): button-sequence minigame completion (V[0]=1, V[5]=remaining seconds).
                WriteScriptRegister(0, 1);
                if (ReadScriptRegister(5) <= 0) WriteScriptRegister(5, 10);
            }
            return;
        }
        if (stage == "d21.bin" && hook == 4)
        {
            // STG/STGEVTP.BIN d21.bin hook 4 (0x8b09c0): set camera/water-plane Y offset -80.0f relative to player PS2 Y.
            _eventVm?.SetStageMotionParam(-80);
            return;
        }
        if ((stage == "d19.bin" && hook == 15) || (stage == "d35.bin" && hook == 9) || (stage == "d38.bin" && hook == 10))
        {
            // STG/STGEVTP.BIN d19:15 (0x8b3950), d35:9 (0x8b2db0), d38:10 (0x8b1d00): player carrying block (328/340 == 42) -> V[5].
            WriteScriptRegister(5, PlayerFieldMotionStateByte() == 42 ? 1 : 0);
            return;
        }
        if (stage == "d38.bin")
        {
            if (hook == 6)
            {
                // STG/STGEVTP.BIN d38.bin hook 6 (0x8b1ab0, Deus Ex Machina): drain all active party members to 1 HP & 0 VIT (344=1, 352=1, 414=0).
                for (int pi = 0; pi < _content.World.Party.Count; pi++)
                {
                    Wild3PartyMember m = _content.World.Party[pi];
                    m.Hp = 1;
                    m.Vit = 0;
                }
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d38.bin hook 7 (0x8b1b20 -> 0x1439e0): restore normal opaque visibility on actors 110..113.
                for (int aid = 110; aid < 114; aid++) HandleScriptActorVisible(aid, true);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d38.bin hook 8 (0x8b1ba0 -> 0x1439e0): restore normal opaque visibility on actors 268..272.
                for (int aid = 268; aid < 273; aid++) HandleScriptActorVisible(aid, true);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d38.bin hook 9 (0x8b1c20 -> 0x1439e0): restore normal opaque visibility on actors 382..386.
                for (int aid = 382; aid < 387; aid++) HandleScriptActorVisible(aid, true);
            }
            return;
        }
        if (stage == "d26.bin" && hook == 4)
        {
            // STG/STGEVTP.BIN d26.bin hook 4: clear EventPauseFlag (0x668DD2 = 0).
            _eventVm?.SetEventPauseFlag(false);
            return;
        }
        if (stage == "d26.bin" && hook == 8)
        {
            // STG/STGEVTP.BIN d26.bin hook 8 (0x8b1dd0 -> 0x1719f0): if CurrentMapSlice == 556 -> ClearFlag(558) & ClearFlag(559).
            if (StageSlice == 556) { _content.World[558] = 0; _content.World[559] = 0; }
            return;
        }
        if (stage == "d27.bin" && hook == 8)
        {
            // STG/STGEVTP.BIN d27.bin hook 8 (0x8b0ec0): add count of equipped Mediums across all 4 Drifters (3 slots each) to V[20].
            WriteScriptRegister(20, ReadScriptRegister(20) + _content.World.CountEquippedMediums());
            return;
        }
        if (stage == "d28.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d28.bin hook 1 (0x8b0080 -> 0x182a68): Yggdrasil actor V[1] pose matrix sync.
                if (a1 > 0) FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN d28.bin hook 3 (0x8b06a0 -> 0x235940/0x1988c0): Yggdrasil camera & screen-effect pulse.
                _eventVm?.SetCameraShake(14, 3.0f);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d28.bin hook 10 (0x8b33c0): player inside actor V[1] box shifted by (V[2], V[3], V[4]) -> V[0].
                WriteScriptRegister(0, IsPlayerInsideShiftedActorBox(a1, a2, a3, a4) ? 1 : 0);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d28.bin hook 11 (0x8b3570 -> 0x12eb10..0x12ecb0): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d28.bin hook 18 (0x8b71c0): active dash/tool state (0x006647DC) -> V[0].
                WriteScriptRegister(0, _acceleratorTimer > 0f ? 1 : 0);
            }
            else if (hook == 20)
            {
                // STG/STGEVTP.BIN d28.bin hook 20 (0x8b76a0): if CurrentMapSlice == 797 -> V[27] = 0.
                if (StageSlice == 797) WriteScriptRegister(27, 0);
            }
            return;
        }
        if (stage == "d30.bin")
        {
            if (hook is 8 or 9 or 10)
            {
                // STG/STGEVTP.BIN d30.bin hooks 8 (0x8b1eb0), 9 (0x8b32e0), 10 (0x8b4310, 7 calls total):
                // actor V[1] facing & camera-focus tracking tasks.
                if (a1 > 0) FaceActorTowardPlayer(a1, reverseToPlayer: false);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d30.bin hook 18 (0x8b89b0, 8 calls): party slot V[1] active check -> V[0].
                bool active = a1 >= 0 && a1 < _content.World.Party.Count;
                WriteScriptRegister(0, active ? 1 : 0);
            }
            return;
        }
        if (stage == "d31.bin" && hook == 8)
        {
            // STG/STGEVTP.BIN d31.bin hook 8 (0x8b2280): if CurrentMapSlice == 567 -> V[25] = 0.
            if (StageSlice == 567) WriteScriptRegister(25, 0);
            return;
        }
        if (stage == "d32.bin")
        {
            if (hook == 2)
            {
                // STG/STGEVTP.BIN d32.bin hook 2 (0x8b05e0 -> 0x230de0(5, 0/2/4/6, 0)): retail 5% HP directional knockback hazard.
                TriggerRetailFieldHazard(5, 0, forceReapply: false);
            }
            else if (hook is 7 or 9)
            {
                // STG/STGEVTP.BIN d32.bin hooks 7 (0x8b1490) & 9 (0x8b2340): read actor V[1] state halfword -> V[9].
                WriteScriptRegister(9, _eventVm?.ActorAnimationId(a1) ?? 0);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d32.bin hook 8 (0x8b22e0): store (short)V[2] into actor V[1] state halfword (200(actor)).
                _eventVm?.SetActorAnimState(a1, (short)a2);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d32.bin hook 10 (0x8b23b0): actor V[1] visibility flag 0x02 -> V[9].
                bool vis = _scriptActors.TryGetValue(a1, out Node3D? node) && node.Visible;
                WriteScriptRegister(9, vis ? 1 : 0);
            }
            else if (hook == 17)
            {
                // STG/STGEVTP.BIN d32.bin hook 17 (0x8b57e0 -> 0x12eb10..0x12ecb0): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d32.bin hook 18 (0x8b5860 -> 0x171970): SetFlag(2023), snapshot party roster for split-party dungeon.
                _content.World[2023] = 1;
                _savedSplitPartyRoster = _content.World.GetScriptPartyRoster();
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d32.bin hook 19 (0x8b5930 -> 0x1719f0): ClearFlag(2023), compact party roster and restore active leader.
                _content.World[2023] = 0;
                _content.World.CompactScriptPartyRoster();
                SyncFieldAvatarAppearance();
            }
            else if (hook == 21)
            {
                // STG/STGEVTP.BIN d32.bin hook 21 (0x8b5e90, 16 calls): reset field camera/pause accumulators (0x12eb10..0x12ecb0) and player state (0x12cda0).
                _eventVm?.SetEventPauseFlag(false);
            }
            else if (hook == 26)
            {
                // STG/STGEVTP.BIN d32.bin hook 26 (0x8b9e60): reset Y = 0 on 8 actors starting at actor 910 (910..917).
                for (int aid = 910; aid < 918; aid++)
                    if (_scriptActors.TryGetValue(aid, out Node3D? n910))
                        n910.Position = new Vector3(n910.Position.X, 0f, n910.Position.Z);
            }
            else if (hook == 27)
            {
                // STG/STGEVTP.BIN d32.bin hook 27 (0x8b9ee0): read 0x66460C -> V[0].
                WriteScriptRegister(0, _eventVm?.StageMotionParam ?? 0);
            }
            else if (hook == 28)
            {
                // STG/STGEVTP.BIN d32.bin hook 28 (0x8b9f10): if CurrentMapSlice == 627 -> V[26] = 0.
                if (StageSlice == 627) WriteScriptRegister(26, 0);
            }
            return;
        }
        if (stage == "d33.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d33.bin hook 1 (-> 0x12ee30): clear field camera shake & screen effects.
                _eventVm?.SetCameraShake(0, 0f);
            }
            else if (hook is 3 or 5)
            {
                // STG/STGEVTP.BIN d33.bin hooks 3 (0x8b0260) & 5 (0x8b0350): 32/64-frame rotation/switch completion -> V[9] = 1.
                WriteScriptRegister(9, 1);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d33.bin hook 11 (0x8b1cb0): if actor V[29] state (198(actor)) == 0, initialize to 1.
                int aid29 = ReadScriptRegister(29);
                if (_eventVm is not null && _eventVm.ActorAnimationId(aid29) == 0)
                    _eventVm.SetActorAnimState(aid29, 1);
            }
            else if (hook == 2)
            {
                // STG/STGEVTP.BIN d33.bin hook 2 (0x8b0100 -> 0x230de0(V[28], V[29], 0)): read & clear V[28]/V[29], trigger field hazard.
                int hpPct = ReadScriptRegister(28);
                int kbDir = ReadScriptRegister(29);
                WriteScriptRegister(28, 0);
                WriteScriptRegister(29, 0);
                TriggerRetailFieldHazard(hpPct, kbDir, forceReapply: false);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d33.bin hook 9 (0x8b07b0): activate actor 220 state word = 1.
                _eventVm?.SetActorAnimState(220, 1);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d33.bin hook 8 (0x8b07e0): consume V[20] == 1 trigger and clear V[20] = 0.
                if (ReadScriptRegister(20) == 1) WriteScriptRegister(20, 0);
            }
            else if (hook == 10)
            {
                // STG/STGEVTP.BIN d33.bin hook 10 (0x8b1370): consume room state register V[20] = 0.
                WriteScriptRegister(20, 0);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d33.bin hook 18 (0x8b3b50): latch V[21..24] and clear V[21] = V[22] = V[23] = 0.
                WriteScriptRegister(21, 0);
                WriteScriptRegister(22, 0);
                WriteScriptRegister(23, 0);
            }
            else if (hook == 20)
            {
                // STG/STGEVTP.BIN d33.bin hook 20 (0x8b3e90 -> 0x284de8 strcmp): compare event-image strings at V[7] and V[8] -> V[9].
                int cmp = _eventVm?.CompareImageStrings(ReadScriptRegister(7), ReadScriptRegister(8)) ?? 0;
                WriteScriptRegister(9, cmp);
            }
            return;
        }
        if (stage == "d34.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d34.bin hook 1 (0x8b0080, 5 calls): if actor V[1] state (198(actor)) == 1, advance to 2.
                if (_eventVm is not null && _eventVm.ActorAnimationId(a1) == 1)
                    _eventVm.SetActorAnimState(a1, 2);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d34.bin hook 7 (0x8b1cb0): if player PS2 Y < -350.0 -> ACC=-1, else player state byte (328(player)) -> ACC.
                int state = -1;
                if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? player))
                {
                    float ps2Y = -player.Position.Y;
                    state = ps2Y < -350f ? -1 : PlayerFieldMotionStateByte();
                }
                _eventVm?.SetAccumulator(state);
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d34.bin hook 19 (0x8b5390, 13 calls): if active actor state == 1, play stage SFX 0x10042 and advance state to 2.
                int activeActor = _eventVm?.CurrentEventIndex ?? 0;
                if (_eventVm is not null && _eventVm.ActorAnimationId(activeActor) == 1)
                {
                    PlaySfxClip(_content.ResolveRetailSfxClip(0x00010042, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                    _eventVm.SetActorAnimState(activeActor, 2);
                }
            }
            return;
        }
        if (stage == "d39.bin" && hook == 2)
        {
            // STG/STGEVTP.BIN d39.bin hook 2 (0x8b0b70..0x8b0dc8): Millennium Puzzle crystal actor alpha fade
            // (V[1]=actor, V[2]=mode, V[3]=startAlpha, V[4]=endAlpha, V[5]=frames, V[6]=delayFrames; requires Flags&0x8000).
            if (_eventImage is { } d39FadeImg && a1 >= 0 && a1 < d39FadeImg.ActorDefinitions.Count
                && (d39FadeImg.ActorDefinitions[a1].Flags & 0x8000) != 0)
            {
                int targetAlpha = a2 == 0 ? 128 : Math.Clamp(a4, 0, 255);
                HandleScriptActorAlpha(a1, targetAlpha);
            }
            return;
        }
        if (stage == "d39.bin" && hook == 6)
        {
            // STG/STGEVTP.BIN d39.bin hook 6 (0x8b1c40 / 0x8b1c90, 40 calls across all 20 Millennium Puzzle chambers):
            // hide all placed puzzle crystal block actors offscreen (PS2 Y = -10000.0f).
            if (ActivePuzzle is { IsRetailDiscLayout: true } puzzle && puzzle.ChamberSlice == StageSlice)
            {
                foreach (Wild3RetailPuzzleBlock initBlock in puzzle.InitialRetailBlocks)
                {
                    if (initBlock.ActorEntry >= 0 && _scriptActors.TryGetValue(initBlock.ActorEntry, out Node3D? bNode) && GodotObject.IsInstanceValid(bNode))
                    {
                        bNode.Visible = false;
                        bNode.Position = new Vector3(bNode.Position.X, 10000f, bNode.Position.Z);
                    }
                }
            }
            if (_eventImage is { } d39Img)
            {
                foreach (var kv in _scriptActors)
                {
                    if (kv.Key >= 0 && kv.Key < d39Img.ActorDefinitions.Count
                        && d39Img.ActorDefinitions[kv.Key].ModelSlot is >= 0 and <= 3
                        && GodotObject.IsInstanceValid(kv.Value))
                    {
                        kv.Value.Visible = false;
                        kv.Value.Position = new Vector3(kv.Value.Position.X, 10000f, kv.Value.Position.Z);
                    }
                }
            }
            return;
        }
        if (stage == "d35.bin")
        {
            if (hook == 3)
            {
                // STG/STGEVTP.BIN d35.bin hook 3 (0x8b25e0 -> 0x230de0(5, -1, 0)): retail 5% HP hazard damage & knockback.
                TriggerRetailFieldHazard(5, -1, forceReapply: false);
            }
            else if (hook == 5)
            {
                // STG/STGEVTP.BIN d35.bin hook 5 (0x8b29d0): reset camera-yaw change trigger V[5] = 0.
                WriteScriptRegister(5, 0);
            }
            else if (hook == 8)
            {
                // STG/STGEVTP.BIN d35.bin hook 8: save return spawn point (398.0, -70.0, 872.0) in 0x668DA4..0x668DAC.
                _eventVm?.SetSavedReturnPoint(398f, -70f, 872f, 0f);
            }
            return;
        }
        if (stage == "d37.bin")
        {
            if (hook == 6)
            {
                // STG/STGEVTP.BIN d37.bin hook 6 (0x8b17a0): set Nightmare Castle party model flag bit 0x10 on party slots 0..3.
                HandleScriptActorVisible(0, true);
            }
            else if (hook == 16)
            {
                // STG/STGEVTP.BIN d37.bin hook 16 (0x8b4f00): Nightmare Castle return spawn setup (5005, 0, 3780), stage 9, slice 902, BGM 102.
                _eventVm?.SetSavedReturnPoint(5005f, 0f, 3780f, 0f);
                _content.World.StageModule = 9;
                _content.World.MapSlice = 902;
            }
            else if (hook == 15)
            {
                // STG/STGEVTP.BIN d37.bin hook 15 (0x8b4e70/0x8b4ef0): Nightmare Castle script state V[0] = 98.
                WriteScriptRegister(0, 98);
            }
            else if (hook == 18)
            {
                // STG/STGEVTP.BIN d37.bin hook 18: clear Nightmare Castle return spawn point (0, 0, 0).
                _eventVm?.SetSavedReturnPoint(0f, 0f, 0f, 0f);
            }
            else if (hook == 19)
            {
                // STG/STGEVTP.BIN d37.bin hook 19 (0x8b59c0/0x8b5b40 -> 0x1719f0): clear Nightmare Castle Flag[1397] = 0.
                _content.World[1397] = 0;
            }
            return;
        }
        if (stage == "d40.bin")
        {
            if (hook == 1)
            {
                // STG/STGEVTP.BIN d40.bin hook 1 (0x8b0080..0x8b023C, Abyss): initialize & shuffle 100-floor event deck
                // with fixed milestones at F1=96, F10=97, F30=98, F60=99, F100=100.
                _content.World.InitializeRetailAbyssDeck(_encounterRandom);
            }
            else if (hook == 2)
            {
                // STG/STGEVTP.BIN d40.bin hook 2 (0x8b0240..0x8b02A4 -> 0x1774a0, Abyss): increment step byte V[21] & queue deck[step - 1].
                _content.World.ScriptRegisters[21] = ReadScriptRegister(21);
                int evId = _content.World.AdvanceRetailAbyssFloor();
                WriteScriptRegister(21, _content.World.AbyssFloorStep);
                if (evId > 0) QueueOrRunEvent(evId);
            }
            else if (hook == 3)
            {
                // STG/STGEVTP.BIN d40.bin hook 3: ground Abyss actor 121 to Y = 0.0f.
                if (_scriptActors.TryGetValue(121, out Node3D? actor121))
                    actor121.Position = new Vector3(actor121.Position.X, 0f, actor121.Position.Z);
            }
            else if (hook == 7)
            {
                // STG/STGEVTP.BIN d40.bin hook 7 (0x8b23f0, Abyss): on Abyss chamber slices 357/361, set V[22] = 1.
                if (StageSlice is 357 or 361)
                    WriteScriptRegister(22, 1);
            }
            else if (hook == 9)
            {
                // STG/STGEVTP.BIN d40.bin hook 9 (0x8b02b0..0x8b0338 -> 0x1774a0): queue Abyss event 96 (uninitialized),
                // 101 (V[29] != 0 clear/exit), or deck[AbyssFloorStep] (next floor).
                _content.World.ScriptRegisters[29] = ReadScriptRegister(29);
                int evId = _content.World.ResolveRetailAbyssNextEvent();
                if (evId > 0) QueueOrRunEvent(evId);
            }
            else if (hook == 11)
            {
                // STG/STGEVTP.BIN d40.bin hook 11 (0x8b39e0, Abyss): V[28] = 1 on Abyss deep slices 358..361, else 0.
                WriteScriptRegister(28, StageSlice is 358 or 359 or 360 or 361 ? 1 : 0);
            }
            else if (hook == 12)
            {
                // STG/STGEVTP.BIN d40.bin hook 12 (0x8b3a40, Abyss): hide actor 120 (slice 357 when V[29]!=0) or actor 123.
                if (StageSlice == 357 && ReadScriptRegister(29) == 0) return;
                int hideId = StageSlice == 357 ? 120 : 123;
                HandleScriptActorVisible(hideId, false);
            }
            else if (hook == 13)
            {
                // STG/STGEVTP.BIN d40.bin hook 13 (0x8b3ac0, Abyss): EventPauseFlag (0x664578 != 0) -> V[24].
                WriteScriptRegister(24, (_eventVm?.EventPauseFlag ?? false) ? 1 : 0);
            }
            else if (hook == 14)
            {
                // STG/STGEVTP.BIN d40.bin hook 14 (0x8b3af0 -> 0x12eb10, Abyss): start 100-frame, 10.0f field earthquake.
                _eventVm?.SetCameraShake(100, 10f);
            }
            return;
        }
        if (stage == "t06.bin" && hook == 5)
        {
            // STG/STGEVTP.BIN t06.bin hook 5 (0x8b10c0): Humphrey's Peak actor 170 cutscene setup registers.
            WriteScriptRegister(1, 32);
            WriteScriptRegister(5, 0);
            WriteScriptRegister(6, 128);
            WriteScriptRegister(7, 0);
            WriteScriptRegister(10, 60);
            return;
        }
        if (stage == "e03.bin" && hook == 3)
        {
            // STG/STGEVTP.BIN e03.bin hook 3 (0x8b0430): Chapter 4 Ending completion -> V[29] = 2.
            WriteScriptRegister(29, 2);
        }
    }

    private (int Leader, int S0, int S1, int S2, int S3)? _savedSplitPartyRoster;

    private void ToggleSoloVirginiaTownSplit(int flagId, bool setFlagOnSave)
    {
        if (_content.World[flagId] == 0)
        {
            if (setFlagOnSave) _content.World[flagId] = 1;
            var (leader, s0, s1, s2, s3) = _content.World.GetScriptPartyRoster();
            WriteScriptRegister(20, s0);
            WriteScriptRegister(21, s1);
            WriteScriptRegister(22, s2);
            WriteScriptRegister(23, s3);
            WriteScriptRegister(24, leader);
            _content.World.SetScriptPartyRoster(0, -1, -1, -1);
        }
        else
        {
            int s0 = ReadScriptRegister(20);
            int s1 = ReadScriptRegister(21);
            int s2 = ReadScriptRegister(22);
            int s3 = ReadScriptRegister(23);
            int leader = ReadScriptRegister(24);
            _content.World.SetScriptPartyRoster(s0, s1, s2, s3);
            _content.World.SetActiveLeaderByDrifterId(leader, requireInParty: false);
        }
        SyncFieldAvatarAppearance();
    }

    private void RemovePartyMemberLocalHook(int rawDrifterArg)
    {
        int drifterId = rawDrifterArg < 0 ? -100 - rawDrifterArg : rawDrifterArg;
        _content.World.RemoveFromScriptPartyRoster(drifterId);
        SyncFieldAvatarAppearance();
    }

    private readonly HashSet<int> _d17SwitchesActivated = [];
    private readonly HashSet<int> _d02SwitchesDisabled = [];
    private readonly List<byte> _d20SequenceBuffer = [];
    private readonly byte[] _d20TileOrder = [0, 1, 2, 3, 4, 5, 6, 7];
    private bool _t02AmbientTaskActive;

    private static int PlayerFieldMotionStateByte()
    {
        bool moving = Input.IsActionPressed("ps_left") || Input.IsActionPressed("ps_right")
            || Input.IsActionPressed("ps_up") || Input.IsActionPressed("ps_down");
        if (!moving) return 0;
        bool sprinting = Input.IsActionPressed("ps_square") || Input.IsKeyPressed(Key.Shift);
        return sprinting ? 3 : 2;
    }

    private static bool IsConfirmActionPressed() =>
        Input.IsActionPressed("ps_circle") || Input.IsKeyPressed(Key.Enter) || Input.IsKeyPressed(Key.Space);

    private bool IsPlayerInsideShiftedActorBox(int actorId, int dx, int dy, int dz)
    {
        if (_field is null || !_field.Actors.TryGetValue("0", out Node3D? player)) return false;
        float px = player.Position.X, py = -player.Position.Y, pz = -player.Position.Z;
        foreach (Wild3EventPoint point in _eventPoints)
        {
            if (point.Entry != actorId || point.HalfX == 0 || point.HalfZ == 0) continue;
            float cx = point.X + point.OffsetX + dx;
            float cy = point.Y + point.OffsetY + dy;
            float cz = point.Z + point.OffsetZ + dz;
            if (MathF.Abs(px - cx) <= 30f + MathF.Abs(point.HalfX)
                && MathF.Abs(pz - cz) <= 30f + MathF.Abs(point.HalfZ))
            {
                float top = cy + Math.Min((int)point.Height, 0);
                float bottom = cy + Math.Max((int)point.Height, 0);
                if (py - 100f <= bottom && py >= top) return true;
            }
        }
        return false;
    }

    private void FaceActorTowardPlayer(int actorId, bool reverseToPlayer)
    {
        if (_field is null || !_field.Actors.TryGetValue("0", out Node3D? player)) return;
        if (!_scriptActors.TryGetValue(actorId, out Node3D? actor)) return;
        float dx = reverseToPlayer ? actor.Position.X - player.Position.X : player.Position.X - actor.Position.X;
        float dz = reverseToPlayer ? actor.Position.Z - player.Position.Z : player.Position.Z - actor.Position.Z;
        if (dx * dx + dz * dz < 1e-4f) return;
        float yaw = MathF.Atan2(dx, dz);
        Node3D target = reverseToPlayer ? player : actor;
        target.Rotation = new Vector3(target.Rotation.X, yaw, target.Rotation.Z);
    }

    private float? _fieldCameraPitch, _fieldCameraYaw, _fieldCameraDistance, _fieldCameraFocal;
    private float _fieldCameraDefaultYaw, _fieldCameraTurnLeft, _fieldCameraFrames, _fieldCameraHeading;
    private float _vmHookTickAccum;
    private float? _savedFieldCameraPitch, _savedFieldCameraYaw, _savedFieldCameraDistance, _savedFieldCameraFocal;
    private float _savedFieldCameraDefaultYaw;
    private bool _hasSavedFieldCamera;

    /// <summary>Most recent retail <c>BGM/*.PSS</c> path resolved by global hook <c>2103</c> (<c>0x001B40C0</c>).</summary>
    public string? LastScriptedMoviePath { get; private set; }

    /// <summary>
    /// The player turns the walking camera as the console does: a shoulder button queues 512 when nothing is queued
    /// (L1 one way, R1 the other), and each frame the camera turns pi/64 and the queue runs 32 toward empty, so a press
    /// turns it 45 degrees over 16 frames and holding keeps it turning. Both together put it back where the script set it.
    /// </summary>
    private void TurnFieldCamera(double delta)
    {
        if (_fieldCameraPitch is null) return;
        bool left = Input.IsActionPressed(_content.World.GetEffectiveInputAction(Wild3ControllerAction.RotateMapLeft));
        bool right = Input.IsActionPressed(_content.World.GetEffectiveInputAction(Wild3ControllerAction.RotateMapRight));
        _fieldCameraFrames += (float)delta / Ps2FrameSeconds;
        bool turned = false;
        while (_fieldCameraFrames >= 1f)
        {
            _fieldCameraFrames -= 1f;
            if (left && right)
            {
                _fieldCameraYaw = _fieldCameraDefaultYaw;
                _fieldCameraTurnLeft = 0f;
                turned = true;
                continue;
            }
            if (_fieldCameraTurnLeft == 0f && (left || right)) _fieldCameraTurnLeft = left ? -512f : 512f;
            if (_fieldCameraTurnLeft == 0f) continue;
            float step = MathF.PI / 64f * MathF.Sign(_fieldCameraTurnLeft);
            _fieldCameraYaw = (_fieldCameraYaw ?? 0f) - step;
            _fieldCameraTurnLeft -= 32f * MathF.Sign(_fieldCameraTurnLeft);
            turned = true;
        }
        if (turned) ApplyFieldCamera();
    }

    /// <summary>
    /// Points the camera that follows the player as the stage's script set it with hook 2021: true when the script has
    /// given the whole block. The focal length is in pixels of the 448-line picture, so its vertical angle is twice the
    /// angle whose tangent is 224 over it.
    /// </summary>
    private bool ApplyFieldCamera()
    {
        if (_field is null || _fieldCameraPitch is not { } pitch || _fieldCameraDistance is not { } distance || _fieldCameraFocal is not { } focal || focal <= 0f)
            return false;
        // the focal length is in picture pixels: the 448-line picture spans 2 atan(224 / focal) top to bottom
        float fov = 2f * MathF.Atan(224f / focal) * 180f / MathF.PI;
        _field.SetCameraGeometry(distance, fov, (_fieldCameraYaw ?? 0f) + _fieldCameraHeading, pitch * 180f / MathF.PI);
        if (_field.Camera is { } cam) cam.Fov = fov;
        return true;
    }

    /// <summary>The current slice's pictures, read once a slice.</summary>
    private IReadOnlyList<Wild3PictureSheet>? SlicePictures()
    {
        if (_slicePicturesOf != StageSlice)
        {
            _slicePicturesOf = StageSlice;
            _slicePictures = _content.LoadSlicePictures(StageSlice);
        }
        return _slicePictures;
    }

    /// <summary>
    /// One of the slice's pictures as a texture. A picture the script draws wider than it is stored, such as the 512 by
    /// 128 captions stored as 256 by 256, holds its rows side by side, so its pixels are read again at the drawn size.
    /// </summary>
    private ImageTexture? SlicePictureTexture(int index, int width, int height)
    {
        if (SlicePictures() is not { } pictures || index < 0 || index >= pictures.Count || !pictures[index].Sized) return null;
        Wild3PictureSheet sheet = pictures[index];
        bool redrawn = width > 0 && height > 0 && width * height == sheet.Width * sheet.Height;
        return ImageTexture.CreateFromImage(Image.CreateFromData(
            redrawn ? width : sheet.Width, redrawn ? height : sheet.Height, false, Image.Format.Rgba8, sheet.Pixels));
    }

    /// <summary>
    /// Draws one of the slice's pictures as the sky, behind the whole field, as the stage module draws it; -1 returns
    /// the field to its own sky. The night it brings lights the field with a dim blue ambient.
    /// </summary>
    private void SetSkyBackdrop(int picture)
    {
        WorldEnvironment? sky = _field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky");
        ImageTexture? texture = picture >= 0 ? SlicePictureTexture(picture, 0, 0) : null;
        if (texture is null)
        {
            if (_skyBackdrop is not null) _skyBackdrop.Visible = false;
            if (sky?.Environment is { BackgroundMode: Godot.Environment.BGMode.Canvas } back)
            {
                back.BackgroundMode = Godot.Environment.BGMode.Sky;
                back.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            }
            return;
        }
        if (_skyBackdrop is null)
        {
            _skyBackdrop = new CanvasLayer { Name = "SkyBackdropLayer", Layer = -1 };
            _skyBackdrop.AddChild(new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                AnchorRight = 1f,
                AnchorBottom = 1f,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            AddChild(_skyBackdrop);
        }
        ((TextureRect)_skyBackdrop.GetChild(0)).Texture = texture;
        _skyBackdrop.Visible = true;
        if (sky?.Environment is { } env)
        {
            env.BackgroundMode = Godot.Environment.BGMode.Canvas;
            env.BackgroundCanvasMaxLayer = -1;
            env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            env.AmbientLightColor = new Color(0.42f, 0.46f, 0.62f);
        }
    }

    /// <summary>Lays a layer of the console's 640 by 448 pixels over the 4:3 picture.</summary>
    private void LayOverPicture(Control layer)
    {
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
        float frameWidth = vp.Y * 4f / 3f;
        layer.Scale = new Vector2(frameWidth / 640f, vp.Y / 448f);
        layer.Position = new Vector2((vp.X - frameWidth) * 0.5f, 0f);
    }

    /// <summary>
    /// The D50 opening's storm: black, with the slice's three cloud bands (pictures 44 to 46) drifting over it, lit
    /// in the olive grey of the retail longplay.
    /// </summary>
    private void EnsureCloudOverlay()
    {
        if (_cloudOverlay is not null) return;
        _cloudOverlay = new Control
        {
            Name = "OpeningCloudOverlay",
            Size = new Vector2(640f, 448f),
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _cloudOverlay.AddChild(new ColorRect { Color = Colors.Black, Size = new Vector2(640f, 448f), MouseFilter = Control.MouseFilterEnum.Ignore });
        _cloudLayers.Clear();
        var add = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        for (int band = 0; band < 3; band++)
        {
            if (SlicePictureTexture(44 + band, 0, 0) is not { } clouds) continue;
            // each band is spread over the whole picture, twice side by side so that it can drift and wrap
            for (int copy = 0; copy < 2; copy++)
            {
                var layer = new TextureRect
                {
                    Texture = clouds,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    FlipV = band == 1,
                    Position = new Vector2(copy * 640f - band * 210f, -90f + (band - 1) * 40f),
                    Size = new Vector2(640f, 628f),
                    Material = add,
                    Modulate = CloudTints[band],
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                _cloudOverlay.AddChild(layer);
                _cloudLayers.Add((layer, 8f + band * 5f));
            }
        }
        AddChild(_cloudOverlay);
        KeepCutsceneOverlaysBelowMenus();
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

    /// <summary>Shows one of the slice's pictures centred on the picture, fading in over 2 s and out over the last 2.</summary>
    /// <summary>The place name's columns: the console types the name a column of 16 pixels at a time, 32 to a name.</summary>
    private const int PlaceNameColumns = 32, PlaceNameColumnWidth = 16;

    /// <summary>
    /// The name's timing in console frames, measured off the longplay: the first column starts 22 frames after the
    /// command, each next one 2.5 frames later, and a column comes up over 20 frames; 202 frames after a column
    /// started it goes again, over 18 frames, so the name wipes off from the left just before the scene fades out.
    /// </summary>
    private const float PlaceNameDelayFrames = 22f, PlaceNameColumnFrames = 2.5f, PlaceNameFadeFrames = 20f,
        PlaceNameHoldFrames = 202f, PlaceNameWipeFrames = 18f;

    /// <summary>Where the name stands in the 640 by 448 picture: centred across, its top 110 lines down, as the longplay shows it.</summary>
    private static readonly Vector2 PlaceNamePlace = new((640 - PlaceNameColumns * PlaceNameColumnWidth) / 2, 110);

    private Control? _placeName;
    private float _placeNameFrames;

    /// <summary>The slice picture the place name was last typed from, or -1.</summary>
    public int PlaceNamePicture { get; private set; } = -1;

    /// <summary>Whether the place name is up and typed in full.</summary>
    public bool PlaceNameTyped => _placeName is not null
        && _placeNameFrames >= PlaceNameDelayFrames + (PlaceNameColumns - 1) * PlaceNameColumnFrames + PlaceNameFadeFrames
        && _placeNameFrames < PlaceNameDelayFrames + PlaceNameHoldFrames;

    /// <summary>
    /// Command 2048: types the place name, the slice's picture <paramref name="picture"/>, over the field, a column at a
    /// time; it wipes off the same way a few seconds later. The name is 512 pixels wide (32 columns of 16), and the disc keeps a
    /// picture that wide in blocks as wide as the stored sheet, laid one under the next.
    /// </summary>
    private void TypePlaceName(int picture)
    {
        if (SlicePictures() is not { } pictures || picture < 0 || picture >= pictures.Count || !pictures[picture].Sized) return;
        Wild3PictureSheet sheet = pictures[picture];
        int width = PlaceNameColumns * PlaceNameColumnWidth;
        if (width % sheet.Width != 0 || sheet.Height % (width / sheet.Width) != 0) return;
        int blocks = width / sheet.Width, height = sheet.Height / blocks;
        var stored = Image.CreateFromData(sheet.Width, sheet.Height, false, Image.Format.Rgba8, sheet.Pixels);
        var name = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int block = 0; block < blocks; block++)
            name.BlitRect(stored, new Rect2I(0, block * height, sheet.Width, height), new Vector2I(block * sheet.Width, 0));
        var texture = ImageTexture.CreateFromImage(name);
        _placeName?.QueueFree();
        _placeName = new Control { Name = "PlaceName", Size = new Vector2(640f, 448f), MouseFilter = Control.MouseFilterEnum.Ignore };
        for (int column = 0; column < PlaceNameColumns; column++)
        {
            _placeName.AddChild(new TextureRect
            {
                Texture = new AtlasTexture { Atlas = texture, Region = new Rect2(column * PlaceNameColumnWidth, 0, PlaceNameColumnWidth, height) },
                Position = PlaceNamePlace + new Vector2(column * PlaceNameColumnWidth, 0f),
                Size = new Vector2(PlaceNameColumnWidth, height),
                Modulate = new Color(1f, 1f, 1f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        AddChild(_placeName);
        KeepCutsceneOverlaysBelowMenus();
        LayOverPicture(_placeName);
        _placeNameFrames = 0f;
        PlaceNamePicture = picture;
    }

    private void ShowSlicePicture(int index, int width, int height, float durationSeconds)
    {
        if (SlicePictureTexture(index, width, height) is not { } texture) return;
        _openingTitleOverlay?.QueueFree();
        _openingTitleOverlay = new Control
        {
            Name = "SlicePictureOverlay",
            Size = new Vector2(640f, 448f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Vector2 size = texture.GetSize();
        _openingTitleOverlay.AddChild(new TextureRect
        {
            Texture = texture,
            Position = (new Vector2(640f, 448f) - size) * 0.5f,
            Size = size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        AddChild(_openingTitleOverlay);
        KeepCutsceneOverlaysBelowMenus();
        LayOverPicture(_openingTitleOverlay);
        _openingTitleElapsed = 0f;
        _openingTitleDuration = durationSeconds;
        _openingTitleOverlay.Modulate = new Color(1f, 1f, 1f, 0f);
    }

    /// <summary>
    /// Dispatches all 11 retail <c>OpSubsystem</c> (<c>0x21</c>, <c>SCUS_972.03 0x1770A0</c>) menus:
    /// 0=Name Entry, 1=Secret Garden, 2=Save/Load Memory Card, 3=Shop, 4=Music Box/Sound Test,
    /// 5=ARM Meister Tune-Up, 6=Sandcraft Parts, 7=Guardian Lord Medium Vitalize,
    /// 8=Gunner's Heaven Arena, 9=Train/Station Travel, 10=EX File / Clear Game Save.
    /// </summary>
    private void HandleScriptSubsystem(int subsystemId)
    {
        switch (subsystemId)
        {
            case 0:
                // Enter Name / NPC Name Tag / Enter Arcana / Enter Password (SCUS_972.03 0x00228DE8..0x002296FC):
                // V[1] selects mode (0=Drifter, 1=NPC Name Tag, 2=Arcana, 3=Password), V[2]=id/destBuf, V[3]=bust/expectedStr.
                OpenNameEntryMode(ReadScriptRegister(1), ReadScriptRegister(2), ReadScriptRegister(3));
                break;
            case 1:
                // Secret Garden (0x272160): dedicated 8-bed/8-crop overlay; writes V[1]=99 on close (Stage 12 0x8F9E0).
                OpenRetailSubsystem(1, fromScript: true);
                break;
            case 2:
                // Save / Load Memory Card (0x28DF68): dedicated Memory Card slot overlay (V[1]==0 Save, V[1]==1 Load).
                OpenRetailSubsystem(2, fromScript: true);
                break;
            case 3:
                // Town Item Shop (V[2]==0, 0x00298690) vs Black Market (V[2]==1, 0x002989D0), V[1] 0=Buy / 1=Sell, V[60..63] voiced prompts.
                OpenShopKind(ReadScriptRegister(2) == 1 ? 1 : 0, sellMode: ReadScriptRegister(1) == 1, captureScriptPrompts: true);
                break;
            case 4:
                // Rolling Stone Music Box / Sound Test (0x27761C): dedicated retail BGM jukebox overlay.
                OpenRetailSubsystem(4, fromScript: true);
                break;
            case 5:
                // ARM Meister Tune-Up (0x292538): dedicated 5-stat ARM Meister overlay (0x004DD690).
                OpenRetailSubsystem(5, fromScript: true);
                break;
            case 6:
                // Sandcraft Parts & Upgrades (0x295330): dedicated 40-part Research (V[1]==0) / Equip (V[1]==1) overlay.
                OpenRetailSubsystem(6, fromScript: true);
                break;
            case 7:
                // Guardian Lord Medium Vitalize (0x29D91C): dedicated pair-selector setting Flags 1976..1983 & V[1]=99 on close.
                OpenRetailSubsystem(7, fromScript: true);
                break;
            case 8:
                // Gunner's Heaven Arena Division (0x29DC80..0x29DFCC): dedicated 3-league selector writing V[9]=league|99, V[8]=fee.
                OpenRetailSubsystem(8, fromScript: true);
                break;
            case 9:
                // Train / Station Ticket Travel (0x29E640..0x29EA0C): dedicated 6-station selector writing V[2], V[3], V[9]=99|98.
                OpenRetailSubsystem(9, fromScript: true);
                break;
            case 10:
                // EX File / Clear Game Save & EX New Game (0x2A7504): dedicated retail EX File overlay.
                OpenRetailSubsystem(10, fromScript: true);
                break;
        }
    }
}
