// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Wol.Engine.Audio;
using Wol.Engine.Combat;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Battle;

/// <summary>
/// Wild Arms 3's full-screen 3D turn-based battle scene: resolution-independent western HUD, 3-point lit Filgaia
/// desert arena, multi-enemy live PS2 VIF/GIF 3D monster meshes (<c>BTL/BTLMON.BIN</c> sub-block 14), 3D party
/// drifters, ARM bullets &amp; Reload, Force Points (FP), Force Abilities, and retail drops directly on <see cref="Wild3World"/>.
/// </summary>
/// <summary>Value-type battle round action routed through <see cref="CommandExecutor{TWorld, TCommand}"/>.</summary>
public readonly record struct Wild3BattleRoundAction(IReadOnlyList<Wild3QueuedCommand> Commands);

public partial class BattleScene : Control, ICombatRules<Wild3Battle, Wild3BattleRoundAction>
{
    public const string Scene = "res://scenes/battle/battle.tscn";

    private RetailContent _content = null!;
    private PanelContainer? _enemyPanel;
    private PanelContainer? _partyPanel;

    // The status window as the longplay's first battle shows it (Gob's Hideout, 903 s), in the console's 640 by 448
    // picture: a tan striped window across the whole width from y 357 to the bottom, its 2-pixel edge and 4-pixel dark
    // band along the top as the dialogue window has, and one column a party member holding the name, HP and FP.
    private static readonly Color StatusTan = new(0.553f, 0.490f, 0.290f), StatusStripe = new(0.506f, 0.443f, 0.243f),
        StatusEdge = new(0.23f, 0.15f, 0.06f), StatusInk = Color.Color8(42, 23, 0), StatusGreen = Color.Color8(3, 63, 0),
        StatusBarGround = Color.Color8(46, 41, 40), StatusBarFill = Color.Color8(110, 122, 142), StatusForce = Color.Color8(96, 43, 14), StatusForceLit = Color.Color8(235, 102, 38);
    private Control? _statusLayer;
    private readonly List<(Label Name, Label HpNumbers, Label FpNumber, ColorRect FpFill)> _statusColumns = [];

    private void BuildStatusWindow()
    {
        if (_content is null) return;
        _statusLayer = new Control { Name = "StatusWindow", Size = new Vector2(640f, 448f), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
        AddChild(_statusLayer);
        var stripes = Image.CreateEmpty(1, 4, false, Image.Format.Rgba8);
        for (int row = 0; row < 4; row++) stripes.SetPixel(0, row, row < 2 ? StatusTan : StatusStripe);

        // the action's name, as the longplay shows "Shoot": a window of the same make from (161, 8), 318 by 38, the
        // name centred in it
        _actionBanner = new Panel { Name = "ActionBanner", Position = new Vector2(161f, 8f), Size = new Vector2(318f, 38f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _actionBanner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan, BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        _actionBanner.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes), StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3f, 9f), Size = new Vector2(312f, 26f), MouseFilter = MouseFilterEnum.Ignore,
        });
        _actionBanner.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(2f, 2f), Size = new Vector2(314f, 4f), MouseFilter = MouseFilterEnum.Ignore });
        // the name follows the blue diamond (icon 0), the two centred together: "Shoot" at 912 s has the diamond's cell
        // at (284, 19) and the word from x 307
        var bannerRow = new HBoxContainer { Name = "ActionBannerRow", Position = new Vector2(0f, 10f), Size = new Vector2(318f, 22f), Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        bannerRow.AddThemeConstantOverride("separation", -1);
        bannerRow.AddChild(new TextureRect
        {
            Name = "ActionBannerGem", Texture = _content.LoadInterfaceIcon(0), CustomMinimumSize = new Vector2(24f, 20f),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
        });
        _actionBannerLabel = new Label { MouseFilter = MouseFilterEnum.Ignore };
        if (_content.CreateGodotFont(Wild3FontFace.Main24) is { } bannerFont) _actionBannerLabel.AddThemeFontOverride("font", bannerFont);
        _actionBannerLabel.AddThemeFontSizeOverride("font_size", 20);
        _actionBannerLabel.AddThemeColorOverride("font_color", StatusInk);
        bannerRow.AddChild(_actionBannerLabel);
        _actionBanner.AddChild(bannerRow);
        _statusLayer.AddChild(_actionBanner);
        BuildTargetWindow(stripes);
        BuildSystemWindow(stripes);
        BuildCommandCross();
        BuildHitCounter();
        _resultsStripes = stripes;
        LayStatusOverPicture();
    }

    private Node3D? _battleRoot;

    /// <summary>
    /// The turn that faces a battle model the way its yaw says. The yaws here face a model's -Z towards what it looks
    /// at, and the disc's models, stood up (x, -y, -z), look along +Z: unturned, the Gobs showed the party their packs and
    /// Virginia faced the camera, where the longplay's battle (10:03) shows the Gobs' faces and Virginia's back.
    /// </summary>
    private const float ModelFront = MathF.PI;

    /// <summary>
    /// The size the battle draws the disc's models at: they are written in the field's units, as the battle maps are,
    /// and the battle's own units are ten of those. Virginia's model is 99 high and a Gob's 84, and the longplay's
    /// battle shows them that near in height (10:10).
    /// </summary>
    private const float DiscModelScale = 0.1f;

    /// <summary>
    /// Retail battle formation rings from <c>SCUS_972.03</c>:
    /// <c>0x001700F0</c> places the 1..4 party Drifters (<c>0x58E352</c>) on radius <c>270</c> (<c>27f</c> battle units)
    /// using the 4-row angle table at <c>0x002B4EA0</c> (<c>[0]</c>, <c>[-0.3, 0.3]</c>, <c>[-0.6, 0, 0.6]</c>,
    /// <c>[-0.6, -0.2, 0.2, 0.6]</c>), with Drifter 0 on the right (+X) and Drifter 3 on the left (-X) facing -Z;
    /// <c>0x001707E0</c> places the 1..12 enemies (<c>0x58E354</c>) on radius <c>350</c> (<c>35f</c> battle units),
    /// stepping <c>0.02</c> rad along the circle by each combatant's body radius.
    /// </summary>
    private const float PartyRing = 27f, EnemyLine = -35f;

    /// <summary>
    /// Where each enemy starts, from <c>SCUS_972.03 0x001707E0</c>: on a circle of radius <c>350</c> (<c>35f</c> battle units),
    /// stepping <c>0.02</c> rad from <c>3*PI/2</c> until chord separation covers adjacent body radii, then centered facing +Z.
    /// </summary>
    private static Vector3 EnemyStartPlace(int index, int count, IReadOnlyList<Wild3Enemy>? enemies = null, int? formationId = null)
    {
        const float radiusPs2 = 350f, defaultSize = 50f, step = 0.02f;
        float radius = MathF.Abs(EnemyLine);
        // SCUS_972.03 0x00248658..0x00248A08: F#128 Nega Filgaia Final places its 5 parts in an exact retail pentagon:
        // body (0, +100), Vanda (-177, -32), Krukmer (-177, +232), Matricaria (+177, -32), Oricoflagamus (+177, +232).
        if (formationId == Wild3Battle.NegaFilgaiaFinalFormationId && count >= 5 && index is >= 0 and < 5)
        {
            float s = radius / radiusPs2;
            return index switch
            {
                0 => new Vector3(0f, 0f, -100f * s),
                1 => new Vector3(-177f * s, 0f, 32f * s),
                2 => new Vector3(-177f * s, 0f, -232f * s),
                3 => new Vector3(177f * s, 0f, 32f * s),
                _ => new Vector3(177f * s, 0f, -232f * s),
            };
        }
        var angles = new float[Math.Max(1, count)];
        angles[0] = 3f * MathF.PI / 2f;
        for (int i = 1; i < angles.Length; i++)
        {
            float prevSize = enemies is not null && i - 1 < enemies.Count && enemies[i - 1].BodyRadius > 0f ? enemies[i - 1].BodyRadius : defaultSize;
            float curSize = enemies is not null && i < enemies.Count && enemies[i].BodyRadius > 0f ? enemies[i].BodyRadius : defaultSize;
            float minDist = Math.Clamp(prevSize + curSize, 60f, 340f);
            float angle = angles[i - 1];
            do angle -= step;
            while (2f * radiusPs2 * MathF.Sin((angles[i - 1] - angle) / 2f) < minDist && angles[i - 1] - angle < MathF.PI * 0.9f);
            angles[i] = angle;
        }
        float turn = count <= 1 ? angles[0] : (angles[0] + angles[^1]) * 0.5f;
        float at = angles[Math.Clamp(index, 0, angles.Length - 1)] - turn;
        return new Vector3(radius * MathF.Sin(at), 0f, -radius * MathF.Cos(at));
    }

    /// <summary>
    /// Where each Drifter starts, from <c>SCUS_972.03 0x001700F0</c> and the angle table at <c>0x002B4EA0</c>:
    /// on a circle of radius <c>270</c> (<c>27f</c> battle units) facing the enemies at -Z.
    /// </summary>
    private Vector3 PartyStartPlace(int index, int count)
    {
        float angle;
        if (count >= 1 && count <= Wild3Executable.BattleAngleRows && _content?.Executable?.BattlePlacementAngles is { } table)
        {
            angle = table[count - 1][Math.Clamp(index, 0, Wild3Executable.BattleAngleCols - 1)];
        }
        else if (count <= 1)
        {
            angle = 0f;
        }
        else
        {
            angle = -0.6f + 1.2f * index / (count - 1);
        }
        return new Vector3(-PartyRing * MathF.Sin(angle), 0f, PartyRing * MathF.Cos(angle));
    }

    /// <summary>Aims the battle camera from <paramref name="eye"/> at <paramref name="look"/>, both in the battle's own space.</summary>
    private void AimArenaCamera(Vector3 eye, Vector3 look)
    {
        if (_arenaCamera3D is null) return;
        if (_battleRoot is { } root && root.IsInsideTree())
        {
            Vector3 at = root.ToGlobal(eye);
            // the camera stays inside the room's walls, as the field's own does
            if (_roomFloor is { } floor && floor.Size.X > 40f && floor.Size.Z > 40f)
                at = new Vector3(Math.Clamp(at.X, floor.Position.X + 12f, floor.End.X - 12f), at.Y, Math.Clamp(at.Z, floor.Position.Z + 12f, floor.End.Z - 12f));
            _arenaCamera3D.LookAtFromPosition(at, root.ToGlobal(look), root.GlobalBasis.Y.Normalized());
        }
        else
            _arenaCamera3D.LookAtFromPosition(eye, look, Vector3.Up);
        // in a room, the field's own camera draws the room and the battle alike, from where the battle's would
        if (_roomCamera is { } room && GodotObject.IsInstanceValid(room))
        {
            room.GlobalTransform = _arenaCamera3D.GlobalTransform;
            room.Fov = _arenaCamera3D.Fov;
        }
    }

    private Camera3D? _roomCamera;
    private Aabb? _roomFloor;

    /// <summary>
    /// Fights in the room the encounter came in, as retail does: the longplay's first battle is drawn in the hideout
    /// room Virginia was walking (897 s), not on a stage of its own. The battle's own sky, floor and rock walls go, and
    /// everything else stands in <paramref name="world"/> at <paramref name="origin"/>, its camera's side towards
    /// <paramref name="towardCamera"/>, ten times the battle's own scale (a Drifter is 8 units tall in battle and 80
    /// on the field).
    /// </summary>
    public void FightInRoom(Camera3D roomCamera, Vector3 origin, Vector3 towardCamera, Aabb? roomFloor = null)
    {
        _roomFloor = roomFloor;
        if (_arenaSubViewport is null || _battleRoot is not null || roomCamera.GetWorld3D() is not { } world) return;
        _roomCamera = roomCamera;
        const float scale = 10f;
        var root = new Node3D { Name = "BattleRoot" };
        foreach (Node child in _arenaSubViewport.GetChildren())
        {
            if (child is WorldEnvironment || child.Name == "ArenaFloor") { child.QueueFree(); continue; }
            _arenaSubViewport.RemoveChild(child);
            root.AddChild(child);
        }
        _arenaSubViewport.OwnWorld3D = false;
        _arenaSubViewport.World3D = world;
        _arenaSubViewport.AddChild(root);
        HasRetailArenaGeometry = true;
        Vector3 back = towardCamera with { Y = 0f };
        if (back.LengthSquared() < 1e-4f) back = Vector3.Back;
        back = back.Normalized();
        Basis turn = new(Vector3.Up.Cross(back).Normalized(), Vector3.Up, back);
        root.Transform = new Transform3D(turn.Scaled(new Vector3(scale, scale, scale)), origin);
        _battleRoot = root;
        // the room is the field's to draw (its faces are sorted and culled for the field's own camera), so the battle's
        // picture is the field's, and its own viewport shows nothing
        if (_arenaViewport3D is not null) _arenaViewport3D.Visible = false;
        ClampCombatantsToRoomFloor();
        AimArenaCamera(new Vector3(0f, 16.5f, PartyRing + 32.5f), new Vector3(0f, -1.0f, PartyRing - 10.5f));
    }

    /// <summary>Clamps a battle-local combatant coordinate inside the active field room floor bounds (<see cref="_roomFloor"/>) so narrow-room battles never place or wander combatants outside room walls.</summary>
    private Vector3 ClampToRoomFloor(Vector3 localPos, float marginWorld = 25f)
    {
        if (_roomFloor is not { } floor || _battleRoot is not { } root || !root.IsInsideTree()
            || floor.Size.X <= marginWorld * 2f || floor.Size.Z <= marginWorld * 2f)
            return localPos;
        Vector3 global = root.ToGlobal(localPos);
        Vector3 clamped = new(
            Math.Clamp(global.X, floor.Position.X + marginWorld, floor.End.X - marginWorld),
            global.Y,
            Math.Clamp(global.Z, floor.Position.Z + marginWorld, floor.End.Z - marginWorld));
        Vector3 back = root.ToLocal(clamped);
        return new Vector3(back.X, localPos.Y, back.Z);
    }

    private void ClampCombatantsToRoomFloor()
    {
        if (_roomFloor is null || _battleRoot is null || !_battleRoot.IsInsideTree()) return;
        for (int i = 0; i < _cfPartyPos.Length; i++)
        {
            _cfPartyPos[i] = ClampToRoomFloor(_cfPartyPos[i]);
            _cfPartyGoal[i] = ClampToRoomFloor(_cfPartyGoal[i]);
            if (i < _partyDrifters3D.Count && _partyDrifters3D[i] is not null)
                _partyDrifters3D[i].Position = new Vector3(_cfPartyPos[i].X, _partyDrifters3D[i].Position.Y, _cfPartyPos[i].Z);
        }
        for (int i = 0; i < _cfEnemyPos.Count; i++)
        {
            _cfEnemyPos[i] = ClampToRoomFloor(_cfEnemyPos[i]);
            if (i < _cfEnemyGoal.Count) _cfEnemyGoal[i] = ClampToRoomFloor(_cfEnemyGoal[i]);
            if (i < _enemyMeshes3D.Count && _enemyMeshes3D[i] is not null && i < _cfEnemyCenterOffset.Count)
            {
                Vector3 c = _cfEnemyCenterOffset[i];
                _enemyMeshes3D[i].Position = new Vector3(_cfEnemyPos[i].X + c.X, _enemyMeshes3D[i].Position.Y, _cfEnemyPos[i].Z + c.Z);
            }
        }
    }

    /// <summary>Current battle-local position of party combatant slot <paramref name="slot"/> (0..3).</summary>
    public Vector3 GetPartyBattlePosition(int slot) => slot >= 0 && slot < _cfPartyPos.Length ? _cfPartyPos[slot] : Vector3.Zero;

    /// <summary>Current battle-local position of enemy combatant <paramref name="index"/>.</summary>
    public Vector3 GetEnemyBattlePosition(int index) => index >= 0 && index < _cfEnemyPos.Count ? _cfEnemyPos[index] : Vector3.Zero;
    /// <summary>Current Cross-Fire facing yaw in radians of party Drifter slot <paramref name="drifterIndex"/> (<c>0..3</c>).</summary>
    public float GetPartyBattleYaw(int drifterIndex) => drifterIndex >= 0 && drifterIndex < _cfPartyYaw.Length ? _cfPartyYaw[drifterIndex] : 0f;

    /// <summary>
    /// The disc's draw of a battle map's texture: the texture times the corner's colour, which 128 leaves as it is, and
    /// nothing lit; a material that adds to what is behind it adds.
    /// </summary>
    private const string BattleMapShader = """
        shader_type spatial;
        #ifdef BATTLE_MAP_ADDITIVE
        render_mode unshaded, cull_disabled, blend_add, depth_draw_never;
        #else
        render_mode unshaded, cull_disabled, depth_draw_opaque;
        #endif
        uniform sampler2D picture : filter_linear, repeat_enable;
        void fragment() {
            // the console works on the stored values: the texture's own, times the corner's, then shown as they are
            vec4 texel = texture(picture, UV);
            if (texel.a < 0.02) discard;
            vec3 shown = clamp(texel.rgb * COLOR.rgb * 2.0, 0.0, 1.0);
            ALBEDO = mix(shown / 12.92, pow((shown + 0.055) / 1.055, vec3(2.4)), step(0.04045, shown));
            #ifdef BATTLE_MAP_ADDITIVE
            ALPHA = texel.a;
            #endif
        }
        """;

    /// <summary>
    /// Draws the battle on battle map <paramref name="map"/> from <c>BTL/BTLDMED.BIN</c>, the place retail draws it:
    /// Gob's Hideout's battles stand in map 6's stone hall (the longplay's first battle, 10:02), not in the room the
    /// encounter came in. The map is written in the field's units, ten times the battle's own, standing up as the
    /// field stands its rooms up (x, -y, -z), its middle the battle's middle; the stand-in floor, rocks and sky go.
    /// </summary>
    /// <summary>Retail <c>BTL/BTLDMED.BIN</c> battle map ID currently active on this arena (<c>0..76</c>), or <c>-1</c>.</summary>
    public int ActiveBattleMapId { get; private set; } = -1;

    /// <summary>Number of retail <c>216</c> battle-map models rendered on the active arena.</summary>
    public int ActiveBattleMapModelCount { get; private set; }

    /// <summary>Whether retail PS2 GS battle-map fog (<c>SCUS_972.03 0x00170E70</c> or Block 0) is active on the arena.</summary>
    public bool ActiveBattleMapFogEnabled { get; private set; }

    /// <summary>Retail <c>BTL/BTLDMEP.BIN</c> <c>MWo3</c> module kind (<c>245..257</c>) active on this arena, or <c>0</c>.</summary>
    public uint ActiveBattleMapProgramKind { get; private set; }

    /// <summary>Number of live 60Hz animated <see cref="Wild3SpriteAnimBank"/> billboards spawned on the active arena.</summary>
    public int ActiveBattleMapSpriteCount { get; private set; }

    private readonly List<(Node3D Node, float BeltLengthZ)> _scrollingBattleArenaStrips = [];
    private readonly List<(Sprite3D Sprite, Wild3SpriteAnimBank Bank, int SequenceIndex, int FrameOffset)> _battleArenaSprites = [];
    private float _battleArenaAnimAccum;

    private void ClearBattleArenaMotionState()
    {
        _scrollingBattleArenaStrips.Clear();
        _battleArenaSprites.Clear();
        _battleArenaAnimAccum = 0f;
        ActiveBattleMapModelCount = 0;
        ActiveBattleMapFogEnabled = false;
        ActiveBattleMapProgramKind = 0u;
        ActiveBattleMapSpriteCount = 0;
    }

    private static (float SpanX, float SpanZ) MeasureBattleModelXzSpan(Wild3StageModel model)
    {
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        bool any = false;
        foreach (Wild3StageModelPart part in model.Parts)
        {
            foreach (Wild3StageMesh.Corner c in part.Mesh.Corners)
            {
                if (c.Place.X < minX) minX = c.Place.X;
                if (c.Place.X > maxX) maxX = c.Place.X;
                if (c.Place.Z < minZ) minZ = c.Place.Z;
                if (c.Place.Z > maxZ) maxZ = c.Place.Z;
                any = true;
            }
        }
        return any ? (maxX - minX, maxZ - minZ) : (0f, 0f);
    }

    private static void AddBattleMapModelParts(
        Node3D target,
        Wild3StageModel model,
        ImageTexture?[] pictures,
        Shader shader,
        ref Shader? additiveShader,
        float scale)
    {
        foreach (Wild3StageModelPart part in model.Parts)
        {
            Wild3StageMesh mesh = part.Mesh;
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            for (int t = 0; t < mesh.TriangleCount; t++)
                for (int c = 0; c < 3; c++)
                {
                    Wild3StageMesh.Corner corner = mesh.Corners[mesh.Triangles[t * 3 + c]];
                    tool.SetColor(new Color(Math.Clamp(corner.Colour.X / 255f, 0f, 1f), Math.Clamp(corner.Colour.Y / 255f, 0f, 1f), Math.Clamp(corner.Colour.Z / 255f, 0f, 1f)));
                    tool.SetUV(new Vector2(corner.Texture.X, corner.Texture.Y));
                    tool.AddVertex(new Vector3(corner.Place.X, -corner.Place.Y, -corner.Place.Z) * scale);
                }
            if (part.IsAdditive)
                additiveShader ??= new Shader { Code = "#define BATTLE_MAP_ADDITIVE\n" + BattleMapShader };
            var material = new ShaderMaterial
            {
                Shader = part.IsAdditive ? additiveShader : shader,
                RenderPriority = part.IsAdditive ? 1 : 0,
            };
            if (part.TextureIndex >= 0 && part.TextureIndex < pictures.Length && pictures[part.TextureIndex] is { } picture)
                material.SetShaderParameter("picture", picture);
            target.AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = material });
        }
    }

    private static Node3D BuildBattleMapModelNode(
        Wild3StageModel model,
        ImageTexture?[] pictures,
        Shader shader,
        ref Shader? additiveShader,
        float scale,
        string name)
    {
        var holder = new Node3D { Name = name };
        AddBattleMapModelParts(holder, model, pictures, shader, ref additiveShader, scale);
        return holder;
    }

    public void FightOnMap(Wild3BattleMap map, int mapId = -1)
    {
        if (_arenaSubViewport is null || _battleRoot is not null) return;
        if (_retailArenaNode is not null && GodotObject.IsInstanceValid(_retailArenaNode))
        {
            _retailArenaNode.QueueFree();
            _retailArenaNode = null;
        }
        foreach (Node child in _arenaSubViewport.GetChildren())
            if (child is WorldEnvironment || child.Name == "ArenaFloor" || child.Name == "BattleMap") child.QueueFree();
        ClearBattleArenaMotionState();
        ActiveBattleMapId = mapId;
        Wild3BattleMapProgramInfo? program = mapId >= 0 ? _content.LoadBattleMapProgram(mapId) : null;
        ActiveBattleMapProgramKind = program?.Kind ?? 0u;

        Wild3BattleMapEnvironment mapEnv = map.Environment;
        Color bgColor = Color.Color8(mapEnv.BackgroundR, mapEnv.BackgroundG, mapEnv.BackgroundB);
        bool hasBrightSky = mapEnv.SkyMode != 0 && (mapEnv.BackgroundR > 0 || mapEnv.BackgroundG > 0 || mapEnv.BackgroundB > 0);

        // Apply the retail SCUS_972.03 0x00170E70 / 0x004D9F70 PS2 GS FOGCOL preset for maps 0..71,
        // falling back to BTL/BTLDMED.BIN Block 0 only when mapId is outside the 72-map jump table.
        bool useRetailFogTable = mapId >= 0 && mapId < Wild3Executable.BattleMapFogPresetCount && _content.Executable is not null;
        Wild3BattleMapFog retailFog = useRetailFogTable ? _content.LoadBattleMapFog(mapId) : Wild3BattleMapFog.Disabled;
        bool fogEnabled = useRetailFogTable ? retailFog.Enabled : (mapEnv.FogEnabled && hasBrightSky);
        Color fogColor = useRetailFogTable
            ? Color.Color8(retailFog.R, retailFog.G, retailFog.B)
            : Color.Color8(mapEnv.FogR, mapEnv.FogG, mapEnv.FogB);
        float fogBegin = useRetailFogTable
            ? Math.Clamp((160f + (120f - retailFog.Divisor) * 2.2f) * 0.18f, 18f, 60f)
            : MathF.Max(20f, mapEnv.FogStart * 0.1f);
        float fogEnd = useRetailFogTable
            ? Math.Clamp(160f + (120f - retailFog.Divisor) * 2.2f, 110f, 340f)
            : MathF.Max(120f, mapEnv.FogEnd * 0.1f);
        float fogDensity = useRetailFogTable
            ? Math.Clamp(retailFog.Divisor / 18000f, 0.0012f, 0.0060f)
            : 0.0025f;

        var godotEnv = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = hasBrightSky ? bgColor : (fogEnabled ? fogColor.Darkened(0.45f) : Colors.Black),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = mapEnv.AmbientR > 0 || mapEnv.AmbientG > 0 || mapEnv.AmbientB > 0
                ? new Color(
                    Math.Clamp(0.45f + mapEnv.AmbientR / 255f * 0.45f, 0.45f, 0.90f),
                    Math.Clamp(0.45f + mapEnv.AmbientG / 255f * 0.45f, 0.45f, 0.90f),
                    Math.Clamp(0.45f + mapEnv.AmbientB / 255f * 0.45f, 0.45f, 0.90f))
                : new Color(0.55f, 0.55f, 0.55f),
            FogEnabled = fogEnabled,
            FogLightColor = fogColor,
            FogDepthBegin = fogBegin,
            FogDepthEnd = fogEnd,
            FogDensity = fogDensity,
        };
        ActiveBattleMapFogEnabled = fogEnabled;
        _arenaWorldEnv = new WorldEnvironment { Environment = godotEnv };
        _baseArenaAmbient = godotEnv.AmbientLightColor;
        _baseArenaBgColor = godotEnv.BackgroundColor;
        _arenaSubViewport.AddChild(_arenaWorldEnv);
        var shader = new Shader { Code = BattleMapShader };
        Shader? additiveShader = null;
        var pictures = new ImageTexture?[map.Textures.Count];
        foreach (Wild3StageTexture texture in map.Textures)
            pictures[texture.Index] = ImageTexture.CreateFromImage(Image.CreateFromData(texture.Width, texture.Height, false, Image.Format.Rgba8, texture.RgbaPixels));
        const float scale = 0.1f;
        var root = new Node3D { Name = "BattleMap" };

        int renderedModels = 0;
        if (map.Models.Count > 0)
        {
            AddBattleMapModelParts(root, map.Models[0], pictures, shader, ref additiveShader, scale);
            renderedModels = 1;
            if (program is { IsHorsebackChase: true } && map.Models.Count >= 6)
            {
                // batldhse.bin (kind 248, Maps 43/44/45/66): Model 0 is the desert horizon bowl and Models 1..5 are
                // five 1,680-unit PS2 road/canyon strips tiled contiguously along Z and scrolled at 60Hz.
                int stripCount = map.Models.Count - 1;
                const float stripStepZ = 168f;
                float beltLenZ = stripCount * stripStepZ;
                for (int m = 1; m < map.Models.Count; m++)
                {
                    Node3D strip = BuildBattleMapModelNode(map.Models[m], pictures, shader, ref additiveShader, scale, $"HorseStrip_{m}");
                    strip.Position = new Vector3(0f, 0f, (m - 1 - stripCount / 2) * stripStepZ);
                    root.AddChild(strip);
                    _scrollingBattleArenaStrips.Add((strip, beltLenZ));
                    renderedModels++;
                }
            }
            else if (program is { IsTrainChase: true } && map.Models.Count >= 2)
            {
                // batld05.bin (kind 252, Map 1): Model 0 is the canyon cliff backdrop and Models 1..5 are train cars.
                int carCount = map.Models.Count - 1;
                const float carStepX = 155f;
                for (int m = 1; m < map.Models.Count; m++)
                {
                    Node3D car = BuildBattleMapModelNode(map.Models[m], pictures, shader, ref additiveShader, scale, $"TrainCar_{m}");
                    car.Position = new Vector3((m - 1 - carCount / 2) * carStepX, 0f, 0f);
                    root.AddChild(car);
                    renderedModels++;
                }
            }
            else
            {
                // Standard & multi-layer arenas (Maps 0, 33, 76): render additional large environment layers while
                // keeping detached tiny projectile/wake sub-models (e.g. Sandcraft cannon shell) off the origin.
                for (int m = 1; m < map.Models.Count; m++)
                {
                    (float spanX, float spanZ) = MeasureBattleModelXzSpan(map.Models[m]);
                    if (MathF.Max(spanX, spanZ) < 400f) continue;
                    root.AddChild(BuildBattleMapModelNode(map.Models[m], pictures, shader, ref additiveShader, scale, $"BattleMapModel_{m}"));
                    renderedModels++;
                }
            }
        }
        ActiveBattleMapModelCount = renderedModels;

        // Spawn live 60Hz animated billboard sprites from embedded Wild3SpriteAnimBank blocks
        // (e.g. flickering wall torches on all 18 batld04.bin dungeon arenas including Gob's Hideout Map 6).
        if (map.SpriteAnimBanks.Count > 0 && (program?.UsesSpriteAnimBank == true || map.Models.Count == 0))
        {
            ReadOnlySpan<Vector3> sconceOffsets =
            [
                new Vector3(-52f, 22f, -42f),
                new Vector3(52f, 22f, -42f),
                new Vector3(-52f, 22f, 42f),
                new Vector3(52f, 22f, 42f),
            ];
            for (int b = 0; b < map.SpriteAnimBanks.Count; b++)
            {
                Wild3SpriteAnimBank bank = map.SpriteAnimBanks[b];
                int texIdx = map.ResolveSpriteBankTextureIndex(bank);
                if (texIdx < 0 || texIdx >= pictures.Length || pictures[texIdx] is not { } sheet) continue;
                var (_, _, quads) = bank.SampleFrame(0, 0);
                if (quads.Count == 0) continue;
                Wild3SpriteAnimQuad q0 = quads[0];
                Rect2 region = new(
                    MathF.Min(q0.U0, q0.U1),
                    MathF.Min(q0.V0, q0.V1),
                    MathF.Max(1f, MathF.Abs(q0.U1 - q0.U0)),
                    MathF.Max(1f, MathF.Abs(q0.V1 - q0.V0)));
                int instances = map.Models.Count > 0 ? sconceOffsets.Length : 1;
                for (int s = 0; s < instances; s++)
                {
                    Vector3 pos = map.Models.Count > 0
                        ? sconceOffsets[s]
                        : new Vector3((b - 1.5f) * 36f, -10f - b * 4f, -35f);
                    var sp = new Sprite3D
                    {
                        Name = $"BattleArenaSprite_{b}_{s}",
                        Texture = sheet,
                        RegionEnabled = true,
                        RegionRect = region,
                        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                        PixelSize = map.Models.Count > 0 ? 0.16f : 0.45f,
                        Position = pos,
                        Shaded = false,
                        Transparent = true,
                        DoubleSided = true,
                        Modulate = new Color(1.0f, 0.96f, 0.88f, 0.92f),
                    };
                    root.AddChild(sp);
                    _battleArenaSprites.Add((sp, bank, 0, s * 7));
                }
            }
        }
        ActiveBattleMapSpriteCount = _battleArenaSprites.Count;

        _arenaSubViewport.AddChild(root);
        HasRetailArenaGeometry = true;
        AimArenaCamera(new Vector3(0f, 16.5f, PartyRing + 32.5f), new Vector3(0f, -1.0f, PartyRing - 10.5f));
    }

    /// <summary>
    /// Renders a texture-only retail aerial sky arena from <c>BTL/BTLDMED.BIN</c> (Lombardia Map 11
    /// <c>batldrnv.bin</c>, 5 CSM1 sky/cloud sheets), clearing any ground floor mesh.
    /// </summary>
    public void FightInAerialSky(IReadOnlyList<Wild3StageTexture> skyTextures, int mapId = Wild3Executable.LombardiaBattleMapId)
    {
        if (_arenaSubViewport is null || _battleRoot is not null || skyTextures.Count == 0) return;
        if (_retailArenaNode is not null && GodotObject.IsInstanceValid(_retailArenaNode))
        {
            _retailArenaNode.QueueFree();
            _retailArenaNode = null;
        }
        foreach (Node child in _arenaSubViewport.GetChildren())
            if (child is WorldEnvironment || child.Name == "ArenaFloor" || child.Name == "BattleMap") child.QueueFree();
        ClearBattleArenaMotionState();
        ActiveBattleMapId = mapId;
        ActiveBattleMapProgramKind = _content.LoadBattleMapProgram(mapId)?.Kind ?? Wild3BattleMapProgramArchive.KindAerialSky;

        ImageTexture skyTex = ImageTexture.CreateFromImage(Image.CreateFromData(skyTextures[0].Width, skyTextures[0].Height, false, Image.Format.Rgba8, skyTextures[0].RgbaPixels));
        _arenaWorldEnv = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial { Panorama = skyTex } },
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.75f, 0.85f, 0.98f),
            },
        };
        _baseArenaAmbient = _arenaWorldEnv.Environment.AmbientLightColor;
        _baseArenaBgColor = _arenaWorldEnv.Environment.BackgroundColor;
        _arenaSubViewport.AddChild(_arenaWorldEnv);
        var root = new Node3D { Name = "BattleMap" };
        for (int i = 1; i < skyTextures.Count && i <= 4; i++)
        {
            Wild3StageTexture ct = skyTextures[i];
            ImageTexture cloudTex = ImageTexture.CreateFromImage(Image.CreateFromData(ct.Width, ct.Height, false, Image.Format.Rgba8, ct.RgbaPixels));
            float ang = (i - 1) * MathF.PI * 0.5f + 0.4f;
            root.AddChild(new Sprite3D
            {
                Name = $"AerialCloudLayer_{i}",
                Texture = cloudTex,
                Axis = Vector3.Axis.Y,
                PixelSize = 0.65f,
                Position = new Vector3(MathF.Cos(ang) * 42f, -14f - i * 3.5f, MathF.Sin(ang) * 42f),
                Shaded = false,
                Transparent = true,
                DoubleSided = true,
                Modulate = new Color(1f, 1f, 1f, 0.85f),
            });
        }
        _arenaSubViewport.AddChild(root);
        HasRetailArenaGeometry = true;
        AimArenaCamera(new Vector3(0f, 16.5f, PartyRing + 32.5f), new Vector3(0f, -1.0f, PartyRing - 10.5f));
    }

    private Control? _targetWindow;
    private readonly List<Label> _targetRows = [];
    private Panel? _targetChoice;
    private Label? _ammoLabel;
    private Polygon2D? _ammoTab;
    private ColorRect? _ammoTabRule;
    private static readonly Color StatusLight = Color.Color8(230, 214, 178), StatusChoiceRim = Color.Color8(233, 213, 156), StatusChoice = Color.Color8(176, 156, 97);

    /// <summary>
    /// The Target window and the ammo tab, as the longplay's first battle shows them (899.8 s), in picture pixels. The
    /// Target window stands at the right from x 465 to 631: a dark tab named "Target" from y 300, its right edge
    /// slanting down to 562 at y 326, a tan body from 327 to 388 with the enemies a row each, 18 apart from y 338, the
    /// chosen one in a lighter box, and a dark shadow under it. The ammo tab rides the status window's top left, x 0
    /// to 144 from y 333, the ARM's loaded and full counts in light bold digits.
    /// </summary>
    private void BuildTargetWindow(Image stripes)
    {
        if (_statusLayer is null || _content is null) return;
        FontFile? face = _content.CreateGodotFont(Wild3FontFace.Main24);
        Label Text(Control parent, string text, Color colour, Vector2 at, float width)
        {
            var label = new Label { Text = text, Position = at, Size = new Vector2(width, 22f), MouseFilter = MouseFilterEnum.Ignore };
            if (face is not null) label.AddThemeFontOverride("font", face);
            label.AddThemeFontSizeOverride("font_size", 20);
            label.AddThemeColorOverride("font_color", colour);
            parent.AddChild(label);
            return label;
        }
        _targetWindow = new Control { Name = "TargetWindow", Size = new Vector2(640f, 448f), Visible = false, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 1 };
        _targetWindow.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(471f, 388f), Size = new Vector2(166f, 13f), MouseFilter = MouseFilterEnum.Ignore });
        var body = new Panel { Position = new Vector2(465f, 326f), Size = new Vector2(166f, 63f), MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan, BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        body.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes), StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3f, 3f), Size = new Vector2(160f, 57f), MouseFilter = MouseFilterEnum.Ignore,
        });
        _targetWindow.AddChild(body);
        _targetWindow.AddChild(new Polygon2D
        {
            Polygon = [new(465f, 327f), new(465f, 302f), new(468f, 300f), new(541f, 300f), new(563f, 327f)],
            Color = StatusEdge,
        });
        _targetWindow.AddChild(new ColorRect { Color = StatusLight, Position = new Vector2(468f, 323f), Size = new Vector2(88f, 2f), MouseFilter = MouseFilterEnum.Ignore });
        Text(_targetWindow, "Target", StatusLight, new Vector2(470f, 301f), 80f);
        _targetChoice = new Panel { Position = new Vector2(480f, 337f), Size = new Vector2(146f, 21f), MouseFilter = MouseFilterEnum.Ignore };
        _targetChoice.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusChoice, BorderColor = StatusChoiceRim,
            BorderWidthLeft = 1, BorderWidthTop = 2, BorderWidthRight = 1, BorderWidthBottom = 1,
        });
        _targetWindow.AddChild(_targetChoice);
        for (int row = 0; row < 3; row++) _targetRows.Add(Text(_targetWindow, "", StatusInk, new Vector2(482f, 337f + row * 18f), 140f));
        _statusLayer.AddChild(_targetWindow);

        // the tab stands only while a target is chosen: the longplay shows "5/ 5" with the Target window (899.5 s) and
        // no tab under the command cross (898.5 s) or the actions
        var tab = _ammoTab = new Polygon2D
        {
            Name = "AmmoTab",
            Polygon = [new(0f, 358f), new(0f, 335f), new(3f, 333f), new(119f, 333f), new(144f, 358f)],
            Color = StatusEdge,
        };
        _statusLayer.AddChild(tab);
        _statusLayer.AddChild(_ammoTabRule = new ColorRect { Name = "AmmoTabRule", Color = StatusLight, Position = new Vector2(7f, 354f), Size = new Vector2(128f, 2f), MouseFilter = MouseFilterEnum.Ignore });
        _ammoLabel = new Label { Position = new Vector2(40f, 338f), Size = new Vector2(82f, 18f), HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore };
        if (_content.CreateBoldFont() is { } bold) _ammoLabel.AddThemeFontOverride("font", bold);
        _ammoLabel.AddThemeFontSizeOverride("font_size", 16);
        _ammoLabel.AddThemeColorOverride("font_color", StatusLight);
        _statusLayer.AddChild(_ammoLabel);
    }

    /// <summary>Which cross is up: 0 the first (Fight, Escape, System), 1 Fight's own (Shoot, Item, Force, Defend).</summary>
    private int _crossLevel;

    /// <summary>The cell the cursor is on: 0 the middle, 1 up, 2 right, 3 down, 4 left.</summary>
    private int _crossCell;
    private readonly int[] _rememberedCrossCell = new int[4];

    private Control? _commandCross;
    private readonly TextureRect[] _commandCells = new TextureRect[5];

    /// <summary>Fallback cell positions matching SCUS_972.03 0x002E9C90: center (304, 168) and 32px cardinal offsets.</summary>
    private static readonly Vector2[] CommandCellAt = [new(304f, 168f), new(304f, 136f), new(336f, 168f), new(304f, 200f), new(272f, 168f)];

    /// <summary>Maps our cell index (0=Center, 1=Up, 2=Right, 3=Down, 4=Left) to SCUS_972.03 table order (0=Up, 1=Left, 2=Center, 3=Right, 4=Down).</summary>
    private static readonly int[] CellToRetailTableSlot = [2, 0, 3, 4, 1];

    /// <summary>Fallback icons matching SCUS_972.03 0x002E9C90 (Foot/Horseback) by cell (center, up, right, down, left).</summary>
    private static readonly int[][] CommandCrossIcons = [[14, 12, 15, 16, 13], [19, 17, 18, 21, 20]];
    private const int ReloadCommandIcon = 22;

    /// <summary>
    /// The brightness the retail's command cross draws an unoffered cell's icon at, as a multiple
    /// of the disc's own art.  The longplay's Encounter cross (WA3 part 1, t=1311 s) has one
    /// Drifter and no Medium invoked, so its up cell (Medium) and down cell (Formation) are
    /// drawn at about 0.4 of the art while the offered cells are drawn in full.
    /// </summary>
    public const float CommandCrossDimmedTint = 0.4f;

    public int CommandCrossLevel => _crossLevel;
    public int CommandCrossCell => _crossCell;

    /// <summary>Places the command cross's cursor on a cell, for the capture harness.</summary>
    public void SetCommandCrossCell(int cell)
    {
        _crossCell = Math.Clamp(cell, 0, 4);
        RefreshCommandCross(0f);
    }

    /// <summary>Places the command cross on a level, for the capture harness.</summary>
    public void SetCommandCrossLevel(int level)
    {
        _crossLevel = Math.Clamp(level, 0, 1);
        RefreshCommandCross(0f);
    }
    /// <summary>Retail <c>SCUS_972.03 0x00301690</c> command icon index of the currently highlighted Command Cross cell.</summary>
    public int ActiveCommandCrossIconIndex => ResolveCrossCellVisual(_crossLevel, _crossCell).IconIndex;
    /// <summary>Whether Jet's retail <c>Accelerator</c> follow-up cross (<c>SCUS_972.03 0x002EF660</c>) is currently active.</summary>
    public bool IsAcceleratorFollowUpActive => _acceleratorPending;
    /// <summary>Number of shots queued so far in retail <c>GatlingTargetSelect</c> (<c>SCUS_972.03 0x002EF610</c>).</summary>
    public int GatlingQueuedShotCount => _gatlingShotTargets.Count;
    /// <summary>Maximum affordable bullets for the active <c>GatlingTargetSelect</c> session.</summary>
    public int GatlingMaxShots => _gatlingMaxShots;
    public string ActiveBattleUiModeName => _uiMode.ToString();

    /// <summary>Returns the currently rendered enemy status/Analyze panel text.</summary>
    public string EnemyPanelText => _enemyLabel?.Text ?? "";
    /// <summary>Returns the current battle status/notice log text.</summary>
    public string BattleLogText => _logLabel?.Text ?? "";
    /// <summary>Returns the active battle sub-menu header text.</summary>
    public string SubMenuHeaderText => _cmdHeaderLabel?.Text ?? "";
    /// <summary>Retail help/description hint of the currently highlighted battle sub-menu row.</summary>
    public string ActiveSubMenuHintText => _subMenuIndex >= 0 && _subMenuIndex < _subMenuItems.Count ? _subMenuItems[_subMenuIndex].Hint : "";
    /// <summary>Active Character Status sub-tab index (0=Parameter, 1=Personal Skill, 2=Arcana, 3=ARM Specs).</summary>
    public int StatusSubTabIndex => _statusSubTab;

    private IReadOnlyList<Wild3CommandCrossCell> ActiveRetailCrossTable()
    {
        if (_content?.Executable is not { } exe) return [];
        bool vehicle = Battle is { IsSandcraftBattle: true } or { IsLombardiaBattle: true };
        return vehicle && exe.VehicleCommandCross.Count == Wild3Executable.CommandCrossCellCount
            ? exe.VehicleCommandCross
            : exe.FootCommandCross;
    }

    private (Vector2 Pos, int IconIndex) ResolveCrossCellVisual(int level, int cell)
    {
        int clampedLevel = Math.Clamp(level, 0, 1);
        int clampedCell = Math.Clamp(cell, 0, 4);
        int slot = CellToRetailTableSlot[clampedCell];
        if (clampedLevel == 1 && _uiMode == BattleUiMode.GatlingTargetSelect
            && _content?.Executable is { GatlingEndCommandCross.Count: Wild3Executable.SingleLevelCrossCellCount } gatExe)
        {
            Wild3CommandCrossCell gc = gatExe.GatlingEndCommandCross[slot];
            return (new Vector2(gc.X, gc.Y), gc.IconIndex);
        }
        if (clampedLevel == 1 && _acceleratorPending
            && _content?.Executable is { AcceleratorCommandCross.Count: Wild3Executable.SingleLevelCrossCellCount } accExe)
        {
            Wild3CommandCrossCell ac = accExe.AcceleratorCommandCross[slot];
            int accIcon = clampedCell == 0 && _content is not null
                && _activeMember >= 0 && _activeMember < _content.World.Party.Count
                && _content.World.Party[_activeMember].Bullets <= 0
                ? ReloadCommandIcon : ac.IconIndex;
            return (new Vector2(ac.X, ac.Y), accIcon);
        }
        if (clampedLevel == 1 && Battle is { IsSandcraftBattle: true }
            && _content?.Executable is { SandcraftCommandCross.Count: Wild3Executable.SingleLevelCrossCellCount } sandExe)
        {
            Wild3CommandCrossCell sc = sandExe.SandcraftCommandCross[slot];
            return (new Vector2(sc.X, sc.Y), sc.IconIndex);
        }
        int tableIdx = clampedLevel * 5 + slot;
        IReadOnlyList<Wild3CommandCrossCell> table = ActiveRetailCrossTable();
        Vector2 pos = tableIdx < table.Count ? new Vector2(table[tableIdx].X, table[tableIdx].Y) : CommandCellAt[clampedCell];
        int icon = tableIdx < table.Count ? table[tableIdx].IconIndex : CommandCrossIcons[clampedLevel][clampedCell];
        bool isVehicle = Battle is { IsSandcraftBattle: true } or { IsLombardiaBattle: true };
        if (clampedLevel == 1 && clampedCell == 0 && !isVehicle && _content is not null
            && _activeMember >= 0 && _activeMember < _content.World.Party.Count
            && _content.World.Party[_activeMember].Bullets <= 0)
            icon = ReloadCommandIcon;
        return (pos, icon);
    }

    /// <summary>Retail help string from SCUS_972.03 0x002E231C / 0x002E239C for the currently highlighted Command Cross cell (Foot, Horseback, Sandcraft, or Lombardia).</summary>
    public string ActiveCommandHelpText
    {
        get
        {
            if (_content?.Executable is { CommandCrossHelp.Count: >= 10 } exe)
            {
                int slot = CellToRetailTableSlot[Math.Clamp(_crossCell, 0, 4)];
                if (_crossLevel == 1)
                {
                    if (Battle is { IsSandcraftBattle: true } && exe.MenuHelps.Count > 9 && exe.MenuHelps[5 + slot].Length > 0)
                        return exe.MenuHelps[5 + slot];
                    if (Battle is { IsLombardiaBattle: true } && exe.MenuHelps.Count > 42 && exe.MenuHelps[38 + slot].Length > 0)
                        return exe.MenuHelps[38 + slot];
                    if (_crossCell == 2
                        && _activeMember >= 0 && _activeMember < _content.World.Party.Count
                        && _content.World.Party[_activeMember].HasCopiedEnemyPowers
                        && exe.CommandCrossHelp.Count > 16 && exe.CommandCrossHelp[16].Length > 0)
                        return exe.CommandCrossHelp[16];
                    if (Battle is { IsHorsebackBattle: true } && exe.MenuHelps.Count > 37)
                    {
                        string hb = slot switch
                        {
                            0 => exe.MenuHelps[33],
                            1 => exe.CommandCrossHelp[6],
                            2 => exe.MenuHelps[35],
                            3 => exe.MenuHelps[36],
                            4 => exe.MenuHelps[37],
                            _ => "",
                        };
                        if (hb.Length > 0) return hb;
                    }
                }
                int idx = Math.Clamp(_crossLevel, 0, 1) * 5 + slot;
                if (idx >= 0 && idx < exe.CommandCrossHelp.Count && exe.CommandCrossHelp[idx].Length > 0)
                    return exe.CommandCrossHelp[idx];
            }
            return "";
        }
    }

    /// <summary>Whether Command Cross cell (<paramref name="level"/>, <paramref name="cell"/>) is currently active in retail rules.</summary>
    public bool IsCommandCellOffered(int level, int cell)
    {
        if (Battle is null || _content is null) return level == 0 ? cell is 0 or 2 or 4 : cell != 2;
        bool isVehicle = Battle.IsSandcraftBattle || Battle.IsLombardiaBattle;
        if (level == 0)
        {
            // The disc's Encounter Cross (SCUS_972.03 0x002E9C90) and its help table
            // (0x002E231C): up is Medium (needs a Medium invoked), left is Auto Battle
            // (always), centre is Get Ready (always), right is System (always) and down is
            // Formation (needs a comrade).  The longplay's cross (WA3 part 1, t=1311 s) shows
            // exactly that: with one Drifter and no Medium invoked, the up and down cells are
            // drawn dim while left, centre and right are bright.
            return cell switch
            {
                0 => true,
                1 => !isVehicle && _content.World.CountEquippedMediums() > 0,
                2 => true,
                3 => _content.World.Party.Count > 1,
                4 => true,
                _ => false,
            };
        }
        if (_acceleratorPending && cell is 3 or 4)
            return false; // SCUS_972.03 0x002EF660: Accelerator follow-up disables Force (slot 1 / cell 4) and Guard (slot 4 / cell 3)
        if (Battle.IsLombardiaBattle)
        {
            // SCUS_972.03 0x0025B200..0x0025B228: Lombardia Overheat (0x5BE710 > 0) locks out Level-1 command entry.
            if (Battle.LombardiaOverheatTurns > 0) return false;
            // SCUS_972.03 0x0025A850..0x0025A874 & 0x0025B7A0..0x0025B848: Top cell (cell 1 = Missile Might #114) requires LombardiaAmmo > 0.
            if (cell == 1 && Battle.LombardiaAmmo <= 0) return false;
            return true;
        }
        if (cell == 0)
        {
            if (!isVehicle && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
            {
                Wild3PartyMember act = _content.World.Party[_activeMember];
                // SCUS_972.03 0x00222780..0x00222794 & 0x00188030..0x00188044: Gremlin (#122) jams cell 0 unconditionally (-6).
                if (Battle is { IsArmJammed: true }) return false;
                // SCUS_972.03 0x00222848..0x00222860 & 0x001880F8..0x00188110: Horseback (0x8000) disables empty-ARM cell 0 (-7).
                if (Battle is { IsHorsebackBattle: true } && act.Bullets <= 0) return false;
            }
            return true;
        }
        if (cell == 2)
        {
            if (isVehicle) return true;
            if (_activeMember < 0 || _activeMember >= _content.World.Party.Count) return false;
            Wild3PartyMember act = _content.World.Party[_activeMember];
            // SCUS_972.03 0x0022275C / 0x0018800C: only Misery (+0x2714) seals Arcana/Force; Amnesia (+0x2710) only zeroes EXP.
            return !act.Status.HasFlag(Wild3Status.Misery)
                && Battle is not { IsArcanaSealed: true }
                && (act.HasCopiedEnemyPowers || GetActiveMemberArcana().Count > 0);
        }
        if (cell == 4)
        {
            if (isVehicle) return true;
            if (_activeMember >= 0 && _activeMember < _content.World.Party.Count
                && _content.World.Party[_activeMember].Status.HasFlag(Wild3Status.Misery))
                return false; // SCUS_972.03 0x00222750..0x0022277C: Misery seals Force with "Heartbroken..."
            return true;
        }
        return true;
    }

    private void BuildCommandCross()
    {
        if (_statusLayer is null || _content is null) return;
        _commandCross = new Control { Name = "CommandCross", Size = new Vector2(640f, 448f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        foreach (int cell in new[] { 1, 2, 3, 4, 0 })
        {
            (Vector2 pos, _) = ResolveCrossCellVisual(0, cell);
            _commandCells[cell] = new TextureRect
            {
                Name = $"CommandCell{cell}", Position = pos, Size = new Vector2(32f, 32f),
                PivotOffset = new Vector2(16f, 16f), MouseFilter = MouseFilterEnum.Ignore,
            };
            _commandCross.AddChild(_commandCells[cell]);
        }
        _statusLayer.AddChild(_commandCross);
    }

    /// <summary>
    /// The cross's icons for its level: every cell the retail's rules offer at full brightness,
    /// the cells they do not offer dimmed.
    ///
    /// The retail draws every cell the same size -- the longplay's cross (WA3 part 1, t=1311 s)
    /// shows all five pictures in the same 32 by 32 box, the cursor's cell included, so nothing
    /// is scaled or swelled.  The retail's <c>SCUS_972.03 0x0011D390</c> cross draw blends each
    /// cell's picture with a 12-bit tint it reads from the picture descriptor's own colour
    /// register (<c>+44</c> bright, <c>+48</c> dim) under the GS multiply mode
    /// (<c>ori v1,v1,0x21</c> at <c>0x0011D8B8</c>).
    ///
    /// Fitting the footage's cells against the disc's own command icons (the executable's 32 by 32
    /// sprites at <c>0x00301690</c>) gives the retail's rule: a cell the rules offer is drawn at
    /// full brightness, and a cell they do not offer at about 0.4 of it.  The longplay's Encounter
    /// cross at t=1311 s has one Drifter and no Medium invoked, so the up cell (Medium) and the
    /// down cell (Formation) are dim while left (Auto Battle), centre (Get Ready) and right
    /// (System) are bright -- and the cursor's cell is bright whichever cell it is on.
    /// </summary>
    private void RefreshCommandCross(float time)
    {
        if (_commandCross is null || _content is null || Battle is null) return;
        bool shown = !IsExecutingRound && Battle.Outcome == Wild3BattleOutcome.Ongoing && _uiMode == BattleUiMode.CrossWheel && !SystemWindowOpen;
        _commandCross.Visible = shown;
        if (!shown) return;
        for (int cell = 0; cell < 5; cell++)
        {
            TextureRect icon = _commandCells[cell];
            (Vector2 pos, int iconId) = ResolveCrossCellVisual(_crossLevel, cell);
            icon.Position = pos;
            bool offered = IsCommandCellOffered(_crossLevel, cell);
            // The retail dims with the GS multiply mode, so the dim has to be baked into the
            // texture; a Godot Modulate would lift the dimmed cell toward the scene instead.
            icon.Texture = offered
                ? _content.LoadCommandIcon(iconId)
                : _content.LoadDimmedCommandIcon(iconId, CommandCrossDimmedTint);
            icon.Modulate = Colors.White;
            icon.Scale = Vector2.One;
            icon.ZIndex = cell == _crossCell ? 1 : 0;
        }
    }

    private int ResolveFightCrossStartCell(int memberIndex)
    {
        if (!_content.World.CursorMemory || memberIndex < 0 || memberIndex >= _rememberedCrossCell.Length) return 0;
        int saved = _rememberedCrossCell[memberIndex];
        return IsCommandCellOffered(1, saved) ? saved : 0;
    }

    private string RetailBattleNotice(int index, string fallback) =>
        _content?.Executable is { BattleCommandNotices: { } notices } && index >= 0 && index < notices.Count && notices[index].Length > 0
            ? notices[index] : fallback;

    private string RetailAutoBattleLabel(int index, string fallback) =>
        _content?.Executable is { AutoBattleLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string RetailAutoBattleHelp(int index, string fallback) =>
        _content?.Executable is { AutoBattleHelps: { } helps } && index >= 0 && index < helps.Count && helps[index].Length > 0
            ? helps[index] : fallback;

    private string RetailMenuHelp(int index, string fallback) =>
        _content?.Executable is { MenuHelps: { } helps } && index >= 0 && index < helps.Count && helps[index].Length > 0
            ? helps[index] : fallback;

    private string RetailBattleCombatMessage(int index, string fallback, params string[] args)
    {
        if (_content?.Executable is { } exe)
        {
            string msg = exe.FormatBattleCombatMessage(index, args);
            if (msg.Length > 0) return msg;
        }
        return fallback;
    }

    private string RetailVehicleActionDescription(int actionId, string fallback)
    {
        string desc = _content?.Executable?.ResolveVehicleActionDescription(actionId) ?? "";
        return desc.Length > 0 ? desc : fallback;
    }

    private string RetailBattleStatEffectMessage(int index, string fallback, params string[] args)
    {
        if (_content?.Executable is { } exe)
        {
            string msg = exe.FormatBattleStatEffectMessage(index, args);
            if (msg.Length > 0) return msg;
        }
        return fallback;
    }

    private string RetailBattleBarrierMessage(int index, string fallback) =>
        _content?.Executable is { BattleBarrierMessages: { } msgs } && index >= 0 && index < msgs.Count && msgs[index].Length > 0
            ? msgs[index] : fallback;

    private string FormatRetailEnemyBuffMessage(string enemyName, ushort buffBits)
    {
        string Stat(int idx, string fb) => RetailBattleStatEffectMessage(idx, fb);
        var parts = new List<string>(3);
        if ((buffBits & 0x0080) != 0) parts.Add($"{enemyName} is shielded by Reflect!");
        if ((buffBits & 0x0002) != 0) parts.Add($"{enemyName}'s {Stat(1, "DEF")} {Stat(15, "increased")}{Stat(17, " by 50%.")}");
        if ((buffBits & 0x0004) != 0) parts.Add($"{enemyName}'s {Stat(2, "MAG")} {Stat(15, "increased")}{Stat(17, " by 50%.")}");
        if ((buffBits & 0x0008) != 0) parts.Add($"{enemyName}'s {Stat(3, "MGR")} {Stat(15, "increased")}{Stat(17, " by 50%.")}");
        if ((buffBits & 0x0010) != 0) parts.Add($"{enemyName}'s {Stat(4, "EVA")} {Stat(15, "increased")}{Stat(18, " by 100%.")}");
        if ((buffBits & 0x0020) != 0) parts.Add($"{enemyName}'s {Stat(5, "RFX")} {Stat(15, "increased")}{Stat(17, " by 50%.")}");
        if ((buffBits & 0x4000) != 0) parts.Add($"{enemyName}'s {Stat(6, "HIT")} {Stat(15, "increased")}{Stat(17, " by 50%.")}");
        if ((buffBits & 0x0001) != 0) parts.Add($"{enemyName}{RetailBattleCombatMessage(19, "'s ability surged!")}");
        return parts.Count > 0 ? string.Join(" ", parts) : $"{enemyName}{RetailBattleCombatMessage(19, "'s ability surged!")}";
    }

    private string FormatRetailPartyDebuffMessage(string victimName, ushort debuffBits)
    {
        string Stat(int idx, string fb) => RetailBattleStatEffectMessage(idx, fb);
        var parts = new List<string>(3);
        if ((debuffBits & 0x0001) != 0) parts.Add($"{victimName}'s {Stat(0, "ATT")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0002) != 0) parts.Add($"{victimName}'s {Stat(1, "DEF")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0004) != 0) parts.Add($"{victimName}'s {Stat(2, "MAG")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0008) != 0) parts.Add($"{victimName}'s {Stat(3, "MGR")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0010) != 0) parts.Add($"{victimName}'s {Stat(4, "EVA")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0020) != 0) parts.Add($"{victimName}'s {Stat(5, "RFX")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0100) != 0) parts.Add($"{victimName}'s {Stat(6, "AIM")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}");
        if ((debuffBits & 0x0040) != 0) parts.Add($"{victimName}'s {Stat(7, "LCK")} {Stat(16, "decreased")}{Stat(19, " by one level.")}");
        return string.Join(" ", parts);
    }

    private string FormatRetailArcanaSummary(Wild3PartyMember actor, Wild3ArcanaSpell spell, Wild3ArcanaOutcome res, int enemyIndex, int allyIndex)
    {
        string allyName = allyIndex >= 0 && allyIndex < _content.World.Party.Count ? _content.World.Party[allyIndex].Name : actor.Name;
        string enemyName = Battle is { } b && enemyIndex >= 0 && enemyIndex < b.Enemies.Count ? b.Enemies[enemyIndex].Name : "Enemy";
        if (!res.Succeeded)
        {
            if (spell.Kind == Wild3ArcanaKind.CopyAbility && !res.Summary.Contains("FP", StringComparison.OrdinalIgnoreCase))
                return $"{enemyName}{RetailBattleCombatMessage(60, " has no enemy power you can acquire!")}";
            return res.Summary;
        }
        string Stat(int idx, string fb) => RetailBattleStatEffectMessage(idx, fb);
        return spell.Kind switch
        {
            Wild3ArcanaKind.Fragile => $"{enemyName}'s {Stat(1, "DEF")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}",
            Wild3ArcanaKind.FeebleMind => $"{enemyName}'s {Stat(3, "MGR")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}",
            Wild3ArcanaKind.Slow or Wild3ArcanaKind.Decelerate => $"{enemyName}'s {Stat(5, "RFX")} {Stat(16, "decreased")}{Stat(17, " by 50%.")}",
            Wild3ArcanaKind.Quicken => $"{allyName}'s {Stat(5, "RFX")} {Stat(15, "increased")}{Stat(17, " by 50%.")}",
            Wild3ArcanaKind.Lucky => $"{allyName}'s {Stat(7, "LCK")} {Stat(15, "increased")}{Stat(19, " by one level.")}",
            Wild3ArcanaKind.Revive => $"{allyName}{Stat(24, " revitalized!")}",
            Wild3ArcanaKind.Curse => RetailBattleStatEffectMessage(8, res.Summary),
            Wild3ArcanaKind.StatusLock => $"{allyName}{RetailBattleStatEffectMessage(26, ": Nullifies all status ailments except {fallen}!")}",
            Wild3ArcanaKind.Permanence => RetailBattleStatEffectMessage(27, res.Summary, allyName),
            Wild3ArcanaKind.Distortion => RetailBattleStatEffectMessage(28, res.Summary, Math.Max(1, res.Magnitude).ToString(), allyName),
            Wild3ArcanaKind.Eraser => RetailBattleStatEffectMessage(29, res.Summary, enemyName),
            Wild3ArcanaKind.Hyper => $"{allyName}{RetailBattleBarrierMessage(0, " doubled ATT damage!")}",
            Wild3ArcanaKind.Shield => $"{allyName}{RetailBattleBarrierMessage(2, " is shielded by a barrier that reduces ATT damage!")}",
            Wild3ArcanaKind.Protect => $"{allyName}{RetailBattleBarrierMessage(3, " is shielded by a barrier that reduces MAG damage!")}",
            Wild3ArcanaKind.Replay => $"{allyName}{RetailBattleCombatMessage(37, "'s action repeats after each turn!")}",
            Wild3ArcanaKind.Randomizer => Battle is { LastRandomizerArcanaSummary.Length: > 0 } ? Battle.LastRandomizerArcanaSummary : res.Summary,
            Wild3ArcanaKind.CopyAbility => RetailBattleCombatMessage(38, res.Summary, enemyName),
            Wild3ArcanaKind.Synchronizer => $"{allyName}{RetailBattleCombatMessage(39, " and status synchronized!")}",
            Wild3ArcanaKind.Exploder => RetailBattleCombatMessage(40, res.Summary, actor.Name),
            Wild3ArcanaKind.Valiant => $"{allyName}{RetailBattleCombatMessage(41, "'s ATT boosted by difference between current and max HP!")}",
            Wild3ArcanaKind.Attachment => RetailBattleCombatMessage(42, res.Summary, FormatRetailElementName(spell.Element), allyName),
            Wild3ArcanaKind.Weaken => $"{FormatRetailElementName(spell.Element)}{RetailBattleCombatMessage(44, " elemental weakness added!")}",
            Wild3ArcanaKind.Reset => $"{actor.Name} casts {spell.Name}: battle restarted from Round 1!",
            _ => res.Summary,
        };
    }

    /// <summary>Retail help line from SCUS_972.03 0x002E239C[43..51] for the highlighted System Window row.</summary>
    public string ActiveSystemHelpText =>
        RetailMenuHelp(43 + Math.Clamp(_systemRow, 0, SystemRows.Length - 1), "");

    /// <summary>
    /// The cross's input driven by SCUS_972.03 0x002E9C90 / 0x002F0770:
    /// Level 0 (Encounter Cross): Center Get Ready, Up Medium, Right System, Down Formation, Left Auto Battle.
    /// Level 1 (Fight Cross): Center Shoot/Reload, Up Item, Right Arcana, Down Guard, Left Force Ability.
    /// </summary>
    private bool CommandCrossInput(InputEvent @event)
    {
        int Toward(int cell) => _content.World.BattleCommandFixed ? cell : (_crossCell == 0 ? cell : (_crossCell == (cell + 1) % 4 + 1 ? 0 : cell));
        int move = @event.IsActionPressed("ps_up") ? 1 : @event.IsActionPressed("ps_right") ? 2 : @event.IsActionPressed("ps_down") ? 3 : @event.IsActionPressed("ps_left") ? 4 : 0;
        if (move != 0)
        {
            int next = Toward(move);
            if (IsCommandCellOffered(_crossLevel, next))
            {
                _crossCell = next;
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
            }
            else if (_crossLevel == 0 && next == 1)
            {
                bool veh = Battle is { IsSandcraftBattle: true } or { IsLombardiaBattle: true };
                // SCUS_972.03 0x00189100..0x0018914C: Flag[100] clear -> "Only available through the power of a priest."
                _logLabel.Text = veh
                    ? RetailBattleNotice(12, "It's sealed!")
                    : (_content.World[100] == 0 && _content.World.CountEquippedMediums() == 0
                        ? RetailBattleNotice(7, "Only available through the power of a priest.")
                        : RetailBattleNotice(0, "No mediums invoked."));
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 0 && next == 3)
            {
                _logLabel.Text = RetailBattleNotice(8, "No comrade in sight!");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && _acceleratorPending && next is 3 or 4)
            {
                _logLabel.Text = RetailMenuHelp(23, "Perform the command selected at the start of the turn.");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && Battle is { IsLombardiaBattle: true, LombardiaOverheatTurns: > 0 })
            {
                _logLabel.Text = "Lombardia is overheated and cannot act!";
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && next == 1 && Battle is { IsLombardiaBattle: true, LombardiaAmmo: <= 0 })
            {
                // SCUS_972.03 0x0025B7A0..0x0025B7C0: Missile Might (#114) at 0 ammo displays *0x2E3240 ("You need to reload!").
                _logLabel.Text = RetailBattleNotice(9, "You need to reload!");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && next == 0 && Battle is { IsArmJammed: true })
            {
                _logLabel.Text = RetailBattleNotice(5, "The ARM is jammed!");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && next == 0 && Battle is { IsHorsebackBattle: true }
                && _activeMember >= 0 && _activeMember < _content.World.Party.Count
                && _content.World.Party[_activeMember].Bullets <= 0)
            {
                _logLabel.Text = RetailBattleNotice(6, "Melee attacks are not possible from horseback!");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && next == 4 && _activeMember >= 0 && _activeMember < _content.World.Party.Count
                && _content.World.Party[_activeMember].Status.HasFlag(Wild3Status.Misery))
            {
                _logLabel.Text = RetailBattleNotice(2, "Heartbroken...");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else if (_crossLevel == 1 && next == 2 && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
            {
                Wild3PartyMember act = _content.World.Party[_activeMember];
                _logLabel.Text = act.Status.HasFlag(Wild3Status.Misery)
                    ? RetailBattleNotice(2, "Heartbroken...")
                    : Battle is { IsArcanaSealed: true }
                        ? (act.HasCopiedEnemyPowers ? RetailBattleNotice(4, "Enemy power is sealed!") : RetailBattleNotice(3, "Arcana is sealed!"))
                        : RetailBattleNotice(0, "No mediums invoked.");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            if (_crossLevel == 1) _crossDir = _crossCell switch { 1 => 3, 2 => 4, 4 => 1, 3 => 2, _ => 0 };
            RefreshInteractiveUi();
            return true;
        }
        if (@event.IsActionPressed("ps_cross") && _crossLevel == 1 && _acceleratorPending
            && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
        {
            _acceleratorPending = false;
            PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
            OpenForceSubMenu(_content.World.Party[_activeMember]);
            return true;
        }
        if (@event.IsActionPressed("ps_cross") && _crossLevel == 1 && _queuedCommands.Count == 0)
        {
            _crossLevel = 0; _crossCell = 0; _crossDir = 0;
            PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
            RefreshInteractiveUi();
            return true;
        }
        if (_crossLevel == 0 && (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start")))
        {
            switch (_crossCell)
            {
                case 0:
                {
                    if (Battle is { } readyBtl)
                    {
                        int firstActable = -1;
                        if (readyBtl.SystemChronosActive)
                        {
                            if (readyBtl.CanPartyMemberAct(readyBtl.SystemChronosCasterIndex))
                                firstActable = readyBtl.SystemChronosCasterIndex;
                        }
                        else
                        {
                            for (int pi = 0; pi < _content.World.Party.Count; pi++)
                            {
                                if (readyBtl.CanPartyMemberAct(pi)) { firstActable = pi; break; }
                            }
                        }
                        // SCUS_972.03 0x0025B200..0x0025B25C: When Lombardia is overheated (0x5BE710 > 0) or 0 crew can act
                        // (Ambush Round 1 / all incapacitated), Get Ready skips Level-1 and executes the round directly.
                        if (firstActable < 0)
                        {
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            _queuedCommands.Clear();
                            if (readyBtl.IsLombardiaBattle && readyBtl.LombardiaOverheatTurns > 0)
                                _logLabel.Text = "Lombardia is overheated and cannot act!";
                            StartAnimatedRoundExecution();
                            break;
                        }
                        if (_activeMember < 0 || _activeMember >= _content.World.Party.Count
                            || !readyBtl.CanPartyMemberAct(_activeMember)
                            || (readyBtl.SystemChronosActive && _activeMember != readyBtl.SystemChronosCasterIndex))
                            _activeMember = firstActable;
                    }
                    _crossLevel = 1;
                    _crossCell = ResolveFightCrossStartCell(_activeMember);
                    _crossDir = _crossCell switch { 1 => 3, 2 => 4, 4 => 1, 3 => 2, _ => 0 };
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshInteractiveUi();
                    break;
                }
                case 1: PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId); OpenMediumSubMenu(); break;
                case 2: PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId); ToggleSystemWindow(); break;
                case 3: PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId); OpenFormationSubMenu(); break;
                case 4:
                    PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                    OpenAutoBattleSubMenu();
                    break;
            }
            return true;
        }
        return false;
    }

    private Control? _systemWindow;
    private Panel? _systemChoice;
    private readonly List<(TextureRect Left, TextureRect Right)> _systemMarks = [];
    private int _systemRow = 1;

    /// <summary>Whether the System window is open over the battle.</summary>
    public bool SystemWindowOpen => _systemWindow?.Visible == true;
    private bool _systemAdjustScreenOpen;
    private int _battleDraftScreenOx, _battleDraftScreenOy;
    private bool _battleDraftScreenCustom;
    /// <summary>True while Battle System Window's interactive retail Adjust Screen (<c>0x002E3664</c>) editor is active.</summary>
    public bool SystemAdjustScreenOpen => SystemWindowOpen && _systemAdjustScreenOpen;

    private bool _systemControllerCustomizeOpen;
    private int _systemControllerCursor;
    private readonly byte[] _battleDraftControllerMap = new byte[Wild3World.ControllerActionCount];
    private bool _battleDraftControllerCustom;
    /// <summary>True while Battle System Window's interactive retail Controller Customize (<c>0x002E3624</c>) editor is active.</summary>
    public bool SystemControllerCustomizeOpen => SystemWindowOpen && _systemControllerCustomizeOpen;
    /// <summary>Current highlighted row (<c>0..13</c>) inside Battle System Window's Controller Customize editor.</summary>
    public int SystemControllerCursor => _systemControllerCursor;

    /// <summary>The System window's rows: its label and its two choices (Load, the first, is not offered in battle).</summary>
    private static readonly (string Label, string Left, string Right)[] SystemRows =
    [
        ("Load", "", ""), ("Controller", "Normal", "Customize"), ("Sound", "Stereo", "Mono"), ("Compass", "ON", "OFF"),
        ("Battle Speed", "Normal", "Turbo"), ("Battle Command", "Neutral", "Fixed"), ("Cursor", "Return", "Memory"),
        ("Screen", "Normal", "Customize"), ("Screen Saver", "ON", "OFF"),
    ];

    /// <summary>
    /// The System window as the longplay opens it on Virginia's turn (915 to 939 s): a tan window from (81, 48) to
    /// (557, 300) under a "System" tab at its top right, nine rows 25 apart from y 70, the label at x 117, the two choices'
    /// boxes at x 287 and 430 with their words beside them; the chosen box is green, the other grey, and the row the
    /// cursor is on is ringed. Load is greyed in battle. The tab and row icons come from SCUS_972.03 0x0030B690.
    /// </summary>
    private void BuildSystemWindow(Image stripes)
    {
        if (_statusLayer is null || _content is null) return;
        FontFile? face = _content.CreateGodotFont(Wild3FontFace.Main24);
        void Text(string text, Color colour, Vector2 at, float width)
        {
            var label = new Label { Text = text, Position = at, Size = new Vector2(width, 22f), MouseFilter = MouseFilterEnum.Ignore };
            if (face is not null) label.AddThemeFontOverride("font", face);
            // a little smaller than the Target window's words: "Battle Command" spans 134 pixels
            label.AddThemeFontSizeOverride("font_size", 18);
            label.AddThemeColorOverride("font_color", colour);
            _systemWindow!.AddChild(label);
        }
        _systemWindow = new Control { Name = "SystemWindow", Size = new Vector2(640f, 448f), Visible = false, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 2 };
        var body = new Panel { Position = new Vector2(81f, 48f), Size = new Vector2(476f, 252f), MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan, BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        body.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes), StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3f, 3f), Size = new Vector2(470f, 246f), MouseFilter = MouseFilterEnum.Ignore,
        });
        _systemWindow.AddChild(body);
        _systemWindow.AddChild(new Polygon2D
        {
            Polygon = [new(425f, 49f), new(425f, 24f), new(428f, 22f), new(530f, 22f), new(552f, 49f)],
            Color = StatusEdge,
        });
        _systemWindow.AddChild(new ColorRect { Color = StatusLight, Position = new Vector2(428f, 45f), Size = new Vector2(112f, 2f), MouseFilter = MouseFilterEnum.Ignore });
        Text("System", StatusLight, new Vector2(460f, 23f), 80f);
        TextureRect Icon(int index, Vector2 at)
        {
            var icon = new TextureRect { Texture = _content.LoadInterfaceIcon(index), Position = at, Size = new Vector2(24f, 20f), MouseFilter = MouseFilterEnum.Ignore };
            _systemWindow!.AddChild(icon);
            return icon;
        }
        // the tab carries the controller's icon, the rows their own (Load 13, then 5 to 12), at the spots the longplay shows
        Icon(5, new Vector2(430f, 27f));
        _systemChoice = new Panel { Position = new Vector2(92f, 69f), Size = new Vector2(458f, 22f), MouseFilter = MouseFilterEnum.Ignore };
        _systemChoice.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(StatusChoice, 0.35f), BorderColor = StatusChoiceRim,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        });
        _systemWindow.AddChild(_systemChoice);
        for (int row = 0; row < SystemRows.Length; row++)
        {
            float y = 61f + row * 25f;
            bool offered = row > 0;
            TextureRect rowIcon = Icon(row == 0 ? 13 : 4 + row, new Vector2(96f, 60f + row * 25f));
            if (!offered) rowIcon.Modulate = new Color(1f, 1f, 1f, 0.45f);
            var sysLbls = _content.Executable?.SystemSettingLabels;
            int triple = (row - 1) * 3;
            bool hasRetailTriple = offered && sysLbls is not null && triple + 2 < sysLbls.Count
                && sysLbls[triple].Length > 0 && sysLbls[triple + 1].Length > 0 && sysLbls[triple + 2].Length > 0;
            string rowLabel = hasRetailTriple ? sysLbls![triple] : SystemRows[row].Label;
            string leftLabel = hasRetailTriple ? sysLbls![triple + 1] : SystemRows[row].Left;
            string rightLabel = hasRetailTriple ? sysLbls![triple + 2] : SystemRows[row].Right;
            Text(rowLabel, offered ? StatusInk : new Color(StatusInk, 0.35f), new Vector2(117f, y), 168f);
            if (!offered) { _systemMarks.Add((null!, null!)); continue; }
            // each choice's box is an icon of its own: 15 green when taken, 14 grey when not
            _systemMarks.Add((Icon(14, new Vector2(284f, 60f + row * 25f)), Icon(14, new Vector2(428f, 60f + row * 25f))));
            Text(leftLabel, StatusInk, new Vector2(304f, y), 120f);
            Text(rightLabel, StatusInk, new Vector2(448f, y), 100f);
        }
        _statusLayer.AddChild(_systemWindow);
        RefreshSystemWindow();
    }

    /// <summary>Whether a System row's right-hand choice is the one taken.</summary>
    private bool SystemRight(int row)
    {
        Wild3World w = _content.World;
        return row switch
        {
            1 => w.ControllerCustomize, 2 => w.SoundMono, 3 => w.CompassOff, 4 => w.BattleSpeed >= 3,
            5 => w.BattleCommandFixed, 6 => w.CursorMemory, 7 => w.ScreenCustomize, 8 => w.ScreenSaverOff, _ => false,
        };
    }

    /// <summary>Takes a System row's left or right choice.</summary>
    private void SetSystemRight(int row, bool right)
    {
        Wild3World w = _content.World;
        switch (row)
        {
            case 1: w.ControllerCustomize = right; break;
            case 2: w.SoundMono = right; break;
            case 3: w.CompassOff = right; break;
            case 4: w.BattleSpeed = right ? 3 : 2; break;
            case 5: w.BattleCommandFixed = right; break;
            case 6: w.CursorMemory = right; break;
            case 7: w.ScreenCustomize = right; LayStatusOverPicture(); break;
            case 8: w.ScreenSaverOff = right; break;
        }
    }

    private void RefreshSystemWindow()
    {
        if (_systemWindow is null) return;
        Texture2D? chosen = _content.LoadInterfaceIcon(15), other = _content.LoadInterfaceIcon(14);
        for (int row = 1; row < _systemMarks.Count; row++)
        {
            bool right = SystemRight(row);
            _systemMarks[row].Left.Texture = right ? other : chosen;
            _systemMarks[row].Right.Texture = right ? chosen : other;
        }
        if (_systemChoice is not null) _systemChoice.Position = new Vector2(92f, 59f + _systemRow * 25f);
        if (_systemWindow.Visible && _logLabel is not null)
        {
            string sysHelp = ActiveSystemHelpText;
            if (sysHelp.Length > 0) _logLabel.Text = sysHelp;
        }
    }

    /// <summary>Opens or closes the System window.</summary>
    public void ToggleSystemWindow()
    {
        if (_systemWindow is null) return;
        _systemWindow.Visible = !_systemWindow.Visible;
        _systemAdjustScreenOpen = false;
        _systemControllerCustomizeOpen = false;
        if (_systemWindow.Visible) { _systemRow = 1; RefreshSystemWindow(); }
        RefreshInteractiveUi();
    }

    /// <summary>The System window's input: up and down move the cursor over the offered rows, left and right or circle take a choice, cross or select close it.</summary>
    private bool SystemWindowInput(InputEvent @event)
    {
        if (!SystemWindowOpen) return false;
        if (_systemControllerCustomizeOpen)
        {
            var lbls = _content.Executable?.ControllerCustomizeLabels;
            string Lbl(int idx, string fb) => lbls is not null && idx < lbls.Count && lbls[idx].Length > 0 ? lbls[idx] : fb;
            const int rowCount = Wild3Executable.ControllerCustomizeLabelCount; // 14: 0..9 actions, 10 Default, 11 Saved, 12 Save&Quit, 13 Quit w/o Saving
            if (@event.IsActionPressed("ps_up"))
            {
                _systemControllerCursor = (_systemControllerCursor - 1 + rowCount) % rowCount;
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
            }
            else if (@event.IsActionPressed("ps_down"))
            {
                _systemControllerCursor = (_systemControllerCursor + 1) % rowCount;
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
            }
            else if ((@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_right")) && _systemControllerCursor < Wild3World.ControllerActionCount)
            {
                int delta = @event.IsActionPressed("ps_left") ? -1 : 1;
                Wild3ControllerAction act = (Wild3ControllerAction)_systemControllerCursor;
                int curBtn = _content.World.GetConfiguredControllerButton(act);
                int nextBtn = (curBtn + delta + Wild3World.ControllerActionCount) % Wild3World.ControllerActionCount;
                _content.World.SwapControllerBinding(act, nextBtn);
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
            }
            else if (@event.IsActionPressed("ps_circle"))
            {
                if (_systemControllerCursor < Wild3World.ControllerActionCount)
                {
                    Wild3ControllerAction act = (Wild3ControllerAction)_systemControllerCursor;
                    int nextBtn = (_content.World.GetConfiguredControllerButton(act) + 1) % Wild3World.ControllerActionCount;
                    _content.World.SwapControllerBinding(act, nextBtn);
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                }
                else if (_systemControllerCursor == 10) // Default Position
                {
                    _content.World.ResetControllerBindingsToDefault();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                }
                else if (_systemControllerCursor == 11) // Saved Position
                {
                    _content.World.SetControllerBindings(_battleDraftControllerMap);
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                }
                else if (_systemControllerCursor == 12) // Save and Quit
                {
                    _content.World.ControllerCustomize = true;
                    _systemControllerCustomizeOpen = false;
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshSystemWindow();
                    if (_logLabel is not null) _logLabel.Text = Lbl(12, "Save and Quit");
                    return true;
                }
                else // 13: Quit w/o Saving
                {
                    _content.World.SetControllerBindings(_battleDraftControllerMap);
                    _content.World.ControllerCustomize = _battleDraftControllerCustom;
                    _systemControllerCustomizeOpen = false;
                    PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                    RefreshSystemWindow();
                    if (_logLabel is not null) _logLabel.Text = Lbl(13, "Quit w/o Saving");
                    return true;
                }
            }
            else if (@event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_select"))
            {
                _content.World.SetControllerBindings(_battleDraftControllerMap);
                _content.World.ControllerCustomize = _battleDraftControllerCustom;
                _systemControllerCustomizeOpen = false;
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                RefreshSystemWindow();
                if (_logLabel is not null) _logLabel.Text = Lbl(13, "Quit w/o Saving");
                return true;
            }
            if (_logLabel is not null)
            {
                if (_systemControllerCursor < Wild3World.ControllerActionCount)
                {
                    Wild3ControllerAction act = (Wild3ControllerAction)_systemControllerCursor;
                    _logLabel.Text = $"{Lbl(_systemControllerCursor, act.ToString())}: {_content.World.GetConfiguredControllerButtonName(act)} ([U/D] Row  [L/R] Remap  [O] Next  [X] {Lbl(13, "Quit w/o Saving")})";
                }
                else
                {
                    _logLabel.Text = $">> {Lbl(_systemControllerCursor, "Option")} << ([O] Confirm  [X] {Lbl(13, "Quit w/o Saving")})";
                }
            }
            return true;
        }
        if (_systemAdjustScreenOpen)
        {
            var lbls = _content.Executable?.AdjustScreenLabels;
            string Lbl(int idx, string fb) => lbls is not null && idx < lbls.Count && lbls[idx].Length > 0 ? lbls[idx] : fb;
            if (@event.IsActionPressed("ps_left")) { _content.World.AdjustScreenOffset(-2, 0); LayStatusOverPicture(); PlayBattleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (@event.IsActionPressed("ps_right")) { _content.World.AdjustScreenOffset(2, 0); LayStatusOverPicture(); PlayBattleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (@event.IsActionPressed("ps_up")) { _content.World.AdjustScreenOffset(0, -2); LayStatusOverPicture(); PlayBattleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (@event.IsActionPressed("ps_down")) { _content.World.AdjustScreenOffset(0, 2); LayStatusOverPicture(); PlayBattleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (@event.IsActionPressed("ps_triangle")) { _content.World.ResetScreenOffsetToDefault(); LayStatusOverPicture(); PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId); }
            else if (@event.IsActionPressed("ps_circle"))
            {
                _content.World.ScreenCustomize = _content.World.ScreenOffsetX != 0 || _content.World.ScreenOffsetY != 0;
                LayStatusOverPicture();
                _systemAdjustScreenOpen = false;
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshSystemWindow();
                if (_logLabel is not null) _logLabel.Text = $"{Lbl(3, "Save and Quit")} ({_content.World.ScreenOffsetX:+0;-0;0}, {_content.World.ScreenOffsetY:+0;-0;0})";
                return true;
            }
            else if (@event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_select"))
            {
                _content.World.ScreenOffsetX = _battleDraftScreenOx;
                _content.World.ScreenOffsetY = _battleDraftScreenOy;
                _content.World.ScreenCustomize = _battleDraftScreenCustom;
                LayStatusOverPicture();
                _systemAdjustScreenOpen = false;
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                RefreshSystemWindow();
                if (_logLabel is not null) _logLabel.Text = Lbl(4, "Quit w/o Saving");
                return true;
            }
            if (_logLabel is not null)
                _logLabel.Text = $"{Lbl(0, "Adjust Screen")}: X={_content.World.ScreenOffsetX:+0;-0;0}, Y={_content.World.ScreenOffsetY:+0;-0;0} ([D-Pad] Move  [Tri] {Lbl(1, "Default Position")}  [O] {Lbl(3, "Save and Quit")}  [X] {Lbl(4, "Quit w/o Saving")})";
            return true;
        }
        if (@event.IsActionPressed("ps_up"))
        {
            _systemRow = _systemRow <= 1 ? SystemRows.Length - 1 : _systemRow - 1;
            PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        else if (@event.IsActionPressed("ps_down"))
        {
            _systemRow = _systemRow >= SystemRows.Length - 1 ? 1 : _systemRow + 1;
            PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        else if (@event.IsActionPressed("ps_left"))
        {
            SetSystemRight(_systemRow, false);
            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
        }
        else if (@event.IsActionPressed("ps_right"))
        {
            SetSystemRight(_systemRow, true);
            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
        }
        else if (@event.IsActionPressed("ps_circle"))
        {
            SetSystemRight(_systemRow, !SystemRight(_systemRow));
            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
        }
        else if (@event.IsActionPressed("ps_square") && _systemRow is 1 or 7)
        {
            if (_systemRow == 1)
            {
                for (int bi = 0; bi < Wild3World.ControllerActionCount; bi++)
                    _battleDraftControllerMap[bi] = (byte)_content.World.GetConfiguredControllerButton((Wild3ControllerAction)bi);
                _battleDraftControllerCustom = _content.World.ControllerCustomize;
                _systemControllerCustomizeOpen = true;
                _systemControllerCursor = 0;
                _content.World.ControllerCustomize = true;
                var lbls = _content.Executable?.ControllerCustomizeLabels;
                string act0 = lbls is { Count: > 0 } && lbls[0].Length > 0 ? lbls[0] : "Menu";
                if (_logLabel is not null)
                    _logLabel.Text = $"{act0}: {_content.World.GetConfiguredControllerButtonName(Wild3ControllerAction.Menu)} ([U/D] Row  [L/R] Remap  [X] Quit w/o Saving)";
                PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
            }
            else
            {
                _battleDraftScreenOx = _content.World.ScreenOffsetX;
                _battleDraftScreenOy = _content.World.ScreenOffsetY;
                _battleDraftScreenCustom = _content.World.ScreenCustomize;
                _systemAdjustScreenOpen = true;
                _content.World.ScreenCustomize = true;
                LayStatusOverPicture();
                var lbls = _content.Executable?.AdjustScreenLabels;
                string adj = lbls is { Count: > 0 } && lbls[0].Length > 0 ? lbls[0] : "Adjust Screen";
                if (_logLabel is not null)
                    _logLabel.Text = $"{adj}: X={_content.World.ScreenOffsetX:+0;-0;0}, Y={_content.World.ScreenOffsetY:+0;-0;0}";
                PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
            }
        }
        else if (@event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_select"))
        {
            PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
            ToggleSystemWindow();
            return true;
        }
        else return true;
        RefreshSystemWindow();
        return true;
    }

    private void RefreshTargetWindow()
    {
        if (_targetWindow is null || Battle is null || _content is null) return;
        bool choosingEnemy = !IsExecutingRound && Battle.Outcome == Wild3BattleOutcome.Ongoing && _uiMode is BattleUiMode.TargetSelect or BattleUiMode.GatlingTargetSelect;
        bool choosingAlly = !IsExecutingRound && Battle.Outcome == Wild3BattleOutcome.Ongoing && _uiMode == BattleUiMode.AllyTargetSelect;
        bool choosing = choosingEnemy || choosingAlly;
        _targetWindow.Visible = choosing;
        if (_ammoTab is not null) _ammoTab.Visible = choosingEnemy;
        if (_ammoTabRule is not null) _ammoTabRule.Visible = choosingEnemy;
        if (_ammoLabel is not null) _ammoLabel.Visible = choosingEnemy;
        if (_activeMember >= 0 && _activeMember < _content.World.Party.Count && _ammoLabel is not null)
        {
            float shift = 640f / Math.Max(1, _content.World.Party.Count) * _activeMember;
            if (_ammoTab is not null) _ammoTab.Position = new Vector2(shift, 0f);
            if (_ammoTabRule is not null) _ammoTabRule.Position = new Vector2(7f + shift, 354f);
            _ammoLabel.Position = new Vector2(40f + shift, 338f);
            Wild3PartyMember m = _content.World.Party[_activeMember];
            _ammoLabel.Text = $"{m.Bullets}/ {m.MaxBullets}";
        }
        if (!choosing) return;
        int shown = 0, chosenRow = 0;
        if (choosingAlly)
        {
            _selectedAlly = Math.Clamp(_selectedAlly, 0, Math.Max(0, _content.World.Party.Count - 1));
            for (int i = 0; i < _content.World.Party.Count && shown < _targetRows.Count; i++)
            {
                Wild3PartyMember pm = _content.World.Party[i];
                if (i == _selectedAlly) chosenRow = shown;
                string hpTxt = pm.Hp <= 0 ? "KO" : $"{pm.Hp}/{pm.MaxHp}";
                _targetRows[shown++].Text = $"{pm.Name} {hpTxt}";
            }
        }
        else
        {
            for (int i = 0; i < Battle.Enemies.Count && shown < _targetRows.Count; i++)
            {
                if (!Battle.Enemies[i].Alive) continue;
                if (i == _selectedEnemy) chosenRow = shown;
                _targetRows[shown++].Text = Battle.Enemies[i].Name;
            }
        }
        for (int r = shown; r < _targetRows.Count; r++) _targetRows[r].Text = "";
        if (_targetChoice is not null) _targetChoice.Position = new Vector2(480f, 337f + chosenRow * 18f);
    }

    /// <summary>
    /// The encounter's opening, as the longplay's first battle shows it (896.5 to 898.3 s): the field's last picture
    /// breaks into small triangular shards that come away from the outside in, the player's surroundings last, and
    /// tumble down over the battle for about 1.7 s.
    /// </summary>
    private sealed partial class EncounterShatter : Control
    {
        private const float CellPixels = 26f, Release = 0.75f, Fall = 0.95f;
        private readonly Texture2D _picture;
        private readonly Vector2[] _corners;
        private readonly Vector2[] _uv;
        private readonly float[] _delay, _spin, _spinRate;
        private readonly Vector2[] _drift;
        private float _time;

        public EncounterShatter(Image picture, Vector2 focus)
        {
            Name = "EncounterShatter";
            MouseFilter = MouseFilterEnum.Ignore;
            _picture = ImageTexture.CreateFromImage(picture);
            Vector2 size = new(picture.GetWidth(), picture.GetHeight());
            Size = size;
            int columns = Math.Max(1, (int)(size.X / CellPixels)), rows = Math.Max(1, (int)(size.Y / CellPixels));
            var random = new Random(0x5A11);
            var grid = new Vector2[(columns + 1) * (rows + 1)];
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= columns; x++)
                {
                    float jx = x == 0 || x == columns ? 0f : (float)(random.NextDouble() - 0.5) * CellPixels * 0.7f;
                    float jy = y == 0 || y == rows ? 0f : (float)(random.NextDouble() - 0.5) * CellPixels * 0.7f;
                    grid[y * (columns + 1) + x] = new Vector2(x * size.X / columns + jx, y * size.Y / rows + jy);
                }
            int count = columns * rows * 2;
            _corners = new Vector2[count * 3];
            _uv = new Vector2[count * 3];
            _delay = new float[count];
            _spin = new float[count];
            _spinRate = new float[count];
            _drift = new Vector2[count];
            float reach = Math.Max(Math.Max(focus.Length(), (size - focus).Length()), Math.Max(new Vector2(size.X - focus.X, focus.Y).Length(), new Vector2(focus.X, size.Y - focus.Y).Length()));
            int t = 0;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    Vector2 a = grid[y * (columns + 1) + x], b = grid[y * (columns + 1) + x + 1];
                    Vector2 c = grid[(y + 1) * (columns + 1) + x], d = grid[(y + 1) * (columns + 1) + x + 1];
                    bool flip = random.Next(2) == 0;
                    Vector2[][] halves = flip ? [[a, b, d], [a, d, c]] : [[a, b, c], [b, d, c]];
                    foreach (Vector2[] tri in halves)
                    {
                        for (int k = 0; k < 3; k++) { _corners[t * 3 + k] = tri[k]; _uv[t * 3 + k] = tri[k] / size; }
                        Vector2 centre = (tri[0] + tri[1] + tri[2]) / 3f;
                        float outside = Math.Clamp((centre - focus).Length() / reach, 0f, 1f);
                        _delay[t] = (1f - outside) * Release + (float)random.NextDouble() * 0.12f;
                        _spin[t] = (float)random.NextDouble() * MathF.Tau;
                        _spinRate[t] = 6f + (float)random.NextDouble() * 10f;
                        Vector2 away = (centre - focus).Normalized();
                        _drift[t] = away * (60f + (float)random.NextDouble() * 140f) + new Vector2((float)(random.NextDouble() - 0.5) * 80f, -(float)random.NextDouble() * 60f);
                        t++;
                    }
                }
        }

        public override void _Process(double delta)
        {
            _time += (float)delta;
            if (_time > Release + 0.12f + Fall) { QueueFree(); return; }
            QueueRedraw();
        }

        public override void _Draw()
        {
            var points = new Vector2[3];
            var uvs = new Vector2[3];
            var colours = new Color[3];
            for (int i = 0; i < _delay.Length; i++)
            {
                float age = _time - _delay[i];
                if (age > Fall) continue;
                Vector2 centre = (_corners[i * 3] + _corners[i * 3 + 1] + _corners[i * 3 + 2]) / 3f;
                float tumble = 1f, shade = 1f;
                Vector2 at = centre;
                if (age > 0f)
                {
                    at = centre + _drift[i] * age + new Vector2(0f, 900f * age * age);
                    float turn = _spin[i] + _spinRate[i] * age;
                    tumble = MathF.Cos(turn);
                    // a shard turned edge-on to the light goes dark, as retail's do
                    shade = 0.25f + 0.75f * MathF.Abs(tumble);
                }
                if (MathF.Abs(tumble) < 0.01f) continue;
                float scale = age > 0f ? 1f - 0.35f * age / Fall : 1f;
                for (int k = 0; k < 3; k++)
                {
                    Vector2 r = (_corners[i * 3 + k] - centre) * scale;
                    points[k] = at + new Vector2(r.X * tumble, r.Y);
                    uvs[k] = _uv[i * 3 + k];
                    colours[k] = new Color(shade, shade, shade);
                }
                DrawPolygon(points, colours, uvs, _picture);
            }
        }
    }

    /// <summary>Opens the battle by breaking <paramref name="picture"/>, the field's last frame, into shards around <paramref name="focus"/>.</summary>
    private CanvasLayer? _shatterLayer;

    private void DismissEncounterShatter()
    {
        if (_shatterLayer is not null && GodotObject.IsInstanceValid(_shatterLayer))
        {
            _shatterLayer.GetParent()?.RemoveChild(_shatterLayer);
            _shatterLayer.QueueFree();
        }
        _shatterLayer = null;
    }

    public void ShatterFrom(Image picture, Vector2 focus)
    {
        if (picture.IsEmpty()) return;
        DismissEncounterShatter();
        var layer = new CanvasLayer { Name = "EncounterShatterLayer", Layer = 60 };
        layer.AddChild(new EncounterShatter(picture, focus));
        AddChild(layer);
        _shatterLayer = layer;
        GetTree().CreateTimer(Release() + 0.2f).Timeout += () =>
        {
            if (ReferenceEquals(_shatterLayer, layer)) _shatterLayer = null;
            if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
        };
        static float Release() => 0.75f + 0.12f + 0.95f;
    }

    private Image? _resultsStripes;
    private Control? _resultsWindow;
    private int _resultsPage;

    /// <summary>
    /// The Results window a won battle ends in, as the longplay's first battle shows it, in picture pixels over a black
    /// picture. Page one (946.5 s): a dark tab named Results at the top left (65 to 167 from y 16); the EXP and Gella
    /// won (65 to 277, y 44 to 108); the EXP BONUS RATE of each Drifter (y 113 to 241); the Items won (283 to 515, y 44
    /// to 241); and a bar (y 247 to 285) with the button and NEXT PAGE. Page two (947.5 s): a panel for each of four
    /// Drifters (65 to 318 and 322 to 575, y 44 to 213 and 217 to 387) with LV and name, HP, VIT and its gauge, EXP won
    /// and held, NXT and the condition, and a bar (y 390 to 431) with the Gella won and held, the button and EXIT.
    /// </summary>
    /// <summary>Where the items' icons begin among the interface's icons: item n is icon 64 + n (the draw at 0x126840).</summary>
    private const int ItemIconBase = 64;

    private Control? _battleChestWindow;
    private TextureRect? _chestOpenCursor;
    private TextureRect? _chestLeaveCursor;
    private bool _battleChestSelectedOpen = true;

    /// <summary>True while the retail post-battle treasure chest prompt ("You find a treasure chest." / Open / Leave) is displayed.</summary>
    public bool BattleChestPromptOpen => _battleChestWindow is { Visible: true };
    /// <summary>Selected choice on the retail Battle Treasure Chest prompt (<c>true</c> = <c>Open</c>, <c>false</c> = <c>Leave</c>).</summary>
    public bool BattleChestSelectedOpen => _battleChestSelectedOpen;

    private void DismissBattleChestWindow()
    {
        if (_battleChestWindow is not null && GodotObject.IsInstanceValid(_battleChestWindow))
        {
            _battleChestWindow.GetParent()?.RemoveChild(_battleChestWindow);
            _battleChestWindow.QueueFree();
        }
        _battleChestWindow = null;
        _chestOpenCursor = null;
        _chestLeaveCursor = null;
    }

    /// <summary>Opens the retail post-battle treasure chest prompt (<c>SCUS_972.03 0x002E35BC</c>) above the 3D Battle Treasure Chest.</summary>
    public void OpenBattleChestPrompt()
    {
        if (_statusLayer is null || _content is null || Battle is null) return;
        DismissEncounterShatter();
        DismissResultsWindow();
        DismissBattleChestWindow();
        _battleChestSelectedOpen = true;
        if (_victoryChestMesh3D is not null && _victoryChestFrames.Length > 0)
        {
            _victoryChestMesh3D.Visible = true;
            _victoryChestMesh3D.Mesh = _victoryChestFrames[0];
        }
        // SCUS_972.03 0x0023290C -> 0x0026ECE0 -> 0x0026ED64: post-battle treasure chest spawn plays 0x4002.
        PlayBattleCoreSfx(Wild3Battle.RetailBattleChestSpawnSfxId);
        string promptText = _content.Executable is { BattleChestPrompts.Count: >= 3 }
            ? _content.Executable.BattleChestPrompts[0] : "You find a treasure chest.";
        string openText = _content.Executable is { BattleChestPrompts.Count: >= 3 }
            ? _content.Executable.BattleChestPrompts[1] : "Open";
        string leaveText = _content.Executable is { BattleChestPrompts.Count: >= 3 }
            ? _content.Executable.BattleChestPrompts[2] : "Leave";
        FontFile? face = _content.CreateGodotFont(Wild3FontFace.Main24);

        var root = new Control { Name = "BattleChestWindow", Size = new Vector2(640f, 448f), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 8 };
        var box = new Panel { Position = new Vector2(140f, 252f), Size = new Vector2(360f, 128f), MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan, BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        if (_resultsStripes is not null)
            box.AddChild(new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(_resultsStripes), StretchMode = TextureRect.StretchModeEnum.Tile,
                Position = new Vector2(2f, 2f), Size = new Vector2(356f, 124f), MouseFilter = MouseFilterEnum.Ignore,
            });
        box.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(2f, 2f), Size = new Vector2(356f, 4f), MouseFilter = MouseFilterEnum.Ignore });
        root.AddChild(box);

        Label ChestText(string text, float x, float y, float w, Color col, int sz = 18)
        {
            var l = new Label { Text = text, Position = new Vector2(x, y), Size = new Vector2(w, sz + 8f), MouseFilter = MouseFilterEnum.Ignore };
            if (face is not null) l.AddThemeFontOverride("font", face);
            l.AddThemeFontSizeOverride("font_size", sz);
            l.AddThemeColorOverride("font_color", col);
            root.AddChild(l);
            return l;
        }
        // SCUS_972.03 0x002322E0..0x002323B0 & 0x002EFEB0: preview the active trap ("<TrapName> trap is set.") before Open/Leave
        string trapWarning = Battle.ChestTrapRate > 0
            ? (_content.Executable?.FormatBattleChestTrapWarning(Battle.ChestTrapId) ?? "")
            : "";
        Label titleLbl = ChestText(promptText, 160f, 260f, 320f, StatusInk, 18);
        titleLbl.Name = "BattleChestPromptLabel";
        if (trapWarning.Length > 0)
        {
            Label trapWarnLbl = ChestText(trapWarning, 160f, 282f, 320f, Color.Color8(165, 32, 24), 16);
            trapWarnLbl.Name = "BattleChestTrapWarningLabel";
        }
        float choiceY = trapWarning.Length > 0 ? 312f : 304f;
        ChestText(openText, 212f, choiceY, 120f, Color.Color8(3, 63, 0), 19);
        ChestText(leaveText, 368f, choiceY, 120f, StatusInk, 19);

        if (_bevelCursorTex is not null)
        {
            _chestOpenCursor = new TextureRect { Name = "ChestOpenCursor", Texture = _bevelCursorTex, Position = new Vector2(184f, choiceY + 2f), Size = new Vector2(20f, 20f), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
            _chestLeaveCursor = new TextureRect { Name = "ChestLeaveCursor", Texture = _bevelCursorTex, Position = new Vector2(340f, choiceY + 2f), Size = new Vector2(20f, 20f), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
            root.AddChild(_chestOpenCursor);
            root.AddChild(_chestLeaveCursor);
        }
        if (_content.LoadButtonPromptTexture(Wild3ButtonPrompt.Circle) is { } circTex)
            root.AddChild(new TextureRect { Texture = circTex, Position = new Vector2(160f, 352f), Size = new Vector2(38f, 16f), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
        ChestText("Select", 204f, 348f, 120f, Color.Color8(3, 63, 0), 15);

        _statusLayer.AddChild(root);
        _battleChestWindow = root;
        UpdateBattleChestCursorVisuals();
        PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
    }

    private void UpdateBattleChestCursorVisuals()
    {
        if (_chestOpenCursor is not null) _chestOpenCursor.Visible = _battleChestSelectedOpen;
        if (_chestLeaveCursor is not null) _chestLeaveCursor.Visible = !_battleChestSelectedOpen;
    }

    /// <summary>Executes Open or Leave on the active retail Battle Treasure Chest and transitions cleanly into Battle Results.</summary>
    public Wild3BattleChestOutcome? ResolveInteractiveBattleChest(bool open)
    {
        if (Battle is not { } battle) return null;
        Wild3BattleChestOutcome outcome = battle.ResolveBattleChest(open, -1, _content.Executable);
        DismissBattleChestWindow();
        if (!open)
        {
            PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
        }
        else if (!outcome.HadTrap || outcome.Disarmed)
        {
            // SCUS_972.03 0x001B7D50..0x001B7DAC: play 0x800C if any awarded item has Flags1 & 0x40, else 0x800B.
            int chestSfx = Wild3Executable.ItemGetSfxId;
            if (_content.Executable is { } chestExe)
            {
                foreach (int itemId in outcome.AwardedItems)
                {
                    if (chestExe.ItemPickupSfxId(itemId) == Wild3Executable.DiscoveryFanfareSfxId)
                    {
                        chestSfx = Wild3Executable.DiscoveryFanfareSfxId;
                        break;
                    }
                }
            }
            PlayBattleUiSfx(chestSfx);
        }
        else
        {
            // SCUS_972.03 0x0026F0B0..0x0026F0CC & 0x0026F6EC: Traps 0..10 play 0x401B; Trap 11 (Exploded) plays 0x401C.
            PlayBattleUiSfx(outcome.Exploded ? Wild3Battle.RetailBattleChestExplodeSfxId : Wild3Battle.RetailBattleChestTrapSfxId);
            if (_victoryChestMesh3D is not null && _impactBurst3D is not null)
            {
                _impactBurst3D.Position = _victoryChestMesh3D.Position + new Vector3(0f, 3.0f, 0f);
                _impactBurst3D.Visible = true;
                _impactBurstTimer = 0.55f;
            }
        }
        _logLabel.Text = outcome.Notice;
        ShowResultsPage(1);
        RefreshView();
        return outcome;
    }

    private void DismissResultsWindow()
    {
        DismissBattleChestWindow();
        if (_resultsWindow is not null && GodotObject.IsInstanceValid(_resultsWindow))
        {
            _resultsWindow.GetParent()?.RemoveChild(_resultsWindow);
            _resultsWindow.QueueFree();
        }
        _resultsWindow = null;
        _resultsPage = 0;
    }

    private void ShowResultsPage(int page)
    {
        if (_statusLayer is null || _content is null || Battle is not { } battle) return;
        DismissEncounterShatter();
        DismissResultsWindow();
        _resultsPage = page;
        var root = new Control { Name = "ResultsWindow", Size = new Vector2(640f, 448f), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 8 };
        root.AddChild(new ColorRect { Color = Colors.Black, Position = new Vector2(-400f, -200f), Size = new Vector2(1440f, 848f), MouseFilter = MouseFilterEnum.Ignore });
        FontFile? face = _content.CreateGodotFont(Wild3FontFace.Main24);
        FontFile? bold = _content.CreateBoldFont();
        void Box(float x0, float y0, float x1, float y1)
        {
            var panel = new Panel { Position = new Vector2(x0, y0), Size = new Vector2(x1 - x0, y1 - y0), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = StatusTan, BorderColor = StatusEdge,
                BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            });
            if (_resultsStripes is not null)
                panel.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(_resultsStripes), StretchMode = TextureRect.StretchModeEnum.Tile,
                    Position = new Vector2(2f, 2f), Size = new Vector2(x1 - x0 - 4f, y1 - y0 - 4f), MouseFilter = MouseFilterEnum.Ignore,
                });
            panel.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(2f, 2f), Size = new Vector2(x1 - x0 - 4f, 4f), MouseFilter = MouseFilterEnum.Ignore });
            root.AddChild(panel);
        }
        Label Text(string text, float x, float y, float width, Color colour, bool heavy, int size = 16, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var label = new Label { Text = text, Position = new Vector2(x, y - size * 0.6f), Size = new Vector2(width, size * 1.2f), HorizontalAlignment = align, MouseFilter = MouseFilterEnum.Ignore };
            if ((heavy ? bold : face) is { } f) label.AddThemeFontOverride("font", f);
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", colour);
            root.AddChild(label);
            return label;
        }
        Color green = Color.Color8(3, 63, 0);
        root.AddChild(new Polygon2D { Polygon = [new(65f, 44f), new(65f, 18f), new(68f, 16f), new(148f, 16f), new(168f, 44f)], Color = StatusEdge });
        root.AddChild(new ColorRect { Color = StatusLight, Position = new Vector2(68f, 41f), Size = new Vector2(92f, 2f), MouseFilter = MouseFilterEnum.Ignore });
        var rsLbls = _content.Executable?.ResultsAndStatusLabels;
        string Rs(int idx, string fb) => rsLbls is not null && idx < rsLbls.Count && rsLbls[idx].Length > 0 ? rsLbls[idx] : fb;
        Text(Rs(0, "Results"), 73f, 31f, 90f, StatusLight, false, 18);
        if (page == 1)
        {
            if (battle.LeveledUpMembers.Count > 0 || battle.MtcLeveledUpMembers.Count > 0) PlayBattleUiSfx(Wild3Executable.LevelUpFanfareSfxId);
            Box(65f, 44f, 277f, 108f);
            Box(65f, 113f, 277f, 241f);
            Box(283f, 44f, 515f, 241f);
            Box(65f, 247f, 515f, 285f);
            Text(Rs(1, "EXP"), 80f, 65f, 80f, green, false, 18);
            Text(Rs(2, "Gella"), 80f, 87f, 80f, green, false, 18);
            Text(battle.LastBaseExp.ToString(CultureInfo.InvariantCulture), 180f, 65f, 85f, StatusInk, true, 15, HorizontalAlignment.Right);
            Text(battle.LastGainedGella.ToString(CultureInfo.InvariantCulture), 180f, 87f, 85f, StatusInk, true, 15, HorizontalAlignment.Right);
            Text("EXP BONUS RATE", 80f, 136f, 190f, green, true, 15);
            for (int i = 0; i < _content.World.Party.Count && i < 4; i++)
            {
                float memberMult = i < battle.LastBonusMultiplierPerMember.Count
                    ? battle.LastBonusMultiplierPerMember[i]
                    : battle.BonusMultiplier;
                string rate = "x " + memberMult.ToString("0.0", CultureInfo.InvariantCulture);
                Text(_content.World.Party[i].Name, 80f, 158f + i * 21f, 120f, StatusInk, false, 17);
                Label rateLabel = Text(rate, 180f, 158f + i * 21f, 85f, StatusInk, true, 15, HorizontalAlignment.Right);
                rateLabel.Name = $"ResultsBonusRate{i}";
            }
            Text(Rs(3, "Items"), 296f, 67f, 100f, green, false, 17);
            int row = 0;
            if (_content.Catalog is { } catalog)
                foreach (IGrouping<int, int> drop in battle.DroppedItems.GroupBy(id => id))
                {
                    string name = drop.Key >= 0 && drop.Key < catalog.ItemNames.Count ? catalog.ItemNames[drop.Key] : "";
                    // each item's own icon (64 + the item's number), as the longplay's Heal Berry at (296, 88)
                    root.AddChild(new TextureRect { Texture = _content.LoadInterfaceIcon(ItemIconBase + drop.Key), Position = new Vector2(296f, 88f + row * 21f), Size = new Vector2(24f, 20f), MouseFilter = MouseFilterEnum.Ignore });
                    Text(name, 316f, 98f + row * 21f, 150f, StatusInk, false, 17);
                    Text(drop.Count().ToString(CultureInfo.InvariantCulture), 440f, 98f + row * 21f, 45f, StatusInk, true, 15, HorizontalAlignment.Right);
                    if (++row >= 6) break;
                }
            // no item: the longplay's list reads "Nothing" (1402 s), in the item names' column
            if (row == 0) Text(Rs(6, "Nothing"), 296f, 98f, 150f, StatusInk, false, 17);
            if (battle.LastBattleChestOutcome is { Notice.Length: > 0 } chestOutcome)
            {
                Color chestCol = !chestOutcome.Opened || !chestOutcome.HadTrap || chestOutcome.Disarmed ? green : Color.Color8(165, 32, 24);
                string resultsChestText = chestOutcome.Exploded
                    ? RetailBattleCombatMessage(61, chestOutcome.Notice)
                    : chestOutcome.Notice;
                Label chestLbl = Text(resultsChestText, 80f, 266f, 270f, chestCol, true, 14);
                chestLbl.Name = "ResultsChestNotice";
            }
            if (_content.LoadButtonPromptTexture(Wild3ButtonPrompt.Circle) is { } nextBtnTex)
                root.AddChild(new TextureRect { Name = "ResultsCirclePrompt", Texture = nextBtnTex, Position = new Vector2(356f, 258f), Size = new Vector2(38f, 16f), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
            else
                Text("⊗", 366f, 266f, 22f, Color.Color8(60, 60, 70), false, 20);
            Text("NEXT PAGE", 400f, 266f, 110f, green, true, 15);
        }
        else
        {
            // SCUS_972.03 0x00234734..0x00234788 (EXP/Gella tally 0x8011) & 0x00234BD0..0x00234C1C (post-battle VIT recovery 0x807E).
            if (battle.LastGainedExp > 0 || battle.LastGainedGella > 0) PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
            if (battle.LastVitRecoveredHp > 0) PlayBattleUiSfx(Wild3Executable.BattleResultTallySfxId);
            float[] xs = [65f, 322f];
            float[] ys = [44f, 217f];
            for (int i = 0; i < 4; i++)
            {
                float x0 = xs[i % 2], y0 = ys[i / 2];
                Box(x0, y0, x0 + 253f, y0 + (i < 2 ? 169f : 170f));
                if (i >= _content.World.Party.Count) continue;
                Wild3PartyMember m = _content.World.Party[i];
                // the member's bust, faded behind the figures as on the status window (10:17)
                if (i < _statusBusts.Count && _statusBusts[i] is { } bust)
                {
                    var bustClip = new Control { Name = "ResultsBust", Position = new Vector2(x0 + 4f, y0 + 3f), Size = new Vector2(245f, i < 2 ? 163f : 164f), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
                    bustClip.AddChild(new TextureRect
                    {
                        Texture = bust,
                        Position = new Vector2(28f, 0f),
                        Size = new Vector2(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        Modulate = new Color(1f, 1f, 1f, 0.4f),
                        MouseFilter = MouseFilterEnum.Ignore,
                    });
                    root.AddChild(bustClip);
                }
                float x = x0 + 15f;
                Text("LV", x, y0 + 22f, 60f, green, true, 15);
                Text(m.Level.ToString(CultureInfo.InvariantCulture), x + 45f, y0 + 22f, 60f, StatusInk, true, 15, HorizontalAlignment.Right);
                Text(m.Name, x + 114f, y0 + 22f, 120f, StatusInk, false, 17);
                Text("HP", x, y0 + 43f, 60f, green, true, 15);
                Text("VIT", x, y0 + 64f, 60f, green, true, 15);
                root.AddChild(new ColorRect { Color = Color.Color8(40, 34, 30), Position = new Vector2(x0 + 155f, y0 + 57f), Size = new Vector2(82f, 12f), MouseFilter = MouseFilterEnum.Ignore });
                // HP climbs and VIT drains as VIT pays for the missing HP, as the longplay's page two shows
                (int hpFrom, int vitFrom) = i < battle.HpVitBeforeRecovery.Count ? battle.HpVitBeforeRecovery[i] : (m.Hp, m.Vit);
                int hpCount = root.GetChildCount();
                Text("", x + 45f, y0 + 43f, 99f, StatusInk, true, 15, HorizontalAlignment.Right);
                var hpLabel = (Label)root.GetChild(hpCount);
                Text("", x + 45f, y0 + 64f, 89f, StatusInk, true, 15, HorizontalAlignment.Right);
                var vitLabel = (Label)root.GetChild(hpCount + 1);
                // the gauge darkens to the left, from (236, 135, 56) at its full end to (155, 50, 0) at its start (10:17),
                // and a shorter gauge cuts the ramp rather than squeezing it
                var vitBar = new Control { Position = new Vector2(x0 + 156f, y0 + 58f), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
                vitBar.AddChild(new TextureRect
                {
                    Texture = new GradientTexture2D { Width = 80, Height = 1, Gradient = new Gradient { Colors = [Color.Color8(155, 50, 0), Color.Color8(236, 135, 56)], Offsets = [0f, 1f] } },
                    Size = new Vector2(80f, 10f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    MouseFilter = MouseFilterEnum.Ignore,
                });
                root.AddChild(vitBar);
                int hpTo = m.Hp, vitTo = m.Vit, maxHp = m.MaxHp;
                void Show(float t)
                {
                    int hp = (int)MathF.Round(Mathf.Lerp(hpFrom, hpTo, t)), vit = (int)MathF.Round(Mathf.Lerp(vitFrom, vitTo, t));
                    hpLabel.Text = $"{hp,3}/ {maxHp,3}";
                    vitLabel.Text = $"{vit,3}/100";
                    vitBar.Size = new Vector2(80f * Math.Clamp(vit, 0, 100) / 100f, 10f);
                }
                Show(0f);
                root.CreateTween().TweenMethod(Callable.From<float>(Show), 0f, 1f, Math.Max(0.1f, Math.Abs(hpTo - hpFrom) * 0.25f)).SetDelay(0.3f);
                Text("EXP", x, y0 + 105f, 60f, green, true, 15);
                // the total, then what the battle still has to give, counted across a point a frame: Virginia's first
                // reads "0+ 2" as the page opens and "2+ 0" a frame on, her NXT falling 7 to 5 (10:17)
                int expGain = i < battle.LastGainedExpPerMember.Count ? battle.LastGainedExpPerMember[i] : battle.LastGainedExp;
                int expTotal = m.Experience, nxtNow = m.ExpToNextLevel(_content.World.ExperienceTable);
                Label expSoFar = Text("", x + 60f, y0 + 105f, 80f, StatusInk, true, 15, HorizontalAlignment.Right);
                Label expLeft = Text("", x + 140f, y0 + 105f, 83f, StatusInk, true, 15, HorizontalAlignment.Right);
                Text("NXT", x, y0 + 126f, 60f, green, true, 15);
                Label nxt = Text("", x + 60f, y0 + 126f, 70f, StatusInk, true, 15, HorizontalAlignment.Right);
                void CountExp(int given)
                {
                    expSoFar.Text = $"{Math.Max(0, expTotal - expGain + given)}+";
                    expLeft.Text = (expGain - given).ToString(CultureInfo.InvariantCulture);
                    // NXT from the running total, so a count that crosses a level shows the next one's distance
                    int soFar = Math.Max(0, expTotal - expGain + given), toNext = nxtNow + expGain - given;
                    if (nxtNow > 0 || given < expGain)
                        foreach (int need in _content.World.ExperienceTable)
                            if (need > soFar) { toNext = need - soFar; break; }
                    nxt.Text = (given == expGain ? nxtNow : toNext).ToString(CultureInfo.InvariantCulture);
                }
                CountExp(0);
                if (expGain > 0) root.CreateTween().TweenMethod(Callable.From<int>(CountExp), 0, expGain, expGain / ResultsCountPerSecond).SetDelay(1f / 60f);
                bool lvUp = battle.LeveledUpMembers.Contains(m.Name);
                bool mtcUp = battle.MtcLeveledUpMembers.Contains(m.Name);
                if (lvUp || mtcUp)
                    Text(lvUp && mtcUp ? "LVL/MTC UP!" : (lvUp ? "LEVEL UP!" : "MTC UP!"), x + 135f, y0 + 126f, 105f, Color.Color8(170, 52, 0), true, 14, HorizontalAlignment.Right);
                if (m.Hp > 0 && m.Status == Wild3Status.None)
                {
                    if (_conditionGreenWordTex is not null)
                    {
                        root.AddChild(new TextureRect
                        {
                            Name = $"ConditionGreen{i}",
                            Texture = _conditionGreenWordTex,
                            Position = new Vector2(x, y0 + 146f),
                            Size = new Vector2(Wild3SysArchive.ConditionGreenWord.Width, Wild3SysArchive.ConditionGreenWord.Height),
                            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                            MouseFilter = MouseFilterEnum.Ignore,
                        });
                    }
                    else
                    {
                        Text("CONDITION GREEN!", x, y0 + 147f, 230f, green, true, 15);
                    }
                }
                else if (m.Hp > 0 && m.Status != Wild3Status.None)
                {
                    Label statusNotice = Text($"STATUS: {m.Status.ToString().ToUpperInvariant()}", x, y0 + 147f, 230f, Color.Color8(165, 32, 24), true, 14);
                    statusNotice.Name = $"ConditionStatus{i}";
                }
            }
            Box(65f, 390f, 575f, 431f);
            Text("Gella", 80f, 411f, 80f, green, false, 18);
            // counted as EXP is: "0+ 4", "2+ 2", "4+ 0" a frame apart (10:17)
            int gellaGain = battle.LastGainedGella, gellaTotal = _content.World.Gella;
            Label gellaSoFar = Text("", 160f, 411f, 80f, StatusInk, true, 15, HorizontalAlignment.Right);
            Label gellaLeft = Text("", 243f, 411f, 80f, StatusInk, true, 15, HorizontalAlignment.Right);
            void CountGella(int given)
            {
                gellaSoFar.Text = $"{Math.Max(0, gellaTotal - gellaGain + given)}+";
                gellaLeft.Text = (gellaGain - given).ToString(CultureInfo.InvariantCulture);
            }
            CountGella(0);
            if (gellaGain > 0) root.CreateTween().TweenMethod(Callable.From<int>(CountGella), 0, gellaGain, gellaGain / ResultsCountPerSecond).SetDelay(1f / 60f);
            if (_content.LoadButtonPromptTexture(Wild3ButtonPrompt.Circle) is { } exitBtnTex)
                root.AddChild(new TextureRect { Name = "ResultsCirclePrompt", Texture = exitBtnTex, Position = new Vector2(468f, 403f), Size = new Vector2(38f, 16f), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
            else
                Text("⊗", 477f, 411f, 22f, Color.Color8(60, 60, 70), false, 20);
            Text("EXIT", 512f, 411f, 60f, green, true, 15);
        }
        _statusLayer.AddChild(_resultsWindow = root);
    }

    private Control? _hitCounter;
    private readonly List<TextureRect> _hitDigits = [];
    private Texture2D? _hitDigitSheet;
    private int _hitsThisAction;

    /// <summary>
    /// The hit count at the top right, as the longplay shows "2 HITS!" (902 s): the sheet's large digits stretched to
    /// 18 by 40 with the last cell from x 551 at y 8.5, and HITS! in the bold face, a letter every 12 pixels from 576
    /// at y 32, white on a dark rim.
    /// </summary>
    private void BuildHitCounter()
    {
        if (_statusLayer is null || _content is null) return;
        _hitCounter = new Control { Name = "HitCounter", Size = new Vector2(640f, 448f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _hitDigitSheet = _content.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth,
            (Wild3SysArchive.CounterDigitX, Wild3SysArchive.CounterDigitY, Wild3SysArchive.CounterDigitCell * 10, Wild3SysArchive.CounterDigitHeight),
            Wild3SysArchive.CounterWordClut, false);
        var hits = new Label { Text = "HITS!", Position = new Vector2(576f, 31f), Size = new Vector2(64f, 18f), MouseFilter = MouseFilterEnum.Ignore };
        if (_content.CreateBoldFont() is { } bold) hits.AddThemeFontOverride("font", bold);
        hits.AddThemeFontSizeOverride("font_size", 16);
        hits.AddThemeColorOverride("font_color", Colors.White);
        hits.AddThemeColorOverride("font_outline_color", Color.Color8(20, 20, 20));
        hits.AddThemeConstantOverride("outline_size", 3);
        _hitCounter.AddChild(hits);
        _statusLayer.AddChild(_hitCounter);
    }

    /// <summary>Counts one more hit of the action under way; from the second, the count shows.</summary>
    private void CountHit()
    {
        _hitsThisAction++;
        if (_hitCounter is null || _hitsThisAction < 2) return;
        string count = Math.Min(_hitsThisAction, 99).ToString(CultureInfo.InvariantCulture);
        for (int i = 0; i < count.Length; i++)
        {
            if (i >= _hitDigits.Count)
            {
                var cell = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
                _hitCounter.AddChild(cell);
                _hitDigits.Add(cell);
            }
            TextureRect digit = _hitDigits[i];
            digit.Texture = new AtlasTexture { Atlas = _hitDigitSheet, Region = new Rect2((count[i] - '0') * Wild3SysArchive.CounterDigitCell, 0, Wild3SysArchive.CounterDigitCell, Wild3SysArchive.CounterDigitHeight) };
            digit.Position = new Vector2(551f - 18f * (count.Length - 1 - i), 8.5f);
            digit.Size = new Vector2(18f, 40f);
            digit.Visible = true;
        }
        for (int i = count.Length; i < _hitDigits.Count; i++) _hitDigits[i].Visible = false;
        _hitCounter.Visible = true;
    }

    private Panel? _actionBanner;
    private Label? _actionBannerLabel;
    private float _actionBannerTimer;

    /// <summary>Names the action being taken in the banner, for as long as the action plays.</summary>
    internal void ShowActionName(string name)
    {
        if (_actionBanner is null || _actionBannerLabel is null) return;
        bool isNewBanner = !_actionBanner.Visible || _actionBannerLabel.Text != name;
        if (isNewBanner)
        {
            // a new action: its hits are counted afresh
            _hitsThisAction = 0;
            if (_hitCounter is not null) _hitCounter.Visible = false;
            if (!string.IsNullOrWhiteSpace(name))
                PlayBattleBannerSfx(name);
        }
        _actionBannerLabel.Text = name;
        _actionBanner.Visible = true;
        _actionBannerTimer = 1.25f;
    }

    private void LayStatusOverPicture()
    {
        if (_statusLayer is null) return;
        Vector2 vp = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280f, 720f);
        float frameWidth = vp.Y * 4f / 3f;
        _statusLayer.Scale = new Vector2(frameWidth / 640f, vp.Y / 448f);
        var (ox, oy) = _content?.World.EffectiveScreenOffset ?? (0, 0);
        _statusLayer.Position = new Vector2((vp.X - frameWidth) * 0.5f + ox * _statusLayer.Scale.X, oy * _statusLayer.Scale.Y);
    }

    /// <summary>
    /// One column a member, the window's width shared between them; in each the name is centred on the column at
    /// y 373, the green HP and FP from 254 at y 393 and 413 (as the longplay's single column places them), the numbers
    /// in the bold face ending at 384, and FP's gauge from 323 to 384: a blue bar the share of 100 FP over four dark red
    /// force segments.
    /// </summary>
    private readonly List<TextureRect> _statusEmblems = [];

    /// <summary>How long "FORCE LEVEL UP !" stands in the FP row: the longplay shows it from 10:13.75 to 10:15.</summary>
    private const float ForceLevelUpSeconds = 1.3f;

    /// <summary>How fast Results counts EXP and Gella across: a point a frame, the longplay's 4 Gella taking four (10:17).</summary>
    private const float ResultsCountPerSecond = 60f;

    private sealed class StatusForceRow(Control row, ColorRect[] segments, Label message, int level)
    {
        public Control Row { get; } = row;
        public ColorRect[] Segments { get; } = segments;
        public Label Message { get; } = message;
        public int Level { get; set; } = level;
        public float ShowFor { get; set; }
    }

    private readonly List<StatusForceRow> _statusForce = [];
    private IReadOnlyList<Texture2D?> _statusBusts = [];

    /// <summary>
    /// The busts the status window fades behind each member's name and numbers, in the party's order: the longplay
    /// shows Virginia's first bust there (10:07), the one the Results window shows behind her figures (10:17).
    /// </summary>
    public void SetStatusBusts(IReadOnlyList<Texture2D?> busts)
    {
        _statusBusts = busts;
        RefreshStatusWindow();
    }

    /// <summary>True while the acting member's command is being chosen: on the cross, in a menu or picking a target.</summary>
    private bool CommandChoiceShown => Battle is { Outcome: Wild3BattleOutcome.Ongoing } && !IsExecutingRound;

    /// <summary>
    /// The retail battle status window's per-member layout, in the 640 by 448 game screen: the
    /// screen x of each member's HP tag.
    /// </summary>
    /// <remarks>
    /// Read off the retail longplay (Wild Arms 3 part 1): the one member battle at t=1310 s shows
    /// the single HP tag at x 225, and the four member battle at t=8495 s shows the tags at
    /// x -15, 145, 305 and 465 -- a pitch of 160 = 640/4, the first member's tag clipped off the
    /// screen's left edge.  So the tag of member i sits at 225 - width*(n-1)/2 + width*i.
    /// </remarks>
    public static IReadOnlyList<int> RetailStatusHpTagPositions(int memberCount)
    {
        int n = Math.Max(1, memberCount);
        float width = 640f / n;
        float offset = 225f - width * (n - 1) * 0.5f;
        var positions = new List<int>(n);
        for (int i = 0; i < n; i++) positions.Add((int)MathF.Round(width * i + offset));
        return positions;
    }

    /// <summary>
    /// The retail battle status window's per-member window origin, in the 640 by 448 game screen:
    /// each member's window starts thirty pixels left of its column.
    /// </summary>
    public static IReadOnlyList<int> RetailStatusWindowOrigins(int memberCount)
    {
        int n = Math.Max(1, memberCount);
        float width = 640f / n;
        var origins = new List<int>(n);
        for (int i = 0; i < n; i++) origins.Add((int)MathF.Round(width * i - 30f));
        return origins;
    }

    private void RefreshStatusWindow()
    {
        if (_statusLayer is null || _content is null) return;
        IList<Wild3PartyMember> party = _content.World.Party;
        if (_statusColumns.Count != party.Count)
        {
            foreach (Node child in _statusLayer.GetChildren()) if (child.Name.ToString().StartsWith("Column", StringComparison.Ordinal)) child.QueueFree();
            _statusColumns.Clear();
            _statusEmblems.Clear();
            _statusForce.Clear();
            FontFile? nameFont = _content.CreateGodotFont(Wild3FontFace.Compact16);
            FontFile? boldFont = _content.CreateBoldFont();
            float width = 640f / Math.Max(1, party.Count);
            // The retail's HP tag for member i sits at 225 - width*(n-1)/2 + width*i in the 640 by
            // 448 screen: the longplay shows -15, 145, 305 and 465 for a four member party, and
            // 225 for a one member party.  So the tag moves left as the party grows, while the
            // columns themselves run left to right from the first member.
            float tagX = 225f - width * (party.Count - 1) * 0.5f;
            for (int i = 0; i < party.Count; i++)
            {
                // The retail's columns run left to right from the party's first member, one
                // column wide each: the longplay (WA3 part 1, t=8495 s, a four member party)
                // shows the four windows at game x -25, 130, 290 and 450, the first clipped off
                // the screen's left edge.
                var column = new Control { Name = $"Column{i}", Position = new Vector2(width * i, 0f), Size = new Vector2(640f, 448f), MouseFilter = MouseFilterEnum.Ignore };
                Label Text(Font? font, int size, Color colour, Vector2 at, float w, HorizontalAlignment align)
                {
                    var label = new Label { Position = at, Size = new Vector2(w, 18f), HorizontalAlignment = align, MouseFilter = MouseFilterEnum.Ignore };
                    if (font is not null) label.AddThemeFontOverride("font", font);
                    label.AddThemeFontSizeOverride("font_size", size);
                    label.AddThemeColorOverride("font_color", colour);
                    column.AddChild(label);
                    return label;
                }
                // Each member has a window of its own.  The retail lays the columns out from the
                // party member's own HP tag position: the longplay (WA3 part 1, t=8495 s, a four
                // member party) shows the HP tags at game x -15, 145, 305 and 465, a pitch of
                // 160 = 640/4, and the first member's tag clipped off the screen's left edge;
                // the one member battle (t=1310 s) shows the single tag at x 225.  So the tag of
                // member i sits at 545 - pitch/2 + pitch*i in the 640 by 448 screen.
                // The retail's window for member i starts at its column's left edge less thirty
                // pixels (the longplay shows the four windows at game x -25, 130, 290 and 450),
                // and is 152 wide with an eight pixel gap.
                var box = new Panel { Name = "Box", Position = new Vector2(-30f, 357f), Size = new Vector2(width - 8f, 92f), MouseFilter = MouseFilterEnum.Ignore };
                box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = StatusTan, BorderColor = StatusEdge,
                    BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
                });
                if (_resultsStripes is not null)
                    box.AddChild(new TextureRect
                    {
                        Texture = ImageTexture.CreateFromImage(_resultsStripes), StretchMode = TextureRect.StretchModeEnum.Tile,
                        Position = new Vector2(3f, 7f), Size = new Vector2(width - 14f, 82f), MouseFilter = MouseFilterEnum.Ignore,
                    });
                box.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(2f, 2f), Size = new Vector2(width - 12f, 4f), MouseFilter = MouseFilterEnum.Ignore });
                column.AddChild(box);
                // the member's bust, faded into the tan behind the name and numbers and cut by the window's frame
                var emblemClip = new Control { Position = new Vector2(tagX - 20f, 364f), Size = new Vector2(Wild3EventImage.BustWidth, 82f), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
                var emblem = new TextureRect
                {
                    Name = "StatusEmblem",
                    Position = new Vector2(0f, -1f),
                    Size = new Vector2(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    Modulate = new Color(1f, 1f, 1f, 0.4f),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                emblemClip.AddChild(emblem);
                column.AddChild(emblemClip);
                _statusEmblems.Add(emblem);
                // The retail's HP tag sits at a fixed place inside each member's column, so
                // that the tag's screen position advances with the column's pitch: the tag of
                // member i lands at 545 - pitch/2 + pitch*i (the longplay shows -15, 145, 305 and
                // 465 for a four member party, and 225 for a one member party).
                Label name = Text(nameFont, 16, StatusInk, new Vector2(tagX - 34f, 371f), 200f, HorizontalAlignment.Center);
                Text(boldFont, 16, StatusGreen, new Vector2(tagX, 393f), 30f, HorizontalAlignment.Left).Text = "HP";
                Label hp = Text(boldFont, 16, StatusInk, new Vector2(tagX + 30f, 393f), 100f, HorizontalAlignment.Right);
                // the FP row: its label, figure, gauge and force segments, which "FORCE LEVEL UP !" stands in for a while
                var fpRow = new Control { Name = "FpRow", Size = new Vector2(640f, 448f), MouseFilter = MouseFilterEnum.Ignore };
                column.AddChild(fpRow);
                Label RowText(Font? font, Color colour, Vector2 at, float w, HorizontalAlignment align)
                {
                    Label label = Text(font, 16, colour, at, w, align);
                    column.RemoveChild(label);
                    fpRow.AddChild(label);
                    return label;
                }
                RowText(boldFont, StatusGreen, new Vector2(tagX, 413f), 30f, HorizontalAlignment.Left).Text = "FP";
                Label fp = RowText(boldFont, StatusInk, new Vector2(tagX + 16f, 413f), 50f, HorizontalAlignment.Right);
                fpRow.AddChild(new ColorRect { Color = StatusEdge, Position = new Vector2(tagX + 68f, 414f), Size = new Vector2(63f, 18f), MouseFilter = MouseFilterEnum.Ignore });
                fpRow.AddChild(new ColorRect { Color = StatusBarGround, Position = new Vector2(tagX + 69f, 415f), Size = new Vector2(61f, 8f), MouseFilter = MouseFilterEnum.Ignore });
                var fill = new ColorRect { Color = StatusBarFill, Position = new Vector2(tagX + 69f, 415f), Size = new Vector2(0f, 8f), MouseFilter = MouseFilterEnum.Ignore };
                fpRow.AddChild(fill);
                var segments = new ColorRect[4];
                for (int seg = 0; seg < 4; seg++)
                    fpRow.AddChild(segments[seg] = new ColorRect { Color = StatusForce, Position = new Vector2(tagX + 69f + seg * 15.5f, 425f), Size = new Vector2(14f, 6f), MouseFilter = MouseFilterEnum.Ignore });
                Label forceUp = Text(boldFont, 16, StatusGreen, new Vector2(tagX, 413f), 131f, HorizontalAlignment.Center);
                forceUp.Name = "ForceLevelUp";
                forceUp.Text = "FORCE LEVEL UP !";
                forceUp.Visible = false;
                if (_forceLevelUpWordTex is not null)
                {
                    // Render the retail 128x16 SYS[1] bitmap inside the ForceLevelUp Label node so contracts & visual fidelity both match retail.
                    forceUp.SelfModulate = Colors.Transparent;
                    forceUp.Size = new Vector2(131f, 18f);
                    forceUp.AddChild(new TextureRect
                    {
                        Name = "ForceLevelUpSprite",
                        Texture = _forceLevelUpWordTex,
                        Position = new Vector2(1.5f, 1f),
                        Size = new Vector2(Wild3SysArchive.ForceLevelUpWord.Width, Wild3SysArchive.ForceLevelUpWord.Height),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        MouseFilter = MouseFilterEnum.Ignore,
                    });
                }
                else if (boldFont is not null)
                {
                    float wide = boldFont.GetStringSize(forceUp.Text, HorizontalAlignment.Left, -1, 16).X;
                    if (wide > 131f)
                    {
                        forceUp.HorizontalAlignment = HorizontalAlignment.Left;
                        forceUp.Size = new Vector2(wide, 18f);
                        forceUp.Scale = new Vector2(131f / wide, 1f);
                    }
                }
                column.AddChild(new ColorRect
                {
                    Name = "Shade", Color = new Color(0f, 0f, 0f, 0.9f), Visible = false, MouseFilter = MouseFilterEnum.Ignore,
                    Position = new Vector2(322f - width * 0.5f, 357f), Size = new Vector2(width - 4f, 92f),
                });
                _statusForce.Add(new StatusForceRow(fpRow, segments, forceUp, party[i].ForceLevel));
                _statusLayer.AddChild(column);
                _statusColumns.Add((name, hp, fp, fill));
            }
        }
        // while a command is chosen the other members' boxes darken to about a third, the acting member's staying lit
        // (the longplay at 7:05:41, (56, 54, 22) behind against (169, 150, 90) lit); the shade blends in linear light, where 0.9 black leaves about a third of the shown level, and the ammunition tab stands over
        // the acting member's box ("3/" over Jet at 7:05:44)
        bool choosing = CommandChoiceShown;
        float spread = 640f / Math.Max(1, party.Count);
        for (int i = 0; i < party.Count; i++)
        {
            if (_statusLayer.GetNodeOrNull<Control>($"Column{i}") is { } col)
            {
                col.Visible = Battle is null || Battle.IsPartyMemberOnField(i);
                if (col.GetNodeOrNull<ColorRect>("Shade") is { } shade)
                    shade.Visible = choosing && i != _activeMember;
            }
            Wild3PartyMember m = party[i];
            var (name, hp, fp, fill) = _statusColumns[i];
            name.Text = m.Name;
            _statusEmblems[i].Texture = i < _statusBusts.Count ? _statusBusts[i] : null;
            hp.Text = $"{m.Hp,3}/ {m.MaxHp,3}";
            fp.Text = m.Fp.ToString(CultureInfo.InvariantCulture);
            fill.Size = new Vector2(61f * Math.Clamp(m.Fp, 0, 100) / 100f, 8f);
            // a lit segment for each 25 FP; a level gained shows "FORCE LEVEL UP !" in the row a while (10:13.75 to 10:15)
            StatusForceRow force = _statusForce[i];
            for (int seg = 0; seg < force.Segments.Length; seg++) force.Segments[seg].Color = m.ForceLevel > seg ? StatusForceLit : StatusForce;
            if (m.ForceLevel > force.Level) force.ShowFor = ForceLevelUpSeconds;
            force.Level = m.ForceLevel;
            force.Row.Visible = force.ShowFor <= 0f;
            force.Message.Visible = force.ShowFor > 0f;
        }
    }
    private PanelContainer? _logPanel;
    private Label _enemyLabel = null!;
    private TextureRect _enemySprite = null!;
    private SubViewportContainer _arenaViewport3D = null!;
    private SubViewport _arenaSubViewport = null!;
    private Node3D _enemyRoot3D = null!;
    private Node3D _partyRoot3D = null!;
    private Camera3D _arenaCamera3D = null!;
    private IReadOnlyList<Wild3BattleCameraShot> _retailCameraShots = [];
    private int _retailCameraShotIndex;
    private readonly List<Wild3QueuedCommand> _queuedCommands = [];

    /// <summary>Number of party member commands currently staged in the round queue.</summary>
    public int QueuedCommandCount => _queuedCommands.Count;

    /// <summary>When true, <see cref="ConfirmCommand"/> stages each Drifter's command until all living party members are queued, then resolves an RFX-interleaved round.</summary>
    public bool RoundQueueMode { get; set; }
    /// <summary>When true, queuing the final living Drifter's command opens the retail Confirm / Redo prompt (<c>SCUS_972.03 0x002E35DC..0x002E35E0</c>) before executing the round.</summary>
    public bool RequireRoundConfirm { get; set; }
    /// <summary>Commands currently staged in <see cref="RoundQueueMode"/>.</summary>
    public IReadOnlyList<Wild3QueuedCommand> QueuedCommands => _queuedCommands;
    private ProceduralSkyMaterial? _arenaSkyMat;
    private StandardMaterial3D? _arenaFloorMat;
    private StandardMaterial3D? _arenaRingMat;
    private StandardMaterial3D? _arenaMesaMat;
    private StandardMaterial3D? _arenaOrbMat;
    private StandardMaterial3D? _arenaOrbHaloMat;
    private readonly List<MeshInstance3D> _enemyMeshes3D = [];
    private Node3D? _enemyShadowsRoot3D;
    private readonly List<MeshInstance3D?> _enemyShadows3D = [];
    private readonly List<int> _enemyMonsterIds = [];
    /// <summary>Count of active retail <c>BTL/BTLMON.BIN +0xF0 ShadowRadius</c> enemy ground shadow quads in the arena.</summary>
    public int ActiveEnemyShadowCount
    {
        get
        {
            int count = 0;
            foreach (MeshInstance3D? sh in _enemyShadows3D)
                if (sh is not null && GodotObject.IsInstanceValid(sh) && sh.Visible) count++;
            return count;
        }
    }
    private readonly List<ArrayMesh[]> _enemyAnimFrames = [];
    private readonly List<Wild3MonsterAnimClip> _enemyAnimClip = [];
    private readonly List<int> _enemyAnimIdOverride = [];
    private readonly List<float> _enemyAnimTimer = [];
    private readonly List<Label3D> _enemyLabels3D = [];
    private readonly List<Sprite3D> _enemyStatusHalos3D = [];
    private readonly List<float> _enemyHaloHeights = [];
    private readonly List<Node3D> _partyDrifters3D = [];
    private readonly Wild3DrifterBattleClip[] _drifterClip = [Wild3DrifterBattleClip.Idle, Wild3DrifterBattleClip.Idle, Wild3DrifterBattleClip.Idle, Wild3DrifterBattleClip.Idle];
    private readonly float[] _drifterClipTimer = new float[4];
    private readonly float[] _drifterClipDuration = [0.72f, 0.72f, 0.72f, 0.72f];
    private readonly Wild3DrifterBattleClip?[] _drifterQueuedClip = new Wild3DrifterBattleClip?[4];
    private readonly bool[] _drifterWasKo = new bool[4];
    private readonly float[] _drifterKoTimer = new float[4];
    private Node3D? _transportMount3D;
    private float _idleAnimCycleSeconds = 2.0f;

    /// <summary>Name of the active 3D transport platform mounted in the battle arena (<c>None</c>, <c>BattleHorse3D</c>, <c>BattleSandcraft3D</c>, or <c>BattleLombardia3D</c>).</summary>
    public string ActiveBattleMountName { get; private set; } = "None";
    private Sprite3D _targetReticle3D = null!;
    private float _targetReticleBaseY = 12.8f;
    private Label _damagePopupLabel = null!;
    private HBoxContainer? _damageDigits;
    private TextureRect? _damageWordSprite;
    private Label? _damageSubTagLabel;
    private Texture2D? _damageDigitSheet;
    private Texture2D? _damageHealDigitSheet;
    private Texture2D? _damageCritDigitSheet;
    private Texture2D? _missWordTex;
    private Texture2D? _noEffectWordTex;
    private Texture2D? _blownAwayWordTex;
    private Texture2D? _forceLevelUpWordTex;
    private Texture2D? _conditionGreenWordTex;
    private Texture2D? _continueBannerTex;
    private Texture2D? _continueYesTex;
    private Texture2D? _continueNoTex;
    private Texture2D? _bevelCursorTex;
    private TextureRect? _outcomeContinueSprite;
    private HBoxContainer? _outcomeContinueChoices;
    private TextureRect? _continueYesSprite;
    private TextureRect? _continueNoSprite;
    private TextureRect? _continueYesCursor;
    private TextureRect? _continueNoCursor;
    private Wild3BattleOutcome _lastRefreshedOutcome = Wild3BattleOutcome.Ongoing;

    /// <summary>
    /// True when all retail <c>SYS/SYS.BIN</c> block 1 battle callout bitmaps (<c>MISS!</c>, <c>NO EFFECT!</c>,
    /// <c>BLOWN AWAY!</c>, <c>FORCE LEVEL UP!</c>, <c>CONDITION GREEN!</c>) and block 2 <c>CONTINUE? / Yes / No</c>
    /// sprites + beveled cursor are loaded.
    /// </summary>
    public bool HasRetailSysCalloutSprites =>
        _missWordTex is not null && _noEffectWordTex is not null && _blownAwayWordTex is not null
        && _forceLevelUpWordTex is not null && _conditionGreenWordTex is not null && _continueBannerTex is not null;

    /// <summary>True when the retail <c>SYS[2]</c> Defeat <c>Yes</c>/<c>No</c> choice sprites and beveled cursor are loaded.</summary>
    public bool HasRetailContinueChoices =>
        _continueYesTex is not null && _continueNoTex is not null && _bevelCursorTex is not null && _damageCritDigitSheet is not null;

    /// <summary>Selected choice on the retail Defeat <c>CONTINUE?</c> prompt (<c>true</c> = <c>Yes</c>/Gimel Coin retry, <c>false</c> = <c>No</c>/Title).</summary>
    public bool ContinueSelectedYes { get; private set; } = true;

    /// <summary>True when the active floating damage popup is rendered with retail <c>SYS[1]</c> bitmap digits.</summary>
    public bool DamageDigitsVisible => _damageDigits is { Visible: true };

    /// <summary>True when the last bitmap damage popup used the golden critical/weakness palette.</summary>
    public bool DamageDigitIsCritical { get; private set; }

    /// <summary>True when the last bitmap damage popup used the emerald heal palette.</summary>
    public bool DamageDigitIsHeal { get; private set; }

    /// <summary>Selects <c>Yes</c> or <c>No</c> on the retail Defeat <c>CONTINUE?</c> prompt.</summary>
    public void SelectContinueChoice(bool retryYes)
    {
        ContinueSelectedYes = retryYes;
        UpdateContinueChoiceVisuals();
    }

    private void UpdateContinueChoiceVisuals()
    {
        int coins = _content?.World.GetItemCount(Wild3ItemIds.GimelCoin) ?? 0;
        if (_continueYesCursor is not null) _continueYesCursor.Visible = ContinueSelectedYes;
        if (_continueNoCursor is not null) _continueNoCursor.Visible = !ContinueSelectedYes;
        if (_continueYesSprite is not null)
            _continueYesSprite.Modulate = coins <= 0
                ? new Color(0.55f, 0.50f, 0.45f, 0.65f)
                : (ContinueSelectedYes ? Colors.White : new Color(0.75f, 0.72f, 0.65f, 0.85f));
        if (_continueNoSprite is not null)
            _continueNoSprite.Modulate = !ContinueSelectedYes ? Colors.White : new Color(0.75f, 0.72f, 0.65f, 0.85f);
    }

    /// <summary>
    /// Writes a hit's number in the retail <c>SYS[1]</c> damage/critical/heal digits or renders the retail <c>SYS[1]</c>
    /// bitmap callout (<c>MISS!</c>, <c>NO EFFECT!</c>, <c>BLOWN AWAY!</c>) over the target.
    /// </summary>
    private void SetDamageDigits(string text)
    {
        if (_damageDigits is null) return;
        string trimmed = text.Trim();
        string upper = trimmed.ToUpperInvariant();
        Texture2D? wordTex = upper switch
        {
            "MISS!" or "MISS" => _missWordTex,
            "NO EFFECT!" or "NO EFFECT" or "IMMUNE!" or "IMMUNE" or "CAN'T ESCAPE!" or "STEAL FAILED" => _noEffectWordTex,
            "BLOWN AWAY!" or "AWAY!" or "FLED!" or "ESCAPED!" => _blownAwayWordTex,
            "CONDITION GREEN!" or "CONDITION GREEN" or "CURED!" or "MYSTIC CURE ALL!" => _conditionGreenWordTex,
            _ => null,
        };
        if (_damageWordSprite is not null)
        {
            _damageWordSprite.Texture = wordTex;
            _damageWordSprite.Visible = wordTex is not null;
        }
        // Extract the numeric damage/heal payload even when wrapped with retail callouts like "CRIT 42!", "-45 WEAK!", or "+120 HP".
        string number = "";
        int numStart = -1, numEnd = -1;
        bool skipNumeric = upper.Contains(" FP") || upper.Contains("2X ") || upper.Contains("EXP") || upper.Contains("GELLA");
        if (wordTex is null && !skipNumeric)
        {
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (!char.IsAsciiDigit(trimmed[i])) continue;
                int j = i;
                while (j < trimmed.Length && char.IsAsciiDigit(trimmed[j])) j++;
                string cand = trimmed[i..j];
                if (cand.Length is > 0 and <= 6)
                {
                    number = cand;
                    numStart = i;
                    numEnd = j;
                    break;
                }
            }
        }
        bool isHeal = number.Length > 0 && (trimmed.Contains('+') || upper.Contains("REVIVE") || upper.Contains("AMBROSIA")
            || (upper.Contains("HP") && !trimmed.StartsWith('-')));
        bool isCrit = number.Length > 0 && !isHeal && (upper.Contains("CRIT") || upper.Contains("WEAK")
            || upper.Contains("FINEST") || upper.Contains("GUNBLAZE"));
        Texture2D? activeDigitSheet = isHeal && _damageHealDigitSheet is not null
            ? _damageHealDigitSheet
            : (isCrit && _damageCritDigitSheet is not null ? _damageCritDigitSheet : _damageDigitSheet);
        bool digits = wordTex is null && activeDigitSheet is not null && number.Length is > 0 and <= 6;
        DamageDigitIsHeal = digits && isHeal;
        DamageDigitIsCritical = digits && isCrit;
        _damageDigits.Visible = digits;
        _damagePopupLabel.SelfModulate = (digits || wordTex is not null) ? Colors.Transparent : Colors.White;
        if (_damageSubTagLabel is not null)
        {
            if (digits)
            {
                string before = numStart > 0 ? trimmed[..numStart].Trim('-', '+', ' ') : "";
                string after = numEnd >= 0 && numEnd < trimmed.Length ? trimmed[numEnd..].Trim() : "";
                string tag = (before + " " + after).Trim();
                string tagUpper = tag.ToUpperInvariant();
                if (tagUpper is "" or "!" or "HP" or "HP!")
                    _damageSubTagLabel.Visible = false;
                else
                {
                    _damageSubTagLabel.Text = tag;
                    _damageSubTagLabel.Modulate = isHeal
                        ? new Color(0.45f, 1f, 0.58f)
                        : (isCrit ? new Color(1f, 0.90f, 0.30f) : new Color(1f, 0.94f, 0.80f));
                    _damageSubTagLabel.Visible = true;
                }
            }
            else
            {
                _damageSubTagLabel.Visible = false;
            }
        }
        if (!digits) return;
        while (_damageDigits.GetChildCount() < number.Length)
            _damageDigits.AddChild(new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, CustomMinimumSize = new Vector2(36f, 50f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
        for (int i = 0; i < _damageDigits.GetChildCount(); i++)
        {
            var cell = (TextureRect)_damageDigits.GetChild(i);
            cell.Visible = i < number.Length;
            if (i < number.Length)
                cell.Texture = new AtlasTexture { Atlas = activeDigitSheet, Region = new Rect2((number[i] - '0') * Wild3SysArchive.DamageDigitCell, 0, Wild3SysArchive.DamageDigitCell, Wild3SysArchive.DamageDigitCell) };
        }
    }
    private PanelContainer? _skillBannerPanel;
    private Label? _skillBannerLabel;
    private PanelContainer _outcomeBanner = null!;
    private Label? _outcomeHeading;
    private ColorRect? _outcomeDivider;
    private Label _outcomeBannerLabel = null!;
    private Label? _outcomeFooterLabel;
    private float _damagePopupTimer;
    private float _reticleBobTime;

    /// <summary>How far the executable's battle camera has turned about the battle's middle.</summary>
    private float _battleCameraTurn;

    /// <summary>Focused actor key tracked by retail <c>0x001E6A80</c> (<c>-0x7094($gp)</c>) to reset <see cref="_focusCameraOrbit"/> on target/chooser change.</summary>
    private int _focusCamActorKey = -1;

    /// <summary>Per-focus slow orbit angle (<c>-0x70A0($gp)</c>, +0.005 rad/frame wrapped to [-pi, pi]) in <c>SCUS_972.03 0x001E6A80</c>.</summary>
    private float _focusCameraOrbit;

    /// <summary>The executable's battle camera this battle uses, as its formation names it; entry 0 by default.</summary>
    public int BattleCamera { get; private set; }
    /// <summary>Active retail <c>SCUS_972.03 0x001E736C</c> camera focus mode (<c>DefaultOrbit</c>, <c>CommandChooser</c>, <c>EnemyTarget</c>, <c>AllyTarget</c>, or <c>Action</c>).</summary>
    public string BattleCameraFocusMode { get; private set; } = "DefaultOrbit";
    /// <summary>Active retail <c>0x001E6EE4..0x001E6F28</c> lateral shoulder shift in PS2 units (50 for Virginia, 60 for Jet/Clive/Gallows, 0 for target select).</summary>
    public float BattleCameraShoulderShiftPs2 { get; private set; }
    private bool _chronosFrozenCamera;
    private Vector3 _chronosFrozenEye;
    private Vector3 _chronosFrozenLook;
    /// <summary>Current retail <c>0x001E7284</c> default formation camera orbit angle in radians.</summary>
    public float BattleCameraDefaultTurn => _battleCameraTurn;
    /// <summary>Current retail <c>0x001E6A80</c> focus orbit offset in radians (<c>-0x70A0($gp)</c>).</summary>
    public float BattleCameraOrbitAngle => _focusCameraOrbit;
    /// <summary>Current 3D battle camera eye position in Godot units.</summary>
    public Vector3 BattleCameraEye => _camCurEye;
    /// <summary>Current 3D battle camera look-at target in Godot units.</summary>
    public Vector3 BattleCameraLook => _camCurLook;
    /// <summary>Whether the active formation skips the standard shatter transition (<c>SCUS_972.03 0x00165600</c>).</summary>
    public bool SkipsBattleTransition { get; private set; }
    private Sprite3D _impactBurst3D = null!;
    private float _impactBurstTimer;
    private Wild3SpriteAnimBank? _impactFireballBank;
    private Wild3SpriteAnimBank? _statusIconBank;
    private Wild3SpriteAnimBank? _guardMuzzleBank;
    private bool _impactUsesFireballSheet;
    private bool _muzzleUsesGuardSheet;

    /// <summary>True when the retail colored overhead 3D Battle Status Icons sheet (<c>BTL/BTLANM.BIN</c> Slot <c>9</c> + Bank <c>[199]</c>) is loaded.</summary>
    public bool HasRetailStatusIconSheet => _statusIconBank is { Sequences.Count: >= 7 } && _content?.LoadBattleStatusIconSheet() is not null;

    /// <summary>True when the retail 4bpp Guard Shield / Muzzle Flash / Tracer sheet (<c>BTL/BTLANM.BIN</c> Slot <c>6</c> + Bank <c>[198]</c>) is loaded.</summary>
    public bool HasRetailGuardMuzzleSheet => _guardMuzzleBank is { Sequences.Count: >= 6 } && _content?.LoadBattleGuardMuzzleSheet() is not null;

    private Sprite3D? _guardShield3D;
    private float _guardShieldTimer;
    private Sprite3D? _gunsmoke3D;
    private float _gunsmokeTimer;
    private Wild3SpriteAnimBank? _gunsmokeBank;
    private Sprite3D? _firePillar3D;
    private float _firePillarTimer;
    private Wild3SpriteAnimBank? _firePillarBank;

    /// <summary>True when both the 16-frame Gunsmoke (<c>Slot 15/Bank [200]</c>) and 8-frame Blazing Fire Pillar (<c>Slot 27/Bank [201]</c>) VFX banks are loaded.</summary>
    public bool HasRetailGunsmokeAndFirePillarVfx =>
        _gunsmokeBank is { Quads.Count: >= 16 } && _firePillarBank is { Quads.Count: >= 8 }
        && _content?.LoadBattleGunsmokeSheet() is not null && _content?.LoadBattleFirePillarSheet() is not null;

    private Sprite3D? _glowLight3D;
    private float _glowLightTimer;
    private Sprite3D? _skyIce3D;
    private float _skyIceTimer;

    /// <summary>True when both 256×256 8bpp <c>BTL/BTLANM.BIN</c> Slice 0 sheets (<c>Slot 3</c> Glow/Light and <c>Slot 12</c> Sky/Ice) are wired into 3D battle VFX.</summary>
    public bool HasRetailGlowAndIceVfx =>
        _glowLight3D is not null && _skyIce3D is not null
        && _content?.LoadBattleGlowLightSheet() is not null && _content?.LoadBattleSkyIceSheet() is not null;

    /// <summary>True if any party member's status column is currently flashing the <c>FORCE LEVEL UP !</c> banner.</summary>
    public bool AnyForceLevelUpBannerVisible
    {
        get
        {
            for (int i = 0; i < _statusForce.Count; i++)
                if (_statusForce[i].ShowFor > 0f) return true;
            return false;
        }
    }
    private MeshInstance3D? _victoryChestMesh3D;
    private ArrayMesh[] _victoryChestFrames = [];

    /// <summary>True when the retail <c>BTL/BTLANM.BIN</c> Slice 0 16-frame fireball sprite bank (<c>[202..204]</c>) is loaded.</summary>
    public bool HasRetailFireballSpriteBank => _impactFireballBank is { Quads.Count: >= 16 };

    /// <summary>Frame count of the loaded retail 15-bone 3D Battle Treasure Chest (<c>BTL/BTLANM.BIN [186..190]</c>).</summary>
    public int RetailBattleChestFrameCount => _victoryChestFrames.Length;

    private sealed class BattleDrifterFacialBlit
    {
        public int DrifterIndex;
        public required MeshInstance3D Mesh;
        public required Wild3DynamicTextureSlot Timeline;
        public required Image?[] Tiles;
        public required Image WorkImage;
        public required ImageTexture LiveTexture;
        public required StandardMaterial3D LiveMaterial;
        public int Sequence;
        public int FrameCounter;
        public int LastTile = -1;
        public int AppliedSurface = -1;
    }

    private readonly BattleDrifterFacialBlit?[] _battleFacialBlits = new BattleDrifterFacialBlit?[4];
    private float _battleFacialTickAccum;

    /// <summary>Number of active live 60Hz <c>SCUS_972.03 0x00349640</c> Drifter facial blitters in battle.</summary>
    public int ActiveBattleFacialBlitCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _battleFacialBlits.Length; i++)
                if (_battleFacialBlits[i] is not null) n++;
            return n;
        }
    }
    private Node3D? _summonPillar3D;
    private MeshInstance3D? _guardianMesh3D;
    private Sprite3D? _summonEffectSprite3D;
    private ArrayMesh[] _activeGuardianFrames = [];
    private MeshInstance3D? _actionVfxMesh3D;
    private ArrayMesh[] _activeActionVfxFrames = [];
    private float _actionVfxTimer;
    private AudioStreamWav? _pendingOverlaySfxClip;
    private float _pendingOverlaySfxDelay;
    private Sprite3D? _muzzleFlash3D;
    private float _muzzleFlashTimer;
    private Sprite3D? _partySpellAura3D;
    private float _partyAuraTimer;
    private float _summonTimer;
    private WorldEnvironment? _arenaWorldEnv;
    private Color _baseArenaAmbient = new(0.65f, 0.65f, 0.65f);
    private Color _baseArenaBgColor = Colors.Black;
    private float _dramaticOverlayTimer;
    public bool LastActionUsedDramaticOverlay { get; private set; }
    public bool DramaticOverlayActive => _dramaticOverlayTimer > 0f;
    public bool SummonFxActive => _summonTimer > 0f;
    public bool ActionVfx3DActive => _actionVfxTimer > 0f && _activeActionVfxFrames.Length > 0;
    public int LastBattleEffectOdtIndex { get; private set; } = -1;
    public int LastGuardianSummonOdtIndex { get; private set; } = -1;
    public int ActiveMemberIndex => _activeMember;
    private float _actionCamTimer;
    private float _actionCamFov = 38f;
    private Vector3 _actionCamEye = new(0f, 18f, 44f);
    private Vector3 _actionCamLook = new(0f, 3.5f, -4f);
    private Vector3 _camCurEye = new(0f, 15.5f, 36f);
    private Vector3 _camCurLook = new(0f, 3.2f, -1f);

    // Retail WA3 Cross-Fire Sequence: continuous arena movement + sequential RFX execution + 4-way Cross Command UI.
    private enum BattleUiMode { CrossWheel, ForceSubMenu, ArcanaSubMenu, ItemSubMenu, MediumSubMenu, FormationSubMenu, AutoBattleSubMenu, SandcraftShellSubMenu, StatusSubMenu, MysticItemSubMenu, ExtensionArcanaSubMenu, ElementSelectSubMenu, RoundConfirmSubMenu, TargetSelect, AllyTargetSelect, GatlingTargetSelect }
    private int _statusSubTab;
    private int _selectedAlly;
    private int _mediumEditSlot;
    /// <summary>Currently edited Guardian Medium slot (0..2) in <c>MediumSubMenu</c>.</summary>
    public int ActiveMediumEditSlot => _mediumEditSlot;
    private BattleUiMode _targetReturnMode = BattleUiMode.CrossWheel;
    private BattleUiMode _elementReturnMode = BattleUiMode.ArcanaSubMenu;
    private Wild3BattleCommandKind _elementPendingKind = Wild3BattleCommandKind.MediumArcana;
    private int _elementPendingSpellIndex;
    private bool _elementPendingNeedsEnemy;
    private bool _elementPendingNeedsAlly;
    private Wild3Element _pendingElement = Wild3Element.None;
    /// <summary>Currently highlighted party member index in <c>AllyTargetSelect</c>.</summary>
    public int SelectedAllyIndex => _selectedAlly;
    private bool _allyTargetSideEnemies;
    /// <summary>True when <c>AllyTargetSelect</c> has been toggled (<c>L1</c>/<c>R1</c>) to target enemies (for <c>F#64 Olivier</c> feeding or Undead heal-damage reversal).</summary>
    public bool AllyTargetSideEnemies => _allyTargetSideEnemies;
    private bool CanCrossTargetEnemyInAllySelect()
    {
        if (_pendingKind == Wild3BattleCommandKind.HealArcana) return true;
        if (_pendingKind == Wild3BattleCommandKind.MediumArcana)
        {
            IReadOnlyList<Wild3ArcanaSpell> spells = GetActiveMemberArcana();
            if (_pendingParam >= 0 && _pendingParam < spells.Count)
                return spells[_pendingParam].Kind is Wild3ArcanaKind.Heal or Wild3ArcanaKind.Revive;
        }
        if (_pendingKind == Wild3BattleCommandKind.EnemyPower && Battle?.GetActionRecord(_pendingParam) is { IsHeal: true, TargetsSingleAlly: true })
            return true;
        if (_pendingKind == Wild3BattleCommandKind.Item)
            return _pendingParam is Wild3ItemIds.HealBerry or Wild3ItemIds.MegaBerry or Wild3ItemIds.PotionBerry
                or Wild3ItemIds.ReviveFruit or Wild3ItemIds.Ambrosia;
        return false;
    }
    private bool _acceleratorPending;
    private readonly List<int> _gatlingShotTargets = [];
    private int _gatlingMaxShots;
    private bool IsListSubMenuMode() => _uiMode is BattleUiMode.ForceSubMenu or BattleUiMode.ArcanaSubMenu or BattleUiMode.ItemSubMenu or BattleUiMode.MediumSubMenu or BattleUiMode.FormationSubMenu or BattleUiMode.AutoBattleSubMenu or BattleUiMode.SandcraftShellSubMenu or BattleUiMode.StatusSubMenu or BattleUiMode.MysticItemSubMenu or BattleUiMode.ExtensionArcanaSubMenu or BattleUiMode.ElementSelectSubMenu or BattleUiMode.RoundConfirmSubMenu;
    private readonly record struct BattleExecStep(bool IsParty, int ActorIndex, Wild3BattleCommandKind Kind, int TargetIndex, int Param, int Reflex, int AllyTargetIndex = -1, Wild3Element ElementOverride = Wild3Element.None, bool Accelerated = false, IReadOnlyList<int>? GatlingTargets = null);
    private readonly record struct SubMenuEntry(string Label, Wild3BattleCommandKind Kind, int Param, bool NeedsEnemyTarget, string Hint, bool NeedsAllyTarget = false);

    private BattleUiMode _uiMode = BattleUiMode.CrossWheel;
    private int _crossDir; // 0=Up(Shoot/Reload), 1=Right(Force/Arcana), 2=Down(Guard), 3=Left(Item)
    private readonly List<SubMenuEntry> _subMenuItems = [];
    private int _subMenuIndex;
    private int _subMenuScrollOffset;

    /// <summary>Selected entry index inside the active Battle sub-menu (Items, Arcana, Force, Medium, Formation).</summary>
    public int SubMenuIndex => _subMenuIndex;
    /// <summary>First visible entry index in the scrolling Battle sub-menu window.</summary>
    public int SubMenuScrollOffset => _subMenuScrollOffset;
    /// <summary>Total entries currently offered by the active Battle sub-menu.</summary>
    public int SubMenuItemCount => _subMenuItems.Count;
    /// <summary>Retail Copied Enemy Power bottom sentinel (<c>SCUS_972.03 0x001E8850</c> / <c>0x001E9190</c>): clears copied powers and restores Arcana without spending the turn.</summary>
    internal const int DeleteEnemyPowerSentinel = 9999;
    internal string SubMenuLabelAt(int index) => index >= 0 && index < _subMenuItems.Count ? _subMenuItems[index].Label : "";
    private Wild3BattleCommandKind _pendingKind = Wild3BattleCommandKind.Attack;
    private int _pendingParam;

    private readonly Queue<BattleExecStep> _execQueue = new();
    private readonly List<BattleExecStep> _inertiaResumeSteps = [];
    private int _inertiaCancelMember = -1;
    private int _inertiaCancelReflex;
    /// <summary>True while retail mid-round Inertia Cancel (<c>#30 Power Cancel</c>) is awaiting a replacement command.</summary>
    public bool InertiaCancelActive => _inertiaCancelMember >= 0;
    private BattleExecStep? _execCurrent;
    private float _execElapsed;
    private bool _execImpactApplied;
    private bool _chronosStartedThisRound;
    private readonly Dictionary<int, int> _roundStartGuardFpGained = [];
    private bool _battleResetThisRound;
    private float _execDuration = 1.15f;
    public bool IsExecutingRound => _execCurrent.HasValue || _execQueue.Count > 0;

    private readonly Vector3[] _cfPartyPos = new Vector3[4];
    private readonly Vector3[] _cfPartyGoal = new Vector3[4];
    private readonly float[] _cfPartyWait = new float[4];
    private readonly float[] _cfPartyYaw = new float[4];
    private readonly List<Vector3> _cfEnemyPos = [];
    private readonly List<Vector3> _cfEnemyGoal = [];
    private readonly List<float> _cfEnemyWait = [];
    private readonly List<float> _cfEnemyYaw = [];
    private readonly List<float> _cfEnemyFloorOffset = [];
    private readonly List<Vector3> _cfEnemyCenterOffset = [];
    private readonly Random _cfRng = new();
    private Sprite3D? _bulletTracer3D;
    private float _bulletTracerTimer;
    private Vector3 _bulletTracerFrom;
    private Vector3 _bulletTracerTo;
    private Label? _cmdHeaderLabel;
    private Label _partyLabel = null!;
    private Label _logLabel = null!;
    private Label _activeHeaderLabel = null!;
    private Label _fpBarTag = null!;
    private PanelContainer _activePortraitFrame = null!;
    private TextureRect _activePortraitRect = null!;
    private SubViewport? _activePortraitViewport;
    private Node3D? _activePortraitHolder;
    private int _lastPortraitMember = -1;
    private ProgressBar _hpBar = null!;
    private ProgressBar _fpBar = null!;
    private ProgressBar _enemyHpBar = null!;
    private static readonly string[] CommandNames = ["Shoot", "Gatling", "Arcana", "Summon", "Mystic", "Steal", "Reload", "Guard", "Escape", "Item"];
    private static readonly string[] CommandHints =
    [
        "1 ARM - Precision ARM shot",
        "25+ FP - Multi-round ARM barrage",
        "25 FP - Cast Guardian Arcana",
        "All FP - Summon Guardian Medium",
        "25 FP - Party-wide Mystic item",
        "0 FP - Pilfer item from foe",
        "0 FP - Refill ARM chamber",
        "0 FP - Defend & boost FP",
        "0 FP - Retreat from battle",
        "0 FP - Use single-target item",
    ];
    private Label[] _commandLabels = Array.Empty<Label>();
    private TextureRect[] _commandIconRects = Array.Empty<TextureRect>();
    private Label? _commandHintLabel;
    private PanelContainer? _crossWheelPanel;
    private PanelContainer? _cmdPanel;
    private Label? _crossUp;
    private Label? _crossRight;
    private Label? _crossDown;
    private Label? _crossLeft;
    public bool CrossCommandWheelVisible => _commandCross?.Visible ?? false;
    public bool HasVisibleEnemyStatusHalo(int enemyIndex) =>
        enemyIndex >= 0 && enemyIndex < _enemyStatusHalos3D.Count && _enemyStatusHalos3D[enemyIndex].Visible;
    private int _selectedCommand;
    private int _selectedArcanaIndex;
    private int _selectedForceArtIndex;
    private static readonly string[] ForceArtNames = ["Pierce Shot (15 FP)", "Scatter Shot (20 FP)", "Transfer FP (25 FP)", "Hyper (50 FP)", "Replay (50 FP)", "Valiant (50 FP)", "Double Command (75 FP)"];
    private int _selectedEnemy;
    private int _activeMember;
    private AudioDirector? _audio;
    private int _currentBgmTrack = -1;
    private int _lastPlayedBgmTrack = -1;

    /// <summary>Active battle combat BGM track ID (restored on Gimel Coin retry), or -1 if preserving stage BGM (<c>V[111] == 255</c>).</summary>
    public int CurrentBgmTrack => _currentBgmTrack;

    /// <summary>Most recent BGM track ID played by this battle scene (battle, phase shift, victory, or defeat), or -1 if unchanged.</summary>
    public int LastPlayedBgmTrack => _lastPlayedBgmTrack;

    /// <summary>Most recent monster ID whose per-monster <c>BTL/BTLMON.BIN</c> <c>SShd</c> SFX clip played, or -1 if none.</summary>
    public int LastMonsterSfxId { get; private set; } = -1;

    /// <summary>Most recent action ID whose per-action <c>BTL/BTLODT.BIN</c> + <c>BTL/BTLSE.BIN</c> <c>SShd</c> SFX clip played, or -1 if none.</summary>
    public int LastActionSfxId { get; private set; } = -1;
    private Node3D? _retailArenaNode;
    private CommandExecutor<Wild3Battle, Wild3BattleRoundAction>? _combatExecutor;
    private IReadOnlyList<string> _lastExecutedRoundLog = [];

    /// <summary>Authoritative <c>wol-engine</c> combat command executor owning battle round execution.</summary>
    public CommandExecutor<Wild3Battle, Wild3BattleRoundAction> CombatExecutor => _combatExecutor ??= new(this);

    /// <summary>True when the battle arena is backed by decoded retail 3D geometry (<c>BTL/BTLDMED.BIN</c>, <c>STG/STGOUT.BIN</c>, or <c>STG/STGMAP.BIN</c>).</summary>
    public bool HasRetailArenaGeometry { get; private set; }

    /// <summary>The <c>STG/STGMAP.BIN</c> slice index currently backing a stage/overworld battle arena, or -1 if none.</summary>
    public int RetailArenaSlice { get; private set; } = -1;

    public event Action<Wild3BattleOutcome>? BattleFinished;
    private string _ownedBattleBgmKey = "";
    private bool _handedOffToStage;
    public Wild3Battle? Battle { get; private set; }
    public int SelectedCommand => _selectedCommand;
    /// <summary>Index of the currently selected Guardian Medium Arcana spell for the active Drifter.</summary>
    public int SelectedArcanaIndex => _selectedArcanaIndex;

    /// <summary>Returns the Arcana spell list unlocked by <paramref name="memberIndex"/>'s equipped Guardian Mediums.</summary>
    public IReadOnlyList<Wild3ArcanaSpell> GetMemberArcana(int memberIndex)
    {
        if (_content is null || memberIndex < 0 || memberIndex >= _content.World.Party.Count) return [];
        return Wild3Catalog.ResolveMemberArcana(_content.World.Party[memberIndex], _content.World);
    }

    /// <summary>Returns the Arcana spell list unlocked by the active Drifter's equipped Guardian Mediums.</summary>
    public IReadOnlyList<Wild3ArcanaSpell> GetActiveMemberArcana() => GetMemberArcana(_activeMember);

    /// <summary>Cycles the active Drifter's selected Guardian Medium Arcana spell by <paramref name="delta"/>.</summary>
    public Wild3ArcanaSpell? CycleSelectedArcana(int delta = 1)
    {
        IReadOnlyList<Wild3ArcanaSpell> spells = GetActiveMemberArcana();
        if (spells.Count == 0) return null;
        _selectedArcanaIndex = ((_selectedArcanaIndex + delta) % spells.Count + spells.Count) % spells.Count;
        Wild3ArcanaSpell spell = spells[_selectedArcanaIndex];
        if (_logLabel is not null)
            _logLabel.Text = $"Arcana [{_selectedArcanaIndex + 1}/{spells.Count}]: {spell.Name} ({spell.FpCost} FP, {spell.Element})";
        RefreshView();
        return spell;
    }
    public int SelectedEnemy => _selectedEnemy;

    public override void _Ready()
    {
        _content = GetNode<RetailContent>("/root/RetailContent");
        _audio = GetNodeOrNull<AudioDirector>("/root/AudioDirector");
        SetAnchorsPreset(LayoutPreset.TopLeft);
        Vector2 vpSize = GetViewport().GetVisibleRect().Size;
        if (vpSize.X < 320f || vpSize.Y < 240f) vpSize = new Vector2(1280, 720);
        Size = vpSize;
        GetViewport().SizeChanged += () =>
        {
            Vector2 sNow = GetViewport().GetVisibleRect().Size;
            if (sNow.X >= 320f && sNow.Y >= 240f) Size = sNow;
        };

        // 1. Full-screen 3D Filgaia desert battle arena with 3-point cel-friendly lighting.
        _arenaViewport3D = new SubViewportContainer
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Stretch = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _arenaSubViewport = new SubViewport
        {
            Size = new Vector2I((int)vpSize.X, (int)vpSize.Y),
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var skyMat = _arenaSkyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.18f, 0.36f, 0.68f),
            SkyHorizonColor = new Color(0.95f, 0.66f, 0.38f),
            GroundHorizonColor = new Color(0.82f, 0.56f, 0.32f),
            GroundBottomColor = new Color(0.46f, 0.30f, 0.18f),
        };
        _arenaWorldEnv = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = skyMat },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 1.05f,
                FogEnabled = true,
                FogMode = Godot.Environment.FogModeEnum.Exponential,
                FogLightColor = new Color(0.72f, 0.44f, 0.26f),
                FogDensity = 0.0055f,
                FogSkyAffect = 0.35f,
            },
        };
        _baseArenaAmbient = new Color(0.85f, 0.80f, 0.72f);
        _baseArenaBgColor = new Color(0.72f, 0.44f, 0.26f);
        _arenaSubViewport.AddChild(_arenaWorldEnv);
        var floorMat = _arenaFloorMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.84f, 0.60f, 0.36f),
            Roughness = 0.94f,
            Uv1Scale = new Vector3(12f, 12f, 1f),
        };
        if (_content.LoadBattleObjectTexture(2) is { } groundTex)
            floorMat.AlbedoTexture = groundTex;
        var floor = new MeshInstance3D
        {
            Name = "ArenaFloor",
            Mesh = new CylinderMesh { TopRadius = 160f, BottomRadius = 160f, Height = 2f },
            Position = new Vector3(0f, -1f, 0f),
            MaterialOverride = floorMat,
        };
        _arenaSubViewport.AddChild(floor);
        _arenaRingMat = new StandardMaterial3D { AlbedoColor = new Color(0.66f, 0.30f, 0.12f), Roughness = 0.95f };
        _arenaMesaMat = CreateCelMaterial(new Color(0.36f, 0.20f, 0.14f), 0.75f);
        _arenaOrbMat = CreateEmissiveMaterial(new Color(1.0f, 0.92f, 0.56f), new Color(1.0f, 0.86f, 0.44f), 1.4f);
        _arenaOrbHaloMat = CreateEmissiveMaterial(new Color(1.0f, 0.84f, 0.42f, 0.35f), new Color(1.0f, 0.78f, 0.34f), 1.2f, alpha: true);


        // 3-point lighting: warm key + cool opposite fill + overhead rim so 3D PS2 meshes never show harsh black halves.
        _arenaSubViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35f, 35f, 0f), LightEnergy = 1.15f, LightColor = new Color(1.0f, 0.95f, 0.86f) });
        _arenaSubViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25f, -145f, 0f), LightEnergy = 0.85f, LightColor = new Color(0.84f, 0.90f, 1.0f) });
        _arenaSubViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-75f, 180f, 0f), LightEnergy = 0.45f, LightColor = new Color(1.0f, 0.92f, 0.80f) });

        _arenaCamera3D = new Camera3D { Fov = 42f };
        _arenaSubViewport.AddChild(_arenaCamera3D);
        AimArenaCamera(new Vector3(0f, 16.5f, PartyRing + 32.5f), new Vector3(0f, -1.0f, PartyRing - 10.5f));

        _enemyRoot3D = new Node3D { Name = "Enemies3D" };
        _arenaSubViewport.AddChild(_enemyRoot3D);
        _enemyShadowsRoot3D = new Node3D { Name = "EnemyShadows3D" };
        _arenaSubViewport.AddChild(_enemyShadowsRoot3D);
        _partyRoot3D = new Node3D { Name = "Party3D" };
        _arenaSubViewport.AddChild(_partyRoot3D);
        BuildPartyDrifters3D();

        _targetReticle3D = new Sprite3D
        {
            Name = "RetailTargetMark3D",
            Texture = _content.LoadSysMark(Wild3SysArchive.ChoiceMark, new Color(1.0f, 0.88f, 0.24f)) ?? _content.LoadBattleEffectTexture(0),
            PixelSize = 0.085f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Visible = false,
        };
        _arenaSubViewport.AddChild(_targetReticle3D);
        ImageTexture? defaultOdtVfxTex = _content.LoadBattleObjectEntryTexture(0, 0) ?? _content.LoadBattleEffectTexture(0);
        ImageTexture? defaultAnmVfxTex = _content.LoadBattleEffectTexture(0) ?? defaultOdtVfxTex;
        ImageTexture? fireballSheetTex = _content.LoadBattleFireballSheet();
        _impactFireballBank = _content.LoadBattleSpriteAnimBank(Wild3BattleEffectArchive.BattleFireballSpriteBankSlot);
        _impactUsesFireballSheet = fireballSheetTex is not null && _impactFireballBank is { Quads.Count: > 0 };
        _impactBurst3D = new Sprite3D
        {
            Name = "RetailImpactVfx3D",
            Texture = _impactUsesFireballSheet ? fireballSheetTex : defaultOdtVfxTex,
            RegionEnabled = _impactUsesFireballSheet,
            RegionRect = new Rect2(0, 0, 64, 64),
            PixelSize = _impactUsesFireballSheet ? 0.095f : 0.032f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Modulate = _impactUsesFireballSheet ? Colors.White : new Color(1.0f, 0.90f, 0.42f, 0.90f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_impactBurst3D);
        _actionVfxMesh3D = new MeshInstance3D { Name = "RetailActionVfxMesh3D", Visible = false };
        _arenaSubViewport.AddChild(_actionVfxMesh3D);
        _victoryChestFrames = _content.LoadBattleTreasureChestFrames();
        _victoryChestMesh3D = new MeshInstance3D
        {
            Name = "RetailBattleChest3D",
            Mesh = _victoryChestFrames.Length > 0 ? _victoryChestFrames[0] : null,
            Position = new Vector3(0f, 0f, PartyRing - 6.5f),
            Scale = new Vector3(0.028f, 0.028f, 0.028f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_victoryChestMesh3D);
        _summonPillar3D = new Node3D { Name = "GuardianSummonPillar", Visible = false, Position = new Vector3(0f, 0f, EnemyLine) };
        _summonEffectSprite3D = new Sprite3D
        {
            Name = "GuardianSigilVfx3D",
            Texture = defaultOdtVfxTex,
            Axis = Vector3.Axis.Y,
            PixelSize = 0.095f,
            Position = new Vector3(0f, 0.35f, 0f),
            Shaded = false,
            Transparent = true,
            DoubleSided = true,
            Modulate = new Color(0.65f, 0.90f, 1.0f, 0.72f),
        };
        _summonPillar3D.AddChild(_summonEffectSprite3D);
        _guardianMesh3D = new MeshInstance3D { Name = "GuardianModel3D", Visible = false };
        _summonPillar3D.AddChild(_guardianMesh3D);
        _arenaSubViewport.AddChild(_summonPillar3D);
        _statusIconBank = _content.LoadBattleSpriteAnimBank(Wild3BattleEffectArchive.BattleStatusIconsBankSlot);
        _guardMuzzleBank = _content.LoadBattleSpriteAnimBank(Wild3BattleEffectArchive.BattleGuardMuzzleBankSlot);
        ImageTexture? guardMuzzleTex = _content.LoadBattleGuardMuzzleSheet();
        _muzzleUsesGuardSheet = guardMuzzleTex is not null && _guardMuzzleBank is { Sequences.Count: >= 3 };
        _muzzleFlash3D = new Sprite3D
        {
            Name = "ArmMuzzleFlash3D",
            Texture = _muzzleUsesGuardSheet ? guardMuzzleTex : defaultAnmVfxTex,
            RegionEnabled = _muzzleUsesGuardSheet,
            RegionRect = new Rect2(240, 64, 16, 16),
            PixelSize = _muzzleUsesGuardSheet ? 0.085f : 0.014f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Modulate = new Color(1.0f, 0.94f, 0.52f, 0.96f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_muzzleFlash3D);
        _bulletTracer3D = new Sprite3D
        {
            Name = "ArmBulletTracer3D",
            Texture = _muzzleUsesGuardSheet ? guardMuzzleTex : defaultAnmVfxTex,
            RegionEnabled = _muzzleUsesGuardSheet,
            RegionRect = new Rect2(0, 160, 192, 16),
            Axis = Vector3.Axis.Y,
            PixelSize = _muzzleUsesGuardSheet ? 0.025f : 0.008f,
            Shaded = false,
            Transparent = true,
            DoubleSided = true,
            Modulate = new Color(1.0f, 0.96f, 0.65f, 0.95f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_bulletTracer3D);
        _guardShield3D = new Sprite3D
        {
            Name = "RetailGuardShield3D",
            Texture = guardMuzzleTex ?? defaultAnmVfxTex,
            RegionEnabled = guardMuzzleTex is not null,
            RegionRect = new Rect2(0, 96, 24, 32),
            PixelSize = 0.14f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Modulate = new Color(0.68f, 0.92f, 1.0f, 0.92f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_guardShield3D);
        _gunsmokeBank = _content.LoadBattleSpriteAnimBank(Wild3BattleEffectArchive.BattleGunsmokeBankSlot);
        ImageTexture? gunsmokeTex = _content.LoadBattleGunsmokeSheet();
        _gunsmoke3D = new Sprite3D
        {
            Name = "RetailGunsmoke3D",
            Texture = gunsmokeTex ?? defaultAnmVfxTex,
            RegionEnabled = gunsmokeTex is not null,
            RegionRect = new Rect2(0, 0, 64, 64),
            PixelSize = 0.085f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Visible = false,
        };
        _arenaSubViewport.AddChild(_gunsmoke3D);
        _firePillarBank = _content.LoadBattleSpriteAnimBank(Wild3BattleEffectArchive.BattleFirePillarBankSlot);
        ImageTexture? firePillarTex = _content.LoadBattleFirePillarSheet();
        _firePillar3D = new Sprite3D
        {
            Name = "RetailFirePillar3D",
            Texture = firePillarTex ?? defaultOdtVfxTex,
            RegionEnabled = firePillarTex is not null,
            RegionRect = new Rect2(0, 0, 64, 128),
            PixelSize = 0.095f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Visible = false,
        };
        _arenaSubViewport.AddChild(_firePillar3D);
        ImageTexture? glowLightTex = _content.LoadBattleGlowLightSheet();
        _glowLight3D = new Sprite3D
        {
            Name = "RetailBattleGlowLight3D",
            Texture = glowLightTex ?? defaultAnmVfxTex,
            PixelSize = 0.045f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Modulate = new Color(1.0f, 0.96f, 0.72f, 0.92f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_glowLight3D);
        ImageTexture? skyIceTex = _content.LoadBattleSkyIceSheet();
        _skyIce3D = new Sprite3D
        {
            Name = "RetailBattleSkyIce3D",
            Texture = skyIceTex ?? defaultAnmVfxTex,
            PixelSize = 0.045f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Shaded = false,
            Transparent = true,
            Modulate = new Color(0.76f, 0.94f, 1.0f, 0.92f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_skyIce3D);
        _partySpellAura3D = new Sprite3D
        {
            Name = "PartySpellAura3D",
            Texture = _content.LoadBattleObjectEntryTexture(16, 0) ?? defaultOdtVfxTex,
            Axis = Vector3.Axis.Y,
            PixelSize = 0.036f,
            Position = new Vector3(0f, 0.35f, 12.5f),
            Shaded = false,
            Transparent = true,
            DoubleSided = true,
            Modulate = new Color(0.45f, 0.96f, 0.65f, 0.72f),
            Visible = false,
        };
        _arenaSubViewport.AddChild(_partySpellAura3D);

        _arenaViewport3D.AddChild(_arenaSubViewport);
        AddChild(_arenaViewport3D);

        FontFile? font = _content.CreateGodotFont(Wild3FontFace.Compact16);

        // 2. Resolution-independent anchored western blue/gold HUD panels hugging edges cleanly.
        static StyleBoxFlat MakeBarBg() => new()
        {
            BgColor = new Color(0.10f, 0.11f, 0.18f),
            BorderColor = new Color(0.56f, 0.48f, 0.28f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        };

        PanelContainer enemyPanel = _enemyPanel = CreateAnchoredPanel(0.02f, 0.025f, 0.30f, 0.115f);
        var enemyBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        enemyBox.AddThemeConstantOverride("separation", 4);
        _enemyLabel = MakeLabel(font, 16);
        _enemyLabel.Modulate = StatusInk;
        _enemyLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _enemyHpBar = new ProgressBar { CustomMinimumSize = new Vector2(0, 11), SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxValue = 100, Value = 100, ShowPercentage = false };
        _enemyHpBar.AddThemeStyleboxOverride("background", MakeBarBg());
        _enemyHpBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.90f, 0.28f, 0.26f) });
        enemyBox.AddChild(_enemyLabel);
        enemyBox.AddChild(_enemyHpBar);
        enemyPanel.AddChild(enemyBox);
        AddChild(enemyPanel);

        PanelContainer logPanel = _logPanel = CreateAnchoredPanel(0.42f, 0.02f, 0.985f, 0.14f);
        logPanel.Visible = false;
        _logLabel = MakeLabel(font, 16);
        _logLabel.Modulate = StatusInk;
        logPanel.AddChild(_logLabel);
        AddChild(logPanel);

        BuildStatusWindow();
        PanelContainer partyPanel = _partyPanel = CreateAnchoredPanel(0.015f, 0.72f, 0.475f, 0.985f);
        var partyBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var partyTopRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        partyTopRow.AddThemeConstantOverride("separation", 8);
        _partyLabel = MakeLabel(font, 15);
        _partyLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _activePortraitFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(68, 68),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var pFrameStyle = new StyleBoxFlat
        {
            BgColor = StatusStripe,
            BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3,
        };
        _activePortraitFrame.AddThemeStyleboxOverride("panel", pFrameStyle);
        _activePortraitRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(60, 60),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var pSvc = new SubViewportContainer
        {
            CustomMinimumSize = new Vector2(60, 60),
            Stretch = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _activePortraitViewport = new SubViewport
        {
            Size = new Vector2I(128, 128),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var pEnv = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.05f, 0.08f, 0.16f, 0f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.92f, 0.90f, 0.86f),
            AmbientLightEnergy = 1.05f,
        };
        _activePortraitViewport.AddChild(new WorldEnvironment { Environment = pEnv });
        _activePortraitViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-22f, -20f, 0f), LightEnergy = 1.15f });
        var pCam = new Camera3D { Name = "Camera3D", Fov = 32f, Current = true };
        _activePortraitViewport.AddChild(pCam);
        _activePortraitHolder = new Node3D { Name = "BustHolder" };
        _activePortraitViewport.AddChild(_activePortraitHolder);
        pSvc.AddChild(_activePortraitViewport);
        _activePortraitFrame.AddChild(pSvc);
        _activePortraitFrame.AddChild(_activePortraitRect);
        partyTopRow.AddChild(_partyLabel);
        partyTopRow.AddChild(_activePortraitFrame);
        partyBox.AddChild(partyTopRow);
        _activeHeaderLabel = MakeLabel(font, 15);
        _activeHeaderLabel.Modulate = new Color(1f, 0.92f, 0.58f);
        partyBox.AddChild(_activeHeaderLabel);
        var barRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        barRow.AddThemeConstantOverride("separation", 6);
        Label hpTag = MakeLabel(font, 13);
        hpTag.AutowrapMode = TextServer.AutowrapMode.Off;
        hpTag.Text = "HP";
        hpTag.Modulate = new Color(0.55f, 0.96f, 0.62f);
        _hpBar = new ProgressBar { CustomMinimumSize = new Vector2(110, 14), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MaxValue = 100, ShowPercentage = false };
        _hpBar.AddThemeStyleboxOverride("background", MakeBarBg());
        _hpBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.24f, 0.82f, 0.36f) });
        _fpBarTag = MakeLabel(font, 13);
        _fpBarTag.AutowrapMode = TextServer.AutowrapMode.Off;
        _fpBarTag.Text = "FP L0";
        _fpBarTag.Modulate = new Color(1f, 0.88f, 0.36f);
        _fpBar = new ProgressBar { CustomMinimumSize = new Vector2(110, 14), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MaxValue = 100, ShowPercentage = false };
        _fpBar.AddThemeStyleboxOverride("background", MakeBarBg());
        _fpBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.95f, 0.78f, 0.22f) });
        foreach (float tick in new[] { 0.25f, 0.50f, 0.75f })
        {
            _fpBar.AddChild(new ColorRect
            {
                Color = new Color(0.95f, 0.80f, 0.36f, 0.65f),
                AnchorLeft = tick,
                AnchorRight = tick,
                AnchorTop = 0f,
                AnchorBottom = 1f,
                OffsetLeft = -0.5f,
                OffsetRight = 0.5f,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        }
        barRow.AddChild(hpTag);
        barRow.AddChild(_hpBar);
        barRow.AddChild(_fpBarTag);
        barRow.AddChild(_fpBar);
        partyBox.AddChild(barRow);
        partyPanel.AddChild(partyBox);
        AddChild(partyPanel);
        // retail has no such panel: the status window stands in its place
        partyPanel.Visible = false;

        _crossWheelPanel = CreateAnchoredPanel(0.485f, 0.72f, 0.680f, 0.985f);
        var crossLayer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        crossLayer.AddChild(new ColorRect
        {
            Color = new Color(0.95f, 0.78f, 0.34f, 0.32f),
            AnchorLeft = 0.14f,
            AnchorRight = 0.86f,
            AnchorTop = 0.50f,
            AnchorBottom = 0.50f,
            OffsetTop = -1f,
            OffsetBottom = 1f,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        crossLayer.AddChild(new ColorRect
        {
            Color = new Color(0.95f, 0.78f, 0.34f, 0.32f),
            AnchorLeft = 0.50f,
            AnchorRight = 0.50f,
            AnchorTop = 0.16f,
            AnchorBottom = 0.84f,
            OffsetLeft = -1f,
            OffsetRight = 1f,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        var crossGrid = new GridContainer { Columns = 3, AnchorRight = 1f, AnchorBottom = 1f, MouseFilter = MouseFilterEnum.Ignore };
        crossGrid.AddThemeConstantOverride("h_separation", 2);
        crossGrid.AddThemeConstantOverride("v_separation", 4);
        Control SpacerCell() => new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        Label CrossCell(string text)
        {
            Label lbl = MakeLabel(font, 13);
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.SizeFlagsVertical = SizeFlags.ExpandFill;
            lbl.AddThemeColorOverride("font_outline_color", Color.Color8(230, 214, 160));
            lbl.AddThemeConstantOverride("outline_size", 1);
            lbl.Text = text;
            return lbl;
        }
        crossGrid.AddChild(SpacerCell());
        _crossUp = CrossCell("▲Shoot");
        crossGrid.AddChild(_crossUp);
        crossGrid.AddChild(SpacerCell());

        _crossLeft = CrossCell("◀Item");
        crossGrid.AddChild(_crossLeft);
        var centerBox = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        var medallion = new PanelContainer { CustomMinimumSize = new Vector2(36, 36), MouseFilter = MouseFilterEnum.Ignore };
        medallion.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusStripe,
            BorderColor = StatusEdge,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
        });
        Label emblem = CrossCell("✦");
        emblem.AddThemeFontSizeOverride("font_size", 20);
        emblem.Modulate = new Color(1f, 0.88f, 0.36f);
        medallion.AddChild(emblem);
        centerBox.AddChild(medallion);
        crossGrid.AddChild(centerBox);
        _crossRight = CrossCell("▶Arcana");
        crossGrid.AddChild(_crossRight);

        crossGrid.AddChild(SpacerCell());
        _crossDown = CrossCell("▼Defend");
        crossGrid.AddChild(_crossDown);
        crossGrid.AddChild(SpacerCell());
        crossLayer.AddChild(crossGrid);
        _crossWheelPanel.AddChild(crossLayer);
        AddChild(_crossWheelPanel);

        _cmdPanel = CreateAnchoredPanel(0.64f, 0.70f, 0.985f, 0.985f);
        _cmdPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan,
            BorderColor = StatusEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 10, ContentMarginTop = 6, ContentMarginRight = 10, ContentMarginBottom = 6,
        });
        PanelContainer cmdPanel = _cmdPanel;
        var cmdBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        cmdBox.AddThemeConstantOverride("separation", 3);
        var cmdHdrRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        cmdHdrRow.AddThemeConstantOverride("separation", 4);
        Label cmdHdr = _cmdHeaderLabel = MakeLabel(font, 13);
        cmdHdr.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cmdHdr.Modulate = Color.Color8(6, 61, 1);
        cmdHdr.Text = "CROSS COMMAND";
        cmdHdrRow.AddChild(cmdHdr);
        if (_content?.LoadButtonPromptTexture(Wild3ButtonPrompt.Circle) is { } okBtnTex)
            cmdHdrRow.AddChild(new TextureRect { Texture = okBtnTex, CustomMinimumSize = new Vector2(30, 13), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
        if (_content?.LoadButtonPromptTexture(Wild3ButtonPrompt.Cross) is { } backBtnTex)
            cmdHdrRow.AddChild(new TextureRect { Texture = backBtnTex, CustomMinimumSize = new Vector2(30, 13), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
        cmdBox.AddChild(cmdHdrRow);
        var cmdGrid = new GridContainer { Columns = 2, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        cmdGrid.AddThemeConstantOverride("h_separation", 8);
        cmdGrid.AddThemeConstantOverride("v_separation", 2);
        _commandLabels = new Label[CommandNames.Length];
        _commandIconRects = new TextureRect[CommandNames.Length];
        var cmdRows = new HBoxContainer[CommandNames.Length];
        int half = (CommandNames.Length + 1) / 2;
        for (int i = 0; i < CommandNames.Length; i++)
        {
            var entryRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            entryRow.AddThemeConstantOverride("separation", 3);
            var ico = new TextureRect
            {
                CustomMinimumSize = new Vector2(18, 15),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                Visible = false,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            Label cmd = MakeLabel(font, 14);
            cmd.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cmd.Text = " " + CommandNames[i];
            cmd.Modulate = StatusInk;
            entryRow.AddChild(ico);
            entryRow.AddChild(cmd);
            _commandIconRects[i] = ico;
            _commandLabels[i] = cmd;
            cmdRows[i] = entryRow;
        }
        // Populate in column-major visual order so Up/Down moves vertically down each column!
        for (int row = 0; row < half; row++)
        {
            cmdGrid.AddChild(cmdRows[row]);
            int rightIdx = row + half;
            if (rightIdx < CommandNames.Length)
                cmdGrid.AddChild(cmdRows[rightIdx]);
            else
                cmdGrid.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore });
        }
        cmdBox.AddChild(cmdGrid);
        _commandHintLabel = MakeLabel(font, 12);
        _commandHintLabel.AutowrapMode = TextServer.AutowrapMode.Off;
        _commandHintLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _commandHintLabel.Modulate = StatusInk;
        _commandHintLabel.Text = CommandHints[0];
        cmdBox.AddChild(_commandHintLabel);
        cmdPanel.AddChild(cmdBox);
        AddChild(cmdPanel);

        _enemySprite = new TextureRect
        {
            AnchorLeft = 0.35f,
            AnchorTop = 0.20f,
            AnchorRight = 0.65f,
            AnchorBottom = 0.65f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Visible = false,
        };
        AddChild(_enemySprite);

        _skillBannerPanel = CreateAnchoredPanel(0.26f, 0.025f, 0.74f, 0.095f);
        _skillBannerPanel.Visible = false;
        _skillBannerLabel = MakeLabel(font, 17);
        _skillBannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _skillBannerLabel.VerticalAlignment = VerticalAlignment.Center;
        _skillBannerLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _skillBannerLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _skillBannerLabel.Modulate = new Color(1f, 0.92f, 0.52f);
        _skillBannerPanel.AddChild(_skillBannerLabel);
        AddChild(_skillBannerPanel);
        // retail has no such banner; the action's name has its own window (ShowActionName)
        _skillBannerPanel.Hide();
        _skillBannerPanel.VisibilityChanged += () => { if (_skillBannerPanel.Visible) _skillBannerPanel.Hide(); };

        _damagePopupLabel = new Label
        {
            AnchorLeft = 0.25f,
            AnchorRight = 0.75f,
            AnchorTop = 0.24f,
            AnchorBottom = 0.36f,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (font is not null) _damagePopupLabel.AddThemeFontOverride("font", font);
        _damagePopupLabel.AddThemeFontSizeOverride("font_size", 32);
        _damagePopupLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _damagePopupLabel.AddThemeConstantOverride("outline_size", 8);
        _damagePopupLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.9f));
        _damagePopupLabel.AddThemeConstantOverride("shadow_offset_x", 2);
        _damagePopupLabel.AddThemeConstantOverride("shadow_offset_y", 2);
        AddChild(_damagePopupLabel);
        _damageDigits = new HBoxContainer { Name = "DamageDigits", Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _damageDigits.AddThemeConstantOverride("separation", 0);
        _damageDigits.SetAnchorsPreset(LayoutPreset.FullRect);
        _damagePopupLabel.AddChild(_damageDigits);
        _damageWordSprite = new TextureRect
        {
            Name = "DamageWordSprite",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _damageWordSprite.SetAnchorsPreset(LayoutPreset.FullRect);
        _damagePopupLabel.AddChild(_damageWordSprite);
        _damageSubTagLabel = MakeLabel(font, 15);
        _damageSubTagLabel.Name = "DamageSubTagLabel";
        _damageSubTagLabel.AnchorLeft = 0f;
        _damageSubTagLabel.AnchorRight = 1f;
        _damageSubTagLabel.AnchorTop = 0.82f;
        _damageSubTagLabel.AnchorBottom = 1.18f;
        _damageSubTagLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _damageSubTagLabel.VerticalAlignment = VerticalAlignment.Top;
        _damageSubTagLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _damageSubTagLabel.AddThemeConstantOverride("outline_size", 5);
        _damageSubTagLabel.Visible = false;
        _damagePopupLabel.AddChild(_damageSubTagLabel);
        _damageDigitSheet = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth,
            (Wild3SysArchive.DamageDigitX, Wild3SysArchive.DamageDigitY, Wild3SysArchive.DamageDigitCell * 10, Wild3SysArchive.DamageDigitCell),
            Wild3SysArchive.DamageDigitPalette());
        _damageHealDigitSheet = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth,
            (Wild3SysArchive.DamageDigitX, Wild3SysArchive.DamageDigitY, Wild3SysArchive.DamageDigitCell * 10, Wild3SysArchive.DamageDigitCell),
            Wild3SysArchive.DamageDigitHealPalette());
        _damageCritDigitSheet = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth,
            (Wild3SysArchive.DamageDigitX, Wild3SysArchive.DamageDigitY, Wild3SysArchive.DamageDigitCell * 10, Wild3SysArchive.DamageDigitCell),
            Wild3SysArchive.DamageDigitCriticalPalette());
        _missWordTex = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.MissWord, Wild3SysArchive.CounterWordClut, false);
        _noEffectWordTex = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.NoEffectWord, Wild3SysArchive.CounterWordClut, false);
        _blownAwayWordTex = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.BlownAwayWord, Wild3SysArchive.CounterWordClut, false);
        _forceLevelUpWordTex = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.ForceLevelUpWord, Wild3SysArchive.ParchmentGreenClut, false);
        _conditionGreenWordTex = _content?.LoadSysPicture(Wild3SysArchive.CounterBlock, Wild3SysArchive.CounterSheetWidth, Wild3SysArchive.ConditionGreenWord, Wild3SysArchive.ParchmentGreenClut, false);
        _continueBannerTex = _content?.LoadContinueBannerTexture();
        _continueYesTex = _content?.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.ContinueYesRect, Wild3SysArchive.ContinueBannerClut, true);
        _continueNoTex = _content?.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.ContinueNoRect, Wild3SysArchive.ContinueBannerClut, true);
        _bevelCursorTex = _content?.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.BevelCursorRect, Wild3SysArchive.WindowCursorGreenClut, false);

        _outcomeBanner = CreateAnchoredPanel(0.18f, 0.22f, 0.82f, 0.62f);
        _outcomeBanner.Visible = false;
        var outcomeBox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        outcomeBox.AddThemeConstantOverride("separation", 6);
        _outcomeContinueSprite = new TextureRect
        {
            Name = "ContinueBannerSprite",
            Texture = _continueBannerTex,
            CustomMinimumSize = new Vector2(300f, 50f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        outcomeBox.AddChild(_outcomeContinueSprite);
        _outcomeContinueChoices = new HBoxContainer
        {
            Name = "ContinueChoiceRow",
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _outcomeContinueChoices.AddThemeConstantOverride("separation", 28);
        HBoxContainer MakeContinueChoice(string name, Texture2D? spriteTex, float width, out TextureRect cursorRect, out TextureRect spriteRect)
        {
            var box = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("separation", 4);
            cursorRect = new TextureRect
            {
                Name = name + "Cursor",
                Texture = _bevelCursorTex,
                CustomMinimumSize = new Vector2(28f, 24f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            spriteRect = new TextureRect
            {
                Name = name + "Sprite",
                Texture = spriteTex,
                CustomMinimumSize = new Vector2(width, 44f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            box.AddChild(cursorRect);
            box.AddChild(spriteRect);
            return box;
        }
        _outcomeContinueChoices.AddChild(MakeContinueChoice("ContinueYes", _continueYesTex, 76f, out _continueYesCursor, out _continueYesSprite));
        _outcomeContinueChoices.AddChild(MakeContinueChoice("ContinueNo", _continueNoTex, 62f, out _continueNoCursor, out _continueNoSprite));
        outcomeBox.AddChild(_outcomeContinueChoices);
        _outcomeHeading = MakeLabel(font, 24);
        _outcomeHeading.HorizontalAlignment = HorizontalAlignment.Center;
        _outcomeHeading.AddThemeColorOverride("font_outline_color", Color.Color8(245, 232, 184));
        _outcomeHeading.AddThemeConstantOverride("outline_size", 2);
        outcomeBox.AddChild(_outcomeHeading);

        _outcomeDivider = new ColorRect
        {
            Color = new Color(0.98f, 0.84f, 0.36f, 0.85f),
            CustomMinimumSize = new Vector2(0f, 2f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        outcomeBox.AddChild(_outcomeDivider);

        _outcomeBannerLabel = MakeLabel(font, 16);
        _outcomeBannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _outcomeBannerLabel.VerticalAlignment = VerticalAlignment.Center;
        _outcomeBannerLabel.SizeFlagsVertical = SizeFlags.ExpandFill;
        outcomeBox.AddChild(_outcomeBannerLabel);

        _outcomeFooterLabel = MakeLabel(font, 14);
        _outcomeFooterLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _outcomeFooterLabel.Modulate = new Color(0.84f, 0.92f, 1.0f);
        outcomeBox.AddChild(_outcomeFooterLabel);

        _outcomeBanner.AddChild(outcomeBox);
        AddChild(_outcomeBanner);

        HighlightCommands();
    }

    private void BuildPartyDrifters3D()
    {
        // 4 retail SYS/J00.BIN 3D Drifters (Virginia, Jet, Clive, Gallows) with SYS/SYS.BIN blocks 7..11 textures and 60Hz 0x00349640 facial blitters.

        for (int i = 0; i < 4; i++)
        {
            float x = -9.6f + i * 6.4f;
            float targetHeight = i switch { 0 => 8.2f, 1 => 8.7f, 2 => 9.2f, _ => 9.7f };
            var drifter = new Node3D { Name = $"Drifter_{i}", Position = new Vector3(x, 0f, 6.5f) };

            if (_content.LoadDrifterMesh(i) is { } drifterMesh)
            {
                Aabb bounds = drifterMesh.GetAabb();
                float h = Math.Max(0.1f, bounds.Size.Y);
                // the disc's models share the field's units, a tenth of which is the battle's: Virginia stands 99
                float sc = DiscModelScale;
                double sumX = 0, sumZ = 0;
                int vCount = 0;
                for (int s = 0; s < drifterMesh.GetSurfaceCount(); s++)
                {
                    Godot.Collections.Array arrays = drifterMesh.SurfaceGetArrays(s);
                    if (arrays.Count > (int)Mesh.ArrayType.Vertex && arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array() is { Length: > 0 } verts)
                    {
                        foreach (Vector3 v in verts) { sumX += v.X; sumZ += v.Z; vCount++; }
                    }
                }
                float cx = vCount > 0 ? (float)(sumX / vCount) : bounds.Position.X + bounds.Size.X * 0.5f;
                float cz = vCount > 0 ? (float)(sumZ / vCount) : bounds.Position.Z + bounds.Size.Z * 0.5f;
                drifter.AddChild(new MeshInstance3D
                {
                    Name = "RetailDrifterMesh",
                    Mesh = drifterMesh,
                    Scale = new Vector3(sc, sc, sc),
                    Position = new Vector3(-cx * sc, -bounds.Position.Y * sc, -cz * sc),
                    RotationDegrees = Vector3.Zero,
                });
                drifter.AddChild(new MeshInstance3D
                {
                    Name = "DrifterGroundShadow",
                    Mesh = new QuadMesh { Size = new Vector2(3.6f, 3.6f), Orientation = PlaneMesh.OrientationEnum.Y },
                    Position = new Vector3(0f, 0.08f, 0f),
                    MaterialOverride = _content.GetSoftShadowMaterial(),
                });
            }

            ImageTexture? statusSheetTex = _content.LoadBattleStatusIconSheet();
            drifter.AddChild(new Sprite3D
            {
                Name = "StatusHalo",
                Texture = statusSheetTex ?? _content.LoadSysMark(Wild3SysArchive.EncounterMark, Colors.White),
                RegionEnabled = statusSheetTex is not null,
                RegionRect = new Rect2(0, 0, 64, 64),
                PixelSize = statusSheetTex is not null ? 0.042f : 0.012f,
                Position = new Vector3(0f, targetHeight + 1.35f, 0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Shaded = false,
                Transparent = true,
                Visible = false,
            });
            _partyRoot3D.AddChild(drifter);
            _partyDrifters3D.Add(drifter);
            if (_content.Executable?.DrifterFacialTimeline is { } bTimeline
                && drifter.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } bMi)
            {
                Image?[] bTiles = _content.LoadDrifterFacialTiles(i);
                if (bTiles.Length > 0 && bTiles[0] is not null
                    && _content.LoadDrifterTexture(i)?.GetImage() is { } bBaseImg)
                {
                    Image bWork = (Image)bBaseImg.Duplicate();
                    if (bWork.GetFormat() != Image.Format.Rgba8) bWork.Convert(Image.Format.Rgba8);
                    if (bWork.GetWidth() >= 64 && bWork.GetHeight() >= 64)
                    {
                        var bLiveTex = ImageTexture.CreateFromImage(bWork);
                        var bLiveMat = new StandardMaterial3D
                        {
                            AlbedoTexture = bLiveTex,
                            Roughness = 0.85f,
                            Metallic = 0f,
                            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                            AlphaScissorThreshold = 0.35f,
                        };
                        _battleFacialBlits[i] = new BattleDrifterFacialBlit
                        {
                            DrifterIndex = i,
                            Mesh = bMi,
                            Timeline = bTimeline,
                            Tiles = bTiles,
                            WorkImage = bWork,
                            LiveTexture = bLiveTex,
                            LiveMaterial = bLiveMat,
                            Sequence = 0,
                            FrameCounter = i * 37,
                        };
                    }
                }
            }
        }
    }

    public void StartEncounter(int monsterId) => StartEncounter([monsterId]);

    public void StartEncounter(params int[] monsterIds) => StartEncounter(Wild3EncounterInitiative.Normal, monsterIds);

    /// <summary>Starts a battle against <paramref name="monsterIds"/> with the opening the encounter rolled.</summary>
    public void StartEncounter(Wild3EncounterInitiative initiative, params int[] monsterIds) =>
        StartEncounter(initiative, null, monsterIds);

    internal void StartEncounter(Wild3EncounterInitiative initiative, int? formationId, int[] monsterIds)
    {
        if (_content.Catalog is not { } catalog || monsterIds.Length == 0) return;
        catalog.EnsureDefaultParty(_content.World);
        var enemies = new List<Wild3Enemy>(monsterIds.Length);
        foreach (int id in monsterIds)
        {
            IReadOnlyList<Wild3MonsterStats> forms = _content.LoadMonsterForms(id);
            Wild3MonsterStats? stats = forms.Count > 0 ? forms[0] : _content.LoadMonsterStats(id);
            enemies.Add(catalog.CreateEnemy(id, stats, forms));
        }
        foreach (Wild3PartyMember pm in _content.World.Party)
            if (pm.Hp > 0) pm.Bullets = pm.MaxBullets;
        bool? formationBoss = formationId is { } fid && _content.Executable is { } fExe
            ? fExe.FormationIsBoss(fid) || fExe.FormationEscapeBlocked(fid)
            : null;
        int chestTrapId = formationId is { } fidTrap && _content.Executable is { } fExeTrap
            ? fExeTrap.FormationChestTrapMask(fidTrap) : 0;
        int chestTrapRate = formationId is { } fidRate && _content.Executable is { } fExeRate
            ? fExeRate.FormationChestTrapRate(fidRate) : 0;
        Wild3FormationCombatMode combatMode = formationId is { } fidMode && _content.Executable is { } fExeMode
            ? fExeMode.FormationCombatMode(fidMode) : Wild3FormationCombatMode.Foot;
        bool isLinearCorridor = formationId is { } fidLin && _content.Executable is { } fExeLin
            && fExeLin.FormationLinearCorridor(fidLin);
        SkipsBattleTransition = formationId is { } fidSkip && _content.Executable is { } fExeSkip
            && fExeSkip.FormationSkipsBattleTransition(fidSkip);
        Battle = new Wild3Battle(formationId ?? monsterIds[0], _content.World, enemies, isBossBattle: formationBoss, initiative: initiative, actions: _content.Executable?.Actions, mediumStatBonuses: _content.Executable?.MediumStatBonuses, catalog: _content.Catalog, chestTrapId: chestTrapId, chestTrapRate: chestTrapRate, formationCombatMode: combatMode, isLinearCorridorBattle: isLinearCorridor);
        BattleCamera = formationId is { } idForCamera ? _content.Executable?.FormationCamera(idForCamera) ?? 0 : 0;
        _battleCameraTurn = 0f;
        _actionCamTimer = 0f;
        _dramaticOverlayTimer = 0f;
        _focusCamActorKey = -1;
        _focusCameraOrbit = 0f;
        _chronosFrozenCamera = false;
        BattleCameraFocusMode = "DefaultOrbit";
        BattleCameraShoulderShiftPs2 = 0f;
        Array.Clear(_drifterGunshotCounter);
        LastBattleBannerSfxId = -1;
        LastDrifterGunshotSfxId = -1;
        LastBattleCoreSfxId = -1;
        _meleeHitSfxCounter = 0;
        _activeMember = 0;
        for (int pi = 0; pi < _content.World.Party.Count; pi++)
        {
            if (Battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0)
            {
                _activeMember = pi;
                break;
            }
        }
        _selectedCommand = 0;
        _selectedEnemy = 0;
        _damagePopupTimer = 0f;
        if (_damagePopupLabel is not null) _damagePopupLabel.Visible = false;
        if (_skillBannerPanel is not null) _skillBannerPanel.Visible = false;
        DismissEncounterShatter();
        DismissResultsWindow();
        if (_outcomeBanner is not null) _outcomeBanner.Visible = false;
        _impactBurstTimer = 0f;
        _summonTimer = 0f;
        _actionVfxTimer = 0f;
        _activeActionVfxFrames = [];
        _pendingOverlaySfxClip = null;
        _pendingOverlaySfxDelay = 0f;
        if (_summonPillar3D is not null) _summonPillar3D.Visible = false;
        if (_actionVfxMesh3D is not null) _actionVfxMesh3D.Visible = false;
        _muzzleFlashTimer = 0f;
        _partyAuraTimer = 0f;
        if (_partySpellAura3D is not null) _partySpellAura3D.Visible = false;
        if (_muzzleFlash3D is not null) _muzzleFlash3D.Visible = false;
        if (_impactBurst3D is not null) _impactBurst3D.Visible = false;
        if (_victoryChestMesh3D is not null) _victoryChestMesh3D.Visible = false;
        _guardShieldTimer = 0f;
        _gunsmokeTimer = 0f;
        _firePillarTimer = 0f;
        if (_guardShield3D is not null) _guardShield3D.Visible = false;
        if (_gunsmoke3D is not null) _gunsmoke3D.Visible = false;
        if (_firePillar3D is not null) _firePillar3D.Visible = false;
        if (_glowLight3D is not null) _glowLight3D.Visible = false;
        if (_skyIce3D is not null) _skyIce3D.Visible = false;
        _glowLightTimer = 0f;
        _skyIceTimer = 0f;
        for (int fi = 0; fi < _statusForce.Count && fi < _content.World.Party.Count; fi++)
        {
            _statusForce[fi].Level = _content.World.Party[fi].ForceLevel;
            _statusForce[fi].ShowFor = 0f;
            _statusForce[fi].Row.Visible = true;
            _statusForce[fi].Message.Visible = false;
        }
        if (_content.LoadStageAnimationTrack(0) is { FrameCount: > 0 } anmTrack)
            _idleAnimCycleSeconds = Math.Clamp(anmTrack.FrameCount / 30f, 0.6f, 4.0f);
        SyncTransportBattleMounts(Battle.EffectiveBattleTransport);
        SyncBattleDrifterCostumes(_content.World.AlternateCostumesActive);

        // Clear previous 3D enemy meshes and mount every enemy in this formation side-by-side!
        foreach (MeshInstance3D old in _enemyMeshes3D) old.QueueFree();
        _enemyMeshes3D.Clear();
        foreach (MeshInstance3D? oldSh in _enemyShadows3D) oldSh?.QueueFree();
        _enemyShadows3D.Clear();
        _enemyMonsterIds.Clear();
        _enemyAnimFrames.Clear();
        _enemyAnimClip.Clear();
        _enemyAnimIdOverride.Clear();
        for (int di = 0; di < 4; di++)
        {
            _drifterClip[di] = Wild3DrifterBattleClip.Idle;
            _drifterClipTimer[di] = 0f;
            _drifterQueuedClip[di] = null;
            _drifterWasKo[di] = false;
            _drifterKoTimer[di] = 0f;
        }
        _enemyAnimTimer.Clear();
        _cfEnemyPos.Clear();
        _cfEnemyGoal.Clear();
        _cfEnemyWait.Clear();
        _cfEnemyYaw.Clear();
        _cfEnemyFloorOffset.Clear();
        _cfEnemyCenterOffset.Clear();
        _execQueue.Clear();
        _inertiaResumeSteps.Clear();
        _inertiaCancelMember = -1;
        _execCurrent = null;
        _execElapsed = 0f;
        _execImpactApplied = false;
        _bulletTracerTimer = 0f;
        if (_bulletTracer3D is not null) _bulletTracer3D.Visible = false;
        _acceleratorPending = false;
        _gatlingShotTargets.Clear();
        _gatlingMaxShots = 0;
        _uiMode = BattleUiMode.CrossWheel;
        _crossDir = 0; _crossLevel = 0; _crossCell = 0; Array.Clear(_rememberedCrossCell);
        _subMenuItems.Clear();
        _subMenuIndex = 0;
        _subMenuScrollOffset = 0;
        int initPCount = _content.World.Party.Count;
        for (int pi = 0; pi < initPCount; pi++)
        {
            int meshIndex = DrifterMeshIndex(_content.World.Party[pi]);
            Vector3 start = ClampToRoomFloor(PartyStartPlace(pi, initPCount));
            _cfPartyPos[meshIndex] = start;
            if (Battle.FormationId == Wild3Battle.NegaFilgaiaFinalFormationId)
            {
                // SCUS_972.03 0x00146680..0x001467E0: F#128 party starts facing directly inward toward Nega Filgaia core (0, 0).
                _cfPartyGoal[meshIndex] = start;
                _cfPartyYaw[meshIndex] = start.LengthSquared() > 0.01f ? MathF.Atan2(start.X, start.Z) : 0f;
                _cfPartyWait[meshIndex] = 1.5f + pi * 0.35f;
            }
            else
            {
                _cfPartyGoal[meshIndex] = ClampToRoomFloor(start + new Vector3((_cfRng.NextSingle() - 0.5f) * 10f, 0f, (_cfRng.NextSingle() - 0.5f) * 9f));
                _cfPartyWait[meshIndex] = 0.25f + pi * 0.35f;
            }
            _cfPartyYaw[meshIndex] = initiative == Wild3EncounterInitiative.Ambush ? MathF.PI : 0f;
        }
        foreach (Label3D oldL in _enemyLabels3D) oldL.QueueFree();
        _enemyLabels3D.Clear();
        foreach (Sprite3D oldH in _enemyStatusHalos3D) oldH.QueueFree();
        _enemyStatusHalos3D.Clear();
        _enemyHaloHeights.Clear();
        ImageTexture? enemyStatusSheetTex = _content.LoadBattleStatusIconSheet();
        bool any3D = false;
        for (int i = 0; i < monsterIds.Length; i++)
        {
            var mi = new MeshInstance3D();
            _enemyMonsterIds.Add(monsterIds[i]);
            ArrayMesh[] monFrames = _content.LoadMonsterIdleFrames(monsterIds[i]);
            _enemyAnimFrames.Add(monFrames);
            _enemyAnimClip.Add(Wild3MonsterAnimClip.Idle);
            _enemyAnimIdOverride.Add(-1);
            _enemyAnimTimer.Add(0f);
            ArrayMesh? mesh3D = monFrames.Length > 0 ? monFrames[0] : _content.LoadMonsterMesh(monsterIds[i]);
            Vector3 baseEPos = EnemyStartPlace(i, monsterIds.Length, enemies, formationId);
            bool behindParty = initiative == Wild3EncounterInitiative.Surrounded && (i & 1) == 1;
            if (behindParty) baseEPos = new Vector3(baseEPos.X, 0f, PartyRing + 27f);
            baseEPos = ClampToRoomFloor(baseEPos);
            float enemyYaw = formationId == Wild3Battle.NegaFilgaiaFinalFormationId && monsterIds.Length >= 5 && i is >= 0 and < 5
                ? i switch { 0 => MathF.PI, 1 => 2.3561945f, 2 => -2.3561945f, 3 => 0.7853982f, _ => -0.7853982f }
                : (behindParty ? 0f : MathF.PI);
            if (mesh3D is not null)
            {
                mi.Mesh = mesh3D;
                Aabb bounds = mesh3D.GetAabb();
                // SCUS_972.03 0x0021ECBC / 0x002418C8: multiply DiscModelScale by retail BTLMON.BIN +0xE0 float32 scale (clamped to keep arena framing clean).
                float retailScale = Math.Clamp(enemies[i].ModelScale, 0.45f, 2.25f);
                float scale = DiscModelScale * retailScale;
                mi.Scale = new Vector3(scale, scale, scale);
                Vector3 center = bounds.Position + bounds.Size * 0.5f;
                float floorOffset = -bounds.Position.Y * scale;
                mi.Rotation = new Vector3(0f, enemyYaw + ModelFront, 0f);
                _cfEnemyPos.Add(baseEPos);
                // SCUS_972.03 0x00248680..0x00248728: F#128 Nega Filgaia locks all 5 parts stationary (flag 0x200) in their pentagon.
                Vector3 initGoal = formationId == Wild3Battle.NegaFilgaiaFinalFormationId
                    ? baseEPos
                    : ClampToRoomFloor(new Vector3(Math.Clamp(baseEPos.X + (_cfRng.NextSingle() - 0.5f) * 12f, -15f, 15f), 0f, baseEPos.Z - 4f + _cfRng.NextSingle() * 8f));
                _cfEnemyGoal.Add(initGoal);
                _cfEnemyWait.Add(0.4f + i * 0.45f);
                _cfEnemyYaw.Add(enemyYaw);
                _cfEnemyFloorOffset.Add(floorOffset);
                _cfEnemyCenterOffset.Add(new Vector3(center.X * scale, 0f, center.Z * scale));
                float initAirY = enemies[i].Airborne ? 18f : (enemies[i].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Hovering) ? 1.8f : 0f);
                mi.Position = new Vector3(baseEPos.X + center.X * scale, floorOffset + initAirY, baseEPos.Z + center.Z * scale);
                mi.Transparency = enemies[i].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Spectral) ? Math.Clamp(1f - enemies[i].SpectralAlpha, 0f, 0.85f) : 0f;
                any3D = true;
            }
            else
            {
                _cfEnemyPos.Add(baseEPos);
                _cfEnemyGoal.Add(baseEPos);
                _cfEnemyWait.Add(1f);
                _cfEnemyYaw.Add(MathF.PI);
                _cfEnemyFloorOffset.Add(0f);
                _cfEnemyCenterOffset.Add(Vector3.Zero);
            }
            _enemyRoot3D.AddChild(mi);
            _enemyMeshes3D.Add(mi);
            // SCUS_972.03 0x0014B8BC: BTL/BTLMON.BIN +0xF0 ShadowRadius (380/440 monsters, 30..100+ PS2 units; 0 omits ground shadow).
            float rawShadowRad = enemies[i].ShadowRadius > 0f
                ? enemies[i].ShadowRadius
                : (enemies[i].BehaviorFlags == Wild3MonsterBehaviorFlags.None ? 40f : 0f);
            if (rawShadowRad > 0f && _enemyShadowsRoot3D is not null)
            {
                float diam = Math.Clamp(rawShadowRad * DiscModelScale * 2.0f, 3.0f, 24.0f);
                var shMesh = new MeshInstance3D
                {
                    Name = $"EnemyShadow_{i}",
                    Mesh = new QuadMesh { Size = new Vector2(diam, diam), Orientation = PlaneMesh.OrientationEnum.Y },
                    Position = new Vector3(baseEPos.X, 0.08f, baseEPos.Z),
                    MaterialOverride = _content.GetSoftShadowMaterial(),
                    Visible = mi.Visible,
                };
                _enemyShadowsRoot3D.AddChild(shMesh);
                _enemyShadows3D.Add(shMesh);
            }
            else
            {
                _enemyShadows3D.Add(null);
            }
            var eLbl = new Label3D
            {
                Text = enemies[i].Name,
                Position = new Vector3(baseEPos.X, 1.4f, baseEPos.Z),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                PixelSize = 0.036f,
                FontSize = 36,
                Modulate = Colors.White,
                OutlineModulate = Colors.Black,
                OutlineSize = 8,
            };
            _enemyRoot3D.AddChild(eLbl);
            _enemyLabels3D.Add(eLbl);
            float enemyHaloScale = DiscModelScale * Math.Clamp(enemies[i].ModelScale, 0.45f, 2.25f);
            float haloY = enemies[i].OverheadAnchorY > 0f
                ? Math.Clamp(enemies[i].OverheadAnchorY * DiscModelScale, 6.0f, 36.0f)
                : (mesh3D is not null ? Math.Clamp(mesh3D.GetAabb().Size.Y * enemyHaloScale + 1.4f, 6.0f, 22.0f) : 9.0f);
            var eHalo = new Sprite3D
            {
                Name = $"EnemyStatusHalo{i}",
                Texture = enemyStatusSheetTex ?? _content.LoadSysMark(Wild3SysArchive.EncounterMark, Colors.White),
                RegionEnabled = enemyStatusSheetTex is not null,
                RegionRect = new Rect2(0, 0, 64, 64),
                PixelSize = enemyStatusSheetTex is not null ? 0.042f : 0.012f,
                Position = new Vector3(baseEPos.X, haloY, baseEPos.Z),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Shaded = false,
                Transparent = true,
                Visible = false,
            };
            _enemyRoot3D.AddChild(eHalo);
            _enemyStatusHalos3D.Add(eHalo);
            _enemyHaloHeights.Add(haloY);
        }
        _enemySprite.Texture = _content.LoadMonsterTexture(monsterIds[0]);
        _enemySprite.Visible = !any3D;

        _retailCameraShots = _content.LoadBattleCameraShots(monsterIds[0]);
        _retailCameraShotIndex = 0;
        _queuedCommands.Clear();
        int currentStageTrack = -1;
        if (_audio is { MusicKey: string key } && key.StartsWith("bgm:", StringComparison.Ordinal) && int.TryParse(key.AsSpan(4), out int parsedTrack))
            currentStageTrack = parsedTrack;
        int battleTrack = _content.World.ResolveBattleBgm(Battle, currentStageTrack);
        _currentBgmTrack = battleTrack;
        if (battleTrack >= 0) PlayBgmTrack(battleTrack, updateCombatTrack: true);
        if (Battle.IsHorsebackBattle) PlayBattleCoreSfx(Wild3Battle.RetailHorsebackBattleStartSfxId);
        string surroundedBanner = Battle.Initiative == Wild3EncounterInitiative.Surrounded
            && Battle.SurroundedVictimIndex >= 0
            && Battle.SurroundedVictimIndex < _content.World.Party.Count
            ? $"{_content.World.Party[Battle.SurroundedVictimIndex].Name}{RetailBattleCombatMessage(2, " is in danger!")}"
            : RetailBattleCombatMessage(1, "Ambushed!");
        string initTag = Battle.Initiative switch
        {
            Wild3EncounterInitiative.Preemptive => RetailBattleCombatMessage(0, "Preemptive strike!") + " ",
            Wild3EncounterInitiative.Ambush => RetailBattleCombatMessage(1, "Ambushed!") + " ",
            Wild3EncounterInitiative.Surrounded => surroundedBanner + " ",
            _ => "",
        };
        _logLabel.Text = Battle.IsBuerEntranceLightEncounter
            ? RetailBattleCombatMessage(56, "Buer is frightened by the light streaming from the entrance!")
            : enemies.Count == 1
                ? $"{initTag}Encountered {enemies[0].Name} (Lv{enemies[0].Level})!"
                : $"{initTag}Encountered {enemies.Count} enemies ({enemies[0].Name}...)!";
        bool isFinalBoss = Battle.Enemies.Count > 0 && Battle.Enemies[0].Name.Contains("Beatrice", StringComparison.OrdinalIgnoreCase);
        if (_arenaSkyMat is not null)
        {
            _arenaSkyMat.SkyTopColor = isFinalBoss ? new Color(0.14f, 0.04f, 0.26f) : Battle.IsLombardiaBattle ? new Color(0.10f, 0.34f, 0.78f) : Battle.IsBossBattle ? new Color(0.28f, 0.10f, 0.24f) : new Color(0.18f, 0.36f, 0.68f);
            _arenaSkyMat.SkyHorizonColor = isFinalBoss ? new Color(0.74f, 0.16f, 0.38f) : Battle.IsLombardiaBattle ? new Color(0.62f, 0.86f, 0.98f) : Battle.IsBossBattle ? new Color(0.92f, 0.44f, 0.24f) : new Color(0.95f, 0.66f, 0.38f);
        }
        if (_arenaFloorMat is not null)
        {
            _arenaFloorMat.AlbedoColor = isFinalBoss ? new Color(0.46f, 0.24f, 0.68f) : Battle.IsLombardiaBattle ? new Color(0.78f, 0.88f, 0.96f) : Battle.IsBossBattle ? new Color(0.92f, 0.48f, 0.24f) : new Color(0.84f, 0.60f, 0.36f);
            _arenaFloorMat.EmissionEnabled = isFinalBoss;
            if (isFinalBoss)
            {
                _arenaFloorMat.Emission = new Color(0.20f, 0.04f, 0.30f);
                _arenaFloorMat.EmissionEnergyMultiplier = 0.55f;
            }
        }
        if (_arenaRingMat is not null)
        {
            _arenaRingMat.AlbedoColor = isFinalBoss ? new Color(0.88f, 0.16f, 0.42f) : Battle.IsBossBattle ? new Color(0.86f, 0.42f, 0.14f) : new Color(0.66f, 0.30f, 0.12f);
            _arenaRingMat.EmissionEnabled = isFinalBoss;
            if (isFinalBoss)
            {
                _arenaRingMat.Emission = new Color(0.85f, 0.14f, 0.38f);
                _arenaRingMat.EmissionEnergyMultiplier = 0.90f;
            }
        }
        if (_arenaMesaMat is not null)
        {
            _arenaMesaMat.AlbedoColor = isFinalBoss ? new Color(0.28f, 0.14f, 0.38f) : Battle.IsBossBattle ? new Color(0.48f, 0.22f, 0.16f) : new Color(0.56f, 0.30f, 0.18f);
        }
        if (_arenaOrbMat is not null)
        {
            _arenaOrbMat.AlbedoColor = isFinalBoss ? new Color(0.14f, 0.05f, 0.26f) : Battle.IsBossBattle ? new Color(1.0f, 0.46f, 0.20f) : new Color(1.0f, 0.92f, 0.56f);
            _arenaOrbMat.Emission = isFinalBoss ? new Color(0.32f, 0.10f, 0.48f) : Battle.IsBossBattle ? new Color(1.0f, 0.38f, 0.14f) : new Color(1.0f, 0.86f, 0.44f);
        }
        if (_arenaOrbHaloMat is not null)
        {
            _arenaOrbHaloMat.AlbedoColor = isFinalBoss ? new Color(0.95f, 0.28f, 0.68f, 0.85f) : Battle.IsBossBattle ? new Color(1.0f, 0.58f, 0.22f, 0.55f) : new Color(1.0f, 0.86f, 0.44f, 0.42f);
            _arenaOrbHaloMat.Emission = isFinalBoss ? new Color(0.98f, 0.24f, 0.62f) : Battle.IsBossBattle ? new Color(1.0f, 0.48f, 0.16f) : new Color(1.0f, 0.80f, 0.36f);
        }
        if (Battle.IsBossBattle && Battle.Enemies.Count > 0 && _skillBannerPanel is not null && _skillBannerLabel is not null)
        {
            Wild3Enemy boss = Battle.Enemies[0];
            string label = boss.Name.Contains("Beatrice", StringComparison.OrdinalIgnoreCase)
                ? $"* FINAL BOSS: {boss.Name.ToUpperInvariant()} (Lv{boss.Level}) *"
                : $"* BOSS BATTLE: {boss.Name.ToUpperInvariant()} (Lv{boss.Level}) *";
            _skillBannerLabel.Text = label;
            _skillBannerLabel.Modulate = new Color(1f, 0.86f, 0.34f);
            _skillBannerPanel.Visible = true;
            _damagePopupTimer = 1.6f;
            _actionCamEye = new Vector3(-16f, 12f, PartyRing + 21.5f);
            _actionCamLook = new Vector3(0f, 6f, EnemyLine);
            _actionCamTimer = 0.9f;
        }
        else if (Battle.Initiative != Wild3EncounterInitiative.Normal && _skillBannerPanel is not null && _skillBannerLabel is not null)
        {
            bool pre = Battle.Initiative == Wild3EncounterInitiative.Preemptive;
            _skillBannerLabel.Text = pre
                ? $"* {RetailBattleCombatMessage(0, "Preemptive strike!")} *"
                : Battle.Initiative == Wild3EncounterInitiative.Surrounded
                    ? $"* {surroundedBanner} *"
                    : $"* {RetailBattleCombatMessage(1, "Ambushed!")} *";
            _skillBannerLabel.Modulate = pre ? new Color(0.32f, 0.96f, 0.52f) : new Color(1.0f, 0.36f, 0.30f);
            _skillBannerPanel.Visible = true;
            _damagePopupTimer = 1.6f;
        }
        RefreshView();
        RefreshInteractiveUi();
    }

    public void SelectCommand(int index)
    {
        if (_commandLabels.Length == 0) return;
        _selectedCommand = ((index % _commandLabels.Length) + _commandLabels.Length) % _commandLabels.Length;
        HighlightCommands();
    }

    public void CycleTarget(int delta)
    {
        if (Battle is not { Enemies.Count: > 0 } battle) return;
        int n = battle.Enemies.Count;
        for (int step = 1; step <= n; step++)
        {
            int next = ((_selectedEnemy + delta * step) % n + n) % n;
            if (battle.Enemies[next].Alive) { _selectedEnemy = next; RefreshView(); return; }
        }
    }

    private void EnsureLivingTarget()
    {
        if (Battle is not { Enemies.Count: > 0 } battle) return;
        if (_selectedEnemy >= 0 && _selectedEnemy < battle.Enemies.Count && battle.Enemies[_selectedEnemy].Alive) return;
        for (int i = 0; i < battle.Enemies.Count; i++)
            if (battle.Enemies[i].Alive) { _selectedEnemy = i; return; }
    }

    private int FirstLivingEnemyIndex()
    {
        if (Battle is not { } battle) return -1;
        for (int i = 0; i < battle.Enemies.Count; i++)
            if (battle.Enemies[i].Alive) return i;
        return -1;
    }

    private string FormatVictoryText(string actionText)
    {
        if (Battle is not { } battle) return actionText;
        int victoryTrack = _content.World.ResolveVictoryBgm();
        if (victoryTrack >= 0)
            PlayBgmTrack(victoryTrack, updateCombatTrack: false);
        else if (victoryTrack == -1)
            _audio?.StopMusic();
        var lines = new List<string>
        {
            $"{actionText} VICTORY! [Grade {battle.BattleGrade}]",
            $"+{battle.LastGainedExp} EXP   +{battle.LastGainedGella} Gella (Bonus x{battle.BonusMultiplier.ToString("0.0", CultureInfo.InvariantCulture)}, Total: {_content.World.Gella})",
        };
        if (battle.LeveledUpMembers.Count > 0) lines.Add($"LEVEL UP: {string.Join(", ", battle.LeveledUpMembers)}!");
        if (battle.DroppedItems.Count > 0 && _content.Catalog is { } catalog)
        {
            var names = new List<string>(battle.DroppedItems.Count);
            foreach (int itemId in battle.DroppedItems)
                names.Add(itemId >= 0 && itemId < catalog.ItemNames.Count && catalog.ItemNames[itemId].Length > 0 ? catalog.ItemNames[itemId] : $"Item #{itemId}");
            lines.Add($"Dropped: {string.Join(", ", names)}");
        }
        return string.Join("\n", lines);
    }

    public void ConfirmCommand()
    {
        if (Battle is null) return;
        if (Battle.Outcome == Wild3BattleOutcome.Defeat && ContinueSelectedYes && Battle.RetryWithGimelCoin())
        {
            DismissEncounterShatter();
            DismissResultsWindow();
            if (_arenaSkyMat is not null)
            {
                _arenaSkyMat.SkyTopColor = Battle.IsBossBattle ? new Color(0.28f, 0.10f, 0.24f) : new Color(0.18f, 0.36f, 0.68f);
                _arenaSkyMat.SkyHorizonColor = Battle.IsBossBattle ? new Color(0.92f, 0.44f, 0.24f) : new Color(0.95f, 0.66f, 0.38f);
            }
            if (_arenaFloorMat is not null)
                _arenaFloorMat.AlbedoColor = Battle.IsBossBattle ? new Color(0.92f, 0.48f, 0.24f) : new Color(0.84f, 0.60f, 0.36f);
            _queuedCommands.Clear();
            _execQueue.Clear();
            _inertiaResumeSteps.Clear();
            _inertiaCancelMember = -1;
            _execCurrent = null;
            _execImpactApplied = false;
            _battleResetThisRound = false;
            _chronosStartedThisRound = false;
            _uiMode = BattleUiMode.CrossWheel;
            _crossLevel = 0;
            _crossDir = 0;
            _crossCell = 0;
            _activeMember = 0;
            for (int pi = 0; pi < _content.World.Party.Count; pi++)
                if (Battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0) { _activeMember = pi; break; }
            if (_currentBgmTrack >= 0) PlayBgmTrack(_currentBgmTrack);
            ShowDamagePopup("GIMEL COIN RETRY!", new Color(1f, 0.90f, 0.32f));
            PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
            PlayBattleUiSfx(Wild3Executable.RecoverySaveSfxId);
            _logLabel.Text = "Used Gimel Coin! Party revived for retry!";
            RefreshView();
            RefreshInteractiveUi();
            return;
        }
        if (Battle.Outcome != Wild3BattleOutcome.Ongoing)
        {
            if (Battle.Outcome == Wild3BattleOutcome.Defeat && !_handedOffToStage) _content.World.ApplyRetailGameOver();
            _handedOffToStage = true;
            BattleFinished?.Invoke(Battle.Outcome);
            return;
        }
        Wild3Battle battle = Battle;
        EnsureLivingTarget();
        Wild3PartyMember actor = _content.World.Party[_activeMember];
        if (RoundQueueMode)
        {
            int param = 0;
            Wild3BattleCommandKind kind = _selectedCommand switch
            {
                0 => actor.Bullets == 0
                    ? (actor.Fp >= 100 && battle.HasFinestArtsSkill(actor) ? Wild3BattleCommandKind.FinestArts : Wild3BattleCommandKind.UnarmedAttack)
                    : Wild3BattleCommandKind.Attack,
                1 => Wild3BattleCommandKind.Gatling,
                2 => Wild3BattleCommandKind.MediumArcana,
                3 => Wild3BattleCommandKind.Summon,
                4 => Wild3BattleCommandKind.Mystic,
                5 => Wild3BattleCommandKind.Steal,
                6 => Wild3BattleCommandKind.Reload,
                7 => Wild3BattleCommandKind.Guard,
                8 => Wild3BattleCommandKind.Escape,
                9 => Wild3BattleCommandKind.Item,
                _ => Wild3BattleCommandKind.Attack,
            };
            if (kind == Wild3BattleCommandKind.MediumArcana) param = _selectedArcanaIndex;
            else if (kind == Wild3BattleCommandKind.Summon) param = Math.Max(0, battle.SelectBestMediumSlot(_activeMember, _selectedEnemy));
            QueueActiveMemberCommand(kind, _selectedEnemy, param);
            return;
        }

        switch (_selectedCommand)
        {
            case 8:
                if (battle.IsBossBattle)
                {
                    string bossMsg = RetailBattleCombatMessage(36, "You can't escape from this battle!");
                    ShowDamagePopup("CAN'T ESCAPE!", new Color(1f, 0.45f, 0.35f));
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    _logLabel.Text = bossMsg;
                }
                else if (battle.PartyEscape(_activeMember))
                {
                    ShowDamagePopup("ESCAPED!", new Color(0.55f, 0.90f, 1f));
                    PlayBattleUiSfx(Wild3Executable.EncounterCancelSfxId);
                    _logLabel.Text = $"{actor.Name}{RetailBattleCombatMessage(14, " and company escapes!")}";
                }
                else
                {
                    string failMsg = RetailBattleCombatMessage(18, "Couldn't escape!");
                    ShowDamagePopup(failMsg, new Color(1f, 0.55f, 0.35f));
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    CounterAttack(failMsg);
                    AdvanceMember();
                }
                RefreshView();
                return;
            case 9:
                UseSmartBattleItem();
                return;
            case 6:
                battle.PartyReload(_activeMember);
                ShowDamagePopup("RELOAD!", new Color(0.55f, 0.88f, 1f));
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                CounterAttack($"{actor.Name} reloads ARM ({actor.Bullets}/{actor.MaxBullets})!");
                AdvanceMember();
                RefreshView();
                return;
            case 7:
                if ((battle.HasChargedEnemy || (actor.Hp * 10 <= actor.MaxHp * 4 && actor.Fp >= 25)) && battle.PartyFullGuard(_activeMember))
                {
                    ShowDamagePopup("FULL GUARD!", new Color(0.45f, 0.94f, 1f));
                    TriggerGuardShieldFx(_cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    CounterAttack($"{actor.Name} activates Full Guard (75% dmg reduction)!");
                }
                else
                {
                    int fpBeforeGuard = actor.Fp;
                    battle.PartyGuard(_activeMember);
                    int fpGained = actor.Fp - fpBeforeGuard;
                    ShowDamagePopup("DEFEND +RELOAD", new Color(0.55f, 0.88f, 1f));
                    TriggerGuardShieldFx(_cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                    CounterAttack(fpGained > 0 ? $"{actor.Name} guards (+{fpGained} FP)!" : $"{actor.Name} guards & reloads!");
                }
                AdvanceMember();
                RefreshView();
                return;
            case 5:
            {
                int stolenId = battle.PartySteal(_activeMember, _selectedEnemy);
                if (stolenId >= 0)
                {
                    string itemName = _content.Catalog is { } cat && stolenId < cat.ItemNames.Count && cat.ItemNames[stolenId].Length > 0
                        ? cat.ItemNames[stolenId] : $"Item #{stolenId}";
                    ShowDamagePopup($"STOLEN: {itemName}!", new Color(1f, 0.90f, 0.30f));
                    PlayBattleUiSfx(Wild3Executable.ItemGetSfxId);
                    CounterAttack($"{actor.Name} stole {itemName}!");
                }
                else
                {
                    bool empty = battle.LastStealResultCode == -2;
                    ShowDamagePopup(empty ? "NOTHING TO STEAL" : "STEAL FAILED", new Color(0.70f, 0.76f, 0.88f));
                    CounterAttack(empty ? $"Nothing left to steal!" : $"{actor.Name} failed to steal!");
                }
                AdvanceMember();
                RefreshView();
                return;
            }
            case 4:
            {
                int mysticItem = battle.SelectBestMysticItem();
                int result = mysticItem >= 0 ? battle.PartyMystic(_activeMember, mysticItem, 25) : 0;
                if (result <= 0) _logLabel.Text = $"{actor.Name} needs 25 FP and a usable Mystic item!";
                else
                {
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    if (mysticItem == Wild3ItemIds.Ambrosia) { ShowDamagePopup("MYSTIC FULL RESTORE!", new Color(0.45f, 1.0f, 0.65f)); PlayBattleSfx(0x2006); CounterAttack($"Party{RetailBattleStatEffectMessage(25, " fully reactivated!")}"); AdvanceMember(); }
                    else if (mysticItem == Wild3ItemIds.ReviveFruit) { ShowDamagePopup("MYSTIC REVIVE ALL!", new Color(1f, 0.92f, 0.35f)); PlayBattleSfx(0x2006); CounterAttack($"{actor.Name} casts Mystic Revive Fruit (+{result} total HP)!"); AdvanceMember(); }
                    else if (Wild3World.ResolveStatusCureMask(mysticItem) != Wild3Status.None || Wild3World.ResolveMysticWardGearCureMask(mysticItem) != Wild3Status.None) { ShowDamagePopup("CONDITION GREEN!", new Color(0.45f, 0.95f, 0.92f)); PlayBattleSfx(0x2006); CounterAttack($"{actor.Name} casts Mystic Remedy (cured {result} allies)!"); AdvanceMember(); }
                    else { ShowDamagePopup($"+{result} HP (MYSTIC)", new Color(0.32f, 0.95f, 0.45f)); PlayBattleSfx(0x2006); CounterAttack($"{actor.Name} casts Mystic (+{result} total party HP)!"); AdvanceMember(); }
                }
                RefreshView();
                return;
            }
            case 3:
            {
                int medSlot = battle.SelectBestMediumSlot(_activeMember, _selectedEnemy);
                int medId = medSlot >= 0 ? actor.GetMediumSlot(medSlot) : -1;
                int turn = battle.Turn;
                int sumDmg = battle.PartySummonGuardian(_activeMember, medSlot);
                string gName = _content.Catalog is { } cat && medId >= 0 && medId < cat.GuardianNames.Count
                    ? cat.GuardianNames[medId] : "Guardian";
                if (battle.Turn == turn)
                {
                    if (battle.LastSummonInsufficientMtc)
                    {
                        _logLabel.Text = RetailBattleCombatMessage(23, "Insufficient MTC!");
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    }
                    else
                    {
                        _logLabel.Text = $"{actor.Name} needs at least 1 FP and an equipped Guardian Medium!";
                    }
                }
                else
                {
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                    if (battle.LastSummonHealedParty)
                    {
                        ShowDamagePopup($"+{sumDmg} HP ({gName.ToUpperInvariant()})", new Color(0.32f, 0.95f, 0.45f));
                        TriggerGuardianSummonFx(gName, medId, 0);
                        PlayBattleSfx(0x2007);
                        CounterAttack($"{actor.Name} summons {gName} (+{sumDmg} total party HP)!");
                        AdvanceMember();
                    }
                    else if (sumDmg <= 0 && battle.LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                    {
                        string affTxt = battle.LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : battle.LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100 ? "ACTIVE!" : "IMMUNE!";
                        ShowDamagePopup($"{gName.ToUpperInvariant()} {affTxt}", new Color(0.65f, 0.72f, 0.85f));
                        TriggerGuardianSummonFx(gName, medId, 0);
                        CounterAttack($"{actor.Name} summons {gName} - {affTxt}");
                        AdvanceMember();
                    }
                    else
                    {
                        string affTag = battle.LastElementalAffinity == Wild3Affinity.Weak ? " WEAK!" : battle.LastElementalAffinity == Wild3Affinity.Resist ? " RESIST" : "";
                        ShowDamagePopup($"-{sumDmg} {gName.ToUpperInvariant()}{affTag}", new Color(1f, 0.98f, 0.75f));
                        TriggerGuardianSummonFx(gName, medId, sumDmg);
                        TriggerElementalSheetFx(Wild3Catalog.GuardianElement(medId), isHeal: false, _selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count ? _enemyMeshes3D[_selectedEnemy].Position : new Vector3(0f, 0f, EnemyLine));
                        PlayBattleSfx(0x2007);
                        string sumLog = $"{actor.Name} summons {gName} for {sumDmg}{affTag}!";
                        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText(sumLog);
                        else { EnsureLivingTarget(); CounterAttack(sumLog); AdvanceMember(); }
                    }
                }
                RefreshView();
                return;
            }
            case 2:
            {
                if (actor.EquippedMediumId < 0 && actor.MediumSlot1 < 0 && actor.MediumSlot2 < 0)
                {
                    _logLabel.Text = $"{actor.Name} has no Guardian Medium equipped for Arcana!";
                    RefreshView();
                    return;
                }
                IReadOnlyList<Wild3ArcanaSpell> spells = GetActiveMemberArcana();
                if (spells.Count > 0)
                {
                    Wild3ArcanaSpell spell = spells[Math.Clamp(_selectedArcanaIndex, 0, spells.Count - 1)];
                    bool useExt = !spell.TargetsAlly && !spell.TargetsAllEnemies && spell.Kind != Wild3ArcanaKind.Reset && battle.LivingEnemyCount >= 2 && actor.Fp >= 50;
                    Wild3ArcanaOutcome res = battle.ExecuteArcanaSpell(_activeMember, spell, _selectedEnemy, extension: useExt);
                    if (!res.Succeeded)
                    {
                        _logLabel.Text = res.Summary;
                    }
                    else
                    {
                        Color popCol = res.IsHeal
                            ? new Color(0.32f, 0.95f, 0.48f)
                            : battle.LastElementalAffinity == Wild3Affinity.Weak
                                ? new Color(1f, 0.90f, 0.28f)
                                : new Color(0.45f, 0.85f, 1f);
                        string popText = res.IsHeal
                            ? (res.Magnitude > 0 ? $"+{res.Magnitude} {spell.Name.ToUpperInvariant()}" : spell.Name.ToUpperInvariant())
                            : (res.Magnitude > 0 ? $"-{res.Magnitude} {spell.Name.ToUpperInvariant()}" : spell.Name.ToUpperInvariant());
                        ShowDamagePopup(popText, popCol);
                        if (useExt) PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                        int immediateArcId = Wild3Catalog.ArcanaActionId(spell.Kind);
                        PlayActionSfx(immediateArcId, fallbackBattleSfx: 0x2006);
                        Vector3 immediateVfxPos = res.IsHeal && _activeMember < _cfPartyPos.Length
                            ? _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]
                            : (_selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count ? _enemyMeshes3D[_selectedEnemy].Position : new Vector3(0f, 0f, EnemyLine));
                        TriggerRetailActionVfx(immediateArcId, immediateVfxPos);
                        TriggerElementalSheetFx(spell.Element, res.IsHeal, immediateVfxPos);
                        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText(res.Summary);
                        else { EnsureLivingTarget(); CounterAttack(res.Summary); AdvanceMember(); }
                    }
                    RefreshView();
                    return;
                }
                bool useExtension = battle.LivingEnemyCount >= 2 && actor.Fp >= 50;
                int arcDmg = useExtension
                    ? battle.PartyExtension(_activeMember, 50)
                    : battle.PartyArcana(_activeMember, _selectedEnemy, 25);
                if (arcDmg <= 0 && battle.LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                {
                    string affTxt = battle.LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : battle.LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100 ? "ACTIVE!" : "IMMUNE!";
                    ShowDamagePopup(affTxt, new Color(0.65f, 0.72f, 0.85f));
                    if (useExtension) PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                    CounterAttack($"{actor.Name}'s Arcana was {affTxt}");
                    AdvanceMember();
                }
                else if (arcDmg <= 0) _logLabel.Text = $"{actor.Name} needs 25 FP for Arcana (has {actor.Fp} FP)!";
                else
                {
                    string affTag = battle.LastElementalAffinity == Wild3Affinity.Weak ? " WEAK!" : battle.LastElementalAffinity == Wild3Affinity.Resist ? " RESIST" : "";
                    string tag = useExtension ? "EXTENSION" : "ARCANA";
                    Color popCol = battle.LastElementalAffinity == Wild3Affinity.Weak ? new Color(1f, 0.90f, 0.28f) : (useExtension ? new Color(0.42f, 0.96f, 0.92f) : new Color(0.45f, 0.85f, 1f));
                    ShowDamagePopup($"-{arcDmg} {tag}{affTag}", popCol);
                    if (useExtension) PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                    string verb = useExtension ? $"{actor.Name} casts Extension Arcana across all foes for {arcDmg}{affTag}!" : $"{actor.Name} casts Arcana for {arcDmg}{affTag}!";
                    if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText(verb);
                    else { EnsureLivingTarget(); CounterAttack(verb); AdvanceMember(); }
                }
                RefreshView();
                return;
            }
            case 1:
            {
                int gatDmg = battle.PartyGatling(_activeMember, _selectedEnemy, 25);
                if (gatDmg <= 0) _logLabel.Text = $"{actor.Name} needs 25 FP and loaded bullets for Gatling!";
                else
                {
                    ShowDamagePopup($"-{gatDmg} GATLING!", new Color(1f, 0.80f, 0.22f));
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                    if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText($"{actor.Name} unleashes Gatling for {gatDmg}!");
                    else { EnsureLivingTarget(); CounterAttack($"{actor.Name} unleashes Gatling for {gatDmg}!"); AdvanceMember(); }
                }
                RefreshView();
                return;
            }
            default:
            {
                if (actor.Bullets <= 0)
                {
                    if (actor.Fp >= 100 && battle.HasFinestArtsSkill(actor))
                    {
                        int faDmg = battle.PartyFinestArts(_activeMember, _selectedEnemy);
                        ShowDamagePopup($"-{faDmg} FINEST ARTS!", new Color(1f, 0.96f, 0.55f));
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayBattleCoreSfx(Wild3Battle.ResolveMeleeHitSfxId(_meleeHitSfxCounter++));
                        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText($"{actor.Name} unleashes FINEST ARTS for {faDmg}!");
                        else { EnsureLivingTarget(); CounterAttack($"{actor.Name} unleashes FINEST ARTS for {faDmg}!"); AdvanceMember(); }
                        RefreshView();
                        return;
                    }
                    if (_content.World.AutoReload)
                    {
                        battle.PartyReload(_activeMember);
                        ShowDamagePopup("AUTO-RELOAD!", new Color(0.55f, 0.88f, 1f));
                        PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                        CounterAttack($"{actor.Name} auto-reloads ARM ({actor.Bullets}/{actor.MaxBullets})!");
                        AdvanceMember();
                        RefreshView();
                        return;
                    }
                    _logLabel.Text = $"{actor.Name}'s ARM is empty! Choose Reload!";
                    RefreshView();
                    return;
                }
                int dmg = battle.PartyAttack(_activeMember, _selectedEnemy);
                if (dmg <= 0)
                {
                    string stMsg = actor.Status.HasFlag(Wild3Status.Sleep) ? "ASLEEP!" : actor.Status.HasFlag(Wild3Status.Paralysis) ? "PARALYZED!" : "CONFUSED!";
                    ShowDamagePopup(stMsg, new Color(0.75f, 0.55f, 0.95f));
                    CounterAttack($"{actor.Name} cannot act ({stMsg})");
                    AdvanceMember();
                }
                else
                {
                    string crit = battle.LastAttackCritical ? " CRITICAL!" : "";
                    ShowDamagePopup($"-{dmg}{crit}", battle.LastAttackCritical ? new Color(1f, 0.90f, 0.25f) : new Color(1f, 0.42f, 0.30f));
                    PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                    if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText($"{actor.Name} shoots for {dmg}!{crit}");
                    else { EnsureLivingTarget(); CounterAttack($"{actor.Name} shoots for {dmg}!{crit}"); AdvanceMember(); }
                }
                RefreshView();
                return;
            }
        }
    }

    private void CounterAttack(string prefix)
    {
        if (Battle is not { } battle) return;
        int attacker = FirstLivingEnemyIndex();
        if (attacker < 0) { _logLabel.Text = prefix; return; }
        int prevActiveHp = _content is not null && _activeMember >= 0 && _activeMember < _content.World.Party.Count ? _content.World.Party[_activeMember].Hp : 0;
        int retDmg = battle.EnemyTakeTurn(attacker, _activeMember);
        if (attacker < _enemyAnimClip.Count && battle.Enemies[attacker].Alive)
            StartEnemyActionAnim(attacker, battle.LastEnemyActionAnimId, 0.55f);
        if (retDmg > 0 && !battle.LastAttackEvaded && _content is not null && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
        {
            int hIdx = DrifterMeshIndex(_content.World.Party[_activeMember]);
            if (battle.LastEnemyActionId < 0 || !PlayActionSfx(battle.LastEnemyActionId, fallbackBattleSfx: -1))
                PlayMonsterSfx(battle.Enemies[attacker].MonsterId, slot: 0, fallbackBattleSfx: 2);
            if (battle.IsHorsebackBattle && prevActiveHp > 0 && _content.World.Party[_activeMember].Hp <= 0
                && (battle.LastEnemyActionId < 0 || battle.GetActionRecord(battle.LastEnemyActionId) is { Kind: 0 }))
                PlayBattleCoreSfx(Wild3Battle.RetailHorsebackDrifterKoSfxId);
            if (battle.LastEnemyActionId >= 0)
                TriggerRetailActionVfx(battle.LastEnemyActionId, _cfPartyPos[Math.Clamp(hIdx, 0, 3)]);
            if (_drifterClipTimer[hIdx] > 0.05f)
            {
                _drifterQueuedClip[hIdx] = Wild3DrifterBattleClip.Hurt;
            }
            else
            {
                _drifterClip[hIdx] = Wild3DrifterBattleClip.Hurt;
                _drifterClipDuration[hIdx] = 0.50f;
                _drifterClipTimer[hIdx] = 0.50f;
            }
        }
        int poisonDmg = battle.ApplyEndOfTurnStatus(_activeMember);
        string poisonText = poisonDmg > 0 ? $" (Poison -{poisonDmg})" : "";
        if (battle.Outcome == Wild3BattleOutcome.Defeat)
        {
            PlayBgmTrack(Wild3BgmArchive.DefeatTrack, updateCombatTrack: false);
            int coins = _content?.World.GetItemCount(Wild3ItemIds.GimelCoin) ?? 0;
            _logLabel.Text = coins > 0 ? $"DEFEAT! Press Circle to retry with Gimel Coin ({coins} left)." : "DEFEAT! Press Circle to exit.";
        }
        else if (battle.LastExploderDetonated)
        {
            PlayBattleCoreSfx(Wild3Battle.RetailExploderDetonateSfxId);
            ShowDamagePopup($"EXPLODER -{battle.LastExploderBlastDamage}!", new Color(1.0f, 0.45f, 0.20f));
            _logLabel.Text = $"{prefix} {battle.Enemies[attacker].Name}{RetailBattleCombatMessage(10, "'s fighting fury explodes!")} (-{battle.LastExploderBlastDamage}){poisonText}";
        }
        else if (battle.LastAttackBlocked)
        {
            ShowDamagePopup("ARCANA BLOCKER!", new Color(0.45f, 0.94f, 1.0f));
            string blocker = _activeMember < battle.World.Party.Count ? battle.World.Party[_activeMember].Name : "Drifter";
            _logLabel.Text = $"{prefix} {blocker} blocked {battle.Enemies[attacker].Name}'s magic with Arcana Blocker!{poisonText}";
        }
        else if (battle.LastAttackEvaded)
        {
            ShowDamagePopup("MISS!", new Color(0.55f, 0.90f, 1.0f));
            string dodger = _activeMember < battle.World.Party.Count ? battle.World.Party[_activeMember].Name : "Drifter";
            _logLabel.Text = $"{prefix} {dodger} evaded {battle.Enemies[attacker].Name}'s attack!{poisonText}";
        }
        else if (battle.LastReflectedDamage > 0)
        {
            PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
            ShowDamagePopup($"REFLECT -{battle.LastReflectedDamage}!", new Color(0.45f, 0.94f, 1.0f));
            _logLabel.Text = $"{prefix}  {battle.Enemies[attacker].Name}'s magic bounced back for {battle.LastReflectedDamage}!";
        }
        else if (retDmg == 0 && battle.LastDistortionBarrierAbsorbed > 0)
        {
            PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
            ShowDamagePopup("DISTORTION!", new Color(0.55f, 0.86f, 1.0f));
            _logLabel.Text = $"{prefix} Distortion Barrier absorbed {battle.LastDistortionBarrierAbsorbed} damage!{poisonText}";
        }
        else if (retDmg == 0 && battle.Enemies[attacker].Charged)
            _logLabel.Text = $"{prefix} {battle.Enemies[attacker].Name} gathers dark energy! (Guard or Dispel!){poisonText}";
        else
        {
            if (battle.LastDistortionBarrierAbsorbed > 0)
                PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
            string ctrText = battle.LastCounterDamage > 0 ? $" (COUNTER -{battle.LastCounterDamage}!)" : "";
            if (battle.LastCounterDamage > 0) ShowDamagePopup($"COUNTER -{battle.LastCounterDamage}!", new Color(1.0f, 0.86f, 0.30f));
            _logLabel.Text = $"{prefix} {battle.Enemies[attacker].Name} hits for {retDmg}!{ctrText}{poisonText}";
        }
    }

    private void AdvanceMember()
    {
        int count = _content.World.Party.Count;
        if (count <= 0) return;
        for (int i = 1; i <= count; i++)
        {
            int next = (_activeMember + i) % count;
            if (_content.World.Party[next].Hp > 0 && (Battle is null || Battle.IsPartyMemberOnField(next))) { _activeMember = next; _selectedArcanaIndex = 0; return; }
        }
    }

    public void ConfigureArenaTheme(string stageName, bool inOverworld, int stageSlice = -1, Vector3? focusPos = null)
    {
        bool isDungeon = !inOverworld && !stageName.StartsWith("t", StringComparison.OrdinalIgnoreCase);
        if (_retailArenaNode is not null && GodotObject.IsInstanceValid(_retailArenaNode))
        {
            _retailArenaNode.QueueFree();
            _retailArenaNode = null;
        }
        RetailArenaSlice = -1;
        // For Filgaia Overworld encounters (which do not use BTL/BTLDMED.BIN dungeon halls),
        // stream the local 3x3 Planet Filgaia 3D terrain patch directly from STG/STGOUT.BIN.
        if (inOverworld && _arenaSubViewport is not null
            && _content?.BuildRetailOverworldTerrainMesh(focusPos) is { } arenaMesh)
        {
            Aabb b = arenaMesh.GetAabb();
            float spanXZ = MathF.Max(b.Size.X, b.Size.Z);
            float sc = Math.Clamp(112f / MathF.Max(140f, spanXZ), 0.10f, 0.30f);
            Vector3 center = b.GetCenter();
            var nearFloorYs = new List<float>();
            var floorYs = new List<float>();
            for (int s = 0; s < arenaMesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arrays = arenaMesh.SurfaceGetArrays(s);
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
            var root = new Node3D { Name = "RetailOverworldArena_s0" };
            root.AddChild(new MeshInstance3D
            {
                Name = "RetailArenaMesh",
                Mesh = arenaMesh,
                Scale = new Vector3(sc, sc, sc),
                Position = new Vector3(-center.X * sc, -floorY * sc - 0.55f, -center.Z * sc),
            });
            _arenaSubViewport.AddChild(root);
            _retailArenaNode = root;
            HasRetailArenaGeometry = true;
            RetailArenaSlice = 0;
        }
        if (_arenaSkyMat is not null)
        {
            if (isDungeon)
            {
                _arenaSkyMat.SkyTopColor = new Color(0.06f, 0.08f, 0.16f);
                _arenaSkyMat.SkyHorizonColor = new Color(0.32f, 0.22f, 0.16f);
                _arenaSkyMat.GroundHorizonColor = new Color(0.22f, 0.16f, 0.12f);
                _arenaSkyMat.GroundBottomColor = new Color(0.10f, 0.08f, 0.07f);
            }
            else
            {
                _arenaSkyMat.SkyTopColor = new Color(0.18f, 0.36f, 0.68f);
                _arenaSkyMat.SkyHorizonColor = new Color(0.95f, 0.66f, 0.38f);
                _arenaSkyMat.GroundHorizonColor = new Color(0.82f, 0.56f, 0.32f);
                _arenaSkyMat.GroundBottomColor = new Color(0.46f, 0.30f, 0.18f);
            }
        }
        if (_arenaFloorMat is not null)
        {
            _arenaFloorMat.AlbedoColor = isDungeon
                ? new Color(0.56f, 0.46f, 0.36f)
                : new Color(0.84f, 0.60f, 0.36f);
        }
        if (_arenaSubViewport?.GetNodeOrNull<Node3D>("ArenaFloor") is { } arenaFloor)
            arenaFloor.Visible = !HasRetailArenaGeometry;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Keycode: Key.M })
        {
            _content.AudioMuted = !_content.AudioMuted;
            _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
            _audio?.AdvancePresentation();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.K } && !IsExecutingRound && Battle is { Outcome: Wild3BattleOutcome.Ongoing } && !SystemWindowOpen && !BattleChestPromptOpen)
        {
            if (_uiMode == BattleUiMode.StatusSubMenu)
            {
                _uiMode = BattleUiMode.CrossWheel;
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                RefreshInteractiveUi();
            }
            else
            {
                PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                OpenStatusSubMenu();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey { Pressed: true, Keycode: Key.C })
        {
            CycleRetailCameraShot();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (Battle is null) return;
        if (IsExecutingRound)
        {
            if (_content.World.IsAutoBattleActive && @event.IsActionPressed("ps_cross"))
            {
                _content.World.AutoBattleEnabled = false;
                _logLabel.Text = RetailAutoBattleHelp(1, "Cancel Auto Battle setting.");
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_triangle"))
            {
                TryInertiaCancelNextPartyStep();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (SystemWindowInput(@event)) { GetViewport().SetInputAsHandled(); return; }
        if (Battle.Outcome == Wild3BattleOutcome.Ongoing && @event.IsActionPressed("ps_select"))
        {
            ToggleSystemWindow();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (Battle.Outcome != Wild3BattleOutcome.Ongoing)
        {
            if (Battle.Outcome == Wild3BattleOutcome.Victory && BattleChestPromptOpen)
            {
                if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
                {
                    _battleChestSelectedOpen = true;
                    UpdateBattleChestCursorVisuals();
                    PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
                {
                    _battleChestSelectedOpen = false;
                    UpdateBattleChestCursorVisuals();
                    PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
                {
                    ResolveInteractiveBattleChest(_battleChestSelectedOpen);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_cross"))
                {
                    ResolveInteractiveBattleChest(false);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                return;
            }
            if (Battle.Outcome == Wild3BattleOutcome.Victory && _resultsPage == 1
                && (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_cross") || @event.IsActionPressed("ps_start")))
            {
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                ShowResultsPage(2);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (Battle.Outcome == Wild3BattleOutcome.Defeat)
            {
                if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
                {
                    SelectContinueChoice(true);
                    PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
                {
                    SelectContinueChoice(false);
                    PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (@event.IsActionPressed("ps_cross"))
                {
                    SelectContinueChoice(false);
                    PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                    if (!_handedOffToStage) _content.World.ApplyRetailGameOver();
                    _handedOffToStage = true;
                    BattleFinished?.Invoke(Wild3BattleOutcome.Defeat);
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start")
                || (Battle.Outcome == Wild3BattleOutcome.Victory && @event.IsActionPressed("ps_cross")))
            {
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                ConfirmCommand();
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (_uiMode == BattleUiMode.AllyTargetSelect)
        {
            int pCount = Math.Max(1, _content.World.Party.Count);
            if ((@event.IsActionPressed("ps_l1") || @event.IsActionPressed("ps_r1")) && CanCrossTargetEnemyInAllySelect())
            {
                _allyTargetSideEnemies = !_allyTargetSideEnemies;
                if (_allyTargetSideEnemies) EnsureLivingTarget();
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
            {
                if (_allyTargetSideEnemies) CycleTarget(-1);
                else _selectedAlly = (_selectedAlly - 1 + pCount) % pCount;
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
            {
                if (_allyTargetSideEnemies) CycleTarget(1);
                else _selectedAlly = (_selectedAlly + 1) % pCount;
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_cross"))
            {
                _allyTargetSideEnemies = false;
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                if (_targetReturnMode == BattleUiMode.ItemSubMenu) OpenItemSubMenu();
                else if (_targetReturnMode == BattleUiMode.ElementSelectSubMenu) OpenArcanaElementSubMenu(_elementPendingKind, _elementPendingSpellIndex, _elementPendingNeedsEnemy, _elementPendingNeedsAlly, _elementReturnMode);
                else if (_targetReturnMode == BattleUiMode.ArcanaSubMenu && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    OpenArcanaSubMenu(_content.World.Party[_activeMember]);
                else { _uiMode = BattleUiMode.CrossWheel; RefreshInteractiveUi(); }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
            {
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                Wild3Element elem = _pendingElement;
                _pendingElement = Wild3Element.None;
                int allyArg = _allyTargetSideEnemies ? -2 : _selectedAlly;
                _allyTargetSideEnemies = false;
                QueueInteractiveCommand(_pendingKind, _selectedEnemy, _pendingParam, allyArg, elem);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (_uiMode == BattleUiMode.GatlingTargetSelect)
        {
            if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
            {
                CycleTarget(-1);
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
            {
                CycleTarget(1);
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_cross"))
            {
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                if (_gatlingShotTargets.Count > 0)
                {
                    _gatlingShotTargets.RemoveAt(_gatlingShotTargets.Count - 1);
                    RefreshInteractiveUi();
                }
                else if (_activeMember >= 0 && _activeMember < _content.World.Party.Count)
                {
                    OpenForceSubMenu(_content.World.Party[_activeMember]);
                }
                else
                {
                    _uiMode = BattleUiMode.CrossWheel;
                    RefreshInteractiveUi();
                }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_square") || @event.IsActionPressed("ps_start"))
            {
                // Retail SCUS_972.03 0x002EF610[1] (icon 23) / MenuHelps[34]: "End Gatling selection."
                if (_gatlingShotTargets.Count > 0)
                {
                    int[] chosen = [.. _gatlingShotTargets];
                    _gatlingShotTargets.Clear();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    QueueInteractiveCommand(Wild3BattleCommandKind.Gatling, chosen[0], chosen.Length, gatlingTargets: chosen);
                }
                else
                {
                    _logLabel.Text = RetailMenuHelp(34, "End Gatling selection.");
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_circle"))
            {
                EnsureLivingTarget();
                _gatlingShotTargets.Add(_selectedEnemy);
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                if (_gatlingShotTargets.Count >= _gatlingMaxShots)
                {
                    int[] chosen = [.. _gatlingShotTargets];
                    _gatlingShotTargets.Clear();
                    QueueInteractiveCommand(Wild3BattleCommandKind.Gatling, chosen[0], chosen.Length, gatlingTargets: chosen);
                }
                else
                {
                    _logLabel.Text = $"Gatling shot {_gatlingShotTargets.Count}/{_gatlingMaxShots} locked on {Battle.Enemies[_selectedEnemy].Name}. [Square] {RetailMenuHelp(34, "End Gatling selection.")}";
                    RefreshInteractiveUi();
                }
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (_uiMode == BattleUiMode.TargetSelect)
        {
            if (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_up"))
            {
                CycleTarget(-1);
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_down"))
            {
                CycleTarget(1);
                PlayBattleUiSfx(Wild3Executable.BattleMenuTickSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_cross"))
            {
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                if (_targetReturnMode == BattleUiMode.ItemSubMenu) OpenItemSubMenu();
                else if (_targetReturnMode == BattleUiMode.ElementSelectSubMenu) OpenArcanaElementSubMenu(_elementPendingKind, _elementPendingSpellIndex, _elementPendingNeedsEnemy, _elementPendingNeedsAlly, _elementReturnMode);
                else if (_targetReturnMode == BattleUiMode.ArcanaSubMenu && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    OpenArcanaSubMenu(_content.World.Party[_activeMember]);
                else if (_targetReturnMode == BattleUiMode.ForceSubMenu && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    OpenForceSubMenu(_content.World.Party[_activeMember]);
                else { _uiMode = BattleUiMode.CrossWheel; RefreshInteractiveUi(); }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
            {
                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                Wild3Element elem = _pendingElement;
                _pendingElement = Wild3Element.None;
                QueueInteractiveCommand(_pendingKind, _selectedEnemy, _pendingParam, -1, elem);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (IsListSubMenuMode())
        {
            if (@event.IsActionPressed("ps_up"))
            {
                if (_subMenuItems.Count > 0) _subMenuIndex = (_subMenuIndex - 1 + _subMenuItems.Count) % _subMenuItems.Count;
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_down"))
            {
                if (_subMenuItems.Count > 0) _subMenuIndex = (_subMenuIndex + 1) % _subMenuItems.Count;
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                RefreshInteractiveUi();
                GetViewport().SetInputAsHandled();
            }
            else if (_uiMode == BattleUiMode.MediumSubMenu && (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_right")))
            {
                int delta = @event.IsActionPressed("ps_right") ? 1 : -1;
                _mediumEditSlot = (_mediumEditSlot + delta + 3) % 3;
                PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                OpenMediumSubMenu();
                GetViewport().SetInputAsHandled();
            }
            else if (_uiMode == BattleUiMode.MediumSubMenu && @event.IsActionPressed("ps_square") && _subMenuItems.Count > 0)
            {
                int targetMember = _subMenuItems[_subMenuIndex].Param;
                if (targetMember >= 0 && targetMember < _content.World.Party.Count)
                {
                    int curMed = _content.World.Party[targetMember].GetMediumSlot(_mediumEditSlot);
                    if (curMed >= 0)
                    {
                        string medName = _content.Catalog is { } mc && curMed < mc.GuardianNames.Count ? mc.GuardianNames[curMed] : $"Medium #{curMed}";
                        _content.World.EquipMediumSlot(targetMember, _mediumEditSlot, -1);
                        _logLabel.Text = $"{_content.World.Party[targetMember].Name} released {medName} (Slot {_mediumEditSlot + 1}).";
                        PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                    }
                    else
                    {
                        _logLabel.Text = RetailMenuHelp(3, "A medium has not been invoked.");
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    }
                    OpenMediumSubMenu();
                }
                GetViewport().SetInputAsHandled();
            }
            else if (_uiMode == BattleUiMode.FormationSubMenu && Battle is not { IsSandcraftBattle: true } && _subMenuItems.Count > 0
                && (@event.IsActionPressed("ps_left") || @event.IsActionPressed("ps_right") || @event.IsActionPressed("ps_square")))
            {
                int slotParam = _subMenuItems[_subMenuIndex].Param;
                if (slotParam == -1)
                {
                    _content.World.BattleManualActionOrder = !_content.World.BattleManualActionOrder;
                    _logLabel.Text = $"Battle Action Order set to {(_content.World.BattleManualActionOrder ? "Manual" : "RFX Order")}.";
                    OpenFormationSubMenu();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshView();
                }
                else if (slotParam >= 0 && slotParam < _content.World.Party.Count)
                {
                    int delta = @event.IsActionPressed("ps_left") ? -1 : 1;
                    int rank = _content.World.CycleManualActionRank(slotParam, delta);
                    _logLabel.Text = $"{_content.World.Party[slotParam].Name}: Action Order #{rank + 1} ({RetailMenuHelp(32, "Change turn order.")})";
                    OpenFormationSubMenu();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshView();
                }
                GetViewport().SetInputAsHandled();
            }
            else if (_uiMode == BattleUiMode.AutoBattleSubMenu && @event.IsActionPressed("ps_square") && _subMenuItems.Count > 0)
            {
                int slotParam = _subMenuItems[_subMenuIndex].Param;
                if (slotParam >= 0 && slotParam < _content.World.Party.Count)
                {
                    _content.World.ClearAutoBattleTactic(slotParam);
                    _logLabel.Text = $"{_content.World.Party[slotParam].Name}: {RetailAutoBattleLabel(6, "Delete")} (reset to Shoot).";
                    PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                    OpenAutoBattleSubMenu();
                }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_cross"))
            {
                PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                if (_uiMode == BattleUiMode.ElementSelectSubMenu && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                {
                    _pendingElement = Wild3Element.None;
                    if (_elementReturnMode == BattleUiMode.ExtensionArcanaSubMenu)
                        OpenExtensionArcanaSubMenu(_content.World.Party[_activeMember]);
                    else
                        OpenArcanaSubMenu(_content.World.Party[_activeMember]);
                }
                else if (_uiMode == BattleUiMode.SandcraftShellSubMenu
                    && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                {
                    OpenArcanaSubMenu(_content.World.Party[_activeMember]);
                }
                else if (_uiMode is BattleUiMode.MysticItemSubMenu or BattleUiMode.ExtensionArcanaSubMenu
                    && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                {
                    OpenForceSubMenu(_content.World.Party[_activeMember]);
                }
                else if (_uiMode == BattleUiMode.RoundConfirmSubMenu)
                {
                    _uiMode = BattleUiMode.CrossWheel;
                    UndoQueuedCommand();
                    RefreshInteractiveUi();
                }
                else
                {
                    _uiMode = BattleUiMode.CrossWheel;
                    RefreshInteractiveUi();
                }
                GetViewport().SetInputAsHandled();
            }
            else if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
            {
                if (_uiMode == BattleUiMode.MediumSubMenu && _subMenuItems.Count > 0)
                {
                    int targetMember = _subMenuItems[_subMenuIndex].Param;
                    if (targetMember <= -100)
                    {
                        int epSlot = -(targetMember + 100);
                        if (_content.World.DeleteCopiedEnemyPowers(epSlot) && epSlot < _content.World.Party.Count)
                            _logLabel.Text = $"{_content.World.Party[epSlot].Name}: Enemy Power deleted (Arcana restored).";
                    }
                    else
                    {
                        RotateBattleMediumSlot(targetMember, _mediumEditSlot);
                    }
                    OpenMediumSubMenu();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                }
                else if (_uiMode == BattleUiMode.FormationSubMenu && _subMenuItems.Count > 0)
                {
                    int targetParam = _subMenuItems[_subMenuIndex].Param;
                    if (targetParam == -1)
                    {
                        _content.World.BattleManualActionOrder = !_content.World.BattleManualActionOrder;
                        _logLabel.Text = $"Battle Action Order set to {(_content.World.BattleManualActionOrder ? "Manual" : "RFX Order")}.";
                    }
                    else if (Battle is { IsSandcraftBattle: true })
                    {
                        _content.World.CycleSandcraftStation(targetParam);
                        _logLabel.Text = $"{_content.World.Party[targetParam].Name} assigned to {_content.World.GetSandcraftStationName(targetParam)}.";
                    }
                    else if (_content.World.ToggleBackRow(targetParam))
                    {
                        _logLabel.Text = $"{_content.World.Party[targetParam].Name} moved to {(_content.World.Party[targetParam].BackRow ? "Back" : "Front")} Row.";
                    }
                    OpenFormationSubMenu();
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshView();
                }
                else if (_uiMode == BattleUiMode.AutoBattleSubMenu && _subMenuItems.Count > 0)
                {
                    int targetParam = _subMenuItems[_subMenuIndex].Param;
                    if (targetParam == -1)
                    {
                        if (_content.World.AutoBattleEnabled)
                        {
                            _content.World.AutoBattleEnabled = false;
                            _logLabel.Text = RetailAutoBattleHelp(1, "Cancel Auto Battle setting.");
                            PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                            OpenAutoBattleSubMenu();
                        }
                        else
                        {
                            if (_content.World.AutoBattleMode == Wild3AutoBattleMode.Manual)
                                _content.World.AutoBattleMode = Wild3AutoBattleMode.AllOutAttack;
                            _content.World.AutoBattleEnabled = true;
                            _logLabel.Text = RetailAutoBattleHelp(0, "Activate Auto Battle setting.");
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            _uiMode = BattleUiMode.CrossWheel;
                            TryStartAutoBattleRound();
                        }
                    }
                    else if (targetParam == -2)
                    {
                        Wild3AutoBattleMode nextMode = _content.World.CycleAutoBattleMode();
                        int helpIdx = nextMode switch
                        {
                            Wild3AutoBattleMode.AllOutAttack => 3,
                            Wild3AutoBattleMode.BalancedAttack => 4,
                            _ => 2,
                        };
                        _logLabel.Text = RetailAutoBattleHelp(helpIdx, Wild3World.AutoBattleModeName(nextMode));
                        PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                        OpenAutoBattleSubMenu();
                    }
                    else if (targetParam >= 0 && targetParam < _content.World.Party.Count)
                    {
                        Wild3AutoBattleTactic nextTactic = _content.World.CycleAutoBattleTactic(targetParam);
                        _logLabel.Text = $"{_content.World.Party[targetParam].Name} tactic: {Wild3World.AutoBattleTacticName(nextTactic)}";
                        PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                        OpenAutoBattleSubMenu();
                    }
                    RefreshView();
                }
                else if (_uiMode == BattleUiMode.RoundConfirmSubMenu && _subMenuItems.Count > 0)
                {
                    int choice = _subMenuItems[_subMenuIndex].Param;
                    if (choice == 0)
                    {
                        PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                        _uiMode = BattleUiMode.CrossWheel;
                        StartAnimatedRoundExecution();
                    }
                    else
                    {
                        PlayBattleUiSfx(Wild3Executable.UiCancelSfxId);
                        _uiMode = BattleUiMode.CrossWheel;
                        UndoQueuedCommand();
                        RefreshInteractiveUi();
                    }
                }
                else if (_uiMode == BattleUiMode.StatusSubMenu)
                {
                    _statusSubTab = (_statusSubTab + 1) % Wild3Executable.StatusSubTabLabelCount;
                    PlayBattleUiSfx(Wild3Executable.UiCursorSfxId);
                    OpenStatusSubMenu();
                }
                else if (_uiMode == BattleUiMode.SandcraftShellSubMenu && _subMenuItems.Count > 0)
                {
                    int shellIdx = _subMenuItems[_subMenuIndex].Param;
                    if (_content.World.GetSandcraftShellCount(shellIdx) <= 0)
                    {
                        _logLabel.Text = RetailBattleNotice(1, "No elements available.");
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    }
                    else
                    {
                        _content.World.SelectSandcraftShell(shellIdx);
                        QueueInteractiveCommand(Wild3BattleCommandKind.VehicleAction, _selectedEnemy, 101);
                    }
                }
                else if (_subMenuItems.Count > 0)
                {
                    SubMenuEntry entry = _subMenuItems[_subMenuIndex];
                    if (entry.Kind == Wild3BattleCommandKind.VehicleAction && Battle is { } vehBtl
                        && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    {
                        if (entry.Param == 101 && vehBtl.IsSandcraftBattle && !_content.World.HasAnySandcraftShell)
                        {
                            _logLabel.Text = RetailBattleNotice(1, "No elements available.");
                            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (!vehBtl.IsVehicleActionEnabled(_activeMember, entry.Param, out string? vDisabledReason))
                        {
                            _logLabel.Text = vDisabledReason ?? "Action unavailable.";
                            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (entry.Param == 101 && vehBtl.IsSandcraftBattle)
                        {
                            PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                            OpenSandcraftShellSubMenu();
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                    }
                    if (_uiMode == BattleUiMode.ForceSubMenu
                        && entry.Kind == Wild3BattleCommandKind.Steal
                        && Battle is { IsHorsebackBattle: true })
                    {
                        _logLabel.Text = RetailBattleNotice(6, "Melee attacks are not possible from horseback!");
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    if (_uiMode == BattleUiMode.ForceSubMenu && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    {
                        Wild3PartyMember fActor = _content.World.Party[_activeMember];
                        if (entry.Kind == Wild3BattleCommandKind.Accelerator)
                        {
                            if (fActor.Fp < 25)
                            {
                                _logLabel.Text = $"{fActor.Name} needs 25 FP for Accelerator!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            _acceleratorPending = true;
                            _uiMode = BattleUiMode.CrossWheel;
                            _crossLevel = 1;
                            _crossCell = 0;
                            _crossDir = 0;
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            _logLabel.Text = $"{fActor.Name} Accelerator: {RetailMenuHelp(23, "Perform the command selected at the start of the turn.")}";
                            RefreshInteractiveUi();
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (entry.Kind == Wild3BattleCommandKind.Mystic)
                        {
                            if (fActor.Fp < 25)
                            {
                                _logLabel.Text = $"{fActor.Name} needs 25 FP for Mystic!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            if (OpenMysticItemSubMenu())
                                PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                            else
                            {
                                _logLabel.Text = "No Mystic-compatible items available.";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            }
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (entry.Kind == Wild3BattleCommandKind.Extension)
                        {
                            if (fActor.Fp < Wild3Battle.ExtensionForceFpCost)
                            {
                                _logLabel.Text = $"{fActor.Name} needs {Wild3Battle.ExtensionForceFpCost} FP for Extension!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            if (fActor.Status.HasFlag(Wild3Status.Misery))
                            {
                                _logLabel.Text = RetailBattleNotice(2, "Heartbroken...");
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            if (Battle is { IsArcanaSealed: true })
                            {
                                _logLabel.Text = RetailBattleNotice(3, "Arcana is sealed!");
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            if (OpenExtensionArcanaSubMenu(fActor))
                                PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                            else
                            {
                                _logLabel.Text = RetailBattleNotice(0, "No mediums invoked.");
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            }
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (entry.Kind == Wild3BattleCommandKind.Summon && fActor.Mtc <= 0)
                        {
                            _logLabel.Text = RetailBattleCombatMessage(23, "Insufficient MTC!");
                            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        // SCUS_972.03 0x00223058..0x00223084: Gremlin #122 ARM Jam only blocks Gatling when Bullets > 0.
                        if (Battle is { IsArmJammed: true } && (entry.Kind is Wild3BattleCommandKind.LockOn or Wild3BattleCommandKind.FinestArts || (entry.Kind == Wild3BattleCommandKind.Gatling && fActor.Bullets > 0)))
                        {
                            _logLabel.Text = RetailBattleNotice(5, "The ARM is jammed!");
                            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        // SCUS_972.03 0x00222624..0x00222648: Horseback forbids unarmed Gatling slots; Lock On always requires bullets.
                        if ((entry.Kind == Wild3BattleCommandKind.LockOn || (entry.Kind == Wild3BattleCommandKind.Gatling && Battle is { IsHorsebackBattle: true })) && fActor.Bullets <= 0)
                        {
                            _logLabel.Text = RetailBattleNotice(9, "You need to reload!");
                            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (entry.Kind == Wild3BattleCommandKind.Gatling)
                        {
                            int dIdx = DrifterMeshIndex(fActor);
                            int fpPer = Wild3Battle.RetailGatlingFpPerBullet(dIdx, fActor.WeightLevel);
                            bool isHb = Battle is { IsHorsebackBattle: true };
                            int maxShots = Wild3Battle.RetailGatlingShotCount(fActor.Fp, fActor.Bullets, dIdx, fActor.WeightLevel, isHb);
                            if (maxShots <= 0)
                            {
                                int minFp = fActor.Bullets > 0 ? fpPer : Wild3Battle.RetailGatlingMeleeFpCost;
                                _logLabel.Text = $"{fActor.Name} needs {minFp} FP per Gatling shot!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            if (maxShots > 1 || Battle.LivingEnemyCount > 1)
                            {
                                _gatlingShotTargets.Clear();
                                _gatlingMaxShots = maxShots;
                                _uiMode = BattleUiMode.GatlingTargetSelect;
                                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                                _logLabel.Text = $"Select up to {maxShots} Gatling shots ({fpPer} FP/b). [Square] {RetailMenuHelp(34, "End Gatling selection.")}";
                                RefreshInteractiveUi();
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                        }
                    }
                    if (_uiMode == BattleUiMode.ExtensionArcanaSubMenu && Battle is { } extBtl
                        && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    {
                        IReadOnlyList<Wild3ArcanaSpell> extSpells = GetActiveMemberArcana();
                        if (entry.Param >= 0 && entry.Param < extSpells.Count)
                        {
                            Wild3ArcanaSpell sp = extSpells[entry.Param];
                            int reqFp = extBtl.ResolveExtensionArcanaCost(_activeMember, sp);
                            if (_content.World.Party[_activeMember].Fp < reqFp)
                            {
                                _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs {reqFp} FP for Extension {sp.Name}!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                        }
                    }
                    if (_uiMode == BattleUiMode.ElementSelectSubMenu)
                    {
                        Wild3Element chosenElem = Wild3World.SandcraftShellElement(entry.Param);
                        _pendingElement = chosenElem;
                        if (_elementPendingNeedsAlly && _content.World.Party.Count > 1)
                        {
                            _pendingKind = _elementPendingKind;
                            _pendingParam = _elementPendingSpellIndex;
                            _targetReturnMode = BattleUiMode.ElementSelectSubMenu;
                            _selectedAlly = ResolveDefaultAllyTarget(_elementPendingKind, _elementPendingSpellIndex);
                            _uiMode = BattleUiMode.AllyTargetSelect;
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            RefreshInteractiveUi();
                        }
                        else if (_elementPendingNeedsEnemy && Battle.LivingEnemyCount > 1)
                        {
                            _pendingKind = _elementPendingKind;
                            _pendingParam = _elementPendingSpellIndex;
                            _targetReturnMode = BattleUiMode.ElementSelectSubMenu;
                            _uiMode = BattleUiMode.TargetSelect;
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            RefreshInteractiveUi();
                        }
                        else
                        {
                            int defaultAlly = _elementPendingNeedsAlly ? ResolveDefaultAllyTarget(_elementPendingKind, _elementPendingSpellIndex) : -1;
                            _pendingElement = Wild3Element.None;
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            QueueInteractiveCommand(_elementPendingKind, _selectedEnemy, _elementPendingSpellIndex, defaultAlly, chosenElem);
                        }
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    if (_uiMode == BattleUiMode.ArcanaSubMenu && entry.Kind == Wild3BattleCommandKind.EnemyPower
                        && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
                    {
                        Wild3PartyMember epActor = _content.World.Party[_activeMember];
                        if (entry.Param == DeleteEnemyPowerSentinel)
                        {
                            // SCUS_972.03 0x001E9190..0x001E9314 & 0x001E8320: clears copied Enemy Powers as a free action and restores Arcana on the same turn.
                            epActor.ClearCopiedEnemyPowers();
                            _uiMode = BattleUiMode.CrossWheel;
                            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                            _logLabel.Text = $"{epActor.Name}'s Enemy Power cleared — command returned to Arcana.";
                            RefreshInteractiveUi();
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        if (Battle is { } epBtl)
                        {
                            Wild3ActionRecord? epRecChk = epBtl.GetActionRecord(entry.Param);
                            int epReqFp = epBtl.ResolveArcanaCost(_activeMember, epRecChk?.FpMin ?? 12);
                            if (epActor.Fp < epReqFp)
                            {
                                _logLabel.Text = $"{epActor.Name} needs {epReqFp} FP!";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                        }
                    }
                    if (_uiMode is BattleUiMode.ArcanaSubMenu or BattleUiMode.ExtensionArcanaSubMenu
                        && entry.Kind is Wild3BattleCommandKind.MediumArcana or Wild3BattleCommandKind.Extension)
                    {
                        IReadOnlyList<Wild3ArcanaSpell> chkSpells = GetActiveMemberArcana();
                        if (entry.Param >= 0 && entry.Param < chkSpells.Count
                            && chkSpells[entry.Param].Kind is Wild3ArcanaKind.Weaken or Wild3ArcanaKind.Attachment)
                        {
                            // SCUS_972.03 0x001E8658..0x001E867C & 0x001E8BD4..0x001E8CA8: disable Weaken/Attachment when caster has 0 elemental Arcana equipped.
                            if (!Battle.CanUseElementalSelectorArcana(_activeMember))
                            {
                                _logLabel.Text = RetailBattleNotice(1, "No elements available.");
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                            OpenArcanaElementSubMenu(entry.Kind, entry.Param, entry.NeedsEnemyTarget, entry.NeedsAllyTarget, _uiMode);
                            PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                    }
                    _pendingElement = Wild3Element.None;
                    if (entry.NeedsAllyTarget && (_content.World.Party.Count > 1 || entry.Kind is Wild3BattleCommandKind.MediumArcana or Wild3BattleCommandKind.Item or Wild3BattleCommandKind.EnemyPower))
                    {
                        _pendingKind = entry.Kind;
                        _pendingParam = entry.Param;
                        _targetReturnMode = _uiMode;
                        _allyTargetSideEnemies = false;
                        _selectedAlly = ResolveDefaultAllyTarget(entry.Kind, entry.Param);
                        _uiMode = BattleUiMode.AllyTargetSelect;
                        PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                        RefreshInteractiveUi();
                    }
                    else if (entry.NeedsEnemyTarget && Battle.LivingEnemyCount > 1)
                    {
                        _pendingKind = entry.Kind;
                        _pendingParam = entry.Param;
                        _targetReturnMode = _uiMode;
                        _uiMode = BattleUiMode.TargetSelect;
                        RefreshInteractiveUi();
                    }
                    else
                    {
                        int defaultAlly = entry.NeedsAllyTarget ? ResolveDefaultAllyTarget(entry.Kind, entry.Param) : -1;
                        QueueInteractiveCommand(entry.Kind, _selectedEnemy, entry.Param, defaultAlly);
                    }
                }
                else
                {
                    _uiMode = BattleUiMode.CrossWheel;
                    RefreshInteractiveUi();
                }
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (CommandCrossInput(@event)) { GetViewport().SetInputAsHandled(); return; }
        // Retail WA3 4-Way Cross Command Diamond input!
        if (@event.IsActionPressed("ps_up")) { _crossDir = 0; _selectedCommand = 0; RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_right")) { _crossDir = 1; _selectedCommand = 2; RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_down")) { _crossDir = 2; _selectedCommand = 7; RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_left")) { _crossDir = 3; _selectedCommand = 9; RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_l1")) { CycleTarget(-1); RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_r1")) { CycleTarget(1); RefreshInteractiveUi(); GetViewport().SetInputAsHandled(); }
        else if (@event.IsActionPressed("ps_l2") && _crossLevel == 1)
        {
            if (Battle.IsLombardiaBattle && Battle.LombardiaOverheatTurns > 0)
            {
                _logLabel.Text = "Lombardia is overheated and cannot act!";
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            }
            else
            {
                QueueInteractiveCommand(Wild3BattleCommandKind.Escape, 0, 0);
            }
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionPressed("ps_cross") && _queuedCommands.Count > 0)
        {
            UndoQueuedCommand();
            RefreshInteractiveUi();
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionPressed("ps_circle") || @event.IsActionPressed("ps_start"))
        {
            Wild3PartyMember actor = _content.World.Party[_activeMember];
            if (Battle.IsSandcraftBattle)
            {
                // SCUS_972.03 0x002F0680 (Sandcraft Level 1): Center Wait (25), Left Force (20), Bottom Guard (21), Top Formation (16), Right Armament (24)
                switch (_crossDir)
                {
                    case 0:
                        QueueInteractiveCommand(Wild3BattleCommandKind.Wait, 0, 0);
                        break;
                    case 1:
                        OpenForceSubMenu(actor);
                        break;
                    case 2:
                        QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                        break;
                    case 3:
                        PlayBattleUiSfx(Wild3Executable.UiWindowOpenSfxId);
                        OpenFormationSubMenu();
                        break;
                    case 4:
                        OpenArcanaSubMenu(actor);
                        break;
                }
            }
            else if (Battle.IsLombardiaBattle)
            {
                // SCUS_972.03 0x002F07C0 (Lombardia Level 1): Center Attack Arm #110 (28), Left Force (20), Bottom Defend #111 (21), Top Missile Might #114 (19), Right Dragon ARM (26)
                if (Battle.LombardiaOverheatTurns > 0)
                {
                    _logLabel.Text = "Lombardia is overheated and cannot act!";
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                }
                else
                {
                    switch (_crossDir)
                    {
                        case 0:
                        case 3:
                        {
                            int lombAction = _crossDir == 3 ? 114 : 110;
                            if (!Battle.IsVehicleActionEnabled(_activeMember, lombAction, out string? lombDisabled))
                            {
                                _logLabel.Text = lombAction == 114 && Battle.LombardiaAmmo <= 0
                                    ? RetailBattleNotice(9, "You need to reload!")
                                    : (lombDisabled ?? "Action unavailable.");
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            }
                            else if (Battle.LivingEnemyCount > 1)
                            {
                                _pendingKind = Wild3BattleCommandKind.VehicleAction;
                                _pendingParam = lombAction;
                                _targetReturnMode = BattleUiMode.CrossWheel;
                                _uiMode = BattleUiMode.TargetSelect;
                                PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                                RefreshInteractiveUi();
                            }
                            else
                            {
                                QueueInteractiveCommand(Wild3BattleCommandKind.VehicleAction, _selectedEnemy, lombAction);
                            }
                            break;
                        }
                        case 1:
                            OpenForceSubMenu(actor);
                            break;
                        case 2:
                            if (!Battle.IsVehicleActionEnabled(_activeMember, 111, out string? defDisabled))
                            {
                                _logLabel.Text = defDisabled ?? "Action unavailable.";
                                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            }
                            else
                            {
                                QueueInteractiveCommand(Wild3BattleCommandKind.VehicleAction, 0, 111);
                            }
                            break;
                        case 4:
                            OpenArcanaSubMenu(actor);
                            break;
                    }
                }
            }
            else if (_crossDir == 0)
            {
                if (Battle.IsArmJammed)
                {
                    _logLabel.Text = RetailBattleNotice(5, "The ARM is jammed!");
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                }
                else if (Battle.IsHorsebackBattle && actor.Bullets <= 0)
                {
                    _logLabel.Text = RetailBattleNotice(6, "Melee attacks are not possible from horseback!");
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                }
                else if (actor.Bullets <= 0 && actor.Fp >= 100 && Battle.HasFinestArtsSkill(actor))
                {
                    // SCUS_972.03 0x0015AA38 & 0x002127D8: #26 Finest Arts requires PS #26 (0x1A) equipped; otherwise fall through to unarmed melee Attack (#2).
                    if (Battle.LivingEnemyCount > 1)
                    {
                        _pendingKind = Wild3BattleCommandKind.FinestArts;
                        _pendingParam = 0;
                        _targetReturnMode = BattleUiMode.CrossWheel;
                        _uiMode = BattleUiMode.TargetSelect;
                        RefreshInteractiveUi();
                    }
                    else
                    {
                        QueueInteractiveCommand(Wild3BattleCommandKind.FinestArts, _selectedEnemy, 0);
                    }
                }
                else if (actor.Bullets <= 0)
                {
                    // SCUS_972.03 0x002228C0..0x00222930: On Foot at 0 bullets, Cell 0 switches to unarmed melee "Attack" (Action #2).
                    if (Battle.LivingEnemyCount > 1)
                    {
                        _pendingKind = Wild3BattleCommandKind.UnarmedAttack;
                        _pendingParam = 0;
                        _targetReturnMode = BattleUiMode.CrossWheel;
                        _uiMode = BattleUiMode.TargetSelect;
                        RefreshInteractiveUi();
                    }
                    else
                    {
                        QueueInteractiveCommand(Wild3BattleCommandKind.UnarmedAttack, _selectedEnemy, 0);
                    }
                }
                else if (Battle.LivingEnemyCount > 1)
                {
                    _pendingKind = Wild3BattleCommandKind.Attack;
                    _pendingParam = 0;
                    _targetReturnMode = BattleUiMode.CrossWheel;
                    _uiMode = BattleUiMode.TargetSelect;
                    RefreshInteractiveUi();
                }
                else
                {
                    QueueInteractiveCommand(Wild3BattleCommandKind.Attack, _selectedEnemy, 0);
                }
            }
            else if (_crossDir == 1)
            {
                OpenForceSubMenu(actor);
            }
            else if (_crossDir == 2)
            {
                QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
            }
            else if (_crossDir == 3)
            {
                OpenItemSubMenu();
            }
            else if (_crossDir == 4)
            {
                OpenArcanaSubMenu(actor);
            }
            GetViewport().SetInputAsHandled();
        }
    }

    private void OpenForceSubMenu(Wild3PartyMember actor)
    {
        if (actor.Status.HasFlag(Wild3Status.Misery))
        {
            _logLabel.Text = RetailBattleNotice(2, "Heartbroken...");
            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            return;
        }
        _subMenuItems.Clear();
        if (Battle is { } battle)
        {
            if (battle.IsSandcraftBattle)
            {
                int forceAid = battle.AvailableSandcraftForceAction(_activeMember);
                if (forceAid >= 0)
                {
                    string vName = _content.Catalog is { SkillNames: { } vSn } && forceAid < vSn.Count && vSn[forceAid].Length > 0
                        ? vSn[forceAid] : $"Vehicle Action #{forceAid}";
                    int vFp = Wild3Battle.RetailVehicleActionFpRequirement(forceAid, battle.GetActionRecord(forceAid));
                    bool needsEnemy = forceAid is 96 or 99;
                    _subMenuItems.Add(new SubMenuEntry($"{vName} [{vFp} FP]", Wild3BattleCommandKind.VehicleAction, forceAid, needsEnemy, RetailVehicleActionDescription(forceAid, vName)));
                }
                _subMenuItems.Add(new SubMenuEntry("Full Guard [25 FP]", Wild3BattleCommandKind.FullGuard, 25, false,
                    RetailMenuHelp(9, "Reduce damage received.")));
                if (!battle.IsBossBattle)
                    _subMenuItems.Add(new SubMenuEntry("Escape", Wild3BattleCommandKind.Escape, 0, false, "Attempt to flee from battle"));
            }
            else if (battle.IsLombardiaBattle)
            {
                foreach (int vAid in battle.AvailableLombardiaForceActions())
                {
                    string vName = _content.Catalog is { SkillNames: { } vSn } && vAid < vSn.Count && vSn[vAid].Length > 0
                        ? vSn[vAid] : $"Vehicle Action #{vAid}";
                    int vFp = Wild3Battle.RetailVehicleActionFpRequirement(vAid, battle.GetActionRecord(vAid));
                    string fpCostLbl = _content.Executable is { ForceAbilityMenuLabels.Count: > 2 } && _content.Executable.ForceAbilityMenuLabels[1].Length > 0 ? _content.Executable.ForceAbilityMenuLabels[1] : "FP Cost";
                    string fpAllLbl = _content.Executable is { ForceAbilityMenuLabels.Count: > 2 } && _content.Executable.ForceAbilityMenuLabels[2].Length > 0 ? _content.Executable.ForceAbilityMenuLabels[2] : "All";
                    string fpTag = vAid == 117 ? $" [{fpCostLbl}: {fpAllLbl}]" : (vFp > 0 ? $" [{vFp} FP]" : "");
                    _subMenuItems.Add(new SubMenuEntry($"{vName}{fpTag}", Wild3BattleCommandKind.VehicleAction, vAid, false, RetailVehicleActionDescription(vAid, vName)));
                }
                _subMenuItems.Add(new SubMenuEntry("Full Guard [25 FP]", Wild3BattleCommandKind.FullGuard, 25, false,
                    RetailMenuHelp(42, "Reduce damage received by defending.")));
                if (!battle.IsBossBattle)
                    _subMenuItems.Add(new SubMenuEntry("Escape", Wild3BattleCommandKind.Escape, 0, false, "Attempt to flee from battle"));
            }
            else
            {
                int drifterIdx = DrifterMeshIndex(actor);
                switch (drifterIdx)
                {
                    case 0:
                    {
                        int bestMystic = battle.SelectBestMysticItem();
                        _subMenuItems.Add(new SubMenuEntry("Mystic [25 FP]", Wild3BattleCommandKind.Mystic, bestMystic >= 0 ? bestMystic : Wild3ItemIds.HealBerry, false,
                            RetailMenuHelp(22, "Apply the effects of an item.")));
                        break;
                    }
                    case 1:
                        _subMenuItems.Add(new SubMenuEntry("Accelerator [25 FP]", Wild3BattleCommandKind.Accelerator, 25, false,
                            RetailMenuHelp(23, "Perform the command selected at the start of the turn.")));
                        break;
                    case 2:
                        _subMenuItems.Add(new SubMenuEntry($"Lock On [25 FP, {actor.Bullets}b]", Wild3BattleCommandKind.LockOn, 25, true,
                            RetailMenuHelp(24, "Doubles the power of your ARM and increases accuracy to 100%.")));
                        break;
                    case 3:
                        _subMenuItems.Add(new SubMenuEntry("Extension [25 FP]", Wild3BattleCommandKind.Extension, 0, false,
                            RetailMenuHelp(25, "Expand the Arcana effects to multiple targets.")));
                        break;
                }
                int gatFpPer = Wild3Battle.RetailGatlingFpPerBullet(drifterIdx, actor.WeightLevel);
                var (gatLoaded, gatUnarmed, gatTotalFp) = Wild3Battle.RetailGatlingShotBreakdown(actor.Fp, actor.Bullets, drifterIdx, actor.WeightLevel, battle.IsHorsebackBattle);
                int gatShots = gatLoaded + gatUnarmed;
                string gatLabel = gatShots > 0
                    ? (gatUnarmed > 0 ? $"Gatling [{gatLoaded}b+{gatUnarmed}m, {gatTotalFp} FP]" : $"Gatling [{gatShots}b, {gatTotalFp} FP]")
                    : $"Gatling [{gatFpPer} FP/b, {actor.Bullets}b]";
                _subMenuItems.Add(new SubMenuEntry(gatLabel, Wild3BattleCommandKind.Gatling, gatShots, true,
                    RetailMenuHelp(20, "Continuously perform Shoot (Attack).")));
                _subMenuItems.Add(new SubMenuEntry("Full Guard [25 FP]", Wild3BattleCommandKind.FullGuard, 25, false,
                    RetailMenuHelp(9, "Reduce damage received.")));
                // SCUS_972.03 0x00223118..0x002231A8: Force Summon requires !SystemChronosActive (0x2000), FP >= 1, and Flag[3002] != 0 on full flag arrays.
                bool summonUnlocked = _content.World.ValueCount <= Wild3World.RetailMtcUnlockedFlag || _content.World.IsMtcSystemUnlocked;
                if (actor.Fp >= 1 && !battle.SystemChronosActive && summonUnlocked)
                {
                    string summonHint = RetailMenuHelp(21, "Summon guardian. Its power is relative to current FP.");
                    for (int slot = 0; slot < 3; slot++)
                    {
                        int mId = actor.GetMediumSlot(slot);
                        if (mId < 0) continue;
                        string gName = _content.Catalog is { } cat && mId < cat.GuardianNames.Count ? cat.GuardianNames[mId] : $"Guardian #{mId}";
                        string sFpCostLbl = _content.Executable is { ForceAbilityMenuLabels.Count: > 2 } && _content.Executable.ForceAbilityMenuLabels[1].Length > 0 ? _content.Executable.ForceAbilityMenuLabels[1] : "FP Cost";
                        string sFpAllLbl = _content.Executable is { ForceAbilityMenuLabels.Count: > 2 } && _content.Executable.ForceAbilityMenuLabels[2].Length > 0 ? _content.Executable.ForceAbilityMenuLabels[2] : "All";
                        _subMenuItems.Add(new SubMenuEntry($"Summon {gName} [{sFpCostLbl}: {sFpAllLbl} | MTC {actor.Mtc}/{actor.MaxMtc}]", Wild3BattleCommandKind.Summon, slot, false,
                            actor.Mtc > 0 ? summonHint : RetailBattleCombatMessage(23, "Insufficient MTC!")));
                    }
                }
                if (actor.Bullets == 0 && actor.Fp >= 100 && battle.HasFinestArtsSkill(actor))
                {
                    string faDesc = _content.Catalog?.ResolvePersonalSkillDescription(26) ?? "";
                    _subMenuItems.Add(new SubMenuEntry("Finest Arts [100 FP]", Wild3BattleCommandKind.FinestArts, 0, true, faDesc.Length > 0 ? faDesc : "Unleash empty-clip 100 FP finisher"));
                }
                _subMenuItems.Add(new SubMenuEntry("Steal", Wild3BattleCommandKind.Steal, 0, true, "Attempt to steal an item from an enemy (+10 FP)"));
                _subMenuItems.Add(new SubMenuEntry("Reload ARM", Wild3BattleCommandKind.Reload, 0, false, $"Refill ARM chamber ({actor.Bullets}/{actor.MaxBullets})"));
                if (!battle.IsBossBattle)
                    _subMenuItems.Add(new SubMenuEntry("Escape", Wild3BattleCommandKind.Escape, 0, false, "Attempt to flee from battle"));
            }
        }
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.ForceSubMenu;
        RefreshInteractiveUi();
    }

    internal void OpenArcanaSubMenu(Wild3PartyMember actor)
    {
        _subMenuItems.Clear();
        if (Battle is { } battle)
        {
            if (battle.IsSandcraftBattle)
            {
                foreach (int vAid in battle.AvailableSandcraftArmamentActions(_activeMember))
                {
                    string vName = _content.Catalog is { SkillNames: { } vSn } && vAid < vSn.Count && vSn[vAid].Length > 0
                        ? vSn[vAid] : $"Vehicle Action #{vAid}";
                    Wild3ActionRecord? vRec = battle.GetActionRecord(vAid);
                    int vFp = Wild3Battle.RetailVehicleActionFpRequirement(vAid, vRec);
                    bool needsEnemy = vAid is 97 or 98 or 100;
                    bool needsAlly = vAid == 104;
                    string fpTag = vFp > 0 ? $" [{vFp} FP]" : "";
                    _subMenuItems.Add(new SubMenuEntry($"{vName}{fpTag}", Wild3BattleCommandKind.VehicleAction, vAid, needsEnemy, RetailVehicleActionDescription(vAid, vName), NeedsAllyTarget: needsAlly));
                }
            }
            else if (battle.IsLombardiaBattle)
            {
                foreach (int vAid in battle.AvailableLombardiaDragonArmActions())
                {
                    string vName = _content.Catalog is { SkillNames: { } vSn } && vAid < vSn.Count && vSn[vAid].Length > 0
                        ? vSn[vAid] : $"Vehicle Action #{vAid}";
                    Wild3ActionRecord? vRec = battle.GetActionRecord(vAid);
                    int vFp = Wild3Battle.RetailVehicleActionFpRequirement(vAid, vRec);
                    string fpTag = vFp > 0 ? $" [{vFp} FP]" : "";
                    _subMenuItems.Add(new SubMenuEntry($"{vName}{fpTag}", Wild3BattleCommandKind.VehicleAction, vAid, false, RetailVehicleActionDescription(vAid, vName)));
                }
            }
            else if (actor.Status.HasFlag(Wild3Status.Misery))
            {
                _logLabel.Text = RetailBattleNotice(2, "Heartbroken...");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                return;
            }
            else if (battle.IsArcanaSealed)
            {
                _logLabel.Text = actor.HasCopiedEnemyPowers
                    ? RetailBattleNotice(4, "Enemy power is sealed!")
                    : RetailBattleNotice(3, "Arcana is sealed!");
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                return;
            }
            else if (actor.HasCopiedEnemyPowers)
            {
                foreach (int epId in actor.CopiedEnemyPowerIds)
                {
                    string epName = _content.Catalog is { SkillNames: { } sn } && epId >= 0 && epId < sn.Count && sn[epId].Length > 0
                        ? sn[epId] : $"Enemy Power #{epId}";
                    Wild3ActionRecord? epRec = battle.GetActionRecord(epId);
                    // SCUS_972.03 0x001E8724..0x001E87CC: Enemy Power submenu applies #39 FP Save ((8 - rank) * FpMin / 8).
                    int fpCost = battle.ResolveArcanaCost(_activeMember, epRec?.FpMin ?? 12);
                    bool needsAlly = epRec is { TargetsSingleAlly: true };
                    bool needsTarget = epRec is null || (!epRec.Value.TargetsSelfOrAllies && !epRec.Value.TargetsAll);
                    string epDesc = _content.Executable?.ResolveActionDescription(epId) ?? "";
                    string fpReqLbl = _content.Executable is { CampItemMenuLabels.Count: > 8 } && _content.Executable.CampItemMenuLabels[8].Length > 0
                        ? _content.Executable.CampItemMenuLabels[8] : "FP Required";
                    string hint = epDesc.Length > 0 ? epDesc : $"{fpReqLbl}: {fpCost}";
                    _subMenuItems.Add(new SubMenuEntry($"{epName} [{fpCost} FP]", Wild3BattleCommandKind.EnemyPower, epId, needsTarget, hint, NeedsAllyTarget: needsAlly));
                }
                // SCUS_972.03 0x001E8840..0x001E8880 & 0x002E3608: append sentinel 9999 "Delete Enemy Power" at bottom of Enemy Power submenu.
                string delLabel = _content.Executable is { EnemyPowerLabels.Count: > 1 } && _content.Executable.EnemyPowerLabels[1].Length > 0
                    ? _content.Executable.EnemyPowerLabels[1] : "Delete Enemy Power";
                _subMenuItems.Add(new SubMenuEntry(delLabel, Wild3BattleCommandKind.EnemyPower, DeleteEnemyPowerSentinel, false,
                    RetailMenuHelp(14, "Cancel enemy powers and change command back to Arcana.")));
            }
            else
            {
                IReadOnlyList<Wild3ArcanaSpell> arcana = GetActiveMemberArcana();
                if (arcana.Count == 0)
                {
                    _logLabel.Text = RetailBattleNotice(0, "No mediums invoked.");
                    PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                    return;
                }
                for (int ai = 0; ai < arcana.Count; ai++)
                {
                    Wild3ArcanaSpell sp = arcana[ai];
                    bool needsAlly = sp.TargetsAlly && sp.Kind is not (Wild3ArcanaKind.Protect or Wild3ArcanaKind.Shield or Wild3ArcanaKind.Escape or Wild3ArcanaKind.Reset);
                    bool needsEnemy = !sp.TargetsAlly && !sp.TargetsAllEnemies && sp.Kind != Wild3ArcanaKind.Reset;
                    string desc = _content.Catalog?.ResolveArcanaDescription(sp.Kind) ?? "";
                    bool noElemLock = sp.Kind is Wild3ArcanaKind.Weaken or Wild3ArcanaKind.Attachment && !battle.CanUseElementalSelectorArcana(_activeMember);
                    string hint = noElemLock
                        ? RetailBattleNotice(1, "No elements available.")
                        : (desc.Length > 0 ? desc : $"{sp.Element} Arcana ({sp.FpCost} FP)");
                    _subMenuItems.Add(new SubMenuEntry($"{sp.Name} [{sp.FpCost} FP]", Wild3BattleCommandKind.MediumArcana, ai, needsEnemy, hint, NeedsAllyTarget: needsAlly));
                }
            }
        }
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.ArcanaSubMenu;
        RefreshInteractiveUi();
    }

    private void OpenMediumSubMenu()
    {
        _subMenuItems.Clear();
        int editSlot = Math.Clamp(_mediumEditSlot, 0, 2);
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            var slotTags = new string[3];
            int totalGears = 0;
            for (int sl = 0; sl < 3; sl++)
            {
                int mId = m.GetMediumSlot(sl);
                string gn = mId >= 0 && _content.Catalog is { } cat && mId < cat.GuardianNames.Count ? cat.GuardianNames[mId] : "-";
                if (mId >= 0) totalGears += _content.World.GetMediumAttachedGears(mId).Count;
                slotTags[sl] = sl == editSlot ? $"[*{gn}]" : $"[{gn}]";
            }
            int activeMed = m.GetMediumSlot(editSlot);
            string baseHint = activeMed >= 0
                ? RetailMenuHelp(0, "Equip Arcana and personal skill associated with the medium.")
                : RetailMenuHelp(3, "A medium has not been invoked.");
            string gearTag = totalGears > 0 ? $"  ({totalGears} Gear)" : "";
            _subMenuItems.Add(new SubMenuEntry(
                $"{m.Name}: {slotTags[0]} {slotTags[1]} {slotTags[2]}{gearTag}",
                Wild3BattleCommandKind.Guard, i, false,
                $"{baseHint}  [Lt/Rt] Slot {editSlot + 1}/3  [O] {(_content.Executable is { AnalyzeAndMediumLabels.Count: > 17 } && _content.Executable.AnalyzeAndMediumLabels[17].Length > 0 ? _content.Executable.AnalyzeAndMediumLabels[17] : "Invoke")}  [Sq] {(_content.Executable is { AnalyzeAndMediumLabels.Count: > 29 } && _content.Executable.AnalyzeAndMediumLabels[29].Length > 0 ? _content.Executable.AnalyzeAndMediumLabels[29] : "Release")}"));
        }
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            if (!m.HasCopiedEnemyPowers) continue;
            _subMenuItems.Add(new SubMenuEntry($"Delete Enemy Power ({m.Name})", Wild3BattleCommandKind.Guard, -(i + 100), false,
                RetailMenuHelp(14, "Cancel enemy powers and change command back to Arcana.")));
        }
        _subMenuIndex = Math.Clamp(_subMenuIndex, 0, Math.Max(0, _subMenuItems.Count - 1));
        _uiMode = BattleUiMode.MediumSubMenu;
        RefreshInteractiveUi();
    }

    private void RotateBattleMediumSlot(int memberIndex, int slot = 0)
    {
        if (memberIndex < 0 || memberIndex >= _content.World.Party.Count) return;
        int count = Math.Min(_content.Catalog?.GuardianNames.Count ?? 0, 12);
        if (count <= 0) return;
        int clampedSlot = Math.Clamp(slot, 0, 2);
        Wild3PartyMember m = _content.World.Party[memberIndex];
        int cur = m.GetMediumSlot(clampedSlot);
        int next = cur;
        for (int step = 1; step <= count; step++)
        {
            int cand = (cur + step) % count;
            bool heldElsewhereBySelf = false;
            for (int other = 0; other < 3; other++)
                if (other != clampedSlot && m.GetMediumSlot(other) == cand) { heldElsewhereBySelf = true; break; }
            if (!heldElsewhereBySelf) { next = cand; break; }
        }
        if (_content.World.SwapMediumSlotRetail(memberIndex, clampedSlot, next, _content.Executable?.MediumStatBonuses, _content.Executable?.PersonalSkills))
        {
            string gName = _content.Catalog!.GuardianNames[next];
            _logLabel.Text = $"{m.Name} invoked {gName} (Slot {clampedSlot + 1})!";
        }
    }

    /// <summary>Opens the retail Sandcraft 8 Elemental Shell selector (<c>SCUS_972.03 0x002E35E4..0x002E3600</c>).</summary>
    public void OpenSandcraftShellSubMenu()
    {
        _subMenuItems.Clear();
        int firstOwned = -1;
        for (int i = 0; i < Wild3Executable.SandcraftElementalShellLabelCount; i++)
        {
            string label = _content.Executable is { SandcraftElementalShellLabels.Count: > 7 } && _content.Executable.SandcraftElementalShellLabels[i].Length > 0
                ? _content.Executable.SandcraftElementalShellLabels[i]
                : $"{Wild3World.SandcraftShellElement(i)} elemental shell";
            int count = _content.World.GetSandcraftShellCount(i);
            if (firstOwned < 0 && count > 0) firstOwned = i;
            _subMenuItems.Add(new SubMenuEntry($"{label}  x{count}", Wild3BattleCommandKind.VehicleAction, i, false,
                count > 0 ? $"Load {label} into Main Cannon ({count} remaining)" : RetailBattleNotice(1, "No elements available.")));
        }
        _subMenuIndex = firstOwned >= 0 ? firstOwned : 0;
        _uiMode = BattleUiMode.SandcraftShellSubMenu;
        RefreshInteractiveUi();
    }

    /// <summary>Opens the retail in-battle Character Status view (<c>SCUS_972.03 0x002E3504..0x002E3528</c>: Parameter, Personal Skill, Arcana, ARM Specs) without losing a turn.</summary>
    public void OpenStatusSubMenu()
    {
        _subMenuItems.Clear();
        if (_activeMember >= 0 && _activeMember < _content.World.Party.Count)
        {
            Wild3PartyMember m = _content.World.Party[_activeMember];
            if (_statusSubTab == 0) // Parameter
            {
                string luckLbl = _content.Executable?.FormatLuckRating(m.Luck) ?? m.Luck.ToString().ToUpperInvariant();
                var pSub = _content.Executable?.ParameterSubtitleLabels;
                string PSub(int idx, string fb) => pSub is not null && idx < pSub.Count && pSub[idx].Length > 0 ? pSub[idx] : fb;
                _subMenuItems.Add(new SubMenuEntry($"{m.Name}  Lv{m.Level}  HP {m.Hp}/{m.MaxHp}  VIT {m.Vit}%  MTC {m.Mtc}/{m.MaxMtc}", Wild3BattleCommandKind.Guard, 0, false, "Press Circle to cycle Status tabs (Parameter / Personal Skill / Arcana / ARM Specs)"));
                _subMenuItems.Add(new SubMenuEntry($"FP {m.Fp}/100  Row: {(m.BackRow ? "BACK" : "FRONT")}  LCK {PSub(7, "(Luck)")}: {luckLbl}", Wild3BattleCommandKind.Guard, 0, false, $"LCK {PSub(7, "(Luck)")}: {luckLbl}"));
                _subMenuItems.Add(new SubMenuEntry($"ATT {m.Attack}  DEF {m.Defense}  MAG {m.SpellPower}  MGR {m.SpellDefense}", Wild3BattleCommandKind.Guard, 0, false, $"{PSub(8, "(Attack)")} / {PSub(0, "(Defense)")} / {PSub(1, "(Magic)")} / {PSub(2, "(Resistance)")}"));
                _subMenuItems.Add(new SubMenuEntry($"RFX {m.Rfx}  AIM {m.Aim}  EVA {m.Eva}  ARM {m.Bullets}/{m.MaxBullets}", Wild3BattleCommandKind.Guard, 0, false, $"{PSub(4, "(Reflex)")} / {PSub(9, "(Accuracy)")} / {PSub(3, "(Evasion)")}"));
                if (m.Status != Wild3Status.None)
                    _subMenuItems.Add(new SubMenuEntry($"Status: {m.Status}", Wild3BattleCommandKind.Guard, 0, false, "Active status conditions"));
            }
            else if (_statusSubTab == 1) // Personal Skill
            {
                List<(Wild3PersonalSkill Skill, int Rank, int RecordIndex)> learnedPs = _content.World.GetLearnedPersonalSkills(_activeMember);
                var psLbls = _content.Executable?.PersonalSkillMenuLabels;
                string psPtsLbl = psLbls is { Count: > 0 } && psLbls[0].Length > 0 ? psLbls[0] : "PS points";
                string psRemLbl = psLbls is { Count: > 6 } && psLbls[6].Length > 0 ? psLbls[6] : "Points remaining:";
                _subMenuItems.Add(new SubMenuEntry($"{m.Name} — Personal Skills ({psPtsLbl} / {psRemLbl} {m.PsPoints})", Wild3BattleCommandKind.Guard, 0, false,
                    RetailMenuHelp(1, "Assign PS points to various skills associated with the medium.")));
                if (learnedPs.Count == 0)
                {
                    _subMenuItems.Add(new SubMenuEntry("  (No Personal Skills allocated)", Wild3BattleCommandKind.Guard, 0, false,
                        RetailMenuHelp(1, "Assign PS points to various skills associated with the medium.")));
                }
                else
                {
                    foreach (var (sk, rank, recIdx) in learnedPs)
                    {
                        string psName = recIdx >= 0 && _content.Catalog is { } catPs
                            ? catPs.FormatPersonalSkillName(recIdx)
                            : sk.ToString();
                        string psDesc = recIdx >= 0 && _content.Catalog is { } catD
                            ? catD.ResolvePersonalSkillDescription(recIdx)
                            : "";
                        string hint = psDesc.Length > 0 ? psDesc : RetailMenuHelp(1, "Assign PS points to various skills associated with the medium.");
                        _subMenuItems.Add(new SubMenuEntry($"  {psName}  Lv{rank}", Wild3BattleCommandKind.Guard, 0, false, hint));
                    }
                }
            }
            else if (_statusSubTab == 2) // Arcana
            {
                if (m.HasCopiedEnemyPowers)
                {
                    string epLbl = _content.Executable is { EnemyPowerLabels.Count: > 0 } && _content.Executable.EnemyPowerLabels[0].Length > 0
                        ? _content.Executable.EnemyPowerLabels[0] : "Enemy Power";
                    _subMenuItems.Add(new SubMenuEntry($"{m.Name} — {epLbl} ({m.CopiedEnemyPowerIds.Count})", Wild3BattleCommandKind.Guard, 0, false, "Copied monster skills"));
                    foreach (int epId in m.CopiedEnemyPowerIds)
                    {
                        string epName = _content.Catalog is { SkillNames: { } sn } && epId >= 0 && epId < sn.Count && sn[epId].Length > 0 ? sn[epId] : $"Enemy Power #{epId}";
                        string epDesc = _content.Executable?.ResolveActionDescription(epId) ?? "";
                        _subMenuItems.Add(new SubMenuEntry($"  {epName}", Wild3BattleCommandKind.Guard, 0, false, epDesc.Length > 0 ? epDesc : epLbl));
                    }
                }
                else
                {
                    IReadOnlyList<Wild3ArcanaSpell> arcana = GetActiveMemberArcana();
                    _subMenuItems.Add(new SubMenuEntry($"{m.Name} — Arcana ({arcana.Count})", Wild3BattleCommandKind.Guard, 0, false, "Press Circle to cycle Status tabs"));
                    foreach (Wild3ArcanaSpell sp in arcana)
                    {
                        string aDesc = _content.Catalog?.ResolveArcanaDescription(sp.Kind) ?? "";
                        _subMenuItems.Add(new SubMenuEntry($"  {sp.Name}  [{sp.FpCost} FP, {sp.Element}]", Wild3BattleCommandKind.Guard, 0, false,
                            aDesc.Length > 0 ? aDesc : $"{sp.Element} Arcana ({sp.FpCost} FP)"));
                    }
                    if (arcana.Count == 0)
                        _subMenuItems.Add(new SubMenuEntry("  (No mediums invoked)", Wild3BattleCommandKind.Guard, 0, false, RetailBattleNotice(0, "No mediums invoked.")));
                }
            }
            else // ARM Specs
            {
                var rsArm = _content.Executable?.ResultsAndStatusLabels;
                string RsArm(int idx, string fb) => rsArm is not null && idx < rsArm.Count && rsArm[idx].Length > 0 ? rsArm[idx] : fb;
                _subMenuItems.Add(new SubMenuEntry($"{m.Name} — {RsArm(15, "ARM Specs")}: {m.ArmName} (Pwr:{m.ArmPowerRating})", Wild3BattleCommandKind.Guard, 0, false, "Press Circle to cycle Status tabs"));
                _subMenuItems.Add(new SubMenuEntry($"  {RsArm(17, "(ATT Bonus)")}: +{m.ArmPower} (SHT Lv{m.ShotLevel})  {RsArm(18, "(AIM Bonus)")}: +{m.ArmAim} (HIT Lv{m.HitLevel})", Wild3BattleCommandKind.Guard, 0, false, "ARM shot & accuracy specs"));
                _subMenuItems.Add(new SubMenuEntry($"  {RsArm(19, "(Bullets)")}: {m.Bullets}/{m.MaxBullets} (BLT Lv{m.BulletLevel})  {RsArm(20, "(Weight)")}: Lv{m.WeightLevel}  {RsArm(21, "(Critical)")}: Lv{m.CritLevel}  ({m.ArmUpgradeLevel}/15)", Wild3BattleCommandKind.Guard, 0, false, "ARM chamber, weight & critical specs"));
            }
        }
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.StatusSubMenu;
        RefreshInteractiveUi();
    }

    private void OpenFormationSubMenu()
    {
        _subMenuItems.Clear();
        bool isSandcraft = Battle is { IsSandcraftBattle: true };
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            string orderCharHint = RetailMenuHelp(31, "Change order of characters.");
            if (isSandcraft)
            {
                string station = _content.World.GetSandcraftStationName(i);
                _subMenuItems.Add(new SubMenuEntry($"{m.Name} [{station}]", Wild3BattleCommandKind.Guard, i, false, orderCharHint));
            }
            else
            {
                string row = m.BackRow ? "BACK" : "FRONT";
                string ord = _content.World.BattleManualActionOrder ? $" [#{_content.World.GetManualActionRank(i) + 1}]" : "";
                _subMenuItems.Add(new SubMenuEntry($"{m.Name} [{row}]{ord}", Wild3BattleCommandKind.Guard, i, false, orderCharHint));
            }
        }
        string orderLabel = _content.World.BattleManualActionOrder ? "Manual" : "RFX Order";
        string actionTurnLbl = _content.Executable is { FormationMenuLabels.Count: > 2 } && _content.Executable.FormationMenuLabels[2].Length > 0
            ? _content.Executable.FormationMenuLabels[2] : "Action Turn";
        _subMenuItems.Add(new SubMenuEntry($"{actionTurnLbl}: [{orderLabel}]", Wild3BattleCommandKind.Guard, -1, false,
            RetailMenuHelp(32, "Change turn order.")));
        _subMenuIndex = Math.Clamp(_subMenuIndex, 0, Math.Max(0, _subMenuItems.Count - 1));
        _uiMode = BattleUiMode.FormationSubMenu;
        RefreshInteractiveUi();
    }

    private void OpenAutoBattleSubMenu()
    {
        _subMenuItems.Clear();
        bool on = _content.World.AutoBattleEnabled;
        string toggleLabel = on
            ? RetailAutoBattleLabel(2, "Auto Battle OFF")
            : RetailAutoBattleLabel(1, "Auto Battle ON");
        string toggleHint = on
            ? RetailAutoBattleHelp(1, "Cancel Auto Battle setting.")
            : RetailAutoBattleHelp(0, "Activate Auto Battle setting.");
        _subMenuItems.Add(new SubMenuEntry(toggleLabel, Wild3BattleCommandKind.Guard, -1, false, toggleHint));

        Wild3AutoBattleMode mode = _content.World.AutoBattleMode;
        string modeLabel = mode switch
        {
            Wild3AutoBattleMode.AllOutAttack => RetailAutoBattleLabel(4, "All-out Attack"),
            Wild3AutoBattleMode.BalancedAttack => RetailAutoBattleLabel(5, "Balanced Attack"),
            _ => RetailAutoBattleLabel(3, "Manual"),
        };
        string modeHint = mode switch
        {
            Wild3AutoBattleMode.AllOutAttack => RetailAutoBattleHelp(3, "Constantly Shoot/Attack."),
            Wild3AutoBattleMode.BalancedAttack => RetailAutoBattleHelp(4, "Act according to individual character settings."),
            _ => RetailAutoBattleHelp(2, "Set to manual control."),
        };
        _subMenuItems.Add(new SubMenuEntry($"Mode: [{modeLabel}]", Wild3BattleCommandKind.Guard, -2, false, modeHint));

        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            string tName = Wild3World.AutoBattleTacticName(_content.World.GetAutoBattleTactic(i));
            string delLabel = RetailAutoBattleLabel(6, "Delete");
            _subMenuItems.Add(new SubMenuEntry($"{m.Name}: [{tName}]", Wild3BattleCommandKind.Guard, i, false,
                $"Circle: cycle tactic  |  Square: {delLabel} (reset to Shoot)"));
        }
        _subMenuIndex = Math.Clamp(_subMenuIndex, 0, Math.Max(0, _subMenuItems.Count - 1));
        _uiMode = BattleUiMode.AutoBattleSubMenu;
        RefreshInteractiveUi();
    }

    /// <summary>Plans and launches an Auto Battle round immediately when <see cref="Wild3World.IsAutoBattleActive"/> is set.</summary>
    public bool TryStartAutoBattleRound()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle || IsExecutingRound) return false;
        if (!_content.World.IsAutoBattleActive) return false;
        List<Wild3QueuedCommand> planned = battle.PlanAutoBattleRound();
        if (planned.Count == 0) return false;
        _queuedCommands.Clear();
        _queuedCommands.AddRange(planned);
        _uiMode = BattleUiMode.CrossWheel;
        _logLabel.Text = $"{RetailAutoBattleLabel(0, "Auto Battle")}: {Wild3World.AutoBattleModeName(_content.World.AutoBattleMode)} (press Cross to cancel).";
        StartAnimatedRoundExecution();
        return true;
    }

    private static readonly (int Id, string Name, bool NeedsEnemy, bool NeedsAlly, string Hint)[] RetailBattleItems =
    [
        (Wild3ItemIds.HealBerry, "Heal Berry", false, true, "Restores 300 HP"),
        (Wild3ItemIds.PotionBerry, "Potion Berry", false, true, "Restores 1000 HP"),
        (Wild3ItemIds.MegaBerry, "Mega Berry", false, true, "Restores 3000 HP"),
        (Wild3ItemIds.ReviveFruit, "Revive Fruit", false, true, "Revives a fallen ally (25% HP)"),
        (Wild3ItemIds.Nectar, "Nectar", false, true, "Restores Max HP reduced by KO"),
        (Wild3ItemIds.Ambrosia, "Ambrosia", false, true, "Full HP, revives & cures one ally"),
        (Wild3ItemIds.Antidote, "Antidote", false, true, "Cures Poison"),
        (Wild3ItemIds.Medicine, "Medicine", false, true, "Cures Disease"),
        (Wild3ItemIds.PixieDust, "Pixie Dust", false, true, "Cures Paralysis"),
        (Wild3ItemIds.Pinwheel, "Pinwheel", false, true, "Cures Confusion"),
        (Wild3ItemIds.ToyHammer, "Toy Hammer", false, true, "Cures Amnesia"),
        (Wild3ItemIds.PeppyAcorn, "Peppy Acorn", false, true, "Cures Misery"),
        (Wild3ItemIds.BreathMint, "Breath Mint", false, true, "Cures Sleep"),
        (Wild3ItemIds.SeedPowder, "Seed Powder", false, true, "Cures Glass"),
        (Wild3ItemIds.Magicleanser, "Magicleanser", false, true, "Cures Bronze"),
        (Wild3ItemIds.HolyRoot, "Holy Root", false, true, "Cures all status ailments"),
        (Wild3ItemIds.TinyFlower, "Tiny Flower", false, true, "Raises ally Luck by one level"),
        (Wild3ItemIds.MiniCarrot, "Mini Carrot", false, true, "Restores 25 FP"),
        (Wild3ItemIds.FullCarrot, "Full Carrot", false, true, "Fills FP to 100"),
        (Wild3ItemIds.LuckyCard, "Lucky Card", false, false, "Doubles EXP earned on victory"),
        (Wild3ItemIds.GellaCard, "Gella Card", false, false, "Doubles Gella earned on victory"),
        (Wild3ItemIds.TeleportOrb, "Teleport Orb", false, false, "Guaranteed escape from non-boss battles"),
        (98, "Earth Gem", true, false, "Deals Earth magic damage"),
        (99, "Water Gem", true, false, "Deals Water magic damage"),
        (100, "Fire Gem", true, false, "Deals Fire magic damage"),
        (101, "Wind Gem", true, false, "Deals Wind magic damage"),
        (102, "Thunder Gem", true, false, "Deals Thunder magic damage"),
        (103, "Ice Gem", true, false, "Deals Ice magic damage"),
        (104, "Light Gem", true, false, "Deals Light magic damage"),
        (105, "Dark Gem", true, false, "Deals Dark magic damage"),
    ];

    private int ResolveDefaultAllyTarget(Wild3BattleCommandKind kind, int param)
    {
        int fallback = Math.Clamp(_activeMember, 0, Math.Max(0, _content.World.Party.Count - 1));
        if (_content.World.Party.Count == 0) return 0;
        if (kind == Wild3BattleCommandKind.Item)
        {
            if (param == Wild3ItemIds.ReviveFruit)
            {
                for (int i = 0; i < _content.World.Party.Count; i++)
                    if (_content.World.Party[i].Hp <= 0) return i;
            }
            Wild3Status mask = Wild3World.ResolveStatusCureMask(param);
            if (mask != Wild3Status.None)
            {
                for (int i = 0; i < _content.World.Party.Count; i++)
                    if (_content.World.Party[i].Hp > 0 && (_content.World.Party[i].Status & mask) != Wild3Status.None) return i;
            }
            if (param == Wild3ItemIds.TinyFlower)
            {
                int best = fallback;
                int lowestLuck = int.MaxValue;
                for (int i = 0; i < _content.World.Party.Count; i++)
                {
                    Wild3PartyMember pm = _content.World.Party[i];
                    if (pm.Hp > 0 && (int)pm.Luck < lowestLuck) { lowestLuck = (int)pm.Luck; best = i; }
                }
                return best;
            }
            if (Wild3Battle.RetailBerryHeal(param, 0) > 0)
            {
                int best = fallback;
                float low = 2f;
                for (int i = 0; i < _content.World.Party.Count; i++)
                {
                    Wild3PartyMember pm = _content.World.Party[i];
                    if (pm.Hp > 0 && (float)pm.Hp / Math.Max(1, pm.MaxHp) < low) { low = (float)pm.Hp / Math.Max(1, pm.MaxHp); best = i; }
                }
                return best;
            }
            return fallback;
        }
        if (kind == Wild3BattleCommandKind.MediumArcana)
        {
            IReadOnlyList<Wild3ArcanaSpell> spells = GetActiveMemberArcana();
            if (param >= 0 && param < spells.Count)
            {
                Wild3ArcanaKind ak = spells[param].Kind;
                if (ak == Wild3ArcanaKind.Revive)
                {
                    for (int i = 0; i < _content.World.Party.Count; i++)
                        if (_content.World.Party[i].Hp <= 0) return i;
                }
                else if (ak == Wild3ArcanaKind.Clearance)
                {
                    for (int i = 0; i < _content.World.Party.Count; i++)
                        if (_content.World.Party[i].Hp > 0 && _content.World.Party[i].Status != Wild3Status.None) return i;
                }
                else if (ak == Wild3ArcanaKind.Heal)
                {
                    int best = fallback;
                    float low = 2f;
                    for (int i = 0; i < _content.World.Party.Count; i++)
                    {
                        Wild3PartyMember pm = _content.World.Party[i];
                        if (pm.Hp > 0 && (float)pm.Hp / Math.Max(1, pm.MaxHp) < low) { low = (float)pm.Hp / Math.Max(1, pm.MaxHp); best = i; }
                    }
                    return best;
                }
            }
        }
        return fallback;
    }

    private (string Name, string Desc) ResolveRetailBattleItemText(int itemId, string fallbackName, string fallbackHint)
    {
        string itemName = _content.Catalog is { ItemNames: { } names } && itemId >= 0 && itemId < names.Count && names[itemId].Length > 0
            ? names[itemId] : fallbackName;
        string retailDesc = _content.Catalog?.FormatItemDescription(itemId) ?? "";
        return (itemName, retailDesc.Length > 0 ? retailDesc : fallbackHint);
    }

    private IEnumerable<(int Id, string Name, bool NeedsEnemy, bool NeedsAlly, string Hint)> OrderedRetailBattleItems()
    {
        if (!_content.World.HasCustomItemOrder) return RetailBattleItems;
        int maxCount = _content.Catalog?.ItemNames.Count ?? 256;
        List<int> order = _content.World.GetSortedHeldItemIds(maxCount, _content.Executable?.ItemRecords);
        return RetailBattleItems.OrderBy(item =>
        {
            int idx = order.IndexOf(item.Id);
            return idx >= 0 ? idx : int.MaxValue;
        });
    }

    private void OpenItemSubMenu()
    {
        _subMenuItems.Clear();
        foreach (var (id, name, needsEnemy, needsAlly, hint) in OrderedRetailBattleItems())
        {
            int qty = _content.World.GetItemCount(id);
            if (qty > 0 && _content.World.IsBattleItemUsable(id, _activeMember))
            {
                (string rName, string rDesc) = ResolveRetailBattleItemText(id, name, hint);
                _subMenuItems.Add(new SubMenuEntry($"{rName} x{qty}", Wild3BattleCommandKind.Item, id, needsEnemy, rDesc, NeedsAllyTarget: needsAlly));
            }
        }
        if (_subMenuItems.Count == 0)
            _subMenuItems.Add(new SubMenuEntry(RetailBattleCombatMessage(17, "Not carrying any items!"), Wild3BattleCommandKind.Guard, 0, false, "Press Cross to go back"));
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.ItemSubMenu;
        RefreshInteractiveUi();
    }

    private static readonly (int Id, string Name, string Hint)[] RetailMysticReusableItems =
    [
        (Wild3ItemIds.Moonstone, "Moonstone", "Cures Poison on all allies (Reusable)"),
        (Wild3ItemIds.HazelSprig, "Hazel Sprig", "Cures Disease on all allies (Reusable)"),
        (Wild3ItemIds.BlueBracer, "Blue Bracer", "Cures Paralysis on all allies (Reusable)"),
        (Wild3ItemIds.ClearChime, "Clear Chime", "Cures Confusion on all allies (Reusable)"),
        (Wild3ItemIds.MemoPen, "Memo Pen", "Cures Amnesia on all allies (Reusable)"),
        (Wild3ItemIds.HeartLeaf, "Heart Leaf", "Cures Misery on all allies (Reusable)"),
        (Wild3ItemIds.AlarmClock, "Alarm Clock", "Cures Sleep on all allies (Reusable)"),
        (Wild3ItemIds.SoulFeather, "Soul Feather", "Cures Glass on all allies (Reusable)"),
        (Wild3ItemIds.HolyAnkh, "Holy Ankh", "Cures Bronze on all allies (Reusable)"),
        (Wild3ItemIds.EarthRing, "Earth Ring", "Attaches Earth to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.WaterRing, "Water Ring", "Attaches Water to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.IceRing, "Ice Ring", "Attaches Ice to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.FireRing, "Fire Ring", "Attaches Fire to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.WindRing, "Wind Ring", "Attaches Wind to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.ThunderRing, "Thunder Ring", "Attaches Thunder to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.LightRing, "Light Ring", "Attaches Light to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.DarkRing, "Dark Ring", "Attaches Dark to all allies' ARMs (Reusable)"),
        (Wild3ItemIds.ArkScepter, "Ark Scepter", "Invokes a random equipped Arcana (Reusable)"),
        (Wild3ItemIds.AndroSeal, "Andro Seal", "Deals Dark magic damage to all foes (Reusable)"),
        (Wild3ItemIds.KizimFire, "Kizim Fire", "Deals Fire magic damage to all foes (Reusable)"),
        (Wild3ItemIds.Teardrop, "Teardrop", "Fully restores HP of all allies (Reusable)"),
        (Wild3ItemIds.Bone, "Bone", "Boosts RFX & Luck of all allies (Reusable)"),
    ];

    private bool OpenMysticItemSubMenu()
    {
        var entries = new List<SubMenuEntry>();
        foreach (var (id, name, _, _, hint) in OrderedRetailBattleItems())
        {
            if (!Wild3Battle.IsMysticItem(id)) continue;
            int qty = _content.World.GetItemCount(id);
            if (qty > 0 && _content.World.IsMysticItemUsable(id, _activeMember))
            {
                (string rName, string rDesc) = ResolveRetailBattleItemText(id, name, hint);
                entries.Add(new SubMenuEntry($"{rName} x{qty}", Wild3BattleCommandKind.Mystic, id, false, $"Mystic (25 FP, All): {rDesc}"));
            }
        }
        foreach (var (id, name, hint) in RetailMysticReusableItems)
        {
            if (_content.World.GetItemCount(id) <= 0 || !_content.World.IsMysticItemUsable(id, _activeMember)) continue;
            (string rName, string rDesc) = ResolveRetailBattleItemText(id, name, hint);
            entries.Add(new SubMenuEntry($"{rName} [Reusable]", Wild3BattleCommandKind.Mystic, id, false, $"Mystic (25 FP, Reusable): {rDesc}"));
        }
        if (entries.Count == 0) return false;
        _subMenuItems.Clear();
        _subMenuItems.AddRange(entries);
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.MysticItemSubMenu;
        RefreshInteractiveUi();
        return true;
    }

    private bool OpenExtensionArcanaSubMenu(Wild3PartyMember actor)
    {
        IReadOnlyList<Wild3ArcanaSpell> arcana = GetActiveMemberArcana();
        if (arcana.Count == 0) return false;
        _subMenuItems.Clear();
        for (int ai = 0; ai < arcana.Count; ai++)
        {
            Wild3ArcanaSpell sp = arcana[ai];
            int extFp = Battle is { } btl ? btl.ResolveExtensionArcanaCost(_activeMember, sp) : (Wild3Battle.ExtensionForceFpCost + sp.FpCost);
            string scope = sp.TargetsAlly ? "All Allies" : "All Foes";
            string desc = _content.Catalog?.ResolveArcanaDescription(sp.Kind) ?? "";
            bool noElemLock = Battle is { } extChk && sp.Kind is Wild3ArcanaKind.Weaken or Wild3ArcanaKind.Attachment && !extChk.CanUseElementalSelectorArcana(_activeMember);
            string detail = noElemLock
                ? RetailBattleNotice(1, "No elements available.")
                : (desc.Length > 0 ? desc : $"{sp.Element} Arcana");
            _subMenuItems.Add(new SubMenuEntry($"{sp.Name} [{extFp} FP]", Wild3BattleCommandKind.Extension, ai, false, $"Extension ({scope}, {extFp} FP): {detail}"));
        }
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.ExtensionArcanaSubMenu;
        RefreshInteractiveUi();
        return true;
    }

    private void OpenArcanaElementSubMenu(Wild3BattleCommandKind kind, int spellIndex, bool needsEnemy, bool needsAlly, BattleUiMode returnMode)
    {
        _elementPendingKind = kind;
        _elementPendingSpellIndex = spellIndex;
        _elementPendingNeedsEnemy = needsEnemy;
        _elementPendingNeedsAlly = needsAlly;
        _elementReturnMode = returnMode;
        _subMenuItems.Clear();
        // SCUS_972.03 0x001E8460..0x001E8510 & 0x001E8E88..0x001E9090: list ONLY elements from elemental Arcana on the caster's 3 equipped Mediums.
        IReadOnlyList<string>? labels = _content.Executable?.ArcanaElementLabels;
        IReadOnlyList<Wild3Element> available = Battle is { } btl ? btl.GetAvailableArcanaElements(_activeMember) : [];
        for (int i = 0; i < available.Count; i++)
        {
            Wild3Element elem = available[i];
            int ei = Wild3Battle.RetailElementIndex(elem);
            if (ei < 0) continue;
            string label = labels is { Count: > 7 } && labels[ei].Length > 0 ? labels[ei] : $"{elem} element";
            _subMenuItems.Add(new SubMenuEntry(label, kind, ei, false, $"Choose {label} ({(needsAlly ? "imbue ally ARM" : "force enemy weakness")})"));
        }
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.ElementSelectSubMenu;
        RefreshInteractiveUi();
    }

    /// <summary>
    /// Retail mid-round Inertia Cancel (<c>SCUS_972.03 0x0015584C..0x00156AE4</c>, <c>#30 Power Cancel</c>):
    /// pauses the active round for the next pending party step, spends 25 FP (or 0 FP with <c>#30 Power Cancel</c>),
    /// and re-opens the Fight Cross for that Drifter.
    /// </summary>
    public bool TryInertiaCancelNextPartyStep()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle || !IsExecutingRound) return false;
        // SCUS_972.03 0x00155940 & 0x0015695C: Auto Battle (+9914 != 0) forbids mid-round Inertia Cancel.
        if (_content.World.IsAutoBattleActive) return false;
        var pending = new List<BattleExecStep>();
        if (_execCurrent is { } cur && !_execImpactApplied) pending.Add(cur);
        while (_execQueue.Count > 0) pending.Add(_execQueue.Dequeue());

        int cancelIdx = -1;
        for (int i = 0; i < pending.Count; i++)
        {
            BattleExecStep st = pending[i];
            // SCUS_972.03 0x00156970..0x001569DC: Guard (ActionId==3) and Accelerator (62(s1)!=0) cannot be cancelled.
            if (st.IsParty
                && st.Kind != Wild3BattleCommandKind.Guard
                && st.Kind != Wild3BattleCommandKind.Accelerator
                && !st.Accelerated
                && st.ActorIndex >= 0 && st.ActorIndex < _content.World.Party.Count
                && _content.World.Party[st.ActorIndex].Hp > 0)
            {
                cancelIdx = i;
                break;
            }
        }
        if (cancelIdx < 0)
        {
            foreach (BattleExecStep st in pending) _execQueue.Enqueue(st);
            return false;
        }
        BattleExecStep targetStep = pending[cancelIdx];
        if (!battle.PartyCancelCommand(targetStep.ActorIndex, targetStep.Kind, isAccelerated: targetStep.Accelerated))
        {
            foreach (BattleExecStep st in pending) _execQueue.Enqueue(st);
            Vector3 pPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[targetStep.ActorIndex]), 0, 3)];
            string noFp = RetailBattleCombatMessage(16, "Insufficient FP!");
            ShowProjectedPopup(noFp, new Color(1f, 0.55f, 0.35f), pPos);
            PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
            _logLabel.Text = noFp;
            return false;
        }
        pending.RemoveAt(cancelIdx);
        _inertiaResumeSteps.Clear();
        _inertiaResumeSteps.AddRange(pending);
        _execQueue.Clear();
        _execCurrent = null;
        _execImpactApplied = false;
        _inertiaCancelMember = targetStep.ActorIndex;
        _inertiaCancelReflex = targetStep.Reflex;
        _activeMember = targetStep.ActorIndex;
        _crossLevel = 1;
        _crossCell = ResolveFightCrossStartCell(_activeMember);
        _crossDir = _crossCell switch { 1 => 3, 2 => 4, 4 => 1, 3 => 2, _ => 0 };
        _uiMode = BattleUiMode.CrossWheel;
        Wild3PartyMember cActor = _content.World.Party[_activeMember];
        Vector3 cPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(cActor), 0, 3)];
        string cancelMsg = RetailBattleCombatMessage(8, "Inertia cancelled.");
        ShowProjectedPopup(cancelMsg, new Color(0.55f, 0.92f, 1.0f), cPos);
        PlayBattleCoreSfx(Wild3Battle.RetailInertiaCancelSfxId);
        _logLabel.Text = $"{cancelMsg} ({cActor.Name})";
        RefreshView();
        RefreshInteractiveUi();
        return true;
    }

    internal void QueueInteractiveCommand(Wild3BattleCommandKind kind, int targetIndex, int param, int allyTargetIndex = -1, Wild3Element elementOverride = Wild3Element.None, IReadOnlyList<int>? gatlingTargets = null)
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing }) return;
        EnsureLivingTarget();
        int target = targetIndex >= 0 ? targetIndex : _selectedEnemy;
        bool accelerated = _acceleratorPending && kind != Wild3BattleCommandKind.Accelerator;
        _acceleratorPending = false;
        if (_inertiaCancelMember >= 0 && _activeMember == _inertiaCancelMember)
        {
            Wild3PartyMember cActor = _content.World.Party[_activeMember];
            int rfx = accelerated ? 999 : (_inertiaCancelReflex > 0 ? _inertiaCancelReflex : cActor.Rfx);
            var replacement = new BattleExecStep(true, _activeMember, kind, target, param, rfx, allyTargetIndex, elementOverride, accelerated, gatlingTargets);
            var resumed = new List<BattleExecStep>(_inertiaResumeSteps) { replacement };
            resumed.Sort((a, b) => b.Reflex.CompareTo(a.Reflex));
            _inertiaResumeSteps.Clear();
            _inertiaCancelMember = -1;
            _uiMode = BattleUiMode.CrossWheel;
            _execQueue.Clear();
            foreach (BattleExecStep st in resumed) _execQueue.Enqueue(st);
            _execCurrent = null;
            _execElapsed = 0f;
            _execImpactApplied = false;
            if (_crossWheelPanel is not null) _crossWheelPanel.Visible = false;
            if (_cmdPanel is not null) _cmdPanel.Visible = false;
            _logLabel.Text = RetailBattleCombatMessage(9, "And time resumes...");
            BeginNextExecStep();
            return;
        }
        _queuedCommands.RemoveAll(c => c.MemberIndex == _activeMember);
        _queuedCommands.Add(new Wild3QueuedCommand(_activeMember, kind, target, param, allyTargetIndex, elementOverride, accelerated, gatlingTargets));
        if (_crossLevel == 1 && _activeMember >= 0 && _activeMember < _rememberedCrossCell.Length)
            _rememberedCrossCell[_activeMember] = _crossCell;

        int livingCount = 0;
        int nextUnqueued = -1;
        if (Battle is { SystemChronosActive: true } chronosBtl)
        {
            livingCount = 1;
            if (chronosBtl.SystemChronosCasterIndex >= 0 && !_queuedCommands.Exists(c => c.MemberIndex == chronosBtl.SystemChronosCasterIndex))
                nextUnqueued = chronosBtl.SystemChronosCasterIndex;
        }
        else
        {
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                if (Battle is { } btlCan ? !btlCan.CanPartyMemberAct(i) : _content.World.Party[i].Hp <= 0) continue;
                livingCount++;
                if (nextUnqueued < 0 && !_queuedCommands.Exists(c => c.MemberIndex == i))
                    nextUnqueued = i;
            }
        }
        _uiMode = BattleUiMode.CrossWheel;
        if (nextUnqueued >= 0 && _queuedCommands.Count < livingCount)
        {
            _activeMember = nextUnqueued;
            _crossLevel = 1;
            _crossCell = ResolveFightCrossStartCell(_activeMember);
            _crossDir = _crossCell switch { 1 => 3, 2 => 4, 4 => 1, 3 => 2, _ => 0 };
            _logLabel.Text = $"{_content.World.Party[_activeMember].Name}'s turn — choose a Cross Command.";
            RefreshView();
            RefreshInteractiveUi();
            return;
        }
        if (RequireRoundConfirm && _queuedCommands.Count > 0)
        {
            OpenRoundConfirmSubMenu();
            return;
        }
        StartAnimatedRoundExecution();
    }

    /// <summary>Opens the retail Battle Round Confirmation prompt (<c>SCUS_972.03 0x002E35DC..0x002E35E0</c>: Confirm / Redo).</summary>
    public void OpenRoundConfirmSubMenu()
    {
        _subMenuItems.Clear();
        string confirmLabel = _content.Executable is { RoundConfirmLabels.Count: >= 2 } && _content.Executable.RoundConfirmLabels[0].Length > 0
            ? _content.Executable.RoundConfirmLabels[0] : "Confirm";
        string redoLabel = _content.Executable is { RoundConfirmLabels.Count: >= 2 } && _content.Executable.RoundConfirmLabels[1].Length > 0
            ? _content.Executable.RoundConfirmLabels[1] : "Redo";
        var summary = new List<string>();
        foreach (Wild3QueuedCommand q in _queuedCommands)
        {
            string who = q.MemberIndex >= 0 && q.MemberIndex < _content.World.Party.Count ? _content.World.Party[q.MemberIndex].Name : $"#{q.MemberIndex}";
            summary.Add($"{who}:{q.Kind}");
        }
        string plan = summary.Count > 0 ? string.Join(", ", summary) : "Execute queued actions";
        _subMenuItems.Add(new SubMenuEntry(confirmLabel, Wild3BattleCommandKind.Guard, 0, false, $"Execute round ({plan})"));
        _subMenuItems.Add(new SubMenuEntry(redoLabel, Wild3BattleCommandKind.Guard, 1, false, "Undo last Drifter's command and re-select"));
        _subMenuIndex = 0;
        _uiMode = BattleUiMode.RoundConfirmSubMenu;
        _logLabel.Text = $"{confirmLabel} / {redoLabel}: {plan}";
        RefreshInteractiveUi();
    }

    private void StartAnimatedRoundExecution()
    {
        if (Battle is not { } battle) return;
        _chronosStartedThisRound = false;
        // SCUS_972.03 0x00248ED0: round-start scripted boss actions (F#85 Humbaba, F#91/92/93 Zeins Prepare Intercepts).
        var roundStartBossEvents = battle.ExecuteRoundStartBossMechanics();
        // SCUS_972.03 0x0014FF80 & 0x001516C8..0x001518EC: activate queued manual Guard (+0x2798 = 1) and run
        // round-start ARM reload / #51 Force Charge / #52 Life Charge for both manual Guard (1) and #31 SOS Guard (2).
        _roundStartGuardFpGained.Clear();
        foreach (Wild3RoundStartGuardEvent ge in battle.ExecuteRoundStartGuardAndCharges(_queuedCommands))
        {
            if (ge.ForceChargeFp > 0) _roundStartGuardFpGained[ge.MemberIndex] = ge.ForceChargeFp;
            if (ge.IsSosGuard && ge.MemberIndex >= 0 && ge.MemberIndex < _content.World.Party.Count)
            {
                Vector3 sgPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[ge.MemberIndex]), 0, 3)];
                if (ge.ForceChargeFp > 0) ShowProjectedPopup($"+{ge.ForceChargeFp} FP", new Color(0.55f, 0.88f, 1f), sgPos);
                if (ge.LifeChargeHeal > 0) ShowProjectedPopup($"+{ge.LifeChargeHeal} HP", new Color(0.40f, 0.95f, 0.72f), sgPos);
            }
        }
        if (roundStartBossEvents.Count > 0)
        {
            Wild3RoundStartBossEvent firstRs = roundStartBossEvents[0];
            ShowActionName(firstRs.ActionName);
            foreach (Wild3RoundStartBossEvent rs in roundStartBossEvents)
            {
                Vector3 rsPos = rs.EnemyIndex >= 0 && rs.EnemyIndex < _cfEnemyPos.Count ? _cfEnemyPos[rs.EnemyIndex] : new Vector3(0f, 0f, EnemyLine);
                if (rs.ActionId == 446) TriggerGuardShieldFx(rsPos);
                else TriggerGlowLightFx(rsPos, new Color(0.75f, 0.35f, 0.95f, 0.90f));
            }
            string rsActor = firstRs.EnemyIndex >= 0 && firstRs.EnemyIndex < battle.Enemies.Count ? battle.Enemies[firstRs.EnemyIndex].Name : "Enemy";
            _logLabel.Text = $"{rsActor}: {firstRs.ActionName}!";
        }
        // Order animated round steps directly from Wild3Battle.GetTurnOrder() so Quick/Slow, #34 SOS RFX Boost,
        // Horseback 1.25x RFX, Accelerator, and Preemptive/Ambush/Surrounded initiative match retail turn order.
        var steps = new List<BattleExecStep>();
        var queuedByMember = new Dictionary<int, Wild3QueuedCommand>();
        foreach (Wild3QueuedCommand q in _queuedCommands)
            if (q.MemberIndex >= 0 && q.MemberIndex < _content.World.Party.Count) queuedByMember[q.MemberIndex] = q;
        foreach (Wild3TurnActor actor in battle.GetTurnOrder())
        {
            if (battle.SystemChronosActive && (!actor.IsParty || actor.Index != battle.SystemChronosCasterIndex))
                continue;
            if (actor.IsParty)
            {
                if (queuedByMember.TryGetValue(actor.Index, out Wild3QueuedCommand q))
                {
                    int effRfx = q.Accelerated ? 999 : actor.Reflex;
                    steps.Add(new BattleExecStep(true, q.MemberIndex, q.Kind, q.TargetIndex, q.Param, effRfx, q.AllyTargetIndex, q.ElementOverride, q.Accelerated, q.GatlingTargets));
                    bool canReplayStep = q.Kind is Wild3BattleCommandKind.Attack or Wild3BattleCommandKind.VehicleAction;
                    if (!canReplayStep && q.Kind == Wild3BattleCommandKind.MediumArcana)
                    {
                        IReadOnlyList<Wild3ArcanaSpell> repSpells = Wild3Catalog.ResolveMemberArcana(_content.World.Party[q.MemberIndex], _content.World);
                        canReplayStep = q.Param >= 0 && q.Param < repSpells.Count
                            && repSpells[q.Param].Kind is not (Wild3ArcanaKind.Replay or Wild3ArcanaKind.Reset or Wild3ArcanaKind.Escape);
                    }
                    if (battle.IsReplaying(q.MemberIndex) && canReplayStep)
                        steps.Add(new BattleExecStep(true, q.MemberIndex, q.Kind, q.TargetIndex, q.Param, effRfx, q.AllyTargetIndex, q.ElementOverride, false, q.GatlingTargets));
                }
            }
            else
            {
                steps.Add(new BattleExecStep(false, actor.Index, Wild3BattleCommandKind.Attack, 0, 0, actor.Reflex));
            }
        }
        // SCUS_972.03 0x002EF660: Accelerated same-turn actions execute at the very start of the turn before all other actors.
        if (steps.Exists(s => s.Accelerated))
        {
            var accelFirst = new List<BattleExecStep>(steps.Count);
            foreach (BattleExecStep st in steps) if (st.Accelerated) accelFirst.Add(st);
            foreach (BattleExecStep st in steps) if (!st.Accelerated) accelFirst.Add(st);
            steps = accelFirst;
        }
        _queuedCommands.Clear();
        _execQueue.Clear();
        foreach (BattleExecStep st in steps) _execQueue.Enqueue(st);
        _execCurrent = null;
        _execElapsed = 0f;
        _execImpactApplied = false;
        if (_crossWheelPanel is not null) _crossWheelPanel.Visible = false;
        if (_cmdPanel is not null) _cmdPanel.Visible = false;
        BeginNextExecStep();
    }

    private void BeginNextExecStep()
    {
        if (Battle is not { } battle) { _execCurrent = null; _execQueue.Clear(); return; }
        while (_execQueue.Count > 0)
        {
            if (battle.Outcome != Wild3BattleOutcome.Ongoing) { _execQueue.Clear(); break; }
            BattleExecStep next = _execQueue.Dequeue();
            if (next.IsParty)
            {
                if (next.ActorIndex < 0 || next.ActorIndex >= _content.World.Party.Count || _content.World.Party[next.ActorIndex].Hp <= 0)
                    continue;
                // SCUS_972.03 0x00154650..0x00154754: Sleep, Paralysis, Glass, and full Bronze (stage 5) skip the Drifter's turn.
                if (!battle.CanPartyMemberAct(next.ActorIndex))
                {
                    Wild3PartyMember skipped = _content.World.Party[next.ActorIndex];
                    Vector3 sPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(skipped), 0, _cfPartyPos.Length - 1)];
                    string tag = (battle.IsLombardiaBattle && battle.LombardiaOverheatTurns > 0) ? "OVERHEATED!"
                        : battle.IsPartyFullyBronzed(next.ActorIndex) ? "BRONZE!"
                        : skipped.Status.HasFlag(Wild3Status.Glass) ? "GLASS!"
                        : skipped.Status.HasFlag(Wild3Status.Paralysis) ? "PARALYZED!"
                        : "ASLEEP!";
                    ShowProjectedPopup(tag, new Color(0.85f, 0.75f, 0.35f), sPos);
                    _logLabel.Text = $"{skipped.Name} cannot act ({tag})!";
                    continue;
                }
                int tgt = next.TargetIndex;
                if (tgt < 0 || tgt >= battle.Enemies.Count || !battle.Enemies[tgt].Alive)
                    tgt = FirstLivingEnemyIndex();
                if (tgt < 0) continue;
                _selectedEnemy = tgt;
                _activeMember = next.ActorIndex;
                _execCurrent = next with { TargetIndex = tgt };
                _execElapsed = 0f;
                _execImpactApplied = false;
                _execDuration = next.Kind == Wild3BattleCommandKind.Summon ? 1.85f : (next.Kind == Wild3BattleCommandKind.Gatling ? 1.35f : 1.15f);
                StartExecStepPresentation(_execCurrent.Value);
                return;
            }
            else
            {
                if (next.ActorIndex < 0 || next.ActorIndex >= battle.Enemies.Count || !battle.Enemies[next.ActorIndex].Alive)
                    continue;
                var livingParty = new List<int>();
                for (int pi = 0; pi < _content.World.Party.Count; pi++)
                    if (battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0 && !battle.IsPartyFullyBronzed(pi))
                        livingParty.Add(pi);
                if (livingParty.Count == 0)
                    for (int pi = 0; pi < _content.World.Party.Count; pi++)
                        if (battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0)
                            livingParty.Add(pi);
                if (livingParty.Count == 0) continue;
                int victim = livingParty[_cfRng.Next(livingParty.Count)];
                _execCurrent = next with { TargetIndex = victim };
                _execElapsed = 0f;
                _execImpactApplied = false;
                _execDuration = 1.15f;
                StartExecStepPresentation(_execCurrent.Value);
                return;
            }
        }
        // Round finished!
        _execCurrent = null;
        if (_battleResetThisRound)
        {
            _battleResetThisRound = false;
            _chronosStartedThisRound = false;
            _queuedCommands.Clear();
            _inertiaResumeSteps.Clear();
            _inertiaCancelMember = -1;
            _uiMode = BattleUiMode.CrossWheel;
            _crossLevel = 0;
            _crossDir = 0;
            _crossCell = 0;
            _activeMember = 0;
            for (int pi = 0; pi < _content.World.Party.Count; pi++)
                if (battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0) { _activeMember = pi; break; }
            EnsureLivingTarget();
            RefreshView();
            RefreshInteractiveUi();
            return;
        }
        if (battle.Outcome == Wild3BattleOutcome.Ongoing)
        {
            string eorNotice = "";
            if (battle.SystemChronosActive)
            {
                if (!_chronosStartedThisRound && !battle.ConsumeSystemChronosTurn())
                {
                    eorNotice = RetailBattleCombatMessage(9, "And time resumes...");
                    ShowActionName(eorNotice);
                }
            }
            if (!battle.SystemChronosActive)
            {
            foreach (Wild3EndOfRoundMonsterEvent eor in battle.ExecuteEndOfRoundMonsterMechanics())
            {
                string eName = eor.EnemyIndex >= 0 && eor.EnemyIndex < battle.Enemies.Count ? battle.Enemies[eor.EnemyIndex].Name : "Enemy";
                Vector3 ePos = eor.EnemyIndex >= 0 && eor.EnemyIndex < _cfEnemyPos.Count ? _cfEnemyPos[eor.EnemyIndex] : new Vector3(0f, 0f, EnemyLine);
                if (eor.HealedHp > 0)
                {
                    ShowActionName(eor.ActionName);
                    ShowProjectedPopup($"+{eor.HealedHp} HP", new Color(0.35f, 0.96f, 0.55f), ePos);
                    TriggerGlowLightFx(ePos, new Color(0.45f, 1.0f, 0.62f, 0.90f));
                    eorNotice = $"{eName} used {eor.ActionName} (+{eor.HealedHp} HP)!";
                }
                else if (eor.TargetMemberIndex >= 0 && eor.TargetMemberIndex < _content.World.Party.Count)
                {
                    Wild3PartyMember victim = _content.World.Party[eor.TargetMemberIndex];
                    int vIdx = DrifterMeshIndex(victim);
                    Vector3 vPos = _cfPartyPos[Math.Clamp(vIdx, 0, _cfPartyPos.Length - 1)];
                    ShowActionName(eor.ActionName);
                    ShowProjectedPopup(eor.Damage > 0 ? $"-{eor.Damage}" : "0", new Color(1.0f, 0.42f, 0.32f), vPos);
                    TriggerRetailActionVfx(eor.ActionId, vPos);
                    eorNotice = $"{eName} retaliated with {eor.ActionName} on {victim.Name} for {eor.Damage}!";
                }
                else if (!string.IsNullOrEmpty(eor.ActionName))
                {
                    ShowActionName(eor.ActionName);
                    TriggerGlowLightFx(ePos, new Color(0.95f, 0.85f, 0.38f, 0.90f));
                    if (eor.ActionId > 0) TriggerRetailActionVfx(eor.ActionId, ePos);
                    eorNotice = $"{eName}: {eor.ActionName}";
                }
            }
            if (battle.LastSurroundedReinforcementsArrived)
            {
                string rescueMsg = RetailBattleCombatMessage(35, "Your comrades come to the rescue!");
                ShowActionName(rescueMsg);
                eorNotice = rescueMsg;
            }
            }
            battle.ResetEndOfRoundSfxFlags();
            for (int pi = 0; pi < _content.World.Party.Count; pi++)
            {
                if (!battle.IsPartyMemberOnField(pi) || _content.World.Party[pi].Hp <= 0) continue;
                int pTick = battle.ApplyEndOfTurnStatus(pi);
                if (pTick > 0 && eorNotice.Length == 0)
                    eorNotice = $"{_content.World.Party[pi].Name} took {pTick} poison damage.";
            }
            // SCUS_972.03 0x002053B0..0x00205B1C: EOR Poison (MaxHP/5+1) & Burning Afro (MaxHP/20+1) tick across enemy slots 4..15.
            if (battle.Outcome == Wild3BattleOutcome.Ongoing)
            {
                for (int ei = 0; ei < battle.Enemies.Count; ei++)
                {
                    if (!battle.Enemies[ei].Alive) continue;
                    bool ePoison = battle.Enemies[ei].Status.HasFlag(Wild3Status.Poison);
                    int eTick = battle.ApplyEnemyEndOfTurnStatus(ei);
                    if (eTick > 0)
                    {
                        Vector3 ePos = ei < _cfEnemyPos.Count ? _cfEnemyPos[ei] : new Vector3(0f, 0f, EnemyLine);
                        ShowProjectedPopup($"-{eTick}", new Color(0.75f, 0.35f, 0.95f), ePos);
                        if (eorNotice.Length == 0)
                            eorNotice = ePoison ? $"{battle.Enemies[ei].Name} took {eTick} poison damage." : $"{battle.Enemies[ei].Name} took {eTick} burn damage.";
                    }
                }
            }
            if (battle.LastPoisonTicked)
                PlayBattleUiSfx(Wild3Battle.RetailPoisonTickSfxId);
            if (!battle.SystemChronosActive && battle.Outcome == Wild3BattleOutcome.Ongoing)
            {
                for (int pi = 0; pi < _content.World.Party.Count; pi++)
                    if (battle.IsPartyMemberOnField(pi) && _content.World.Party[pi].Hp > 0)
                        battle.TickBuffDurations(pi);
                IReadOnlyList<string> statusTicks = battle.TickEndOfRoundStatusDurations();
                if (battle.LastBronzeCountdownTicked)
                    PlayBattleUiSfx(Wild3Battle.RetailBronzeCountdownTickSfxId);
                if (statusTicks.Count > 0 && eorNotice.Length == 0)
                    eorNotice = statusTicks[0];
            }
            if (battle.Outcome == Wild3BattleOutcome.Victory)
            {
                _logLabel.Text = FormatVictoryText(eorNotice.Length > 0 ? eorNotice : "Enemy succumbed to poison!");
            }
            else if (battle.Outcome == Wild3BattleOutcome.Defeat)
            {
                PlayBgmTrack(Wild3BgmArchive.DefeatTrack, updateCombatTrack: false);
                _logLabel.Text = eorNotice.Length > 0 ? eorNotice : "DEFEAT!";
            }
            else if (battle.Outcome == Wild3BattleOutcome.Ongoing)
            {
                int actionable = -1;
                if (battle.SystemChronosActive && battle.SystemChronosCasterIndex >= 0 && battle.SystemChronosCasterIndex < _content.World.Party.Count && battle.CanPartyMemberAct(battle.SystemChronosCasterIndex))
                    actionable = battle.SystemChronosCasterIndex;
                else
                    for (int pi = 0; pi < _content.World.Party.Count; pi++)
                        if (battle.CanPartyMemberAct(pi)) { actionable = pi; break; }
                if (actionable < 0)
                {
                    if (battle.IsLombardiaBattle && battle.LombardiaOverheatTurns > 0)
                    {
                        // SCUS_972.03 0x0025B068..0x0025B224: Overheated Lombardia returns to Level-0 Encounter Cross each round;
                        // confirming Get Ready then skips Level-1 and executes that single overheated round.
                        _activeMember = 0;
                        _uiMode = BattleUiMode.CrossWheel;
                        _crossDir = 0; _crossLevel = 0; _crossCell = 0;
                        if (_crossWheelPanel is not null) _crossWheelPanel.Visible = true;
                        if (_cmdPanel is not null) _cmdPanel.Visible = true;
                        _logLabel.Text = eorNotice.Length > 0 ? eorNotice : "Lombardia is overheated and cannot act!";
                        RefreshView();
                        RefreshInteractiveUi();
                        return;
                    }
                    // All living party members are currently Sleeping/Paralyzed/Glassed: auto-advance enemy/recovery round.
                    RefreshView();
                    StartAnimatedRoundExecution();
                    return;
                }
                _activeMember = actionable;
                _uiMode = BattleUiMode.CrossWheel;
                _crossDir = 0; _crossLevel = 0; _crossCell = 0;
                if (_crossWheelPanel is not null) _crossWheelPanel.Visible = true;
                if (_cmdPanel is not null) _cmdPanel.Visible = true;
                _logLabel.Text = eorNotice.Length > 0
                    ? eorNotice
                    : $"{_content.World.Party[_activeMember].Name}'s turn — choose a Cross Command.";
                if (_content.World.IsAutoBattleActive)
                {
                    RefreshView();
                    TryStartAutoBattleRound();
                    return;
                }
            }
        }
        RefreshView();
        RefreshInteractiveUi();
    }

    private void StartExecStepPresentation(BattleExecStep step)
    {
        if (Battle is not { } battle) return;
        if (step.IsParty)
        {
            Wild3PartyMember actor = _content.World.Party[step.ActorIndex];
            int meshIdx = DrifterMeshIndex(actor);
            Vector3 aPos = meshIdx >= 0 && meshIdx < 4 ? _cfPartyPos[meshIdx] : new Vector3(0f, 0f, 8f);
            Vector3 tPos = step.TargetIndex >= 0 && step.TargetIndex < _cfEnemyPos.Count ? _cfEnemyPos[step.TargetIndex] : new Vector3(0f, 0f, EnemyLine);
            Vector3 toTarget = tPos - aPos;
            if (toTarget.LengthSquared() > 0.01f && meshIdx >= 0 && meshIdx < 4)
                _cfPartyYaw[meshIdx] = MathF.Atan2(-toTarget.X, -toTarget.Z);

            string moveTitle = step.Kind switch
            {
                Wild3BattleCommandKind.Attack => $"{actor.Name} — Shoot",
                Wild3BattleCommandKind.Gatling => $"{actor.Name} — Gatling!",
                Wild3BattleCommandKind.LockOn => $"{actor.Name} — Lock On!",
                Wild3BattleCommandKind.EnemyPower => _content.Catalog is { SkillNames: { } epSn } && step.Param >= 0 && step.Param < epSn.Count && epSn[step.Param].Length > 0
                    ? $"{actor.Name} — {epSn[step.Param]}!"
                    : $"{actor.Name} — Enemy Power!",
                Wild3BattleCommandKind.MediumArcana => GetMemberArcana(step.ActorIndex) is { Count: > 0 } arcSp
                    ? $"{actor.Name} — {arcSp[Math.Clamp(step.Param, 0, arcSp.Count - 1)].Name}"
                    : $"{actor.Name} — Arcana",
                Wild3BattleCommandKind.Summon => actor.GetMediumSlot(step.Param) is >= 0 and var smId && _content.Catalog is { } smCat && smId < smCat.GuardianNames.Count
                    ? $"{actor.Name} — {smCat.GuardianNames[smId]}!"
                    : $"{actor.Name} — Summon Guardian!",
                Wild3BattleCommandKind.Mystic => step.Param > 0 && _content.Catalog is { ItemNames: { } mIn } && step.Param < mIn.Count && mIn[step.Param].Length > 0
                    ? $"{actor.Name} — Mystic ({mIn[step.Param]})!"
                    : $"{actor.Name} — Mystic!",
                Wild3BattleCommandKind.Steal => $"{actor.Name} — Steal",
                Wild3BattleCommandKind.Focus => $"{actor.Name} — Focus",
                Wild3BattleCommandKind.Wait => $"{actor.Name} — Wait",
                Wild3BattleCommandKind.Extension => GetMemberArcana(step.ActorIndex) is { Count: > 0 } extSp && step.Param >= 0 && step.Param < extSp.Count
                    ? $"{actor.Name} — Extension {extSp[step.Param].Name}!"
                    : $"{actor.Name} — Extension!",
                Wild3BattleCommandKind.Accelerator => $"{actor.Name} — Accelerator!",
                Wild3BattleCommandKind.FullGuard => $"{actor.Name} — Full Guard!",
                Wild3BattleCommandKind.DraconicGunblaze => $"{actor.Name} — Draconic Gunblaze!",
                Wild3BattleCommandKind.VehicleAction => _content.Catalog is { SkillNames: { } vsn } && step.Param >= 0 && step.Param < vsn.Count && vsn[step.Param].Length > 0
                    ? $"{actor.Name} — {vsn[step.Param]}"
                    : $"{actor.Name} — Vehicle Action",
                Wild3BattleCommandKind.Reload => $"{actor.Name} — Reload ARM",
                Wild3BattleCommandKind.Guard => $"{actor.Name} — Defend",
                Wild3BattleCommandKind.Item => $"{actor.Name} — Item",
                Wild3BattleCommandKind.FinestArts => $"{actor.Name} — Finest Arts!",
                Wild3BattleCommandKind.Escape => "Attempting to Escape...",
                _ => $"{actor.Name} — Action",
            };
            if (_skillBannerPanel is not null && _skillBannerLabel is not null)
            {
                _skillBannerLabel.Text = moveTitle;
                _skillBannerPanel.Visible = true;
            }
            _logLabel.Text = moveTitle;

            // Cinematic over-the-shoulder action camera!
            Vector3 dir = toTarget.LengthSquared() > 0.01f ? toTarget.Normalized() : new Vector3(0f, 0f, -1f);
            Vector3 side = new(-dir.Z, 0f, dir.X);
            _actionCamEye = aPos - dir * 17.5f + side * 6.5f + new Vector3(0f, 8.5f, 0f);
            _actionCamLook = aPos.Lerp(tPos, 0.55f) + new Vector3(0f, 4.2f, 0f);
            _actionCamTimer = _execDuration;

            if (meshIdx >= 0 && meshIdx < 4)
            {
                Wild3DrifterBattleClip clip = step.Kind switch
                {
                    Wild3BattleCommandKind.Gatling => Wild3DrifterBattleClip.Gatling,
                    Wild3BattleCommandKind.MediumArcana or Wild3BattleCommandKind.Extension or Wild3BattleCommandKind.Summon or Wild3BattleCommandKind.Mystic => Wild3DrifterBattleClip.Arcana,
                    Wild3BattleCommandKind.Reload => Wild3DrifterBattleClip.Reload,
                    Wild3BattleCommandKind.Guard or Wild3BattleCommandKind.FullGuard or Wild3BattleCommandKind.Wait => Wild3DrifterBattleClip.Guard,
                    Wild3BattleCommandKind.VehicleAction when step.Param == 111 => Wild3DrifterBattleClip.Guard,
                    Wild3BattleCommandKind.Item => Wild3DrifterBattleClip.Item,
                    _ => Wild3DrifterBattleClip.Shoot,
                };
                _drifterClip[meshIdx] = clip;
                _drifterClipDuration[meshIdx] = 0.72f;
                _drifterClipTimer[meshIdx] = 0.72f;
            }
            if (step.Kind is Wild3BattleCommandKind.Attack or Wild3BattleCommandKind.Gatling or Wild3BattleCommandKind.LockOn or Wild3BattleCommandKind.FinestArts)
            {
                if (_muzzleFlash3D is not null)
                {
                    _muzzleFlash3D.Position = aPos + dir * 2.4f + new Vector3(0f, 4.4f, 0f);
                    _muzzleFlash3D.Visible = true;
                    _muzzleFlashTimer = 0.28f;
                }
                TriggerGunsmokeFx(aPos + dir * 2.8f + new Vector3(0f, 4.2f, 0f));
                _bulletTracerFrom = aPos + dir * 2.2f + new Vector3(0f, 4.4f, 0f);
                _bulletTracerTo = tPos + new Vector3(0f, EnemyHitCenterY(step.TargetIndex), 0f);
                _bulletTracerTimer = step.Kind == Wild3BattleCommandKind.Gatling ? 0.42f : 0.22f;
                if (_bulletTracer3D is not null) _bulletTracer3D.Visible = true;
            }
            else if (step.Kind is Wild3BattleCommandKind.MediumArcana or Wild3BattleCommandKind.Extension or Wild3BattleCommandKind.Mystic or Wild3BattleCommandKind.Item)
            {
                if (_partySpellAura3D is not null)
                {
                    _partySpellAura3D.Position = aPos + new Vector3(0f, 0.35f, 0f);
                    _partySpellAura3D.Visible = true;
                    _partyAuraTimer = 0.65f;
                }
            }
        }
        else
        {
            Wild3Enemy en = battle.Enemies[step.ActorIndex];
            Wild3PartyMember victim = _content.World.Party[step.TargetIndex];
            int vMeshIdx = DrifterMeshIndex(victim);
            Vector3 ePos = step.ActorIndex < _cfEnemyPos.Count ? _cfEnemyPos[step.ActorIndex] : new Vector3(0f, 0f, EnemyLine);
            Vector3 vPos = vMeshIdx >= 0 && vMeshIdx < 4 ? _cfPartyPos[vMeshIdx] : new Vector3(0f, 0f, 8f);
            Vector3 toVictim = vPos - ePos;
            if (toVictim.LengthSquared() > 0.01f && step.ActorIndex < _cfEnemyYaw.Count)
                _cfEnemyYaw[step.ActorIndex] = MathF.Atan2(-toVictim.X, -toVictim.Z);

            string moveTitle = $"{en.Name} — Attack!";
            if (_skillBannerPanel is not null && _skillBannerLabel is not null)
            {
                _skillBannerLabel.Text = moveTitle;
                _skillBannerPanel.Visible = true;
            }
            _logLabel.Text = moveTitle;

            Vector3 dir = toVictim.LengthSquared() > 0.01f ? toVictim.Normalized() : new Vector3(0f, 0f, 1f);
            Vector3 side = new(-dir.Z, 0f, dir.X);
            Vector3 midEv = ePos.Lerp(vPos, 0.50f);
            _actionCamEye = midEv + side * 20f + dir * 12f + new Vector3(0f, 11.5f, 0f);
            _actionCamLook = midEv + new Vector3(0f, 4.5f, 0f);
            _actionCamTimer = _execDuration;

            if (step.ActorIndex < _enemyAnimClip.Count)
            {
                int previewAnimId = en.AiRules.Count > 0 && en.AiRules[0].AnimId > 0 ? en.AiRules[0].AnimId : -1;
                StartEnemyActionAnim(step.ActorIndex, previewAnimId, 0.60f);
            }
        }
    }

    private void ApplyExecStepImpact(BattleExecStep step)
    {
        if (Battle is not { } battle) return;
        if (step.IsParty)
        {
            Wild3PartyMember actor = _content.World.Party[step.ActorIndex];
            int tgt = step.TargetIndex;
            if (tgt < 0 || tgt >= battle.Enemies.Count || !battle.Enemies[tgt].Alive)
                tgt = FirstLivingEnemyIndex();
            Vector3 tPos = tgt >= 0 && tgt < _cfEnemyPos.Count ? _cfEnemyPos[tgt] : new Vector3(0f, 0f, EnemyLine);
            if (step.Accelerated && step.Kind != Wild3BattleCommandKind.Accelerator && battle.TryConsumeAcceleratorCost(step.ActorIndex, 25))
            {
                Vector3 accPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                TriggerGlowLightFx(accPos, new Color(1.0f, 0.92f, 0.35f, 0.92f));
                ShowActionName("Accelerator");
            }
            // SCUS_972.03 0x00157170 / 0x00153F80: Confused Drifters execute random ally/enemy attacks or retail Arcana.
            if (actor.Status.HasFlag(Wild3Status.Confusion))
            {
                Wild3ConfusedTurnResult conf = battle.ExecuteConfusedPartyTurn(step.ActorIndex, _content.Catalog);
                if (conf.Executed)
                {
                    ShowActionName(conf.UsedArcana ? $"{conf.ActionName} (Confused)" : "Confused!");
                    if (conf.TargetedAlly && conf.TargetIndex >= 0 && conf.TargetIndex < _content.World.Party.Count)
                    {
                        int aMesh = DrifterMeshIndex(_content.World.Party[conf.TargetIndex]);
                        Vector3 aPos = _cfPartyPos[Math.Clamp(aMesh, 0, _cfPartyPos.Length - 1)];
                        bool isHeal = conf.ActionName.Contains("Heal", StringComparison.OrdinalIgnoreCase);
                        ShowProjectedPopup(conf.Amount > 0 ? (isHeal ? $"+{conf.Amount} HP" : $"-{conf.Amount}") : conf.ActionName.ToUpperInvariant(),
                            isHeal ? new Color(0.35f, 0.98f, 0.55f) : new Color(1.0f, 0.42f, 0.32f), aPos);
                    }
                    else if (!conf.TargetedAlly && conf.TargetIndex >= 0 && conf.TargetIndex < battle.Enemies.Count)
                    {
                        TriggerEnemyHitFx(conf.TargetIndex, conf.Amount, battle.LastAttackCritical, conf.Summary);
                    }
                    _logLabel.Text = conf.Summary;
                    return;
                }
            }
            // SCUS_972.03 0x00157250..0x00157308 -> 0x001E2ACC -> 0x0023C184: Exploder-armed (+0x279A) Drifter detonates on turn start (0x4021).
            if (battle.TryDetonateArmedPartyExploder(step.ActorIndex, step.Kind))
            {
                Vector3 aPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                PlayBattleCoreSfx(Wild3Battle.RetailExploderDetonateSfxId);
                ShowProjectedPopup($"EXPLODER -{battle.LastExploderBlastDamage}!", new Color(1.0f, 0.45f, 0.20f), aPos);
                _logLabel.Text = $"{actor.Name}{RetailBattleCombatMessage(10, "'s fighting fury explodes!")} (-{battle.LastExploderBlastDamage})";
                return;
            }
            switch (step.Kind)
            {
                case Wild3BattleCommandKind.Attack:
                {
                    int dmg = battle.PartyAttack(step.ActorIndex, tgt);
                    if (dmg == 0 && battle.LastAttackNullifiedByTrait)
                    {
                        TriggerGuardShieldFx(tPos);
                        ShowProjectedPopup("IMMUNE!", new Color(0.65f, 0.72f, 0.85f), tPos);
                        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                        _logLabel.Text = $"{battle.Enemies[tgt].Name} nullified {actor.Name}'s physical attack!";
                    }
                    else if (dmg == 0 && actor.Bullets == 0)
                    {
                        battle.PartyReload(step.ActorIndex);
                        ShowProjectedPopup("RELOAD!", new Color(0.55f, 0.88f, 1f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name} reloads ARM ({actor.Bullets}/{actor.MaxBullets})!";
                    }
                    else if (battle.LastAttackCriticalInstantKo)
                    {
                        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                        TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name} scored a Critical Instant KO on {battle.Enemies[tgt].Name}!");
                        ShowProjectedPopup("INSTANT KO!", new Color(1f, 0.90f, 0.25f), tPos);
                    }
                    else
                    {
                        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                        TriggerEnemyHitFx(tgt, dmg, battle.LastAttackCritical, $"{actor.Name} shoots {battle.Enemies[tgt].Name} for {dmg}!");
                    }
                    break;
                }
                case Wild3BattleCommandKind.UnarmedAttack:
                {
                    int dmg = battle.PartyUnarmedAttack(step.ActorIndex, tgt);
                    if (dmg == 0 && battle.LastAttackNullifiedByTrait)
                    {
                        TriggerGuardShieldFx(tPos);
                        ShowProjectedPopup("IMMUNE!", new Color(0.65f, 0.72f, 0.85f), tPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                        _logLabel.Text = $"{battle.Enemies[tgt].Name} nullified {actor.Name}'s physical attack!";
                    }
                    else if (dmg == 0 && battle.LastAttackEvaded)
                    {
                        ShowProjectedPopup("MISS!", new Color(0.85f, 0.88f, 0.95f), tPos);
                        _logLabel.Text = $"{battle.Enemies[tgt].Name} evaded {actor.Name}'s attack!";
                    }
                    else
                    {
                        PlayBattleCoreSfx(Wild3Battle.ResolveMeleeHitSfxId(_meleeHitSfxCounter++));
                        TriggerEnemyHitFx(tgt, dmg, battle.LastAttackCritical, $"{actor.Name} attacks {battle.Enemies[tgt].Name} for {dmg}!");
                    }
                    break;
                }
                case Wild3BattleCommandKind.Gatling:
                {
                    int dmg = step.GatlingTargets is { Count: > 0 }
                        ? battle.PartyRetailGatlingTargets(step.ActorIndex, step.GatlingTargets)
                        : battle.PartyRetailGatling(step.ActorIndex, tgt, step.Param > 0 ? step.Param : null);
                    if (dmg > 0)
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                        if (battle.LastFinestArtsTriggered)
                        {
                            ShowActionName("Finest Arts");
                            PlayBattleCoreSfx(Wild3Battle.ResolveMeleeHitSfxId(_meleeHitSfxCounter++));
                            TriggerFirePillarFx(tPos);
                            TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name}{RetailBattleCombatMessage(10, "'s fighting fury explodes!")} ({dmg})");
                        }
                        else
                        {
                            TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name} unleashes Gatling on {battle.Enemies[tgt].Name} for {dmg}!");
                        }
                    }
                    else
                    {
                        string failMsg = actor.Bullets <= 0
                            ? RetailBattleCombatMessage(24, "No bullets!")
                            : RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(failMsg, new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name}: {failMsg}";
                    }
                    break;
                }
                case Wild3BattleCommandKind.LockOn:
                {
                    int dmg = battle.PartyLockOn(step.ActorIndex, tgt);
                    if (dmg > 0)
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
                        TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name} locks on to {battle.Enemies[tgt].Name} for {dmg}!");
                    }
                    else
                    {
                        string failMsg = actor.Bullets <= 0
                            ? RetailBattleCombatMessage(59, "ARM not loaded!")
                            : RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(failMsg, new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name}: {failMsg}";
                    }
                    break;
                }
                case Wild3BattleCommandKind.Accelerator:
                {
                    Vector3 pPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    if (battle.PartyAccelerator(step.ActorIndex, step.Param > 0 ? step.Param : 25))
                    {
                        TriggerGlowLightFx(pPos, new Color(1.0f, 0.92f, 0.35f, 0.92f));
                        ShowProjectedPopup("ACCELERATOR!", new Color(1.0f, 0.95f, 0.40f), pPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        _logLabel.Text = $"{actor.Name} activates Accelerator!";
                    }
                    else
                    {
                        string failMsg = RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(failMsg, new Color(1f, 0.55f, 0.35f), pPos);
                        _logLabel.Text = $"{actor.Name}: {failMsg}";
                    }
                    break;
                }
                case Wild3BattleCommandKind.FullGuard:
                {
                    Vector3 pPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    if (battle.PartyFullGuard(step.ActorIndex))
                    {
                        TriggerGuardShieldFx(pPos);
                        ShowProjectedPopup("FULL GUARD!", new Color(0.45f, 0.88f, 1.0f), pPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        _logLabel.Text = $"{actor.Name} raises Full Guard!";
                    }
                    else
                    {
                        string failMsg = RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(failMsg, new Color(1f, 0.55f, 0.35f), pPos);
                        _logLabel.Text = $"{actor.Name}: {failMsg}";
                    }
                    break;
                }
                case Wild3BattleCommandKind.EnemyPower:
                {
                    string epName = _content.Catalog is { SkillNames: { } epSn } && step.Param >= 0 && step.Param < epSn.Count && epSn[step.Param].Length > 0
                        ? epSn[step.Param] : $"Enemy Power #{step.Param}";
                    ShowActionName(epName);
                    int epDmg = battle.PartyUseCopiedEnemyPower(step.ActorIndex, step.Param, tgt, step.AllyTargetIndex);
                    if (epDmg > 0)
                    {
                        string epLog = battle.LastDrainBackfireDamage > 0
                            ? $"{actor.Name}'s {epName} backfired on Undead for -{battle.LastDrainBackfireDamage} HP!"
                            : $"{actor.Name} unleashed {epName} for {epDmg}!";
                        PlayActionSfx(step.Param, fallbackBattleSfx: 0x2006);
                        TriggerRetailActionVfx(step.Param, tPos);
                        TriggerEnemyHitFx(tgt, epDmg, battle.LastElementalAffinity == Wild3Affinity.Weak, epLog);
                        if (battle.LastDrainBackfireDamage > 0)
                        {
                            Vector3 casterPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                            ShowProjectedPopup($"-{battle.LastDrainBackfireDamage}", new Color(1.0f, 0.32f, 0.28f), casterPos);
                        }
                        _logLabel.Text = epLog;
                    }
                    else if (battle.LastCopiedPowerHealedHp > 0)
                    {
                        int allySlot = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        Vector3 allyPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[allySlot]), 0, 3)];
                        PlayActionSfx(step.Param, fallbackBattleSfx: 0x2004);
                        TriggerRetailActionVfx(step.Param, allyPos);
                        ShowProjectedPopup($"+{battle.LastCopiedPowerHealedHp}", new Color(0.45f, 1.0f, 0.55f), allyPos);
                        _logLabel.Text = battle.LastCopiedPowerSummary.Length > 0 ? battle.LastCopiedPowerSummary : $"{actor.Name} restored {battle.LastCopiedPowerHealedHp} HP with {epName}!";
                    }
                    else if (battle.LastCopiedPowerSucceeded)
                    {
                        bool targetsAlly = battle.GetActionRecord(step.Param) is { TargetsSelfOrAllies: true };
                        int allySlot = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        Vector3 fxPos = targetsAlly ? _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[allySlot]), 0, 3)] : tPos;
                        PlayActionSfx(step.Param, fallbackBattleSfx: 0x2006);
                        TriggerRetailActionVfx(step.Param, fxPos);
                        ShowProjectedPopup(targetsAlly ? "BUFF!" : "EFFECT!", targetsAlly ? new Color(0.55f, 0.90f, 1.0f) : new Color(0.95f, 0.75f, 1.0f), fxPos);
                        _logLabel.Text = battle.LastCopiedPowerSummary.Length > 0 ? battle.LastCopiedPowerSummary : $"{actor.Name} used {epName}!";
                    }
                    else if (battle.LastPartyArcanaReflectedDamage > 0 || battle.LastDistortionBarrierAbsorbed > 0)
                    {
                        Vector3 casterPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                        TriggerGuardShieldFx(tPos);
                        ShowProjectedPopup(battle.LastPartyArcanaReflectedDamage > 0 ? $"REFLECT -{battle.LastPartyArcanaReflectedDamage}!" : "DISTORTION!", new Color(0.45f, 0.94f, 1.0f), casterPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                        if (battle.LastDistortionBarrierAbsorbed > 0)
                            PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                        _logLabel.Text = battle.LastCopiedPowerSummary.Length > 0 ? battle.LastCopiedPowerSummary : $"{battle.Enemies[tgt].Name} reflected {epName}!";
                    }
                    else if (battle.LastAttackNullifiedByTrait)
                    {
                        TriggerGuardShieldFx(tPos);
                        ShowProjectedPopup("IMMUNE!", new Color(0.65f, 0.72f, 0.85f), tPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                        _logLabel.Text = $"{battle.Enemies[tgt].Name} nullified {actor.Name}'s {epName}!";
                    }
                    else
                    {
                        ShowProjectedPopup("NO EFFECT!", new Color(1f, 0.55f, 0.35f), tPos);
                        _logLabel.Text = $"{actor.Name}'s {epName} had no effect!";
                    }
                    break;
                }
                case Wild3BattleCommandKind.MediumArcana:
                {
                    IReadOnlyList<Wild3ArcanaSpell> spells = GetMemberArcana(step.ActorIndex);
                    if (spells.Count == 0)
                    {
                        ShowProjectedPopup("NO ARCANA!", new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name} has no Arcana!";
                        break;
                    }
                    Wild3ArcanaSpell spell = spells[Math.Clamp(step.Param, 0, spells.Count - 1)];
                    if (step.ElementOverride != Wild3Element.None) spell = spell with { Element = step.ElementOverride };
                    ShowActionName(spell.Name);
                    if (step.AllyTargetIndex == -2 && spell.Kind is Wild3ArcanaKind.Heal or Wild3ArcanaKind.Revive)
                    {
                        int hRes = battle.PartyHealArcanaOnEnemy(step.ActorIndex, tgt, spell.FpCost, isRevive: spell.Kind == Wild3ArcanaKind.Revive);
                        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                        if (hRes < 0)
                            TriggerEnemyHitFx(tgt, -hRes, true, $"{actor.Name}'s {spell.Name} struck Undead {battle.Enemies[tgt].Name} for {-hRes}!");
                        else
                        {
                            ShowProjectedPopup(hRes > 0 ? $"+{hRes} HP" : "HEALED", new Color(0.35f, 0.96f, 0.55f), tPos);
                            PlayActionSfx(Wild3Catalog.ArcanaActionId(spell.Kind), fallbackBattleSfx: 0x2006);
                            _logLabel.Text = $"{actor.Name} cast {spell.Name} on {battle.Enemies[tgt].Name} (+{hRes} HP)!";
                        }
                        break;
                    }
                    bool hasExplicitAlly = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count;
                    int allyIdx = spell.TargetsAlly && hasExplicitAlly ? step.AllyTargetIndex : step.ActorIndex;
                    if (spell.Kind == Wild3ArcanaKind.Revive && _content.World.Party[allyIdx].Hp > 0)
                    {
                        for (int pi = 0; pi < _content.World.Party.Count; pi++)
                            if (_content.World.Party[pi].Hp <= 0) { allyIdx = pi; break; }
                    }
                    else if (spell.Kind == Wild3ArcanaKind.Heal && (!hasExplicitAlly || _content.World.Party[allyIdx].Hp <= 0))
                    {
                        float lowRatio = 2f;
                        for (int pi = 0; pi < _content.World.Party.Count; pi++)
                        {
                            var pm = _content.World.Party[pi];
                            if (pm.Hp > 0 && (float)pm.Hp / pm.MaxHp < lowRatio) { lowRatio = (float)pm.Hp / pm.MaxHp; allyIdx = pi; }
                        }
                    }
                    else if (spell.Kind == Wild3ArcanaKind.Clearance && (_content.World.Party[allyIdx].Hp <= 0 || _content.World.Party[allyIdx].Status == Wild3Status.None))
                    {
                        for (int pi = 0; pi < _content.World.Party.Count; pi++)
                            if (_content.World.Party[pi].Hp > 0 && _content.World.Party[pi].Status != Wild3Status.None) { allyIdx = pi; break; }
                    }
                    Wild3ArcanaOutcome res = battle.ExecuteArcanaSpell(step.ActorIndex, spell, tgt, allyIndex: allyIdx);
                    if (res.Succeeded)
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                        int arcanaActionId = Wild3Catalog.ArcanaActionId(spell.Kind);
                        if (res.IsHeal)
                        {
                            Vector3 healPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[allyIdx]), 0, 3)];
                            string healPop = res.Magnitude > 0 ? $"+{res.Magnitude} HP" : spell.Name.ToUpperInvariant();
                            ShowProjectedPopup(healPop, new Color(0.35f, 0.96f, 0.55f), healPos);
                            PlayActionSfx(arcanaActionId, fallbackBattleSfx: 0x2006);
                            TriggerRetailActionVfx(arcanaActionId, healPos);
                            TriggerElementalSheetFx(spell.Element, isHeal: true, healPos);
                        }
                        else if (battle.LastPartyArcanaReflectedDamage > 0 || battle.LastDistortionBarrierAbsorbed > 0)
                        {
                            Vector3 casterPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                            TriggerGuardShieldFx(tPos);
                            ShowProjectedPopup(battle.LastPartyArcanaReflectedDamage > 0 ? $"REFLECT -{battle.LastPartyArcanaReflectedDamage}!" : "DISTORTION!", new Color(0.45f, 0.94f, 1.0f), casterPos);
                            PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                            if (battle.LastDistortionBarrierAbsorbed > 0)
                                PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                            _logLabel.Text = res.Summary;
                        }
                        else if (battle.LastAttackNullifiedByTrait)
                        {
                            TriggerGuardShieldFx(tPos);
                            ShowProjectedPopup("IMMUNE!", new Color(0.65f, 0.72f, 0.85f), tPos);
                            PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                            _logLabel.Text = res.Summary;
                        }
                        else if (res.Magnitude > 0)
                        {
                            PlayActionSfx(arcanaActionId, fallbackBattleSfx: 0x2006);
                            TriggerRetailActionVfx(arcanaActionId, tPos);
                            TriggerElementalSheetFx(spell.Element, isHeal: false, tPos);
                            TriggerEnemyHitFx(tgt, res.Magnitude, battle.LastElementalAffinity == Wild3Affinity.Weak, res.Summary);
                            if (battle.LastDrainBackfireDamage > 0)
                            {
                                Vector3 casterPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                                ShowProjectedPopup($"-{battle.LastDrainBackfireDamage}", new Color(1.0f, 0.32f, 0.28f), casterPos);
                                _logLabel.Text = $"{actor.Name}'s {spell.Name} backfired on Undead for -{battle.LastDrainBackfireDamage} HP!";
                            }
                            else
                            {
                                _logLabel.Text = FormatRetailArcanaSummary(actor, spell, res, tgt, allyIdx);
                            }
                        }
                        else
                        {
                            if (battle.LastBattleResetTriggered)
                            {
                                _battleResetThisRound = true;
                                _execQueue.Clear();
                                _queuedCommands.Clear();
                                _inertiaResumeSteps.Clear();
                                _inertiaCancelMember = -1;
                            }
                            ShowProjectedPopup(spell.Name.ToUpperInvariant(), new Color(0.55f, 0.88f, 1f), tPos);
                            PlayActionSfx(arcanaActionId, fallbackBattleSfx: 0x2006);
                            TriggerRetailActionVfx(arcanaActionId, tPos);
                            _logLabel.Text = FormatRetailArcanaSummary(actor, spell, res, tgt, allyIdx);
                        }
                    }
                    else
                    {
                        string arcFail = FormatRetailArcanaSummary(actor, spell, res, tgt, allyIdx);
                        string popFail = res.Summary.Contains("FP", StringComparison.OrdinalIgnoreCase)
                            ? RetailBattleCombatMessage(16, "Insufficient FP!")
                            : "NO EFFECT!";
                        ShowProjectedPopup(popFail, new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = arcFail;
                    }
                    break;
                }
                case Wild3BattleCommandKind.Summon:
                {
                    int turn = battle.Turn;
                    int mId = actor.GetMediumSlot(step.Param);
                    string gName = _content.Catalog is { } smCat && mId >= 0 && mId < smCat.GuardianNames.Count
                        ? smCat.GuardianNames[mId] : "Guardian";
                    int dmg = battle.PartySummonGuardian(step.ActorIndex, step.Param);
                    if (battle.Turn != turn)
                    {
                        ShowActionName(gName);
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                        TriggerGuardianSummonFx(gName, Math.Max(0, mId), (battle.LastSummonHealedParty || battle.LastSummonStoppedTime || battle.LastSummonInstantKoCount > 0) ? 0 : dmg);
                        if (battle.LastSummonStoppedTime)
                        {
                            _chronosStartedThisRound = true;
                            _execQueue.Clear();
                            Vector3 stopPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                            ShowProjectedPopup("TIME STOP!", new Color(0.65f, 0.88f, 1.0f), stopPos);
                            TriggerGlowLightFx(stopPos, new Color(0.65f, 0.88f, 1.0f, 0.92f));
                            _logLabel.Text = $"{actor.Name} summons {gName}! Time stopped!";
                        }
                        else if (battle.LastSummonInstantKoCount > 0)
                        {
                            for (int ei = 0; ei < battle.Enemies.Count; ei++)
                            {
                                if (!battle.Enemies[ei].Alive && ei < _enemyAnimClip.Count && _enemyAnimClip[ei] != Wild3MonsterAnimClip.Death)
                                {
                                    Vector3 koPos = ei < _cfEnemyPos.Count ? _cfEnemyPos[ei] : new Vector3(0f, 0f, EnemyLine);
                                    ShowProjectedPopup("FALLEN!", new Color(1.0f, 0.85f, 0.25f), koPos);
                                    StartEnemyDeathAnim(ei);
                                }
                            }
                            _logLabel.Text = $"{actor.Name} summons {gName} (Fallen x{battle.LastSummonInstantKoCount})!";
                        }
                        else if (battle.LastSummonHealedParty)
                        {
                            Vector3 healPartyPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                            ShowProjectedPopup($"+{dmg} HP ({gName.ToUpperInvariant()})", new Color(0.35f, 0.96f, 0.55f), healPartyPos);
                            TriggerGlowLightFx(healPartyPos, new Color(0.55f, 1.0f, 0.68f, 0.92f));
                            PlayBattleSfx(0x2007);
                            _logLabel.Text = $"{actor.Name} summons {gName} (+{dmg} total party HP)!";
                        }
                        else if (dmg <= 0 && battle.LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100)
                        {
                            string affTxt = battle.LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : battle.LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100 ? "ACTIVE!" : "IMMUNE!";
                            ShowProjectedPopup($"{gName.ToUpperInvariant()} {affTxt}", new Color(0.65f, 0.72f, 0.85f), tPos);
                            PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                            _logLabel.Text = $"{actor.Name} summons {gName} — {affTxt}";
                        }
                        else
                        {
                            string summary = $"{actor.Name} summons {gName} for {dmg}!";
                            TriggerElementalSheetFx(Wild3Catalog.GuardianElement(mId), isHeal: false, tPos);
                            if (dmg > 0) TriggerEnemyHitFx(tgt, dmg, true, summary);
                            else _logLabel.Text = summary;
                        }
                    }
                    else if (battle.LastSummonInsufficientMtc)
                    {
                        string mtcMsg = RetailBattleCombatMessage(23, "Insufficient MTC!");
                        ShowProjectedPopup(mtcMsg, new Color(1f, 0.45f, 0.30f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = mtcMsg;
                    }
                    else
                    {
                        ShowProjectedPopup("NEED FP!", new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name} needs at least 1 FP and an equipped Guardian Medium!";
                    }
                    break;
                }
                case Wild3BattleCommandKind.FinestArts:
                {
                    int dmg = battle.PartyFinestArts(step.ActorIndex, tgt);
                    if (dmg > 0)
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayBattleCoreSfx(Wild3Battle.ResolveMeleeHitSfxId(_meleeHitSfxCounter++));
                        TriggerFirePillarFx(tPos);
                        TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name}{RetailBattleCombatMessage(10, "'s fighting fury explodes!")} ({dmg})");
                    }
                    break;
                }
                case Wild3BattleCommandKind.DraconicGunblaze:
                {
                    int dmg = battle.PartyDraconicGunblaze(step.ActorIndex);
                    if (dmg > 0)
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        PlayActionSfx(117, fallbackBattleSfx: 0x2007);
                        TriggerRetailActionVfx(117, tPos);
                        TriggerFirePillarFx(tPos);
                        string dgName = _content.Catalog is { SkillNames: { } dgSn } && 117 < dgSn.Count && dgSn[117].Length > 0 ? dgSn[117] : "Draconic Gun Blaster";
                        TriggerEnemyHitFx(tgt, dmg, true, $"{actor.Name} unleashes {dgName} for {dmg}!");
                    }
                    else
                    {
                        string failMsg = RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(failMsg, new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = $"{actor.Name}: {failMsg}";
                    }
                    break;
                }
                case Wild3BattleCommandKind.VehicleAction:
                {
                    int vTgt = step.Param == 104
                        ? (step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex)
                        : tgt;
                    Wild3VehicleActionOutcome vRes = battle.ExecuteVehicleAction(step.ActorIndex, step.Param, vTgt);
                    ShowActionName(vRes.Name);
                    if (vRes.Succeeded)
                    {
                        if (step.Param == 97) PlayBattleCoreSfx(Wild3Battle.RetailSandcraftHarpoonSfxId);
                        else
                        {
                            if (step.Param is (>= 113 and <= 118) or (>= 99 and <= 103))
                                PlayBattleCoreSfx(Wild3Battle.RetailVehicleWeaponFireSfxId);
                            PlayActionSfx(step.Param, fallbackBattleSfx: 0x2006);
                        }
                        Vector3 vehVfxPos = vRes.IsHeal || vRes.Magnitude <= 0 ? _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)] : tPos;
                        if (step.Param == 111) TriggerGuardShieldFx(vehVfxPos);
                        TriggerRetailActionVfx(step.Param, vehVfxPos);
                        if (!vRes.IsHeal && step.Param is 100 or 101 or 102 or 114 or 117) TriggerFirePillarFx(vehVfxPos);
                        if (vRes.IsHeal)
                            ShowProjectedPopup($"+{vRes.Magnitude} HP", new Color(0.35f, 0.96f, 0.55f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        else if (vRes.Magnitude > 0)
                            TriggerEnemyHitFx(tgt, vRes.Magnitude, step.Param is 99 or 102 or 117, vRes.Summary);
                        else
                            ShowProjectedPopup(vRes.Name.ToUpperInvariant(), new Color(0.45f, 0.92f, 1.0f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = step.Param switch
                        {
                            101 when battle.SandcraftLoadedElement != Wild3Element.None =>
                                $"{FormatRetailElementName(battle.SandcraftLoadedElement)}{RetailBattleCombatMessage(43, " elemental properties added!")}",
                            112 => $"Lombardia's {RetailBattleStatEffectMessage(5, "RFX")} & {RetailBattleStatEffectMessage(4, "EVA")} {RetailBattleStatEffectMessage(15, "increased")}!",
                            113 => $"Lombardia{RetailBattleBarrierMessage(2, " is shielded by a barrier that reduces ATT damage!")} {RetailBattleBarrierMessage(3, "Reduces MAG damage!").Trim()}",
                            115 => $"Lombardia{RetailBattleBarrierMessage(0, " doubled ATT damage!")} {RetailBattleBarrierMessage(1, "Doubled MAG damage!").Trim()}",
                            _ => vRes.Summary,
                        };
                    }
                    else
                    {
                        string vFailPop = vRes.Summary.Contains("No bullets", StringComparison.OrdinalIgnoreCase)
                            ? RetailBattleCombatMessage(24, "No bullets!")
                            : vRes.Summary.Contains("no effect", StringComparison.OrdinalIgnoreCase)
                                ? "MISS!"
                                : RetailBattleCombatMessage(16, "Insufficient FP!");
                        ShowProjectedPopup(vFailPop, new Color(1f, 0.55f, 0.35f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                        _logLabel.Text = vRes.Summary;
                    }
                    break;
                }
                case Wild3BattleCommandKind.Extension:
                {
                    Vector3 aPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    IReadOnlyList<Wild3ArcanaSpell> extSpells = GetMemberArcana(step.ActorIndex);
                    if (extSpells.Count > 0 && step.Param >= 0 && step.Param < extSpells.Count)
                    {
                        Wild3ArcanaSpell spell = extSpells[step.Param];
                        if (step.ElementOverride != Wild3Element.None) spell = spell with { Element = step.ElementOverride };
                        ShowActionName($"Extension {spell.Name}");
                        Wild3ArcanaOutcome res = battle.ExecuteArcanaSpell(step.ActorIndex, spell, tgt, allyIndex: step.ActorIndex, extension: true);
                        if (res.Succeeded)
                        {
                            PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                            PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                            int arcanaActionId = Wild3Catalog.ArcanaActionId(spell.Kind);
                            Vector3 vfxPos = res.IsHeal ? aPos : tPos;
                            PlayActionSfx(arcanaActionId, fallbackBattleSfx: 0x2006);
                            TriggerRetailActionVfx(arcanaActionId, vfxPos);
                            TriggerElementalSheetFx(spell.Element, isHeal: res.IsHeal, vfxPos);
                            if (res.IsHeal)
                            {
                                string pop = res.Magnitude > 0 && spell.Kind is Wild3ArcanaKind.Heal or Wild3ArcanaKind.Revive
                                    ? $"+{res.Magnitude} HP" : $"EXT {spell.Name.ToUpperInvariant()}";
                                ShowProjectedPopup(pop, new Color(0.35f, 0.96f, 0.55f), aPos);
                            }
                            else if (res.Magnitude > 0)
                            {
                                TriggerEnemyHitFx(tgt, res.Magnitude, battle.LastElementalAffinity == Wild3Affinity.Weak, res.Summary);
                                if (battle.LastPartyArcanaReflectedDamage > 0 || battle.LastDistortionBarrierAbsorbed > 0)
                                {
                                    TriggerGuardShieldFx(tPos);
                                    ShowProjectedPopup(battle.LastPartyArcanaReflectedDamage > 0 ? $"REFLECT -{battle.LastPartyArcanaReflectedDamage}!" : "REFLECT (DISTORTION)!", new Color(0.45f, 0.94f, 1.0f), aPos);
                                    PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                                    if (battle.LastDistortionBarrierAbsorbed > 0)
                                        PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                                }
                            }
                            else if (battle.LastPartyArcanaReflectedDamage > 0 || battle.LastDistortionBarrierAbsorbed > 0)
                            {
                                TriggerGuardShieldFx(tPos);
                                ShowProjectedPopup(battle.LastPartyArcanaReflectedDamage > 0 ? $"REFLECT -{battle.LastPartyArcanaReflectedDamage}!" : "REFLECT (DISTORTION)!", new Color(0.45f, 0.94f, 1.0f), aPos);
                                PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                                if (battle.LastDistortionBarrierAbsorbed > 0)
                                    PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                            }
                            else if (battle.LastAttackNullifiedByTrait)
                            {
                                TriggerGuardShieldFx(tPos);
                                ShowProjectedPopup("IMMUNE!", new Color(0.65f, 0.72f, 0.85f), tPos);
                                PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                            }
                            else
                            {
                                if (battle.LastBattleResetTriggered)
                                {
                                    _battleResetThisRound = true;
                                    _execQueue.Clear();
                                    _queuedCommands.Clear();
                                    _inertiaResumeSteps.Clear();
                                    _inertiaCancelMember = -1;
                                }
                                ShowProjectedPopup($"EXT {spell.Name.ToUpperInvariant()}", new Color(0.55f, 0.88f, 1f), tPos);
                            }
                            _logLabel.Text = FormatRetailArcanaSummary(actor, spell, res, tgt, step.ActorIndex);
                        }
                        else
                        {
                            ShowProjectedPopup("NO EFFECT!", new Color(1f, 0.55f, 0.35f), aPos);
                            _logLabel.Text = res.Summary;
                        }
                    }
                    else
                    {
                        int dmg = battle.PartyExtension(step.ActorIndex, Wild3Battle.ExtensionForceFpCost);
                        if (dmg > 0)
                        {
                            PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                            PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                            TriggerEnemyHitFx(tgt, dmg, false, $"{actor.Name} casts Extension Arcana for {dmg} total damage!");
                        }
                        else
                        {
                            ShowProjectedPopup("NEED 25 FP!", new Color(1f, 0.55f, 0.35f), aPos);
                            _logLabel.Text = $"{actor.Name} needs 25 FP for Extension!";
                        }
                    }
                    break;
                }
                case Wild3BattleCommandKind.Focus:
                    battle.PartyFocus(step.ActorIndex);
                    ShowProjectedPopup("FOCUS +35 FP", new Color(0.55f, 0.88f, 1f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    _logLabel.Text = $"{actor.Name} focuses (+35 FP)!";
                    break;
                case Wild3BattleCommandKind.Wait:
                    ShowActionName("Wait");
                    battle.PartyWait(step.ActorIndex);
                    ShowProjectedPopup("WAIT +12 FP", new Color(0.55f, 0.88f, 1f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                    PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                    _logLabel.Text = $"{actor.Name} waits to charge Force Points (+12 FP)!";
                    break;
                case Wild3BattleCommandKind.Steal:
                {
                    int stolenId = battle.PartySteal(step.ActorIndex, tgt);
                    if (stolenId >= 0)
                    {
                        string itemName = _content.Catalog is { } stCat && stolenId < stCat.ItemNames.Count && stCat.ItemNames[stolenId].Length > 0
                            ? stCat.ItemNames[stolenId] : $"Item #{stolenId}";
                        string stoleMsg = RetailBattleCombatMessage(11, $" Stole {itemName}!", itemName).TrimStart();
                        ShowProjectedPopup(stoleMsg, new Color(1f, 0.90f, 0.30f), tPos);
                        PlayBattleUiSfx(Wild3Executable.ItemGetSfxId);
                        _logLabel.Text = $"{actor.Name}: {stoleMsg}";
                    }
                    else
                    {
                        string tgtName = tgt >= 0 && tgt < battle.Enemies.Count ? battle.Enemies[tgt].Name : "Enemy";
                        bool emptyTarget = tgt >= 0 && tgt < battle.Enemies.Count && (battle.Enemies[tgt].Stolen || battle.Enemies[tgt].StealItemId < 0);
                        ShowProjectedPopup("MISS!", new Color(0.70f, 0.76f, 0.88f), tPos);
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = emptyTarget ? $"{tgtName}{RetailBattleCombatMessage(12, " doesn't have anything!")}" : $"{actor.Name} failed to steal!";
                    }
                    break;
                }
                case Wild3BattleCommandKind.Mystic:
                {
                    int mysticItem = step.Param > 0 && _content.World.GetItemCount(step.Param) > 0
                        ? step.Param : battle.SelectBestMysticItem();
                    Wild3Element gemElem = mysticItem >= 0 ? Wild3Battle.ResolveElementalGemElement(mysticItem) : Wild3Element.None;
                    Wild3Element keyAtkElem = mysticItem == Wild3ItemIds.KizimFire ? Wild3Element.Fire
                        : mysticItem == Wild3ItemIds.AndroSeal ? Wild3Element.Dark : Wild3Element.None;
                    Wild3Element ringElem = mysticItem >= 0 ? Wild3World.ResolveElementalRingElement(mysticItem) : Wild3Element.None;
                    Wild3Status wardGearMask = mysticItem >= 0 ? Wild3World.ResolveMysticWardGearCureMask(mysticItem) : Wild3Status.None;
                    int amt = mysticItem >= 0 ? battle.PartyMystic(step.ActorIndex, mysticItem) : 0;
                    Vector3 aPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    string itemLabel = _content.Catalog is { ItemNames: { } iNames } && mysticItem >= 0 && mysticItem < iNames.Count && iNames[mysticItem].Length > 0
                        ? iNames[mysticItem] : $"Item #{mysticItem}";
                    if (amt > 0 || ((gemElem != Wild3Element.None || keyAtkElem != Wild3Element.None) && battle.LastElementalAffinity is Wild3Affinity.Null or Wild3Affinity.Absorb or Wild3Affinity.Active50 or Wild3Affinity.Active100))
                    {
                        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                        if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    }
                    if (gemElem != Wild3Element.None || keyAtkElem != Wild3Element.None)
                    {
                        Wild3Element fxElem = gemElem != Wild3Element.None ? gemElem : keyAtkElem;
                        if (fxElem == Wild3Element.Fire) TriggerFirePillarFx(tPos);
                        else TriggerElementalSheetFx(fxElem, isHeal: false, tPos);
                        if (amt > 0) TriggerEnemyHitFx(tgt, amt, battle.LastElementalAffinity == Wild3Affinity.Weak, $"{actor.Name} invokes Mystic {itemLabel} for {amt} total damage!");
                        else
                        {
                            bool isAct = battle.LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100;
                            string affTxt = battle.LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : isAct ? "ACTIVE!" : "NO EFFECT!";
                            ShowProjectedPopup(affTxt, isAct ? new Color(1f, 0.72f, 0.25f) : new Color(0.65f, 0.72f, 0.85f), tPos);
                            _logLabel.Text = isAct && tgt >= 0 && tgt < battle.Enemies.Count ? $"{battle.Enemies[tgt].Name}{RetailBattleCombatMessage(19, "'s ability surged!")}" : $"{actor.Name}'s Mystic {itemLabel} — {affTxt}";
                        }
                    }
                    else if (amt <= 0)
                    {
                        ShowProjectedPopup("NO EFFECT!", new Color(1f, 0.55f, 0.35f), aPos);
                        _logLabel.Text = $"{actor.Name} needs 25 FP and a valid Mystic target!";
                    }
                    else if (mysticItem == Wild3ItemIds.TinyFlower)
                    {
                        ShowProjectedPopup("PARTY LUCK UP!", new Color(1f, 0.92f, 0.45f), aPos);
                        TriggerGlowLightFx(aPos, new Color(1f, 0.92f, 0.45f, 0.92f));
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Tiny Flower — {RetailBattleStatEffectMessage(22, "LCK increased by one level.")}";
                    }
                    else if (mysticItem == Wild3ItemIds.Ambrosia)
                    {
                        TriggerGlowLightFx(aPos, new Color(0.55f, 1.0f, 0.68f, 0.92f));
                        ShowProjectedPopup("MYSTIC FULL RESTORE!", new Color(0.45f, 1.0f, 0.65f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Ambrosia — entire party fully restored!";
                    }
                    else if (mysticItem == Wild3ItemIds.ReviveFruit)
                    {
                        TriggerGlowLightFx(aPos, new Color(1.0f, 0.92f, 0.45f, 0.92f));
                        ShowProjectedPopup("MYSTIC REVIVE ALL!", new Color(1f, 0.92f, 0.35f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Revive Fruit (+{amt} total HP)!";
                    }
                    else if (mysticItem is Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot)
                    {
                        TriggerGlowLightFx(aPos, new Color(1.0f, 0.85f, 0.35f, 0.92f));
                        ShowProjectedPopup($"+{amt} FP ALL!", new Color(1f, 0.88f, 0.30f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Carrot (+{amt} total party FP)!";
                    }
                    else if (mysticItem == Wild3ItemIds.LuckyCard)
                    {
                        TriggerGlowLightFx(aPos, new Color(1.0f, 0.95f, 0.40f, 0.92f));
                        ShowProjectedPopup("2x EXP!", new Color(1f, 0.92f, 0.32f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Lucky Card (2x EXP)!";
                    }
                    else if (mysticItem == Wild3ItemIds.GellaCard)
                    {
                        TriggerGlowLightFx(aPos, new Color(1.0f, 0.90f, 0.30f, 0.92f));
                        ShowProjectedPopup("2x GELLA!", new Color(1f, 0.88f, 0.28f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic Gella Card (2x Gella)!";
                    }
                    else if (ringElem != Wild3Element.None)
                    {
                        TriggerElementalSheetFx(ringElem, isHeal: true, aPos);
                        ShowProjectedPopup($"ALL {ringElem.ToString().ToUpperInvariant()}!", new Color(0.65f, 0.95f, 1f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic {itemLabel} — {RetailBattleCombatMessage(39, $"{ringElem} elemental properties added!", ringElem.ToString())}";
                    }
                    else if (mysticItem == Wild3ItemIds.Teardrop)
                    {
                        TriggerGlowLightFx(aPos, new Color(0.42f, 1.0f, 0.78f, 0.95f));
                        ShowProjectedPopup($"+{amt} HP", new Color(0.42f, 1.0f, 0.78f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic {itemLabel} — party healed +{amt} HP!";
                    }
                    else if (mysticItem == Wild3ItemIds.ArkScepter)
                    {
                        TriggerGlowLightFx(aPos, new Color(0.88f, 0.72f, 1.0f, 0.95f));
                        ShowProjectedPopup("ARK SCEPTER!", new Color(0.92f, 0.78f, 1.0f), aPos);
                        PlayBattleSfx(0x2006);
                        string rSum = battle.LastRandomizerArcanaSummary;
                        _logLabel.Text = rSum.Length > 0 ? $"{actor.Name} invokes Mystic {itemLabel} — {rSum}" : $"{actor.Name} invokes Mystic {itemLabel}!";
                    }
                    else if (mysticItem == Wild3ItemIds.Bone)
                    {
                        TriggerGlowLightFx(aPos, new Color(1.0f, 0.92f, 0.45f, 0.92f));
                        ShowProjectedPopup("RFX & LUCK UP!", new Color(1.0f, 0.92f, 0.45f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic {itemLabel} — party RFX & Luck surged!";
                    }
                    else if (wardGearMask != Wild3Status.None || Wild3World.ResolveStatusCureMask(mysticItem) != Wild3Status.None)
                    {
                        TriggerGlowLightFx(aPos, new Color(0.45f, 0.96f, 0.92f, 0.92f));
                        ShowProjectedPopup("CONDITION GREEN!", new Color(0.45f, 0.95f, 0.92f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic {itemLabel} (cured {amt} allies)!";
                    }
                    else
                    {
                        TriggerGlowLightFx(aPos, new Color(0.42f, 0.96f, 0.62f, 0.92f));
                        ShowProjectedPopup($"+{amt} HP", new Color(0.40f, 0.95f, 0.72f), aPos);
                        PlayBattleSfx(0x2006);
                        _logLabel.Text = $"{actor.Name} invokes Mystic! Party healed +{amt} HP!";
                    }
                    break;
                }
                case Wild3BattleCommandKind.Reload:
                    battle.PartyReload(step.ActorIndex);
                    ShowProjectedPopup("RELOAD!", new Color(0.55f, 0.88f, 1f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)]);
                    PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
                    _logLabel.Text = $"{actor.Name} reloads ARM ({actor.Bullets}/{actor.MaxBullets})!";
                    break;
                case Wild3BattleCommandKind.Guard:
                {
                    int fpBeforeGuard = actor.Fp;
                    battle.PartyGuard(step.ActorIndex);
                    int fpGained = Math.Max(actor.Fp - fpBeforeGuard, _roundStartGuardFpGained.Remove(step.ActorIndex, out int rsFp) ? rsFp : 0);
                    Vector3 gPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    // SCUS_972.03 0x00151764 / 0x002157A8 / 0x00217B84: Guard has 0 base FP; only #51 Force Charge grants +25 FP on foot.
                    string guardPopup = (battle.IsSandcraftBattle || battle.IsLombardiaBattle)
                        ? "GUARD"
                        : (fpGained > 0 ? $"DEFEND +{fpGained} FP" : "DEFEND +RELOAD");
                    ShowProjectedPopup(guardPopup, new Color(0.55f, 0.88f, 1f), gPos);
                    TriggerGuardShieldFx(gPos);
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                    _logLabel.Text = fpGained > 0 ? $"{actor.Name} defends and charges +{fpGained} FP!" : $"{actor.Name} takes a defensive stance!";
                    break;
                }
                case Wild3BattleCommandKind.Item:
                {
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    Vector3 aPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(actor), 0, 3)];
                    Wild3Element gemElem = Wild3Battle.ResolveElementalGemElement(step.Param);
                    if (gemElem != Wild3Element.None)
                    {
                        int gemDmg = battle.PartyUseElementalGem(step.ActorIndex, step.Param, tgt);
                        if (gemElem == Wild3Element.Fire) TriggerFirePillarFx(tPos);
                        else TriggerElementalSheetFx(gemElem, isHeal: false, tPos);
                        if (gemDmg > 0) TriggerEnemyHitFx(tgt, gemDmg, battle.LastElementalAffinity == Wild3Affinity.Weak, $"{actor.Name} threw a {gemElem} Gem for {gemDmg}!");
                        else
                        {
                            bool isAct = battle.LastElementalAffinity is Wild3Affinity.Active50 or Wild3Affinity.Active100;
                            string affTxt = battle.LastElementalAffinity == Wild3Affinity.Absorb ? "ABSORBED!" : isAct ? "ACTIVE!" : "NO EFFECT!";
                            ShowProjectedPopup(affTxt, isAct ? new Color(1f, 0.72f, 0.25f) : new Color(0.65f, 0.72f, 0.85f), tPos);
                            PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                            _logLabel.Text = isAct && tgt >= 0 && tgt < battle.Enemies.Count ? $"{battle.Enemies[tgt].Name}{RetailBattleCombatMessage(19, "'s ability surged!")}" : $"{actor.Name}'s {gemElem} Gem was {affTxt}";
                        }
                    }
                    else if (step.Param == Wild3ItemIds.TeleportOrb)
                    {
                        bool escaped = battle.PartyEscapeWithTeleportOrb();
                        ShowProjectedPopup(escaped ? "BLOWN AWAY!" : "NO EFFECT!", escaped ? new Color(0.55f, 0.90f, 1f) : new Color(1f, 0.45f, 0.35f), aPos);
                        PlayBattleUiSfx(escaped ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = escaped ? $"{actor.Name} escaped with Teleport Orb!" : "Teleport Orb had no effect!";
                    }
                    else if (step.Param == Wild3ItemIds.TinyFlower)
                    {
                        int lTarget = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        bool ok = battle.PartyUseTinyFlower(step.ActorIndex, lTarget);
                        Wild3PartyMember lMember = _content.World.Party[lTarget];
                        Vector3 lPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(lMember), 0, 3)];
                        ShowProjectedPopup(ok ? $"LUCK: {lMember.Luck.ToString().ToUpperInvariant()}!" : "NO EFFECT!", new Color(1f, 0.92f, 0.45f), lPos);
                        if (ok) TriggerGlowLightFx(lPos, new Color(1f, 0.92f, 0.45f, 0.92f));
                        else PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = ok ? $"{lMember.Name}'s {RetailBattleStatEffectMessage(22, "LCK increased by one level.")}" : $"{lMember.Name}'s Luck is already Best!";
                    }
                    else if (step.Param is Wild3ItemIds.MiniCarrot or Wild3ItemIds.FullCarrot)
                    {
                        int cTarget = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        bool ok = battle.PartyUseCarrot(step.ActorIndex, step.Param, cTarget);
                        Wild3PartyMember cMember = _content.World.Party[cTarget];
                        Vector3 cPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(cMember), 0, 3)];
                        string pop = ok ? (step.Param == Wild3ItemIds.FullCarrot ? "+100 FP!" : "+25 FP!") : "NO EFFECT!";
                        ShowProjectedPopup(pop, new Color(1f, 0.85f, 0.35f), cPos);
                        if (!ok) PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = ok ? $"{actor.Name} restored {cMember.Name}'s Force Points!" : $"{cMember.Name}'s FP is already full!";
                    }
                    else if (step.Param == Wild3ItemIds.LuckyCard)
                    {
                        int lcTarget = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        bool ok = battle.PartyUseLuckyCard(step.ActorIndex, lcTarget);
                        ShowProjectedPopup(ok ? "LUCKY CARD! 2x EXP" : "NO EFFECT!", new Color(1f, 0.90f, 0.32f), aPos);
                        if (!ok) PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = ok ? $"{actor.Name} used a Lucky Card on {_content.World.Party[lcTarget].Name} (2x EXP)!" : "Lucky Card is already active!";
                    }
                    else if (step.Param == Wild3ItemIds.GellaCard)
                    {
                        int gcTarget = step.TargetIndex >= 0 && step.TargetIndex < battle.Enemies.Count && battle.Enemies[step.TargetIndex].Alive ? step.TargetIndex : -1;
                        bool ok = battle.PartyUseGellaCard(step.ActorIndex, gcTarget);
                        ShowProjectedPopup(ok ? "GELLA CARD! 2x GELLA" : "NO EFFECT!", new Color(1f, 0.90f, 0.32f), aPos);
                        if (!ok) PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = ok ? $"{actor.Name} used a Gella Card (2x Gella)!" : "Gella Card is already active!";
                    }
                    else if (step.Param != Wild3ItemIds.Ambrosia && Wild3World.ResolveStatusCureMask(step.Param) is var cureMask && cureMask != Wild3Status.None)
                    {
                        int stTarget = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count ? step.AllyTargetIndex : step.ActorIndex;
                        if (_content.World.Party[stTarget].Hp <= 0 || (_content.World.Party[stTarget].Status & cureMask) == Wild3Status.None)
                        {
                            for (int pi = 0; pi < _content.World.Party.Count; pi++)
                                if (_content.World.Party[pi].Hp > 0 && (_content.World.Party[pi].Status & cureMask) != Wild3Status.None)
                                { stTarget = pi; break; }
                        }
                        bool cured = battle.PartyCureStatusItem(step.Param, stTarget);
                        Vector3 stPos = _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[stTarget]), 0, 3)];
                        ShowProjectedPopup(cured ? "CONDITION GREEN!" : "NO EFFECT!", new Color(0.45f, 0.95f, 0.92f), stPos);
                        if (!cured) PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = cured ? $"{actor.Name} cured {_content.World.Party[stTarget].Name}!" : $"{actor.Name}'s remedy had no effect.";
                    }
                    else
                    {
                        bool hasHealAlly = step.AllyTargetIndex >= 0 && step.AllyTargetIndex < _content.World.Party.Count;
                        int healTarget = hasHealAlly ? step.AllyTargetIndex : step.ActorIndex;
                        if (step.Param is Wild3ItemIds.ReviveFruit or Wild3ItemIds.Ambrosia)
                        {
                            if (_content.World.Party[healTarget].Hp > 0)
                            {
                                for (int pi = 0; pi < _content.World.Party.Count; pi++)
                                    if (_content.World.Party[pi].Hp <= 0) { healTarget = pi; break; }
                            }
                        }
                        else if (!hasHealAlly || _content.World.Party[healTarget].Hp <= 0)
                        {
                            float lowRatio = 2f;
                            for (int pi = 0; pi < _content.World.Party.Count; pi++)
                            {
                                var pm = _content.World.Party[pi];
                                if (pm.Hp > 0 && (float)pm.Hp / pm.MaxHp < lowRatio) { lowRatio = (float)pm.Hp / pm.MaxHp; healTarget = pi; }
                            }
                        }
                        if (step.AllyTargetIndex == -2)
                        {
                            int amtEn = battle.PartyUseHealItemOnEnemy(step.ActorIndex, step.Param, tgt);
                            if (amtEn < 0)
                                TriggerEnemyHitFx(tgt, -amtEn, true, $"{actor.Name}'s item struck Undead {battle.Enemies[tgt].Name} for {-amtEn}!");
                            else
                            {
                                ShowProjectedPopup(amtEn > 0 ? $"+{amtEn}" : "HEALED", new Color(0.35f, 0.96f, 0.55f), tPos);
                                _logLabel.Text = $"{actor.Name} used item on {battle.Enemies[tgt].Name} (+{amtEn} HP)!";
                            }
                        }
                        else
                        {
                            int amt = battle.PartyUseItem(step.Param, healTarget, step.ActorIndex);
                            ShowProjectedPopup(amt > 0 ? $"+{amt}" : "NO EFFECT", new Color(0.35f, 0.96f, 0.55f), _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[healTarget]), 0, 3)]);
                            if (amt <= 0) PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                            _logLabel.Text = amt > 0 ? $"{actor.Name} healed {_content.World.Party[healTarget].Name} for +{amt} HP!" : $"{actor.Name}'s item had no effect.";
                        }
                    }
                    break;
                }
                case Wild3BattleCommandKind.Escape:
                {
                    Vector3 escapePosition = _partyDrifters3D[DrifterMeshIndex(actor)].Position;
                    TriggerGunsmokeFx(escapePosition + new Vector3(0f, 2.5f, 0f));
                    if (battle.PartyEscape(step.ActorIndex))
                    {
                        ShowProjectedPopup("ESCAPED!", new Color(0.55f, 0.90f, 1f), escapePosition);
                        PlayBattleUiSfx(Wild3Executable.EncounterCancelSfxId);
                        _logLabel.Text = _content.World.Party.Count > 1
                            ? $"{actor.Name}{RetailBattleCombatMessage(14, " and company escapes!")}"
                            : $"{actor.Name}{RetailBattleCombatMessage(13, " escapes!")}";
                    }
                    else
                    {
                        string escFail = battle.IsBossBattle
                            ? RetailBattleCombatMessage(36, "You can't escape from this battle!")
                            : RetailBattleCombatMessage(18, "Couldn't escape!");
                        ShowProjectedPopup("NO EFFECT!", new Color(1f, 0.45f, 0.35f), escapePosition);
                        PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                        _logLabel.Text = escFail;
                    }
                    break;
                }
            }
            if (battle.LastEnemyCounterActionId >= 0 && battle.LastEnemyCounterEnemyIndex >= 0 && battle.LastEnemyCounterEnemyIndex < battle.Enemies.Count)
            {
                Wild3Enemy counterEnemy = battle.Enemies[battle.LastEnemyCounterEnemyIndex];
                string cName = !string.IsNullOrEmpty(battle.LastEnemyCounterActionName) ? battle.LastEnemyCounterActionName : "Counter";
                ShowActionName($"COUNTER: {cName}");
                int cTarget = battle.LastEnemyCounterTargetIndex;
                Vector3 cPos = cTarget >= 0 && cTarget < _content.World.Party.Count
                    ? _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[cTarget]), 0, 3)]
                    : _cfPartyPos[0];
                if (battle.LastReflectedDamage > 0)
                {
                    Vector3 cePos = battle.LastEnemyCounterEnemyIndex < _cfEnemyPos.Count ? _cfEnemyPos[battle.LastEnemyCounterEnemyIndex] : new Vector3(0f, 0f, EnemyLine);
                    ShowProjectedPopup($"REFLECT -{battle.LastReflectedDamage}!", new Color(0.45f, 0.94f, 1.0f), cePos);
                    PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                    _logLabel.Text = $"{counterEnemy.Name}'s counter {cName} bounced back for {battle.LastReflectedDamage}!";
                }
                else if (battle.LastEnemyCounterDamage > 0)
                {
                    ShowProjectedPopup($"-{battle.LastEnemyCounterDamage}", new Color(1f, 0.35f, 0.25f), cPos);
                    TriggerRetailActionVfx(battle.LastEnemyCounterActionId, cPos);
                    PlayActionSfx(battle.LastEnemyCounterActionId, fallbackBattleSfx: 1);
                    if (battle.LastDistortionBarrierAbsorbed > 0)
                    {
                        TriggerGuardShieldFx(cPos);
                        PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                    }
                    _logLabel.Text = $"{counterEnemy.Name} counters with {cName} for {battle.LastEnemyCounterDamage}!";
                }
                else if (battle.LastDistortionBarrierAbsorbed > 0)
                {
                    TriggerGuardShieldFx(cPos);
                    ShowProjectedPopup("DISTORTION!", new Color(0.55f, 0.86f, 1.0f), cPos);
                    PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                    _logLabel.Text = $"Distortion Barrier absorbed {counterEnemy.Name}'s counter {cName} ({battle.LastDistortionBarrierAbsorbed} damage)!";
                }
                else
                {
                    _logLabel.Text = $"{counterEnemy.Name} counters with {cName}!";
                }
            }
        }
        else
        {
            Wild3Enemy en = battle.Enemies[step.ActorIndex];
            Wild3PartyMember victim = _content.World.Party[step.TargetIndex];
            int vMeshIdx = DrifterMeshIndex(victim);
            Vector3 vPos = vMeshIdx >= 0 && vMeshIdx < 4 ? _cfPartyPos[vMeshIdx] : new Vector3(0f, 0f, 8f);
            Vector3 ePos = step.ActorIndex < _cfEnemyPos.Count ? _cfEnemyPos[step.ActorIndex] : new Vector3(0f, 0f, EnemyLine);
            int prevVictimHp = victim.Hp;
            int dmg = battle.EnemyTakeTurn(step.ActorIndex, step.TargetIndex);
            if (step.ActorIndex < _enemyAnimClip.Count && en.Alive)
                StartEnemyActionAnim(step.ActorIndex, battle.LastEnemyActionAnimId, 0.60f);
            // SCUS_972.03 0x0014AE3C: BTLMON ActionSlot +0x16 ApproachMode 1/2 lunges melee attackers toward victim; 0 casts in place.
            if (battle.LastEnemyActionApproachMode is 1 or 2 && en.Alive && step.ActorIndex < _cfEnemyPos.Count && step.ActorIndex < _cfEnemyGoal.Count)
            {
                Vector3 homePos = _cfEnemyPos[step.ActorIndex];
                _cfEnemyPos[step.ActorIndex] = homePos.Lerp(vPos, 0.52f);
                _cfEnemyGoal[step.ActorIndex] = homePos;
            }
            string actionBanner = !string.IsNullOrEmpty(battle.LastEnemyActionName)
                ? battle.LastEnemyActionName
                : (en.Actions.Count > 0 ? en.Actions[0] : "");
            if (actionBanner.Length > 0) ShowActionName(actionBanner);
            if (battle.LastExploderDetonated)
            {
                PlayBattleCoreSfx(Wild3Battle.RetailExploderDetonateSfxId);
                ShowProjectedPopup($"EXPLODER -{battle.LastExploderBlastDamage}!", new Color(1.0f, 0.45f, 0.20f), ePos);
                _logLabel.Text = $"{en.Name}{RetailBattleCombatMessage(10, "'s fighting fury explodes!")} (-{battle.LastExploderBlastDamage})";
            }
            else if (battle.LastAttackBlocked)
            {
                bool isArcanaBlk = battle.LastAttackBlockedByArcana;
                string blkName = isArcanaBlk ? "Arcana Blocker" : "ATT Blocker";
                TriggerGuardShieldFx(vPos);
                ShowProjectedPopup(isArcanaBlk ? "ARCANA BLOCKER!" : "ATT BLOCKER!", new Color(0.45f, 0.94f, 1.0f), vPos);
                PlayBattleCoreSfx(Wild3Battle.RetailDefendGuardSfxId);
                _logLabel.Text = $"{victim.Name} blocked {en.Name}'s {(isArcanaBlk ? "magic" : "attack")} with {blkName}!";
            }
            else if (battle.LastReflectedDamage > 0)
            {
                ShowProjectedPopup($"REFLECT -{battle.LastReflectedDamage}!", new Color(0.45f, 0.94f, 1.0f), ePos);
                PlayBattleCoreSfx(Wild3Battle.RetailReflectSfxId);
                _logLabel.Text = $"{victim.Name} reflected {en.Name}'s magic for {battle.LastReflectedDamage}!";
            }
            else if (battle.LastAttackEvaded)
            {
                ShowProjectedPopup("MISS!", new Color(0.55f, 0.90f, 1.0f), vPos);
                if (vMeshIdx >= 0 && vMeshIdx < 4)
                {
                    _drifterClip[vMeshIdx] = Wild3DrifterBattleClip.Dodge;
                    _drifterClipDuration[vMeshIdx] = 0.45f;
                    _drifterClipTimer[vMeshIdx] = 0.45f;
                }
                _logLabel.Text = $"{victim.Name} evaded {en.Name}'s attack!";
            }
            else if (dmg > 0)
            {
                ShowProjectedPopup(battle.LastEnemyActionHitCount > 1 ? $"-{dmg} ({battle.LastEnemyActionHitCount} HITS!)" : $"-{dmg}", new Color(1.0f, 0.36f, 0.28f), vPos);
                if (battle.LastEnemyActionId >= 0)
                    TriggerRetailActionVfx(battle.LastEnemyActionId, vPos);
                if (battle.LastEnemyActionId >= 0 && PlayActionSfx(battle.LastEnemyActionId, fallbackBattleSfx: -1))
                {
                    // Played exact per-action BTLODT/BTLSE SShd SFX.
                }
                else
                {
                    PlayMonsterSfx(en.MonsterId, slot: 0, fallbackBattleSfx: 2);
                }
                if (battle.LastDistortionBarrierAbsorbed > 0)
                {
                    TriggerGuardShieldFx(vPos);
                    PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                }
                if (battle.IsHorsebackBattle && prevVictimHp > 0 && victim.Hp <= 0
                    && (battle.LastEnemyActionId < 0 || battle.GetActionRecord(battle.LastEnemyActionId) is { Kind: 0 }))
                    PlayBattleCoreSfx(Wild3Battle.RetailHorsebackDrifterKoSfxId);
                if (vMeshIdx >= 0 && vMeshIdx < 4)
                {
                    _drifterClip[vMeshIdx] = Wild3DrifterBattleClip.Hurt;
                    _drifterClipDuration[vMeshIdx] = 0.50f;
                    _drifterClipTimer[vMeshIdx] = 0.50f;
                }
                if (_impactBurst3D is not null)
                {
                    _impactBurst3D.Position = vPos + new Vector3(0f, 4.2f, 0f);
                    _impactBurst3D.Visible = true;
                    _impactBurstTimer = 0.38f;
                }
                string hitSummary = battle.LastArcanaDisasterHitCount > 0
                    ? $"{en.Name} unleashes {(string.IsNullOrEmpty(battle.LastEnemyActionName) ? "Arcana Disaster" : battle.LastEnemyActionName)} ({battle.LastArcanaDisasterHitCount} elemental strikes, {dmg} total)!"
                    : battle.LastCounterDamage > 0
                        ? $"{en.Name} hits {victim.Name} for {dmg}! (COUNTER -{battle.LastCounterDamage}!)"
                        : $"{en.Name} hits {victim.Name} for {dmg}!";
                if (battle.LastArcanaDisasterHitCount > 0)
                {
                    TriggerGlowLightFx(vPos, new Color(0.95f, 0.45f, 1.0f, 0.92f));
                    ShowProjectedPopup("ARCANA DISASTER!", new Color(1.0f, 0.55f, 0.95f), vPos);
                }
                if (battle.LastCounterDamage > 0)
                    ShowProjectedPopup($"COUNTER -{battle.LastCounterDamage}!", new Color(1.0f, 0.86f, 0.30f), ePos);
                if (battle.LastDefenderCoverIndex >= 0 && battle.LastDefenderCoverIndex < _content.World.Party.Count)
                {
                    Wild3PartyMember coverAlly = _content.World.Party[battle.LastDefenderCoverIndex];
                    TriggerGuardShieldFx(vPos);
                    hitSummary = $"{coverAlly.Name} covers {victim.Name}! {hitSummary}";
                }
                if (battle.LastAttackResurrected)
                {
                    TriggerGlowLightFx(vPos, new Color(1.0f, 0.94f, 0.45f, 0.92f));
                    ShowProjectedPopup("RESURRECTION!", new Color(0.35f, 0.96f, 0.55f), vPos);
                    hitSummary += $" {victim.Name}{RetailBattleStatEffectMessage(24, " revitalized!")}";
                }
                else if (battle.LastSosSupportTriggered)
                {
                    TriggerGuardShieldFx(vPos);
                    hitSummary += " SOS Support activated!";
                }
                else if (prevVictimHp * 4 > victim.MaxHp && victim.Hp > 0 && victim.Hp * 4 <= victim.MaxHp)
                {
                    hitSummary += $" {victim.Name}{RetailBattleCombatMessage(2, " is in danger!")}";
                }
                if (battle.LastEnemyDrainedExp > 0)
                    hitSummary += $" {victim.Name}{RetailBattleCombatMessage(58, "'s EXP decreased!")}";
                if (battle.LastEnemyDrainedFp > 0)
                    hitSummary += $" (-{battle.LastEnemyDrainedFp} FP)";
                if (battle.LastEnemyErasedPartyBuffs)
                    hitSummary += $" {RetailBattleStatEffectMessage(29, $"Nullified {victim.Name}'s Arcana effect!", victim.Name)}";
                if (battle.LastEnemyAppliedDebuffBits != 0)
                    hitSummary += $" {FormatRetailPartyDebuffMessage(victim.Name, battle.LastEnemyAppliedDebuffBits)}";
                if (battle.LastEnemyInflictedStatus != Wild3Status.None)
                    hitSummary += battle.LastEnemyInflictedStatus.HasFlag(Wild3Status.Amnesia)
                        ? $" {victim.Name}{RetailBattleCombatMessage(15, "'s ability is sealed away!")}"
                        : $" ({battle.LastEnemyInflictedStatus})";
                if (battle.LastEnemyFriendlyFireDamage > 0)
                    hitSummary += $" (Quake hit enemies for {battle.LastEnemyFriendlyFireDamage}!)";
                if (battle.LastEnemyCuredPartyStatus != Wild3Status.None)
                    hitSummary += $" (Cured {battle.LastEnemyCuredPartyStatus}!)";
                if (battle.LastEnemyFled)
                {
                    ShowProjectedPopup("ESCAPED!", new Color(0.85f, 0.85f, 0.95f), ePos);
                    hitSummary += $" {en.Name}{RetailBattleCombatMessage(13, " escapes!")}";
                }
                _logLabel.Text = hitSummary;
            }
            else if (battle.LastDistortionBarrierAbsorbed > 0)
            {
                TriggerGuardShieldFx(vPos);
                ShowProjectedPopup("DISTORTION!", new Color(0.55f, 0.86f, 1.0f), vPos);
                PlayBattleCoreSfx(Wild3Battle.RetailDistortionBarrierAbsorbSfxId);
                _logLabel.Text = $"{victim.Name}'s Distortion Barrier absorbed {battle.LastDistortionBarrierAbsorbed} damage!";
            }
            else if (battle.LastEnemyEjectedParty)
            {
                TriggerGlowLightFx(vPos, new Color(0.75f, 0.45f, 1.0f, 0.92f));
                ShowProjectedPopup("EJECTED!", new Color(0.85f, 0.55f, 1.0f), vPos);
                PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
                _logLabel.Text = $"{en.Name} casts {(string.IsNullOrEmpty(battle.LastEnemyActionName) ? "Eject" : battle.LastEnemyActionName)}! The party is ejected from the area!";
            }
            else if (battle.LastEnemyStolenItemId >= 0)
            {
                string stolenItem = _content.Catalog is { } sCat && battle.LastEnemyStolenItemId < sCat.ItemNames.Count && sCat.ItemNames[battle.LastEnemyStolenItemId].Length > 0
                    ? sCat.ItemNames[battle.LastEnemyStolenItemId] : $"Item #{battle.LastEnemyStolenItemId}";
                ShowProjectedPopup("STOLEN!", new Color(1.0f, 0.65f, 0.28f), vPos);
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                string msg = $"{stolenItem}{RetailBattleCombatMessage(21, " was stolen!")}";
                if (battle.LastEnemyFled)
                {
                    ShowProjectedPopup("ESCAPED!", new Color(0.85f, 0.85f, 0.95f), ePos);
                    msg += $" {en.Name}{RetailBattleCombatMessage(13, " escapes!")}";
                }
                _logLabel.Text = msg;
            }
            else if (battle.LastEnemyStolenGella > 0)
            {
                ShowProjectedPopup($"-{battle.LastEnemyStolenGella}G", new Color(1.0f, 0.65f, 0.28f), vPos);
                PlayBattleUiSfx(Wild3Executable.UiErrorSfxId);
                string msg = $"{battle.LastEnemyStolenGella}{RetailBattleCombatMessage(22, " Gella were stolen!")}";
                if (battle.LastEnemyFled)
                {
                    ShowProjectedPopup("ESCAPED!", new Color(0.85f, 0.85f, 0.95f), ePos);
                    msg += $" {en.Name}{RetailBattleCombatMessage(13, " escapes!")}";
                }
                _logLabel.Text = msg;
            }
            else if (battle.LastEnemyFled)
            {
                ShowProjectedPopup("ESCAPED!", new Color(0.85f, 0.85f, 0.95f), ePos);
                _logLabel.Text = $"{en.Name}{RetailBattleCombatMessage(13, " escapes!")}";
            }
            else if (battle.LastEnemyHealedHp > 0)
            {
                int allyIdx = battle.LastEnemyAllyTargetIndex >= 0 && battle.LastEnemyAllyTargetIndex < battle.Enemies.Count
                    ? battle.LastEnemyAllyTargetIndex : step.ActorIndex;
                Wild3Enemy allyEn = battle.Enemies[allyIdx];
                Vector3 allyPos = allyIdx >= 0 && allyIdx < _cfEnemyPos.Count ? _cfEnemyPos[allyIdx] : ePos;
                ShowProjectedPopup($"+{battle.LastEnemyHealedHp} HP", new Color(0.35f, 0.96f, 0.55f), allyPos);
                TriggerGlowLightFx(allyPos, new Color(0.45f, 1.0f, 0.62f, 0.90f));
                _logLabel.Text = $"{allyEn.Name} recovers {battle.LastEnemyHealedHp} HP!";
            }
            else if (battle.LastFortressRestricted)
            {
                ShowProjectedPopup("MALFUNCTION!", new Color(1.0f, 0.55f, 0.30f), ePos);
                _logLabel.Text = $"{RetailBattleCombatMessage(57, "Malfunction confirmed... {Fortress of the Gods} restricted.")} {RetailBattleCombatMessage(55, "Malfunction protection system initiating... Power at 0%.")}";
            }
            else if (battle.LastNegaFilgaiaElementGroup is >= 0 and <= 3)
            {
                int g = battle.LastNegaFilgaiaElementGroup;
                string grpText = RetailBattleCombatMessage(48 + g, g switch { 0 => "Fire/Wind", 1 => "Light/Thunder", 2 => "Ice/Earth", _ => "Dark/Water" });
                TriggerGlowLightFx(ePos, new Color(0.85f, 0.45f, 1.0f, 0.92f));
                ShowProjectedPopup(grpText.ToUpperInvariant(), new Color(0.85f, 0.55f, 1.0f), ePos);
                _logLabel.Text = $"{RetailBattleCombatMessage(45, "Nega Filgaia's ")}{grpText}{RetailBattleCombatMessage(46, " increased!")}";
            }
            else if (battle.LastEnemyActivatedZone != Wild3BattleFieldZone.None)
            {
                TriggerGlowLightFx(ePos, new Color(0.45f, 0.85f, 1.0f, 0.92f));
                ShowProjectedPopup(actionBanner.Length > 0 ? actionBanner.ToUpperInvariant() : "ZONE!", new Color(0.50f, 0.88f, 1.0f), ePos);
                _logLabel.Text = battle.LastEnemyActivatedZone == Wild3BattleFieldZone.AntiArcanaZone
                    ? RetailBattleNotice(3, "Arcana is sealed!")
                    : (battle.LastEnemyAppliedBuffBits != 0 ? FormatRetailEnemyBuffMessage(en.Name, battle.LastEnemyAppliedBuffBits) : $"{en.Name} activated {actionBanner}!");
            }
            else if (battle.LastEnemyShiftedWeakness != Wild3Element.None)
            {
                ShowProjectedPopup("SHIFT!", new Color(0.65f, 0.85f, 1.0f), ePos);
                string gainMsg = battle.LastEnemyGainedResistance != Wild3Element.None
                    ? RetailBattleCombatMessage(52, $"Gains resistance to {FormatRetailElementName(battle.LastEnemyGainedResistance)} element.", FormatRetailElementName(battle.LastEnemyGainedResistance)) + " "
                    : "";
                _logLabel.Text = gainMsg + RetailBattleCombatMessage(53, $"Loses resistance to {FormatRetailElementName(battle.LastEnemyShiftedWeakness)} element.", FormatRetailElementName(battle.LastEnemyShiftedWeakness));
            }
            else if (battle.LastEnemyAppliedBuffBits != 0)
            {
                int allyIdx = battle.LastEnemyAllyTargetIndex >= 0 && battle.LastEnemyAllyTargetIndex < battle.Enemies.Count
                    ? battle.LastEnemyAllyTargetIndex : step.ActorIndex;
                Wild3Enemy allyEn = battle.Enemies[allyIdx];
                Vector3 allyPos = allyIdx >= 0 && allyIdx < _cfEnemyPos.Count ? _cfEnemyPos[allyIdx] : ePos;
                if ((battle.LastEnemyAppliedBuffBits & 0x008A) != 0) TriggerGuardShieldFx(allyPos);
                else TriggerGlowLightFx(allyPos, new Color(1.0f, 0.78f, 0.32f, 0.90f));
                ShowProjectedPopup((battle.LastEnemyAppliedBuffBits & 0x0080) != 0 ? "REFLECT!" : "BUFF!", new Color(1.0f, 0.82f, 0.34f), allyPos);
                _logLabel.Text = FormatRetailEnemyBuffMessage(allyEn.Name, battle.LastEnemyAppliedBuffBits);
            }
            else if (battle.LastEnemyErasedPartyBuffs)
            {
                ShowProjectedPopup("ERASED!", new Color(0.85f, 0.55f, 1.0f), vPos);
                _logLabel.Text = RetailBattleStatEffectMessage(29, $"Nullified {victim.Name}'s Arcana effect!", victim.Name);
            }
            else if (battle.LastKirlianBusterTriggered)
            {
                ShowProjectedPopup("-MAX HP", new Color(0.95f, 0.35f, 0.65f), vPos);
                _logLabel.Text = $"{victim.Name}'s Max HP decreased!";
            }
            else if (battle.LastCombinedEnemyCount > 0)
            {
                TriggerGlowLightFx(ePos, new Color(0.95f, 0.65f, 0.25f, 0.92f));
                ShowProjectedPopup("COMBINE!", new Color(1.0f, 0.78f, 0.30f), ePos);
                _logLabel.Text = $"{en.Name}: {(actionBanner.Length > 0 ? actionBanner : "Combine Together")}!";
            }
            else if (battle.LastEqualizedTargetHealedHp > 0)
            {
                ShowProjectedPopup($"+{battle.LastEqualizedTargetHealedHp} HP", new Color(0.35f, 0.96f, 0.55f), vPos);
                TriggerGlowLightFx(vPos, new Color(0.45f, 1.0f, 0.62f, 0.90f));
                _logLabel.Text = $"{victim.Name} recovered {battle.LastEqualizedTargetHealedHp} HP!";
            }
            else if (battle.LastEnemyDrainedExp > 0)
            {
                ShowProjectedPopup("-EXP", new Color(0.95f, 0.50f, 0.95f), vPos);
                _logLabel.Text = $"{victim.Name}{RetailBattleCombatMessage(58, "'s EXP decreased!")}";
            }
            else if (battle.LastEnemyDrainedFp > 0)
            {
                ShowProjectedPopup($"-{battle.LastEnemyDrainedFp} FP", new Color(0.95f, 0.65f, 0.30f), vPos);
                _logLabel.Text = $"{victim.Name} lost {battle.LastEnemyDrainedFp} FP!";
            }
            else if (battle.LastEnemyAppliedDebuffBits != 0)
            {
                string debPop = battle.LastEnemyAppliedDebuffBits == 0x0040 ? "LCK DOWN!" : "DEBUFF!";
                ShowProjectedPopup(debPop, new Color(0.95f, 0.55f, 0.45f), vPos);
                _logLabel.Text = FormatRetailPartyDebuffMessage(victim.Name, battle.LastEnemyAppliedDebuffBits);
            }
            else if (battle.LastEnemyActionId == 753 && en.Airborne)
            {
                ShowProjectedPopup("FLOATING!", new Color(0.70f, 0.92f, 1.0f), ePos);
                _logLabel.Text = $"{en.Name}: {battle.LastEnemyActionName}";
            }
            else if (battle.LastEnemyInflictedStatus != Wild3Status.None)
            {
                ShowProjectedPopup(battle.LastEnemyInflictedStatus.ToString().ToUpperInvariant(), new Color(0.95f, 0.45f, 0.85f), vPos);
                _logLabel.Text = battle.LastEnemyInflictedStatus.HasFlag(Wild3Status.Amnesia)
                    ? $"{victim.Name}{RetailBattleCombatMessage(15, "'s ability is sealed away!")}"
                    : $"{victim.Name} is afflicted with {battle.LastEnemyInflictedStatus}!";
            }
            else if (en.Charged)
            {
                ShowProjectedPopup("CHARGING!", new Color(1.0f, 0.72f, 0.28f), ePos);
                _logLabel.Text = $"{en.Name}{RetailBattleCombatMessage(19, "'s ability surged!")}";
            }
            else if ((en.Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) != 0 || en.IsFullyBronzed)
            {
                ShowProjectedPopup("CANCELLED!", new Color(0.85f, 0.75f, 0.35f), ePos);
                _logLabel.Text = $"{en.Name}{RetailBattleCombatMessage(54, "'s action is cancelled!")}";
            }
            else if (battle.LastEnemyMessageOnly)
            {
                _logLabel.Text = actionBanner.Length > 0 ? $"{en.Name}: {actionBanner}" : $"{en.Name} watches carefully.";
            }
        }
        if (!string.IsNullOrEmpty(battle.LastBossGimmickNotice))
        {
            int gIdx = battle.LastBossGimmickEnemyIndex;
            Vector3 gPos = gIdx >= 0 && gIdx < _cfEnemyPos.Count ? _cfEnemyPos[gIdx] : new Vector3(0f, 0f, EnemyLine);
            ShowActionName(battle.LastBossGimmickNotice);
            ShowProjectedPopup("SHIFT!", new Color(1f, 0.78f, 0.32f), gPos);
            _logLabel.Text = battle.LastBossGimmickNotice;
            battle.ClearLastBossGimmick();
        }
        if (battle.LastTransformedEnemyIndex >= 0 && battle.LastTransformedEnemyIndex < battle.Enemies.Count)
        {
            Wild3Enemy shifted = battle.Enemies[battle.LastTransformedEnemyIndex];
            Vector3 sPos = battle.LastTransformedEnemyIndex < _cfEnemyPos.Count ? _cfEnemyPos[battle.LastTransformedEnemyIndex] : new Vector3(0f, 0f, EnemyLine);
            ShowProjectedPopup($"FORM {battle.LastTransformedFormIndex + 1}!", new Color(1f, 0.85f, 0.28f), sPos);
            ShowActionName($"{shifted.Name}: FORM {battle.LastTransformedFormIndex + 1}!");
            PlayMonsterSfx(shifted.MonsterId, slot: 2, fallbackBattleSfx: 2);
            int phaseTrack = Wild3BgmArchive.BeatricePhaseTrack(shifted.MonsterId);
            if (phaseTrack < 0 && shifted.Name.Contains("Beatrice", StringComparison.OrdinalIgnoreCase))
                phaseTrack = Wild3BgmArchive.BeatricePhaseTrack(120 + battle.LastTransformedFormIndex * 2);
            if (phaseTrack >= 0)
            {
                if (Wild3World.BattleBgmRegister < _content.World.ScriptRegisters.Count)
                    _content.World.ScriptRegisters[Wild3World.BattleBgmRegister] = phaseTrack;
                PlayBgmTrack(phaseTrack, updateCombatTrack: true);
            }
            if (_impactBurst3D is not null)
            {
                _impactBurst3D.Position = sPos + new Vector3(0f, 5.2f, 0f);
                _impactBurst3D.Visible = true;
                _impactBurstTimer = 0.55f;
            }
            battle.ClearLastTransformation();
        }
        RefreshView();
    }

    private void TriggerGuardShieldFx(Vector3 worldPos)
    {
        if (_guardShield3D is null) return;
        _guardShield3D.Position = worldPos + new Vector3(0f, 4.2f, -2.2f);
        _guardShield3D.Visible = true;
        _guardShieldTimer = 0.55f;
    }

    private void TriggerGunsmokeFx(Vector3 worldPos)
    {
        if (_gunsmoke3D is null) return;
        _gunsmoke3D.Position = worldPos;
        _gunsmoke3D.Visible = true;
        _gunsmokeTimer = 0.45f;
    }

    private void TriggerFirePillarFx(Vector3 worldPos)
    {
        if (_firePillar3D is null) return;
        _firePillar3D.Position = worldPos + new Vector3(0f, 5.5f, 0f);
        _firePillar3D.Visible = true;
        _firePillarTimer = 0.55f;
    }

    private void TriggerGlowLightFx(Vector3 worldPos, Color? tint = null)
    {
        if (_glowLight3D is null) return;
        _glowLight3D.Position = worldPos + new Vector3(0f, 4.6f, 0f);
        _glowLight3D.Modulate = tint ?? new Color(1.0f, 0.96f, 0.72f, 0.92f);
        _glowLight3D.Scale = new Vector3(0.75f, 0.75f, 0.75f);
        _glowLight3D.Visible = true;
        _glowLightTimer = 0.55f;
    }

    private void TriggerSkyIceFx(Vector3 worldPos, Color? tint = null)
    {
        if (_skyIce3D is null) return;
        _skyIce3D.Position = worldPos + new Vector3(0f, 4.8f, 0f);
        _skyIce3D.Modulate = tint ?? new Color(0.76f, 0.94f, 1.0f, 0.92f);
        _skyIce3D.Scale = new Vector3(0.75f, 0.75f, 0.75f);
        _skyIce3D.Visible = true;
        _skyIceTimer = 0.55f;
    }

    private void TriggerElementalSheetFx(Wild3Element element, bool isHeal, Vector3 worldPos)
    {
        if (isHeal || element == Wild3Element.Light)
            TriggerGlowLightFx(worldPos, isHeal ? new Color(0.55f, 1.0f, 0.68f, 0.92f) : new Color(1.0f, 0.96f, 0.72f, 0.92f));
        else if (element == Wild3Element.Fire)
            TriggerFirePillarFx(worldPos);
        else if (element is Wild3Element.Ice or Wild3Element.Water or Wild3Element.Wind)
            TriggerSkyIceFx(worldPos, element == Wild3Element.Wind ? new Color(0.72f, 1.0f, 0.88f, 0.92f) : new Color(0.74f, 0.92f, 1.0f, 0.92f));
    }

    private void TriggerEnemyHitFx(int enemyIdx, int dmg, bool critical, string summary)
    {
        if (Battle is not { } battle || enemyIdx < 0 || enemyIdx >= battle.Enemies.Count) return;
        if (battle.LastBossInterceptRedirectedEnemyIndex >= 0
            && battle.LastBossInterceptRedirectedEnemyIndex < battle.Enemies.Count
            && battle.LastBossInterceptActionId >= 0)
        {
            enemyIdx = battle.LastBossInterceptRedirectedEnemyIndex;
            Vector3 guardPos = enemyIdx < _cfEnemyPos.Count ? _cfEnemyPos[enemyIdx] : new Vector3(0f, 0f, EnemyLine);
            ShowActionName(battle.LastBossInterceptActionName);
            TriggerGuardShieldFx(guardPos);
            summary = $"{battle.Enemies[enemyIdx].Name}: {battle.LastBossInterceptActionName}! {summary}";
        }
        Vector3 ePos = enemyIdx < _cfEnemyPos.Count ? _cfEnemyPos[enemyIdx] : new Vector3(0f, 0f, EnemyLine);
        Wild3Enemy hitEnemy = battle.Enemies[enemyIdx];
        if (dmg <= 0 && (hitEnemy.ScriptedInvulnerable || hitEnemy.Airborne))
        {
            ShowProjectedPopup(hitEnemy.Airborne ? "OUT OF REACH" : "0", new Color(0.75f, 0.86f, 1.0f), ePos);
            TriggerGuardShieldFx(ePos);
            _logLabel.Text = hitEnemy.Airborne ? $"{hitEnemy.Name} is airborne and out of reach!" : $"{hitEnemy.Name} took no damage!";
            return;
        }
        ShowProjectedPopup(critical ? $"CRIT {dmg}!" : $"{dmg}", critical ? new Color(1f, 0.88f, 0.22f) : new Color(1f, 0.96f, 0.78f), ePos);
        PlayMonsterSfx(battle.Enemies[enemyIdx].MonsterId, slot: 1, fallbackBattleSfx: critical ? 2 : 1);
        if (_impactBurst3D is not null)
        {
            if (_impactFireballBank is not null && _content?.LoadBattleFireballSheet() is { } fbTex)
            {
                _impactBurst3D.Texture = fbTex;
                _impactBurst3D.RegionEnabled = true;
                _impactBurst3D.PixelSize = 0.095f;
                _impactBurst3D.Modulate = Colors.White;
                _impactUsesFireballSheet = true;
            }
            _impactBurst3D.Position = ePos + new Vector3(0f, EnemyHitCenterY(enemyIdx), 0f);
            _impactBurst3D.Visible = true;
            _impactBurstTimer = 0.45f;
        }
        if (enemyIdx < _enemyAnimClip.Count)
        {
            if (!battle.Enemies[enemyIdx].Alive) StartEnemyDeathAnim(enemyIdx);
            else { _enemyAnimClip[enemyIdx] = Wild3MonsterAnimClip.Hurt; if (enemyIdx < _enemyAnimIdOverride.Count) _enemyAnimIdOverride[enemyIdx] = -1; _enemyAnimTimer[enemyIdx] = 0.45f; }
        }
        var bossDeathEffects = battle.DrainBossDeathEffects();
        if (bossDeathEffects.Count > 0)
        {
            Wild3BossDeathEffect bde = bossDeathEffects[^1];
            Vector3 nfPos = bde.AffectedEnemyIndex >= 0 && bde.AffectedEnemyIndex < _cfEnemyPos.Count
                ? _cfEnemyPos[bde.AffectedEnemyIndex] : new Vector3(0f, 0f, EnemyLine);
            TriggerGlowLightFx(nfPos, new Color(0.55f, 0.92f, 1.0f, 0.92f));
            string grpName = RetailBattleCombatMessage(48 + bde.ElementGroupIndex, bde.ElementGroupLabel);
            string statNorm = $"{RetailBattleCombatMessage(45, "Nega Filgaia's ")}{bde.StatLabel}{RetailBattleCombatMessage(47, " returned to normal!")}";
            string resLost = RetailBattleCombatMessage(53, $"Loses resistance to {grpName} element.", grpName);
            summary = $"{statNorm} {resLost}";
        }
        if (battle.LastEnemyDeathDrainedExp > 0 && !string.IsNullOrEmpty(battle.LastEnemyDeathReactionName))
        {
            Vector3 deadPos = enemyIdx >= 0 && enemyIdx < _cfEnemyPos.Count ? _cfEnemyPos[enemyIdx] : new Vector3(0f, 0f, EnemyLine);
            ShowProjectedPopup($"-{battle.LastEnemyDeathDrainedExp} EXP!", new Color(0.95f, 0.45f, 0.78f), deadPos);
            summary += $" {battle.LastEnemyDeathReactionName} (-{battle.LastEnemyDeathDrainedExp} EXP!)";
            battle.ClearLastEnemyDeathReaction();
        }
        _logLabel.Text = summary;
    }

    private void ShowProjectedPopup(string text, Color color, Vector3 worldPos)
    {
        if (_damagePopupLabel is null) return;
        _damagePopupLabel.Text = text;
        _damagePopupLabel.Modulate = color;
        _damagePopupLabel.Visible = true;
        SetDamageDigits(text);
        _damagePopupTimer = 0.85f;
        if (_arenaCamera3D is not null && !_arenaCamera3D.IsPositionBehind(worldPos + new Vector3(0f, 7.5f, 0f)))
        {
            Vector2 sp = _arenaCamera3D.UnprojectPosition(worldPos + new Vector3(0f, 7.5f, 0f));
            Vector2 vp = Size.X > 10f ? Size : new Vector2(1280f, 720f);
            float cx = Math.Clamp(sp.X / vp.X, 0.14f, 0.86f);
            float cy = Math.Clamp(sp.Y / vp.Y, 0.18f, 0.64f);
            _damagePopupLabel.AnchorLeft = cx - 0.16f;
            _damagePopupLabel.AnchorRight = cx + 0.16f;
            _damagePopupLabel.AnchorTop = cy - 0.05f;
            _damagePopupLabel.AnchorBottom = cy + 0.05f;
        }
    }

    private void RefreshInteractiveUi()
    {
        if (Battle is null || _activeMember < 0 || _activeMember >= _content.World.Party.Count) return;
        Wild3PartyMember actor = _content.World.Party[_activeMember];
        Color hi = Color.Color8(6, 61, 1);
        Color dim = StatusInk;
        Color subSel = Color.Color8(6, 61, 1);
        Color subInk = StatusInk;
        if (_crossUp is not null) { _crossUp.Text = actor.Bullets <= 0 ? "▲Reload" : "▲Shoot"; _crossUp.Modulate = _crossDir == 0 ? hi : dim; }
        if (_crossRight is not null) { _crossRight.Text = "▶Force"; _crossRight.Modulate = _crossDir == 1 ? hi : dim; }
        if (_crossDown is not null) { _crossDown.Text = "▼Defend"; _crossDown.Modulate = _crossDir == 2 ? hi : dim; }
        if (_crossLeft is not null) { _crossLeft.Text = "◀Item"; _crossLeft.Modulate = _crossDir == 3 ? hi : dim; }
        if (_cmdPanel is not null) _cmdPanel.Visible = !IsExecutingRound && Battle.Outcome == Wild3BattleOutcome.Ongoing && _uiMode != BattleUiMode.CrossWheel;
        if (_targetReticle3D is not null) _targetReticle3D.Visible = !IsExecutingRound && Battle.Outcome == Wild3BattleOutcome.Ongoing && _uiMode is BattleUiMode.TargetSelect or BattleUiMode.GatlingTargetSelect;
        RefreshTargetWindow();
        if (_enemyPanel is not null && Battle.Enemies.Count > 0)
        {
            Wild3Enemy curE = Battle.Enemies[Math.Clamp(_selectedEnemy, 0, Battle.Enemies.Count - 1)];
            _enemyPanel.Visible = Battle.Outcome == Wild3BattleOutcome.Ongoing && curE.Analyzed;
            if (_enemyHpBar is not null) _enemyHpBar.Visible = curE.Analyzed;
        }

        int pageCap = Math.Max(1, _commandLabels.Length);
        if (IsListSubMenuMode())
        {
            if (_subMenuItems.Count <= pageCap)
                _subMenuScrollOffset = 0;
            else
            {
                _subMenuIndex = Math.Clamp(_subMenuIndex, 0, _subMenuItems.Count - 1);
                if (_subMenuIndex < _subMenuScrollOffset) _subMenuScrollOffset = _subMenuIndex;
                else if (_subMenuIndex >= _subMenuScrollOffset + pageCap) _subMenuScrollOffset = _subMenuIndex - pageCap + 1;
                _subMenuScrollOffset = Math.Clamp(_subMenuScrollOffset, 0, Math.Max(0, _subMenuItems.Count - pageCap));
            }
        }
        else
        {
            _subMenuScrollOffset = 0;
        }

        if (_cmdHeaderLabel is not null)
        {
            string rangeSuffix = _subMenuItems.Count > pageCap && IsListSubMenuMode()
                ? $" ({_subMenuScrollOffset + 1}-{Math.Min(_subMenuItems.Count, _subMenuScrollOffset + pageCap)}/{_subMenuItems.Count})"
                : "";
            _cmdHeaderLabel.Text = _uiMode switch
            {
                BattleUiMode.ForceSubMenu => $"{(_content.Executable is { ForceAbilityMenuLabels.Count: > 0 } && _content.Executable.ForceAbilityMenuLabels[0].Length > 0 ? _content.Executable.ForceAbilityMenuLabels[0].ToUpperInvariant() : "FORCE ABILITY")}{rangeSuffix}",
                BattleUiMode.ArcanaSubMenu => $"{(Battle is { IsSandcraftBattle: true } ? "ARMAMENT" : Battle is { IsLombardiaBattle: true } ? "DRAGON ARM" : actor.HasCopiedEnemyPowers ? "ENEMY POWER" : "ARCANA")}{rangeSuffix}",
                BattleUiMode.ItemSubMenu => $"ITEMS{rangeSuffix}",
                BattleUiMode.MysticItemSubMenu => $"MYSTIC ITEM [25 FP]{rangeSuffix}",
                BattleUiMode.ExtensionArcanaSubMenu => $"EXTENSION ARCANA{rangeSuffix}",
                BattleUiMode.ElementSelectSubMenu => $"SELECT ELEMENT{rangeSuffix}",
                BattleUiMode.MediumSubMenu => $"MEDIUM{rangeSuffix}",
                BattleUiMode.FormationSubMenu => $"FORMATION{rangeSuffix}",
                BattleUiMode.AutoBattleSubMenu => $"{RetailAutoBattleLabel(0, "AUTO BATTLE").ToUpperInvariant()}{rangeSuffix}",
                BattleUiMode.SandcraftShellSubMenu => $"ELEMENTAL SHELLS{rangeSuffix}",
                BattleUiMode.StatusSubMenu => $"STATUS: {(_content.Executable is { StatusSubTabLabels.Count: > 3 } ? _content.Executable.StatusSubTabLabels[_statusSubTab] : "Parameter").ToUpperInvariant()}{rangeSuffix}",
                BattleUiMode.RoundConfirmSubMenu => "CONFIRM ROUND",
                BattleUiMode.TargetSelect => "SELECT TARGET",
                BattleUiMode.GatlingTargetSelect => $"GATLING ({_gatlingShotTargets.Count}/{_gatlingMaxShots} SHOTS)",
                BattleUiMode.AllyTargetSelect => "SELECT ALLY",
                _ => _acceleratorPending ? $"ACCELERATOR ({actor.Name})" : $"CROSS COMMAND ({actor.Name})",
            };
        }
        if (IsListSubMenuMode())
        {
            for (int i = 0; i < _commandLabels.Length; i++)
            {
                int entryIdx = _subMenuScrollOffset + i;
                if (entryIdx < _subMenuItems.Count)
                {
                    SubMenuEntry entry = _subMenuItems[entryIdx];
                    bool sel = entryIdx == _subMenuIndex;
                    _commandLabels[i].Text = (sel ? "► " : "  ") + entry.Label;
                    _commandLabels[i].Modulate = sel ? subSel : subInk;
                    if (i < _commandIconRects.Length)
                    {
                        int iconId = _uiMode switch
                        {
                            BattleUiMode.ItemSubMenu when entry.Kind == Wild3BattleCommandKind.Item => ItemIconBase + entry.Param,
                            BattleUiMode.MysticItemSubMenu when entry.Kind == Wild3BattleCommandKind.Mystic => ItemIconBase + entry.Param,
                            BattleUiMode.ArcanaSubMenu => 0,
                            BattleUiMode.ExtensionArcanaSubMenu => 0,
                            BattleUiMode.ElementSelectSubMenu => 0,
                            BattleUiMode.ForceSubMenu => 0,
                            BattleUiMode.MediumSubMenu => 15,
                            BattleUiMode.FormationSubMenu => 7,
                            BattleUiMode.AutoBattleSubMenu => 7,
                            BattleUiMode.SandcraftShellSubMenu => 0,
                            BattleUiMode.StatusSubMenu => 7,
                            BattleUiMode.RoundConfirmSubMenu => 7,
                            _ => -1,
                        };
                        Texture2D? tex = iconId >= 0 ? _content.LoadInterfaceIcon(iconId) : null;
                        _commandIconRects[i].Texture = tex;
                        _commandIconRects[i].Visible = tex is not null;
                    }
                }
                else
                {
                    _commandLabels[i].Text = "";
                    if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
                }
            }
            if (_commandHintLabel is not null && _subMenuIndex < _subMenuItems.Count)
                _commandHintLabel.Text = _subMenuItems[_subMenuIndex].Hint;
        }
        else if (_uiMode == BattleUiMode.AllyTargetSelect)
        {
            if (_allyTargetSideEnemies)
            {
                EnsureLivingTarget();
                for (int i = 0; i < _commandLabels.Length; i++)
                {
                    if (i < Battle.Enemies.Count)
                    {
                        Wild3Enemy en = Battle.Enemies[i];
                        bool sel = i == _selectedEnemy;
                        string state = !en.Alive ? " [KO]" : (en.Analyzed ? $" HP {en.Hp}/{en.MaxHp}" : "");
                        _commandLabels[i].Text = (sel ? "► " : "  ") + $"{en.Name}{state}";
                        _commandLabels[i].Modulate = !en.Alive ? new Color(0.55f, 0.50f, 0.45f) : (sel ? subSel : subInk);
                    }
                    else _commandLabels[i].Text = "";
                    if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
                }
                if (_commandHintLabel is not null)
                    _commandHintLabel.Text = "Up/Down: Choose Enemy   L1/R1: Party   Circle: Confirm   Cross: Back";
            }
            else
            {
                _selectedAlly = Math.Clamp(_selectedAlly, 0, Math.Max(0, _content.World.Party.Count - 1));
                for (int i = 0; i < _commandLabels.Length; i++)
                {
                    if (i < _content.World.Party.Count)
                    {
                        Wild3PartyMember pm = _content.World.Party[i];
                        bool sel = i == _selectedAlly;
                        string hpTxt = pm.Hp <= 0 ? "KO" : $"HP {pm.Hp}/{pm.MaxHp}";
                        string stTxt = pm.Status != Wild3Status.None ? $" [{pm.Status}]" : "";
                        _commandLabels[i].Text = (sel ? "► " : "  ") + $"{pm.Name}  {hpTxt}  FP {pm.Fp}{stTxt}";
                        _commandLabels[i].Modulate = sel ? subSel : subInk;
                    }
                    else _commandLabels[i].Text = "";
                    if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
                }
                if (_commandHintLabel is not null)
                    _commandHintLabel.Text = CanCrossTargetEnemyInAllySelect()
                        ? "Up/Down: Choose Ally   L1/R1: Enemies   Circle: Confirm   Cross: Back"
                        : "Up/Down: Choose Ally   Circle: Confirm   Cross: Back";
            }
        }
        else if (_uiMode == BattleUiMode.GatlingTargetSelect)
        {
            Wild3Enemy tgt = Battle.Enemies[Math.Clamp(_selectedEnemy, 0, Battle.Enemies.Count - 1)];
            int dIdx = DrifterMeshIndex(actor);
            int queuedFp = Wild3Battle.RetailGatlingCumulativeFpCost(_gatlingShotTargets.Count, actor.Bullets, dIdx, actor.WeightLevel);
            string[] lines =
            [
                $"► {tgt.Name}  (Shot {_gatlingShotTargets.Count + 1} / {_gatlingMaxShots})",
                $"  Queued: {_gatlingShotTargets.Count} ({queuedFp} FP)   Remaining: {_gatlingMaxShots - _gatlingShotTargets.Count}",
                $"  [O] Add Shot   [Sq] {RetailMenuHelp(34, "End Gatling selection.")}",
                $"  [X] Undo Shot / Back",
            ];
            for (int i = 0; i < _commandLabels.Length; i++)
            {
                _commandLabels[i].Text = i < lines.Length ? lines[i] : "";
                _commandLabels[i].Modulate = i == 0 ? subSel : subInk;
                if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
            }
            if (_commandHintLabel is not null)
                _commandHintLabel.Text = RetailMenuHelp(34, "End Gatling selection.");
        }
        else if (_uiMode == BattleUiMode.TargetSelect)
        {
            Wild3Enemy tgt = Battle.Enemies[Math.Clamp(_selectedEnemy, 0, Battle.Enemies.Count - 1)];
            string hpLine = tgt.Analyzed ? $"  HP: {tgt.Hp} / {tgt.MaxHp}" : "  HP: ??? / ???";
            string[] lines =
            [
                $"► {tgt.Name}",
                hpLine,
                "  [Left/Right] Switch Target",
                "  [Circle] Fire   [Cross] Back",
            ];
            for (int i = 0; i < _commandLabels.Length; i++)
            {
                _commandLabels[i].Text = i < lines.Length ? lines[i] : "";
                _commandLabels[i].Modulate = i == 0 ? subSel : subInk;
                if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
            }
            if (_commandHintLabel is not null)
                _commandHintLabel.Text = tgt.Analyzed ? tgt.FormatRetailAffinitySummary(_content.Executable?.AnalyzeAndMediumLabels) : "";
        }
        else
        {
            string pips = new string('●', Math.Clamp(actor.Bullets, 0, actor.MaxBullets))
                + new string('○', Math.Max(0, actor.MaxBullets - actor.Bullets));
            string[] lines =
            [
                (_crossDir == 0 ? "► " : "  ") + (actor.Bullets <= 0 ? (Battle is { IsHorsebackBattle: true } ? "▲ Reload ARM" : "▲ Attack") : $"▲ Shoot ({actor.Bullets}/{actor.MaxBullets})"),
                (_crossDir == 1 ? "► " : "  ") + $"▶ Force / Arcana (FP {actor.Fp})",
                (_crossDir == 2 ? "► " : "  ") + "▼ Defend (Reload)",
                (_crossDir == 3 ? "► " : "  ") + "◀ Use Item",
                $"  ARM: {pips}",
                "  [L1/R1] Aim  [L2] Escape",
            ];
            for (int i = 0; i < _commandLabels.Length; i++)
            {
                _commandLabels[i].Text = i < lines.Length ? lines[i] : "";
                _commandLabels[i].Modulate = i == _crossDir ? subSel : subInk;
                if (i < _commandIconRects.Length) _commandIconRects[i].Visible = false;
            }
            if (_commandHintLabel is not null)
            {
                string retailHelp = ActiveCommandHelpText;
                string baseHint = retailHelp.Length > 0
                    ? retailHelp
                    : (_queuedCommands.Count > 0
                        ? $"Queued: {_queuedCommands.Count}  [Cross] Undo previous Drifter"
                        : "Cross-Fire Sequence — pick your action");
                _commandHintLabel.Text = Battle is { SystemChronosActive: true }
                    ? $"[TIME STOP] {baseHint}"
                    : baseHint;
            }
        }
    }

    /// <summary>
    /// Stages a command for the active party member in the full-party round queue; once every living party
    /// member has staged a command, executes the entire RFX-interleaved round automatically.
    /// </summary>
    public IReadOnlyList<string> QueueActiveMemberCommand(Wild3BattleCommandKind kind, int targetIndex = -1, int param = 0)
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } activeBattle) return [];
        int target = targetIndex >= 0 ? targetIndex : _selectedEnemy;
        if (activeBattle.SystemChronosActive && activeBattle.SystemChronosCasterIndex >= 0)
            _activeMember = activeBattle.SystemChronosCasterIndex;
        _queuedCommands.RemoveAll(c => c.MemberIndex == _activeMember);
        _queuedCommands.Add(new Wild3QueuedCommand(_activeMember, kind, target, param));
        int livingCount = activeBattle.SystemChronosActive ? 1 : 0;
        if (!activeBattle.SystemChronosActive)
            for (int i = 0; i < _content.World.Party.Count; i++)
                if (_content.World.Party[i].Hp > 0) livingCount++;
        if (_queuedCommands.Count >= livingCount)
        {
            var batch = new List<Wild3QueuedCommand>(_queuedCommands);
            _queuedCommands.Clear();
            IReadOnlyList<string> executedLog = ExecuteFullPartyRound(batch);
            if (Battle is { SystemChronosActive: true } postChronos && postChronos.SystemChronosCasterIndex >= 0)
                _activeMember = postChronos.SystemChronosCasterIndex;
            return executedLog;
        }
        string cmdLabel = FormatBattleCommandLabel(kind, param, _activeMember);
        AdvanceMember();
        _logLabel.Text = $"Queued {cmdLabel} ({_queuedCommands.Count}/{livingCount} Drifters ready) — select for {_content.World.Party[_activeMember].Name}.";
        RefreshView();
        return [];
    }

    private string FormatRetailElementName(Wild3Element element)
    {
        Wild3Element eff = element == Wild3Element.None ? Wild3Element.Fire : element;
        int idx = eff switch
        {
            Wild3Element.Fire => 0,
            Wild3Element.Ice => 1,
            Wild3Element.Wind => 2,
            Wild3Element.Earth => 3,
            Wild3Element.Water => 4,
            Wild3Element.Thunder => 5,
            Wild3Element.Light => 6,
            Wild3Element.Dark => 7,
            _ => 0,
        };
        if (_content?.Executable is { ArcanaElementLabels: { } el } && idx < el.Count && el[idx].Length > 0)
            return el[idx].Replace(" element", "", StringComparison.OrdinalIgnoreCase).Trim();
        return eff.ToString();
    }

    private string FormatBattleCommandLabel(Wild3BattleCommandKind kind, int param, int memberIndex)
    {
        if (kind == Wild3BattleCommandKind.MediumArcana && memberIndex >= 0 && memberIndex < _content.World.Party.Count)
        {
            IReadOnlyList<Wild3ArcanaSpell> spells = Wild3Catalog.ResolveMemberArcana(_content.World.Party[memberIndex], _content.World);
            if (spells.Count > 0) return spells[Math.Clamp(param, 0, spells.Count - 1)].Name;
        }
        if (kind == Wild3BattleCommandKind.VehicleAction && _content.Catalog is { SkillNames: { } sn } && param >= 0 && param < sn.Count && sn[param].Length > 0)
            return sn[param];
        if (kind == Wild3BattleCommandKind.EnemyPower && _content.Catalog is { SkillNames: { } epSn } && param >= 0 && param < epSn.Count && epSn[param].Length > 0)
            return epSn[param];
        if (kind is Wild3BattleCommandKind.Item or Wild3BattleCommandKind.Mystic && _content.Catalog is { ItemNames: { } itN } && param >= 0 && param < itN.Count && itN[param].Length > 0)
            return kind == Wild3BattleCommandKind.Mystic ? $"Mystic ({itN[param]})" : itN[param];
        return kind switch
        {
            Wild3BattleCommandKind.Attack => "Shoot",
            Wild3BattleCommandKind.UnarmedAttack => "Attack",
            Wild3BattleCommandKind.FullGuard => "Full Guard",
            Wild3BattleCommandKind.LockOn => "Lock On",
            Wild3BattleCommandKind.FinestArts => "Finest Arts",
            Wild3BattleCommandKind.HealArcana => "Heal",
            Wild3BattleCommandKind.ProtectArcana => "Protect",
            Wild3BattleCommandKind.ShieldArcana => "Shield",
            Wild3BattleCommandKind.FragileArcana => "Fragile",
            Wild3BattleCommandKind.QuickArcana => "Quicken",
            Wild3BattleCommandKind.MediumArcana => "Arcana",
            Wild3BattleCommandKind.DraconicGunblaze => "Draconic Gun Blaster",
            Wild3BattleCommandKind.VehicleAction => "Vehicle Action",
            Wild3BattleCommandKind.EnemyPower => "Enemy Power",
            _ => kind.ToString(),
        };
    }

    /// <summary>Cancels the most recently queued party member command and returns focus to that Drifter.</summary>
    public bool UndoQueuedCommand()
    {
        if (_queuedCommands.Count == 0) return false;
        _acceleratorPending = false;
        Wild3QueuedCommand last = _queuedCommands[^1];
        _queuedCommands.RemoveAt(_queuedCommands.Count - 1);
        _activeMember = last.MemberIndex;
        string lastLabel = FormatBattleCommandLabel(last.Kind, last.Param, last.MemberIndex);
        _logLabel.Text = $"Cancelled {_content.World.Party[_activeMember].Name}'s queued {lastLabel}.";
        RefreshView();
        return true;
    }

    /// <summary>Index (0..6) of the currently selected Force Art in the battle Force Arts bar.</summary>
    public int SelectedForceArtIndex => _selectedForceArtIndex;

    /// <summary>Display label of the currently selected Force Art.</summary>
    public string SelectedForceArtName => ForceArtNames[_selectedForceArtIndex];

    /// <summary>Cycles the active Force Art (Pierce Shot, Scatter Shot, Transfer FP, Hyper, Replay, Valiant, Double Command).</summary>
    public string CycleForceArt(int delta = 1)
    {
        _selectedForceArtIndex = ((_selectedForceArtIndex + delta) % ForceArtNames.Length + ForceArtNames.Length) % ForceArtNames.Length;
        string name = ForceArtNames[_selectedForceArtIndex];
        if (_logLabel is not null)
            _logLabel.Text = $"Force Art [{_selectedForceArtIndex + 1}/{ForceArtNames.Length}]: {name} ([F] Execute)";
        RefreshView();
        return name;
    }

    /// <summary>Executes the currently selected Force Art for the active Drifter.</summary>
    public int ExecuteSelectedForceArt()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return 0;
        EnsureLivingTarget();
        Wild3PartyMember actor = _content.World.Party[_activeMember];
        int magnitude = 0;
        bool ok = false;
        string msg = "";
        Color popCol = new(1f, 0.84f, 0.24f);
        string popTxt = "";
        switch (_selectedForceArtIndex)
        {
            case 0: // Pierce Shot (15 FP)
                magnitude = battle.PartyPierceShot(_activeMember, _selectedEnemy, 15);
                ok = magnitude > 0;
                msg = ok ? $"{actor.Name} fires Pierce Shot (ignores DFP) for {magnitude}!" : $"{actor.Name} needs 15 FP and bullets for Pierce Shot!";
                popTxt = $"-{magnitude} PIERCE!";
                break;
            case 1: // Scatter Shot (20 FP)
                magnitude = battle.PartyScatterShot(_activeMember, 20);
                ok = magnitude > 0;
                msg = ok ? $"{actor.Name} unleashes Scatter Shot across all foes for {magnitude}!" : $"{actor.Name} needs 20 FP and bullets for Scatter Shot!";
                popTxt = $"-{magnitude} SCATTER!";
                break;
            case 2: // Transfer FP (25 FP)
            {
                int ally = -1;
                for (int i = 1; i < _content.World.Party.Count; i++)
                {
                    int cand = (_activeMember + i) % _content.World.Party.Count;
                    Wild3PartyMember m = _content.World.Party[cand];
                    if (m.Hp > 0 && m.Fp < 100 && (ally < 0 || m.Fp < _content.World.Party[ally].Fp)) ally = cand;
                }
                ok = ally >= 0 && battle.PartyTransferFp(_activeMember, ally, 25);
                magnitude = ok ? 25 : 0;
                msg = ok ? $"{actor.Name} transfers 25 FP to {_content.World.Party[ally].Name}!" : $"{actor.Name} needs 25 FP and a living ally for Transfer FP!";
                popCol = new Color(0.36f, 0.90f, 1f);
                popTxt = "+25 FP TRANSFER";
                break;
            }
            case 3: // Hyper (50 FP)
                ok = battle.PartyHyper(_activeMember, 50);
                magnitude = ok ? 1 : 0;
                msg = ok ? $"{actor.Name} activates HYPER (2x next ARM attack)!" : $"{actor.Name} needs 50 FP for Hyper (or already active)!";
                popCol = new Color(1f, 0.45f, 0.18f);
                popTxt = "HYPER 2x!";
                break;
            case 4: // Replay (50 FP)
                magnitude = battle.PartyReplay(_activeMember, _selectedEnemy, 50);
                ok = magnitude > 0;
                msg = ok ? $"{actor.Name} unleashes Replay for {magnitude}!" : $"{actor.Name} needs 50 FP and bullets for Replay!";
                popTxt = $"-{magnitude} REPLAY!";
                break;
            case 5: // Valiant (50 FP)
                magnitude = battle.PartyValiant(_activeMember, _selectedEnemy, 50);
                ok = magnitude > 0;
                msg = ok ? $"{actor.Name} strikes with Valiant for {magnitude}!" : $"{actor.Name} needs 50 FP for Valiant!";
                popTxt = $"-{magnitude} VALIANT!";
                break;
            case 6: // Double Command (75 FP)
                magnitude = battle.PartyDoubleCommand(_activeMember, _selectedEnemy, 75);
                ok = magnitude > 0;
                msg = ok ? $"{actor.Name} executes Double Command for {magnitude}!" : $"{actor.Name} needs 75 FP and bullets for Double Command!";
                popTxt = $"-{magnitude} DOUBLE CMD!";
                break;
        }
        if (!ok) { _logLabel.Text = msg; return 0; }
        ShowDamagePopup(popTxt, popCol);
        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText(msg);
        else { EnsureLivingTarget(); CounterAttack(msg); AdvanceMember(); }
        RefreshView();
        return magnitude;
    }

    /// <summary>Unleashes Lombardia's <c>Draconic Gunblaze</c> (50 FP) across all foes during an aerial <see cref="Wild3Battle.IsLombardiaBattle"/>.</summary>
    public int ExecuteDraconicGunblaze()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing, IsLombardiaBattle: true } battle) return 0;
        int dmg = battle.PartyDraconicGunblaze(_activeMember, 50);
        if (dmg <= 0)
        {
            _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs 50 FP for Draconic Gunblaze!";
            return 0;
        }
        ShowDamagePopup($"-{dmg} DRACONIC GUNBLAZE!", new Color(1f, 0.62f, 0.18f));
        PlayActionSfx(117, fallbackBattleSfx: 0x2007);
        TriggerRetailActionVfx(117, _selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count ? _enemyMeshes3D[_selectedEnemy].Position : new Vector3(0f, 0f, EnemyLine));
        string msg = $"Lombardia unleashes Draconic Gunblaze across all foes for {dmg}!";
        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText(msg);
        else { EnsureLivingTarget(); CounterAttack(msg); AdvanceMember(); }
        RefreshView();
        return dmg;
    }

    /// <summary>Currently selected retail <c>STG/BTLKAR.BIN</c> camera rail shot for this encounter, if any.</summary>
    public Wild3BattleCameraShot? ActiveRetailCameraShot =>
        _retailCameraShots.Count > 0 ? _retailCameraShots[_retailCameraShotIndex % _retailCameraShots.Count] : null;

    private void ApplyRetailCameraShot(Wild3BattleCameraShot shot, Vector3 focusCenter, float duration = 1.15f)
    {
        const float ps2Scale = 0.28f;
        float eyeX = Math.Clamp(shot.EyeX * ps2Scale, -36f, 36f);
        float eyeY = Math.Clamp(MathF.Abs(shot.EyeY) * ps2Scale + 4.5f, 5.5f, 28f);
        float eyeZ = Math.Clamp(-shot.EyeZ * ps2Scale, 14f, 46f);
        float tgtX = focusCenter.X + Math.Clamp(shot.TargetX * ps2Scale * 0.25f, -8f, 8f);
        float tgtY = Math.Clamp(focusCenter.Y + 3.2f, 2.0f, 10.0f);
        float tgtZ = focusCenter.Z;
        _actionCamEye = new Vector3(eyeX, eyeY, eyeZ);
        _actionCamLook = new Vector3(tgtX, tgtY, tgtZ);
        _actionCamFov = Math.Clamp(shot.FovDegrees, 28f, 56f);
        _actionCamTimer = duration;
    }

    /// <summary>Advances to the next retail <c>STG/BTLKAR.BIN</c> battle camera shot for this encounter and aims the battle camera along it.</summary>
    public int CycleRetailCameraShot()
    {
        if (_retailCameraShots.Count == 0) return 0;
        _retailCameraShotIndex = (_retailCameraShotIndex + 1) % _retailCameraShots.Count;
        Vector3 focus = _selectedEnemy >= 0 && _selectedEnemy < _cfEnemyPos.Count ? _cfEnemyPos[_selectedEnemy] : new Vector3(0f, 0f, EnemyLine);
        ApplyRetailCameraShot(_retailCameraShots[_retailCameraShotIndex], focus, duration: 2.2f);
        return _retailCameraShotIndex;
    }

    CommandResult ICombatRules<Wild3Battle, Wild3BattleRoundAction>.Execute(
        Wild3Battle world,
        in Wild3BattleRoundAction command,
        CommandExecutor<Wild3Battle, Wild3BattleRoundAction> executor)
    {
        _lastExecutedRoundLog = world.ExecuteQueuedRound(command.Commands, _content.Catalog);
        return CommandResult.Success;
    }

    /// <summary>
    /// Executes a full Wild Arms 3 RFX-interleaved battle round for all living party members through
    /// <c>wol-engine</c>'s <see cref="CommandExecutor{TWorld, TCommand}"/> and <see cref="Wild3Battle.ExecuteQueuedRound"/>,
    /// updating VFX, retail camera framing, and outcome HUD.
    /// </summary>
    public IReadOnlyList<string> ExecuteFullPartyRound(IReadOnlyList<Wild3QueuedCommand>? customCommands = null)
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return [];
        IReadOnlyList<Wild3QueuedCommand> commands = customCommands ?? BuildDefaultRoundCommands();
        _lastExecutedRoundLog = [];
        CommandExecutor<Wild3Battle, Wild3BattleRoundAction> exec = CombatExecutor;
        var action = new Wild3BattleRoundAction(commands);
        exec.Stage(in action);
        exec.CommitPending();
        CommandResult result = exec.Execute(battle);
        exec.Finish();
        if (!result.Succeeded) return [];
        IReadOnlyList<string> log = _lastExecutedRoundLog;
        if (log.Count > 0)
        {
            PlayBattleUiSfx(Wild3Executable.UiConfirmSfxId);
            CycleRetailCameraShot();
            string summary = log[^1];
            if (battle.Outcome == Wild3BattleOutcome.Victory)
                _logLabel.Text = FormatVictoryText(summary);
            else if (battle.Outcome == Wild3BattleOutcome.Defeat)
            {
                PlayBgmTrack(Wild3BgmArchive.DefeatTrack, updateCombatTrack: false);
                _logLabel.Text = $"{summary} Party defeated...";
            }
            else
                _logLabel.Text = string.Join("  ", log.Count > 2 ? [log[^2], log[^1]] : log);
            RefreshView();
        }
        return log;
    }

    private List<Wild3QueuedCommand> BuildDefaultRoundCommands()
    {
        var cmds = new List<Wild3QueuedCommand>(_content.World.Party.Count);
        int injuredAlly = -1;
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            if (m.Hp > 0 && m.Hp * 100 < m.MaxHp * 40) { injuredAlly = i; break; }
        }
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            if (m.Hp <= 0) continue;
            if (injuredAlly >= 0 && m.Fp >= 15)
            {
                cmds.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.HealArcana, injuredAlly, 15));
                injuredAlly = -1;
            }
            else if (m.Bullets <= 0)
            {
                cmds.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Reload));
            }
            else if (m.Fp >= 25)
            {
                cmds.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.LockOn, _selectedEnemy, 25));
            }
            else
            {
                cmds.Add(new Wild3QueuedCommand(i, Wild3BattleCommandKind.Attack, _selectedEnemy));
            }
        }
        return cmds;
    }

    public Wild3EnemyAnalysis? AnalyzeSelectedEnemy()
    {
        if (Battle is not { } battle || battle.AnalyzeEnemy(_selectedEnemy) is not { } info) return null;
        _logLabel.Text = $"ANALYZE {info.Name} Lv{info.Level}: HP {info.Hp}/{info.MaxHp} ATP {info.Attack} DFP {info.Defense} MAG {info.Magic} RFX {info.Reflex} Weak:{info.WeakElement}";
        RefreshView();
        return info;
    }

    public int CastQuickHealArcana()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return 0;
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            if (_content.World.Party[i].Hp <= 0 && battle.PartyReviveArcana(_activeMember, i, 8))
            {
                int rev = _content.World.Party[i].Hp;
                ShowDamagePopup($"REVIVE +{rev}!", new Color(1f, 0.90f, 0.32f), Wild3DrifterBattleClip.Arcana);
                PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
                CounterAttack($"{_content.World.Party[_activeMember].Name} casts Revive Arcana on {_content.World.Party[i].Name}!");
                AdvanceMember(); RefreshView();
                return rev;
            }
        }
        int target = _activeMember, mostMissing = -1;
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            if (m.Hp > 0 && m.MaxHp - m.Hp > mostMissing) { mostMissing = m.MaxHp - m.Hp; target = i; }
        }
        int healed = battle.PartyHealArcana(_activeMember, target, 12);
        if (healed > 0) { ShowDamagePopup($"+{healed} HP", new Color(0.32f, 0.95f, 0.45f), Wild3DrifterBattleClip.Arcana); PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId); CounterAttack($"{_content.World.Party[_activeMember].Name} casts Heal Arcana (+{healed} HP)!"); AdvanceMember(); RefreshView(); }
        else _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs 15 FP for Heal Arcana!";
        return healed;
    }

    /// <summary>Uses the best available recovery item (Revive Fruit -> Nectar/Antidote -> Heal/Potion/Mega Berry).</summary>
    public bool UseSmartBattleItem()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return false;
        Wild3PartyMember actor = _content.World.Party[_activeMember];
        // 1. Revive any fallen ally with Revive Fruit
        if (_content.World.GetItemCount(Wild3ItemIds.ReviveFruit) > 0)
        {
            for (int i = 0; i < _content.World.Party.Count; i++)
            {
                if (_content.World.Party[i].Hp <= 0)
                {
                    int rev = battle.PartyUseItem(Wild3ItemIds.ReviveFruit, i);
                    if (rev > 0)
                    {
                        ShowDamagePopup($"REVIVE +{rev} HP!", new Color(1f, 0.90f, 0.32f));
                        if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                        CounterAttack($"{actor.Name} uses Revive Fruit on {_content.World.Party[i].Name}!");
                        AdvanceMember(); RefreshView(); return true;
                    }
                }
            }
        }
        // 2. Cure status ailments with the best matching retail cure item (Medicine, PixieDust, Pinwheel, Antidote, etc.)
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            int curedItem = battle.PartyCureBestStatusItem(i);
            if (curedItem >= 0)
            {
                string iName = _content.Catalog is { } cat && curedItem < cat.ItemNames.Count ? cat.ItemNames[curedItem] : $"Item #{curedItem}";
                ShowDamagePopup("CURED!", new Color(0.42f, 0.92f, 1f));
                if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                CounterAttack($"{actor.Name} uses {iName} on {_content.World.Party[i].Name}!");
                AdvanceMember(); RefreshView(); return true;
            }
        }
        // 3. Heal most-injured living non-Diseased ally with Heal/Potion/Mega Berry, or Nectar/Ambrosia
        int target = _activeMember, mostMissing = 0;
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            if (m.Hp > 0 && !m.Status.HasFlag(Wild3Status.Disease) && m.MaxHp - m.Hp > mostMissing) { mostMissing = m.MaxHp - m.Hp; target = i; }
        }
        if (mostMissing > 0)
        {
            ReadOnlySpan<int> berries = [Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.MegaBerry];
            foreach (int berry in berries)
            {
                if (_content.World.GetItemCount(berry) <= 0) continue;
                int healed = battle.PartyUseItem(berry, target, _activeMember);
                if (healed > 0)
                {
                    ShowDamagePopup($"+{healed} HP", new Color(0.32f, 0.95f, 0.45f));
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    CounterAttack($"{actor.Name} heals {_content.World.Party[target].Name} (+{healed} HP)!");
                    AdvanceMember(); RefreshView(); return true;
                }
            }
            if (_content.World.GetItemCount(Wild3ItemIds.Ambrosia) > 0)
            {
                int amb = battle.PartyUseItem(Wild3ItemIds.Ambrosia, target);
                if (amb > 0)
                {
                    ShowDamagePopup($"AMBROSIA +{amb} HP!", new Color(0.42f, 1f, 0.62f));
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    CounterAttack($"{actor.Name} uses Ambrosia (+{amb} total party HP)!");
                    AdvanceMember(); RefreshView(); return true;
                }
            }
        }
        // 4. Refill Force Points with Full Carrot or Mini Carrot
        if (actor.Fp < 100)
        {
            foreach (int carrot in new[] { Wild3ItemIds.FullCarrot, Wild3ItemIds.MiniCarrot })
            {
                if (_content.World.GetItemCount(carrot) > 0 && battle.PartyUseCarrot(_activeMember, carrot))
                {
                    string cName = carrot == Wild3ItemIds.FullCarrot ? "Full Carrot" : "Mini Carrot";
                    ShowDamagePopup($"{cName.ToUpperInvariant()}!", new Color(1f, 0.65f, 0.18f));
                    if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
                    CounterAttack($"{actor.Name} uses {cName} (FP -> {actor.Fp})!");
                    AdvanceMember(); RefreshView(); return true;
                }
            }
        }
        // 5. Activate Lucky Card (2x EXP) or Gella Card (2x Gella) when party is already healthy
        if (!battle.LuckyCardActive && _content.World.GetItemCount(Wild3ItemIds.LuckyCard) > 0 && battle.PartyUseLuckyCard(_activeMember))
        {
            ShowDamagePopup("LUCKY CARD (2x EXP)!", new Color(1f, 0.92f, 0.35f));
            if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
            CounterAttack($"{actor.Name} activates Lucky Card (2x EXP)!");
            AdvanceMember(); RefreshView(); return true;
        }
        if (!battle.GellaCardActive && _content.World.GetItemCount(Wild3ItemIds.GellaCard) > 0 && battle.PartyUseGellaCard(_activeMember))
        {
            ShowDamagePopup("GELLA CARD (2x GELLA)!", new Color(1f, 0.84f, 0.25f));
            if (!battle.IsSandcraftBattle) PlayBattleCoreSfx(Wild3Battle.RetailBattleItemUseSfxId);
            CounterAttack($"{actor.Name} activates Gella Card (2x Gella)!");
            AdvanceMember(); RefreshView(); return true;
        }
        _logLabel.Text = $"{actor.Name} has no usable recovery items!";
        RefreshView();
        return false;
    }

    public bool CastDispelArcana()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return false;
        EnsureLivingTarget();
        if (!battle.PartyDispelArcana(_activeMember, _selectedEnemy, 15))
        {
            _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs 15 FP for Dispel!";
            RefreshView(); return false;
        }
        ShowDamagePopup("DISPELLED!", new Color(0.55f, 0.92f, 1f));
        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
        CounterAttack($"{_content.World.Party[_activeMember].Name} dispelled {battle.Enemies[_selectedEnemy].Name}!");
        AdvanceMember(); RefreshView(); return true;
    }

    public bool CastProtectArcana()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return false;
        EnsureLivingTarget();
        if (battle.PartyProtected && _selectedEnemy >= 0 && _selectedEnemy < battle.Enemies.Count && (battle.Enemies[_selectedEnemy].Charged || battle.Enemies[_selectedEnemy].Countering))
            return CastDispelArcana();
        if (!battle.PartyProtectArcana(_activeMember, 20))
        {
            _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs 20 FP for Protect Arcana!";
            return false;
        }
        ShowDamagePopup("PROTECT!", new Color(0.45f, 0.86f, 1.0f), Wild3DrifterBattleClip.Arcana);
        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
        CounterAttack($"{_content.World.Party[_activeMember].Name} casts Protect! (Physical damage halved)");
        AdvanceMember(); RefreshView(); return true;
    }

    public bool CastShieldArcana()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return false;
        if (!battle.PartyShieldArcana(_activeMember, 20))
        {
            _logLabel.Text = $"{_content.World.Party[_activeMember].Name} needs 20 FP for Shield Arcana!";
            return false;
        }
        ShowDamagePopup("SHIELD!", new Color(0.72f, 0.56f, 1.0f), Wild3DrifterBattleClip.Arcana);
        PlayBattleCoreSfx(Wild3Battle.RetailArcanaCastSfxId);
        CounterAttack($"{_content.World.Party[_activeMember].Name} casts Shield! (Physical damage reduced)");
        AdvanceMember(); RefreshView(); return true;
    }

    public bool ExecuteFocus()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle || !battle.PartyFocus(_activeMember)) return false;
        ShowDamagePopup("+35 FP", new Color(0.32f, 0.88f, 1.0f));
        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
        CounterAttack($"{_content.World.Party[_activeMember].Name} focuses (+35 FP)!");
        AdvanceMember(); RefreshView(); return true;
    }

    /// <summary>Wild Arms 3 Force Ability — Lock On (SCUS_972.03 0x1496C4 / 0x2041A4 / 0x213DA4: 25 FP + 1 bullet -> 100% hit, +100% additive damage, no random Critical).</summary>
    public int ExecuteLockOn()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return 0;
        EnsureLivingTarget();
        Wild3PartyMember actor = _content.World.Party[_activeMember];
        int dmg = battle.PartyLockOn(_activeMember, _selectedEnemy, 25);
        if (dmg <= 0)
        {
            _logLabel.Text = $"{actor.Name} needs 25 FP and 1 bullet for Lock On!";
            return 0;
        }
        ShowDamagePopup($"-{dmg} LOCK ON!", new Color(1f, 0.90f, 0.25f));
        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
        PlayDrifterArmGunshotSfx(DrifterMeshIndex(actor));
        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText($"{actor.Name} Lock On deals {dmg}!");
        else { EnsureLivingTarget(); CounterAttack($"{actor.Name} Lock On deals {dmg}!"); AdvanceMember(); }
        RefreshView(); return dmg;
    }

    public int ExecuteCrossfire()
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle || _content.World.Party.Count < 2) return 0;
        EnsureLivingTarget();
        int partner = (_activeMember + 1) % _content.World.Party.Count;
        int dmg = battle.PartyCrossfire(_activeMember, partner, _selectedEnemy);
        if (dmg <= 0) { _logLabel.Text = "Crossfire requires 25 FP and 1 bullet on two allies!"; return 0; }
        ShowDamagePopup($"-{dmg} CROSSFIRE!", new Color(1f, 0.86f, 0.22f));
        PlayBattleCoreSfx(Wild3Battle.RetailForceActivateSfxId);
        PlayDrifterArmGunshotSfx(DrifterMeshIndex(_content.World.Party[_activeMember]));
        if (battle.Outcome == Wild3BattleOutcome.Victory) _logLabel.Text = FormatVictoryText($"CROSSFIRE deals {dmg}!");
        else { EnsureLivingTarget(); CounterAttack($"CROSSFIRE deals {dmg}!"); AdvanceMember(); }
        RefreshView(); return dmg;
    }

    public bool ToggleActiveRow()
    {
        if (_activeMember < 0 || _activeMember >= _content.World.Party.Count) return false;
        Wild3PartyMember m = _content.World.Party[_activeMember];
        bool back = _content.World.ToggleBackRow(_activeMember);
        _logLabel.Text = $"{m.Name} moved to {(back ? "Back Row (-25% Phys Dmg)" : "Front Row")}.";
        RefreshView(); return m.BackRow;
    }

    public bool UseBattleCard(bool gellaCard)
    {
        if (Battle is not { Outcome: Wild3BattleOutcome.Ongoing } battle) return false;
        bool ok = gellaCard ? battle.PartyUseGellaCard(_activeMember) : battle.PartyUseLuckyCard(_activeMember);
        _logLabel.Text = ok ? (gellaCard ? "Gella Card active (2x Gella)!" : "Lucky Card active (2x EXP)!") : "No card available (or already active).";
        RefreshView(); return ok;
    }

    private void RefreshView()
    {
        if (Battle is not { } battle || _content is null) return;
        var eLines = new List<string>();
        for (int i = 0; i < battle.Enemies.Count; i++)
        {
            Wild3Enemy enemy = battle.Enemies[i];
            if (i < _enemyMeshes3D.Count)
            {
                bool holdDefeatPose = !enemy.Alive
                    && enemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDefeatPose)
                    && !enemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve);
                bool eVis = enemy.Alive || holdDefeatPose || (i < _enemyAnimTimer.Count && _enemyAnimTimer[i] > 0f && _enemyAnimClip[i] == Wild3MonsterAnimClip.Death);
                _enemyMeshes3D[i].Visible = eVis;
                if (i < _enemyShadows3D.Count && _enemyShadows3D[i] is { } dSh && GodotObject.IsInstanceValid(dSh))
                    dSh.Visible = eVis;
                if (enemy.Alive) _enemyMeshes3D[i].Transparency = EnemyBaseTransparency(i);
            }
            if (i < _enemyStatusHalos3D.Count)
            {
                Sprite3D eHalo = _enemyStatusHalos3D[i];
                Wild3Status eSt = enemy.Status & ~Wild3Status.Fallen;
                eHalo.Visible = enemy.Alive && eSt != Wild3Status.None && battle.Outcome == Wild3BattleOutcome.Ongoing && _summonTimer <= 0f;
                if (eHalo.Visible)
                {
                    if (_statusIconBank is { } sBank && eHalo.RegionEnabled)
                    {
                        int seq = Wild3BattleEffectArchive.ResolveStatusIconSequence(eSt);
                        (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> quads) = sBank.SampleFrame(seq, 0);
                        if (vis && quads.Count > 0)
                        {
                            Wild3SpriteAnimQuad q = quads[0];
                            eHalo.RegionRect = new Rect2(q.U0, q.V0, Math.Max(1, q.U1 - q.U0), Math.Max(1, q.V1 - q.V0));
                        }
                        eHalo.Modulate = Colors.White;
                    }
                    else
                    {
                        eHalo.Modulate = new Color(0.92f, 0.86f, 1.0f, 0.88f);
                    }
                }
            }
            int ePctInt = enemy.Alive ? (int)MathF.Ceiling(100f * enemy.Hp / Math.Max(1, enemy.MaxHp)) : 0;
            if (i < _enemyLabels3D.Count)
            {
                // retail names no enemy over its head; names show only in the Target window
                _enemyLabels3D[i].Visible = false;
                string wk = enemy.Analyzed && enemy.WeakElement != Wild3Element.None ? $" [W:{enemy.WeakElement}]" : "";
                _enemyLabels3D[i].Text = (enemy.Hp < enemy.MaxHp ? $"{enemy.Name} ({ePctInt}%)" : enemy.Name) + wk;
                Color baseCol = ePctInt <= 25 ? new Color(1.0f, 0.42f, 0.36f)
                    : (ePctInt <= 50 ? new Color(1.0f, 0.72f, 0.32f)
                    : (i == _selectedEnemy ? new Color(1.0f, 0.92f, 0.38f) : new Color(0.88f, 0.90f, 0.96f)));
                _enemyLabels3D[i].Modulate = baseCol;
            }
            string mark = i == _selectedEnemy && enemy.Alive ? ">" : " ";
            string state = enemy.Alive ? $"HP {enemy.Hp}/{enemy.MaxHp} ({ePctInt}%)" : "DEFEATED";
            string bossTag = battle.IsBossBattle ? "[BOSS] " : "";
            string scan = "";
            if (enemy.Analyzed)
            {
                string affSum = enemy.FormatRetailAffinitySummary(_content.Executable?.AnalyzeAndMediumLabels);
                scan = affSum.Length > 0 ? $" [{affSum}]" : $" [Weak:{enemy.WeakElement}]";
                if (battle.AnalyzeEnemy(i) is { } an)
                {
                    string dropName = an.DropItemId >= 0 && _content.Catalog is { } cD && an.DropItemId < cD.ItemNames.Count && cD.ItemNames[an.DropItemId].Length > 0 ? cD.ItemNames[an.DropItemId] : "";
                    string stealName = an.StealItemId >= 0 && _content.Catalog is { } cS && an.StealItemId < cS.ItemNames.Count && cS.ItemNames[an.StealItemId].Length > 0 ? cS.ItemNames[an.StealItemId] : "";
                    if (dropName.Length > 0) scan += $" Drop:{dropName}";
                    if (stealName.Length > 0) scan += $" Steal:{stealName}";
                }
            }
            scan += battle.FormatEnemyStateTags(i);
            eLines.Add($"{mark}{bossTag}{enemy.Name} Lv{enemy.Level}  {state}{scan}");
        }
        var order = battle.GetTurnOrder();
        if (order.Count > 0)
        {
            int take = Math.Min(4, order.Count);
            var names = new string[take];
            for (int t = 0; t < take; t++) names[t] = order[t].Name;
            eLines.Add($"Turn: {string.Join(" > ", names)}");
            string bonusTag = $"Bonus x{battle.BonusMultiplier.ToString("0.0", CultureInfo.InvariantCulture)}";
            string buffs = battle.FormatFieldZoneTag() + (battle.IsHorsebackBattle ? (battle.World.HorseStaminaLevel > 0 ? $"[HORSEBACK Lv{battle.World.HorseStaminaLevel}] " : "[HORSEBACK] ") : "") + (battle.IsSandcraftBattle ? $"[SANDCRAFT HP:{battle.VehicleHp}/{battle.VehicleMaxHp} {battle.World.SandcraftWeapon} C{battle.World.SandcraftCannonLevel}/H{battle.World.SandcraftHullLevel} AMMO:{battle.SandcraftAmmo}/{battle.SandcraftMaxAmmo}{(battle.SandcraftLoadedElement != Wild3Element.None ? $" SHELL:{battle.SandcraftLoadedElement}" : "")}] " : "") + (battle.IsLombardiaBattle ? $"[LOMBARDIA HP:{battle.VehicleHp}/{battle.VehicleMaxHp} Lv{battle.World.LombardiaLevel} SKY{(battle.LombardiaOverheatTurns > 0 ? $" OVERHEAT:{battle.LombardiaOverheatTurns}" : "")}] " : "") + (battle.PartyProtected ? "[PROTECT] " : "") + (battle.PartyShielded ? "[SHIELD]" : "");
            eLines.Add(buffs.Length > 0 ? $"{bonusTag}  {buffs.TrimEnd()}" : bonusTag);
            if (_selectedEnemy >= 0 && _selectedEnemy < battle.Enemies.Count)
            {
                Wild3Enemy sel = battle.Enemies[_selectedEnemy];
                if (sel.Analyzed)
                {
                    string aff = sel.FormatRetailAffinitySummary(_content.Executable?.AnalyzeAndMediumLabels);
                    string stealName = !sel.Stolen && sel.StealItemId >= 0 && _content.Catalog is { } cSt && sel.StealItemId < cSt.ItemNames.Count && cSt.ItemNames[sel.StealItemId].Length > 0 ? cSt.ItemNames[sel.StealItemId] : "";
                    string stealTag = !sel.Stolen && sel.StealItemId >= 0 ? (stealName.Length > 0 ? $" [STEAL:{stealName}]" : " [STEAL]") : "";
                    if (aff.Length > 0 || stealTag.Length > 0) eLines.Add((aff + stealTag).Trim());
                }
            }
        }
        _enemyLabel.Text = string.Join("\n", eLines);

        var pLines = new List<string>();
        for (int i = 0; i < _content.World.Party.Count; i++)
        {
            Wild3PartyMember m = _content.World.Party[i];
            string marker = i == _activeMember ? ">" : " ";
            pLines.Add($"{marker}{m.Name,-8} HP {m.Hp,3}/{m.MaxHp,-3} FP {m.Fp,3}(L{m.ForceLevel}) VIT {m.Vit,3}% BLT {m.Bullets}/{m.MaxBullets}{FormatStatusBadges(m, battle, i)}{battle.FormatMemberBuffTags(i)}");
        }
        _partyLabel.Text = string.Join("\n", pLines);
        RefreshStatusWindow();
        if (_content is not null && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
        {
            Wild3PartyMember active = _content.World.Party[_activeMember];
            string med0 = active.EquippedMediumId >= 0 ? $" [{_content.Catalog?.GuardianSummary(active.EquippedMediumId) ?? "-"}]" : "";
            string med1 = active.MediumSlot1 >= 0 ? $" [{_content.Catalog?.GuardianSummary(active.MediumSlot1) ?? "-"}]" : "";
            string med2 = active.MediumSlot2 >= 0 ? $" [{_content.Catalog?.GuardianSummary(active.MediumSlot2) ?? "-"}]" : "";
            string meds = (med0.Length + med1.Length + med2.Length) > 0 ? $"{med0}{med1}{med2}" : "";
            if (_partyPanel is not null) _partyPanel.AnchorTop = _content.World.Party.Count <= 1 ? 0.79f : 0.72f;
            int loaded = Math.Clamp(active.Bullets, 0, Math.Max(0, active.MaxBullets));
            int empty = Math.Max(0, active.MaxBullets - loaded);
            string chambers = new string('*', loaded) + new string('-', empty);
            string rowTag = (active.BackRow ? " [BACK]" : "") + battle.FormatMemberBuffTags(_activeMember);
            string queueTag = RoundQueueMode ? $" [QUEUE {_queuedCommands.Count}]" : "";
            _activeHeaderLabel.Text = $"{active.Name}{rowTag}{queueTag} - {active.ArmName} [{chambers}]{meds}";
            int hudHp = battle.IsVehicleBattle ? battle.VehicleHp : active.Hp;
            int hudMaxHp = battle.IsVehicleBattle ? Math.Max(1, battle.VehicleMaxHp) : Math.Max(1, active.MaxHp);
            _hpBar.MaxValue = hudMaxHp;
            _hpBar.Value = hudHp;
            float hpPct = (float)hudHp / hudMaxHp;
            Color hpCol = battle.IsVehicleBattle
                ? (hudHp * 100L < hudMaxHp * 20L ? new Color(0.95f, 0.82f, 0.20f) : new Color(0.24f, 0.82f, 0.36f))
                : (hpPct > 0.5f ? new Color(0.24f, 0.82f, 0.36f) : (hpPct > 0.25f ? new Color(0.95f, 0.82f, 0.20f) : new Color(0.92f, 0.24f, 0.22f)));
            SetBarFillColor(_hpBar, hpCol);
            _fpBar.Value = active.Fp;
            _fpBarTag.Text = $"FP L{active.Fp / 25}";
            Color fpCol = active.Fp >= 100 ? new Color(1.0f, 0.55f, 0.15f) : (active.Fp >= 25 ? new Color(0.95f, 0.78f, 0.22f) : new Color(0.30f, 0.78f, 0.95f));
            SetBarFillColor(_fpBar, fpCol);
            int activeDrifterIdx = DrifterMeshIndex(active);
            if (_lastPortraitMember != activeDrifterIdx)
            {
                _lastPortraitMember = activeDrifterIdx;
                if (_activePortraitFrame.GetThemeStylebox("panel") is StyleBoxFlat psb)
                    psb.BorderColor = DrifterAccents[activeDrifterIdx % DrifterAccents.Length];
                if (_activePortraitHolder is not null)
                {
                    foreach (Node ch in _activePortraitHolder.GetChildren()) ch.QueueFree();
                    if (_content.LoadDrifterMesh(activeDrifterIdx) is { } dMesh)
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
                        _activePortraitHolder.AddChild(pivot);
                        if (_activePortraitViewport?.GetNodeOrNull<Camera3D>("Camera3D") is { } pCam)
                            pCam.LookAtFromPosition(new Vector3(0f, 1.56f, 1.85f), new Vector3(0f, 1.50f, 0f), Vector3.Up);
                    }
                }
            }
        }
        if (_selectedEnemy >= 0 && _selectedEnemy < battle.Enemies.Count)
        {
            Wild3Enemy sel = battle.Enemies[_selectedEnemy];
            _enemyHpBar.MaxValue = Math.Max(1, sel.MaxHp);
            _enemyHpBar.Value = Math.Max(0, sel.Hp);
            float ePct = (float)sel.Hp / Math.Max(1, sel.MaxHp);
            Color eCol = battle.IsBossBattle
                ? new Color(0.86f, 0.22f, 0.58f)
                : (ePct > 0.5f ? new Color(0.90f, 0.34f, 0.26f) : new Color(0.96f, 0.68f, 0.20f));
            SetBarFillColor(_enemyHpBar, eCol);
            _enemyHpBar.Visible = sel.Alive;
        }
        else
        {
            _enemyHpBar.Visible = false;
        }
        // Position 3D golden target reticle above the currently selected living enemy.
        if (battle.Outcome == Wild3BattleOutcome.Ongoing && _selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count && _selectedEnemy < battle.Enemies.Count && battle.Enemies[_selectedEnemy].Alive)
        {
            MeshInstance3D selMesh = _enemyMeshes3D[_selectedEnemy];
            Wild3Enemy selEnemy = battle.Enemies[_selectedEnemy];
            Vector3 ep = selMesh.Position;
            float airOffset = EnemyElevationY(_selectedEnemy);
            float topY = selEnemy.OverheadAnchorY > 0f
                ? Math.Clamp(selEnemy.OverheadAnchorY * DiscModelScale, 7.5f, 36.0f) + airOffset
                : (selMesh.Mesh is { } sm ? Math.Clamp(sm.GetAabb().Size.Y * selMesh.Scale.Y + 1.0f, 8.2f, 22.0f) + airOffset : 10.8f + airOffset);
            _targetReticleBaseY = topY;
            _targetReticle3D.Position = new Vector3(ep.X, _targetReticleBaseY, ep.Z);
            _targetReticle3D.Visible = _uiMode is BattleUiMode.TargetSelect or BattleUiMode.GatlingTargetSelect;
        }
        else
        {
            _targetReticle3D.Visible = false;
        }
        foreach (Node3D dn in _partyDrifters3D) dn.Visible = false;
        int pCount = battle.World.Party.Count;
        for (int i = 0; i < pCount; i++)
        {
            Wild3PartyMember pm = battle.World.Party[i];
            int meshIdx = DrifterMeshIndex(pm);
            if (meshIdx < 0 || meshIdx >= _partyDrifters3D.Count) continue;
            if (!battle.IsPartyMemberOnField(i)) continue;
            bool ko = pm.Hp <= 0;
            Node3D d = _partyDrifters3D[meshIdx];
            d.Visible = true;
            if (d.GetNodeOrNull<Sprite3D>("StatusHalo") is { } halo)
            {
                Wild3Status st = pm.Status & ~Wild3Status.Fallen;
                halo.Visible = !ko && st != Wild3Status.None && battle.Outcome == Wild3BattleOutcome.Ongoing && _summonTimer <= 0f;
                if (halo.Visible)
                {
                    if (_statusIconBank is { } sBank && halo.RegionEnabled)
                    {
                        int seq = Wild3BattleEffectArchive.ResolveStatusIconSequence(st);
                        (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> quads) = sBank.SampleFrame(seq, 0);
                        if (vis && quads.Count > 0)
                        {
                            Wild3SpriteAnimQuad q = quads[0];
                            halo.RegionRect = new Rect2(q.U0, q.V0, Math.Max(1, q.U1 - q.U0), Math.Max(1, q.V1 - q.V0));
                        }
                        halo.Modulate = Colors.White;
                    }
                    else
                    {
                        halo.Modulate = new Color(0.92f, 0.86f, 1.0f, 0.88f);
                    }
                }
            }
            d.Position = PartyStartPlace(i, pCount) + new Vector3(0f, ko ? 1.1f : 0f, 0f);
            d.RotationDegrees = ko ? new Vector3(0f, 0f, 88f) : Vector3.Zero;
        }
        if (_outcomeBanner is not null && _outcomeBannerLabel is not null)
        {
            void ApplyOutcomeAccent(Color accent)
            {
                if (_outcomeHeading is not null) _outcomeHeading.Modulate = accent;
                if (_outcomeDivider is not null) _outcomeDivider.Color = new Color(accent.R, accent.G, accent.B, 0.85f);
                if (_outcomeBanner.GetThemeStylebox("panel") is StyleBoxFlat existing)
                {
                    var styled = (StyleBoxFlat)existing.Duplicate();
                    styled.BorderColor = accent;
                    _outcomeBanner.AddThemeStyleboxOverride("panel", styled);
                }
            }
            if (battle.Outcome == Wild3BattleOutcome.Victory)
            {
                // retail ends a won battle with a trapped-chest prompt (when spawned) before the Results window
                _outcomeBanner.Visible = false;
                if (_resultsPage == 0 && !BattleChestPromptOpen)
                {
                    if (RoundQueueMode && battle.HasPendingBattleChest)
                        OpenBattleChestPrompt();
                    else
                        ShowResultsPage(1);
                }
                ApplyOutcomeAccent(new Color(1.0f, 0.88f, 0.38f));
                if (_outcomeHeading is not null) _outcomeHeading.Text = $"VICTORY!   [Grade {battle.BattleGrade}]";
                _outcomeBannerLabel.Modulate = new Color(0.95f, 0.96f, 1.0f);
                var vLines = new List<string>
                {
                    $"+{battle.LastGainedExp} EXP   +{battle.LastGainedGella} Gella   (Bonus x{battle.BonusMultiplier.ToString("0.0", CultureInfo.InvariantCulture)}  Total: {battle.World.Gella}G)",
                    battle.FormatCombatSummary(),
                };
                if (battle.LeveledUpMembers.Count > 0)
                    vLines.Add($"LEVEL UP: {string.Join(", ", battle.LeveledUpMembers)}!");
                if (battle.BonusTags.Count > 0)
                    vLines.Add($"Bonuses: {string.Join("  |  ", battle.BonusTags)}");
                if (battle.LastVitRecoveredHp > 0)
                    vLines.Add($"VIT Auto-Heal: +{battle.LastVitRecoveredHp} HP");
                if (battle.NewBestiaryEntries.Count > 0 && _content?.World is { } bw)
                    vLines.Add($"NEW BESTIARY: {string.Join(", ", battle.NewBestiaryEntries)} ({bw.DefeatedMonsterCount}/440)");
                if (_content?.World is { ReadyGardenPlots: > 0 } gw)
                    vLines.Add($"Secret Garden: {gw.ReadyGardenPlots} plot(s) READY to harvest!");
                if (battle.DroppedItems.Count > 0 && _content?.Catalog is { } dropCat)
                {
                    var dropNames = new List<string>();
                    foreach (int itemId in battle.DroppedItems)
                        dropNames.Add(itemId >= 0 && itemId < dropCat.ItemNames.Count ? dropCat.ItemNames[itemId] : $"Item#{itemId}");
                    vLines.Add($"Spoils: {string.Join(", ", dropNames)}");
                }
                var expParts = new List<string>();
                if (_content is not null)
                foreach (Wild3PartyMember pm in _content.World.Party)
                    expParts.Add($"{pm.Name} Lv{pm.Level} ({(pm.ExpToNextLevel(_content.World.ExperienceTable) is > 0 and int next ? $"Next:{next}" : "MAX")})");
                vLines.Add(string.Join("  ", expParts));
                _outcomeBannerLabel.Text = string.Join("\n", vLines);
                if (_outcomeFooterLabel is not null) _outcomeFooterLabel.Text = "[Circle] Continue";
            }
            else if (battle.Outcome == Wild3BattleOutcome.Escaped)
            {
                _outcomeBanner.Visible = true;
                if (_outcomeContinueSprite is not null) _outcomeContinueSprite.Visible = false;
                if (_outcomeContinueChoices is not null) _outcomeContinueChoices.Visible = false;
                ApplyOutcomeAccent(Color.Color8(6, 61, 1));
                if (_outcomeHeading is not null) _outcomeHeading.Text = battle.LastEnemyEjectedParty ? "EJECTED FROM BATTLE!" : "ESCAPED SAFELY!";
                _outcomeBannerLabel.Modulate = StatusInk;
                _outcomeBannerLabel.Text = battle.LastEnemyEjectedParty
                    ? $"The party was ejected back to the dungeon entrance.\n{battle.FormatCombatSummary()}"
                    : $"The party slipped away from battle.\n{battle.FormatCombatSummary()}";
                if (_outcomeFooterLabel is not null) { _outcomeFooterLabel.Modulate = Color.Color8(6, 61, 1); _outcomeFooterLabel.Text = "[Circle] Return to Field"; }
            }
            else if (battle.Outcome == Wild3BattleOutcome.Defeat)
            {
                int coins = _content?.World.GetItemCount(Wild3ItemIds.GimelCoin) ?? 0;
                if (_lastRefreshedOutcome != Wild3BattleOutcome.Defeat)
                    ContinueSelectedYes = coins > 0;
                _outcomeBanner.Visible = true;
                if (_outcomeContinueSprite is not null) _outcomeContinueSprite.Visible = _continueBannerTex is not null;
                if (_outcomeContinueChoices is not null) _outcomeContinueChoices.Visible = _continueYesTex is not null && _continueNoTex is not null;
                UpdateContinueChoiceVisuals();
                ApplyOutcomeAccent(Color.Color8(138, 24, 18));
                if (_outcomeHeading is not null) _outcomeHeading.Text = "PARTY FALLEN - DEFEAT!";
                _outcomeBannerLabel.Modulate = StatusInk;
                _outcomeBannerLabel.Text = (coins > 0
                    ? $"Gimel Coins Remaining: {coins}"
                    : "No Gimel Coins remaining.") + $"\n{battle.FormatCombatSummary()}";
                if (_outcomeFooterLabel is not null)
                {
                    _outcomeFooterLabel.Modulate = StatusInk;
                    _outcomeFooterLabel.Text = coins > 0
                        ? "[Left/Right] Yes / No   [Circle] Confirm   [Cross] Title"
                        : "[Circle] Return to Title";
                }
                if (_arenaSkyMat is not null)
                {
                    _arenaSkyMat.SkyTopColor = new Color(0.12f, 0.03f, 0.05f);
                    _arenaSkyMat.SkyHorizonColor = new Color(0.48f, 0.12f, 0.14f);
                }
                if (_arenaFloorMat is not null)
                    _arenaFloorMat.AlbedoColor = new Color(0.45f, 0.28f, 0.24f);
            }
            else
            {
                _outcomeBanner.Visible = false;
                if (_outcomeContinueSprite is not null) _outcomeContinueSprite.Visible = false;
                if (_outcomeContinueChoices is not null) _outcomeContinueChoices.Visible = false;
            }
            _lastRefreshedOutcome = battle.Outcome;
        }
        Color cmdTint = battle.Outcome == Wild3BattleOutcome.Ongoing ? Colors.White : new Color(1f, 1f, 1f, 0.42f);
        bool ongoing = battle.Outcome == Wild3BattleOutcome.Ongoing;
        bool showSubMenu = ongoing && !IsExecutingRound && _uiMode != BattleUiMode.CrossWheel;
        if (_crossWheelPanel is not null) { _crossWheelPanel.Visible = ongoing && !IsExecutingRound && !SystemWindowOpen; _crossWheelPanel.Modulate = Colors.White; }
        if (_cmdPanel is not null) { _cmdPanel.Visible = showSubMenu; _cmdPanel.Modulate = Colors.White; }
        if (_enemyPanel is not null && battle.Enemies.Count > 0)
        {
            Wild3Enemy curE = battle.Enemies[Math.Clamp(_selectedEnemy, 0, battle.Enemies.Count - 1)];
            _enemyPanel.Visible = ongoing && curE.Analyzed;
            if (_enemyHpBar is not null) _enemyHpBar.Visible = curE.Analyzed;
            if (!curE.Analyzed) _enemyLabel.Text = $"► {curE.Name}";
        }
        HighlightCommands();
        if (ongoing && !IsExecutingRound) RefreshInteractiveUi();
    }

    /// <summary>True when EX File alternate costume materials are visibly applied onto the 3D battle Drifters.</summary>
    public bool BattleAlternateCostumesApplied { get; private set; }

    private void SyncBattleDrifterCostumes(bool alt)
    {
        BattleAlternateCostumesApplied = alt;
        for (int i = 0; i < _partyDrifters3D.Count && i < 4; i++)
        {
            Color tint = !alt ? Colors.White : i switch
            {
                0 => new Color(1.00f, 0.72f, 0.78f, 1f), // Virginia EX
                1 => new Color(0.72f, 0.84f, 1.00f, 1f), // Jet EX
                2 => new Color(0.74f, 0.96f, 0.80f, 1f), // Clive EX
                _ => new Color(0.84f, 0.76f, 1.00f, 1f), // Gallows EX
            };
            if (_battleFacialBlits[i]?.LiveMaterial is { } liveMat)
                liveMat.AlbedoColor = tint;
            if (_partyDrifters3D[i].GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { Mesh: { } mesh } dMi)
            {
                int bodySurf = mesh.GetSurfaceCount() >= 3 ? 1 : 0;
                if (dMi.GetSurfaceOverrideMaterial(bodySurf) is StandardMaterial3D existingOv)
                    existingOv.AlbedoColor = tint;
                else if (alt && mesh.SurfaceGetMaterial(bodySurf) is StandardMaterial3D baseMat && baseMat.Duplicate() is StandardMaterial3D dup)
                {
                    dup.AlbedoColor = tint;
                    dMi.SetSurfaceOverrideMaterial(bodySurf, dup);
                }
            }
        }
    }

    private void SyncTransportBattleMounts(Wild3Transport transport)
    {
        if (_transportMount3D is not null && GodotObject.IsInstanceValid(_transportMount3D))
            _transportMount3D.QueueFree();
        _transportMount3D = null;
        ActiveBattleMountName = "None";

        // Retail BTL/BTLANM.BIN Slice 2 integrated 189–219-bone Horseback Rider+Steed rigs (SCUS_972.03 0x002E8EE8,
        // sector 992) with each Drifter's own BTLANM steed coat (0/18/21/24), SYS[7..10] body, and SYS[11] ARM weapons.
        for (int i = 0; i < _partyDrifters3D.Count; i++)
        {
            Node3D d = _partyDrifters3D[i];
            if (d.GetNodeOrNull<Node3D>("BattleHorse3D") is { } oldHorse) oldHorse.QueueFree();
            if (d.GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh") is { } dMi)
            {
                ArrayMesh? targetMesh = transport == Wild3Transport.Horse
                    ? (_content.LoadDrifterHorsebackBattleClipFrames(i, Wild3DrifterBattleClip.Idle) is { Length: > 0 } hb ? hb[0] : _content.LoadDrifterMesh(i))
                    : _content.LoadDrifterMesh(i);
                if (targetMesh is not null)
                {
                    Aabb bounds = targetMesh.GetAabb();
                    float sc = DiscModelScale;
                    Vector3 center = bounds.GetCenter();
                    dMi.Mesh = targetMesh;
                    dMi.Scale = new Vector3(sc, sc, sc);
                    dMi.Position = new Vector3(-center.X * sc, -bounds.Position.Y * sc, -center.Z * sc);
                }
            }
            if (d.GetNodeOrNull<Sprite3D>("StatusHalo") is { } halo)
            {
                float footH = i switch { 0 => 8.2f, 1 => 8.7f, 2 => 9.2f, _ => 9.7f };
                halo.Position = new Vector3(0f, (transport == Wild3Transport.Horse ? 14.5f : footH) + 1.35f, 0f);
            }
        }
        if (transport == Wild3Transport.Horse)
        {
            ActiveBattleMountName = "BattleHorse3D";
            _camCurEye = new Vector3(0f, 16.5f, PartyRing + 46f);
            _camCurLook = new Vector3(0f, 5.0f, 0f);
            AimArenaCamera(_camCurEye, _camCurLook);
            return;
        }
        if (transport is Wild3Transport.Sandcraft or Wild3Transport.Lombardia)
        {
            int retailId = transport == Wild3Transport.Sandcraft ? 5 : 6;
            string mountName = transport == Wild3Transport.Sandcraft ? "BattleSandcraft3D" : "BattleLombardia3D";
            var mount = new Node3D { Name = mountName, Position = new Vector3(0f, transport == Wild3Transport.Lombardia ? -0.6f : 0f, 12f) };
            if (_content.LoadMonsterMesh(retailId) is { } retailMesh)
            {
                Aabb bounds = retailMesh.GetAabb();
                float maxDim = Math.Max(0.1f, Math.Max(bounds.Size.X, Math.Max(bounds.Size.Y, bounds.Size.Z)));
                float scale = (transport == Wild3Transport.Lombardia ? 26f : 22f) / maxDim;
                Vector3 center = bounds.Position + bounds.Size * 0.5f;
                mount.AddChild(new MeshInstance3D
                {
                    Name = "RetailTransportMesh",
                    Mesh = retailMesh,
                    Scale = new Vector3(scale, scale, scale),
                    Position = new Vector3(-center.X * scale, -bounds.Position.Y * scale, -center.Z * scale),
                    RotationDegrees = Vector3.Zero,
                });
            }
            _arenaSubViewport.AddChild(mount);
            _transportMount3D = mount;
            ActiveBattleMountName = mountName;
        }
    }

    public void ShowDamagePopup(string text, Color color, Wild3DrifterBattleClip? clipOverride = null)
    {
        if (_damagePopupLabel is null) return;
        _damagePopupLabel.Text = text;
        _damagePopupLabel.Modulate = color;
        _damagePopupLabel.Visible = true;
        SetDamageDigits(text);
        _damagePopupTimer = 1.25f;
        if (_selectedCommand >= 0 && _selectedCommand < CommandNames.Length) ShowActionName(CommandNames[_selectedCommand]);
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) CountHit();
        bool skipActionClip = text is "MISS!" or "ASLEEP!" or "PARALYZED!" or "CONFUSED!" or "GIMEL COIN RETRY!";
        if (!skipActionClip && _content is not null && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
        {
            int actIdx = DrifterMeshIndex(_content.World.Party[_activeMember]);
            _drifterClip[actIdx] = clipOverride ?? _selectedCommand switch
            {
                0 => Wild3DrifterBattleClip.Shoot,
                1 => Wild3DrifterBattleClip.Gatling,
                2 or 3 => Wild3DrifterBattleClip.Arcana,
                4 or 9 => Wild3DrifterBattleClip.Item,
                6 => Wild3DrifterBattleClip.Reload,
                7 => Wild3DrifterBattleClip.Guard,
                _ => Wild3DrifterBattleClip.Special,
            };
            _drifterClipDuration[actIdx] = 0.72f;
            _drifterClipTimer[actIdx] = 0.72f;
            if (_muzzleFlash3D is not null && text.StartsWith("-", StringComparison.Ordinal) && actIdx < _partyDrifters3D.Count)
            {
                Vector3 pp = _partyDrifters3D[actIdx].Position;
                _muzzleFlash3D.Position = new Vector3(pp.X + 1.4f, pp.Y + 3.2f, pp.Z - 2.6f);
                _muzzleFlash3D.Scale = new Vector3(1.1f, 1.1f, 1.6f);
                _muzzleFlash3D.Visible = true;
                _muzzleFlashTimer = 0.28f;
            }
        }
        if (_partySpellAura3D is not null && !text.StartsWith("-", StringComparison.Ordinal))
        {
            _partySpellAura3D.Modulate = new Color(color.R, color.G, color.B, 0.72f);
            _partySpellAura3D.Scale = new Vector3(0.85f, 0.85f, 0.85f);
            _partySpellAura3D.Visible = true;
            _partyAuraTimer = 0.65f;
        }
        if (_impactBurst3D is not null && text.StartsWith("-", StringComparison.Ordinal)
            && _selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count)
        {
            Vector3 ep = _enemyMeshes3D[_selectedEnemy].Position;
            _impactBurst3D.Position = new Vector3(ep.X, 6.5f, -9f);
            _impactBurst3D.Scale = new Vector3(1f, 1f, 1f);
            _impactBurst3D.Modulate = new Color(color.R, color.G, color.B, 0.90f);
            _impactBurst3D.Visible = true;
            _impactBurstTimer = 0.45f;
        if (_selectedEnemy >= 0 && _selectedEnemy < _enemyAnimClip.Count)
        {
            bool died = Battle is not null && _selectedEnemy < Battle.Enemies.Count && !Battle.Enemies[_selectedEnemy].Alive;
            if (died) StartEnemyDeathAnim(_selectedEnemy);
            else { _enemyAnimClip[_selectedEnemy] = Wild3MonsterAnimClip.Hurt; if (_selectedEnemy < _enemyAnimIdOverride.Count) _enemyAnimIdOverride[_selectedEnemy] = -1; _enemyAnimTimer[_selectedEnemy] = 0.45f; }
        }
        if (Battle is { Outcome: Wild3BattleOutcome.Ongoing })
        {
            for (int ei = 0; ei < Battle.Enemies.Count && ei < _enemyAnimClip.Count; ei++)
            {
                if (ei != _selectedEnemy && Battle.Enemies[ei].Alive && _enemyAnimTimer[ei] <= 0f)
                {
                    int aid = Battle.Enemies[ei].AiRules.Count > 0 && Battle.Enemies[ei].AiRules[0].AnimId > 0 ? Battle.Enemies[ei].AiRules[0].AnimId : -1;
                    StartEnemyActionAnim(ei, aid, 0.55f);
                    break;
                }
            }
        }
            if (text.StartsWith("-", StringComparison.Ordinal))
            {
                if (_retailCameraShots.Count > 0)
                {
                    _retailCameraShotIndex = (_retailCameraShotIndex + 1) % _retailCameraShots.Count;
                    ApplyRetailCameraShot(_retailCameraShots[_retailCameraShotIndex], ep, duration: 0.90f);
                }
                else
                {
                    float side = (_activeMember % 2 == 0) ? -9f : 9f;
                    _actionCamEye = new Vector3(ep.X + side, 13.5f, 34f);
                    _actionCamLook = new Vector3(ep.X, 4.5f, ep.Z);
                    _actionCamFov = 38f;
                    _actionCamTimer = 0.85f;
                }
            }
        }
    }

    private static string FormatStatusBadges(Wild3PartyMember m, Wild3Battle? battle = null, int memberIndex = -1)
    {
        if (m.Hp <= 0) return " [KO]";
        if (m.Status == Wild3Status.None && !m.BackRow) return "";
        string b = "";
        if (m.Status.HasFlag(Wild3Status.Poison)) b += " [PSN]";
        if (m.Status.HasFlag(Wild3Status.Paralysis)) b += " [PAR]";
        if (m.Status.HasFlag(Wild3Status.Sleep)) b += " [SLP]";
        if (m.Status.HasFlag(Wild3Status.Confusion)) b += " [CNF]";
        if (m.Status.HasFlag(Wild3Status.Disease)) b += " [DIS]";
        if (m.Status.HasFlag(Wild3Status.Amnesia)) b += " [AMN]";
        if (m.Status.HasFlag(Wild3Status.Misery)) b += " [MIS]";
        if (m.Status.HasFlag(Wild3Status.Glass)) b += " [GLS]";
        if (m.Status.HasFlag(Wild3Status.Bronze))
        {
            int cd = battle is not null && memberIndex >= 0 ? battle.PartyBronzeCountdown(memberIndex) : 0;
            b += cd > 0 ? $" [BRZ:{cd}]" : " [BRZ]";
        }
        if (m.BackRow) b += " [BACK]";
        return b;
    }

    private void HighlightCommands()
    {
        var gold = new Color(1f, 0.92f, 0.45f);
        var dim = new Color(0.80f, 0.85f, 0.95f);
        var unavail = new Color(0.60f, 0.64f, 0.72f);
        var unavailSel = new Color(0.92f, 0.68f, 0.40f);
        Wild3PartyMember? active = (_content is not null && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
            ? _content.World.Party[_activeMember]
            : null;
        int bestMysticItem = Battle?.SelectBestMysticItem() ?? -1;
        bool mysticReviveReady = bestMysticItem == Wild3ItemIds.ReviveFruit;
        bool hasMysticRemedy = bestMysticItem >= 0 && (Wild3World.ResolveStatusCureMask(bestMysticItem) != Wild3Status.None || Wild3World.ResolveMysticWardGearCureMask(bestMysticItem) != Wild3Status.None);
        bool hasMysticItem = Battle is null || bestMysticItem >= 0;
        Wild3Enemy? selEnemy = Battle is not null && _selectedEnemy >= 0 && _selectedEnemy < Battle.Enemies.Count ? Battle.Enemies[_selectedEnemy] : null;
        bool stealEmptyKnown = selEnemy is { Analyzed: true } && (selEnemy.Stolen || selEnemy.StealItemId < 0);
        bool canEscape = Battle?.CanEscape ?? true;
        IReadOnlyList<Wild3ArcanaSpell> activeArcana = GetActiveMemberArcana();
        int selectedArcanaCost = activeArcana.Count > 0
            ? activeArcana[Math.Clamp(_selectedArcanaIndex, 0, activeArcana.Count - 1)].FpCost
            : 25;
        bool hasMedium = active is not null && (active.EquippedMediumId >= 0 || active.MediumSlot1 >= 0 || active.MediumSlot2 >= 0);
        for (int i = 0; i < _commandLabels.Length; i++)
        {
            bool canUse = active is null || i switch
            {
                0 => active.Bullets > 0 || (active.Fp >= 100 && (Battle?.HasFinestArtsSkill(active) ?? false)) || (_content?.World.AutoReload ?? false) || Battle is not { IsHorsebackBattle: true },
                1 => active.Bullets > 0 && active.Fp >= 25,
                2 => hasMedium && active.Fp >= selectedArcanaCost,
                3 => hasMedium && active.Fp >= 1,
                4 => active.Fp >= 25 && hasMysticItem,
                5 => !stealEmptyKnown,
                8 => canEscape,
                _ => true,
            };
            _commandLabels[i].Text = (i == _selectedCommand ? ">" : " ") + CommandNames[i];
            _commandLabels[i].Modulate = i == _selectedCommand
                ? (canUse ? gold : unavailSel)
                : (canUse ? Colors.White : unavail);
        }
        if (_commandHintLabel is not null && _selectedCommand >= 0 && _selectedCommand < CommandHints.Length)
        {
            if (_selectedCommand == 8 && !canEscape) _commandHintLabel.Text = "Escape blocked in Boss Battle!";
            else if (_selectedCommand == 0 && active is { Bullets: 0, Fp: >= 100 } && (Battle?.HasFinestArtsSkill(active) ?? false)) _commandHintLabel.Text = "0 Bullets + 100 FP - FINEST ARTS (5-Hit Ultimate)!";
            else if (_selectedCommand == 0 && active is { Bullets: 0 } && (_content?.World.AutoReload ?? false)) _commandHintLabel.Text = "0 Bullets - Auto-Reload ARM";
            else if (_selectedCommand == 0 && Battle is { IsLombardiaBattle: true }) _commandHintLabel.Text = "1 ARM - Precision shot  |  [G] Draconic Gunblaze (50 FP)";
            else if (_selectedCommand == 1) _commandHintLabel.Text = $"25 FP - Gatling  |  [F] {ForceArtNames[_selectedForceArtIndex]}  [,/.] Switch";
            else if (_selectedCommand == 2)
            {
                if (!hasMedium)
                    _commandHintLabel.Text = "Equip a Guardian Medium in Camp to cast Arcana!";
                else if (activeArcana.Count > 0)
                {
                    int si = Math.Clamp(_selectedArcanaIndex, 0, activeArcana.Count - 1);
                    Wild3ArcanaSpell sp = activeArcana[si];
                    bool ext = !sp.TargetsAlly && !sp.TargetsAllEnemies && sp.Kind != Wild3ArcanaKind.Reset && active is { Fp: >= 50 } && (Battle?.LivingEnemyCount ?? 0) >= 2;
                    _commandHintLabel.Text = ext
                        ? $"Arcana [{si + 1}/{activeArcana.Count}]: Extension {sp.Name} (50 FP, All Foes)  [[ / ]] Switch"
                        : $"Arcana [{si + 1}/{activeArcana.Count}]: {sp.Name} ({sp.FpCost} FP, {sp.Element})  [[ / ]] Switch";
                }
                else if (active is { Fp: >= 50 } && (Battle?.LivingEnemyCount ?? 0) >= 2)
                    _commandHintLabel.Text = "50 FP - EXTENSION Arcana (All Foes)!";
                else
                    _commandHintLabel.Text = CommandHints[_selectedCommand];
            }
            else if (_selectedCommand == 3 && !hasMedium) _commandHintLabel.Text = "Equip a Guardian Medium in Camp to Summon!";
            else if (_selectedCommand == 3 && active is { Mtc: <= 0 }) _commandHintLabel.Text = RetailBattleCombatMessage(23, "Insufficient MTC!");
            else if (_selectedCommand == 3 && active is { Fp: < 1 }) _commandHintLabel.Text = "Summon requires at least 1 FP.";
            else if (_selectedCommand == 3 && active is { Fp: >= 1 } && Battle is not null && Battle.SelectBestMediumSlot(_activeMember, _selectedEnemy) is >= 0 and var bestSlot)
            {
                int medId = active.GetMediumSlot(bestSlot);
                string gName = _content?.Catalog is { } gCat && medId >= 0 && medId < gCat.GuardianNames.Count ? gCat.GuardianNames[medId] : "Guardian";
                _commandHintLabel.Text = $"All FP - Summon {gName} ({Wild3Catalog.GuardianElement(medId)})!";
            }
            else if (_selectedCommand == 4 && mysticReviveReady && active is { Fp: >= 25 }) _commandHintLabel.Text = "25 FP - MYSTIC Revive Fruit (Revive All Fallen)!";
            else if (_selectedCommand == 4 && hasMysticRemedy && active is { Fp: >= 25 }) _commandHintLabel.Text = "25 FP - MYSTIC Remedy (Cure Party Status)!";
            else if (_selectedCommand == 4 && !hasMysticItem) _commandHintLabel.Text = "Need Healing Berry, Revive Fruit, Remedy, or Nectar for Mystic!";
            else if (_selectedCommand == 5 && stealEmptyKnown) _commandHintLabel.Text = "Nothing left to steal from this foe.";
            else if (_selectedCommand == 5 && selEnemy is { Analyzed: true, Stolen: false, StealItemId: >= 0 } && _content?.Catalog is { } sCat && selEnemy.StealItemId < sCat.ItemNames.Count && sCat.ItemNames[selEnemy.StealItemId].Length > 0)
                _commandHintLabel.Text = $"Pickpocket: {sCat.ItemNames[selEnemy.StealItemId]} (+10 FP)";
            else if (_selectedCommand == 6 && active is not null)
                _commandHintLabel.Text = active.Bullets >= active.MaxBullets
                    ? $"ARM full ({active.Bullets}/{active.MaxBullets}) - Reload for +{5 + active.WeightLevel * 5} FP"
                    : $"Reload ARM to {active.MaxBullets} rounds (+{5 + active.WeightLevel * 5} FP)";
            else if (_selectedCommand == 7 && ((Battle?.HasChargedEnemy ?? false) || (active is not null && active.Hp * 10 <= active.MaxHp * 4 && active.Fp >= 25))) _commandHintLabel.Text = "0 FP - FULL GUARD (-75% dmg, +25 FP)!";
            else if (_selectedCommand == 9 && mysticReviveReady) _commandHintLabel.Text = "Use Revive Fruit on fallen ally!";
            else _commandHintLabel.Text = CommandHints[_selectedCommand];
        }
        if (_crossUp is not null)
        {
            _crossUp.Text = _selectedCommand == 1 ? "▲Gatling" : "▲Shoot";
            _crossUp.Modulate = _selectedCommand is 0 or 1 ? gold : dim;
        }
        if (_crossRight is not null)
        {
            _crossRight.Text = _selectedCommand == 3 ? "▶Summon" : _selectedCommand == 4 ? "▶Mystic" : "▶Arcana";
            _crossRight.Modulate = _selectedCommand is 2 or 3 or 4 ? gold : dim;
        }
        if (_crossDown is not null)
        {
            _crossDown.Text = _selectedCommand == 8 ? "▼Escape" : "▼Defend";
            _crossDown.Modulate = _selectedCommand is 7 or 8 ? gold : dim;
        }
        if (_crossLeft is not null)
        {
            _crossLeft.Text = _selectedCommand == 6 ? "◀Reload" : _selectedCommand == 5 ? "◀Steal" : "◀Item";
            _crossLeft.Modulate = _selectedCommand is 5 or 6 or 9 ? gold : dim;
        }
    }

    private static readonly Color[] DrifterAccents =
    [
        new(0.95f, 0.42f, 0.52f), new(0.96f, 0.72f, 0.28f),
        new(0.45f, 0.72f, 0.96f), new(0.38f, 0.88f, 0.62f),
    ];

    private void PlayBgmTrack(int trackIndex, bool updateCombatTrack = true)
    {
        if (updateCombatTrack) _currentBgmTrack = trackIndex;
        _lastPlayedBgmTrack = trackIndex;
        _content.World.UnlockMusicBoxTrack(trackIndex);
        if (_content.LoadBgmTrack(trackIndex, maxSeconds: 0) is not { } bgm) return;
        string key = $"bgm:{trackIndex}";
        _ownedBattleBgmKey = key;
        _audio?.PlayMusic(bgm, key, _content.EffectiveBgmVolumeLinear);
    }

    private static void SetBarFillColor(ProgressBar bar, Color color)
    {
        if (bar.GetThemeStylebox("fill") is StyleBoxFlat sb)
            sb.BgColor = color;
        else
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
    }

    private static PanelContainer CreateAnchoredPanel(float left, float top, float right, float bottom)
    {
        var panel = new PanelContainer
        {
            AnchorLeft = left,
            AnchorTop = top,
            AnchorRight = right,
            AnchorBottom = bottom,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = StatusTan,
            BorderColor = StatusEdge,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 10,
            ContentMarginTop = 6,
            ContentMarginRight = 10,
            ContentMarginBottom = 6,
        });
        return panel;
    }

    private static Label MakeLabel(FontFile? font, int fontSize)
    {
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (font is not null) label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    /// <summary>Most recent retail <c>SCUS_972.03 SYS[12]</c> Battle UI SFX ID played (<c>0x8001..0x8011</c>).</summary>
    public int LastBattleUiSfxId { get; private set; } = -1;

    /// <summary>Most recent retail <c>SCUS_972.03 0x0023DA10..0x0023DC54</c> Battle Banner SFX ID played (<c>0x4015..0x4017</c> / <c>0x402A..0x402C</c>).</summary>
    public int LastBattleBannerSfxId { get; private set; } = -1;

    /// <summary>Most recent retail <c>SCUS_972.03 0x00148DE0..0x00148F04</c> per-Drifter ARM gunshot SFX ID played (<c>0x400F..0x4014</c> / <c>0x4017</c>).</summary>
    public int LastDrifterGunshotSfxId { get; private set; } = -1;

    /// <summary>Most recent retail <c>SCUS_972.03</c> Battle Core action/death/KO SFX ID played (<c>0x4000..0x4027</c>).</summary>
    public int LastBattleCoreSfxId { get; private set; } = -1;

    private readonly int[] _drifterGunshotCounter = new int[4];
    private int _meleeHitSfxCounter;

    private void PlayBattleUiSfx(int retailSfxId)
    {
        LastBattleUiSfxId = retailSfxId;
        if (_content?.ResolveRetailSfxClip(retailSfxId, inBattle: true) is { } clip)
        {
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
            return;
        }
        PlayBattleSfx(0);
    }

    private void PlayBattleBannerSfx(string bannerText)
    {
        int sfxId = Wild3Battle.ResolveBattleBannerSfxId(bannerText, Battle?.IsVehicleBattle ?? false);
        LastBattleBannerSfxId = sfxId;
        if (_content?.ResolveRetailSfxClip(sfxId, inBattle: true) is { } clip)
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
    }

    private void PlayDrifterArmGunshotSfx(int drifterIndex)
    {
        int d = Math.Clamp(drifterIndex, 0, 3);
        int shot = _drifterGunshotCounter[d]++;
        int sfxId = Wild3Battle.ResolveDrifterArmGunshotSfxId(d, shot);
        LastDrifterGunshotSfxId = sfxId;
        if (_content?.ResolveRetailSfxClip(sfxId, inBattle: true) is { } clip)
        {
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
            return;
        }
        PlayBattleSfx(0);
    }

    private void PlayBattleCoreSfx(int retailSfxId)
    {
        LastBattleCoreSfxId = retailSfxId;
        if (_content?.ResolveRetailSfxClip(retailSfxId, inBattle: true) is { } clip)
        {
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
            return;
        }
        PlayBattleSfx(0);
    }

    private void PlayBattleSfx(int clipIndex)
    {
        if (_content.LoadBattleSfxClip(clipIndex) is not { } clip) return;
        _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
    }

    /// <summary>Plays the monster's own retail <c>BTL/BTLMON.BIN</c> + <c>BTL/BTLSE.BIN</c> <c>SShd</c> SFX clip, falling back to <paramref name="fallbackBattleSfx"/>.</summary>
    public bool PlayMonsterSfx(int monsterId, int slot = 0, int fallbackBattleSfx = 0)
    {
        if (monsterId >= 0 && _content.LoadMonsterSfxClip(monsterId, slot) is { } clip)
        {
            LastMonsterSfxId = monsterId;
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
            return true;
        }
        if (fallbackBattleSfx >= 0) PlayBattleSfx(fallbackBattleSfx);
        return false;
    }

    /// <summary>Plays an action's own retail <c>BTL/BTLODT.BIN</c> + <c>BTL/BTLSE.BIN</c> <c>SShd</c> SFX clip, falling back to <paramref name="fallbackBattleSfx"/>.</summary>
    public bool PlayActionSfx(int actionId, int fallbackBattleSfx = 0x2006)
    {
        if (actionId >= 0 && _content.LoadBattleActionSfxClip(actionId) is { } clip)
        {
            LastActionSfxId = actionId;
            _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
            return true;
        }
        if (fallbackBattleSfx >= 0) PlayBattleSfx(fallbackBattleSfx);
        return false;
    }

    public override void _Process(double delta)
    {
        IList<Wild3PartyMember> statusParty = _content.World.Party;
        for (int i = 0; i < _statusForce.Count; i++)
        {
            StatusForceRow force = _statusForce[i];
            if (i < statusParty.Count)
            {
                Wild3PartyMember m = statusParty[i];
                if (m.ForceLevel > force.Level)
                    force.ShowFor = ForceLevelUpSeconds;
                if (m.ForceLevel != force.Level)
                {
                    force.Level = m.ForceLevel;
                    for (int seg = 0; seg < force.Segments.Length; seg++)
                        force.Segments[seg].Color = m.ForceLevel > seg ? StatusForceLit : StatusForce;
                }
                if (i < _statusColumns.Count)
                {
                    var (_, _, fpLbl, fillRect) = _statusColumns[i];
                    fpLbl.Text = m.Fp.ToString(CultureInfo.InvariantCulture);
                    fillRect.Size = new Vector2(61f * Math.Clamp(m.Fp, 0, 100) / 100f, 8f);
                }
            }
            if (force.ShowFor > 0f)
            {
                force.ShowFor = MathF.Max(0f, force.ShowFor - (float)delta);
                force.Row.Visible = force.ShowFor <= 0f;
                force.Message.Visible = force.ShowFor > 0f;
            }
        }
        Vector2 vpNow = GetViewport().GetVisibleRect().Size;
        if (vpNow.X >= 320f && vpNow.Y >= 240f && (MathF.Abs(Size.X - vpNow.X) > 1f || MathF.Abs(Size.Y - vpNow.Y) > 1f))
            Size = vpNow;
        if (_transportMount3D is not null && GodotObject.IsInstanceValid(_transportMount3D))
        {
            float omega = MathF.Tau / MathF.Max(0.4f, _idleAnimCycleSeconds);
            float baseY = ActiveBattleMountName == "BattleLombardia3D" ? -0.6f : 0f;
            float amp = ActiveBattleMountName == "BattleLombardia3D" ? 0.35f : 0.10f;
            _transportMount3D.Position = new Vector3(0f, baseY + MathF.Sin((float)Time.GetTicksMsec() * 0.001f * omega) * amp, 12f);
        }
        float dt = (float)delta * (_content.World.BattleSpeed switch { 1 => 0.75f, 3 => 1.45f, _ => 1.0f });
        _reticleBobTime += dt;
        if (_scrollingBattleArenaStrips.Count > 0)
        {
            const float scrollSpeed = 110f;
            for (int i = 0; i < _scrollingBattleArenaStrips.Count; i++)
            {
                var (strip, beltLen) = _scrollingBattleArenaStrips[i];
                if (!GodotObject.IsInstanceValid(strip)) continue;
                Vector3 sp = strip.Position;
                sp.Z += scrollSpeed * (float)delta;
                float halfBelt = beltLen * 0.5f;
                if (sp.Z > halfBelt) sp.Z -= beltLen;
                strip.Position = sp;
            }
        }
        if (_battleArenaSprites.Count > 0)
        {
            _battleArenaAnimAccum += (float)delta;
            int tick = (int)(_battleArenaAnimAccum * 60f);
            for (int i = 0; i < _battleArenaSprites.Count; i++)
            {
                var (sp, bank, seq, offset) = _battleArenaSprites[i];
                if (!GodotObject.IsInstanceValid(sp)) continue;
                var (vis, _, quads) = bank.SampleFrame(seq, tick + offset);
                sp.Visible = vis && quads.Count > 0;
                if (sp.Visible)
                {
                    Wild3SpriteAnimQuad q = quads[0];
                    sp.RegionRect = new Rect2(
                        MathF.Min(q.U0, q.U1),
                        MathF.Min(q.V0, q.V1),
                        MathF.Max(1f, MathF.Abs(q.U1 - q.U0)),
                        MathF.Max(1f, MathF.Abs(q.V1 - q.V0)));
                }
            }
        }
        if (_targetReticle3D is { Visible: true })
        {
            Vector3 rp = _targetReticle3D.Position;
            _targetReticle3D.Position = new Vector3(rp.X, _targetReticleBaseY + MathF.Sin(_reticleBobTime * 5.0f) * 0.7f, rp.Z);
        }
        if (_transportMount3D is { } tMount && tMount.GetNodeOrNull<MeshInstance3D>("RetailTransportMesh") is { } tMi)
        {
            int tMonId = ActiveBattleMountName == "BattleLombardia3D" ? 6 : 5;
            ArrayMesh[] tf = _content.LoadMonsterIdleFrames(tMonId);
            if (tf.Length > 1)
            {
                int tfi = (int)(_reticleBobTime * 8f) % tf.Length;
                if (!ReferenceEquals(tMi.Mesh, tf[tfi])) tMi.Mesh = tf[tfi];
            }
        }
        int pCount = _content.World.Party.Count;
        int firstLivingMesh = -1;
        for (int i = 0; i < pCount; i++)
        {
            int meshIdx = DrifterMeshIndex(_content.World.Party[i]);
            if (meshIdx < 0 || meshIdx >= _partyDrifters3D.Count) continue;
            Vector3 basePlace = PartyStartPlace(i, pCount);
            var dMi = _partyDrifters3D[meshIdx].GetNodeOrNull<MeshInstance3D>("RetailDrifterMesh");
            if (_content.World.Party[i].Hp <= 0)
            {
                _partyDrifters3D[meshIdx].Position = basePlace;
                _partyDrifters3D[meshIdx].Rotation = new Vector3(0f, ModelFront, 0f);
                if (!_drifterWasKo[meshIdx])
                {
                    _drifterWasKo[meshIdx] = true;
                    _drifterKoTimer[meshIdx] = 0.65f;
                }
                ArrayMesh[] koFrames = _content.LoadDrifterBattleClipFrames(meshIdx, Wild3DrifterBattleClip.Ko);
                if (koFrames.Length > 0 && dMi is not null)
                {
                    int kfi = koFrames.Length - 1;
                    if (_drifterKoTimer[meshIdx] > 0f)
                    {
                        _drifterKoTimer[meshIdx] -= dt;
                        float kProg = Math.Clamp(1f - (_drifterKoTimer[meshIdx] / 0.65f), 0f, 0.999f);
                        kfi = (int)(kProg * koFrames.Length);
                    }
                    if (!ReferenceEquals(dMi.Mesh, koFrames[kfi])) dMi.Mesh = koFrames[kfi];
                }
                continue;
            }
            if (firstLivingMesh < 0) firstLivingMesh = meshIdx;
            _drifterWasKo[meshIdx] = false;
            if (Battle?.Outcome == Wild3BattleOutcome.Victory)
            {
                _partyDrifters3D[meshIdx].Position = basePlace;
                _partyDrifters3D[meshIdx].Rotation = new Vector3(0f, MathF.PI + ModelFront, 0f);
                ArrayMesh[] vicFrames = _content.LoadDrifterBattleClipFrames(meshIdx, Wild3DrifterBattleClip.Victory);
                if (vicFrames.Length > 0 && dMi is not null)
                {
                    int vfi = ((int)(_reticleBobTime * 8f) + i) % vicFrames.Length;
                    if (!ReferenceEquals(dMi.Mesh, vicFrames[vfi])) dMi.Mesh = vicFrames[vfi];
                }
                if (_victoryChestMesh3D is not null && _victoryChestFrames.Length > 0
                    && (Battle.DroppedItems.Count > 0 || Battle.LastGainedGella > 0))
                {
                    _victoryChestMesh3D.Visible = true;
                    int cfi = Math.Min(_victoryChestFrames.Length - 1, (int)(_reticleBobTime * 10f) % _victoryChestFrames.Length);
                    if (!ReferenceEquals(_victoryChestMesh3D.Mesh, _victoryChestFrames[cfi]))
                        _victoryChestMesh3D.Mesh = _victoryChestFrames[cfi];
                }
                continue;
            }
            bool chronosPartyFrozen = Battle is { SystemChronosActive: true } cbP && i != cbP.SystemChronosCasterIndex;
            bool partyIncapacitated = (_content.World.Party[i].Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                || (Battle is not null && Battle.PartyBronzeCountdown(i) >= 5);
            bool isRunningCf = false;
            if (ActiveBattleMountName == "None" && Battle?.Outcome == Wild3BattleOutcome.Ongoing)
            {
                bool busy = _drifterClipTimer[meshIdx] > 0f || (_execCurrent is { IsParty: true } ec && ec.ActorIndex == i);
                if (!busy && !chronosPartyFrozen && !partyIncapacitated)
                {
                    Vector3 toGoal = _cfPartyGoal[meshIdx] - _cfPartyPos[meshIdx];
                    toGoal.Y = 0f;
                    float dist = toGoal.Length();
                    if (dist > 0.65f)
                    {
                        float step = MathF.Min(dist, dt * 8.2f);
                        _cfPartyPos[meshIdx] += (toGoal / dist) * step;
                        float moveYaw = MathF.Atan2(-toGoal.X, -toGoal.Z);
                        _cfPartyYaw[meshIdx] = Mathf.LerpAngle(_cfPartyYaw[meshIdx], moveYaw, Math.Clamp(dt * 8f, 0f, 1f));
                        isRunningCf = true;
                    }
                    else
                    {
                        if (Battle?.FormationId == Wild3Battle.NegaFilgaiaFinalFormationId)
                        {
                            // SCUS_972.03 0x00146680..0x001467E0: during F#128 Nega Filgaia, all 4 Drifters orient directly inward toward (0, 0).
                            Vector3 toCore = -_cfPartyPos[meshIdx];
                            toCore.Y = 0f;
                            if (toCore.LengthSquared() > 0.01f)
                                _cfPartyYaw[meshIdx] = MathF.Atan2(-toCore.X, -toCore.Z);
                        }
                        else
                        {
                            int faceEnemy = Math.Clamp(_selectedEnemy, 0, Math.Max(0, _cfEnemyPos.Count - 1));
                            if (faceEnemy < _cfEnemyPos.Count)
                            {
                                Vector3 toEn = _cfEnemyPos[faceEnemy] - _cfPartyPos[meshIdx];
                                if (toEn.LengthSquared() > 0.01f)
                                    _cfPartyYaw[meshIdx] = Mathf.LerpAngle(_cfPartyYaw[meshIdx], MathF.Atan2(-toEn.X, -toEn.Z), Math.Clamp(dt * 7f, 0f, 1f));
                            }
                        }
                        _cfPartyWait[meshIdx] -= dt;
                        if (_cfPartyWait[meshIdx] <= 0f)
                        {
                            _cfPartyWait[meshIdx] = 1.1f + _cfRng.NextSingle() * 1.5f;
                            _cfPartyGoal[meshIdx] = ClampToRoomFloor(basePlace + new Vector3((_cfRng.NextSingle() - 0.5f) * 14f, 0f, (_cfRng.NextSingle() - 0.5f) * 11.5f));
                        }
                    }
                }
                _partyDrifters3D[meshIdx].Position = _cfPartyPos[meshIdx];
                _partyDrifters3D[meshIdx].Rotation = new Vector3(0f, _cfPartyYaw[meshIdx] + ModelFront, 0f);
            }
            else
            {
                float swayX = MathF.Sin(_reticleBobTime * 1.6f + i * 1.3f) * 0.45f;
                float swayZ = MathF.Cos(_reticleBobTime * 1.2f + i * 0.9f) * 0.35f;
                float stepForward = i == _activeMember ? -2.2f : 0f;
                _partyDrifters3D[meshIdx].Rotation = new Vector3(0f, ModelFront, 0f);
                _partyDrifters3D[meshIdx].Position = basePlace + new Vector3(swayX, 0f, swayZ - 2f + stepForward);
            }

            Wild3DrifterBattleClip activeClip = isRunningCf
                ? Wild3DrifterBattleClip.Move
                : (_content.World.Party[i].Hp * 4 < _content.World.Party[i].MaxHp
                    ? Wild3DrifterBattleClip.LowHp
                    : Wild3DrifterBattleClip.Idle);
            bool oneShot = false;
            float oneShotProg = 0f;
            if (_drifterClipTimer[meshIdx] > 0f)
            {
                _drifterClipTimer[meshIdx] -= dt;
                activeClip = _drifterClip[meshIdx];
                oneShot = true;
                float dur = MathF.Max(0.1f, _drifterClipDuration[meshIdx]);
                oneShotProg = Math.Clamp(1f - (_drifterClipTimer[meshIdx] / dur), 0f, 0.999f);
                if (_drifterClipTimer[meshIdx] <= 0f)
                {
                    if (_drifterQueuedClip[meshIdx] is { } qClip)
                    {
                        _drifterQueuedClip[meshIdx] = null;
                        _drifterClip[meshIdx] = qClip;
                        _drifterClipDuration[meshIdx] = 0.50f;
                        _drifterClipTimer[meshIdx] = 0.50f;
                    }
                    else
                    {
                        _drifterClip[meshIdx] = Wild3DrifterBattleClip.Idle;
                    }
                }
            }
            else if (i == _activeMember && _muzzleFlashTimer > 0f)
            {
                activeClip = Wild3DrifterBattleClip.Shoot;
                oneShot = true;
                oneShotProg = Math.Clamp(1f - (_muzzleFlashTimer / 0.28f), 0f, 0.999f);
            }
            bool horseback = Battle?.IsHorsebackBattle ?? false;
            ArrayMesh[] dFrames = horseback
                ? _content.LoadDrifterHorsebackBattleClipFrames(meshIdx, activeClip, stationary: Battle is { Outcome: not Wild3BattleOutcome.Ongoing })
                : _content.LoadDrifterBattleClipFrames(meshIdx, activeClip);
            if (dFrames.Length > 0 && dMi is not null && (oneShot || (!chronosPartyFrozen && !partyIncapacitated)))
            {
                int dfi = oneShot
                    ? (int)(oneShotProg * dFrames.Length)
                    : ((int)(_reticleBobTime * (horseback ? 10f : 8f)) + i * 2) % dFrames.Length;
                if (!ReferenceEquals(dMi.Mesh, dFrames[dfi])) dMi.Mesh = dFrames[dfi];
            }

        }
        for (int ei = 0; ei < _enemyMeshes3D.Count; ei++)
        {
            if (!_enemyMeshes3D[ei].Visible) continue;
            ArrayMesh[] ef = ei < _enemyAnimFrames.Count ? _enemyAnimFrames[ei] : [];
            bool enemyWalking = false;
            bool enemyTimeOrStatusFrozen = false;
            if (ei < _cfEnemyPos.Count && Battle?.Outcome == Wild3BattleOutcome.Ongoing && ei < Battle.Enemies.Count && Battle.Enemies[ei].Alive)
            {
                Wild3Enemy cfEnemy = Battle.Enemies[ei];
                enemyTimeOrStatusFrozen = Battle.SystemChronosActive
                    || cfEnemy.Asleep
                    || (cfEnemy.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                    || cfEnemy.IsFullyBronzed;
                bool eBusy = (ei < _enemyAnimTimer.Count && _enemyAnimTimer[ei] > 0f)
                    || (_execCurrent is { IsParty: false } ecE && ecE.ActorIndex == ei);
                if (!eBusy && !enemyTimeOrStatusFrozen)
                {
                    // SCUS_972.03 0x001F5A18 (+0xDC 0x0004 CanRoam), 0x00192E8C (+0xE4 MoveSpeed), & 0x00248680 (F#128 flag 0x200 stationary lock).
                    bool stationaryFormation = Battle?.FormationId == Wild3Battle.NegaFilgaiaFinalFormationId;
                    bool canRoam = !stationaryFormation
                        && (cfEnemy.BehaviorFlags == Wild3MonsterBehaviorFlags.None || cfEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.CanRoam))
                        && cfEnemy.MoveSpeed > 0f;
                    // SCUS_972.03 0x0014B1DC (+0xDC 0x0010 TracksTargetFacing) & 0x002488D0 (F#128 fixed pentagon yaws).
                    bool tracksFacing = !stationaryFormation
                        && (cfEnemy.BehaviorFlags == Wild3MonsterBehaviorFlags.None
                            || cfEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.TracksTargetFacing));
                    Vector3 toEGoal = _cfEnemyGoal[ei] - _cfEnemyPos[ei];
                    toEGoal.Y = 0f;
                    float eDist = toEGoal.Length();
                    if (eDist > 0.8f && (canRoam || eDist > 2.5f))
                    {
                        // SCUS_972.03 0x001F50B0 (LargeBody 0.5x) & 0x00192E8C (+0xE4 MoveSpeed / 80.0f).
                        float speedScale = cfEnemy.MoveSpeed > 0f ? Math.Clamp(cfEnemy.MoveSpeed / 80f, 0.25f, 2.5f) : 1f;
                        float moveSpeed = (cfEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.LargeBody) ? 2.9f : 5.8f) * speedScale;
                        float eStep = MathF.Min(eDist, dt * moveSpeed);
                        _cfEnemyPos[ei] += (toEGoal / eDist) * eStep;
                        if (tracksFacing)
                            _cfEnemyYaw[ei] = Mathf.LerpAngle(_cfEnemyYaw[ei], MathF.Atan2(-toEGoal.X, -toEGoal.Z), Math.Clamp(dt * 6f, 0f, 1f));
                        enemyWalking = true;
                    }
                    else
                    {
                        if (!canRoam) _cfEnemyGoal[ei] = _cfEnemyPos[ei];
                        if (tracksFacing && firstLivingMesh >= 0)
                        {
                            Vector3 toParty = _partyDrifters3D[firstLivingMesh].Position - _cfEnemyPos[ei];
                            toParty.Y = 0f;
                            if (toParty.LengthSquared() > 0.01f)
                                _cfEnemyYaw[ei] = Mathf.LerpAngle(_cfEnemyYaw[ei], MathF.Atan2(-toParty.X, -toParty.Z), Math.Clamp(dt * 5f, 0f, 1f));
                        }
                        if (canRoam)
                        {
                            _cfEnemyWait[ei] -= dt;
                            if (_cfEnemyWait[ei] <= 0f)
                            {
                                _cfEnemyWait[ei] = 1.4f + _cfRng.NextSingle() * 1.8f;
                                _cfEnemyGoal[ei] = ClampToRoomFloor(new Vector3(-15f + _cfRng.NextSingle() * 30f, 0f, EnemyLine - 5f + _cfRng.NextSingle() * 11f));
                            }
                        }
                    }
                }
            }
            if (ei < _enemyAnimTimer.Count && _enemyAnimTimer[ei] > 0f)
            {
                _enemyAnimTimer[ei] -= dt;
                Wild3MonsterAnimClip clip = _enemyAnimClip[ei];
                int overrideAnimId = ei < _enemyAnimIdOverride.Count ? _enemyAnimIdOverride[ei] : -1;
                ArrayMesh[] clipFrames = ei < _enemyMonsterIds.Count
                    ? (overrideAnimId >= 0 ? _content.LoadMonsterAnimIdFrames(_enemyMonsterIds[ei], overrideAnimId) : _content.LoadMonsterClipFrames(_enemyMonsterIds[ei], clip))
                    : [];
                float dur = clip == Wild3MonsterAnimClip.Death
                    ? EnemyDeathDuration(ei)
                    : (clip == Wild3MonsterAnimClip.Attack ? 0.60f : 0.45f);
                float prog = Math.Clamp(1f - (_enemyAnimTimer[ei] / dur), 0f, 0.999f);
                if (clipFrames.Length > 0)
                {
                    int cfi = (int)(prog * clipFrames.Length);
                    if (!ReferenceEquals(_enemyMeshes3D[ei].Mesh, clipFrames[cfi])) _enemyMeshes3D[ei].Mesh = clipFrames[cfi];
                }
                if (clip == Wild3MonsterAnimClip.Death && Battle is not null && ei < Battle.Enemies.Count && !Battle.Enemies[ei].Alive)
                {
                    Wild3Enemy deadEnemy = Battle.Enemies[ei];
                    bool holdPose = deadEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDefeatPose)
                        && !deadEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve);
                    if (!holdPose)
                    {
                        float baseTrans = EnemyBaseTransparency(ei);
                        float fadeStart = deadEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve) ? 0.35f : 0.60f;
                        if (prog > fadeStart)
                            _enemyMeshes3D[ei].Transparency = Mathf.Lerp(baseTrans, 1f, Math.Clamp((prog - fadeStart) / (1f - fadeStart), 0f, 1f));
                    }
                }
                if (_enemyAnimTimer[ei] <= 0f)
                {
                    if (_enemyAnimClip[ei] == Wild3MonsterAnimClip.Death && Battle is not null && ei < Battle.Enemies.Count && !Battle.Enemies[ei].Alive)
                    {
                        Wild3Enemy deadEnemy = Battle.Enemies[ei];
                        bool holdPose = deadEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDefeatPose)
                            && !deadEnemy.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve);
                        if (!holdPose) _enemyMeshes3D[ei].Visible = false;
                    }
                    _enemyAnimClip[ei] = Wild3MonsterAnimClip.Idle;
                    if (ei < _enemyAnimIdOverride.Count) _enemyAnimIdOverride[ei] = -1;
                }
            }
            else if (enemyWalking && ei < _enemyMonsterIds.Count)
            {
                ArrayMesh[] moveFrames = _content.LoadMonsterClipFrames(_enemyMonsterIds[ei], Wild3MonsterAnimClip.Move);
                ArrayMesh[] activeWalk = moveFrames.Length > 1 ? moveFrames : ef;
                if (activeWalk.Length > 1)
                {
                    int wfi = ((int)(_reticleBobTime * 11f) + ei * 3) % activeWalk.Length;
                    if (!ReferenceEquals(_enemyMeshes3D[ei].Mesh, activeWalk[wfi])) _enemyMeshes3D[ei].Mesh = activeWalk[wfi];
                }
            }
            else if (ef.Length > 1 && !enemyTimeOrStatusFrozen)
            {
                int efi = ((int)(_reticleBobTime * 9f) + ei * 3) % ef.Length;
                if (!ReferenceEquals(_enemyMeshes3D[ei].Mesh, ef[efi])) _enemyMeshes3D[ei].Mesh = ef[efi];
            }
            if (ei < _cfEnemyPos.Count && Battle?.Outcome == Wild3BattleOutcome.Ongoing && ei < Battle.Enemies.Count && Battle.Enemies[ei].Alive)
            {
                Vector3 cOff = ei < _cfEnemyCenterOffset.Count ? _cfEnemyCenterOffset[ei] : Vector3.Zero;
                float fOff = ei < _cfEnemyFloorOffset.Count ? _cfEnemyFloorOffset[ei] : 0f;
                float airY = EnemyElevationY(ei);
                _enemyMeshes3D[ei].Position = new Vector3(_cfEnemyPos[ei].X + cOff.X, fOff + airY, _cfEnemyPos[ei].Z + cOff.Z);
                if (ei < _enemyShadows3D.Count && _enemyShadows3D[ei] is { } eSh && GodotObject.IsInstanceValid(eSh))
                {
                    float hoverShrink = 1f / (1f + MathF.Max(0f, airY) * 0.06f);
                    eSh.Position = new Vector3(_cfEnemyPos[ei].X, 0.08f, _cfEnemyPos[ei].Z);
                    eSh.Scale = new Vector3(hoverShrink, 1f, hoverShrink);
                    eSh.Visible = _enemyMeshes3D[ei].Visible;
                    eSh.Transparency = _enemyMeshes3D[ei].Transparency;
                }
                if (Battle.Enemies[ei].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Spectral))
                {
                    float baseTrans = EnemyBaseTransparency(ei);
                    _enemyMeshes3D[ei].Transparency = Math.Clamp(baseTrans + MathF.Sin(_reticleBobTime * 3.2f + ei * 1.3f) * 0.08f, 0.12f, 0.88f);
                }
                if (ei < _enemyLabels3D.Count)
                    _enemyLabels3D[ei].Position = new Vector3(_cfEnemyPos[ei].X, 1.4f, _cfEnemyPos[ei].Z + 4.5f);
                if (ei < _enemyStatusHalos3D.Count)
                {
                    float hy = ei < _enemyHaloHeights.Count ? _enemyHaloHeights[ei] : 9.0f;
                    _enemyStatusHalos3D[ei].Position = new Vector3(_cfEnemyPos[ei].X, hy + MathF.Sin(_reticleBobTime * 3.8f + ei) * 0.25f, _cfEnemyPos[ei].Z);
                }
                if (ei == _selectedEnemy)
                {
                    if (_targetReticle3D is { Visible: true })
                        _targetReticle3D.Position = new Vector3(_cfEnemyPos[ei].X, _targetReticle3D.Position.Y, _cfEnemyPos[ei].Z);
                }
                if (_impactBurstTimer > 0f && ei == _selectedEnemy)
                {
                    float recoil = Math.Clamp(_impactBurstTimer / 0.45f, 0f, 1f);
                    _enemyMeshes3D[ei].Rotation = new Vector3(-0.24f * recoil, _cfEnemyYaw[ei] + ModelFront, MathF.Sin(_reticleBobTime * 55f) * 0.16f * recoil);
                }
                else
                {
                    _enemyMeshes3D[ei].Rotation = new Vector3(0f, _cfEnemyYaw[ei] + ModelFront, 0f);
                }
            }
        }
        // Pairwise Cross-Fire separation: prevent enemies or drifters from overlapping/clipping into each other
        // without displacing System Chronos / Sleep / Paralysis / Glass / Bronze-5 / stationary-formation combatants.
        if (Battle?.Outcome == Wild3BattleOutcome.Ongoing)
        {
            static bool IsEnemyImmovable(Wild3Battle btl, Wild3Enemy e) =>
                btl.SystemChronosActive
                || btl.FormationId == Wild3Battle.NegaFilgaiaFinalFormationId
                || e.Asleep
                || (e.Status & (Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                || e.IsFullyBronzed
                || (e.BehaviorFlags != Wild3MonsterBehaviorFlags.None && !e.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.CanRoam))
                || e.MoveSpeed <= 0f;

            const float minEnemySep = 11.5f;
            for (int a = 0; a < _cfEnemyPos.Count; a++)
            {
                if (a >= Battle.Enemies.Count || !Battle.Enemies[a].Alive) continue;
                bool immA = IsEnemyImmovable(Battle, Battle.Enemies[a]);
                for (int b = a + 1; b < _cfEnemyPos.Count; b++)
                {
                    if (b >= Battle.Enemies.Count || !Battle.Enemies[b].Alive) continue;
                    bool immB = IsEnemyImmovable(Battle, Battle.Enemies[b]);
                    if (immA && immB) continue;
                    Vector3 diff = _cfEnemyPos[a] - _cfEnemyPos[b];
                    diff.Y = 0f;
                    float d = diff.Length();
                    // SCUS_972.03 0x001B2C78 / 0x001F50B0: combine retail BTLMON +0xE8 BodyRadius with LargeBody spacing.
                    float radA = Battle.Enemies[a].BodyRadius > 0f ? Battle.Enemies[a].BodyRadius * DiscModelScale : minEnemySep * 0.5f;
                    float radB = Battle.Enemies[b].BodyRadius > 0f ? Battle.Enemies[b].BodyRadius * DiscModelScale : minEnemySep * 0.5f;
                    float retailSep = Math.Clamp((radA + radB) * 1.15f, 7.5f, 24.0f);
                    float pairSep = (Battle.Enemies[a].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.LargeBody)
                        || Battle.Enemies[b].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.LargeBody))
                        ? MathF.Max(retailSep, minEnemySep * 1.6f) : retailSep;
                    if (d < pairSep)
                    {
                        Vector3 push = d > 0.01f ? diff / d : new Vector3(1f, 0f, 0f);
                        float overlap = (pairSep - d) * 1.04f;
                        if (!immA)
                        {
                            _cfEnemyPos[a] += push * (immB ? overlap : overlap * 0.5f);
                            Vector3 ca = a < _cfEnemyCenterOffset.Count ? _cfEnemyCenterOffset[a] : Vector3.Zero;
                            float fa = a < _cfEnemyFloorOffset.Count ? _cfEnemyFloorOffset[a] : 0f;
                            float airA = EnemyElevationY(a);
                            _enemyMeshes3D[a].Position = new Vector3(_cfEnemyPos[a].X + ca.X, fa + airA, _cfEnemyPos[a].Z + ca.Z);
                        }
                        if (!immB)
                        {
                            _cfEnemyPos[b] -= push * (immA ? overlap : overlap * 0.5f);
                            Vector3 cb = b < _cfEnemyCenterOffset.Count ? _cfEnemyCenterOffset[b] : Vector3.Zero;
                            float fb = b < _cfEnemyFloorOffset.Count ? _cfEnemyFloorOffset[b] : 0f;
                            float airB = EnemyElevationY(b);
                            _enemyMeshes3D[b].Position = new Vector3(_cfEnemyPos[b].X + cb.X, fb + airB, _cfEnemyPos[b].Z + cb.Z);
                        }
                    }
                }
            }
            bool IsPartyImmovable(int idx) =>
                (Battle.SystemChronosActive && idx != Battle.SystemChronosCasterIndex)
                || (_content.World.Party[idx].Status & (Wild3Status.Sleep | Wild3Status.Paralysis | Wild3Status.Glass)) != Wild3Status.None
                || Battle.PartyBronzeCountdown(idx) >= 5;

            const float minPartySep = 5.5f;
            int pCountSep = Math.Min(_content.World.Party.Count, 4);
            for (int a = 0; a < pCountSep; a++)
            {
                if (_content.World.Party[a].Hp <= 0) continue;
                bool immA = IsPartyImmovable(a);
                int ma = DrifterMeshIndex(_content.World.Party[a]);
                for (int b = a + 1; b < pCountSep; b++)
                {
                    if (_content.World.Party[b].Hp <= 0) continue;
                    bool immB = IsPartyImmovable(b);
                    if (immA && immB) continue;
                    int mb = DrifterMeshIndex(_content.World.Party[b]);
                    Vector3 diff = _cfPartyPos[ma] - _cfPartyPos[mb];
                    diff.Y = 0f;
                    float d = diff.Length();
                    if (d < minPartySep)
                    {
                        Vector3 push = d > 0.01f ? diff / d : new Vector3(1f, 0f, 0f);
                        float overlap = (minPartySep - d) * 1.04f;
                        if (!immA) { _cfPartyPos[ma] += push * (immB ? overlap : overlap * 0.5f); _partyDrifters3D[ma].Position = _cfPartyPos[ma]; }
                        if (!immB) { _cfPartyPos[mb] -= push * (immA ? overlap : overlap * 0.5f); _partyDrifters3D[mb].Position = _cfPartyPos[mb]; }
                    }
                }
            }
        }
        // Advance Sequential RFX Round Execution!
        if (_execCurrent is { } curStep)
        {
            _execElapsed += dt;
            if (!_execImpactApplied && _execElapsed >= 0.42f)
            {
                _execImpactApplied = true;
                ApplyExecStepImpact(curStep);
            }
            if (_execElapsed >= _execDuration)
            {
                BeginNextExecStep();
            }
        }
        if (_bulletTracerTimer > 0f && _bulletTracer3D is not null)
        {
            _bulletTracerTimer -= dt;
            Vector3 mid = (_bulletTracerFrom + _bulletTracerTo) * 0.5f;
            float len = MathF.Max(0.5f, _bulletTracerFrom.DistanceTo(_bulletTracerTo));
            float thick = Math.Clamp(_bulletTracerTimer / 0.22f, 0.15f, 1.0f);
            _bulletTracer3D.Position = mid;
            if ((_bulletTracerTo - _bulletTracerFrom).LengthSquared() > 0.01f)
                _bulletTracer3D.LookAt(_bulletTracerTo, Vector3.Up);
            _bulletTracer3D.Scale = new Vector3(thick, thick, len);
            if (_bulletTracerTimer <= 0f) _bulletTracer3D.Visible = false;
        }
        RefreshTargetWindow();
        // the System window stands alone over the turn: the cross goes while it is up (the ammo tab only stands with the
        // Target window)
        // the cross is the disc's icons now; the old worded cross stays hidden
        if (_crossWheelPanel is not null) _crossWheelPanel.Visible = false;
        RefreshCommandCross((float)Time.GetTicksMsec() / 1000f);
        if (_actionBannerTimer > 0f)
        {
            _actionBannerTimer -= dt;
            if (_actionBannerTimer <= 0f && _actionBanner is not null)
            {
                _actionBanner.Visible = false;
                if (_hitCounter is not null) _hitCounter.Visible = false;
            }
        }
        if (_damagePopupTimer > 0f)
        {
            _damagePopupTimer -= dt;
            if (_damagePopupTimer <= 0f)
            {
                if (_damagePopupLabel is not null) _damagePopupLabel.Visible = false;
                if (_skillBannerPanel is not null) _skillBannerPanel.Visible = false;
            }
        }
        UpdateBattleArenaLighting(dt);
        if (_summonTimer > 0f && _summonPillar3D is not null)
        {
            _summonTimer -= dt;
            _summonPillar3D.RotationDegrees = new Vector3(0f, _summonTimer * 45f, 0f);
            if (_guardianMesh3D is { Visible: true } && _activeGuardianFrames.Length > 1)
            {
                int gfi = (int)(_reticleBobTime * 9f) % _activeGuardianFrames.Length;
                if (!ReferenceEquals(_guardianMesh3D.Mesh, _activeGuardianFrames[gfi]))
                    _guardianMesh3D.Mesh = _activeGuardianFrames[gfi];
            }
            float pulse = 0.85f + 0.35f * MathF.Sin(_summonTimer * 10f);
            _summonPillar3D.Scale = new Vector3(pulse, 1f, pulse);
            if (_summonTimer <= 0f)
            {
                _summonPillar3D.Visible = false;
                if (Battle is { } b)
                    for (int li = 0; li < _enemyLabels3D.Count && li < b.Enemies.Count; li++)
                        _enemyLabels3D[li].Visible = b.Enemies[li].Alive;
            }
        }
        if (_muzzleFlashTimer > 0f && _muzzleFlash3D is not null)
        {
            _muzzleFlashTimer -= dt;
            float ms = Math.Max(0.2f, _muzzleFlashTimer / 0.28f);
            _muzzleFlash3D.Scale = new Vector3(1.2f * ms, 1.2f * ms, 1.8f * ms);
            if (_muzzleUsesGuardSheet && _guardMuzzleBank is { } gmBank && _muzzleFlashTimer > 0f)
            {
                int tick = Math.Max(0, (int)((0.28f - _muzzleFlashTimer) * 60f));
                (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> mq) = gmBank.SampleFrame(2, tick);
                if (vis && mq.Count > 0)
                    _muzzleFlash3D.RegionRect = new Rect2(mq[0].U0, mq[0].V0, Math.Max(1, mq[0].U1 - mq[0].U0), Math.Max(1, mq[0].V1 - mq[0].V0));
            }
            if (_muzzleFlashTimer <= 0f) _muzzleFlash3D.Visible = false;
        }
        if (_guardShieldTimer > 0f && _guardShield3D is not null)
        {
            _guardShieldTimer -= dt;
            if (_guardMuzzleBank is { } gmShield)
            {
                int tick = Math.Max(0, (int)((0.55f - Math.Max(0f, _guardShieldTimer)) * 60f));
                (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> sq) = gmShield.SampleFrame(1, tick);
                if (vis && sq.Count > 0)
                    _guardShield3D.RegionRect = new Rect2(sq[0].U0, sq[0].V0, Math.Max(1, sq[0].U1 - sq[0].U0), Math.Max(1, sq[0].V1 - sq[0].V0));
            }
            if (_guardShieldTimer <= 0f) _guardShield3D.Visible = false;
        }
        if (_gunsmokeTimer > 0f && _gunsmoke3D is not null)
        {
            _gunsmokeTimer -= dt;
            if (_gunsmokeBank is { } gsBank)
            {
                int tick = Math.Max(0, (int)((0.45f - Math.Max(0f, _gunsmokeTimer)) * 36f));
                (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> gq) = gsBank.SampleFrame(0, tick);
                if (vis && gq.Count > 0)
                    _gunsmoke3D.RegionRect = new Rect2(gq[0].U0, gq[0].V0, Math.Max(1, gq[0].U1 - gq[0].U0), Math.Max(1, gq[0].V1 - gq[0].V0));
            }
            if (_gunsmokeTimer <= 0f) _gunsmoke3D.Visible = false;
        }
        if (_firePillarTimer > 0f && _firePillar3D is not null)
        {
            _firePillarTimer -= dt;
            if (_firePillarBank is { } fpBank)
            {
                int tick = Math.Max(0, (int)((0.55f - Math.Max(0f, _firePillarTimer)) * 28f));
                (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> fq) = fpBank.SampleFrame(0, tick);
                if (vis && fq.Count > 0)
                    _firePillar3D.RegionRect = new Rect2(fq[0].U0, fq[0].V0, Math.Max(1, fq[0].U1 - fq[0].U0), Math.Max(1, fq[0].V1 - fq[0].V0));
            }
            if (_firePillarTimer <= 0f) _firePillar3D.Visible = false;
        }
        if (_glowLightTimer > 0f && _glowLight3D is not null)
        {
            _glowLightTimer -= dt;
            float p = 1f - Math.Clamp(_glowLightTimer / 0.55f, 0f, 1f);
            float sc = 0.75f + p * 0.65f;
            _glowLight3D.Scale = new Vector3(sc, sc, sc);
            Color c = _glowLight3D.Modulate;
            _glowLight3D.Modulate = new Color(c.R, c.G, c.B, Math.Clamp((1f - p) * 1.15f, 0f, 0.95f));
            if (_glowLightTimer <= 0f) _glowLight3D.Visible = false;
        }
        if (_skyIceTimer > 0f && _skyIce3D is not null)
        {
            _skyIceTimer -= dt;
            float p = 1f - Math.Clamp(_skyIceTimer / 0.55f, 0f, 1f);
            float sc = 0.75f + p * 0.65f;
            _skyIce3D.Scale = new Vector3(sc, sc, sc);
            Color c = _skyIce3D.Modulate;
            _skyIce3D.Modulate = new Color(c.R, c.G, c.B, Math.Clamp((1f - p) * 1.15f, 0f, 0.95f));
            if (_skyIceTimer <= 0f) _skyIce3D.Visible = false;
        }
        if (_actionVfxTimer > 0f && _actionVfxMesh3D is not null)
        {
            _actionVfxTimer -= dt;
            if (_activeActionVfxFrames.Length > 1)
            {
                int vfi = (int)(_reticleBobTime * 10f) % _activeActionVfxFrames.Length;
                if (!ReferenceEquals(_actionVfxMesh3D.Mesh, _activeActionVfxFrames[vfi]))
                    _actionVfxMesh3D.Mesh = _activeActionVfxFrames[vfi];
            }
            if (_actionVfxTimer <= 0f) _actionVfxMesh3D.Visible = false;
        }
        if (_pendingOverlaySfxDelay > 0f)
        {
            _pendingOverlaySfxDelay -= dt;
            if (_pendingOverlaySfxDelay <= 0f && _pendingOverlaySfxClip is { } delayedClip)
            {
                _pendingOverlaySfxClip = null;
                _audio?.PlaySound(delayedClip, volume: _content.EffectiveSfxVolumeLinear);
            }
        }
        if (_impactBurstTimer > 0f)
        {
            _impactBurstTimer -= dt;
            float elapsed = 0.45f - Math.Max(0f, _impactBurstTimer);
            float s = _impactUsesFireballSheet ? 1.1f + elapsed * 0.8f : 1.0f + elapsed * 1.8f;
            if (_impactBurst3D is not null)
            {
                _impactBurst3D.Scale = new Vector3(s, s, s);
                if (_impactUsesFireballSheet && _impactFireballBank is { } fbBank)
                {
                    int spriteTick = Math.Max(0, (int)(elapsed * 60f));
                    (bool vis, _, IReadOnlyList<Wild3SpriteAnimQuad> quads) = fbBank.SampleFrame(0, spriteTick);
                    if (vis && quads.Count > 0)
                    {
                        Wild3SpriteAnimQuad q = quads[0];
                        _impactBurst3D.RegionRect = new Rect2(q.U0, q.V0, Math.Max(1, q.U1 - q.U0), Math.Max(1, q.V1 - q.V0));
                    }
                }
            }
            if (_impactBurstTimer <= 0f && _impactBurst3D is not null) _impactBurst3D.Visible = false;
        }
        if (_targetReticle3D is { Visible: true } reticle)
            reticle.Modulate = _content.SampleUiShimmerColor((int)(_reticleBobTime * 60f), subPalette: 8, colorOffset: 10);
        _battleFacialTickAccum += dt;
        if (_battleFacialTickAccum >= 1f / 60f)
        {
            int steps = Math.Min(4, (int)(_battleFacialTickAccum * 60f));
            _battleFacialTickAccum -= steps / 60f;
            for (int pi = 0; pi < _content.World.Party.Count && pi < 4; pi++)
            {
                int mIdx = Math.Clamp(DrifterMeshIndex(_content.World.Party[pi]), 0, 3);
                if (_battleFacialBlits[mIdx] is not { } bfb || !GodotObject.IsInstanceValid(bfb.Mesh)) continue;
                int bodySurface = ActiveBattleMountName == "BattleHorse3D" ? 1 : 0;
                if (bfb.Mesh.Mesh is { } curM && bodySurface < curM.GetSurfaceCount() && bfb.AppliedSurface != bodySurface)
                {
                    if (bfb.AppliedSurface >= 0 && bfb.AppliedSurface < curM.GetSurfaceCount())
                        bfb.Mesh.SetSurfaceOverrideMaterial(bfb.AppliedSurface, null);
                    bfb.Mesh.SetSurfaceOverrideMaterial(bodySurface, bfb.LiveMaterial);
                    bfb.AppliedSurface = bodySurface;
                }
                Wild3PartyMember pm = _content.World.Party[pi];
                int wantSeq = pm.Hp <= 0 ? 1
                    : Battle?.Outcome == Wild3BattleOutcome.Victory ? 6
                    : _drifterClipTimer[mIdx] > 0f && _drifterClip[mIdx] == Wild3DrifterBattleClip.Hurt ? 9
                    : _drifterClipTimer[mIdx] > 0f && _drifterClip[mIdx] is Wild3DrifterBattleClip.Shoot or Wild3DrifterBattleClip.Arcana ? 5
                    : pm.Hp * 4 <= pm.MaxHp ? 9
                    : (CommandChoiceShown && _activeMember == pi ? 4 : 0);
                if (wantSeq != bfb.Sequence)
                {
                    bfb.Sequence = wantSeq;
                    bfb.FrameCounter = 0;
                    bfb.LastTile = -1;
                }
                bfb.FrameCounter += steps;
                ushort tile = Wild3Map.SampleDynamicTextureTile(bfb.Timeline, bfb.Sequence, bfb.FrameCounter);
                if (tile != bfb.LastTile && tile < bfb.Tiles.Length && bfb.Tiles[tile] is { } tImg)
                {
                    bfb.LastTile = tile;
                    bfb.WorkImage.BlitRect(tImg, new Rect2I(0, 0, 64, 64), Vector2I.Zero);
                    bfb.LiveTexture.Update(bfb.WorkImage);
                }
            }
        }
        if (_partyAuraTimer > 0f && _partySpellAura3D is not null)
        {
            _partyAuraTimer -= dt;
            float prog = 1.0f - Math.Clamp(_partyAuraTimer / 0.65f, 0f, 1f);
            _partySpellAura3D.Scale = new Vector3(0.85f + prog * 0.30f, 0.6f + prog * 0.7f, 0.85f + prog * 0.30f);
            _partySpellAura3D.RotateY(dt * 1.8f);
            if (_partyAuraTimer <= 0f) _partySpellAura3D.Visible = false;
        }
        if (_arenaCamera3D is not null)
        {
            float orbitAng = _reticleBobTime * 0.24f;
            Vector3 defaultEye = new(MathF.Sin(orbitAng) * 14f, 13.8f + MathF.Cos(orbitAng * 0.7f) * 1.4f, 32f + MathF.Cos(orbitAng) * 4f);
            Vector3 defaultLook = new(0f, 3.2f, -1.5f);
            // Retail battle camera (SCUS_972.03 0x001E6A80..0x001E7984):
            // - 0x001E7188..0x001E71A4: Sandcraft (& 0x08) and Lombardia (& 0x10) skip foot/horse camera focus & formation orbit.
            // - 0x001E7654..0x001E768C: System Chronos (& 0x2000) freezes idle orbit and locks camera to its frozen snapshot.
            // - 0x001E71AC..0x001E7364: Victory (& 0x200000) orbits the formation camera at +0.005 rad/frame.
            // - Default orbit uses formation camera entry at 0x468350 orbiting at +0.005 rad/frame (0x1E7284/0x1E7784),
            //   shifting both eye.Z and target.Z by -300 PS2 units (+30 Godot Z) in Horseback battles (0x58E340 & 0x8000, 0x1E78D8).
            bool hbCam = Battle?.IsHorsebackBattle ?? false;
            bool vehCam = Battle is { IsSandcraftBattle: true } or { IsLombardiaBattle: true };
            bool chronosCam = Battle is { SystemChronosActive: true };
            bool victoryCam = !vehCam && Battle?.Outcome == Wild3BattleOutcome.Victory;
            bool chronosIdleFreeze = chronosCam && !vehCam && !victoryCam && _actionCamTimer <= 0f && !CommandChoiceShown;
            if (chronosIdleFreeze && !_chronosFrozenCamera)
            {
                _chronosFrozenCamera = true;
                _chronosFrozenEye = _camCurEye;
                _chronosFrozenLook = _camCurLook;
            }
            else if (!chronosIdleFreeze)
            {
                _chronosFrozenCamera = false;
            }
            if (_content.Executable is { BattleCameras.Count: > 0 } exe)
            {
                var cam = exe.BattleCameras[Math.Clamp(BattleCamera, 0, exe.BattleCameras.Count - 1)];
                if (!vehCam && !chronosCam)
                {
                    _battleCameraTurn += 0.005f * 60f * dt;
                    if (_battleCameraTurn >= MathF.PI) _battleCameraTurn -= 2f * MathF.PI;
                }
                float radius = MathF.Sqrt(cam.EyeX * cam.EyeX + cam.EyeZ * cam.EyeZ);
                float turn = MathF.Atan2(cam.EyeZ, cam.EyeX) + _battleCameraTurn;
                defaultEye = new Vector3(radius * MathF.Cos(turn), -cam.EyeY, -radius * MathF.Sin(turn)) * DiscModelScale;
                defaultLook = new Vector3(cam.AtX, -cam.AtY, -cam.AtZ) * DiscModelScale;
                // SCUS_972.03 0x001E7364 vs 0x001E78D8: Victory orbit (0x200000) returns before the Horseback -300 Z chase shift.
                if (hbCam && !victoryCam)
                {
                    float hbOffsetZ = 300f * DiscModelScale;
                    defaultEye.Z += hbOffsetZ;
                    defaultLook.Z += hbOffsetZ;
                }
            }
            float targetFov = 42f;
            Vector3 desiredEye = chronosIdleFreeze && _chronosFrozenCamera ? _chronosFrozenEye : defaultEye;
            Vector3 desiredLook = chronosIdleFreeze && _chronosFrozenCamera ? _chronosFrozenLook : defaultLook;
            BattleCameraFocusMode = vehCam ? "Vehicle" : (victoryCam ? "VictoryOrbit" : (chronosIdleFreeze ? "ChronosFreeze" : "DefaultOrbit"));
            BattleCameraShoulderShiftPs2 = 0f;
            bool snapFocusCamera = false;

            // SCUS_972.03 0x001E73AC..0x001E7640 -> 0x001E6A80:
            //  - 0x320 EnemyTargetSelect: focus selected enemy, 0 shoulder shift, +0.005 rad/frame orbit
            //  - 0x321 AllyTargetSelect:  focus selected ally, 0 shoulder shift (0x1E6EC4 skips shift), +0.005 rad/frame orbit
            //  - Command Menu (slot 0..3): focus active Drifter with exact retail shoulder shift
            //      Virginia (slot 0) = 50.0 PS2 units (0x42480000), Jet/Clive/Gallows (slots 1..3) = 60.0 PS2 units (0x42700000),
            //      eyeY >= 75.0 PS2 units (0xC2960000), dist >= 200.0 PS2 units (0x43480000), arena clamp <= 800.0 PS2 units (0x44480000).
            if (!vehCam && !victoryCam && _actionCamTimer <= 0f && CommandChoiceShown && _activeMember >= 0 && _activeMember < _content.World.Party.Count)
            {
                bool focusingEnemyTarget = (_uiMode is BattleUiMode.TargetSelect or BattleUiMode.GatlingTargetSelect
                    || (_uiMode == BattleUiMode.AllyTargetSelect && _allyTargetSideEnemies))
                    && Battle is not null && _selectedEnemy >= 0 && _selectedEnemy < Battle.Enemies.Count && _selectedEnemy < _cfEnemyPos.Count;
                bool focusingAllyTarget = _uiMode == BattleUiMode.AllyTargetSelect && !_allyTargetSideEnemies
                    && _selectedAlly >= 0 && _selectedAlly < _content.World.Party.Count;

                int drifterSlot = Math.Clamp(DrifterMeshIndex(_content.World.Party[_activeMember]), 0, 3);
                int focusKey = focusingEnemyTarget ? 100 + _selectedEnemy : (focusingAllyTarget ? 200 + _selectedAlly : drifterSlot);
                if (focusKey != _focusCamActorKey)
                {
                    _focusCamActorKey = focusKey;
                    _focusCameraOrbit = 0f;
                    snapFocusCamera = true;
                }
                else
                {
                    _focusCameraOrbit += 0.005f * 60f * dt;
                    if (_focusCameraOrbit >= MathF.PI) _focusCameraOrbit -= 2f * MathF.PI;
                }

                float cosO = MathF.Cos(_focusCameraOrbit), sinO = MathF.Sin(_focusCameraOrbit);
                static Vector3 RotateHoriz(Vector3 v, float c, float s) => new(v.X * c - v.Z * s, 0f, v.X * s + v.Z * c);

                if (focusingEnemyTarget)
                {
                    // SCUS_972.03 0x001E7048: only single party-member focus (slot < 4) smooth-follows; enemy focus snaps every frame.
                    snapFocusCamera = true;
                    BattleCameraFocusMode = "EnemyTarget";
                    Wild3Enemy tgt = Battle!.Enemies[_selectedEnemy];
                    Vector3 enemyPos = _cfEnemyPos[_selectedEnemy];
                    float elevY = EnemyElevationY(_selectedEnemy);
                    float heightPs2 = tgt.OverheadAnchorY > 0f ? tgt.OverheadAnchorY : 100f;
                    float targetY = elevY + heightPs2 * 0.5f * DiscModelScale;
                    float eyeY = MathF.Max(targetY * 1.5f, 75f * DiscModelScale);
                    Vector3 partyCenter = Vector3.Zero;
                    int pAlive = 0;
                    for (int pi = 0; pi < _content.World.Party.Count; pi++)
                        if (_content.World.Party[pi].Hp > 0) { partyCenter += _cfPartyPos[Math.Clamp(DrifterMeshIndex(_content.World.Party[pi]), 0, 3)]; pAlive++; }
                    partyCenter = pAlive > 0 ? partyCenter / pAlive : new Vector3(0f, 0f, PartyRing);
                    Vector3 toEnemy = new Vector3(enemyPos.X - partyCenter.X, 0f, enemyPos.Z - partyCenter.Z);
                    Vector3 dir = toEnemy.LengthSquared() > 0.01f ? toEnemy.Normalized() : new Vector3(0f, 0f, -1f);
                    dir = RotateHoriz(dir, cosO, sinO);
                    float fitDistPs2 = MathF.Max(200f, tgt.BodyRadius * 2.6f + 140f);
                    float dist = fitDistPs2 * DiscModelScale;
                    desiredLook = new Vector3(enemyPos.X, targetY, enemyPos.Z);
                    desiredEye = new Vector3(enemyPos.X - dir.X * dist, eyeY, enemyPos.Z - dir.Z * dist);
                }
                else if (focusingAllyTarget)
                {
                    BattleCameraFocusMode = "AllyTarget";
                    int allySlot = Math.Clamp(DrifterMeshIndex(_content.World.Party[_selectedAlly]), 0, 3);
                    Vector3 allyPos = _cfPartyPos[allySlot];
                    Vector3 field = Vector3.Zero;
                    int living = 0;
                    for (int ei = 0; ei < _cfEnemyPos.Count && ei < (Battle?.Enemies.Count ?? 0); ei++)
                        if (Battle!.Enemies[ei].Alive) { field += _cfEnemyPos[ei]; living++; }
                    field = living > 0 ? field / living : allyPos + new Vector3(0f, 0f, EnemyLine);
                    Vector3 ahead = new Vector3(field.X - allyPos.X, 0f, field.Z - allyPos.Z);
                    ahead = ahead.LengthSquared() > 0.01f ? ahead.Normalized() : new Vector3(0f, 0f, -1f);
                    ahead = RotateHoriz(ahead, cosO, sinO);
                    float targetY = (hbCam ? 152f : 99f) * 0.5f * DiscModelScale;
                    float eyeY = MathF.Max(targetY * 1.5f, 75f * DiscModelScale);
                    float dist = (hbCam ? 380f : 220f) * DiscModelScale;
                    desiredLook = new Vector3(allyPos.X, targetY, allyPos.Z);
                    desiredEye = new Vector3(allyPos.X - ahead.X * dist, eyeY, allyPos.Z - ahead.Z * dist);
                }
                else
                {
                    BattleCameraFocusMode = "CommandChooser";
                    Vector3 chooser = _cfPartyPos[drifterSlot];
                    Vector3 field = Vector3.Zero;
                    int living = 0;
                    for (int ei = 0; ei < _cfEnemyPos.Count && ei < (Battle?.Enemies.Count ?? 0); ei++)
                        if (Battle!.Enemies[ei].Alive) { field += _cfEnemyPos[ei]; living++; }
                    field = living > 0 ? field / living : chooser + new Vector3(0f, 0f, EnemyLine);
                    Vector3 ahead = new Vector3(field.X - chooser.X, 0f, field.Z - chooser.Z);
                    ahead = ahead.LengthSquared() > 0.01f ? ahead.Normalized() : new Vector3(0f, 0f, -1f);
                    ahead = RotateHoriz(ahead, cosO, sinO);
                    Vector3 right = ahead.Cross(Vector3.Up).Normalized();
                    float shoulderPs2 = drifterSlot == 0 ? 50f : 60f;
                    BattleCameraShoulderShiftPs2 = shoulderPs2;
                    float shift = shoulderPs2 * DiscModelScale;
                    float targetY = (hbCam ? 152f : 99f) * 0.5f * DiscModelScale;
                    float eyeY = MathF.Max(targetY * 1.5f, 75f * DiscModelScale);
                    float dist = (hbCam ? 420f : 240f) * DiscModelScale;
                    desiredLook = new Vector3(chooser.X, targetY, chooser.Z) + right * shift;
                    desiredEye = new Vector3(chooser.X - ahead.X * dist, eyeY, chooser.Z - ahead.Z * dist) + right * shift;
                }

                // SCUS_972.03 0x001E6FA8..0x001E7008: clamp focused camera eye within 800.0 PS2 units (80.0 Godot units) of arena center.
                float maxArenaRadius = 800f * DiscModelScale;
                float eyeHorizSq = desiredEye.X * desiredEye.X + desiredEye.Z * desiredEye.Z;
                if (eyeHorizSq > maxArenaRadius * maxArenaRadius)
                {
                    float scaleBack = maxArenaRadius / MathF.Sqrt(eyeHorizSq);
                    desiredEye.X *= scaleBack;
                    desiredEye.Z *= scaleBack;
                }
            }
            else
            {
                _focusCamActorKey = -1;
                _focusCameraOrbit = 0f;
            }
            if (_actionCamTimer > 0f)
            {
                BattleCameraFocusMode = "Action";
                BattleCameraShoulderShiftPs2 = 0f;
                _actionCamTimer = Math.Max(0f, _actionCamTimer - dt);
                desiredEye = _actionCamEye;
                desiredLook = _actionCamLook;
                targetFov = _actionCamFov;
            }
            // SCUS_972.03 0x001E7024..0x001E7068: switching focused actor snaps eye/look immediately.
            if (snapFocusCamera)
            {
                _camCurEye = desiredEye;
                _camCurLook = desiredLook;
            }
            else
            {
                float camLerp = Math.Clamp(dt * (_actionCamTimer > 0f ? 6.5f : 3.2f), 0f, 1f);
                _camCurEye = _camCurEye.Lerp(desiredEye, camLerp);
                _camCurLook = _camCurLook.Lerp(desiredLook, camLerp);
            }
            _arenaCamera3D.Fov = Mathf.Lerp(_arenaCamera3D.Fov, targetFov, Math.Clamp(dt * 4f, 0f, 1f));
            if (_camCurEye.DistanceSquaredTo(_camCurLook) > 0.01f)
                AimArenaCamera(_camCurEye, _camCurLook);
        }
    }

    private static StandardMaterial3D CreateEmissiveMaterial(
        Color albedo, Color emission, float energy,
        bool unshaded = true, bool alpha = false, bool doubleSided = false) => new()
    {
        AlbedoColor = albedo,
        EmissionEnabled = true,
        Emission = emission,
        EmissionEnergyMultiplier = energy,
        ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
        Transparency = alpha ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = doubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
    };

    private static StandardMaterial3D CreateCelMaterial(Color albedo, float outlineThickness = 0.16f)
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

    public override void _ExitTree()
    {
        ClearBattleArenaMotionState();
        DismissEncounterShatter();
        _pendingOverlaySfxClip = null;
        if (_audio is { } audio)
        {
            if (!_handedOffToStage && _ownedBattleBgmKey.Length > 0 && audio.MusicKey == _ownedBattleBgmKey)
                audio.StopMusic();
            for (int ch = 0; ch < 8; ch++) audio.StopSound(ch);
        }
    }

    private void TriggerGuardianSummonFx(string guardianName, int mediumId, int dmg)
    {
        Color col = (Math.Abs(mediumId) % 6) switch
        {
            0 => new Color(0.28f, 0.78f, 1.0f),
            1 => new Color(1.0f, 0.42f, 0.24f),
            2 => new Color(0.36f, 0.94f, 0.56f),
            3 => new Color(0.95f, 0.72f, 0.28f),
            4 => new Color(1.0f, 0.95f, 0.58f),
            _ => new Color(0.76f, 0.46f, 1.0f),
        };
        int mediumSlot = ((mediumId % 12) + 12) % 12;
        int summonOdt = _content.Executable?.GuardianSummonOdtIndex(mediumSlot) ?? -1;
        LastGuardianSummonOdtIndex = summonOdt;
        if (summonOdt >= 0) LastBattleEffectOdtIndex = summonOdt;
        if (_summonPillar3D is not null)
        {
            Vector3 ep = _selectedEnemy >= 0 && _selectedEnemy < _enemyMeshes3D.Count
                ? _enemyMeshes3D[_selectedEnemy].Position
                : new Vector3(0f, 0f, EnemyLine);
            _summonPillar3D.Position = new Vector3(ep.X, 0f, ep.Z);
            if (_summonEffectSprite3D is not null)
            {
                ImageTexture? sigilTex = summonOdt >= 0
                    ? (_content.LoadBattleObjectEntryTexture(summonOdt, 1) ?? _content.LoadBattleObjectEntryTexture(summonOdt, 0))
                    : null;
                if (sigilTex is not null) _summonEffectSprite3D.Texture = sigilTex;
                _summonEffectSprite3D.Modulate = new Color(col.R, col.G, col.B, 0.78f);
            }
            _activeGuardianFrames = _content.LoadGuardianSummonFrames(mediumSlot);
            if (_guardianMesh3D is not null && _activeGuardianFrames.Length > 0)
            {
                ArrayMesh gm = _activeGuardianFrames[0];
                Aabb gb = gm.GetAabb();
                float gh = MathF.Max(1f, MathF.Max(gb.Size.Y, MathF.Max(gb.Size.X, gb.Size.Z) * 0.7f));
                float gs = 20f / gh;
                _guardianMesh3D.Mesh = gm;
                _guardianMesh3D.Scale = new Vector3(gs, gs, gs);
                _guardianMesh3D.RotationDegrees = new Vector3(0f, 180f, 0f);
                _guardianMesh3D.Position = new Vector3(-gb.GetCenter().X * gs, MathF.Max(0f, -gb.Position.Y * gs), -gb.GetCenter().Z * gs);
                _guardianMesh3D.Visible = true;
            }
            _summonPillar3D.Visible = true;
            _summonTimer = 1.25f;
            foreach (Label3D el in _enemyLabels3D) el.Visible = false;
        }
        if (_skillBannerPanel is not null && _skillBannerLabel is not null)
        {
            _skillBannerLabel.Text = $"* GUARDIAN SUMMON: {guardianName.ToUpperInvariant()} (-{dmg}) *";
            _skillBannerLabel.Modulate = col;
            _skillBannerPanel.Visible = true;
        }
        _actionCamEye = new Vector3(16f, 11f, PartyRing + 19.5f);
        _actionCamLook = new Vector3(0f, 9f, EnemyLine);
        _actionCamTimer = 1.15f;
    }

    /// <summary>
    /// Plays the exact retail <c>BTL/BTLODT.BIN</c> visual effect for battle action <paramref name="actionId"/>
    /// (<c>SCUS_972.03 0x00468950</c> -> <c>BattleEffectOdtIndex</c>): animates its 3D <c>216</c>/<c>213</c> mesh
    /// when present (65 retail 3D effects) and swaps the impact/aura sprites to its 8bpp CSM1 VFX sheet (189 entries).
    /// </summary>
    private float EnemyElevationY(int enemyIdx)
    {
        if (Battle is null || enemyIdx < 0 || enemyIdx >= Battle.Enemies.Count) return 0f;
        Wild3Enemy e = Battle.Enemies[enemyIdx];
        if (e.Airborne) return 18f;
        if (e.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Hovering))
            return 1.8f + MathF.Sin(_reticleBobTime * 2.6f + enemyIdx * 1.1f) * 0.65f;
        return 0f;
    }

    private float EnemyBaseTransparency(int enemyIdx)
    {
        if (Battle is null || enemyIdx < 0 || enemyIdx >= Battle.Enemies.Count) return 0f;
        Wild3Enemy e = Battle.Enemies[enemyIdx];
        return e.BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.Spectral)
            ? Math.Clamp(1f - e.SpectralAlpha, 0f, 0.85f)
            : 0f;
    }

    private float EnemyDeathDuration(int enemyIdx)
    {
        if (Battle is null || enemyIdx < 0 || enemyIdx >= Battle.Enemies.Count) return 0.65f;
        Wild3MonsterBehaviorFlags bf = Battle.Enemies[enemyIdx].BehaviorFlags;
        if (bf.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve)) return 1.25f;
        if (bf.HasFlag(Wild3MonsterBehaviorFlags.BossDefeatPose)) return 0.90f;
        return 0.65f;
    }

    private float EnemyHitCenterY(int enemyIdx)
    {
        if (Battle is not null && enemyIdx >= 0 && enemyIdx < Battle.Enemies.Count && Battle.Enemies[enemyIdx].HitAnchorY > 0f)
            return Math.Clamp(Battle.Enemies[enemyIdx].HitAnchorY * DiscModelScale, 2.2f, 22.0f);
        return 4.6f;
    }

    private void StartEnemyActionAnim(int enemyIdx, int animIdOverride = -1, float duration = 0.60f)
    {
        if (enemyIdx < 0 || enemyIdx >= _enemyAnimClip.Count) return;
        _enemyAnimClip[enemyIdx] = Wild3MonsterAnimClip.Attack;
        if (enemyIdx < _enemyAnimIdOverride.Count)
            _enemyAnimIdOverride[enemyIdx] = animIdOverride >= 0 ? animIdOverride : -1;
        _enemyAnimTimer[enemyIdx] = duration;
    }

    private void StartEnemyDeathAnim(int enemyIdx)
    {
        if (enemyIdx < 0 || enemyIdx >= _enemyAnimClip.Count) return;
        _enemyAnimClip[enemyIdx] = Wild3MonsterAnimClip.Death;
        if (enemyIdx < _enemyAnimIdOverride.Count)
        {
            // SCUS_972.03 0x00200D7C / 0x0024A994: BossDeathDissolve monsters with BTLMON +0x138 play their dedicated boss death track.
            int bossAnim = (Battle is not null && enemyIdx < Battle.Enemies.Count
                && Battle.Enemies[enemyIdx].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve)
                && Battle.Enemies[enemyIdx].BossDeathAnimId > 0)
                ? Battle.Enemies[enemyIdx].BossDeathAnimId
                : -1;
            _enemyAnimIdOverride[enemyIdx] = bossAnim;
        }
        _enemyAnimTimer[enemyIdx] = EnemyDeathDuration(enemyIdx);
        if (Battle is not null && enemyIdx < Battle.Enemies.Count)
        {
            if (Battle.Enemies[enemyIdx].BehaviorFlags.HasFlag(Wild3MonsterBehaviorFlags.BossDeathDissolve))
            {
                Vector3 dPos = enemyIdx < _cfEnemyPos.Count ? _cfEnemyPos[enemyIdx] : new Vector3(0f, 0f, EnemyLine);
                TriggerGlowLightFx(dPos, new Color(1.0f, 0.42f, 0.18f, 0.95f));
            }
            else
            {
                // SCUS_972.03 0x001FF338 -> 0x0015BDAC..0x0015BDEC: non-boss enemy dissolve plays 0x4018 (Vehicle) or 0x4027 (Foot).
                PlayBattleCoreSfx(Wild3Battle.ResolveEnemyDeathSfxId(Battle.IsVehicleBattle));
            }
        }
    }

    private void UpdateBattleArenaLighting(float dt)
    {
        if (_dramaticOverlayTimer > 0f) _dramaticOverlayTimer = MathF.Max(0f, _dramaticOverlayTimer - dt);
        if (_arenaWorldEnv is null || !GodotObject.IsInstanceValid(_arenaWorldEnv) || _arenaWorldEnv.Environment is not { } env) return;
        Color targetAmbient = _baseArenaAmbient;
        Color targetBg = _baseArenaBgColor;
        Wild3BattleFieldZone zone = Battle?.ActiveFieldZone ?? Wild3BattleFieldZone.None;
        if (zone != Wild3BattleFieldZone.None)
        {
            Color zoneTint = zone switch
            {
                Wild3BattleFieldZone.WaterZone => new Color(0.35f, 0.62f, 0.96f),
                Wild3BattleFieldZone.FlamingZone => new Color(0.96f, 0.45f, 0.24f),
                Wild3BattleFieldZone.FreezingZone => new Color(0.55f, 0.86f, 0.98f),
                Wild3BattleFieldZone.ThunderZone => new Color(0.74f, 0.56f, 0.96f),
                Wild3BattleFieldZone.ContaminatedCrust => new Color(0.76f, 0.62f, 0.34f),
                Wild3BattleFieldZone.AntiArcanaZone => new Color(0.48f, 0.42f, 0.66f),
                Wild3BattleFieldZone.DefenseField => new Color(0.68f, 0.72f, 0.82f),
                Wild3BattleFieldZone.ResistanceField => new Color(0.62f, 0.82f, 0.76f),
                Wild3BattleFieldZone.HasteField => new Color(0.92f, 0.84f, 0.50f),
                Wild3BattleFieldZone.Darkness => new Color(0.28f, 0.24f, 0.36f),
                _ => targetAmbient,
            };
            targetAmbient = targetAmbient.Lerp(zoneTint, 0.28f);
            targetBg = targetBg.Lerp(zoneTint.Darkened(0.35f), 0.25f);
        }
        if (_dramaticOverlayTimer > 0f)
        {
            float dim = Math.Clamp(_dramaticOverlayTimer * 2.5f, 0f, 1f) * 0.52f;
            targetAmbient = targetAmbient.Darkened(dim);
            targetBg = targetBg.Darkened(dim);
            env.AmbientLightEnergy = 1.0f - dim * 0.45f;
        }
        else
        {
            env.AmbientLightEnergy = env.AmbientLightSource == Godot.Environment.AmbientSource.Sky ? 1.05f : 1.0f;
        }
        env.AmbientLightColor = targetAmbient;
        if (env.BackgroundMode == Godot.Environment.BGMode.Color)
            env.BackgroundColor = targetBg;
    }

    public void TriggerRetailActionVfx(int actionId, Vector3 targetPos)
    {
        LastActionUsedDramaticOverlay = false;
        if (_content.Executable?.Action(actionId) is { UsesDramaticOverlay: true })
        {
            // SCUS_972.03 0x001E1B74 -> 0x001E13A0: +0x2A dramatic boss/high-tier spells dim arena lighting and frame a wide dramatic shot.
            LastActionUsedDramaticOverlay = true;
            _dramaticOverlayTimer = MathF.Max(_dramaticOverlayTimer, 0.95f);
            _actionCamEye = new Vector3(-18f, 14f, PartyRing + 22f);
            _actionCamLook = new Vector3(0f, 7f, EnemyLine);
            _actionCamTimer = MathF.Max(_actionCamTimer, 0.95f);
            UpdateBattleArenaLighting(0f);
        }
        int odtIndex = _content.ResolveActionBattleEffectOdtIndex(actionId);
        if (odtIndex < 0) return;
        LastBattleEffectOdtIndex = odtIndex;
        Wild3BattleOverlayCue? overlayCue = _content.LoadBattleOverlayCue(odtIndex);
        LastBattleOverlayCue = overlayCue;
        LastBattleOverlaySfxId = 0;
        LastBattleOverlayCameraCueApplied = false;
        LastBattleOverlaySpriteCueApplied = false;
        float vfxDur = overlayCue is { TimelineFrames: > 0 }
            ? Math.Clamp(overlayCue.TimelineFrames / 300f, 0.55f, 1.35f)
            : 0.85f;

        if (overlayCue is not null)
        {
            // Play embedded BTL/BTLOVR.BIN 0x001A0940 SFX cues natively through wol-engine AudioDirector
            // (Slot 3 0x1000|track -> action's own BTLODT+BTLSE bank; Slot 1/2/0 -> LoadBattleSfxClip).
            bool playedImmediate = false;
            foreach (uint sid in overlayCue.SfxIds)
            {
                AudioStreamWav? cueClip = (sid & 0x1000u) != 0
                    ? _content.LoadBattleActionSfxClip(actionId, track: (int)(sid & 0xFFu))
                    : _content.LoadBattleSfxClip((int)(sid & 0xFFFFu));
                if (cueClip is null) continue;
                if (!playedImmediate)
                {
                    LastBattleOverlaySfxId = sid;
                    // Avoid double-triggering track 0 if PlayActionSfx just started it for this action.
                    if (!((sid & 0x10FFu) == 0x1000u && LastActionSfxId == actionId))
                        _audio?.PlaySound(cueClip, volume: _content.EffectiveSfxVolumeLinear);
                    playedImmediate = true;
                }
                else if (_pendingOverlaySfxClip is null)
                {
                    _pendingOverlaySfxClip = cueClip;
                    _pendingOverlaySfxDelay = vfxDur * 0.45f;
                    break;
                }
            }

            // Apply STG/BTLKAR.BIN retail camera shot when the overlay drives a battle camera cue.
            if (overlayCue.UsesCameraCue && _retailCameraShots.Count > 0 && _actionCamTimer <= 0.1f)
            {
                Wild3BattleCameraShot shot = _retailCameraShots[odtIndex % _retailCameraShots.Count];
                ApplyRetailCameraShot(shot, targetPos, duration: vfxDur);
                LastBattleOverlayCameraCueApplied = true;
            }
        }

        ImageTexture? vfxTex = _content.LoadBattleObjectEntryTexture(odtIndex, 0);
        if (vfxTex is not null)
        {
            if (GodotObject.IsInstanceValid(_impactBurst3D))
            {
                _impactUsesFireballSheet = false;
                _impactBurst3D.RegionEnabled = false;
                _impactBurst3D.PixelSize = 0.032f;
                _impactBurst3D.Texture = vfxTex;
                _impactBurst3D.Position = targetPos + new Vector3(0f, 4.5f, 0f);
                _impactBurst3D.Scale = Vector3.One;
                _impactBurst3D.Modulate = new Color(1.0f, 0.96f, 0.85f, 0.92f);
                _impactBurst3D.Visible = true;
                _impactBurstTimer = 0.45f;
            }
            if (GodotObject.IsInstanceValid(_partySpellAura3D))
                _partySpellAura3D!.Texture = vfxTex;
        }

        ArrayMesh[] frames = _content.LoadBattleObjectVfxFrames(odtIndex, sampleCount: 6);
        if (frames.Length > 0 && GodotObject.IsInstanceValid(_actionVfxMesh3D))
        {
            _activeActionVfxFrames = frames;
            ArrayMesh m0 = frames[0];
            Aabb b = m0.GetAabb();
            float h = MathF.Max(1f, MathF.Max(b.Size.Y, MathF.Max(b.Size.X, b.Size.Z) * 0.7f));
            float scale = 11f / h;
            _actionVfxMesh3D.Mesh = m0;
            _actionVfxMesh3D.Scale = new Vector3(scale, scale, scale);
            _actionVfxMesh3D.Position = new Vector3(targetPos.X - b.GetCenter().X * scale, MathF.Max(0.5f, -b.Position.Y * scale), targetPos.Z - b.GetCenter().Z * scale);
            _actionVfxMesh3D.Visible = true;
            _actionVfxTimer = vfxDur;
        }
        else if (overlayCue is { UsesSpriteAnimBank: true }
            && _impactFireballBank is not null
            && _content.LoadBattleFireballSheet() is { } fbTex
            && GodotObject.IsInstanceValid(_impactBurst3D))
        {
            _impactBurst3D.Texture = fbTex;
            _impactBurst3D.RegionEnabled = true;
            _impactBurst3D.PixelSize = 0.095f;
            _impactBurst3D.Modulate = Colors.White;
            _impactUsesFireballSheet = true;
            _impactBurst3D.Position = targetPos + new Vector3(0f, 4.8f, 0f);
            _impactBurst3D.Visible = true;
            _impactBurstTimer = Math.Clamp(vfxDur * 0.7f, 0.45f, 0.95f);
            LastBattleOverlaySpriteCueApplied = true;
        }
    }

    /// <summary>The most recently triggered <c>BTL/BTLOVR.BIN</c> overlay cue metadata, if any.</summary>
    public Wild3BattleOverlayCue? LastBattleOverlayCue { get; private set; }

    /// <summary>Most recently resolved embedded <c>0x001A0940</c> SFX ID from <c>BTL/BTLOVR.BIN</c>.</summary>
    public uint LastBattleOverlaySfxId { get; private set; }

    /// <summary>True when the most recent <c>BTL/BTLOVR.BIN</c> cue triggered a retail <c>STG/BTLKAR.BIN</c> camera shot.</summary>
    public bool LastBattleOverlayCameraCueApplied { get; private set; }

    /// <summary>True when the most recent <c>BTL/BTLOVR.BIN</c> cue triggered the <c>BTL/BTLANM.BIN</c> sprite-bank burst.</summary>
    public bool LastBattleOverlaySpriteCueApplied { get; private set; }

    private static int DrifterMeshIndex(Wild3PartyMember member) => Wild3World.ResolveDrifterSlot(member);

    private static int DrifterMeshIndex(string name) => name switch
    {
        "Jet" => 1,
        "Clive" => 2,
        "Gallows" => 3,
        _ => 0,
    };
}
