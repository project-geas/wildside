// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Wol.Engine;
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
    private PanelContainer? _dialoguePanel;
    private Polygon2D? _dialogueTailOutline;
    private Polygon2D? _dialogueTail;
    private string _activeDialogueSpeaker = "";
    private Label? _speakerLabel;
    private ColorRect? _speakerDivider;
    private Label? _dialogueLabel;
    private Label? _dialoguePromptLabel;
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
    private Node3D? _stagePropsRoot;
    private Node3D? _stageChestNode;
    private Node3D? _stageChestLid;
    private Node3D? _saveGemNode;
    private MeshInstance3D? _saveGemCrystal;
    private int _stageChestId = -1;
    private float _saveGemAnimTime;
    private float _transportAnimTime;
    private float _walkAnimTime;
    private float _toolAnimTimer;
    private StandardMaterial3D? _softShadowMat;
    private ArrayMesh? _retailChestBaseMesh;
    private ArrayMesh? _retailChestLidMesh;

    private StandardMaterial3D GetSoftShadowMaterial()
    {
        if (_softShadowMat is not null) return _softShadowMat;
        var grad = new Gradient();
        grad.Offsets = [0.0f, 0.48f, 1.0f];
        grad.Colors = [new Color(0.02f, 0.02f, 0.04f, 0.48f), new Color(0.02f, 0.02f, 0.04f, 0.22f), new Color(0.02f, 0.02f, 0.04f, 0.0f)];
        var tex = new GradientTexture2D
        {
            Gradient = grad,
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
        };
        _softShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        return _softShadowMat;
    }

    private ArrayMesh? BuildRetailMapPropMesh(int sliceIndex, int modelIndex)
    {
        if (_map is null || sliceIndex < 0 || sliceIndex >= _map.Slices.Count) return null;
        Wild3MapSlice sl = _map.Slices[sliceIndex];
        IReadOnlyList<Wild3StageModel> sms = _map.StageModels(sl);
        if (modelIndex < 0 || modelIndex >= sms.Count) return null;
        Wild3StageModel sm = sms[modelIndex];
        if (sm.Parts.Count == 0) return null;
        var texMap = new Dictionary<int, ImageTexture>();
        foreach (Wild3StageTexture st in _map.DecodeStageTexturesByIndex(sliceIndex))
        {
            var img = Image.CreateFromData(st.Width, st.Height, false, Image.Format.Rgba8, st.RgbaPixels);
            texMap[st.Index] = ImageTexture.CreateFromImage(img);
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
                Vector3 v0 = new(c0.Place.X, -c0.Place.Y, c0.Place.Z);
                Vector3 v1 = new(c1.Place.X, -c1.Place.Y, c1.Place.Z);
                Vector3 v2 = new(c2.Place.X, -c2.Place.Y, c2.Place.Z);
                Vector3 n = (v2 - v0).Cross(v1 - v0);
                n = n.LengthSquared() > 1e-6f ? n.Normalized() : Vector3.Up;
                for (int c = 0; c < 3; c++)
                {
                    int pci = c > 0 ? (3 - c) : c;
                    Wild3StageMesh.Corner pt = prop.Corners[prop.Triangles[t * 3 + pci]];
                    int vi = t * 3 + c;
                    verts[vi] = new Vector3(pt.Place.X, -pt.Place.Y, pt.Place.Z);
                    norms[vi] = n;
                    uvs[vi] = new Vector2(pt.Texture.X, pt.Texture.Y);
                    cols[vi] = new Color(
                        Math.Clamp(pt.Colour.X / 128f, 0.45f, 1.35f),
                        Math.Clamp(pt.Colour.Y / 128f, 0.45f, 1.35f),
                        Math.Clamp(pt.Colour.Z / 128f, 0.45f, 1.35f),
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
                VertexColorUseAsAlbedo = true,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 0.72f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
            if (texMap.TryGetValue(part.TextureIndex, out ImageTexture? it)) mat.AlbedoTexture = it;
            am.SurfaceSetMaterial(surfIdx++, mat);
        }
        return surfIdx > 0 ? am : null;
    }
    private float _stageFadeAlpha;
    private Label? _ecnLabel;
    private PanelContainer? _encounterBanner;
    private Label? _encounterBannerLabel;
    private PanelContainer? _worldMapPanel;
    private Label? _worldMapLabel;
    private ProgressBar? _worldMapDiscoveryBar;
    private ProgressBar? _worldMapCompletionBar;
    private int _worldMapSelection;
    public bool WorldMapOpen => _worldMapPanel is { Visible: true };
    public bool InOverworld { get; private set; }
    private Node3D? _overworldLandmarksRoot;
    public int VisibleOverworldLandmarks { get; private set; }
    private PanelContainer? _chapterCard;
    private Label? _chapterCardHeading;
    private Label? _chapterCardLabel;
    private float _chapterCardTimer;
    public bool ChapterCardVisible => _chapterCard is { Visible: true };

    private PanelContainer? _choicePanel;
    private Label? _choiceQuestionLabel;
    private ColorRect? _choiceDivider;
    private VBoxContainer? _choiceOptionsBox;
    private Font? _choiceFont;
    private string _choiceQuestion = "";
    private string[] _choiceOptions = [];
    private int _selectedChoice;
    public bool ChoicePromptOpen => _choicePanel is { Visible: true };
    public int LastConfirmedChoice { get; private set; } = -1;
    private Wild3SfxBank? _stageSfxBank;
    private string _campStatus = "";
    private int _nextEventIndex = 1;
    private float _dialogueRevealChars;
    private string[] _dialoguePages = [];
    private int _dialoguePageIndex;
    private string _toolFeedback = "";
    private float _toolFeedbackTimer;
    private MeshInstance3D? _toolEffect3D;
    private Wild3Tool _toolEffectKind;
    private float _acceleratorTimer;

    /// <summary>True while Jet's Accelerator field tool speed burst is active.</summary>
    public bool AcceleratorActive => _acceleratorTimer > 0f;
    private int _launchedBattleFormation = -1;
    private Scenes.Battle.BattleScene? _activeBattleOverlay;
    public bool BattleOverlayOpen => _activeBattleOverlay is not null && GodotObject.IsInstanceValid(_activeBattleOverlay);
    public MoviePlayer? EndingMovie { get; private set; }
    public bool EndingMoviePlaying => EndingMovie is not null && GodotObject.IsInstanceValid(EndingMovie);
    private float _stepAccumulator;
    private bool _encounterWarningActive;
    private bool _isDynamicVehicleStage;
    private float _dynamicWalkMinX = -630f, _dynamicWalkMaxX = 630f;
    private bool _hasStaticRoomBounds;
    private float _roomMinX, _roomMaxX, _roomMinZ, _roomMaxZ, _roomMaxY, _roomFloorY, _roomSpawnX, _roomSpawnZ;
    private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _roomFloorTris = new();
    private readonly List<(float X0, float X1, float Y0, float Y1, float Z0, float Z1)> _roomLosBlockers = new();
    private bool _suppressEventWarp;
    private bool _openingCutsceneActive;
    private int _openingCutsceneStep;
    private static readonly int[] D50OpeningEvents = [3, 4, 5, 6, 7];
    private Vector3? _cutsceneMoveGoal;
    private float _cutsceneTargetYaw;
    private bool _cutsceneSeated;
    private float _openingExteriorTimer;
    private float _arkLidOpenTarget;
    private Vector3? _tonyMoveGoal;
    private readonly Vector3?[] _standoffMoveGoals = new Vector3?[4];
    private PanelContainer? _prologuePanel;
    private Label? _prologueLabel;
    private readonly PanelContainer[] _prologueCards = new PanelContainer[4];
    private readonly TextureRect[] _prologuePortraits = new TextureRect[4];
    private readonly Label[] _prologueNames = new Label[4];
    public bool OpeningCutsceneActive => _openingCutsceneActive;
    public bool PrologueSelectOpen => _prologuePanel?.Visible ?? false;
    public int SelectedPrologueIndex { get; private set; }
    private static readonly (string Drifter, string ShortName, string Subtitle, string Stage, string Gear)[] PrologueChoices =
    [
        ("Virginia Maxwell",  "Virginia", "Gob's Hideout",       "d01.bin", "Rapier Ex / 93R & Tindercrest"),
        ("Jet Enduro",        "Jet",      "Doomed to Obscurity", "d04.bin", "Airget-lamh B/V2 & Boomerang"),
        ("Clive Winslett",    "Clive",    "Den of Miasma",       "d02.bin", "Gungnir HAG35 & Bombs"),
        ("Gallows Carradine", "Gallows",  "Fallen Sanctuary",    "d03.bin", "Coyote M17F & Freezer"),
    ];
    private Vector3? _lastPlayerPos;
    private float _encounterWarningTimer;
    private int _campPage;
    private int _campSaveSlot;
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

    /// <summary>True when the interactive Town Shop overlay is open.</summary>
    public bool ShopOpen => _shopPanel is { Visible: true };

    /// <summary>True when a field random encounter warning (!) is active and can be cancelled with ECN.</summary>
    public bool EncounterWarningActive => _encounterWarningActive;
    private Wild3EventVm? _eventVm;
    private ScriptMachine? _eventMachine;
    private Wild3Host? _eventHost;
    private Wild3EventImage? _eventImage;
    private int _waitFrames;
    private int _shownMessageCount;
    private int _playedSoundCount;
    private AudioStreamPlayer? _bgmPlayer;
    private AudioStreamPlayer? _sfxPlayer;
    private PanelContainer? _campPanel;
    private Label? _campLabel;
    private readonly PanelContainer[] _campCards = new PanelContainer[4];
    private readonly TextureRect[] _campCardPortraits = new TextureRect[4];
    private readonly Label[] _campCardLabels = new Label[4];
    private readonly ProgressBar[] _campCardHpBars = new ProgressBar[4];

    /// <summary>Whether the in-game Camp Menu overlay is currently open.</summary>
    public bool CampMenuOpen => _campPanel?.Visible == true;
    private ColorRect? _fadeRect;

    /// <summary>The live 36-opcode event VM running on this stage.</summary>
    public Wild3EventVm? EventVm => _eventVm;

    /// <summary>The host recording and forwarding live event VM requests.</summary>
    public Wild3Host? EventHost => _eventHost;

    /// <summary>The current status of the live event script machine.</summary>
    public ScriptStatus EventStatus => _eventMachine?.Status ?? ScriptStatus.Idle;

    /// <summary>The currently displayed retail dialogue message, or empty when none is open.</summary>
    public string ActiveDialogue => _dialogueLabel?.Visible == true ? _dialogueLabel.Text : "";

    /// <summary>The engine's field the stage runs in.</summary>
    public FieldScene Field => _field;

    /// <summary>The stage the screen shows, when the disc holds it.</summary>
    public Wild3StageModule? Stage { get; private set; }

    /// <summary>The stage's name, as the disc spells it.</summary>
    public string StageName => Stage?.Name ?? "";

    /// <summary>The stage's title, as the disc's executable words it: "001 World Map", "T01 Little Rock".</summary>
    public string StageTitle { get; private set; } = "";

    /// <summary>
    /// The tag the disc's map uses for this stage: "001" for the world map, "213" for the thirteenth event scene.
    /// </summary>
    public string StageTag { get; private set; } = "";

    /// <summary>The map slice the stage stands in, or -1 when the retail's own code does not say.</summary>
    public int StageSlice { get; private set; } = -1;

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
            if ((string.Equals(initialStage, "d50.bin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(initialStage, "d05.bin", StringComparison.OrdinalIgnoreCase))
                && _content.World.ValueCount > 500 && _content.World[500] == 0)
            {
                StartD50OpeningCutscene();
            }
            else
            {
                Load(initialStage, savedSlice);
            }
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
    public void Load(string stage, int? overrideSlice = null)
    {
        _notice.Text = "";
        _program.Text = "";
        _stageFadeAlpha = 0.75f;
        if (_fadeRect is not null) _fadeRect.Color = new Color(0f, 0f, 0f, _stageFadeAlpha);
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_campPanel is not null) _campPanel.Visible = false;
        if (_shopPanel is not null) _shopPanel.Visible = false;
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        _toolFeedback = "";
        _toolFeedbackTimer = 0f;
        RefreshEcnHud();
        _lastPlayerPos = null;
        InOverworld = overrideSlice == 0;
        VisibleOverworldLandmarks = 0;
        if (_overworldLandmarksRoot is not null && GodotObject.IsInstanceValid(_overworldLandmarksRoot))
        {
            _overworldLandmarksRoot.QueueFree();
            _overworldLandmarksRoot = null;
        }
        StageTitle = "";
        StageTag = "";
        StageSlice = -1;
        AreaCells = 0;
        FieldMesh = null;
        AreaMeshes = [];
        AreaProps = [];
        AreaPropPlacements = [];
        StageField = null;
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
        switch (Stage.Name.ToLowerInvariant())
        {
            case "d01.bin": _content.World.ActiveLeaderIndex = 0; ShowChapterTitleCard("VIRGINIA'S PROLOGUE", "Gob's Hideout"); break;
            case "d02.bin": _content.World.ActiveLeaderIndex = 2; ShowChapterTitleCard("CLIVE'S PROLOGUE", "Den of Miasma"); break;
            case "d03.bin": _content.World.ActiveLeaderIndex = 3; ShowChapterTitleCard("GALLOWS' PROLOGUE", "Fallen Sanctuary"); break;
            case "d04.bin": _content.World.ActiveLeaderIndex = 1; ShowChapterTitleCard("JET'S PROLOGUE", "Doomed to Obscurity"); break;
            case "d05.bin": _content.World.ActiveLeaderIndex = 0; ShowChapterTitleCard("OPENING - FATEFUL ENCOUNTER", "Runaway Express"); break;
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
        if (StageSlice < 0 && _map is not null)
            StageSlice = ResolveFirstOwnMapSlice(interpreter.EventData.ImageAt(Stage.Index), Stage.Index, _map.Slices.Count);

        // The stage's own area: the cells and the numbers the disc's map holds for it.
        Wild3MapSlice? area = null;
        if (_map is { } map && StageSlice >= 0 && StageSlice < map.Slices.Count)
        {
            area = map.Slices[StageSlice];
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
            IReadOnlyList<Wild3StageTexture> ranked = _map.DecodeStageTextures(StageSlice, 1);
            if (ranked.Count > 0 && fieldTextures.ContainsKey($"stage_tex_{ranked[0].Index}"))
                groundTexKey = $"stage_tex_{ranked[0].Index}";
            else
                foreach (Variant k in fieldTextures.Keys) { groundTexKey = k.AsString(); break; }
        }
        if (stageField is { } ground && ground.Mesh is { } mesh && mesh.TriangleCount > 0)
        {
            // The walk surface names the ground's corners and the triangles that join them.
            var corners = new Godot.Collections.Array();
            foreach (Wild3StageMesh.Corner corner in mesh.Corners)
                corners.Add(new Godot.Collections.Array { corner.Place.X, corner.Place.Y, corner.Place.Z });
            var triangles = new Godot.Collections.Array();
            for (int triangle = 0; triangle < mesh.TriangleCount; triangle++)
                triangles.Add(new Godot.Collections.Dictionary
                {
                    ["vertices"] = new Godot.Collections.Array
                    {
                        mesh.Triangles[triangle * 3],
                        mesh.Triangles[triangle * 3 + 1],
                        mesh.Triangles[triangle * 3 + 2],
                    },
                });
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
                        if (c.Place.Z < minZ) minZ = c.Place.Z;
                        if (c.Place.Z > maxZ) maxZ = c.Place.Z;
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
                                    Vector3 fv0 = new(fc0.Place.X, -fc0.Place.Y, fc0.Place.Z);
                                    Vector3 fv1 = new(fc1.Place.X, -fc1.Place.Y, fc1.Place.Z);
                                    Vector3 fv2 = new(fc2.Place.X, -fc2.Place.Y, fc2.Place.Z);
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
                    if (spanX > 5000f && !placedTerrain)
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
                                if (c.Place.Z < pMinZ) pMinZ = c.Place.Z;
                                if (c.Place.Z > pMaxZ) pMaxZ = c.Place.Z;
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
                        posX = -(minX + maxX) * 0.5f;
                        posY = -(carRoofY + railTopY);
                        posZ = -railCenterZ;
                        placedTerrain = true;
                        _isDynamicVehicleStage = true;
                    }
                    else if (sm.Parts.Count >= 4 && spanX >= 300f && spanX <= 2500f && spanY > 300f && spanY <= 360f && !placedLocomotive)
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
                    else if (sm.Parts.Count >= 4 && spanX >= 300f && spanX <= 2500f && spanY >= 100f && spanY <= 300f && placedDynamicCars < 4)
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
                foreach (Wild3StageModelPart part in sm.Parts)
                {
                    if (part.IsAdditive) continue;
                    Wild3StageMesh prop = part.Mesh;
                    if (prop.TriangleCount <= 0) continue;
                    var pVerts = new Godot.Collections.Array();
                    var pUvs = new Godot.Collections.Array();
                    var pCols = new Godot.Collections.Array();
                    for (int t = 0; t < prop.TriangleCount; t++)
                    {
                        Wild3StageMesh.Corner c0 = prop.Corners[prop.Triangles[t * 3]];
                        Wild3StageMesh.Corner c1 = prop.Corners[prop.Triangles[t * 3 + 1]];
                        Wild3StageMesh.Corner c2 = prop.Corners[prop.Triangles[t * 3 + 2]];
                        Vector3 v0 = new(c0.Place.X, -c0.Place.Y, c0.Place.Z);
                        Vector3 v1 = new(c1.Place.X, -c1.Place.Y, c1.Place.Z);
                        Vector3 v2 = new(c2.Place.X, -c2.Place.Y, c2.Place.Z);
                        Vector3 pfn = (v1 - v0).Cross(v2 - v0);
                        float pax = MathF.Abs(pfn.X), pay = MathF.Abs(pfn.Y), paz = MathF.Abs(pfn.Z);
                        // Ensure horizontal roofs/floors always have upward (+Y) normals so sunlight illuminates them.
                        bool flip = (pay >= pax && pay >= paz) ? (pfn.Y < 0f) : true;
                        for (int c = 0; c < 3; c++)
                        {
                            int pci = flip && c > 0 ? (3 - c) : c;
                            Wild3StageMesh.Corner pt = prop.Corners[prop.Triangles[t * 3 + pci]];
                            float vx = flipYaw180 ? -pt.Place.X : pt.Place.X;
                            float vz = flipYaw180 ? -pt.Place.Z : pt.Place.Z;
                            pVerts.Add(new Godot.Collections.Array { vx + posX, -pt.Place.Y + posY, vz + posZ });
                            pUvs.Add(new Godot.Collections.Array { pt.Texture.X, pt.Texture.Y });
                            pCols.Add(new Godot.Collections.Array
                            {
                                Math.Clamp(pt.Colour.X / 128f, 0.38f, 1.35f),
                                Math.Clamp(pt.Colour.Y / 128f, 0.38f, 1.35f),
                                Math.Clamp(pt.Colour.Z / 128f, 0.38f, 1.35f),
                                1f,
                            });
                        }
                    }
                    string texKey = $"stage_tex_{part.TextureIndex}";
                    if (!fieldTextures.ContainsKey(texKey)) texKey = groundTexKey;
                    groups.Add(new Godot.Collections.Dictionary
                    {
                        ["vertices"] = pVerts,
                        ["uv"] = pUvs,
                        ["colors"] = pCols,
                        ["texture"] = texKey,
                    });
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
                    Vector3 e1 = new(c1.Place.X - c0.Place.X, c1.Place.Y - c0.Place.Y, c1.Place.Z - c0.Place.Z);
                    Vector3 e2 = new(c2.Place.X - c0.Place.X, c2.Place.Y - c0.Place.Y, c2.Place.Z - c0.Place.Z);
                    Vector3 fn = e1.Cross(e2);
                    float ax = MathF.Abs(fn.X), ay = MathF.Abs(fn.Y), az = MathF.Abs(fn.Z);
                    bool flipWinding = (ay >= ax && ay >= az) && fn.Y < 0f;
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int ci = flipWinding && corner > 0 ? (3 - corner) : corner;
                        Wild3StageMesh.Corner point = mesh.Corners[mesh.Triangles[triangle * 3 + ci]];
                        vertices.Add(new Godot.Collections.Array { point.Place.X, point.Place.Y, point.Place.Z });
                        if (meshHasUvs)
                            texture.Add(new Godot.Collections.Array { point.Texture.X, point.Texture.Y });
                        else
                        {
                            float u = (ay >= ax && ay >= az) ? point.Place.X / 64f : (ax >= az ? point.Place.Z / 64f : point.Place.X / 64f);
                            float v = (ay >= ax && ay >= az) ? point.Place.Z / 64f : -point.Place.Y / 64f;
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
                    ["position"] = new Godot.Collections.Array { stand.X, stand.Y, stand.Z },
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
            if (_isDynamicVehicleStage)
                _field.SetCameraGeometry(205f, 52f, MathF.PI + 0.62f, 11f);
            else if (_hasStaticRoomBounds)
                _field.SetCameraGeometry(Math.Clamp((_roomMaxZ - _roomMinZ) * 0.45f, 126f, 148f), 58f, -0.28f, 32f);
            else if (isTownStage)
                _field.SetCameraGeometry(155f, 42f, 0.45f, 34f);
            else
                _field.SetCameraGeometry(115f, 44f, 0.35f, 34f);
            if (_field.Camera is { } stageCam)
                stageCam.Far = 25000f;
            Vector3 standPos = GroundPlayerInStaticRoom(_field.Actors["0"].Position);

            Vector3 initialEye = standPos + _field.CameraOffset + new Vector3(0f, _hasStaticRoomBounds ? 28f : 0f, 0f);
            if (_hasStaticRoomBounds && _roomMaxZ > _roomMinZ + 40f)
                initialEye.Z = Math.Clamp(initialEye.Z, _roomMinZ + 12f, _roomMaxZ - 12f);
            Vector3 initialTarget = standPos + new Vector3(0f, (_isDynamicVehicleStage || _hasStaticRoomBounds) ? 56f : 0.5f, 0f);
            _field.SetCameraView(initialEye, initialTarget);
            if (_field.Camera is { } initialCam && initialEye.DistanceSquaredTo(initialTarget) > 0.0001f)
                initialCam.LookAtFromPosition(initialEye, initialTarget, Vector3.Up);
            _field.ControlEnabled = false;
            _field.EventControlledInput = true;
            _field.FollowCamera("0");
            _field.PrepareDirectionalLight("stage");
            _field.SetDirectionalLight("stage", new Color(1.0f, 0.94f, 0.84f), new Vector3(-0.4f, -1f, -0.6f));
            _field.SetAmbientLight(new Color(0.45f, 0.42f, 0.46f));
            ApplyStageVisuals();
            SpawnStageFieldProps3D(stageField?.Mesh);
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
        _stageSfxBank = _content.LoadStageSfxBank(Stage.Index);
        _nextEventIndex = 1;
        var eventVm = new Wild3EventVm(_content.World, catalog: _content.Catalog);
        eventVm.OnStageHook = HandleStageHook;
        ScriptOpcodeScan eventScan = eventVm.ScanAll(interpreter.EventData);
        int implemented = eventScan.Usages.Count(usage => usage.Implemented);
        Vector3 preEventPos = _field.Actors.TryGetValue("0", out Node3D? preP) ? preP.Position : Vector3.Zero;
        _program.Text = $"Wild Arms 3 event VM: {eventImage.EventEntries.Count} event scripts in this stage, "
            + $"{implemented}/{eventScan.Usages.Count} used opcodes implemented ({Wild3EventVm.OpcodeCount} total). "
            + RunStageEvent(eventVm, eventImage, Stage.Name);
        if (_hasStaticRoomBounds && _field.Actors.TryGetValue("0", out Node3D? postP)
            && postP.Position.DistanceSquaredTo(preEventPos) > 1f)
        {
            Vector3 groundedPost = GroundPlayerInStaticRoom(postP.Position);
            Vector3 postEye = groundedPost + _field.CameraOffset;
            Vector3 postTarget = groundedPost + new Vector3(0f, 30f, 0f);
            _field.SetCameraView(postEye, postTarget);
            if (_field.Camera is { } postCam && postEye.DistanceSquaredTo(postTarget) > 0.0001f)
                postCam.LookAtFromPosition(postEye, postTarget, Vector3.Up);
            SpawnStageFieldProps3D(stageField?.Mesh);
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
        bool camBlocked = false;
        if (hasFloor)
        {
            float rx0 = standPos.X - 14f, rx1 = standPos.X + 14f;
            float ry0 = snappedY + 14f, ry1 = snappedY + 64f;
            float rz0 = standPos.Z + 10f, rz1 = standPos.Z + 86f;
            float bx0 = standPos.X - 8f, bx1 = standPos.X + 8f;
            float by0 = snappedY + 4f, by1 = snappedY + 32f;
            float bz0 = standPos.Z - 6f, bz1 = standPos.Z + 10f;
            for (int bi = 0; bi < _roomLosBlockers.Count; bi++)
            {
                var b = _roomLosBlockers[bi];
                if ((b.X1 >= rx0 && b.X0 <= rx1 && b.Y1 >= ry0 && b.Y0 <= ry1 && b.Z1 >= rz0 && b.Z0 <= rz1)
                    || (b.X1 >= bx0 && b.X0 <= bx1 && b.Y1 >= by0 && b.Y0 <= by1 && b.Z1 >= bz0 && b.Z0 <= bz1))
                {
                    camBlocked = true;
                    break;
                }
            }
        }
        if (outOfRoom || !hasFloor || camBlocked)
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
        BgColor = new Color(0.06f, 0.11f, 0.24f, 0.92f),
        BorderColor = new Color(0.88f, 0.74f, 0.36f, 0.95f),
        BorderWidthLeft = 2,
        BorderWidthTop = 2,
        BorderWidthRight = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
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
            stageEnv.FogEnabled = _isDynamicVehicleStage;
            if (_isDynamicVehicleStage)
            {
                stageEnv.FogMode = Godot.Environment.FogModeEnum.Exponential;
                stageEnv.FogLightColor = new Color(0.74f, 0.42f, 0.24f);
                stageEnv.FogLightEnergy = 0.9f;
                stageEnv.FogDensity = 0.00018f;
                stageEnv.FogSkyAffect = 0.25f;
            }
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
        stageSun.Visible = !InOverworld;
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
        stageFill.Visible = !InOverworld;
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
            var excl = new Node3D { Name = "EncounterExclamation", Visible = false };
            var exclMat = CreateEmissiveMaterial(new Color(1.0f, 0.96f, 0.72f), new Color(1.0f, 0.92f, 0.40f), 1.6f);
            excl.AddChild(new MeshInstance3D
            {
                Name = "Stem",
                Mesh = new CapsuleMesh { Radius = 2.4f, Height = 16f },
                Position = new Vector3(0f, 76f, 0f),
                MaterialOverride = exclMat,
            });
            excl.AddChild(new MeshInstance3D
            {
                Name = "Dot",
                Mesh = new SphereMesh { Radius = 2.6f },
                Position = new Vector3(0f, 64f, 0f),
                MaterialOverride = exclMat,
            });
            avatar.AddChild(excl);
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
                        target.ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel;
                        target.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert;
                        target.VertexColorUseAsAlbedo = true;
                        target.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                        target.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                        target.AlphaScissorThreshold = 0.25f;
                        target.TextureRepeat = true;
                        target.AlbedoColor = new Color(1.08f, 1.08f, 1.08f);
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

        _dialogueTailOutline = new Polygon2D
        {
            Visible = false,
            Color = new Color(0.14f, 0.10f, 0.08f, 0.96f),
            ZIndex = 9,
        };
        AddChild(_dialogueTailOutline);
        _dialogueTail = new Polygon2D
        {
            Visible = false,
            Color = new Color(0.97f, 0.94f, 0.87f, 0.97f),
            ZIndex = 11,
        };
        AddChild(_dialogueTail);

        _dialoguePanel = new PanelContainer
        {
            Visible = false,
            ZIndex = 10,
            Position = new Vector2(360f, 40f),
            CustomMinimumSize = new Vector2(360f, 88f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _dialoguePanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.97f, 0.94f, 0.87f, 0.97f),
            BorderColor = new Color(0.14f, 0.10f, 0.08f, 0.96f),
            BorderWidthLeft = 3,
            BorderWidthTop = 3,
            BorderWidthRight = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
            ContentMarginLeft = 18,
            ContentMarginTop = 12,
            ContentMarginRight = 18,
            ContentMarginBottom = 10,
            ShadowColor = new Color(0f, 0f, 0f, 0.42f),
            ShadowSize = 6,
            ShadowOffset = new Vector2(3f, 4f),
        });
        var dlgRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        dlgRow.AddThemeConstantOverride("separation", 12);

        _portraitFrame = new PanelContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(80f, 80f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _portraitFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.12f, 0.24f, 0.95f),
            BorderColor = new Color(0.95f, 0.78f, 0.34f, 0.95f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        });
        var portraitStack = new Control { CustomMinimumSize = new Vector2(72f, 72f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _portraitRect = new TextureRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        portraitStack.AddChild(_portraitRect);
        _portraitInitial = new Label
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Modulate = new Color(1f, 0.92f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_portraitInitial, font, 13);
        _portraitInitial.AddThemeColorOverride("font_shadow_color", Colors.Black);
        _portraitInitial.AddThemeConstantOverride("shadow_offset_x", 1);
        _portraitInitial.AddThemeConstantOverride("shadow_offset_y", 1);
        portraitStack.AddChild(_portraitInitial);
        _portraitFrame.AddChild(portraitStack);
        dlgRow.AddChild(_portraitFrame);

        var dlgBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _speakerLabel = new Label
        {
            Visible = false,
            Modulate = new Color(0.68f, 0.22f, 0.10f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_speakerLabel, font, 17);
        dlgBox.AddChild(_speakerLabel);

        _speakerDivider = new ColorRect
        {
            Visible = false,
            Color = new Color(0.68f, 0.56f, 0.42f, 0.65f),
            CustomMinimumSize = new Vector2(0f, 2f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        dlgBox.AddChild(_speakerDivider);

        _dialogueLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            Modulate = new Color(0.11f, 0.09f, 0.07f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_dialogueLabel, font, 18);
        dlgBox.AddChild(_dialogueLabel);

        _dialoguePromptLabel = new Label
        {
            Text = "[Circle] Next >>",
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = new Color(0.46f, 0.34f, 0.20f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_dialoguePromptLabel, font, 13);
        dlgBox.AddChild(_dialoguePromptLabel);
        dlgRow.AddChild(dlgBox);
        _dialoguePanel.AddChild(dlgRow);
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
            BgColor = new Color(0.06f, 0.08f, 0.16f, 0.95f),
            BorderColor = new Color(0.95f, 0.42f, 0.52f),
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
            Modulate = new Color(0.95f, 0.90f, 0.68f),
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

        _campPanel = CreateWindowPanel(0.08f, 0.08f, 0.92f, 0.88f);
        var campVBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        campVBox.AddThemeConstantOverride("separation", 8);
        var portraitStrip = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 74) };
        portraitStrip.AddThemeConstantOverride("separation", 8);
        for (int i = 0; i < 4; i++)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var cardStyle = CreateWindowStyle();
            cardStyle.BorderColor = DrifterAccents[i];
            cardStyle.ContentMarginLeft = 8;
            cardStyle.ContentMarginRight = 8;
            cardStyle.ContentMarginTop = 6;
            cardStyle.ContentMarginBottom = 6;
            card.AddThemeStyleboxOverride("panel", cardStyle);
            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 8);
            var pRect = new TextureRect
            {
                CustomMinimumSize = new Vector2(54, 54),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            };
            var infoBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var pLabel = new Label { HorizontalAlignment = HorizontalAlignment.Left };
            ApplyFont(pLabel, font, 14);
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
            infoBox.AddChild(pLabel);
            infoBox.AddChild(hpBar);
            hbox.AddChild(pRect);
            hbox.AddChild(infoBox);
            card.AddChild(hbox);
            portraitStrip.AddChild(card);
            _campCards[i] = card;
            _campCardPortraits[i] = pRect;
            _campCardLabels[i] = pLabel;
            _campCardHpBars[i] = hpBar;
        }
        campVBox.AddChild(portraitStrip);
        _campLabel = CreateOverlayLabel(font, 16);
        campVBox.AddChild(_campLabel);
        _campPanel.AddChild(campVBox);
        AddChild(_campPanel);

        _shopPanel = CreateWindowPanel(0.10f, 0.10f, 0.90f, 0.86f);
        _shopLabel = CreateOverlayLabel(font, 17);
        _shopPanel.AddChild(_shopLabel);
        AddChild(_shopPanel);

        _encounterBanner = CreateWindowPanel(0.26f, 0.055f, 0.74f, 0.135f, ignoreMouse: true);
        _encounterBannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = new Color(1f, 0.94f, 0.48f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_encounterBannerLabel, font, 22);
        _encounterBanner.AddChild(_encounterBannerLabel);
        AddChild(_encounterBanner);

        _worldMapPanel = CreateWindowPanel(0.08f, 0.10f, 0.92f, 0.84f);
        var wmVBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        wmVBox.AddThemeConstantOverride("separation", 8);
        var wmBarRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        wmBarRow.AddThemeConstantOverride("separation", 8);
        static StyleBoxFlat MakeWmBarBg() => new()
        {
            BgColor = new Color(0.10f, 0.11f, 0.18f),
            BorderColor = new Color(0.56f, 0.48f, 0.28f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        };
        var discTag = new Label { Text = "RADAR", Modulate = new Color(1f, 0.88f, 0.36f) };
        ApplyFont(discTag, font, 14);
        _worldMapDiscoveryBar = new ProgressBar { CustomMinimumSize = new Vector2(120, 14), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MaxValue = FilgaiaLandmarks.Length, Value = 0, ShowPercentage = false };
        _worldMapDiscoveryBar.AddThemeStyleboxOverride("background", MakeWmBarBg());
        _worldMapDiscoveryBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.95f, 0.78f, 0.24f) });
        var compTag = new Label { Text = "FILGAIA", Modulate = new Color(0.45f, 0.94f, 0.62f) };
        ApplyFont(compTag, font, 14);
        _worldMapCompletionBar = new ProgressBar { CustomMinimumSize = new Vector2(120, 14), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MaxValue = 100, Value = 0, ShowPercentage = false };
        _worldMapCompletionBar.AddThemeStyleboxOverride("background", MakeWmBarBg());
        _worldMapCompletionBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.26f, 0.86f, 0.48f) });
        wmBarRow.AddChild(discTag);
        wmBarRow.AddChild(_worldMapDiscoveryBar);
        wmBarRow.AddChild(compTag);
        wmBarRow.AddChild(_worldMapCompletionBar);
        wmVBox.AddChild(wmBarRow);
        _worldMapLabel = CreateOverlayLabel(font, 16);
        wmVBox.AddChild(_worldMapLabel);
        _worldMapPanel.AddChild(wmVBox);
        AddChild(_worldMapPanel);

        _chapterCard = CreateWindowPanel(0.24f, 0.020f, 0.76f, 0.125f, ignoreMouse: true);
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

        _choiceFont = font;
        _choicePanel = CreateWindowPanel(0.56f, 0.55f, 0.95f, 0.82f);
        var choiceBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        choiceBox.AddThemeConstantOverride("separation", 6);

        _choiceQuestionLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1.0f, 0.88f, 0.42f),
        };
        ApplyFont(_choiceQuestionLabel, font, 18);
        choiceBox.AddChild(_choiceQuestionLabel);

        _choiceDivider = new ColorRect
        {
            Color = new Color(0.95f, 0.78f, 0.34f, 0.75f),
            CustomMinimumSize = new Vector2(0f, 2f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        choiceBox.AddChild(_choiceDivider);

        _choiceOptionsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _choiceOptionsBox.AddThemeConstantOverride("separation", 4);
        choiceBox.AddChild(_choiceOptionsBox);

        var choiceHint = new Label
        {
            Text = "[U/D] Choose   [Circle] Confirm",
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = new Color(0.82f, 0.90f, 1.0f),
        };
        ApplyFont(choiceHint, font, 13);
        choiceBox.AddChild(choiceHint);

        _choicePanel.AddChild(choiceBox);
        AddChild(_choicePanel);

        _puzzlePanel = CreateWindowPanel(0.20f, 0.14f, 0.80f, 0.82f);
        _puzzleLabel = CreateOverlayLabel(font, 17);
        _puzzlePanel.AddChild(_puzzleLabel);
        AddChild(_puzzlePanel);
    }

    private static readonly Color[] DrifterAccents =
    [
        new(0.95f, 0.42f, 0.52f), new(0.96f, 0.72f, 0.28f),
        new(0.45f, 0.72f, 0.96f), new(0.38f, 0.88f, 0.62f),
    ];
    private static readonly string[] ShopNames = ["General Store", "Black Market", "Gear Shop", "Remedy Shop"];
    private static readonly string[] CampTabNames = ["1:STATUS", "2:ARM & MEDIUMS", "3:GARDEN & QUESTS", "4:SYSTEM & SAVE"];
    private static readonly string[] CompassDirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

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

    /// <summary>Opens an interactive retail dialogue choice box (e.g. Yes / No or branch options).</summary>
    public void OpenChoicePrompt(string question, params string[] options)
    {
        if (_choicePanel is null || options.Length == 0) return;
        _choiceQuestion = question;
        _choiceOptions = options;
        _selectedChoice = 0;
        LastConfirmedChoice = -1;
        _choicePanel.Visible = true;
        RefreshChoicePrompt();
    }

    public int SelectChoice(int delta)
    {
        if (_choiceOptions.Length == 0) return 0;
        _selectedChoice = ((_selectedChoice + delta) % _choiceOptions.Length + _choiceOptions.Length) % _choiceOptions.Length;
        RefreshChoicePrompt();
        return _selectedChoice;
    }

    public int ConfirmChoice()
    {
        if (!ChoicePromptOpen) return -1;
        LastConfirmedChoice = _selectedChoice;
        if (_choicePanel is not null) _choicePanel.Visible = false;
        if (_eventMachine is { Variables.Count: > 0 }) _eventMachine.Variables[0] = LastConfirmedChoice;
        return LastConfirmedChoice;
    }

    private void RefreshChoicePrompt()
    {
        if (_choiceOptionsBox is null) return;
        bool hasQ = _choiceQuestion.Length > 0;
        if (_choiceQuestionLabel is not null)
        {
            _choiceQuestionLabel.Visible = hasQ;
            _choiceQuestionLabel.Text = _choiceQuestion;
        }
        if (_choiceDivider is not null) _choiceDivider.Visible = hasQ;
        foreach (Node child in _choiceOptionsBox.GetChildren())
            child.QueueFree();
        for (int i = 0; i < _choiceOptions.Length; i++)
        {
            bool selected = i == _selectedChoice;
            var opt = new Label
            {
                Text = (selected ? ">> " : "   ") + _choiceOptions[i],
                Modulate = selected ? new Color(1.0f, 0.92f, 0.45f) : new Color(0.90f, 0.92f, 0.98f),
            };
            ApplyFont(opt, _choiceFont, 17);
            _choiceOptionsBox.AddChild(opt);
        }
    }

    private void RefreshEcnHud()
    {
        UpdateCompassHud();
        if (_ecnLabel is null) return;
        int idx = _content.World.ActiveLeaderIndex;
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        string ride = _content.World.ActiveTransport != Wild3Transport.Foot ? $" ({_content.World.ActiveTransport})" : "";
        int ecnFilled = Math.Clamp(_content.World.EncounterGauge, 0, 10);
        string ecnBar = "[" + new string('*', ecnFilled) + new string('-', 10 - ecnFilled) + "]";
        Wild3EncounterTier ecnTier = _content.World.EvaluateEncounterTier();
        string baseHud = $"ECN {ecnBar} {ecnFilled}/10  Migrant Lv{_content.World.MigrantLevel}{ride}";
        string extra = _encounterWarningActive ? "" : _toolFeedback;
        _ecnLabel.Text = extra.Length > 0 ? $"{baseHud}\n{extra}" : baseHud;
        if (_encounterBanner is not null && _encounterBannerLabel is not null)
        {
            _encounterBanner.Visible = _encounterWarningActive;
            if (_encounterWarningActive)
            {
                if (_chapterCard is not null) _chapterCard.Visible = false;
                Color tierColor = ecnTier switch
                {
                    Wild3EncounterTier.GreenFree => new Color(0.32f, 0.96f, 0.48f),
                    Wild3EncounterTier.WhiteCancellable => new Color(1f, 0.94f, 0.48f),
                    _ => new Color(1f, 0.36f, 0.28f),
                };
                _encounterBannerLabel.Text = ecnTier switch
                {
                    Wild3EncounterTier.GreenFree => $"[!] GREEN ENCOUNTER!   [Circle] FREE Cancel (Migrant Lv{_content.World.MigrantLevel})",
                    Wild3EncounterTier.WhiteCancellable => $"[!] ENCOUNTER!   [Circle] Cancel (ECN {ecnFilled}/10)",
                    _ => "[!] RED ENCOUNTER!   (ECN Empty - Engage!)",
                };
                _encounterBannerLabel.Modulate = tierColor;
                StyleBoxFlat bannerStyle = CreateWindowStyle();
                bannerStyle.BorderColor = tierColor;
                _encounterBanner.AddThemeStyleboxOverride("panel", bannerStyle);
            }
        }
        if (_field.Actors.TryGetValue("0", out Node3D? pNode)
            && pNode.GetNodeOrNull<Node3D>("DrifterAvatar/EncounterExclamation") is { } exclNode)
        {
            exclNode.Visible = _encounterWarningActive;
            if (_encounterWarningActive && exclNode.GetNodeOrNull<MeshInstance3D>("Stem")?.MaterialOverride is StandardMaterial3D em)
            {
                em.AlbedoColor = ecnTier == Wild3EncounterTier.GreenFree ? new Color(0.28f, 0.98f, 0.48f) : ecnTier == Wild3EncounterTier.WhiteCancellable ? new Color(1.0f, 0.96f, 0.72f) : new Color(1.0f, 0.24f, 0.20f);
                em.Emission = ecnTier == Wild3EncounterTier.GreenFree ? new Color(0.22f, 0.95f, 0.42f) : ecnTier == Wild3EncounterTier.WhiteCancellable ? new Color(1.0f, 0.92f, 0.40f) : new Color(1.0f, 0.20f, 0.16f);
            }
        }
    }

    /// <summary>Cancels an encounter using <see cref="Wild3World.TryCancelEncounter"/> (FREE on Green, -1 ECN on White, fails on Red).</summary>
    public bool TryCancelEncounter()
    {
        if (!_content.World.TryCancelEncounter()) return false;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        _stepAccumulator = 0f;
        RefreshEcnHud();
        return true;
    }

    /// <summary>Accumulates field movement distance; raises the retail [!] encounter warning once threshold is reached.</summary>
    public bool RecordFieldStep(float distance, float threshold = 120f)
    {
        if (distance <= 0f) return _encounterWarningActive;
        _stepAccumulator += distance;
        _content.World.TotalSteps += (long)Math.Max(1f, distance);
        if (_stepAccumulator >= threshold)
        {
            _stepAccumulator = 0f;
            _encounterWarningActive = true;
            _encounterWarningTimer = 2.5f;
            RefreshEcnHud();
        }
        return _encounterWarningActive;
    }

    /// <summary>Cycles the active field lead character (and thus their signature Tool).</summary>
    public int CycleFieldLeader(int delta)
    {
        int leader = _content.World.CycleLeader(delta);
        SyncFieldAvatarAppearance();
        RefreshEcnHud();
        return leader;
    }

    private int ActiveDrifterIndex()
    {
        if (_content.World.Party.Count == 0) return 0;
        int li = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
        return _content.World.Party[li].Name switch
        {
            "Jet" => 1,
            "Clive" => 2,
            "Gallows" => 3,
            _ => 0,
        };
    }

    private void SyncFieldAvatarAppearance()
    {
        if (!_field.Actors.TryGetValue("0", out Node3D? playerNode)) return;
        if (playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is not { } avatar) return;
        int idx = ActiveDrifterIndex();
        foreach (Node child in playerNode.GetChildren())
            if (child is Node3D n3 && child.Name != "DrifterAvatar" && child.Name != "FieldTransportMount3D" && child.Name != "FieldToolEffect3D")
                n3.Visible = false;
        if (avatar.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } mi
            && _content.LoadDrifterMesh(idx) is { } drifterMesh)
        {
            mi.Mesh = null;
            mi.Mesh = drifterMesh;
            Aabb bounds = drifterMesh.GetAabb();
            float sc = InOverworld ? 0.50f : 1.0f;
            Vector3 center = bounds.Position + bounds.Size * 0.5f;
            mi.Scale = new Vector3(sc, sc, sc);
            mi.Position = new Vector3(-center.X * sc, -bounds.Position.Y * sc, -center.Z * sc);
        }
        SyncFieldTransportVisual();
    }

    private void SyncFieldTransportVisual()
    {
        if (!_field.Actors.TryGetValue("0", out Node3D? playerNode)) return;
        if (playerNode.GetNodeOrNull<Node3D>("FieldTransportMount3D") is { } oldMount) oldMount.QueueFree();
        Wild3Transport mode = _content.World.ActiveTransport;
        if (mode == Wild3Transport.Lombardia)
            _field.SetCameraGeometry(390f, 38f, 0f, 52f);
        else if (mode == Wild3Transport.Sandcraft)
            _field.SetCameraGeometry(345f, 41f, 0f, 48f);
        else if (!InOverworld && _isDynamicVehicleStage)
            _field.SetCameraGeometry(205f, 52f, MathF.PI + 0.62f, 11f);
        else if (!InOverworld && _hasStaticRoomBounds)
            _field.SetCameraGeometry(Math.Clamp((_roomMaxZ - _roomMinZ) * 0.42f, 102f, 108f), 64f, 0.0f, (_roomMaxY - _roomFloorY) > 260f ? 20f : 16f);
        else if (!InOverworld && StageName.StartsWith("t", StringComparison.OrdinalIgnoreCase))
            _field.SetCameraGeometry(155f, 42f, 0.45f, 34f);
        else if (!InOverworld)
            _field.SetCameraGeometry(115f, 44f, 0.35f, 34f);
        else
            _field.SetCameraGeometry(310f, 44f, 0f, 45f);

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
                mount.AddChild(new MeshInstance3D
                {
                    Name = "RiggedMountMesh",
                    Mesh = hm,
                    Scale = new Vector3(hs, hs, hs),
                    Position = new Vector3(-hb.GetCenter().X * hs, -hb.Position.Y * hs, -hb.GetCenter().Z * hs),
                });
                playerNode.AddChild(mount);
                return;
            }
            var bodyMat = CreateCelMaterial(new Color(0.58f, 0.34f, 0.18f), 0.35f);
            var maneMat = CreateCelMaterial(new Color(0.22f, 0.14f, 0.10f), 0.25f);
            var hoofMat = CreateCelMaterial(new Color(0.14f, 0.11f, 0.10f), 0.40f);
            mount.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 5.4f, Height = 23f }, Position = new Vector3(0f, 10.5f, 0f), RotationDegrees = new Vector3(90f, 0f, 0f), MaterialOverride = bodyMat });
            mount.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 2.6f, BottomRadius = 4.0f, Height = 11.5f }, Position = new Vector3(0f, 16f, -9.5f), RotationDegrees = new Vector3(-28f, 0f, 0f), MaterialOverride = bodyMat });
            mount.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 2.3f, Height = 8.0f }, Position = new Vector3(0f, 20.2f, -14f), RotationDegrees = new Vector3(68f, 0f, 0f), MaterialOverride = bodyMat });
            mount.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 1.3f, Height = 9.2f }, Position = new Vector3(0f, 17.2f, -7.6f), RotationDegrees = new Vector3(-28f, 0f, 0f), MaterialOverride = maneMat });
            mount.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.0f, BottomRadius = 1.6f, Height = 9.0f }, Position = new Vector3(0f, 8.5f, 12.8f), RotationDegrees = new Vector3(20f, 0f, 0f), MaterialOverride = maneMat });
            foreach (float lx in new[] { -3.4f, 3.4f })
                foreach (float lz in new[] { -7.6f, 7.6f })
                {
                    mount.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.5f, BottomRadius = 1.05f, Height = 8.2f }, Position = new Vector3(lx, 4.6f, lz), MaterialOverride = bodyMat });
                    mount.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.1f, BottomRadius = 1.25f, Height = 1.4f }, Position = new Vector3(lx, 0.7f, lz), MaterialOverride = hoofMat });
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
        _toolEffectKind = tool;
        (Mesh mesh, Color col, Vector3 pos) = tool switch
        {
            Wild3Tool.Tindercrest => ((Mesh)new SphereMesh { Radius = 7f }, new Color(1.0f, 0.52f, 0.14f), new Vector3(0f, 16f, -24f)),
            Wild3Tool.Boomerang => (new TorusMesh { InnerRadius = 5f, OuterRadius = 8f }, new Color(0.28f, 0.88f, 1.0f), new Vector3(0f, 16f, -26f)),
            Wild3Tool.Bombs => (new SphereMesh { Radius = 7.5f }, new Color(0.95f, 0.22f, 0.20f), new Vector3(0f, 10f, -22f)),
            Wild3Tool.Freezer => (new PrismMesh { Size = new Vector3(12f, 18f, 12f) }, new Color(0.55f, 0.90f, 1.0f), new Vector3(0f, 16f, -24f)),
            Wild3Tool.GaleCrest => (new TorusMesh { InnerRadius = 7f, OuterRadius = 11f }, new Color(0.32f, 0.96f, 0.58f), new Vector3(0f, 16f, -26f)),
            Wild3Tool.ChangeCrest => (new PrismMesh { Size = new Vector3(10f, 16f, 10f) }, new Color(0.82f, 0.44f, 1.0f), new Vector3(0f, 18f, -24f)),
            Wild3Tool.Accelerator => (new TorusMesh { InnerRadius = 12f, OuterRadius = 15f }, new Color(1.0f, 0.86f, 0.24f), new Vector3(0f, 12f, 0f)),
            Wild3Tool.Detector => (new TorusMesh { InnerRadius = 16f, OuterRadius = 20f }, new Color(0.24f, 0.94f, 0.96f), new Vector3(0f, 6f, 0f)),
            Wild3Tool.MightyGloves => (new BoxMesh { Size = new Vector3(12f, 10f, 12f) }, new Color(0.92f, 0.62f, 0.26f), new Vector3(0f, 14f, -22f)),
            Wild3Tool.Lighter => (new SphereMesh { Radius = 5.5f }, new Color(1.0f, 0.68f, 0.18f), new Vector3(0f, 16f, -20f)),
            Wild3Tool.SteadyDoll => (new SphereMesh { Radius = 6.5f }, new Color(1.0f, 0.92f, 0.36f), new Vector3(0f, 20f, -20f)),
            Wild3Tool.KramerDolls => (new TorusMesh { InnerRadius = 10f, OuterRadius = 13f }, new Color(0.96f, 0.42f, 0.86f), new Vector3(0f, 18f, -18f)),
            _ => (new TorusMesh { InnerRadius = 22f, OuterRadius = 26f }, new Color(1.0f, 0.88f, 0.28f), new Vector3(0f, 4f, 0f)),
        };
        static StandardMaterial3D MakeGlow(Color c, float energy = 2.0f) => new()
        {
            AlbedoColor = c,
            EmissionEnabled = true,
            Emission = c,
            EmissionEnergyMultiplier = energy,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _toolEffect3D = new MeshInstance3D
        {
            Name = "FieldToolEffect3D",
            Mesh = mesh,
            Position = pos,
            MaterialOverride = MakeGlow(col, 1.8f),
        };
        if (tool == Wild3Tool.Boomerang)
        {
            var bladeMat = MakeGlow(new Color(1.0f, 0.88f, 0.34f), 2.2f);
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(16f, 1.8f, 3.2f) }, RotationDegrees = new Vector3(0f, 25f, 0f), MaterialOverride = bladeMat });
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.2f, 1.8f, 16f) }, RotationDegrees = new Vector3(0f, 25f, 0f), MaterialOverride = bladeMat });
        }
        else if (tool == Wild3Tool.Tindercrest)
        {
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 8f, OuterRadius = 10.5f }, RotationDegrees = new Vector3(24f, 0f, 0f), MaterialOverride = MakeGlow(new Color(1.0f, 0.90f, 0.35f), 2.4f) });
        }
        else if (tool == Wild3Tool.Bombs)
        {
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 3.2f }, Position = new Vector3(0f, 8.5f, 0f), MaterialOverride = MakeGlow(new Color(1.0f, 0.88f, 0.25f), 2.8f) });
        }
        else if (tool == Wild3Tool.Freezer)
        {
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 9f, OuterRadius = 11.5f }, MaterialOverride = MakeGlow(new Color(0.80f, 0.96f, 1.0f), 2.2f) });
        }
        else
        {
            _toolEffect3D.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 14f, OuterRadius = 16.5f }, MaterialOverride = MakeGlow(new Color(1.0f, 0.96f, 0.65f), 2.2f) });
        }
        playerNode.AddChild(_toolEffect3D);
    }

    /// <summary>Cycles the active lead Drifter's equipped retail field Tool across their 3 Tools.</summary>
    public Wild3Tool CycleFieldTool(int delta = 1)
    {
        Wild3Tool next = _content.World.CycleActiveTool(delta);
        int idx = _content.World.ActiveLeaderIndex;
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        _toolFeedback = $"{leader} equipped {next} [{_content.World.GetActiveToolSlot(idx) + 1}/3]";
        _toolFeedbackTimer = 2.0f;
        PlaySfxClip(_content.LoadSfxClip(0));
        RefreshEcnHud();
        return next;
    }

    /// <summary>Uses the active lead character's equipped Wild Arms 3 field Tool (all 12 retail Drifter Tools).</summary>
    public Wild3Tool UseFieldTool()
    {
        Wild3Tool tool = _content.World.ActiveTool;
        int idx = _content.World.ActiveLeaderIndex;
        string leader = idx >= 0 && idx < _content.World.Party.Count ? _content.World.Party[idx].Name : "Virginia";
        _toolFeedback = tool switch
        {
            Wild3Tool.Tindercrest => $"{leader} ignites Tindercrest!",
            Wild3Tool.GaleCrest => $"{leader} unleashes Gale Crest!",
            Wild3Tool.ChangeCrest => $"{leader} activates Change Crest!",
            Wild3Tool.Boomerang => $"{leader} throws Boomerang!",
            Wild3Tool.Accelerator => $"{leader} engages Accelerator (1.8x Speed)!",
            Wild3Tool.Detector => $"{leader} pulses Detector ({318 - _content.World.OpenedChestCount} Filgaia chests unopened)!",
            Wild3Tool.Bombs => $"{leader} places Bombs!",
            Wild3Tool.MightyGloves => $"{leader} braces Mighty Gloves!",
            Wild3Tool.Lighter => $"{leader} sparks Lighter!",
            Wild3Tool.Freezer => $"{leader} casts Freezer!",
            Wild3Tool.SteadyDoll => $"{leader} douses with Steady Doll ({_content.World.DiscoveredLandmarkCount}/8 landmarks)!",
            Wild3Tool.KramerDolls => $"{leader} chimes Kramer Dolls!",
            _ => $"{leader} scans with Radar!",
        };
        if (tool == Wild3Tool.Accelerator) _acceleratorTimer = 5.0f;
        if (StageSlice >= 0) _content.World.DiscoverLocation(StageSlice % 64);
        if (!InOverworld && tool != Wild3Tool.Radar)
        {
            int puzzleIdx = ((int)tool + ((Stage?.Index ?? 0) % 5) * 4) % 20;
            if (_content.World.SolvePuzzle(puzzleIdx))
            {
                _content.World.Gella = Math.Min(Wild3EventVm.MaxGella, _content.World.Gella + 100);
                _toolFeedback += " [PUZZLE SOLVED! +100G]";
            }
        }
        _toolFeedbackTimer = 2.0f;
        SpawnFieldToolEffect(tool);
        PlaySfxClip(_content.LoadSfxClip(0));
        RefreshEcnHud();
        return tool;
    }

    /// <summary>Opens or closes the in-game Camp Menu showing party status, ARM bullets, Migrant/ECN, items, Heal Berry, and Save.</summary>
    public void ToggleCampMenu()
    {
        if (_campPanel is null || _campLabel is null) return;
        _campPanel.Visible = !_campPanel.Visible;
        if (_bgmPlayer is not null)
            _bgmPlayer.VolumeDb = _content.AudioMuted ? _content.EffectiveBgmVolumeDb : (_campPanel.Visible ? _content.BgmVolumeDb - 6f : _content.BgmVolumeDb);
        if (!_campPanel.Visible) { _campStatus = ""; return; }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        if (ShopOpen) CloseShop();
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        RefreshCampMenu();
    }

    /// <summary>Rests at an Inn (50 Gella) from the Camp Menu, restoring full HP, VIT, ARMs, and ECN.</summary>
    public bool RestAtCampInn()
    {
        bool ok = _content.World.RestAtInn(50);
        _campStatus = ok ? "Rested at Inn! HP, VIT, ARMs, and ECN restored." : "Not enough Gella (need 50G).";
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Swaps the lead character with the next party member in formation.</summary>
    public bool SwapCampLeader()
    {
        bool ok = _content.World.SwapPartyMembers(0, 1);
        _campStatus = ok ? $"Formation updated: {_content.World.Party[0].Name} now leads!" : "Need at least 2 party members.";
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Toggles Front/Back Row formation for the active leader from Camp Page 0.</summary>
    public bool ToggleCampBackRow()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return false;
        bool back = _content.World.ToggleBackRow(idx);
        _campStatus = $"{_content.World.Party[idx].Name} moved to {(back ? "Back" : "Front")} Row.";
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
            RefreshCampMenu();
            return Wild3ItemIds.LvlApple;
        }
        if (_content.World.UseTinyFlower(idx))
        {
            _campStatus = $"Tiny Flower used: {m.Name}'s Luck rose to {m.Luck}!";
            RefreshCampMenu();
            return Wild3ItemIds.TinyFlower;
        }
        _campStatus = "No usable LVL Apple or Tiny Flower for " + m.Name + ".";
        RefreshCampMenu();
        return -1;
    }

    /// <summary>Spends 1 PS Point on the active drifter to rank up their lowest-ranked Personal Skill across all 13 skills.</summary>
    public Wild3PersonalSkill? LearnNextCampPersonalSkill()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        Wild3PersonalSkill? learned = _content.World.LearnBalancedPersonalSkill(idx);
        _campStatus = learned is { } sk && idx < _content.World.Party.Count
            ? $"{_content.World.Party[idx].Name} learned {sk} (Rank {_content.World.GetPersonalSkillRank(idx, sk)})!"
            : "No PS Points available (level up in battle to earn PS).";
        RefreshCampMenu();
        return learned;
    }

    public bool LearnCampPersonalSkill(Wild3PersonalSkill skill)
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        bool ok = _content.World.LearnPersonalSkill(idx, skill);
        _campStatus = ok ? $"Learned Personal Skill: {skill}!" : "No PS Points available.";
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
                RefreshCampMenu();
                return 0;
            }
        }
        _campStatus = "No mature Garden plots ready (press [L1] to tend/grow).";
        RefreshCampMenu();
        return 0;
    }

    /// <summary>Tends the Secret Garden, advancing growth of all planted plots by 1 stage.</summary>
    public void TendCampGarden()
    {
        if (_content.World.UseSeedPowder())
        {
            _campStatus = $"Used Seed Powder! {_content.World.ReadyGardenPlots} Secret Garden plot(s) READY to harvest!";
            RefreshCampMenu();
            return;
        }
        _content.World.AdvanceGardenGrowth();
        _campStatus = _content.World.ReadyGardenPlots > 0
            ? $"Tended Secret Garden ({_content.World.ReadyGardenPlots} plot(s) READY to harvest)!"
            : "Tended Secret Garden (growth +1).";
        RefreshCampMenu();
    }

    /// <summary>Switches between the 4 Camp Menu pages (0=Status, 1=ARM &amp; Mediums, 2=Garden &amp; Quests, 3=System &amp; Save).</summary>
    public int CycleCampPage(int delta)
    {
        _campPage = ((_campPage + delta) % 4 + 4) % 4;
        _campStatus = "";
        RefreshCampMenu();
        return _campPage;
    }

    /// <summary>Opens the interactive retail Shop overlay for <paramref name="shop"/> (defaults to Town Shop).</summary>
    public void OpenShop(Wild3Shop? shop = null)
    {
        if (_shopPanel is null) return;
        _shopKind = 0;
        _activeShop = shop ?? Wild3Shop.CreateDefaultTownShop();
        _selectedShopIndex = 0;
        _shopStatus = "";
        if (_campPanel is { Visible: true })
        {
            _campPanel.Visible = false;
            if (_bgmPlayer is not null) _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
        }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        _shopPanel.Visible = true;
        RefreshShopOverlay();
    }

    /// <summary>Cycles between the 4 retail Filgaia shop inventories (General Store, Black Market, Gear Shop, Remedy Shop).</summary>
    public int CycleShopKind(int delta)
    {
        _shopKind = ((_shopKind + delta) % 4 + 4) % 4;
        _activeShop = _shopKind switch
        {
            1 => Wild3Shop.CreateBlackMarketShop(),
            2 => Wild3Shop.CreateGearShop(),
            3 => Wild3Shop.CreateStatusRemedyShop(),
            _ => Wild3Shop.CreateDefaultTownShop(),
        };
        _selectedShopIndex = 0;
        _shopStatus = "";
        RefreshShopOverlay();
        return _shopKind;
    }

    /// <summary>Closes the interactive Shop overlay.</summary>
    public void CloseShop()
    {
        if (_shopPanel is not null) _shopPanel.Visible = false;
        _activeShop = null;
        _shopStatus = "";
    }

    /// <summary>Moves the Shop selection cursor by <paramref name="delta"/>.</summary>
    public int SelectShopItem(int delta)
    {
        if (_activeShop is not { Stock.Count: > 0 } shop) return 0;
        _selectedShopIndex = ((_selectedShopIndex + delta) % shop.Stock.Count + shop.Stock.Count) % shop.Stock.Count;
        _shopStatus = "";
        RefreshShopOverlay();
        return _selectedShopIndex;
    }

    /// <summary>Buys 1 unit of the currently selected Shop item using <see cref="Wild3World.Gella"/>.</summary>
    public bool BuySelectedShopItem()
    {
        if (_activeShop is not { } shop) return false;
        bool ok = shop.Buy(_content.World, _selectedShopIndex, 1);
        bool full = !ok && _selectedShopIndex >= 0 && _selectedShopIndex < shop.Stock.Count
            && _content.World.GetItemCount(shop.Stock[_selectedShopIndex].ItemId) >= 99;
        _shopStatus = ok ? "Purchased! Thank you!" : (full ? "Inventory full (99/99)!" : "Not enough Gella!");
        RefreshShopOverlay();
        return ok;
    }

    /// <summary>Buys up to <paramref name="maxCount"/> units of the selected Shop item in one step.</summary>
    public int BuySelectedShopBulk(int maxCount = 5)
    {
        if (_activeShop is not { } shop || maxCount <= 0) return 0;
        int qty = Math.Min(maxCount, shop.MaxBuyable(_content.World, _selectedShopIndex));
        bool ok = qty > 0 && shop.Buy(_content.World, _selectedShopIndex, qty);
        bool full = !ok && _selectedShopIndex >= 0 && _selectedShopIndex < shop.Stock.Count
            && _content.World.GetItemCount(shop.Stock[_selectedShopIndex].ItemId) >= 99;
        _shopStatus = ok ? $"Purchased x{qty}! Thank you!" : (full ? "Inventory full (99/99)!" : "Not enough Gella!");
        RefreshShopOverlay();
        return ok ? qty : 0;
    }

    /// <summary>Sells 1 unit of the currently selected Shop item back for <see cref="Wild3World.Gella"/>.</summary>
    public int SellSelectedShopItem()
    {
        if (_activeShop is not { } shop || _selectedShopIndex < 0 || _selectedShopIndex >= shop.Stock.Count) return 0;
        int itemId = shop.Stock[_selectedShopIndex].ItemId;
        int earned = shop.Sell(_content.World, itemId, 1);
        _shopStatus = earned > 0 ? $"Sold for +{earned} Gella!" : "You do not hold any of that item to sell.";
        RefreshShopOverlay();
        return earned;
    }

    /// <summary>Sells up to <paramref name="maxCount"/> units of the selected Shop item back for <see cref="Wild3World.Gella"/>.</summary>
    public int SellSelectedShopBulk(int maxCount = 5)
    {
        if (_activeShop is not { } shop || maxCount <= 0 || _selectedShopIndex < 0 || _selectedShopIndex >= shop.Stock.Count) return 0;
        int itemId = shop.Stock[_selectedShopIndex].ItemId;
        int qty = Math.Min(maxCount, _content.World.GetItemCount(itemId));
        int earned = qty > 0 ? shop.Sell(_content.World, itemId, qty) : 0;
        _shopStatus = earned > 0 ? $"Sold x{qty} for +{earned} Gella!" : "You do not hold any of that item to sell.";
        RefreshShopOverlay();
        return earned;
    }

    private void RefreshShopOverlay()
    {
        if (_shopLabel is null || _activeShop is not { } shop || _content.Catalog is not { } catalog) return;
        var listings = shop.DescribeStock(catalog);
        string tabs = string.Join("  ", ShopNames.Select((n, idx) => idx == _shopKind ? $">>{n}<<" : n));
        string shopTitle = ShopNames[_shopKind].ToUpperInvariant();
        var lines = new List<string>
        {
            _shopKind == 1
                ? $"=== FILGAIA {shopTitle} ===  Gella: {_content.World.Gella}G  Fossils: {_content.World.GetItemCount(Wild3ItemIds.DragonFossil)}  [F] Appraise [B] 2->Dup"
                : $"=== FILGAIA {shopTitle} ===   Gella: {_content.World.Gella}G",
            tabs,
            "--------------------------------------------------------------",
        };
        for (int i = 0; i < listings.Count; i++)
        {
            Wild3ShopListing item = listings[i];
            string mark = i == _selectedShopIndex ? ">>" : "  ";
            int held = _content.World.GetItemCount(item.ItemId);
            string afford = held >= 99 ? "[MAX]" : (_content.World.Gella >= item.BuyPrice ? "[OK]" : "[--]");
            lines.Add($"{mark} {item.Name,-16} Buy:{item.BuyPrice,4}G {afford}  Sell:{item.SellPrice,4}G  (Held: {held})");
        }
        if (_selectedShopIndex >= 0 && _selectedShopIndex < listings.Count)
        {
            Wild3ShopListing selItem = listings[_selectedShopIndex];
            string catTag = _shopKind switch { 1 => "[RARE]", 2 => "[GEAR]", 3 => "[CURE]", _ => "[ITEM]" };
            int selHeld = _content.World.GetItemCount(selItem.ItemId);
            int maxBuy = shop.MaxBuyable(_content.World, _selectedShopIndex);
            string bal = selHeld >= 99
                ? "Inventory full (99/99)"
                : (_content.World.Gella >= selItem.BuyPrice
                    ? $"After Buy: {_content.World.Gella - selItem.BuyPrice}G  (Max Buy: {maxBuy})"
                    : $"Need +{selItem.BuyPrice - _content.World.Gella}G");
            lines.Add("--------------------------------------------------------------");
            lines.Add($"{catTag} {selItem.Name}  -  {bal}");
            string gearSum = _content.World.FormatGearSummary(selItem.ItemId);
            if (gearSum.Length > 0) lines.Add($"Stats: {gearSum}");
            if (selItem.Description.Length > 0)
                lines.Add(selItem.Description);
        }
        lines.Add("--------------------------------------------------------------");
        lines.Add("[L/R] Shop  [U/D] Select  [O] Buy  [R1] Buy x5  [Sq] Sell  [L1] Sell x5  [Tri] Close");
        if (_shopStatus.Length > 0) lines.Add(_shopStatus);
        _shopLabel.Text = string.Join("\n", lines);
    }

    /// <summary>Toggles master audio mute on <see cref="RetailContent"/> and updates stage audio players.</summary>
    public bool ToggleAudioMute()
    {
        _content.AudioMuted = !_content.AudioMuted;
        if (_bgmPlayer is not null) _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
        if (_sfxPlayer is not null) _sfxPlayer.VolumeDb = _content.EffectiveSfxVolumeDb;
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
                if (InOverworld && _bgmPlayer is not null)
                {
                    int track = next switch
                    {
                        Wild3Transport.Horse => 5,
                        Wild3Transport.Sandcraft => 6,
                        Wild3Transport.Lombardia => 7,
                        _ => 3,
                    };
                    if (_content.LoadBgmTrack(track, maxSeconds: 0) is { } bgm)
                    {
                        _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
                        _bgmPlayer.Stream = bgm;
                        _bgmPlayer.Play();
                    }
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
        }
        else _campStatus = "No usable healing/revive item in inventory.";
        RefreshCampMenu();
        return healed;
    }

    /// <summary>Saves the authoritative campaign state from the Camp Menu.</summary>
    public int CycleCampSaveSlot(int delta)
    {
        _campSaveSlot = ((_campSaveSlot + delta) % RetailContent.SaveSlotCount + RetailContent.SaveSlotCount) % RetailContent.SaveSlotCount;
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
            if (_campPanel is { Visible: true })
            {
                _campPanel.Visible = false;
                if (_bgmPlayer is not null) _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
            }
            if (ShopOpen) CloseShop();
            _campStatus = "";
            if (_chapterCard is not null) _chapterCard.Visible = false;
            _chapterCardTimer = 0f;
        }
        _worldMapPanel.Visible = open;
        if (open) RefreshWorldMapOverlay();
        SyncOverworldLandmarks3D();
    }

    public int SelectWorldMapLandmark(int delta)
    {
        int n = FilgaiaLandmarks.Length;
        _worldMapSelection = ((_worldMapSelection + delta) % n + n) % n;
        _campStatus = "";
        RefreshWorldMapOverlay();
        return _worldMapSelection;
    }

    public bool TravelToSelectedLandmark()
    {
        if (_worldMapSelection < 0 || _worldMapSelection >= FilgaiaLandmarks.Length) return false;
        if (!_content.World.IsLocationDiscovered(_worldMapSelection))
        {
            _campStatus = $"Landmark #{_worldMapSelection + 1} is undiscovered. Press [L2] Radar Search!";
            RefreshWorldMapOverlay();
            return false;
        }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        string target = FilgaiaLandmarkStages[_worldMapSelection];
        _campStatus = $"Teleport Orb -> {FilgaiaLandmarks[_worldMapSelection]} ({target})";
        Load(target);
        return true;
    }

    private void RefreshWorldMapOverlay()
    {
        if (_worldMapLabel is null) return;
        int discovered = _content.World.DiscoveredLandmarkCount;
        if (_worldMapDiscoveryBar is not null) _worldMapDiscoveryBar.Value = discovered;
        if (_worldMapCompletionBar is not null) _worldMapCompletionBar.Value = _content.World.CompletionPercent;
        int sliceCount = _map?.Slices.Count ?? 0;
        var lines = new List<string>
        {
            $"FILGAIA WORLD MAP & TELEPORT ORB   [Discovered: {discovered}/{FilgaiaLandmarks.Length}]",
            $"Map Slices: {sliceCount} (372 Overworld Cells)   Stage: {StageName}   Ride: {_content.World.ActiveTransportUpgradeSummary()} ({_content.World.UnlockedTransportCount}/4)",
            "----------------------------------------------------------------",
        };
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            string cursor = i == _worldMapSelection ? ">>" : "  ";
            bool found = _content.World.IsLocationDiscovered(i);
            bool here = found && string.Equals(FilgaiaLandmarkStages[i], StageName, StringComparison.OrdinalIgnoreCase);
            string title = found ? FilgaiaLandmarks[i] : "??? (Hidden Landmark)";
            string tag = found ? $"[{FilgaiaLandmarkStages[i]}]  {FilgaiaLandmarkCoords[i]}  {(here ? "[HERE]" : "[READY]")}" : "[HIDDEN - Radar L2]";
            lines.Add($"{cursor} {i + 1}. {title,-23} {tag}");
        }
        lines.Add("----------------------------------------------------------------");
        if (_worldMapSelection >= 0 && _worldMapSelection < FilgaiaLandmarks.Length)
        {
            bool selFound = _content.World.IsLocationDiscovered(_worldMapSelection);
            bool selHere = selFound && string.Equals(FilgaiaLandmarkStages[_worldMapSelection], StageName, StringComparison.OrdinalIgnoreCase);
            lines.Add(selFound
                ? $"Target: {FilgaiaLandmarks[_worldMapSelection]} ({FilgaiaLandmarkStages[_worldMapSelection]})  {FilgaiaLandmarkCoords[_worldMapSelection]}  -  {(selHere ? "[HERE] Already here" : "[O] Teleport")}"
                : $"Target: Landmark #{_worldMapSelection + 1} (Hidden)  -  Press [L2] Radar Search to Reveal");
        }
        if (_campStatus.Length > 0) lines.Add($"Status: {_campStatus}");
        lines.Add("[U/D] Select  [O] Teleport  [L1] Ride  [Sq] 3D Overworld  [L2] Radar  [R2] Close");
        _worldMapLabel.Text = string.Join("\n", lines);
    }

    /// <summary>Loads STG/STGMAP.BIN slice 0 (the 372-cell, 39-mesh 3D Filgaia Overworld) with Radar pop-up landmarks.</summary>
    public void EnterFilgaiaOverworld()
    {
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        Load(StageName.Length > 0 ? StageName : "t03.bin", overrideSlice: 0);
        InOverworld = true;
        _name.Text = "Filgaia Overworld (372 Cells)";
        ShowChapterTitleCard("FILGAIA OVERWORLD", "Use Radar [L2] to Reveal Hidden Landmarks");
        SpawnOverworldLandmarks3D();
        RefreshEcnHud();
    }

    private void SpawnOverworldLandmarks3D()
    {
        if (_overworldLandmarksRoot is not null && GodotObject.IsInstanceValid(_overworldLandmarksRoot))
            _overworldLandmarksRoot.QueueFree();
        _overworldLandmarksRoot = new Node3D { Name = "OverworldLandmarks" };
        Vector3 origin = _field.Actors.TryGetValue("0", out Node3D? pNode) ? pNode.Position : Vector3.Zero;
        ImageTexture? desertGroundTex = _content.LoadBattleObjectTexture(2);
        _overworldLandmarksRoot.AddChild(new DirectionalLight3D
        {
            Name = "FilgaiaOverworldSun",
            RotationDegrees = new Vector3(-52f, 35f, 0f),
            LightEnergy = 1.45f,
            LightColor = new Color(1.0f, 0.92f, 0.78f),
        });
        var desertFloorMat = new StandardMaterial3D
        {
            AlbedoTexture = desertGroundTex,
            AlbedoColor = new Color(1.0f, 0.86f, 0.62f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Uv1Scale = new Vector3(22f, 22f, 1f),
        };
        if (desertGroundTex is not null)
        {
            var stgMapDesertMat = new StandardMaterial3D
            {
                AlbedoTexture = desertGroundTex,
                AlbedoColor = new Color(1.0f, 0.86f, 0.62f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Uv1Triplanar = true,
                Uv1Scale = new Vector3(0.02f, 0.02f, 0.02f),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            ApplyMaterialRecursive(_field, stgMapDesertMat);
        }
        _overworldLandmarksRoot.AddChild(new MeshInstance3D
        {
            Name = "FilgaiaDesertFloor",
            Mesh = new PlaneMesh { Size = new Vector2(1100f, 1100f) },
            Position = new Vector3(origin.X, origin.Y + 0.15f, origin.Z),
            MaterialOverride = desertFloorMat,
        });
        var mesaMat = new StandardMaterial3D
        {
            AlbedoTexture = desertGroundTex,
            AlbedoColor = new Color(0.76f, 0.46f, 0.28f),
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 0.88f,
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.03f, 0.03f, 0.03f),
        };
        for (int m = 0; m < 8; m++)
        {
            float mang = m * (MathF.PI * 2f / 8f) + 0.35f;
            float mh = 48f + (m % 3) * 18f;
            _overworldLandmarksRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 28f + (m % 2) * 10f, BottomRadius = 46f + (m % 3) * 10f, Height = mh, RadialSegments = 7 },
                Position = new Vector3(origin.X + MathF.Cos(mang) * 230f, origin.Y + mh * 0.48f, origin.Z + MathF.Sin(mang) * 230f),
                MaterialOverride = mesaMat,
            });
        }
        var towerMat = CreateCelMaterial(new Color(0.92f, 0.80f, 0.56f), 0.35f);
        if (_content.LoadStageObjectTexture(0) is { } objTex)
            towerMat.AlbedoTexture = objTex;
        var crystalMat = CreateEmissiveMaterial(new Color(1.0f, 0.92f, 0.38f), new Color(1.0f, 0.85f, 0.25f), 1.6f);
        var beaconRingMat = CreateEmissiveMaterial(new Color(1.0f, 0.84f, 0.28f, 0.88f), new Color(1.0f, 0.78f, 0.22f), 1.6f, alpha: true);
        var beaconBeamMat = CreateEmissiveMaterial(new Color(1.0f, 0.88f, 0.38f, 0.30f), new Color(1.0f, 0.84f, 0.32f), 1.4f, alpha: true, doubleSided: true);
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            float angle = i * (MathF.PI * 2f / FilgaiaLandmarks.Length);
            float radius = 110f + (i % 2) * 45f;
            var marker = new Node3D
            {
                Name = $"Landmark_{i}",
                Position = new Vector3(origin.X + MathF.Cos(angle) * radius, origin.Y, origin.Z + MathF.Sin(angle) * radius),
                Visible = _content.World.IsLocationDiscovered(i),
            };
            var outpostMat = CreateCelMaterial(new Color(0.58f, 0.42f, 0.28f), 0.72f);
            var roofMat = CreateCelMaterial(new Color(0.42f, 0.28f, 0.18f), 0.78f);
            marker.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 6.5f, BottomRadius = 9.5f, Height = 12f, RadialSegments = 8 },
                Position = new Vector3(0f, 6f, 0f),
                MaterialOverride = outpostMat,
            });
            marker.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.8f, BottomRadius = 8.0f, Height = 5.5f, RadialSegments = 8 },
                Position = new Vector3(0f, 14.5f, 0f),
                MaterialOverride = roofMat,
            });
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

    public string PingFilgaiaSearch()
    {
        for (int i = 0; i < FilgaiaLandmarks.Length; i++)
        {
            if (!_content.World.IsLocationDiscovered(i))
            {
                _content.World.DiscoverLocation(i);
                string found = FilgaiaLandmarks[i];
                _campStatus = $"RADAR PING: Discovered {found}!";
                _toolFeedback = _campStatus;
                _toolFeedbackTimer = 2.0f;
                SpawnFieldToolEffect(Wild3Tool.Radar);
                SyncOverworldLandmarks3D();
                if (InOverworld && !CampMenuOpen && !WorldMapOpen && !ShopOpen)
                    ShowChapterTitleCard("LANDMARK DISCOVERED!", $"{found}  ({FilgaiaLandmarkCoords[i]})  -  Approach to Enter", 2.6f);
                RefreshEcnHud();
                return found;
            }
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
        RefreshCampMenu();
        return next;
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
        RefreshCampMenu();
        return refund;
    }

    /// <summary>Uses a Migrant Seal from Camp Page 2 to raise the party's Migrant Level.</summary>
    public bool UseCampMigrantSeal()
    {
        bool ok = _content.World.UseMigrantSealItem();
        _campStatus = ok
            ? $"Used Migrant Seal! Migrant Level raised to Lv{_content.World.MigrantLevel}/{Wild3World.MaxMigrantLevel}!"
            : (_content.World.MigrantLevel >= Wild3World.MaxMigrantLevel ? $"Migrant Level is already maxed (Lv{Wild3World.MaxMigrantLevel}/{Wild3World.MaxMigrantLevel})!" : "No Migrant Seals in inventory.");
        RefreshCampMenu();
        return ok;
    }

    public bool ClaimSelectedBestiaryBounty()
    {
        int id = ResolveSelectedBestiaryMonster();
        if (id < 0)
        {
            _campStatus = "Defeat a monster first to claim its Bestiary bounty.";
            RefreshCampMenu();
            return false;
        }
        int reward = _content.LoadMonsterStats(id) is { } bSt ? Wild3World.CalculateBountyReward(bSt.Level) : 500;
        bool claimed = _content.World.ClaimBounty(id % 64, id, reward);
        string mName = _content.Catalog is { } cat && id < cat.MonsterNames.Count ? cat.MonsterNames[id] : $"Monster #{id}";
        _campStatus = claimed
            ? $"Bounty claimed for {mName}: +{reward} Gella, +1 EX File Key!"
            : $"Bounty for {mName} was already claimed.";
        RefreshCampMenu();
        return claimed;
    }

    /// <summary>Reloads every party member's ARM bullets from Camp Page 0.</summary>
    public void ReloadAllCampArms()
    {
        _content.World.ReloadAllParty();
        _campStatus = "Reloaded all party ARMs!";
        RefreshCampMenu();
    }

    /// <summary>Uses a Camp Tent (Holy Root or Heal Berry) to restore full party HP, VIT, statuses, and ARMs.</summary>
    public bool UseCampTentRest()
    {
        bool ok = _content.World.UseCampTent();
        _campStatus = ok ? "Camp Tent: Full party HP, VIT & ARMs restored!" : "Need a Holy Root or Heal Berry for Camp Tent.";
        RefreshCampMenu();
        return ok;
    }

    /// <summary>Toggles EX File alternate Drifter costumes from the Camp Menu (requires <see cref="Wild3ExUnlock.Costumes"/>).</summary>
    public bool ToggleCampCostumes()
    {
        if (!_content.World.ToggleAlternateCostumes())
        {
            _campStatus = "Unlock Costumes in the EX File (Title Screen) first.";
            RefreshCampMenu();
            return false;
        }
        SyncFieldAvatarAppearance();
        _campStatus = _content.World.AlternateCostumesActive ? "EX File Alternate Costumes: ON!" : "EX File Alternate Costumes: OFF.";
        RefreshCampMenu();
        return true;
    }

    /// <summary>Starts an EX File New Game+ cycle carrying over Gella, Bestiary, Migrant Lv, and EX Keys.</summary>
    public bool StartCampNewGamePlus()
    {
        if (_content.World.ExFileKeys <= 0)
        {
            _campStatus = "Earn at least 1 EX File Key to unlock New Game+!";
            RefreshCampMenu();
            return false;
        }
        _content.World.StartNewGamePlus();
        _campStatus = "EX File New Game+ started! Bestiary, Gella & EX Keys carried over.";
        Load(NewGameStageName());
        return true;
    }

    /// <summary>Resets all Personal Skill ranks on the active drifter, refunding all spent PS Points.</summary>
    public int RespecCampPersonalSkills()
    {
        int idx = Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (idx >= _content.World.Party.Count) return 0;
        int refunded = _content.World.RespecPersonalSkills(idx);
        _campStatus = refunded > 0
            ? $"Respecced {_content.World.Party[idx].Name}'s Personal Skills: +{refunded} PS Points refunded!"
            : $"{_content.World.Party[idx].Name} has no Personal Skills to respec.";
        RefreshCampMenu();
        return refunded;
    }

    /// <summary>Uses a held Teleport Orb (item 28) to fast-travel directly to a Filgaia stage module.</summary>
    public bool UseCampTeleportOrb(int stageModuleIndex = 1)
    {
        if (_content.Interpreter is not { Stages.Count: > 0 } interp) return false;
        int clamped = Math.Clamp(stageModuleIndex, 0, interp.Stages.Count - 1);
        if (!_content.World.UseTeleportOrb(clamped, 0))
        {
            _campStatus = "No Teleport Orb held.";
            RefreshCampMenu();
            return false;
        }
        _campStatus = $"Teleport Orb activated! Warping to {interp.Stages[clamped].Name}...";
        if (_campPanel is not null) _campPanel.Visible = false;
        Load(interp.Stages[clamped].Name, 0);
        return true;
    }

    /// <summary>Uses a held Growth Egg (item 34) on the selected Drifter to grant +3 Personal Skill Points.</summary>
    public bool UseCampGrowthEgg()
    {
        int idx = _content.World.ActiveLeaderIndex;
        if (!_content.World.UseGrowthEgg(idx))
        {
            _campStatus = "No Growth Egg held (or selected Drifter is KO'd).";
            RefreshCampMenu();
            return false;
        }
        _campStatus = $"{_content.World.Party[idx].Name} absorbed Growth Egg (+3 PS Points)!";
        PlaySfxClip(_content.LoadSfxClip(1));
        RefreshCampMenu();
        return true;
    }

    /// <summary>Uses a held Exodus Orb to warp cleanly out of a dungeon back to the Filgaia World Map.</summary>
    public bool UseCampExodusOrb()
    {
        if ((Stage?.Index ?? _content.World.StageModule) == 0)
        {
            _campStatus = "Already on the Filgaia World Map.";
            RefreshCampMenu();
            return false;
        }
        if (!_content.World.UseExodusOrb())
        {
            _campStatus = "No Exodus Orb held.";
            RefreshCampMenu();
            return false;
        }
        _campStatus = "Exodus Orb activated! Warping to Filgaia World Map...";
        if (_campPanel is not null) _campPanel.Visible = false;
        if (_content.Interpreter is { Stages.Count: > 0 } interp) Load(interp.Stages[0].Name, 0);
        return true;
    }

    public Wild3ExUnlock UnlockNextCampExExtra()
    {
        Wild3ExUnlock unlocked = _content.World.UnlockNextExExtra();
        _campStatus = unlocked != Wild3ExUnlock.None
            ? $"EX File Unlocked: {unlocked} ({_content.World.UnlockedExCount}/8)!"
            : (_content.World.UnlockedExCount >= 8 ? "All 8 EX File extras are already unlocked!" : "Earn an EX File Key to unlock extras!");
        RefreshCampMenu();
        return unlocked;
    }

    public void SaveFromCamp()
    {
        _content.World.StageModule = Stage?.Index ?? _content.World.StageModule;
        _content.World.MapSlice = StageSlice >= 0 ? StageSlice : _content.World.MapSlice;
        _content.SaveCampaign(_campSaveSlot);
        _campStatus = $"Campaign saved to Slot {_campSaveSlot + 1}.";
        RefreshCampMenu();
    }

    /// <summary>Stops field audio and returns cleanly to the Title Screen.</summary>
    public void ReturnToTitle()
    {
        if (_bgmPlayer is not null) { _bgmPlayer.Stop(); _bgmPlayer.Stream = null; }
        if (GetNodeOrNull<SceneManager>("/root/SceneManager") is { } scenes)
            _ = scenes.ChangeScene(Scenes.Startup.Startup.TitleScene);
    }

    /// <summary>Cycles through defeated monsters recorded in the 440-entry retail Bestiary.</summary>
    public int CycleCampBestiary(int delta)
    {
        var found = new List<int>();
        for (int id = 0; id < Wild3MonsterArchive.EntryCount; id++)
            if (_content.World.HasDefeatedMonster(id)) found.Add(id);
        if (found.Count == 0) { RefreshCampMenu(); return -1; }
        _campBestiaryCursor = ((_campBestiaryCursor + delta) % found.Count + found.Count) % found.Count;
        RefreshCampMenu();
        return found[_campBestiaryCursor];
    }

    private int ResolveSelectedBestiaryMonster()
    {
        var found = new List<int>();
        for (int id = 0; id < Wild3MonsterArchive.EntryCount; id++)
            if (_content.World.HasDefeatedMonster(id)) found.Add(id);
        if (found.Count == 0) return -1;
        return found[_campBestiaryCursor % found.Count];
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
        RefreshCampMenu();
        return next;
    }

    /// <summary>Cycles the Sandcraft weapon loadout (Cannon / Torpedo / Beam) from Camp Page 2.</summary>
    public Wild3SandcraftWeapon CycleCampSandcraftWeapon()
    {
        Wild3SandcraftWeapon weapon = _content.World.CycleSandcraftWeapon();
        _campStatus = $"Sandcraft weapon loadout: {weapon}!";
        RefreshCampMenu();
        return weapon;
    }

    /// <summary>Exchanges a held Relic Coin (1,000G) or opens a held Big Grab Bag / Grab Bag from Camp Page 2, returning the item ID or -1.</summary>
    public int UseCampRelicOrGrabBag()
    {
        if (_content.World.ExchangeRelicCoin())
        {
            _campStatus = $"Exchanged 1 Relic Coin for 1,000G! (Gella: {_content.World.Gella}G)";
            RefreshCampMenu();
            return Wild3ItemIds.RelicCoin;
        }
        if (_content.World.OpenGrabBag(big: true))
        {
            _campStatus = $"Opened Big Grab Bag! (Gella: {_content.World.Gella}G)";
            RefreshCampMenu();
            return Wild3ItemIds.BigGrabBag;
        }
        if (_content.World.OpenGrabBag(big: false))
        {
            _campStatus = $"Opened Grab Bag! (Gella: {_content.World.Gella}G)";
            RefreshCampMenu();
            return Wild3ItemIds.GrabBag;
        }
        _campStatus = "No Relic Coin or Grab Bag to open.";
        RefreshCampMenu();
        return -1;
    }

    public int UpgradeCampTransport()
    {
        if (_content.World.ActiveTransport == Wild3Transport.Foot)
        {
            _campStatus = "Select Horse, Sandcraft, or Lombardia ([Square] Ride) to upgrade!";
            RefreshCampMenu();
            return 0;
        }
        int cost = _content.World.UpgradeActiveTransport();
        _campStatus = cost > 0
            ? $"Upgraded {_content.World.ActiveTransportUpgradeSummary()} (-{cost}G)!"
            : $"{_content.World.ActiveTransport} is maxed or needs more Gella!";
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
        RefreshCampMenu();
        return spent;
    }

    private void RefreshCampMenu()
    {
        if (_campLabel is null) return;
        for (int i = 0; i < 4; i++)
        {
            if (_campCards[i] is null) continue;
            bool hasMember = i < _content.World.Party.Count;
            _campCards[i].Visible = hasMember;
            if (!hasMember) continue;
            Wild3PartyMember pm = _content.World.Party[i];
            bool isLeader = i == _content.World.ActiveLeaderIndex;
            if (_campCards[i].GetThemeStylebox("panel") is StyleBoxFlat csb)
            {
                csb.BorderColor = isLeader ? new Color(1.0f, 0.86f, 0.30f) : DrifterAccents[i % DrifterAccents.Length];
                csb.BgColor = isLeader ? new Color(0.11f, 0.16f, 0.34f, 0.96f) : new Color(0.06f, 0.09f, 0.20f, 0.92f);
            }
            if (_campCardPortraits[i].Texture is null && _content.LoadPortraitTile(i % 4) is { } portrait)
                _campCardPortraits[i].Texture = portrait;
            string pips = new string('*', Math.Clamp(pm.Bullets, 0, pm.MaxBullets)) + new string('-', Math.Max(0, pm.MaxBullets - pm.Bullets));
            string koTag = pm.Hp <= 0 ? " [KO]" : "";
            _campCardLabels[i].Text = $"{(isLeader ? ">>" : "")}{pm.Name} Lv{pm.Level}{koTag}\nHP {pm.Hp}/{pm.MaxHp} [{pips}]";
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
            $"({(_content.World.CurrentChapter == 0 ? "Prologue" : $"Ch.{_content.World.CurrentChapter}")}) {(StageTitle.Length > 0 ? StageTitle : StageName)}   Gella:{_content.World.Gella}G  Chests:{_content.World.OpenedChestCount}  Migrant Lv{_content.World.MigrantLevel}  ECN:{_content.World.EncounterGauge}/10  TIME {TimeSpan.FromSeconds(_content.World.PlayTimeSeconds).ToString(@"hh\:mm\:ss")}",
            "------------------------------------------------------------------------",
        };
        if (_campPage == 0) // STATUS & ITEMS
        {
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                Wild3PartyMember m = _content.World.Party[i];
                string lead = i == _content.World.ActiveLeaderIndex ? ">>" : "  ";
                string gear = Wild3World.ResolveGear(m.EquippedGearId).Name;
                string med = _content.Catalog?.GuardianSummary(m.EquippedMediumId) ?? "-";
                string expTag = m.Level >= Wild3PartyMember.MaxLevel ? "MAX" : $"Next:{m.ExpToNextLevel}";
                string rowTag = m.BackRow ? " [BACK]" : "";
                string stTag = m.Status != Wild3Status.None ? $" [{m.Status}]" : "";
                lines.Add($"{lead}{m.Name,-8} Lv{m.Level,-2} HP {m.Hp,3}/{m.MaxHp,-3} VIT {m.Vit,3}% Luck:{m.Luck,-6} {expTag,-8} [{med}]{rowTag}{stTag}");
            }
            if (_content.Catalog is { } catalog)
            {
                var held = new List<string>();
                for (int i = 0; i < catalog.ItemNames.Count; i++)
                {
                    int qty = _content.World.GetItemCount(i);
                    if (qty > 0 && catalog.ItemNames[i].Length > 0) held.Add($"{catalog.ItemNames[i]} x{qty}");
                }
                if (held.Count > 0) { lines.Add("------------------------------------------------------------------------"); lines.Add("Items: " + string.Join(", ", held)); }
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[O] Heal  [R1] Boost  [Sel] Row  [L1] Swap  [L2] Reload  [R2] Tent  [Sq] Inn(50G)");
        }
        else if (_campPage == 1) // ARM & GUARDIAN MEDIUMS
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
                lines.Add($"         Mediums: [{m0}] [{m1}]{m2}  Gear:{gName}  PS:[{m.FormatLearnedPersonalSkills()}]");
                if (i == _content.World.ActiveLeaderIndex)
                {
                    IReadOnlyList<Wild3ArcanaSpell> arcana = Wild3Catalog.ResolveMemberArcana(m);
                    string arcList = arcana.Count == 0 ? "None" : string.Join(", ", arcana.Take(6).Select(a => a.Name)) + (arcana.Count > 6 ? $" (+{arcana.Count - 6})" : "");
                    lines.Add($"         Arcana ({arcana.Count}): {arcList}");
                }
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[U/D] Drifter  [O] Upgrade  [1-4] SHT/HIT/BLT/WGT  [R/R2] Refund  [R1/Sq/Sel] Med  [L2] Gear  [L1] PS");
        }
        else if (_campPage == 2) // SECRET GARDEN & SIDE-QUESTS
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
            lines.Add($"Filgaia {Meter((int)_content.World.CompletionPercent, 100, 10)} {_content.World.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%   Ride: {_content.World.ActiveTransportUpgradeSummary()}{tuneTag} (x{_content.World.TransportSpeedMultiplier.ToString("0.0", CultureInfo.InvariantCulture)})   EX Keys:{_content.World.ExFileKeys}");
            lines.Add($"Bestiary {Meter(_content.World.DefeatedMonsterCount, 440)} {_content.World.DefeatedMonsterCount}/440   Chests {Meter(_content.World.OpenedChestCount, 318)} {_content.World.OpenedChestCount}/318  Radar:{_content.World.DiscoveredLandmarkCount}/8  Doors:{_content.World.OpenedDoorCount}");
            lines.Add($"Abyss    {Meter(_content.World.AbyssFloorsCleared, 100)} F{_content.World.AbyssFloorsCleared}/100  Towers {Meter(towers, 10)} {towers}/10  Bounties:{bounties}  Puzzles:{puzzles}/20");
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
                    lines.Add($"Bestiary [#{bestId:D3}]: {mName}  Lv{st.Level}  HP:{st.MaxHp}  G:{st.Gella}  EXP:{st.Exp}  Weak:{st.WeakElement}  {bTag}{dropTag}{stealTag}");
                }
                else
                    lines.Add($"Bestiary [#{bestId:D3}]: {mName}");
            }
            else
            {
                lines.Add("Bestiary: Defeat monsters in battle to record entries (0/440).");
            }
            lines.Add("------------------------------------------------------------------------");
            lines.Add("[O] Garden  [L1] Tend  [R1] Bestiary  [L2] Bounty  [R2] Seal  [Sq] Ride  [A] Abyss  [P] Puzzle");
        }
        else // SYSTEM & MEMORY CARD SAVES
        {
            int spd = Math.Clamp(_content.World.BattleSpeed, 1, 3);
            string spdBar = "[" + new string('*', spd) + new string('-', 3 - spd) + "]";
            lines.Add($"Battle Speed: {spdBar} ({spd}/3)   Auto-Reload: [{(_content.World.AutoReload ? "ON" : "OFF")}]   Audio: [{(_content.AudioMuted ? "MUTED" : "ON")}]");
            lines.Add($"EX File Keys: {_content.World.ExFileKeys}   Unlocked ({_content.World.UnlockedExCount}/8): {_content.World.UnlockedExExtras}{(_content.World.StoryBeat == Wild3StoryBeat.GameCleared ? "   [NG+ READY]" : "")}");
            lines.Add($"Career: {_content.World.FormatCareerSummary()}");
            lines.Add("");
            lines.Add("MEMORY CARD (PS2) - 3 SLOTS:");
            for (int slot = 0; slot < RetailContent.SaveSlotCount; slot++)
            {
                string mark = slot == _campSaveSlot ? ">>" : "  ";
                if (_content.ReadSaveSlotSummary(slot) is { } sum)
                {
                    string chTag = sum.Chapter == 0 ? "Prol" : $"Ch.{sum.Chapter}";
                    lines.Add($"{mark} Slot {slot + 1}: {sum.LeaderName,-8} Lv{sum.LeaderLevel,-2} {chTag} ({sum.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%) EX:{sum.ExFileKeys} {(sum.GameCleared ? "[CLEAR*] " : "")}{sum.Gella}G {TimeSpan.FromSeconds(sum.PlayTimeSeconds).ToString(@"hh\:mm\:ss")}");
                }
                else
                {
                    lines.Add($"{mark} Slot {slot + 1}: (Empty)");
                }
            }
            lines.Add("");
            string l2Tag = _content.World.StoryBeat == Wild3StoryBeat.GameCleared ? "[L2] NG+" : "[L2] EX Unlock";
            lines.Add($"[O] Save  [L1] AutoReload  [R1] Speed  {l2Tag}  [R2] Theater  [Sq] Shop  [Sel] Title");
        }
        if (_campStatus.Length > 0) lines.Add(_campStatus);
        _campLabel.Text = string.Join("\n", lines);
        RefreshEcnHud();
    }

    private string RunStageEvent(Wild3EventVm vm, Wild3EventImage stage, string stageName)
    {
        _eventVm = vm;
        _eventImage = stage;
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

    /// <summary>Starts event script <paramref name="eventIndex"/> on the current stage's live event VM.</summary>
    public void RunEvent(int eventIndex)
    {
        if (_eventVm is not { } vm || _eventImage is not { } stage) return;
        _eventHost = new Wild3Host(_content.World, _field, null, null, ["0"], [], _content.Catalog, _content.LoadMonsterStats, id => _content.LoadBgmTrack(id));
        _eventHost.ActorMoveRequested += (actorId, move) =>
        {
            if (_openingCutsceneActive) return;
            // Smoothly walk player actor "0" inside room bounds instead of teleporting!
            if (actorId == 0 && _field.Actors.TryGetValue("0", out Node3D? a0) && !_cutsceneSeated)
            {
                float gx = _hasStaticRoomBounds ? Math.Clamp(move.X, _roomMinX + 16f, _roomMaxX - 16f) : move.X;
                float gz = _hasStaticRoomBounds ? Math.Clamp(move.Z, _roomMinZ + 16f, _roomMaxZ - 16f) : move.Z;
                if (new Vector3(gx, a0.Position.Y, gz).DistanceTo(a0.Position) <= 120f)
                    _cutsceneMoveGoal = new Vector3(gx, a0.Position.Y, gz);
            }
        };
        _eventHost.ActorFaceRequested += (actorId, direction) =>
        {
            if (_openingCutsceneActive) return;
            if (actorId == 0 && !_cutsceneSeated && _field.Actors.TryGetValue("0", out Node3D? a0))
                _cutsceneTargetYaw = direction * Mathf.Pi / 180f;
        };
        _eventHost.CameraRequested += camera =>
        {
            if (_openingCutsceneActive || _field is null) return;
            if (camera.FollowActor >= 0) _field.FollowCamera("0");
            else _field.SetCameraPoint(CameraPart.Eye, false, new Vector3(camera.X, camera.Height, camera.Z));
        };
        _eventHost.BgmRequested += trackId =>
        {
            if (trackId >= 0 && trackId < Wild3BgmArchive.TrackCount && _content.LoadBgmTrack(trackId) is { } bgm)
            {
                _bgmPlayer ??= new AudioStreamPlayer();
                if (_bgmPlayer.GetParent() is null) AddChild(_bgmPlayer);
                _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
                _bgmPlayer.Stream = bgm;
                _bgmPlayer.Play();
            }
        };
        _eventMachine = vm.Create(_eventHost, 512, 4096);
        _waitFrames = 0;
        _shownMessageCount = 0;
        _playedSoundCount = 0;
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        vm.Start(_eventMachine, stage, eventIndex, StageName);
        StepLiveEvent();
    }

    /// <summary>Advances the live event VM past a waiting dialogue prompt or timed wait.</summary>
    public void AdvanceEvent()
    {
        if (_eventVm is not { } vm || _eventMachine is not { } machine) return;
        if (machine.Status != ScriptStatus.Waiting) return;
        _waitFrames = 0;
        vm.ClearWait();
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        StepLiveEvent();
        if (!_suppressEventWarp && vm.PendingWarp is not null) ApplyPendingWarp();
    }

    public override void _Process(double delta)
    {
        if (_stageFadeAlpha > 0f && _fadeRect is not null)
        {
            _stageFadeAlpha = Math.Max(0f, _stageFadeAlpha - (float)delta * 3.5f);
            _fadeRect.Color = new Color(0f, 0f, 0f, _stageFadeAlpha);
        }
        if (_saveGemCrystal is not null && GodotObject.IsInstanceValid(_saveGemCrystal))
        {
            _saveGemAnimTime += (float)delta;
            _saveGemCrystal.RotationDegrees = new Vector3(0f, _saveGemAnimTime * 95f, 0f);
            _saveGemCrystal.Position = new Vector3(0f, 15.5f + MathF.Sin(_saveGemAnimTime * 3.2f) * 1.4f, 0f);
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
        _content.World.PlayTimeSeconds += delta;
        if (EndingMovie is { } endMovie)
        {
            if (endMovie.Finished)
            {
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
            bool canWalk = !_openingCutsceneActive
                && !PrologueSelectOpen
                && (_dialoguePanel is null || !_dialoguePanel.Visible)
                && (_campPanel is null || !_campPanel.Visible)
                && (_shopPanel is null || !_shopPanel.Visible)
                && (_worldMapPanel is null || !_worldMapPanel.Visible)
                && (_choicePanel is null || !_choicePanel.Visible);
            bool movedThisFrame = false;
            if (canWalk && (StageField is { HasExtent: true } || _hasStaticRoomBounds || _isDynamicVehicleStage || InOverworld))
            {
                float mx = (Input.IsActionPressed("ps_right") ? 1f : 0f) - (Input.IsActionPressed("ps_left") ? 1f : 0f);
                float mz = (Input.IsActionPressed("ps_down") ? 1f : 0f) - (Input.IsActionPressed("ps_up") ? 1f : 0f);
                if (mx != 0f || mz != 0f)
                {
                    movedThisFrame = true;
                    Vector3 dir;
                    if (_field.Camera is { } moveCam)
                    {
                        Vector3 camRight = moveCam.GlobalBasis.X; camRight.Y = 0f;
                        Vector3 camBack = moveCam.GlobalBasis.Z; camBack.Y = 0f;
                        if (camRight.LengthSquared() > 0.0001f) camRight = camRight.Normalized();
                        if (camBack.LengthSquared() > 0.0001f) camBack = camBack.Normalized();
                        dir = (camRight * mx + camBack * mz).Normalized();
                    }
                    else
                    {
                        dir = new Vector3(mx, 0f, mz).Normalized();
                    }
                    bool sprintOnFoot = _content.World.ActiveTransport == Wild3Transport.Foot
                        && (Input.IsActionPressed("ps_square") || Input.IsKeyPressed(Key.Shift));
                    float speed = 90f * _content.World.TransportSpeedMultiplier * (sprintOnFoot ? 1.45f : 1f);
                    Vector3 next = playerNode.Position + dir * speed * (float)delta;
                    if (_isDynamicVehicleStage)
                    {
                        next.X = Math.Clamp(next.X, _dynamicWalkMinX, _dynamicWalkMaxX);
                        next.Z = Math.Clamp(next.Z, -124f, 124f);
                        next.Y = 0f;
                    }
                    else if (_hasStaticRoomBounds)
                    {
                        float curY = playerNode.Position.Y;
                        if (TrySampleRoomFloorY(next.X, next.Z, curY, out float fy))
                            next.Y = fy;
                        else if (TrySampleRoomFloorY(next.X, playerNode.Position.Z, curY, out float fxY))
                            next = new Vector3(next.X, fxY, playerNode.Position.Z);
                        else if (TrySampleRoomFloorY(playerNode.Position.X, next.Z, curY, out float fzY))
                            next = new Vector3(playerNode.Position.X, fzY, next.Z);
                        else
                            next = playerNode.Position;
                    }
                    else if (StageField is { HasExtent: true } sf)
                    {
                        next.X = Math.Clamp(next.X, sf.Minimum.X, sf.Maximum.X);
                        next.Z = Math.Clamp(next.Z, sf.Minimum.Z, sf.Maximum.Z);
                    }
                    playerNode.Position = next;
                    playerNode.Rotation = new Vector3(0f, Mathf.Atan2(-dir.X, -dir.Z), 0f);
                    if (_content.World.ActiveTransport == Wild3Transport.Horse
                        && playerNode.GetNodeOrNull<MeshInstance3D>("FieldTransportMount3D/RiggedMountMesh") is { } horseMi)
                    {
                        _walkAnimTime += (float)delta;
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
                        _walkAnimTime += (float)delta;
                        int leaderIdx = ActiveDrifterIndex();
                        bool sprinting = Input.IsActionPressed("ps_square") || Input.IsKeyPressed(Key.Shift);
                        ArrayMesh[] moveFrames = sprinting ? _content.LoadDrifterRunFrames(leaderIdx) : _content.LoadDrifterWalkFrames(leaderIdx);
                        if (moveFrames.Length > 0 && walkAvatar.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } walkMi)
                        {
                            int fi = (int)(_walkAnimTime * (sprinting ? 18f : 14f)) % moveFrames.Length;
                            if (!ReferenceEquals(walkMi.Mesh, moveFrames[fi])) walkMi.Mesh = moveFrames[fi];
                        }
                        walkAvatar.Position = Vector3.Zero;
                        walkAvatar.RotationDegrees = Vector3.Zero;
                    }
                }
            }
            if ((!movedThisFrame || _content.World.ActiveTransport != Wild3Transport.Foot)
                && playerNode.GetNodeOrNull<Node3D>("DrifterAvatar") is { } idleAvatar)
            {
                _walkAnimTime += (float)delta;
                int leaderIdx = ActiveDrifterIndex();
                ArrayMesh[] frames;
                float fps;
                if (_toolAnimTimer > 0f && _content.World.ActiveTransport == Wild3Transport.Foot)
                {
                    _toolAnimTimer -= (float)delta;
                    frames = _content.LoadDrifterToolFrames(leaderIdx);
                    fps = 14f;
                }
                else
                {
                    frames = _content.LoadDrifterIdleFrames(leaderIdx);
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
            if (!InOverworld && _hasStaticRoomBounds)
            {
                Vector3 torso = playerNode.GlobalPosition + new Vector3(0f, 66f, 0f);
                Vector3 camEye = playerNode.GlobalPosition + _field.CameraOffset + new Vector3(0f, 92f, 0f);
                if (_roomMaxZ > _roomMinZ + 40f)
                    camEye.Z = Math.Clamp(camEye.Z, _roomMinZ + 12f, _roomMaxZ - 12f);
                if (camEye.DistanceSquaredTo(torso) > 0.01f)
                {
                    _field.SetCameraScriptMode(true);
                    _field.SetCameraView(camEye, torso);
                }
            }
            else if (InOverworld)
            {
                _field.SetCameraScriptMode(false);
            }
            Vector3 pos = playerNode.Position;
            if (_lastPlayerPos is { } prev)
            {
                float dist = prev.DistanceTo(pos);
                if (dist > 0.01f && dist < 50f) RecordFieldStep(dist);
            }
            _lastPlayerPos = pos;
        }
        if (_openingCutsceneActive && _field is not null)
        {
            _field.ControlEnabled = false;
            _field.EventControlledInput = true;
            float csDt = (float)delta;
            _walkAnimTime += csDt;
            if (_field.Actors.TryGetValue("0", out Node3D? csP0))
            {
                if (_cutsceneMoveGoal is { } goal)
                {
                    Vector3 toG = goal - csP0.Position;
                    toG.Y = 0f;
                    float dist = toG.Length();
                    if (dist > 1.2f)
                    {
                        float step = MathF.Min(dist, csDt * 96f);
                        csP0.Position += (toG / dist) * step;
                        float walkYaw = Mathf.Atan2(-toG.X, -toG.Z);
                        csP0.Rotation = new Vector3(0f, Mathf.LerpAngle(csP0.Rotation.Y, walkYaw, Math.Clamp(csDt * 8f, 0f, 1f)), 0f);
                        if (csP0.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh") is { } csWalkMi)
                        {
                            ArrayMesh[] wf = _content.LoadDrifterWalkFrames(0);
                            if (wf.Length > 0)
                            {
                                int wfi = (int)(_walkAnimTime * 12f) % wf.Length;
                                if (!ReferenceEquals(csWalkMi.Mesh, wf[wfi])) csWalkMi.Mesh = wf[wfi];
                            }
                        }
                    }
                    else
                    {
                        csP0.Position = new Vector3(goal.X, csP0.Position.Y, goal.Z);
                        csP0.Rotation = new Vector3(0f, _cutsceneTargetYaw, 0f);
                        _cutsceneMoveGoal = null;
                        if (csP0.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh") is { } csIdleMi)
                        {
                            ArrayMesh[] idf = _content.LoadDrifterIdleFrames(0);
                            if (idf.Length > 0 && !ReferenceEquals(csIdleMi.Mesh, idf[0])) csIdleMi.Mesh = idf[0];
                        }
                    }
                }
                else if (_cutsceneSeated && csP0.GetNodeOrNull<Node3D>("DrifterAvatar") is { } seatAv)
                {
                    seatAv.Position = new Vector3(0f, 0f, 0f);
                    seatAv.RotationDegrees = Vector3.Zero;
                    if (seatAv.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } seatMi
                        && _content.LoadVirginiaSeatedMesh(_map) is { } seatMesh
                        && !ReferenceEquals(seatMi.Mesh, seatMesh))
                    {
                        seatMi.Mesh = seatMesh;
                    }
                }
                Vector3 sway = _cutsceneSeated
                    ? new Vector3(MathF.Sin(_walkAnimTime * 3.8f) * 1.2f, MathF.Cos(_walkAnimTime * 7.6f) * 0.6f, 0f)
                    : Vector3.Zero;
                Vector3 torso;
                Vector3 camEye;
                if (_openingCutsceneStep == 0 && StageSlice == 907)
                {
                    // Retail Beat 0 (slice 907, ev[3]): New Runaway Express locomotive & passenger cars roaring across the Filgaia desert canyon.
                    if (_field.GetNodeOrNull<Node3D>("LocomotiveSteamRoot") is { } steamRoot)
                    {
                        int si = 0;
                        foreach (Node sc in steamRoot.GetChildren())
                        {
                            if (sc is Node3D puff)
                            {
                                float age = (_walkAnimTime * 0.75f + si * 0.0875f) % 1.4f;
                                float frac = age / 1.4f;
                                puff.Position = new Vector3(1530f - frac * 620f, 18f + frac * 135f + MathF.Sin(si * 1.7f) * 10f, MathF.Sin(age * 3.5f + si) * 22f);
                                float scVal = 0.55f + frac * 1.55f;
                                puff.Scale = new Vector3(scVal, scVal, scVal);
                                si++;
                            }
                        }
                    }
                    if (_field.GetNodeOrNull<Node3D>("LocomotiveWheelsRoot") is { } wheelsRoot)
                    {
                        foreach (Node wc in wheelsRoot.GetChildren())
                            if (wc is Node3D wheel)
                                wheel.RotationDegrees = new Vector3(0f, 0f, -_walkAnimTime * 480f);
                    }
                    if (_field.GetNodeOrNull<Node3D>("TrainScrollingSceneryRoot") is { } scrollRoot)
                    {
                        foreach (Node tc in scrollRoot.GetChildren())
                        {
                            if (tc is Node3D prop)
                            {
                                Vector3 p = prop.Position;
                                p.X -= csDt * 1500f;
                                if (p.X < -1400f) p.X += 4200f;
                                prop.Position = p;
                            }
                        }
                    }
                    if (_openingExteriorTimer > 0f)
                    {
                        _openingExteriorTimer -= csDt;
                        if (_openingExteriorTimer <= 0f)
                        {
                            AdvanceOpeningCutscene();
                            return;
                        }
                    }
                    float pan = MathF.Sin(_walkAnimTime * 0.45f) * 80f;
                    torso = new Vector3(680f, -145f, 0f);
                    camEye = new Vector3(2180f + pan, -30f, 640f);
                }
                else if (_openingCutsceneStep == 1 && _cutsceneSeated)
                {
                    // Retail Beat 1 (slice 906, ev[4]): 3/4 front-side cabin shot showing Virginia seated cleanly on the bench with her book.
                    torso = csP0.GlobalPosition + new Vector3(0f, 44f, 0f) + sway * 0.35f;
                    camEye = csP0.GlobalPosition + new Vector3(92f, 62f, 58f) + sway;
                }
                else if (_openingCutsceneStep == 2)
                {
                    // Retail Beat 2 (slice 908, ev[5]): 3/4 corridor angle framing Virginia and Tony close face-to-face after bumping.
                    Vector3 tonyPos = _field.GetNodeOrNull<Node3D>("RetailTrainAttendant")?.GlobalPosition ?? (csP0.GlobalPosition + new Vector3(22f, 0f, -44f));
                    Vector3 mid = (csP0.GlobalPosition + tonyPos) * 0.5f;
                    torso = mid + new Vector3(0f, 54f, 0f);
                    camEye = new Vector3(334f, csP0.GlobalPosition.Y + 76f, csP0.GlobalPosition.Z + 84f);
                }
                else if (_openingCutsceneStep == 3)
                {
                    // Retail Beat 3 (slice 908 doorway, ev[6]): reverse-angle shot past Tony looking back at Virginia's face in the warm-lit corridor.
                    torso = new Vector3(294f, csP0.GlobalPosition.Y + 56f, csP0.GlobalPosition.Z - 6f);
                    camEye = new Vector3(262f, csP0.GlobalPosition.Y + 74f, 404f);
                }
                else if (_openingCutsceneStep == 4 && _field.GetNodeOrNull<Node3D>("ArkCargoCrate") is { } crateNode)
                {
                    // Retail Beat 4 (slice 910, ev[7]): centered cargo-car standoff framing the open Ark crate and all 5 characters.
                    torso = crateNode.GlobalPosition + new Vector3(0f, 50f, 0f);
                    camEye = crateNode.GlobalPosition + new Vector3(0f, 84f, 224f);
                }
                else
                {
                    torso = csP0.GlobalPosition + new Vector3(0f, 56f, 0f) + sway * 0.35f;
                    camEye = csP0.GlobalPosition + _field.CameraOffset + new Vector3(0f, 28f, 0f) + sway;
                }
                if (_hasStaticRoomBounds && _roomMaxZ > _roomMinZ + 40f)
                    camEye.Z = Math.Clamp(camEye.Z, _roomMinZ + 12f, _roomMaxZ - 12f);
                if (camEye.DistanceSquaredTo(torso) > 0.01f)
                {
                    _field.SetCameraScriptMode(true);
                    _field.SetCameraView(camEye, torso);
                    _field.Camera?.LookAtFromPosition(camEye, torso, Vector3.Up);
                }
            }
            if (_field.GetNodeOrNull<Node3D>("ArkCargoCrate/ArkCrateLidHinge") is { } animLid)
            {
                Vector3 r = animLid.RotationDegrees;
                r.X = Mathf.MoveToward(r.X, _arkLidOpenTarget, csDt * 180f);
                animLid.RotationDegrees = r;
            }
            if (_field.GetNodeOrNull<Node3D>("ArkCargoCrate/ArkLightsRoot") is { Visible: true } lightsRoot)
            {
                int li = 0;
                foreach (Node child in lightsRoot.GetChildren())
                {
                    if (child is Node3D orb && orb.Name.ToString().StartsWith("ArkOrb_", StringComparison.Ordinal))
                    {
                        float phase = _walkAnimTime * 1.15f + li * 0.43f;
                        float rise = (phase % 2.4f) / 2.4f;
                        float ang = li * 0.85f + _walkAnimTime * 0.7f;
                        float rad = 5f + (li % 4) * 5.2f + MathF.Sin(phase * 2f) * 3f;
                        orb.Position = new Vector3(MathF.Cos(ang) * rad, 26f + rise * 92f, MathF.Sin(ang) * rad);
                        li++;
                    }
                }
            }
            if (_field.GetNodeOrNull<Node3D>("RetailTrainAttendant") is { Visible: true } tonyNode)
            {
                if (_tonyMoveGoal is { } tGoal)
                {
                    Vector3 toT = tGoal - tonyNode.Position;
                    toT.Y = 0f;
                    float tDist = toT.Length();
                    if (tDist > 1.2f)
                        tonyNode.Position += (toT / tDist) * MathF.Min(tDist, csDt * 84f);
                    else
                    {
                        tonyNode.Position = new Vector3(tGoal.X, tonyNode.Position.Y, tGoal.Z);
                        _tonyMoveGoal = null;
                    }
                }
                if (_map is not null && tonyNode.GetNodeOrNull<MeshInstance3D>("AttendantMesh") is { } tonyMi)
                {
                    ArrayMesh[] tf = _content.LoadSliceNpcFrames(_map, 910, 42, 43, 44, 45, 19);
                    if (tf.Length > 1)
                    {
                        int tfi = (int)(_walkAnimTime * 6f) % tf.Length;
                        if (!ReferenceEquals(tonyMi.Mesh, tf[tfi])) tonyMi.Mesh = tf[tfi];
                    }
                }
            }
            for (int sid = 1; sid <= 3; sid++)
            {
                if (_field.GetNodeOrNull<Node3D>($"StandoffDrifter_{sid}") is { Visible: true } sNpc
                    && sNpc.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } sMi)
                {
                    bool walkingIn = false;
                    if (_standoffMoveGoals[sid] is { } sGoal)
                    {
                        Vector3 toS = sGoal - sNpc.Position;
                        toS.Y = 0f;
                        float sDist = toS.Length();
                        if (sDist > 1.2f)
                        {
                            sNpc.Position += (toS / sDist) * MathF.Min(sDist, csDt * 150f);
                            walkingIn = true;
                        }
                        else
                        {
                            sNpc.Position = new Vector3(sGoal.X, sNpc.Position.Y, sGoal.Z);
                            _standoffMoveGoals[sid] = null;
                        }
                    }
                    ArrayMesh[] sf = walkingIn ? _content.LoadDrifterWalkFrames(sid) : _content.LoadDrifterIdleFrames(sid);
                    if (sf.Length > 1)
                    {
                        int sfi = ((int)(_walkAnimTime * (walkingIn ? 12f : 6f)) + sid * 2) % sf.Length;
                        if (!ReferenceEquals(sMi.Mesh, sf[sfi])) sMi.Mesh = sf[sfi];
                    }
                }
            }
        }
        if (_encounterWarningActive && _encounterWarningTimer > 0f)
        {
            _encounterWarningTimer -= (float)delta;
            if (_encounterWarningTimer <= 0f)
            {
                _encounterWarningActive = false;
                RefreshEcnHud();
                StartBattleOverlay(StageEncounterFormation());
            }
        }
        if (_acceleratorTimer > 0f) _acceleratorTimer = Math.Max(0f, _acceleratorTimer - (float)delta);
        if (_toolFeedbackTimer > 0f)
        {
            _toolFeedbackTimer -= (float)delta;
            if (_toolEffect3D is not null && GodotObject.IsInstanceValid(_toolEffect3D))
            {
                if (_toolEffectKind == Wild3Tool.Radar)
                {
                    float s = 1f + (2.0f - Math.Max(0f, _toolFeedbackTimer)) * 1.4f;
                    _toolEffect3D.Scale = new Vector3(s, 1f, s);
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
            UpdateSpeechBalloonPosition();
        }
        else
        {
            if (_dialogueTail is not null) _dialogueTail.Visible = false;
            if (_dialogueTailOutline is not null) _dialogueTailOutline.Visible = false;
        }
        if (_openingCutsceneActive) return;
        if (_eventVm is not { } vm || _eventMachine is not { } machine) return;
        if (machine.Status != ScriptStatus.Waiting || vm.WaitingForMessage) return;
        if (_waitFrames > 0)
        {
            _waitFrames--;
            if (_waitFrames > 0) return;
        }
        vm.ClearWait();
        StepLiveEvent();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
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
        if (_choicePanel is { Visible: true })
        {
            if (@event.IsActionPressed("ps_up")) { SelectChoice(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_down")) { SelectChoice(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start")) { ConfirmChoice(); GetViewport().SetInputAsHandled(); return; }
            return;
        }
        if (_puzzlePanel is { Visible: true } && ActivePuzzle is { } puzzle)
        {
            if (@event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_start"))
            {
                CloseMillenniumPuzzleOverlay();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_square")) { puzzle.Reset(); _puzzleGrabbed = false; RefreshMillenniumPuzzleOverlay(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1")) { OpenMillenniumPuzzleOverlay((puzzle.PuzzleIndex + Wild3MillenniumPuzzle.PuzzleCount - 1) % Wild3MillenniumPuzzle.PuzzleCount); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_r1")) { OpenMillenniumPuzzleOverlay((puzzle.PuzzleIndex + 1) % Wild3MillenniumPuzzle.PuzzleCount); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle"))
            {
                Wild3PuzzleCell cell = puzzle.CellAt(_puzzleCursorX, _puzzleCursorY);
                _puzzleGrabbed = !_puzzleGrabbed && cell is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall);
                PlaySfxClip(_content.LoadSfxClip(_puzzleGrabbed ? 7 : 4));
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
        if (@event is InputEventKey { Pressed: true, Keycode: Key.P } && !CampMenuOpen && !WorldMapOpen && !ShopOpen)
        {
            OpenMillenniumPuzzleOverlay(ActivePuzzle?.PuzzleIndex ?? 0);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_worldMapPanel is { Visible: true })
        {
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
            if (@event.IsActionPressed("ps_triangle")) { CloseShop(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_left")) { CycleShopKind(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_right")) { CycleShopKind(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_up")) { SelectShopItem(-1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_down")) { SelectShopItem(1); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_circle")) { BuySelectedShopItem(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_r1")) { BuySelectedShopBulk(5); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_square")) { SellSelectedShopItem(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1")) { SellSelectedShopBulk(5); GetViewport().SetInputAsHandled(); return; }
            if (_shopKind == 1 && @event is InputEventKey { Pressed: true } bmKey)
            {
                if (bmKey.Keycode == Key.F)
                {
                    int g = _content.World.AppraiseDragonFossil();
                    _shopStatus = g > 0 ? $"Appraised Dragon Fossil for +{g}G!" : "No Dragon Fossils to appraise.";
                    if (g > 0) PlaySfxClip(_content.LoadSfxClip(7));
                    RefreshShopOverlay();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (bmKey.Keycode == Key.B)
                {
                    bool ok = _content.World.TradeDragonFossilsForItem(2, Wild3ItemIds.Duplicator);
                    _shopStatus = ok ? "Traded 2 Dragon Fossils for 1 Duplicator!" : "Need 2 Dragon Fossils (and room for Duplicator).";
                    if (ok) PlaySfxClip(_content.LoadSfxClip(7));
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
        if (@event.IsActionPressed("ps_triangle"))
        {
            ToggleCampMenu();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_campPanel is { Visible: true })
        {
            if (@event.IsActionPressed("ps_left")) { CycleCampPage(-1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event is InputEventKey { Pressed: true } campKey)
            {
                if (campKey.Keycode == Key.G) { UseCampGrowthEgg(); GetViewport().SetInputAsHandled(); return; }
                if (campKey.Keycode == Key.T) { UseCampTeleportOrb(1); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 1 && @event is InputEventKey { Pressed: true } armKey)
            {
                if (armKey.Keycode == Key.Key1) { UpgradeActiveDrifterArm(Wild3ArmStat.Shot); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key2) { UpgradeActiveDrifterArm(Wild3ArmStat.Hit); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key3) { UpgradeActiveDrifterArm(Wild3ArmStat.Bullets); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.Key4) { UpgradeActiveDrifterArm(Wild3ArmStat.Weight); GetViewport().SetInputAsHandled(); return; }
                if (armKey.Keycode == Key.R) { RefundActiveDrifterArm(); GetViewport().SetInputAsHandled(); return; }
            }
            if (_campPage == 2 && @event is InputEventKey { Pressed: true } questKey)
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
            if (_campPage is 0 or 1 && @event.IsActionPressed("ps_up")) { _content.World.CycleLeader(-1); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage is 0 or 1 && @event.IsActionPressed("ps_down")) { _content.World.CycleLeader(1); RefreshCampMenu(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 0 && @event.IsActionPressed("ps_select")) { ToggleCampBackRow(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 1 && @event.IsActionPressed("ps_select")) { CycleCampTertiaryMedium(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 2 && @event.IsActionPressed("ps_select")) { CycleCampSandcraftWeapon(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 2 && @event.IsActionPressed("ps_up")) { UpgradeCampTransport(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 2 && @event.IsActionPressed("ps_down")) { UseCampRelicOrGrabBag(); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 3 && @event.IsActionPressed("ps_up")) { CycleCampSaveSlot(-1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 3 && @event.IsActionPressed("ps_down")) { CycleCampSaveSlot(1); GetViewport().SetInputAsHandled(); return; }
            if (_campPage == 3 && @event.IsActionPressed("ps_select")) { ReturnToTitle(); GetViewport().SetInputAsHandled(); return; }
            if (@event.IsActionPressed("ps_l1"))
            {
                if (_campPage == 0) SwapCampLeader();
                else if (_campPage == 1) LearnNextCampPersonalSkill();
                else if (_campPage == 2) TendCampGarden();
                else if (_campPage == 3) { _content.World.AutoReload = !_content.World.AutoReload; RefreshCampMenu(); }
                else UpgradeCampArm();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_r1"))
            {
                if (_campPage == 0) { UseCampBoostItem(); }
                else if (_campPage == 3) { _content.World.BattleSpeed = (_content.World.BattleSpeed % 3) + 1; RefreshCampMenu(); }
                else if (_campPage == 2) { CycleCampBestiary(1); }
                else CycleCampMedium();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_l2"))
            {
                if (_campPage == 0) ReloadAllCampArms();
                else if (_campPage == 1) CycleCampGear();
                else if (_campPage == 2) ClaimSelectedBestiaryBounty();
                else if (_campPage == 3) { if (_content.World.StoryBeat == Wild3StoryBeat.GameCleared) StartCampNewGamePlus(); else UnlockNextCampExExtra(); }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_r2"))
            {
                if (_campPage == 0) UseCampTentRest();
                else if (_campPage == 1) RefundCampArm();
                else if (_campPage == 2) UseCampMigrantSeal();
                else if (_campPage == 3) { ToggleCampMenu(); PlayIntermissionMovie(_intermissionGalleryIndex++ % 4); }
                GetViewport().SetInputAsHandled();
                return;
            }
            return;
        }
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
        if (_openingCutsceneActive)
        {
            if (@event is InputEventKey { Keycode: Key.Escape })
            {
                FinishOpeningCutscene();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start") || @event is InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Space })
            {
                if (_dialoguePanel is { Visible: true } && _dialogueLabel is { VisibleCharacters: >= 0 } && _dialogueLabel.VisibleCharacters < _dialogueLabel.Text.Length)
                    _dialogueLabel.VisibleCharacters = -1;
                else
                    AdvanceOpeningCutscene();
                GetViewport().SetInputAsHandled();
                return;
            }
            return;
        }
        if (@event.IsActionPressed("ps_select"))
        {
            StartBattleOverlay(StageEncounterFormation());
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_eventVm is { WaitingForMessage: true } && (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start")))
        {
            if (_dialogueLabel is { VisibleCharacters: >= 0 } && _dialogueLabel.VisibleCharacters < _dialogueLabel.Text.Length)
                _dialogueLabel.VisibleCharacters = -1;
            else
                AdvanceEvent();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_l1"))
        {
            CycleFieldLeader(-1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_r1"))
        {
            CycleFieldLeader(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_l2"))
        {
            PingFilgaiaSearch();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_r2"))
        {
            ToggleWorldMap();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey { Pressed: true, Keycode: Key.V })
        {
            CycleFieldTool(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_square"))
        {
            UseFieldTool();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_encounterWarningActive && @event.IsActionPressed("ps_circle"))
        {
            if (!TryCancelEncounter()) StartBattleOverlay(StageEncounterFormation());
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!InOverworld && @event.IsActionPressed("ps_circle") && TryInteractStageProp().Length > 0)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (InOverworld && @event.IsActionPressed("ps_circle") && TryEnterNearbyOverworldLandmark().Length > 0)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("ps_circle") && _eventImage is { EventEntries.Count: > 1 })
        {
            int idx = _nextEventIndex % _eventImage.EventEntries.Count;
            _nextEventIndex = idx + 1;
            RunEvent(idx);
            GetViewport().SetInputAsHandled();
        }
    }

    private void StepLiveEvent()
    {
        if (_eventVm is not { } vm || _eventMachine is not { } machine || _eventHost is not { } host) return;
        machine.Run();
        if (host.ShownMessages.Count > _shownMessageCount)
        {
            _shownMessageCount = host.ShownMessages.Count;
            WildArmsMessage msg = host.ShownMessages[^1];
            if (_speakerLabel is not null)
            {
                string spkTrim = msg.Speaker.Trim();
                bool numericSpeaker = spkTrim.Length > 0;
                foreach (char ch in spkTrim) if (!char.IsDigit(ch)) { numericSpeaker = false; break; }
                string displaySpeaker = numericSpeaker ? "" : spkTrim;
                if (displaySpeaker.Length == 0 && _openingCutsceneActive && _openingCutsceneStep >= 2 && _openingCutsceneStep <= 4)
                    displaySpeaker = "Attendant";
                _activeDialogueSpeaker = displaySpeaker;
                _speakerLabel.Text = displaySpeaker;
                _speakerLabel.Visible = displaySpeaker.Length > 0;
            }
            if (_speakerDivider is not null)
                _speakerDivider.Visible = _speakerLabel is { Visible: true };
            UpdateDialoguePortrait(msg.Portrait, msg.Speaker);
            if (_dialogueLabel is not null && _dialoguePanel is not null)
            {
                _dialoguePages = SplitRetailEventPages(msg.Text);
                _dialoguePageIndex = 0;
                ShowCurrentDialoguePage();
            }
        }
        while (_playedSoundCount < host.PlayedSounds.Count)
        {
            WildArmsSound snd = host.PlayedSounds[_playedSoundCount++];
            if (snd.Bank == 0)
            {
                AudioStreamWav? clip = null;
                if (_stageSfxBank is { Clips.Count: > 0 } stageBank)
                {
                    byte[] pcm = stageBank.DecodeClipPcm16(Math.Abs(snd.Sound) % stageBank.Clips.Count);
                    if (pcm.Length > 0)
                        clip = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, Stereo = false, MixRate = Wild3SfxBank.DefaultSampleRate, Data = pcm };
                }
                if (clip is null && _content.SfxBank is { Clips.Count: > 0 } sfxBank)
                    clip = _content.LoadSfxClip(Math.Abs(snd.Sound) % sfxBank.Clips.Count);
                PlaySfxClip(clip);
            }
            else if (snd.Bank == 1 && snd.Sound >= 0 && snd.Sound < Wild3BgmArchive.TrackCount)
            {
                if (_content.LoadBgmTrack(snd.Sound, maxSeconds: 0) is { } stream)
                {
                    _bgmPlayer ??= new AudioStreamPlayer();
                    _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
                    if (_bgmPlayer.GetParent() is null) AddChild(_bgmPlayer);
                    _bgmPlayer.Stream = stream;
                    _bgmPlayer.Play();
                }
            }
        }
        if (_fadeRect is not null && vm.ActiveFade is { } fade)
        {
            float alpha = fade.Mode == 0 ? 0f : fade.A / 255f;
            _fadeRect.Color = new Color(fade.R / 255f, fade.G / 255f, fade.B / 255f, Math.Clamp(alpha, 0f, 0.85f));
        }
        if (host.ActiveBattle is { } scriptBattle && scriptBattle.FormationId != _launchedBattleFormation)
        {
            _launchedBattleFormation = scriptBattle.FormationId;
            StartBattleOverlay(scriptBattle.FormationId);
        }
        if (machine.Status == ScriptStatus.Waiting && !vm.WaitingForMessage)
            _waitFrames = Math.Max(1, vm.WaitFrames);
    }

    /// <summary>Applies any pending stage/slice transition requested by event opcode <c>0x10</c>.</summary>
    public bool ApplyPendingWarp()
    {
        if (_eventVm?.PendingWarp is not { } warp || _content.Interpreter is not { } interpreter) return false;
        string targetStage = warp.StageModule >= 0 && warp.StageModule < interpreter.Stages.Count
            ? interpreter.Stages[warp.StageModule].Name
            : StageName;
        if (targetStage.Length == 0) return false;
        int? targetSlice = warp.MapSlice >= 0 ? warp.MapSlice : null;
        _content.World.StageModule = warp.StageModule >= 0 ? warp.StageModule : (Stage?.Index ?? -1);
        _content.World.MapSlice = targetSlice ?? StageSlice;
        _content.AutoSave();
        Load(targetStage, targetSlice);
        if (_field.Actors.TryGetValue("0", out Node3D? playerActor))
        {
            bool insideRoom = !_hasStaticRoomBounds
                || (warp.X >= _roomMinX + 8f && warp.X <= _roomMaxX - 8f && warp.Z >= _roomMinZ + 8f && warp.Z <= _roomMaxZ - 8f);
            bool insideVehicle = !_isDynamicVehicleStage
                || (warp.X >= _dynamicWalkMinX && warp.X <= _dynamicWalkMaxX && MathF.Abs(warp.Z) <= 124f);
            if (insideRoom && insideVehicle)
                _field.SetActorPosition("0", new Vector3(warp.X, warp.Y, warp.Z));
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

    public int[] StageEncounterFormation()
    {
        int pIdx = ActivePrologueIndex();
        if (pIdx >= 0 && (_content.World.CompletedPrologues & (1 << pIdx)) == 0)
        {
            // Retail D01 Gob's Hideout: early rooms spawn 2x Gob (98, 98); Hobgob (102) is the deeper boss chamber.
            if (pIdx == 0 && StageSlice < 11)
                return [98, 98];
            return pIdx switch
            {
                0 => Wild3World.StoryBossFormation(Wild3StoryBeat.VirginiaPrologue),
                1 => Wild3World.StoryBossFormation(Wild3StoryBeat.JetPrologue),
                2 => Wild3World.StoryBossFormation(Wild3StoryBeat.ClivePrologue),
                _ => Wild3World.StoryBossFormation(Wild3StoryBeat.GallowsPrologue),
            };
        }
        if ((string.Equals(StageName, "d50.bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(StageName, "d05.bin", StringComparison.OrdinalIgnoreCase))
            && _content.World.CompletedPrologueCount >= 4
            && _content.World.StoryBeat == Wild3StoryBeat.TrainHeistJanus)
        {
            return Wild3World.StoryBossFormation(Wild3StoryBeat.TrainHeistJanus);
        }
        return ((Stage?.Index ?? 0) % 3) switch
        {
            0 => new[] { 98, 98 },
            1 => new[] { 120 },
            _ => new[] { 98, 120 },
        };
    }

    private ColorRect? _movieBackdrop;
    private bool _activeMovieIsEnding;
    private int _intermissionGalleryIndex;

    private void PlaySfxClip(AudioStreamWav? clip)
    {
        if (clip is null) return;
        _sfxPlayer ??= new AudioStreamPlayer();
        if (_sfxPlayer.GetParent() is null) AddChild(_sfxPlayer);
        _sfxPlayer.VolumeDb = _content.EffectiveSfxVolumeDb;
        _sfxPlayer.Stream = clip;
        _sfxPlayer.Play();
    }

    private MoviePlayer? StartFullscreenMovie(string path, string backdropName, string playerName, bool isEnding)
    {
        if (!File.Exists(path)) return null;
        StopActiveMovie();
        if (isEnding)
        {
            if (_bgmPlayer is not null) { _bgmPlayer.Stop(); _bgmPlayer.Stream = null; }
        }
        else if (_bgmPlayer is not null && _bgmPlayer.Playing)
        {
            _bgmPlayer.StreamPaused = true;
        }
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
    public void StopActiveMovie()
    {
        if (_movieBackdrop is not null && GodotObject.IsInstanceValid(_movieBackdrop))
            _movieBackdrop.QueueFree();
        _movieBackdrop = null;
        _activeMovieIsEnding = false;
        EndingMovie = null;
        if (_bgmPlayer is not null && _bgmPlayer.Stream is not null)
        {
            _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
            _bgmPlayer.StreamPaused = false;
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

    /// <summary>Opens Filgaia Millennium Puzzle <paramref name="puzzleIndex"/> (0..19).</summary>
    public Wild3MillenniumPuzzle StartMillenniumPuzzle(int puzzleIndex)
    {
        ActivePuzzle = new Wild3MillenniumPuzzle(puzzleIndex);
        return ActivePuzzle;
    }

    /// <summary>Opens the interactive Millennium Puzzle chamber overlay for puzzle <paramref name="puzzleIndex"/> (0..19).</summary>
    public Wild3MillenniumPuzzle OpenMillenniumPuzzleOverlay(int puzzleIndex = 0)
    {
        Wild3MillenniumPuzzle puzzle = StartMillenniumPuzzle(puzzleIndex);
        _puzzleCursorX = 1;
        _puzzleCursorY = 1;
        _puzzleGrabbed = false;
        if (_puzzlePanel is not null) _puzzlePanel.Visible = true;
        RefreshMillenniumPuzzleOverlay();
        return puzzle;
    }

    /// <summary>Closes the interactive Millennium Puzzle chamber overlay.</summary>
    public void CloseMillenniumPuzzleOverlay()
    {
        _puzzleGrabbed = false;
        if (_puzzlePanel is not null) _puzzlePanel.Visible = false;
    }

    /// <summary>Moves the puzzle cursor or pushes the grabbed colored block by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public void StepMillenniumPuzzleCursor(int dx, int dy)
    {
        if (ActivePuzzle is not { } puzzle) return;
        if (_puzzleGrabbed)
        {
            if (puzzle.PushBlock(_puzzleCursorX, _puzzleCursorY, dx, dy))
            {
                _puzzleCursorX = Math.Clamp(_puzzleCursorX + dx, 0, Wild3MillenniumPuzzle.GridSize - 1);
                _puzzleCursorY = Math.Clamp(_puzzleCursorY + dy, 0, Wild3MillenniumPuzzle.GridSize - 1);
                _puzzleGrabbed = puzzle.CellAt(_puzzleCursorX, _puzzleCursorY) is not (Wild3PuzzleCell.Empty or Wild3PuzzleCell.Wall);
                if (puzzle.Solved)
                {
                    puzzle.ClaimReward(_content.World);
                    PlaySfxClip(_content.LoadSfxClip(7));
                }
                else
                {
                    PlaySfxClip(_content.LoadSfxClip(4));
                }
            }
            else
            {
                _puzzleGrabbed = false;
            }
        }
        else
        {
            _puzzleCursorX = Math.Clamp(_puzzleCursorX + dx, 0, Wild3MillenniumPuzzle.GridSize - 1);
            _puzzleCursorY = Math.Clamp(_puzzleCursorY + dy, 0, Wild3MillenniumPuzzle.GridSize - 1);
        }
        RefreshMillenniumPuzzleOverlay();
    }

    private void RefreshMillenniumPuzzleOverlay()
    {
        if (_puzzleLabel is null || ActivePuzzle is not { } puzzle) return;
        var lines = new List<string>
        {
            $"=== MILLENNIUM PUZZLE #{puzzle.PuzzleIndex + 1:00}/20 ===   Solved: {_content.World.SolvedPuzzleCount}/20   Time: {puzzle.RemainingSeconds:0}s   Moves: {puzzle.Moves}",
            "------------------------------------------------------------------",
        };
        for (int y = 0; y < Wild3MillenniumPuzzle.GridSize; y++)
        {
            var row = new System.Text.StringBuilder("    ");
            for (int x = 0; x < Wild3MillenniumPuzzle.GridSize; x++)
            {
                string sym = puzzle.CellAt(x, y) switch
                {
                    Wild3PuzzleCell.Wall => "###",
                    Wild3PuzzleCell.Red => "[R]",
                    Wild3PuzzleCell.Blue => "[B]",
                    Wild3PuzzleCell.Green => "[G]",
                    Wild3PuzzleCell.Yellow => "[Y]",
                    _ => " . ",
                };
                bool isCur = x == _puzzleCursorX && y == _puzzleCursorY;
                row.Append(isCur ? (_puzzleGrabbed ? $"*{sym}*" : $">{sym}<") : $" {sym} ");
            }
            lines.Add(row.ToString());
        }
        lines.Add("------------------------------------------------------------------");
        lines.Add(puzzle.Solved
            ? $"CHAMBER CLEARED! Claimed +{500 + puzzle.PuzzleIndex * 250}G & +1 Gimel Coin!  [L1/R1] Next  [Cross] Close"
            : "[D-Pad] Move/Push  [Circle] Grab/Drop Block  [Square] Reset  [L1/R1] Puzzle  [Cross] Close");
        _puzzleLabel.Text = string.Join("\n", lines);
    }

    /// <summary>ARM Meister workshop: upgrades <paramref name="stat"/> on the active party leader's ARM.</summary>
    public int UpgradeActiveDrifterArm(Wild3ArmStat stat)
    {
        int spent = _content.World.UpgradeArmStat(_content.World.ActiveLeaderIndex, stat);
        if (spent > 0) { PlaySfxClip(_content.LoadSfxClip(7)); RefreshCampMenu(); }
        return spent;
    }

    /// <summary>ARM Meister workshop: refunds all ARM stat upgrades on the active party leader.</summary>
    public int RefundActiveDrifterArm()
    {
        int refunded = _content.World.RefundArmUpgrades(_content.World.ActiveLeaderIndex);
        if (refunded > 0) { PlaySfxClip(_content.LoadSfxClip(4)); RefreshCampMenu(); }
        return refunded;
    }

    /// <summary>
    /// Starts an Abyss floor battle (floors 1..100, culminating in Floor 100 superboss Ragu O Ragla #397),
    /// recording <see cref="Wild3World.ClearAbyssFloor"/> on victory.
    /// </summary>
    public Scenes.Battle.BattleScene StartAbyssFloorBattle(int floor)
    {
        int clamped = Math.Clamp(floor, 1, 100);
        int[] formation = clamped == 100
            ? [397]
            : [Math.Clamp(80 + clamped * 2, 1, Wild3Catalog.MonsterCount - 1), Math.Clamp(81 + clamped * 2, 1, Wild3Catalog.MonsterCount - 1)];
        Scenes.Battle.BattleScene battle = StartBattleOverlay(formation);
        battle.BattleFinished += outcome =>
        {
            if (outcome == Wild3BattleOutcome.Victory)
                _content.World.ClearAbyssFloor(clamped);
        };
        return battle;
    }

    /// <summary>
    /// Starts one of Filgaia's 10 Telepath Tower battles (<paramref name="towerIndex"/> 0..9),
    /// recording <see cref="Wild3World.ClearTelepathTower"/> on victory.
    /// </summary>
    public Scenes.Battle.BattleScene StartTelepathTowerBattle(int towerIndex)
    {
        int clamped = Math.Clamp(towerIndex, 0, 9);
        int bossId = Math.Clamp(150 + clamped * 12, 1, Wild3Catalog.MonsterCount - 1);
        Scenes.Battle.BattleScene battle = StartBattleOverlay(bossId);
        battle.BattleFinished += outcome =>
        {
            if (outcome == Wild3BattleOutcome.Victory)
                _content.World.ClearTelepathTower(clamped);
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
    public Scenes.Battle.BattleScene StartBattleOverlay(params int[] monsterIds)
    {
        if (_activeBattleOverlay is not null && GodotObject.IsInstanceValid(_activeBattleOverlay))
            return _activeBattleOverlay;
        _encounterWarningActive = false;
        _encounterWarningTimer = 0f;
        RefreshEcnHud();
        if (_bgmPlayer is not null && _bgmPlayer.Playing)
            _bgmPlayer.StreamPaused = true;
        if (_compassPanel is not null) _compassPanel.Visible = false;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        var battle = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
        _activeBattleOverlay = battle;
        AddChild(battle);
        battle.StartEncounter(monsterIds);
        battle.ConfigureArenaTheme(StageName, InOverworld);
        battle.BattleFinished += outcome =>
        {
            if (_activeBattleOverlay == battle) _activeBattleOverlay = null;
            _launchedBattleFormation = -1;
            _eventHost?.ClearActiveBattle();
            if (GodotObject.IsInstanceValid(battle)) battle.QueueFree();
            if (_ecnLabel is not null) _ecnLabel.Visible = false;
            UpdateCompassHud();
            if (outcome == Wild3BattleOutcome.Defeat)
            {
                ReturnToTitle();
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
                        if (_bgmPlayer is not null) { _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb; _bgmPlayer.StreamPaused = false; }
                        OpenPrologueSelect();
                        return;
                    }
                    // All 4 prologues complete: converge all 4 Drifters on the Runaway Express for the Janus/Dario/Romero finale!
                    if (_content.Catalog is { } cat) _content.World.ConvergeFullParty(cat);
                    Load("d50.bin", 910);
                    SpawnStandoffDrifters();
                    ShowChapterTitleCard("RUNAWAY EXPRESS", "Fateful Encounter — Janus Cascade");
                    StartBattleOverlay(Wild3World.StoryBossFormation(Wild3StoryBeat.TrainHeistJanus));
                    return;
                }
                int[] janusForm = Wild3World.StoryBossFormation(Wild3StoryBeat.TrainHeistJanus);
                if (monsterIds.Length == janusForm.Length && monsterIds.SequenceEqual(janusForm))
                {
                    _content.World.AdvanceStoryBeat(Wild3StoryBeat.Chapter1Filgaia);
                    if (_bgmPlayer is not null) { _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb; _bgmPlayer.StreamPaused = false; }
                    ShowChapterTitleCard("CHAPTER 1", "The World of Filgaia");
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
            if (_bgmPlayer is not null) { _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb; _bgmPlayer.StreamPaused = false; }
            if (_sfxPlayer is not null) _sfxPlayer.VolumeDb = _content.EffectiveSfxVolumeDb;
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

    public override void _ExitTree()
    {
        if (_bgmPlayer is not null) { _bgmPlayer.Stop(); _bgmPlayer.Stream = null; }
        if (_sfxPlayer is not null) { _sfxPlayer.Stop(); _sfxPlayer.Stream = null; }
    }

    private void UpdateDialoguePortrait(int portraitId, string speaker)
    {
        if (_portraitFrame is null || _portraitRect is null || _portraitInitial is null) return;
        int drifterSlot = speaker switch
        {
            "Virginia" or "Young Girl" => 0,
            "Jet" => 1,
            "Clive" => 2,
            "Gallows" => 3,
            _ => (portraitId is >= 0 and <= 3 ? portraitId : -1),
        };
        bool show = drifterSlot >= 0;
        _portraitFrame.Visible = show;
        if (!show) return;
        int slot = drifterSlot;
        Texture2D? portrait = _content.LoadPortraitTile(slot);
        if (portrait is not null)
            _portraitRect.Texture = portrait;
        string tag = speaker.Length > 0 ? speaker : $"#{portraitId}";
        _portraitInitial.Text = tag.Length > 8 ? tag[..8] : tag;
        _portraitInitial.Visible = portrait is null;
        Color accent = speaker switch
        {
            "Virginia" or "Young Girl" => new Color(0.95f, 0.42f, 0.52f),
            "Jet" => new Color(0.96f, 0.72f, 0.28f),
            "Clive" => new Color(0.45f, 0.72f, 0.96f),
            "Gallows" => new Color(0.38f, 0.88f, 0.62f),
            _ => new Color(0.95f, 0.78f, 0.34f),
        };
        if (_portraitFrame.GetThemeStylebox("panel") is StyleBoxFlat sb)
            sb.BorderColor = accent;
        if (_speakerLabel is not null)
            _speakerLabel.Modulate = accent;
        if (_speakerDivider is not null)
            _speakerDivider.Color = new Color(accent.R, accent.G, accent.B, 0.75f);
    }

    private void UpdateCompassHud()
    {
        if (_compassPanel is null || _compassLabel is null) return;
        bool overlayActive = _openingCutsceneActive
            || PrologueSelectOpen
            || (_dialoguePanel?.Visible ?? false)
            || (_campPanel?.Visible ?? false)
            || (_shopPanel?.Visible ?? false)
            || (_worldMapPanel?.Visible ?? false)
            || BattleOverlayOpen
            || EndingMoviePlaying;
        _compassPanel.Visible = !overlayActive;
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

        float yaw = _field.Camera is { } cam ? cam.GlobalRotation.Y : 0f;
        float deg = (yaw * (180f / MathF.PI) % 360f + 360f) % 360f;
        string heading = CompassDirs[(int)MathF.Floor((deg + 22.5f) / 45f) % 8];

        if (_compassPanel is not null)
            _compassPanel.Visible = InOverworld && !_openingCutsceneActive && !PrologueSelectOpen ;
        if (InOverworld)
        {
            int found = 0;
            string nearest = "Press [L2] Radar to reveal";
            float bestDist = float.MaxValue;
            Vector3 pPos = _field.Actors.TryGetValue("0", out Node3D? p) ? p.Position : Vector3.Zero;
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
            string mountTag = _content.World.ActiveTransport != Wild3Transport.Foot ? $" ({_content.World.ActiveTransport})" : "";
            _compassLabel.Text = $"[{heading}] FILGAIA{mountTag}  Landmarks {found}/{FilgaiaLandmarks.Length}\nNearest: {nearest}";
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

    private void SpawnStageFieldProps3D(Wild3StageMesh? ground = null)
    {
        if (_stagePropsRoot is not null && GodotObject.IsInstanceValid(_stagePropsRoot))
            _stagePropsRoot.QueueFree();
        _stagePropsRoot = null;
        _stageChestNode = null;
        _stageChestLid = null;
        if (_openingCutsceneActive || string.Equals(StageName, "d50.bin", StringComparison.OrdinalIgnoreCase)) return;
        _saveGemNode = null;
        _saveGemCrystal = null;
        _stageChestId = -1;
        if (InOverworld) return;

        _stagePropsRoot = new Node3D { Name = "StageFieldProps", Visible = false };
        Vector3 origin = _field.Actors.TryGetValue("0", out Node3D? pNode) ? pNode.Position : Vector3.Zero;
        _stageChestId = Math.Abs((StageName.Length > 0 ? StageName : "stage").GetHashCode()) % 318;
        bool opened = _content.World.IsChestOpened(_stageChestId);

        var chestWood = CreateCelMaterial(new Color(0.36f, 0.21f, 0.11f), 0.52f);
        var goldTrim = CreateCelMaterial(new Color(0.64f, 0.48f, 0.20f), 0.38f);

        // 1. Interactive 3D Treasure Chest (grounded on a real floor tile in static rooms)
        float chestX = origin.X + 26f, chestZ = origin.Z - 14f;
        float chestY = SampleGroundSurfaceY(ground, chestX, chestZ, origin.Y);
        bool PropFootprintClear(float px, float pz, float refY, float halfR, out float floorY)
        {
            floorY = refY;
            if (!TrySampleRoomFloorY(px, pz, refY, out float cy) || MathF.Abs(cy - refY) > 12f) return false;
            if (!TrySampleRoomFloorY(px - halfR, pz, cy, out float ly) || MathF.Abs(ly - cy) > 4f) return false;
            if (!TrySampleRoomFloorY(px + halfR, pz, cy, out float ry) || MathF.Abs(ry - cy) > 4f) return false;
            if (!TrySampleRoomFloorY(px, pz - halfR, cy, out float by) || MathF.Abs(by - cy) > 4f) return false;
            if (!TrySampleRoomFloorY(px, pz + halfR, cy, out float fy2) || MathF.Abs(fy2 - cy) > 4f) return false;
            for (int bi = 0; bi < _roomLosBlockers.Count; bi++)
            {
                var b = _roomLosBlockers[bi];
                if (b.X1 >= px - halfR && b.X0 <= px + halfR && b.Y1 >= cy + 3f && b.Y0 <= cy + 24f && b.Z1 >= pz - halfR && b.Z0 <= pz + halfR)
                    return false;
            }
            floorY = cy;
            return true;
        }
        bool chestGrounded = !_hasStaticRoomBounds;
        if (_hasStaticRoomBounds)
        {
            (float dx, float dz)[] chestOffsets = [(-26f, -8f), (26f, -8f), (-24f, 10f), (24f, 10f), (-36f, -6f), (36f, -6f), (-22f, 0f), (22f, 0f), (-18f, -6f), (-18f, 6f), (18f, -6f), (18f, 6f), (-14f, 0f), (14f, 0f), (0f, -18f), (0f, 18f)];
            foreach ((float dx, float dz) in chestOffsets)
            {
                if (PropFootprintClear(origin.X + dx, origin.Z + dz, origin.Y, 6f, out float fy))
                {
                    chestX = origin.X + dx; chestZ = origin.Z + dz; chestY = fy;
                    chestGrounded = true;
                    break;
                }
            }
            if (!chestGrounded)
            {
                foreach ((float dx, float dz) in chestOffsets)
                {
                    if (TrySampleRoomFloorY(origin.X + dx, origin.Z + dz, origin.Y, out float fy) && MathF.Abs(fy - origin.Y) <= 12f)
                    {
                        chestX = origin.X + dx; chestZ = origin.Z + dz; chestY = fy;
                        chestGrounded = true;
                        break;
                    }
                }
            }
            if (!chestGrounded)
            {
                chestX = origin.X - 14f; chestZ = origin.Z; chestY = origin.Y;
            }
        }
        _retailChestBaseMesh ??= BuildRetailMapPropMesh(9, 9);
        _retailChestLidMesh ??= BuildRetailMapPropMesh(9, 10);
        _stageChestNode = new Node3D { Name = "StageTreasureChest", Position = new Vector3(chestX, chestY, chestZ), Scale = new Vector3(0.68f, 0.68f, 0.68f) };
        _stageChestNode.AddChild(new MeshInstance3D
        {
            Name = "ChestGroundShadow",
            Mesh = new QuadMesh { Size = new Vector2(18f, 18f), Orientation = PlaneMesh.OrientationEnum.Y },
            Position = new Vector3(0f, 0.35f, 0f),
            MaterialOverride = GetSoftShadowMaterial(),
        });
        _stageChestNode.AddChild(new MeshInstance3D
        {
            Name = "ChestHalo",
            Visible = false,
            Mesh = new TorusMesh { InnerRadius = 7.4f, OuterRadius = 8.4f },
            Position = new Vector3(0f, 0.4f, 0f),
            MaterialOverride = CreateEmissiveMaterial(new Color(1.0f, 0.86f, 0.30f, 0.80f), new Color(1.0f, 0.82f, 0.24f), 1.4f, alpha: true),
        });
        if (_retailChestBaseMesh is not null && _retailChestLidMesh is not null)
        {
            const float cScale = 0.28f;
            _stageChestNode.AddChild(new MeshInstance3D
            {
                Name = "RetailChestBase",
                Mesh = _retailChestBaseMesh,
                Scale = new Vector3(cScale, cScale, cScale),
                Position = new Vector3(0f, 32f * cScale, 18.5f * cScale),
            });
            _stageChestLid = new Node3D { Name = "ChestLid", Position = new Vector3(0f, 32f * cScale, 18.5f * cScale) };
            _stageChestLid.AddChild(new MeshInstance3D
            {
                Name = "RetailChestLid",
                Mesh = _retailChestLidMesh,
                Scale = new Vector3(cScale, cScale, cScale),
            });
        }
        else
        {
            _stageChestNode.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(11f, 7f, 8f) },
                Position = new Vector3(0f, 3.5f, 0f),
                MaterialOverride = chestWood,
            });
            _stageChestLid = new Node3D { Name = "ChestLid", Position = new Vector3(0f, 7f, -4f) };
            _stageChestLid.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(11.2f, 2.8f, 8.2f) },
                Position = new Vector3(0f, 1.4f, 4f),
                MaterialOverride = goldTrim,
            });
        }
        if (opened) _stageChestLid.RotationDegrees = new Vector3(-75f, 0f, 0f);
        _stageChestNode.AddChild(_stageChestLid);
        _stageChestNode.AddChild(new Label3D
        {
            Name = "ChestTag",
            Text = "Chest",
            Visible = false,
            Position = new Vector3(0f, 15f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.14f,
            FontSize = 36,
            Modulate = new Color(1.0f, 0.90f, 0.42f),
            OutlineModulate = Colors.Black,
            OutlineSize = 8,
        });
        _stagePropsRoot.AddChild(_stageChestNode);

        // 2. Spinning Blue Crystal Save Gem (grounded on a real floor tile in static rooms)
        float gemX = origin.X - 26f, gemZ = origin.Z - 14f;
        float gemY = SampleGroundSurfaceY(ground, gemX, gemZ, origin.Y);
        if (_hasStaticRoomBounds)
        {
            (float dx, float dz)[] gemOffsets = [(-44f, -12f), (-34f, 18f), (34f, -12f), (34f, 18f), (-48f, 6f), (48f, 6f), (-28f, -22f), (28f, -22f), (40f, 0f), (-40f, 0f)];
            bool placedGem = false;
            foreach ((float dx, float dz) in gemOffsets)
            {
                float gx = origin.X + dx, gz = origin.Z + dz;
                float distSq = (gx - chestX) * (gx - chestX) + (gz - chestZ) * (gz - chestZ);
                if (distSq < 22f * 22f) continue;
                if (PropFootprintClear(gx, gz, origin.Y, 6f, out float fy))
                {
                    gemX = gx; gemZ = gz; gemY = fy;
                    placedGem = true;
                    break;
                }
            }
            if (!placedGem)
            {
                foreach ((float dx, float dz) in gemOffsets)
                {
                    float gx = origin.X + dx, gz = origin.Z + dz;
                    float distSq = (gx - chestX) * (gx - chestX) + (gz - chestZ) * (gz - chestZ);
                    if (distSq < 22f * 22f) continue;
                    if (TrySampleRoomFloorY(gx, gz, origin.Y, out float fy) && MathF.Abs(fy - origin.Y) <= 12f)
                    {
                        gemX = gx; gemZ = gz; gemY = fy;
                        break;
                    }
                }
            }
        }
        _saveGemNode = new Node3D { Name = "StageSaveGem", Position = new Vector3(gemX, gemY, gemZ), Scale = new Vector3(0.68f, 0.68f, 0.68f) };
        var pedMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.40f, 0.38f),
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 0.85f,
        };
        var pedTrimMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.52f, 0.46f),
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 0.78f,
        };
        _saveGemNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 7.2f, BottomRadius = 8.0f, Height = 2.4f, RadialSegments = 12 },
            Position = new Vector3(0f, 1.2f, 0f),
            MaterialOverride = pedTrimMat,
        });
        _saveGemNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 5.2f, BottomRadius = 6.4f, Height = 5.4f, RadialSegments = 12 },
            Position = new Vector3(0f, 5.1f, 0f),
            MaterialOverride = pedMat,
        });
        _saveGemNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 5.8f, BottomRadius = 5.4f, Height = 1.2f, RadialSegments = 12 },
            Position = new Vector3(0f, 8.2f, 0f),
            MaterialOverride = pedTrimMat,
        });
        var gemMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.28f, 0.78f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.22f, 0.68f, 1.0f),
            EmissionEnergyMultiplier = 1.8f,
            Roughness = 0.15f,
        };
        _saveGemNode.AddChild(new MeshInstance3D
        {
            Name = "SaveGemGroundShadow",
            Mesh = new QuadMesh { Size = new Vector2(20f, 20f), Orientation = PlaneMesh.OrientationEnum.Y },
            Position = new Vector3(0f, 0.35f, 0f),
            MaterialOverride = GetSoftShadowMaterial(),
        });
        _saveGemNode.AddChild(new MeshInstance3D
        {
            Name = "SaveGemAuraRing",
            Visible = false,
            Mesh = new TorusMesh { InnerRadius = 8.2f, OuterRadius = 9.4f },
            Position = new Vector3(0f, 0.4f, 0f),
            MaterialOverride = CreateEmissiveMaterial(new Color(0.28f, 0.88f, 1.0f, 0.85f), new Color(0.24f, 0.82f, 1.0f), 1.7f, alpha: true),
        });
        _saveGemCrystal = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 4.2f, Height = 7.5f, RadialSegments = 6 },
            Position = new Vector3(0f, 17.5f, 0f),
            MaterialOverride = gemMat,
        };
        _saveGemCrystal.AddChild(new MeshInstance3D
        {
            Name = "LowerCrystal",
            Mesh = new CylinderMesh { TopRadius = 4.2f, BottomRadius = 0.05f, Height = 7.5f, RadialSegments = 6 },
            Position = new Vector3(0f, -7.5f, 0f),
            MaterialOverride = gemMat,
        });
        _saveGemNode.AddChild(_saveGemCrystal);
        _saveGemNode.AddChild(new Label3D
        {
            Name = "SaveGemTag",
            Text = "Save Gem",
            Visible = false,
            Position = new Vector3(0f, 25f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.14f,
            FontSize = 36,
            Modulate = new Color(0.58f, 0.92f, 1.0f),
            OutlineModulate = Colors.Black,
            OutlineSize = 8,
        });
        _stagePropsRoot.AddChild(_saveGemNode);

        // 3. Real decoded PS2 3D field object mesh from STG/STGOBJ.BIN (entries 40 / 30 / 25) textured with sheet 0
        int[] relicSlots = [40, 30, 25, 35];
        int pickSlot = relicSlots[Math.Abs((StageName.Length > 0 ? StageName : "stage").GetHashCode()) % relicSlots.Length];
        ArrayMesh? relicMesh = _content.LoadStageObjectMesh(pickSlot)
            ?? _content.LoadStageObjectMesh(40)
            ?? _content.LoadStageObjectMesh(30);
        if (relicMesh is not null)
        {
            Aabb bounds = relicMesh.GetAabb();
            float maxDim = Math.Max(1f, Math.Max(bounds.Size.X, Math.Max(bounds.Size.Y, bounds.Size.Z)));
            float sc = 18f / maxDim;
            var relicMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.96f, 0.90f, 0.78f),
                VertexColorUseAsAlbedo = true,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
                Roughness = 0.75f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            var relicNode = new Node3D { Name = "StageRetailObject3D", Visible = false, Position = origin + new Vector3(0f, 0f, -26f) };
            relicNode.AddChild(new MeshInstance3D
            {
                Mesh = relicMesh,
                Scale = new Vector3(sc, sc, sc),
                Position = new Vector3(-bounds.GetCenter().X * sc, -bounds.Position.Y * sc, -bounds.GetCenter().Z * sc),
                MaterialOverride = relicMat,
            });
            _stagePropsRoot.AddChild(relicNode);
        }

        _field.AddChild(_stagePropsRoot);
    }

    /// <summary>Interacts with the nearest stage 3D Treasure Chest or Save Gem within <paramref name="maxDistance"/>.</summary>
    public string TryInteractStageProp(float maxDistance = 42f)
    {
        if (InOverworld) return "";
        Vector3 pPos = _field.Actors.TryGetValue("0", out Node3D? pNode) ? pNode.Position : Vector3.Zero;
        if (_stageChestNode is not null && GodotObject.IsInstanceValid(_stageChestNode)
            && _stageChestId >= 0 && !_content.World.IsChestOpened(_stageChestId)
            && pPos.DistanceTo(_stageChestNode.Position) <= maxDistance)
        {
            if (_content.World.OpenChest(_stageChestId, 1, 1))
            {
                _content.World.Gella += 150;
                if (_stageChestLid is not null && GodotObject.IsInstanceValid(_stageChestLid))
                    _stageChestLid.RotationDegrees = new Vector3(-75f, 0f, 0f);
                if (_stageChestNode.GetNodeOrNull<Label3D>("ChestTag") is { } chestTag)
                    chestTag.Visible = false;
                if (_stageChestNode.GetNodeOrNull<Node3D>("ChestHalo") is { } chestHalo)
                    chestHalo.Visible = false;
                _campStatus = $"Opened Chest! +Heal Berry & +150 Gella ({_content.World.OpenedChestCount}/318)";
                RefreshEcnHud();
                return _campStatus;
            }
        }
        if (_saveGemNode is not null && GodotObject.IsInstanceValid(_saveGemNode)
            && pPos.DistanceTo(_saveGemNode.Position) <= maxDistance)
        {
            _content.World.RestAtInn(0);
            ReloadAllCampArms();
            SaveFromCamp();
            _campStatus = "Save Gem: Party HP/ARM restored & saved to Slot 0!";
            RefreshEcnHud();
            return _campStatus;
        }
        return "";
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
        string[] parts = cleaned.Split('@', StringSplitOptions.RemoveEmptyEntries);
        var pages = new List<string>(parts.Length);
        foreach (string part in parts)
        {
            string trimmed = part.Trim();
            if (trimmed.Length > 0) pages.Add(trimmed);
        }
        return pages.Count > 0 ? pages.ToArray() : [cleaned];
    }

    private void ShowCurrentDialoguePage()
    {
        if (_dialogueLabel is null || _dialoguePanel is null) return;
        string page = _dialoguePageIndex >= 0 && _dialoguePageIndex < _dialoguePages.Length ? _dialoguePages[_dialoguePageIndex] : "";
        string wrapped = _content.RetailFont is { } rf ? rf.WrapText(page, 370f, Wild3FontFace.Compact16) : page;
        _dialogueLabel.Text = wrapped;
        _dialogueRevealChars = 0f;
        _dialogueLabel.VisibleCharacters = 0;
        bool show = HasDialogueLetters(wrapped);
        _dialoguePanel.Visible = show;
        if (show) UpdateSpeechBalloonPosition();
        else
        {
            if (_dialogueTail is not null) _dialogueTail.Visible = false;
            if (_dialogueTailOutline is not null) _dialogueTailOutline.Visible = false;
        }
    }

    private void UpdateSpeechBalloonPosition()
    {
        if (_dialoguePanel is null || !_dialoguePanel.Visible) return;
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
        if (vp.X < 320f || vp.Y < 200f) vp = new Vector2(1280f, 720f);
        Vector2 panelSize = _dialoguePanel.GetCombinedMinimumSize();
        float bw = Math.Clamp(MathF.Max(panelSize.X, 360f), 340f, 450f);
        float bh = Math.Clamp(MathF.Max(panelSize.Y, 88f), 88f, 190f);
        _dialoguePanel.Size = new Vector2(bw, bh);

        // Resolve the 3D world head anchor of the active speaker for Wild Arms 3 comic speech balloons.
        Node3D? speakerNode = null;
        float headOffsetY = 98f;
        if (_activeDialogueSpeaker.Equals("Attendant", StringComparison.OrdinalIgnoreCase)
            || _activeDialogueSpeaker.Equals("Tony", StringComparison.OrdinalIgnoreCase))
        {
            speakerNode = _field?.GetNodeOrNull<Node3D>("RetailTrainAttendant");
            headOffsetY = 104f;
        }
        else if (_activeDialogueSpeaker.Equals("Young Girl", StringComparison.OrdinalIgnoreCase)
            || _activeDialogueSpeaker.Equals("Virginia", StringComparison.OrdinalIgnoreCase))
        {
            if (_field is not null && _field.Actors.TryGetValue("0", out Node3D? p0))
                speakerNode = p0;
            headOffsetY = _cutsceneSeated ? 86f : 102f;
        }
        else if (_activeDialogueSpeaker.Equals("Jet", StringComparison.OrdinalIgnoreCase))
            speakerNode = _field?.GetNodeOrNull<Node3D>("StandoffDrifter_1");
        else if (_activeDialogueSpeaker.Equals("Clive", StringComparison.OrdinalIgnoreCase))
            speakerNode = _field?.GetNodeOrNull<Node3D>("StandoffDrifter_2");
        else if (_activeDialogueSpeaker.Equals("Gallows", StringComparison.OrdinalIgnoreCase))
            speakerNode = _field?.GetNodeOrNull<Node3D>("StandoffDrifter_3");

        Camera3D? cam = _field?.Camera;
        if (speakerNode is not null && cam is not null)
        {
            Vector3 headWorld = speakerNode.GlobalPosition + new Vector3(0f, headOffsetY, 0f);
            if (!cam.IsPositionBehind(headWorld))
            {
                Vector2 sp = cam.UnprojectPosition(headWorld);
                float bx;
                float by;
                if (sp.Y < bh + 44f)
                {
                    // Foreground speaker's head is near the top of the frame: place balloon cleanly beside their head.
                    bool placeLeft = sp.X > vp.X * 0.36f;
                    bx = placeLeft
                        ? Math.Clamp(sp.X - bw - 56f, 20f, vp.X - bw - 20f)
                        : Math.Clamp(sp.X + 76f, 20f, vp.X - bw - 20f);
                    by = 20f;
                }
                else
                {
                    bx = Math.Clamp(sp.X - bw * 0.5f, 24f, vp.X - bw - 24f);
                    by = Math.Clamp(sp.Y - bh - 34f, 20f, vp.Y - bh - 92f);
                }
                _dialoguePanel.Position = new Vector2(bx, by);
                if (_dialogueTail is not null && _dialogueTailOutline is not null)
                {
                    float tipX = Math.Clamp(sp.X, bx - 44f, bx + bw + 44f);
                    float tipY = Math.Clamp(sp.Y - 2f, by + bh + 16f, by + bh + 44f);
                    float baseY = by + bh - 2f;
                    float leftX = Math.Clamp(tipX - 16f, bx + 22f, bx + bw - 48f);
                    float rightX = leftX + 26f;
                    _dialogueTailOutline.Polygon =
                    [
                        new Vector2(leftX - 3f, baseY),
                        new Vector2(rightX + 3f, baseY),
                        new Vector2(tipX, tipY + 4f),
                    ];
                    _dialogueTail.Polygon =
                    [
                        new Vector2(leftX, baseY - 2f),
                        new Vector2(rightX, baseY - 2f),
                        new Vector2(tipX, tipY),
                    ];
                    _dialogueTailOutline.Visible = true;
                    _dialogueTail.Visible = true;
                }
                return;
            }
        }

        // PA announcement / narration (no on-screen speaker): float top-left clear of seated Virginia with no tail.
        _dialoguePanel.Position = new Vector2(44f, 20f);
        if (_dialogueTail is not null) _dialogueTail.Visible = false;
        if (_dialogueTailOutline is not null) _dialogueTailOutline.Visible = false;
    }

    private void StartD50OpeningCutscene()
    {
        _openingCutsceneActive = true;
        _openingCutsceneStep = 0;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        if (_dialoguePromptLabel is not null) _dialoguePromptLabel.Text = "[Circle / Enter] Next   [Esc] Skip";
        // Retail Beat 0 (slice 907, ev[3]): New Runaway Express steam locomotive and passenger cars roaring across Filgaia.
        _cutsceneMoveGoal = null;
        _cutsceneSeated = false;
        Load("d50.bin", 907);
        if (_field.Actors.TryGetValue("0", out Node3D? p907))
        {
            p907.Position = Vector3.Zero;
            p907.Visible = false;
        }
        // Spawn soft drifting steam puffs rising from the locomotive stack as it crosses Filgaia.
        if (_field.GetNodeOrNull<Node3D>("LocomotiveSteamRoot") is { } oldSteam) oldSteam.QueueFree();
        var steamRoot = new Node3D { Name = "LocomotiveSteamRoot" };
        var steamGrad = new Gradient
        {
            Offsets = [0.0f, 0.35f, 0.70f, 1.0f],
            Colors =
            [
                new Color(0.95f, 0.88f, 0.80f, 0.42f),
                new Color(0.88f, 0.78f, 0.68f, 0.24f),
                new Color(0.75f, 0.62f, 0.52f, 0.06f),
                new Color(0.70f, 0.55f, 0.45f, 0f),
            ],
        };
        var steamTex = new GradientTexture2D
        {
            Gradient = steamGrad,
            Width = 96,
            Height = 96,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
        };
        var steamMat = new StandardMaterial3D
        {
            AlbedoTexture = steamTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        var steamQuad = new QuadMesh { Size = new Vector2(148f, 118f) };
        for (int si = 0; si < 16; si++)
        {
            float frac = si / 16f;
            float scVal = 0.55f + frac * 1.55f;
            steamRoot.AddChild(new MeshInstance3D
            {
                Mesh = steamQuad,
                MaterialOverride = steamMat,
                Position = new Vector3(1530f - frac * 620f, 18f + frac * 135f + MathF.Sin(si * 1.7f) * 10f, MathF.Sin(si) * 20f),
                Scale = new Vector3(scVal, scVal, scVal),
            });
        }
        _field.AddChild(steamRoot);
        // Spawn spinning retail Slice 907 train wheels (sm[19..21]) beneath the locomotive and passenger cars.
        if (_field.GetNodeOrNull<Node3D>("LocomotiveWheelsRoot") is { } oldWheels) oldWheels.QueueFree();
        var wheelsRoot = new Node3D { Name = "LocomotiveWheelsRoot" };
        ArrayMesh? bigWheel = BuildRetailMapPropMesh(907, 19);
        ArrayMesh? midWheel = BuildRetailMapPropMesh(907, 20);
        if (bigWheel is not null || midWheel is not null)
        {
            float[] wheelXs = [1510f, 1340f, 1170f, 980f, 360f, -360f, -1080f];
            for (int wi = 0; wi < wheelXs.Length; wi++)
            {
                ArrayMesh? wm = (wi < 3 ? bigWheel : midWheel) ?? bigWheel ?? midWheel;
                if (wm is null) continue;
                Aabb wb = wm.GetAabb();
                Vector3 wc = wb.GetCenter();
                var wNode = new Node3D
                {
                    Name = $"TrainWheel_{wi}",
                    Position = new Vector3(wheelXs[wi], -262f, 0f),
                };
                wNode.AddChild(new MeshInstance3D
                {
                    Mesh = wm,
                    Position = new Vector3(-wc.X, -wc.Y, -wc.Z),
                });
                wheelsRoot.AddChild(wNode);
            }
        }
        _field.AddChild(wheelsRoot);
        // Spawn scrolling railroad ties and desert scrub/rocks rushing past the train along -X.
        if (_field.GetNodeOrNull<Node3D>("TrainScrollingSceneryRoot") is { } oldScroll) oldScroll.QueueFree();
        var scrollRoot = new Node3D { Name = "TrainScrollingSceneryRoot" };
        var tieMat = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.14f, 0.09f), Roughness = 0.95f };
        var tieMesh = new BoxMesh { Size = new Vector3(26f, 8f, 240f) };
        for (int ti = 0; ti < 28; ti++)
        {
            scrollRoot.AddChild(new MeshInstance3D
            {
                Mesh = tieMesh,
                MaterialOverride = tieMat,
                Position = new Vector3(-1400f + ti * 150f, -301f, 0f),
            });
        }
        // Scrolling railroad ties along the track provide crisp ground speed without synthetic rock geometry.
        _field.AddChild(scrollRoot);
        _openingExteriorTimer = 3.2f;
        _field.SetCameraScriptMode(true);
        _field.SetCameraView(new Vector3(2180f, -30f, 640f), new Vector3(680f, -145f, 0f));
        _field.Camera?.LookAtFromPosition(new Vector3(2180f, -30f, 640f), new Vector3(680f, -145f, 0f), Vector3.Up);
        RunOpeningCutsceneEvent(3);
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_chapterCard is not null) _chapterCard.Visible = false;
        UpdateCompassHud();
    }

    private void RunOpeningCutsceneEvent(int evIndex)
    {
        _suppressEventWarp = true;
        RunEvent(evIndex);
        for (int step = 0; step < 80; step++)
        {
            if (_eventVm is { WaitingForMessage: true } && HasDialogueLetters(ActiveDialogue)) break;
            if (EventStatus == ScriptStatus.Waiting) AdvanceEvent();
            else break;
        }
        _suppressEventWarp = false;
    }

    /// <summary>Advances the retail D50 opening train sequence (906 ev[4] -> 908 ev[5] -> 909 ev[6] -> 910 ev[7]) into the 4-Drifter Prologue Select.</summary>
    public void AdvanceOpeningCutscene()
    {
        if (!_openingCutsceneActive) return;
        if (_dialoguePageIndex + 1 < _dialoguePages.Length)
        {
            _dialoguePageIndex++;
            ShowCurrentDialoguePage();
            return;
        }
        _suppressEventWarp = true;
        if (_eventVm is { WaitingForMessage: true })
            AdvanceEvent();
        for (int step = 0; step < 60 && EventStatus == ScriptStatus.Waiting; step++)
        {
            if (_eventVm is { WaitingForMessage: true } && HasDialogueLetters(ActiveDialogue))
                break;
            AdvanceEvent();
        }
        _suppressEventWarp = false;

        if (_eventVm is { WaitingForMessage: true } && HasDialogueLetters(ActiveDialogue))
        {
            if (_openingCutsceneStep == 4 && ActiveDialogue.Contains("lights", StringComparison.OrdinalIgnoreCase))
                RevealStandoffDrifters();
            return;
        }

        _openingCutsceneStep++;
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        if (_openingCutsceneStep >= D50OpeningEvents.Length)
        {
            FinishOpeningCutscene();
            return;
        }
        // Probe the disc's own event script (ev[4..7]) for its retail WARP target slice before staging the scene.
        int nextEv = D50OpeningEvents[_openingCutsceneStep];
        int vmSlice = _openingCutsceneStep switch { 1 => 906, 2 => 908, 3 => 908, _ => 910 };
        if (_eventVm is not null && _eventImage is not null && nextEv < _eventImage.EventEntries.Count)
        {
            var probeWorld = new Wild3World(4096);
            var probeVm = new Wild3EventVm(probeWorld);
            var probeHost = new Wild3Host(probeWorld, null, null, null, [], []);
            ScriptMachine probeMachine = probeVm.Create(probeHost, 512, 4096);
            probeVm.Start(probeMachine, _eventImage, nextEv, StageName);
            probeMachine.Run();
            if (probeVm.PendingWarp is { MapSlice: >= 0 } w)
                vmSlice = w.MapSlice == 909 ? 908 : w.MapSlice;
        }
        if (vmSlice == 906)
        {
            // Retail Beat 1 (slice 906, ev[4]): Virginia at the first-class passenger bench reading her book during the PA deceleration announcement.
            _cutsceneMoveGoal = null;
            _cutsceneSeated = true;
            Load("d50.bin", 906);
            _field.SetCameraGeometry(132f, 56f, 0.0f, 16f);
            if (_field.Actors.TryGetValue("0", out Node3D? p906))
            {
                p906.Visible = true;
                float seatX = 50f;
                float seatZ = 138f;
                float floorY = TrySampleRoomFloorY(96f, seatZ, 0f, out float fy) ? fy : 0f;
                p906.Position = new Vector3(seatX, floorY, seatZ);
                p906.Rotation = new Vector3(0f, -MathF.PI * 0.5f, 0f);
                if (p906.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh") is { } seatMi
                    && _content.LoadVirginiaSeatedMesh(_map) is { } seatMesh)
                {
                    seatMi.Mesh = seatMesh;
                }
                if (_field.GetNodeOrNull<Node3D>("VirginiaSeatedBook") is { } oldBook) oldBook.QueueFree();
                if (BuildRetailMapPropMesh(906, 11) is { } bookMesh)
                {
                    Aabb bk = bookMesh.GetAabb();
                    Vector3 bkc = bk.GetCenter();
                    var bookNode = new Node3D
                    {
                        Name = "VirginiaSeatedBook",
                        Position = new Vector3(seatX + 17.5f, floorY + 50.5f, seatZ),
                        RotationDegrees = new Vector3(180f, 0f, 34f),
                        Scale = Vector3.One,
                    };
                    bookNode.AddChild(new MeshInstance3D
                    {
                        Mesh = bookMesh,
                        Position = new Vector3(-bkc.X, -bkc.Y, -bkc.Z),
                    });
                    _field.AddChild(bookNode);
                }
            }
            RunOpeningCutsceneEvent(4);
        }
        else if (vmSlice == 908 && _openingCutsceneStep == 2)
        {
            // Retail Beat 2 (slice 908, ev[5]): Virginia walks down the warm-lit train corridor and bumps face-to-face into Tony.
            _cutsceneSeated = false;
            if (_field.GetNodeOrNull<Node3D>("VirginiaSeatedBook") is { } prevBook)
                prevBook.QueueFree();
            Load("d50.bin", 908);
            _field.SetCameraGeometry(142f, 56f, 0.0f, 16f);
            if (_field.Actors.TryGetValue("0", out Node3D? p908))
            {
                float corridorY = TrySampleRoomFloorY(296f, 540f, 0f, out float fy) ? fy : 0f;
                p908.Position = new Vector3(282f, corridorY, 574f);
                _cutsceneMoveGoal = new Vector3(282f, corridorY, 546f);
                _cutsceneTargetYaw = -0.32f;
                SpawnRetailTrainAttendant(new Vector3(304f, corridorY, 488f), MathF.PI - 0.32f);
                _tonyMoveGoal = new Vector3(304f, corridorY, 504f);
            }
            RunOpeningCutsceneEvent(5);
        }
        else if (vmSlice == 908 && _openingCutsceneStep == 3)
        {
            // Retail Beat 3 (slice 908 doorway, ev[6]): reverse-angle shot past Tony as he tries to stop Virginia down the warm-lit corridor.
            _cutsceneSeated = false;
            if (StageSlice != 908) Load("d50.bin", 908);
            if (_field.Actors.TryGetValue("0", out Node3D? pDoor))
            {
                _cutsceneMoveGoal = new Vector3(284f, pDoor.Position.Y, 506f);
                _cutsceneTargetYaw = -0.25f;
                _tonyMoveGoal = new Vector3(308f, pDoor.Position.Y, 464f);
            }
            RunOpeningCutsceneEvent(6);
        }
        else if (vmSlice == 910)
        {
            // Retail Beat 4 (slice 910, ev[7]): Virginia smoothly walks into the Ark cargo car; the other 3 Drifters emerge on "What are all these lights?".
            _cutsceneSeated = false;
            Load("d50.bin", 910);
            SpawnStandoffDrifters(revealOthers: false);
            _field.SetCameraGeometry(215f, 50f, 0.0f, 20f);
            if (_field.Actors.TryGetValue("0", out Node3D? p910))
            {
                Vector3 standoffSpot = p910.Position;
                _cutsceneTargetYaw = p910.Rotation.Y;
                p910.Position = new Vector3(standoffSpot.X, standoffSpot.Y, standoffSpot.Z + 48f);
                _cutsceneMoveGoal = standoffSpot;
            }
            RunOpeningCutsceneEvent(7);
        }
        else
        {
            FinishOpeningCutscene();
        }
    }

    private void SpawnRetailTrainAttendant(Vector3 pos, float yaw)
    {
        if (_field.GetNodeOrNull<Node3D>("RetailTrainAttendant") is { } oldNpc) oldNpc.QueueFree();
        if (_map is null) return;
        if (_content.LoadSliceNpcMesh(_map, 910, 42, 43, 44, 45, 19, 0f) is not { } mesh) return;
        Aabb bounds = mesh.GetAabb();
        Vector3 center = bounds.GetCenter();
        var npc = new Node3D
        {
            Name = "RetailTrainAttendant",
            Position = pos,
            Rotation = new Vector3(0f, yaw, 0f),
        };
        npc.AddChild(new MeshInstance3D
        {
            Name = "AttendantMesh",
            Mesh = mesh,
            Position = new Vector3(-center.X, -bounds.Position.Y, -center.Z),
        });
        _field.AddChild(npc);
    }

    private void RevealStandoffDrifters()
    {
        for (int sid = 1; sid <= 3; sid++)
            if (_field.GetNodeOrNull<Node3D>($"StandoffDrifter_{sid}") is { } npc)
                npc.Visible = true;
        if (_field.GetNodeOrNull<Node3D>("RetailTrainAttendant") is { } tony)
        {
            _tonyMoveGoal = new Vector3(tony.Position.X + 26f, tony.Position.Y, tony.Position.Z + 12f);
            tony.Rotation = new Vector3(0f, MathF.PI * 0.62f, 0f);
            tony.Visible = true;
        }
        _arkLidOpenTarget = -76f;
        if (_field.GetNodeOrNull<OmniLight3D>("ArkCargoCrate/ArkGlowLight") is { } glow)
            glow.LightEnergy = 3.6f;
        if (_field.GetNodeOrNull<Node3D>("ArkCargoCrate/ArkLightsRoot") is { } lightsRoot)
            lightsRoot.Visible = true;
    }

    private void SpawnStandoffDrifters(bool revealOthers = true)
    {
        if (!_field.Actors.TryGetValue("0", out Node3D? p0)) return;
        Vector3 basePos = p0.Position;
        Vector3 standoffCenter = new Vector3(basePos.X, basePos.Y, basePos.Z - 48f);
        // Board up the open left-wall window in Slice 910 with retail wooden planks (sm[13]) to match "All the windows are boarded up."
        if (_field.GetNodeOrNull<Node3D>("Slice910WindowBoards") is { } oldBoards) oldBoards.QueueFree();
        if (BuildRetailMapPropMesh(910, 13) is { } boardMesh)
        {
            var boardsRoot = new Node3D { Name = "Slice910WindowBoards" };
            float[] boardYs = [basePos.Y + 122f, basePos.Y + 148f, basePos.Y + 174f];
            float[] boardTilts = [-2.5f, 1.8f, -1.5f];
            for (int bi = 0; bi < boardYs.Length; bi++)
            {
                boardsRoot.AddChild(new MeshInstance3D
                {
                    Mesh = boardMesh,
                    Position = new Vector3(76f, boardYs[bi], basePos.Z + 52f),
                    RotationDegrees = new Vector3(0f, 90f, boardTilts[bi]),
                    Scale = new Vector3(1.18f, 1.08f, 1.4f),
                });
            }
            _field.AddChild(boardsRoot);
        }
        // Spawn the retail Slice 910 classified Ark Scepter cargo crate in the center of the cargo car.
        if (_field.GetNodeOrNull<Node3D>("ArkCargoCrate") is { } oldCrate) oldCrate.QueueFree();
        _arkLidOpenTarget = revealOthers ? -76f : 0f;
        var crate = new Node3D { Name = "ArkCargoCrate", Position = standoffCenter };
        const float cs = 0.72f;
        float crateTopY = 0f;
        if (BuildRetailMapPropMesh(910, 11) is { } crateBaseMesh)
        {
            Aabb bb = crateBaseMesh.GetAabb();
            Vector3 bc = bb.GetCenter();
            crate.AddChild(new MeshInstance3D
            {
                Mesh = crateBaseMesh,
                Scale = new Vector3(cs, cs, cs),
                Position = new Vector3(-bc.X * cs, -bb.Position.Y * cs, -bc.Z * cs),
            });
            crateTopY = bb.Size.Y * cs;
        }
        if (BuildRetailMapPropMesh(910, 10) is { } crateLidMesh)
        {
            Aabb lb = crateLidMesh.GetAabb();
            Vector3 lc = lb.GetCenter();
            var lidHinge = new Node3D
            {
                Name = "ArkCrateLidHinge",
                Position = new Vector3(0f, crateTopY, -35f * cs),
                RotationDegrees = revealOthers ? new Vector3(-76f, 0f, 0f) : Vector3.Zero,
            };
            lidHinge.AddChild(new MeshInstance3D
            {
                Mesh = crateLidMesh,
                Scale = new Vector3(cs, cs, cs),
                Position = new Vector3(-lc.X * cs, -lb.Position.Y * cs, (35f - lc.Z) * cs),
            });
            crate.AddChild(lidHinge);
        }
        crate.AddChild(new OmniLight3D { Name = "ArkGlowLight", Position = new Vector3(0f, 42f, 0f), LightColor = new Color(0.75f, 0.94f, 1.0f), LightEnergy = revealOthers ? 3.6f : 0.45f, OmniRange = 200f });
        var lightsRoot = new Node3D { Name = "ArkLightsRoot", Visible = revealOthers };
        // Soft feathered radial glow textures (fade smoothly to 0 alpha at all edges — zero hard polygon silhouettes).
        var softGlowGrad = new Gradient
        {
            Offsets = [0.0f, 0.28f, 0.62f, 1.0f],
            Colors =
            [
                new Color(1f, 1f, 1f, 1f),
                new Color(1f, 1f, 1f, 0.48f),
                new Color(1f, 1f, 1f, 0.08f),
                new Color(1f, 1f, 1f, 0f),
            ],
        };
        var softGlowTex = new GradientTexture2D
        {
            Gradient = softGlowGrad,
            Width = 128,
            Height = 128,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
        };
        var shaftMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.90f, 1.0f, 0.42f),
            AlbedoTexture = softGlowTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        var shaftQuad = new QuadMesh { Size = new Vector2(72f, 138f) };
        for (int qi = 0; qi < 3; qi++)
        {
            lightsRoot.AddChild(new MeshInstance3D
            {
                Name = $"ArkLightShaft_{qi}",
                Mesh = shaftQuad,
                MaterialOverride = shaftMat,
                Position = new Vector3(0f, 78f, 0f),
                RotationDegrees = new Vector3(0f, qi * 60f, 0f),
            });
        }
        var coreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.96f, 0.80f, 0.85f),
            AlbedoTexture = softGlowTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        lightsRoot.AddChild(new MeshInstance3D
        {
            Name = "ArkCoreGlow",
            Mesh = new QuadMesh { Size = new Vector2(54f, 54f) },
            MaterialOverride = coreMat,
            Position = new Vector3(0f, 34f, 0f),
        });
        var orbMatA = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.68f, 0.95f, 1.0f, 0.95f),
            AlbedoTexture = softGlowTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        var orbMatB = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.94f, 0.65f, 0.95f),
            AlbedoTexture = softGlowTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        var orbSmall = new QuadMesh { Size = new Vector2(5.5f, 5.5f) };
        var orbMed = new QuadMesh { Size = new Vector2(9.0f, 9.0f) };
        for (int li = 0; li < 22; li++)
        {
            float ang = li * 0.85f;
            float rad = 4f + (li % 4) * 5.2f;
            lightsRoot.AddChild(new MeshInstance3D
            {
                Name = $"ArkOrb_{li}",
                Mesh = (li % 2 == 0) ? orbSmall : orbMed,
                MaterialOverride = (li % 3 == 0) ? orbMatB : orbMatA,
                Position = new Vector3(MathF.Cos(ang) * rad, 28f + (li % 6) * 14f, MathF.Sin(ang) * rad),
            });
        }
        crate.AddChild(lightsRoot);
        _field.AddChild(crate);
        if (!revealOthers)
            SpawnRetailTrainAttendant(new Vector3(standoffCenter.X + 108f, basePos.Y, standoffCenter.Z + 18f), MathF.PI * 0.56f);

        // Place Virginia at front-left of the 4-way standoff around the Ark crate and orient her inward.
        p0.Position = new Vector3(basePos.X - 30f, basePos.Y, basePos.Z + 32f);
        Vector3 vDir = standoffCenter - p0.Position;
        p0.Rotation = new Vector3(0f, Mathf.Atan2(-vDir.X, -vDir.Z), 0f);
        var offsets = new (int Id, Vector3 Offset)[]
        {
            (1, new Vector3(-110f, 0f, -26f)), // Jet (far-left, completely clear of Virginia)
            (2, new Vector3(  76f, 0f, -40f)), // Clive (back-right)
            (3, new Vector3(  44f, 0f, -92f)), // Gallows (far-right)
        };
        for (int i = 0; i < _standoffMoveGoals.Length; i++) _standoffMoveGoals[i] = null;
        foreach (var (id, off) in offsets)
        {
            if (_content.LoadDrifterMesh(id) is not { } mesh) continue;
            Aabb bounds = mesh.GetAabb();
            float s = 1.0f;
            Vector3 bCenter = bounds.GetCenter();
            Vector3 npcPos = new Vector3(basePos.X + off.X, basePos.Y, basePos.Z + off.Z);
            Vector3 toCenter = standoffCenter - npcPos;
            float yaw = Mathf.Atan2(-toCenter.X, -toCenter.Z);
            Vector3 startPos = revealOthers ? npcPos : npcPos - toCenter.Normalized() * 10f;
            _standoffMoveGoals[id] = revealOthers ? null : npcPos;
            var npc = new Node3D
            {
                Name = $"StandoffDrifter_{id}",
                Position = startPos,
                Rotation = new Vector3(0f, yaw, 0f),
                Scale = new Vector3(s, s, s),
                Visible = revealOthers,
            };
            npc.AddChild(new MeshInstance3D
            {
                Name = "RetailDrifterMesh",
                Mesh = mesh,
                Position = new Vector3(-bCenter.X, -bounds.Position.Y, -bCenter.Z),
            });
            _field.AddChild(npc);
        }
    }

    /// <summary>Completes or skips the D50 opening train cutscene and opens the retail 4-Drifter Prologue Select screen.</summary>
    public void FinishOpeningCutscene()
    {
        _openingCutsceneActive = false;
        _cutsceneMoveGoal = null;
        if (_field is not null)
        {
            _field.ControlEnabled = false;
            _field.EventControlledInput = true;
        }
        _cutsceneSeated = false;
        if (_content.World.ValueCount > 500) _content.World[500] = 1;
        if (_dialoguePanel is not null) _dialoguePanel.Visible = false;
        if (_dialoguePromptLabel is not null) _dialoguePromptLabel.Text = "[Circle] Next >>";
        OpenPrologueSelect();
    }

    private void BuildPrologueSelectOverlay(FontFile? font)
    {
        _prologuePanel = CreateWindowPanel(0.10f, 0.14f, 0.90f, 0.86f, visible: false, ignoreMouse: true);
        var root = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddThemeConstantOverride("separation", 14);

        var title = new Label
        {
            Text = "SELECT DRIFTER PROLOGUE",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1.0f, 0.88f, 0.42f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(title, font, 24);
        root.AddChild(title);

        var cardRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        cardRow.AddThemeConstantOverride("separation", 18);
        for (int i = 0; i < 4; i++)
        {
            var card = new PanelContainer
            {
                CustomMinimumSize = new Vector2(150f, 168f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.06f, 0.09f, 0.19f, 0.96f),
                BorderColor = new Color(0.45f, 0.52f, 0.72f),
                BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8,
            });
            var col = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            col.AddThemeConstantOverride("separation", 6);
            var vpContainer = new SubViewportContainer
            {
                CustomMinimumSize = new Vector2(128f, 128f),
                Stretch = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var vp = new SubViewport
            {
                Size = new Vector2I(160, 160),
                OwnWorld3D = true,
                TransparentBg = false,
                RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
                Msaa3D = Viewport.Msaa.Msaa4X,
            };
            var env = new WorldEnvironment
            {
                Environment = new Godot.Environment
                {
                    BackgroundMode = Godot.Environment.BGMode.Color,
                    BackgroundColor = new Color(0.06f, 0.09f, 0.20f),
                    AmbientLightSource = Godot.Environment.AmbientSource.Color,
                    AmbientLightColor = new Color(0.65f, 0.65f, 0.72f),
                    AmbientLightEnergy = 0.9f,
                },
            };
            vp.AddChild(env);
            vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-28f, 25f, 0f), LightEnergy = 1.15f, LightColor = new Color(1f, 0.96f, 0.90f) });
            vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-15f, -140f, 0f), LightEnergy = 0.55f, LightColor = new Color(0.75f, 0.85f, 1f) });
            var cam = new Camera3D { Fov = 32f, Current = true };
            vp.AddChild(cam);
            var modelHolder = new Node3D { Name = "BustHolder" };
            vp.AddChild(modelHolder);
            vpContainer.AddChild(vp);

            var lbl = new Label
            {
                Text = PrologueChoices[i].ShortName,
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = Colors.White,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            ApplyFont(lbl, font, 16);
            col.AddChild(vpContainer);
            col.AddChild(lbl);
            card.AddChild(col);
            cardRow.AddChild(card);
            _prologueCards[i] = card;
            _prologuePortraits[i] = new TextureRect { Visible = false };
            _prologueNames[i] = lbl;
        }
        root.AddChild(cardRow);

        _prologueLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.95f, 0.94f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(_prologueLabel, font, 17);
        root.AddChild(_prologueLabel);

        _prologuePanel.AddChild(root);
        AddChild(_prologuePanel);
    }

    /// <summary>Opens the retail 4-Drifter Prologue Select overlay.</summary>
    public void OpenPrologueSelect()
    {
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;
        if (_prologuePanel is null) return;
        SelectedPrologueIndex = Math.Clamp(_content.World.NextUncompletedPrologue(), 0, 3);
        _prologuePanel.Visible = true;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        RefreshPrologueSelect();
        UpdateCompassHud();
    }

    public int SelectPrologueIndex(int delta)
    {
        SelectedPrologueIndex = ((SelectedPrologueIndex + delta) % 4 + 4) % 4;
        RefreshPrologueSelect();
        return SelectedPrologueIndex;
    }

    private void RefreshPrologueSelect()
    {
        if (_prologueLabel is null) return;
        for (int i = 0; i < 4; i++)
        {
            if (_prologueCards[i].FindChild("BustHolder", recursive: true, owned: false) is Node3D bustHolder && bustHolder.GetChildCount() == 0)
            {
                if (_content.LoadDrifterMesh(i) is { } dMesh)
                {
                    Aabb b = dMesh.GetAabb();
                    Vector3 bc = b.GetCenter();
                    float headMinY = b.Position.Y + b.Size.Y * 0.72f;
                    double hx = 0, hz = 0;
                    int hc = 0;
                    for (int si = 0; si < dMesh.GetSurfaceCount(); si++)
                    {
                        Godot.Collections.Array arr = dMesh.SurfaceGetArrays(si);
                        if (arr.Count > (int)Mesh.ArrayType.Vertex && arr[(int)Mesh.ArrayType.Vertex].AsVector3Array() is { } verts)
                        {
                            foreach (Vector3 v in verts)
                            {
                                if (v.Y >= headMinY) { hx += v.X; hz += v.Z; hc++; }
                            }
                        }
                    }
                    float cx = hc > 0 ? (float)(hx / hc) : bc.X;
                    float cz = hc > 0 ? (float)(hz / hc) : bc.Z;
                    float h = MathF.Max(1f, b.Size.Y);
                    float s = 2.0f / h;
                    // Face-forward yaw so each Drifter looks straight at the portrait camera.
                    const float yawDeg = 180f;
                    var pivot = new Node3D { RotationDegrees = new Vector3(0f, yawDeg, 0f) };
                    pivot.AddChild(new MeshInstance3D
                    {
                        Mesh = dMesh,
                        Scale = new Vector3(s, s, s),
                        Position = new Vector3(-cx * s, -b.Position.Y * s, -cz * s),
                    });
                    bustHolder.AddChild(pivot);
                    if (bustHolder.GetParent()?.GetNodeOrNull<Camera3D>("Camera3D") is { } bCam)
                        bCam.LookAtFromPosition(new Vector3(0f, 1.56f, 1.85f), new Vector3(0f, 1.50f, 0f), Vector3.Up);
                    else if (bustHolder.GetParent() is SubViewport svp)
                    {
                        foreach (Node ch in svp.GetChildren())
                            if (ch is Camera3D pCam) { pCam.LookAtFromPosition(new Vector3(0f, 1.56f, 1.85f), new Vector3(0f, 1.50f, 0f), Vector3.Up); break; }
                    }
                }
            }
            bool selected = i == SelectedPrologueIndex;
            bool cleared = (_content.World.CompletedPrologues & (1 << i)) != 0;
            if (_prologueCards[i].GetThemeStylebox("panel") is StyleBoxFlat sb)
            {
                sb.BorderColor = selected ? new Color(1.0f, 0.86f, 0.32f) : new Color(0.38f, 0.44f, 0.62f);
                sb.BgColor = selected ? new Color(0.11f, 0.16f, 0.30f, 0.98f) : new Color(0.05f, 0.08f, 0.16f, 0.94f);
            }
            _prologueNames[i].Text = $"{(selected ? "> " : "")}{PrologueChoices[i].ShortName}{(cleared ? " [CLEAR]" : "")}";
            _prologueNames[i].Modulate = selected ? new Color(1.0f, 0.92f, 0.45f) : Colors.White;
        }
        var sel = PrologueChoices[SelectedPrologueIndex];
        _prologueLabel.Text = string.Join("\n", new[]
        {
            $"Choose whose prologue begins on Filgaia ({_content.World.CompletedPrologueCount}/4 Complete)",
            "",
            $"{sel.Drifter}  —  {sel.Subtitle}",
            $"Equipment: {sel.Gear}",
            "",
            "[Left/Right] Select Drifter    [Circle / Start] Begin Prologue",
        });
    }

    /// <summary>Starts the selected Drifter's solo prologue dungeon (D01 Virginia, D04 Jet, D02 Clive, D03 Gallows).</summary>
    public string ConfirmPrologueSelection()
    {
        int choice = Math.Clamp(SelectedPrologueIndex, 0, 3);
        var sel = PrologueChoices[choice];
        if (_content.Catalog is { } catalog)
            _content.World.SetPrologueSoloParty(catalog, choice);
        _content.World.MapSlice = -1;
        if (_content.Interpreter is { } interp)
        {
            for (int i = 0; i < interp.Stages.Count; i++)
            {
                if (string.Equals(interp.Stages[i].Name, sel.Stage, StringComparison.OrdinalIgnoreCase))
                {
                    _content.World.StageModule = i;
                    break;
                }
            }
        }
        if (_prologuePanel is not null) _prologuePanel.Visible = false;
        if (_ecnLabel is not null) _ecnLabel.Visible = false;
        Load(sel.Stage, null);
        SyncFieldAvatarAppearance();
        UpdateCompassHud();
        return sel.Stage;
    }

    private int ResolveFirstOwnMapSlice(Wild3EventImage image, int stageIndex, int sliceCount)
    {
        var probeVm = new Wild3EventVm(null);
        var probeHost = new Wild3Host(_content.World, _field, null, null, ["0"], [], _content.Catalog, _content.LoadMonsterStats, null);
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
                            if (tris >= 40) return w.MapSlice;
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

    private bool TrySampleRoomFloorY(float x, float z, float refY, out float floorY)
    {
        floorY = refY;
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
