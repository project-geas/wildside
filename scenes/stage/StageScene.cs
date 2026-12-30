// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Wol.Engine;
using Wol.Engine.Audio;
using Wol.Engine.Install.PS2;
using Wol.Engine.Media;
using Wol.Engine.World;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Installation;
using Wol.Games.Wild3.Runtime;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// A stage of Wild Arms 3: the field the game shows while the stage runs.
/// <para>
/// The stage comes off the player's own disc. The engine's field scene is given the stage's document — its models,
/// its walk surface and its objects — and the game's own interpreter runs the stage's program over it.
/// </para>
/// <para>
/// The stage the game opens on is the stage the retail game opens a new game in: the stage module <c>d50.bin</c> in
/// the map's slice 905, which the retail's own code states where its "start a new game" screen begins the game, and
/// again where its title menu chooses a new game.
/// </para>
/// <para>
/// The disc writes a stage's ground as cells and not as triangles: what the disc states is the stage's own extent
/// and the level its ground stands at. The engine is given that ground, and the player is put on it. See
/// [docs/STAGE.md](../../../docs/STAGE.md).
/// </para>
/// </summary>
public partial class StageScene : Node3D
{
    /// <summary>The scene the game enters for a stage.</summary>
    public const string Scene = "res://scenes/stage/stage.tscn";

    /// <summary>
    /// The stage the retail's own title screen runs behind itself: the stage module <c>t99.bin</c>, which the
    /// retail's own code states as the stage module 71 in the map's slice 904. The disc gives the stage no title of
    /// its own, and the stage's own module names itself a demo.
    /// </summary>
    public const string AttractStage = "t99.bin";

    /// <summary>The stage module the retail's own title screen runs behind itself.</summary>
    public const int AttractStageModule = 71;

    /// <summary>The map slice the attract stage stands in.</summary>
    public const int AttractStageSlice = 904;

    private RetailContent _content = null!;
    private FieldScene _field = null!;
    private Label _notice = null!;
    private Label _program = null!;
    private Label _name = null!;
    private TextureRect _portrait = null!;
    private Wild3Map? _map;
    private Wild3StageSlots? _slots;
    private Control? _dialoguePanel, _dialogueWindow;
    private Polygon2D? _speakerTab;

    /// <summary>The retail dialogue window's colours, read off the retail longplay.</summary>
    private static readonly Color DialogueTan = new(0.553f, 0.490f, 0.290f), DialogueStripe = new(0.506f, 0.443f, 0.243f),
        DialogueEdge = new(0.23f, 0.15f, 0.06f), DialogueRim = new(0.62f, 0.53f, 0.35f), DialogueInk = new(0.18f, 0.106f, 0.0f), DialogueLight = new(0.90f, 0.84f, 0.70f);

    /// <summary>Where a speaker's lines start in the window, and where an announcement's bare lines start.</summary>
    private static readonly Vector2 DialogueTextAt = new(40f, 310f), AnnouncementTextAt = new(16f, 20f);
    private string _activeDialogueSpeaker = "";
    private Label? _speakerLabel;
    public Color? SpeakerInk => _speakerLabel is { Visible: true } name ? name.GetThemeColor("font_color") : null;
    private Label? _dialogueLabel;
    private PanelContainer? _portraitFrame;
    private TextureRect? _portraitRect;
    private Label? _portraitInitial;
    public bool DialoguePortraitVisible => _portraitFrame?.Visible ?? false;
    private PanelContainer? _compassPanel;
    private PanelContainer? _compassPortraitFrame;
    private TextureRect? _compassPortraitRect;
    private SubViewport? _compassPortraitViewport;
    private Node3D? _compassPortraitHolder;
    private int _lastCompassLeader = -1;
    private Label? _compassLabel;
    public string CompassHudText => _compassLabel?.Text ?? "";
    private float _transportAnimTime;
    private float _walkAnimTime;
    private float _toolAnimTimer;
    private ArrayMesh? _retailChestBaseMesh;
    private ArrayMesh? _retailChestLidMesh;

    private StandardMaterial3D GetSoftShadowMaterial() => _content.GetSoftShadowMaterial();

    private ArrayMesh? BuildRetailMapPropMesh(int sliceIndex, int modelIndex)
    {
        if (_map is null || sliceIndex < 0 || sliceIndex >= _map.Slices.Count) return null;
        Wild3MapSlice sl = _map.Slices[sliceIndex];
        IReadOnlyList<Wild3StageModel> sms = _map.StageModels(sl);
        if (modelIndex < 0 || modelIndex >= sms.Count) return null;
        Wild3StageModel sm = sms[modelIndex];
        if (sm.Parts.Count == 0) return null;
        var texMap = new Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)>();
        foreach (Wild3StageTexture st in _map.DecodeStageTexturesByIndex(sliceIndex))
        {
            bool hasAlpha = false, hasSemiAlpha = false;
            byte[] px = st.RgbaPixels;
            for (int pi = 3; pi < px.Length; pi += 4)
            {
                byte a = px[pi];
                if (a < 250)
                {
                    hasAlpha = true;
                    if (a > 12) { hasSemiAlpha = true; break; }
                }
            }
            var img = Image.CreateFromData(st.Width, st.Height, false, Image.Format.Rgba8, px);
            texMap[st.Index] = (ImageTexture.CreateFromImage(img), hasAlpha, hasSemiAlpha);
        }
        var am = new ArrayMesh();
        int surfIdx = 0;
        foreach (Wild3StageModelPart part in sm.Parts)
        {
            if (part.IsAdditive || part.Mesh.TriangleCount <= 0) continue;
            Wild3StageMesh prop = part.Mesh;
            int vCount = prop.TriangleCount * 3;
            var verts = new Vector3[vCount];
            var norms = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            var cols = new Color[vCount];
            for (int t = 0; t < prop.TriangleCount; t++)
            {
                Wild3StageMesh.Corner c0 = prop.Corners[prop.Triangles[t * 3]];
                Wild3StageMesh.Corner c1 = prop.Corners[prop.Triangles[t * 3 + 1]];
                Wild3StageMesh.Corner c2 = prop.Corners[prop.Triangles[t * 3 + 2]];
                Vector3 v0 = new(c0.Place.X, -c0.Place.Y, (-c0.Place.Z));
                Vector3 v1 = new(c1.Place.X, -c1.Place.Y, (-c1.Place.Z));
                Vector3 v2 = new(c2.Place.X, -c2.Place.Y, (-c2.Place.Z));
                Vector3 n = (v2 - v0).Cross(v1 - v0);
                n = n.LengthSquared() > 1e-6f ? n.Normalized() : Vector3.Up;
                for (int c = 0; c < 3; c++)
                {
                    int pci = c > 0 ? (3 - c) : c;
                    Wild3StageMesh.Corner pt = prop.Corners[prop.Triangles[t * 3 + pci]];
                    int vi = t * 3 + c;
                    verts[vi] = new Vector3(pt.Place.X, -pt.Place.Y, (-pt.Place.Z));
                    norms[vi] = n;
                    uvs[vi] = new Vector2(pt.Texture.X, pt.Texture.Y);
                    cols[vi] = new Color(
                        Math.Clamp(pt.Colour.X / 128f, 0f, 2f),
                        Math.Clamp(pt.Colour.Y / 128f, 0f, 2f),
                        Math.Clamp(pt.Colour.Z / 128f, 0f, 2f),
                        1f);
                }
            }
            var arr = new Godot.Collections.Array();
            arr.Resize((int)Mesh.ArrayType.Max);
            arr[(int)Mesh.ArrayType.Vertex] = verts;
            arr[(int)Mesh.ArrayType.Normal] = norms;
            arr[(int)Mesh.ArrayType.TexUV] = uvs;
            arr[(int)Mesh.ArrayType.Color] = cols;
            am.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
            var mat = new StandardMaterial3D
            {
                // lit by the colours baked into its corners, as the console lights its stage models
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                // the console multiplies texture by corner colour in the picture's own (display) scale
                VertexColorIsSrgb = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
            if (texMap.TryGetValue(part.TextureIndex, out var ti))
            {
                mat.AlbedoTexture = ti.Tex;
                if (ti.HasSemiAlpha)
                    mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                else if (ti.HasAlpha)
                {
                    mat.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    mat.AlphaScissorThreshold = 0.25f;
                }
                if (!_stageTextureMaterials.TryGetValue(part.TextureIndex, out List<StandardMaterial3D>? matList))
                    _stageTextureMaterials[part.TextureIndex] = matList = [];
                matList.Add(mat);
            }
            am.SurfaceSetMaterial(surfIdx++, mat);
        }
        return surfIdx > 0 ? am : null;
    }
    private float _stageFadeAlpha;
    private Label? _ecnLabel;
    private PanelContainer? _worldMapPanel;
    private Label? _worldMapLabel;
    private WorldMapRegionList? _worldMapRegions;
    private ProgressBar? _worldMapDiscoveryBar;
    private ProgressBar? _worldMapCompletionBar;

    /// <summary>The world map's row's star icon: the inline UI icon 155, the gold five pointed star.</summary>
    private TextureRect? _worldMapWarpStarIcon;

    /// <summary>The camp tab bar, which the retail keeps at the top of the world map too.</summary>
    private CampPageBar? _worldMapCampBar;

    /// <summary>The camp menu's GARDEN page's grid of plots.</summary>
    private CampGardenGrid? _campGardenGrid;

    /// <summary>The camp menu's SYSTEM page's window.</summary>
    private CampSystemWindow? _campSystemWindow;

    /// <summary>The world map's row's words: "Warp Star".</summary>
    private Label? _worldMapWarpStarTag;

    /// <summary>
    /// The camp STATUS page's cards' three gauges: the force points', the material count's
    /// and the vitality's.
    /// </summary>
    /// <remarks>
    /// Each card carries its own three, so the array is indexed by the card first.
    /// </remarks>
    private readonly Control[][] _campCardGauges =
    [
        new Control[3], new Control[3], new Control[3], new Control[3], new Control[3],
    ];

    /// <summary>How many party cards the camp menu shows at most.</summary>
    /// <remarks>
    /// The disc's ARM page draws five windows -- one for each member of the party -- at the
    /// camp window's offsets 192, 256, 320, 384 and 448 (<c>0x00226B9C</c>..<c>0x00226BD0</c>),
    /// so the camp's cards follow the party's size up to five.
    /// </remarks>
    public const int CampCardCapacity = 5;

    /// <summary>The camp STATUS page's cards' own gauge boxes.</summary>
    private readonly Control[] _campCardGaugeBoxes = new Control[5];

    /// <summary>The camp STATUS page's cards' gauges' own fills.</summary>
    private readonly TextureRect[][] _campCardGaugeFills =
    [
        new TextureRect[3], new TextureRect[3], new TextureRect[3], new TextureRect[3], new TextureRect[3],
    ];

    /// <summary>
    /// The camp STATUS page's cards' material count gauges' four segments.
    /// </summary>
    private readonly ColorRect[][][] _campCardGaugeSegments =
    [
        [new ColorRect[4], new ColorRect[4], new ColorRect[4]],
        [new ColorRect[4], new ColorRect[4], new ColorRect[4]],
        [new ColorRect[4], new ColorRect[4], new ColorRect[4]],
        [new ColorRect[4], new ColorRect[4], new ColorRect[4]],
        [new ColorRect[4], new ColorRect[4], new ColorRect[4]],
    ];

    /// <summary>The world map's row's warp star count.</summary>
    private Label? _worldMapWarpStarCount;
    private int _worldMapSelection;

    /// <summary>The retail world map's selected region (Midland Station, Westwood, ...).</summary>
    private int _worldMapRegionCursor;
    public bool WorldMapOpen => _worldMapPanel is { Visible: true };

    /// <summary>
    /// Retail Filgaia Overworld map display mode (<c>SCUS_972.03 0x00260A40..0x00260E24</c>):
    /// <c>0</c> = Off/Compass, <c>1</c> = Local Map (<c>#30 MapScope</c>), <c>2</c> = World Map (<c>#31 WorldScreen</c>),
    /// <c>3</c> = Transparent World Map (<c>#30 &amp;&amp; #31</c>).
    /// </summary>
    public int OverworldMapMode { get; private set; }
    public bool InOverworld { get; private set; }
    private Node3D? _overworldLandmarksRoot;
    private MeshInstance3D? _overworldTerrainNode;
    private Vector3 _overworldOrigin;
    private float _overworldTerrainBaseY;
    private bool _overworldBaseYInitialized;
    private int _overworldStreamTileX = int.MinValue;
    private int _overworldStreamTileZ = int.MinValue;
    public (int TileX, int TileZ) OverworldStreamTile => (_overworldStreamTileX, _overworldStreamTileZ);
    public int VisibleOverworldLandmarks { get; private set; }
    private PanelContainer? _chapterCard;
    private Label? _chapterCardHeading;
    private Label? _chapterCardLabel;
    private float _chapterCardTimer;
    public bool ChapterCardVisible => _chapterCard is { Visible: true };

    /// <summary>The Yes/No menu a question (<c>&lt;13&gt;9</c>) puts up under its text, in the picture's pixels.</summary>
    private Control? _choicePanel;
    private Control? _choiceHighlight;
    private Control? _answerOutline;
    private Line2D? _speakerTabRim, _speakerTabUnderline;

    /// <summary>
    /// The outline round a listed answer: the longplay frames Gallows's "1. I can't tell you." from x 32 to 609 and y 307
    /// to 335 (55:58), light along its top and left, dark along its right and bottom, and draws nothing inside.
    /// </summary>
    private static readonly Rect2 AnswerOutline = new(32f, 307f, 578f, 29f);
    private FontFile? _choiceFont;

    /// <summary>How many answers the waiting question offers, or 0 when no question waits.</summary>
    private int _choiceAnswers;
    private int _selectedChoice;
    public bool ChoicePromptOpen => _choiceAnswers > 0;
    public int SelectedChoice => _selectedChoice;
    public bool ChoiceMenuVisible => _choicePanel is { Visible: true };

    /// <summary>Where the outline round the chosen listed answer stands, or null when no list is asked.</summary>
    public Vector2? AnswerOutlineAt => _answerOutline is { Visible: true } outline ? outline.Position : null;

    /// <summary>
    /// The longplay's Yes/No under the library's notice (674 s): an olive band from (44, 190) to (132, 258), brightest
    /// under the words (53, 53, 24 on the black room) and fading out to both sides; the words in the 24-pixel face, Yes
    /// at (73, 205) in the 16-pixel face (its ink from 75 to 103 and 205 to 217) and No 21 below; the chosen word in a
    /// bevelled box from (70, 202), 36 by 20, light on its top and left edges (about 115) and dark on its bottom and right.
    /// </summary>
    private static readonly Rect2 ChoiceBand = new(44f, 190f, 88f, 68f);
    private static readonly Vector2 ChoiceWordAt = new(73f, 205f), ChoiceBoxAt = new(70f, 202f), ChoiceBoxSize = new(36f, 20f);
    private const float ChoiceLinePitch = 21f;
    private Wild3SfxBank? _stagePrimarySfxBank;
    private Wild3SfxBank? _stageSecondarySfxBank;
    private string _campStatus = "";

    /// <summary>The room's event points (slice blocks 2 and 3), read when the slice loads.</summary>
    private List<Wild3EventPoint> _eventPoints = [];
    public IReadOnlyList<Wild3EventPoint> EventPoints => _eventPoints;
    public Wild3EventImage? EventImage => _eventImage;

    /// <summary>The event entry of the point the player last touched, as retail keeps it (0x668dd0), or 0.</summary>
    private int _contactEntry;

    /// <summary>Whether an event the field started is still running.</summary>
    private bool FieldEventRunning => _eventMachine is { Status: ScriptStatus.Running or ScriptStatus.Waiting };

    /// <summary>
    /// The point whose box the player's box overlaps, nearest first, as retail's contact test does (0x1f0a00): the
    /// player is a box 30 to each side and 100 tall about where they stand, and each point's box is its place plus the
    /// offset, out to its half sizes, up to its height. Places are in the disc's axes, so the player's are turned back.
    /// </summary>
    private Wild3EventPoint? TouchedPoint(Vector3 field)
    {
        float px = field.X, py = -field.Y, pz = -field.Z;
        Wild3EventPoint? best = null;
        float bestDistance = float.MaxValue;
        bool flyingLombardia = InOverworld && _content.World.ActiveTransport == Wild3Transport.Lombardia;
        foreach (Wild3EventPoint point in _eventPoints)
        {
            short x = point.X, y = point.Y, z = point.Z;
            short halfX = point.HalfX, height = point.Height, halfZ = point.HalfZ;
            if (_eventImage is { } img && point.Entry >= 0 && point.Entry < img.ActorDefinitions.Count)
            {
                Wild3StageActorDef def = img.ActorDefinitions[point.Entry];
                // SCUS_972.03 0x001F0B4C..0x001F0B54: ContactFlags & 0x8000 disables touch/interaction.
                if ((def.ContactFlags & 0x8000) != 0) continue;
                // SCUS_972.03 0x001F0B8C..0x001F0BA4: flying Lombardia only allows entry 50 contact on Overworld.
                if (flyingLombardia && point.Entry != 50) continue;
                Wild3ResolvedStageActorState state = def.ResolveRetailActorState(
                    point,
                    flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
                // SCUS_972.03 0x001F0B34..0x001F0B3C: hidden actors (124(s2) & 2 == 0) cannot be touched.
                if (!state.Visible) continue;
                x = state.X; y = state.Y; z = state.Z;
                halfX = state.HalfX; height = state.Height; halfZ = state.HalfZ;
            }
            if (halfX == 0 || halfZ == 0) continue;
            float cx = x + point.OffsetX, cy = y + point.OffsetY, cz = z + point.OffsetZ;
            if (MathF.Abs(px - cx) > 30f + MathF.Abs(halfX) || MathF.Abs(pz - cz) > 30f + MathF.Abs(halfZ)) continue;
            // heights grow upward as negative numbers: the player spans py-100..py and the box cy+height..cy
            float boxTop = cy + Math.Min((int)height, 0), boxBottom = cy + Math.Max((int)height, 0);
            if (py - 100f > boxBottom || py < boxTop) continue;
            float distance = (px - cx) * (px - cx) + (pz - cz) * (pz - cz);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = point with { X = x, Y = y, Z = z, HalfX = halfX, Height = height, HalfZ = halfZ };
            }
        }
        return best;
    }

    /// <summary>
    /// The field's event start as retail's (0x177da0): a point whose definition starts on contact (+0x14 bit 0, the
    /// doors) runs its entry when the player comes onto it, and not again while they stay on the same entry; any other
    /// point runs its entry when the player presses circle on it.
    /// </summary>
    private bool StartTouchedEvent(Vector3 field, bool buttonPressed)
    {
        if (_eventImage is not { } image || FieldEventRunning) return false;
        Wild3EventPoint? touched = TouchedPoint(field);
        int previous = _contactEntry;
        _contactEntry = touched?.Entry ?? 0;
        // the room's first frame only notes what the player stands on, so arriving on a door does not take it again
        if (previous < 0 && !buttonPressed) return false;
        if (touched is not { } point) return false;
        bool hasDef = point.Entry >= 0 && point.Entry < image.ActorDefinitions.Count;
        bool isLiftable = hasDef && image.ActorDefinitions[point.Entry].IsLiftableCrate;
        if (!isLiftable && point.Entry >= image.EventEntries.Count) return false;
        bool onContact = hasDef && image.ActorDefinitions[point.Entry].StartsOnContact;
        if (onContact ? previous == point.Entry : !buttonPressed) return false;
        if (!onContact && hasDef && image.ActorDefinitions[point.Entry].RequiresFacing
            && _field?.Actors.TryGetValue("0", out Node3D? player) == true)
        {
            float yaw = player.Rotation.Y;
            if (!point.IsFacedBy(field.X, -field.Z, MathF.Sin(yaw), -MathF.Cos(yaw)))
                return false;
        }
        // SCUS_972.03 0x001783F0..0x00178404 -> 0x001308A0: liftable crates (ContactFlags & 0x0010) resolve stack-top
        // (0x001306D0) and weight class (0x00130A58..0x00130AE8); Heavy crates (class 2) require Mighty Gloves (#7).
        if (!onContact && isLiftable)
        {
            if (_shatteredCrateEntries.Contains(point.Entry)) return false;
            Wild3EventPoint topPoint = Wild3StageActorDef.ResolveRetailCrateStackTop(
                point, _eventPoints, image.ActorDefinitions,
                flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            if (topPoint.Entry >= 0 && topPoint.Entry < image.ActorDefinitions.Count)
            {
                Wild3StageActorDef topDef = image.ActorDefinitions[topPoint.Entry];
                if (topDef.RequiresMightyGlovesToLift(topPoint.HalfX))
                {
                    LastCrateLiftSfxId = 0;
                    LastCrateLiftBlockedByWeight = true;
                    PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                    return false;
                }
                int weightClass = topDef.ResolveRetailCrateWeightClass(topPoint.HalfX);
                LastCrateLiftBlockedByWeight = false;
                LastCrateLiftSfxId = Wild3Executable.CrateLiftLightSfxId;
                PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.CrateLiftLightSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                BeginCarryCrate(topPoint, weightClass);
                return true;
            }
        }
        if (point.Entry >= image.EventEntries.Count) return false;
        // SCUS_972.03 0x001781E4..0x0017821C -> 0x00172820: actors with TransitionFlags (+0x18) & 0x02 advance world timers & Secret Garden by +1 (SubFlags==0) or +10 (SubFlags!=0).
        if (hasDef && point.Entry < image.ActorDefinitions.Count)
        {
            int gardenTicks = image.ActorDefinitions[point.Entry].RetailGardenInteractionTicks;
            if (gardenTicks > 0) _content.World.AdvanceRetailWorldTimers(gardenTicks);
        }
        RunEvent(point.Entry, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagTalk);
        return true;
    }

    /// <summary>Event entry most recently struck by <see cref="UseFieldTool"/> or <see cref="UseFieldKeyItem"/>, or -1 if none.</summary>
    public int LastFieldToolHitEntry { get; private set; } = -1;
    /// <summary>Total actors struck by the most recent <see cref="UseFieldTool"/> call (e.g. Bomb blast <c>0x00230670</c> or pass-through projectiles <c>0x002301EC</c>).</summary>
    public int LastFieldToolHitCount { get; private set; }
    /// <summary>True when the most recent <see cref="UseFieldTool"/> call was blocked by a retail gate (<c>SCUS_972.03 0x00138330 / 0x00138614 / 0x001386E0</c>).</summary>
    public bool LastFieldToolBlocked { get; private set; }
    /// <summary>True when the most recent bare-hand lift attempt was rejected by a Heavy crate requiring Mighty Gloves (<c>SCUS_972.03 0x00130A58..0x00130AE8</c>).</summary>
    public bool LastCrateLiftBlockedByWeight { get; private set; }
    /// <summary>Retail SFX ID emitted on the most recent crate lift (<c>0x403C</c> light/medium, <c>0x403D</c> heavy/Mighty Gloves, or <c>0</c>).</summary>
    public int LastCrateLiftSfxId { get; private set; }
    private int _carriedCrateEntry = -1;
    private int _carriedCrateWeightClass;
    private Wild3EventPoint _carriedCratePoint;
    private readonly HashSet<int> _shatteredCrateEntries = [];
    /// <summary>Stage actor entry of the crate/pot currently carried overhead (<c>SCUS_972.03 0x001308A0..0x00131C64</c>), or -1.</summary>
    public int CarriedCrateEntry => _carriedCrateEntry;
    /// <summary>Retail weight class (<c>0</c>=light, <c>1</c>=medium, <c>2</c>=heavy) of the currently carried crate.</summary>
    public int CarriedCrateWeightClass => _carriedCrateWeightClass;
    /// <summary>True while the player is carrying a lifted crate or pot overhead.</summary>
    public bool IsCarryingCrate => _carriedCrateEntry >= 0;
    /// <summary>True when on-foot dashing is permitted (<c>SCUS_972.03 0x001311B4..0x001311C4</c>: blocked while carrying a Heavy weight-class-2 crate).</summary>
    public bool CanDashOnFoot => _content.World.ActiveTransport == Wild3Transport.Foot && (!IsCarryingCrate || _carriedCrateWeightClass != 2);
    /// <summary>Retail SFX ID emitted on the most recent crate throw/shatter/place (<c>0x4005</c> pot shatter, <c>0x403C</c>/<c>0x403D</c> crate land, or <c>0</c>).</summary>
    public int LastCrateThrowSfxId { get; private set; }
    /// <summary>Target actor entry struck by the most recent thrown/placed crate (<c>SCUS_972.03 0x00230B50..0x00230D94</c>), or -1.</summary>
    public int LastCrateThrowHitEntry { get; private set; } = -1;
    /// <summary>True when the most recent on-foot dash attempt was blocked by carrying a Heavy crate (<c>SCUS_972.03 0x001311B4..0x001311C4</c>).</summary>
    public bool LastFieldDashBlockedByHeavyCrate { get; private set; }
    private Wild3FieldDashState _fieldDashState = Wild3FieldDashState.Idle;
    private int _fieldDashPhase;
    private float _fieldDashSpeedPs2;
    private Vector3 _fieldDashDir = Vector3.Back;
    private bool _isLedgeBracing;
    private Vector3 _ledgeBraceDropTarget;
    private int _ledgeBraceWalkFrames;
    /// <summary>Active retail Field Dash / Skid state (<c>SCUS_972.03 0x00133820..0x00133B30</c>).</summary>
    public Wild3FieldDashState FieldDashState => _fieldDashState;
    /// <summary>Current retail Field Dash speed in PS2 units/frame (<c>0</c> idle, <c>4.5..9.0</c> dashing/skidding).</summary>
    public float FieldDashSpeedPs2 => _fieldDashSpeedPs2;
    /// <summary>True once on-foot Dash reaches retail full speed (<c>9.0f</c> PS2 units/frame, <c>0x001339F0</c>).</summary>
    public bool IsFieldDashFullSpeed => _fieldDashState == Wild3FieldDashState.Dashing && _fieldDashSpeedPs2 >= Wild3World.RetailFieldMaxDashSpeedPs2PerFrame - 0.001f;
    /// <summary>True while decelerating in retail Field Skid inertia (<c>SCUS_972.03 0x00133A58</c>).</summary>
    public bool IsFieldSkidding => _fieldDashState == Wild3FieldDashState.Skidding && _fieldDashSpeedPs2 > 0f;
    /// <summary>True when the most recent movement step locked facing yaw via <see cref="Wild3ControllerAction.FixCharacter"/>.</summary>
    public bool LastFieldFacingLocked { get; private set; }
    /// <summary>True while the Drifter is bracing at a cliff/ledge edge (<c>SCUS_972.03 0x00133650..0x00133814</c>).</summary>
    public bool IsLedgeBracing => _isLedgeBracing;
    /// <summary>Retail SFX ID emitted on the most recent Ledge Edge Brace (<c>0x4007</c>, <c>SCUS_972.03 0x0013378C</c>).</summary>
    public int LastLedgeBraceSfxId { get; private set; }
    private float _overworldCameraYaw;
    private float _dashWallBonkFrames;
    /// <summary>Current Filgaia Overworld horizontal camera yaw in radians (rotated via <see cref="Wild3ControllerAction.RotateMapLeft"/> / <see cref="Wild3ControllerAction.RotateMapRight"/>).</summary>
    public float OverworldCameraYaw => _overworldCameraYaw;
    /// <summary>True while recovering from a retail full-speed Dash Wall-Bonk recoil (<c>SCUS_972.03 0x00133C20..0x00133D88</c>: 15 frames).</summary>
    public bool IsDashWallBonking => _dashWallBonkFrames > 0f;
    /// <summary>Count of full-speed Dash Wall-Bonk recoils triggered in this room (<c>SCUS_972.03 0x0013B544..0x0013B57C</c>).</summary>
    public int LastDashWallBonkCount { get; private set; }
    /// <summary>Retail Wall-Bonk recoil mode (<c>1</c>=knockback when 70u behind is clear, <c>2</c>=in-place stun at <c>0x00133CA8</c>).</summary>
    public int LastDashWallBonkMode { get; private set; }
    /// <summary>Retail SFX ID emitted on the most recent Dash-to-Skid brake transition (<c>0x4003</c>, <c>SCUS_972.03 0x0013947C</c>).</summary>
    public int LastFieldSkidSfxId { get; private set; }
    /// <summary>Retail SFX ID emitted on the most recent field-to-battle encounter transition (<c>0x4043</c>, <c>SCUS_972.03 0x00116E3C</c>).</summary>
    public int LastBattleTransitionSfxId { get; private set; }

    /// <summary>Resets retail on-foot Dash/Skid inertia (<c>SCUS_972.03 0x0012EB10</c>).</summary>
    public void ResetFieldDashState()
    {
        _fieldDashState = Wild3FieldDashState.Idle;
        _fieldDashPhase = 0;
        _fieldDashSpeedPs2 = 0f;
    }

    /// <summary>Exits retail Ledge Edge Brace state (<c>SCUS_972.03 0x0012EB40</c>).</summary>
    public void CancelLedgeBrace()
    {
        _isLedgeBracing = false;
        _ledgeBraceWalkFrames = 0;
    }

    /// <summary>
    /// Confirms a retail Ledge Edge Brace jump-down (<c>SCUS_972.03 0x001337A4..0x001337C4</c>: Circle press
    /// while bracing at an edge hops down to the lower floor with <c>0x4008</c> / <c>0x4020</c>).
    /// </summary>
    public bool ConfirmLedgeBraceDrop()
    {
        if (!_isLedgeBracing || _field is null || !_field.Actors.TryGetValue("0", out Node3D? playerNode)) return false;
        Vector3 dropPos = _ledgeBraceDropTarget;
        CancelLedgeBrace();
        ResetFieldDashState();
        playerNode.Position = dropPos;
        LastSafeFieldPosition = dropPos;
        _hasSafeFieldPosition = true;
        LastFieldFallKind = 1;
        LastFieldFallSfxId = Wild3Executable.FieldLandSfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldFallSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldLandSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        if (IsCarryingCrate && _field.Actors.TryGetValue(_carriedCrateEntry.ToString(), out Node3D? carriedNode))
            carriedNode.Position = dropPos + new Vector3(0f, 38f, 0f);
        return true;
    }

    private void EnterLedgeBrace(Node3D playerNode, Vector3 dropTarget)
    {
        ResetFieldDashState();
        _isLedgeBracing = true;
        _ledgeBraceDropTarget = dropTarget;
        _ledgeBraceWalkFrames = 0;
        playerNode.Rotation = new Vector3(0f, Wild3World.ComputeRetailLedgeBraceYaw(playerNode.Rotation.Y), 0f);
        LastLedgeBraceSfxId = Wild3Executable.FieldSlideSfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldSlideSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        // SCUS_972.03 0x001392DC..0x00139310: First Ledge Edge Brace latches Flag[2015]=1 & triggers Common Event 2010.
        if (!_content.World.HasCompletedFirstDashTutorial)
        {
            int evt = _content.World.TryTriggerFirstDashTutorialEvent();
            if (evt >= 0) _content.World.TriggerRetailCommonEvent(evt, StageSlice);
        }
    }

    /// <summary>Clears any carried or shattered crate state (invoked on room/stage transitions).</summary>
    public void ClearCarriedCrateState()
    {
        _carriedCrateEntry = -1;
        _carriedCrateWeightClass = 0;
        _carriedCratePoint = default;
        _shatteredCrateEntries.Clear();
        LastCrateThrowSfxId = 0;
        LastCrateThrowHitEntry = -1;
        LastFieldDashBlockedByHeavyCrate = false;
        ResetFieldDashState();
        CancelLedgeBrace();
        LastFieldFacingLocked = false;
        LastLedgeBraceSfxId = 0;
        _dashWallBonkFrames = 0f;
        LastDashWallBonkCount = 0;
        LastDashWallBonkMode = 0;
        LastFieldSkidSfxId = 0;
        _horseJumpActive = false;
        _horseJumpFrame = 0f;
        _sandcraftEngineLoopActive = false;
        _lombardiaFlightLoopActive = false;
    }

    private void BeginCarryCrate(Wild3EventPoint liftedPoint, int weightClass)
    {
        _carriedCrateEntry = liftedPoint.Entry;
        _carriedCrateWeightClass = weightClass;
        _carriedCratePoint = liftedPoint;
        // Remove carried crate from ground event points while held so hidden Field Gems underneath are immediately unblocked (0x0022F980).
        for (int i = _eventPoints.Count - 1; i >= 0; i--)
        {
            if (_eventPoints[i].Entry == liftedPoint.Entry) { _eventPoints.RemoveAt(i); break; }
        }
        if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? p0)
            && _field.Actors.TryGetValue(liftedPoint.Entry.ToString(), out Node3D? crateNode))
        {
            crateNode.Visible = true;
            crateNode.Position = p0.Position + new Vector3(0f, 38f, 0f);
        }
    }

    /// <summary>
    /// Throws/shatters a carried light pot (<c>weightClass == 0</c>, SFX <c>0x4005</c> at <c>SCUS_972.03 0x00131C5C</c>)
    /// or places a carried medium/heavy crate snapped to the retail 35-unit PS2 grid (<c>0x00131C80..0x00131D20</c>),
    /// scanning <see cref="Wild3StageActorDef.FindRetailThrownCrateHits"/> (<c>0x00230B50..0x00230D94</c>) and dispatching
    /// <c>V[125] = 100</c> / <c>Flag[2003]</c> on struck <c>ReactsToThrownObject</c> actors.
    /// </summary>
    public bool ThrowOrPlaceCarriedCrate(bool forcePlace = false)
    {
        if (!IsCarryingCrate || _field is null || !_field.Actors.TryGetValue("0", out Node3D? walker))
            return false;
        int entry = _carriedCrateEntry;
        int weightClass = _carriedCrateWeightClass;
        Wild3EventPoint carried = _carriedCratePoint;
        _carriedCrateEntry = -1;
        _carriedCrateWeightClass = 0;
        LastCrateThrowHitEntry = -1;

        float px = walker.Position.X;
        float py = -walker.Position.Y;
        float pz = -walker.Position.Z;
        float yaw = walker.Rotation.Y;
        float fx = MathF.Sin(yaw);
        float fz = -MathF.Cos(yaw);
        float throwDist = forcePlace && weightClass != 0 ? 55f : 70f;
        float rawX = px + fx * throwDist;
        float rawZ = pz + fz * throwDist;
        short landX = weightClass == 0
            ? (short)Math.Clamp(MathF.Round(rawX), short.MinValue, short.MaxValue)
            : Wild3StageActorDef.SnapRetailCrateCoordinate(rawX);
        short landY = (short)Math.Clamp(MathF.Round(py), short.MinValue, short.MaxValue);
        short landZ = weightClass == 0
            ? (short)Math.Clamp(MathF.Round(rawZ), short.MinValue, short.MaxValue)
            : Wild3StageActorDef.SnapRetailCrateCoordinate(rawZ);
        Wild3EventPoint landedPoint = carried with { X = landX, Y = landY, Z = landZ };

        bool ranOwnEvent = false;
        if (_eventImage is { } img)
        {
            List<Wild3EventPoint> hits = Wild3StageActorDef.FindRetailThrownCrateHits(
                landedPoint, _eventPoints, img.ActorDefinitions,
                flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            if (hits.Count > 0)
            {
                // SCUS_972.03 0x00230D40 & 0x00230D78: both the thrown crate's event and every struck actor's V[125]=100 / Flag[2003] event enqueue via 0x1774A0.
                if (entry >= 0 && entry < img.EventEntries.Count)
                {
                    QueueOrRunEvent(entry, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagTalk);
                    ranOwnEvent = true;
                }
                foreach (Wild3EventPoint hit in hits)
                {
                    LastCrateThrowHitEntry = hit.Entry;
                    _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = 100;
                    if (hit.Entry >= 0 && hit.Entry < img.EventEntries.Count)
                        QueueOrRunEvent(hit.Entry, 100, Wild3EventVm.EventTriggerFlagFieldTool);
                }
            }
        }

        if (weightClass == 0)
        {
            // SCUS_972.03 0x00131C44..0x00131C5C: light pots/vases shatter on throw and emit SFX 0x4005.
            _shatteredCrateEntries.Add(entry);
            LastCrateThrowSfxId = Wild3Executable.CratePotShatterSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.CratePotShatterSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
            if (_field.Actors.TryGetValue(entry.ToString(), out Node3D? potNode))
                potNode.Visible = false;
            if (!ranOwnEvent && _eventImage is { } potImg && entry >= 0 && entry < potImg.EventEntries.Count)
                RunEvent(entry, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagTalk);
        }
        else
        {
            // SCUS_972.03 0x001360C0..0x00136114: placed/thrown crates over a 0x4000 pit fall into the abyss instead of floating.
            bool fellIntoPit = false;
            if (ActiveSliceCollisionCells.Count > 0)
            {
                float gx = landedPoint.X, gy = -landedPoint.Y, gz = -landedPoint.Z;
                Wild3StageSurfaceSample surf = Wild3StageField.SampleCollisionCells(ActiveSliceCollisionCells, gx, gz, gy, maxDeltaY: 34f);
                if (surf.IsPitFallSurface) fellIntoPit = true;
                else if (!surf.Hit && !surf.Blocked)
                {
                    Wild3StageSurfaceSample drop = Wild3StageField.SampleCollisionDropBelow(ActiveSliceCollisionCells, gx, gz, gy);
                    if (drop.IsPitFallSurface) fellIntoPit = true;
                }
            }
            if (fellIntoPit)
            {
                LastCrateThrowSfxId = Wild3Executable.FieldFallSfxId;
                PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldFallSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                if (_field.Actors.TryGetValue(entry.ToString(), out Node3D? crateNode))
                    crateNode.Visible = false;
            }
            else
            {
                // SCUS_972.03 0x00131C68..0x00131D20: medium/heavy crates snap to the 35-unit grid and remain interactive at the new spot.
                _eventPoints.Add(landedPoint);
                int landSfx = weightClass == 2 ? Wild3Executable.CrateLiftHeavySfxId : Wild3Executable.CrateLiftLightSfxId;
                LastCrateThrowSfxId = landSfx;
                PlaySfxClip(_content.ResolveRetailSfxClip(landSfx, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                if (_field.Actors.TryGetValue(entry.ToString(), out Node3D? crateNode))
                {
                    crateNode.Visible = true;
                    crateNode.Position = new Vector3(landedPoint.X, -landedPoint.Y, -landedPoint.Z);
                }
            }
        }
        return true;
    }
    private readonly HashSet<int> _collectedFieldGemEntries = [];
    /// <summary>Stage actor entry of the most recently collected dungeon Field Gem (<c>ModelSlot 200..205</c>, <c>SCUS_972.03 0x0022FBF0..0x0022FDD8</c>), or -1.</summary>
    public int LastCollectedFieldGemEntry { get; private set; } = -1;
    /// <summary>Retail SFX ID emitted on the most recent dungeon Field Gem pickup (<c>0x400A</c> / <c>16394</c>, or <c>0</c>).</summary>
    public int LastCollectedFieldGemSfxId { get; private set; }

    /// <summary>
    /// Scans active dungeon Field Gems (<c>ModelSlot 200..205</c>, <c>SCUS_972.03 0x0022FBF0..0x0022FDD8</c>) touched by
    /// <paramref name="field"/>, skipping gems obstructed by a crate/chest within <c>35.0f</c> (<c>0x0022F980..0x0022FA60</c>),
    /// applying VIT/ECN + Flag[2016]/CE 2011 via <see cref="Wild3World.CollectRetailFieldGem"/>, setting <c>Flag1</c> when
    /// present (<c>0x0022FD74..0x0022FD90</c>), and playing SFX <c>0x400A</c>. Returns number of gems collected.
    /// </summary>
    public int TryCollectTouchedFieldGems(Vector3 field)
    {
        if (InOverworld || FieldEventRunning || _eventImage is not { } image || _eventPoints.Count == 0) return 0;
        int collected = 0;
        float px = field.X;
        float pz = -field.Z;
        for (int i = 0; i < _eventPoints.Count; i++)
        {
            Wild3EventPoint pt = _eventPoints[i];
            if (pt.Entry <= 0 || pt.Entry >= image.ActorDefinitions.Count || _collectedFieldGemEntries.Contains(pt.Entry)) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            if (!def.IsRetailFieldGem || (def.ContactFlags & 0x8000) != 0) continue;
            Wild3ResolvedStageActorState st = def.ResolveRetailActorState(pt, flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            if (!st.Visible) continue;
            float hx = MathF.Max(20f, MathF.Abs(st.HalfX));
            float hz = MathF.Max(20f, MathF.Abs(st.HalfZ));
            if (MathF.Abs(px - st.X) > hx || MathF.Abs(pz - st.Z) > hz) continue;
            Wild3EventPoint resolvedPt = pt with { X = st.X, Y = st.Y, Z = st.Z, HalfX = st.HalfX, Height = st.Height, HalfZ = st.HalfZ };
            if (Wild3StageActorDef.IsRetailFieldGemBlockedByActor(
                resolvedPt, _eventPoints, image.ActorDefinitions,
                flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0))
                continue;
            _collectedFieldGemEntries.Add(pt.Entry);
            if (_field is not null && _field.Actors.TryGetValue(pt.Entry.ToString(), out Node3D? gemNode))
                gemNode.Visible = false;
            _content.World.CollectRetailFieldGem(def.ModelSlot);
            if (def.Flag1 >= 0 && def.Flag1 < _content.World.ValueCount)
                _content.World[def.Flag1] = 1;
            LastCollectedFieldGemEntry = pt.Entry;
            LastCollectedFieldGemSfxId = Wild3Executable.FieldGemPickupSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldGemPickupSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
            collected++;
        }
        if (collected > 0) RefreshEcnHud();
        return collected;
    }

    /// <summary>
    /// Collects the dungeon Field Gem the scripted gem hooks <c>2074</c> and <c>2075</c> ask for
    /// (<c>SCUS_972.03 0x001AD1A4</c> / <c>0x001AD948</c>): the retail tick walks the stage's actors,
    /// finds the one the player is standing on and awards it through <c>0x0018E420</c> (VIT for object
    /// <c>202</c>/<c>205</c>) and <c>0x0018E4B0</c> (encounter gauge for object <c>200</c>/<c>203</c>).
    /// Returns the applied VIT/ECN delta, or <c>-1</c> when the player is not on a gem.
    /// </summary>
    public int CollectScriptedFieldGem(int gemObjectId)
    {
        if (InOverworld || FieldEventRunning || _eventImage is not { } image || _eventPoints.Count == 0) return -1;
        if (_field is null || !_field.Actors.TryGetValue("0", out Node3D? player)) return -1;
        float px = player.Position.X;
        float pz = -player.Position.Z;
        for (int i = 0; i < _eventPoints.Count; i++)
        {
            Wild3EventPoint pt = _eventPoints[i];
            if (pt.Entry <= 0 || pt.Entry >= image.ActorDefinitions.Count || _collectedFieldGemEntries.Contains(pt.Entry)) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            if (!def.IsRetailFieldGem || (def.ContactFlags & 0x8000) != 0) continue;
            Wild3ResolvedStageActorState st = def.ResolveRetailActorState(pt, flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            if (!st.Visible) continue;
            float hx = MathF.Max(20f, MathF.Abs(st.HalfX));
            float hz = MathF.Max(20f, MathF.Abs(st.HalfZ));
            if (MathF.Abs(px - st.X) > hx || MathF.Abs(pz - st.Z) > hz) continue;
            Wild3EventPoint resolvedPt = pt with { X = st.X, Y = st.Y, Z = st.Z, HalfX = st.HalfX, Height = st.Height, HalfZ = st.HalfZ };
            if (Wild3StageActorDef.IsRetailFieldGemBlockedByActor(
                resolvedPt, _eventPoints, image.ActorDefinitions,
                flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0))
                continue;
            _collectedFieldGemEntries.Add(pt.Entry);
            if (_field.Actors.TryGetValue(pt.Entry.ToString(), out Node3D? gemNode))
                gemNode.Visible = false;
            int delta = _content.World.CollectRetailFieldGem(def.ModelSlot);
            if (def.Flag1 >= 0 && def.Flag1 < _content.World.ValueCount)
                _content.World[def.Flag1] = 1;
            LastCollectedFieldGemEntry = pt.Entry;
            LastCollectedFieldGemSfxId = Wild3Executable.FieldGemPickupSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldGemPickupSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
            RefreshEcnHud();
            return delta;
        }
        return -1;
    }

    private List<Wild3EventPoint> FindAllToolTargetPoints(int retailToolId)
    {
        var results = new List<(Wild3EventPoint Point, bool Completed, float DistSq)>();
        if (_eventImage is not { } image || _eventPoints.Count == 0 || _field is null || !_field.Actors.TryGetValue("0", out Node3D? player))
            return [];
        float px = player.Position.X, pz = -player.Position.Z;
        float yaw = player.Rotation.Y;
        float fx = MathF.Sin(yaw), fz = -MathF.Cos(yaw);
        float maxRange = retailToolId switch
        {
            6 => 0f,      // Bomb (0x00230670..0x00230A10): omnidirectional blast radius around placed bomb
            11 => 0f,     // Kramer Dolls: omnidirectional sonic wave radius
            0 or 5 or 7 => 280f,
            _ => 650f,    // Changecrest, Boomerang, Grappling Hook, Freeze Ray, Steady Doll
        };
        float proximity = retailToolId switch
        {
            11 => 360f,
            6 => 280f,
            _ => 120f,
        };
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            if (pt.Entry >= image.EventEntries.Count && !(retailToolId == 7 && def.IsLiftableCrate)) continue;
            if (retailToolId == 10 && def.StartsOnContact) continue; // SCUS_972.03 0x00177E40: Steady Doll skips contact warps
            if (!def.MatchesRetailTool(retailToolId)) continue;
            if (!pt.IsHitByRay(px, pz, fx, fz, maxRange, proximity, out float distSq)) continue;
            bool alreadyCompleted = def.Flag1 >= 0 && def.Flag1 < _content.World.ValueCount && _content.World[def.Flag1] != 0;
            results.Add((pt, alreadyCompleted, distSq));
        }
        if (results.Count == 0) return [];
        if (retailToolId is 0 or 3 or 9)
        {
            // Retail projectile sweep (0x0022FED8 / 0x002301EC / 0x002304F4): nearest-first along ray; stop after first solid (non-pass-through) target.
            results.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
            var rayHits = new List<Wild3EventPoint>();
            foreach (var item in results)
            {
                rayHits.Add(item.Point);
                Wild3StageActorDef hitDef = image.ActorDefinitions[item.Point.Entry];
                if (!hitDef.PassesThroughProjectileTool(retailToolId)) break;
            }
            return rayHits;
        }
        results.Sort((a, b) =>
        {
            int cmp = a.Completed.CompareTo(b.Completed);
            return cmp != 0 ? cmp : a.DistSq.CompareTo(b.DistSq);
        });
        var ordered = new List<Wild3EventPoint>(results.Count);
        foreach (var item in results) ordered.Add(item.Point);
        return ordered;
    }

    private Wild3EventPoint? FindToolTargetPoint(int retailToolId)
    {
        List<Wild3EventPoint> hits = FindAllToolTargetPoints(retailToolId);
        return hits.Count > 0 ? hits[0] : null;
    }

    private Wild3EventPoint? FindKeyItemTargetPoint()
    {
        if (_eventImage is not { } image || _eventPoints.Count == 0 || _field is null || !_field.Actors.TryGetValue("0", out Node3D? player))
            return null;
        float px = player.Position.X, pz = -player.Position.Z;
        float yaw = player.Rotation.Y;
        float fx = MathF.Sin(yaw), fz = -MathF.Cos(yaw);
        Wild3EventPoint? best = null;
        float bestDist = float.MaxValue;
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= image.EventEntries.Count || pt.Entry >= image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            if ((def.ContactFlags & 0x8000) != 0 || !def.AcceptsKeyItem) continue;
            if (!pt.IsHitByRay(px, pz, fx, fz, 180f, 90f, out float distSq)) continue;
            if (distSq < bestDist) { bestDist = distSq; best = pt; }
        }
        return best;
    }

    /// <summary>
    /// Uses retail Key Item <paramref name="itemId"/> (e.g. Duplicator #26, Name Tag #35, Ark Scepter #128) against an
    /// adjacent <c>EventFlags &amp; 0x0004</c> room actor (<c>SCUS_972.03 0x002255A8..0x00225660</c>), writing <c>V[125] = itemId</c>,
    /// setting <c>Flag[2002] = 1</c> (and <c>V[126]/V[7]</c> on locked chests), and running its <c>STG/STGEVTD.BIN</c> script.
    /// </summary>
    public bool UseFieldKeyItem(int itemId)
    {
        LastFieldToolHitEntry = -1;
        if (FieldEventRunning || itemId < 0) return false;
        // SCUS_972.03 0x002252A8, 0x00225488..0x002254C0, & 0x002255A8..0x00225678:
        // non-camp-usable items (Flags1 & 0x01 == 0) cannot be used; readable story Key Items (#132/#133/#147/#150/#175)
        // write V[125]=itemId and dispatch Common Event 2002 (even on Overworld without an adjacent actor);
        // #138 Paperback or a missing AcceptsKeyItem (+0x14 & 0x0004) target writes V[125]=itemId and dispatches Common Event 2030.
        if (!Wild3World.IsRetailCampUsableItem(itemId)) return false;
        int specialCommonEvent = Wild3World.ResolveRetailFieldItemCommonEvent(itemId);
        if (specialCommonEvent >= 0)
        {
            if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
                _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = itemId;
            _content.World.TriggerRetailCommonEvent(specialCommonEvent, StageSlice);
            return specialCommonEvent == 2002;
        }
        if (InOverworld) return false;
        if (FindKeyItemTargetPoint() is not { } hit)
        {
            if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
                _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = itemId;
            _content.World.TriggerRetailCommonEvent(2030, StageSlice);
            return false;
        }
        LastFieldToolHitEntry = hit.Entry;
        RunEvent(hit.Entry, itemId, Wild3EventVm.EventTriggerFlagKeyItem);
        return true;
    }

    /// <summary>Uses a Duplicator (#26) from Camp Page 0 against an adjacent <c>EventFlags &amp; 0x0004</c> lock/chest.</summary>
    public bool UseCampDuplicator()
    {
        if (_content.World.GetItemCount(Wild3ItemIds.Duplicator) <= 0)
        {
            _campStatus = "No Duplicator in inventory.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        if (FindKeyItemTargetPoint() is null)
        {
            // SCUS_972.03 0x002252A8 & 0x002255A0 -> 0x00225674: Key Item miss writes V[125]=itemId and triggers Common Event 2030.
            if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
                _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = Wild3ItemIds.Duplicator;
            _content.World.TriggerRetailCommonEvent(2030, StageSlice);
            _campStatus = "No sealed lock or chest in front of you.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        if (CampMenuOpen) ToggleCampMenu();
        bool ok = UseFieldKeyItem(Wild3ItemIds.Duplicator);
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        return ok;
    }
    private float _dialogueRevealChars;
    private string[] _dialoguePages = [];
    private int _dialoguePageIndex;
    private string _toolFeedback = "";
    private float _toolFeedbackTimer;
    private MeshInstance3D? _toolEffect3D;
    private ArrayMesh[]? _toolEffectFrames;
    private float _toolEffectBaseScale = 1f;
    private Wild3Tool _toolEffectKind;
    private float _acceleratorTimer;
    private float _galecrestTimer;
    private int _galecrestAirFrames;
    private float _countdownFrameAccum;

    /// <summary>Retail Galecrest (<c>#1</c>) maximum off-ground air-glide steps before fade-out (<c>SCUS_972.03 0x0013C2EC</c>: <c>slti v0, v0, 8</c>).</summary>
    public const int RetailGaleCrestMaxAirFrames = 8;
    /// <summary>Retail Galecrest (<c>#1</c>) glide speed in PS2 units/frame (<c>SCUS_972.03 0x0013BC98</c>: <c>0x41580000 = 13.5f</c>).</summary>
    public const float RetailGaleCrestSpeedPs2 = 13.5f;

    /// <summary>True while Jet's Accelerator field tool speed burst is active.</summary>
    public bool AcceleratorActive => _acceleratorTimer > 0f;
    /// <summary>True while Virginia's Galecrest (<c>#1</c>) wind-glide cloak is active (<c>SCUS_972.03 0x00134260..0x00134470</c>, <c>0x0013C564</c>).</summary>
    public bool GaleCrestActive => _galecrestTimer > 0f;
    /// <summary>Current off-ground air-glide step count during active Galecrest (<c>SCUS_972.03 0x00664666</c>, <c>0..8</c>).</summary>
    public int GaleCrestAirFrames => _galecrestAirFrames;
    private float _fieldHazardInvulnTimer;
    /// <summary>
    /// Retail field hazard / trap knockback state (<c>SCUS_972.03 0x00664590</c>, <c>17808(0x66)</c>):
    /// <c>0</c> = none, <c>1</c> = ground knockback, <c>2</c> = ledge/air knockback (<c>0x00133C20</c>).
    /// Polled by <c>d06:4, d11:6, d12:6, d15:7, d23:19, d25:5, d26:3</c> and suppresses random battles (<c>0x001F8254</c>).
    /// </summary>
    public int FieldKnockbackState { get; private set; }
    /// <summary>True while the retail 16-frame field hazard active/invuln window (<c>SCUS_972.03 0x00664520</c>) is running.</summary>
    public bool FieldHazardActive => _fieldHazardInvulnTimer > 0f;
    /// <summary>Most recent leader HP lost to <see cref="TriggerRetailFieldHazard"/> (<c>SCUS_972.03 0x00230F34</c>).</summary>
    public int LastFieldHazardDamage { get; private set; }

    /// <summary>
    /// Retail field hazard / dungeon trap damage &amp; knockback (<c>SCUS_972.03 0x00230DE0..0x00231038</c>):
    /// deals <paramref name="hpPercent"/>% HP to active party members (min 1 when HP &gt;= 2, non-lethal), starts
    /// the 16-frame hazard invulnerability timer (<c>0x00664520</c>), enters knockback (<c>0x00664590 = 1</c>)
    /// when <paramref name="knockbackDir"/> &gt;= -1, and plays repel SFX <c>0x4009</c>.
    /// </summary>
    public int TriggerRetailFieldHazard(int hpPercent, int knockbackDir = -1, bool forceReapply = false)
    {
        if (_fieldHazardInvulnTimer > 0f && !forceReapply) return 0;
        int leaderDmg = 0;
        if (_fieldHazardInvulnTimer <= 0f && hpPercent > 0)
        {
            leaderDmg = _content.World.ApplyRetailFieldHazardDamage(hpPercent);
            // SCUS_972.03 0x0023111C..0x00231154: first damaging field hazard sets Flag[2019]=1 & fires common event 2014.
            if (Wild3World.FirstFieldHazardSeenFlag < _content.World.ValueCount
                && _content.World[Wild3World.FirstFieldHazardSeenFlag] == 0)
            {
                _content.World[Wild3World.FirstFieldHazardSeenFlag] = 1;
                _content.World.TriggerRetailCommonEvent(Wild3World.FieldHazardCommonEventFlag, StageSlice);
            }
        }
        LastFieldHazardDamage = leaderDmg;
        _fieldHazardInvulnTimer = 16f / 60f;
        if (knockbackDir >= -1)
        {
            FieldKnockbackState = 1;
            LastEncounterSfxId = Wild3World.LombardiaRepelSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3World.LombardiaRepelSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }
        RefreshEcnHud();
        return leaderDmg;
    }

    /// <summary>Clears active field hazard knockback &amp; invulnerability state (<c>SCUS_972.03 0x0012EB84</c>).</summary>
    public void ClearFieldKnockbackState()
    {
        _fieldHazardInvulnTimer = 0f;
        FieldKnockbackState = 0;
    }
    private int _launchedBattleFormation = -1;
    private Scenes.Battle.BattleScene? _activeBattleOverlay;
    public bool BattleOverlayOpen => _activeBattleOverlay is not null && GodotObject.IsInstanceValid(_activeBattleOverlay);
    public Scenes.Battle.BattleScene? ActiveBattleOverlay => BattleOverlayOpen ? _activeBattleOverlay : null;
    /// <summary>True when the most recent battle overlay was immediately aborted by <c>Flag[2022]</c> / <c>V[101]</c> countdown expiry (<c>SCUS_972.03 0x00145A64..0x00145ACC</c>).</summary>
    public bool LastBattleAbortedByCountdownTimeout { get; private set; }
    private Action? _abortActiveBattleOverlay;
    public MoviePlayer? EndingMovie { get; private set; }
    public bool EndingMoviePlaying => EndingMovie is not null && GodotObject.IsInstanceValid(EndingMovie);
    private const int EncounterGaugePerFrame = 10, EncounterGaugeRestart = 90;
    private int _encounterGauge = EncounterGaugeRestart;
    private int _encounterPasses;
    private bool _encounterWarningActive;
    private bool _isDynamicVehicleStage;
    private float _dynamicWalkMinX = -630f, _dynamicWalkMaxX = 630f;
    private bool _hasStaticRoomBounds;
    private float _roomMinX, _roomMaxX, _roomMinZ, _roomMaxZ, _roomMaxY, _roomFloorY, _roomSpawnX, _roomSpawnZ;
    private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _roomFloorTris = new();
    private readonly List<(float X0, float X1, float Y0, float Y1, float Z0, float Z1)> _roomLosBlockers = new();

    /// <summary>The room's walls and corner posts: their object in the field and which way they face out of the room.</summary>
    private readonly List<(int Id, Vector2 Outward)> _roomWalls = new();

    /// <summary>The object numbers the room's wall sections take in the field, one for each draw section.</summary>
    private const int RoomWallObjectBase = 5000;

    /// <summary>
    /// Leaves out the walls on the camera's side of the room, as the longplay does. Gob's Hideout's room 9, seen looking
    /// north, shows no south wall (671 s), and room 8 shows its floor and north wall but not the south wall (637.9 s).
    /// A wall or corner post goes when it faces out of the room within about 67 degrees of the camera's back, so a
    /// camera turned 45 degrees loses both walls on its side.
    /// </summary>
    private void UpdateRoomWalls()
    {
        if (_roomWalls.Count == 0 || _field?.Camera is not { } camera) return;
        Vector3 back = camera.GlobalTransform.Basis.Z;
        var behind = new Vector2(back.X, back.Z);
        if (behind.LengthSquared() < 1e-6f) return;
        behind = behind.Normalized();
        foreach ((int id, Vector2 outward) in _roomWalls)
            if (_field.GetNodeOrNull<Node3D>($"Geometry/Actor{id}") is { } wall)
                wall.Visible = outward.Dot(behind) <= 0.38f;
    }

    /// <summary>How many of the room's wall sections are drawn now.</summary>
    public int RoomWallsShown
    {
        get
        {
            int shown = 0;
            foreach ((int id, _) in _roomWalls)
                if (_field?.GetNodeOrNull<Node3D>($"Geometry/Actor{id}") is { Visible: true }) shown++;
            return shown;
        }
    }

    /// <summary>How many of the room's sections are full-height walls and posts.</summary>
    public int RoomWallCount => _roomWalls.Count;
    private bool _suppressEventWarp;
    private Vector3? _cutsceneMoveGoal;
    private float _cutsceneTargetYaw;
    private Control? _prologuePanel;
    private Label? _prologueLabel;
    public string PrologueSelectLine => _prologueLabel?.Text ?? "";

    /// <summary>True while D50's script runs the selection (stage hook 3): the choice goes back to the script.</summary>
    private bool _prologueSelectByScript;

    /// <summary>Answers the script as the stage module's own code does, by writing one of its registers.</summary>
    private void WriteScriptRegister(int index, int value)
    {
        if (_eventMachine is { } machine && index >= 0 && index < machine.Variables.Count)
            machine.Variables[index] = value;
        else if (index >= 0 && index < _content.World.ScriptRegisters.Count)
            _content.World.ScriptRegisters[index] = value;
    }

    private int ReadScriptRegister(int index) =>
        _eventMachine is { } machine && index >= 0 && index < machine.Variables.Count
            ? machine.Variables[index]
            : index >= 0 && index < _content.World.ScriptRegisters.Count
                ? _content.World.ScriptRegisters[index]
                : 0;

    /// <summary>
    /// Each Drifter's difficulty on the retail Character Selection, read off the retail longplay: Virginia one star,
    /// Jet two, Clive three, Gallows two. The epithets are the executable's own words.
    /// </summary>
    private static readonly int[] PrologueDifficulty = [1, 2, 3, 2];
    private static readonly string[] PrologueEpithets = ["Girl in First Class", "Boy Who Broke In", "A Drifter Guardsman", "A Suspicious Intruder"];

    private string ResolveRetailPrologueTitle(int index) =>
        _content.Executable is { PrologueTitles: { } titles } && index >= 0 && index < titles.Count && titles[index].Length > 0
            ? titles[index]
            : (index >= 0 && index < PrologueEpithets.Length ? PrologueEpithets[index] : "");

    private string RetailMenuHelp(int index, string fallback) =>
        _content.Executable is { MenuHelps: { } helps } && index >= 0 && index < helps.Count && helps[index].Length > 0
            ? helps[index] : fallback;

    private string RetailCampItemHelp(int index, string fallback) =>
        _content.Executable is { CampItemMenuHelps: { } helps } && index >= 0 && index < helps.Count && helps[index].Length > 0
            ? helps[index] : fallback;

    private string RetailPersonalSkillAutoLabel(Wild3PersonalSkillAutoCategory cat)
    {
        int idx = (int)cat;
        return _content.Executable is { PersonalSkillAutoLabels: { } lbl } && idx >= 0 && idx < lbl.Count && lbl[idx].Length > 0
            ? lbl[idx] : cat.ToString();
    }
    public bool PrologueSelectOpen => _prologuePanel is { Visible: true } && !_prologueTaken;

    // the choice is taken but the heading stays over the dark scene through Enter Name, as the longplay shows
    private bool _prologueTaken;

    private void ShowPrologueSelectParts(bool all)
    {
        if (_prologuePanel is null) return;
        foreach (Node child in _prologuePanel.GetChildren())
            if (child is CanvasItem item && child.Name != "Heading") item.Visible = all;
    }
    public int SelectedPrologueIndex { get; private set; }

    private Control? _fieldCounters;
    private Texture2D? _counterDigits, _counterColon;
    private readonly List<TextureRect> _gellaDigits = [], _timeDigits = [];
    private TextureRect? _toolIcon;


    /// <summary>
    /// The field's counters as the longplay shows them at Gob's Hideout (picture coordinates of the 640 by 448 frame):
    /// the word GELLA at (10, 398) with the amount ending at 162, and TIME at (10, 419) with hours, minutes and seconds
    /// from 63, the digits 13 apart and each colon taking 6 more. The words and digits are the disc's (SYS block 1).
    /// </summary>
    private void EnsureFieldCounters()
    {
        if (_fieldCounters is not null && GodotObject.IsInstanceValid(_fieldCounters)) return;
        _fieldCounters = new Control { Name = "FieldCounters", Size = new Vector2(640f, 448f), MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 5 };
        AddChild(_fieldCounters);
        TextureRect Word((int X, int Y, int Width, int Height) rect, Vector2 at)
        {
            var word = new TextureRect
            {
                Texture = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, rect, Wild3SysArchive.CounterWordClut, false),
                Position = at, Size = new Vector2(rect.Width, rect.Height), MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _fieldCounters!.AddChild(word);
            return word;
        }
        Word(Wild3SysArchive.GellaWord, new Vector2(10f, 398f));
        Word(Wild3SysArchive.TimeWord, new Vector2(10f, 419f));
        Word(Wild3SysArchive.ToolsWord, new Vector2(533f, 15f));
        _toolIcon = new TextureRect { Name = "ToolIcon", Position = new Vector2(600f, 8f), Size = new Vector2(32f, 32f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldCounters.AddChild(_toolIcon);
        _counterDigits = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth,
            (Wild3SysArchive.CounterDigitX, Wild3SysArchive.CounterDigitY, Wild3SysArchive.CounterDigitCell * 10, Wild3SysArchive.CounterDigitHeight),
            Wild3SysArchive.CounterWordClut, false);
        _counterColon = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, (210, 81, 5, 14), Wild3SysArchive.CounterWordClut, false);
        _floorCounterLabel = new Label
        {
            Name = "AbyssFloorCounter",
            Position = new Vector2(492f, 416f),
            Size = new Vector2(138f, 22f),
            HorizontalAlignment = HorizontalAlignment.Right,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (_content.CreateBoldFont() is { } floorFont) _floorCounterLabel.AddThemeFontOverride("font", floorFont);
        _floorCounterLabel.AddThemeFontSizeOverride("font_size", 16);
        _floorCounterLabel.AddThemeColorOverride("font_color", Color.Color8(245, 232, 184));
        _floorCounterLabel.AddThemeColorOverride("font_outline_color", ParchmentEdge);
        _floorCounterLabel.AddThemeConstantOverride("outline_size", 3);
        _fieldCounters.AddChild(_floorCounterLabel);
        LayOverPicture(_fieldCounters);
    }

    private Control? _ecnGauge;
    private readonly List<TextureRect> _ecnLevelDigits = [], _ecnCountDigits = [];
    private TextureRect? _ecnSlash;

    /// <summary>
    /// The ECN gauge at the picture's upper left, traced from the longplay at Gob's Hideout (640 by 448 picture
    /// coordinates). A blue C band runs from 268 degrees at the bottom round the left to 36 degrees at the top right,
    /// about the level disc at (59.8, 61.1); inside it a track, rimmed in cyan, runs from 257 to 45 degrees between an
    /// inner circle at (58.1, 65.7) radius 40.5 and an outer one at (59.1, 59.2) radius 52.1, and fills from the
    /// bottom in proportion to ECN, red at the bottom to orange at the top. The orange disc, radius 23, carries the
    /// Migrant level; a blue box below holds ECN and the count out of 10.
    /// </summary>
    private void EnsureEcnGauge()
    {
        if (_ecnGauge is not null && GodotObject.IsInstanceValid(_ecnGauge)) return;
        _ecnGauge = new Control { Name = "EcnGauge", Size = new Vector2(130f, 125f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldCounters!.AddChild(_ecnGauge);
        _fieldCounters.MoveChild(_ecnGauge, 0);
        _ecnGauge.Draw += DrawEcnGauge;
        var ecn = new TextureRect
        {
            Texture = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.EcnWord, Wild3SysArchive.CounterWordClut, false),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = new Vector2(36.5f, 88.5f), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ecn.Size = new Vector2(18.5f, 9f);
        _fieldCounters.AddChild(ecn);
        _ecnSlash = new TextureRect
        {
            Texture = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.Slash, Wild3SysArchive.CounterWordClut, false),
            Size = new Vector2(10f, 16f), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _fieldCounters.AddChild(_ecnSlash);
    }

    private static readonly Vector2 EcnPivot = new(59.8f, 61.1f);

    /// <summary>The point at <paramref name="degrees"/> (counter-clockwise, picture up) from the gauge's pivot on a circle.</summary>
    private static Vector2 EcnRim(Vector3 circle, float degrees)
    {
        var u = new Vector2(MathF.Cos(degrees * MathF.PI / 180f), -MathF.Sin(degrees * MathF.PI / 180f));
        Vector2 f = EcnPivot - new Vector2(circle.X, circle.Y);
        float b = f.Dot(u), c = f.LengthSquared() - circle.Z * circle.Z;
        return EcnPivot + u * (-b + MathF.Sqrt(Math.Max(0f, b * b - c)));
    }

    private static Vector2[] EcnBand(Vector3 inner, Vector3 outer, float from, float to)
    {
        const int steps = 48;
        var points = new Vector2[steps * 2 + 2];
        for (int i = 0; i <= steps; i++)
        {
            float a = from + (to - from) * i / steps;
            points[i] = EcnRim(outer, a);
            points[steps * 2 + 1 - i] = EcnRim(inner, a);
        }
        return points;
    }

    private void DrawEcnGauge()
    {
        if (_ecnGauge is null) return;
        var blue = Color.Color8(4, 16, 135);
        var cyan = Color.Color8(56, 190, 220);
        var bandInner = new Vector3(55.2f, 62.8f, 31.4f);
        var bandOuter = new Vector3(60.2f, 61.1f, 56.0f);
        var trackInner = new Vector3(58.1f, 65.7f, 40.5f);
        var trackOuter = new Vector3(59.1f, 59.2f, 52.1f);
        const float trackFrom = 257f, trackTo = 45f;
        _ecnGauge.DrawColoredPolygon(EcnBand(bandInner, bandOuter, 268f, 36f), blue);
        _ecnGauge.DrawRect(new Rect2(25f, 91f, 91f, 27f), blue);
        Vector2[] track = EcnBand(trackInner, trackOuter, trackFrom, trackTo);
        _ecnGauge.DrawColoredPolygon(track, Colors.Black);
        int ecnLimit = Math.Max(10, _content.World.EncounterGaugeLimit);
        float fill = Math.Clamp(_content.World.EncounterGauge, 0, ecnLimit) / (float)ecnLimit;
        if (fill > 0f)
        {
            Vector2[] filled = EcnBand(trackInner, trackOuter, trackFrom, trackFrom + (trackTo - trackFrom) * fill);
            var colours = new Color[filled.Length];
            int half = filled.Length / 2;
            for (int i = 0; i < filled.Length; i++)
            {
                float t = (i < half ? i : filled.Length - 1 - i) / (float)(half - 1) * fill;
                colours[i] = Color.Color8(200, 32, 10).Lerp(Color.Color8(192, 110, 0), t);
            }
            _ecnGauge.DrawPolygon(filled, colours);
        }
        var rim = new Vector2[track.Length + 1];
        track.CopyTo(rim, 0);
        rim[^1] = track[0];
        _ecnGauge.DrawPolyline(rim, cyan, 1.5f, true);
        _ecnGauge.DrawCircle(EcnPivot, 23f, Color.Color8(150, 58, 0));
    }

    private void SetCounterDigits(List<TextureRect> slots, string text, float x, float y, float width = 13f, float height = 17f, float pitch = 13f)
    {
        int used = 0;
        foreach (char ch in text)
        {
            if (ch == ':')
            {
                x += 2f;
                if (used >= slots.Count) { var colon = new TextureRect { MouseFilter = Control.MouseFilterEnum.Ignore }; _fieldCounters!.AddChild(colon); slots.Add(colon); }
                TextureRect c = slots[used++];
                c.Texture = _counterColon; c.Position = new Vector2(x, y + 2f); c.Size = new Vector2(5f, 14f); c.Visible = true;
                x += 4f;
                continue;
            }
            if (used >= slots.Count) { var digit = new TextureRect { MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale }; _fieldCounters!.AddChild(digit); slots.Add(digit); }
            TextureRect d = slots[used++];
            d.Texture = new AtlasTexture { Atlas = _counterDigits, Region = new Rect2((ch - '0') * Wild3SysArchive.CounterDigitCell, 0, Wild3SysArchive.CounterDigitCell, Wild3SysArchive.CounterDigitHeight) };
            d.Position = new Vector2(x, y); d.Size = new Vector2(width, height); d.Visible = true;
            x += pitch;
        }
        for (int i = used; i < slots.Count; i++) slots[i].Visible = false;
    }

    private string _countersShown = "";
    private Label? _floorCounterLabel;

    /// <summary>Live retail <c>FLOOR:%03d</c> readout (<c>SCUS_972.03 0x002628B8</c>) when visible in The Abyss (<c>d40.bin</c>).</summary>
    public string FieldFloorLabelText => _floorCounterLabel is { Visible: true } ? _floorCounterLabel.Text : "";

    /// <summary>Retail Wild Arms 3 western parchment UI palette (matching Title Load, Dialogue, and Battle windows).</summary>
    private static readonly Color ParchmentBg = Color.Color8(145, 127, 78, 245);
    private static readonly Color ParchmentCardBg = Color.Color8(133, 118, 67, 242);
    private static readonly Color ParchmentCardActiveBg = Color.Color8(168, 148, 92, 248);
    private static readonly Color ParchmentEdge = Color.Color8(46, 27, 0);
    private static readonly Color ParchmentInk = Color.Color8(46, 27, 0);
    private static readonly Color ParchmentGreen = Color.Color8(6, 61, 1);

    /// <summary>True while the field's counters (Gella, time, the ECN gauge) are on screen.</summary>
    public bool FieldCountersShown => _fieldCounters is not null && GodotObject.IsInstanceValid(_fieldCounters) && _fieldCounters.Visible;

    /// <summary>Shows the counters while the player walks a stage, as retail does, and hides them over anything else.</summary>
    private void UpdateFieldCounters(bool show)
    {
        if (!show)
        {
            if (_fieldCounters is not null && GodotObject.IsInstanceValid(_fieldCounters)) _fieldCounters.Visible = false;
            return;
        }
        EnsureFieldCounters();
        _fieldCounters!.Visible = true;
        if (_toolIcon is not null)
        {
            // retail's drawer (0x262780) takes the lead Drifter's active slot and draws nothing for an empty one
            int lead = ActiveDrifterIndex();
            int tool = _content.World.ToolInSlot(lead, _content.World.GetActiveToolSlot(lead));
            _toolIcon.Texture = tool >= 0 ? _content.LoadCommandIcon(tool) : null;
        }
        int gella = Math.Max(0, _content.World.Gella);
        long seconds = (long)_content.World.PlayTimeSeconds;
        string time = $"{Math.Min(999, seconds / 3600):000}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        int ecnLimit = Math.Max(10, _content.World.EncounterGaugeLimit);
        int ecn = Math.Clamp(_content.World.EncounterGauge, 0, ecnLimit), level = Math.Clamp(_content.World.EffectiveMigrantLevel, 0, 99);
        bool isAbyss = string.Equals(StageName, "d40.bin", StringComparison.OrdinalIgnoreCase);
        int stageMod = Stage?.Index ?? _content.World.StageModule;
        // SCUS_972.03 0x00262894..0x002628CC: #29 Tracker (Flag[2035]) displays FLOOR:%03d in standard dungeons (0x25e9a0).
        bool showTrackerFloor = !isAbyss && !InOverworld && _content.World.IsTrackerActive && Wild3World.CanUseTrackerInStage(stageMod) && StageFloorNumber > 0;
        bool showFloorHud = isAbyss || showTrackerFloor;
        int abyssLiveFloor = 21 < _content.World.ScriptRegisters.Count && _content.World.ScriptRegisters[21] > 0
            ? Math.Clamp(_content.World.ScriptRegisters[21], 1, 100)
            : Math.Clamp(_content.World.AbyssFloorsCleared + 1, 1, 100);
        int floorNum = isAbyss ? abyssLiveFloor : StageFloorNumber;
        if (_floorCounterLabel is not null)
        {
            _floorCounterLabel.Visible = showFloorHud && floorNum > 0;
            if (_floorCounterLabel.Visible)
                _floorCounterLabel.Text = $"FLOOR:{floorNum:D3}";
        }
        string key = $"{gella}|{time}|{ecn}|{ecnLimit}|{level}|{showFloorHud}|{floorNum}";
        if (key == _countersShown) return;
        _countersShown = key;
        EnsureEcnGauge();
        _ecnGauge!.QueueRedraw();
        // the level sits in a two-cell field centred on the disc, drawn at the sheet's own 18 by 24
        string lv = level.ToString(CultureInfo.InvariantCulture);
        SetCounterDigits(_ecnLevelDigits, lv, 43.5f + 18f * (2 - lv.Length), 50.5f, 18f, 24f, 18f);
        // the count: 13 by 17 digits from 66.7, the slash after the first number, then the ECN limit (10..50 with Booster Kits)
        string count = ecn.ToString(CultureInfo.InvariantCulture);
        string limitText = ecnLimit.ToString(CultureInfo.InvariantCulture);
        float countEnd = 66.7f + 13f * count.Length;
        SetCounterDigits(_ecnCountDigits, count + limitText, 0f, 96.5f);
        for (int i = 0; i < _ecnCountDigits.Count && i < count.Length + limitText.Length; i++)
            _ecnCountDigits[i].Position = new Vector2(i < count.Length ? 66.7f + 13f * i : countEnd + 9.3f + 13f * (i - count.Length), 96.5f);
        _ecnSlash!.Position = new Vector2(countEnd + 0f, 97f);
        string amount = gella.ToString(CultureInfo.InvariantCulture);
        SetCounterDigits(_gellaDigits, amount, 162f - 13f * amount.Length, 398f);
        SetCounterDigits(_timeDigits, time, 63f, 419f);
    }

    private TextureRect? _choiceMark;

    // The window's "more" arrow: block 2's down-pointing mark, green, at the foot of the window once its page is all
    // shown. The longplay's book (676 s) draws it 22 by 16 from (309, 420) and blinks it, 20 frames on in every 50.
    private TextureRect? _pageArrow;
    private float _pageArrowClock;
    private const int PageArrowCycleFrames = 50, PageArrowOnFrames = 20;

    private void UpdatePageArrow(double delta)
    {
        bool waiting = _dialogueLabel is { VisibleCharacters: -1 } && _dialogueWindow is { Visible: true }
            && (_choiceAnswers == 0 || _dialoguePageIndex < _dialoguePages.Length - 1) && _dialogueAutoAdvanceTimer <= 0f;
        if (!waiting)
        {
            _pageArrowClock = 0f;
            if (_pageArrow is not null) _pageArrow.Visible = false;
            return;
        }
        if ((_pageArrow is null || !GodotObject.IsInstanceValid(_pageArrow)) && _dialoguePanel is not null)
        {
            _pageArrow = new TextureRect
            {
                Name = "PageArrow",
                Texture = _content.LoadSysMark(Wild3SysArchive.ChoiceMark, new Color(94 / 255f, 136 / 255f, 41 / 255f)),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Position = new Vector2(309f, 420f),
                Size = new Vector2(22f, 16f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _dialoguePanel.AddChild(_pageArrow);
        }
        if (_pageArrow is null) return;
        int frame = (int)(_pageArrowClock / Ps2FrameSeconds) % PageArrowCycleFrames;
        _pageArrow.Visible = frame < PageArrowOnFrames;
        _pageArrowClock += (float)delta;
    }

    /// <summary>Whether a message's page is up and all of it shown.</summary>
    public bool DialoguePageShown => _dialoguePanel is { Visible: true } && _dialogueLabel is { VisibleCharacters: -1 };

    /// <summary>Whether the message on screen turns on its own clock, as Baskar's narration does.</summary>
    public bool DialogueTimed => _dialogueAutoAdvanceTimer > 0f;

    /// <summary>Whether the window's "more" arrow is drawn now.</summary>
    public bool PageArrowShown => _pageArrow is { Visible: true } && _dialoguePanel is { Visible: true };

    /// <summary>
    /// The Character Selection hangs the disc's green triangle (SYS block 2) over the chosen Drifter's head, in the
    /// green the longplay shows it: a mark of the picture, drawn at half its width (11 by 21 of the 640 by 448 picture)
    /// whatever the distance, as the longplay shows it.
    /// </summary>
    private void UpdateChoiceMark()
    {
        Node3D? chosen = null;
        bool show = PrologueSelectOpen && _field?.Camera is not null && _prologuePanel is not null
            && _scriptActors.TryGetValue(SelectedPrologueIndex == 0 ? 0 : -100 - SelectedPrologueIndex, out chosen)
            && GodotObject.IsInstanceValid(chosen) && chosen.IsInsideTree();
        if (!show || chosen is null || _prologuePanel is null || _field?.Camera is not { } camera)
        {
            if (_choiceMark is not null && GodotObject.IsInstanceValid(_choiceMark)) _choiceMark.Visible = false;
            return;
        }
        if (_choiceMark is null || !GodotObject.IsInstanceValid(_choiceMark))
        {
            _choiceMark = new TextureRect
            {
                Name = "ChoiceMark",
                Texture = _content.LoadSysMark(Wild3SysArchive.ChoiceMark, new Color(134 / 255f, 182 / 255f, 146 / 255f)),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = new Vector2(Wild3SysArchive.ChoiceMark.Width * 0.5f, Wild3SysArchive.ChoiceMark.Height),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _prologuePanel.AddChild(_choiceMark);
        }
        Vector3 head = chosen.GlobalPosition + new Vector3(0f, 112f, 0f);
        _choiceMark.Visible = !camera.IsPositionBehind(head);
        Vector2 onScreen = camera.UnprojectPosition(head);
        Vector2 local = (onScreen - _prologuePanel.Position) / _prologuePanel.Scale;
        _choiceMark.Position = local - new Vector2(_choiceMark.Size.X * 0.5f, _choiceMark.Size.Y);
    }

    /// <summary>The stage each Drifter's prologue opens in: Virginia D01, Jet D04, Clive D02, Gallows D03.</summary>
    private static readonly string[] PrologueStages = ["d01.bin", "d04.bin", "d02.bin", "d03.bin"];
    private Vector3? _lastPlayerPos;
    private float _encounterWarningTimer;
    private int _encounterCancelPresses;
    private int _campPage;

    private bool _campPanelHiddenForCapture;

    /// <summary>The camp menu's World Map page's selected place.</summary>
    private int _campWorldMapCursor;
    private int _campStatusView; // 0=Character, 1=Sandcraft, 2=Lombardia (SCUS_972.03 0x002E34F8..0x002E3500)
    private int _campCharSubTab; // 0=Parameter, 1=Personal Skill, 2=Arcana, 3=ARM Specs (SCUS_972.03 0x002E3504..0x002E3510)
    private int _campSaveSlot;
    private int _campSystemSubMode; // 0=Main System/Saves, 1=ControllerCustomize (0x002E3624), 2=AdjustScreen (0x002E3664), 3=Interactive System Window (0x002E36BC)
    private int _campSystemSubCursor;
    private int _campSystemMenuCursor;
    private bool _campSystemReturnToMenu;
    private bool _campManualPsOpen;
    private int _campManualPsCursor;
    private bool _campMediumMenuOpen;
    private int _campMediumCursor;
    private int _campMediumEditSlot;
    private bool _campGearMenuOpen;
    private int _campGearCursor;
    private int _campGearMediumId;
    private bool _campBestiaryOpen;
    private bool _campItemMenuOpen;
    private int _campItemMenuCursor;
    private int _campItemMoveSource = -1;

    /// <summary>
    /// The camp Item submenu's active tab: 0 <c>Use</c>, 1 <c>Move</c>, 2 <c>Sort</c>.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x002221D50..0x00222470</c>: the retail's camp Item page draws its own row
    /// of five tabs -- the Sort submenu's entries, from the second camp label table at
    /// <c>0x002E339C</c> -- only in the submenu's state <b>3</b> (<c>li v1,3</c> and
    /// <c>bne a0,v1,0x00222460</c> at <c>0x00222370</c> and <c>0x00222374</c> skip the whole
    /// block), and the longplay's camp Item page (WA3 part 2, t=3711 s) shows the row is not
    /// there: the page carries the camp menu's own Use / Move / Sort row and nothing else.
    /// </remarks>
    private int _campItemTab;
    private bool _campFormationOpen;
    private int _campFormationCursor;
    private bool _campForceToolsOpen;
    private int _campForceToolsCursor;
    private byte[]? _draftControllerBindings;
    private bool _draftControllerCustomize;
    private int _draftScreenOffsetX;
    private int _draftScreenOffsetY;
    private bool _draftScreenCustomize;
    private Vector2 _appliedFieldScreenOffset = Vector2.Zero;
    private int _campBestiaryCursor;

    /// <summary>Selected Memory Card save slot (0..2) on Camp Page 3.</summary>
    public int CampSaveSlot => _campSaveSlot;
    private PanelContainer? _shopPanel;
    private Label? _shopLabel;
    private Wild3Shop? _activeShop;
    private int _selectedShopIndex;
    private int _shopKind;
    public int ShopKind => _shopKind;
    private string _shopStatus = "";

    /// <summary>Active Camp Menu page (0=Status, 1=ARM &amp; Mediums, 2=Garden &amp; Quests, 3=System &amp; Save).</summary>
    public int CampPage => _campPage;
    /// <summary>Active retail Status sub-view on Camp Page 0 (0=Character, 1=Sandcraft, 2=Lombardia).</summary>
    public int CampStatusView => _campStatusView;
    /// <summary>Active retail Character Status sub-tab on Camp Page 0 (0=Parameter, 1=Personal Skill, 2=Arcana, 3=ARM Specs).</summary>
    public int CampCharacterSubTab => _campCharSubTab;
    /// <summary>Rendered Camp Menu text (used by headless contracts).</summary>
    public string CampMenuText => _campLabel?.Text ?? "";

    /// <summary>True when the interactive Town Shop overlay is open.</summary>
    public bool ShopOpen => _shopPanel is { Visible: true };
    public string ShopOverlayText => _shopLabel?.Text ?? "";

    /// <summary>True when a field random encounter warning (!) is active and can be cancelled with ECN.</summary>
    public bool EncounterWarningActive => _encounterWarningActive;
    /// <summary>Remaining seconds on the active <c>[!]</c> encounter warning countdown (<c>SCUS_972.03 0x576E80</c>).</summary>
    public float EncounterWarningTimer => _encounterWarningTimer;
    /// <summary>Interactive Cancel press count during the active <c>[!]</c> warning (<c>SCUS_972.03 0x576E8A</c>: 1=armed 10-frame cancel, 2=double-press immediate battle).</summary>
    public int EncounterCancelPresses => _encounterCancelPresses;
    private ScriptOpcodeScan? _cachedEventOpcodeScan;
    private Wild3EventVm? _eventVm;
    private ScriptMachine? _eventMachine;
    private Wild3Host? _eventHost;
    private Wild3EventImage? _eventImage;
    private float _waitSeconds;
    private int _shownMessageCount;
    private AudioDirector? _audio;
    private PanelContainer? _campPanel;
    private Label? _campTabLabel;
    private Label? _shopTabLabel;
    private Label? _subsystemTabLabel;
    private Label? _campLabel;
    private readonly PanelContainer[] _campCards = new PanelContainer[5];
    private readonly TextureRect[] _campCardPortraits = new TextureRect[5];
    private readonly Label[] _campCardLabels = new Label[5];
    private readonly ProgressBar[] _campCardHpBars = new ProgressBar[5];

    /// <summary>The camp STATUS page's per-member values, one a label: LV, HP, FP, VIT, MTC and NXT.</summary>
    private readonly Label[][] _campCardStatusValues = new Label[5][];

    /// <summary>The camp STATUS page's per-member grid of labels and values.</summary>
    private readonly GridContainer[] _campCardStatusGrid = new GridContainer[5];

    /// <summary>The camp STATUS page's per-member name, beside its LV.</summary>
    private readonly Label[] _campCardStatusName = new Label[5];

    /// <summary>The camp STATUS page's per-member condition, under its numbers.</summary>
    private readonly Label[] _campCardStatusCondition = new Label[5];

    /// <summary>
    /// The retail camp <c>Item</c> page's list, a three-column grid of fifteen rows
    /// (<c>SCUS_972.03 0x00221D50..0x00221F70</c>: the outer loop is the column and the
    /// inner loop the row, <c>slti v0,s0,15</c> at <c>0x00221F2C</c>), each row a 24 by 20
    /// icon (the executable's inline UI icon table at <c>0x0030B690</c> at item id + 64),
    /// the item's name and its count.
    /// </summary>
    private const int CampItemGridColumns = 3;
    private const int CampItemGridRows = 15;
    private const int CampItemGridCapacity = CampItemGridColumns * CampItemGridRows;

    /// <summary>The camp <c>Item</c> page's icon grid, built once and refilled on every refresh.</summary>
    private CampItemGrid? _campItemGrid;

    /// <summary>The camp menu's page tab bar, built once and refreshed on every page change.</summary>
    private CampPageBar? _campPageBar;

    /// <summary>The camp menu's party card strip, hidden on the Item page as the retail does.</summary>
    private GridContainer? _campPortraitStrip;

    /// <summary>The camp menu's button strip, hidden on the Item page as the retail does.</summary>
    private HBoxContainer? _campButtonStrip;

    /// <summary>Lets the capture harness rebuild the camp page bar with a different icon set.</summary>
    public Action? CampPageBarRebuild { get; set; }

    /// <summary>Whether the in-game Camp Menu overlay is currently open.</summary>
    public bool CampMenuOpen => _campPanel?.Visible == true;

    /// <summary>
    /// Hides the camp panel so a capture of something behind it can be taken; the capture
    /// harness sets it and the panel is restored on the next refresh.
    /// </summary>
    public bool CampPanelHiddenForCapture
    {
        get => _campPanelHiddenForCapture;
        set { _campPanelHiddenForCapture = value; if (_campPanel is not null) _campPanel.Visible = !value; }
    }
    private ColorRect? _fadeRect;
    private ColorRect? _screenSaverRect;
    private float _idleSeconds;

    /// <summary>Retail PS2 idle screen-saver threshold in seconds (5 minutes) when <see cref="Wild3World.ScreenSaverOff"/> is false.</summary>
    public const float ScreenSaverIdleSeconds = 300f;

    /// <summary>Whether the retail idle screen-saver dimmer is currently active.</summary>
    public bool ScreenSaverActive => _screenSaverRect is { Visible: true };

    /// <summary>The live 36-opcode event VM running on this stage.</summary>
    public Wild3EventVm? EventVm => _eventVm;

    /// <summary>The host recording and forwarding live event VM requests.</summary>
    public Wild3Host? EventHost => _eventHost;

    /// <summary>The current status of the live event script machine.</summary>
    public ScriptStatus EventStatus => _eventMachine?.Status ?? ScriptStatus.Idle;

    /// <summary>The currently displayed retail dialogue message, or empty when none is open.</summary>
    public string ActiveDialogue => _dialogueLabel?.Visible == true ? _dialogueLabel.Text : "";

    /// <summary>The name on the dialogue window's tab, or empty for an announcement.</summary>
    public string ActiveDialogueSpeaker => _dialoguePanel?.Visible == true ? _activeDialogueSpeaker : "";

    /// <summary>The engine's field the stage runs in.</summary>
    public FieldScene Field => _field;

    /// <summary>The stage the screen shows, when the disc holds it.</summary>
    public Wild3StageModule? Stage { get; private set; }

    /// <summary>The stage's name, as the disc spells it.</summary>
    public string StageName => Stage?.Name ?? "";

    /// <summary>The stage's title, as the disc's executable words it: "001 World Map", "T01 Little Rock".</summary>
    public string StageTitle { get; private set; } = "";

    /// <summary>Retail Filgaia location name resolved via <c>SCUS_972.03 0x0028ACB0</c> (<c>0x002D7158</c>).</summary>
    public string RetailLocationName
    {
        get
        {
            if (_content.Executable is not { FilgaiaLocations.Count: > 0 } exe) return StageTitle;
            int locId = _content.World.ResolveRetailLocationId(Stage?.Index ?? _content.World.StageModule);
            return locId >= 0 && locId < exe.FilgaiaLocations.Count ? exe.FilgaiaLocations[locId] : StageTitle;
        }
    }

    /// <summary>
    /// The tag the disc's map uses for this stage: "001" for the world map, "213" for the thirteenth event scene.
    /// </summary>
    public string StageTag { get; private set; } = "";

    /// <summary>The map slice the stage stands in, or -1 when the retail's own code does not say.</summary>
    public int StageSlice { get; private set; } = -1;

    /// <summary>Retail <c>STG/STGMAP.BIN</c> block 1 (<c>0x00663F50..0x00663F8E</c>) environment header for the active slice.</summary>
    public Wild3StageEnvironment CurrentStageEnvironment { get; private set; } = Wild3StageEnvironment.Default;

    /// <summary>Retail dungeon room floor number (<c>FLOOR:%03d</c>, block 1 <c>hw[31]</c>) for the active slice.</summary>
    public int StageFloorNumber => CurrentStageEnvironment.FloorNumber;

    /// <summary>Whether PS2 GS distance fog (<c>0x004E7AD0</c>) is currently active on this stage.</summary>
    public bool StageFogEnabled { get; private set; }

    /// <summary>Current PS2 GS <c>FOGCOL</c> RGB (<c>0x004E7AE0..0x004E7AE8</c>) applied to this stage.</summary>
    public Color StageFogColor { get; private set; } = Colors.Black;

    /// <summary>Current PS2 GS fog distance divisor (<c>0x004E7AD4</c>) applied to this stage.</summary>
    public int StageFogDivisor { get; private set; }
    /// <summary>Current stage Block 1 whole-screen tint (<c>SCUS_972.03 0x0016499C -> 0x006690D0..0x006690D8</c>).</summary>
    public Color ActiveStageScreenTint { get; private set; } = new(0f, 0f, 0f, 0f);

    private void ApplyStageBlock1ScreenTint(Wild3StageEnvironment env)
    {
        bool active = env.ScreenTintR != 0 || env.ScreenTintG != 0 || env.ScreenTintB != 0;
        if (!active)
        {
            ActiveStageScreenTint = new Color(0f, 0f, 0f, 0f);
            if (_screenOverlayRect is not null && !ScriptCutsceneActive) _screenOverlayRect.Visible = false;
            return;
        }
        float r = Math.Clamp(env.ScreenTintR / 255f, 0f, 1f);
        float g = Math.Clamp(env.ScreenTintG / 255f, 0f, 1f);
        float b = Math.Clamp(env.ScreenTintB / 255f, 0f, 1f);
        float a = Math.Clamp(MathF.Max(r, MathF.Max(g, b)) * 0.35f, 0.08f, 0.38f);
        ActiveStageScreenTint = new Color(r, g, b, a);
        EnsureCutsceneOverlays();
        if (_screenOverlayRect is not null)
        {
            _screenOverlayRect.Color = ActiveStageScreenTint;
            _screenOverlayRect.Visible = true;
            KeepCutsceneOverlaysBelowMenus();
        }
    }

    /// <summary>Most recent retail <c>0x002F2520</c> surface footstep <c>SShd</c> SFX ID played while walking/sprinting on foot.</summary>
    public int LastFootstepSfxId { get; private set; }
    private float _footstepTimer;
    private int _footstepParity;

    /// <summary>
    /// Resolves the active retail <c>SCUS_972.03 0x002F2520</c> footstep surface kind (<c>0..7</c>) matching
    /// <c>0x00138BD0..0x00138C28</c>: per-triangle <c>"215"</c> surface override <c>SurfaceOverride - 1</c> when
    /// standing on an overridden floor triangle (e.g. wooden boardwalks/stone steps), otherwise Block 1 <c>hw[30]</c>
    /// (or surface <c>1</c> sand on Filgaia Overworld).
    /// </summary>
    public int ResolveActiveFootstepSurfaceKind()
    {
        if (InOverworld) return 1;
        int stageDefault = CurrentStageEnvironment.SurfaceKind;
        if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? pNode))
        {
            Wild3StageSurfaceSample sample = ActiveSliceCollisionCells.Count > 0
                ? Wild3StageField.SampleCollisionCells(ActiveSliceCollisionCells, pNode.Position.X, pNode.Position.Z, pNode.Position.Y)
                : (StageField?.SampleCollisionSurface(pNode.Position.X, pNode.Position.Z, pNode.Position.Y) ?? Wild3StageSurfaceSample.Miss);
            return sample.ResolveFootstepSurfaceKind(stageDefault);
        }
        return stageDefault;
    }

    /// <summary>
    /// Plays the active stage's retail <c>SCUS_972.03 0x002F2520</c> surface footstep <c>SShd</c> SFX (indexed by
    /// per-triangle <c>"215"</c> override or <c>STG/STGMAP.BIN</c> block 1 <c>hw[30]</c>) through <c>AudioDirector</c>.
    /// </summary>
    public int TriggerFieldFootstep(bool sprinting)
    {
        if (_content.Executable is not { SurfaceFootsteps.Count: > 0 } exe) return 0;
        int surface = ResolveActiveFootstepSurfaceKind();
        int sfxId = exe.ResolveSurfaceFootstepSfx(surface, sprinting, _footstepParity++);
        if (sfxId > 0)
        {
            LastFootstepSfxId = sfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(sfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }
        return sfxId;
    }

    /// <summary>The cells of the stage's own area, as the disc's map holds them.</summary>
    public int AreaCells { get; private set; }

    /// <summary>The stage's own mesh: the field the stage stands in, as the disc packs it.</summary>
    public Wild3PackedBlock? FieldMesh { get; private set; }

    /// <summary>The meshes of the stage's own area, as the disc's map packs them.</summary>
    public IReadOnlyList<Wild3PackedBlock> AreaMeshes { get; private set; } = [];

    /// <summary>
    /// The pieces of the stage's own area, read as the disc writes them: the stage's props, each written the way the
    /// disc writes ground, and the ground the stage stands in at the disc's own full detail.
    /// </summary>
    public IReadOnlyList<Wild3StageMesh> AreaProps { get; private set; } = [];

    /// <summary>World-space placements computed for <see cref="AreaProps"/> from the map slice's objects and cells.</summary>
    public IReadOnlyList<Wild3StagePropPlacement> AreaPropPlacements { get; private set; } = [];

    /// <summary>Count of retail opcode <c>0x0E</c> stage-module hooks dispatched during this stage's lifetime.</summary>
    public int DispatchedStageHooks { get; private set; }

    /// <summary>The stage's own field: the ground the disc gives the stage and the places the disc names in it.</summary>
    public Wild3StageField? StageField { get; private set; }
    /// <summary>Active slice's own <c>"215"</c> collision walkmesh cells decoded from <c>STG/STGMAP.BIN</c>.</summary>
    public IReadOnlyList<Wild3StageCell> ActiveSliceCollisionCells { get; private set; } = [];

    /// <summary>
    /// The picture of the player character the disc holds for the stage: the stage's own picture
    /// whose colours are not of one hue, which is how the disc draws a character.
    /// </summary>
    public Wild3PictureSheet? PlayerPicture { get; private set; }

    /// <summary>The picture of the player character as the stage draws it.</summary>
    public Texture2D? PlayerDrawing => _portrait.Texture;

    /// <summary>The stages the disc holds, by the name of the module that holds each of them.</summary>
    public IReadOnlyList<string> StageNames { get; private set; } = [];

    /// <summary>What the screen says when the stage cannot be shown.</summary>
    public string Notice => _notice.Text;

    public override void _Ready()
    {
        _content = GetNode<RetailContent>("/root/RetailContent");
        _audio = GetNodeOrNull<AudioDirector>("/root/AudioDirector");

        _name = new Label { HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1, OffsetTop = 16 };
        AddChild(_name);
        _notice = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorRight = 1,
            OffsetTop = 48,
            OffsetBottom = 152,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        AddChild(_notice);
        _program = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorRight = 1,
            OffsetTop = 160,
            OffsetBottom = 264,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _notice.Visible = false;
        _program.Visible = false;
        AddChild(_program);

        // The picture of the player character, as the disc holds it, in the corner of the stage.
        _portrait = new TextureRect
        {
            Visible = false,
            AnchorTop = 1,
            AnchorBottom = 1,
            OffsetLeft = 16,
            OffsetTop = -208,
            OffsetRight = 208,
            OffsetBottom = -16,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        AddChild(_portrait);

        // The disc's map: the slices the retail executable names, read from the installation.
        try
        {
            if (_content.Executable is { } executable)
                _map = new Wild3Map(
                    Path.Combine(_content.GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File),
                    executable);
        }
        catch (IOException)
        {
            _map = null;
        }

        // The engine's field: the stage's document goes into it and the stage runs in it.
        _field = new FieldScene { Name = "Field" };
        AddChild(_field);
        BuildDialogueBox();

        if (_content.Interpreter is { } interp
            && _content.World.StageModule >= 0
            && _content.World.StageModule < interp.Stages.Count)
        {
            int? savedSlice = _content.World.MapSlice >= 0 ? _content.World.MapSlice : null;
            string initialStage = interp.Stages[_content.World.StageModule].Name;
            _scriptCutsceneMode = (string.Equals(initialStage, "d50.bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(initialStage, "d05.bin", StringComparison.OrdinalIgnoreCase))
                && _content.World.ValueCount > 500 && _content.World[500] == 0;
            Load(initialStage, savedSlice);
        }
        else
        {
            Load(NewGameStageName());
        }
    }

    /// <summary>
    /// The name of the stage a new game begins in, as the retail's own code names it: the stage module the retail's
    /// "start a new game" screen changes to, read out of the disc's own executable.
    /// </summary>
    private string NewGameStageName()
    {
        if (_content.Executable is not { } executable) return AttractStage;
        if (_content.Interpreter is not { } interpreter) return AttractStage;
        Wild3StageSlot stage = executable.NewGameStage;
        if (stage.Module < 0 || stage.Module >= interpreter.Stages.Count) return AttractStage;
        return interpreter.Stages[stage.Module].Name;
    }

    /// <summary>Loads the named stage from the installation and shows it.</summary>
    public void Load(string stage, int? overrideSlice = null, bool preserveLiveEvent = false)
    {
        if (_prologueTaken && _prologuePanel is not null) _prologuePanel.Visible = false;
        _prologueTaken = false;
        _acceleratorTimer = 0f;
        _galecrestTimer = 0f;
        _galecrestAirFrames = 0;
        // a stage starts with the field's display on; a script going on in the new room keeps what it set
        if (!preserveLiveEvent) _scriptHidesFieldDisplay = false;
        ClearSliceCutsceneState();
        _notice.Text = "";
        _program.Text = "";
        if (_scriptCutsceneMode)
        {
            _stageFadeAlpha = 0f;
            if (!preserveLiveEvent && _fadeRect is not null) _fadeRect.Color = new Color(0f, 0f, 0f, 1f);
        }
        else
        {
            _stageFadeAlpha = 0.75f;
            if (_fadeRect is not null) _fadeRect.Color = new Color(0f, 0f, 0f, _stageFadeAlpha);
        }
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_campPanel is not null) _campPanel.Visible = false;
        if (_shopPanel is not null) _shopPanel.Visible = false;
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        _pendingEventQueue.Clear();
        _encounterWarningActive = false;
        _encounterFormation = -1;
        _encounterWarningTimer = 0f;
        _encounterCancelBannerTimer = 0f;
        _toolFeedback = "";
        _toolFeedbackTimer = 0f;
        _fieldHazardInvulnTimer = 0f;
        FieldKnockbackState = 0;
        RefreshEcnHud();
        _lastPlayerPos = null;
        InOverworld = overrideSlice == 0;
        if (!InOverworld) OverworldMapMode = 0;
        VisibleOverworldLandmarks = 0;
        if (_overworldLandmarksRoot is not null && GodotObject.IsInstanceValid(_overworldLandmarksRoot))
        {
            _overworldLandmarksRoot.QueueFree();
            _overworldLandmarksRoot = null;
        }
        _overworldTerrainNode = null;
        _overworldBaseYInitialized = false;
        _overworldStreamTileX = int.MinValue;
        _overworldStreamTileZ = int.MinValue;
        StageTitle = "";
        StageTag = "";
        StageSlice = -1;
        CurrentStageEnvironment = Wild3StageEnvironment.Default;
        StageFogEnabled = false;
        StageFogColor = Colors.Black;
        StageFogDivisor = 0;
        _footstepParity = 0;
        AreaCells = 0;
        FieldMesh = null;
        AreaMeshes = [];
        AreaProps = [];
        AreaPropPlacements = [];
        StageField = null;
        ActiveSliceCollisionCells = [];
        if (_content.Interpreter is not { } interpreter)
        {
            _notice.Text = _content.Failure;
            return;
        }
        try
        {
            Stage = interpreter.Stage(stage);
        }
        catch (KeyNotFoundException missing)
        {
            Stage = null;
            _notice.Text = missing.Message;
            return;
        }
        StageNames = interpreter.Stages.Select(module => module.Name).ToArray();

        // The stage's title: the disc's own executable words it, and the disc's own spelling reaches the screen.
        if (_content.StageTitles is { } titles)
        {
            string id = Wild3StageTitle.IdOf(Stage.Name);
            if (titles.TryGet(id, out string title)) StageTitle = $"{id} {title}";
        }
        _name.Text = StageTitle.Length > 0 ? StageTitle : Stage.Name;
        if (_choicePanel is not null) _choicePanel.Visible = false;
        if (_answerOutline is not null) _answerOutline.Visible = false;
        _choiceAnswers = 0;
        switch (Stage.Name.ToLowerInvariant())
        {
            case "d01.bin": _content.World.ActiveLeaderIndex = 0; break;
            case "d02.bin": _content.World.ActiveLeaderIndex = 2; break;
            case "d03.bin": _content.World.ActiveLeaderIndex = 3; break;
            case "d04.bin": _content.World.ActiveLeaderIndex = 1; break;
            case "d05.bin": _content.World.ActiveLeaderIndex = 0; break;
            case "d50.bin": _content.World.ActiveLeaderIndex = 0; break;
            default:
                if (_chapterCard is not null) _chapterCard.Visible = false;
                _chapterCardTimer = 0f;
                break;
        }

        // The stage's tag in the disc's map: the map's blocks begin with it.
        try
        {
            StageTag = Wild3StageTitle.TagOf(Stage.Name);
        }
        catch (InvalidDataException)
        {
            StageTag = "";
        }

        // The stage's map slice: the retail's own code states the stage it changes to and the slice it stands in.
        _slots ??= new Wild3StageSlots(StageChanges(interpreter));
        StageSlice = overrideSlice ?? _slots.SliceOf(Stage.Index);
        _firstOwnWarp = null;
        if (StageSlice < 0 && _map is not null)
            StageSlice = ResolveFirstOwnMapSlice(interpreter.EventData.ImageAt(Stage.Index), Stage.Index, _map.Slices.Count);

        _content.World.StageModule = Stage.Index;
        if (StageSlice >= 0) _content.World.MapSlice = StageSlice;

        _eventPoints = _map is { } pointMap && StageSlice >= 0 && StageSlice < pointMap.Slices.Count
            ? [.. pointMap.EventPoints(pointMap.Slices[StageSlice])] : [];
        _contactEntry = -1;
        _collectedFieldGemEntries.Clear();
        ClearCarriedCrateState();
        _hasSafeFieldPosition = false;
        LastFieldFallKind = 0;
        LastFieldFallSfxId = 0;
        LastFieldFallRespawnCount = 0;

        // The stage's own area: the cells and the numbers the disc's map holds for it.
        Wild3MapSlice? area = null;
        if (_map is { } map && StageSlice >= 0 && StageSlice < map.Slices.Count)
        {
            area = map.Slices[StageSlice];
            CurrentStageEnvironment = map.StageEnvironment(area);
            AreaCells = map.Cells(area).Count;
            AreaMeshes = map.Meshes(area);
            AreaProps = map.Props(area);
            AreaPropPlacements = map.PropPlacements(area);
        }

        // The stage's own region: the disc's own region of the stage, which holds the stage's own mesh — the field
        // the stage stands in — and the stage's own script. The field itself is the region's own numbers and cells.
        Wild3StageField? stageField = null;
        if (_content.Executable is { } retail && Stage.Kind < retail.StageRegions.Count)
        {
            var region = new Wild3StageRegion(
                Path.Combine(_content.GlobalRoot, RetailInstallation.DiscFolder, Wild3StageRegion.File),
                retail,
                (int)Stage.Kind);
            FieldMesh = region.Mesh;
            stageField = new Wild3StageField(region);
        }
        StageField = stageField;
        ActiveSliceCollisionCells = !InOverworld && _map is { } colMap && StageSlice >= 0
            ? colMap.ReadSliceCollisionCells(StageSlice)
            : [];

        // The stage's own pictures: the disc holds the picture of the player character among
        // them, and the stage shows it as the player's own picture.
        if (_map is { } discMap && StageSlice >= 0 && StageSlice < discMap.Slices.Count)
        {
            var stagePictures = new Wild3StagePictures(discMap, discMap.Slices[StageSlice]);
            PlayerPicture = stagePictures.PlayerPicture;
        }
        else
        {
            PlayerPicture = null;
        }
        ShowPlayerPicture(PlayerPicture);

        // The stage's document: the engine's field takes the stage's models, its walk surface and its objects.
        // The disc writes the stage's own ground as corners and triangles in the stage's own mesh, and the engine is
        // given that ground: the corners walk on, the triangles join them, and the model draws them.
        var walkmeshes = new Godot.Collections.Array();
        var models = new Godot.Collections.Array();
        var objects = new Godot.Collections.Array();
        var fieldTextures = new Godot.Collections.Dictionary();
        var decodedStageTextures = new Dictionary<int, Wild3StageTexture>();
        string groundTexKey = "";
        if (_map is not null && StageSlice >= 0)
        {
            foreach (Wild3StageTexture st in _map.DecodeStageTexturesByIndex(StageSlice))
            {
                decodedStageTextures[st.Index] = st;
                var img = Image.CreateFromData(st.Width, st.Height, false, Image.Format.Rgba8, st.RgbaPixels);
                fieldTextures[$"stage_tex_{st.Index}"] = ImageTexture.CreateFromImage(img);
            }
            AttachStagePaletteAnimations(StageSlice, fieldTextures);
            IReadOnlyList<Wild3StageTexture> ranked = _map.DecodeStageTextures(StageSlice, 1);
            if (ranked.Count > 0 && fieldTextures.ContainsKey($"stage_tex_{ranked[0].Index}"))
                groundTexKey = $"stage_tex_{ranked[0].Index}";
            else
                foreach (Variant k in fieldTextures.Keys) { groundTexKey = k.AsString(); break; }
        }
        if (stageField is { } ground && ground.Mesh is { } mesh && mesh.TriangleCount > 0)
        {
            // The walk surface names the ground's corners and the triangles that join them.
            // Filter out degenerate and non-manifold (>2 triangles per quantized edge) decorative mesh triangles
            // before handing to wol-engine's FieldScene NavigationMesh so NavigationServer3D builds cleanly with 0 edge errors.
            var corners = new Godot.Collections.Array();
            var cornerKeys = new (int X, int Y, int Z)[mesh.Corners.Count];
            var cornerPos = new Vector3[mesh.Corners.Count];
            for (int ci = 0; ci < mesh.Corners.Count; ci++)
            {
                Wild3StageMesh.Corner corner = mesh.Corners[ci];
                var v = new Vector3(corner.Place.X, corner.Place.Y, -corner.Place.Z);
                cornerPos[ci] = v;
                cornerKeys[ci] = ((int)MathF.Round(v.X * 4f), (int)MathF.Round(v.Y * 4f), (int)MathF.Round(v.Z * 4f));
                corners.Add(new Godot.Collections.Array { v.X, v.Y, v.Z });
            }
            var edgeCounts = new Dictionary<((int, int, int), (int, int, int)), int>();
            static ((int, int, int), (int, int, int)) CanonicalEdge((int, int, int) a, (int, int, int) b) =>
                a.CompareTo(b) <= 0 ? (a, b) : (b, a);
            var triangles = new Godot.Collections.Array();
            for (int triangle = 0; triangle < mesh.TriangleCount; triangle++)
            {
                int i0 = mesh.Triangles[triangle * 3];
                int i1 = mesh.Triangles[triangle * 3 + 2];
                int i2 = mesh.Triangles[triangle * 3 + 1];
                var k0 = cornerKeys[i0];
                var k1 = cornerKeys[i1];
                var k2 = cornerKeys[i2];
                if (k0 == k1 || k1 == k2 || k2 == k0) continue;
                if ((cornerPos[i1] - cornerPos[i0]).Cross(cornerPos[i2] - cornerPos[i0]).LengthSquared() < 1e-2f) continue;
                var e0 = CanonicalEdge(k0, k1);
                var e1 = CanonicalEdge(k1, k2);
                var e2 = CanonicalEdge(k2, k0);
                edgeCounts.TryGetValue(e0, out int c0);
                edgeCounts.TryGetValue(e1, out int c1);
                edgeCounts.TryGetValue(e2, out int c2);
                if (c0 >= 2 || c1 >= 2 || c2 >= 2) continue;
                edgeCounts[e0] = c0 + 1;
                edgeCounts[e1] = c1 + 1;
                edgeCounts[e2] = c2 + 1;
                triangles.Add(new Godot.Collections.Dictionary
                {
                    ["vertices"] = new Godot.Collections.Array
                    {
                        // negating Z turns each triangle over: its corners are named the other way round
                        i0,
                        i1,
                        i2,
                    },
                });
            }
            // Walkmesh layer 0 starts with stageField.Mesh; for dynamic vehicle/train stages we also append the train roof deck below.

            // Real 3D stage geometry from STG/STGMAP.BIN with exact blk[0] global texture bindings, real PS2 UVs, and Y-up orientation.
            IReadOnlyList<Wild3StageModel> stageModels = (!InOverworld && _map is not null && area is not null) ? _map.StageModels(area) : [];
            bool hasStaticRoom = false;
            foreach (Wild3StageModel sm in stageModels)
            {
                if (!sm.IsStaticRoom) continue;
                int tris = 0;
                foreach (Wild3StageModelPart part in sm.Parts) tris += part.Mesh.TriangleCount;
                if (tris >= 40) { hasStaticRoom = true; break; }
            }

            _isDynamicVehicleStage = false;
            _hasStaticRoomBounds = false;
            _roomMinX = float.MaxValue; _roomMaxX = float.MinValue;
            _roomMinZ = float.MaxValue; _roomMaxZ = float.MinValue;
            _roomMaxY = 0f;
            _roomFloorY = 0f;
            _roomFloorTris.Clear();
            _roomLosBlockers.Clear();
            _roomWalls.Clear();
            int placedDynamicCars = 0;
            bool placedLocomotive = false;
            bool placedTerrain = false;
            float carRoofY = 297.5f;
            float nextFrontX = 560f;
            float nextBackX = -560f;
            int primaryStaticRoomIdx = -1;
            int primaryStaticRoomTris = 0;
            for (int psi = 0; psi < stageModels.Count; psi++)
            {
                if (!stageModels[psi].IsStaticRoom) continue;
                int pTris = 0;
                foreach (Wild3StageModelPart pp in stageModels[psi].Parts)
                    if (!pp.IsAdditive) pTris += pp.Mesh.TriangleCount;
                if (pTris > primaryStaticRoomTris) { primaryStaticRoomTris = pTris; primaryStaticRoomIdx = psi; }
            }
            for (int smIdx = 0; smIdx < stageModels.Count; smIdx++)
            {
                Wild3StageModel sm = stageModels[smIdx];
                if (sm.Parts.Count == 0) continue;

                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                int totalTris = 0;
                foreach (Wild3StageModelPart part in sm.Parts)
                {
                    if (part.IsAdditive) continue;
                    totalTris += part.Mesh.TriangleCount;
                    foreach (Wild3StageMesh.Corner c in part.Mesh.Corners)
                    {
                        float yUp = -c.Place.Y;
                        if (c.Place.X < minX) minX = c.Place.X;
                        if (c.Place.X > maxX) maxX = c.Place.X;
                        if (yUp < minY) minY = yUp;
                        if (yUp > maxY) maxY = yUp;
                        if ((-c.Place.Z) < minZ) minZ = (-c.Place.Z);
                        if ((-c.Place.Z) > maxZ) maxZ = (-c.Place.Z);
                    }
                }
                if (totalTris <= 0) continue;

                float posX = 0f, posY = 0f, posZ = 0f;
                bool flipYaw180 = false;
                if (sm.IsStaticRoom)
                {
                    if (!hasStaticRoom || totalTris < 40) continue;
                    // Track the primary static room floor bounds (largest static room model) so player & camera stay cleanly inside the room!
                    if (!_hasStaticRoomBounds && (smIdx == primaryStaticRoomIdx || primaryStaticRoomIdx < 0))
                    {
                        _hasStaticRoomBounds = true;
                        _roomMinX = minX; _roomMaxX = maxX;
                        _roomMinZ = minZ; _roomMaxZ = maxZ;
                        _roomMaxY = maxY;
                        float cx = (minX + maxX) * 0.5f;
                        float cz = (minZ + maxZ) * 0.45f;
                        var candidates = new List<(float X, float Y, float Z, float Score)>();
                        var blockers = _roomLosBlockers;
                        bool isTallCavern = !StageName.StartsWith("t", StringComparison.OrdinalIgnoreCase) && (maxY - minY) > 280f;
                        // Include ALL static room models (both blk[8] room shell and blk[13] furniture/tables/counters) as camera LOS blockers.
                        foreach (Wild3StageModel otherSm in stageModels)
                        {
                            if (!otherSm.IsStaticRoom) continue;
                            bool isPrimary = ReferenceEquals(otherSm, sm);
                            foreach (Wild3StageModelPart fp in otherSm.Parts)
                            {
                                if (fp.IsAdditive) continue;
                                Wild3StageMesh fm = fp.Mesh;
                                for (int ft = 0; ft < fm.TriangleCount; ft++)
                                {
                                    Wild3StageMesh.Corner fc0 = fm.Corners[fm.Triangles[ft * 3]];
                                    Wild3StageMesh.Corner fc1 = fm.Corners[fm.Triangles[ft * 3 + 1]];
                                    Wild3StageMesh.Corner fc2 = fm.Corners[fm.Triangles[ft * 3 + 2]];
                                    Vector3 fv0 = new(fc0.Place.X, -fc0.Place.Y, (-fc0.Place.Z));
                                    Vector3 fv1 = new(fc1.Place.X, -fc1.Place.Y, (-fc1.Place.Z));
                                    Vector3 fv2 = new(fc2.Place.X, -fc2.Place.Y, (-fc2.Place.Z));
                                    float bx0 = MathF.Min(fv0.X, MathF.Min(fv1.X, fv2.X)), bx1 = MathF.Max(fv0.X, MathF.Max(fv1.X, fv2.X));
                                    float by0 = MathF.Min(fv0.Y, MathF.Min(fv1.Y, fv2.Y)), by1 = MathF.Max(fv0.Y, MathF.Max(fv1.Y, fv2.Y));
                                    float bz0 = MathF.Min(fv0.Z, MathF.Min(fv1.Z, fv2.Z)), bz1 = MathF.Max(fv0.Z, MathF.Max(fv1.Z, fv2.Z));
                                    Vector3 fn = (fv1 - fv0).Cross(fv2 - fv0);
                                    float flen = fn.Length();
                                    if (flen >= 40f)
                                        blockers.Add((bx0, bx1, by0, by1, bz0, bz1));
                                    if (flen >= 10f && MathF.Abs(fn.Y) / flen >= 0.55f)
                                    {
                                        float fAvgY = (fv0.Y + fv1.Y + fv2.Y) / 3f;
                                        if ((maxY - minY) <= 100f || fAvgY <= minY + (maxY - minY) * 0.72f)
                                            _roomFloorTris.Add((fv0, fv1, fv2));
                                    }
                                    if (flen < 120f || MathF.Abs(fn.Y) / flen < 0.85f) continue;
                                    float avgY = (fv0.Y + fv1.Y + fv2.Y) / 3f;
                                    if ((maxY - minY) > 100f && avgY > minY + (maxY - minY) * 0.65f) continue; // ignore ceiling triangles
                                    float tx = (fv0.X + fv1.X + fv2.X) / 3f;
                                    float tz = (fv0.Z + fv1.Z + fv2.Z) / 3f;
                                    // In tall multi-tier dungeons, prefer main elevated walkways; in towns/indoors, prefer the ground floor (not bar counters/tables).
                                    float elevBias = isTallCavern ? (-avgY * 40f) : (MathF.Abs(avgY) * 240f);
                                    float avgCol = (fc0.Colour.X + fc0.Colour.Y + fc0.Colour.Z + fc1.Colour.X + fc1.Colour.Y + fc1.Colour.Z + fc2.Colour.X + fc2.Colour.Y + fc2.Colour.Z) / 9f;
                                    bool darkTexel = false;
                                    if (decodedStageTextures.TryGetValue(fp.TextureIndex, out Wild3StageTexture dtex) && dtex.Width > 0 && dtex.Height > 0)
                                    {
                                        float u = (fc0.Texture.X + fc1.Texture.X + fc2.Texture.X) / 3f;
                                        float v = (fc0.Texture.Y + fc1.Texture.Y + fc2.Texture.Y) / 3f;
                                        int px = ((int)(u * dtex.Width) % dtex.Width + dtex.Width) % dtex.Width;
                                        int py = ((int)(v * dtex.Height) % dtex.Height + dtex.Height) % dtex.Height;
                                        int pi = (py * dtex.Width + px) * 4;
                                        if (pi + 2 < dtex.RgbaPixels.Length)
                                            darkTexel = (dtex.RgbaPixels[pi] + dtex.RgbaPixels[pi + 1] + dtex.RgbaPixels[pi + 2]) < 36;
                                    }
                                    float darkBias = (avgCol < 24f || darkTexel) ? 400000f : 0f;
                                    float secondaryBias = isPrimary ? 0f : 15000f;
                                    float dSq = (tx - cx) * (tx - cx) + (tz - cz) * (tz - cz) + elevBias + darkBias + secondaryBias;
                                    candidates.Add((tx, avgY, tz, dSq));
                                }
                            }
                        }
                        candidates.Sort((a, b) => a.Score.CompareTo(b.Score));
                        float bestFloorX = cx, bestFloorY = minY, bestFloorZ = cz;
                        if (candidates.Count > 0)
                        {
                            bestFloorX = candidates[0].X; bestFloorY = candidates[0].Y; bestFloorZ = candidates[0].Z;
                            int checkLimit = Math.Min(candidates.Count, 1200);
                            for (int ci = 0; ci < checkLimit; ci++)
                            {
                                var cand = candidates[ci];
                                bool occluded = false;
                                float rayX0 = cand.X - 14f, rayX1 = cand.X + 14f;
                                float rayY0 = cand.Y + 14f, rayY1 = cand.Y + 64f;
                                float rayZ0 = cand.Z + 10f, rayZ1 = cand.Z + 86f;
                                float bodyX0 = cand.X - 8f, bodyX1 = cand.X + 8f;
                                float bodyY0 = cand.Y + 4f, bodyY1 = cand.Y + 32f;
                                float bodyZ0 = cand.Z - 6f, bodyZ1 = cand.Z + 10f;
                                for (int bi = 0; bi < blockers.Count; bi++)
                                {
                                    var b = blockers[bi];
                                    if ((b.X1 >= rayX0 && b.X0 <= rayX1 && b.Y1 >= rayY0 && b.Y0 <= rayY1 && b.Z1 >= rayZ0 && b.Z0 <= rayZ1)
                                        || (b.X1 >= bodyX0 && b.X0 <= bodyX1 && b.Y1 >= bodyY0 && b.Y0 <= bodyY1 && b.Z1 >= bodyZ0 && b.Z0 <= bodyZ1))
                                    {
                                        occluded = true;
                                        break;
                                    }
                                }
                                if (!occluded
                                    && TrySampleRoomFloorY(cand.X - 12f, cand.Z, cand.Y, out float cly) && MathF.Abs(cly - cand.Y) <= 4f
                                    && TrySampleRoomFloorY(cand.X + 12f, cand.Z, cand.Y, out float cry) && MathF.Abs(cry - cand.Y) <= 4f
                                    && TrySampleRoomFloorY(cand.X, cand.Z - 12f, cand.Y, out float cby) && MathF.Abs(cby - cand.Y) <= 4f
                                    && TrySampleRoomFloorY(cand.X, cand.Z + 12f, cand.Y, out float cfy) && MathF.Abs(cfy - cand.Y) <= 4f)
                                {
                                    bestFloorX = cand.X; bestFloorY = cand.Y; bestFloorZ = cand.Z;
                                    break;
                                }
                            }
                        }
                        float topFloorY = bestFloorY;
                        for (int fi = 0; fi < _roomFloorTris.Count; fi++)
                        {
                            var (a, b, c) = _roomFloorTris[fi];
                            float denom = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                            if (MathF.Abs(denom) < 1e-4f) continue;
                            float w1 = ((b.Z - c.Z) * (bestFloorX - c.X) + (c.X - b.X) * (bestFloorZ - c.Z)) / denom;
                            float w2 = ((c.Z - a.Z) * (bestFloorX - c.X) + (a.X - c.X) * (bestFloorZ - c.Z)) / denom;
                            float w3 = 1f - w1 - w2;
                            if (w1 < -0.02f || w2 < -0.02f || w3 < -0.02f) continue;
                            float ty = w1 * a.Y + w2 * b.Y + w3 * c.Y;
                            if (ty >= bestFloorY - 4f && ty <= bestFloorY + 24f && ty > topFloorY)
                                topFloorY = ty;
                        }
                        _roomSpawnX = bestFloorX;
                        _roomFloorY = topFloorY;
                        _roomSpawnZ = bestFloorZ;
                    }
                }
                else
                {
                    if (hasStaticRoom || InOverworld) continue;
                    float spanX = maxX - minX;
                    float spanY = maxY - minY;
                    if (spanX > 5000f) { _isDynamicVehicleStage = true; }
                    if (!_scriptCutsceneMode && spanX > 5000f && !placedTerrain)
                    {
                        // Align the real desert canyon & railroad tracks directly beneath the train cars:
                        // find the narrowest track-rail part in Z so the rails run dead-center along Z = 0.
                        float railCenterZ = (minZ + maxZ) * 0.5f;
                        float railTopY = 40f;
                        float bestNarrowZ = float.MaxValue;
                        foreach (Wild3StageModelPart part in sm.Parts)
                        {
                            if (part.Mesh.Corners.Count == 0) continue;
                            float pMinZ = float.MaxValue, pMaxZ = float.MinValue, pMaxY = float.MinValue;
                            foreach (Wild3StageMesh.Corner c in part.Mesh.Corners)
                            {
                                if ((-c.Place.Z) < pMinZ) pMinZ = (-c.Place.Z);
                                if ((-c.Place.Z) > pMaxZ) pMaxZ = (-c.Place.Z);
                                float yUp = -c.Place.Y;
                                if (yUp > pMaxY) pMaxY = yUp;
                            }
                            float pSpanZ = pMaxZ - pMinZ;
                            if (pSpanZ > 50f && pSpanZ < bestNarrowZ && pMaxY < 100f)
                            {
                                bestNarrowZ = pSpanZ;
                                railCenterZ = (pMinZ + pMaxZ) * 0.5f;
                                railTopY = pMaxY;
                            }
                        }
                        if (_scriptCutsceneMode)
                        {
                            posX = 0f;
                            posY = 0f;
                            posZ = 0f;
                        }
                        else
                        {
                            posX = -(minX + maxX) * 0.5f;
                            posY = -(carRoofY + railTopY);
                            posZ = -railCenterZ;
                        }
                        placedTerrain = true;
                        _isDynamicVehicleStage = true;
                    }
                    else if (!_scriptCutsceneMode && sm.Parts.Count >= 4 && spanX >= 300f && spanX <= 2500f && spanY > 300f && spanY <= 360f && !placedLocomotive)
                    {
                        // Couple the locomotive ahead of the center passenger car.
                        posX = nextFrontX + spanX * 0.5f + 20f;
                        nextFrontX = posX + spanX * 0.5f;
                        posY = -carRoofY;
                        posZ = 0f;
                        flipYaw180 = true; // Retail locomotive nose/headlight faces -X in local space; rotate 180 deg Y to lead forward (+X).
                        placedLocomotive = true;
                        _isDynamicVehicleStage = true;
                    }
                    else if (!_scriptCutsceneMode && sm.Parts.Count >= 4 && spanX >= 300f && spanX <= 2500f && spanY >= 100f && spanY <= 300f && placedDynamicCars < 4)
                    {
                        if (placedDynamicCars == 0)
                        {
                            posX = 0f;
                            carRoofY = maxY;
                            nextFrontX = Math.Max(nextFrontX, maxX);
                            nextBackX = minX;
                        }
                        else
                        {
                            posX = nextBackX - spanX * 0.5f - 20f;
                            nextBackX = posX - spanX * 0.5f;
                        }
                        posY = -carRoofY;
                        posZ = 0f;
                        placedDynamicCars++;
                        _isDynamicVehicleStage = true;
                    }
                    else
                    {
                        continue;
                    }
                }

                var groups = new Godot.Collections.Array();
                // the room's walls are drawn section by section, so the walls on the camera's side can be left out
                bool wallModel = sm.RoomSlot == 1;
                var sectionGroups = new SortedDictionary<int, Godot.Collections.Array>();
                foreach (Wild3StageModelPart part in sm.Parts)
                {
                    Wild3StageMesh prop = part.Mesh;
                    if (prop.TriangleCount <= 0) continue;
                    var pVerts = new Godot.Collections.Array();
                    var pUvs = new Godot.Collections.Array();
                    var pCols = new Godot.Collections.Array();
                    // The disc names each triangle with its face side counter-clockwise; standing the world up turns
                    // it round about X, which keeps that, and drawing a model mirrored (flipYaw180 negates X) turns it
                    // over. A triangle the disc gives no face side is drawn both ways round, so it shows from both.
                    for (int t = 0; t < prop.TriangleCount; t++)
                    for (int side = 0; side < (prop.OneSided[t] ? 1 : 2); side++)
                    {
                        bool flip = flipYaw180 != (side == 1);
                        for (int c = 0; c < 3; c++)
                        {
                            int pci = flip && c > 0 ? (3 - c) : c;
                            Wild3StageMesh.Corner pt = prop.Corners[prop.Triangles[t * 3 + pci]];
                            float vx = flipYaw180 ? -pt.Place.X : pt.Place.X;
                            float vz = flipYaw180 ? -(-pt.Place.Z) : (-pt.Place.Z);
                            pVerts.Add(new Godot.Collections.Array { vx + posX, -pt.Place.Y + posY, vz + posZ });
                            pUvs.Add(new Godot.Collections.Array { pt.Texture.X, pt.Texture.Y });
                            pCols.Add(new Godot.Collections.Array
                            {
                                Math.Clamp(pt.Colour.X / 128f, 0f, 2f),
                                Math.Clamp(pt.Colour.Y / 128f, 0f, 2f),
                                Math.Clamp(pt.Colour.Z / 128f, 0f, 2f),
                                part.IsAdditive ? Math.Clamp(pt.Colour.W / 128f, 0f, 1f) : 1f,
                            });
                        }
                    }
                    string texKey = $"stage_tex_{part.TextureIndex}";
                    if (!fieldTextures.ContainsKey(texKey)) texKey = groundTexKey;
                    if (wallModel && !sectionGroups.ContainsKey(part.Section)) sectionGroups[part.Section] = new Godot.Collections.Array();
                    var groupDict = new Godot.Collections.Dictionary
                    {
                        ["vertices"] = pVerts,
                        ["uv"] = pUvs,
                        ["colors"] = pCols,
                        ["texture"] = texKey,
                        // an additive material lights what is behind it and hides nothing
                        ["blend"] = part.IsAdditive ? "add" : "opaque",
                    };
                    if (part.IsAdditive)
                    {
                        // PS2 additive doorway light shafts carry sRGB 64/128 corners; converting via sRGB avoids 3.5x linear overbrightening.
                        groupDict["vertex_color_srgb"] = true;
                    }
                    (wallModel ? sectionGroups[part.Section] : groups).Add(groupDict);
                }
                if (wallModel)
                {
                    float wallY0 = float.MaxValue, wallY1 = float.MinValue;
                    var spans = new Dictionary<int, (Vector3 Min, Vector3 Max)>();
                    foreach (Wild3StageModelPart part in sm.Parts)
                    {
                        if (part.IsAdditive) continue;
                        (Vector3 lo, Vector3 hi) = spans.TryGetValue(part.Section, out var held) ? held : (new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), new Vector3(float.MinValue, float.MinValue, float.MinValue));
                        foreach (Wild3StageMesh.Corner c in part.Mesh.Corners)
                        {
                            Vector3 at = new(c.Place.X, -c.Place.Y, -c.Place.Z);
                            lo = lo.Min(at);
                            hi = hi.Max(at);
                        }
                        spans[part.Section] = (lo, hi);
                        wallY0 = MathF.Min(wallY0, lo.Y);
                        wallY1 = MathF.Max(wallY1, hi.Y);
                    }
                    Vector3 roomMiddle = Vector3.Zero;
                    foreach ((Vector3 lo, Vector3 hi) in spans.Values) roomMiddle += (lo + hi) * 0.5f;
                    roomMiddle /= Math.Max(1, spans.Count);
                    foreach ((int section, Godot.Collections.Array sectionGroup) in sectionGroups)
                    {
                        int sectionModel = models.Count;
                        models.Add(new Godot.Collections.Dictionary { ["blocks"] = new Godot.Collections.Array { new Godot.Collections.Dictionary { ["groups"] = sectionGroup } } });
                        int id = RoomWallObjectBase + section;
                        objects.Add(new Godot.Collections.Dictionary { ["id"] = id, ["model"] = sectionModel, ["position"] = new Godot.Collections.Array { 0f, 0f, 0f } });
                        // a section of light alone (Baskar's doorway) blocks no view
                        if (!spans.TryGetValue(section, out var span)) continue;
                        (Vector3 lo, Vector3 hi) = span;
                        Vector3 middle = (lo + hi) * 0.5f;
                        var outward = new Vector2(middle.X - roomMiddle.X, middle.Z - roomMiddle.Z);
                        // a small fixture on a wall stays (room 8's candle stands are 26 across); a wall, a corner post or a
                        // wide piece such as Boot Hill saloon's doorway (175 across, 140 of the walls' 262) is left out
                        bool blocksView = hi.Y - lo.Y >= (wallY1 - wallY0) * 0.6f || MathF.Max(hi.X - lo.X, hi.Z - lo.Z) >= 100f;
                        if (blocksView && outward.LengthSquared() > 1f)
                            _roomWalls.Add((id, outward.Normalized()));
                    }
                    continue;
                }
                if (groups.Count == 0) continue;
                int modelId = models.Count;
                models.Add(new Godot.Collections.Dictionary
                {
                    ["blocks"] = new Godot.Collections.Array
                    {
                        new Godot.Collections.Dictionary
                        {
                            ["groups"] = groups,
                        },
                    },
                });
                objects.Add(new Godot.Collections.Dictionary
                {
                    ["id"] = 10 + smIdx,
                    ["model"] = modelId,
                    ["position"] = new Godot.Collections.Array { 0f, 0f, 0f },
                });
            }

            if (_isDynamicVehicleStage)
            {
                int wBase = corners.Count;
                float wMinX = Math.Min(nextBackX, -630f);
                float wMaxX = Math.Max(nextFrontX, 630f);
                _dynamicWalkMinX = wMinX;
                _dynamicWalkMaxX = wMaxX;
                const float wHalfZ = 128f;
                corners.Add(new Godot.Collections.Array { wMinX, 0f, -wHalfZ });
                corners.Add(new Godot.Collections.Array { wMaxX, 0f, -wHalfZ });
                corners.Add(new Godot.Collections.Array { wMaxX, 0f, wHalfZ });
                corners.Add(new Godot.Collections.Array { wMinX, 0f, wHalfZ });
                triangles.Add(new Godot.Collections.Dictionary { ["vertices"] = new Godot.Collections.Array { wBase, wBase + 1, wBase + 2 } });
                triangles.Add(new Godot.Collections.Dictionary { ["vertices"] = new Godot.Collections.Array { wBase, wBase + 2, wBase + 3 } });
            }
            else if (_hasStaticRoomBounds)
            {
                int wBase = corners.Count;
                float padX = Math.Min(16f, (_roomMaxX - _roomMinX) * 0.1f);
                float padZ = Math.Min(16f, (_roomMaxZ - _roomMinZ) * 0.1f);
                corners.Add(new Godot.Collections.Array { _roomMinX + padX, _roomFloorY, _roomMinZ + padZ });
                corners.Add(new Godot.Collections.Array { _roomMaxX - padX, _roomFloorY, _roomMinZ + padZ });
                corners.Add(new Godot.Collections.Array { _roomMaxX - padX, _roomFloorY, _roomMaxZ - padZ });
                corners.Add(new Godot.Collections.Array { _roomMinX + padX, _roomFloorY, _roomMaxZ - padZ });
                triangles.Add(new Godot.Collections.Dictionary { ["vertices"] = new Godot.Collections.Array { wBase, wBase + 1, wBase + 2 } });
                triangles.Add(new Godot.Collections.Dictionary { ["vertices"] = new Godot.Collections.Array { wBase, wBase + 2, wBase + 3 } });
            }
            walkmeshes.Add(new Godot.Collections.Dictionary
            {
                ["vertices"] = corners,
                ["triangles"] = triangles,
            });

            // Only draw the flat walkmesh ground visually when the slice has no 3D stage models of its own.
            if (models.Count == 0 && !InOverworld)
            {
                bool meshHasUvs = false;
                foreach (Wild3StageMesh.Corner c in mesh.Corners)
                    if (MathF.Abs(c.Texture.X) > 0.001f || MathF.Abs(c.Texture.Y) > 0.001f) { meshHasUvs = true; break; }
                var vertices = new Godot.Collections.Array();
                var texture = new Godot.Collections.Array();
                var colours = new Godot.Collections.Array();
                for (int triangle = 0; triangle < mesh.TriangleCount; triangle++)
                {
                    Wild3StageMesh.Corner c0 = mesh.Corners[mesh.Triangles[triangle * 3]];
                    Wild3StageMesh.Corner c1 = mesh.Corners[mesh.Triangles[triangle * 3 + 1]];
                    Wild3StageMesh.Corner c2 = mesh.Corners[mesh.Triangles[triangle * 3 + 2]];
                    Vector3 e1 = new(c1.Place.X - c0.Place.X, c1.Place.Y - c0.Place.Y, (-c1.Place.Z) - (-c0.Place.Z));
                    Vector3 e2 = new(c2.Place.X - c0.Place.X, c2.Place.Y - c0.Place.Y, (-c2.Place.Z) - (-c0.Place.Z));
                    Vector3 fn = e1.Cross(e2);
                    float ax = MathF.Abs(fn.X), ay = MathF.Abs(fn.Y), az = MathF.Abs(fn.Z);
                    bool flipWinding = (ay >= ax && ay >= az) && fn.Y < 0f;
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int ci = flipWinding && corner > 0 ? (3 - corner) : corner;
                        Wild3StageMesh.Corner point = mesh.Corners[mesh.Triangles[triangle * 3 + ci]];
                        vertices.Add(new Godot.Collections.Array { point.Place.X, point.Place.Y, (-point.Place.Z) });
                        if (meshHasUvs)
                            texture.Add(new Godot.Collections.Array { point.Texture.X, point.Texture.Y });
                        else
                        {
                            float u = (ay >= ax && ay >= az) ? point.Place.X / 64f : (ax >= az ? (-point.Place.Z) / 64f : point.Place.X / 64f);
                            float v = (ay >= ax && ay >= az) ? (-point.Place.Z) / 64f : -point.Place.Y / 64f;
                            texture.Add(new Godot.Collections.Array { u, v });
                        }
                        colours.Add(new Godot.Collections.Array
                        {
                            Math.Clamp(point.Colour.X / 96f, 0.55f, 1f),
                            Math.Clamp(point.Colour.Y / 96f, 0.55f, 1f),
                            Math.Clamp(point.Colour.Z / 96f, 0.55f, 1f),
                            1f,
                        });
                    }
                }
                models.Add(new Godot.Collections.Dictionary
                {
                    ["blocks"] = new Godot.Collections.Array
                    {
                        new Godot.Collections.Dictionary
                        {
                            ["groups"] = new Godot.Collections.Array
                            {
                                new Godot.Collections.Dictionary
                                {
                                    ["vertices"] = vertices,
                                    ["uv"] = texture,
                                    ["colors"] = colours,
                                    ["texture"] = groundTexKey,
                                },
                            },
                        },
                    },
                });
                objects.Add(new Godot.Collections.Dictionary
                {
                    ["id"] = 1,
                    ["model"] = 0,
                    ["position"] = new Godot.Collections.Array { 0f, 0f, 0f },
                });
            }
            if (ground.Stand is { } stand)
                objects.Add(new Godot.Collections.Dictionary
                {
                    ["id"] = 0,
                    ["sprite"] = true,
                    ["position"] = new Godot.Collections.Array { stand.X, stand.Y, -stand.Z },
                });
        }
        var document = new Godot.Collections.Dictionary
        {
            ["schema"] = 1,
            ["presentation_hz"] = 60,
            ["models"] = models,
            ["walkmeshes"] = walkmeshes,
            ["objects"] = objects,
        };
        if (_field.Actors.Count > 0 || _field.ModelMeshes.Count > 0)
        {
            RemoveChild(_field);
            _field.QueueFree();
            _field = new FieldScene { Name = "Field" };
            AddChild(_field);
            MoveChild(_field, 0);
        }
        if (_field.LoadField(document, fieldTextures) != Error.Ok)
        {
            _notice.Text = $"Wild Arms 3 could not open the stage {Stage.Name}.";
            return;
        }
        AttachStageSpriteAnimations(StageSlice, fieldTextures);
        if (walkmeshes.Count > 0 && _field.AttachPlayer("0", _field.WalkmeshLayers[0]) != Error.Ok)
        {
            _notice.Text = $"Wild Arms 3 could not put the player on the stage {Stage.Name}.";
            return;
        }

        // The view of the stage: the disc's own script sets the camera and the light when it runs, and until it does
        // the stage is shown from above the place the player stands on.
        if (_field.Actors.ContainsKey("0"))
        {
            // The camera looks across the field from where the player stands. The engine takes the azimuth in radians.
            bool isTownStage = StageName.StartsWith("t", StringComparison.OrdinalIgnoreCase);
            if (ApplyFieldCamera()) { }
            else if (_isDynamicVehicleStage)
                _field.SetCameraGeometry(205f, 52f, MathF.PI + 0.62f, 11f);
            else if (_hasStaticRoomBounds)
                _field.SetCameraGeometry(Math.Clamp((_roomMaxZ - _roomMinZ) * 0.45f, 126f, 148f), 58f, -0.28f, 32f);
            else if (isTownStage)
                _field.SetCameraGeometry(155f, 42f, 0.45f, 34f);
            else
                _field.SetCameraGeometry(115f, 44f, 0.35f, 34f);
            if (_field.Camera is { } stageCam)
                stageCam.Far = 25000f;
            // the slice's own walking camera (block 1 hw[4..7] + hw[29] initial yaw at 0x0013CAB4) stands until a
            // script's hook 2021 changes it: d01's room 7 opens from 45 degrees up and 1024 away (512, 1024, 1024).
            if (CurrentStageEnvironment.HasCamera)
            {
                _fieldCameraPitch = CurrentStageEnvironment.CameraPitch * Ps2RotToRad;
                _fieldCameraDistance = CurrentStageEnvironment.CameraDistance;
                _fieldCameraFocal = CurrentStageEnvironment.CameraFocal;
                _fieldCameraYaw = _fieldCameraDefaultYaw = -CurrentStageEnvironment.InitialCameraYaw * Ps2RotToRad;
                _fieldCameraTurnLeft = 0f;
                ApplyFieldCamera();
            }
            Vector3 standPos = GroundPlayerInStaticRoom(_field.Actors["0"].Position);

            Vector3 initialEye = standPos + _field.CameraOffset + new Vector3(0f, _hasStaticRoomBounds ? 28f : 0f, 0f);
            if (_hasStaticRoomBounds && _fieldCameraPitch is null && _roomMaxZ > _roomMinZ + 40f)
                initialEye.Z = Math.Clamp(initialEye.Z, _roomMinZ + 12f, _roomMaxZ - 12f);
            float targetY = CurrentStageEnvironment.CameraTargetOffsetY != 0
                ? Math.Clamp(-CurrentStageEnvironment.CameraTargetOffsetY, 20f, 160f)
                : ((_isDynamicVehicleStage || _hasStaticRoomBounds) ? 56f : 0.5f);
            Vector3 initialTarget = standPos + new Vector3(0f, targetY, 0f);
            _field.SetCameraView(initialEye, initialTarget);
            if (_field.Camera is { } initialCam && initialEye.DistanceSquaredTo(initialTarget) > 0.0001f)
                initialCam.LookAtFromPosition(initialEye, initialTarget, Vector3.Up);
            _field.ControlEnabled = false;
            _field.EventControlledInput = true;
            if (_scriptCutsceneMode) _field.SetCameraScriptMode(true);
            else _field.FollowCamera("0");
            _field.PrepareDirectionalLight("stage");
            _field.SetDirectionalLight("stage", new Color(1.0f, 0.94f, 0.84f), new Vector3(-0.4f, -1f, 0.6f));
            _field.SetAmbientLight(new Color(0.45f, 0.42f, 0.46f));
            ApplyStageVisuals();
            UpdateCompassHud();
        }

        // The stage's own colour table: the console's 256 colours, read off the disc.
        // The stage's own image out of the event data: the program, the colour table and the records the disc gives
        // this stage and no other.
        Wild3EventImage eventImage = interpreter.EventData.ImageAt(Stage.Index);
        var palette = eventImage.Palette;
        if (palette.Count != Wild3EventImage.PaletteCount)
            throw new InvalidOperationException($"Wild Arms 3's colour table holds {palette.Count} colours, not {Wild3EventImage.PaletteCount}.");

        if (Stage.Code.Length == 0)
        {
            _notice.Text = $"The stage {Stage.Name} holds no code of its own.";
            return;
        }

        // What the disc holds, said plainly: the stage's own tag, the map slice it stands in, the cells of its area,
        // and the field the disc packs for the stage.
        string where = StageTag.Length > 0 ? $"the map's block {StageTag}" : "the map";
        string slice = StageSlice >= 0
            ? $"the map's slice {StageSlice}, which holds {AreaCells} of the stage's cells"
            : "a slice of the map the retail's own code does not name";
        string field = StageField is { } ownField
            ? $"The stage's own ground is the {ownField.Maximum.X - ownField.Minimum.X} by {ownField.Maximum.Z - ownField.Minimum.Z} the disc gives it, written as {ownField.Ground.Count} corners and {ownField.TriangleCount} triangles. The disc's own stage record divides it into {ownField.CellCount} cells, and the map's own holds {ownField.MapCells.Count} cells of its own."
            : "The disc's own region of this stage holds no field of its own.";
        string pieces = StageField?.Mesh is { } groundMesh && groundMesh.Pieces.Count > 0
            ? $" The disc writes that ground in {groundMesh.Pieces.Count} pieces, and each piece takes a rect of the one sheet the ground is drawn from."
            : string.Empty;
        string scenarios = Stage.Names.Count > 0
            ? $" The stage's own code stands for {string.Join(", ", Stage.Names)}."
            : string.Empty;
        int propCorners = 0;
        foreach (Wild3StageMesh prop in AreaProps) propCorners += prop.Corners.Count;
        string areaMeshes = AreaMeshes.Count > 0
            ? $"Its area holds {AreaMeshes.Count} meshes of the disc's own, {propCorners} corners of them, each one a piece of the stage's own geometry written the way the disc writes ground."
            : "Its area holds no mesh of its own.";
        string maps = _map == null
            ? "The disc's map is not installed."
            : $"The disc's map is {_map.Slices.Count} slices of the stage's own tables; its geometry is still in the console's own format.";
        string player = PlayerPicture is { } own
            ? $"The disc holds the picture of the player character for this stage: {own.Width} by {own.Height} pixels, in {own.HueCount} families of colour."
            : "The disc holds no picture of the player character for this stage.";
        int things = eventImage.Records.Count;
        int withText = 0;
        Wild3EventRecord? spoken = null;
        foreach (Wild3EventRecord record in eventImage.Records)
        {
            if (record.Text is null) continue;
            withText++;
            spoken ??= record;
        }
        string messages = spoken is { } first
            ? $"The disc holds {things} things for this stage and {withText} of them carry the game's own text, the first of them saying \"{first.Text}\""
            : $"The disc holds {things} things for this stage, none of which carry text";
        _notice.Text = $"The stage {Stage.Name} runs; {where} holds its own tables. "
            + $"{field}{pieces} {scenarios}{areaMeshes} The stage stands in {slice}. {maps} {player} {messages} The disc holds {StageNames.Count} stages.";

        // The retail 36-opcode event VM (0x00..0x23): scan all 78 stage images and run entry 0 of this stage.
        _stagePrimarySfxBank = _content.LoadStageSfxBank(eventImage, 0);
        _stageSecondarySfxBank = _content.LoadStageSfxBank(eventImage, 1);
        if (!preserveLiveEvent)
        {
            var eventVm = new Wild3EventVm(_content.World, catalog: _content.Catalog, itemRecords: _content.Executable?.ItemRecords);
            eventVm.OnStageHook = HandleStageHook;
            _cachedEventOpcodeScan ??= eventVm.ScanAll(interpreter.EventData);
            int implemented = _cachedEventOpcodeScan.Usages.Count(usage => usage.Implemented);
            _program.Text = $"Wild Arms 3 event VM: {eventImage.EventEntries.Count} event scripts in this stage, "
                + $"{implemented}/{_cachedEventOpcodeScan.Usages.Count} used opcodes implemented ({Wild3EventVm.OpcodeCount} total). "
                + RunStageEvent(eventVm, eventImage, Stage.Name);
        }
        Vector3 preEventPosCheck = _field.Actors.TryGetValue("0", out Node3D? preP2) ? preP2.Position : Vector3.Zero;
        // a stage entered straight into the room its scripts warp to starts where that warp stands the player: d01's
        // (8, 735, -69, 175) is by room 8's east door, where the longplay's field opens (637.9 s)
        // turned as its last number says (1024: she looks west along the wall, as at 637.9 s)
        if (_firstOwnWarp is { } ownWarp && !ScriptCutsceneActive && _field.Actors.TryGetValue("0", out Node3D? ownWalker))
        {
            _field.SetActorPosition("0", Ps2ToGodotPos(ownWarp.X, ownWarp.Y, ownWarp.Z));
            if (ownWarp.Rotation >= 0) ownWalker.Rotation = Ps2ToGodotRot(0, ownWarp.Rotation, 0);
        }
        if (_hasStaticRoomBounds && !ScriptCutsceneActive && _field.Actors.TryGetValue("0", out Node3D? postP)
            && postP.Position.DistanceSquaredTo(preEventPosCheck) > 1f)
        {
            Vector3 groundedPost = GroundPlayerInStaticRoom(postP.Position);
            Vector3 postEye = groundedPost + _field.CameraOffset;
            Vector3 postTarget = groundedPost + new Vector3(0f, 30f, 0f);
            _field.SetCameraView(postEye, postTarget);
            if (_field.Camera is { } postCam && postEye.DistanceSquaredTo(postTarget) > 0.0001f)
                postCam.LookAtFromPosition(postEye, postTarget, Vector3.Up);
        }
        if (_field.Actors.TryGetValue("0", out Node3D? spawnActor))
        {
            LastSafeFieldPosition = spawnActor.Position;
            _hasSafeFieldPosition = true;
        }
    }

    private Vector3 GroundPlayerInStaticRoom(Vector3 standPos)
    {
        if (!_hasStaticRoomBounds) return standPos;
        bool outOfRoom = standPos.X < _roomMinX + 8f || standPos.X > _roomMaxX - 8f || standPos.Z < _roomMinZ + 8f || standPos.Z > _roomMaxZ - 8f;
        float snappedY = standPos.Y;
        bool hasFloor = !outOfRoom
            && TrySampleRoomFloorY(standPos.X, standPos.Z, standPos.Y, out snappedY)
            && TrySampleRoomFloorY(standPos.X - 8f, standPos.Z, snappedY, out float flY) && MathF.Abs(flY - snappedY) <= 12f
            && TrySampleRoomFloorY(standPos.X + 8f, standPos.Z, snappedY, out float frY) && MathF.Abs(frY - snappedY) <= 12f
            && TrySampleRoomFloorY(standPos.X, standPos.Z - 8f, snappedY, out float fbY) && MathF.Abs(fbY - snappedY) <= 12f
            && TrySampleRoomFloorY(standPos.X, standPos.Z + 8f, snappedY, out float ffY) && MathF.Abs(ffY - snappedY) <= 12f
            && !(MathF.Abs(snappedY) < 1f && _roomFloorY > 50f);
        // a wall between the camera and the player is left out of the picture (UpdateRoomWalls), so standing by one is fine
        if (outOfRoom || !hasFloor)
        {
            standPos = new Vector3(_roomSpawnX, _roomFloorY, _roomSpawnZ);
            _field.SetActorPosition("0", standPos);
        }
        else if (MathF.Abs(snappedY - standPos.Y) > 0.25f)
        {
            standPos = new Vector3(standPos.X, snappedY, standPos.Z);
            _field.SetActorPosition("0", standPos);
        }
        return standPos;
    }

    /// <summary>
    /// Runs the disc's own stage program and says where the interpreter stops: the script address, the opcode, the
    /// operands that followed it and the disc's own text for the thing the instruction names.
    /// </summary>
    /// <summary>
    /// Runs the disc's own stage program and says what it named: every opcode of the disc's own space is implemented,
    /// so the program runs to its end and the game is told what every instruction named. A program the interpreter
    /// cannot run stops with the script address, the opcode, the operands that followed it and the disc's own text
    /// for the thing the instruction names.
    /// </summary>
    private static StyleBoxFlat CreateWindowStyle() => new()
    {
        BgColor = ParchmentBg,
        BorderColor = ParchmentEdge,
        BorderWidthLeft = 2,
        BorderWidthTop = 2,
        BorderWidthRight = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ContentMarginLeft = 14,
        ContentMarginTop = 10,
        ContentMarginRight = 14,
        ContentMarginBottom = 10,
    };

    private void ApplyStageVisuals()
    {
        // 1. Dynamic Filgaia sky palette per stage type (Overworld desert / Western town / Twilight dungeon).
        WorldEnvironment? skyEnv = _field.GetNodeOrNull<WorldEnvironment>("FilgaiaSky");
        ProceduralSkyMaterial skyMat;
        if (skyEnv is null)
        {
            skyMat = new ProceduralSkyMaterial();
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = skyMat },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.68f,
            };
            skyEnv = new WorldEnvironment { Name = "FilgaiaSky", Environment = env };
            _field.AddChild(skyEnv);
        }
        else
        {
            skyMat = skyEnv.Environment?.Sky?.SkyMaterial as ProceduralSkyMaterial ?? new ProceduralSkyMaterial();
        }
        bool isTown = !InOverworld && StageName.StartsWith("t", StringComparison.OrdinalIgnoreCase);
        bool isDungeon = !InOverworld && !isTown;
        skyMat.SkyTopColor = InOverworld ? new Color(0.14f, 0.38f, 0.74f) : isTown ? new Color(0.22f, 0.46f, 0.78f) : _isDynamicVehicleStage ? new Color(0.16f, 0.24f, 0.48f) : new Color(0.08f, 0.10f, 0.24f);
        skyMat.SkyHorizonColor = InOverworld ? new Color(0.94f, 0.68f, 0.38f) : isTown ? new Color(0.96f, 0.78f, 0.54f) : _isDynamicVehicleStage ? new Color(0.92f, 0.56f, 0.32f) : new Color(0.42f, 0.28f, 0.22f);
        skyMat.GroundHorizonColor = _isDynamicVehicleStage ? new Color(0.74f, 0.44f, 0.24f) : isDungeon ? new Color(0.24f, 0.18f, 0.14f) : new Color(0.78f, 0.54f, 0.32f);
        skyMat.GroundBottomColor = _isDynamicVehicleStage ? new Color(0.36f, 0.24f, 0.14f) : isDungeon ? new Color(0.10f, 0.08f, 0.08f) : new Color(0.36f, 0.24f, 0.14f);
        if (skyEnv.Environment is { } stageEnv)
        {
            stageEnv.AmbientLightEnergy = isTown ? 1.35f : InOverworld ? 1.05f : 1.30f;
            // a walled room clears to black around itself, as the longplay's rooms of Gob's Hideout do (580 s, 671 s);
            // the sky still lights the room. A script's own sky picture takes the background over again.
            stageEnv.BackgroundMode = _hasStaticRoomBounds && !InOverworld ? Godot.Environment.BGMode.Color : Godot.Environment.BGMode.Sky;
            stageEnv.BackgroundColor = Colors.Black;
            stageEnv.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            if (!InOverworld && CurrentStageEnvironment.HasFog)
            {
                ApplyStageFog(true, CurrentStageEnvironment.FogR, CurrentStageEnvironment.FogG, CurrentStageEnvironment.FogB, CurrentStageEnvironment.FogDivisor);
                if (!_hasStaticRoomBounds)
                {
                    Color fogCol = StageFogColor;
                    skyMat.SkyHorizonColor = skyMat.SkyHorizonColor.Lerp(fogCol, 0.55f);
                    skyMat.GroundHorizonColor = skyMat.GroundHorizonColor.Lerp(fogCol, 0.55f);
                }
            }
            else
            {
                ApplyStageFog(false, 0, 0, 0, 0);
            }
            ApplyStageBlock1ScreenTint(CurrentStageEnvironment);
        }

        DirectionalLight3D? stageSun = _field.GetNodeOrNull<DirectionalLight3D>("FilgaiaStageSun");
        if (stageSun is null)
        {
            stageSun = new DirectionalLight3D
            {
                Name = "FilgaiaStageSun",
                RotationDegrees = new Vector3(-48f, 34f, 0f),
            };
            _field.AddChild(stageSun);
        }
        stageSun.Visible = false;
        stageSun.LightColor = (isTown || _isDynamicVehicleStage || _hasStaticRoomBounds) ? new Color(1.0f, 0.94f, 0.82f) : new Color(0.86f, 0.86f, 0.98f);
        stageSun.LightEnergy = (isTown || _isDynamicVehicleStage || _hasStaticRoomBounds) ? 1.38f : 1.15f;

        DirectionalLight3D? stageFill = _field.GetNodeOrNull<DirectionalLight3D>("FilgaiaStageFill");
        if (stageFill is null)
        {
            stageFill = new DirectionalLight3D
            {
                Name = "FilgaiaStageFill",
                RotationDegrees = new Vector3(-38f, -146f, 0f),
            };
            _field.AddChild(stageFill);
        }
        stageFill.Visible = false;
        stageFill.LightColor = (isTown || _isDynamicVehicleStage || _hasStaticRoomBounds) ? new Color(0.96f, 0.88f, 0.76f) : new Color(0.76f, 0.80f, 0.92f);
        stageFill.LightEnergy = (_isDynamicVehicleStage || _hasStaticRoomBounds) ? 0.68f : isTown ? 0.55f : 0.45f;

        // 2. Apply clean PS2 vertex-lit cel-shaded material onto 3D stage ground & prop meshes (never paste PlayerDrawing icon onto terrain).
        var stageMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 0.85f,
        };
        ApplyMaterialRecursive(_field, stageMat);

        // 3. Attach a visible 3D Virginia drifter avatar onto player actor "0".
        if (_field.Actors.TryGetValue("0", out Node3D? playerNode) && playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is null)
        {
            var avatar = new Node3D { Name = "DrifterAvatar", Scale = Vector3.One };
            avatar.AddChild(new MeshInstance3D { Name = "RetailDrifterMesh" });
            avatar.AddChild(new MeshInstance3D
            {
                Name = "DrifterGroundShadow",
                Mesh = new QuadMesh { Size = new Vector2(28f, 28f), Orientation = PlaneMesh.OrientationEnum.Y },
                Position = new Vector3(0f, 0.45f, 0f),
                MaterialOverride = GetSoftShadowMaterial(),
            });
            // the disc's own "!" (SYS block 2), standing over her head; its colour is the encounter's tier
            var excl = new Node3D { Name = "EncounterExclamation", Visible = false };
            excl.AddChild(new Sprite3D
            {
                Name = "Mark",
                Texture = _content.LoadSysMark(Wild3SysArchive.EncounterMark, Colors.White),
                PixelSize = 1f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Shaded = false,
                NoDepthTest = true,
                Position = new Vector3(0f, 100f + Wild3SysArchive.EncounterMark.Height * 0.5f, 0f),
            });
            avatar.AddChild(excl);
            var cancelMark = new Sprite3D
            {
                Name = "EncounterCancelledMark",
                Texture = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.CancelledWord, Wild3SysArchive.HealDigitClut, false),
                PixelSize = 0.9f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Shaded = false,
                NoDepthTest = true,
                Position = new Vector3(0f, 118f, 0f),
                Visible = false,
            };
            avatar.AddChild(cancelMark);
            playerNode.AddChild(avatar);
        }
        SyncFieldAvatarAppearance();
    }

    private static void ApplyMaterialRecursive(Node node, Material mat)
    {
        if (node is MeshInstance3D mi && mi.GetParent()?.Name != "DrifterAvatar")
        {
            int surfCount = mi.Mesh?.GetSurfaceCount() ?? 0;
            bool anyTex = false;
            for (int s = 0; s < surfCount; s++)
            {
                StandardMaterial3D? ovMat = s < mi.GetSurfaceOverrideMaterialCount() ? mi.GetSurfaceOverrideMaterial(s) as StandardMaterial3D : null;
                StandardMaterial3D? sfMat = mi.Mesh!.SurfaceGetMaterial(s) as StandardMaterial3D;
                if (ovMat?.AlbedoTexture is not null || sfMat?.AlbedoTexture is not null)
                {
                    anyTex = true;
                    foreach (StandardMaterial3D? target in new[] { ovMat, sfMat })
                    {
                        if (target is null) continue;
                        // the console lights its stages by the colours baked into each corner, not by lamps
                        target.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                        target.VertexColorUseAsAlbedo = true;
                        // the console multiplies texture by corner colour in the picture's own (display) scale
                        target.VertexColorIsSrgb = true;
                        // the console draws only the side each triangle faces: a room's near wall, seen from outside, is gone
                        target.CullMode = BaseMaterial3D.CullModeEnum.Front;
                        target.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                        target.AlphaScissorThreshold = 0.25f;
                        target.TextureRepeat = true;
                        target.AlbedoColor = Colors.White;
                        target.Roughness = 0.85f;
                        target.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                    }
                }
            }
            if (!anyTex)
            {
                mi.MaterialOverride = mat;
            }
        }
        foreach (Node child in node.GetChildren())
            ApplyMaterialRecursive(child, mat);
    }

    private void BuildDialogueBox()
    {
        FontFile? font = _content.CreateGodotFont(Wild3FontFace.Compact16);

        // The retail dialogue window, measured off the retail longplay on the console's 640 by 448 screen: a dark tab
        // with the speaker's name at (26, 268), a tan striped window from (26, 292) to (614, 430), the lines in the
        // 24-pixel face with the speaker's portrait faded into the window's right. The whole layer is laid out in the
        // console's pixels and scaled onto the 4:3 picture.
        FontFile? lineFont = _content.CreateGodotFont(Wild3FontFace.Main24);
        _dialoguePanel = new Control
        {
            Visible = false,
            ZIndex = 10,
            Size = new Vector2(640f, 448f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _dialogueWindow = new Control { Size = new Vector2(640f, 448f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _dialoguePanel.AddChild(_dialogueWindow);
        var stripes = Image.CreateEmpty(1, 4, false, Image.Format.Rgba8);
        for (int row = 0; row < 4; row++) stripes.SetPixel(0, row, row < 2 ? DialogueTan : DialogueStripe);
        // the longplay rims the window in a light line outside its dark edge: light from x 24 to 26 and y 290 to 292,
        // dark at x 27 and 28 and y 294 to 297, the stripes from (29, 299); 613 to 615 and 427 to 429 on the far sides
        var rim = new Panel { Position = new Vector2(24f, 290f), Size = new Vector2(592f, 140f), MouseFilter = Control.MouseFilterEnum.Ignore };
        rim.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = DialogueRim,
            BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
        });
        _dialogueWindow.AddChild(rim);
        var window = new Panel { Position = new Vector2(27f, 293f), Size = new Vector2(586f, 135f), MouseFilter = Control.MouseFilterEnum.Ignore };
        window.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = DialogueTan,
        });
        window.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3f, 7f),
            Size = new Vector2(580f, 125f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        window.AddChild(new ColorRect { Color = DialogueEdge, Position = new Vector2(0f, 0f), Size = new Vector2(586f, 5f), MouseFilter = Control.MouseFilterEnum.Ignore });
        // inside the tan column the left, right and bottom edges are dotted, dark and tan pixel by pixel (55:58, 9:41)
        var dots = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        dots.SetPixel(0, 0, DialogueInk); dots.SetPixel(1, 1, DialogueInk);
        dots.SetPixel(1, 0, DialogueTan); dots.SetPixel(0, 1, DialogueTan);
        var dotted = ImageTexture.CreateFromImage(dots);
        foreach (Rect2 edge in new[] { new Rect2(1f, 5f, 1f, 128f), new Rect2(584f, 5f, 1f, 128f), new Rect2(1f, 133f, 584f, 1f) })
            window.AddChild(new TextureRect
            {
                Texture = dotted, StretchMode = TextureRect.StretchModeEnum.Tile, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Position = edge.Position, Size = edge.Size, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        _dialogueWindow.AddChild(window);
        _speakerTab = new Polygon2D
        {
            Polygon = [new(26f, 293f), new(26f, 271f), new(30f, 268f), new(90f, 268f), new(106f, 284f), new(106f, 293f)],
            Color = DialogueEdge,
            Visible = false,
        };
        _dialogueWindow.AddChild(_speakerTab);
        // the tab is rimmed as the window is, along its top (y 266), its left and its slant, and lined under the name
        // (y 285)
        _speakerTabRim = new Line2D { Width = 2f, DefaultColor = DialogueRim, Visible = false };
        _dialogueWindow.AddChild(_speakerTabRim);
        _speakerTabUnderline = new Line2D { Width = 2f, DefaultColor = DialogueRim, Visible = false };
        _dialogueWindow.AddChild(_speakerTabUnderline);

        // the speaker's bust, 192 by 128, sits in the window's lower right corner, faded into the tan
        _portraitFrame = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(614f - 2f - Wild3EventImage.BustWidth, 430f - 2f - Wild3EventImage.BustHeight),
            Size = new Vector2(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight),
            Modulate = new Color(1f, 1f, 1f, 0.4f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _portraitFrame.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        var portraitStack = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _portraitRect = new TextureRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        portraitStack.AddChild(_portraitRect);
        _portraitInitial = new Label { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        portraitStack.AddChild(_portraitInitial);
        _portraitFrame.AddChild(portraitStack);
        _dialogueWindow.AddChild(_portraitFrame);

        _speakerLabel = new Label
        {
            Visible = false,
            Position = new Vector2(34f, 270f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        // the name's letters stand further apart than the text's: "Gallows" spans 79 pixels in the longplay (55:58)
        ApplyFont(_speakerLabel, font is null ? null : new FontVariation { BaseFont = font, SpacingGlyph = 2 }, 16);
        // the name is lettered in the rim's own tan: the longplay's letters peak at (148, 130, 89) (55:58, 9:41)
        _speakerLabel.AddThemeColorOverride("font_color", DialogueRim);
        _dialogueWindow.AddChild(_speakerLabel);

        _dialogueLabel = new Label
        {
            Position = DialogueTextAt,
            Size = new Vector2(420f, 124f),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_dialogueLabel, lineFont ?? font, 24);
        _dialogueLabel.AddThemeConstantOverride("line_spacing", 3);
        _dialogueLabel.AddThemeColorOverride("font_color", DialogueInk);
        _dialoguePanel.AddChild(_dialogueLabel);
        AddChild(_dialoguePanel);

        var topHudBar = new ColorRect
        {
            Name = "TopHudBackdrop",
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0.068f,
            Color = new Color(0.03f, 0.05f, 0.12f, 0.62f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(topHudBar);
        MoveChild(topHudBar, _name.GetIndex());
        _name.Visible = false;
        if (font is not null)
        {
            _name.AddThemeFontOverride("font", font);
            _name.AddThemeFontSizeOverride("font_size", 20);
            _name.Modulate = new Color(1f, 0.94f, 0.64f);
            _name.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.90f));
            _name.AddThemeConstantOverride("shadow_offset_x", 2);
            _name.AddThemeConstantOverride("shadow_offset_y", 2);
        }
        _ecnLabel = new Label
        {
            AnchorLeft = 0.50f,
            AnchorRight = 0.99f,
            AnchorTop = 0.015f,
            AnchorBottom = 0.075f,
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = new Color(0.98f, 0.94f, 0.68f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_ecnLabel, font, 16);
        AddChild(_ecnLabel);

        _compassPanel = CreateWindowPanel(0.015f, 0.855f, 0.385f, 0.975f, visible: false, ignoreMouse: true);
        var compassRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        compassRow.AddThemeConstantOverride("separation", 8);
        _compassPortraitFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(54, 54),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var cpStyle = new StyleBoxFlat
        {
            BgColor = ParchmentCardBg,
            BorderColor = ParchmentEdge,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 2, ContentMarginRight = 2, ContentMarginTop = 2, ContentMarginBottom = 2,
        };
        _compassPortraitFrame.AddThemeStyleboxOverride("panel", cpStyle);
        _compassPortraitRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(48, 48),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var cpSvc = new SubViewportContainer
        {
            CustomMinimumSize = new Vector2(48, 48),
            Stretch = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _compassPortraitViewport = new SubViewport
        {
            Size = new Vector2I(96, 96),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var cpEnv = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.05f, 0.08f, 0.16f, 0f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.92f, 0.90f, 0.86f),
            AmbientLightEnergy = 1.05f,
        };
        _compassPortraitViewport.AddChild(new WorldEnvironment { Environment = cpEnv });
        _compassPortraitViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-22f, -20f, 0f), LightEnergy = 1.15f });
        _compassPortraitViewport.AddChild(new Camera3D { Name = "Camera3D", Fov = 32f, Current = true });
        _compassPortraitHolder = new Node3D { Name = "BustHolder" };
        _compassPortraitViewport.AddChild(_compassPortraitHolder);
        cpSvc.AddChild(_compassPortraitViewport);
        _compassPortraitFrame.AddChild(cpSvc);
        _compassPortraitFrame.AddChild(_compassPortraitRect);
        _compassLabel = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Modulate = ParchmentInk,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_compassLabel, font, 14);
        compassRow.AddChild(_compassPortraitFrame);
        compassRow.AddChild(_compassLabel);
        _compassPanel.AddChild(compassRow);
        AddChild(_compassPanel);
        RefreshEcnHud();

        BuildPrologueSelectOverlay(font);
        _fadeRect = new ColorRect
        {
            AnchorRight = 1,
            AnchorBottom = 1,
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_fadeRect);
        _screenSaverRect = new ColorRect
        {
            Name = "ScreenSaverDimmer",
            Color = new Color(0f, 0f, 0f, 0.55f),
            AnchorLeft = 0f, AnchorTop = 0f, AnchorRight = 1f, AnchorBottom = 1f,
            Visible = false,
            ZIndex = 90,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_screenSaverRect);

        Control BuildRetailWindowTab(string nodeName, string caption, out Label titleLabel)
        {
            var tabHolder = new Control
            {
                CustomMinimumSize = new Vector2(180f, 26f),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            ImageTexture? tabTex = _content.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.WindowTabRect, Wild3SysArchive.WindowChromeClut, true);
            if (tabTex is not null)
            {
                tabHolder.AddChild(new TextureRect
                {
                    Name = nodeName,
                    Texture = tabTex,
                    Position = Vector2.Zero,
                    Size = new Vector2(180f, 26f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            }
            titleLabel = new Label
            {
                Text = caption,
                Position = new Vector2(12f, 3f),
                Size = new Vector2(150f, 22f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            ApplyFont(titleLabel, _content.CreateGodotFont(Wild3FontFace.Compact16) ?? font, 15);
            titleLabel.AddThemeColorOverride("font_color", DialogueLight);
            tabHolder.AddChild(titleLabel);
            return tabHolder;
        }

        // SCUS_972.03 0x00221D50..0x00221F70: the retail camp Item page's list covers the
        // WHOLE 640 by 448 screen -- the longplay (WA3 part 2, t=3715 s) shows the item list
        // filling the frame, with the camp's tab bar across the top.  The panel therefore
        // spans the screen when the Item page is open.
        _campPanel = CreateWindowPanel(0.0f, 0.0f, 1.0f, 1.0f);
        var campVBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        campVBox.AddThemeConstantOverride("separation", 6);
        // The retail's camp window carries NO title: the longplay (WA3 part 2, t=3711 s and
        // t=5280 s) shows the tab bar across the very top of the screen, with the item list's
        // own Use / Move / Sort row under it.  So the window's title is left out and the tab
        // bar takes the top.
        campVBox.AddChild(BuildRetailWindowTab("RetailCampTab", "Camp - Items", out _campTabLabel));
        // The retail's camp window carries NO title of its own: the longplay (WA3 part 2,
        // t=3711 s and t=5280 s) shows the tab bar across the very top of the screen with the
        // item list's own Use / Move / Sort row under it.  So the window's title is hidden and
        // the tab bar takes the top.
        if (campVBox.GetChild(0) is Control campTitleHolder) campTitleHolder.Visible = false;
        // The retail camp menu's page tab bar is a row of tabs, each a 32 by 32 command icon
        // (the executable's command icon table at 0x00301690) with the active one boxed.  The
        // longplay (WA3 part 2, t=3715 s) shows the Item tab -- a flask -- beside four
        // icon-only tabs: a golden horn, a green swirl, an orange bird and a dark blue
        // constellation.
        _campPageBar = new CampPageBar { CustomMinimumSize = new Vector2(0, 40), MouseFilter = Control.MouseFilterEnum.Ignore };
        _campPageBar.Build(_content, ParchmentGreen, ParchmentInk, font);
        CampPageBarRebuild = () => _campPageBar?.RebuildForCapture();
        campVBox.AddChild(_campPageBar);
        // The retail's camp STATUS page shows the four cards in a two by two grid: the top
        // row's from game y 81 to 257 and the bottom row's from 268 to 445, the left
        // column's from game x 40 to 315 and the right column's from 324 to 600.
        // The retail's camp STATUS page shows the four cards in a two by two grid, and the
        // grid is placed by hand in the game's own coordinates: the left column's cards from
        // game x 40 to 315 and the right column's from 324 to 600, the top row's from game y
        // 81 to 257 and the bottom row's from 268 to 445.
        var portraitStrip = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 2 * 176 + 11),
        };
        portraitStrip.AddThemeConstantOverride("separation", 8);
        // A plain box that holds the STATUS page's cards' gauges.  It is not a container, so
        // the gauges inside it keep the places the retail puts them.
        var campGaugeOverlay = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            // The overlay covers the whole camp window, so the gauges inside it are placed
            // in the window's own coordinates.
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = 0f,
            OffsetBottom = 0f,
            // The overlay is in the camp menu's column, so it takes a row of its own; the
            // cards' grid is inside it and is placed by hand.
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        // The disc's ARM page draws five windows -- one for each member of the party -- at
        // the camp window's offsets 192, 256, 320, 384 and 448 (0x00226B9C..0x00226BD0), so
        // the camp's cards follow the party's size up to five.
        for (int i = 0; i < CampCardCapacity; i++)
        {
            // The retail's cards are two hundred and seventy-five game pixels wide and one
            // hundred and seventy-six tall.
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(275, 176),
            };
            var cardStyle = CreateWindowStyle();
            cardStyle.BorderColor = DrifterAccents[i % DrifterAccents.Length];
            cardStyle.ContentMarginLeft = 8;
            cardStyle.ContentMarginRight = 8;
            cardStyle.ContentMarginTop = 6;
            cardStyle.ContentMarginBottom = 6;
            card.AddThemeStyleboxOverride("panel", cardStyle);
            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 8);
            // The retail's status page's card shows the member's portrait **behind** the
            // numbers, large and pale: the longplay (WA3 part 2, t=5280 s) shows Virginia's
            // face filling the card under the LV, HP and FP lines.
            // The bust fills the card and is faded into it, so it is drawn over the whole
            // card and not in a little box of its own.
            var pRect = new TextureRect
            {
                CustomMinimumSize = new Vector2(54, 54),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Modulate = new Color(1f, 1f, 1f, 0.35f),
            };
            var infoBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var pLabel = new Label { HorizontalAlignment = HorizontalAlignment.Left };
            ApplyFont(pLabel, font, 14);
            pLabel.AddThemeColorOverride("font_color", ParchmentInk);
            // The camp menu's STATUS page shows each of the member's own numbers, one a line,
            // with the LABEL in green and the VALUE in the panel's own ink: LV, HP, FP, VIT, MTC
            // and NXT, and the CONDITION under them (WA3 part 2, t=5280 s).
            var statusGrid = new GridContainer { Columns = 2 };
            statusGrid.AddThemeConstantOverride("h_separation", 8);
            statusGrid.AddThemeConstantOverride("v_separation", 0);
            var statusLabels = new Label[6];
            var statusValues = new Label[6];
            // The retail's own words, read from the executable's string block at 0x004DAD98:
            // LV, HP, FP, VIT, MTC and NXT.
            IReadOnlyList<string> statusKeys200 = _content.Executable?.CampStatusLabels ?? [];
            string[] statusKeys = ["LV", "HP", "FP", "VIT", "MTC", "NXT"];
            for (int k = 0; k < statusKeys.Length; k++)
            {
                var key = new Label { Text = k < statusKeys200.Count ? statusKeys200[k] : statusKeys[k] };
                ApplyFont(key, font, 14);
                key.AddThemeColorOverride("font_color", ParchmentGreen);
                var value = new Label { Text = string.Empty };
                ApplyFont(value, font, 14);
                value.AddThemeColorOverride("font_color", ParchmentInk);
                statusGrid.AddChild(key);
                statusGrid.AddChild(value);
                statusLabels[k] = key;
                statusValues[k] = value;
            }
            var statusName = new Label { Text = string.Empty };
            ApplyFont(statusName, font, 14);
            statusName.AddThemeColorOverride("font_color", ParchmentInk);
            var statusCondition = new Label { Text = string.Empty };
            ApplyFont(statusCondition, font, 14);
            statusCondition.AddThemeColorOverride("font_color", ParchmentGreen);
            infoBox.AddChild(pLabel);
            infoBox.AddChild(statusGrid);
            infoBox.AddChild(statusName);
            infoBox.AddChild(statusCondition);
            // The camp STATUS page's card carries two gauges on its right: a **segmented bar**
            // for the force points and a **solid bar** for the vitality.  The longplay (WA3
            // part 2, t=5280 s) shows them: the blue segmented one at game x 234 to 303 and
            // y 169, and the orange one below it.
            var hpBar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                Value = 100,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 10),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            hpBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.24f, 0.84f, 0.36f) });
            hpBar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.14f, 0.14f, 0.22f) });
            infoBox.AddChild(hpBar);
            hbox.AddChild(infoBox);
            card.AddChild(hbox);
            // The portrait sits behind the numbers, so it is added after the box and moved
            // to the back.
            card.AddChild(pRect);
            card.MoveChild(pRect, 0);
            pRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            pRect.OffsetLeft = 0f;
            pRect.OffsetRight = 0f;
            pRect.OffsetTop = 0f;
            pRect.OffsetBottom = 0f;
            pRect.StretchMode = TextureRect.StretchModeEnum.Scale;
            portraitStrip.AddChild(card);
            _campCards[i] = card;
            _campCardPortraits[i] = pRect;
            _campCardLabels[i] = pLabel;
            _campCardHpBars[i] = hpBar;
            _campCardStatusValues[i] = statusValues;
            _campCardStatusGrid[i] = statusGrid;
            _campCardStatusName[i] = statusName;
            _campCardStatusCondition[i] = statusCondition;
            // The card's three gauges: the force points' segmented bar, the material count's
            // segmented bar and the vitality's solid bar.  The longplay (WA3 part 2, t=5280 s)
            // shows them in a dark frame at the card's right, at game x 208 to 299, with the
            // force points' at game y 139 to 150, the material's at 154 to 165 and the
            // vitality's at 164 to 176.
            for (int g = 0; g < 3; g++)
            {
                // The retail's card gauges: the **force points'** bar is blue and shows the
                // filled part at the left with the rest dark, the **material count's** bar is
                // orange and split into **four** segments with dark gaps, and the **vitality's**
                // bar is orange and solid.  The longplay (WA3 part 2, t=5280 s) shows all
                // three in a dark frame.
                // The gauge is a **frame** with the bar's own fill inside it, and the
                // material count's bar is split into **four** segments with dark gaps
                // between them, as the longplay shows.
                var gauge = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
                var frame = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
                frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.16f, 0.14f, 0.12f),
                    BorderColor = new Color(0.30f, 0.22f, 0.14f),
                    BorderWidthLeft = 2,
                    BorderWidthRight = 2,
                    BorderWidthTop = 2,
                    BorderWidthBottom = 2,
                });
                gauge.AddChild(frame);
                // The force points' bar is a pale blue at the left fading into the dark
                // teal of the empty part, and the vitality's bar is an orange that fades
                // from dark at the left to pale at the right.
                var fill = new TextureRect
                {
                    Texture = g == 0 ? BuildForceBarGradient() : BuildVitalityBarGradient(),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                gauge.AddChild(fill);
                // The gauge is placed by hand, so it is a child of the camp panel rather
                // than of the card -- a panel container would lay it out.
                gauge.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
                // The gauges live in the camp menu's plain box, not in its own column, so
                // that the column's layout does not move them, and they are drawn on their
                // own so that the window's own transform does not move them either.
                // Each card holds its own three gauges in a plain box, so they sit with the
                // card wherever the camp menu puts it.
                var cardGaugeBox = new Control
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    AnchorLeft = 0f,
                    AnchorRight = 1f,
                    AnchorTop = 0f,
                    AnchorBottom = 1f,
                    OffsetLeft = 0f,
                    OffsetRight = 0f,
                    OffsetTop = 0f,
                    OffsetBottom = 0f,
                };
                card.AddChild(cardGaugeBox);
                cardGaugeBox.AddChild(gauge);
                _campCardGaugeBoxes[i] = cardGaugeBox;
                _campCardGauges[i][g] = gauge;
                _campCardGaugeFills[i][g] = fill;
            }
        }
        HBoxContainer BuildRetailButtonStrip(params (Wild3ButtonPrompt Button, string Caption)[] hints)
        {
            var bar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            bar.AddThemeConstantOverride("separation", 10);
            foreach ((Wild3ButtonPrompt btn, string caption) in hints)
            {
                if (_content.LoadButtonPromptTexture(btn) is { } bTex)
                {
                    bar.AddChild(new TextureRect
                    {
                        Texture = bTex,
                        CustomMinimumSize = new Vector2(36, 16),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    });
                }
                Label lbl = CreateOverlayLabel(font, 13);
                lbl.Text = caption;
                lbl.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                lbl.Modulate = ParchmentGreen;
                bar.AddChild(lbl);
            }
            return bar;
        }

        _campPortraitStrip = portraitStrip;
        _campGaugeOverlay = campGaugeOverlay;
        // The cards' grid and the gauges are both placed by hand in the game's own
        // coordinates, so they sit in a plain box over the camp window.
        campVBox.AddChild(campGaugeOverlay);
        campGaugeOverlay.AddChild(portraitStrip);

        // The cards' grid is placed by hand in the game's own coordinates, so the camp
        // menu's own column does not lay it out.  This is done **after** the gauges have
        // been moved, because a top level node is no longer a child of the overlay.
        portraitStrip.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        portraitStrip.SetAsTopLevel(true);

        // The grid lays its own rows out, so it sits in a plain Control that the camp box
        // only gives a size to -- a Container would take the rows' positions over.
        var campItemGridHolder = new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 20 * 15),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _campItemGrid = new CampItemGrid
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _campItemGrid.Build(font, ParchmentInk);
        // SCUS_972.03 0x00221FE0..0x00222058: the retail camp Item submenu's tab row reads
        // Use, Move and Sort (0x002E3390[1..3]), drawn at sixteen, sixty-four and one
        // hundred and twenty-eight pixels across.
        _campItemGrid.BuildTabs(font, ParchmentInk, _content.Executable?.CampItemMenuLabels is { } campLbls169 && campLbls169.Count >= 4
            ? [campLbls169[1], campLbls169[2], campLbls169[3]]
            : ["Use", "Move", "Sort"]);
        // SCUS_972.03 0x002223C8..0x002223BC: the camp Item page carries a SECOND row of tabs
        // of its own, the Sort submenu's entries, read from the second camp label table at
        // 0x002E339C (Sort, Consumables, Gear, Event Items, Skill).
        _campItemGrid.BuildSortTabs(font, ParchmentInk, _content.Executable?.CampItemPageLabels is { } campPageLbls189 && campPageLbls189.Count >= 5
            ? [.. campPageLbls189.Take(5)]
            : ["Sort", "Consumables", "Gear", "Event Items", "Skill"]);
        // The retail's camp Item list has a thin rule between its columns.
        _campItemGrid.BuildColumnRules();
        _campItemGrid.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        campItemGridHolder.AddChild(_campItemGrid);
        campVBox.AddChild(campItemGridHolder);
        // The camp's GARDEN page: the gardening menu and the garden's four by four grid of
        // plots, which the disc draws in a window of its own rather than the party's cards.
        _campGardenGrid = new CampGardenGrid { MouseFilter = Control.MouseFilterEnum.Ignore };
        _campGardenGrid.Build(font, _content);
        campVBox.AddChild(_campGardenGrid);
        // The grid is placed in the game's own coordinates, so it is drawn on its own over the
        // camp window rather than in the window's column.
        _campGardenGrid.SetAsTopLevel(true);
        // The camp's SYSTEM page: the System window with the disc's own nine settings, which
        // the disc draws at game x 92 and y 144.
        _campSystemWindow = new CampSystemWindow { MouseFilter = Control.MouseFilterEnum.Ignore };
        _campSystemWindow.Build(font);
        campVBox.AddChild(_campSystemWindow);
        _campSystemWindow.SetAsTopLevel(true);
        _campLabel = CreateOverlayLabel(font, 16);
        // The camp's debug text is a list of lines, and wrapping them cuts the first word
        // of a line off, so they are not wrapped.
        _campLabel.AutowrapMode = TextServer.AutowrapMode.Off;
        campVBox.AddChild(_campLabel);
        _campButtonStrip = BuildRetailButtonStrip(
            (Wild3ButtonPrompt.Circle, "Confirm"),
            (Wild3ButtonPrompt.Cross, "Back"),
            (Wild3ButtonPrompt.L1, "Prev"),
            (Wild3ButtonPrompt.R1, "Next"),
            (Wild3ButtonPrompt.Triangle, "Close"));
        campVBox.AddChild(_campButtonStrip);
        _campPanel.AddChild(campVBox);
        AddChild(_campPanel);

        _shopPanel = CreateWindowPanel(0.10f, 0.10f, 0.90f, 0.86f);
        var shopVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        shopVBox.AddThemeConstantOverride("separation", 6);
        shopVBox.AddChild(BuildRetailWindowTab("RetailShopTab", "Town Shop", out _shopTabLabel));
        _shopLabel = CreateOverlayLabel(font, 17);
        shopVBox.AddChild(_shopLabel);
        shopVBox.AddChild(BuildRetailButtonStrip(
            (Wild3ButtonPrompt.Circle, "Buy"),
            (Wild3ButtonPrompt.Square, "Sell"),
            (Wild3ButtonPrompt.R1, "Buy x5"),
            (Wild3ButtonPrompt.L1, "Sell x5"),
            (Wild3ButtonPrompt.Triangle, "Close")));
        _shopPanel.AddChild(shopVBox);
        AddChild(_shopPanel);

        _subsystemPanel = CreateWindowPanel(0.08f, 0.08f, 0.92f, 0.88f);
        var subVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        subVBox.AddThemeConstantOverride("separation", 6);
        subVBox.AddChild(BuildRetailWindowTab("RetailSubsystemTab", "System", out _subsystemTabLabel));
        _subsystemLabel = CreateOverlayLabel(font, 16);
        subVBox.AddChild(_subsystemLabel);
        subVBox.AddChild(BuildRetailButtonStrip(
            (Wild3ButtonPrompt.Circle, "Confirm"),
            (Wild3ButtonPrompt.Cross, "Back"),
            (Wild3ButtonPrompt.L1, "Prev"),
            (Wild3ButtonPrompt.R1, "Next"),
            (Wild3ButtonPrompt.Triangle, "Close")));
        _subsystemPanel.AddChild(subVBox);
        AddChild(_subsystemPanel);

        // The retail's world map is a FULL SCREEN window: the longplay (WA3 part 2, t=3729 s)
        // shows the map's art filling the screen with the region list on the right and its
        // own row across the top.
        // The world map is a window over the field, so it is drawn at the camp menu's own
        // height above it.
        _worldMapPanel = CreateWindowPanel(0.0f, 0.0f, 1.0f, 1.0f);
        _worldMapPanel.ZIndex = 90;
        var wmVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        wmVBox.AddThemeConstantOverride("separation", 6);
        wmVBox.AddChild(BuildRetailWindowTab("RetailWorldMapTab", "World Map", out _));
        // The retail's world map is opened FROM the camp menu, so the camp's own tab bar is
        // still at the top of the screen: the longplay (WA3 part 2, t=3729 s) shows the camp
        // bar's flask at the top right with the map's own row under it.
        _worldMapCampBar = new CampPageBar { CustomMinimumSize = new Vector2(0, 40), MouseFilter = Control.MouseFilterEnum.Ignore };
        _worldMapCampBar.Build(_content, ParchmentGreen, ParchmentInk, font);
        wmVBox.AddChild(_worldMapCampBar);
        // The retail's world map carries a row of its own under the camp tab bar: the **star icon**
        // and the word "Warp Star" with the number the player holds.  The longplay (WA3 part 2,
        // t=3729 s) shows it as a gold five pointed star -- the inline UI icon 155 -- with its
        // ink at game x 225 to 237 and y 64 to 80, and the count beside it.  The retail's other
        // two bars, the radar's and the completion's, are the repo's own, so they go.
        // The row is placed by hand in the game's own coordinates: the star at game x 208
        // and y 44, the words at 225 and the count at 402.
        // The row is a panel of its own: the retail's world map's top row is a tan band with
        // a dark line under it at game y 70 and a dotted one at 76 and 80.
        var wmBarRow = new Panel
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = 0f,
            OffsetBottom = 0f,
        };
        wmBarRow.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.62f, 0.54f, 0.34f),
            BorderColor = new Color(0.28f, 0.23f, 0.14f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
        });
        _worldMapWarpStarIcon = new TextureRect
        {
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        wmBarRow.AddChild(_worldMapWarpStarIcon);
        var warpTag = new Label { Text = "Warp Star", Modulate = ParchmentInk };
        _worldMapWarpStarTag = warpTag;
        ApplyFont(warpTag, font, 14);
        warpTag.MouseFilter = Control.MouseFilterEnum.Ignore;
        _worldMapWarpStarCount = new Label { Text = "0", Modulate = ParchmentInk };
        ApplyFont(_worldMapWarpStarCount, font, 14);
        _worldMapWarpStarCount.MouseFilter = Control.MouseFilterEnum.Ignore;
        wmBarRow.AddChild(warpTag);
        wmBarRow.AddChild(_worldMapWarpStarCount);
        wmVBox.AddChild(wmBarRow);
        // The row is placed in the game's own coordinates, so it is drawn on its own.
        wmBarRow.SetAsTopLevel(true);
        _worldMapLabel = CreateOverlayLabel(font, 16);
        wmVBox.AddChild(_worldMapLabel);
        // The retail world map's region list (SCUS_972.03 0x0029ED60..0x0029EDEC): the names twenty
        // pixels apart in the RIGHT PANEL's own coordinates, the chosen one in a lighter box.
        //
        // The retail's world map window is four 64-byte windows -- the frame at +0, the map's base
        // picture slot at +64, the overlay slot at +128 and this region panel at +192 (the
        // 'jal 0x11D370' calls at 0x0029EBC0, 0x0029EB6C, 0x0029EB78 and 0x0029EE34) -- and the
        // names are drawn inside the panel's own frame, not the screen's.
        //
        // The longplay's world map (WA3 part 2, t=3729 s) measures that panel: its frame border at
        // game x 355 to 356 and its top border at game y 90 to 94, with the chosen region's
        // lighter box from game x 363 to 552 and its top edge at game y 93, so the box's left edge
        // is the panel's border plus eight game pixels and the first name's top is the panel's
        // border plus four.
        _worldMapRegions = new WorldMapRegionList
        {
            Position = new Vector2(WorldMapRegionList.PanelX, WorldMapRegionList.PanelY),
            Size = new Vector2(640, 448),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            // The list is a top-level sibling of the world map's window, so it is drawn
            // above it.
            ZIndex = 91,
        };
        _worldMapRegions.Build(font, ParchmentInk, ParchmentGreen);
        wmVBox.AddChild(BuildRetailButtonStrip(
            (Wild3ButtonPrompt.Circle, "Teleport"),
            (Wild3ButtonPrompt.Square, "Overworld"),
            (Wild3ButtonPrompt.L1, "Ride"),
            (Wild3ButtonPrompt.L2, "Radar"),
            (Wild3ButtonPrompt.R2, "Close")));
        _worldMapPanel.AddChild(wmVBox);
        AddChild(_worldMapPanel);
        // The region list is drawn in the game screen's own coordinates, so it hangs off the screen
        // rather than off the world map panel (which covers only the middle of it): the retail
        // draws the names inside the world map window's fourth frame -- the right panel -- and that
        // panel's border sits at game x 355 and game y 90.
        AddChild(_worldMapRegions!);

        _chapterCard = CreateWindowPanel(0.24f, 0.020f, 0.76f, 0.125f, ignoreMouse: true);
        _chapterCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = Color.Color8(38, 24, 8, 228),
            BorderColor = Color.Color8(224, 188, 92),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 14, ContentMarginTop = 8, ContentMarginRight = 14, ContentMarginBottom = 8,
        });
        var chapterBox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        chapterBox.AddThemeConstantOverride("separation", 6);
        _chapterCardHeading = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1f, 0.88f, 0.40f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_chapterCardHeading, font, 24);
        _chapterCardHeading.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.04f, 0.02f));
        _chapterCardHeading.AddThemeConstantOverride("outline_size", 4);
        chapterBox.AddChild(_chapterCardHeading);

        chapterBox.AddChild(new ColorRect
        {
            Color = new Color(0.95f, 0.78f, 0.34f, 0.85f),
            CustomMinimumSize = new Vector2(0f, 2f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        _chapterCardLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.95f, 0.96f, 1.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_chapterCardLabel, font, 17);
        chapterBox.AddChild(_chapterCardLabel);

        _chapterCard.AddChild(chapterBox);
        AddChild(_chapterCard);



        _puzzlePanel = CreateWindowPanel(0.20f, 0.14f, 0.80f, 0.82f);
        var puzVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        puzVBox.AddThemeConstantOverride("separation", 6);
        puzVBox.AddChild(BuildRetailWindowTab("RetailPuzzleTab", "Millennium Puzzle", out _));
        _puzzleLabel = CreateOverlayLabel(font, 17);
        puzVBox.AddChild(_puzzleLabel);
        puzVBox.AddChild(BuildRetailButtonStrip(
            (Wild3ButtonPrompt.Circle, "Push"),
            (Wild3ButtonPrompt.Square, "Undo"),
            (Wild3ButtonPrompt.R1, "Reset"),
            (Wild3ButtonPrompt.Triangle, "Close")));
        _puzzlePanel.AddChild(puzVBox);
        AddChild(_puzzlePanel);
    }

    private static readonly Color[] DrifterAccents =
    [
        new(0.95f, 0.42f, 0.52f), new(0.96f, 0.72f, 0.28f),
        new(0.45f, 0.72f, 0.96f), new(0.38f, 0.88f, 0.62f),
    ];
    private static readonly string[] ShopNames = ["General Store", "Black Market", "Gear Shop", "Remedy Shop"];
    /// <summary>
    /// The retail camp menu's page tabs.  The longplay (WA3 part 2, t=3715 s) shows the camp
    /// tab bar as the <c>Item</c> tab plus four icon-only tabs -- a horn (ARM), a green swirl
    /// (Garden), a bird (Mediums) and a star field (System/Save) -- so the camp menu has five
    /// pages, not four.  The world map is the fifth, reached from the camp's Item page.
    /// </summary>
    private static readonly string[] CampTabNames = ["1:ITEMS", "2:STATUS", "3:ARM & MEDIUMS", "4:GARDEN & QUESTS", "5:SYSTEM & SAVE", "6:WORLD MAP"];
    private static readonly string[] CompassDirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    /// <summary>
    /// The world map's row's star icon: the inline UI icon **155**, the gold five pointed star.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3729 s) shows the retail's world map carrying a row of its own
    /// under the camp tab bar: the star and the word "Warp Star" with the number the player holds.
    /// The star is a gold five pointed outline, and the inline UI icon table at
    /// <c>0x0030B690</c> holds it at 155.
    /// </remarks>
    public const int WorldMapWarpStarIcon = 155;

    /// <summary>
    /// Places the retail world map's own top row in the game's own coordinates.
    /// </summary>
    private void LayoutWorldMapBarRow()
    {
        if (_worldMapWarpStarIcon is null) return;
        if (GetViewport() is not { } viewport) return;
        float scale = viewport.GetVisibleRect().Size.Y / 448f;
        if (scale <= 0.05f) return;
        float screenLeft = (viewport.GetVisibleRect().Size.X / scale - 640f) / 2f;
        if (_worldMapWarpStarIcon.GetParent() is not Control row) return;
        Vector2 origin = row.GetGlobalRect().Position;
        // The row is a child of the world map window's own column, so its places are
        // measured from the window's top, which the panel's own origin gives.
        // The row is a child of the world map window's own column, which puts it below the
        // window's own tab, so the places inside it are measured from there.
        float windowTop = 0f;
        if (_worldMapPanel is { } wmPanel && wmPanel.GetChild(0) is Control wmBox)
            windowTop = wmBox.Position.Y / scale;
        if (row is Control rowControl)
        {
            // The row sits under the camp tab bar, which the retail keeps at the top of the
            // world map too.  It is placed in the game's own coordinates, like the region
            // list, so it lands where the retail puts it rather than where the window's
            // column happens to begin.
            // The row is placed under the camp tab bar, which the retail keeps at the top
            // of the world map too, so it goes below the bar's own height.
            float campBarHeight = _worldMapCampBar?.Size.Y ?? 0f;
            rowControl.Position = new Vector2(screenLeft * scale, campBarHeight + WorldMapBarTop * scale);
            rowControl.Size = new Vector2(640f * scale, (WorldMapBarBottom - WorldMapBarTop) * scale);
        }
        if (_worldMapWarpStarIcon is { } star)
        {
            star.Position = new Vector2(
                WorldMapBarStarX * scale,
                (WorldMapBarStarY - WorldMapBarTop) * scale);
            star.Size = new Vector2(16f * scale, 16f * scale);
        }
        if (_worldMapWarpStarTag is { } tag)
        {
            tag.Position = new Vector2(
                WorldMapBarTextX * scale,
                (WorldMapBarStarY + 3f - WorldMapBarTop) * scale);
        }
        if (_worldMapWarpStarCount is { } count)
        {
            count.Position = new Vector2(
                WorldMapBarCountX * scale,
                (WorldMapBarStarY + 2f - WorldMapBarTop) * scale);
        }
    }

    /// <summary>
    /// The retail world map's own top row, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3729 s) shows the world map as a full screen window with
    /// a row of its own across the top: the **gold five pointed star** at game x 208 to 222
    /// and y 44 to 64, the words **"Warp Star"** at game x 225 to 316 and y 47 to 62, and
    /// the number the player holds at game x 402 to 425 and y 46 to 62.
    /// </remarks>
    public const float WorldMapBarStarX = 208f;
    public const float WorldMapBarStarY = 44f;
    public const float WorldMapBarTextX = 225f;
    public const float WorldMapBarCountX = 402f;
    public const float WorldMapBarTop = 40f;
    public const float WorldMapBarBottom = 71f;

    private static PanelContainer CreateWindowPanel(
        float left, float top, float right, float bottom,
        bool visible = false, bool ignoreMouse = false)
    {
        var panel = new PanelContainer
        {
            Visible = visible,
            AnchorLeft = left,
            AnchorRight = right,
            AnchorTop = top,
            AnchorBottom = bottom,
            MouseFilter = ignoreMouse ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop,
        };
        panel.AddThemeStyleboxOverride("panel", CreateWindowStyle());
        return panel;
    }

    private static void ApplyFont(Label label, Font? font, int fontSize)
    {
        if (font is not null) label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
    }

    private static Label CreateOverlayLabel(Font? font, int fontSize)
    {
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        ApplyFont(label, font, fontSize);
        label.AddThemeColorOverride("font_color", ParchmentInk);
        return label;
    }

    private static StandardMaterial3D CreateEmissiveMaterial(
        Color albedo, Color emission, float energy,
        bool alpha = false, bool doubleSided = false) => new()
    {
        AlbedoColor = albedo,
        EmissionEnabled = true,
        Emission = emission,
        EmissionEnergyMultiplier = energy,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = alpha ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
    };

    /// <summary>Creates a Wild Arms 3 cel-shaded 2-tone Toon material with an inverted-hull black ink outline pass.</summary>
    private static StandardMaterial3D CreateCelMaterial(Color albedo, float outlineThickness = 0.45f)
    {
        var outline = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.06f, 0.04f, 0.05f),
            CullMode = BaseMaterial3D.CullModeEnum.Front,
            Grow = true,
            GrowAmount = outlineThickness,
        };
        return new StandardMaterial3D
        {
            AlbedoColor = albedo,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Toon,
            Roughness = 0.85f,
            NextPass = outline,
        };
    }

    /// <summary>Displays a cinematic Wild Arms 3 Prologue / Chapter Title Card that fades out automatically.</summary>
    public void ShowChapterTitleCard(string heading, string subtitle, float durationSeconds = 2.8f)
    {
        if (_chapterCard is null || _chapterCardLabel is null) return;
        if (_chapterCardHeading is not null)
        {
            _chapterCardHeading.Text = heading;
            _chapterCardLabel.Text = subtitle;
        }
        else
        {
            _chapterCardLabel.Text = $"{heading}\n{subtitle}";
        }
        _chapterCard.Modulate = Colors.White;
        _chapterCard.Visible = true;
        _chapterCardTimer = durationSeconds;
    }

    /// <summary>
    /// Puts up the question the text asked once its last page is all shown: Yes and No for code 9; otherwise the answers
    /// the page lists, one a line, the chosen one outlined.
    /// </summary>
    private void ShowChoiceMenu(bool yesNo)
    {
        if (_dialoguePanel is null) return;
        if (!yesNo)
        {
            if (_answerOutline is null || !GodotObject.IsInstanceValid(_answerOutline))
            {
                _answerOutline = new Control { Name = "AnswerOutline", Size = AnswerOutline.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
                Color light = new(1f, 0.98f, 0.7f), dark = new(0.34f, 0.29f, 0.11f);
                Vector2 size = AnswerOutline.Size;
                _answerOutline.AddChild(new ColorRect { Color = light, Size = new Vector2(size.X, 2f), MouseFilter = Control.MouseFilterEnum.Ignore });
                _answerOutline.AddChild(new ColorRect { Color = light, Size = new Vector2(2f, size.Y), MouseFilter = Control.MouseFilterEnum.Ignore });
                _answerOutline.AddChild(new ColorRect { Color = dark, Position = new Vector2(0f, size.Y - 2f), Size = new Vector2(size.X, 2f), MouseFilter = Control.MouseFilterEnum.Ignore });
                _answerOutline.AddChild(new ColorRect { Color = dark, Position = new Vector2(size.X - 2f, 0f), Size = new Vector2(2f, size.Y), MouseFilter = Control.MouseFilterEnum.Ignore });
                _dialoguePanel.AddChild(_answerOutline);
            }
            _answerOutline.Visible = true;
            if (_choicePanel is not null) _choicePanel.Visible = false;
            RefreshChoiceMenu();
            return;
        }
        if (_choicePanel is null)
        {
            _choicePanel = new Control { Name = "ChoiceMenu", Size = new Vector2(640f, 448f), MouseFilter = Control.MouseFilterEnum.Ignore };
            var band = new Gradient();
            Color olive = new(0.42f, 0.42f, 0.19f);
            band.SetColor(0, new Color(olive, 0f));
            band.SetColor(1, new Color(olive, 0f));
            band.AddPoint(0.35f, new Color(olive, 0.5f));
            band.AddPoint(0.7f, new Color(olive, 0.5f));
            _choicePanel.AddChild(new TextureRect
            {
                Texture = new GradientTexture2D { Gradient = band, Width = 88, Height = 1 },
                Position = ChoiceBand.Position,
                Size = ChoiceBand.Size,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            _choiceHighlight = new Control { Size = ChoiceBoxSize, MouseFilter = Control.MouseFilterEnum.Ignore };
            Color light = new(0.45f, 0.45f, 0.42f), dark = new(0.08f, 0.08f, 0.06f);
            _choiceHighlight.AddChild(new ColorRect { Color = new Color(0.25f, 0.25f, 0.18f, 0.6f), Size = ChoiceBoxSize, MouseFilter = Control.MouseFilterEnum.Ignore });
            _choiceHighlight.AddChild(new ColorRect { Color = light, Size = new Vector2(ChoiceBoxSize.X, 1f), MouseFilter = Control.MouseFilterEnum.Ignore });
            _choiceHighlight.AddChild(new ColorRect { Color = light, Size = new Vector2(1f, ChoiceBoxSize.Y), MouseFilter = Control.MouseFilterEnum.Ignore });
            _choiceHighlight.AddChild(new ColorRect { Color = dark, Position = new Vector2(0f, ChoiceBoxSize.Y - 1f), Size = new Vector2(ChoiceBoxSize.X, 1f), MouseFilter = Control.MouseFilterEnum.Ignore });
            _choiceHighlight.AddChild(new ColorRect { Color = dark, Position = new Vector2(ChoiceBoxSize.X - 1f, 0f), Size = new Vector2(1f, ChoiceBoxSize.Y), MouseFilter = Control.MouseFilterEnum.Ignore });
            _choicePanel.AddChild(_choiceHighlight);
            GameStrings? words = _content.Executable?.Words;
            string[] answers = words is null ? [] : [words.Require("Yes"), words.Require("No")];
            for (int i = 0; i < answers.Length; i++)
            {
                var word = new Label
                {
                    Text = answers[i],
                    Position = ChoiceWordAt + new Vector2(0f, ChoiceLinePitch * i),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                ApplyFont(word, _choiceFont ??= _content.CreateGodotFont(Wild3FontFace.Compact16), 16);
                word.AddThemeColorOverride("font_color", Colors.White);
                word.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.8f));
                word.AddThemeConstantOverride("shadow_offset_x", 1);
                word.AddThemeConstantOverride("shadow_offset_y", 1);
                _choicePanel.AddChild(word);
            }
            _dialoguePanel.AddChild(_choicePanel);
        }
        _choicePanel.Visible = yesNo;
        RefreshChoiceMenu();
    }

    public int SelectChoice(int delta)
    {
        if (_choiceAnswers == 0) return 0;
        _selectedChoice = ((_selectedChoice + delta) % _choiceAnswers + _choiceAnswers) % _choiceAnswers;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshChoiceMenu();
        return _selectedChoice;
    }

    /// <summary>Gives the chosen answer to the waiting script, which reads it as its accumulator, and lets it go on.</summary>
    public int ConfirmChoice()
    {
        if (_choiceAnswers == 0) return -1;
        int answer = _selectedChoice;
        _choiceAnswers = 0;
        if (_choicePanel is not null) _choicePanel.Visible = false;
        if (_answerOutline is not null) _answerOutline.Visible = false;
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        _eventVm?.AnswerChoice(answer);
        AdvanceEvent();
        return answer;
    }

    private void RefreshChoiceMenu()
    {
        if (_choiceHighlight is not null) _choiceHighlight.Position = ChoiceBoxAt + new Vector2(0f, ChoiceLinePitch * _selectedChoice);
        if (_answerOutline is not null && _dialogueLabel is not null)
            _answerOutline.Position = AnswerOutline.Position + new Vector2(0f, (_dialogueLabel.GetLineHeight() + _dialogueLabel.GetThemeConstant("line_spacing")) * _selectedChoice);
    }

    private void RefreshEcnHud()
    {
        UpdateCompassHud();
        if (_ecnLabel is null) return;
        int idx = _content.World.ActiveLeaderIndex;
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        string ride = _content.World.ActiveTransport != Wild3Transport.Foot ? $" ({_content.World.ActiveTransport})" : "";
        int ecnLimit = _content.World.EncounterGaugeLimit, ecnFilled = Math.Clamp(_content.World.EncounterGauge, 0, ecnLimit);
        string ecnBar = "[" + new string('*', ecnFilled) + new string('-', ecnLimit - ecnFilled) + "]";
        Wild3EncounterTier ecnTier = _content.World.EvaluateEncounterTier(EncounterFormationLevel, _encounterInitiative);
        string baseHud = $"ECN {ecnBar} {ecnFilled}/{ecnLimit}  Migrant Lv{_content.World.EffectiveMigrantLevel}{ride}";
        string extra = _encounterWarningActive ? "" : _toolFeedback;
        _ecnLabel.Text = extra.Length > 0 ? $"{baseHud}\n{extra}" : baseHud;
        if (_field.Actors.TryGetValue("0", out Node3D? pNode)
            && pNode.GetNodeOrNull<Node3D>("DrifterAvatar/EncounterExclamation") is { } exclNode)
        {
            exclNode.Visible = _encounterWarningActive;
            // the longplay's green (the Character Selection's mark) and white "!"; the red is not seen there yet
            if (_encounterWarningActive && exclNode.GetNodeOrNull<Sprite3D>("Mark") is { } mark)
                mark.Modulate = ecnTier == Wild3EncounterTier.GreenFree ? new Color(134 / 255f, 182 / 255f, 146 / 255f)
                    : ecnTier == Wild3EncounterTier.WhiteCancellable ? new Color(1f, 1f, 232 / 255f) // the longplay's "!" peaks at (255, 255, 232) (881.5 s)
                    : new Color(1.0f, 0.24f, 0.20f);
        }
    }

    /// <summary>The formation the standing "!" will fight, drawn when it rises as retail draws it; -1 with none.</summary>
    private int _encounterFormation = -1;
    private Wild3EncounterInitiative _encounterInitiative = Wild3EncounterInitiative.Normal;

    /// <summary>The level of the formation the "!" stands for, 0 with none.</summary>
    public int EncounterFormationLevel => _content.Executable?.FormationLevel(_encounterFormation) ?? 0;
    public Wild3EncounterInitiative EncounterInitiative => _encounterInitiative;
    /// <summary>Most recent special global encounter event flag intercepted by <c>SCUS_972.03 0x001E01F0..0x001E0374</c>, or <c>-1</c>.</summary>
    public int LastSpecialEncounterEventId { get; private set; } = -1;

    private const float OverworldStartPs2X = 13600f;
    private const float OverworldStartPs2Z = 8800f;
    private const float OverworldSceneScale = 0.25f;

    /// <summary>Maps a Godot scene position on the Filgaia Overworld to PS2 world coordinates (<c>0..25600</c>) aligned with the streamed <c>STG/STGOUT.BIN</c> tile <c>(8, 5)</c>.</summary>
    public (float WorldX, float WorldZ) SceneToOverworldPs2Position(Vector3 scenePos)
    {
        float invScale = 1f / OverworldSceneScale;
        float fx = ((OverworldStartPs2X + (scenePos.X - _overworldOrigin.X) * invScale) % 25600f + 25600f) % 25600f;
        float fz = ((OverworldStartPs2Z + (scenePos.Z - _overworldOrigin.Z) * invScale) % 25600f + 25600f) % 25600f;
        return (fx, fz);
    }

    /// <summary>Inverse of <see cref="SceneToOverworldPs2Position"/>: maps Filgaia Overworld PS2 coordinates (<c>0..25600</c>) to Godot scene space.</summary>
    public Vector3 OverworldPs2ToScenePosition(float worldX, float worldZ, float sceneY = 0f) =>
        new(_overworldOrigin.X + (worldX - OverworldStartPs2X) * OverworldSceneScale,
            sceneY,
            _overworldOrigin.Z + (worldZ - OverworldStartPs2Z) * OverworldSceneScale);

    /// <summary>Current Filgaia Overworld PS2 coordinates (<c>0..25600</c>) mapped from the player's live field position.</summary>
    public (float WorldX, float WorldZ) CurrentOverworldPs2Position()
    {
        if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? stepActor))
            return SceneToOverworldPs2Position(stepActor.Position);
        return (OverworldStartPs2X, OverworldStartPs2Z);
    }

    /// <summary>Samples the retail <c>STG/STGOUT.BIN</c> <c>"215"</c> collision walkmesh at the player's current Overworld position.</summary>
    public Wild3OverworldTerrainSample CurrentOverworldTerrainSample
    {
        get
        {
            if (!InOverworld) return Wild3OverworldTerrainSample.Missing;
            (float wx, float wz) = CurrentOverworldPs2Position();
            return _content.SampleOverworldTerrain(wx, wz);
        }
    }

    /// <summary>
    /// Resolves one Filgaia Overworld movement step against the retail <c>STG/STGOUT.BIN</c> <c>"215"</c> walkmesh
    /// (103,158 triangles): enforces Foot/Horse mainland, Sandcraft Sea-of-Sand, and Lombardia flight rules
    /// (<c>SCUS_972.03 0x0013A49C</c> / <c>0x0013B108</c> / <c>0x0013B5F4</c>) and grounds <c>Y</c> onto the real
    /// barycentric 3D terrain elevation with smooth X/Z axis sliding.
    /// </summary>
    public bool TryResolveOverworldStep(Vector3 from, Vector3 to, out Vector3 resolved, out Wild3OverworldTerrainSample sample)
    {
        Wild3Transport transport = _content.World.ActiveTransport;
        float GroundY(Wild3OverworldTerrainSample s, float fallbackY, float ps2X, float ps2Z)
        {
            if (!s.Valid || !_overworldBaseYInitialized) return fallbackY;
            float surfY = _overworldTerrainBaseY + (-s.Ps2Y) * OverworldSceneScale;
            if (transport != Wild3Transport.Lombardia) return surfY;
            // SCUS_972.03 0x001399DC..0x00139AC4: Lombardia flight floor (-20u normal, -100u over Demondor Pillar box X=[3800..5200], Z=[18300..19700]).
            float minAltPs2 = -Wild3World.ClampRetailLombardiaAltitudePs2Y(ps2X, ps2Z, 0f);
            float minSceneAlt = _overworldTerrainBaseY + minAltPs2 * OverworldSceneScale;
            return MathF.Max(MathF.Max(surfY + 14f, _overworldOrigin.Y + 8f), minSceneAlt);
        }
        bool TryCandidate(Vector3 cand, out Vector3 okPos, out Wild3OverworldTerrainSample okSample)
        {
            (float cx, float cz) = SceneToOverworldPs2Position(cand);
            okSample = _content.SampleOverworldTerrain(cx, cz);
            if (!okSample.Valid)
            {
                okPos = cand;
                return true;
            }
            if (!okSample.AllowsTransport(transport))
            {
                okPos = from;
                return false;
            }
            okPos = new Vector3(cand.X, GroundY(okSample, cand.Y, cx, cz), cand.Z);
            return true;
        }
        if (TryCandidate(to, out resolved, out sample)) return true;
        if (TryCandidate(new Vector3(to.X, from.Y, from.Z), out resolved, out sample)) return true;
        if (TryCandidate(new Vector3(from.X, from.Y, to.Z), out resolved, out sample)) return true;
        (float fx, float fz) = SceneToOverworldPs2Position(from);
        sample = _content.SampleOverworldTerrain(fx, fz);
        resolved = from;
        return false;
    }

    /// <summary>Returns whether the active transport can legally disembark/land at the current Overworld position (<c>SCUS_972.03 0x0013A49C</c> / <c>0x0013B108</c> / <c>0x00139D04</c> &amp; <c>0x002314F0</c>).</summary>
    public bool CanDisembarkOrLandAtCurrentOverworldPosition()
    {
        Wild3Transport transport = _content.World.ActiveTransport;
        if (transport == Wild3Transport.Foot) return true;
        Wild3OverworldTerrainSample s = CurrentOverworldTerrainSample;
        if (s.Valid)
        {
            bool terrainOk = transport switch
            {
                Wild3Transport.Horse => s.CanDisembarkHorse,
                Wild3Transport.Sandcraft => s.CanDisembarkSandcraft,
                Wild3Transport.Lombardia => s.CanLandLombardia,
                _ => true,
            };
            if (!terrainOk) return false;
        }
        if (InOverworld && _eventImage is { } owImg && _eventPoints.Count > 0)
        {
            (float px, float pz) = CurrentOverworldPs2Position();
            var landmarks = new List<(int ActorId, float X, float Z, bool Active, short Flags)>(_eventPoints.Count);
            foreach (Wild3EventPoint pt in _eventPoints)
            {
                if (pt.Entry <= 0 || pt.Entry >= owImg.ActorDefinitions.Count) continue;
                Wild3StageActorDef def = owImg.ActorDefinitions[pt.Entry];
                bool active = def.Flag0 < 0 || (def.Flag0 < _content.World.ValueCount && _content.World[def.Flag0] != 0);
                landmarks.Add((pt.Entry, pt.X, pt.Z, active, def.Flags));
            }
            if (Wild3World.IsOverworldLandingBlockedByLandmark(px, pz, transport, landmarks))
                return false;
        }
        return true;
    }

    /// <summary>Most recent retail Filgaia Overworld vehicle SFX ID played (<c>0x2008</c> takeoff, <c>0x2009</c> land, <c>0x2005</c> horse jump), or <c>-1</c>.</summary>
    public int LastOverworldVehicleSfxId { get; private set; } = -1;
    /// <summary>Most recent retail Lombardia touchdown completion SFX ID (<c>0x200A</c>, <c>SCUS_972.03 0x00139EF8</c>), or <c>-1</c>.</summary>
    public int LastOverworldTouchdownSfxId { get; private set; } = -1;
    private bool _horseJumpActive;
    private float _horseJumpFrame;
    private Vector3 _horseJumpStartPos;
    private Vector3 _horseJumpEndPos;
    private bool _sandcraftEngineLoopActive;
    private bool _lombardiaFlightLoopActive;
    /// <summary>True while riding a Horse through a retail 32-frame Overworld chasm jump arc (<c>SCUS_972.03 0x0013AE60..0x0013B278</c>).</summary>
    public bool IsHorseJumping => _horseJumpActive;
    /// <summary>Current 60Hz frame (<c>0..32</c>) of an active Overworld Horse chasm jump.</summary>
    public float HorseJumpFrame => _horseJumpFrame;
    /// <summary>Total retail Overworld Horse chasm jumps launched in this session.</summary>
    public int LastHorseJumpCount { get; private set; }
    /// <summary>True while the retail Sandcraft cruise engine loop (<c>0x2006</c>, <c>SCUS_972.03 0x0013A5F8</c>) is running.</summary>
    public bool SandcraftEngineLoopActive => _sandcraftEngineLoopActive;
    /// <summary>True while the retail Lombardia flight loop (<c>0x2007</c>, <c>SCUS_972.03 0x00139B80</c>) is running.</summary>
    public bool LombardiaFlightLoopActive => _lombardiaFlightLoopActive;

    /// <summary>Checks whether retail stage/overworld SFX ID <paramref name="sfxId"/> decodes non-null audio against the active stage's banks.</summary>
    public bool HasActiveStageSfx(int sfxId) =>
        _content.ResolveRetailSfxClip(sfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank) is not null;

    private void PlayOverworldVehicleSfx(int sfxId)
    {
        LastOverworldVehicleSfxId = sfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(sfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
    }

    private void ApplyOverworldTransportMountSideEffects(Wild3Transport mounted)
    {
        if (!InOverworld) return;
        if (mounted == Wild3Transport.Lombardia)
            PlayOverworldVehicleSfx(Wild3Executable.LombardiaTakeoffSfxId);
        int firstRideEvent = _content.World.TryTriggerFirstRideTutorialEvent(mounted);
        if (firstRideEvent >= 0)
            _content.World.TriggerRetailCommonEvent(firstRideEvent, StageSlice);
    }

    /// <summary>
    /// Attempts to disembark/dismount/land the active Filgaia Overworld vehicle via <c>Cancel</c> (<c>X</c>)
    /// (<c>SCUS_972.03 0x00139C6C..0x00139DC4</c> Lombardia, <c>0x0013A4C8..0x0013A560</c> Sandcraft, <c>0x0013AFC4..0x0013B1E4</c> Horse):
    /// checks <see cref="CanDisembarkOrLandAtCurrentOverworldPosition"/>; when blocked dispatches retail Common Event
    /// <c>1951</c> (Horse) / <c>1960</c> (Sandcraft) / <c>1963</c> (Lombardia); when allowed parks the vehicle at the
    /// current PS2 coordinates, plays <c>0x2009</c> on Lombardia landing, and switches to <see cref="Wild3Transport.Foot"/>.
    /// </summary>
    public bool TryDisembarkOrLandOverworldTransport()
    {
        if (!InOverworld || _encounterWarningActive) return false;
        Wild3Transport prev = _content.World.ActiveTransport;
        if (prev == Wild3Transport.Foot) return false;
        if (!CanDisembarkOrLandAtCurrentOverworldPosition())
        {
            int blockedEvent = Wild3World.ResolveOverworldDisembarkBlockedEventId(prev);
            if (blockedEvent >= 0)
                _content.World.TriggerRetailCommonEvent(blockedEvent, StageSlice);
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            _toolFeedback = prev == Wild3Transport.Lombardia
                ? "Cannot land Lombardia here."
                : prev == Wild3Transport.Sandcraft
                    ? "Cannot disembark Sandcraft here."
                    : "Cannot dismount Horse here.";
            _toolFeedbackTimer = 2.0f;
            RefreshEcnHud();
            return false;
        }
        (float wx, float wz) = CurrentOverworldPs2Position();
        _content.World.SetParkedOverworldVehiclePosition(prev, wx, wz);
        _sandcraftEngineLoopActive = false;
        _lombardiaFlightLoopActive = false;
        _horseJumpActive = false;
        _horseJumpFrame = 0f;
        if (prev == Wild3Transport.Lombardia)
        {
            // SCUS_972.03 0x00139DA8 (0x2009 descent) & 0x00139EF8 (0x200A touchdown completion).
            PlayOverworldVehicleSfx(Wild3Executable.LombardiaLandSfxId);
            LastOverworldTouchdownSfxId = Wild3Executable.LombardiaTouchdownSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.LombardiaTouchdownSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }
        _content.World.SetTransport(Wild3Transport.Foot);
        SyncFieldTransportVisual();
        PlayOverworldTransportBgm(Wild3Transport.Foot);
        RefreshEcnHud();
        return true;
    }

    /// <summary>
    /// Boards the nearest parked Filgaia Overworld vehicle within <paramref name="maxDistance"/> PS2 units when on Foot,
    /// firing retail Lombardia takeoff SFX (<c>0x2008</c>) and first-ride Horse/Sandcraft tutorial events (<c>1989</c>/<c>1990</c>).
    /// </summary>
    public bool TryBoardNearbyParkedOverworldVehicle(float maxDistance = 90f)
    {
        if (!InOverworld || _content.World.ActiveTransport != Wild3Transport.Foot) return false;
        (float wx, float wz) = CurrentOverworldPs2Position();
        Wild3Transport nearby = _content.World.FindNearbyParkedOverworldVehicle(wx, wz, maxDistance);
        if (nearby == Wild3Transport.Foot) return false;
        // SCUS_972.03 0x00178284..0x001782B0 -> 0x0018D1C0: boarding Sandcraft requires all 4 active Drifters; otherwise fires Common Event 1959 (0x7A7).
        if (nearby == Wild3Transport.Sandcraft && _content.World.ActivePartySlotCount != 4)
        {
            _content.World.TriggerRetailCommonEvent(Wild3World.OverworldSandcraftNeedsFullPartyEventId, StageSlice);
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            _toolFeedback = "All four party members are required to board the Sandcraft.";
            _toolFeedbackTimer = 2.0f;
            RefreshEcnHud();
            return false;
        }
        if (!_content.World.SetTransport(nearby)) return false;
        SyncFieldTransportVisual();
        ApplyOverworldTransportMountSideEffects(nearby);
        PlayOverworldTransportBgm(nearby);
        RefreshEcnHud();
        return true;
    }

    /// <summary>
    /// Checks retail flying Lombardia body-contact repel against Overworld Actor 50 (Demondor Pillar barrier,
    /// <c>SCUS_972.03 0x00139B90..0x00139C68</c>): active when <c>Flag[123] != 0 &amp;&amp; Flag[1908] == 0</c> and horizontal
    /// &amp; vertical distances to Actor 50 are each <c>&lt; 100.0f</c> PS2 units; triggers <c>0x230DE0(0, -1, 1)</c> knockback &amp; <c>0x4009</c> SFX.
    /// </summary>
    public bool CheckLombardiaOverworldBarrierContact()
    {
        if (!InOverworld || _content.World.ActiveTransport != Wild3Transport.Lombardia) return false;
        if (123 >= _content.World.ValueCount || _content.World[123] == 0) return false;
        if (1908 < _content.World.ValueCount && _content.World[1908] != 0) return false;
        if (_fieldHazardInvulnTimer > 0f) return false;
        (float px, float pz) = CurrentOverworldPs2Position();
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry != 50) continue;
            float dx = px - pt.X;
            float dz = pz - pt.Z;
            if (dx * dx + dz * dz < 100f * 100f)
            {
                TriggerRetailFieldHazard(hpPercent: 0, knockbackDir: -1, forceReapply: true);
                return true;
            }
        }
        return false;
    }

    /// <summary>Active Slice 204 Block 4 Filgaia Overworld encounter region (<c>1..51</c>), or <c>-1</c> outside the Overworld.</summary>
    public int ActiveOverworldEncounterRegion
    {
        get
        {
            if (!InOverworld || _map is null) return -1;
            (float fx, float fz) = CurrentOverworldPs2Position();
            return _map.ResolveOverworldEncounterRegion(fx, fz, _content.World.ActiveTransport);
        }
    }

    private float _encounterCancelBannerTimer;
    /// <summary>True while the retail <c>SYS[1]</c> <c>CANCELLED!!</c> Migrant Cancel sprite is displayed over the player.</summary>
    public bool EncounterCancelBannerActive => _encounterCancelBannerTimer > 0f;

    /// <summary>Most recent retail encounter warning (<c>0x800E</c>) or cancel (<c>0x800F</c>) SFX ID routed via <c>AudioDirector</c>.</summary>
    public int LastEncounterSfxId { get; private set; } = -1;
    /// <summary>Most recent retail encounter cancel rejection notice (<c>SCUS_972.03 BattleCombatMessages[23]</c>: <c>Insufficient MTC!</c>).</summary>
    public string LastEncounterNotice { get; private set; } = "";

    /// <summary>Cancels the standing "!": free when green, the shortfall off the gauge when white, not when red.</summary>
    public bool TryCancelEncounter()
    {
        if (!_encounterWarningActive) return false;
        if (!_content.World.TryCancelEncounter(EncounterFormationLevel, _encounterInitiative))
        {
            LastEncounterNotice = _content.Executable is { BattleCombatMessages.Count: > 23 } && _content.Executable.BattleCombatMessages[23].Length > 0
                ? _content.Executable.BattleCombatMessages[23]
                : "Insufficient MTC!";
            LastEncounterSfxId = Wild3Executable.UiErrorSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.UiErrorSfxId));
            return false;
        }
        LastEncounterNotice = "";
        _encounterFormation = -1;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        _encounterCancelPresses = 0;
        // SCUS_972.03 0x001F82E4: cancelling an encounter resets the step-pass accumulator (28294(0x57) = 0).
        _encounterPasses = 0;
        _encounterCancelBannerTimer = 1.25f;
        LastEncounterSfxId = Wild3Executable.EncounterCancelSfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.EncounterCancelSfxId));
        if (_field?.Actors.TryGetValue("0", out Node3D? p) == true
            && p.GetNodeOrNull<Sprite3D>("DrifterAvatar/EncounterCancelledMark") is { } cm)
            cm.Visible = true;
        RefreshEcnHud();
        return true;
    }

    /// <summary>
    /// Cancels a standing ECN <c>"!"</c> warning when an event, menu, or Lombardia takeoff interrupts field traversal
    /// (<c>SCUS_972.03 0x001F7CE0..0x001F7DA4</c>, calling <c>0x001F7BF0</c>), unless both tutorial flags
    /// <c>Flag[2012]</c> and <c>Flag[2017]</c> are set (<c>0x001F7D4C..0x001F7D64</c>).
    /// </summary>
    /// <summary>
    /// Handles an interactive Cancel press during an active <c>[!]</c> Migrant Encounter warning
    /// (<c>SCUS_972.03 0x001F817C..0x001F82F8</c>): Red Forced ignores input; White/Green 1st press sets
    /// the 10-frame (<c>0x0A</c>) cancel confirmation window (<c>0x576E8A = 1</c>); 2nd press (<c>0x576E8A &gt;= 2</c>)
    /// aborts cancellation and immediately enters battle without spending ECN.
    /// </summary>
    public int HandleEncounterWarningCancelPress()
    {
        if (!_encounterWarningActive) return 0;
        Wild3EncounterTier tier = _content.World.EvaluateEncounterTier(EncounterFormationLevel, _encounterInitiative);
        if (tier == Wild3EncounterTier.RedForced) return 0;
        if (_encounterCancelPresses == 0)
        {
            _encounterWarningTimer = 10f / 60f;
            _encounterCancelPresses = 1;
            return 1;
        }
        _encounterCancelPresses = 2;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        RefreshEcnHud();
        StartRandomBattle();
        return 2;
    }

    public bool CancelEncounterWarningOnInterrupt()
    {
        if (!_encounterWarningActive) return false;
        if (_content.World.ShouldPreserveEncounterWarningOnInterrupt) return false;
        _encounterWarningActive = false;
        _encounterFormation = -1;
        _encounterWarningTimer = 0f;
        _encounterCancelPresses = 0;
        _encounterPasses = 0;
        _encounterGauge = 0;
        LastEncounterNotice = "";
        RefreshEcnHud();
        return true;
    }

    /// <summary>
    /// Counts one frame of the player's own movement towards a random battle, as the executable does (0x1F7E40 to
    /// 0x1F8030): a gauge fills by 10 a frame (the executable's amount for an actor whose movement state is 1, taken as
    /// the field's run), and each time it passes the slice's threshold it starts again at 90, one more pass is counted,
    /// and the [!] warning comes when a number drawn below the slice's odds falls under the count. In the Filgaia
    /// Overworld, Slice 204 Block 4 supplies the rate (500, 100), 301 convex quad regions, and transport/flag rules.
    /// </summary>
    public bool RecordFieldStep(float distance, bool isRunning = false)
    {
        if (distance <= 0f || _encounterWarningActive) return _encounterWarningActive;
        // A slice without a field encounter table or in area 0 or 1 brings no random battle.
        Wild3MapSlice? slice = !InOverworld && _map is { } encMap && StageSlice >= 0 && StageSlice < encMap.Slices.Count ? encMap.Slices[StageSlice] : null;
        if (slice is not null && _map!.EncounterArea(slice) <= 1)
            return _encounterWarningActive;
        (int threshold, int odds) = InOverworld
            ? (_map?.OverworldEncounterRate() is { Threshold: > 0, Odds: > 0 } owRate ? owRate : (500, 100))
            : (slice is not null && _map!.EncounterRate(slice) is { Threshold: > 0, Odds: > 0 } rate ? rate : (400, 100));
        _content.World.TotalSteps += (long)Math.Max(1f, distance);
        if (InOverworld && _field is not null && _field.Actors.TryGetValue("0", out Node3D? stepActor))
        {
            (float fx, float fz) = CurrentOverworldPs2Position();
            _content.World.MarkOverworldPositionExplored(fx, fz);
            StreamOverworldTerrainForPosition(stepActor.Position);
        }
        // SCUS_972.03 0x001F7C50..0x001F7CCC: Flag[128] != 0 && Flag[2474] == 0 aborts the encounter tick
        // BEFORE 0x0018EF20 (#47 MTC Recovery) and BEFORE advancing the encounter gauge in both dungeons and Overworld.
        if (_content.World.AreDungeonEncountersSuppressed)
            return _encounterWarningActive;
        (int encStepDelta, int mtcStepDelta) = Wild3World.RetailFieldStepDelta(_content.World.ActiveTransport, isRunning);
        if (mtcStepDelta > 0) _content.World.AdvanceMtcRecoverySteps(mtcStepDelta);
        _encounterGauge += encStepDelta;
        if (_encounterGauge <= threshold) return _encounterWarningActive;
        _encounterGauge = EncounterGaugeRestart;
        _encounterPasses++;
        if (_encounterRandom.Next(odds) < _encounterPasses)
        {
            Wild3EncounterInitiative rolledInit = RollEncounterInitiative();
            int drawn = DrawEncounterFormation(rolledInit);
            if (drawn >= 0)
            {
                _encounterInitiative = rolledInit;
                _encounterFormation = drawn;
                _encounterWarningActive = true;
                // SCUS_972.03 0x001F7FE8 (90 frames = 1.5s for White/Green) & 0x001F80C0 (8 frames for Red Forced "!").
                Wild3EncounterTier warnTier = _content.World.EvaluateEncounterTier(EncounterFormationLevel, rolledInit);
                _encounterWarningTimer = warnTier == Wild3EncounterTier.RedForced ? (8f / 60f) : (90f / 60f);
                _encounterCancelPresses = 0;
                LastEncounterSfxId = Wild3Executable.EncounterWarningSfxId;
                PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.EncounterWarningSfxId));
                // SCUS_972.03 0x00130128..0x00130170: first active ECN "!" sets Flag[2017]=1 and dispatches Common Event 2012.
                int ecnTutEvent = _content.World.TryTriggerFirstEcnWarningTutorialEvent();
                if (ecnTutEvent >= 0) _content.World.TriggerRetailCommonEvent(ecnTutEvent, StageSlice);
                RefreshEcnHud();
            }
            else if (InOverworld && _content.World.ActiveTransport == Wild3Transport.Lombardia)
            {
                // SCUS_972.03 0x001F7FA0..0x001F7FDC: empty Lombardia aerial pool (sentinel 17) resets encounter gauge & passes to 0.
                _encounterGauge = 0;
                _encounterPasses = 0;
            }
        }
        return _encounterWarningActive;
    }

    /// <summary>Cycles the active field lead character (and thus their signature Tool).</summary>
    public int CycleFieldLeader(int delta)
    {
        int leader = _content.World.CycleLeader(delta);
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        SyncFieldAvatarAppearance();
        RefreshEcnHud();
        return leader;
    }

    private int ActiveDrifterIndex()
    {
        if (_content.World.Party.Count == 0) return Math.Clamp(_content.World.ActiveLeaderDrifterId, 0, 3);
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        return Wild3World.ResolveDrifterSlot(_content.World.Party[li], li);
    }

    private void SyncFieldAvatarAppearance()
    {
        if (!_field.Actors.TryGetValue("0", out Node3D? playerNode)) return;
        if (playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is not { } avatar) return;
        int idx = ActiveDrifterIndex();
        foreach (Node child in playerNode.GetChildren())
            if (child is Node3D n3 && child.Name != "DrifterAvatar" && child.Name != "FieldTransportMount3D" && child.Name != "FieldToolEffect3D")
                n3.Visible = false;
        if (_content.World.ActiveTransport == Wild3Transport.Horse
            && playerNode.GetNodeOrNull<MeshInstance3D>("FieldTransportMount3D/RiggedMountMesh") is { } horseMountMi
            && _content.LoadDrifterHorseTexture(idx) is { } leaderSteedTex)
        {
            if (horseMountMi.MaterialOverride is StandardMaterial3D existingSteedMat)
                existingSteedMat.AlbedoTexture = leaderSteedTex;
        }
        if (avatar.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } mi
            && _content.LoadDrifterMesh(idx) is { } drifterMesh)
        {
            mi.Mesh = null;
            mi.Mesh = drifterMesh;
            if (avatar.GetParent() is Node3D pRoot)
                AttachDrifterFacialBlitter(0, idx, pRoot, replaceExisting: true);
            Aabb bounds = drifterMesh.GetAabb();
            float sc = InOverworld ? 0.50f : 1.0f;
            Vector3 center = bounds.Position + bounds.Size * 0.5f;
            mi.Scale = new Vector3(sc, sc, sc);
            mi.Position = new Vector3(-center.X * sc, -bounds.Position.Y * sc, -center.Z * sc);
            ApplySliceCharacterLightTint(mi, isObject: false, drifterCostumeIndex: idx);
        }
        SyncFieldTransportVisual();
    }

    /// <summary>Per-Drifter EX File alternate costume tint applied onto the body surface of <c>RetailDrifterMesh</c> (preserving the live 60Hz facial blitter).</summary>
    internal static Color ExFileCostumeTint(int drifterIndex, bool active) => !active ? Colors.White : drifterIndex switch
    {
        0 => new Color(1.00f, 0.72f, 0.78f, 1f), // Virginia EX crimson-ivory coat
        1 => new Color(0.72f, 0.84f, 1.00f, 1f), // Jet EX midnight-cobalt jacket
        2 => new Color(0.74f, 0.96f, 0.80f, 1f), // Clive EX forest-slate trench
        _ => new Color(0.84f, 0.76f, 1.00f, 1f), // Gallows EX twilight-indigo garb
    };

    /// <summary>
    /// Applies the active slice's retail block 1 light tint (<c>SCUS_972.03</c> <c>0x164DF8</c> for Drifters,
    /// <c>0x1C45B8</c> for NPCs/objects) and optional EX File alternate costume tint to <paramref name="mi"/> via
    /// surface overrides without disturbing live 60Hz facial blitter materials or mutating cached meshes.
    /// </summary>
    private void ApplySliceCharacterLightTint(MeshInstance3D mi, bool isObject = false, int drifterCostumeIndex = -1)
    {
        if (mi.Mesh is not { } mesh) return;
        (float r, float g, float b) = !InOverworld
            ? (isObject
                ? (CurrentStageEnvironment.ObjectTintR, CurrentStageEnvironment.ObjectTintG, CurrentStageEnvironment.ObjectTintB)
                : (CurrentStageEnvironment.CharacterTintR, CurrentStageEnvironment.CharacterTintG, CurrentStageEnvironment.CharacterTintB))
            : (1f, 1f, 1f);
        Color exTint = drifterCostumeIndex >= 0
            ? ExFileCostumeTint(drifterCostumeIndex, _content.World.AlternateCostumesActive)
            : Colors.White;
        int surfCount = mesh.GetSurfaceCount();
        for (int s = 0; s < surfCount; s++)
        {
            Color surfaceEx = s == 0 ? exTint : Colors.White;
            float sr = r * surfaceEx.R, sg = g * surfaceEx.G, sb = b * surfaceEx.B;
            bool neutral = MathF.Abs(sr - 1f) < 0.001f && MathF.Abs(sg - 1f) < 0.001f && MathF.Abs(sb - 1f) < 0.001f;
            if (mi.GetSurfaceOverrideMaterial(s) is StandardMaterial3D existingOv)
            {
                // Preserve live 60Hz facial blitter override textures; only modulate their AlbedoColor.
                existingOv.AlbedoColor = new Color(sr, sg, sb, existingOv.AlbedoColor.A);
                continue;
            }
            if (neutral) continue;
            if (mesh.SurfaceGetMaterial(s) is StandardMaterial3D src
                && src.Duplicate() is StandardMaterial3D tinted)
            {
                tinted.AlbedoColor = new Color(src.AlbedoColor.R * sr, src.AlbedoColor.G * sg, src.AlbedoColor.B * sb, src.AlbedoColor.A);
                mi.SetSurfaceOverrideMaterial(s, tinted);
            }
        }
    }

    private void SyncFieldTransportVisual()
    {
        if (!_field.Actors.TryGetValue("0", out Node3D? playerNode)) return;
        if (playerNode.GetNodeOrNull<Node3D>("FieldTransportMount3D") is { } oldMount) oldMount.QueueFree();
        Wild3Transport mode = _content.World.ActiveTransport;
        if (mode == Wild3Transport.Lombardia)
            _field.SetCameraGeometry(390f, 38f, _overworldCameraYaw, 52f);
        else if (mode == Wild3Transport.Sandcraft)
            _field.SetCameraGeometry(345f, 41f, _overworldCameraYaw, 48f);
        else if (!InOverworld && ApplyFieldCamera()) { }
        else if (!InOverworld && _isDynamicVehicleStage)
            _field.SetCameraGeometry(205f, 52f, MathF.PI + 0.62f, 11f);
        else if (!InOverworld && _hasStaticRoomBounds)
            _field.SetCameraGeometry(Math.Clamp((_roomMaxZ - _roomMinZ) * 0.42f, 102f, 108f), 64f, 0.0f, (_roomMaxY - _roomFloorY) > 260f ? 20f : 16f);
        else if (!InOverworld && StageName.StartsWith("t", StringComparison.OrdinalIgnoreCase))
            _field.SetCameraGeometry(155f, 42f, 0.45f, 34f);
        else if (!InOverworld)
            _field.SetCameraGeometry(115f, 44f, 0.35f, 34f);
        else
            _field.SetCameraGeometry(310f, 44f, _overworldCameraYaw, 45f);

        if (playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is { } avatar)
        {
            avatar.Position = new Vector3(0f, mode == Wild3Transport.Foot ? 0f : (mode == Wild3Transport.Lombardia ? 32f : (mode == Wild3Transport.Sandcraft ? 14f : 12f)), 0f);
            if (avatar.GetNodeOrNull<MeshInstance3D>("DrifterGroundShadow") is { } sh)
                sh.Visible = mode == Wild3Transport.Foot;
        }
        if (mode == Wild3Transport.Foot) return;

        var mount = new Node3D { Name = "FieldTransportMount3D" };
        if (mode == Wild3Transport.Horse)
        {
            ArrayMesh[] horseFrames = _content.LoadStgObjFrames(7);
            if (horseFrames.Length > 0)
            {
                ArrayMesh hm = horseFrames[0];
                Aabb hb = hm.GetAabb();
                float hs = 22f / MathF.Max(1f, hb.Size.Y);
                StandardMaterial3D? steedMat = _content.LoadDrifterHorseTexture(ActiveDrifterIndex()) is { } steedTex
                    ? new StandardMaterial3D
                    {
                        AlbedoTexture = steedTex,
                        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
                        SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
                        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                        TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                        Roughness = 1.0f,
                    }
                    : null;
                mount.AddChild(new MeshInstance3D
                {
                    Name = "RiggedMountMesh",
                    Mesh = hm,
                    Scale = new Vector3(hs, hs, hs),
                    Position = new Vector3(-hb.GetCenter().X * hs, -hb.Position.Y * hs, -hb.GetCenter().Z * hs),
                    MaterialOverride = steedMat,
                });
            }
        }
        else
        {
            int retailId = mode == Wild3Transport.Sandcraft ? 5 : 6;
            mount.Position = new Vector3(0f, mode == Wild3Transport.Lombardia ? 18f : 4f, 0f);
            if (_content.LoadMonsterMesh(retailId) is { } retailMesh)
            {
                Aabb bounds = retailMesh.GetAabb();
                float maxDim = Math.Max(0.1f, Math.Max(bounds.Size.X, Math.Max(bounds.Size.Y, bounds.Size.Z)));
                float scale = (mode == Wild3Transport.Lombardia ? 54f : 42f) / maxDim;
                Vector3 center = bounds.Position + bounds.Size * 0.5f;
                mount.AddChild(new MeshInstance3D
                {
                    Name = mode == Wild3Transport.Lombardia ? "RetailLombardiaMesh" : "RetailSandcraftMesh",
                    Mesh = retailMesh,
                    Scale = new Vector3(scale, scale, scale),
                    Position = new Vector3(-center.X * scale, -bounds.Position.Y * scale, -center.Z * scale),
                });
            }
        }
        playerNode.AddChild(mount);
    }

    private void SpawnFieldToolEffect(Wild3Tool tool)
    {
        _toolAnimTimer = 0.60f;
        if (!_field.Actors.TryGetValue("0", out Node3D? playerNode)) return;
        if (_toolEffect3D is not null && GodotObject.IsInstanceValid(_toolEffect3D)) _toolEffect3D.QueueFree();
        _toolEffect3D = null;
        _toolEffectFrames = null;
        _toolEffectKind = tool;
        ArrayMesh[] frames = _content.LoadFieldToolFrames(tool);
        if (frames.Length == 0) return;
        (float targetSize, Vector3 pos) = tool switch
        {
            Wild3Tool.Tindercrest => (18f, new Vector3(0f, 16f, -24f)),
            Wild3Tool.Boomerang => (22f, new Vector3(0f, 16f, -26f)),
            Wild3Tool.Bombs => (16f, new Vector3(0f, 10f, -22f)),
            Wild3Tool.Freezer => (18f, new Vector3(0f, 16f, -24f)),
            Wild3Tool.GaleCrest => (20f, new Vector3(0f, 16f, -26f)),
            Wild3Tool.ChangeCrest => (18f, new Vector3(0f, 18f, -24f)),
            Wild3Tool.Accelerator => (24f, new Vector3(0f, 12f, 0f)),
            Wild3Tool.Detector => (26f, new Vector3(0f, 6f, 0f)),
            Wild3Tool.MightyGloves => (18f, new Vector3(0f, 14f, -22f)),
            Wild3Tool.Lighter => (16f, new Vector3(0f, 16f, -20f)),
            Wild3Tool.SteadyDoll => (22f, new Vector3(0f, 2f, -22f)),
            Wild3Tool.KramerDolls => (22f, new Vector3(0f, 2f, -20f)),
            _ => (46f, new Vector3(0f, 4f, 0f)),
        };
        Aabb b = frames[0].GetAabb();
        float maxDim = MathF.Max(1f, MathF.Max(b.Size.X, MathF.Max(b.Size.Y, b.Size.Z)));
        _toolEffectBaseScale = targetSize / maxDim;
        _toolEffectFrames = frames;
        _toolEffect3D = new MeshInstance3D
        {
            Name = "FieldToolEffect3D",
            Mesh = frames[0],
            Position = pos,
            Scale = new Vector3(_toolEffectBaseScale, _toolEffectBaseScale, _toolEffectBaseScale),
        };
        playerNode.AddChild(_toolEffect3D);
    }

    /// <summary>Cycles the active lead Drifter's equipped retail field Tool across their 3 Tools.</summary>
    public Wild3Tool CycleFieldTool(int delta = 1)
    {
        Wild3Tool next = _content.World.CycleActiveTool(delta);
        int idx = _content.World.ActiveLeaderIndex;
        int drifterIdx = ActiveDrifterIndex();
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        string toolName = Wild3World.ResolveRetailToolName(next, _content.Executable);
        _toolFeedback = $"{leader} equipped {toolName} [{_content.World.GetActiveToolSlot(drifterIdx) + 1}/3]";
        _toolFeedbackTimer = 2.0f;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshEcnHud();
        return next;
    }

    /// <summary>Most recent retail <c>SCUS_972.03 0x004D9EC0</c> Field Tool SFX ID played via <see cref="UseFieldTool"/>.</summary>
    public int LastFieldToolSfxId { get; private set; } = -1;

    /// <summary>Most recent retail <c>SYS/SYS.BIN[12]</c> UI SFX ID (<c>0x8001..0x8011</c>) routed natively through <c>AudioDirector</c>.</summary>
    public int LastUiSfxId { get; private set; } = -1;

    private void PlayRetailUiSfx(int sfxId)
    {
        LastUiSfxId = sfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(sfxId));
    }

    /// <summary>Most recent spatial chest-scan readout produced by Jet's Radar (<see cref="Wild3Tool.Detector"/>, <c>0x002D6478[4]</c>).</summary>
    public string LastDetectorPingSummary { get; private set; } = "";

    /// <summary>Most recent feedback line produced by <see cref="UseFieldTool"/>.</summary>
    public string LastToolFeedback => _toolFeedback;

    /// <summary>True when the most recent <see cref="UseFieldTool"/> call with Gallows's Kramer Dolls attracted a random encounter.</summary>
    public bool LastKramerDollsAttractedEncounter { get; private set; }

    /// <summary>Finds a remote non-walk interactable actor along the player's facing ray for Gallows's Steady Doll (<c>0x002D6478[10]</c>).</summary>
    private Wild3EventPoint? FindSteadyDollRemoteTarget()
    {
        if (_eventImage is not { } image || _eventPoints.Count == 0 || _field is null || !_field.Actors.TryGetValue("0", out Node3D? player))
            return null;
        float px = player.Position.X, pz = -player.Position.Z;
        float yaw = player.Rotation.Y;
        float fx = MathF.Sin(yaw), fz = -MathF.Cos(yaw);
        Wild3EventPoint? best = null;
        float bestDist = float.MaxValue;
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= image.EventEntries.Count || pt.Entry >= image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            // SCUS_972.03 0x00177E40..0x00177E6C: Steady Doll only interacts with (+0x14 & 0x0200) or (+0x12 & 0x0022).
            if (def.StartsOnContact || !def.ReactsToSteadyDoll) continue;
            if (!pt.IsHitByRay(px, pz, fx, fz, 500f, 110f, out float distSq)) continue;
            if (distSq < bestDist) { bestDist = distSq; best = pt; }
        }
        return best;
    }

    /// <summary>Triggers an immediate retail random battle via Gallows's Kramer Dolls (<c>SCUS_972.03 0x00138188..0x001381D4</c> -> <c>0x001F7190</c> + <c>0x001E01F0</c>), bypassing the cancelable ECN <c>"!"</c> warning.</summary>
    private bool TriggerKramerDollsEncounter()
    {
        if (FieldEventRunning || _encounterWarningActive || BattleOverlayOpen) return false;
        // SCUS_972.03 0x00138190 -> 0x001F71C4..0x001F71EC: Flag[128]=1 & Flag[2474]=0 suppresses Kramer Dolls encounters.
        if (_content.World.AreDungeonEncountersSuppressed) return false;
        Wild3EncounterInitiative rolledInit = RollEncounterInitiative();
        int drawn = DrawEncounterFormation(rolledInit);
        if (drawn < 0) return false;
        // SCUS_972.03 0x001381AC..0x001381D0: Kramer Dolls directly calls 0x1E01F0 (immediate battle entry, no cancelable ECN "!"),
        // resets passes (28294=0), resets encounter gauge (28292=26258), and sets Flag[2043]=1.
        _encounterPasses = 0;
        _encounterGauge = EncounterGaugeRestart;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        _encounterInitiative = rolledInit;
        _encounterFormation = drawn;
        StartRandomBattle();
        if (Wild3World.BattleStartedFlag < _content.World.ValueCount)
            _content.World[Wild3World.BattleStartedFlag] = 1;
        return true;
    }

    /// <summary>Most recent Overworld actor struck by <see cref="FireLombardiaOverworldShot"/>, or <c>-1</c>.</summary>
    public int LastLombardiaShotHitEntry { get; private set; } = -1;
    /// <summary>Most recent retail SFX ID played by <see cref="FireLombardiaOverworldShot"/> (<c>0x2011</c> launch / <c>0x200F</c> tower hit / <c>0x2010</c> special hit).</summary>
    public int LastLombardiaShotSfxId { get; private set; } = -1;

    /// <summary>
    /// Fires Lombardia's Filgaia Overworld homing Dragon Cannon shot (<c>SCUS_972.03 0x001EC990..0x001ED1B0</c>, <c>R1</c>):
    /// plays launch SFX <c>0x2011</c> (<c>8209</c>), locks onto the nearest active <c>TransitionFlags &amp; 1</c> / Actor 50 / Actor 196
    /// target in <c>(700u, 3500u)</c> within <c>±30°</c> (or probes immediate range), resolves hit SFX (<c>0x200F</c>/<c>0x2010</c>),
    /// sets <c>Flag[def.Flag1] = 1</c>, and runs <c>StartEvent(actorId, 2031)</c> when triggered.
    /// </summary>
    public int FireLombardiaOverworldShot()
    {
        LastLombardiaShotHitEntry = -1;
        LastLombardiaShotSfxId = -1;
        if (!InOverworld || _content.World.ActiveTransport != Wild3Transport.Lombardia || FieldEventRunning)
            return -1;
        LastLombardiaShotSfxId = Wild3Executable.LombardiaShotFireSfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.LombardiaShotFireSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        if (_eventImage is not { } owImg || _eventPoints.Count == 0 || _field is null || !_field.Actors.TryGetValue("0", out Node3D? lombNode))
            return -1;
        (float lx, float lz) = CurrentOverworldPs2Position();
        float ly = -lombNode.Position.Y;
        float yaw = lombNode.Rotation.Y;
        float fx = MathF.Sin(yaw), fz = -MathF.Cos(yaw);
        var lockCandidates = new List<(Wild3StageActorDef Def, float WorldX, float WorldZ, bool Active)>(_eventPoints.Count);
        var hitCandidates = new List<(Wild3StageActorDef Def, float WorldX, float WorldY, float WorldZ, bool Active)>(_eventPoints.Count);
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= owImg.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = owImg.ActorDefinitions[pt.Entry];
            bool active = def.Flag0 < 0 || (def.Flag0 < _content.World.ValueCount && _content.World[def.Flag0] != 0);
            lockCandidates.Add((def, pt.X, pt.Z, active));
            hitCandidates.Add((def, pt.X, pt.Y, pt.Z, active));
        }
        int lockedActor = Wild3World.FindRetailLombardiaShotTarget(lx, lz, fx, fz, lockCandidates);
        (int hitActor, int hitSfx, bool trigger2031) = (-1, -1, false);
        if (lockedActor >= 0)
        {
            foreach (var c in hitCandidates)
            {
                if (c.Def.ActorId != lockedActor) continue;
                (hitActor, hitSfx, trigger2031) = _content.World.EvaluateRetailLombardiaShotHit(c.WorldX, c.WorldY, c.WorldZ, [c]);
                break;
            }
        }
        else
        {
            // Unguided forward shot along Lombardia heading (up to 180 frames * 30u/frame).
            for (float step = 60f; step <= 3500f && hitActor < 0; step += 60f)
                (hitActor, hitSfx, trigger2031) = _content.World.EvaluateRetailLombardiaShotHit(lx + fx * step, ly, lz + fz * step, hitCandidates);
        }
        if (hitActor >= 0)
        {
            LastLombardiaShotHitEntry = hitActor;
            if (hitSfx >= 0)
            {
                LastLombardiaShotSfxId = hitSfx;
                PlaySfxClip(_content.ResolveRetailSfxClip(hitSfx, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
            }
            if (trigger2031 && hitActor < owImg.EventEntries.Count)
                RunEvent(hitActor, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagLombardiaShot);
            // SCUS_972.03 0x001ECC80..0x001ECCB4: shooting Actor 50 while Flag[1908] == 0 also triggers 0x230DE0(0, -1, 1) repel knockback & 0x4009 SFX.
            if (hitActor == 50 && trigger2031)
                TriggerRetailFieldHazard(hpPercent: 0, knockbackDir: -1, forceReapply: true);
            _toolFeedback = $"Lombardia Dragon Cannon — hit #{hitActor}!";
            _toolFeedbackTimer = 2.0f;
            RefreshEcnHud();
        }
        return hitActor;
    }

    /// <summary>Uses the active lead character's equipped Wild Arms 3 field Tool (all 12 retail Drifter Tools from <c>SCUS_972.03 0x002D6478</c>).</summary>
    public Wild3Tool UseFieldTool()
    {
        Wild3Tool tool = _content.World.ActiveTool;
        LastKramerDollsAttractedEncounter = false;
        LastFieldToolHitEntry = -1;
        LastFieldToolHitCount = 0;
        LastFieldToolBlocked = false;
        if (InOverworld)
        {
            // SCUS_972.03 0x00138610..0x00138654: Overworld Square is disabled on Lombardia; on Sandcraft it is
            // blocked during active ECN "!" warnings and otherwise triggers Overworld event 195 (0x1774A0(195, 2000)).
            if (_content.World.ActiveTransport == Wild3Transport.Lombardia)
            {
                LastFieldToolBlocked = true;
                return tool;
            }
            if (_content.World.ActiveTransport == Wild3Transport.Sandcraft)
            {
                if (_encounterWarningActive)
                {
                    LastFieldToolBlocked = true;
                    return tool;
                }
                if (!FieldEventRunning && _eventImage is { } owImg && 195 < owImg.EventEntries.Count)
                {
                    LastFieldToolHitEntry = 195;
                    RunEvent(195, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagTalk);
                }
                return tool;
            }
            // SCUS_972.03 0x0013865C -> 0x001EAC60..0x001EAD48 & 0x00231250..0x002314CC:
            // Overworld Foot/Horse Square never fires dungeon Field Tools; it checks Flag[2163] (Search unlocked),
            // plays SFX 0x2000 (8192), and evaluates the 315u Filgaia Radar Search against Stage 0 actors.
            bool searchUnlocked = Wild3World.RetailOverworldSearchUnlockedFlag < _content.World.ValueCount
                && _content.World[Wild3World.RetailOverworldSearchUnlockedFlag] != 0;
            if (!searchUnlocked)
            {
                LastFieldToolBlocked = true;
                return tool;
            }
            LastFieldToolSfxId = Wild3Executable.OverworldSearchSfxId;
            AudioStreamWav? searchClip = _content.ResolveRetailSfxClip(Wild3Executable.OverworldSearchSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank);
            PlaySfxClip(searchClip);
            SpawnFieldToolEffect(Wild3Tool.Radar);
            int foundEntry = -1;
            if (_eventImage is { } searchImg && _eventPoints.Count > 0 && _field is not null && _field.Actors.TryGetValue("0", out Node3D? owPlayer))
            {
                var candidates = new List<(Wild3StageActorDef Def, float WorldX, float WorldZ)>(_eventPoints.Count);
                foreach (Wild3EventPoint pt in _eventPoints)
                {
                    if (pt.Entry <= 0 || pt.Entry >= searchImg.ActorDefinitions.Count) continue;
                    candidates.Add((searchImg.ActorDefinitions[pt.Entry], pt.X, pt.Z));
                }
                foundEntry = _content.World.EvaluateRetailOverworldSearch(owPlayer.Position.X, -owPlayer.Position.Z, candidates);
                if (foundEntry >= 0)
                {
                    LastFieldToolHitEntry = foundEntry;
                    // SCUS_972.03 0x001EB390..0x001EB3B8: Overworld Square Radar discovery launches StartEvent(actorId, 2006).
                    if (!FieldEventRunning && foundEntry < searchImg.EventEntries.Count)
                        RunEvent(foundEntry, Wild3EventVm.TriggerInteractionAction, Wild3EventVm.EventTriggerFlagSpecial);
                }
            }
            _toolFeedback = foundEntry >= 0
                ? $"Filgaia Search pulse — discovered target #{foundEntry}!"
                : "Filgaia Search pulse — nothing within range.";
            _toolFeedbackTimer = 2.0f;
            RefreshEcnHud();
            return tool;
        }
        else if (_encounterWarningActive || Wild3World.IsFieldToolBlockedInSlice(StageSlice)
            || (tool == Wild3Tool.SteadyDoll && GaleCrestActive))
        {
            // SCUS_972.03 0x001386E0..0x001386FC, 0x00138330..0x001383E8, & 0x00138B44..0x00138B64: Field Tools are locked out
            // during active ECN "!" warnings and Millennium Puzzle slices; Steady Doll (#10) is also blocked in Galecrest state 42.
            LastFieldToolBlocked = true;
            return tool;
        }
        int retailToolId = Wild3World.ToRetailToolId(tool);
        string toolName = Wild3World.ResolveRetailToolName(tool, _content.Executable);
        int idx = _content.World.ActiveLeaderIndex;
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        _toolFeedback = retailToolId switch
        {
            0 => $"{leader} throws {toolName}!",
            1 => $"{leader} dashes with {toolName}!",
            2 => $"{leader} channels {toolName}!",
            3 => $"{leader} throws {toolName}!",
            4 => $"{leader} pulses {toolName} ({318 - _content.World.OpenedChestCount} Filgaia chests unopened)!",
            5 => $"{leader} dashes with {toolName}!",
            6 => $"{leader} places a {toolName}!",
            7 => $"{leader} braces {toolName}!",
            8 => $"{leader} fires {toolName}!",
            9 => $"{leader} casts {toolName}!",
            10 => $"{leader} deploys {toolName}!",
            11 => $"{leader} plays {toolName}!",
            _ => $"{leader} uses {toolName}!",
        };
        bool detectorFoundUnopened = false;
        if ((tool == Wild3Tool.Detector || tool == Wild3Tool.Radar) && _eventImage is { } detImg && _field is not null && _field.Actors.TryGetValue("0", out Node3D? detPlayer))
        {
            float px = detPlayer.Position.X, pz = -detPlayer.Position.Z;
            int roomUnopened = 0;
            int roomHiddenLocks = 0;
            float bestDistSq = float.MaxValue;
            float bestDx = 0f, bestDz = 0f;
            foreach (Wild3EventPoint pt in _eventPoints)
            {
                if (pt.Entry <= 0 || pt.Entry >= detImg.ActorDefinitions.Count) continue;
                Wild3StageActorDef def = detImg.ActorDefinitions[pt.Entry];
                if (def.AcceptsKeyItem && !(def.Flag1 >= 0 && def.Flag1 < _content.World.ValueCount && _content.World[def.Flag1] != 0))
                    roomHiddenLocks++;
                // SCUS_972.03 0x00135164..0x001351D4: Detector pings both chests (+0x12 & 0x20) and liftable/hidden-item objects (+0x14 & 0x40),
                // resolving collected flag via +0x0E when non-zero & (+0x12 & 0x10) else +0x02 (Flag1).
                if (!def.IsRetailDetectorTarget && !def.IsChest) continue;
                int detFlag = def.ResolveRetailDetectorFlag();
                if (detFlag >= 0 && detFlag < _content.World.ValueCount && _content.World[detFlag] != 0) continue;
                roomUnopened++;
                float dx = pt.X - px, dz = pt.Z - pz;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq) { bestDistSq = d2; bestDx = dx; bestDz = dz; }
            }
            if (roomUnopened > 0)
            {
                detectorFoundUnopened = true;
                string[] dirs = ["E", "NE", "N", "NW", "W", "SW", "S", "SE"];
                int oct = ((int)MathF.Round(MathF.Atan2(-bestDz, bestDx) / (MathF.PI / 4f)) % 8 + 8) % 8;
                int dist = (int)MathF.Round(MathF.Sqrt(bestDistSq));
                string lockNote = roomHiddenLocks > 0 ? $" · {roomHiddenLocks} sealed target(s)" : "";
                LastDetectorPingSummary = $"{toolName}: {roomUnopened} chest(s) here — nearest {dist}u {dirs[oct]}!{lockNote}";
            }
            else if (roomHiddenLocks > 0)
            {
                LastDetectorPingSummary = $"{toolName}: {roomHiddenLocks} sealed target(s) detected here ({318 - _content.World.OpenedChestCount} chests across Filgaia).";
            }
            else
            {
                LastDetectorPingSummary = $"{toolName}: no unopened chests in this area ({318 - _content.World.OpenedChestCount} across Filgaia).";
            }
            _toolFeedback = LastDetectorPingSummary;
        }
        // SCUS_972.03 0x0013893C..0x001389A8: Radical Sneakers (#5) checks adjacent EventFlags & 0x1000 targets BEFORE dashing;
        // if an immediate target matches, it fires V[125]=5 / Flag[2003]=1 without dashing forward.
        Wild3EventPoint? preDashRadicalHit = (!InOverworld && !FieldEventRunning && tool == Wild3Tool.Accelerator)
            ? FindToolTargetPoint(retailToolId)
            : null;
        if (tool == Wild3Tool.Accelerator && preDashRadicalHit is null)
        {
            _acceleratorTimer = 5.0f;
            if (!FieldEventRunning && _field is not null && _field.Actors.TryGetValue("0", out Node3D? dashPlayer))
            {
                float yaw = dashPlayer.Rotation.Y;
                Vector3 fwd = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
                Vector3 cand = dashPlayer.Position + fwd * 65f;
                if (_hasStaticRoomBounds) TryResolveRoomStep(dashPlayer.Position, cand, out cand);
                else if (InOverworld) TryResolveOverworldStep(dashPlayer.Position, cand, out cand, out _);
                dashPlayer.Position = cand;
            }
        }
        else if (tool == Wild3Tool.GaleCrest)
        {
            // SCUS_972.03 0x00138874..0x00138890 & 0x0013BC54..0x0013C738: Galecrest activates Virginia's wind-glide cloak
            // (13.5u/frame speed, up to 8 off-ground air-glide steps across Pit 0x4000 / Water 0x2000 hazards).
            _galecrestTimer = 2.5f;
            _galecrestAirFrames = 0;
        }
        if (StageSlice >= 0) _content.World.DiscoverLocation(StageSlice % 64);
        LastFieldToolHitEntry = -1;
        LastFieldToolHitCount = 0;
        int toolSfxOverride = detectorFoundUnopened ? Wild3Executable.ResolveFieldToolHitSfxId(4) : 0;
        if (!InOverworld && !FieldEventRunning && tool != Wild3Tool.Radar && tool != Wild3Tool.Detector && tool != Wild3Tool.GaleCrest)
        {
            int dispatchAction = retailToolId;
            List<Wild3EventPoint> hits = preDashRadicalHit is { } preHit
                ? [preHit]
                : FindAllToolTargetPoints(retailToolId);
            if (hits.Count == 0 && tool == Wild3Tool.SteadyDoll && FindSteadyDollRemoteTarget() is { } sdHit)
            {
                hits = [sdHit];
                dispatchAction = Wild3EventVm.TriggerInteractionAction;
            }
            if (hits.Count > 0)
            {
                Wild3EventPoint target = hits[0];
                // SCUS_972.03 0x00138A54..0x00138ABC -> 0x001306D0/0x001308A0: Mighty Gloves (#7) lifts stack-top crate and plays 0x403D (heavy) or 0x403C (light/medium).
                bool liftedCrateWithGloves = false;
                if (retailToolId == 7 && _eventImage is { } liftImg && target.Entry >= 0 && target.Entry < liftImg.ActorDefinitions.Count
                    && liftImg.ActorDefinitions[target.Entry].IsLiftableCrate && !_shatteredCrateEntries.Contains(target.Entry))
                {
                    target = Wild3StageActorDef.ResolveRetailCrateStackTop(
                        target, _eventPoints, liftImg.ActorDefinitions,
                        flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
                    if (target.Entry >= 0 && target.Entry < liftImg.ActorDefinitions.Count)
                    {
                        int weightClass = liftImg.ActorDefinitions[target.Entry].ResolveRetailCrateWeightClass(target.HalfX);
                        bool heavy = weightClass == 2;
                        toolSfxOverride = heavy ? Wild3Executable.CrateLiftHeavySfxId : Wild3Executable.CrateLiftLightSfxId;
                        LastCrateLiftBlockedByWeight = false;
                        LastCrateLiftSfxId = toolSfxOverride;
                        BeginCarryCrate(target, weightClass);
                        liftedCrateWithGloves = true;
                    }
                }
                LastFieldToolHitEntry = target.Entry;
                LastFieldToolHitCount = 1;
                int sliceBefore = StageSlice;
                // Grappling Hook (#8, SCUS_972.03 0x00230354..0x0023041C): anchors with EventFlags & 0x0010 latch/zip and play
                // SFX 0x4025 WITHOUT firing Event Trigger 2003; non-anchor targets (switches/bells) fire Trigger 2003 with V[125]=8.
                bool isGrapplePost = retailToolId == 8 && _eventImage is { } grapImg && target.Entry >= 0 && target.Entry < grapImg.ActorDefinitions.Count
                    && grapImg.ActorDefinitions[target.Entry].ReactsToGrapplePost;
                if (isGrapplePost)
                {
                    _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = 8;
                    toolSfxOverride = Wild3Executable.GrappleHookLatchSfxId;
                    if (StageSlice == sliceBefore && _field is not null && _field.Actors.TryGetValue("0", out Node3D? grapPlayer))
                    {
                        Vector3 anchor = new(target.X, grapPlayer.Position.Y, -target.Z);
                        if (_hasStaticRoomBounds) TryResolveRoomStep(grapPlayer.Position, anchor, out anchor);
                        grapPlayer.Position = anchor;
                    }
                }
                else if (!liftedCrateWithGloves)
                {
                    int toolTriggerFlag = dispatchAction == Wild3EventVm.TriggerInteractionAction
                        ? Wild3EventVm.EventTriggerFlagTalk
                        : Wild3EventVm.EventTriggerFlagFieldTool;
                    // SCUS_972.03 0x00230670..0x00230A10 (Bomb #6) & 0x0022FED8/0x002301EC/0x002304F4 (pass-through projectiles #0/#3/#9):
                    // queue all matched targets in FIFO order via 0x1774A0 (QueueOrRunEvent).
                    bool multiHit = retailToolId is 0 or 3 or 6 or 9;
                    int dispatchCount = multiHit ? hits.Count : 1;
                    LastFieldToolHitCount = dispatchCount;
                    for (int hi = 0; hi < dispatchCount; hi++)
                        QueueOrRunEvent(hits[hi].Entry, dispatchAction, toolTriggerFlag);
                    if (toolSfxOverride == 0 && retailToolId is 0 or 2 or 3 or 5 or 6 or 10)
                        toolSfxOverride = Wild3Executable.ResolveFieldToolHitSfxId(retailToolId);
                }
                _toolFeedback += $" [Hit #{target.Entry}]";
            }
        }
        // SCUS_972.03 0x002D6534[11]: Kramer Dolls attracts monsters when no sonic-wave event was triggered.
        if (tool == Wild3Tool.KramerDolls && LastFieldToolHitEntry < 0 && TriggerKramerDollsEncounter())
        {
            LastKramerDollsAttractedEncounter = true;
            _toolFeedback = $"{leader} plays {toolName} — monsters are drawn to the music!";
        }
        _toolFeedbackTimer = 2.0f;
        SpawnFieldToolEffect(tool);
        int toolSfxId = toolSfxOverride != 0 ? toolSfxOverride : Wild3Executable.ResolveFieldToolSfxId(retailToolId);
        LastFieldToolSfxId = toolSfxId;
        AudioStreamWav? toolClip = _content.ResolveRetailSfxClip(toolSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank)
            ?? _content.ResolveRetailSfxClip(0x4022, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank);
        PlaySfxClip(toolClip);
        RefreshEcnHud();
        return tool;
    }

    /// <summary>Opens or closes the in-game Camp Menu showing party status, ARM bullets, Migrant/ECN, items, Heal Berry, and Save.</summary>
    public void ToggleCampMenu()
    {
        if (_campPanel is null || _campLabel is null) return;
        _campPanel.Visible = !_campPanel.Visible;
        if (_campPanel.Visible) CancelEncounterWarningOnInterrupt();
        _audio?.FadeMusic(_campPanel.Visible ? _content.EffectiveBgmVolumeLinear * 0.5f : _content.EffectiveBgmVolumeLinear, ticks: 1);
        _audio?.AdvancePresentation();
        _campSystemSubMode = 0;
        _campSystemReturnToMenu = false;
        _campManualPsOpen = false;
        _campMediumMenuOpen = false;
        _campGearMenuOpen = false;
        _campBestiaryOpen = false;
        _campItemMenuOpen = false;
        _campItemMoveSource = -1;
        _campFormationOpen = false;
        _campForceToolsOpen = false;
        if (!_campPanel.Visible) { _campStatus = ""; PlayRetailUiSfx(Wild3Executable.CampMenuCloseSfxId); return; }
        ApplyFieldScreenOffset();
        PlayRetailUiSfx(Wild3Executable.CampMenuOpenSfxId);
        EnsureMenuVisibleAboveFade(_campPanel);
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        if (ShopOpen) CloseShop();
        if (SubsystemOverlayOpen) CloseRetailSubsystem(cancelled: true);
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        RefreshCampMenu();
    }

    /// <summary>Rests at an Inn from the Camp Menu using retail Inn cost (<c>0x172038</c>: sum of Level*5, halved with item 154).</summary>
    public bool RestAtCampInn()
    {
        int cost = _content.World.RetailInnCost();
        bool ok = _content.World.RestAtInn(cost);
        _campStatus = ok ? $"Rested at Inn ({cost}G)! HP, VIT, ARMs, and ECN restored." : $"Not enough Gella (need {cost}G).";
        PlayRetailUiSfx(ok ? Wild3Executable.InnRestSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Swaps the lead character with the next party member in formation.</summary>
    public bool SwapCampLeader()
    {
        bool ok = _content.World.SwapPartyMembers(0, 1);
        _campStatus = ok ? $"Formation updated: {_content.World.Party[0].Name} now leads!" : "Need at least 2 party members.";
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Toggles retail Battle Action Order (<c>RFX Order</c> / <c>Manual</c>, <c>SCUS_972.03 0x1E59FC..0x1E5A03</c>) from Camp Formation.</summary>
    public bool ToggleCampActionOrder()
    {
        _content.World.BattleManualActionOrder = !_content.World.BattleManualActionOrder;
        string mode = _content.World.BattleManualActionOrder ? "Manual" : "RFX Order";
        _campStatus = $"Action Turn order set to {mode}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.BattleManualActionOrder;
    }

    /// <summary>Cycles the active leader's retail Sandcraft Crew Station (<c>Helmsman/Harpooner/Gunner/Deckmate</c>) from Camp.</summary>
    public string CycleCampSandcraftStation()
    {
        if (!_content.World.IsTransportUnlocked(Wild3Transport.Sandcraft) || _content.World.Party.Count == 0)
        {
            _campStatus = "Sandcraft is not yet unlocked.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return "";
        }
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        _content.World.CycleSandcraftStation(idx);
        string station = _content.World.GetSandcraftStationName(idx);
        _campStatus = $"{_content.World.Party[idx].Name} assigned to {station}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return station;
    }

    /// <summary>Toggles Front/Back Row formation for the active leader from Camp Page 0.</summary>
    public bool ToggleCampBackRow()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return false;
        bool back = _content.World.ToggleBackRow(idx);
        _campStatus = $"{_content.World.Party[idx].Name} moved to {(back ? "Back" : "Front")} Row.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return back;
    }

    /// <summary>Uses a held LVL Apple (+1 Level) or Tiny Flower (+1 Luck tier) on the active leader from Camp Page 0, returning the item ID or -1.</summary>
    public int UseCampBoostItem()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return -1;
        Wild3PartyMember m = _content.World.Party[idx];
        if (_content.World.UseLvlApple(idx))
        {
            _campStatus = $"LVL Apple used: {m.Name} reached Lv{m.Level}!";
            // SCUS_972.03 0x00226424..0x0022642C: LVL Apple plays 0x8010 (LevelUpFanfareSfxId).
            PlayRetailUiSfx(Wild3Executable.LevelUpFanfareSfxId);
            RefreshCampMenu();
            return Wild3ItemIds.LvlApple;
        }
        if (_content.World.UseTinyFlower(idx))
        {
            string luckLbl = _content.Executable?.FormatLuckRating(m.Luck) ?? m.Luck.ToString().ToUpperInvariant();
            _campStatus = $"Tiny Flower used: {m.Name}'s Luck rose to {luckLbl}!";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return Wild3ItemIds.TinyFlower;
        }
        _campStatus = "No usable LVL Apple or Tiny Flower for " + m.Name + ".";
        PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return -1;
    }

    /// <summary>
    /// Runs retail two-pass round-robin Personal Skill Auto-Allocation (<c>SCUS_972.03 0x0022A550..0x0022A720</c>,
    /// tables <c>0x002EFA00..0x002EFC80</c>) across the active leader's equipped Medium skills for the active category.
    /// </summary>
    public int AutoAllocateCampPersonalSkills()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return 0;
        Wild3PersonalSkillAutoCategory cat = _content.World.PersonalSkillAutoCategory;
        int ranks = _content.World.AutoAllocatePersonalSkillsRetail(idx, cat, _content.Executable?.PersonalSkills);
        if (ranks > 0)
        {
            string catLbl = RetailPersonalSkillAutoLabel(cat);
            _campStatus = $"{_content.World.Party[idx].Name} [{catLbl}] auto-allocated +{ranks} PS rank(s) ({_content.World.Party[idx].PsPoints} PS left)!";
        }
        else
        {
            _campStatus = "No eligible Personal Skills or PS Points available.";
        }
        PlayRetailUiSfx(ranks > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ranks;
    }

    /// <summary>Spends 1 PS Point on the active drifter using the active retail Auto-Allocation category (<c>Average / Attack / Defense / Elemental / Status</c>).</summary>
    public Wild3PersonalSkill? LearnNextCampPersonalSkill()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        Wild3PersonalSkillAutoCategory cat = _content.World.PersonalSkillAutoCategory;
        Wild3PersonalSkill? learned = _content.World.AutoAllocatePersonalSkill(idx, cat, _content.Executable?.PersonalSkills);
        if (learned is { } sk && idx < _content.World.Party.Count)
        {
            string catLbl = RetailPersonalSkillAutoLabel(cat);
            int recIdx = Wild3World.PersonalSkillRecordIndex(sk);
            string psName = recIdx >= 0 && _content.Catalog is { } psCat
                ? psCat.FormatPersonalSkillName(recIdx)
                : sk.ToString();
            _campStatus = $"{_content.World.Party[idx].Name} [{catLbl}] learned {psName} (Rank {_content.World.GetPersonalSkillRank(idx, sk)})!";
        }
        else
        {
            _campStatus = "No PS Points available (level up in battle to earn PS).";
        }
        PlayRetailUiSfx(learned.HasValue ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return learned;
    }

    /// <summary>Cycles the retail Personal Skill Auto-Allocation category (Average / Attack / Defense / Elemental / Status).</summary>
    public Wild3PersonalSkillAutoCategory CycleCampPersonalSkillAutoCategory()
    {
        Wild3PersonalSkillAutoCategory cat = _content.World.CyclePersonalSkillAutoCategory();
        int idx = (int)cat;
        string label = _content.Executable is { PersonalSkillAutoLabels: { } lbl } && idx < lbl.Count && lbl[idx].Length > 0
            ? lbl[idx] : cat.ToString();
        _campStatus = $"PS Auto-Allocate preference set to {label}.";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return cat;
    }

    /// <summary>Cycles the retail Camp Page 0 Status sub-view (Character / Sandcraft / Lombardia, <c>SCUS_972.03 0x002E34F8..0x002E3500</c>).</summary>
    public int CycleCampStatusView()
    {
        bool hasSand = _content.World.IsTransportUnlocked(Wild3Transport.Sandcraft);
        bool hasLomb = _content.World.IsTransportUnlocked(Wild3Transport.Lombardia);
        int next = _campStatusView;
        for (int tries = 0; tries < 3; tries++)
        {
            next = (next + 1) % 3;
            if (next == 0 || (next == 1 && hasSand) || (next == 2 && hasLomb)) break;
        }
        _campStatusView = next;
        string viewName = next switch { 1 => "Sandcraft", 2 => "Lombardia", _ => "Character" };
        _campStatus = $"Status View: {viewName}.";
        // SCUS_972.03 0x0024E9F4..0x0024EC98: Status page/view switches play retail SYS[12] SFX 0x8008.
        PlayRetailUiSfx(Wild3Executable.StatusPageFlipSfxId);
        RefreshCampMenu();
        return _campStatusView;
    }

    /// <summary>Cycles the retail Camp Page 0 Character Status sub-tab (Parameter / Personal Skill / Arcana / ARM Specs, <c>SCUS_972.03 0x002E3504..0x002E3510</c>).</summary>
    public int CycleCampCharacterSubTab()
    {
        _campStatusView = 0;
        _campCharSubTab = (_campCharSubTab + 1) % Wild3Executable.StatusSubTabLabelCount;
        string tabName = _content.Executable is { StatusSubTabLabels.Count: > 3 }
            ? _content.Executable.StatusSubTabLabels[_campCharSubTab]
            : _campCharSubTab switch { 1 => "Personal Skill", 2 => "Arcana", 3 => "ARM Specs", _ => "Parameter" };
        _campStatus = $"Character Status: {tabName}.";
        // SCUS_972.03 0x0024E9F4..0x0024EA30: Character Status sub-tab switches play retail SYS[12] SFX 0x8008.
        PlayRetailUiSfx(Wild3Executable.StatusPageFlipSfxId);
        RefreshCampMenu();
        return _campCharSubTab;
    }

        public Wild3ItemCategory CycleCampItemSort()
    {
        Wild3ItemCategory next = _content.World.CycleItemSortPriority();
        _campItemMoveSource = -1;
        // SCUS_972.03 0x00222370..0x002223D8: the Sort submenu's own row of five tabs is
        // drawn only in the submenu's state 3, so cycling the sort shows the row.
        _campItemTab = 2;
        int helpIdx = next switch { Wild3ItemCategory.Gear => 4, Wild3ItemCategory.EventItems => 5, _ => 3 };
        _campStatus = RetailCampItemHelp(helpIdx, $"Items sorted by {next}.");
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return next;
    }

        public bool DeleteCampEnemyPowers()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (!_content.World.DeleteCopiedEnemyPowers(idx))
        {
            _campStatus = "No copied Enemy Powers to delete.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        string name = idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Drifter";
        _campStatus = $"{name}: Enemy Power deleted (Arcana restored).";
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
        return true;
    }

    public bool LearnCampPersonalSkill(Wild3PersonalSkill skill)
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        bool ok = _content.World.LearnPersonalSkill(idx, skill, _content.Executable?.PersonalSkills);
        _campStatus = ok ? $"Learned Personal Skill: {skill}!" : "No PS Points available.";
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Harvests all mature Secret Garden plots (growth &gt;= 3) from the Camp Menu.</summary>
    public int HarvestCampGarden()
    {
        int yield = _content.World.GardenHarvestYield;
        int harvested = _content.World.HarvestAllReadyPlots();
        if (harvested > 0)
        {
            _campStatus = $"Harvested {harvested} Secret Garden plot(s) (x{yield} each)!";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return harvested;
        }
        // If no plot is ready yet, plant the first available berry/carrot seed into the first empty plot.
        for (int plot = 0; plot < 4; plot++)
        {
            int plantedId = _content.World.TryPlantBestAvailableSeed(plot);
            if (plantedId >= 0)
            {
                string seedName = _content.Catalog is { } c && plantedId < c.ItemNames.Count ? c.ItemNames[plantedId] : $"Item #{plantedId}";
                _campStatus = $"Planted {seedName} in Secret Garden Plot {plot + 1}!";
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return 0;
            }
        }
        _campStatus = "No mature Garden plots ready (press [L1] to tend/grow).";
        PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return 0;
    }

    /// <summary>Tends the Secret Garden, advancing growth of all planted plots by 1 stage.</summary>
    public void TendCampGarden()
    {
        if (_content.World.UseSeedPowder())
        {
            _campStatus = $"Used Seed Powder! {_content.World.ReadyGardenPlots} Secret Garden plot(s) READY to harvest!";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return;
        }
        _content.World.AdvanceGardenGrowth();
        _content.World.AdvanceRetailGarden(1);
        _campStatus = _content.World.ReadyGardenPlots > 0
            ? $"Tended Secret Garden ({_content.World.ReadyGardenPlots} plot(s) READY to harvest)!"
            : "Tended Secret Garden (growth +1).";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
    }

    /// <summary>Opens the full interactive retail 8-Bed / 8-Crop Secret Garden (<c>OpSubsystem 1</c>) directly from Camp Page 2.</summary>
    public void OpenCampRetailSecretGarden()
    {
        if (CampMenuOpen) ToggleCampMenu();
        OpenRetailSubsystem(1, fromScript: false);
    }

    /// <summary>Opens the Camp Menu directly on <paramref name="page"/> (0=Items, 1=Status, 2=ARM &amp; Mediums, 3=Garden &amp; Quests, 4=System &amp; Save, 5=World Map).</summary>
    public void OpenCampMenuOnPage(int page)
    {
        _campPage = Math.Clamp(page, 0, CampPageBar.PageCount - 1);
        _campStatus = "";
        if (!CampMenuOpen) ToggleCampMenu();
        else RefreshCampMenu();
    }

    /// <summary>
    /// Switches between the six Camp Menu pages (0=Items, 1=Status, 2=ARM &amp; Mediums,
    /// 3=Garden &amp; Quests, 4=System &amp; Save, 5=World Map).
    /// </summary>
    /// <remarks>
    /// The longplay's camp tab bar (WA3 part 2, t=5280 s) shows **six** tabs: the <c>Item</c> tab
    /// with its flask, then the status tab, the golden horn, the green swirl, the orange bird
    /// and the dark blue constellation.
    /// </remarks>
    public int CycleCampPage(int delta)
    {
        _campSystemSubMode = 0;
        _campSystemReturnToMenu = false;
        _campManualPsOpen = false;
        _campMediumMenuOpen = false;
        _campGearMenuOpen = false;
        _campBestiaryOpen = false;
        _campItemMenuOpen = false;
        _campItemMoveSource = -1;
        _campFormationOpen = false;
        _campForceToolsOpen = false;
        int pages = CampPageBar.PageCount;
        _campPage = ((_campPage + delta) % pages + pages) % pages;
        _campStatus = "";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campPage;
    }

    private Wild3Shop BuildShopForKind(int kind)
    {
        bool hasDiscount = _content.World.GetItemCount(0x9A) > 0;
        return kind switch
        {
            1 => _content.Executable is { } bmExe
                ? Wild3Shop.CreateRetailBlackMarket(
                    bmExe,
                    _content.World,
                    healBerryGardenCount: _content.World.GetRetailGardenCrop(0).HarvestChancePct,
                    potionBerryGardenCount: _content.World.GetRetailGardenCrop(1).HarvestChancePct,
                    reviveFruitGardenCount: _content.World.GetRetailGardenCrop(3).HarvestChancePct)
                : Wild3Shop.CreateBlackMarketShop(_content.Executable?.ItemRecords, hasDiscount),
            2 => Wild3Shop.CreateGearShop(_content.Executable?.ItemRecords, hasDiscount),
            3 => Wild3Shop.CreateStatusRemedyShop(_content.Executable?.ItemRecords, hasDiscount),
            _ => _content.Executable is { } itemExe
                ? Wild3Shop.CreateRetailItemShop(itemExe, _content.World)
                : Wild3Shop.CreateDefaultTownShop(_content.Executable?.ItemRecords, hasDiscount),
        };
    }

    /// <summary>Opens the interactive retail Shop overlay for <paramref name="shop"/> (defaults to Town Item Shop).</summary>
    public void OpenShop(Wild3Shop? shop = null) => OpenShopKind(0, shop);

    /// <summary>Opens the interactive retail Shop overlay directly on <paramref name="kind"/> (0=Town Item Shop, 1=Black Market, 2=Gear, 3=Remedy).</summary>
    private bool _shopSellMode;
    private string _shopVoiceBuyPrompt = "";
    private string _shopVoiceSellPrompt = "";

    /// <summary>True when <c>OpSubsystem 3</c> opened the shop in retail Sell mode (<c>V[1] == 1</c>).</summary>
    public bool ShopSellMode => _shopSellMode;

    /// <summary>Number of items currently listed in the active Shop overlay.</summary>
    public int ActiveShopEntryCount => _activeShop?.Stock.Count ?? 0;

    /// <summary>Retail item ID of the currently highlighted Shop entry, or <c>-1</c> if the shop list is empty.</summary>
    public int SelectedShopItemId => _activeShop is { } s && _selectedShopIndex >= 0 && _selectedShopIndex < s.Stock.Count
        ? s.Stock[_selectedShopIndex].ItemId
        : -1;

    private Wild3Shop BuildShopForCurrentMode() =>
        _shopSellMode && _content.Executable is { } sellExe
            ? Wild3Shop.CreateRetailSellInventory(sellExe, _content.World)
            : BuildShopForKind(_shopKind);

    /// <summary>Reads a retail town-voiced prompt pointer from script register <c>V[reg]</c> (stripping leading <c>@</c> / control bytes).</summary>
    private string ReadScriptVoiceString(int regIndex)
    {
        int addr = ReadScriptRegister(regIndex);
        if (addr <= 0 || _eventVm is null) return "";
        string raw = _eventVm.ReadImageString(addr);
        if (raw.Length == 0) return "";
        var sb = new System.Text.StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (i == 0 && c == '@') continue;
            if (c >= ' ' && c < '') sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    public void OpenShopKind(int kind, Wild3Shop? shop = null, bool sellMode = false, bool captureScriptPrompts = false)
    {
        if (_shopPanel is null) return;
        CancelEncounterWarningOnInterrupt();
        _shopKind = ((kind % 4) + 4) % 4;
        _shopSellMode = sellMode;
        _shopVoiceBuyPrompt = captureScriptPrompts ? ReadScriptVoiceString(60) : "";
        _shopVoiceSellPrompt = captureScriptPrompts ? ReadScriptVoiceString(61) : "";
        _activeShop = shop ?? BuildShopForCurrentMode();
        _selectedShopIndex = 0;
        _shopStatus = sellMode && _shopVoiceSellPrompt.Length > 0
            ? _shopVoiceSellPrompt
            : (!sellMode && _shopVoiceBuyPrompt.Length > 0 ? _shopVoiceBuyPrompt : "");
        if (_campPanel is { Visible: true })
        {
            _campPanel.Visible = false;
            _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
            _audio?.AdvancePresentation();
        }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        if (SubsystemOverlayOpen) CloseRetailSubsystem(cancelled: true);
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        _shopPanel.Visible = true;
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        EnsureMenuVisibleAboveFade(_shopPanel);
        RefreshShopOverlay();
    }

    /// <summary>Cycles between the 4 retail Filgaia shop inventories (General Store, Black Market, Gear Shop, Remedy Shop).</summary>
    public int CycleShopKind(int delta)
    {
        _shopSellMode = false;
        _shopKind = ((_shopKind + delta) % 4 + 4) % 4;
        _activeShop = BuildShopForKind(_shopKind);
        _selectedShopIndex = 0;
        _shopStatus = "";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshShopOverlay();
        return _shopKind;
    }

    /// <summary>Closes the interactive Shop overlay.</summary>
    public void CloseShop()
    {
        bool wasOpen = _shopPanel is { Visible: true };
        if (_shopPanel is not null) _shopPanel.Visible = false;
        _activeShop = null;
        _shopStatus = "";
        if (wasOpen) PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
    }

    /// <summary>Moves the Shop selection cursor by <paramref name="delta"/>.</summary>
    public int SelectShopItem(int delta)
    {
        if (_activeShop is not { Stock.Count: > 0 } shop) return 0;
        _selectedShopIndex = ((_selectedShopIndex + delta) % shop.Stock.Count + shop.Stock.Count) % shop.Stock.Count;
        _shopStatus = "";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshShopOverlay();
        return _selectedShopIndex;
    }

    /// <summary>Buys 1 unit of the currently selected Shop item using <see cref="Wild3World.Gella"/>.</summary>
    public bool BuySelectedShopItem()
    {
        if (_shopSellMode || _activeShop is not { } shop) return false;
        bool ok = shop.Buy(_content.World, _selectedShopIndex, 1);
        bool full = !ok && _selectedShopIndex >= 0 && _selectedShopIndex < shop.Stock.Count
            && _content.World.GetItemCount(shop.Stock[_selectedShopIndex].ItemId) >= 99;
        // SCUS_972.03 0x00299338..0x0029934C: rebuild Town Item Shop / Black Market after purchase so one-time items (#31/#97) disappear immediately.
        if (ok && _shopKind is 0 or 1)
        {
            _activeShop = BuildShopForKind(_shopKind);
            _selectedShopIndex = _activeShop.Stock.Count > 0 ? Math.Clamp(_selectedShopIndex, 0, _activeShop.Stock.Count - 1) : 0;
        }
        _shopStatus = ok ? "Purchased! Thank you!" : (full ? "Inventory full (99/99)!" : "Not enough Gella!");
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshShopOverlay();
        return ok;
    }

    /// <summary>Buys up to <paramref name="maxCount"/> units of the selected Shop item in one step.</summary>
    public int BuySelectedShopBulk(int maxCount = 5)
    {
        if (_shopSellMode || _activeShop is not { } shop || maxCount <= 0) return 0;
        int qty = Math.Min(maxCount, shop.MaxBuyable(_content.World, _selectedShopIndex));
        bool ok = qty > 0 && shop.Buy(_content.World, _selectedShopIndex, qty);
        bool full = !ok && _selectedShopIndex >= 0 && _selectedShopIndex < shop.Stock.Count
            && _content.World.GetItemCount(shop.Stock[_selectedShopIndex].ItemId) >= 99;
        if (ok && _shopKind is 0 or 1)
        {
            _activeShop = BuildShopForKind(_shopKind);
            _selectedShopIndex = _activeShop.Stock.Count > 0 ? Math.Clamp(_selectedShopIndex, 0, _activeShop.Stock.Count - 1) : 0;
        }
        _shopStatus = ok ? $"Purchased x{qty}! Thank you!" : (full ? "Inventory full (99/99)!" : "Not enough Gella!");
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshShopOverlay();
        return ok ? qty : 0;
    }

    /// <summary>Sells 1 unit of the currently selected Shop item back for <see cref="Wild3World.Gella"/>.</summary>
    public int SellSelectedShopItem()
    {
        if (_activeShop is not { } shop || _selectedShopIndex < 0 || _selectedShopIndex >= shop.Stock.Count) return 0;
        int itemId = shop.Stock[_selectedShopIndex].ItemId;
        int earned = shop.Sell(_content.World, itemId, 1, _content.Executable?.ItemRecords);
        // SCUS_972.03 0x002993DC: rebuild held sellable inventory list after selling so depleted items disappear immediately.
        if (earned > 0 && _shopSellMode)
        {
            _activeShop = BuildShopForCurrentMode();
            _selectedShopIndex = _activeShop.Stock.Count > 0 ? Math.Clamp(_selectedShopIndex, 0, _activeShop.Stock.Count - 1) : 0;
        }
        _shopStatus = earned > 0 ? $"Sold for +{earned} Gella!" : "You do not hold any of that item to sell.";
        PlayRetailUiSfx(earned > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshShopOverlay();
        return earned;
    }

    /// <summary>Sells up to <paramref name="maxCount"/> units of the selected Shop item back for <see cref="Wild3World.Gella"/>, honoring retail <c>0x002990E0..0x00299144</c> Gella-room picker cap.</summary>
    public int SellSelectedShopBulk(int maxCount = 5)
    {
        if (_activeShop is not { } shop || maxCount <= 0 || _selectedShopIndex < 0 || _selectedShopIndex >= shop.Stock.Count) return 0;
        int itemId = shop.Stock[_selectedShopIndex].ItemId;
        int held = _content.World.GetItemCount(itemId);
        int pickerCap = shop.MaxSellable(_content.World, itemId, _content.Executable?.ItemRecords);
        // SCUS_972.03 0x002990E0..0x00299180: quantity picker starts at 1 and increments up to MaxSellable; 0x002993C8 clamps Gella at 9,999,999.
        int qty = held > 0 ? Math.Min(held, Math.Min(maxCount, Math.Max(1, pickerCap))) : 0;
        int earned = qty > 0 ? shop.Sell(_content.World, itemId, qty, _content.Executable?.ItemRecords) : 0;
        if (earned > 0 && _shopSellMode)
        {
            _activeShop = BuildShopForCurrentMode();
            _selectedShopIndex = _activeShop.Stock.Count > 0 ? Math.Clamp(_selectedShopIndex, 0, _activeShop.Stock.Count - 1) : 0;
        }
        _shopStatus = earned > 0 ? $"Sold x{qty} for +{earned} Gella!" : "You do not hold any of that item to sell.";
        PlayRetailUiSfx(earned > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshShopOverlay();
        return earned;
    }

    private void RefreshShopOverlay()
    {
        if (_shopLabel is null || _activeShop is not { } shop || _content.Catalog is not { } catalog) return;
        if (_shopTabLabel is not null) _shopTabLabel.Text = ShopNames[Math.Clamp(_shopKind, 0, ShopNames.Length - 1)];
        var listings = shop.DescribeStock(catalog);
        string tabs = string.Join("  ", ShopNames.Select((n, idx) => idx == _shopKind ? $">>{n}<<" : n));
        string shopTitle = ShopNames[_shopKind].ToUpperInvariant();
        string buyOrSellTag = _shopSellMode
            ? (_content.Executable is { ShopAndServiceLabels.Count: > 1 } ? _content.Executable.ShopAndServiceLabels[1] : "Sell Item")
            : (_content.Executable is { ShopAndServiceLabels.Count: > 0 } ? _content.Executable.ShopAndServiceLabels[0] : "Buy Item");
        string guildBadges = (_content.World.HasGoldLicense ? "  [GOLD LICENSE -50%]" : "")
            + (_shopKind == 1 && _content.World.HasBlackPass ? "  [BLACK PASS]" : "");
        var lines = new List<string>
        {
            _shopKind == 1
                ? $"=== FILGAIA {shopTitle} ({buyOrSellTag}) ===  Gella: {_content.World.Gella}G  Fossils: {_content.World.GetItemCount(Wild3ItemIds.DragonFossil)}{guildBadges}  [F] Appraise [B] 2->Dup"
                : $"=== FILGAIA {shopTitle} ({buyOrSellTag}) ===   Gella: {_content.World.Gella}G{guildBadges}",
            tabs,
            "--------------------------------------------------------------",
        };
        if (listings.Count == 0 && _shopSellMode)
        {
            lines.Add("  (No sellable items held.)");
        }
        for (int i = 0; i < listings.Count; i++)
        {
            Wild3ShopListing item = listings[i];
            string mark = i == _selectedShopIndex ? ">>" : "  ";
            int held = _content.World.GetItemCount(item.ItemId);
            if (_shopSellMode)
            {
                lines.Add($"{mark} {item.Name,-16} Sell:{item.SellPrice,5}G  (Held: {held})");
            }
            else
            {
                string afford = held >= 99 ? "[MAX]" : (_content.World.Gella >= item.BuyPrice ? "[OK]" : "[--]");
                lines.Add($"{mark} {item.Name,-16} Buy:{item.BuyPrice,4}G {afford}  Sell:{item.SellPrice,4}G  (Held: {held})");
            }
        }
        if (_selectedShopIndex >= 0 && _selectedShopIndex < listings.Count)
        {
            Wild3ShopListing selItem = listings[_selectedShopIndex];
            string catTag = _shopSellMode ? "[SELL]" : _shopKind switch { 1 => "[RARE]", 2 => "[GEAR]", 3 => "[CURE]", _ => "[ITEM]" };
            int selHeld = _content.World.GetItemCount(selItem.ItemId);
            string bal;
            if (_shopSellMode)
            {
                int maxSell = shop.MaxSellable(_content.World, selItem.ItemId, _content.Executable?.ItemRecords);
                long afterSell = Math.Min((long)Wild3EventVm.MaxGella, (long)_content.World.Gella + selItem.SellPrice);
                bal = $"After Sell: {afterSell}G  (Max Sell: {maxSell})";
            }
            else
            {
                int maxBuy = shop.MaxBuyable(_content.World, _selectedShopIndex);
                bal = selHeld >= 99
                    ? "Inventory full (99/99)"
                    : (_content.World.Gella >= selItem.BuyPrice
                        ? $"After Buy: {_content.World.Gella - selItem.BuyPrice}G  (Max Buy: {maxBuy})"
                        : $"Need +{selItem.BuyPrice - _content.World.Gella}G");
            }
            lines.Add("--------------------------------------------------------------");
            lines.Add($"{catTag} {selItem.Name}  -  {bal}");
            string gearSum = _content.World.FormatGearSummary(selItem.ItemId);
            if (gearSum.Length > 0) lines.Add($"Stats: {gearSum}");
            int gearPsId = _content.Executable?.ResolveGearPersonalSkillId(selItem.ItemId) ?? -1;
            if (gearPsId >= 0)
            {
                string psName = catalog.FormatPersonalSkillName(gearPsId);
                lines.Add($"Personal Skill: {psName}  (Attach to Medium in Camp)");
            }
            if (selItem.Description.Length > 0)
                lines.Add(selItem.Description);
        }
        lines.Add("--------------------------------------------------------------");
        string buyLbl = _content.Executable is { ShopAndServiceLabels.Count: > 7 } ? _content.Executable.ShopAndServiceLabels[0] : "Buy Item";
        string sellLbl = _content.Executable is { ShopAndServiceLabels.Count: > 7 } ? _content.Executable.ShopAndServiceLabels[1] : "Sell Item";
        lines.Add(_shopSellMode ? $"[U/D] Select  [O] {sellLbl}  [R1] x5  [X/Tri] Close" : $"[L/R] Shop  [U/D] Select  [O] {buyLbl}  [R1] x5  [Sq] {sellLbl}  [L1] x5  [X/Tri] Close");
        if (_shopStatus.Length > 0) lines.Add(_shopStatus);
        _shopLabel.Text = string.Join("\n", lines);
    }

    /// <summary>Toggles master audio mute on <see cref="RetailContent"/> and updates stage audio players.</summary>
    public bool ToggleAudioMute()
    {
        _content.AudioMuted = !_content.AudioMuted;
        _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
        _audio?.AdvancePresentation();
        return _content.AudioMuted;
    }

    public Wild3Transport CycleFieldTransport()
    {
        int cur = (int)_content.World.ActiveTransport;
        for (int step = 1; step <= 4; step++)
        {
            var next = (Wild3Transport)((cur + step) % 4);
            if (_content.World.SetTransport(next))
            {
                SyncFieldTransportVisual();
                if (InOverworld)
                {
                    ApplyOverworldTransportMountSideEffects(next);
                    PlayOverworldTransportBgm(next);
                }
                RefreshEcnHud();
                return next;
            }
        }
        return _content.World.ActiveTransport;
    }

    /// <summary>Uses a Heal Berry (item 0) from the Camp Menu on the most-injured party member.</summary>
    public int UseCampHealBerry()
    {
        bool anyNeedsHelp = false;
        foreach (Wild3PartyMember m in _content.World.Party)
            if (m.Hp < m.MaxHp || m.Status != Wild3Status.None) { anyNeedsHelp = true; break; }
        if (!anyNeedsHelp)
        {
            _campStatus = "Party HP is full and status is clear.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return 0;
        }
        var (target, usedItem, healed) = _content.World.HealBestPartyMemberOutOfBattle();
        if (target >= 0 && usedItem >= 0)
        {
            string iName = _content.Catalog is { } c && usedItem < c.ItemNames.Count ? c.ItemNames[usedItem] : $"Item #{usedItem}";
            _campStatus = healed > 0
                ? $"Used {iName} on {_content.World.Party[target].Name} (+{healed} HP)."
                : $"Used {iName} to cure {_content.World.Party[target].Name}.";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        }
        else
        {
            _campStatus = "No usable healing/revive item in inventory.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        }
        RefreshCampMenu();
        return healed;
    }

    /// <summary>Saves the authoritative campaign state from the Camp Menu.</summary>
    public int CycleCampSaveSlot(int delta)
    {
        _campSaveSlot = ((_campSaveSlot + delta) % RetailContent.SaveSlotCount + RetailContent.SaveSlotCount) % RetailContent.SaveSlotCount;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campSaveSlot;
    }

    private static readonly string[] FilgaiaLandmarks =
    [
        "Boot Hill",
        "Jolly Roger",
        "Serpent's Coils",
        "Claiborne",
        "Baskar Colony",
        "Humphrey's Peak",
        "Nightmare Castle",
        "Laxisland",
    ];

    private static readonly string[] FilgaiaLandmarkStages =
    [
        "t03.bin",
        "t07.bin",
        "d07.bin",
        "t05.bin",
        "t02.bin",
        "t04.bin",
        "d34.bin",
        "t08.bin",
    ];

    private IReadOnlyList<Wild3WorldMapPin> _worldMapPins = [];

    private IReadOnlyList<Wild3WorldMapPin> EnsureWorldMapPins()
    {
        if (_worldMapPins.Count == 0 && _map is not null && _content.Executable is { } exe)
            _worldMapPins = _map.ResolveWorldMapPins(exe, _content.Interpreter?.EventData);
        return _worldMapPins;
    }

    /// <summary>
    /// Enters any of Filgaia's 88 retail World Map pins using its Stage 0 (<c>STG/STGEVTD.BIN</c>) <c>Op 0x10</c>
    /// stage/slice warp or <c>Op 0x1C</c> Telepath Tower formation battle.
    /// </summary>
    public bool TravelToWorldMapPin(Wild3WorldMapPin pin)
    {
        if (pin.EntryWarp is { } warp && _content.Interpreter is { Stages: { } stages }
            && warp.StageModule > 0 && warp.StageModule < stages.Count)
        {
            if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
            _content.World.DiscoverWorldMapEntry(pin.Entry);
            string targetStage = stages[warp.StageModule].Name;
            _campStatus = $"Teleport Orb -> {pin.Name}";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            Load(targetStage, warp.MapSlice);
            return true;
        }
        if (pin.BattleFormationId > 0 && _content.Executable is { } exe)
        {
            IReadOnlyList<int> monsters = exe.FormationMonsters(pin.BattleFormationId);
            if (monsters.Count > 0)
            {
                if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                var arr = new int[monsters.Count];
                for (int i = 0; i < monsters.Count; i++) arr[i] = monsters[i];
                Scenes.Battle.BattleScene battle = StartBattleOverlay(Wild3EncounterInitiative.Normal, arr, pin.BattleFormationId, pin.BattleArenaId);
                battle.BattleFinished += outcome =>
                {
                    if (outcome == Wild3BattleOutcome.Victory && pin.Entry.ClearedFlag >= 0)
                        _content.World[pin.Entry.ClearedFlag] = 1;
                };
                return true;
            }
        }
        return false;
    }

    private Wild3WorldMapPin? FindWorldMapPinByName(string name, string? fallbackStageName = null)
    {
        IReadOnlyList<Wild3WorldMapPin> pins = EnsureWorldMapPins();
        foreach (Wild3WorldMapPin pin in pins)
            if (string.Equals(pin.Name, name, StringComparison.OrdinalIgnoreCase))
                return pin;
        if (!string.IsNullOrEmpty(fallbackStageName) && _content.Interpreter is { Stages: { } stages })
        {
            foreach (Wild3WorldMapPin pin in pins)
                if (pin.EntryWarp is { } w && w.StageModule > 0 && w.StageModule < stages.Count
                    && string.Equals(stages[w.StageModule].Name, fallbackStageName, StringComparison.OrdinalIgnoreCase))
                    return pin;
        }
        return null;
    }

    private string FormatLandmarkCoords(int idx)
    {
        string? stageHint = idx >= 0 && idx < FilgaiaLandmarkStages.Length ? FilgaiaLandmarkStages[idx] : null;
        if (idx >= 0 && idx < FilgaiaLandmarks.Length && FindWorldMapPinByName(FilgaiaLandmarks[idx], stageHint) is { } pin)
            return $"X:{pin.X:D5} Z:{pin.Z:D5}";
        return idx >= 0 && idx < FilgaiaLandmarkCoords.Length ? FilgaiaLandmarkCoords[idx] : "";
    }

    private static readonly string[] FilgaiaLandmarkCoords =
    [
        "X:11200 Z:14800",
        "X:09400 Z:19600",
        "X:13100 Z:16200",
        "X:18400 Z:12900",
        "X:21500 Z:08400",
        "X:06800 Z:07200",
        "X:24200 Z:21800",
        "X:15600 Z:04100",
    ];

    public void ToggleWorldMap()
    {
        if (_worldMapPanel is null) return;
        bool open = !_worldMapPanel.Visible;
        if (open)
        {
            CancelEncounterWarningOnInterrupt();
            if (_campPanel is { Visible: true })
            {
                _campPanel.Visible = false;
                _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
                _audio?.AdvancePresentation();
            }
            EnsureMenuVisibleAboveFade(_worldMapPanel);
            if (ShopOpen) CloseShop();
            if (SubsystemOverlayOpen) CloseRetailSubsystem(cancelled: true);
            _campStatus = "";
            if (_chapterCard is not null) _chapterCard.Visible = false;
            _chapterCardTimer = 0f;
            if (InOverworld) OverworldMapMode = 2;
        }
        else if (InOverworld && OverworldMapMode == 2)
        {
            // SCUS_972.03 0x00260AF8..0x00260B54: Cancel from World Map (mode 2) drops to mode 1 if #30 MapScope is held, else mode 0.
            OverworldMapMode = _content.World.HasMapScope ? 1 : 0;
        }
        _worldMapPanel.Visible = open;
        PlayRetailUiSfx(open ? Wild3Executable.UiWindowOpenSfxId : Wild3Executable.UiCancelSfxId);
        if (open) RefreshWorldMapOverlay();
        SyncOverworldLandmarks3D();
        UpdateCompassHud();
    }

    /// <summary>
    /// Retail Filgaia Overworld <c>Select</c> (<c>DisplayMap</c>) cycle (<c>SCUS_972.03 0x00260A40..0x00260E24</c>):
    /// advances <see cref="OverworldMapMode"/> through <c>0 -> 1 -> 2 -> 3 -> 0</c>, skipping modes not unlocked by
    /// <c>#30 MapScope</c> / <c>#31 WorldScreen</c> (<see cref="Wild3World.IsOverworldMapModeUnlocked"/>).
    /// </summary>
    public int CycleOverworldMapMode()
    {
        if (!InOverworld) return OverworldMapMode;
        int next = OverworldMapMode;
        for (int step = 1; step <= 4; step++)
        {
            int cand = (OverworldMapMode + step) % 4;
            if (_content.World.IsOverworldMapModeUnlocked(cand))
            {
                next = cand;
                break;
            }
        }
        if (next == OverworldMapMode) return OverworldMapMode;
        int prev = OverworldMapMode;
        OverworldMapMode = next;
        if (next == 2)
        {
            if (_worldMapPanel is not null && !_worldMapPanel.Visible)
            {
                CancelEncounterWarningOnInterrupt();
                if (_campPanel is { Visible: true })
                {
                    _campPanel.Visible = false;
                    _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
                    _audio?.AdvancePresentation();
                }
                EnsureMenuVisibleAboveFade(_worldMapPanel);
                if (ShopOpen) CloseShop();
                if (SubsystemOverlayOpen) CloseRetailSubsystem(cancelled: true);
                _campStatus = "";
                if (_chapterCard is not null) _chapterCard.Visible = false;
                _chapterCardTimer = 0f;
                _worldMapPanel.Visible = true;
                RefreshWorldMapOverlay();
                SyncOverworldLandmarks3D();
            }
            PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        }
        else if (prev == 2 && _worldMapPanel is { Visible: true })
        {
            _worldMapPanel.Visible = false;
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
            SyncOverworldLandmarks3D();
        }
        else
        {
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        }
        UpdateCompassHud();
        return OverworldMapMode;
    }

    public int SelectWorldMapLandmark(int delta)
    {
        int n = FilgaiaLandmarks.Length;
        _worldMapSelection = ((_worldMapSelection + delta) % n + n) % n;
        _campStatus = "";
        PlayRetailUiSfx(Wild3Executable.WorldMapLandmarkSfxId);
        RefreshWorldMapOverlay();
        return _worldMapSelection;
    }

    public bool TravelToSelectedLandmark()
    {
        if (_worldMapSelection < 0 || _worldMapSelection >= FilgaiaLandmarks.Length) return false;
        if (!_content.World.IsLocationDiscovered(_worldMapSelection))
        {
            _campStatus = $"Landmark #{_worldMapSelection + 1} is undiscovered. Press [L2] Radar Search!";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshWorldMapOverlay();
            return false;
        }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        string target = FilgaiaLandmarkStages[_worldMapSelection];
        _campStatus = $"Teleport Orb -> {FilgaiaLandmarks[_worldMapSelection]}";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        Load(target);
        return true;
    }

    private void RefreshWorldMapOverlay()
    {
        if (_worldMapLabel is null) return;
        int discovered = _content.World.DiscoveredLandmarkCount;
        if (_worldMapDiscoveryBar is not null) _worldMapDiscoveryBar.Value = discovered;
        if (_worldMapCompletionBar is not null) _worldMapCompletionBar.Value = _content.World.CompletionPercent;
        // The retail's world map's own row: the gold star and the number of warp stars the
        // player holds.  The star is the inline UI icon 155 (the longplay at WA3 part 2, t=3729 s
        // shows it as a gold five pointed star).
        if (_worldMapWarpStarIcon is { } starIcon && starIcon.Texture is null
            && _content.LoadInterfaceIcon(WorldMapWarpStarIcon) is { } starTex)
            starIcon.Texture = starTex;
        if (_worldMapWarpStarCount is not null)
            _worldMapWarpStarCount.Text = _content.World.GetItemCount(Wild3ItemIds.WarpStar).ToString();
        // The row is placed in the game's own coordinates: the star at game x 208 and y 44,
        // the words at 225 and the count at 402.
        LayoutWorldMapBarRow();
        string locLbl = RetailLocationName.Length > 0 ? RetailLocationName : (StageTitle.Length > 0 ? StageTitle : "Filgaia");
        var lines = new List<string>
        {
            $"FILGAIA WORLD MAP & TELEPORT ORB   [Discovered: {discovered}/{FilgaiaLandmarks.Length}]   [Map: {_content.World.WorldMapExplorationPercent}%]",
            $"Location: {locLbl}   Ride: {_content.World.ActiveTransportUpgradeSummary()} ({_content.World.UnlockedTransportCount}/4)",
            "----------------------------------------------------------------",
        };
        // The retail world map lists its REGIONS on the right of the map (the longplay shows
        // Midland Station, Westwood, East Highlands, Dune Canyon and Southfarm, with the chosen
        // one in a lighter box -- SCUS_972.03 0x002D7158 entries 53 onwards, drawn by
        // 0x0029ED60..0x0029EDEC), then the landmarks below.
        if (_content.Executable is { WorldMapRegionNames.Count: >= 58 } regionNames)
        {
            _worldMapRegions?.SetRegions(regionNames.WorldMapRegionNames, _worldMapRegionCursor);
            // The list is drawn in the game screen's own coordinates: the 448 game pixels of height
            // map to the viewport's height, and the right panel's border sits at game x 355 and y 90.
            // The camp tab bar the retail keeps at the top of the world map.
            if (_worldMapCampBar is { } wmBar && GetViewport() is { } wmBarViewport
                && wmBarViewport.GetVisibleRect().Size.Y > 0f)
            {
                float wmBarScale = wmBarViewport.GetVisibleRect().Size.Y / 448f;
                wmBar.GameScale = wmBarScale;
                wmBar.GameLeft = (wmBarViewport.GetVisibleRect().Size.X / wmBarScale - 640f) / 2f;
                wmBar.SetActivePage(_campPage);
            }
            if (_worldMapRegions is { } wmRegions && GetViewport() is { } wmViewport)
            {
                // The region list is drawn in the GAME SCREEN's own coordinates: the screen is
                // scaled to the viewport and centred in it, and the right panel's border is at
                // game x 355.  The list hangs off the screen rather than off the world map's
                // window, which the repo places in the middle of the viewport.
                float wmScale = wmViewport.GetVisibleRect().Size.Y / 448f;
                wmRegions.GameScale = wmScale;
                float wmScreenLeft = (wmViewport.GetVisibleRect().Size.X / wmScale - 640f) / 2f;
                wmRegions.Position = new Vector2(
                    (wmScreenLeft + WorldMapRegionList.PanelX) * wmScale,
                    WorldMapRegionList.PanelY * wmScale);
                wmRegions.Size = new Vector2(640f * wmScale, 448f * wmScale);
                wmRegions.SetAsTopLevel(true);
            }
            lines.Add("");
        }
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            string cursor = i == _worldMapSelection ? ">>" : "  ";
            bool found = _content.World.IsLocationDiscovered(i);
            bool here = found && string.Equals(FilgaiaLandmarkStages[i], StageName, StringComparison.OrdinalIgnoreCase);
            string title = found ? FilgaiaLandmarks[i] : "??? (Hidden Landmark)";
            string coords = FormatLandmarkCoords(i);
            string tag = found ? $"{coords}  {(here ? "[HERE]" : "[READY]")}" : "[HIDDEN - Radar L2]";
            lines.Add($"{cursor} {i + 1}. {title,-23} {tag}");
        }
        IReadOnlyList<Wild3WorldMapPin> allPins = EnsureWorldMapPins();
        if (allPins.Count > 0)
        {
            int[] catFound = new int[4], catTotal = new int[4];
            int wmFound = 0, wmCleared = 0;
            foreach (Wild3WorldMapPin pin in allPins)
            {
                int ci = Math.Clamp((int)pin.Entry.Category, 0, 3);
                catTotal[ci]++;
                if (_content.World.IsWorldMapEntryDiscovered(pin.Entry)) { wmFound++; catFound[ci]++; }
                if (_content.World.IsWorldMapEntryCleared(pin.Entry)) wmCleared++;
            }
            IReadOnlyList<string>? catLabels = _content.Executable?.WorldMapCategoryLabels;
            string lTown = catLabels is { Count: > 0 } && catLabels[0].Length > 0 ? catLabels[0] : "Town";
            string lDung = catLabels is { Count: > 1 } && catLabels[1].Length > 0 ? catLabels[1] : "Dungeon";
            string lPuz = catLabels is { Count: > 2 } && catLabels[2].Length > 0 ? catLabels[2] : "Millennium Puzzle";
            string lTwr = catLabels is { Count: > 3 } && catLabels[3].Length > 0 ? catLabels[3] : "Telepath Tower";
            lines.Add($"Filgaia Directory: {wmFound}/{allPins.Count} Found, {wmCleared} Cleared  [{lTown}:{catFound[0]}/{catTotal[0]} {lDung}:{catFound[1]}/{catTotal[1]} {lPuz}:{catFound[2]}/{catTotal[2]} {lTwr}:{catFound[3]}/{catTotal[3]}]");
        }
        else if (_content.Executable is { WorldMapDirectory.Count: > 0 } wmExe)
        {
            int wmFound = 0, wmCleared = 0;
            foreach (Wild3WorldMapEntry entry in wmExe.WorldMapDirectory)
            {
                if (_content.World.IsWorldMapEntryDiscovered(entry)) wmFound++;
                if (_content.World.IsWorldMapEntryCleared(entry)) wmCleared++;
            }
            lines.Add($"Filgaia Directory: {wmFound}/{wmExe.WorldMapDirectory.Count} Discovered   {wmCleared}/{wmExe.WorldMapDirectory.Count} Cleared");
        }
        lines.Add("----------------------------------------------------------------");
        if (_worldMapSelection >= 0 && _worldMapSelection < FilgaiaLandmarks.Length)
        {
            bool selFound = _content.World.IsLocationDiscovered(_worldMapSelection);
            bool selHere = selFound && string.Equals(FilgaiaLandmarkStages[_worldMapSelection], StageName, StringComparison.OrdinalIgnoreCase);
            lines.Add(selFound
                ? $"Target: {FilgaiaLandmarks[_worldMapSelection]}  {FormatLandmarkCoords(_worldMapSelection)}  -  {(selHere ? "[HERE] Already here" : "[O] Teleport")}"
                : $"Target: Landmark #{_worldMapSelection + 1} (Hidden)  -  Press [L2] Radar Search to Reveal");
        }
        if (_campStatus.Length > 0) lines.Add($"Status: {_campStatus}");
        lines.Add("[U/D] Select  [O] Teleport  [L1] Ride  [Sq] 3D Overworld  [L2] Radar  [R2] Close");
        _worldMapLabel.Text = string.Join("\n", lines);
        // The retail's world map is a window of its own: it shows the map's art, its own row
        // and the region list, and none of the repo's debug text.  The longplay (WA3 part 2,
        // t=3729 s) shows no text beyond the region's names.
        if (_worldMapLabel is not null) _worldMapLabel.Visible = false;
    }

    /// <summary>Loads STG/STGMAP.BIN slice 0 (the 372-cell, 39-mesh 3D Filgaia Overworld) with Radar pop-up landmarks.</summary>
    public void EnterFilgaiaOverworld()
    {
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        Load(StageName.Length > 0 ? StageName : "t03.bin", overrideSlice: 0);
        InOverworld = true;
        _name.Text = "Filgaia Overworld";
        ShowChapterTitleCard("FILGAIA OVERWORLD", "Use Radar [L2] to Reveal Hidden Landmarks");
        SpawnOverworldLandmarks3D();
        PlayOverworldTransportBgm(_content.World.ActiveTransport);
        RefreshEcnHud();
    }

    /// <summary>Plays the retail Filgaia Overworld BGM for <paramref name="transport"/> (<c>SCUS_972.03 0x00139790..0x0013A750</c>) and records <c>V[110]</c>.</summary>
    private void PlayOverworldTransportBgm(Wild3Transport transport)
    {
        int track = _content.World.ResolveOverworldBgm(transport);
        if (track < 0) return;
        WriteScriptRegister(Wild3World.StageBgmRegister, track);
        _content.World.UnlockMusicBoxTrack(track);
        if (_audio is not null && _content.LoadBgmTrack(track, maxSeconds: 0) is { } bgm)
            _audio.PlayMusic(bgm, $"bgm:{track}", _content.EffectiveBgmVolumeLinear);
    }

    /// <summary>
    /// Dynamically streams the surrounding 3x3 Planet Filgaia terrain patch from <c>STG/STGOUT.BIN</c> (16x16 grid,
    /// textured with <c>STG/STGMAP.BIN</c> slice 902) whenever the player crosses a 400-unit tile boundary.
    /// </summary>
    public bool StreamOverworldTerrainForPosition(Vector3 playerPos)
    {
        if (!InOverworld || _overworldLandmarksRoot is null || !GodotObject.IsInstanceValid(_overworldLandmarksRoot)) return false;
        int dtx = (int)MathF.Floor((playerPos.X - _overworldOrigin.X + 200f) / 400f);
        int dtz = (int)MathF.Floor((playerPos.Z - _overworldOrigin.Z + 200f) / 400f);
        int tx = ((8 + dtx) % 16 + 16) % 16;
        int tz = ((5 + dtz) % 16 + 16) % 16;
        if (tx == _overworldStreamTileX && tz == _overworldStreamTileZ && _overworldTerrainNode is not null && GodotObject.IsInstanceValid(_overworldTerrainNode))
            return false;
        if (_content.BuildRetailOverworldTerrainMesh(new Vector3(dtx * 1600f, 0f, dtz * 1600f)) is not { } overworldMesh)
            return false;
        foreach (Node child in _field.GetChildren())
            if (child is MeshInstance3D mi) mi.Visible = false;
        Aabb b = overworldMesh.GetAabb();
        Vector3 center = b.GetCenter();
        var nearFloorYs = new List<float>();
        var floorYs = new List<float>();
        for (int s = 0; s < overworldMesh.GetSurfaceCount(); s++)
        {
            Godot.Collections.Array arrays = overworldMesh.SurfaceGetArrays(s);
            if (arrays.Count <= (int)Mesh.ArrayType.Vertex) continue;
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int vi = 0; vi + 2 < verts.Length; vi += 3)
            {
                Vector3 v0 = verts[vi], v1 = verts[vi + 1], v2 = verts[vi + 2];
                Vector3 n = (v1 - v0).Cross(v2 - v0);
                float len = n.Length();
                if (len < 20f || MathF.Abs(n.Y) / len < 0.78f) continue;
                float avgY = (v0.Y + v1.Y + v2.Y) / 3f;
                if (avgY <= b.Position.Y + b.Size.Y * 0.55f) floorYs.Add(avgY);
                float dx = (v0.X + v1.X + v2.X) / 3f - center.X;
                float dz = (v0.Z + v1.Z + v2.Z) / 3f - center.Z;
                if (dx * dx + dz * dz <= 450f * 450f) nearFloorYs.Add(avgY);
            }
        }
        if (nearFloorYs.Count > 0) floorYs = nearFloorYs;
        float floorY = b.Position.Y;
        if (floorYs.Count > 0) { floorYs.Sort(); floorY = floorYs[floorYs.Count / 2]; }
        const float sc = OverworldSceneScale;
        if (!_overworldBaseYInitialized)
        {
            Wild3OverworldTerrainSample originSample = _content.SampleOverworldTerrain(OverworldStartPs2X, OverworldStartPs2Z);
            float anchorTerrainY = originSample.Valid ? -originSample.Ps2Y : floorY;
            _overworldTerrainBaseY = _overworldOrigin.Y - anchorTerrainY * sc;
            _overworldBaseYInitialized = true;
        }
        float expectedCenterX = ((8 + dtx) * 1600f + 800f);
        float expectedCenterZ = ((5 + dtz) * 1600f + 800f);
        // Use exact tile-grid alignment when the 3x3 patch does not wrap across the 25600 edge, falling back to AABB center on wrap.
        float alignX = MathF.Abs(center.X - expectedCenterX) < 1600f ? expectedCenterX : center.X;
        float alignZ = MathF.Abs(center.Z - expectedCenterZ) < 1600f ? expectedCenterZ : center.Z;
        Vector3 patchPos = new Vector3(_overworldOrigin.X + dtx * 400f - alignX * sc, _overworldTerrainBaseY - 0.4f, _overworldOrigin.Z + dtz * 400f - alignZ * sc);
        if (_overworldTerrainNode is null || !GodotObject.IsInstanceValid(_overworldTerrainNode))
        {
            _overworldTerrainNode = new MeshInstance3D
            {
                Name = "FilgaiaOverworldTerrain",
                Mesh = overworldMesh,
                Scale = new Vector3(sc, sc, sc),
                Position = patchPos,
            };
            _overworldLandmarksRoot.AddChild(_overworldTerrainNode);
        }
        else
        {
            _overworldTerrainNode.Mesh = overworldMesh;
            _overworldTerrainNode.Position = patchPos;
        }
        _overworldStreamTileX = tx;
        _overworldStreamTileZ = tz;
        return true;
    }

    private void SpawnOverworldLandmarks3D()
    {
        if (_overworldLandmarksRoot is not null && GodotObject.IsInstanceValid(_overworldLandmarksRoot))
            _overworldLandmarksRoot.QueueFree();
        _overworldLandmarksRoot = new Node3D { Name = "OverworldLandmarks" };
        _overworldTerrainNode = null;
        _overworldBaseYInitialized = false;
        _overworldStreamTileX = int.MinValue;
        _overworldStreamTileZ = int.MinValue;
        Vector3 origin = _field.Actors.TryGetValue("0", out Node3D? pNode) ? pNode.Position : Vector3.Zero;
        _overworldOrigin = origin;
        _overworldLandmarksRoot.AddChild(new DirectionalLight3D
        {
            Name = "FilgaiaOverworldSun",
            RotationDegrees = new Vector3(-48f, 35f, 0f),
            LightEnergy = 1.65f,
            LightColor = new Color(1.0f, 0.94f, 0.82f),
        });
        StreamOverworldTerrainForPosition(origin);
        // Resolve each landmark's retail 3D pool model from outmap.bin (STG/STGEVTD.BIN stage 0 -> STG/STGMAP.BIN slice 0 blk[16]).
        var stageToPool = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (_content.Interpreter is { } interp && interp.EventData.Images.Count > 0)
        {
            Wild3EventImage outImg = interp.EventData.ImageAt(0);
            var probeVm = new Wild3EventVm();
            int limit = Math.Min(78, outImg.ActorDefinitions.Count - 1);
            for (int e = 1; e <= limit; e++)
            {
                Wild3OverworldEntryTarget tgt = probeVm.InspectEntryTarget(outImg, e);
                if (tgt.Warp is { } w && w.StageModule >= 0 && w.StageModule < interp.Stages.Count)
                {
                    string targetStage = interp.Stages[w.StageModule].Name;
                    int slot = outImg.ActorDefinitions[e].ModelSlot;
                    if (slot >= 0 && !stageToPool.ContainsKey(targetStage))
                        stageToPool[targetStage] = Wild3Map.SharedPoolModels + slot;
                }
            }
        }
        // Anchor landmark bearings and proportional distances to retail STG/STGMAP.BIN Slice 204 World Map coordinates.
        const float anchorX = 15400f;
        const float anchorZ = 9800f;
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            string stageHint = i < FilgaiaLandmarkStages.Length ? FilgaiaLandmarkStages[i] : "";
            float angle = i * (MathF.PI * 2f / FilgaiaLandmarks.Length);
            float radius = 110f + (i % 2) * 45f;
            if (FindWorldMapPinByName(FilgaiaLandmarks[i], stageHint) is { } pin)
            {
                float dx = pin.X - anchorX;
                float dz = pin.Z - anchorZ;
                float rawDist = MathF.Sqrt(dx * dx + dz * dz);
                if (rawDist > 1f)
                {
                    angle = MathF.Atan2(dz, dx);
                    radius = Math.Clamp(rawDist / 68f, 92f, 205f);
                }
            }
            var marker = new Node3D
            {
                Name = $"Landmark_{i}",
                Position = new Vector3(origin.X + MathF.Cos(angle) * radius, origin.Y, origin.Z + MathF.Sin(angle) * radius),
                Visible = _content.World.IsLocationDiscovered(i),
            };
            int poolModel = i < FilgaiaLandmarkStages.Length && stageToPool.TryGetValue(FilgaiaLandmarkStages[i], out int pm)
                ? pm
                : Wild3Map.SharedPoolModels;
            ArrayMesh? retailMesh = _content.LoadOverworldLandmarkMesh(poolModel)
                ?? _content.LoadOverworldLandmarkMesh(Wild3Map.SharedPoolModels);
            if (retailMesh is not null)
            {
                Aabb bb = retailMesh.GetAabb();
                float maxDim = MathF.Max(1f, MathF.Max(bb.Size.Y, MathF.Max(bb.Size.X, bb.Size.Z) * 0.6f));
                float scale = 24f / maxDim;
                Vector3 center = bb.GetCenter();
                marker.AddChild(new MeshInstance3D
                {
                    Name = "RetailLandmarkMesh",
                    Mesh = retailMesh,
                    Scale = new Vector3(scale, scale, scale),
                    Position = new Vector3(-center.X * scale, -bb.Position.Y * scale, -center.Z * scale),
                });
            }
            marker.AddChild(new Label3D
            {
                Text = FilgaiaLandmarks[i],
                Position = new Vector3(0f, 28f, 0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                PixelSize = 0.16f,
                FontSize = 28,
                Modulate = new Color(1.0f, 0.94f, 0.68f),
                OutlineModulate = Colors.Black,
                OutlineSize = 8,
            });
            _overworldLandmarksRoot.AddChild(marker);
        }
        _field.AddChild(_overworldLandmarksRoot);
        SyncOverworldLandmarks3D();
    }

    private void SyncOverworldLandmarks3D()
    {
        int vis = 0;
        if (_overworldLandmarksRoot is null || !GodotObject.IsInstanceValid(_overworldLandmarksRoot))
        {
            VisibleOverworldLandmarks = 0;
            return;
        }
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            if (_overworldLandmarksRoot.GetNodeOrNull<Node3D>($"Landmark_{i}") is { } marker)
            {
                bool discovered = _content.World.IsLocationDiscovered(i);
                marker.Visible = discovered;
                foreach (Node child in marker.GetChildren())
                    if (child is Label3D tag) tag.Visible = discovered && !WorldMapOpen;
                if (discovered) vis++;
            }
        }
        VisibleOverworldLandmarks = vis;
    }

    /// <summary>Enters the nearest discovered 3D Overworld landmark within walk-in range, returning its stage name or empty.</summary>
    public string TryEnterNearbyOverworldLandmark(float maxDistance = 65f)
    {
        if (!InOverworld || _overworldLandmarksRoot is null || !_field.Actors.TryGetValue("0", out Node3D? pNode)) return "";
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            if (!_content.World.IsLocationDiscovered(i)) continue;
            if (_overworldLandmarksRoot.GetNodeOrNull<Node3D>($"Landmark_{i}") is { Visible: true } marker
                && marker.Position.DistanceTo(pNode.Position) <= maxDistance)
            {
                string target = FilgaiaLandmarkStages[i];
                Load(target);
                return target;
            }
        }
        return "";
    }

    /// <summary>Most recent Overworld actor entry discovered within the retail <c>315.0f</c> PS2 Search radius (<c>SCUS_972.03 0x00231318</c>), or <c>-1</c>.</summary>
    public int LastOverworldSearchHitActor { get; private set; } = -1;

    /// <summary>
    /// Scans active Overworld actors within the retail <c>315.0f</c> PS2 Euclidean Search radius (<c>SCUS_972.03 0x00231318..0x00231368</c>)
    /// using <see cref="Wild3World.IsWithinRetailOverworldSearchRadius"/>, returning the nearest matching actor entry (or <c>-1</c>).
    /// </summary>
    public int FindNearestOverworldSearchActor()
    {
        if (!InOverworld || _eventImage is not { } owImg || _eventPoints.Count == 0) return -1;
        (float px, float pz) = CurrentOverworldPs2Position();
        int bestEntry = -1;
        float bestDistSq = float.MaxValue;
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= owImg.ActorDefinitions.Count) continue;
            if (!Wild3World.IsWithinRetailOverworldSearchRadius(px, pz, pt.X, pt.Z)) continue;
            Wild3StageActorDef def = owImg.ActorDefinitions[pt.Entry];
            if (def.Flag0 >= 0 && def.Flag0 < _content.World.ValueCount && _content.World[def.Flag0] != 0) continue;
            float dx = pt.X - px, dz = pt.Z - pz;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestDistSq)
            {
                bestDistSq = d2;
                bestEntry = pt.Entry;
            }
        }
        return bestEntry;
    }

    public string PingFilgaiaSearch()
    {
        LastOverworldSearchHitActor = FindNearestOverworldSearchActor();
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            if (!_content.World.IsLocationDiscovered(i))
            {
                _content.World.DiscoverLocation(i);
                string found = FilgaiaLandmarks[i];
                string? stageHint = i < FilgaiaLandmarkStages.Length ? FilgaiaLandmarkStages[i] : null;
                if (FindWorldMapPinByName(found, stageHint) is { } foundPin)
                    _content.World.DiscoverWorldMapEntry(foundPin.Entry);
                _campStatus = $"RADAR PING: Discovered {found}!";
                _toolFeedback = _campStatus;
                _toolFeedbackTimer = 2.0f;
                SpawnFieldToolEffect(Wild3Tool.Radar);
                SyncOverworldLandmarks3D();
                PlayRetailUiSfx(Wild3Executable.DiscoveryFanfareSfxId);
                if (InOverworld && !CampMenuOpen && !WorldMapOpen && !ShopOpen)
                    ShowChapterTitleCard("LANDMARK DISCOVERED!", $"{found}  ({FormatLandmarkCoords(i)})  -  Approach to Enter", 2.6f);
                RefreshEcnHud();
                return found;
            }
        }
        if (_content.World.HasItemScope)
        {
            _content.World.SetItemCount(Wild3ItemIds.HealBerry, _content.World.GetItemCount(Wild3ItemIds.HealBerry) + 1);
            _campStatus = "ITEM SCOPE PING: Found hidden Heal Berry on Filgaia!";
            _toolFeedback = _campStatus;
            _toolFeedbackTimer = 2.0f;
            SpawnFieldToolEffect(Wild3Tool.Radar);
            // SCUS_972.03 0x001B7D50..0x001B7DAC: Heal Berry (#0) has Flags1 & 0x40 == 0 -> plays ItemGetSfxId (0x800B).
            PlayRetailUiSfx(_content.Executable?.ItemPickupSfxId(Wild3ItemIds.HealBerry) ?? Wild3Executable.ItemGetSfxId);
            RefreshEcnHud();
            return "Heal Berry";
        }
        _campStatus = "RADAR PING: All Filgaia landmarks discovered.";
        RefreshEcnHud();
        return "";
    }

    private static readonly int[] CampGearCycle = [-1, Wild3ItemIds.Moonstone, Wild3ItemIds.WeatherVane, Wild3ItemIds.GoddessIdol, Wild3ItemIds.SheriffStar];

    /// <summary>Cycles the lead character's equipped protective Gear in the Camp Menu.</summary>
    public int CycleCampGear()
    {
        if (_content.World.Party.Count == 0) return -1;
        int leader = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        int cur = _content.World.Party[leader].EquippedGearId;
        int idx = Array.IndexOf(CampGearCycle, cur);
        int next = CampGearCycle[(idx + 1) % CampGearCycle.Length];
        _content.World.EquipGear(leader, next);
        Wild3Gear gear = Wild3World.ResolveGear(next);
        string summary = _content.World.FormatGearSummary(next);
        _campStatus = $"{_content.World.Party[leader].Name} equipped {gear.Name}{(summary.Length > 0 ? " " + summary : "")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return next;
    }

    /// <summary>
    /// Attaches a held retail Gear item (<c>37..91</c>, <c>SCUS_972.03 0x002E7A88</c>) from inventory onto the active
    /// leader's primary Guardian Medium, granting its retail Personal Skill (<c>MenuHelps[2]</c>).
    /// </summary>
    public int AttachHeldGearToLeaderMedium(int specificGearId = -1)
    {
        if (_content.World.Party.Count == 0 || _content.Executable is not { } exe) return -1;
        int leader = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        Wild3PartyMember m = _content.World.Party[leader];
        int medId = m.EquippedMediumId;
        if (medId < 0)
        {
            _campStatus = RetailMenuHelp(3, "A medium has not been invoked.");
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        int gearId = specificGearId;
        if (gearId < 0)
        {
            for (int id = 37; id <= 91; id++)
                if (_content.World.GetItemCount(id) > 0 && exe.ResolveGearPersonalSkillId(id) >= 0)
                { gearId = id; break; }
        }
        if (gearId < 0)
        {
            _campStatus = "No Gear items in inventory to attach.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        int psId = _content.World.AttachGearToMedium(medId, gearId, exe);
        if (psId < 0)
        {
            _campStatus = "Cannot attach Gear (slots full or max rank reached).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        string medName = _content.Catalog is { } c && medId < c.GuardianNames.Count ? c.GuardianNames[medId] : $"Medium #{medId}";
        string gName = _content.Catalog is { } cg && gearId < cg.ItemNames.Count && cg.ItemNames[gearId].Length > 0 ? cg.ItemNames[gearId] : $"Gear #{gearId}";
        string psName = _content.Catalog?.FormatPersonalSkillName(psId) ?? $"PS #{psId}";
        _campStatus = $"Attached {gName} ({psName}) to {medName}! {RetailMenuHelp(2, "Attach a new personal skill to the medium.")}";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return psId;
    }

    /// <summary>
    /// Removes the last attached retail Gear from the active leader's primary Guardian Medium
    /// (<c>SCUS_972.03 0x0022C070..0x0022C248</c>: permanently consumes the Gear and refunds owner PS points).
    /// </summary>
    public int RemoveGearFromLeaderMedium()
    {
        if (_content.World.Party.Count == 0) return -1;
        int leader = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        int medId = _content.World.Party[leader].EquippedMediumId;
        if (medId < 0)
        {
            _campStatus = RetailMenuHelp(3, "A medium has not been invoked.");
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        IReadOnlyList<Wild3MediumGearEntry> attached = _content.World.GetMediumAttachedGears(medId);
        if (attached.Count == 0)
        {
            _campStatus = "No Gear attached to this Medium.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        int removed = _content.World.RemoveGearFromMedium(medId, attached.Count - 1, _content.Executable?.PersonalSkills);
        string medName = _content.Catalog is { } c && medId < c.GuardianNames.Count ? c.GuardianNames[medId] : $"Medium #{medId}";
        string gName = _content.Catalog is { } cg && removed >= 0 && removed < cg.ItemNames.Count && cg.ItemNames[removed].Length > 0 ? cg.ItemNames[removed] : $"Gear #{removed}";
        _campStatus = $"Removed {gName} from {medName}. {RetailMenuHelp(5, "Remove gear from medium.")}";
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
        return removed;
    }

    /// <summary>Refunds ARM tuning Gella invested on the active leader (Wild Arms 3 ARM Meister refund).</summary>
    public int RefundCampArm()
    {
        if (_content.World.Party.Count == 0) return 0;
        int leader = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        int refund = _content.World.RefundArmUpgrades(leader);
        _campStatus = refund > 0
            ? $"Refunded {refund} Gella from {_content.World.Party[leader].ArmName} upgrades!"
            : "No ARM upgrades to refund.";
        PlayRetailUiSfx(refund > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return refund;
    }

    /// <summary>Uses a Migrant Seal from Camp Page 2 to raise the party's Migrant Level.</summary>
    public bool UseCampMigrantSeal()
    {
        bool ok = _content.World.UseMigrantSealItem();
        _campStatus = ok
            ? $"Used Migrant Seal! Migrant Level raised to Lv{_content.World.EffectiveMigrantLevel}/{Wild3World.MaxMigrantLevel}!"
            : (_content.World.EffectiveMigrantLevel >= Wild3World.MaxMigrantLevel ? $"Migrant Level is already maxed (Lv{Wild3World.MaxMigrantLevel}/{Wild3World.MaxMigrantLevel})!" : "No Migrant Seals in inventory.");
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    public bool ClaimSelectedBestiaryBounty()
    {
        int id = ResolveSelectedBestiaryMonster();
        if (id < 0)
        {
            _campStatus = "Defeat a monster first to claim its Bestiary bounty.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        int reward = _content.LoadMonsterStats(id) is { } bSt ? Wild3World.CalculateBountyReward(bSt.Level) : 500;
        bool claimed = _content.World.ClaimBounty(id % 64, id, reward);
        string mName = _content.Catalog is { } cat && id < cat.MonsterNames.Count ? cat.MonsterNames[id] : $"Monster #{id}";
        _campStatus = claimed
            ? $"Bounty claimed for {mName}: +{reward} Gella, +1 EX File Key!"
            : $"Bounty for {mName} was already claimed.";
        PlayRetailUiSfx(claimed ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return claimed;
    }

    /// <summary>Reloads every party member's ARM bullets from Camp Page 0.</summary>
    public void ReloadAllCampArms()
    {
        _content.World.ReloadAllParty();
        _campStatus = "Reloaded all party ARMs!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
    }

    /// <summary>Uses a Camp Tent (Holy Root or Heal Berry) to restore full party HP, VIT, statuses, and ARMs.</summary>
    public bool UseCampTentRest()
    {
        bool ok = _content.World.UseCampTent();
        _campStatus = ok ? "Camp Tent: Full party HP, VIT & ARMs restored!" : "Need a Holy Root or Heal Berry for Camp Tent.";
        PlayRetailUiSfx(ok ? Wild3Executable.InnRestSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Toggles EX File alternate Drifter costumes from the Camp Menu (requires <see cref="Wild3ExUnlock.Costumes"/>).</summary>
    public bool ToggleCampCostumes()
    {
        if (!_content.World.ToggleAlternateCostumes())
        {
            _campStatus = "Unlock Costumes in the EX File (Title Screen) first.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        SyncFieldAvatarAppearance();
        _campStatus = _content.World.AlternateCostumesActive ? "EX File Alternate Costumes: ON!" : "EX File Alternate Costumes: OFF.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return true;
    }

    /// <summary>Starts an EX File New Game+ cycle carrying over Gella, Bestiary, Migrant Lv, and EX Keys.</summary>
    public bool StartCampNewGamePlus()
    {
        if (_content.World.TotalExFileKeys <= 0 && !_content.World.UnlockedExExtras.HasFlag(Wild3ExUnlock.NewGamePlus))
        {
            _campStatus = "Earn at least 1 EX File Key to unlock New Game+!";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        _content.World.StartNewGamePlus();
        _campStatus = "EX File New Game+ started! Bestiary, Gella & EX Keys carried over.";
        Load(NewGameStageName());
        return true;
    }

    /// <summary>True while Camp Page 0's interactive retail Item Inventory sub-screen (<c>SCUS_972.03 0x002E3390</c>) is open.</summary>
    public bool CampItemMenuOpen => CampMenuOpen && _campPage == 0 && _campItemMenuOpen;

    /// <summary>Current highlighted item row in Camp Page 0's Item Inventory sub-screen.</summary>
    public int CampItemMenuCursor => _campItemMenuCursor;

    /// <summary>
    /// The retail camp <c>Item</c> page's three-column icon grid, or null before the camp
    /// panel is built.
    /// </summary>
    public CampItemGrid? CampItemGridControl => _campItemGrid;

    /// <summary>What one row of the camp <c>Item</c> page's grid reads: the name and the count.</summary>
    public string CampItemGridRowText(int slot) => _campItemGrid?.RowText(slot) ?? string.Empty;

    /// <summary>
    /// True while the camp <c>Item</c> page hides the party cards, as the retail does: the
    /// longplay's camp <c>Item</c> page (WA3 part 2, t=3715 s) shows only the tab bar and the
    /// three columns of items.
    /// </summary>
    public bool CampPartyCardsHidden => _campPortraitStrip is not null && !_campPortraitStrip.Visible;

    /// <summary>The game's catalog, which holds the retail item names.</summary>
    public Wild3Catalog? Catalog => _content.Catalog;

    /// <summary>
    /// The retail camp <c>Item</c> submenu's three tab labels -- <c>Use</c>, <c>Move</c> and
    /// <c>Sort</c> (<c>SCUS_972.03 0x002E3390[1..3]</c>).
    /// </summary>
    public IReadOnlyList<string> CampItemMenuTabLabels => _content.Executable?.CampItemMenuLabels
        is { } lbls169 && lbls169.Count >= 4 ? lbls169.Skip(1).Take(3).ToArray() : ["Use", "Move", "Sort"];

    /// <summary>Source slot grabbed for retail Camp Item <c>Move</c> (<c>0x002E3390[2]</c>), or <c>-1</c> when idle.</summary>
    public int CampItemMoveSource => _campItemMoveSource;

    /// <summary>Opens the retail interactive Camp Item Inventory sub-screen (<c>0x002E3390</c>) on Camp Page 0.</summary>
    public void OpenCampItemInventory()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(0);
        else _campPage = 0;
        _campFormationOpen = false;
        _campForceToolsOpen = false;
        _campItemMenuOpen = true;
        _campItemMenuCursor = 0;
        _campItemMoveSource = -1;
        _campItemTab = 0;
        _campStatus = RetailCampItemHelp(0, "Apply the effects of the selected item.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 0's Item Inventory sub-screen.</summary>
    public void CloseCampItemInventory()
    {
        _campItemMenuOpen = false;
        _campItemMoveSource = -1;
        _campItemTab = 0;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>
    /// The camp Item submenu's active tab: 0 <c>Use</c>, 1 <c>Move</c>, 2 <c>Sort</c>.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x002221D50..0x00222470</c>: the retail's camp Item page draws its own row
    /// of five tabs -- the Sort submenu's entries, from the second camp label table at
    /// <c>0x002E339C</c> -- only in the submenu's state <b>3</b> (<c>li v1,3</c> and
    /// <c>bne a0,v1,0x00222460</c> at <c>0x00222370</c> and <c>0x00222374</c> skip the whole
    /// block), and the longplay's camp Item page (WA3 part 2, t=3711 s) shows the row is not
    /// there: the page carries the camp menu's own Use / Move / Sort row and nothing else.
    /// </remarks>
    public int CampItemTab => _campItemTab;

    /// <summary>
    /// Whether the camp Item page's own row of five tabs -- the Sort submenu's entries -- is
    /// showing.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x00222370..0x002223D8</c>: the retail draws that row only in the Sort
    /// submenu's state <b>3</b>, so the camp Item page's own Use / Move / Sort row is the only
    /// row the longplay shows above the list.
    /// </remarks>
    public bool CampItemSortTabsVisible => _campItemGrid?.SortTabsVisible ?? false;

    /// <summary>
    /// Chooses the camp Item submenu's tab, and shows the Sort submenu's own row of five
    /// tabs when the Sort tab is the active one.
    /// </summary>
    public void SetCampItemTab(int tab)
    {
        if (tab < 0 || tab > 2) return;
        _campItemTab = tab;
        if (tab != 2) _campItemMoveSource = -1;
        _campStatus = tab switch
        {
            1 => "Move an item.",
            2 => "Sort the items.",
            _ => "Apply the effects of the selected item.",
        };
        RefreshCampMenu();
    }

    /// <summary>
    /// Picks or commits retail Camp Item <c>Move</c> (<c>SCUS_972.03 0x002E3390[2]</c>): first call grabs the
    /// highlighted slot, second call swaps it with the current cursor slot and persists the custom order.
    /// </summary>
    public bool ToggleOrCommitCampItemMove()
    {
        int maxCount = _content.Catalog?.ItemNames.Count ?? 256;
        List<int> held = _content.World.GetSortedHeldItemIds(maxCount, _content.Executable?.ItemRecords);
        var ciLbls = _content.Executable?.CampItemMenuLabels;
        string moveLbl = ciLbls is { Count: > 2 } && ciLbls[2].Length > 0 ? ciLbls[2] : "Move";
        if (held.Count < 2)
        {
            _campItemMoveSource = -1;
            _campStatus = $"{moveLbl}: need at least 2 carried items.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        int cur = Math.Clamp(_campItemMenuCursor, 0, held.Count - 1);
        if (_campItemMoveSource < 0)
        {
            _campItemMoveSource = cur;
            int id = held[cur];
            string nm = _content.Catalog is { } cat && id < cat.ItemNames.Count && cat.ItemNames[id].Length > 0 ? cat.ItemNames[id] : $"Item #{id}";
            _campStatus = $"{RetailCampItemHelp(1, "Manually rearrange items yourself.")} ({nm})";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return true;
        }
        if (_campItemMoveSource == cur)
        {
            _campItemMoveSource = -1;
            _campStatus = $"{moveLbl} cancelled.";
            PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
            RefreshCampMenu();
            return false;
        }
        bool moved = _content.World.MoveHeldItem(_campItemMoveSource, cur, maxCount, _content.Executable?.ItemRecords);
        _campItemMoveSource = -1;
        _campStatus = moved ? $"{moveLbl}: item order updated." : $"{moveLbl} failed.";
        PlayRetailUiSfx(moved ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return moved;
    }

    /// <summary>Moves the cursor across held items in Camp Page 0's Item Inventory sub-screen.</summary>
    public int MoveCampItemCursor(int delta)
    {
        int maxCount = _content.Catalog?.ItemNames.Count ?? 256;
        List<int> held = _content.World.GetSortedHeldItemIds(maxCount, _content.Executable?.ItemRecords);
        if (held.Count == 0) { _campItemMenuCursor = 0; return 0; }
        _campItemMenuCursor = (_campItemMenuCursor + delta + held.Count) % held.Count;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campItemMenuCursor;
    }

    /// <summary>Classifies a dungeon door actor's retail <c>#29 Tracker</c> marker (<c>SCUS_972.03 0x001C6E80..0x001C6F54</c>) for the active stage.</summary>
    public Wild3TrackerDoorMarker ClassifyTrackerDoor(Wild3StageActorDef doorDef, int previousRoomFlag = -1) =>
        _content.World.ClassifyRetailTrackerDoor(doorDef, Stage?.Index ?? _content.World.StageModule, previousRoomFlag);

    /// <summary>Uses or equips the currently highlighted held item in Camp Page 0's Item Inventory on the active leader.</summary>
    public bool UseSelectedCampItem()
    {
        int maxCount = _content.Catalog?.ItemNames.Count ?? 256;
        List<int> held = _content.World.GetSortedHeldItemIds(maxCount, _content.Executable?.ItemRecords);
        if (held.Count == 0)
        {
            _campStatus = "No items held.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        int itemId = held[Math.Clamp(_campItemMenuCursor, 0, held.Count - 1)];
        if (itemId == Wild3ItemIds.Duplicator) return UseCampDuplicator();
        if (itemId == Wild3ItemIds.GimelCoin) return UseCampSaveCoin(relicCoin: false);
        if (itemId == Wild3ItemIds.RelicCoin) return UseCampSaveCoin(relicCoin: true);
        if (itemId == Wild3ItemIds.ExodusOrb) return UseCampExodusOrb();
        if (itemId == Wild3ItemIds.TeleportOrb) return UseCampTeleportOrb();
        if (itemId == Wild3ItemIds.CallWhistle) return UseCampCallWhistle();
        if (itemId == Wild3ItemIds.WarpStar) return UseCampWarpStar();
        if (itemId == Wild3ItemIds.Tracker)
        {
            // SCUS_972.03 0x002254E0..0x00225534 & 0x0025E9A0..0x0025E9DC: Tracker is allowed only in dungeons (rejects Overworld, Towns 1..13, d39.bin 51, d40.bin 52) and toggles Flag[2035].
            int stageMod = InOverworld ? 0 : (Stage is { Index: >= 0 } st ? st.Index : _content.World.StageModule);
            if (!_content.World.TryToggleRetailTracker(stageMod))
            {
                _campStatus = "Tracker can only be used inside a dungeon.";
                PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                RefreshCampMenu();
                return false;
            }
            _campStatus = _content.World.FormatTrackerRouteSummary();
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return true;
        }
        if (itemId == Wild3ItemIds.WorldScreen || itemId == Wild3ItemIds.MapScope)
        {
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            if (!WorldMapOpen) ToggleWorldMap();
            return true;
        }
        if (itemId == Wild3ItemIds.EncounterGaugeWidener)
        {
            int kits = Math.Min(_content.World.GetItemCount(Wild3ItemIds.EncounterGaugeWidener), 4);
            _campStatus = $"Booster Kit active: ECN Gauge limit is {_content.World.EncounterGaugeLimit} ({kits}/4 held).";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return true;
        }
        int specialCommonEvent = Wild3World.ResolveRetailFieldItemCommonEvent(itemId);
        if (specialCommonEvent >= 0)
        {
            // SCUS_972.03 0x002252A8, 0x00225488..0x002254C0, 0x002255A8..0x00225674:
            // store V[125] = itemId and trigger Common Event 2002 (#132/#133/#147/#150/#175) or 2030 (#138 Paperback).
            if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
                _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = itemId;
            _content.World.TriggerRetailCommonEvent(specialCommonEvent, StageSlice);
            string sName = _content.Catalog is { ItemNames: { } sNames } && itemId < sNames.Count && sNames[itemId].Length > 0 ? sNames[itemId] : $"Item #{itemId}";
            string sDesc = _content.Catalog?.FormatItemDescription(itemId) ?? "";
            _campStatus = sDesc.Length > 0 ? $"{sName}: {sDesc}" : sName;
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return true;
        }
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        bool ok = _content.World.UseItemOutOfBattle(itemId, li, out string msg);
        if (!ok && !InOverworld && !FieldEventRunning && FindKeyItemTargetPoint() is not null)
        {
            if (CampMenuOpen) ToggleCampMenu();
            if (UseFieldKeyItem(itemId))
            {
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                return true;
            }
        }
        if (!ok && Wild3World.IsInspectableFieldKeyItem(itemId))
        {
            string iName = _content.Catalog is { ItemNames: { } names } && itemId < names.Count && names[itemId].Length > 0 ? names[itemId] : $"Item #{itemId}";
            string iDesc = _content.Catalog?.FormatItemDescription(itemId) ?? "";
            string suffix = itemId == Wild3ItemIds.CorpseRing ? " [ACTIVE: Max HP clamped to 1 in battle]" : "";
            _campStatus = iDesc.Length > 0 ? $"{iName}: {iDesc}{suffix}" : $"{iName}{suffix}";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return true;
        }
        _campStatus = msg;
        // SCUS_972.03 0x00226298 / 0x00226378 / 0x00226428 / 0x002264B8: Camp LVL Apple, Growth Egg, and Grab Bag level-ups play 0x8010.
        int campItemSfx = !ok
            ? Wild3Executable.UiErrorSfxId
            : (itemId is Wild3ItemIds.LvlApple or Wild3ItemIds.GrowthEgg
                || (itemId is Wild3ItemIds.GrabBag or Wild3ItemIds.BigGrabBag && _content.World.LastGrabBagLevelsGained > 0))
                ? Wild3Executable.LevelUpFanfareSfxId
                : Wild3Executable.UiConfirmSfxId;
        PlayRetailUiSfx(campItemSfx);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Uses a retail Gimel Coin (#24, consumable) or Relic Coin (#25, infinite) from Field Camp to save anywhere (<c>SCUS_972.03 0x002DFB88[24..25]</c>).</summary>
    public bool UseCampSaveCoin(bool relicCoin)
    {
        if (!_content.World.IsCampItemUsable(relicCoin ? Wild3ItemIds.RelicCoin : Wild3ItemIds.GimelCoin, InOverworld))
        {
            _campStatus = _content.World.GetItemCount(Wild3ItemIds.CorpseRing) > 0
                ? "Corpse Ring prevents using save coins."
                : _content.World.ActiveTransport != Wild3Transport.Foot
                    ? "Cannot use save coins while mounted."
                    : "Cannot use save coins in this area.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        if (!_content.World.UseFieldSaveCoin(relicCoin))
        {
            _campStatus = relicCoin ? "No Relic Coin held." : "No Gimel Coin held.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        _content.World.StageModule = Stage?.Index ?? _content.World.StageModule;
        _content.World.MapSlice = StageSlice >= 0 ? StageSlice : _content.World.MapSlice;
        _content.SaveCampaign(_campSaveSlot);
        string coinName = relicCoin ? "Relic Coin" : "Gimel Coin";
        _campStatus = $"{coinName}: Campaign saved to Slot {_campSaveSlot + 1}!";
        // SCUS_972.03 0x0028E0B0..0x0028E0D4 & 0x0028E870: Memory Card & Gimel Coin Save success plays 0x8009 & fires Common Event 2020.
        PlayRetailUiSfx(Wild3Executable.MemoryCardSaveSfxId);
        _content.World.TriggerRetailCommonEvent(Wild3World.RetailSaveCompleteEventId, StageSlice);
        RefreshCampMenu();
        return true;
    }

    /// <summary>True while Camp Page 0's interactive retail Formation Manager (<c>SCUS_972.03 0x002E35B0 / 0x002E4288</c>) is open.</summary>
    public bool CampFormationOpen => CampMenuOpen && _campPage == 0 && _campFormationOpen;

    /// <summary>Current highlighted row in Camp Page 0's Formation Manager (<c>0</c> = Action Turn, <c>1..Party.Count</c> = Drifter).</summary>
    public int CampFormationCursor => _campFormationCursor;

    /// <summary>Opens the retail interactive Camp Formation sub-screen (<c>SCUS_972.03 0x002E35B0</c>) on Camp Page 0.</summary>
    public void OpenCampFormationManager()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(0);
        else _campPage = 0;
        // SCUS_972.03 0x0018524C..0x00185270: Camp Formation/Order is disabled while ActivePartySlotCount < 2 (solo prologue).
        if (_content.World.ActivePartySlotCount < 2)
        {
            _campFormationOpen = false;
            _campStatus = "Formation requires at least 2 active Drifters.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return;
        }
        _campItemMenuOpen = false;
        _campItemMoveSource = -1;
        _campForceToolsOpen = false;
        _campFormationOpen = true;
        _campFormationCursor = 0;
        _campStatus = RetailMenuHelp(32, "Change turn order.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 0's interactive Formation Manager.</summary>
    public void CloseCampFormationManager()
    {
        _campFormationOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the cursor across Action Turn (<c>0</c>) and party members (<c>1..Party.Count</c>) in Camp Formation Manager.</summary>
    public int MoveCampFormationCursor(int delta)
    {
        int totalRows = 1 + _content.World.Party.Count;
        _campFormationCursor = ((_campFormationCursor + delta) % totalRows + totalRows) % totalRows;
        _campStatus = _campFormationCursor == 0
            ? RetailMenuHelp(32, "Change turn order.")
            : RetailMenuHelp(31, "Change order of characters.");
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campFormationCursor;
    }

    /// <summary>Confirms the highlighted row in Camp Formation Manager (toggles Action Turn on row 0 or Front/Back Row on a Drifter row).</summary>
    public bool ConfirmCampFormationAction()
    {
        if (!CampFormationOpen) return false;
        if (_campFormationCursor == 0)
        {
            ToggleCampActionOrder();
            return true;
        }
        int idx = _campFormationCursor - 1;
        if (idx < 0 || idx >= _content.World.Party.Count) return false;
        bool back = _content.World.ToggleBackRow(idx);
        _campStatus = $"{_content.World.Party[idx].Name} moved to {(back ? "BACK" : "FRONT")} Row.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return true;
    }

    /// <summary>Rotates the highlighted Drifter's bijective Manual Action Order rank (<c>1st..4th</c>) or toggles Action Turn on row 0.</summary>
    public int CycleCampFormationOrder(int delta)
    {
        if (!CampFormationOpen) return -1;
        if (_campFormationCursor == 0)
        {
            ToggleCampActionOrder();
            return _content.World.BattleManualActionOrder ? 1 : 0;
        }
        int idx = _campFormationCursor - 1;
        if (idx < 0 || idx >= _content.World.Party.Count) return -1;
        int rank = _content.World.CycleManualActionRank(idx, delta);
        _campStatus = $"{_content.World.Party[idx].Name}: Action Order #{rank + 1} ({RetailMenuHelp(32, "Change turn order.")})";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return rank;
    }

    /// <summary>Cycles the highlighted Drifter's Sandcraft crew station (<c>Helmsman..Deckmate</c>) inside Camp Formation Manager.</summary>
    public string CycleCampFormationSandcraftStation()
    {
        if (!CampFormationOpen) return "";
        if (!_content.World.IsTransportUnlocked(Wild3Transport.Sandcraft))
        {
            _campStatus = "Sandcraft is not yet unlocked.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return "";
        }
        // SCUS_972.03 0x002548E0..0x00254940: Sandcraft Crew configuration in Formation menu requires all 4 active Drifters (0x18D1C0() == 4).
        if (_content.World.ActivePartySlotCount < 4)
        {
            _campStatus = "Sandcraft crew configuration requires all 4 Drifters.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return "";
        }
        int idx = _campFormationCursor > 0 ? Math.Clamp(_campFormationCursor - 1, 0, Math.Max(0, _content.World.Party.Count - 1))
            : Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx < 0 || idx >= _content.World.Party.Count) return "";
        int nextSt = _content.World.CycleSandcraftStation(idx);
        string stName = _content.Executable is { SandcraftDockLabels.Count: > 6 } && _content.Executable.SandcraftDockLabels[3 + nextSt].Length > 0
            ? _content.Executable.SandcraftDockLabels[3 + nextSt]
            : _content.World.GetSandcraftStationName(idx);
        _campStatus = $"{_content.World.Party[idx].Name}: {stName} — {RetailCampItemHelp(9, "Change configuration of Sandcraft.")}";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return stName;
    }

    /// <summary>True while Camp Page 0's interactive retail Force Ability &amp; Field Tools browser (<c>SCUS_972.03 0x002E33B8 / 0x002D6534</c>) is open.</summary>
    public bool CampForceToolsOpen => CampMenuOpen && _campPage == 0 && _campForceToolsOpen;

    /// <summary>Current highlighted Field Tool slot (<c>0..2</c>) inside Camp Page 0's Force Ability &amp; Field Tools browser.</summary>
    public int CampForceToolsCursor => _campForceToolsCursor;

    /// <summary>Opens the retail interactive Camp Force Ability &amp; Field Tools browser (<c>0x002E33B8 / 0x002D6534</c>) on Camp Page 0.</summary>
    public void OpenCampForceToolsViewer()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(0);
        else _campPage = 0;
        _campItemMenuOpen = false;
        _campItemMoveSource = -1;
        _campFormationOpen = false;
        _campForceToolsOpen = true;
        int drifter = _content.World.ActiveLeaderDrifterId;
        int dIdx = drifter is >= 0 and < 4 ? drifter : Math.Clamp(_content.World.ActiveLeaderIndex, 0, 3);
        _campForceToolsCursor = _content.World.GetActiveToolSlot(dIdx);
        _campStatus = RetailMenuHelp(20, "Continuously perform Shoot (Attack).");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 0's Force Ability &amp; Field Tools browser.</summary>
    public void CloseCampForceToolsViewer()
    {
        _campForceToolsOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the tool cursor (<c>0..2</c>) inside Camp Page 0's Force Ability &amp; Field Tools browser.</summary>
    public int MoveCampForceToolsCursor(int delta)
    {
        _campForceToolsCursor = ((_campForceToolsCursor + delta) % 3 + 3) % 3;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campForceToolsCursor;
    }

    /// <summary>Equips the currently highlighted Field Tool (<c>0..2</c>) onto the active Drifter.</summary>
    public Wild3Tool EquipSelectedCampTool()
    {
        int drifter = _content.World.ActiveLeaderDrifterId;
        int dIdx = drifter is >= 0 and < 4 ? drifter : Math.Clamp(_content.World.ActiveLeaderIndex, 0, 3);
        Wild3Tool equipped = _content.World.SetActiveToolSlot(dIdx, _campForceToolsCursor);
        string tName = Wild3World.ResolveRetailToolName(equipped, _content.Executable);
        _campStatus = $"Equipped Tool: {tName}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return equipped;
    }

    /// <summary>True while Camp Page 1's retail 3-Slot Guardian Medium Manager (<c>SCUS_972.03 0x002E3448 / 0x004DD5C0</c>) is open.</summary>
    public bool CampMediumMenuOpen => CampMenuOpen && _campPage == 2 && _campMediumMenuOpen;

    /// <summary>Current highlighted Guardian Medium (<c>0..11</c>) in Camp Page 1's Medium Manager.</summary>
    public int CampMediumCursor => _campMediumCursor;

    /// <summary>Current target Medium slot (<c>0..2</c>) edited in Camp Page 1's Medium Manager.</summary>
    public int CampMediumEditSlot => _campMediumEditSlot;

    /// <summary>
    /// True when retail <c>Flag[1506]</c> (<c>SCUS_972.03 0x0022B338 / 0x0022C54C</c>) has unlocked
    /// Camp Medium sub-options <c>1</c> (Personal Skill) and <c>2</c> (Equip Gear).
    /// </summary>
    public bool IsCampMediumPersonalSkillUnlocked => _content.World.IsMediumPowerUnlocked;

    /// <summary>
    /// Opens one of the 3 retail Camp Medium sub-menus (<c>SCUS_972.03 0x0022B338..0x0022B398</c>):
    /// <c>0</c> = Invoke (always available), <c>1</c> = Personal Skill (requires <c>Flag[1506] != 0</c>),
    /// <c>2</c> = Equip Gear (requires <c>Flag[1506] != 0</c>). Returns <c>false</c> when locked.
    /// </summary>
    public bool TryOpenCampMediumSubMenu(int subOption, int targetMediumId = -1)
    {
        if (subOption is 1 or 2 && !_content.World.IsMediumPowerUnlocked)
            return false;
        if (subOption == 0)
        {
            OpenCampMediumManager();
            return true;
        }
        if (subOption == 1)
        {
            OpenCampManualPersonalSkills();
            return true;
        }
        if (subOption == 2)
        {
            OpenCampGearManager(targetMediumId);
            return true;
        }
        return false;
    }

    /// <summary>Opens Camp Page 1's retail 3-Slot Guardian Medium Manager (<c>0x002E3448</c> Invoke/Release &amp; <c>0x004DD5C0</c> stat bonuses).</summary>
    public void OpenCampMediumManager()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(2);
        else _campPage = 2;
        _campManualPsOpen = false;
        _campMediumMenuOpen = true;
        _campMediumEditSlot = Math.Clamp(_campMediumEditSlot, 0, 2);
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        int curMed = li < _content.World.Party.Count ? _content.World.Party[li].GetMediumSlot(_campMediumEditSlot) : -1;
        _campMediumCursor = curMed >= 0 ? curMed : 0;
        _campStatus = RetailMenuHelp(0, "Invoke guardians to alter character attributes.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 1's Guardian Medium Manager.</summary>
    public void CloseCampMediumManager()
    {
        _campMediumMenuOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the Guardian Medium selection cursor (<c>0..11</c>) in Camp Page 1's Medium Manager.</summary>
    public int MoveCampMediumCursor(int delta)
    {
        _campMediumCursor = ((_campMediumCursor + delta) % Wild3Catalog.GuardianCount + Wild3Catalog.GuardianCount) % Wild3Catalog.GuardianCount;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campMediumCursor;
    }

    /// <summary>Switches the target Medium slot (<c>0..2</c>) in Camp Page 1's Medium Manager.</summary>
    public int CycleCampMediumSlot(int delta)
    {
        _campMediumEditSlot = ((_campMediumEditSlot + delta) % 3 + 3) % 3;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campMediumEditSlot;
    }

    /// <summary>Invokes the highlighted Guardian Medium (<see cref="CampMediumCursor"/>) into the active leader's <see cref="CampMediumEditSlot"/>.</summary>
    public bool InvokeSelectedCampMedium()
    {
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (li >= _content.World.Party.Count) return false;
        int medId = Math.Clamp(_campMediumCursor, 0, Wild3Catalog.GuardianCount - 1);
        bool ok = _content.World.SwapMediumSlotRetail(li, _campMediumEditSlot, medId, _content.Executable?.MediumStatBonuses, _content.Executable?.PersonalSkills);
        var anLbls = _content.Executable?.AnalyzeAndMediumLabels;
        string invLbl = anLbls is { Count: > 17 } && anLbls[17].Length > 0 ? anLbls[17] : "Invoke";
        string gName = _content.Catalog?.GuardianSummary(medId) ?? $"Medium #{medId}";
        _campStatus = ok
            ? $"{_content.World.Party[li].Name} {invLbl}: {gName} (Slot {_campMediumEditSlot + 1})!"
            : $"Could not {invLbl} {gName}.";
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Releases any Guardian Medium equipped in the active leader's <see cref="CampMediumEditSlot"/>.</summary>
    public bool ReleaseCampMediumSlot()
    {
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (li >= _content.World.Party.Count) return false;
        int cur = _content.World.Party[li].GetMediumSlot(_campMediumEditSlot);
        var anLbls = _content.Executable?.AnalyzeAndMediumLabels;
        string relLbl = anLbls is { Count: > 29 } && anLbls[29].Length > 0 ? anLbls[29] : "Release";
        if (cur < 0)
        {
            _campStatus = $"Slot {_campMediumEditSlot + 1} is already empty.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        _content.World.SwapMediumSlotRetail(li, _campMediumEditSlot, -1, _content.Executable?.MediumStatBonuses, _content.Executable?.PersonalSkills);
        string gName = _content.Catalog?.GuardianSummary(cur) ?? $"Medium #{cur}";
        _campStatus = $"{_content.World.Party[li].Name} {relLbl}: {gName} (Slot {_campMediumEditSlot + 1}).";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return true;
    }

    /// <summary>True while Camp Page 1's interactive retail Medium Gear Installation sub-screen (<c>0x002E7A88</c>) is open.</summary>
    public bool CampGearMenuOpen => CampMenuOpen && _campPage == 2 && _campGearMenuOpen;

    /// <summary>Current highlighted held Gear index in Camp Page 1's Medium Gear Installation sub-screen.</summary>
    public int CampGearCursor => _campGearCursor;

    /// <summary>Target Guardian Medium (<c>0..11</c>) currently edited in Camp Page 1's Medium Gear Installation sub-screen.</summary>
    public int CampGearMediumId => _campGearMediumId;

    /// <summary>Opens Camp Page 1's interactive retail Medium Gear Installation sub-screen (<c>SCUS_972.03 0x002E7A88</c>).</summary>
    public void OpenCampGearManager(int targetMediumId = -1)
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(2);
        else _campPage = 2;
        _campManualPsOpen = false;
        _campMediumMenuOpen = false;
        _campGearMenuOpen = true;
        _campGearCursor = 0;
        if (targetMediumId >= 0 && targetMediumId < Wild3Catalog.GuardianCount)
            _campGearMediumId = targetMediumId;
        else
        {
            int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
            int eq = li < _content.World.Party.Count ? _content.World.Party[li].EquippedMediumId : 0;
            _campGearMediumId = eq >= 0 ? eq : 0;
        }
        _campStatus = RetailMenuHelp(2, "Attach a new personal skill to the medium.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 1's Medium Gear Installation sub-screen.</summary>
    public void CloseCampGearManager()
    {
        _campGearMenuOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    private List<int> GetHeldInstallableGears()
    {
        var list = new List<int>();
        if (_content.Executable is not { } exe) return list;
        for (int id = 37; id <= 91; id++)
            if (_content.World.GetItemCount(id) > 0 && exe.ResolveGearPersonalSkillId(id) >= 0)
                list.Add(id);
        return list;
    }

    /// <summary>Moves the Gear cursor inside Camp Page 1's Medium Gear Installation sub-screen.</summary>
    public int MoveCampGearCursor(int delta)
    {
        List<int> gears = GetHeldInstallableGears();
        if (gears.Count == 0) { _campGearCursor = 0; return 0; }
        _campGearCursor = ((_campGearCursor + delta) % gears.Count + gears.Count) % gears.Count;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campGearCursor;
    }

    /// <summary>Switches the target Guardian Medium (<c>0..11</c>) inside Camp Page 1's Medium Gear Installation sub-screen.</summary>
    public int CycleCampGearMedium(int delta)
    {
        _campGearMediumId = ((_campGearMediumId + delta) % Wild3Catalog.GuardianCount + Wild3Catalog.GuardianCount) % Wild3Catalog.GuardianCount;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campGearMediumId;
    }

    /// <summary>Attaches the currently highlighted held Gear to <see cref="CampGearMediumId"/>.</summary>
    public int AttachSelectedCampGear()
    {
        if (_content.Executable is not { } exe) return -1;
        List<int> gears = GetHeldInstallableGears();
        if (gears.Count == 0)
        {
            _campStatus = "No Gear items in inventory to attach.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        int gearId = gears[Math.Clamp(_campGearCursor, 0, gears.Count - 1)];
        int psId = _content.World.AttachGearToMedium(_campGearMediumId, gearId, exe);
        if (psId < 0)
        {
            _campStatus = "Cannot attach Gear (slots full or max rank reached).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        string medName = _content.Catalog?.GuardianSummary(_campGearMediumId) ?? $"Medium #{_campGearMediumId}";
        string gName = _content.Catalog is { } cg && gearId < cg.ItemNames.Count && cg.ItemNames[gearId].Length > 0 ? cg.ItemNames[gearId] : $"Gear #{gearId}";
        string psName = _content.Catalog?.FormatPersonalSkillName(psId) ?? $"PS #{psId}";
        _campStatus = $"Attached {gName} ({psName}) to {medName}!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return psId;
    }

    /// <summary>Removes the last attached Gear from <see cref="CampGearMediumId"/> (<c>SCUS_972.03 0x0022C070..0x0022C248</c>).</summary>
    public int RemoveGearFromSelectedCampMedium()
    {
        IReadOnlyList<Wild3MediumGearEntry> attached = _content.World.GetMediumAttachedGears(_campGearMediumId);
        if (attached.Count == 0)
        {
            _campStatus = "No Gear attached to this Medium.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return -1;
        }
        int removed = _content.World.RemoveGearFromMedium(_campGearMediumId, attached.Count - 1, _content.Executable?.PersonalSkills);
        string medName = _content.Catalog?.GuardianSummary(_campGearMediumId) ?? $"Medium #{_campGearMediumId}";
        string gName = _content.Catalog is { } cg && removed >= 0 && removed < cg.ItemNames.Count && cg.ItemNames[removed].Length > 0 ? cg.ItemNames[removed] : $"Gear #{removed}";
        _campStatus = $"Removed {gName} from {medName}.";
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
        return removed;
    }

    /// <summary>True while Camp Page 2's interactive 440-entry retail Monster Bestiary Browser is open.</summary>
    public bool CampBestiaryOpen => CampMenuOpen && _campPage == 3 && _campBestiaryOpen;

    /// <summary>Opens Camp Page 2's interactive 440-entry retail Monster Bestiary Browser (<c>BTL/BTLMON.BIN</c>).</summary>
    public void OpenCampBestiaryBrowser()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(3);
        else _campPage = 3;
        _campBestiaryOpen = true;
        _campStatus = $"Monster Bestiary ({_content.World.DefeatedMonsterCount}/{Wild3MonsterArchive.EntryCount} recorded).";
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 2's Monster Bestiary Browser.</summary>
    public void CloseCampBestiaryBrowser()
    {
        _campBestiaryOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>True while Camp Page 1's retail Manual Personal Skill allocation sub-screen (<c>SCUS_972.03 0x002E3578 / 0x004DDBF0</c>) is open.</summary>
    public bool CampManualPsOpen => CampMenuOpen && _campPage == 2 && _campManualPsOpen;

    /// <summary>Current highlighted Personal Skill row in Camp Page 1 Manual Personal Skill allocation.</summary>
    public int CampManualPsCursor => _campManualPsCursor;

    /// <summary>Opens the retail Manual Personal Skill allocation sub-screen (<c>0x002E3578</c>) on Camp Page 1.</summary>
    public void OpenCampManualPersonalSkills()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(2);
        else _campPage = 2;
        _campManualPsOpen = true;
        _campManualPsCursor = 0;
        _campStatus = RetailMenuHelp(1, "Assign PS points to various skills associated with the medium.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 1's Manual Personal Skill allocation sub-screen.</summary>
    public void CloseCampManualPersonalSkills()
    {
        _campManualPsOpen = false;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the cursor inside Camp Page 1's Manual Personal Skill allocation list.</summary>
    public int MoveCampManualPsCursor(int delta)
    {
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        List<Wild3PersonalSkillOption> opts = _content.World.GetAvailablePersonalSkills(li, _content.Executable?.PersonalSkills);
        if (opts.Count == 0) return 0;
        _campManualPsCursor = (_campManualPsCursor + delta + opts.Count) % opts.Count;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campManualPsCursor;
    }

    /// <summary>Spends PS Points to manually allocate the selected Personal Skill on the active leader (<c>SCUS_972.03 0x004DDBF0</c>).</summary>
    public bool AllocateSelectedManualPersonalSkill()
    {
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (li >= _content.World.Party.Count) return false;
        List<Wild3PersonalSkillOption> opts = _content.World.GetAvailablePersonalSkills(li, _content.Executable?.PersonalSkills);
        if (opts.Count == 0) return false;
        Wild3PersonalSkillOption opt = opts[Math.Clamp(_campManualPsCursor, 0, opts.Count - 1)];
        string psName = _content.Catalog?.FormatPersonalSkillName(opt.RecordIndex) ?? opt.Skill.ToString();
        bool ok = _content.World.LearnPersonalSkill(li, opt.Skill, _content.Executable?.PersonalSkills);
        _campStatus = ok
            ? $"{_content.World.Party[li].Name} learned {psName} Lv{Wild3World.GetLearnedPersonalSkillRank(_content.World.Party[li], opt.Skill)} (-{opt.PsCost} PS)!"
            : $"Cannot allocate {psName} (need {opt.PsCost} PS, rank {opt.Rank}/{opt.MaxRank}).";
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Resets all Personal Skill ranks on the active drifter, refunding all spent PS Points.</summary>
    public int RespecCampPersonalSkills()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return 0;
        int refunded = _content.World.RespecPersonalSkills(idx, _content.Executable?.PersonalSkills);
        _campStatus = refunded > 0
            ? $"Respecced {_content.World.Party[idx].Name}'s Personal Skills: +{refunded} PS Points refunded!"
            : $"{_content.World.Party[idx].Name} has no Personal Skills to respec.";
        PlayRetailUiSfx(refunded > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return refunded;
    }

    /// <summary>Uses a held retail <c>#32 Call Whistle</c> on the Filgaia Overworld to summon &amp; mount Horse.</summary>
    public bool UseCampCallWhistle()
    {
        if (!InOverworld)
        {
            _campStatus = "Call Whistle can only be used on the Filgaia Overworld.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        if (!_content.World.UseCallWhistle())
        {
            _campStatus = _content.World.ActiveTransport == Wild3Transport.Horse
                ? "Already riding Horse."
                : _content.World.ActiveTransport != Wild3Transport.Foot
                    ? "Dismount before using Call Whistle."
                    : "Cannot use Call Whistle (need Call Whistle and unlocked Horse).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        // SCUS_972.03 0x002252A8 & 0x00225538..0x00225590: #32 Call Whistle writes V[125]=32 before invoking Overworld Event 198.
        if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
            _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = Wild3ItemIds.CallWhistle;
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        SyncFieldTransportVisual();
        ApplyOverworldTransportMountSideEffects(Wild3Transport.Horse);
        PlayOverworldTransportBgm(Wild3Transport.Horse);
        _campStatus = "Call Whistle sounded! Mounted Horse!";
        if (_campPanel is not null) _campPanel.Visible = false;
        RefreshEcnHud();
        return true;
    }

    /// <summary>Uses a held retail <c>#106 Warp Star</c> to fast-travel to unlocked Filgaia Train Station <paramref name="stationIndex"/>.</summary>
    public bool UseCampWarpStar(int stationIndex = -1)
    {
        if (_content.Executable is not { TrainStations.Count: > 0 } exe) return false;
        if (!_content.World.IsCampItemUsable(Wild3ItemIds.WarpStar, InOverworld))
        {
            _campStatus = InOverworld ? "Dismount before using Warp Star." : "Warp Star can only be used on the Filgaia Overworld.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        int dest = stationIndex;
        if (dest < 0)
        {
            for (int s = 0; s < exe.TrainStations.Count; s++)
            {
                bool unlocked = _content.World.IsTrainStationUnlocked(exe, s);
                if (!unlocked && s < exe.WarpStarDestinations.Count)
                {
                    short discFlag = exe.WarpStarDestinations[s].DiscoveredFlag;
                    unlocked = discFlag > 0 && discFlag < _content.World.ValueCount && _content.World[discFlag] != 0;
                }
                if (unlocked) { dest = s; break; }
            }
        }
        if (dest < 0 || !_content.World.UseWarpStar(exe, dest, out Wild3TrainStationRecord station))
        {
            _campStatus = "No Warp Star held or no Train Station unlocked.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        _campStatus = $"Warp Star activated! Warping to {station.Name}...";
        if (_campPanel is not null) _campPanel.Visible = false;
        if (!InOverworld && _content.Interpreter is { Stages.Count: > 0 } interp)
            Load(interp.Stages[0].Name, 0);
        if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? player))
            player.Position = new Vector3(station.WorldX, player.Position.Y, station.WorldZ);
        RefreshEcnHud();
        return true;
    }

    /// <summary>Uses a held Teleport Orb (item 28) to fast-travel directly to a Filgaia stage module.</summary>
    public bool UseCampTeleportOrb(int stageModuleIndex = 1)
    {
        if (_content.Interpreter is not { Stages.Count: > 0 } interp) return false;
        if (!_content.World.IsCampItemUsable(Wild3ItemIds.TeleportOrb, InOverworld))
        {
            _campStatus = InOverworld ? "Dismount before using Teleport Orb." : "Teleport Orb can only be used on the Filgaia Overworld.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        int clamped = Math.Clamp(stageModuleIndex, 0, interp.Stages.Count - 1);
        if (!_content.World.UseTeleportOrb(clamped, 0))
        {
            _campStatus = "No Teleport Orb held.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        string destName = interp.Stages[clamped].Name;
        if (_content.StageTitles is { } tpTitles && tpTitles.TryGet(Wild3StageTitle.IdOf(destName), out string retailDest))
            destName = retailDest;
        _campStatus = $"Teleport Orb activated! Warping to {destName}...";
        if (_campPanel is not null) _campPanel.Visible = false;
        Load(interp.Stages[clamped].Name, 0);
        return true;
    }

    /// <summary>Uses a held Growth Egg (item 34, <c>SCUS_972.03 0x00226440..0x002264D0</c>) on the selected Drifter to raise Max/Current MTC by +1 (cap 100).</summary>
    public bool UseCampGrowthEgg()
    {
        int idx = _content.World.ActiveLeaderIndex;
        if (!_content.World.UseGrowthEgg(idx))
        {
            bool atCap = idx >= 0 && idx < _content.World.Party.Count && _content.World.Party[idx].MaxMtc >= Wild3PartyMember.MaxMtcCap;
            _campStatus = atCap ? "MTC is already at maximum (100)." : "No Growth Egg held (or selected Drifter is KO'd).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        Wild3PartyMember m = _content.World.Party[idx];
        _campStatus = $"{m.Name} absorbed Growth Egg (MTC {m.Mtc}/{m.MaxMtc})!";
        PlayRetailUiSfx(Wild3Executable.LevelUpFanfareSfxId);
        RefreshCampMenu();
        return true;
    }

    /// <summary>Uses a held Exodus Orb to warp cleanly out of a dungeon back to the Filgaia World Map.</summary>
    public bool UseCampExodusOrb()
    {
        if (InOverworld || (Stage?.Index ?? _content.World.StageModule) == 0
            || !_content.World.IsCampItemUsable(Wild3ItemIds.ExodusOrb, InOverworld))
        {
            _campStatus = "Already on the Filgaia World Map.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        if (!_content.World.UseExodusOrb())
        {
            _campStatus = "No Exodus Orb held.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        // SCUS_972.03 0x002252A8 & 0x002254C4..0x002254D8: #27 Exodus Orb writes V[125]=27 and dispatches Common Event 2007.
        if (Wild3EventVm.TriggerToolRegister < _content.World.ScriptRegisters.Count)
            _content.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = Wild3ItemIds.ExodusOrb;
        _content.World.TriggerRetailCommonEvent(2007, StageSlice);
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        _campStatus = "Exodus Orb activated! Warping to Filgaia World Map...";
        if (_campPanel is not null) _campPanel.Visible = false;
        if (_content.Interpreter is { Stages.Count: > 0 } interp) Load(interp.Stages[0].Name, 0);
        return true;
    }

    public Wild3ExUnlock UnlockNextCampExExtra()
    {
        Wild3ExUnlock unlocked = _content.World.UnlockNextExExtra();
        _campStatus = unlocked != Wild3ExUnlock.None
            ? $"EX File Unlocked: {Wild3World.FormatExExtraLabel(unlocked, _content.Executable)} ({_content.World.UnlockedExCount}/8)!"
            : (_content.World.UnlockedExCount >= 8 ? "All 8 EX File extras are already unlocked!" : "Earn an EX File Key to unlock extras!");
        PlayRetailUiSfx(unlocked != Wild3ExUnlock.None ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return unlocked;
    }

    public void SaveFromCamp()
    {
        _content.World.StageModule = Stage?.Index ?? _content.World.StageModule;
        _content.World.MapSlice = StageSlice >= 0 ? StageSlice : _content.World.MapSlice;
        _content.SaveCampaign(_campSaveSlot);
        _campStatus = $"Campaign saved to Slot {_campSaveSlot + 1}.";
        // SCUS_972.03 0x0028E0B0..0x0028E0D4 & 0x0028E870: Memory Card Save success plays retail SYS[12] SFX 0x8009 & fires Common Event 2020.
        PlayRetailUiSfx(Wild3Executable.MemoryCardSaveSfxId);
        _content.World.TriggerRetailCommonEvent(Wild3World.RetailSaveCompleteEventId, StageSlice);
        RefreshCampMenu();
    }

    /// <summary>Loads the currently highlighted Memory Card slot from Field Camp (retail System -> Load, offered outside battle).</summary>
    public bool LoadFromCamp()
    {
        if (!_content.HasSaveInSlot(_campSaveSlot))
        {
            _campStatus = $"Slot {_campSaveSlot + 1} has no save data.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return false;
        }
        bool loaded = _content.LoadCampaign(_campSaveSlot);
        _campStatus = loaded ? $"Loaded Slot {_campSaveSlot + 1}." : $"Failed to load Slot {_campSaveSlot + 1}.";
        // SCUS_972.03 0x0028E234..0x0028E24C: Memory Card Load success plays retail SYS[12] SFX 0x800A (RecoverySaveSfxId).
        PlayRetailUiSfx(loaded ? Wild3Executable.RecoverySaveSfxId : Wild3Executable.UiErrorSfxId);
        UpdateCompassHud();
        SyncScreenSaverVisibility();
        RefreshCampMenu();
        return loaded;
    }

    public bool ToggleCampSoundMono()
    {
        _content.World.SoundMono = !_content.World.SoundMono;
        _campStatus = $"Sound set to {(_content.World.SoundMono ? "Mono" : "Stereo")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.SoundMono;
    }

    /// <summary>Cycles the retail Auto Battle mode (Manual -&gt; All-out Attack -&gt; Balanced Attack) from Field Camp Page 3.</summary>
    public Wild3AutoBattleMode CycleCampAutoBattleMode()
    {
        Wild3AutoBattleMode mode = _content.World.CycleAutoBattleMode();
        string modeName = Wild3World.AutoBattleModeName(mode);
        _campStatus = $"Auto Battle: {(_content.World.AutoBattleEnabled ? "ON" : "OFF")} ({modeName}).";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return mode;
    }

    /// <summary>Cycles the active leader's individual Balanced Attack tactic from Field Camp Page 3.</summary>
    public Wild3AutoBattleTactic CycleCampMemberTactic()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        Wild3AutoBattleTactic tactic = _content.World.CycleAutoBattleTactic(idx);
        string name = idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Leader";
        _campStatus = $"{name} Auto Battle tactic set to {Wild3World.AutoBattleTacticName(tactic)}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return tactic;
    }

    public bool ToggleCampCompassOff()
    {
        _content.World.CompassOff = !_content.World.CompassOff;
        _campStatus = $"Compass set to {(_content.World.CompassOff ? "OFF" : "ON")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        UpdateCompassHud();
        RefreshCampMenu();
        return _content.World.CompassOff;
    }

    public bool ToggleCampBattleCommandFixed()
    {
        _content.World.BattleCommandFixed = !_content.World.BattleCommandFixed;
        _campStatus = $"Battle Command set to {(_content.World.BattleCommandFixed ? "Fixed" : "Neutral")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.BattleCommandFixed;
    }

    public bool ToggleCampCursorMemory()
    {
        _content.World.CursorMemory = !_content.World.CursorMemory;
        _campStatus = $"Cursor set to {(_content.World.CursorMemory ? "Memory" : "Return")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.CursorMemory;
    }

    public bool ToggleCampScreenSaverOff()
    {
        _content.World.ScreenSaverOff = !_content.World.ScreenSaverOff;
        _campStatus = $"Screen Saver set to {(_content.World.ScreenSaverOff ? "OFF" : "ON")}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        SyncScreenSaverVisibility();
        RefreshCampMenu();
        return _content.World.ScreenSaverOff;
    }

    /// <summary>True when Camp Page 3's retail Controller Customize sub-screen (<c>SCUS_972.03 0x002E3624</c>) is open.</summary>
    public bool CampControllerCustomizeOpen => CampMenuOpen && _campPage == 4 && _campSystemSubMode == 1;

    /// <summary>True when Camp Page 3's retail Adjust Screen sub-screen (<c>SCUS_972.03 0x002E3664</c>) is open.</summary>
    public bool CampAdjustScreenOpen => CampMenuOpen && _campPage == 4 && _campSystemSubMode == 2;

    /// <summary>True while Camp Page 3's interactive retail System Window (<c>SCUS_972.03 0x002E36BC / MenuHelps[43..51]</c>) is open.</summary>
    public bool CampSystemMenuOpen => CampMenuOpen && _campPage == 4 && _campSystemSubMode == 3;

    /// <summary>Current highlighted row (<c>0..9</c>) in Camp Page 3's interactive System Window.</summary>
    public int CampSystemMenuCursor => _campSystemMenuCursor;

    private const int CampSystemMenuRowCount = 10;

    /// <summary>Opens the retail interactive System Window (<c>SCUS_972.03 0x002E36BC</c>) on Camp Page 3.</summary>
    public void OpenCampSystemMenu()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(4);
        else _campPage = 4;
        _campSystemReturnToMenu = false;
        _campSystemSubMode = 3;
        _campSystemMenuCursor = 0;
        _campStatus = RetailMenuHelp(43, "Read save data from Memory Card (PS2).");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Closes Camp Page 3's interactive System Window.</summary>
    public void CloseCampSystemMenu()
    {
        _campSystemReturnToMenu = false;
        _campSystemSubMode = 0;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the cursor across the 10 retail System Window settings on Camp Page 3.</summary>
    public int MoveCampSystemMenuCursor(int delta)
    {
        if (!CampSystemMenuOpen) return _campSystemMenuCursor;
        _campSystemMenuCursor = ((_campSystemMenuCursor + delta) % CampSystemMenuRowCount + CampSystemMenuRowCount) % CampSystemMenuRowCount;
        _campStatus = _campSystemMenuCursor <= 8
            ? RetailMenuHelp(43 + _campSystemMenuCursor, "Change system setting.")
            : RetailMenuHelp(13, "Configure Auto Battle settings.");
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return _campSystemMenuCursor;
    }

    /// <summary>Toggles or steps the highlighted Camp System Window row left (<paramref name="right"/> = false) or right (<paramref name="right"/> = true).</summary>
    public bool ToggleCampSystemMenuRow(bool right)
    {
        if (!CampSystemMenuOpen) return false;
        Wild3World w = _content.World;
        switch (_campSystemMenuCursor)
        {
            case 0:
                CycleCampSaveSlot(right ? 1 : -1);
                return true;
            case 1:
                w.ControllerCustomize = right;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 2:
                w.SoundMono = right;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 3:
                w.CompassOff = right;
                UpdateCompassHud();
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 4:
                w.BattleSpeed = right ? 3 : 2;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 5:
                w.BattleCommandFixed = right;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 6:
                w.CursorMemory = right;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 7:
                w.ScreenCustomize = right;
                ApplyFieldScreenOffset();
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 8:
                w.ScreenSaverOff = right;
                if (w.ScreenSaverOff) ResetIdleScreenSaver();
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 9:
                CycleCampAutoBattleMode();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Confirms the highlighted Camp System Window row (executes Load, opens Controller Customize / Adjust Screen, or toggles binary settings).</summary>
    public bool ConfirmCampSystemMenuRow()
    {
        if (!CampSystemMenuOpen) return false;
        switch (_campSystemMenuCursor)
        {
            case 0:
                return LoadFromCamp();
            case 1:
                _campSystemReturnToMenu = true;
                OpenCampControllerCustomize();
                return true;
            case 2:
                ToggleCampSoundMono();
                return true;
            case 3:
                ToggleCampCompassOff();
                return true;
            case 4:
                _content.World.BattleSpeed = _content.World.BattleSpeed >= 3 ? 2 : 3;
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshCampMenu();
                return true;
            case 5:
                ToggleCampBattleCommandFixed();
                return true;
            case 6:
                ToggleCampCursorMemory();
                return true;
            case 7:
                _campSystemReturnToMenu = true;
                OpenCampAdjustScreen();
                return true;
            case 8:
                ToggleCampScreenSaverOff();
                return true;
            case 9:
                CycleCampAutoBattleMode();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Current cursor row in the active Camp Page 3 System sub-screen.</summary>
    public int CampSystemSubCursor => _campSystemSubCursor;

    /// <summary>Pixel offset currently applied to field UI panels from retail Adjust Screen (<see cref="Wild3World.EffectiveScreenOffset"/>).</summary>
    public Vector2 AppliedFieldScreenOffset => _appliedFieldScreenOffset;

    private string RetailCtrlCustomizeLabel(int index, string fallback) =>
        _content?.Executable is { ControllerCustomizeLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string RetailAdjustScreenLabel(int index, string fallback) =>
        _content?.Executable is { AdjustScreenLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private bool IsFieldActionPressed(InputEvent @event, Wild3ControllerAction action) =>
        @event.IsActionPressed(_content.World.GetEffectiveInputAction(action));

    /// <summary>Applies <see cref="Wild3World.EffectiveScreenOffset"/> onto anchored field HUD and menu panels idempotently.</summary>
    public void ApplyFieldScreenOffset()
    {
        var (ox, oy) = _content?.World.EffectiveScreenOffset ?? (0, 0);
        Vector2 target = new Vector2(ox, oy);
        Vector2 delta = target - _appliedFieldScreenOffset;
        if (delta == Vector2.Zero) return;
        foreach (Control? c in new Control?[] { _campPanel, _shopPanel, _worldMapPanel, _puzzlePanel, _subsystemPanel, _compassPanel, _compassPortraitFrame, _fieldCounters, _ecnGauge, _dialoguePanel })
        {
            if (c is null) continue;
            c.OffsetLeft += delta.X;
            c.OffsetRight += delta.X;
            c.OffsetTop += delta.Y;
            c.OffsetBottom += delta.Y;
        }
        _appliedFieldScreenOffset = target;
    }

    public bool ToggleCampControllerCustomize()
    {
        _content.World.ControllerCustomize = !_content.World.ControllerCustomize;
        string lbl = _content.Executable is { SystemSettingLabels.Count: > 2 } ? _content.Executable.SystemSettingLabels[0] : "Controller";
        string val = _content.Executable is { SystemSettingLabels.Count: > 2 }
            ? _content.Executable.SystemSettingLabels[_content.World.ControllerCustomize ? 2 : 1]
            : (_content.World.ControllerCustomize ? "Customize" : "Normal");
        _campStatus = $"{lbl} set to {val}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.ControllerCustomize;
    }

    public bool ToggleCampScreenCustomize()
    {
        _content.World.ScreenCustomize = !_content.World.ScreenCustomize;
        ApplyFieldScreenOffset();
        string lbl = _content.Executable is { SystemSettingLabels.Count: > 20 } ? _content.Executable.SystemSettingLabels[18] : "Screen";
        string val = _content.Executable is { SystemSettingLabels.Count: > 20 }
            ? _content.Executable.SystemSettingLabels[_content.World.ScreenCustomize ? 20 : 19]
            : (_content.World.ScreenCustomize ? "Customize" : "Normal");
        _campStatus = $"{lbl} set to {val}.";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return _content.World.ScreenCustomize;
    }

    /// <summary>Opens the retail Controller Customize sub-screen (<c>SCUS_972.03 0x002E3624</c>) on Camp Page 3.</summary>
    public void OpenCampControllerCustomize()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(4);
        else _campPage = 4;
        _draftControllerBindings = _content.World.SnapshotControllerBindings();
        _draftControllerCustomize = _content.World.ControllerCustomize;
        _campSystemSubMode = 1;
        _campSystemSubCursor = 0;
        _campStatus = RetailMenuHelp(25, "Customize controller settings.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Opens the retail Adjust Screen sub-screen (<c>SCUS_972.03 0x002E3664</c>) on Camp Page 3.</summary>
    public void OpenCampAdjustScreen()
    {
        if (!CampMenuOpen) OpenCampMenuOnPage(4);
        else _campPage = 4;
        _draftScreenOffsetX = _content.World.ScreenOffsetX;
        _draftScreenOffsetY = _content.World.ScreenOffsetY;
        _draftScreenCustomize = _content.World.ScreenCustomize;
        _campSystemSubMode = 2;
        _campSystemSubCursor = 0;
        _campStatus = RetailMenuHelp(29, "Adjust the screen position.");
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshCampMenu();
    }

    /// <summary>Moves the cursor inside the active Camp Page 3 Controller Customize or Adjust Screen sub-screen.</summary>
    public void MoveCampSystemSubCursor(int delta)
    {
        int count = _campSystemSubMode == 1 ? Wild3Executable.ControllerCustomizeLabelCount
            : _campSystemSubMode == 2 ? Wild3Executable.AdjustScreenLabelCount : 0;
        if (count <= 0) return;
        _campSystemSubCursor = (_campSystemSubCursor + delta + count) % count;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
    }

    /// <summary>Bijectively cycles the DualShock 2 button assigned to the selected Controller Customize action.</summary>
    public bool CycleCampControllerBinding(int delta)
    {
        if (!CampControllerCustomizeOpen || _campSystemSubCursor is < 0 or >= Wild3World.ControllerActionCount) return false;
        Wild3ControllerAction action = (Wild3ControllerAction)_campSystemSubCursor;
        int curBtn = _content.World.GetConfiguredControllerButton(action);
        int nextBtn = (curBtn + delta + Wild3World.ControllerActionCount) % Wild3World.ControllerActionCount;
        bool changed = _content.World.SwapControllerBinding(action, nextBtn);
        string actName = RetailCtrlCustomizeLabel(_campSystemSubCursor, action.ToString());
        _campStatus = $"{actName} -> {_content.World.GetConfiguredControllerButtonName(action)}";
        PlayRetailUiSfx(changed ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return changed;
    }

    /// <summary>Nudges the retail Adjust Screen display position by (<paramref name="dx"/>, <paramref name="dy"/>) pixels and applies it live.</summary>
    public bool AdjustCampScreenBy(int dx, int dy)
    {
        if (!CampAdjustScreenOpen) return false;
        _content.World.AdjustScreenOffset(dx, dy);
        ApplyFieldScreenOffset();
        _campStatus = $"{RetailAdjustScreenLabel(0, "Adjust Screen")}: X={_content.World.ScreenOffsetX:+0;-0;0}, Y={_content.World.ScreenOffsetY:+0;-0;0}";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return true;
    }

    /// <summary>Confirms the highlighted row in Controller Customize or Adjust Screen (<c>Default Position</c>, <c>Saved Position</c>, <c>Save and Quit</c>, <c>Quit w/o Saving</c>).</summary>
    public bool ConfirmCampSystemSubAction()
    {
        if (CampControllerCustomizeOpen)
        {
            if (_campSystemSubCursor < Wild3World.ControllerActionCount)
                return CycleCampControllerBinding(1);
            switch (_campSystemSubCursor)
            {
                case 10: // Default Position
                    _content.World.ResetControllerBindingsToDefault();
                    _campStatus = $"{RetailCtrlCustomizeLabel(10, "Default Position")} restored.";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                case 11: // Saved Position
                    if (_draftControllerBindings is not null) _content.World.SetControllerBindings(_draftControllerBindings);
                    _campStatus = $"{RetailCtrlCustomizeLabel(11, "Saved Position")} restored.";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                case 12: // Save and Quit
                    _content.World.ControllerCustomize = _content.World.HasCustomControllerBindings;
                    _campSystemSubMode = _campSystemReturnToMenu ? 3 : 0;
                    _campSystemReturnToMenu = false;
                    _campStatus = $"{RetailCtrlCustomizeLabel(12, "Save and Quit")} ({(_content.World.ControllerCustomize ? "Customize" : "Normal")}).";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                default: // 13: Quit w/o Saving
                    CancelCampSystemSubScreen();
                    return true;
            }
        }
        if (CampAdjustScreenOpen)
        {
            switch (_campSystemSubCursor)
            {
                case 0: // Adjust Screen -> jump to Save and Quit
                    _campSystemSubCursor = 3;
                    PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
                    RefreshCampMenu();
                    return true;
                case 1: // Default Position
                    _content.World.ResetScreenOffsetToDefault();
                    ApplyFieldScreenOffset();
                    _campStatus = $"{RetailAdjustScreenLabel(1, "Default Position")} (0, 0).";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                case 2: // Saved Position
                    _content.World.ScreenOffsetX = _draftScreenOffsetX;
                    _content.World.ScreenOffsetY = _draftScreenOffsetY;
                    ApplyFieldScreenOffset();
                    _campStatus = $"{RetailAdjustScreenLabel(2, "Saved Position")} ({_draftScreenOffsetX:+0;-0;0}, {_draftScreenOffsetY:+0;-0;0}).";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                case 3: // Save and Quit
                    _content.World.ScreenCustomize = _content.World.ScreenOffsetX != 0 || _content.World.ScreenOffsetY != 0;
                    ApplyFieldScreenOffset();
                    _campSystemSubMode = _campSystemReturnToMenu ? 3 : 0;
                    _campSystemReturnToMenu = false;
                    _campStatus = $"{RetailAdjustScreenLabel(3, "Save and Quit")} ({_content.World.ScreenOffsetX:+0;-0;0}, {_content.World.ScreenOffsetY:+0;-0;0}).";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshCampMenu();
                    return true;
                default: // 4: Quit w/o Saving
                    CancelCampSystemSubScreen();
                    return true;
            }
        }
        return false;
    }

    /// <summary>Discards unsaved Controller Customize or Adjust Screen edits and returns to Camp Page 3.</summary>
    public void CancelCampSystemSubScreen()
    {
        if (_campSystemSubMode == 1)
        {
            if (_draftControllerBindings is not null) _content.World.SetControllerBindings(_draftControllerBindings);
            _content.World.ControllerCustomize = _draftControllerCustomize;
            _campStatus = RetailCtrlCustomizeLabel(13, "Quit w/o Saving");
        }
        else if (_campSystemSubMode == 2)
        {
            _content.World.ScreenOffsetX = _draftScreenOffsetX;
            _content.World.ScreenOffsetY = _draftScreenOffsetY;
            _content.World.ScreenCustomize = _draftScreenCustomize;
            ApplyFieldScreenOffset();
            _campStatus = RetailAdjustScreenLabel(4, "Quit w/o Saving");
        }
        if (_campSystemSubMode == 3)
        {
            _campSystemReturnToMenu = false;
            _campSystemSubMode = 0;
        }
        else
        {
            _campSystemSubMode = _campSystemReturnToMenu ? 3 : 0;
            _campSystemReturnToMenu = false;
        }
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshCampMenu();
    }

    /// <summary>Advances the field idle screen-saver clock by <paramref name="seconds"/> and updates dimmer visibility.</summary>
    public void StepScreenSaver(float seconds)
    {
        if (_content.World.ScreenSaverOff || BattleOverlayOpen || ScriptCutsceneActive || EndingMoviePlaying)
        {
            _idleSeconds = 0f;
            SyncScreenSaverVisibility();
            return;
        }
        _idleSeconds = Math.Max(0f, _idleSeconds + Math.Max(0f, seconds));
        SyncScreenSaverVisibility();
    }

    private void ResetIdleScreenSaver()
    {
        _idleSeconds = 0f;
        SyncScreenSaverVisibility();
    }

    private void SyncScreenSaverVisibility()
    {
        if (_screenSaverRect is null) return;
        _screenSaverRect.Visible = !_content.World.ScreenSaverOff && _idleSeconds >= ScreenSaverIdleSeconds;
    }

    /// <summary>Stops field audio and returns cleanly to the Title Screen.</summary>
    public void ReturnToTitle()
    {
        _audio?.StopMusic();
        if (GetTree()?.CurrentScene == this && GetNodeOrNull<SceneManager>("/root/SceneManager") is { } scenes)
            _ = scenes.ChangeScene(Scenes.Startup.Startup.TitleScene);
    }

    private List<int> GetDefeatedBestiaryMonsters()
    {
        var found = new List<int>();
        for (int id = 0; id < Wild3MonsterArchive.EntryCount; id++)
            if (_content.World.HasDefeatedMonster(id) && _content.LoadMonsterStats(id) is not null)
                found.Add(id);
        return found;
    }

    /// <summary>Cycles through defeated monsters recorded in the 440-entry retail Bestiary.</summary>
    public int CycleCampBestiary(int delta)
    {
        List<int> found = GetDefeatedBestiaryMonsters();
        if (found.Count == 0) { PlayRetailUiSfx(Wild3Executable.UiErrorSfxId); RefreshCampMenu(); return -1; }
        _campBestiaryCursor = ((_campBestiaryCursor + delta) % found.Count + found.Count) % found.Count;
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshCampMenu();
        return found[_campBestiaryCursor];
    }

    private int ResolveSelectedBestiaryMonster()
    {
        List<int> found = GetDefeatedBestiaryMonsters();
        if (found.Count == 0) return -1;
        return found[Math.Clamp(_campBestiaryCursor, 0, found.Count - 1)];
    }

    public int CycleCampMedium()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return -1;
        int next = (_content.World.Party[idx].EquippedMediumId + 1) % Wild3Catalog.GuardianCount;
        (int prevOwner, _) = _content.World.FindMediumOwner(next);
        string fromTag = prevOwner >= 0 && prevOwner != idx ? $" (from {_content.World.Party[prevOwner].Name})" : "";
        _content.World.EquipMedium(idx, next);
        string gName = _content.Catalog is { } c && next < c.GuardianNames.Count ? c.GuardianNames[next] : $"Medium #{next}";
        _campStatus = $"{_content.World.Party[idx].Name} equipped {gName}{fromTag}!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return next;
    }

    /// <summary>Cycles the active lead character's secondary Guardian Medium slot (Slot 1) from Camp Page 1.</summary>
    public int CycleCampSecondaryMedium()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return -1;
        int cur = _content.World.Party[idx].MediumSlot1;
        int next = cur < 0 ? 0 : (cur + 1 >= Wild3Catalog.GuardianCount ? -1 : cur + 1);
        (int prevOwner, _) = next >= 0 ? _content.World.FindMediumOwner(next) : (-1, -1);
        string fromTag = prevOwner >= 0 && prevOwner != idx ? $" (from {_content.World.Party[prevOwner].Name})" : "";
        _content.World.EquipMediumSlot(idx, 1, next);
        string gName = next >= 0 && _content.Catalog is { } c && next < c.GuardianNames.Count ? c.GuardianNames[next] : "None";
        _campStatus = $"{_content.World.Party[idx].Name} Slot 2 Medium: {gName}{fromTag}!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return next;
    }

    /// <summary>Cycles the active lead character's tertiary Guardian Medium slot (Slot 2 / MediumSlot2) from Camp Page 1.</summary>
    public int CycleCampTertiaryMedium()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return -1;
        int cur = _content.World.Party[idx].MediumSlot2;
        int next = cur < 0 ? 0 : (cur + 1 >= Wild3Catalog.GuardianCount ? -1 : cur + 1);
        (int prevOwner, _) = next >= 0 ? _content.World.FindMediumOwner(next) : (-1, -1);
        string fromTag = prevOwner >= 0 && prevOwner != idx ? $" (from {_content.World.Party[prevOwner].Name})" : "";
        _content.World.EquipMediumSlot(idx, 2, next);
        string gName = next >= 0 && _content.Catalog is { } c && next < c.GuardianNames.Count ? c.GuardianNames[next] : "None";
        _campStatus = $"{_content.World.Party[idx].Name} Slot 3 Medium: {gName}{fromTag}!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return next;
    }

    /// <summary>Cycles the Sandcraft weapon loadout (Cannon / Torpedo / Beam) from Camp Page 2.</summary>
    public Wild3SandcraftWeapon CycleCampSandcraftWeapon()
    {
        Wild3SandcraftWeapon weapon = _content.World.CycleSandcraftWeapon();
        _campStatus = $"Sandcraft weapon loadout: {weapon}!";
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshCampMenu();
        return weapon;
    }

    /// <summary>Exchanges a held Relic Coin (1,000G) or opens a held Big Grab Bag / Grab Bag from Camp Page 2, returning the item ID or -1.</summary>
    public int UseCampRelicOrGrabBag()
    {
        if (_content.World.ExchangeRelicCoin())
        {
            _campStatus = $"Exchanged 1 Relic Coin for 1,000G! (Gella: {_content.World.Gella}G)";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return Wild3ItemIds.RelicCoin;
        }
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (_content.World.OpenGrabBag(big: true, idx))
        {
            Wild3PartyMember m = _content.World.Party[idx];
            string lvTxt = _content.World.LastGrabBagLevelsGained > 0 ? $" (Lv{m.Level}!)" : "";
            _campStatus = $"{m.Name} opened Big Grab Bag (+{_content.World.LastGrabBagExpGained} EXP{lvTxt})!";
            PlayRetailUiSfx(_content.World.LastGrabBagLevelsGained > 0 ? Wild3Executable.LevelUpFanfareSfxId : Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return Wild3ItemIds.BigGrabBag;
        }
        if (_content.World.OpenGrabBag(big: false, idx))
        {
            Wild3PartyMember m = _content.World.Party[idx];
            string lvTxt = _content.World.LastGrabBagLevelsGained > 0 ? $" (Lv{m.Level}!)" : "";
            _campStatus = $"{m.Name} opened Grab Bag (+{_content.World.LastGrabBagExpGained} EXP{lvTxt})!";
            PlayRetailUiSfx(_content.World.LastGrabBagLevelsGained > 0 ? Wild3Executable.LevelUpFanfareSfxId : Wild3Executable.UiConfirmSfxId);
            RefreshCampMenu();
            return Wild3ItemIds.GrabBag;
        }
        _campStatus = "No Relic Coin or Grab Bag to open.";
        PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return -1;
    }

    public int UpgradeCampTransport()
    {
        if (_content.World.ActiveTransport == Wild3Transport.Foot)
        {
            _campStatus = "Select Horse, Sandcraft, or Lombardia ([Square] Ride) to upgrade!";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshCampMenu();
            return 0;
        }
        int cost = _content.World.UpgradeActiveTransport();
        _campStatus = cost > 0
            ? $"Upgraded {_content.World.ActiveTransportUpgradeSummary()} (-{cost}G)!"
            : $"{_content.World.ActiveTransport} is maxed or needs more Gella!";
        PlayRetailUiSfx(cost > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return cost;
    }

    /// <summary>Upgrades the active lead character's ARM using Gella from the Camp Menu.</summary>
    public int UpgradeCampArm()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        int spent = _content.World.UpgradeArm(idx);
        _campStatus = spent > 0 && idx < _content.World.Party.Count
            ? $"Upgraded {_content.World.Party[idx].Name}'s ARM (-{spent} Gella, Lv{_content.World.Party[idx].ArmUpgradeLevel})!"
            : "Not enough Gella to upgrade ARM.";
        PlayRetailUiSfx(spent > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshCampMenu();
        return spent;
    }

    /// <summary>
    /// The camp STATUS page's cards' three gauges, in the retail's own places.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The longplay (WA3 part 2, t=5280 s) shows each member's card with three gauges in a
    /// dark frame at the card's right: the **force points'** segmented bar at game y 139 to
    /// 150, the **material count's** segmented bar at 154 to 165 and the **vitality's** solid
    /// bar at 164 to 176, all of them from game x 208 to 299.
    /// </para>
    /// <para>
    /// The card is the first of the four, so the gauges' x is the first card's own x plus
    /// their offset.
    /// </para>
    /// </remarks>
    private void LayoutCampCardGauges(int card, bool visible)
    {
        if (_campCards is not { } cards || card >= cards.Length) return;
        if (cards[card] is not { } panel) return;
        if (_campPanel is null || _campPanel.Size.Y <= 0f) return;
        // The camp panel is a child of a three dimensional scene, so its own size is in
        // world units; the page bar's scale is the one the camp panel's refresh measured.
        float scale = _campPageBar?.GameScale ?? 0f;
        if (scale <= 0.05f) return;
        // The cards' grid is placed by hand in the game's own coordinates.
        if (_campPortraitStrip is { } cardGrid)
        {
            // The cards sit in the game's own screen, which is scaled to the viewport and
            // centred in it, so the screen's own left edge is added to their places.
            float screenLeft = 0f;
            if (GetViewport() is { } gridViewport && gridViewport.GetVisibleRect().Size.X > 0f)
                screenLeft = (gridViewport.GetVisibleRect().Size.X / scale - 640f) / 2f;
            cardGrid.Position = new Vector2(
                (screenLeft + CampStatusCardLeft) * scale,
                CampStatusCardTop[0] * scale);
            cardGrid.Size = new Vector2(CampStatusGridWidth * scale, 2 * 176f * scale);
        }
        // The cards sit in the game's own screen, which is scaled to the viewport and
        // centred in it, so the screen's left edge is added to their own places.
        float gameLeft = 0f;
        if (GetViewport() is { } viewport && viewport.GetVisibleRect().Size.X > 0f)
            gameLeft = (viewport.GetVisibleRect().Size.X / scale - 640f) / 2f;
        // The camp menu's own box's origin in the viewport, which the gauges are placed
        // relative to.
        Vector2 campVBoxOrigin = Vector2.Zero;
        if (_campGaugeOverlay is { } overlay && GetViewport() is { } vp
            && vp.GetVisibleRect().Size.X > 0f)
        {
            campVBoxOrigin = overlay.GetGlobalRect().Position / scale;
        }
        // The cards' own tops are measured from the retail's window, whose top edge is at
        // game y 54; the camp menu's own card strip begins lower, so the cards' places are
        // taken relative to the strip's own top.
        // The strip's own place inside the camp window, in the window's own units.
        float stripTop = 0f;
        if (_campPortraitStrip is { } strip && _campPanel is not null
            && _campPanel.GetChild(0) is Control box)
            stripTop = box.Position.Y + strip.Position.Y;
        float cardLeft = gameLeft;
        float cardTop = CampStatusCardTop[card];
        _campVBoxOrigin = campVBoxOrigin;
        for (int g = 0; g < 3; g++)
        {
            if (_campCardGauges[card][g] is not { } gauge) continue;
            gauge.Visible = visible;
            if (!visible) continue;
            // The gauges are children of the camp panel rather than of the cards -- a panel
            // container would lay them out -- so they are placed in the panel's own
            // coordinates, which are the viewport's.
            // The gauges are children of the stage scene itself, whose own position is the
            // origin of the viewport.
            // The gauges are children of the camp menu's own box, so they are placed in
            // the box's coordinates: the game screen's own places, less the box's own left
            // and top.
            // The gauges live in the camp menu's gauge box, which covers the whole window,
            // so their places are the game screen's own places less the box's own origin.
            // The camp window is a child of a three dimensional scene, so its own size is in
            // world units and the gauges are placed in them: the game screen's own places,
            // scaled by the window's own scale.
            // The gauges' places are the retail's own game screen places: the top row's
            // cards' gauges at game y 139, 154 and 164 and the bottom row's one hundred and
            // eighty-seven lower.
            // The gauges are placed inside their own card, at the card's own right: the
            // retail's card is two hundred and seventy-five game pixels wide and the
            // gauges sit at its game x 168 to 260, fifty-eight game pixels below the card's
            // own top for the top row.
            if (_campCardGaugeBoxes[card] is not { } cardBox) continue;
            (float gx, float gy, float gw, float gh) = CampStatusGaugeRects[g];
            gauge.Position = new Vector2(
                gx * scale,
                (gy + (card >= 2 ? 187 : 0)) * scale);
            gauge.Size = new Vector2(gw * scale, gh * scale);
            // The frame fills the gauge, and the bar's own fill sits inside its border.
            if (gauge.GetChild(0) is Panel gaugeFrame)
                gaugeFrame.Position = Vector2.Zero;
            if (gauge.GetChild(0) is Panel gf && gf.Size != gauge.Size)
                gf.Size = gauge.Size;
            // The material count's bar is split into **four** segments with dark gaps, as
            // the longplay shows, so the fill is drawn in four pieces.
            if (g == 1 && _campCardGaugeFills[card][g] is { } fill)
            {
                float inset = 2f;
                float segWidth = (gw - inset * 2f) / 4f;
                for (int seg = 0; seg < 4; seg++)
                {
                    var piece = new ColorRect
                    {
                        Color = new Color(0.90f, 0.44f, 0.16f),
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                        Position = new Vector2((inset + seg * segWidth) * scale, inset * scale),
                        Size = new Vector2(Math.Max(1f, (segWidth - 1f)) * scale, (gh - inset * 2f) * scale),
                    };
                    gauge.AddChild(piece);
                    _campCardGaugeSegments[card][g][seg] = piece;
                }
                fill.Visible = false;
            }
        }
    }

    /// <summary>
    /// The force points' bar's own fill: a pale blue at the left, as the longplay shows.
    /// </summary>
    private static ImageTexture? _forceBarGradient;

    /// <summary>
    /// The vitality's bar's own fill: an orange, dark at the left and pale at the right.
    /// </summary>
    private static ImageTexture? _vitalityBarGradient;

    private static ImageTexture? BuildForceBarGradient()
    {
        if (_forceBarGradient is not null) return _forceBarGradient;
        Image img = Image.CreateEmpty(64, 4, false, Image.Format.Rgba8);
        for (int x = 0; x < 64; x++)
        {
            float t = x / 63f;
            Color c = new Color(0.72f - 0.30f * t, 0.78f - 0.34f * t, 0.92f - 0.42f * t);
            for (int y = 0; y < 4; y++) img.SetPixel(x, y, c);
        }
        _forceBarGradient = ImageTexture.CreateFromImage(img);
        return _forceBarGradient;
    }

    private static ImageTexture? BuildVitalityBarGradient()
    {
        if (_vitalityBarGradient is not null) return _vitalityBarGradient;
        Image img = Image.CreateEmpty(64, 4, false, Image.Format.Rgba8);
        for (int x = 0; x < 64; x++)
        {
            float t = x / 63f;
            Color c = new Color(0.74f + 0.22f * t, 0.28f + 0.26f * t, 0.06f + 0.08f * t);
            for (int y = 0; y < 4; y++) img.SetPixel(x, y, c);
        }
        _vitalityBarGradient = ImageTexture.CreateFromImage(img);
        return _vitalityBarGradient;
    }

    /// <summary>
    /// Sets one of a camp STATUS page's card's gauges' own fill to a fraction of its frame.
    /// </summary>
    private void SetCampCardGaugeFill(int card, int gauge, float fraction)
    {
        if (_campCardGaugeFills[card][gauge] is not { } fill) return;
        if (_campCardGauges[card][gauge] is not { } box) return;
        // The frame's border is two game pixels, and the box's size is in scaled pixels.
        float inset = 2f * (box.Size.X / 91f);
        float width = Math.Max(0f, (box.Size.X - inset * 2f) * Math.Clamp(fraction, 0f, 1f));
        fill.Position = new Vector2(inset, inset);
        fill.Size = new Vector2(width, Math.Max(0f, box.Size.Y - inset * 2f));
        // The material count's bar is four segments, so its filled part is whole segments.
        if (gauge != 1) return;
        float segWidth = (box.Size.X - inset * 2f) / 4f;
        int filled = (int)Math.Round(Math.Clamp(fraction, 0f, 1f) * 4f);
        for (int seg = 0; seg < 4; seg++)
        {
            if (_campCardGaugeSegments[card][gauge][seg] is not { } piece) continue;
            piece.Visible = seg < filled;
            piece.Position = new Vector2((inset + seg * segWidth), inset);
            piece.Size = new Vector2(Math.Max(1f, (segWidth - 1f) * (box.Size.X / 91f)), Math.Max(0f, box.Size.Y - inset * 2f));
        }
    }

    /// <summary>
    /// The camp STATUS page's four cards, each with the left edge of its own three gauges.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=5280 s) shows the four cards in a two by two grid: the
    /// left column's cards from game x 40 to 315 and the right column's from 324 to 600, the
    /// top row's from game y 81 to 257 and the bottom row's from 268 to 445.  Each card
    /// carries its three gauges at its own right, from game x 208 to 299 in the left column
    /// and from 493 to 584 in the right one.
    /// </remarks>
    public static readonly float[] CampStatusGaugeX = [208f, 493f, 208f, 493f, 208f];

    /// <summary>The camp STATUS page's card gauges' width, in game pixels.</summary>
    public const float CampStatusGaugeWidth = 92f;

    /// <summary>The camp STATUS page's card gauges' height, in game pixels.</summary>
    public const int CampStatusGaugeHeight = 12;

    /// <summary>
    /// The camp STATUS page's card gauges' tops, in game pixels: the force points', the
    /// material count's and the vitality's.
    /// </summary>
    /// <remarks>
    /// The longplay shows the force points' bar in a dark frame from game y 139 to 150, the
    /// material count's from 154 to 165 and the vitality's from 164 to 176.
    /// </remarks>
    public static readonly int[] CampStatusGaugeY = [139, 154, 164];

    /// <summary>
    /// The camp STATUS page's card gauges, each with its own left edge, width, top and
    /// height, in game pixels, measured from their card's own left and top.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The longplay (WA3 part 2, t=5280 s) shows each card with three gauges in a dark
    /// frame at the card's right:
    /// </para>
    /// <list type="bullet">
    /// <item><description>the **force points'** bar, blue and segmented, in a frame from
    /// game x 208 to 299 and y 140 to 149, with the filled part from 234 to 241;</description></item>
    /// <item><description>the **material count's** bar, orange and split into four, from
    /// game x 211 to 228 and y 151 to 154;</description></item>
    /// <item><description>the **vitality's** bar, orange and solid, from game x 244 to 294
    /// and y 167 to 174.</description></item>
    /// </list>
    /// </remarks>
    public static readonly (float X, float Y, float W, float H)[] CampStatusGaugeRects =
    [
        (164f, 55f, 91f, 9f),
        (167f, 66f, 83f, 4f),
        (200f, 82f, 50f, 7f),
    ];

    /// <summary>
    /// The camp menu's gauge box's own top within the camp window, in game pixels.
    /// </summary>
    /// <remarks>
    /// The gauge box is a row of the camp menu's own column, below the tab bar, so the
    /// places inside it are measured from there.
    /// </remarks>
    public const float CampStatusGaugeBoxTop = 63f;

    /// <summary>
    /// The camp window's own top, in game pixels: the tab bar's height.
    /// </summary>
    /// <remarks>
    /// The camp window's own box begins below the tab bar, which is forty game pixels tall,
    /// so the places inside it are measured from there.
    /// </remarks>
    public const float CampStatusWindowTop = 40f;

    /// <summary>
    /// The camp STATUS page's cards' grid's left edge, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay shows the left column's cards from game x 40.
    /// </remarks>
    public const float CampStatusCardLeft = 40f;

    /// <summary>The camp STATUS page's cards' grid's width, in game pixels.</summary>
    public const float CampStatusGridWidth = 561f;

    /// <summary>
    /// The camp STATUS page's four cards' own tops, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay shows the top row's cards from game y 81 and the bottom row's from 268.
    /// </remarks>
    public static readonly int[] CampStatusCardTop = [81, 81, 268, 268, 455];

    /// <summary>Places the camp STATUS page's cards' gauges again, once the camp is laid out.</summary>
    /// <summary>The camp menu's own box's origin in the viewport, in game pixels.</summary>
    private Vector2 _campVBoxOrigin;

    /// <summary>The camp menu's box that holds the STATUS page's cards' gauges.</summary>
    private Control? _campGaugeOverlay;

    private void RelayoutCampCardGauges()
    {
        bool statusPage = _campPage == 1;
        for (int i = 0; i < _campCards.Length; i++) LayoutCampCardGauges(i, statusPage);
    }

    private void RefreshCampMenu()
    {
        if (_campLabel is null) return;
        // The retail's camp item rows are twenty game pixels apart on a 448-tall screen, so the
        // grid needs the panel's own scale to place them.
        if (_campItemGrid is not null && _campPanel is not null && _campPanel.Size.Y > 0f)
        {
            _campItemGrid.GameScale = _campPanel.Size.Y / 448f;
            // The grid's own place is only known once the panel has laid out, so its rows are
            // placed again here.
            _campItemGrid.Relayout();
            // The game's 640 by 448 screen is scaled to the viewport and CENTRED in it, so the
            // screen's left edge is not the viewport's.  The retail's world map draws its region
            // list at (PanelX - (640 - viewportWidth / scale) / 2) * scale, and the camp menu's
            // list and tab bar use the same origin.
            if (GetViewport() is { } campViewport && campViewport.GetVisibleRect().Size.X > 0f)
            {
                float campScale = _campPanel.Size.Y / 448f;
                // The game's 640 by 448 screen is scaled to the viewport and CENTRED in it, so
                // the screen's left edge is not the viewport's: the offset is half of what is
                // left over.  The retail's world map draws its region list at the same origin.
                _campItemGrid.GameLeft = (campViewport.GetVisibleRect().Size.X / campScale - 640f) / 2f;
            }
        }
        // The camp page tab bar's tabs sit at game x 187, 233, 283, 331, 378 and 427, so the bar
        // needs the panel's own scale to place them.
        if (_campPageBar is not null && _campPanel is not null && _campPanel.Size.Y > 0f)
        {
            _campPageBar.GameScale = _campPanel.Size.Y / 448f;
            if (GetViewport() is { } campViewport && campViewport.GetVisibleRect().Size.X > 0f)
            {
                float campScale = _campPanel.Size.Y / 448f;
                _campPageBar.GameLeft = (campViewport.GetVisibleRect().Size.X / campScale - 640f) / 2f;
            }
        }
        // The retail's camp Item page is the list alone: no party cards and no button strip
        // (the longplay's camp Item page at WA3 part 2, t=3715 s, shows only the tab bar and
        // the three columns of items).
        bool itemPage169 = _campPage == 0 && _campItemMenuOpen;
        // The retail's camp GARDEN page is a menu and the garden's plot grid, not the
        // party's cards: the disc draws the garden's four by four grid of plots in a window
        // of its own (the loop at 0x00226C9C..0x00226DD4), so the cards go there too.
        bool gardenPage169 = _campPage == 3;
        if (_campSystemWindow is { } systemWindow)
        {
            // The System window is the camp's own window, at game x 92 and y 144.
            systemWindow.Visible = _campPage == 4 && _campSystemSubMode == 3;
            if (_campPanel is not null && _campPanel.Size.Y > 0f && GetViewport() is { } sv
                && sv.GetVisibleRect().Size.Y > 0f)
            {
                float systemScale = _campPanel.Size.Y / 448f;
                systemWindow.GameScale = systemScale;
                systemWindow.GameLeft = (sv.GetVisibleRect().Size.X / systemScale - 640f) / 2f;
            }
        }
        if (_campGardenGrid is { } gardenGrid)
        {
            // The garden's grid is placed in the game's own coordinates, like the camp bar's
            // tabs, so it lands where the retail puts it.
            gardenGrid.Visible = gardenPage169;
            if (_campPanel is not null && _campPanel.Size.Y > 0f && GetViewport() is { } gv
                && gv.GetVisibleRect().Size.Y > 0f)
            {
                float gardenScale = _campPanel.Size.Y / 448f;
                gardenGrid.GameScale = gardenScale;
                gardenGrid.GameLeft = (gv.GetVisibleRect().Size.X / gardenScale - 640f) / 2f;
            }
            gardenGrid.SetPlots();
        }
        // The retail's camp SYSTEM page is a window of its own -- the disc puts it at game x 92
        // and y 144 (`li a0,92` / `li a1,144` at 0x00226E1C / 0x00226E20) -- so the party's
        // cards go there as well.
        bool systemPage169 = _campPage == 4;
        if (_campPortraitStrip is not null) _campPortraitStrip.Visible = !itemPage169 && !gardenPage169 && !systemPage169;
        if (_campButtonStrip is not null) _campButtonStrip.Visible = !itemPage169 && !gardenPage169 && !systemPage169;
        if (_campPageBar is not null) _campPageBar.SetActivePage(_campPage);
        if (_campTabLabel is not null) _campTabLabel.Text = _campPage switch
        {
            0 => "Items & Status",
            1 => "Character Status",
            2 => "ARMs & Medium",
            3 => "Garden & Quests",
            4 => "System & Data",
            _ => "World Map",
        };
        for (int i = 0; i < CampCardCapacity; i++)
        {
            if (_campCards[i] is null) continue;
            bool hasMember = i < _content.World.Party.Count;
            _campCards[i].Visible = hasMember;
            if (!hasMember) continue;
            Wild3PartyMember pm = _content.World.Party[i];
            bool isLeader = i == _content.World.ActiveLeaderIndex;
            if (_campCards[i].GetThemeStylebox("panel") is StyleBoxFlat csb)
            {
                csb.BorderColor = isLeader ? ParchmentGreen : ParchmentEdge;
                csb.BgColor = isLeader ? ParchmentCardActiveBg : ParchmentCardBg;
            }
            // The retail's status page's card shows the member's **bust** faded into the
            // card behind the numbers -- the longplay (WA3 part 2, t=5280 s) shows Virginia's
            // face filling the card under the LV, HP and FP lines -- so the bust is used
            // where the stage's own event image has one, and the face tile otherwise.
            if (_campCardPortraits[i].Texture is null)
            {
                int campDrifter = i;
                if (i < _content.World.Party.Count)
                {
                    Wild3PartyMember campMember = _content.World.Party[i];
                    campDrifter = campMember.Drifter;
                    for (int d = 0; campDrifter < 0 && d < 4; d++)
                        if (campMember.Name == (_content.World.DrifterName(d) ?? (_content.Catalog is { } campNames && d < campNames.PartyNames.Count ? campNames.PartyNames[d] : null)))
                            campDrifter = d;
                }
                Texture2D? campBust = null;
                if (campDrifter >= 0 && _eventImage is { } campImage
                    && !_bustTextures.TryGetValue((campImage, campDrifter * DrifterBusts), out campBust))
                {
                    campBust = campImage.DecodeBust(campDrifter * DrifterBusts) is { } campRgba
                        ? ImageTexture.CreateFromImage(Image.CreateFromData(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight, false, Image.Format.Rgba8, campRgba))
                        : null;
                    _bustTextures[(campImage, campDrifter * DrifterBusts)] = campBust;
                }
                _campCardPortraits[i].Texture = campBust ?? (_content.LoadPortraitTile(i % 4) as Texture2D);
            }
            string pips = new string('*', Math.Clamp(pm.Bullets, 0, pm.MaxBullets)) + new string('-', Math.Max(0, pm.MaxBullets - pm.Bullets));
            string koTag = pm.Hp <= 0 ? " [KO]" : "";
            // The camp menu's STATUS page shows each member's own numbers, one a line, with
            // the LABEL in green and the VALUE in the panel's own ink: LV, HP, FP, VIT, MTC and
            // NXT, the name beside the LV and the CONDITION under them.  The longplay (WA3 part
            // 2, t=5280 s) shows exactly that on the status page's four cards.
            bool statusPage200 = _campPage == 1;
            // The camp's ARM page is the same card with the member's **ARM** on it: the disc
            // draws one window per member at the camp window's offsets 192, 256, 320, 384 and
            // 448 (`0x00226B9C`..`0x00226BD0`).
            bool armPage200 = _campPage == 2;
            if (_campCardStatusGrid[i] is { } statusGrid) statusGrid.Visible = statusPage200 || armPage200;
            if (_campCardStatusName[i] is { } statusNameLabel) statusNameLabel.Visible = statusPage200;
            if (_campCardStatusCondition[i] is { } statusConditionLabel) statusConditionLabel.Visible = statusPage200;
            if ((statusPage200 || armPage200) && _campCardStatusValues[i] is { } values)
            {
                // The retail draws these numbers with the printf formats it keeps in its own
                // string block at 0x004DAD98: the level in three columns, the health as the
                // current over the maximum in four and six columns, the force points over a
                // hundred, the material count and the material's own count in three columns
                // each, and the experience in seven.  The longplay (WA3 part 2, t=5280 s)
                // shows "LV  30 Virginia", "HP 1138/ 1138", "FP  30/100", "VIT 100/100",
                // "MTC   5/  5" and "NXT   8401".
                IReadOnlyList<string> fmt200 = _content.Executable?.CampStatusFormats ?? [];
                string levelFmt200 = fmt200.Count > 0 ? fmt200[0] : "%3d";
                string hpFmt200 = fmt200.Count > 1 ? fmt200[1] : "%4d";
                string hpMaxFmtFmt200 = fmt200.Count > 2 ? fmt200[2] : "%6d";
                string fpFmt200 = fmt200.Count > 3 ? fmt200[3] : "/100";
                string mtcFmt200 = fmt200.Count > 4 ? fmt200[4] : "%3d/%3d";
                string expFmt200 = fmt200.Count > 5 ? fmt200[5] : "%7d";
                if (armPage200)
                {
                    // The camp's ARM page carries the member's **ARM** on the card: the disc
                    // draws one window per member, and the retail's page names the ARM and its
                    // upgrades.
                    values[0].Text = pm.Name.Length > 0 ? $"{pm.Name}  {pm.ArmName}" : pm.ArmName;
                    values[1].Text = $"Lv{pm.Level}  {pm.ArmUpgradeLevel}/15";
                    values[2].Text = $"PWR {pm.ArmPowerRating}";
                    values[3].Text = $"MTC {pm.Bullets}/{pm.MaxBullets}";
                    values[4].Text = $"EXP {pm.Experience}";
                    values[5].Text = string.Empty;
                    if (_campCardStatusName[i] is { } armName) armName.Text = string.Empty;
                    if (_campCardStatusCondition[i] is { } armCond)
                        armCond.Text = pm.ArmName;
                }
                else
                {
                values[0].Text = pm.Name.Length > 0
                    ? $"{pm.Level.ToString().PadLeft(levelFmt200.Length - 1)}  {pm.Name}"
                    : pm.Level.ToString();
                values[1].Text = $"{pm.Hp.ToString().PadLeft(hpFmt200.Length - 1)}/{pm.MaxHp.ToString().PadLeft(hpMaxFmtFmt200.Length - 1)}";
                values[2].Text = $"{pm.Fp.ToString().PadLeft(4)}{fpFmt200}";
                // The vitality and the material count are each a pair of numbers in three
                // columns, and the experience is in seven.
                // The vitality is the member's own percentage over a hundred.
                values[3].Text = $"{pm.Vit.ToString().PadLeft(3)}/100";
                values[4].Text = $"{pm.Bullets.ToString().PadLeft(3)}/{pm.MaxBullets.ToString().PadLeft(3)}";
                values[5].Text = pm.Experience.ToString().PadLeft(expFmt200.Length - 1);
                // The retail's card carries the member's name only once, on the level's own
                // line, so the separate name line goes.
                if (_campCardStatusName[i] is { } statusName) statusName.Text = string.Empty;
                if (_campCardStatusCondition[i] is { } statusCondition)
                    statusCondition.Text = pm.Hp <= 0 ? "CONDITION DOWN!" : "CONDITION GREEN!";
                }
            }
            // The card's three gauges: the force points, the material count and the vitality.
            // The force points are over a hundred, the material count is over the member's own
            // count, and the vitality is the health over the health's maximum.
            LayoutCampCardGauges(i, statusPage200);
            // The gauges are placed against the card's own place, which is only known once
            // the camp panel has been laid out, so they are placed again on the next frame.
            CallDeferred(nameof(RelayoutCampCardGauges));
            if (statusPage200)
            {
                // The gauges' fills are their own parts: the force points over a hundred, the
                // material count over the member's own count, and the vitality the health over
                // the health's maximum.
                SetCampCardGaugeFill(i, 0, Math.Clamp(pm.Fp, 0, 100) / 100f);
                SetCampCardGaugeFill(i, 1, pm.MaxBullets > 0 ? Math.Clamp(pm.Bullets, 0, pm.MaxBullets) / (float)pm.MaxBullets : 0f);
                SetCampCardGaugeFill(i, 2, pm.MaxHp > 0 ? Math.Clamp(pm.Hp, 0, pm.MaxHp) / (float)pm.MaxHp : 0f);
            }
            _campCardLabels[i].Text = statusPage200
                ? string.Empty
                : $"{(isLeader ? ">>" : "")}{pm.Name} Lv{pm.Level}{koTag}\nHP {pm.Hp}/{pm.MaxHp} [{pips}]";
            _campCardHpBars[i].MaxValue = Math.Max(1, pm.MaxHp);
            _campCardHpBars[i].Value = pm.Hp;
            float hpPct = (float)pm.Hp / Math.Max(1, pm.MaxHp);
            Color hpCol = hpPct > 0.5f ? new Color(0.24f, 0.82f, 0.36f) : (hpPct > 0.25f ? new Color(0.95f, 0.82f, 0.20f) : new Color(0.92f, 0.24f, 0.22f));
            if (_campCardHpBars[i].GetThemeStylebox("fill") is StyleBoxFlat hsb)
                hsb.BgColor = hpCol;
            else
                _campCardHpBars[i].AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = hpCol });
        }
        string tabBar = string.Join("  ", CampTabNames.Select((t, i) => i == _campPage ? $">>{t}<<" : t));
        var lines = new List<string>
        {
            $"{tabBar}   [L/R]",
            $"({(_content.World.CurrentChapter == 0 ? "Prologue" : $"Ch.{_content.World.CurrentChapter}")}) {(StageTitle.Length > 0 ? StageTitle : StageName)}{(StageFloorNumber > 0 ? $" [FLOOR:{StageFloorNumber:D3}]" : "")}   Gella:{_content.World.Gella}G  Chests:{_content.World.OpenedChestCount}  Migrant Lv{_content.World.EffectiveMigrantLevel}  ECN:{_content.World.EncounterGauge}/{_content.World.EncounterGaugeLimit}  TIME {TimeSpan.FromSeconds(_content.World.PlayTimeSeconds).ToString(@"hh\:mm\:ss")}",
            "------------------------------------------------------------------------",
        };
        // The camp Item page draws its list in the retail's icon grid, not in the text body.
        if (_campItemGrid is not null && !(_campPage == 0 && _campItemMenuOpen)) _campItemGrid.Visible = false;
        if (_campPage == 0 && _campItemMenuOpen) // INTERACTIVE CAMP ITEM INVENTORY (0x002E3390 / 0x002DFB88)
        {
            var ciLbls = _content.Executable?.CampItemMenuLabels;
            string Ci(int idx, string fb) => ciLbls is not null && idx < ciLbls.Count && ciLbls[idx].Length > 0 ? ciLbls[idx] : fb;
            string sortCatLbl = _content.World.ItemSortPriority switch
            {
                Wild3ItemCategory.Gear => Ci(5, "Gear"),
                Wild3ItemCategory.EventItems => Ci(6, "Event Items"),
                _ => Ci(4, "Consumables"),
            };
            int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
            string tgtTag = li < _content.World.Party.Count
                ? $"{_content.World.Party[li].Name} HP {_content.World.Party[li].Hp}/{_content.World.Party[li].MaxHp}"
                : "Party";
            int maxItems = _content.Catalog?.ItemNames.Count ?? 256;
            List<int> held = _content.World.GetSortedHeldItemIds(maxItems, _content.Executable?.ItemRecords);
            _campItemMenuCursor = held.Count > 0 ? Math.Clamp(_campItemMenuCursor, 0, held.Count - 1) : 0;
            string orderTag = _content.World.HasCustomItemOrder ? $"{Ci(2, "Move")} (Custom)" : $"{Ci(3, "Sort")}: {sortCatLbl}";
            lines.Add($"=== {Ci(0, "Item").ToUpperInvariant()} ({Ci(1, "Use")} / {Ci(2, "Move")} / {orderTag}) ===   Target: {tgtTag}");
            lines.Add("");
            // SCUS_972.03 0x00221D50..0x00221F70: the retail camp Item page is a THREE-COLUMN
            // grid of FIFTEEN rows, filled column by column, each row the item's 24 by 20 icon
            // (the executable's inline UI icon table at 0x0030B690 at item id + 64), its name and
            // its count.  The longplay of the retail page (part 2, t=3715) shows exactly that.
            if (_campItemGrid is not null)
            {
                _campItemGrid.Visible = true;
                // The active tab is the camp Item submenu's own tab, and Move while an item is
                // grabbed.
                _campItemGrid.SetActiveTab(_campItemMoveSource >= 0 ? 1 : _campItemTab);
                // SCUS_972.03 0x00222370..0x002223D8: the camp Item page's own row of five tabs
                // -- the Sort submenu's entries -- is drawn only when the Sort tab is the
                // active one.  The longplay's camp Item page (WA3 part 2, t=3711 s) shows the
                // page with only the camp menu's own Use / Move / Sort row above the list.
                _campItemGrid.SetSortTabsVisible(_campItemTab == 2);
                _campItemGrid.ClearRows();
                for (int slot = 0; slot < CampItemGridCapacity && slot < held.Count; slot++)
                {
                    int id = held[slot];
                    string nm = _content.Catalog is { } cat && id < cat.ItemNames.Count && cat.ItemNames[id].Length > 0 ? cat.ItemNames[id] : $"Item #{id}";
                    // The retail's camp item icon is the inline UI icon at item id + 64.
                    var icon = _content.LoadInterfaceIcon(id + 64);
                    // SCUS_972.03 0x00221ED4..0x00221EF0: the item's name is drawn in the dim
                    // colour 7 instead of the panel's own colour 1 when the item cannot be used
                    // where the player is standing.
                    bool usable = _content.World.IsCampItemUsable(id, InOverworld);
                    // The retail also greys an item the party has none of: the longplay (WA3
                    // part 2, t=3711 s) shows "Mini Carrot" in the dim colour with a dim icon
                    // while "Heal Berry" and "Holy Root" are in the panel's own ink.
                    int campHeld = _content.World.GetItemCount(id);
                    if (campHeld <= 0) usable = false;
                    _campItemGrid.SetRow(slot, icon, nm, campHeld, slot == _campItemMenuCursor, usable);
                }
            }
            if (held.Count == 0)
            {
                lines.Add("  (No items carried)");
            }
            else
            {
                int selId = held[_campItemMenuCursor];
                string desc = _content.Catalog?.FormatItemDescription(selId) ?? "";
                lines.Add("------------------------------------------------------------------------");
                if (desc.Length > 0) lines.Add(desc);
            }
            string itemCtxHelp = _campItemMoveSource >= 0
                ? RetailCampItemHelp(1, "Manually rearrange items yourself.")
                : RetailCampItemHelp(0, "Apply the effects of the selected item.");
            lines.Add($"  {itemCtxHelp}");
            lines.Add($"[U/D] Select  [O] {Ci(1, "Use")}  [Sq/M] {Ci(2, "Move")}  [L1/R1] Target Drifter  [S] {Ci(3, "Sort")}  [X] Back");
        }
        else if (_campPage == 0 && _campForceToolsOpen && _content.World.Party.Count > 0) // INTERACTIVE FORCE ABILITY & FIELD TOOLS (0x002E33B8 / 0x002D6534)
        {
            int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
            Wild3PartyMember m = _content.World.Party[li];
            int dIdx = m.Drifter is >= 0 and < 4 ? m.Drifter : Math.Clamp(li, 0, 3);
            var faLbls = _content.Executable?.ForceAbilityMenuLabels;
            string Fa(int i, string fb) => faLbls is not null && i < faLbls.Count && faLbls[i].Length > 0 ? faLbls[i] : fb;
            var anLbls = _content.Executable?.AnalyzeAndMediumLabels;
            string An(int i, string fb) => anLbls is not null && i < anLbls.Count && anLbls[i].Length > 0 ? anLbls[i] : fb;
            string personalForce = dIdx switch
            {
                0 => $"{An(31, "Mystic"),-14} {Fa(1, "FP Cost")}: 25    — {RetailMenuHelp(22, "Apply the effects of an item.")}",
                1 => $"{An(32, "Accelerator"),-14} {Fa(1, "FP Cost")}: 25    — {RetailMenuHelp(23, "Perform the command selected at the start of the turn.")}",
                2 => $"{An(33, "Lock On"),-14} {Fa(1, "FP Cost")}: 25    — {RetailMenuHelp(24, "Doubles the power of your ARM and increases accuracy to 100%.")}",
                _ => $"{An(34, "Extension"),-14} {Fa(1, "FP Cost")}: 25    — {RetailMenuHelp(25, "Expand the Arcana effects to multiple targets.")}",
            };
            int gatFpPer = Wild3Battle.RetailGatlingFpPerBullet(dIdx, m.WeightLevel);
            lines.Add($"=== {m.Name.ToUpperInvariant()} — {Fa(0, "Force Ability").ToUpperInvariant()} & FIELD TOOLS ===");
            lines.Add($"  Lv1 {personalForce}");
            lines.Add($"  Lv2 {"Gatling",-14} {Fa(1, "FP Cost")}: {gatFpPer}/b  — {RetailMenuHelp(20, "Continuously perform Shoot (Attack).")}");
            lines.Add($"  Lv2 {"Full Guard",-14} {Fa(1, "FP Cost")}: 25    — {RetailMenuHelp(9, "Reduce damage received.")}");
            string sumName = m.EquippedMediumId >= 0 && _content.Catalog is { } sc && m.EquippedMediumId < sc.GuardianNames.Count ? sc.GuardianNames[m.EquippedMediumId] : "Guardian";
            lines.Add($"  Lv3 {$"Summon ({sumName})",-14} {Fa(1, "FP Cost")}: {Fa(2, "All"),-5} — {RetailMenuHelp(21, "Summon guardian. Its power is relative to current FP.")}");
            lines.Add($"  Lv4 {"Finest Arts",-14} {Fa(1, "FP Cost")}: 100   — Empty-clip 100 FP ARM finisher.");
            lines.Add("------------------------------------------------------------------------");
            IReadOnlyList<Wild3Tool> tools = Wild3World.ResolveMemberTools(dIdx);
            int activeSlot = _content.World.GetActiveToolSlot(dIdx);
            for (int t = 0; t < tools.Count; t++)
            {
                string mark = t == _campForceToolsCursor ? ">>" : "  ";
                int rId = Wild3World.ToRetailToolId(tools[t]);
                string tName = Wild3World.ResolveRetailToolName(tools[t], _content.Executable);
                string tDesc = _content.Executable is { FieldToolDescriptions.Count: > 0 } && rId >= 0 && rId < _content.Executable.FieldToolDescriptions.Count
                    ? _content.Executable.FieldToolDescriptions[rId] : "";
                string eqTag = t == activeSlot ? "[ACTIVE]" : "        ";
                lines.Add($"{mark} {tName,-18} {eqTag}  {tDesc}");
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[U/D] Select Tool  [O] Equip Tool  [L1/R1] Drifter  [X] Back");
        }
        else if (_campPage == 0 && _campFormationOpen) // INTERACTIVE RETAIL FORMATION MANAGER (0x002E35B0 / 0x002E4288)
        {
            var fmLbls = _content.Executable?.FormationMenuLabels;
            string Fm(int idx, string fb) => fmLbls is not null && idx < fmLbls.Count && fmLbls[idx].Length > 0 ? fmLbls[idx] : fb;
            var scLbls = _content.Executable?.SandcraftDockLabels;
            string ScSt(int st) => scLbls is not null && 3 + st < scLbls.Count && scLbls[3 + st].Length > 0
                ? scLbls[3 + st]
                : Wild3World.SandcraftStationNames[Math.Clamp(st, 0, 3)];
            bool scUnlocked = _content.World.IsTransportUnlocked(Wild3Transport.Sandcraft) && _content.World.ActivePartySlotCount >= 4;
            string orderVal = _content.World.BattleManualActionOrder ? "Manual" : "RFX Order";
            lines.Add($"=== {Fm(0, "Formation").ToUpperInvariant()} ({Fm(1, "Switch")} / {Fm(2, "Action Turn")}) ===");
            lines.Add($"{(_campFormationCursor == 0 ? ">>" : "  ")} {Fm(2, "Action Turn"),-16}: [{orderVal}]");
            lines.Add("------------------------------------------------------------------------");
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                Wild3PartyMember m = _content.World.Party[i];
                string mark = _campFormationCursor == i + 1 ? ">>" : "  ";
                string rowTag = m.BackRow ? "BACK " : "FRONT";
                int rank = _content.World.GetManualActionRank(i) + 1;
                string rankTag = _content.World.BattleManualActionOrder ? $"Order:#{rank}" : $"(Manual:#{rank})";
                string scTag = scUnlocked ? $"   Sandcraft:[{ScSt(_content.World.GetSandcraftStation(i))}]" : "";
                lines.Add($"{mark} {m.Name,-10} Row:[{rowTag}]   {rankTag,-12}   RFX:{m.Rfx,3}{scTag}");
            }
            lines.Add("------------------------------------------------------------------------");
            string fmHelp = _campFormationCursor == 0
                ? RetailMenuHelp(32, "Change turn order.")
                : (scUnlocked ? RetailCampItemHelp(9, "Change configuration of Sandcraft.") : RetailMenuHelp(31, "Change order of characters."));
            lines.Add($"  {fmHelp}");
            lines.Add("[U/D] Select  [O] Toggle Row / Order  [L/R] Manual Order #1-4  [Sq/C] Sandcraft Crew  [X] Back");
        }
        else if (_campPage == 0) // STATUS & ITEMS (Character / Sandcraft / Lombardia)
        {
            if (_campStatusView == 1 && !_content.World.IsTransportUnlocked(Wild3Transport.Sandcraft)) _campStatusView = 0;
            if (_campStatusView == 2 && !_content.World.IsTransportUnlocked(Wild3Transport.Lombardia)) _campStatusView = 0;
            string vBar = $"{(_campStatusView == 0 ? "[Character]" : " Character ")}  "
                + $"{(_content.World.IsTransportUnlocked(Wild3Transport.Sandcraft) ? (_campStatusView == 1 ? "[Sandcraft]" : " Sandcraft ") : " (Sandcraft locked) ")}  "
                + $"{(_content.World.IsTransportUnlocked(Wild3Transport.Lombardia) ? (_campStatusView == 2 ? "[Lombardia]" : " Lombardia ") : " (Lombardia locked) ")}   [V]";
            lines.Add(vBar);
            if (_campStatusView == 1 && _content.Executable is { SandcraftParts.Count: >= 32 } scExe)
            {
                var load = _content.World.ComputeSandcraftLoad(scExe);
                var cannon = scExe.SandcraftParts[Math.Clamp(_content.World.EquippedSandcraftCannon, 0, 7)];
                var harpoon = scExe.SandcraftParts[Math.Clamp(_content.World.EquippedSandcraftHarpoon, 8, 15)];
                var frame = scExe.SandcraftParts[Math.Clamp(_content.World.EquippedSandcraftFrame, 16, 23)];
                var engine = scExe.SandcraftParts[Math.Clamp(_content.World.EquippedSandcraftEngine, 24, 31)];
                _content.World.SyncVehicleMaxHp(scExe);
                lines.Add($"SANDCRAFT  HP:{_content.World.SandcraftHp}/{_content.World.SandcraftMaxHp}  Weapon:{_content.World.SandcraftWeapon}  Cannon Lv{_content.World.SandcraftCannonLevel}  Hull Lv{_content.World.SandcraftHullLevel}");
                lines.Add($"  Cannon:  {cannon.Name,-18} SHT:{cannon.Sht,3}  HIT:{cannon.Hit,3}  WGT:{cannon.Weight}");
                lines.Add($"  Harpoon: {harpoon.Name,-18} SHT:{harpoon.Sht,3}  HIT:{harpoon.Hit,3}  WGT:{harpoon.Weight}");
                lines.Add($"  Frame:   {frame.Name,-18} DEF:{frame.Defense,3}  MGR:{frame.MagicDefense,3}  WGT:{frame.Weight}");
                string scPayLbl = scExe.SandcraftLoadLabels is { Count: > 0 } && scExe.SandcraftLoadLabels[0].Length > 0 ? scExe.SandcraftLoadLabels[0] : "Payload";
                string scWgtLbl = scExe.SandcraftLoadLabels is { Count: > 1 } && scExe.SandcraftLoadLabels[1].Length > 0 ? scExe.SandcraftLoadLabels[1] : "(Weight)";
                string scLoadLbl = scExe.SandcraftLoadLabels is { Count: > 2 } && scExe.SandcraftLoadLabels[2].Length > 0 ? scExe.SandcraftLoadLabels[2] : "Load";
                lines.Add($"  Engine:  {engine.Name,-18} {scLoadLbl}:{engine.EngineOutput}  {scPayLbl} {scWgtLbl}:{load.TotalWeight}/{load.EngineOutput}{(load.Overweight ? $" [OVERWEIGHT -{_content.World.SandcraftOverweightHpPenalty(scExe)} HP]" : " [OK]")}");
                var crew = new List<string>();
                for (int i = 0; i < _content.World.Party.Count; i++)
                    crew.Add($"{_content.World.Party[i].Name}:{_content.World.GetSandcraftStationName(i)}");
                lines.Add("  Crew Stations: " + string.Join("  ", crew));
                var shells = new List<string>();
                for (int si = 0; si < Wild3Executable.SandcraftElementalShellLabelCount; si++)
                {
                    int cnt = _content.World.GetSandcraftShellCount(si);
                    if (cnt <= 0) continue;
                    string sLabel = scExe.SandcraftElementalShellLabels.Count > si && scExe.SandcraftElementalShellLabels[si].Length > 0
                        ? scExe.SandcraftElementalShellLabels[si]
                        : $"{Wild3World.SandcraftShellElement(si)} shell";
                    shells.Add($"{(si == _content.World.SelectedSandcraftShellIndex ? "*" : "")}{sLabel} x{cnt}");
                }
                lines.Add("  Elemental Shells: " + (shells.Count > 0 ? string.Join(", ", shells) : "None"));
                lines.Add("------------------------------------------------------------------------");
                lines.Add("[U/D] Drifter  [C] Cycle Crew Station  [V] Status View (Character/Sandcraft/Lombardia)");
            }
            else if (_campStatusView == 2)
            {
                int lLv = _content.World.LombardiaLevel;
                Wild3LevelScalingRow? lRow = _content.World.ResolveLombardiaStats();
                int avgLv = _content.World.Party.Count > 0 ? Math.Clamp((int)Math.Round(_content.World.Party.Average(p => p.Level)), 1, Wild3PartyMember.MaxLevel) : 1;
                _content.World.SyncVehicleMaxHp(_content.Executable);
                lines.Add($"LOMBARDIA  HP:{_content.World.LombardiaHp}/{_content.World.LombardiaMaxHp}  Dragon ARM Lv{lLv}  (Avg Party Lv{avgLv})");
                var lTop = _content.Executable?.LombardiaAndTopMenuLabels;
                string LTop(int idx, string fb) => lTop is not null && idx < lTop.Count && lTop[idx].Length > 0 ? lTop[idx] : fb;
                if (lRow is { } lr)
                {
                    lines.Add($"  HP:{lr.Hp}   DEF:{lr.Dfp} {LTop(16, "(Defend)")}   MGR:{lr.Mgr} {LTop(18, "(Resistance)")}   EVA:{lr.Eva} {LTop(21, "(Evasion)")}");
                    lines.Add($"  ATT:{lr.Atp} {LTop(15, "(Apply crew's attack.)")}   MAG {LTop(17, "(Apply crew's magic.)")}");
                    lines.Add($"  RFX:{lr.Rfx} {LTop(19, "(Apply crew's reaction.)")}   AIM:{lr.Aim} {LTop(20, "(Apply crew's accuracy.)")}");
                }
                else
                {
                    lines.Add("  DEF/MGR/EVA scale with party level; ATT/MAG/RFX/AIM apply crew's parameters.");
                }
                lines.Add("  Dragon ARM:");
                for (int aid = 110; aid <= 117; aid++)
                {
                    string n = _content.Catalog is { SkillNames: { } sn } && aid < sn.Count && sn[aid].Length > 0 ? sn[aid] : $"Action #{aid}";
                    string d = _content.Executable?.ResolveVehicleActionDescription(aid) ?? "";
                    lines.Add(d.Length > 0 ? $"    {n,-20} {d}" : $"    {n}");
                }
                lines.Add("------------------------------------------------------------------------");
                lines.Add("[V] Status View (Character/Sandcraft/Lombardia)");
            }
            else if (_campCharSubTab != 0 && _content.World.Party.Count > 0)
            {
                int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
                Wild3PartyMember m = _content.World.Party[li];
                IReadOnlyList<string>? rsLbls = _content.Executable?.ResultsAndStatusLabels;
                IReadOnlyList<string>? psLbls = _content.Executable?.PersonalSkillMenuLabels;
                string Rs(int idx, string fb) => rsLbls is not null && idx < rsLbls.Count && rsLbls[idx].Length > 0 ? rsLbls[idx] : fb;
                string PsLbl(int idx, string fb) => psLbls is not null && idx < psLbls.Count && psLbls[idx].Length > 0 ? psLbls[idx] : fb;
                IReadOnlyList<string>? tabLabels = _content.Executable?.StatusSubTabLabels;
                string Tab(int idx, string fb) => Rs(12 + idx, tabLabels is { Count: > 3 } && tabLabels[idx].Length > 0 ? tabLabels[idx] : fb);
                string cBar = string.Join("  ", new[]
                {
                    _campCharSubTab == 0 ? $"[{Tab(0, "Parameter")}]" : Tab(0, "Parameter"),
                    _campCharSubTab == 1 ? $"[{Tab(1, "Personal Skill")}]" : Tab(1, "Personal Skill"),
                    _campCharSubTab == 2 ? $"[{Tab(2, "Arcana")}]" : Tab(2, "Arcana"),
                    _campCharSubTab == 3 ? $"[{Tab(3, "ARM Specs")}]" : Tab(3, "ARM Specs"),
                });
                lines.Add($"{cBar}   [T]");
                if (_campCharSubTab == 1) // Personal Skill
                {
                    string m0 = _content.Catalog?.GuardianSummary(m.EquippedMediumId) ?? "-";
                    string m1 = m.MediumSlot1 >= 0 ? (_content.Catalog?.GuardianSummary(m.MediumSlot1) ?? "-") : "-";
                    string m2 = m.MediumSlot2 >= 0 ? (_content.Catalog?.GuardianSummary(m.MediumSlot2) ?? "-") : "-";
                    string psAutoHelp = RetailMenuHelp(15 + (int)_content.World.PersonalSkillAutoCategory, "Activate all personal skills evenly.");
                    lines.Add($"{m.Name} Lv{m.Level}  {PsLbl(0, "PS points")} ({PsLbl(6, "Points remaining:")} {m.PsPoints})   {PsLbl(3, "Auto")}: [{RetailPersonalSkillAutoLabel(_content.World.PersonalSkillAutoCategory)}] - {psAutoHelp}");
                    lines.Add($"  Mediums: [{m0}] [{m1}] [{m2}]");
                    List<(Wild3PersonalSkill Skill, int Rank, int RecordIndex)> learnedPs = _content.World.GetLearnedPersonalSkills(li);
                    if (learnedPs.Count == 0)
                    {
                        lines.Add($"  Learned: None  ({RetailMenuHelp(1, "Assign PS points to various skills associated with the medium.")})");
                    }
                    else
                    {
                        foreach (var (sk, rank, recIdx) in learnedPs.Take(8))
                        {
                            string psName = recIdx >= 0 && _content.Catalog is { } catPs
                                ? catPs.FormatPersonalSkillName(recIdx)
                                : sk.ToString();
                            string psDesc = recIdx >= 0 && _content.Catalog is { } catD
                                ? catD.ResolvePersonalSkillDescription(recIdx)
                                : "";
                            lines.Add($"  {psName,-18} Lv{rank}{(psDesc.Length > 0 ? $" - {psDesc}" : "")}");
                        }
                        if (learnedPs.Count > 8)
                            lines.Add($"  ... (+{learnedPs.Count - 8} more Personal Skills)");
                    }
                }
                else if (_campCharSubTab == 2) // Arcana / Enemy Powers
                {
                    if (m.HasCopiedEnemyPowers)
                    {
                        string epLbl = _content.Executable is { EnemyPowerLabels.Count: > 0 } && _content.Executable.EnemyPowerLabels[0].Length > 0
                            ? _content.Executable.EnemyPowerLabels[0] : "Enemy Power";
                        lines.Add($"{m.Name} — {epLbl} ({m.CopiedEnemyPowerIds.Count}):");
                        string fpReqLbl = _content.Executable is { CampItemMenuLabels.Count: > 8 } && _content.Executable.CampItemMenuLabels[8].Length > 0
                            ? _content.Executable.CampItemMenuLabels[8] : "FP Required";
                        foreach (int epId in m.CopiedEnemyPowerIds)
                        {
                            string epName = _content.Catalog is { SkillNames: { } sn } && epId >= 0 && epId < sn.Count && sn[epId].Length > 0 ? sn[epId] : $"Enemy Power #{epId}";
                            int epFp = _content.Executable?.Action(epId)?.FpMin ?? 12;
                            string epDesc = _content.Executable?.ResolveActionDescription(epId) ?? "";
                            lines.Add(epDesc.Length > 0 ? $"  {epName,-18} ({fpReqLbl}: {epFp}) - {epDesc}" : $"  {epName,-18} ({fpReqLbl}: {epFp})");
                        }
                    }
                    else
                    {
                        IReadOnlyList<Wild3ArcanaSpell> arcana = Wild3Catalog.ResolveMemberArcana(m, _content.World);
                        lines.Add($"{m.Name} — Arcana ({arcana.Count}):");
                        if (arcana.Count == 0)
                            lines.Add("  No mediums invoked.");
                        else
                            foreach (Wild3ArcanaSpell sp in arcana.Take(8))
                            {
                                string aDesc = _content.Catalog?.ResolveArcanaDescription(sp.Kind) ?? "";
                                string descTag = aDesc.Length > 0 ? $"  - {aDesc}" : $"  ({sp.Element})";
                                lines.Add($"  {sp.Name,-16} FP:{sp.FpCost,3}{descTag}");
                            }
                    }
                }
                else // ARM Specs
                {
                    lines.Add($"{m.Name} — {Rs(15, "ARM Specs")}: {m.ArmName}  (Upgrades: {m.ArmUpgradeLevel}/15, Power:{m.ArmPowerRating})");
                    lines.Add($"  {Rs(17, "(ATT Bonus)")}: +{m.ArmPower} (SHT Lv{m.ShotLevel})   {Rs(18, "(AIM Bonus)")}: +{m.ArmAim} (HIT Lv{m.HitLevel})");
                    lines.Add($"  {Rs(19, "(Bullets)")}: {m.Bullets}/{m.MaxBullets} (BLT Lv{m.BulletLevel})   {Rs(20, "(Weight)")}: Lv{m.WeightLevel}   {Rs(21, "(Critical)")}: Lv{m.CritLevel}");
                    var pStat = _content.Executable?.ParameterStatLabels;
                    var pSub = _content.Executable?.ParameterSubtitleLabels;
                    string PStat(int idx, string fb) => pStat is not null && idx < pStat.Count && pStat[idx].Length > 0 ? pStat[idx] : fb;
                    string PSub(int idx, string fb) => pSub is not null && idx < pSub.Count && pSub[idx].Length > 0 ? pSub[idx] : fb;
                    string luckLbl = _content.Executable?.FormatLuckRating(m.Luck) ?? m.Luck.ToString().ToUpperInvariant();
                    lines.Add($"  {PStat(8, "ATT")} {PSub(8, "(Attack)")}:{m.Attack}  {PStat(0, "DEF")} {PSub(0, "(Defense)")}:{m.Defense}  {PStat(1, "MAG")} {PSub(1, "(Magic)")}:{m.SpellPower}  {PStat(2, "MGR")} {PSub(2, "(Resistance)")}:{m.SpellDefense}");
                    lines.Add($"  {PStat(4, "RFX")} {PSub(4, "(Reflex)")}:{m.Rfx}  {PStat(9, "AIM")} {PSub(9, "(Accuracy)")}:{m.Aim}  {PStat(3, "EVA")} {PSub(3, "(Evasion)")}:{m.Eva}  {PStat(7, "LCK")} {PSub(7, "(Luck)")}:{luckLbl}");
                }
                lines.Add("------------------------------------------------------------------------");
                lines.Add("[U/D] Drifter  [T] Status Tab (Parameter/Personal Skill/Arcana/ARM Specs)  [V] Vehicle");
            }
            else
            {
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                Wild3PartyMember m = _content.World.Party[i];
                string lead = i == _content.World.ActiveLeaderIndex ? ">>" : "  ";
                string gear = Wild3World.ResolveGear(m.EquippedGearId).Name;
                string med = _content.Catalog?.GuardianSummary(m.EquippedMediumId) ?? "-";
                string expTag = m.Level >= Wild3PartyMember.MaxLevel ? "MAX" : $"Next:{m.ExpToNextLevel(_content.World.ExperienceTable)}";
                string rowTag = m.BackRow ? " [BACK]" : "";
                string stTag = m.Status != Wild3Status.None ? $" [{m.Status}]" : "";
                string luckLbl = _content.Executable?.FormatLuckRating(m.Luck) ?? m.Luck.ToString().ToUpperInvariant();
                lines.Add($"{lead}{m.Name,-8} Lv{m.Level,-2} HP {m.Hp,3}/{m.MaxHp,-3} VIT {m.Vit,3}% MTC {m.Mtc,2}/{m.MaxMtc,-2} Luck:{luckLbl,-6} {expTag,-8} [{med}]{rowTag}{stTag}");
            }
            if (_content.Catalog is { } catalog)
            {
                var held = new List<string>();
                int firstItemId = -1;
                foreach (int i in _content.World.GetSortedHeldItemIds(catalog.ItemNames.Count, _content.Executable?.ItemRecords))
                {
                    int qty = _content.World.GetItemCount(i);
                    if (qty > 0 && catalog.ItemNames[i].Length > 0)
                    {
                        if (firstItemId < 0) firstItemId = i;
                        held.Add($"{catalog.ItemNames[i]} x{qty}");
                    }
                }
                if (held.Count > 0)
                {
                    lines.Add("------------------------------------------------------------------------");
                    var ciLbls = _content.Executable?.CampItemMenuLabels;
                    string Ci(int idx, string fb) => ciLbls is not null && idx < ciLbls.Count && ciLbls[idx].Length > 0 ? ciLbls[idx] : fb;
                    string sortCatLbl = _content.World.ItemSortPriority switch
                    {
                        Wild3ItemCategory.Gear => Ci(5, "Gear"),
                        Wild3ItemCategory.EventItems => Ci(6, "Event Items"),
                        _ => Ci(4, "Consumables"),
                    };
                    lines.Add($"{Ci(0, "Item")} [{Ci(3, "Sort")}:{sortCatLbl} - S]: " + string.Join(", ", held));
                    string itemDesc = catalog.FormatItemDescription(firstItemId);
                    if (itemDesc.Length > 0)
                        lines.Add($"  {catalog.ItemNames[firstItemId]}: {itemDesc}");
                }
            }
            if (_content.World.Party.Count > 0)
            {
                Wild3Tool curTool = _content.World.ActiveTool;
                int retailToolId = _content.World.ActiveDrifterRetailToolId;
                string toolName = _content.Executable is { FieldToolNames.Count: > 0 } && retailToolId >= 0 && retailToolId < _content.Executable.FieldToolNames.Count
                    ? _content.Executable.FieldToolNames[retailToolId] : curTool.ToString();
                string toolDesc = _content.Executable is { FieldToolDescriptions.Count: > 0 } && retailToolId >= 0 && retailToolId < _content.Executable.FieldToolDescriptions.Count
                    ? _content.Executable.FieldToolDescriptions[retailToolId] : "";
                string orderTag = _content.World.BattleManualActionOrder ? "Manual" : "RFX Order";
                lines.Add($"Tool: {toolName}{(toolDesc.Length > 0 ? $" - {toolDesc}" : "")}   |   Action Turn: {orderTag} [F]");
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add($"[O] Heal  [I] Bag  [F] Form  [A] Force/Tools  [R1] Boost  [Sel] Row  [L1] Swap  [L2] Reload  [R2] Tent  [S] Sort  [T] Tab  [V] Veh  [Sq] Inn({_content.World.RetailInnCost()}G)");
            }
        }
        else if (_campPage == 2 && _campMediumMenuOpen && _content.World.Party.Count > 0) // INTERACTIVE 3-SLOT GUARDIAN MEDIUM MANAGER (0x002E3448 / 0x004DD5C0)
        {
            int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
            Wild3PartyMember m = _content.World.Party[li];
            var anLbls = _content.Executable?.AnalyzeAndMediumLabels;
            string An(int idx, string fb) => anLbls is not null && idx < anLbls.Count && anLbls[idx].Length > 0 ? anLbls[idx] : fb;
            string invLbl = An(17, "Invoke");
            string relLbl = An(29, "Release");
            string slotBar = string.Join("  ", Enumerable.Range(0, 3).Select(s =>
            {
                int mid = m.GetMediumSlot(s);
                string gn = mid >= 0 ? (_content.Catalog?.GuardianSummary(mid) ?? $"#{mid}") : "---";
                return s == _campMediumEditSlot ? $">>S{s + 1}:{gn}<<" : $"S{s + 1}:{gn}";
            }));
            lines.Add($"=== {m.Name.ToUpperInvariant()} — MEDIUM ({invLbl} / {relLbl}) ===");
            lines.Add($"Slots [L/R]: {slotBar}");
            lines.Add("");
            int start = Math.Clamp(_campMediumCursor - 4, 0, Math.Max(0, Wild3Catalog.GuardianCount - 9));
            int end = Math.Min(Wild3Catalog.GuardianCount, start + 9);
            for (int mid = start; mid < end; mid++)
            {
                string mark = mid == _campMediumCursor ? ">>" : "  ";
                string gName = _content.Catalog?.GuardianSummary(mid) ?? $"Medium #{mid}";
                var (ownerIdx, ownerSlot) = _content.World.FindMediumOwner(mid);
                string ownerTag = ownerIdx >= 0 && ownerIdx < _content.World.Party.Count
                    ? $"[{_content.World.Party[ownerIdx].Name} S{ownerSlot + 1}]"
                    : "[Free]";
                int gearCnt = _content.World.GetMediumAttachedGears(mid).Count;
                string statTag = "";
                if (_content.Executable is { MediumStatBonuses.Count: >= 12 } exeMed)
                {
                    int tblIdx = Wild3World.MediumStatTableIndex(mid);
                    if (tblIdx >= 0 && tblIdx < exeMed.MediumStatBonuses.Count)
                    {
                        int awakenedMask = _content.World.RetailAwakenedMediumMask;
                        int entryIdx = ((awakenedMask & (1 << tblIdx)) != 0 && tblIdx + 13 < exeMed.MediumStatBonuses.Count) ? tblIdx + 13 : tblIdx;
                        Wild3MediumStatPercent p = exeMed.MediumStatBonuses[entryIdx];
                        var sp = new List<string>(4);
                        if (p.AtpPct != 0) sp.Add($"ATT{p.AtpPct:+0;-0}%");
                        if (p.DfpPct != 0) sp.Add($"DEF{p.DfpPct:+0;-0}%");
                        if (p.MagPct != 0) sp.Add($"MAG{p.MagPct:+0;-0}%");
                        if (p.MgrPct != 0) sp.Add($"MGR{p.MgrPct:+0;-0}%");
                        if (p.RfxPct != 0) sp.Add($"RFX{p.RfxPct:+0;-0}%");
                        if (p.AimPct != 0) sp.Add($"AIM{p.AimPct:+0;-0}%");
                        if (p.EvaPct != 0) sp.Add($"EVA{p.EvaPct:+0;-0}%");
                        if (p.ExtraPct != 0) sp.Add($"HP{p.ExtraPct:+0;-0}%");
                        statTag = string.Join(" ", sp);
                    }
                }
                lines.Add($"{mark} {gName,-18} {ownerTag,-14} G:{gearCnt}/{Wild3World.MaxGearSlotsPerMedium}  {statTag}");
            }
            lines.Add("------------------------------------------------------------------------");
            string gearHint = _content.World.IsMediumPowerUnlocked ? "[G] Gears" : "[G] Gears(Locked)";
            lines.Add($"[U/D] Medium  [L/R] Slot  [O] {invLbl}  [Sq] {relLbl}  {gearHint}  [L1/R1] Drifter  [X] Back");
        }
        else if (_campPage == 2 && _campGearMenuOpen && _content.Executable is { } exeGear) // INTERACTIVE MEDIUM GEAR INSTALLATION (0x002E7A88)
        {
            string medName = _content.Catalog?.GuardianSummary(_campGearMediumId) ?? $"Medium #{_campGearMediumId}";
            IReadOnlyList<Wild3MediumGearEntry> attached = _content.World.GetMediumAttachedGears(_campGearMediumId);
            string attStr = attached.Count == 0
                ? "None"
                : string.Join(", ", attached.Select(e =>
                {
                    string gn = _content.Catalog is { } cg && e.GearItemId < cg.ItemNames.Count && cg.ItemNames[e.GearItemId].Length > 0 ? cg.ItemNames[e.GearItemId] : $"Gear #{e.GearItemId}";
                    string pn = _content.Catalog?.FormatPersonalSkillName(e.PersonalSkillId) ?? $"PS #{e.PersonalSkillId}";
                    return $"{gn} ({pn})";
                }));
            lines.Add($"=== MEDIUM GEAR INSTALL — {medName} ({attached.Count}/{Wild3World.MaxGearSlotsPerMedium}) [L/R] ===");
            lines.Add($"Attached: {attStr}");
            lines.Add("");
            List<int> gears = GetHeldInstallableGears();
            _campGearCursor = gears.Count > 0 ? Math.Clamp(_campGearCursor, 0, gears.Count - 1) : 0;
            if (gears.Count == 0)
            {
                lines.Add("  (No installable Gear items in inventory)");
            }
            else
            {
                int start = Math.Clamp(_campGearCursor - 3, 0, Math.Max(0, gears.Count - 8));
                int end = Math.Min(gears.Count, start + 8);
                for (int r = start; r < end; r++)
                {
                    int gid = gears[r];
                    string mark = r == _campGearCursor ? ">>" : "  ";
                    string gn = _content.Catalog is { } cg && gid < cg.ItemNames.Count && cg.ItemNames[gid].Length > 0 ? cg.ItemNames[gid] : $"Gear #{gid}";
                    int psId = exeGear.ResolveGearPersonalSkillId(gid);
                    string pn = _content.Catalog?.FormatPersonalSkillName(psId) ?? $"PS #{psId}";
                    lines.Add($"{mark} {gn,-20} x{_content.World.GetItemCount(gid),2}   -> {pn}");
                }
                int selGid = gears[_campGearCursor];
                int selPs = exeGear.ResolveGearPersonalSkillId(selGid);
                string psDesc = _content.Catalog?.ResolvePersonalSkillDescription(selPs) ?? "";
                lines.Add("------------------------------------------------------------------------");
                if (psDesc.Length > 0) lines.Add(psDesc);
            }
            lines.Add("[U/D] Select Gear  [L/R] Medium  [O] Attach  [Sq] Remove  [X] Back");
        }
        else if (_campPage == 2 && _campManualPsOpen && _content.World.Party.Count > 0) // MANUAL PERSONAL SKILL ALLOCATION (0x002E3578 / 0x004DDBF0)
        {
            int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
            Wild3PartyMember m = _content.World.Party[li];
            var psLbls = _content.Executable?.PersonalSkillMenuLabels;
            string Ps(int idx, string fb) => psLbls is not null && idx < psLbls.Count && psLbls[idx].Length > 0 ? psLbls[idx] : fb;
            List<Wild3PersonalSkillOption> opts = _content.World.GetAvailablePersonalSkills(li, _content.Executable?.PersonalSkills);
            _campManualPsCursor = opts.Count > 0 ? Math.Clamp(_campManualPsCursor, 0, opts.Count - 1) : 0;
            lines.Add($"=== {m.Name.ToUpperInvariant()} — {Ps(0, "PS points").ToUpperInvariant()} ({Ps(2, "Manual")}) ===");
            lines.Add($"{Ps(6, "Points remaining:")} {m.PsPoints}   |   {Ps(3, "Auto")}: {RetailPersonalSkillAutoLabel(_content.World.PersonalSkillAutoCategory)}   |   [K] {Ps(4, "Reset")}");
            lines.Add("");
            int start = Math.Clamp(_campManualPsCursor - 4, 0, Math.Max(0, opts.Count - 10));
            int end = Math.Min(opts.Count, start + 10);
            for (int r = start; r < end; r++)
            {
                Wild3PersonalSkillOption o = opts[r];
                string mark = r == _campManualPsCursor ? ">>" : "  ";
                string nm = _content.Catalog?.FormatPersonalSkillName(o.RecordIndex) ?? o.Skill.ToString();
                string rankTag = o.Rank >= o.MaxRank ? "MAX" : $"{o.Rank}{Ps(1, "/")}{o.MaxRank}";
                lines.Add($"{mark} {nm,-20} Lv {rankTag,-5}  {Ps(5, "Points required:")} {o.PsCost}");
            }
            if (opts.Count > 0)
            {
                Wild3PersonalSkillOption sel = opts[_campManualPsCursor];
                string desc = _content.Catalog?.ResolvePersonalSkillDescription(sel.RecordIndex) ?? "";
                lines.Add("------------------------------------------------------------------------");
                if (desc.Length > 0) lines.Add(desc);
            }
            lines.Add($"[U/D] Select  [O] Allocate  [L1] {Ps(3, "Auto")}  [K] {Ps(4, "Reset")}  [X] Back");
        }
        else if (_campPage == 2) // ARM & GUARDIAN MEDIUMS
        {
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                Wild3PartyMember m = _content.World.Party[i];
                string lead = i == _content.World.ActiveLeaderIndex ? ">>" : "  ";
                string m0 = _content.Catalog?.GuardianSummary(m.EquippedMediumId) ?? "-";
                string m1 = m.MediumSlot1 >= 0 ? (_content.Catalog?.GuardianSummary(m.MediumSlot1) ?? "-") : "-";
                string m2 = m.MediumSlot2 >= 0 ? $" [{_content.Catalog?.GuardianSummary(m.MediumSlot2) ?? "-"}]" : "";
                string pips = new string('*', Math.Clamp(m.Bullets, 0, m.MaxBullets)) + new string('-', Math.Max(0, m.MaxBullets - m.Bullets));
                int nextArmCost = Wild3World.NextArmUpgradeCost(m);
                string armCostTag = nextArmCost > 0 ? $"Lv{m.ArmUpgradeLevel}/15 ({nextArmCost}G)" : "Lv15 MAX";
                lines.Add($"{lead}{m.Name,-8} {m.ArmName,-13} ATP {m.Attack,3} [{pips}] {armCostTag} Pwr:{m.ArmPowerRating} PS:{m.PsPoints}");
                string gName = Wild3World.ResolveGear(m.EquippedGearId).Name;
                lines.Add($"         Mediums: [{m0}] [{m1}]{m2}  Gear:{gName}  PS:[{_content.World.FormatEffectivePersonalSkills(i)}]");
                if (i == _content.World.ActiveLeaderIndex)
                {
                    if (m.HasCopiedEnemyPowers)
                    {
                        string epList = string.Join(", ", m.CopiedEnemyPowerIds.Select(id =>
                            _content.Catalog is { SkillNames: { } sn } && id >= 0 && id < sn.Count && sn[id].Length > 0 ? sn[id] : $"#{id}"));
                        lines.Add($"         Enemy Power ({m.CopiedEnemyPowerIds.Count}): {epList}  ([E] Delete Enemy Power)");
                    }
                    else
                    {
                        IReadOnlyList<Wild3ArcanaSpell> arcana = Wild3Catalog.ResolveMemberArcana(m, _content.World);
                        string arcList = arcana.Count == 0 ? "None" : string.Join(", ", arcana.Take(6).Select(a => a.Name)) + (arcana.Count > 6 ? $" (+{arcana.Count - 6})" : "");
                        lines.Add($"         Arcana ({arcana.Count}): {arcList}");
                    }
                    if (m.EquippedMediumId >= 0)
                    {
                        IReadOnlyList<Wild3MediumGearEntry> mg = _content.World.GetMediumAttachedGears(m.EquippedMediumId);
                        string mgStr = mg.Count == 0
                            ? "None"
                            : string.Join(", ", mg.Select(e =>
                            {
                                string gn = _content.Catalog is { } gc && e.GearItemId < gc.ItemNames.Count && gc.ItemNames[e.GearItemId].Length > 0 ? gc.ItemNames[e.GearItemId] : $"Gear #{e.GearItemId}";
                                string pn = _content.Catalog?.FormatPersonalSkillName(e.PersonalSkillId) ?? $"PS #{e.PersonalSkillId}";
                                return $"{gn} ({pn})";
                            }));
                        lines.Add($"         Medium Gear ({mg.Count}/{Wild3World.MaxGearSlotsPerMedium}): {mgStr}  ([G] Attach  [U] Remove)");
                    }
                    var psMenuLbls = _content.Executable?.PersonalSkillMenuLabels;
                    string psAutoTag = psMenuLbls is { Count: > 3 } && psMenuLbls[3].Length > 0 ? psMenuLbls[3] : "Auto";
                    string psPtsTag = psMenuLbls is { Count: > 0 } && psMenuLbls[0].Length > 0 ? psMenuLbls[0] : "PS points";
                    string psAutoHelp = RetailMenuHelp(15 + (int)_content.World.PersonalSkillAutoCategory, "Activate all personal skills evenly.");
                    lines.Add($"         {psPtsTag} {psAutoTag}: [{RetailPersonalSkillAutoLabel(_content.World.PersonalSkillAutoCategory)}] - {psAutoHelp} ([A] Cycle  [L1] Auto-Allocate)");
                }
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[U/D] Drifter  [O] Upgrade  [1-5] SHT/HIT/BLT/WGT/CRT  [R/R2] Refund  [M] Mediums  [P] Manual PS  [K] Reset PS  [L1] Auto PS");
        }
        else if (_campPage == 3 && _campBestiaryOpen) // INTERACTIVE 440-ENTRY MONSTER BESTIARY BROWSER (BTL/BTLMON.BIN)
        {
            List<int> found = GetDefeatedBestiaryMonsters();
            lines.Add($"=== MONSTER BESTIARY ({found.Count}/{Wild3MonsterArchive.EntryCount} RECORDED) ===");
            if (found.Count == 0)
            {
                lines.Add("  (No monsters defeated yet)");
            }
            else
            {
                _campBestiaryCursor = Math.Clamp(_campBestiaryCursor, 0, found.Count - 1);
                int start = Math.Clamp(_campBestiaryCursor - 3, 0, Math.Max(0, found.Count - 7));
                int end = Math.Min(found.Count, start + 7);
                for (int r = start; r < end; r++)
                {
                    int mid = found[r];
                    string mark = r == _campBestiaryCursor ? ">>" : "  ";
                    string nm = _content.Catalog is { } cM && mid < cM.MonsterNames.Count && cM.MonsterNames[mid].Length > 0 ? cM.MonsterNames[mid] : $"Monster #{mid}";
                    string claimedTag = _content.World.IsBountyClaimed(mid % 64) ? "[CLAIMED]" : "[BOUNTY]";
                    string lvHp = _content.LoadMonsterStats(mid) is { } rowSt ? $"Lv{rowSt.Level,-3} HP:{rowSt.MaxHp,-5}" : "";
                    lines.Add($"{mark} #{mid:D3} {nm,-22} {lvHp} {claimedTag}");
                }
                int selId = found[_campBestiaryCursor];
                if (_content.LoadMonsterStats(selId) is { } st)
                {
                    string affSum = st.Affinities.FormatRetailSummary(_content.Executable?.AnalyzeAndMediumLabels);
                    string d1 = st.DropItemId >= 0 && _content.Catalog is { } c1 && st.DropItemId < c1.ItemNames.Count && c1.ItemNames[st.DropItemId].Length > 0 ? c1.ItemNames[st.DropItemId] : "-";
                    string d2 = st.RareDropItemId >= 0 && _content.Catalog is { } c2 && st.RareDropItemId < c2.ItemNames.Count && c2.ItemNames[st.RareDropItemId].Length > 0 ? $" / Rare:{c2.ItemNames[st.RareDropItemId]}" : "";
                    string s1 = st.StealItemId >= 0 && _content.Catalog is { } c3 && st.StealItemId < c3.ItemNames.Count && c3.ItemNames[st.StealItemId].Length > 0 ? c3.ItemNames[st.StealItemId] : "-";
                    string s2 = st.StealItem2Id >= 0 && _content.Catalog is { } c4 && st.StealItem2Id < c4.ItemNames.Count && c4.ItemNames[st.StealItem2Id].Length > 0 ? $" / {c4.ItemNames[st.StealItem2Id]}" : "";
                    lines.Add("------------------------------------------------------------------------");
                    var cs = _content.Executable?.CoreStatLabels;
                    string Cs(int idx, string fb) => cs is not null && idx < cs.Count && cs[idx].Length > 0 ? cs[idx] : fb;
                    lines.Add($"  EXP:{st.Exp}  Gella:{st.Gella}G  {Cs(0, "ATT")}:{st.Atp} {Cs(1, "DEF")}:{st.Dfp} {Cs(2, "MAG")}:{st.Mag} {Cs(3, "MGR")}:{st.Mgr} {Cs(4, "RFX")}:{st.Rfx} {Cs(5, "AIM")}:{st.Aim} {Cs(6, "EVA")}:{st.Eva}");
                    lines.Add($"  Affinities: {(affSum.Length > 0 ? affSum : "None")}");
                    lines.Add($"  Drop: {d1}{d2}   |   Steal: {s1}{s2}");
                }
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[U/D] Browse Monster  [O] Claim Bounty  [X] Back");
        }
        else if (_campPage == 3) // SECRET GARDEN & SIDE-QUESTS
        {
            static string Meter(int cur, int max, int width = 8)
            {
                int filled = max > 0 ? Math.Clamp((int)MathF.Round((float)cur / max * width), 0, width) : 0;
                return "[" + new string('*', filled) + new string('-', width - filled) + "]";
            }
            int towers = _content.World.ClearedTelepathTowerCount;
            int puzzles = _content.World.SolvedPuzzleCount;
            int bounties = _content.World.ClaimedBountyCount;
            int tuneCost = _content.World.NextActiveTransportUpgradeCost();
            string tuneTag = _content.World.ActiveTransport == Wild3Transport.Foot ? "" : (tuneCost > 0 ? $" [Tune:{tuneCost}G]" : " [MAX]");
            lines.Add($"Filgaia {Meter((int)_content.World.CompletionPercent, 100, 10)} {_content.World.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%   Ride: {_content.World.ActiveTransportUpgradeSummary()}{tuneTag} (x{_content.World.TransportSpeedMultiplier.ToString("0.0", CultureInfo.InvariantCulture)})   EX Keys:{_content.World.TotalExFileKeys}");
            lines.Add($"Bestiary {Meter(_content.World.DefeatedMonsterCount, 440)} {_content.World.DefeatedMonsterCount}/440   Chests {Meter(_content.World.OpenedChestCount, 318)} {_content.World.OpenedChestCount}/318  Radar:{_content.World.DiscoveredLandmarkCount}/8  Doors:{_content.World.OpenedDoorCount}");
            lines.Add($"Abyss    {Meter(_content.World.AbyssFloorsCleared, 100)} F{_content.World.AbyssFloorsCleared}/100  Towers {Meter(towers, 10)} {towers}/10  Bounties:{bounties}  Puzzles:{puzzles}/20");
            lines.Add("");
            // The retail's GARDEN page is a **menu** of its own: "Gardening" with the four
            // options Sow, Breeding, Harvest and Arcana, and a **four by four grid** of the
            // garden's plots below it.  The disc draws the grid with its columns sixty-four
            // pixels apart and four rows (the loop at 0x00226C9C..0x00226DD4), in a window from
            // game x 8 and 240 wide and 152 tall (0x00226DF0..0x002226E00).
            IReadOnlyList<string> gardenLabels = _content.Executable?.NameEntryAndGardenLabels ?? [];
            string GardenLbl(int i, string fallback) =>
                i < gardenLabels.Count && gardenLabels[i].Length > 0 ? gardenLabels[i] : fallback;
            // The disc's own words for the garden's menu are the table's entries eleven to
            // eighteen: Gardening, Sow, Breeding, Harvest, YES, NO, Arcana and Enter Arcana.
            lines.Add($"=== {GardenLbl(11, "Gardening").ToUpperInvariant()} ===");
            lines.Add($"  {GardenLbl(12, "Sow"),-18} [O] Plant a crop in an empty bed");
            lines.Add($"  {GardenLbl(13, "Breeding"),-18} [O] Breed the garden's crops");
            lines.Add($"  {GardenLbl(14, "Harvest"),-18} [O] Harvest the mature beds");
            lines.Add($"  {GardenLbl(17, "Arcana"),-18} [O] {GardenLbl(18, "Enter Arcana")}");
            lines.Add("");
            lines.Add("Secret Garden (the retail's four by four grid of plots):");
            for (int grow = 0; grow < 4; grow++)
            {
                var rowText = new List<string>();
                for (int gcol = 0; gcol < 4; gcol++)
                {
                    int plotIndex = gcol * 4 + grow;
                    if (plotIndex >= Wild3World.RetailGardenPlotCount)
                    {
                        rowText.Add(" . ");
                        continue;
                    }
                    Wild3GardenPlotState plotState = _content.World.GetRetailGardenPlot(plotIndex);
                    string plotCrop = plotState.CropIndex < 0
                        ? "."
                        : (_content.Catalog is { } gcat && plotState.CropIndex < gcat.ItemNames.Count
                            ? gcat.ItemNames[plotState.CropIndex]
                            : "#");
                    int plotStage = _content.World.GetRetailGardenPlotStage(plotIndex, _content.Executable);
                    rowText.Add(plotCrop.Length >= 3 ? plotCrop[..3].PadRight(3) : plotCrop.PadRight(3));
                }
                lines.Add("  " + string.Join(' ', rowText));
            }
            lines.Add("");
            lines.Add($"Secret Garden (Yield: x{_content.World.GardenHarvestYield}/plot):");
            for (int p = 0; p < 4; p++)
            {
                var (itemId, growth) = _content.World.GetGardenPlot(p);
                string crop = itemId >= 0 && _content.Catalog is { } c && itemId < c.ItemNames.Count ? c.ItemNames[itemId] : "(Empty)";
                string gauge = itemId < 0 ? "[---]" : Meter(growth, 3, 3);
                string status = itemId < 0 ? "" : (growth >= 3 ? " READY!" : $" {growth}/3");
                lines.Add($"  Plot {p + 1}: {gauge} {crop}{status}");
            }
            int retailBedsPlanted = 0, retailBedsMature = 0;
            for (int bed = 0; bed < Wild3World.RetailGardenPlotCount; bed++)
            {
                Wild3GardenPlotState stBed = _content.World.GetRetailGardenPlot(bed);
                if (stBed.CropIndex < 0) continue;
                retailBedsPlanted++;
                if (_content.World.GetRetailGardenPlotStage(bed, _content.Executable) >= 3) retailBedsMature++;
            }
            lines.Add($"  8-Bed Secret Garden: {retailBedsPlanted}/8 planted, {retailBedsMature}/8 mature, Harvest Stock:{_content.World.TotalRetailGardenHarvestStock}");
            lines.Add("");
            int bestId = ResolveSelectedBestiaryMonster();
            if (bestId >= 0)
            {
                string mName = _content.Catalog is { } cat && bestId < cat.MonsterNames.Count ? cat.MonsterNames[bestId] : $"Monster #{bestId}";
                if (_content.LoadMonsterStats(bestId) is { } st)
                {
                    string bTag = _content.World.IsBountyClaimed(bestId % 64) ? "[CLAIMED]" : $"[BOUNTY:{Wild3World.CalculateBountyReward(st.Level)}G]";
                    string dropTag = st.DropItemId >= 0 && _content.Catalog is { } cD && st.DropItemId < cD.ItemNames.Count && cD.ItemNames[st.DropItemId].Length > 0 ? $"  Drop:{cD.ItemNames[st.DropItemId]}" : "";
                    string stealTag = st.StealItemId >= 0 && _content.Catalog is { } cS && st.StealItemId < cS.ItemNames.Count && cS.ItemNames[st.StealItemId].Length > 0 ? $"  Steal:{cS.ItemNames[st.StealItemId]}" : "";
                    string affSummary = st.Affinities.FormatRetailSummary(_content.Executable?.AnalyzeAndMediumLabels);
                    string affTag = affSummary.Length > 0 ? affSummary : $"Weak:{st.WeakElement}";
                    lines.Add($"Bestiary [#{bestId:D3}]: {mName}  Lv{st.Level}  HP:{st.MaxHp}  G:{st.Gella}  EXP:{st.Exp}  {bTag}{dropTag}{stealTag}");
                    var cs2 = _content.Executable?.CoreStatLabels;
                string Cs2(int idx, string fb) => cs2 is not null && idx < cs2.Count && cs2[idx].Length > 0 ? cs2[idx] : fb;
                lines.Add($"  {Cs2(0, "ATT")}:{st.Atp} {Cs2(1, "DEF")}:{st.Dfp} {Cs2(2, "MAG")}:{st.Mag} {Cs2(3, "MGR")}:{st.Mgr} {Cs2(4, "RFX")}:{st.Rfx}  |  {affTag}");
                }
                else
                    lines.Add($"Bestiary [#{bestId:D3}]: {mName}");
            }
            else
            {
                lines.Add("Bestiary: Defeat monsters in battle to record entries (0/440).");
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[O] Garden  [G] 8-Bed Garden  [L1] Tend  [R1] Bestiary  [B] Browse  [L2] Bounty  [R2] Seal  [Sq] Ride  [A] Abyss  [P] Puzzle");
        }
        else if (_campPage == 4) // SYSTEM & SAVE (SCUS_972.03 0x002E35E4)
        {
        if (_campSystemSubMode == 1) // CONTROLLER CUSTOMIZE (SCUS_972.03 0x002E3624)
        {
            string ctrlHdr = _content.Executable is { SystemSettingLabels.Count: > 2 }
                ? $"{_content.Executable.SystemSettingLabels[0]} — {_content.Executable.SystemSettingLabels[2]}"
                : "Controller — Customize";
            lines.Add($"=== {ctrlHdr.ToUpperInvariant()} ===");
            for (int r = 0; r < Wild3World.ControllerActionCount; r++)
            {
                string mark = r == _campSystemSubCursor ? ">>" : "  ";
                string actLbl = RetailCtrlCustomizeLabel(r, ((Wild3ControllerAction)r).ToString());
                string btnLbl = _content.World.GetConfiguredControllerButtonName((Wild3ControllerAction)r);
                lines.Add($"{mark} {actLbl,-22} [{btnLbl}]");
            }
            lines.Add("------------------------------------------------------------------------");
            for (int r = Wild3World.ControllerActionCount; r < Wild3Executable.ControllerCustomizeLabelCount; r++)
            {
                string mark = r == _campSystemSubCursor ? ">>" : "  ";
                lines.Add($"{mark} {RetailCtrlCustomizeLabel(r, r == 12 ? "Save and Quit" : "Quit w/o Saving")}");
            }
            lines.Add("[U/D] Select  [L/R or O] Swap Button / Confirm  [X] Quit w/o Saving");
        }
        else if (_campSystemSubMode == 2) // ADJUST SCREEN (SCUS_972.03 0x002E3664)
        {
            string adjHdr = RetailAdjustScreenLabel(0, "Adjust Screen");
            lines.Add($"=== {adjHdr.ToUpperInvariant()} ===");
            lines.Add($"Current Offset: X={_content.World.ScreenOffsetX:+0;-0;0}px, Y={_content.World.ScreenOffsetY:+0;-0;0}px   (Range: -{Wild3World.MaxScreenOffset}..+{Wild3World.MaxScreenOffset})");
            lines.Add("");
            for (int r = 0; r < Wild3Executable.AdjustScreenLabelCount; r++)
            {
                string mark = r == _campSystemSubCursor ? ">>" : "  ";
                string lbl = RetailAdjustScreenLabel(r, r == 0 ? "Adjust Screen" : "Save and Quit");
                string suffix = r == 0 ? $"  (X={_content.World.ScreenOffsetX:+0;-0;0}, Y={_content.World.ScreenOffsetY:+0;-0;0})" : "";
                lines.Add($"{mark} {lbl}{suffix}");
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[L/R] Adjust X  [U/D] Row / Adjust Y (on row 0)  [O] Confirm  [X] Quit w/o Saving");
        }
        else if (_campSystemSubMode == 3) // INTERACTIVE RETAIL SYSTEM WINDOW (SCUS_972.03 0x002E36BC / MenuHelps[43..51])
        {
            var sysLbls = _content.Executable?.SystemSettingLabels;
            string SysT(int tripleIdx, int off, string fb) =>
                sysLbls is not null && tripleIdx * 3 + off < sysLbls.Count && sysLbls[tripleIdx * 3 + off].Length > 0
                    ? sysLbls[tripleIdx * 3 + off] : fb;
            string loadLbl = _content.Executable is { MemoryCardLabels.Count: > 1 } && _content.Executable.MemoryCardLabels[1].Length > 0
                ? _content.Executable.MemoryCardLabels[1] : "Load";
            Wild3World w = _content.World;
            string[] rowTexts =
            [
                $"{loadLbl,-18} Slot {_campSaveSlot / RetailContent.SaveFilesPerCard + 1}-{_campSaveSlot % RetailContent.SaveFilesPerCard + 1:D2}  ([O] Load / [L/R] Slot)",
                $"{SysT(0, 0, "Controller"),-18} {(w.ControllerCustomize ? $"  {SysT(0, 1, "Normal"),-10} [{SysT(0, 2, "Customize")}]" : $"[{SysT(0, 1, "Normal")}]   {SysT(0, 2, "Customize")}")}   ([O] Edit)",
                $"{SysT(1, 0, "Sound"),-18} {(w.SoundMono ? $"  {SysT(1, 1, "Stereo"),-10} [{SysT(1, 2, "Mono")}]" : $"[{SysT(1, 1, "Stereo")}]   {SysT(1, 2, "Mono")}")}",
                $"{SysT(2, 0, "Compass"),-18} {(w.CompassOff ? $"  {SysT(2, 1, "ON"),-10} [{SysT(2, 2, "OFF")}]" : $"[{SysT(2, 1, "ON")}]   {SysT(2, 2, "OFF")}")}",
                $"{SysT(3, 0, "Battle Speed"),-18} {(w.BattleSpeed >= 3 ? $"  {SysT(3, 1, "Normal"),-10} [{SysT(3, 2, "Turbo")}]" : $"[{SysT(3, 1, "Normal")}]   {SysT(3, 2, "Turbo")}")}",
                $"{SysT(4, 0, "Battle Command"),-18} {(w.BattleCommandFixed ? $"  {SysT(4, 1, "Neutral"),-10} [{SysT(4, 2, "Fixed")}]" : $"[{SysT(4, 1, "Neutral")}]   {SysT(4, 2, "Fixed")}")}",
                $"{SysT(5, 0, "Cursor"),-18} {(w.CursorMemory ? $"  {SysT(5, 1, "Return"),-10} [{SysT(5, 2, "Memory")}]" : $"[{SysT(5, 1, "Return")}]   {SysT(5, 2, "Memory")}")}",
                $"{SysT(6, 0, "Screen"),-18} {(w.ScreenCustomize ? $"  {SysT(6, 1, "Normal"),-10} [{SysT(6, 2, "Customize")}]" : $"[{SysT(6, 1, "Normal")}]   {SysT(6, 2, "Customize")}")}   ([O] Adjust)",
                $"{SysT(7, 0, "Screen Saver"),-18} {(w.ScreenSaverOff ? $"  {SysT(7, 1, "ON"),-10} [{SysT(7, 2, "OFF")}]" : $"[{SysT(7, 1, "ON")}]   {SysT(7, 2, "OFF")}")}",
                $"{"Auto Battle",-18} {(w.AutoBattleEnabled ? "ON" : "OFF")} ({Wild3World.AutoBattleModeName(w.AutoBattleMode)})",
            ];
            // The System window carries the disc's own nine settings and the value each is
            // set to, in the retail's own places.
            if (_campSystemWindow is { } sysWindow)
            {
                var sysNames = new List<string>();
                var sysValues = new List<string>();
                for (int t = 0; t < 9; t++)
                {
                    sysNames.Add(SysT(t, 0, t switch
                    {
                        0 => "Controller",
                        1 => "Sound",
                        2 => "Compass",
                        3 => "Battle Speed",
                        4 => "Battle Command",
                        5 => "Cursor",
                        6 => "Screen",
                        7 => "Screen Saver",
                        _ => "Load",
                    }));
                    sysValues.Add(t switch
                    {
                        0 => w.ControllerCustomize ? SysT(0, 2, "Customize") : SysT(0, 1, "Normal"),
                        1 => w.SoundMono ? SysT(1, 2, "Mono") : SysT(1, 1, "Stereo"),
                        2 => w.CompassOff ? SysT(2, 2, "OFF") : SysT(2, 1, "ON"),
                        3 => w.BattleSpeed >= 3 ? SysT(3, 2, "Turbo") : SysT(3, 1, "Normal"),
                        4 => w.BattleCommandFixed ? SysT(4, 2, "Fixed") : SysT(4, 1, "Neutral"),
                        5 => w.CursorMemory ? SysT(5, 2, "Memory") : SysT(5, 1, "Return"),
                        6 => w.ScreenCustomize ? SysT(6, 2, "Customize") : SysT(6, 1, "Normal"),
                        7 => w.ScreenSaverOff ? SysT(7, 2, "OFF") : SysT(7, 1, "ON"),
                        _ => SysT(8, 0, "Load"),
                    });
                }
                sysWindow.SetSettings(sysNames, sysValues);
            }
            lines.Add("=== SYSTEM WINDOW ===");
            for (int r = 0; r < rowTexts.Length; r++)
                lines.Add($"{(r == _campSystemMenuCursor ? ">>" : "  ")} {rowTexts[r]}");
            lines.Add("------------------------------------------------------------------------");
            string sysHelp = _campSystemMenuCursor <= 8
                ? RetailMenuHelp(43 + _campSystemMenuCursor, "Change system setting.")
                : RetailMenuHelp(13, "Configure Auto Battle settings.");
            lines.Add($"  {sysHelp}");
            lines.Add("[U/D] Select  [L/R] Toggle  [O] Confirm / Edit  [X] Back");
        }
        else // SYSTEM & MEMORY CARD SAVES
        {
            int spd = Math.Clamp(_content.World.BattleSpeed, 1, 3);
            string spdBar = "[" + new string('*', spd) + new string('-', 3 - spd) + "]";
            lines.Add($"Battle Speed: {spdBar} ({spd}/3)   Auto-Reload: [{(_content.World.AutoReload ? "ON" : "OFF")}]   Audio: [{(_content.AudioMuted ? "MUTED" : "ON")}]");
            lines.Add($"[1] Sound: {(_content.World.SoundMono ? "Mono" : "Stereo")}   [2] Compass: {(_content.World.CompassOff ? "OFF" : "ON")}   [3] Cmd: {(_content.World.BattleCommandFixed ? "Fixed" : "Neutral")}   [4] Cursor: {(_content.World.CursorMemory ? "Memory" : "Return")}   [5] Saver: {(_content.World.ScreenSaverOff ? "OFF" : "ON")}   [6] Load");
            int leadSlot = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
            string leadName = leadSlot < _content.World.Party.Count ? _content.World.Party[leadSlot].Name : "Leader";
            string autoTag = _content.World.AutoBattleEnabled ? "ON" : "OFF";
            lines.Add($"[7] Auto Battle: {autoTag} ({Wild3World.AutoBattleModeName(_content.World.AutoBattleMode)})   [8] {leadName} Tactic: {Wild3World.AutoBattleTacticName(_content.World.GetAutoBattleTactic(leadSlot))}");
            string ctrlTag = _content.World.ControllerCustomize ? "Customize" : "Normal";
            string scrTag = _content.World.ScreenCustomize ? $"Customize ({_content.World.ScreenOffsetX:+0;-0;0},{_content.World.ScreenOffsetY:+0;-0;0})" : "Normal";
            lines.Add($"[9] Controller: {ctrlTag} ([C] Edit)   [0] Screen: {scrTag} ([S] Adjust)");
            lines.Add($"EX File Keys: {_content.World.TotalExFileKeys}   Unlocked ({_content.World.UnlockedExCount}/8): {_content.World.FormatUnlockedExExtras(_content.Executable)}{(_content.World.StoryBeat == Wild3StoryBeat.GameCleared ? "   [NG+ READY]" : "")}");
            string svLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[3] : "Number of saves: ";
            string ctLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[4] : "Number of continues: ";
            string goLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[5] : "Number of game overs: ";
            lines.Add($"{svLbl}{_content.World.SaveCount}   {ctLbl}{_content.World.ContinueCount}   {goLbl}{_content.World.GameOverCount}");
            lines.Add($"Career: {_content.World.FormatCareerSummary()}");
            lines.Add("");
            lines.Add($"MEMORY CARD (PS2) - SLOT {_campSaveSlot / RetailContent.SaveFilesPerCard + 1}:");
            int firstShown = Math.Clamp(_campSaveSlot - 2, 0, RetailContent.SaveSlotCount - 5);
            for (int slot = firstShown; slot < firstShown + 5; slot++)
            {
                string mark = slot == _campSaveSlot ? ">>" : "  ";
                if (_content.ReadSaveSlotSummary(slot) is { } sum)
                {
                    string chTag = sum.Chapter == 0 ? "Prol" : $"Ch.{sum.Chapter}";
                    lines.Add($"{mark} {slot / RetailContent.SaveFilesPerCard + 1}-{slot % RetailContent.SaveFilesPerCard + 1:D2}: {sum.LeaderName,-8} Lv{sum.LeaderLevel,-2} {chTag} ({sum.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%) EX:{sum.ExFileKeys} {(sum.GameCleared ? "[CLEAR*] " : "")}{sum.Gella}G {TimeSpan.FromSeconds(sum.PlayTimeSeconds).ToString(@"hh\:mm\:ss")}");
                }
                else
                {
                    lines.Add($"{mark} {slot / RetailContent.SaveFilesPerCard + 1}-{slot % RetailContent.SaveFilesPerCard + 1:D2}: (Empty)");
                }
            }
            lines.Add("");
            if (_content.World.StoryBeat == Wild3StoryBeat.GameCleared)
                lines.Add(RetailMenuHelp(56, "New Game EX: Start a New Game with current level and Gella."));
            string l2Tag = _content.World.StoryBeat == Wild3StoryBeat.GameCleared ? "[L2] New Game EX" : "[L2] EX Unlock";
            lines.Add($"[O] Save  [Y] System  [L1] AutoReload  [R1] Speed  {l2Tag}  [R2] Theater  [Sq] Shop  [Sel] Title");
        }
        }
        else if (_campPage == 5) // WORLD MAP (the retail camp menu's fifth tab)
        {
            // The longplay (WA3 part 2, t=3729 s) shows the camp's world map page: the map
            // itself on the left, and on the right the list of places, with the selected one
            // highlighted at the top.
            lines.Add("=== WORLD MAP ===");
            lines.Add("");
            string[] regions170 =
            [
                "Midland Station", "Westwood", "East Highlands", "Dune Canyon",
                "Southfarm", "Sunset Peak",
            ];
            int sel170 = Math.Clamp(_campWorldMapCursor, 0, regions170.Length - 1);
            for (int r170 = 0; r170 < regions170.Length; r170++)
            {
                string mark = r170 == sel170 ? ">>" : "  ";
                lines.Add($"{mark} {regions170[r170]}");
            }
            lines.Add("");
            lines.Add($"Discovered: {_content.World.DiscoveredLandmarkCount}/{FilgaiaLandmarks.Length}   Map: {_content.World.WorldMapExplorationPercent}%   Filgaia: {_content.World.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%");
            lines.Add("----------------------------------------------------------------");
            lines.Add("[U/D] Select  [O] Teleport  [X] Back");
        }
        if (_campStatus.Length > 0) lines.Add(_campStatus);
        _campLabel.Text = string.Join("\n", lines);
        // The camp Item page's list lives in the retail's icon grid, so the text body steps
        // aside for it (the rest of the camp page still reads as text).
        bool itemGridShown = _campItemGrid is not null && _campItemGrid.Visible;
        _campLabel.Visible = !itemGridShown;
        RefreshEcnHud();
    }

    private void ApplyStageFog(bool enabled, int r, int g, int b, int distanceDivisor)
    {
        bool active = enabled && distanceDivisor > 0;
        Color fogColor = new(Math.Clamp(r / 255f, 0f, 1f), Math.Clamp(g / 255f, 0f, 1f), Math.Clamp(b / 255f, 0f, 1f));
        StageFogEnabled = active;
        StageFogColor = active ? fogColor : Colors.Black;
        StageFogDivisor = active ? distanceDivisor : 0;
        if (_field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky")?.Environment is not { } env) return;
        env.FogEnabled = active;
        if (!active) return;
        env.FogMode = Godot.Environment.FogModeEnum.Exponential;
        env.FogLightColor = fogColor;
        env.FogLightEnergy = 1.0f;
        env.FogDensity = Math.Clamp(0.0072f / Math.Max(1, distanceDivisor), 0.00008f, 0.00035f);
        env.FogSkyAffect = 0.25f;
    }

    private string RunStageEvent(Wild3EventVm vm, Wild3EventImage stage, string stageName)
    {
        _eventVm = vm;
        _eventImage = stage;
        vm.ConfigureStageEnvironment(CurrentStageEnvironment);
        StandRoomObjects();
        InitLiveMillenniumPuzzleChamber();
        if (stage.EventEntries.Count == 0) return "The stage holds no event scripts.";
        RunEvent(0);
        string warp = vm.PendingWarp is { } w ? $" Requested warp to stage {w.StageModule} slice {w.MapSlice}." : "";
        return $"Entry 0 ran to status {EventStatus} (messages: {_eventHost?.ShownMessages.Count ?? 0}, sounds: {_eventHost?.PlayedSounds.Count ?? 0}).{warp}";
    }

    private void HandleStageHook(ushort hookId)
    {
        DispatchedStageHooks++;
        // Retail 0x0E hooks drive stage-local effects (camera reset, fade clear, SFX cue); keep generic and state-driven.
        if (hookId == 0 && _fadeRect is not null)
            _fadeRect.Color = new Color(0f, 0f, 0f, 0f);
    }

    /// <summary>Retail 32-slot pending event queue capacity (<c>SCUS_972.03 0x001774E4</c>: <c>slti at, v1, 32</c>).</summary>
    public const int MaxPendingEventQueue = 32;
    private readonly Queue<(int EventIndex, int TriggerAction, int TriggerFlag)> _pendingEventQueue = new();
    private bool _drainingPendingEvents;

    /// <summary>True while a stage event script is actively executing or waiting (<c>SCUS_972.03 0x00663F90 != 0</c>).</summary>
    public bool IsEventRunning => _eventMachine is { Status: not ScriptStatus.Finished };

    /// <summary>Number of queued events waiting behind the active event (<c>SCUS_972.03 -29120(gp)</c>, <c>0..32</c>).</summary>
    public int PendingEventQueueCount => _pendingEventQueue.Count;

    /// <summary>Most recent stage event index started via <see cref="RunEvent"/>, or <c>-1</c>.</summary>
    public int LastExecutedEventIndex { get; private set; } = -1;

    /// <summary>
    /// Retail event launcher/queuer (<c>SCUS_972.03 0x001774A0..0x00177530</c>): starts <paramref name="eventIndex"/>
    /// immediately when idle, or enqueues it onto the 32-slot FIFO pending queue when an event is currently running
    /// (rejecting <paramref name="triggerFlag"/> == <c>-2</c> per <c>0x001774D4..0x001774D8</c> and overflow past 32 entries).
    /// </summary>
    public bool QueueOrRunEvent(int eventIndex, int triggerAction = -1, int triggerFlag = -1)
    {
        if (_eventVm is null || _eventImage is not { } stage) return false;
        if (eventIndex < 0 || eventIndex >= stage.EventEntries.Count) return false;
        if (_eventMachine is { Status: not ScriptStatus.Finished })
        {
            if (triggerFlag == -2 || _pendingEventQueue.Count >= MaxPendingEventQueue) return false;
            _pendingEventQueue.Enqueue((eventIndex, triggerAction, triggerFlag));
            return true;
        }
        RunEvent(eventIndex, triggerAction, triggerFlag);
        return true;
    }

    /// <summary>Starts event script <paramref name="eventIndex"/> on the current stage's live event VM.</summary>
    public void RunEvent(int eventIndex, int triggerAction = -1, int triggerFlag = -1)
    {
        if (_eventVm is not { } vm || _eventImage is not { } stage) return;
        LastExecutedEventIndex = eventIndex;
        CancelEncounterWarningOnInterrupt();
        _eventHost = new Wild3Host(
            _content.World,
            _field,
            _audio,
            GetNodeOrNull<SceneManager>("/root/SceneManager"),
            ["0"],
            [],
            _content.Catalog,
            _content.LoadMonsterStats,
            id => _content.LoadBgmTrack(id),
            formation => _content.Executable?.FormationMonsters(formation) ?? [],
            _content.Executable,
            _content.LoadMonsterForms,
            id => _content.ResolveRetailSfxClip(id, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank),
            () => _content.EffectiveBgmVolumeLinear,
            () => _content.EffectiveSfxVolumeLinear,
            () => DrawEncounterFormation(Wild3EncounterInitiative.Normal));
        WireCutsceneHostEvents(_eventHost);
        _eventHost.ActorMoveRequested += (actorId, move) =>
        {
            if (ScriptCutsceneActive) return;
            if (actorId == 0 && _field.Actors.TryGetValue("0", out Node3D? a0))
            {
                float gx = _hasStaticRoomBounds ? Math.Clamp(move.X, _roomMinX + 16f, _roomMaxX - 16f) : move.X;
                float gz = _hasStaticRoomBounds ? Math.Clamp(move.Z, _roomMinZ + 16f, _roomMaxZ - 16f) : move.Z;
                if (new Vector3(gx, a0.Position.Y, gz).DistanceTo(a0.Position) <= 120f)
                    _cutsceneMoveGoal = new Vector3(gx, a0.Position.Y, gz);
            }
        };
        _eventHost.ActorFaceRequested += (actorId, direction) =>
        {
            if (ScriptCutsceneActive) return;
            if (actorId == 0 && _field.Actors.TryGetValue("0", out Node3D? a0))
                _cutsceneTargetYaw = direction * Mathf.Pi / 180f;
        };
        _eventHost.CameraRequested += camera =>
        {
            if (ScriptCutsceneActive || _field is null) return;
            if (camera.FollowActor >= 0) _field.FollowCamera("0");
            else _field.SetCameraPoint(CameraPart.Eye, false, new Vector3(camera.X, camera.Height, camera.Z));
        };
        _eventMachine = vm.Create(_eventHost, 512, 4096);
        _waitSeconds = 0f;
        _shownMessageCount = 0;
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        vm.Start(_eventMachine, stage, eventIndex, StageName, triggerFlag);
        if (triggerAction >= 0 && _eventMachine.Variables.Count > Wild3EventVm.TriggerToolRegister)
            _eventMachine.Variables[Wild3EventVm.TriggerToolRegister] = triggerAction;
        StepLiveEvent();
    }

    /// <summary>Advances the live event VM past a waiting dialogue prompt or timed wait.</summary>
    public void AdvanceEvent()
    {
        if (_eventVm is not { } vm || _eventMachine is not { } machine) return;
        // the button turns a message's page (0x12) before it lets the script go on: the longplay's book turns from
        // "Just like birds of passage," to "It is a trackless path they wander." in the same window
        if (_dialoguePanel is { Visible: true } && _dialoguePageIndex + 1 < _dialoguePages.Length)
        {
            _dialoguePageIndex++;
            ShowCurrentDialoguePage();
            return;
        }
        if (machine.Status != ScriptStatus.Waiting)
        {
            // a message the finished event left up closes on the button
            if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
            return;
        }
        _waitSeconds = 0f;
        // Flush any in-progress script screen fade (WaitMode == -1) so stepping past a fade never leaves a half-alpha veil.
        if (_fadeActive)
        {
            _fadeActive = false;
            _fadeElapsed = _fadeDuration;
            if (_fadeRect is not null) _fadeRect.Color = _fadeToColor;
        }
        vm.ClearWait();
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        StepLiveEvent();
        if (!_suppressEventWarp && vm.PendingWarp is not null) ApplyPendingWarp();
    }

    public override void _Process(double delta)
    {
        StepScreenSaver((float)delta);
        TickMusicBoxPlayback((float)delta);
        if (!ScriptCutsceneActive && _stageFadeAlpha > 0f && _fadeRect is not null)
        {
            _stageFadeAlpha = Math.Max(0f, _stageFadeAlpha - (float)delta * 3.5f);
            _fadeRect.Color = new Color(0f, 0f, 0f, _stageFadeAlpha);
        }
        if (_content.World.ActiveTransport != Wild3Transport.Foot
            && _field.Actors.TryGetValue("0", out Node3D? rideActor)
            && rideActor.GetNodeOrNull<Node3D>("FieldTransportMount3D") is { } activeMount)
        {
            _transportAnimTime += (float)delta;
            Wild3Transport tMode = _content.World.ActiveTransport;
            if (tMode == Wild3Transport.Lombardia)
            {
                float bob = MathF.Sin(_transportAnimTime * 2.8f) * 2.8f;
                activeMount.Position = new Vector3(0f, 14f + bob, 0f);
                if (rideActor.GetNodeOrNull<Node3D>("DrifterAvatar") is { } rider)
                    rider.Position = new Vector3(0f, 32f + bob, 0f);
                float flap = MathF.Sin(_transportAnimTime * 4.6f) * 14f;
                if (activeMount.GetNodeOrNull<MeshInstance3D>("WingLeft") is { } wl)
                    wl.RotationDegrees = new Vector3(0f, 16f, -10f + flap);
                if (activeMount.GetNodeOrNull<MeshInstance3D>("WingRight") is { } wr)
                    wr.RotationDegrees = new Vector3(0f, -16f, 10f - flap);
                if (activeMount.GetNodeOrNull<MeshInstance3D>("RetailLombardiaMesh") is { } lMi)
                {
                    ArrayMesh[] lf = _content.LoadMonsterIdleFrames(6);
                    if (lf.Length > 1)
                    {
                        int lfi = (int)(_transportAnimTime * 8f) % lf.Length;
                        if (!ReferenceEquals(lMi.Mesh, lf[lfi])) lMi.Mesh = lf[lfi];
                    }
                }
            }
            else if (tMode == Wild3Transport.Sandcraft)
            {
                float hover = MathF.Sin(_transportAnimTime * 5.2f) * 1.1f;
                activeMount.Position = new Vector3(0f, 4f + hover, 0f);
                if (rideActor.GetNodeOrNull<Node3D>("DrifterAvatar") is { } rider)
                    rider.Position = new Vector3(0f, 14f + hover, 0f);
                if (activeMount.GetNodeOrNull<MeshInstance3D>("RetailSandcraftMesh") is { } sMi)
                {
                    ArrayMesh[] sf = _content.LoadMonsterIdleFrames(5);
                    if (sf.Length > 1)
                    {
                        int sfi = (int)(_transportAnimTime * 8f) % sf.Length;
                        if (!ReferenceEquals(sMi.Mesh, sf[sfi])) sMi.Mesh = sf[sfi];
                    }
                }
            }
            else if (tMode == Wild3Transport.Horse)
            {
                float sway = MathF.Sin(_transportAnimTime * 3.6f) * 0.45f;
                activeMount.Position = new Vector3(0f, sway, 0f);
                if (activeMount.GetNodeOrNull<MeshInstance3D>("RiggedMountMesh") is { } hMi)
                {
                    ArrayMesh[] hf = _content.LoadStgObjFrames(7);
                    if (hf.Length > 1)
                    {
                        int hfi = (int)(_transportAnimTime * 8f) % hf.Length;
                        if (!ReferenceEquals(hMi.Mesh, hf[hfi])) hMi.Mesh = hf[hfi];
                    }
                }
            }
        }
        UpdateCompassHud();
        UpdateChoiceMark();
        // the clock runs while the player has the field (and through its battles): the longplay's reads 0:00 as room 7's
        // field opens after the whole opening (577 s), and the hideout's 42 s of talk at 12:04 to 12:46 add only 7
        if (!ScriptCutsceneActive && _dialoguePanel is not { Visible: true })
        {
            // SCUS_972.03 0x00116418..0x00116484: 30-min (108,000f) Luck reroll (mode 1) + 60s (3,600f) Secret Garden tick.
            _content.World.AdvancePlayTime(delta);
            // SCUS_972.03 0x00116488..0x00116578 & 0x00145A64..0x00145ACC:
            // Flag[2022] countdown (V[101]) ticks at 60Hz both on the field (pausing in Camp/Shop/FieldEvent)
            // and in battle (pausing only when SystemWindowOpen 0x1000 or Battle Outcome != Ongoing).
            // Expiry outside battle fires Common Event 2021; expiry inside battle immediately aborts battle -> Game Over (0x08000000).
            bool countdownActive = Wild3World.NoSaveEventFlag < _content.World.ValueCount
                && _content.World[Wild3World.NoSaveEventFlag] != 0;
            bool countdownCanTick = countdownActive && (BattleOverlayOpen
                ? (_activeBattleOverlay is { SystemWindowOpen: false, Battle.Outcome: Wild3BattleOutcome.Ongoing })
                : (!CampMenuOpen && !ShopOpen && !FieldEventRunning));
            if (countdownCanTick)
            {
                _countdownFrameAccum += (float)delta * 60f;
                int cdFrames = (int)_countdownFrameAccum;
                if (cdFrames > 0)
                {
                    _countdownFrameAccum -= cdFrames;
                    if (_content.World.TickRetailCountdownTimer(cdFrames))
                    {
                        if (BattleOverlayOpen)
                        {
                            LastBattleAbortedByCountdownTimeout = true;
                            _content.World.ClearRetailCountdownOnGameOver();
                            WriteScriptRegister(Wild3World.BattleTurnsRegister, 0);
                            _content.PendingContinueAfterGameOver = true;
                            Action? abort = _abortActiveBattleOverlay;
                            _abortActiveBattleOverlay = null;
                            abort?.Invoke();
                            ReturnToTitle();
                        }
                        else
                        {
                            _content.World.TriggerRetailCommonEvent(Wild3World.RetailCountdownTimeoutEventId, StageSlice);
                        }
                    }
                }
            }
            else
            {
                _countdownFrameAccum = 0f;
            }
        }
        if (EndingMovie is { } endMovie)
        {
            if (endMovie.Finished)
            {
                ReleaseMovieAudio(endMovie);
                if (endMovie.GetParent() is ColorRect bg) bg.QueueFree();
                else endMovie.QueueFree();
                EndingMovie = null;
                ReturnToTitle();
            }
            return;
        }
        if (BattleOverlayOpen) return;
        if (_field.Actors.TryGetValue("0", out Node3D? playerNode))
        {
            bool canWalk = !ScriptCutsceneActive
                && !PrologueSelectOpen
                && (_dialoguePanel is null || !_dialoguePanel.Visible)
                && (_campPanel is null || !_campPanel.Visible)
                && (_shopPanel is null || !_shopPanel.Visible)
                && (_worldMapPanel is null || !_worldMapPanel.Visible)
                && _choiceAnswers == 0;
            bool movedThisFrame = false;
            if (canWalk)
            {
                if (InOverworld) TurnOverworldCamera(delta);
                else TurnFieldCamera(delta);
            }
            if (canWalk && (StageField is { HasExtent: true } || _hasStaticRoomBounds || _isDynamicVehicleStage || InOverworld))
            {
                float mx = (Input.IsActionPressed("ps_right") ? 1f : 0f) - (Input.IsActionPressed("ps_left") ? 1f : 0f);
                float mz = (Input.IsActionPressed("ps_down") ? 1f : 0f) - (Input.IsActionPressed("ps_up") ? 1f : 0f);
                // SCUS_972.03 0x001338F0: Field Dash uses Wild3ControllerAction.Cancel (default ps_cross, plus keyboard Shift).
                string dashAction = _content.World.GetEffectiveInputAction(Wild3ControllerAction.Cancel);
                bool dashPressed = Input.IsActionPressed(dashAction) || Input.IsKeyPressed(Key.Shift);
                string fixAction = _content.World.GetEffectiveInputAction(Wild3ControllerAction.FixCharacter);
                bool fixFacing = Input.IsActionPressed(fixAction);
                Vector3 worldDir = Vector3.Zero;
                if (mx != 0f || mz != 0f)
                {
                    if (_field.Camera is { } moveCam)
                    {
                        Vector3 camRight = moveCam.GlobalBasis.X; camRight.Y = 0f;
                        Vector3 camBack = moveCam.GlobalBasis.Z; camBack.Y = 0f;
                        if (camRight.LengthSquared() > 0.0001f) camRight = camRight.Normalized();
                        if (camBack.LengthSquared() > 0.0001f) camBack = camBack.Normalized();
                        worldDir = (camRight * mx + camBack * mz).Normalized();
                    }
                    else
                    {
                        worldDir = new Vector3(mx, 0f, mz).Normalized();
                    }
                }
                movedThisFrame = StepFieldMovementForTick(worldDir, dashPressed, fixFacing, (float)delta);
            }
            else
            {
                ResetFieldDashState();
                CancelLedgeBrace();
            }
            if (!ScriptCutsceneActive
                && (!movedThisFrame || _content.World.ActiveTransport != Wild3Transport.Foot)
                && playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is { } idleAvatar)
            {
                _walkAnimTime += (float)delta;
                int leaderIdx = ActiveDrifterIndex();
                ArrayMesh[] frames;
                float fps;
                if (_toolAnimTimer > 0f && _content.World.ActiveTransport == Wild3Transport.Foot)
                {
                    _toolAnimTimer -= (float)delta;
                    frames = InOverworld ? _content.LoadDrifterOverworldAnimFrames(leaderIdx, 5) : _content.LoadDrifterToolFrames(leaderIdx);
                    fps = 14f;
                }
                else if (InOverworld && _content.World.ActiveTransport != Wild3Transport.Foot)
                {
                    frames = _content.LoadDrifterOverworldAnimFrames(leaderIdx, _content.World.ActiveTransport == Wild3Transport.Horse ? 6 : 7);
                    fps = 6f;
                }
                else
                {
                    frames = InOverworld ? _content.LoadDrifterOverworldAnimFrames(leaderIdx, 0) : _content.LoadDrifterIdleFrames(leaderIdx);
                    fps = 6f;
                }
                if (frames.Length > 0 && idleAvatar.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } idleMi)
                {
                    int fi = (int)(_walkAnimTime * fps) % frames.Length;
                    if (!ReferenceEquals(idleMi.Mesh, frames[fi])) idleMi.Mesh = frames[fi];
                }
                if (_content.World.ActiveTransport == Wild3Transport.Foot)
                {
                    idleAvatar.Position = Vector3.Zero;
                    idleAvatar.RotationDegrees = Vector3.Zero;
                }
            }
            if (BattleOverlayOpen)
            {
                // a battle in the room aims the field's camera itself
            }
            else if (!ScriptCutsceneActive && !InOverworld && _hasStaticRoomBounds && _fieldCameraPitch is null)
            {
                Vector3 torso = playerNode.GlobalPosition + new Vector3(0f, 66f, 0f);
                Vector3 camEye = playerNode.GlobalPosition + _field.CameraOffset + new Vector3(0f, 92f, 0f);
                if (_roomMaxZ > _roomMinZ + 40f)
                    camEye.Z = Math.Clamp(camEye.Z, _roomMinZ + 12f, _roomMaxZ - 12f);
                if (camEye.DistanceSquaredTo(torso) > 0.01f)
                {
                    _field.SetCameraScriptMode(true);
                    _field.SetCameraView(camEye, torso);
                    _field.Camera?.LookAtFromPosition(camEye, torso, Vector3.Up);
                }
            }
            else if (!ScriptCutsceneActive && !InOverworld && _fieldCameraPitch is not null && _field.CameraOffset.LengthSquared() > 0.01f)
            {
                // the camera the script set (hook 2021) watches the player from its pitch, yaw and distance as they walk
                Vector3 watched = playerNode.GlobalPosition + new Vector3(0f, (_isDynamicVehicleStage || _hasStaticRoomBounds) ? 56f : 0.5f, 0f);
                _field.SetCameraScriptMode(true);
                _field.SetCameraView(watched + _field.CameraOffset, watched);
                _field.Camera?.LookAtFromPosition(watched + _field.CameraOffset, watched, Vector3.Up);
            }
            else if (InOverworld)
            {
                _field.SetCameraScriptMode(false);
                StreamOverworldTerrainForPosition(playerNode.Position);
                if (!ScriptCutsceneActive && _content.World.ActiveTransport == Wild3Transport.Lombardia)
                    CheckLombardiaOverworldBarrierContact();
            }
            Vector3 pos = playerNode.Position;
            if (!ScriptCutsceneActive && !InOverworld)
            {
                TryCollectTouchedFieldGems(pos);
                StartTouchedEvent(pos, false);
            }
            if (_lastPlayerPos is { } prev)
            {
                float dist = prev.DistanceTo(pos);
                // only the player's own steps count towards an encounter, never the script moving them
                if (dist > 0.01f && dist < 50f && !ScriptCutsceneActive) RecordFieldStep(dist);
            }
            _lastPlayerPos = pos;
        }
        TickScriptCutscene((float)delta);
        UpdateRoomWalls();
        if (_encounterWarningActive && _encounterWarningTimer > 0f && !ScriptCutsceneActive)
        {
            _encounterWarningTimer -= (float)delta;
            if (_encounterWarningTimer <= 0f)
            {
                if (_encounterCancelPresses == 1)
                {
                    // SCUS_972.03 0x001F829C..0x001F8314: 10-frame cancel window elapsed without a 2nd press -> cancel encounter.
                    if (!TryCancelEncounter())
                    {
                        _encounterWarningActive = false;
                        _encounterCancelPresses = 0;
                        RefreshEcnHud();
                        StartRandomBattle();
                    }
                }
                else
                {
                    _encounterWarningActive = false;
                    _encounterCancelPresses = 0;
                    RefreshEcnHud();
                    StartRandomBattle();
                }
            }
        }
        if (_encounterCancelBannerTimer > 0f)
        {
            _encounterCancelBannerTimer = MathF.Max(0f, _encounterCancelBannerTimer - (float)delta);
            if (_encounterCancelBannerTimer <= 0f
                && _field?.Actors.TryGetValue("0", out Node3D? pCancel) == true
                && pCancel.GetNodeOrNull<Sprite3D>("DrifterAvatar/EncounterCancelledMark") is { } cmHide)
                cmHide.Visible = false;
        }
        if (_acceleratorTimer > 0f) _acceleratorTimer = Math.Max(0f, _acceleratorTimer - (float)delta);
        if (_galecrestTimer > 0f)
        {
            _galecrestTimer = Math.Max(0f, _galecrestTimer - (float)delta);
            if (_galecrestTimer <= 0f) _galecrestAirFrames = 0;
        }
        if (_fieldHazardInvulnTimer > 0f)
        {
            _fieldHazardInvulnTimer = Math.Max(0f, _fieldHazardInvulnTimer - (float)delta);
            if (_fieldHazardInvulnTimer <= 0f) FieldKnockbackState = 0;
        }
        if (_toolFeedbackTimer > 0f)
        {
            _toolFeedbackTimer -= (float)delta;
            if (_toolEffect3D is not null && GodotObject.IsInstanceValid(_toolEffect3D))
            {
                if (_toolEffectFrames is { Length: > 1 } toolFrames)
                {
                    int fi = (int)((2.0f - Math.Max(0f, _toolFeedbackTimer)) * 12f) % toolFrames.Length;
                    _toolEffect3D.Mesh = toolFrames[fi];
                }
                if (_toolEffectKind == Wild3Tool.Radar)
                {
                    float s = _toolEffectBaseScale * (1f + (2.0f - Math.Max(0f, _toolFeedbackTimer)) * 1.4f);
                    _toolEffect3D.Scale = new Vector3(s, _toolEffectBaseScale, s);
                }
                else
                {
                    _toolEffect3D.RotateY((float)delta * 9.0f);
                }
            }
            if (_toolFeedbackTimer <= 0f)
            {
                _toolFeedback = "";
                if (_toolEffect3D is not null && GodotObject.IsInstanceValid(_toolEffect3D)) { _toolEffect3D.QueueFree(); _toolEffect3D = null; }
                RefreshEcnHud();
            }
        }
        if (_chapterCardTimer > 0f && _chapterCard is { Visible: true })
        {
            _chapterCardTimer -= (float)delta;
            if (_chapterCardTimer <= 0f) _chapterCard.Visible = false;
            else if (_chapterCardTimer < 0.6f) _chapterCard.Modulate = new Color(1f, 1f, 1f, Math.Clamp(_chapterCardTimer / 0.6f, 0f, 1f));
        }
        if (_dialoguePanel is { Visible: true })
        {
            if (_dialogueLabel is { VisibleCharacters: >= 0 })
            {
                _dialogueRevealChars += (float)delta * 48f;
                int shown = (int)_dialogueRevealChars;
                _dialogueLabel.VisibleCharacters = shown >= _dialogueLabel.Text.Length ? -1 : shown;
            }
            // the question's menu comes up once its text is all shown
            if (_choiceAnswers > 0 && _dialoguePageIndex >= _dialoguePages.Length - 1 && _dialogueLabel is { VisibleCharacters: -1 }
                && _choicePanel is not { Visible: true } && _answerOutline is not { Visible: true })
                ShowChoiceMenu(_choiceAnswers == 2 && _eventHost?.ShownMessages is { Count: > 0 } shown2 && shown2[^1].Choice == 9);
            LayoutDialogueWindow();
            UpdatePageArrow(delta);
        }
        else if (_pageArrow is not null) _pageArrow.Visible = false;
        if (_eventVm is not { } vm || _eventMachine is not { } machine) return;
        if (_scriptCutsceneMode && machine.Status == ScriptStatus.Finished)
        {
            FinishScriptCutscene();
            return;
        }
        if (machine.Status != ScriptStatus.Waiting || vm.WaitingForMessage) return;
        if (vm.PendingWarp is not null && !_suppressEventWarp)
        {
            ApplyPendingWarp();
            return;
        }
        if (!IsScriptWaitSatisfied(vm)) return;
        if (_waitSeconds > 0f)
        {
            _waitSeconds -= (float)delta;
            if (_waitSeconds > 0f) return;
        }
        vm.ClearWait();
        StepLiveEvent();
    }

    /// <summary>
    /// Executes one frame of retail field movement, 60Hz Dash/Skid physics (<c>SCUS_972.03 0x00133820..0x00133B30</c>),
    /// <see cref="Wild3ControllerAction.FixCharacter"/> facing lock, and Ledge Edge Brace (<c>0x00133650..0x00133814</c>,
    /// <c>0x0013C424..0x0013C4C8</c>). Shared by <see cref="_Process"/> and live scene contracts.
    /// </summary>
    /// <summary>
    /// Rotates the Filgaia Overworld camera horizontally via <see cref="Wild3ControllerAction.RotateMapLeft"/> /
    /// <see cref="Wild3ControllerAction.RotateMapRight"/> (dual-press resets yaw to North <c>0</c>, matching <see cref="TurnFieldCamera"/>).
    /// </summary>
    public bool TurnOverworldCamera(double delta, bool? leftOverride = null, bool? rightOverride = null)
    {
        if (!InOverworld || _field is null) return false;
        bool left = leftOverride ?? Input.IsActionPressed(_content.World.GetEffectiveInputAction(Wild3ControllerAction.RotateMapLeft));
        bool right = rightOverride ?? Input.IsActionPressed(_content.World.GetEffectiveInputAction(Wild3ControllerAction.RotateMapRight));
        if (!left && !right) return false;
        if (left && right)
        {
            _overworldCameraYaw = 0f;
        }
        else
        {
            float frames = (float)delta * 60f;
            float step = (MathF.PI / 64f) * frames * (left ? 1f : -1f);
            _overworldCameraYaw = Mathf.Wrap(_overworldCameraYaw + step, -MathF.PI, MathF.PI);
        }
        Wild3Transport mode = _content.World.ActiveTransport;
        if (mode == Wild3Transport.Lombardia) _field.SetCameraGeometry(390f, 38f, _overworldCameraYaw, 52f);
        else if (mode == Wild3Transport.Sandcraft) _field.SetCameraGeometry(345f, 41f, _overworldCameraYaw, 48f);
        else _field.SetCameraGeometry(310f, 44f, _overworldCameraYaw, 45f);
        return true;
    }

    /// <summary>
    /// Launches a retail 32-frame Filgaia Overworld Horseback chasm jump (<c>SCUS_972.03 0x0013AE60..0x0013AFBC</c>:
    /// probes <c>331.2f</c> PS2 units ahead across an <c>Attribute &amp; 0x0080</c> gap and emits <c>0x2002</c>).
    /// </summary>
    public bool TryStartOverworldHorseJump(Vector3 forwardDir)
    {
        if (!InOverworld || _content.World.ActiveTransport != Wild3Transport.Horse || _horseJumpActive) return false;
        if (_field is null || !_field.Actors.TryGetValue("0", out Node3D? playerNode)) return false;
        Vector3 dir = new Vector3(forwardDir.X, 0f, forwardDir.Z);
        if (dir.LengthSquared() < 0.0001f)
            dir = new Vector3(MathF.Sin(playerNode.Rotation.Y), 0f, MathF.Cos(playerNode.Rotation.Y));
        dir = dir.Normalized();

        float spanScene = Wild3World.RetailHorseJumpDistancePs2 * OverworldSceneScale;
        Vector3 startPos = playerNode.Position;
        (float sx, float sz) = SceneToOverworldPs2Position(startPos);
        Wild3OverworldTerrainSample startSample = _content.SampleOverworldTerrain(sx, sz);
        if (startSample.Valid && _overworldBaseYInitialized)
            startPos.Y = _overworldTerrainBaseY + (-startSample.Ps2Y) * OverworldSceneScale;
        Vector3 landCand = startPos + dir * spanScene;
        (float lx, float lz) = SceneToOverworldPs2Position(landCand);
        Wild3OverworldTerrainSample landSample = _content.SampleOverworldTerrain(lx, lz);
        float landY = landSample.Valid && _overworldBaseYInitialized
            ? _overworldTerrainBaseY + (-landSample.Ps2Y) * OverworldSceneScale
            : startPos.Y;

        _horseJumpActive = true;
        _horseJumpFrame = 0f;
        _horseJumpStartPos = startPos;
        _horseJumpEndPos = new Vector3(landCand.X, landY, landCand.Z);
        LastHorseJumpCount++;
        PlayOverworldVehicleSfx(Wild3Executable.HorseJumpLaunchSfxId);
        return true;
    }

    public bool StepFieldMovementForTick(Vector3 worldMoveDir, bool dashPressed, bool fixFacing, float delta)
    {
        if (_field is null || !_field.Actors.TryGetValue("0", out Node3D? playerNode)) return false;
        if (_dashWallBonkFrames > 0f)
        {
            _dashWallBonkFrames = MathF.Max(0f, _dashWallBonkFrames - delta * 60f);
            return false;
        }
        // SCUS_972.03 0x0013B22C..0x0013B278: Active 32-frame Overworld Horse chasm jump arc -> emits 0x2003 on landing.
        if (_horseJumpActive)
        {
            if (!InOverworld || _content.World.ActiveTransport != Wild3Transport.Horse)
            {
                _horseJumpActive = false;
                _horseJumpFrame = 0f;
            }
            else
            {
                _horseJumpFrame += delta * 60f;
                float t = Math.Clamp(_horseJumpFrame / Wild3World.RetailHorseJumpFrames, 0f, 1f);
                (float arcY, bool landed) = Wild3World.EvaluateRetailHorseJumpArc(
                    _horseJumpStartPos.Y, _horseJumpEndPos.Y, _horseJumpFrame,
                    Wild3World.RetailHorseJumpFrames, Wild3World.RetailHorseJumpPeakHeightPs2 * OverworldSceneScale);
                float nx = _horseJumpStartPos.X + (_horseJumpEndPos.X - _horseJumpStartPos.X) * t;
                float nz = _horseJumpStartPos.Z + (_horseJumpEndPos.Z - _horseJumpStartPos.Z) * t;
                playerNode.Position = new Vector3(nx, arcY, nz);
                if (landed)
                {
                    _horseJumpActive = false;
                    _horseJumpFrame = 0f;
                    playerNode.Position = _horseJumpEndPos;
                    PlayOverworldVehicleSfx(Wild3Executable.HorseJumpLandSfxId);
                }
                return true;
            }
        }
        bool hasMoveInput = worldMoveDir.LengthSquared() > 0.0001f;
        Vector3 dir = hasMoveInput ? worldMoveDir.Normalized() : Vector3.Zero;

        // If currently bracing at a ledge edge (0x00133730..0x00133810): moving back or releasing exits brace.
        if (_isLedgeBracing)
        {
            if (hasMoveInput)
            {
                Vector3 braceForward = new Vector3(MathF.Sin(playerNode.Rotation.Y), 0f, MathF.Cos(playerNode.Rotation.Y));
                if (braceForward.Dot(dir) < 0.25f) CancelLedgeBrace();
                else return false;
            }
            else
            {
                return false;
            }
        }

        bool dashAllowedByCrate = !IsCarryingCrate || _carriedCrateWeightClass != 2;
        LastFieldDashBlockedByHeavyCrate = dashPressed && !dashAllowedByCrate;
        bool canDash = _content.World.ActiveTransport == Wild3Transport.Foot && dashAllowedByCrate && !_isLedgeBracing;
        bool wasFullSpeedDash = IsFieldDashFullSpeed;
        Wild3FieldDashState prevDashState = _fieldDashState;
        float dashMult = Wild3World.StepFieldDashPhysics(
            ref _fieldDashState, ref _fieldDashPhase, ref _fieldDashSpeedPs2,
            dashPressed, hasMoveInput, canDash, delta);
        if (prevDashState == Wild3FieldDashState.Dashing && _fieldDashState == Wild3FieldDashState.Skidding)
        {
            LastFieldSkidSfxId = Wild3Executable.FieldSkidSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldSkidSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }

        if (InOverworld)
        {
            Wild3Transport activeTr = _content.World.ActiveTransport;
            if (activeTr == Wild3Transport.Sandcraft)
            {
                if (hasMoveInput && !_sandcraftEngineLoopActive)
                {
                    _sandcraftEngineLoopActive = true;
                    PlayOverworldVehicleSfx(Wild3Executable.SandcraftEngineSfxId);
                }
                else if (!hasMoveInput && _sandcraftEngineLoopActive)
                {
                    _sandcraftEngineLoopActive = false;
                }
            }
            else _sandcraftEngineLoopActive = false;

            if (activeTr == Wild3Transport.Lombardia)
            {
                if (hasMoveInput && !_lombardiaFlightLoopActive)
                {
                    _lombardiaFlightLoopActive = true;
                    PlayOverworldVehicleSfx(Wild3Executable.LombardiaFlightLoopSfxId);
                }
                else if (!hasMoveInput && _lombardiaFlightLoopActive)
                {
                    _lombardiaFlightLoopActive = false;
                }
            }
            else _lombardiaFlightLoopActive = false;
        }
        else
        {
            _sandcraftEngineLoopActive = false;
            _lombardiaFlightLoopActive = false;
        }

        bool movingOrSkidding = hasMoveInput || (_fieldDashState == Wild3FieldDashState.Skidding && _fieldDashSpeedPs2 > 0f);
        if (!movingOrSkidding)
        {
            _ledgeBraceWalkFrames = 0;
            return false;
        }

        Vector3 stepDir = hasMoveInput ? dir : _fieldDashDir;
        if (hasMoveInput && _fieldDashState != Wild3FieldDashState.Skidding) _fieldDashDir = dir;
        LastFieldFacingLocked = fixFacing && hasMoveInput;

        float toolSpeedMult = GaleCrestActive ? (RetailGaleCrestSpeedPs2 / Wild3World.RetailFieldWalkSpeedPs2PerFrame) : (_acceleratorTimer > 0f ? 1.8f : 1f);
        float speed = 90f * _content.World.TransportSpeedMultiplier * MathF.Max(0f, dashMult) * toolSpeedMult;
        Vector3 next = playerNode.Position + stepDir * speed * delta;
        if (_isDynamicVehicleStage)
        {
            next.X = Math.Clamp(next.X, _dynamicWalkMinX, _dynamicWalkMaxX);
            next.Z = Math.Clamp(next.Z, -124f, 124f);
            next.Y = 0f;
            _ledgeBraceWalkFrames = 0;
        }
        else if (_hasStaticRoomBounds)
        {
            // SCUS_972.03 0x0013B544..0x0013B57C -> 0x00133C20..0x00133D88: Full-speed Dash (9.0f) into a solid wall/barrier triggers 15-frame Wall-Bonk recoil.
            bool blockedByWall = ActiveSliceCollisionCells.Count > 0
                && Wild3StageField.IsStepBlockedByWall(ActiveSliceCollisionCells, playerNode.Position.X, playerNode.Position.Z, next.X, next.Z, playerNode.Position.Y);
            Wild3StageSurfaceSample directCheck = Wild3StageSurfaceSample.Miss;
            bool hasDirectFloor = !blockedByWall
                && TrySampleRoomFloorSurface(next.X, next.Z, playerNode.Position.Y, out _, out directCheck);
            Wild3StageSurfaceSample dropCheck = (!blockedByWall && !hasDirectFloor && !directCheck.Blocked && ActiveSliceCollisionCells.Count > 0)
                ? Wild3StageField.SampleCollisionDropBelow(ActiveSliceCollisionCells, next.X, next.Z, playerNode.Position.Y)
                : Wild3StageSurfaceSample.Miss;
            bool solidBarrierAhead = blockedByWall || (!hasDirectFloor && (directCheck.Blocked || !dropCheck.Hit));
            if (solidBarrierAhead && (IsFieldDashFullSpeed || wasFullSpeedDash))
            {
                // Verify player cannot cleanly slide forward along the wall before bonking head-on.
                if (blockedByWall || directCheck.Blocked || !TryResolveRoomStep(playerNode.Position, next, out Vector3 slideTest) || slideTest.DistanceSquaredTo(playerNode.Position) < 0.25f)
                {
                    ResetFieldDashState();
                    _ledgeBraceWalkFrames = 0;
                    _dashWallBonkFrames = 15f; // SCUS_972.03 0x00133CF8: PI / 15 rad/frame recoil arc
                    LastDashWallBonkCount++;
                    // SCUS_972.03 0x00133B98/0x00133CA8: probe 70u behind; if clear -> mode 1 knockback, else mode 2 in-place stun.
                    Vector3 backProbe = playerNode.Position - stepDir * 70f;
                    bool backClear = !Wild3StageField.IsStepBlockedByWall(ActiveSliceCollisionCells, playerNode.Position.X, playerNode.Position.Z, backProbe.X, backProbe.Z, playerNode.Position.Y)
                        && TrySampleRoomFloorSurface(backProbe.X, backProbe.Z, playerNode.Position.Y, out _, out Wild3StageSurfaceSample backSample)
                        && !backSample.Blocked && !backSample.IsFallRespawnHazard;
                    LastDashWallBonkMode = backClear ? 1 : 2;
                    if (backClear)
                    {
                        Vector3 knockback = playerNode.Position - stepDir * 24f;
                        if (TrySampleRoomFloorSurface(knockback.X, knockback.Z, playerNode.Position.Y, out float kbY, out Wild3StageSurfaceSample kbSample)
                            && !kbSample.Blocked && !kbSample.IsFallRespawnHazard)
                        {
                            playerNode.Position = new Vector3(knockback.X, kbY, knockback.Z);
                            if (IsCarryingCrate && _field.Actors.TryGetValue(_carriedCrateEntry.ToString(), out Node3D? bonkCrate))
                                bonkCrate.Position = playerNode.Position + new Vector3(0f, 38f, 0f);
                        }
                    }
                    PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldLandSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                    return false;
                }
            }
            // SCUS_972.03 0x0013C3DC..0x0013C4C8: Check for a non-hazard ledge drop ahead before stepping off.
            if (dropCheck.Hit)
            {
                if (!dropCheck.IsFallRespawnHazard)
                {
                    bool fullDashAutoLeap = (IsFieldDashFullSpeed || wasFullSpeedDash) && _content.World.HasCompletedFirstDashTutorial;
                    if (!fullDashAutoLeap)
                    {
                        if (IsFieldDashFullSpeed || wasFullSpeedDash)
                        {
                            // SCUS_972.03 0x0013C428..0x0013C440: Full-speed dash before Flag[2015] forces Edge Brace + tutorial 2010.
                            EnterLedgeBrace(playerNode, new Vector3(next.X, dropCheck.FloorY, next.Z));
                            return false;
                        }
                        _ledgeBraceWalkFrames++;
                        if (_ledgeBraceWalkFrames >= Wild3World.RetailFieldLedgeBraceWalkFrames)
                        {
                            // SCUS_972.03 0x0013C498..0x0013C4BC: 4 frames walking into a drop ledge enters Edge Brace (0x4007).
                            EnterLedgeBrace(playerNode, new Vector3(next.X, dropCheck.FloorY, next.Z));
                        }
                        return false;
                    }
                }
            }
            _ledgeBraceWalkFrames = 0;
            TryResolveRoomStep(playerNode.Position, next, out next);
        }
        else if (InOverworld)
        {
            _ledgeBraceWalkFrames = 0;
            // SCUS_972.03 0x0013AE60..0x0013AFBC: Galloping Horse approaching an (Attribute & 0x0080) jumpable gap launches 32-frame chasm jump (0x2002).
            if (_content.World.ActiveTransport == Wild3Transport.Horse)
            {
                (float probeX, float probeZ) = SceneToOverworldPs2Position(next);
                Wild3OverworldTerrainSample probeSample = _content.SampleOverworldTerrain(probeX, probeZ);
                if (probeSample.IsHorseJumpableGap)
                {
                    if (!LastFieldFacingLocked && hasMoveInput)
                        playerNode.Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
                    return TryStartOverworldHorseJump(stepDir);
                }
            }
            TryResolveOverworldStep(playerNode.Position, next, out next, out _);
        }
        else if (StageField is { HasExtent: true } sf)
        {
            _ledgeBraceWalkFrames = 0;
            next.X = Math.Clamp(next.X, sf.Minimum.X, sf.Maximum.X);
            next.Z = Math.Clamp(next.Z, sf.Minimum.Z, sf.Maximum.Z);
        }

        playerNode.Position = next;
        if (!LastFieldFacingLocked && hasMoveInput)
            playerNode.Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
        if (IsCarryingCrate && _field.Actors.TryGetValue(_carriedCrateEntry.ToString(), out Node3D? carriedNode))
            carriedNode.Position = next + new Vector3(0f, 38f, 0f);

        bool sprinting = _content.World.ActiveTransport == Wild3Transport.Foot && _fieldDashState != Wild3FieldDashState.Idle;
        if (_content.World.ActiveTransport == Wild3Transport.Horse
            && playerNode.GetNodeOrNull<MeshInstance3D>("FieldTransportMount3D/RiggedMountMesh") is { } horseMi)
        {
            _walkAnimTime += delta;
            ArrayMesh[] hFrames = _content.LoadStgObjFrames(7);
            if (hFrames.Length > 1)
            {
                int hfi = (int)(_walkAnimTime * 14f) % hFrames.Length;
                if (!ReferenceEquals(horseMi.Mesh, hFrames[hfi])) horseMi.Mesh = hFrames[hfi];
            }
        }
        else if (_content.World.ActiveTransport == Wild3Transport.Foot
            && playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is { } walkAvatar)
        {
            _walkAnimTime += delta;
            int leaderIdx = ActiveDrifterIndex();
            ArrayMesh[] moveFrames = InOverworld
                ? _content.LoadDrifterOverworldAnimFrames(leaderIdx, sprinting ? 4 : 1)
                : (sprinting ? _content.LoadDrifterRunFrames(leaderIdx) : _content.LoadDrifterWalkFrames(leaderIdx));
            if (moveFrames.Length > 0 && walkAvatar.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } walkMi)
            {
                int fi = (int)(_walkAnimTime * (sprinting ? 18f : 14f)) % moveFrames.Length;
                if (!ReferenceEquals(walkMi.Mesh, moveFrames[fi])) walkMi.Mesh = moveFrames[fi];
            }
            walkAvatar.Position = Vector3.Zero;
            walkAvatar.RotationDegrees = Vector3.Zero;
            _footstepTimer -= delta;
            if (_footstepTimer <= 0f)
            {
                TriggerFieldFootstep(sprinting);
                _footstepTimer = sprinting ? 0.24f : 0.36f;
            }
        }
        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsPressed()) ResetIdleScreenSaver();
        if (BattleOverlayOpen) return;
        if (EndingMoviePlaying)
        {
            if (@event.IsActionPressed("ps_start") || @event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_circle"))
            {
                bool wasEnding = _activeMovieIsEnding;
                StopActiveMovie();
                GetViewport().SetInputAsHandled();
                if (wasEnding) ReturnToTitle();
            }
            return;
        }
        if (@event is InputEventKey { Pressed: true, Keycode: Key.M })
        {
            ToggleAudioMute();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_choiceAnswers > 0 && (_choicePanel is { Visible: true } || _answerOutline is { Visible: true }))
        {
            if (@event.IsActionPressed("ps_up")) { SelectChoice(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_down")) { SelectChoice(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle")) { ConfirmChoice(); GetViewport().SetInputAsHandled(); return; }
        }
        if (_puzzlePanel is { Visible: true } && ActivePuzzle is { } puzzle)
        {
            if (@event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_start"))
            {
                CloseMillenniumPuzzleOverlay();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_square")) { puzzle.Reset(); _puzzleGrabbed = false; SyncMillenniumPuzzleBlocks3D(); RefreshMillenniumPuzzleOverlay(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1")) { OpenMillenniumPuzzleOverlay((puzzle.PuzzleIndex + Wild3MillenniumPuzzle.PuzzleCount - 1) % Wild3MillenniumPuzzle.PuzzleCount); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_r1")) { OpenMillenniumPuzzleOverlay((puzzle.PuzzleIndex + 1) % Wild3MillenniumPuzzle.PuzzleCount); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle"))
            {
                Wild3PuzzleCell cell = puzzle.CellAt(_puzzleCursorX, _puzzleCursorY);
                _puzzleGrabbed = !_puzzleGrabbed && cell is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall);
                PlayRetailUiSfx(_puzzleGrabbed ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiCursorSfxId);
                RefreshMillenniumPuzzleOverlay();
                GetViewport().SetInputAsHandled();
                return;
            }
            int dx = @event.IsActionPressed("ps_right") ? 1 : (@event.IsActionPressed("ps_left") ? -1 : 0);
            int dy = @event.IsActionPressed("ps_down") ? 1 : (@event.IsActionPressed("ps_up") ? -1 : 0);
            if (dx != 0 || dy != 0)
            {
                StepMillenniumPuzzleCursor(dx, dy);
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (HandleSubsystemInput(@event)) return;
        if (@event is InputEventKey { Pressed: true, Keycode: Key.P } && !CampMenuOpen && !WorldMapOpen && !ShopOpen && !SubsystemOverlayOpen)
        {
            int defaultPuzzle = StageSlice >= Wild3MillenniumPuzzle.FirstEntranceSlice
                && StageSlice < Wild3MillenniumPuzzle.FirstEntranceSlice + Wild3MillenniumPuzzle.PuzzleCount * 2
                ? (StageSlice - Wild3MillenniumPuzzle.FirstEntranceSlice) / 2
                : (ActivePuzzle?.PuzzleIndex ?? 0);
            OpenMillenniumPuzzleOverlay(defaultPuzzle);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_worldMapPanel is { Visible: true })
        {
            if (InOverworld && (IsFieldActionPressed(@event, Wild3ControllerAction.DisplayMap) || @event.IsActionPressed("ps_select"))) { CycleOverworldMapMode(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_triangle") || @event.IsActionPressed("ps_r2")) { ToggleWorldMap(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_up")) { SelectWorldMapLandmark(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_down")) { SelectWorldMapLandmark(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1")) { CycleFieldTransport(); RefreshWorldMapOverlay(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l2")) { PingFilgaiaSearch(); RefreshWorldMapOverlay(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_square")) { EnterFilgaiaOverworld(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle")) { TravelToSelectedLandmark(); GetViewport().SetInputAsHandled(); return; }
            return;
        }
        if (_shopPanel is { Visible: true })
        {
            if (@event.IsActionPressed("ps_triangle") || @event.IsActionPressed("ps_cross")) { CloseShop(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_left")) { CycleShopKind(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_right")) { CycleShopKind(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_up")) { SelectShopItem(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_down")) { SelectShopItem(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle")) { if (_shopSellMode) SellSelectedShopItem(); else BuySelectedShopItem(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_r1")) { if (_shopSellMode) SellSelectedShopBulk(5); else BuySelectedShopBulk(5); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_square")) { SellSelectedShopItem(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1")) { SellSelectedShopBulk(5); GetViewport().SetInputAsHandled(); return; }
            if (_shopKind == 1 && @event is InputEventKey { Pressed: true } bmKey)
            {
                if (bmKey.Keycode == Key.F)
                {
                    int g = _content.World.AppraiseDragonFossil();
                    _shopStatus = g > 0 ? $"Appraised Dragon Fossil for +{g}G!" : "No Dragon Fossils to appraise.";
                    PlayRetailUiSfx(g > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
                    RefreshShopOverlay();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (bmKey.Keycode == Key.B)
                {
                    bool ok = _content.World.TradeDragonFossilsForItem(2, Wild3ItemIds.Duplicator);
                    _shopStatus = ok ? "Traded 2 Dragon Fossils for 1 Duplicator!" : "Need 2 Dragon Fossils (and room for Duplicator).";
                    // SCUS_972.03 0x001B7D50..0x001B7DAC: Duplicator (#26) has Flags1 & 0x40 != 0 -> plays 0x800C.
                    PlayRetailUiSfx(ok ? (_content.Executable?.ItemPickupSfxId(Wild3ItemIds.Duplicator) ?? Wild3Executable.DiscoveryFanfareSfxId) : Wild3Executable.UiErrorSfxId);
                    RefreshShopOverlay();
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            return;
        }
        if (@event is InputEventKey { Pressed: true, Keycode: Key.F3 })
        {
            bool show = !_notice.Visible;
            _notice.Visible = show;
            _program.Visible = show;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (IsFieldActionPressed(@event, Wild3ControllerAction.Menu))
        {
            if (_campSystemSubMode != 0) CancelCampSystemSubScreen();
            ToggleCampMenu();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_campPanel is { Visible: true })
        {
            if (_campPage == 0 && _campForceToolsOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampForceToolsViewer(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { MoveCampForceToolsCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampForceToolsCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { EquipSelectedCampTool(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_l1")) { _content.World.CycleLeader(-1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_r1")) { _content.World.CycleLeader(1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 0 && _campFormationOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampFormationManager(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { MoveCampFormationCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampFormationCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_left")) { CycleCampFormationOrder(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_right")) { CycleCampFormationOrder(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { ConfirmCampFormationAction(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_square") || @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.C }) { CycleCampFormationSandcraftStation(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 0 && _campItemMenuOpen)
            {
                if (@event.IsActionPressed("ps_cross"))
                {
                    if (_campItemMoveSource >= 0) { _campItemMoveSource = -1; PlayRetailUiSfx(Wild3Executable.UiCancelSfxId); RefreshCampMenu(); }
                    else CloseCampItemInventory();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_up")) { MoveCampItemCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampItemCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle"))
                {
                    if (_campItemMoveSource >= 0) ToggleOrCommitCampItemMove();
                    else UseSelectedCampItem();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_square") || @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.M })
                {
                    ToggleOrCommitCampItemMove();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_l1")) { _content.World.CycleLeader(-1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_r1")) { _content.World.CycleLeader(1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.S }) { SetCampItemTab(2); CycleCampItemSort(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 2 && _campMediumMenuOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampMediumManager(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { MoveCampMediumCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampMediumCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_left")) { CycleCampMediumSlot(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_right")) { CycleCampMediumSlot(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { InvokeSelectedCampMedium(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_square")) { ReleaseCampMediumSlot(); GetViewport().SetInputAsHandled(); return; }
                if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.G })
                {
                    if (_content.World.IsMediumPowerUnlocked) OpenCampGearManager(_campMediumCursor);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_l1")) { _content.World.CycleLeader(-1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_r1")) { _content.World.CycleLeader(1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 2 && _campGearMenuOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampGearManager(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { MoveCampGearCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampGearCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_left")) { CycleCampGearMedium(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_right")) { CycleCampGearMedium(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { AttachSelectedCampGear(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_square")) { RemoveGearFromSelectedCampMedium(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 3 && _campBestiaryOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampBestiaryBrowser(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { CycleCampBestiary(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { CycleCampBestiary(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { ClaimSelectedBestiaryBounty(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 2 && _campManualPsOpen)
            {
                if (@event.IsActionPressed("ps_cross")) { CloseCampManualPersonalSkills(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_up")) { MoveCampManualPsCursor(-1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_down")) { MoveCampManualPsCursor(1); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle")) { AllocateSelectedManualPersonalSkill(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_l1")) { AutoAllocateCampPersonalSkills(); GetViewport().SetInputAsHandled(); return; }
                if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.K }) { RespecCampPersonalSkills(); GetViewport().SetInputAsHandled(); return; }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage == 4 && _campSystemSubMode != 0)
            {
                if (@event.IsActionPressed("ps_cross")) { CancelCampSystemSubScreen(); GetViewport().SetInputAsHandled(); return; }
                if (@event.IsActionPressed("ps_circle"))
                {
                    if (_campSystemSubMode == 3) ConfirmCampSystemMenuRow();
                    else ConfirmCampSystemSubAction();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (_campSystemSubMode == 1)
                {
                    if (@event.IsActionPressed("ps_up")) { MoveCampSystemSubCursor(-1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_down")) { MoveCampSystemSubCursor(1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_left")) { CycleCampControllerBinding(-1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_right")) { CycleCampControllerBinding(1); GetViewport().SetInputAsHandled(); return; }
                }
                else if (_campSystemSubMode == 2)
                {
                    if (@event.IsActionPressed("ps_left")) { AdjustCampScreenBy(-2, 0); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_right")) { AdjustCampScreenBy(2, 0); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_up")) { MoveCampSystemSubCursor(-1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_down")) { MoveCampSystemSubCursor(1); GetViewport().SetInputAsHandled(); return; }
                }
                else if (_campSystemSubMode == 3)
                {
                    if (@event.IsActionPressed("ps_up")) { MoveCampSystemMenuCursor(-1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_down")) { MoveCampSystemMenuCursor(1); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_left")) { ToggleCampSystemMenuRow(right: false); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_right")) { ToggleCampSystemMenuRow(right: true); GetViewport().SetInputAsHandled(); return; }
                    if (@event.IsActionPressed("ps_square") && _campSystemMenuCursor is 1 or 7) { ConfirmCampSystemMenuRow(); GetViewport().SetInputAsHandled(); return; }
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_left")) { CycleCampPage(-1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true } campKey)
            {
                if (campKey.Keycode == Key.G) { UseCampGrowthEgg(); GetViewport().SetInputAsHandled(); return; }
                if (campKey.Keycode == Key.B) { UseCampTeleportOrb(1); GetViewport().SetInputAsHandled(); return; }
                if (campKey.Keycode == Key.D) { UseCampDuplicator(); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 2 && @event is InputEventKey { Pressed: true } armKey)
            {
                if (armKey.Keycode == Key.Key1) { UpgradeActiveDrifterArm(Wild3ArmStat.Shot); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key2) { UpgradeActiveDrifterArm(Wild3ArmStat.Hit); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key3) { UpgradeActiveDrifterArm(Wild3ArmStat.Bullets); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key4) { UpgradeActiveDrifterArm(Wild3ArmStat.Weight); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key5) { UpgradeActiveDrifterArm(Wild3ArmStat.Critical); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.R) { RefundActiveDrifterArm(); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 3 && @event is InputEventKey { Pressed: true } questKey)
            {
                if (questKey.Keycode == Key.A)
                {
                    ToggleCampMenu();
                    StartAbyssFloorBattle(Math.Min(100, _content.World.AbyssFloorsCleared + 1));
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.P)
                {
                    ToggleCampMenu();
                    int nextPuzzle = 0;
                    for (int p = 0; p < Wild3MillenniumPuzzle.PuzzleCount; p++)
                        if ((_content.World.SolvedPuzzles & (1 << p)) == 0) { nextPuzzle = p; break; }
                    OpenMillenniumPuzzleOverlay(nextPuzzle);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.T)
                {
                    ToggleCampMenu();
                    int nextTower = 0;
                    for (int t = 0; t < 10; t++)
                        if ((_content.World.ClearedTelepathTowers & (1 << t)) == 0) { nextTower = t; break; }
                    StartTelepathTowerBattle(nextTower);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.L)
                {
                    ToggleCampMenu();
                    StartLombardiaSkyBattle();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.C)
                {
                    ToggleCampCostumes();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.B)
                {
                    OpenCampBestiaryBrowser();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.G)
                {
                    OpenCampRetailSecretGarden();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (questKey.Keycode == Key.X)
                {
                    ToggleCampMenu();
                    StartExExtraBossBattle(_content.World.TotalBattlesWon);
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            if (@event.IsActionPressed("ps_right")) { CycleCampPage(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle"))
            {
                switch (_campPage)
                {
                    case 0: UseCampHealBerry(); break;
                    case 1: UpgradeCampArm(); break;
                    case 2: HarvestCampGarden(); break;
                    default: SaveFromCamp(); break;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_square"))
            {
                switch (_campPage)
                {
                    case 0: RestAtCampInn(); break;
                    case 1: CycleCampSecondaryMedium(); break;
                    case 2: CycleFieldTransport(); RefreshCampMenu(); break;
                    case 3: ToggleCampMenu(); OpenShop(); break;
                    default: SaveFromCamp(); break;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (_campPage is 0 or 1 && @event.IsActionPressed("ps_up")) { _content.World.CycleLeader(-1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage is 0 or 1 && @event.IsActionPressed("ps_down")) { _content.World.CycleLeader(1); PlayRetailUiSfx(Wild3Executable.UiCursorSfxId); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event.IsActionPressed("ps_select")) { ToggleCampBackRow(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.I }) { OpenCampItemInventory(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.S }) { CycleCampItemSort(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V }) { CycleCampStatusView(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.T }) { CycleCampCharacterSubTab(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F }) { OpenCampFormationManager(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.A }) { OpenCampForceToolsViewer(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.C }) { CycleCampSandcraftStation(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 2 && @event.IsActionPressed("ps_select")) { CycleCampTertiaryMedium(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 2 && @event is InputEventKey { Pressed: true, Echo: false } p1Key)
            {
                if (p1Key.Keycode == Key.A) { CycleCampPersonalSkillAutoCategory(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.E) { DeleteCampEnemyPowers(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.G) { AttachHeldGearToLeaderMedium(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.H) { OpenCampGearManager(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.U) { RemoveGearFromLeaderMedium(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.M) { OpenCampMediumManager(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.P) { OpenCampManualPersonalSkills(); GetViewport().SetInputAsHandled(); return; }
                if (p1Key.Keycode == Key.K) { RespecCampPersonalSkills(); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 3 && @event.IsActionPressed("ps_select")) { CycleCampSandcraftWeapon(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 3 && @event.IsActionPressed("ps_up")) { UpgradeCampTransport(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 3 && @event.IsActionPressed("ps_down")) { UseCampRelicOrGrabBag(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 4 && @event.IsActionPressed("ps_up")) { CycleCampSaveSlot(-1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 4 && @event.IsActionPressed("ps_down")) { CycleCampSaveSlot(1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 4 && @event is InputEventKey { Pressed: true, Echo: false } sysKey)
            {
                if (sysKey.Keycode == Key.Key1) { ToggleCampSoundMono(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key2) { ToggleCampCompassOff(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key3) { ToggleCampBattleCommandFixed(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key4) { ToggleCampCursorMemory(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key5) { ToggleCampScreenSaverOff(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key6) { LoadFromCamp(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key7) { CycleCampAutoBattleMode(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key8) { CycleCampMemberTactic(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key9) { ToggleCampControllerCustomize(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Key0) { ToggleCampScreenCustomize(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.Y) { OpenCampSystemMenu(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.C) { OpenCampControllerCustomize(); GetViewport().SetInputAsHandled(); return; }
                if (sysKey.Keycode == Key.S) { OpenCampAdjustScreen(); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 4 && @event.IsActionPressed("ps_select")) { ReturnToTitle(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1"))
            {
                if (_campPage == 0) SwapCampLeader();
                else if (_campPage == 2) AutoAllocateCampPersonalSkills();
                else if (_campPage == 3) TendCampGarden();
                else if (_campPage == 4) { _content.World.AutoReload = !_content.World.AutoReload; PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId); RefreshCampMenu(); }
                else UpgradeCampArm();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_r1"))
            {
                if (_campPage == 0) { UseCampBoostItem(); }
                else if (_campPage == 4) { _content.World.BattleSpeed = (_content.World.BattleSpeed % 3) + 1; PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId); RefreshCampMenu(); }
                else if (_campPage == 3) { CycleCampBestiary(1); }
                else CycleCampMedium();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_l2"))
            {
                if (_campPage == 0) ReloadAllCampArms();
                else if (_campPage == 2) CycleCampGear();
                else if (_campPage == 3) ClaimSelectedBestiaryBounty();
                else if (_campPage == 4) { if (_content.World.StoryBeat == Wild3StoryBeat.GameCleared) StartCampNewGamePlus(); else UnlockNextCampExExtra(); }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_r2"))
            {
                if (_campPage == 0) UseCampTentRest();
                else if (_campPage == 2) RefundCampArm();
                else if (_campPage == 3) UseCampMigrantSeal();
                else if (_campPage == 4) { ToggleCampMenu(); PlayIntermissionMovie(_intermissionGalleryIndex++ % 4); }
                GetViewport().SetInputAsHandled();
                return;
            }
            return;
        }
        if (HandleNameEntryInput(@event)) return;
        if (PrologueSelectOpen)
        {
            if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
                SelectPrologueIndex(-1);
            else if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
                SelectPrologueIndex(1);
            else if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
                ConfirmPrologueSelection();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (ScriptCutsceneActive)
        {
            if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                FinishScriptCutscene();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start") || @event is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter or Key.Space })
            {
                if (_dialoguePanel is { Visible: true } && _dialogueLabel is { VisibleCharacters: >= 0 } && _dialogueLabel.VisibleCharacters < _dialogueLabel.Text.Length)
                    _dialogueLabel.VisibleCharacters = -1;
                else if (_eventVm is { WaitingForMessage: true })
                {
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    AdvanceEvent();
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            return;
        }
        if (_dialoguePanel is { Visible: true } && @event.IsActionPressed("ps_circle"))
        {
            // a field event's message takes the button before anything else on the field does
            if (_dialogueLabel is { VisibleCharacters: >= 0 } && _dialogueLabel.VisibleCharacters < _dialogueLabel.Text.Length)
                _dialogueLabel.VisibleCharacters = -1;
            else
            {
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                AdvanceEvent();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (IsFieldActionPressed(@event, Wild3ControllerAction.DisplayMap))
        {
            if (InOverworld)
                CycleOverworldMapMode();
            else
                ToggleWorldMap();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_eventVm is { WaitingForMessage: true } && (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start")))
        {
            if (_dialogueLabel is { VisibleCharacters: >= 0 } && _dialogueLabel.VisibleCharacters < _dialogueLabel.Text.Length)
                _dialogueLabel.VisibleCharacters = -1;
            else
            {
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                AdvanceEvent();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        // SCUS_972.03 0x002E3624 retail Controller Customize field bindings:
        // SelectCharacter (Start) cycles leader; SelectTools (R2) cycles active Drifter tool;
        // RotateMapLeft/Right (L1/R1) rotate Field/Overworld camera in _Process;
        // FixCharacter (L2) locks facing while strafing in dungeons/towns;
        // UseTools (Square) uses Tool in dungeons/towns, fires Lombardia shot in flight, or pings Filgaia Search on Overworld.
        if (IsFieldActionPressed(@event, Wild3ControllerAction.SelectCharacter))
        {
            CycleFieldLeader(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (IsFieldActionPressed(@event, Wild3ControllerAction.SelectTools) || @event is InputEventKey { Pressed: true, Keycode: Key.V })
        {
            CycleFieldTool(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (InOverworld && IsFieldActionPressed(@event, Wild3ControllerAction.FixCharacter))
        {
            PingFilgaiaSearch();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (IsCarryingCrate && !InOverworld)
        {
            if (IsFieldActionPressed(@event, Wild3ControllerAction.Confirm))
            {
                ThrowOrPlaceCarriedCrate(forcePlace: false);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (IsFieldActionPressed(@event, Wild3ControllerAction.UseTools) || @event.IsActionPressed("ps_square"))
            {
                if (_carriedCrateWeightClass != 0)
                    ThrowOrPlaceCarriedCrate(forcePlace: true);
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (IsFieldActionPressed(@event, Wild3ControllerAction.UseTools))
        {
            if (InOverworld)
            {
                if (_content.World.ActiveTransport == Wild3Transport.Lombardia)
                    FireLombardiaOverworldShot();
                else
                    PingFilgaiaSearch();
            }
            else
            {
                UseFieldTool();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_encounterWarningActive && (IsFieldActionPressed(@event, Wild3ControllerAction.Confirm) || IsFieldActionPressed(@event, Wild3ControllerAction.Cancel)))
        {
            HandleEncounterWarningCancelPress();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (InOverworld && !_encounterWarningActive && _content.World.ActiveTransport != Wild3Transport.Foot && IsFieldActionPressed(@event, Wild3ControllerAction.Cancel))
        {
            TryDisembarkOrLandOverworldTransport();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (InOverworld && _content.World.ActiveTransport == Wild3Transport.Foot && IsFieldActionPressed(@event, Wild3ControllerAction.Confirm) && TryBoardNearbyParkedOverworldVehicle())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (InOverworld && IsFieldActionPressed(@event, Wild3ControllerAction.Confirm) && TryEnterNearbyOverworldLandmark().Length > 0)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_isLedgeBracing && !InOverworld)
        {
            if (IsFieldActionPressed(@event, Wild3ControllerAction.Confirm))
            {
                ConfirmLedgeBraceDrop();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (IsFieldActionPressed(@event, Wild3ControllerAction.Cancel))
            {
                CancelLedgeBrace();
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (IsFieldActionPressed(@event, Wild3ControllerAction.Confirm) && _field.Actors.TryGetValue("0", out Node3D? walker)
            && (PushNearestPuzzleBlock3D() || StartTouchedEvent(walker.Position, true)))
            GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// Puts a message the script shows into the window: its speaker, bust, pages and question. The scene's own script
    /// steps hand it each new message; a check can hand it one read from the disc.
    /// </summary>
    public void PresentMessage(WildArmsMessage msg)
    {
        if (_speakerLabel is not null)
        {
            string spkTrim = msg.Speaker.Trim();
            bool numericSpeaker = spkTrim.Length > 0;
            foreach (char ch in spkTrim) if (!char.IsDigit(ch)) { numericSpeaker = false; break; }
            string displaySpeaker = numericSpeaker ? "" : spkTrim;

            _activeDialogueSpeaker = displaySpeaker;
            _speakerLabel.Text = displaySpeaker;
            _speakerLabel.Visible = displaySpeaker.Length > 0;
            if (_speakerTab is not null) _speakerTab.Visible = _speakerLabel.Visible;
        }
        UpdateDialoguePortrait(msg.Portrait);
        if (_dialogueLabel is not null && _dialoguePanel is not null)
        {
            _dialoguePages = SplitRetailEventPages(msg.Text);
            _dialoguePageIndex = 0;
            _dialoguePageHolds = msg.PageHolds is { } holds && holds.Count == _dialoguePages.Length ? [.. holds] : null;
            _choiceAnswers = Wild3EventVm.ChoiceAnswers(msg.Choice);
            _selectedChoice = 0;
            if (_choicePanel is not null) _choicePanel.Visible = false;
            if (_answerOutline is not null) _answerOutline.Visible = false;
            _dialogueAutoAdvanceTimer = msg.AutoAdvanceFrames > 0 ? msg.AutoAdvanceFrames * Ps2FrameSeconds : 0f;
            ShowCurrentDialoguePage();
        }
    }

    private void StepLiveEvent()
    {
        if (_eventVm is not { } vm || _eventMachine is not { } machine || _eventHost is not { } host) return;
        machine.Run();
        if (host.ShownMessages.Count > _shownMessageCount)
        {
            _shownMessageCount = host.ShownMessages.Count;
            PresentMessage(host.ShownMessages[^1]);
        }

        if (host.ActiveBattle is { } scriptBattle && scriptBattle.FormationId != _launchedBattleFormation)
        {
            _launchedBattleFormation = scriptBattle.FormationId;
            var formationMonsters = new int[scriptBattle.Enemies.Count];
            for (int index = 0; index < formationMonsters.Length; index++) formationMonsters[index] = scriptBattle.Enemies[index].MonsterId;
            StartBattleOverlay(Wild3EncounterInitiative.Normal, formationMonsters, scriptBattle.FormationId, host.ActiveBattleArena);
        }
        if (machine.Status == ScriptStatus.Waiting && !vm.WaitingForMessage)
            _waitSeconds = Math.Max(1, vm.WaitFrames) / 60f;
        // SCUS_972.03 0x00172EC0..0x00173070: when top-level event finishes, pop next FIFO queued event and launch via 0x1774a0.
        if (!_drainingPendingEvents && machine.Status == ScriptStatus.Finished && _pendingEventQueue.Count > 0 && !BattleOverlayOpen && vm.PendingWarp is null)
        {
            _drainingPendingEvents = true;
            try
            {
                int guard = MaxPendingEventQueue;
                while (guard-- > 0 && _pendingEventQueue.Count > 0 && !BattleOverlayOpen && _eventVm is { PendingWarp: null } && (_eventMachine is null || _eventMachine.Status == ScriptStatus.Finished))
                {
                    (int nextEv, int nextAction, int nextFlag) = _pendingEventQueue.Dequeue();
                    RunEvent(nextEv, nextAction, nextFlag);
                }
            }
            finally
            {
                _drainingPendingEvents = false;
            }
        }
    }

    /// <summary>The frames a room takes to come up out of black after a warp.</summary>
    private const int RoomFadeInFrames = 8;

    /// <summary>Counts the fades scripts have asked for, so a warp can tell whether the new room set its own.</summary>
    private int _scriptFadeCount;

    /// <summary>Applies any pending stage/slice transition requested by event opcode <c>0x10</c>.</summary>
    public bool ApplyPendingWarp() => _eventVm?.PendingWarp is { } warp && TakeWarp(warp);

    /// <summary>Takes a warp as opcode 0x10 gives it: the stage and slice, where the player stands and the room's heading.</summary>
    public bool TakeWarp(Wild3EventWarp warp)
    {
        if (_content.Interpreter is not { } interpreter) return false;
        // SCUS_972.03 0x00174A68..0x00174B2C: stageModule == -2 restores the saved Overworld/return warp target.
        if (warp.StageModule == -2)
        {
            if (_content.World.SavedWarpReturn is { } savedRet)
                warp = savedRet;
            else if (_eventVm is { } vmRet)
            {
                var sp = vmRet.SavedReturnPoint;
                short rotPs2 = (short)MathF.Round(sp.RotYRad * 2048f / MathF.PI);
                warp = new Wild3EventWarp(0, 0, (short)MathF.Round(sp.X), (short)MathF.Round(sp.Y), (short)MathF.Round(sp.Z), rotPs2);
            }
        }
        // SCUS_972.03 0x00174900..0x00174914: warping out of the Overworld into another stage saves the return point.
        if (InOverworld && warp.StageModule > 0 && _field.Actors.TryGetValue("0", out Node3D? owP))
        {
            short rx = (short)Math.Clamp(MathF.Round(owP.Position.X), short.MinValue, short.MaxValue);
            short ry = (short)Math.Clamp(MathF.Round(-owP.Position.Y), short.MinValue, short.MaxValue);
            short rz = (short)Math.Clamp(MathF.Round(-owP.Position.Z), short.MinValue, short.MaxValue);
            short rot = (short)MathF.Round(owP.Rotation.Y * 2048f / MathF.PI);
            _content.World.SetSavedWarpReturn(new Wild3EventWarp(0, (short)Math.Max(0, StageSlice), rx, ry, rz, rot));
        }
        string targetStage = warp.StageModule >= 0 && warp.StageModule < interpreter.Stages.Count
            ? interpreter.Stages[warp.StageModule].Name
            : StageName;
        if (targetStage.Length == 0) return false;
        int? targetSlice = warp.MapSlice >= 0 ? warp.MapSlice : null;
        _content.World.StageModule = warp.StageModule >= 0 ? warp.StageModule : (Stage?.Index ?? -1);
        _content.World.MapSlice = targetSlice ?? StageSlice;
        _content.AutoSave();
        // the warp's last number faces the player and leaves the camera alone: Gob's Hideout's door into room 9 gives
        // 2048 and the longplay looks north from behind Virginia there (671 s), as the script's yaw of 0 does
        // a warp within the stage changes the room under the script and the script goes on: room 7's west door (entry 2)
        // warps to room 8 and then plays the Gobs' ambush and starts the first battle, as the longplay does at 9:50
        bool sameStageScriptWarp = warp.StageModule < 0 && _eventVm is not null && _eventMachine is not null;
        int fadesBefore = _scriptFadeCount;
        Load(targetStage, targetSlice, preserveLiveEvent: sameStageScriptWarp);
        // a script that goes on in the new room stands the room's own objects as a new stage's first script does
        if (sameStageScriptWarp)
        {
            _eventVm?.ConfigureStageEnvironment(CurrentStageEnvironment);
            StandRoomObjects();
            InitLiveMillenniumPuzzleChamber();
        }
        // the player stands where the warp says, whether the script goes on in the new room or not: the prologue's
        // last warp in d01 puts Virginia by room 8's east door (735, -69, 175), where the longplay's field opens
        if (_field.Actors.ContainsKey("0") && (warp.X, warp.Y, warp.Z) != (-1, -1, -1))
        {
            // the warp's place is in the disc's own axes, which the field stands up as the script's placements do
            Vector3 at = Ps2ToGodotPos(warp.X, warp.Y, warp.Z);
            bool insideRoom = !_hasStaticRoomBounds
                || (at.X >= _roomMinX + 8f && at.X <= _roomMaxX - 8f && at.Z >= _roomMinZ + 8f && at.Z <= _roomMaxZ - 8f);
            bool insideVehicle = !_isDynamicVehicleStage
                || (at.X >= _dynamicWalkMinX && at.X <= _dynamicWalkMaxX && MathF.Abs(at.Z) <= 124f);
            if (insideRoom && insideVehicle)
                _field.SetActorPosition("0", at);
            // and turns her as its last number says: the door into room 9 gives 2048, and the longplay shows her from
            // behind, looking north into the library (671 s)
            if (warp.Rotation >= 0 && _field.Actors.TryGetValue("0", out Node3D? turned))
                turned.Rotation = Ps2ToGodotRot(0, warp.Rotation, 0);
        }
        if (sameStageScriptWarp && _eventVm is not null)
        {
            _eventVm.ClearPendingWarp();
            _eventVm.ClearWait();
            StepLiveEvent();
        }
        // the room comes up out of black when its script, going on or newly started, asks for no fade: the longplay's
        // door from the room with holes into the corridor (855.8 s) clears in five of its 30 pictures a second, about
        // eight frames. Room 8's door into room 9 (entry 4) ends with its warp and leaves the room to this.
        if (!(sameStageScriptWarp && _scriptCutsceneMode) && _scriptFadeCount == fadesBefore && _fadeRect is not null)
        {
            _stageFadeAlpha = 0f;
            _fadeFromColor = new Color(0f, 0f, 0f, 1f);
            _fadeToColor = new Color(0f, 0f, 0f, 0f);
            _fadeElapsed = 0f;
            _fadeDuration = RoomFadeInFrames * Ps2FrameSeconds;
            _fadeActive = true;
            _fadeRect.Color = _fadeFromColor;
        }
        return true;
    }

    /// <summary>Returns a retail monster formation ID list appropriate for the current stage.</summary>
    private int ActivePrologueIndex() => StageName.ToLowerInvariant() switch
    {
        "d01.bin" => 0, // Virginia: Gob's Hideout
        "d04.bin" => 1, // Jet: Doomed to Obscurity
        "d02.bin" => 2, // Clive: Den of Miasma
        "d03.bin" => 3, // Gallows: Fallen Sanctuary
        _ => -1,
    };

    /// <summary>
    /// The monsters of a random battle here: the slice's encounter table names its formations and retail draws one of
    /// them evenly (0x1F6ED0); the executable's formation table names the formation's monsters. Empty where the slice
    /// names none.
    /// </summary>
    public int[] StageEncounterFormation() => StageEncounterFormation(out _);

    private int[] StageEncounterFormation(out int formation, Wild3EncounterInitiative initiative = Wild3EncounterInitiative.Normal)
    {
        formation = _encounterFormation >= 0 ? _encounterFormation : DrawEncounterFormation(initiative);
        _encounterFormation = -1;
        return formation >= 0 && _content.Executable is { } executable ? [.. executable.FormationMonsters(formation)] : [];
    }

    private void StartRandomBattle()
    {
        // SCUS_972.03 0x001F815C / 0x001F8254: suppress random battle entry while field hazard knockback (0x00664590) is active.
        if (FieldKnockbackState != 0) return;
        _encounterCancelPresses = 0;
        Wild3EncounterInitiative init = _encounterFormation >= 0 ? _encounterInitiative : RollEncounterInitiative();
        int[] monsters = StageEncounterFormation(out int formation, init);
        if (monsters.Length > 0)
        {
            // SCUS_972.03 0x001E01F0..0x001E0374: special random encounters (Black Box F#150 -> 2025, first Sandcraft
            // battle -> 1955, Overworld F#154/157/155/63 -> 2028/2026/2027/2029) intercept into common event 0x177650.
            int blackBoxCount = Wild3World.BlackBoxEncountersRegister < _content.World.ScriptRegisters.Count
                ? _content.World.ScriptRegisters[Wild3World.BlackBoxEncountersRegister]
                : 0;
            int specialEvent = _content.World.ResolveRetailSpecialEncounterEvent(
                formation,
                InOverworld,
                onSandcraft: _content.World.ActiveTransport == Wild3Transport.Sandcraft,
                blackBoxCountV106: blackBoxCount,
                flag1970Suppressed: _content.World.ActiveTransport == Wild3Transport.Horse);
            if (specialEvent >= 0)
            {
                _encounterWarningActive = false;
                _encounterWarningTimer = 0f;
                _encounterPasses = 0;
                _encounterGauge = EncounterGaugeRestart;
                _content.World.TriggerRetailCommonEvent(specialEvent, StageSlice);
                LastSpecialEncounterEventId = specialEvent;
                RefreshEcnHud();
                return;
            }
            // SCUS_972.03 0x001E0388..0x001E03FC & 0x001F81B4..0x001F8290: clear V[45..59], set Flag[2043]=1, reset gauge.
            _content.World.ClearBattleLocalRegisters();
            if (Wild3World.BattleStartedFlag < _content.World.ValueCount)
                _content.World[Wild3World.BattleStartedFlag] = 1;
            _encounterGauge = EncounterGaugeRestart;
            // SCUS_972.03 0x001F817C..0x001F81D0 vs 0x001F8250..0x001F8294: only Red Forced "!" (0x10000000) calls 0x0018C710(0)
            // for a party-wide Mode-0 Luck shift; White/Green encounters launch without rolling Luck.
            int formLevel = _content.Executable?.FormationLevel(formation) ?? 0;
            if (_content.World.EvaluateEncounterTier(formLevel, init) == Wild3EncounterTier.RedForced)
                _content.World.RerollPartyLuck(0, _encounterRandom);
            StartBattleOverlay(init, monsters, formation, -1);
        }
    }

    /// <summary>
    /// Draws one retail formation ID for the active field slice or Filgaia Overworld quad/transport
    /// (<c>SCUS_972.03 0x001F6D90</c> / <c>0x001F7520</c>); <c>-1</c> when encounter-free.
    /// </summary>
    /// <summary>
    /// Resolves the retail dungeon encounter sub-table index (<c>SCUS_972.03 0x001F7100..0x001F718C</c>) for the active
    /// stage, using active party count on stage <c>45</c> and live Abyss floor register <c>V[21]</c> on <c>d40.bin</c> (<c>52</c>).
    /// </summary>
    public int ActiveDungeonEncounterGroupIndex()
    {
        int stageMod = string.Equals(StageName, "d40.bin", StringComparison.OrdinalIgnoreCase)
            ? 52
            : (Stage?.Index ?? _content.World.StageModule);
        return _content.World.ResolveDungeonEncounterGroupIndex(stageMod);
    }

    private int DrawEncounterFormation(Wild3EncounterInitiative initiative = Wild3EncounterInitiative.Normal)
    {
        if (_map is not { } map) return -1;
        if (InOverworld)
        {
            (float fx, float fz) = CurrentOverworldPs2Position();
            (_, _, IReadOnlyList<int> owPool) = map.ResolveOverworldEncounterPool(
                fx, fz, _content.World.ActiveTransport, _content.World, initiative, _encounterRandom);
            if (owPool.Count == 0) return -1;
            int drawn = owPool[_encounterRandom.Next(owPool.Count)];
            return _content.Executable is { } owDrawExe
                ? owDrawExe.ResolveOverworldDrawnFormation(drawn, owPool[0], _content.World.ActiveTransport)
                : drawn;
        }
        if (StageSlice < 0 || StageSlice >= map.Slices.Count) return -1;
        // SCUS_972.03 0x001F71C4..0x001F71EC: Flag[128] != 0 && Flag[2474] == 0 suppresses dungeon random encounters.
        if (_content.World.AreDungeonEncountersSuppressed) return -1;
        int groupIndex = ActiveDungeonEncounterGroupIndex();
        if (map.EncounterGroup(map.Slices[StageSlice], groupIndex) is { } group)
            return group.DrawFormation(initiative, _encounterRandom, _content.World);
        IReadOnlyList<int> formations = map.EncounterFormations(map.Slices[StageSlice], groupIndex);
        return formations.Count == 0 ? -1 : formations[_encounterRandom.Next(formations.Count)];
    }

    private readonly Random _encounterRandom = new();

    /// <summary>
    /// How a random battle here opens, from the executable's <c>0x1F7560</c> (<c>0x18D1C0</c>, <c>0x1F7030</c>,
    /// <c>0x18EE10(0x35)</c>).
    /// </summary>
    public Wild3EncounterInitiative RollEncounterInitiative()
    {
        if (_map is not { } map) return Wild3EncounterInitiative.Normal;
        Wild3EncounterOpenings? weights;
        if (InOverworld)
        {
            (float fx, float fz) = CurrentOverworldPs2Position();
            int reg = map.ResolveOverworldEncounterRegion(fx, fz, _content.World.ActiveTransport);
            weights = map.OverworldEncounterGroup(reg)?.Openings;
        }
        else if (StageSlice >= 0 && StageSlice < map.Slices.Count)
        {
            // SCUS_972.03 0x001F71EC..0x001F7218: load openings from ActiveDungeonEncounterGroupIndex() (0x1F7100 -> 0x1F6D90).
            int groupIndex = ActiveDungeonEncounterGroupIndex();
            weights = map.EncounterGroup(map.Slices[StageSlice], groupIndex)?.Openings
                ?? map.EncounterOpenings(map.Slices[StageSlice]);
        }
        else
        {
            weights = null;
        }
        if (weights is not { } w) return Wild3EncounterInitiative.Normal;
        return Wild3Battle.RollEncounterInitiative(
            w.Normal, w.EnemyFirst, w.PartyFirst, w.EnemyLast,
            _content.World.Party, _encounterRandom, _content.World, isOverworld: InOverworld);
    }

    private ColorRect? _movieBackdrop;
    private bool _activeMovieIsEnding;
    private int _intermissionGalleryIndex;

    private void PlaySfxClip(AudioStreamWav? clip)
    {
        if (clip is null) return;
        _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
    }

    /// <summary>Keeps cutscene fade/title overlays below interactive menus (Camp, Shop, World Map, Puzzle, Subsystems).</summary>
    private void KeepCutsceneOverlaysBelowMenus()
    {
        int ceiling = GetChildCount();
        foreach (Control? panel in new Control?[] { _campPanel, _shopPanel, _worldMapPanel, _puzzlePanel, _subsystemPanel })
        {
            if (panel is not null && panel.GetParent() == this)
                ceiling = Math.Min(ceiling, panel.GetIndex());
        }
        int target = Math.Max(0, ceiling - 1);
        if (_openingTitleOverlay is not null && _openingTitleOverlay.GetParent() == this)
            MoveChild(_openingTitleOverlay, Math.Min(target, GetChildCount() - 1));
        if (_placeName is not null && _placeName.GetParent() == this)
            MoveChild(_placeName, Math.Min(target, GetChildCount() - 1));
        if (_fadeRect is not null && _fadeRect.GetParent() == this)
            MoveChild(_fadeRect, Math.Min(target, GetChildCount() - 1));
    }

    /// <summary>Clears any lingering transition fade and raises <paramref name="menu"/> above cutscene overlays.</summary>
    private void EnsureMenuVisibleAboveFade(Control? menu)
    {
        _stageFadeAlpha = 0f;
        _fadeActive = false;
        if (_fadeRect is not null) _fadeRect.Color = new Color(0f, 0f, 0f, 0f);
        KeepCutsceneOverlaysBelowMenus();
        if (menu is not null && menu.GetParent() == this)
            MoveChild(menu, GetChildCount() - 1);
    }

    private MoviePlayer? StartFullscreenMovie(string path, string backdropName, string playerName, bool isEnding)
    {
        if (!File.Exists(path)) return null;
        StopActiveMovie();
        if (isEnding)
            _audio?.StopMusic();
        else
            _audio?.SuspendMusic();
        Vector2 vpSize = GetViewport().GetVisibleRect().Size;
        var backdrop = new ColorRect { Name = backdropName, Color = Colors.Black, Size = vpSize };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        var player = new MoviePlayer { Name = playerName };
        player.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(player);
        AddChild(backdrop);
        player.Start(PS2Movie.Open(path));
        _movieBackdrop = backdrop;
        _activeMovieIsEnding = isEnding;
        EndingMovie = player;
        return player;
    }

    /// <summary>Plays one of the 4 retail chapter intermission anime FMVs (<c>BGM/STOP01.PSS</c>..<c>STOP04.PSS</c>).</summary>
    public MoviePlayer? PlayIntermissionMovie(int index) =>
        StartFullscreenMovie(_content.ResolveIntermissionMovie(index), "IntermissionMovieBackdrop", $"Intermission Movie {index + 1}", isEnding: false);

    /// <summary>Stops any active full-screen FMV overlay and resumes stage BGM.</summary>
    private static void ReleaseMovieAudio(MoviePlayer movie)
    {
        if (movie.GetNodeOrNull<AudioStreamPlayer>("Sound") is { } sound)
        {
            AudioStream? stream = sound.Stream;
            sound.Stop();
            sound.Stream = null;
            stream?.Dispose();
        }
    }

    public void StopActiveMovie()
    {
        if (EndingMovie is { } activeMovie && GodotObject.IsInstanceValid(activeMovie))
            ReleaseMovieAudio(activeMovie);
        if (_movieBackdrop is not null && GodotObject.IsInstanceValid(_movieBackdrop))
            _movieBackdrop.QueueFree();
        _movieBackdrop = null;
        _activeMovieIsEnding = false;
        EndingMovie = null;
        if (_audio is { MusicSuspended: true })
        {
            _audio.ResumeMusic();
            _audio.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
            _audio.AdvancePresentation();
        }
    }

    /// <summary>Plays the retail Wild Arms 3 Ending FMV (<c>BGM/END001.PSS</c>) after defeating Final Boss Beatrice.</summary>
    public MoviePlayer? PlayEndingMovie() =>
        StartFullscreenMovie(_content.EndingMovie, "EndingMovieBackdrop", "Ending Movie", isEnding: true);

    private PanelContainer? _puzzlePanel;
    private Label? _puzzleLabel;
    private int _puzzleCursorX = 1;
    private int _puzzleCursorY = 1;
    private bool _puzzleGrabbed;

    /// <summary>Whether the interactive Millennium Puzzle chamber overlay is currently open.</summary>
    public bool PuzzleOverlayOpen => _puzzlePanel?.Visible == true;

    /// <summary>Currently active Filgaia Millennium Puzzle chamber, if any.</summary>
    public Wild3MillenniumPuzzle? ActivePuzzle { get; private set; }
    /// <summary>Most recent retail <c>d39.bin</c> Millennium Puzzle chain/solve SFX ID (<c>0x10171..0x10179</c>), or <c>-1</c>.</summary>
    public int LastPuzzleSfxId { get; private set; } = -1;

    /// <summary>Automatically activates live 3D Millennium Puzzle block state whenever entering one of the 20 retail <c>d39.bin</c> chamber slices (<c>439..477</c>).</summary>
    private void InitLiveMillenniumPuzzleChamber()
    {
        int puzzleIndex = Wild3MillenniumPuzzle.ChamberSliceToPuzzleIndex(StageSlice);
        if (puzzleIndex < 0 || _map is null || _eventImage is null) return;
        ActivePuzzle = Wild3MillenniumPuzzle.FromRetailDisc(puzzleIndex, _map, _eventImage, _content.Catalog);
        SyncMillenniumPuzzleBlocks3D();
    }

    /// <summary>
    /// Synchronizes all 3D colored block actors (<c>_scriptActors[entry]</c>) in the current <c>d39.bin</c> Millennium
    /// Puzzle chamber with <see cref="ActivePuzzle"/>'s live grid positions, 3D stack layers, and cleared-block visibility.
    /// </summary>
    public int SyncMillenniumPuzzleBlocks3D()
    {
        if (ActivePuzzle is not { IsRetailDiscLayout: true } puzzle || puzzle.ChamberSlice != StageSlice) return 0;
        var liveByEntry = new Dictionary<int, Wild3RetailPuzzleBlock>(puzzle.RemainingBlocks);
        foreach (Wild3RetailPuzzleBlock b in puzzle.GetLiveBlocks())
            if (b.ActorEntry >= 0) liveByEntry[b.ActorEntry] = b;

        int visibleCount = 0;
        foreach (Wild3RetailPuzzleBlock initBlock in puzzle.InitialRetailBlocks)
        {
            if (initBlock.ActorEntry < 0 || !_scriptActors.TryGetValue(initBlock.ActorEntry, out Node3D? node) || !GodotObject.IsInstanceValid(node))
                continue;
            if (liveByEntry.TryGetValue(initBlock.ActorEntry, out Wild3RetailPuzzleBlock live))
            {
                (int px, int py, int pz) = puzzle.CellToPs2(live.Col, live.Row, live.Layer);
                node.Visible = true;
                node.Position = Ps2ToGodotPos(px, py, pz);
                visibleCount++;
            }
            else
            {
                node.Visible = false;
            }
        }
        return visibleCount;
    }

    /// <summary>
    /// Pushes the nearest reachable 3D colored crystal block in the active <c>d39.bin</c> Millennium Puzzle chamber away
    /// from the player, updating 3D actor transforms, resolving gravity/color matches, and claiming completion flags on clear.
    /// </summary>
    public bool PushNearestPuzzleBlock3D()
    {
        if (ActivePuzzle is not { IsRetailDiscLayout: true, Solved: false } puzzle || puzzle.ChamberSlice != StageSlice)
            return false;
        if (!_field.Actors.TryGetValue("0", out Node3D? walker)) return false;
        float ps2X = walker.Position.X;
        float ps2Z = -walker.Position.Z;
        if (!puzzle.TryPushAtPs2Position(ps2X, ps2Z, out _, out bool clearedAny)) return false;
        SyncMillenniumPuzzleBlocks3D();
        if (puzzle.Solved)
        {
            puzzle.ClaimReward(_content.World);
            // STG/STGEVTP.BIN d39.bin 0x8b0b24: puzzle-cleared fanfare SFX 0x10179.
            LastPuzzleSfxId = Wild3MillenniumPuzzle.RetailSolvedSfxId;
            PlaySfxClip(_content.ResolveRetailSfxClip(Wild3MillenniumPuzzle.RetailSolvedSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }
        else if (clearedAny)
        {
            // STG/STGEVTP.BIN d39.bin 0x8b0854..0x8b08fc: escalating chain-clear SFX 0x10171..0x10178.
            int chainSfx = Wild3MillenniumPuzzle.RetailChainClearSfxId(Math.Max(1, puzzle.LastChainCount));
            LastPuzzleSfxId = chainSfx;
            PlaySfxClip(_content.ResolveRetailSfxClip(chainSfx, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        }
        else
        {
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        }
        if (PuzzleOverlayOpen) RefreshMillenniumPuzzleOverlay();
        return true;
    }

    /// <summary>Opens Filgaia Millennium Puzzle <paramref name="puzzleIndex"/> (0..19) decoded from retail <c>d39.bin</c> + <c>STG/STGMAP.BIN</c>.</summary>
    public Wild3MillenniumPuzzle StartMillenniumPuzzle(int puzzleIndex)
    {
        if (_map is not null && _content.Interpreter is { EventData.Images: { } images }
            && Wild3MillenniumPuzzle.RetailStageIndex < images.Count)
        {
            ActivePuzzle = Wild3MillenniumPuzzle.FromRetailDisc(
                puzzleIndex, _map, images[Wild3MillenniumPuzzle.RetailStageIndex], _content.Catalog);
        }
        else
        {
            ActivePuzzle = new Wild3MillenniumPuzzle(puzzleIndex);
        }
        return ActivePuzzle;
    }

    /// <summary>Opens the interactive Millennium Puzzle chamber overlay for puzzle <paramref name="puzzleIndex"/> (0..19).</summary>
    public Wild3MillenniumPuzzle OpenMillenniumPuzzleOverlay(int puzzleIndex = 0)
    {
        Wild3MillenniumPuzzle puzzle = StartMillenniumPuzzle(puzzleIndex);
        _puzzleCursorX = Math.Clamp(1, 0, puzzle.Width - 1);
        _puzzleCursorY = Math.Clamp(1, 0, puzzle.Height - 1);
        _puzzleGrabbed = false;
        if (_puzzlePanel is not null)
        {
            _puzzlePanel.Visible = true;
            EnsureMenuVisibleAboveFade(_puzzlePanel);
        }
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshMillenniumPuzzleOverlay();
        return puzzle;
    }

    /// <summary>Closes the interactive Millennium Puzzle chamber overlay.</summary>
    public void CloseMillenniumPuzzleOverlay()
    {
        bool wasOpen = _puzzlePanel is { Visible: true };
        _puzzleGrabbed = false;
        if (_puzzlePanel is not null) _puzzlePanel.Visible = false;
        if (wasOpen) PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
    }

    /// <summary>Moves the puzzle cursor or pushes the grabbed colored block by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public void StepMillenniumPuzzleCursor(int dx, int dy)
    {
        if (ActivePuzzle is not { } puzzle) return;
        if (_puzzleGrabbed)
        {
            if (puzzle.PushBlock(_puzzleCursorX, _puzzleCursorY, dx, dy))
            {
                _puzzleCursorX = Math.Clamp(_puzzleCursorX + dx, 0, puzzle.Width - 1);
                _puzzleCursorY = Math.Clamp(_puzzleCursorY + dy, 0, puzzle.Height - 1);
                _puzzleGrabbed = puzzle.CellAt(_puzzleCursorX, _puzzleCursorY) is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall);
                SyncMillenniumPuzzleBlocks3D();
                if (puzzle.Solved)
                {
                    puzzle.ClaimReward(_content.World);
                    LastPuzzleSfxId = Wild3MillenniumPuzzle.RetailSolvedSfxId;
                    PlaySfxClip(_content.ResolveRetailSfxClip(Wild3MillenniumPuzzle.RetailSolvedSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                }
                else if (puzzle.LastChainCount > 0)
                {
                    int chainSfx = Wild3MillenniumPuzzle.RetailChainClearSfxId(puzzle.LastChainCount);
                    LastPuzzleSfxId = chainSfx;
                    PlaySfxClip(_content.ResolveRetailSfxClip(chainSfx, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                }
                else
                {
                    PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
                }
            }
            else
            {
                _puzzleGrabbed = false;
            }
        }
        else
        {
            _puzzleCursorX = Math.Clamp(_puzzleCursorX + dx, 0, puzzle.Width - 1);
            _puzzleCursorY = Math.Clamp(_puzzleCursorY + dy, 0, puzzle.Height - 1);
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        }
        RefreshMillenniumPuzzleOverlay();
    }

    private void RefreshMillenniumPuzzleOverlay()
    {
        if (_puzzleLabel is null || ActivePuzzle is not { } puzzle) return;
        string rewardInfo = puzzle.RewardItemId >= 0 ? $"  Reward: {puzzle.RewardItemName}" : "";
        var lines = new List<string>
        {
            $"=== MILLENNIUM PUZZLE #{puzzle.PuzzleIndex + 1:00}/20 ===   Blocks: {puzzle.RemainingBlocks}   Solved: {_content.World.SolvedPuzzleCount}/20   Time: {puzzle.RemainingSeconds:0}s{rewardInfo}",
            "------------------------------------------------------------------",
        };
        for (int y = 0; y < puzzle.Height; y++)
        {
            var row = new System.Text.StringBuilder("  ");
            for (int x = 0; x < puzzle.Width; x++)
            {
                int stackH = puzzle.StackHeightAt(x, y);
                string tag = stackH > 1 ? stackH.ToString() : "]";
                string sym = puzzle.CellAt(x, y) switch
                {
                    Wild3PuzzleCell.Wall => "###",
                    Wild3PuzzleCell.Red => $"[R{tag}",
                    Wild3PuzzleCell.Blue => $"[B{tag}",
                    Wild3PuzzleCell.Green => $"[G{tag}",
                    Wild3PuzzleCell.Yellow => $"[Y{tag}",
                    _ => " . ",
                };
                bool isCur = x == _puzzleCursorX && y == _puzzleCursorY;
                row.Append(isCur ? (_puzzleGrabbed ? $"*{sym}*" : $">{sym}<") : $" {sym} ");
            }
            lines.Add(row.ToString());
        }
        lines.Add("------------------------------------------------------------------");
        string rewardMsg = puzzle.RewardItemId >= 0
            ? $"CHAMBER CLEARED! Claimed {puzzle.RewardItemName} x{puzzle.RewardItemCount}!  [L1/R1] Next  [Cross] Close"
            : $"CHAMBER CLEARED! Claimed +{500 + puzzle.PuzzleIndex * 250}G & +1 Gimel Coin!  [L1/R1] Next  [Cross] Close";
        lines.Add(puzzle.Solved
            ? rewardMsg
            : "[D-Pad] Move/Push  [Circle] Grab/Drop Block  [Square] Reset  [L1/R1] Puzzle  [Cross] Close");
        _puzzleLabel.Text = string.Join("\n", lines);
    }

    /// <summary>ARM Meister workshop: upgrades <paramref name="stat"/> on the active party leader's ARM.</summary>
    public int UpgradeActiveDrifterArm(Wild3ArmStat stat)
    {
        int spent = _content.World.UpgradeArmStat(_content.World.ActiveLeaderIndex, stat, _content.Executable?.ArmTuneUpTable);
        if (spent > 0) { PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId); RefreshCampMenu(); } else PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        return spent;
    }

    /// <summary>ARM Meister workshop: refunds all ARM stat upgrades on the active party leader.</summary>
    public int RefundActiveDrifterArm()
    {
        int refunded = _content.World.RefundArmUpgrades(_content.World.ActiveLeaderIndex);
        if (refunded > 0) { PlayRetailUiSfx(Wild3Executable.UiCancelSfxId); RefreshCampMenu(); } else PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        return refunded;
    }

    /// <summary>
    /// Starts an Abyss floor battle (floors 1..100) using Stage 52's retail boss formations in Arena 63
    /// (F10 Ephrem Zein #91, F30 3x Luranaire Zein #92, F60 4x Zaverga Zein #93, F100 Ragu O Ragla #94) and
    /// Slice 357 Block 4 depth-tier encounter groups (0..3), recording <see cref="Wild3World.ClearAbyssFloor"/> on victory.
    /// </summary>
    public Scenes.Battle.BattleScene StartAbyssFloorBattle(int floor)
    {
        int clamped = Math.Clamp(floor, 1, 100);
        const int abyssSlice = 357;
        const int abyssArena = 63;
        int formationId = clamped switch
        {
            10 => 91,
            30 => 92,
            60 => 93,
            100 => 94,
            _ => -1,
        };
        if (formationId < 0 && _map is not null && abyssSlice < _map.Slices.Count)
        {
            // SCUS_972.03 0x001F713C..0x001F7178: Abyss depth tiers partition at <11, <31, <61 (1..10, 11..30, 31..60, 61..100).
            int tier = _content.World.ResolveDungeonEncounterGroupIndex(52, clamped);
            if (_map.EncounterGroup(_map.Slices[abyssSlice], tier) is { } group)
                formationId = group.DrawFormation(Wild3EncounterInitiative.Normal, _encounterRandom);
            if (formationId < 0)
            {
                IReadOnlyList<int> pool = _map.EncounterFormations(_map.Slices[abyssSlice], tier);
                if (pool.Count > 0) formationId = pool[clamped % pool.Count];
            }
        }
        int[] monsterIds;
        if (formationId >= 0 && _content.Executable is { } exe && exe.FormationMonsters(formationId) is { Count: > 0 } retailMons)
        {
            monsterIds = new int[retailMons.Count];
            for (int i = 0; i < retailMons.Count; i++) monsterIds[i] = retailMons[i];
        }
        else
        {
            monsterIds = clamped == 100 ? [397] : [Math.Clamp(80 + clamped * 2, 1, Wild3Catalog.MonsterCount - 1)];
        }
        Scenes.Battle.BattleScene battle = StartBattleOverlay(Wild3EncounterInitiative.Normal, monsterIds, formationId >= 0 ? formationId : null, abyssArena);
        battle.BattleFinished += outcome =>
        {
            if (outcome == Wild3BattleOutcome.Victory)
                _content.World.ClearAbyssFloor(clamped);
        };
        return battle;
    }

    /// <summary>
    /// Starts one of Filgaia's 16 retail Telepath Tower battles (<paramref name="towerIndex"/> 0..15) using the
    /// exact <c>Op 0x1C</c> formation (<c>129..144</c>) and battle arena (<c>28/30/31/32/65</c>) decoded from
    /// <c>STG/STGEVTD.BIN</c> Stage 0, recording <see cref="Wild3World.ClearTelepathTower"/> and the retail cleared flag on victory.
    /// </summary>
    public Scenes.Battle.BattleScene StartTelepathTowerBattle(int towerIndex)
    {
        int clamped = Math.Clamp(towerIndex, 0, 15);
        Wild3WorldMapPin? towerPin = null;
        int seen = 0;
        foreach (Wild3WorldMapPin p in EnsureWorldMapPins())
        {
            if (p.Entry.Category != Wild3WorldMapCategory.TelepathTower) continue;
            if (seen == clamped) { towerPin = p; break; }
            seen++;
        }
        int formationId = towerPin is { BattleFormationId: > 0 } ? towerPin.Value.BattleFormationId : 129 + clamped;
        int arenaId = towerPin is { BattleArenaId: >= 0 } ? towerPin.Value.BattleArenaId : 28;
        int[] monsterIds;
        if (_content.Executable is { } exe && exe.FormationMonsters(formationId) is { Count: > 0 } retailMons)
        {
            monsterIds = new int[retailMons.Count];
            for (int i = 0; i < retailMons.Count; i++) monsterIds[i] = retailMons[i];
        }
        else
        {
            monsterIds = [Math.Clamp(150 + clamped * 12, 1, Wild3Catalog.MonsterCount - 1)];
        }
        Scenes.Battle.BattleScene battle = StartBattleOverlay(Wild3EncounterInitiative.Normal, monsterIds, formationId, arenaId);
        battle.BattleFinished += outcome =>
        {
            if (outcome == Wild3BattleOutcome.Victory)
            {
                _content.World.ClearTelepathTower(clamped);
                if (towerPin is { } tp && tp.Entry.ClearedFlag >= 0)
                    _content.World[tp.Entry.ClearedFlag] = 1;
            }
        };
        return battle;
    }

    private static readonly int[] ExExtraBossIds = [397, 351, 360, 348, 409];

    /// <summary>Launches one of the 5 EX File optional super-boss battles (requires <see cref="Wild3ExUnlock.ExtraBosses"/>).</summary>
    public Scenes.Battle.BattleScene? StartExExtraBossBattle(int bossIndex = 0)
    {
        if (!_content.World.UnlockedExExtras.HasFlag(Wild3ExUnlock.ExtraBosses))
        {
            _campStatus = "Unlock ExtraBosses in the EX File (Title Screen) first.";
            RefreshCampMenu();
            return null;
        }
        int id = ExExtraBossIds[((bossIndex % ExExtraBossIds.Length) + ExExtraBossIds.Length) % ExExtraBossIds.Length];
        return StartBattleOverlay(id);
    }

    /// <summary>Launches an aerial Lombardia battle over Filgaia, ensuring Lombardia is active.</summary>
    public Scenes.Battle.BattleScene StartLombardiaSkyBattle(params int[] monsterIds)
    {
        _content.World.UnlockTransport(Wild3Transport.Lombardia);
        _content.World.SetTransport(Wild3Transport.Lombardia);
        int[] formation = monsterIds.Length > 0 ? monsterIds : [310, 348];
        return StartBattleOverlay(formation);
    }

    public Scenes.Battle.BattleScene StartStoryBossBattle() =>
        StartBattleOverlay(Wild3World.StoryBossFormation(_content.World.StoryBeat));

    public Scenes.Battle.BattleScene StartBattleOverlay(int monsterId) => StartBattleOverlay([monsterId]);

    /// <summary>Opens the retail <see cref="Scenes.Battle.BattleScene"/> over this stage for a multi-enemy formation.</summary>
    public Scenes.Battle.BattleScene StartBattleOverlay(params int[] monsterIds) => StartBattleOverlay(Wild3EncounterInitiative.Normal, monsterIds);

    /// <summary>Opens the battle over the field against <paramref name="monsterIds"/>, opening as <paramref name="initiative"/> says.</summary>
    public Scenes.Battle.BattleScene StartBattleOverlay(Wild3EncounterInitiative initiative, params int[] monsterIds) =>
        StartBattleOverlay(initiative, monsterIds, null, -1);

    private Scenes.Battle.BattleScene StartBattleOverlay(Wild3EncounterInitiative initiative, int[] monsterIds, int? formationId, int arena)
    {
        if (_activeBattleOverlay is not null && GodotObject.IsInstanceValid(_activeBattleOverlay))
            return _activeBattleOverlay;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        // a battle starts the passes' count again (0x1381B8)
        _encounterPasses = 0;
        RefreshEcnHud();
        int btlBgmReg = _content.World.ScriptRegisters[Wild3World.BattleBgmRegister];
        _suspendedStageBgmTrack = -1;
        if (btlBgmReg == 0 || (btlBgmReg & 0xFF) != 255)
        {
            if (_audio is { MusicKey: { Length: > 4 } mk } && mk.StartsWith("bgm:", StringComparison.Ordinal) && int.TryParse(mk.AsSpan(4), out int curTrk))
                _suspendedStageBgmTrack = curTrk;
            _audio?.SuspendMusic();
        }
        if (_compassPanel is not null) _compassPanel.Visible = false;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        // the field's last picture, which the battle opens by shattering (skip dummy texture fetch in headless mode)
        Image? fieldPicture = DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture()?.GetImage();
        Vector2 shatterFocus = GetViewport().GetVisibleRect().Size * 0.5f;
        if (_field.Camera is { } focusCamera && _field.Actors.TryGetValue("0", out Node3D? focusActor) && !focusCamera.IsPositionBehind(focusActor.GlobalPosition))
            shatterFocus = focusCamera.UnprojectPosition(focusActor.GlobalPosition + new Vector3(0f, 40f, 0f));
        LastBattleTransitionSfxId = Wild3Executable.FieldBattleTransitionSfxId;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldBattleTransitionSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        LastBattleAbortedByCountdownTimeout = false;
        var battle = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
        _activeBattleOverlay = battle;
        AddChild(battle);
        battle.StartEncounter(initiative, formationId, monsterIds);
        // the stage's event image holds the Drifters' busts, four each in the Drifters' order; the first is the one
        // the battle's status window shows
        var busts = new List<Texture2D?>();
        foreach (Wild3PartyMember member in _content.World.Party)
        {
            int drifter = member.Drifter;
            for (int d = 0; drifter < 0 && d < 4; d++)
                if (member.Name == (_content.World.DrifterName(d) ?? (_content.Catalog is { } names && d < names.PartyNames.Count ? names.PartyNames[d] : null)))
                    drifter = d;
            Texture2D? bust = null;
            if (drifter >= 0 && _eventImage is { } image && !_bustTextures.TryGetValue((image, drifter * DrifterBusts), out bust))
            {
                bust = image.DecodeBust(drifter * DrifterBusts) is { } rgba
                    ? ImageTexture.CreateFromImage(Image.CreateFromData(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight, false, Image.Format.Rgba8, rgba))
                    : null;
                _bustTextures[(image, drifter * DrifterBusts)] = bust;
            }
            busts.Add(bust);
        }
        battle.SetStatusBusts(busts);
        Vector3? battleFocus = _field.Actors.TryGetValue("0", out Node3D? bfActor) ? bfActor.Position : null;
        battle.ConfigureArenaTheme(StageName, InOverworld, StageSlice, battleFocus);
        // retail fights in the room the encounter came in: the battle stands where the player was, its camera on the
        // room's side, and the field's own actors stand aside until it ends
        var hiddenActors = new List<Node3D>();
        // retail draws the battle on the battle map its arena number names: a script's own, or the room's (block 4's
        // first setting, 6 across Gob's Hideout) for a random battle and a script's 9998
        if (arena is < 0 or Wild3EventVm.RoomBattleMap or Wild3EventVm.RandomBattleMap && _content.Executable is { } modeExe)
        {
            Wild3FormationCombatMode mode = formationId is { } modeFid ? modeExe.FormationCombatMode(modeFid) : Wild3FormationCombatMode.Foot;
            if (mode == Wild3FormationCombatMode.Sandcraft)
                arena = Wild3Executable.SandcraftBattleMapId;
            else if (mode == Wild3FormationCombatMode.Lombardia)
                arena = Wild3Executable.LombardiaBattleMapId;
            else if (mode == Wild3FormationCombatMode.Horseback)
            {
                (float owX, float owZ) = CurrentOverworldPs2Position();
                ushort terrainAttr = InOverworld ? _content.SampleOverworldTerrainAttribute(owX, owZ) : (ushort)0;
                arena = modeExe.ResolveOverworldBattleMap(Wild3Transport.Horse, terrainAttr);
            }
            else if (InOverworld)
            {
                (float owX, float owZ) = CurrentOverworldPs2Position();
                ushort terrainAttr = _content.SampleOverworldTerrainAttribute(owX, owZ);
                arena = modeExe.ResolveOverworldBattleMap(_content.World.ActiveTransport, terrainAttr);
            }
            else if (_map is { } arenaMap && StageSlice >= 0 && StageSlice < arenaMap.Slices.Count)
                arena = arenaMap.EncounterArea(arenaMap.Slices[StageSlice]);
        }
        else if (arena is < 0 or Wild3EventVm.RoomBattleMap or Wild3EventVm.RandomBattleMap && _map is { } fallbackArenaMap && StageSlice >= 0 && StageSlice < fallbackArenaMap.Slices.Count)
            arena = fallbackArenaMap.EncounterArea(fallbackArenaMap.Slices[StageSlice]);
        if (arena == Wild3Executable.LombardiaBattleMapId && _content.LoadBattleMapTextures(arena) is { Count: > 0 } aerialSky)
            battle.FightInAerialSky(aerialSky, arena);
        else if (arena >= 0 && _content.LoadBattleMap(arena) is { } battleMap)
            battle.FightOnMap(battleMap, arena);
        else if (!InOverworld && _field.Camera is { } fieldCamera && _field.Actors.TryGetValue("0", out Node3D? standing))
        {
            // the fight stands where the player was, the camera towards the room's middle so that it stays inside
            Vector3 roomCentre = _hasStaticRoomBounds ? new Vector3((_roomMinX + _roomMaxX) * 0.5f, standing.GlobalPosition.Y, (_roomMinZ + _roomMaxZ) * 0.5f) : standing.GlobalPosition + _field.CameraOffset;
            Aabb? floor = _hasStaticRoomBounds ? new Aabb(new Vector3(_roomMinX, 0f, _roomMinZ), new Vector3(_roomMaxX - _roomMinX, 1f, _roomMaxZ - _roomMinZ)) : null;
            battle.FightInRoom(fieldCamera, standing.GlobalPosition, roomCentre - standing.GlobalPosition, floor);
            // the field's actors include the room's own models: only the player and the script's actors stand aside
            standing.Visible = false;
            hiddenActors.Add(standing);
            foreach (Node3D actor in _scriptActors.Values)
                if (actor.Visible) { actor.Visible = false; hiddenActors.Add(actor); }
        }
        if (fieldPicture is not null && !battle.SkipsBattleTransition) battle.ShatterFrom(fieldPicture, shatterFocus);
        // the battle is a screen of its own: a script that fades the field to black before it (Gob's Hideout's ambush)
        // leaves the field's fade for its own fade back in once the battle is over
        if (_fadeRect is not null) _fadeRect.Visible = false;
        _abortActiveBattleOverlay = () =>
        {
            if (_activeBattleOverlay == battle) _activeBattleOverlay = null;
            if (_fadeRect is not null) _fadeRect.Visible = true;
            foreach (Node3D actor in hiddenActors) if (GodotObject.IsInstanceValid(actor)) actor.Visible = true;
            _launchedBattleFormation = -1;
            _eventHost?.ClearActiveBattle();
            if (GodotObject.IsInstanceValid(battle)) battle.QueueFree();
            if (_ecnLabel is not null) _ecnLabel.Visible = false;
            UpdateCompassHud();
        };
        battle.BattleFinished += outcome =>
        {
            _abortActiveBattleOverlay = null;
            if (_activeBattleOverlay == battle) _activeBattleOverlay = null;
            if (_fadeRect is not null) _fadeRect.Visible = true;
            foreach (Node3D actor in hiddenActors) if (GodotObject.IsInstanceValid(actor)) actor.Visible = true;
            _launchedBattleFormation = -1;
            _eventHost?.ClearActiveBattle();
            if (GodotObject.IsInstanceValid(battle)) battle.QueueFree();
            if (_ecnLabel is not null) _ecnLabel.Visible = false;
            UpdateCompassHud();
            // SCUS_972.03 0x233520..0x233558, 0x232E10..0x232EA4, 0x233CD4, 0x244320:
            // Record Flag[2045]=1, V[108]=99(Victory)|1(Escape/Defeat), V[101]=turns, V[40]++, V[109]=0.
            int turnsElapsed = battle.Battle?.Turn ?? 0;
            _content.World.ApplyRetailBattleOutcome(outcome, turnsElapsed);
            WriteScriptRegister(Wild3World.BattleResultRegister, outcome == Wild3BattleOutcome.Victory ? 99 : 1);
            WriteScriptRegister(Wild3World.BattleResetRegister, 0);
            WriteScriptRegister(Wild3World.BattleTurnsRegister, turnsElapsed);
            WriteScriptRegister(Wild3World.BattleCountRegister, _content.World.ScriptRegisters[Wild3World.BattleCountRegister]);
            if (_content.World.IsGunnerArenaActive)
            {
                // SCUS_972.03 0x00153748 & 0x00276F78..0x00276FCC: preserve party state across consecutive non-final Gunner's Heaven bouts (158..172 excl. 160/163/168).
                int arenaFormation = battle.Battle?.FormationId ?? -1;
                if (outcome != Wild3BattleOutcome.Victory || !Wild3World.IsGunnerArenaCarryoverFormation(arenaFormation))
                    _content.World.RestorePartyForGunnerArenaExit();
                ResumeStageMusicAfterBattle();
                RefreshEcnHud();
                return;
            }
            if (outcome == Wild3BattleOutcome.Defeat)
            {
                _content.World.ClearRetailCountdownOnGameOver();
                WriteScriptRegister(Wild3World.BattleTurnsRegister, 0);
                _content.PendingContinueAfterGameOver = true;
                ReturnToTitle();
                return;
            }
            if (outcome == Wild3BattleOutcome.Escaped && battle.Battle is { LastEnemyEjectedParty: true } && !InOverworld && !string.IsNullOrEmpty(StageName))
            {
                ResumeStageMusicAfterBattle();
                Load(StageName);
                return;
            }
            if (outcome == Wild3BattleOutcome.Victory)
            {
                if (Array.IndexOf(monsterIds, 360) >= 0)
                {
                    _content.World.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                    _content.World.AwardExFileKey(1);
                    PlayEndingMovie();
                    return;
                }
                int prologueIdx = ActivePrologueIndex();
                int[] prologueBoss = prologueIdx switch
                {
                    0 => Wild3World.StoryBossFormation(Wild3StoryBeat.VirginiaPrologue),
                    1 => Wild3World.StoryBossFormation(Wild3StoryBeat.JetPrologue),
                    2 => Wild3World.StoryBossFormation(Wild3StoryBeat.ClivePrologue),
                    3 => Wild3World.StoryBossFormation(Wild3StoryBeat.GallowsPrologue),
                    _ => [],
                };
                bool defeatedPrologueBoss = prologueBoss.Length > 0 && Array.IndexOf(monsterIds, prologueBoss[0]) >= 0;
                if (prologueIdx >= 0 && defeatedPrologueBoss && (_content.World.CompletedPrologues & (1 << prologueIdx)) == 0)
                {
                    _content.World.CompletePrologue(prologueIdx);
                    if (_content.World.CompletedPrologueCount < 4)
                    {
                        ResumeStageMusicAfterBattle();
                        OpenPrologueSelect();
                        return;
                    }
                    // All 4 prologues complete: converge all 4 Drifters on the Runaway Express for the Janus/Dario/Romero finale!
                    if (_content.Catalog is { } cat) _content.World.ConvergeFullParty(cat);
                    Load("d50.bin", 910);
                    StartBattleOverlay(Wild3World.StoryBossFormation(Wild3StoryBeat.TrainHeistJanus));
                    return;
                }
                int[] janusForm = Wild3World.StoryBossFormation(Wild3StoryBeat.TrainHeistJanus);
                if (monsterIds.Length == janusForm.Length && monsterIds.SequenceEqual(janusForm))
                {
                    _content.World.AdvanceStoryBeat(Wild3StoryBeat.Chapter1Filgaia);
                    ResumeStageMusicAfterBattle();
                    if (!InOverworld) ToggleWorldMap();
                    RefreshEcnHud();
                    return;
                }
                int[] bossForm = Wild3World.StoryBossFormation(_content.World.StoryBeat);
                if (monsterIds.Length == bossForm.Length && monsterIds.SequenceEqual(bossForm) && _content.World.StoryBeat < Wild3StoryBeat.FinalBossBeatrice)
                {
                    int prevCh = _content.World.CurrentChapter;
                    _content.World.AdvanceStoryBeat(_content.World.StoryBeat + 1);
                    if (_content.World.CurrentChapter > prevCh && _content.World.CurrentChapter is >= 1 and <= 4)
                    {
                        PlayIntermissionMovie(_content.World.CurrentChapter - 1);
                        return;
                    }
                }
            }
            ResumeStageMusicAfterBattle();
            RefreshEcnHud();
        };
        return battle;
    }

    /// <summary>Shows the picture of the player character the disc holds for the stage.</summary>
    private void ShowPlayerPicture(Wild3PictureSheet? picture)
    {
        _portrait.Texture = null;
        if (picture is not { Sized: true }) return;
        var image = Image.CreateFromData(picture.Width, picture.Height, false, Image.Format.Rgba8, picture.Pixels);
        _portrait.Texture = ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// The changes of stage the retail's own code states: the ones the executable's own code states and the ones
    /// the stage modules' own code state.
    /// </summary>
    private IReadOnlyList<Wild3StageChange> StageChanges(Wild3Interpreter interpreter)
    {
        var changes = new List<Wild3StageChange>();
        if (_content.Executable is { } executable) changes.AddRange(executable.StageChanges);
        foreach (Wild3StageModule stage in interpreter.Stages) changes.AddRange(stage.StageChanges);
        return changes;
    }

    private int _suspendedStageBgmTrack = -1;

    private void ResumeStageMusicAfterBattle()
    {
        // SCUS_972.03 0x00164B30..0x00164B84: clear Flag[2043], honor Flag[2036] suppress, and restore V[110] stage BGM.
        int suspendedTrack = _suspendedStageBgmTrack;
        _suspendedStageBgmTrack = -1;
        int restoreTrack = _content.World.ConsumeStageBgmRestoreAfterBattle();
        if (restoreTrack < 0)
        {
            _audio?.DiscardSuspendedMusic();
            if (_audio is { } a && a.MusicKey == $"bgm:{Wild3BgmArchive.VictoryTrack}")
                a.StopMusic();
            return;
        }
        if (restoreTrack > 0)
        {
            _content.World.UnlockMusicBoxTrack(restoreTrack);
            if (_audio is { MusicSuspended: true } && suspendedTrack == restoreTrack)
            {
                _audio.ResumeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
                _audio.AdvancePresentation();
                return;
            }
            _audio?.DiscardSuspendedMusic();
            if (_audio is not null && _content.LoadBgmTrack(restoreTrack, maxSeconds: 0) is { } stageBgm)
            {
                _audio.PlayMusic(stageBgm, $"bgm:{restoreTrack}", _content.EffectiveBgmVolumeLinear);
                return;
            }
        }
        if (_audio is { MusicSuspended: true })
        {
            _audio.ResumeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
            _audio.AdvancePresentation();
        }
    }

    public override void _ExitTree()
    {
        ClearStagePaletteAnimations();
        if (EndingMovie is { } activeMovie && GodotObject.IsInstanceValid(activeMovie))
            ReleaseMovieAudio(activeMovie);
        if (_audio is { } audio)
        {
            audio.DiscardSuspendedMusic();
            audio.StopMusic();
            for (int ch = 0; ch < 8; ch++) audio.StopSound(ch);
        }
        _bustTextures.Clear();
    }

    /// <summary>Shows the bust a text names with <c>&lt;1D&gt;</c>, read out of the stage's own event image, or none.</summary>
    private void UpdateDialoguePortrait(int bust)
    {
        if (_portraitFrame is null || _portraitRect is null) return;
        Texture2D? texture = null;
        if (bust >= 0 && _eventImage is { } image && !_bustTextures.TryGetValue((image, bust), out texture))
        {
            texture = image.DecodeBust(bust) is { } rgba
                ? ImageTexture.CreateFromImage(Image.CreateFromData(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight, false, Image.Format.Rgba8, rgba))
                : null;
            _bustTextures[(image, bust)] = texture;
        }
        _portraitRect.Texture = texture;
        _portraitFrame.Visible = texture is not null;
        DialogueBust = texture is null ? -1 : bust;
    }

    private readonly Dictionary<(Wild3EventImage, int), Texture2D?> _bustTextures = [];

    /// <summary>How many busts each Drifter has at the front of an event image's Drifter busts.</summary>
    private const int DrifterBusts = 4;

    /// <summary>The bust number the dialogue window shows, or -1 for none.</summary>
    public int DialogueBust { get; private set; } = -1;

    public bool CompassHudVisible => _compassPanel?.Visible == true;

    private void UpdateCompassHud()
    {
        if (_compassPanel is null || _compassLabel is null) return;
        bool overlayActive = ScriptCutsceneActive
            || _scriptHidesFieldDisplay
            || PrologueSelectOpen
            || (_dialoguePanel?.Visible ?? false)
            || (_campPanel?.Visible ?? false)
            || (_shopPanel?.Visible ?? false)
            || (_worldMapPanel?.Visible ?? false)
            || BattleOverlayOpen
            || EndingMoviePlaying;
        _compassPanel.Visible = !overlayActive && !_content.World.CompassOff;
        UpdateFieldCounters(!overlayActive && !InOverworld && _field is not null && _field.Actors.ContainsKey("0"));
        if (overlayActive) return;
        int leaderIdx = ActiveDrifterIndex();
        if (_lastCompassLeader != leaderIdx && _compassPortraitFrame is not null)
        {
            _lastCompassLeader = leaderIdx;
            if (_compassPortraitFrame.GetThemeStylebox("panel") is StyleBoxFlat csb)
                csb.BorderColor = DrifterAccents[leaderIdx % DrifterAccents.Length];
            if (_compassPortraitHolder is not null)
            {
                foreach (Node ch in _compassPortraitHolder.GetChildren()) ch.QueueFree();
                int dIdx = leaderIdx % 4;
                if (_content.LoadDrifterMesh(dIdx) is { } dMesh)
                {
                    Aabb b = dMesh.GetAabb();
                    Vector3 bc = b.GetCenter();
                    float headMinY = b.Position.Y + b.Size.Y * 0.72f;
                    double hx = 0, hz = 0; int hc = 0;
                    for (int si = 0; si < dMesh.GetSurfaceCount(); si++)
                    {
                        Godot.Collections.Array arr = dMesh.SurfaceGetArrays(si);
                        if (arr.Count > (int)Mesh.ArrayType.Vertex && arr[(int)Mesh.ArrayType.Vertex].AsVector3Array() is { } verts)
                            foreach (Vector3 v in verts) if (v.Y >= headMinY) { hx += v.X; hz += v.Z; hc++; }
                    }
                    float cx = hc > 0 ? (float)(hx / hc) : bc.X;
                    float cz = hc > 0 ? (float)(hz / hc) : bc.Z;
                    float sScale = 2.0f / MathF.Max(1f, b.Size.Y);
                    const float yawDeg = 180f;
                    var pivot = new Node3D { RotationDegrees = new Vector3(0f, yawDeg, 0f) };
                    pivot.AddChild(new MeshInstance3D { Mesh = dMesh, Scale = new Vector3(sScale, sScale, sScale), Position = new Vector3(-cx * sScale, -b.Position.Y * sScale, -cz * sScale) });
                    _compassPortraitHolder.AddChild(pivot);
                    if (_compassPortraitViewport?.GetNodeOrNull<Camera3D>("Camera3D") is { } pCam)
                        pCam.LookAtFromPosition(new Vector3(0f, 1.56f, 1.85f), new Vector3(0f, 1.50f, 0f), Vector3.Up);
                }
            }
        }

        float yaw = _field?.Camera is { } cam ? cam.GlobalRotation.Y : 0f;
        float deg = (yaw * (180f / MathF.PI) % 360f + 360f) % 360f;
        string heading = CompassDirs[(int)MathF.Floor((deg + 22.5f) / 45f) % 8];

        if (_compassPanel is not null)
            _compassPanel.Visible = InOverworld && !overlayActive && !_content.World.CompassOff;
        if (InOverworld)
        {
            int found = 0;
            string nearest = "Press [L2] Radar to reveal";
            float bestDist = float.MaxValue;
            Vector3 pPos = _field is not null && _field.Actors.TryGetValue("0", out Node3D? p) ? p.Position : Vector3.Zero;
            for (int li = 0; li < FilgaiaLandmarks.Length; li++)
            {
                if (!_content.World.IsLocationDiscovered(li)) continue;
                found++;
                if (_overworldLandmarksRoot?.GetNodeOrNull<Node3D>($"Landmark_{li}") is { } lm)
                {
                    float d = pPos.DistanceTo(lm.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        Vector3 delta = lm.Position - pPos;
                        float bearDeg = (MathF.Atan2(delta.X, -delta.Z) * (180f / MathF.PI) % 360f + 360f) % 360f;
                        string bearing = CompassDirs[(int)MathF.Floor((bearDeg + 22.5f) / 45f) % 8];
                        nearest = $"{FilgaiaLandmarks[li]} [{bearing} {(int)d}m]";
                    }
                }
            }
            string sonarLine = "";
            if (_content.World.HasSonarKit)
            {
                float bestHiddenDist = float.MaxValue;
                string hiddenBearing = "";
                bool hiddenIsMajorBlip = false;
                (float pWx, float pWz) = SceneToOverworldPs2Position(pPos);
                for (int li = 0; li < FilgaiaLandmarks.Length; li++)
                {
                    if (_content.World.IsLocationDiscovered(li)) continue;
                    if (_overworldLandmarksRoot?.GetNodeOrNull<Node3D>($"Landmark_{li}") is { } hlm)
                    {
                        (float lWx, float lWz) = SceneToOverworldPs2Position(hlm.Position);
                        if (!Wild3World.IsWithinRetailSonarKitRange(pWx, pWz, lWx, lWz)) continue;
                        float d = pPos.DistanceTo(hlm.Position);
                        if (d < bestHiddenDist)
                        {
                            bestHiddenDist = d;
                            hiddenIsMajorBlip = false;
                            Vector3 delta = hlm.Position - pPos;
                            float bearDeg = (MathF.Atan2(delta.X, -delta.Z) * (180f / MathF.PI) % 360f + 360f) % 360f;
                            hiddenBearing = CompassDirs[(int)MathF.Floor((bearDeg + 22.5f) / 45f) % 8];
                        }
                    }
                }
                // SCUS_972.03 0x0025F01C..0x0025F1C0: also scan Stage 0 (outmap.bin) Sonar-eligible actors within 3200 PS2 units.
                if (_eventImage is { } owImg && _eventPoints.Count > 0)
                {
                    foreach (Wild3EventPoint pt in _eventPoints)
                    {
                        if (pt.Entry <= 0 || pt.Entry >= owImg.ActorDefinitions.Count) continue;
                        Wild3StageActorDef def = owImg.ActorDefinitions[pt.Entry];
                        if (!_content.World.IsOverworldActorSonarVisible(def)) continue;
                        if (!Wild3World.IsWithinRetailSonarKitRange(pWx, pWz, pt.X, pt.Z)) continue;
                        float dx = pt.X - pWx;
                        float dz = pt.Z - pWz;
                        float dPs2 = MathF.Sqrt(dx * dx + dz * dz);
                        float dMeters = dPs2 / 68f;
                        if (dMeters < bestHiddenDist)
                        {
                            bestHiddenDist = dMeters;
                            hiddenIsMajorBlip = def.IsSonarMajorBlip;
                            float bearDeg = (MathF.Atan2(dx, dz) * (180f / MathF.PI) % 360f + 360f) % 360f;
                            hiddenBearing = CompassDirs[(int)MathF.Floor((bearDeg + 22.5f) / 45f) % 8];
                        }
                    }
                }
                if (bestHiddenDist < float.MaxValue)
                    sonarLine = hiddenIsMajorBlip
                        ? $"  Sonar: Treasure [{hiddenBearing} {(int)bestHiddenDist}m]"
                        : $"  Sonar: Hidden [{hiddenBearing} {(int)bestHiddenDist}m]";
            }
            string scopeTag = _content.World.HasMapScope ? $"  ({(int)pPos.X},{(int)pPos.Z})" : "";
            string trackerTag = _content.World.HasTracker ? $"  Route:{_content.World.ExploredWorldMapCellCount}" : "";
            string itemScopeTag = _content.World.HasItemScope ? "  [ItemScope]" : "";
            string mountTag = _content.World.ActiveTransport != Wild3Transport.Foot ? $" ({_content.World.ActiveTransport})" : "";
            string mapModeTag = OverworldMapMode switch { 1 => "  [MAP:LOCAL]", 3 => "  [MAP:WORLD]", _ => "" };
            _compassLabel.Text = $"[{heading}] FILGAIA{mountTag}  Landmarks {found}/{FilgaiaLandmarks.Length}{scopeTag}{trackerTag}{itemScopeTag}{mapModeTag}\nNearest: {nearest}{sonarLine}";
        }
        else
        {
            int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
            string leader = _content.World.Party.Count > 0 ? _content.World.Party[idx].Name : "Drifter";
            _compassLabel.Text = $"[{heading}] {leader} [{_content.World.ActiveTool}]\n[O] Chest/Gem  [L1] Tool  [Tri] Camp";
        }
    }

    private static float SampleGroundSurfaceY(Wild3StageMesh? ground, float x, float z, float fallbackY)
    {
        if (ground is null || ground.TriangleCount == 0) return fallbackY;
        bool hit = false;
        float bestY = fallbackY;
        for (int t = 0; t < ground.TriangleCount; t++)
        {
            var a = ground.Corners[ground.Triangles[t * 3]].Place;
            var b = ground.Corners[ground.Triangles[t * 3 + 1]].Place;
            var c = ground.Corners[ground.Triangles[t * 3 + 2]].Place;
            float denom = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(denom) < 1e-4f) continue;
            float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / denom;
            float v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / denom;
            float w = 1f - u - v;
            if (u >= -0.002f && v >= -0.002f && w >= -0.002f)
            {
                float y = u * a.Y + v * b.Y + w * c.Y;
                if (!hit || y > bestY) { bestY = y; hit = true; }
            }
        }
        return hit ? bestY : fallbackY;
    }

    /// <summary>Starts the retail D50 New Runaway Express opening cutscene ("The Sting") leading into the 4-Drifter Prologue Select.</summary>
    private static bool HasDialogueLetters(string text)
    {
        int letters = 0;
        foreach (char c in text) if (char.IsLetter(c)) letters++;
        return letters >= 2;
    }

    private static string CleanRetailEventText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string s = raw.Replace("\\(", "(").Replace("\\)", ")")
            .Replace("072", "Janus").Replace("073", "Dario").Replace("074", "Romero");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=[.!?a-zA-Z\s])0[0-3]\d\d(?=\s|$|\n|@)", "");
        return s.Trim();
    }

    private static string[] SplitRetailEventPages(string raw)
    {
        string cleaned = CleanRetailEventText(raw);
        if (cleaned.Length == 0) return [];
        // a form feed clears the window for the next page; each '@' opens a page under the corner quote, and stays at
        // its head for the page to be drawn so
        string[] parts = System.Text.RegularExpressions.Regex.Split(cleaned, "\f|(?=@)");
        var pages = new List<string>(parts.Length);
        foreach (string part in parts)
        {
            string trimmed = part.Trim();
            if (trimmed.Trim('@').Trim().Length > 0) pages.Add(trimmed);
        }
        return pages.Count > 0 ? pages.ToArray() : [cleaned];
    }

    private void ShowCurrentDialoguePage()
    {
        // a text that turns its own pages holds each one for its own frames; a page with no hold waits for the button
        if (_dialoguePageHolds is { } pageHolds && _dialoguePageIndex < pageHolds.Length)
            _dialogueAutoAdvanceTimer = pageHolds[_dialoguePageIndex] * Ps2FrameSeconds;
        if (_dialogueLabel is null || _dialoguePanel is null) return;
        string page = _dialoguePageIndex >= 0 && _dialoguePageIndex < _dialoguePages.Length ? _dialoguePages[_dialoguePageIndex] : "";
        // The disc breaks its own lines; a speaker's lines open with a corner quote and the lines under it are set in by
        // the quote's width, as the retail window sets them.
        bool spoken = !_windowIsAnnouncement && _activeDialogueSpeaker.Length > 0;
        // a page the disc opens with '@' is set under the corner quote, with a speaker or without: d01's book reads
        // "「Just like birds of passage," in a window of no speaker (676 s); narration has no '@' and no quote
        bool quoted = page.StartsWith('@');
        if (quoted) page = page[1..].TrimStart();
        string wrapped = _content.RetailFont is { } rf ? rf.WrapText(page, spoken ? 400f : 560f, Wild3FontFace.Main24) : page;
        if (quoted && HasDialogueLetters(wrapped)) wrapped = "\u300C" + wrapped.Replace("\n", "\n  ");
        // a notice's later lines hang under the text after its star: the library's notice sets them 17 pixels in
        else if (wrapped.StartsWith('*')) wrapped = wrapped.Replace("\n", "\n" + Runtime.RetailContent.NoticeIndent);
        _dialogueLabel.Text = wrapped;
        _dialogueRevealChars = 0f;
        _dialogueLabel.VisibleCharacters = 0;
        bool show = HasDialogueLetters(wrapped);
        _dialoguePanel.Visible = show;
        if (show) LayoutDialogueWindow();
    }

    /// <summary>
    /// Lays the dialogue layer over the 4:3 picture. A speaker's lines sit in the retail window; an announcement has no
    /// window and no speaker, and its bare white lines sit at the picture's top left, as the retail opening shows them.
    /// </summary>
    private ColorRect? _captionTopBar;

    /// <summary>The black bar over a narration band's scene, measured off the longplay: 41 of the 448 lines.</summary>
    private const float CaptionTopBarHeight = 41f;

    /// <summary>True while the black bar across the top of a narration band is drawn.</summary>
    /// <summary>The mesh a script NPC is drawn with now, or null when the actor has none.</summary>
    public Mesh? ScriptActorMesh(int actorId) =>
        _scriptActors.TryGetValue(actorId, out Node3D? n) && GodotObject.IsInstanceValid(n) ? n.GetNodeOrNull<MeshInstance3D>("NpcMesh")?.Mesh : null;

    /// <summary>A script actor's height scale, or 0 when the actor is not out.</summary>
    public float ScriptActorScale(int actorId) =>
        _scriptActors.TryGetValue(actorId, out Node3D? n) && GodotObject.IsInstanceValid(n) ? n.Scale.Y : 0f;

    /// <summary>The texture a script NPC's first surface is drawn with now, its override included.</summary>
    public Texture2D? ScriptActorTexture(int actorId) =>
        _scriptActors.TryGetValue(actorId, out Node3D? n) && GodotObject.IsInstanceValid(n) && n.GetNodeOrNull<MeshInstance3D>("NpcMesh") is { Mesh: { } m } mi
            ? ((mi.GetSurfaceOverrideMaterial(0) ?? m.SurfaceGetMaterial(0)) as StandardMaterial3D)?.AlbedoTexture
            : null;

    public bool CaptionTopBarVisible => _dialoguePanel is { Visible: true } && _captionTopBar is { Visible: true };

    private void LayoutDialogueWindow()
    {
        if (_dialoguePanel is null || _dialogueLabel is null || !_dialoguePanel.Visible) return;
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
        // the console's 640 by 448 picture fills a 4:3 frame, so its pixels are wider than they are tall
        float frameWidth = vp.Y * 4f / 3f;
        _dialoguePanel.Scale = new Vector2(frameWidth / 640f, vp.Y / 448f);
        _dialoguePanel.Position = new Vector2((vp.X - frameWidth) * 0.5f, 0f);
        bool announcement = _windowIsAnnouncement || (_activeDialogueSpeaker.Length == 0 && !_windowFramed);
        if (_speakerTab is not null && _speakerLabel is not null)
        {
            // the tab fits the speaker's name, with the slant of its right edge after it
            float right = 34f + _speakerLabel.GetMinimumSize().X + 6f;
            _speakerTab.Polygon = [new(26f, 293f), new(26f, 267f), new(right, 267f), new(right + 16f, 283f), new(right + 16f, 293f)];
            if (_speakerTabRim is not null) { _speakerTabRim.Points = [new(25f, 291f), new(25f, 266f), new(right + 0.5f, 266f), new(right + 17f, 282.5f), new(right + 17f, 291f)]; _speakerTabRim.Visible = _speakerTab.Visible; }
            if (_speakerTabUnderline is not null) { _speakerTabUnderline.Points = [new(26f, 285f), new(right + 16f, 285f)]; _speakerTabUnderline.Visible = _speakerTab.Visible; }
        }
        if (_dialogueWindow is not null) _dialogueWindow.Visible = !announcement;
        _dialogueLabel.Position = announcement ? _announcementTextAt ?? AnnouncementTextAt : DialogueTextAt;
        // a notice window's lines are 26 apart: the library's notice's three lines start at 49, 75 and 100
        _dialogueLabel.AddThemeConstantOverride("line_spacing", announcement && _announcementTextAt is not null ? 2 : 3);
        _dialogueLabel.Size = announcement ? new Vector2(600f, 200f) : new Vector2(420f, 124f);
        _dialogueLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _dialogueLabel.VerticalAlignment = VerticalAlignment.Top;
        Rect2? box = announcement ? _captionBox : null;
        if (box is { } caption)
        {
            if (_captionFill is null)
            {
                _captionFill = new ColorRect { Name = "CaptionBox", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
                _dialoguePanel.AddChild(_captionFill);
                _dialoguePanel.MoveChild(_captionFill, 0);
            }
            _captionFill.Position = caption.Position;
            _captionFill.Size = caption.Size;
            // a band across the foot of the screen comes with a black bar across its top: in the longplay Boot Hill's
            // narration shows the scene between line 41 and its band, and the bar goes with the band
            bool band = caption.Position.X <= 0f && caption.Size.X >= 640f && caption.End.Y >= 440f;
            if (_captionTopBar is null)
            {
                _captionTopBar = new ColorRect { Name = "CaptionTopBar", Color = Colors.Black, Size = new Vector2(640f, CaptionTopBarHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
                _dialoguePanel.AddChild(_captionTopBar);
                _dialoguePanel.MoveChild(_captionTopBar, 0);
            }
            _captionTopBar.Visible = band;
            // and the band's black runs on to the foot of the screen
            if (band) _captionFill.Size = new Vector2(640f, 448f - caption.Position.Y);
            _dialogueLabel.Position = caption.Position;
            _dialogueLabel.Size = caption.Size;
            _dialogueLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _dialogueLabel.VerticalAlignment = VerticalAlignment.Center;
        }
        if (_captionFill is not null) _captionFill.Visible = box is not null;
        if (_captionTopBar is not null && box is null) _captionTopBar.Visible = false;
        _dialogueLabel.AddThemeColorOverride("font_color", announcement ? Colors.White : DialogueInk);
        if (announcement)
        {
            _dialogueLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.8f));
            _dialogueLabel.AddThemeConstantOverride("shadow_offset_x", 1);
            _dialogueLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        }
        else
        {
            // the retail lines carry a soft dark shadow down and to the right
            _dialogueLabel.AddThemeColorOverride("font_shadow_color", new Color(DialogueInk, 0.45f));
            _dialogueLabel.AddThemeConstantOverride("shadow_offset_x", 1);
            _dialogueLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        }
    }

    /// <summary>
    /// The retail Character Selection, laid out in the console's 640 by 448 pixels over the scene it opens in: the
    /// "Character Selection" lettering at the top (picture 32 of slice 910: "Character" in rows 0 to 39, "Selection" in
    /// rows 49 to 87, drawn side by side from (144, 10)), and one tan window at the foot naming the chosen Drifter and
    /// their difficulty.
    /// </summary>
    private void BuildPrologueSelectOverlay(FontFile? font)
    {
        _prologuePanel = new Control
        {
            Name = "CharacterSelection",
            Visible = false,
            Size = new Vector2(640f, 448f),
            ZIndex = 10,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        // the longplay's window is Enter Name's, 592 by 58 from (24, 374), its line set in the 24-pixel face at full size
        _prologuePanel.AddChild(TanWindow(new Rect2(24f, 374f, 592f, 58f)));
        _prologueLabel = NameLabel("", new Vector2(24f, 384f), new Vector2(592f, 44f), 24);
        _prologuePanel.AddChild(_prologueLabel);
        AddChild(_prologuePanel);
    }

    /// <summary>Puts the "Character Selection" lettering of the slice the selection opens in at the top.</summary>
    private void ShowCharacterSelectionHeading()
    {
        if (_prologuePanel is null || _prologuePanel.HasNode("Heading")) return;
        // D50's last slice, the cargo car the selection opens in, carries the lettering as its picture 32
        if (_content.LoadSlicePictures(910) is not { Count: > 32 } pictures || !pictures[32].Sized) return;
        var sheet = ImageTexture.CreateFromImage(Image.CreateFromData(pictures[32].Width, pictures[32].Height, false, Image.Format.Rgba8, pictures[32].Pixels));
        var heading = new Control { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Ignore };
        heading.AddChild(new TextureRect
        {
            Texture = new AtlasTexture { Atlas = sheet, Region = new Rect2(0f, 0f, 175f, 40f) },
            Position = new Vector2(144f, 10f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        heading.AddChild(new TextureRect
        {
            Texture = new AtlasTexture { Atlas = sheet, Region = new Rect2(0f, 49f, 163f, 39f) },
            Position = new Vector2(333f, 10f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        _prologuePanel.AddChild(heading);
    }

    /// <summary>Opens the retail 4-Drifter Prologue Select overlay.</summary>
    public void OpenPrologueSelect()
    {
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        if (_prologuePanel is null) return;
        SelectedPrologueIndex = Math.Clamp(_content.World.NextUncompletedPrologue(), 0, 3);
        _prologueTaken = false;
        ShowPrologueSelectParts(true);
        _prologuePanel.Visible = true;
        ShowCharacterSelectionHeading();
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        RefreshPrologueSelect();
        UpdateCompassHud();
    }

    public int SelectPrologueIndex(int delta)
    {
        SelectedPrologueIndex = ((SelectedPrologueIndex + delta) % 4 + 4) % 4;
        if (_prologueSelectByScript) WriteScriptRegister(9, SelectedPrologueIndex);
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshPrologueSelect();
        return SelectedPrologueIndex;
    }

    private void RefreshPrologueSelect()
    {
        if (_prologueLabel is null || _prologuePanel is null) return;
        LayOverPicture(_prologuePanel);
        int stars = PrologueDifficulty[SelectedPrologueIndex];
        _prologueLabel.Text = $"{ResolveRetailPrologueTitle(SelectedPrologueIndex)}: Difficulty {new string('\u2605', stars)}{new string('\u2606', 3 - stars)}";
    }

    /// <summary>Starts the selected Drifter's solo prologue dungeon (D01 Virginia, D04 Jet, D02 Clive, D03 Gallows).</summary>
    public string ConfirmPrologueSelection()
    {
        int choice = Math.Clamp(SelectedPrologueIndex, 0, 3);
        string stage = PrologueStages[choice];
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        if (_prologueSelectByScript && ScriptCutsceneActive)
        {
            // the script takes the choice from here
            _prologueSelectByScript = false;
            if (_content.Catalog is { } soloCatalog)
                _content.World.SetPrologueSoloParty(soloCatalog, choice);
            ShowPrologueSelectParts(false);
            _prologueTaken = true;
            WriteScriptRegister(9, choice);
            WriteScriptRegister(8, 0);
            return stage;
        }
        _prologueSelectByScript = false;
        if (_content.Catalog is { } catalog)
            _content.World.SetPrologueSoloParty(catalog, choice);
        _content.World.MapSlice = -1;
        if (_content.Interpreter is { } interp)
        {
            for (int i = 0; i < interp.Stages.Count; i++)
            {
                if (string.Equals(interp.Stages[i].Name, stage, StringComparison.OrdinalIgnoreCase))
                {
                    _content.World.StageModule = i;
                    break;
                }
            }
        }
        if (_prologuePanel is not null) _prologuePanel.Visible = false;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        if (_field is not null) _field.SetCameraScriptMode(false);
        Load(stage, null);
        SyncFieldAvatarAppearance();
        UpdateCompassHud();
        return stage;
    }

    // the stage's own warp into the room it opens in, when the room came from its scripts: the player stands where it says
    private Wild3EventWarp? _firstOwnWarp;

    private int ResolveFirstOwnMapSlice(Wild3EventImage image, int stageIndex, int sliceCount)
    {
        var probeVm = new Wild3EventVm(null);
        var probeHost = new Wild3Host(_content.World, null, null, null, ["0"], [], _content.Catalog, _content.LoadMonsterStats, null);
        int limit = image.EventEntries.Count;
        int fallbackSlice = -1;
        var seen = new HashSet<int>();
        for (int ev = 0; ev < limit; ev++)
        {
            ScriptMachine m = probeVm.Create(probeHost, 256, 2048);
            probeVm.Start(m, image, ev, StageName);
            for (int step = 0; step < 20; step++)
            {
                m.Run();
                if (probeVm.PendingWarp is { } w
                    && w.MapSlice >= 0 && w.MapSlice < sliceCount
                    && (w.StageModule < 0 || w.StageModule == stageIndex)
                    && seen.Add(w.MapSlice))
                {
                    if (fallbackSlice < 0) fallbackSlice = w.MapSlice;
                    if (_map is not null)
                    {
                        foreach (Wild3StageModel sm in _map.StageModels(_map.Slices[w.MapSlice]))
                        {
                            if (!sm.IsStaticRoom) continue;
                            int tris = 0;
                            foreach (Wild3StageModelPart p in sm.Parts) if (!p.IsAdditive) tris += p.Mesh.TriangleCount;
                            if (tris >= 40)
                            {
                                _firstOwnWarp = w;
                                return w.MapSlice;
                            }
                        }
                    }
                    break;
                }
                if (m.Status == ScriptStatus.Waiting) probeVm.ClearWait();
                else break;
            }
        }
        return fallbackSlice;
    }

    private bool _hasSafeFieldPosition;
    /// <summary>Last safe walkable ground position saved for retail pit/water fall respawn (<c>SCUS_972.03 0x00668DA4..0x00668DAC</c>).</summary>
    public Vector3 LastSafeFieldPosition { get; private set; }
    /// <summary>Most recent field fall event kind (<c>0</c>=none, <c>1</c>=ledge drop landing, <c>2</c>=pit fall respawn <c>0x4000</c>/<c>0x0800</c>, <c>3</c>=water/quicksand sink respawn <c>0x2000</c>/<c>0x0400</c>).</summary>
    public int LastFieldFallKind { get; private set; }
    /// <summary>Most recent retail field fall/land SFX ID (<c>0x4008</c> fall or <c>0x4020</c> ledge landing, <c>SCUS_972.03 0x00132C54 / 0x00132E6C</c>).</summary>
    public int LastFieldFallSfxId { get; private set; }
    /// <summary>Total pit/water fall respawns triggered in the current slice.</summary>
    public int LastFieldFallRespawnCount { get; private set; }

    private bool TriggerFieldFallRespawn(bool isWater, out Vector3 respawnPos)
    {
        LastFieldFallKind = isWater ? 3 : 2;
        LastFieldFallSfxId = Wild3Executable.FieldFallSfxId;
        LastFieldFallRespawnCount++;
        PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldFallSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
        if (IsCarryingCrate) ClearCarriedCrateState();
        // SCUS_972.03 0x00133368 / 0x00133518: pit/water respawn dispatches Common Event 2004 (0x7D4) after restoring 0x00668DA4.
        _content.World.TriggerRetailCommonEvent(Wild3World.RetailPitFallEventId, StageSlice);
        respawnPos = _hasSafeFieldPosition ? LastSafeFieldPosition : new Vector3(_roomSpawnX, _roomFloorY, _roomSpawnZ);
        return true;
    }

    private bool TryDetectDynamicFallHazardActor(float godotX, float godotY, float godotZ, out bool isWater)
    {
        isWater = false;
        if (_eventImage is not { } image || _eventPoints.Count == 0) return false;
        float ps2X = godotX, ps2Y = -godotY, ps2Z = -godotZ;
        foreach (Wild3EventPoint pt in _eventPoints)
        {
            if (pt.Entry <= 0 || pt.Entry >= image.ActorDefinitions.Count) continue;
            Wild3StageActorDef def = image.ActorDefinitions[pt.Entry];
            if (!def.IsRetailPitFallActor && !def.IsRetailWaterSinkActor) continue;
            Wild3ResolvedStageActorState st = def.ResolveRetailActorState(
                pt, flag => flag >= 0 && flag < _content.World.ValueCount ? _content.World[flag] : 0);
            if (!st.Visible || st.HalfX == 0 || st.HalfZ == 0) continue;
            float cx = st.X + pt.OffsetX;
            float cz = st.Z + pt.OffsetZ;
            if (MathF.Abs(ps2X - cx) <= MathF.Abs(st.HalfX) && MathF.Abs(ps2Z - cz) <= MathF.Abs(st.HalfZ)
                && MathF.Abs(ps2Y - (st.Y + pt.OffsetY)) <= MathF.Max(60f, MathF.Abs(st.Height) + 34f))
            {
                isWater = def.IsRetailWaterSinkActor && !def.IsRetailPitFallActor;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Resolves an indoor/town field step against the active slice's retail <c>"215"</c> vertical walls
    /// (<c>0x0003</c>), non-walkable Sea-of-Sand hazards (<c>0x0040</c>), pit/water fall hazards (<c>0x4000</c>/<c>0x2000</c>
    /// and dynamic <c>0x0800</c>/<c>0x0400</c> actors, <c>SCUS_972.03 0x00132C30..0x00133520</c>), and ledge drops, sliding cleanly along X or Z.
    /// </summary>
    private bool TryConsumeGaleCrestAirGlide(float x, float y, float z, out Vector3 resolved)
    {
        // SCUS_972.03 0x0013C2AC..0x0013C30C & 0x0013C564..0x0013C724: active Galecrest (#1) glides over pits, water,
        // and floor gaps at current elevation for up to 8 off-ground steps (0x00664666 < 8) without saving hazard ground.
        if (!GaleCrestActive)
        {
            resolved = default;
            return false;
        }
        _galecrestAirFrames++;
        if (_galecrestAirFrames > RetailGaleCrestMaxAirFrames)
        {
            _galecrestTimer = 0f;
            _galecrestAirFrames = 0;
            resolved = default;
            return false;
        }
        resolved = new Vector3(x, y, z);
        return true;
    }

    public bool TryResolveRoomStep(Vector3 from, Vector3 target, out Vector3 resolved)
    {
        float curY = from.Y;
        // Record safe ground checkpoint whenever starting on a non-hazard walkable surface (SCUS_972.03 0x00668DA4).
        if (TrySampleRoomFloorSurface(from.X, from.Z, curY, out float fromY, out Wild3StageSurfaceSample fromSample)
            && !fromSample.IsFallRespawnHazard && !fromSample.Blocked)
        {
            LastSafeFieldPosition = new Vector3(from.X, fromY, from.Z);
            _hasSafeFieldPosition = true;
        }
        else if (!_hasSafeFieldPosition)
        {
            LastSafeFieldPosition = from;
            _hasSafeFieldPosition = true;
        }

        if (!Wild3StageField.IsStepBlockedByWall(ActiveSliceCollisionCells, from.X, from.Z, target.X, target.Z, curY))
        {
            if (TryDetectDynamicFallHazardActor(target.X, curY, target.Z, out bool dynWater))
            {
                if (TryConsumeGaleCrestAirGlide(target.X, curY, target.Z, out resolved)) return true;
                return TriggerFieldFallRespawn(dynWater, out resolved);
            }

            if (TrySampleRoomFloorSurface(target.X, target.Z, curY, out float fy, out Wild3StageSurfaceSample directSample))
            {
                if (directSample.IsFallRespawnHazard)
                {
                    if (TryConsumeGaleCrestAirGlide(target.X, curY, target.Z, out resolved)) return true;
                    return TriggerFieldFallRespawn(directSample.IsWaterSinkSurface, out resolved);
                }
                _galecrestAirFrames = 0; // SCUS_972.03 0x0013C738: solid ground resets Galecrest off-ground counter
                resolved = new Vector3(target.X, fy, target.Z);
                LastSafeFieldPosition = resolved;
                _hasSafeFieldPosition = true;
                return true;
            }
            if (!directSample.Blocked && ActiveSliceCollisionCells.Count > 0)
            {
                // SCUS_972.03 0x0013C640..0x0013C648 -> 0x00132C30..0x00132E7C: step off a ledge to a lower floor or pit/water plane.
                Wild3StageSurfaceSample drop = Wild3StageField.SampleCollisionDropBelow(ActiveSliceCollisionCells, target.X, target.Z, curY);
                if (drop.Hit)
                {
                    if (drop.IsFallRespawnHazard)
                    {
                        if (TryConsumeGaleCrestAirGlide(target.X, curY, target.Z, out resolved)) return true;
                        return TriggerFieldFallRespawn(drop.IsWaterSinkSurface, out resolved);
                    }
                    if (TryConsumeGaleCrestAirGlide(target.X, curY, target.Z, out resolved)) return true;
                    resolved = new Vector3(target.X, drop.FloorY, target.Z);
                    LastSafeFieldPosition = resolved;
                    _hasSafeFieldPosition = true;
                    LastFieldFallKind = 1;
                    LastFieldFallSfxId = Wild3Executable.FieldLandSfxId;
                    PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldFallSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                    PlaySfxClip(_content.ResolveRetailSfxClip(Wild3Executable.FieldLandSfxId, _eventImage, _stagePrimarySfxBank, _stageSecondarySfxBank));
                    return true;
                }
                if (TryConsumeGaleCrestAirGlide(target.X, curY, target.Z, out resolved)) return true;
            }
        }
        if (!Wild3StageField.IsStepBlockedByWall(ActiveSliceCollisionCells, from.X, from.Z, target.X, from.Z, curY)
            && TrySampleRoomFloorSurface(target.X, from.Z, curY, out float fxY, out Wild3StageSurfaceSample fxSample)
            && !fxSample.IsFallRespawnHazard)
        {
            resolved = new Vector3(target.X, fxY, from.Z);
            LastSafeFieldPosition = resolved;
            _hasSafeFieldPosition = true;
            return true;
        }
        if (!Wild3StageField.IsStepBlockedByWall(ActiveSliceCollisionCells, from.X, from.Z, from.X, target.Z, curY)
            && TrySampleRoomFloorSurface(from.X, target.Z, curY, out float fzY, out Wild3StageSurfaceSample fzSample)
            && !fzSample.IsFallRespawnHazard)
        {
            resolved = new Vector3(from.X, fzY, target.Z);
            LastSafeFieldPosition = resolved;
            _hasSafeFieldPosition = true;
            return true;
        }
        resolved = from;
        return false;
    }

    private bool TrySampleRoomFloorY(float x, float z, float refY, out float floorY) =>
        TrySampleRoomFloorSurface(x, z, refY, out floorY, out _);

    private bool TrySampleRoomFloorSurface(float x, float z, float refY, out float floorY, out Wild3StageSurfaceSample surface)
    {
        floorY = refY;
        surface = Wild3StageSurfaceSample.Miss;
        if (ActiveSliceCollisionCells.Count > 0)
        {
            Wild3StageSurfaceSample colHit = Wild3StageField.SampleCollisionCells(ActiveSliceCollisionCells, x, z, refY, maxDeltaY: 34f);
            surface = colHit;
            if (colHit.Hit)
            {
                floorY = colHit.FloorY;
                return true;
            }
            if (colHit.Blocked)
                return false;
        }
        if (_roomFloorTris.Count == 0) return true;
        float bestDiff = float.MaxValue;
        bool found = false;
        for (int i = 0; i < _roomFloorTris.Count; i++)
        {
            var (a, b, c) = _roomFloorTris[i];
            float minX = MathF.Min(a.X, MathF.Min(b.X, c.X)) - 1f;
            float maxX = MathF.Max(a.X, MathF.Max(b.X, c.X)) + 1f;
            if (x < minX || x > maxX) continue;
            float minZ = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - 1f;
            float maxZ = MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) + 1f;
            if (z < minZ || z > maxZ) continue;
            float denom = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(denom) < 1e-4f) continue;
            float w1 = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / denom;
            float w2 = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / denom;
            float w3 = 1f - w1 - w2;
            if (w1 < -0.05f || w2 < -0.05f || w3 < -0.05f) continue;
            float y = w1 * a.Y + w2 * b.Y + w3 * c.Y;
            float diff = MathF.Abs(y - refY);
            if (diff <= 34f && diff < bestDiff)
            {
                bestDiff = diff;
                floorY = y;
                found = true;
            }
        }
        return found;
    }
}
